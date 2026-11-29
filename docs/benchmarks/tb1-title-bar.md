# TB1: 自前のタイトルバー（Windows）のスパイク

行 TB1 のスパイク（Issue #995）。設計の前に、下調べの 10 項目のうち 1・2・3・6・7・8 と右クリックのメニューを、実機の NativeAOT の実行ファイルで確かめた。4・5・9・10 は流していない。この 4 つは、行 TB1 の実装の PR で確かめる（末尾の「流していない項目」）。

項目ごとの数は、プローブのログ（1 行に 1 つの JSON）から写した。ログは `tb1-title-bar/` に置いた（下の「走らせたもの」）。数ごとに、どのログのどの行から取ったかを書く。

## 試した形

Issue #995 の Grill の 1 巡目で決めた形を、そのまま試す。

- 窓の様式は `WS_OVERLAPPEDWINDOW` のまま。`WM_NCCALCSIZE` で上の辺だけを消す（GPUI の形。`DefWindowProc` に計算させて上を元に戻し、最大化の時は上に `GetSystemMetricsForDpi(SM_CXSIZEFRAME) + SM_CXPADDEDBORDER` を足す）
- 領域の印は Drag・Minimize・Maximize・Close の 4 つ。スナップレイアウトは `HTMAXBUTTON` を返すだけで出す
- ダブルクリック、システムメニュー、Alt+Space は `DefWindowProc` に任せる

spike のコードは main に入れない。ブランチ `spike/995-tb1-title-bar` の `spike/TitleBar/` にある。`XylemUI.slnx` には入れない（前のスパイクと同じ）。XylemUI を参照せず、パッケージは TerraFX.Interop.Windows だけを使う（版はリポジトリの `Directory.Packages.props` から取る）。描画は GDI で、D3D11 もスワップチェーンも使わない。

## 方法

- **日付と機械:** 2026-11-29。Windows 11 10.0.26300.9974（ログの `os` は `10.0.26300.0` で UBR を持たないので、UBR 9974 はレジストリの `UBR` から読んだ）、Intel Core i5-13400F
- **モニタ:** 2 つ（ログの `monitor_rect` と `work_rect`）。主のモニタは 2560 × 1440、拡大率 125%（DPI 120）、作業領域は下の 60 px を除く。もう 1 つは主のモニタの左にあり、1920 × 1080、100%（DPI 96）、作業領域は下の 48 px を除く
- **ビルド:** NativeAOT の Release（win-x64）、発行の警告 0、`TitleBarSpike.exe` は 1,655,808 B（12:04:06 の発行）。コミットはブランチ `spike/995-tb1-title-bar` の `f871070` で、この発行と同じソースである
- **版の違い:** `Probe.cs` の最後の書き換えは 12:03:59 で、`HitList.cs` と `Program.cs` は 0:44 から変わっていない（ファイルの時刻）。12:04 より前に走らせた 3 つ（下の表の `a-hittest`・`s-animations`・`a-animations`）は、その前の `Probe.cs` で走った。前の版の `Probe.cs` は残っていない
- **ログ:** 1 行に 1 つの JSON を、コンソールとファイル（`--log PATH`）に書く。計測の窓の中では書かない
- **時計:** `Stopwatch`。`stopwatch_frequency` は 10,000,000 で、分解能は 100 ns（`summary` の `stopwatch_resolution_ns`）。`WM_NCHITTEST` の 1 回の答えはこの分解能で丸まる
- **割り当て:** `GC.GetAllocatedBytesForCurrentThread()` を答えの前後で読む。時計と数え方は最初の窓の前に 1 回読む（`bench` の規則、PR #951）。数え方が働くことは、わざと 1 つ割り当てる窓（`hit_bench_control`）で確かめる
- **CPU:** 時間を見る走らせ方は `--pin` で行う。プロセスを論理プロセッサ 2 に固定し、優先度を High にする（`Program.cs`）。走らせる前と後の CPU の負荷と、ほかのプロセスは、記録していない

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish spike/TitleBar -c Release -r win-x64 -o <dir>
```

### 窓のモード

| 名前 | 引数 | 窓 |
| --- | --- | --- |
| A | （なし） | `WS_OVERLAPPEDWINDOW`（ログの `style` は `0x00CF0000`）、上の辺を消す、GDI の棒（高さ 32 px、ボタン幅 46 px、96 DPI の値を窓の DPI で拡大。125% で 40 px と 58 px） |
| B | `--no-caption` | A から `WS_CAPTION` を外す（GPUI の様式 `WS_SYSMENU \| WS_THICKFRAME \| WS_MINIMIZEBOX \| WS_MAXIMIZEBOX`、`style` は `0x000F0000`）。拡張様式は A と同じ 0 |
| S | `--system` | OS のタイトルバーのまま。何も横取りせず、メッセージを数えるだけ（比べる基準） |
| M | `--mica` | A に `DWMWA_SYSTEMBACKDROP_TYPE = 2`（`DWMSBT_MAINWINDOW`）と `DwmExtendFrameIntoClientArea(-1)` を足し、クライアントを黒で塗る |

ほかの切り替え: `--dark`（`DWMWA_USE_IMMERSIVE_DARK_MODE`）、`--backdrop N`（Mica 以外の値。3 は Acrylic、4 は Mica Alt）、`--post-mousemove`（Flutter の 500 ms の止まりの対策）、`--eat-ncmousemove`（`WM_NCMOUSEMOVE` を `DefWindowProc` に渡さない）、`--autohide-fix`（最大化の時、自動で隠れるタスクバーの辺を 2 px 空ける。Windows Terminal の形）、`--entries N`（偽の当たりの一覧の数、既定 10,101）、`--seconds N`、`--no-bench`、`--log PATH`。このうち、下の走らせ方で使ったのは `--pin`・`--system`・`--no-caption`・`--mica`・`--seconds`・`--no-bench`・`--log` だけである。

### 棒の当たり

A・B・M の `WM_NCHITTEST` は次の順に答える（GPUI の `events.rs` 955〜1021 行目と同じ順）。

1. 最大化していなければ、上から `SM_CXSIZEFRAME + SM_CXPADDEDBORDER` の帯を `HTTOP`（左端の列は `HTTOPLEFT`、右端の列は `HTTOPRIGHT`）にする
2. クライアントの外（左右と下の枠）は `DefWindowProc` に任せる
3. 残りは、偽の当たりの一覧（`HitList.cs`）を後ろから試し、当たったノードから根へ歩いて最初の印を返す。Drag は `HTCAPTION`、Minimize は `HTMINBUTTON`、Maximize は `HTMAXBUTTON`、Close は `HTCLOSE`、印の前に操作できるノードがあるか印が無ければ `HTCLIENT`

偽の一覧は XylemUI の `DisplayList.Hits`（平らな矩形の一覧、描いた順、後ろから試す）を真似る。0 番が根、1 番が棒（Drag）、2〜4 番が 3 つのボタン、その後に棒の下の中身（行とその升）の 10,096 個が続く。棒は中身より先に描かれるので、棒の上の点は、中身の 10,096 個と 3 つのボタンと棒の 10,100 個を試して当たる（`hit_bench` の `scanned`）。これが最悪の場合である。答えは、棒の算数（Terminal の形）の答えと毎回比べ、違った数を `mismatches` に数える。

ボタンの押下は GPUI の形にする。`WM_NCLBUTTONDOWN` が `HTMINBUTTON`・`HTMAXBUTTON`・`HTCLOSE` なら押したボタンを覚えて 0 を返し、`DefWindowProc` に渡さない。`WM_NCLBUTTONUP` が同じボタンの上なら、`ShowWindowAsync(SW_MINIMIZE / SW_MAXIMIZE / SW_NORMAL)` か `PostMessageW(WM_CLOSE)`。ホバーは `WM_NCMOUSEMOVE` の wParam で決め、`TME_LEAVE | TME_NONCLIENT` で離れたことを追う。閉じるのホバーは `#E81123`。字形は Segoe Fluent Icons（スパイクの間だけ。製品は同梱の Fluent UI System Icons）。

