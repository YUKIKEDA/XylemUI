# B10 の実装の 4 つ目: Fluent の棒の描く費用と、つまみのドラッグの段の時間

行 B10 の実装の 4 つ目（Issue #1310、設計書 §13.1「スクロールの組」の「測ること」の 2 と 4）。Theme.Fluent に、WinUI の形のスクロールバー（`Fluent.ScrollBarOptions`）を足した。広がった棒は、溝、つまみ、両端の矢印の 4 つの片を、それぞれの描く関数で毎フレーム描く。測ることの 2 は、`frames` の 1,000 個の箱のスクロールに棒を付けた時の、描く段の時間の差である。4 は、1 万行の `VirtualFor` でつまみをドラッグするフレームの、段ごとの時間と割り当てである。どれも Windows 11 26300、Intel Core i5-13400F、NativeAOT の Release で、排他のロック（`gate-exclusive.sh`）の下で走らせた。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'frames 600 --tree --scroll --bars' -Runs 1 -Out scroll-bars.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'frames 600 --tree --list virtual --bars' -Runs 1 -Out list-bars.jsonl
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene scrollbar -Runs 1 -Out scrollbar.jsonl
```

- `frames 600 --tree --scroll --bars`: `--tree --scroll`（1,000 個の箱をスクロールする箱に入れ、毎フレーム位置を変える。`docs/benchmarks/v2-scroll.md`）の箱に、いつも出る Fluent の棒（`ScrollBarVisibility.Always`、広がった形）を付ける。テーマは暗い Fluent である。
- `frames 600 --tree --list virtual --bars`: `--list virtual` の一覧に同じ棒を付ける。
- `--bars` の場面は、60 フレームごとに棒の根を layout から隠し、次の 60 フレームで戻す。描く段の時間は、棒の有る区間と無い区間に分けて出す（`build_ms_bars_*`、`build_ms_no_bars_*`）。切り替えた直後の 2 フレームは layout が走るので、どちらにも入れない。同じプロセス、同じメモリの並びで交互に測るので、回ごとの揺れが差に入らない。
- `scrollbar`: 窓を開かない（headless）。400×600 の窓に、20 px の行が 1 万の `VirtualFor` と、いつも出る Fluent の棒を置く。つまみを押して、1 フレームに 3 px ずつ、360 フレームの周期の三角波で動かす。400 フレームの準備の後の 1,000 フレームで、入力、行を作る段と layout、フレームの 3 つの段を、別々に数える。対照として、同じオフセットの列を `SetOffset` で書き直した時の割り当ても数える（`set_layout_bytes_per_frame`）。

## 比べたビルド

- **base:** `49ad719e`（行 B10 の 3 つ目、`feat/1310-b10-scrollbar`。この PR の始まり）
- **base2:** base の実行ファイルの写し（同じハッシュ `df9bd2d4…`）。同じビルドの回ごとの揺れを見る対照
- **head:** この PR の最初の形（Core の直し、Fluent の棒、`--bars` の場面まで。ハッシュ `0f6b6b85…`、11,108,864 バイト）
- **head2:** head に、上の「棒の有る区間と無い区間」の切り替えを足した形（`3d730f3b` と同じソース）
- **head3:** head2 に、色の表引きの直し（下の「原因と直したこと」）を足した形（`3e45452c`。11,114,496 バイト）

どの発行も警告は 0 である。

## 1 回目: 棒の無い場面がこの PR で変わらないこと（µs）

base、base2、head を 6 巡、巡ごとに順を変えて走らせた。値は 6 回の幅（最小〜最大）と中央値である。1 回の値は、600 フレームの中央値である。この PR は Core の `VirtualBlock` と `LayoutEngine.Virtual` を直した（下の「Core の直し」）ので、棒の無い場面が変わらないことを確かめた。

| 場面と段 | base | base2（対照） | head |
| --- | --- | --- | --- |
| `--tree --scroll` の描く段 | 57.7〜79.8（73.2） | 67.5〜77.0（75.0） | 64.2〜76.6（70.5） |
| `--tree --scroll` の layout の pass | 0.2〜0.3 | 0.2〜0.3 | 0.3〜0.3 |
| `--tree --list virtual` の描く段 | 12.3〜13.6（12.9） | 12.3〜13.1（12.6） | 11.6〜14.0（12.6） |
| `--tree --list virtual` の layout | 6.9〜7.6（7.2） | 6.9〜7.4（7.2） | 6.8〜7.9（7.2） |

head は、どの値も base と base2 の幅の中にある。同じ回に、head で `--bars` を付けた形も走らせた。`--tree --scroll --bars` は 67.6〜114.7（81.5）、`--tree --list virtual --bars` は 18.2〜20.8（18.6）である。別のプロセスの比べでは、`--scroll` の回ごとの揺れ（base と base2 の中央値で 1.8 µs、幅で 22 µs）が差と同じ大きさなので、2 回目からは 1 つのプロセスの中で棒の有無を交互にした。

## 2 回目: 1 つのプロセスの中の棒の有無（測ることの 2、µs）

head2 と head3 を 6 巡、巡ごとに順を変えて走らせた。値は、棒の有る区間と無い区間の描く段の中央値（1 回に各約 280 フレーム）と、その差である。

| 場面 | ビルド | 棒あり | 棒なし | 差（回ごと） | 差の中央値 |
| --- | --- | --- | --- | --- | --- |
| `--tree --scroll --bars` | head2 | 77.2〜96.8 | 68.3〜90.0 | 0.1、6.8、5.0、7.8、8.9、5.7 | +6.25（7.3 %） |
| `--tree --scroll --bars` | head3 | 70.7〜101.6 | 64.6〜94.3 | −0.3、6.3、1.0、11.5、4.3、7.3 | +5.3（6.6 %） |
| `--tree --list virtual --bars` | head2 | 19.9〜23.9 | 13.0〜15.7 | 7.6、7.6、7.1、7.6、8.2、6.9 | +7.6 |
| `--tree --list virtual --bars` | head3 | 18.9〜22.7 | 13.2〜16.0 | 5.4、5.9、7.4、7.1、6.6、7.3 | +6.85 |

片を替えた試し（head2 のソースに、棒の形を選ぶ一時の環境変数を足した形。4 巡、`--tree --scroll --bars`）では、差の中央値は次のとおりだった。
- Primitives の飾りの無い棒（片はただの箱、矢印なし）: +2.85 µs（3.6 %）
- 矢印を除いた Fluent の棒: +3.95 µs
- 矢印だけ: +4.4 µs
- Fluent の棒の全部: +9.5 µs

4 巡では揺れが大きく（同じ形の回ごとの差が 0.5〜12.5 µs）、片ごとの分け方は確かでない。それでも、飾りの無い棒の分（約 3 µs）と、Fluent の描く関数の分があることは分かる。

## 原因と直したこと

head2 の `--tree --scroll --bars` を 6,000 フレーム、Visual Studio の collector で標本を取り、xperf で読んだ（`.agents/skills/cpu-profile`）。
- 描く段（`WindowFrames.Build`）のうち、棒の片の描く関数（`CallDraw` から `ScrollBarPiece.Paint`）は約 3 % だった。棒が出ているのはフレームの半分なので、棒の有るフレームでは描く段の約 6 % になる。
- `Paint` の中は、矢印の字形（`DrawingContext.DrawText` が 37 %、`GlyphText.Draw` の `LayoutText` が 15 %）が半分を占めた。次に、テーマの色を `ConditionalWeakTable` から引く `ScrollBarLooks.Of` が 22 % だった。

色の表引きは、テーマが変わった時に描き直しの Effect で 1 度だけ行い、片が覚えるようにした（`3e45452c`）。head3 の差の中央値は、head2 より 0.75〜0.95 µs 小さい（`--tree --list virtual --bars` で 0.75、`--tree --scroll --bars` で 0.95）。

残りの大半は、矢印 2 つの字形を毎フレーム文字の経路で描く費用である。表示リストは毎フレーム作り直すので、描く関数の字形は毎回、行の並びを読み、字の atlas を引き直す。

## 閾値を超えた分（説明した値）

head3 でも、`--tree --scroll --bars` の差は +5.3 µs（6.6 %）で、閾値の 5 % を約 1.6 ポイント超える。この値の内訳は次のとおりである。
- 飾りの無い棒でも約 3 µs（3.6 %）かかる。Primitives の棒の箱（根、溝、つまみ）を描く分で、Fluent の片は関わらない。
- 残りは Fluent の片の描く関数で、その半分は矢印の字形の描画である。

見た目は WinUI と同じ字形のまま残す。WinUI も、矢印を Segoe Fluent Icons の字形で描く（`controls/dev/CommonStyles/ScrollBar_themeresources.xaml` 186 行目の大きさ 8、258 行目の `FontIcon`）。2026-12-13 に、オーナーが問い 6 の案 (a) に決めた（https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7671918619）。退けた案は 2 つある。
- (b) 矢印を図形で描く: 問い 5 の決定と WinUI から外れる。
- (c) 字形を 1 度だけ並べて描く: 減るのは約 1 µs の見込みで、5 % を下回るかが分からない。

変わらない字形を描く関数が、毎フレーム atlas を引き直さないようにする仕事は、行 R12（Issue #1373）に分けた。その行の終わりの条件は、この場面の差が 5 % 以下になることである。

## 3 回目: つまみのドラッグ（測ることの 4）

head3 の `scrollbar` を 6 回走らせた。値は 6 回の幅と中央値である。

| 値 | 幅（中央値） |
| --- | --- |
| 入力の段の p50（µs） | 0.5〜0.5（0.5） |
| 行を作る段と layout の p50（µs） | 46.5〜51.5（47.1） |
| フレームの段の p50（µs） | 6.4〜7.2（6.5） |
| 入力の段の割り当て（バイト / フレーム） | 0 |
| フレームの段の割り当て（バイト / フレーム） | 0 |
| 行を作る段と layout の割り当てから、行の分を引いた残り（バイト） | 0（6 回とも同じ。総量 31,536,576 = 作った 54,751 行 × 576、1 フレームあたり 31,536.58） |
| 同じオフセットを `SetOffset` で書いた対照の、行の分を引いた残り（バイト） | 0（総量 31,537,728 = 54,753 行 × 576、1 フレームあたり 31,537.73） |
| 1,000 フレームで作った行（ドラッグ / 対照） | 54,751 / 54,753 |
| 棒の layout が走ったフレーム | 0 / 1,000 |
| つまみの長さが変わったフレーム | 0 / 1,000 |
| つまみが動いたフレーム | 1,000 / 1,000 |

- つまみの長さは変わらないので、棒の layout は 1 度も走らない。これは閾値（layout はつまみの長さが変わるフレームだけ）のとおりである。つまみは変換で動く（`ScrollBarDriver.Place`）。
- 入力とフレームの段の割り当ては 0 である。
- 閾値は、行を作るフレームは行を作る分を除いて 0 バイト、行を作らないフレームは 0 バイトである（設計書 §13.1 の測ることの 4。PR #1374 のレビューの B2 で、オーナーが推奨の (c) を選んで決定、https://github.com/YUKIKEDA/XylemUI/pull/1374#issuecomment-7842897116）。行の分を引いた残りは 0 なので、閾値を満たす。
- 行を作る段の割り当ては、`VirtualFor` が画面に入る行を作る費用である。棒の費用ではない。どちらの形も、割り当ては作った行の数のちょうど 576 倍である（31,536,576 = 54,751 × 576、31,537,728 = 54,753 × 576）。対照との 1,152 バイトの差は、対照が 2 行多く作った分である。対照の最初のフレームは、準備の後の位置から跳ぶので、ドラッグと作る行が少し違う。
- 1 行 576 バイトの内訳を、JIT の Release で一時のテストで分けた（NativeAOT では測っていない）。1 行あたり、ベンチの行で 709.9 バイト、`Box().Height(20)` だけの行で 509.9 バイトである（棒の有無で変わらない）。Scope の中で `Box().Height(20)` を作って捨てる 1 回は 237.9 バイト、行のシグナルは 48 バイトである。アプリの行のテンプレートに固有の分（`Background`、`Paint`、`Get`）が約 200 バイト（約 3 割）で、残りは Core がノードを作る分（約 238 バイト）と `VirtualBlock` が行ごとに持つ分（約 272 バイト）である。行は使い回さない（P02e の決定）。枠組みの分を減らす仕事は、行 Q32（Issue #1384）に分けた。
- head の 6 回（準備 200 フレーム）では、行を作る段の p50 が 56.1〜61.7（57.2）、割り当てが 31,531.27 だった。準備を 400 フレームにした head3 では、ドラッグの始まりの位置が違う。

## Core の直し

`scrollbar` の場面を作った時、`VirtualFor` の一覧に付けた棒が、最初のフレームで「layout されたことの無い根」の例外を出した。原因は 2 つあった。
- `VirtualBlock.Relink` が子を全部外して行と overlay だけを付け直すので、印の子（棒）が木から落ちていた。
- `LayoutEngine.ComputeVirtual` が行と overlay だけを並べ、印の子を並べなかった。

`205376bb` で、印の子を付け直し、スクロールする箱の印の子を枠に対して並べるようにした。テストは `ScrollBarTests.VirtualList_KeepsItsBar_AndTheThumbScrollsIt` である。1 回目の測定のとおり、棒の無い場面の時間は変わらない。
