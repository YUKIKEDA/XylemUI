# B9 の 7 つ目: Fluent の文字の入力欄が描く段の時間

行 B9 の実装の 7 つ目（Issue #1151、PR #1488）の測定です。PR #1488 の `InputDress` は、Fluent のすべての欄の枠の行に描画関数を足しました。外枠（Outline）の下の縁と、フォーカスの線を描く関数です。窓の表示リストを組むたびに、欄の数だけ呼ばれます。PR #1488 はこの時間を測っていなかったので（レビューの O2）、ここで測りました。

どれも NativeAOT の Release で、論理プロセッサ 2 に固定し、優先度を高にして（`scene-runs.ps1`）、`gate-exclusive.sh` の下で走らせました（2026-12-20 23:41〜2026-12-21 00:18）。窓は開きません。機械は 13th Gen Intel Core i5-13400F です。

## 比べた 3 つの発行

| 名前 | 中身 |
| --- | --- |
| base | PR #1488 の前の main（`51590ee3`）に、この場面のファイルを足したもの。base には Fluent の欄が無いので、Fluent の欄を作る 2 つの関数の本体を例外を投げる形に替え、`primitive` の形だけを走らせる |
| head | この PR の `fe249d04`（main の `b6ba15e4` に場面を足したもの） |
| nopaint | head の `InputDress.Paint` を、入ってすぐ戻る形にした使い捨ての発行。描画関数そのものの時間を、ほかの差から分けるため |