### ログの行

| `event` | いつ | 主な値 |
| --- | --- | --- |
| `start` | 起動 | 引数、OS の版、`stopwatch_frequency`、AOT か、PID、`pinned` |
| `hit_bench` | 窓を開く前（`--no-bench` で省く） | 4 つの点（棒の Drag、閉じる、中身の 1 行目、最後の行）の 1 回の ns（p50・最小・最大、50 回の繰り返しを 200 標本）、`bytes_total`、`scanned` |
| `hit_bench_control` | 同上 | わざと 1 つ割り当てた窓のバイト数（0 でないこと） |
| `window` / `size` / `dpi_changed` | 開いた時、最小化・最大化・元に戻した時、DPI が変わった時 | DPI、枠の値（`SM_CXSIZEFRAME` など）、窓とクライアントの矩形、`DWMWA_EXTENDED_FRAME_BOUNDS`、`DWMWA_CAPTION_BUTTON_BOUNDS`（窓の座標）、モニタと作業領域、タスクバーの状態（`ABM_GETSTATE`、1 が自動で隠れる） |
| `nccalcsize` | 最初の 3 回と、最大化の有無が変わった時 | 提案の矩形、`DefWindowProc` の結果、返したクライアントの矩形 |
| `second` | 下の数のどれかが 0 でない秒 | その秒の `WM_NCHITTEST`・`WM_MOUSEMOVE`・`WM_NCMOUSEMOVE`・`WM_SETCURSOR`・ほかのスレッドから送られた `WM_NCHITTEST`・`WM_GETOBJECT`・`WM_NCPOINTERUPDATE` の数、15 ms の時計（`WM_TIMER`）の最大の間隔、最も長い答え |
| `nc_down` | `WM_NCLBUTTONDOWN` | 当たりの値、入力の元（mouse・pen・touch、`GetMessageExtraInfo`）。`DefWindowProc` に渡したものは、その時間、中で届いたメッセージの列と時間 |
| `after_down` | `DefWindowProc` が戻った後の最初のメッセージ | メッセージと、押下からの時間 |
| `nc_up` / `nc_button` | 離した時、ダブルクリック、右ボタン | 当たりの値、動作 |
| `system_menu` | 窓が自分でシステム メニューを出した時 | 点、`GetSystemMenu` の結果、`TrackPopupMenu` が返したコマンド |
| `nc_pointer` | `WM_NCPOINTERDOWN`・`UP` と、接触ごとの最初の `UPDATE` | ポインタの種類、当たりの値、座標 |
| `syscommand` / `modal` / `activate` / `ncactivate` | その時 | コマンド（`wParam` の上位と下位 4 ビット）、モーダルループとメニューのループの出入り、活性 |
| `backdrop` / `dark_mode` | 開く前 | `DwmSetWindowAttribute` と `DwmExtendFrameIntoClientArea` の HRESULT、読み戻した値 |
| `summary` | 終わる時 | 全体の数、秒あたりの最大、`WM_NCHITTEST` と移動の比、答えと処理全体の ns（p50・p99・最大）、`answer_bytes_total`、`answers_with_bytes`、`scanned_avg`、`mismatches`、`top_band_answers`、`DefWindowProc` に渡した押下の一覧 |

