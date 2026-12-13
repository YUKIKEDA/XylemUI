# B6 の設計の前: 1,000 個のボタンに不定の輪を 1 つ置いた定常のフレーム

行 B6（Issue #1302）は、設計の PR（#1303）の前に、1,000 ボタンの場面に不定の輪を 1 つ置いた定常のフレームの時間と割り当てを測ると決めていた（ロードマップの行 B6）。その結果である。設計書 §13.1「状態と知らせの組」の「進み具合」の項が、この結果を引く。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene progress-ring -Runs 1 -Out <log>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene "progress-ring --ring-first" -Runs 1 -Out <log>
```

2 つの `scene-runs.ps1` は、主の作業木の `.dev/gate-exclusive.sh` の下で（ほかのビルドもゲートも走らせずに）走らせる。測る作業木の中から `bash <main>/.dev/gate-exclusive.sh <worktree> <purpose> -- timeout <s> pwsh -NoProfile -File ...` の形で呼ぶ（`.cursor/rules/workflow.mdc`「Rows side by side」）。

場面は `benchmarks/XylemUI.E2E/ProgressRingCost.cs`（`progress-ring`）である。1,000 個の `Primitive.Button`（96×32、20 個ずつ 50 行）を 1,920×1,600 の窓に置き、文字は DirectWrite で描く。GPU は使わない（`IRenderTarget` は何もしない）。輪のある側では、32×32 の箱が 270 度の弧を描く。弧は、1 時間かけて動く `Animation` の値で回る。`Effect` がその値を読み、描く関数を差し替えて描き直させる。layout には触れない。時計は場面が 16 ms ずつ進める。フレームの時間は、捨てる 100 回の後の 201 回の中央値で、バイトは 1,000 フレームの合計である。

`gate-exclusive.sh` の下で 6 回走らせた。順は、輪が後・先・先・後・後・先（A B B A）である。機械は 13th Gen Intel Core i5-13400F で、コードは `origin/main` の `5c435fda` にこの場面を足したものである。

## 結果

| 側 | フレーム（µs、6 回） | 最良 | 幅 | バイト／1,000 フレーム | 表示リストを作った回数／1,000 フレーム | layout の pass（µs） |
| --- | --- | --- | --- | --- | --- | --- |
| 輪なし | 0（6 回とも） | 0 | — | 0 | 0 | 0 |
| 輪あり | 203.2・224.9・223.2・227.8・235.0・222.5 | 203.2 | 203.2〜235.0（最良の 16%） | 0 | 1,000 | 0〜0.1 |

- どちらの側も、割り当ては 0 である。
- 輪のある側でも layout は走らない（0〜0.1 µs）。不定の動きは描き直しだけになる。
- 輪の無い窓は何も変わらないので、フレームはすぐに抜け、表示リストも作らない。
- 輪のある側は、毎フレーム窓の表示リストを 1 回作り直す。約 0.2 ms は弧 1 つの費用ではなく、1,000 個のボタンを含む窓の全体を記録し直す費用である。描き直しは窓の表示リストを全体で作り直し（設計書 §5.0.1 の全体線形再構築）、変わらない部分木の描き直しを省く仕組みは行 R6 で決める。60 Hz の 1 フレーム 16.7 ms の 1.2〜1.4% にあたる。
- 輪が先か後かの差は、幅の中に収まる（先: 222.5〜224.9 µs、後: 203.2〜235.0 µs）。
