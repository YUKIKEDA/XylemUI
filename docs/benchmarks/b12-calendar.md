# B12 の最後の PR: Calendar の月を替えるフレームと矢印のフレーム

行 B12 の検査を閉じる PR（Issue #1002、PR #1649、設計 §13.1「日付と時刻の組」の「測ること」）。この文書に当たるのは、月を替えた時に月の格子を作る時間と割り当て、格子の中の矢印のフレーム（割り当て 0 B）である。ポップアップを開くフレームと回る列は [b12-pickers.md](b12-pickers.md) と [b12-datepicker.md](b12-datepicker.md) にある。

**状態:** 割り当ては NativeAOT の Release で測った。**時間はまだ測っていない。** 同じ exe で、ほかの作業の無い夜に測り、下の空欄を埋める。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene calendar -Runs 3 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene "calendar --a11y-tree" -Runs 3 -Out <file.jsonl>
```

- 機械は 13th Gen Intel Core i5-13400F である。
- 時間の走りは `gate-exclusive.sh` の下で、場面ごとに 3 回走らせる。場面はウィンドウを開かない。`scene-runs.ps1` は、論理プロセッサ 2 に固定し、優先度を高にして走らせる。

| 走り | ビルド | commit | 使う値 |
| --- | --- | --- | --- |
| 2026-12-23 の昼、各場面 1 回 | Release、NativeAOT | 0b76a894 | 割り当てだけ。PC に負荷があったので、時間は使わない |
| 夜、各場面 3 回 | 同じ exe | 0b76a894 | 時間（未測定） |

## 場面 `calendar`

`benchmarks/XylemUI.E2E/CalendarCost.cs`。

- 窓は 800 × 600 で、GPU を使わず、文字は DirectWrite で描く。ロケールは `en` である。
- 左上に、1 日を選ぶ Calendar を置く。2026-06-15 を選び、週の番号を出す。その下に、200 項目の Todo のサンプルを置く。
- 見た目の無い `Primitive.Calendar` と、明るいテーマの `Fluent.Calendar` で、同じことを測る。
- 選んだ日にフォーカスを置き、次の 3 組のキーを交互に送る。それぞれ 101 回測る（その前に 40 回、測らずに走らせる）。
  - 月の中の矢印: 右と左（6 月 15 日と 16 日）
  - 月の端を越える矢印: 右と左（6 月 30 日と 7 月 1 日）。見せる月が替わる
  - 月を替えるキー: Page Down と Page Up（6 月 15 日と 7 月 15 日）
- キーを送るたびに、フォーカスのある日の名前を読む。狙った日に移っていなければ、場面は例外で止まる。
- 時間は 4 つの段に分ける。段の意味は [b12-pickers.md](b12-pickers.md) と同じである（入力、レイアウト、a11y、残り）。割り当ては、測った回の最大を書く。

## 割り当て

木は a11y の木である。入力・レイアウト・残りの段の値は、木があってもなくても同じだった。Debug の JIT（6dc21b6c、場面と製品のコードは同じ）では、月を替えるフレームの入力の段だけが 2〜3 % 多かった（見た目なし 156,064 B、Fluent 202,048 B）。

| フレーム | 見た目 | 入力 | レイアウト | a11y（木あり） | 残り |
| --- | --- | --- | --- | --- | --- |
| 月の中の矢印 | なし | 0 B | 0 B | 0 B | 0 B |
| 月の中の矢印 | Fluent | 0 B | 0 B | 0 B | 0 B |
| 月の端を越える矢印 | なし | 152,992 B | 49,216 B | 18,480 B | 0 B |
| 月の端を越える矢印 | Fluent | 197,536 B | 49,216 B | 18,480 B | 0 B |
| Page Down・Page Up | なし | 153,528 B | 49,216 B | 18,480 B | 0 B |
| Page Down・Page Up | Fluent | 197,984 B | 49,216 B | 18,480 B | 0 B |

- **月の中の矢印は 0 B である。** 設計の「格子の中の矢印のフレーム。割り当て 0」のとおりだった。
- **月を替えるフレーム:** 42 のセルの節は残し、日か状態が変わったセルの中身を作り直す（設計 §13.1、PR #1003 の後のスパイク S6 の問い 2 で決めた形）。端を越える矢印も月を替えるので、Page Down とほぼ同じ割り当てになる。
- **Fluent の差:** 入力の段で約 44,500 B 多い。Fluent の `Day` は、日ごとに行の箱と、色を塗る `Effect` を 1 つずつ作る（`Fluent.Calendar.cs` の `Day`）。
- どの組の後も、何もしない間に求められたフレームは 0 だった。

## 時間

NativeAOT の Release。3 回の値を `/` で並べる。**未測定。2026-12-23 の夜に測る。**

| フレーム | 見た目 | 計の中央値（µs） | 計の最大（µs） | 入力 | レイアウト | a11y（木あり） | 残り |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 月の中の矢印 | なし | | | | | | |
| 月の中の矢印 | Fluent | | | | | | |
| 月の端を越える矢印 | なし | | | | | | |
| 月の端を越える矢印 | Fluent | | | | | | |
| Page Down・Page Up | なし | | | | | | |
| Page Down・Page Up | Fluent | | | | | | |

昼の走りで見えた 2 つの差と、その理由（値は負荷のある PC の中央値で、大きさの比だけを見る）:

- **月を替えるフレームのレイアウトは、見た目の無い Calendar のほうが長い**（1.9 ms と 0.5 ms）。下の Todo のためではない。項目を 0・50・200 にしても、差は同じだった（Debug の JIT で約 20〜31 ms と約 2 ms）。見た目の無い Calendar の日のセルは大きさが決まっていないので、中の文字が替わると、行のグリッド（`Calendar.cs` の `CalendarRow`、列は `Track.Fr(1)`）から測り直す。Fluent のセルは幅と高さが決まっている（`Fluent.Calendar.cs` 189 行目）。この理由はコードを読んだもので、セルの大きさだけを替えて測ってはいない。
- **月の中の矢印の「残り」の段は、Fluent のほうが長い**（53 µs と 1.5 µs）。見た目の無い Calendar はフォーカスの見た目を持たず、描く物が変わらないので、表示リストを作り直さない（`WindowFrames.Build`）。Fluent はフォーカスの輪を描き直す。

## 大きさ

この PR は製品のコードを変えないので、アプリの実行ファイルの大きさは変わらない。
