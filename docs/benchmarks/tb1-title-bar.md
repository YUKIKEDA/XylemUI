# TB1: 自前のタイトルバー（Windows）のスパイク

行 TB1 のスパイク（Issue #995）。設計の前に、下調べの 10 項目のうち、設計の判断に効く 1・2・3・6・7・8 と右クリックのメニューを、実機の NativeAOT の実行ファイルで確かめた。結果は末尾の「記録」と「分かったこと」にまとめた。項目ごとの節は、手順の枠として残す（「記入」の表は埋めていない）。4・5・9・10 は流していない（「分かったこと」の最後）。

Issue #995 の 1 回目の Grill で決まっている形を、そのまま試す。

- 窓の様式は `WS_OVERLAPPEDWINDOW` のまま。`WM_NCCALCSIZE` で上の辺だけを消す（GPUI の形。`DefWindowProc` に計算させて上を元に戻し、最大化の時は上に `GetSystemMetricsForDpi(SM_CXSIZEFRAME) + SM_CXPADDEDBORDER` を足す）
- 領域の印は Drag・Minimize・Maximize・Close の 4 つ。スナップレイアウトは `HTMAXBUTTON` を返すだけで出す
- ダブルクリック、システムメニュー、Alt+Space は `DefWindowProc` に任せる

spike のコードは main に入れない。ブランチ `spike/995-tb1-title-bar` の `spike/TitleBar/` にある。`XylemUI.slnx` には入れない（前のスパイクと同じ）。XylemUI を参照せず、パッケージは TerraFX.Interop.Windows だけを使う（版はリポジトリの `Directory.Packages.props` から取る）。描画は GDI で、D3D11 もスワップチェーンも使わない。

## 方法

- **機械:** Windows 11 10.0.26300、Intel Core i5-13400F。日付と UBR は記入する
- **ビルド:** NativeAOT の Release（win-x64）。発行の警告の数と実行ファイルの大きさを記入する
- **ログ:** 1 行に 1 つの JSON を、コンソールとファイル（既定は今のフォルダの `titlebar-<モード>-<時刻>.jsonl`）に書く。計測の窓の中では書かない
- **時計:** `Stopwatch`。この機械の分解能は `start` の行の `stopwatch_frequency` から決まる（10 MHz なら 100 ns）。`WM_NCHITTEST` の 1 回の答えはこの分解能で丸まる
- **割り当て:** `GC.GetAllocatedBytesForCurrentThread()` を答えの前後で読む。時計と数え方は最初の窓の前に 1 回読む（`bench` の規則、PR #951）。数え方が働くことは、わざと 1 つ割り当てる窓（`hit_bench_control`）で確かめる
- **CPU:** 時間を比べる走らせ方は `--pin`（論理プロセッサ 2、優先度 High）で行う

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish spike/TitleBar -c Release -r win-x64 -o <dir>
```

### 窓のモード

| 名前 | 引数 | 窓 |
| --- | --- | --- |
| A | （なし） | `WS_OVERLAPPEDWINDOW`、上の辺を消す、GDI の棒（高さ 32 px、ボタン幅 46 px、96 DPI の値を窓の DPI で拡大） |
| B | `--no-caption` | A から `WS_CAPTION` を外す（GPUI の様式 `WS_SYSMENU \| WS_THICKFRAME \| WS_MINIMIZEBOX \| WS_MAXIMIZEBOX`）。拡張様式は A と同じ 0 |
| S | `--system` | OS のタイトルバーのまま。何も横取りせず、メッセージを数えるだけ（比べる基準） |
| M | `--mica` | A に `DWMWA_SYSTEMBACKDROP_TYPE = 2`（`DWMSBT_MAINWINDOW`）と `DwmExtendFrameIntoClientArea(-1)` を足し、クライアントを黒で塗る |

ほかの切り替え: `--dark`（`DWMWA_USE_IMMERSIVE_DARK_MODE`）、`--backdrop N`（Mica 以外の値。3 は Acrylic、4 は Mica Alt）、`--post-mousemove`（Flutter の 500 ms の止まりの対策）、`--eat-ncmousemove`（`WM_NCMOUSEMOVE` を `DefWindowProc` に渡さない）、`--autohide-fix`（最大化の時、自動で隠れるタスクバーの辺を 2 px 空ける。Windows Terminal の形）、`--entries N`（偽の当たりの一覧の数、既定 10,101）、`--seconds N`、`--no-bench`、`--log PATH`。

### 棒の当たり

A・B・M の `WM_NCHITTEST` は次の順に答える（GPUI の `events.rs` 955〜1021 行目と同じ順）。

1. 最大化していなければ、上から `SM_CXSIZEFRAME + SM_CXPADDEDBORDER` の帯を `HTTOP`（左端の列は `HTTOPLEFT`、右端の列は `HTTOPRIGHT`）にする
2. クライアントの外（左右と下の枠）は `DefWindowProc` に任せる
3. 残りは、偽の当たりの一覧（`HitList.cs`）を後ろから試し、当たったノードから根へ歩いて最初の印を返す。Drag は `HTCAPTION`、Minimize は `HTMINBUTTON`、Maximize は `HTMAXBUTTON`、Close は `HTCLOSE`、印の前に操作できるノードがあるか印が無ければ `HTCLIENT`

偽の一覧は XylemUI の `DisplayList.Hits`（平らな矩形の一覧、描いた順、後ろから試す）を真似る。0 番が根、1 番が棒（Drag）、2〜4 番が 3 つのボタン、その後に棒の下の中身（行とその升）が続く。棒は中身より先に描かれるので、棒の上の点は中身の 10,096 個を全部試してから当たる。これが最悪の場合である。答えは、棒の算数（Terminal の形）の答えと毎回比べ、違った数を `mismatches` に数える。

ボタンの押下は GPUI の形にする。`WM_NCLBUTTONDOWN` が `HTMINBUTTON`・`HTMAXBUTTON`・`HTCLOSE` なら押したボタンを覚えて 0 を返し、`DefWindowProc` に渡さない。`WM_NCLBUTTONUP` が同じボタンの上なら、`ShowWindowAsync(SW_MINIMIZE / SW_MAXIMIZE / SW_NORMAL)` か `PostMessageW(WM_CLOSE)`。ホバーは `WM_NCMOUSEMOVE` の wParam で決め、`TME_LEAVE | TME_NONCLIENT` で離れたことを追う。閉じるのホバーは `#E81123`。字形は Segoe Fluent Icons（スパイクの間だけ。製品は同梱の Fluent UI System Icons）。

