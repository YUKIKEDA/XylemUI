# 行 TH3: feature switch で record の値の文字を NativeAOT から落とす試し

行 TH3（Issue #1004）の Grill の 1 巡目の決定 1 は、record の `ToString` を feature switch で分け、JIT では値の文字、NativeAOT の発行では型の名前を返す形を、「ILC がその枝を落とし、ThemeFollow の map の差が『いつも型の名前』の形と同じだけ出ること」を最初の試しで確かめる条件で決めた。この記録はその試しである。2 巡目の決定（Issue #1004）と設計書 §0.1「record の文字」は、この数から決めた。

## 結論

**落ちる。** switch を切って発行した ThemeFollow（下の b）は、「いつも型の名前を返す」形（d、行 TH2 の形 A）と実行ファイルが同じ大きさになった（5,583,872 → 5,521,408 B、−62,464 B、−1.12 %）。ILC の map では、86 の型の `PrintMembers` が 1 つも残らず（29,565 B → 0 B）、各型の `ToString` は文字列を返すだけの 8 B のコードになり、`PrintMembers` が書いていた欄の名前の凍った文字列 275 個（14,160 B）も消えた。b と d の map の差は +64 B で、中身は下の「b と d の差」に書いた。

JIT（xUnit のテスト）では、switch は入ったままで、コンパイラと同じ `Rect { X = 1, Y = 2, Width = 3, Height = 4 }` を返した。

## 条件

- 2026-11-29。Windows 11 Home（ビルド 26300）、Core i5-13400F。.NET SDK 10.0.404、ILCompiler 10.0.15（runtime 10.0.15）、win-x64、Release。
- 基点: main の `b7a9563`（PR #1012 のマージ）。
- 試しの枝: `spike/1004-th3-switch`。コミットは下の「ビルド」の表。マージしない。
- 発行したもの: `samples/ThemeFollow`。`dotnet publish samples/ThemeFollow -c Release -r win-x64 -p:IlcGenerateMapFile=true`。発行の警告は、どのビルドも 0。実行ファイルは走らせていない（窓は開いていない）。大きさは決まった値なので、時間は測っていない。
- `vendor/out` は行 TH2 の記録と同じもの（main の `vendor/versions.lock` で作った）。
- map は、ノードの名前を正規表現で組に分けて差を足すスクリプト、名前の正規表現に当たるノードを種類ごとに足すスクリプト、map の `PrintMembers` と `ToString` を型ごとに足してソースの宣言から公開かどうかを見るスクリプトで比べた（行 TH2 の記録と同じ道具に、2 つ目を足した）。逆アセンブルは VC 14.52.37025 の `dumpbin /disasm:nobytes`。

### 試した形

スクリプトで、出荷する 7 つのアセンブリ（Core、Text、Imaging、Primitives、Desktop、Platform.Windows、Theme.Fluent）の record のうち、`ToString` を書いていない 147 個すべてに書き足した（Core 108、Text 22、Primitives 11、Platform.Windows 2、Theme.Fluent 2、Desktop 1、Imaging 1。`LayoutAlgorithm` の 4 つの派生は、1 巡目の決定 4 のとおり外した）。行 TH2 の 15 の型は、そのまま（型の名前を返す）にした。ThemeFollow の map に出るのは、そのうち 86 の型である。

```csharp
/// <inheritdoc/>
public override string ToString()
{
    if (!global::XylemUI.RecordTextSwitches.Core.RecordText.IsEnabled)
    {
        return "Rect";
    }

    var text = global::XylemUI.RecordTextSwitches.Core.RecordText.Begin("Rect");
    return global::XylemUI.RecordTextSwitches.Core.RecordText.End(text, PrintMembers(text));
}
```

