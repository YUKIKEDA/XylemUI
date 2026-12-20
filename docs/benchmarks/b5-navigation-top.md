# B5 の実装の 5 つ目: NavigationView の上の形のあふれ

行 B5 の実装の 5 つ目（Issue #1258、設計書 §13.1「ナビゲーションの組」の「上の形であふれた時」と「測ること」の 5）。Primitives の `NavigationView` に上の形（`NavigationViewMode.Top`）を入れ、帯の主の一覧を Core の Overflow の箱にした。`XylemUI.E2E` の `overflow` の場面に、上の形の帯（`nav`）を足して、行 B8 の CommandBar（`bar`）と同じ 20 項目で測った。あわせて、左の形を変えていないことを `navigation` の場面で main と交互に測って確かめた。どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で、排他のロックの下で 2026-12-20 に測った。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene overflow -Runs 1 -Out overflow.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene navigation -Runs 1 -Out navigation.jsonl
```

比べたビルドは 2 つ:

- **base:** `4bd001f1`（このブランチが最初に分かれた main）
- **head:** `372865b3`（このブランチに main の `33fe083c` を取り込んだもの。後の `e260e553` は、帯の項目の型を record から等しさを持つ struct に替えただけ）

4 ラウンドを走らせた。各ラウンドで `overflow` を head で 1 回、`navigation` を base と head で 1 回ずつ（順をラウンドごとに逆にして）走らせた。表の数は 4 回の中央値と、4 回の幅である。

## 場面 `overflow` の `nav`

- `overflow` の場面（`docs/benchmarks/b5-overflow.md`）の窓と幅の変更に、`Primitive.NavigationView` を上の形で置く
- 主の一覧に 20 項目。各項目は、16 × 16 の箱と「Command 1」〜「Command 20」の文字を gap 8・余白 8 で並べた Row（a と同じ形）。選んだ項目は無く、帯は最初の項目を残す（問い T1）。「その他」のボタンの絵は 32 × 32 の箱。中身は 10 × 10 の箱
- 「変わる」（900 と 1,200）と「変わらない」（900 と 910）を、a と同じく交互の幅で測る。隠れる数は 13 と 10、13 と 13 で、a と同じである
- 段も a と同じ: 入力、layout のパス、その後（`PublishOverflow`。項目ごとの `OverflowItemState` を書き、それを読む Computed と Effect が走る）、描く段

## 結果: `overflow`（head、4 回）

時間は µs。p50 と最大は、31 フレームの中央値と最大で、4 回の中央値と幅を書く。

| 形と変更 | layout p50 | その後 p50 | 描く段 p50 | B / フレーム | layout の数 / フレーム |
| --- | ---: | ---: | ---: | ---: | ---: |
| a 変わる | 2.5（2.3〜4.7） | 0.1 | 4.3（3.8〜4.9） | 0 | 8 |
| bar 変わる | 3.6（3.3〜3.7） | 0.6（0.5〜0.6） | 5.6（4.9〜6.6） | 0 | 11 |
| nav 変わる | 4.1（3.8〜5.9） | 10.8（10.2〜11.5） | 4.4（4.0〜5.5） | 0 | 9.5 |
| a 変わらない | 2.0（2.0〜2.1） | 0 | 4.1（3.9〜4.1） | 0 | 2 |
| bar 変わらない | 3.0（2.9〜3.2） | 0 | 4.9（4.8〜5.2） | 0 | 2 |
| nav 変わらない | 3.4（3.2〜3.6） | 0 | 4.0（3.8〜4.3） | 0 | 5 |

どの形も、割り当ては 0 B / フレームである。

### 数の説明

- layout の数は、JIT の実行で、各フレームに layout が走ったノードを、根からの深さと子の数で書き出して確かめた（計測の後に戻した一時の変更）
  - nav の隠すフレーム（1,200 → 900）と変わらないフレーム: 窓の根、部品の Column（帯と中身）、帯の Row、主の一覧の Row（21 の子）、中身の Stack の 5 つ。a と bar は、根と Row の 2 つである。nav は窓の幅が帯と Stack の両方に届くので、入れ物が 3 つ多い
  - nav の戻すフレーム（900 → 1,200）: 上の 5 つと、戻る 3 項目の Row が 2 回ずつ（6）、その中の箱 3 と文字 3 の 14。a の戻すフレームと同じ 14 で、平均は（5 + 14）/ 2 = 9.5
  - bar の 11 は行 B8 の CommandBar の数で、この PR は変えていない（戻すフレームは、項目を包む CommandBarButton の段を含めて 20）
- nav の「その後」の 10.8 µs は、p（同じ `OverflowItemState` を 20 書く、0.4 µs）より 10 µs 長い。帯の項目は a11y の位置（`PositionInSet`、問い T2）を、自分より前の見せている項目を数えて求める。項目ごとの Computed が、前の項目の `IsHidden` を読むので、隠す・戻すが起きると 20 の Computed が数え直し、位置が変わった項目の a11y の情報を書き直す。帯の数（`SizeOfSet`）の Effect も数え直す。これを確かめるために、同じ head の数える行だけを「隠れているかを読まない」に替えた写し（コミットしていない）を作り、排他のロックの下で head と交互に 3 回ずつ走らせた。nav 変わるの「その後」の p50 は、head が 11.3・10.3・10.5 µs、写しが 1.6・1.8・1.8 µs で、約 8.7 µs が位置の数え直しである。残る約 1.4 µs（p との差）は、「その他」のボタンを隠す・見せる時の書き込みと見ているが、分けていない。layout と描く段、割り当て（0 B）は、写しと head で同じだった
  - 位置を 1 つの Computed で帯の全部について 1 度に求め、各項目がそこから自分の位置を読む形にすれば、数え直しは 20 回から 1 回になる。この PR では入れていない（フレームの 16.7 ms に対して 10 µs で、隠す・戻すが起きるフレームだけの費用である）
- 変わらないフレームの layout は、nav が a より 1.4 µs 長い。layout が走るノードが 3 つ多い（5 と 2）。時間をノードごとに分けてはいない。描く段は、3 つとも見えるノードを描くので、範囲が重なる

## 結果: `navigation`（左の形、base と head、4 回ずつ）

この PR は、左の形の `ItemList.Render` を、項目の位置を Computed で受け取る形に変えた（位置の求め方は同じ）。`docs/benchmarks/b5-navigation.md` の場面で、主な値の p50 を比べた。

| 値（µs） | base の 4 回 | head の 4 回 |
| --- | --- | --- |
| `inside` layout | 172.7, 96.5, 97.6, 96.8 | 88.4, 89.0, 87.2, 98.4 |
| `inside` フレーム | 264.6, 150.1, 158.8, 158.9 | 144.7, 144.3, 139.9, 267.6 |
| `cross_left` 下へ フレーム | 1,122.8, 620.7, 686.9, 671.7 | 677.7, 668.0, 625.6, 676.1 |
| `cross_minimal` 下へ フレーム | 675.5, 637.7, 683.7, 616.6 | 669.4, 659.0, 663.1, 617.7 |
| `endless` フレーム | 2,466.2, 1,564.8, 1,432.7, 1,563.9 | 1,569.3, 1,557.2, 1,572.2, 1,497.1 |
| `first` layout | 2,064.5, 1,136.3, 1,241.1, 1,255.2 | 1,150.9, 1,289.4, 1,225.9, 1,258.8 |

- ほかの値も、base と head の範囲が重なった。layout が走ったノードの数（`inside` 105、`cross_left` 305 と 324、`cross_minimal` 305・310 と 307・344）と、割り当て（`inside` 0 B、`cross_minimal` 下へ 2,344 B・上へ 128 B、`first` 515,704 B）は、両方で同じである。`cross_minimal` の割り当ては base にもあり、この PR が足したものではない
- base の 1 回目は、どの値も他の 3 回より 1.5〜1.7 倍長い。この回の間、dotnet が 3.03 秒 CPU を使った（測っている間に、別の作業ツリーの publish が走った）。走る前の負荷は記録が欠けた（`scene-runs.ps1` が読めず、空の値を書いた）。この回を除いても、上の結論は変わらない
- head の `inside` フレームの 4 回目（267.6）と、`overflow` の 1 回目の `nav` 変わらないの描く段の最大（17,567.7 µs、ほかの 3 回は 3.9〜4.5）は、1 回の実行の中の値である。layout の数は同じで、p50 は動かない。何が起きたフレームかは分けていない

## Zero-Alloc

`XylemUI.Primitives.Tests` の `NavigationViewTopTests.SteadyState_Overflow_AllocatesNothing` が、隠す・戻すが毎フレーム起きる幅の変更で、割り当て 0 を確かめる。a11y の木を始めた後に節が木へ戻るたびの割り当て（Issue #1279）は、この試験の外である。
