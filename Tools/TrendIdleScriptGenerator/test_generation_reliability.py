import hashlib
import json
import unittest
from unittest.mock import patch
from pathlib import Path

import trend_idle_script_generator as g
import generate_local_idle_subtitles as local


from datetime import datetime, timezone, timedelta
import anniversary_source as anniv


class ReliabilityTests(unittest.TestCase):
    def test_everyday_prompt_and_context(self):
        facts = [{'trend': 'ケーキの日', 'summary': '記念日の由来の説明です。'}]
        prompt = g.build_script_prompt(facts)
        self.assertIn('記念日は話題抽選の種にだけ使う', prompt)
        self.assertNotIn('1行目は必ず「今日って何の日', prompt)
        result = g.attach_script_summaries([{'trend': 'ケーキの日', 'topicEnglish': 'Choosing cake',
            'lines': ['R:[Fun]ケーキの味を選ぶときって迷わない？']}], facts)[0]
        self.assertIn('Choosing cake', result['summary'])
        self.assertNotIn('記念日の由来', result['summary'])
        self.assertIn('キーワード', g.validate_script_quality(['R:[Fun]今日はケーキの日なんだって。'], 'ケーキの日', []))

    def test_gemini_free_tier_payload(self):
        prompt = g.build_script_prompt([{'trend': 'ケーキの日'}])
        response = {'candidates': [{'content': {'parts': [{'text': '{}'}]}}]}
        with patch.object(g, 'request_json', return_value=response) as request:
            g.gemini_generate('test', 'gemini-3.8-flash', prompt, 10, 8000)
        payload = request.call_args.args[1]
        self.assertEqual(payload['generationConfig']['responseMimeType'], 'application/json')
        self.assertIn('ケーキの日', payload['contents'][0]['parts'][0]['text'])
        self.assertEqual(request.call_args.args[2]['x-goog-api-key'], 'test')

    def test_gemini_rate_limiter_spaces_request_starts(self):
        limiter = g.GeminiRequestRateLimiter(5)
        with patch.object(g.time, 'monotonic', side_effect=[100.0, 100.0, 101.0, 113.0]), \
             patch.object(g.time, 'sleep') as sleep:
            limiter.wait()
            limiter.wait()
        sleep.assert_called_once_with(11.0)
        self.assertEqual(limiter.minimum_interval_seconds, 12.0)

    def test_gemini_429_is_a_non_billable_fallback_signal(self):
        with patch.object(g, 'request_json', side_effect=RuntimeError('API HTTP 429: RESOURCE_EXHAUSTED quota')):
            with self.assertRaises(g.GeminiFreeTierUnavailable):
                g.gemini_generate('test', 'gemini-3.8-flash', '{}', 10, 8000)

    def test_log_rotation_size_and_day(self):
        import tempfile
        import logging
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'test.log'
            handler = g.DailyBoundedLogHandler(path)
            handler.maxBytes = 50
            record = logging.LogRecord('test', logging.INFO, '', 0, 'x' * 30, (), None)
            for _ in range(10):
                handler.emit(record)
            self.assertLessEqual(len(list(Path(folder).iterdir())), 4)
            handler.day = '1900-01-01'
            self.assertTrue(handler.shouldRollover(record))
            handler.emit(record)
            self.assertNotEqual(handler.day, '1900-01-01')
            handler.close()

    def test_paired_turns_and_invalid_shape(self):
        self.assertEqual(g.unpack_script_turns({'turns': [{'line': 'a', 'subtitle': 'b'}]})['subtitleLines'], ['b'])
        self.assertIsNone(g.unpack_script_turns({'turns': ['bad']})['lines'])

    def test_prompt_uses_single_katakana_spoken_field_without_engagement(self):
        prompt = g.build_script_prompt([{'trend': 'ケーキの日'}])
        self.assertIn('Irodori-TTSへ直接渡す全角カタカナ', prompt)
        self.assertNotIn('voiceLines', prompt)
        self.assertIn('回答要求を入れない', prompt)
        self.assertEqual(g.SCRIPT_VALIDATION_ATTEMPTS, 1)

    def test_category_anniversary_parsing(self):
        html = """
        <div class="article">
        <h3><a href="https://zatsuneta.com/archives/a0908.html">今日 9月8日（火）の記念日・年中行事</a></h3>
        <ul>
        <li><a href="https://zatsuneta.com/archives/10908c.html">マスカラの日</a></li>
        <li><a href="https://zatsuneta.com/archives/10908f.html">休養の日</a></li>
        </ul>
        </div>
        <div class="article">
        <h3><a href="https://zatsuneta.com/archives/a0909.html">明日 9月9日（水）の記念日・年中行事</a></h3>
        <ul>
        <li><a href="https://zatsuneta.com/archives/109094.html">チョロQの日</a></li>
        </ul>
        </div>
        """
        day = datetime(2026, 9, 8, tzinfo=anniv.JST)
        links, daily_url = anniv.extract_category_anniversaries(html, day)
        self.assertEqual(len(links), 2)
        self.assertEqual(links[0], ("マスカラの日", "https://zatsuneta.com/archives/10908c.html"))
        self.assertEqual(links[1], ("休養の日", "https://zatsuneta.com/archives/10908f.html"))
        self.assertIn("a0908.html", daily_url)

    def test_article_page_parsing(self):
        html = """
        <h2>マスカラの日（9月8日 記念日）</h2>
        <div id="text_intro">
        <p>化粧品・化粧雑貨の企画を行う企業が制定。</p>
        </div>
        <div id="text_more">
        <p>目元クッキリぱっちりの語呂合わせで9月8日に。</p>
        <p>リンク：<a href="http://example.com">公式サイト</a></p>
        </div>
        """
        parser = anniv.ArticlePageParser()
        parser.feed(html)
        self.assertEqual(parser.title, "マスカラの日（9月8日 記念日）")
        self.assertEqual(len(parser.paragraphs), 2)
        self.assertIn("目元クッキリ", parser.paragraphs[1])
        self.assertFalse(any("リンク：" in p for p in parser.paragraphs))

    def test_anniversary_expansion_to_target_count(self):
        sample_articles = {
            "https://zatsuneta.com/archives/sample1.html": "<h2>テストの日1</h2><p>" + "テスト詳細テキストです。" * 5 + "</p>",
            "https://zatsuneta.com/archives/sample2.html": "<h2>テストの日2</h2><p>" + "テスト詳細テキストです。" * 5 + "</p>",
        }
        category_html = """
        <h3>今日 9月8日の記念日</h3>
        <ul>
        <li><a href="https://zatsuneta.com/archives/sample1.html">テストの日1</a></li>
        <li><a href="https://zatsuneta.com/archives/sample2.html">テストの日2</a></li>
        </ul>
        """
        def fake_fetch(url, timeout):
            if "category/anniversary.html" in url:
                return category_html
            return sample_articles.get(url, "")

        day = datetime(2026, 9, 8, tzinfo=anniv.JST)
        with patch.object(anniv, "fetch", side_effect=fake_fetch):
            facts = anniv.acquire_anniversary_facts(timeout=5, count=6, day=day)
            self.assertEqual(len(facts), 6)
            self.assertEqual(facts[0]["trend"], "テストの日1")
            self.assertTrue(any("日常の小さな失敗と工夫" in f["trend"] for f in facts))

    def test_missing_tail_repair_wrapper_and_context(self):
        raw = json.dumps({'scripts': [{'trend': 'topic', 'turns': [
            {'line': f'R:[Neutral]オリジナル{i}', 'subtitle': f'English {i}'} for i in range(28)]}]})
        def respond(*args):
            self.assertIn('"repair"', args[2])
            self.assertIn('オリジナル27', args[2])
            return json.dumps({'repair': {'lines': ['R:[Neutral]テイルワン', 'K:[Neutral]テイルツー'], 'subtitleLines': ['end1', 'end2']}})
        def validate(scripts, *args):
            self.assertEqual(len(scripts[0]['lines']), 30)
            self.assertNotIn('turns', scripts[0])
            return scripts
        with patch.object(g, 'gemini_generate', side_effect=respond), patch.object(g, 'validate_scripts', side_effect=validate):
            self.assertIsNotNone(g.repair_near_complete_script(raw, 'topic', {'summary': 'facts'}, [], 'fake', 'fake', 1))

    def test_one_failure_does_not_block_later_checkpoint(self):
        completed = []
        def respond(key, model, prompt, *args):
            if prompt.startswith('bad'):
                raise RuntimeError('failed topic')
            return '{"scripts":[{"trend":"good","lines":["ok"]}]}'
        with patch.object(g, 'build_script_prompt', side_effect=lambda summaries, _: summaries[0]['trend']), \
             patch.object(g, 'gemini_generate', side_effect=respond), \
             patch.object(g, 'validate_scripts', side_effect=lambda value, *args: value):
            with self.assertRaises(RuntimeError):
                g.generate_scripts_with_gemini('fake', 'fake', [{'trend': 'bad'}, {'trend': 'good'}], 1, 1000,
                                              checkpoint=lambda items: completed.extend(items))
        self.assertEqual([s['trend'] for s in completed], ['good'])

    def test_free_tier_limit_aborts_without_calling_later_topics(self):
        calls = []
        def limited(*args):
            calls.append(args[2])
            raise g.GeminiFreeTierUnavailable('quota')
        with patch.object(g, 'build_script_prompt', side_effect=lambda summaries, _: summaries[0]['trend']), \
             patch.object(g, 'gemini_generate', side_effect=limited):
            with self.assertRaises(g.GeminiFreeTierUnavailable):
                g.generate_scripts_with_gemini(
                    'fake', 'gemini-3.8-flash',
                    [{'trend': 'first'}, {'trend': 'must-not-run'}], 1, 1000,
                )
        self.assertEqual(len(calls), 1)
        self.assertTrue(calls[0].startswith('first'))

    def test_all_local_subtitle_hashes_and_counts(self):
        root = Path(__file__).resolve().parents[2]
        saved = json.loads((root / 'Assets/Resources/IdleConversationEnglishSubtitles.json').read_text(encoding='utf-8'))
        sets = local.load_local_sets()
        self.assertEqual(len(sets), 40)
        self.assertEqual(len(saved['sets']), len(sets))
        for dialogue, subtitles in zip(sets, saved['sets']):
            source = '\n'.join(t['japanese'] for t in dialogue)
            self.assertEqual(hashlib.sha256(source.encode()).hexdigest(), subtitles['sourceHash'])
            self.assertEqual(len(dialogue), len(subtitles['subtitleLines']))
        previous = {t['japanese'] for s in sets[:-10] for t in s}
        fresh = [t['japanese'] for s in sets[-10:] for t in s]
        self.assertEqual(len(fresh), len(set(fresh)))
        self.assertFalse(previous.intersection(fresh))


if __name__ == '__main__':
    unittest.main()
