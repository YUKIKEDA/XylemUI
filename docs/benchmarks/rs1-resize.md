# 行 RS1: リサイズの間の表示の同期（1 回目の測定）

Issue #1104。設計は設計書 §2.11.1「画面に出る時期」（設計の PR #1103、Issue #1101）。直す前は `main` の `5612a6ad` に場面のファイル（`ResizeCapture.cs` と `Program.cs` の 1 行）だけを足したもの、直した後はこの PR の `201fd096`。どちらも NativeAOT の Release。2026-12-06 の 20:59〜21:01、排他のロックの中で、DISPLAY1（60 Hz）で流した。

## 測り方

- **伸びたフレーム:** `XylemUI.E2E resize-capture`（`benchmarks/XylemUI.E2E/ResizeCapture.cs`）。黒と白の 32 論理画素の縞を並べた窓の大きさを、`SetWindowPos` で 8 ms ごとに 8 物理画素ずつ 60 回広げ、60 回戻す（マウスは動かさない）。その間、Desktop Duplication で DWM が出した画面の絵をすべて読み、窓のクライアント領域の上から 50 画素の 1 行で、縞の境目が縞の幅の倍数から 1.5 画素より離れた絵を「伸びた」と数える。窓の大きさに合わない絵は、不透明のスワップチェーン（`DXGI_SCALING_STRETCH`）が伸ばすので、境目がずれる。最初の縞の境目が無い絵は「読めない」と数える。
- **大きさの変更の時間:** 同じ場面の `set_window_pos_ms`（`SetWindowPos` の呼び出し全体。`WM_SIZE`、同期の描画、直した後は `DwmFlush` を含む）と、`wm-size 600 --resizes 100` の `set_window_pos_ms` と `wm_size_to_present_ms`。
- **Present から表示まで:** PresentMon 2.6.0 を `--process_id` で `resize-capture` に付けた別の回。PresentMon を付けると取りこぼしが増える（`.cursor/rules/bench.mdc`）ので、伸びたフレームの数は付けない回の値を主にする。
- 開いた窓: 1 回に 1 つ。`wm-size` は約 13 秒、`resize-capture` は約 4 秒。計 16 回、20:59:29〜21:01:39。

## 伸びたフレーム（PresentMon なし、3 回ずつ）

| | 画面の絵 | 伸びた | 割合 | 境目のずれの最大 | `set_window_pos_ms` p50 / p95 |
| --- | --- | --- | --- | --- | --- |
| 直す前 1 | 121 | 119 | 98 % | 16 px 以上 | 3.57 / 5.44 |
| 直す前 2 | 121 | 105 | 87 % | 16 px 以上 | 3.44 / 5.70 |
| 直す前 3 | 122 | 109 | 89 % | 16 px 以上 | 3.50 / 5.71 |
| 直した後 1 | 215 | 68 | 32 % | 7 px | 14.07 / 22.09 |
| 直した後 2 | 217 | 16 | 7 % | 8 px | 14.18 / 22.20 |
| 直した後 3 | 215 | 19 | 9 % | 8 px | 13.82 / 22.04 |

- 読めない絵は 6 回とも 0 だった。
- 境目のずれの最大は、縞の幅の半分（16 px）で頭打ちになる数え方なので、直す前の「16 px 以上」は 2 段（16 px）以上遅れた絵があったことを示す。直した後の最大 7〜8 px は、1 段（8 px）の遅れである。
- 直した後は、1 回の大きさの変更が約 1 リフレッシュ止まるので、同じ 120 回の変更に約 2 倍の時間がかかり、画面の絵も約 2 倍になった。

## Present から表示まで（PresentMon、1 回ずつ）

PresentMon は 2 回ずつ流したが、各側の 1 回は CSV に何も書かなかった（直す前の 1 回目と直した後の 2 回目）。表は記録できた回だけである。

| | Present | 表示まで p50 | p95 | 表示されなかった Present | `PresentMode` |
| --- | --- | --- | --- | --- | --- |
| 直す前 2 | 121 | 88.9 ms | 162.4 ms | 13 | 121 回とも `Composed: Flip` |
| 直した後 1 | 121 | 26.1 ms | 33.1 ms | 4 | 121 回とも `Composed: Flip` |

直す前は、`WM_SIZE` ごとの Present が待ち行列に溜まり、表示まで約 5 リフレッシュかかった。直した後は 1.5〜2 リフレッシュである。

## `wm-size 600 --resizes 100`（3 回ずつ）

| | `set_window_pos_ms` p50 | p95 | `wm_size_to_present_ms` p50 | 取りこぼし（600 フレーム） | タイムアウトで回したフレーム |
| --- | --- | --- | --- | --- | --- |
| 直す前 | 2.49〜3.06 | 4.09〜9.54 | 1.49〜1.77 | 5・6・14 | 0・0・0 |
| 直した後 | 16.67〜16.68 | 17.77〜18.73 | 1.66〜1.73 | 6・2・12 | 1・1・1 |

- 増えた分は p50 で約 13.6〜14.2 ms で、Issue #1104 の受け入れ 2 の見込み（最大 1 リフレッシュ、16.7 ms）の中である。`WM_SIZE` から Present の終わりまで（`wm_size_to_present_ms`）は変わらない。待つのは Present の後だけである。
- リサイズの後の定常のフレーム（Present から表示までの p50 は両方 3.03〜3.07 ms、間隔の p50 は 16.61〜16.64 ms）は変わらない。
- 直した後の 3 回とも、タイムアウトで回したフレームが 1 回あった（直す前は 0 回）。§2.11「待たずに出した Present」の守り（待ち直した直後の待ちがタイムアウトしたら余りを 0 に戻す）が 1 回働いた形である。原因はこの PR でまだ調べていない（下の「残り」）。

## 残り（この PR がまだ終えていないこと）

- **PresentMon を付けた回の「読めない」絵:** 直した後の PresentMon の 2 回で、読めない絵が 40 回と 109 回あった（直す前は 0 回と 5 回、PresentMon なしの 6 回はすべて 0 回）。原因はまだ分かっていない。
- **タイムアウトで回したフレームの 1 回:** 上の `wm-size` の直した後の 3 回。
- **Mica の窓:** Mica のコンポジションのスワップチェーンは PR #1082 にあり、まだ `main` に無い。Mica の窓の数と、右端のキャプションのボタンが消える件は、PR #1082 を待つ。
- **(B) `DXGI_SCALING_NONE`:** 直した後も 7〜32 % の絵が 1 段遅れて伸びる。オーナーに問う（Issue #1104 の受け入れ 5）。
- **オーナーの実機の確かめ:** `samples/Buttons` と Mica の窓を手でドラッグする。

## 再現

```bash
# 直す前の作業ツリーに場面だけを写す
cp .dev/rs1i/benchmarks/XylemUI.E2E/ResizeCapture.cs .dev/rs1i/benchmarks/XylemUI.E2E/Program.cs .dev/rs1m/benchmarks/XylemUI.E2E/
# 排他のロックの中で publish と 16 回の実行（.dev/rs1-wmsize.sh）
bash .dev/gate-exclusive.sh rs1i rs1-wmsize-capture -- timeout 1800 bash .dev/rs1-excl.sh
# 1 回ずつなら
<dir>/XylemUI.E2E.exe resize-capture [--steps 120] [--interval-ms 8]
<dir>/XylemUI.E2E.exe wm-size 600 --resizes 100
PresentMon-2.6.0-x64.exe --session_name <name> --process_id <pid> --timed 6 --terminate_after_timed --output_file <csv>
```
