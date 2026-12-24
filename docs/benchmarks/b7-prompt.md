# B7 の 5 本目: `PromptAsync` と About

行 B7 の実装の 5 つ目（Issue #1065、設計 §13.1「ダイアログとフライアウトの組」の「実装の PR の分け方」の 5）。設計の「測ること」の 7（実装の 5 つ目の問い 6 で決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7646331256)）と 6（NativeAOT の実行ファイルの増分）を測った。この PR は見た目の無い `DialogPresenter` の面（本文と中身をスクロールの箱に入れる）と、`Primitive.Dialog` の面（縦の flex）も変えたので、行 B7 の 1 本目の場面 `dialog` を前後で比べた。

**2026-12-23 からの割り当ての数（Issue #1230）:** この記録の文字を打つ割り当ては、場面の入力の時計と窓の時計が別だった版で測った。今の場面は 1 つの時計を使い（`benchmarks/XylemUI.E2E/InputClock.cs`）、元に戻す時のグループは編集ごとに別になる。同じコードの前後を 2 回ずつ動かすと（NativeAOT）、1 字打つ割り当ては、`Validate` の有る無しのどちらも、136 B から 201.2 B に変わった。ダイアログを開く、閉じる、Tab の割り当ては変わらない。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene prompt -Runs 1 -Out <file>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene dialog -Runs 1 -Out <file>
dotnet build benchmarks/XylemUI.E2E -c Release
dotnet tool restore
dotnet dotnet-trace collect --providers "Microsoft-Windows-DotNETRuntime:0x1280000:5" --output <scene>-<form>-<n>.nettrace -- <bin>\XylemUI.E2E.exe <scene> --count <form> <n>
```

どの場面もウィンドウを開かない。`scene-runs.ps1` は論理プロセッサ 2 に固定し、優先度を高にして、負荷が 25 % を下回ってから走らせる。`<scene> --count <form>` は、`prompt` の `prompt`・`confirm`・`about` と、`dialog` の `awaited` で、`<n>` は 200 と 1,200 である。

機械は 13th Gen Intel Core i5-13400F。前は `main` の `f6af1ea1`（このブランチの元）、後はこのブランチである。どちらも NativeAOT の Release で発行し（ILC の map 付き）、`gate-exclusive.sh` の下の 1 回の測定の中で、前、後、後、前、前、後の順に走らせた（各側 3 回）。`prompt` は後だけの場面なので、後の 3 つの枠で走らせた。表は各側の最良の値で、µs は中央値である。括弧は 3 回の幅である。割り当てのバイト数は、どの項目も 3 回とも同じだった。

## 場面 `prompt`

`benchmarks/XylemUI.E2E/PromptCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite）に、文字のボタン 1,000 個の列と、宣言した About を置き、`Dialogs.Use()` の `DialogHost` で `PromptAsync("Rename the item", "New name:")` を開く。面は見た目の無い `DialogPresenter`（題、スクロールの箱、ボタンの並びの列）で、背景も余白も無い。最初の文字は "ab" である。