3 つの実行ファイルの SHA-256 は互いに違うことを確かめました。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-inputs' -Runs 1 -Out fluent.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'fluent-inputs primitive' -Runs 1 -Out primitive.jsonl
```

1 巡は「base primitive、head primitive、head Fluent、nopaint Fluent」で、次の巡はその逆の順です。これを 6 巡走らせました（4 巡のあと、乱れた回があったので 2 巡を足した）。

## 場面 `fluent-inputs`

`benchmarks/XylemUI.E2E/FluentInputsCost.cs`。

- 窓は無く、何も描かない的と、1 フレームに 16 ms 進む時計を使います。大きさは 1,000 × 2,000、倍率 1、文字は DirectWrite、カーソルの点滅は止めています。明るい Fluent のテーマです。
- フォームは 30 の欄の列です。どの欄も、ラベルの下に幅 300 の部品を置きます。部品は文字の欄 20、パスワードの欄 5、NumberBox 5 で、すべて外枠の形です。列の上に 8 × 8 の箱を置きます。
  - Fluent: `Fluent.Field` に `Fluent.TextField`・`Fluent.PasswordField`・`Fluent.NumberBox` を入れます。
  - primitive: 同じフォームを `Primitive.Field` と Primitive の部品で作ります。見た目はありません。
- 段は 3 つです。入力、layout のパス、残りのフレームです。残りのフレームで、表示リストを組み、各描画関数が走ります。的は何も描かないので、ここに GPU の時間は入りません。各負荷は、捨てる 200 回のあと 31 回を計り、中央値と最大を取りました。そのあと 1,000 回の割り当てを、入力とフレームの周りだけで数えました。
- 負荷は 3 つです。
  - `paint_`: 上の箱の背景の色を変えます。窓の表示リストを組み直すだけで、layout は走りません。残りのフレームは、フォーム全体のリストを組む時間です。毎回リストを 1 度組んだことを確かめます。
  - `focus_`: フォーカスを次の文字の欄へ移します（20 の欄を順に）。移る前に、前の移動の線の動きを最後まで、計らずに走らせます。
  - `line_`（Fluent だけ）: `focus_` の移動のあと、フォーカスの線が伸び縮みする間のフレームです（durationNormal と durationUltraFast で、16 ms のフレームが 13）。1 フレームは、時計を進めてフレームを走らせることです。31 回の移動の 403 フレームから中央値と最大を取りました。

## 結果（µs。範囲は、乱れた回を除いた回ごとの値の最小〜最大）

| 段 | base primitive | head primitive | head Fluent | nopaint Fluent |
| --- | --- | --- | --- | --- |
| `paint_` 残りのフレーム | 28.5〜29.4 | 28.9〜29.3 | 31.8〜34.9 | 30.3〜32.9 |
| `focus_` 入力 | 0.5〜0.6 | 0.5〜0.6 | 0.8〜1.0 | 0.8〜1.2 |
| `focus_` 残りのフレーム | 26.4〜29.5 | 28.9〜29.8 | 32.6〜35.7 | 31.0〜33.8 |
| `line_` 残りのフレーム | — | — | 32.4〜37.1 | 30.4〜33.9 |
| 割り当て（`paint_`、`focus_`、`line_`） | 0 B、0 B | 0 B、0 B | 0 B、0 B、0 B | 0 B、0 B、0 B |
| ノード、リストの命令 | 234、131 | 234、131 | 309、201 | 309、171 |

`paint_` の入力は、どの形も 0.1 µs、layout は 0〜0.1 µs です。`paint_` と `focus_` は 1,000 回で 1,000 回リストを組みました。`line_` は 1,300 フレームと、その前の 100 回のフォーカスの移動で 1,400 回組みました。動きの間は、毎フレームでリストを組んでいます。

除いた回は次の 3 つです。

- head primitive の 2 巡目の `paint_`（43.9 µs）。ほかの 5 回は 28.9〜29.3 で、同じ回の `focus_` は 29.1 と並みでした。この回の間に一番 CPU を使ったのは 0.47 s のほかのプロセスで、原因は分けていません。
- head Fluent の 4 巡目（`paint_` 47.1、`focus_` 40.6）。この回の間、ほかのプロセスが 2.73 s の CPU を使いました（ほかの回は 0.77〜0.91 s）。
- nopaint Fluent の 4 巡目の `paint_`（56.3）。この回の間、VBCSCompiler が 4.61 s 走り、走ったあとの負荷は 100 % でした。

head Fluent の 1 巡目の `focus_`（入力 3.5、フレーム 48.4）も、ほかの 5 回（入力 0.8〜1.0、フレーム 32.6〜35.7）から外れています。この回の間、dotnet が 1.88 s 走りました。上の表の範囲には入れていません。

## 数字の読み方

- **PR #1488 は、見た目の無い欄を遅くしていません。** base と head の primitive は、`paint_` が 28.5〜29.4 と 28.9〜29.3 で重なります。ノードとリストの命令も同じ（234、131）です。`TextField.cs` は、`Dress` がある時だけ枠の行で包むからです。
- **Fluent のフォーム全体のリストは、primitive より 2.4〜6.4 µs 長くかかります。** 多くの回の値どうし（34.4〜34.9 と 28.9〜29.3）では約 5.5 µs、19 % です。30 の欄で割ると、1 つの欄につき約 0.1〜0.2 µs です。理由は次の 2 つで、どちらも見た目の分の仕事です。
  1. Fluent の形は、ノードが 75、命令が 70 多くなります。
  2. 増えた命令は、使い捨ての計測で数えた種類では、すべて `Shape` です（角の丸い矩形や、枠を持つ矩形）。primitive は `FillRect` 1、`GlyphRun` 70、`PushState`・`Pop` 各 30 で、`Shape` が 0 です。Fluent は同じものに `Shape` が 70 加わります。nopaint では、そのうち 30 が消えます（命令 171）。この 30 は、描画関数が欄ごとに描く外枠の下の縁です。残る 40 は、数の上では 30 の欄の箱（背景と枠）と、5 つの NumberBox の増減のボタン 10 に合います。ただし、ノードごとには数えていません。
- **描画関数そのものは、組む時間のうち約 2 µs です。** head Fluent と nopaint の `paint_` を比べると、多くの回で 34.4〜34.9 と 32.7〜32.9 でした。下の縁を描く 30 回の `FillRect` と、それぞれの状態の読み取りの分です。1 つの欄では約 0.07 µs です。ただし、head の 6 巡目は 31.8、nopaint の 1 巡目は 30.3 で、2 つの範囲は端で重なります。そのため、2 µs は回ごとの散らばりと同じくらいの大きさです。
- **フォーカスの移動の入力は、0.5 µs から 1 µs ほどに延びます。** Fluent の枠の行の FocusIn と FocusOut が、線の動きを 2 つ始めるからです。
- **線が動く間の 1 フレームは、`paint_` のフレームとほぼ同じです（32.4〜37.1 µs）。** 線の伸びは描く段で読む値なので、layout は走りません（0〜0.1 µs）。各フレームで、窓のリストを 1 度組みます。
- **割り当ては、どの負荷も 0 B です。**
- **フレームの予算と比べると小さい値です。** 60 Hz の 1 フレーム（16.6 ms）に対し、Fluent のフォーム全体を組み直すのは 35 µs ほどで、0.2 % です。

### 最大の値

`paint_` と `focus_` の最大は、乱れた回を除くと、ほとんどの回で中央値の 1.0〜1.5 倍でした。それより大きいのは次の値です。

- `line_` の最大は、403 フレームのうち 1 つの値で、head Fluent が 49〜170 µs、nopaint が 37〜152 µs でした。
- `focus_` の最大が、head primitive の 1 巡目で 63.4 µs（中央値 29.3）、nopaint の 5 巡目で 63.7 µs（中央値 33.8）でした。
- nopaint の 6 巡目の `paint_` の最大は 109.2 µs です（中央値 32.7）。

どれも描画関数のある形にだけ出るわけではなく、primitive にも nopaint にも出ています。行 B3 の記録（`docs/benchmarks/b3-theme-7a.md`）と同じく、計った時間に比例して出る外れ値と見ています。100 µs を超えたフレームの数は、この場面では数えていません。

## 回ごとの値

`paint_` の残りのフレーム（中央値、最大）、`focus_` の入力の中央値、`focus_` の残りのフレーム（中央値、最大）、`line_` の残りのフレーム（中央値、最大）です。負荷は、走らせる前と後の CPU の負荷です。

```text
# fluent-inputs on NativeAOT Release, pinned (scene-runs.ps1, affinity 4, high), 2026-12-20 23:41 to 2026-12-21 00:18, gate-exclusive.
# head fe249d04, base 51590ee3 + the scene (primitive only), nopaint fe249d04 with InputDress.Paint returning at once.
# Rounds 1, 3, 5: base, head primitive, head fluent, nopaint; rounds 2, 4, 6 the other way round. Units: microseconds.
# build/form     round load  paint p50 max | focus input | focus p50 max | line p50 max | busiest process during the run
base primitive   r1   0/-    29.2  29.8    | 0.6         | 29.5  32.2    | -            | other 0.25 s
base primitive   r2   16/45  28.7  29.0    | 0.6         | 28.8  29.6    | -            | other 0.20 s
base primitive   r3   9/39   29.4  29.8    | 0.6         | 29.4  29.9    | -            | other 0.20 s
base primitive   r4   15/94  28.5  33.5    | 0.5         | 28.8  29.3    | -            | dotnet 0.34 s
base primitive   r5   24/27  28.7  29.2    | 0.5         | 26.4  31.7    | -            | other 0.19 s
base primitive   r6   23/30  29.1  29.5    | 0.5         | 26.7  30.0    | -            | other 0.19 s
head primitive   r1   15/13  29.3  36.7    | 0.5         | 29.3  63.4    | -            | other 0.23 s
head primitive   r2   11/18  43.9  50.9    | 0.5         | 29.1  32.7    | -            | other 0.47 s
head primitive   r3   12/16  29.1  29.4    | 0.6         | 29.8  30.1    | -            | other 0.19 s
head primitive   r4   13/17  28.9  29.3    | 0.5         | 28.9  29.0    | -            | other 0.16 s
head primitive   r5   1/4    29.1  29.3    | 0.6         | 29.4  37.3    | -            | other 0.19 s
head primitive   r6   19/20  29.1  29.5    | 0.5         | 29.3  34.5    | -            | other 0.17 s
head fluent      r1   4/62   34.4  45.2    | 3.5         | 48.4  69.9    | 37.1  96.8   | dotnet 1.88 s
head fluent      r2   4/26   34.9  35.2    | 1.0         | 35.6  44.2    | 32.6  170.3  | other 0.81 s
head fluent      r3   21/33  34.6  34.9    | 0.9         | 35.7  46.8    | 36.1  70.4   | other 0.91 s
head fluent      r4   20/17  47.1  56.3    | 2.3         | 40.6  69.2    | 36.2  64.7   | other 2.73 s
head fluent      r5   0/3    34.5  41.5    | 1.0         | 35.5  53.6    | 35.6  49.0   | other 0.77 s
head fluent      r6   15/30  31.8  35.1    | 0.8         | 32.6  36.0    | 32.4  80.8   | other 0.81 s
nopaint fluent   r1   0/4    30.3  34.0    | 1.2         | 33.8  34.3    | 33.8  115.2  | other 0.83 s
nopaint fluent   r2   9/16   32.8  33.1    | 0.9         | 33.8  34.2    | 30.8  151.7  | other 0.78 s
nopaint fluent   r3   19/18  32.8  33.2    | 1.0         | 33.8  40.0    | 33.9  59.8   | other 0.84 s
nopaint fluent   r4   12/100 56.3  69.9    | 0.8         | 31.0  35.3    | 30.4  37.0   | VBCSCompiler 4.61 s
nopaint fluent   r5   13/14  32.9  33.1    | 1.1         | 33.8  63.7    | 30.6  39.0   | other 0.83 s
nopaint fluent   r6   13/17  32.7  109.2   | 1.0         | 33.5  47.4    | 33.5  121.2  | other 0.80 s
# Every run: paint and focus 0 B over 1,000 frames each, line 0 B over 1,300 frames and 100 moves; paint and focus built the
# window's list 1,000 times, line 1,400 times. Nodes and commands: primitive 234 and 131, fluent 309 and 201, nopaint 309 and 171.
```

リストの命令の種類は、使い捨ての計測で数えました。`paint_` のフレームのあとのリストの命令の札を数える行を一時に場面に足し、head を JIT で走らせ、数えた後に外しました。

| 命令 | primitive | Fluent |
| --- | ---: | ---: |
| `FillRect` | 1 | 1 |
| `GlyphRun` | 70 | 70 |
| `Shape` | 0 | 70 |
| `PushState`、`Pop` | 30、30 | 30、30 |
