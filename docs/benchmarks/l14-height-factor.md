# L14 の高さの倍率（`LayoutStyle.HeightFactor`）

`LayoutStyle.HeightFactor` を Core に足した（ロードマップの行 L14、Issue #1281、設計書 §3.2「高さの倍率」）。1 つの区画を毎フレーム開く場面で、段ごとの時間と割り当てを測った。main の layout の場面も、main と交互に測って比べた。

## 変えたこと

- `LayoutStyle.HeightFactor`（0〜1、既定 1）。倍率が 1 でなく、高さが中身から決まるノードだけ、`LayoutEngine.Compute` が別の道を通る。
  - 親が渡した高さを外し、自分の Min・Max は残して、中身を並べる。
  - その高さに倍率を掛け、自分の Min・Max で挟む。padding と border の和より小さくはしない。
- 倍率が 1 のノードで増えるのは、次の 2 つである。
  - 算法の前の比較 1 つ。
  - `LayoutStyle` の `float` 1 つ。`Compute` はノードごとにスタイルをコピーするので、コピーする量も増える。
- 倍率の道は `NoInlining` の `ComputeScaled` に置き、算法の分岐は `AggressiveInlining` の `Dispatch` にまとめる。倍率の道で中身に渡す入力は、`Compute` のフレームには入らない（下の「結果 4」）。

## 測った物と機械

- 測った木は 3 つ。
  - base: この PR の base ff42c7ad。
  - size: ff42c7ad に、この PR の `LayoutStyle.cs` だけを当てた作業ツリー。欄が 1 つ増えるだけで、`Compute` は base のままである。
  - branch: この PR の 9e758d0e。
  - 結果 1〜3 は、この 9e758d0e で測った。後で出荷の形にした 950cfc47（倍率の道を `ComputeScaled` に出した形）では、測り直していない。950cfc47 の `Compute` は、結果 4 の outlined と同じ形である。
- 3 つとも、`benchmarks/XylemUI.E2E` に場面 `height-factor` を足して publish した。ff42c7ad の木では、倍率の変種の行を消した。
- size を置いた理由: 1 回目の計測で、branch の `height` の場面の layout が base より 1 µs ほど遅く出た。その差が、構造体が大きくなった分か、`Compute` の仕事の分かを分けるためである（`bench.mdc`）。1 回目は、branch の回に負荷の高い回（74〜97 %）が混じっていた。この記録は、負荷を待つ形に直した 2 回目である。
- 機械: Core i5-13400F、Windows 11。NativeAOT の Release で、論理プロセッサ 2 に固定し、優先度は高にした。排他のロックの中で走らせた。
- 順番: 4 巡した。各巡は、3 つの木の順を 1 つずつずらし、その後に逆の順で走らせる（`bench.mdc` の釣り合った順番）。`height` と `layout` は、各巡で 3 つの木を 2 回ずつ、`factor` は branch だけを 1 回走らせた。1 回ごとに、走らせる前の負荷が 25 % 未満に 3 回続くのを待った。走らせる前の負荷は 0〜22 % だった。

## 再現

```powershell
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
<dir>\XylemUI.E2E.exe height-factor factor   # branch だけ
<dir>\XylemUI.E2E.exe height-factor height   # 3 つの木で
<dir>\XylemUI.E2E.exe layout
```

各回は `start /affinity 4 /high` で走らせた。

## 場面 `height-factor`

- 設定の画面を模した 3,122 ノードを、1200 × 800 の窓に置いた。30 の区画があり、それぞれに見出しと行が並ぶ。
- 15 番目の区画の本体は `Box(Column(行)).Overflow(Clip, Clip)` で、それを毎フレーム t = ((step mod 29) + 1) / 30 だけ開く。
  - `factor`: 倍率をシグナルで動かす（`Bind(NodeProperties.HeightFactor, …)`）。行 B3 の Expander が使う形である。
  - `height`: 本体の `Height` を `SetStyle` で t × 中身の高さにする。main でも走る形で、3 つの木を比べるのに使う。
