# B5 の 9a: Fluent の NavigationView と BreadcrumbBar

行 B5 の実装の 9a（Issue #1258）の測定です。設計書 §13.1「ナビゲーションの組」の「測ること」の 8（BreadcrumbBar の分）と 9（NavigationView の分）を測りました。

- 8: `Fluent.BreadcrumbBar` を 1,000 個作る時間と割り当てと、生きている Scope。PipsPager は、9b（PR #1610）の分として下に書きます
- 9: NativeAOT の実行ファイルの増分（`samples/Navigation` の前後。ILC の map で内訳）

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene theme-follow -Runs 3 -Out theme.jsonl
dotnet publish samples/Navigation -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <after>
python -I benchmarks/XylemUI.E2E/mapgroups.py <before>.map.xml <after>.map.xml "shared=^(Metadata|ResourceData|ArrayOfFrozenObjects|StackTraceMethodMapping|GenericTypesHashtable|ExternalReferencesTable|TypeMetadataMap|InterfaceDispatchCellSection|TypeGenericDictionary|WritableData|\w+Map|\w+Hashtable) " "crumb=Breadcrumb" "look=Theme_Fluent.*Navigation|Navigation.*Theme_Fluent" "part=Navigation" "labels=ScrollLabel|ScrollMark|Annotat|PlaceLabel|LabelCell|AlignLabel|ArraySortHelper" "scrollbar=ScrollBar|Annotated|ScrollLabel|GlyphText" "grid=LayoutEngine|Grid|Track|LayoutAlgorithm" "scroll=Scroll" "motion=Animation|Tween|Transition|Easing|Keyframe|Timeline|Spring" "icons=Icon" "states=PseudoStyles|PaintStyle|PressedStyle|HoveredStyle|DisabledStyle|FocusVisibleStyle|StatesOf|GroupStyle|GroupHover" "menu=Menu|Flyout|Tooltip|Splitter|Divider|FocusRing|ButtonLooks" "core=XylemUI_Core" "xylem=XylemUI"
```

- 後は d2c9b30c（ブランチ `feat/1258-navigation-fluent` に main の 2eb69f5a を取り込んだ版）、前は 2eb69f5a です。どちらも、ルートの関数を 1 つのバッチで走らせる #1621 を含みます。
- どちらも、subgrid（#1543、7c4a9787）が入る前の版です。subgrid は Grid の layout のコードを増やすので、その後の main では、大きさが変わります。
- 2026-12-23 に測りました。.NET SDK 10.0.404 です。

## 8. 1,000 個を作る費用

`benchmarks/XylemUI.E2E/ThemeFollowCost.cs` に `breadcrumb_` を足しました。幅 160 の `Fluent.BreadcrumbBar` を 1,000 個作ります。項目は「A」「B」と番号の 3 つで、番号が今の場所です。10 個目ごとに Disabled にします。窓は 1,920 × 1,600 で、GPU は使いません。部品は、アプリの作り方と同じく、1 つのバッチの中で作ります。

| 1,000 個（31 回） | 値 |
| --- | ---: |
| 作る時の割り当て（中央値） | 35,807,576 B |
| 1 個あたり | 35,808 B |
| 生きている Scope | 38,001 |

**時間（1,000 個、31 回の中央値。3 回走らせた範囲）:**

| | 値 |
| --- | ---: |
| 作る時間 | 177.9〜193.8 ms（1 個あたり 0.18〜0.19 ms） |
| 最初のフレーム | 57.5〜66.2 ms |

- 2026-12-24 の 04:02〜04:05 に、d2c9b30c の exe を、論理プロセッサ 1 つに固定し、高い優先度で、無人で走らせました。始める前の PC の負荷は 1〜8 % です。2 回目は、走っている間にほかのビルド（CPU 時間で 6 秒ほど）が重なり、一番遅い値になりました。
- この時の割り当ては 35,806,592〜35,806,648 B で、上の表の値と約 1 KB（0.003 %）違います。この差の理由は調べていません。
- #1614 を直す前の版（ca68dbfa）で部品をバッチの外で作った時は、中央値で 2.28 秒と 2.38 秒でした（2 回分。昼に測ったので、比べる値としては粗い）。

### Effect の走った回数

`HeadlessApp` のルートの関数で部品を n 個作り、列に付けました（JIT の Release。数えるための使い捨ての変更を当てた版）。回数は、機械の速さで変わりません。

| 部品 | 直す前（cef266de） n=100 | 同 n=200 | d2c9b30c n=100 | 同 n=200 | 同 n=1,000 |
| --- | ---: | ---: | ---: | ---: | ---: |
| `Fluent.BreadcrumbBar` | 33,100 | 126,200 | 3,602 | 7,202 | 36,002 |
| `Fluent.NavigationView` | 110,550 | 431,100 | 5,102 | 10,202 | — |

1 個あたり、BreadcrumbBar は 36 回、NavigationView は 51 回で、部品の数に比例します（2 回は、部品の数によりません）。

## 印の動きの段（`navigation-fluent`）

項目 10 個のビューで、帯の下線（600 ms）と、左の印（100 ms）を動かしました。値は、動きのフレームの分です。

| | 帯（上の形） | ペイン（左の形） |
| --- | ---: | ---: |
| 測った動きのフレーム | 1,178 | 217 |
| そのうち layout が走った回数 | 0 | 0 |
| 動きのフレームの割り当て | 0 B | 0 B |
| 選んだフレームの割り当て | 0 B | 0 B |

段ごとの時間（µs。中央値で、3 回走らせた範囲。始める前の PC の負荷は 3〜7 %）:

| 形とフレーム | 入力か動きの段 | layout | 残り（描画の一覧など） | 残りの最大 |
| --- | ---: | ---: | ---: | ---: |
| 帯: 動きなし（隣の箱だけを描き直す） | 0.1 | 0 | 7.5〜8.4 | 8.1〜12.1 |
| 帯: 選んだフレーム | 6.8〜7.2 | 13〜13.3 | 8〜8.2 | 8.8〜9.1 |
| 帯: 印が動くフレーム | 0.4 | 0 | 7.8〜7.9 | 12.9〜85 |
| ペイン: 動きなし（隣の箱だけを描き直す） | 0.1 | 0〜0.1 | 7.5〜8.2 | 8〜15.4 |
| ペイン: 選んだフレーム | 6.4〜8.3 | 92.6〜108.1 | 8.1〜9.6 | 10〜19.9 |
| ペイン: 印が動くフレーム | 0.3 | 0 | 7.7〜8.5 | 9.5〜68.8 |

- **印が動くフレーム:** 動きの無いフレームに、動きの段の 0.3〜0.4 µs が加わるだけです。残りの段の範囲は重なります。
- **選んだフレーム:** 中身が替わるので layout が走ります。ペインは帯の約 7〜8 倍かかります。layout の関数が走る回数が違うためです。帯は 9 個のノードで 27 回、ペインは 44 個のノードで 312〜314 回でした。ペインの回数のうち約 260 回は、10 個の項目（1 つにつきノード 3 つと文字）のやり直しです。帯では、項目はやり直しません。回数は、d2c9b30c に使い捨ての数える変更を当て、`UiTree.LayoutRunHook` で数えました（12 回の選択）。
- **最大の値:** 帯の動きの 85 µs のような値は、走らせるたびに変わります（12.9〜85 µs）。中央値は変わりません。

## 9b: PipsPager を作る費用と、PagerControl の印の動き

PR #1610 の f359a756（main の 1d0e3de5 を取り込んだ版）の exe で、2026-12-24 に各 3 回走らせました。上と同じく窓も GPU も使いません。始める前の PC の負荷は 1〜23 % です。値は中央値を 3 回走らせた範囲です。

`Fluent.PipsPager`（5 ページ、前後のボタンつき）を 1,000 個、`theme-follow` の `pips_` で作りました。10 個目ごとに Disabled にします。

| 1,000 個（31 回） | 値 |
| --- | ---: |
| 作る時の割り当て | 33,470,336〜33,470,360 B（1 個あたり 33,470 B） |
| 生きている Scope | 23,001 |
| 作る時間 | 84.0〜91.5 ms（1 個あたり 0.08〜0.09 ms） |
| 最初のフレーム | 21.8〜24.4 ms |

`Fluent.PagerControl`（ページのボタン 7 個）の、選んだページの印の動きです（`navigation-fluent` の `pager_`、µs）。

| フレーム | 入力か動きの段 | layout | 残り（描画の一覧など） | 残りの最大 |
| --- | ---: | ---: | ---: | ---: |
| 動きなし（隣の箱だけを描き直す） | 0.1 | 0 | 2.5 | 2.8〜3.5 |
| 選んだフレーム | 1.5 | 0 | 2.4〜2.5 | 2.9〜7 |
| 印が動くフレーム（589 フレーム） | 0.2 | 0 | 2.3〜2.4 | 2.8〜19.9 |

- 印が動くフレームで、layout は 1 度も走りません。割り当ては、選んだフレームも動くフレームも 0 B です。
- 印が動くフレームに加わるのは、動きの段の 0.2 µs だけです。

## 9. NativeAOT の実行ファイル

`samples/Navigation` で比べました。前は、見た目の無い `Primitive.NavigationView` に、アプリが地の色を塗った箱を渡していました。後は `Fluent.NavigationView` で、項目に線と塗りのアイコンが付きます。発行の警告は、どちらも 0 件です。

| | 前 | 後 | 差 | ILC の map の差 |
| --- | ---: | ---: | ---: | ---: |
| Navigation.exe（B） | 6,576,640 | 6,841,856 | +265,216 | +246,458 |
| Buttons.exe（B、NavigationView を使わないアプリ） | 6,320,128 | 6,320,128 | 0 | +134 |

Buttons.exe の map の差 +134 B は、共有の表の名前の分だけで、節の端数に収まりました。コードの差は 0 B です。

Navigation.exe の増分のうち、NavigationView の見た目と部品のコードは 32,663 B です。約半分の 120,717 B は、Grid の layout と、スクロールバーの目盛りとラベルの機能です。見た目が、ペインの高さを分けるのに Grid を使い、2 つの一覧に `Fluent.ScrollBar` を付けるので入ります。

### 内訳

map の節点を名前で分けました。先に当たった組に入れます。コードと、その型の情報と GC の情報は、同じ組に入ります。

| 組 | B | 中身 |
| --- | ---: | --- |
| NavigationView の見た目 | +26,007 | `Theme.Fluent` の `Navigation*` |
| NavigationView の部品 | +6,656 | `Primitives` の `Navigation*` の増えた分 |
| スクロールバー | +31,831 | `Fluent.ScrollBar` と、つまみや矢印の動き |
| スクロールバーの目盛りとラベル | +38,944 | `AnnotatedScrollBar` だけが使う機能。印を並べ替える標準ライブラリのコード（6,412 B）を含む。この見本は使わない |
| Grid の layout | +81,773 | 見た目がペインの高さを分けるのに使う。ラベルの列も使う |
| スクロールのほか | +1,902 | |
| 状態ごとの見た目 | +5,759 | ホバー・押下・無効・フォーカス |
| 動き | +1,676 | `Animation` |
| アイコン | +1,368 | アイコンの番号と字体を選ぶコード |
| メニューの面・ツールチップ・区切り線 | +4,826 | |
| Core のほか | +6,449 | 余白や大きさのメソッドなど |
| XylemUI のほか | +2,234 | |
| BreadcrumbBar | 0 | 見本は使わない |
| 共有の表とメタデータ | +31,074 | 名前・型・スタックトレースの表。上のコードと型が増えた分だけ増える。アイコンの字体の差（+1,840 B）を含む |
| 標準ライブラリほか | +5,959 | |
| **map の和** | **+246,458** | |

前の見本にも、Flyout とツールチップはありました。golden とテストのコードは、見本に入りません。

map の和とファイルの差は、実行ファイルの節と、`.pdata` にある 1 つ 1 つの関数の始まりと終わりから数えました。

| | B |
| --- | ---: |
| map の和 | +246,458 |
| 関数と関数の間のすき間（`.text`） | +4,684 |
| 小さい補助の関数のすき間（`.text`） | +208 |
| 関数の巻き戻しの記録（`.rdata`。383 個増える） | +6,280 |
| 関数の表 `.pdata`（575 個増える） | +6,900 |
| 再配置の表 `.reloc` | +2,584 |
| 説明できていない差 | −46 |
| **メモリの上の節の長さの和** | **+267,068** |
| 0 で始まるのでファイルに入らないデータ（`.data`） | −2,336 |
| ほかの 4 つの節を 512 B の単位に切り上げる分 | +484 |
| **ファイル** | **+265,216** |

`.pdata` から数えた関数の長さの差（+173,032 B）は、map の `MethodCode` の差と同じです。

### 大きい 2 つの組の理由

- **目盛りとラベルの機能（38,944 B）:** `Fluent.ScrollBar` と `AnnotatedScrollBar` は、同じ `ScrollBarDriver` で動きます。目盛りを使うかは、作る時に `_annotated` の有無で分けます。だから、普通のスクロールバーだけのアプリにも、目盛りとラベルのコードが残ります。main にもある作りで、この PR では変えません。
- **Grid（81,773 B）:** Grid を使わないアプリでは、Grid の layout のコードが丸ごと消えます。前の見本がそうでした。後の見本では、ラベルの列（`ScrollBarDriver.AnnotatedMiddle`）と、`NavigationView` のペインの両方が使います。片方だけやめても残ります。

- ペインの高さは Grid で分けています。前のコミット 2a28dc0f（6,896,128 B）で Flex で書いた形も試すと、実行ファイルは 6,893,568 B で、Grid との差は 2,560 B でした。Grid のコードは、スクロールバー（`AnnotatedScrollBar`）がどのみち使うからです。Flex の形は、中身の高さのビューで一覧の高さが 0 になり、テストが 3 件落ちたので使いませんでした。
