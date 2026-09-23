#!/usr/bin/env python3
"""Generate verified English subtitle assets for bundled Japanese idle scripts."""

from __future__ import annotations

import hashlib
import json
import os
import re
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor, as_completed
from datetime import datetime, timezone
from pathlib import Path
from typing import Any


SCRIPT_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = SCRIPT_DIR.parent.parent
SOURCE_DIR = PROJECT_ROOT / "Assets" / "Resources" / "IdleConversations"
OUTPUT_PATH = PROJECT_ROOT / "Assets" / "Resources" / "IdleConversationEnglishSubtitles.json"
CONFIG_PATH = SCRIPT_DIR / "config.json"

sys.path.insert(0, str(SCRIPT_DIR))
from trend_idle_script_generator import (  # noqa: E402
    configure_gemini_rate_limit,
    gemini_generate,
    parse_json_response,
)


def gemini_model_order(primary_model: str, fallback_model: str) -> list[str]:
    result: list[str] = []
    for model in (primary_model.strip(), fallback_model.strip()):
        if model and model not in result:
            result.append(model)
    return result


SPEAKER_PATTERN = re.compile(r"(?:^|\s{2,})([KR]):\s*")
KUROE_FILLERS = ("まあ、", "うーん、", "そうね、", "えっと、")
RURU_FILLERS = ("えっとね、", "あのさ、", "うーんと、", "たしかに、")
LEADING_FILLERS = ("えっと", "あの", "うーん", "まあ", "そう", "たしか")


def add_natural_filler(speaker: str, dialogue: str, turn_index: int) -> str:
    # Unityと同じく、位置だけでフィラーを後付けしない。相槌は台本本文に
    # 文脈込みで書き、英語字幕のハッシュも実際の発話と一致させる。
    return dialogue


def add_dialogue_turns(line: str, destination: list[dict[str, str]]) -> None:
    markers = list(SPEAKER_PATTERN.finditer(line))
    if not markers:
        destination.append({"speaker": "", "japanese": line})
        return

    for marker_index, marker in enumerate(markers):
        start = marker.end()
        end = markers[marker_index + 1].start() if marker_index + 1 < len(markers) else len(line)
        dialogue = line[start:end].strip()
        if dialogue:
            speaker = marker.group(1)
            # Unity strips the optional emotion protocol before hashing and
            # displaying the spoken text. Mirror that behavior exactly.
            emotion = re.match(r"^\[(?:Joy|Angry|Sorrow|Fun|Neutral)\]\s*(.*)$", dialogue)
            if emotion:
                dialogue = emotion.group(1).strip()
            destination.append(
                {
                    "speaker": speaker,
                    "japanese": add_natural_filler(speaker, dialogue, len(destination)),
                }
            )


def append_if_present(destination: list[list[dict[str, str]]], turns: list[dict[str, str]]) -> None:
    if not turns:
        return
    destination.append(list(turns))
    turns.clear()


def parse_source_file(path: Path) -> list[list[dict[str, str]]]:
    sets: list[list[dict[str, str]]] = []
    turns: list[dict[str, str]] = []
    uses_sections = False
    for raw_line in path.read_text(encoding="utf-8-sig").replace("\r", "").split("\n"):
        line = raw_line.strip()
        if not line:
            continue
        if line.startswith("## "):
            uses_sections = True
            append_if_present(sets, turns)
            continue
        if uses_sections and line == "---":
            append_if_present(sets, turns)
            continue
        add_dialogue_turns(line, turns)
    append_if_present(sets, turns)
    return sets


def load_local_sets() -> list[list[dict[str, str]]]:
    result: list[list[dict[str, str]]] = []
    for path in sorted(SOURCE_DIR.glob("*.txt"), key=lambda item: item.stem):
        result.extend(parse_source_file(path))
    if not result:
        raise RuntimeError("ローカル雑談台本が見つかりません。")
    return result


