# TikTok LIVE ブリッジ

PythonでTikTok LIVEのコメント／ギフトを受信し、UnityのローカルHTTPサーバーへ正規化したJSONをPOSTします。TikTok依存をUnityプロセスから分離するため、接続断・依存関係の更新・再起動をUnityに影響させずに扱えます。

## 初回設定

1. Unityの対象GameObjectにある `UnityHttpServer` の `Bridge Shared Secret` にランダムな文字列を設定します。
2. `config.example.json` を `config.json` として複製し、`unique_id`、`shared_secret`、`gift_actions` を設定します。`gift_actions` のキーは、実際にログに出るTikTokのギフト名と完全一致させます。
3. PowerShellで以下を実行します。

```powershell
cd C:\Users\kaede\AIVTuberSystem\Tools\TikTokLiveBridge
py -3.10 -m venv .venv
.\.venv\Scripts\python -m pip install -r requirements.txt
.\.venv\Scripts\python .\tiktok_live_bridge.py --config .\config.json
```

Python 3.10以上が必要です。`TikTokLive` 6.6.6を固定しています。ライブラリの更新時は、配信前にコメント・単発ギフト・連続ギフトを必ず検証してください。

## Unity側の受信API

`UnityHttpServer` は以下を提供します。

- `GET http://localhost:8080/status/` — 既存のOBSオーバーレイ用ステータス。
- `POST http://localhost:8080/tiktok/` — ブリッジからのコメント／ギフト受信用。

POSTは `Content-Type: application/json` と、Unity側で設定した場合は `X-AIVTuber-Token` ヘッダーを必要とします。リスナーのバックグラウンドスレッドではJSON本文を受け取るだけにして、Unityのメインスレッドでキューを処理します。

コメント例:

```json
{
  "type": "comment",
  "eventId": "comment:12345",
  "userName": "リスナーA",
  "comment": "ルルちゃん頑張って！",
  "avatarUrl": "https://..."
}
```

ギフト例:

```json
{
  "type": "gift",
  "eventId": "gift:67890",
  "userName": "ギフト太郎",
  "giftName": "Rose",
  "action": "Ruru_Gift",
  "repeatCount": 3,
  "avatarUrl": "https://..."
}
```

利用可能な `action` は以下です。

| action | Unityでの処理 |
| --- | --- |
| `Kuroe_Gift` | クロエのダンス／ポイント |
| `Ruru_Gift` | ルルのダンス／ポイント |
| `Both_Gift` | 2人ダンス／ポイント |

`gift_actions` に登録されていないギフトは、常に `Both_Gift`（2人ダンス）として処理されます。したがって、TikTok・バラ・ドーナツ・パフェだけを個別登録し、それ以外は設定を追加せずに利用できます。

連続ギフトはTikTokLive側で中間イベントを無視し、確定時の `repeatCount` を1件としてUnityへ送ります。Unityはその回数をスコア・トップギフター貢献度に反映しますが、キャラクター演出は1回にまとめます。

## 運用上の注意

- 受信エンドポイントは `localhost` のみです。外部ネットワークへ公開しないでください。
- `shared_secret` はGit管理に入れないでください。`config.json` はローカル専用です。
- `TikTokLive` は非公式・リバースエンジニアリング由来のライブラリです。TikTok側の変更で接続仕様が変わる可能性があります。安定運用が必須の場合は、ライブラリ自身が案内する商用WebSocket APIなどの管理型サービスを評価してください。
