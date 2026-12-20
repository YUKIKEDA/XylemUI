# B5 の実装の 5 つ目: NavigationView の上の形のあふれ

行 B5 の実装の 5 つ目（Issue #1258、設計書 §13.1「ナビゲーションの組」の「上の形であふれた時」と「測ること」の 5）。Primitives の `NavigationView` に上の形（`NavigationViewMode.Top`）を入れ、帯の主の一覧を Core の Overflow の箱にした。`XylemUI.E2E` の `overflow` の場面に上の形の帯（`nav`）を足し、行 B8 の CommandBar（`bar`）と同じ 20 項目で測った。あわせて、ほかの形と左の形が変わっていないことを、`overflow` と `navigation` の場面を main と交互に走らせて確かめた。どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で、排他のロックの下で 2026-12-20 に測った。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene overflow -Runs 1 -Out overflow.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene navigation -Runs 1 -Out navigation.jsonl
```

比べたビルドは 2 つ:

- **base:** `70d55592`（origin/main。このブランチが最後に取り込んだ main）
- **head:** `a30c30fc`（このブランチ。帯の位置を 1 つの Computed で数える形）

2 つの実行ファイルの `Get-FileHash` は違う。4 ラウンドを、ビルドの順を逆にしながら交互に走らせた（base, head / head, base / …）。各番で `overflow` と `navigation` を 1 回ずつ走らせた。`nav` は head にしかない。表の数は 4 回の中央値と、4 回の幅である。走る前の負荷は 1〜24 % で、4 回は `scene-runs.ps1` が負荷を読めず、空の値を書いた（base の `overflow` の 4 回目、head の `navigation` の 4 回目など）。

## 場面 `overflow` の `nav`

- `overflow` の場面（`docs/benchmarks/b5-overflow.md`）の窓と幅の変更に、`Primitive.NavigationView` を上の形で置く
- 主の一覧に 20 項目。各項目は、16 × 16 の箱と「Command 1」〜「Command 20」の文字を gap 8・余白 8 で並べた Row（a と同じ形）。選んだ項目は無く、帯は最初の項目を残す（問い T1）。「その他」のボタンの絵は 32 × 32 の箱。中身は 10 × 10 の箱
- 「変わる」（900 と 1,200）と「変わらない」（900 と 910）を、a と同じく交互の幅で測る。隠れる数は 13 と 10、13 と 13 で、a と同じである
- 段も a と同じ: 入力、layout のパス、その後（`PublishOverflow`。項目ごとの `OverflowItemState` を書き、それを読む Computed と Effect が走る）、描く段

## 結果: `overflow`（4 回）

時間は µs。p50 は 31 フレームの中央値で、4 回の中央値と幅を書く。

| 形と変更 | layout p50 | その後 p50 | 描く段 p50 | B / フレーム | layout の数 / フレーム |
| --- | ---: | ---: | ---: | ---: | ---: |
| a 変わる | 2.5（2.5） | 0.1 | 4.3（4.1〜5.6） | 0 | 8 |
| bar 変わる | 3.6（3.4〜7.0） | 0.6（0.5〜0.6） | 5.3（4.9〜5.6） | 0 | 11 |
| nav 変わる | 4.2（4.1〜4.2） | 5.2（4.8〜5.2） | 4.4（4.2〜4.5） | 0 | 9.5 |
| a 変わらない | 2.1（2.1） | 0 | 4.1（4.0〜4.1） | 0 | 2 |
| bar 変わらない | 3.2（2.9〜3.3） | 0 | 5.1（4.8〜5.3） | 0 | 2 |
| nav 変わらない | 3.6（3.2〜3.6） | 0 | 4.1（3.8〜4.2） | 0 | 5 |

どの形も、割り当ては 0 B / フレームである。a・b・p・bar・barp の値は、base の 4 回と範囲が重なり、layout の数と割り当ても同じだった（この PR は Core と CommandBar を変えていない）。

### 数の説明

- layout の数は、JIT の実行で、各フレームに layout が走ったノードを、根からの深さと子の数で書き出して確かめた（計測の後に戻した一時の変更）
  - nav の隠すフレーム（1,200 → 900）と変わらないフレーム: 窓の根、部品の Column（帯と中身）、帯の Row、主の一覧の Row（21 の子）、中身の Stack の 5 つ。a と bar は、根と Row の 2 つである。nav は窓の幅が帯と Stack の両方に届くので、入れ物が 3 つ多い
  - nav の戻すフレーム（900 → 1,200）: 上の 5 つと、戻る 3 項目の Row が 2 回ずつ（6）、その中の箱 3 と文字 3 の 14。a の戻すフレームと同じ 14 で、平均は（5 + 14）/ 2 = 9.5
  - bar の 11 は行 B8 の CommandBar の数で、この PR は変えていない（戻すフレームは、項目を包む CommandBarButton の段を含めて 20）
- 変わらないフレームの layout は、nav が a より 1.5 µs 長い。layout が走るノードが 3 つ多い（5 と 2）。時間をノードごとに分けてはいない。描く段は、3 つとも見えるノードを描くので、範囲が重なる
- nav の「その後」（`PublishOverflow` と、それが走らせる Computed と Effect）: 帯の項目は a11y の位置（`PositionInSet`、問い T2）を持つ。位置は、その項目より前で見せている項目の数である
  - 前の形では、項目ごとの Computed が、自分より前の項目の `IsHidden` を読んで数えた。隠す・戻すが起きると 20 の Computed がそれぞれ数え直し、「その後」は 10.3〜11.5 µs だった（2026-12-20 の別の 4 回と、下の写しとの 3 回）。数える行だけを「隠れているかを読まない」に替えた写し（コミットしていない）は 1.6〜1.8 µs で、約 8.7 µs が数え直しだった
  - 今の形では、帯に 1 つの Computed が、すべての項目の位置を帯の持つ配列に 1 度に数え、数え終えるたびに変わる数を返す。各項目の Computed はその数を読み、配列から自分の位置を取る。数え直しは 20 回から 1 回になり、「その後」は 4.8〜5.2 µs になった
  - 今の 5.2 µs と写しの 1.8 µs の差、約 3.4 µs は、1 度の数え、20 の項目の Computed が配列から位置を読み直すこと、位置が変わった項目の a11y の情報の書き直しである。写しでは位置が変わらないので、書き直しも起きなかった。この 3 つの内訳は分けていない。写しの 1.8 µs と p（同じ `OverflowItemState` を 20 書く）の 0.4 µs の差も分けていない
  - 配列は、項目の数が変わる時だけ作り直す。幅を変えるフレームでは作らないので、割り当ては 0 B のままである

## 結果: `navigation`（左の形、base と head、4 回ずつ）

この PR は、左の形の `ItemList.Render` を、項目の位置を Computed で受け取る形に変えた（位置の求め方は同じ）。`docs/benchmarks/b5-navigation.md` の場面で、主な値の p50 を比べた。

| 値（µs） | base の 4 回 | head の 4 回 |
| --- | --- | --- |
| `inside` layout | 96.6, 98.8, 96.5, 88.6 | 97.6, 97.4, 98.0, 92.7 |
| `inside` フレーム | 157.5, 158.4, 143.4, 144.2 | 158.9, 158.2, 150.1, 151.9 |
| `inside_nosize` フレーム | 158.0, 156.8, 143.3, 143.7 | 157.8, 158.0, 159.5, 158.0 |
| `cross_left` 下へ フレーム | 671.6, 674.3, 609.0, 615.6 | 674.8, 675.2, 676.2, 629.5 |
| `cross_minimal` 下へ フレーム | 677.4, 668.0, 619.4, 626.3 | 671.4, 670.4, 620.0, 642.8 |
| `endless` フレーム | 1,564.0, 1,560.8, 1,433.8, 1,421.6 | 1,573.9, 1,577.7, 1,603.9, 1,474.9 |
| `first` layout | 1,222.4, 1,228.4, 1,277.6, 1,125.3 | 1,216.2, 1,288.0, 1,191.0, 1,202.4 |

- どの値も、base と head の範囲が重なった。layout が走ったノードの数（`inside` 105、`cross_left` 305 と 324、`cross_minimal` 305・310 と 307・344）と、割り当て（`inside` 0 B、`cross_minimal` 下へ 2,344 B・上へ 128 B、`first` 515,704 B）は、両方で同じである。`cross_minimal` の割り当ては base にもあり、この PR が足したものではない
- 両側とも、回によって速い段と遅い段に分かれた（`cross_left` 下へ のフレームで、速い回が 609.0〜629.5、遅い回が 671.6〜676.2）。速い回は base が 2 回、head が 1 回で、中央値の差（`cross_left` で base 643.6、head 675.0）はこの分かれ方による。どちらの段にも両方のビルドの値があるので、ビルドの差ではない。何が回を速くしたかは分けていない

## Zero-Alloc

`XylemUI.Primitives.Tests` の `NavigationViewTopTests.SteadyState_Overflow_AllocatesNothing` が、隠す・戻すが毎フレーム起きる幅の変更で、割り当て 0 を確かめる。a11y の木を始めた後に節が木へ戻るたびの割り当て（Issue #1279）は、この試験の外である。