- どちらも毎フレーム、本体の高さが t × 中身の高さ（186.2 px）であることを確かめ、違えば止まる。
- 出す値:
  - input（シグナルかスタイルを書く段）、layout、フレーム全体の p50 と max。31 回の標本から取る。
  - 1,000 フレームの割り当て。1 フレームずつ、その呼び出しの周りで数える。
  - 1 フレームの layout の実行の数。

## 結果 1: 倍率で開く場面（`height-factor factor`、branch）

| 巡 | input p50 | layout p50 | layout max | フレーム p50 | フレーム max | 割り当て（1,000 フレーム） | layout の数 / フレーム |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 0.7 | 5.6 | 6.0 | 259.5 | 300.5 | 0 | 8 |
| 2 | 0.7 | 5.6 | 9.9 | 267.8 | 303.7 | 0 | 8 |
| 3 | 0.8 | 5.8 | 6.3 | 279.8 | 354.9 | 0 | 8 |
| 4 | 0.7 | 5.0 | 5.3 | 247.1 | 259.6 | 0 | 8 |

（µs）

- 定常状態の割り当ては、4 回とも 0 である。
- layout は 5.0〜5.8 µs で、下の `height` の変種（4.8〜6.0 µs）と同じ幅に入る。
- layout の数は 8 で、`height` の変種より 1 つ多い。
  - 多い 1 つは、区画の列が、高さが auto の本体を、flex の基準の大きさのために max-content で測る実行である。
  - `Height` を持つ本体なら、基準の大きさはスタイルから読むので、この実行は無い。
  - min-content の測り（自動の最小サイズ）は、どちらの変種にもある。
  - どちらの変種も、本体の中の列には降りない（キャッシュに当たる）。
  - 一時的なトレースで、実行ごとのノードと入力を出して確かめた。トレースは消した。
- input が 0.7〜0.8 µs で、`height` の 0.4 µs より長い理由: シグナルの `Set` が Effect を走らせ、Effect が `SetHeightFactor` を呼ぶからである。`height` は `SetStyle` を直接呼ぶ。どちらの道も、書いた後は `SetStyle` と同じ印を付ける。
- フレームの残り（250 µs 前後）は、layout の後の段（描画の記録と提出）である。この場面は、その段を分けて測っていない。倍率の道は、その段に何も足さない。3 つの木と 2 つの変種で、フレームの幅は同じだった。

## 結果 2: 3 つの木の `height` の場面（main と比べる）

各木 8 回の p50 の中央値（最小〜最大）。単位は µs。

| 木 | input | layout | フレーム |
| --- | --- | --- | --- |
| base | 0.4（0.3〜0.5） | 5.4（5.2〜5.9） | 267.0（245.5〜283.9） |
| size | 0.4（0.4〜0.4） | 5.6（5.0〜5.8） | 269.4（238.8〜284.9） |
| branch | 0.4（0.3〜0.5） | 5.45（4.8〜6.0） | 269.7（237.0〜275.6） |

- 割り当ては 24 回とも 0 で、layout の数は 7 である。
- 3 つの木の幅は重なっていて、中央値の差（0.2 µs まで）は回ごとのばらつきより小さい。
- 1 回目の計測で branch が 1 µs ほど遅く出たのは、負荷の高い回のせいだった。今回、負荷が下がるのを待って測ると、差は消えた。

## 結果 3: main の layout の場面（`layout`）

各木 8 回の p50 の中央値（µs）。実行の数（`*_runs`）は、3 つの木の 24 回すべてで同じだった。たとえば `s6b_first` は 30,201 回、`auto_min_first` は 40,301 回、`wrap_first` は 30,001 回である。`ui_node_bytes` は 3 つとも 592 で、`UiNode` の大きさは変わっていない。

