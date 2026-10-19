# AIVTuberSystem システム説明書

最終更新: 2026-09-14  
対象Unity: Unity 6.3 LTS (`6000.3.20f1`) / URP

このプロジェクトは、2人のAI VTuber「クロエ」と「ルル」がTikTok LIVEのコメント・ギフトに反応し、音声・字幕・アニメーション・オーバーレイを出力するUnity配信システムです。配信の進行は休憩・雑談・ダンスと、氷板サバイバルのゲームフェーズを時間で切り替えます。

この説明書は、プロジェクト固有の実装と運用対象を説明します。導入済みの第三者アセットは末尾に用途だけを記載し、個別の操作は各アセットの公式説明書を参照してください。

## 1. 全体構成

```mermaid
flowchart LR
  TikTok[TikTok LIVE] --> Bridge[Python TikTok Live Bridge]
  Bridge -->|POST :8080/tiktok/| Http[UnityHttpServer]
  Http --> AI[AIManager]
  AI --> OpenAI[OpenAI: 通常チャット]
  AI --> Voice[Voice Box (VOICEVOX) :50021]
  AI --> Avatar[アバター・字幕・表情・ダンス]
  AI --> Status[配信ステータス]
  Phase[PhaseManager] --> Ice[IceSurvivalManager]
  Phase --> Timer[PhaseTimerUI]
  Trend[Python 日次台本生成] --> Idle[IdleConversationLibrary]
  Idle --> AI
```

Unityは配信演出とイベント処理を担当します。TikTokへの接続はUnityから分離したPythonプロセスが担当し、ローカルHTTPでUnityへ渡します。これによりTikTok接続の再試行やPython依存関係の更新が、Unityのシーン実行へ直接影響しません。

## 2. 配信開始時の手順

### 必須の起動順

1. VOICEVOX（Voice Box）を起動します（既定で `http://127.0.0.1:50021` で稼働）。
2. Unityで `Assets/Scenes/SampleScene.unity` を開きます。Unityメニュー「AIVTuber > 音声 > Voice Box 接続テスト」から接続を確認できます。`UnityHttpServer` は既定で `127.0.0.1:8080` を待ち受けます。
3. `Tools/TikTokLiveBridge/config.example.json` をコピーして `config.json` を作成し、TikTokアカウント・共有トークン・ギフト割当を設定します。`config.json` はGit管理しません。
4. `Tools/TikTokLiveBridge` の仮想環境で `tiktok_live_bridge.py` を起動します。Unityの `/status/` が応答してからTikTok LIVEへ接続します。
5. UnityのGameビューを配信映像として取り込みます。ギフト案内とミニゲーム進行はUnity内HUDで表示されるため、ブラウザソースは不要です。

### 配信前のUnity Inspector設定

`SampleScene` の `AIManager` を選択して、少なくとも次を確認します。

| 設定 | 用途 |
| --- | --- |
| `openAiApiKey` / `openAiChatModel` | 視聴者コメント、日次雑談台本、英語字幕のAI生成。既定モデルは `gpt-6-luna`。 |
| `voicevoxUrl`、`kuroeSpeakerId`、`ruruSpeakerId` | Voice Boxの接続先と話者ID。クロエ: `47`、ルル: `58`。 |
| `kuroeAnim` / `ruruAnim` | 2人のAnimator。 |
| `kuroeAudio` / `ruruAudio` | 各キャラクターの発話用AudioSource。 |
| `enableIdleConversation` | 無イベント時の2人雑談を有効にするか。 |

`UnityHttpServer` の `bridgeSharedSecret` と、Pythonブリッジの `shared_secret` は同じ値にします。空欄ならローカル接続を許可しますが、配信時は設定してください。

## 3. ランタイムシステム

### 3.1 AI会話・音声・字幕 — `AIManager`

ファイル: `Assets/AIManager.cs`

プロジェクトの会話中枢です。受信したコメントとギフトをキューで処理し、会話・演出・音声を順番に制御します。