| 項目 | 値（最良） | 幅 | 読み方 |
| --- | --- | --- | --- |
| 開くフレーム: 呼び出し（µs） | 20.4 | 20.4〜21.1 | `PromptAsync` の中で、ダイアログの Scope、`Field`、`TextField`、スクロールの箱、ボタンの並びを作る |
| 開くフレーム: レイアウト（µs） | 48.6 | 48.6〜52.5 | ポップアップの部分木だけを測る。窓の 1,000 個のボタンは変わらない |
| 開くフレーム: 描く（µs） | 4.2 | 4.2〜4.4 | 窓とポップアップの表示リスト |
| 1 巡の割り当て（B） | 24,880 | 同じ | 呼び出し、開くフレーム、Esc、閉じるフレーム。下の「`PromptAsync` の割り当て」 |
| 開いたままのフレーム（µs / B） | 0.1 / 0 | 0.1 / 0 | 変化が無いので何もしない（窓の作り直し 0） |
| 中の Tab のフレーム（µs / B） | 4.4 / 0 | 4.4〜4.5 / 0 | 欄、OK、Cancel の間を回る（窓の作り直し 0）。Tab の行はどれも、下の「Tab」の別の 3 回の組 |
| Tab: 欄に出入りする / ボタンの間（µs） | 4.5 / 1.8 | 4.5〜4.8 / 1.8〜1.9 | ポップアップの表示リストを作るのは、前者で毎回、後者で 0 回。段は下の「Tab」 |
| 1 字打つ（`Validate` 無し）: 入力・レイアウト・描く（µs） | 0.6 / 22.7 / 2.8 | どれも同じ | "ab" の後ろに "c" を打つ |
| 1 字打つ（`Validate` 無し）の割り当て（B / フレーム） | 136 | 同じ | `TextField` の道の分。行 B9 の `plain_` と同じ（下の「1 字打つ」） |
| 1 字打つ（誤りの後）: 入力・レイアウト・描く（µs） | 1.0 / 43.7 / 2.9 | 1.0 / 43.7〜44.7 / 2.9〜3.0 | 規則が走り直し、誤りが消える。下の「1 字打つ」 |
| 1 字打つ（誤りの後）の割り当て（B / フレーム） | 136 | 同じ | 規則と誤りの道は 0 B を足す |
| `PromptAsync` の呼び出し（B） | 18,224 | 同じ | |
| `PromptAsync` の 1 巡（B） | 24,880 | 同じ | `ConfirmAsync` より 8,240 B 多い |
| 同じ題と本文の `ConfirmAsync` の呼び出し（B） | 11,032 | 同じ | |
| 同じ題と本文の `ConfirmAsync` の 1 巡（B） | 16,640 | 同じ | |
| About を開くフレーム: 作る・レイアウト・描く（µs） | 18.0 / 59.7 / 6.8 | 18.0〜21.0 / 59.7〜62.8 / 6.8〜7.3 | 版、細則、Web サイトのリンク、ライセンス 2 つの About を signal で開く |
| About の 1 巡の割り当て（B） | 24,408 | 同じ | 開くフレーム、Esc（「閉じる」を押す）、閉じるフレーム |

開いたまま・Tab・1 字打つの割り当ては、1,000 フレームで数えた。各段は、開いた後にフォーカスが欄にあること、Tab がフォーカスを動かしたこと、規則の呼ばれた数と見た文字（"c" の後は "abc"、Backspace の後は "ab"）を確かめる。1 字打つ段の最後に "c" と Enter を送り、`PromptAsync` が "abc" で終わることも確かめる。打つか Backspace のどちらかが効いていなければ、別の文字で終わる。

### Tab

Tab の数はどれも、`gate-exclusive.sh` の下の 1 回の測定（2026-12-13）で取った。E2E は `ad65c38b`（main の取り込み `17893e87` の後）で、`prompt`、送り方だけを変えた `prompt`（下）、`dialog` の順に 3 巡走らせた。上の表のほかの行とは別の回なので、Tab の行どうしで比べる。表は最良で、括弧は 3 回の幅である。割り当ては 0 B、窓の作り直しも 0 である。

Tab のフレームは 4.4 µs で、場面 `dialog` の 2 つのボタンの間の Tab（1.3 µs）より長い。どの段の差かを見るため、Tab のフレームを入力・レイアウト・描くの 3 段に分け、ポップアップの表示リストを作った数を数えた。`prompt` の Tab は、欄に出入りする物とボタンの間の物に分けた。

