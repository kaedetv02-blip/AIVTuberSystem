# Mixamo Animation Auto-Downloader

Playwrightを使用してMixamo (https://www.mixamo.com) からUnity用のアニメーションFBXを自動ダウンロードするツールです。

## セットアップ

```bash
cd Tools/MixamoDownloader
pip install -r requirements.txt
playwright install chromium
```

## 使い方

### 1. 初回実行（手動ログイン）
初回実行時はブラウザが立ち上がります。Adobeアカウントでログインを行ってください。
ログイン情報は `.browser_profile` に自動保存されるため、次回以降はログインが自動化されます。

```bash
python mixamo_downloader.py -a "Cheering" "Hit Reaction"
```

### 2. ヘッドレス実行（完全自動）
ログインプロファイル作成後は、画面を表示せずにバックグラウンドでダウンロード可能です。

```bash
python mixamo_downloader.py -a "Cheering" "Hit Reaction" "Dancing" --headless
```

### 3. Unityへのインポート
ダウンロードされたFBXは、Unityプロジェクトの `Assets/Animations/Mixamo/` に保存されます。
Unityエディタがファイルを検知すると、`Assets/Editor/MixamoAnimationImporter.cs` によって以下が自動設定されます：
- **Animation Type**: `Humanoid`
- **Root Transform Rotation**: `Bake Into Pose` = true
- **Root Transform Position (Y)**: `Bake Into Pose` = true
- **Root Transform Position (XZ)**: `Bake Into Pose` = true
- **Loop Time**: true