- 通常コメントはOpenAIへ送り、クロエまたはルルの返答を生成します。SSEストリーミングを有効にすると、文単位でVoice Box合成を先行させます。
- Voice Boxで音声を合成・再生し、字幕、リップシンク、表情、話者色を同期します。読み辞書は音声だけに適用され、字幕本文は変えません。
- ギフトは `Kuroe_Gift`、`Ruru_Gift`、`Both_Gift` としてキューへ入り、コイン加算、画像・SE演出、感謝応答、ダンスを処理します。
- ギフト・チャット処理中は待機雑談を止め、処理後に設定した待ち時間を経て再開します。
- ダンスのアニメーション名とBGM配列は同じ順序で設定します。単独ダンス時は必要に応じてメインカメラを対象キャラクターへ向けます。
- 字幕は `StreamCanvas` 上に生成されます。話題表示、英語字幕、話者別グラデーション、位置プレビューをInspectorで調整できます。

OpenAI APIキーはシーン・共有リポジトリへ保存せず、`OPENAI_API_KEY` またはローカル専用の `config.json` で設定してください。

### 3.2 会話記憶 — `IdleConversationLibrary` / `LongTermMemoryRag`

ファイル: `Assets/IdleConversationLibrary.cs`, `Assets/LongTermMemoryRag.cs`

短期記憶は視聴者ごとの直近会話と、直近の2人雑談をAI応答の参考として渡します。設定により視聴者会話履歴をローカルPCへ保存できます。

長期記憶は、TikTokの視聴者IDごとに、名前・趣味・好み・明示的に残すべき思い出をローカルのベクトル索引へ保存します。通常の全コメント本文を長期保存する用途ではありません。`longTermMemoryMaximumMegabytes`、`longTermMemoryMaximumEntries`、検索件数、関連度しきい値で上限を調整します。

### 3.3 TikTok受信HTTPサーバー — `UnityHttpServer`

ファイル: `Assets/UnityHttpServer.cs`

Unity内で `127.0.0.1:8080` を待ち受けます。外部公開用サーバーではありません。受信はバックグラウンドスレッド、Unityオブジェクトの操作はメインスレッドのキューで行います。

| エンドポイント | 用途 |
| --- | --- |
| `GET /status/` | Unityの起動・配信状態をJSONで返す。TikTokブリッジの事前確認に利用。 |
| `POST /tiktok/` | Pythonブリッジからコメント・ギフトを受ける。成功時は `202 Accepted`。 |
| `OPTIONS /*` | CORSのプリフライト応答。 |

`POST /tiktok/` には `Content-Type: application/json` を付けます。共有トークンを設定した場合は `X-AIVTuber-Token` も必要です。受け付けるイベント種別は `comment` と `gift` です。イベントIDによる重複除外と、本文・件数の上限チェックがあります。

### 3.4 TikTok LIVEブリッジ — Python

ファイル: `Tools/TikTokLiveBridge/tiktok_live_bridge.py`  
説明書: `Tools/TikTokLiveBridge/README.md`

`TikTokLive` ライブラリでTikTok LIVEのコメント・ギフトを受信します。コメントはユーザー名・安定ID・本文・アバターURLを、ギフトはギフト名・個数・コイン数・アクションをUnityへ正規化して送ります。

- 連続ギフトは途中イベントを送りません。確定した合計だけを送ります。
- `gift_actions` にないギフトは既定で `Both_Gift` となり、2人ダンスとして扱います。
- 利用できるアクションは `Kuroe_Gift`、`Ruru_Gift`、`Both_Gift` の3つです。
- 接続断時は設定した間隔で再接続します。ログは `Tools/TikTokLiveBridge/tiktok_live_bridge.log` に残ります。
- `TikTokLive` は非公式ライブラリです。TikTok側仕様の変更で接続できなくなる場合があります。

### 3.5 配信フェーズ — `PhaseManager` / `PhaseTimerUI` / `GiftRouter`

ファイル: `Assets/Scripts/PhaseManagement/`

`PhaseManager` は `RestPhase` と `GamePhase` を交互に切り替えます。既定の自動セットアップ値は休憩90秒、ゲーム180秒で、Play開始時は休憩から始まります。