- switch のクラスは、アセンブリごとに 1 つずつ置いた（`XylemUI.RecordTextSwitches.<アセンブリ>.RecordText`、internal）。switch の名前はどれも `XylemUI.RecordValueText.IsSupported`。Core は Text と Imaging を参照するので、Core に 1 つ置いても Text と Imaging の record からは見えない。同じ完全名の internal の型を InternalsVisibleTo でつながる 2 つのアセンブリに置くと CS0436 の警告になるはずなので、名前空間を分けた（警告そのものは試していない）。
- `IsEnabled` は `[FeatureSwitchDefinition(SwitchName)] internal static bool IsEnabled => !AppContext.TryGetSwitch(SwitchName, out bool enabled) || enabled;` で、既定は入り。
- `Begin` は `new StringBuilder(name).Append(" { ")`、`End` は `PrintMembers` が真なら `' '` を足して `'}'` で閉じる。Roslyn が合成する `ToString` と同じ並びである（下の JIT の結果）。型の名前は、型引数を持つ record（`EdgeInsets<T>`）でも書けるように文字列で書いた（`nameof(EdgeInsets)` は CS0305 になる）。
- `LayoutAlgorithm` は 1 巡目の決定 4 のとおり、基底に `public sealed override string ToString()` を書いた。値の枝は派生の名前を書くために `GetType().Name` を使い、切った枝は `"LayoutAlgorithm"` を返す。e はこの `sealed` を外した形である。
- `UiMessage` は `sealed` を付けず、同じ形で書いた（値の枝は `GetType().Name`）。ThemeFollow には出ない。
- switch を切る所は、ThemeFollow の csproj に置いた。2 つの形を試した:
  1. `<ItemGroup Condition="'$(_IsPublishing)' == 'true' and '$(PublishAot)' == 'true' and '$(XylemUIRecordValueText)' != 'true'">` の中の `<RuntimeHostConfigurationOption Include="XylemUI.RecordValueText.IsSupported" Value="false" Trim="true" />`（ビルド b、c）。
  2. 同じ項目を、`BeforeTargets="PrepareForILLink"` の target の中で足す（コミット `15aacc1`）。ILCompiler 10.0.15 の `build/Microsoft.NETCore.Native.targets` では、ILC のコンパイルが `PrepareForILLink` に依り（104 行目）、`_TrimmerFeatureSettings` を `--feature:` に（265 行目）、`RuntimeHostConfigurationOption` のすべてを `--runtimeknob:` に（266 行目）変える。`PrepareForILLink`（`microsoft.net.illink.tasks` 10.0.15 の `build/Microsoft.NET.ILLink.targets` 203 行目）が、`Trim="true"` の項目から ILC の `--feature` に渡す `_TrimmerFeatureSettings` を作る（同じファイルの 308 行目）。

### ビルド

| ビルド | 中身 | コミット |
| --- | --- | --- |
| a | main のまま | `b7a9563` |
| b | 上の形、switch を切って発行 | `845ffe2` |
| c | 上の形、`-p:XylemUIRecordValueText=true` で switch を入れたまま発行（設計は、このプロパティの名前を `XylemUIRecordValueTextSupport` に決めた。数はこの試しの名前で測った） | `845ffe2` |
| d | 同じ 147 の型が、いつも型の名前を返す（`=> "Rect";`、行 TH2 の形 A） | `aa4e798` |
| e | b から `LayoutAlgorithm` の `sealed` を外し、4 つの派生にもそれぞれ同じ形を書いた | `d47757e` |

## 数

### 実行ファイル

| ビルド | `ThemeFollow.exe` | a との差 |
| --- | --- | --- |
| a | 5,583,872 B | — |
| b | 5,521,408 B | −62,464 B（−1.12 %） |
| c | 5,577,728 B | −6,144 B |
| d | 5,521,408 B | −62,464 B |
| e | 5,521,408 B | −62,464 B |
| target の形（2.）、`dotnet publish`（`15aacc1`） | 5,521,408 B | −62,464 B |
| target の形（2.）、`dotnet msbuild -t:Publish -p:SelfContained=true`（`15aacc1`） | 5,521,408 B | −62,464 B |

実行ファイルの差は、どれも 512 B の倍数である（62,464 B は 122 個、6,144 B は 12 個。4,096 B の倍数ではない）。`dumpbin /headers` で、実行ファイルの file alignment は 0x200（512 B）、section alignment は 0x1000 だった。節はファイルの中で 512 B の境目に揃えられるので、map の合計の差（下）とは合わない。b と d は同じ大きさで、`Get-FileHash` のハッシュは違う。PE の頭は、リンクした時刻と PDB の GUID と道のりを持ち、発行ごとに変わる（発行し直した a と b で、時刻 `6B0C0501` と `6B0C051B`、GUID `{EC851D55-…}` と `{50FC70DC-…}` だった）。

### map の組ごとの差

組: `printmembers` は名前に `__PrintMembers` を含むノード（コードと GC 情報）、`tostring` は `__ToString` を含むノード（XylemUI の型のほか、`Nullable<T>` や `ValueTuple` の `ToString`、unboxing のスタブも入る）、`recordtext` は `RecordText`、`frozen` は凍ったオブジェクトの塊（`__FrozenSegmentStart`。凍った文字列はこの 1 つのノードに入り、文字列ごとには分けられない）、`rest` はどれにも当たらないもの。