### ログの行

| `event` | いつ | 主な値 |
| --- | --- | --- |
| `start` | 起動 | 引数、OS の版、`stopwatch_frequency`、AOT か、PID |
| `hit_bench` | 窓を開く前（`--no-bench` で省く） | 4 つの点（棒の Drag、閉じる、中身の 1 行目、最後の行）の 1 回の ns（p50・最小・最大、50 回の繰り返しを 200 標本）、`bytes_total`、`scanned` |
| `hit_bench_control` | 同上 | わざと 1 つ割り当てた窓のバイト数（0 でないこと） |
| `window` / `size` / `dpi_changed` | 開いた時、最小化・最大化・元に戻した時、DPI が変わった時 | DPI、枠の値（`SM_CXSIZEFRAME` など）、窓とクライアントの矩形、`DWMWA_EXTENDED_FRAME_BOUNDS`、`DWMWA_CAPTION_BUTTON_BOUNDS`（窓の座標）、モニタと作業領域、タスクバーの状態（`ABM_GETSTATE`、1 が自動で隠れる） |
| `nccalcsize` | 最初の 3 回と、最大化の有無が変わった時 | 提案の矩形、`DefWindowProc` の結果、返したクライアントの矩形 |
| `second` | マウスが動いた秒ごと | その秒の `WM_NCHITTEST`・`WM_MOUSEMOVE`・`WM_NCMOUSEMOVE`・`WM_SETCURSOR`・ほかのスレッドから送られた `WM_NCHITTEST`・`WM_GETOBJECT`・`WM_NCPOINTERUPDATE` の数、15 ms の時計（`WM_TIMER`）の最大の間隔、最も長い答え |
| `nc_down` | `WM_NCLBUTTONDOWN` | 当たりの値、入力の元（mouse・pen・touch、`GetMessageExtraInfo`）。`DefWindowProc` に渡したものは、その時間、中で届いた最初のメッセージまでの時間、`WM_SYSCOMMAND`・`WM_ENTERSIZEMOVE`・`WM_MOVING`・`WM_CAPTURECHANGED` までの時間、15 ms の時計の最大の間隔、中で届いたメッセージの列 |
| `after_down` | `DefWindowProc` が戻った後の最初のメッセージ | メッセージと、押下からの時間 |
| `nc_up` / `nc_button` | 離した時、ダブルクリック、右ボタン | 当たりの値、動作 |
| `nc_pointer` | `WM_NCPOINTERDOWN`・`UP` と、接触ごとの最初の `UPDATE` | ポインタの種類、当たりの値、座標 |
| `syscommand` / `modal` / `activate` / `ncactivate` | その時 | コマンド、モーダルループの出入り、活性 |
| `backdrop` / `dark_mode` | 開く前 | `DwmSetWindowAttribute` と `DwmExtendFrameIntoClientArea` の HRESULT、読み戻した値 |
| `summary` | 終わる時 | 全体の数、秒あたりの最大、`WM_NCHITTEST` と移動の比、答えと処理全体の ns（p50・p99・最大）、`answer_bytes_total`、`answers_with_bytes`、`scanned_avg`、`mismatches`、`DefWindowProc` に渡した押下の一覧 |

