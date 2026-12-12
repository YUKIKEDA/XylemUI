# Q23: a11y の owner の子を部分だけ集め直す

行 Q23（Issue #1236、設計 §4.4.1「直し方」）。ノードの印が来た時に、owner（上の最も近い節）を全部作り直すのをやめ、印のノードの部分木から出る子の範囲だけを集め直すようにした。行 B9 の場面 `form --a11y-tree`（`docs/benchmarks/b9-form.md` の「a11y の段」）で、誤りの切り替え 1 打の a11y の段を、前（`main` の `f6af1ea1`）と比べた。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'form --a11y-tree' -Runs 1 -Out <file.jsonl>
```

`f6af1ea1`（前）とこの枝の `5823d476`（後）を NativeAOT の Release で発行し、`gate-exclusive.sh` の下で、前・後・後・前・前・後の順に 1 回ずつ走らせた。`scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にした。機械は 13th Gen Intel Core i5-13400F である。2 つの `XylemUI.E2E.exe` の SHA-256 は違う（前 `2865AAF8…`、後 `FC7D4C51…`）。大きさは前 10,088,960 バイト、後 10,098,688 バイト（+9,728）で、発行の出力に警告は無かった。走る前の負荷は 0〜22 %、走る間に CPU を最も使ったのは XylemUI と OS のほかのプロセス（"other"）で、1.8 CPU 秒以下だった。`form --a11y-tree` は窓を開かない。

## a11y の段（木だけ）

値は各回の 400 打の中央値で、3 回を走らせた順に並べた。

| 1 打 | 前 | 後 |
| --- | --- | --- |
| `form_` 誤りが出る | 27.0 / 24.7 / 26.9 µs | 3.0 / 3.1 / 2.8 µs |
| `form_` 誤りが消える | 27.1 / 27.5 / 25.5 µs | 3.4 / 3.1 / 3.0 µs |
| `plain_toggle_` 文字が出る | 24.1 / 22.4 / 22.2 µs | 1.8 / 1.6 / 1.8 µs |
| `plain_toggle_` 文字が消える | 24.3 / 24.7 / 22.0 µs | 1.9 / 1.9 / 1.7 µs |
| `plain_short_`（文字の変わる葉が無い） | 0.8〜0.9 µs | 0.9 µs |
| `form_` 誤りが変わらない | 1.3 µs | 1.4 µs |
| `Validate()` で 100 欄に誤りが出た後 | 170.2 / 159.5 / 167.2 µs | 168.6 / 153.9 / 154.1 µs |

- **誤りの切り替え:** 受け入れの約 3 µs になった。`b9-form.md` の、各 `Field` の箱に役 Group を付けた写し（2.8〜3.0 µs）と同じである。作り直した節の数（3）と関係のために書き直した節の数（`form_` で 1）は前と同じで、owner の窓の節も数に入る。違うのは、窓の節の中身を書いた後に、100 行の下の役の無いノードを辿らず、文字の葉の部分（葉 1 つ）だけを比べて矩形を書き直すことである
- **`Validate()` の後:** 100 欄の誤りが一度に出る。100 個の文字の葉の部分を 1 つずつ比べるので、窓の子を全部集め直す前と、ほぼ同じ時間である（3 回の差は走りごとの揺れの内）
- **変わらない 1 打:** 文字の変わる葉が無い 1 打は、前と同じ道を通る

## 割り当て

誤りが出る Backspace の 1,000 回は、`form_` が 272,792 B から 240,792 B に減り、`plain_toggle_` と同じになった（3 回とも）。消えた 32 B は、`Field` の節の説明である。Invalid の間、説明は error-message の文字だけで、その葉の名前の文字列がもうある。`DescriptionOf` は、1 つだけの、もうある文字列をそのまま返す（Issue #1236 の問い 2 でオーナーが決定）。葉の名前の 32 B（"" から "Short" に戻った葉の、名前の文字列）は残る。文字の葉は文字を文字列で持たない（`TextLeaf.SetContent` は文字をバッファーに写す）ので、名前は新しい文字から作るしかない。ほかの行の 1,000 回は前と同じバイト数である。部分の作業用の集まり（`_parts` など）は木が持ち、使い回すので、1 打ごとには割り当てない。

## 変異

`.dev` の変異のスクリプトで、`AccessibilityTree.cs` の 1 か所ずつを変え、`AccessibilityTests` のクラス（ヘッドレス、Debug）を走らせた。最後のコミットで 15 個とも殺された。

| 変異 | 殺したテスト |
| --- | --- |
| 部分をやめて owner を全部作り直す | `TextChange_BelowRowsWithNoRole_MakesNoNodeWholeButTheText` ほか |
| 部分が同じでも差し替える | `TextChange_BelowRowsWithNoRole_MakesNoNodeWholeButTheText` |
| 道の上の隠れた箱を見ない | `RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch` ほか |
| 範囲の外の行を見ない | `TextChange_InARowKeptOutsideTheRange_GivesNoNode` |
| 道の上の役のある箱まで上がらない | `TextShown_BelowABoxGivenARole_ComesInUnderTheBoxsNode` |
| 同じ部分の矩形を書き直さない | `Transform_OfANodeWithNoRole_MovesTheBoxesBelow` ほか |
| 差し替えで、無くなった節を消さない | `FocusableNodeWithNoRole_IsAGroup_WhileItTakesTheFocus` ほか |
| ポップアップのある窓の終わりに入れる | `PartThatComesIn_GoesInItsPlace` |
| 説明の数え方（2 つ） | `Description_OfOneStringThereAlready_IsThatString` ほか |
| 名前をたたむ owner でも部分にする | `Update_MakesAgainOnlyWhatChanged` |
| 子を持たない役の owner でも部分にする | `TextChange_BelowANodeThatHoldsNoChildren_GivesItNoChild` |
| 自分の節を持つノードの部分を取らない | `ChildListChanges_MakeAgainTheNodeThatHoldsTheChildren_Alone` ほか |
| 道の上の、同じ更新で作った節で全部作り直す | `TextShown_BelowABoxGivenARole_ComesInUnderTheBoxsNode` |
| 入れる所を owner の終わりにする | `PartThatComesIn_GoesInItsPlace` ほか |

最初の 17 個の変異のうち 7 個が生き残った。3 個（範囲の外の行、役のある箱まで上がること、子を持たない役の owner）には、それを通るテストを足した。4 個は、ほかの道が同じことをしていたので、コードを消した（testing.mdc）。前の部分の節の親が owner かどうかと、前の部分が owner の子の並びで続いているかの確かめは消した。道の上に owner のほかの節が無く、`Collect` は前順に集めるからである。今の部分の節がほかの所に節を持つかの確かめも消した。そうなるのは、前の部分の節の下の節だけで、差し替えはその前に前の部分の節を消しているからである。入れる所を探す時に隠れた部分木を飛ばすのもやめた。そこにある節はこの更新で消えるので、その前に入れても順は変わらない。
