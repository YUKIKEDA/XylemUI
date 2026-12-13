# B3 の 7a: Fluent のタブ、Stepper、区切り

行 B3 の実装の 7a（Issue #1089）の測定です。測ったのは次のとおりです。

- 下線のタブ（`Fluent.Tabs`）の選んだ印が滑るフレーム
- タブを切り替えるフレーム
- Stepper の選択のフレーム
- 区切りの見た目が変わるフレーム

どれも NativeAOT の Release で、論理プロセッサに固定し（`scene-runs.ps1`）、排他のロックの下でほかの計測と重ねずに走らせました。本文の値は PR の head の f094bd4a で、1 回の排他の中で、タブ、Stepper、区切りの場面を交互に走らせて測りました（2026-12-13）。先に測った値は、付録にそのまま残します。

## 再現

```powershell
git checkout f094bd4a
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-tabs' -Runs 1 -Out tabs.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-tabs plain' -Runs 1 -Out plain.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-tabs bold' -Runs 1 -Out bold.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-step' -Runs 1 -Out step.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-step primitive' -Runs 1 -Out primitive.jsonl
```

上の 5 行を 1 巡として 3 巡走らせ、最後に `fluent-tabs` を `-Runs 2` で走らせました。`fluent-tabs` は 5 回、ほかは 3 回です。

## 下線のタブ（`fluent-tabs`）

### 場面

- 10 のタブを持つ `Fluent.Tabs` を置きます。中身はどれも約 100 ノードで、すべて作ってあります（全体で 1,086 ノード）。
- 比べる場面は 2 つです。
  - `plain`: 同じ帯を、見た目のない `Primitive.Tabs` に文字だけで作ったもの（1,036 ノード）
  - `bold`: `plain` で、選んだタブの文字の太さだけを変えるもの
- 時計は 1 フレームに 16 ms 進めます。1 回の切り替えは、選択を書くフレームと、印が滑る 19 フレームです（300 ms）。
- 中央値と最大は、31 回の切り替えから取ります。
- 割り当ては、続く 1,000 回の切り替えで数えます。

### 結果（f094bd4a。µs。範囲は回ごとの値の最小〜最大）

| 段 | Fluent | plain | bold |
| --- | --- | --- | --- |
| 切り替え: 入力 | 3.1〜4.4（最大 4.0〜19.5） | 1.0（最大 1.1〜2.0） | 1.4〜1.5（最大 1.6〜2.1） |
| 切り替え: layout | 150〜180（最大 161〜365） | 24.4〜25.8（最大 24.6〜26.9） | 45.1〜49.7（最大 52.7〜70.9） |
| 切り替え: 残りのフレーム | 17.4〜20.5（最大 18.9〜48.3） | 11.9〜12.2（最大 12.1〜13.0） | 11.4〜13.9（最大 12.3〜19.2） |
| 滑る: 動きの進め | 0.2（最大 0.4〜5.0） | — | — |
| 滑る: layout | 0（最大 0.1〜3.7） | — | — |
| 滑る: 残りのフレーム | 15.9〜17.8（最大 23.4〜168） | — | — |
| 割り当て（切り替え、滑る） | 0 B、0 B | 0 B | 0 B |

回ごとの値（走らせる前の CPU の負荷、切り替えの layout の中央値と最大）は次のとおりです。

| 回 | 負荷 | 入力の中央値 | layout の中央値、最大 | 残りのフレームの中央値 |
| --- | --- | --- | --- | --- |
| 1 | 16 % | 3.1 | 150.2、175.9 | 17.5 |
| 2 | 12 % | 4.4 | 179.8、364.8 | 20.5 |
| 3 | 14 % | 3.1 | 150.7、160.9 | 17.4 |
| 4 | 10 % | 3.5 | 166.6、291.6 | 19.5 |
| 5 | 8 % | 3.8 | 169.7、286.9 | 20.1 |