## 走らせる前の見込み

`bench` の規則に従い、走らせる前に見込みを書く。

| 項目 | 最悪 | 実際の幅の見込み |
| --- | --- | --- |
| 1. 秒あたりの `WM_NCHITTEST` | マウスの報告の速さ（1,000 Hz のマウスなら 1,000 回/秒）に `WM_SETCURSOR` などの分が加わる | 動かしている間 125〜1,000 回/秒。`WM_MOUSEMOVE` は列でまとまるので、比は 1 以上 |
| 2. 1 回の答え（10,101 個、棒の上） | 10,096 個の矩形を全部試す。ループで 1 個 1 ns として約 10 µs、メッセージの中ではキャッシュが冷えて 2〜3 倍 | ループで 3〜15 µs、メッセージの中で 5〜40 µs。割り当ては 0 バイト |
| 3. `WS_CAPTION` の有無 | B で最小化と最大化のアニメーションが出ない | A は S と同じ。B は差が出る見込み（未確認） |
| 4. `DWMWA_CAPTION_BUTTON_BOUNDS` | 自前の枠では空か意味の無い矩形 | S の 100% で幅 138〜141 px・高さ 29〜33 px、150% でその 1.5 倍 |
| 9. `HTCAPTION` を押して止めた時 | 押下から `WM_SYSCOMMAND` まで約 500 ms、その間 15 ms の時計が届かない | 約 500 ms。`--post-mousemove` で 30 ms 未満 |

## 項目と手順

各項目で、オーナーが手でやることを **手で** と書く。

### 1. 秒あたりの `WM_NCHITTEST` と `WM_MOUSEMOVE` との比

- 走らせ方: A を `--pin` で開く。**手で:** マウスを窓の上で 10 秒、止めずに大きく動かす（棒の上と中身の上の両方）。その後、窓を閉じる
- 読む値: `second` の行の `nchittest`・`mousemove`・`ncmousemove`・`setcursor`・`nchittest_cross_thread`、`summary` の `nchittest_per_s_max`・`nchittest_per_move`
- **オーナーに聞くこと:** マウスの報告の速さ（Hz）。分からなければ製品名

| 走らせ方 | マウス（Hz） | `nchittest` /秒（最大） | `mousemove` /秒（最大） | `ncmousemove` /秒（最大） | `nchittest_per_move` | ほかのスレッドから |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| A `--pin` | | | | | | |
| S `--pin` | | | | | | |

### 2. 10,101 個の一覧から 1 回答える時間と割り当て

- 走らせ方: 1 と同じ走らせ方で、`hit_bench` の行（ループ）と `summary`（メッセージの中）を読む。答えの数と `scanned_avg` で、答えが一覧を試したことを確かめる。`mismatches` が 0 であること
- 読む値: `hit_bench` の `ns_per_call_p50`・`ns_per_call_max`・`bytes_total`・`scanned`、`hit_bench_control` の `bytes_for_one_object`、`summary` の `answer_ns_p50`・`answer_ns_p99`・`answer_ns_max`・`handler_ns_*`・`answer_bytes_total`・`answers_with_bytes`・`scanned_avg`・`mismatches`

