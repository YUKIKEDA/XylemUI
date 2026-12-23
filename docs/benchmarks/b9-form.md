# B9 の 1 本目: フォームの枠の費用

行 B9 の実装の 1 つ目（Issue #1151、PR #1231、設計 §13.1「文字の入力の組」の「実装の PR の分け方」の 1）。設計の「測ること」の 2（フォームの枠の費用）を測った。100 個の `Field` と `FieldValidation` を持つ `Form` の組み立ての時間と割り当て、1 打で検証し直す欄の 1 打の割り当て（規則の返す文字のほかは 0）、`FormState.Validate()` 1 回の時間である。PR のレビュー（B1）で、a11y の木がある時の a11y の段も測った。

**2026-12-23 からの割り当ての数（Issue #1230）:** この記録の 1 打の割り当ては、場面の入力の時計と窓の時計が別だった版で測った。2 つの編集が元に戻す時の 1 つのグループに入るかどうかが、PC が起動してからの時間で変わった。今の場面は 1 つの時計を使い（`benchmarks/XylemUI.E2E/InputClock.cs`）、どの編集も 1 つのグループになる。打つ側は 1 打 16 B 多く、undo のリストが伸びる時の割り当ても別の打鍵に当たるので、下の表とそのまま比べない。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'form --accesskit' -Runs 3 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'form --a11y-tree' -Runs 3 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene form -Runs 3 -Out <file.jsonl>
```

`scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にして、`gate-exclusive.sh` の下で 3 つの形を 3 回ずつ走らせた。機械は 13th Gen Intel Core i5-13400F で、この枝の `9ae3d284` を NativeAOT の Release で発行した（警告 0、`XylemUI.E2E.exe` は 10,023,424 バイト。`--accesskit` の道が AccessKit の窓の型を残すので、前の発行より大きい）。表の値は 3 回の最良で、µs は各回の中央値である。`form` は窓を開かない。`--accesskit` は窓を 1 つ作るが表示せず（`Win32Window` を作るだけで、`Show`（`ShowWindow`）を呼ばない。`A11yCost` の `--accesskit` と同じ）、画面には何も出ない。

`form` はこの PR で入る場面で、前の側が無い。比べる値は、同じ走りの中の、フォームの枠を使わない行である。

## 場面 `form`