- **滑る印は layout を走らせません。** 印の位置と幅は描く段で読む値で、動きの進めは 1 フレームあたり 0.2 µs です。割り当ては 0 です。
- 切り替えの layout の中央値は、回によって 150 と 167〜180 に分かれました。高い 3 回（2、4、5 回目）は、入力（3.5〜4.4、低い回は 3.1）と残りのフレーム（19.5〜20.5、低い回は 17.4〜17.5）も 11〜42 % 長く、layout だけが長いのではありません。機械の速さが回ごとに違ったものと見ています。先に測った be68a05d の 5 回（付録 A、151〜166）と範囲が重なり、4019e595（タブのアイコンの大きさと、後から作ったアイコンに見た目を付ける口）で切り替えが長くなった形は出ていません。
- 滑るフレームの残りの最大は 23.4〜168 µs でした。19,000 フレームのうち 100 µs を超えたのは、回ごとに 1〜63 フレームです。行 B3 の実装の 5 つ目の記録（`docs/benchmarks/b3-expander.md` の「100 µs を超えるフレーム」）と同じく、測った時間に比例して出る外れ値と見ています。

### 切り替えの layout が plain より長い理由（行 L17 に切り出した）

`Compute` と `ComputeIntrinsicWidths` に一時のカウンタを入れ、選択を書いた直後の layout で、実際に計算した回数を数えました。10 回の切り替えの平均です。カウンタは測った後に外しました。

| 1 回の切り替えで計算した回数 | Fluent | plain | bold | Fluent（`MeasureCache.Capacity` を 4 から 9 にした実験） |
| --- | --- | --- | --- | --- |
| Block の measure | 307 | 3 | 3 | 19 |
| Flex の measure | 178 | 1 | 16 | 50 |
| Text の measure | 4.5 | 0 | 5.4 | 4.5 |

1. 選んだタブと外れたタブの 2 つで、名前の太さが変わります。そのため list の Row が dirty になり、list は全タブを測り直します。
2. 汚れていないタブはキャッシュから返るはずです。ところが入れ子の flex は、1 回のパスで 1 つの節点に 5 種類以上の key を問います。
3. `MeasureCache` は 4 つしか持たないので（`src/XylemUI.Core/Layout/LayoutCacheKey.cs` の `Capacity = 4`）、追い出しが続きます。その結果、太さの変わらないタブの部分木まで毎回計算し直します。
4. 原因の節点は、各タブの中の深さ 8 の Block（表示する名前と、太い名前の幅を取っておく名前）です。1 回の切り替えで、それぞれ 19.6 回と 11 回測り直されます。
5. タブの幅の変化は原因ではありません。`reserveSelectedTabSpace` を写してあるので、幅は変わりません。

テーマの側で入れ子を減らしても（Row を 1 段減らす、名前を直接置く）、合計は減りませんでした。そこで、Core の行 L17（Issue #1361）に切り出しました。

## Stepper と区切り（`fluent-step`）

### 場面

- todo のサンプル（200 件）の上に、Fluent の Stepper と、区画が 3 つの SplitView を置きます。
- `primitive` は、同じ場面をテーマの見た目なしで作ります。
- 区切り: 押す、離す、フォーカスを外すを、1 フレームずつ繰り返します。
- Stepper: Right と Enter で選択を進めます。
- 値は 1,000 フレームの割り当てと layout の数、中央値と最大は µs です。

### 結果（f094bd4a。3 回ずつ交互に走らせた）

