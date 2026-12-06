# B7 の 1 本目: ダイアログのボタンの並びと `await` の形

行 B7 の実装の 1 つ目（Issue #1065、設計 §13.1「ダイアログとフライアウトの組」の「実装の PR の分け方」の 1）。設計の「測ること」の 1〜6 のうち、この PR に当たるものを測った。3 のうちホバーカードの上のポインタの移動は、ホバーカードを入れる実装の 4 つ目で測る。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
dotnet publish samples/Todo -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <todo>
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe dialog"
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe button-make"
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe menu"
dotnet build benchmarks/XylemUI.E2E -c Release
dotnet tool restore
dotnet dotnet-trace collect --providers "Microsoft-Windows-DotNETRuntime:0x1280000:5" --output <form>-<n>.nettrace -- <bin>\XylemUI.E2E.exe dialog --count <form> <n>
```

どの場面もウィンドウを開かない。NativeAOT の場面は `benchmarks/XylemUI.E2E/scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にした。`<form>` は `awaited` か `declared`、`<n>` は 200 と 1,200 である。

機械は 13th Gen Intel Core i5-13400F。前は `main` の `fd46eccc`（このブランチが `1be442a4` で main を取り込む前に最後に取り込んだ main）、後はこのブランチの `bb86de6f` である。どちらも NativeAOT の Release で発行し（ILC の map 付き）、`gate-exclusive.sh` の下で 1 回の測定の中で走らせた。前と後を、前、後、後、前、前、後、後、前の順に 3 回ずつ走らせた（各側 12 回）。表は各側の最良の値で、µs は中央値である。`dialog` は後だけの場面なので、後の 4 つの枠で 12 回走らせた。

## 場面 `dialog`

