# JayT JumpBoost

VRChat のアバターに入れる、空中を歩いて上り、もう一度ジャンプすると前へ一気に飛ぶ Modular Avatar のプレハブです。操作はジャンプと移動だけです。

A Modular Avatar prefab that lets your VRChat avatar climb through the air by walking, and dash forward on the second jump. You only jump and move. No gestures needed.

> 状態：0.5.0。VRChat の Desktop モード（60fps）で、歩いて上る・止まって浮く・もう一度跳んで前へ飛ぶ動きを、映像と OSC の記録で確かめた。VR モードでも、実際に着て動きを確かめた。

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

1. ジャンプする。頂点で、見えない板が足元に坂の形で出る。
2. 前へ歩く（VR ではスティックを前に倒す）。歩いている間、坂を上り続ける。**歩いた長さで高さが決まる。** 止まると、その高さで浮いたままになる。
3. もう一度ジャンプする。板が消え、前へ一気に飛ぶ。上っている途中でも、止まっていてもよい。着地するまで飛ぶので、高いほど遠くへ行く。

- 着地すると、1 に戻ります。
- 歩いている間は、いくらでも上ります。上限はありません。
- 2回目のジャンプをするまで、浮いたままです。メニューで JumpBoost をオフにしても板が消え、前へ飛んで着地します。

平らな所で測った、飛び出したあとの一番高い所（Desktop モード、歩き）：

| 2回目のジャンプまでの時間 | 高さ | 着地までの時間 |
|---|---|---|
| 1 秒 | 1.4 m | 0.8 秒 |
| 2 秒 | 2.3 m | 1.0 秒 |
| 4 秒 | 4.0 m | 1.2 秒 |

時間は、最初のジャンプから数えています。高さには、2回目のジャンプで上がる分も入っています。通常のジャンプは 0.45m です。

## しくみ

| パラメータ | 型 | 同期 | 役割 |
|---|---|---|---|
| JB_On | Bool | しない | オンとオフ |
| JB_Tilt | Float | しない | 調整用。坂の傾き（0〜1 が 0〜60度）。既定は 0.6（36度）。45度では乗れない |
| JB_Drop | Float | しない | 調整用。板を置く深さ（0〜1 が足元の 0〜5cm 下）。既定は 0.2（1cm 下） |
| JB_Pivot | Float | しない | 調整用。板の原点を板の後ろへずらす量（0〜1 が 0〜1m）。既定は 0.5 |
| JB_Dbg | Int | しない | 状態の番号（0 止める・1 待つ・2 上昇・4 板をどけた直後・5 着地を待つ・6 坂を上る）。OSC で見る用 |

すべて自分の画面だけで動き、同期のパラメータを使いません。

板は、JumpBoost がオンの間ずっと出したままにし、使わないときは足元の 10m 下へどけておきます。出した直後の板には、そのジャンプでは乗れなかったためです。

2回目のジャンプは、組み込みのパラメータ VelocityY で見分けています。上っている間はほぼ 0 で、跳ぶと約 2.9 になります。上っている途中は、跳んでも Grounded が真のままなので、Grounded は使っていません。

状態の流れと、確かめた結果は、[仕様書](docs/spec.md) にあります。

## 作り直し

生成物（`Gimmick/` の中身）は `Editor/JumpBoostBuilder.cs` から作れます。パッケージを `file:` で手元に置き、`JayT/JumpBoost/Build Assets` を実行してください。

## ライセンス

MIT
