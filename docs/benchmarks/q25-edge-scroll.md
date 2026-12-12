# Q25: 端の自動スクロールは、箱が端に着いたらフレームを頼むのをやめる

行 Q25（Issue #1241）。アプリ内のドラッグをスクロールの箱の外に止めたままにすると、箱が端に着いた後も `WindowInput.AdvanceDragScroll` が毎フレーム true を返し、`WindowFrames` が次のフレームを頼み続けていた。ボタンを押している間、60 fps でフレームが回り、ヘッドレスのテストの `PumpAndSettle` は終わらなかった。ListBox の囲んで選ぶ時の端のスクロール（`ScrollBand`）も同じで、端に着いても tick を続けていた。

直した形: 箱を動かせなかったフレーム（端に着いた）で、ドラッグは時計を止めて false を返し、囲みは tick を終える。前のフレームと同じ時刻のフレーム（経過が 0）は、動かさずに続ける（PR #1245 のレビューの B2: 前は経過 0 の `ScrollBy` が動かないのを端と取り違え、途中で止まった）。止まっている間に、ポインタが箱の端の外へ動くと、ドラッグはフレームを頼む（同じレビューの B1: 像の無いドラッグでは、動きがフレームを頼まず、時計が再開しなかった）。囲みは、ポインタの動きの `UpdateBand` が tick を足し直す。Flutter 3.47.8 の `EdgeDraggingAutoScroller` も、新しい位置が今の位置と 1 未満しか違わなければ止まる（`packages/flutter/lib/src/widgets/scrollable_helpers.dart` 308〜310 行目）。ポインタが動けば、ドラッグは `Retarget` の後の次のフレームで、囲みは `UpdateBand` で、時計をまた始める。囲みの最初の tick（前の tick からの時間が 0）は、動かさずに続ける。

## テスト

- `DragDropTests.Drag_HeldPastTheEdge_StopsAskingForFrames_AtTheEnd`（Desktop）: ボタンを押したまま箱の下に置き、`PumpAndSettle` が終わり、箱が端（900）にある
- `ListBoxTests.RubberBand_HeldPastTheEnd_StopsThere_AndSettles`: 囲みを一覧の下に置いたまま `PumpAndSettle` が終わり、一覧は端（1,800）で、最後の行が選ばれる
- `DragDropTests.Drag_StoppedAtTheEnd_StartsAgainPastTheOtherEdge_AndEndsOnce`（Desktop）: 端で止まった後、ポインタを反対の端の外へ動かすと、また動き出す。離すと、ドロップが届き、`Ended` が 1 回走り、`DragOver` が消える
- `DragDropTests.Drag_AFrameAtTheSameTime_KeepsTheEdgeScrollGoing`（Desktop）: 10 ms、0、10 ms のフレームで 10 動く（経過 0 のフレームで止まらない）
- `ListBoxTests.RubberBand_StoppedAtTheEnd_StartsAgainPastTheOtherEdge`: 囲みも、端で止まった後に反対の端の外でまた動き出す
- `ListBoxTests.Drag_OutsideCancelledOrInPlace_AsksNothing`: PR #1235 では、一覧の横へ出してこの不具合を避けていた。一覧の下へ戻し、押したまま settle する

## 端に着いた後のフレームの数

- 直す前: ボタンを押したまま箱の外に置くと、端に着いた後も、ドラッグは毎フレーム次のフレームを頼んだ。Issue #1241 の再現（高さ 200 の箱、中身 2,000、`Pump(16 ms)` を 400 回）では、400 回目まで `HeadlessApp.FramePending` が true だった
- 直した後: 端まで動かしたフレームの次のフレームで、`ScrollBy` が動かずに止まり、その後は頼まない（コードの読みでは、端に着いてから 1 フレーム）。テストの `PumpAndSettle` は、押したまま終わる（直す前の形に戻した変異では、`PumpAndSettle` が 1,000 回の上限に届いて落ちた）
- 囲みの tick も同じで、端に着いた次の tick で終わる

## ほかの自動の動き

- タッチのフリング（`WindowInput.AdvanceFlings`）は、範囲で位置が切られたフレームで止まる（`WindowInput.Drag.cs` の `Step`、Flutter の `BallisticScrollActivity` と同じ）。端でフレームを頼み続けることはない（コードを読んで確かめた。この行は変えていない）
- 囲みのスクロールを止める形は、Issue #1241 が「確かめる」とした所を、作者が同じ不具合として直したもので、オーナーの決定ではない

## 時間（NativeAOT、Release、`listbox`、3 回ずつ）

`listbox` の場面を、base（origin/main `4e720592`）・Q24（行 Q24 の head）・Q25（`8334cc78`）で、base、Q24、Q25、Q25、Q24、base、base、Q24、Q25 の順に走らせた（14:00 頃）。どの回も場面の長さは 1.5〜1.6 秒だった。バイトは、Q24 が直した落とす歩のほかは同じだった。

| 歩（µs、3 回の最小〜最大） | base | Q25 |
| --- | ---: | ---: |
| 囲みの端の自動スクロール、残りの段 | 9.2〜9.8 | 6.5〜7.0 |
| 囲みの端の自動スクロール、計 | 13.2〜14.1 | 10.6〜11.4 |
| 同じ（行を 1 つ作る）、計 | 19.9〜21.2 | 17.1〜18.4 |
| ドラッグ中の移動（場所が変わる）、計 | 7.1〜7.8 | 7.1〜7.1 |

- 囲みの端の自動スクロールの歩は、入力の段でアニメーションの tick が一覧を動かし、残りの段の `RunFrame` が同じ時刻にもう一度 tick する（`docs/benchmarks/b4b-listbox.md`）。前は、2 回目の tick も 0 だけスクロールして `UpdateBand` で囲みを置き直し、選択を書き直していた。今は、前の tick からの時間が 0 の tick は何もしないので、残りの段が約 3 µs 短い。選択を書くのは 1 回目の tick で、場面の確かめ（`CheckEdge`: 一覧が動き、20 行より多く選ばれた）は通った。行の高さが作ってから変わる一覧では、作った後の位置での囲みの選び直しは次の tick（16 ms 後）になる
- ほかの歩で base と範囲が重ならなかったのは、行を作る 2 つの歩で、どちらも Q25 が短い（下で行を 1 つ作る: base 17.2〜17.4、Q25 16.7〜17.1。見出しを残さない一覧の下で行を作る: base 18.6〜18.8、Q25 17.0〜18.5）。どちらの歩も Q25 の変更（ドラッグと囲みの端のスクロール）を通らない。機械語が同じ 2 つの実行ファイルでも 10 % 前後の開きが出ること（`docs/benchmarks/b4e-move.md` の「base との比べ」）と同じ大きさで、何が違うかは分けていない

## 実行ファイル

`XylemUI.E2E` の NativeAOT の実行ファイルは、base も Q25 も 9,987,072 B だった。publish の警告は 0。
