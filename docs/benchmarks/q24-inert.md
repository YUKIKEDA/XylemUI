# Q24: 閉じるポップアップの根を、入力の部分を作らずに inert にする

行 Q24（Issue #1239）。ポップアップが閉じ始める時、`OverlayPopupHost.BeginClose` が `UiTree.SetInert(popup.Root, inert: true)` を呼ぶ。印は `NodeInput.Inert` にあったので、入力の部分を持たない根（CalendarDatePicker のポップアップの根、ドラッグの像の根）には、`UiTree.InputOf` が `NodeInput` を作っていた（1 つ 120 B）。印を `UiNode` の旗のバイト（`IsAttached` と `RouteWatched` と同じバイト）のビット 2 に移した。`NodeInput.Inert` と、`HitTestInvisible` と `Inert` をまとめていた `NodeInput.TakesNoPointer` は消した。描く時の walk（`WindowFrames.DrawNode`）は `node.IsInert || input is { HitTestInvisible: true }` を、フォーカスの検査（`FocusManager.CanFocus`）は `a.IsInert` を読む。`UiNode` の大きさは変わらない（空いていたビットを使う）。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene datepicker -Runs 1 -Out datepicker.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene listbox -Runs 1 -Out listbox.jsonl
```

どちらの場面もウィンドウを開かない。base は origin/main（`4e720592`）、head は `f1ecf289`（後のコミットはテストだけ）。NativeAOT の Release で、論理プロセッサ 2 に固定して走らせた。排他のロック（`.dev/gate-exclusive.sh`）を持って走らせたかは分からない。PR #1244 の本文、Issue #1239、この記録、git の履歴のどれにも書かれておらず、測った時の記録（`.dev/logs/`）も残っていない（PR #1244 のレビューの指摘、2026-12-13 に確かめた）。

## 割り当て

| 歩 | base | head |
| --- | ---: | ---: |
| CalendarDatePicker を閉じるキーの段（1 日、範囲、日を空の箱の 3 つの場面） | 248 B | 128 B |
| ListBox の並べ替えのドラッグを落とす歩 | 120 B | 0 B |

- 1 回目（13:54 頃、`datepicker` と `listbox` を base と head で A B B A A B、3 回ずつ）。3 回とも同じバイトだった
- datepicker の残りの 128 B は、開くボタンの a11y の情報 `AccessibilityInfo`（record class）で、開閉のたびに効果が新しく作る（`docs/benchmarks/b12-datepicker.md` の「閉じる時の 248 B」）。この行は変えていない
- ListBox の落とす歩の 120 B は、ドラッグの像の根の `NodeInput` だけだった（`docs/benchmarks/b4e-move.md`）。0 B になった

## 時間

描く時の walk の検査が、ノードの入力の部分の旗から、ノードの旗のバイトのビットに変わった（walk はどちらもノードごとに読む）。`listbox` の場面（描く段を「残り」に含む）を、base・Q24・Q25（行 Q25 の head、同じ回に測った）で base、Q24、Q25、Q25、Q24、base、base、Q24、Q25 の順に 3 回ずつ走らせた（2 回目、14:00 頃）。どの回も場面の長さは 1.5〜1.6 秒で、同じ状態だった。

| 歩（残りの段、µs、3 回の最小〜最大） | base | Q24 |
| --- | ---: | ---: |
| 下（作った行の中） | 3.6〜3.7 | 3.6〜3.6 |
| 囲みを動かす | 4.6〜4.9 | 4.7〜4.7 |
| 見出しが入れ替わらないスクロール | 5.5〜6.1 | 5.9〜6.0 |
| ドラッグ中の移動（場所が変わる） | 4.2〜4.6 | 4.2〜4.6 |
| CheckRow の Space | 0.8〜0.9 | 0.9〜0.9 |

どの歩も範囲が重なった。1 回目の `listbox` の head の 3 回目は、場面の長さが 2.4 秒（ほかは 1.4〜1.7 秒）で、ほとんどの段が 2 倍前後だったので、2 回目を同じ状態の回として取った。

## 実行ファイル

`XylemUI.E2E` の NativeAOT の実行ファイルは、base も head も 9,987,072 B だった。publish の警告は 0。