| 段 | fluent-step | primitive |
| --- | --- | --- |
| 区切り: 入力 | 1.8〜2.0（最大 2.0〜2.2） | 1.9〜2.0（最大 2.1） |
| 区切り: layout | 0（最大 0.1） | 0（最大 0.1） |
| 区切り: フレーム | 16.7〜18.7（最大 17.4〜24.3） | 16.3〜16.4（最大 16.6〜16.9） |
| 区切り: 割り当て、layout の数 | 0 B、0 | 0 B、0 |
| Stepper の選択: 入力 | 5.5（最大 5.7〜6.0） | 4.3（最大 4.5〜7.7） |
| Stepper の選択: layout | 2.9〜3.0（最大 3.0〜3.1） | 2.9〜3.0（最大 3.0〜5.7） |
| Stepper の選択: フレーム | 18.8〜19.0（最大 19.1〜22.0） | 16.6〜17.0（最大 17.2〜27.2） |
| Stepper の選択: 割り当て、layout の数 | 0 B、1 フレーム 11 | 0 B、1 フレーム 11 |

走らせる前の負荷は、fluent-step が 14 %、19 %、1 %、primitive が 5 %、22 %、読めなかった回（スクリプトの負荷の欄が空）です。

- 区切りの太い線は、layout の幅を変えずに重ねて描きます（§13.1 の 7a の決定）。そのため layout は走りません。
- Stepper の選ばれた段の名前は太くしません（S1 の決定）。そのため layout の数は見た目のない Stepper と同じ 11 です。太くした作り（b954219a の前）では、JIT の目安で 129 でした。
- fluent-step の layout の最大は、3 回とも 3.1 µs 以下でした。先の測定の 1 回目だけに出た 46.1 µs（付録 B）は、9a7031d1 で走らせ直した 6 回（付録 C）にも、この 3 回にも出ていません。

## 付録 A: 先に測った下線のタブ（be68a05d。4019e595 の前）

`fluent-tabs` を 5 回、`plain` と `bold` を 3 回、この順に続けて走らせた行です。値は µs で、「中央値、最大」です。滑るの欄は「動きの進め / layout / 残りのフレーム」です。

| 場面 | 回 | 負荷 | 切り替え: 入力 | 切り替え: layout | 切り替え: 残り | 滑る | 割り当て（切り替え、滑る） |
| --- | --- | --- | --- | --- | --- | --- | --- |
| fluent-tabs | 1 | 11 % | 3.2、7 | 163.7、188.1 | 18.2、19.6 | 0.2、0.7 / 0、0.1 / 17、157.8 | 0 B、0 B |
| fluent-tabs | 2 | 7 % | 3.5、20.8 | 165.2、240.5 | 19、21.5 | 0.2、0.6 / 0、0.1 / 16.9、26.3 | 0 B、0 B |
| fluent-tabs | 3 | 24 % | 3.3、4 | 164、189 | 18.8、20.9 | 0.2、0.6 / 0、0.3 / 17、22.7 | 0 B、0 B |
| fluent-tabs | 4 | 15 % | 3、4.6 | 151、178.8 | 16.7、22.6 | 0.2、0.6 / 0、0.1 / 15.5、46.9 | 0 B、0 B |
| fluent-tabs | 5 | 17 % | 3.3、3.9 | 166.1、178.9 | 18.6、19.9 | 0.2、0.4 / 0、0.1 / 16.8、22.6 | 0 B、0 B |
| plain | 1 | 24 % | 1、1.1 | 24.1、24.8 | 11.7、11.9 | — | 0 B |
| plain | 2 | 0 % | 1、1.1 | 24.1、24.8 | 11.8、12.3 | — | 0 B |
| plain | 3 | 0 % | 1、1.9 | 24.5、36.7 | 11.5、16.8 | — | 0 B |
| bold | 1 | 0 % | 1.6、3.3 | 49.8、59.3 | 12.5、153.9 | — | 0 B |
| bold | 2 | 20 % | 1.6、2.1 | 49.2、58.1 | 12.3、20.7 | — | 0 B |
| bold | 3 | 12 % | 1.6、3.9 | 50.1、128.9 | 12.7、151 | — | 0 B |

## 付録 B: 先に測った Stepper と区切り（b954219a）

`fluent-step` と `fluent-step primitive` を交互に 3 巡走らせた行です。元の jsonl は消えていて、残っているのは、場面の JSON の行から書き直した次の行です（値は場面の出したとおり）。

