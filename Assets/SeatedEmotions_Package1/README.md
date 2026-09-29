# 座位・喜怒哀楽モーション

| FBX | 内容 | 長さ |
| --- | --- | --- |
| 01_Joy_Seated.fbx | 拳を上げ、両腕を広げて喜ぶ | 5秒 |
| 02_Anger_Seated.fbx | 拳を握り、前傾して怒る | 4秒 |
| 03_Sadness_Seated.fbx | うつむき、両手で顔を覆う | 6秒 |
| 04_Enjoyment_SeatedClap.fbx | 胸の前で4回拍手する | 5秒 |

30fps。FBXは骨格とアニメーションのみ。メッシュ・椅子・カメラは含まない。
手の向き修正版：レスト姿勢から掌と指の回転軸を算出し、手首の屈曲を30度以内（拍手は40度以内）に制限。掌の向きは前腕の回内・回外で調整。
既存の `Assets/X Bot@Sitting (2).fbx` の先頭姿勢を開始・終了に使用し、腰と脚を全フレーム固定。
提供された4枚のポーズ資料から動作を構成。奥行きとタイミングは制作時に補完。

`SeatedEmotions.blend` に4つのActionと確認用マネキン・椅子を収録。
`SeatedEmotions_Preview.mp4` は4種類を並べたプレビュー。個別MP4も同梱。
確認用マネキンは既存キャラクターの外見を再現するものではない。

UnityではFBXのRigをHumanoid / Create From This Modelに設定し、Avatarの割当を確認して利用する。
その場で再生する場合はRoot Transform Rotation / Position Y / Position XZのBake Into Poseを有効にする。
キャラクターの体格により、拍手と顔を覆う動作の接触位置は調整が必要になる場合がある。
Unityの既存シーン・Animatorへの組み込みと実キャラクターでの再生確認は未実施。

`validation.json` は生成時、`fbx_roundtrip_validation.json` はFBX再読込後の検証結果。
腰・脚の固定、開始終了姿勢、フレーム範囲を全フレーム検証。

Blender 5.2.1 を MCP の `execute_blender_code` 経由で操作して制作。
接続には [MCP for Blender](https://github.com/ahujasid/mcp-for-blender) を使用。
使用リビジョン: `8ce9f8d45be9370db420c9f6df521277f69819ab`。
制作スクリプト: `Tools/SeatedEmotions`。
