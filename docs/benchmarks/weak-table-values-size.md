# `ConditionalWeakTable` の値を自前のクラスに包んだ大きさ

Issue #1125 の直しの確認である。`ConditionalWeakTable<TKey, TValue>` の `TValue` には `[DynamicallyAccessedMembers(PublicParameterlessConstructor)]` が付いていて、ILC は値の型の公開の引数の無いコンストラクターを、リフレクションのために残す（`.cursor/rules/aot.mdc`、PR #1081）。2 つの表が値に `Dictionary<,>` を持っていた。

- `src/XylemUI.Primitives/HoldButton.cs`: 窓ごとのホールドボタンの表 `ConditionalWeakTable<UiTree, Dictionary<NodeHandle, HoldButtonState>>`。ツールチップがこの表を読むので、ホールドボタンを作らないアプリにも入る
- `src/XylemUI.Theme.Fluent/ButtonDress.cs`: ボタンの組に入れるボタンの表 `ConditionalWeakTable<object, Dictionary<Element, ButtonDress>>`

どちらも、値を `internal` のコンストラクターのクラス（`HoldButtonTable`・`Joinable`）にし、`Dictionary` をその中に持たせた。

## 再現

```powershell
$env:PATH = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer;' + $env:PATH
dotnet publish samples/<app> -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
# 同じ入力でリンクし直し、リンカーの map を作る（x64 の Native Tools の環境で）。relink.exe は <app>.exe と同じ大きさになる
cd samples/<app>
link @obj/Release/net10.0-windows10.0.22000.0/win-x64/native/link.rsp /OUT:<dir>/relink.exe /MAP:<dir>/<app>.link.map /PDB:<dir>/relink.pdb
dumpbin -headers <dir>/<app>.exe
python -I benchmarks/XylemUI.E2E/mapgroups.py <base>.map.xml <fix>.map.xml "typeloader=S_P_TypeLoader" "dict=Dictionary" "arrays=__Array|SZGenericArrayEnumerator|System_Collections_Generic_I[A-Z]" "hold=HoldButton" "dress=ButtonDress|Joinable" "tables=__embedded_metadata|__Frozen|_stacktrace|hashtable|Hashtable|__external|_map$|Map$|TemplateMap|nativelayout|__writableData|NONGCSTATICS|GCSTATICS"
```

`<app>` は `Todo`・`Counter`・`Buttons`（Fluent のボタンの組を使う）である。

## 条件

2026-12-07、Windows 11（ビルド 26300）、Intel Core i5-13400F、.NET SDK 10.0.404。前は `main` の `c10bc69e`、後はこのブランチの `e5339483`（前に直しだけを足したもの）。両方の worktree の `vendor/out/win-x64` の印は、`vendor/versions.lock` の版（AccessKit 0.23.2、HarfBuzz 14.5.1 ほか）と合っていた。大きさは決まった値なので、1 回ずつ発行した。リンクし直した `relink.exe` は、6 つとも発行した実行ファイルと同じ大きさだった。発行の IL の警告は、6 つとも 0 である。

## 結果

| アプリ | 前（B） | 後（B） | 差（B） | ILC の map の差（B） |
| --- | --- | --- | --- | --- |
| `Todo.exe` | 6,155,776 | 6,089,728 | −66,048 | −59,646 |
| `Counter.exe` | 5,797,376 | 5,515,264 | −282,112 | −253,022 |
| `Buttons.exe` | 6,260,224 | 6,171,136 | −89,088 | −77,343 |

### ILC の map の差の内訳

節点の名前で分けた（先に当たった組に入れる）。

| 組 | Todo | Counter | Buttons | 中身 |
| --- | --- | --- | --- | --- |
| 実行時の型の読み込み（`S_P_TypeLoader`） | −968 | −138,978 | −2,424 | 実行時に総称の型を作る仕組み。Counter では、`Dictionary<__Canon, __Canon>` のコンストラクターをリフレクションから呼べるようにするためだけに残っていた（節点 2,134 → 168）。Todo と Buttons では、ほかの理由で残る |
| `Dictionary` | −26,071 | −29,609 | −29,848 | リフレクションから作れる `Dictionary` の形と、その `Entry`・列挙子・比較子の型 |
| 配列と総称のインターフェース | −10,246 | −21,206 | −22,198 | アプリの配列の型の `IList<T>`・`IEnumerable<T>` などの型の表と列挙子。LC4 と同じ残り方（`docs/benchmarks/lc4-override-size.md`） |
| ホールドボタン | +516 | +508 | +958 | 包むクラス `HoldButtonTable`、そのコンストラクターと `Buttons` |
| ボタンの組 | 0 | 0 | +902 | 包むクラス `Joinable`（Fluent のボタンの組を使う Buttons だけ） |
| 実行時の表 | −13,362 | −45,695 | −13,440 | メタデータ、凍った物、スタックトレースの表、型の表など。消えた型とメソッドの分 |
| そのほか | −9,515 | −18,042 | −11,293 | 箱に入れた `KeyValuePair<,>` の型、等しさの比較子、デリゲートのリフレクションの入口など、リフレクションから呼べた総称の型。`Primitive` のラムダのクラスは番号が 1 つずれて名前が変わったが、中身（map のハッシュ）は同じで、差し引き 0 |
| 計 | −59,646 | −253,022 | −77,343 | |

### 実行ファイルの差と map の差の違い

実行ファイルの差を、リンカーの map のグループと `dumpbin -headers` の節の表で分けた。どのアプリも、下の和が実行ファイルの差に合う。

| 部分 | Todo | Counter | Buttons |
| --- | --- | --- | --- |
| ILC の map | −59,646 | −253,022 | −77,343 |
| 節点の間の詰め物（リンカーのグループ `.managedcode$I`・`.rdata`・`.data`・`.bss`・`.unbox` の差と map の差の違い） | +510 | +6,478 | +463 |
| `.xdata`（巻き戻しの情報） | −992 | −17,328 | −1,216 |
| `.pdata`（巻き戻しの表） | −948 | −8,268 | −1,176 |
| ネイティブのコード（グループ `.text`） | −192 | −560 | −192 |
| そのほかのグループ | 0 | −80 | +64 |
| `.reloc`（基底の再配置、仮想の大きさ） | −5,392 | −13,068 | −9,508 |
| 節の 512 B の揃えと、`.data` の初期値の無い部分 | +612 | +3,736 | −180 |
| 計 | −66,048 | −282,112 | −89,088 |