```text
# fluent-step on NativeAOT Release, b954219a, pinned (scene-runs.ps1, affinity 4, high), 2026-12-13 18:42-18:44, rounds interleaved.
# Rewritten from the scene's JSON lines (the runs.jsonl was in scratch and was removed); values as the scene reported them.
round1 fluent-step           load 6  splitter: input p50 1.8 max 2.0 | layout p50 0 max 0.1 | frame p50 16.4 max 20.2 | bytes 0 | layouts 0    step: input p50 5.0 max 6.8 | layout p50 2.7 max 46.1 | frame p50 16.9 max 28.4 | bytes 0 | layouts 11000
round1 fluent-step primitive load 0  splitter: input p50 1.9 max 2.1 | layout p50 0 max 0.1 | frame p50 16.0 max 16.2 | bytes 0 | layouts 0    step: input p50 4.3 max 4.5 | layout p50 2.9 max 3.0  | frame p50 16.4 max 16.6 | bytes 0 | layouts 11000
round2 fluent-step           load 5  splitter: input p50 1.9 max 2.1 | layout p50 0 max 0.1 | frame p50 17.8 max 18.1 | bytes 0 | layouts 0    step: input p50 5.5 max 6.0 | layout p50 3.0 max 3.1  | frame p50 18.4 max 22.1 | bytes 0 | layouts 11000
round2 fluent-step primitive load 2  splitter: input p50 1.9 max 2.0 | layout p50 0 max 0.1 | frame p50 16.0 max 16.2 | bytes 0 | layouts 0    step: input p50 4.3 max 4.5 | layout p50 2.9 max 3.0  | frame p50 16.3 max 16.5 | bytes 0 | layouts 11000
round3 fluent-step           load 5  splitter: input p50 1.9 max 2.1 | layout p50 0 max 0.1 | frame p50 17.9 max 18.2 | bytes 0 | layouts 0    step: input p50 5.6 max 7.4 | layout p50 2.9 max 3.9  | frame p50 18.5 max 20.3 | bytes 0 | layouts 11000
round3 fluent-step primitive load 9  splitter: input p50 1.9 max 2.1 | layout p50 0 max 0.1 | frame p50 16.1 max 16.3 | bytes 0 | layouts 0    step: input p50 4.2 max 7.9 | layout p50 2.9 max 5.0  | frame p50 16.4 max 34.0 | bytes 0 | layouts 11000
# Units: microseconds; bytes and layouts over 1,000 frames.
```

## 付録 C: 走らせ直した fluent-step（9a7031d1）

付録 B の layout の最大 46.1 µs がまた出るかを確かめるため、`fluent-step` だけを 6 回走らせ直しました。

| 回 | 走らせる前の負荷 | Stepper の選択: layout の中央値、最大 | 入力の中央値 | フレームの中央値、最大 | 割り当て、layout の数 |
| --- | --- | --- | --- | --- | --- |
| 1 | 13 % | 3.1、5.0 | 5.6 | 18.9、28.6 | 0 B、11,000 |
| 2 | 20 % | 2.9、3.1 | 5.4 | 18.6、18.9 | 0 B、11,000 |
| 3 | 1 % | 2.9、3.0 | 5.6 | 18.6、18.8 | 0 B、11,000 |
| 4 | 6 % | 2.9、3.0 | 5.5 | 18.7、22.9 | 0 B、11,000 |
| 5 | 3 % | 2.9、3.1 | 5.4 | 18.6、29.7 | 0 B、11,000 |
| 6 | 10 % | 2.7、2.8 | 4.9 | 16.9、23.3 | 0 B、11,000 |

layout の最大は、6 回とも 5.0 µs 以下でした。46.1 µs は最初の測定の 1 回目だけに出た値で、走らせ直した 6 回には出ませんでした。区切りは 6 回とも、割り当て 0 B、layout 0 回です。