| フェーズ | 目的 | 氷板サバイバル |
| --- | --- | --- |
| `RestPhase` | 雑談・ダンス・休憩 | `StopAndResetGame()` を呼び、盤面とキャラクターを戻す。 |
| `GamePhase` | 対決・ゲーム進行 | `StartGame()` を呼び、氷板を開始する。 |

`PhaseManager` は `OnPhaseChanged`、`OnGamePhaseStarted`、`OnRestPhaseStarted`、`OnTimerTick` を公開します。外部機能はこれらを購読して連携します。`Pause()`、`Resume()`、`SkipCurrentPhase()`、`SwitchPhase()` は運営制御用です。

`PhaseTimerUI` は残り時間と進行率を画面上部の円形ゲージ・テキストへ表示します。

`GiftRouter` は別系統のフェーズ連携用ルーターです。ゲーム中は上半身レイヤーの `GiftHit`、休憩中は `DanceTrigger` と `DanceId` をAnimatorへ送ります。バラ・TikTokギフト用Prefabを指定すれば、キャラクターの着弾アンカーに3D演出を出します。

### 3.6 ミニゲーム「氷板サバイバル」 — `IceSurvivalManager`

ファイル: `Assets/IceSurvival/IceSurvivalManager.cs`

現在の配信版は上下2分割カメラ（上: クロエ、下: ルル）で、各画面の上部にその話者の英語字幕を表示します。字幕Canvasは画面全体を基準に配置し、上側Cameraの `pixelRect` による二重縮小を避けています。

爆弾ギフトは床と画面演出へ作用します。キャラクターには盤面中央向きの水平速度（最大1.8 m/s）と小さな上向き速度だけを与えるため、ラグドールの強い横方向速度でステージ外へ飛び出しません。

音源は `Assets/Audio/Stream/` に置き、次のように自動配線されます。

- 爆発: `roblox-explosion-sound.mp3`
- ミニゲーム: `Hitman.mp3`
- 雑談: `Scheming Weasel Faster.mp3`

BGMはメモリ使用量を抑えるStreaming、爆発音は遅延を抑えるDecompress On Loadとしてインポートします。`EnvironmentController` がフェーズ移行時にBGMをクロスフェードします。
フェーズ用BGMが設定されている場合、`AIManager` の旧 `lobbyBGM` はAwakeで停止されます。これによりScheming Weasel Fasterとの二重再生を防ぎます。爆発ParticleSystemは停止してからDuration等を設定するため、爆発のたびに同じParticleエラーが連続発生しません。

現在は20層の円形六角アリーナです。上層から開始し、赤く警告された足場が崩れるたびに下層へ落ちながら、10分間の生存を競います。`Layer Count`、`Layer Height`、`Hex Radius`、`Arena Radius` はInspectorから調整できます。

- `StartGame()` は全層を生成し、2人を最上層の左右へ配置してカウントダウンを開始します。
- 赤い警告、段階的な足場崩落、マグマ、層表示、勝敗表示をランタイムで管理します。
- TikTokギフトの爆弾は対象の頭上へ落下し、周囲の床、爆発VFX、効果音、カメラシェイクを発生させます。
- `StopAndResetGame()` は進行中の処理とラグドール状態を止め、生成したアリーナを解放します。
- `IsRunning`、`RoundElapsed`、`RemainingTileCount`、`GetPlayerLayer()` を表示・外部連携から参照できます。

`Tools/AIVTuber/Ice Survival/Upgrade Scene` を実行すると、`IceSurvivalBoard`、フェーズ制御、分割カメラ、HUD、音源を `SampleScene` へ配置・接続します。Play中は同メニューの `Start Game Now` と `Return to Chat` で即時確認できます。

### 3.7 日次雑談台本・英語字幕 — Trend Idle Script Generator

フォルダ: `Tools/TrendIdleScriptGenerator/`  
ランチャー: `Assets/TrendIdleScriptGeneratorRuntimeLauncher.cs`

配信開始時に、雑学ネタ帳の当日の記念日を元にGPT-6 Lunaで2人の雑談台本を生成します。生成処理はUnity外のPythonで走り、検証済みのJSONだけを原子的に書き込みます。待機雑談で再生するのは生成された記念日台本と配信機能紹介台本だけです（Unity同梱のローカル台本は廃止）。

