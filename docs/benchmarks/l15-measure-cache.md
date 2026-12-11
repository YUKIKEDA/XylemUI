# L15 の計測のキャッシュ（dirty なノードでも読む）

測るだけの実行で、dirty なノードでも計測のキャッシュを読むようにした（ロードマップの行 L15、Issue #1217、設計書 §3.1「計測のキャッシュ」）。その前と後で、測りとレイアウトの回数と時間を比べた。

## 変えたこと

- `LayoutEngine.LayoutChild` は、測るだけの実行（`commit: false`）なら、ノードが dirty でも `MeasureCache.TryGet` を引く。layout の結果（`CachedKey`）は、今までどおり clean なノードだけが読む。
- 前の形では、dirty なノードはキャッシュを読まなかった。新しいノードは dirty で生まれ、計測では dirty が消えない。そのため新しい部分木の最初の layout では、親が同じキーで問い合わせるたびに子を計算し直した。Flex は子 1 つに、基準の大きさ・自動の最小サイズ・仮の交差軸・本番の配置と何度も問い合わせるので、入れ子の段ごとに回数が増えた。
- 読んでよい理由: ノードを dirty にする経路は、どれもキャッシュを捨てる（`Invalidation.MarkPath` の `DropCaches`、内容の変更の `TryMarkContentChange`、ノードの作成）。だから dirty なノードに残っている項目は、その pass で測ったものである。内容の変更が pass の前に 2 回来たときの 2 回目は、この PR まで捨てていなかったので、捨てるようにした。
- 上流も同じ形である。Taffy は dirty にする時にキャッシュを空にし、読む時は dirty を見ない（v0.15.1 の `src/compute/mod.rs` 330〜361 行目、`src/tree/cache.rs` 254〜279 行目）。Flutter の `_computeIntrinsics` も `_needsLayout` を見ずに覚えた値を返し、`markNeedsLayout` で消す（3.47.8 の `packages/flutter/lib/src/rendering/box.dart` 1583〜1620 行目と 2856 行目）。Avalonia は `Measure` の初めに `IsMeasureValid` を立てるので、同じ pass の 2 回目は同じ大きさなら計算しない（12.1.4 の `src/Avalonia.Base/Layout/Layoutable.cs` 374・382 行目）。

## 測った物と機械

- 測った木（図ごとに下の各節にも書く）:
  - `theme-follow`: 行 B2a の PR #1152 の head 3455e2f（前）と、3455e2f にこの PR の `src/XylemUI.Core` の差分（2527db5）を当てた作業ツリー（後）。
  - `layout`: この PR の base 9443c0a（前）と、この PR の 2527db5（後）。測ったときの head は d3f868b で、`src` は 2527db5 と同じである。
