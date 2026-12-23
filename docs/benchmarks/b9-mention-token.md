# B9 の 5 つ目の 3 本目: `@` の欄とトークンの欄の費用

行 B9 の実装の 5 つ目の 3 本目（5c、Issue #1151）。設計 §13.1「文字の入力の組」の「測ること」の 6（候補の一覧を付けた欄の 1 打）と 7（範囲を 10 個持つ `@` の欄の 1 打の割り当て）を測った。あわせて、この PR が `TextField` と `CandidateList` に足した内部の口（`TextEditing.Selection`・`Moved`・`CandidateListOptions.Query`・`Opens`）が、それを使わない欄の 1 打を変えないことを、`text-edit` と `candidates` の場面で main と比べた。

**2026-12-23 からの割り当ての数（Issue #1230）:** この記録の 1 打の割り当ては、場面の入力の時計と窓の時計が別だった版で測った。2 つの編集が元に戻す時の 1 つのグループに入るかどうかが、PC が起動してからの時間で変わった。今の場面は 1 つの時計を使い（`benchmarks/XylemUI.E2E/InputClock.cs`）、どの編集も 1 つのグループになる。打つ側は 1 打 16 B 多く、undo のリストが伸びる時の割り当ても別の打鍵に当たるので、下の表とそのまま比べない。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene mention-token -Runs 1 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene text-edit -Runs 1 -Out <file.jsonl>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene candidates -Runs 1 -Out <file.jsonl>
```

`scene-runs.ps1` は論理プロセッサ 2 に固定し、優先度を高にして走らせる。どの回も `gate-exclusive.sh` の下で走らせた。機械は 13th Gen Intel Core i5-13400F で、どちらも NativeAOT の Release（win-x64）で発行し、警告は 0 だった。

- main: `5667e774`（この枝の分かれ目）。`text-edit` と `candidates` は main にもある場面で、main、枝、枝、main、main、枝の順に 3 回ずつ走らせた。
- 枝: `mention-token` は枝だけの場面なので、枝を 3 回走らせた。

表の値は 3 回の最良で、µs は各回の中央値、バイトは 1 標本の割り当ての中央値である。割り当ては、どの形も 3 回とも同じバイト数だった。どの場面も窓を開かない。

## 場面 `mention-token`

`benchmarks/XylemUI.E2E/MentionTokenCost.cs`。800 × 600 の窓（GPU なし、DirectWrite の文字、キャレットの点滅なし）の上に、幅 300 の 1 行の欄を 1 つ置く。候補は「user000」〜「user999」の 1,000 個で、行は高さ 20 の箱に候補の文字を置いたものである。1 回の測定は、配送、layout、フレームの残りの 3 つの段である。20 回を捨てた後の 400 回を測る。測らない Backspace でその字を消す。最初に測った回の後に、字が入ったこと、一覧の状態（下の表の「確かめ」）を場面が確かめ、合わなければ投げる。

| 形 | 欄 | 打つもの | 確かめ |
| --- | --- | --- | --- |
| `plain_type` | `TextField`。`TextEditing` に「@user000 」〜「@user009 」の 10 個の不可分の範囲を持つ（90 字） | 末尾に「x」 | 字が入った |
| `mention_type` | `MentionField`。同じ文字と範囲 | 末尾に「x」。語が無いので一覧は閉じたまま | 字が入り、一覧が見えない |
| `mention_word` | `MentionField`。同じ範囲の後に「@user」（95 字） | 「1」。語「@user1」が、開いた一覧を 1,000 個から 100 個に絞る | 一覧が 100 個を見せる |
| `short_type` | `TextField`。「u」 | 「x」 | 字が入った |
| `token_none_type` | `TokenField`。チップ 0 個、「u」を打ってある（1,000 個が見える） | 「x」。「ux」で始まる候補は無く、一覧は中身を隠す | 字が入り、一覧が見えない |
| `token_type` | `TokenField`。チップ 10 個、ほかは同じ | 同じ | 同じ |
| `token_add` | `TokenField`。チップ 10 個、`FromText` あり。測らずに「kiwi」を打つ | Enter。「kiwi」のチップを足す | チップが 11 個で、文字が空 |
| `token_remove` | 同じ。測らない Backspace で最後のチップへフォーカスを移す | Backspace。そのチップを消す。測らない右で文字へ戻る | チップが 10 個で、右の後に文字がフォーカスを持つ |

## 1 打の割り当て（「測ること」の 7）

| 形 | 割り当て | 内訳 |
| --- | ---: | --- |
| `plain_type` | 312 B | 91 字の新しい文字列 208 B と、`TextField` が前から持つ 104 B |
| `mention_type` | 312 B | `plain_type` と同じ |
| `mention_word` | 360 B | 96 字の新しい文字列 216 B、語の文字列「@user1」40 B、前からの 104 B |
| `short_type` | 136 B | 2 字の新しい文字列 32 B と、前からの 104 B |
| `token_none_type` | 136 B | `short_type` と同じ |
| `token_type` | 136 B | `short_type` と同じ |

.NET の文字列は、22 バイトに 1 字 2 バイトを足し、8 バイトに切り上げた大きさである。104 B は、`docs/benchmarks/b9-editing.md` の 1 打の 2,128 B のうち文字列でない分と同じで、範囲の数にも欄の種類にもよらない。

- 範囲を 10 個持つ `@` の欄の、語の無い 1 打（`mention_type`）は、同じ範囲を持つ `TextField`（`plain_type`）と同じ 312 B である。語を探す既定の規則（`MentionWord.Find`）は、キャレットから前へ字と範囲の配列を見るだけで、割り当てない（「測ること」の 7 は合格）。
- 語のある 1 打（`mention_word`）が足すのは、一覧の絞り込みに渡す語の文字列 1 つ（40 B）だけである。`MentionFieldOptions.Filter` は語を `string` で受けるので、1 打に 1 つ作る。
- トークンの欄の 1 打（`token_type`）は、チップがあってもなくても、1 行の欄の 1 打（`short_type`）と同じである。絞り込みもチップの並びも割り当てない。

## 1 打の時間（「測ること」の 6）

| 形 | 計 | 配送 | layout | 描く |
| --- | ---: | ---: | ---: | ---: |
| `plain_type` | 19.8 | 0.7 | 14.5 | 4.6 |
| `mention_type` | 19.4 | 0.8 | 14.2 | 4.4 |
| `mention_word` | 79.6 | 10.4 | 59.8 | 9.4 |
| `short_type` | 7.1 | 0.5 | 5.9 | 0.7 |
| `token_none_type` | 21.5 | 9.9 | 10.5 | 1.1 |
| `token_type` | 75.9 | 10.0 | 59.7 | 6.3 |

（µs、3 回の最良。`plain_type`・`mention_type`・`mention_word`・`short_type` は、下の「トークンの欄の並べ方」の直しの前と後の 2 回の発行の 6 回の最良で、どちらの発行でもこの 4 つの欄のコードは同じである。直しの後の 3 回だけでは、`plain_type` 21.7、`mention_type` 19.9、`mention_word` 82.2、`short_type` 7.4 µs だった）

- **`mention_type` と `plain_type`:** 配送の差は 0.1 µs で、語を探す既定の規則の分である。layout と描く段の差は、2 つの形の 6 回の幅（`plain_type` の計は 19.8〜21.8 µs、`mention_type` は 19.4〜21.8 µs）の中にある。
- **`mention_word`:** 配送の 10.4 µs は、1,000 個の候補に `Filter` を呼ぶ分で、行 PP1 の `candidates` の場面の 1 打（下の表の `list_type` の配送 9.1 µs）と同じ程度である。layout は `plain_type` より 45.3 µs 長く、絞り直した 100 個のうち見える行の文字を作り直す分である。`candidates` の `list_type` も、一覧の無い欄（`plain_type` 7.0 µs）より 45.9 µs 長い（52.9 µs）。
- **`token_none_type`:** 配送の 9.9 µs は、`mention_word` と同じく 1,000 個の候補を絞る分である。一覧は中身を隠すので、layout と描く段は小さい。`candidates` の 0 件へ打つ 1 打（`list_none_type`、配送 9.1・layout 8.5・描く 1.5 µs）と同じ形である。
- **`token_type`:** チップの無い欄より layout が 49.2 µs、描く段が 5.2 µs 長い。
  - layout: 1 打のたびに、汚れていない 10 個のチップを測り直している。layout の算法を走らせたノードを数える行を一時的に足して JIT の Release で数えると、1 打で 209 回走り、そのうち 180 回は、10 個のチップの 20 個の箱（チップの行と、値の行の箱）が 9 回ずつ走った分だった。どの箱も汚れていなかった。文字の葉は、内容の幅の記録から答えるので数に入らない。欄の行は、外の列から高さの最大・最小・決まった高さの 3 つの問いで測られ、その中でチップの並びが幅の問いを重ねるので、1 つのノードに 5 種類より多い key が来る。`MeasureCache` は 4 つしか持たない（`src/XylemUI.Core/Layout/LayoutCacheKey.cs` 148 行目の `Capacity`）ので、追い出し続ける。これは行 L17（Issue #1361）の「入れ子の flex で汚れていない兄弟の部分木を measure のキャッシュから返す」と同じ原因で、この PR では直さない
  - 描く: 同じ数えの行で、チップの並びのノードに描き直しの印（Paint）が付いていた。layout がチップを置き直すたびに、10 個のチップの文字を描き直す分である

## トークンの欄の並べ方

最初の形では、チップの並び（折り返す行）と文字の欄を折り返さない 1 つの行に並べ、文字の欄の幅を中身で決めていた。この形では、チップが行を埋めると文字の欄の幅が 0 になり、キャレットが見えなくなる。Fluent v9 の TagPicker にならって、外側の行も折り返し、文字の欄を幅 0・最小 24 論理画素・伸ばす形にした（設計 §13.1 の「`@` の欄とトークンの欄の実装で決めた形」の 11）。直す前は、文字の欄の幅が 1 打ごとに変わるのがチップを測り直す原因と考えていたが、直した後もチップを測り直した。原因は上の `MeasureCache` の追い出しである。

| 形 | 直す前 | 直した後 |
| --- | ---: | ---: |
| `token_type` の計（layout） | 67.6（51.5） | 75.9（59.7） |
| `token_add` の計（layout） | 215.4（181.1） | 236.7（202.1） |
| `token_remove` の計（layout） | 58.5（54.9） | 65.4（61.6） |

（µs、3 回ずつの最良。割り当ては前と後で同じ）

直した後は、layout が 7〜21 µs 長い。外側の行も折り返すので、行を測る問いが増え、上の追い出しが増える分である。文字の欄が見えなくなる形は直す必要があるので、この費用を受ける。行 L17 でキャッシュがチップを返すようになれば、どちらの形でもこの分は無くなる。

## チップを足す時と消す時

| 形 | 計 | 配送 | layout | 描く | 割り当て |
| --- | ---: | ---: | ---: | ---: | ---: |
| `token_add` | 236.7 | 23.2 | 202.1 | 10.7 | 27,448 B |
| `token_remove` | 65.4 | 3.6 | 61.6 | 0.2 | 160 B |

（µs、3 回の最良）

チップを足すことと消すことは、値のリストを書き換える構造の変化で、1 打の道ではない。割り当ての内訳は、段ごとに数える行を一時的に足した NativeAOT の発行で確かめた。

- `token_add` の 27,448 B: 配送が 14,680 B で、チップの要素・ノード・名前の Effect・押下の関数と、11 個の値の新しいリストである。layout が 12,768 B で、新しいチップの 2 つの文字の葉（「kiwi」と「✕」）を初めて整形する分である。描く段は 0 B だった。layout の 202.1 µs は、新しいチップの最初の layout と、上の追い出しで 10 個のチップを測り直す分である。
- `token_remove` の 160 B: どれも配送の段で、キーの Down を処理する `WindowInput.Handle` のバッチの中が 136 B、バッチを閉じるときに走る Effect が 24 B だった。136 B はチップの `Remove` の動作が作る 10 個の値の新しいリスト（`List<T>` の 32 B と、10 個の参照の配列 104 B）である。24 B は、`For` が消えたチップの行の `Scope` を破棄するときに走る後始末の中にある。チップは `On(FocusEventKind.FocusIn, ...)` でフォーカスの処理を 1 つ足していて、その後始末の `UiTree.RemoveFocusHandler` が `NodeInput.Removed` を呼ぶ。`Removed` は要素を 1 つ減らした配列を毎回 `new T[entries.Length - 1]` で作るので、ただ 1 つの処理を外すと長さ 0 の `FocusHandlerEntry[]` ができる。これが 64 ビットの配列の頭（オブジェクトの頭と型の 16 B と長さの 8 B）の 24 B である。`For` の差分の計算そのものは 0 B だった。確かめ方は、JIT の Release で `Handle` のバッチの中と `ExitBatch`、`For` の差分と行の破棄、`Scope` の後始末 1 つずつの前後に `GC.GetAllocatedBytesForCurrentThread` の差を数える行を一時的に足し、後始末の関数の型と名前を書き出したことである（数える行は外した）。


## チップの位置を付けた後

PR #1499 のオーナーの決定（[コメント 7900676753](https://github.com/YUKIKEDA/XylemUI/pull/1499#issuecomment-7900676753)）で、チップに並びの中の位置（`PositionInSet`）を、並びにチップの数（`SizeOfSet`）を付けた。チップの Effect は自分の位置のシグナルも読み、並びの数は名前と別の Effect が値のリストの数から付ける。同じ再現の手順で、付けた後の枝を NativeAOT の Release で 3 回走らせた。

| 形 | 割り当て（前） | 割り当て（後） | 計（後、µs） |
| --- | ---: | ---: | ---: |
| `token_none_type` | 136 B | 136 B | 21.5 |
| `token_type` | 136 B | 136 B | 82.2 |
| `token_add` | 27,448 B | 27,688 B | 256.8 |
| `token_remove` | 160 B | 312 B | 71.1 |

（µs は 3 回の最良。割り当ては 3 回とも同じバイト数だった）

- 1 打（`token_type`・`token_none_type`）の割り当ては変わらない。値のリストも位置も変わらないので、どちらの Effect も走らない。
- `token_remove` の +152 B は、並びの数が変わって作り直す `AccessibilityInfo` の 1 つである。この record の大きさは、同じ欄を埋めた record を JIT で 1 つ作って 152 B と数えた。この場面は最後のチップを消すので、ほかのチップの位置は変わらない。前のチップを消すと、後ろのチップの数だけ、位置を付け直す `AccessibilityInfo` が足される。
- `token_add` の +240 B は、並びの数の `AccessibilityInfo` の 152 B と、新しいチップの位置のシグナルの読み手の配列 88 B（`ReactiveNode` が最初に作る 4 つの `ObserverEdge`、16 B ずつと配列の頭 24 B）である。前は位置のシグナルをどの Effect も読んでいなかった（消すボタンの押下は、押した時に読むだけで、追わない）。
- 時間は、同じ発行で `plain_type` も 21.8 µs（前の表は 19.8 µs）だった。前の表との差は、走らせた時の機械の状態の差が大きく、位置の分だけを取り出せていない。

## 使わない欄が変わらないこと

`TextField` は、編集と動きのたびに `TextEditing.Selection` を書き、変換中でない動きで `Moved` を呼ぶ。`CandidateList` は、`Opens` と `Query` が `null` かを 1 打に 1 回ずつ見る。どちらも、`@` の欄を使わない欄では値を書くか `null` を見るだけである。

`text-edit`（`docs/benchmarks/b9-editing.md` の場面。1,000 字の欄）:

| 形 | 計 main | 計 枝 | 配送 main | 配送 枝 | 割り当て main | 割り当て 枝 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `plain_end_` | 126.8 | 126.6 | 0.6 | 0.6 | 2,128 B | 2,128 B |
| `identity_end_` | 126.4 | 126.9 | 0.6 | 0.7 | 2,128 B | 2,128 B |
| `plain_start_` | 126.1 | 128.2 | 0.6 | 0.7 | 2,128 B | 2,128 B |
| `ranges_start_` | 127.3 | 127.4 | 0.8 | 0.8 | 2,128 B | 2,128 B |
| `decorated_start_` | 126.0 | 126.9 | 0.9 | 0.9 | 2,128 B | 2,128 B |
| `mentions_start_` | 139.2 | 139.7 | 3.4 | 3.4 | 2,128 B | 2,128 B |
| `grow_end_` | 126.4 | 125.6 | 0.6 | 0.6 | 2,128 B | 2,128 B |
| `lines_end_` | 125.9 | 127.1 | 0.6 | 0.6 | 2,128 B | 2,128 B |

`candidates`（行 PP1 の場面。1,000 個の候補）:

| 形 | 計 main | 計 枝 | 配送 main | 配送 枝 | 割り当て main | 割り当て 枝 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `plain_type` | 8.7 | 8.9 | 0.5 | 0.6 | 144,000 B | 144,000 B |
| `list_type` | 68.5 | 68.4 | 9.2 | 9.1 | 144,000 B | 144,000 B |
| `list_erase` | 69.3 | 71.0 | 10.4 | 10.6 | 208,792 B | 208,792 B |
| `list_none_type` | 19.7 | 19.2 | 9.7 | 9.1 | 144,000 B | 144,000 B |
| `list_none_erase` | 38.3 | 38.2 | 10.2 | 10.2 | 176,000 B | 176,000 B |
| `list_caret` | 7.3 | 7.3 | 1.5 | 1.5 | 0 | 0 |
| `list_compose` | 70.1 | 70.3 | 9.2 | 9.1 | 68,000 B | 68,000 B |

（`candidates` の割り当ては 1,000 標本の計で、1 標本はその 1,000 分の 1。ほかの形（矢印、ページ、開け閉め）も、割り当ては 3 回とも main と同じだった）

- 割り当ては、両方の場面のすべての形で main と同じである。
- 配送の差は、どの形も 0.1 µs 以内で、各側の 3 回の幅の中にある。
- `text-edit` の計は、どちらの側にも約 126 µs の回と約 139 µs の回がある（`docs/benchmarks/b9-editing.md` の「走りの 2 つの状態」）。main は 1 回目が、枝は 1・2 回目が遅い状態だった。最良どうしの差は −0.8〜+2.1 µs で、遅い状態を除いた各側の回の幅（main の `plain_start_` は 126.1・126.6、枝の `lines_end_` は 127.1 の 1 回だけ）と同じ程度である。
- `candidates` の `list_erase` の計は、枝が 1.7 µs 長い（main 69.3・70.4・70.8、枝 71.0・71.1・77.7）。差の大半は layout の段（main 52.6、枝 53.9 µs）で、この PR は layout のコード（`XylemUI.Core`）を変えていない（`git diff --stat 5667e774 -- src/XylemUI.Core` は空）。同じ絞り直しの道を通る `list_type` は、枝が 0.1 µs 短い。`list_erase` の差は測定の間の揺れの幅にあり、原因はここまでで、命令の配置とは言わない（`.cursor/rules/bench.mdc`）。