| 項目 | base | size | branch | base の最小〜最大 |
| --- | ---: | ---: | ---: | --- |
| s6b_first | 3,588.6 | 3,597.6 | 3,590.9 | 3,371.5〜4,227.5 |
| s6b_change | 21.4 | 21.9 | 21.0 | 20.2〜22.3 |
| s6b_fixed_row_change | 6.7 | 6.8 | 6.7 | 6.5〜7.2 |
| s6b_width | 638.8 | 620.5 | 616.3 | 594.2〜740.6 |
| auto_min_first | 5,391.4 | 5,794.1 | 5,659.1 | 5,307.6〜6,173.9 |
| auto_min_change | 37.2 | 39.7 | 36.6 | 35.7〜40.3 |
| auto_min_fixed_row_change | 21.8 | 23.4 | 22.4 | 21.5〜24.4 |
| auto_min_width | 624.0 | 666.5 | 602.2 | 579.4〜794.2 |
| percent_first | 5,353.9 | 5,571.0 | 5,439.1 | 5,128.6〜5,732.2 |
| percent_change | 37.6 | 41.5 | 39.3 | 37.1〜41.3 |
| percent_fixed_row_change | 24.6 | 25.8 | 23.6 | 23.4〜26.1 |
| percent_width | 2,058.2 | 2,052.9 | 2,077.8 | 1,922.2〜2,072.3 |
| wrap_first | 3,032.8 | 3,165.8 | 3,124.9 | 2,908.1〜3,695.3 |
| wrap_change | 1,168.9 | 1,290.2 | 1,248.8 | 1,155.0〜1,319.0 |
| wrap_width | 1,231.4 | 1,334.2 | 1,325.0 | 1,196.2〜1,334.0 |
| absolute_first | 2,587.8 | 2,716.2 | 2,827.7 | 2,369.9〜2,658.9 |
| absolute_change | 2.2 | 2.3 | 2.3 | 2.1〜2.4 |
| scroll_change | 23.5 | 24.4 | 24.4 | 22.4〜25.1 |
| scroll_resize | 755.2 | 755.3 | 745.6 | 653.0〜836.7 |
| grid_first | 458.1 | 457.9 | 471.9 | 417.4〜468.7 |
| grid_change | 335.5 | 334.1 | 337.4 | 308.7〜340.4 |
| grid_width | 387.9 | 381.2 | 389.6 | 354.2〜391.6 |

- 表に無い `*_content`（0.2〜0.4 µs）と `scroll_publish`・`scroll_resize_publish` も、3 つの木で同じ幅だった。
- 22 項目のうち 19 項目では、branch の中央値が base の最小〜最大の中に入る。中央値の差は、上にも下にも出る。たとえば `s6b_width` と `auto_min_width` では branch の方が速く、`wrap_change` では遅い。
- base の範囲の外に出るのは、次の 3 つである。
  - `absolute_first`（2,827.7。base の最大は 2,658.9）。size も 2,716.2 で、base の最大を上回る。size が base と違うのは `LayoutStyle` の欄 1 つだけで、`Compute` の仕事は同じである。そのため、この差の大半は新しい道の仕事ではない。構造体の大きさと、それに伴うバイナリの違いから来る。
  - `percent_width`（2,077.8。base の最大は 2,072.3、中央値の差は +1 %）と `grid_first`（471.9。base の最大は 468.7、+3 %）。size は base と同じ値である。どちらも branch の範囲（2,010.9〜2,241.1 と 434.0〜482.5）は、base の範囲と大きく重なる。
  - 倍率を持つノードの無いこの場面で、新しい道がする仕事は比較 1 つである。ほかの 17 項目では、branch は size より速いか同じだった。そのため、この 2 つの 1〜3 % は、この 8 回のばらつきと見ている。この記録からは、原因を言い切れない。
- branch と size の違いが、`Compute` の新しい道の費用である。22 項目のうち 17 項目で、branch が size より速いか同じだった（例: `wrap_change` 1,290.2 → 1,248.8、`auto_min_first` 5,794.1 → 5,659.1）。branch が size より遅いのは、`percent_width`・`absolute_first`・`grid_first`・`grid_change`・`grid_width` の 5 項目である（1〜4 %）。grid の 3 項目は、3 つとも 1〜3 % 遅い側に並ぶ。原因は、この記録からは言い切れない。比較 1 つの費用は、このばらつきの中では見えない。
- 倍率を持つノードの無い場面では、実行の数も割り当ても変わらない。

## 結果 4: 場面の順を入れ替えた測り直しと、差の原因