def make_prompt(turns: list[dict[str, str]]) -> str:
    source = [
        {"id": index, "speaker": turn["speaker"] or ("K" if index % 2 == 0 else "R"), "japanese": turn["japanese"]}
        for index, turn in enumerate(turns)
    ]
    return (
        "Translate every Japanese dialogue line below into a natural, concise English subtitle.\n"
        "These are casual conversations between two co-hosts. Kuroe (K) is calm, serious, sensible, and rational; "
        "Ruru (R) is wildly eccentric, emotionally volatile, and intuitively brilliant: she earnestly defends absurd ideas, "
        "then suddenly lets an honest feeling slip. Kuroe can get exasperated or play along instead of always correcting her. "
        "Keep their strange logic, emotional shifts, and dry retorts; do not flatten them into polite explanatory prose. Preserve their tone, jokes, references, and the flow "
        "between adjacent lines. Translate fillers naturally rather than literally.\n"
        "Rules:\n"
        "- Return JSON only: {\"translations\":[{\"id\":0,\"english\":\"...\"}, ...]}.\n"
        "- Return exactly one item for every input id in the same order.\n"
        "- Do not include K:, R:, character names, notes, stage directions, or Japanese text.\n"
        "- Do not add facts or explanations absent from the original.\n"
        "- Use readable conversational English suitable for on-screen subtitles.\n"
        f"Input:\n{json.dumps(source, ensure_ascii=False, separators=(',', ':'))}"
    )


def validate_translations(raw: Any, expected_count: int) -> list[str]:
    if not isinstance(raw, list) or len(raw) != expected_count:
        raise RuntimeError(f"翻訳行数が一致しません（expected={expected_count}, actual={len(raw) if isinstance(raw, list) else 'invalid'}）。")

    result: list[str] = []
    for expected_id, item in enumerate(raw):
        if not isinstance(item, dict) or item.get("id") != expected_id:
            raise RuntimeError(f"翻訳IDの順序が不正です（expected={expected_id}）。")
        english = re.sub(r"\s+", " ", str(item.get("english", ""))).strip()
        if len(english) < 2 or len(english) > 180:
            raise RuntimeError(f"英語字幕の長さが不正です（id={expected_id}）。")
        if re.search(r"[^\u0000-\u024F\u2000-\u206F]", english):
            raise RuntimeError(f"英語字幕に許可されない文字があります（id={expected_id}）。")
        if not re.search(r"[A-Za-z]", english):
            raise RuntimeError(f"英語字幕に英字がありません（id={expected_id}）。")
        result.append(english)
    return result


def translate_set(
    turns: list[dict[str, str]],
    api_key: str,
    models: list[str],
    timeout: int,
) -> list[str]:
    prompt = make_prompt(turns)
    last_error: Exception | None = None
    for attempt in range(3):
        for model in models:
            try:
                response_text = gemini_generate(
                    api_key=api_key,
                    model=model,
                    prompt=prompt,
                    timeout=timeout,
                    max_tokens=8000,
                )
                return validate_translations(parse_json_response(response_text, "translations"), len(turns))
            except Exception as exc:  # Keep the previous complete asset on every partial failure.
                last_error = exc
                print(f"  retry model={model}: {exc}", flush=True)
        time.sleep(1.5 * (attempt + 1))
    raise RuntimeError("英語字幕の生成に失敗しました。") from last_error


