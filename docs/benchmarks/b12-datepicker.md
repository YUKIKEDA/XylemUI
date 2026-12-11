# B12 の 2 本目: CalendarDatePicker のポップアップを開くフレーム

行 B12 の実装の 2 つ目（Issue #1002、設計 §13.1「日付と時刻の組」の「測ること」）。この PR に当たる 2 つを測った。1 つは「ポップアップを開くフレーム（CalendarDatePicker …）の時間」で、閉じるフレームも測った。もう 1 つは「NativeAOT の実行ファイルの大きさの増分」で、この PR は CalendarDatePicker を初めて出す。DatePicker と TimePicker のポップアップは、それを入れる 4 つ目の PR で測る。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene datepicker -Runs 3 -Out <file.jsonl>
python -I benchmarks/XylemUI.E2E/mapgroups.py <before.map.xml> <after.map.xml> "scene=DatePickerCost|E2E_Program" "picker=CalendarDatePicker|DatePickerState|DateInput|DatePicker" "calendar=Calendar|DateRange" "strings=PrimitiveStrings" "formatter=DateFormatter|DatePattern|DateRangeFormat|Interval" "frameworkgen=S_P_CoreLib" "coretables=PrivateImplementationDetails"
```

場面はウィンドウを開かない。`scene-runs.ps1` は、論理プロセッサ 2 に固定し、優先度を高にして走らせる。`gate-exclusive.sh` の下で 3 回走らせた。

- 機械は 13th Gen Intel Core i5-13400F。
- 発行したのは、このブランチの `094873f0` に場面（`5f0fc28e` と同じもの）を足した作業木で、NativeAOT の Release である。`5f0fc28e` で足した `--opens` の繰り返しは、発行した版には入っていない。
- 3 回の各回の前の負荷は 21 %、15 %、10 % だった。どの回も、1 回の走りは 0.4 秒である。

## 場面 `datepicker`

`benchmarks/XylemUI.E2E/DatePickerCost.cs`。

- 窓は 800 × 600 で、GPU を使わず、文字は DirectWrite で描く。
- 左上にピッカーを 1 つ置き、その下に 200 項目の Todo のサンプルを置く。ロケールは `en`。
- ピッカーは 3 種類を測る。
  - 1 日（2026-06-15 を選んである）
  - 範囲（2026-06-15〜06-20）
  - 1 日で、日のセルの中身を 16 × 16 の空の箱にしたもの（`CalendarOptions.Day`）
- 操作は、欄にフォーカスがある状態で F4 を押して開き、Esc で閉じる。
- 時間は 3 つの段に分けて測る。
  - キー: 欄の文字を読み、signal を書き、ポップアップのカレンダーを作り、格子にフォーカスを入れるまで。
  - レイアウトのパス。
  - フレームの残り: 表示リストとグリフ。
- 各段で割り当てたバイトも測る。
- 31 回の中央値を取る。その前に 3 回、測らずに走らせる。

| 項目 | 1 日 | 範囲 | 日を空の箱 | 3 回の幅（1 日） |
| --- | --- | --- | --- | --- |
| 開く: キー（µs） | 242.8 | 157.3 | 137.0 | 205.9〜262.4 |
| 開く: レイアウト（µs） | 2,649.7 | 2,608.9 | 2,234.1 | 2,405.3〜2,685.8 |
| 開く: フレームの残り（µs） | 44.1 | 36.1 | 24.8 | 30.0〜57.3 |
| 開くフレームの計（µs、中央値） | 2,937.4 | 2,811.8 | 2,397.4 | 2,642.8〜3,001.3 |
| 開くフレームの計（µs、31 回の最大） | 3,120.6 | 3,900.2 | 2,484.9 | 2,877.9〜3,343.8 |
| 開く: キーの割り当て（B） | 202,768 | 202,848 | 169,544 | 同じ |
| 開く: レイアウトの割り当て（B） | 53,632 | 53,632 | 10,768 | 同じ |
| 開く: フレームの残りの割り当て（B） | 0 | 0 | 0 | 同じ |
| 閉じる: キー（µs） | 32.0 | 26.3 | 23.1 | 22.8〜43.0 |
| 閉じる: レイアウト（µs） | 0.1 | 0.1 | 0.0 | 0.0〜0.1 |
| 閉じる: フレームの残り（µs） | 14.4 | 14.1 | 12.9 | 12.2〜16.0 |
| 閉じる: キーの割り当て（B） | 248 | 248 | 248 | 同じ |
| 開く時に gen-0 の GC が走った回数（31 回のうち） | 0 | 0 | 0 | 同じ |
| ポップアップの節点 | 134 | 134 | 134 | 同じ |

表の値は 3 回目の走りのもので、幅の列は 1 日のピッカーの 3 回の幅である。範囲と空の箱も、3 回の幅は同じくらいだった（範囲の開くフレームは 2,581.6〜2,822.6 µs、空の箱は 2,201.2〜2,462.1 µs）。

### 開くフレームの時間

- 開くフレームの約 9 割はレイアウトの段である。プロファイルで、そのほとんどが CSS Grid の計算だと分かった。
- **プロファイル:** `datepicker --opens 2000` で 1 日のピッカーを 2,000 回開いて閉じ、Visual Studio の収集器で標本を取った（`cpu-profile` のスキル）。
  - 標本 23,887 のうち 88.9 % が `LayoutEngine.RunLayoutPass` の中だった。
  - その中の `ComputeGrid` は、全体の 83.4 % を含む。
    - カレンダーは週の 1 行ごとに 7 列の `Grid`（`Track.Repeat(7, Track.Fr(1))`、`Calendar.cs` の `MonthGrid`）を作る。年と 10 年の表示の格子も、隠したまま作っておく。
    - 自分だけの時間が多いのは、ブロックと Grid の配置（`Compute` 8.2 %、`ComputeBlock` 7.7 %、`LayOutBlockChildren` 4.2 %、`LayoutChild` 3.9 %、`ContentBasedBlockWidth` 3.5 %）、測った寸法の控え（`MeasureCache.Store` 3.3 %、`LayoutCacheKey.Matches` 3.0 %）、Fr の列の大きさを内容から決める処理（`SizeTracksForSpanningItems` 2.7 %、`DistributeUpToLimits` 1.4 %、`AutomaticMinimum` 1.4 %）だった。
    - ポップアップの枠は幅を内容から決めるので、各行の Grid は内容の最小と最大を求める測定と本番の配置で、何度も計算されると読める。控えの出し入れに 6.3 % かかっていることが、その読みに合う。ただし、回数は数えていない。
  - 文字の測定（`MeasureText`）は 2.3 % だった。DirectWrite の時間は、合わせて約 4 %。
  - 部品を作る段（`CalendarState.Build`）は 5.4 % だった。その中に、セルごとに日付の書式を作る `DateFormatter.FromSkeleton` の 2.2 % が入る（#1140 の Measurements と同じ作りで、問い 2）。
- **空の箱の場面:** 日の 42 セルの文字を空の箱にすると、レイアウトは 2,649.7 µs から 2,234.1 µs になった（−415.6 µs、−16 %）。日の文字の測定と整形は、開くフレームの一部でしかない。残りの約 2.2 ms は、文字を含まない Grid の配置である。
- **範囲:** 範囲のピッカーは、キーの段が 1 日より短い（157.3 µs と 242.8 µs）。作るカレンダーは、選択のモードのほかは同じである。差の約 85 µs は 3 回とも同じ向きに出た（1 日は 205.9〜262.4 µs、範囲は 143.5〜166.1 µs）が、内訳はプロファイルを取っていないので分けていない。
- 開くフレームは 60 Hz のフレームの 16.7 ms に収まる（最大 3.9 ms）。開くのは利用者の 1 回の操作で、毎フレームの経路ではない。

### 割り当て

- **開く時、キーの段の 202,768 B:** ポップアップの部品を作る分である。Scope と効果、134 の節点、日のセル 42 個の中身と a11y の名前、セルごとの日付の書式（`DateFormatter`）が入る。日を空の箱にすると 169,544 B になる。差の 33,224 B が、42 個の日の中身（文字の葉と、その書式と名前の文字列）である。範囲は 80 B 多い。内訳は数えていない。
- **開く時、レイアウトの段の 53,632 B:** 新しい文字の葉の整形の結果である。日を空の箱にすると 10,768 B になる。差の 42,864 B が日の 42 個の文字で、残りの 10,768 B は曜日の見出し 7 個と題と頭のボタンの文字である。
- **開く時、フレームの残り:** 0 B。
- **閉じる時の 248 B:** 1 つは開くボタンの a11y の情報 `AccessibilityInfo`（record class）で、開閉のたびに効果が新しく作って書く。JIT の Release で、閉じる時にこれを書かないように一時的に変えて走らせると、閉じる時の割り当ては 248 B から 120 B になった（確かめたあと、元に戻した）。残りの 120 B は、Esc で閉じる Core の道（`PopupBlock.Dismiss` から、部品の Scope を捨て、フォーカスを欄に戻すまで）の割り当てで、型までは分けていない。
- 31 回の開くフレームで gen-0 の GC は一度も走らなかった。

## NativeAOT の実行ファイル

E2E は、ギャラリーの外の実行ファイルである。前は、同じ作業木から `Program.cs` の `datepicker` の行を除いて発行した。これで CalendarDatePicker と Calendar を呼ぶ所が無くなり、両方が刈り込まれる。後は、上の場面を入れたものである。発行の警告は、前も後も 0 だった。

| | 前 | 後 | 差 | ILC の map の差 |
| --- | --- | --- | --- | --- |
| `XylemUI.E2E.exe`（B） | 9,371,136 | 9,495,040 | +123,904 | +113,045 |

map の差の内訳（`mapgroups.py`。節点の名前で分けた）:

| まとまり | 差（B） | 何か |
| --- | --- | --- |
| Calendar（`Calendar`・`DateRange`） | +39,419 | ピッカーの中のカレンダー。E2E はこれまで Calendar も使っていなかった |
| CoreLib の型の実体 | +19,209 | `HashSet<DateOnly>`（複数の日のモード）、`DateOnly` の書式、`Signal<DateOnly?>` など |
| ピッカー（`CalendarDatePicker`・`DateInputProblem` ほか） | +13,022 | この PR の部品 |
| 場面（`DatePickerCost`） | +8,257 | 測る場面自身。製品の増分ではない |
| Core のデータの表（`PrivateImplementationDetails`） | +4,723 | Core の固定の表の 3 つ（1,685・1,582・1,456 B）。新しく呼ぶようになった Core の道が引く。どの表かは分けていない |
| `DateFormatter` | +3,285 | E2E がこれまで使っていなかった書式の道（範囲の書式、解析など） |
| `PrimitiveStrings` | +408 | 足した 7 つの文言の読み口 |
| その他 | +24,722 | メタデータ 5,499、凍結した物の表 5,184、スタックトレースの表 3,089、型の表、GC の情報など。上のまとまりに付いて増える表 |

- 実行ファイルの差は、map の差より 10,859 B 大きい。差は節の生の大きさの和なので、map の節点に出ない `.pdata`・`.reloc` と、節の詰め物の分が入る（`docs/benchmarks/b7-dialog.md`「実行ファイルの差と map の差の違い」と同じ）。
- 場面の 8,257 B を除くと、ピッカーとそのカレンダーが足すのは約 105 KB（map）である。