結果 3 で branch が size より遅かった 5 項目（`percent_width`・`absolute_first`・`grid_first`・`grid_change`・`grid_width`）を、場面の順を入れ替えて測り直した（オーナーの決定、#1300 のコメント 7655407052）。
- 走らせたのは、スクラッチの場面 `layout-order` である。`LayoutCost` の 3 つの場面を、順 1（percent → absolute → grid）と順 2（grid → absolute → percent）で呼ぶ。コミットはしていない。
- 4 巡し、各巡で木の順をずらして往復した。各木・各順で 8 回である。そのほかの条件は、上と同じである。

### 1 本目: 順を入れ替えても、差の向きは変わらない

base ff42c7ad、size、branch 9e758d0e を比べた。結果 1〜3 と同じく、1 回ごとに負荷が 25 % 未満に 3 回続くのを待った（10 分で打ち切る）。それでも、走らせる直前に読んだ負荷は 0〜56 % で、結果 1〜3（0〜22 %）より高い回があった。その回も表に含めた。表は、p50 の中央値（µs）と、branch の size に対する差である。

| 項目 | 順 | base | size | branch | branch − size |
| --- | --- | ---: | ---: | ---: | ---: |
| percent_width | 1 | 2,102.6 | 2,043.5 | 2,069.4 | +1.3 % |
| percent_width | 2 | 2,044.2 | 2,017.2 | 2,091.2 | +3.7 % |
| absolute_first | 1 | 2,653.6 | 2,690.1 | 2,747.4 | +2.1 % |
| absolute_first | 2 | 2,476.1 | 2,585.2 | 2,694.7 | +4.2 % |
| grid_first | 1 | 458.8 | 455.6 | 472.1 | +3.6 % |
| grid_first | 2 | 438.4 | 444.6 | 456.4 | +2.7 % |
| grid_change | 1 | 338.1 | 331.5 | 337.0 | +1.7 % |
| grid_change | 2 | 315.0 | 321.6 | 328.5 | +2.1 % |
| grid_width | 1 | 390.0 | 379.1 | 390.8 | +3.1 % |
| grid_width | 2 | 369.1 | 367.9 | 380.4 | +3.4 % |

- 5 項目とも、どちらの順でも branch が size より遅かった。差は、#1283 で見たような場面の順によるものではない。
- 倍率を持つノードの無い場面で、branch が `Compute` に足したものは 2 つある。
  - 比較 1 つ。
  - フレームの `LayoutInput unscaled`（約 40 B）。参照を取られる構造体で、Core は `SkipLocalsInit` を使わない（`.locals init`）。そのため、毎回の `Compute` の入口で 0 に埋められる、と仮説を立てた。IL と機械語で、`unscaled` を 0 で埋める命令があるかは確かめていない（未確認）。

### 2 本目: 倍率の道を別のメソッドに出した形（outlined）

`ComputeScaled` と `Dispatch` に分けた形を 9e758d0e に当てて、size、branch と比べた。負荷の待ち方は 1 本目と同じで、走らせる直前に読んだ負荷は 1〜39 % だった。

| 項目 | 順 | size | branch | outlined | branch − size | outlined − size |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| percent_width | 1 | 2,064.2 | 2,068.2 | 2,063.3 | +0.2 % | 0.0 % |
| percent_width | 2 | 2,046.8 | 2,046.6 | 2,031.2 | 0.0 % | −0.8 % |
| absolute_first | 1 | 2,433.2 | 2,561.2 | 2,480.3 | +5.3 % | +1.9 % |
| absolute_first | 2 | 2,427.1 | 2,643.2 | 2,466.4 | +8.9 % | +1.6 % |
| grid_first | 1 | 429.6 | 438.5 | 430.0 | +2.1 % | +0.1 % |
| grid_first | 2 | 419.4 | 444.4 | 430.6 | +6.0 % | +2.7 % |
| grid_change | 1 | 307.5 | 309.8 | 316.2 | +0.7 % | +2.9 % |
| grid_change | 2 | 308.3 | 311.7 | 313.2 | +1.1 % | +1.6 % |
| grid_width | 1 | 352.3 | 357.5 | 362.9 | +1.5 % | +3.0 % |
| grid_width | 2 | 350.7 | 363.0 | 362.1 | +3.5 % | +3.3 % |

