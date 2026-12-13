# B3: 設計の PR で測ったこと（入れ物の組）

行 B3 の Grill の 1 巡目が、設計の PR で測ると決めた 3 つの測定の記録である（Issue #1089）。

1. 隠したタブの Scope を止める形と止めない形の比較（2,000 ノードのタブを 20 個）
2. Expander の高さの動き: 中身の高さを動かす形（B）と、Core に倍率の layout の性質を足す形（C）
3. 2 つの区画に 5,000 ノードずつ置いた時の、区切りのドラッグ

あわせて、区切りの RangeValue の読み取り専用（ロードマップの行 B3 の「残りの作業」）を、UIA のクライアントで確かめた（4）。

Windows 11、Intel Core i5-13400F。場面は NativeAOT の Release で、`benchmarks/XylemUI.E2E/scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高くして走らせた（`bench` の規則）。

**場面は作業用で、`main` には入れていない。** 場面のファイル（`benchmarks/XylemUI.E2E/B3DesignCost.cs`）と、C の試作（`LayoutStyle.HeightFactor` と、`LayoutEngine.Compute` でアルゴリズムが出した高さに掛ける 4 行）は、ブランチ `spike/1089-b3-measure`（測ったのはコミット `f7598ac`、区切りの layout の回数を数えたのは `e8799f6`）にだけある。行 B3 の実装の PR は、2 巡目の 11 で決めた場面（`tabs`・`splitview`・`expander`・`viewbox`）を `main` に作る。

2 つの形を、論理プロセッサ 2 で交互に 8 回ずつ（区切りは 6 回）流した。1 回の中で、200 フレームを捨ててから 61 フレームの段ごとの時間を取り、その後の 1,000 フレームの割り当てを `GC.GetAllocatedBytesForCurrentThread` で数えた。表の値は、各回の中央値（p50）の最小〜最大である。窓は作らず、描く先は何もしない作業用の物（`NoTarget`）で、`WindowFrames.RunFrame` を呼んだ。段は、入力（シグナルを書くまで）、`layout`（`LayoutEngine.RunLayoutPass`）、layout の後のフレーム（`RunFrame`）である。

## 1. 隠したタブの Scope（`b3-tabs paused` と `b3-tabs running`）

1 つの列に 20 のタブを置く。タブは 100 行の列で、行は文字の葉 1 つと箱 18 個である（約 2,000 ノード）。各タブは、時計のシグナルを読む Effect を 20 持つ。19 のタブを `Hidden` で隠し、止める形ではその Scope を `Scope.Pause` で止める。

| 値 | 止める | 止めない |
| --- | --- | --- |
| ノード | 40,022 | 40,022 |
| 管理ヒープ（`GC.Collect` の後） | 94.47 MB | 94.47 MB |
| ワーキングセット | 121.7〜147.8 MB | 115.5〜147.8 MB |
| 作る時間 | 76.6〜100.5 ms | 73.5〜105.8 ms |
| 何もしないフレームの合計 | 0.1 µs | 0.1 µs |
| 時計が進むフレームの入力 | 1.5〜1.7 µs（Effect 20 回） | 13.7〜20.2 µs（Effect 400 回） |
| 時計が進むフレームの `layout` と描く段 | 0〜0.1 µs | 0〜0.1 µs |
| 割り当て（1,000 フレーム） | 0 バイト | 0 バイト |

- `Scope.Pause` はノードを保つので、メモリは同じである。隠したタブのメモリを減らすのは、初めて選ばれた時に作ること（9 巡目の決定）だけである
- 止めない形の 20.2 µs の回は、走り終えた時の CPU の負荷（`scene-runs.ps1` の `load_after`）が 90 % だった（ほかの 15 回は 0〜25 %）。走っている間に、ほかの `dotnet` のプロセスが 5 つ、合わせて約 1.9 秒の CPU を使っていた（同じく `busiest_during`）。排他のロック（`.dev/gate-lock.md`）は、ロックを通る実行どうしを順にするだけで、ほかのセッションのビルドのような、ロックを通らないプロセスは止めない。この回を除くと 13.7〜16.4 µs だった
- 差（約 12.5 µs）を、止めない形で余分に走る 380 回の Effect で割ると、1 回あたり約 33 ns である。Effect はノードを変えないので、`layout` は走らない

## 2. Expander の高さの動き（`b3-expand height` と `b3-expand factor`）

30 の区画を 1 つの列に置く。区画は、見出しの文字の葉と、中身（10 行。行は文字の葉 1 つと 8 × 8 の箱 8 つ）を切り抜く箱である（全体で 3,122 ノード）。15 番目の区画の中身（186.2 論理画素）を、t = 1/30 から 29/30 まで動かす。B は中身を切り抜く箱の `Height` を `t × 186.2` にし、C は試作の `LayoutStyle.HeightFactor` を t にする。C の試作は、`LayoutEngine.Compute` で、算法が出した高さに倍率を掛ける。

| 値 | B（高さ） | C（倍率） |
| --- | --- | --- |
| 入力 | 0.4〜0.5 µs | 0.4〜1.9 µs |
| `layout` | 5.3〜6.7 µs | 5.8〜17.2 µs |
| `layout` の最大 | 7.0〜22.5 µs | 6.4〜41.3 µs |
| layout の後のフレーム | 249.3〜282.6 µs | 264.6〜462.7 µs |
| layout の算法が走るノード（1 フレーム） | 9 | 12 |
| 割り当て（1,000 フレーム） | 0 バイト | 0 バイト |
| 確かめの失敗 | 0 | 0 |

- C の 17.2 µs と 462.7 µs は同じ 1 回の値である。その回は、走り終えた時の CPU の負荷（`load_after`）が 63 % で、ほかの 15 回（B と C）は 8〜34 % だった。ほかのプロセスと CPU を分け合ったためと考える（その回の `busiest_during` は記録から消しており、どのプロセスかは確かめていない）。この回を除くと、C の `layout` は 5.8〜6.2 µs、layout の後のフレームは 264.6〜346.5 µs で、B と重なる
- C は、区画の中身の高さを中身から求め直すので、算法が走るノードが 3 つ多い。時間の差は、ばらつきより小さい
- layout の後のフレーム（`WindowFrames.RunFrame`）の段の内訳は、この場面では取っていない。どちらの形でも同じ木の同じ部分が動くので、形を選ぶ材料にはならない。内訳は、行 B3 の実装の 5 つ目（`expander` の場面）が段ごとの時間として測る（設計書 §13.1「入れ物の組」の「測ること」）
- Grill の 3 巡目の 1 で、C（倍率の性質を Core に足す新しい行 L14）にすると、オーナーが決めた（Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981 ）

## 3. 区切りのドラッグ（`b3-split`）

1 つの行に、2 つの区画と幅 1 の線を置く。区画は 500 行の列で、行は文字の葉 1 つ（「Left row 0 with some words to wrap」）と 8 × 8 の箱 8 つである（全体で 10,005 ノード、窓は 1,200 × 800）。ドラッグの 1 フレームで、左の区画の `FlexGrow` を 0.5〜1.5 の間で 0.01 ずつ動かし、右の区画を 2 からその値を引いたものにする。

| 値 | 6 回 |
| --- | --- |
| 入力 | 1.1〜1.6 µs |
| `layout` | 3,197.5〜3,645.6 µs |
| `layout` の最大 | 3,868.1〜4,835.6 µs |
| layout の後のフレーム | 1,959.5〜2,129.6 µs |
| 合計 | 5,168.9〜5,822.6 µs |
| 割り当て（1,000 フレーム） | 0 バイト |
| 確かめの失敗 | 0 |

- **なぜ 3 ms か:** 区画の幅が変わると、1,000 の行がすべて新しい幅の制約で layout し直される。1 フレームで layout の算法が走るノードを数えると 3,114 だった（JIT の Release で数えた。数は時間と違って機械の負荷で変わらない）。文字の葉を同じ大きさの箱にすると 2,986 で、ほとんどが行である。行 1 つにつき約 3 回走る（どの段で何回走るかの内訳は取っていない）。3.3 ms を 3,114 で割ると、1 回あたり約 1 µs で、行 V1a の、幅が変わる時の文字の葉 1 つあたりの費用（`docs/benchmarks/v1a-text-leaf.md`）と同じ程度である
- これは、窓の幅を変えた時に同じ木が払う費用と同じ種類である。区切りに固有の費用ではない
- layout の後のフレームの 2.0〜2.1 ms の段の内訳は、ここでは取っていない。行 B3 の実装の 6 つ目（`splitview` の場面）が段ごとに測った。監視は 1.9〜2.3 µs、描く段は 2.0〜2.1 ms で、ほぼすべてが描く段である（`docs/benchmarks/b3-splitview.md`）
- §11.3 の Layout の予算（120 Hz で 2.0 ms）を超える。Grill の 3 巡目の 3 で、毎回並べ直す形を保ち、多くの行の幅が変わる場面を行 M1b で Flutter・Avalonia・GPUI と比べてから直す所を決めると、オーナーが決めた（Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981 ）

## 4. 区切りの読み取り専用（UIA のクライアントのテスト）

`XylemUI.Desktop.Tests` に作業用のテストを置き、窓に 2 つのノードを置いた。1 つは役 Separator で `Range` と `OnSetRangeValue` を持ち、フォーカスできる。もう 1 つは役 Slider で、同じく `Range` と `OnSetRangeValue` を持つ。UIA のクライアント（`IUIAutomation`）で、それぞれの RangeValue のパターンを取り、`SetValue` を呼んだ。

| 値 | Separator（区切り） | Slider |
| --- | --- | --- |
| UIA の ControlType | Separator | 読んでいない |
| RangeValue の IsReadOnly | true | false |
| `IUIAutomationRangeValuePattern::SetValue` | `0x80131509`（UIA_E_INVALIDOPERATION） | `S_OK` |
| 管理の UIA クライアントの `SetValue` | `InvalidOperationException`（`0x80131509`） | — |
| ハンドラに届いた値 | 無し | 43 |

- XylemUI は accesskit-c 0.23.2（`vendor/versions.lock` 27 行目）を同梱し、それは accesskit_consumer 0.39.2 と accesskit_windows 0.35.2 を使う。consumer の `is_read_only_supported` は Splitter を持たず（0.39.1、0.39.2、上流の `main` の `9f4f4ff`（2026-12-05）で同じ）、IsReadOnly は true になる
- adapter の `SetValue` は、使えない節かどうかだけを見て、読み取り専用を見ない。それでもハンドラに届かなかったので、UIA の側が IsReadOnly を見て断ったと考える。どこで断ったかは確かめていない。行 AX2 で上流の直しを入れた後に、同じ UIA のクライアントのテストで値が届くことを確かめ、IsReadOnly が原因だったことを閉じる
- 上流の AccessKit の issue #866（2026-11-18、開いたまま）が、同じ `0x80131509` を報告し、`is_read_only_supported` に `Role::Splitter` を足す 1 行の直しで動くと書いている
- Narrator では確かめていない
- Grill の 3 巡目の 2 で、役 Separator と `Range` とハンドラを保ち、`Role::Splitter` の直しを行 AX2 で上流に出すと、オーナーが決めた（Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981 ）