| a から | 合計 | printmembers | tostring | recordtext | frozen | rest |
| --- | --- | --- | --- | --- | --- | --- |
| b | −60,322 | −29,565 | −15,172 | 0 | −14,160 | −1,425 |
| c | −6,779 | −21 | −8,623 | +1,302 | +88 | +475 |
| d | −60,386 | −29,565 | −15,236 | 0 | −14,160 | −1,425 |

e は b から +34 B（下の「b と e の差」）。

### 型ごとの残り（XylemUI の型のメソッドだけ）

| ビルド | `PrintMembers` | `ToString` | 凍った塊 |
| --- | --- | --- | --- |
| a | 29,565 B（88 のメソッド。コード 26,948、GC 情報 2,617） | 16,514 B（104。コード 15,132） | 178,192 B |
| b | 0 B | 1,361 B（98。コード 1,140） | 164,032 B |
| c | 29,544 B（88） | 7,891 B（103。コード 7,048） | 178,280 B |
| d | 0 B | 1,361 B（98。コード 1,140） | 164,032 B |

- 型ごとに足すスクリプトは、a で 1 巡目と同じ 86 の型、public 14,236 B と internal・private 27,236 B を出した（行 TH2 の記録の「残っているもの」と同じ数）。その `ToString` は 14,524 B で、上の表の a の `ToString` のコード 15,132 B より 608 B 少ない。608 B は、同じ map で `PrintMembers` を持たない型の `ToString` 16 個である: 行 TH2 で型の名前を返すようにした 11 の型（ThemeFollow に入るもの。8 B ずつ）、`Locale` と `TextLanguage`（手で書いた `ToString` を持つふつうの struct。5 B ずつ）、`KeyBinding`（class、154 B）と `Keystroke`（struct、224 B）の手で書いた `ToString`、record struct の `GridLine`（132 B）。`GridLine` は main で `ToString` を書かない record で、map に `PrintMembers` のノードが無い。コンパイラの `ToString` は必ず `PrintMembers` を呼ぶので、ILC がそれを `ToString` の中に展開している。だから 86 の型には数えられていないが、b ではほかの record と同じく 8 B の `ToString` だけになった（a にあって b に無い `ToString` の 7 個に入らない）。b と d では 0 の型、0 B である。88 のメソッドは、86 の型に `LayoutAlgorithm` 自身と `EdgeInsets<T>` の 2 つ目の具体化を足した数である。
- b の `ToString` 98 個は、どれもコード 8 B（`lea rax,[__Str_TextShadow]; ret` の形）と GC 情報 2 B 前後である。switch の確かめも `Begin`・`End` の呼び出しも残っていない。

## 数の説明

### a → b（switch を切る）