| 場所 | 点 | 試した数 | p50（ns） | 最大（ns） | 割り当て（バイト） |
| --- | --- | ---: | ---: | ---: | ---: |
| ループ | 棒の Drag | | | | |
| ループ | 閉じる | | | | |
| ループ | 中身の 1 行目 | | | | |
| ループ | 最後の行 | | | | |
| メッセージの中（答えだけ） | 全部 | （平均） | | | |
| メッセージの中（処理全体） | 全部 | | | | |

数え方の確かめ: `bytes_for_one_object` = （記入）。

### 3. `WS_CAPTION` の有無と OS の動き

- 走らせ方: S、A、B を 1 つずつ開く
- **手で（3 つの窓のそれぞれで）:**
  - 最小化のボタンで最小化し、タスクバーから戻す。最小化と戻る時のアニメーションを見る
  - 最大化のボタンで最大化し、元に戻す。アニメーションを見る
  - 最大化のボタンにマウスを乗せて止める。スナップレイアウトの飛び出しが出るかを見る
  - 窓を選んで Win+Z を押す。スナップレイアウトが出るかを見る
  - 棒をつかんで画面の上の端へ運ぶ（最大化）、左右の端へ運ぶ（半分のスナップ）
  - 棒をつかんで左右に振る（シェイク。設定で無効なら書く）
  - 棒をダブルクリックする（最大化と元に戻す）
  - 棒を右クリックする、Alt+Space を押す（システムメニュー）
  - Win+↑・Win+↓・Win+←
- 読む値: `syscommand`・`modal`・`size` の行（何が起きたかの裏付け）

| 動き | S | A | B |
| --- | --- | --- | --- |
| 最小化のアニメーション | | | |
| 最大化のアニメーション | | | |
| スナップレイアウト（ホバー） | | | |
| Win+Z | | | |
| 上の端への最大化、左右のスナップ | | | |
| シェイク | | | |
| ダブルクリック | | | |
| 右クリックのシステムメニュー | | | |
| Alt+Space | | | |
| Win+矢印 | | | |

スナップレイアウトが A で出ない時は、`--eat-ncmousemove` の有無でも試す（`WM_NCMOUSEMOVE` を `DefWindowProc` が見ることが要るかを分ける）。

### 4. `DWMWA_CAPTION_BUTTON_BOUNDS` と枠の値（100% と 150%）

- 走らせ方: 表示の拡大を 100% にして S と A を開く。次に 150% にして S と A を開く。**手で:** 拡大の設定を変える（サインインし直さなくてよい。窓は `GetDpiForWindow` を読む）。開いたまま設定を変えれば `dpi_changed` の行も出る
- 読む値: `window`・`dpi_changed` の行の `caption_button_bounds`（窓の座標）、`frame`（`cxsizeframe`・`cysizeframe`・`cxpaddedborder`・`cycaption`・`cxsize`・`cysize`）、`adjust_insets`、`extended_frame_bounds` と `window_rect` の差

| 拡大 | モード | `caption_button_bounds` | 幅 × 高さ | `cxsizeframe` | `cxpaddedborder` | `cycaption` | 見えない枠（`window_rect` − `extended_frame_bounds`） |
| --- | --- | --- | --- | ---: | ---: | ---: | --- |
| 100% | S | | | | | | |
| 100% | A | | | | | | |
| 150% | S | | | | | | |
| 150% | A | | | | | | |

### 5. 上の枠を消した窓の縁と角

- 走らせ方: A を開く
- **手で:** 窓の 4 つの辺と角を拡大して見る（拡大鏡、Win++）。1 px の縁が上にもあるか、丸い角が 4 つとも残るか、影があるか。次に「設定 → 個人用設定 → 色 → タイトル バーとウィンドウの境界線にアクセント カラーを表示する」をオンにし、活性と非活性で縁の色が変わるかを見る。S と並べて見る
- 上の辺の当たり: 上の端にマウスを乗せ、上下のリサイズのカーソルになる帯の厚さを見る（ログの `top_band_answers` が増える）

