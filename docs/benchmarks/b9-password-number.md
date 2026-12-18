# B9 の 3 本目: NumberBox の費用と式の大きさ

行 B9 の実装の 3 つ目（Issue #1151、設計 §13.1「文字の入力の組」の「実装の PR の分け方」の 3）。設計の「測ること」の 3（式の解析の NativeAOT の大きさ）と 5（NumberBox の矢印 1 回とホイール 1 回のフレームの割り当て、増減のボタンを押し続けた間のフレームの割り当て）を測った。どちらも `007fda77` の発行で測り、どの回も `gate-exclusive.sh` の下で走らせた。機械は 13th Gen Intel Core i5-13400F である。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene number-box -Runs 1 -Out <file.jsonl>
```

`scene-runs.ps1` は論理プロセッサ 2 に固定し、優先度を高にして走らせる。場面 `number-box` を 3 回走らせた。新しい場面なので main と比べるものは無い。

## 場面 `number-box`（「測ること」の 5）

`benchmarks/XylemUI.E2E/NumberBoxCost.cs`。既定の options（窓のロケール en の Decimal）の NumberBox を、100,000 を持たせ、フォーカスを置いて、窓なし（420 × 360、文字あり、GPU なし）で置く。

- 矢印（`arrow_`）: 1 回は、Up と Down を交互に 1 つ押してフレームを 1 つ走らせること。値は 100,000 と 100,001 を行き来し、文字の長さは変わらない
- ホイール（`wheel_`）: 1 回は、1 ノッチを奥と手前に交互に回してフレームを 1 つ走らせること
- 押し続けたボタン（`held_`）: 増やすボタンを左ボタンで押したまま、1 回ごとに時計を 16 ms 進めてフレームを走らせる。OS が無いので、RepeatButton は既定の 300 ms と 100 ms で繰り返す

100 回を捨て、31 回の時間の中央値を取った後、1,000 回の割り当てを数えた（入力を含む、スレッドの割り当て）。

| 形 | 1 回の中央値 | 1 回の割り当て | 動いた回数 | 1 回動くごとの割り当て |
| --- | ---: | ---: | ---: | ---: |
| 矢印 | 8.4 µs | 40 B | 1,000 | 40 B |
| ホイール | 7.2〜7.3 µs | 40 B | 1,000 | 40 B |
| 押し続けたボタン | 0.1 µs | 6.68 B | 167 | 40 B |

3 回とも同じバイト数だった（時間は 3 回の値の幅）。1 回動くごとの 40 B は、書式で書き直す 1 つの文字列（「100,001」の 7 字。22 B に 1 字 2 B を足した 36 B を 8 B に揃えた 40 B）である。ほかの割り当ては 0 で、合格である。この文字列は `perf` の規則の例外で、Issue #1400 に書いた（オーナーの決定）。押し続けた形の 6.68 B は、1,000 フレームのうち 167 回の繰り返しが、それぞれ 40 B の文字列を作った分である（167 × 40 / 1,000）。RepeatButton は、前のフレームとの差の半分と間隔の 4 分の 1 の小さい方（ここでは 8 ms）だけ早く繰り返す（`RepeatButton.Tick`）ので、16 ms のフレームでは 96 ms（6 フレーム）ごとに繰り返し、1,000 / 6 ≒ 167 回になる。繰り返さないフレームは何も作らず、中央値の 0.1 µs はそのフレームの時間である。

## 式の解析の大きさ（「測ること」の 3）

`samples/Todo` の追加の行に `NumberBox(Signal.Create<double?>(1), new NumberBoxOptions { AcceptsExpression = true })` を置いて、NativeAOT（Release、win-x64、`-p:IlcGenerateMapFile=true`）で 2 回発行した。2 回目は、式を計算する 1 か所の呼び出し（`NumberBoxExpression.Compute`）を `null` に替えた。どちらも警告は 0 だった。この変更は測るためだけのもので、PR には入れない。

| 形 | `Todo.exe` |
| --- | ---: |
| 式の計算あり | 6,517,760 B |
| 式の計算なし | 6,510,080 B |
| 差 | +7,680 B（+0.12%） |

式の解析が実行ファイルに足すのは 7.5 KB である。`AcceptsExpression` は実行時の設定なので、NumberBox を使うアプリには、式を使わなくてもこの分が入る。重すぎれば問い 17 を問い直すことになっているが、この大きさは行 B9 の実装の 2 つ目で測った文字ごとの述語の formatter（+4,608 B）と同じ桁である。作者は問い直さなくてよいと考え、PR でオーナーにこの値を示した（オーナーの決定ではない）。