- **`printmembers` −29,565 B:** 88 のメソッドのすべて。switch を切ると `IsEnabled` が定数 `false` になり、`ToString` の値の枝が消え、`PrintMembers` を呼ぶ所が無くなる。`LayoutAlgorithm` の派生の `PrintMembers` は `protected override` だが、仮想のスロットごと消えた（下の vtable）。
- **`tostring` −15,172 B:** XylemUI の型の `ToString` が 16,514 → 1,361 B になった（コンパイラの 165 B の本体が 8 B に）。104 → 98 個で、7 個が消えて 1 個増えた。消えたのは、`SemanticsRange`・`ContentAlignment`・`FlexProps`・`BlockProps`・`EdgeInsets<LengthPercentageAuto>`（ほかの record の `PrintMembers` が欄の `ToString` を直に呼ぶ所からしか届かなかった record struct）と、`Block`・`Flex`（`sealed` の基底のもので置き換わった）。増えたのは `LayoutAlgorithm` の `ToString`。残りは `Nullable<T>`・`ValueTuple` などの `ToString` の差である。
- **`frozen` −14,160 B:** コードが参照する文字列の記号（逆アセンブルの `__Str_`）は、a 2,345、b 2,071。a にあって b に無い 275 個は、`", Name = "` の形 215、最初の欄の `"Name = "` の形 52、上で消えた 6 つの `ToString` が返していた型の名前（`Block`、`BlockProps`、`ContentAlignment`、`Flex`、`FlexProps`、`SemanticsRange`）、`InsufficientExecutionStackException` の文、ほか 1 で、b で増えたのは `"LayoutAlgorithm"` の 1 つである。平均は 51.5 B（凍った文字列は 8 B の頭、8 B の型、4 B の長さ、2 ×（文字数＋1）B を 8 B に揃えたもの）。1 巡目の調べで「行 TH2 と同じ比なら約 34 KB」と推定した数は外れた。欄の名前（`Width`、`X` など）は多くの型で同じで、凍った文字列は 1 つにまとまるので、メソッドに対する比が行 TH2（1.27）より小さい（0.48）。
- **`rest` −1,425 B:**
  - スタックトレースの対応表 −1,051 B（消えたメソッド 1 つにつき約 11 B）。
  - `RuntimeHelpers.EnsureSufficientExecutionStack` −134 B と `InsufficientExecutionStackException` の構築子 −26 B（record class の `PrintMembers` が呼ぶもの）、その GC 情報 −13 B。別のメソッドの `RuntimeHelpers.TryEnsureSufficientExecutionStack`（106 B）は残った。
  - 型の vtable −120 B: `InsufficientExecutionStackException` の 96 B と、`LayoutAlgorithm`（108 → 100 B）・`Block`（124 → 116 B）・`Flex`（124 → 116 B）が仮想の `PrintMembers` のスロットを失った 8 B ずつ。b の値は、target の形で map を付けて発行し直したもの（5,521,408 B、`PrintMembers` 0 B）から読んだ。
  - 埋め込みのメタデータ −109 B。1 つのノードなので、下の c と同じ発行し直しで分ける。b → c（`PrintMembers` などが戻る向き）は、スタックトレースを切ると +71 B（型のメタデータの表 +11 B と一緒）で、残りはスタックトレースのためのメソッドの名前だった（下の「a → c」）。a → b の −109 B は、型のメタデータの表 −12 B と組になる型（b で消える型は `InsufficientExecutionStackException` だけ）と、消えたメソッドの名前の和である。a をスタックトレースなしで発行していないので、2 つの割合は測っていない。
  - 埋め込みの実行時設定 +52 B（`Blob` +36、`RuntimeConfigurationBlob` +16）。switch の値 `XylemUI.RecordValueText.IsSupported=false` が、NativeAOT が実行ファイルに入れる実行時設定に入った分である。
  - ほか −24 B（型のメタデータの表 −12、書き込みのデータ −8、外部参照の表 −4）。

### a → c（switch を入れたまま）

アプリが値の文字を NativeAOT でも残したい時の形である。

- **`tostring` −8,623 B:** `ToString` の本体が 165 → 74 B（−91 B）になった。コンパイラの `ToString` は `StringBuilder` の生成と 3 つの `Append` を型ごとに中に持ち、この形は `Begin` と `End` を呼ぶだけだからである。
- **`recordtext` +1,302 B:** ThemeFollow に入る 6 つのアセンブリの `RecordText` の 3 つのメソッド（18 個。`Begin` は 95 B ずつ）。Imaging の record は ThemeFollow に出ないので、Imaging の分は無い。
- **`printmembers` −21 B:** `LayoutStyle.PrintMembers` だけ。a では `Algorithm.ToString()` を、`Flex` と `Block` の型の確かめで 2 つに分けて呼んでいた。c ではそれが、`sealed` の基底の `ToString` の 1 つの呼び出しになった（逆アセンブルで確かめた）。
- **`frozen` +88 B:** `"Block"` と `"Flex"` が消え（32 B ずつ）、`"LayoutAlgorithm"`（56 B）と switch の名前 `"XylemUI.RecordValueText.IsSupported"`（96 B、`AppContext.TryGetSwitch` が読む）が増えた。c は記号を読むために、同じ形でもう一度発行した（同じ 5,577,728 B）。
- **`rest` +475 B:** スタックトレースの対応表 +211 B（増えたメソッドの分）と、埋め込みのメタデータ +264 B。メタデータは 1 つのノードなので、b と c を `-p:StackTraceSupport=false` でもう一度発行して分けた（下の「発行し直したもの」）。+264 B は、a → b の −109 B と b → c の +373 B の和である。b → c は、スタックトレースを切ると +71 B（型のメタデータの表 +11 B と一緒）になった。つまり b → c の +373 B のうち 302 B は、スタックトレースのためのメソッドの名前（c にだけある `PrintMembers` 88 個と `RecordText` の 18 個など）で、71 B は型のメタデータである。b に無く c にある型は、vtable の差（上の a → b の −120 B）では `InsufficientExecutionStackException` だけなので、71 B はその型のものと読む。

