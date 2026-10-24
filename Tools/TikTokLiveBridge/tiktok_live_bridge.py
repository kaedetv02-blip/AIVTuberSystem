#!/usr/bin/env python3
"""Forward TikTok LIVE comments and gifts to the local Unity receiver.

This bridge intentionally keeps the TikTok dependency outside Unity. It receives
TikTok LIVE events and POSTs normalized JSON to Unity's localhost endpoint.
"""

from __future__ import annotations

import argparse
import asyncio
from importlib.metadata import PackageNotFoundError, version as package_version
import json
import logging
from logging.handlers import RotatingFileHandler
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Any
from urllib.error import HTTPError, URLError
from urllib.parse import urlsplit, urlunsplit
from urllib.request import Request, urlopen

# Windowsの証明書ストアを使い、Web保護ソフト／社内証明書がある環境でもTikTokへ接続できるようにする。
try:
    import truststore
    truststore.inject_into_ssl()
except ImportError:
    pass

from TikTokLive import TikTokLiveClient
from TikTokLive.events import CommentEvent, ConnectEvent, DisconnectEvent, GiftEvent


class DailyBoundedLogHandler(RotatingFileHandler):
    """Rotate at local midnight or 5 MiB; retain only three closed segments."""
    def __init__(self, filename):
        path = Path(filename)
        self.day = time.strftime("%Y-%m-%d", time.localtime(path.stat().st_mtime)) if path.exists() else time.strftime("%Y-%m-%d")
        super().__init__(filename, maxBytes=5 * 1024 * 1024, backupCount=3, encoding="utf-8")

    def shouldRollover(self, record):
        return time.strftime("%Y-%m-%d") != self.day or super().shouldRollover(record)

    def doRollover(self):
        super().doRollover()
        self.day = time.strftime("%Y-%m-%d")


LOG = logging.getLogger("aivtuber.tiktok_bridge")
VALID_ACTIONS = {
    "Kuroe_Gift",
    "Ruru_Gift",
    "Both_Gift",
}


def tiktoklive_version() -> str:
    """Return the installed receiver version for actionable startup logs."""
    try:
        return package_version("TikTokLive")
    except PackageNotFoundError:
        return "not-installed"


@dataclass(frozen=True)
class BridgeConfig:
    unique_id: str
    unity_url: str
    shared_secret: str
    reconnect_delay_seconds: float
    request_timeout_seconds: float
    gift_actions: dict[str, str]


def load_config(path: Path) -> BridgeConfig:
    raw = json.loads(path.read_text(encoding="utf-8"))
    unique_id = str(raw.get("unique_id", "")).strip()
    unity_url = str(raw.get("unity_url", "http://localhost:8080/tiktok/")).strip()
    if not unique_id:
        raise ValueError("config.json の unique_id を設定してください。")
    endpoint = urlsplit(unity_url)
    if (endpoint.scheme != "http" or endpoint.hostname not in ("localhost", "127.0.0.1")
            or endpoint.username or endpoint.password):
        raise ValueError("unity_url は localhost または 127.0.0.1 の受信エンドポイントを指定してください。")
    unity_url = urlunsplit(("http", f"127.0.0.1:{endpoint.port or 8080}",
                           endpoint.path, endpoint.query, ""))

    raw_mapping = raw.get("gift_actions", {})
    if not isinstance(raw_mapping, dict):
        raise ValueError("gift_actions は {\"TikTokのギフト名\": \"Action\"} のJSONオブジェクトです。")

    gift_actions: dict[str, str] = {}
    for gift_name, action in raw_mapping.items():
        normalized_action = str(action).strip()
        if normalized_action not in VALID_ACTIONS:
            raise ValueError(f"未対応の action です: {normalized_action}")
        gift_actions[str(gift_name).strip().casefold()] = normalized_action

    return BridgeConfig(
        unique_id=unique_id if unique_id.startswith("@") else f"@{unique_id}",
        unity_url=unity_url,
        shared_secret=str(raw.get("shared_secret", "")),
        reconnect_delay_seconds=max(1.0, float(raw.get("reconnect_delay_seconds", 5))),
        request_timeout_seconds=max(0.5, float(raw.get("request_timeout_seconds", 3))),
        gift_actions=gift_actions,
    )


def attribute(value: Any, *names: str, default: Any = "") -> Any:
    for name in names:
        candidate = getattr(value, name, None)
        if candidate not in (None, ""):
            return candidate
    return default


def user_name(event: Any, default: str = "TikTokユーザー") -> str:
    user = getattr(event, "user", None)
    return str(attribute(user, "nickname", "unique_id", default=default)).strip()


def user_unique_id(event: Any) -> str:
    """Return TikTok's stable user identifier, not the changeable display name."""
    user = getattr(event, "user", None)
    # TikTokLive versions expose the numeric/opaque account id under different names.
    # `unique_id` (the @handle) is only a compatibility fallback because it can change.
    return str(attribute(user, "id", "user_id", "uid", "sec_uid", "unique_id", default="")).strip()


