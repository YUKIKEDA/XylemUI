# B10 の実装の 2 つ目: 印の子と「スクロールした」の知らせの費用

行 B10 の実装の 2 つ目（Issue #1310、PR #1317、設計書 §13.1「スクロールの組」）。Core に、スクロールする箱の印の子（`LayoutStyle.Pinned`）と `ScrollState.Scrolled` を足した。描く段の `WindowFrames.DrawNode` は全ノードが全フレームで通る所で、この PR は子の並びに分岐を 1 つ足した。入力の `ScrollBy` には、入力の種類を渡す引数と、知らせを配る行を足した。どちらの費用も、main と交互に測った。どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で、排他のロック（`gate-exclusive.sh`）の下で 1 回にまとめて走らせた。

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

## 比べたビルド

- **base:** `6cbd4ff8`（main。`git merge-base HEAD origin/main`。この PR は測る前に main をマージした）
- **A:** この PR の出すコード（ソースは `ac385c1f` と同じ。`DrawNode` の子の並びは、スクロールする箱の中でだけ子の印を読む。マージの `45557637` に、`2406204f` の 3 つのファイルと、`DrawNode` を `de9d7a63` の形に戻した `WindowFrames.cs` を置いて発行した）
- **B:** 試して戻した形（`21953c13` の `DrawScrolled`）。スクロールする箱の子を `DrawNode` の外の `NoInlining` のメソッドで描き、スクロールしない箱の並びは main と同じ形にする

3 つの発行の警告は 0 で、実行ファイルの `Get-FileHash` はどれも違う。6 巡を、巡ごとにビルドの順を変えて走らせた（base, A, B / B, A, base / A, B, base / base, B, A / B, base, A / A, base, B）。各巡で 1 つのビルドが 3 つの場面を続けて走らせる。表は 6 回の幅（最小〜最大）と、6 回の中央値である。`frames` の値は 600 フレームの中央値、`input` は 21 標本の中央値である。

## 描く段（µs）

| 場面 | base | A（出す形） | B（戻した形） |
| --- | --- | --- | --- |
| `--tree` の描く段 | 41.0〜47.4（中央値 45.6） | 42.5〜48.7（47.1） | 42.6〜49.0（46.2） |
| `--tree --scroll` の描く段 | 51.2〜89.4（61.4） | 58.5〜83.6（71.7） | 55.5〜77.9（70.5） |
| `--tree --scroll` の layout の pass | 0.2〜0.4 | 0.3〜0.4 | 0.2〜0.3 |

- `--tree` では 3 つの幅が重なる。スクロールしない箱は子の印を読まない。
- `--tree --scroll` の描く段は、どのビルドでも回ごとに 50〜90 µs と大きく動く。V2 の記録のとおり、この場面では layout が走らず、描く段がフレームで最初にノードを読むので、キャッシュに無いノードの読みが回ごとに違う。巡ごとの base と A の組は、(59.3, 83.6)、(89.4, 58.5)、(51.2, 70.8)、(82.6, 72.2)、(61.7, 74.6)、(61.0, 71.2) で、base が短い巡が 4 つ、A が短い巡が 2 つである。中央値は A が約 10 µs 長いが、差は幅（約 30 µs）の中にあり、結果とは言えない。この差を決めるには、同じビルドを 2 つ並べた対照の回と、もっと多くの巡が要る。この PR ではそれを測っていない。
- layout の pass は、どのビルドも何もしない pass の時間（0.2〜0.4 µs）である。位置を変えるフレームでは layout が走らない。
- B は A より速くなかった（`--tree` は幅が重なり、`--scroll` は A と幅が重なる）。速さの幅の中の差は出さないので、B を戻して A を出す（`.cursor/rules/bench.mdc`）。

## 入力の配送（µs）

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

`--tree` の Draw の段（描く段の後、レンダラが表示リストを GPU に渡す段）は、base が 311〜336 µs、A が 293〜314 µs、B が 302〜313 µs で、base だけが約 20 µs 長い。この PR はレンダラを変えておらず、`--tree` の描く段の分岐も子を読まない。同じビルドを 2 つ並べた対照の回を走らせていないので、この差が機械の状態か、コードの配置か、ほかの原因かは分けていない。`--tree --scroll` の Draw の段は、base 314〜377 µs、A 313〜359 µs、B 318〜327 µs で、幅が重なる。