### b と d の差（+64 B）

`Nullable<TextShadow>`・`Nullable<TextDecoration>`・`Nullable<LayoutInput>`・`ValueTuple<SpanStyle, int>`・`ValueTuple<AtlasGlyph, int>` の `ToString` の 5 つ（GC 情報 +36、コード +28）。d ではこれらが型の名前を返す `ToString` を中に展開し、b では呼んでいる。逆アセンブルで、`Nullable<TextShadow>.ToString` は b で `jmp XylemUI_Core_XylemUI_TextShadow__ToString`、d で `lea rax,[__Str_TextShadow]` と `cmove` だった。呼ばれる側の `ToString` は、どちらも同じ 8 B である。b の `ToString` の IL は値の枝の分だけ大きいので、ILC はそれを中に展開しなかった。実行ファイルの大きさには出ない（節の揃えの内側）。

### b と e の差（+34 B）: `LayoutAlgorithm` に `sealed` を付けるか

e（`sealed` を外し、派生ごとに書いた）は b より +34 B。内訳は、`Flex` と `Block` の `ToString`（コード 8 B と GC 情報 2 B ずつ）、凍った文字列 +8 B（`"Flex"` と `"Block"` が戻り、`"LayoutAlgorithm"` が消えた）、スタックトレースの対応表 +11 B、`LayoutAlgorithm` の `ToString` の仮の印（`TentativeMethod`）+5 B、`LayoutAlgorithm` の `ToString` のコード −8 B と GC 情報 −2 B。実行ファイルはどちらも 5,521,408 B。`sealed` で減るのは 34 B で、その代わり NativeAOT の `Flex` の文字は `"Flex"` でなく `"LayoutAlgorithm"` になる。2 巡目の決定 4 は、これで 1 巡目の決定 4 を改めた。

### 発行し直したもの

PR #1020 のレビューに答えるため、上の 3 つの数（ハッシュの違い、512 B の揃え、c のメタデータ）を確かめ直した。2026-11-29 19:57、同じ機械と道具で、a を `b7a9563` の新しい worktree から、b を `15aacc1`（target の形）から、map を付けて発行し直した。どちらも上と同じ大きさ（5,583,872 B と 5,521,408 B）で、埋め込みのメタデータは a 201,434 B、b 201,325 B（−109 B、上と同じ）だった。`15aacc1` を `-p:StackTraceSupport=false` で、switch を切って（5,285,376 B）と入れて（`-p:XylemUIRecordValueText=true`、5,338,624 B）発行した 2 つでは、メタデータが 91,225 B と 91,296 B（+71 B）、型のメタデータの表が +11 B だった。

## JIT の振る舞い

`tests/XylemUI.Core.Tests` に試しのテストを足し、テストの実行ファイルを `-diagnostics` で走らせた（Release、JIT）。手作業の 2 件はコミット `48e27ca`、反射の確かめの試作の 1 件はコミット `436983a` で、3 件とも成功した。

- switch を設定しない時: `IsEnabled` は真。`new Rect(1, 2, 3, 4).ToString()` は `Rect { X = 1, Y = 2, Width = 3, Height = 4 }`、`LayoutAlgorithm.Flex.Row` は `Flex { Props = FlexProps { Direction = Row, Wrap = NoWrap, JustifyContent = ContentAlignment { Keyword = Normal, Safe = False }, … } }`（基底の `sealed` の `ToString` が `GetType().Name` で派生の名前を書く）。コンパイラの形と同じ並びである。
- `AppContext.SetSwitch(..., false)` の後: `Rect` と `LayoutAlgorithm`。JIT では `IsEnabled` が毎回 switch を読むので、実行時に切り替わる。
- 形 1 の項目は、`dotnet build`（発行でない）の評価には入らない（`dotnet msbuild -getItem:RuntimeHostConfigurationOption` で確かめた）。発行の中間の `bin/Release/<TFM>/win-x64/ThemeFollow.runtimeconfig.json` には `false` で入り、そのあとの `dotnet build -r win-x64` で switch の無い形に書き直された。形 2（target）では、発行の中間の `runtimeconfig.json` にも入らなかった。`PublishAot` だけを条件にした項目は、ビルドの `runtimeconfig.json` の `configProperties` にも入り、JIT でも switch が切れる（SDK は `RuntimeHostConfigurationOption` をそこに書く。同じ出力の `System.Globalization.Invariant` などで確かめた）。
- 反射の確かめの試作: Core・Text・Imaging の全型を `GetTypes()` で調べ、コンパイラの `PrintMembers`（`[CompilerGenerated]` が付き、`StringBuilder` を取るもの）を持つ型を record とし、その `ToString` に `[CompilerGenerated]` が付いているかを見た。record は 139（Core・Text・Imaging の 135 と、行 TH2 の Core の 4 つ）、コンパイラの `ToString` のままのものは 0、23.6 ms だった。テストのファイルの中の `private sealed record Probe(int A)` は、record で、コンパイラの `ToString` のままと判定された（確かめの確かめ）。main の上では走らせていない。流したのは設計書 §0.1 の確かめの (1) だけで、(2)（両方の枝の文字）は上の手作業の 2 件にあたる 3 つの型だけ、(3)（属性）は流していない。助けはテストのプロジェクトの中に書いたので、`src/` の下の `IsAotCompatible` との関係も試していない。