- 設定の雛形は `config.example.json`。実運用用の `config.json` はローカル専用です。
- 日次台本と英語字幕もOpenAI APIの `gpt-6-luna` で生成します。視聴者ID、会話履歴、ギフト、長期記憶はこの処理へ送りません。
- 生成した台本は `persistentDataPath/aivtuber-trend-idle-scripts.archive.json` に最大50本まで保存し、超過分は古い台本から削除します。再生用キャッシュ `aivtuber-trend-idle-scripts.json` には当日分と過去分（合計最大50本）が入ります。
- 旧形式（schemaVersion 18以前）のキャッシュと旧バックアップ `aivtuber-trend-idle-scripts.backup.json` は、ジェネレーター起動時に自動で削除されます。
- キャラクター設定: クロエはダウナー系（眠そうで気だるげ、低テンションでぼそっと核心を突く）。ルルはメスガキ（生意気に煽ってからかう、言い返されるとムキになる）。プロンプトは `trend_idle_script_generator.py` の `build_script_prompt` にあります。

### 3.8 配信用UI・ビジュアル・アバター補助

| コンポーネント | 主な役割 |
| --- | --- |
| `LiveStatusHud` | LIVE表示、点滅ドット、時計、タイムゾーンを画面へ表示。 |
| `TopicFrameImageController` | 会話話題に応じた画像枠を制御。Google Custom Search APIキーと検索エンジンIDを設定すると画像検索を利用できる。 |
| `StreamingVisualEnhancer` | キャラクター向け三点照明、Bloomなど配信向けの見た目を構成。 |
| `CharacterBreathingMotion` | 胸・肩・首に呼吸と微細な揺れを加える。`AIManager` から構成される。 |
| `SimpleLipSync` | AudioSourceの音量からブレンドシェイプを動かす簡易リップシンク。 |
| `CharacterMover` | Animator状態に応じて、中央・座席へキャラクターを移動させる。 |
| `RuruPhoneDrinkAfk` | ルルのAFKアニメーション中にスマートフォンと飲料缶を手へ表示。`RuruPhoneDrinkAfkPoseSettings` にPlay Mode中の調整値を保存できる。 |
| `Room2LightingRuntime` / `Room2RuntimeAnchor` | Room 2背景の照明と実行時配置を補助する。 |
| `CampsiteDayBackground` | キャンプ場背景を実行時に扱う。 |

## 4. Unity内HUD

`UnityGiftGuideHud` が休憩・雑談・ダンス中のギフト案内を画面中央右に表示します。氷板サバイバルの開始中は、この領域を `IceSurvivalArenaView` のミニゲームHUDが使用します。配信ではUnityのGameビューをそのまま取り込むため、Nodeオーバーレイサーバー、トンネル、ブラウザソースは不要です。

## 5. エディタ自動化とアセット管理

`Assets/Editor/` のスクリプトは、シーンのセットアップ、背景・照明、Room 2、ダンスパック、Mixamoアニメーション、URPマテリアル、TikTokブリッジの起動・ビルド同梱などを補助します。

特に `PhaseSystemSceneSetup` は `SampleScene` を自動編集して保存します。自動配置ツールを使う前には、必ずGitコミットまたはシーンの複製を作ってください。

## 6. テスト

氷板サバイバルのPlay Modeテストは次の場所にあります。

- テスト: `Assets/Tests/PlayMode/IceSurvivalPlayModeTests.cs`
- テストアセンブリ: `Assets/Tests/PlayMode/IceSurvival.PlayModeTests.asmdef`
- 実装アセンブリ: `Assets/IceSurvival/IceSurvival.Runtime.asmdef`

Unityの **Window → General → Test Runner → PlayMode** から `IceSurvivalPlayModeTests` を実行します。テスト実行時は一時テストシーンへ移るため、Gameビューに `No cameras rendering` が表示されることがありますが正常です。結果は `C:/Users/kaede/AppData/LocalLow/DefaultCompany/AIVTuberSystem/TestResults.xml` に保存されます。

