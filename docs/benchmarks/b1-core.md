# B1 の 1 本目: Core の擬似状態 Checked、Tab で止まらないノード、無効のままのフォーカス、チェックできる状態

行 B1 の Core の部分（Issue #996 の 5 本のうち 1 本目、PR #997 の問い 30）。設計書 §13.1 の、チェックの見た目（`.Checked(PaintStyle)`）、`.TabStop(bool)`、`.FocusableWhenDisabled()`、`SemanticsStates.Checkable` を入れ、`OnActionsOf<TAction>` を公開にした。擬似状態 Checked の置き場所は、PR #997 の問い 6 の (b) である: `UiNode` の `IsAttached` と `RouteWatched` を 1 バイトのビットにまとめ、`Pseudo` を `ushort` にした。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene input -Runs 1 -Out input.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene readers -Runs 1 -Out readers.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'frames --tree --hover' -Runs 1 -Out frames.jsonl
dotnet publish samples/Todo -c Release -r win-x64 -o <dir> -p:IlcGenerateMapFile=true
```

`input` と `readers` はウィンドウを開かない。`frames --tree --hover` はウィンドウを 1 つ開く。`scene-runs.ps1` は、実行を論理プロセッサ 2 に固定して優先度を高にし、CPU の負荷が 25 % 未満で 3 回続くのを待ってから走らせる。

比べたビルドは 3 つ:

- **base:** `c6ae3103`（origin/main）
- **pack:** base に、`UiNode` の 2 つのフラグのビット化と `PseudoState` の 16 ビット化だけを足したもの（このブランチの 1 つ目のコミット）
- **head:** このブランチの先頭

各ラウンドで、ビルドの順を逆にしながら交互に走らせた。数字は、各実行の p50 を並べた中央値である。

## 大きさ

Release ビルドで `Unsafe.SizeOf` と、1 個を作ったときの割り当てのバイト数を数えた。

| 型 | base | head | 上限（`Sizes_NodeAndLooks_StayWithinTheirBounds`） |
| --- | ---: | ---: | ---: |
| `UiNode` | 592 | 592 | 592 |
| `PaintStyle` | 96 | 96 | 104 |
| `PseudoStyles` | 344 | 344 | 344 |
| `RareStyles`（ノードの見た目に Open・DragOver・Checked のどれかがある時だけ作る） | 224 | 328 | — |
| `NodeInput`（入力の設定があるノードだけが持つ） | 112 | 120 | — |

問い 6 の (a)（`Pseudo` を `ushort` にしてフラグを `bool` のまま残す）を 1 バイト足して試すと、`UiNode` は 600 B になった。(b) は 592 B のままである。

## 時間（ウィンドウなし）

S5（ビット化だけの前と後）は 4 ラウンド、最後の 3 つのビルドの比較も 4 ラウンドで測った。

| 場面（µs、p50 の中央値） | S5 base | S5 pack | base | pack | head |
| --- | ---: | ---: | ---: | ---: | ---: |
| ホバーの変化（`us_per_hover_change_p50`） | 0.202 | 0.219 | 0.220 | 0.201 | 0.214 |
| 同、スコープの中（`us_per_hover_change_scoped_p50`） | 0.213 | 0.203 | 0.214 | 0.205 | 0.226 |
| 10,101 ノードの Tab（`us_per_tab_10101_nodes_p50`） | 159.5 | 159.6 | 164.1 | 158.8 | 164.7 |
| 10,101 ノードの無効の切り替え（`us_per_disabled_change_10101_nodes_p50`） | 192.1 | 218.2 | 199.2 | 211.4 | 211.7 |

- **ホバーの変化:** S5 では pack が 4 回とも base より 17 ns ほど遅かった。ところが、同じ道を通るスコープの中の場面では逆に速く、後の 3 ビルドの比較では pack が base より速い。差は、ビルドをまたいで向きが変わる大きさであり、ビット化による費用とは読めない。
- **Tab:** 3 つのビルドの差は、同じビルドの実行の間の幅（base で 157.6〜169.6）の中にある。head の Tab は、止まらないノードと、無効のままフォーカスを取るノードを見るための分岐を、フォーカスできるノードごとに 1 つ足した。
- **無効の切り替え:** base の 4 回は 161.5〜212.7 と広く、pack と head の 4 回（147.9〜228.5）と重なる。head は無効にしたノードからフォーカスを外す前に、印のあるノードの数を 1 回読むだけである。

`readers`（経路を見る読み手、KM3）は S5 で base と pack を比べた。フレームあたりの割り当ては変わらず（641.776 B と 753.776 B）、時間の中央値の差は 0.5 µs 以内である。

## 時間（ホバーのフレーム、ウィンドウあり）

3 つのビルドを交互に 3 ラウンド走らせた（各 600 フレーム、60 Hz）。測る前に、ほかの worktree のビルドとテストが終わるのを待ち、`dotnet build-server shutdown` でコンパイラのサーバーも止めた。

| ms（p50 の中央値） | base | pack | head |
| --- | ---: | ---: | ---: |
| CPU のフレーム（`cpu_frame_ms_p50`） | 0.705 | 0.713 | 0.721 |
| 同 p95 | 0.852 | 0.847 | 0.877 |
| 入力（`input_ms_p50`） | 0.0114 | 0.0111 | 0.0114 |
| 描画（`draw_ms_p50`） | 0.303 | 0.310 | 0.312 |
| 表示（`present_ms_p50`） | 0.305 | 0.308 | 0.315 |

head の CPU のフレームは base より 0.016 ms 長いが、head の 3 回（0.698〜0.825）は base の 3 回（0.700〜0.719）と重なり、差は実行の間の幅の中にある。描画は、見た目のあるノードごとに Checked の分岐を 1 つ通る。

このほかに 2 回、同じ場面を測った。どちらの回の数字も表には入れていない。

- **1 回目（4 ラウンド）:** 測っている間に、ほかの worktree のビルドとテストを止めていなかった。続けて走った 3 回が乱れた: pack の 1 回は直後の負荷が 99 % で、head の 2 回は 60 Hz のフレームを 228 回と 273 回落とした。それでも、CPU のフレームの p50 の 4 回の中央値（base 0.887 ms、pack 0.843 ms、head 0.800 ms）で、head は base より遅くなかった。
- **2 回目（2 ラウンド）:** head の 1 回を捨てた。この回だけが、CPU のフレームの p50 が 1.09 ms、フレームの取りこぼしが 25 回と、ほかの回（0.69〜0.77 ms、1〜2 回）から外れた。実行中の上位のプロセスには `VBCSCompiler` の 73.9 s が出たが、これはそのプロセスの起動からの合計であり、実行中に使った量ではない。`scene-runs.ps1` は、最初の読み取りに無いプロセスを 0 から数える（別の課題として扱う）。

## NativeAOT

`samples/Todo` を base と head から発行した。どちらも警告は 0 件である。

| | base | head |
| --- | ---: | ---: |
| `Todo.exe` | 5,965,824 B | 5,968,384 B（+2,560 B） |
| ILC のマップの合計 | 3,045,750 B | 3,047,378 B（+1,628 B） |

マップの差の大きいもの: `WindowInput.PressStart`（+252）、`WindowFrames.DrawResolved`（+228）、`FocusManager.FocusableWhileDisabled`（+171）、`FocusFromPress`（+143）、`LoseIfDisabled`（+133）、`Next`（+124）、`UiTree.FreeSubtree`（+110）、メタデータ（+103）。`Lose` の本体は `LoseFrom` に移っただけで、大きさは同じ（358）である。

`OnActionsOf<TAction>` を公開にしても、コードの大きさは変わらない。Todo は Primitives を通じて `OnActionsOf<MenuAction>` と `OnActionsOf<TextAction>` を使っており、そのラムダの本体は base でも head でも 137 B である。違うのは、コンパイラが付けるクロージャの番号（`DisplayClass87` が `DisplayClass90` になった）だけである。

## 正しさ

- **Core（`KeyFocusTests` に 11 件、`ElementsTests` に 1 件、`WindowInputTests` の大きさの上限。`XylemUI.Core.Tests`）:**
  - Checked の見た目は、ホバー・押下・開いた状態・無効の見た目の下に重なり、ドラッグが上にある時と 3 つのフォーカスの状態の見た目の下にも重なる
  - 公開の `.Checked(PaintStyle)` は、範囲の外の不透明度を拒み、前の見た目を残す
  - ノードに Checked の見た目がある時だけ、擬似状態 Checked が付く
  - `.TabStop(false)` のノードを Tab は飛ばすが、押下と `Focus` ではフォーカスが移る。そのノードからの Tab は順の続きへ進む
  - 止まるノードが 1 つもない時、Tab は動かない
  - Tab で止まらないノードも、同じ `TabIndex` の中の位置を持ち、そこからの Tab と Shift+Tab は順の続きへ進む
  - `.FocusableWhenDisabled()` の無効のノードは、押下・Tab・`Focus` でフォーカスを取る。自分のハンドラは呼ばれず、キーは無効でない祖先のハンドラへ届く
  - フォーカスを保つのは自分の印による無効の時だけで、祖先が無効にすると外れる
  - 印のあるノードは 1 回だけ数え、ノードを解放すると数から外す。印のある子孫を持つ部分木を取り除くと、その数だけ減る
  - 1 バイトにまとめた 2 つの印は互いを変えない。経路を見られているノードは、部分木を外して付け直しても、見られたままである
  - `RareStyles` は 328 B、`NodeInput` は 120 B を超えない
  - Checked、Tab で止まらないノード、無効のままのフォーカスの定常状態は割り当てがない
- **Testing（`ActionAvailabilityTests` に 1 件）:** Tab で止まるかどうか、無効のままフォーカスを取るかどうか、その祖先の無効を変えると、フォーカスを動かす動作の「実行できる」が読み直される
- **Desktop（`AccessibilityTests` に 2 件、`UiaTests` に 2 件、`ImeTests` に 1 件）:**
  - 無効のままフォーカスを持つ文字の欄は、その間 IME をつながず、打った文字を受けない。有効に戻すと、またつなぐ
  - AccessKit の節の toggled は、Mixed、Checked、Checkable の順に決まる（Checkable だけなら false、Checkable と Mixed なら mixed、どれも無ければ書かない）
  - Checkable は Checked と並んで状態に届く
  - 無効のままフォーカスを取ったノードは、支援技術から無効で、かつフォーカスがあると見える
  - Windows の UI オートメーションで、Checkable のボタンは、チェックがない時に Toggle が Off で Invoke を持たず、チェックがある時に On になる。Checkable でないボタンは Toggle を持たず、Invoke を持つ
- **ミューテーション:** 最初に 19 個、PR #1042 のレビューの後に 4 個の変異を入れ、関わるテストのクラスを流した（Debug）。最初の 19 個のうち 18 個と、後の 4 個の全部を検出した。そのうち 1 個は、最初の書き方がビルドできなかった（CA1822）ので、書き直してから検出した。生き残った 1 個は次のとおり:
  - Tab の歩きが無効のノードの下へ降りる（`enabled &&` を外す）: 無効のノードの子は必ず無効で、親も無効なので、どれも訪問の条件を満たさない。結果は同じで、変わるのは無効の部分木を歩く手間だけである（等価な変異）