def atomic_write_json(path: Path, payload: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temporary_name = tempfile.mkstemp(prefix=path.stem + ".", suffix=".tmp", dir=path.parent)
    try:
        with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as output:
            json.dump(payload, output, ensure_ascii=False, indent=2)
            output.write("\n")
        os.replace(temporary_name, path)
    except Exception:
        try:
            os.unlink(temporary_name)
        except OSError:
            pass
        raise


def validate_existing_asset(local_sets: list[list[dict[str, str]]]) -> int:
    payload = json.loads(OUTPUT_PATH.read_text(encoding="utf-8-sig"))
    if payload.get("schemaVersion") != 1:
        raise RuntimeError("英語字幕キャッシュのschemaVersionが不正です。")
    subtitle_sets = payload.get("sets")
    if not isinstance(subtitle_sets, list) or len(subtitle_sets) != len(local_sets):
        raise RuntimeError("英語字幕キャッシュの台本数が一致しません。")

    total_turns = 0
    for set_index, (turns, subtitle_set) in enumerate(zip(local_sets, subtitle_sets)):
        if not isinstance(subtitle_set, dict):
            raise RuntimeError(f"台本 {set_index + 1} の字幕形式が不正です。")
        source_text = "\n".join(turn["japanese"] for turn in turns)
        expected_hash = hashlib.sha256(source_text.encode("utf-8")).hexdigest()
        if subtitle_set.get("sourceHash") != expected_hash:
            raise RuntimeError(f"台本 {set_index + 1} の本文ハッシュが一致しません。")
        subtitles = subtitle_set.get("subtitleLines")
        validate_translations(
            [{"id": index, "english": subtitle} for index, subtitle in enumerate(subtitles or [])],
            len(turns),
        )
        total_turns += len(turns)

    print(f"validation OK: scripts={len(local_sets)}, subtitles={total_turns}", flush=True)
    return total_turns


def main() -> int:
    local_sets = load_local_sets()
    if "--validate-only" in sys.argv[1:]:
        validate_existing_asset(local_sets)
        return 0

    config = json.loads(CONFIG_PATH.read_text(encoding="utf-8-sig"))
    api_key = (
        os.environ.get("GEMINI_IDLE_TREND_API_KEY", "").strip()
        or os.environ.get("GEMINI_API_KEY", "").strip()
        or os.environ.get("GOOGLE_API_KEY", "").strip()
        or str(config.get("geminiApiKey", "")).strip()
    )
    if not api_key:
        raise RuntimeError("Gemini APIキーが設定されていません。")

    primary_model = str(config.get("geminiModel", "gemini-3.8-flash")).strip()
    fallback_model = str(config.get("geminiFallbackModel", "gemini-3.7-flash")).strip()
    models = gemini_model_order(primary_model, fallback_model)
    timeout = max(30, int(config.get("requestTimeoutSeconds", 90)))
    configure_gemini_rate_limit(int(config.get("geminiMaxRequestsPerMinute", 5)))
    print(f"local scripts={len(local_sets)}, total turns={sum(len(item) for item in local_sets)}", flush=True)
    translated_by_index: list[list[str] | None] = [None] * len(local_sets)
    with ThreadPoolExecutor(max_workers=min(3, len(local_sets))) as executor:
        future_to_index = {
            executor.submit(translate_set, turns, api_key, models, timeout): set_index
            for set_index, turns in enumerate(local_sets)
        }
        completed_count = 0
        for future in as_completed(future_to_index):
            set_index = future_to_index[future]
            translated_by_index[set_index] = future.result()
            completed_count += 1
            print(
                f"translated {completed_count}/{len(local_sets)} "
                f"(script {set_index + 1}, {len(local_sets[set_index])} turns)",
                flush=True,
            )

    subtitle_sets: list[dict[str, Any]] = []
    for set_index, turns in enumerate(local_sets):
        translations = translated_by_index[set_index]
        if translations is None:
            raise RuntimeError(f"台本 {set_index + 1} の英語字幕がありません。")
        source_text = "\n".join(turn["japanese"] for turn in turns)
        subtitle_sets.append(
            {
                "sourceHash": hashlib.sha256(source_text.encode("utf-8")).hexdigest(),
                "subtitleLines": translations,
            }
        )

    payload = {
        "schemaVersion": 1,
        "generatedAtUtc": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
        "sets": subtitle_sets,
    }
    atomic_write_json(OUTPUT_PATH, payload)
    print(f"written: {OUTPUT_PATH} ({sum(len(item['subtitleLines']) for item in subtitle_sets)} subtitles)", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