| 見るもの | S | A |
| --- | --- | --- |
| 上の 1 px の縁 | | |
| 左右と下の縁 | | |
| 丸い角（4 つ） | | |
| 影 | | |
| アクセントの色の縁（活性 / 非活性） | | |
| 上の端のリサイズ | | |

### 6. 最大化と、自動で隠れるタスクバー

- 走らせ方: A を開き、最大化する。次に `--autohide-fix` を付けて同じことをする
- **手で:** 最大化した時に棒の上の端が画面の上に揃い、切れていないかを見る（最大化の時は上に枠の厚さを足している）。タスクバーの設定で「タスク バーを自動的に隠す」をオンにし、最大化した窓の上でマウスをタスクバーの辺へ運ぶ。タスクバーが出るかを見る。終わったら設定を戻す
- 読む値: `size`（`maximized`）の行の `window_rect`・`client_rect`・`monitor_rect`・`work_rect`・`taskbar_state`、`nccalcsize` の行の `client` と `autohide_edges`

| 走らせ方 | タスクバー | 棒の上の端 | `client_rect` | タスクバーが出るか |
| --- | --- | --- | --- | --- |
| A | 常に表示 | | | — |
| A | 自動で隠す | | | |
| A `--autohide-fix` | 自動で隠す | | | |

### 7. Mica（GDI で描いた窓）

- 走らせ方: `--mica`、`--mica --dark`。比べに `--backdrop 4`（Mica Alt）
- **手で:** 窓の後ろに色のはっきりした壁紙か窓を置き、窓の中（黒で塗った所）と棒に Mica が透けるかを見る。窓を非活性にした時に単色に戻るかを見る。ボタンの字とホバーの色（GDI は α を 0 で書く）がどう見えるかを見る。DWM の標準のボタンが現れるかも見る
- 読む値: `backdrop` の行の 3 つの HRESULT と読み戻した値
- **このスパイクで確かめないこと:** D3D11 の flip のスワップチェーン（`CreateSwapChainForHwnd`）と DirectComposition（`CreateSwapChainForComposition`）で透けるか、その時のフレームの時間・遅れ・起動・大きさ（下調べ §8 の 7 の後半）。GDI の窓で透けても、XylemUI の flip の窓で透けることにはならない

| 走らせ方 | HRESULT（set / extend / read） | 読み戻し | 中身に透けるか | 棒に透けるか | 非活性 | ボタンの見え方 |
| --- | --- | --- | --- | --- | --- | --- |
| `--mica` | | | | | | |
| `--mica --dark` | | | | | | |
| `--backdrop 4` | | | | | | |

### 8. UIA の木

- 走らせ方: S と A を開き、それぞれで次を実行する（Windows PowerShell 5.1 で動かす）

```powershell
powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -ProcessName TitleBarSpike
powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -ProcessName TitleBarSpike -ControlView
# 窓を名指す時は、ログの window の行の hwnd を渡す
powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -Hwnd 0x1234AB
# 比べる基準（標準の窓）
powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -ProcessName notepad
```

  スクリプトは `UIAutomationClient` の `TreeWalker` で、窓の子を 3 段まで、型（`ControlType.TitleBar`・`ControlType.Button` など）・名前・AutomationId・クラス・矩形・`IsOffscreen`・パターンを出す。
- **手で:** ナレーター（Ctrl+Win+Enter）を起動し、窓を活性にして、ナレーターのキー + 矢印で棒の辺りを読ませる。何と読むかを書く。Inspect（Windows SDK の `inspect.exe`）があれば、それでも見る
- 確かめること: A で、OS の HWND の代理が見えない `TitleBar` とその子のボタン（最小化・最大化・閉じる）を木に残すか。残るなら、その矩形と `IsOffscreen`。残ると、XylemUI の a11y の木の棒と二重に読まれる（下調べ §5）
- 読む値: `second` の行の `getobject`（UIA の問い合わせの数）

| 窓 | `TitleBar` の要素 | その子のボタン | 矩形 / `IsOffscreen` | ナレーターの読み |
| --- | --- | --- | --- | --- |
| S | | | | |
| A | | | | |
| メモ帳 | | | | — |

### 9. `HTCAPTION` を押した時の 500 ms の止まりと、窓の活性

