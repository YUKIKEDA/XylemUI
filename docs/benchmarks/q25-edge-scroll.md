# Q25: 端の自動スクロールは、箱が端に着いたらフレームを頼むのをやめる

行 Q25（Issue #1241）。アプリ内のドラッグをスクロールの箱の外に止めたままにすると、箱が端に着いた後も `WindowInput.AdvanceDragScroll` が毎フレーム true を返し、`WindowFrames` が次のフレームを頼み続けていた。ボタンを押している間、60 fps でフレームが回り、ヘッドレスのテストの `PumpAndSettle` は終わらなかった。ListBox の囲んで選ぶ時の端のスクロール（`ScrollBand`）も同じで、端に着いても tick を続けていた。

直した形: 箱を動かせなかったフレーム（端に着いた）で、ドラッグは時計を止めて false を返し、囲みは tick を終える。Flutter 3.47.8 の `EdgeDraggingAutoScroller` も、新しい位置が今の位置と 1 未満しか違わなければ止まる（`packages/flutter/lib/src/widgets/scrollable_helpers.dart` 308〜310 行目）。ポインタが動けば、ドラッグは `Retarget` の後の次のフレームで、囲みは `UpdateBand` で、時計をまた始める。囲みの最初の tick（前の tick からの時間が 0）は、動かさずに続ける。

## テスト

- `DragDropTests.Drag_HeldPastTheEdge_StopsAskingForFrames_AtTheEnd`（Desktop）: ボタンを押したまま箱の下に置き、`PumpAndSettle` が終わり、箱が端（900）にある
- `ListBoxTests.RubberBand_HeldPastTheEnd_StopsThere_AndSettles`: 囲みを一覧の下に置いたまま `PumpAndSettle` が終わり、一覧は端（1,800）で、最後の行が選ばれる
- `ListBoxTests.Drag_OutsideCancelledOrInPlace_AsksNothing`: PR #1235 では、一覧の横へ出してこの不具合を避けていた。一覧の下へ戻し、押したまま settle する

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