`benchmarks/XylemUI.E2E/FormCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite、キャレットの点滅なし）に、100 行の列を置く。

- `form_`: 各行は `Field(Text("Field N"), () => TextField(value).Width(300), new FieldOptions { Validation = new FieldValidation<string>(value, rule) })` で、列は `Form` の中にある。規則は 3 文字未満で "Short"（プログラムが持つ文字列で、規則は割り当てない）を返す。値はどれも "ab" から始まる
- `plain_`: 各行は `Column(Text("Field N"), TextField(value).Width(300))`。`Field`・検証・`Form` は無い
- `plain_short_`: `plain_` の各行に `Text("Short")` を足した。`form_` は始める時に `FormState.Validate()` を 1 回呼び、100 欄すべてが "Short" を見せるので、木の文字の量はこれと同じになる（始めた後のフレームの字形は、どちらも 1,390、描く命令は 501。JIT の写しで `WindowFrames.List` から数えた）
- `plain_toggle_`: `plain_short_` と同じで、1 行目の文字だけを、欄の文字が 3 文字未満なら "Short"、3 文字からは空にする（`Text(() => …)`）。`form_` の 1 行目の知らせと同じように変わる文字で、`Field` も検証も無い。組み立ては測らない

## 組み立て

| 項目 | `plain_` | `plain_short_` | `form_` |
| --- | ---: | ---: | ---: |
| 100 行を作る（µs） | 416.5 | 422.6 | 504.0 |
| 100 行を作る（B） | 625,040 | 651,440 | 925,048 |
| 100 行を外して Scope を破棄する（µs） | 79.7 | 79.0 | 117.0 |
| 外す時の割り当て（B） | 0 | 0 | 0 |

`form_` と `plain_` の差 300,008 B を、場面の `split_` で、組み立ての各段の間のバイト数を数えて分けた（`Make` と `MakeRows` の写しに数える行を足したもの。3 回とも同じバイト数）。写しの組み立て全体は `form_` が 925,056 B、`plain_` が 625,048 B で、本来の組み立てより 8 B 多い。その 8 B は、表の「残り」に入る。

| 段 | `plain_` | `form_` | 差 |
| --- | ---: | ---: | ---: |
| `FormState` を作る | 0 | 200 | +200 |
| `Form` の中身の関数と `Form` の文脈（`Provide` の Scope はマネージドの割り当て 0） | 0 | 48 | +48 |
| 行ごとの `control` の関数（デリゲート 1 行 48 B） | 0 | 4,800 | +4,800 |
| 行ごとのつかんだ変数のクラス（ループの本体の頭で作られる。両方にある） | 4,800 | 4,800 | 0 |
| `FieldValidation<string>` | 0 | 12,000 | +12,000 |
| `FieldOptions` | 0 | 8,000 | +8,000 |
| ラベルの文字の葉 | 26,400 | 26,400 | 0 |
| TextField | 582,400 | 582,400 | 0 |
| `Field`（中の TextField を除く） | 0 | 283,760 | +283,760 |
| `plain_` の行の `Column` | 8,800 | 0 | −8,800 |
| 行の配列・列・`Scope.Create` の関数・残り | 2,648 | 2,648 | 0 |

差の合計は 300,008 B で、`form_build_bytes` と `plain_build_bytes` の差に一致する。`Field` の段（1 欄 2,837.6 B）は、場面の `parts_` で次のように分かる（箱を包む `Field` を 100 個作り、箱 100 個を引いたもの。3 回とも同じ）。

| 部分 | B（100 個） | 読み方 |
| --- | ---: | --- |
| 検証ありの `Field`（ラベル無し） | 285,360 | `FieldOptions` 8,000 B を含む |
| 同じ、`Form` の外 | 274,400 | 差 10,960 B（1 欄 109.6 B）が、`FormState` への登録（`List` の伸びと、破棄で外す `OnCleanup`）の分 |
| 同じ、検証なし | 115,760 | 知らせの文字の葉とその Effect、値を見る Effect、FocusOut の受け手、error-message の関係が無い |
| 箱をラベルにした検証ありの `Field`（ラベルの箱 100 個も引く） | 288,560 | ラベル無しとの差 3,200 B（1 欄 32 B）が、labelled-by の関係と縦の箱の 3 つ目の子の分 |
| TextField を包み、箱をラベルにした `Field`（箱と TextField を引く） | 287,760 | `control` の関数（TextField の値をつかむクロージャ）を含む |

## 1 打

1 行目の欄にフォーカスを置き、キャレットを末尾に置く。`form_` では `FormState.Validate()` の後なので、1 行目の検証は値が変わるたびに走り直す（「いつ見せるか」の既定）。各値は、入力の配送とそれが求めるフレームの時間を、配送・layout・a11y の段（a11y の木がある時）・フレームの残り（描く段）に分けて測った。20 回を捨てた後の 400 回の中央値で、割り当てはその後の 1,000 回の合計である。測らない戻し（"c" の後の Backspace、Backspace の前の "c"）には、どちらもフレームを回す。

a11y の木の無い `form`:

| 1 打 | 場面 | 計（µs） | 配送 | layout | 描く | 割り当て（1,000 回） |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| "ab" に "c" を打つ（`form_` は誤りが消える） | `plain_` | 82.2 | 0.7 | 14.9 | 66.5 | 136,000 B |
| | `plain_short_` | 109.2 | 0.8 | 15.6 | 92.8 | 136,000 B |
| | `plain_toggle_` | 110.8 | 1.0 | 17.8 | 91.4 | 136,000 B |
| | `form_` | 114.1 | 1.3 | 18.7 | 93.2 | 136,000 B |
| "abc" から Backspace（`form_` は誤りが出る） | `plain_` | 80.6 | 1.7 | 14.0 | 64.8 | 208,792 B |
| | `plain_short_` | 109.0 | 1.9 | 15.0 | 91.1 | 208,792 B |
| | `plain_toggle_` | 114.4 | 2.2 | 19.0 | 93.1 | 208,792 B |
| | `form_` | 118.3 | 2.4 | 19.7 | 95.7 | 208,792 B |
| "a" に "b" を打つ（`form_` は誤りが "Short" のまま） | `plain_` | 81.1 | 0.7 | 14.4 | 65.9 | 136,000 B |
| | `plain_short_` | 107.1 | 0.8 | 15.3 | 90.9 | 136,000 B |
| | `plain_toggle_` | 106.9 | 0.8 | 15.0 | 90.8 | 136,000 B |
| | `form_` | 109.4 | 0.9 | 15.8 | 92.5 | 136,000 B |

**割り当て:** a11y の木が無い時、1 打のバイト数は 4 つの場面で同じである（3 回とも）。`form_` の検証と知らせの道は、1 打に割り当てを足さない（合格）。規則の返す "Short" はプログラムの持つ文字列で、割り当てない。1 打のバイト数は TextField の道の分で、`plain_` にも同じだけある。この枝の前の発行では、Backspace の 1,000 回が走りごとに 64 B 単位で揺れ、`plain_` にも同じだけ出た（Issue #1230、ロードマップの行 Q22）。この発行の 9 回の走りでは揺れなかった。

**layout と配送:** 文字の変わる行（`plain_toggle_`）は、変わらない行（`plain_short_`）より layout が 2.2 µs と 4.0 µs 長い。文字の変わった葉を整形して置き直す分である。`form_` と `plain_toggle_` の差は、layout で 0.9 µs と 0.7 µs、配送で 0.3 µs と 0.2 µs で、検証（規則の呼び出しと誤りのシグナルへの書き込み）と、知らせが変わる時の Effect（状態の書き直し、知らせの文字）である。

**描く段:** 文字が変わるかどうかは、描く段にほとんど出ない（`plain_toggle_` と `plain_short_` の差は −1.4 µs から 2.0 µs）。`form_` は `plain_toggle_` より 1.7〜2.6 µs 長い。これは、行の文字の葉がヒープのどこに置かれるか（データの置き場所）による。同じ実行ファイルの中の 2 つの場面なので、命令は同じである（bench の規則の「2 つのビルドを比べる」は当たらず、比べるのはデータである）。次のように確かめた。
- 描く仕事の量は同じである。始めた後のフレームの字形の数は、3 つの場面のどれも 1,390、描く命令は 501 だった（JIT の写しで `WindowFrames.List` から数えた）。
- 字形の表の引きも同じである。"c" を打つ 1,420 回とその戻しで、`GlyphAtlas.Lookup` の呼び出しは、`plain_toggle_` も `form_` も 4,225,921 回だった。表の鍵は 34 個で、37 の桶の中で最も長い鎖は 2、鍵ごとの平均の比べる回数は 1.32 と 1.26 で、`form_` のほうが短い（JIT の写しで数えた）。
- 測る順のせいではない。`form_` を最初に測る並べ方の発行と交互に 3 回ずつ走らせても、6 組のうち 5 組で `form_` のほうが長かった。
- 時間は文字を描く処理に集まっている。`form_` だけと `plain_toggle_` だけを走らせる写しを、それぞれ Visual Studio の収集器で 1 回サンプルした。フレーム（`WindowFrames.RunFrame`）のサンプルは 4,429 と 3,987 だった。差の 442 のうち 410 は `WindowFrames.Build` で、その中では `DrawText` が +310、`DisplayList.DrawLine` が +184、`GlyphAtlas.Lookup` が +124 だった。呼び出しの回数と引く鍵が同じなので、1 回あたりのメモリの読みが遅い。
- 置き場所で描く段が変わる。`form_` の行は、文字の葉の間に `Field` の物（1 行 2,837.6 B）を作る。`plain_toggle_` の各行で、TextField の前と後に 1,400 B の配列を 1 つずつ作って持たせた写しを、元の発行と交互に 3 回ずつ走らせた。その写しの `plain_toggle_` の描く段は、9 組のうち 7 組で 102.2〜104.2 µs になり、元の 90.4〜102.0 µs より長くなって、`form_`（2 つの発行の 18 回で 95.6〜107.2 µs）と並んだ。

## a11y の段（PR #1231 のレビュー B1）

`--accesskit` は、AccessKit の UIA の adapter を持つ隠れた窓の a11y の木で、`--a11y-tree` は、どの adapter にも渡さない木だけで、同じ 1 打を測る。1 打ごとに、layout の後に a11y の段（`AccessibilityTree.Update`）を分けて測る。UIA のクライアントは聞いていないので、AccessKit は、変わった節のプロパティの変化のイベントを UIA に出すが、受け取る者はいない。`plain_` は省いた。

| 1 打 | `plain_short_` | `plain_toggle_` | `form_` | `form_` の作り直したノード / 関係のために書き直したノード / 地図の作り直し |
| --- | ---: | ---: | ---: | --- |
| 誤りが消える、木だけ | 0.8 µs | 21.9 µs | 24.2 µs | 3 / 1 / 0 |
| 同じ、AccessKit | 6.0 µs | 51.9 µs | 57.9 µs | |
| 誤りが出る、木だけ | 0.9 µs | 22.3 µs | 24.8 µs | 3 / 1 / 0 |
| 同じ、AccessKit | 5.7 µs | 57.0 µs | 75.7 µs | |
| 誤りが変わらない、木だけ | 0.8 µs | 0.8 µs | 1.3 µs | |
| 同じ、AccessKit | 5.5 µs | 5.4 µs | 7.2 µs | |
| `Validate()` で 100 欄に誤りが出た後、木だけ | — | — | 156.6 µs | |
| 同じ、AccessKit | — | — | 4,100.7 µs | |

- **地図の作り直し 0:** 誤りが出たり消えたりしても、`Field` の関係は変わらない。`Field` は知らせのノードをずっと error-message に持ち、Invalid だけを切り替え、木は Invalid の間だけ error-message を AccessKit に渡す（PR #1231 の問い 3、設計 §4.4.1「error-message を渡す時」）。前は誤りが消えるたびに関係を外し、出るたびに付けていた。その時は（直す前のビルド。`6ebe5a11` に地図を数える行を足したもので、そのビルドはもう無い）、行 AX3 の対象の地図を、誤りの切り替え 5,680 回のうち 4,260 回で作り直した。誤りが出る 1 打ごとに、120 B（`List<NodeHandle>` の物の 32 B と、`NodeHandle` 4 つの配列の 88 B）も割り当てていた
- **a11y の木がある時の割り当て:** 誤りが出る Backspace の 1,000 回は、`plain_short_` が 208,792 B、`plain_toggle_` が 240,792 B、`form_` が 272,792 B である（どの形でも、木だけでも AccessKit でも同じ）。差の 32 B（Issue #1236 に所見として足した）は、文字が "" から "Short" に戻った葉の a11y の名前の文字列 "Short"（`AccessibilityTree.FoldName` の `Kept` が `StringBuilder.ToString` で作る。.NET の文字列で 32 B）である。`form_` の残りの 32 B は、`Field` の節の説明（Invalid の間は error-message の文字 "Short" を先頭に持つ。`DescriptionOf` の `Kept`）だった。行 Q23 で、説明が error-message の文字だけの時は葉の名前の文字列をそのまま使うようにし、この 32 B は無くなった（`docs/benchmarks/q23-a11y-part.md`）。名前と説明の文字列を、文字が変わった時に作るのは a11y の木の作りで、`plain_toggle_` にも出る。誤りが消える 1 打（文字が空になる）は割り当てない
- **木だけの約 22〜25 µs（行 Q23、Issue #1236 で約 3 µs に直した。`docs/benchmarks/q23-a11y-part.md`）:** `plain_toggle_` にも同じだけ出るので、`Field` の費用ではない。文字の葉の文字が変わると、木はその葉を `_marked` に入れる。`AccessibilityTree.Update` は、子の並びが変わったかどうかにかかわらず `AddWork(Owner(parent))` で、葉の親の、a11y の節を持つ最も近い祖先（owner）を作り直す。`Refresh` は `Collect(owner)` で、owner の下の役の無いノードを全部辿る。この場面では、行も列も（`form_` では `Field` も）役を持たないので、owner は窓の根で、木の全部を辿る。各 `Field` の並べ方の箱に役 Group を付けた写し（`f72e8e3c` に足し、発行してから戻したもの。上の表の `9ae3d284` とは別のビルドである。同じ時に交互に走らせた、役 Group の無い発行（`f72e8e3c` に数える行を足したもの）の `form_` は、27.1 µs と 27.4 µs だった）を木だけで走らせると、誤りが消える・出る 1 打の a11y の段は 3.0 µs と 2.8 µs になった。`form_` と `plain_toggle_` の差（2.3〜2.5 µs）は、`Field` の節の状態（Invalid）と説明を書き直す分である
- **AccessKit の分:** 文字の変わらない行でも、AccessKit 込みは木だけより 1 打あたり約 4.6〜5.2 µs 長い（`plain_short_` の 6.0 / 5.7 / 5.5 µs 対 0.8 / 0.9 / 0.8 µs）。TextField の値が変わった節を AccessKit の adapter に渡す、更新ごとの費用である。その中は追っていない（聞き手が無い時の AccessKit の費用は行 Q10 の範囲）。文字が変わる行の AccessKit と木だけの差は、`plain_toggle_` で 30.0 µs と 34.7 µs、`form_` で 33.7 µs と 50.9 µs である。`form_` の誤りが出る 1 打が長いのは、Invalid と説明の変わった `Field` の節の分である。`Validate()` の後の 3.94 ms は、次の節でプロファイルした

### `Validate()` の後の AccessKit の時間

`form --accesskit` を Visual Studio の収集器で 1 回サンプルし、`xperf -a stack -butterfly` で読んだ（cpu-profile のスキルの手順。NativeAOT、`a12762e7`、ネイティブの PDB は発行先にある。`Validate()` の道は `9ae3d284` と同じ）。プロセスのサンプルは 31,631 で、`FormScene.ValidateStage` が 15,821（50.0%）だった。その中は、計った a11y の段（`AccessibilityTree.Update`）が 8,193、時間に入れない `ClearErrors` の後のフレーム（`WindowFrames.RunFrame`）が 6,353、`LayoutEngine.RunLayoutPass` が 872、`FormState.Validate` が 240、`FormState.ClearErrors` が 158、`ValidateStage` 自身が 3 で、合わせて 15,819 である（50 サンプル未満の呼び先を読み出していないので、`ValidateStage` の 15,821 とは 2 違う）。

| 関数（どの呼び出し元からも含む） | サンプル | 読み方 |
| --- | ---: | --- |
| `AccessibilityTree.Update` | 16,084 | うち `Send` 14,193（88%）、`Refresh` 1,513（9%）、`RefreshHolders` 163（1%） |
| `Win32Accessibility.Push`（`Send` の中身） | 14,186 | AccessKit に渡す |
| `accesskit_windows_queued_events_raise` | 11,669 | Push の 82%。AccessKit が UIA のイベントを出す処理で、下は `UIAutomationCore.dll` |
| `accesskit_windows_adapter_update_if_active` | 2,504 | Push の 18%。AccessKit の木の更新（`Tree::update_and_process_changes` 1,991） |

`Validate()` の後の AccessKit の時間の大半（Push の 82%）は、AccessKit が UIA のイベントを出す処理である。100 個の節の状態と説明が変わるので、節ごとにプロパティの変化のイベントを出す。UIA のクライアントが聞いていなくても、`UIAutomationCore.dll` の中まで進む。聞き手が無い時にイベントを出さないようにするのは行 Q10 で、upstream への提案である（設計 §4.4.1「イベント」の「変わった節のある受け渡し 1 回で約 25 µs」と同じ道）。残りの 18% が AccessKit の木の更新で、木だけの 156.6 µs は `Refresh` と `RefreshHolders` の分に当たる。

## `FormState.Validate()`

100 欄がどれも "ab"（"Short"）の時の `Validate()` 1 回。毎回、後に `ClearErrors()` とフレームを回す（時間に入れない）。20 回を捨てた後の 400 回の中央値。

| 項目 | 値（最良） | 3 回の幅 |
| --- | ---: | --- |
| 時間（µs） | 68.1 | 68.1〜74.3 |
| 割り当て（B） | 824 | 824（3 回とも） |

824 B は、登録された欄を木の順に並べるための写しの配列 1 つ（参照 100 個の 800 B と、配列の頭の 24 B）である。`Validate()` はフレームの経路ではない（送る時に 1 回呼ぶ）。時間には、100 個の規則の呼び出しと誤りのシグナルへの書き込み、その Effect（100 個の知らせの文字と状態の書き直し）、木の順に並べる比較、最初の欄へのフォーカスの移動が入る。

## 測るものと測らないもの

- 測るもの: 組み立てと破棄、検証し直す 1 打のフレーム、`FormState.Validate()`、AccessKit と木だけの a11y の段
- 測らないもの: UIA のクライアントが聞いている時の AccessKit のイベントの費用（窓を画面に出さない場面では、クライアントを付けない）