Play Modeテストでは、積層ステージ生成・停止時の解放・爆発速度が盤面中央向きで上限内に収まることを検証します。PowerShellから隔離テストプロジェクトを作って実行する補助スクリプトは `Tools/IceSurvivalTests/Run-Tests.ps1` です。設定詳細は `Tools/IceSurvivalTests/README.md` を参照してください。

## 7. 障害時の確認表

| 症状 | 最初に確認する場所 |
| --- | --- |
| TikTokコメント・ギフトが届かない | UnityがPlay中か、`http://127.0.0.1:8080/status/`、Pythonブリッジのログ、共有トークン。 |
| ギフトは届くが想定キャラが動かない | `config.json` の `gift_actions`、`AIManager` のAnimator・ダンス名、`GiftRouter` のCharacterSlot。 |
| 発話しない | Voice Box (VOICEVOX) が `:50021` で起動しているか、話者ID、AudioSource、ConsoleのHTTPエラー。 |
| AI応答が出ない | OpenAI APIキー・モデル名・ネットワーク、ConsoleのAPI応答。 |
| 待機雑談が始まらない | `enableIdleConversation`、ギフト・チャット後の待機秒数、台本アセットの存在。 |
| Unity内HUDが表示されない | UnityがPlay中か、Gameビューを配信映像として取り込んでいるか、Consoleのコンパイルエラー。 |
| 氷板が始まらない | `PhaseManager` の現在フェーズ、`autoControlIceSurvival`、`IceSurvivalManager` の床プレハブ・2人のTransform。 |
| Test Runnerでテストが見えない | PlayModeタブ、`IceSurvival.PlayModeTests.asmdef`、UnityのAssets Refresh。 |

## 8. 主要な保存先と秘密情報

| 種別 | 場所 | 扱い |
| --- | --- | --- |
| Unityシーン | `Assets/Scenes/SampleScene.unity` | 変更前に保存・レビューする。 |
| TikTokブリッジ設定 | `Tools/TikTokLiveBridge/config.json` | ローカル専用。共有トークンを含む。 |
| 日次台本設定 | `Tools/TrendIdleScriptGenerator/config.json` | ローカル専用。OpenAI APIキーを含み得る。 |
| TikTokブリッジログ | `Tools/TikTokLiveBridge/tiktok_live_bridge.log` | ローテーションされる。公開しない。 |
| 日次台本ログ | `Tools/TrendIdleScriptGenerator/*.log` | ローテーションされる。公開しない。 |
| テスト結果 | `C:/Users/kaede/AppData/LocalLow/DefaultCompany/AIVTuberSystem/TestResults.xml` | ローカル結果。 |
| 長期記憶・会話履歴 | `Application.persistentDataPath` 配下 | 視聴者情報を含み得るため、バックアップ・公開時に注意する。 |

## 9. 導入済みの第三者コンポーネント

| コンポーネント | このプロジェクトでの用途 |
| --- | --- |
| UniVRM / UniGLTF | VRMアバター・glTFの読み込みと表情制御。 |
| lilToon | アバター・モデルのトゥーンシェーダー。 |
| URP / Post Processing | 配信画面のライティング・Bloomなど。 |
| TextMesh Pro | 字幕、タイマー、UIテキスト。 |
| Unity Dance Pack / Mixamoアニメーション | ダンス・移動アニメーション。 |
| USharpVideo / UdonSharp / VRCBilliardsCE | インポート済みの外部アセット。現在のAI配信の中核フローには直接含まれないものもある。 |

## 10. 変更時の原則

- TikTok API、OpenAIのキーや共有トークンは公開リポジトリ・配信画面・ログへ出さない。
- UnityのHTTP受信はlocalhostに限定したままにする。外部からの受信が必要なら、認証と公開範囲を別途設計する。
- `AIManager` は会話・音声・ギフト演出をまとめて扱うため、変更後は通常コメント、各ギフト、待機雑談、ダンスを順に確認する。
- フェーズやミニゲームを追加するときは、`PhaseManager` のイベントを使って疎結合に接続し、既存のクラスへ直接依存を増やさない。
- エディタ自動セットアップはシーンを保存するため、実行前後の差分を確認する。