- 走らせ方: A、A `--post-mousemove`、S
- **手で（それぞれ 5 回）:** 棒の Drag の所を押し、マウスを動かさずに 1 秒待ってから離す。次に、押してすぐ動かす（ドラッグ）。最後に、ほかの窓を活性にしてから、棒を 1 回クリックする（窓が活性になるか）
- 読む値: `nc_down` の行の `defwindowproc_ms`・`first_nested_ms`・`first_syscommand_ms`・`first_entersizemove_ms`・`max_frame_timer_gap_ms`・`nested`、`after_down`、`activate`。15 ms の時計の最大の間隔が、その間に描けなかった時間の目安になる

| 走らせ方 | 操作 | `first_syscommand_ms` | `max_frame_timer_gap_ms` | `defwindowproc_ms` | 活性になったか |
| --- | --- | ---: | ---: | ---: | --- |
| A | 押して止める | | | | |
| A | 押してすぐ動かす | | | | |
| A `--post-mousemove` | 押して止める | | | | |
| S | 押して止める | | | | |
| A | 非活性からクリック | | | | |

### 10. タッチとペン

- 走らせ方: A。**手で（タッチの画面かペンがあれば）:** 棒の Drag の所を指で押して動かす、ボタンを指で押す、同じことをペンでする。無ければ「無い」と書く
- 読む値: `nc_pointer` の行（`WM_NCPOINTERDOWN`・`UP` が来るか、種類、当たりの値）、続く `nc_down` の `source`（`touch`・`pen`）、`summary` の `ncpointer_*`

| 入力 | `WM_NCPOINTER*` | `nc_down` の `source` | 棒のドラッグで窓が動くか | ボタンが効くか |
| --- | --- | --- | --- | --- |
| タッチ | | | | |
| ペン | | | | |

## オーナーが手でやること（まとめ）

1. A を `--pin` で開き、マウスを窓の上で 10 秒動かして閉じる。S でも同じ。マウスの報告の速さを教える（項目 1、2）
2. S・A・B のそれぞれで、最小化と最大化のアニメーション、最大化のボタンのホバー（スナップレイアウト）、Win+Z、端へのスナップ、シェイク、ダブルクリック、右クリックと Alt+Space、Win+矢印を見る（項目 3）
3. 100% と 150% で S と A を開く（項目 4）
4. A の縁と角を S と並べて拡大して見る。アクセントの色の縁をオンにして見る（項目 5）
5. A を最大化し、棒の上の端を見る。自動で隠れるタスクバーにして、`--autohide-fix` の有無で、タスクバーが出るかを見る（項目 6）
6. `--mica` などで Mica が透けるかを見る（項目 7）
7. S と A で `uia-tree.ps1` を実行し、ナレーターで棒を読ませる（項目 8）
8. A・A `--post-mousemove`・S で、棒を押して止める、押して動かす、非活性からクリックする（項目 9）
9. タッチかペンがあれば、棒とボタンを押す（項目 10）

各走らせ方のログのファイル（`.jsonl`）を残す。記録を書き終えたら消す（`scratch` の規則）。

## 確かめていないこと（このスパイクの外）

- D3D11 の flip のスワップチェーンと DirectComposition での Mica（項目 7 の後半）
- 本物の表示リストでの答え（XylemUI の `DisplayList.Hits` と、印のある先祖を探す歩き）。このスパイクは同じ形の偽の一覧で測る
- 同期の描画（`SynchronousRenderGuard`）とモーダルループの間に `WM_NCHITTEST` が来た時に、どの表示リストを読むか
- ほかのプロセスから送られた `WM_NCHITTEST` がフレームの途中に来るか（`nchittest_cross_thread` の数だけを見る）
- RTL の並び、Windows 11 21H2（22000）

## 記録

- 日付、UBR: 2026-11-29、Windows 11 10.0.26300.9974（UBR 9974）。Intel Core i5-13400F、表示の拡大率 125%（DPI 120）
- コミット: ブランチ `spike/995-tb1-title-bar`（`315c5f5` の上に、このスパイクのコミット）
- 発行: NativeAOT の Release、警告 0、`TitleBarSpike.exe` は 1,655,808 B
- 見る項目（3、6、7、右クリック）は、オーナーが窓を操作して見た。ログは JSON の行で、エージェントの手元にある

