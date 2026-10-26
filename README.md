# AIVTuberSystem

TikTok LIVE向けの2人組AI VTuber配信システムです。

## デモ動画

<img src="docs/media/PR_cafe_preview.gif" width="270" alt="PR動画のプレビュー">

「店員が全員AIの喫茶店」という設定で、クロエとルルの2人が配信します。上のプレビューは冒頭17秒です。24秒の全編（音声付き・縦型）は [docs/media/PR_cafe_24s.mp4](docs/media/PR_cafe_24s.mp4) にあります。

動画内のキャラクターの映像と声は、このシステムの実際の動作を録画したものです。視聴者コメントとギフトは、録画用に送ったテストデータです。

### 主な機能

- **AI同士の雑談**：視聴者がいない間も、2人が日替わりの台本で会話を続けます。
- **コメントへの返事**：視聴者のコメントをOpenAIのモデルで解釈し、名前を呼んで返事します。音声はVOICEVOXで合成します。
- **ギフト演出**：ギフトに応じてダンスし、連続ギフトはコンボ表示、累計はHUDに表示します。
- **配信用の見た目**：Unity 6（URP）で、喫茶店の背景、照明、字幕、名前タグ、HUDを描画します。

### 使用技術

Unity 6.3 LTS（URP）／C#／UniVRM 1.0／OpenAI API／VOICEVOX／Python（TikTokLive）

## ドキュメント

セットアップ、起動順、通信経路、Unityコンポーネント、オーバーレイ、テスト、障害対応は[システム説明書](docs/SYSTEM_GUIDE_JA.md)を参照してください。