| 段 | `prompt`: 欄に出入りする（62 フレーム） | `prompt`: ボタンの間（31 フレーム） | `dialog`（31 フレーム） |
| --- | --- | --- | --- |
| フレーム（µs） | 4.5（4.5〜4.8） | 1.8（1.8〜1.9） | 1.3（3 回同じ） |
| 入力（µs） | 1.8（1.8〜1.9） | 1.7（1.7〜1.8） | 1.2（1.2〜1.5） |
| レイアウト（µs） | 0 | 0 | 0 |
| 描く（µs） | 2.6（2.6〜2.7） | 0.1（0.1〜0.2） | 0.1 |
| 表示リストを作った数（1 フレームあたり） | 1 | 0 | 0 |

`prompt` の Tab は 3 回に 2 回が欄に出入りする。そのため、Tab 全体の中央値は欄に出入りする側の 1 フレームになる。表の 62 対 31 フレームは、行き先で分けるループ（`TimeTabsApart`、93 フレーム）の数で、ちょうど 2 対 1 になる。Tab 全体の段の値と作った数は、別のループ（`TimeTabStages`、31 フレーム）で取った。31 は 3 で割り切れないので、10 巡のあとに欄に出入りする Tab が 1 回余り、作った数は 21 回、1 フレームあたり 0.68 回（21/31）になる。2/3（0.667）より少し多いのは、この余りの分である。

**描く段の差（約 2.5 µs）。** 1 行の欄は、フォーカスがある間だけ選択を描く（`TextField.cs` の `PaintSelection`、§4.9）。フォーカスを取ると文字を全部選ぶので、欄に入る Tab と欄から出る Tab は欄の描き方を変え、ポップアップの表示リストを毎回作り直す。見た目の無い presenter のボタンは、フォーカスで描き方が変わらない。そのため、ボタンの間の Tab は何も作らず、描く段は `dialog` と同じ 0.1 µs である。

**入力の段の差（0.5 µs）。** ボタンの間の Tab でも、入力の段は `dialog` より 0.5 µs 長い（1.7 対 1.2 µs）。場面の送り方が違い、`prompt` は Tab の押しと離しの 2 つを送り、`dialog` は押しだけを送る。この違いだけを変えた一時の版（`prompt` の Tab を押しだけにした版、コミットしていない）を、同じ測定の中で走らせた。

| `prompt` のボタンの間の Tab | 押しと離し | 押しだけ |
| --- | --- | --- |
| 入力（µs） | 1.7（1.7〜1.8） | 1.4（3 回同じ） |
| フレーム（µs） | 1.8（1.8〜1.9） | 1.6（3 回同じ） |

離しの分は 0.3 µs である。押しだけにした `prompt`（1.4 µs）と `dialog`（1.2 µs）の残りの 0.2 µs は、`dialog` の 3 回の幅（1.2〜1.5 µs）より小さく、この測り方では分けられない。

前の版のこの節は、行き先を「欄へ」と「ボタンへ」に分けていた。「ボタンへ」には、欄から出る Tab（作る）とボタンの間の Tab（作らない）が半分ずつ入る。偶数個の中央値は上の側を取るので、作る側の値（3.9 µs）が出ていた。そのため、分け方を「欄に出入りする」と「ボタンの間」に改めた。

### 1 字打つ

`Validate` 無しの 136 B は `TextField` の 1 打の道の分で、行 B9 の `plain_`（`Field` も検証も無い欄）の 136 B と同じである（`docs/benchmarks/b9-form.md`）。規則を持つ欄でも 136 B で、規則の呼び出しと誤りの道は割り当てを足さない。規則の返す "Short" はプログラムの持つ文字列である。

レイアウトは、規則がある時に 22.7 µs から 43.7 µs に延びる。1 回の layout で算法が走るノードを数えると（JIT の Release で数えた。数え方は下の「layout の算法の数え方」）、規則が無い時は 91、ある時は 185 だった。規則があると、1 打ごとに誤りの文の行が出たり消えたりして、ダイアログの高さが変わる。そのため、面とその中の列を背景から下まで置き直す。規則が無い時は欄の文字が変わるだけで、ダイアログの大きさは変わらない。

## 場面 `dialog`（前後）

