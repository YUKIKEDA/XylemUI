# B7 の 1 本目: ダイアログのボタンの並びと `await` の形

行 B7 の実装の 1 つ目（Issue #1065、設計 §13.1「ダイアログとフライアウトの組」の「実装の PR の分け方」の 1）。設計の「測ること」の 1〜6 のうち、この PR に当たるものを測った。3 のうちホバーカードの上のポインタの移動は、ホバーカードを入れる実装の 4 つ目で測る。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
dotnet publish samples/Todo -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <todo>
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe dialog"
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe menu"
dotnet build benchmarks/XylemUI.E2E -c Release
benchmarks\XylemUI.E2E\bin\Release\net10.0-windows10.0.22000.0\XylemUI.E2E.exe dialog --count
```

どの場面もウィンドウを開かない。NativeAOT の場面は `benchmarks/XylemUI.E2E/scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にした。

機械は 13th Gen Intel Core i5-13400F。前は `main` の `402a85ca`（このブランチが最後に取り込んだ main）、後はこのブランチの `80328eb3`（製品のコードは `063424d5` と同じ）である。どちらも NativeAOT の Release で発行し（ILC の map 付き）、`gate-exclusive.sh` の下で 1 回の測定の中で走らせた。前と後を、前、後、後、前、前、後、後、前の順に 3 回ずつ走らせた（各側 12 回）。表は各側の最良の値で、µs は中央値である。`dialog` は後だけの場面なので、後の 4 つの枠で 12 回走らせた。

## 場面 `dialog`

`benchmarks/XylemUI.E2E/DialogCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite）に、文字のボタン 1,000 個の列と、確認のダイアログを置く。ダイアログは、題 "Remove the item?"、説明 "It cannot be brought back."、ボタンの並び Remove（既定・壊す）と Cancel を持ち、`Kind = Alert`、`Margin = 24`、半透明の背景である。

| 項目（設計の「測ること」） | 値（最良） | 12 回の幅 | 読み方 |
| --- | --- | --- | --- |
| 1. 開くフレーム: 作る（µs） | 11.7 | 11.7〜19.3 | signal を書き、効果がポップアップの部品を作るまで |
| 1. 開くフレーム: レイアウト（µs） | 48.9 | 48.9〜61.6 | 窓の 1,000 個のボタンは変わらず、ポップアップの部分木だけを測り直す |
| 1. 開くフレーム: 描く（µs） | 3.9 | 3.9〜4.9 | 窓とポップアップの表示リスト。グリフは前の回で作ってある |
| 1. 開いて閉じる 1 回の割り当て（B） | 15,064 | 同じ | 開くフレームと、signal で閉じるフレーム。開く操作で、フレームの経路ではない |
| 2. 開いたままのフレーム（µs / B） | 0 / 0 | 0〜0.1 / 0 | 変化が無いので何もしない（窓の作り直し 0） |
| 3. ダイアログの中の Tab のフレーム（µs / B） | 1.0 / 0 | 1.0〜1.1 / 0 | フォーカスを 2 つのボタンの間で動かす（窓の作り直し 0） |
| 4. 開く動きのフレーム（数 / B） | 13 / 0 | 同じ | 面は 200 ms、背景は 150 ms のフェード。16 ms ずつ進め、開くフレームの後から両方が着くまで |
| 4. 閉じる動きのフレーム（数 / B） | 13 / 0 | 同じ | 閉じるフレームの後から、両方が去ってポップアップが無くなるまで |
| 5. `ConfirmAsync` の呼び出し（B） | 9,440 | 同じ | 呼び出しの中でダイアログの Scope とポップアップを作る |
| 5. `ConfirmAsync` の 1 巡（B） | 16,144 | 同じ | 呼び出し、開くフレーム、Esc、閉じるフレーム、Task の完了 |
| 5. 同じダイアログを signal で開いて閉じる 1 巡（B） | 15,064 | 同じ | 宣言の形。差の 1,080 B が `await` の形の分 |

2・3・4 の割り当ては、どれも 1,000 フレームで 0 B である（動きは 1 巡の全フレーム）。

### 5. `ConfirmAsync` の割り当ての数

COUNT

## 場面 `menu`（前後）

この PR は Core の `PopupBlock` の動きを部分ごとに分けた（枠の動きを開くたびに作り直さず、`Animate` の動きを足せるようにした）。メニューは同じ `PopupBlock` を通るので、`menu` の場面を前後で比べた。既定のキーマップの行は 112 から 114 になる（文脈 `Dialog` の `enter` と `escape`）。

| 項目 | 前 | 後 |
| --- | --- | --- |
| 開く: 作る（µs） | 21.8 | 22.0 |
| 開く: レイアウト（µs） | 56.1 | 56.1 |
| 開く: 描く（µs） | 5.1 | 5.1 |
| Down のフレーム（µs） | 5.4 | 5.8 |
| ホバーのフレーム（µs） | 5.0 | 5.0 |
| 動作を名乗る項目のメニューを開く: 作る（µs） | 50.9 | 50.6 |
| 動作を名乗る項目のメニューを開く: レイアウト（µs） | 121.4 | 122.9 |
| キーの読み 1 回（µs） | 0.7036 | 0.7108 |
| 割り当て（B / フレーム、どの項目も） | 0 | 0 |

差はどれも 12 回の幅の内側である（Down は前 5.4〜9.4、後 5.8〜6.0 µs）。Down のフレームはキーマップを通るので、行が 2 つ増えた分だけ伸びうる。行 B1 の記録（`docs/benchmarks/b1-open-buttons.md`）では 9 行で +0.012〜0.014 µs だった。

## 6. NativeAOT の実行ファイル（Todo）

Todo のサンプルは、項目を消す確認のダイアログに、この PR の `DialogTitle`・`DialogDescription`・`DialogButtons` を使う（`await` の形は使わない）。発行の警告は前も後も 0 である。

| | 前 | 後 | 差 |
| --- | --- | --- | --- |
| `Todo.exe`（B） | 6,143,488 | 6,182,400 | +38,912 |

ILC の map の節の合計は +35,931 B で、名前で分けると次のとおりである（`.dev` の `mapgroups.py` と同じ分け方）。

| 足したもの | B |
| --- | --- |
| ダイアログの部品（`DialogButtons<bool>`、並びの順、最初のフォーカス、Enter と Esc の動作、題と説明、背景と面、ボタンの表） | 23,646 |
| 実行時の表（メタデータ、凍った物、スタックトレースの表、型の表など） | 6,854 |
| Core のポップアップ（`PopupBlock` の部分ごとの動き、`Surface`、窓の操作の当たり判定の背景） | 3,212 |
| a11y の関係（labelled-by・described-by を初めて使う） | 1,501 |
| キーマップの 2 行 | 84 |
| そのほか | 634 |
