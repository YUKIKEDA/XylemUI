# Q32 の 1 つ目: `VirtualFor` が行を作る時の、1 行あたりの割り当て

行 Q32（Issue #1384）の 1 つ目の PR。Core と `VirtualFor` の 4 つの直しで、行を作る時の枠組みの割り当てを減らす。行の入れ物は使い回さない（P02e の決定のまま）。直す前の内訳は [Issue #1384 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1384#issuecomment-8306658768) にある。目標値は、ページ単位で送る時に新しく現れる 1 行あたりの値で、オーナーが決めた（[オーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1384#issuecomment-8310841785)）。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
<dir>\XylemUI.E2E.exe row-bytes
```

- `row-bytes`: 窓を開かない（headless）。800×600 の箱に、20 px の行が 10 万の一覧を置く。一覧は 3 つで、`VirtualFor` の素の一覧（行 B10 の `scrollbar` の場面の行、背景を持つ高さ 20 の箱）、Primitives の Table（幅 150 の文字のセルが 2 列）、Primitives の DataGrid（幅 150 の数のセルが 2 列）である。
- それぞれ、1 フレームに 1 ページ（600 px）ずつ飛ぶ（`list`、`table`、`datagrid`）。1 フレームで 1 ページ分の行を作り、同じ数を捨てる。10 フレームで温め、次の 101 フレームの時間とバイトを数える。
- 同じことを、1 フレームに 7 px ずつ送って数える（`*_small`）。行を作るのは 3 フレームに 1 回ほどである。
- 1 行のバイト（`*_row_bytes`）は、数えたフレームのスレッドの割り当てを、そのフレームで作った行の数で割った値である。行を作らないフレームの割り当ては、各一覧の場面で 0 と測ってある。

## 比べたビルド

どれも commit から作った NativeAOT の Release である。

- **base:** `d83bcb791`（`main` の 97d3eb6ab に、この場面を足しただけ）
- **c1:** `b4fd7f3dc`（直し 1: ノードの片付けを、クロージャを作らずに登録する）
- **c2:** `cff7118cf`（直し 2: effect の依存の配列を 1 要素から始める）
- **c3:** `75afcf25a`（直し 3: 箱の影と `Show` の入り方を、`NodeVisual` の稀な欄へ移す）
- **c4:** `55591e5f3`（直し 4: `VirtualFor` の行の scope を、クロージャを作らずに作る）

## 1 行あたりのバイト（NativeAOT）

この PC（共用の開発機）で、上の commit から作ったビルドを 1 回ずつ回した。バイトは回によらず同じである。commit の本文の値は、割り当ての場所ごとに数える作業用のコードを入れたビルドの物で、base から c3 で 8 B 多い。

| 場面 | base | c1 | c2 | c3 | c4 | 目標（決定） |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `list` | 574 | 486 | 486 | 446 | 342 | 350 以下 |
| `list_small` | 528 | 440 | 440 | 400 | 296 | — |
| `table` | 8,163 | 7,803 | 7,419 | 7,419 | 7,315 | 6,500 以下 |
| `table_small` | 8,016 | 7,656 | 7,272 | 7,272 | 7,168 | — |
| `datagrid` | 9,934 | 9,494 | 9,206 | 9,206 | 9,102 | 8,000 以下 |
| `datagrid_small` | 9,736 | 9,296 | 9,008 | 9,008 | 8,904 | — |

- **c1（−88 B、Table −360 B、DataGrid −440 B）:** `Elements.Own`、組んだ文字の中の物の片付け、`ElementExtensions` のスパンの留めを外す片付けが、ノードごとにクロージャとデリゲート（1 個 88 B）を作っていた。片付けの項目（`CleanupEntry`）に、木とノードを受け取る `static` な関数を持たせた。
- **c2（Table −384 B、DataGrid −288 B）:** Table の 1 行の effect 7 個のうち 5 個、DataGrid の 7 個のうち 5 個は、signal を 1 つだけ読む（作業用の数で数えた）。依存の配列は 4 要素（120 B）から始まっていた。1 要素（48 B）から始め、足りなければ 4 にし、後は倍にする。一覧の行には effect が無いので変わらない。
- **c3（一覧 −40 B）:** 背景だけを持つ箱の `NodeVisual` が 208 B から 168 B になった。影と `Show` の入り方の 5 つの欄は、どれかを持つノードだけが作る稀な欄（`NodeRareLook`、80 B）へ移した。Table と DataGrid の行の箱は `NodeVisual` を作らないので変わらない。
- **c4（−104 B）:** `VirtualBlock.Make` が、行の scope の本体にするクロージャと、それを持つデリゲートを、行ごとに作っていた。ブロックに 1 つのデリゲートを持たせ、作っている行をフィールドで渡す。`Make` の前後でフィールドを保って戻すので、行の描画が別の `VirtualFor` の行を作っても崩れない。

一覧は目標に届いた。Table と DataGrid は届いていない。残りの大半は、セルの中身と effect の最初の実行（1 行に約 2.6〜3.9 KB）と、文字の組み（約 2.4 KB）である。DataGrid の行のコードを #2512 が変えている最中なので、この 2 つは行 Q32 の 2 つ目の PR で扱う。

## 時間

フレームの時間は、Intel N100 で base と c4 を比べる（`.dev/night/a754-q32-rows`）。この PC は、ほかの作業と共用なので時間は使わない。結果が出たら、ここに書き足す。