`WM_CONTEXTMENU` と、`SC_KEYMENU` の `lParam`（押したキー）は記録しない。

### 走らせたもの

時刻はログのファイルの最後の書き込みである。`summary` の行が無いログは、`--seconds` の時間の前に止めた走らせ方である。10 本のログは、`tb1-title-bar/<ログ>.jsonl` にある。`--log` の引数と `log` の欄の手元のパスは `<log>/` に置き換えた。ほかの値は、プローブが書いたままである。

| ログ | 時刻 | 窓 | 引数 | `summary` | 使った項目 |
| --- | --- | --- | --- | --- | --- |
| `a-hittest` | 11:25 | A | `--pin --seconds 40` | あり | 1、2 |
| `s-animations` | 12:01 | S | `--system --seconds 90 --no-bench` | なし | 3、右クリック |
| `a-animations` | 12:03 | A | `--seconds 120 --no-bench` | なし | 3、右クリック |
| `a-sysmenu` | 12:04 | A | `--seconds 60 --no-bench` | なし | 3、右クリック、6 |
| `b-animations` | 12:05 | B | `--no-caption --seconds 120 --no-bench` | なし | 3、右クリック |
| `uia-system` | 12:06 | S | `--system --seconds 20 --no-bench` | なし | 8 |
| `uia-custom` | 12:06 | A | `--seconds 20 --no-bench` | なし | 8 |
| `mica` | 12:45 | M | `--mica --seconds 60 --no-bench` | あり | 7 |
| `mica2` | 14:37 | M | `--mica --seconds 60 --no-bench` | あり | 7、2 の参考 |
| `maximize` | 14:44 | A | `--seconds 180 --no-bench` | あり | 6、2 の参考 |

見る項目（3、6、7、右クリック）は、オーナーが窓を操作して見た。目で見た結果は、ログに行が無いものに限り「オーナーが見た」と書く。

## 走らせる前の見込みと結果

`bench` の規則に従い、走らせる前に見込みを書いた。流した項目の分を、結果と並べる。

| 項目 | 最悪 | 実際の幅の見込み | 結果 |
| --- | --- | --- | --- |
| 1. 秒あたりの `WM_NCHITTEST` | マウスの報告の速さ（1,000 Hz のマウスなら 1,000 回/秒）に `WM_SETCURSOR` などの分が加わる | 動かしている間 125〜1,000 回/秒。`WM_MOUSEMOVE` は列でまとまるので、比は 1 以上 | 最大の秒で 109 回、比 1.003（下の 1） |
| 2. 1 回の答え（10,101 個、棒の上） | 10,100 個の矩形を全部試す。ループで 1 個 1 ns として約 10 µs、メッセージの中ではキャッシュが冷えて 2〜3 倍 | ループで 3〜15 µs、メッセージの中で 5〜40 µs。割り当ては 0 バイト | ループの棒の点 8.0 µs。メッセージの中は p50 10.6 µs、p99 25.9 µs、最大 72.8 µs。0 B（下の 2） |
| 3. `WS_CAPTION` の有無 | B で最小化と最大化のアニメーションが出ない | A は S と同じ。B は差が出る見込み（未確認） | 3 つとも違いが見えなかった（下の 3） |

見込みに判定の基準（何回以下、フレームの何%以下なら足りる）は書いていなかった。項目 2 の基準は、数を見た後に「設計への意味」で置いた。

## 1. 秒あたりの `WM_NCHITTEST`

`a-hittest`（A、`--pin`）の 1 回である。手順は「マウスを窓の上で 10 秒、止めずに大きく動かす」だったが、ログの動きはそうなっていない。40 秒のうち `WM_NCHITTEST` が来た秒は 21 秒で、50 回/秒以上の秒は 4 秒（67・109・103・50 回）だけである。109 回/秒は、この 1 つのマウスの、この 1 回の、大半が静かな走らせ方の最大で、上限ではない。

| 値 | 数（`summary` と `second` の行） |
| --- | ---: |
| 走らせた時間（`run_s`） | 39.999 s |
| `WM_NCHITTEST` の合計 | 598 |
| 平均 | 15.0 回/秒（598 ÷ 40 s） |
| 最大の秒（`nchittest_per_s_max`） | 109 回（3.3 s で終わる秒） |
| `WM_MOUSEMOVE` / `WM_NCMOUSEMOVE` の合計 | 414 / 182 |
| `WM_MOUSEMOVE` / `WM_NCMOUSEMOVE` の最大の秒 | 109 / 40 回 |
| `nchittest_per_move` | 1.003（598 ÷ 596） |
| `WM_SETCURSOR` の合計 | 598 |
| ほかのスレッドから送られた `WM_NCHITTEST` | 0 |
| マウスのボタンの押下（`nc_down` の行） | 0 |
| マウスの報告の速さ（Hz） | 記録していない |

