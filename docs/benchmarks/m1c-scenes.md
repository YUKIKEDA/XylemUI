# M1c: 測ると言ったものを測れていない E2E の場面

行 M1c（Issue #947）は、PR #943 のレビューで見つけた E2E の 4 つの場面を調べた。窓を開かずに直した所は PR #1030 の本文にある。ここには、窓を開いて確かめた結果と、その原因を書く。

どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で測った。場面の窓は `\\.\DISPLAY1`（60 Hz、表示倍率 125 %）に開いた。ほかの作業ツリーのゲートや計測とは、ゲートのロックで順番にした。

## 再現

```powershell
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
dotnet publish samples/Todo -c Release -r win-x64 -o <todo>
<dir>/XylemUI.E2E.exe frames 600 --tree --hover
<dir>/XylemUI.E2E.exe app-startup <todo>/Todo.exe --at-logical 282,52 --runs 3   # ほかの窓を最小化してから
<dir>/XylemUI.E2E.exe event-latency 100
<dir>/XylemUI.E2E.exe wm-size 600 --resizes 100
<dir>/XylemUI.E2E.exe frames 600 --tree --resizes 100
```

## (1) `frames --tree --hover`

29fcf379 で、終了コード 0、`layout_width` × `layout_height` = 798 × 599、`hover_targets` = 0,21、`hover_misses` = 0、`hover_on_other_box` = 0 だった。狙う箱を選ぶ直し（`TreeScene.ChooseTargets`）の計算どおりである。

## (2) Todo の `app-startup`

29fcf379 の 1 回目の確かめでは、`--at-logical 282,52` で 3 回とも印を見つけなかった（`startup_screen_missed` = 3、`closed_with_exit_code_0` = 3）。

**原因:** Todo の窓が、ほかのアプリの窓の下に開いていた。点の位置は合っていた。調べるための一時的な出力（コミットしていない）で、読んだ画像ごとに次を出した。

| 読んだもの | 値 |
| --- | --- |
| 窓の DPI（`GetDpiForWindow`） | 120（125 %） |
| 論理の点 (282, 52) の物理画素（クライアント領域の中） | (352, 65) |
| 窓の矩形 / クライアント領域 | (224, 224)–(767, 721) / 525 × 450（420 × 360 の 125 %） |
| 点の当たりの判定（`WindowFromPoint` の根の窓） | Todo の窓ではない |
| Todo の窓が前面の窓か | いいえ |
| 点の画素 | 10 秒の間、一度も変わらなかった |

E2E の場面の窓は自分を最前面にする（`MonitorChoice.KeepOnTop`）が、`app-startup` が起こすアプリの窓は最前面にならない。前面にいない E2E から起こされた Todo の窓は、前面の窓の下に開いた。

**点が合っていることの確かめ:** 同じ一時的な出力で、最初の画像を読んだ時に Todo の窓を最前面にした（`SetWindowPos(HWND_TOPMOST)`、計測の手順には入れない）。3 回とも、点の当たりの判定は Todo の窓で、画素は `#3366CC` になった（`startup_screen_missed` = 0、起動から画面まで中央値 801 ms、最大 930 ms）。最前面にする操作が時間に入るので、この 3 つの値は起動の記録にはしない。

**点の画素は、5 枚ほどの画像をかけて `#3366CC` になった:** 最初の画像では RGB (30, 30, 30) で、そこから (35, 46, 67)、(39, 61, 105)、(43, 75, 138)、(47, 89, 174)、(51, 102, 204) と、約 16 ms ごとに一直線に変わった。3 回目は (60, 60, 60) から始まった。始まりの色は窓の下にあったものの色で、窓が開く時の DWM の表示の切り替えと見ているが、確かめていない（Todo には (30, 30, 30) の色も、登場の動きも無い）。起動から画面までの値には、この約 67〜83 ms が入っている。M1a と V3c の記録も同じ測り方である。

**直し:** `DisplayWatch` は、画像を読むたびに、印の点の当たりの判定が測るアプリの窓かを確かめる。ほかの窓なら、10 秒待たずに投げる（`.cursor/rules/bench.mdc`「場面が頼る条件は、毎回読み返す」）。12:05 の確かめでは、Todo の窓が覆われていたので、約 2 秒で「Another window covers the app's window at the marker's point」で止まり、Todo のプロセスは終わった。印を見つける記録は、ほかの窓を最小化してから取る（`benchmarks/compare/measure.ps1` と同じ）。

## (3) `event-latency` の取りこぼし

29fcf379 の 1 回目の確かめでは、100 回のうち 97 回を取りこぼした。97 回とも `lost_statistics_behind`（フレーム統計が、試しの Present より前の Present を指したまま）だった。HRESULT の失敗も、Present しなかった回も 0 だった。