## 残っているもの

- **型ごとの `ToString` 98 個、1,361 B:** 型の名前を返すメソッドそのもの。`ToString` は `object` の仮想メソッドなので、作られる型の override は残る（行 TH2 と同じ）。d と同じ量で、switch の形が増やしたものではない。
- **`Nullable<T>`・`ValueTuple` の 5 か所の +64 B:** 上の「b と d の差」。
- **switch を入れた時（c）の `RecordText` 1,302 B:** アセンブリごとに置いたため（6 つ）。既定（切る）では 0 B。
- **行 TH2 の 15 の型:** この試しでは型の名前のままにした。2 巡目の決定 2 で決定 1 の形に揃えた。NativeAOT の大きさは下の「実装」で測った。
- **ほかのアプリ（Todo、Gallery）:** 試しでは発行していない。Todo は下の「実装」で発行した。Gallery は発行していない。
- **テストの全体:** 試しのテスト以外は走らせていない。下の「実装」で、`./build.ps1 -Affected` がすべてのテストを走らせた。

## 実装（Issue #1004 の実装の PR）

設計書 §0.1「record の文字」の形を、出荷する 7 つのアセンブリの 166 の record に当てた（Core 116、Text 22、Primitives 11、Theme.Fluent 13、Platform.Windows 2、Desktop 1、Imaging 1）。内訳は、試しと同じ 147 の型、`LayoutAlgorithm` の 4 つの派生、行 TH2 の 15 の型である。`LayoutAlgorithm` に `sealed` は付けず、基底と `UiMessage` の値の枝は `GetType().Name` で書く。switch は `src/XylemUI.Core/XylemUI.Core.targets` が切る（パッケージでは `buildTransitive`）。

### 条件

- 2026-11-29〜30。機械と道具は上の「条件」と同じ（.NET SDK 10.0.404、ILCompiler 10.0.15、win-x64、Release、`-p:IlcGenerateMapFile=true`）。
- 基点: main の `1fd8f98`（枝の基点、`git merge-base`）。比べる側: 枝の `ad8eedf1`。どちらも `.dev/` の下の worktree から発行し、`vendor/out` は行 TH2 の worktree のもの（`vendor/versions.lock` の版の stamp を確かめた）を写した。
- 発行の警告は、どのビルドも 0。
- map は上と同じ組（`printmembers`・`tostring`・`recordtext`・`frozen`・`rest`）で比べた。

### 実行ファイル

| アプリ | 基点 `1fd8f98` | 枝 `ad8eedf1` | 差 |
| --- | --- | --- | --- |
| `samples/ThemeFollow` | 5,583,872 B | 5,521,408 B | −62,464 B（−1.12 %） |
| `samples/Counter` | 5,477,376 B | 5,414,912 B | −62,464 B（−1.14 %） |
| `samples/Todo` | 6,037,504 B | 5,965,824 B | −71,680 B（−1.19 %） |
| ThemeFollow、`-p:XylemUIRecordValueTextSupport=true` | 5,583,872 B | 5,637,632 B | +53,760 B |

ThemeFollow の枝は、試しの b・d・e と同じ大きさである。

### map の組ごとの差（基点から）

| アプリ | 合計 | printmembers | tostring | recordtext | frozen | rest |
| --- | --- | --- | --- | --- | --- | --- |
| ThemeFollow | −60,279 | −29,565 | −15,148 | 0 | −14,152 | −1,414 |
| Counter | −59,884 | −29,462 | −14,978 | 0 | −14,040 | −1,404 |
| Todo | −68,285 | −33,712 | −17,540 | 0 | −15,872 | −1,161 |
| ThemeFollow、値の文字を残す | +51,610 | +25,163 | −7,544 | +1,302 | +32,016 | +673 |

