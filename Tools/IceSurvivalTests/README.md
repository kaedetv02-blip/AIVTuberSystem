# 氷板サバイバル

実装: `Assets/IceSurvival/IceSurvivalManager.cs`

## シーン設定

1. `IceSurvivalManager` の `Layer Count`（既定20）、`Layer Height`、`Hex Radius`、`Arena Radius` で積層六角アリーナを調整します。
2. `Character 1 / 2` に2人のRigidbodyルートを指定します。
3. `Magma Y` は敗北判定、`Destroy Below Y` は落下床の破棄位置です。
4. `Tile Material` と `Magma Material` で外観を設定します。
5. `Explosion Sound` には `Assets/Audio/Stream/roblox-explosion-sound.mp3` を指定します。

通常は `Tools/AIVTuber/Ice Survival/Upgrade Scene` がSampleSceneを自動設定します。

## 外部からの操作

```csharp
// SerializeField等で参照を受け取る。PhaseManagerへの依存はありません。
iceSurvival.StartGame();
iceSurvival.StopAndResetGame();

// 敗北者は0 = Character 1、1 = Character 2。通知時点でリスポーン済み。
iceSurvival.CharacterDefeated += OnCharacterDefeated;
// 購読元のOnDisable等で解除します。
iceSurvival.CharacterDefeated -= OnCharacterDefeated;
```

- 初回開始／リセット時にN×N枚を生成します。落下して破棄位置に達した床は無効化後にDestroyし、座標だけ保持します。リセット時に不足分を再生成し、残存床は再利用します。実行中の `StartGame()` の重複呼び出しは無視します。
- `Collapse Interval` 秒待機 → `Warning Duration` 秒の赤い発光明滅 → 未落下の1枚をランダムに落とす、を繰り返します。`Blink Interval` は明→暗の片道時間で、コルーチンから対象床の色とEmissionだけを滑らかに補間します。共有元マテリアルは変更しません。
- 落下間隔は待機と予告の合計です。既定3秒＋1.5秒では全64枚の崩落まで約288秒です。180秒のGamePhaseで全床を崩したい場合は合計を2.8秒以下に調整してください。時間は `Time.timeScale` に従います。
- 旧 `defeatHeight` は使わず、Y座標がマグマ面（既定値-10）以下になるとリスポーンし、直線速度・角速度をゼロにします。旧シーンの-5設定は新判定へ引き継ぎません。Unity 6では `linearVelocity`、旧版では `velocity` を使用します。
- 敗北通知は1人につき1ラウンド1回です。その後再び落ちた場合もリスポーンします。全床落下後もキャラクター監視は続きます。勝敗集計やラウンド終了は外部側で判断し、必要ならイベント内で `StopAndResetGame()` を呼べます。
- リセットするとコルーチンを停止し、全床の位置・回転・色・発光・速度を復元して `isKinematic = true` にします。キャラクターもリスポーンし、敗北状態と経過時間をクリアします。`Grid Size`、`Tile Spacing`、床プレハブの変更はリセット時に盤面を作り直して反映します。
- 無効化時はコルーチンを停止し、残存床とキャラクターを戻します。無効化・破棄中には床を再生成せず、次の開始／明示リセットで補います。管理コンポーネント破棄時は生成床・マグマ・専用マテリアルを解放します。
- `IsRunning`、`ElapsedTime`、`RemainingTileCount`、`GridSize`、`MagmaSurface`、`DefeatHeight` を外部から参照できます。予告中の床は残り枚数に含まれます。

## 検証

```powershell
& Tools/IceSurvivalTests/Run-Tests.ps1
```

既存のローカルPackageCacheとUnity 6000.3.20f1を使い、一時ディレクトリに独立したテスト用プロジェクトを作ります。実行ログとNUnit XML結果の保存先を表示します。

Play Modeテストでは、積層六角ステージの生成と停止時の解放に加え、爆発時の水平速度が必ず盤面中央を向き、上限を超えないことを検証します。

Unity 6000.3.20f1の隔離プロジェクトで、アリーナ生成・停止時の解放・爆発速度の方向と上限を検証します。
