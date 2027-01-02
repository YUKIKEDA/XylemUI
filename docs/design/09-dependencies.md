## 9. 依存ライブラリとライセンス一覧

| ライブラリ                 | 用途                               | ライセンス              | リンク方式                                                          |
| -------------------------- | ---------------------------------- | ----------------------- | ------------------------------------------------------------------- |
| .NET ランタイム / BCL      | 言語ランタイム・GC・標準ライブラリ | MIT                     | NativeAOT で実行ファイルに同梱                                      |
| HarfBuzz                   | テキストシェーピング               | MIT相当                 | 静的（NativeAOT。下記）                                             |
| AccessKit（Windowsのみ）   | UIA の provider（§4.4.1）          | MIT/Apache-2.0（一部 Chromium 由来の BSD-3-Clause） | 静的（同上。release の出来合いのライブラリ、ソースからは作らない） |
| FreeType（Linuxのみ）      | グリフラスタライズ                 | FTL選択時               | 静的（同上）。Windows と macOS は OS のラスタライザ（§5.0.3）       |
| SDL3（Linuxのみ）          | ウィンドウ/入力/トレイ             | zlib                    | 静的（同上）                                                        |
| wgpu-native（Linuxのみ）   | GPU抽象化                          | MIT/Apache-2.0          | 静的（同上）                                                        |
| fontconfig（Linuxのみ）    | フォント解決                       | MIT相当                 | **動的**（§8.11、実機の設定と同期させるため意図的に動的）           |
| libdbus-1（Linuxのみ）     | AT-SPI/通知連携のD-Bus IPC         | AFL-2.1/GPL-2.0デュアル | **動的**（§6.2、実機のD-Busセッションと同期させるため意図的に動的） |
| Wuffs                      | PNG・GIF・BMP のデコード（§5.0.4） | MIT/Apache-2.0          | 静的（同上。C の shim と一緒に、行 IM1）                            |
| libjpeg-turbo              | JPEG のデコード（§5.0.4）          | IJG・修正 BSD・zlib     | 静的（同上。SIMD は NASM で作る）                                   |
| libwebp                    | WebP のデコード（§5.0.4）。アニメーションは、同じ配布の libwebpdemux（行 IM1 の 3c） | BSD-3-Clause            | 静的（同上）                                                        |
| skcms                      | ICC から sRGB への変換（§5.0.4）   | BSD-3-Clause            | 静的（同上。行 IM1 の 2 つ目の PR）                                 |
| WebView2Loader（Windowsのみ） | WebView2 のランタイムを探して開く（§5.0.6）。`XylemUI.WebView` だけが使う | Microsoft の使用条件（BSD-3-Clause と同じ文。nuget.org の `Microsoft.Web.WebView2` 1.0.4402.50 の License の頁） | 静的（公式の `WebView2LoaderStatic.lib`。行 WV1 で取り込む。取り込む前に、ファイル名・取り込み元・大きさをオーナーに示す）。ランタイムは OS の部品で配らない |
| Markdig                    | Markdown の読み取り（§13.1「文書とコードの表示」）。`XylemUI.Markdown` だけが使う | BSD-2-Clause | NuGet のパッケージ（マネージド。1.8.0 は .NET 10 で依存なし）。NativeAOT で実行ファイルに同梱 |
| 同梱フォールバックフォント | フォント                           | SIL OFL                 | 可（埋め込みリソースとして同梱）                                    |
| CLDR のデータ              | 複数形の規則、数値と日付の書式、地域から文字体系を補う表（§4.11） | Unicode のライセンス（`unicode-org/cldr` の `LICENSE`。データに著作権と許諾の表示を付ける。ツールが zip の `LICENSE` を `src/XylemUI.Core/LICENSE-CLDR.txt` に書き、`XylemUI.Core` のパッケージに入れる（PR #925 でオーナーが決定）） | ライブラリではない。CLDR 49.0.0 からツールで表を作ってリポジトリに置き、全部のロケールを `XylemUI.Core` に入れる。アプリのバイナリには、アプリが参照したロケールの分だけが残る（行 LC2） |
| Flutter の ARB の訳        | 部品の文言の翻訳（§4.11）          | BSD-3-Clause（`src/XylemUI.Primitives.Translations/LICENSE-Flutter.txt`。道具が取り込み元のタグの `LICENSE` を書き、パッケージの根に入れる） | ライブラリではない。material・widgets・cupertino の ARB から、同じ意味のメッセージの訳を、翻訳のパッケージ `XylemUI.Primitives.Translations` に入れる（行 LC4）。アプリのバイナリには、アプリが宣言したロケールの訳だけが残る。アプリの配布物に BSD 3 条項の表示が要る（行 P10 の第三者の一覧） |
| Fluent UI System Icons     | Fluent のアイコンのフォント（§5.0.4） | MIT（`src/XylemUI.Theme.Fluent/LICENSE-FluentSystemIcons.txt`） | ライブラリではない。アプリが使う字形だけを、ビルドでアプリのアセンブリに埋め込む（行 IC1） |
| Fluent UI（microsoft/fluentui） | テーマの色・余白・角丸・文字の組・影の値（`packages/tokens`、§13.2「トークンの元」）と、ブランドの 16 段の作り方（`packages/react-components/theme-designer` の `colors/csswg.ts`・`geometry.ts`・`palettes.ts`、§13.2「ブランドの 16 段の作り方」） | MIT（`src/XylemUI.Theme.Fluent/LICENSE-FluentUI.txt`）。theme designer の 2 つのファイルは、ほかの作品から写した部分を持つ。`csswg.ts` は CSS Color 4 の見本のコード（W3C Software and Document License 2023 年版。許諾の全文と、写した元の表示を、写した物の利用者が見られる所に置くことを求める）と Lea Verou の css.land（MIT、Copyright (c) 2021 Lea Verou）、`geometry.ts` のベジェと重なる点を落とす処理は three.js（MIT、Copyright © 2010-2021 three.js authors。ファイルの頭に「Many of these functions are ported from ThreeJS」とある）。この 3 つの表示を `src/XylemUI.Theme.Fluent/LICENSE-ColorConversions.txt` に置く（PR #929 でオーナーが決定） | ライブラリではない。コミット `1f59fc2` のトークンから道具で生成した C# と、手で写した色の変換（`CieLab`・`BrandRamp`）を `XylemUI.Theme.Fluent` に入れる（行 TH1） |