`benchmarks/XylemUI.E2E/DialogCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite）に、文字のボタン 1,000 個の列と、確認のダイアログを置く。ダイアログは、題 "Remove the item?"、説明 "It cannot be brought back."、ボタンの並び Remove（既定・壊す）と Cancel を持ち、`Kind = Alert`、`Margin = 24`、半透明の背景である。

| 項目（設計の「測ること」） | 値（最良） | 12 回の幅 | 読み方 |
| --- | --- | --- | --- |
| 1. 開くフレーム: 作る（µs） | 10.5 | 10.5〜12.1 | signal を書き、効果がポップアップの部品を作るまで |
| 1. 開くフレーム: レイアウト（µs） | 46.7 | 46.7〜51.7 | 窓の 1,000 個のボタンは変わらず、ポップアップの部分木だけを測り直す |
| 1. 開くフレーム: 描く（µs） | 3.9 | 3.9〜4.3 | 窓とポップアップの表示リスト。グリフは前の回で作ってある |
| 1. 開いて閉じる 1 回の割り当て（B） | 15,376 | 同じ | 開くフレームと、signal で閉じるフレーム。開く操作で、フレームの経路ではない |
| 2. 開いたままのフレーム（µs / B） | 0 / 0 | 0 / 0 | 変化が無いので何もしない（窓の作り直し 0） |
| 3. ダイアログの中の Tab のフレーム（µs / B） | 1.0 / 0 | 1.0〜1.1 / 0 | フォーカスを 2 つのボタンの間で動かす（窓の作り直し 0） |
| 4. 開く動きのフレーム（数 / B） | 13 / 0 | 同じ | 面は 200 ms、背景は 150 ms のフェード。16 ms ずつ進め、開くフレームの後から両方が着くまで |
| 4. 閉じる動きのフレーム（数 / B） | 13 / 0 | 同じ | 閉じるフレームの後から、両方が去ってポップアップが無くなるまで |
| 5. `ConfirmAsync` の呼び出し（B） | 9,968 | 同じ | 呼び出しの中でダイアログの Scope とポップアップを作る |
| 5. `ConfirmAsync` の 1 巡（B） | 16,672 | 同じ | 呼び出し、開くフレーム、Esc、閉じるフレーム、Task の完了 |
| 5. 同じダイアログを signal で開いて閉じる 1 巡（B） | 15,376 | 同じ | 宣言の形。差の 1,296 B が `await` の形の分 |

2・3・4 の割り当ては、どれも 1,000 フレームで 0 B である（動きは 1 巡の全フレーム）。

### 5. `ConfirmAsync` の割り当ての数

数は `dotnet-trace` で数えた。JIT の Release で `XylemUI.E2E.exe dialog --count <form> <n>` を走らせ、起動から実行時のキーワード `0x200000`（`GCSampledObjectAllocationHigh`）・`0x80000`（型）・`0x1000000`（型の名前）を有効にする。トレースの `GCSampledObjectAllocation` イベントの `ObjectCountForTypeSample` と `TotalSizeForTypeSample` を型ごとに足す。起動の分を除くため、1 巡の値は 1,200 巡の走りと 200 巡の走りの差を 1,000 で割った値である。イベントは標本なので、数は見積もりで、1 巡に 1 つ作る型は 0.97 のように出る。大きさは JIT の値で、上の表の NativeAOT の値とは合わない。

| 形 | 1 巡の物の数 | 1 巡の大きさ（B） |
| --- | --- | --- |
| `await` の形（`ConfirmAsync`、Esc で取り消す） | 255.0 | 17,858 |
| 宣言の形（signal で開き、Esc で閉じる） | 225.4 | 15,922 |
| 差 | 29.6 | 1,936 |

どちらの形でも、数の多くは文字の部品（題・説明・2 つのボタンの文字の `TextLeaf`、改行と整形の結果の配列、`LineBreakCache`、`ShapedTextCache`）と、Scope と効果の `Action`（`await` の形 37.0、宣言の形 29.7）である。`await` の形が足す物は次のとおりである（差の大きい型。1 巡に約 1 つの型は 1 つと書く）。

| 型 | 1 巡の差 | 何か |
| --- | --- | --- |
| `System.Action` | +7.3 | Scope の片付けと効果。`DialogHost` の片付け（`End`）、要求のボタンごとの押す動作など。呼び出し元までは分けていない |
| `System.Single[]` | +3.4 | 文字の整形の配列。`await` の形の面は `DialogPresenter` の既定の面で、宣言の形の場面の面と作りが違う。呼び出し元までは分けていない |
| `DialogOptions` | +1.8 | 既定の値と `with { Kind = ... }` の写し |
| `Func<Element>` | +1.8 | ダイアログの中身と面を作る関数 |
| `Task<bool>`、`TaskCompletionSource<bool>`、`DialogRequest<bool>`、`ConfirmOptions`、`Shown<bool>`、`Signal<bool>`、`PopupBlock`、`List<PopupBlock.Presence>` | 各 +1 | 呼び出しごとの Task、要求、開いている印、ポップアップ |
| `SourceEdge[]`、`ObserverEdge[]` | 各 +1 | 新しい signal と効果の辺 |
| `Func<DialogButtonLook, Action, Element>`、ボタンの配列の列挙子、閉包 5 つ | 各 +1 | 要求のボタンから並びを作る |
| `Func<LayoutStyle, LayoutStyle>`、`Flex`、`KeyHandlerEntry[]` | −1.8、−1.1、−1.0 | 宣言の形の場面が自分で書く箱の形とキーの表で、`await` の形には無い |

Flutter の `showDialog` は 1 回ごとに route と `Future`（`Completer`）を作り、Avalonia の `ShowDialog<T>` も `TaskCompletionSource` と `Task` を作る。XylemUI の `await` の形が 1 巡に足す約 30 個も、同じく呼び出しごとの Task、要求、ポップアップである。

## 場面 `button-make`（前後）

`benchmarks/XylemUI.E2E/ButtonMakeCost.cs`。この PR から、Enter を自分で受けるボタンは作られるときに窓ごとの表（`DialogTables` の Enter のボタンの表）に自分の節点を入れる。ダイアログを開かないアプリでも入れるので、ボタンを作る費用を前後で比べた。窓の無い木に、空の箱を中身にした `Button` を 1,000 個、自分の Scope の中で作って根の下に置き、Scope を捨てて外す。31 回（前に 10 回）の中央値である。

| 項目 | 前 | 後 | 差 |
| --- | --- | --- | --- |
| 1,000 個を作る（µs） | 1,077.4（1,077.4〜1,209.8） | 1,156.5（1,156.5〜1,352.7） | +79.1（1 個 +0.08） |
| 1,000 個を作る割り当て（B） | 1,504,216 | 1,528,360 | +24,144（1 個 +24） |
| 1,000 個を外す（µs） | 181.3（181.3〜217.9） | 189.2（189.2〜227.3） | +7.9 |
| 1,000 個を外す割り当て（B） | 0 | 0 | 0 |

作るときの差は、表（`HashSet<NodeHandle>`）に 1 つ入れる時間と、表の項目（16 B）と表が伸びるときの作り直しである。ボタンごとの片付けの閉包は持たない。外したボタンの節点は表に残り、表の数が前に掃除した数の 2 倍（最小 256）に届いたとき、外れた節点（世代が合わない `NodeHandle`）をまとめて落とす。表の数は、生きているボタンの数の 2 倍（最小 256）を超えない（`ButtonTests.EnterButtons_FreedButtonsLeaveTheTable_AsItGrows`）。

## 場面 `menu`（前後）

この節だけは前の測定で、前は `main` の `402a85ca`、後はこのブランチの `80328eb3`（製品のコードは `063424d5` と同じ）である。`402a85ca` と下の前 `fd46eccc` の間に製品のコード（`src`・`samples`）の違いは無い。この PR は Core の `PopupBlock` の動きを部分ごとに分けた（枠の動きを開くたびに作り直さず、`Animate` の動きを足せるようにした）。メニューは同じ `PopupBlock` を通るので、`menu` の場面を前後で比べた。既定のキーマップの行は 112 から 114 になる（文脈 `Dialog` の `enter` と `escape`）。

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

## 6. NativeAOT の実行ファイル

Todo のサンプルは、項目を消す確認のダイアログに、この PR の `DialogTitle`・`DialogDescription`・`DialogButtons` を使う（`await` の形は使わない）。発行の警告は前も後も 0 である。E2E は新しい場面 `dialog` と `button-make` を持つ。

| | 前 | 後 | 差 | ILC の map の差 |
| --- | --- | --- | --- | --- |
| `Todo.exe`（B） | 6,143,488 | 6,191,104 | +47,616 | +43,860 |
| `XylemUI.E2E.exe`（B） | 9,174,528 | 9,252,352 | +77,824 | +70,997 |

### 実行ファイルの差と map の差の違い

実行ファイルの差は節（section）の生の大きさの差の和で、map の差より Todo で 3,756 B、E2E で 6,827 B 大きい。違いは map に節点として出ない 2 つの節と、節の中の詰め物である（`dumpbin -headers` の節の表と map の節点の `Length` の和を比べた。`.dev/pesize.py` と同じ比べ方）。

| 節 | Todo の差（B） | E2E の差（B） | 中身 |
| --- | --- | --- | --- |
| `.text` | +20,992 | +35,328 | 機械語。map の `MethodCode` |
| `.rdata` | +21,504 | +32,768 | 型の表、GC の情報、メタデータなど |
| `.data` | +2,048 | +4,608 | 書ける表と静的な値。初期値の無い部分はファイルに無い（仮想の大きさは Todo +3,040、E2E +6,304） |
| `.pdata` | +1,536 | +2,560 | 足したメソッドの巻き戻しの表。map の節点に無い |
| `.reloc` | +1,536 | +2,560 | 基底の再配置の表。map の節点に無い |
| 計 | +47,616 | +77,824 | |

Todo では `.pdata` と `.reloc` が 3,072 B、残りの 684 B が `.text`・`.rdata`・`.data` の中の節点の間の詰め物（メソッドの先頭の揃え）と、ファイルの 512 B の揃えである。E2E では 5,120 B と 1,707 B である。前の測定（前 `402a85ca`、後 `80328eb3`）の `Todo.exe` の +38,912 B と map の +35,931 B の差 2,981 B も、同じ 2 つの節と詰め物である。

### map の差の内訳

節点の名前で分けた（`.dev/mapgroups.py`、先に当たった組に入れる）。

| 組（名前の正規表現） | Todo（B） | E2E（B） | 中身 |
| --- | --- | --- | --- |
| E2E の場面（`XylemUI_E2E`） | 0 | +10,299 | 場面 `dialog` と `button-make`、数えるための走り |
| ダイアログ（`Dialog`・`Backdrop`・`FirstFocusable`・`NextOutside`・`ConfirmPanel`） | +28,235 | +37,705 | `DialogButtons<bool>`、並びの順、最初のフォーカス、Enter と Esc の動作、題と説明、背景と面、重ねた背景の表、Enter のボタンの表、`DialogHost`（E2E だけ） |
| Core のポップアップ（`Popup`・`Overlay`） | +3,367 | +4,021 | `PopupBlock` の部分ごとの動き、`Surface`、`KeepsOpen`、窓の操作の当たり判定の背景 |
| ボタン（`Button`） | +159 | +214 | 押すボタンと `RepeatButton` の登録 |
| a11y の関係（`Access`・`Labelled`・`Described`・`Relat`） | +1,211 | 0 | labelled-by・described-by を初めて使う（E2E はすでに使っている） |
| 実行時の表（メタデータ、凍った物、スタックトレースの表、型の表など） | +6,775 | +12,875 | 足した型とメソッドの分 |
| そのほか | +4,113 | +5,883 | 上の名前に当たらない総称の型（`List<(NodeHandle, Paint?)>` など）と、その型の表と機械語 |