`benchmarks/XylemUI.E2E/DialogCost.cs`（行 B7 の 1 本目の場面。`docs/benchmarks/b7-dialog.md`）。宣言のダイアログは `Primitive.Dialog` の面を、`ConfirmAsync` は見た目の無い `DialogPresenter` の面を通る。

| 項目 | 前 | 後 | 差 |
| --- | --- | --- | --- |
| 開く: 作る（µs） | 10.9（10.9〜12.1） | 11.3（11.3〜12.8） | 幅の内側 |
| 開く: レイアウト（µs） | 33.7（33.7〜38.4） | 38.7（38.7〜42.1） | +5.0。下の「面の flex」 |
| 開く: 描く（µs） | 3.7（3.7〜4.1） | 3.9（3.9〜4.2） | 幅の内側 |
| 開いて閉じる 1 回の割り当て（B） | 15,384 | 15,384 | 0 |
| 開いたままのフレーム（µs / B） | 0 / 0 | 0 / 0 | 0 |
| Tab のフレーム（µs / B） | 1.2 / 0 | 1.2 / 0（1.2〜1.3） | 0 |
| 開く・閉じる動きのフレーム（数 / B） | 13 / 0、13 / 0 | 13 / 0、13 / 0 | 0 |
| `ConfirmAsync` の呼び出し（B） | 10,008 | 11,064 | +1,056。下の「スクロールの箱」 |
| `ConfirmAsync` の 1 巡（B） | 16,712 | 17,768 | +1,056 |
| 宣言の形の 1 巡（B） | 15,384 | 15,384 | 0 |

### 面の flex

`Primitive.Dialog` の面（内容の箱）を縦の flex にした（設計の「実装の 5 つ目で書いた形」の (2)）。開くフレームの 1 回の layout で算法が走るノードは、前が 57、後が 69 で、12 増えた（上と同じ一時の数で、JIT の Release で数えた）。面が縦の flex になり、中身の列の大きさを flex の算法が求めてから置くためである。時間の差（+5.0 µs、15 %）は、走る数の差（+21 %）と同じ向きで、それより小さい。割り当ては変わらない。

### スクロールの箱

見た目の無い `DialogPresenter` は、本文と中身をスクロールの箱に入れる（設計の問い 4）。`ConfirmAsync` 1 回で増える 1,056 B は、その箱の分である。物の数は、`dialog --count awaited` の 1 巡で、前が 248.4 個（17,616 B）、後が 259.6 個（18,432 B）で、11.2 個増えた（数え方は下の「`PromptAsync` の割り当て」と同じ。大きさは JIT の値で、NativeAOT の表とは合わない）。増えた型は次のとおりである（1 巡に約 1 つの型は 1 つと書く）。

| 型 | 1 巡の差 | 何か |
| --- | --- | --- |
| `ScrollState`、`Signal<Vector2>` 2 つ、`Signal<Size>` | 各 +1、+2 | スクロールの箱の状態と、それが持つ signal |
| `Effect`、`ObserverEdge[]`、`SourceEdge[]` | 各約 +1 | 箱のフォーカスを上限に合わせる効果と、その辺 |
| `System.Action` | +3.2 | 箱の効果と、スクロールの箱の動作。呼び出し元までは分けていない |
| `NodeInput` | +1.35 | 箱のノードの入力の表 |
| `Func<LayoutStyle, LayoutStyle>`、`Element[]`、閉包 4 つ | 各 +1 | 箱の形と、本文と中身の列 |
| 閉包の番号の違い（`DisplayClass56_1` と `53_1` など） | ±6 | 同じ閉包の名前が変わっただけで、打ち消し合う |

## `PromptAsync` の割り当て

