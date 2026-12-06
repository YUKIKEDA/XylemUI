# TB1: Mica の経路

設計書 §6.0.2「測ること」の 2 を、行 TB1 の実装の PR 4（PR #1082）で測った記録である。同じ場面を、不透明の窓（hwnd のスワップチェーン）と Mica の窓（DirectComposition のコンポジションのスワップチェーン）で比べた。設計書 §6.0.2「Mica の描き方」の「遅れ」と §11.3 の「Mica の窓は対象外」の値は、この記録から取った。

## 結果の要点

- **入力から画面:** 不透明の窓は中央値 14.0・14.4 ms、p95 20.3・20.6 ms。Mica の窓は中央値 25.86・25.90 ms、p95 33.6・33.7 ms で、§11.3 の目標（中央値 20.0 ms 以下、p95 33.3 ms 以下）を外れた
- **Present から表示（`frames 600`）:** 不透明の窓は 2.79〜2.85 ms、Mica の窓は 19.54〜19.66 ms。コンポジションのスワップチェーンは Independent Flip に上がらず、毎フレーム DWM の合成を通るので、表示が約 1 リフレッシュ遅れる
- **起動、待機の CPU、メモリ:** ばらつきを超える差は無かった

## 機械とビルド

- Windows 11 26300、NVIDIA GeForce RTX 3060 Ti
- `frames` と `input-latency` は 60 Hz の実モニタ `\\.\DISPLAY1`。`app-startup` は 59 Hz の仮想モニタ `\\.\DISPLAY2`（下の「起動と待機」）
- `XylemUI.E2E` の NativeAOT の Release ビルド 1 つ（PR #1082 の `2df4d09`）。Mica の窓は `--mica` で開く

## 手順

1 つのビルドで、3 つの場面を次の順に流した。どの場面も、流す前に CPU の負荷（`Win32_Processor.LoadPercentage`）が 25 % 未満の読みを 3 回続けて待った（最長 10 分）。

1. **`frames-tree`（2 ラウンド）:** `frames 600 --tree` と `frames 600 --tree --mica`。`start /b /wait /high /affinity 4` で論理プロセッサ 2 に固定し、優先度を高くした。1 ラウンド目は不透明、Mica、Mica、不透明、2 ラウンド目は Mica、不透明、不透明、Mica の順にした
2. **`startup-idle`（2 ラウンド）:** `app-startup <exe> --app-args "app --tree --static" --at 20,20 --idle --runs 2 --monitor 2` と、`--app-args` に `--mica` を足したもの。子のプロセスを起こすので固定しない。順は 1 と同じ
3. **`input-tree`（1 ラウンド）:** `input-latency --presentmon <PresentMon> --app <exe> --app-args "app --tree" --presses 200` と、`--app-args` に `--mica` を足したもの。固定しない。順は不透明、Mica、Mica、不透明

どの回も、出力の最後の JSON の行を、場面の名前、窓の形、ラウンド、負荷、時刻と一緒に 1 行ずつ書いた。窓のテストと測定の排他のロックの中で流した。

## 結果

### 入力から画面（`input-tree`）

200 回の押下。値は Desktop Duplication でデスクトップの絵から外で測ったもの（`input_to_display_ms`）。

| 順 | 窓 | p50 | p95 | p99 | PresentMon の表示の形 |
| --- | --- | --- | --- | --- | --- |
| 1 | 不透明 | 14.01 ms | 20.34 ms | 21.09 ms | `Hardware Composed: Independent Flip` 1,502 回 |
| 2 | Mica | 25.86 ms | 33.55 ms | 34.34 ms | `Composed: Flip` 1 回 |
| 3 | Mica | 25.90 ms | 33.65 ms | 34.37 ms | `Composed: Flip` 1 回 |
| 4 | 不透明 | 14.42 ms | 20.65 ms | 20.96 ms | `Hardware Composed: Independent Flip` 1,503 回 |

PresentMon は、コンポジションのスワップチェーンの Present を窓に結び付けられない。Mica の窓の約 1,500 回の Present のうち、窓のものとして数えたのは 1 回だった。なので Mica の窓の値は、PresentMon でなく Desktop Duplication の値だけを使う。

### `frames 600 --tree`