- 最初の layout の項目では、差が縮んだ。この項目は、1 回の layout で `Compute` を数万回呼ぶ。
  - `absolute_first`: +5.3・+8.9 % → +1.9・+1.6 %。
  - `grid_first`: +2.1・+6.0 % → +0.1・+2.7 %。
  - `percent_width` は、この回は branch でも差が無く（+0.2・0.0 %）、outlined も 0.0・−0.8 % だった。
  - 縮み方は、`unscaled` がフレームから消えた分という仮説と合う。この形を、この PR のコードにした。
- `grid_change` と `grid_width` は、outlined でも +1.6〜3.3 % 残った。branch の差（+0.7〜3.5 %）と同じ幅である。下の 3 本目で、これはコードの配置の差だと確かめた。

### 3 本目: `grid` の変更と幅のプロファイル（コードの配置）

size と outlined を、`XylemUI.E2E.exe layout-loop grid width|change` で比べた（`cpu-profile`）。どちらも NativeAOT の publish である。
- 時間: 20,000 回のループを、論理プロセッサ 2 に固定して交互に 3 回ずつ走らせた。1 回の pass あたりの時間である。

  | 項目 | size | outlined |
  | --- | --- | --- |
  | width | 284.6〜287.5 µs | 289.3〜301.5 µs |
  | change | 312.0〜316.1 µs | 319.4〜322.7 µs |

  - 1 回の pass の layout の実行は、width で 501 回、change で 757 回で、どちらの木でも同じだった。
  - 差は 2〜3 % で、4 巡の測りと同じ向きである。
- サンプル: Visual Studio の collector（`CpuUsageHigh`）で、40,000 回のループを 1 回ずつ採った。`xperf -a profile -detail` で、関数ごとの重みを比べた。
  - プロセス全体の重みは、width で +3.1 %、change で +4.7 % だった。重みは、固定しない 1 回の実行の、木を作る所まで含めた全体のサンプルである。そのため、上の 1 回の pass の時間の差（約 2〜3 %）とは同じ数にならない。ここで読むのは、関数ごとの割合の違いである。
  - 増えた分は、1 つの関数に集まっていない。`LayoutChild`、`MeasureCache.TryGet`、`KnownDimensionsCached`、`AnySpanned`、`IntrinsicSizer.MaxContent`、`ComputeGrid`、`DistributeUpToLimits` などが、それぞれ 0.2〜0.4 ポイントずつ増えた。
  - `Compute` 自身は、change で 7.46 % → 7.71 % だった。
- 機械語: `dumpbin /disasm` で、2 つの exe の Core の関数 2,814 個を比べた。アドレスを取り除き、関数の中の飛び先は関数の先頭からの差に直してから比べた。
  - 違ったのは 10 個だけである。`Compute` と `ScrollableOverflowOf`（変えた所とその隣）、`NodeProperties` と `WindowImageCache` の静的コンストラクタ、`KeyContextPredicate.Compare.Evaluate`、それに局所関数の名前の番号（`_87_0` → `_91_0` など）が変わっただけの grid の 5 個である。
  - 上で重みの増えた grid の関数は、命令がすべて同じだった。outlined では、`Compute` が 632 命令から 686 命令になり、`ComputeScaled`（252 命令）が増えた。その後ろにある grid の関数は、0x9A0 バイト後ろへずれた。
  - その結果、grid の関数の先頭の 64 バイトの境界に対する位置が変わった。たとえば `ComputeGrid`・`GenerateGridItems`・`PositionGridItem`・`TrackSizing`・`PlaceGridItems` は 32 → 0、`AnySpanned`・`DistributeUpToLimits`・`SizeTracksForSingleSpanItems`・`OnRectChanged` は 0 → 32、`KnownDimensionsCached` は 16 → 48 である。
- 結論:
  - grid の変更と幅の 2〜3 % は、命令の同じ関数が、置かれた位置の違いで遅くなった分である（`bench.mdc` のコードの配置）。倍率の道の仕事ではない。
  - 位置は、ほかの変更が入るたびに動く。そのため、コードで取り戻すことはしない（`bench.mdc`）。