109 回が見込みの下端（125 回/秒）より下である理由は、ログからは分けられない。マウスの報告の速さを記録していないので、マウスの速さの上限か、動かし方が遅かったかが分からない。下の 2 の計算は、1,000 回/秒の場合も書く。

`--pin` でない 2 回の走らせ方も `summary` を持つ。最大の秒は `maximize` で 98 回、`mica2` で 100 回、比は 1.005 と 1.011 だった。

## 2. 1 回の答えの時間と割り当て

窓を開く前の繰り返し（`a-hittest` の `hit_bench`、200 標本 × 50 回）:

| 点（論理の座標） | 試した数（`scanned`） | p50（ns） | 最小（ns） | 最大（ns） | 割り当て（`bytes_total`） |
| --- | ---: | ---: | ---: | ---: | ---: |
| 棒の Drag（320, 16） | 10,100 | 8,006 | 7,874 | 8,600 | 0 |
| 閉じる（937, 16） | 10,097 | 7,560 | 7,470 | 10,236 | 0 |
| 中身の 1 行目（10.5, 34.5） | 10,094 | 5,938 | 5,896 | 8,648 | 0 |
| 中身の最後の行（949.5, 637.5） | 97 | 78 | 62 | 82 | 0 |

棒の点は 1 個あたり約 0.79 ns（8,006 ÷ 10,100）である。数え方の確かめ: `hit_bench_control` の `bytes_for_one_object` は 24 で、0 でない。この数え方は、窓の中の割り当てを数える。

実際の `WM_NCHITTEST` の中（`summary`）:

| ログ | `--pin` | 答えの数 | `scanned_avg` / 最大 | 答え p50 / p99 / 最大（µs） | 処理全体 p50 / p99 / 最大（µs） | 割り当て | `mismatches` |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `a-hittest` | あり | 580 | 7,614.5 / 10,100 | 10.6 / 25.9 / 72.8 | 12.8 / 30.8 / 75.2 | 0 B（0 回） | 0 |
| `maximize` | なし | 1,001 | 4,697.7 / 10,100 | 7.3 / 25.6 / 74.1 | 9.1 / 30.4 / 80.0 | 0 B（0 回） | 0 |
| `mica2` | なし | 760 | 8,215.4 / 10,100 | 13.4 / 40.3 / 57.6 | 15.9 / 44.7 / 64.2 | 0 B（0 回） | 0 |

割り当ての列は `answer_bytes_total` と、括弧の中は `answers_with_bytes` である。`a-hittest` の答えの数 580 は、`WM_NCHITTEST` の 598 回から、上の帯の 12 回（`top_band_answers`）と、クライアントの外で `DefWindowProc` に渡した 6 回を引いた数である。答えが一覧を試したことは `scanned_avg` で分かる。1 回に平均 7,614.5 個を試し、最悪の 10,100 個を試した回もある。棒・ボタン・中身のどこに何回答えたかの内訳は、記録していない。時間を見るのは `a-hittest` の 1 回で、残りの 2 回は `--pin` でなく、拡大率の違うモニタの間で窓を動かしたので、参考の数である。

`a-hittest` の p50 と p99 は見込みの幅（5〜40 µs）に入り、最大の 72.8 µs は外れた。72.8 µs は 1 回だけで、4.3 s で終わる秒にある（その秒の `max_answer_ns`）。ほかの秒の最長は 10.4〜28.7 µs である。プローブは答えごとの点も、スレッドが割り込まれたかも残さないので、この 1 回の原因はログから分けられない。

1 秒あたりの費用（`a-hittest` の数から計算した）:

- 109 回/秒 × 答えの p50 10.6 µs = 1.16 ms/秒（1 秒の 0.12%）。処理全体の p50 12.8 µs では 1.40 ms/秒
- 1,000 回/秒 × 10.6 µs = 10.6 ms/秒（1.06%）。1,000 回/秒は、1,000 Hz のマウスの動きが 1 つもまとまらずに届くとした上限である。60 Hz の 1 フレーム（16.7 ms）あたりでは 16.7 回、177 µs になる。処理全体の p50 では 12.8 ms/秒（1.28%）、p99 の 30.8 µs では 30.8 ms/秒（3.1%）

## 3. `WS_CAPTION` の有無と OS の動き

S・A・B の 1 つずつで、オーナーが窓を操作した。操作が起きたことは、`syscommand`・`modal`・`size`・`nc_up`・`nc_button` の行で分かる。`syscommand` の括弧の中は `wParam` の下位 4 ビットで、2 は `HTCAPTION` から、0 はタスクバーやキーなど点の無い所からである。

