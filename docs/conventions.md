# 開発規約

コードレビューで同じ指摘を繰り返さないための規約をまとめる。エージェントが守る強制力のある規約は `.cursor/rules/` にあり、本書はその人間向けの要約と、ディレクトリ構成の正本である。設計の中身は [design.ja.md](./design.ja.md) にある。

## ディレクトリ構成

プロジェクトやフォルダは、それを必要とする Issue の PR で作る。先回りして空のものを作らない。プロジェクトを追加した PR で、下の表に1行足す。

```text
XylemUI.slnx                 ソリューション（.sln は使わない）
global.json                  .NET SDK の固定（10.0 系）
Directory.Build.props        全プロジェクト共通の設定（警告はエラー、解析、AOT 互換、パッケージ情報）
Directory.Packages.props     パッケージのバージョン（Central Package Management）
BannedSymbols.txt            エンジン側で禁止する API（実時間・スリープ・リフレクション等）
.editorconfig                命名・スタイル・解析ルールの重大度
.csharpierrc.json            フォーマッタ（CSharpier）の設定
.config/dotnet-tools.json    ローカルツール（CSharpier）
build.ps1                    ローカルのゲート（CI も同じスクリプトを実行する）
tools/                       リポジトリの生成器（`tools/UnicodeTableGen`・`tools/LanguageSubtagGen`・`tools/CldrTableGen`）と道具（`tools/FluentIconsTool`・`tools/FlutterArbImport`）
docs/                        設計・判断・ロードマップ・規約（本書）
.cursor/rules/               エージェント向けの規約
.agents/skills/              スキル（.claude/skills/ からジャンクションで参照）
.github/                     Issue / PR テンプレート、CI
```

