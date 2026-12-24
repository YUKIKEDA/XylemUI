# B9 の 2 本目: 編集の通り道の費用

行 B9 の実装の 2 つ目（Issue #1151、設計 §13.1「文字の入力の組」の「実装の PR の分け方」の 2）。設計の「測ること」の 1（formatter の口の割り当て）、4（正規表現の大きさ）、7（不可分の範囲と飾りの口）を測った。あわせて、この PR が 1 打に足す段の時間も測った。足す段は、範囲をずらす段、飾りの口で文字を書く段、行の上下限で葉の高さを決める段である。さらに、欄を作る費用と文字の葉の大きさの変化を測り、選択の範囲の場面も main と比べた。

**2026-12-23 からの割り当ての数（Issue #1230）:** この記録の文字を打つ割り当ては、場面の入力の時計と窓の時計が別だった版で測った。今の場面は 1 つの時計を使い（`benchmarks/XylemUI.E2E/InputClock.cs`）、元に戻す時のグループは編集ごとに別になる。同じコードの前後を 2 回ずつ動かすと（NativeAOT）、1 打の割り当ては、8 つの形のどれも 2,128 B から 2,144 B に変わった。形の間に差が無いことは変わらない。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene text-edit -Runs 1 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene input -Runs 1 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene resize-text -Runs 1 -Out <file.jsonl>
```

`scene-runs.ps1` は論理プロセッサ 2 に固定し、優先度を高にして走らせる。どの回も `gate-exclusive.sh` の下で走らせた。main と枝は 1 回ずつ交互に 3 回ずつ走らせた。機械は 13th Gen Intel Core i5-13400F で、どちらも NativeAOT の Release で発行し、警告は 0 だった。

- main: `f6af1ea1`（この枝の分かれ目）。`text-edit` の場面は main に無いので、枝の `TextEditCost.cs` から main で作れる形（`plain_end_`・`plain_start_`・`grow_end_`）だけを残した写しを足して発行した。段ごとのバイト数を数える行は、枝と同じである。
- 枝: 1 打の表の値は `0b922c9c` の発行で測った。レビューの後のコードでも測り直した（下の「レビューの後の測り直し」と「実行ファイルの大きさ」）。

表の値は 3 回の最良で、µs は各回の中央値である。どの場面も窓を開かない。

## 場面 `text-edit`

`benchmarks/XylemUI.E2E/TextEditCost.cs`。`TextFieldCost` と同じ欄（複数行、Windows のフォントで 14 px の英文 1,000 字、約 17 行、フォーカスあり）を窓なしで置く。1 回の測定は、1 字を打つこと、その layout、フレームの残りまでである。20 回を捨てた後の 400 回を測る。測らない Backspace でその字を消し、字が入って消えたことを毎回確かめる。範囲のある形では、範囲がずれたことも確かめる。

| 形 | 欄 | 打つ所 |
| --- | --- | --- |
| `plain_end_` | formatter なし（`TextFieldCost` の `text_field_type_1000_chars` と同じ） | 末尾 |
| `identity_end_` | `after` をそのまま返す formatter が 1 つ | 末尾 |
| `plain_start_` | formatter なし | 先頭 |
| `ranges_start_` | `TextEditing` に、100 字ごとの単語の不可分の範囲を 10 個持つ。1 打で 10 個がずれる | 先頭 |
| `decorated_start_` | `ranges_start_` に、何も書かない飾りの口を付けた | 先頭 |
| `mentions_start_` | `ranges_start_` に、10 個の範囲に色を付ける飾りの口を付けた（メンションの欄の形） | 先頭 |
| `grow_end_` | 高さを指定しない（行の数だけ高くなる） | 末尾 |
| `lines_end_` | 高さを指定せず、`MinLines = 2`・`MaxLines = 10` | 末尾 |

`*_bytes` は 1 回の割り当ての中央値である。`*_input_bytes`・`*_layout_bytes` は、配送と layout の段のそれぞれの中央値である。

## 1 打の割り当て（「測ること」の 1 と 7）

| 形 | main | 枝 | 配送の段 | layout の段 |
| --- | ---: | ---: | ---: | ---: |
| `plain_end_` | 2,128 B | 2,128 B | 2,128 B | 0 |
| `identity_end_` | — | 2,128 B | 2,128 B | 0 |
| `plain_start_` | 2,128 B | 2,128 B | 2,128 B | 0 |
| `ranges_start_` | — | 2,128 B | 2,128 B | 0 |
| `decorated_start_` | — | 2,128 B | 2,128 B | 0 |
| `mentions_start_` | — | 2,128 B | 2,128 B | 0 |
| `grow_end_` | 2,128 B | 2,128 B | 2,128 B | 0 |
| `lines_end_` | — | 2,128 B | 2,128 B | 0 |

3 回とも、すべての形で同じバイト数だった。formatter の口（`identity_end_`）、範囲 10 個をずらすこと（`ranges_start_`）、飾りの口（`decorated_start_`・`mentions_start_`）、行の上下限（`lines_end_`）は、1 打に割り当てを足さない（「測ること」の 1 と 7 は合格）。2,128 B のうち 2,024 B は、1 打で作る 1,001 字の新しい文字列である。残りの 104 B は、設計の PR #1212 で測った時から main にある分で、両側で同じである。

**直したこと:** 最初の測定（`f572cd34`）では、枝の 1 打は 2,184 B で、main より 56 B 多かった（3 回とも）。原因は取り消しの記録の 2 か所で、次のように直した（`099fda61`）。直した後は、上の表のとおり main と同じになった。
- 記録の 1 件（構造体 `Edit`）に、外した範囲と足した範囲の参照を 2 つ足していた。1 打ごとに作る記録の配列が、その分大きくなっていた。今は、範囲を消した文字と入れた文字に持たせる（`UndoText`）。範囲が無い時は文字列だけを持つので、1 件の大きさは main と同じである。
- 打った文字を、新しい文字から `Substring` で写していた（1 字で 24 B）。今は、formatter が変えなかった時は、打った文字列をそのまま持つ。

## 1 打の時間

| 形 | 計 main | 計 枝 | 配送 main | 配送 枝 | layout main | layout 枝 | 描く main | 描く 枝 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `plain_end_` | 137.2 | 137.9 | 0.6 | 0.7 | 92.7 | 93.5 | 43.4 | 43.2 |
| `identity_end_` | — | 138.2 | — | 0.7 | — | 93.3 | — | 43.9 |
| `plain_start_` | 126.7 | 126.9 | 0.7 | 0.7 | 84.8 | 85.7 | 39.8 | 39.6 |
| `ranges_start_` | — | 125.5 | — | 0.8 | — | 85.3 | — | 39.3 |
| `decorated_start_` | — | 123.9 | — | 0.9 | — | 83.4 | — | 38.6 |
| `mentions_start_` | — | 138.4 | — | 3.4 | — | 84.0 | — | 49.7 |
| `grow_end_` | 136.4 | 124.8 | 0.6 | 0.6 | 92.3 | 84.6 | 43.1 | 39.3 |
| `lines_end_` | — | 128.7 | — | 0.6 | — | 88.2 | — | 39.6 |

（µs、3 回の最良）

**走りの 2 つの状態:** 同じ形でも、計が約 137 µs の回と約 126 µs の回がある。どちらの側にも出る（main の `plain_start_` は 138.3・137.5・126.7、枝の `grow_end_` は 138.2・126.0・124.8）。速い回は layout と描く段がそろって約 8% 短い。形の間で比べる時は、同じ状態の回どうしで比べた。

**配送:** formatter なしの欄は、末尾でも先頭でも main と同じである（0.6〜0.7 µs）。
- 最初の測定（`099fda61`）では、先頭で打つ配送が main 0.6〜0.7 µs に対して枝 1.2 µs だった（3 回とも）。編集の後の文字と前の文字の違う所を、formatter が値を変えなかった時も、編集の前後の 1,000 字を 1 字ずつ比べて求めていた。作り方から、違う所は編集した所と同じである。そこで、formatter が変えなかった編集はその所をそのまま使い、比べるのは formatter が値を変えた時だけにした（`0b922c9c`）。
- `ranges_start_` は +0.1 µs で、10 個の範囲をずらし、`AtomicRanges` のシグナルに知らせる分である。
- `decorated_start_` はさらに +0.1 µs で、飾りの口を呼び、位置を写す分である。
- `mentions_start_` は 3.4 µs（3 回で 3.4〜4.0）で、`decorated_start_` より 2.5 µs 長い。10 個の色が文字を 20 の区切りに分け、それぞれを `OpenSpan`・`CloseSpan` で書く。そこから葉の色の並び（`TextRanges`）を作り直す分である。この時間が配送の段に出るのは、欄の文字が `Text(TextBuilder)` の葉で、その書き手が値を書いた直後の Effect の中で走るからである（`src/XylemUI.Core/Elements/Elements.cs` 137〜160 行目）。設計の「1 つの編集の順」の 5 の文言も、この事実に合わせて直した（問い 11）。

**描く:** `mentions_start_` の描く段は 49.7〜55.8 µs で、色の無い `ranges_start_`（39.3〜40.2 µs）より 10〜15 µs 長い。これは、色の付いた文字の既存の描き方の費用で、この PR が足したものではない。色の区切りを持つ葉は、行ごとに背景・字形・飾りの線の 3 回、区切りの切れ目を探しながら字形を歩く（`src/XylemUI.Core/Rendering/WindowFrames.Text.cs` の `Pieces`）。色の無い葉は、行ごとに 1 回で描く。同じことは、色の区切りが 1 つの IME の変換中の文字にも出る。下の表は、同じ実行ファイル（3 回目の測定、`099fda61`）の `input` の場面の値である。

| 1,000 字の欄 | 描く（µs） |
| --- | ---: |
| 打つ（`text_field_type_1000_chars`、色なし） | 39.1〜40.4 |
| 変換中の文字を書き換える（`text_field_compose_update`、変換中の文字の区切りの色 1 つ） | 47.1〜48.9 |

色が 1 つでも約 8 µs 長く、10 個では 10〜15 µs 長い。字形を歩く 3 回の分は、色の数によらず出る。色の数で増えるのは、区切りの切れ目の分だけである。

**layout:** `lines_end_` の layout は 88.2 µs で、同じ状態の回の `grow_end_`（84.6 µs）より 3.6 µs 長い。行の上下限を持つ葉は、文字を整形するたびに、スタイルのフォント（空白が使うフォント）を引いて 1 行の高さ（`ShapedTextCache.FillStyleLine`）を取る。その分である。上下限の無い葉（`MinLines = 0`）はこれをしない。既定の `MinLines = 1`・`MaxLines = null` の欄は上下限を掛けない（問い 9）ので、既定の欄の layout は変わらない（`plain_end_`・`grow_end_` は main と同じ幅）。

## 欄の高さ

| 形 | 高さ（px） | 読み方 |
| --- | ---: | --- |
| `grow_end_` | 316.5586 | 17 行 × 1 行 18.6211。main も同じ値 |
| `lines_end_` | 186.2109 | 10 行 × 18.6211。`MaxLines = 10` で止まり、残りの 7 行は葉の外にあふれ、欄がそこまでスクロールする |

どちらの値も、測った 400 回の間に変わらなかった（`Height` は最後のフレームの葉の高さ）。

## レビューの後の測り直し

レビュー（[#1272 の 10:51Z](https://github.com/YUKIKEDA/XylemUI/pull/1272)）の後、コードを 2 か所直した。1 つは、選択の上の編集を整形が戻した時に拒む直しで、整形が値を変えた編集だけが通る。もう 1 つは、Ghost と、アプリが決めた選択の直しで、どちらも 1 打の道を通らない。直した後の `a1742228` を発行し、`text-edit` を 3 回測り直した。

- 割り当ては、8 つの形とも 3 回とも 2,128 B で、上の表と同じだった。
- 配送の段は 3 回の最良で、`plain_end_` 0.6、`identity_end_` 0.7、`plain_start_` 0.7、`ranges_start_` 0.8、`decorated_start_` 0.9、`mentions_start_` 3.6、`grow_end_` 0.6、`lines_end_` 0.6 µs だった。上の表と同じか、0.2 µs 以内である。整形が変えない打鍵は、新しい比べる処理を通らない。
- 計の最良は、`mentions_start_` を除く 7 つの形（`plain_end_`・`identity_end_`・`plain_start_`・`ranges_start_`・`decorated_start_`・`grow_end_`・`lines_end_`）で 125.7〜128.1 µs だった。上の表で速い状態だった 5 つの形（`plain_start_`・`ranges_start_`・`decorated_start_`・`grow_end_`・`lines_end_`）の 123.9〜128.7 µs の幅の中にある。上の表で遅い状態だった `plain_end_`（137.9 µs）と `identity_end_`（138.2 µs）も、この測り直しでは同じ幅に入った。
- `mentions_start_` の計の最良は 140.6 µs で、上の表の 138.4 µs より 2.2 µs 長い。段ごとの最良では、配送 3.6（表 3.4）、layout 85.6（表 84.0）、描く 50.2（表 49.7）で、差の大半は layout の +1.6 µs である。
  - `0b922c9c` と `a1742228` の間で、layout と描く段のコード（`XylemUI.Core` の layout と文字、`XylemUI.Text`、`XylemUI.Rendering.D3D11`）は変わっていない（`git diff --stat` で確かめた。`XylemUI.Core` で変わったのは a11y の木と日付の整形だけ）。
  - layout の同じコードを通る、変わっていない形の layout の最良も、2 つの測定の間で動いた: `decorated_start_` は 83.4 → 85.4 µs（+2.0）、`plain_start_` は 85.7 → 85.0 µs（−0.7）。`mentions_start_` の +1.6 µs は、この −0.7〜+2.0 µs の幅の中にある。
  - 配送の +0.2 µs は、上の表の 3 回の幅（3.4〜4.0 µs）の中にある。
  - 2 つの測定の実行ファイルは、間に main の取り込み（日付の欄など、124 ファイル）があって違う。測定の間の layout の幅の原因はここまでで、命令の配置とは言わない（`.cursor/rules/bench.mdc`）。

## 実行ファイルの大きさ

`XylemUI.E2E.exe` を、この枝の分かれ目の main（`dba7c1ce`）と枝（`a1742228`）で、ILC の map（`-p:IlcGenerateMapFile=true`）を付けて発行した。main は 10,152,960 B、枝は 10,199,552 B で、差は +46,592 B である。

PE の節ごとの差（ファイル上の大きさ）:

| 節 | main | 枝 | 差 | 中身 |
| --- | ---: | ---: | ---: | --- |
| `.text` | 5,966,336 | 5,994,496 | +28,160 | 機械語 +26,824、関数の 16 B 境界の詰め物 +1,016、小さな補助の関数（`ReadyToRunHelper` +125、`UnboxingStub` +90）、残りの 105 B は節の 512 B 境界 |
| `.rdata` | 3,179,520 | 3,192,832 | +13,312 | 型の表（`ConstructedEEType` +3,928）、GC の情報 +3,796、凍結した文字列と配列 +2,448、メタデータ +2,103、スタックトレースの対応 +1,024 など |
| `.data` | 531,968 | 534,528 | +2,560 | 書き込める表と静的フィールド |
| `.pdata` | 324,608 | 326,656 | +2,048 | 関数の巻き戻しの項目（12 B）が 134 個増えた分（中身は +1,608 B）。関数は 125 個増え、例外を処理する部分は項目を別に持つ。リンカが作り、map には出ない |
| `.reloc` | 147,968 | 148,480 | +512 | 再配置の表（中身は +528 B。リンカが作る） |

`.rdata` と `.data` の差の計 +15,872 B と、そこに入る map の項目の計 +14,984 B（map の差 +42,023 B から `.text` の 27,039 B を引いた値）の差 888 B は、項目ごとの 8 B 境界と節ごとの 512 B 境界の詰め物である。

map の差を持ち主ごとに分けた（+42,023 B）:

| 持ち主 | 差 | 主なもの |
| --- | ---: | --- |
| `XylemUI.Primitives` の型 | +18,599 | `TextField` の状態 +6,900、`TextEditor` +3,346（`Ranged` +527、`UndoText` +120 などを除く）、`TextDecorations` +1,399、`TextFormatter` +1,339、`TextFieldOptions` +958、`TextFormatters` +763、`TextDecorator` +679、`EditSpan` +455、`TextEditing` +353、`AtomicRange` +329、`AtomicClipboard` +328、`TextEdit` +320 |
| E2E の場面（`TextEditCost`） | +10,534 | 測るための場面で、アプリには入らない。main には無い |
| `AtomicRange` などを型引数にした BCL の型 | +2,922 | `List<AtomicRange>` +1,012、`Action<TextSelection, string, object?>`（`InsertAtomic` の口）+902、`ReadOnlyCollection<AtomicRange>` +379 など |
| ランタイムの表 | +7,617 | 凍結したオブジェクト +2,448、メタデータ +2,103、スタックトレースの対応 +1,024 など |
| `XylemUI.Core` の型 | +1,308 | `LayoutEngine` +789（`MinLines`・`MaxLines` の高さ）、`UiTree` +254、`TextLeaf` +47 |
| そのほかの BCL | +1,043 | `Array` +191、`String` +112 など |

アプリに入るのは、E2E の場面の 10,534 B を除いた約 36 KB である。持ち主は、map の XML の各項目の `Name` の、最初の `__` より前の部分（アセンブリ・名前空間・型）で、`Length` を集めた。

## 正規表現（「測ること」の 4）

`samples/Todo` の欄に、数字だけを通す formatter を 4 通りで付けて、NativeAOT（Release、win-x64）で発行した。警告はどれも 0 だった。次の表は `0b922c9c` で測った値で、問い 10 はこの値で問うた。

| formatter | `Todo.exe`（B） | なしとの差 |
| --- | ---: | ---: |
| なし | 6,276,096 | — |
| `TextFormatters.Allow(static r => r.Value is >= '0' and <= '9')` | 6,280,704 | +4,608 |
| `Allow` の述語の中で、実行時の `new Regex("[0-9]")` の `IsMatch` | 6,673,920 | +397,824 |
| 同じ正規表現を `[GeneratedRegex("[0-9]")]` で作る | 6,291,968 | +15,872 |

実行時の正規表現は、述語より 393,216 B 大きい。ソース生成の正規表現は、述語より 11,264 B 大きいだけだった。この値を持って問い直し、オーナーは正規表現の多重定義を足さないと決めた（実装の 2 つ目の問い 10）。`TextFormatters.Allow` の XML の文書に、述語の中でソース生成の正規表現を呼ぶ例を載せた。

### 差の持ち主（ILC の map）

レビューの後、同じ 4 通りを `a1742228` で、`-p:IlcGenerateMapFile=true` を付けて発行し直した（解析器は止めた。生成するコードは変わらない）。大きさは次のとおりで、上の表とは数 KB 違う。間の main の取り込みで、`Todo.exe` の残りが変わったためである。

| formatter | `Todo.exe`（B） | なしとの差 | 述語との差 |
| --- | ---: | ---: | ---: |
| なし | 6,277,120 | — | — |
| 述語 | 6,281,216 | +4,096 | — |
| 実行時の `new Regex` | 6,673,408 | +396,288 | +392,192 |
| `[GeneratedRegex]` | 6,291,456 | +14,336 | +10,240 |

**実行時の `new Regex`（述語との差 +392,192 B）。** 節ごとの差は、`.text` +228,352、`.rdata` +125,440、`.data` +24,576、`.pdata` +8,704、`.reloc` +5,120 である。map の差は +368,042 B で、持ち主ごとに分けると次のとおりである。

| 持ち主 | 差 | 主なもの |
| --- | ---: | --- |
| `System.Text.RegularExpressions` | +136,312 | 構文木 `RegexNode` +21,903、文字の組 `RegexCharClass` +21,002、解析器 `RegexParser` +16,489、前置きの解析 `RegexPrefixAnalyzer` +14,491、解釈器 `RegexInterpreter` +11,392、探し方の選び `RegexFindOptimizations` +9,085、命令列を書く `RegexWriter` +7,310。ほかに、このアセンブリの定数の表（RVA のデータ）+26,265（最大の 1 つが 20,480 B） |
| CoreLib の文字列の探し方（`SearchValues` と span の補助） | +124,395 | `AsciiStringSearchValuesTeddyBase` の 2 つの具体化 +24,725・+23,257、`StringSearchValues` +14,702、`IndexOfAnyAsciiSearcher` +6,838、`SpanHelpers` +4,717、`AhoCorasick` +3,707 など |
| ランタイムの表 | +59,575 | 凍結したオブジェクト +23,904、メタデータ +14,192、スタックトレースの対応 +5,467 など |
| そのほかの BCL | +39,436 | `Hashtable` +2,834、`Dictionary<char, …>` +2,093、`ArraySortHelper` の具体化など |
| 正規表現の型を型引数にした BCL の型 | +8,037 | `ArraySortHelper<RegexFindOptimizations.FixedDistanceSet>` +2,848 など |
| `Todo` | +287 | 述語と静的フィールド |

実行時の正規表現は、パターンを解析して（`RegexParser`・`RegexNode`・`RegexCharClass`）命令列にし（`RegexWriter`）、それを解釈して（`RegexInterpreter`）走らせる。これらの型が、文字の判定 1 つにも全部入る。さらに、探し方の選び（`RegexFindOptimizations`）が CoreLib の文字列の探し方（`SearchValues<string>` の Teddy と Aho-Corasick）を引き込み、その分が全体の約 3 分の 1 になる。NonBacktracking の型（`Symbolic`）は入っていなかった。

**`[GeneratedRegex]`（述語との差 +10,240 B）。** 節ごとの差は、`.text` +4,096、`.rdata` +5,120、`.data` +1,024 である。map の差は +9,244 B だった。
- `System.Text.RegularExpressions` +4,444: `Match` +1,459、`Regex` +1,123、`RegexRunner` +974、`Group`・`Capture`・`MatchSparse` など。どれも、生成したコードが乗る基の型である。
- ランタイムの表 +3,308
- `Todo` の中の生成したコード（`System.Text.RegularExpressions.Generated`）+732
- `Todo` +192
- そのほかの BCL +568

解析器・解釈器・`SearchValues<string>` は入っていない。パターンはビルドの時に C# になるので、実行時に解析しないためである。

## 欄を作る費用

`input` の場面の `text_field_create`（1 行の欄 100 個を作り、1 つあたりの中央値）。

| | main | 枝 |
| --- | ---: | ---: |
| 割り当て（B） | 5,968 | 6,056 |

3 回の測定のすべての回で、同じバイト数だった。差の 88 B の内訳は次のとおりで、作るたびのバイト数を JIT の使い捨てのテストで数えた（`GC.GetAllocatedBytesForCurrentThread` で、作る前と後の差）。

| 物 | main | 枝 | 差 | 増えたもの |
| --- | ---: | ---: | ---: | --- |
| `TextFieldOptions`（欄が引数なしで作る既定の値） | 88 | 128 | +40 | `MinLines`・`MaxLines`・`Leading`・`Trailing`・`Formatters`・`Decorate` |
| `TextEditor` | 136 | 168 | +32 | `Formatters`・`MaxLength` の formatter・`Ranges`・`RangesChanged` の参照 4 つ |
| 文字の葉（`TextLeaf`） | | | +8 | `MinLines`・`MaxLines`（下の節） |
| 欄の状態（`TextFieldState`） | | | +8 | `_decorations` の参照 |

**許す理由（実装の 2 つ目の問い 12 でオーナーが決定、[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7649045593)）:** 設計の「測ること」には、欄を作る割り当てと葉の大きさの合格の値が無い。増えるのは欄を作る時だけで、フレームの道（1 打）の割り当てと時間は変わらない。増える量は 1 つの物の +1.5%（欄）と +0.2%（葉 1 つの約 4,049 B に対して）である。`TextEditor` の参照 4 つを 1 つの物にまとめる形（欄を作る時に +64 B）と、行の上下限を `UiTree` の横の表に置く形（葉は +0 B だが、すべての葉が layout のたびに表を引く）は選ばなかった。

文字の葉の +8 B は、main に `TextLeaf` の int 2 つだけを足した発行（3 回目の測定の「葉」）でも、作る割り当てが 5,968 → 5,976 B になったことで確かめた。作る時間は、3 回目の測定で main 3.33 µs、枝 3.30 µs だった。これはフレームの道ではない。1 打の割り当てと時間は、上の表のとおり変わらない。

## 文字の葉の大きさ

文字の葉は、行の上下限の int 2 つで 1 つあたり 8 B 大きくなった。`TextLeafTests.FirstMeasurement_AllocatesNoMoreThanTheFormula` の上限にも、この 8 B を足した。2 つを ushort（合わせて 4 B）に詰める写しも試した。割り当ては同じ 1,632 B で、葉の中に 4 B の隙間は無かった。

`resize-text`（文字の葉 10,000、4 回目の測定）:

| 値 | main | 枝 |
| --- | ---: | ---: |
| `heap_plain_bytes` | 19,691,304 | 19,691,304 |
| `heap_wrapped_bytes` | 40,490,712〜40,508,688 | 40,570,256〜40,588,688 |
| `heap_one_line_bytes` | 36,085,968〜36,103,008 | 36,165,752〜36,183,008 |
| `resize_wrapped_hit_ms_p50` | 1.91 | 1.72 |
| `resize_wrapped_miss_ms_p50` | 10.55 | 9.86 |
| `resize_one_line_hit_ms_p50` | 0.518 | 0.530 |

ヒープの差は、どちらも約 80,000 B（10,000 葉 × 8 B）である。`GC.GetTotalMemory` の値は、同じ側の 3 回の間で 17,040〜18,432 B 揺れる（例: main の `heap_wrapped_bytes` は 40,490,712 が 2 回、40,508,688 が 1 回）。各側の最も多い値どうしの差は、wrapped が 79,544 B、one_line が 79,784 B である。`heap_plain_bytes` は文字の葉を持たない木なので、変わらない。3 つの時間は main の 3 回の幅と重なる（miss は枝のほうが短い）。

## 選択の範囲の場面（`input`）

この PR は選択の範囲（`SelectionArea`）の道を変えない。ただ、文字の葉が 8 B 大きくなるので、葉 1,000 と 50 の場面を main と比べた。前に書いた 1 回目と 2 回目（枝 `aa6fb1b2`・`f572cd34`）の「枝の最良が main より 6〜9% 長い」は、その実行ファイルが残っておらず原因をたどれないので、取り下げた。

レビューの後のコード（`a1742228`）と main（`dba7c1ce`）を、交互に 6 回ずつ走らせた。どの回も `gate-exclusive.sh` の下だが、ほかのプロセスが CPU を使った回が多かった。`scene-runs.ps1` が記録した、走っている間に CPU を一番使った 2 つのプロセスも載せる。描く段の中央値（µs）:

| 回 | 側 | 走っている間のほかのプロセス（CPU 秒） | `frame_1000` | `select_all_1000` | `drag_50` | `drag_gap_50` |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| 1 | main | VBCSCompiler 33.6、Taskmgr 2.7 | 494.2 | 472.2 | 400.9 | 372.8 |
| 1 | 枝 | VBCSCompiler 7.1、dotnet 4.4 | 622.8 | 515.7 | 406.6 | 401.2 |
| 2 | main | Taskmgr 2.9、ほか 1.1 | 488.4 | 495.4 | 364.3 | 365.5 |
| 2 | 枝 | Taskmgr 2.8、ほか 1.3 | 445.2 | 452.3 | 394.5 | 362.9 |
| 3 | main | Taskmgr 2.9、ほか 1.6 | 499.3 | 498.9 | 403.7 | 402.8 |
| 3 | 枝 | Taskmgr 3.1、ほか 1.4 | 476.3 | 505.4 | 364.2 | 365.1 |
| 4 | main | Taskmgr 11.6、VBCSCompiler 9.2 | 666.0 | 511.3 | 572.9 | 577.5 |
| 4 | 枝 | ほか 13.5、Taskmgr 10.1 | 494.3 | 504.9 | 398.0 | 480.7 |
| 5 | main | VBCSCompiler 20.2、ほか 19.4 | 687.1 | 542.6 | 435.7 | 409.7 |
| 5 | 枝 | VBCSCompiler 42.2、ほか 19.5 | 514.8 | 495.9 | 399.6 | 392.9 |
| 6 | main | explorer 12.0、Taskmgr 7.5 | 523.9 | 611.6 | 566.3 | 481.2 |
| 6 | 枝 | Taskmgr 6.2、ほか 4.7 | 461.3 | 491.9 | 370.8 | 401.2 |

（「ほか」は XylemUI・OS・ビルドのどれでもないプロセスで、`scene-runs.ps1` は名前を書かない。）

- ほかのプロセスの負荷は時間を延ばすことしかしないので、各側の最良どうしを比べる。6 回の最良は、`frame_1000` が main 488.4・枝 445.2、`select_all_1000` が main 472.2・枝 452.3、`drag_50` が main 364.3・枝 364.2、`drag_gap_50` が main 365.5・枝 362.9 である。4 つとも枝の最良は main の最良以下で、文字の葉が 8 B 大きいことによる延びは、この測りでは見えなかった。同じ側の値は回ごとに大きく動く（枝の `drag_50` は 6 回で 364.2〜406.6 µs）ので、その幅より小さい延びは分けられない。
- 枝の最良が短い 2 つ（`frame_1000` の −8.8%、`select_all_1000` の −4.2%）を、枝が速いとは言わない。原因を示せないためである。
- ほかのプロセスがほぼ走っていない 2 回目と 3 回目どうしでも、同じ実行ファイルの値は回ごとに動く（枝の `frame_1000` は 445.2 と 476.3、`drag_50` は 394.5 と 364.2 で、向きが逆）。この揺れの原因は分かっていないので、揺れの大きさを結論には使わない。

## 測るものと測らないもの

- 測るもの: 1 打の割り当てと段ごとの時間（formatter、範囲、飾りの口、行の上下限）、欄の高さ、正規表現の大きさ、欄を作る割り当て、文字の葉の大きさ、選択の範囲の場面
- 測らないもの: `Leading`・`Trailing` の付いた欄の 1 打。外の行（`Row`）と付属物を足すだけで、1 打の道は変わらない。外の行は、作る時に 1 度だけ作る。IME の確定を formatter が変えた時に入力メソッドへ伝え直すこと（問い 8）も測らない。これは確定ごとに 1 回の道で、`text_field_compose_commit` の場面には formatter が無い
