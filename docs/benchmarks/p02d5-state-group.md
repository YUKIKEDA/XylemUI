# P02d5: 親の状態に従う子の見た目（Core の口）

行 P02d5 の実装の 1 本目（Issue #1360）で、`StateGroup` の鍵、`.StateGroup`、9 つの `.Group…` の見た目と、描く段の引き込みを Core に入れた（設計書 §2.13「親の状態に従う子の見た目」）。その正しさと費用を確かめた。どれも Windows 11 26300、Intel Core i5-13400F で、時間は NativeAOT の Release で測った。main は merge-base の 1325b55c、ブランチは 2ab1be42 である。PR #1521 の最後の head の e99ff404 と 2ab1be42 の違いは、規則（`.cursor/rules/testing.mdc`）、この記録と設計書、`StateGroupTests.cs` だけなので、測ったコードは e99ff404 と同じである。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
# 論理プロセッサ 2 に固定し、高い優先度で 1 回ずつ。main とブランチを A, B, B, A の順で 3 巡（各 6 回）
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>/XylemUI.E2E.exe -Scene input -Runs 1 -Out <file>.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>/XylemUI.E2E.exe -Scene 'frames --tree' -Runs 1 -Out <file>.jsonl
```

`input` は窓を開かない。`us_per_group_hover_change_p50` は、この PR で `input` に足した場面である。2 つの葉（10 x 10）をどちらも `.StateGroup` の印にし、自分の見た目は持たせず、それぞれの中に、グループの Hovered の見た目を持つ 2 x 2 の子を、移動の点から外れた所（8, 8）に置いた。移動は 2 つの葉の余白の上を交互に行き来し、1 回ごとに印の節のホバーが替わる。印の数（`group_hover_marks_dependents`）はどの回も 2 だった。対照の `us_per_hover_change_counted_p50` は、同じ葉に自分の Hovered の見た目を持たせた場面である。どちらも葉の Enter を数えるハンドラを持ち、測った 10,000 回の移動で Enter が 10,000 回でなければ場面が投げる（bench.mdc の「入力が働いたかを確かめる」）。Enter のハンドラの分だけ、既存の `us_per_hover_change_p50`（ハンドラを持たない）より長い。

## 正しさ

- **Core（`StateGroupTests`、21 件。順の Theory の 9 件を含む）:** `WindowInput` にポインタの移動を入れるか、`SetPseudoState` で状態を立て、子の解いた色を表示リストから読む
  - 深さ: 印から 3 段下の葉が、印のホバーで赤になり、外れると灰に戻る。印はハンドラが無くても余白の上でホバーになり（当たりの領域）、ホバーの出入りで印だけが Paint の印を受ける
  - 一番近い祖先と入れ子の同じ鍵: 内側の同じ鍵の印が外側を隠し、間の別の鍵の印は飛ばす。外側の印を外して付け直しても、数は内側の印で止まる
  - 自分の印は読まない
  - 重ねる順: 9 つの状態のそれぞれで、自分の見た目がグループの見た目に勝ち、グループの見た目が 1 つ前の状態の自分の見た目に勝つ。状態の輪も同じ順で、グループの輪は子の後に描く
  - Disabled: 印の Disabled は Paint の印を付けず、子にも渡らない。子自身の Disabled の見た目はグループの見た目の上
  - 数: 見た目を書いた時と消した時、部分木の付け外し（`DetachAfter`・`AppendChild`・`DetachChildren`・`InsertAfter`・`ReplaceChild`・`Remove`）、印の付け外し、見た目の鍵の付け替えで、印の数と木の数（`UiTree.GroupLookNodes`）が合う。グループの見た目が木に無い間は、付け外しで 1 つのノードも歩かない（`UiTree.GroupWalks` が 0）
  - 数が 0 の印は、状態が変わってもフレームを求めない
  - 1 つのノードの鍵: 別の鍵で書くと前の鍵の見た目が消え、数が新しい鍵の印へ移る
  - 同じ値の setter は何もせず、割り当てない（0 B）
  - ポップアップ: 印の付いたアンカーのポップアップの中身は、アンカーの状態を読まず、アンカーの数は 0
  - チェーンの 10 のメソッドが印と 9 つの見た目を書き、`null` の鍵を `ArgumentNullException` で断る
- **割り当て 0（`WindowInputTests.SteadyState_HoverPressAndRehit_AllocateNothing`）:** §11.3 の場面 2 の箱を印にし、グループの Hovered と Pressed を持つ子を入れた。ホバーの出入り、押下、それを描くフレームで、どの区間も 0 B
- **ミュータント:** 28 個。どれも狙ったテストが落ちた。最初は 2 個が残った
  - 見た目の鍵を替える時に前の鍵の見た目を消さない: 外側の印のホバーで確かめていたが、鍵を替えた後の印は内側で、外側の状態を読まないので、消さなくても色は同じだった。内側の印をホバーにして、前の鍵の Hovered の見た目が残らないことを確かめる段を足した
  - 印を探す歩みを自分から始める: 自分の印のテストでは、数が 0 なのでホバーがフレームを求めず、描き直しが起きていなかった。自分の Hovered の見た目（不透明度 1 で何も変えない）を持たせて描き直させた

## 大きさ（`WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds`）

| 型 | main | P02d5 | 測り方 |
| --- | --- | --- | --- |
| `UiNode` | 592 B | 592 B | `Unsafe.SizeOf` |
| `PaintStyle` | 96 B | 96 B | `Unsafe.SizeOf` |
| `NodeVisual` | 208 B | 208 B | 1 つ作った時の割り当て |
| `PseudoStyles` | 344 B | 344 B | 同上 |
| `NodeInput` | 120 B | 128 B | 同上 |
| `GroupStyles`（新しい） | — | 248 B | 同上 |

- `PseudoStyles` は main で 344 B ちょうどだった。欄は `PaintStyle?` が 3 つ（1 つ 104 B: 96 B の値と、詰め物を含めて 8 B の印）と参照 2 つの 328 B に、オブジェクトの頭の 16 B である。Pressed と Disabled を、値（96 B）と 1 バイトの印に分けて持つ形にすると、2 つの `PaintStyle?` の印の 16 B が空く。そこに `GroupStyles` の参照（8 B）と 3 つの印（`_hasPressed`・`_hasDisabled`・`Grouped`、3 B）が入り、欄は 104 + 96 + 96 + 3 × 8 + 3 = 323 B、8 にそろえて 328 B で、344 B のままである
- `NodeInput` は、参照 9 つ（72 B）、`int` 3 つ（12 B）、`CursorKind?`（2 B）、`bool` 10 個と `WindowControlArea`（11 B）の 97 B が 104 B にそろい、頭と合わせて 120 B だった。数の `int`（4 B）は 7 B の詰め物に入り、鍵の参照（8 B）で 112 B にそろって 128 B になった。上限を 128 B に上げることは、オーナーが決めた（[Issue #1360 のコメント 7906205617](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7906205617)）。`NodeInput` はハンドラ・カーソル・フォーカスなどを持つノードだけが持つ
- `GroupStyles` は、頭 16 B、鍵・`RareStyles`・`FocusStyles` の参照 24 B、`PaintStyle?` 2 つの 208 B で 248 B である。9 つの `PaintStyle?` を並べると 16 + 8 + 9 × 104 = 960 B になるので、`PseudoStyles` と同じく、Hovered と Pressed のほかは最初に書いた時に作る物に分けた。グループの見た目を持つノードだけが持つ

## 費用

### イベント 1 つの配送（`input`、6 回ずつ交互、各回は 21 標本の中央値）

| 場面 | main | P02d5 |
| --- | --- | --- |
| ホバーが変わる移動 | 0.196〜0.206 µs | 0.199〜0.211 µs |
| ホバーが変わる移動（Scope の中） | 0.203〜0.241 µs | 0.203〜0.226 µs |
| 深さ 1 の移動 | 0.152〜0.167 µs | 0.150〜0.173 µs |
| 深さ 50 の移動 | 4.32〜4.64 µs | 4.23〜4.34 µs |
| Click | 0.342〜0.347 µs | 0.339〜0.352 µs |
| ホバーが変わる移動、Enter を数える、自分の見た目 | — | 0.227〜0.261 µs |
| グループのホバーが変わる移動、Enter を数える | — | 0.225〜0.256 µs |

- ホバーが変わる移動は main と範囲が重なる。`SetPseudoState` は、自分の見た目を持たないノードで、`NodeInput` の数を読む分だけ増えた。K1a の記録の 0.189 µs（`docs/benchmarks/k1a-keys-focus.md`、944ed17）は別の回の測りで、この回の main は 0.196〜0.206 µs だった（bench.mdc: 回の違う数は比べない）
- グループのホバーの変化は、同じ形の対照と範囲が重なる。印の節が状態を変えると、数を読んで自分を Paint に印する。これは、自分の見た目を持つ葉が `PseudoStyles.Has` を読んで自分を印するのと同じ量の仕事である。子を描くのはフレームの描く段で、この場面には入らない
- 深さ 50 の移動は、main の 6 回目の 4.64 µs が他の 5 回（4.32〜4.41 µs）から離れている。ブランチの 6 回は 4.23〜4.34 µs で、main の他の 5 回と重なる

### 描く段（`frames --tree`、1,000 の箱、6 回ずつ交互）

`frames --tree` では、`build_ms` が描く段（木から表示リストとグリフを作る時間）である（`Frames.cs` の頭）。この場面にグループの見た目は無い。グループを使わないアプリが、描く段で何を払うかを見る。`DrawNode` が `PseudoStyles.Grouped` を読む分と、状態の見た目を持つノードの `DrawResolved` がノードのハンドルを受ける分が増えた。1 回はおよそ 590 フレームで、値はその中央値である。窓は 60 Hz の画面に出した。

| 巡（巡の中の 1 回目 / 2 回目） | main `build_ms` p50 | P02d5 `build_ms` p50 | 回の間に一番 CPU を使ったプロセス |
| --- | --- | --- | --- |
| 1 巡目 | 0.0443 / 0.0667 ms | 0.0440 / 0.0729 ms | 2 回目はどちらも VBCSCompiler（74〜77 CPU 秒） |
| 2 巡目 | 0.0430 / 0.0515 ms | 0.0423 / 0.0434 ms | main の 2 回目は other（4.6 CPU 秒） |
| 3 巡目 | 0.0435 / 0.0367 ms | 0.0459 / 0.0416 ms | どれも Taskmgr（1.3〜1.6 CPU 秒） |

- 乱れの無い回（main 4 回、P02d5 5 回）は、main が 0.0367〜0.0443 ms（中央値 0.0433 ms）、P02d5 が 0.0416〜0.0459 ms（中央値 0.0434 ms）で、範囲が重なる。差は、この回の測りで見分けられる大きさより小さい
- 1 巡目の main の 2 回目と P02d5 の 2 回目は、別の作業のコンパイラ（VBCSCompiler）が同じ時に 74〜77 CPU 秒を使った回で、レイアウトの段（`layout_ms` p50、0.31 と 0.36 ms）と取りこぼしたフレーム（15 と 19）も、他の回（0.18〜0.20 ms、1〜3）より大きい。2 巡目の main の 2 回目は、別のプロセスが 4.6 CPU 秒を使った回である。この 3 回は上の範囲から外した
- 取りこぼしたフレームは、乱れの無い回で 1〜3 だった。どの回も 590 フレームのうちの数である