- **XylemUI の `PrintMembers` は 3 つのアプリで 0 B になった**（基点で ThemeFollow 29,565 B・88 のメソッド、Counter 29,462 B・87、Todo 33,900 B・102）。Todo の枝に残る `PrintMembers` は、アプリ自身の record `Todo.TodoItem` の 188 B だけである（アプリの record の文字はアプリが決める、設計書 §0.1）。
- XylemUI の型の `ToString` は、ThemeFollow で 18,565 B（120 のメソッド）から 3,417 B（115）になった。残りはどれも型の名前を返すメソッドと、record struct の unboxing のスタブ（864 B、基点と同じ）である。
- **試しの a → b との違い:** 組の数は、試しの a → b（`ToString` −15,172、凍った文字列 −14,160、`rest` −1,425、合計 −60,322）と 24・8・11 B（合計 43 B）違う。43 B は、試しの e（`LayoutAlgorithm` に `sealed` を付けない形）の +34 B と、下の「行 TH2 の 15 の型の分」の +9 B の和である。基点から、15 の型だけを型の名前の形に戻したビルド（下の節の `th2name`、`sealed` を付けない形で、試しの e にあたる）への差は、合計 −60,288、`ToString` −15,157、凍った文字列 −14,152、`rest` −1,414 で、試しの a → b に e の +34 B の内訳（`ToString` の組 +15: `Flex` と `Block` の 8 B のコードと 2 B の GC 情報が残り、`LayoutAlgorithm` の 10 B が消え、`LayoutAlgorithm` の `ToString` の仮の印 5 B。凍った文字列 +8、スタックトレースの対応表 +11）を足した数と一致する。枝はそこから `Nullable<HighContrastColors>.ToString` の +9 B が `ToString` の組に加わる。`.dev/logs/th3i-sz/themefollow` の `base`・`th2name`・`head` の map を `.dev/mapgroups.py` で比べた。試しの map は残っていないので、試しの側の数は上の表から引いた。
- ThemeFollow の `rest` −1,414 B は、試しの a → b と同じ項目で、スタックトレースの対応表だけが上の 11 B 違う: スタックトレースの対応表 −1,040、`RuntimeHelpers.EnsureSufficientExecutionStack` と `InsufficientExecutionStackException` の構築子 −160（GC 情報 −13）、vtable −120（`InsufficientExecutionStackException` の 96 と、`LayoutAlgorithm`・`Block`・`Flex` が仮想の `PrintMembers` のスロットを失った 8 ずつ）、埋め込みのメタデータ −109、型のメタデータの表 −12、書き込みのデータ −8、外部参照の表 −4、埋め込みの実行時設定 +52（switch の値）。
- **値の文字を残す発行（+53,760 B）:** 基点では行 TH2 の 15 の型が型の名前だけを返していたが、このプロパティでは 15 の型も値の文字を書く。`printmembers` +25,163 B は、行 TH2 の記録（`docs/benchmarks/th2-record-tostring.md`）で 15 の型の `PrintMembers` が減った量と同じ数である。`frozen` +32,016 B は、行 TH2 の記録の凍った欄の名前 −31,920 B と、switch の名前の文字列 96 B（試しの c）の和である。`recordtext` +1,302 B は 6 つのアセンブリの `RecordText` で、試しの c と同じ数。この発行の枝の `PrintMembers` は 102 のメソッド、54,728 B だった。

### 行 TH2 の 15 の型の分

枝の worktree で、15 の型の `ToString` だけを `=> "FluentColors";` の形（行 TH2 の形）に戻した ThemeFollow を発行し（`-p:TreatWarningsAsErrors=false`。使われなくなった `using` の警告のため。コミットしていない）、枝と比べた。実行ファイルはどちらも 5,521,408 B。map の差は +9 B で、`Nullable<HighContrastColors>.ToString` の 1 つのノード（GC 情報 +10、コード −1）だけである。逆アセンブル（`dumpbin /disasm:nobytes`）では、行 TH2 の形では `lea rax,[__Str_HighContrastColors]` と `cmove` で中に展開し、枝では `jmp XylemUI_Core_XylemUI_HighContrastColors__ToString` で呼ぶ。呼ばれる側は、どちらも型の名前を返すだけである。設計書 §0.1 が除いた「`Nullable<T>` などの中に展開するかの数十 B の差」にあたる。