def pick_decodable_image_url(urls: Any) -> str:
    """Unity が読める形式（jpeg / png）の URL を優先して選ぶ。webp / heic は Unity で読めない。"""
    if isinstance(urls, str):
        urls = [urls]
    if not isinstance(urls, (list, tuple)):
        return ""
    candidates = [str(url).strip() for url in urls if isinstance(url, str) and str(url).strip().startswith("http")]
    if not candidates:
        return ""
    for url in candidates:
        path = url.split("?", 1)[0].lower()
        if path.endswith((".jpeg", ".jpg", ".png")):
            return url
    for url in candidates:
        path = url.split("?", 1)[0].lower()
        if not path.endswith((".webp", ".heic", ".avif")):
            return url
    # すべて webp などの場合は、TikTok の画像サーバーで jpeg 版を指定してみる。
    first = candidates[0]
    head, sep, query = first.partition("?")
    for ext in (".webp", ".heic", ".avif"):
        if head.lower().endswith(ext):
            return head[: -len(ext)] + ".jpeg" + sep + query
    return first


def user_avatar_url(event: Any) -> str:
    """Best-effort avatar extraction across TikTokLive schema revisions."""
    user = getattr(event, "user", None)
    if user is None:
        return ""
    # TikTokLive 7.x（v3 proto）は avatar_jpg に jpeg 版のアイコンを持つことがあるので最優先にする。
    # 空の画像情報が入っていることもあるため、URL が取れるまで順に試す。
    for field in ("avatar_jpg", "avatar_thumb", "avatar_medium", "avatar_large", "avatar", "profile_picture"):
        avatar = getattr(user, field, None)
        if avatar in (None, ""):
            continue
        if isinstance(avatar, str):
            picked = pick_decodable_image_url(avatar)
        else:
            picked = ""
            for key in ("url_list", "urlList", "url", "m_url"):
                picked = pick_decodable_image_url(getattr(avatar, key, None))
                if picked:
                    break
        if picked:
            return picked
    return ""


def event_id(event: Any, event_type: str) -> str:
    # TikTokLive v3 のメッセージIDは event.common 内にある。
    # 汎用の event.id はユーザーIDを指す実装もあり、同じ視聴者の2件目以降を
    # Unity側の重複判定で捨ててしまうため、イベントIDとして使わない。
    common = getattr(event, "common", None)
    message_id = attribute(common, "msg_id", "log_id", default="")
    if not message_id:
        message_id = attribute(event, "msg_id", "message_id", default="")
    if message_id:
        return f"{event_type}:{message_id}"
    return f"{event_type}:{user_unique_id(event)}:{time.time_ns()}"


def post_json(config: BridgeConfig, payload: dict[str, Any]) -> None:
    body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    headers = {"Content-Type": "application/json; charset=utf-8"}
    if config.shared_secret:
        headers["X-AIVTuber-Token"] = config.shared_secret

    request = Request(config.unity_url, data=body, headers=headers, method="POST")
    with urlopen(request, timeout=config.request_timeout_seconds) as response:
        if response.status < 200 or response.status >= 300:
            raise RuntimeError(f"Unity returned HTTP {response.status}")


async def forward(config: BridgeConfig, payload: dict[str, Any]) -> None:
    # Unityが一時的にフレーム落ち・再起動しても、イベントID重複排除を利用して
    # コメント／ギフトを安全に再送する。3回失敗後だけ破棄する。
    for attempt in range(1, 4):
        try:
            await asyncio.to_thread(post_json, config, payload)
            return
        except (HTTPError, URLError, TimeoutError, RuntimeError) as error:
            if attempt >= 3:
                LOG.error("Unityへの転送に3回失敗したため破棄します: %s", error)
                return
            delay = 0.5 * attempt
            LOG.warning("Unityへの転送に失敗しました（%d/3）。%.1f秒後に再送: %s", attempt, delay, error)
            await asyncio.sleep(delay)


def unity_status_url(config: BridgeConfig) -> str:
    parts = urlsplit(config.unity_url)
    path = parts.path.rstrip("/")
    if path.lower().endswith("/tiktok"):
        path = path[:-len("/tiktok")] + "/status/"
    else:
        path = "/status/"
    return urlunsplit((parts.scheme, parts.netloc, path, "", ""))


def verify_unity_server(config: BridgeConfig) -> None:
    request = Request(unity_status_url(config), method="GET")
    with urlopen(request, timeout=config.request_timeout_seconds) as response:
        if response.status < 200 or response.status >= 300:
            raise RuntimeError(f"Unity status returned HTTP {response.status}")


