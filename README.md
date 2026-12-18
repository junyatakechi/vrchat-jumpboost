# JayT JumpBoost

VRChat のアバターに入れる、跳ぶたびに高く上がり、前へ滑空する Modular Avatar のプレハブです。Desktop モードでも VR モードでも、ふつうにジャンプするだけで動きます。

A Modular Avatar prefab that lifts your VRChat avatar up and glides it forward every time you jump. Works in both Desktop and VR. No gestures needed.

> 状態：0.3.0。VRChat の Desktop モード（60fps と 144fps）で、歩きながら跳ぶと、約 1.3m（通常のジャンプの約3倍）の高さまで上がり、最高 5.9m/s で滑空した（歩きは 2.0m/s）。VR モードでの確認はこれから。

## 要るもの

- Unity 2022.3
- VRChat SDK - Avatars 3.10.5 以上（確かめた版）
- Modular Avatar 1.19.1 以上（確かめた版）

## 入れ方

1. Unity の `Window > Package Manager` で、`+` から `Add package from git URL...` を選び、次を入れる。

   ```
   https://github.com/junyatakechi/vrchat-jumpboost.git
   ```

2. アバターを選び、メニューの `JayT/JumpBoost/Install To Selected Avatar` を実行する。アバターの直下に `JayT_JumpBoost` が入る。`Packages/JayT JumpBoost/Gimmick/JayT_JumpBoost.prefab` を、アバターの直下へドラッグしてもよい。
3. アップロードする。

`JayT/JumpBoost/Verify Selected Avatar` で、アップロードと同じ変換を写しにかけ、層・パラメータ・メニューが入ったかをコンソールに出せます。

## 使い方

| メニュー | 種類 | 役割 |
|---|---|---|
| JumpBoost / JumpBoost | トグル | オンとオフ。既定はオン |
| JumpBoost / Speed | ダイヤル | 頂点から板を置いておく長さ（0 で 0.4 秒、1 で 2.0 秒）。長いほど遠くまで滑る。既定は 0.5 |
| JumpBoost / Height | ダイヤル | 最初のジャンプで上がる高さ（0 で通常のジャンプの1倍、1 で5倍）。既定は 0.5 で3倍 |

前へ歩きながらジャンプしてください。

1. 頂点を過ぎると、見えない板が足元に坂の形で出て、歩いて上ります（Height）。
2. 上り終えると、板が平らになり、前へ押されながら滑空します（Speed）。
3. 時間が過ぎると板をどけて、ふつうに着地します。

滑空中にもう一度ジャンプすると、そこから通常のジャンプ1回分だけ高く上がります。

- 坂は自分の足で上るので、立ち止まったままのジャンプでは高く上がりません（前へは滑ります）。
- 高さは歩きの速さに合わせてあります。走ると、同じ Height でも約 1.8倍の高さまで上がります。

Desktop モードで測った値（歩きながら跳んだとき）：

| | 平均の速さ | 最高の速さ |
|---|---|---|
| JumpBoost オフ | 2.00 m/s | 2.1 m/s |
| JumpBoost オン（Speed 0.5、Height 0.5） | 4.56 m/s | 5.8 m/s |

平均は、3.9秒ごとに1回跳んだときの値です。

| Height | 上がった高さ（歩き） | 通常のジャンプ（0.45m）の |
|---|---|---|
| 0 | 0.39 m | 0.9倍 |
| 0.5（既定） | 1.28 m | 2.8倍 |
| 1 | 2.28 m | 5.1倍 |

高さは、板をどけてから着地するまでに落ちた距離です。

## しくみ

| パラメータ | 型 | 同期 | 役割 |
|---|---|---|---|
| JB_On | Bool | しない | オンとオフ |
| JB_Speed | Float | しない | 板を置いておく長さ |
| JB_Height | Float | しない | 坂を上る長さ。0 で上らず、1 で約 2.2 秒 |
| JB_Tilt | Float | しない | 調整用。坂の傾き（0〜1 が 0〜60度）。既定は 0.6（36度）。45度では乗れない |
| JB_Drop | Float | しない | 調整用。板を置く深さ（0〜1 が足元の 0〜5cm 下）。既定は 0.2（1cm 下） |
| JB_Pivot | Float | しない | 調整用。板の原点を板の後ろへずらす量（0〜1 が 0〜1m）。既定は 0.5 |
| JB_Dbg | Int | しない | 状態の番号（0 止める・1 待つ・2 上昇・3 板を置く・4 板をどけた直後・5 着地を待つ・6 坂を上る・7 板の上から跳び直した）。OSC で見る用 |

すべて自分の画面だけで動き、同期のパラメータを使いません。

板は、JumpBoost がオンの間ずっと出したままにし、使わないときは足元の 10m 下へどけておきます。出した直後の板には、そのジャンプでは乗れなかったためです。

アバターからは自分の高さが分からないので、上る高さは時間で決めています。上る速さは、36度の坂を歩いて 0.86m/s でした。

## 作り直し

生成物（`Gimmick/` の中身）は `Editor/JumpBoostBuilder.cs` から作れます。パッケージを `file:` で手元に置き、`JayT/JumpBoost/Build Assets` を実行してください。

## ライセンス

MIT