- 機械: Core i5-13400F、Windows 11。NativeAOT の Release、論理プロセッサ 2 に固定、優先度は高（`bench.mdc`）。排他のロックの中で走らせた。
- `theme-follow` の Checkbox と SplitButton は、行 B2a の PR #1152 の head（3455e2f）にしかない。そこで、その head（前）と、その head にこの PR の `src/XylemUI.Core` の差分を当てたもの（後）を比べた。
- L4 の 4 つの場面（`layout`）は、この PR の base（9443c0a）と head を比べた。
- 順番は、前・後・後・前・前・後（`bench.mdc` の釣り合った順番）。1 回ごとに、走らせる前の負荷が 25 % 未満に 3 回続くのを待った。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
<dir>\XylemUI.E2E.exe theme-follow   # 行 B2a の head とその上に L15 を当てた木で
<dir>\XylemUI.E2E.exe layout
```

- 各回は論理プロセッサ 2 に固定し、優先度を高にした（`start /affinity 4 /high`）。
- 走らせる前の負荷は 1〜24 % だった。
- 回数（下の 1 つ目の表）は、`theme-follow` の確かめのビルドで数えた。`ThemeFollowCost.BuildKind` で、残すビルドの最初のフレームの間だけ `UiTree.LayoutRunHook` で数え、部品の数で割った。JIT の Release で走らせ、確かめのビルドはコミットしていない。回数はビルドを替えても同じ値になる（L1a からの `*_first_runs` と同じ数え方）。
- 2026-12-11 の L4 の場面の publish は、途中で Visual Studio の更新が始まり、`findvcvarsall.bat` がリンカを見つけられなくなった。そこで L4 の場面の 2 つの exe は、両方とも `vcvars64.bat` の環境から `-p:IlcUseEnvironmentalTools=true` で publish した。リンカは同じ MSVC 14.52.37025 である。`theme-follow` の 2 つは、更新の前に普通に publish した。

## 結果 1: 部品 1 つあたりの測りとレイアウトの回数（`theme-follow`）

| 部品 | 前 | 後 | 減った回数 | Issue の上限 |
| --- | ---: | ---: | ---: | ---: |
| ToggleButton | 17.153 | 14.153 | 3 | 15 |
| SplitButton | 67.153 | 47.153 | 20 | 48 |
| Checkbox | 71.153 | 30.153 | 41 | 31 |
| Slider | 18.153 | 11.153 | 7 | 12 |

- 前の値は、行 B2a の記録（`docs/benchmarks/b2a-fluent.md`。PR #1152 の head にある）の約 17・67・71・18 回と同じである。
- 小数の 0.153 は、部品のほかの 153 回を 1,000 個で割ったもの。場面の根の 3 つのノードが 1 回ずつ、50 個の行が 3 回ずつ（列が 2 通りの問い合わせで測り、1 回置く）である。行の問い合わせは 2 つともキーが違うので、後でも減らない。
- 残る回数は、キーの違う問い合わせである。CSS Flex は子 1 つを、max-content の幅、min-content の幅（自動の最小サイズ）、決まった幅での高さ、と違う入力で測り、最後に置く。キャッシュは同じキーの 2 回目からしか効かない。
- 減ったのは、入れ子の段ごとに同じキーで問い合わせていた分である。テスト `LayoutMeasureCacheTests.FirstLayout_OfNestedContentSizedContainers_MeasuresTheLeafAsUnderOne` は、内容で大きさの決まる列を 5 段重ねても、1 段のときと葉の計測の回数が同じことを確かめる。前の形では、このテストは落ちる（下の「変異」）。

## 結果 2: 最初のフレームの時間（`theme-follow`、NativeAOT）

1,000 個を作った後の最初のフレームの p50（µs）。2 組（各組は前・後・後・前・前・後）を走らせ、走らせた順に並べた。

| 部品 | 前（1 組目） | 後（1 組目） | 前（2 組目） | 後（2 組目） |
| --- | --- | --- | --- | --- |
| ToggleButton | 7,554 / 6,843 / 6,910 | 6,772 / 6,907 / 6,797 | 7,976 / 8,047 / 7,566 | 7,352 / 7,944 / 7,765 |
| SplitButton | 21,213 / 21,782 / 21,524 | 18,379 / 18,413 / 18,143 | 22,324 / 22,138 / 22,411 | 19,469 / 20,060 / 18,721 |
| Checkbox | 16,117 / 16,498 / 17,084 | 12,653 / 12,044 / 12,277 | 17,901 / 20,399 / 15,450 | 12,942 / 12,917 / 12,233 |
| Slider | 3,796 / 3,712 / 3,752 | 3,502 / 3,855 / 3,759 | 4,682 / 4,205 / 3,692 | 4,186 / 4,316 / 3,826 |

- Checkbox は 15.5〜20.4 ms から 12.0〜12.9 ms に、SplitButton は 21.2〜22.4 ms から 18.1〜20.1 ms になった。前と後の範囲は重ならない。
- 減った時間を、減った回数で割ると、Checkbox は 1 回あたり約 100〜120 ns だった（各組の中央値の差 4.2 ms と 5.0 ms を 41,000 回で割った）。L4 の記録の、S6b の場面の 1 回あたり約 102 ns と同じ程度である（`docs/benchmarks/l4-layout.md`）。SplitButton は約 140〜160 ns（3.1 ms と 2.9 ms を 20,000 回で割った）。
- Checkbox の後の 12 ms のうち、約 3.3 ms はラベルの文字の形作り、約 1.7 ms はチェックの字形である（行 B2a の記録）。どちらもキャッシュの外なので、この変更では減らない。
- ToggleButton（3 回減）と Slider（7 回減）は、前と後の範囲が重なり、差は回ごとのばらつきの中にあった。
- 2 組目の前の 2 回目（Checkbox 20,399 µs）は、走らせた後の負荷が 91 % の回である。
- 作る時間（`checkbox_build_us`）は、1 組目では後の方が長かった（前 5,935〜6,593 µs、後 6,682〜7,112 µs）。2 組目では重なった（前 5,930〜9,092 µs、後 6,522〜7,454 µs）。作る段の通る道は変えていない。作る段は、ノードを作り（`CreateNode`）、付ける（`AppendChild` → `MarkPath`）だけで、変えた行は `LayoutChild` と、内容の 2 回目の変更の枝だけである。作ったばかりのノードには `ContentSnapshot` が無いので、後者の枝にも入らない。
- 1 個あたりの割り当ては、4 つとも前と後で同じだった（4,358.36 / 9,895.96 / 5,654.216 / 8,478.216 B）。

## 結果 3: L4 の 4 つの場面（`layout`、NativeAOT）

この PR の base（前）と head（後）を、2 組（各組は前・後・後・前・前・後）走らせた。表は各側 6 回の p50 の最小〜最大（µs）。

| 場面 | 指標 | 前 | 後 |
| --- | --- | --- | --- |
| S6b の意味 | 最初の layout | 3,426〜4,118 | 3,572〜4,163 |
| | 1 か所の変更 | 21.8〜22.6 | 20.5〜22.4 |
| | 幅の変更 | 621〜795 | 636〜800 |
| CSS の既定 | 最初の layout | 5,381〜5,976 | 5,488〜6,075 |
| | 1 か所の変更 | 35.9〜39.6 | 36.1〜40.1 |
| | 幅の変更 | 668〜801 | 629〜786 |
| `%` あり | 最初の layout | 4,928〜6,173 | 5,195〜6,060 |
| | 1 か所の変更 | 37.2〜42.2 | 37.7〜42.2 |
| | 幅の変更 | 1,844〜2,426 | 1,923〜2,371 |
| wrap | 最初の layout | 2,724〜3,449 | 2,754〜5,373 |
| | 1 か所の変更 | 1,137〜1,576 | 1,107〜1,611 |
| | 幅の変更 | 1,175〜1,381 | 1,152〜1,817 |

- どの指標も、前と後の範囲が重なった。ほかの指標も重なった（各側 6 回の p50 の最小〜最大、µs）。

| 指標 | 前 | 後 |
| --- | --- | --- |
| S6b の意味・固定サイズの行の中の変更 | 6.8〜7.3 | 6.8〜7.2 |
| CSS の既定・固定サイズの行の中の変更 | 21.7〜24.3 | 21.9〜24.0 |
| `%` あり・固定サイズの行の中の変更 | 23.7〜26.5 | 25.9〜26.4 |
| 内容の変更（4 つの場面） | 0.3〜0.4 | 0.2〜0.4 |
| 絶対配置・最初の layout | 2,500〜2,861 | 2,533〜3,135 |
| 絶対配置・変更 | 2.3〜2.4 | 2.3〜2.4 |
| グリッド・最初の layout | 440〜463 | 420〜479 |
| グリッド・変更 | 331〜342 | 313〜349 |
| グリッド・幅の変更 | 385〜399 | 359〜399 |
| スクロール・変更 | 24.4〜24.9 | 22.5〜24.9 |
- 4 つの場面の計算の回数は、前と後で同じだった（最初の layout で 30,201・40,301・40,301・30,001 回、1 か所の変更で 5・8・8・4 回）。この場面は「列の中の行の中の葉」の 2 段なので、同じキーで 2 回問い合わせることがない。後で増えたのは、dirty なノードを測るたびに、当たらないキャッシュを引く分だけである。
- wrap の後の最大（最初の layout 5,373 µs、幅の変更 1,817 µs）は、2 組目の最後の回（後の 6 回目）だけの値である。`scene-runs.ps1` が記録した、その回の間に CPU を使ったプロセスを見ると、XylemUI でも OS でもないプロセスが 1 つ、2.8 秒の実行の間に 3.41 CPU 秒を使っていた。ほかの 11 回では、測っているスクリプトを除いて最も多いプロセスでも 1.66 CPU 秒以下だった。その回は実行の時間も最も長く（ほかは 2.2〜2.7 秒）、S6b の意味と `%` ありの最初の layout も 6 回の中で最も長かった。ほかの 5 回は 2,754〜3,380 µs と 1,152〜1,324 µs で、前の範囲（2,724〜3,449 µs と 1,175〜1,381 µs）と重なる。

## Zero-Alloc

`./build.ps1 -Affected -Parallel -WindowTests Exclude` が通った。`PerformanceAssert.DoesNotAllocate` の呼び出しは、`tests` の 91 ファイルに 122 か所ある（main を取り込んだ head で `grep -ro "PerformanceAssert.DoesNotAllocate(" tests --include=*.cs` の行数、ファイルは `grep -rl` の行数）。ウィンドウを開くテストは CI の windows のジョブで走る。

## 変異

`tests/XylemUI.Core.Tests` を Debug で、変異ごとに走らせた（3,232 件。最後の変異だけは、main を取り込んだ後の 3,233 件）。

| 変異 | 結果 |
| --- | --- |
| ゲートを戻す（dirty のときキャッシュを読まない） | 1 件落ちた（`FirstLayout_OfNestedContentSizedContainers_MeasuresTheLeafAsUnderOne`） |
| キャッシュを捨てない（`DropCaches` から `Clear` を除く） | 30 件落ちた（`LayoutRandomTests`、`LayoutPositionedTests`、`ScrollRangeReuseTests`、この PR の `SetStyle_DropsTheMeasurements` など） |
| 子孫の layout の版を計測のキーから外す | 落ちなかった |
| スタイルの版を計測のキーから外す | 落ちなかった |
| 子の構造の版を計測のキーから外す | 落ちなかった |
| 内容の 2 回目の変更で捨てない（この PR で足した `TryMarkContentChange` の `DropCaches` を除く） | 1 件落ちた（`ContentChange_DropsTheLeafsMeasurements_EachTime`） |

- 版の 3 つの変異は、結果を変えない変異である。スタイルの版と子の構造の版は、`SetStyle` と子の付け外しでしか上がらない（`UiTree.cs` の `Versions.LayoutStyle++` と `Versions.Children++` の 5 か所）。どれも同じ呼び出しの中で `MarkDirty` か `MarkChildrenChanged` を通り、計測のキャッシュを捨てる。だから、古い版の項目が残っていることはない。
- 子孫の layout の版は、子の矩形が変わった時に上がる（`OnRectChanged`）。計測の結果は子の置き場所によらないので、ノードを置いた後には、計測の項目に新しい版を付け直している（`MeasureCache.Restamp`）。この版をキーから外せるかは、行 L12 の実験である。
- オーナーは、この 3 つの変異を「今のコードでは結果を変えない変異」として受け入れ、Issue #1217 を閉じると決めた（[PR #1219 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1219#issuecomment-7623939308)）。版をキーに残すかどうかは、行 L12 で決める。
