# JayT JumpBoost

VRChat のアバターに入れる、跳ぶたびに前へ加速する Modular Avatar のプレハブです。Desktop モードでも VR モードでも、ふつうにジャンプするだけで動きます。

A Modular Avatar prefab that pushes your VRChat avatar forward every time you jump. Works in both Desktop and VR. No gestures needed.

> 状態：0.2.0。VRChat の Desktop モード（60fps）で、歩きながら20回跳んで20回とも加速した（最高 5.9m/s、歩きは 2.0m/s）。VR モードでの確認はこれから。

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

跳躍の頂点を過ぎると、足元のすぐ下に見えない板を置きます。板に乗るたびに前へ押され、ジャンプのたびに走るより速く進みます。板を置く時間が過ぎると板をどけて、ふつうに着地します。

Desktop モードで測った値（歩きながら跳んだとき）：

| | 平均の速さ | 最高の速さ |
|---|---|---|
| JumpBoost オフ | 2.00 m/s | 2.1 m/s |
| JumpBoost オン（Speed 0.5） | 3.50 m/s | 5.9 m/s |

## しくみ

| パラメータ | 型 | 同期 | 役割 |
|---|---|---|---|
| JB_On | Bool | しない | オンとオフ |
| JB_Speed | Float | しない | 板を置いておく長さ |
| JB_Drop | Float | しない | 調整用。板を置く深さ（0〜1 が足元の 0〜5cm 下）。既定は 0.2（1cm 下） |
| JB_Pivot | Float | しない | 調整用。板の原点を板の後ろへずらす量（0〜1 が 0〜1m）。既定は 0.5 |
| JB_Dbg | Int | しない | 状態の番号（0 止める・1 待つ・2 上昇・3 板を置く・4 板をどけた直後・5 着地を待つ）。OSC で見る用 |

すべて自分の画面だけで動き、同期のパラメータを使いません。

板は、JumpBoost がオンの間ずっと出したままにし、使わないときは足元の 10m 下へどけておきます。出した直後の板には、そのジャンプでは乗れなかったためです。

## 作り直し

生成物（`Gimmick/` の中身）は `Editor/JumpBoostBuilder.cs` から作れます。パッケージを `file:` で手元に置き、`JayT/JumpBoost/Build Assets` を実行してください。

## ライセンス

MIT
