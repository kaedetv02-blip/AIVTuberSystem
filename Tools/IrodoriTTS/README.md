# Irodori-TTS ローカルサーバー

Unity のクロエ／ルル音声を生成するローカル GPU サーバーです。公式 Irodori-TTS-Server と、`v4.1-Small-MF` をローカルでINT8 weight-only量子化したチェックポイントを使用します。MeanFlowの4ステップ推論により、従来の40ステップ版より応答開始を短縮しています。

## 初回だけ

PowerShell で次を実行します。

```powershell
.\Tools\IrodoriTTS\Setup-IrodoriTTS.ps1
```

初回のモデル取得・量子化には時間とディスク容量が必要です。クロエは、ユーザー採用の「かっこいい高校生の低音イケボ」候補を発話区間ごとに分割した3参照を使用します。ルルは会話中の長い無音を防ぐため、約10秒のスタジオ参照1本を使用します。別話者の再生成音声は混ぜません。固定seedは `10418`、ルルは `7202` です。`Server/voices/voices.json` がUnityで使用する `kuroe` / `ruru` のvoice IDへ割り当てます。サーバー起動時にモデルを先読みするため、`Application startup complete` が表示されてからUnityをPlayしてください。

## Unityからの自動起動

初回セットアップ後は、Unity Editorを開くとIrodori-TTSのモデルをバックグラウンドで先読みします。準備前にPlayした場合は、`/health` が応答するまでPlay開始を保留します。Play終了後もサーバーを維持し、次回Playではモデルを再読込しません。Unityが起動したサーバーはEditor終了時に停止します。Unity Consoleで `[Irodori-TTS]` の起動ログを確認できます。

## 手動起動

```powershell
.\Tools\IrodoriTTS\Start-IrodoriTTS-Background.ps1
```

モデルの読み込み完了まで待ってから終了し、その後も非表示のバックグラウンドプロセスとして動作します。ログは `Tools/IrodoriTTS/runtime` に保存されます。

## 確認

```powershell
Invoke-WebRequest http://127.0.0.1:8088/v1/audio/speech `
  -Method Post -ContentType "application/json" `
  -Body '{"model":"irodori-tts","input":"こんにちは、クロエです。","voice":"kuroe","response_format":"wav"}' `
  -OutFile kuroe-test.wav
```

GTX 1060 は BF16 をサポートしないため、量子化対象外レイヤーと codec は FP32 に設定しています。モデル本体の対象ウェイトは INT8 のままです。

`Start-IrodoriTTS.ps1` は次の設定でサーバーを起動します（`Server\.env` でチェックポイントを指定している場合はそちらを優先）。

- `models\Irodori-TTS-v4.1-Small-MF\int8-weight-only\model.safetensors`（MeanFlow 4ステップ）を使用。未作成の場合は HF の `Aratako/Irodori-TTS-v4.1-Small-MF` を取得します。
- `IRODORI_PRELOAD=true` と `IRODORI_WARMUP_VOICES=["kuroe","ruru"]` で、モデル読み込みとクロエ・ルルの試し合成を終えてから `/health` に応答します（初回の台詞が待たされません）。
- 1行ごとの所要時間はログの `speech synthesis completed: elapsed=… audio_seconds=…` で確認できます。`elapsed` が `audio_seconds` より長いと、先読みしていても会話に間が空きます。
