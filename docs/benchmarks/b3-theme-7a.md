# B3 の 7a: Fluent のタブ、Stepper、区切り

行 B3 の実装の 7a（Issue #1089）の測定です。測ったのは次のとおりです。

- 下線のタブ（`Fluent.Tabs`）の選んだ印が滑るフレーム
- タブを切り替えるフレーム
- Stepper の選択のフレーム
- 区切りの見た目が変わるフレーム

どれも NativeAOT の Release で、論理プロセッサに固定し（`scene-runs.ps1`）、排他のロックの下でほかの計測と重ねずに走らせました。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-tabs' -Runs 5 -Out tabs.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-tabs plain' -Runs 3 -Out plain.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-step' -Runs 3 -Out step.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-step primitive' -Runs 3 -Out primitive.jsonl
```

## 下線のタブ（`fluent-tabs`）

### 場面

- 10 のタブを持つ `Fluent.Tabs` を置きます。中身はどれも約 100 ノードで、すべて作ってあります（全体で 1,086 ノード）。
- 比べる場面は 2 つです。
  - `plain`: 同じ帯を、見た目のない `Primitive.Tabs` に文字だけで作ったもの（1,036 ノード）
  - `bold`: `plain` で、選んだタブの文字の太さだけを変えるもの
- 時計は 1 フレームに 16 ms 進めます。1 回の切り替えは、選択を書くフレームと、印が滑る 19 フレームです（300 ms）。
- 中央値と最大は、31 回の切り替えから取ります。
- 割り当ては、続く 1,000 回の切り替えで数えます。

### 結果（µs。範囲は回ごとの値の最小〜最大）

`fluent-tabs` は 5 回、`plain` と `bold` は 3 回走らせました。

| 段 | Fluent | plain | bold |
| --- | --- | --- | --- |
| 切り替え: 入力 | 3.0〜3.5 | 1.0 | 1.6 |
| 切り替え: layout | 151〜166（最大 179〜241） | 24.1〜24.5 | 49〜50 |
| 切り替え: 残りのフレーム | 16.7〜19.0 | 11.5〜11.8 | 12.3〜12.7 |
| 滑る: 動きの進め | 0.2（最大 0.4〜0.7） | — | — |
| 滑る: layout | 0（最大 0.1〜0.3） | — | — |
| 滑る: 残りのフレーム | 15.5〜17.0 | — | — |
| 割り当て（切り替え、滑る） | 0 B、0 B | 0 B | 0 B |

- **滑る印は layout を走らせません。** 印の位置と幅は描く段で読む値で、動きの進めは 1 フレームあたり 0.2 µs です。割り当ては 0 です。
- 滑るフレームの残りの最大は 22.6〜157.8 µs でした。1,000 回の切り替え（19,000 フレーム）のうち、100 µs を超えたのは回ごとに 0〜37 フレームです。超えたのは CPU の負荷のある回でした。行 B3 の実装の 5 つ目の記録（`docs/benchmarks/b3-expander.md` の「100 µs を超えるフレーム」）と同じく、測った時間に比例して出る外れ値と見ています。
- 記録は `.dev/logs/b3f-tabs-measure.jsonl` です。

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

### 結果（b954219a。3 回ずつ交互に走らせた）

| 段 | fluent-step | primitive |
| --- | --- | --- |
| 区切り: 入力 | 1.8〜1.9（最大 2.0〜2.1） | 1.9（最大 2.0〜2.1） |
| 区切り: layout | 0（最大 0.1） | 0（最大 0.1） |
| 区切り: フレーム | 16.4〜17.9（最大 18.1〜20.2） | 16.0〜16.1（最大 16.2〜16.3） |
| 区切り: 割り当て、layout の数 | 0 B、0 | 0 B、0 |
| Stepper の選択: 入力 | 5.0〜5.6（最大 6.0〜7.4） | 4.2〜4.3（最大 4.5〜7.9） |
| Stepper の選択: layout | 2.7〜3.0（最大 3.1〜46.1） | 2.9（最大 3.0〜5.0） |
| Stepper の選択: フレーム | 16.9〜18.5（最大 20.3〜28.4） | 16.3〜16.4（最大 16.5〜34.0） |
| Stepper の選択: 割り当て、layout の数 | 0 B、1 フレーム 11 | 0 B、1 フレーム 11 |

- 区切りの太い線は、layout の幅を変えずに重ねて描きます（§13.1 の 7a の決定）。そのため layout は走りません。
- Stepper の選ばれた段の名前は太くしません（S1 の決定）。そのため layout の数は見た目のない Stepper と同じ 11 です。太くした作り（b954219a の前）では、JIT の目安で 129 でした。
- 値は `.dev/logs/b3f-step-fluent-step-runs.txt` から写しました。この表は b3f-step のエージェントが場面の JSON の行から書き直したもので、元の jsonl は scratch にあって消えています。
- fluent-step の layout の最大 46.1 µs は、1 回目だけの値です（2 回目と 3 回目は 3.1 と 3.9）。走らせ直した結果は下に書きます。

### 走らせ直した fluent-step（9a7031d1。b954219a を含む head）

layout の最大 46.1 µs がまた出るかを確かめるため、排他のロックの下で `fluent-step` を 6 回走らせ直しました。記録は `.dev/logs/b3f-step-rerun.jsonl` です。

| 回 | 走らせる前の負荷 | Stepper の選択: layout の中央値、最大 | 入力の中央値 | フレームの中央値、最大 | 割り当て、layout の数 |
| --- | --- | --- | --- | --- | --- |
| 1 | 13 % | 3.1、5.0 | 5.6 | 18.9、28.6 | 0 B、11,000 |
| 2 | 20 % | 2.9、3.1 | 5.4 | 18.6、18.9 | 0 B、11,000 |
| 3 | 1 % | 2.9、3.0 | 5.6 | 18.6、18.8 | 0 B、11,000 |
| 4 | 6 % | 2.9、3.0 | 5.5 | 18.7、22.9 | 0 B、11,000 |
| 5 | 3 % | 2.9、3.1 | 5.4 | 18.6、29.7 | 0 B、11,000 |
| 6 | 10 % | 2.7、2.8 | 4.9 | 16.9、23.3 | 0 B、11,000 |

layout の最大は、6 回とも 5.0 µs 以下でした。46.1 µs は最初の測定の 1 回目だけに出た値で、走らせ直した 6 回には出ませんでした。区切りは 6 回とも、割り当て 0 B、layout 0 回です。
