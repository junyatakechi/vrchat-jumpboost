# JayT JumpBoost

VRChat のアバターに入れる、跳ぶたびに前へ加速する Modular Avatar のプレハブです。Desktop モードでも VR モードでも、ふつうにジャンプするだけで動きます。

A Modular Avatar prefab that pushes your VRChat avatar forward every time you jump. Works in both Desktop and VR. No gestures needed.

> 状態：0.1.0。VRChat での実測はこれからです。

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
| JumpBoost / Speed | ダイヤル | 速さ。既定は 0.5 |

跳躍の頂点を過ぎると、足元に見えない板を短く出したり消したりして、前へ押し出します。着地すると止まります。

## しくみ

| パラメータ | 型 | 同期 | 役割 |
|---|---|---|---|
| JB_On | Bool | しない | オンとオフ |
| JB_Speed | Float | しない | 速さ |
| JB_Dbg | Int | しない | 状態の番号（0 止める・1 待つ・2 上昇・3 板を出す・4 押した直後・5 着地を待つ）。OSC で見る用 |

すべて自分の画面だけで動き、同期のパラメータを使いません。

## 作り直し

生成物（`Gimmick/` の中身）は `Editor/JumpBoostBuilder.cs` から作れます。パッケージを `file:` で手元に置き、`JayT/JumpBoost/Build Assets` を実行してください。

## ライセンス

MIT
