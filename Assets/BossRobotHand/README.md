# BossHandTest

Unity 6000.4.2f1 の Built-in Render Pipeline 用です。`Assets/BossRobotHand/Scenes/BossHandTest.unity` を開いて Play を押します。

- **Pose** で回転・拡大・鏡映・15関節の曲げ角度を調整します。関節を動かすと Manual に切り替わります。角度の上限は各関節の Open と Grip の間です。
- **Motion** で Open、Grip、Hover、Punch、Slam、Sweep、Grab、Point、Idle、Snapを選びます。一時停止、先頭から再生、速度、ループと時刻の指定ができます。
- **Render** で 64/128/256/512/1024px、外周・内部の輪郭、陰影3〜5段階、減色、発光を切り替えます。左右それぞれに設定できます。
- **Display** で比較、3D、ピクセル、片手・両手、Stage 2 背景を切り替えます。PNGと関節姿勢・設定のJSONを書き出せます。保存先は `Application.persistentDataPath/BossHandExports` です。

## 実装

- `BossRobotHand.glb` を同梱しています。専用インポーターがモデル、内蔵UVテクスチャ、発光マスク、Open/GripをUnityのサブアセットに変換します。GLBの座標系からUnity座標系に変換し、物理スケールと関節原点を維持しています。パッケージの追加はありません。
- `Prefabs/BossHandView.prefab` の座標がゲーム内の2D表示位置です。 `orientation` でモデルの向き、`displaySize` で画面上の大きさ、`sortingLayer` と `orderInLayer` で他の2D素材との前後関係を設定できます。Stage 2のPixel Perfect Cameraは32 PPUです。見せたいドット密度に応じて表示サイズと解像度を調整できます。
- `BossHandCapture` レイヤーを手の描画専用に予約しています。他のオブジェクトの割り当て先は変更していません。専用カメラは透過ARGB32に描画し、Point・MSAAなし・MipなしのテクスチャをGPU上で処理・合成します。通常の再生中は画像のCPU読み戻しを行いません。
- 複数の手は個別の描画位置・カメラ・Render Textureを持ちます。無効化時にRender Textureを解放します。既存カメラと同じ座標に手の3Dモデルを置く必要はありません。
- 発光マスクを持つサブメッシュを装甲と分けています。腕輪・手のひら・指ごとの強度と明滅を個別に設定でき、ピクセル化時も発光色を保持します。手のひらのコアと横の補助灯は同じグループです。
- `BossHandRig` のPlayablesを評価するモードと、関節に直接角度を指定するモードは排他的です。Idle・Slam・Snap の姿勢と移動は共通のモーション設定から取得します。

## 検証

`BossHandValidation.Run` はEditorのバッチモードで専用シーンを開いてPlay Modeを実行します。`-bossHandReport <出力フォルダ>` を渡すと、GPU描画のPNGと計測ログを保存します。Editorからは Tools > Boss Robot Hand > Verify in Play Mode でも実行できます。通常のゲームフレームではPNG検証の読み戻しは実行されません。

## Idle・Slam・Snap

Motionタブの Idle は自動でループします。Slam と Snap はボタンから選ぶと一度再生し、その手だけ Idle に戻ります。繰り返すには選択後に Loop を有効にします。Slam 再生中の水色の線がその手の床です。比較表示ではピクセルと3Dが同じモーションを共有します。どちらの手を操作するかは上部の Right hand / Left hand で切り替えます。

BossHandTest の Inspector にある **Procedural Motions** で以下の初期値を調整できます。秒数にはUIの Speed が適用されます。移動の単位は表示面の Unity ユニットです。

| モーション | 初期設定 |
| --- | --- |
| Idle | Hoverと同じ周期 2 秒、上下 ±0.16、Z方向の揺れ ±4° |
| Slam | 持ち上げ 1.10、持ち上げ 0.54 秒（上昇しながら手を開き、手のひらを床に向ける）、溜め 0.22 秒、降下 0.13 秒、床 Y −2.05、接地時のパネル角度 X −90° / Y ∓28° / Z ∓90°、接地保持 0.16 秒、復帰 0.57 秒 |
| Snap | 合わせ 0.35 秒、溜め 0.25 秒、弾き 0.08 秒、保持 0.20 秒、復帰 0.40 秒。発動点は弾き始めの 0.60 秒 |