| 操作 | S（`s-animations`） | A（`a-animations`・`a-sysmenu`） | B（`b-animations`） |
| --- | --- | --- | --- |
| 最小化のボタン | `SC_MINIMIZE`（0）、`size` が minimized | 自前のボタンで `minimize`、2 回 | 自前のボタンで `minimize`、1 回 |
| タスクバーから戻す | `SC_RESTORE`（0） | `SC_RESTORE`（0）、2 回 | `SC_RESTORE`（0） |
| 最大化のボタンと元に戻す | `SC_MAXIMIZE`（0）と `SC_RESTORE`（0） | 自前のボタンで `maximize` と `restore`、3 組 | 自前のボタンで `maximize` と `restore`、1 組 |
| 棒のダブルクリック | `WM_NCLBUTTONDBLCLK` の後 `SC_MAXIMIZE`（2）と `SC_RESTORE`（2）、1 組 | 同じ、2 組 | ログに無い |
| 棒のドラッグ | `SC_MOVE`（2）と `WM_ENTERSIZEMOVE`、1 回 | 同じ、1 回 | ログに無い |
| 枠のリサイズ | `SC_SIZE`（8、`HTBOTTOMRIGHT`）、1 回 | ログに無い | ログに無い |
| Alt+Space | ログに無い | `SC_KEYMENU`（0）の後 `WM_ENTERMENULOOP`、1 回（押したキーは記録していない） | ログに無い |
| 右クリック | 下の「右クリックのシステム メニュー」 | 同じ | 同じ |

ログに行が残らない動きは、オーナーが目で見た。最小化と最大化のアニメーション、Win+Z、最大化のボタンの上のスナップレイアウトは、S・A・B で違いが無かった。A のスナップレイアウトは、`HTMAXBUTTON` を返すだけで出た。画面の端へのスナップ、シェイク、Win+矢印は、確かめていない。B のダブルクリックとドラッグはログに無いので、確かめたとは言えない。

この結果は、このビルド（26300.9974）の、この 2 つの様式の組み合わせのものである。B も `WS_THICKFRAME`・`WS_MINIMIZEBOX`・`WS_MAXIMIZEBOX`・`WS_SYSMENU` を残す（`style` が `0x000F0000`）。

## 右クリックのシステム メニュー

窓ごとに、プローブが受けたメッセージの順:

- **S（`s-animations`）:** `HTCAPTION` の `WM_NCRBUTTONDOWN` を `DefWindowProc` に渡すと、152.6 ms 後に `WM_ENTERMENULOOP` が来た（OS のメニュー）。`WM_NCRBUTTONUP` の行は無い。1 回
- **A の前の版（`a-animations`）:** `HTCAPTION` の右クリックで、`WM_NCRBUTTONDOWN` が 9 行、`WM_NCRBUTTONUP` が 16 行あり、どれも `DefWindowProc` に渡した。`WM_ENTERMENULOOP` は 1 度も来ず、メニューは出なかった。`WM_NCRBUTTONUP` が `WM_NCRBUTTONDOWN` より 7 行多い理由は、ログから分けられない（その版の `Probe.cs` は残っていない）
- **A の今の版（`a-sysmenu`）:** `HTCAPTION` の `WM_NCRBUTTONUP` で、窓が `GetSystemMenu(hwnd, FALSE)` と `TrackPopupMenu(TPM_RETURNCMD | TPM_RIGHTBUTTON)` を呼ぶ（Windows Terminal の形、`Probe.cs` の `ShowSystemMenu`）。2 回とも、`WM_NCRBUTTONUP` の 1.5〜1.7 ms 後に `WM_ENTERMENULOOP` が来て、メニューが出た。`HTTOP` の上の右クリック 1 回では、`DefWindowProc` に渡し、メニューは出なかった
- **B（`b-animations`、今の版）:** A の今の版と同じで、2 回とも出た

`WM_CONTEXTMENU` は数えていない（`Native.cs` に名前はあるが、窓の手続きの `switch` に無い）。`DefWindowProc` が `WM_CONTEXTMENU` まで進んだかは、このログから分からない。窓が出したメニューの 4 回は、どれも `command` が 0（項目を選ばずに閉じた）で、どれも元の大きさの窓だった。最大化の時の Restore・Move・Size の項目の状態と、選んだ項目を `WM_SYSCOMMAND` で返す道は、確かめていない。

## 6. 最大化と、自動で隠れるタスクバー

A を、2 つのモニタで最大化した（125% は `a-sysmenu` の最大化のボタン、100% は `maximize` の最大化のボタン）。比べに、S の最大化（`s-animations`）を並べる。

| 窓とモニタ | `nccalcsize` の提案 / `DefWindowProc` / 返した矩形 | `window_rect` | `client_rect` | `extended_frame_bounds` | `work_rect` |
| --- | --- | --- | --- | --- | --- |
| A、125% | [-9,-9,2569,1389] / [0,29,2560,1380] / [0,0,2560,1380] | [-9,-9,2569,1389] | 2560 × 1380 | [0,0,2560,1380] | [0,0,2560,1380] |
| A、100% | [-1928,148,8,1196] / [-1920,179,0,1188] / [-1920,156,0,1188] | [-1928,148,8,1196] | 1920 × 1032 | [-1920,156,0,1188] | [-1920,156,0,1188] |
| S、125% | — | [-9,-9,2569,1389] | 2560 × 1351 | — | [0,0,2560,1380] |

