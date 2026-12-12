# B12 の 4 本目: 回る列と DatePicker・TimePicker のフレームと大きさ

行 B12 の実装の 4 つ目（Issue #1002、PR #1296、設計 §13.1「日付と時刻の組」の「測ること」）。この PR に当たるのは、回る列のスクロールのフレーム（割り当て 0 B）、ポップアップを開くフレーム、NativeAOT の実行ファイルの大きさの増分である。閉じるフレームと、ホイールと輪の戻しのフレームも測った（`open-ends.mdc`）。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene rollingpicker -Runs 3 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene "rollingpicker --a11y-tree" -Runs 3 -Out <file.jsonl>
python -I benchmarks/XylemUI.E2E/mapgroups.py <before.map.xml> <after.map.xml> "scene=RollingPickerCost|E2E_Program" "pickers=RollingPicker|PickerColumn|PickerRow|RollingDatePicker|RollingTimePicker|DatePicker|TimePicker|PickerButton|DatePart" "loop=LoopBlock|LoopItems" "keys=PrimitiveKeyBindings" "strings=PrimitiveStrings" "frameworkgen=S_P_CoreLib" "coretables=PrivateImplementationDetails"
```

- 機械は 13th Gen Intel Core i5-13400F である。発行は NativeAOT の Release である。
- どの走りも `gate-exclusive.sh` の下で、3 回ずつ走らせた。場面はウィンドウを開かない。`scene-runs.ps1` は、論理プロセッサ 2 に固定し、優先度を高にして走らせる。

## 場面 `rollingpicker`

`benchmarks/XylemUI.E2E/RollingPickerCost.cs`。

- 窓は 800 × 600 で、GPU を使わず、文字は DirectWrite で描く。ロケールは `en` である。
- 左上に 2026-06-15 の DatePicker か 13:05 の TimePicker を 1 つ置き、その下に 200 項目の Todo のサンプルを置く。
- 欄にフォーカスを置き、F4 で開き、Esc で閉じる。これを 31 回測る（その前に 3 回、測らずに走らせる）。
- 開いたまま、列ごとに次を 101 回ずつ測る（その前に 10 回、測らずに走らせる）。
  - 上キーと下キーを交互に送る。列は 1 行ずつ動く。
  - 列の上で、ホイールを -100・100・-50・50 の順に回す（1 ノッチと、行の長さより長くノッチより短い量）。
  - ループする列（日付の月と日、時刻の時と分）では、スクロールの位置を最初から 3 つ目と最後から 3 つ目の位置へ交互に跳ばす。長いフリングと同じく、輪を丸ごと戻す道（`LoopBlock` の 264〜277 行目）を通る。
- 時間は 4 つの段に分けて測る。
  - 入力: キーかホイールのハンドラ。跳ばす時は位置を書くだけである
  - レイアウト: Materialization とレイアウトのパス
  - a11y: a11y の木の更新（`--a11y-tree` の時だけ。どのアダプタにも渡さない）
  - 残り: 表示リストとグリフ
- 各段で割り当てたバイトも測る。割り当ては、測った回の最大を書く。

## 開くフレームと閉じるフレーム

7c508782 の中身で測った（P8 の後、B1 の前）。3 回の値を `/` で並べる。

| フレーム | 計の中央値（µs） | 計の最大（µs） | 入力の割り当て | レイアウトの割り当て | a11y の割り当て（木あり） | gen0 の GC |
| --- | --- | --- | --- | --- | --- | --- |
| DatePicker を開く | 3,229 / 3,274 / 3,204 | 5,454 / 5,634 / 5,385 | 126,464 B | 1,035,872 B | 75,320 B | 31 回に 3 回 |
| DatePicker を閉じる | 199 / 211 / 187 | 227 / 306 / 218 | 0 B | 0 B | 0 B | 0 |
| TimePicker を開く | 987 / 1,041 / 985 | 1,615 / 1,843 / 1,540 | 55,272 B | 296,104 B | 24,104 B | 31 回に 1 回 |
| TimePicker を閉じる | 77 / 92 / 76 | 101 / 162 / 96 | 128 B | 0 B | 24 B | 0 |

- **開く:** ポップアップの部分木を作り、レイアウトする。DatePicker のポップアップの節は 1,233 個、TimePicker は 383 個である。列は項目の 1 周の行をすべて作って木に残す（月 12、日 31、年 201、時 12、分 60、午前午後 2。設計 §3.4 の P1）。開くフレームの時間と割り当ての大半は、この行のレイアウトである。見える行だけを作って使い回す形は、行 B14 で設計して測る。
- **a11y の割り当て（開く）:** 列の行の a11y の節を作る分である。木が無ければ 0 B である。
- **閉じる:** ポップアップを外し、フォーカスを欄へ戻す。
  - TimePicker の入力の段の 128 B は、欄の Group の `AccessibilityInfo` を 1 つ作る分である。閉じると Expanded が変わるので、部品が Group の情報を書き直す。
  - TimePicker の a11y の段の 24 B は、時の区切りの値の文字 "1"（13:05 の 12 時間の時）である。数は閉じるフレームに 1 つである。フォーカスが時の区切りへ戻ると、a11y の木はその節を書き直し、区切りの値の文字を `DateTimeSegments.TextOf` で作る（1 文字の string は 24 B）。JIT で `AccessibilityTree.Update` の各段の後に割り当てを読むと、24 B は、印の付いた節を書き直す段に、閉じるたびに 1 回出た。区切りの値の文字を節を書く時に作るのは、行 B12 の実装の 3 つ目で決めた形である（`docs/benchmarks/b12-datetimefield.md` の「割り当て」）。支援技術が窓を読んでいる時だけ出る。DatePicker の欄は値の文字を `AccessibilityInfo.Value` に持つので、閉じるフレームは 0 B である。

## 列の 1 歩

同じ走りで、上キーと下キーの 1 歩の計の中央値（µs）である。割り当ては、どの列のどの段も、木があってもなくても 0 B だった。

| 列（行の数） | 木なし | 木あり |
| --- | --- | --- |
| 月（12） | 24.4 / 24.1 / 24.2 | 25.9 / 28.5 / 26.0 |
| 日（31） | 25.0 / 27.1 / 27.1 | 33.0 / 33.0 / 30.4 |
| 年（201） | 14.7 / 16.0 / 14.8 | 29.0 / 29.3 / 27.3 |
| 時（12） | 18.4 / 34.1 / 16.9 | 20.5 / 20.5 / 20.7 |
| 分（60） | 25.7 / 48.3 / 23.6 | 31.0 / 30.9 / 31.2 |
| 午前午後（2） | 10.2 / 19.6 / 9.5 | 11.0 / 11.0 / 11.3 |

- ループする列の 1 歩は、輪の行を並べ替えてレイアウトし直す。年の列はループせず、行を並べ替えないので、木なしでは速い。木ありでは、選ばれた行が変わるので、2 つの行の節を書き直す。
- 時刻の列の木なしの 2 回目は、ほかの 2 回のほぼ 2 倍である。その回だけ、時刻のどの列も同じ割合で遅いので、走りの間の機械の状態による。
- **§11.3 の予算:** 最も長い 1 歩は 164 µs で、120 Hz の 8.33 ms の 2 % である。

## P1 と P8 で比べた形

- **P1（範囲の外の行を layout と a11y の木から外す形）:** その形では、年の列の 1 歩が 16 µs から 66 µs になり、木ありでは節が出入りして 1 歩に 1,024 B を割り当てた。開くフレームも速くならなかった。オーナーは今の形を選んだ（設計 §3.4 の P1）。
- **P8（`LoopBlock` から型引数を外す形）:** E2E の 3 つの型の組で、ILC の map の回る一覧の節点が 21,659 B 減り、型の組ごとの `List<Signal<T>>` などの型の表が 8,108 B 増えた。差し引き 13,551 B 小さい。1 歩の割り当ては前も後も 0 B で、時間も変わらなかった。

## 大きさ

main の b193ec0b と、このブランチの 016a5bd2 を比べた。`XylemUI.E2E.exe` は 10,171,392 B から 10,280,960 B になった（+109,568 B）。ILC の map の差は +100,115 B である。

| 群 | B |
| --- | --- |
| ピッカー（`RollingPicker`・`PickerColumn`・`PickerRow`・DatePicker・TimePicker） | +31,937 |
| 回る一覧（`LoopBlock`・`LoopItems`） | +17,198 |
| 場面（`RollingPickerCost` と E2E の入口） | +14,763 |
| .NET の型の生成（`S_P_CoreLib`） | +22,200 |
| キーと文言 | +34 |
| 残り（凍った物の配列 +3,000、メタデータ +2,825、スタックトレースの表 +2,317 など） | +13,983 |

- 場面の 14,763 B はアプリに入らない。アプリが DatePicker と TimePicker を使う時の増分は、場面を除いた約 85 KB である。

## 残ること

- 開くフレームの約 3.2 ms と約 1 MB は、見えない行を作ってレイアウトする分である。行 B14 で、見える行だけを作って使い回す形を設計し、今の形と比べる。