**分かったこと:** フレーム統計（`GetFrameStatistics`）が、1 秒以上、前の Present のまま止まる。調べるための一時的な出力で、1 ms ごとの読み取りのたびに統計の値が変わったかを出した。

- 止まる時は続けて止まる。ある回は、2 回目から 14 回目の試しの間、統計は 1 回目の Present のままだった。別の回は 89 回目のまま 90〜92 回目を、93 回目のまま 94〜100 回目を取りこぼした
- 動く時も遅れることがある。ある試しでは、統計は投函から 33 ms 後のリフレッシュを報告したが、それを読めたのは投函から 540 ms 後だった。表示そのものは遅れていない
- 取りこぼしの数は、同じビルドでも回によって 1〜98 回と大きく変わった（下の表）

| 時刻 | 条件 | 取りこぼし（100 回中） |
| --- | --- | --- |
| 10:57 | 29fcf379 | 97 |
| 11:30 | 一時的な出力つき（12 回） | 1（12 回中） |
| 11:32 | 一時的な出力つき | 15 |
| 11:35〜11:40 | ワーカーで `DwmFlush` なし・あり・あり・なし | 21・55・94・95 |
| 11:41〜11:46 | UI スレッドで `DwmFlush` なし・あり・あり・なし | 57・82・33・80 |
| 12:05 | この PR の頭（`post_to_statistics_read_ms` つき） | 98 |

**外せたもの:** `GetFrameStatistics` の説明は、ハードウェアのフリップのキューを持つ機械では、統計が新しくなる前に `DwmFlush` が要ることがある、と書く（[IDXGISwapChain::GetFrameStatistics](https://learn.microsoft.com/en-us/windows/win32/api/dxgi/nf-dxgi-idxgiswapchain-getframestatistics)）。毎回の読み取りの前に、ワーカーで呼んでも UI スレッドで呼んでも、取りこぼしは変わらなかった（上の表、なし・あり・あり・なしの順）。

**分かっていないこと:** 統計が止まる理由。読めた試しの投函から表示までは 26〜40 ms（約 2 リフレッシュ）で、DWM が合成して表示した時の値である（`docs/benchmarks/r3-latency.md`）。続けて Present する `frames` では、統計は 590 フレームのうち 588 で読めている（Present から表示まで 3.5 ms、オーバーレイの面）。表示方式ごとの統計の振る舞いは、PresentMon で表示方式を読まないと分からない。

**この PR でしたこと:** `post_to_statistics_read_ms`（投函から、試しのリフレッシュを読めた読み取りまで）を足した。統計が遅れて届いた試しが、`post_to_display_ms` と並んで見える。12:05 の回では、読めた 2 回の値が `post_to_display_ms` 32.5 ms に対して 80.0 ms だった。

**決めること（オーナー）:** 表示の時刻をどこから取るか。PR #1030 の本文に、選択肢と推奨を書いた。

## (4) `wm-size` の `wm_size_to_draw_ms` の内訳

29fcf379 で、`wm-size 600 --resizes 100` と `frames 600 --tree --resizes 100` を 1 回ずつ流した（ms、100 回の中央値 / p95）。

| 段 | `wm-size` | `frames --tree --resizes` |
| --- | --- | --- |
| `SetWindowPos` から `WM_SIZE` まで（`to_wm_size_ms`） | 0.7137 / 1.6168 | — |
| `WM_SIZE` から窓の同期の描画まで（`wm_size_to_render_ms`） | 0.0062 / 0.0103 | — |
| スワップチェーンの大きさの変更（`swap_chain_resize_ms`） | 1.0119 / 1.8029 | — |
| 窓の核の `Resize` から Draw まで（`core_resize_to_draw_ms`） | 0.1894 / 0.2487 | 0.1955 / 0.3284 |
| `WM_SIZE` から Draw まで（`wm_size_to_draw_ms`） | 1.2071 / 2.0075 | — |
| `WM_SIZE` から Present の終わりまで（`wm_size_to_present_ms`） | 1.4394 / 2.5258 | — |

- **3 つの和:** 中央値の和は 0.0062 + 1.0119 + 0.1894 = 1.2075 ms で、`wm_size_to_draw_ms` の中央値 1.2071 ms と 0.0004 ms 違う。1 回ごとには、3 つは同じ 4 つの時刻の差（`WM_SIZE`、同期の描画、核の `Resize`、Draw の始まり）なので、和は丸めを除いて `wm_size_to_draw_ms` に一致する。印の順が崩れた回は場面が投げ、この回は投げなかった。中央値どうしは足し算にならないので、違いはその分である
- **内訳:** `WM_SIZE` から Draw までの 84 % がスワップチェーンの大きさの変更（`ResizeBuffers` と描き先のビューの作り直し）である。窓の核の `Resize` から Draw までは、スワップチェーンを変えない経路と同じだった（0.1894 と 0.1955 ms）
