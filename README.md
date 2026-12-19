# JayT JumpBoost

VRChat のアバターに入れる、空中を歩いて上り、前へ一気に飛ぶ Modular Avatar のプレハブです。操作はジャンプと移動だけです。

A Modular Avatar prefab that lets your VRChat avatar climb through the air by walking, hover when you stop, and then dash forward. You only jump and move. No gestures needed.

> 状態：0.4.0。VRChat の Desktop モード（60fps）で、歩いて上る・止まって待つ・前へ飛ぶ動きを、映像と OSC の記録で確かめた。VR モードでの確認はこれから。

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
| JumpBoost / Wait | ダイヤル | 止まってから飛び出すまでの時間（0 でほぼすぐ、1 で 4 秒）。既定は 0.5 で 2 秒 |

1. ジャンプする。頂点で、見えない板が足元に坂の形で出る。
2. 前へ歩く（VR ではスティックを前に倒す）。歩いている間、坂を上り続ける。**歩いた長さで高さが決まる。**
3. 止まる（スティックを離す）。板が平らになり、その高さで浮いたまま待つ。待つ間にまた歩けば、上りに戻る。
4. 止まって Wait の時間がたつと、板が消え、前へ一気に飛ぶ。着地するまで飛ぶので、高いほど遠くへ行く。

- 止まって待っている間にもう一度ジャンプすると、少し高くなり、待つ時間も数え直しになります。このとき板が一瞬外れるので、前へも飛びます。上っている途中のジャンプは効きません。
- 歩いている間は、いくらでも上ります。上限はありません。途中でやめるときは、メニューで JumpBoost をオフにすると、板が消えて前へ飛び、着地します。
- 立ち止まったままジャンプすると、上らずに、待ったあと低く短く飛びます。

平らな所で測った高さ（Desktop モード、歩き）：

| 前へ歩いた時間 | 高さ |
|---|---|
| 1 秒 | 0.9 m |
| 2 秒 | 1.8 m |
| 4 秒 | 3.6 m |

高さは、板が消えてから着地するまでに落ちた距離です。歩く時間は、跳んだ時から数えています。通常のジャンプは 0.45m です。

## しくみ

| パラメータ | 型 | 同期 | 役割 |
|---|---|---|---|
| JB_On | Bool | しない | オンとオフ |
| JB_Wait | Float | しない | 止まってから板をどけるまでの時間 |
| JB_Tilt | Float | しない | 調整用。坂の傾き（0〜1 が 0〜60度）。既定は 0.6（36度）。45度では乗れない |
| JB_Drop | Float | しない | 調整用。板を置く深さ（0〜1 が足元の 0〜5cm 下）。既定は 0.2（1cm 下） |
| JB_Pivot | Float | しない | 調整用。板の原点を板の後ろへずらす量（0〜1 が 0〜1m）。既定は 0.5 |
| JB_Dbg | Int | しない | 状態の番号（0 止める・1 待つ・2 上昇・3 止まって待つ・4 板をどけた直後・5 着地を待つ・6 坂を上る・7 板の上から跳び直した）。OSC で見る用 |

すべて自分の画面だけで動き、同期のパラメータを使いません。

板は、JumpBoost がオンの間ずっと出したままにし、使わないときは足元の 10m 下へどけておきます。出した直後の板には、そのジャンプでは乗れなかったためです。

止まったかどうかは、VRChat の組み込みのパラメータ VelocityX で見分けています。板の上では、前へ歩いている間は 2 以上、止まると 0 になりました。

## 作り直し

生成物（`Gimmick/` の中身）は `Editor/JumpBoostBuilder.cs` から作れます。パッケージを `file:` で手元に置き、`JayT/JumpBoost/Build Assets` を実行してください。

## ライセンス

MIT
