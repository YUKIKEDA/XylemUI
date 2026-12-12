# B9 の 1 本目: フォームの枠の費用

行 B9 の実装の 1 つ目（Issue #1151、PR #1231、設計 §13.1「文字の入力の組」の「実装の PR の分け方」の 1）。設計の「測ること」の 2（フォームの枠の費用）を測った。100 個の `Field` と `FieldValidation` を持つ `Form` の組み立ての時間と割り当て、1 打で検証し直す欄の 1 打の割り当て（規則の返す文字のほかは 0）、`FormState.Validate()` 1 回の時間である。PR のレビュー（B1）で、a11y の木がある時の a11y の段も測った。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'form --accesskit' -Runs 3 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'form --a11y-tree' -Runs 3 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene form -Runs 3 -Out <file.jsonl>
```

`scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にして、`gate-exclusive.sh` の下で 3 つの形を 3 回ずつ走らせた。機械は 13th Gen Intel Core i5-13400F で、この枝の `be0c3d7b` を NativeAOT の Release で発行した（警告 0、`XylemUI.E2E.exe` は 10,022,400 バイト。`--accesskit` の道が AccessKit の窓の型を残すので、前の発行より大きい）。表の値は 3 回の最良で、µs は各回の中央値である。`form` は窓を開かない。`--accesskit` は窓を 1 つ作るが表示せず（`Win32Window` を作るだけで、`Show`（`ShowWindow`）を呼ばない。`A11yCost` の `--accesskit` と同じ）、画面には何も出ない。

`form` はこの PR で入る場面で、前の側が無い。比べる値は、同じ走りの中の、フォームの枠を使わない行である。

## 場面 `form`

