# B11: Avatar の動く輪（`AvatarHalo`）の、フレームの経路の時間

行 B11 の実装の 3 つ目（Issue #1309、PR #1392、設計書 §13.1「そのほかの組」の Avatar の「動き」）。`Active` の輪と影は、`Animation` の値を読む描画の関数（`AvatarHalo.Paint`）で、動く間は毎フレーム描き直す（PR #1392 の問い 2 の決め直し）。PR #1392 のレビュー（B1）で、この描画の関数がフレームの経路に足す時間を、約 200 個の動く Avatar で測るよう求められた。行 R11 の Avatar の場面（`docs/benchmarks/r11-clip-out.md`）と同じ数、同じ置き方、同じ窓で測った。Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で、排他のロック（`gate-exclusive.sh`）の下で走らせた。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'frames 1200 --tree --avatars 200' -Runs 6 -Out avatars.jsonl
```

- `frames 1200 --tree --avatars 200`: 800×600 の窓（Windows のホスト、木の場面）に、Fluent の `Avatar` を 200 個置く。大きさ 32、名前 "Anna Bell"（頭文字の文字の節がある）、在席 Available の印（`ClipOut` の抜きつき）、暗い Fluent、英語。置き場は行 R11 の場面と同じ式（`x = (i × 37) mod (幅 − 40)`、`y = 50 + (i × 11) mod (高さ − 90)`）で、動かさない。
- 同じ 200 個を 2 組作る。1 組目は `Activity` のシグナルを持ち（輪の形、`AvatarActiveAppearance.Ring`）、2 組目は `Activity` を持たない（輪の節が無い）。60 フレームごとに、片方を layout から隠し、もう片方を見せる。描く段の時間は、輪の有る区間と無い区間に分けて出す（`build_ms_halos_*`、`build_ms_no_halos_*`。CPU のフレームは `cpu_frame_ms_halos_*`、`cpu_frame_ms_no_halos_*`）。切り替えた直後の 2 フレームは layout が走るので、どちらにも入れない。行 B10 の `--bars` と同じく、同じプロセス、同じメモリの並びで交互に測るので、回ごとの揺れが差に入らない。
- `Activity` は 30 フレームごとに `Active` と `Unset` を行き来する。余白の動きは 500 ms（`durationUltraSlow`、60 Hz で 30 フレーム）なので、輪の有る区間では輪がいつも動いていて、どのフレームも `AvatarHalo.Paint` を走らせる（測った窓のリフレッシュは 60 Hz、`interval_ms` の中央値は 16.6 ms）。`Inactive` ではなく `Unset` にしたのは、ルートの縮みと薄さ（`Transform` と `Opacity` の遷移）を動かさず、差を輪だけのものにするためである。縮みの間の文字の費用は行 R13（Issue #1397）で扱う。
- 描く段（`build_ms`）は、木から表示リストを作る段で、`AvatarHalo.Paint` はこの中で走る。CPU のフレーム（`cpu_frame_ms`）は、描く段に、動きの値を進める段と `Draw`（GPU への命令）と `Present` を足したものである。layout は走らない（`layout_ms` の中央値は 0.6〜0.8 µs）。

発行は警告 0、`XylemUI.E2E.exe` は 11,517,952 バイトだった（ソースは PR #1392 のコミット `cdd885e1`）。

## 結果（µs）

6 回の値は、各回の輪の有る区間（572 フレーム）と無い区間（580 フレーム）の分位点である。幅は 6 回の最小〜最大、括弧は中央値。

| 段と分位 | 輪あり | 輪なし | 差（回ごと） | 差の中央値 |
| --- | --- | --- | --- | --- |
| 描く段の p50 | 494.0〜545.3（500.7） | 376.3〜425.8（383.1） | 119.5、114.3、115.8、112.9、117.7、121.4 | +116.8 |
| 描く段の p95 | 593.0〜714.5（646.3） | 474.2〜537.2（491.6） | 136.2、127.3、124.3、118.8、173.4、203.5 | +131.8 |
| CPU のフレームの p50 | 1,434.4〜1,495.6（1,453.3） | 1,243.7〜1,294.4（1,260.1） | 181.5、201.2、184.0、192.4、205.4、223.0 | +196.8 |
| CPU のフレームの p95 | 1,667.2〜1,896.3（1,731.4） | 1,411.8〜1,629.9（1,480.4） | 255.4、164.2、217.0、234.9、276.3、394.5 | +245.2 |

- 描く段の差は、6 回とも 112.9〜121.4 µs の中にある。1 個あたり約 0.58 µs で、輪の節をたどる分、`AvatarHalo.Paint` の計算、影 2 つと角丸の矩形 1 つの命令を書く分を合わせた値である。`AvatarHalo.Paint` だけの時間はこれより短い。
- CPU のフレームの差（+196.8 µs）のうち、描く段の外の約 80 µs は、200 個の `Animation` の値を進めて描画の関数を差し替える分と、増えた 600 個の命令を GPU に渡す分である。
- 輪が動く 200 個のフレームでも、CPU のフレームは p95 で 1.67〜1.90 ms で、60 Hz の 16.7 ms の約 11 % 以下である。
- 動く間の割り当ては、`Avatar_RingFrames_AllocateNothing`（`PerformanceAssert.DoesNotAllocate`、100 フレーム）で 0 バイトと確かめている。

## 揺れについて

`missed_frames`（間隔が中央値の 1.5 倍を超えたフレーム）は 6 回で 15〜165、`late_starts` は 158〜1,150 だった。1 回の長さ（プロセスの起動を含む）は 22.2〜24.2 秒で、行 R11 の 21.3〜21.7 秒より長い回があり、リフレッシュを落とした回がある。どの回も、XylemUI のほかのプロセス（`other`）が走る間に約 22〜24 CPU 秒（論理プロセッサの約 1 つ分）を使っていた。CPU のフレームは、落とした数の多い回（2、3、5 回目）と少ない回（1 回目）で同じ大きさ（p50 で 1.43〜1.50 ms）なので、落としたのはフレームの仕事のせいではない。輪の有無の差は同じプロセスの中で交互に測ったので、この揺れは差の中央値に入らない。