| ラウンドと順 | 窓 | Present から表示 p50 | 統計が答えた数 | 遅く描き始めたフレーム | 取りこぼし |
| --- | --- | --- | --- | --- | --- |
| 1-1 | 不透明 | 2.79 ms | 585 | 576 | 12 |
| 1-2 | Mica | 19.65 ms | 66 | 176 | 5 |
| 1-3 | Mica | 19.66 ms | 54 | 158 | 5 |
| 1-4 | 不透明 | 2.84 ms | 586 | 591 | 2 |
| 2-1 | Mica | 19.54 ms | 51 | 109 | 3 |
| 2-2 | 不透明 | 2.85 ms | 587 | 571 | 11 |
| 2-3 | 不透明 | 2.83 ms | 585 | 576 | 12 |
| 2-4 | Mica | 答えなかった | 0 | 42 | 0 |

- Present から表示は、`IDXGISwapChain::GetFrameStatistics` が答えたフレームの値である。Mica の窓では、600 フレームのうち 0〜66 回しか答えなかった
- 遅く描き始める形（§2.11「遅く描き始めるフレーム」）は、スワップチェーンの統計が答えた時だけ働く。Mica の窓では 42〜176 フレームで、不透明の窓（571〜591）よりずっと少ない
- フレームの間隔 p50 は、不透明 16.63 ms、Mica 16.67〜16.68 ms。CPU のフレーム p50 は、不透明 0.665〜0.685 ms、Mica 0.606〜0.680 ms

### 起動と待機（`startup-idle`）

| 窓 | 起動から中身が画面に出るまで（p50） | 何もしていない 10 秒の CPU | working set / private |
| --- | --- | --- | --- |
| 不透明 | 928 / 947 / 955 / 967 ms | 0〜15.6 ms | 61.0〜61.8 MB / 65.9〜67.0 MB |
| Mica | 928 / 929 / 950 / 954 / 964 / 965 ms | 0〜15.6 ms | 61.3〜61.4 MB / 65.6〜66.6 MB |

- `--monitor 2` で、子の窓が開く `\\.\DISPLAY2` を測った。測る点を別の窓（エディタ）が覆った回はエラーになり、表にはエラーにならなかった回だけを書いた。この場面だけを 3 度流した
- 15.6 ms はタイマーの 1 刻みである

## 試しただけの形（問い 6 と問い 7 のため）

コミットしない一時の変更（E2E の引数で切り替え）を、同じ機械と同じ手順の `input-tree` と `frames-tree` で流した。Issue #995 の問い 6（不透明の窓も DirectComposition に移すか）と問い 7（Mica の窓と §11.3）を決めるためである。

| 形 | 入力から画面 p50 | p95 | 取りこぼし（`frames 600`） |
| --- | --- | --- | --- |
| 不透明を DirectComposition で描く（`WS_EX_NOREDIRECTIONBITMAP`、窓全面の visual 1 つ、`DXGI_ALPHA_MODE_IGNORE`、Mica なし） | 25.8 / 25.9 ms | 33.1 / 33.6 ms | 0〜3 |
| Mica、遅く描き始める形を止める（`--no-late-start`） | 25.9 / 26.3 ms | 33.3 / 33.5 ms | — |
| Mica、遅く描き始める時計を `DwmGetCompositionTimingInfo` にする（余裕 4〜12 ms） | 16.5〜20.3 ms | 51.7〜53.7 ms | 49〜230 |
| Mica、時計を窓のある出力の `IDXGIOutput::WaitForVBlank` にする | 16.6〜19.2 ms | 52.3〜53.9 ms | 1 / 226 / 227 / 232 |
| Mica、時計を `IDCompositionDevice::GetFrameStatistics`（合成器）にする | 16.5〜20.3 ms | 52.3〜54.2 ms | 1 / 1 / 22 / 144 |
| 対照: 不透明、時計を `WaitForVBlank` にする | 13.4 / 14.1 ms | 20.7 / 20.9 ms | 2〜8 |

- 不透明の窓を DirectComposition で描いても、Independent Flip に上がらなかった
- ほかの 3 つの時計では、ほぼ毎フレーム遅く描き始め、中央値は下がった。ただし、回によって 4 割近いフレーム（600 のうち 232）が合成に間に合わず、p95 が悪化した。余裕を 4 ms から 12 ms まで広げても、取りこぼしは減らなかった
- 窓のある出力の `IDXGIOutput::GetFrameStatistics` は窓のモードでは答えず、コンポジションのスワップチェーンの `GetContainingOutput` は失敗した
