# PL2: URI を開く口の大きさと限界

URI を OS の既定のアプリで開く口（行 PL2、Issue #1064、設計書 §6.0「URI を開く口」）を入れた時の、NativeAOT の実行ファイルの大きさの差です。あわせて、Windows の `ShellExecuteExW` と .NET の `Uri` について確かめた限界を書きます。どれも Windows 11 26300、.NET SDK 10.0.404（ランタイム 10.0.15）、MSVC の linker 14.52 での値です。

## 実行ファイルの大きさ

`samples/Counter` を、基準（`main` の 4679544）と PL2 の head で publish しました。差は 5,735,424 → 5,742,592 バイト（+7,168）で、警告はどちらも 0 です。`Counter` は HyperlinkButton と `w.Link` を使わないので、この 2 つのコードは入っていません。`Process` も入っていません。

### 再現

```powershell
# 1. publish。ILC の map（obj/.../native/Counter.map.xml）とオブジェクトファイル（Counter.obj）も残る
dotnet publish samples/Counter -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>

# 2. 同じ入力でリンクし直し、リンカーの map を作る。<dir>/Counter.exe と同じ大きさになることを確かめる
cd samples/Counter
link @obj/Release/net10.0-windows10.0.22000.0/win-x64/native/link.rsp /OUT:<dir>/relink.exe /MAP:<dir>/Counter.link.map /PDB:<dir>/relink.pdb

# 3. 節の表、関数の表、再配置の表
dumpbin /headers <dir>/Counter.exe
dumpbin /headers obj/Release/net10.0-windows10.0.22000.0/win-x64/native/Counter.obj
```

2 つのビルドを、次の 4 段で比べました。

1. **ILC の map:** `Counter.map.xml` の各節点の `Length` を、節点の名前ごとに足します。差をとり、名前の正規表現でまとまりに分けます。
2. **オブジェクトファイル:** COFF の節の表を読み、節の名前ごとに生の大きさ（`SizeOfRawData`）を足します。map の節点を、その記号の置かれた節に割り当てます。そうすると、節ごとに「節点の和」と「節の大きさ」の差が出ます。この差が、節の中のそろえの詰め物です。`.xdata` の節は、中身（バイトと再配置）が同じものを 1 つに数えた和も出します。リンカーは、同じ中身の巻き戻しと GC の情報を 1 つにまとめるからです（`/OPT:ICF`）。
3. **リンク:** リンカーの map のグループ（`.text`・`.rdata`・`.xdata`…）ごとの長さの差をとります。2 のオブジェクトファイルの差との違いは、新しく結ばれた外の関数と、グループの頭のそろえです。新しく結ばれた外の関数は、リンカーの map の公開記号のうち、基準に無い物で見つけます。
4. **実行ファイル:** 節の表の、仮想の大きさと生のデータの差をとります。再配置の表（`.reloc`）は、ブロックの頭（8 バイト）と項目（2 バイト）を数えます。

### 1. ILC の map（+6,460）

| まとまり | バイト | 中身 |
| --- | --- | --- |
| Windows のホスト | +1,854 | `Win32UriLauncher`（`Start`・`Run`・`Open`・`Complete`）、`ShellExecuteExW` のスタブ、`Win32PlatformApp.LaunchUriAsync`、`PlatformUriLauncher`、`TaskCompletionSource<bool>` |
| 文脈の鍵 | +1,208 | `Context<IUriLauncher>`、`UriLauncher` の静的な初期化、`IUriLauncher` の配列とその汎用のインターフェース（`IList<>`・`IEnumerable<>` ほか、計 +736。`Context<T>` が値を `T[]` に持つため） |
| 文の中のリンク | +923 | `TextLink` の `Equals`・`GetHashCode`・`Same`（欄 2 つの分）、`RunLinkClick`、`Text` の書き手の Effect の印 |
| a11y の URL | +460 | `AccessibilityTree.WriteLink`・`Write`、`AccessibilityInfo` の `Url`、`Win32Accessibility.SetText`・`MakeNode` |
| 窓の核の根 | +226 | `WindowCore.Mount` が鍵を置くラムダ |
| URI の判定 | +110 | `UriLauncher.Accepts`・`TextOf` |
| `System.Uri` の型 | +148 | `Uri` の EEType（`TextLink` の欄の型として要るようになった）ほか |
| アプリ | +70 | `XylemApp.OpenWindow` が起動の口を作る分（+62）、`Win32PlatformApp` の vtable の 1 つの枠（+8） |
| 表 | +1,461 | 埋め込みの metadata +848、凍った物の配列 +208、スタックトレースの表 +149、ほかの表 +256 |
| 計 | +6,460 | どのまとまりにも入らない残りは 0 |

### 2. オブジェクトファイル（+6,832、`.pdata` と `.debug` を除く）

6,460 + 195 + 177 = 6,832 です。

