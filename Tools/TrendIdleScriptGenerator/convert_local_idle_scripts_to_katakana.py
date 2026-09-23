"""Convert bundled idle-dialogue speech text to validated full-width katakana.

This is an editor-time migration utility. It preserves speaker/emotion markers and
English subtitles, then refreshes the subtitle source hashes used by Unity.
"""

from __future__ import annotations

import hashlib
import json
import re
from pathlib import Path

from sudachipy import dictionary


ROOT = Path(__file__).resolve().parents[2]
SCRIPT_DIR = ROOT / "Assets" / "Resources" / "IdleConversations"
SUBTITLE_PATH = ROOT / "Assets" / "Resources" / "IdleConversationEnglishSubtitles.json"
LINE_RE = re.compile(r"^(?P<prefix>[KR]:\s*(?:\[(?:Joy|Angry|Sorrow|Fun|Neutral)\]\s*)?)(?P<body>.+)$")
INVALID_SPEECH_RE = re.compile(r"[\u3041-\u3096\u4e00-\u9fff々A-Za-z]")


def hiragana_to_katakana(text: str) -> str:
    return "".join(chr(ord(char) + 0x60) if "ぁ" <= char <= "ゖ" else char for char in text)


def convert_speech(tokenizer, text: str) -> str:
    phrase_fixes = {
        "お腹空いたら": "お腹すいたら",
        "目合わせたら": "目あわせたら",
        "目合う": "目あう",
    }
    for source, reading in phrase_fixes.items():
        text = text.replace(source, reading)

    parts: list[str] = []
    for token in tokenizer.tokenize(text):
        surface = token.surface()
        part_of_speech = token.part_of_speech()
        if part_of_speech[0] == "助詞":
            if surface == "は":
                parts.append("ワ")
                continue
            if surface == "へ":
                parts.append("エ")
                continue
            if surface == "を":
                parts.append("オ")
                continue
        if surface == "私":
            parts.append("ワタシ")
            continue
        if surface == "明日":
            parts.append("アシタ")
            continue
        if surface == "前":
            parts.append("マエ")
            continue
        if surface == "一発":
            parts.append("イッパツ")
            continue
        if surface == "一巻":
            parts.append("イッカン")
            continue
        if re.search(r"[\u3041-\u3096\u4e00-\u9fff々A-Za-z]", surface):
            reading = token.reading_form()
            parts.append(reading if reading and reading != "*" else surface)
        else:
            parts.append(surface)
    converted = hiragana_to_katakana("".join(parts))
    # Sudachi's dictionary form is technically valid but too formal for these
    # characters. Keep the original conversational readings.
    conversational_fixes = {
        "ワタクシ": "ワタシ",
        "アス": "アシタ",
        "コノゼン": "コノマエ",
        "オナカアイタラ": "オナカスイタラ",
        "イチハツ": "イッパツ",
        "イチカン": "イッカン",
        "ナンキルカ": "ナニキルカ",
        "マグワワセタラ": "メアワセタラ",
        "マグワウ": "メアウ",
        "ニガテナオト、タニモ": "ニガテナオト、ホカニモ",
    }
    for source, reading in conversational_fixes.items():
        converted = converted.replace(source, reading)
    return converted


def parse_sets(files: list[Path]) -> list[list[str]]:
    sets: list[list[str]] = []
    for path in files:
        current: list[str] = []
        uses_sections = False
        for raw_line in path.read_text(encoding="utf-8-sig").replace("\r", "").split("\n"):
            line = raw_line.strip()
            if not line:
                continue
            if line.startswith("## "):
                uses_sections = True
                if current:
                    sets.append(current)
                    current = []
                continue
            if uses_sections and line == "---":
                if current:
                    sets.append(current)
                    current = []
                continue
            match = LINE_RE.match(line)
            if match:
                current.append(match.group("body"))
        if current:
            sets.append(current)
    return sets


def dialogue_hash(lines: list[str]) -> str:
    return hashlib.sha256("\n".join(lines).encode("utf-8")).hexdigest()


def main() -> None:
    tokenizer = dictionary.Dictionary().create()
    pronunciation_probe = convert_speech(tokenizer, "私は派手な部屋へ本を持っていく")
    if pronunciation_probe != "ワタシワハデナヘヤエホンオモッテイク":
        raise ValueError(f"Particle pronunciation validation failed: {pronunciation_probe}")
    files = sorted(SCRIPT_DIR.glob("*.txt"))
    converted_count = 0

    for path in files:
        output: list[str] = []
        for raw_line in path.read_text(encoding="utf-8-sig").replace("\r", "").split("\n"):
            match = LINE_RE.match(raw_line.strip())
            if not match:
                output.append(raw_line)
                continue
            body = convert_speech(tokenizer, match.group("body"))
            if INVALID_SPEECH_RE.search(body):
                raise ValueError(f"Non-katakana speech remains in {path.name}: {body}")
            output.append(match.group("prefix") + body)
            converted_count += 1
        path.write_text("\n".join(output).rstrip() + "\n", encoding="utf-8", newline="\n")

    sets = parse_sets(files)
    subtitle_cache = json.loads(SUBTITLE_PATH.read_text(encoding="utf-8-sig"))
    subtitle_sets = subtitle_cache.get("sets", [])
    if len(subtitle_sets) != len(sets):
        raise ValueError(f"Subtitle set count mismatch: scripts={len(sets)}, subtitles={len(subtitle_sets)}")
    for index, lines in enumerate(sets):
        if len(subtitle_sets[index].get("subtitleLines", [])) != len(lines):
            raise ValueError(f"Subtitle line count mismatch in set {index + 1}")
        subtitle_sets[index]["sourceHash"] = dialogue_hash(lines)
    SUBTITLE_PATH.write_text(
        json.dumps(subtitle_cache, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
        newline="\n",
    )
    print(f"Converted {converted_count} lines across {len(sets)} scripts; refreshed subtitle hashes.")


if __name__ == "__main__":
    main()
