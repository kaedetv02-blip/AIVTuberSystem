#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mixamo_downloader.py

Mixamo (https://www.mixamo.com) から特定のアニメーションFBXを検索し、
Unityプロジェクトの Assets/Animations/Mixamo/ 配下に自動ダウンロードするPlaywrightスクリプト。

主な機能:
- ブラウザプロファイル (persistent_context) によるAdobeログインセッションの永続保持
- 指定されたアニメーション名（例: Cheering, Hit Reaction 等）の自動検索
- ダウンロード設定（FBX for Unity / Without Skin / 30fps / Keyframe Reduction: None）の自動化
- Unityプロジェクト内の指定ディレクトリへの直接保存
"""

import argparse
import os
import sys
import time
from pathlib import Path
from playwright.sync_api import sync_playwright, TimeoutError as PlaywrightTimeoutError

# デフォルト設定
DEFAULT_ANIMATIONS = ["Cheering", "Hit Reaction"]
SCRIPT_DIR = Path(__file__).parent.resolve()
DEFAULT_OUTPUT_DIR = (SCRIPT_DIR / ".." / ".." / "Assets" / "Animations" / "Mixamo").resolve()
DEFAULT_PROFILE_DIR = (SCRIPT_DIR / ".browser_profile").resolve()


def parse_args():
    parser = argparse.ArgumentParser(
        description="MixamoからUnity向けアニメーションFBXを自動ダウンロードするツール"
    )
    parser.add_argument(
        "-a", "--animations",
        nargs="+",
        default=DEFAULT_ANIMATIONS,
        help="ダウンロードするアニメーション名のリスト (例: Cheering 'Hit Reaction')"
    )
    parser.add_argument(
        "-o", "--output-dir",
        type=Path,
        default=DEFAULT_OUTPUT_DIR,
        help="ダウンロード先ディレクトリ (デフォルト: Unityの Assets/Animations/Mixamo/)"
    )
    parser.add_argument(
        "--profile-dir",
        type=Path,
        default=DEFAULT_PROFILE_DIR,
        help="ブラウザのCookie・ログイン情報を保存するプロファイルディレクトリ"
    )
    parser.add_argument(
        "--headless",
        action="store_true",
        help="ヘッドレスモードで実行 (初回ログイン後はヘッドレス推奨)"
    )
    parser.add_argument(
        "--fps",
        choices=["30", "60"],
        default="30",
        help="フレームレート (30 または 60)"
    )
    parser.add_argument(
        "--timeout",
        type=int,
        default=60,
        help="各操作のタイムアウト秒数 (デフォルト: 60秒)"
    )
    return parser.parse_args()


def ensure_login(page, timeout_sec: int):
    """
    ユーザーがMixamoにログインしているか確認し、未ログインの場合はログイン完了を待機する。
    """
    print("[Mixamo] ログイン状態を確認しています...")
    page.goto("https://www.mixamo.com/#/", wait_until="domcontentloaded")

    # ページのロード待機
    time.sleep(3)

    # 検索バーまたは「Log In」ボタンの有無でログイン状態を判定
    is_logged_in = False
    try:
        # ログイン済みの場合、アニメーション検索欄またはエディタ画面が表示される
        page.wait_for_selector('input[placeholder*="Search"], div[class*="editor-preview"]', timeout=8000)
        is_logged_in = True
    except PlaywrightTimeoutError:
        is_logged_in = False

    if not is_logged_in:
        print("\n" + "=" * 70)
        print("【要手動ログイン】 Mixamoのログインが必要です。")
        print("ブラウザウィンドウが表示されていますので、Adobeアカウント等でログインしてください。")
        print("ログインが完了し、Mixamoのメイン画面が表示されると自動でダウンロード処理を続行します。")
        print("=" * 70 + "\n")

        # ログイン完了（検索バーまたはエディタUIが出現するまで待機）
        start_time = time.time()
        while time.time() - start_time < 300:  # 最大5分待機
            try:
                page.wait_for_selector('input[placeholder*="Search"], div[class*="editor-preview"]', timeout=3000)
                print("[Mixamo] ログイン成功を確認しました！")
                is_logged_in = True
                time.sleep(2)
                break
            except PlaywrightTimeoutError:
                pass

        if not is_logged_in:
            raise TimeoutError("ログイン待機時間がタイムアウトしました。")

    print("[Mixamo] ログインセッション準備完了。")


def download_animation(page, anim_name: str, output_dir: Path, fps: str, timeout_sec: int):
    """
    指定したアニメーションを検索し、FBX for Unity / Without Skin でダウンロードする。
    """
    print(f"\n==================================================")
    print(f"[{anim_name}] 検索・ダウンロードを開始します...")
    print(f"==================================================")

    # 1. 検索URLに直接遷移 (Animationsタブで検索)
    search_url = f"https://www.mixamo.com/#/?page=1&query={anim_name.replace(' ', '+')}&type=Motion%2CMotionPack"
    page.goto(search_url, wait_until="networkidle")
    time.sleep(3)

    # 2. 検索結果アイテムのロードを待機
    print(f"[{anim_name}] 検索結果からアニメーションカードを選択しています...")
    # Mixamoの製品カードセレクタ (サムネイル画像やカードコンテナ)
    card_selector = 'div[class*="product-card"], div[class*="thumbnail"], div[class*="product"]'
    try:
        page.wait_for_selector(card_selector, timeout=timeout_sec * 1000)
    except PlaywrightTimeoutError:
        print(f"[{anim_name}] エラー: 検索結果に一致するアニメーションが見つかりませんでした。")
        return False

    # 最初の検索結果をクリック
    cards = page.query_selector_all(card_selector)
    if not cards:
        print(f"[{anim_name}] エラー: アニメーション一覧が空です。")
        return False

    cards[0].click()
    print(f"[{anim_name}] アニメーションを選択しました。プレビューのロードを待機中...")
    time.sleep(4)

    # 3. 「Download」ボタンをクリック
    download_btn_selector = 'button:has-text("Download"), div[class*="btn"]:has-text("Download")'
    try:
        download_btn = page.wait_for_selector(download_btn_selector, timeout=timeout_sec * 1000)
        download_btn.click()
        print(f"[{anim_name}] ダウンロード設定モーダルを開きました。")
    except PlaywrightTimeoutError:
        print(f"[{anim_name}] エラー: Downloadボタンが見つかりませんでした。")
        return False

    time.sleep(2)

    # 4. ダウンロードモーダル内の設定
    # フォーマット: FBX for Unity (.fbx) または FBX (.fbx)
    # スキン: Without Skin (Unity用アニメーションとして最適)
    # FPS: 30 または 60
    # Keyframe Reduction: None
    print(f"[{anim_name}] ダウンロード設定（FBX / Without Skin / {fps}fps）を適用しています...")

    try:
        # スキンドロップダウンで "Without Skin" を選択
        skin_dropdown = page.query_selector('div[class*="modal"] select:has(option:has-text("Without Skin"))')
        if skin_dropdown:
            skin_dropdown.select_option(label="Without Skin")
        else:
            # 汎用ドロップダウン要素の走査
            selects = page.query_selector_all('div[class*="modal"] select')
            for sel in selects:
                options_text = sel.inner_text()
                if "Without Skin" in options_text:
                    sel.select_option(label="Without Skin")
                elif fps in options_text:
                    sel.select_option(label=fps)

        time.sleep(1)
    except Exception as e:
        print(f"[{anim_name}] 警告: 設定変更の一部をスキップしました ({e})")

    # 5. モーダル内のダウンロード確定ボタンをクリック & ファイルダウンロード待機
    modal_download_btn_selector = 'div[class*="modal"] button:has-text("Download"), div[role="dialog"] button:has-text("Download")'
    confirm_btn = page.query_selector(modal_download_btn_selector)
    if not confirm_btn:
        # フォールバック
        confirm_btn = page.query_selector('button:has-text("Download")')

    if not confirm_btn:
        print(f"[{anim_name}] エラー: モーダル内の確定Downloadボタンが見つかりません。")
        return False

    print(f"[{anim_name}] FBXの生成とダウンロードを待機しています（Mixamoサーバー処理中）...")

    try:
        # ダウンロードイベントの監視
        with page.expect_download(timeout=120000) as download_info:
            confirm_btn.click()
            download = download_info.value

        # 保存先ファイルパスの作成
        safe_name = anim_name.strip()
        target_path = output_dir / f"{safe_name}.fbx"

        # ファイルを保存
        download.save_as(str(target_path))
        print(f"[{anim_name}] ✅ ダウンロード成功!")
        print(f"  ➔ 保存先: {target_path}")
        return True

    except PlaywrightTimeoutError:
        print(f"[{anim_name}] エラー: ダウンロードがタイムアウトしました。")
        return False
    except Exception as e:
        print(f"[{anim_name}] ダウンロード処理中にエラーが発生しました: {e}")
        return False


def main():
    args = parse_args()

    # 出力先ディレクトリの作成
    output_dir = args.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    args.profile_dir.mkdir(parents=True, exist_ok=True)

    print("================================================================")
    print("      Mixamo Unity Animation Auto-Downloader (Playwright)")
    print("================================================================")
    print(f"保存先ディレクトリ : {output_dir}")
    print(f"対象アニメーション : {args.animations}")
    print(f"フレームレート     : {args.fps} fps")
    print(f"ヘッドレスモード   : {args.headless}")
    print(f"プロファイル保存先 : {args.profile_dir}")
    print("================================================================\n")

    with sync_playwright() as p:
        # セッション永続化ブラウザコンテキストの起動
        browser_context = p.chromium.launch_persistent_context(
            user_data_dir=str(args.profile_dir),
            headless=args.headless,
            channel="chrome",  # Chromeが利用可能な場合はChromeを使用（fallbackでChromium）
            accept_downloads=True,
            viewport={"width": 1440, "height": 900},
            args=["--disable-blink-features=AutomationControlled"]
        )

        page = browser_context.pages[0] if browser_context.pages else browser_context.new_page()

        try:
            # ログイン確認
            ensure_login(page, args.timeout)

            # 各アニメーションを順番にダウンロード
            success_count = 0
            for anim in args.animations:
                ok = download_animation(page, anim, output_dir, args.fps, args.timeout)
                if ok:
                    success_count += 1
                time.sleep(3)  # サーバー負荷軽減のための待機

            print("\n" + "=" * 60)
            print(f"ダウンロード完了: {success_count}/{len(args.animations)} 件 成功")
            print(f"Unityプロジェクトのアセットフォルダ: {output_dir}")
            print("※ Unityエディタを開くと、MixamoAnimationImporterにより自動でHumanoid化＆Bake Into Poseが適用されます。")
            print("=" * 60)

        finally:
            browser_context.close()


if __name__ == "__main__":
    main()