| プロジェクト | 責務 |
| --- | --- |
| `src/XylemUI.Core` | エンジン本体。現時点では UI スレッドの記録と検査（`UiThread`）、世代付きハンドルとアリーナ（`Handle<T>`・`Arena<T>`）、不変条件（`Invariant`）、フレームスケジューラの契約（`IFrameScheduler`）、同期描画のガード（`SynchronousRenderGuard`）、UI スレッドのキュー（`UiMessage`・`IUiDispatcher`・`UiDispatcher`）と `SynchronizationContext`、Reactive（`Signal<T>`・`Computed<T>`・`Effect`・`ReactiveRuntime`・所有ツリーの `Scope` と `ScopeTracker`、`Reactive/`）、UI ツリーと Invalidation と Block / Flex の layout（`UiTree`・`Invalidation`・`LayoutEngine`、`Layout/`）、ポインタの入力（`PointerInput`・`PointerEvent`・`WindowInput`・`NodeInput`、`Input/`）、部品の API（`Element`・`Elements`・`ElementExtensions`・`NodeProperty<T>`・`NodeTextWriter`・`TextLayout`、`Elements/`）、描画命令（`Color`・`DisplayList`・`DisplayListReader`・`GlyphInstance`、`Rendering/`。`DrawText` のため `XylemUI.Text` を参照する）、ヘッドレスのテストと開発者の道具が共に使う検索・キーの入力・PNG の書き手（`TreeSearch`・`UsKeyboard`・`PngWriter`、`Inspection/`） |
| `src/XylemUI.Platform.Windows` | Win32 バックエンド。ウィンドウ、`[UnmanagedCallersOnly]` のウィンドウプロシージャと例外バリア、`NativeHandleTable`、`MsgWaitForMultipleObjectsEx` で待つメッセージループとフレームスケジューラ、他スレッドからの起床、`WM_SIZE` からの同期描画、ループでのキューの取り出しと `SynchronizationContext` の設定、スワップチェーンの待機オブジェクトをフレームクロックにする、DirectWrite のフォールバック（`DirectWriteFontProvider`）とグリフのラスタライズ（`DirectWriteGlyphRasterizer`、グレースケールと ClearType、色のグリフは COLRv0 の層を CPU で重ねる）、ウィンドウのいるモニタの文字の描き方の読み取り（`Win32TextRendering`、`Win32Window.TextRendering`）（`net10.0` と `[assembly: SupportedOSPlatform("windows10.0.22000")]`、unsafe 可）。行 PL1 で Windows のホスト（`Win32PlatformApp`・`Win32PlatformWindow`、設計書 §6.0）になり、窓と `XylemUI.Rendering.D3D11` のレンダラを組にするので、Rendering.D3D11 を参照する（Issue #877 の Grill でオーナーが決定）。`[assembly: PlatformHost(typeof(Win32Host))]` で名乗り、アプリのモジュールの初期化子が `Win32Host.Register` を呼ぶ（設計書 §6.0「ホストの選び方」） |
| `src/XylemUI.Rendering.D3D11` | D3D11 のレンダラ（`D3D11Renderer`）。`DisplayList` を描く。デバイス・スワップチェーン・シェーダ・`ResizeBuffers`・グリフアトラスのテクスチャ配列（グレースケール・ClearType・色のグリフ）とアップロード・readback、グリフのカバレッジのガンマとコントラストの補正、ClearType のデュアルソースのブレンド（`net10.0` と `[assembly: SupportedOSPlatform("windows10.0.22000")]`、unsafe 可）。行 PL1 で、Windows のホスト（Platform.Windows）が参照する側になった。ホストは public のメンバーだけを使うので、Platform.Windows への `InternalsVisibleTo` は無い（設計書 §6.0） |
| `src/XylemUI.Text` | テキストのパイプライン。HarfBuzz の `LibraryImport`、`Font`・`TextShaper`・`TextLanguage`・`GlyphAtlas`・`IGlyphRasterizer`（OS ごとのラスタライザが実装する、設計書 §5.0.3）・`GlyphCoverage`・`TextRenderingParameters`、生成した Unicode の表と書記素（`Unicode/`）と改行の候補（`LineBreak/`）（`net10.0`、unsafe 可）。NativeAOT のアプリは `XylemUI.Text.targets` を取り込む |
| `src/XylemUI.Imaging` | 画像のデコード（設計書 §5.0.4）。`native/imaging/xylemui_image.c`（Wuffs・libjpeg-turbo・libwebp を包む C の shim、`vendor/build.ps1` が作る）の P/Invoke、`ImageDecoder`（BGRA の premultiplied）、JPEG の EXIF の向き（`Exif`）、ICO の入れ物（`Ico`）。Platform.Windows が色のグリフの PNG を読む |
| `src/XylemUI.Primitives` | 見た目のない部品（設計書 §13.1）。今は `Primitive.Button`（押せることと押した状態だけを持つ箱） |
| `src/XylemUI.Primitives.Translations` | Primitives の文言（`PrimitiveStrings`）の訳（設計書 §4.11「部品の文言」）。Flutter 3.47.8 の ARB から取り込んだ 82 言語と、Flutter に無いメッセージの日本語。`[assembly: MessageTranslations(typeof(PrimitiveStrings), ...)]` で書く。行 LC4 の実装の 2 つ目で作る |
| `src/XylemUI.Theme.Fluent` | Fluent 2 のテーマ（設計書 §13.2）。今はアイコン（§5.0.4）: `FluentIcons`（`tools/FluentIconsTool` が `vendor/out/fluent` の JSON から生成した `FluentIcons.g.cs`）と、最初の字形でフォントを登録する `FluentIconFonts`。使うプロジェクトは `XylemUI.Theme.Fluent.targets` を取り込み、使う字形だけがビルドで残る。Fluent UI System Icons の MIT の表示は `LICENSE-FluentSystemIcons.txt` |
| `src/XylemUI.WebView` | まだ無い。行 WV1 で作る。Windows の WebView（設計書 §5.0.6）: WebView2 の COM を自分の宣言で呼び、公式の `WebView2LoaderStatic.lib` を静的にリンクする。WebView を使うアプリだけが参照する |
| `src/XylemUI.Desktop` | アプリの起動（`XylemApp.Run`・`WindowOptions`）と、最後の窓を閉じたら終える数え方。アプリのモジュールの初期化子が登録したホスト（Core の `PlatformHostRegistry`）から `IPlatformApp` を作り、窓は契約（`IPlatformApp.OpenWindow`）で開いて Core の窓の核（`WindowCore`）につなぐ（設計書 §6.0）。ホストが登録されていなければ、RID を名指しして投げる。どのホストも参照せず、OS の型を使わない（`net10.0`） |
| `tools/FluentIconsTool` | Theme.Fluent のビルドの道具（設計書 §5.0.4）。`keep` はアプリのコンパイルの後に、IL から `FluentIcons` のゲッターへの参照を集め、その字形だけを HarfBuzz の subset（`vendor/out/win-x64/tool`）で残し、Mono.Cecil でアプリのアセンブリへリソースとして書き足す。`generate` は `FluentIcons.g.cs` を書く。ビルドの機械で動き、アプリには入らない |
| `src/XylemUI.Generators` | Source Generator（設計書 §7「ショートカットと動作」）。今は `ActionTableGenerator`: `[Action]` を付けた動作の型から、名前の表（`XylemUI.Generated.<アセンブリ>Actions`）と、アプリのモジュール初期化子を書く。モジュール初期化子は、参照するアセンブリの動作の表と、既定のキーの行（`[assembly: DefaultKeyBindings]`、設計書 §7「既定のキーと動作」）を登録し、アプリ自身の `[assembly: WindowTheme(typeof(...))]` が名指す型の `Wrap` を `WindowRoot.SetWrapper` に渡す（設計書 §13.2「根で置くもの」。2 つは XYLEM010、`Wrap` が無ければ XYLEM011）。コンパイラの中で動き、アプリには入らない（`netstandard2.0`、Roslyn のコンポーネント）。リポジトリの中では、`Directory.Build.props` が全プロジェクト（Generator 自身、`XylemUI.Core`、Core が載る `XylemUI.Text` と `XylemUI.Imaging` を除く）にアナライザとして足す。実行ファイル（テスト、サンプル、ベンチマーク）は、これが無いと既定のキーが効かない。`XylemUI.Core` は、パッケージに入れるために自分で参照する。参照したアセンブリの `[assembly: PlatformHost(typeof(...))]` を読み、アプリのモジュールの初期化子からその型の `Register()` を呼ぶ（設計書 §6.0「ホストの選び方」。2 つは XYLEM008、`Register` が無ければ XYLEM009） |
| `src/XylemUI.Analyzers` | アプリの開発者に配るアナライザー（設計書 §2.2「アナライザー」、行 A1）。XYLEM100（UI スレッドの外で `[UiThreadOnly]` の API を呼ぶ）、XYLEM110（反応する多重定義がある引数での 1 度だけの `Get()`）、XYLEM111（`Effect.Create`・`Computed.Create` への async ラムダ）、XYLEM120（`await` の後の Effect・cleanup・要素の生成）、XYLEM130（子のある箱への `For`）、XYLEM140（メッセージの辞書の上書きが 2 つの版の片方だけ。行 LC4）。規則ごとの文書は `docs/analyzers/`。`XylemUI.Core` を参照せず、型と属性を名前で探す（`netstandard2.0`、Roslyn のコンポーネント）。`XylemUI.Core` のパッケージの `analyzers/dotnet/cs` に入る。リポジトリの中では、`Directory.Build.props` が全プロジェクト（アナライザー自身の 2 つとそのテストを除く）にアナライザとして足す |
| `src/XylemUI.Analyzers.CodeFixes` | アナライザーの修正の提案。XYLEM110 の `Text(string)` を `Text(() => …)` に、`XylemUI.*` の中の CS0118 を `Elements.Text(...)` に直す。Workspaces を参照するので、規則と別のアセンブリにする（RS1038）。パッケージと `Directory.Build.props` での扱いは `XylemUI.Analyzers` と同じ |
| `tools/UnicodeTableGen` | Unicode の表の生成器（設計書 §4.1、§8.13）。`vendor/versions.lock` の `unicode-ucd` のバージョンと SHA-256 で UCD を取り、`src/XylemUI.Text/Unicode/UnicodeData.g.cs` を出力し、適合のテストのファイルを `tests/XylemUI.Text.Tests/Unicode/` に写す。ラテン文字を ASCII の英字に読み替える表 `src/XylemUI.Primitives/LatinLetters.g.cs` も出力する（設計書 §13.1 の「あいまい検索」）。出力はリポジトリに入れ、ゲートは生成器を動かさない |
| `tools/LanguageSubtagGen` | `Locale` の読み替えの表の生成器（設計書 §4.11「ロケール」、行 LC1）。落とした IANA の Language Subtag Registry のパスを受け、廃止された言語と地域、古い形のタグ、冗長なタグの置き換え先と、拡張言語の前置きから `src/XylemUI.Core/Localization/LocaleSubtags.g.cs` を出力する。登録簿の File-Date を出力に書く。出力はリポジトリに入れ、ゲートは生成器を動かさない |
| `tools/CldrTableGen` | CLDR の表の生成器（設計書 §4.11「書式」、行 LC2）。`vendor/versions.lock` の cldr-json のバージョンと SHA-256 で json-full の zip を取り、ロケールごとの複数形・数値・日付の表と入口（`CldrLocales`）、likelySubtags の表を `src/XylemUI.Core/Localization/Cldr/` に出力する。出力はリポジトリに入れ、ゲートは生成器を動かさない |
| `tools/FlutterArbImport` | 部品の文言の訳の取り込み（設計書 §4.11「部品の文言」の「取り込みの道具」、行 LC4）。`tools/FlutterArbImport/flutter-l10n.lock` が固定した Flutter 3.47.8 の ARB を SHA-256 で確かめて読み、雛形が `x-xylem-flutter` で示した鍵の訳を、鍵の名前の順に `src/XylemUI.Primitives.Translations/l10n/` に、Flutter の `LICENSE` を `LICENSE-Flutter.txt` に書く。手で書いた鍵は残す。未翻訳の一覧は書かない（生成器が求める）。出力はリポジトリに入れ、ゲートは道具を動かさない |
| `samples/HelloText` | テキストをシェーピングしてラスタライズするコンソールのサンプル。`--auto` で S8a の検査と計測をして終了する。`--atlas-sizing` はアトラスの大きさを決める測定（S8b）（`PublishAot`。フォントは埋め込みリソース） |
| `benchmarks/XylemUI.E2E` | End-to-end の計測（M1a、`docs/benchmarks/m1-baseline.md`）。起動・アイドル・フレーム・入力の代理指標・テキスト込みのリサイズ・Scope の cleanup（ADR 0001）など。`external` は他のフレームワークのアプリを、`app-startup` は部品の API のアプリ（`samples/Counter`）の起動を、プロセスの外から測る（`PublishAot`、記録するがゲートにしない） |
| `benchmarks/MessagesRegistration` | アセンブリをまたぐ辞書の大きさの確認（行 LC3、`docs/benchmarks/lc3-registration-size.md`）。`tests/Fixtures` の辞書と翻訳を参照するアプリで、`measure.ps1` が 4 つの形を NativeAOT で発行し、宣言しないロケールのクラスと文が残らないことを ILC のマップと実行ファイルで確かめる（`PublishAot`、記録するがゲートにしない） |
| `benchmarks/PrimitiveTranslationsSize` | 部品の文言の訳の大きさの確認（行 LC4、`docs/benchmarks/lc4-translations-size.md`）。`measure.ps1` が、訳を参照しない形、宣言しない形、`ja` を宣言した形、すべてのロケールを宣言した形を NativeAOT で発行し、実行ファイルの増分と、残ったロケールのクラスと文を確かめる（`PublishAot`、記録するがゲートにしない） |
| `benchmarks/compare` | 比較のための同じ場面のアプリ（Avalonia・Flutter・GPUI）と、`build.ps1`・`measure.ps1`・`summarize.py`。リポジトリのビルドの設定は引き継がない |
| `samples/HelloWindow` | D3D11 で矩形と 1 行のテキストを描くウィンドウのサンプル。`--auto` で S1・S7・S8b の検査（120 フレーム、フレームの CPU 時間）をして終了する。画素とテキストのインクは `OffscreenRenderTests` が確かめる（P02a2）（`PublishAot`。フォントは埋め込みリソース） |
| `src/XylemUI.Testing` | テスト基盤（設計書 §12、行 P02a）。UI スレッドを 1 つ持つ `HeadlessSession`、OS のウィンドウを作らない `HeadlessApp`（ポインタ・キーボード・フォーカスの注入、`PumpAndSettle`、`Find` / `FindAll`、`AssertNoLeakedScopes`、`SaveScreenshotAsync`、`MatchesGoldenAsync`）、描画を差し込む `HeadlessRenderer`、PNG の読み書き、仮想の時計 `TestTime`、テスト用のフォント（`TestFontProvider`、`Fonts/` の OFL のサブセットを埋め込む）、`PerformanceAssert.DoesNotAllocate`。Core の internal を `InternalsVisibleTo` で使う（`net10.0`。時計とスレッドを持つので `BannedSymbols.txt` の外） |
| `src/XylemUI.Testing.D3D11` | ヘッドレスのアプリに差し込む WARP の描画（`WarpRenderer`、設計書 §12.3「差し込み」）。`D3D11Renderer` をウィンドウなしでテクスチャに描かせ、フレームを読み戻す。グリフは DirectWrite で描く（`net10.0-windows10.0.22000.0`） |
| `src/XylemUI.DevTools` | 開発者の道具（設計書 §12.6、行 DT1）。アプリが `DevTools.Enable()` で入れ、同じ利用者の端末や AI の道具が、名前付きパイプから動いているアプリの木を見る。普通の発行では、スイッチ `XylemUI.DevTools.IsSupported` が外す（`net10.0`） |
| `src/XylemUI.DevTools.Cli` | 端末と AI エージェントの道具 `xylemui-devtools`（設計書 §12.6、行 DT1）。.NET tool で、動いているアプリの口につなぐ。`mcp` は MCP のサーバーになる。名前空間は `XylemUI.DevToolsCli`（`XylemUI.DevTools` は型の名前なので、その下に名前空間を作れない）。ほかの XylemUI のプロジェクトを参照せず、コンソールを使うので、エンジンの禁止 API の一覧から外す（`net10.0`） |
| `src/XylemUI.Testing.XUnit` | xUnit v3 の `[UiFact]` / `[UiTheory]`。テストのクラスと本体を `HeadlessSession` の UI スレッドで動かす（`net10.0`） |
| `samples/Counter` | 部品の API の最初のアプリ（設計書 §2.13）。`Column` に `Text`（`clicks: N`）と `Button`。テストが根の関数（`CounterApp.Counter`）を使う（`PublishAot`、`WinExe`）。ホストは `samples/PlatformHost.targets` が RID で選んで参照する（`samples/Todo` も同じ。設計書 §6.0「ホストの選び方」） |
| `samples/ThemeFollow` | OS の見た目に従う窓のサンプル（行 TH1）。Fluent のテーマで、窓が読んだ OS の見た目とテーマを 1 行ずつ出し、`Fluent.Button` の Standard と Primary を置く。明暗とハイコントラストを切り替えた実機の記録（`docs/benchmarks/th1-real-machine.md`）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ） |
| `samples/Buttons` | 行 B1 のボタンの組を Fluent のテーマで 1 つずつ並べた窓のサンプル。最後の操作を 1 行の文字で出す。スクリーンリーダー（Narrator）で読み上げと操作を実機で確かめる（行 B1 の S4。設計書 §13.1「ボタンの組」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。読み上げを確かめる人の言語の ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。宣言しないと部品の文言が英語のまま UIA に渡る（Issue #1043 の Narrator の確認の 6）。`NarratorSampleTests` が確かめる） |
| `samples/Selection` | 行 B2a の選ぶ組（Checkbox・RadioGroup・Slider・範囲のスライダー・評価・見本・つまみ）を Fluent のテーマで 1 つずつ並べた窓のサンプル。今の値を 1 行の文字で出す。Narrator で読み上げと操作を実機で確かめる（行 B2a の 5 つ目の PR。設計書 §13.1「選ぶ組」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。読み上げを確かめる人の言語の ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。宣言しないと部品の文言が英語のまま UIA に渡る（Issue #1043 の Narrator の確認の 6）。`NarratorSampleTests` が確かめる） |
| `samples/Status` | 行 B6 の進み具合（`Progress`）と計器（`Meter`）を並べ、値と状態を変えるボタンを置いた窓のサンプル。今の値と状態を 1 行の文字で出す。その下に、情報と誤りの `InfoBar` と、それぞれを開くボタン、通知（Toast）を出すボタン（情報、誤り、操作のある通知）を置く。見た目は Fluent の見た目（行 B6 の実装の 6 つ目）までの仮の箱である。Narrator で読み上げを実機で確かめる（行 B6 の実装の 1 つ目から 3 つ目の PR。設計書 §13.1「状態と知らせの組」の「進み具合」「InfoBar」「通知（Toast）」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.B6` が確かめる） |
| `samples/PageStack` | 行 NS1 の Fluent の戻るボタン（`Fluent.BackButton`）と、`PageStackLink` でつないだ Fluent のページの積み重ね（`Fluent.PageStack`）の窓のサンプル。ページは最大 3 枚で、各ページに自分のボタンと、最後のページ以外は次のページを積む「Next」のボタンがある。最初のページでは戻れない。Narrator で読み上げを実機で確かめる（行 NS1 の 5 つ目の PR。設計書 §13.1「ページの積み重ね」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.NS1` が確かめる） |
| `samples/Containers` | 行 B3 の入れ物の組（Tabs・文書のタブ・Stepper・SplitView・Expander・Accordion・GroupBox）を Fluent のテーマで 1 つずつ並べた窓のサンプル。今の状態を 1 行の文字で出す。Narrator で読み上げと操作を実機で確かめる（行 B3 の実装の 7b。設計書 §13.1「入れ物の組」）と、NativeAOT の実行ファイルの増分（同じ「測ること」の 9）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.Containers` が確かめる） |
| `samples/Colors` | 行 B2b の色の選択（`Fluent.ColorPicker`、不透明度を含む）を窓の幅に置いた窓のサンプル。今の色を 1 行の文字で出す。読み上げを NVDA のテストで確かめる（行 B2b の実装の 2 つ目、PR #1632。設計書 §13.1「色の選択のテーマ」）のに使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ） |
| `samples/People` | 行 B11 の人の部品（Avatar・PresenceBadge・Persona・重ねたアバター）を Fluent のテーマで並べた窓のサンプル。Avatar の在席・不在・活動を変えるボタンと、今の状態を 1 行の文字で出す。重ねたアバターは spread・stack・pie を 1 つずつ置く。Narrator で読み上げと「+N」の一覧を実機で確かめる（行 B11 の実装の 3 つ目と 4 つ目の PR。設計書 §13.1「そのほかの組」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.People` が確かめる） |
| `samples/Commands` | 行 B8 の CommandBar（ツールバー）とコマンドパレットを Fluent のテーマで置いた窓のサンプル。ボタン 5 つ、トグル 2 つ、区切り 2 つの主の項目と、副の項目（トグル「Word wrap」とボタン「Settings」）を持つ帯を窓の幅に置き、最後の操作とトグルの状態を 1 行の文字で出す。窓を狭めると、収まらない項目が「その他」のメニューに移る。Ctrl+Shift+P で、同じ操作を並べたコマンドパレットが開く（PR #1582）。Narrator で読み上げと操作を実機で確かめる（行 B8 の実装の 3 つ目、PR #1404。設計書 §13.1「メニューとツールバーの組」の CommandBar）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.Commands` が確かめる） |
| `samples/Columns` | 行 B10 の列の表示の棒を見せる窓のサンプル。フォルダーの列の表示（`ColumnView`）に 5 つの列を出す道筋を与え、横にスクロールする箱の横の棒と各列の縦の棒を Fluent の見た目でいつも見せる。今の道筋を 1 行の文字で出す。Narrator で読み上げを実機で確かめる（行 B10 の実装の 8 つ目、PR #1407。設計書 §13.1「棒を付ける部品」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.Columns` が確かめる） |
| `samples/Navigation` | 行 B5 の NavigationView を左の形で置いた窓のサンプル。ペインに「Home」、子を持つ「Documents」、見出し「Media」と「Music」「Videos」、足元の「Settings」を置き、選んだ項目を 1 行の文字で出す。窓を狭めると細い形と最小の形に移る。見た目は Fluent の見た目（行 B5 の実装の 9 つ目）までの仮の箱である。Narrator で読み上げを実機で確かめる（行 B5 の実装の 4 つ目、PR #1394。設計書 §13.1「ナビゲーションの組」の NavigationView）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.Navigation` が確かめる） |
| `samples/TabOverview` | 行 B5 のタブの一覧（`Fluent.TabOverview`）を Fluent のテーマで置いた窓のサンプル。「Show all tabs」のボタンで、「Home」（閉じられない）「Report」「Notes」の 3 つのタブを縮小の絵で並べる画面を開く。選んだタブとタブの数を 1 行の文字で出す。読み上げを NVDA のテストで確かめる（行 B5 の実装の 9 つ目の 3 つ目。設計書 §13.1「ナビゲーションの組」の「TabOverview の見た目」）のと、この部品を使うアプリの大きさを測るのに使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.TabOverview` が確かめる） |
| `samples/Dialogs` | 行 B7 のダイアログとフライアウトの組（Dialog、確認と壊す確認、メッセージ、値を 1 つ聞くダイアログ、Drawer、Flyout、Popconfirm、About、ホバーカード）を Fluent のテーマで開くボタンを並べた窓のサンプル。最後の結果を 1 行の文字で出す。行 B7 のスパイク S1 で、NVDA のテスト（`SampleSpeechTests` の `Dialogs_OpenedWithTheKeys_ReadsTheDialogsAndKeepsTabInside`）が読み上げを確かめるのに使った（設計書 §13.1「ダイアログとフライアウトの組」）（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.DialogsSample` が確かめる） |
| `samples/TextInput` | 行 B9 の実装の 3 つ目の、範囲 0〜100 の NumberBox（`Field` の中）、percent の書式の NumberBox、パスワードの欄と、実装の 5 つ目のチップ 2 つのトークンの欄（PR #1499）と、検索が 1 件も合わない時の読み上げを確かめる TreeSelect と Cascader（Issue #1742）を並べた窓のサンプル。今の値を 1 行の文字で出す。部品は見た目を持たないので、細い枠の箱である。テーマを持たない（`WindowTheme` は窓の根の包みをプロセスで 1 度だけ決めるので、テーマの無い見本なら `UiaTests.B9` が同じ根の関数を窓に置ける）。Narrator で読み上げと操作を実機で確かめる（設計書 §13.1「文字の入力の組」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`NarratorSampleTests` と `UiaTests.B9` が確かめる） |
| `samples/TreeList` | 行 B4 のツリー（`Primitive.Tree`）に 10,000 の項目を 10 ずつの木（根、その子 2 つ、孫 3 つと 4 つ）で渡し、子を持つ節をすべて開き、先頭の行の祖先を一覧の上に留めた窓のサンプル。NVDA と Narrator で、兄弟の中の位置と数、開閉の状態、矢印と Home・End の動きを実機で確かめる（Issue #1445・#1446）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。部品の文言を使わないのでロケールを宣言しない。`TreeListSampleTests` と `UiaTests.TreeList` が見本の根の関数そのものを確かめる） |
| `samples/Table` | 行 B4 の表（`Primitive.Table`）に 4 つのファイルを、名前・種類・大きさの 3 つの列で渡した窓のサンプル。フォルダーの大きさは空である。NVDA で、フォーカスの移った行がセルの文字をつないだ名前で読まれることを確かめる（Issue #1460。設計書 §13.1「Table」の「行の名前」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。行の名前の区切りが部品の文言なので、ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`SampleSpeechTests` が確かめる） |
| `samples/FlipView` | 行 B4 の Fluent の FlipView（`Fluent.FlipView`、実装の 13e）を、横と縦に 1 つずつ並べた窓のサンプル。どちらも 5 ページで、WinUI Gallery と同じ 400 × 270 である（`microsoft/WinUI-Gallery` 4b8855ba の `FlipViewPage.xaml` 25〜27・80〜82 行目）。今のページを 1 行の文字で出す。NVDA で、ページが位置と一緒に読まれ、キーで次のページへ移ることを確かめる（設計書 §13.1「FlipView の値」）に使う（`PublishAot`、`WinExe`。ホストは `samples/PlatformHost.targets` が選ぶ。ボタンの名前が部品の文言なので、ja を `[assembly: MessageLocales]` と `SupportedLocales` で宣言する。`SampleSpeechTests` が確かめる） |
| `samples/PropertyGrid` | 行 B4 の Fluent の PropertyGrid（`Fluent.PropertyGrid`）に、エディターの設定を 3 つの分類で 9 つ渡した、高さ 600 の窓のサンプル。既定のある項目は、値が既定でない間「既定に戻す」ボタンを出す。編集の部品は文字の欄と数の欄で、NVDA のテストが読み上げを確かめる |
| `tests/Shared` | すべてのテストのプロジェクトが `tests/Directory.Build.props` でリンクするファイル。`UiThreadFixture` は、テストのコードを `HeadlessSession` の UI スレッドに渡す（プロセスで UI スレッドは 1 つ）。コレクションの定義 `UiThreadGroup`・`RecordTextGroup` は、そのコレクションのテストを持つプロジェクトにだけリンクする（使われない定義に xUnit1073 が出るため） |
| `tests/Fixtures` | テストと計測が参照するライブラリ（テストのプロジェクトではない。`tests/Directory.Build.props` を取り込まない）。`XylemUI.Fixtures.Messages` は別のアセンブリのメッセージの辞書、`XylemUI.Fixtures.MessageTranslations` はその翻訳である（行 LC3）。`XylemUI.Fixtures.DevToolsPublish` は、発行した後に開発者の道具の口が開くかを答えるプログラムで、`XylemUI.DevTools.Tests` が発行して走らせる（行 DT1） |
| `tests/XylemUI.Testing.Tests` | テスト基盤のテスト。文字を使わない木で、3 つの OS で動く |
| `tests/XylemUI.DevTools.Tests` | 開発者の道具（アプリの側と `xylemui-devtools`）のテスト。文字を使わない木で、3 つの OS で動く。文字の検索と `XylemApp` とのつなぎは `XylemUI.Desktop.Tests` で確かめる |
| `tests/XylemUI.Core.Tests` | Core の単体テスト。UI スレッドが要るテストは `UiThreadFixture` の上で走る |
| `tests/XylemUI.Platform.Windows.Tests` | Win32 バックエンドのテスト。UI スレッド（`UiThreadFixture`）で実行する |
| `tests/XylemUI.Text.Tests` | テキストのテスト。テストのフォント（`src/XylemUI.Testing/Fonts/` と `Fonts/`、OFL のサブセット）の値を fontTools で読んだ独立の基準と比べる。Unicode の適合のテスト（`Unicode/`、生成器が UCD から写す）を 1 行 1 ケースで流す。文字の葉の layout（Core の内部の `UiTree` と `LayoutEngine`、行 V1a）も、HarfBuzz で整形するのでここで確かめる。UI スレッドは `UiThreadFixture` が持つ（ネイティブのビルドが Windows だけなので、P04 / P06 まで Windows のみ） |
| `tests/XylemUI.Imaging.Tests` | 画像のデコードのテスト（Windows のみ）。PngSuite（`Png/`）を WIC と、各形式の小さな画像（`Images/`、Pillow で作った）を Pillow の読んだ画素と比べる |
| `tests/XylemUI.Generators.Tests` | Source Generator のテスト。コンパイラの API で、テストが書いたソースに生成器をかけ、生成したソースと診断を確かめる |
| `tests/XylemUI.Analyzers.Tests` | アナライザーと修正の提案のテスト。コンパイラの API で、テストが書いたソースを Core を参照するコンパイルにし、`CompilationWithAnalyzers` で診断を、`AdhocWorkspace` で修正の後の文を確かめる。`[UiThreadOnly]` を付けた API とソースの `UiThread.VerifyAccess` の呼び出しが揃っていることも確かめる |
| `tests/XylemUI.Primitives.Tests` | 見た目のない部品のテスト。ウィンドウの無い木で、文字を使わずに確かめる |
| `tests/XylemUI.Theme.Fluent.Tests` | アイコンのテスト（Windows のみ）。`XylemUI.Theme.Fluent.targets` を取り込み、道具がこのアセンブリに残した字形を、登録・大きさ・画素（WARP）・a11y・道具の全部を残す設定で確かめる |
| `tests/XylemUI.Desktop.Tests` | アプリのテスト（設計書 §12.1 の第 5 層）。`samples/Counter` と `samples/Todo` の振る舞い・画素・ゴールデン（`Goldens/`）は `HeadlessApp`（画素は `WarpRenderer`）で、起動・メッセージで送った Click・閉じたときの後始末は本物のウィンドウ（WARP）で確かめる（文字を HarfBuzz で整形するので Windows のみ） |
| `tests/XylemUI.Rendering.D3D11.Tests` | D3D11 レンダラのテスト。WARP で描き、バックバッファの readback で画素を確かめる。グリフはテキストのテストのフォントで描く（Windows のみ） |
| `tests/XylemUI.ScreenReader.Tests` | 見本の読み上げを NVDA で確かめるテスト（Issue #1444）。見本の exe を自分の出力のフォルダーから起動し、持ち運び版の NVDA（無音の合成器）を起動して、キーを `SendInput` で送り、NVDA のログの `Speaking [...]` をキーごとに読んで、チェックリストの言葉と比べる。NVDA は GPL なのでリポジトリに入れない。`get-nvda.ps1` が `nvda.lock` の版を download.nvaccess.org から落とし、SHA-256 と NV Access の Authenticode の署名を確かめて `vendor/.cache/nvda-<版>` に持ち運び版を作る。落とせないか確かめが通らなければ、ゲートはそこで落ちる（飛ばして通すと、読み上げを確かめないまま CI が緑になるため）。窓を出すので `$windowTestProjects` に入り、`build.ps1` は Release だけで、`-Parallel` でもほかのプロジェクトの後に 1 つで走らせる。テストは見本ごとに、日本語と英語で 1 回ずつ歩く（Issue #1470）。見本には `--locale ja` か `--locale en` を渡し、見本はそれを `WindowOptions.ResolveLocale` で窓のロケールに固定する。CI のランナーの Windows は英語だけで、日本語の言語パックの `Install-Language` には 28 分かかった（PR #1457）。NVDA の言葉（役の名前、「選択」など）は、`NvdaRun` が `nvda.ini` の写しの `[general]` に書く `language`（その回のロケール）から来るので、OS の言語によらない。テストはキーボードと前面の窓を数分使い、NVDA はその間に人が操作した窓の読み上げや打ったキーもログに書く。そのため既定の `build.ps1` には入らず、`-ScreenReader` を付けた時だけ走る（`XYLEM_NVDA_TESTS=1` を立て、無ければテストは飛ぶ）。CI は必ず付ける。手元で付けるのは、誰もデスクトップを使っていない時だけにする（[Issue #1444 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1444#issuecomment-7869208945)）。NVDA の生のログは一時フォルダーに置いて走り終えたら消し、残すのは見本が前面にあった間の行だけで、テストが落ちた時に `NvdaLogs/<テスト>.<ロケール>.log` に書く |