**ネイティブライブラリの用意（S8 の Grill でオーナーが決定）:** `vendor/build.ps1` が、`vendor/versions.lock` に固定した版のソースを取得し（同じファイルの SHA-256 で確かめる）、CMake と MSVC で静的ライブラリ（`.lib`、NativeAOT のリンク用）と共有ライブラリ（`.dll`、JIT 用）を作る。AccessKit だけはソースから作らず、release の zip にある MSVC 用の静的ライブラリを取り、そこから DLL をリンクする（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2204#issuecomment-8114702037)、§4.4.1）。成果物はコミットしない。CI は成果物をキャッシュする。Linux / macOS のビルドは、それぞれの行（P04・P06）で足す。AccessKit（§4.4.1、行 P02g）だけは、ソースではなく C の bindings の release の zip を版と SHA-256 で固定して取り、中の静的ライブラリと、それからリンクした DLL を `vendor/out` に置く。ソースから作るには Rust のツールチェーンが要るからである

**S8a（C# 版で検証済み、Issue #44）:** `vendor/build.ps1` は CMake（NMake）と MSVC で、HarfBuzz（subset・raster・vector・gpu・utils は切る）と FreeType（zlib・bzip2・png・harfbuzz・brotli は切る）を作る。**静的ライブラリも DLL も静的 CRT（`/MT`）で作り、DLL は UCRT だけを Windows の物にする**（`/NODEFAULTLIB:libucrt.lib /DEFAULTLIB:ucrt.lib`。NativeAOT が exe を作る時と同じ形）。NativeAOT のランタイムは静的 CRT なので、`/MD` の静的ライブラリはリンクで `LNK2038`（RuntimeLibrary の不一致）になる。`/MD` の DLL は `VCRUNTIME140.dll` を読み、Visual C++ の再頒布可能パッケージの無い Windows では読み込めない。JIT の発行も配れる形（§12.6）なので、DLL も Windows の部品だけで動かす（Issue #2204。S8a は DLL を `/MD` で作っていた）。`build.ps1` は、作った DLL がこのパッケージのファイルを読むと失敗する。版と SHA-256 と `build.ps1` 自身のハッシュをスタンプに書き、どれかが変われば作り直す。`versions.lock` の 1 行は複数の URL（取得元とミラー）を持て、答えたものを SHA-256 で確かめる。新しい版は出てから 2 週間で取り込むが、セキュリティの修正は待たない（`dependencies.mdc`）。FreeType の FTL は配布物のドキュメントに謝辞を求めるので、第三者ライセンスの一覧を P10（配布）で用意する。`build.ps1`（ゲート）が毎回呼び（最新なら何もしない）、CI はキャッシュする。NativeAOT のアプリは `src/XylemUI.Text/XylemUI.Text.targets` を取り込み、`DirectPInvoke` と `NativeLibrary` で両ライブラリを実行ファイルに入れ、JIT 用の DLL を発行物から外す。`samples/HelloText` の発行物は 2.64 MB の `HelloText.exe` 1 つで、`dumpbin /dependents` に出るのは OS の DLL（`KERNEL32` など、UCRT の `api-ms-win-crt-*`）だけだった

**静的リンクの方法:** NativeAOT では、ネイティブの静的ライブラリ（`.lib` / `.a`）を `NativeLibrary` 項目でリンカに渡し、`DirectPInvoke` で該当ライブラリへの P/Invoke を直接呼び出しに解決させる。これにより HarfBuzz 等は実行ファイルに取り込まれ、別の `.dll` / `.so` / `.dylib` を配布しない。開発時の JIT 実行では同じライブラリを共有ライブラリとして読み込む（`vendor/` のビルド成果物）。両構成で同じ `LibraryImport` 宣言を使う。

FriBidi・ICUは不採用（§4.2）。.NET の ICU 依存は `InvariantGlobalization` で外す（§6.3）。macOS/Windowsのウィンドウ管理・GPUバックエンドはOS標準APIのみで追加の外部ライブラリ依存なし（Win32 / COM / Obj-C の呼び出し宣言は自前、§2.9）。Linuxは自己完結した実行ファイル＋システムABI/サービス依存（fontconfig・libdbus-1・glibc 等、§0・§6.3）。Windows/macOS の「単一静的バイナリ」という言葉を Linux に流用しない。

---