- **巻き戻しの情報 +195:** `.xdata` の +582 から、map の GC の情報 +387 を引いた分です。巻き戻しの情報は map に出ません。`.xdata` の節は 7,952 から 7,969 に増え（+17）、`.pdata` の +204 も 17 × 12 です。新しい関数は 17 個です。
- **節の中のそろえの詰め物 +177:**

| 節 | 節点 | 節 | 詰め物 |
| --- | --- | --- | --- |
| `.managedcode$I`（関数のコード。関数の頭のそろえ） | +2,796 | +2,944 | +148 |
| `.text`（呼び出しの補助） | +78 | +92 | +14 |
| `.rdata` | +2,747 | +2,758 | +11 |
| `.data` | +316 | +320 | +4 |
| `.bss` | +136 | +136 | 0 |

### 3. リンク（+7,096、`.reloc` の前）

6,832 + 66 + 216 − 70 + 64 − 12 = 7,096 です。

- **AccessKit の関数 +66:** `accesskit_node_set_url_with_length`（`accesskit.lib` の Rust の関数で、`NodeSetUrl` が呼ぶ）が新しく結ばれ、`.text` に入ります。
- **`.pdata` +216:** ILC の 17 個の関数（+204）と、AccessKit の 1 個の関数（+12）の分です。実行ファイルの `.pdata` の項目は、14,557 から 14,575 に増えます（+18）。AccessKit の関数の巻き戻しの情報は、ほかの 9 個の関数と共有しているので 0 バイトです。
- **`.xdata` −70:** 次の 3 つの和です。まとめた後の ILC の `.xdata` は +524 で、これはオブジェクトファイルから数えました。
  - 節ごとに 4 バイトに切り上げる分 +26
  - リンカーが同じ中身の巻き戻しと GC の情報をまとめる分 −84
  - 続く寄与の頭のそろえ −12（`.xdata` −4、`.xdata$x` −8）
- **`.rdata$00` +64:** 中身（352 バイト）は同じです。後ろの寄与の 256 バイト境界までの詰め物が、48 から 112 バイトに増えました。
- **続く寄与の頭のそろえ −12:** `.bss` −8、`.rdata` −6、`.text` +2 です。

### 4. 実行ファイル（+7,168）

| 節 | 仮想の大きさ | 生のデータ（512 バイトに切り上げ） |
| --- | --- | --- |
| `.text` | +3,104 | +3,584 |
| `.rdata` | +3,328 | +3,072 |
| `.data` | +448（うち `.bss` +128） | +512 |
| `.pdata` | +216 | 0 |
| `.reloc` | +248 | 0 |
| 計 | +7,344 | +7,168 |

- 仮想の大きさの差は、リンクの +7,096 に `.reloc` の +248 を足した +7,344 です。
- `.reloc` の +248 は、次の 3 つの和です。
  - 新しいページのブロックの頭 3 個 × 8 = 24
  - 新しい再配置 90 個 × 2 = 180
  - ブロックを 4 バイトにそろえる空の項目 22 個 × 2 = 44
- `.bss` の +128 は、ファイルに入りません。
- 512 バイトへの切り上げの差は −48 です。
- 7,344 − 128 − 48 = 7,168 で、実行ファイルの差と一致します。

## 限界

- **長い URI:** テストの間だけ HKCU に登録したスキーム（扱い手は `rundll32.exe kernel32.dll,GetCurrentProcessId` で、窓を出さずにすぐ終わる）で、`SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI` を付けて `ShellExecuteExW` を呼びました。
  - 127、2,027、2,127、4,027 文字の URI は TRUE（`hInstApp` 42）を返しました。
  - 33,027 文字と 60,027 文字の URI は、窓を出さずに FALSE を返しました（`GetLastError` は 2、`hInstApp` は 2）。
  - `Win32UriLauncherTests.Open_LongUris_TakesOneOf4000Characters_AndRefusesOneOf40000` が、4,000 文字と 40,000 文字でこれを確かめます。
- **存在しないパス:** 同じ印で、窓を出さずに FALSE を返しました（`GetLastError` は 2）。`Win32UriLauncherTests.Open_PathThatDoesNotExist_ReturnsFalse` が確かめます。
- **1 文字のスキーム:** .NET 10.0.15 の `new Uri("c:foo")` は、`UriKind.Absolute` でも `UriKind.RelativeOrAbsolute` でも `UriFormatException`（「A Dos path must be rooted」）を投げます。`x:y` と `c:foo/bar` も同じです。根から始まるドライブのパス（`c:\foo`・`c:/foo`）は `file` の URI（`file:///c:/foo`）になり、`UriLauncher.Accepts` が断ります。そのため、ShellExecute がドライブからの相対のパスと読む URI は、起動の口に届きません。`UriLauncherTests.OneLetterScheme_IsNoUri` と `Accepts_TakesAbsoluteUrisButFile` が確かめます。
