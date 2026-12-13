# B10 の実装の 2 つ目: 印の子と「スクロールした」の知らせの費用

行 B10 の実装の 2 つ目（Issue #1310、PR #1317、設計書 §13.1「スクロールの組」）。Core に、スクロールする箱の印の子（`LayoutStyle.Pinned`）と `ScrollState.Scrolled` を足した。描く段の `WindowFrames.DrawNode` は全ノードが全フレームで通る所である。この PR は、スクロールする箱の子を描く所を、`DrawNode` の外のメソッドに分けた。入力の `ScrollBy` には、入力の種類を渡す引数と、知らせを配る行を足した。どちらの費用も、main と交互に測った。測定は 3 回である。1 回目は入力と描く段、2 回目と 3 回目は描く段で、2 回目と 3 回目には同じ実行ファイルを 2 つ並べた対照を入れた。どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で、排他のロック（`gate-exclusive.sh`）の下で、測定ごとに 1 回にまとめて走らせた。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'frames 600 --tree' -Runs 1 -Out tree.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'frames 600 --tree --scroll' -Runs 1 -Out scroll.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene input -Runs 1 -Out input.jsonl
```

`frames` の 2 つの場面は窓を 1 つ開き（1 回 10〜15 秒）、`input` は窓を開かない。`scene-runs.ps1` は実行を論理プロセッサ 2 に固定して優先度を高にし、CPU の負荷が 25 % 未満で 3 回続くのを待ってから走らせる。

- `frames --tree`: 1,000 個の箱が根の直下で毎フレーム動く。箱を持つ根はスクロールしないので、この PR の分岐は子を読まない。
- `frames --tree --scroll`: 同じ 1,000 個の箱をスクロールする箱に入れて止め、毎フレーム位置を変える（行 V2、`docs/benchmarks/v2-scroll.md`）。印の子は無い。この PR の分岐は、箱の 1,001 個の子のそれぞれで印を読む。
- `input`: ホイール、タッチのドラッグ、タッチパッドのパン、fling の 1 フレームの配送。どれも `ScrollBy` か `SetOffset` で位置を書く。

## 出す形

`DrawNode` は全ノードが全フレームで通る。スクロールする箱の子は、`NoInlining` のメソッド `DrawScrolled` で描く（`039b5759`）。ほかのノードの子の並びは main と同じ形で、子の印を読まない。印の子は、ほかの子の後に、平行移動を外して描く。`LayoutStyle.Pinned` は自分の bool を持たず、`Position` の byte の上位ビットに置く。

1 つ前の head（`43842581`）は、`DrawNode` の子の並びで、スクロールする箱の中でだけ子の印を読む形だった。この形では、2 回目の測定で `--tree` の描く段が base より長かった。8 巡のすべてで 1.1〜5.1 µs 長く、中央値の差は約 3 µs である。差は、印を読む分岐を消した形（`nodraw`）では base と同じになった。また `LayoutStyle` に bool を足すと `UiNode` が 600 バイトになり、大きさのテストの上限 592 を超えた（`WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds`）。`039b5759` で 2 つとも直した。`UiNode` と `LayoutStyle` の大きさは main と同じで、テストは上限の中で通る。

## 比べたビルド（3 回目の測定、出す形）

- **base:** `05139dda`（main。この PR は測る前に main をマージした）
- **base2:** base の実行ファイルの写し（同じハッシュ）。同じビルドの回ごとの揺れを見る対照
- **head:** この PR の出す形（`039b5759`）
- **prev:** 1 つ前の head（`43842581`。`DrawNode` の中で子の印を読む形）

4 つの発行の警告は 0 である。`Get-FileHash` は、base と base2 だけが同じになる。8 巡を走らせ、巡ごとにビルドの順を変えた（base, base2, head, prev / prev, head, base2, base / head, base, prev, base2 / base2, prev, base, head / base2, base, prev, head / head, prev, base, base2 / prev, base2, head, base / base, head, base2, prev）。各巡で、1 つのビルドが 2 つの場面を続けて走らせる。表の値は、8 回の幅（最小〜最大）と 8 回の中央値である。1 回の値は、600 フレームの中央値である。排他のロックの下で、上の「再現」の 2 つの `frames` の場面を走らせた。

## 描く段（µs）

| 場面 | base | base2（対照） | head（出す形） | prev |
| --- | --- | --- | --- | --- |
| `--tree` の描く段 | 42.8〜52.2（46.0） | 43.2〜52.5（46.8） | 43.3〜50.7（48.7） | 48.0〜60.4（49.4） |
| `--tree --scroll` の描く段 | 57.7〜94.1（73.5） | 58.1〜93.0（81.1） | 61.3〜76.8（67.0） | 61.3〜98.7（66.8） |
| `--tree --scroll` の layout の pass | 0.3〜0.4 | 0.3〜0.4 | 0.3〜0.4 | 0.3〜0.4 |
| `--tree` の Draw の段 | 316〜387（340） | 333〜358（343） | 323〜353（344） | 332〜360（350） |
| `--tree --scroll` の Draw の段 | 327〜373（346） | 340〜406（350） | 335〜376（359） | 339〜387（350） |

- **`--tree` の描く段:**
  - 巡ごとの head と base の差は −3.8〜+6.3 µs で、head が長い巡は 8 巡のうち 5 巡である。
  - 同じ実行ファイルの base2 と base の差は −5.8〜+5.9 µs で、head の差はこの対照の揺れの中にある。
  - 中央値は head が base より 2.7 µs 長い。その原因は分けていない（下の「説明していない値」）。
- **`--tree --scroll` の描く段:**
  - 同じ実行ファイルの base と base2 でも、中央値が 73.5 と 81.1 で 7.6 µs 違う。前の記録の「約 10 µs」（base 61.4、A 71.7）は、この場面の回ごとの揺れの大きさである。
  - V2 の記録のとおり、この場面では layout が走らず、描く段がフレームで最初にノードを読む。キャッシュに無いノードの読みが回ごとに違う。
  - head の 67.0 は、base と base2 の間の外側にあるが、幅（61.3〜76.8）は両方と重なる。速くなったとは言わない。
- **layout の pass:** どのビルドも、何もしない pass の時間である。位置を変えるフレームでは layout が走らない。
- **`--tree` の Draw の段**（描く段の後に、レンダラが表示リストを GPU に渡す段）:
  - 前の記録では base だけが約 20 µs 長かった。2 回目の測定では、同じ実行ファイルの base と base2 の中央値が 315 と 341 で 26 µs 違った。3 回目は 340 と 343 である。
  - 20 µs の差は、同じビルドの回ごとの揺れの中にある。この PR はレンダラを変えていない。

2 回目の測定（`43842581` の前の形。同じ 8 巡の順で、印を読まない形を 4 つ目のビルドにした）の描く段は次のとおりである。
- `--tree`: base 43.7〜47.8（45.5）、base2 40.4〜49.2（45.6）、その形 46.8〜50.7（48.0）、印を読まない形 40.4〜48.6（44.5）。
- `--tree --scroll`: base 64.3〜82.4（74.8）、base2 58.1〜77.5（64.3）。

この数が、上の「出す形」の理由である。

## 入力の配送（µs）

1 回目の測定の値である（base は `6cbd4ff8`、A は `ac385c1f` と同じソース、B は試して戻した形）。入力の配送のコードは、その後に変えていない。

| 値 | base | A（出す形） | B |
| --- | --- | --- | --- |
| ホイール（位置が変わる） | 0.102〜0.116（0.105） | 0.103〜0.113（0.105） | 0.103〜0.115（0.107） |
| タッチのドラッグの移動 | 0.099〜0.111（0.107） | 0.101〜0.113（0.102） | 0.102〜0.106（0.104） |
| タッチパッドのパンの更新 | 0.080〜0.097（0.082） | 0.081〜0.084（0.082） | 0.081〜0.092（0.089） |
| fling の 1 フレーム | 0.052〜0.059（0.053） | 0.054〜0.060（0.055） | 0.054〜0.061（0.060） |

どの値も base と幅が重なる。`Scrolled` に購読者がいない時に足した仕事は、引数 1 つと null の比べ 1 つである。

## 割り当て

`frames` と `input` はフレームのバイトを数えないので、割り当ては Zero-Alloc のテストで確かめた（`tests/XylemUI.Core.Tests`、ティアリングなし）。

- `PinnedScrollTests.SteadyState_WheelFramesWithAPinnedChild_RunNoLayout_AndAllocateNothing`: 印の子を持つ箱にホイールを当てて描くフレームを 1,000 回。`Scrolled` に購読者がいて、1 回につき 2 回呼ばれる。割り当ては 0 バイトで、layout は 1 回も走らない。
- 既存の `ScrollTests.SteadyState_WheelFrames_AllocateNothing` と `TouchpadPanTests.SteadyState_PanAndFling_AllocateNothing` も 0 バイトのまま通る。

## 説明していない値

`--tree` の描く段の中央値は、head が base より 2.7 µs 長い（48.7 と 46.0）。巡ごとの差は、同じ実行ファイルの対照の揺れ（−5.8〜+5.9 µs）の中にあり、結果とは言えない。原因は分けていない。

head が `DrawNode` に足した仕事は、ノードごとに 1 つの比べ（`IsScrollContainer`）だけである。子の並びは main と同じ形で、印は読まない。この 1 つの比べの費用か、コードの配置か、機械の揺れかを分けるには、perf の標本でノードあたりの命令を比べる必要がある。この PR ではそれをしていない。
