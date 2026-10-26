"""Date-scoped, bounded article acquisition from zatsuneta.com anniversary category."""
from datetime import datetime, timedelta, timezone
import http.client
from html.parser import HTMLParser
import logging
import re
import time
from urllib.parse import urljoin, urlparse
from urllib.request import Request, urlopen

LOGGER = logging.getLogger("trend_idle_scripts")
JST = timezone(timedelta(hours=9), name="JST")
BASE = "https://zatsuneta.com"
CATEGORY_ANNIVERSARY_URL = "https://zatsuneta.com/category/anniversary.html"


class CategoryPageParser(HTMLParser):
    """Extract today's anniversary links directly from category/anniversary.html."""

    def __init__(self, target_day_str: str) -> None:
        super().__init__()
        self.target_day_str = target_day_str  # e.g., "9月8日"
        self._current_tag = ""
        self._heading_buffer: list[str] = []
        self._is_target_section = False
        self._in_h3 = False
        self._in_a = False
        self._current_href = ""
        self._link_text_buffer: list[str] = []
        self._h3_href = ""
        self.daily_archive_url = ""
        self.links: list[tuple[str, str]] = []  # (name, url)

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        self._current_tag = tag
        attrs_map = dict(attrs)
        if tag == "h3":
            self._in_h3 = True
            self._heading_buffer = []
            self._h3_href = ""
        elif tag == "a":
            self._in_a = True
            self._current_href = attrs_map.get("href") or ""
            if self._in_h3 and not self._h3_href:
                self._h3_href = self._current_href
            self._link_text_buffer = []

    def handle_data(self, data: str) -> None:
        if self._in_h3:
            self._heading_buffer.append(data)
        if self._in_a:
            self._link_text_buffer.append(data)

    def handle_endtag(self, tag: str) -> None:
        if tag == "h3":
            self._in_h3 = False
            heading_text = "".join(self._heading_buffer).strip()
            # Check if this h3 heading represents the target day
            # e.g. "今日 9月8日（火）の記念日・年中行事" or contains "9月8日"
            # "1月1日" must not match "11月1日" / "1月10日"
            target_pattern = rf"(?<![0-9]){re.escape(self.target_day_str)}(?![0-9])" if self.target_day_str else ""
            if target_pattern and re.search(target_pattern, heading_text) and ("記念日" in heading_text or "年中行事" in heading_text):
                self._is_target_section = True
                if self._h3_href:
                    self.daily_archive_url = urljoin(BASE, self._h3_href)
            else:
                # If we encounter another h3, exit target section
                self._is_target_section = False
        elif tag == "a":
            self._in_a = False
            text = "".join(self._link_text_buffer).strip()
            href = self._current_href
            if self._is_target_section and href:
                # Link inside target section: /archives/109085.html
                if re.search(r"/archives/[0-9a-z]+\.html", href) and not re.search(r"/archives/a\d+", href):
                    full_url = urljoin(BASE, href)
                    if text and (text, full_url) not in self.links:
                        self.links.append((text, full_url))
            self._current_href = ""
            self._link_text_buffer = []


class ArticlePageParser(HTMLParser):
    """Extract clean title and paragraphs from individual anniversary article."""

    def __init__(self) -> None:
        super().__init__()
        self._tag_stack: list[str] = []
        self._ignored = 0
        self._in_h2 = False
        self._title_buffer: list[str] = []
        self._in_paragraph = False
        self._para_buffer: list[str] = []
        self.title = ""
        self.paragraphs: list[str] = []

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        self._tag_stack.append(tag)
        if tag in ("script", "style", "ins"):
            self._ignored += 1
        elif tag == "h2":
            self._in_h2 = True
            self._title_buffer = []
        elif tag == "p":
            self._in_paragraph = True
            self._para_buffer = []

    def handle_data(self, data: str) -> None:
        if self._ignored > 0:
            return
        if self._in_h2:
            self._title_buffer.append(data)
        elif self._in_paragraph:
            self._para_buffer.append(data)

    def handle_endtag(self, tag: str) -> None:
        if tag in ("script", "style", "ins"):
            self._ignored = max(0, self._ignored - 1)
        elif tag == "h2":
            self._in_h2 = False
            self.title = "".join(self._title_buffer).strip()
        elif tag == "p":
            self._in_paragraph = False
            text = "".join(self._para_buffer).strip()
            if text and not text.startswith(("リンク：", "カテゴリー", "リンク :")):
                self.paragraphs.append(text)
        if self._tag_stack:
            self._tag_stack.pop()


def fetch(url: str, timeout: int) -> str:
    parsed = urlparse(url)
    if parsed.hostname != "zatsuneta.com" or parsed.scheme != "https":
        raise RuntimeError(f"不正な記念日ソースURLです: {url}")
    try:
        request = Request(
            url,
            headers={
                "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36",
                "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
                "Accept-Language": "ja,en-US;q=0.8,en;q=0.6",
            },
        )
        with urlopen(request, timeout=min(timeout, 25)) as response:
            if urlparse(response.url).hostname != "zatsuneta.com":
                raise RuntimeError("予期しないリダイレクトが発生しました。")
            data = response.read(2_000_001)
            if len(data) > 2_000_000:
                raise RuntimeError("ページサイズが上限を超えています。")
            return data.decode("utf-8-sig", errors="replace")
    except (OSError, UnicodeError, ValueError, http.client.HTTPException) as exc:
        raise RuntimeError(f"記念日ページを取得できません: {url}: {type(exc).__name__}") from exc


