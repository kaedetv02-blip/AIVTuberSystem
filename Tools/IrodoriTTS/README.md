# Irodori-TTS ローカルサーバー

Unity のクロエ／ルル音声を生成するローカル GPU サーバーです。公式 Irodori-TTS-Server と、`v4.1-Small-MF` をローカルでINT8 weight-only量子化したチェックポイントを使用します。MeanFlowの4ステップ推論により、従来の40ステップ版より応答開始を短縮しています。

## 初回だけ

PowerShell で次を実行します。

```powershell
.\Tools\IrodoriTTS\Setup-IrodoriTTS.ps1
```

初回のモデル取得・量子化には時間とディスク容量が必要です。クロエは `Server/voices/kuroe.mp3`、ルルは `Server/voices/voices.json` にまとめた複数の参照クリップを使用します。サーバー起動時にモデルを先読みするため、`Application startup complete` が表示されてからUnityをPlayしてください。

## 毎回の起動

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
