## 0. 目標

Flutter / AvaloniaUI / GPUI と並ぶ完成度・性能を持つ、C#製のクロスプラットフォームネイティブデスクトップGUIフレームワークを自作する。
Electron / Tauri（Webエンジン依存、バンドルサイズ大、メモリ消費大、レンダリング遅延）を反面教師とし、ネイティブ・軽量・高速な配布形態を目指す。

**AIエージェントとの相性（副次的な価値）:** 主目標はあくまで人間が使う Flutter 級の GUI である。そのうえで、AI エージェントが UI を生成・検証・修正するループに向いた性質を、次の3つの要件として持つ。「AI が推論しやすいこと」を理由に API や機能を削ることはしない。

1. **型安全な C# API**: XAML / CSS / スタイル文字列を持たない。UI の誤りはコンパイルエラーとして現れ、エージェントは Roslyn の診断から修正できる（§2.13）
2. **ヘッドレス描画**: OS のウィンドウなしで描画し、PNG として取り出せる（§12.3）
3. **決定論的なテスト基盤**: 仮想クロックと `PumpAndSettle` により、タイミングに依存しないテストを書ける（§12.2）

動いているアプリを、AI エージェントが見て、入力を送る口は、開発者の道具（§12.6、行 D8）が持つ。命令の名前はテスト基盤にそろえるので、試した手順をそのままテストに写せる。

**配布形態**: リリースビルドは NativeAOT でネイティブコードにコンパイルし、.NET ランタイムのインストールを要求しない。**Windows/macOS は外部 DLL を持たない単一の実行ファイル/アプリバンドル**（HarfBuzz と、Windows の AccessKit は静的リンク。グリフのラスタライズは OS の DirectWrite / Core Text、§5.0.3・§9）。**Linux は自己完結したアプリケーションバイナリ＋システムライブラリ**（glibc・fontconfig・libdbus-1・GPUドライバ・Wayland/X11等）であり、「外部 DLL ゼロ」とは言わない。サイズ・起動時間の数値目標は §11.3 で扱う（実測前の仮説）。Electron/Tauriとの対比で重要なのは「バイナリが1個かどうか」ではなく「WebViewエンジンやCEFのような数百MB級の同梱ランタイムを持たないこと」。NativeAOT が同梱する .NET ランタイム（GC・型システム）は数MB規模であり、この方針と矛盾しない。

**自作するもの:** フレームワークの独自価値（Reactive・Layout・Invalidation・DisplayList・GPU レンダラ）は自作する。既存の重量級抽象化ライブラリ（Skia、CEF等）や、.NET 上の既存UIスタック（WPF・WinForms・WinUI・MAUI・Avalonia）にも乗らない。

**外部依存の基準:** 外部依存を避けること自体は目的ではない。避けたいのは、(1) 性能の最適化を自分たちの手元に置けなくなること、(2) 単一バイナリ化の障壁、(3) NativeAOT の障壁、の3つである。次の条件をすべて満たすライブラリは使ってよく、性能上の理由が実測で出たときに自作へ置き換える。

1. trim / AOT 警告ゼロで NativeAOT にリンクできる（リフレクションや動的コード生成に依存しない）
2. 単一バイナリを壊さない（Windows / macOS で追加の DLL を配布しない。ネイティブライブラリは静的リンクできる）
3. ホットパス（フレームの経路）に入る場合、アロケーションと呼び出しのコストを自分たちで測り、必要なら置き換えられる位置にある（公開 API の型として外へ漏らさない）
4. ライセンスが MIT 相当で、保守されている

継続的な仕様更新（Unicode年次改定、GPUドライバの互換性維持等）が個人〜小規模チームの手に負えない領域（HarfBuzz・FreeType・wgpu-native・SDL3）は、この基準を満たしたうえで意図的に依存する。外部依存を原則として禁止しない理由（D3 の Grill、Issue #441）: 守りたいのは性能の制御で、それは 3 つ目の条件（フレームの経路では測り、型を公開 API に出さない）が守る。禁止すると、OpenType と Unicode の改定に追いつけず、正しさで比べる相手と並べなくなる。比べた 3 つは、どれも外部の整形とテキストの部品に依存する（Flutter 3.47.8 の `DEPS` の harfbuzz 237 行目・icu 261 行目・skia 474 行目、Avalonia 12.1.4 の `Directory.Packages.props` の SkiaSharp 56 行目・HarfBuzzSharp 14 行目、zed v1.25.3 の `crates/gpui/Cargo.toml` の taffy 99 行目・accesskit 54 行目）。新しい依存は下の表に一行足し、[`dependencies` ルール](../../.cursor/rules/dependencies.mdc)の確認項目を通してから入れる。

**Dependency Decision Matrix**: 「これは自作か、依存か」の判断は本ドキュメント全体で繰り返し発生してきた。判断基準を一覧表として明示し、今後の設計判断（新しい要素を追加する際）の参照点とする。