最大化した窓は、枠の厚さ（`frame_x`、125% で 9 px、100% で 8 px）だけモニタから張り出す。`DefWindowProc` は、上にタイトルの分も足した 38 px（125%）と 31 px（100%）を除く。プローブは上を提案のまま戻して枠の厚さだけを足すので、クライアント領域は作業領域とちょうど重なる。棒の上の端はモニタの上の端（0 と 156）にあり、切れず、隙間も無い。S のクライアント領域は、OS のタイトルバーの 29 px だけ短い。

自動で隠れるタスクバーは、どのログにも無い。`taskbar_state` はすべてのログのすべての行で 0（自動で隠さない）で、`--autohide-fix` の走らせ方も無い。`maximize` は最大化の後 78.9 s 開いていたが、その間に `size` の行は無く、作業領域が変わった跡も無い。オーナーは、最大化した A を見て「切れていないと思います。タスクバーは出ました」と報告した（2026-11-29）。前の版の記録は、これを「自動で隠す設定でも、画面の下にマウスを動かすとタスクバーが出た。Windows Terminal の 2 px の対策は要らなかった」と書いた。しかし、ログの `taskbar_state` は 0 で、その時に自動で隠す設定だったかは分からない。そのため、結果から外した。2 px の対策が要るかは、まだ分からない。タスクバーは 2 つのモニタとも下の辺にあり、ほかの辺も確かめていない。

## 7. Mica（GDI で描いた窓）

| ログ | 引数 | `requested` | HRESULT（set / extend / read） | 読み戻し | 見たこと |
| --- | --- | ---: | --- | ---: | --- |
| `mica` | `--mica` | 2 | `0x00000000` / `0x00000000` / `0x00000000` | 2 | 見ていない。窓は開いて 0.14 s で非活性になり、閉じるまでマウスは来なかった |
| `mica2` | `--mica` | 2 | `0x00000000` / `0x00000000` / `0x00000000` | 2 | オーナーが見た。窓を 4 回ドラッグし、そのうち 3 回でモニタの拡大率が変わった（`dpi_changed` が 3 行） |

`mica2` で、オーナーは次を見た。黒で塗った所が Mica の素材（明るい灰色）になった。GDI で描いた文字とボタンは透明度を持たないので、Mica の上で読めなかった。

計画した比べのうち、`--mica --dark`（暗い Mica）と `--backdrop 4`（Mica Alt）は流していない（`dark_mode` の行も、`requested` が 4 の行も無い）。`mica2` の窓は何度か非活性になった（`activate` が false の行）が、その時に単色に戻ったかは記録していない。DWM の標準のボタンが現れたかも記録していない。

## 8. UIA の木

スクリプト `uia-tree.ps1` は、`AutomationElement.FromHandle` で窓の要素を取り、`TreeWalker` で子を歩く。既定は生の見方（`RawViewWalker`）で、`-ControlView` でコントロールの見方（`ControlViewWalker`）になる。深さは `-Depth` で、既定は 3（窓の要素を 0 段として 3 段目まで）である。

分かっていることは次のとおりで、前の版の記録の結論を支えない。

- スクリプトの出力は残っていない。生とコントロールのどちらの見方で、どの深さで流したかも記録していない
- 前の版の記録は、S と A のどちらにも生の木に TitleBar の子が無く（窓の要素だけ）、メモ帳では子が出た、と書いた。この「子が無い」は、出力の無い今、確かめられない
- `uia-system`（S）の 20 秒で、窓に届いた `WM_GETOBJECT` は最初の 1 秒の 2 回だけである。スクリプトを流していない `a-hittest` と `mica` にも、最初の 1 秒に同じ 2 回がある。スクリプトの問い合わせが S の窓に届いたことは、このログからは分からない
- `uia-custom`（A）では、最初の 1 秒の 2 回の後、窓が活性に戻った 2.4 s の後の秒に 3 回届いた
- メモ帳は、OS の標準のタイトルバーを持つ古典的な Win32 の窓の対照にならない。この機械のメモ帳はストアのパッケージのアプリ（`Microsoft.WindowsNotepad` 11.2609.11.0）で、窓の作りはこの記録で確かめていない。スクリプトが TitleBar の型の要素を見つけられることの対照にだけなる
- 手順にあったナレーターと Inspect での確かめは、記録が無い

標準の Win32 の窓では、OS の代理が TitleBar の要素（System・最小化・最大化・閉じるの子を持つ）を出す、と言われる。S で TitleBar が見えなかったという前の版の結論は、この挙動と食い違う。下の「確かめ直し」で、食い違いがスクリプトの使う UIA の口によることを確かめた。

### 確かめ直し（2026-11-29）

同じプローブ（`f871070` のビルド）の S と A と、OS の標準のタイトルバーを持つ古典的な Win32 の窓（文字コード表、`charmap.exe`、窓のクラス `#32770`）を、1 つずつ開き、`uia-tree.ps1` を生の見方とコントロールの見方で、深さ 6 で流した。窓を開いて 3 秒待ち、2 つの見方で読んでから閉じる手順を、オーナーが手元のスクリプトで流した。出力は `tb1-title-bar/uia-<窓>-<raw|control>.txt`、その間のプローブのログは `tb1-title-bar/recheck-system.jsonl` と `recheck-custom.jsonl` にある。