数は `dotnet-trace` で数えた。JIT の Release で `XylemUI.E2E.exe prompt --count <form> <n>` を走らせ、起動から実行時のキーワード `0x200000`（`GCSampledObjectAllocationHigh`）・`0x80000`（型）・`0x1000000`（型の名前）を有効にする。トレースの `GCSampledObjectAllocation` イベントの `ObjectCountForTypeSample` と `TotalSizeForTypeSample` を型ごとに足し、1,200 巡の走りと 200 巡の走りの差を 1,000 で割った（行 B7 の 1 本目と同じ数え方）。イベントは標本なので、数は見積もりで、1 巡に 1 つ作る型は 0.94 のように出る。大きさは JIT の値である。

| 形（同じ場面、同じ題と本文、Esc で取り消す） | 1 巡の物の数 | 1 巡の大きさ（B） |
| --- | --- | --- |
| `PromptAsync` | 398.6 | 26,335 |
| `ConfirmAsync` | 275.3 | 18,427 |
| 差 | 123.3 | 7,908 |
| About（signal で開き、Esc で閉じる） | 331.7 | 26,310 |

`PromptAsync` が `ConfirmAsync` に足す約 123 個は、ほとんどが欄の部品である。NativeAOT の 1 巡の差（8,240 B）も同じ物である。

| 型 | 1 巡の差 | 何か |
| --- | --- | --- |
| `System.Action` | +23.7 | 欄の効果と片付け、ハンドラの動作 |
| `PointerHandler`、`KeyHandler`、`FocusHandler`、`TextInputHandler` と、それぞれの表（`HandlerEntry[]` など） | +1〜+3.6 | `TextField` の押下・キー・フォーカス・文字の入力 |
| `TextEditor`、`TextFieldState`、`TextFieldOptions`、`List<TextEditor.UndoGroup>`、`LeafSelection`、`TextBuilder`、`DrawFunc` | 各 +1 | 1 行の欄の編集の状態、元に戻す履歴、選択、キャレットを描く関数 |
| `ActionHandler<TextAction>`、`ActionHandler<MenuActions.OpenContextMenu>` と、その表と閉包 | 各 +1 | 欄の編集の動作と、文脈メニューを開く動作 |
| `FieldEntry`、`FieldContext`、`Computed<FieldMessageKind>`、`Computed<FieldEntry.Shown>`、`AccessibilityRelations` | 各 +1 | 行 B9 の `Field`（ラベルの関係と知らせの道） |
| `Effect` +3.2、`SourceEdge[]` +3.5、`ObserverEdge[]` +2.8 | | 欄と `Field` の効果と、その辺 |
| `Signal<string>`、`Func<string, (bool, string)>`、`Task<string>`、`TaskCompletionSource<string>`、`DialogRequest<string>`、`DialogButton<string>[]`、`Shown<string>` | 各 +1 | `PromptAsync` の欄の文字、選ぶ関数、要求。`ConfirmAsync` の `bool` の同じ物（各 −1）と入れ替わる |
| 文字の部品（`Single[]` +2.3、`Char[]` +2.0、`String[]` +1.9） | | 欄の文字とラベルの整形 |

About の 1 巡の 331.7 個の多くは、6 つの文字（題、版、細則、Web サイト、2 つのボタンの名札）の整形と改行の結果（`LaidGlyph[]`・`LineBreakCache`・`ShapedTextCache` などが各約 6.5 個）と、ボタンと効果の `System.Action`（45.2 個）である。`AboutInfo`、`LicenseEntry`、`Uri` は場面が 1 度だけ作るので、1 巡の数に出ない。リンクの `TextLink[]` は 1 巡に 1 つである。ライセンスのダイアログは開かないので、この巡には入らない。

## 6. NativeAOT の実行ファイル

E2E は新しい場面 `prompt` を持つ。`PromptAsync` と About を使う sample は無いので、E2E の前後で測った（設計の問い 6）。発行の警告は前も後も 0 である。

| | 前 | 後 | 差 | ILC の map の差 |
| --- | --- | --- | --- | --- |
| `XylemUI.E2E.exe`（B） | 10,088,960 | 10,256,896 | +167,936 | +155,876 |

map の差を、節点の名前で分けた（`.dev/mapgroups.py` と同じ分け方。節点は最初に当たった組に入る）。

