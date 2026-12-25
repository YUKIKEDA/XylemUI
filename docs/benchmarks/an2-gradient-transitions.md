# AN2: グラデーションの遷移

遷移でグラデーションを混ぜる変更（ロードマップの行 AN2、Issue #478、設計書 §2.14「グラデーションの混ぜ方」）が、フレームにどれだけ時間を足すかを測った。Windows 11 26300、Intel Core i5-13400F、NVIDIA GeForce RTX 3060 Ti、NativeAOT の Release で測った。

## 再現

```powershell
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
<dir>/XylemUI.E2E.exe frames 1200 --shapes                # 動いていないグラデーションの四角 1,000 個
<dir>/XylemUI.E2E.exe frames 1200 --shapes --cross-fade   # 1,000 個すべてが、重ねて入れ替える途中
<dir>/XylemUI.E2E.exe animations                          # 遷移の CPU の時間。GPU もウィンドウも使わない
```

## 動いていないグラデーションの GPU の時間（`frames --shapes`、窓は 800×600、60 Hz、1 回に 1,200 フレーム）

初めの版は、混ぜた物を足し合わせる分岐を、図形を描くどのシェーダにも入れた。2026-12-24 に main（b4cb48e0）とこの版（0bafba4c）を 3 回ずつ測ると、p50 の中央値が 0.740 ms から 0.789 ms へ、6.5 % 延びた（前は 0.738〜0.743 ms、後は 0.788〜0.790 ms）。

そこで、分岐を別のシェーダに分け、混ぜている途中のグラデーションがある表示リストだけに使う。同じ日に、main（4ea0af1e）、分ける前の版（a493a4bf）、分けた版（c910ea97）を「main・前・分・分・前・main」の順に測った。値は各回の p50。

| 版 | 1 回目 | 2 回目 |
| --- | --- | --- |
| main | 0.738 ms | 0.742 ms |
| 分ける前 | 0.795 ms | 0.786 ms |
| 分けた版 | 0.742 ms | 0.742 ms |

分けた版は main の幅の中にある。描く回数は、どの版も 2 回で同じである。

### コンパイルしたシェーダの比べ

`D3DCompile`（`ps_4_0`、最適化の段 3）の出力を、main（4ea0af1e）と比べた。グラデーションを使う 4 つの入り口（`PS`、`PSCurve`、`PSText`、`PSClearTypeText`）を、素・`FADED`・`STATED`・両方の 4 通りで、計 16 通りである。分けた版は、16 通りとも main と同じバイト列になった。図形のシェーダ（`PS`、素）の命令の数は、main と分けた版が 551、分ける前の版と、混ぜる物があるリストのシェーダが 820 である。