| 窓 | 生の見方 | コントロールの見方 | 窓に届いた `WM_GETOBJECT` |
| --- | --- | --- | --- |
| S（`TB1 spike (system)`） | 窓の要素だけ | 窓の要素だけ | 6 回（4.0 秒） |
| A（`TB1 spike (custom)`） | 窓の要素だけ | 窓の要素だけ | 4 回（3.1 秒） |
| 文字コード表 | 窓と中の 13 個（グリッド、欄、ボタンなど）。TitleBar は無い | 同じ | — |

- 問い合わせは窓に届いた。前の回のスクリプトを流していないログでは、最初の 1 秒に 2 回だけだった。
- OS の標準のタイトルバーを持つ文字コード表でも、TitleBar の要素は出なかった。このスクリプトが使う .NET の UIA の口（`System.Windows.Automation`）は、OS のタイトルバーの要素を見せない。前の版の結論（S にも A にも TitleBar が無い）は、この口の性質で、OS の性質ではなかった。
- Windows の UIA（`UIAutomationCore`）を使う Inspect での結果は、下に書く。

Windows の UIA を使う Inspect（Windows SDK 10.0.22621.0 の `inspect.exe`、UI Automation のモード、Watch Cursor）で、同じ 3 つの窓を見た（オーナーが見た、2026-11-29）。マウスを棒の題の文字の上と、閉じるボタンの上に置いた。

| 窓 | 棒の題の文字の上 | 閉じるボタンの上 |
| --- | --- | --- |
| 文字コード表（OS の標準のタイトルバー） | 要素を拾った | 要素を拾った |
| S（OS のタイトルバー） | 要素を拾った | 要素を拾った |
| A（上の辺を消し、プローブが描いた棒） | 拾わなかった | 拾わなかった |

- 拾った要素の型（`ControlType`）と名前は、控えていない。
- A の棒の上で Inspect が何も拾わないので、上の辺を消した窓に、OS の代理の TitleBar とボタンの要素は残っていないと読む。自前の棒を木が出しても、OS の要素と二重に読まれることは無い。ただし、拾った要素が TitleBar だったかを控えていないので、型は実装の PR 2 の実機の確かめで読む。
- ナレーターでの読み上げは、流していない。

## 確かめていないこと（このスパイクの外）

- D3D11 の flip のスワップチェーンと DirectComposition での Mica と、その時のフレームの時間・遅れ・起動・大きさ（Issue #995 の「スパイクで測ること」の Mica の後半）
- 本物の表示リストでの答え（XylemUI の `DisplayList.Hits` と、印のある先祖を探す歩き）。このスパイクは同じ形の偽の一覧で測る
- 同期の描画（`SynchronousRenderGuard`）とモーダルループの間に `WM_NCHITTEST` が来た時に、どの表示リストを読むか
- ほかのプロセスから送られた `WM_NCHITTEST` がフレームの途中に来るか（`nchittest_cross_thread` の数だけを見て、0 だった）
- RTL の並び、Windows 11 21H2（22000）

## 分かったこと

| 項目 | 結果 |
| --- | --- |
| 1. 秒あたりの `WM_NCHITTEST` | 窓 A の上でマウスを動かした 40 秒で、平均 15.0 回/秒、最大の秒で 109 回。`WM_MOUSEMOVE` と `WM_NCMOUSEMOVE` の合計の 1.003 倍。ほかのスレッドから送られた分は 0。1 つのマウスの 1 回の走らせ方で、マウスの報告の速さは記録していない |
| 2. 1 回の答え（10,101 個の一覧、後ろから試す） | 実際の `WM_NCHITTEST` の中で、p50 10.6 µs、p99 25.9 µs、最大 72.8 µs（580 回、平均 7,614.5 個を試した）。割り当て 0 B（数え方は 24 B の割り当てを数えた）。簡単な計算との食い違い 0。窓を開く前の繰り返しでは、棒の上の点が最も遅く p50 8.0 µs |
| 3. `WS_CAPTION` の有無と OS の動き | S・A・B で、最小化と最大化のアニメーション、Win+Z、スナップレイアウトに違いは無かった（オーナーが見た）。ダブルクリックの最大化は S と A で確かめ、B ではログに無い。最大化ボタンの上のスナップレイアウトは、`HTMAXBUTTON` を返すだけで出た |
| 右クリックのシステム メニュー | `HTCAPTION` の右クリックを `DefWindowProc` に渡した前の版の A では、メニューのループに 1 度も入らなかった。窓が `GetSystemMenu` と `TrackPopupMenu` を自分で呼ぶと出た（A と B で 2 回ずつ）。S では `DefWindowProc` がメニューを出した。項目を選んだ時の動きは確かめていない |
| 6. 最大化と、自動で隠れるタスクバー | 125% と 100% のモニタで、最大化した A のクライアント領域は作業領域とちょうど重なり、棒の上は切れず、隙間も無かった。自動で隠れるタスクバーはどのログにも無い |
| 7. Mica（GDI で描いた窓） | `DWMWA_SYSTEMBACKDROP_TYPE` を 2（Mica）にし、`DwmExtendFrameIntoClientArea` を -1 にすると、どちらも S_OK で、読み戻しも 2。黒で塗った所が Mica の素材（明るい灰色）になった。GDI で描いた文字とボタンは透明度を持たないので、Mica の上で読めなかった（オーナーが見た）。暗い Mica、Mica Alt、非活性は確かめていない |
| 8. UIA の木 | 確かめ直しで、Inspect は、OS のタイトルバーの窓（S と文字コード表）では棒と閉じるボタンの上で要素を拾い、上の辺を消した A では拾わなかった（オーナーが見た。要素の型は控えていない）。.NET の UIA の口のスクリプトは、標準の窓でも TitleBar を見せない |