Narrator で確かめる見本（`samples/Buttons`、`samples/Selection`、`samples/Status`、`samples/Containers`、`samples/PageStack`、`samples/Commands`、`samples/Columns`、`samples/Navigation`、`samples/TabOverview`、`samples/Dialogs`、`samples/People`、`samples/Calendar`、`samples/TitleBar`、`samples/Todo`、`samples/TextInput`、`samples/Colors`）は、オーナーに実機の確認を頼む前に、同じ木を UIA で読むテストを用意し、チェックリストの言葉は、そのテストが読んだ役・名前・値・種類の文字から作る。チェックリストの読み上げは、`tests/XylemUI.ScreenReader.Tests` の NVDA のテストが見本ごとに確かめる（Issue #1444）。見本を足すか、見本の読み上げを変える PR は、そのテストに手順と言葉を足し、オーナーには読み上げの確認を頼まない。テストの言葉は NVDA の言い回しで、Narrator の言い回しは UIA のテストが見る。オーナーに Narrator の実機の確認を頼むのは、NVDA のテストでは確かめられない項目（Narrator だけの読み方、ポインタ、見た目、時間で消えるもの）が残る時だけで、頼む項目をその理由と一緒に PR に書く。行 B2a の確認で出た 3 つの違いのうち 2 つは、UIA で読めば先に分かった。日本語の Windows が「オプション ボタン」と読む役をチェックリストに「ラジオ ボタン」と書いていたことと、見本にロケールの宣言が無く英語の役の種類が渡っていたことである（Issue #1043）。渡す exe そのものも、頼む前に起動して落ちないことを確かめる。画面に窓を出さないよう、隠した窓か、窓を作ったところで終わる形で起動し、終了コードが 0 になることを見る。落ちた時は、イベントログ（Application の .NET Runtime）を読む。頼む時は、その exe を PR の head から NativeAOT で発行して `.dev/narrator/<見本>/` に置き、絶対パスを渡す。オーナーに発行やビルドの手順を渡さない（2026-12-19、オーナーの指示）。これらの見本は、ja を `[assembly: MessageLocales]` と `SupportedLocales`（`CldrLocales.En` と `CldrLocales.Ja`）で宣言する。宣言しない窓は、部品の文言を英語の雛形で、日付を CLDR の root の表（月が M01〜M12）で出す（設計書 §4.11「表の無い時」。Issue #1448 で Calendar の見出しが「2026 M12」になった）。`NarratorSampleTests` が確かめる。行 B9 の問い 10 では、UIA のテストで木を読んだが、渡した `FieldCheck.exe` は一度も起動していなかった。`Program.Main` が UI のスレッドを作る前に部品を作っていたため、exe は起動直後に `InvalidOperationException` で落ち、オーナーは何も表示されないまま確認をやり直した（Issue #1250）。