## 分かったこと

| 項目 | 結果 |
| --- | --- |
| 1. 秒あたりの `WM_NCHITTEST` | 窓 A の上でマウスを動かした 40 秒で、最大 109 回/秒。`WM_MOUSEMOVE` と `WM_NCMOUSEMOVE` の合計の 1.003 倍で、マウスが動くたびに 1 回届く。ほかのスレッドから送られた分は 0 |
| 2. 1 回の答え（10,101 個の一覧、後ろから試す） | 実際の `WM_NCHITTEST` の中で、p50 10.6 µs、p99 25.9 µs、最大 72.8 µs（580 回）。割り当て 0 B。簡単な計算との食い違い 0。窓を開く前の繰り返しでは、棒の上の点が最も遅く p50 8.0 µs |
| 3. `WS_CAPTION` の有無と OS の動き | OS のタイトルバーの窓（S）、`WS_CAPTION` を残した窓（A）、外した窓（B）で、最小化と最大化のアニメーション、Win+Z、スナップレイアウト、ダブルクリックの最大化に違いは無かった（オーナーが見た）。最大化ボタンの上のスナップレイアウトは、`HTMAXBUTTON` を返すだけで出た |
| 右クリックのシステム メニュー | `HTCAPTION` の上の右クリックでは、`WM_NCRBUTTONUP` が届いても、`DefWindowProc` はメニューを出さなかった。窓が `GetSystemMenu` と `TrackPopupMenu` を自分で呼ぶと出た（Windows Terminal の形）。メニューの項目を選んだ時の動きは確かめていない |
| 6. 最大化と、自動で隠れるタスクバー | 最大化しても、棒の上は切れず、隙間も無かった。タスクバーを自動で隠す設定でも、画面の下にマウスを動かすとタスクバーが出た（オーナーが見た）。Windows Terminal の 2 px の対策は要らなかった |
| 7. Mica（GDI で描いた窓） | `DWMWA_SYSTEMBACKDROP_TYPE` を 2（Mica）にし、`DwmExtendFrameIntoClientArea` を -1 にすると、どちらも S_OK で、黒で塗った所が Mica の素材（明るい灰色）になった。GDI で描いた文字とボタンは透明度を持たないので、Mica の上で読めなかった |
| 8. UIA の木 | OS のタイトルバーの窓（S）も、自前の窓（A）も、生の木に TitleBar の子は無かった（窓の要素だけ）。メモ帳では子が出るので、スクリプトは働いている |

設計への意味:

- **当たり判定（Grill の D5）:** `WM_NCHITTEST` は 1 秒に約 110 回で、1 回の答えは 1 万個の一覧で p50 10.6 µs、0 B だった。最後の表示リストを、そのたびに後ろから試す形で足りる。GPUI のように前のマウスの当たりを使い回す必要は無い。
- **OS に任せる操作（1 巡目の Q5）:** ダブルクリックと Alt+Space は `DefWindowProc` に任せられるが、右クリックのメニューはホストが自分で出す。2 巡目で決定を直す。
- **窓の様式（1 巡目の Q4）:** `WS_CAPTION` を残しても外しても違いが見えなかったので、残す決定のままでよい。
- **最大化:** GPUI の `WM_NCCALCSIZE` の形で、上の縁もタスクバーも崩れなかった。
- **Mica（Grill の D13）:** Mica の素材は今の窓の作りでも出るが、その上に文字と部品を描くには、透明度を持てる描き方が要る。今の D3D11 の不透明のスワップチェーン（`CreateSwapChainForHwnd`）のままでは描けず、DirectComposition の premultiplied のスワップチェーン（GPUI の形）に変える必要がある。
- **a11y（Grill の D14）:** OS のタイトルバーも UIA に TitleBar の要素を出さないので、上の縁を消しても失うものは無い。タイトルバーの a11y は、行 AX1 の `TitleBar` の役で、部品が自分で出す。

流していない項目: 4（拡大率 150% の `DWMWA_CAPTION_BUTTON_BOUNDS`）、5（縁と角の見た目の比べ）、9（`HTCAPTION` を押したまま止めた時の止まり）、10（タッチとペン）。どれも、実装の PR の確かめに回す（オーナーが決定、2026-11-29）。