def create_client(config: BridgeConfig) -> TikTokLiveClient:
    client = TikTokLiveClient(unique_id=config.unique_id)

    @client.on(ConnectEvent)
    async def on_connect(event: ConnectEvent) -> None:
        LOG.info("TikTok LIVEへ接続: @%s (room=%s)", event.unique_id, client.room_id)

    @client.on(DisconnectEvent)
    async def on_disconnect(_: DisconnectEvent) -> None:
        LOG.warning("TikTok LIVEとの接続が切断されました。再接続を試みます。")

    @client.on(CommentEvent)
    async def on_comment(event: CommentEvent) -> None:
        comment = str(attribute(event, "comment", default="")).strip()
        if not comment:
            return

        await forward(config, {
            "type": "comment",
            "eventId": event_id(event, "comment"),
            "userName": user_name(event),
            "userId": user_unique_id(event),
            "comment": comment,
            "avatarUrl": user_avatar_url(event),
        })
        LOG.info("コメント転送: %s", user_name(event))

    @client.on(GiftEvent)
    async def on_gift(event: GiftEvent) -> None:
        gift = getattr(event, "gift", None)
        if gift is None:
            return

        # Streak gifts emit intermediate messages. Forward only the final total.
        if bool(attribute(event, "streaking", default=False)):
            LOG.info("連続ギフトの途中イベントを待機: %s", user_name(event))
            return

        gift_name = str(attribute(gift, "name", "gift_name", default="")).strip()
        # 対戦ルール: 4種の指定ギフト以外は2人ダンスにする。
        # config.json で指定したマッピングはこの既定動作を上書きする。
        action = config.gift_actions.get(gift_name.casefold(), "Both_Gift")
        repeat_count = int(attribute(event, "repeat_count", default=1) or 1)
        # TikTok LIVEのGiftモデルはバージョンにより属性名が異なるため、代表的な
        # コイン価格フィールドを順番に確認する。取得不可の場合は1コインとして扱う。
        coin_count = int(attribute(
            gift,
            "diamond_count",
            "diamondCount",
            "coin_count",
            "coinCount",
            "price",
            default=1,
        ) or 1)
        coin_count = max(1, coin_count)
        LOG.info(
            "ギフト受信: %s x%d / %d coins each (%s)",
            gift_name or "(名前なし)",
            repeat_count,
            coin_count,
            user_name(event),
        )

        await forward(config, {
            "type": "gift",
            "eventId": event_id(event, "gift"),
            "userName": user_name(event),
            "giftName": gift_name,
            "action": action,
            "repeatCount": max(1, repeat_count),
            "coinCount": coin_count,
            "avatarUrl": user_avatar_url(event),
        })

        if gift_name.casefold() in config.gift_actions:
            LOG.info("ギフト転送: %s x%d -> %s", gift_name, repeat_count, action)
        else:
            LOG.info("未マッピングのギフトを2人ダンスとして転送: %s x%d", gift_name, repeat_count)

    return client


async def run_forever(config: BridgeConfig) -> None:
    status_url = unity_status_url(config)
    while True:
        try:
            await asyncio.to_thread(verify_unity_server, config)
            LOG.info("Unity HTTP server is ready: %s", status_url)
            break
        except (HTTPError, URLError, TimeoutError, RuntimeError) as error:
            LOG.warning("Waiting for Unity HTTP server (%s): %s", status_url, error)
            await asyncio.sleep(1)

    while True:
        client = create_client(config)
        try:
            # fetch_gift_info=True makes the current room's gift metadata available.
            connection_task = await client.start(fetch_gift_info=True)
            await connection_task
        except asyncio.CancelledError:
            raise
        except Exception as error:
            error_str = str(error).lower()
            if "offline" in error_str or "useroffline" in error.__class__.__name__.lower():
                LOG.info("TikTokアカウント @%s は現在オフラインです（待機中...）", config.unique_id)
            else:
                LOG.exception("TikTok LIVE接続エラー: %s", error)

        LOG.info("%.1f秒後に再接続します。", config.reconnect_delay_seconds)
        await asyncio.sleep(config.reconnect_delay_seconds)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="TikTok LIVE -> AIVTuberSystem bridge")
    parser.add_argument("--config", type=Path, default=Path("config.json"), help="設定JSONのパス")
    return parser.parse_args()


def main() -> None:
    log_path = Path(__file__).with_name("tiktok_live_bridge.log")
    logging.basicConfig(
        level=logging.INFO,
        format="%(asctime)s %(levelname)s %(message)s",
        handlers=[logging.StreamHandler(), DailyBoundedLogHandler(log_path)],
        force=True,
    )
    args = parse_args()
    config = load_config(args.config)
    LOG.info(
        "Bridge started. TikTok=%s Unity=%s TikTokLive=%s",
        config.unique_id,
        config.unity_url,
        tiktoklive_version(),
    )

    try:
        asyncio.run(run_forever(config))
    except KeyboardInterrupt:
        LOG.info("Bridge stopped.")


if __name__ == "__main__":
    main()