予定しているプロジェクトの全体は設計書 §2.9.1 にある。

## ビルドとゲート

- PR を出す前に `./build.ps1` を通す。ツールの復元、CSharpier の検査、復元、Release ビルド、全テストプロジェクトの実行を行う。CI も同じスクリプトを Windows・Linux・macOS で回す（Windows がマージの条件）
- 警告は最初からすべてエラー（`TreatWarningsAsErrors`）。ビルドを通すために `NoWarn` や `#pragma warning disable` を足さない。ルールがこのリポジトリに合わない場合は、理由をコメントに書いて `.editorconfig` を変え、PR でそう明記する
- `src/` のライブラリは `IsAotCompatible`。trim / AOT の警告もエラーになる
- エンジン側（`src/` のうち `XylemUI.Platform.*` と `XylemUI.Testing` 以外）では `BannedSymbols.txt` の API がビルドエラーになる。時刻は `TimeProvider` から取る（設計書の不変条件15）
- パッケージを足す前に `.cursor/rules/dependencies.mdc` の4項目（AOT・単一バイナリ・ホットパス・ライセンス）を確かめ、設計書 §0 の表に1行足す

## C# の書き方

- フォーマットは CSharpier だけに任せる。`.csproj` と `.props` も整形される
- 現代的な C# を使ってよい（型が明らかなときの `var`、コレクション式、プライマリコンストラクタ、`ref struct` など）
- private フィールドは static も含めて `_camelCase`、定数は PascalCase、`this.` は付けない、インターフェースは `I` で始める
- 名前空間はアセンブリ名に合わせ、フォルダには合わせない
- 不正な状態は型で表せないようにする。`bool` と、その `bool` 次第で意味を失う nullable の組み合わせは使わない
- 引数・状態の検査は `ThrowHelper` 経由で例外を投げ、内部の不変条件の破れは `Invariant.Fail` にする
- 出荷する 7 つのアセンブリの record には、設計書 §0.1「record の文字」の `ToString`（`RecordText.IsEnabled` が false なら型の名前、そうでなければ `RecordText.Begin` と `PrintMembers` と `RecordText.End`）を書く。書かないと、そのアセンブリの `RecordTextTests` が落ちる。開いた総称の record は、閉じた型をそのテストに渡す（`.cursor/rules/csharp.mdc`）
- 公開 API と internal の要素には、英語の XML ドキュメントを書く（`stylecop.json` の `documentInternalElements`、行 Q6）。読み手はエージェントと保守する人で、Core の internal は `InternalsVisibleTo` を通したアセンブリ間の API である。private は必須にしない
- 名前空間 `XylemUI.*` の中（部品・テーマ・テスト）では、文字の要素を `Elements.Text(...)` と書く。`using static XylemUI.Elements;` の `Text(...)` は、名前空間 `XylemUI.Text` が先に見つかって CS0118 になる（設計書 §2.13、V1d）
- フレームの経路では、アロケーション・LINQ・キャプチャするラムダ・`params`・ボクシング・要素ごとのインターフェース呼び出しを使わない（詳細は `.cursor/rules/perf.mdc`）

## テスト

- xUnit v3 と標準の `Assert` を使う
- 時刻とフレームは偽の `TimeProvider` とテスト用のフレームスケジューラから与える。テストは実時間で待たない
- メソッド名は `{対象}_{状況}_{期待}`。各テストに `summary` と `remarks`（Preconditions / Steps / Expected）を英語で書く
- テストの5層（Unicode 適合性・Core 単体・DisplayList スナップショット・WARP ゴールデン画像・Gallery E2E）は設計書 §12.1 にある

## 言語

- コード・コメント・XML ドキュメント・テスト・コミットの件名・PR タイトル・ルール・スキルは英語
- 設計書と `docs/` の文書、Issue と PR の本文、コミットの本文は日本語でよい
- 詳細は `.cursor/rules/language.mdc`
