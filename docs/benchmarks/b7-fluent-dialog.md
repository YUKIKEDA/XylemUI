# B7 の Fluent のダイアログ: 480 をまたぐ時の割り当て

行 B7 の Fluent の見た目（Issue #1065、PR #1429）の続き。#1429 のマージ後の問い（https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7862942406）のとおり、#1429 の場面 `fluent-dialog` を NativeAOT で測り、窓の幅が 480 をまたぐたびに 40 B を確保していたボタンの並びを、確保しない形に変えた。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene fluent-dialog -Runs 3 -Out <file.jsonl>
```

場面は窓を開かない。`scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にして、`gate-exclusive.sh` の下の 1 回の測定の中で走らせた。機械は 13th Gen Intel Core i5-13400F。前は `main` の `8aa244b3`（#1429 のマージ）、後はこのブランチの `65e041fe` で、どちらも NativeAOT の Release で発行した（警告 0）。実行ファイルはどちらも 11,980,288 B で、同じ大きさである。

走らせた順は、前を 3 回、続けて後を 3 回である。交互にしていないので、時間は前と後を比べる値にしない（`.cursor/rules/bench.mdc`）。この PR が変えたのは割り当てで、割り当ての値は 3 回とも同じである。

## 場面 `fluent-dialog`

`benchmarks/XylemUI.E2E/FluentDialogCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite、`FluentRoot.Wrap` の明るいテーマ）に、文字のボタン 1,000 個の列と、`Fluent.Dialog` と `Fluent.DialogButtons` の確認のダイアログを置く。時計は 1 フレームに 16 ms 進む。

| 項目 | 前 `8aa244b3` | 後 `65e041fe` | 読み方 |
| --- | --- | --- | --- |
| 480 をまたぐフレームの割り当て（B / フレーム） | 40、40、40 | 0、0、0 | 470 と 490 を交互に 100 フレーム |
| 480 をまたいで並びの向きが変わったフレーム | 100 | 100 | 100 フレームのすべて |
| 開く動きのフレームと割り当て | 16 フレーム、0 B | 16 フレーム、0 B | 面の拡大と不透明度、背景の不透明度の 250 ms |
| 閉じる動きのフレームと割り当て | 16 フレーム、0 B | 16 フレーム、0 B | 同じ 250 ms |
| 開いたまま何も変えないフレームの割り当て（B / フレーム） | 0 | 0 | 1,000 フレーム |
| 800 と 820 の間の大きさの変更の割り当て（B / フレーム） | 0 | 0 | 1,000 フレーム。480 をまたがない |
| 同じ変更で並びの向きが変わったフレーム | 0 | 0 | |
| 同じ変更で layout が走ったノードの数（1,000 フレームの和） | 2,011,000 | 2,011,000 | 1 フレームに 2,011 ノード |
| 開くフレームの signal の書き込み（µs、3 回の中央値の幅） | 24.5〜32.3 | 22.9〜28.4 | 交互でないので比べない |
| 開くフレームの layout（µs、同じ） | 48.0〜58.9 | 43.3〜49.9 | 同じ |
| 開くフレームの残り（µs、同じ） | 2.3〜3.0 | 2.1〜2.6 | 同じ |
| 走りの前の機械の負荷（%） | 1、1、15 | 23、12、6 | `scene-runs.ps1` が読んだ値 |

## 読み方

- 前の 40 B は、窓の幅が 480 をまたいで並びの向きが変わるたびに、`ThemeLayout.StackRow` が作っていた `LayoutAlgorithm.Flex` の 1 つである。後は、ダイアログのボタンの並びを Fluent の見た目にする時（`Fluent.DressDialogButtons`）に、`ThemeLayout.RowStack` が横に並べる形と縦に積む形の 2 つの `Flex` を作り、またぐ時はどちらかを置くだけにした。この変更のほかに割り当てを変えるものは無く、後の 0 B はこの 1 つが消えた分である。Theme.Fluent のテスト `Dialog_CrossingTheNarrowWindow_AllocatesNothing` が同じことを確かめる。
- 2 つの `Flex` は並びごとに作り、静的な値にしない。`Flex` は並びの `FlexProps` をそのまま持ち、その中に Fluent の `DIALOG_GAP` の 8 px（`DressDialogButtons` が `RowStack` を作る前に置く `Gap`）と、並びが持つほかの flex の値が入る。`ThemeLayout` は Primitives の中にあって Fluent の間を知らないので、静的な 2 つの値にすると、Fluent の 8 px を Primitives に書くか、並びの値を捨てることになる。作るのはダイアログを開いた時に 1 回で、フレームの道の外である。前も同じ時に `Flex` を 1 つ作っていた（Effect の最初の実行）ので、開く時の割り当ては `RowStack` と `Flex` の 1 つ分増える。
- またぐフレームは 100 フレームのすべてで並びの向きを変えた。800 と 820 の間の変更は 480 をまたがないので、狭い窓かどうかの `Computed` の値は変わらず、並びの Effect は走らない。向きは変わらず、割り当ても 0 B である。
- 大きさの変更で layout が走ったノードは、1 フレームに 2,011 で、前と後で同じである。窓の幅が変わると、1,000 個のボタンとその文字を含む窓の木と、ダイアログのポップアップの木が layout し直される。この PR は木の形も layout の範囲も変えていない。
- 開く動きと閉じる動きは、250 ms を 16 ms ずつ進めて 16 フレームで終わり（15 フレームで 240 ms、16 フレーム目の 256 ms で 250 ms を越える）、割り当ては 0 B である。前と後で同じである。
- 開くフレームの 3 つの時間は、前と後の幅が重なっている。走らせた順が前 3 回、後 3 回で交互でないので、差は結果にしない。この PR が開くフレームで変えたのは、上の `RowStack` と `Flex` を 1 つずつ多く作ることだけで、layout の範囲も描く中身も変えていない。