### パッケージの道

`XylemUI.Text`・`XylemUI.Imaging`・`XylemUI.Core` を版 `0.0.1-th3pkg` で `dotnet pack` し（Core のパッケージに `buildTransitive/XylemUI.Core.targets` が入ることを中身で確かめた）、リポジトリの外の、そのパッケージだけを参照するコンソールのアプリ（`PublishAot`、`new Rect(1, 2, 3, 4)` と `new Color(1, 2, 3)` の文字を出す）を NativeAOT で発行した。

| 発行 | 実行ファイル | XylemUI の `PrintMembers` | 出力 |
| --- | --- | --- | --- |
| そのまま | 964,608 B | 0 B | `Rect`、`Color` |
| `-p:XylemUIRecordValueTextSupport=true` | 980,992 B | 587 B（2 つのメソッド） | `Rect { X = 1, Y = 2, Width = 3, Height = 4 }`、`Color { R = 1, G = 2, B = 3, A = 255, Packed = 4278387201 }` |

パッケージの `buildTransitive` の targets が、リポジトリの外のアプリで switch を切り、プロパティで戻ることを確かめた。

### NativeAOT の実行ファイルを走らせる

`benchmarks/XylemUI.E2E` に、窓を開かない場面 `record-text` を足した（Core の record struct `Rect`、record class `DroppedText`、`LayoutAlgorithm` の派生 `Flex`、Text の `FontWeight` の文字を書く）。枝を NativeAOT で発行して 1 度走らせた出力:

```text
{"scenario":"record-text","build":"nativeaot",...,"rect":"Rect","dropped_text":"DroppedText","layout":"Flex","font_weight":"FontWeight"}
```

JIT（`dotnet run -c Release`）では `"build":"jit"` で、`"rect":"Rect { X = 1, Y = 2, Width = 3, Height = 4 }"`、`"layout":"Flex { Props = FlexProps { Direction = Row, … } }"` だった。`LayoutAlgorithm` に `sealed` を付けないので、NativeAOT の文字は派生の名前 `Flex` である。

### CI が確かめないこと

CI（`.github/workflows/ci.yml` の `./build.ps1`）は、テストを JIT でだけ走らせる。テストの確かめ (3) が守るのは `IsEnabled` の属性だけで、NativeAOT の側、つまり `XylemUI.Core.targets` の条件（`PublishAot` と `XylemUIRecordValueTextSupport`）、`BeforeTargets="PrepareForILLink"` の hook、パッケージの `buildTransitive` の道は、CI では確かめられない。これらを変える PR は、次を手で流す。

1. `dotnet publish samples/ThemeFollow -c Release -r win-x64 -p:IlcGenerateMapFile=true`（Visual Studio の Installer を `PATH` に入れて）で、`obj/Release/<TFM>/win-x64/native/ThemeFollow.map.xml` に `__PrintMembers` のノードが XylemUI の型で 0 個であること。`-p:XylemUIRecordValueTextSupport=true` で同じことをして、ノードが戻ること。
2. `dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>` の後、`<dir>/XylemUI.E2E.exe record-text`（窓を開かない）が `"build":"nativeaot"` で、`rect` などが型の名前であること。
3. パッケージの道を変えた時は、上の「パッケージの道」のとおり、Text・Imaging・Core を pack し、それだけを参照するリポジトリの外のアプリで 1. を確かめる。

### テスト

- `tests/Shared/RecordTextChecks.cs`（すべてのテストのプロジェクトにリンク）の確かめを、7 つのテストのプロジェクトの `RecordTextTests` が自分のアセンブリに当てる。開いた総称の record は 4 つで、Core のテストが `Handle<int>`・`DropTargetOptions<int>`・`EdgeInsets<int>` を、Primitives のテストが `SelectOptions<int>` を渡す。構築子を通らない値で値の枝が投げる record は、7 つのアセンブリに 1 つも無かった。
- 助けそのもののテスト（`tests/XylemUI.Core.Tests/RecordTextChecksTests.cs`、10 件）は、そのファイルの中の試しの record で、(1)〜(3)、開いた総称、抽象の record、投げる値の枝、switch の戻し、参照するアセンブリの一覧を確かめる。
- 変異: 23 個（Core の `RecordText` と `Rect`・`UiMessage`、助けの各確かめ、Theme.Fluent の `RecordText` と `FluentColors`、Primitives に渡す閉じた型）。すべて、そのテストが落ちた。

