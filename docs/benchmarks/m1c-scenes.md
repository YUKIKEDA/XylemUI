# M1c: 測ると言ったものを測れていない E2E の場面

行 M1c（Issue #947）は、PR #943 のレビューで見つけた E2E の 4 つの場面を調べた。窓を開かずに直した所は PR #1030 の本文にある。ここには、窓を開いて確かめた結果と、その原因を書く。

どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で測った。場面の窓は `\\.\DISPLAY1`（60 Hz、表示倍率 125 %）に開いた。ほかの作業ツリーのゲートや計測とは、ゲートのロックで順番にした。

## 再現

```powershell
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
dotnet publish samples/Todo -c Release -r win-x64 -o <todo>
<dir>/XylemUI.E2E.exe frames 600 --tree --hover
<dir>/XylemUI.E2E.exe app-startup <todo>/Todo.exe --at-logical 282,52 --runs 3 --idle   # ほかの窓を最小化してから
<dir>/XylemUI.E2E.exe event-latency 100 --presentmon <PresentMon-2.6.0-x64.exe>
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

**点の画素は、5 枚ほどの画像をかけて `#3366CC` になった:** 最初の画像では RGB (30, 30, 30) で、そこから (35, 46, 67)、(39, 61, 105)、(43, 75, 138)、(47, 89, 174)、(51, 102, 204) と、約 16 ms ごとに一直線に変わった。3 回目は (60, 60, 60) から始まった。始まりの色は窓の下にあったものの色で、窓が開く時の DWM の表示の切り替えと見ているが、確かめていない（Todo には (30, 30, 30) の色も、登場の動きも無い）。起動から画面までの値には、この約 67〜83 ms が入っている。M1a と V3c の記録も同じ測り方である。オーナーは、記録に書くだけにし、起動の値からは引かないと決めた（Issue #947 の Q3）。

**直し:** `DisplayWatch` は、画像を読むたびに、印の点の当たりの判定が測るアプリの窓かを確かめる。ほかの窓なら、10 秒待たずに投げる（`.cursor/rules/bench.mdc`「場面が頼る条件は、毎回読み返す」）。12:05 の確かめでは、Todo の窓が覆われていたので、約 2 秒で「Another window covers the app's window at the marker's point」で止まり、Todo のプロセスは終わった。印を見つける記録は、ほかの窓を最小化してから取る（`benchmarks/compare/measure.ps1` と同じ）。

**ほかの窓を最小化した記録（オーナーの決定、Q4）:** 7183f63e の E2E と Todo で、Shell の `MinimizeAll` の後に `app-startup <todo>/Todo.exe --at-logical 282,52 --runs 3 --idle` を流し、終わってから `UndoMinimizeALL` で戻した（12:59〜13:00）。Todo のコードはこの PR で変えていない。

| 指標 | 値 |
| --- | --- |
| `startup_screen_missed` / `closed_with_exit_code_0` | 0 / 3 |
| 起動から、ボタンの色が画面に出るまで | 中央値 803.7 ms、最大 828.2 ms（3 回） |
| 何もしていないときの CPU（10 秒） | 0 ms が 2 回、15.6 ms が 1 回 |
| 何もしていないときの working set | 中央値 60.5 MB、最大 61.2 MB |
| 何もしていないときの private bytes | 中央値 66.8 MB、最大 67.6 MB |
| `Todo.exe` | 5,965,824 バイト |

private bytes は、V3c の記録（59.6〜61.2 MB）より約 6 MB 多く、M1a の目安（64 MB 以下）を超えた。`Todo.exe` も V3c の 3,700,736 バイトから増えている。この PR は Todo と製品のコードを変えていないので、V3c の後に main に入った変更の分である。どの変更の分かは調べていない。オーナーは、V3c の後の main の版を測って増やした変更を探す行にすると決めた（Issue #947 の Q5、行 Q19）。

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

**この PR でしたこと:** `post_to_statistics_read_ms`（投函から、試しのリフレッシュを読めた読み取りまで）を足した。統計が遅れて届いた試しが、`post_to_display_ms` と並んで見える。6a89e863 の回では、読めた 2 回の値が `post_to_display_ms` 32.5 ms に対して 80.0 ms だった。

**表示の時刻は PresentMon から取る（オーナーの決定、Q1）:** `event-latency [samples] --presentmon <exe>` は、PresentMon 2.6.0 で自分のプロセスを追う。試しごとに、投函から次の投函までに呼び出しが始まった Present を取り、その表示を `CPUStartQPC` に `MsUntilDisplayed` を足した時刻とする（`presentmon_post_to_display_ms`）。フレーム統計も読み続け、待ちは 1 秒から 150 ms にした。試しを、PresentMon の表示方式と、統計が報告したかで数える。

- PresentMon は、追った中の最後の 2 つの Present の行を書かなかった（7183f63e と cf0264c3 の 3 回とも、100 回中 99・100 回目。追うのを最後の試しの 2 秒後に止めても同じで、統計はその 2 つを報告した）。65f1f037 から、試しの後に、試しでない Present を 2 つ続ける。その後の行は試しに割り当てない。

65f1f037 の回（13:42、100 回）:

| 指標 | 値 |
| --- | --- |
| 投函から Present の呼び出しまで（`post_to_present_call_ms`） | 中央値 0.24 ms、p95 0.59 ms |
| 投函から表示まで、PresentMon（`presentmon_post_to_display_ms`） | 中央値 25.9 ms、p95 42.5 ms、最大 46.2 ms（100 回） |
| PresentMon が追えなかった試し（`presentmon_lost`） | 0 |
| 表示方式（`present_modes`） | `Composed: Flip` が 100 |
| 投函から表示まで、フレーム統計（`post_to_display_ms`） | 中央値 26.2 ms（26 回） |
| 統計が報告しなかった試し | 74（すべて `Composed: Flip`） |

7183f63e の 2 回（13:08・13:09）と cf0264c3 の 1 回（13:17）も、表示方式はすべて `Composed: Flip` で、PresentMon の中央値は 26.9・27.1・27.8 ms（それぞれ 98 回）、統計が報告しなかった試しは 83・96・89 回だった。

- 統計が報告した試しの値は、PresentMon の値と合う（中央値 26.2 と 25.9 ms）。統計は、報告する時は正しい
- 統計が止まった試しも、PresentMon では表示されていた（どの回も `presentmon_lost` は 0〜2 で、2 は上の最後の 2 回）。止まるのは統計の側で、表示ではない
- 試しは 1 つずつ間を空けて Present するので、窓は DWM の合成で出る（`Composed: Flip`）。R3 の覆われた窓は、続けて Present する `frames` で同じ `Composed: Flip` だったが、統計から Present から表示まで（28.9 ms など）を読めていた（`docs/benchmarks/r3-latency.md`）。統計が止まるのは、合成で、間を空けて Present する時である

**製品のフレームの時計（Q2）:** 遅い描き始め（§2.11）は `D3D11Renderer.TryReadLastRefresh` で同じ統計を読む。待っていた後に頼むフレームは遅い描き始めを使わない（`Win32FrameScheduler` の `_requestedFromIdle`）。続けて描く時は、合成でもオーバーレイでも統計は動いている（R3、この行の `frames`）。間を空けたフレームの後に遅い描き始めが古いリフレッシュを読む場合があるかは、PresentMon の記録からは決まらない。オーナーは、これを測る行にすると決めた（Issue #947 の Q2、行 Q18）。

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