| 要素                              | 自作 |           外部            | 理由                                                                                                                                                                                                 |
| --------------------------------- | :--: | :-----------------------: | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Reactive（§2.2）                  |  ○   |                           | フレームワークの独自価値そのもの                                                                                                                                                                     |
| Layout（§3）                      |  ○   |                           | GUIのコア機能、Taffyのアルゴリズムを参考にしつつ自前実装                                                                                                                                             |
| BiDi（§4.2）                      |  ○   |                           | アルゴリズムが相対的に安定、学習コストの割に依存回避の価値が高い                                                                                                                                     |
| Grapheme（§4.1）                  |  ○   |                           | Unicodeコアアルゴリズム、BiDiと同じ判断基準。.NET の `StringInfo` は使わない（§4.1）                                                                                                                 |
| Shaping                           |      |        ○ HarfBuzz         | OpenType仕様の継続更新コストが個人の手に負えない                                                                                                                                                     |
| UIA の provider（§4.4.1）         |      |   ○ AccessKit（Windows）   | provider・パターン・イベント・TextPattern を手書きの vtable で書くと継続保守のコストが個人の手に負えない（S10、Issue #623）。静的リンクで単一バイナリを保ち、NativeAOT に警告無くリンクできる（MIT/Apache-2.0） |
| Markdown の読み取り（§13.1）      |      |   ○ Markdig（`XylemUI.Markdown` だけ）   | CommonMark の決まり（仕様の例が 652 個）と追加の記法の継続更新のコストが個人の手に負えない。マネージドで依存が無く、単一バイナリを保つ（BSD-2-Clause、行 DV5） |
| Rasterization                     |      | ○ DirectWrite / Core Text / FreeType（Linux） | フォントレンダリングの複雑性、継続更新コスト。Windows と macOS は OS のラスタライザ（§5.0.3、T4 の Grill）                                                                                                                                                         |
| 画像のデコード（§5.0.4）          |      | ○ Wuffs（PNG・GIF・BMP）・libjpeg-turbo（JPEG）・libwebp（WebP。アニメーションは、同じ配布の libwebpdemux） | 画像は信頼できない入力。PNG・GIF・BMP は、メモリ安全な Wuffs が libpng より速い。JPEG と WebP は、手で書いた SIMD を持つ libjpeg-turbo と libwebp が Wuffs より速い（行 S11 の spike、Issue #730）。どの OS も同じデコーダで読み、静的リンクで単一の実行ファイルに入れる |
| 色の変換（§5.0.4）                |      |        ○ skcms           | 埋め込みの ICC を sRGB に直すのに必要な分だけを持つ（Skia、BSD-3。Flutter も Skia を通して使う） |
| アイコンのフォントの削り（§5.0.4） |      | ○ HarfBuzz の subset・Mono.Cecil（ビルドの機械だけ） | 使う字形だけを残すのに、HarfBuzz の subset（`harfbuzz-subset`）を使う。実行時にリンクする HarfBuzz は `-DHB_BUILD_SUBSET=OFF` で作るので（`vendor/build.ps1` 27 行目）、subset は、ビルドの機械（Windows・macOS・Linux）の向けに `HB_BUILD_SUBSET=ON` で別に作り、Theme.Fluent のビルドの道具として持つ。実行時にリンクする HarfBuzz は今のまま。残したフォントをアプリのアセンブリへ書き足すのに Mono.Cecil（MIT）を使う。どちらもアプリのビルドの中で動き、実行ファイルには入らない（IC1 の Grill の Q7、Issue #708） |
| Source Generator（§7「ショートカットと動作」、§4.11） |      | ○ Microsoft.CodeAnalysis.CSharp（ビルドの機械だけ） | `XylemUI.Generators` が、コンパイラの中で動作の名前の表を書く。Roslyn の API（MIT）に対して書き、アプリには入らない。生成したコードはリフレクションを使わない（行 KM1a）。アナライザー（`XylemUI.Analyzers`）も同じ API に対して書き、修正の提案（`XylemUI.Analyzers.CodeFixes`）は Microsoft.CodeAnalysis.CSharp.Workspaces（MIT）も使う。どちらもアプリには入らない（§2.2「アナライザー」、行 A1） |
| WebView（§5.0.6）                 |      | ○ WebView2（Windows。OS のランタイム、ローダーは静的） | 頁の描画は Chromium を持つ OS の部品に任せる（CEF は §0 のとおり持たない）。ローダーは公式の静的ライブラリ `WebView2LoaderStatic.lib` をリンクし、配る物は exe 1 つのまま。ローダーは 2026-12-23 にオーナーが決定（[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)）。使うのは別のパッケージ `XylemUI.WebView` だけ（2026-12-23 にオーナーが決定、[Issue #172 のパッケージの記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7996765487)）。2027-01-02 にオーナーが取り込みを許可し（[Issue #1810 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8296767842)）、行 WV1 で `Microsoft.Web.WebView2` 1.0.4402.50 の x64 と arm64 の静的ライブラリを取り込んだ。頁を 1 つ置いた NativeAOT の exe は、置かない exe より 64,512 バイト大きい。うち静的なローダーが約 24.8 KB、頁を置く C# のコードが約 39.1 KB（PR #2403）。ライセンスの文は `LICENSE-WebView2.txt` として `XylemUI.WebView` のパッケージに入れる（§9） |
| Linux GPU（§5.1）                 |      |       ○ wgpu-native       | ドライバ互換性対応の継続保守コスト                                                                                                                                                                   |
| Linux Window（§6.1）              |      |          ○ SDL3           | Wayland/X11の差異吸収コスト                                                                                                                                                                          |
| GPUレンダラ（§5.0/5.2）           |  ○   |                           | 独自設計（DisplayList、SDFシェーダー等）                                                                                                                                                             |
| 絵文字の一覧と名前（§13.1「絵文字の選択」） |  ○   |                           | Unicode の `emoji-test.txt` と CLDR の注記から、生成器（`tools/EmojiTableGen`）が C# の表を作る。データを読むライブラリは入れない。検索の割り当てと、実行ファイルに残る言語を自分で決めるためである。NativeAOT の実行ファイルは、使わないアプリには表が入らず（`samples/Todo` は部品のコードの変更で 512 バイト増える）、使うアプリでは英語だけで 141,312 バイト増え、日本語を足すとさらに 90,624 バイト、10 の言語を足すと 1,114,112 バイト増える。全部の言語を宣言して使うアプリは 9,502,720 バイト増える（[`docs/benchmarks/b8-emoji-size.md`](../benchmarks/b8-emoji-size.md)） |
| 言語ランタイム                    |      |    ○ .NET（NativeAOT）    | GC・型システム・BCL。NativeAOTで実行ファイルに同梱する                                                                                                                                               |
| Windows APIバインディング（§2.9） |      | ○ TerraFX.Interop.Windows | Win32 / COM（D3D11・DXGI・DirectWrite・UIA）の宣言を Windows SDK のヘッダから生成しているので、手で書いた宣言の誤り（構造体の配置、vtable の順）が入らない。生成されたバインディングだけで構成され、ランタイムの抽象層を持たないので、呼び出しは COM の vtable と P/Invoke を直接たどり、性能の制御を失わない（MIT）。使わない宣言は NativeAOT のトリミングで消え、単一バイナリを保つ |
| macOS / Linux APIバインディング   |  ○   |                           | macOS には相当品がないため、Obj-C ランタイムの呼び出しを自前で書く。Linux の C API（SDL3・wgpu-native・fontconfig・D-Bus）も `LibraryImport` で自前に宣言する                                        |
| GPU 抽象化ライブラリ              |  ○   |                           | Silk.NET・Vortice 等の GPU 抽象は使わない。バックエンドは §5.2 のとおり自前                                                                                                                          |
| ベクトル/行列型                   |      | ○ System.Numerics（BCL）  | `Vector2` / `Matrix3x2` / `Matrix4x4` はSIMD対応済みでランタイムに含まれる。追加依存にならない                                                                                                       |
| AI エージェントとの通信（MCP。§12.6） |      | ○ ModelContextProtocol.Core（端末の道具だけ） | 話し方の版が増え、古い版の相手とも話す必要がある（2026-07-28 の版は、つなぎ始めの手順を変えた）。公式の SDK（Apache-2.0。古い部分は MIT）は新旧の両方を話す。使うのは .NET tool の `xylemui-devtools` だけで、アプリの実行ファイルにも、アプリが参照するパッケージにも入らない（行 DT1、Issue #1771） |

新しい技術要素を追加する際は、この表に一行追加する形で判断根拠を残す運用とする。

**v1 の対象外（non-goal）:** Web（Wasm）とモバイル（iOS / Android）は v1 の対象外とし、将来の対応を保証しない。iOS は NativeAOT が使えるが、Android の NativeAOT は実験的で、Wasm はスレッド・P/Invoke・ネイティブライブラリの前提が大きく異なる。これらへの対応を理由に今の設計判断を縛らない。守るのは「Core が OS の型を参照しない」（§2.9.1）という既存の規則だけである。

### 0.1 C# / .NET 採用に伴う前提

- **ターゲット**: .NET 10（LTS）、C# 14。.NET 11 以降への追従は LTS 単位で行う。
- **ビルド構成**: リリースは NativeAOT。開発時は JIT で実行し、デバッガと .NET Hot Reload（`MetadataUpdateHandler` によるUI再構築フック、要件8）を使う。両構成で同じ挙動になるよう、フレームワーク本体は **trim / AOT 互換（警告ゼロ）** を必須とする。リフレクションに頼る仕組み（リフレクションベースのシリアライザ、動的コード生成）は使わず、必要な定型コードは Source Generator で生成する。
- **record の文字（行 TH3。Issue #1004 の Grill の 1 巡目と 2 巡目でオーナーが決定）**: 「両構成で同じ挙動」の例外である。出荷するアセンブリの record の `ToString` は、JIT（テスト、`dotnet run`、デバッガ）ではコンパイラが作るのと同じ値の文字（`Rect { X = 1, Y = 2, Width = 3, Height = 4 }`）を返し、NativeAOT の発行では型の名前（`"Rect"`）を返す。
  - **理由:** コンパイラが作る `ToString` は `PrintMembers` を呼び、すべての欄の名前と値を書く。`ToString` は `object` の仮想メソッドなので、どのコードも呼ばなくても、NativeAOT は作られる型の `PrintMembers` と欄の名前の凍った文字列を残す。`samples/ThemeFollow` では、86 の型の `PrintMembers` 29,565 B と凍った文字列 14,160 B で、この形で実行ファイルが 5,583,872 B から 5,521,408 B（−62,464 B、−1.12 %）になった。いつも型の名前を返す形と同じ大きさである（`docs/benchmarks/th3-record-switch.md`）。一方で、record を文字として読むのは xUnit の失敗の文とデバッガで、そこでは値が要る。Flutter・Avalonia・GPUI の幾何と色の型は、デバッグで値を出す。Flutter の `Diagnosticable` も、詳しい文字を assert の中でだけ作る（GitHub の `c02bb08`、`packages/flutter/lib/src/foundation/diagnostics.dart` 3087〜3095 行目）。ただし release の文字は型の名前でなく `<optimized out>#1a2b3` である（同じファイルの 2974〜2975 行目の `describeIdentity` が、`foundation/object.dart` 12〜19 行目の `objectRuntimeType` に `'<optimized out>'` を渡し、`objectRuntimeType` は assert の中でだけ型の名前を返す）。XylemUI は NativeAOT で型の名前を返す。1 巡目はこれを「Flutter と同じ形」と書いたが、2 巡目で release の中身が違うと直した
  - **形:** 各 record に次の `ToString` を書く。switch が切れていれば、ILC は `IsEnabled` を定数 `false` にし、値の枝と `PrintMembers` と欄の名前を落とす。型の名前は文字列で書く（型引数を持つ record の `nameof(EdgeInsets)` は CS0305 になる）。例の `RecordText` は、record のファイルが下の「switch」の名前空間を `using` で取り込んだ形である（試しは `global::XylemUI.RecordTextSwitches.Core.RecordText` と完全名で書いた）

    ```csharp
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "Rect";
        }

        var text = RecordText.Begin("Rect");                 // new StringBuilder("Rect").Append(" { ")
        return RecordText.End(text, PrintMembers(text));     // 真なら ' ' を足し、'}' で閉じる（Roslyn の合成と同じ並び）
    }
    ```

  - **switch:** 名前は `XylemUI.RecordValueText.IsSupported`。出荷する各アセンブリが internal の `RecordText` を 1 つずつ持ち、どれも同じ名前の switch を読む（2 巡目の決定 5）。Text と Imaging は Core が参照する側で、Core の internal を見られないからである。`IsEnabled` は `[FeatureSwitchDefinition("XylemUI.RecordValueText.IsSupported")] internal static bool IsEnabled => !AppContext.TryGetSwitch("XylemUI.RecordValueText.IsSupported", out bool enabled) || enabled;` で、既定は入り。同じ完全名の internal の型を InternalsVisibleTo でつながるアセンブリに置くと CS0436 になるはずなので（試していない）、名前空間はアセンブリごとに分け、`XylemUI.RecordTextSwitches.<アセンブリ>`（`Core`・`Text`・`Imaging`・`Primitives`・`Desktop`・`PlatformWindows`・`ThemeFluent`）にする（試しと同じ）。公開の API にはしない。アプリの record の文字はアプリが決める（下の `UiMessage` と同じ線）
  - **切る所（2 巡目の決定 3）:** `XylemUI.Core` のパッケージの `buildTransitive/XylemUI.Core.targets` が、`PublishAot` が true でアプリのプロパティ `XylemUIRecordValueTextSupport`（名前は PR #1020 の問い 3 でオーナーが決定）が true でない時に、`BeforeTargets="PrepareForILLink"` の target の中で `<RuntimeHostConfigurationOption Include="XylemUI.RecordValueText.IsSupported" Value="false" Trim="true" />` を足す。`PrepareForILLink`（`microsoft.net.illink.tasks` 10.0.15 の `build/Microsoft.NET.ILLink.targets` 203 行目）は、`Trim="true"` の項目から `_TrimmerFeatureSettings` を作る（同じファイルの 308 行目）。ILCompiler 10.0.15 の `build/Microsoft.NETCore.Native.targets` では、ILC のコンパイルが `PrepareForILLink` に依り（104 行目の `IlcCompileDependsOn`）、`_TrimmerFeatureSettings` を `--feature:` に（265 行目）、`RuntimeHostConfigurationOption` のすべてを `--runtimeknob:` に（266 行目。記録の「埋め込みの実行時設定 +52 B」）変える。target の中で足すので、ビルドの `runtimeconfig.json` には入らず、JIT の実行には届かない。`dotnet publish` でも `dotnet msbuild -t:Publish` でも効く（どちらも 5,521,408 B）。アプリが NativeAOT でも値の文字を残したい時は、`<XylemUIRecordValueTextSupport>true</XylemUIRecordValueTextSupport>` と書く。実装の PR で測った ThemeFollow は 5,637,632 B で、基点より 53,760 B 大きい。基点では行 TH2 の 15 の型が型の名前だけを返していたが、このプロパティでは 15 の型も値の文字を書くからである（記録の「実装」）。試しの 5,577,728 B（コンパイラの `ToString` より 6,144 B 小さい）は、15 の型を型の名前のままにし、名前を決める前のプロパティ `XylemUIRecordValueText` で測った数である。.NET 自身の feature switch と同じ形である。ILCompiler 10.0.15 の `build/Microsoft.NETCore.Native.targets` は、NativeAOT の既定として `EventSourceSupport` を false にし（38 行目）、`DebuggerSupport` が true でなければ `--feature:System.Diagnostics.Debugger.IsSupported=false` を渡す（304 行目）。SDK 10.0.404 の `Microsoft.NET.Sdk.targets` は、そのプロパティを `RuntimeHostConfigurationOption` に変える（547 行目）。`PublishAot` だけを条件にした `ItemGroup` は、ビルドの `runtimeconfig.json` にも入り JIT でも switch を切る。`_IsPublishing` は `dotnet publish` が立て、`dotnet msbuild -t:Publish` は立てない。試しで `-t:Publish` は、`SelfContained` を自分で渡すまで NETSDK1102 で止まった。SDK 10.0.404 の `Microsoft.NET.RuntimeIdentifierInference.targets` 87〜89 行目は、`_IsPublishing` が立った時だけ `SelfContained` を `PublishSelfContained` から決める。`_IsPublishing` を条件にした項目は、そのような発行では効かない。リポジトリの中では、パッケージを通らないので、NativeAOT で発行するプロジェクト（`samples` の Counter・Todo・ThemeFollow・HelloWindow・HelloText と `benchmarks/XylemUI.E2E`）が、`src/XylemUI.Text/XylemUI.Text.targets` と同じく `src/XylemUI.Core/XylemUI.Core.targets` を import する。試しで測ったのは ThemeFollow の csproj に置いた target である。実装の PR で、`XylemUI.Core` のパッケージを作り、それだけを参照するリポジトリの外のアプリで、`buildTransitive` の targets が switch を切り（XylemUI の `PrintMembers` 0 B、実行ファイルの文字は `Rect`）、`XylemUIRecordValueTextSupport` で戻ることを確かめた（記録の「実装」の「パッケージの道」）
  - **Core を参照しないアプリ:** targets は `XylemUI.Core` のパッケージだけが持つ。`XylemUI.Text` か `XylemUI.Imaging` だけを参照するアプリ（Core は両方を参照し、逆は無い）は、NativeAOT でも値の文字を持つ。これを意図した動きとする。XylemUI のアプリは `XylemUI.Desktop` を通して必ず Core を参照するので、これは Text や Imaging を部品のライブラリとして使う場合だけで、その record は Text の 22 と Imaging の 1 である。そのアプリが自分で同じ項目を書けば切れる
  - **当てる範囲（1 巡目の決定 2、2 巡目の決定 2）:** 出荷する 7 つのアセンブリ（Core、Text、Imaging、Primitives、Desktop、Platform.Windows、Theme.Fluent）のすべての record に、public・internal・private を問わず当てる。部品の行が足す options の record（行 B1・B12）も、行 TH2 が型の名前を返すようにした 15 の型（§13.2「値の型の文字列」）も含める。コンパイラの中で動く `XylemUI.Generators` と、テストだけで使う `XylemUI.Testing` の record は、コンパイラの `ToString` のままにする。record はふつうの struct や class に変えない（1 巡目の決定 5）
  - **抽象の基底:** `LayoutAlgorithm`（internal）の `ToString` に `sealed` を付けず、4 つの派生（`Block`・`Flex`・`Grid`・`Virtual`）がそれぞれ上の形を持つ（2 巡目の決定 4 が 1 巡目の決定 4 を改めた）。`sealed` で減るのは 34 B だけで、その代わり NativeAOT の文字が派生の名前でなく `"LayoutAlgorithm"` になる。`UiMessage`（public、アプリが派生を書く）も `sealed` を付けず、自身は上の形を持つ（値の枝の名前は `GetType().Name`）。アプリが書く派生の record の `ToString` はアプリのものとし、XylemUI は手を入れない
  - **抜けを止める（2 巡目の決定 1）:** 反射の確かめの助けを置き、出荷する 7 つのアセンブリのテストのプロジェクト（`XylemUI.<名前>.Tests`）がそれぞれ自分のアセンブリに当てる。
    - **助けの置き場（PR #1020 の問い 5 でオーナーが決定、2026-11-29。問い 1 の決定を改めた）:** 助けのソースを `tests/Shared/RecordTextChecks.cs` に置き、`tests/Directory.Build.props` が `tests/Shared/UiThreadFixture.cs` と同じくすべてのテストのプロジェクトにリンクする。下の「並列のテストとの関係」のコレクション `RecordTextGroup` の定義は別のファイル `tests/Shared/RecordTextGroup.cs` に置き、出荷する 7 つのアセンブリのテストのプロジェクト（それぞれ `RecordTextTests` を持つ）にだけリンクする（PR #1024 でオーナーが決定、2026-11-30）。すべてのプロジェクトにリンクすると、そのコレクションのテストを持たないプロジェクトで xUnit が xUnit1073（使われないコレクションの定義）を出し、それを `#pragma` で黙らせることは `.cursor/rules/engineering.mdc` が禁じるからである。問い 1 は「`XylemUI.Testing` の internal にし、7 つのテストのプロジェクトに `InternalsVisibleTo` で見せる」と決めたが、`Directory.Build.props` は `src/` の下のすべてのプロジェクト（免除は Analyzers・Analyzers.CodeFixes・Generators だけ）に `IsAotCompatible` を付け、警告をエラーにする。助けの `GetTypes()` の戻りから名前でメンバーを探すと IL2075 になり、`aot.mdc` はそれを `[DynamicallyAccessedMembers]` などで黙らせることを禁じる。テストのプロジェクトは `src/` の外で、`IsAotCompatible` を付けない（JIT だけで走る）。リンクする形なら `InternalsVisibleTo` も要らず、公開の API にもならない（上の「アプリの record の文字はアプリが決める」と合う）。ほかの案は、`XylemUI.Testing` だけを `IsAotCompatible` の外にすること（`XylemUI.Testing` はアプリのテストが参照するパッケージで、そのうち反射を使うのはこの助けだけになる）である
    - **record の見つけ方:** アセンブリの全型（private の入れ子も）を `GetTypes()` で調べ、`[CompilerGenerated]` が付き `StringBuilder` を取る `PrintMembers` を持つ型を record とする
    - **(1) コンパイラの `ToString` でない:** `ToString` に `[CompilerGenerated]` が付いていない。開いた総称の定義と抽象の型にも、そのまま当てる
    - **(2) 両方の枝の文字:** switch が入っている時は `"<型の名前> { "` で始まる文字を、切った時は型の名前だけを返す。値は `RuntimeHelpers.GetUninitializedObject` で作り、構築子を通らない。switch を読まない本体や、switch を static の欄に覚える本体（JIT の実行時に切り替わらない）を見つける。次の型は、そのままでは値を作れないので、こう扱う
      - **開いた総称の record**（今は `Handle<T>`・`DropTargetOptions<T>`・`EdgeInsets<T>`・`SelectOptions<T>`、行 B1 の `SegmentedButtonOptions<T>`）: 助けは型を作らない（`MakeGenericType` を使わない）。テストのプロジェクトが閉じた型を `typeof(Handle<int>)` のようにソースに書いて渡し、助けはそれを (2) に当てる。閉じた型を渡されなかった開いた総称の record があれば、助けは落ちて、その型を名指す。今の 4 つの制約（無し、`notnull`、`struct`）は、どれも `int` で満たす
      - **抽象の record**（`LayoutAlgorithm`・`UiMessage`）: 抽象の型には `GetUninitializedObject` が投げるので、(2) を飛ばす。`LayoutAlgorithm` の 4 つの派生は、それぞれ record として (2) を受ける。`UiMessage` の派生は出荷するアセンブリに無いので、Core のテストが `base.ToString()` を呼ぶ派生の record を 1 つ書き、それで基底の枝を確かめる
      - **初期化していない値で値の枝が投げる record**（null の欄を使う計算つきの get など。今いくつあるかは数えていない）: 助けは投げたことを型の名前と一緒に報告して落ちる。テストのプロジェクトが、その型の値を作る関数を渡すと、助けはそれで (2) を確かめる。切った枝は欄を読まないので、どの型も値を作らずに確かめられる
    - **(3) 属性:** アセンブリの `RecordText.IsEnabled` に `[FeatureSwitchDefinition("XylemUI.RecordValueText.IsSupported")]` が付いている。属性を消すと、JIT では何も変わらないのに NativeAOT で 62 KB が戻る。その穴をふさぐ
    - **並列のテストとの関係:** switch はプロセスに 1 つで、(2) の切った枝は `AppContext.SetSwitch` で switch を切る。テストは並列に走る（`.cursor/rules/testing.mdc`「Structure」）ので、助けは切った switch を `finally` で戻し、助けのテストは `DisableParallelization = true` のコレクション（`tests/Shared` に置く `RecordTextGroup`）で走る。record の値の文字を確かめるテスト（書き替える行 TH2 の 15 の型のテストなど）も、同じコレクションに入れる。`DisableParallelization` のコレクションは、そのプロジェクトのほかのテストと並んで走らない（今の `HeavyWorkGroup` などと同じ使い方）
    - **新しく出荷するアセンブリ:** 7 つの名前の一覧を `tests/Shared` に置く。助けは、当てたアセンブリが参照する `XylemUI.*` のアセンブリを読み、一覧にも外す一覧（コンパイラの中で動く `XylemUI.Generators`・`XylemUI.Analyzers`・`XylemUI.Analyzers.CodeFixes` と、テストだけで使う `XylemUI.Testing`・`XylemUI.Testing.D3D11`・`XylemUI.Testing.XUnit`）にも無いアセンブリが record を持てば落ちる。アプリに入るのに今 record を持たない `XylemUI.Rendering.D3D11` は、どちらの一覧にも入れず、record が入った時に落ちるようにする（`XylemUI.Platform.Windows` が参照するので、その確かめで読まれる）。どれからも参照されない新しいアセンブリは、この確かめでは見つからず、そのテストのプロジェクトが一覧に足して助けを呼ぶ。行 DT1 で `XylemUI.DevTools` を足し、一覧は 8 つになった
    - **試しで流したもの:** (1) だけを Core・Text・Imaging の 139 の record に当てた（23.6 ms、試しの枝のコミット `436983a`）。(2) と (3) は流していない。(2) にあたる手作業のテスト 3 つ（`Rect`・`Size`・`LayoutAlgorithm` の派生の値の文字と、切った後の `"Rect"`・`"LayoutAlgorithm"`、コミット `48e27ca`）だけである。アナライザーと生成器は採らなかった（`docs/design-decisions.md`「デザインシステム / Gallery」の TH3）
  - **実装の PR:** 1 つにする（PR #1020 の問い 2 でオーナーが決定、2026-11-29）。中身は、7 つのアセンブリの `RecordText`、すべての record の `ToString`（行 TH2 の 15 の型を含む）、`XylemUI.Core.targets` とそのパッケージの指定、リポジトリの 6 つのプロジェクトの import、`tests/Shared` の助けとコレクション、7 つのテストのプロジェクトのテスト（閉じた総称の型と、値を作る関数を渡すもの）、行 TH2 の 15 の型の今のテスト（`FluentThemeTests.ToString_EachValueType_ReturnsTheTypesName` ほか）を JIT の値の文字に書き替えること。測るもの: ThemeFollow と Counter の NativeAOT の実行ファイルと ILC の map を、枝の基点と比べる。ThemeFollow の `PrintMembers` が 0 B であること、行 TH2 の 15 の型の分が今の型の名前の形と同じ大きさ（`Nullable<T>` などの中に展開するかの数十 B の差を除く）であることを、記録 `docs/benchmarks/th3-record-switch.md` に足す。`XylemUI.Core` のパッケージを作り、それを参照するアプリで `buildTransitive` の targets が効くこと（`PrintMembers` が 0 B）も確かめる。NativeAOT の実行ファイルを 1 度走らせ、record の文字が型の名前になることを見る（窓を開かない `benchmarks/XylemUI.E2E` の場面に、record の文字を出力する 1 行を足す形など）。試しは実行ファイルを走らせず、逆アセンブル（`lea rax,[__Str_Rect]; ret` の形）で確かめただけである
  - **実装の PR で測ったこと（記録 `docs/benchmarks/th3-record-switch.md` の「実装」、基点 `1fd8f98`）:** 166 の record に当てた。ThemeFollow 5,583,872 → 5,521,408 B、Counter 5,477,376 → 5,414,912 B（どちらも −62,464 B）、Todo 6,037,504 → 5,965,824 B（−71,680 B）で、3 つとも XylemUI の `PrintMembers` が 0 B になった。行 TH2 の 15 の型の分は、型の名前の形と実行ファイルが同じ大きさで、map の差は `Nullable<HighContrastColors>.ToString` の +9 B だけだった。`XylemUIRecordValueTextSupport` を true にした ThemeFollow は 5,637,632 B（基点より +53,760 B。行 TH2 の 15 の型も値の文字を書くため）。パッケージの道は上の「切る所」に書いた。E2E の場面 `record-text` を NativeAOT で走らせると、文字は `Rect`・`DroppedText`・`Flex`・`FontWeight` だった
- **グローバリゼーション**: フレームワーク本体は .NET のカルチャ依存API（カルチャ依存の文字列比較・`StringInfo` 等）に依存しない。テキスト処理は自前の Unicode 実装（§4）で行い、文字列比較は Ordinal とする。これによりアプリは `InvariantGlobalization=true` で動かせ、Linux で `libicu` を要求しない（§6.3、§9）。ローカライズ（辞書、複数形、数値と日付の書式）も、.NET のカルチャを通さずに自前で持つ（§4.11）。
- **unsafe の範囲**: `unsafe` / 関数ポインタ / `Span<T>` の再解釈は Interop 層と Render 層に限定する。Core（Reactive・Layout・Invalidation）は safe なコードで書く。
- **Nullable 参照型**: 全プロジェクトで有効化する。
- **擬似コードの表記**: 本ドキュメントのコードは C# の擬似コードである。MoonBit 版からの読み替えは次のとおり。
  - `Option[T]` → `T?`（値型は `Nullable<T>`、参照型は nullable 参照）
  - ペイロード付き enum → ホットパスでなければ `abstract record` の派生型。毎フレーム大量に生成するもの（`ForOp` 等）は「種別 enum ＋ フィールド」の `struct` にしてアロケーションを避ける
  - trait → interface（`I` 接頭辞）
  - `Array[T]` → `List<T>` または `T[]`、`Map[K, V]` → `Dictionary<TKey, TValue>`
  - `Float` → `float`、`UInt64` → `ulong`
  - `abort()` → `Invariant.Fail(...)`。debug ビルドでは `InvariantViolationException` を投げる（デバッガはそこで止まり、テストは捕捉して確かめられる。`Debug.Fail` はデバッガがないとプロセスを終了させ、テストで確かめられないため使わない。S2）。release ビルドでは `Environment.FailFast` でプロセスを終了する（状態の復旧は試みない。MoonBit 版の `abort` と同じクラッシュ・ファスト方針）
  - 命名は C# の規約に従う（型・メソッド・プロパティは PascalCase、private フィールドは `_camelCase`）

### 0.2 MoonBit 版からの主な変更点

| 項目                               | MoonBit 版                                      | C# 版                                                                                                                                   | 参照    |
| ---------------------------------- | ----------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- | ------- |
| ネイティブ連携                     | C / C++ / Obj-C のシム層が必須                  | P/Invoke と unmanaged 関数ポインタで OS API を直接呼ぶ。Windows の宣言は TerraFX.Interop.Windows。中継層（shim）は、P/Invoke で書けない API（C のマクロ、`static inline`、可変長の引数、C++）だけの例外で、どの OS も同じ規則で判断する（D3 の Grill、行 P06 で決める）。画像のデコーダの shim は、この例外に当たる Wuffs（`static inline` と C++ の `wuffs_aux`）を包み、同じ口に、直に呼べる libjpeg-turbo と libwebp もそろえる（3 つのデコーダを C# から 1 つの口で呼ぶ。§5.0.4、IM1 の Grill の Q8） | §2.9    |
| GC とネイティブ境界                | GC 特性が未検証。GC ルート登録方法から要検証    | .NET GC は移動する（コンパクションあり）前提で設計できる。OS へは世代付き整数IDのみ渡す                                                 | §2.12   |
| スレッド                           | GC 安全性のため全コードを単一スレッドにピン留め | ランタイム自体はどのスレッドでも安全。Core の型は UI スレッドアフィンとし、実行時チェックで守る                                         | §2.12   |
| アリーナ                           | struct が参照型のため `get` が生きた参照を返す  | `UiNode` は値型。`ref` 返しで扱い、配列の再確保をまたいで `ref` を保持しない                                                            | §2.5    |
| 再入ガード                         | defer / finally が無く手動で戻す                | `try` / `finally`（`using` ＋ `ref struct`）で必ず戻す                                                                                  | §2.11.1 |
| DisplayList のアップロード         | `Bytes` へ手動パック                            | unmanaged struct 配列を `MemoryMarshal.AsBytes` でゼロコピー転送                                                                        | §5.0.1  |
| テキストのオフセット単位           | UTF-8                                           | UTF-16 コード単位（`string` と OS の IME / a11y API に合わせる）                                                                        | §4.3    |
| パッケージ名                       | `moonbit-gui` / `moonbit-text`                  | `XylemUI.Core` / `XylemUI.Text`（名前空間も `XylemUI.*`）                                                                               | §2.9.1  |
| スパイク結果（S1〜S9、V1〜V3、C0） | MoonBit 版で検証済み                            | 得られた知見は設計に残す。C# 版で再検証する（§10.5）                                                                                    | §10.5   |

---