| 組 | 差（B） | 中身 |
| --- | --- | --- |
| `System.Uri` | +62,521 | `Uri` の解析・正規化と、`IdnMapping`（Punycode）。E2E は前に `Uri` を作っていなかった。場面が `AboutInfo.Website` に `Uri` を渡し、About の文字のリンク（`NodeTextWriter.Link(Uri)`）がそれを持つので、引き込まれた。`HyperlinkButton` か文字のリンクを使うアプリは、前から払っている |
| CoreLib | +32,083 | `Uri` が使う探索（`SearchValues`、`IndexOfAnyAsciiSearcher`、`LastIndexOfAny`）、`UriParser` の表の `Hashtable`、`StringBuilder`、`CompareInfo.Compare` など。前に無く、後に `Uri` と一緒に出た |
| 凍った物・メタデータ・スタックトレースの表 | +21,788 | 凍った物の区画 +11,800（文字列の定数と静的な表。`Uri` の解析の表と場面の文字）、埋め込みのメタデータ +6,486、メソッドの RVA から番号への表 +3,502。足したメソッドと型の数に比例する |
| 場面 `PromptCost` | +13,950 | 測定のコード。アプリには入らない |
| `PromptAsync` | +7,704 | `PromptAsync`、`PromptOptions`、`DialogHost` の選ぶ関数を受ける `Show<T>`・`Shown<T>` |
| About | +6,325 | `AboutDialog`、`AboutSurface`、`LicensesSurface`、`AboutInfo`、`LicenseEntry`（`ToString` を含む） |
| ボタンの並び | +5,582 | `DialogButtons<bool>` の、About とライセンスの並び（値の型 `bool` の具体化は前から有り、`string?` の具体化が増えた） |
| `DialogPresenter` | +979 | 見た目の無い presenter の `Scrolled` と `Shrinking` |
| 文言 | +597 | `aboutListTileTitle`（引数付き）、`viewLicensesButtonLabel`、`licensesPageTitle` |
| その他 | +4,347 | 型の表とディスパッチの表の伸び、`NodeTextWriterExtensions.Link`（+394）、`FieldValidation<string>` の作り手（+180）、ほかのラムダの番号の付け替え（例 `OpenMenu` の閉包 +607 は、前の番号の閉包が同じだけ減っている） |

実行ファイルの差（+167,936 B）と map の差（+155,876 B）の違い 12,060 B は、map の節点に出ない 2 つの節と、節の中の詰め物である（`dumpbin -headers` の節の表で比べた。行 B7 の 1 本目の記録と同じ比べ方）。

| 節 | 差（B） | 中身 |
| --- | --- | --- |
| `.text` | +112,640 | 機械語。map の `MethodCode` は +108,480 |
| `.rdata` | +36,352 | 型の表、GC の情報、メタデータなど |
| `.data` | +12,288 | 書ける表と静的な値。初期値の無い部分はファイルに無い（仮想の大きさは +13,088） |
| `.pdata` | +5,120 | 足したメソッドの巻き戻しの表。map の節点に無い |
| `.reloc` | +1,536 | 基底の再配置の表。map の節点に無い |
| `.rsrc` | 0 | |
| 計 | +167,936 | |

## layout の算法の数え方

上の 91・185 と、場面 `dialog` の 57・69 は、コミットしない一時の数で数えた。再現するには、`src/XylemUI.Core/Layout/LayoutEngine.cs` の `Compute` の頭で静的な `long` を 1 つ増やし、場面の `LayoutEngine.RunLayoutPass(_tree)` の前後でその差を標準エラーに書く（`PromptCost.TimeTyping` の 1 打目、`DialogCost.TimeOpen` の各回）。JIT の Release で、アナライザーを外して（`-p:RunAnalyzers=false`）ビルドして走らせる。数は機械の負荷で変わらず、走らせるたびに同じだった（`dialog` は 34 回とも同じ値）。