def extract_category_anniversaries(html: str, day: datetime) -> tuple[list[tuple[str, str]], str]:
    """Parse links and daily archive URL from category/anniversary.html."""
    target_str = f"{day.month}月{day.day}日"
    parser = CategoryPageParser(target_str)
    parser.feed(html)
    return parser.links, parser.daily_archive_url


def extract_daily_archive_links(html: str) -> list[tuple[str, str]]:
    """Parse links from archives/aMMDD.html fallback page."""
    # Similar extraction: collect all /archives/[0-9a-z]+\.html links before the calendar navigation
    parser = CategoryPageParser("")
    # In daily archive page, the list is usually right under contents
    links: list[tuple[str, str]] = []
    for match in re.finditer(r'<a\b[^>]*?\bhref=["\']([^"\']*?/archives/[0-9a-z]+\.html)["\'][^>]*>(.*?)</a>', html, re.DOTALL):
        href = match.group(1)
        name = re.sub(r"<[^>]+>", "", match.group(2)).strip()
        if re.search(r"/archives/a\d+", href):
            continue
        full_url = urljoin(BASE, href)
        if name and (name, full_url) not in links:
            links.append((name, full_url))
    return links


def acquire_anniversary_facts(timeout: int, count: int, day: datetime | None = None) -> list[dict]:
    day = day or datetime.now(JST)
    LOGGER.info("雑学ネタ帳（%s）から %d月%d日 の記念日を取得します...", CATEGORY_ANNIVERSARY_URL, day.month, day.day)
    
    # 1. Fetch category/anniversary.html
    category_html = fetch(CATEGORY_ANNIVERSARY_URL, timeout)
    links, daily_url = extract_category_anniversaries(category_html, day)
    
    # 2. If not found in category page, fallback to daily archive page
    if not links:
        archive_url = daily_url or f"{BASE}/archives/a{day.month:02d}{day.day:02d}.html"
        LOGGER.info("カテゴリページから直接取得できなかったため、日付アーカイブ（%s）を取得します...", archive_url)
        archive_html = fetch(archive_url, timeout)
        links = extract_daily_archive_links(archive_html)

    if not links:
        raise RuntimeError(f"当日の記念日一覧（{day.month}月{day.day}日）を取得できませんでした。")

    LOGGER.info("雑学ネタ帳から当日の記念日候補 %d 件を取得しました。", len(links))

    # 3. Filter and sort by character affinity
    excluded = re.compile(r"戦争|条約|改元|忌$|医療|脱毛|靱帯|美腸|歯ヂカラ|縁日|求人|骨盤")
    interests = re.compile(r"ケーキ|菓子|スイーツ|果物|パスタ|料理|食|ゲーム|漫画|アニメ|音楽|マスカラ|科学|宇宙|休養|猫|本|読書|映画|温泉|星")
    links = [(name, url) for name, url in links if not excluded.search(name)]
    links.sort(key=lambda item: not bool(interests.search(item[0])))

    facts = []
    for name, url in links[:35]:
        time.sleep(0.3)
        try:
            article_html = fetch(url, timeout)
            parser = ArticlePageParser()
            parser.feed(article_html)
            title = parser.title or name
            paragraphs = parser.paragraphs
            text = re.sub(r"\s+", " ", " ".join(paragraphs))[:1600]
            if len(text) < 40:
                continue
            
            # Clean anniversary name (remove "（9月8日 記念日）" suffix if present in title)
            clean_name = re.sub(r"（.*?記念日.*?）", "", name).strip()
            
            facts.append({
                "trend": clean_name or name,
                "summary": text[:280],
                "sourceText": text,
                "sourceUrl": url,
                "sourceDateJst": day.strftime("%Y-%m-%d"),
                "anchors": [clean_name or name, f"{day.month}月{day.day}日の記念日"],
                "verified": True,
            })
        except RuntimeError as exc:
            LOGGER.warning("記念日記事の取得をスキップしました (%s): %s", url, exc)
            continue
        if len(facts) >= count:
            break

    if not facts:
        raise RuntimeError("当日の記念日記事を1件も取得できませんでした。")

    # 4. If fewer than count, expand angles to ensure variety without hallucination
    angles = ["日常の小さな失敗と工夫", "好みが分かれる選び方", "休日ならどう楽しむか", "つい繰り返す習慣"]
    originals = list(facts)
    for angle in angles:
        for original in originals:
            if len(facts) >= count:
                return facts[:count]
            facts.append({
                **original,
                "trend": f"{original['trend']}（{angle}）",
                "angle": angle,
            })

    if len(facts) < count:
        raise RuntimeError(f"安全に使える当日の記念日が不足しています（{len(facts)}/{count}件）。")

    return facts[:count]