## 設計への意味

- **当たり判定（2 巡目の 1）:** 基準を、1 回の答えの最大が 60 Hz の 1 フレーム（16.7 ms）の 1% 未満（167 µs 未満）とする。この基準は、走らせる前でなく、数を見た後に置いた。オーナーはこの基準を確認した（2026-11-29、PR #1010 の会話）。最大は `a-hittest` で 72.8 µs（16.7 ms の 0.44%）、処理全体で 75.2 µs（0.45%）、`--pin` でない 2 回を含めても、答えで 74.1 µs（0.44%）、処理全体で 80.0 µs（0.48%）だった。1,000 回/秒が届いても、p50 で 1 秒の 1.06% である。この基準で、最後の表示リストをそのたびに後ろから試す形は足りる。GPUI のように前のマウスの当たりを使い回す必要は無い。ただし、これは次の条件の上の結論である。一覧は `DisplayList.Hits` の代役（平らな矩形の一覧）で、本物の一覧と、印のある先祖を探す歩きでは測っていない。同期の描画とモーダルループの間は確かめていない。マウスのボタンを押していない移動だけで、走らせたのは 1 回、機械の負荷は記録していない
- **右クリック（1 巡目の 5 を、2 巡目の 2 で直した）:** 右クリックのメニューは、ホストが自分で出す。ダブルクリックは S と A で `DefWindowProc` が最大化した。Alt+Space は A で 1 回、`SC_KEYMENU` の後にメニューのループに入ったが、押したキーを記録していないので、Alt+Space だったとはログから言えない
- **窓の様式（1 巡目の 4）:** `WS_CAPTION` を残しても外しても、見た範囲では違いが見えなかった。残す決定の理由は、この結果と、比べた実装（Avalonia・Windows Terminal・Flutter のプラグイン）が残すこと（Issue #995 の 1 巡目の 4）である。B のダブルクリックとドラッグ、画面の端へのスナップ、シェイク、Win+矢印は見ていない
- **最大化:** GPUI の `WM_NCCALCSIZE` の形で、125% と 100% で上の縁が崩れなかった。自動で隠れるタスクバーの扱いは、まだ決められない
- **a11y（2 巡目の 5）:** 2 巡目の 5 は、前の版の記録の「OS のタイトルバーも UIA に TitleBar の要素を出さない」に立っていた。確かめ直しでは、OS のタイトルバーの窓は要素を出し、上の辺を消した窓は出さなかった。上の辺を消すと OS の代理の要素は消えるので、木の棒と二重に読まれることは無く、2 巡目の 5 の形（木の棒が役 TitleBar を持つ）で足りる。要素の型とナレーターの読み上げは、実装の PR 2 の実機の確かめで読む

### 測っていない推測（Mica、1 巡目の 6 と 2 巡目の 4）

この節は測っていない。GDI の窓で分かったのは、Mica の素材が今の窓の作りでも出ること、その上に透明度を持たない描き方で描いた文字とボタンは読めないこと、の 2 つだけである。ここから、Mica の上に文字と部品を描くには透明度を持てる描き方が要り、今の D3D11 の不透明のスワップチェーン（`CreateSwapChainForHwnd`）のままでは描けず、DirectComposition の premultiplied のスワップチェーン（GPUI の形）に変える必要がある、と推した。flip のスワップチェーンでも DirectComposition でも試していない。この経路のフレームの時間、Present から表示までの遅れ、起動、大きさは、行 TB1 の実装の 4 つ目の PR（Mica）で測る（設計の PR #1012 の §6.0.2「実装の PR」と「測ること」の 2・3）。

## 流していない項目

4（拡大率 100% と 150% の `DWMWA_CAPTION_BUTTON_BOUNDS`）、5（縁と角の見た目の比べ）、9（`HTCAPTION` を押したまま止めた時の止まりと、非活性からのクリック）、10（タッチとペン）は、行 TB1 の実装の 2 つ目の PR（Windows のホスト）の実機の確かめで行う（オーナーが決定、2026-11-29。設計の PR #1012 の §6.0.2「確かめ方」と「実装の PR」）。暗い Mica、Mica Alt、非活性の時の Mica は、4 つ目の PR（Mica）で行う。`--dark`（`DWMWA_USE_IMMERSIVE_DARK_MODE`）も流しておらず、上の辺を消した窓で、この属性が縁・影・キャプション ボタンの色に効くかは確かめていない。自動で隠れるタスクバー（上の 6）は、確かめ直しが要る（実装の PR 2）。UIA の木（上の 8）は確かめ直した。要素の型とナレーターは、実装の PR 2 で読む。

設計書 §8.8 の古い文（Windows は `DwmExtendFrameIntoClientArea` と `WM_NCHITTEST`）、§11.2 の表の「Supported（§8.8 の DWM API）」、`docs/roadmap.md` の行 TB1 の文（実装の 4 つの PR と Issue #995）は、設計の PR #1012 が書き直す。