Slam では手のひらの面を床と平行に保って降下し、開いた親指の付け根をローカル X に 18° 伸ばして床との隙間を確保します。

Idle は基準回転 (−39°, −39°, 0°)、倍率 0.97 に、既存 Hover の指の開閉と浮遊を重ねます。Idle の再生中も Pose タブのXYZ回転とScaleでその手の基準を変更できます。Inspector の Idle で Use Separate Left Pose を有効にすると、左手の初期値を個別に指定できます。

以前の固定待機ポーズは Pose の **Fixed idle reference** で読み込めます。全体回転 (−40.82°, −69.5°, 0°)、倍率 0.97 です。表の角度は Pose パネルの表示値です。

| 指 | 固定待機の参考 J1 / J2 / J3 | 握り手の参考 J1 / J2 / J3 |
| --- | --- | --- |
| Thumb | 8.8° / 81.2° / 56.1° | 51.3° / 81.2° / 85.8° |
| Index | 0° / 27.5° / 9.4° | 50.6° / 93° / 23° |
| Middle | 0° / 25° / 20.3° | 53.8° / 86° / 24.9° |
| Ring | 0° / 39.2° / 3.4° | 52.4° / 83.8° / 22° |
| Little | 0° / 46.8° / 0° | 51.4° / 93.1° / 19.9° |

握り手の参考値の全体回転は (−5.4°, 9.79°, 0°)、倍率は 0.97 です。既存の Grip クリップは引き続き GLB に収録されたデータを再生します。

ゲーム側の制御は `BossHandMotionSettings.Evaluate` で姿勢と表示面の移動をサンプリングし、`ApplyPose` でリグに適用できます。Snap の発動点は、再生時計を進める際に `snap.ReleaseCrossings` で検出できます。比較パネルは `SnapReleased` を右手 0、左手 1 で通知します。時刻スライダーや静止プレビューからのサンプリングで通知は出ません。

## 装甲の視認性

Render の **Compare before / after** は同じ姿勢・解像度・発光で比較します。左の Before は新しい外周線を共通で使用し、内部線と接触AO・深度陰影・面の陰影を省きます。右の After は現在の設定を使用します。チェックを外すとピクセルと通常3Dの比較に戻ります。

正式値は `Resources/BossHandDefaultRenderPreset.asset` に保存しています。Prefab の初回 Awake と BossHandTest の初期化・Reset all がこのアセットから値をコピーします。通常状態を適用するには `BossHandRenderPreset.LoadDefault()` の戻り値を `BossHandView.ApplyRenderSettings` に渡します。左右は個別の値を持つため、発光などを個別に変更できます。

正式初期値は 256px、外周・内部ともに 1080p 基準で 8px、外周 RGB (0, 0, 0)・不透明度 1、内部 RGB (0, 0, 0)・不透明度 0.9、深度閾値 0.055、感度 0.55 です。接触 AO 0.29、深度陰影 0.10、段階陰影 4、減色 Off、発光 Normal / 強度 1.65 / 5Hz / 部位強度 1 です。

テスト中の値は Render タブで調整できます。Display タブの Export current PNG and JSON で現行の描画値を書き出し、Unity Editor では Restore drawing from JSON で選択中の手の描画を復元できます。JSON の `options` と `jointRotations` を維持し、`renderVersion` と `outline` を追加しています。以前の JSON の復元では正式プリセットの輪郭を使用します。

専用カメラのカラーキャプチャで得たアルファから外周を検出します。既存の補助キャプチャには線形深度と、手のひら・親指・人差し指・中指・薬指・小指のIDを記録します。同じ指の関節メッシュには同じIDを割り当てます。内部線は、手前の面が奥の面を隠す境界の奥側に描きます。自然な接続部や緩やかな斜面の深度変化を差し引き、同一ID内ではより大きい段差を要求します。法線は面の陰影に使用します。発光のサブメッシュは内部線の着色から除外します。

外周線はカラーバッファだけで生成できます。接触AO・深度陰影・面の陰影・内部線がすべて無効なら、補助キャプチャを省略してバッファを解放します。ARGBHalf が利用できない環境ではアルファによる外周線を使用します。
