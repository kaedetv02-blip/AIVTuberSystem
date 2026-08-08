//--------------------------------------------
//LMArt - Stylized Environment Kit / Campsite
//LittleMarsh CG ART
//--------------------------------------------

Update 2024.02 / サンプルシーンの一部の地面にコライダーを設定しました。
Update 2024.08 / シェーダーを最適化しました。また、モデルのライトマップ用UVを展開しました。
Update 2024.09 / モデルのZ軸の向きを変更しました。
Update 2025.04 / シェーダーで一部エラーが出ていたのを修正しました。

キャンプサイトの3Dモデルです。
ワールドを構成するためのパーツ素材として活用できます。

UnityPackageをご確認ください。
対応するUnityバージョンは、2019.4.26 以降を推奨しています。




■インポート手順
Assets>ImportPackage>CustomPackage>
ダウンロードしたunitypackageを選択して開くと、データがインポートされます。


■データについて
インポートすると、Assetsフォルダ直下に「LMArt-StylizedEnvironmentKit」フォルダが作成されます。
Assets>LMArt-StylizedEnvironmentKit>Campsiteフォルダの階層にそれぞれのデータが格納されています。

Assets>LMArt-StylizedEnvironmentKit>Campsite>Scenes
に以下の3つのシーンデータがあります。

「ShowCase.unity」：各パーツ一覧
「Campsite_day.unity」：昼のシーン
「Campsite_night.unity」：夜のシーン


■Unity設定について
以下の設定にするとスクリーンショットと同じ設定になります。

ProjectSettings>Player>Other Settings>Rendering
-Color Space: Linear

ProjectSettings>Quality
-PixelLightCount: 16
-ShadowDistance: 64
-ShadowCascades: FourCascades

※Unityバージョンによってはライトマップの見た目が崩れていることがあります。
その場合は再度ベイクし直してください。
ライトマップの設定については添付の画像を参考にできます。

Unityのポストプロセスでブルームを適用すると良い見た目になります。
ポストプロセスの設定ファイルもUnityPackageに含まれています。


1) シーン
-ShowCase
テント、インテリア、エクステリアなどの各パーツが配置されています。

-Campsite_day
キャンプサイトの昼の様子です。
Baked IndirectモードのNonDirectionalでライトマップがベイクされています。

-Campsite_night
キャンプサイトの夜の様子です。
Baked IndirectモードのNonDirectionalでライトマップがベイクされています。


2) シェーダーの詳細
-VertexBlending
頂点カラーの赤、緑、青、を使用してテクスチャをブレンドしています。 
テクスチャのアルファチャンネル(高さマップを格納)はブレンド用に使用します。
ライトマップに対応されています。

-NatureLeaves
植物の葉などに使用するシェーダーです。
風のアニメーションが組み込まれています。
頂点カラーの赤で風のアニメーションのウエイトを設定できます。
両面描画になっています。
ライトマップに対応されています。

-TranslucentFabric
光で布などが透けている様子を表現するために使用するシェーダーです。
光が透けている様子はRealtimeかMixedに設定されたライトがある場合に反映されます。
ライトマップに対応されています。

-SimpleArt
Albedo,Normal,Specular,Reflectionを組み合わせることのできるシンプルなシェーダーです。
ライトマップに対応されています。


3) レンダリングについて
Built-In Render Pipeline
Forward rendering
linear color space


4) モデルとテクスチャ
モデルのライトマップ用UVを展開済みです。ライトマップにベイクする場合は「Generate Lightmap UVs」にチェックを入れる必要はありません。

ポリゴン数
-Tent: 約10000~14000 Tris
-Interior: 約60~5000 Tris
-Exterior: 約92~2000 Tris

テクスチャ解像度
-Tent: 4096x4096
-Interior: 2048x2048/1024x1024など
-Exterior: 2048x2048/1024x1024など
-Ground: 1024x1024
-Skybox: 12288x2048


5) ライセンス
コンテンツは商用利用も可能です。
ライセンス表記は必要ありません。
だたし、コンテンツ(変更されているかどうかに関係なく)を単独で、またはテクスチャパック、マテリアル、シェーダー、モデルで販売または配布することは許可されていません。