`benchmarks/XylemUI.E2E/FormCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite、キャレットの点滅なし）に、100 行の列を置く。

- `form_`: 各行は `Field(Text("Field N"), () => TextField(value).Width(300), new FieldOptions { Validation = new FieldValidation<string>(value, rule) })` で、列は `Form` の中にある。規則は 3 文字未満で "Short"（プログラムが持つ文字列で、規則は割り当てない）を返す。値はどれも "ab" から始まる
- `plain_`: 各行は `Column(Text("Field N"), TextField(value).Width(300))`。`Field`・検証・`Form` は無い
- `plain_short_`: `plain_` の各行に `Text("Short")` を足した。`form_` は始める時に `FormState.Validate()` を 1 回呼び、100 欄すべてが "Short" を見せるので、木の文字の量はこれと同じになる

## 組み立て

| 項目 | `plain_` | `plain_short_` | `form_` |
| --- | ---: | ---: | ---: |
| 100 行を作る（µs） | 405.4 | 448.2 | 510.4 |
| 100 行を作る（B） | 625,040 | 651,440 | 925,048 |
| 100 行を外して Scope を破棄する（µs） | 74.3 | 87.1 | 123.6 |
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

1 行目の欄にフォーカスを置き、キャレットを末尾に置く。`form_` では `FormState.Validate()` の後なので、1 行目の検証は値が変わるたびに走り直す（「いつ見せるか」の既定）。各値は、入力の配送とそれが求めるフレームの時間を、配送・layout・フレームの残り（描く段）に分けて測った。20 回を捨てた後の 400 回の中央値で、割り当てはその後の 1,000 回の合計である。a11y の木の無い `form` の値である。

| 1 打 | 場面 | 計（µs） | 配送 | layout | 描く | 割り当て（1,000 回） |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| "ab" に "c" を打つ（`form_` は誤りが消える） | `plain_` | 81.9 | 0.7 | 15.2 | 65.9 | 136,000 B |
| | `plain_short_` | 109.3 | 0.9 | 15.6 | 92.7 | 136,000 B |
| | `form_` | 114.9 | 1.3 | 18.8 | 94.8 | 136,000 B |
| "abc" から Backspace（`form_` は誤りが出る） | `plain_` | 71.4 | 1.2 | 4.1 | 66.0 | 208,792 B |
| | `plain_short_` | 95.6 | 1.3 | 4.4 | 89.7 | 208,792 B |
| | `form_` | 105.5 | 1.9 | 8.4 | 95.1 | 208,792 B |
| "a" に "b" を打つ（`form_` は誤りが "Short" のまま） | `plain_` | 83.2 | 0.8 | 15.0 | 67.3 | 136,000 B |
| | `plain_short_` | 108.8 | 0.8 | 15.4 | 92.5 | 136,000 B |
| | `form_` | 112.3 | 0.9 | 16.0 | 94.9 | 136,000 B |

**割り当て:** 1 打のバイト数は、3 つの場面で同じである（3 回とも。`--accesskit` と `--a11y-tree` の走りでも同じ）。`form_` の検証と知らせの道は、1 打に割り当てを足さない（合格）。規則の返す "Short" はプログラムの持つ文字列で、割り当てない。1 打のバイト数は TextField の道の分で、`plain_` にも同じだけある。この枝の前の発行では、Backspace の 1,000 回が走りごとに 64 B 単位で揺れ、`plain_` にも同じだけ出た。TextField の道のもので行 B9 のコードではないので、Issue #1230（ロードマップの行 Q22）に分けた。この発行の 9 回の走りでは、3 つの場面とも 208,792 B で揺れなかった。

**時間:** `plain_` と `plain_short_` の差（描く段で約 26 µs）は、100 個の "Short" の文字を描く分である。`form_` は始めの `Validate()` の後、100 個の知らせの葉に "Short" を持つので、比べる値は `plain_short_` である。

- 誤りが消える・出る 1 打で、`form_` は `plain_short_` より layout が 3.2〜4.0 µs 長い。1 行目の知らせの葉の文字が "Short" と空の間で変わり、その葉を整形して置き直すためである。誤りが変わらない 1 打（"a" に "b"）では、layout の差は 0.6 µs になる
- 配送の段の差は 0.1〜0.6 µs で、検証（規則の呼び出しと誤りのシグナルへの書き込み）と、知らせが変わる時の Effect（状態の書き直しと知らせの文字）である
- 描く段の差は、誤りが変わらない 1 打で 2.4 µs、誤りが消える・出る 1 打で 2.1 µs と 5.4 µs である。誤りが変わる 1 打では、文字の変わった知らせの葉の字形の並びを描く段で作り直す。その分を描く段の中で分けては測っていない。誤りが変わらない 1 打の差は、前の発行で、`form_` を最初に測る並べ方の発行と交互に 3 回ずつ走らせたところ、描く段が `plain_short_` 90.1〜93.4 µs、`form_` 91.6〜95.4 µs と範囲が重なり、走りの揺れの中だった。知らせの葉を `Text(Func<string>)` で作るか `Text(string)` で作るかでも、`plain_short_` の描く段は変わらなかった（`Text(() => "Short")` にした発行の固定しない 3 回で 91.0〜101.8 µs、`Text(string)` で 91.9〜101 µs）

## a11y の段（PR #1231 のレビュー B1）

`--accesskit` は、AccessKit の UIA の adapter を持つ隠れた窓の a11y の木で、`--a11y-tree` は、どの adapter にも渡さない木だけで、同じ 1 打を測る。1 打ごとに、layout の後に a11y の段（`AccessibilityTree.Update`）を分けて測る。UIA のクライアントは聞いていないので、AccessKit はイベントを出さない。`plain_` は省いた。

| 1 打 | `plain_short_`（AccessKit） | `form_`（AccessKit） | `plain_short_`（木だけ） | `form_`（木だけ） | `form_` の作り直したノード | 関係のために書き直したノード | 地図の作り直し |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 誤りが消える（"c" を打つ） | 5.6 µs | 55.6 µs | 0.7 µs | 24.3 µs | 3 | 1 | 0 |
| 誤りが出る（Backspace） | 0.7 µs | 24.4 µs | 0.7 µs | 23.8 µs | 3 | 1 | 0 |
| 誤りが変わらない（"b" を打つ） | 5.5 µs | 6.5 µs | 0.7 µs | 1.2 µs | — | — | — |
| `Validate()` で 100 欄に誤りが出た後 | — | 3,996.9 µs | — | 150.5 µs | — | — | — |

- **地図の作り直し 0 と割り当て 0:** 誤りが出たり消えたりしても、`Field` の関係は変わらない。`Field` は知らせのノードをずっと error-message に持ち、Invalid だけを切り替え、木は Invalid の間だけ error-message を AccessKit に渡す（PR #1231 の問い 3、設計 §4.4.1「error-message を渡す時」）。前は誤りが消えるたびに関係を外し、出るたびに付けていた。その時は、行 AX3 の対象の地図を誤りの切り替え 5,680 回のうち 4,260 回で作り直し、誤りが出る 1 打ごとに 120 B（`List<NodeHandle>` の物の 32 B と、`NodeHandle` 4 つの配列の 88 B）を割り当てていた。直した後の 9 回の走りで、地図の作り直し（`TargetMapsMade`）は 0、1 打の割り当ては比較の行と同じである
- **木だけの約 23 µs:** 作り直したノードは 3 つ、関係のために書き直したのは 1 つだけで、ノードの数ではない。知らせの葉の文字が変わると、木はその葉の親の、a11y の節を持つ最も近い祖先（owner）を作り直し、その平らにした子をすべて読み直す（`AccessibilityTree.Update` の `AddWork(Owner(parent))`）。この場面では、`Field` も行も列も役を持たないので、owner は窓の根で、木のすべての節（100 行のラベル・欄・知らせ）を読み直す。確かめるため、各 `Field` の並べ方の箱に役 Group を付けた写し（この枝の `f72e8e3c` に足し、発行してから戻したもの）を木だけで走らせると、誤りが消える・出る 1 打の a11y の段は 3.0 µs と 2.8 µs になった。役を付けない `Field` は設計のとおりで（§13.1 の a11y の役の表で `Field` は「付けない」）、この費用は、役の無い箱の中で文字が変わる部品のすべてに同じく掛かる。実際のアプリでは、ダイアログやグループなど役を持つ祖先が owner になり、その子の数だけになる
- **AccessKit の分:** `form_` の AccessKit と木だけの差（誤りが消える 1 打で 31.3 µs、出る 1 打で 0.6 µs、`Validate()` の後で 3.85 ms）は、作り直した根の節と 100 個の節を AccessKit の adapter に渡す分である。誤りが消える時に長い理由と、`Validate()` の後の 3.85 ms の AccessKit の中の内訳は、AccessKit の中を追っていない。行 B9 のコードの外（同梱の accesskit-c 0.23.2）なので、ここでは数だけを書く

## `FormState.Validate()`

100 欄がどれも "ab"（"Short"）の時の `Validate()` 1 回。毎回、後に `ClearErrors()` とフレームを回す（時間に入れない）。20 回を捨てた後の 400 回の中央値。

| 項目 | 値（最良） | 3 回の幅 |
| --- | ---: | --- |
| 時間（µs） | 69.0 | 69.0〜75.7 |
| 割り当て（B） | 824 | 824（3 回とも） |

824 B は、登録された欄を木の順に並べるための写しの配列 1 つ（参照 100 個の 800 B と、配列の頭の 24 B）である。`Validate()` はフレームの経路ではない（送る時に 1 回呼ぶ）。時間には、100 個の規則の呼び出しと誤りのシグナルへの書き込み、その Effect（100 個の知らせの文字と状態の書き直し）、木の順に並べる比較、最初の欄へのフォーカスの移動が入る。

## 測るものと測らないもの

- 測るもの: 組み立てと破棄、検証し直す 1 打のフレーム、`FormState.Validate()`、AccessKit と木だけの a11y の段
- 測らないもの: UIA のクライアントが聞いている時の AccessKit のイベントの費用（窓を画面に出さない場面では、クライアントを付けない）
