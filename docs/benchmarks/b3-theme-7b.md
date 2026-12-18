# B3 の 7b: Fluent の Expander、Accordion、GroupBox

行 B3 の実装の 7b（Issue #1089）の測定です。設計書 §13.1「入れ物の組」の「測ること」の 8 と 9 を測りました。

- 8: 閉じた `Fluent.Expander` と `Fluent.GroupBox` を 1,000 個ずつ作る時間と割り当てと、生きている Scope
- 9: NativeAOT の実行ファイルの増分（B3 の部品を使う sample の前後。ILC の map で内訳）

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene theme-follow -Runs 3 -Out theme.jsonl
dotnet publish samples/Containers -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <after>
python -I benchmarks/XylemUI.E2E/mapgroups.py <before>.map.xml <after>.map.xml "sample=Containers_|SizeApp" "check=Check|Toggle" "expander=Expander|Expansion|Disclosure|Framed|ExpandIcon|ExpandMotion" "accordion=Accordion" "groupbox=GroupBox" "core=XylemUI_Core" "fluentother=Theme_Fluent" "primother=XylemUI_Primitives" "tables=^(Metadata|ArrayOfFrozenObjects|StackTraceMethodMapping|GenericTypesHashtable|ExternalReferencesTable|TypeMetadataMap|InterfaceDispatchCellSection|GCInfo|TypeGenericDictionary|WritableData|ConstructedEEType)"
```

- `scene-runs.ps1` は、論理プロセッサ 2 に固定し、高い優先度で走らせます。排他のロック（`.dev/gate-lock.md`）の下で、ほかの計測と重ねずに走らせました。
- 2026-12-19 に、ブランチ `feat/1089-b3-fluent-expander` の 3da8fc56 で測りました。.NET SDK 10.0.404 です。
- 比べる相手のビルドはありません。測るのは新しい部品の絶対の値なので、`bench` の規則の「交互」は、同じ場面を 3 回走らせる形にしました。
- 前の sample（`<before>`）は、作業用に作って測った後に消しました。中身は下の「9」に書きます。

## 8. 1,000 個を作る費用（`theme-follow`）

`benchmarks/XylemUI.E2E/ThemeFollowCost.cs` に、行 B1 の `toggle_` と同じ形で `expander_`・`groupbox_` を足しました。

- `Fluent.Expander`: 1,000 個。幅 160 で、見出しは番号の文字です。どれも閉じていて、中身は作りません。
- `Fluent.GroupBox`: 1,000 個。幅 160 で、見出しは番号の文字、中身は空の箱です。
- どちらも 10 個目ごとに Disabled にします（ボタンと同じ）。
- 窓は 1,920 × 1,600 で、GPU は使いません。値は 31 回の作り直しの中央値です。

表の数字は、3 回の各値を並べたもの（1 回目 / 2 回目 / 3 回目）です。走らせる前の負荷は 16 / 14 / 20 %、走らせた後は 13 / 6 / 2 % でした。

| 値 | ToggleButton（参考） | Checkbox（参考） | Expander | GroupBox |
| --- | ---: | ---: | ---: | ---: |
| 作る時間の p50（µs） | 4,253 / 4,106 / 3,879 | 6,380 / 6,920 / 6,658 | 9,216 / 10,606 / 9,441 | 3,346 / 3,193 / 3,123 |
| 1 個あたりの割り当て（B） | 4,502 | 5,718 | 6,427 | 2,210 |
| 最初のフレームの p50（µs） | 7,243 / 7,157 / 6,942 | 11,967 / 12,762 / 12,160 | 15,783 / 16,618 / 16,021 | 11,561 / 11,064 / 11,238 |
| 生きている Scope（1,000 個で） | 2,001 | 2,001 | 3,001 | 1,001 |

割り当てと Scope の数は、3 回とも同じでした。

- **Scope:** Expander は 1 個あたり 3 つ持ちます。Primitives の `Expander` の Scope、その中の開閉の Effect（`Expansion.Show` と a11y の状態）、テーマの見出しの Effect（`ExpanderDress.Apply`）です。中身の箱の Effect は、中身を作る時まで無いので、閉じた Expander には入りません。GroupBox はテーマの Effect の 1 つだけです。残りの 1 は場面の根です。
- **Expander が ToggleButton より重い理由:** 1 個あたりのノードが多いからです。見出しのボタン、見出しを入れ替えた箱、山形の箱と字形、高さを倍率で動かす切り抜きの箱、上下に並べる列があります。割り当ての差（約 1.9 KB）は、このノードと 3 つ目の Scope と、Primitives が作る `Expansion` と `DisclosureParts` です。
- **最初のフレーム:** どちらも、作る時間より長い時間のほとんどは、見出しの文字の形作りです。GroupBox の見出しは body1Strong（太字）で、Checkbox のラベルと同じ程度の時間です（作る時間は 3.1〜3.3 ms、最初のフレームは 11.1〜11.6 ms）。Expander は、これに山形の字形（`GlyphText`）の形作りが 1,000 個分加わります。行 B2a の Checkbox で、選んだ 500 個のチェックの字形が約 1.7 ms だったのと同じ種類の費用です（`docs/benchmarks/b2a-fluent.md`）。
- 開閉のフレームの割り当て 0 は、ヘッドレスのテスト `FluentContainerTests.Expander_MotionFrames_AllocateNothing` と `Accordion_SwitchFrames_AllocateNothing` で確かめます。Accordion の切り替えの段ごとの時間は、部品の PR が測りました（測ること 6。`docs/benchmarks/b3-expander.md`）。

## 9. NativeAOT の実行ファイル

`samples/Containers`（行 B3 のどの部品も 1 つずつ使う、Narrator の確かめのアプリ）を、2 つの「前」と比べました。発行の警告は、どれも 0 件です。

- **前 A（B3 の部品なし）:** 同じ csproj と `Program.cs`（Fluent のテーマ、日本語のメッセージ）で、根を文字 1 つにしたもの
- **前 B（7a の部品だけ）:** `ContainersApp` から Expander、Accordion、GroupBox（と中の Checkbox）を外したもの。7b の増分です

| | 前 | 後 | 差 | ILC の map の差 |
| --- | ---: | ---: | ---: | ---: |
| B3 の部品すべて（前 A → 後） | 5,696,512 | 6,583,808 | +887,296 | +813,183 |
| 7b の部品（前 B → 後） | 6,505,984 | 6,583,808 | +77,824 | +71,827 |

### 7b の増分の内訳（前 B → 後）

節点の名前で分けました（`mapgroups.py`、先に当たった組に入れる）。

| 組（名前の正規表現） | B | 中身 |
| --- | ---: | --- |
| Accordion（`Accordion`） | +17,182 | Primitives の `AccordionState`（区画の作り直し、開く区画の選び方、キー）、Fluent の見出しの枠（`AccordionHeaderFrame`）と大きさの表、山形の回る動き |
| Expander（`Expander`・`Expansion`・`Disclosure`・`Framed`・`ExpandIcon`・`ExpandMotion`） | +15,001 | Primitives の `Expander` と `Expansion`（高さの倍率の動き、中身の Scope を止めること）、見出しの枠を差し込む `Framed`、Fluent の `ExpanderDress` と色の表 `ExpanderLooks` |
| Checkbox（`Check`・`Toggle`） | +14,307 | GroupBox の中身に置いた `Fluent.Checkbox`（7b の部品ではない） |
| GroupBox（`GroupBox`） | +1,669 | Primitives の `GroupBox` と Fluent の枠の Effect |
| Primitives のほか | +3,273 | 見出しの段（`InHeading`）、アクセスキーの文字（`AccessText`）、Accordion の 1 つだけ開く形（`OneReferenceOpen<T>`） |
| Core | +3,863 | 展開と折りたたみの a11y の操作（`OnExpand`・`OnCollapse`）、関係（`Relate`）、アクセスキーの表（`Dictionary<NodeHandle, char>`）、円を描く命令（チェックの字形の下地） |
| Fluent のほか | +1,781 | 字形の部品 `GlyphText`（前 B では使っていなかった）と、ラムダのクラス |
| sample | +3,263 | `ContainersApp.Root` の 3 つの部品と状態の文字 |
| 実行時の表（メタデータ、凍った物、スタックトレースの表、型の表、GC の情報など） | +11,117 | 足した型とメソッドの分 |
| そのほか | +371 | |
| 計 | +71,827 | |

実行ファイルの差を、節の表（PE の節の頭の生の大きさ）で分けると次のとおりです。

| 節 | 差（B） | 中身 |
| --- | ---: | --- |
| `.text` | +45,056 | 機械語。map の `MethodCode` |
| `.rdata` | +25,088 | 型の表、GC の情報、メタデータなど |
| `.data` | +4,096 | 書ける表と静的な値（仮想の大きさは +5,120） |
| `.pdata` | +2,048 | 足したメソッドの巻き戻しの表。map の節点に無い |
| `.reloc` | +1,536 | 基底の再配置の表。map の節点に無い |
| 計 | +77,824 | |

map の差との違い 5,997 B のうち、3,584 B が `.pdata` と `.reloc`、残りの 2,413 B が節点の間の詰め物（メソッドの先頭の揃え）とファイルの 512 B の揃えです（`docs/benchmarks/b7-dialog.md` の「実行ファイルの差と map の差の違い」と同じ分け方）。

### B3 の部品すべての増分（前 A → 後）

| 組 | B | 中身 |
| --- | ---: | --- |
| 実行時の型の読み込み（`S_P_TypeLoader` と、リフレクションの型の解決） | +174,606 | 実行時に総称の型を作る仕組み。Core の操作の配り方の `Type.IsSubclassOf` が持ち込む（下の「実行時の型の読み込みを持ち込むもの」）。前 B（7a の部品だけ）でも +176,052 で、7b では増えない（+26） |
| Core | +165,290 | `ForBlock<,>`（帯・Stepper・Accordion の項目）、ポップアップ（タブのあふれのメニュー）、スクロールなど |
| 7a の部品（Primitives と Fluent の Tab・Step・Split） | +152,074 | |
| 7b の部品（Primitives と Fluent の Expander・Accordion・GroupBox） | +35,262 | 上の表の Expander・Accordion・GroupBox の 3 組とほぼ同じ範囲（正規表現が違う） |
| Primitives と Fluent のほか | +101,226 | Checkbox、アクセスキー、見出し、a11y の役の表など |
| 実行時の表 | +140,865 | |
| sample とそのほか | +43,860 | |
| 計 | +813,183 | |

### 実行時の型の読み込みを持ち込むもの

実行時の型の読み込み（`S_P_TypeLoader`）は、Core の `ActionHandlerEntry.Handles`（`src/XylemUI.Core/Input/ActionDispatch.cs` 439 行目）の `Type.IsSubclassOf` が持ち込みます。部品の側ではありません。

- **部品ごとに分けた:** 前 A と同じ根に部品を 1 つだけ置いた作業用の sample を 7 つ発行し、map の中の `S_P_TypeLoader` の節点を数えました。

  | 根に置いたもの | `S_P_TypeLoader` の節点 | `Type.IsSubclassOf` |
  | --- | ---: | --- |
  | 文字だけ | 168 | 無い |
  | `Fluent.Tabs` | 2,161 | ある |
  | `Fluent.DocumentTabs` | 2,163 | ある |
  | `Fluent.Stepper` | 2,163 | ある |
  | `Fluent.SplitView` | 2,161 | ある |
  | `Fluent.Accordion` | 170 | 無い |
  | `Fluent.Expander` | 170 | 無い |

  168 の節点は、起動の時に型の読み込みを初めに整える部分で、どのアプリにも入ります。

- **依存の理由をたどった:** `Fluent.SplitView` の sample を `-p:IlcGenerateDgmlFile=true` で発行し、ILC の依存のグラフ（`*.scan.dgml.xml`）を逆にたどりました。
  1. `SplitView` が `OnActionsOf<SplitterAction>`（派生の操作も受ける登録。`src/XylemUI.Primitives/SplitView.cs` 113 行目）で操作の処理を登録し、`ActionHandlerEntry<SplitterAction>` を作ります。
  2. それで `ActionHandlerEntry.Handles` が残ります。この中の、派生の操作を受ける時の `type.IsSubclassOf(ActionType)` が `Type.IsSubclassOf` を使います。
  3. NativeAOT の `Type.IsSubclassOf` は `RuntimeType.BaseType` を読み、それがリフレクションの型の解決（`TypeResolver`、`TypeUnifier`）を通ります。その中の `ExecutionEnvironment.TryGetByRefTypeForTargetType` と `TryGetConstructedGenericTypeForComponentsNoConstraintCheck` の仮想の呼び出しが、`TypeLoaderEnvironment` のメソッドと `TypeBuilder` を残します。
  - Tabs、文書のタブ、Stepper は、帯の `OnActionsOf<TabStripAction>`（`src/XylemUI.Primitives/TabStrip.cs` 228 行目）で同じ所を通ります。Accordion と Expander は操作の処理を登録しないので入りません。

- **規則との関係:** `Type.IsSubclassOf` は `aot` の規則が挙げる禁止の API（`MakeGenericType` など）ではなく、トリムと AOT の解析器も警告を出しません。ただし、操作の処理を 1 つでも登録するアプリは、すべて約 175 KB の型の読み込みを持つことになります。直す場所は Core の操作の配り方なので、行 B3 の外です。この PR では直さず、コーディネーターに報告しました。Todo で型の読み込みが残る「ほかの理由」（`docs/benchmarks/weak-table-values-size.md`）も、同じものかもしれません（確かめていません）。
