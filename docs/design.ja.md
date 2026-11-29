# XylemUI：C#製デスクトップGUIフレームワーク 設計ドキュメント v1

現行仕様のみを記す。本ドキュメントは MoonBit 版の設計（外部レビュー第1〜7回を反映済み）を C# / .NET 前提に書き換えたものである。却下した代替案は [design-decisions.md](./design-decisions.md)、進捗は [roadmap.md](./roadmap.md)、判断の詳細は [adr/](./adr/)。

## 0. 目標

Flutter / AvaloniaUI / GPUI と並ぶ完成度・性能を持つ、C#製のクロスプラットフォームネイティブデスクトップGUIフレームワークを自作する。
Electron / Tauri（Webエンジン依存、バンドルサイズ大、メモリ消費大、レンダリング遅延）を反面教師とし、ネイティブ・軽量・高速な配布形態を目指す。

**AIエージェントとの相性（副次的な価値）:** 主目標はあくまで人間が使う Flutter 級の GUI である。そのうえで、AI エージェントが UI を生成・検証・修正するループに向いた性質を、次の3つの要件として持つ。「AI が推論しやすいこと」を理由に API や機能を削ることはしない。

1. **型安全な C# API**: XAML / CSS / スタイル文字列を持たない。UI の誤りはコンパイルエラーとして現れ、エージェントは Roslyn の診断から修正できる（§2.13）
2. **ヘッドレス描画**: OS のウィンドウなしで描画し、PNG として取り出せる（§12.3）
3. **決定論的なテスト基盤**: 仮想クロックと `PumpAndSettle` により、タイミングに依存しないテストを書ける（§12.2）

**配布形態**: リリースビルドは NativeAOT でネイティブコードにコンパイルし、.NET ランタイムのインストールを要求しない。**Windows/macOS は外部 DLL を持たない単一の実行ファイル/アプリバンドル**（HarfBuzz と、Windows の AccessKit は静的リンク。グリフのラスタライズは OS の DirectWrite / Core Text、§5.0.3・§9）。**Linux は自己完結したアプリケーションバイナリ＋システムライブラリ**（glibc・fontconfig・libdbus-1・GPUドライバ・Wayland/X11等）であり、「外部 DLL ゼロ」とは言わない。サイズ・起動時間の数値目標は §11.3 で扱う（実測前の仮説）。Electron/Tauriとの対比で重要なのは「バイナリが1個かどうか」ではなく「WebViewエンジンやCEFのような数百MB級の同梱ランタイムを持たないこと」。NativeAOT が同梱する .NET ランタイム（GC・型システム）は数MB規模であり、この方針と矛盾しない。

**自作するもの:** フレームワークの独自価値（Reactive・Layout・Invalidation・DisplayList・GPU レンダラ）は自作する。既存の重量級抽象化ライブラリ（Skia、CEF等）や、.NET 上の既存UIスタック（WPF・WinForms・WinUI・MAUI・Avalonia）にも乗らない。

**外部依存の基準:** 外部依存を避けること自体は目的ではない。避けたいのは、(1) 性能の最適化を自分たちの手元に置けなくなること、(2) 単一バイナリ化の障壁、(3) NativeAOT の障壁、の3つである。次の条件をすべて満たすライブラリは使ってよく、性能上の理由が実測で出たときに自作へ置き換える。

1. trim / AOT 警告ゼロで NativeAOT にリンクできる（リフレクションや動的コード生成に依存しない）
2. 単一バイナリを壊さない（Windows / macOS で追加の DLL を配布しない。ネイティブライブラリは静的リンクできる）
3. ホットパス（フレームの経路）に入る場合、アロケーションと呼び出しのコストを自分たちで測り、必要なら置き換えられる位置にある（公開 API の型として外へ漏らさない）
4. ライセンスが MIT 相当で、保守されている

継続的な仕様更新（Unicode年次改定、GPUドライバの互換性維持等）が個人〜小規模チームの手に負えない領域（HarfBuzz・FreeType・wgpu-native・SDL3）は、この基準を満たしたうえで意図的に依存する。外部依存を原則として禁止しない理由（D3 の Grill、Issue #441）: 守りたいのは性能の制御で、それは 3 つ目の条件（フレームの経路では測り、型を公開 API に出さない）が守る。禁止すると、OpenType と Unicode の改定に追いつけず、正しさで比べる相手と並べなくなる。比べた 3 つは、どれも外部の整形とテキストの部品に依存する（Flutter 3.47.8 の `DEPS` の harfbuzz 237 行目・icu 261 行目・skia 474 行目、Avalonia 12.1.4 の `Directory.Packages.props` の SkiaSharp 56 行目・HarfBuzzSharp 14 行目、zed v1.25.3 の `crates/gpui/Cargo.toml` の taffy 99 行目・accesskit 54 行目）。新しい依存は下の表に一行足し、[`dependencies` ルール](../.cursor/rules/dependencies.mdc)の確認項目を通してから入れる。

**Dependency Decision Matrix**: 「これは自作か、依存か」の判断は本ドキュメント全体で繰り返し発生してきた。判断基準を一覧表として明示し、今後の設計判断（新しい要素を追加する際）の参照点とする。

| 要素                              | 自作 |           外部            | 理由                                                                                                                                                                                                 |
| --------------------------------- | :--: | :-----------------------: | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Reactive（§2.2）                  |  ○   |                           | フレームワークの独自価値そのもの                                                                                                                                                                     |
| Layout（§3）                      |  ○   |                           | GUIのコア機能、Taffyのアルゴリズムを参考にしつつ自前実装                                                                                                                                             |
| BiDi（§4.2）                      |  ○   |                           | アルゴリズムが相対的に安定、学習コストの割に依存回避の価値が高い                                                                                                                                     |
| Grapheme（§4.1）                  |  ○   |                           | Unicodeコアアルゴリズム、BiDiと同じ判断基準。.NET の `StringInfo` は使わない（§4.1）                                                                                                                 |
| Shaping                           |      |        ○ HarfBuzz         | OpenType仕様の継続更新コストが個人の手に負えない                                                                                                                                                     |
| UIA の provider（§4.4.1）         |      |   ○ AccessKit（Windows）   | provider・パターン・イベント・TextPattern を手書きの vtable で書くと継続保守のコストが個人の手に負えない（S10、Issue #623）。静的リンクで単一バイナリを保ち、NativeAOT に警告無くリンクできる（MIT/Apache-2.0） |
| Rasterization                     |      | ○ DirectWrite / Core Text / FreeType（Linux） | フォントレンダリングの複雑性、継続更新コスト。Windows と macOS は OS のラスタライザ（§5.0.3、T4 の Grill）                                                                                                                                                         |
| 画像のデコード（§5.0.4）          |      | ○ Wuffs（PNG・GIF・BMP）・libjpeg-turbo（JPEG）・libwebp（WebP。アニメーションは、同じ配布の libwebpdemux） | 画像は信頼できない入力。PNG・GIF・BMP は、メモリ安全な Wuffs が libpng より速い。JPEG と WebP は、手で書いた SIMD を持つ libjpeg-turbo と libwebp が Wuffs より速い（行 S11 の spike、Issue #730）。どの OS も同じデコーダで読み、静的リンクで単一の実行ファイルに入れる |
| 色の変換（§5.0.4）                |      |        ○ skcms           | 埋め込みの ICC を sRGB に直すのに必要な分だけを持つ（Skia、BSD-3。Flutter も Skia を通して使う） |
| アイコンのフォントの削り（§5.0.4） |      | ○ HarfBuzz の subset・Mono.Cecil（ビルドの機械だけ） | 使う字形だけを残すのに、HarfBuzz の subset（`harfbuzz-subset`）を使う。実行時にリンクする HarfBuzz は `-DHB_BUILD_SUBSET=OFF` で作るので（`vendor/build.ps1` 27 行目）、subset は、ビルドの機械（Windows・macOS・Linux）の向けに `HB_BUILD_SUBSET=ON` で別に作り、Theme.Fluent のビルドの道具として持つ。実行時にリンクする HarfBuzz は今のまま。残したフォントをアプリのアセンブリへ書き足すのに Mono.Cecil（MIT）を使う。どちらもアプリのビルドの中で動き、実行ファイルには入らない（IC1 の Grill の Q7、Issue #708） |
| Source Generator（§7「ショートカットと動作」、§4.11） |      | ○ Microsoft.CodeAnalysis.CSharp（ビルドの機械だけ） | `XylemUI.Generators` が、コンパイラの中で動作の名前の表を書く。Roslyn の API（MIT）に対して書き、アプリには入らない。生成したコードはリフレクションを使わない（行 KM1a）。アナライザー（`XylemUI.Analyzers`）も同じ API に対して書き、修正の提案（`XylemUI.Analyzers.CodeFixes`）は Microsoft.CodeAnalysis.CSharp.Workspaces（MIT）も使う。どちらもアプリには入らない（§2.2「アナライザー」、行 A1） |
| Linux GPU（§5.1）                 |      |       ○ wgpu-native       | ドライバ互換性対応の継続保守コスト                                                                                                                                                                   |
| Linux Window（§6.1）              |      |          ○ SDL3           | Wayland/X11の差異吸収コスト                                                                                                                                                                          |
| GPUレンダラ（§5.0/5.2）           |  ○   |                           | 独自設計（DisplayList、SDFシェーダー等）                                                                                                                                                             |
| 言語ランタイム                    |      |    ○ .NET（NativeAOT）    | GC・型システム・BCL。NativeAOTで実行ファイルに同梱する                                                                                                                                               |
| Windows APIバインディング（§2.9） |      | ○ TerraFX.Interop.Windows | Win32 / COM（D3D11・DXGI・DirectWrite・UIA）の宣言を Windows SDK のヘッダから生成しているので、手で書いた宣言の誤り（構造体の配置、vtable の順）が入らない。生成されたバインディングだけで構成され、ランタイムの抽象層を持たないので、呼び出しは COM の vtable と P/Invoke を直接たどり、性能の制御を失わない（MIT）。使わない宣言は NativeAOT のトリミングで消え、単一バイナリを保つ |
| macOS / Linux APIバインディング   |  ○   |                           | macOS には相当品がないため、Obj-C ランタイムの呼び出しを自前で書く。Linux の C API（SDL3・wgpu-native・fontconfig・D-Bus）も `LibraryImport` で自前に宣言する                                        |
| GPU 抽象化ライブラリ              |  ○   |                           | Silk.NET・Vortice 等の GPU 抽象は使わない。バックエンドは §5.2 のとおり自前                                                                                                                          |
| ベクトル/行列型                   |      | ○ System.Numerics（BCL）  | `Vector2` / `Matrix3x2` / `Matrix4x4` はSIMD対応済みでランタイムに含まれる。追加依存にならない                                                                                                       |

新しい技術要素を追加する際は、この表に一行追加する形で判断根拠を残す運用とする。

**v1 の対象外（non-goal）:** Web（Wasm）とモバイル（iOS / Android）は v1 の対象外とし、将来の対応を保証しない。iOS は NativeAOT が使えるが、Android の NativeAOT は実験的で、Wasm はスレッド・P/Invoke・ネイティブライブラリの前提が大きく異なる。これらへの対応を理由に今の設計判断を縛らない。守るのは「Core が OS の型を参照しない」（§2.9.1）という既存の規則だけである。

### 0.1 C# / .NET 採用に伴う前提

- **ターゲット**: .NET 10（LTS）、C# 14。.NET 11 以降への追従は LTS 単位で行う。
- **ビルド構成**: リリースは NativeAOT。開発時は JIT で実行し、デバッガと .NET Hot Reload（`MetadataUpdateHandler` によるUI再構築フック、要件8）を使う。両構成で同じ挙動になるよう、フレームワーク本体は **trim / AOT 互換（警告ゼロ）** を必須とする。リフレクションに頼る仕組み（リフレクションベースのシリアライザ、動的コード生成）は使わず、必要な定型コードは Source Generator で生成する。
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

## 1. 要件一覧（サマリ）

全13カテゴリ。各項目の受け入れ基準は §11 で定義する。全項目を後回しにせず要件として維持する方針。

1. レンダリング/描画（クリッピング、半透明合成順序、ダメージトラッキング等）
2. レイアウト（Flexbox/Grid/絶対配置、intrinsic sizing、スクロール、増分再計算、RTL）
3. テキスト/国際化（シェーピング、複雑スクリプト、BiDi、IME、a11y読み上げ順序、リッチテキスト（範囲のスタイル・装飾・リンク・インラインオブジェクト、§4.8、D9 の Grill）、ローカライズ（メッセージの辞書、複数形と選択、ロケールに応じた書式、ロケールの解決、部品の文言、§4.11、D15 の Grill））
4. 入力/インタラクション（マウス/キーボード/タッチ、フォーカス管理、ヒットテスト、D&D、カーソル、ジェスチャー）
5. アクセシビリティ（OS a11y API連携、役割/状態/値の公開、高コントラスト対応）
6. ウィンドウ管理/OS統合（マルチウィンドウ、トレイ、通知、クリップボード、テーマ検知）
7. アニメーション/トランジション（補間状態保持、ジェスチャー追従、フレーム駆動）
8. 開発者体験/API（宣言的UI、状態管理、ホットリロード、デバッガ、テーマシステム）
9. パフォーマンス/リソース（起動時間、メモリ、GCポーズ、バッテリー消費）
10. 配布/ビルド（単一バイナリ、クロスコンパイル、コード署名、自動アップデート）
11. プラットフォーム対応範囲（Windows/macOS/Linux、将来のモバイル/Web展開）
12. テスト/品質保証（自動UIテスト、ビジュアルリグレッション、実機検証体制）
13. 拡張性/エコシステム（プラグイン、他言語連携、デザインシステム模倣）

**対応する Windows の最も古い版（Issue #897 でオーナーが決定）: Windows 11（ビルド 22000）。** 前の版は T4 で決めた Windows 10 1809（ビルド 17763）だった。

- **理由:** 古い版には対応しなくてよい。1809 は一般のサポートがもう終わっている（どちらもオーナーの判断。採らなかった形は `docs/design-decisions.md` の「対応する Windows の最も古い版」）
- **外れるもの:** Windows 10 のすべての版と、Windows 10 を元にした LTSC の版（1809 を元にした LTSC 2019 も）
- **比べた実装との違い:** .NET 10 は Windows 10 の 1607（E）・1809（E）・21H2 に対応する（`dotnet/core` の `release-notes/10.0/supported-os.md`）。Flutter 3.47 は Windows 10 と 11（docs.flutter.dev の Supported deployment platforms）、Zed は Windows 10 1903 以降、Avalonia 12 は Windows 10 22H2 を確かめ、それより前はベストエフォート（docs.avaloniaui.net の Supported platforms）。どれも Windows 10 で動く。XylemUI はそれより狭い
- **比べた実装が Windows 10 に対応している理由の読み方（Issue #897 でオーナーが決定）:** 既に出荷したフレームワークは、その上で動くアプリと利用者がいるので、対応する版を外すと既存の利用者を壊す。対応を続けているのは、そのためである。XylemUI はまだ出荷していないので、この事情が無い。Windows 10 の利用者（延長サポートの続く LTSC の版を含む）を対象にしない、という判断である
- **Windows 10 で起動した時（Issue #897 でオーナーが決定）:** 起動の時に OS の版を確かめない。止めもしない。TFM の版も `SupportedOSPlatformVersion` も、起動を止めるものではない。Windows 10 では、動く所まで動く（Windows 11 からの API は失敗する）。比べた実装も、起動を版で断らず、版は機能ごとの分岐にだけ使う
  - zed（GPUI）: 背景の種類を設定する所で、ビルドが 22621 より前なら何もせずに戻る（`crates/gpui_windows/src/window.rs` 1605〜1612 行目）。別の経路は 17763 より前で戻る（同 1629〜1634 行目）
  - Avalonia: 版を 1 度読んで持ち（`src/Windows/Avalonia.Win32/Win32Platform.cs` 65 行目）、Mica や Acrylic などの機能ごとに比べる（`src/Windows/Avalonia.Win32/WinRT/Composition/WinUiCompositedWindowSurface.cs` 47〜49 行目）
  - Flutter: Windows の embedder（`engine/src/flutter/shell/platform/windows`）を、版を読む呼び出しの名前で検索して、見つからなかった。全部は読んでいない
- **使う API:** グリフのラスタライズの `IDWriteFactory5`（§5.0.3）と行 R2 の `ID3D11Fence` は Windows 10 1703 から使えるので、Windows 11 ではいつも使える。題名の棒の `DWMWA_USE_IMMERSIVE_DARK_MODE`（値 20）は、ビルド 22000 から使える（learn.microsoft.com の「DWMWINDOWATTRIBUTE」）。Mica の `DWMWA_SYSTEMBACKDROP_TYPE` はビルド 22621（22H2）からなので（同じ頁）、21H2 では単色で塗る（§13.2、§11.2）
- **プロジェクトの設定:** Windows の TFM のプロジェクトは `net10.0-windows10.0.22000.0` にする。TFM の版は、どの版の Windows の API を参照してビルドするかを決める。`SupportedOSPlatformVersion` は動く最も古い版で、書かなければ TFM の版になる。プラットフォームの互換のアナライザー（CA1416）がこの値で、新しい API の守られていない呼び出しを警告する。どちらも、古い Windows で起動することは止めない（learn.microsoft.com の「Target frameworks in SDK-style projects」）
- **行 PL1 との関係:** 行 PL1 は `XylemUI.Desktop` と Windows のホストを `net10.0` にする（§6.0）。TFM が版を持たなくなるプロジェクトは、アセンブリの属性 `[assembly: SupportedOSPlatform("windows10.0.22000")]` で最も古い版を示す

---

## 2. 全体アーキテクチャ：Fine-grained Reactive方式

### 2.1 比較検討の結論

Flutter方式(Widget/Element/RenderObject三層)、WPF/Avalonia方式(単一ツリー+変更通知)、Fine-grained reactive方式(SolidJS/Leptos)、ECS方式、Elm/Iced方式(VDOM diff)を比較。

**採用: Fine-grained reactive方式。**
理由:
- a11yノードID・IME合成状態・アニメーション補間値を、初回構築後ずっと同一インスタンスのノードのフィールドとして自然に保持できる（Flutter方式のような使い捨てWidgetと永続Elementの分離・マッピング管理が不要）
- Signal変更時に影響を受けるノードのプロパティのみ直接書き換えるため、フレーム毎のアロケーション量が原理的に最小になり、GCポーズによるフレーム落ちリスクを構造的に抑制できる。.NET の世代別GCは Gen0 回収こそ短いが、短命オブジェクトが多いと Gen0 回収が頻発し、昇格したオブジェクトは Gen2 のブロッキング回収を招く。フレームあたりのアロケーションを減らすことがそのまま対策になる
- Signalの依存関係グラフからダメージトラッキング対象が直接わかり、「変化した領域だけ再描画」という要件と自然に噛み合う

WPF/Avalonia 方式は .NET で最も実績のある方式だが、`DependencyProperty` と変更通知を全ノードに持たせる構造であり、Layout 境界・Paint 境界を自動算出する本設計（§2.4）と噛み合わないため採らない。

**粒度の原則:** Fine-grained reactiveは UI 状態と Layout の更新範囲に適用する。v1の DisplayList・頂点バッファ・GPU Present は意図的に coarse（dirty フレームは全体再構築・画面全体 Present）である。Fine-grained だから全パイプラインが Fine-grained になるわけではない。

### 2.2 Signal依存関係追跡

**採用: ランタイム追跡（SolidJS/Leptos方式）。** コンパイル時解析（Svelte方式）はコンポーネント本体の書き換えを前提とする。C# には Source Generator があるが、できるのはコードの追加までで、既存メソッド本体の変換はできない（Interceptors も呼び出し箇所の差し替えに限られる）。本体を書き換えるには IL を書き換える形（Fody、ビルド後の Mono.Cecil）が要るが、採らない（D3 の Grill、Issue #441）。.NET の Hot Reload（§0.1 の要件）は元の IL に Roslyn の差分を当てるので、書き換えた本体とずれる。比べた 3 つも、Signal に当たる依存をコンパイル時に解析しない。GPUI は描画中に読んだ entity を記録し（`crates/gpui/src/app.rs` 1347 行目 `detect_accessed_entities`）、Flutter と Avalonia は通知で知らせる。動的な依存は、どの形でも実行時の追跡が要る。コンパイル時に誤りを見つける道具は、Roslyn のアナライザー（`XylemUI.Analyzers`、行 A1）として配る。Avalonia も自前のアナライザーを利用者に配り（`packages/Avalonia/Avalonia.csproj` 16〜27 行目、`src/tools/Avalonia.Analyzers.CSharp/AvaloniaPropertyAnalyzer.cs` 24〜60 行目）、Flutter は自前の lint を CI で回す（`dev/bots/analyze.dart` 2924〜2950 行目）。ランタイム追跡は「実行中の computation」を指す静的フィールドと Signal getter 呼び出し時の自動登録で実現する。Core は UI スレッドでのみ動く（§2.12）ため、このフィールドは `[ThreadStatic]` にせず通常の静的フィールドでよい。動的な依存関係（条件分岐で読むSignalが変わる場合）にも自然に対応する。Source Generator は Binding 層の定型コード生成（§2.4）に限って使う。

**アナライザー（A1 の Grill でオーナーが決定、Issue #824）:** 実行時の追跡では、読み方やスレッドの誤りは、動かすまで分からない。A1 は、誤りやすい書き方をコンパイルの時に知らせる Roslyn のアナライザーを、アプリの開発者に配る。アナライザーは診断を出すだけで、コードを書き換えず、依存も決めない。`docs/design-decisions.md` が退けたコンパイル時の依存の解析（§2.2 の冒頭）は、解析の結果で実行の形を変える案で、これとは別である。

- **規則（5 つ）:** 重さは 5 つとも Warning である。どの規則も、呼び出しを書いたその場の構文と型だけを見る。いったん変数に入れてから渡した値と、別のメソッドを通した呼び出しは見えない。見えない範囲は、規則ごとの文書（下の「文書」）に書く。
  - **XYLEM100（スレッド）:** `Task.Run`、`ThreadPool.QueueUserWorkItem`・`ThreadPool.UnsafeQueueUserWorkItem`、`new Thread` の引数に直に書いたラムダ（匿名メソッドを含む）の本体で、`[UiThreadOnly]`（下の「UI スレッド専用の属性」）を付けた API を呼ぶ所を知らせる。本体は UI スレッドの外で走るので、その API は実行時に `InvalidOperationException` を投げる（§2.12）。見ないもの: メソッドグループで渡した形（`Task.Run(Work)`）、変数に入れてから渡したデリゲート、本体から呼んだ別のメソッドの中、本体の中のラムダ（UI スレッドへ渡し直すことがある）、ほかの口（`Task.Factory.StartNew`、`Parallel`、`ContinueWith` など）。
  - **XYLEM110（リアクティブ）:** 反応する書き方がある要素の API の、反応しない方の引数に直に書いた `Get()`（`IReadOnlySignal<T>`・`Signal<T>`・`Computed<T>` のもの）を知らせる。`Text(count.Get().ToString())` は、作った時の値で 1 度だけ書き、後で `count` が変わっても文字は変わらない。`Text(() => count.Get().ToString())` なら、変わるたびに書き直す。反応する書き方がある API は、同じ型にある同じ名前の多重定義のうち、同じ位置の引数が `Func<T>` か `IReadOnlySignal<T>` で、反応しない方が `T` を取るもので見分ける。今の Core では、`Text(string)` と `Text(Func<string>)`、`Image(ImageSource, …)` と `Image(Func<ImageSource>, …)`、`Background(Paint)` と `Background(IReadOnlySignal<Paint>)`、`Foreground(Color)` と `Foreground(IReadOnlySignal<Color>)`、`Disabled(bool)` と `Disabled(IReadOnlySignal<bool>)`、`Accessible(AccessibilityInfo)` と `Accessible(IReadOnlySignal<AccessibilityInfo>)` の 6 組になる（`src/XylemUI.Core/Elements/Elements.cs`、`ElementExtensions.cs`）。Primitives の公開の関数に、この組は無い。引数の式の中のラムダの中は見ない（そこは反応する書き方である）。見ないもの: 変数に入れた値（`string s = count.Get().ToString();` の後の `Text(s)`）、別のメソッドが読んで返した値。
  - **XYLEM111（リアクティブ）:** `Effect.Create` と `Computed.Create` に渡した async ラムダを知らせる。追跡は関数が同期に走る間に読んだものだけを記録するので（上の静的フィールド）、最初の `await` より後の `Get` は依存にならない。`Effect.Create` には async void のラムダとして渡り、`Computed.Create` では値が `Task` になる。`Text(Func<string>)` への async ラムダは、今の多重定義ではコンパイラが CS4010 で止めるので、規則に入れない（async ラムダは `Func<string>` に変わらない。A1 の設計の PR の前に、`Text(string)`・`Text(Func<string>)`・`Text(TextBuilder)` の 3 つの形で確かめた。出ることの無い診断の経路とテストを残さない。PR #828 のレビューの意見を、PR #834 でオーナーが決定）。見ないもの: メソッドグループで渡した async メソッド、async メソッドを呼ぶだけの同期のラムダ（`() => LoadAsync()`）。
  - **XYLEM120（スコープ）:** async メソッド（async のラムダとローカル関数を含む）で、`await` より後に書いた `Effect.Create`・`Scope.OnCleanup`・要素の生成のうち、その async 関数の本体に直に書いたものを知らせる（A1 の実装の Grill でオーナーが決定、Issue #850）。本体の中のラムダとローカル関数の中は見ない。XYLEM100 の「本体の中のラムダは見ない」と同じ線引きである。`Scope.Run` や `Scope.Create` に渡したラムダの中は、そのラムダが今のスコープを作るので正しく、テストでは `await HeadlessApp.StartAsync(…)` の後に `Scope.Create(() => { Effect.Create(…); })` と書く形が多い。`await foreach` の本体は `await` の後として数え、`await using` は数えない（破棄はスコープの終わりに走る）。今のスコープは呼び出しの間だけのもので、`await` から戻った継続には無い。そこで `Scope.OnCleanup` と要素の生成は `InvalidOperationException` を投げ、`Effect.Create` はどのスコープにも属さない Effect を作り、画面が消えても残る（§2.3）。要素の生成は、`Element` を返す静的メソッドのうち拡張メソッドでないもの（`Elements` の関数、Primitives の `Button` など）で見分ける。戻り値の型は、メソッドの元の定義で見る。型引数が `Element` になっただけの総称メソッド（`Assert.Single<Element>` など）は、要素の生成ではない。「`await` より後」は書いた順で決める。見ないもの: ループの中で `await` より前に書いた呼び出し（2 周目からは `await` の後に走る）、別のメソッドの中の呼び出し、スコープが要る拡張メソッド（`For`、`Popup`、`Menu`、`IReadOnlySignal<T>` を取る `Background` など）。
  - **XYLEM130（要素）:** 子のある箱への `For` と、同じ連鎖の 2 つ目の `For` を知らせる。`VirtualFor` も同じに扱う（同じ例外を投げ、見分け方も同じである。PR #828 のレビューの意見を、PR #834 でオーナーが決定）。どちらも実行時に `ArgumentException` を投げる（`src/XylemUI.Core/Elements/ElementExtensions.cs` 879・906 行目の 2 つの `For` と 943 行目の `VirtualFor` の文書）。子のある箱は、`Elements` の静的メソッドに `Element` の引数を 1 つ以上渡した呼び出し（`Column(header)`、`Box(child)`）で見分け、`For` の受け手から、`Element` を受けて `Element` を返す拡張メソッドの連鎖をたどってそこへ行き着くかを見る。見ないもの: 変数に入れた箱（`var list = Column(header);` の後の `list.For(...)`）、別のメソッドが返した箱、別の文で呼んだ 2 つ目の `For`。
- **追跡の外の `Get` を全部は知らせない:** 追跡の外で読むこと自体は誤りではない。`ReactiveNode.TrackRead`（`src/XylemUI.Core/Reactive/ReactiveNode.cs` 45〜51 行目）は、実行中の computation が無ければ何も登録しない。クリックのハンドラやモデルのメソッドが今の値を読むのは、正しい使い方である。誤りになるのは、変わってほしい表示に 1 度だけ読んだ値を渡す所で、それを XYLEM110 が知らせる。
- **UI スレッド専用の属性:** UI スレッドからだけ呼べる API は、Core の公開の属性 `UiThreadOnlyAttribute`（名前空間 `XylemUI`）で見分ける。アナライザーは型やメンバーの一覧を持たず、属性を読む。

  ```csharp
  [AttributeUsage(
      AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property,
      Inherited = false,
      AllowMultiple = false
  )]
  public sealed class UiThreadOnlyAttribute : Attribute;
  ```

  付ける先は、コンストラクター・メソッド・プロパティである。アナライザーは、呼んだメンバーそのものに付いた属性を読む（総称のメンバーは元の定義。プロパティの accessor は、accessor かプロパティに付いたもの。片方の accessor だけが確かめるプロパティは、その accessor に付ける）。`Inherited = false` で、派生型や上書きしたメンバーには引き継がない。インターフェースを通した呼び出しは、インターフェースのメンバーに付いていれば知らせる。Platform・Rendering・Testing の公開 API も、Core のこの属性を付ける。新しい公開 API が入口で UI スレッドを確かめるなら、この属性も付ける（§2.12）。今ある公開 API で付けるのは、入口で、または private や internal の補助を通して、`UiThread.VerifyAccess` を呼ぶものである。**属性の付いた API を呼ぶだけの公開 API にも付けてよい**（A1 の実装の Grill でオーナーが決定、Issue #850）。下の一覧の `Animation.Set` がその形で、自分では確かめず、属性の付いた `Stop` を呼ぶ。付いていれば、アプリの側で早く誤りに気づける。**一覧とコードが揃っていることは、テストで保つ**（同じ決定。ロードマップが実装の PR に残していた点）。テストは、Core・Platform.Windows・Rendering.D3D11・Testing のソースをコンパイラの API で読み、「`VerifyAccess` に、直接か、同じアセンブリの公開でないメンバーを通して届く公開メンバー」が属性を持つこと、属性を持つメンバーが `VerifyAccess` に届くか、属性の付いたメンバーを呼ぶことを確かめる。インターフェースのメンバーは本体が無いので、後者の検査から外す。このテストの「届く」は、呼び出しを名前で結び付ける粗い判定で、候補が 1 つの時だけ採る。届くのにテストが見つけない公開 API が残りうるので、テストが保つのは「見つけた分は揃っている」ことまでである。このテストは、下の一覧に無かった公開 API を見つけた。要素の拡張メソッドのうち `Width`・`Height`・`Padding`・`Gap`・`GridColumn`・`GridRow`・`AutoFlow`・`AutoColumns`・`AutoRows`・`Border`・`Overflow`・`ScrollState`・`Focusable`・`Disabled`・`Focus`・`VirtualFor` と、`PointerEvent.Capture`、`ScrollState.ScrollTo`、Testing の `HeadlessApp.SaveScreenshotAsync`・`MatchesGoldenAsync`、`HeadlessIme` と `HeadlessPointer` と `HeadlessKeyboard` の操作である。どれにも付ける。**付けないもの（同じ決定）:** `XylemApp.Run` は、呼んだスレッドを UI スレッドにする API で、「UI スレッドからだけ呼べる」とは意味が違う。Fluent のアイコンのプロパティ（`FluentIcons.*`）は、最初の読み取りで確かめに届くが、属性を付ける層（Core・Platform・Rendering・Testing）の外にあり、付けるにはアイコンを生成するツールを変える必要があるので、ロードマップの行 A2 に分ける。`Keymap.BindByName` は、属性の付いた `Bind` を呼ぶだけの API で、`Animation.Set` と同じ形なので、同じく付ける（PR #858 のレビュー）。
  - Core: `Signal.Create`、`Signal<T>.Get`・`Set`、`Computed.Create`、`Computed<T>.Get`・`Dispose`、`IReadOnlySignal<T>.Get`（実装の 2 つが確かめるので、インターフェースを通した読みにも付ける）、`Effect.Create`・`Dispose`、`ReactiveRuntime.Batch`（2 つ）、`Scope.Create`・`Run`・`OnCleanup`・`Dispose`、`ScopeTracker.ForEachActiveScope`、`SynchronousRenderGuard.Enter`・`RunOrDefer`、`UiDispatcher.Drain`、`AppFonts.Add`、`ImageCache.MaximumCount`・`MaximumBytes`・`Evict`・`Clear`、`Keymap.Bind`・`Remove`、`Animation.Forward`・`Reverse`・`AnimateTo`・`Set`・`Fling`・`SpringTo`・`Stop`、`ElementExtensions.KeyBindingFor`・`Dispatch`・`CanDispatch`（それぞれ 2 つ）
  - Platform.Windows: `Win32MessageLoop.Run`・`Quit`・`FrameScheduler`・`SetFrameClock`（2 つ）、`Win32Window` のコンストラクター・`ClientSize`・`Show`・`RequestClose`・`Dispose`・`StartExternalDrag`。`Win32MessageLoop.Dispatcher` は、行 PL1 で `UiDispatcher.Current` に替えて公開から外し、internal にした（§2.12）
  - Rendering.D3D11: `D3D11Renderer.Create`・`TextRendering` の `set`・`Render`・`Draw`（2 つ）・`Resize`・`Present`
  - Testing: `HeadlessApp.Popups`・`Find`・`FindAll`・`FindByRole`・`AccessibilityOf`・`Focus`・`SetActive`・`SetVisible`・`PumpAndSettle`・`Pump`・`AssertNoLeakedScopes`
- **置き場:** 新しいアセンブリ `XylemUI.Analyzers`（規則）と `XylemUI.Analyzers.CodeFixes`（修正の提案）を作る。どちらも netstandard2.0 で、Microsoft.CodeAnalysis.CSharp 4.14.0（`XylemUI.Generators` と同じ版）に対して書き、修正の提案は Microsoft.CodeAnalysis.CSharp.Workspaces 4.14.0 も使う。2 つは `XylemUI.Core` のパッケージの `analyzers/dotnet/cs` に、`XylemUI.Generators.dll` と並べて入れる。`XylemUI.Core.csproj` の、生成器が無ければパックを止める検査も、2 つに広げる。アナライザーは `XylemUI.Core` を参照せず、型と属性を名前（`XylemUI.UiThreadOnlyAttribute` など）で探す。修正の提案を別のアセンブリにするのは、コマンドラインのコンパイラ（`dotnet build`）が Workspaces を持たないためである。Roslyn の規則 RS1038（Microsoft.CodeAnalysis.Analyzers の文書）は、どのコンパイルの場でも渡されるとは限らないアセンブリを参照するアセンブリに、コンパイラの拡張を置かないよう求める。Avalonia も、規則（`Avalonia.Analyzers.CSharp.csproj` 13 行目は CSharp だけを参照）と修正（`Avalonia.Analyzers.CodeFixes.CSharp.csproj` 12〜13 行目は Workspaces.Common も参照）を分ける。
- **診断の番号:** 接頭辞は `XYLEM` のままにする。生成器は 001〜099（今は XYLEM001〜007、行 PL1 のホストの登録の XYLEM008・009、行 TH1 の XYLEM010・011。行 LC3 のメッセージの辞書は XYLEM012 から振る。推す一覧は §4.11 の「メッセージの辞書」の「診断」）、アナライザーは 100 からで、スレッドが 10x、リアクティブが 11x、スコープが 12x、要素が 13x である（行 LC3 のメッセージの辞書の上書きを調べる XYLEM140 を 14x の最初にするのは推奨。§4.11 の「メッセージの辞書」の「診断」）。生成器と同じく、`XylemUI.Analyzers` に `AnalyzerReleases.Shipped.md` と `AnalyzerReleases.Unshipped.md` を置いて記録する（RS2008）。
- **修正の提案（code fix）:** 2 つ入れる。
  - XYLEM110 のうち `Text(string)` の分を、`Text(() => 引数の式)` に直す。
  - `XylemUI.*` の名前空間の中の CS0118 を、`Elements.Text(...)` に直す。その中では、`using static XylemUI.Elements;` の `Text(...)` より名前空間 `XylemUI.Text` が先に見つかる（§2.13「名前空間 `XylemUI.*` の中から `Text` を呼ぶ」）。提案を出すのは、CS0118 の名前が呼び出しの `Text` で、ファイルの名前空間が `XylemUI` かその下で、`XylemUI.Elements` に `Text` があるときだけである。
  - コンパイラの診断に提案を付けられるかは、設計の PR の前に確かめた。Microsoft.CodeAnalysis.CSharp.Workspaces 4.14.0 で、`FixableDiagnosticIds` が `CS0118` の `CodeFixProvider` を書き、名前空間 `Demo.Text` と、ファイルの先頭の `using static Demo.Elements;`（`Text(string)` を持つ）と、名前空間 `Demo.Something` の中の `Text("a")` を `AdhocWorkspace` に入れた。コンパイルが出した CS0118 を `RegisterCodeFixesAsync` に渡すと提案が 1 つ登録され、当てると `Elements.Text("a")` になり、エラーは無くなった。Microsoft の API の文書（learn.microsoft.com の `CodeFixProvider.FixableDiagnosticIds`）は「この提供者が修正を出せる診断の ID の一覧」とだけ書き、コンパイラの ID を取れるかには触れていない。Visual Studio と Rider の画面で提案が出るかは、まだ見ていない。
- **テスト:** `tests/XylemUI.Analyzers.Tests` を作る。`XylemUI.Generators.Tests` と同じく、コンパイラの API で直に掛ける。テストが書いたソースを、Core を参照する `CSharpCompilation` にし、`CompilationWithAnalyzers` で診断を得る。修正の提案は、`AdhocWorkspace` で提案を当てた後の文と、当てた後のコンパイルにエラーが無いことを確かめる。規則ごとに、出る例と出ない例の両方を書く。
- **このリポジトリへの適用:** `src`・`samples`・`tests`・`benchmarks` のすべてのプロジェクトに掛ける。`Directory.Build.props` が、生成器と同じ形（`OutputItemType="Analyzer"`）で 2 つのプロジェクトを参照する。アナライザーは Core を参照しないので、生成器と違い、Core・Text・Imaging にも掛けられる。外すのはアナライザー自身のプロジェクトだけである。警告はエラーとして扱うので（`TreatWarningsAsErrors`）、診断が出ればビルドが止まる。`samples/HelloWindow/Program.cs` 134 行目は、`Task.Run` の中から `window.Show()` を呼び、UI スレッドの外の呼び出しが断られるのをわざと確かめる（S1）。ここは XYLEM100 を、理由を書いた `#pragma warning disable` で抑える。テストの中で同じように誤りをわざと起こす所（今は `tests/XylemUI.Text.Tests/AppFontsTests.cs` 133 行目の `AppFonts.Add`、`tests/XylemUI.Core.Tests/ShowForTests.cs` 545 行目の `Column(Box()).For(...)`）も、同じく理由を書いて抑える。ビルドの時間がどれだけ増えるかは、実装の PR で測る。
- **文書:** 規則ごとに `docs/analyzers/XYLEMnnn.md` を置き、何を見るか、何を見ないか、抑え方（`#pragma warning disable`、`[SuppressMessage]`、`.editorconfig` の `dotnet_diagnostic.XYLEMnnn.severity`）を書く。診断の `helpLinkUri` は、この文書（`https://github.com/YUKIKEDA/XylemUI/blob/main/docs/analyzers/XYLEMnnn.md`）を指す。
- **比べた相手:**
  - Avalonia 12.1.4: `Avalonia` のパッケージは、生成器・C# の規則・C# の修正・Visual Basic の規則の 4 つのアセンブリを analyzer として入れる（`packages/Avalonia/Avalonia.csproj` 12〜27 行目）。`AvaloniaPropertyAnalyzer` の規則（`src/tools/Avalonia.Analyzers.CSharp/AvaloniaPropertyAnalyzer.cs` 24〜173 行目）は、AVP0001 が Info で既定は off、AVP1000・AVP1001・AVP1002 が Warning で既定は on、残りの 11（AVP1010〜AVP1040）は Warning で既定は off である（off の理由は「TODO: autogenerate property metadata preserved in ref assembly」のコメント）。ほかの 2 つ（`DiagnosticIds.cs` 5〜6 行目の AVA2001・AVA2002）も Warning で既定は on である（`OnPropertyChangedOverrideAnalyzer.cs` 13〜20 行目、`BitmapAnalyzer.cs` 23〜30 行目）。Error の規則は無い。修正は別のアセンブリで、Workspaces を参照する（上の「置き場」）。Avalonia は自分のサンプルにも規則を掛ける。`samples/Directory.Build.props` 14 行目が `build/DevAnalyzers.props` を読み、それが規則と修正のプロジェクトを analyzer として参照する（3〜18 行目）。XylemUI も同じく、自分のプロジェクトに掛ける。読んだ規則の記述子に `helpLinkUri` は無い。
  - Flutter 3.47.8: アプリのひな形の `analysis_options.yaml` が `package:flutter_lints/flutter.yaml` を読み込み（`packages/flutter_tools/templates/app/analysis_options.yaml.tmpl` 12 行目）、利用者の lint はこの集まりで有効になる。lint の本体は別のリポジトリ（`flutter_lints` のパッケージと Dart の linter）にあり、読んでいない。
  - GPUI（zed v1.25.3）: 利用者に配る lint は無い（v1.25.3 の `crates` を `declare_lint`・`register_lints`・`dylint` で探して、当たらなかった）。代わりに Rust の型で守る。`ForegroundExecutor` は `not_send: PhantomData<Rc<()>>` を持ち（`crates/gpui/src/executor.rs` 32 行目）、`Send` でないので、ほかのスレッドへ移すとコンパイラが止める。`Subscription` は `#[must_use]` で（`crates/gpui/src/subscription.rs` 149 行目）、捨てると警告になる。C# の型には `Send` に当たるものが無いので、XylemUI は属性と XYLEM100 でそれに代える。
- **次のラウンドで決めること:** 「1 度だけ読む」意図を、XYLEM110 の抑制ではなく公開の API（`Peek` のような口。今の `Signal<T>.Peek` は internal）で書けるようにするか。行 A1 の次の Grill で決める。

### 2.2.1 バッチ/トランザクション境界

Signal $A$ から派生するComputed $B$, $C$ があり、両者を束ねるComputed $D$ があるとする（$A \to B, C \to D$）。$A$を更新した際、素朴なpush型のランタイム追跡では$B$経由で$D$が先に1回再計算され、その後$C$経由で$D$がもう1回再計算される。1回目の計算で$D$は「新しい$B$・古い$C$」という一時的な不整合状態（Glitch）を読む。UIにおいてはこれが境界外アクセスによる例外や一瞬のチラつきの原因になる。また、1つのイベントハンドラ内で`firstName.Set(...)`と`lastName.Set(...)`を連続して呼んだ場合、バッチ化がないとハンドラ実行中に2回フルでInvalidation〜Layout〜Paintがトリガーされる。

**採用: `Batch`境界を導入する。** イベントハンドラの実行は暗黙的に`Batch`スコープに入り、Signalの変更はマークのみを行い、Effect（およびInvalidation、§2.4の`MarkDirty`呼び出し）の発火はバッチ終了時（ハンドラ脱出時）にトポロジカル順で1回だけ実行する。

```csharp
public static T Batch<T>(Func<T> f)
{
    // 正式な終了処理は §2.2.2。Computed を一括 push 評価しない。
    // f の実行中、Signal.Set() は dirty マークのみ。
    // outermost 終了時、Effect を Depth 昇順で flush し、Dirty な Computed は読み取り時に pull する。
    // バッチ深度の増減は try / finally で行い、f が例外を投げても深度を必ず戻す。
    ...
}

public static void Batch(Action f) { ... }  // 戻り値なし版
```

イベントディスパッチ（§7）は各ハンドラ呼び出しを自動的に`Batch`で包む。開発者が明示的に`Batch`を呼ぶのは、タイマーコールバックや非同期I/O完了時など、イベントハンドラの外で複数のSignalをまとめて更新したい場合に限る。UI スレッドのキュー（§2.12）から取り出した1件、つまり `SynchronizationContext` 経由で再開した `await` の継続1回分と `UiMessage` 1件も、暗黙の `Batch` で包む（S6a）。

### 2.2.2 Reactive Scheduler

グラフ全体を毎回トポロジカルソートしない。各Computationが持つ`Depth`（トポロジカル深さ）の昇順キューで処理する。状態遷移・動的依存でのDepth再計算・lazy Computedを以下に契約する。`PendingDependencies`カウンタは採用しない。

```csharp
public enum ComputationKind { Computed, Effect }

public enum ComputationStatus
{
    Clean,    // 現在の Sources に対して値が新しい
    Dirty,    // 少なくとも1つのdependencyが変化した
    Queued,   // Effect のみ。scheduler queue に投入済み
    Running,  // 再評価中
}

// Signal と Computation のどちらかを指す ID。依存リストに大量に載るため struct にする
public readonly record struct ReactiveNodeId(ReactiveNodeKind Kind, int Index);
public enum ReactiveNodeKind : byte { Signal, Computation }

// 依存辺は両端に「相手側の何番目に載っているか」を持つ（SolidJS の observers / observerSlots と同じ形）。
// 削除は末尾との入れ替えで O(1)。配列は解放せず使い回すので、定常状態ではアロケーションしない。
internal struct SourceEdge     // 依存元（Computation）が持つ。自分が読んだ依存先
{
    public ReactiveNodeId Source;
    public int SlotInSource;    // Source の Observers 配列での自分の位置
}

internal struct ObserverEdge   // 依存先（Signal / Computation）が持つ。自分を読んでいる Computation
{
    public ComputationId Observer;
    public int SlotInObserver;  // Observer の Sources 配列での自分の位置
}

internal sealed class ComputationState
{
    public ComputationId Id;
    public ComputationKind Kind;
    public ComputationStatus Status;
    public ulong Version;     // 再評価完了時にインクリメント。依存側の鮮度判定に使う
    public ulong DirtyEpoch;  // 最後にDirtyになったflush世代。同一cycleの重複enqueueを抑制
    public uint Depth;        // 実行順序のヒント。Signalは0。正しさは Version / pull が保証する

    public SourceEdge[] Sources = [];      // 直近の再評価で読んだ依存。読んだ順に並ぶ（§2.2）
    public int SourceCount;
    public int ReadCursor;                 // 再評価中: 次に読む依存が Sources の何番目か
    public ObserverEdge[] Observers = [];  // この Computation を読んでいる Computation
    public int ObserverCount;

    public Exception? Error;               // Computed のみ。直近の再評価が投げた例外（下記）
    public required Action Run;
}

// Signal 側も同じ Observers / ObserverCount を持つ（SignalState）。

static uint DepthOf(ReactiveNodeId id) => id.Kind switch
{
    ReactiveNodeKind.Signal => 0,
    ReactiveNodeKind.Computation => GetComputation(id.Index).Depth,
    _ => throw new UnreachableException(),
};

static void RegisterDependency(ComputationState computation, ReactiveNodeId dependency)
{
    // 再評価中(Running)にのみ呼ばれる。Depthは最適化用ヒントであり、正しさの根拠ではない。
    int position = computation.ReadCursor++;
    bool sameAsLastRun = position < computation.SourceCount && computation.Sources[position].Source == dependency;
    if (!sameAsLastRun)
    {
        // 前回と食い違った位置から先の辺だけを外し、今回の依存を末尾に足す
        RemoveSourcesFrom(computation, position);
        AddSource(computation, dependency);   // Sources の末尾と、dependency の Observers の末尾に辺を足す
    }

    uint newDepth = DepthOf(dependency) + 1;
    if (newDepth > computation.Depth) computation.Depth = newDepth;
}

static void Reevaluate(ComputationState computation)
{
    computation.Status = ComputationStatus.Running;
    computation.ReadCursor = 0;    // 前回と同じ順に同じ依存を読む間は辺を触らない（全購読解除はしない）
    computation.Depth = 0;         // 減少も含めて再計算する。下流への減少伝播はしない

    var previous = _current;
    _current = computation;       // getterがRegisterDependencyを呼び、Depthが再構築される
    try
    {
        computation.Run();
        computation.Error = null;
    }
    catch (Exception exception)
    {
        HandleComputationException(computation, exception);   // 下記「例外」
    }
    finally
    {
        _current = previous;
        // 今回読まなかった末尾の依存を外す。投げた場合も、投げるまでに読んだ依存は残る
        RemoveSourcesFrom(computation, computation.ReadCursor);
    }

    computation.Version++;
    if (computation.Status == ComputationStatus.Running)
    {
        computation.Status = ComputationStatus.Clean;  // 実行中に自身が再度DirtyになっていなければCleanへ
    }
    // Running中にSignal.Setで自身がDirtyになった場合はDirtyのまま次cycleへ回す
}
```

`ComputationState` は v1 では class とする。`ReactiveArena`（§2.5）への移行は実測で必要になってから行う。

**C# 版の実装（S6a で確定）:** 上の擬似コードの形から、次の点を変えた。

- **型:** Signal と Computation は class なので、`ReactiveNodeId` の表は引かず、辺は相手のオブジェクトの参照を持つ。基底は `ReactiveNode`（`Observers` と `Version`）と `Computation`（`Sources` と状態）、具体型は `Signal<T>`・`Computed<T>`・`Effect`。公開型の基底は public にする必要があるので、`ReactiveNode` と `Computation` は public な抽象クラスで、public なメンバーは持たない
- **鮮度の判定:** `SourceEdge` は読んだときの相手の `Version`（`SeenVersion`）を持つ。dirty な Computation は、依存を読んだ順に最新にし（Computed なら pull）、`Version` を比べ、変わったものがあったときだけ再評価する。比べるのは最初の変化までなので、次の実行で読まなくなるかもしれない依存は評価しない
- **Computed の `Version`:** 再評価の結果が前回と等しい（比較器で判定）ときは進めない。読み手は再実行されない。例外になったときと、例外から戻ったときは進める
- **`DirtyEpoch` は持たない:** dirty の伝播は、すでに `Dirty` / `Queued` のノードで止まる。同じ cycle の重複した enqueue はこれで起きない
- **queue:** 深さ別のバケット（`EffectQueue`）。同じ深さの中は積んだ順。1 回の cycle の間はその cycle の queue に足さない（実行中に dirty になった Effect は次の cycle の queue へ）ので、バケットを先頭から順に実行するだけでよい。`PriorityQueue<Effect, uint>` と比べ、1 つの Signal を 1,000 個の Effect が読む場合の `Set` が 28.3 → 18.3 µs（NativeAOT、3 回ずつ交互に測った最良値）
- **安定しなかったとき:** 打ち切った時点で次の cycle の queue にある Effect は、`Queued` のまま残り、次の flush で実行される（dirty の伝播は `Queued` で止まるので、捨てると二度と実行されなくなる）
- **自分を読む Computed:** 評価中に自分を読むと `InvalidOperationException`。例外として保持し、`Get` で投げ直す
- **`Effect.Create`:** 作った時点で1回実行する。その実行は `Batch` として扱い、中で `Set` した Signal の Effect は実行の後に flush する（途中で他の Effect が走らない）。flush の中で作った場合は、その flush の次の cycle に回る。S6a のレビューで、`Batch` の外で作ると自分が読む Signal の `Set` が次の無関係な `Set` まで処理されないことが分かり、こうした
- **破棄:** `Effect.Dispose` と `Computed.Dispose` は依存への辺を外す。queue で待っている Effect を破棄すると、その Effect は実行されない。`Computed` を破棄しても読み手には通知しない。読み手は別の依存が変わって再実行されたとき、`Get` で `ObjectDisposedException` を受ける（Effect ならハンドラへ）
- **pull の再帰:** Computed の pull は鎖の長さに比例してスタックを使う。1,000 段は確かめたが、数万段の鎖は想定しない
- **Computed の中の `Set`（S6b でオーナーが決定）:** Computed の計算中に `Signal.Set` すると、debug・release とも `InvalidOperationException`（Computed は副作用を持たない。自分を読む Computed と同じく、例外として保持して `Get` で投げ直す）。layout 中の `Get` / `Set` は §2.4.1 の不変条件違反
- **Computed の所有（S9 の Grill でオーナーが決定）:** Scope は Computed を持たない。Computed は、最後の読み手（`Observers` の最後の辺）が外れたら、上流の `Observers` から自分を外す。読んだ依存とその版（`Sources` と `SeenVersion`）は残す。読み手のいない Computed は `Set` で dirty にされず、Signal から参照されないので GC に回収される。読み手のいない状態の `Get` は、ランタイム全体の版（どれかの Signal が変わるたびに進む）が前回と同じなら値をそのまま返し、違えば依存の版を順に確かめて、変わっていれば計算し直す。Effect や Computed の中で再び読まれたら、上流の `Observers` に登録し直す。`Dispose` はこれまでどおり使える。Preact Signals・Vue 3.5（最初の読み手で依存に登録し、最後の読み手で外れる。メモリ 56 % 減）・MobX（観測されない computed を止める）・Angular（live な読み手だけが逆向きの辺を張る）と同じ考え方。Solid の「所有者が Computed も持つ」は、Scope が生きている間、読まれない Computed も `Set` のたびに dirty にされるので採らない。弱参照で辺を持つ方式は、辺ごとの確保と GC の負担で採らない。**S9（C# 版で検証済み、Issue #60）:** 読み手のいない Computed の辺は `SlotInSource` が -1 で、上流には載らない。最初の読み手で上流に登録し、最後の読み手が外れると外れる（連鎖の上まで）。全体の版は `Signal.Set` が値を変えるたびに進む。テストで、最後の読み手を破棄すると `Set` で計算されず、`Get` は 1 回だけ計算して新しい値を返し、関係のない Signal が変わっても依存の版を比べて計算しないことを確かめた。また、Effect に再び読まれると登録し直すこと、参照の無くなった Computed が GC に回収される（`WeakReference`）こと、読み始めと読み終わりを 1,000 回繰り返してアロケーション 0 であることも確かめた
- **公開 API:** `Signal.Create(value, comparer)`・`Computed.Create(func, comparer)`・`Effect.Create(action)`（上記。`Dispose` で止める）・`ReactiveRuntime.Batch`・`ReactiveRuntime.UnhandledExceptionHandler`。読み取り専用の型は `IReadOnlySignal<T>`

**依存辺の差分維持:** 大半の再評価は前回と同じ依存を同じ順に読むので、`ReadCursor` が前回の `Sources` と一致している間は辺を張り替えない。条件分岐で読む依存が変わったときだけ、食い違った位置から先を付け替える（Preact Signals のノード再利用と同じ考え方）。1回の実行で同じ依存を2度読んだ場合は辺を2本持つ。dirty 化は冪等なので結果は変わらない。辺を外すときは、相手側の配列で末尾の辺を空いた位置へ移し、移した辺の相手が持つ `Slot*` を書き換える。

**同じ値の `Set`:** `Signal<T>.Set(value)` は、比較器（既定は `EqualityComparer<T>.Default`、`Signal.Create(value, comparer)` で差し替え可）で現在値と等しければ何もしない。dirty にもせず、`Version` も進めない。強制的に通知する API は持たない。同じ値でも通知が必要な場合は、値の型の側で区別できるようにする（R3 の `ReactiveProperty` と同じ扱い）。

**例外:**

- **Effect** が投げた例外は `ReactiveRuntime.UnhandledExceptionHandler`（既定は `Trace` への出力）に渡し、flush は残りの Effect を続ける。購読は止めない。投げるまでに読んだ依存は残るので、それが変われば Effect は再実行される（R3 の OnErrorResume と同じ考え方）
- **Computed** が投げた例外は値の代わりに `Error` として保持し、`Get` のたびに投げ直す（`ExceptionDispatchInfo` で元のスタックを保つ）。依存が変われば通常どおり再評価する
- ハンドラ自体が投げた例外は捕捉して捨てる。flush を途中で止めない
- 内部の不変条件違反（`Invariant.Fail`）は捕捉しない

**状態遷移（正式契約）:** Effect と Computed で分ける。`Queued` は Effect 専用。

```text
Effect:
  Clean -- dependency changed --> Dirty
  Dirty -- outermost batch / 次cycle で未Queuedなら enqueue --> Queued
  Queued -- 依存Computedを pull して実行開始 --> Running
  Running -- 再評価完了、実行中に再Dirtyなし --> Clean
  Running -- 再評価中にSignal.Setで再Dirty --> Dirty（次のstabilization cycleでQueued）

Computed:
  Clean -- dependency changed --> Dirty
  Dirty -- 読み取り時に pull --> Running
  Running -- 再評価完了、実行中に再Dirtyなし --> Clean
  Running -- 再評価中に再Dirty --> Dirty
  Computed は scheduler queue に入れない。Queued へは遷移しない。
```

**Depthの契約:** Depth は Effect の実行順序を最適化するヒントであり、正しさを保証する情報ではない。正しさは dependency traversal と `Version`、および Computed の pull 評価が保証する。再評価の冒頭で`Depth = 0`に戻し、今回の購読から再構築する。下流への減少伝播はしない。Depth が一時的に古くても、Effect → pull Computed → pull dependency で最新値を取る。`MaxFlushIterations`は1回の flush が許容する stabilization cycle 数の上限であり、Depth値ではない。

**Computedはlazy、Effectはeager。** Computedはbatch終了時のqueueには通常入れない。Effect（または他のComputed）が値を読んだ時点で、対象がDirtyならその場で`Reevaluate`する（pull）。Effectはoutermost batch終了時に必ずqueueへ入り、Depth昇順で実行する。実行直前に、DirtyなComputed依存を再帰的にpull評価してから本体を走らせる。§2.4の`Invalidate(node, ChangeKind)`呼び出しはEffect側（描画に反映する処理）から行われる。

```csharp
public static T Batch<T>(Func<T> f)
{
    // fの実行中、Signal.Set()は該当ComputationをDirtyにし、
    // Effectのみ（かつ未Queued）をscheduler queueへ投入する。ComputedはDirtyマークのみ。
    // f終了時、queueをDepth昇順（PriorityQueue<ComputationId, uint>、または深さ別バケット）で処理する。
    // 各Effect実行前に、DirtyなComputed依存をpull評価する。
    ...
}
```

**batchの契約:**

```text
batch depth > 0（nested batch中）でのSignal.Set()
    → dirtyマークのみ行い、flushはしない（最も外側のbatchの終了を待つ）

batch outermost（最も外側のbatch）の終了時
    → schedulerをflush（EffectをDepth昇順。DirtyなComputedはEffect実行前にpull）
    → flush中に新たなdirtyが発生した場合（Effect内のSignal変更等）
    → 次のstabilization cycleとして再度flushする
    → 無限ループを防ぐため MaxFlushIterations（暫定値: 100）を設ける。
      超過は「循環を検出した」ではなく「configured cycle limit 内で安定しなかった」。
      診断は Reactive graph failed to stabilize within the configured cycle limit。
      debug・release とも、診断用の例外（ReactiveStabilizationException）を
      ReactiveRuntime.UnhandledExceptionHandler に渡し、現在の flush を中断する（下記）
```

**S6a（C# 版で検証済み、Issue #25）:** `Batch` 内の複数 `Set` は Effect を1回だけ flush し、ダイヤモンド（A→B,C→D）の D は pull で1回だけ評価され、新しい B と古い C を同時に読まなかった。Computed は queue に入らない。条件分岐で読む依存が変わると、変わった位置から先の辺だけが付け替わった。定常状態の `Set` → flush はアロケーション 0（Debug・Release、1 万回）。Effect 内の `Set` は次 cycle で処理され、安定しない Effect は 100 cycle で打ち切られて診断がハンドラに届いた。UI スレッドのキューから取り出した1件（`await` の継続・メッセージ）は暗黙の `Batch` になった。NativeAOT で、Signal → Computed → Effect の `Set` は 1 回約 53 ns、1 万個の Signal と Effect の `Batch` は約 0.34 ms（§11.3 の Reactive 更新 0.5 ms の内側）。

**S6b（C# 版で検証済み、Issue #30）:** `MarkDirty` は起点に `SelfDirty`、境界までの経路に `SubtreeDirty` を立て、境界（構造の境界・計算された境界・根）で `LayoutRoots` に積んで止まった。Color は積まない。worklist は浅い順に処理し、入れ子の根を二重に layout しなかった。pass の中で dirty になったものは次の cycle で処理され、上限（100）で打ち切って診断が届いた。Block / Flex は手計算した矩形と一致し、clean な子はキャッシュで省略された（測る実行と layout の実行の両方）。layout 中の Signal の `Get` / `Set` は不変条件違反になった。1 万ノードで1か所を変えた再 layout はアロケーション 0（テスト、Debug・Release）。NativeAOT で、10,101 ノードの最初の layout が約 1.6 ms、1か所を変えた再 layout が 21.1 µs、固定サイズの行の中の変更が 5.5 µs、ウィンドウ幅の変更（全ノードの制約が変わる）が約 1.6 ms（§11.3 の Layout 2.0 ms の内側）。

**安定しない flush の扱い（C# 版で変更）:** 上限を超えるのはアプリ側の循環（Effect が自分の依存を書き続ける等）であり、内部の不変条件違反（§0.1）ではない。debug と release で振る舞いを変えず、テストで確かめられるよう、診断用の例外をハンドラに渡して打ち切る。.NET の `Debug.Fail` はデバッガが付いていないとプロセスを終えるので使わない。debug で止めたい場合はハンドラ側でブレークする。

nested batchのネスト管理・安定化打ち切りの具体的アルゴリズムの詳細仕様化は、引き続き S6 の実装検証を経てから正式化する。例外の扱いは上の「例外」で確定した。

### 2.3 所有権（ownership）とdisposal

GCとは別に、購読解除・a11yツリーからの除去・IME状態解放などの明示的な後始末が必要。ファイナライザは実行時期が不定で、UI スレッドでも実行されないため後始末には使わない。**所有権ツリー(Scope)** を導入し、親スコープ破棄時に配下のクリーンアップ関数を再帰的に実行する。

**破棄順序は2段階で契約する: (1) 子Scopeを先に、登録の逆順（LIFO）で破棄する。(2) その後、自身の`Cleanups`を登録の逆順（LIFO）で実行する。** 子Scopeが親のリソースを参照しうる一方、親のcleanup自体は自身の子が全て破棄された後に実行されるべきなので、「子が先、親が後」という大枠の順序は維持しつつ、各階層内はLIFOにする。

```csharp
public sealed class Scope : IDisposable
{
    private readonly List<Action> _cleanups = new();
    private readonly List<Scope> _children = new();

    public void Dispose()
    {
        // 1. 子Scopeを登録の逆順(LIFO)で先に破棄する
        for (int i = _children.Count - 1; i >= 0; i--)
        {
            _children[i].Dispose();
        }
        // 2. 自身のcleanupsを登録の逆順(LIFO)で実行する
        for (int i = _cleanups.Count - 1; i >= 0; i--)
        {
            _cleanups[i]();
        }
    }
}
```

**cleanup の例外（C# 版で追加）:** C# では cleanup が例外を投げると後続の cleanup が実行されずにリークする。cleanup の例外は捕捉して残りの cleanup を最後まで実行し、全て終わってから `AggregateException` として報告する。debug と release で扱いを変えない（`Debug.Fail` はデバッガが無いとプロセスを終え、テストで確かめられないため使わない。§2.2.2 の安定しない flush と同じ）。

上記は概念上の表現である。実装では Scope 本体を `ScopeArena`（§2.5）に置き、`UiNode` からは `ScopeRef`（アリーナのハンドル。公開の `ScopeHandle` はこれを包む）で参照する。

**今の Scope（S9 の Grill でオーナーが決定）:** コンポーネント関数を実行している間は「今の Scope」が決まっていて、その間に作った Effect・子の Scope・後始末はその Scope に属する。今の Scope は UI スレッド専用の static で持つ（Core は UI スレッドだけで動くので `[ThreadStatic]` は要らない）。SolidJS の owner（`getOwner` / `runWithOwner` / `onCleanup`）、Vue の `effectScope`、Svelte 5 と同じ形で、Scope をコンポーネントの全部の関数に引数で渡す形は採らない。

```csharp
public static class Scope
{
    public static ScopeHandle Current { get; }       // 今の Scope。Scope の外では default
    public static ScopeHandle Create(Action body, [CallerMemberName] string owner = "");  // 今の Scope の子を作り、body をその中で実行する
    public static bool Run(ScopeHandle scope, Action body);  // scope を今の Scope にして body を実行する。破棄済みなら実行せず false
    public static void OnCleanup(Action cleanup);    // 今の Scope（Effect の実行中はその Effect）に後始末を登録する
    public static void Dispose(ScopeHandle scope);   // 子を LIFO、その後に自分の後始末を LIFO
}
```

**`await` の後（S9 のレビューで追加）:** 今の Scope は UI スレッドの static なので、`await` をまたいで引き継がれない。`await` の継続（§2.12 の `SynchronizationContext` から呼ばれる）は Scope の外で動き、そこで作った Effect は所有者がなく、`OnCleanup` は例外になる。`await` の前に `Scope.Current` を取っておき、後で `Scope.Run(scope, ...)` に渡す（SolidJS の `getOwner` / `runWithOwner` と同じ）。`await` の間に部品が破棄されるのは普通のことなので、破棄済みの Scope を渡した `Run` は例外にせず、本体を実行しないで `false` を返す（§2.5 の、非同期の文脈では破棄済みのハンドルを静かに無視する方針）。

```csharp
async Task LoadAsync()
{
    ScopeHandle scope = Scope.Current;
    var items = await FetchAsync();
    // false: the part of the screen went away during the await, so there is nothing to render.
    _ = Scope.Run(scope, () => Effect.Create(() => Render(items)));
}
```

**Effect は所有者（S9 の Grill でオーナーが決定）:** Effect の実行中に作った子の Effect・Scope と、登録した後始末は、その Effect に属する。次に再実行する前と、Effect を破棄したときに、子を LIFO、その後に後始末を LIFO で片付ける（Solid と同じ）。こうしないと、`Show` / `For` のように Effect の中で部分木を作る部品で、再実行のたびに前の部分木が残る。

**破棄の途中（S9 のレビューで追加）:** 破棄の途中の Scope は新しい子を取らない。破棄の途中の Scope が今の Scope のまま（たとえば `Create` の本体が自分の Scope を破棄した）その後始末が Scope や Effect を作ると、それは所有者のない物になり、破棄された Scope より長く生きる。実行中の Effect が自分を破棄した場合、その実行の残りには今の Scope がなく、`OnCleanup` は例外になり、作った Effect は所有者のない物になる。

**後始末の例外の行き先（S9 のレビューで追加）:** `Scope.Dispose` と `Effect.Dispose` は、後始末の例外を `AggregateException` として呼び出し元に投げる。Effect の再実行の前の片付けは呼び出し元がいない（flush の中で起きる）ので、`ReactiveRuntime.UnhandledExceptionHandler` に渡す。`using` の中で `Dispose` が例外を投げると、`using` の本体の例外を隠すので、後始末は例外を投げないように書く。`Create` の本体と後始末の両方が例外を投げたときは、本体の例外を先頭にした `AggregateException` にする（本体の例外を失わない）。

**Scope の外の Effect（S9 の Grill でオーナーが決定）:** どの Scope の中でもないところで作った Effect（アプリの起動時の処理など）は許し、`Dispose` で止める。アプリの状態を Scope の外に置けるようにするためである。`ScopeTracker` を有効にしているときは、所有者のない Effect も一覧に出す（Solid は root の外の computation を開発時に警告するだけで、作ることは許している）。

**リーク検出（`ScopeTracker`）:** GUI のように寿命の長いアプリでは、破棄し忘れた Scope が購読・タイマー・OS リソースを抱えたまま残るのが典型的なリークになる。R3 の `ObservableTracker` と同じく、有効にしたときだけ生きている Scope を記録する仕組みを持つ。

```csharp
public static class ScopeTracker
{
    public static bool IsEnabled { get; set; }            // 既定は false
    public static bool CaptureStackTrace { get; set; }    // 有効時のみ意味を持つ。生成時のスタックを記録する
    public static void ForEachActiveScope(Action<TrackedScope> action) { ... }
}

public readonly record struct TrackedScope(int Id, string Owner, bool IsEffect, bool IsOwned, string? StackTrace);  // Owner は生成したコンポーネント等の名前（既定は呼び出し元の名前）
```

- 無効時のコストは、Scope の生成と破棄のたびに static な bool を1回読むだけとする（Zero-Alloc ゲートの対象経路で確保を増やさない）
- 有効時は Scope の生成で記録し、破棄で外す。所有者のない Effect も、作ったときに記録し、破棄で外す。スタックの取得は `CaptureStackTrace` のときだけ行う
- `XylemUI.Testing` は、テストの終わりに破棄されていない Scope がないことを確かめる `AssertNoLeakedScopes()` を持つ（§12）

**S9（MoonBit 版で検証済み。C# 版で再検証）:** 子を LIFO、その後自身の cleanup を LIFO とする契約はテストで閉じた。v1 は closure 配列のまま（実測は §2.5）。

**S9（C# 版で検証済み、Issue #60）:** `Scope`（`Create` / `OnCleanup` / `Dispose`）、今の Scope、Effect が所有者、`ScopeTracker` を Core に作った。テストで次を確かめた。

- 破棄の順は、子を新しい順に（孫まで）、その後に自分の cleanup を新しい順に（b11, b1, a2, a1, r2, r1）。
- cleanup が例外を投げても残りを全部実行し、実行した順の `AggregateException` になる。
- Effect が作った子の Scope と cleanup は、再実行の前と Scope の破棄で片付く。Scope の外の Effect は自分の `Dispose` で cleanup が走る。
- `Create` の本体が例外を投げると、その Scope は作った物と一緒に破棄され、例外はそのまま出る。
- 今の Scope のない `OnCleanup` と、Computed の計算中の `OnCleanup` / `Scope.Create` / `Effect.Create` は `InvalidOperationException`。
- `ScopeTracker` は有効な間、所有者の名前（既定は `[CallerMemberName]` の呼び出し元）・Effect か・所有されているかを一覧にし、破棄で外れる。無効な間は記録しない。
- `static` のラムダだけで Scope を作って破棄する定常状態はアロケーション 0（1,000 回）。

公開 API の `Scope.Create` は、公開の `readonly record struct ScopeHandle`（中に `Handle<ScopeData>` を持つ）を返し、`ScopeData` は internal にする（V1d の Grill、Issue #335）。V1d の前は `Handle<ScopeData>` を返し、`ScopeHandle` は Core の中の別名だった。アプリが見る名前を 1 つに決める。変異 9 個を試し、8 個がテストで落ちた。残りの 1 個（読み手を登録し直すときに dirty にする分岐）は到達しない分岐だった。登録し直すのは、同じ全体の版で値を確かめた直後だけだからで、分岐は消した。

### 2.4 Invalidation Architecture

テキスト内容が変わった場合、その高さが変わって親のレイアウトにまで波及することがある一方、色だけが変わった場合はペイントのみで済む。「何が変更されたか」と「何を再計算しなければならないか」は別問題であり、Reactive graph（Signalの依存関係、ダイヤモンド依存を含む有向グラフであり木ではない）と、Invalidation（何を再計算すべきかの伝播、こちらはツリー構造を前提にできる）を明確に分離する。

**ChangeKind→DirtyFlags依存関係マトリクス**: `DirtyFlags`を呼び出し側が直接操作するAPIにはしない。「何が変わったか(`ChangeKind`)」から「何を再計算すべきか」を機械的に導出する依存関係マトリクスを用意する。

```csharp
public enum ChangeKind { TextContent, Font, Size, Color, TransformProp, A11yLabel }

[Flags]
internal enum DirtyFlags : ushort
{
    None      = 0,
    Text      = 1 << 0,
    Layout    = 1 << 1,
    Paint     = 1 << 2,
    HitTest   = 1 << 3,
    Semantics = 1 << 4,
    Transform = 1 << 5,
}

// ChangeKind → 波及するDirtyFlagsの依存関係マトリクス
internal static DirtyFlags FlagsFor(ChangeKind kind) => kind switch
{
    ChangeKind.TextContent   => DirtyFlags.Text | DirtyFlags.Layout | DirtyFlags.Paint | DirtyFlags.HitTest,
    ChangeKind.Font          => DirtyFlags.Text | DirtyFlags.Layout | DirtyFlags.Paint,
    ChangeKind.Size          => DirtyFlags.Layout | DirtyFlags.Paint | DirtyFlags.HitTest,
    ChangeKind.Color         => DirtyFlags.Paint,
    ChangeKind.TransformProp => DirtyFlags.Transform | DirtyFlags.Paint | DirtyFlags.HitTest,
    ChangeKind.A11yLabel     => DirtyFlags.Semantics,
    _ => throw new UnreachableException(),
};

internal static void Invalidate(UiTree tree, NodeHandle node, ChangeKind kind)
{
    MarkDirty(tree, node, FlagsFor(kind));  // 下記2.4.1のLayoutRoots登録も内部で行う
}
```

`DirtyFlags`自体は `internal` の実装詳細であり、Signal更新時に開発者が直接触るのは`Invalidate(node, ChangeKind.TextContent)`のような意味のあるAPIのみとする。

**Binding層:** コンポーネント作者が`Invalidate(node, ChangeKind.TextContent)`を手書きしなくて済むよう、`Signal`と`Invalidate`の間に**Binding/Property層**を置く。プロパティは `ChangeKind` を持つ静的な記述子として宣言し、`node.Bind(TextProperties.Text, signal)` のように「どのプロパティにどのSignalを紐づけるか」を宣言すれば、そのプロパティが属する`ChangeKind`が自動的に決まる。WPF の `DependencyProperty` メタデータに近いが、値の格納と変更通知は持たず、Signal → UiNode への書き込み経路だけを担う。

```csharp
public sealed class NodeProperty<T>
{
    public required string Name { get; init; }
    public required ChangeKind ChangeKind { get; init; }
    internal required NodePropertySetter<T> Setter { get; init; }  // UiNode の該当フィールドへ書く
}

internal delegate void NodePropertySetter<T>(ref UiNode node, T value);

public static class TextProperties
{
    public static readonly NodeProperty<string> Text = new()
    {
        Name = "Text",
        ChangeKind = ChangeKind.TextContent,
        Setter = static (ref UiNode n, string v) => n.Text!.SetContent(v),  // 文字の葉だけに使う。TextLeaf.Buffer へコピーする（§3.2「文字の葉」）
    };
}
```

記述子の定型部分は Source Generator で生成してよい。Binding は Effect として outermost batch 内で走り、`LayoutPass` の前に UiNode へ値を書き終える。公開の入口は `Element.Bind(property, signal)` で、`.Background(IReadOnlySignal<Paint>)` などの多重定義もこれを呼ぶ。Effect は要素を作った Scope が持ち、Scope の破棄で消える（§2.13「部品の API」、V1d の Grill）。V1d の記述子は手で書く。Layout / `MeasureText` は Signal を読まない。

**DirtyFlagsと必要なパイプライン段階の対応**: `FlagsFor`が返す各フラグは、実行すべきパイプライン段階に機械的に対応する。

| DirtyFlags  | 必要な処理                                                            |
| ----------- | --------------------------------------------------------------------- |
| `Text`      | §4のテキストパイプライン再実行（シェーピング〜改行）                  |
| `Layout`    | §3のレイアウト再計算 → 連鎖的にPaint・DisplayList再構築も必要         |
| `Paint`     | §5.0のDisplayList全体再構築（Layoutは不要、v1は全体線形再構築のため） |
| `HitTest`   | §7のヒットテスト用データ更新（次回ポインタイベント時に参照）          |
| `Semantics` | §4.4.1のAccessibilityInfo更新→OS a11yツリーへの同期                   |
| `Transform` | Paint・HitTest双方に連鎖（座標変換が両方に影響するため）              |

**InvalidationBoundary:** 「Layout境界であること」と「Paint境界であること」は独立に真偽を持ちうるため、単一enumではなく独立したフラグの組にする。`Scroll`は境界の種類ではなくスクロールコンテナ固有の意味論（§3.4のMaterializationに関わる座標系・クリッピング）であるため、この構造体からは除く。

**境界判定は開発者が手動でセットするフラグではなく、エンジンが自動算出する。** 誤った宣言で結果が狂う「信じて」の旗（WPF の形）は持たない。推せない場面（親が中身を読む、決まった大きさの子など）のために、CSS の containment（`contain: size layout`）を手で置く境界として、行 L11 で足す（D3 の Grill、Issue #441）。containment は中身を無いものとして測るので、親が中身を読むことがなく、宣言が結果を狂わせない。GPUI の手で選ぶキャッシュの view も、決まった大きさを求める（`crates/gpui/src/view.rs` 41〜47 行目、242〜252 行目）。 `constraints.IsTight`は親のlayout結果に依存するため、invalidation と layout が循環する。境界を2種に分ける。

```csharp
static bool IsStructuralBoundary(in LayoutStyle style)
    => (style.Size.Width.IsFixed && style.Size.Height.IsFixed)
       || style.Algorithm.IsSizedByParent;

static bool IsComputedBoundary(in AvailableSpace constraints)
    => constraints.IsTight;  // 親からmin==maxが与えられた。layout後にだけ確定する

static bool IsLayoutBoundaryForInvalidation(in UiNode node)
{
    // MarkDirtyが使う。今フレームのconstraintsはまだ無いので、
    // スタイル由来のStructuralBoundaryか、前フレームのComputedBoundaryキャッシュだけを見る。
    return node.Layout.StructuralBoundary || node.Layout.CachedComputedBoundary;
}
```

`MarkDirty`は`IsLayoutBoundaryForInvalidation`のみを使う。layout完了後に`CachedComputedBoundary`を更新し、前フレームから境界資格が変化した場合は親へ`MarkDirty(Layout)`して次フレームで伝播範囲を修復する。内容によって外形サイズが変わりうるノード（幅固定・高さAuto等）はどちらの条件も満たさないため境界にならず、親へ`SubtreeDirty`を伝播し続ける。

**AffectsParentSizeとIsolatesSubtreeの分離**: 「境界がancestorへの伝播を止めること」と「境界が自分のsubtree layoutを再計算しなくてよいこと」は別の問いであり、単一の`Layout: bool`に混在させていたのは不正確だった。2つのフラグに分離する。

```csharp
internal struct InvalidationBoundary
{
    public bool AffectsParentSize;  // false なら、この境界でancestorへのSubtreeDirty伝播を止めてよい
    public bool IsolatesSubtree;    // true なら、この境界のAvailableSpaceが変わらない限りsubtree全体のlayoutを省略できる
    public bool Paint;
    public bool Semantics;
    public bool HitTest;
}
```

`AffectsParentSize`は上記`IsLayoutBoundaryForInvalidation`の結果（`false`ならancestorへの伝播を止めてよい）、`IsolatesSubtree`は下記のLayoutCacheKeyによるキャッシュ命中判定と連動する。`StructuralBoundary`はスタイルから、`CachedComputedBoundary`は直近layoutのconstraintsから更新する。

**LayoutCacheKey:** 境界であっても実際に渡される`AvailableSpace`は変わりうる。キャッシュの妥当性はAvailableSpace自体の一致に加え、スタイル・子構造・子孫layoutのバージョンも含めて判定する。§11.5.2の`NodeVersions`を用いる。

**`DescendantLayoutVersion`:** `ChildStructureVersion`は子の追加/削除/並び替えしか意味しない。子孫のlayout結果が変化するたびにインクリメントされる`DescendantLayoutVersion`（`NodeVersions.DescendantLayout`）をキャッシュキーに含める。

**`TryReuseCachedLayout`の使用箇所**: このキャッシュは「親から再帰された、Layout dirtyを持たない子」に対してのみ使う。`LayoutRoots`に載っているノードはdirtyである以上、キャッシュ命中を理由にスキップしてはならない。`DescendantLayout`はlayoutの**結果**として上がる値なので、dirtyな根の事前判定には使えない。

```csharp
// record struct の値等価性をそのままキャッシュ判定に使う。AvailableSpace も IEquatable な struct とする
internal readonly record struct LayoutCacheKey(
    AvailableSpace AvailableSpace,
    ulong LayoutStyleVersion,       // NodeVersions.LayoutStyle（描画の状態の `NodeVisual` と文字の色は含めない）
    ulong ChildStructureVersion,    // NodeVersions.Children（子の追加/削除/並び替え）
    ulong DescendantLayoutVersion); // NodeVersions.DescendantLayout（子孫のいずれかのrectが実際に変化）

static bool TryReuseCachedLayout(in UiNode node, AvailableSpace available, out Rect rect)
{
    rect = default;
    if (node.Dirty.SelfDirty != DirtyFlags.None) return false;
    if ((node.Dirty.SubtreeDirty & DirtyFlags.Layout) != 0) return false;

    var key = new LayoutCacheKey(
        available,
        node.Versions.LayoutStyle,
        node.Versions.Children,
        node.Versions.DescendantLayout);
    if (node.Layout.CachedKey != key) return false;

    rect = node.Layout.Rect;
    return true;
}
```

子ノードの`LayoutPass`（§2.4.1）でrectが実際に変化した場合、その親の`NodeVersions.DescendantLayout`をインクリメントして上へ伝播させる（子から親への一方向。Layout Boundaryで停止）。この伝播はO(depth)であり、境界までの深さに比例する。性能モデル上の扱いは§11.3。

### 2.4.1 Invalidation走査：LayoutRootsによる境界起点方式

dirtyになった境界ノードをフラットなリストに登録し、そのノードを起点に局所レイアウトを実行する。Flutterの`PipelineOwner`が`_nodesNeedingLayout`を使うのと同じ考え方。ルートから`SubtreeDirty`を降りる走査は、境界で伝播が止まると内側へ到達できないため採用しない。

```csharp
// 数値は MergeLayoutReason の優先度を兼ねる（大きいほど優先）
internal enum LayoutReason
{
    IntrinsicSizeChanged = 0,
    ParentLayoutChanged = 1,
    MaterializationChanged = 2,  // 子集合の変化
    WindowResize = 3,            // 最優先（OSサイズが正）
}

internal struct LayoutRequest
{
    public NodeHandle Node;
    public AvailableSpace? AvailableSpace;  // 値があれば制約源が確定している。nullは処理時に解決する
    public LayoutReason Reason;
}

internal sealed class UiTree
{
    internal readonly Arena<UiNode> Nodes = new();                // §2.5参照
    internal List<LayoutRequest> LayoutRoots = new();             // dirtyな境界、またはboundaryのない最上位。制約源付き
    private List<LayoutRequest> _layoutRootsSpare = new();        // TakeLayoutRoots で入れ替える予備（毎フレームのアロケーションを避ける）
}

static LayoutReason MergeLayoutReason(LayoutReason a, LayoutReason b)
    => b >= a ? b : a;

static void EnqueueLayoutRoot(UiTree tree, NodeHandle node, AvailableSpace? space, LayoutReason reason)
{
    var roots = CollectionsMarshal.AsSpan(tree.LayoutRoots);
    for (int i = 0; i < roots.Length; i++)
    {
        ref var r = ref roots[i];
        if (r.Node != node) continue;
        if (space is { } s) r.AvailableSpace = s;
        r.Reason = MergeLayoutReason(r.Reason, reason);
        return;
    }
    tree.LayoutRoots.Add(new LayoutRequest { Node = node, AvailableSpace = space, Reason = reason });
}

static void OverwriteLayoutRequest(UiTree tree, NodeHandle node, AvailableSpace? space, LayoutReason reason)
{
    var roots = CollectionsMarshal.AsSpan(tree.LayoutRoots);
    for (int i = 0; i < roots.Length; i++)
    {
        ref var r = ref roots[i];
        if (r.Node != node) continue;
        r.AvailableSpace = space;
        r.Reason = reason;
        return;
    }
    EnqueueLayoutRoot(tree, node, space, reason);
}
```

**`SelfDirty` / `SubtreeDirty`:** `SelfDirty`は変更の起点ノードのみに立て、そこから境界（または根）までの経路上のノードには`SubtreeDirty`のみを伝播する。境界は「子の変化が自分の**サイズ**に影響しない」ノードであり、境界自身の`SelfDirty`は立てない。ただし境界自身も**子の再配置のためにlayout algorithmを再実行する**。内容の変更（`Invalidate`）は、L5 から、変わったノードを layout し直して親が読んだものが変わったと分かったときに、経路へ伝える（下の「大きさが変わらなければ親で止める」）。

```csharp
static void MarkDirty(UiTree tree, NodeHandle origin, DirtyFlags flags)
{
    tree.GetRef(origin).Dirty.SelfDirty |= flags;  // 起点ノードのみSelfDirtyを立てる

    // Layout系フラグを含まない変更(Colorの変更等)はLayoutRootsに登録しない
    if ((flags & DirtyFlags.Layout) == 0)
    {
        tree.RegisterPaintUpdate(origin);  // Paint/HitTest/Semantics等、Layout系以外のdirtyは
                                           // 別途DisplayList再構築キュー(§5.0)側で処理する
        return;
    }

    var curr = origin;
    while (true)
    {
        ref var n = ref tree.GetRef(curr);
        n.Dirty.SubtreeDirty |= flags;  // 起点を含む経路上は全てSubtreeDirty
        n.Dirty.Epoch++;
        if (IsLayoutBoundaryForInvalidation(in n) || n.Parent.IsNone)
        {
            EnqueueLayoutRoot(tree, curr, null, LayoutReason.IntrinsicSizeChanged);
            return;
        }
        curr = n.Parent;
    }
}
```

**Layout系フラグを含まない変更:** `Layout`フラグを含まない場合（例: `ChangeKind.Color`）は`LayoutRoots`に登録せず、Paint/HitTest/Semantics別の更新キューに直接登録する。

**LayoutRootsの走査順序・重複処理・AvailableSpace未定義問題の修正**: 親子関係にある境界が同一フレームで同時に`LayoutRoots`へ積まれた場合、素朴な挿入順処理では二重計算やカスケード破壊が起きる。加えて、境界ノードを単独で再計算する際、その親はcleanなままなので`AvailableSpace`をどこから得るかが未定義だった。

(1) 各バッチを**ツリー深度の昇順にソート**し、常に浅い（親に近い）境界から先に処理する。(2) 浅いノードの`LayoutPass`によって子孫境界のdirtyが既に解消されていれば、その子孫はスキップする。(3) `AvailableSpace`は`LastAvailableSpace`を無条件に使わず、`LayoutRequest`の制約源から解決する。(4) 走査中に新たにdirtyになった境界を`Clear()`で消さないよう、**worklist**で空になるまで回す。

**AvailableSpaceの制約源:**

```text
WindowResize
  → Platform層が OS ウィンドウサイズを LayoutRequest.AvailableSpace に載せる。
    LastAvailableSpace は使わない。

ParentLayoutChanged
  → 親の LayoutPass が子へ渡す computed child constraint が制約源。
    子が LayoutRoots に独立登録されていても、親が先に処理され dirty が解消されればスキップ。

IntrinsicSizeChanged（境界で伝播停止）
  → 不変条件: 親は clean で、この境界に前回与えられた AvailableSpace はまだ有効。
    この場合に限り LastAvailableSpace を制約源として使ってよい。

MaterializationChanged
  → 仮想化した箱（`.VirtualFor` を付けた箱）を LayoutRequest に載せ、箱が持つ AvailableSpace を使う（§3.4）。
    同じフレームで Materialization と layout を繰り返すとき（§3.4「P02e で入れる形」の「フレームの中の段」）も、
    2 回目以降は同じ箱をこの理由で載せ直すだけで、作った行ごとには載せない。
```

ウィンドウリサイズ時、Platform層は`RunLayoutPass`の前に次を行う。

```csharp
static void NotifyWindowResized(UiTree tree, NodeHandle window, Size size)
{
    var space = AvailableSpace.Definite(size);
    MarkDirty(tree, window, DirtyFlags.Layout);  // 根まで（window自体が境界ならそこで停止）
    // MarkDirtyはIntrinsicSizeChangedでenqueueするが、制約源をWindowResizeで上書きする
    OverwriteLayoutRequest(tree, window, space, LayoutReason.WindowResize);
}
```

```csharp
internal struct LayoutState
{
    public LayoutStyle Style;
    public Rect Rect;
    public InvalidationBoundary Boundary;
    public bool StructuralBoundary;            // スタイルから。invalidation時に使用
    public bool CachedComputedBoundary;        // 前フレームのtight制約。invalidation時に使用
    public AvailableSpace LastAvailableSpace;  // IntrinsicSizeChanged の制約源、およびLayoutCacheKeyの一部
    public LayoutCacheKey? CachedKey;
}

static AvailableSpace ResolveAvailableSpace(UiTree tree, in LayoutRequest req)
{
    if (req.AvailableSpace is { } s) return s;
    return req.Reason switch
    {
        LayoutReason.IntrinsicSizeChanged or LayoutReason.MaterializationChanged
            => tree.GetRef(req.Node).Layout.LastAvailableSpace,
        _ => Invariant.Fail<AvailableSpace>("WindowResize/ParentLayoutChanged must carry AvailableSpace"),
    };
}

static void RunLayoutPass(UiTree tree)
{
    int iterations = 0;
    while (tree.LayoutRoots.Count > 0)
    {
        if (++iterations > MaxLayoutIterations)  // 暫定値: 100。§2.2.2のMaxFlushIterationsと同型
        {
            Diagnostics.LayoutFailedToStabilize();  // debug・release とも LayoutStabilizationException をハンドラに渡して打ち切る（§2.2.2 と同じ）
            return;
        }

        using var noAllocation = tree.Nodes.ForbidAllocation();  // Layout pass はノードを生成しない（§2.5、不変条件 12）
        var current = tree.TakeLayoutRoots();   // 作業集合を取り出し、本体は空の予備リストと入れ替える
        current.Sort(tree.DepthComparer);       // キャッシュ済みの IComparer。ラムダを毎回作らない
        foreach (var req in current)
        {
            if (!tree.IsAlive(req.Node)) continue;
            var dirty = tree.GetRef(req.Node).Dirty;  // 値コピー。ref を LayoutPass の呼び出しをまたいで持たない
            if (((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) == 0) continue;

            var available = ResolveAvailableSpace(tree, req);
            LayoutPass(tree, req.Node, available);   // dirtyな根をキャッシュでスキップしない
        }
        current.Clear();
        // TakeLayoutRoots()後にMarkDirtyされた新規LayoutRequestは tree.LayoutRoots に残っており、次のwhileへ
    }
}
```

`LayoutPass`の起点はルート固定ではなく、深度ソート済みworklistの各要素になる。

**C# 版の実装（S6b で確定）:** 上の擬似コードから、次の点を変えた・決めた。

- **型と入口:** `UiTree` が `CreateNode(style, measure)`・`AppendChild`・`SetStyle`・`GetRect` を持ち、構造とスタイルの変更はここを通す（版と dirty を正しく保つため）。`UiNode` は `LastChild`（末尾への追加を O(1) にする）と `Depth`（layout root の並べ替え）を持つ。`LayoutEngine.RunLayoutPass` は UI スレッドだけが呼べる
- **`AvailableSpace`:** 親が子の border box に許す幅と高さの範囲（最小と最大。最大は無限でもよい）。両軸で最小と最大が等しいとき tight（`IsTight`）。L1a で §3.2 の `LayoutInput` に置き換え、この型は廃止する
- **スタイルの変更（L1a で直した）:** `SetStyle` はノード自身と親を dirty にする。親のアルゴリズムがスタイル（サイズ・マージン・伸縮の係数）を読むので、ノードが境界でも親に伝える。S6b は変更をノード自身で止めていたため、固定サイズのノードの大きさを変えても親が新しい大きさを見なかった
- **計算された境界（L1a から、PR #75 のレビューの後の Grill で決定）:** 親が両軸の寸法を決めた（`KnownDimensions` が両方ある）ノードのうち、前回の layout で親が内容に依存する値を読まなかったものだけ。内容に依存する値は、測るだけの実行の結果（MinContent / MaxContent・仮の大きさ）とベースラインで、親が読むと子に印が付く。印を消すのは、dirty な親が計算し直すときだけで、その計算で読んだ子に付け直す。dirty にしたノードの layout と計測のキャッシュはすべて捨てる（Taffy の `mark_dirty` と同じ）ので、そのとき親の結果で残るものは無い。L5 から、内容の変更では、祖先に印を付けてキャッシュを捨てるのは、親が読んだ値が変わったと分かったときだけになる（下の「大きさが変わらなければ親で止める」）。clean な親が別の入力で計算するとき（キャッシュに外れたとき）は印を足すだけで消さず、キャッシュに当たった実行は印に触れない。N 個のキャッシュのうち、まだ残っている結果が読んだ子の印を、別の入力の実行が消さないため（PR #75 の再レビュー、Issue #76）。印のある子の `MarkDirty` は境界で止まらず、親へ伝わる。CSS どおりの Flex では、寸法が決まった子でも、内容が変わると兄弟や親が動く（自動の最小サイズ・wrap の行の切れ目・baseline 揃え・内容の大きさの容器）。Flutter の `RenderBox.markNeedsLayout` も、親が子の内容の大きさ・ベースライン・試しの layout を問い合わせていれば、境界を越えて親を dirty にする（`markParentNeedsLayout`）。境界を根だけにする案は、固定サイズの行の中の変更（S6b で 5.5 µs）を毎回根からの再計算にするので退けた
- **キャッシュ:** 親が子を layout するとき（`LayoutChild`）、子が clean で `LayoutCacheKey` が等しければ、前回の大きさを使い、子の中へ入らない。等しくなければ、clean でも計算し直す（制約が変わった子）。worklist の根は dirty なので、キャッシュで省略しない。これが Boundary barrier を兼ねる
- **測るだけの実行（measure）と layout の実行:** Flex が子の仮の大きさを測る実行は、大きさを返すだけでノードに何も書かない（位置・dirty フラグ・layout のキャッシュ）。キャッシュは実行の種類ごとに1つずつ持つ（`CachedKey` と `MeasureKey`。Taffy の compute-size と perform-layout と同じ分け方）。1つだけだと、Flex の子は毎フレーム「測る制約」と「最終の制約」で交互に外れ、clean な子もすべて計算し直していた（1 万ノードで1か所を変えた再 layout が 1,605 µs。分けて 21.1 µs、NativeAOT）。layout の実行は子を動かして自分の `DescendantLayout` を進めるが、測った結果は子の位置に依らない（中の内容が変われば、読んだ値が変わったときに経路が dirty になる。L5）ので、layout の実行の後に `MeasureKey` の `DescendantLayout` を付け直す
- **`DescendantLayout`:** ノードの矩形（大きさまたは位置）が変わると、そのノードの `Versions.Layout` と、境界までの祖先の `DescendantLayout` を進める。キーはアルゴリズムの後で書くので、子が進めた分を含む
- **`LayoutReason`:** S6b にあるのは `IntrinsicSizeChanged` と `WindowResize` だけ。`ParentLayoutChanged` は、親が子を直接 layout するので要らない。`MaterializationChanged` は P02e。`MarkDirty` の要求は、同じノードの要求がすでにあれば足さない。ウィンドウのリサイズは、同じノードの要求を制約付きで置き換える
- **大きさが変わらなければ親で止める（L5 の Grill で決定、Issue #108）:** Avalonia の `Layoutable.Measure` は、測り直した `DesiredSize` が変わったときだけ `ChildDesiredSizeChanged` で親を無効にし、`LayoutManager` は印の付いた要素を前回の制約で測り直してから親へ進む。XylemUI の親は、子を本番の layout のほかに違う入力で測り、内容の幅とベースラインも読むので、`DesiredSize` 1 つでは足りない。次のように決めた。
  - **入口:** 内容の種類（`ChangeKind.TextContent`・`Font`）の `Invalidate` が L5 の経路を通る。`Size` とスタイルの変更（`SetStyle`。親がスタイルを読むので親にも印を付ける）、前回 layout されていないノード（`WasLaidOut` でない）、取り付けられていないノードは、今の `MarkDirty` のまま
  - **印:** 変わったノード自身だけを dirty にして、layout root に積む（前回の入力で layout し直す要求）。境界までの経路の祖先には、まだ印を付けず、キャッシュも捨てない。L5 が止めるのは layout の伝播だけで、変わったノードの再描画（Paint・HitTest・Text）は、色の変更と同じく `PaintUpdates` に積んで伝える。祖先の `SubtreeDirty` に Layout 以外の印だけを立てる案は、深さの分だけ祖先をたどるので退けた。dirty のあるフレームは DisplayList を全体から作り直し（§2.10）、再描画が要るかは `PaintUpdates` で分かる。Flutter の `markNeedsPaint` と Avalonia の `InvalidateVisual` も、描画の無効化を layout の伝播とは別に持つ（オーナー決定、PR #109 の再レビュー）
  - **残す値:** ノードが clean から dirty に変わるときだけ、親が前回読んだもの（本番の layout の大きさ、計測のキャッシュの各項目のキーと大きさ、内容の幅、最初のベースライン）を残してから、ノードのキャッシュを捨てる。すでに dirty なら残さない（1 つの pass の前に 2 回 `Invalidate` されても、比べるのは前回の layout の値）。残した値は、比べ終わったときに捨てる。ノードの要求より先に、浅い要求の layout がノードを計算し直して clean にしたとき（別の変更で祖先が layout し直され、親の入力が変わったときなど）は、比べずに捨てて、今の `MarkDirty` と同じく親から境界（または根）までの経路に印を付ける。親の layout は新しい内容を読んだが、親の計測のキャッシュには前の内容で測った値が残っていることがあり、祖先が同じ pass でそれを読む（L5 の乱数のテストで、1 つの pass の前に複数の葉を変えたときに見つけた。オーナー決定、Issue #114）。葉を残したキーで測り直して比べる案は、親が残している値が前回の入力での本番の layout の大きさとベースラインも読んでいて、葉はもう新しい入力で layout されているので比べられず、退けた
  - **比べる:** layout の pass で、そのノードを前回の入力で layout し直し、残したキーで測り直し、内容の幅とベースラインを求め直して、残した値と比べる。どれも同じなら、親へは伝えない（親は動かない）。どれかが違えば、今の `MarkDirty` と同じく、親から境界（または根）までの経路に印を付けてキャッシュを捨て、同じ pass の worklist で続ける。親が内容を読んだ印があっても、読んだ値が変わらなければ止める
  - **比べられないとき:** 計測のキャッシュ（4 項目、使っていないものから上書き）か内容の幅の高さごとの入れ物が、親が読んだ値を上書きしていたら、その値は比べられない。上書きしたときに「上書きした」印を親の `CacheGeneration` と一緒に付け（読んだ印と同じ方式。親のキャッシュが捨てられると印も効かなくなる）、印のある子は比べずに今の `MarkDirty` で伝える（PR #109 のレビュー）。内容の幅の関数（`IntrinsicWidthsFunc`）を持たない葉は、列の中の行に置くだけで、最初の layout から 5 通り以上の入力で測られて 4 項目から溢れ、この印で伝わる（L5 の実装で確かめた）。内容の幅の関数を持つ葉（T1 からのテキストの葉）は、min-content と max-content の幅を計測のキャッシュに入れないので、同じ木で 2 項目に収まる
  - **受け入れ:** 比較に「葉の内容が変わるが大きさは変わらない」場面を足す（L1a と同じ 10,101 ノードの木で、葉 1 つの内容を、同じ大きさのまま変える。Flutter と Avalonia にも同じ場面）。この場面で、動くのは変わった葉と読んだ値の求め直しだけ（親は動かない）で、時間が Avalonia と 5 ラウンド交互の中央値で同等か速い（範囲が重なるか下回る）。大きさが変わる「1 か所の変更」は、L4 の値（S6b の意味 20.0 µs、CSS の既定 35.6 µs、`%` あり 38.0 µs、`docs/benchmarks/l4-layout.md`）よりばらつきを超えて遅くならない（オーナー決定、数字は PR #109 のレビュー）
  - **テスト:** 増分の結果は、同じ木を最初から layout した結果と同じでなければならない。木と内容の変更を乱数で作り（種を固定）、増分で layout した結果と最初から layout した結果を、全ノードの矩形と最初のベースラインで比べるテストを、L5 の基準にする。上書きした印で伝わる場面のテストと、大きさが変わらない文字の書き換えで、変わった葉が `PaintUpdates` に入るテストも入れる。乱数のテストも、各ステップで、内容を変えた葉の再描画が伝わったこと（`PaintUpdates` に入るか、今の `MarkDirty` の経路で親の `SubtreeDirty` に Paint が立つ）を確かめる（PR #109 のレビューと再レビュー）
- **計算された境界の修復は持たない:** 上の「前フレームから境界資格が変化した場合は親へ `MarkDirty(Layout)`」は入れなかった。`CachedComputedBoundary` は親が子を layout するたびに書き直され、親は子を layout し直さずに制約を変えられないので、古い値で伝播が止まることがない。S6b のアルゴリズムが両軸 tight の制約を渡すのは根だけで、根以外が計算された境界になるのは L1b の stretch から
- **`InvalidationBoundary` の構造体は持たない:** `AffectsParentSize` は `IsLayoutBoundaryForInvalidation`、`IsolatesSubtree` はキャッシュの命中で表せた。Paint / Semantics / HitTest の境界はそれぞれの行で足す
- **根と取り付け:** `UiTree.Root` は、ウィンドウの大きさを渡したノード（`NotifyWindowResized`）。木の根は 1 つで、2 つ目は不変条件違反。根から辿れるノードだけが `IsAttached` を持ち、`MarkDirty` は取り付けられていないノードで止まっても layout root を足さない（dirty フラグは残る。取り付けると `AppendChild` が親を dirty にし、親の layout が子に届く）。子を作ってスタイルを当ててから親に付ける流れ（§2.13 のメソッドチェーン）の間に pass が挟まっても落ちない。S6b のレビューで、親の無いノードをすべて根と見なしていたために、取り付ける前の `SetStyle` の後の pass が不変条件違反になることが見つかり、こうした
- **layout 中の例外:** 計測関数が投げた例外は、Effect と同じく `ReactiveRuntime.UnhandledExceptionHandler` に渡し、同じ pass の他の要求を続ける。投げた要求は捨てずに、pass の後で `LayoutRoots` に戻す（次の pass で試す）。同じノードの要求が pass 中に積まれていれば、強い理由（ウィンドウのリサイズ）が制約ごと勝つ。不変条件違反は捕まえない。同じ例外は 1 回だけ報告する（V1a の Grill でオーナーが決定、Issue #296）。葉の計測（利用者の `MeasureFunc`・`IntrinsicWidthsFunc` と文字の葉）が投げた例外は、葉の呼び出しで捕まえ、投げたノードと元の例外を持つ内部の例外に包んで投げ直す。pass の捕まえる所は、そのノードが前に同じ型の例外を報告していれば報告せずに数だけを数え（`UiTree` の内部の数。テストが読む）、そうでなければ元の例外を報告してノードに型を記録する。記録は、ノードの内容・スタイル・計測関数の変更と `MarkDirty` で消え、次の例外はまた報告する。投げたノードは dirty のまま残って次の pass でまた試されるので、すでに dirty のノードでも、これらの変更で記録を消す。減らすのは報告だけで、再試行は pass ごとに行う。そのため、投げ続けるノードは、例外を投げて捕まえる費用を pass ごとに払う。リサイズだけではノードは dirty にならないので、リサイズのたびに同じ例外を報告しない。比べた 3 つのうち、Flutter は 2 回目からの報告を 1 行の要約にする（Flutter 3.47.8 の `assertions.dart` 982〜1042 行目。数はアプリ全体で 1 つで、`resetErrorCount` で戻す）。GPUI（zed v1.25.3）は整形の失敗を毎回ログに出す（`elements/text.rs` 747〜754 行目の `log_err`）。Avalonia 12.1.4 の `LayoutManager` は計測の例外を捕まえない（`LayoutManager.cs` 145〜162・189〜198 行目は `try` と `finally` だけ）。XylemUI は要約も出さない。同じノードの同じ例外の 2 回目からは、利用者に新しい情報が無いため
- **要求の重複の確認は線形探索:** `MarkDirty` は、同じノードの要求があるかを `LayoutRoots` を先頭から探して確かめる。根の数に比例するので、1 フレームに多数の境界がそれぞれ変わる場合（固定サイズの境界 1 万個なら 5×10⁷ 回程度の比較）は、ノードの `Dirty` に「根の一覧にいる」印を持たせて O(1) にする。S6b の計測（1 か所の変更）には出ない
- **安定しなかったとき:** `MaxLayoutIterations`（100）を超えると、`LayoutStabilizationException` を `ReactiveRuntime.UnhandledExceptionHandler` に渡して打ち切る。残った要求は次の pass で処理する（Reactive と同じ）
- **ガード:** layout の pass の間は、Signal の `Get` / `Set` と Computed の `Get` が不変条件違反（debug は `InvariantViolationException`、release は `FailFast`）。layout を書くのはフレームワーク自身なので（オーナー決定）。pass は `ForbidAllocation` の区間でもあり、ノードを作ると不変条件違反
- **ノードの破棄はまだ無い:** 要求のノードが生きているかの確認は、ノードを外す処理（Materialization、P02e）と一緒に入れる

**LayoutPass は純粋な計算フェーズである。** Binding 層（§2.4）が Effect として Signal 値を UiNode プロパティへ書き終えたあとでのみ走る。`LayoutPass` / `LayoutFlex` / `MeasureText` は確定済みプロパティだけを読む。Signal の getter 呼び出し・依存登録・`Signal.Set` は禁止する（トラッキング無効、debug では assert）。pass 中に新たな Reactive dirty は発生しない。Layout 自身が子の intrinsic 変化で `MarkDirty(Layout)` することは許可し、その分は worklist の次サイクルへ回す。ノードフラグは「この pass で処理した分だけ差し引く」。`LayoutRoots` は固定配列の `Clear()` をせず、worklist で処理中追加分を次サイクルへ回す。

**SelfDirty / SubtreeDirty のlayout契約**: `SelfDirty`は「自分自身のstyle/contentが変わった」、`SubtreeDirty`は「この部分木のどこかにlayout変更がある」であり、後者は「自分を再計算しなくてよい」を意味しない。子のintrinsic size変化で親のflex/gridを解き直す必要があるため、**`SelfDirty.Layout || SubtreeDirty.Layout` ならそのノードのlayout algorithmを実行する**。起点ノードは`MarkDirty`により両方立つ。境界や中間親は`SubtreeDirty`のみでも`LayoutFlex`等を走らせ、子へ再帰する。

**子ノードへの再帰呼び出しは`LayoutFlex`/`LayoutGrid`/`LayoutBlock`各アルゴリズム関数の内部で行う（Taffy準拠の統合レイアウトパス）。** Flexboxの計算は伸縮率を解くことと子へ制約を渡すことが不可分である。`LayoutPass`自体は「このノードを計算すべきか判定し、該当アルゴリズムに委譲する」薄いディスパッチャに徹し、子への再帰・子の結果の読み戻しはアルゴリズム関数の責務とする。アルゴリズムは`SubtreeDirty.Layout`の子を必ず訪問する。クリーンな子は`TryReuseCachedLayout`で省略してよい。

**Boundary barrier:** アルゴリズムが子へ再帰するとき、その子が独立した Layout Boundary であり、`AffectsParentSize == false`、かつ渡す制約が `LastAvailableSpace` と一致し `TryReuseCachedLayout` が命中するなら、子の内部へ潜らずキャッシュサイズを採用する。親境界の再帰がネストした境界の隔離を突き抜けて二重 layout してはならない。制約が変わった子、または `SelfDirty.Layout || SubtreeDirty.Layout` の子は通常どおり `LayoutPass` する。

```csharp
static void LayoutPass(UiTree tree, NodeHandle handle, AvailableSpace available)
{
    // 再帰の前に必要な値をローカルへコピーする。ref は再帰をまたいで持たない（§2.5）
    ref readonly var before = ref tree.GetRef(handle);
    var dirty = before.Dirty;
    var algorithm = before.Layout.Style.Algorithm;
    var firstChild = before.FirstChild;

    bool needsLayout = ((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) != 0;
    if (!needsLayout) return;
    ulong epochBefore = dirty.Epoch;

    Rect newRect = algorithm switch
    {
        LayoutAlgorithm.Flex(var props) => LayoutFlex(tree, handle, firstChild, props, available),
        LayoutAlgorithm.Grid(var props) => LayoutGrid(tree, handle, firstChild, props, available),
        LayoutAlgorithm.Block           => LayoutBlock(tree, handle, firstChild, available),
        _ => throw new UnreachableException(),
    };

    // 再帰の後で ref を取り直して書き戻す
    ref var n = ref tree.GetRef(handle);
    bool rectChanged = n.Layout.Rect != newRect;
    n.Layout.Rect = newRect;
    n.Layout.LastAvailableSpace = available;
    n.Layout.CachedComputedBoundary = IsComputedBoundary(available);
    n.Layout.CachedKey = new LayoutCacheKey(
        available,
        n.Versions.LayoutStyle,
        n.Versions.Children,
        n.Versions.DescendantLayout);

    // 処理中に同じノードが再dirtyされたら Epoch が上がっている。その場合は差し引かず、
    // worklistの次サイクルに残す
    if (n.Dirty.Epoch == epochBefore)
    {
        n.Dirty.SelfDirty &= ~DirtyFlags.Layout;
        n.Dirty.SubtreeDirty &= ~DirtyFlags.Layout;
    }

    if (rectChanged)
    {
        n.Versions.Layout++;
        var parent = n.Parent;
        PropagateDescendantLayoutVersion(tree, parent);  // 境界まで O(depth)
    }
}
```

`LayoutFlex`（§3.2で詳細化）は内部で以下のような処理になる（擬似コード）。

```csharp
static Rect LayoutFlex(UiTree tree, NodeHandle parent, NodeHandle firstChild, FlexProps props, AvailableSpace available)
{
    // 1. 各子の固有サイズ(intrinsic size)を計測するため、必要な子を先行してLayoutPassする
    //    (例: flex-basis: auto の子は内容依存サイズを知る必要がある)
    // 2. 伸縮率(flex grow/shrink)を解いて各子の最終constraintを確定する
    // 3. 確定したconstraintで各子をLayoutPass(tree, child, childConstraint)する
    //    Boundary barrier: 子が独立境界かつ AffectsParentSize==false かつ制約不変なら
    //    内部へ潜らず TryReuseCachedLayout の結果を使う
    //    それ以外で子が Layout dirty でなければ TryReuseCachedLayout で省略してよい
    //    (子は自身のLayout Boundary(§2.4)を持ちうるので、通常のLayoutPass経由で処理する)
    // 4. 全子の結果(tree.GetRef(child).Layout.Rect)を読み戻し、親自身のサイズを確定して返す
    //    子の走査は NextSibling を値コピーしてから再帰する
    ...
}
```

アリーナ再帰走査中の参照の扱い（§2.5の「値コピー→計算→`ref`を取り直して書き戻し」パターン）は、この`LayoutFlex`内部での子への再帰呼び出しにも同様に適用する。

### 2.5 UiNodeのアリーナ/インデックス化とサブ構造体分離

**ポインタ木ではなくアリーナ+インデックス方式を採用する。** ノードをクラスにして`Parent`/`Children`をオブジェクト参照で持つと、GCは循環参照を回収できるものの、イベントハンドラ・タイマー・OS側のハンドルテーブルから1本でも参照が残っていれば部分木全体が生き残る。`Scope.Dispose`で明示破棄しても、参照の取りこぼしが静かなリークになる。ノード実体を値型としてフラットな配列に保持し、ノード間の関係は`NodeHandle`で表現する。GC が走査するオブジェクト数も減り、キャッシュ局所性の向上とフレーム毎のアロケーション削減（§2.1）にも寄与する。

**世代管理**: `NodeHandle`を単なる`int`のままにすると、破棄されたスロットが別ノードに再利用された際、イベントハンドラ・タイマー・アニメーション・フォーカス状態・IME・a11y・ドラッグ操作等が保持する古いハンドルが新しい無関係なノードを指してしまうダングリング参照（ABA問題）が発生する。インデックスに世代番号を組み込み、破棄時に世代をインクリメントすることで、古いハンドルからのアクセスを安全に検出・拒否できるようにする。

```csharp
// ハンドルは型引数で種類を区別する（NodeHandle と ScopeRef を取り違えない）
public readonly record struct Handle<T>(int Index, ulong Generation)
{
    public bool IsNone => Generation == 0;   // default(Handle<T>)。何も指さない
}

// global using で別名を付ける
global using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
global using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;   // 公開の ScopeHandle（§2.3）が中に持つ

internal sealed class Arena<T> where T : struct
{
    public Handle<T> Allocate(in T value);           // 空きスロットを先に使う。ForbidAllocation の中では不変条件違反
    public bool IsAlive(Handle<T> handle);
    public bool TryGet(Handle<T> handle, out T value); // ソフト文脈用（下記ポリシー）。破棄済み・再利用済みは false。コピーを返す
    public ref T GetRef(Handle<T> handle);            // 内部リンク用。stale なら不変条件違反
    public void Free(Handle<T> handle);               // 世代を進め、値を default にしてマネージド参照を落とす。stale なら不変条件違反
    public int GrowthCount { get; }                  // 配列が再確保された回数
    public AllocationForbidden ForbidAllocation();    // 確保を禁止する区間。using で終える。入れ子にできる
}

// スロットは { T Value; ulong Generation; bool IsAlive; }。解放したスロットはスタックに積んで再利用する。
// 拡張は [NoInlining] の別メソッドで、2倍に伸ばす（.cursor/rules/perf.mdc の速い経路と遅い経路）。
```

**「リンクなし」は `default`:** スロットの世代は 1 から始まるので、`default(Handle<T>)`（Index 0・世代 0）は決して生きた値を指さない（`IsNone`）。構造体に保存するリンク（`Parent` / `FirstChild` / `NextSibling`、Scope の親、フォーカス）は `Handle<T>` のまま持ち、リンクがないことを `default` で表す。`Nullable<Handle<T>>` は bool と詰め物の分だけ大きく（16 → 24 バイト）、リンクはノードごとに3本あるため使わない。メソッドの戻り値（`HitTest` の「当たりなし」など）は nullable でよい。S2 のレビューで、世代を 0 から始めていたために `default` が最初のスロットを指していたことが分かり、こう決めた。

**`ref` の寿命（C# 版の注意点）:** `UiNode` は値型なので、`TryGet` はコピーを返し、`GetRef` はスロット上の実体への `ref` を返す。`ref` 経由の書き込みはスロットに反映されるが、**アリーナ配列が容量不足で再確保されると、それ以前に取った `ref` は古い配列を指し続け、以降の書き込みは黙って失われる（例外は出ない）**。したがって `ref` は、スロットの確保を伴う処理（ノード生成・Materialization・`For` の Create）をまたいで保持しない。layout 相当の走査は **`FirstChild` / `NextSibling` を値コピーしてから再帰し、再帰の後に `GetRef` を取り直して `Rect` 等を書き戻す**。Layout pass はノードを生成しないが、この規則は全ての走査で統一する。これを2段で守る。(1) ノードを生成しないと決まっている pass（Layout pass、§2.4.1）は `ForbidAllocation()` の区間で走り、その中の確保は debug・release とも不変条件違反になる。(2) 確保を伴う処理（Materialization 等）で `ref` を持つ必要がある箇所は、`GrowthCount` を取っておき、書き戻しの前に比べる（debug の assert）。S2 で、再確保をまたいだ `ref` への書き込みが黙って失われることを再現し、(1) が働くことを確かめた。`ref` をフィールド・ラムダ・`async` メソッドに持ち出せないことはコンパイラが保証する。

MoonBit 版の S2（struct が参照型で、`get` が生きた参照を返すため再帰先の書き込みが見えてしまう）とは前提が逆だが、採るべきパターン（リンクを値コピーしてから再帰し、最後に書き戻す）は同じである。

**stale handleアクセスのポリシー:** 世代番号は`ulong`。リタイア機構は持たない。オーバーフロー自体への対策はデバッグビルドでのassertのみとする。stale handle検出後の扱いは文脈によって区別する。**タイマー・アニメーション・ポインタキャプチャ・IMEコールバックなど、非同期に発火しうる「ソフトな」文脈では`TryGet`の`false`を受けて静かに無視してよい**（対象が既に破棄されているだけで異常ではない）。一方、**`Parent`/`FirstChild`/`NextSibling`が同一フレーム内でstaleを指す場合は内部不変条件の破壊であり、`GetRef`で`Invariant.Fail`とする**（アリーナ管理自体のバグを早期発見するため）。debug 限定のチェックは `[Conditional("DEBUG")]` のメソッドに分ける。

サブ構造体へ分離する（将来の`Layout`/`Paint`/`Text`/`Input`/`A11y`/`Animation`/`Ime`/`Gesture`/`Scroll`/`Focus`の肥大化を見越す）。

**Scopeを別Arenaに分離**: `UiNode`が`Scope`を直接埋め込むのではなく、最初から`ScopeArena`として`UiNode`とは別のアリーナに分離する。`UiNode`は`ScopeRef`という軽量な参照のみを持つ。これによりノード本体の構造体サイズが増えすぎず、Scope自体のアロケーション・世代管理もNode同様のSlotMapパターンで統一的に扱える。同じパターンは将来的に`ReactiveArena`（Computation）・`AnimationArena`にも適用する。

```csharp
internal struct ScopeData
{
    public List<Action>? Cleanups;       // 遅延確保。cleanup を持たない Scope ではアロケーションしない
    public List<ScopeRef>? Children;
    public ScopeRef Parent;           // default はルート（親なし）
}

internal sealed class ScopeArena
{
    private readonly Arena<ScopeData> _scopes = new();  // §2.5のArenaSlotパターンを流用
    public void Dispose(ScopeRef scope) { ... }         // §2.3 の LIFO 契約に従う
}

internal struct UiNode
{
    public NodeId Id;
    public ScopeRef Scope;               // Scope本体はScopeArena側に置く
    public NodeHandle Parent;            // default（IsNone）はリンクなし。Nullable にしない（下記）
    public NodeHandle FirstChild;
    public NodeHandle NextSibling;
    public DirtyState Dirty;
    public LayoutState Layout;
    public TextLeaf? Text;               // 文字の葉だけが持つ（§3.2「文字の葉」、V1a）
    public NodeVisual? Visual;           // 箱の見た目と描く関数を持つノードだけ（§5.0「描画の段とフレームの駆動」、V1b）
    public NodeInput? Input;             // ハンドラ・カーソル・遮る印・フォーカスの印を持つノードだけ（§7、V1c・K1）
    public PseudoState Pseudo;           // Hovered / Pressed（V1c）、Focused / FocusVisible / FocusWithin / Disabled（K1）。§2.13
    public NodeVersions Versions;        // キャッシュ妥当性判定（§11.5.2）
}

internal struct DirtyState
{
    public DirtyFlags SelfDirty;
    public DirtyFlags SubtreeDirty;
    public ulong Epoch;
}


// V1c の前の InteractionState（疑似状態・Focusable・カーソル・IME の状態）は作らない。疑似状態は UiNode.Pseudo、
// カーソルは NodeInput に置いた（V1c の Grill）。Focusable・TabIndex・自分の Disabled も NodeInput に置き（K1）、
// 受け継いだ Disabled は Pseudo のビットに持つ。IME の状態は欄が持ち、ノードには置かない（§4.7、P02c の Grill）

// AccessibilityInfo（§4.4.1）は UiNode に置かず、付けたノードだけを持つ UiTree の表に置く（テスト ID と同じ、P02g の Grill）
```

`UiNode` は大きな struct になるため、コピーを避けて `GetRef` / `in` 引数で扱う。サブ構造体ごとに別配列へ分ける SoA 化（Layout 用配列・Paint 用配列の分離）は、§11.3 のベンチマークでキャッシュミスが問題になった場合の最適化候補とする。

**Scope内のclosure allocationリスク**: `ScopeData.Cleanups`はデリゲートのリストであり、Signal購読・イベントハンドラ・タイマー・アニメーション・OSリソースの解放処理がすべてデリゲートとしてぶら下がる。C# では変数をキャプチャするラムダはクロージャオブジェクトとデリゲートの2つをヒープに確保する（キャプチャしない `static` ラムダはデリゲートがキャッシュされ確保されない）。Fine-grained reactiveを選んだ理由（§2.1、フレーム毎のアロケーション最小化）と、Scope内部で大量のクロージャを生成する設計は方向性として矛盾しうる。`ScopeArena`分離によりアロケーション自体は多少緩和されるが、根本解決ではないため、§10.5の技術スパイクで実測してから、必要であれば`CleanupNode`/`ResourceHandle`のようなIDベース管理への置き換えを検討する。

**`ScopeData` の形（S9 で変更）:** 下の `ScopeData` は cleanup と子を `List` で持つが、それでは Scope を作るたびに `List` を確保する。C# 版では、子を兄弟の双方向リスト（`LastChild` / `OlderSibling` / `NewerSibling`）で持ち、cleanup を `Arena<CleanupEntry>` 上の片方向リスト（`LastCleanup` / `Older`）で持つ。どちらも新しい物を先頭に足すので、先頭からたどると LIFO になる。スロットは使い回すので、定常状態では確保しない（`static` のラムダなら 0 バイト）。子を外すのは O(1)。Effect は自分の Scope を持ち（`ScopeData.Effect`）、所有者の Scope が破棄されると子として一緒に破棄される。

**S9（MoonBit 版の実測。C# 版で再測定）:** MoonBit native release では、1万件の closure register が約 0.38ms、dispose が約 0.024ms（16.6ms の 2% 台）だった。同数の `CleanupKind` ID は register が約 6 倍速いが、フレーム予算は食っていない。**v1 は `List<Action>` のままにする方針を引き継ぐ。** C# 版では同じ条件で `GC.GetAllocatedBytesForCurrentThread()` によるアロケーション量と Gen0 回収回数も測り、毎フレーム数千件を作り直す経路が予算を圧迫した場合に限り ID 置換を行う。相対比較と絶対比較を混ぜないこと、再検討条件は [adr/0001-scope-cleanup-closures.md](./adr/0001-scope-cleanup-closures.md)。C# 版 S9 の比較対象は次の3つとする（D2）。

**S9（C# 版の実測、Issue #60）:** NativeAOT・ハードウェアで `samples/ScopeCost --auto`（M1a で `benchmarks/XylemUI.E2E scope-cost` に移した）を 3 回測った（中央値、31 回）。1 つの Scope に 1 万件の cleanup を積んで破棄すると、キャプチャするラムダは登録 224〜234 µs と破棄 78〜84 µs で、合わせて 16.6 ms の 1.8〜1.9 %。1 件 72 バイト（クロージャとデリゲート）、1 回 720 KB を確保し、31 回で Gen0 が 2 回、Gen1 が 1 回、停止は合計 3.2〜3.6 ms だった。`static` のラムダは登録 135〜140 µs と破棄 75〜77 µs で確保しない。比べた試作（Scope に入れず、使い回す配列に積んだもの）は、`IDisposable` の配列（R3 の `DisposableBag` の形）が 66〜71 µs と 16〜17 µs（1 件 24 バイト）、ID の配列（`CleanupKind`）が 15〜17 µs と 16〜18 µs（確保なし）。1 千件はどれも 16.6 ms の 0.3 % 以下。毎フレーム 1,000 の Scope を作って破棄する（それぞれキャプチャする cleanup 1 件と子 1 つ）と、600 フレームで Gen0 が 7 回、Gen1・Gen2 は 0 回、1 フレームの中の停止は最大 0.20〜0.24 ms、フレームの時間は中央値 145〜146 µs・最大 360〜416 µs だった。100 なら Gen0 が 1 回、停止 0.12 ms。ADR 0001 の切り替えの条件（16.6 ms の 10 % を安定して超える、Gen0 の回収がフレームごとに起きる）には当たらないので、cleanup は `List<Action>` 相当のクロージャのまま（実装は上の連結リスト）で確定する。

1. `List<Action>`（現行。キャプチャするラムダと `static` ラムダの両方）
2. `IDisposable` を struct の配列に持つ形（R3 の `DisposableBag` と同じ。追加のみで、破棄時に逆順に `Dispose`）
3. ID ベース（`CleanupKind` と対象の ID を struct の配列に持つ）

### 2.6 ツリー走査

Core の内部処理（Invalidation、Focus の Tab 移動、a11y の同期、`Show` / `For` の部分木の破棄など）は、アリーナ上の木を何度も走査する。ZLinq の `ITraverser` と同じく、アリーナの `FirstChild` / `NextSibling` / `Parent` をたどる構造体の走査器を internal に持つ。

```csharp
internal struct ArenaTraverser(UiTree tree, NodeHandle origin)
{
    public ChildrenEnumerator Children() { ... }        // 子。追加の確保なし
    public DescendantsEnumerator Descendants() { ... }  // 子孫（深さ優先・前順）。スタックはプールから借り、Dispose で返す
    public AncestorsEnumerator Ancestors() { ... }      // 祖先。追加の確保なし
}
```

- 列挙子はすべて struct で、`foreach` で使う。列挙は `TryGetNext(out NodeHandle)` の1回の呼び出しで1要素を返す形にする（ZLinq と同じ）
- 子孫の走査のスタックは、ZLinq の `RefStack` と同じくプールから借りる。定常状態では確保しない
- 走査中に木の構造（親子・兄弟のリンク）を変えない。変える処理は、走査を終えてから行う。debug ビルドでは、走査器が開始時の `NodeVersions.Children` と一致しない変更を検出して `Invariant.Fail` にする
- 公開の検索 API は Core に持たない。アプリは `Element` を自分で保持しており、木を検索する必要がない。テストとエージェント向けの検索（`app.Find` など）は `XylemUI.Testing` が持つ（§12）

### 2.7 制御構文プリミティブ

Fine-grained reactiveはview関数が初回しか実行されないため、素のif/switchで条件分岐・動的リストを表現できない。専用プリミティブが必須。

公開 API のコンポーネント関数は、アリーナ上のノードを指す軽量な値 `Element`（内部に `NodeHandle` を持つ）を返す。

**V3 で入れる形（V3 の Grill でオーナーが決定、Issue #363）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）・SolidJS v1.9.16（dom-expressions v0.40.11）・Vue v3.5.44 を読んで決めた。Flutter は `packages/flutter/lib/src/` から、SolidJS は `packages/solid/src/` から、Vue は `packages/runtime-core/src/` から、GPUI は `crates/` から書く。実装は 3 つに分け、この順に入れる。V3a は `Show` と `For` と木の操作、V3b はスクロールの範囲の使い回し（§3.4.1）、V3c は `samples/Todo` と測定である。下の `ShowState` と `motion`（もとは `exit`）の契約は、アニメーションを入れる行 AN1 のもので（D7 の Grill、§2.14）、V3 の `Show` は持たない。

```csharp
// Elements に足す（using static XylemUI.Elements;）
public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, Func<Element>? fallback = null, ShowMotion? motion = null);   // motion は AN1（§2.14）

// ElementExtensions に足す。container は子を持たない箱で、For だけがその子を決める
public static Element For<T, TKey>(this Element container, IReadOnlySignal<IReadOnlyList<T>> items,
    Func<T, TKey> key, Func<IReadOnlySignal<T>, Element> render) where TKey : notnull;
public static Element For<T, TKey>(this Element container, IReadOnlySignal<IReadOnlyList<T>> items,
    Func<T, TKey> key, Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render) where TKey : notnull;   // 順番も受ける

// 使い方（V3 の設計の PR で、リポジトリの設定のまま一時の project でコンパイルを確かめた）
Column(
    Button("Add", () => items.Set([.. items.Get(), new TodoItem(next++, $"Task {next}", false)])),
    Show(empty, () => Text("Nothing to do"), fallback: () => Text("Things to do")),
    Column().For(shown, item => item.Id, item => Row(Text(() => item.Get().Title), Button("Done", () => Toggle(item.Get().Id)))).Gap(4));
```

- **置くノード:** `Show` と `For` は、包む箱を木に足さない。行と中身は、layout の親の直接の子になる
  - 比べた実装も同じである。Flutter は要素の木と描画の木を分け、条件や一覧を組み立てる `ComponentElement` は `RenderObject` を作らない（`widgets/framework.dart` 5782〜5799 行目）。layout をするのは `RenderObjectElement` の `RenderObject` だけで（6445〜6451 行目）、`ComponentElement` が持てる子は 1 つだけである（3818〜3824 行目）。SolidJS も、行を親の子の並びにそのまま置く（`render/flow.ts` 34〜49 行目、`reactive/array.ts` 49〜177 行目）。GPUI の `.when()` は、組み立てのための糖衣にすぎない（`gpui/src/util.rs` 11〜60 行目）
  - `Show` は、条件が true なら中身のノードそのものを、false なら `fallback` のノードか `Hidden` の空のノードを、親の同じ位置に入れ替えて置く。`Hidden` のノードは layout の流れに入らない（`LayoutStyle.IsInFlow`）。入れ替えは、親の子を先頭からたどって位置を探す（O(兄弟の数)、1 回の切り替えで 1 回）
  - `For` は、子を持たない箱（`Column()` など）を受け取る拡張メソッドで、その箱の子をすべて決める。箱に子があれば `ArgumentException` を投げる。一覧と別の子を同じ列に並べるときは、列を入れ子にする（`Column(見出し, Column().For(...), ボタン)`）。Flutter の `Column(children: [見出し, ...行, ボタン])` より箱が 1 つ多い
  - CSS の `display: contents` の箱を layout に足す形は採らない。それなら一覧を兄弟と混ぜられ、Flutter と SolidJS の書き方に近い。しかし木を 1 つしか持たない XylemUI では、contents を使わない木も含め、layout の 3 つの方式・描画の段・ヒット領域・Tab の走査・範囲の走査・無効化が、子をたどるたびに contents かを確かめることになる。V2 では、ノードごとの新しい確かめが、木全体の layout が 3〜8 % 長くなった分の約半分だった（`docs/benchmarks/v2-scroll.md`）。Flutter は木を分けて、この確かめを layout で払わない。contents の子が変わると layout し直すのは箱を持つ祖先なので、`Versions.Children`・測りのキャッシュ・layout 境界の規則も 2 段になる。contents の戻り値に `.Background()` や `.On(...)` を付けても効かない。Taffy には `display: contents` が無いので（main 4204e36 の `Display` は Block・FlowRoot・Flex・Grid・None、`src/style/mod.rs` 251〜266 行目）、Taffy のテストを写す今の確かめ方も使えない。一覧を兄弟と混ぜる部品が要るようになったら、その費用を一時のビルドで測って決め直す
- **`Show` の作り直し:** 中身は、false から true に変わるたびに新しい Scope で作り、true から false に変わったらその Scope を破棄する。`fallback` も同じく、false の間だけの Scope で作る。true の間に true が書かれても作り直さない
  - SolidJS の既定の `Show` も、真偽が変わったときだけ作り直す（`render/flow.ts` 115〜124 行目）。Flutter の `Visibility` の既定（`maintainState: false`）は `visible ? child : replacement` で、隠した子を破棄する（`widgets/indexed_stack.dart` 452〜475 行目）
  - `Show` のノードを親に入れる前に条件が変わったら、`InvalidOperationException` を投げる。呼び手が持っているのは最初のノードなので、入れ替えると、呼び手には解放したノードが残る（V3a の実装、PR #369）
  - 値を中身に渡す形（SolidJS の `keyed`、`render/flow.ts` 113〜114 行目）は、要る部品が出るまで足さない。状態を残したまま隠したいときは、`Hidden` を Signal で切り替える。Flutter の `Offstage` は描かないが layout はする（`widgets/basic.dart` 3592〜3623 行目）ので、`Hidden` とは違う
- **同じキーの項目の値が変わったとき:** 行は使い回す。`render` は項目を `IReadOnlySignal<T>` で受け、値が変われば（`EqualityComparer<T>.Default` で比べる）その Signal に書く。行のフォーカスやスクロールの位置は残る
  - Flutter も、型とキーが同じなら Element を使い回し、新しい Widget で更新する（`widgets/framework.dart` 382〜384・3995〜4087 行目）。SolidJS の `For` は項目の参照がキーなので、同じ位置に新しいオブジェクトが来ると行を作り直す（`reactive/array.ts` 147・158 行目）。SolidJS の `Index` は項目を Signal にして書き直す（同 232〜233 行目）
  - 前と同じオブジェクトの項目は、比べずに Signal へも書かない。1 行の変更でも差分は全行を合わせるので、書くたびに Signal 自身の比較（レコードなら各欄）を払うと、1 万行で 1 行あたり約 26 ns かかり、差分の大半になった（V3a の実装、`docs/benchmarks/v3a-show-for.md`）
  - 順番の `IReadOnlySignal<int>` は、2 つ目の多重定義のときだけ作る。SolidJS の `For` も、描く関数が 2 つ目の引数を持つときだけ順番の Signal を作る（`reactive/array.ts` 58・169〜172 行目）
- **差分:** Vue の 5 段と最長増加部分列で、動かすノードの数を最小にする（`renderer.ts` の `patchKeyedChildren` 1834〜2076 行目、最長増加部分列は 2608〜2647 行目で O(n log n)）
  - 5 段は次のとおりである。1. 先頭から一致する分を合わせる。2. 末尾から一致する分を合わせる。3. 増えた分を作る。4. 減った分を消す。5. 残った中間を、キーからの表で突き合わせ、部分列に入らない行だけを動かす（2035〜2074 行目）。Inferno（`packages/inferno/src/DOM/patching.ts` 1318〜1320 行目）と ivi（`packages/ivi/src/lib/core.ts` 1356 行目）も最長増加部分列を使う。SolidJS の DOM の差分（dom-expressions の `reconcile.js` 2〜75 行目）は udomdiff 由来で、動かす数が最小になる保証は無い。Flutter は、先頭と末尾を合わせた後、中間の子を位置の順に置き直す（`widgets/framework.dart` 4138〜4329 行目）
  - キーを比べるのは項目とキーの配列の上で、ノードに触るのは、作る・消す・動かす・値が変わった行だけである。1 行足す、1 行消す、2 行を入れ替える、といった変更で、触るノードは数個で済む。全行の `NextSibling` を 1 回で書き直す形は、1 行足すだけでも 1 万行のノード（576 バイト）すべてに触るので採らない
  - **重なるキー:** 同じキーが一覧に 2 度以上出たら、古い一覧の同じキーの行と、出た順に 1 つずつ対応させる。対応する行の無い分は新しく作る。例外は投げない。SolidJS の `For` も、同じ項目が重なると次の位置へ順につなぐ（`reactive/array.ts` 130〜136・145〜146 行目）。Vue は開発ビルドで警告して続ける（`renderer.ts` 1955〜1971 行目）（V3 の設計の PR でオーナーが決定）
- **木の操作と `Unlink`:** `For` は、行のノードを並びの順の配列に持ち、外す・差し込む・動かすときに前の兄弟を渡す。どれも O(1) になる
  - `UiTree` に internal の 2 つの操作を足す。前の兄弟を受け取ってノードを外す操作と、前の兄弟の後ろにノードを差し込む操作である。どちらも親の `Versions.Children` と layout の印を、今の `AppendChild` と同じに扱う
  - 行の Scope を破棄すると、その行のノードの `UiTree.Remove` が走る（§2.13「持ち主と外し方」）。`For` が先に外したノードなら、`Remove` は外す手順を飛ばして解放だけをする
  - 今の `Unlink` は前の兄弟を先頭から探すので（O(子の数)）、1 万行から 1 行ずつ外すと O(n²) だった（PR #340 のレビュー）。`UiNode` に `PrevSibling` を持たせる形は採らない。`NodeHandle` は 16 バイトで、空きは 2 バイトしか無く、すべてのノードが 576 → 592 バイトになる。V2 では、`LayoutStyle` が 8 バイト大きくなったことが、木全体の layout が 3〜8 % 長くなった分の約半分だった（`docs/benchmarks/v2-scroll.md`）
- **Scope:** `Show` と `For` は、呼ばれたときの今の Scope の下に、自分の Scope を 1 つ作る。行ごとの Scope と、`Show` の中身・`fallback` の Scope は、自分の Scope の下に `Scope.Run` で作る。項目と条件を読む Effect の中では作らない。Effect は作り直す前に、自分の中で作った Scope を破棄するからである（§2.3）。行を消すときは行の Scope を、`Show` と `For` の Scope を破棄するときはすべての行と中身を破棄する。描く間は、`UiTree.Current` をその木にする（§2.13「部品の関数が木を見つける方法」）
  - SolidJS も、行ごとに `createRoot` で所有者を作り（`reactive/array.ts` 102・158・168 行目）、`For` の所有者が片付けられると全行を破棄する（60 行目）
  - 行の `render` が投げたとき、または入れられないノード（無いノード、別の木のノード、親のあるノード）を返したときは、例外を未処理の例外のハンドラへ渡し、その行は `Hidden` の空のノードで位置を保つ。差分の途中で投げると、`For` の配列と木の並びが食い違うからである。`Show` の中身は 1 つなので、そのまま投げる（V3a の実装、PR #369）
- **費用:** 並べ替えと、項目の値の変更（行を作らない変更）は、割り当て 0 にする。差分に使う配列（キー、新しい順、最長増加部分列）は `For` が持ち、足りないときだけ伸ばす。行を作る・消すときは、ノード・Scope・ハンドラ・Effect の分を割り当てる
- **確かめ方（§12.1 の層）:**
  - 第 2 層（Core）: `Show` の切り替えと作り直し、`fallback`、同じ位置への入れ替え。`For` の作る・消す・動かす・値の変更・順番の Signal、最長増加部分列で動かす行の数、行の Scope の破棄とハンドラ・Effect が残らないこと、子を持つ箱への `For` が投げること、1 万行から 1 行ずつ外す時間が行の数に比例すること
  - 第 3 層（表示リスト）: 並べ替えた後の行の位置
  - 割り当て 0: 並べ替えのフレームと、値の変更のフレーム
  - 費用: 1 万行の一覧に対して、末尾に 1 行足す・1 行消す・逆順に並べ替える・1 行の値を変える、のそれぞれの差分の時間と次のフレームの段ごとの時間。`Show` の切り替え 1 回
  - V3c（`samples/Todo`）: MoonBit 版の V3 と同じ到達点を、C# 版でも満たす（§10.5 の表、§3.4.2「V3」）。見出しに件数を出し、欄に名前を打って Add を押すのを 3 回くり返すと `todos: 3` になる（欄は行 P02b、§4.9「Todo」。V3c の Add は番号の名前の項目を足した）。項目は `ScrollView` の中の Button で、位置を 64 にした後も 2 つ目の項目の y は変わらず、行の間の位置の画素がボタンの色になる。その上に、済みの印・消す・絞り込み・並べ替えを足す。形は V3c の Grill（Issue #380）で決めた。済みは文字の頭の印と灰色の文字、消すボタンはいつも見せ（行に載せたときだけ見せる形は、ホバーを読む口が要るので行 G1）、絞り込みは 3 つのボタンで選んだものの背景を変え、並べ替えは新しい順と古い順を切り替える 1 つのボタンである
  - 費用（V3c）: `samples/Todo` の起動と、何もしていないときのメモリ（`app-startup --idle`）。1,000 項目での各操作（足す・済みの切り替え・消す・絞り込み・並べ替え）の、変更・layout・描画の段の時間（`benchmarks/XylemUI.E2E` の `todo`。サンプルの `TodoApp` を参照する。サンプルは公開の API だけで書くので、段の時刻を読めない）

**`Show`の状態機械:** (1)退場アニメーション中に親のSignalが先に破棄されると、退場中のノードが存在しないデータを参照しうる（ゾンビComputation）。対策として`Exiting`遷移時に部分のスコープを一時停止する（`Scope.Pause`、§2.14「`Show` の登場と退場」）。部分の effect は依存の辺を残したまま走らず、走るはずだったものは溜めておく。(2)退場（`motion` の退場の間）に条件が`false→true`と高速に切り替わった場合の復帰契約は下表。

```csharp
public enum ShowState { Hidden, Entering, Visible, Exiting }

public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, ShowMotion? motion = null)   // motion は D7 の Grill（§2.14）
{
    // whenがfalseになった瞬間: ShowStateをExitingへ遷移させ、
    //   1. このサブツリーのスコープを一時停止する（Scope.Pause。effect は走らずに溜まり、ビジネスロジックの再計算が止まる）
    //   2. 直前の描画状態（`NodeVisual` と文字の色、§5.0「描画の段とフレームの駆動」）をFreezeし、以降は部分の根のノードの
    //      出ている度合い（opacity/位置、使う人の値とは別）のみを Show 自身がアニメーションさせる（§2.14「`Show` の登場と退場」）
    //   3. motion の長さの終わりにScopeArena.Disposeする
    // Exiting中にwhenがtrueに戻った場合: サブツリーを復帰させ(Enteringへ)、スコープを再開して溜めた effect を走らせる（Scope.Resume）
    ...
}
```

- `Show(IReadOnlySignal<bool> when, Func<Element> render, ShowMotion? motion = null)`: `motion`省略時（`null`）は条件がfalseになった瞬間に即disposeする（V3 の形）。`motion` は D7 の Grill で `TimeSpan? exit` から改めた（§2.14、§8.1）。

**Show revival semantics**: `Exiting`中に`when`が`true`に戻った際の復帰契約を以下に明示する。

| 状態                                                         | 復帰時の扱い                               |
| ------------------------------------------------------------ | ------------------------------------------ |
| Exiting中の再表示                                            | 同一`UiNode`を復帰させる（作り直さない）   |
| Reactive graph（依存関係）の購読                             | 一時停止を解く（辺は残っている）           |
| local state（例: スクロール位置、選択範囲）                  | 保持したまま復帰                           |
| Scope配下のexternal resource（native handle、GPUリソース等） | 破棄済みでなければ保持、破棄済みなら再取得 |
| dispose済み（`motion` の退場の終了後）                       | 必ず新規`UiNode`として作り直す             |

**復帰時の初期同期プロトコル**: 再開した瞬間に現在のSignal値とComputed/Effectの状態がズレている可能性がある（`Exiting`中もSignal自体は更新され続けている場合があるため）。再開の直後に「溜めた effect のうち依存が変わったものを、現在のSignal値から再評価し、その結果に応じて必要ならdirty化してLayout/Paintへ反映する」という初期同期ステップを明示する。

```text
Exiting → (whenがtrueに戻る)
  ↓
resume（Scope.Resume。溜めた effect を 1 つのバッチで enqueue する）
  ↓
initial synchronization（依存が変わった effect だけを、現在のSignal値から再評価）
  ↓
dirty? （再評価の結果、前回の描画状態の Freeze 時点と値が異なっていればdirty）
  ↓
MarkDirty(§2.4) → 通常のInvalidation〜Layout/Paintパイプラインに合流
```

「data sourceがExiting中に破棄・再作成され、同一UiNodeが復帰する」というケースでUI状態とdomain状態の対応が崩れるリスクが指摘されているが、これはコンポーネント作者が`render`関数内でdomain側のkey変化を検知して明示的に`For`（§2.7）のkey reconciliation経由で扱うべき問題であり、`Show`自体の責務としては上表の契約と初期同期プロトコルのみを保証する。

**リソース種別ごとの保持方針**: `hidden`/`exiting`中に何を保持し何を破棄するかはリソース種別によって方針が異なるため、3層に分けて明示する。

| 層                | 該当する状態                                                                                                                     | hidden/exiting中の扱い                                                                                                                                                                                                                               |
| ----------------- | -------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Logical state     | Signal値、ローカル変数、スクロール位置、選択範囲                                                                                 | 常に保持（メモリコストが小さい）                                                                                                                                                                                                                     |
| Visual state      | 描画状態（`NodeVisual` と文字の色、§5.0）、アニメーション補間値                                                                                         | 保持しFreeze（§2.7既存の方針通り）                                                                                                                                                                                                                   |
| External resource | native window handle（§2.12）、GPUテクスチャ（§5.0.2のResourceManager）、IMEコンテキスト、a11yノード（§4.4.1）、イベントリスナー | `exiting`中は保持（即座の復帰性を優先）、`motion` の退場の終わりのdispose時に明示的に解放する。ただしGPUテクスチャ等メモリコストの大きいリソースは、`exiting`が一定時間（実装時にチューニング）継続した場合に先行解放し、復帰時に再取得する余地を残す |

- `For<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Func<T, Element> render)`（V3 の形は上の「V3 で入れる形」で、`render` は項目の Signal を受け、子を持たない箱への拡張メソッドにした）: create/reuse/move/removeを明示的に扱うreconciliation primitive。並び替え（例: `[A,B,C]`→`[C,A,B]`）では`UiNode`実体を作り直さず**アリーナ内の位置(`FirstChild`/`NextSibling`リンク)だけ動かす**。`key`→`NodeHandle`のマッピング（`Dictionary<TKey, NodeHandle>`）を保持し、リスト更新時に以下の4操作を分けて処理する。

```csharp
internal enum ForOpKind : byte { Create, Reuse, Move, Remove }

// リスト更新のたびに大量に作るため、record class ではなく struct にする
internal readonly record struct ForOp<T>(ForOpKind Kind, T? Item, NodeHandle Node);
```

`Move`は§2.5のアリーナ方式で`FirstChild`/`NextSibling`のリンクを繋ぎ替えるだけで完結し、a11y/IME/アニメーション状態を保持したノード実体の再利用とは独立して扱える。**この`For`のkey reconciliationは、§3.4のMaterialization（viewport reconciliation）とは別物であり、同一機構として流用しない。**

### 2.8 Reactive graphとScope（所有権木）の関係

**Signalの依存関係グラフ（Reactive graph）とScopeによる所有権管理（§2.3）は別物であり、混同しない。** Reactive graphはComputationが複数のSignalに依存し、複数のComputationが同じSignalに依存しうる有向グラフ（ダイヤモンド依存を持ちうる）であり、木構造ではない。一方Scopeは「いつ購読解除・リソース解放すべきか」というライフサイクルの所有関係であり、これは木構造として成立する（親スコープの破棄が子スコープの破棄を含意する）。Signal/Computation/Effectを保持するのはReactive graph側の責務、Timer・Animationハンドル・イベントリスナー等の外部リソースの解放タイミングを管理するのはScope側の責務、と明確に分離する。

### 2.9 アーキテクチャ図（全体レイヤー構成）

**4層メタアーキテクチャ**: 詳細レイヤー図の前に、より高い抽象度でのグルーピングを示す。特に「Reactive runtime（UI Runtime層）」と「Presentation pipeline層」の境界を意識して設計することが、§2.2.2のScheduler・§2.4のInvalidationを実装する際の指針になる。

```mermaid
flowchart TD
    App["Application"] --> Decl
    subgraph Decl["Declarative UI / Components"]
        D1["Signal / Show / For / Element"]
    end
    Decl --> Runtime
    subgraph Runtime["UI Runtime"]
        R1["Reactive(§2.2) / Scope(§2.3, ScopeArena) / Scheduler(§2.2.2) / Arena(§2.5)"]
    end
    Runtime --> Pipeline
    subgraph Pipeline["Presentation Pipeline"]
        P1["Invalidation(§2.4) / Layout(§3) / Text(§4) / Paint(§5)<br/>HitTest(§7) / Semantics(§4.4.1) / Materialization(§3.4)"]
    end
    Pipeline --> Platform
    subgraph Platform["Platform Runtime"]
        PL1["Window / EventLoop(§2.11) / GPU(§5.2) / IME(§4.7) / A11y(§6.2)<br/>Clipboard / Font(§4.5) / Dialog / OS APIs(§6.0)"]
    end
```

**詳細レイヤー構成**

```mermaid
flowchart TD
    subgraph Dev["開発者層"]
        API["宣言的API: Signal / Show / For / Element"]
    end
    subgraph Core["コアエンジン層（C#・safeコード）"]
        Reactive["Fine-grained Reactive<br/>Scope所有権ツリー / Reactive graph"]
        Invalid["Invalidation<br/>dirty subtree伝播 / Layout boundary(§2.4)"]
        Layout["レイアウトエンジン<br/>統一ボックスモデル(Flex/Grid/Block)"]
        Materialize["Materialization層<br/>仮想化/viewport(§3.4)"]
        Imaging["画像のデコード（XylemUI.Imaging）<br/>Wuffs / libjpeg-turbo / libwebp を C の shim で<br/>EXIF / ICC（§5.0.4）"]
        Text["テキストパイプライン（XylemUI.Text）<br/>Unicode正規化→BiDi→スクリプト/フォント分割<br/>→HarfBuzz→改行→ラスタライズ(§4)"]
        Input["入力ディスパッチ<br/>capture/bubble + ヒットテスト"]
    end
    subgraph Render["描画層"]
        Paint["ペイントパス<br/>DisplayList構築(PaintCommand列, §5)"]
        Damage["Damageアキュムレータ<br/>old/new rect union"]
        GPU["GPUバックエンド<br/>Metal(macOS) / D3D11(Windows) / wgpu(Linux)"]
    end
    subgraph Interop["Interop層（unsafe C#）"]
        MInterop["Obj-C runtime P/Invoke（objc_msgSend）<br/>+ P/Invoke で書けない API だけの薄いObj-C shim"]
        WInterop["TerraFX.Interop.Windows<br/>Win32 / COM vtable 直接呼び出し（D3D11/DXGI/DirectWrite）"]
        LInterop["SDL3 / wgpu-native の C API を LibraryImport"]
    end
    subgraph Platform["プラットフォーム層"]
        Win["ウィンドウ管理<br/>AppKit/Win32直叩き / SDL3(Linux)"]
        A11y["a11yブリッジ<br/>UIA / NSAccessibility / AT-SPI(D-Bus)"]
        Font["フォント調達<br/>DirectWrite / CoreText / fontconfig"]
    end

    API --> Reactive
    Reactive --> Invalid
    Invalid --> Materialize
    Materialize --> Layout
    Layout --> Text
    Text --> Font
    Text -->|色のグリフの PNG| Imaging
    Layout -->|画像| Imaging
    Reactive --> Input
    Input --> Win
    Layout -->|rect更新| Paint
    Text -->|glyph_runs| Paint
    Paint --> Damage
    Damage --> GPU
    GPU --> MInterop
    GPU --> WInterop
    GPU --> LInterop
    MInterop --> Win
    WInterop --> Win
    LInterop --> Win
    Reactive -->|a11yノード同期| A11y
    A11y --> Win
```

矢印は主なデータフローの向きを示す。`Invalidation`と`Materialization`は`Reactive`と`Layout`の間の層である（それぞれ§2.4・§3.4）。GPUバックエンドとOS APIの間には必ずInterop層が存在する。MoonBit 版では C / C++ / Obj-C のシム層が必須だったが、C# 版は P/Invoke と unmanaged 関数ポインタで C API・COM を直接呼べるため、**Windows と Linux では中間のネイティブ shim を置かない**。macOS は Obj-C ランタイム（`objc_msgSend`・`class_addMethod`）を P/Invoke で呼ぶ。block を要求する API など C# から扱いにくい箇所に限り、薄い Obj-C shim（`.m`）を静的ライブラリとして同梱してよい。

**COM の呼び出し方式:** D3D11 / DXGI / DirectWrite は TerraFX.Interop.Windows の宣言を使い、COM の vtable を unmanaged 関数ポインタで直接呼ぶ（P1 スパイクで NativeAOT での動作を確認する）。ランタイムのマーシャリングを経由しないため NativeAOT と相性がよく、参照カウントを自分で管理できる。RCW（`ComImport`）は使わない。RCW の解放はファイナライザ任せになり、§2.11.1 の `ResizeBuffers` の前提（ビューを全て Release 済み）を守れないためである。

**Window/Surface/Swapchain/Renderer/EventLoopの責務分離**: 上図では`GPU`→`Interop`→`Win`という単純な流れに見えるが、実装上は`Window`（OSウィンドウそのもの）・`Surface`（GPU描画対象、§5.2のバックエンド実装が保持）・`Swapchain`（バッファ管理）・`Renderer`（DisplayListからGPUコマンドへの変換、§5.0で明記した原則）・`EventLoop`（§2.11のFrameScheduler）は互いに独立した概念であり、実装時にこれらを1つの巨大なクラスに混在させない。アプリの段のホスト（`IPlatformApp`、§6.0）が `EventLoop` を持ち、ウィンドウの段のホスト（`IPlatformWindow`）が `Window` と `Renderer`（`Surface`を内包）を組にして持つ（行 PL1。フレームの時計が Windows ではスワップチェーンに、macOS と Wayland では窓にあるため）。どれも別のクラスのままにし、各々が§11.6のInvariant 9/10（GPUバックエンドはUiNodeを直接参照しない、PlatformバックエンドはCore engine型を直接変更しない）に従って疎結合を保つ構成とする。

### 2.9.1 ソリューション構成（C# 版で追加）

```text
src/
  XylemUI.Core/                # Core: Reactive / Scope / Arena / Invalidation / Layout / Materialization
                               #       DisplayList / HitTest / Input / Focus / Popup。OS API を参照しない。部品は持たない
  XylemUI.Text/                # テキストパイプライン（§4.1）。XylemUI.Core から独立
  XylemUI.Imaging/             # 画像のデコード（§5.0.4）。C の shim は native/imaging/xylemui_image.c。Wuffs・libjpeg-turbo・libwebp を C の shim で呼ぶ。EXIF の読み手、ICC の変換（skcms）。Text と Core が参照する
  XylemUI.Primitives/          # 見た目のない部品（§13.1）。ロジック・a11y・キーボード・フォーカス・開閉状態だけ
  XylemUI.Desktop/             # アプリの起動（XylemApp.Run）。OS のホストを §6.0 の契約で使い、OS の型を参照しない（V1d、PL1）
  XylemUI.Theme.Fluent/        # Fluent 2 デザインシステム（§13.2）。Primitives に見た目を被せる
  XylemUI.Testing/             # ヘッドレスホスト・仮想クロック・入力注入・PNG（§12）。製品バイナリには含めない
  XylemUI.Testing.XUnit/       # xUnit v3 の [UiFact] / [UiTheory]（§12.5「スレッド」）
  XylemUI.Testing.D3D11/       # ヘッドレスのアプリに差し込む WARP の描画（§12.3「差し込み」、Windows）
  XylemUI.Rendering.D3D11/     # GPU バックエンド（Windows）
  XylemUI.Rendering.Metal/     # GPU バックエンド（macOS）
  XylemUI.Rendering.Wgpu/      # GPU バックエンド（Linux）
  XylemUI.Platform.Windows/    # Win32 / TSF / UIA / DirectWrite。Windows のホスト（§6.0）で、D3D11 のレンダラと組にする（PL1）
  XylemUI.Platform.MacOS/      # AppKit / CoreText / NSAccessibility（+ P/Invoke で書けない API だけの、native/macos の薄い Obj-C shim）
  XylemUI.Platform.Linux/      # SDL3 / fontconfig / D-Bus / AT-SPI / portal
  XylemUI.Generators/          # Source Generator（Binding 記述子等、§2.4）
  XylemUI.Analyzers/           # アプリの開発者に配るアナライザー（§2.2「アナライザー」、行 A1）
  XylemUI.Analyzers.CodeFixes/ # その修正の提案。Workspaces を参照するので別のアセンブリにする
samples/
  Todo/
  XylemUI.Gallery/             # 全機能のショーケース（§13.3、マイルストーン G1）
tests/
  XylemUI.Core.Tests/          # 第2層・第3層（§12.1）
  XylemUI.Text.Tests/          # 第1層：Unicode 適合性テスト（§8.13）
  XylemUI.Rendering.D3D11.Tests/ # 第4層：WARP ゴールデン画像
  XylemUI.Desktop.Tests/       # 第5層：アプリの E2E（G1 で XylemUI.Gallery.Tests を足す）
  XylemUI.Platform.Windows.Tests/ # OS の API と本物のウィンドウ
  XylemUI.Primitives.Tests/    # 見た目のない部品
  XylemUI.Analyzers.Tests/     # アナライザーと修正の提案（コンパイラの API で直に掛ける）
benchmarks/
  XylemUI.Benchmarks/          # BenchmarkDotNet のマイクロベンチマーク
  E2E/                         # §11.3 のシナリオ（10k Rows、タイピング、Jank、起動時間）
tools/
  UnicodeTableGen/             # Unicode データテーブル生成器（§4.1）
vendor/
  versions.lock                # HarfBuzz / FreeType / SDL3 / wgpu-native / Unicode のバージョン固定
```

- `XylemUI.Core` は `XylemUI.Platform.*` / `XylemUI.Rendering.*` を参照しない（MoonBit 版 C0 の「Core は win32 を import しない」と同じ規則）。OS のホストが Core の契約（`IPlatformApp`・`IPlatformWindow`、§6.0）を実装し、レンダラは描き先の `IRenderTarget` を実装する。
- OS のホストは、窓とレンダラを組にするので、その OS のレンダラを参照する。Windows では `XylemUI.Platform.Windows` が `XylemUI.Rendering.D3D11` を参照する（行 PL1、Issue #877 の Grill でオーナーが決定）。逆向き（Rendering が Platform を参照する）は無い。V1d までは、Platform は Rendering を参照せず、つなぐ所を `XylemUI.Desktop` に置いていた（§2.13「ウィンドウ」）。
- 部品の依存方向は `XylemUI.Core` ← `XylemUI.Primitives` ← `XylemUI.Theme.Fluent` の一方向。Core はボタン等の部品を一切持たず、特定のデザイン（色・フォント・アイコン・アセット）も持たない。OS の見た目（明暗、ハイコントラストの色、アクセントの色。`SystemAppearance`、§13.2）は OS から読む値で、デザインではないので Core に置く（行 TH1）。アプリは使うテーマだけを参照し、NativeAOT のトリミングで使った部品だけがバイナリに残る。
- 名前空間はアセンブリ名と同じ `XylemUI.*` とする（`XylemUI.Core` の公開型は名前空間 `XylemUI` に置く）。
- `XylemUI.Generators`・`XylemUI.Analyzers`・`XylemUI.Analyzers.CodeFixes` は、単独のパッケージにせず、`XylemUI.Core` のパッケージの `analyzers/dotnet/cs` に入れて配る（§2.2「アナライザー」）。
- Core の型（`UiTree`・`UiNode` 等）は `internal` とし、Platform / Rendering には `InternalsVisibleTo` ではなく公開されたメッセージ / スナップショット型だけを渡す（§11.6 Invariant 9/10）。**今の形（V1d の Grill）:** V1b（`IRenderTarget`）と V1c（`IPointerPlatform`、`PointerInput`）は、Core の internal の型を `InternalsVisibleTo` で Rendering.D3D11 と Platform.Windows に見せ、`XylemUI.Desktop` も同じ形でつなぐ。K1b で `XylemUI.Primitives` にも見せた。ボタンのキーが、キーから Click を配る `WindowInput.ClickFromKey` と、押下の状態を書く `UiTree.SetPseudoState` を使うためである（オーナーの決定、PR #360）。公開の境界は、行 C0（Core の抽出）で決め、そこでこの形をやめる。行 PL1 の契約（`IPlatformApp`・`IPlatformWindow`・`IPlatformSettings`、§6.0）も同じ形で、internal のまま見せる（Grill の 5 巡目でオーナーが決定、Issue #872）。
- アプリがどの Platform 実装を取り込むかは、RID（`win-x64` / `osx-arm64` / `linux-x64` 等）に応じて参照を切り替える方式とする。ビルド時に選ぶ仕組みは行 PL1 で入れ（§6.0「ホストの選び方」）、具体的なパッケージ構成は C0 相当の抽出時に決める。

### 2.10 フレーム実行サイクル

```mermaid
sequenceDiagram
    participant OS as OSイベント
    participant Win as ウィンドウ管理層
    participant Input as 入力ディスパッチ
    participant Sig as Signal/Scope
    participant Inv as Invalidation
    participant Mat as Materialization
    participant Layout as レイアウトパス
    participant Paint as ペイントパス(DisplayList)
    participant Glyph as グリフをそろえる段
    participant Dmg as Damageアキュムレータ
    participant GPU as GPUバックエンド

    OS->>Win: マウスクリック等
    Win->>Input: イベント配送
    Input->>Input: 直近完成のHitTestListを参照（§7）
    Input->>Sig: OnClickハンドラ実行(capture→bubble)
    Sig->>Inv: Signal更新 → SelfDirty/SubtreeDirty伝播（Layout boundaryで吸収判定）
    Inv->>Mat: 可視範囲のノードのみ再materialize（§3.4）
    Mat->>Layout: LayoutRoots を深度順に処理し、各根で LayoutPass（§2.4.1）
    Layout->>Layout: a11y の木があれば、印の付いた節だけを直し UIA のイベントを出す（§4.4.1、P02g）
    Layout->>Paint: rect更新 → DisplayList と HitTestList を同時再構築
    Paint->>Glyph: アトラスに無いグリフをワーカーで並べて描き、空けた場所を埋める（§5.0.3「初めて出るグリフ」）
    Glyph->>Dmg: 変更されたコマンドのold/new rectをunion
    Dmg->>GPU: dirtyが存在する場合のみ、DisplayList全体を線形に再構築しGPUへ発行（§5.0.1、部分パッチはしない）
    GPU->>Win: SwapChain Present（バッファ全体。部分 Present は行 R7 で決める、§5.0.1）
```

変更のなかったノードはdirty subtreeフラグが立たないため、Layout/Materialization双方でスキップされる（§2.4）。DamageアキュムレータはGPU側の描画範囲を絞る用途ではなく、「そもそもこのフレームで再描画が必要か（フレームスキップ判定）」の用途に限定する。dirtyが存在する場合、DisplayList・頂点バッファは差分パッチではなく毎フレーム全体を線形に再構築する。入力のヒットテストは常に直近完成の `HitTestList` を使う。スクロール等で Transform だけが変わったフレームでも、次のポインタイベントより前に DisplayList と HitTestList を再構築する（§3.4.1、§7）。

**V1 の分け方（V1 の Grill でオーナーが決定、Issue #280）:** 行 V1 を次の 4 つに分け、この順に入れる。その前に、改行の行 T1 を入れる（文字の葉が最初から折り返し、§3.2 の 2 段のキャッシュの形で作れるため）。各行は、Grill → 設計の PR → 実装の順で進める。

- **V1a 文字の葉:** `TextShaper` と T1 の改行を使う計測関数、`ShapedTextCache` と `LineBreakCache`（§3.2）、文字の行の高さ、10,101 個の文字の葉のリサイズ（§11.3）、計測関数の例外の報告。設計は §3.2「文字の葉」と §2.4.1「layout 中の例外」（V1a の Grill、Issue #296）
- **V1b 描画の段とフレームの駆動:** ノードの描く関数、木を絶対座標でたどって `DrawingContext` を作る順と段、`PaintUpdates`、`Hidden` の部分木を飛ばすこと、effect → レイアウト → 描画 → Render のフレームの予約、変わらないフレームは Present しないこと。設計は §5.0「描画の段とフレームの駆動」（V1b の Grill、Issue #308）
- **V1c 入力:** Win32 のマウスとポインタのイベントの型、ヒットテストと capture・bubble、ホバーと押下の擬似状態、遮る印、ハンドラに渡す座標を倍率で割ること、カーソル、ノードの不透明度と変換。設計は §7「ポインタの入力」と §5.0「描画の段とフレームの駆動」の「不透明度・変換・擬似状態」（V1c の Grill、Issue #318）
- **V1d 部品の API とサンプル:** `Element`、`Column`・`Text`・`Button`、`TextBuilder` の未決の 2 点、`Scope.Run` の包み方と Scope の型名の見せ方、ノードを外す操作、クリックで数が増えるサンプル。設計は §2.13「部品の API」（V1d の Grill、Issue #335）。受け入れは、§10.5 の MoonBit 版の V1 と同じ到達点（ボタンの中心の画素、クリックで数が増えること、変わらないフレームで Present しないこと）を、同じ判定基準（各段階 4 問 Yes）で確かめる

**V1（MoonBit 版で到達。C# 版で再到達させる）:** Column / Text / Button でこの経路が native で通った。入力は直近 `HitTestList` を末尾から走査し、木は登らない。Button クリックは Signal を `Batch` し Text が変わる。clean フレームは Present しない。C# 版の再現手順（`dotnet test` / `dotnet run` のプロジェクト）は移植時に定義する。

### 2.11 イベントループ / Vsync待機モデル

Win32の`GetMessage`やAppKitの`nextEventMatchingMask`はブロッキングする。ブロッキング中にアニメーション（Tween等）が走っていた場合UIが停止し、逆に`PeekMessage`やポーリングを回すとアイドル時でもCPUを消費し続ける。

**採用: Event Loop Waiterとして以下の規約を設ける。**

- **アニメーション実行中（ウィンドウのアニメーションの一覧が空でない、§2.14「フレームの時計」）、またはディスパッチ待ちの非同期イベントがある場合**: Vsync同期で次フレームまで待機する。待機中もOSメッセージは割り込めること。隠した窓と最小化した窓は例外で、アニメーションの一覧が空でなくてもフレームを回さない（下の「隠した窓と最小化した窓のフレーム」）。Windowsは UI スレッドで `DwmFlush` のような同期ブロックをしない。`IDXGISwapChain2::GetFrameLatencyWaitableObject` のハンドルとメッセージキューを `MsgWaitForMultipleObjectsEx` で多重待機し、メッセージ到着か GPU フレーム準備完了の早い方で起こす。macOSは `CADisplayLink`（下記）。Linuxはwgpu-nativeのSurface present待機に準ずる。
- **完全アイドル時**: OSイベントキューのブロッキング待機（`GetMessage`/`[NSApp run]`/SDL3のイベント待機API）へ移行する。
- **外部スレッドからの起床**: .NET の ThreadPool・非同期I/O完了・ワーカースレッドからUIスレッドを起こすため、OS固有の起床機構をプラットフォーム層（§6）の必須要件として定義する（契約は `IPlatformApp.Wake`、§6.0）。UI スレッドの `SynchronizationContext`（§2.12）の `Post` もこの起床機構を使う。

| プラットフォーム | 起床機構                                                |
| ---------------- | ------------------------------------------------------- |
| Windows          | メッセージ専用ウィンドウ（`HWND_MESSAGE`）への `PostMessage(WM_NULL)`。スレッドメッセージ（`PostThreadMessage`）はモーダルループ中に捨てられるので使わない |
| macOS            | `CFRunLoopWakeUp`                                       |
| Linux            | `eventfd`（SDL3のイベントキューへの投入と組み合わせる） |

**FrameScheduler抽象化**: 「Vsync待機」という表現は、実際にはdisplay refresh・compositor・swapchain・present mode・frame callbackが絡む非単一の概念であり、そのまま「frame clock」として扱うのは不正確である。プラットフォーム非依存の`IFrameScheduler`インターフェースとして抽象化し、各OSの実際の機構へのマッピングは実装詳細として隠蔽する。

```csharp
public interface IFrameScheduler
{
    void RequestFrame(Action callback);  // 次の描画タイミングでcallbackを1回呼ぶ
    void CancelFrame();
    void FramePresented() { }            // 今のコールバックの中で Present した（I1c、下の「Present しないフレーム」）。既定は何もしない: Present を数えない時計（タイマー、テストの物）の実装は書かなくてよい（PR #410 のレビュー）
}
```

保留できるコールバックは1つだけで、フレームの前に `RequestFrame` を再度呼ぶと置き換わる。コールバックは1回だけ走り、次のフレームが要るならその中で `RequestFrame` を呼ぶ。要求ごとに確保しないよう、デリゲートは一度だけ作って渡す。コールバックの例外は Platform の例外ハンドラに渡し、ループは続ける（§2.11.1）。フレームクロックは、要求がある間だけ動かす（アイドルの UI スレッドを起こす原因を作らない）。

**スケジューラの単位（行 PL1、Grill の 5 巡目でオーナーが決定、Issue #872）:** 契約はウィンドウごと（`IPlatformWindow.FrameScheduler`、§6.0）で、Windows の実装はループごとに 1 つ（`Win32FrameScheduler`）である。macOS と Wayland の時計は窓（ビュー）にあるので、窓ごとの契約にそのまま載る。Windows の時計（下の S7 のスワップチェーンの待機オブジェクト）は、ホストがレンダラを作った所で渡し、窓の核と `XylemUI.Desktop` は見ない。2 つ目の窓の予約（1 つのループが窓ごとの時計を待つ形）は §6.0.1「フレームの段」に書く（行 MW1。時計は窓ごとで、PR #921 でオーナーが決定）。

**フレームの時刻（I1b の Grill でオーナーが決定、Issue #392）:** ウィンドウのフレームは、コールバックの始めに `TimeProvider`（§12.2）から時刻を 1 回読み、そのフレームの時刻として持つ。そのフレームの中で時間で動くもの（I1b のタッチの慣性、§7「タッチとペン」）は、この時刻で位置を決める。同じフレームの中では、どれも同じ時刻を見る。今は Core の内部の値で、公開しない。アニメーションの API（行 D7）は、この時刻を使う
  - Flutter の Ticker は、フレームの時刻（`SchedulerBinding.currentFrameTimeStamp`）から始めの時刻を引いた経過時間で進む（`scheduler/ticker.dart` 205・272〜278 行目）
  - GPUI の慣性は、次のフレームで `Instant::now()` を読んで進む（`gpui/src/window.rs` 5919〜5927 行目、`gpui/src/gestures.rs` 968〜978 行目）
  - Avalonia の慣性は、ディスパッチャに投げた処理の中で `Stopwatch` を読んで進む（`Input/GestureRecognizers/ScrollGestureRecognizer.cs` 284〜311 行目）

| プラットフォーム       | マッピング先                                                                                                                                             |
| ---------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Windows                | DXGI待機可能スワップチェーンのフレームレイテンシオブジェクトを `MsgWaitForMultipleObjectsEx` でメッセージと多重待機。`DwmFlush` は UI スレッドで使わない |
| macOS                  | `CADisplayLink`（メインスレッドRunLoop上で安全、下記参照）                                                                                               |
| Wayland                | `wl_surface`のframe callback                                                                                                                             |
| X11/wgpu-native(Linux) | wgpuのSurface present待機に準ずる                                                                                                                        |

**S3（C# 版で検証済み、Issue #10）:** `MsgWaitForMultipleObjectsEx` でメッセージと waitable `HANDLE` を多重待機し、フレームのコールバックと投函されたメッセージの両方が進んだ。フレームの要求がないときはハンドルなしで待ち、300 ms のアイドル中にループの反復は1回（ポーリングなし）、UI スレッドの CPU 時間は計測の分解能（スケジューラのティック、約 15.6 ms）未満だった。他スレッドからの起床は 0.36〜0.39 ms で UI スレッドを起こした。定常状態のフレームでループとスケジューラは確保しない。S3 では DXGI の `GetFrameLatencyWaitableObject` の代わりに高分解能の waitable timer（60 Hz）を待機ハンドルにした。待ち方は同じで、S7 で差し替える。UI スレッドで `DwmFlush` は使わない。

**S7（C# 版で検証済み、Issue #34）:** スワップチェーン（flip モデル、`FRAME_LATENCY_WAITABLE_OBJECT`、最大レイテンシ 1）の待機オブジェクトを `Win32MessageLoop.SetFrameClock` でフレームクロックにすると、ループはフレームを要求している間だけそれをメッセージと多重待機し、フレームの間隔はディスプレイの更新（60 Hz で中央値 16.66 ms）に揃った。要求していない間は待たないので、Present もしない。スワップチェーンができる前（と、スワップチェーンを持たないウィンドウ）は、S3 の waitable timer が残る。

**Present しないフレーム（S7 のレビューで決定、I1c の Grill で改めた、Issue #400）:** 待機オブジェクトはセマフォのように数える。待つと 1 つ減り、Present で 1 つ戻る。フレームのコールバックが Present せずに戻ると（何も変わっていない、窓を隠しているか最小化している（下の「隠した窓と最小化した窓のフレーム」）、エラー）、待機オブジェクトは鳴らないままになる。そこで、`WindowFrames` は Present したら、同じコールバックの中で `IFrameScheduler.FramePresented` を呼ぶ。Windows のスケジューラは、最後のコールバックが Present したかを状態として持つ。Present しなかったら、次のフレームがいつ、どこから頼まれても（そのコールバックの中でも、後のマウスのホバーの変化や Effect が付けた印からでも）、待機オブジェクトの代わりに S3 の高分解能の waitable timer（16 ms）を待つ。待機オブジェクトは、Present しなかったコールバックの後は、次のフレームがいつ頼まれても鳴らないためである。Present したコールバックで、待機オブジェクトに戻す。待機オブジェクトを待つときの 50 ms（60 Hz の 3 フレーム）のタイムアウトは残し、Present したのに鳴らない場合もループを止めない。普段の間隔（16.7 ms）は変わらない
  - I1c で改めた理由: 指をタッチパッドに置いて止めている間は描くものがなく Present しないが、DirectManipulation の `Update` は 1 フレームごとに要る（§7「タッチとペン」の I1c）。50 ms のタイムアウトのままでは、指が動き出した最初の量が最大 50 ms 遅れる。Flutter は 14 ms のタイマーで、GPUI と Chromium は vsync ごとに `Update` を呼ぶ
  - S7 は、Present したかをレンダラから Platform に知らせる形を、「レンダラと Platform の間に新しい連絡が要る」として却下した。それは作りの手間で、遅れの元を残す理由にならないので、採り直した
  - 知らせは Core（`WindowFrames`）から出し、`IRenderTarget.Present` は何も返さない。隠れていて出さなかった Present（`DXGI_STATUS_OCCLUDED`）も出したと数える。`Present` が状態（出した・隠れていた・失った）を返す形は、行 R2 で描くことと出すことを分けるときに入れる（D3 の Grill、Issue #441）
  - 却下した案は、「割り当てたフレームは必ず Present する」と契約に書くだけにする（守らないと黙って描画が止まる）、DirectManipulation の接触の間だけタイマーに切り替える（ほかの、頼んだのに描かなかったフレームに、同じ遅れが残る）、別のスレッドで vblank を待って UI スレッドに知らせる（`IDXGIOutput::WaitForVBlank`。スレッドが 1 つ増え、描かないフレームを表示に揃えても得るものが無い）

**待たずに出した Present（R3 で測定、R3 の Grill でオーナーが決定、Issue #675）:** 待機オブジェクトを待たずに Present するフレームがある。同期のリサイズの経路（§2.11.1）の `RunFrame` と、50 ms のタイムアウトで回したフレームである。上の数え方では、待たずに Present すると合図が 1 つ余る。次に待機オブジェクトを待つと、余った合図ですぐに戻るので、そのフレームは前のフレームがまだ表示を待っている間に Present され、以後のフレームはずっと 1 つ先に Present される。表示までが 1 リフレッシュ長いままになる。E2E の `frames --tree` は、作るときの同期のリサイズの経路で 1 回待たずに Present していて、Present から表示まで 32.6〜32.7 ms だった。測り始める前に 1 回余計に待つと 16.0〜16.1 ms になり、直に Present する `frames`（16.5 ms）と並んだ（2 回ずつ、`docs/benchmarks/r3-latency.md`）。実際のアプリも、最初の表示とリサイズで同じ経路を通る。

- Windows のスケジューラは、Present した数（`FramePresented`）から、待機オブジェクトを待って鳴った数を引いた余りを数える。待機オブジェクトが鳴ったとき、余りが 0 以上になるなら（待たずに出した Present の分の合図なら）、フレームを回さずに待ち直す。その表示の時には、待たずに出した Present のフレームが表示を待っているので、画面からフレームが抜けることはない
  - 直しの PR（Issue #679）で改めた: 設計の PR では「待つ前に、余りの数だけタイムアウト 0 で待ち、鳴っていなければ余りを 0 に戻す」とした。余った合図は、待たずに出したフレームが表示を終えた時（次の vblank）に来るので、それより前に待つと鳴っておらず、余りを捨ててずれが残る。設計の PR の実験では、余計に待ったのがリサイズの Present のずっと後だったので効いた
- 待機オブジェクトが溜める合図には上限がある。測る機械では、待たずに 40 回以上 Present しても、溜まった合図は 40 だった（PR #680 のレビューの確かめ）。リサイズのドラッグは `WM_SIZE` ごとに待たずに Present するので、0.7 秒を超えるドラッグでは、数えた余りが溜まった合図より多くなる。そのまま待ち直すと、溜まった合図を使い切った後は、本物の合図まで待ち直してフレームが出ず、50 ms のタイムアウトで回したフレームの Present をまた余りに数えて、その合図も待ち直す。`frames --tree --resizes 100`（同期のリサイズの経路で 100 回 Present してから測る）では、600 フレームすべてがタイムアウトで回り、フレームの間隔が 62.8 ms（約 16 fps）のまま戻らなかった。そこで、合図を待ち直した直後の待ちがタイムアウトしたら、数えた余りが溜まった合図より多かったとして余りを 0 に戻し、そのタイムアウトで回したフレームの Present は余りに数えない（出ているのはそのフレームだけで、その合図はそのフレームの本物の合図である）。同じ場面で、10 回ともタイムアウトは 1 回だけで、表示までは中央値 16.1 ms、フレームの間隔は 1 リフレッシュに戻った（`docs/benchmarks/r3-latency.md`）
  - この守りの副作用（PR #680 の再レビュー）: 余りが正しいのに、待ち直した直後の 50 ms に表示の側の止まりが重なると、守りは数え過ぎと読んで余りを 0 に戻し、そのタイムアウトのフレームの Present も数えない。すると、飛んでいる 2 つのフレームの合図が後から来るのに余りが 0 なので、以後のフレームは 1 つ先に Present され、表示まで 1 リフレッシュ長い形に戻る。次に守りか待たずに出す Present が数え直すまで続く。起きたかは、報告の `signals_owed` と `frame_clock_timeouts` で見分けられる。止まりの回で待ち直しの数がタイムアウトの数より少ないなら、この形が起きている。#680 の測定の止まりの回は、どれも待ち直しがタイムアウトの数と同じか 1 多かった
- 試して退けた形（直しの PR、Issue #679）: 待機オブジェクトが鳴ったとき、フレーム統計（最後に Present した番号と最後に表示された番号の差）で表示を待つ Present があれば待ち直す形は、鳴った時点で統計が直前の表示をまだ数えていないことがあり、普段の状態でも 1 と読めて、1 回の実行の全体で「待ち直し → 50 ms のタイムアウト」を繰り返した。Present した直後に、すぐ取れる合図をすべて取る形は、余った合図がまだ来ていないので何も取らず（木の経路は 32.7 ms のまま）、リサイズの後は後のフレームの合図まで取って 49.4 ms（3 リフレッシュ）になった
- タイマーを待ったフレーム（上の「Present しないフレーム」の後）は、前に待って減らした分を Present で戻すので、余りにならない。数え方は、待った数と Present した数の差だけで決まる
- 同期のリサイズの経路は、今までどおりすぐに Present する
- 却下した案は、待たずに出す Present の前にも必ず待機オブジェクトを待つ（同期のリサイズの描画が最大 1 リフレッシュ遅れる）、待機オブジェクトをやめて GPUI のように `Present(0, 0)` で出す（GPUI 0.2.2 は `src/platform/windows/directx_renderer.rs` 204〜205 行目で `Present(0, 0)` を呼び、待機オブジェクトを使わない。MPO で 1 リフレッシュという今の結果を捨て、フレームの時計を作り直すことになる）
- 回の途中から表示まで 1 リフレッシュ長いままになる件（R3 の (4)。`external` の XylemUI のアプリで 14 回のうち 1 回、入力から表示までのアニメーション中で 6 回のうち 1 回）は、タイムアウトで回したフレームの Present で説明できるかもしれない。直しの PR で、タイムアウトで回したフレームの数と待たずに出した Present の数を報告に足して確かめる
  - 直しの PR で確かめたこと（Issue #679）: `frames` と `frames --tree` の 46 回のうち 4 回で、フレームの間隔が 340〜506 ms 空き、タイムアウトで回したフレームが 1〜10 回あった。どの回も、待ち直した数がタイムアウトの数と同じか 1 多く（木の場面は作るときの 1 回が足される）、表示までの中央値は 16.0〜16.5 ms に戻った。直す前なら、その回は以後ずっと 1 リフレッシュ以上長かったはずである。止まりそのものの理由は分かっていない（main のビルドでは 40 回で 0 回、直したビルドでも交互に流した 20 回では 0 回）

**遅く描き始めるフレーム（R3 の Grill でオーナーが決定、スパイク #687、Issue #690）:** 待機オブジェクトは、前のフレームが表示された直後（測る機械では vblank から 0.1 ms 以内）に鳴る。鳴ってすぐ描くと、Present から次の vblank まで約 1 リフレッシュ待つ。その間に来たキーは、さらに次のフレームまで描かれない。アニメーション中のキーから表示までが 26.3〜27.1 ms になっていたのは、このためである（§11.3「Input-to-photon の目標」）。そこで Windows のスケジューラは、待機オブジェクトが鳴った後、次のリフレッシュより余裕の分だけ前まで待ってから、フレームのコールバックを呼ぶ。待つ間もメッセージを処理するので、待つ間に来たキーはそのフレームに入る。

- **次のリフレッシュの時刻:** スワップチェーンのフレーム統計（`IDXGISwapChain::GetFrameStatistics` の `SyncQPCTime` と `SyncRefreshCount`）から求める。最後に表示されたリフレッシュの時刻に、周期の整数倍を足して、今より後の最初のものを次のリフレッシュとする。周期は、30 回以上離れた 2 つのリフレッシュの時刻の差を、番号の差で割って求める。求めるまでは、ウィンドウのモニタのリフレッシュレートから決める
  - 番号は戻ることがある。測る機械では、描き始めた直後に読んだ番号（54,694,592）が、MPO に移った後の番号（54,609,187 前後）より大きかった。番号が戻ったときと、求めた周期が 4〜50 ms の外のときは、基準を取り直す。これを入れる前のスパイクでは周期を一度も求められず、既定の 60 Hz のまま動いていた。入れた後は、1 回の起動で基準を 2 回取り、周期は 16.6662 ms と求まった（#687 の Result）
  - DWM の `DwmGetCompositionTimingInfo` は使わない。主ディスプレイの時刻を返すので、測る機械では 59 Hz の仮想モニタの時刻になり、60 Hz のパネルの上のウィンドウとは合わなかった。スパイクで使うと、取りこぼしが 590 フレームで 87〜276 回に増えた
  - 鳴った時刻から 1 周期を数える形も退けた。鳴る時刻のずれが描き始めに乗り、余裕 4 ms でも取りこぼしが 590 フレームで 0〜16 回（最大 2.7 %）出た
- **余裕:** 4 ms で固定する。この場面の描く時間（CPU 0.2 ms、GPU 0.1 ms）に、DWM とドライバの分を足した値である。2 ms では入力から表示の p95 が 43.1 ms に悪化した。6 ms では中央値が 15.8 ms で、4 ms（14.4 ms）より長かった（#687 の Result）
- **待ち方:** 高分解能の waitable timer（S3 と同じ種類）に待つ時間を入れ、待機オブジェクトの代わりにそれを `MsgWaitForMultipleObjectsEx` で待つ。待つ時間が 0.5 ms 以下なら待たずに描く。タイマーが鳴ったら、待機オブジェクトを待たずにフレームを回す（合図はもう受け取っている）。「待たずに出した Present」の数え方は変えない。待つ間に、コールバックの外で Present があったら（`WM_SIZE` の同期のリサイズの経路、OS のループの中のウィンドウのタイマー）、待ちをやめる。受け取った合図はその Present が使い、保留のフレームは待機オブジェクトを待ち直す（PR #695 のレビュー）
- **待たない場合:** 次のどれかに当たるフレームは、鳴ったらすぐに描く
  - 前のフレームのコールバックが、余裕の半分（2 ms）より長かった。測るのは `Present` を含むコールバック全体の時間で、スケジューラが `RunFrame` の前後で `Stopwatch` を読む。GPU が重いと、UI スレッドが `Present` の中で止まり（下の「GPU が重いときの Present」、S8b では 66.6 ms）、コールバックが長くなる。待つと描く時間がさらに減るので、待たない。描くのと出すのを分ける行 R2 で、この判定を GPU の時間で決め直す
  - 待機オブジェクトがタイムアウトした（50 ms）、タイマーを待った（「Present しないフレーム」の後）、同期のリサイズの経路のフレーム
  - フレーム統計を読めない（スワップチェーンができる前、`GetFrameStatistics` が失敗した、時刻が 0）
  - フレームが 1 つも保留されておらず、コールバックの外で頼まれた（静止の画面のキー。下の「静止の画面」、Issue #694）
  - 最後に表示されたリフレッシュから今までが 1 秒（60 Hz で 60 周期）を超えている。次のリフレッシュは、最後に表示されたリフレッシュに周期の整数倍を足して求めるので、周期の誤差は、その間の周期の数だけ積もる。求めた周期 16.6662 ms が実際と 0.0005 ms 違うなら、10 秒で 0.3 ms、1 分で 1.8 ms、10 分で 18 ms ずれ、描き始めが vblank の直前や直後になる。静止の画面では、最後の Present から次のキーまで何分も空くことがある。すぐ描けば、表示される vblank は今の形と同じなので、損はない。モニタのリフレッシュレートが変わったとき（別のモニタへ移した、省電力で 60 Hz から 30 Hz にした）も、この古さの判定と、周期が 4〜50 ms の外なら基準を取り直す判定で拾う（PR #691 のレビュー）
- **静止の画面:** 設計の PR では、キーで頼まれたフレームにも使うとした。キーが来た時には待機オブジェクトがもう鳴っているので、次のリフレッシュの 4 ms 前まで待ってから描く。Present してから表示される vblank は、すぐ描いた場合と同じなので、中央値はほぼ変わらないと見込む。待つ間に来た入力は、同じフレームに入る。静止のキーのフレームは、測った回ではどれも合成（`Composed: Flip`）で出ていた（Issue #683）。合成では DWM が vblank より前に自分の合成を始めるので、vblank の 4 ms 前の Present は次の合成に間に合わず、1 リフレッシュ遅れるかもしれない。実装の PR で、静止の中央値と p95 が待たない形より悪くならないことを確かめる。悪くなるなら、静止の画面のキーのフレームは待たない（PR #691 のレビュー）
  - 実装の PR で確かめたこと（Issue #694）: 静止のキーのフレームを遅く描き始めると、中央値が 17.8・14.0・16.6 ms で、待たない形（14.9・13.2・14.8 ms）より長かった。そこで、静止の画面のキーのフレームは待たない。スケジューラは、フレームが 1 つも保留されておらず、コールバックの外で頼まれたフレームを、鳴ったらすぐに描く。アニメーションは各フレームのコールバックの中で次のフレームを頼むので、遅く描き始める。この形で、静止の中央値は 14.3〜14.6 ms になり、待たない形（14.3〜14.8 ms）と同じだった（`docs/benchmarks/r3-late-start.md`）
- **結果（スパイク #687、60 Hz、余裕 4 ms）:** `frames 600` で Present から表示までが 16.5 ms から 3.65〜3.66 ms に縮み、取りこぼしは 4 回で 0 回だった。統計から周期を求める前の版では、4 回 2,356 フレームで 2 回（0.085 %）だった。`--resizes 100` でも取りこぼしとタイムアウトは 0 回だった。アニメーション中のキーから表示までは、3 回の中央値が 26.5〜26.8 ms から 13.8〜14.6 ms に、p95 は 33.6〜34.4 ms から 20.9〜21.4 ms になった。表示の形は、どの回も MPO（Independent Flip）だった
- 実装の結果（Issue #694、`docs/benchmarks/r3-late-start.md`）: アニメーション中のキーから表示までは、3 回の中央値が 14.2〜14.3 ms、p95 が 21.3〜21.4 ms になった。`frames 600` の取りこぼしは、最後の版の 4 回で 0 回、それまでの版を合わせて 0.096 % で、遅く描き始めない形（0 回）より多い。取りこぼした回は、待ちのタイマーが狙いより最大 3.95 ms 遅れて起きた回と重なっていた
- 取りこぼしの原因（スパイク #698）: 交互に 20 回ずつ流した 11,780 フレームで、遅く描き始める形は 10 回取りこぼした。5 回は待ちのタイマーが 3.45〜5.52 ms 遅れて起きたもの、4 回はタイマーが時刻どおりで Present も vblank の 2.78〜3.86 ms 前に終えたのに表示が 1 リフレッシュ遅れたもの（DWM かドライバの側と考える）、1 回はタイマーが 2.47 ms 遅れたものだった。前のフレームのコールバックは、どれも 0.09〜0.78 ms だった。`main` のビルドで同じく流すと、取りこぼしは 6 回（0.051 %）で、§11.3 の 0.1 % を下回った
- 直前のフレームの描く時間から余裕を決める形は、試さない（R3 の Grill でオーナーが決定、Issue #698）。取りこぼしの原因は描く時間ではない。比べた 4 つのうち、わざと遅く描き始めるものは無く、描く時間を測って使うのは Chromium だけで、直近 60 フレームの 90 パーセンタイルを、描き始めを遅らせるのではなく締め切りの計算に使う（`cc/metrics/compositor_timing_history.cc`、`cc/scheduler/scheduler.cc`）。描く時間が余裕に近い重い場面は、「コールバックが 2 ms より長ければ待たない」で守り、行 R2 で GPU の時間を測るときに判定を決め直す
- タイマーの遅れへの手当て（UI スレッドの優先度を上げる、待ちの終わりをスピンで待つ）は、入れない（同じ Grill）。優先度を上げた測定では取りこぼしがばらつきの中で変わらず（PR #695）、スピンは CPU を使い続ける。Chromium は vsync を待つスレッドを `ABOVE_NORMAL` にするが、GPUI・Flutter・Avalonia は優先度を変えず、4 つのどれもスピンで待たない固定の 4 ms で目標に届いたので、先に固定の形を出す
- macOS（行 P06）と Linux のフレームの時計も、同じ考え方（次の表示の時刻から余裕だけ前に描き始める）で作る。`CADisplayLink` は次の表示の時刻（`targetTimestamp`）を渡すので、統計から求める手間は要らない

**GPU が重いときの Present（S8b で測定、Grill でオーナーが決定）:** GPU 律速のフレームでは、UI スレッドが `Present` の中で止まる。NativeAOT・ハードウェアでウィンドウ全体を半透明で 20,000 回塗り、GPU が 1 フレームに約 67 ms かかる状態にすると、待機オブジェクトはすぐ鳴り（50 ms のタイムアウトは関係しない）、`Present` が 66.6 ms（中央値）戻らず、その間メッセージを処理しなかった。上の「待機中も OS メッセージは割り込めること」に反する。バッファを 3 つにしても 57 ms 止まった。前のフレームの GPU 完了を待ってから `Present` すると `Present` は 0.1 ms になったが、イベントクエリを回して待つ素朴な実装では、GPU 律速のフレーム間隔が 67 ms から 77〜83 ms に延びた（`Flush` を足しても同じ）。通常の負荷（1,000 矩形）では `Present` は 0.05 ms で、間隔は 16.67 ms のまま。Flutter（raster スレッド）・Avalonia と WPF（レンダースレッド）・Chromium（GPU プロセス）は UI スレッドの外で Present するので UI スレッドは GPU を待たず、GPUI は描画もメインスレッドで行う（macOS では `nextDrawable` の待ちがメインスレッドに出る）。決定: 1 スレッドの今の設計のまま、`ID3D11Fence`（Windows 10 1703 以降）のイベントを `MsgWaitForMultipleObjectsEx` の多重待機に加え、前のフレームの GPU 完了までメッセージを処理しながら待ってから `Present` する。フレームの契約（描画と Present の間で待てるように分ける）、フェンスのないデバイスでの扱い、GPU 律速の間隔を落とさない形は行 R2 で、設計 PR から決める。描画スレッドを分ける案（Flutter / Avalonia の方式）は、DisplayList の受け渡し・アトラスの所有・同期リサイズ描画（§2.11.1）が変わるので採らなかった。測定は `samples/HelloWindow --auto --heavy 20000`（M1a で `benchmarks/XylemUI.E2E frames-heavy 20000` に移した。同じ場面で GPU 66 ms、Present 66 ms、`docs/benchmarks/m1-baseline.md`）。

**隠した窓と最小化した窓のフレーム（IM1 の Grill の Q44・Q45、Issue #765。行 IM1 の 3b で実装した、Issue #780）:** 隠した窓と最小化した窓は、フレームを回さない。アニメーションの一覧を進めず、layout も描画も Present もしない。フレームを頼まないので、ループがこの窓のためにフレームの時計を待つこともない。繰り返し続けるアニメーションの画像（§5.0.4）には終わりが無いので、止めなければ、見えない窓のフレームが、窓を閉じるまで回り続ける。ほかの窓に覆われて見えない窓は止めない。Windows は、窓がほかの窓に完全に覆われたことを知らせない（GPUI の `crates/gpui_windows/src/window.rs` 257〜259 行目のコメント）。

- **比べたもの（Flutter 3.47.8、GPUI（zed v1.25.3）、Avalonia 12.1.4）:**
  - Flutter は、アプリのライフサイクルの状態が `hidden`・`paused`・`detached` の間、フレームを止める（`packages/flutter/lib/src/scheduler/binding.dart` 414〜428 行目）。Windows では、見えている窓が 1 つも無いときに `hidden` になる（`engine/src/flutter/shell/platform/windows/windows_lifecycle_manager.cc` 208〜216 行目）。窓が見えているかは、`WM_SHOWWINDOW`、`WM_SIZE` の `SIZE_MINIMIZED`・`SIZE_RESTORED`・`SIZE_MAXIMIZED`、`WM_DESTROY` で数える（同 255〜297 行目）。状態の変更は、メッセージループの次の回に回す（同 218〜254 行目）
  - GPUI は、窓ごとに、フレームを止めることと、窓が見えているかを知らせることを、別々に行う
    - フレーム: フレームは `WM_PAINT` で回る。vsync のスレッドが、リフレッシュのたびにすべての窓を `RedrawWindow`（`RDW_INVALIDATE`）で無効にし（`crates/gpui_windows/src/platform.rs` 479〜493 行目）、`WM_PAINT` がフレームのコールバックを呼ぶ（`crates/gpui_windows/src/events.rs` 316〜318 行目と 1321〜1365 行目）。最小化した窓は、`WM_SIZE` の `SIZE_MINIMIZED` でコールバックを外し、次の `WM_SIZE` で戻す（同 223〜254 行目）。隠した窓からはコールバックを外さない。隠した窓は、表示されるまで `WM_PAINT` を処理しないことがある、とコメントに書いている（`platform.rs` 487 行目）
    - 可視性の知らせ: 窓が見えているかを、今の状態 `IsWindowVisible(hwnd) && !IsIconic(hwnd)` で読む（`crates/gpui_windows/src/window.rs` 257〜268 行目）。読むのは `WM_SHOWWINDOW`（`events.rs` 159 行目と 1260〜1270 行目）と `WM_SIZE`（同 226 行目）である。知らせは executor に回し、届いた時の状態を読んで、変わったときだけ渡す（同 1272〜1294 行目）。渡す先は、アプリが登録した観察者とプロファイラの記録である（`crates/gpui/src/window.rs` 2266〜2281 行目）。フレームを回すかどうかの条件には使わない。一度も表示していない窓は、作った時から `Hidden` で（同 1647 行目）、窓を開く関数がそのまま 1 回描く（`crates/gpui/src/app.rs` 1516〜1521 行目）
  - Avalonia は、窓ごとに、最小化（`src/Avalonia.Controls/Window.cs` 687〜694 行目）と `Hide()`（`src/Avalonia.Controls/WindowBase.cs` 150〜158 行目）でその窓のレンダラを止め（`src/Avalonia.Base/Media/MediaContext.cs` 176〜182 行目）、元に戻したときと `Show()`（`WindowBase.cs` 163〜181 行目）で動かす。最小化は `WM_SIZE` の `SIZE_MINIMIZED` で知る（`src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 727 行目）
- **単位と置き場所:** 窓ごとに止める（GPUI・Avalonia と同じ）。状態は `WindowFrames`（Core）が持ち、`SetVisible(bool)` で受け取る。初めは「見えている」である。OS の知らせは Platform が読んで渡す
- **止まる条件と戻る条件（Windows）:** 次の 2 つのどちらかが成り立つ間、止める。2 つとも成り立たなくなったら戻る
  - 隠した: `WM_WINDOWPOSCHANGED`（0x0047）の `lParam` が指す `WINDOWPOS` の `flags` に、`SWP_HIDEWINDOW`（0x0080）があれば立て、`SWP_SHOWWINDOW`（0x0040）があれば下ろす
  - 最小化している: 同じメッセージの中で読んだ `IsIconic(hwnd)` の値
  - 最小化したまま表示した窓は、最小化が続くので止まったままである。窓を壊すと、状態は `WindowFrames` と一緒に終わる（窓の核 `WindowCore` は、窓が閉じたら木の `FrameNeeded` を外し、`CancelFrame` を呼ぶ。§6.0。行 PL1 の前は `DesktopWindow` が `Closed` で行っていた）
- **一度も表示していない窓:** フレームを回す。隠したことは知らせで読むので、知らせが来るまでは「見えている」である。テストとベンチマークの窓は、表示しないまま描く（表示するのは `XylemApp.Run` だけ）。Flutter の runner も、最初のフレームを描いてから窓を表示する（`packages/flutter_tools/templates/app/windows.tmpl/runner/flutter_window.cpp` 30〜37 行目）
- **読む時（メッセージの順序）:** `WM_WINDOWPOSCHANGED` を `DefWindowProc` に渡す前に読み、`WindowFrames` に渡す。`DefWindowProc` は、このメッセージの中から `WM_SIZE` を送る。元に戻すときは、先に「見えている」になっているので、`WM_SIZE` の同期の描画（§2.11.1）がそのまま走る。最小化のときは先に止まり、後から来る `WM_SIZE`（`SIZE_MINIMIZED`）は元から描かない。`WM_WINDOWPOSCHANGED` の中で `IsIconic` が新しい状態を返すことは、3b の本物の窓のテストで確かめる
- **止まっている間の、フレームを動かす呼び出し:** `WindowFrames` の入口は 3 つで、どれもスケジューラに頼まず、Present しない
  - `RequestFrame`（木の `FrameNeeded`、ジェスチャ・慣性・ドラッグのスクロールの続き、タッチパッドの `GestureFrameNeeded`、`WindowInput` のドラッグ）: フレームが要ることだけを覚える
  - `RunFrame`（止まる前にスケジューラに保留されていたコールバック、`DoDragDrop` の間に窓のタイマーが回すフレーム（§2.11.1））: 始めで戻り、フレームが要ることを覚える。フレームの時刻も読まない。Present せずに戻るので、スケジューラから見ると上の「Present しないフレーム」と同じである
  - `Resize`（`WM_SIZE` の同期の描画。隠した窓の大きさを変えたときに来る）: 大きさと倍率を木とポップアップに渡し、フレームが要ることを覚えて戻る。`RunFrame` は呼ばず、リサイズ中の印も立てない。この印は `RunFrame` が下ろすので、立てると残り、戻った後の `RequestFrame` が頼まなくなる
  - スケジューラの `CancelFrame`（窓の核 `WindowCore` が、作るときと閉じるときに呼ぶ。§6.0。行 PL1 の前は `DesktopWindow` と `HeadlessApp` がそれぞれ呼んでいた）は変えない。覚えた「フレームが要る」は消さない
- **戻ったとき:** フレームが要ると覚えていれば、`RequestFrame` を 1 回呼ぶ。覚えていなければ頼まない。最小化から戻すときは、`WM_SIZE` の同期の描画が先に走る。頼んだフレームは保留のまま残り、後で回って、変わったものが無ければ Present せずに戻る。フレームが保留の間に `WM_SIZE` が来たときの、今の動きと同じである
- **Platform と Desktop:** `Win32Window` は、活性化（`IsActive` と `ActivationChanged`）と同じ形で、今の値と、変わったときの知らせを持つ。窓の核（`WindowCore`、§6.0）は、`WindowFrames` を作ったら今の値（`IPlatformWindow.IsShowing`）を渡し、ホストが知らせをつなぐ（行 PL1 の前は `DesktopWindow` が両方を行っていた）。行 TH1 の前は、表示する窓を `WindowFrames` を作る前に表示していたので、その時の知らせは受け取れなかった。今は知らせをつないでから最初のフレームの後に表示する（§6.0「作る順」。Issue #907）が、一度も表示していない窓は「見えている」なので、表示しても知らせは来ない
- **止まっている間に起きること:**
  - アクセシビリティの木は、最後のフレームのままである（木の更新は `RunFrame` の中で行う）
  - 遷移と、外から動かすアニメーションは進まない。戻った最初のフレームが、今の時刻で一覧を進める。時間の過ぎた遷移は、そのフレームで終わりの値になる（§2.14「フレームの時計」）。慣性のスクロールも時刻で位置を決めるので、過ぎた時間の分だけ進む
  - アニメーションの画像は進まない（§5.0.4「止めるとき」）
  - タイマー、ワーカーからの結果、Effect は動く。それらが付けた印は、フレームが要ることを覚えるだけである
  - ポップアップは窓の中に描くので、一緒に止まる
- **比べたものと違う所:**
  - 単位: Flutter はアプリの単位で止めるので、見えている窓が 1 つでもあれば、隠した窓のフレームも回る。ここは窓ごとに止める
  - 止める仕組み: GPUI がフレームのコールバックを外すのは、最小化した窓だけである。隠した窓のコールバックは外さない。フレームを運ぶ `WM_PAINT` を、隠した窓は表示されるまで処理しないことがある、とコメントに書いているだけである。ここのフレームは、`WM_PAINT` でなく、メッセージループが待つスワップチェーンの待機オブジェクト（上の S7）で回り、表示していない窓でも回る（テストとベンチマークの窓は、表示しないまま描いている）ので、隠した窓も、最小化した窓と同じ所で止める（Avalonia と同じ）。隠した窓も、何も表示しない
  - 読むメッセージ: Flutter と GPUI は `WM_SHOWWINDOW` と `WM_SIZE` で読み、Avalonia は最小化を `WM_SIZE` で読む。ここは `WM_WINDOWPOSCHANGED` で読む。`WM_SHOWWINDOW` は、`SW_SHOWNORMAL` で表示するときと、最大化か最小化の指定で作った窓には送られない（Microsoft の `WM_SHOWWINDOW` の説明）。`WM_WINDOWPOSCHANGED` は、隠す・表示する・最小化する・元に戻すのどれでも来るので、1 か所で読める（The Old New Thing、2008-01-15）
  - 反映する時: Flutter は状態の変更を、GPUI は可視性の知らせを、メッセージループの次の回に回す。ここは、メッセージの中で反映する。元に戻すときの `WM_SIZE` の同期の描画が、同じメッセージの中で来るためである。次の回に回すと、その描画が「止まっている」のまま来て、描かれない
  - 状態の使い道: GPUI の今の状態（`IsWindowVisible && !IsIconic`）は知らせに使うだけなので、一度も表示していない窓が `Hidden` でも描ける。ここは、読んだ状態でフレームを止めるので、今の状態で決めると、表示していない窓が描けなくなる（この項の終わりの、却下した案）
- **テスト（§12.1 の層）:**
  - 層 2（`XylemUI.Core.Tests`）: 偽のスケジューラで、止まっている間の `RequestFrame`・`RunFrame`・`Resize` がスケジューラに頼まず Present しないこと、戻ったときに 1 回だけ頼むこと、覚えていなければ頼まないこと、止まっている間の `Resize` の大きさで戻った後のフレームが layout すること
  - 層 5（`XylemUI.Desktop.Tests`）: `HeadlessApp.SetVisible(bool)`（§12.4）で、隠した窓の遷移が進まず `PumpAndSettle` が落ち着くこと、戻した最初のフレームで時間の過ぎた遷移が終わりの値になること。本物の窓のつなぎ（行 PL1 の後は Windows のホスト、§6.0）は、WARP の窓（1 つ開く）を最小化している間 Present の数が増えず、戻すと増えることで確かめる
  - 本物の窓（`XylemUI.Platform.Windows.Tests`、窓が 1 つ開く）: 隠す・表示する・最小化する・元に戻すのそれぞれで知らせが来ること、`WM_WINDOWPOSCHANGED` の中の `IsIconic` の値、表示していない窓が「見えている」のままであること
- **ほかの OS:** 行 P04（Linux）と行 P06（macOS）で、それぞれの OS の知らせを `WindowFrames.SetVisible` につなぐ
- 却下した案は、今の状態（`IsWindowVisible(hwnd) && !IsIconic(hwnd)`）で決める（GPUI の可視性の知らせの形。GPUI はこの状態を知らせに使うだけで、フレームは止めない。フレームを止める条件にすると、一度も表示していない窓が 1 フレームも描けず、テストとベンチマークの窓が描けなくなる。GPUI と同じに `WM_SHOWWINDOW` と `WM_SIZE` で読み、次の回に反映しても、`WM_SHOWWINDOW` は送られない場合があり、元に戻すときの `WM_SIZE` の同期の描画は反映より先に来る）、`WM_SHOWWINDOW` で読む（Flutter と GPUI の形。上のとおり、送られない場合がある）、見えない窓のアニメーションの画像だけを止める（遷移やキャレットのフレームが残る）である（`docs/design-decisions.md`「画像とアイコン」）

**macOS の frame clock:** macOS 14以降は`CADisplayLink`（`NSView.displayLink(target:selector:)`、メインスレッドのRunLoop上で発火）を優先する。target は Obj-C ランタイムで動的に作るクラスに `[UnmanagedCallersOnly]` のメソッドを `class_addMethod` で登録して実現する。**`CVDisplayLink`はバックグラウンドスレッドからコールバックするため直接は使わない。** macOS 13以前への後方互換が必要な場合は`CVDisplayLink`を使う。.NET ではバックグラウンドスレッドからマネージドコードを呼ぶこと自体は安全だが、Core は UI スレッドアフィン（§2.12）なので、コールバック内では Core に触れず、`dispatch_async(dispatch_get_main_queue(), ...)`または`CFRunLoopWakeUp`によってメインスレッドへ明示的にバウンスする。この経路は§10.5のP0スパイクの検証項目に含める。

### 2.11.1 OSモーダルループへの対策

**デスクトップOSには、フレームワークの自前イベントループをハイジャックしてブロックする「OS内部モーダルループ」が存在する。** 対策を用意しないと、ウィンドウのリサイズ・移動中に描画が完全に凍結し、操作を終えた瞬間に画面がワープするという、典型的な「作り込みが甘いGUI」の挙動が発生する。

- **Windows**: ウィンドウ端のドラッグリサイズ中や、タイトルバードラッグ移動中、OSは`WM_ENTERSIZEMOVE`〜`WM_EXITSIZEMOVE`の間、Win32内部のブロッキングループに入り、通常のメインループは一切回らない。
- **Windows の OLE の `DoDragDrop`**（行 DD1、§7「ドラッグ＆ドロップ」の「OS への持ち出し」）: 終わるまで戻らず、中で自分のメッセージループを回すので、フレームの時計は待たれない。間だけ窓のタイマー（`WM_TIMER`）で、待っているフレームを走らせる
- **macOS**: ライブリサイズ中、AppKitは`[NSWindow displayIfNeeded]`相当を同期的にコールバックとして呼び出し、通常の`nextEventMatchingMask`ループは停止する。

**採用: `WndProc`内で`WM_SIZE`を受け取った際（`WM_SIZING` では描画しない。下記）、メインループの再開を待たずその場でスワップチェーン再作成→（必要なら Materialization）→`RunLayoutPass`→`BuildDisplayList`→GPU Present までを直接呼び出す「同期リサイズ描画パス」をプラットフォーム層に設ける。** macOSは`NSView`の`drawRect:`/`viewWillDraw`コールバック内で同様に即座にフレームを完結させるパイプラインを保証する。この経路は§2.11の通常のEvent Loop Waiterとは別の、同期呼び出し専用の経路として扱う。順序は §2.10 と同じく invalidation → materialization → layout → paint とする。仮想化画面では Materialization を省略しない。

**D3D11スワップチェーン再作成の順序**: D3D11ではサイズ変更時に`IDXGISwapChain::ResizeBuffers`が必須だが、バックバッファを参照するRTV/DSV/SRVが1つでも残っていると`DXGI_ERROR_INVALID_CALL`で失敗する。同期リサイズ描画の前に次の順序を契約する。C# では COM 参照の `Release` を GC やファイナライザに任せず、この順序の中で明示的に呼ぶ（§2.9 の COM 呼び出し方式）。

```text
1. バックバッファを参照する全てのビューをコンテキストから外し（OMSetRenderTargets(0, null, null)）、Release する
2. IDXGISwapChain::ResizeBuffers（バッファの数・形式・フラグは変えない）
3. ビューを作り直し、大きさに依る定数を書き直す
4. NotifyWindowResized（§2.4.1）で新しい AvailableSpace を渡す
5. 同期の描画（materialization → layout → DisplayList → Draw → Present）
```

1〜3 はレンダラの `D3D11Renderer.Resize`、4〜5 は窓の核の `Resize`（`WindowFrames.Resize`）が行い、ホストが 1〜3 の後に 4〜5 を呼ぶ（§6.0）。1〜3を飛ばして4以降へ進むことは、Windowsバックエンドでは禁止する。今のビューはレンダーターゲットのビュー 1 つで、深度のビュー（DSV）は無い。初めの一覧は大きさを木に渡すことを 1 に置いていたが、コードは今の順で、レイアウトはビューに触れないので、順はどちらでも描画の前に 1〜3 が終わる（Issue #877 の Grill でオーナーが決定、一覧をコードの順に直した）。

**S7（C# 版で検証済み）:** 1 の「解放」には、デバイスコンテキストに結び付いたままのビューを外すこと（`OMSetRenderTargets(0, null, null)`）も含める。`ResizeBuffers` のドキュメントが、ビューがコンテキストに結び付いていないことを求めているためである。WARP と手元のハードウェアでは、描画の後・Present の前に外さずに呼んでも通った（ランタイムが外していると見られる）が、ドライバの実装に頼らずドキュメントの契約に合わせる。ビューそのものを残したまま `ResizeBuffers` を呼ぶと `DXGI_ERROR_INVALID_CALL` になることをテストで確かめた。`WM_SIZE` の同期描画（S4）の中で `Resize` → 描画 → Present が通った

**同期パスで許可する処理:** Binding 済みプロパティの読み取り、Computed の pull（layout に入る前）、Materialization、Layout、Paint、Render、Present。**禁止:** アプリケーションイベントコールバック、新規 OS モーダルループ、`MessageBox` 等の再入、Effect 本体のユーザーコード、`SynchronizationContext` に積まれた `await` 継続の実行。OS callback 中に application callback を任意実行しない。「禁止」はその場で実行しないという意味であり、アプリのコールバックは捨てずに同期描画の後まで遅らせる（下記のガード）。

**再入性ガード**: OSコールバック内でフルレンダリングを直接実行する設計は再入を起こしうる。同期描画パスの呼び出し前後に再入検出ガードを設ける。

C# では `try` / `finally` で正常終了・例外経路の両方でガードを確実に戻す。ガードは bool ではなく深さのカウンタにする（入れ子の `WndProc` が return したときに bool だとフラグが落ち、同期パス中にクリック等のユーザーコールバックが漏れるため。MoonBit 版 S4 の知見）。

**例外とネイティブ境界:** `WndProc` は `[UnmanagedCallersOnly]` の静的メソッドとして公開する。マネージド例外がこの境界を越えてネイティブ側へ伝播するとプロセスが終了するため、`WndProc` の入口で全ての例外を捕捉する。通常の例外は診断ログに記録して `DefWindowProc` へ処理を戻し、次の通常フレームで回復を試みる。不変条件違反（`Invariant.Fail`）は捕捉せずにクラッシュ・ファストとする。

**S4（C# 版で検証済み、Issue #15）:** キーボードでのリサイズ（`WM_SYSCOMMAND` の `SC_SIZE`）で OS のモーダルループ（`WM_ENTERSIZEMOVE`〜`WM_EXITSIZEMOVE`）に入り、メインループが止まっている間に、`WM_SIZE` から同期描画が新しいクライアントサイズで走った（Debug・Release で各 3 回、ループ中に 1〜2 回）。入れ子の `WM_SIZE` はその場では描かず、最新のサイズを区間の後に1回描き（別のウィンドウのリサイズも同じ）、同期描画中に上がったアプリのコールバックは描画の後に順に走り、描画が投げた例外は入口で捕捉されてガードが戻った。`ResizeBuffers` の順序は S7 で確かめる。

**同期描画を呼ぶメッセージ:** `WM_SIZE` だけで描画する。`WM_SIZING` はドラッグ中の「これからなる」矩形を運ぶだけで、その時点ではウィンドウもスワップチェーンもまだ古いサイズのままなので、描画には使わない。最小化（`SIZE_MINIMIZED`）では描画しない。隠した窓の大きさを変えたときの `WM_SIZE` は、大きさを木に渡してフレームが要ることを覚えるだけで、描画しない（§2.11「隠した窓と最小化した窓のフレーム」、行 IM1 の 3b）。

**ガード（`SynchronousRenderGuard`、Core）:** 同期描画の区間は Core のガードで表す。Platform は `WM_SIZE` で `IsActive` を見て、すでに同期描画の中なら、その場では描画しない（描画が自分でサイズを変えた場合や、別のウィンドウの描画中にサイズが変わった場合）。最新のサイズを覚えて「リサイズ保留」を立て、描き直しを遅延コールバックとして1回だけ積む。一番外側の区間の終わりに、保留していたウィンドウが最新のサイズで1回描かれる。OS のモーダルループの中ではメインループが回らず「次のフレーム」が来ないので、捨てるだけにすると最終サイズが描かれないまま残る（S4 のレビュー）。アプリのコールバックは `RunOrDefer` を通して上げる。同期描画の中では捨てずにキューに積み、一番外側の区間を抜けたときに積んだ順に実行する（クリックや `Closed` を失わない）。1つが投げても残りは最後まで実行し、例外はまとめて投げる（§2.3 の cleanup と同じ）。描画自体と遅延コールバックの両方が投げた場合は、両方を `AggregateException` にまとめて入口へ渡す（後の例外で前の例外を置き換えない）。区間は深さで数え、入れ子と食い違う順で閉じたら不変条件違反とする。遅延コールバックを取り出している最中に始まった区間（保留していたリサイズの描き直し）の終わりでは取り出さず、すでに走っている取り出しが、その間に積まれたものも含めて順に実行する（取り出しが入れ子で再帰しない）。

```csharp
public static class SynchronousRenderGuard
{
    public static bool IsActive { get; }              // 同期描画の区間の中か
    public static Scope Enter();                      // using で受ける。一番外側の終わりで遅らせたコールバックを実行する
    public static void RunOrDefer(Action callback);   // 区間の外ならその場で、中なら区間の後で実行する
    public readonly ref struct Scope { public void Dispose(); }   // 開始時の深さを持ち、順序の食い違いを検出する
}

// Windows のホストが Win32Window.SynchronousRender に結ぶ関数の中身（行 PL1、§6.0）。レンダラはホストの中で窓と組にする。
// IsActive を見て保留にすることと、区間に入ること（Enter）は、呼ぶ側の Win32Window が行う
void OnSynchronousResize(Win32Window window, int width, int height)   // width と height は物理画素
{
    if (width <= 0 || height <= 0) { return; }

    _renderer.Resize(width, height);                                  // ビューの解放 → ResizeBuffers → ビューの作り直し
    float scale = window.ScaleFactor;
    _core.Resize(new Size(width / scale, height / scale), scale);     // 窓の核: NotifyWindowResized → materialization → layout
                                                                       // → DisplayList → IRenderTarget.Draw → Present（§2.10 と同順）
}
```

`WM_SIZE` で `IsActive` を見て保留にするのと、`SynchronousRenderGuard.Enter` で区間に入るのは、今どおり `Win32Window` である（`src/XylemUI.Platform.Windows/Win32Window.cs` 282〜297 行目と 316 行目）。ホストの関数は、その区間の中で呼ばれる。

### 2.12 .NET GCとネイティブ層の境界

**マネージドオブジェクトをネイティブ層（Win32の`WndProc`コールバック、OS のタイマーや D&D のコールバック等）から参照させる際のライフサイクルを定義する。** .NET の GC はコンパクションでオブジェクトを移動させるため、マネージドオブジェクトのアドレスを `SetWindowLongPtr(hwnd, GWLP_USERDATA, pointer)` のように OS 側に直接渡すことはできない（ピン留めすれば可能だが、長期間のピン留めはヒープの断片化を招く）。OS 側だけが参照しているオブジェクトは GC から見ると到達不能であり、回収される。

**採用: OS側には世代付きの整数IDのみを渡す。** `NativeHandleTable` は §2.5 の `Arena` と同じ考え方の世代管理を持ち、`(index, generation)` を 64bit の `nint` に詰めて OS 側に渡す。`Arena<T>` とは統合しない（S2）。`Arena<T>` は Core の internal な値型の格納で、`NativeHandleTable` は Platform 側がオブジェクト参照を OS に結びつける表であり、格納するものも置き場所（アセンブリ）も違うため。テーブル自体が対象オブジェクトへの強参照を持つので、登録中は GC に回収されない。`GCHandle.Alloc` + `GCHandle.ToIntPtr` でも同じことはできるが、解放済みの `GCHandle` を使うと未定義動作になり、stale 検出ができないため採らない。

```csharp
internal static class NativeHandleTable
{
    // OS 側に渡すのは (index, generation) を詰めた nint のみ
    public static nint Register(object target) { ... }
    public static bool TryResolve<T>(nint id, [NotNullWhen(true)] out T? target) where T : class { ... }
    public static void Release(nint id) { ... }  // 世代を進め、以降このIDを無効化する
}
```

OS側のコールバック（`WndProc`、各種イベントハンドラ等）は`GWLP_USERDATA`等に整数IDのみを保持し、呼び出し時に`NativeHandleTable.TryResolve`でマネージドオブジェクトを引く。解決に失敗した場合（ウィンドウ破棄後に届いたメッセージ等）は §2.5 のソフト文脈として静かに無視する。§2.9のInterop層はこの規約を実装する責務も負う。

**UIスレッドアフィニティの不変条件**: MoonBit 版では「GC がスレッドローカル状態に依存しうる」ことを理由に全コードを単一スレッドへピン留めしていた。.NET のランタイムはどのスレッドからマネージドコードを呼んでも安全なので、この理由は無くなる。一方で、Win32 のウィンドウは作成したスレッドに属し、AppKit はメインスレッドでしか使えず、Core の型（`UiTree`・`Signal`・`ScopeArena` 等）はロックを持たない。そこで **「Core engine の型は UI スレッド（= OS のメインスレッド、ウィンドウを作成したスレッド）でのみ操作する」ことを設計の前提不変条件として固定する**（§11.6 Invariant 8）。OSコールバックも全て UI スレッド上で処理する。ワーカースレッド・非同期I/Oからの結果は、必ずUIスレッドへのメッセージ経由（§2.11の起床機構）でCoreに届ける。

**UIスレッド境界の強制**: C# の型システムだけでは「ワーカーのラムダが `UiTree` をキャプチャする」ことを完全には防げない。そこで次の2段で強制する。

1. **型の公開範囲**: Core の型は `internal` とし、アプリやワーカーから触れる公開 API は `Signal` / `Element` / `IUiDispatcher` に限る。
2. **実行時チェック**: 公開 API の入口（`Signal.Set`、`Element` の変更操作等）で `Environment.CurrentManagedThreadId` を UI スレッドの ID と比較し、違えば全ビルドで `InvalidOperationException` を投げる（WPF の `Dispatcher.VerifyAccess` と同じ）。比較は整数1回なので release でも残す。内部のホットパスでは `[Conditional("DEBUG")]` の assert に留める。

入口で `UiThread.VerifyAccess` を呼ぶ公開 API には、属性 `[UiThreadOnly]` も付ける。ワーカーのラムダからその API を呼ぶ所は、コンパイルの時にアナライザーの XYLEM100 が知らせる（§2.2「アナライザー」、行 A1）。

画像デコード・ファイル列挙・フォント処理等の重い処理はワーカースレッド（`Task.Run` 等）で実行し、結果はメッセージとしてUIスレッドへ渡す。画像は、アニメーションの次のフレームもワーカーのスレッドでデコードする（§5.0.4）。アニメーションの画像のネイティブのデコーダは、最初のフレームをデコードするワーカーが作り、その後も一度に 1 つのワーカーだけが使う。UI スレッドは使わない（§5.0.4「デコーダの持ち主と寿命」）。画像のキャッシュと、その上限を変える `ImageCache` は UI スレッドのもので、`ImageCache` はほかのスレッドから呼ぶと上の実行時チェックで `InvalidOperationException` を投げる（§5.0.4「キャッシュ」）。画像のデコードの結果は、フレームワークの中の知らせなので、`UiMessage` でなく UI スレッドの `SynchronizationContext` への `Post` で、内部の作業として渡す（下の「`UiMessage` の分け方」、IM1 の Grill の Q22、Issue #755）。

```csharp
// ワーカースレッド/非同期I/Oの結果をUIスレッドへ渡すための型付きメッセージ
public abstract record UiMessage
{
    public sealed record FileEnumerated(IReadOnlyList<string> Paths) : UiMessage;
    public sealed record FontLoaded(FontHandle Font, FontData Data) : UiMessage;
    // 今後追加される非同期処理の結果はすべてここに派生型として追加する

    // UIスレッドだけが呼べる。型 T として積まれたメッセージの受け手を、今の Scope に足す
    public static void On<T>(Action<T> receive) where T : UiMessage;
}

public interface IUiDispatcher
{
    // どのスレッドからでも呼べる。キューへ積み、UIスレッドを起床させる。T はメッセージ自身の型
    void Post<T>(T message) where T : UiMessage;
}
```

**`UiMessage` の受け手（行 U1、Issue #866。Grill の 4 巡目でオーナーが決定、Issue #868）:** 受け手は型ごとに登録する（`UiMessage.On<T>`）。表は総称型の静的なクラス（`UiMessageReceivers<T>`）が型ごとに 1 つ持つ。`Post<T>` は、呼ばれた型 `T` の表の配り方をメッセージと一緒にキューへ積むので、取り出しは型から何も引かず、リフレクションも使わない。

- **型の一致:** 配り先は `T` で決まる。基底の型の変数を通して積むと基底の型の受け手に届いてしまうので、メッセージ自身の型が `T` でない `Post` は `ArgumentException` を投げる。積んだスレッドで、その場で分かる
- **寿命:** 受け手は、登録した時の Scope のものである。その Scope を捨てると表から外れる。Scope が無い所と Computed の計算の中では登録できない（`InvalidOperationException`）。Effect の中で登録した受け手は、Effect が走り直すたびに入れ替わる
- **配り方:** 1 つのメッセージは、その型の受け手すべてに、登録した順に渡る。受け手は自分の Scope を今の Scope として走る（入力のハンドラと同じ、§2.13）。メッセージ 1 つと、それを受ける受け手すべてで 1 つの `Batch` になる。配っている間に登録された受け手は、次のメッセージから受ける。受け手が投げた例外は Platform の例外ハンドラに渡し、残りの受け手は受け取る
- **フレームワークの中の知らせ:** 画像のデコードやタイマーの知らせは `UiMessage` にせず、`SynchronizationContext.Post` で同じキューに積む。アプリの受け手と型を取り合わない

キューは `ConcurrentQueue`（複数ライター・単一リーダー）とする（S5）。読み手は UI スレッドのループだけで、`await` で待つ読み手がいないため、`Channel` の非同期の読み出しは要らない。メッセージと `await` の継続は同じキューに積み、積んだ順に実行する。投入後に §2.11 の起床機構（Windows なら `PostMessage(WM_NULL)`）を呼ぶ。`PostMessage` の `LPARAM` にマネージド参照を詰めない。起床機構はループの開始前（Windows では起床用のメッセージ専用ウィンドウを作る前）には何もしないので、ループは開始時に必ず1回キューを空にしてから最初の待機に入る。開始前に投入されたメッセージを取りこぼさないためである（S3 のレビュー）。

**`UiDispatcher.Current`（行 PL1、Grill の 5 巡目でオーナーが決定、Issue #872）:** UI スレッドのキュー（`UiDispatcher`）を引く入口を Core に置き、ホストが置く。行 PL1 の前は、Windows の `Win32MessageLoop.Dispatcher`（公開）とヘッドレスの `HeadlessSession.Dispatcher`（internal）が別々に持ち、OS によらないコードからは引けなかった。2 つは今も、ホストが取り出しと `SynchronizationContext` に使う具体の型として internal で残る（PR #903 でオーナーが決定）。ワーカーがメッセージを積む先（`IUiDispatcher.Post`。行 U1 で `Post<T>` になる）は、これで引く。行 U1 の受け手の登録（`UiMessage.On<T>`）は総称型の静的な表で、ディスパッチャを引かない。

```csharp
public sealed class UiDispatcher : IUiDispatcher
{
    public static IUiDispatcher Current { get; }                   // どのスレッドからでも読める。ホストが置く前は InvalidOperationException
    internal static IUiDispatcher? Exchange(IUiDispatcher? value); // ホストが置き、返った前の値を終わる時に戻す
}

// 値を持つ小さな型。静的な Current と Exchange は、プロセスに 1 つのこの型の物に任せる
internal sealed class CurrentDispatcher
{
    private IUiDispatcher? _value;

    public IUiDispatcher Value { get; }                      // Volatile.Read(ref _value)。null なら InvalidOperationException
    public IUiDispatcher? Exchange(IUiDispatcher? value);    // Interlocked.Exchange(ref _value, value) で置き換え、前の値を返す
}
```

- **置く所:** アプリのホスト（`IPlatformApp`、§6.0）は、作った時に自分のディスパッチャを置き、捨てる時に前の値に戻す。Windows のホスト（`Win32PlatformApp`）は、ループのディスパッチャ（`Win32MessageLoop.Dispatcher`）を、UI スレッドの `SynchronizationContext` と一緒に置く。`XylemApp.Run` はホストを窓より先に作って窓より後に捨てるので、返る時（例外で返る時も）に前の値に戻る。ホストは、作る途中で投げる時（UI スレッドでない時、OLE の初期化が投げた時）には、どちらもまだ置き換えていない。行 PL1 の実装の 2 つ目の PR では `XylemApp.Run` が置き、`IPlatformApp` が入る 3 つ目の PR でホストに移した（PR #903 でオーナーが決定）。ヘッドレス（`HeadlessSession`）は、UI スレッドを始めた時に置き、戻さない。UI スレッドはプロセスが終わるまで続くためである。`HeadlessApp` は置かず、セッションのものを使うので、続けて作る 2 つの `HeadlessApp` は同じディスパッチャに積む
- **前の値に戻す理由:** UI スレッドはプロセスに 1 つで（`UiThread`）、`XylemUI.Desktop.Tests` は本物の窓のループを、ヘッドレスの UI スレッドの上の作業の中で回す。戻さないと、本物の窓のテストの後に、ヘッドレスの作業が捨てたディスパッチャに積まれる（Issue #877 の Grill でオーナーが決定）
- **読む側:** ワーカーが `Post` するので、どのスレッドからでも読める。読むのは `Volatile.Read`、置き換えるのは `Interlocked.Exchange` である。読んだ時に置かれていたディスパッチャに積む
- **値の置き場所:** 値は小さな internal の型（`CurrentDispatcher`）が持ち、静的な `Current` と `Exchange` は、プロセスに 1 つのその物に任せる。テストはその型の物を作って確かめる。`XylemUI.Core.Tests` はプロセスの間ずっと `Current` を置いたままにするので、静的な `Current` で「置く前は投げる」を確かめると、テストの順に左右される
- **型:** `IUiDispatcher` を返す（PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定）。具体の型 `UiDispatcher` を公開の静的なメンバーで返すと、どのワーカーからも `Drain` を呼べてしまうためである。Issue #877 の Grill で一度 `UiDispatcher` を返すと決めたが、それを改めた。取り出しと `SynchronizationContext` には、ホストが自分の作った `UiDispatcher` への参照を持って使う（`IPlatformApp.Dispatcher`）。`IUiDispatcher` は行 U1（PR #875）の形（`Post<T>`）のままで、この設計はメンバーを足さない。`DroppedMessageCount`（行 U1）は具体の型にあり、ホストとテストが読む
- **比べたもの:** Avalonia も、プラットフォームが UI スレッドのディスパッチャを差し込み（`Dispatcher.InitializeUIThreadDispatcher`、`src/Avalonia.Base/Threading/Dispatcher.ThreadStorage.cs` 82〜88 行目。Windows では `src/Windows/Avalonia.Win32/Win32Platform.cs` 86 行目）、静的な `Dispatcher.UIThread`（同 55〜69 行目）で引く。Avalonia は 2 度目の差し込みで `InvalidOperationException` を投げる（同 85〜86 行目）。ここは上の理由で、前の値に戻す

**取り出し（`UiDispatcher.Drain`、Core）:** UI スレッドだけが呼べる。呼んだ時点でキューにあった件数だけを実行し、実行中に積まれたもの（すぐ完了する `await` の継続など）は次の反復に回す。取り出しが終わらなくなるのを防ぐためである。ハンドラや継続が投げた例外は Platform の例外ハンドラに渡し、残りを続ける。同期描画（§2.11.1）の中では何もしない（`SynchronousRenderGuard.IsActive` なら 0 件）。Platform のループは、OS メッセージを処理した後、待機に入る前に毎回取り出す。

取り出すのはメインループだけなので、OS のモーダルループ（タイトルバーのドラッグ、リサイズ、システムメニュー、`MessageBox`）の間は、キューのメッセージも `await` の継続も止まり、モーダルループが終わってから実行される。起床のメッセージはメッセージ専用ウィンドウに送るので、モーダルループの間に捨てられることはない。

取り出したメッセージの型に、受け手が一度も登録されていなければ、不変条件違反（§0.1）にする。黙って捨てると取りこぼしに気づけないためである。受け手が登録された後ですべて外れた型のメッセージは、捨てて数える（`UiDispatcher.DroppedMessageCount`）。画面を閉じた後にワーカーの結果が届くのは普通のことで、落とす理由にならない（PR の Grill でオーナーが決定、Issue #866）。Flutter は dispose の後の `setState` をデバッグの assert にとどめ（`packages/flutter/lib/src/widgets/framework.dart` 1161〜1164 行目）、GPUI は捨てられた entity への更新を `Err` で返す（`WeakEntity::update`、`crates/gpui/src/app/entity_map.rs` 807〜811 行目）。「一度も登録されていない」は型ごとにプロセスで 1 つの状態である。

`ConcurrentQueue` は使い終わったセグメントを捨てるので、継続が続くと定常状態でもアロケーションが出る。この経路はフレーム経路ではないので Zero-Alloc の対象外とする。

**`Send` の扱い:** `SynchronizationContext.Send` は、UI スレッドからならその場で実行し、他のスレッドからならキューに積んで実行が終わるまで待つ。UI スレッドがループを回していない間（同期描画の最中や、ループの開始前）に他のスレッドから `Send` すると待ち続けるので、フレームワーク自身は `Send` を使わない。UI スレッドからの `Send` は同期描画の中でもその場で実行するので、「同期描画中はアプリのコールバックを実行しない」（§2.11.1）の例外になる。

**async/await との統合（C# 版で追加）:** UI スレッドに独自の `SynchronizationContext` を設定する。`Post` / `Send` は上記のキューと同じ経路で UI スレッドへ継続を積み、起床させる。これにより、イベントハンドラ内の `await` の後の継続は自動的に UI スレッドで再開し、そのまま `Signal.Set` できる。継続とメッセージは、キューから取り出したとき1件ごとに暗黙の `Batch`（§2.2.1）で包む（S6a）。同期リサイズ描画パス（§2.11.1）の実行中は継続を取り出さない。

ワーカースレッドは`UiMessage`を生成してキューに投入するだけで、`UiTree`への参照自体を一切持たない設計とする。これにより「将来ワーカー対応する際に境界を作る」のではなく、最初から境界を守った実装しかできない構造にする。

**`UiMessage` の分け方（D3 の Grill、Issue #441）:** 領域（画像・ファイル・フォント）ごとの基底の型には分けない。分けても配り方は変わらず、比べた 3 つも作業の結果を領域の型に分けない（Avalonia の `Dispatcher.Post(Action)`、`src/Avalonia.Base/Threading/Dispatcher.Invoke.cs` 616 行目。GPUI の `ForegroundExecutor::spawn`、`crates/gpui/src/executor.rs` 354 行目）。1 つの基底の型は、作業のスレッドが `UiTree` をつかまない境界として残す。直すのは受け手で、今の 1 つの `MessageHandler` は、フレームワークの中の知らせ（フォントの読み込みなど）とアプリの知らせが取り合う。受け手は型ごとに登録する形（`On<T>`、総称型の静的な表で、リフレクションを使わない）にし、フレームワークの中の知らせは内部の作業として流す。行 U1 で入れる。

**S5（C# 版で検証済み、Issue #17）:** 4 つのワーカースレッドが 1,000 件ずつ同時に投函したメッセージは、すべて UI スレッドで、ワーカーごとの投函順に処理された。ループの開始前に投函したものは最初の反復（最初の待機の前）で処理され、ブロッキング待機中の投函は 1.4〜1.6 ms で処理された。UI スレッドで始めた `async` メソッドは、スレッドプールへの `await` と `Task.Yield` の後も UI スレッドで再開した。同期描画の中では取り出さず、描画の後のループで処理した。ハンドラが投げた例外は報告され、後続のメッセージは処理された。ワーカーの API（`IUiDispatcher.Post`）は Core の型を受け取らない。

**検証要件**: MoonBit 版では「C 側から MoonBit オブジェクトを GC ルートとして保持できるか」自体が未検証だった。.NET では GC の挙動（移動する・強参照があれば回収されない）が文書化されているため、この検証は不要になる。代わりに §10.5 の P0 スパイクで、NativeAOT ビルドの `[UnmanagedCallersOnly]` な `WndProc` から `NativeHandleTable` 経由でウィンドウオブジェクトを解決できること、GC を強制的に走らせても（`GC.Collect` + コンパクション）解決結果が正しいことを確認する。

### 2.13 開発者向けAPI

アプリとテーマの作者が書くのは、`Element` を返す C# のメソッドである。XAML・CSS・スタイル文字列は持たない。状態はメソッド内のローカル変数として `Signal.Create` で作る。ViewModel クラスも手動の `Dispose` も要らない。コンポーネント関数は初回に1度だけ実行され、以降は Signal を読んでいる箇所だけが更新される（§2.1）。

```csharp
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

static Element Counter()
{
    var count = Signal.Create(0);

    return Column(
        Text((ref text) => text.Write($"clicks: {count.Get()}")),
        Button("+1", () => count.Set(count.Get() + 1))
            .Padding(8)
            .Background(Color.FromRgb(0x3366CC))
            .Foreground(Color.FromRgb(0xFFFFFF))
            .CornerRadius(4)
            .Hovered(new PaintStyle { Background = Color.FromRgb(0x4477DD) })
            .Pressed(new PaintStyle { Background = Color.FromRgb(0x2255AA) }));
}

// アプリの入口（XylemUI.Desktop）
XylemApp.Run(Counter, new WindowOptions("Counter", 320, 200));
```

**テキストの更新:** `Text` は 3 つのオーバーロードを持つ。

```csharp
public static Element Text(string content);         // 変わらない文字
public static Element Text(Func<string> content);   // 簡便版。更新のたびに string を確保する
public static Element Text(TextBuilder content);    // 頻繁に変わるテキスト用。更新時に確保しない

public delegate void TextBuilder(ref NodeTextWriter text);

public struct NodeTextWriter { }   // 書いた文字と長さを持つ。書くのは下の拡張メソッド

public static class NodeTextWriterExtensions
{
    public static void Write(this ref NodeTextWriter writer, ReadOnlySpan<char> value);
    public static void Write<T>(this ref NodeTextWriter writer, T value) where T : ISpanFormattable;   // 数値などをボクシングせずに書く
    public static void Write(this ref NodeTextWriter writer,
        [InterpolatedStringHandlerArgument("writer")] ref NodeTextWriterHandler handler);           // $"..." を直接書く
}
```

- `TextBuilder` は、UI スレッドに 1 つの予備のバッファ（`TextContext`）へ書く。書き終えた内容が前回と同じなら、`ChangeKind.TextContent` の無効化をしない。違えば、ノードの char バッファ（`TextLeaf.Buffer`、§3.2「文字の葉」）と入れ替える（下の「`TextBuilder` の 2 点」）
- バッファは使い回し、足りないときだけ拡張する（`.cursor/rules/perf.mdc`）。ラムダの確保はノード作成時の1回だけで、更新時は確保しない
- `NodeTextWriterHandler` は補間文字列ハンドラ（`[InterpolatedStringHandler]`）で、各部分を `ISpanFormattable.TryFormat` でバッファに書く。ZString と同じ目的を、.NET 6 以降の標準の仕組みで実現する
- リッチテキスト（§4.8、D9 の Grill）: 書き手に、範囲の `Style`・`Link`・`Inline` を、今の `Write` と同じ拡張メソッドとして足す（行 T12・T13）。範囲は作業用の `TextRanges` に平らな並びとして書き、文字と同じく前回と比べ、違うときだけ無効化する
- 書き手の名前は `NodeTextWriter` にした。`TextWriter` は、implicit usings で見える `System.IO.TextWriter` とぶつかり、`(ref TextWriter text) =>` と書くと CS0104 になる（V1d の実装で見つけ、オーナーが決定。§8.9 の `EventHandler<TEvent>` を `PointerHandler` にしたのと同じ理由）。C# 14 では型を書かずに `(ref text) =>` と書ける
- 書き込み中に Signal を読むと依存が登録される（`Func<string>` 版と同じ）
- テキスト更新を Zero-Alloc ゲート（§11.3）のシナリオに入れるかは、シェーピング側の確保を S8 で測ってから決める。S8a の計測では、同じ文字列のシェーピングとキャッシュ済みのグリフのアトラスの引き当ては、定常状態で 0 バイト（Debug・Release、1,000 回）だった。シナリオに入れられる条件は満たしている。入れるかは Zero-Alloc ゲートを作る P02a（`XylemUI.Testing`）で決める

**スタイルのメソッドチェーン:** `.Padding()` / `.Background()` / `.CornerRadius()` 等は `Element`（`NodeHandle` を包む struct）の拡張メソッドとする。各メソッドはアリーナ上のノードのスタイルへ直接書き込み、同じ `Element` を返す。中間のスタイルオブジェクトは作らないので、チェーンはアロケーションを発生させない。Signal を受け取るオーバーロード（`.Background(IReadOnlySignal<Paint>)`）は Binding 層（§2.4）に繋ぎ、該当する `ChangeKind` で無効化する。

**部品の API（V1d の Grill でオーナーが決定、Issue #335）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。以下、Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。

```csharp
// Core（名前空間 XylemUI）。木とノードの組。default は何も指さない
public readonly struct Element
{
    internal UiTree Tree { get; }
    internal NodeHandle Node { get; }
}

// using static XylemUI.Elements; で Column(...) と書く
public static class Elements
{
    public static Element Box();                                     // 子を持たない箱
    public static Element Box(Element child);
    public static Element Column(params ReadOnlySpan<Element> children);   // 縦に並べる（Flex の column）
    public static Element Row(params ReadOnlySpan<Element> children);      // 横に並べる（Flex の row）
    public static Element Text(string content);
    public static Element Text(Func<string> content);                // 読んだ Signal が変わるたびに書き直す（string を確保する）
    public static Element Text(TextBuilder content);                 // 同じ。確保しない
    public static Element ScrollView(Element child, ScrollState? state = null);   // 縦にスクロールする箱（V2、§3.4.1）
    public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, Func<Element>? fallback = null, ShowMotion? motion = null);   // V3（§2.7）、motion は AN1（§2.14）
}

// メソッドチェーン。どれもその木の setter に直接書き、同じ Element を返す。長さは論理画素
public static class ElementExtensions
{
    // layout（ChangeKind.Size）
    public static Element Width(this Element e, float width);
    public static Element Height(this Element e, float height);
    public static Element WidthFraction(this Element e, float fraction);    // 親の内容の箱の幅の割合。1 で親いっぱい（行 TH1）
    public static Element HeightFraction(this Element e, float fraction);   // 親の内容の箱の高さの割合（行 TH1）
    public static Element MinWidth(this Element e, float width);            // 枠の箱の最小の幅（行 TH1）
    public static Element Padding(this Element e, float all);
    public static Element Padding(this Element e, float horizontal, float vertical);
    public static Element Gap(this Element e, float gap);
    public static Element JustifyContent(this Element e, JustifyContent value);   // P02h1。Flex と Grid の容器だけ（下の「容器の揃え」）
    public static Element AlignItems(this Element e, AlignItems value);           // P02h1。Flex と Grid の容器だけ
    public static Element Border(this Element e, float width, Paint paint);
    // 文字のスタイル（行 TS1、下の「容器が渡す文字のスタイル」）。どの要素にも呼べる。文字の葉には自分の値、
    // ほかの要素には下の文字の葉の既定として書く。変わった文字の葉だけを ChangeKind.Font で印す
    public static Element FontSize(this Element e, float size);              // 論理画素。有限で 0 より大きい
    public static Element FontWeight(this Element e, FontWeight value);
    public static Element FontSlant(this Element e, FontSlant value);
    public static Element FontStretch(this Element e, FontStretch value);
    public static Element FontFamily(this Element e, string? family);        // null は OS の UI のフォント（§4.5）
    public static Element LineHeight(this Element e, float height);          // 論理画素。有限で 0 より大きい
    public static Element Language(this Element e, TextLanguage language);   // 文字の葉だけ（言語は Reactive Context で渡す、§4.11）
    // 見た目（ChangeKind.Color）
    public static Element Background(this Element e, Paint paint);
    public static Element Background(this Element e, IReadOnlySignal<Paint> paint);
    public static Element CornerRadius(this Element e, float radius);
    public static Element Shadow(this Element e, BoxShadow shadow);
    public static Element Foreground(this Element e, Color color);
    public static Element Foreground(this Element e, IReadOnlySignal<Color> color);
    public static Element Opacity(this Element e, float opacity);
    public static Element Transform(this Element e, Matrix3x2 transform);
    public static Element Hovered(this Element e, PaintStyle style);
    public static Element Pressed(this Element e, PaintStyle style);
    public static Element Focused(this Element e, PaintStyle style);        // K1（§7「キーの入力とフォーカス」）
    public static Element FocusVisible(this Element e, PaintStyle style);   // K1。フォーカスしていて、最後の入力がキーボード
    public static Element FocusWithin(this Element e, PaintStyle style);    // K1。自分か子孫がフォーカスしている
    public static Element Disabled(this Element e, PaintStyle style);       // K1。自分か祖先が Disabled
    public static Element Open(this Element e, PaintStyle style);           // P02d4。開いているポップアップのアンカー（§7.3）
    public static Element DragOver(this Element e, PaintStyle style);       // DD1。受けるドラッグが上にあるドロップ先（§7）
    public static Element Draw(this Element e, DrawFunc draw);
    // 入力
    public static Element Cursor(this Element e, CursorKind cursor);
    public static Element BlocksPointer(this Element e);
    public static Element HitTestVisible(this Element e, bool visible);   // P02d。false で部分木がヒット領域を書かない（§7.3）
    // ポップアップ（P02d、§7.3）。isOpen が true の間、開いた側の子の Scope で render を走らせ、別の描画ルートに出す
    public static Element Popup(this Element anchor, Signal<bool> isOpen, Func<Element> render, PopupOptions? options = null);
    // キーボードとフォーカス（K1、§7「キーの入力とフォーカス」）
    public static Element Focusable(this Element e, bool focusable = true);
    public static Element TabIndex(this Element e, int index);                       // 既定 0。小さい値が先、同じ値は木の順
    public static Element Disabled(this Element e, bool disabled = true);            // 子孫に受け継ぐ
    public static Element Disabled(this Element e, IReadOnlySignal<bool> disabled);
    public static Element On(this Element e, KeyEventKind kind, EventPhase phase, KeyHandler handler);
    public static Element On(this Element e, FocusEventKind kind, EventPhase phase, FocusHandler handler);
    public static Element OnTextInput(this Element e, EventPhase phase, TextInputHandler handler);    // P02b（§4.9）
    public static Element KeepsFocusOnPress(this Element e, bool keeps = true);                      // P02b。押してもフォーカスを移さない（§4.9）
    public static Element Unselectable(this Element e);                                              // P02b2。子孫の文字を領域の選択に加えない（§4.10）
    public static bool Focus(this Element e);                                        // フォーカスできなければ false
    public static IReadOnlySignal<bool> IsFocused(this Element e);                   // Focused の擬似状態と同じ
    // アニメーション（AN1、§2.14）。描画の値のプロパティだけ（NodeProperties の描画の値）。変わると今の値から補間する
    public static Element Transition<T>(this Element e, NodeProperty<T> property, TimeSpan duration, Curve? curve = null);
    // テスト（P02a、§12.5「鍵」）。付けたノードだけを持つ表に入れる。どのノードにも付けられる
    public static Element TestId(this Element e, string id);
    // スクロール（V2、§3.4.1「スクロールする箱」）
    public static Element Overflow(this Element e, Overflow x, Overflow y);   // layout（ChangeKind.Size）
    public static Element ScrollState(this Element e, ScrollState state);
    public static Element OnClick(this Element e, Action handler);
    public static Element On(this Element e, PointerEventKind kind, EventPhase phase, PointerHandler handler);
    // 一覧（V3、§2.7）。e は子を持たない箱で、その子を For が決める
    public static Element For<T, TKey>(this Element e, IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render) where TKey : notnull;
    public static Element For<T, TKey>(this Element e, IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key,
        Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render) where TKey : notnull;
    // Signal とノードをつなぐ 1 つの経路（§2.4）。上の Signal を受ける多重定義はこれを呼ぶ
    public static Element Bind<T>(this Element e, NodeProperty<T> property, IReadOnlySignal<T> value);
}

// アニメーション（AN1、§2.14）。値をシグナルで出す
public sealed class Animation
{
    public static Animation Create(TimeSpan duration, Curve? curve = null, float value = 0);   // 今の Scope が持つ
    public IReadOnlySignal<float> Value { get; }
    public bool IsAnimating { get; }
    public void Forward();                                                   // 1 へ。長さは残りの距離の分（Flutter の forward）
    public void Reverse();                                                   // 0 へ
    public void AnimateTo(float target, TimeSpan? duration = null, Curve? curve = null);
    public void Set(float value);                                            // すぐ設定して止める（指で追う）
    public void Fling(float velocity, Spring? spring = null);                 // 速度 ≥ 0 なら 1 へ、< 0 なら 0 へ
    public void SpringTo(float target, Spring? spring = null);                // 今の位置と速度から
    public void Stop();
}

public readonly record struct Spring(float Stiffness, float Damping, float Mass = 1);   // Default は臨界減衰、stiffness 300

public sealed class Curve
{
    public static Curve CubicBezier(float x1, float y1, float x2, float y2);
    public static Curve Linear { get; }   // Ease、EaseIn、EaseOut、EaseInOut、DecelerateMid も
    public float Transform(float progress);
}

public sealed class ShowMotion
{
    public static ShowMotion Fade(TimeSpan duration, Curve? curve = null);
    public static ShowMotion FadeSlide(float dx, float dy, TimeSpan duration, Curve? curve = null);
}

// XylemUI.Primitives（見た目のない部品、§13.1）。名前空間 XylemUI.Primitives、using static XylemUI.Primitives.Primitive;
public static class Primitive
{
    public static Element Button(Element content, Action onClick);   // フォーカスでき、Enter と Space で Click（K1）
    public static Element Button(string label, Action onClick);   // Button(Text(label), onClick)
    public static Element TextField(Signal<string> text, TextFieldOptions? options = null);   // P02b（§4.9）
    public static Element SelectionArea(Element child, SelectionAreaOptions? options = null);   // P02b2。中の文字の葉をまたいで選ぶ（§4.10）
    public static Element Menu(this Element anchor, Signal<bool> isOpen, Func<Element> panel, MenuOptions? options = null);   // P02d（§13.1）
    public static Element MenuItem(Element content, Action onSelect, bool enabled = true);
    public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true);
    public static Element ContextMenu(this Element target, Func<Element> panel);   // 右ボタンの Up、Shift+F10、アプリケーションキー
    public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null);   // モーダル
}

// XylemUI.Desktop（OS によらない起動。OS のホストはビルド時に RID で選ぶ、§6.0）
public static class XylemApp
{
    public static int Run(Func<Element> root, WindowOptions? options = null);   // 最後のウィンドウを閉じたら戻る
    // 行 MW1 で OpenWindow・Windows・Quit と AppOptions（終わり方のモード）を足す（§6.0.1「API」）
}

public sealed record WindowOptions(string Title = "XylemUI", float Width = 800, float Height = 600);   // 論理画素。行 MW1 で Core へ移す（§6.0.1）
```

- **部品の置き場所:** Core には `Element` と、並べ方と文字の要素（`Box`・`Column`・`Row`・`Text`）だけを置き、ボタンは `XylemUI.Primitives` に置く（§2.9.1）。比べた 3 つも、並べ方と文字の要素は土台の層にあり、ボタンはその上の層にある
  - Flutter: `Column` と `Row` は `widgets/basic.dart`（`Flex` は 5294 行目、`Row` は 5695 行目、`Column` は 5887 行目）、`Text` は `widgets/text.dart` 497 行目にある。widgets の層にボタンは無い。押せるものは `GestureDetector`（`widgets/gesture_detector.dart` 223 行目）と `Listener`・`MouseRegion`（`widgets/basic.dart` 7146・7288 行目）を組んで作る。ボタンは material（`material/button_style_button.dart` 75 行目）と cupertino（`cupertino/button.dart` 71 行目）にある
  - GPUI: core の要素は `div`・`text`・`canvas` などで（`gpui/src/elements/mod.rs` 1〜27 行目）、ボタンは Zed の `ui` crate にある（`ui/src/components/button/button_like.rs` 751〜900 行目）
  - Avalonia: `StackPanel`・`TextBlock`・`Button` はどれも Avalonia.Controls にある（`Avalonia.Controls/StackPanel.cs` 19 行目、`TextBlock.cs` 19 行目、`Button.cs` 36 行目）。`Button` の見た目はすべてテーマから来て、テーマが無ければ何も描かない（`Avalonia.Controls/Primitives/TemplatedControl.cs` 306〜343 行目、テーマは `Avalonia.Themes.Fluent/Controls/Button.xaml` 13〜95 行目）
  - V1 の `Button` は、押せることと押した状態だけを持つ。Click のハンドラ（`OnClick`）、Pressed の擬似状態（V1c）、ヒット領域を持つ `Box` で、背景も文字の色も付けない。見た目はアプリかテーマ（§13.2）が、メソッドチェーンで付ける。K1 で、フォーカスできることと、キーボードでの Click（Enter と Space）を足す（§7「キーの入力とフォーカス」の「ボタンのキー」）
- **名前空間 `XylemUI.*` の中から `Text` を呼ぶ:** `XylemUI.Primitives` などの名前空間の中では、`using static XylemUI.Elements;` の `Text(...)` より名前空間 `XylemUI.Text` が先に見つかり、CS0118 になる。アプリの名前空間（`Counter` など）では起きない。`XylemUI.*` の中のコード（部品・テーマ・テスト）は `Elements.Text(...)` と書く（V1d の実装で、オーナーが決定。`docs/conventions.md`）。この CS0118 を `Elements.Text(...)` に直す提案は、`XylemUI.Analyzers.CodeFixes` が出す（§2.2「アナライザー」、行 A1）
- **部品の関数が木を見つける方法:** 部品の関数は引数を取らない（上の `Counter`）。ウィンドウの host（`XylemApp.Run`）が根の関数を呼んでいる間だけ、その木を UI スレッドの「今の木」にする（Scope の「今の Scope」と同じ形、§2.3）。`Elements` の関数は、今の木にノードを作る。今の木が無い所（根の関数の外、ハンドラの中）で作ると `InvalidOperationException` を投げる。後でノードを作る `Show` と `For`（§2.7）は、その時に今の木を立て直す。Flutter は `BuildContext`（`widgets/framework.dart` 2308 行目。中身は `Element` で 3570 行目）を、GPUI は `window` と `cx` を、どの描く関数とハンドラにも引数で渡す（`gpui/src/element.rs` 164〜167 行目）。Avalonia は、木の外で作った部品を、根に付いた親に足したときに付ける（`Avalonia.Base/Visual.cs` 715〜737 行目）。引数で渡す形は §2.13 の書き方を変えるので、採らない
- **`Element`:** 木とノードの組で、ウィンドウが複数あってもどの木のノードかが分かる。`Foreground` は、文字の葉には自分の色（`SetTextColor`、`TextLeaf.Color`）として、ほかのノードには子孫に渡す色（`SetForeground`、`NodeVisual.Foreground`）として書く。1 万行の文字の葉が `NodeVisual` を持たずに済む（§5.0「文字の色」）。`Border(width, paint)` は、幅を `LayoutStyle.Border`（`ChangeKind.Size`）に、塗りを `SetBorderPaint`（`ChangeKind.Color`）に書く（§2.4 の対応表、§5.0「枠線の幅」）。メソッドチェーンは中間の値を作らず、割り当てない。Signal を受ける多重定義だけが Effect を 1 つ作る
- **割合の幅と高さ（行 TH1。Core の内部を Theme.Fluent に見せず、公開の API として足すことは Issue #907 でオーナーが決定）:** `WidthFraction(fraction)` と `HeightFraction(fraction)` は、ノードの枠の箱の幅と高さを、親の内容の箱の幅と高さの割合で決める（CSS の百分率の `width` と `height`。`LayoutStyle.Width`・`Height` に `Length.Percent(fraction)` を書く、`ChangeKind.Size`）。1 で親いっぱい、0.5 で半分で、親の大きさが変わると付いていく。割合で決まるのはノード自身の余白と枠を含む枠の箱で、余白と枠は割合の外に足さない。割合の元は親の内容の箱（親の枠の箱から親の余白と枠を引いたもの）である。高さの割合は、親の高さが定まっている時だけ効く。親の高さが auto なら、高さの割合は効かず、ノードの高さは中身から決まる（CSS と同じ。`src/XylemUI.Core/Layout/LayoutEngine.Block.cs` 44〜46 行目が、子の割合の元を内容の箱にし、高さは定まっている時だけ元にする。Taffy の Chrome の fixture `block_percentage_height_with_min_height_parent`（`tests/XylemUI.Core.Tests/Fixtures/Taffy/block.xml`）も、高さを持たず `min-height` だけを持つ親の下の 50% の子を、中身の 20 にする。PR #950 のレビューの指摘）。親の幅が中身で決まる時（`Row` の子で幅を持たない箱など）は、親の幅を求める間、幅の割合の子は幅が auto の子として中身の幅で数え、親の幅が決まった後で、その内容の箱の幅の割合になる（CSS と同じ。140 の中身を持つ 0.5 の子は、親を 140 にして、自分は 70 になる。`ElementsTests.WidthFraction_UnderAParentSizedByItsContent_CountsAsAutoAndThenResolves`）。`fraction` は有限で 0 以上で、負、NaN、無限大は、`Width` と同じく `ArgumentOutOfRangeException` を投げる。1 を超える値は通す。CSS の百分率も 100% を超えてよく、zed も値を確かめない（下の `relative`）。Flutter 3.47.8 の `FractionallySizedBox` も、親から来た最大の幅と高さに `widthFactor`・`heightFactor` を掛け、負だけを断って 1 を超える値は通す（`packages/flutter/lib/src/widgets/basic.dart` 3254 行目のクラス、3265〜3266 行目の `assert`、3277 行目の `widthFactor`）。親いっぱいは `SizedBox.expand`（同 2780〜2782 行目）でも書ける。Avalonia 12.1.4 には割合の大きさが無く、親いっぱいは揃えの `Stretch` で書く（`src/Avalonia.Base/Layout/Layoutable.cs` 121〜122 行目の `HorizontalAlignmentProperty`、702〜710 行目で `Stretch` でない時だけ望む大きさに縮める）。テーマの根の箱（§13.2「根の箱」）が窓いっぱいになるために足した。それまで公開の API に割合の大きさが無く、Theme.Fluent が Core の内部（`LayoutStyle` と `Length.Percent`）を使うことになるからである
  - **名前:** zed（GPUI）は、親の大きさの割合を `relative(fraction)` で作り、`DefiniteLength::Fraction` を返す（zed v1.25.3 の `crates/gpui/src/geometry.rs` 3717〜3719 行目）。親いっぱいは `Size::full()` で、幅と高さを `relative(1.)` にする（同じファイルの 677〜682 行目）。要素には `.w(relative(x))` と `.w_full()` で書く（`crates/gpui/examples/animation.rs` 200 行目と 83 行目）。XylemUI は、引数の意味が名前で分かるように `Fraction` を名前に入れる。`Percent` にしないのは、公開の `Track.Percent(percent)` が 50 を半分とする百分率を受けるからで（`src/XylemUI.Core/Layout/GridTracks.cs` 258 行目）、`WidthPercent(0.5f)` は 0.5% と読める。`w_full` に当たる `WidthFull()` は足さない。`WidthFraction(1)` と同じだからである
- **最小の幅（行 TH1。PR #950 のレビューの指摘で入れたボタンの最小の幅のため。上の「割合の幅と高さ」と同じく公開の API にしたのは、実装した側の判断である）:** `MinWidth(width)` は、ノードの枠の箱の最小の幅を論理画素で決める（CSS の `min-width`。`LayoutStyle.MinWidth` に `Length.Px(width)` を書く、`ChangeKind.Size`）。中身や `Width` で決まる幅がこれより狭ければ、この幅になり、広ければそのままである。`width` は有限で 0 以上で、負、NaN、無限大は、`Width` と同じく `ArgumentOutOfRangeException` を投げる。Theme.Fluent のボタンの最小の幅 96（§13.2「TH1 のボタンの値」）のために足した
- **容器の揃え（行 P02h1、Issue #952 でオーナーが決定）:** `.JustifyContent(value)` は容器の `justify-content` を、`.AlignItems(value)` は容器の `align-items` を書く。書く先は、要素の layout の `FlexProps` か `GridProps` の同じ名前の欄で（§3.2）、`ChangeKind.Size` で無効化する。中央に寄せるには `Row(…).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center)` と書く
  - Flex の容器（`Row`・`Column`）では、`JustifyContent` は行の中の余った空きを主軸に沿って配り、`AlignItems` は子を行の交差軸に置く。Grid の容器では、`JustifyContent` はトラック全体（列の並び）を内容の箱の横に揃え、`AlignItems` は子をセルの中で縦に揃える。どちらの容器でも、子が自分の `AlignSelf` を持てばそちらが勝つ（§3.2 の `LayoutStyle`。`AlignSelf` の公開の口は行 P02h）。既定は `Normal` で、各値の意味と容器ごとの既定の動きは §3.2 の `FlexProps`・`GridProps` の欄のとおり（CSS と同じ）である。Flex の `Normal` は、`JustifyContent` では `FlexStart`、`AlignItems` では `Stretch` と同じに動く。Grid の `Normal` は、`JustifyContent` では `auto` のトラックを伸ばし、`AlignItems` では高さを持たない子をセルの高さに伸ばす（§3.2、§3.3「移植の元」）
  - 値の型は、新しく足す公開の enum の `JustifyContent` と `AlignItems` である（Issue #952 でオーナーが決定）。欄の型は内部の `ContentAlignment` と `ItemAlignment`（キーワードと `safe` の組）のままで、メソッドは `JustifyContent` を `ContentAlignment` に、`AlignItems` を `ItemAlignment` に、どちらも `Safe = false` で写して書く（§3.2）。今の内部の record struct の名前 `AlignContent` と `AlignItems` は、公開の enum とぶつかるので、実装の PR でこの 2 つの名前に変える。新しい名前は、CSS の性質の名前（公開の enum）と並べた時に、何を揃える値か（子の置き場所か、空きの配り方か）で読み分けられるようにした。`JustifyContent` は `Normal`・`Start`・`End`・`FlexStart`・`FlexEnd`・`Center`・`Stretch`・`SpaceBetween`・`SpaceAround`・`SpaceEvenly`、`AlignItems` は `Normal`・`Start`・`End`・`FlexStart`・`FlexEnd`・`Center`・`Baseline`・`Stretch` を持つ。値と順は、内部の `AlignContentKeyword` と `AlignItemsKeyword` と同じである。メソッドと型は同じ名前のままにする。呼ぶ側は `element.AlignItems(AlignItems.Center)` と書けるが、`ElementExtensions` の中では、修飾しない `AlignItems.Center` がメソッドの名前に結び付いて CS0119 になるので、クラスの中では型を名前空間から書く（scratch のプロジェクトでコンパイルして確かめた。Issue #952 でオーナーが決定）
  - あふれたときの揃え方（§3.2 の `safe`）は付けず、unsafe（CSS の既定）で書く。`safe` を付ける口は行 P02h が持つ
  - Flex でも Grid でもない要素（`Box` などの Block の要素、仮想化した並び、文字の葉）に呼ぶと、Flex と Grid の容器にだけ効くと名指す `InvalidOperationException` を投げる。`Gap` が並べる容器でない要素で投げるのと同じ形である（`FontSize` も文字の葉でない要素で投げていたが、行 TS1 でどの要素にも呼べるようにした。下の「容器が渡す文字のスタイル」）
  - UI スレッドから呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。`Gap` などと同じく `UiThreadOnly` を付ける（§2.2「UI スレッド専用の属性」）
  - 名前は CSS と §3.2 の欄の名前にした。GPUI（zed v1.25.3）も CSS の名前の要素のメソッドで書く（`crates/gpui/src/styled.rs` 385 行目の `justify_center`、301 行目の `items_center`）。Flutter は `Row` と `Column` の引数 `mainAxisAlignment`・`crossAxisAlignment` で受け、値は `MainAxisAlignment` と `CrossAxisAlignment` である（Flutter 3.47.8 の `packages/flutter/lib/src/rendering/flex.dart` 195・276 行目）。XylemUI の `Row` と `Column` は子だけを受け（上の「子の渡し方」）、見た目と並べ方はメソッドチェーンで付けるので、引数の形は採らない。Avalonia は、子の側の `HorizontalAlignment`・`VerticalAlignment` で揃える（Avalonia 12.1.4 の `src/Avalonia.Base/Layout/Layoutable.cs`）。子の側の揃えは CSS の `justify-self`・`align-self` に当たり、行 P02h で足す
  - この 2 つを先に分けた理由: 行 TH1 の `Fluent.Button` は、最小の幅 96 の中で中身を中央に置く。中身を 1fr・auto・1fr の Grid で包むと、ボタンを使うアプリが NativeAOT で 114,936 バイト（マップの値。Grid の layout のコード）大きくなった（PR #950）。Flex の layout のコードはどのアプリにもあるので、`Row` で包んで揃えれば、この増分は出ない（Issue #952）。ただし、この 2 つのメソッドと `Gap` は、容器の種類を型で見分けて新しい layout を作る共通の 1 つのメソッドで書くと、Grid の layout を作る式が入るので、Grid を作らないアプリにも NativeAOT が Grid の layout のコードを残す。実装の下書きで測ると、`Row` で包んでも 115,200 バイト（実行ファイル）増え、そのうち Grid の layout が大半だった。そこで、書き換えは `LayoutAlgorithm` の仮想メソッド（容器の種類ごとに上書きする）にし、アプリが作らない容器の型のコードは落ちるようにする。直した後は、`Fluent.Button` の増分は 14,848 バイトだった（PR #950、Issue #952）（`docs/benchmarks/p02h1-alignment-size.md`）。`AlignContent`・`JustifyItems`・`JustifySelf`・`AlignSelf` と Block の揃えは、行 P02h に残す
- **子の渡し方:** `Column` と `Row` は `params ReadOnlySpan<Element>`（C# 13）で受け、配列を作らない。子は並びの順に付く。子を持たない `Column()` は、空の容器になる。別の木の `Element` を子に渡すと `ArgumentException`
- **Signal とノード:** §2.4 の Binding の層の `NodeProperty<T>` を、Signal をノードの 1 つのプロパティに結ぶ経路にする。`Bind` は、今の Scope が持つ Effect を 1 つ作る。Effect は Signal を読み、`NodeProperty<T>` の setter（`UiTree` の setter と同じ。等しい値なら何もしない）で書く。Effect は、batch を閉じたときに layout の前に流れ終わる（§2.2、§2.4）。Avalonia の `Bind(property, IObservable)` は `IDisposable` を返し、呼んだ人が後始末する（`Avalonia.Base/AvaloniaObject.cs` 446〜573 行目）。ここでは Effect を今の Scope が持つので、Scope の破棄で消える。記述子は手で書き、Source Generator は使わない（§2.4 は「使ってよい」）。もう 1 つの経路は、Effect の中で Signal を読み、要素の setter（`Background` など。同じく、等しい値なら何もしない）を呼ぶ形である。テーマの部品はこの形で、部品ごとに 1 つの Effect が見た目をまとめて書く（行 TH1、§13.2「部品がテーマに付いていく形」）
- **`TextBuilder` の 2 点（D2 のレビューで送った点）:**
  - 書いた内容が前回と同じかは、予備のバッファに書いてから `SequenceEqual` で比べて決める。違えば、文字の葉のバッファと入れ替え（文字の葉が書いたバッファを持ち、古いバッファを予備に返す）、`ChangeKind.TextContent` で無効化する。同じなら何もしない。予備のバッファは、足りないときだけ伸ばす（`.cursor/rules/perf.mdc`）
  - 予備のバッファは、文字の葉ごとではなく UI スレッドに 1 つ（`TextContext`）持つ（V1d の実装で、オーナーが決定）。文字の葉ごとに持つと、`TextBuilder` を使わない葉も参照 1 つ（8 バイト）大きくなり、V1a の受け入れ（文字の葉 1 つの最初の確保が §3.2「メモリ」の式と頭の和以下）が 1,560 バイト対 1,552 バイトで外れた。§3.2「メモリ」が作業用の配列を葉ごとに持たず `TextShaper` に 1 つ持つのと同じ扱いである。書いている間に別の書き手が始まったとき（根の関数の中で作る Effect はすぐ走る）は、その書き手が自分のバッファを持つ
  - `NodeTextWriterHandler` は ref struct にし、`ref NodeTextWriter` のフィールド（C# 11 の ref フィールド）で、元の書き手の位置を直接進める。値で受け取ると、補間文字列の部分を書いた長さが、書き手の写しにだけ残って失われる
  - `NodeTextWriter` は ref struct でない struct にする。ref フィールドは ref struct を指せない（CS9050）。中に span を持たないので、スタックに縛る必要も無い
  - 書く 3 つのメソッドは、`NodeTextWriter` のメンバーではなく `this ref NodeTextWriter` の拡張メソッドにする（V1d の実装で見つけた）。補間文字列ハンドラのコンストラクタは、メンバーの受け手（`[InterpolatedStringHandlerArgument("")]`）を `ref` で受け取れず、CS1620 になる。名前の付いた引数（`"writer"`）なら `ref` で受け取れる。3 つとも同じクラスの拡張メソッドに置く。span を受けるメソッドだけがメンバーだと、`$"..."` は string に変わってそちらに渡り、文字列を確保する
- **持ち主と外し方:** 要素を作ると、今の Scope の後始末に「木から外し、アリーナから解放し、ハンドラを捨てる」を登録する（`Scope.OnCleanup`）。Binding の Effect は、作った Scope が持つ（§2.3）。Scope を破棄すると、その Scope で作ったノード・ハンドラ・Effect が残らない。木の内部に、ノードとその部分木を親から外す `UiTree.Remove` を足す（親の layout の印を付け、部分木のノードを解放する）。公開の「外す」API は持たず、部分を作り直す `Show` と `For` が使う。Flutter は、要素を外すと `State.dispose` を呼ぶ（`widgets/framework.dart` の `Element.unmount` 4864〜4880 行目、`StatefulElement.unmount` 6041〜6043 行目）。GPUI は、エンティティを手放すとそのリスナーを外す（`gpui/src/app.rs` 2069〜2086 行目）。Avalonia は、木から外してもハンドラと Binding を外さない（`Avalonia.Base/Interactivity/Interactive.cs` 16 行目の `_eventHandlers` は外す経路が触らない）
- **ハンドラを動かす Scope（S9 で送った点）:** イベントのハンドラと Binding の Effect は、それを登録した Scope の中で動かす（`Scope.Run` と同じ意味）。ハンドラの中で作った Effect や後始末は、その Scope に入る。その Scope が破棄されていたとき（`Scope.Run` が `false` を返す場合）は、何もしない。`OnClick` と `On` の XML ドキュメントに、そう書く
  - 入力の配送は frame path にある（`.cursor/rules/perf.mdc`）ので、`Scope.Run(scope, () => handler(in e))` のようにイベントごとにクロージャを作らない（`in` の引数はラムダに捕まえられない）。`Scope` に internal の `TryEnter(ScopeRef scope, out ScopeRef previous)` と `Exit(ScopeRef previous)` を足す（`ScopeRef` は Core の中の `Handle<ScopeData>` の別名で、公開の `ScopeHandle` の中身）。`TryEnter` は `Scope.Run` と同じ検査（UI スレッド、計算中の Computed でない、破棄されていない）をして今の Scope を差し替え、`Scope.Run` もこの 2 つで書く。`WindowInput` は、ハンドラを呼ぶ前に `TryEnter` し、`finally` で `Exit` する（PR #336 のレビュー）
  - 登録した Scope は、ハンドラごとに持つ（`HandlerEntry` に `ScopeRef` を 1 つ）。部分を作り直す `Show` と `For` が入ると、あるノードに、そのノードを作った Scope とは別の Scope からハンドラを足すことがあるので、ノードに 1 つでは足りない。SolidJS の `runWithOwner` も、登録した時の持ち主で呼ぶ
- **部品ごとの Scope:** 部品の関数はふつうのメソッドで、部品ごとに Scope を作らない（SolidJS と同じ）。V1d で Scope を作るのは、ウィンドウの根だけである。行 MW1 で、すべての一番上の窓の根の上に、アプリの根の Scope を 1 つ置く（§6.0.1「Scope の持ち主とアプリの根」）。部分を作り直す `Show` と `For` が、その部分の Scope を作る。Reactive Context の `Provide`（下の「Reactive Context」）も、包んだ本体の Scope を作る
- **ウィンドウ:** `XylemApp.Run` は、ビルド時に選ばれた OS のホスト（§6.0）に、ウィンドウ（Windows は `Win32Window`）とレンダラ（`D3D11Renderer`）を組にして作らせる。窓の核（`WindowCore`、§6.0）が、フレーム（`WindowFrames`）、入力（`WindowInput`）、木（`UiTree`。`TextContext` は UI スレッドに 1 つ）、根のノード（`Box`）を作り、根の Scope の中で `root` を呼んで、その要素を根のノードに付ける。作る順は §6.0「作る順」に書く。ウィンドウの大きさと倍率は §6.1.1 のとおり。ウィンドウを閉じると、根の Scope を破棄する。最後のウィンドウを閉じたら、メッセージループを終えて戻る。行 MW1 で、窓を開く API、窓を閉じる順、終わり方のモード（macOS の既定は明示で終える）を足す（§6.0.1）。比べた 3 つの起動の形は、Avalonia の `AppBuilder.Configure<TApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args)`（`Avalonia.Desktop/AppBuilderDesktopExtensions.cs` 8 行目、`Avalonia.Controls/ApplicationLifetimes/ClassicDesktopStyleApplicationLifetime.cs` 282〜289 行目）、Flutter の `runApp(widget)`（`widgets/binding.dart` 1883〜1886 行目）、GPUI の `Application::run` と `open_window`（`gpui/src/app.rs` 249〜260・1500〜1504 行目）。V1d では、Platform が Rendering を参照しないので、つなぐ所を `XylemUI.Desktop` に置いた（Avalonia の Avalonia.Desktop と同じ）。行 PL1 で、窓とレンダラは OS のホストの中で組にし（Grill の 5 巡目でオーナーが決定、Issue #872）、`XylemUI.Desktop` は OS によらない起動（`XylemApp.Run` と、最後の窓を閉じたら終える数え方）だけを持つ。Windows では Platform.Windows が Rendering.D3D11 を参照する（Issue #877 の Grill でオーナーが決定、§6.0「ホストの選び方」）。配布のパッケージの形は行 C0 で決める
  - ウィンドウは、最初のフレームを Present してから見せる（Issue #907 でオーナーが決定）。Flutter の Windows のランナーと同じ形で、空のウィンドウや、暗いアプリの明るい題名の棒を見せない。順は §6.0「作る順」に書く。V1d の実装では、M1a の起動の場面（`XylemUI.E2E`）、Avalonia、GPUI と同じく、作ってすぐ、レンダラを作る前に見せていた（オーナーが決定）。その時に測った、最初のフレームの後に見せる版は、起動から中身が画面に出るまでが 40〜60 ms 長かった（`docs/benchmarks/v1d-components.md`）。行 TH1 で題名の棒と根の箱の背景をテーマが決めるようになり、先に見せると、暗いアプリでも明るい題名の棒が一瞬見える
  - 木の後ろの色は白にする。色を持たない文字は黒で描くので（`WindowFrames`）、Avalonia の明るいテーマのウィンドウと同じ白にした。テーマを使うアプリでは、テーマの根の箱の背景の色を使う。根の包みが `WindowSurface.SetBackdrop` でホストに知らせる（行 TH1、§13.2「テーマの鍵」の「根の箱」）
- **`Text` の既定:** 大きさは 14 論理画素で、Flutter の `kDefaultFontSize`（`painting/text_painter.dart` 41 行目）と同じ。Avalonia の既定は 12（`Avalonia.Controls/Documents/TextElement.cs` 37〜41 行目）、GPUI は 1 rem で 16（`gpui/src/style.rs` 493 行目、`gpui/src/window.rs` 2136 行目）。3 つの真ん中を、テーマの無いときの値にした（Grill の Q21 は Avalonia を 14 と誤って書き、オーナーが一次資料を見て 14 を選び直した）。言語は OS の UI の言語（ウィンドウの host が Windows の `GetUserPreferredUILanguages` の最初の言語を読み、`UiTree` に渡す。読めなければ "und"。`InvariantGlobalization` のもとでは `CultureInfo.CurrentUICulture` が OS の言語によらず不変のカルチャになるので、Grill の案の `CurrentUICulture` は使えない。V1d の実装で見つけた。行 LC1 からは、OS の一覧を全部読んで解決したロケールの言語を使い、ロケールが変わると整形し直す。アプリがロケールを 1 つも宣言しなければ、今と同じく OS の 1 番目の言語を使う。§4.11「ロケール」の「文字の既定の言語」、LC1 の Grill、Issue #825）、フォントは `FontRequest.Default`、行の高さはフォントの値（§3.2「行の高さ」）。色は持たず、祖先から受け継ぐ（§5.0「不透明度・変換・擬似状態」の「文字の色」）
- **容器が渡す文字のスタイル（行 TS1、Issue #960 の Grill でオーナーが決定）:** `FontSize`・`FontWeight`・`FontSlant`・`FontStretch`・`FontFamily`・`LineHeight` は、どの要素にも呼べる。文字の葉に呼べば、その葉の自分の値になる。ほかの要素（容器）に呼べば、その下の文字の葉の既定になる
  - **前の契約:** 行 TS1 の前は、`FontSize` は文字の葉でない要素で `InvalidOperationException` を投げた（`src/XylemUI.Core/Elements/ElementExtensions.cs` の非公開の補助 `TextStyle` が投げる）。太さと行の高さの setter は無かった。行 TS1 からは、どの要素でも投げず、容器では下の葉の既定として書く。`Language` だけは今のまま文字の葉にだけ効き、ほかの要素では投げる。言語は Reactive Context のロケールで渡すからである（§4.11）
  - **優先の順:** 葉の欄の値は、葉が自分で付けた値、最も近い祖先の容器の値、それより遠い容器の値、既定（上の「`Text` の既定」。大きさ 14 論理画素、`FontRequest.Default`、行の高さはフォントの値）の順に決まる。欄ごとに決めるので、太さだけを付けた容器の下の葉は、大きさをさらに上の容器から受け継ぐ。受け継ぎを断つ口（Flutter の `TextStyle.inherit: false`）は持たない。葉が自分で付けた欄は、その欄だけ受け継がない
  - **フォントの欄:** フォント（`FontRequest`）の 4 つの欄（ファミリー・太さ・傾き・幅）は、欄ごとに受け継ぐ。`FontFamily(null)` は「受け継がない」ではなく、OS の UI のフォントを自分の値として付ける
  - **行の高さは論理画素:** `LineHeight` は論理画素で受ける（Avalonia の `TextBlock.LineHeight` と同じ。Fluent のトークンの行の高さ（`FluentTextStyle.LineHeight`、論理画素）をそのまま渡せる）。中の `TextStyle.LineHeight` は今のまま大きさの倍率で、葉の大きさが決まった時に、論理画素の値を葉の大きさで割って求める（§3.2「容器が渡す文字のスタイル」）
  - **色:** 文字の色は、今のまま `Foreground`（`NodeVisual.Foreground`）で受け継ぐ（§5.0「文字の色」）。文字のスタイルの受け継ぎには入れない
  - **値の範囲とスレッド:** `FontSize` と `LineHeight` は、有限で 0 より大きくなければ `ArgumentOutOfRangeException` を投げる（今の `TextStyle.Validate` と同じ）。どれも UI スレッドから呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12。`UiThreadOnly` を付ける）
  - **割り当て:** setter は値を木の欄ごとの setter に直接渡し、デリゲートを作らない。今の `FontSize` は `style => style with { Size = size }` を非公開の補助に渡すので、呼ぶたびにクロージャを 1 つ割り当てる。行 TS1 でこれをやめる。等しい値なら何もしない（§3.2）
  - **比べた 3 つ:** Flutter の `DefaultTextStyle` は、部分木に文字のスタイルを置く（`packages/flutter/lib/src/widgets/text.dart` 55〜135 行目）。`Text.build` は、`DefaultTextStyle.of(context)` に自分のスタイルを重ねる（同 717〜720 行目）。Material は子を `AnimatedDefaultTextStyle` で包む（`packages/flutter/lib/src/material/material.dart` 476〜480 行目）。Avalonia は、`TextElement` の受け継ぐ添付プロパティで渡す（Avalonia 12.1.4 の `src/Avalonia.Controls/Documents/TextElement.cs` 20〜92 行目）。`TextBlock.LineHeight` は論理画素である（`src/Avalonia.Controls/TextBlock.cs` 81〜86 行目）。値が変わると、`ValueStore` が部分木を下り、自分の値を持つ要素で止まる（`src/Avalonia.Base/PropertyStore/ValueStore.cs` 656〜679 行目）。GPUI（zed v1.25.3）は、どの `div` にも `text_size`・`font_weight`・`line_height` を付けられ（`crates/gpui/src/styled.rs` 506〜541 行目）、描くたびに `with_text_style` の積み重ねで解く（`crates/gpui/src/window.rs` 4110〜4122 行目）。XylemUI は、API は GPUI と同じくどの要素にも付ける形にし、届け方は Avalonia と Flutter の形（値を変えた時に解いて書く）にした。フレームの経路には何も足さない
- **公開する型:** V1d で、`TextStyle`・`Rect`・`Size`・`PaintStyle`・`DrawFunc`・`NodeProperty<T>`・`ScopeHandle`（§2.3）、`NodeTextWriter`・`NodeTextWriterExtensions`・`NodeTextWriterHandler`、§7「ポインタの入力」の `PointerEvent`・`PointerEventKind`・`EventPhase`・`PointerButton`・`PointerButtons`・`KeyModifiers`・`PointerType`・`PointerHandler`・`CursorKind` を公開する。`UiTree`・`UiNode`・`LayoutStyle`・`Length`・`EdgeInsets`・`WindowFrames`・`WindowInput`・`PointerInput`・`IPointerPlatform` は internal のまま。行 P02h1（PR #954）で、揃えの値の enum `JustifyContent` と `AlignItems` を足して公開した（上の「容器の揃え」）。欄の型の `ContentAlignment`・`ItemAlignment` と、それを持つ `FlexProps`・`GridProps` は internal のまま。公開の境界（Platform と Rendering に何を見せるか）は行 C0 で決める（§2.9.1）
- **確かめ方:**
  - `samples/Counter`: `Column` に `Text`（`clicks: N`）と `Button`（自分で付けた背景・角丸・余白・ホバーと押下の見た目）を載せる
  - WARP: ボタンの中心の画素が、付けた背景の色になる（MoonBit 版の V1 と同じ到達点、§10.5）
  - 本物のウィンドウ: ボタンの中心に `WM_LBUTTONDOWN` と `WM_LBUTTONUP` を送ると、文字が `clicks: 1` になり、次のフレームで描かれる。変わらないフレームでは Present の回数が増えない
  - サンプルを NativeAOT で publish し、警告 0 で、1 つの実行ファイルで動く。大きさを記録する
  - 根の Scope を破棄すると、ノード・ハンドラ・Effect が残らない（アリーナの生きたノードの数、`ScopeTracker`）
  - Core: `Elements` の関数を今の木の外で呼ぶと投げる。`Bind` の Effect が Signal の変化を 1 回の batch で 1 回書く。`TextBuilder` の比べ（同じ内容なら無効化しない）と、補間文字列の長さ。描く関数の例外（§5.0）。割り当て 0: Signal で背景の色を変えるフレームと、`TextBuilder` で数を書き直すフレーム

**疑似状態（Hover / Pressed / Focused / Disabled / Open / DragOver）:** 疑似状態はノードの `PseudoState`（`UiNode.Pseudo`、§2.5）に持つビットフラグで表し、状態ごとに Signal を作らない。疑似状態ごとに変えられるのは **Paint 系のプロパティ（背景色・前景色・ボーダー色・不透明度・transform）だけ**で、サイズ・パディング・マージンなどレイアウトに影響する値は変えられない。これは型で強制する。`.Hovered()` 等が受け取る `PaintStyle` は Paint 系のプロパティしか持たない struct である。したがって疑似状態の変化は常に Paint dirty（`ChangeKind.Color` 相当）で済み、ホバーで Layout が走ることは構造的に起こらない。

```csharp
[Flags]
internal enum PseudoState : byte
{
    None = 0, Hovered = 1 << 0, Pressed = 1 << 1,
    // K1（§7「キーの入力とフォーカス」）
    Focused = 1 << 2,        // フォーカスしているノード
    FocusVisible = 1 << 3,   // Focused で、最後の入力がキーボード（輪を見せる）
    FocusWithin = 1 << 4,    // 自分か子孫が Focused
    Disabled = 1 << 5,       // 自分か祖先が Disabled（受け継いだ値。自分の印は NodeInput.Disabled）
    Open = 1 << 6,           // P02d4。開いているポップアップのアンカー（§7.3「アンカーの Open」）
    DragOver = 1 << 7,       // DD1。受けるドラッグが上にあるドロップ先（§7「ドラッグ＆ドロップ」）
}
// DragOver で byte の 8 ビットが埋まる。次に疑似状態を足す行は、PseudoState を ushort にする（UiNode の大きさを確かめる、§2.5）

public readonly record struct PaintStyle  // レイアウトに影響するプロパティは持たない
{
    public Paint? Background { get; init; }     // NodeVisual と同じ型（色かグラデーション）
    public Color? Foreground { get; init; }     // 文字の色。子の文字の葉が受け継ぐ（§5.0）
    public Paint? BorderPaint { get; init; }
    public float? Opacity { get; init; }        // 0〜1
    public Matrix3x2? Transform { get; init; }  // 原点はノードの中心
}
```

フラグの更新はポインタの入力の処理（§7「ポインタの入力」）が、直近に完成した表示リストのヒット領域を元に行い、その状態の `PaintStyle` を持つノードだけを Paint dirty にする。Hovered は当たったノードとその祖先に、Pressed は左ボタンで押したノードとその祖先に立つ。DisplayList 構築時に、基本のスタイルに Hovered、その上に Pressed の `PaintStyle` を重ねて解決する。その上に P02d4 の Open、DD1 の DragOver の順に重ね、K1 の 4 つは、さらにその上に FocusWithin、Focused、FocusVisible、Disabled の順で重ねる（後ほど強い。Disabled のノードは押せもフォーカスもしないので、Disabled の見た目が最後に勝つ）。Open を Pressed の上、フォーカスの 3 つの下に置くのは、開いている見た目の上に、フォーカスの輪がまだ出るようにするためである（P02d4 の Grill、Issue #588）。フラグの立て方は §7「キーの入力とフォーカス」に書く。値のある欄は下の値を置き換え、`null` の欄は下の値のまま残す（§5.0「不透明度・変換・擬似状態」、V1c の Grill）。V1c の前は `Background` と `BorderColor` が `Color?` だったが、`NodeVisual` の背景と枠線（`Paint?`）にグラデーションも重ねられるように同じ型にした。

**Reactive Context（形は RC1 の Grill でオーナーが決定、Issue #827）:** 親から子孫へ値を暗黙に渡すため、Scope ツリー（§2.3）に値を置く。値は、引いた時に**1度だけ** Scope の親をたどって探す静的な仕組みであり、Context の値自体が変わったときに子孫へ通知する仕組みは持たない。変化させたい値（テーマ、言語、OS の見た目等）は `IReadOnlySignal<T>` 自体を置き、子孫はその Signal を読む。テーマ切り替えは `IReadOnlySignal<FluentTheme>` の更新で実現する。密度は別の値として置かず、テーマの値の欄である（§13.2「テーマの土台」）。ロケールも同じ形で配る（§4.11）。行 RC1 で作った（`src/XylemUI.Core/Reactive/Context.cs`、Issue #838）。

```csharp
public sealed class Context<T>
{
    public Context();                                        // 既定値なし
    public Context(T defaultValue);                          // 既定値あり
    public Element Provide(T value, Func<Element> body);     // body を新しい子の Scope で実行し、その要素を返す
    public T Use();                                          // 近くに置かれた値、無ければ既定値、それも無ければ InvalidOperationException
    public bool TryUse([MaybeNullWhen(false)] out T value);  // Use と同じ順に引き、値も既定値も無ければ false。今の Scope が無ければ例外
}

// アプリの例: 設定の画面の見本だけを、別のロケールで出す
static class AppContexts
{
    public static readonly Context<IReadOnlySignal<Locale>> PreviewLocale = new();   // 既定値なし
}

static Element Settings(IReadOnlySignal<Locale> previewLocale) =>
    Column(Text("Settings"), AppContexts.PreviewLocale.Provide(previewLocale, () => Column(Preview())));

static Element Preview()
{
    // 作る時に 1 度だけ引き、シグナルを変数に取っておく（勧める形）。
    // Text(() => …) の中で Use() を呼んでも動くが、書き直すたびに引き直す
    IReadOnlySignal<Locale> locale = AppContexts.PreviewLocale.Use();
    return Text(() => Greeting(locale.Get()));   // Greeting はアプリの関数。ロケールが変わると、この文字だけが書き直される
}
```

- **鍵は文脈のオブジェクト:** 鍵は型ではなく、`Context<T>` の値にする。値を置く側と引く側は、`public static readonly Context<IReadOnlySignal<Locale>> Locale = new(…);` のように作った同じオブジェクトを使う。型を鍵にすると、同じ型の値を 2 つ置けない。たとえば前景の色と強調の色を、どちらも `IReadOnlySignal<Color>` で置くとぶつかる。Flutter は型を鍵にした表を持ち（Flutter 3.47.8 の `packages/flutter/lib/src/widgets/framework.dart` 5055 行目の `PersistentHashMap<Type, InheritedElement>`）、`Theme.of` は非公開の型 `_InheritedTheme` で引いてぶつかるのを避ける（`packages/flutter/lib/src/material/theme.dart` 123〜124 行目）。GPUI は、アプリ全体に型ごとに 1 つの値を持ち（zed v1.25.3 の `crates/gpui/src/app.rs` 871 行目の `globals_by_type`）、zed のテーマの一覧は非公開の型 `GlobalThemeRegistry` で包んで置く（`crates/theme/src/registry.rs` 44・60 行目）。Avalonia は、受け継ぐ値をプロパティのオブジェクトで引く（Avalonia 12.1.4 の `src/Avalonia.Controls/Documents/TextElement.cs` 37〜41 行目の `FontSizeProperty`）。XylemUI の鍵は、Avalonia のプロパティと同じく、オブジェクトそのものである。同じ鍵の値が重なったら、近い方（今の Scope に近い祖先で置いた値）が勝つ。Flutter も、子は親の表を受け継ぎ、`InheritedElement` が自分の型の項目を上書きする（`framework.dart` 5129〜5132・6272〜6277 行目）
- **値が無い時:** 鍵は既定値を持てる。`Use` は、近くに置かれた値があればそれを、無ければ鍵の既定値を返し、既定値も無ければ `InvalidOperationException` を投げる。例外にしない `TryUse` は、同じ順に引いて、値も既定値も無ければ `false` を返す。値がシグナルの鍵（ロケール、ロケールの表と 24 時間表示（§4.11、行 LC2）、OS の見た目、テーマ）は既定値を持たず、ウィンドウが根で必ず置く（Issue #838 の Grill でオーナーが決定。下の「テストとウィンドウ」）。`Signal.Create` は UI スレッドを求めるので（`src/XylemUI.Core/Reactive/Signal.cs` 16〜19 行目）、static の初期化子ではシグナルの既定値を作れない。既定値を遅れて作る口（`Context<T>(Func<T>)`）は足さない。遅れて作ったシグナルはプロセスに 1 つになり、ウィンドウの間でも、同じスレッドで走るヘッドレスのテストの間でも共有されて、あるテストの書き込みが次のテストに残るからである。そのため、ウィンドウの外（素の `Scope.Create` だけのテストなど）でこれらの鍵を `Use` すると、`InvalidOperationException` になる。Flutter のロケールも同じ形である。`Localizations.localeOf` は祖先が無ければ例外を投げ（デバッグでは `assert` の中で、リリースではその後の null の検査で。Flutter 3.47.8 の `packages/flutter/lib/src/widgets/localizations.dart` 561〜570 行目）、根の値は `WidgetsApp` が置く（`packages/flutter/lib/src/widgets/app.dart` 1838〜1846 行目）。GPUI のテーマは、アプリの初期化で置く（zed v1.25.3 の `crates/theme/src/theme.rs` 144 行目の `cx.set_global`）。既定値を持つ Flutter のテーマ（`theme.dart` 62 行目の `_kFallbackTheme`）と下の Avalonia のプロパティは、どちらも変わらないただの値である。比べた 3 つでは、Flutter の `dependOnInheritedWidgetOfExactType` は無ければ `null` を返し（`framework.dart` 5094〜5101 行目）、`Theme.of` はそこで既定のテーマを返す（`theme.dart` 122〜138 行目）。GPUI の `global` は無ければ panic し、`try_global` は `None` を返す（`app.rs` 2385〜2399 行目）。Avalonia のプロパティは既定値を持ち（`TextElement.cs` 40 行目の `defaultValue: 12`）、資源は親をたどって無ければ `false` を返す（`src/Avalonia.Base/Controls/ResourceNodeExtensions.cs` 83〜97 行目）
- **置き方は、本体を包む形だけ:** `Provide(value, body)` は、`body` を今の Scope の子の新しい Scope の中で実行し、その Scope に値を置き、`body` が返した要素を返す（`Locale.Provide(signal, () => Column(…))`）。値は、その Scope の中で作ったものだけに効く。文として書く形（`Locale.Provide(signal);` の後に子を作る）は採らない。同じ Scope で先に作った要素には効かず、書く順で結果が変わるからである。要素の拡張メソッドの形（`Column(…).Provide(Locale, signal)`）も採らない。要素を作った後に呼ぶので、子を作る時には値がまだ無く、子に届かない。`Provide` が作る Scope は、ほかの Scope と同じく、親の Scope と一緒に破棄される
- **ポップアップの中身は、宣言した場所の値を引く:** メニュー・ツールチップ・ダイアログ・Select の中身は、`.Menu()` などを呼んだ所に置かれた値を引く。ポップアップの層（§7.3）は木の上では別の所にあるが、Scope ツリーでは、呼んだ所の下にある。`PopupBlock.Create` は、呼んだ時の今の Scope の子にポップアップの Scope を作り（`src/XylemUI.Core/Popups/PopupBlock.cs` 89〜95 行目）、中身はその Scope の子の Scope で作る（同 279〜288 行目）。メニュー・サブメニュー・メニューバー・右クリックのメニュー・Select・ツールチップ・ダイアログは、どれも部品を作る時に `PopupBlock.Create` を呼ぶ（`src/XylemUI.Primitives/Menu.cs` 190 行目、`Select.cs` 100 行目、`Tooltip.cs` 113 行目、`Dialog.cs` 69 行目）。そのため、足す仕組みは無く、RC1 の実装はこれをテストで確かめる。Flutter の `OverlayPortal` も、オーバーレイに描く子が、自分を置いた場所と同じ `InheritedWidget`（`Theme` など）に頼れると書く（`packages/flutter/lib/src/widgets/overlay.dart` 1795〜1799 行目）。Avalonia のポップアップの根は、スタイルと資源を `Popup` から引く（`src/Avalonia.Controls/Primitives/PopupRoot.cs` 124 行目の `StylingParent => Parent`）
- **引ける所:** `Use` は、部品を作る時のほか、作った後でも、今の Scope がある所で引ける。イベントのハンドラは登録した Scope の中で動き（上の「ハンドラを動かす Scope」、`src/XylemUI.Core/Input/WindowInput.cs` 1194 行目、`src/XylemUI.Core/Input/ActionDispatch.cs` 262 行目の `Scope.TryEnter`）、Effect は、作った所の Scope の子である自分の Scope の中で動く（`src/XylemUI.Core/Reactive/Effect.cs` 138〜146 行目、`src/XylemUI.Core/Reactive/Scope.cs` 211 行目の `AllocateForEffect`）。どちらも、宣言した所から上をたどる。今の Scope が無い所（`await` の後の継続など、§2.3「`await` の後」）では、既定値を返さずに `InvalidOperationException` を投げる。既定値を返すと、祖先が別の値を置いていても既定値で動き、誤りに気づけないからである。`TryUse` も、今の Scope が無い所では `false` を返さずに同じ例外を投げる。`false` は「値も既定値も無い」ことだけを表し、Scope が無いのは呼び方の誤りだからである（PR #832 でオーナーが決定）。直し方は、`await` の前に `Scope.Current` を取っておき、`Scope.Run` の中で引くことである。今の Scope が無い所で作った Effect は、親の無い自分の Scope を持つ（`src/XylemUI.Core/Reactive/Scope.cs` 344〜351 行目）。その中の `Use` と `TryUse` も、同じ理由で同じ例外を投げる（Issue #838 の Grill でオーナーが決定）。その Effect の中で作った Scope と Effect から引く時も同じである。ただし、その Effect の中で `Provide` した値は、その中から引ける。例外にするのは、値が見つからなかった時だけである。中で置いた値は、祖先を見なくても正しく決まるからである。破棄された親の下で作った Scope と Effect（自分を破棄した Effect が、走っている間に作ったもの。同じ `Scope.cs` 344〜351 行目）も、属する所が無いので、同じ扱いにする（PR #839 でオーナーが決定）。ウィンドウの根の Scope も親を持たないが、こちらは正しい使い方なので、鍵の既定値を返す。この 2 つを見分ける印を Scope に持つ。行 MW1 からは、窓の根はアプリの根の Scope の子になり、親を持たない正しい Scope はアプリの根になるので、印はアプリの根に付ける（§6.0.1「Scope の持ち主とアプリの根」）。印で Scope の大きさが変わるかは、下の置き場所の 3 案と一緒に測る。**Computed の中では引けない**（同じ決定）。Computed が計算している間の `Use` と `TryUse` は、`Scope.Create` などと同じ検査（`Scope.cs` 336〜342 行目の `VerifyNotInComputed`）で `InvalidOperationException` を投げる。Computed は Scope を持たず（§2.2「Computed の所有」）、関数は読んだ側の Scope の下で走る（`src/XylemUI.Core/Reactive/Computed.cs` 163〜165 行目、`Computation.cs` 146〜152 行目）。Effect の再実行では、Effect が自分の Scope に入る前に Computed が計算し直され（`Effect.cs` 125 行目が 138〜139 行目より先）、結果はキャッシュされるので、引く値は最初に読んだ所で決まってしまう。使う側は、作る時にシグナルを引いて変数に取り、Computed の中ではそれを読む。Flutter は、引く所をいつも宣言した要素（`BuildContext`）に固定し、`initState` の中では例外にする（`framework.dart` 2417〜2420・6066〜6070 行目）。Avalonia の資源の束縛は、作った時のコントロールから引く（`ResourceNodeExtensions.cs` 194〜198 行目）。GPUI の値はアプリ全体に 1 つである。SolidJS は、memo を含む計算が作られた時の文脈を持ち、走る間は自分を所有者にするので、memo の中の `useContext` は宣言した所の値を引く（solid v1.9.16 の `packages/solid/src/reactive/signal.ts` 1457〜1458・1406・1223〜1228 行目）。XylemUI はこの形を採らない。Computed は Scope に持たれず、Scope が破棄された後も生きるので（§2.2「Computed の所有」）、作られた時の Scope を覚えても、引く先が無くなる場合がある。Computed ごとに欄が 1 つ増え、計算のたびに Scope の切り替えが入る（測っていない）。Scope の操作は Computed の中ではすでに例外であり、それと揃える。`Provide`・`Use`・`TryUse` は、ほかの公開の API と同じく UI スレッドで呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。鍵のコンストラクタは既定値を持つだけなので、static の初期化子がどのスレッドで走っても呼べる
- **値の置き場所（3 案を測って、Issue #838 でオーナーが決定）:** Scope ごとに、親から受け継いだ値のリストの頭を持つ。Scope を作る時に親の頭を写し、値を置いた Scope は、その前に自分の値をつなぐ。引く時は親をたどらず、リストを頭から見て、鍵が同じ最初の項目を返す。Flutter と SolidJS も、親から受け継いだものを各ノードが持ち、引く時に親をたどらない（上の `framework.dart` 5129〜5132・6272〜6277 行目、solid v1.9.16 の `signal.ts` 1457〜1458 行目）。あちらは表を写すが、XylemUI はリストを共有するので、Scope を作る時に写すのは頭 1 つである。リストの頭は、世代のない 4 バイトの番号で持つ。値の項目は、置いた Scope が破棄される時に解放され、その下の Scope はそれより先に破棄されるので、古い番号を引く Scope は残らない。リストが親の頭に着く前に終われば、不変条件の違反である。測った値（NativeAOT、`docs/benchmarks/rc1-context.md`）: 引く時間は、深さ 1・10・50・100 のどれでも約 8.8 ns で、鍵が 10 個置かれた下で最も遠い鍵を引くと約 14 ns になる（上で置かれた鍵の数に比例する）。`Provide` は割り当てない。**目標にしていた「値を置かない Scope は何も払わない」は満たしていない。** Scope 1 つは 96 → 104 バイトになり、値の無い Scope を作って捨てる時間は 58.1 → 63.7 ns になった。採らなかった 2 案は、親を 1 つずつ上がる形で、深さ 100 で 268 ns（Scope ごとにリストを持つ）と 405 ns（Scope には印だけを持ち、リストは別の表）だった。後者だけが Scope の大きさを変えない
- **メニューの文脈のノード:** メニューは、文脈のノード（§7「メニューの項目が動作を指す形」の「文脈のノードの持ち方」）を、Reactive Context で項目に渡す（行 RC1 で載せ替えた）。パネルを `Provide` で包み、項目とサブメニューは作る時に引く。この鍵では「値が無い」は「メニューの外」という正しい答えなので、属する所の無い Effect の中でも、値が無ければ例外にせず、メニューの外として読む（フレームワークの中だけの引き方 `TryUseInside`。PR #846 のレビューの意見を、オーナーが決定）。開いた後にパネルの中の `Show` や `For` が作った項目も、Scope のリストから同じ値を引く。載せ替える前は、パネルを作る間はスレッドごとの値で、開いた後はポップアップの根ごとの表で渡していた。メニューバーの場面（`menubar`）のフレームの割り当ては、載せ替えの前後で変わらない（メニューの間を動くフレームは 0 バイト、切り替えるフレームは 36,264 バイト。`docs/benchmarks/rc1-context.md`）
- **テストとウィンドウ:** テスト用の入口は足さない。テストは、アプリと同じ書き方で根の関数を包む（`HeadlessApp.StartAsync(() => FluentTheme.Current.Provide(sig, () => …))`）。テーマの根の包みは、`HeadlessOptions.RootWrapper` で渡す（行 TH1、§13.2「テーマの鍵」）。ウィンドウは、根でロケールと OS の見た目と、窓ごとの `WindowSurface` を置く（行 LC1 と TH1。§4.11「配り方」、§13.2「OS の見た目（Core）」と「根の箱」）。値がシグナルの鍵（上の「値が無い時」）を根で置く所は、デスクトップとヘッドレスの両方が使う窓の核の根（`src/XylemUI.Core/Platform/WindowCore.cs` 161〜211 行目の `Mount`。行 PL1 の前は `DesktopWindow` と `HeadlessApp` がそれぞれ `Mount` を持っていた）であり、テストはアプリと同じ値を引く。ウィンドウが置くには、鍵と値の型が `XylemUI.Desktop` と `XylemUI.Testing` から見える層に要る。ロケールと OS の見た目（`SystemAppearance`）は Core の型である。テーマの鍵と値の型（`FluentTheme`）は Theme.Fluent に置く。デスクトップの窓は、アプリが `[assembly: WindowTheme(typeof(FluentRoot))]` で選んだ時だけ、生成したモジュール初期化子が書いた根の包みを通して置き、ヘッドレスの窓は `HeadlessOptions.RootWrapper` の包みを通して置く（行 TH1、§13.2「テーマの鍵」。層を決めるのは行 TH1 だと PR #839 のレビューで決め、Issue #879 の Grill でオーナーが決定。包みの付け方は PR #882 のレビューの後、同じ Grill でオーナーが決定）

**ホットリロード:** 開発時の JIT 実行で .NET Hot Reload を使う。`[MetadataUpdateHandler]` で更新通知を受け取り、変更された型のメソッドから作られた部分木を作り直す（部分木を特定できない場合はウィンドウのルートから作り直す）。**保持されるのは、コンポーネント関数の外（アプリ側の状態オブジェクト等）で持っている Signal だけ**で、コンポーネント関数内のローカル Signal は作り直しで失われる。関数は1度しか実行されないため、ローカル変数を再実行をまたいで引き継ぐには Compose の位置メモ化のような仕組みが必要になり、v1 の対象外とする。入力中のフォームの内容を保ちたい場合は、その Signal を関数の外に置く。**見直し（Issue #54）:** ローカル状態を残さない理由が仕組みの規模で、要件と比べていない。Flutter のホットリロードは `State` を保ったまま差し替えるので、行 H1 で Flutter を基準に決め直す。

**MVVM との互換:** `INotifyPropertyChanged` や CommunityToolkit.Mvvm / ReactiveProperty との橋渡しは v1 では提供しない（D3 の Grill でオーナーが決定、Issue #441）。理由は 3 つある。§0 の要件に、MVVM も Avalonia からの移行も無い。比べた 3 つのうち Flutter と GPUI は MVVM の層を持たず、それぞれの状態の仕組みで書く（Flutter の `ChangeNotifier`、`packages/flutter/lib/src/foundation/change_notifier.dart` 139 行目。GPUI の `Entity` と `notify`、`crates/gpui/src/app/context.rs` 221 行目）。XylemUI では Signal がそれに当たる。利用者は公開の API だけでつなげる。`PropertyChanged` を購読し、受けた値で `Signal.Set` を呼べばよい（UI スレッドの外の通知は `IUiDispatcher.Post` を通す）。互換のパッケージは、v1.0 の後の行 MV1 で作る。

### 2.14 アニメーション（D7 の Grill、Issue #166）

要件 7（§1）の「補間状態保持、ジェスチャー追従、フレーム駆動」を、2 つの宣言の形で満たす。実装は行 AN1 で入れた。比べた相手は Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）で、3 つとも、アニメーションを UI スレッドで動かす仕組みを主に持つ。

**宣言の形:** 公開の型は `ElementExtensions.Transition`（§2.6 の一覧）、`Animation`、`Curve`、`ShowMotion` である。`NodeProperties` は、今あるプロパティの記述子（`NodeProperty<T>`、§2.13 のシグナルの結び付きが使う）で、`Transition` はそのうち描画の値のものだけを受け取る。`Animation`・`Curve`・`ShowMotion` のメンバーの形は AN1 で決め、§2.6 に足す。


- **遷移（implicit）:** ノードに `.Transition(NodeProperties.Background, TimeSpan.FromMilliseconds(83), Curve.DecelerateMid)` のように付ける。プロパティの値が変わると（シグナルの結び付きでも、疑似状態の `PaintStyle` でも）、今画面に出ている値から新しい値へ補間する。Avalonia の `Transitions`（12.1.4 の `src/Avalonia.Base/Animation/Animatable.cs` 171〜185 行目）と Flutter の `ImplicitlyAnimatedWidget`（3.47.8 の `packages/flutter/lib/src/widgets/implicit_animations.dart` 387〜406 行目）に当たる。WinUI のボタンのホバーの色（`BrushTransition` 83 ms）はこれで書く
- **外から動かすアニメーション（explicit）:** `Animation` は値を `IReadOnlySignal<float>` として出す。`Forward`・`Reverse`・`AnimateTo(target, duration, curve)`・値の直接の設定（ジェスチャーで追う）・`Fling(velocity, spring)`（バネ）を持つ。Flutter の `AnimationController`（`packages/flutter/lib/src/animation/animation_controller.dart` 470〜830 行目）、GPUI の `with_spring`（zed v1.25.3 の `crates/gpui/src/spring.rs` 13〜43 行目）に当たる。ドロワーを指で引いて離すと、値を直接動かした後に `Fling` で閉じるか開く（Flutter の `Drawer` と同じ）
- **キーフレーム**（Avalonia の `Animation` と `Cue`）は v1 に入れない。Fluent の部品が使うのは 1 区間の動きだけである（WinUI の `ToggleSwitch` も 83 ms の 1 区間）。要るようになったら行を足す

**動かせるプロパティ:** 遷移は描画の値だけを動かす（不透明度・変換・背景と枠の色・文字の色・角丸・影）。疑似状態は描画の値しか変えず、layout を無効にしない（§2.13、Invariant 14）ので、それと同じ範囲である。外から動かすアニメーションの値はただのシグナルなので、`Width` などの layout のプロパティにも結べる。そのときは毎フレーム layout をやり直す。3 つの比べた相手も、layout のプロパティを動かせ、費用は layout をやり直すかどうかで決まる。Flutter の `RenderConstrainedBox` は `markNeedsLayout`、不透明度は層だけを直す（`packages/flutter/lib/src/rendering/proxy_box.dart` 226〜233 行目、1052〜1066 行目）。Avalonia は `AffectsMeasure` と `AffectsRender` で分ける（`src/Avalonia.Base/Layout/Layoutable.cs` 146〜158 行目）。GPUI は毎フレーム要素を作り直す。layout を動かす費用は AN1 で測った（1,000 個の箱の列で、1 つの幅を動かすと layout の pass が 66〜70 µs、`docs/benchmarks/an1-animations.md`）。混ぜない値は、長さの半分で切り替える（AN1 の実装で決めた）: 片方がグラデーションのペイント、片方が無い影、内側と外側の影、片方が無い文字の色（無い文字の色は親から受け継ぐという意味で、透明ではない）。Avalonia の `BrushTransition` も、片方が無いブラシなど混ぜられないものは半分で切り替える（12.1.4 の `src/Avalonia.Base/Animation/Transitions/BrushTransition.cs` 21〜24 行目、63〜65 行目）。グラデーションは、Flutter（3.47.8 の `packages/flutter/lib/src/painting/gradient.dart` 332 行目の `Gradient.lerp`）と Avalonia（同じ版の `src/Avalonia.Base/Animation/Animators/GradientBrushAnimator.cs` 22 行目）が混ぜるが、XylemUI の `GradientBrush` は変えられないクラスなので、混ぜると毎フレーム新しいブラシを確保する（フレームの経路で確保しない決まり、`perf`）。確保せずに混ぜる形は、行 AN2 で決める。無いペイントは、もう片方の色の透明度 0 として混ぜるので、背景は浮かび上がり、消えていく。Flutter の `Color.lerp` も、片方が無ければ透明度だけを動かす（`engine/src/flutter/lib/ui/painting.dart` 424〜436 行目）。遷移の途中でノードが描かれなくなる（そのノードか祖先が `Hidden` になる）と、遷移は目標の値で終わり、一覧から外れる。

**スレッド:** アニメーションは UI スレッドだけで動かす。Flutter はアニメーションを UI の isolate で進め（`docs/about/The-Engine-architecture.md` 149〜180 行目）、GPUI も UI スレッドで動かす。Avalonia の Composition アニメーションは描画スレッドで動くが、描画スレッドの側にビジュアルの木を持つ別の層の仕組みである。XylemUI は木を 1 つだけ持って毎フレーム描き直す（§5.0.1）ので、描画スレッドに写しを持たない。

**フレームの時計:** 動いているアニメーション（遷移・外から動かすもの・`Show` の動き・選択のドラッグでのスクロール（§4.10））は、ウィンドウごとの一覧に入る。フレームの初め（layout の前）に、フレームの時刻（`WindowFrames.FrameTime`、`TimeProvider` から読む、§2.11）で一覧を進める。一覧に何かがある間だけ次のフレームを予約し、空になれば予約しない（§2.11 の「アニメーション実行中」）。Flutter の `Ticker` は動いている間だけフレームのコールバックを登録し直し（`packages/flutter/lib/src/scheduler/ticker.dart` 272〜304 行目）、Avalonia の時計は購読がある間だけ描画を予約し（`src/Avalonia.Base/Media/MediaContext.Clock.cs` 31〜42 行目）、GPUI は終わるまで `request_animation_frame` を呼ぶ（`crates/gpui/src/elements/animation.rs` 451〜469 行目）。3 つとも、時刻はフレームの時刻で、壁の時計ではない。`PumpAndSettle` は、この一覧が空になるまで回す（§12.2 の 2 つ目の項目）。

- **アニメーションの画像（行 IM1 の 3c、§5.0.4「アニメーション」の「進め方」）:** 一覧にいるのは、画素を差し替える 1 フレームの間だけである。フレームとフレームの間は、フレームの時間のタイマーで待つ。タイマーが鳴り、次の画素も届いていたら一覧に入り、そのフレームで画素をテクスチャに渡して一覧から出る。フレームの時間が 100 ms の画像は、1 秒に 10 回だけ UI のフレームを頼む
- **隠した窓と最小化した窓（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）:** 一覧に何かがあっても、フレームを回さない。フレームが要ることだけを覚え、窓が戻った最初のフレームが、その時刻で一覧を進める

**途中で目標が変わったとき:** 遷移は、今出ている値から新しい目標へ、長さを初めからにして進み直す。速度は引き継がない。Flutter の implicit アニメーションと Avalonia の Transition が同じ動きである（上の引用の行）。速度を引き継ぐのはバネだけで、`Fling` の途中で目標が変わっても、そのときの位置と速度から新しい目標へ向かう（GPUI の `SpringAnimationElement` と同じ）。

**カーブ:** Core に `Curve` を置く。3 次ベジェ（`Curve.CubicBezier(x1, y1, x2, y2)`）と、よく使う定数（`Linear`、`EaseInOut` など）を持つ。Fluent 2 の 9 つのカーブはどれも 3 次ベジェである（microsoft/fluentui のコミット `1f59fc2` の `packages/tokens/src/global/curves.ts` 4〜12 行目）。Fluent 2 の 8 つの長さ（50〜500 ms、同じコミットの `durations.ts` 4〜11 行目）と 9 つのカーブは、`XylemUI.Theme.Fluent` のトークンとして置く（§13.2）。

**動きを減らす設定:** OS の「動きを減らす」設定がオンのときは、新しく始まる動きを終わりの値まで飛ばし、フレームを予約しない。動いている途中で設定が変わっても、その動きは終わりまで進む（設定はめったに変わらない）。アニメーションの画像は扱いが違う。設定がオンの間は最初のフレームを出して止まり、再生の途中でオンになれば、出しているフレームで止まる。オフに戻れば続ける。無限に繰り返す画像には終わりが無く、「終わりまで進む」では止まらないためである（§5.0.4「アニメーション」の「止めるとき」、行 IM1 の 3c）。Windows は `SPI_GETCLIENTAREAANIMATION` を、アプリの段の OS の設定（§6.0「OS の設定」の `IPlatformSettings`）を作るときと、ホストのトップレベルの窓が `WM_SETTINGCHANGE` を受けるたびに読む。値はアプリの段に 1 つ持ち、変わったときだけ 1 回知らせる（Windows はトップレベルの窓ごとにこのメッセージを送るので、2 つ目からの窓が読み直しても値は変わらない）。行 PL1 の 5 つ目の実装の PR（Issue #945）までは、値を窓ごとに持っていた。GPUI の `reduce_motion`（`crates/gpui/src/app.rs` 1293〜1304 行目）、Fluent 2 の「no motion」の推奨（https://fluent2.microsoft.design/motion）、WCAG 2.3.3 に合わせる。

**`Show` の登場と退場:** `Show(when, render, motion: ShowMotion.Fade(duration, curve))` のように動きを渡す。`Show` は、部分の根のノードの「出ている度合い」（0〜1）を動かす。描画は、その度合いを根のノードの不透明度に掛け、`ShowMotion` のずれに (1 − 度合い) を掛けた分だけ位置を動かす。度合いは、使う人がそのノードに付けた不透明度や変換とは別に持つ。AN1 の実装で、D7 の「子の木を包むノード」から改めた。V3 で `Show` は包む箱を木に足さないと決めた（layout の親の直接の子にする、§2.7）ので、箱を足すと layout が変わるためである。プリセットは `ShowMotion.Fade` と `ShowMotion.FadeSlide(dx, dy)` で、呼ぶ人が長さとカーブを選ぶ。Fluent React の presence 部品（`Fade`・`Slide`、`visible` と `unmountOnExit`）と、Flutter の `AnimatedSwitcher`（既定はフェード、`packages/flutter/lib/src/widgets/animated_switcher.dart` 299〜359 行目）と同じ考え方である。退場の間は、§2.7 の決まりのとおり、子の木の購読を切って描画の状態を止める（`Exiting`、§11.5.1）。実装では部分の Scope を止める（`Scope.Pause`）。止めた Scope の下の Effect は、ソースが変わってもキューの中で溜められて走らず、Scope を再開すると（条件が true に戻ったとき）溜めた Effect のうちソースの変わったものが走る（§2.7「復帰時の初期同期プロトコル」）。止めた Scope が 1 つも無いときの費用は、Effect を走らせるたびの整数の比較 1 回である。度合いは `Show` 自身が動かすので、子の Effect は要らない。退場が終わってから、次の部分（`fallback`、無ければ空のノード）と差し替え、次の部分は度合い 0 から登場する。退場の途中で条件が true に戻れば、同じノードのまま、そのときの度合いから登場へ戻る（§2.7 の復帰の表）。登場はカーブを前へ、退場はカーブを後ろへ走らせる（Flutter の曲線つきアニメーションの reverse と同じ。EaseOut の退場は、ゆっくり始まって速く終わる）。動く長さは、`ShowMotion` の長さに残りの距離を掛けたものである。最初に作るときは登場を動かさない（Fluent の `appear` と同じく、既定は false）。

**テストとアロケーション:**

- 仮想の時計（`TestTime`、§12.2）で、アニメーションは決まった結果になる。`Pump(TimeSpan)` で途中の値を確かめられる
- 動いたまま終わったアニメーションは、予約したフレームとして残るので、`HeadlessApp.DisposeAsync` の終わりの検査で失敗になる。Flutter の「A Ticker was active at the end of the test」（`packages/flutter_test/lib/src/widget_tester.dart` 1042〜1063 行目）と同じである
- アニメーションの状態は、フレームの経路で確保しない形で持つ（`perf`）。§11.3 の Zero-Alloc のシナリオ 5（アニメーション 1 本の再生）は、`AnimationTests.SteadyState_RunningAnimationAndTransition_AllocatesNothing` で確かめる
- アニメーションの画像は、フレームの間をタイマーで待つ。無限に繰り返す画像のタイマーは残り続けるので、`HeadlessApp` の既定では再生せず、最初のフレームを出す（`HeadlessOptions.ImageAnimation`、既定は false、§5.0.4「アニメーション」の「ヘッドレス」）。再生を確かめるテストは、このスイッチを入れ、`Pump(TimeSpan)` でフレームの時間だけ進め、終わる前に画像を木から外す（行 IM1 の 3c）
- アニメーションの画像の再生の間、UI スレッドのアロケーションは 0。3c で、Core のテスト（§12.1 の層 2）が、偽の時計でタイマーを鳴らし、デコードの結果を渡して、フレームを繰り返す間のアロケーションを数える（§5.0.4「アニメーション」の「アロケーション」）

---

## 3. レイアウトエンジン：統一ボックスモデル（Taffy方式）

### 3.1 比較検討の結論

**D4 で要件だけで比べ直した（オーナー決定、Issue #104）。** 比べたのは、Flutter の箱の制約、Avalonia（WPF）の Measure / Arrange、CSS のサブセット（Block / Flex と §3.3 の Grid を 1 つのエンジンで扱う Taffy の方式。Chromium も同じ意味）、制約ベース（Auto Layout の元になった Cassowary）の 4 つ。Yoga も CSS の flexbox のサブセットなので、3 つ目に含めた。速さは L4 の実測（`docs/benchmarks/l4-layout.md`、10,101 ノード、同じ機械で交互）。

| 基準 | Flutter の箱の制約 | Avalonia の Measure / Arrange | CSS のサブセット（採用） | 制約ベース（Cassowary） |
| --- | --- | --- | --- | --- |
| 仕組み | 親が最小・最大を渡し、子は 1 回で大きさを返す | 親が使える大きさを渡し、子は望む大きさを返す。並べ方はパネルごと | 決まった寸法と軸ごとの使える空間を渡す。内容の大きさは別に問い合わせ、ノードに持つ | 一次の等式・不等式を、強さ（required / non-required）付きで解く |
| 最初の layout | 1,047 µs（葉 1 つに 1 回） | 5,398 µs | 3,082〜4,973 µs（葉 1 つに 3〜4 回） | 1 万ノードの実測は無い |
| 1 か所の変更 | 5.0 µs | 28.8 µs | 20.0〜38.0 µs | 解き直し 1 回 0.14〜0.66 ms（2001 年の論文の小さな例） |
| 幅の変更 | 466 µs | 379 µs（`StackPanel` は子を無限の幅で測る） | 597〜1,762 µs | — |
| 増分の再計算 | 境界は静的（`parentUsesSize` が偽、制約が tight、`sizedByParent`）。clean で制約が同じ子は早期に戻る | 大きさが測り直しても変わらなければ、親を無効にしない（`Layoutable.Measure` → `ChildDesiredSizeChanged`） | 計算された境界と読んだ印（§2.4.1）。計測のキャッシュ | 表を増分で更新する |
| 内容に合わせる大きさ | 1 回で答える方式の外。内容の大きさの問い合わせは高くつき（`table.dart` の `IntrinsicColumnWidth`）、深い木で 2 乗になりうる（`proxy_box.dart` の `IntrinsicWidth`） | パネルによる。`Grid` は内容に合わせる行と `*` の行が循環すると最大 5 回測り、2 回目の幅が広いとセルが切れる（`Grid.cs`） | 自動の最小サイズ、min-content / max-content / fit-content を CSS どおり | 制約で書く |
| 表現力 | `Row` は自動の最小サイズも shrink も持たない（はみ出す）。`Wrap` は伸縮しない。グリッドは同じ大きさのタイルだけ（`SliverGridDelegate`） | `StackPanel`・`Grid`（`*`、span）・`DockPanel`・`WrapPanel`。`StackPanel` は伸縮しない | flex の全部（wrap、伸縮、baseline、揃え、gap、`%`）と Grid（§3.3） | 任意の一次の関係 |
| 検証の基準 | Flutter の実装そのもの | WPF / Avalonia の実装そのもの | Chrome の結果（Taffy の XML テスト。L1 の範囲を全件突き合わせた） | 解ける系なら一意。強さと循環の扱いはアプリが決める |
| 予測しやすさ | Flutter の知識 | WPF / Avalonia の知識 | CSS の仕様と MDN。AI エージェントも広く学習している | 制約が曖昧なときに結果を予測しにくい |

速さの差は、意味の差から来る。Flutter が最初の layout と 1 か所の変更で速いのは、内容に合わせる処理（自動の最小サイズ、shrink）を 1 回で答える方式の外に出し、アプリが `Expanded` を書くか高くつく問い合わせを使うからである。1 回の計算の費用は、Flutter と XylemUI でどちらも約 100 ns だった。Avalonia も、内容に合わせる `Grid` では繰り返し測る。幅の変更で速いのは、`StackPanel` が伸縮しないからである。

**採用: CSS のサブセット（統一ボックスモデル、Taffy の方式）。** 理由:

- フレームの予算（§11.3 の Layout 2.0 ms）を満たし、同じ意味の GPUI（L4 の時点の比較は Taffy 0.9.0）より 2〜8 倍速く、Avalonia にも幅の変更を除いて速い（L4）。行 L9 で比べる相手を Zed が出荷する Taffy 0.13.0 にすると 1.4〜10.4 倍で、絶対配置の子の場面の最初の layout だけ Taffy が 7 % 速い（`docs/benchmarks/l9-taffy-0.13.md`）
- 正しさを外の正解（Chrome の結果）で確かめられるのは、この方式だけである
- 内容に合わせる大きさ（テキストが重ならない自動の最小サイズなど）を、既定の意味の中で扱える
- CSS の知識で、人も AI エージェントも結果を予測できる
- Flex / Grid / 絶対配置を 1 つのエンジンと 1 つの型階層（`LayoutStyle.Algorithm`）で扱え、§2.4 のノード構造とつながる

**採らないもの:**

- Flutter の箱の制約に切り替える: 最初の layout と 1 か所の変更では最も速いが、外の正解による検証を失い、内容に合わせる大きさを高くつく問い合わせに追い出す
- CSS のサブセットに加えて、Flutter の `Row` / `Column` に当たる簡単な並べ方を選べるようにする: 同じ見た目に 2 つの意味を持ち込み、予測しやすさを損なう。CSS でも `min-width: 0` を書けば計算は減る（L4 の S6b の意味の場面で、葉 1 つにつき 4 回から 3 回）
- Avalonia の Measure / Arrange: 並べ方がパネルごとに分かれ、内容に合わせる大きさの意味がパネルで違う。外の正解が無い
- ブラウザの CSS 全部: マージンの相殺・float・inline の流し込みなど、アプリの UI に要らない歴史的な挙動は、結果の予測しやすさを損なう（§3.2「ボックスモデルの意味論」）
- 制約ベース: 1 万ノード規模の実測が無く、制約が曖昧なとき（強さで解を決めるとき）に結果を予測しにくい

**取り入れるもの:** Avalonia の「子の大きさが測り直しても変わらなければ、親で止める」を、増分の再計算に足す（行 L5、オーナー決定）。L4 では、測っている場面（幅が変わる）に効かないとして外したが、文字を書き換えても大きさが変わらない、といったよくある変更に効く。

根拠のソース: Flutter 3.38.5 の `rendering/object.dart`・`flex.dart`・`box.dart`・`proxy_box.dart`・`table.dart`・`wrap.dart`・`sliver_grid.dart`。Avalonia の `Avalonia.Base/Layout/Layoutable.cs`・`LayoutManager.cs`、`Avalonia.Controls/StackPanel.cs`・`Grid.cs`。Chromium の `third_party/blink/renderer/core/layout`。Badros, Borning, Stuckey「The Cassowary Linear Arithmetic Constraint Solving Algorithm」（ACM TOCHI、2001）。

### 3.2 設計

`LayoutPass`本体は§2.4.1で定義済み（`SelfDirty || SubtreeDirty`でalgorithmを実行、LayoutRequestによる制約源、worklist、pass中再invalidation対策込み）。ここでは`LayoutStyle`の型と、algorithm に渡す入力を示す（L1 の Grill で決定、Issue #74）。値の名前と既定値は CSS に合わせる。

```csharp
public abstract record LayoutAlgorithm
{
    public sealed record Flex(FlexProps Props) : LayoutAlgorithm;
    public sealed record Grid(GridProps Props) : LayoutAlgorithm;
    public sealed record Block(BlockProps Props) : LayoutAlgorithm
    {
        public static readonly Block Instance = new(default(BlockProps));
    }

    internal virtual bool IsSizedByParent => false;
}

// フレックスの容器の性質。既定値は CSS の初期値
public readonly record struct FlexProps
{
    public FlexDirection Direction { get; init; }        // Row（既定）| Column | RowReverse | ColumnReverse
    public FlexWrap Wrap { get; init; }                  // NoWrap（既定）| Wrap | WrapReverse。Balance は行 L6
    public ContentAlignment JustifyContent { get; init; } // FlexStart（既定）| FlexEnd | Start | End | Center | SpaceBetween | SpaceAround | SpaceEvenly
    public ItemAlignment AlignItems { get; init; }       // Stretch（既定）| FlexStart | FlexEnd | Start | End | Center | Baseline
    public ContentAlignment AlignContent { get; init; }  // Stretch（既定）| FlexStart | FlexEnd | Start | End | Center | SpaceBetween | SpaceAround | SpaceEvenly
    public LengthPercentage ColumnGap { get; init; }     // 列と列の間。既定 0
    public LengthPercentage RowGap { get; init; }        // 行と行の間。既定 0
}

// ブロックの容器の性質（L1b の Grill で決定、Issue #88）。既定値は CSS の初期値
public readonly record struct BlockProps
{
    public ItemAlignment JustifyItems { get; init; }     // 子の横の揃え。Stretch（既定。normal と同じ）| Start | End | Center
    public ContentAlignment AlignContent { get; init; }  // 子のまとまり全体の縦の揃え。Normal（既定。上から積む）| Start | End | Center
}

// グリッドの容器の性質（P02f の Grill で決定、Issue #645）。既定値は CSS の初期値。トラックの並びは、作った配列をそのまま持ち、
// 同じ配列を渡し直したときだけ「変わらない」とする
public readonly record struct GridProps
{
    public ImmutableArray<GridTrack> Columns { get; init; }    // grid-template-columns と、その間の線の名前。空（既定）は明示の列なし
    public ImmutableArray<GridTrack> Rows { get; init; }       // grid-template-rows と、その間の線の名前
    public ImmutableArray<TrackSize> AutoColumns { get; init; } // grid-auto-columns。空（既定）は auto
    public ImmutableArray<TrackSize> AutoRows { get; init; }    // grid-auto-rows。空（既定）は auto
    public GridAutoFlow AutoFlow { get; init; }                // Row（既定）| Column | RowDense | ColumnDense
    public ItemAlignment JustifyItems { get; init; }           // 子のセルの中の横の揃え。Normal（既定。Stretch と同じ）| Start | End | Center | Stretch | Baseline
    public ItemAlignment AlignItems { get; init; }             // 子のセルの中の縦の揃え。値は JustifyItems と同じ
    public ContentAlignment JustifyContent { get; init; }      // トラック全体の横の揃え。Normal（既定。Stretch と同じで auto のトラックを伸ばす。Taffy 0.15.1 の `src/style/grid.rs` 270〜271 行目）| Start | End | Center | Stretch | SpaceBetween | SpaceAround | SpaceEvenly
    public ContentAlignment AlignContent { get; init; }        // トラック全体の縦の揃え。値は JustifyContent と同じ
    public LengthPercentage ColumnGap { get; init; }           // 列と列の間。既定 0
    public LengthPercentage RowGap { get; init; }              // 行と行の間。既定 0
}

// トラックの大きさ: Px | Percent | Fr | Auto | MinContent | MaxContent | FitContent(LengthPercentage) | MinMax(min, max)。
// GridTrack は、トラック 1 本（TrackSize）、繰り返し（Repeat: 回数か AutoFill | AutoFit と、トラックの並び）、線の名前（Line）のどれか

// 揃えの値には、あふれたときの揃え方を付けられる（CSS Box Alignment の safe / unsafe）。Safe は、はみ出すときに start に寄せる
// （L1b の Grill で決定）。付けないときは unsafe と同じ。self-start / self-end は子自身の書字の向きによるので P03b
// 欄の型は内部の 2 つで、キーワードとあふれたときの揃え方の組である（行 P02h1 の実装の PR #954 で、AlignItems と AlignContent から
// 名前を変えた。Issue #952 でオーナーが決定）
internal readonly record struct ItemAlignment(AlignItemsKeyword Keyword, bool Safe = false);       // 子をどこに置くか（*-items、*-self）
internal readonly record struct ContentAlignment(AlignContentKeyword Keyword, bool Safe = false);   // 空きをどう配るか（*-content）
internal enum AlignItemsKeyword : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Baseline, Stretch }
internal enum AlignContentKeyword : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Stretch, SpaceBetween, SpaceAround, SpaceEvenly }

// FlexProps と GridProps の JustifyContent と AlignItems は、公開の要素のメソッド .JustifyContent(value) と .AlignItems(value) で
// 書く（行 P02h1、§2.13「容器の揃え」）。呼ぶ側が渡すのは公開の enum で、メソッドは Safe = false の内部の値にして欄に書く。
// 公開の JustifyContent は AlignContentKeyword と、公開の AlignItems は AlignItemsKeyword と、同じ値を同じ順に持つ
public enum JustifyContent : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Stretch, SpaceBetween, SpaceAround, SpaceEvenly }   // → ContentAlignment
public enum AlignItems : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Baseline, Stretch }                                   // → ItemAlignment
// ほかの揃えの欄（AlignContent・JustifyItems、BlockProps の 2 つ、LayoutStyle の AlignSelf・JustifySelf）と safe は、
// 行 P02h まで部品だけが内部で書く

public struct LayoutStyle
{
    public LayoutAlgorithm Algorithm;
    public Position Position;                       // Relative（既定）| Absolute。絶対配置の基準は親（L2）
    public EdgeInsets<LengthPercentageAuto> Inset;  // top / right / bottom / left。Auto（既定）| Px | Percent（L2）
    public float AspectRatio;                       // 幅 ÷ 高さ。NaN（既定）なら持たない（L2）
    public bool Hidden;                             // display: none。部分木ごと場所を取らない（L2）
    public Length Width, Height;                    // Auto | Px | Percent | MinContent | MaxContent | FitContent | Stretch
    public Length MinWidth, MinHeight;              // Width と同じ種類（L3）。Auto: フレックスの子は自動の最小サイズ、それ以外は 0
    public Length MaxWidth, MaxHeight;              // Width と同じ種類（L3）。Auto: 上限なし
    public EdgeInsets<LengthPercentage> Padding;    // Px | Percent
    public EdgeInsets<LengthPercentage> Border;     // Px | Percent。レイアウトに効く幅だけ。色と角丸は描画（V1）
    public EdgeInsets<LengthPercentageAuto> Margin; // Px | Percent | Auto
    public float FlexGrow;                          // 既定 0
    public float FlexShrink;                        // 既定 1
    public Length FlexBasis;                        // Auto: 主軸のサイズ、それも Auto なら内容
    public ItemAlignment? AlignSelf;                // null（既定。親の AlignItems）| AlignItems の欄と同じ値
    public ItemAlignment? JustifySelf;              // ブロックの子の横の揃え。null（既定。親の JustifyItems）| Start | End | Center | Stretch
    public GridSpan GridColumn, GridRow;            // グリッドの子の置き場所（P02f）。始まりと終わりの線: Auto（既定）| 線の番号（1 から、負は末尾から）| Span(n) | 名前の線
    public Direction Direction;                     // Ltr | Rtl（P03b）
    public WritingMode WritingMode;                 // §8.3
}

// algorithm と計測関数に渡す入力（Taffy の LayoutInput と同じ分け方）。§2.4.1 の AvailableSpace を置き換える
internal readonly record struct LayoutInput(
    OptionalSize KnownDimensions,   // 親が決めた border box の寸法（幅・高さ、それぞれ任意）。計算された境界の条件は §2.4.1
    bool KnownWidthIsDefinite,      // 決まった幅が子の % の基準になるか。親が子自身の内容から決めた寸法は不定（Taffy の
    bool KnownHeightIsDefinite,     // known_dimensions_are_definite。CSS Flexbox §9.8）
    OptionalSize ParentSize,        // % の基準（親のコンテンツの箱）。不定の軸は値なし
    AvailableSpace Available,       // 軸ごとに Definite(px) | MinContent | MaxContent
    SizingMode SizingMode,          // InherentSize（自分のスタイルのサイズを使う）| ContentSize（使わない）
    RequestedAxis Axis);            // Horizontal | Vertical | Both（大きさを 1 軸だけ求めるとき）

// 計測関数（テキストなどの葉）が返すもの。ベースラインは baseline 揃えに使う。無ければ NaN
internal readonly record struct MeasureResult(Size Size, float FirstBaseline);

// 葉の内容の幅（L4 の Grill で決定、Issue #97）。Min は最も長い折り返せない並び（min-content）、Max は折り返さない幅
// （max-content）で、1 回の計算で両方を返す（Chromium の ComputeMinMaxSizes）。DependsOnHeight は、決まった高さで答えが
// 変わるか（aspect-ratio、縦書き）。knownHeight は決まった高さ、不定なら NaN
internal readonly record struct IntrinsicWidths(float Min, float Max, bool DependsOnHeight);
internal delegate IntrinsicWidths IntrinsicWidthsFunc(float knownHeight);
```

`LayoutAlgorithm.Flex` は S6b の `Flex(FlexDirection Direction)` を `Flex(FlexProps Props)` に置き換える。軸ごとの `Definite` / `MinContent` / `MaxContent` の型は Taffy と同じ `AvailableSpace` と呼び、S6b の同じ名前の型（4 つの float の最小・最大）は廃止する。Taffy のコードと見比べて読めるようにするため。長さの型は、使える場所で分ける。`Length` はサイズと basis と min / max（L3 から）、`LengthPercentageAuto` は margin と inset、`LengthPercentage` は padding と gap に使い、`padding: auto` のような書けない値をコンパイルの時点で止める。L1 では、min / max に内容の大きさ（`min-width: min-content` など）を書けなかった。GPUI が使う Taffy の `min_size` / `max_size` も `LengthPercentageAuto` で、Flutter と Avalonia の min / max も固定の値だけ。Chrome は持つが、Taffy の XML テストに使うものが無く期待値で確かめられないので、行 L3 に残した（Issue #83）。行 L3 で min / max を `Length` にし、期待値を Chrome から作って入れた（下の「L3 の方式」）。layout の実行と測るだけの実行の区別（Taffy の `RunMode`）は今の `commit` のままにする。型は `internal` のままで、公開の API は C0 で決める。

`LayoutAlgorithm` はスタイル設定時にだけ生成し、毎フレームは生成しないため record class でよい。

**ボックスモデルの意味論（CSS から持ち込まないもの）:** レイアウトはアプリ UI のための厳格なサブセットとし、CSS の歴史的な挙動は持ち込まない。人間にも AI エージェントにも結果を予測しやすくするためである。

- **マージンの相殺（margin collapsing）はしない。** 隣接する兄弟・親子のマージンは常に足し合わせる
- **float は持たない**
- **inline formatting context は持たない。** 文字の並びはテキストノードの内部（§4）だけで扱い、要素をテキストの行に流し込むことはしない。例外は、テキストのノードが自分の子として持つインラインオブジェクトで、テキストの行の中に、その子の大きさの空きを作って置く（§4.8、行 T13、D9 の Grill）。ブロックの要素がテキストの行に流れ込むこと（CSS の inline formatting context）はしない
- **`box-sizing` は常に border-box。** 指定したサイズはパディングとボーダーを含む
- Block は子を主軸方向に順に積むだけのアルゴリズムとし、Taffy の Block 相当からマージン相殺を除いたものにする

**Block / Flex の意味（L1 の Grill で決定、Issue #74）:** CSS（Chrome の結果）に合わせる。GPUI が使う Taffy も同じ意味で実装している。CSS から外すのは上の4つ（マージンの相殺・float・inline・content-box）と RTL（P03b）だけで、既定値も CSS の初期値にする。Flutter の `Row` / `Column`（既定は center 揃え、自動の最小サイズなし）には合わせない。Chrome の期待値をそのままテストの基準に使え、CSS を知っている人にも AI エージェントにも結果を予測しやすいため。

- **`Auto` の大きさ:** Block の子と、交差軸が `Stretch` のフレックスの子は、使える幅（交差軸の大きさ）すべて。それ以外は内容の大きさ。指定したサイズは border box（パディングを含む）
- **ボーダー:** padding と同じく内容の箱を内側へ狭め、指定したサイズ（border box）に含む。GPUI（Taffy）・Avalonia（`Border` の `BorderThickness`）・Flutter（`Container` が `BoxDecoration` のボーダーを padding として足す）も、ボーダーの幅がレイアウトに効く（Issue #80）
- **`%`:** サイズ・min / max・basis は、親のコンテンツの箱の同じ軸に対して。親のその軸が不定なら、サイズは `Auto`、min は 0、max は上限なしとして扱う。padding・border・margin は、上下も親の幅に対して（CSS）。gap は容器のコンテンツの箱の同じ軸に対して
- **`MinContent` / `MaxContent` / `FitContent`:** 内容の最小の大きさ（テキストなら最も長い折り返せない並び）、最大の大きさ（折り返さない幅）、`min(MaxContent, max(MinContent, 使える大きさ))`。`Stretch` は、使える大きさからマージンを引いた大きさ（CSS Sizing 4 の stretch-fit）。L3 から、min / max にも同じ種類を書ける。テキストの改行は T1 なので、それまでのテキストは MinContent も 1 行の幅
- **min / max:** すべてのノードに持つ。min と max がぶつかれば min が勝つ（CSS）
- **自動の最小サイズ:** フレックスの子の主軸の min が `Auto` なら、内容に基づく最小サイズ（CSS Flexbox §4.5）より縮まない。テキストが重ならない代わりに、省略記号で切るテキストには `MinWidth = Px(0)` を書く（GPUI の `min_w_0` と同じ）。スクロールする箱では 0（V2）
- **Block:** 子を上から順に積む。マージンは常に足し合わせる（相殺しない）。左右の `auto` のマージンは、残りの幅を分けて子を寄せる。`justify-self`（既定は親の `justify-items`）が `stretch` 以外なら、`auto` の幅は `fit-content` になり、子をその揃えで置く（`auto` のマージンが勝つ）。`align-content` が `normal` 以外なら、子のまとまり全体を 1 つとして縦に揃える（CSS Box Alignment §5.1）。`text-align` で子を寄せる古い挙動（`-webkit-left` など）は持ち込まない。Avalonia の `HorizontalAlignment`、Flutter の `Align` と `crossAxisAlignment` に当たる（L1b の Grill で決定、Issue #88）
- **Flex:** CSS Flexbox §9 の手順どおり。主軸の仮の大きさは `FlexBasis` → 主軸のサイズ → 内容。空きは `FlexGrow` の比で分け、はみ出しは `FlexShrink` × 仮の大きさの比で削り、min / max で止まった子を固定して解き直す。wrap・逆向き・`justify-content`・`align-items` / `align-self`・`align-content`・gap・`auto` のマージン・baseline 揃えも CSS どおり。ベースラインは計測関数の `FirstBaseline`、持たない子は CSS と同じく border box から合成する。容器のベースラインは、親が読むときに、それを決める子（Flex は CSS Flexbox §8.5 の項目、Block はベースラインを持つ最初の子）から求める。Flutter の `getDistanceToBaseline` と同じで、読むと読まれた子に印が付く（§2.4.1）。layout のたびに求めると、ベースラインを誰も読まない容器でも最初の子に印が付き、固定サイズの子が境界でなくなる（PR #91 のレビュー）
- **S6b からの変更:** S6b は交差軸を start 揃えだけにし、min / max を持たなかった。そのため `Auto` の高さの列に高さの上限がある制約を渡すと、shrink が働かず子が上限を越えてはみ出していた。L1a で直す

**テストの基準（L1 の Grill で決定）:** Taffy の XML テスト（`tests/xml`、Chrome が出した期待値、MIT）のうち、border-box・LTR で L1 の範囲に入るものを全件取り込み、xUnit で通す。テキストの葉は、Taffy と同じ Ahem 方式の計測関数（1 文字 10 px の正方形）をテストの側に持つ。外すもの（マージンの相殺を含む Block、L2 と V2 の機能）は理由をつけて1つのファイルに並べる。手で書くテストは、XylemUI 独自の部分（キャッシュ、増分の再計算）だけにする。増分の再計算には、寸法の決まった子の中の変更で兄弟や親が動く場面（自動の最小サイズ・wrap・baseline・内容の大きさの容器）と、親の測るだけの結果がキャッシュに当たった後に子の中身を変える場面を入れる。取り込むときは、Taffy のライセンスと取り込んだコミット（e82f526）を、テストデータのフォルダに置く。

**計測のキャッシュ（L1 の Grill で決定、L1a で測って N = 9、L4 で 4 にした、ノードの外の配列）:** layout の結果を1つと、測るだけの実行の結果を N 個持つ。問い合わせの種類（MinContent・MaxContent・確定した幅）が増えるので、1つでは、S6b で起きたように、種類の違う問い合わせが互いの結果を上書きし合う見込み。N は 1・2・4・9（Taffy は 9。最近使っていないものから上書きする）で、命中率・1か所の変更の時間・メモリ・`UiNode` の大きさと `TryGet`（コピー）の費用を測った表から、時間がそれ以上下がらない最小の数にする。項目を `UiNode` の中に持つ案と、別のアリーナに置く案を比べる。L1a の測定（`docs/benchmarks/l1a-layout.md`）で N = 9 にした（4 以下では、1か所の変更で計算し直しが 80 倍に増えた）。項目はノードの外の、スロットの番号で引く配列に置く（`UiTree.MeasuresOf`）。`UiNode` が 1,160 から 432 バイトになり、最初の layout と幅の変更が速かった。キーは `LayoutInput` とスタイル・子の構造・子孫の layout の版で、`ParentSize` は、そのノード自身のスタイルが `%` を使う軸だけ入れる（スタイルを設定したときにフラグを計算する。padding と margin の `%` は親の幅が基準なので幅の軸）。子の `%` はこのノードの大きさが基準で、このノードの入力が同じなら大きさも同じになるので要らない。Taffy（`cache.rs`、e82f526）は、計測の結果では `ParentSize` の幅を、layout の結果では両軸を、ノードのスタイルに依らずキーに入れる（PR #75 のレビューの後の Grill で決定。Taffy の部分は Issue #83 で事実に直した）。

**性能の受け入れ（L1 の Grill で決定、L1a の測定の後で決め直した）:** 比べる相手は、同じ機械・同じ場面で交互に測った Flutter・Avalonia・GPUI。場面は 10,101 ノード（列 1 → 行 100 → 葉 100）で、S6b の意味（フレックスの子の min を 0）・CSS の既定・`%` ありの 3 つ。測り方と表は `docs/benchmarks/l1a-layout.md`。(1) 意味が同じ GPUI のレイアウト（GPUI が使う版の Taffy）より、最初の layout・1か所の変更・幅の変更が、ばらつきを超えて遅くない。(2) 幅の変更が §11.3 の Layout の予算（2.0 ms）の内側。1 万ノードの最初の layout は、起動か大きな画面の切り替えにしか起きないのでフレームの予算に入れず、(1) で見る（起動の全体は M1b の 1 万の日本語テキストノードで測る）。(3) 定常状態のアロケーションが 0。L1a で 3 つとも満たした。最初の S6b の簡略な flex との比較は、CSS の手順の計算の回数（葉 1 つにつき 4〜9 回。Taffy も同じ）で満たせないので、比べる相手から外した。Flutter（XylemUI より、最初の layout が S6b の意味で約 3 倍・CSS の既定で約 6 倍速く、1か所の変更が約 5〜9 倍速い）と Avalonia（幅の変更が約 3〜6 倍速い）との差は、行 L4 で、CSS の結果を変えずに詰める（オーナー決定）。

**進め方（L1 の Grill で決定）:** L1a（`LayoutInput`・長さのすべての種類・min / max・`%`・ボーダー・自動の最小サイズ・キャッシュ・S6b の shrink の不具合、それに CSS の既定値の動き: `align-items: stretch`・`justify-content: flex-start`・`row` / `column`・`nowrap`）、L1b（既定値以外の値: wrap・`justify-content`・`align-*`・`align-self`・gap・baseline・逆向き・`auto` のマージン）の順。既定値の動きを L1a に入れるのは、既定の動きが CSS と合わないと Taffy の XML テストがほとんど通らないため（Issue #80）。Taffy の XML テストは使えるようになった分から通し、L1b で範囲の全件が通る。絶対配置・aspect-ratio・表示しないノードは L2、`flex-wrap: balance`（CSS Flexbox Level 2 の草案）は L6、`overflow` のレイアウトの意味（スクロールする箱の自動の最小サイズは 0、スクロールバーの幅）は V2。

**L3 の方式（L3 の Grill で決定、Issue #129。実装で直した点は Issue #133）:** 長さの残りを CSS どおりに入れる。crates.io の gpui 0.2.2 が固定する Taffy 0.9.0 の `Dimension` は長さ・`%`・`auto` だけで、どれも持たない。Zed が出荷する Taffy 0.13.0 は、`min-content`・`max-content`・`fit-content`・`fit-content(px / %)` を持ち、min / max にも書けるが、`stretch` は持たない（行 L9 で確かめた、`style/compact_length.rs`・`style/mod.rs`）。Taffy 0.15（clone）は、width / height と flex-basis の大きさのキーワードを解く処理（`resolve_sizing_keyword`）を持つので、期待値を作った版として読んで移植した。Taffy 0.15 の min / max は `LengthPercentageAuto` で、キーワードを持たない（L3 の Grill では持つと書いていたが、実装で読んで誤りとわかった）。min / max のキーワードの意味は、Chrome から作った期待値に合わせる。

- **min / max の内容の大きさと `Stretch`:** 入れる。幅では、内容の大きさ（子の内容を測る）と stretch-fit の大きさが、ブロック・フレックス・絶対配置のどこでも効く。高さの内容の大きさは、列のフレックスの主軸でだけ内容の高さになり、ブロック・行の交差軸・絶対配置では初期値（min は `auto`、max は上限なし）として扱う。折り返す行と列でも同じ。高さの `Stretch` はどこでも効く。解いた制限は、固定の制限と同じく aspect-ratio でもう一方の軸に移る（Chrome 155 の結果）。制限は親が子を測って解く。子の内容を読むので、固定の大きさでも構造の境界にしない。根は、layout の pass がウィンドウに対して解く。Taffy の XML テストに使うものが 0 件なので、期待値は Chrome から作る（36 件。折り返す行と列、aspect-ratio を持つノードの 6 件は PR #134 のレビューで足した）。Taffy の gentest（ChromeDriver で Chrome for Testing を動かし、HTML を開いて結果を XML に書く道具。clone の `scripts/gentest`）を作業用のフォルダに写し、XylemUI のテストの HTML だけを置いて動かす。HTML と作った XML は `tests/XylemUI.Core.Tests/Fixtures/XylemUI/` に置き、作り方の手順と Chrome の版（試しに作ったときは 155.0.8059.84）を同じフォルダに書く。Flutter は内容の幅に合わせる `IntrinsicWidth` を持つが、推測の layout を 1 回足すので高くつき、最悪で木の深さについて O(N²) になる（API ドキュメント）。XylemUI は内容の幅を 1 回の計算で求める（L4）ので、min / max に内容の大きさを書いても、問い合わせは増えない
- **`FitContent(長さ)` は入れない（実装で決め直した、オーナー決定）:** Chrome 155 は `width`・`max-width`・`flex-basis` の値として受け付けず、宣言ごと捨てる。MDN の互換データでも Chrome と Safari は未対応で、Firefox は設定フラグの後ろにあるだけ。外の正解で確かめられず、Flutter・Avalonia も持たない（`docs/design-decisions.md`）。GPUI は、crates.io の gpui 0.2.2 の Taffy 0.9.0 は持たないが、Zed が出荷する Taffy 0.13.0 は持つ（行 L9 で分かった）。それでも、期待値を確かめる外の正解が無いことは変わらないので、外したままにする（オーナー決定、Issue #139）。Taffy の実装をなぞって期待値を作ると、自分の写しと比べるテストになる
- **`Stretch`:** CSS どおり。Taffy の XML テスト 24 件を基準にする（実装では 14 件が通る。子のマージンが親の辺と接して Chrome が相殺する 4 件は、マージンを相殺しない設計（§3.2）により外した。float を使う 4 件は設計に float が無いので、`overflow` を使う 2 件は行 V2 を待つので外れる）。Avalonia の既定の `HorizontalAlignment.Stretch` と、Flutter の `double.infinity` の幅に当たる、場所いっぱいに広げる意味を、大きさとして書ける
- **`flex-basis: content` は行 V2:** Taffy の XML テストの 2 件（`flex_basis_content_row`・`flex_basis_content_column`）で確かめて入れる。L3 の Grill は、この 2 件が `overflow` も使うので V2 まで通せないとしたが、2 件とも `overflow` を使わない（Taffy の HTML の原本も同じ。V2 の Grill の調べ）。Taffy 0.13.0 には無く、main は主軸の大きさのプロパティを無視して max-content で測る（`style/compact_length.rs` 268・404 行目、`compute/flexbox.rs` 1009〜1013・1089〜1112 行目）
- **受け入れ:** スキップの理由が行 L3 の Taffy の XML テストが 0 件。Chrome から作ったテストが全件通る。L1a・L1b・L2 の場面の指標が、main と順番をそろえて測ってばらつきを超えて遅くならない。定常状態のアロケーション 0

**L2 の方式（L2 の Grill で決定、Issue #120）:** Taffy の XML テスト（Chrome の結果）のうち、L2 の機能だけを使う 204 件を基準にする（実装では 199 件が通る。親が `position: static` で、CSS の基準が親より外の祖先になる 3 件は下の決定により、マージンの相殺を見る 2 件はマージンを相殺しない設計（§3.2）により外した。PR #125、Issue #124）。L2 の機能とほかの行の機能（`overflow` の V2、右から左の P03b、Grid の P02f、`stretch` などの L3、balance の L6）を両方使う 28 件は、L2 の後もその行を待つ（PR #121 のレビューで、テストの属性を全部数えた）。

- **絶対配置の基準は親:** `Position.Absolute` の子は、いつも親の容器（padding box）を基準に置く。CSS の「最も近い positioned の祖先」はとらない。GPUI の Taffy（0.9.0 も、Zed が出荷する 0.13.0 も `container_size`。0.13.0 は行 L9 で確かめた）、Flutter（`Stack` の中の `Positioned`）、Avalonia（`Canvas`）がそろって親を基準にする。Taffy は 0.15 で、CSS どおり最も近い positioned の祖先を基準にする仕組み（`oof.rs`）に変わった。Taffy の XML テストは、ほとんどの箱が `position: relative` で親が基準になるので、親を基準にしても通る（基準が親より外になる 3 件を除く。上）。大きさと位置の決め方（insets で狭めた containing block、stretch-fit の大きさ、静的な位置）は、テストの期待値を作った Taffy 0.15 に合わせる（オーナー決定、L2 の実装）。祖先を基準にすると、祖先をたどる処理と、基準の祖先が変わったときの無効化が増え、それを要る理由が要件に無い。`Inset` は、絶対配置では基準からの距離、相対配置では layout の後の位置のずれ（ほかの子を動かさない）で、どちらも CSS どおり
- **絶対配置の子の中の変更:** 構造の境界にはせず、今の規則（§2.4.1）のまま伝える。親が両軸を決めた子（`left` と `right`、`top` と `bottom` の両方か、`Width` と `Height` がある子）は計算された境界になり、そうでない子の大きさの変化は親へ伝わって親を解き直す。子の大きさが変わると、`right`・`bottom` や揃えで決まる位置も変わるため。Flutter（`Stack` は子の大きさを使う）・Avalonia（`Canvas` は子の `DesiredSize` の変化で配置し直す）と同じ。L2 の実装で測ると、絶対配置の子の中の変更は Flutter の約 5 倍（10.3 µs と 2.0 µs。Avalonia 4.2 µs、Taffy 0.9.0 19.5 µs。当時の Flutter は 3.38.5 で、整数の µs で測っていた）で、差は子 1 つあたりの置き直しの費用だった（`docs/benchmarks/l2-layout.md`）。行 L7 で、clean で前回と同じ入力（容器の大きさ、border、2 つの静的な位置）を受ける子は、スタイルの解決もキャッシュの問い合わせもせずに、前回の大きさと位置を使うことにした（L7 の Grill、Issue #137）。子のスタイルと部分木は、変われば子に印が付くので、ほかに読むものは無い。前回の実行が子の内容を測っていたなら、測るときと同じく、内容を読んだ印を付け直す。Flutter の `RenderObject.layout`（`object.dart`、clean で制約が同じ子は `if (!_needsLayout && constraints == _constraints)` で戻る）と、Avalonia の `Layoutable.Arrange`（`Layoutable.cs`、`!IsArrangeValid || _previousArrange != rect` のときだけ配置する）と同じ考え方で、どちらも親は子をすべてたどる。絶対配置の子を境界にして、親は配置だけをやり直す案は採らない（`docs/design-decisions.md`）
- **表示しないノード:** `LayoutStyle.Hidden` は、アルゴリズムとは別のフラグ（Avalonia の `IsVisible` と同じ）。意味は CSS の `display: none` で、ノードと部分木は layout されず、場所を取らず、矩形は 0。表示に戻すと、元のアルゴリズムで layout する。切り替えは `SetStyle` なので、ノードと親に印が付く。表示するかどうかと layout の方式は、別々の Signal につなぐ別々の性質なので、方式の 1 つにしない（D3 の Grill、Issue #441）。保持する木の Avalonia（`IsVisible`、`src/Avalonia.Base/Layout/Layoutable.cs` 546・622〜624 行目）と Flutter（`Offstage`）も、表示を layout の部品と別に持つ。GPUI は `display` に `None` をまとめる（`crates/gpui/src/styled.rs` 59〜62 行目）が、スタイルをフレームごとに作り直すので、前の方式を保つ必要が無い。場所を取ったまま描かない形（CSS の `visibility: hidden`、GPUI の `Visibility::Hidden`、`style.rs` 339〜346 行目）は、別の性質 `Visibility`（`Visible`・`Hidden`）で持つ（行 L13、Issue #867。Grill の 4 巡目でオーナーが決定、Issue #868）。API は `.Visibility(Visibility.Hidden)` と、Signal を取る形である。`Visibility.Hidden` のノードは layout され、大きさも兄弟の位置も変わらない。ノードと部分木は描かれず、ポインタは後ろのノードに届き、フォーカスを受けず、Tab は飛ばし、a11y の木と `SelectionArea` の選択にも入らない。部分木の中でフォーカスを持つノードはフォーカスを失う（§7「外れた・隠れた・無効になった」）。子孫を `Visible` にしても見えない（GPUI と同じ: `crates/gpui/src/elements/div.rs` 2535 行目で、子を描く前に戻る。GPUI は、その前の 2533 行目でホバーのグループの処理だけは登録する。XylemUI は部分木のヒットをすべてやめるので、そこは違う。CSS は子孫が見せ直せる。Issue #867 の Grill でオーナーが決定）。隠れたノードが持つポインターのキャプチャと、隠れたノードを基準にしたポップアップは、場所を取らない `Hidden` と同じ扱いで、何もしない（同じ Grill）。印は `LayoutStyle` に置かず、入力の部分（`NodeInput`）に置くので、切り替えは layout を走らせず、描き直しの印だけを付ける。`UiNode.HidesSubtree` が 2 つの形（場所を取らない `Hidden` と、場所を取る `Visibility.Hidden`）をまとめて答える。Flutter の `Offstage` も場所を取らず、描画もヒットテストもしないが、子の layout は続ける（API ドキュメント: "lays the child out as if it was in the tree" "without painting anything" "without taking any room in the parent"）。`Hidden` は部分木ごと layout しない。L2 が決めるのは layout の意味だけで、描画とヒットテストで `Hidden` の部分木を飛ばすのは、木を描画とヒットテストに通す行 V1 で入れる（今は木を描画もヒットテストもしない）
- **aspect-ratio:** CSS どおり（自動の大きさの軸を、もう一方の軸と比から決める。min / max と自動の最小サイズにも効く）。Flutter の `AspectRatio` はウィジェットで、制約の中で最大の大きさを取るので、意味が違う
- **`flex-wrap: balance` は行 L6:** CSS Flexbox Level 2 の草案で、Chrome は実験的な実装。Flutter（`Wrap`）・Avalonia（`WrapPanel`）・GPUI（Taffy の `FlexWrap` は、0.9.0 も Zed が出荷する 0.13.0 も NoWrap・Wrap・WrapReverse だけ）のどれも持たない。Taffy は 0.14.0 から持つ（`flexbox_balance` の機能、CHANGELOG の #1105）が、GPUI はその版を使っていない。草案のうちに入れると、仕様が変わったときに作り直す
- **受け入れ:** スキップの理由が行 L2 の Taffy の XML テストが 0 件になる（L2 の機能だけを使う 204 件が通り、ほかの行も待つ 28 件は理由がその行になる）。`Hidden` を切り替えたときの再 layout（部分木の矩形が 0 になり、兄弟が詰まる。表示に戻すと元に戻る）のテスト。L1a・L1b の場面の指標（最初の layout・1 か所の変更・内容の変更・幅の変更）が、main と順番をそろえて測ってばらつきを超えて遅くならない。定常状態のアロケーション 0（絶対配置の子と表示しないノードを含む木で）。比較に、絶対配置の子の中の変更の場面を足し、Flutter（`Stack`）・Avalonia（`Canvas`）・GPUI（Taffy 0.9.0）でも測る（GPUI は PR #125 のオーナーの指摘で足した）

**L1b の受け入れ（L1b の Grill で決定、Issue #88）:** L1a の比較に wrap の場面（1 万個の 10 × 10 の箱を、幅の決まった容器で折り返す。Flutter `Wrap`、Avalonia `WrapPanel`、GPUI の Taffy 0.9.0 の `flex-wrap`）を足す。wrap の場面の受け入れは L1a と同じ 3 つで、GPUI のレイアウト（Taffy 0.9.0、同じ CSS の意味で比べられる相手）よりばらつきを超えて遅くない、幅の変更が 2.0 ms の内側、定常状態のアロケーション 0。wrap の場面は L1a に無いので、L1a からの変化は比べない。L1a の 3 つの場面は、L1a のコミットと交互に測って悪くならないこと。L1b では 1 か所の変更の 4 つの項目が 4〜8 % 遅くなり、オーナーの判断で受け入れて行 L4 に回した（PR #91、`docs/benchmarks/l1b-layout.md`）。Flutter と Avalonia との差は行 L4。`safe` / `unsafe` は Flutter・Avalonia・Taffy 0.9.0 に無い（0.9.0 の `AlignItems` は Start・End・FlexStart・FlexEnd・Center・Baseline・Stretch）が、CSS どおりの意味にそろえる L1 の決定に従って入れる。Zed が出荷する Taffy 0.13.0 は持つ（`AlignmentSafety`、行 L9 で確かめた）。

**L4 の方式（L4 の Grill で決定、Issue #97）:** CSS の結果を変えずに、計算の回数と、1 つの子の変更で親の flex を解き直す費用を減らす。L1a の場面の葉 1 つの計算は、S6b の意味で 4 回（幅の max-content を、交差軸の空間だけ違えて 2 回、高さ、本番）、CSS の既定で 9 回（幅を交差軸の 3 つの状況 × min / max の 6 回、高さを 2 回、本番）だった。

- **内容の幅（Chromium の方式）:** ノードの内容の幅の最小と最大を、1 回の計算で求める（Chromium の `ComputeMinMaxSizes`）。葉は `IntrinsicWidthsFunc` が返す。テキストは整形の結果から、最長の語の幅と 1 行の幅を一度に出せる。Block と Flex は、子の内容の幅から自分の内容の幅を 1 回の走査で求める。結果は、交差軸の大きさに依存しない限りノードに 1 つだけ持ち（Chromium の `intrinsic_logical_widths_`）、ノードが dirty になったら捨てる。依存すると計測関数か子が申告したときだけ、決まった高さごとに持つ（Chromium の `min_max_sizes_cache_`）。行の flex の基準の大きさ（max-content）と自動の最小サイズ（min-content）、Block の内容に基づく幅、`MinContent` / `MaxContent` / `FitContent` の幅は、ここから読む。高さ（列の主軸など）は今までどおり計測と layout で求める（Chromium もブロック方向は `Layout`）。計測関数は、今の `MeasureFunc`（大きさとベースライン）と、内容の幅の `IntrinsicWidthsFunc` の 2 つに分ける。1 つの関数が 2 つの意味の結果を返さないため
- **2 乗にならない理由:** Flutter の内容の大きさの問い合わせは、(種類, 交差軸の大きさ) をキーにしたキャッシュ（`box.dart` の `_cachedIntrinsicDimensions`）で、入れ子の各段が違う大きさで問い合わせると計算し直す。`IntrinsicWidth` の試しの layout と合わせて、深い木で 2 乗になりうる（`proxy_box.dart`）。L1 の Grill はこれを理由に、制約の方式として却下した。依存しない限り 1 つだけ持つ方式は、1 回の変更で各ノードを 1 回だけ計算する
- **1 か所の変更:** Flutter と Chromium と同じく、親の flex を解き直す。変わっていない子の確認を安くする。Flutter は、clean で制約が同じ子から早期に戻る（`object.dart` の `layout`、double 4 つの比較）。XylemUI は次の 3 つで、問い合わせの費用と回数を減らした（Issue #101）。(1) 保存したキーと今の入力を、キーを作らずに直接比べる。(2) `%` を使わないスタイルは、設定したときに長さを px に解いてノードに持つ（`LayoutState.Box`。どの親の下でも同じ値なので）。(3) 項目の基準の大きさと内容に基づく最小（CSS Flexbox §9.2.3、§4.5）は、前回の容器の実行の結果を、項目の計測のキャッシュに持つ（`FlexBaseMemo`。測るだけの実行と layout の実行で 1 つずつ。容器は 1 回の pass で両方を違う入力で受けるので、1 つでは互いに上書きし合った）。手順が読む容器の値（スタイルの版、交差軸の大きさと空間、内容を測るときの主軸の種類、項目が `%` か内容のキーワードを使うときだけ主軸の大きさ、項目が `%` を使うときは内容の箱の幅。行の幅は、決まっていても確定していないことがあり、そのときは主軸の大きさに入らない。PR #103 のレビュー）が同じなら、項目に問い合わせずに使い、前回内容を読んでいたなら読んだ印を付け直す。項目を dirty にすると計測のキャッシュと一緒に捨てる。Chromium と Flutter は、親の側で項目の途中の結果を持たない（オーナー決定、L4 の Grill の Q6）。子の大きさが変わらなかったときに親を解き直さない仕組みは、測っている場面（幅が変わる）に効かないので L4 では入れず、D4 で Avalonia の方式として取り入れて行 L5 に回した（§3.1）
- **計測のキャッシュ:** 数を 9 から 4 にする（オーナー決定、L4 で決め直した）。内容の幅で、葉の幅の計測がキャッシュを通らなくなったので、4 で計算の回数が変わらない（L1a の 4 つの場面とも同じ回数）。1 ノードが 760 から 360 バイト、10,101 ノードの木で 12.5 から 5.9 MB（基準の大きさの引き継ぎを足して 456 バイト、7.5 MB）。2 では幅の変更が 3 倍遅くなった。初めて保存するときに確保する案（Chromium の `measure_cache_`）は、この場面で測られるノードが 10,100 あり 7.8 MB にしか減らず、間接参照と layout の中での確保で最初の layout が 15〜48 % 遅くなったので採らない。測られないノードが多い木を測る場面ができたら決め直す
- **受け入れ:** 指標（最初の layout・1か所の変更・幅の変更、L1a の 3 つの場面と wrap の場面）ごとに、Flutter・Avalonia・GPUI のうち最も速いものと、ばらつきの中で同等を目標にする。届かない指標は、CSS の手順で避けられない計算の回数と 1 回の費用で説明できるときだけ受け入れる（オーナー決定）。Flutter の `Row` は自動の最小サイズも shrink も持たないので、同じ計算をしていない。L1a と L1b の受け入れ（GPUI より遅くない、幅の変更が 2.0 ms の内側、定常状態のアロケーション 0）は保つ

テキストノードは4章の`MeasureText`をBlock/Flexの葉ノードとして利用する。スクロールする箱は、CSS の `overflow` の意味で扱う（§3.4.1「スクロールする箱」、V2 の Grill）。

**Width-for-Height問題とテキスト計測キャッシュ**: Flexboxのmin-content/max-content計算では、幅が確定する前に複数回サイズ計測が走りうる。テキストは「幅が決まるまで高さが確定しない」強い非線形性を持つため、`MeasureText`（§4.3、BiDi解析+HarfBuzzシェーピングを含む）が同一フレーム内で複数回呼ばれるとボトルネックになる。これを避けるため、シェーピング結果と改行位置計算を分離した2段階キャッシュにする。

```csharp
internal sealed class ShapedTextCache
{
    public bool Valid;                             // 内容かスタイルが変わると false。配列は残して使い回す
    public ShapingResult? Result;                  // §4.1 Pass1。幅に依存しない。空の内容では null
    public float MinWidth, MaxWidth;               // 内容の幅
    public LineMetrics EmptyLine;                  // 空の内容の 1 行
}

internal sealed class LineBreakCache
{
    // §4.1。幅ごとに 4 つまで。超えたら、確定した幅の項目を除いて最も古いものを上書きする（下の「文字の葉」）
    private LineBreakEntry?[] _entries;            // 初めて使うときに作り、使い回す
    private Widths _widths;                        // 鍵（InlineArray(4)）。MinContent は最小の内容の幅に、
                                                   // 最大の内容の幅以上と MaxContent は +∞ に置き換えてから引く
    private Stamps _used;                          // 最後に使った時（最も古いものを探す）
    private Sizes _sizes;                          // 行が作る大きさと最初のベースライン（MeasureResult）
    public int Committed = -1;                     // layout の確定で使った項目。-1 は無し
}

internal sealed class LineBreakEntry
{
    public float Width;
    public readonly LineBreakResult Lines = new(); // Pass1
    public readonly LineLayoutResult Layout = new(); // Pass2
}
```

テキスト内容が変わった場合は`ShapedTextCache`ごと無効化、幅制約だけが変わった場合は`LineBreakCache`のみ再計算する。`MeasureText`（§4.3）は Signal を読まない。入力は UiNode に既に書き込まれたテキスト（`TextLeaf.Buffer` の `ReadOnlySpan<char>`）と `TextStyle`。

**文字の葉（V1a の Grill でオーナーが決定、Issue #296）:** 文字の葉は、上の 2 段のキャッシュを持ち、T1 の整形と折り返し（§4.1）で自分を測る葉である。

```csharp
public readonly record struct TextStyle(
    FontRequest Font,       // §4.5
    float Size,             // 論理ピクセルの em の大きさ。有限で 0 より大きい
    TextLanguage Language,  // 漢字の字形とフォールバックを選ぶ（§4.5）
    float LineHeight);      // 行の高さの倍率（大きさに掛ける）。NaN はフォントの値。指定するなら有限で 0 より大きい

internal sealed class TextContext          // UI スレッドに 1 つ。各 UiTree に渡す
{
    public TextContext(IFontProvider fonts);
    // TextShaper と LineBreaker を持つ。フォントは IFontProvider が持ち、開いたままにする（§4.5）
}

internal sealed class TextLeaf             // 文字の葉だけが持つ。ほかのノードの UiNode.Text は null
{
    public char[]? Buffer;                 // SetContent が写す。使い回し、足りないときだけ広げる。空の葉は null
    public int Length;                     // UTF-16 コード単位
    public TextStyle Style;
    public ShapedTextCache? Shaped;        // 初めて測るときに作る
    public LineBreakCache? LineBreaks;     // 同上
    public bool SetContent(ReadOnlySpan<char> text);  // 写して、内容が変わったら 2 段のキャッシュを捨てて true を返す
}

// UiTree（internal）
public UiTree(TextContext? text = null);
public NodeHandle CreateTextNode(LayoutStyle style, TextStyle textStyle);   // TextContext の無い木では InvalidOperationException
public void SetText(NodeHandle node, ReadOnlySpan<char> text);             // SetContent が true なら layout の dirty にする。文字の葉でなければ InvalidOperationException
public void SetTextStyle(NodeHandle node, TextStyle style);
```

- **`TextStyle` の欄（V1a、D3 で改めた）:** フォントの指定・大きさ・言語・行の高さの倍率を持つ。V1a では色を持たせなかった。色は描画の状態で、`TextLeaf.Color` に持ち、持たない文字の葉は祖先の `NodeVisual.Foreground` を受け継ぐ（§5.0「描画の段とフレームの駆動」、V1b・V1c）。比べた 3 つは、色も同じ型に入れる（Flutter 3.47.8 の `TextStyle.color`、`text_style.dart` 544 行目。Avalonia 12.1.4 の `TextRunProperties.ForegroundBrush`、`TextRunProperties.cs` 35 行目。GPUI（zed v1.25.3）の `TextStyle.color`、`style.rs` 438〜440 行目）。**決め直し（D3 の Grill、Issue #441）:** 公開の `TextStyle` に `Color?`（null は受け継ぐ）を足す。比べた 3 つと形を揃え、色を持つ公開の `SpanStyle`（§4.8）とも揃える。中では、layout の鍵（今の欄）と色に分けて持ち、`SetTextStyle` は鍵が変われば layout の印を、色だけが変われば描画の印（`ChangeKind.Color`）を付ける。色だけの変更で layout をし直さないのは、比べた相手より良い。Avalonia の `TextBlock` は前景を変えると整形と測り直しをし（`src/Avalonia.Controls/TextBlock.cs` 948〜950 行目）、Flutter は描画の印だけを付けるが、描くときに段落を同じ幅で組み直す（`painting/text_painter.dart` 1335〜1348 行目）。前に挙げた理由（欄ごとの比べの費用）は測っていなかった。行 T15 で入れ、比べの費用を測る。 1 つの文章の中の範囲ごとのスタイルは、行 D9 で決める。`ShapingResult.Shape` は run の並びを受け取るので、範囲ごとのフォントは後から足せる。`Size` と `LineHeight` が範囲の外なら、`CreateTextNode` と `SetTextStyle` が `ArgumentOutOfRangeException` を投げる。フォント・大きさ・行の高さは、行 TS1 から祖先の容器から受け継ぐ（下の「容器が渡す文字のスタイル」）。行 TS1 は行 T15 の前に入れる（Issue #960 の Grill でオーナーが決定）
  - **行 T15 の形（Issue #979 の Grill でオーナーが決定）:**
    - **公開の形:** `Color? Color = null` を最後の省ける引数に足す（`record struct TextStyle(FontRequest Font, float Size, TextLanguage Language, float LineHeight, Color? Color = null)`）。`new TextStyle(f, s, l, lh)` と `with` は今のまま使える
    - **中の持ち方:** 文字の葉は、書体・大きさ・言語・行の高さだけを持つ internal の layout の鍵の型を持つ。公開の `TextStyle.Color` は、今の `TextLeaf.Color` に入る。葉の色を書く口（`TextStyle` を丸ごと置く `SetTextStyle`、文字の葉の `Foreground` が呼ぶ `SetTextColor`）は、どれも同じ `TextLeaf.Color` に書くので、後に書いた値が効く（`SetTextStyle` の `Color` が null なら、葉の色を受け継ぐ形に戻す）。`TextLayout.SetStyle` に色だけが違うスタイルを渡した時も、鍵が同じなので、整形と折り返しのキャッシュを捨てない。行 TS1 の `InheritedTextStyle.Resolve` は鍵の型を返し、色は今のまま文字のスタイルの受け継ぎに入れない（下の「容器が渡す文字のスタイル」）。公開の型の等しさは変えない。GPUI も、型は色を持ち、行のレイアウトのキャッシュの鍵からは色を外す（`crates/gpui/src/text_system/line_layout.rs`）
    - **描く関数:** 公開の型で `TextStyle` を受け取るのは `TextLayout` だけである（`UiTree` と `TextLeaf` は internal）。色を取らない `DrawingContext.DrawText(TextLayout layout, float x, float y)` を足し、スタイルの色で描く。色が null なら、描く関数のノードの解いた文字の色（祖先の `Foreground` と疑似状態、§5.0「文字の色」）で描く。色を取る今の `DrawText(layout, x, y, color)` は、上書きとして残す。Avalonia の `TextLayout` は構築子で `foreground` を取り（`src/Avalonia.Base/Media/TextFormatting/TextLayout.cs` 45 行目）、GPUI は文字の run が色を持つ
    - **比べ方:** 実装の PR が、3 つの形（今の `==`、鍵の `==` と色の `==` の 2 回、一度の比べで変更の種類を返す形）を BenchmarkDotNet で測ってから決める。測るのは、同じ値、色だけの変更、書体の変更で、行 TS1 の 1 万個の葉の場面（`text-style`）も前後で流す
- **容器が渡す文字のスタイル（行 TS1、Issue #960 の Grill でオーナーが決定）:** 公開の口と優先の順は §2.13「容器が渡す文字のスタイル」に書く
  - **受け継ぐ欄:** フォント全体（ファミリー・太さ・傾き・幅）、大きさ、行の高さ。色は `NodeVisual.Foreground` のまま（§5.0「文字の色」）、言語は Reactive Context のロケールのまま（§4.11「文字の既定の言語」）で、この受け継ぎには入れない
  - **容器の持ち方:** 文字のスタイルを付けた容器は、欄の一部だけを持つスタイルと、どの欄を持つかの印（欄ごとに 1 ビット）を持つ。付けた容器にだけ作り、付けない箱は何も払わない（§2.5、上の「文字の葉の状態は参照 1 つ」と同じ考え）。文字の葉は、自分で付けた欄の印と、自分で付けた行の高さの論理画素の値を持つ
  - **解く時:** 解いて書くのは、フォント・大きさ・行の高さの欄だけで、葉の言語の欄（`TextStyle.Language` と、ロケールの既定の言語との結び付き `DefaultLanguageOf`）は触らない。葉の効く値（`TextLeaf.Style`）は、葉が木に付いた時と、容器の値が変わった時に解いて書く。layout と描画は今のまま `TextLeaf.Style` だけを読み、フレームの経路には何も足さない（`.cursor/rules/perf.mdc`）
  - **付けた時:** 葉を含む部分木を木に入れた時（`Show`・`For` が作り直した部分、別の親に付け替えた部分も同じ）は、部分木の葉を、新しい祖先の容器から解き直す
  - **変えた時:** 容器の値が変わると、その容器の部分木を下り、葉ごとに効く値を解き直す。下りる時は、その欄を自分で付けた葉と、同じ欄を自分で持つ容器の下では止まる（近い方が勝つので、そこから下の値は変わらない）。解いた値が前と違う葉だけを `ChangeKind.Font` で印す（今の `SetTextStyle` と同じ印）。値が同じ葉と容器そのものは印さない
  - **等しい値:** 容器にも葉にも、今と等しい値を書いたときは何もしない。部分木も下りず、印も付けない
  - **行の高さの倍率:** 公開の `LineHeight` は論理画素で受け、受け継ぐのも論理画素の値である。葉の `TextStyle.LineHeight`（大きさの倍率）は、葉の効く大きさが決まった時に、効く行の高さ（論理画素）÷ 効く大きさで 1 度求める。どこにも行の高さが無い葉は、今のまま NaN（フォントの値）である
  - **割り当て:** 容器のスタイルを作る時（容器に初めて文字のスタイルを付けた時）だけ割り当てる。値を変える、部分木を下りる、葉を解き直すのは割り当てない
  - **範囲のスタイル:** 1 つの文章の中の範囲ごとのスタイル（`SpanStyle`、§4.8）の null の欄は、今と同じく葉の効く値を使う。行 TS1 の後は、その値に容器から受け継いだ値も入る。範囲のスタイルは、受け継いだ値の上に重なる。
  - **外す口は無い:** 容器や葉に付けた値を、後から外す（付けていない状態に戻す）口は無い。`FontFamily(null)` は、OS の UI のフォントを自分の値として付ける。条件で外したい時は、`Show` などで容器を作り直す。
  - **確かめ方:** 優先の順（葉の自分の値、近い容器、遠い容器、既定）を欄ごとに確かめる。容器の値を変えた時に、その欄を自分で付けた葉と同じ欄を持つ容器の下で下りるのが止まること、印の付く葉の数が値の変わった葉の数と同じであること（太さだけを自分で付けた葉は、容器の大きさが変われば印される）、付け替えと `Show`・`For` で入れた部分木が新しい祖先から解かれること、等しい値を書いても印が付かないこと、行の高さの論理画素が葉の効く大きさで倍率になること（容器の大きさを変えると倍率が変わる）、setter の割り当てが 0 であること（割り当て 0 のテスト）
  - **測ること:** 1 万個の文字の葉の木で、容器の文字のスタイルを変えた時の印の付く葉の数と、整形とレイアウトの時間を、行 TS1 の前と後で測る（ロードマップの行 TS1） `Fluent.Button` は 3 つの setter を呼ぶので、テーマで値が変わると部分木を 3 回下る。1 度に 3 つの欄を書く内部の口は持たない（実装の PR が測って決めた。ボタン 1,000 個で 3 回下っても 0.53 ms で、変わった後のレイアウトの約 6 ms に比べて小さい。`docs/benchmarks/ts1-text-style.md`）。
- **計測の呼び方:** layout は、`UiNode.Text` が null でない葉を文字の葉として、`MeasureFunc` と `IntrinsicWidthsFunc` を通さずに文字の計測を直接呼ぶ。葉ごとに closure を作ると、10,101 個の葉が 10,101 個の closure を持ち、呼ぶたびに間接呼び出しと、handle からのノードの引き直しが入る。Taffy の `compute_layout_with_measure` は計測にノードの文脈を渡す （Taffy v0.15.1 の `taffy_tree.rs` 971〜978 行目、`MeasureFunction` は `NodeId` と `Option<&mut NodeContext>` を受け取る）。Flutter の `RenderParagraph` も、自分の `performLayout` の中で `TextPainter` を測る（Flutter 3.47.8 の `paragraph.dart` 900〜904・956〜966 行目）。利用者が書く計測関数は、今のまま `MeasureFunc` と `IntrinsicWidthsFunc` で受ける。文字の葉は内容の幅を返す葉として扱うので、L5 の「親で止める」が効く。Debug のビルドの内容の幅と計測の突き合わせ（L4）も、文字の葉に同じく掛ける
- **文字の葉の状態は参照 1 つ:** `UiNode` は `TextLeaf?` を 1 つ持つ（8 バイト）。V1a の前の設計の `TextState` の struct（§2.5 にあった）をそのまま埋め込むと、参照 3 つ（24 バイト）、長さと詰め物（8 バイト）、`TextStyle`（約 40 バイト）で、文字の葉でないノードも約 72 バイト大きくなる。Flutter の `RenderParagraph` も、文字を持つ箱だけが文字の状態を持つ
- **整形の道具は UI スレッドに 1 つ:** `TextContext` を呼び出し側（アプリの起動）が作り、同じ UI スレッドの `UiTree` に渡す。`IFontProvider` と `TextShaper` は 1 つのスレッドで使う（§4.5）。比べた 3 つは、フォントの集まりをアプリで共有する（Flutter 3.47.8 は `Engine` が `FontCollection` を持ち、1 つの Engine が複数の view を持つ（`shell/common/engine.h` 1120 行目）。Avalonia 12.1.4 の `FontManager.Current` は 1 つだけの値（`FontManager.cs` 73〜88 行目）。GPUI（zed v1.25.3）は `App` が `Arc<TextSystem>` を持ち（`app.rs` 819・935 行目）、ウィンドウはそれを包む（`window.rs` 1644 行目））。ウィンドウごとに持つと、同じフォントをウィンドウの数だけ開く。`TextContext` の寿命は UI スレッドと同じで、作った側が `Dispose` する。行 PL1 の前は `DesktopWindow` が窓ごとに作っていたので、`XylemApp.Run` が UI スレッドに 1 つ作る形に直した（Grill の 5 巡目でオーナーが決定、Issue #872。§6.0）。4a（Issue #928）から 5 つ目の実装の PR までは、`XylemApp.Run` が 1 回の走りに `DirectWriteFontProvider` と `TextContext` を 1 つずつ作っていた。行 PL1 の 6 つ目の実装の PR（Issue #959）から、提供者はホストが 1 つ持ち（`IPlatformApp.Fonts`）、`XylemApp.Run` はそれで `TextContext` を作る。テストは、同梱のフォント（`FontFallback.Bundled`）だけを返すテスト用の `IFontProvider` を渡す。Linux と macOS の CI には DirectWrite が無いため
- **内容を書く:** `SetText` は `TextLeaf.SetContent` で `Buffer` に写す。前と同じ内容（`SequenceEqual`）なら何もしない。違えば `Shaped` と `LineBreaks` を捨て、ノードを layout の dirty にする。§2.4 のプロパティの記述子の `Setter` は `SetContent` を呼び、dirty の印は記述子の `ChangeKind` が付ける。`SetTextStyle` も、前と等しいなら何もしない。`TextBuilder` の比べ方（ロードマップの V1 の未決の 1 点）は、V1d でこの上に作った（§2.13「部品の API」の「`TextBuilder` の 2 点」）
- **キャッシュ:** `ShapedTextCache` は `ShapingResult` を 1 つ持つ（フォントの run、整形、改行の候補、内容の幅）。内容かスタイルが変わると捨てる。`LineBreakCache` は幅を鍵に 4 つまで持ち、1 つが `LineBreakResult`（Pass1）・`LineLayoutResult`（Pass2）・行の高さの合計を持つ。Pass2 は緊急ブレークで行を増やすことがあるので（§4.1）、高さは Pass2 の後で決まり、Pass2 の結果まで持つ。高さは文字の葉の結果に効かないので、鍵は幅だけ（`MinContent` と `MaxContent` は最小と最大の内容の幅に置き換えてから引く）。min-content と max-content の幅は `ShapingResult.IntrinsicWidths` を整形の結果と一緒に持ち、高さに依存しない（`DependsOnHeight` は false）。項目は使い回し、配列は足りないときだけ広げる。キャッシュが当たったときも、外れて項目を使い回すときも、定常状態の割り当ては 0
- **メモリ:** 配列は、葉を初めて測るときに、内容が要る大きさで確保する。T1b の `ShapingResult` は、作った時点で 64 文字・64 グリフなどの配列を確保していた（約 2.5 KB。PR #297 のレビュー）。V1a ではこれをやめる。空の葉と、まだ測っていない葉は配列を持たない。広げるときは、要る大きさと今の 2 倍の大きいほうにする（今の `Ensure`）。そのため、葉が持つ配列は、それまでで最も長い内容の 2 倍に収まる。行の境界の整形のやり直しに使う作業用の配列（T1b の `ShapingResult` の `_scratch`）は葉ごとに持たず、`TextShaper` に 1 つ持つ（`TextContext` の shaper を、UI スレッドのすべての葉が使う）。初めて測った葉 1 つの配列の中身は、次のとおりである。記号は、文字数（UTF-16）を n、グリフ数を g、改行の候補の数を b、フォントの run の数を r、行数を L、幅の項目の数を e とする
  - 整形の結果: 10n + 8 + 25g + 8b + 56r バイト。内訳は、文字 2n、位置 4(n + 1)、文字からグリフへの対応 4(n + 1)、グリフ 24g（`LaidGlyph`）、切ると危ない印 g、改行の候補 8b、run 24r、run の大きさ・言語・字間・機能 24r（`RunStyle`、T12 で §4.8 の範囲のために足した）、倍率 4r、ハイフンの幅 4r
  - 幅の項目 1 つ: 64L + 24g バイト。内訳は、行の範囲 12L（`LineSpan`）、並べた行 28L（`LaidLine`）、グリフ 24(g + L)。改行した行のハイフンで、グリフは 1 行に 1 つまで増える
  - 内容のバッファ: 2n バイト
  - `resize-text` の葉（「日本語のテキスト」、n = g = b = 8、r = L = e = 1）では 408 + 256 + 16 = 680 バイトになる。これに、配列 15 個とオブジェクト 7 個（`TextLeaf`、2 段のキャッシュ、`ShapingResult`、項目、`LineBreakResult`、`LineLayoutResult`）の頭が加わる。`TextLeaf` は、選択（§4.10）への参照と、既定の言語を取ったロケール（§4.11「文字の既定の言語」）への参照を、8 バイトずつ持つ。選択の中身は、選べる領域に加わる葉は領域の最初の押下で（領域の中の番号を持つため、§4.10）、ほかの葉は初めて選ばれたときに作る（P02b2 で測ると、`resize-text` の最初のレイアウトは main の回ごとの幅の中だった）
- **確定した幅:** layout の確定（commit）で使った幅の項目に印を付け、`LineBreakCache` の上書きの候補から外す（上書きするのは残りの 3 つの最も古いもの）。描画（§5.0「描画の段とフレームの駆動」、V1b）は印の付いた項目を読み、測り直さない。印は次の確定で動く。Flutter の `RenderParagraph` の `paint` は、`performLayout` の後に計測が捨てられた場合に備えて、同じ制約で `_layoutTextWithConstraints` をもう一度呼ぶ（`paragraph.dart` 1030〜1034 行目）。`TextPainter.layout` は、持っている結果が制約に合えばすぐ戻る（`text_painter.dart` 1229〜1231 行目）。XylemUI では、確定した幅の項目が上書きされないので、描画のときに合うかを確かめずに読める
- **返す大きさ:** 幅は、行末の空白を除いた最も広い行の幅。高さは行の高さの合計。最初のベースラインは最初の行のもの（`MeasureResult.FirstBaseline`）。内容が空の葉は、幅が 0 で、1 行の高さを持つ。その行のフォントは、要求のフォントで空白（U+0020）を引いたもの（`FontFallback.ResolveWithFallback`）。強制改行の後の空の行は、改行の文字の run のフォントで高さを決める。skparagraph も、空の文章に、スタイルのフォントの 1 行の高さを与える（`ParagraphImpl.cpp` 173〜186・1040〜1066 行目）
- **行の高さ:** 1 行の高さは、その行で使ったフォント（フォールバックを含む）の ascent・descent・lineGap の、それぞれの最大の和。lineGap は上下に半分ずつ配る（half-leading）。`LineHeight` を指定したときは、その行に載る範囲の大きさの最大（範囲を持たない葉では `Size`、§4.8）× `LineHeight` を行の高さとし、ascent + descent との差を上下に半分ずつ配る。最初のベースラインは、行の上端から半分の余白 + ascent。フォントの値は HarfBuzz の `hb_font_get_h_extents`（`hb_font_extents_t` の `ascender`・`descender`・`line_gap`。descender は負、HarfBuzz 14.5.1 の `hb-font.h` 、94〜108・915〜917 行目）から em あたりの値として読み、`Font` に足す。run の大きさ（`Size` と、フォールバックの `FontMatch.Scale`）を掛けて使う。比べた 3 つのうち、Flutter（Skia 8df24be の skparagraph）と Avalonia は lineGap を行の高さに入れる。Avalonia 12.1.4 は、行の高さを descent − ascent + lineGap とし、ベースラインを lineGap の半分だけ下げる（`TextLineImpl.cs` 1417〜1439 行目）。`LineHeight` の扱いも、上の XylemUI の形と同じ（同じ行）。skparagraph も lineGap の半分を ascent の上に置く（`Run.cpp` 64〜84 行目）。倍率を指定したときの配り方は 2 通りある。既定では ascent と descent を同じ比で伸ばし、`TextLeadingDistribution.even`（`fUseHalfLeading`）のときだけ半分ずつ配る。XylemUI は Avalonia と、Flutter の `even` の形をとる。同じ比で伸ばすと、倍率を上げるほど文字が行の下へ寄る。GPUI（zed v1.25.3）は lineGap を読まず、既定の行の高さを大きさ × 1.618 とする（`geometry.rs` 3722〜3724 行目の `phi()`、`style.rs` 494 行目）。そのため、フォントによって行が詰まりすぎたり空きすぎたりする。skparagraph（`Run.h` 483〜485 行目）と GPUI（`style.rs` 554〜556 行目）は、行の高さを整数に丸める。XylemUI は、ほかの葉の大きさと同じく、行の高さを論理ピクセルのまま丸めない
- **例外:** §2.4.1 の「layout 中の例外」のとおり
- **当たったときに読むもの（V1a の実装で測って決めた、Issue #300）:** 幅の鍵、使った時、行が作る大きさとベースラインは、項目ではなく `LineBreakCache` の中に並べて持つ（`InlineArray`）。当たったときは項目を読まない。幅を項目に持つと、10,101 個の文字の葉のリサイズで、幅を引く処理だけで標本の 9.8 % になった（1 万の葉の項目がヒープに散らばる）。大きさも中に並べると、折り返す葉のリサイズ（キャッシュが当たったとき）は 1.89〜2.66 ms から 1.66〜1.92 ms になった（NativeAOT、交互に 4 巡、`docs/benchmarks/v1a-text-leaf.md`）
- **幅の鍵をそろえる:** 最大の内容の幅以上の幅は、MaxContent と同じく +∞ に置き換えてから引く。どちらも強制改行でだけ改行するので、行が同じになる。行（flex）は項目を max-content で測ってから、その幅で layout するので、置き換えないと同じ行の項目が 2 つできた
- **Debug の突き合わせ:** L4 の内容の幅と計測の突き合わせは、文字の葉では `TextContext` の作業用の項目に折り返し、葉のキャッシュに触れない。キャッシュで測ると、layout が尋ねない min-content の幅の項目が葉に増え、Debug と Release で葉のメモリが変わった
- **確かめ方:** fontTools で求めた期待値（T1b と同じ同梱のフォント）で、1 行と複数行の高さとベースライン、フォールバックの run が混ざる行、倍率の指定、空の内容と空の行（強制改行の続き）、同じ内容の `SetText` が dirty にしないこと、確定した幅の項目が上書きされないこと、内容の幅と計測の一致を確かめる
- **受け入れ:** §11.3 の 10,101 個の文字の葉のリサイズを、本物の文字の葉（`benchmarks/XylemUI.E2E` の `resize-text`）で測り、キャッシュが当たったとき 2.0 ms 以下。判定は、5 回の実行の中央値を並べた真ん中の値で行う（PR #301 のレビューでオーナーが決定。機械の負荷で 1 回だけ外れる値を判定から外すため）。外れたとき（幅ごとに初めて折り返す）の値も報告する。外れたときを予算に収める案は、行 M1b で比べる相手と比べて決める（同じレビューでオーナーが決定）。キャッシュが当たったときと、外れて項目を使い回すときの割り当ては 0（割り当て 0 のテスト）。T1b のレビュー（PR #293）で約束した 2 つも測る: 絵文字の整形にかかる時間を run の数ごとに、S8b の日本語の画面の折り返しの時間を、改行の候補の列挙（`segment`）と同じ表に。文字の葉 1 つの確保は、割り当てのテストで、上の「メモリ」の式の値に、配列 1 つあたり 32 バイトとオブジェクト 1 つあたり 64 バイトの頭を足した値以下であること。テストの内容は、n・g・b・r・L・e を数えられるものにする。`resize-text` の 10,101 個の葉が持つ管理ヒープの大きさも報告する。1 万の日本語テキストノードのメモリを Flutter・Avalonia・GPUI と比べるのは、行 M1b である

**描く関数から折り返した文字を使う（V1d の Grill、T1b で送った点）:** 利用者は `TextLayout` を持ち、描く関数（§5.0）の中で `DrawingContext` に整形・折り返しと描画を頼む。中は文字の葉と同じ 2 段のキャッシュ（`ShapedTextCache` と `LineBreakCache`）で、同じ内容・同じスタイル・同じ幅では割り当てない。

```csharp
public sealed class TextLayout
{
    public TextLayout(string text, TextStyle style);   // TextStyle.Validate と同じ検査（範囲の外は ArgumentOutOfRangeException）
    public void SetText(ReadOnlySpan<char> text);      // 前と同じ内容なら何もしない
    public void SetStyle(TextStyle style);
}

// DrawingContext に足す
public Size LayoutText(TextLayout layout, float maxWidth);           // 整形と、最大の幅での折り返し。行の箱の大きさを返す
public void DrawText(TextLayout layout, float x, float y, Color color);  // 直前の LayoutText の行を、(x, y) を左上として描く
public void DrawText(TextLayout layout, float x, float y);               // 行 T15。スタイルの色で描く。null なら描く関数のノードの解いた文字の色
```

- `LayoutText` は、木の `TextContext`（§3.2「文字の葉」）で整形する。木が `TextContext` を持たなければ `InvalidOperationException`。`DrawText` の前に `LayoutText` が呼ばれていなければ `InvalidOperationException`
- 比べた 3 つと同じ形である。Flutter は `TextPainter` を `layout(maxWidth:)` で折り返して `paint(canvas, offset)` で描く（`painting/text_painter.dart` 1221・1322 行目）。Avalonia は `TextLayout(..., maxWidth)` を作って `Draw(DrawingContext, Point)` で描く（`Avalonia.Base/Media/TextFormatting/TextLayout.cs` 41〜58・295 行目）。GPUI は `shape_text(..., wrap_width, ...)` で `WrappedLine` を得て `paint` で描く（`gpui/src/text_system.rs` 747〜757 行目、`gpui/src/text_system/line.rs` 460〜468 行目）

### 3.3 Grid実装のカバー範囲（決着）

CSS Gridは、テキストシェーピングやGPUドライバ対応と異なり、**仕様自体が既に確定し安定している**（Unicode年次改定やドライバの多様性のような継続更新コストを負わない）。したがって自作原則の例外を設ける理由がなく、Taffyが既に移植・実証済みのアルゴリズムをそのまま採用範囲の基準にする。

**採用範囲（v1で実装）**
- トラックサイズ指定: `px` / `%` / `fr`（伸縮単位） / `auto` / `min-content` / `max-content` / `minmax()`
- `repeat()`: 整数回指定に加え、`auto-fill` / `auto-fit`（利用可能幅に応じたトラック数の自動決定）
- 明示グリッド＋暗黙グリッドの自動配置アルゴリズム（行優先/列優先の`auto-flow`切り替えと `dense`）
- `gap`（行間・列間の間隔指定）
- 名前付きの線（トラックの並びの間に置く `[name]`）。子は名前の線に置ける。Taffy 0.15.1 の `grid_template_column_names`（`src/style/mod.rs` 860〜863 行目）で、XML テストが 10 件ある（P02f の Grill、Issue #645）
- subgrid（行 P02f2。下の「subgrid」）

**採らないもの（P02f の Grill で決め直した、Issue #645）**
- `grid-template-areas`: 領域の並びを `"header header" "side main"` のような文字列で書く形は、§1 の「スタイル文字列を持たない」に当たる。領域に名前を付けて使い回すことは、配置の値（`GridSpan`）を C# の変数や static なフィールドに持てば同じことができる。Taffy 0.15.1 は持つ（`src/style/mod.rs` 857 行目）が、Chrome の結果の XML テストは 0 件で、GPUI・Avalonia・Flutter はどれも名前付きの領域を持たない。前の版の理由は「パーサーの実装コストに見合わない」で、手間だけだった（#365）
- 兄弟のグリッドの列をそろえる口を、Avalonia の `SharedSizeGroup`（`DefinitionBase.cs` 24 行目、`Grid.cs` 2796 行目の `IsSharedSizeScope`）の形で持つこと: 同じことは subgrid でできる
- トラックの並びの文字列の解析（Avalonia の `GridLength.Parse`、`GridLength.cs` 192 行目）: §1 のとおり、型付きの値だけを受ける

この境界線はGPUI/Dioxus/Bevy UIが実際にTaffyを使って到達している実用範囲を含み、WPF / Avalonia の `Grid`（`*` 指定・`Auto`・行列の span。`SharedSizeGroup` の用途は subgrid）が提供する機能も包含する。「.NET の主要デスクトップUIフレームワーク（WPF / Avalonia）と同等以上」という目標水準に照らして過不足のない設定と判断する。

**subgrid（行 P02f2）:** 採る。子のグリッドが親のトラックを使うので、兄弟のグリッドの列がそろう（設定のフォーム、一覧の行）。Avalonia は同じ用途を `SharedSizeGroup` で持つ。Taffy 0.15.1 は subgrid を実装していない（`src/compute/grid/types/named.rs` 212 行目のコメントだけ）ので、移植の元も Chrome の結果の XML テストも無い。P02f の受け入れ（Taffy の XML テスト）と基準を混ぜないよう、P02f の直後の行 P02f2 に置き、期待値は Taffy の `scripts/gentest` で Chrome から作る fixture にする。前の版の理由は「複雑」で、手間だけだった（#365、P02f の Grill で決め直した、Issue #645）

**P02f で入れる形（P02f の Grill で決定、Issue #645）**

- **API:** 型付きの C# で書く。線の番号は CSS と同じく 1 から数え、負の数は末尾から数える。名前付きの線は `Track.Line(name)` をトラックの並びの間に置く。1 つの線に名前を複数付けるときは `Track.Line("a", "b")` と書き、`Track.Repeat` の中にも置ける（CSS の `repeat(auto-fill, [col] 40px [col-end])`）。子は `GridLine.Named(name, index)` で、その名前の `index` 番目の線に置き（負は末尾から数える。CSS の `foo 2`・`-2 mid`）、`GridLine.Span(name, count = 1)` で、その名前の `count` 番目の線まで広げる（CSS の `span foo`・`span 2 foo`）。どちらも実装の 2 つ目の PR で入れた（P02f の実装の 2 つ目の前の Grill、Issue #653）。Taffy 0.15.1 の XML テスト `grid` は、どちらの形も使う。名前だけの `GridLine.Named(name)` は CSS の `grid-column-start: a` で、`a-start`（終わりの側では `a-end`）という名前の線があればその最初の線、無ければ `a` の 1 本目の線に置く。CSS では `-start`・`-end` の名前の線が名前付きの領域を作るためで、`1 a` とは別の線になる（Taffy 0.15.1 の `find_named_line`、XML テスト `grid_placement_named_area_edge_priority`。実装の 2 つ目の PR でオーナーが決めた）。名前と、名前による置き場所は、アプリ全体で縮まない表に入り（下の「線の持ち方」）、置き場所の組が 25,533 を超えると例外になる。名前はアプリのコードに書く識別子で、一覧の項目の id のようなデータから作る名前を渡すと表を使い切る。このことを API の説明（XML docs）にも書く（PR #654 のレビュー）。名前は空にできず、CSS が名前に使わせない `span` と `auto` は例外にする。`index` は 0 を除く -10,000〜10,000、`count` は 1〜10,000 で、範囲の外は例外にする（番号の線と同じ範囲）。間隔は `.Gap`、暗黙のトラックの大きさは `.AutoColumns`・`.AutoRows`、自動配置の向きは `.AutoFlow`（`Row`・`Column`。`dense` は実装の 2 つ目の PR）。揃え（`JustifyItems`・`AlignItems`・`JustifySelf`・`AlignSelf`・`JustifyContent`・`AlignContent`）は内部の型（`GridProps`・`LayoutStyle`）にあり、P02f では公開の口を持たなかった。Flex も揃えの公開の口を持たなかった（設計の PR #646 は「Flex と同じ口」と書いたが、その口は無かった。P02f の実装の 1 つ目の PR で分かった）。容器の `JustifyContent` と `AlignItems` は、行 P02h1 で Flex と Grid に共通の `.JustifyContent()`・`.AlignItems()` で書けるようにする（§2.13「容器の揃え」、Issue #952）。残りの `JustifyItems`・`JustifySelf`・`AlignSelf`・`AlignContent` と Block の揃えの公開の口は、行 P02h で足す
- **線の持ち方:** 子の線（`GridLine`）は 2 バイトで、ノードの style に 4 つ持つ。0 が auto、線はその番号、span は 10,001 と本数の和である。-20,001 より前と 10,001 より後の線は、グリッドが explicit grid の始まりの両側 10,000 本に収めるとどれも同じ線に落ちる（Taffy 0.15.1 の `into_origin_zero_line`）ので、その値に切る。名前付きの線も 2 バイトのまま持つ（Issue #653）。線と span が使わない値（20,002〜32,767 と -32,768〜-20,002 の 25,533 個）を、アプリ全体で 1 つの表の番号にする。表の 1 行は、名前の番号・何本目か・線か span かの組で、同じ組は同じ番号になる。名前は大文字と小文字を区別して比べ（CSS の名前と同じ）、トラックの並びの `Track.Line` の名前も同じ表の名前の番号にする。表に行を足すのは子に線を設定するときだけで、表を書くのはロックの中、読むのはロックの外である。フレームの経路は表を読むだけで、名前から線の番号を引く作業は layout の作業用の領域で行う。番号を使い切ると、線を設定する呼び出しが例外を投げる。ノードは 576 バイトから 592 バイトになった（線の 8 バイトと、下の相対位置の量。P02f の実装の 1 つ目の PR）
- **baseline と相対位置:** 容器の baseline を子から読むとき、子の相対位置（`position: relative` の inset）の移動は含めない。Chrome は移動の前の baseline で揃える（Taffy の XML テスト `block_container_baseline_ignores_relative_offset` と `grid_container_baseline_ignores_relative_offset`）。親が子に足した縦の移動を `LayoutState.RelativeY` に持ち、`ReadContentBaseline` が引く。Block と Flex も同じに直した（Block の XML テストは Grid の箱を含むので、P02f まで走っていなかった）

```csharp
Grid(
    columns: [Track.Px(120), Track.Fr(1), Track.MinMax(Track.Px(80), Track.Auto)],
    rows: [Track.Repeat(Repeat.AutoFill, Track.Px(40))],
    children: [
        Text("Name").GridColumn(1),
        TextField(name).GridColumn(2, span: 2),
    ])
    .Gap(8)
    .AutoFlow(GridAutoFlow.RowDense);
```

- **移植の元:** Taffy 0.15.1 の tag（`0064bd5`、2026-10-25）の `src/compute/grid`（8,219 行）。XML テストを作った版から移す（`.cursor/rules/testing.mdc`）。v0.15.0 の tag（`eb64506`）は `grid` 584 件・`gridflex` 7 件で、XML テストの件数が違う（PR #646 のレビュー）。Taffy の XML テストが確かめない場面を、Chrome から作った XML テスト（`Fixtures/XylemUI` の `grid_` の 6 件、Chrome 157）で確かめた。その結果、Chrome に合わせて Taffy と 4 か所を変えた（P02f の実装の 1 つ目の PR）。縦の `normal` は、aspect ratio を持つ子も stretch にする（Taffy は start）。1 本のトラックの子は、内容で大きさが決まる容器でも minimum contribution を使う（Taffy は CSS Grid §11.5 どおり limited min-content contribution。`min-width: 0` の子で違う）。子の寄与が 0 でも、トラックの growth limit を書く（Taffy は 0 より大きいときだけ書き、無限のまま残す。§11.5 の手順 2 は書く）。minimum contribution を上限を越えて配るときは、fit-content() の引数で止めない（Taffy は止める。上の変更と合わせて、Taffy の XML テストの結果が Chrome と合う）。実装の 2 つ目の PR で、もう 1 か所を Chrome に合わせた。揃えが伸ばさない子（`justify-self: start` など）の幅は、グリッドの領域の中の fit-content の幅に決めてから、行の寄与を測り、子を layout する（Taffy は幅を決めずに子を layout するので、子の中で幅に伸びる子が幅を見ない。Chrome 157 は、start に揃えた縦の flex の子が持つ aspect ratio の子の高さを、その幅から決める。`Fixtures/XylemUI` の `grid_start_aligned_column_child_aspect_ratio`）。aspect ratio を持ち、伸びる高さから幅が決まる子は、その幅のままにする。GPUI が出すのは列と行の数、開始の線、span だけである（zed の `crates/gpui/src/styled.rs` 752・808・836 行目、Taffy 0.13）
- **受け入れ:** Taffy 0.15.1 の XML テスト（border-box・左から右）の `grid` 585 件・`gridflex` 11 件・`blockgrid` 14 件のうち、外す理由を名前で挙げたもの以外がすべて通る。外すのは、右から左の 24 件（行 P03）と、Flex と同じ既存の理由（`calc()` など）だけで、baseline の 24 件は外さない
- **フレームの経路:** トラックの並び、置き場所の表、トラックの大きさの作業用の値は、layout の作業用の領域を使い回し、定常状態で割り当てない（`.cursor/rules/perf.mdc`）。名前付きの線から線の番号を引く表も、同じ領域に layout のたびに作る。子の寄与と置き場所の計算は、子ごとに何度もスタイルを読み直す。そこで、大きさ・限り・aspect ratio・余白・padding・枠の指定が無い子（`LayoutStyle.IsBare`）は、スタイルを読まずにグリッドの領域だけから寄与と置き場所を決める。さらに線・自分の揃え・`overflow` の指定も無い子（`LayoutStyle.IsPlainGridItem`）は、子の表を作る時にもスタイルを読まない。どちらも、スタイルを置く時に `LayoutState` に印を持つ（`HasKeywordLimits` と同じ形）。線も span も持つ子が無い時は、置き場所の見積もりと、線のある子を置く手順 1・2 を飛ばす。どの近道も、通常の経路と同じ結果を返す。Grid の場面で、幅の変更は 485 µs から 295 µs、1 か所の変更は 505 µs から 320 µs になり、3 つの値とも Taffy 0.15.1 より短くなった（`layout-loop grid`、NativeAOT、`docs/benchmarks/p02f.md`。P02f の実装の 2 つ目の PR）
- **計測:** `benchmarks/compare` に Grid の場面を足し、Taffy 0.15.1 の Grid、Avalonia の `Grid`、Flutter の `Table`（CSS の Grid が無いので、いちばん近い物。`rendering/table.dart` の `IntrinsicColumnWidth` 94 行目、`FlexColumnWidth` 197 行目）と比べる。場面は、列 4 本（`120px`・`auto`・`1fr`・`minmax(80px, 2fr)`）と auto の行 250 本の各セルに葉を 1 つ置いた容器で、最初の layout、1 つのセルの葉の幅の変更、容器の幅の変更を測る。受け入れは Taffy より遅くないこと。Avalonia と Flutter との差は記録して説明する（`.cursor/rules/open-ends.mdc`）
- **PR の分け方:** 設計の PR と、実装の 2 つの PR に分ける。実装の 1 つ目はトラックの大きさの計算・明示と暗黙の配置・`gap`・揃え、実装の 2 つ目は `repeat()` の `auto-fill`/`auto-fit`・名前付きの線・`dense`・グリッドの中の絶対配置・Flex と Block との組み合わせ（`gridflex`・`blockgrid`）である。実装の PR は、どちらも自分が入れる機能の XML テストだけを取り込む。実装の 1 つ目では、グリッドの中の絶対配置の子は、内容の箱を静的位置の範囲にして置いた（Taffy でグリッドが包含ブロックでないときの形）。実装の 2 つ目で、下の「グリッドの中の絶対配置」の形にした
- **グリッドの中の絶対配置:** 絶対配置の子は、子の線が決めるグリッドの領域を包含ブロックにする（CSS Grid §9.1、Taffy 0.15.1 の `resolve_absolute_grid_area`）。始まりの線は、その後のトラックの始まり、終わりの線は、その前のトラックの終わりになる。線が無い端と、グリッドの外の線の端は、パディングの箱の端になる。`auto-fit` で畳まれたトラックの並びの中の線は、始まりなら並びの後の最初のトラック、終わりなら並びの前の最後のトラックの端になる（畳まれたトラックの間の gap が重なるため）。insets が `auto` の軸は、子の線が決める領域の中で `justify-self`・`align-self` に従って揃える（静的位置、Taffy の `resolve_static_position_grid_area`）。名前付きの線は、流れの中の子と同じに引く。包含ブロックは、CSS と違い常に親である（§3.2、行 L2）
- **入れないもの:** 列の幅をドラッグで変えるスプリッター（Avalonia の `GridSplitter.cs`）は行 G1 の部品に、タイル状の仮想化した格子（Flutter の `SliverGridDelegateWithFixedCrossAxisCount`・`...WithMaxCrossAxisExtent`、`rendering/sliver_grid.dart` 346・445 行目）は行 P02e2 に置く。どちらもグリッドの layout そのものではない

### 3.4 Materialization層

仮想化はレイアウトより前の層に置く。可視範囲だけペイントを限定しても、`LayoutPass`が全件走査するなら仮想化ではない。性質の異なる2種類のreconciliationを分離する。

1. **Key reconciliation**（§2.7の`For`）: 論理的なリスト自体の要素が追加・削除・並び替えされた際の、`key`→`NodeHandle`対応の更新
2. **Viewport reconciliation**（本節のMaterialization）: リスト要素は変わらないが、スクロールによって可視範囲が変わった際の、どのインデックスをマテリアライズするかの更新

この2つは独立に発生しうる（スクロール中にリスト自体も更新される等）ため、`LogicalCollection → Key Reconciliation → Materialization(Viewport Reconciliation) → Node Arena`という明確な2段階のパイプラインとして分離する。

```mermaid
flowchart LR
    Logical["論理的な子要素<br/>(IReadOnlySignal&lt;IReadOnlyList&lt;T&gt;&gt;, 全件)"] --> KeyRecon["Key Reconciliation<br/>(§2.7のFor、リスト要素自体の追加/削除/並び替え)"]
    KeyRecon --> ViewportRecon["Viewport Reconciliation<br/>(本節、スクロール位置に基づく可視範囲の更新)"]
    ViewportRecon --> Materialized["Materialize済みUiNode<br/>(可視範囲+バッファのみ)"]
    Materialized --> Layout["レイアウトパス(§3.2)"]
    Layout --> Paint["ペイントパス(§5)"]
```

**可変長アイテムのスクロールアンカリング:** 可変長テキストでは概算値と実測値のズレによりスクロールバーが跳ね、上スクロール時にコンテンツがジャンプしうる。実測サイズのキャッシュと、現在画面上端に見えている特定アイテムを基準にレイアウトを固定する「スクロールアンカー」を要件とする。

```csharp
public static Element VirtualFor<T, TKey>(
    this Element container,                       // スクロールする軸がちょうど 1 つの箱。子は持たない
    IReadOnlySignal<IReadOnlyList<T>> items,      // 論理的な全件（行にしない）
    Func<T, TKey> key,                            // 行の同一性（For と同じ）
    Func<IReadOnlySignal<T>, Element> render,     // 行を作る。For と同じく、行ごとの Scope の中で呼ぶ
    VirtualListState? state = null,               // 渡さなければ箱が自分で持つ
    VirtualOptions? options = null)
    where TKey : notnull;

public sealed record VirtualOptions
{
    public float CacheExtent { get; init; } = 250;   // 見える範囲の前後に持つ長さ（論理画素）
    public float? FixedExtent { get; init; }         // 行の大きさが固定なら、その値（測らない）
    public float? EstimatedExtent { get; init; }     // まだ測っていない行の見積もり。null は測った行の平均
}

public sealed class VirtualListState
{
    public ScrollState Scroll { get; }                       // 箱の ScrollState（§3.4.1）
    public IReadOnlySignal<IndexRange> VisibleRange { get; } // 見えている行の番号の範囲。layout の後に書く
    public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest);
}

public enum ScrollAlign : byte { Nearest, Top, Center, Bottom }

public static Element KeepAlive(this Element row, IReadOnlySignal<bool> keep);  // 範囲の外でも行を捨てない
```

**identityをindexではなくItemKeyで管理する**: リストの先頭に要素が挿入されると全アイテムのindexがずれるため、`index`はviewport範囲計算（「今何番目から何番目が見えているか」）専用の値として扱い、ノードの同一性（どのUiNodeがどの論理アイテムに対応するか）は常にItemKey（`TKey`）で管理する。これにより`For`（§2.7）のkey reconciliationと`Materialized`の管理方式が一貫する。

アイテムが実際にレイアウトされ実測サイズが確定すると`MeasuredExtents`を更新し、以降の`VisibleRange`計算は概算値ではなく実測値を優先する。スクロール位置の計算は「オフセット→インデックス」ではなく`ScrollAnchor`（現在見えているアイテムとその相対位置）を基準に行うことで、リスト内容や実測サイズの変化があってもアンカーとなるアイテムが画面上の同じ位置に留まり続け、ジャンプを防ぐ。

Viewport Reconciliation は §3.4.2 の3段階に従う。`Released` になったアイテムだけ §2.3 の Scope で Dispose する。`Cached` は materialize を維持し、Layout/Paint 対象から外すだけである。新たに可視範囲（および `CacheExtent`）に入ったインデックスだけ `render` して `UiNode` を生成する。レイアウトエンジン（§3.2）は、作った行のうち Active と Cached を layout する。Cached の行は、測るために layout するが、描かず、ヒットさせない（下の「P02e で入れる形」）。

**新規materializeノードのLayoutRoots登録先**: §2.10のフレーム実行サイクルは`Invalidation→Materialization→Layout`の順で流れるが、新規ノードはまだ一度もサイズ計測されておらず`LastAvailableSpace`を持たず、かつ自身がLayout Boundaryでもないため、**単独では`LayoutPass`の起点になれない**。

Viewport Reconciliationでノードの追加・破棄が発生した場合、Materialization層は新規ノード個々にではなく、そのコンテナである仮想化した箱（`.VirtualFor` を付けた箱）に対して`MarkDirty(listNode, Layout)`を発行し、続けて `OverwriteLayoutRequest(tree, listNode, containerSpace, LayoutReason.MaterializationChanged)` する（§2.4.1）。`EnqueueLayoutRoot` の同一ノード dedup は reason をマージする。`MarkDirty` が先に `IntrinsicSizeChanged` で積んでも `MaterializationChanged` で上書きされる。コンテナが正しい`AvailableSpace`を持って`LayoutRoots`に載り、配下の新規 materialize ノードへは通常の Layout パスの子孫走査で制約が伝わる。

Materialization はノードを生成するのでアリーナ配列の再確保が起こりうる。§2.5 の `ref` の寿命規則に従い、Materialization の前後で `ref` を持ち越さない。

**P02e で入れる形（P02e の Grill でオーナーが決定、Issue #606）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から、GPUI は `crates/` から書く。

- **API と同一性:** `.VirtualFor(items, key, render, state, options)` は、`For`（§2.7）と同じく、項目の Signal とキーと `render` を受ける。行の同一性はキーで持つので、上に項目が足されても、行の状態とフォーカスが残る。比べた 3 つは、どれも番号で持つ。Flutter は `findChildIndexCallback` を渡さないと番号で行を合わせ、挿入で状態がずれる（`widgets/scroll_delegate.dart` 208〜211 行目）。Avalonia は移動を外して入れることとして扱い、入れ物を使い回す（`VirtualizingStackPanel.cs` 365〜380 行目、`Utils/RealizedStackElements.cs` 14〜17 行目）。GPUI の `ListState::splice` は番号の範囲を入れ替える（`gpui/src/elements/list.rs` 503〜549 行目）。キーは項目ごとに違う。`For` は同じキーを順に対応させるが、仮想化した並びはキーから番号を引く表を持つので、同じキーが 2 度来る項目の変化は `InvalidOperationException` として報告し、前の項目のままにする（#610 の実装）
- **付ける箱:** スクロールする軸（`Overflow.Hidden` か `Scroll`）がちょうど 1 つで、子の無い箱に付ける。縦でも横でもよい。Flutter と Avalonia は同じコードで両方の軸を扱う（`rendering/sliver_multi_box_adaptor.dart` 701〜725 行目、`VirtualizingStackPanel.cs` 213〜215 行目）。GPUI の `list` は縦だけで、ホイールの量の縦だけを使う（`list.rs` 916〜918 行目）。格子の仮想化は入れない。要件（§13 の ListBox）が求めるのは一覧だけである
- **行の並べ方（`LayoutAlgorithm.Virtual`）:** 箱は Block と Flex のほかの、新しい並べ方を持つ。行の交差軸の大きさは、箱の内容の箱の幅（横の並びなら高さ）に固定する。スクロールの軸の大きさは、行の内容で決まる。行の margin は、その行の大きさに含める。行と行の間は、箱の `.Gap()` のその軸の値、箱の padding は並びの前後の余白である。スクロールできる範囲は、padding と、行の大きさの和と、間の和である。grow・shrink・wrap・justify は使わない。Flutter の `SliverList` は、交差軸を固定した制約で子を layout する（`rendering/sliver_list.dart` 56 行目、`rendering/sliver.dart` 492〜500 行目）。Avalonia は交差軸に伸ばし（`VirtualizingStackPanel.cs` 268〜270 行目）、GPUI は一覧の幅で layout する（`list.rs` 1268〜1270 行目）
- **大きさのキャッシュ:** 行を layout したら、その大きさをキーごとに覚え、番号の順の累積の和（Fenwick 木）を作り直す。累積の和は、位置から番号を引くのと、番号から位置を引くのに使う。まだ測っていない行は、`EstimatedExtent` か、null なら測った行の大きさの平均で見積もる。Flutter は、作った行の平均に残りの数を掛ける（`widgets/sliver.dart` 1129〜1143 行目）。Avalonia も実測の平均を使い、最初の値は 25 画素である（`VirtualizingStackPanel.cs` 73 行目、806〜833 行目）。`FixedExtent` を渡した箱は、行を測らずに、位置を割り算で求める。Flutter の `itemExtent`（`rendering/sliver_fixed_extent_list.dart` 114〜123 行目）と GPUI の `uniform_list`（`gpui/src/elements/uniform_list.rs` 473〜483 行目）と同じである。項目が変わったときは、残ったキーの大きさを使い、消えたキーの大きさを捨てて、累積の和を作り直す
- **スクロールの基準:** 位置は（最初に見える行のキー, その行の始めからのずれ）で持つ。上の行の大きさが見積もりから実測に変わっても、基準の行は画面の同じ位置に残る。`ScrollState.Offset`（画素）は、基準の行の累積の位置にずれを足した値で、layout の後の batch で書く（§3.4.1「layout が出す値を Signal に書く時」）。基準の行より上に見積もりの行が残っているうちは、この値も見積もりを含む。ホイールと `ScrollTo` が位置を画素で変えたときは、累積の和から基準を引き直す。GPUI は位置を（項目の番号, 項目の中のずれ）で持つ（`list.rs` 1430〜1438 行目）。Avalonia は、配置の後に基準の項目が動いた分だけ `Offset` を足す（`Presenters/ScrollContentPresenter.cs` 467〜525 行目）。Flutter には基準が無く、上の項目の見積もりの誤差は、`scrollOffsetCorrection` で位置を直して吸収する（`rendering/sliver_list.dart` 145〜162 行目）
- **基準の行が消えたとき:** 項目の変化で基準の行のキーが消えたら、消える前の番号に今ある行を、ずれ 0 で基準にする。番号が末尾を越えたら、最後の行にする。項目を全部入れ替えて、残るキーが 1 つも無いときも同じである。GPUI は、基準が入れ替えた範囲の中なら、範囲の始めにずれ 0 で移す（`list.rs` 537〜548 行目）
- **作る範囲:** 見える範囲と、その前後の `CacheExtent`（既定 250 論理画素）の中の行を作る。範囲の中で見えない行（Cached）は、layout して測るが、描かず、ヒットさせない。Flutter の既定は 250 画素で（`rendering/viewport.dart` 289 行目）、範囲の中の行を layout し、描かない（`rendering/sliver_multi_box_adaptor.dart` 738〜743 行目）。Avalonia の `CacheLength` は見える長さの倍数で、既定は 0 である（`VirtualizingStackPanel.cs` 58〜60 行目）。GPUI の overdraw は画素で、測るだけで描かない。zed は 1000 画素をよく使う（`list.rs` 1066〜1114 行目、zed の `picker.rs` 668 行目）
- **フレームの中の段:** Materialization の段（§2.10）は、layout の前に、今の基準と大きさのキャッシュから作る範囲を決め、足りない行を作り、範囲の外の行を外す。作った行は、見積もりの大きさで並べる。layout の pass が大きさを測った後、行が範囲を埋めていなければ（見積もりより小さかった）、同じフレームの中で Materialization と、仮想化した箱から下の layout を繰り返す。繰り返しは、項目の数を上限とする。2 回目以降は、作る範囲を伸ばす長さを前の回の 2 倍にする。見積もりが実測よりずっと大きくても、繰り返しの回数は足りない長さの対数で収まる（PR #607 のレビュー）。比べた 3 つは、どれも layout の中で行を作る（Flutter の `RenderSliverList.performLayout`、`rendering/sliver_list.dart` 46 行目。Avalonia の `MeasureOverride`、`VirtualizingStackPanel.cs` 188 行目。GPUI の `layout_items`、`list.rs` 1027 行目）。XylemUI は §2.10 の順と §2.5 の `ref` の寿命規則を守るため、layout の外で作り、繰り返す。位置の変化が作った範囲の中にとどまる間は、Materialization の段は何もしない。スクロールは §3.4.1 のとおり `TransformProp` だけで、作る行が変わらないフレームは割り当て 0 である
- **範囲の外へ出た行:** `CacheExtent` の外へ出た行（Released）は、行の Scope ごと捨てる。入れ物は使い回さない。次の 3 つの行は、範囲の外でも捨てずに持ち、layout も描画もヒットもさせない（Flutter の `keepAlive` の行と同じ。`rendering/sliver_multi_box_adaptor.dart` 373〜387 行目・418〜421 行目）。
  - フォーカスを持つノードを含む行。Avalonia はフォーカスのある入れ物を残し（`VirtualizingStackPanel.cs` 1151〜1155 行目）、Flutter の TextField はフォーカスがある間だけ自分を残す（`widgets/editable_text.dart` 2638 行目）。GPUI は `splice_focusable` で渡したフォーカスの項目を描き続ける（`list.rs` 507〜510 行目）
  - ポインタのキャプチャ（§7）か D&D の元（§7「ドラッグ＆ドロップ」）を持つノードを含む行。端の自動スクロールで、ドラッグしている行が範囲の外へ出ることがある
  - `.KeepAlive(keep)` の Signal が true の行。Flutter の `AutomaticKeepAlive` に当たる。比べた中で、アプリが行を残せるのは Flutter だけである。`KeepAlive` は `render` が返した行の根に付ける。行の中のノードに付けても行は残らない。範囲の外の行ごとに部分木をたどらず、表を 1 回引くだけで済むからである（#610 の実装）
  - 持った行に `Focus` か Tab の移動が見える所まで動かすことを求めたら（§7「Bring into view」）、その行の番号へ `ScrollToIndex(Nearest)` してから動かす。持った行には今の位置が無いからである
  - 使い回すのは比べた中で Avalonia だけで（`VirtualizingStackPanel.cs` 1158〜1161 行目）、使い回すと、項目に結び付いていない状態が別の項目に残る。Flutter と GPUI は作り直す
- **番号で動かす API:** `VirtualListState.ScrollToIndex(index, align)` は、その行の位置を累積の和から求めて基準を置き、次のフレームの Materialization で行を作る。その行を layout した後の batch で、測った長さで揃え直す。見積もりと違う長さの行でも、揃え方のとおりに置かれる（#614 の実装）。`ScrollAlign` は Nearest（見えていれば動かさない）・Top・Center・Bottom である。GPUI の `ScrollStrategy`（`uniform_list.rs` 84〜99 行目）と同じ 4 つにした。Avalonia は `ScrollIntoView(int)` を持つ（`VirtualizingStackPanel.cs` 635〜720 行目）。Flutter には番号で動かす API が無い。`VisibleRange` は、見えている行の番号の範囲で、layout の後の batch で書く。GPUI の `ListScrollEvent` の `visible_range` に当たる（`list.rs` 172〜184 行目）。矢印キーで動く部品（ListBox など）は、この 2 つを使う
- **キーボードでの移動:** Tab は、作った行（Cached を含む）の中のフォーカスできるノードを、§7.1 の順でたどる。フォーカスしたノードを見える所まで動かすと、範囲がついて動くので、1 つずつなら並びの全部をたどれる。Flutter の Tab も作ったノードだけをたどり（`widgets/focus_traversal.dart` 590〜612 行目）、250 画素のキャッシュで 1 つずつ進む。たどる途中で、作った範囲の端の先にまだ項目があるときは、`IVirtualizedFocusHost`（§3.4.2）で、その場で次の行を作って続ける。作るのは、範囲の端から `CacheExtent` 1 つ分の長さまでで、その中にフォーカスできるノードが無ければ、Tab は並びを出る。上限が無いと、フォーカスできるノードの無い 1 万行に Tab が当たったとき、1 回のキーで全部を作る
- **a11y:** 行ごとに Active・Cached・持った行のどれかを持つ。a11y の木に Active の行だけを載せることと、項目の数と位置の報告、a11y へのフォーカスの知らせは、a11y の木を作る行 P02g で入れる（§3.4.2「v1 a11y との契約」）
- **確かめ方:**
  - Core: 1 万項目の並びで、作る行の数が見える範囲と `CacheExtent` の分だけになる。項目の数を 1 千・1 万・10 万に変えても、layout の pass で layout するノードの数が変わらない。上に項目を足しても、基準の行が画面の同じ位置に残り、行の状態とフォーカスが残る。見積もりと実測が違っても、上へスクロールしたときに基準の行が跳ばない。基準の行が消えたときの規則。範囲の外のフォーカスの行・キャプチャの行・`KeepAlive` の行が残り、それ以外が捨てられる（Scope の Dispose）。`ScrollToIndex` の 4 つの揃え方。`FixedExtent` の箱が行を測らない。Tab が並びの全部をたどり、フォーカスできるノードの無い行が続くと、上限で並びを出る
  - WARP: スクロールした後の行の画素。Cached の行が描かれない
  - 割り当て 0: 作る行が変わらないスクロールのフレーム（ホイールの配送を含む）
  - `VisibleRange` は、layout の後の batch で書く。layout の無いフレーム（範囲の中のスクロール）でも、layout の段の後に書く
  - 計測: `frames` に 1 万項目の並びを毎フレームスクロールする場面を足し、`For` で 1 万行を全部作る形と、フレームの段と layout の pass で比べる。行を作るフレームは、`render` の分を除いた割り当てを測る
  - サンプル: Todo の一覧を `.VirtualFor` に変え、D&D の並べ替えと端の自動スクロールがそのまま動く
  - PR は、作る範囲・大きさのキャッシュ・基準・Cached と持つ行（1 つ目）と、キーボード・`ScrollToIndex`・Todo（2 つ目）に分ける

### 3.4.1 スクロール座標系

スクロールバー・マウスホイールで`ScrollOffset`が変化するたびに、可視アイテムすべての`LayoutState.Rect`を書き換えて`Layout`dirtyを立てると、60/120fpsスクロール時に極めて重くなる。

仮想化した箱の行の`LayoutState.Rect`は、コンテンツ全体の仮想座標系（Virtual Canvas Space、スクロールオフセットを差し引く前の絶対座標）で保持する。スクロール位置の変化は Layout の無効化ではなく、リスト容器へ `Invalidate(..., ChangeKind.TransformProp)` し、`PaintCommand.ClipRect` と `PaintCommand.Transform(Matrix3x2.CreateTranslation(0, -scrollOffset))`（§5.0）のパラメータ変更として扱う。同一フレーム内で DisplayList と HitTestList を再構築してから次のポインタイベントのヒットテストに使う（§2.10）。レイアウトの再計算が必要になるのは、Viewport Reconciliation によって新規アイテムが実際に追加された場合、またはアイテムの実測サイズが判明して`MeasuredExtents`が更新された場合のみとする。

**V2（MoonBit 版で到達。C# 版で再到達させる）:** 仮想化なしの ScrollView でこの契約を確認した。offset 変更後も子の仮想座標は動かず、layout は増えない。クリップ外の Button が translate 後に画素として出る。ヒットは `InverseTransform`（translate の逆）とクリップ済み bounds。

**V3（MoonBit 版で到達。C# 版で再到達させる）:** 同じ契約の上に項目を動的追加した。Add は `Invalidate(Size)`、スクロールは `TransformProp`。item2 の `y=232` は offset=64 後も不変。

**スクロールする箱（V2 の Grill でオーナーが決定、Issue #343）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3。Taffy 0.13.0 を固定し、feature `content_size` を使う）と、Taffy main（0.15.0、e82f526）を読んで決めた。§3.2 の計測の呼び方が引く Taffy v0.15.1 とは別に、main の e82f526 を固定して読んだので、Taffy の版を上げるときは両方の引用を見直す。以下、Flutter のパスは `packages/flutter/lib/src/` から、Flutter の Windows の組み込みは `engine/src/flutter/shell/platform/windows/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。

- **layout は CSS の `overflow` の意味:** 子は、スクロールする箱でも、箱の内容領域の中で普通の箱と同じく layout する。はみ出した分は、スクロールできる範囲として記録するだけである。スクロールする箱は BFC を作り、マージンを相殺しない（Taffy 0.13.0 の `compute/block.rs` 496〜514 行目）。flex の項目としては、最小の内容の寄与を flex-basis で打ち切る（同 `compute/flexbox.rs` 1063〜1065 行目、main 1525 行目）。GPUI は Taffy のままである。Flutter（`widgets/single_child_scroll_view.dart` 455〜460 行目、`_getInnerConstraints`）と Avalonia（`Avalonia.Controls/Presenters/ScrollContentPresenter.cs` 432〜434 行目）は、スクロールの軸で子に無限の空きを渡す。XylemUI の layout は CSS の部分集合なので（§3.1）、Taffy の Chrome の比べを基準に保てる形を採る。Taffy の XML テストのうち、Block と Flex だけで V2 の機能（`overflow`・`scrollbar-width`・`flex-basis: content`）を使う 54 件（block 23、blockflex 2、flex 21、leaf 8）を基準にする。実装（V2、Issue #347）では、そのうち 49 件が通る。残る 5 件（`block_margin_y_collapse_through_blocked_by_overflow_x_hidden`・`_x_scroll`・`_y_hidden`・`_y_scroll` と `block_height_stretch_margins_siblings`）は、スクロールする箱がマージンの相殺を止める一方で、その周りの兄弟と親のマージンを Chrome が相殺するテストである。XylemUI はマージンを相殺しないので（§3.2）、ほかの相殺のテストと同じ理由で除外の一覧に置く。RTL の 2 件（`block_overflow_scroll_direction_rtl`・`block_scrollbar_rtl`）は行 P03b、Grid の 1 件（`flex_container_baseline_column_scroll_container_clamped`）は行 P02f に残す
- **`overflow` の値:** `Visible`・`Clip`・`Hidden`・`Scroll` を軸ごとに持つ（`LayoutStyle.OverflowX`・`OverflowY`）。`Hidden` と `Scroll` の箱はスクロールする箱で、その軸では自動の最小サイズが 0 になる。`Clip` は切るだけで、スクロールする箱にしない（Taffy 0.13.0 の `style/mod.rs` 354〜391 行目の `is_scroll_container` と `maybe_into_automatic_min_size`、軸ごとの使い方は `compute/flexbox.rs` 830〜831 行目）。`Auto` と、片方が visible ならもう片方を auto と計算する CSS の規則は、Taffy と同じく持たない（Taffy の Chrome のテストは、指定した値を記録している）。ホイールが動かすのは `Scroll` の軸だけで、`Hidden` の軸はアプリの `ScrollTo` でだけ動く。CSS Overflow 3 の `hidden` は、利用者の操作ではスクロールせず、プログラムからはスクロールできる箱である。GPUI も、ホイールの量を `Overflow::Scroll` の軸にだけ渡す（`gpui/src/elements/div.rs` 3354〜3370 行目）
- **ベースライン:** 縦がスクロールする箱（`OverflowY` が `Hidden` か `Scroll`）のベースラインは、自分の枠の箱の中に収める。中身がスクロールで動いても、行の並びが揺れない（Taffy 0.13.0 の `compute/flexbox.rs` 1519〜1521・2034〜2038 行目）
- **スクロールバーの幅:** `LayoutStyle.ScrollbarWidth`（既定 0）は、`Scroll` の軸でだけ、内容領域の内側に場所を取る（縦にスクロールするなら右、横なら下。Taffy 0.13.0 の `compute/flexbox.rs` 458〜471 行目、`compute/block.rs` 443〜448 行目）。既定の 0 では場所を取らない。比べた 3 つの見えるスクロールバーは、中身に重ねて描く別の部品で、場所を取らない（Flutter の `widgets/scrollbar.dart` 2268〜2271 行目、Avalonia の Fluent の `ScrollViewer.xaml` 69〜71 行目の `AllowAutoHide`、zed の `ui/src/components/scrollbar.rs` 1257〜1264 行目）。見えるスクロールバーは行 B10 の部品で作る（D14 の Grill で §13.1 の表が B10 に置いた。Grill の 12 巡目、Issue #927）
- **スクロールできる範囲:** Taffy main の `scrollable_overflow_rect` の求め方にする（`tree/layout.rs` 603 行目、最大の位置は 693〜712 行目）。スクロールする箱は両軸とも自分の枠の箱だけを親に寄与し、`Clip` はその軸だけを止める（`compute/common/scrollable_overflow.rs` 25〜62 行目）。末尾の padding はスクロールする箱だけが足す（`compute/block.rs` 871〜882 行目）。Taffy 0.13.0 の `content_size` は、Visible の軸だけが子の内容を伝える古い形（`compute/common/content_size.rs` 8〜34 行目）。Flutter は `max(0, 子 − 自分)`（`single_child_scroll_view.dart` 444〜453 行目）、Avalonia は子の bounds に margin と padding を足した `Extent`（`ScrollContentPresenter.cs` 532〜533・570〜583 行目）、GPUI は子の bounds の和から自分で求める（`gpui/src/elements/div.rs` 1985〜2013 行目）。Taffy のテストが持つ Chrome の `scroll_width`・`scroll_height` とも比べる。範囲は、スクロールする箱についてだけ、layout が確定させた子孫の箱をたどって求める（`LayoutEngine.ScrollableOverflowOf`）。layout の pass の後に状態を持つ箱へ書くときと、ホイールが状態の無い箱を動かすときに求める。Taffy は、どのノードの layout でも矩形を求める。XylemUI の最初の実装もノードごとに求めたが、`layout` の S6b の場面で、1 か所を変えた後の layout が main より約 17 % 長かった（`docs/benchmarks/v2-scroll.md`）。葉は、内容が自分の内容の箱からはみ出したときだけ、内容の右と下の辺をキャッシュに残す（`LayoutState.ContentOverflows`）。この走査は、変わらない部分木もたどる。10,101 ノードの S6b の木を 1 つのスクロールする箱に入れると、1 か所を変えた後の layout の pass（約 22 µs）に、範囲を書く 106〜117 µs が足される（PR #348 のレビュー）。行 V3b で、変わらない部分木の分を使い回す（V3 の Grill、Issue #363）。ノードごとに、そのノードの部分木がはみ出す量を、その値が古いかどうかの印と一緒に覚え、layout の pass が部分木のどの矩形も変えなかったノードは、覚えた値を使う（下の「覚えた値を古いとする印」）。覚える先は `UiNode`（576 バイトで上限）ではなく、ノードの番号で引く測りのキャッシュ（`MeasureCache`）の側の配列にする。Taffy も、キャッシュから返したノードの layout の結果（`content_size` を含む）を求め直さないので、たどる量が layout し直したノードの数で決まる（Taffy 0.13.0 の `tree/layout.rs` 161〜166 行目の `LayoutOutput`、`compute/mod.rs` 174〜186 行目の `compute_cached_layout`）。どのノードの layout でも求める形は、上に書いたとおり約 17 % 長かったので採らない。`Versions.DescendantLayout` は、部分木の矩形が変わったときに最も近い layout 境界まで上がるだけで、境界の上の祖先には届かない。
  - **覚えた値を古いとする印（V3b の Grill でオーナーが決定、Issue #372）:** layout の pass が commit したノード（大きさを確定させたノード）に、覚えた値が古いという印を立てる。commit は layout root から下へ進むので、commit したノードは layout root の下でつながった部分木になり、印を立てるのにたどる必要は無い。それに加えて、layout root ごとに、その親から親の鎖を上がって印を立てる。上がるのを止めるのは、もう印のある祖先と、スクロールする箱（どちらかの軸が Hidden か Scroll）である。スクロールする箱には自分の印を立ててから止まる。スクロールする箱は親に自分の枠の箱しか渡さないので、その外の値は変わらない。Clip だけの箱は、もう一方の軸の中身を親に渡すので止めない。layout root そのものがスクロールする箱でも、その親から上がる。layout root は、自分の枠の箱を変えて layout を終えることがある。V3b の無作為なテストでは、最後の入力で layout し直したスクロールする箱の高さが 12 から 0 になり、親に印を立てない形では、親の範囲が古い箱のまま残った（#376 の実装）
  - 範囲を書くときは、印の無いノードの覚えた値をそのまま使い、印のあるノードだけを直下の子の覚えた値から求め直して、印を下ろす。範囲を書く仕事は、変わったノードの数と、そこからスクロールする箱までの深さで決まる。印を下ろすのは範囲の求め直しだけで、ほかのどこでも下ろさない。新しいノードは、解放したノードの番号を使い回すときも、印を持って始まる（`UiTree.CreateNode` が覚えた値を消す）。layout される前に範囲が読まれることがあるので（子を足した後、layout の pass の前に、ホイールが状態の無い箱の範囲を読むとき）、commit の印だけでは足りない（#373 のレビュー）。求め直しは、スクロールする箱でない子の中へは必ず下りるので、印のあるノードの親は、スクロールする箱でない限り、やはり印を持つ。上がる途中でもう印のある祖先に当たったら、その上も印を持っているので止めてよい。印の無いノードの下に印が残るのは、誰も範囲を読まなかったスクロールする箱とその中だけである。外の箱はその箱の枠の箱しか読まず、中から来る新しい印もその箱で止まるので、食い違わない
  - layout を通らずに範囲が変わる経路は無い。範囲の入力（矩形、style、子の並び、文字の葉の内容）は、どれも変わると layout の印を付け、layout の pass で commit される。スクロールの位置と変換は描画の段の平行移動で、範囲に入らない（下の「位置は描画とヒットテストでの平行移動」）。キャッシュから返した子が別の位置に置かれるときは、置いた親が commit されて印を持つので、親が求め直す。子の覚えた値は自分の padding の箱の角からの値なので、位置が変わっても使える
  - Blink（Chromium main eb1c4e67）も、深いはみ出しの再計算に専用の印を持つ。印は `Container()` の鎖を根まで、または印の付いた self-painting layer まで上がり（`third_party/blink/renderer/core/layout/layout_object_inl.h` 14〜50 行目）、変化を親に伝えるのを止めるのは、両軸を切る箱か layout containment の箱で、求め直すときに止める（`layout_box.cc` 3380〜3386 行目）。求め直すのは印のある箱だけで、直下の子の覚えた値から 1 段だけ求める（`layout_box.cc` 3409〜3437 行目、`scrollable_overflow_calculator.cc` 28〜70 行目）。XylemUI は、変化が止まる箱で印も止めるので、上がる量が少ない。結果は同じである。Blink の印は、範囲だけでなく見た目のはみ出しも扱うので、根まで上がる
  - layout 境界を Blink に合わせる形（大きさが固定で両軸を切る箱だけを境界にする。`layout_object.cc` 1551〜1560 行目）にすれば `DescendantLayout` をそのまま使えるが、採らない。はみ出しが Visible の固定の箱が境界でなくなり、その中の 1 か所の変更で外側の祖先まで layout し直す。スクロールする箱が無い木でも layout が重くなり、範囲のために layout 全体を払うことになる。Taffy の `mark_dirty` は、キャッシュがもう空のノードに当たるまで親の鎖を根まで上がり、境界を持たない（v0.13.0 の `src/tree/taffy_tree.rs` 877〜900 行目）。Flutter 3.47.8・Avalonia 12.1.4・GPUI v1.25.3 は、範囲を直下の子の大きさか bounds から求め（Flutter `widgets/single_child_scroll_view.dart` 444〜453 行目、Avalonia `ScrollContentPresenter.cs` 570〜583 行目、GPUI `crates/gpui/src/elements/div.rs` 1990〜2011 行目）、深いはみ出しを数えないので、この印を持たない
  - **確かめ方（§12.1 の層）:** 第 2 層（Core）で、無作為な変更（大きさ、overflow の切り替え、`Hidden`、`Position.Absolute`、子の足し引き、文字の葉のはみ出し）の後に、覚えた値を使った範囲が、覚えた値を使わずに全部たどった範囲と一致する（`LayoutRandomTests` の形）。印を立てる所と止める条件にミュータントを当てる
  - **費用:** 10,101 ノードの S6b の木を 1 つのスクロールする箱に入れ、1 か所を変えたとき、範囲を書く時間（V2 で 106〜117 µs）が、変わった道の長さで決まる量になる。すべてを layout し直すとき（窓の大きさの変更）は、範囲を書く時間が今と同じで（すべてをたどる）、layout の pass が main と同じ範囲に収まる。スクロールする箱の無い `layout` の場面（S6b・L1a）も、main と交互に測って同じ範囲に収まる
- **位置は描画とヒットテストでの平行移動:** スクロール位置が変わっても layout をやり直さない。子の `LayoutState.Rect` は変わらず（上の「スクロール座標系」）、描画の段が子を −offset 平行移動する。無効化は `ChangeKind.TransformProp`（Paint と HitTest の印、layout の印は付けない）。V1 までの `SetTransform` は `ChangeKind.Color` で無効化しており、`TransformProp` は印の対応表にあるだけだった。Flutter は `markNeedsPaint` だけで layout をやり直さず（`widgets/single_child_scroll_view.dart` 402〜405 行目）、`pushClipRect` の中で `paintChild(child, offset + _paintOffset)` で描き、ヒットも同じ移動で戻す（545〜560・592〜600 行目）。GPUI は prepaint で子を `with_element_offset(scroll_offset, …)` の中に置き（`div.rs` 2033 行目）、Taffy の結果には入れない。Avalonia は位置が変わるたびに `InvalidateArrange` し、子を負の位置に arrange し直す（`ScrollContentPresenter.cs` 491・800〜807 行目）
- **描く順と切る範囲:** `overflow` が `Visible` でない箱は、自分の影・背景と枠線・ヒット領域・描く関数・文字の後、子の前に、子を padding の箱（枠線の内側）で切る（`PushClip`）。角丸の箱は、枠線の内側の角丸（外の半径から枠線の幅を引いた値）で切る。CSS と同じである。スクロールする箱は、その中で子を −offset 平行移動する（平行移動だけなので状態を作らない、§5.0）。自分の箱とヒット領域は動かない。ヒットテストは、今のクリップと平行移動の中に書いたヒット領域をそのまま使う（§5.0「ヒット領域と `DrawingContext`」）。スクロールする箱は、ハンドラが無くても自分のヒット領域を書く。子の無い所の上でも、ホイールが箱に当たる
- **状態の置き場所:** `ScrollState` は、`UiTree` がノードから引く表に持つ。`UiNode` には置かない。スクロールする箱は木の中の少数で、ほかのノードに欄を持たせない。ノードを解放すると、表から外して状態を切り離す。`LayoutStyle` は `OverflowX`・`OverflowY`・`ScrollbarWidth` で 216 バイトから 224 バイトになり、`UiNode` は 568 バイトから 576 バイトになった。`ScrollbarWidth` を `Half` にしても、詰め物で 224 バイトのままだった
- **範囲に収める時:** 位置は `[0, max(0, 内容 − 見える大きさ)]` に収める。ホイールで変えたときと、layout の pass のたび（内容が縮んだとき）の両方で収める。Avalonia は `CoerceOffset` で、`Extent` か `Viewport` が変わるたびに収め直す（`Avalonia.Controls/ScrollViewer.cs` 699〜720・779〜786 行目）。Flutter は `applyContentDimensions` から `correctForNewDimensions` で直す（`widgets/scroll_position.dart` 642〜700 行目）。GPUI は次の prepaint で収める（`div.rs` 2474〜2489 行目）。範囲の無い状態（付けていないか、ノードの最初の layout の前）の `ScrollTo` は、0 以上にだけ収めて持ち越し、最初に書く範囲に収める。アプリは、根の関数の中で一覧の始めの位置を決められる。GPUI の `ScrollHandle` も、位置を次の prepaint まで持つ。Flutter の `ScrollController` は `initialScrollOffset` を持ち、位置を作るときに渡す（`widgets/scroll_controller.dart` 75〜94・310 行目）
- **layout が出す値を Signal に書く時:** `ScrollState.MaxOffset` と `Viewport` は、layout の pass の後、描画の段の前に、1 つの batch で書く。layout の中で書くと、Effect が layout の中で走って木を変える。等しい値は書かない。layout の済んだノードに状態を付けたときは、その場で書く。位置の変化は layout の pass を流さないので、ホイールが状態の無い箱に付けた状態は、そうしないと範囲が 0 のままで、次のホイールが位置を 0 に戻した（PR #348 のレビュー）。Avalonia の `ScrollChanged` は `LayoutUpdated` から出る（`ScrollViewer.cs` 190・881 行目）。Flutter の `ScrollMetricsNotification` も layout の後に出る
- **公開の API:** `Elements.ScrollView(Element child, ScrollState? state = null)` は、縦にスクロールする箱（`OverflowY = Scroll`）を作る。一般の形は `.Overflow(Overflow x, Overflow y)` と `.ScrollState(ScrollState)` で、`ScrollView` はその近道である。`state` を渡さなければ、箱が自分で持つ。比べた 3 つは、どれもアプリが位置を読み書きできる（Flutter の `ScrollController` の `offset`・`jumpTo`、`widgets/scroll_controller.dart` 179・239 行目。GPUI の `ScrollHandle` の `offset`・`max_offset`・`set_offset`、`div.rs` 4264・4269・4400 行目。Avalonia の `Offset`・`Extent`・`Viewport`、`ScrollViewer.cs` 35・28・41 行目）。位置の Signal だけを受ける形（`.ScrollOffset(signal)`）は、ホイールが書く先と、最大値を読む口が無いので採らない

```csharp
public enum Overflow : byte { Visible, Clip, Hidden, Scroll }

public sealed class ScrollState
{
    public IReadOnlySignal<Vector2> Offset { get; }     // 今の位置（論理画素）。ホイールと ScrollTo が書く
    public IReadOnlySignal<Vector2> MaxOffset { get; }  // 内容 − 見える大きさ（0 以上）。layout の後に書く
    public IReadOnlySignal<Size> Viewport { get; }      // 見える大きさ（padding の箱）
    public void ScrollTo(Vector2 offset);               // 範囲に収めて書く
}
```

- **名前:** `Overflow` は、Taffy・GPUI と同じく、型（列挙）と `ElementExtensions` の拡張メソッドの両方の名前になる。`ElementExtensions` の中では、メソッドの名前が型の名前より先に見つかり、`Overflow.Scroll` が CS0119 になる（V2 の設計で、リポジトリの設定の scratch のプロジェクトでコンパイルして確かめた）。`ElementExtensions` の中だけ `XylemUI.Overflow.Scroll` と書く。アプリと、ほかのクラスでは起きない
- **ホイールの単位:** 論理画素で渡す。1 ノッチ（`WHEEL_DELTA` 120）は、縦が `SPI_GETWHEELSCROLLLINES` の行数 × 100/3 画素、横が `SPI_GETWHEELSCROLLCHARS` の文字数 × 100/3 画素で、既定の 3 なら 100 画素である。Flutter と同じ（Chromium の値、`flutter_window.cc` 469〜479 行目）。設定は `WM_SETTINGCHANGE` で読み直す（GPUI の `gpui_windows/src/system_settings.rs` 15〜95 行目）。Avalonia は設定を読まず、1 ノッチを 50 画素にする（`ScrollContentPresenter.cs` 777・785 行目）。GPUI は行で渡し、ウィンドウの行の高さを掛ける（`gpui/src/interactive.rs` 614〜619 行目）。画素で渡すと、利用者のハンドラは行の高さを知らなくて済む。`WHEEL_PAGESCROLL` は 3 つとも別に扱わないので、扱わない。120 より小さい量（タッチパッド）は、溜めずに分数で渡す（3 つとも同じ）。I1c からは、タッチパッドのパンを DirectManipulation で受ける。ホイールのメッセージで受けるのは、DirectManipulation を作れなかったウィンドウのタッチパッドと、ホイールしかないタッチパッドだけである（§7「タッチとペン」の I1c）。正の値は位置が増える向き（下と右）にする。Windows の縦のホイールは上に回すと正なので符号を反転し、横は右が正なのでそのまま使う
- **ホイールを配る相手:** 当たったノードから、Down などと同じ経路（capture と bubble）で配る。スクロールする箱は bubble で受け、範囲に収めた位置が実際に変わるときだけ受け取って `StopPropagation` する。端にいて位置が変わらなければ、外側の箱へ渡る（スクロールの連鎖）。Flutter は、位置が変わる Scrollable だけが `PointerSignalResolver` に名乗り出て、最初の（最も深い）ものが受ける（`widgets/scrollable.dart` 954〜966 行目、`gestures/pointer_signal_resolver.dart` 86〜93 行目）。Avalonia は `e.Handled = !IsScrollChainingEnabled || offsetChanged`（`ScrollContentPresenter.cs` 796 行目、連鎖は既定で有効）。GPUI は止めずに、ホバー中のスクロールする箱すべてに量を配る（`div.rs` 3339〜3384 行目）。ボタンを押してキャプチャしている間も、当たったノードから配る（Flutter と GPUI。Avalonia はキャプチャしたノードに配る、`Avalonia.Base/Input/MouseDevice.cs` 232〜246 行目）
- **Shift で横:** マウスの、Shift を押した縦のホイールは、スクロールする箱の側で横のスクロールにする（Flutter の `scrollable.dart` 933〜951 行目はマウスだけ、Avalonia の `ScrollContentPresenter.cs` 764〜769 行目）。入力の層は来たままの量を渡す。GPUI はバックエンドで変える（`gpui_windows/src/events.rs` 555〜585 行目）
- **滑らかなスクロール:** しない。ホイールで位置をすぐ変える。3 つともアニメーションさせない（Avalonia の `ScrollContentPresenter.cs` 794 行目、Flutter の `widgets/scroll_position_with_single_context.dart` 210〜236 行目、GPUI の `div.rs` 3378〜3382 行目）
- **後の行に送るもの:** DirectManipulation で受けるタッチパッドのパンと慣性（Flutter の `flutter_window.cc` 805〜815 行目、GPUI の `gpui_windows/src/direct_manipulation.rs` 97〜106 行目）は行 I1 で入れた（形は §7「タッチとペン」の I1c、Issue #400・#404）。タッチのドラッグでのスクロールと慣性も同じ節の I1b で入れた。キーボードでのスクロールと、フォーカスしたノードを見える所まで動かすことは行 K1 で、§7「キーの入力とフォーカス」に書く。見えるスクロールバーは行 B10（§13.1 の表）
- **ドラッグ中の自動スクロール（行 DD1）:** D&D の間、像（無ければポインタの点）がスクロールの箱の見える範囲の外へ出たら、箱を動かす。決まりは §7「ドラッグ＆ドロップ」の「端の自動スクロール」に書く。ホイールと違い、端に着いた箱から外側の箱へは渡さない
- **確かめ方:**
  - layout: 上の Taffy の 54 件のうち、マージンの相殺の 5 件を除く 49 件が通る。`scroll_width`・`scroll_height` を持つノードは、スクロールできる範囲が Chrome と一致する
  - WARP: 箱の外にあって切られていたボタンが、位置を変えた後に画素として出る（MoonBit 版の V2 と同じ到達点）。箱の外は切られる
  - Core: 位置を変えても layout が走らない（回数が増えない）。子の仮想座標は変わらない。スクロールした子をクリックすると当たり、切られた部分では当たらない。内容が縮むと位置が範囲の中に戻る。スクロールの連鎖。マウスの Shift で横になる
  - 本物のウィンドウ: `WM_MOUSEWHEEL` の 1 ノッチで、設定の行数 × 100/3 画素動く。`WM_MOUSEHWHEEL` で横に動く。動いた後のフレームが Present する
  - 割り当て 0: ホイールでスクロールするフレーム（配送を含む）
  - 計測: `frames` に、1,000 個の箱を ScrollView に入れて毎フレーム位置を変える場面を足し、描画の段と layout の pass（0 のはず）を、main の `--tree` と比べる
  - サンプルは作らない。追加とスクロールする一覧の TODO のサンプルは行 V3

### 3.4.2 Active/Cached/Releasedの3段階モデル

TextField・selection・focus・animation・IME・local state・GPUリソースを持つコンポーネントでは、画面外になった瞬間に破棄すると状態が失われる。マテリアライズされたアイテムを3段階で扱う。

```text
Active   （可視範囲内）          : 通常通りLayout/Paint/入力対象
Cached   （viewport ± CacheExtentの範囲、可視範囲外だが近傍） : materialize済みのまま維持（Dispose しない）。
                                  大きさを測るために layout するが、描かず、ヒットさせない。Scope・local state・IME状態等は保持される
Released （CacheExtentの外まで離れた場合）: §2.3のScope機構でDisposeする
```

`CacheExtent`（可視範囲の前後にどれだけ余裕を持たせてCachedを維持するか）は、既定で前後 250 論理画素とし、`VirtualOptions.CacheExtent` で変えられる（§3.4「P02e で入れる形」）。CacheExtent の外でも、フォーカス・ポインタのキャプチャ・D&D の元を含む行と、`.KeepAlive` の行は捨てずに持つ。この3段階化により、Reactライブラリ系の仮想化実装（および WPF の `VirtualizingStackPanel` のコンテナ再利用）より一歩進んだ「state preservation」をGUIフレームワークとして明示的に提供できる。

**v1 a11yとの契約**: a11y の木は、ノードの上の `AccessibilityInfo`（§4.4.1、§11.4）から作る別の木である（D3 の Grill、行 P02g）。仮想化リストでは、**a11yツリーに現れるノードは`Active`なアイテムに対応するmaterialize済みUiNodeだけ**とする。`Cached`と`Released`はノードとして載せず、仮想化した容器は項目の数と位置を報告する（Flutter の `scrollChildCount`、`packages/flutter/lib/src/semantics/semantics.dart` 5838 行目）。

**フォーカスとの契約:** フォーカスを持つ行は、viewport が離れても Released にせず、捨てずに持つ。持った行は layout も描画もヒットもさせず、ホイールで離れた位置を勝手に戻さない（Flutter・Avalonia と同じ。§3.4「P02e で入れる形」の「範囲の外へ出た行」）。フォーカスの移動がその行を見える所まで動かすことを求めたときだけ、その行の番号へスクロールする。持った行のうちフォーカスのある行は、フォーカスを持つので、並びの箱の `clips_children` の外でも a11y の木に残る。AccessKit は IsOffscreen を出さない（§4.4.1「仮想化した並び」、Issue #637）。フォーカスが a11y の木に無いノードに残る状態は作らない（P02e の Grill、Issue #606）。

**仮想化境界のキーボード移動:** `FocusManager` は仮想化コンテナ境界を検知する。可視末尾（または先頭）のフォーカス可能ノードから次（前）へ進もうとしたとき、UI ツリー走査を打ち切り、コンテナへ「次の論理インデックスを materialize し scroll-into-view せよ」と要求する。

```csharp
internal interface IVirtualizedFocusHost
{
    // フォーカスのある行の次（Shift+Tab は前）から、まだ作っていない行を、走査が見つけた次の行の手前か、作った行が
    // CacheExtent 1 つ分の長さになるまで、その場で作る。next は走査がリストの中に見つけた次の行（無ければ none）。
    // 行を作ったら true を返し、走査をやり直す。
    bool MaterializeBeyond(NodeHandle row, NodeHandle next, bool backward);
}
```

これによりキーボードだけで仮想化リスト全件を走査できる。このフックは内部のもので、矢印キーで動く部品は、公開の `VirtualListState.ScrollToIndex` と `VisibleRange` を使う（§3.4「P02e で入れる形」）。行 B4 は、作った範囲の外の行へ矢印で動くために「インデックスの行をその場で作ってフォーカスする」公開の口を、PageUp・PageDown のために行の位置を引く口（今は内部の `IVirtualHost.PositionOf`）の公開を `VirtualListState` に足す（Grill の 10 巡目でオーナーが決定、Issue #917。形は行 B4 の設計で書く）。`Tab` がリストを抜けてよいかは `TabIndex` と FocusScope の通常規則に従う。ただし、走査が作った範囲の端に着き、その先にまだ項目がある間は、先に `MaterializeBeyond` で次の行を作って走査を続ける。走査がリストの中で、まだ作っていない項目を飛び越して次の行（範囲の外に持った行）へ進むときも同じである。作るのは `CacheExtent` 1 つ分の長さまでで、その中にフォーカスできるノードが無ければ、Tab はリストを抜ける（#614 の実装）。

---

## 4. テキスト / 国際化

### 4.1 シェーピング・ラスタライズ：HarfBuzz + OS のラスタライザ（Linux は FreeType）（自作原則の意図的な例外）

比較対象: HarfBuzz+FreeType(+BiDi)のP/Invoke、stb_truetypeのみ、OpenTypeシェーピングのフルスクラッチ自作、簡易自作(ラテン+基本CJKのみ)、OS のテキストスタック（DirectWrite / Core Text）への全面委譲。

**採用: シェーピングは HarfBuzz。ラスタライズは Windows で DirectWrite、macOS で Core Text、Linux で FreeType（§5.0.3、T4 の Grill、Issue #157）。**
理由: テキストシェーピングは「仕様自体が継続的に更新され続ける」領域（Unicode年次改定、絵文字・新スクリプト・グラフェムクラスタ規則の追加）であり、自作は継続開発コストを永続的に負うことを意味する。Flutter自身もこの層は自作せず`minikin`層を介してHarfBuzzに委譲しており、「Flutter級」を目指す上でも整合的な選択。stb_truetypeは合字・カーニング・複雑スクリプトに非対応で§3要件を満たせないため却下。OS のテキストスタックへの全面委譲は、プラットフォームごとに改行・BiDi・キャレットの挙動が変わり、§4.3 の caret geometry を共通化できないため却下（フォント調達とフォールバック解決だけは OS に委譲する、§4.5）。

HarfBuzz と FreeType は C API なので、`XylemUI.Text` から `LibraryImport` で直接呼ぶ（§2.9）。DirectWrite は COM の vtable で、Core Text は C の関数で呼ぶ（§2.9）。HarfBuzz は UTF-16 の入力（`hb_buffer_add_utf16`）を受け付けるため、テキストバッファ（`ReadOnlySpan<char>`）を変換せずに渡せる。

**テキストパイプライン全体像とフォントフォールバック×シェーピングの相互作用**

HarfBuzz自身がBiDi・改行・段落レイアウトを責務外と明言している点はこれまでの決定（§4.2でBiDiを自前実装）で認識していたが、**フォントフォールバックとシェーピングの相互作用**を過小評価していた。「日本語+絵文字+ラテン文字+アラビア語」のような文字列は複数フォントに分割されるが、単純にcodepoint単位で切り替えてはならない（結合文字+ベース文字、絵文字+異体字セレクタ等はグラフェムクラスタとして不可分に扱う必要がある）。HarfBuzzは同一フォント・方向・スクリプト・言語を共有する「run」を入力として想定するため、BiDi区間・スクリプト区間・フォントフォールバック区間・グラフェムクラスタ境界の4つが互いを制約し合う形で正しいパイプラインを組む必要がある。

**シェーピングと改行(UAX#14):** 改行位置が確定しないと正しいシェーピングができないスクリプトが存在する。

- **アラビア語・シリア語等の結合筆記体**: 文字の形状は語頭(Initial)/語中(Medial)/語尾(Final)/独立(Isolated)の4つの文脈依存字形(Contextual Forms)を持つ。段落全体を1つのrunとしてシェーピングした後に途中で改行を入れると、本来行末で「語尾形」になるべき文字が「語中形」のままになり、次行の先頭文字も「語中形」から始まってグリフ結合が視覚的に崩壊する。
- **ハイフネーション・行末トリム**: UAX#14 は改行可能位置を決めるだけであり、辞書ベースのハイフネーションではない。v1 は UAX#14 の改行と明示的な soft hyphen（`U+00AD`）および行末スペースのトリムのみ。辞書ハイフネーションは v2 以降。soft hyphen が採用された行では行幅と直前文字のカーニングが変わる。行末の半角スペースは幅計算から除外しないと右端揃えが破綻する。

**2パス方式を採用する。**

```mermaid
flowchart TD
    A["テキスト（string、UTF-16）"] --> B["UAX#29: グラフェムクラスタ境界検出(自前実装)"]
    B --> C["UAX#9: BiDi解析→段落レベルでの埋め込みレベル決定(自前実装)"]
    C --> D["Unicodeスクリプトプロパティによるscript run分割"]
    D --> E["フォントフォールバック解決(§4.5)によるfont run分割<br/>範囲と言語を OS に渡し、返った長さを run にする（F1）<br/>※グラフェムクラスタ境界をまたいで分割しない。T1 までは OS が切らないことをテストで確かめ、T1 で境界に合わせて切り直す"]
    E --> F["BiDi埋め込みレベル区間 × script run × font run の積集合でHarfBuzz入力runを確定"]
    F --> P1["Pass1: 概算幅計測<br/>UAX#14で改行候補点(Break Opportunities)をマーク<br/>各クラスタの概算アドバンス幅を累積"]
    P1 --> BREAK["available_widthを超える最初の折り返し候補位置を特定 → LineBreakResult"]
    BREAK --> P2["Pass2: 行境界のコンテキスト再シェーピング<br/>unsafe-to-break範囲を含むrunのみ再シェーピング"]
    P2 --> J["行ごとにUAX#9 L2(埋め込みレベルに基づく反転)を適用し視覚順へ並べ替え → LineLayoutResult"]
    J --> K["ラスタライズ（Windows: DirectWrite、macOS: Core Text、Linux: FreeType、§5.0.3）→グリフアトラス"]
```

リッチテキスト（§4.8、D9 の Grill）では、F の積集合に、レイアウトの範囲（書体・大きさ・言語・字間・OpenType の機能）の境界も加え、範囲ごとの大きさ・言語・機能を HarfBuzz に渡す。字間は、シェーピングの後にクラスタの送りに足す。描画の範囲（色・背景・装飾・リンク）の境界では分けない（行 T12）。

**Pass1（幅計測）**: UAX#14で改行可能候補点をマークしつつ、各クラスタの概算アドバンス幅（行境界のコンテキストを考慮しない、通常のシェーピングによる暫定値）を累積し、`availableWidth`を超える最初の折り返し候補位置を特定する。この段階の結果はあくまで「どこで折り返すか」の決定に使うものであり、最終的な描画には使わない。

**Pass2（行境界のコンテキスト再シェーピング）**: Pass1で確定した改行位置の前後（行末および次行行頭）について、**HarfBuzzがunsafe-to-breakと判定したクラスタを含む範囲**を再シェーピングする。結合文字の文脈依存字形・行末スペースのトリム・soft hyphen の可視化を反映する。行の内部でunsafe-to-breakに含まれない部分はPass1の結果を使い回す。単純な「境界の1グリフ隣」では合字・複雑スクリプトで足りない。

**Pass2後の幅再オーバーフロー**: Pass2の再シェーピングにより（ソフトハイフンの幅は Pass1 の判定に入れる。前のグリフとのカーニングで Pass2 の幅が変わる分だけが残る。T1b の Grill と実装）、行の物理幅がPass1の前提を超え`availableWidth`をはみ出すことがある。Pass1⇄Pass2を相互に回すと、1文字戻すと縮み進めると溢れる振動で無限ループしうる。

**縮退契約（単調性）**: Pass2で幅が増えてもPass1の改行位置は再計算しない。超過した場合の処理は最大1回の緊急ブレークに限る。

```text
Pass2 width <= availableWidth
  → LineLayoutResult として採用

Pass2 width > availableWidth
  → 緊急ブレーク: unsafe-to-breakを尊重したうえで、はみ出し側のグラフェム境界で1回だけ切る
  → それでも溢れる（1グラフェムが幅を超える等）場合は視覚的オーバーフローを許容し、
    clip（親のoverflow指定）または描画はみ出しとして扱う（§11.2）
  → Pass1へ戻らない。追加の再シェーピングは緊急ブレークで切った新しい行境界に対するPass2のみ（合計最大2回）
```

**キャッシュ設計への影響**: §3.2で導入した`ShapedTextCache`/`LineBreakCache`の2段階キャッシュは、この2パス構造とも整合する。テキスト内容が不変ならPass1の概算シェーピング結果はキャッシュされ、幅制約のみ変わった場合はPass1の改行位置決定とPass2の境界再シェーピングのみ再実行すればよい。

**3層の結果型分離**: `ShapingResult`(Pass1の概算シェーピング結果、幅非依存)・`LineBreakResult`(Pass1で確定する改行位置、幅に依存しキャッシュ対象§3.2)・`LineLayoutResult`(Pass2の境界再シェーピング＋視覚順並べ替え後の最終結果)を独立した型として扱う。将来的なjustification（均等割り付け）・可変フォント・縦書き・ルビ・タブ・インラインオブジェクト・省略記号(ellipsis)対応時に、どの層に手を入れるべきかが明確になる。

```csharp
internal sealed record ShapingResult(GlyphRun[] GlyphRuns);           // 幅に依存しない
internal sealed record LineBreakResult(int[] BreakPoints);            // 幅に依存、§3.2でキャッシュ
internal sealed record LineLayoutResult(GlyphRun[][] Lines);          // 行ごとに再分割・L2適用済み、描画直前の最終形
```

**改行と書記素の決定（T1 の Grill でオーナーが決定、Issue #280）:** Avalonia（自前の UAX#14・UAX#29）、Flutter（skparagraph と SkUnicode の ICU）、GPUI（手書きの規則）を読んで決めた（Issue #280 に行番号）。

- **分け方:** T1 を、T1a（Unicode の表の生成器と表、書記素と改行の候補の列挙、適合のテスト、フォールバックの境界の切り直し）と、T1b（折り返しと内容の幅）の 2 つに分け、この順に入れる（オーナーが決めた、2026-10-26）
- **作るもの:** T1 は `XylemUI.Text` に、Unicode の表の生成器と表（改行の種類、書記素の種類、拡張絵文字、東アジアの幅）、UAX#29 の書記素の列挙、UAX#14 の改行の候補の列挙、折り返し、内容の幅の関数を作る。フォントのフォールバックの境界は、書記素の境界に合わせて切り直す。プロバイダが返した長さが書記素の途中で終わるときは、その書記素の終わりまで伸ばし、書記素の基の文字のフォントで書記素ごと描く。これらを文字の葉の計測関数とキャッシュ（§3.2）につなぐのは行 V1a である。T1b の実装では、画面 1 枚（3,200 文字以上、16 px）を 1 回整形するのに 242〜587 µs（HarfBuzz と改行の候補）、幅 640 px で折り返すのに 4〜19 µs、行を並べる（Pass2）のに 12〜19 µs かかった。幅だけが変わったときは、折り返しと行を並べ直すだけで済む（`docs/benchmarks/t1b-wrapping.md`）
- **行の境界の整形のやり直し（Pass2）:** 上の 2 パスのとおり入れる。比べた 3 つはどれも整形をやり直さず、1 回の整形の結果をクラスタの境界で切る（Avalonia の `ShapedBuffer.cs` 591〜640 行目、skparagraph の `ParagraphImpl.cpp` 681〜697 行目、GPUI の `line_layout.rs` 639〜641 行目）。そのため、行末と行頭の字形や、改行した行のソフトハイフンが正しくならない
- **小書きの仮名（CJ）:** UAX#14 の既定（LB1）のとおり、行頭に置かない種類（NS、strict）に解決する。Avalonia（`LineBreakEnumerator.cs` 1470〜1503 行目）と同じ。CSS の `line-break: normal` のような仕立ては、小書きの仮名を行頭に置く改行を求める要件か不具合の報告が出たら、行を立てる
- **適合のテスト:** §8.13 の `LineBreakTest.txt` と `GraphemeBreakTest.txt` の全行を、例外なしで通す
- **表の作り方:** 生成器は、`vendor/versions.lock` に書いたバージョンと SHA-256 で UCD を取り、C# の `*.g.cs` を出力する。出力はリポジトリに入れる。表の構造は T1a で測って選んだ。1 文字の値（改行の種類 6 ビット、書記素の種類 4 ビット、拡張絵文字、東アジアの幅、Indic_Conjunct_Break 2 ビット、規則が読む一般カテゴリ 3 ビット）を 32 ビットに詰めると、Unicode 18.0.0 では値が 112 種類しかない。そこで、2 段目に値の表（パレット）の番号を 1 バイトで持つ。2 段の表のブロックの大きさを 16〜1,024 で比べると、128 のときが最も小さく 54,080 バイトだった。32 ビットの値をそのまま持つ表では、最も小さいもので 147,712 バイトだった。1 文字を引く時間は、どの大きさでも 1.1〜1.4 ns だった。表はどれもバイトの列（`ReadOnlySpan<byte>`）で持ち、1 段目と値の表はリトルエンディアンで読む。`ushort` や `uint` の列で持つと、Debug のビルドでは読むたびに配列を作り、割り当て 0 のテストが落ちた（Release では作らない）。ゲートは表を作り直さず、表が持つバージョンが lock と一致することをテストで確かめる
- **折り返し:** 改行の候補のうち、行に収まる最後のものを先頭から詰めて選ぶ（Avalonia の `PerformTextWrapping`、skparagraph の `TextWrapper`）。行末の空白（UAX#14 の SP と、強制改行の文字）は幅に入れず、行の外にはみ出させる（T1b で実装した）。強制改行は、UAX#14 の LB4・LB5 が決めるもの（BK の VT・FF・U+2028・U+2029、CR、LF、NL。CR LF は 1 つの改行）。1 語が行より広いときは、書記素の境界で切る（Avalonia の `Wrap`、skparagraph はクラスタの境界）。CSS の `overflow-wrap: normal` のように切らずにはみ出す形は採らない
- **幅の比べの許容:** 行が幅に収まるかの比べには、1/64 px の許容を入れる。入れるのは、Pass1・Pass2・緊急ブレークの比べと、文字の葉が幅を最大の内容の幅と比べる所（§3.2「文字の葉」）である。Pass1 は行の幅を累積の位置の差で、Pass2 は行の先頭からの和で求めるので、小数の大きさでは最後の桁が違うことがある。T1b のレビューで、自分の最大の幅で折り返すと、いちばん広い行が Pass2 で切られることが分かった（PR #293）。また、余白のある文字の葉に layout から返る幅は、余白を足して引いた値で、行の幅より 1 ulp 小さいことがある。V1a のレビューで、そうした葉が最大の内容の幅で折り返されることが分かった（PR #301）。13 px でカーニングが外れる差は 0.5 px 以上なので、本当に溢れる行は許容の外にある。Pass2 の比べは許容の 2 倍をとる。Pass1 が許容のぎりぎりで受け入れた行を、Pass2 が最後の桁だけ大きく測って切らないためである（PR #301 の再レビュー）
- **内容の幅:** 最小は、改行の候補の間の並びのうち、行末の空白を除いて最も広いもの（skparagraph の `TextWrapper.cpp` 223〜241 行目と同じ）。最大は、強制改行の間の行のうち、行末の空白を除いて最も広いもの。skparagraph は最大に行末の空白を含めるが、CSS では折り返す空白は行末で幅に入らない
- **折り返しの API（T1b の Grill でオーナーが決定、Issue #288）:** 下の `ShapingResult`・`LineBreakResult`・`LineLayoutResult` は内部の型のままにし、`XylemUI.Text` から Core に `InternalsVisibleTo` で見せる。比べた 3 つ（Flutter の `Paragraph`・`TextPainter`、Avalonia の `TextLayout`、GPUI の `WrappedLineLayout`）はどれも公開だが、使う側（`Text` の部品）が決まる前に公開の約束を作らない。利用者が自分で描く関数（`DrawingContext`）から折り返した文字を使う公開の API は、V1d で `TextLayout` にした（§3.2「描く関数から折り返した文字を使う」）。3 つとも 1 回整形した結果を持ち、幅ごとに折り返しだけをやり直す（skparagraph の `ParagraphImpl.cpp` 153〜155 行目、Avalonia の `TextRunCache.cs` 8〜17 行目、GPUI の `line_layout.rs` 602〜665 行目）。§3.2 の 2 段のキャッシュと同じ形である
- **切ると危ない印:** HarfBuzz の `HB_GLYPH_FLAG_UNSAFE_TO_BREAK` を整形の結果に持ち、Pass2 はこの印で整形し直す範囲を決める。T1b では公開の `ShapedGlyph` に `UnsafeToBreak` を足したが、行 T16 で外した（D3 の Grill、Issue #441。`ShapedGlyph` は 24 → 20 バイト）。内部の `TextShaper.ShapeRange` は、呼び手の印の並びに、前のグリフの続きの位置から印を直接書く（Issue #865 でオーナーが決定）。足りなければ、前の印を残して広げる。`ShapingResult` は各 run の印を `_unsafe` に書かせ、空きのグリフには「切ってよい」を書く。比べた 3 つは、どれもこの印を公開しない（Flutter の `dart:ui` の `GlyphInfo` は、字の境界と範囲だけ、`engine/src/flutter/lib/ui/text.dart` 1242〜1272 行目）。公開の `ShapedGlyph` は描画の入力（`DrawingContext.DrawText`）でもあり、そこでは印に意味が無い。中では既に `LaidGlyph` と `_unsafe` の並びに分けて持つので、内部の型はそれを使う。T16 で、T1b の折り返しの場面を前後で測る。比べた 3 つは、行の境界で整形し直すことにこの印を使わない（Pass2 が無い）。Avalonia（`GlyphInfo.cs` 8〜34 行目）と GPUI（`line_layout.rs` 45〜57 行目）は印を持たない。Skia の `SkShaper` は、自分の折り返し（`ShaperDrivenWrapper::wrap`）で、印のないクラスタの先頭を、整形の結果を使い回せる切れ目として記録するために読む（`modules/skshaper/src/SkShaper_harfbuzz.cpp` 970・1563 行目、skia fae1d2bd）。skparagraph は文を 1 本の行に整形してから自分で折り返すので（`ParagraphImpl.cpp` 681〜697 行目）、この折り返しを通らない
- **ソフトハイフン:** 改行した行の末尾のソフトハイフン（U+00AD）は、既定で描く。描く文字は U+002D（skparagraph の既定の文字と同じ、`ParagraphStyle.h` 166〜167 行目）で、行の末尾のクラスタと同じフォントで整形し直す。行に収まるかの判定にハイフンの幅を入れる。ハイフンを足すと収まらないソフトハイフンは、収まらない候補として扱い、手前の候補（空白や手前のソフトハイフン）を選ぶ。緊急ブレークに入るのは、行に収まる候補が 1 つも無いとき（語が行より広いとき）だけである。改行しなかったソフトハイフン（行の途中、段落の終わり、空白の前）は描かず、幅は 0 である。U+002D のほかの文字（言語によるハイフンの字形、フォントにハイフンの字が無い場合）は、要る理由が出たら行を立てる。skparagraph は既定で描かず、オンにしても判定にハイフンの幅を入れないので、行の幅を超えることがある（`TextLine.cpp` 672〜705 行目）。Avalonia と GPUI は描かない
- **確かめ方:** 適合のテストに加えて、端の場合として、LB4・LB5 の強制改行のそれぞれ、行末の空白、ソフトハイフン（改行した行だけでハイフンが出る）、行より広い語、緊急ブレークの後に Pass2 で溢れる場合、絵文字の ZWJ の並びと異体字セレクタを切らないこと、フォールバックの境界の切り直しを入れる。費用は、改行の候補の列挙の 1 文字の ns と、S8b の日本語の画面の折り返しの時間を測る。定常状態の割り当ては 0

グラフェムクラスタ検出（UAX#29）は、BiDi(UAX#9)・改行(UAX#14)と同様にコアアルゴリズムが相対的に安定しているため、**同じ判断基準で自前実装する**（§4.2の決定を拡張）。.NET の `StringInfo`（`GetNextTextElementLength`）も UAX#29 の拡張グラフェムクラスタを実装しているが、対応する Unicode バージョンが .NET ランタイムのバージョンに従って変わり、§8.13 のバージョン固定と両立しないため本番経路では使わない（テストの比較対象として使うのはよい）。3アルゴリズムとも同一のUnicodeデータ生成パイプライン（`tools/UnicodeTableGen`）を共有する。生成器は Unicode Character Database から C# のソース（`*.g.cs`）を出力し、テーブルは `ReadOnlySpan<byte>` を返す静的プロパティとして実行ファイルのデータ領域に埋め込む（起動時のアロケーションも初期化処理も発生しない）。

**独立パッケージ化:** テキストパイプライン全体を`XylemUI.Text`（独立したアセンブリ / NuGet パッケージ）として切り出す。font fallback・grapheme・BiDi・shaping・line break・cursor movement・selectionは相互依存するため、Unicodeアルゴリズムだけを切り離さない。

```text
src/XylemUI.Text/
    Unicode/      # UAX#9/#14/#29 の生成済みテーブル（tools/UnicodeTableGen の出力）
    Bidi/
    Shaping/      # HarfBuzz P/Invokeラッパー(§4.1)
    Font/         # フォント調達(§4.5)。OS 実装は IFontProvider として Platform 側が提供
    Fallback/
    LineBreak/
    Layout/       # MeasureText本体(§4.3)
    Caret/        # HitTestText等(§4.3)
    Selection/
```

GUIフレームワーク本体（`XylemUI.Core`）はこの`XylemUI.Text`に対する依存として扱う。2 つのパッケージの版は同じにする（§10.4、D3 の Grill）。

Linux の FreeType は、カラーグリフテーブル（COLR/CPAL）をビルド時オプションとして有効化する。Windows と macOS では、色のグリフも OS のラスタライザが描く（絵文字表示、§4.6）。

**S8a（C# 版で検証済み、Issue #44）:** `XylemUI.Text` が HarfBuzz と FreeType を `LibraryImport` で呼ぶ。`Font` はフォントのバイト列をピン留めした配列に 1 回だけ写し、HarfBuzz（`hb_blob_create` の読み取り専用、コピーなし）と FreeType（`FT_New_Memory_Face`）が同じバイト列をその場で読む。OS のフォントのファイルは、写さずに読み取り専用で写像する（`Font.FromFile`、行 F1、§4.5）。HarfBuzz のスケールはフォント単位（units per em）で、描く大きさへの換算は呼び出し側。`TextShaper` は UTF-16 をそのまま `hb_buffer_add_utf16` に渡し、HarfBuzz のバッファと結果の配列を使い回す。テストのフォントで、英字と日本語のグリフ id とアドバンス（GPOS の kern を含む）が fontTools で読んだ値と一致し、欠落文字は glyph 0（`.notdef`、アドバンス 1000）で後続の id は保たれた。クラスタは UTF-16 のオフセット（サロゲートペアは 2 つ進む）。FreeType の構造体の `FT_Long` / `FT_Pos` / `FT_Fixed` は C の `long`（Windows では 32 ビット、Linux / macOS では 64 ビット）なので、`CLong` で書く。ラスタライズはヒンティングなし（`FT_LOAD_NO_HINTING`）で、インクの箱はアウトラインの箱を画素に丸めたものと一致した。UI のテキストのヒンティングは、描画の品質と一緒に行 T4 で決めた（§5.0.3。Issue #54、#157）。`Font` は face の番号を取る（既定 0）。Windows の日本語の既定フォントには `.ttc`（フォントコレクション）のものがあり、§4.5 のフォールバックは OS のフォントを使うため（S8a のレビュー）。破棄した `Font` は、シェーピングでもラスタライズでも `ObjectDisposedException`（HarfBuzz に null の font を渡すとアクセス違反になる）。言語は今は推測（`hb_buffer_guess_segment_properties`、既定はプロセスのロケール）で、漢字の字形を切り替える `locl` などの結果が環境で変わりうるので、S8b で UI の言語を `hb_buffer_set_language` で明示して渡す。NativeAOT・ハードウェアで、フォントを開くのに 0.16 ms、18 グリフの最初のラスタライズを含む 1 回目が 0.37 ms、22 文字の定常状態の更新（シェーピングとアトラスの引き当て）が 1.21 µs

**S8b（C# 版で検証済み、Issue #51）:** `TextShaper.Shape` は言語（`TextLanguage`）を必ず取り、`hb_buffer_set_language` で渡してから、文字体系だけを推測させる（推測は設定済みの言語を上書きしない）。`TextLanguage.FromTag` は BCP 47 のタグを `hb_language_from_string` で 1 回だけ解釈する。HarfBuzz は解釈した言語をプロセスの終わりまで保持し、同じタグには同じ値を返すので、毎回のシェーピングに費用はかからない。テストのフォントの `locl` は、ラテン文字の既定の言語では数字を、日本語（`JAN`）では引用符を別のグリフに替える。"A1\"" は "ja" で 34 18 349、"en" で 34 356 3 になった。言語を渡さないと "ja" の結果が "en" と同じになる（HarfBuzz の既定は、この環境で日本語にならなかった）。NativeAOT・ハードウェアで、22 文字の定常状態の更新は 1.32〜1.35 µs（3 回）。S8a の 1.21 µs と違い、1 回の更新に `BeginFrame` と言語の設定が入る。

**S8 の範囲（C# 版、S8 の Grill でオーナーが決定）:** S8a / S8b は 1 つのフォント・LTR・1 行のシェーピングと描画（英字・日本語、欠落文字は `.notdef`）に限る。改行（UAX#14 の 2 パス）・グラフェム（UAX#29）・`tools/UnicodeTableGen` は行 T1、BiDi は P03a、フォールバックは F1

**S8（MoonBit 版で検証済み。C# 版で再検証）:** LTR の英字と日本語は HarfBuzz + FreeType + グリフアトラスで GPU に出た。BiDi・UAX#14・DirectWrite フォールバックは未検証。`.notdef` 終端は欠落 codepoint で確認した。

### 4.2 BiDi：UAX#9を自前実装（FriBidiは不採用）

ICU静的リンクはライセンス上問題ないがバイナリサイズが大きい（数MB〜十数MB）ため不採用。.NET のグローバリゼーション機能も ICU に依存するが、.NET 自体は UAX#9 の公開 API を持たない。

FriBidi(LGPL)を不採用とする理由は、本プロジェクトの配布方針（NativeAOT による自己完結した実行ファイル、§9 で HarfBuzz 等を静的リンク）とLGPLの再リンク条件の相性を配布形態確定時に法務確認するコストが発生するため。LGPLは静的リンクを一律禁止しない。

**採用: UAX#9自前実装。** この決定自体は変更しない。理由はライセンス問題ではなく、BiDiアルゴリズムがOpenTypeのGSUB/GPOSシェーピング規則や絵文字グラフェムクラスタ規則ほど頻繁に改定される仕様ではなく、コアアルゴリズムが長期間安定しているため、4.1の「継続更新コストが手に負えない」という除外理由が当てはまらないという点にある。自前実装であればFriBidiのライセンス条件を検討する必要自体がなくなるという副次的な利点もある。

**実装コストの注記:** UAX#9は埋め込み・分離文字(isolate)・明示的書式指定・弱い/中立な型解決・暗黙レベル決定・並べ替えまで正しく扱う必要があり、「アルゴリズムが安定している」ことは「実装が簡単である」ことを意味しない。Unicode公式適合性テスト（§8.13）を受け入れ基準とする。

### 4.3 MeasureText関数（レイアウト層との接続点）

**オフセットの単位（C# 版で確定）:** テキスト上の位置（`TextOffset`、改行位置、選択範囲、IME の範囲）は全て **UTF-16 コード単位のインデックス**で表す。C# の `string` のインデックスと一致し、Windows（IMM32 / TSF / UIA）と macOS（`NSTextInputClient` / NSAccessibility）の API も UTF-16 単位で範囲を受け渡すため、境界で変換が要らない。キャレットや選択の移動は必ずグラフェムクラスタ境界に揃えるので、サロゲートペアの途中を指す位置は外部に出さない。Linux の IBus / AT-SPI は UTF-8 のバイト位置や codepoint 数で受け渡すため、Platform 層で変換する。

**V1a の形（V1a の Grill でオーナーが決定、Issue #296）:** 下の `MeasureText` の静的な関数は作らない。layout が文字の葉を見分けて計測を直接呼び、結果は葉の `LineBreakCache` の項目（`LineBreakResult` と `LineLayoutResult`）に持つ（§3.2「文字の葉」）。下の `TextMeasurement` の欄のうち、行の切れ目とグリフの並びは、この項目が持つ。

```csharp
internal static TextMeasurement MeasureText(ReadOnlySpan<char> text, in TextStyle style, float availableWidth)
{
    // §4.1のパイプライン全体を実行。Signal は読まない。
    // ShapedTextCache/LineBreakCache(§3.2)により
    // テキスト内容が不変なら Pass1 の ShapingResult を再利用し、
    // 幅制約のみ変わった場合は LineBreakResult と Pass2 のみ再計算する。
    ...
}

internal sealed class TextMeasurement
{
    public float Height;
    public required int[] LineBreaks;
    public required GlyphRun[] GlyphRuns;    // 描画用：アトラスUV座標+画面上の矩形
    public required int[] LogicalToVisual;   // BiDi論理順→視覚順（a11y・caret の基礎）
}

public enum Affinity { Upstream, Downstream }

public readonly record struct CaretPosition(
    int TextOffset,     // UTF-16 コード単位
    Affinity Affinity,
    Rect Rect);         // 視覚座標。IME の位置の問い合わせ（§4.7）とキャレット描画が使う

internal static CaretPosition CaretGeometry(TextMeasurement measurement, int textOffset, Affinity affinity)
{
    // 論理オフセット + affinity → 行・x/y。LTR+RTL では同一論理位置に複数候補がありうる。
    ...
}
```

IME の変換中の文字（欄が持つ、§4.7）も、欄が文字の葉に書くので同じ`MeasureText`を通し、都度dirty flagをセットしてInvalidation（§2.4）に乗せる。

**テキスト選択・カーソル位置のヒットテスト**: BiDiテキストでは画面上のX座標を左から右にスキャンしても論理インデックスは単調増加しない。クリック/ドラッグ座標からカーソル位置を求めるには、視覚順グリフ列に対するヒットテストと、視覚順→論理順の逆引きが必要になる。

```csharp
internal static CaretPosition HitTestText(TextMeasurement measurement, int lineIndex, float x)
{
    // 指定行の視覚順グリフ列を左から探索し、xが収まるグリフのバウンディングボックスを特定。
    // LogicalToVisual の逆引きで論理オフセットを求め、グリフの前半/後半で Affinity を決める。
    ...
}
```

このAPIはテキスト選択・IME の位置の問い合わせ（§4.7 の `ITextInputClient.BoundsOf`）双方から利用する。TextField は、自分の葉の行の上端を 1 回積んで持ち、行を探すときは二分探索にする（§4.9「行の上端」）。リンクの当たり判定（§4.8）も使い、行 T12 で、葉の `LineBreakCache` の確定した結果の上に入れる（D9 の Grill）。`LogicalToVisual` だけでは TextField に足りない。caret geometry（論理位置 ↔ 視覚位置 ↔ 行 ↔ x/y ↔ affinity）が正本である。

### 4.4 a11y読み上げ順序

アクセシビリティツリーの順序には、視覚順・テキスト論理順・UIツリー順・フォーカスナビゲーション順という複数の異なる概念があり、これらは同一ではない。例えば`ラベル→入力欄→ボタン`というUIコンポーネントの並びは、テキストの言語方向とは無関係にUIツリー構造として決まる順序である。

**a11yの基本順序はUiNodeツリー順（§2.5のアリーナにおける`FirstChild`/`NextSibling`の並び）とする。** BiDi論理順は、個々のテキストノード内部でのみ意味を持つ情報として扱い、`TextMeasurement.LogicalToVisual`（§4.3）をそのテキストノードの a11y の節（§4.4.1）に紐づける形にする。UIツリー全体の読み上げ順を決める際にBiDiを持ち出すのは誤りで、テキストノードの中身を読み上げる際にのみ論理順が参照される。

### 4.4.1 AccessibilityInfoのフィールド

Flutter級のa11y対応には「role/label/value」程度では不足するため、次のフィールドを持たせる。

```csharp
public enum SemanticsRole : byte
{
    None, Window, Dialog, Group, Text, Hyperlink, Image, Button, CheckBox, RadioButton, ComboBox, Edit,
    List, ListItem, Menu, MenuBar, MenuItem, Slider, ProgressBar, ScrollViewer, Tab, TabItem, ToolTip, Separator,
    // 行 AX1 で足す（下の「AX1 で足す形」）。既にある値は動かさない
    Navigation, TitleBar, TabPanel, Toolbar, Region, Status, Alert, AlertDialog, Meter, Switch, RadioGroup,
    SpinButton, SearchBox, ScrollBar, MenuItemCheckBox, MenuItemRadio, ListBox, ListBoxItem, Tree, TreeItem, TreeGrid,
    Table, Grid, Row, Cell, GridCell, ColumnHeader, RowHeader, Heading, Disclosure, DateInput, TimeInput, DateTimeInput,
    Log, Feed, Article, Document, Paragraph, Code, Figure, Pane,
}

[Flags]
public enum SemanticsStates : ushort
{
    None = 0, Checked = 1, Mixed = 2, Selected = 4, ReadOnly = 8, Required = 16,
    Invalid = 32, Multiselectable = 64, Busy = 128, Modal = 256, Expandable = 512, Expanded = 1024,   // 行 AX1
}

public enum SemanticsLive : byte { Inherit, Off, Polite, Assertive }              // 行 AX1
public enum SemanticsOrientation : byte { None, Horizontal, Vertical }            // 行 AX1

// Step と LargeStep は 0 で「無し」。負・NaN・無限大は ArgumentOutOfRangeException（行 AX1）。
// with の式はコンストラクターを通らないので、検査は init アクセサーで行う（Level・PositionInSet・SizeOfSet も同じ）
public readonly record struct SemanticsRange(double Minimum, double Maximum, double Value, double Step = 0, double LargeStep = 0);

public sealed record AccessibilityInfo
{
    public SemanticsRole? Role { get; init; }      // null は部品の既定の役のまま
    public string? Name { get; init; }             // 名前はアプリの Name、labelled-by の相手の文字、部品の名前、子孫の文字のたたみの順に決める（下の「Windows での折り込み」）
    public string? Description { get; init; }
    public string? Value { get; init; }
    public SemanticsStates States { get; init; }   // Disabled・Focused は疑似状態から読む。ポップアップのアンカーの Expandable・Expanded も疑似状態から読む（下）。部品の States と合わせる（OR）。部品の States を外す（選択肢の Selected を消す）ことはできない（#627 の実装）
    public SemanticsRange? Range { get; init; }    // Slider・ProgressBar・Meter・SpinButton・ScrollBar の値
    public bool Excluded { get; init; }            // true で自分と子孫を a11y の木と名前のたたみから外す（飾り。IC1、下）
    public SemanticsLive Live { get; init; }       // 行 AX1。Inherit は役の既定か、親から継ぐ
    public SemanticsOrientation Orientation { get; init; }  // 行 AX1。None は書かない
    public int Level { get; init; }                // 行 AX1。1 から数える。0 は無し。負は ArgumentOutOfRangeException
    public int PositionInSet { get; init; }        // 行 AX1。1 から数える。0 は無し。項目に付ける
    public int SizeOfSet { get; init; }            // 行 AX1。0 は無し。入れ物に付ける
}

public static Element Accessible(this Element element, AccessibilityInfo info);
public static Element Accessible(this Element element, IReadOnlySignal<AccessibilityInfo> info);

// 行 AX1: クリックのほかの操作のハンドラ（下の「AX1 で足す形」の「操作」）
public static Element OnIncrement(this Element element, Action handler);
public static Element OnDecrement(this Element element, Action handler);
public static Element OnSetRangeValue(this Element element, Action<double> handler);
public static Element OnExpand(this Element element, Action handler);
public static Element OnCollapse(this Element element, Action handler);

// 行 AX1: 関係（下の「AX1 で足す形」の「関係」）
public static Element LabelledBy(this Element element, Element label);
public static Element DescribedBy(this Element element, Element description);
public static Element ErrorMessage(this Element element, Element message);
public static Element Controls(this Element element, Element controlled);
public static Element ActiveDescendant(this Element element, IReadOnlySignal<Element> descendant);   // default（IsNone）は無し
public static Element ActiveDescendant(this Element element, IReadOnlySignal<int?> childKey);   // 描く関数の子の節（下）

// 行 AX1: 描く関数の子の節（下の「描く関数の節」）
public delegate void AccessibleChildrenFunc(AccessibleChildren children, Rect bounds);
public static Element AccessibleChildren(this Element element, AccessibleChildrenFunc build);
```

`Rect Bounds` と `Focusable` と操作の一覧は持たない。矩形は layout から、フォーカスできるかは `.Focusable()` から、操作はハンドラと部品から求める（下の「P02g で入れる形」と「AX1 で足す形」）。

**v1 の契約:** `AccessibilityInfo` は、付けたノードだけを持つ `UiTree` の表（`NodeHandle` から `AccessibilityInfo` へ、ノードを消すと消える）に置く。`UiNode` は 576 バイトで上限なので、欄を足さない。部品の既定の役は部品が同じ表に書き、アプリの `.Accessible` がその上に重なる（P02g の Grill、Issue #620）。対応する基本 control は Button / Text / TextField / Checkbox / Slider / List（Active のみ、§3.4.2）/ Dialog。merged semantics・decorative node・virtualized item semantics は、ノードの上の情報から作る別の a11y の木が扱う（§11.4）。テキストのノードのリンクの範囲（§4.8）は例外で、行 P02g の a11y の木が、テキストのノードの節の子の節（役は Hyperlink）として出す。範囲ごとの子の節は、1 つの UiNode から作る（D9 の Grill。UIA は AccessKit が出す、P02g の Grill と S10）。

**開閉の状態（P02d4 の Grill、Issue #588）:** 行 P02g は、開閉の状態（UIA の ExpandCollapse の状態）を、ノードの疑似状態 `Open`（§7.3「アンカーの Open」）から読む。a11y の作業そのものは、行 P02d4 では行わない。ポップアップのアンカーでないノード（ツリーの項目、Expander の見出し）の開閉は、行 AX1 で `SemanticsStates.Expandable`・`Expanded` から読む（下の「AX1 で足す形」）。

**a11y の木の形（D3 の Grill、Issue #441）:** 書くのはノードの上（`AccessibilityInfo`）のまま、そこから別の木を作る。役と id の無いノードは落とす。GPUI は、役と id を持つ要素ごとに 1 つの節を作り、毎フレームの prepaint で木を作る（`crates/gpui/src/window/a11y.rs` 55〜56・61・71 行目、1 つの要素が足す合成の子は 67〜80・304〜346 行目）。まとめる印で名前をたたみ、仮想化した並びは数を報告する。これは Flutter の形である（`isMergingSemanticsOfDescendants`、`packages/flutter/lib/src/semantics/semantics.dart` 5916 行目、`scrollChildCount` は 5838 行目）。比べた 3 つは、どれも木とは別の a11y の木を持つ（Flutter の `SemanticsOwner`、`semantics.dart` 4872 行目。Avalonia の `AutomationPeer`、`src/Avalonia.Controls/Control.cs` 442〜457 行目）。作るのは支援技術がつながっている間だけで、つながっていなければ費用は 0 である（Flutter の `ensureSemantics`、`rendering/object.dart` 1390 行目、Avalonia の遅く作る peer）。公開の `AccessibilityInfo` を v1.0 で API を固めた後に変えると破壊的な変更になるので、v1.1 に送らない。行 P02g で UIA の provider と一緒に入れる。

```text
v1: UiTree（§2.5） → ノードの上の AccessibilityInfo → 支援技術がつながっている間に作る a11y の木 → スナップショット → IAccessibilityBridge（§6.2）
```

**P02g で入れる形（P02g の Grill でオーナーが決定、Issue #620。provider の作り方は spike S10 の結果で決め直した、Issue #623）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）と AccessKit（`AccessKit/accesskit-c` の release 0.23.2、Windows の adapter は `accesskit_windows` 0.35.1）を読んで決めた。Flutter のパスは `engine/src/flutter/` と `packages/flutter/lib/src/` から、Avalonia は `src/` から、GPUI は `crates/` から、AccessKit の C の API は release の `include/accesskit.h` から書く。

- **比べた 3 つの Windows での形:** Flutter は、UIA の provider をコンパイルで外し、既定で MSAA の `IAccessible` を返す（`shell/platform/windows/flutter_window.cc` 907〜932 行目、「UIA is currently disabled by default」）。UIA のクライアントは MSAA の代理を通して読む。Avalonia は、UIA を source-generated COM（`[GeneratedComClass]`）で書く（`Windows/Avalonia.Win32.Automation/AutomationNode.cs` 20〜26 行目）。GPUI は、AccessKit（`accesskit_windows` 0.34、zed の `Cargo.toml` 526〜529 行目）に毎フレーム木を全部渡し、UIA の実装と `WM_GETOBJECT` の答えを AccessKit に任せる（`gpui/src/window/a11y.rs` 578〜584 行目、`gpui_windows/src/events.rs` 836〜851 行目）
- **UIA は AccessKit に任せる（S10、Issue #623）:** XylemUI は a11y の木を AccessKit の節（役・名前・状態・矩形・操作）に変え、変わった節だけを `TreeUpdate` で渡す。UIA の provider・パターン・イベント・TextPattern は AccessKit の Windows の adapter が持つ。S10 は、release の静的ライブラリ（x86_64 の MSVC の `accesskit.lib`）が静的 CRT の NativeAOT の `XylemUI.E2E.exe` に警告もエラーも無くリンクでき（依存は bcrypt・ntdll・propsys・runtimeobject・uiautomationcore・userenv・ws2_32 の 7 つ、`accesskit-config.cmake` 24 行目）、実行ファイルが +253 KB で、本物の UIA のクライアントが木を読み、adapter が TextPattern（`adapters/windows/src/node.rs` 1432 行目、`text.rs` 320 行目）と変わった節だけの更新（`accesskit/src/lib.rs` 3198〜3206 行目）を持つことを確かめた。比べた 3 つで、Windows で既定で TextPattern を出すものは無い。手書きの vtable は、パターン・イベント・スレッド・TextPattern を全部書くことになり、Grill の Q1 は「出来合いの Windows のライブラリは無い」という誤った前提で決めていた（PR #621 のレビュー）
- **取り込み方:** release の zip を、版と SHA-256 で `vendor/versions.lock` に固定し、`vendor/build.ps1` が取って確かめ、`vendor/out` に置く。NativeAOT では静的ライブラリを、JIT では同じ zip の共有ライブラリ（`accesskit.dll`）を、同じ `DllImport` の宣言から読む（HarfBuzz と同じ形、§9）。ソースからは作らない（Rust のツールチェーンを足さない）。AccessKit は MIT か Apache-2.0。版は、出てから 2 週間たったものを取る（`dependencies.mdc`）ので、0.23.1（2026-09-26）にした。S10 は 0.23.2（2026-11-01）で測った。その 0.23.2 に、2 週間を待たずに上げた（zip の SHA-256 は `c7fa84f8f34fca909f662375737a54f98b17cf9eae51fffd94ab3d9f662e3681`）。0.23.2 は crate を accesskit 0.25.2・accesskit_consumer 0.39.2・accesskit_windows 0.35.2 に上げるだけで、`include/` と `src/` は 0.23.1 と同じである。0.35.2 にはパスワードの欄の中身を出さない直し（上流 #841）が入り、`dependencies.mdc` のセキュリティの直しの例外にあたる（Grill の 7 巡目でオーナーが決定、Issue #913）。zip の `lib/windows/x86_64/msvc/` の静的ライブラリと DLL をそのまま取る（`vendor/build.ps1` の `$prebuilt`）。NativeAOT のアプリは `XylemUI.Platform.Windows.targets` を読み込み、静的ライブラリと依存の 7 つをリンクに渡す（#633 の実装）
- **作る時:** 窓を作る時に、AccessKit の Windows の adapter（subclassing しない形、`accesskit_windows_adapter_new`）を作る。窓の `WM_GETOBJECT` を `accesskit_windows_adapter_handle_wm_getobject` に渡し、窓のフォーカスの変化（`WM_SETFOCUS`・`WM_KILLFOCUS`、初期値は `accesskit_windows_adapter_new` の引数）を `accesskit_windows_adapter_update_window_focus_state` に渡して、返ったイベントを `accesskit_windows_queued_events_raise` で出す（subclassing する adapter は自分で行う）。AccessKit が最初の問い合わせで活性化の関数を呼んだ時に、a11y の木を作り始めて全部を渡す。窓が閉じるまで持つ。AccessKit は UIA の問い合わせ（`UiaRootObjectId`）だけでなく、MSAA の窓のクライアント領域の問い合わせ（`OBJID_CLIENT`）でも活性化する（`adapters/windows/src/adapter.rs` の `handle_wm_getobject`）ので、読み上げソフトが無くても、常駐のアプリが表示したばかりの窓に問い合わせれば作る。木の根ができる前（窓を表示してから中身を載せる。§6.0「作る順」）の問い合わせには、用意ができていないと答える（活性化の関数が null を返す）。AccessKit は仮の木を出し、活性化の関数をもう呼ばず、次の `update_if_active` で丸ごとの木を受け取る。窓は根を作った後にそれを渡す。そのあとの `WM_GETOBJECT` も、AccessKit に答えさせる前に、頼まれたままの木を丸ごと渡す。木を作る途中で例外が出た時も、頼まれたものとして覚え、次の `WM_GETOBJECT` で渡す。更新を作る途中で例外が出た時は、AccessKit がどちらの状態でも受け取れる、木の情報と窓の節だけの更新を返し、次の受け渡しで丸ごとの木を渡し直す。AccessKit は受け取れない更新で Rust の側から落ちる（#633 の実装）。それまでは何も作らず、費用は 0 である。Flutter は MSAA か UIA の問い合わせで semantics を有効にし、止めない（`flutter_window.cc` 898〜904 行目）。Avalonia も最初の `WM_GETOBJECT` で peer を作る（`Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 931〜937 行目）。GPUI は同じ adapter の関数を呼び、借りを返してから答えを返す（`events.rs` 846〜848 行目。答えの中から `WM_GETOBJECT` がまた来ることがあるため）
- **スレッド:** 活性化の関数は窓のスレッド（UI スレッド）で呼ばれる。操作の関数（Click など）は、UI スレッドで呼ばれるとは限らない（accesskit_windows 0.35.1 の `adapters/windows/src/adapter.rs` 413〜414 行目。UIA の呼び出しのスレッドで同期に呼ぶ）。`NativeHandleTable` は UI スレッドだけのもので鍵を持たないので、操作の関数は表を引かない。要求のポインタを、窓の HWND への `PostMessage`（`WM_APP` の番号）で UI スレッドへ送り、窓の手続きが配ってから `accesskit_action_request_free` で解放する。adapter に渡す利用者のデータは HWND である。窓を壊す前に、窓のキューに残った自分のメッセージを読み出して解放する（`PeekMessage` の `PM_REMOVE`）（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。鍵つきの共有のキューに積む案は、窓ごとの順を Windows のメッセージの順に任せられず、鍵が要るので採らない
- **a11y の木:** 役を持つノード（部品の既定の役か `.Accessible` の役）ごとに 1 つの節を作る。親は、役を持つ最も近い祖先の節である。役の無いノードは落とし、その子は親の節につく（GPUI の `a11y.rs` 429〜440 行目と同じ）。ただし、役が無くてもフォーカスを取れるノード（`.Focusable()`）は Group の節にする。フォーカスが a11y の木に無いノードにあると、AccessKit には根のフォーカスとして渡り、窓はもうフォーカスを持つのでイベントが出ず、読み上げソフトは何も言わない（Todo の `SelectionArea` で Narrator が最初の Tab を読まなかった）。Avalonia の `SelectableTextBlock` はフォーカスを取り（`SelectableTextBlock.cs` 52 行目）、自分の peer を持つ。Flutter の `SelectableRegion` は Tab で止まるが、`includeSemantics: false` で semantics を持たない（`widgets/selectable_region.dart` 446・1995〜1996 行目）。`.Accessible` で役を None にしたノードは、フォーカスを取っても落とす（P02g の実装の 3 つ目の PR でオーナーが決定、Issue #641）。`Hidden` の部分木は載せない。根は窓（Window、名前は窓の題）で、開いているポップアップの根は、主の木の後に奥から順に根の子にする（§12.5 の `Find` と同じ順）。行 P10 で別ウィンドウに出すポップアップも、持ち主の窓のこの木に入れ、ポップアップの HWND には adapter を作らない（Grill の 8 巡目でオーナーが決定、Issue #914。§6.0.1「ポップアップの窓の a11y」）。持ち主のある窓（行 MW1）は、自分の木と adapter を持つ。順は木の前順（§4.4）
- **名前のたたみ:** 中身の文字から名前を作る役（Button・CheckBox・RadioButton・ComboBox・Hyperlink・ListItem・MenuItem・TabItem・ToolTip・Text）を持ち、名前の無いノードは、役の無い子孫の文字の葉の文字を、前順に空白 1 つでつないで名前にする。ボタンの中の「OK」がボタンの名前になる。その役の下の文字の葉は、自分の節にならない。入れ物の役（Window・Dialog・Group・List・Menu・MenuBar・ScrollViewer・Tab）は名前を作らず、下の文字の葉はそれぞれ Text の節になる（ダイアログの名前がダイアログの文字の全部にならない）。中身を値として持つ役（Edit・Image・Slider・ProgressBar・Separator）は子の節を持たない（#627 の実装）。Flutter はボタンの子をまとめ（`isMergingSemanticsOfDescendants`）、Avalonia は Content の文字列を名前にする。GPUI は `aria_label` を明示する。行 AX1 で足す役の、名前をたたむか・子の節を持つかは、下の「AX1 で足す形」の役の表に書く。labelled-by の相手がある時は、部品の名前とたたみより先に相手の文字を名前にする（同じ所の「Windows での折り込み」）
- **外すノード（IC1 の Grill の Q9、Issue #720）:** `AccessibilityInfo.Excluded` が true のノードは、自分も子孫も節にならず、祖先の名前のたたみにも文字を出さない。フォーカスを取れる子孫も節にならない。飾りの中にフォーカスを取れるノードを置くのは誤りで、Debug のビルドでは、そこへフォーカスが移ると不変条件の失敗にする。Release のビルドでは、外していない最も近い祖先の節に焦点を伝える（AccessKit に伝える焦点の節が無くならないように）。飾りの画像・アイコン・区切りに付ける。`label` 無しの `Icon`（§5.0.4）が付ける。付けないと、ボタンの中のアイコンの私用領域の文字が、ボタンの名前に入る。Flutter は `Icon` の字形を `ExcludeSemantics` で包み（3.47.8 の `packages/flutter/lib/src/widgets/icon.dart` 347〜350 行目）、Avalonia は `AutomationProperties.AccessibilityView` を `Raw` にして Control と Content の木から外す（12.1.4 の `src/Avalonia.Controls/Automation/AutomationProperties.cs` 10〜31・57 行目）
- **直し方:** ノードの `AccessibilityInfo`・名前になる文字・a11y の状態になる疑似状態（Disabled・Focused・Open）・子の並び・`Hidden`・矩形が変わったら、そのノードに a11y の印（`DirtyFlags.Semantics`、§2.4 の `ChangeKind.A11yLabel`）を付ける（木が無い間は付けない）。印は 3 種類ある。節があるかどうかが変わりうる変化には、ノードの印を付ける。`Invalidation.Invalidate` と `MarkDirty` の入口で、変化が layout・文字・a11y の段に及ぶ時（木の構造・`Hidden`・大きさ・文字はどれかを通る。文字の葉の中身の変化は、道を印さない速い道を通るので `Invalidate` の側で付ける）、layout の矩形の変化（`OnRectChanged`）、`.Accessible` と部品の情報、`SetFocusable`（役の無いノードの節があるかが変わる）と、まだ節の無いノードへの `AccessibleChildren`（役の無いノードは描く関数で Group の節になる。行 AX3 の PR #919 のレビュー）で付け、開いているポップアップの根の並びの変化は a11y の段が窓の根を印す。見た目だけの変化（ホバーの色）は印を付けない。印を付けると親の側の節を直し、その子の全部を歩いて矩形を求め直すからである。自分の節の中だけが変わる変化には、自分だけの印を付ける。疑似状態の Disabled・Focused・Open の変化、Click のハンドラを足すか外すこと、文字の欄の値の signal の登録、ポップアップのアンカーの登録、スクロールの位置の変化がこれに当たる。木が無い間は、どれも bool を 1 つ見るだけで、`AccessibilityTree` の物も作らない。子の並びだけが変わる変化には、子の並びの印を付ける。子を足す・外す・消す（`AppendChild`・`InsertAfter`・`DetachAfter`・`DetachChildren`・`Remove`）と、仮想化した並びの行の出入り（`MarkMaterialized`）がこれに当たる。子のスタイルの変化（`SetStyle`）は、子自身のノードの印が親の側の節まで直すので、親には layout の印だけを付け、a11y の印は付けない。ノードに節があるかどうかは、役・情報・`Hidden`・フォーカスを取れるか・仮想化の主かで決まり、子の並びでは変わらないので、子の節を持つ節（そのノード自身の節、無ければ祖先の節）だけを直せば足りる。ノードの印のように親の側の節まで直すと、役の無い箱の下の仮想化した並びで行が 1 つ入れ替わるたびに窓の節を直し、窓の子を全部集め直して矩形を求め直すので、a11y の段が木の全体の節の数に比例した（行 AX3、Issue #902）。仮想化の主を外す（`SetVirtualHost`）と箱の役は List でなくなるが、仮想化した並びの箱は必ずスクロールするので ScrollViewer の節として残り、節があるかは変わらない。役の変化は、行を外す時の子の並びの印が直す箱自身の節に書かれる。a11y の段は、ノードの印ごとに、役を持つ最も近いノードの節（そのノード自身の節、無ければ祖先の節）と、親の側の最も近い節を直す。子の並びの印は、役を持つ最も近いノードの節だけを直す。自分だけの印は、そのノードの節があればそれだけを直す。行 AX1 で、操作のハンドラを足すか外すこと、active-descendant の Signal の変化、関係の相手の節の出入りと名前の変化（関係を持つ側に付ける）を、自分だけの印に足す（下の「AX1 で足す形」）。直す節は上から順に直し、直した節の子の節の矩形を書き直す（#627 の実装）。フレームの layout の段の後、描画の段の前に、a11y の段が印のある節だけを AccessKit の節に作り直して 1 つの `TreeUpdate` で渡し、AccessKit が積んだイベントを出す（`accesskit_windows_queued_events_raise`、§2.10）。AccessKit の `transform`（`accesskit_node_set_transform`）は、その節の子孫だけでなく自分の `bounds` にも掛かる（accesskit 0.25.1 の `accesskit/src/lib.rs` 2509〜2533 行目）。そこで各節は、親の節の座標での自分の原点への平行移動を `transform` に、自分の座標での矩形を `bounds` に書く。スクロールする箱は、平行移動にスクロールのずれ（`ChildOffset`）を足し、`bounds` からずれを引く。窓の節は DPI の倍率を `transform` に書き、AccessKit が求める物理ピクセルにする。親が動いても子の節は直さず、スクロールで直すのはその箱の節 1 つである（#633 の実装）。Flutter も印の付いた節だけを送る（`packages/flutter/lib/src/semantics/semantics.dart` 4975〜5068 行目）。GPUI は毎フレーム全部を送る
- **開閉できるアンカー:** ポップアップ（`PopupBlock`）を開くアンカーは、ツールチップと D&D の像のポップアップを除き、開閉できる節として木に書く。閉じている間も Expanded が false と読める（#627 の実装）
- **プレースホルダー:** 文字の欄の `TextFieldOptions.Placeholder` を `accesskit_node_set_placeholder` で渡す。AccessKit は、欄が空の間だけ UIA の HelpText に出す（accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 1313 行目、accesskit_consumer の `placeholder_should_be_exposed_on_empty_text_input`）。Flutter は `hintText` を semantics の hint に入れる。プレースホルダーは欄を作る時の設定から決まり、アプリは変えられないので、節を直すかどうかの比べには入れない（P02g の実装の 3 つ目の PR でオーナーが決定、Issue #641）
- **Text の名前:** AccessKit は Label（Text の節）の名前を label ではなく value から読む（accesskit_consumer 0.39.1 の `accesskit_consumer/src/node.rs` 744〜746 行目、accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 404〜413 行目）。そこで Text の節は名前を value にも書く。label だけでは、Narrator が文字を読まなかった（Issue #641）
- **状態と操作:** Disabled は `accesskit_node_set_disabled`、Focused は `TreeUpdate` のフォーカス、Open は `accesskit_node_set_expanded`、`.Focusable()` は Focus の操作、`SemanticsStates.Checked`・`Mixed` は `accesskit_node_set_toggled` にする。AccessKit の adapter は、節の役と操作からパターンを決める
  - Focus の操作: フォーカスを取れるノード（`.Focusable()`）。UIA の SetFocus で `FocusManager.Focus` を呼ぶ。AccessKit は Focus の操作を持つ節を IsKeyboardFocusable にする（accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 538〜540・1129〜1131 行目）（Issue #637）
  - Click の操作: 自分に泡立ちの Click のハンドラを持つノード（`OnClick`、ボタン、メニューの項目、Select の選択肢）。Click は、キーでボタンを押す時と同じ経路（`WindowInput.ClickFromKey`、Click を泡立ちで配る）で配る。時刻は窓の時計（`Win32Window.Time`）から取り、ポインタとキーの入力と同じ時計でクリックの間隔を測る（PR #642 のレビュー）。泡立ちの Click のハンドラを足すか外すと、節を直す。Invoke・Toggle・SelectionItem の選択は、AccessKit が Click にする（`adapters/windows/src/node.rs` 952〜954・980〜1000 行目）（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）
  - SetValue の操作: 文字の欄（Edit）は中身を置き換える。読み取り専用か Disabled の欄では受けず（adapter が拒むのは Disabled だけ、accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 939 行目）、1 行の欄は最初の行に、最大の文字数（`MaxLength`）のある欄はその数に切ってから欄の文字の Signal に書く（キャレットは末尾に動き、Undo は忘れる。アプリが書いた時と同じ）。欄の `ReadOnly` は節の状態（`accesskit_node_set_read_only`）にする。パスワードの欄にも効き、値は出さない（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。行 AX1 で足す SearchBox・DateInput・TimeInput・DateTimeInput も、Edit と同じく文字の SetValue を受け、読み取り専用か Disabled なら受けない（PR #881 のレビューの後、Issue #878 の Grill でオーナーが決定。今の `Win32Accessibility.Perform` は `SemanticsRole.Edit` だけで受ける）。`Value` だけを持つノードは読むだけ
  - SetValue・Expand・Collapse は、節の操作として宣言しない。AccessKit の Windows の adapter は、この 3 つを節の宣言を見ずに送り（同 956〜978・1349〜1353 行目）、宣言を外しても変異が落ちなかった。宣言を読む macOS と Linux の adapter の行（P06・P04）で足す（PR #642 のレビュー）。行 AX1 で足す Increment と Decrement も同じで、宣言は P06・P04 で足す（下の「AX1 で足す形」の「操作」）
  - `Range` を持つノードは、値と範囲を節に書く。P02g では値を書く操作を持たなかった。行 AX1 で、値を書く操作をハンドラで受ける（下の「AX1 で足す形」の「操作」）
  - Expand と Collapse の操作: ポップアップのアンカー（`.Popup`、Select、子のメニューを持つメニューの項目）。`PopupBlock` がアンカーの表に自分を登録し、Expand は開く Signal に true を書き、Collapse は `Dismiss` を呼ぶ（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。AccessKit は `is_expanded` を持つ節に ExpandCollapse を出す（accesskit_consumer 0.39.1 の `accesskit_consumer/src/node.rs` 661〜668 行目）。アンカーでないノードは、行 AX1 の `OnExpand`・`OnCollapse` で受ける
  - 選択: Select の選択肢と `Selected` を付けた ListItem は、選ばれたかを節に書き、選ぶ操作は Click を配る。UIA の Selection と SelectionItem は、選べる子を持つ入れ物の役（`ListBox`・`ComboBox`・`Menu` など）にしか付かず、`List` には付かない（同 938〜955 行目）。そこで、Select のポップアップの一覧は `ListBox`、選択肢は `ListBoxOption` にする。仮想化した並びは `List` のまま（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。P02g では、部品が内部の状態（`AccessibilityStates.SelectableList`）で渡し、公開の `SemanticsRole` は変えなかった。行 AX1 で `SemanticsRole.ListBox`・`ListBoxItem` を公開の役にし、Select はこの 2 つを既定の役にする。内部の状態 `SelectableList` と、親を見て `ListItem` を `ListBoxOption` に変える対応は消す（Grill の 5 巡目でオーナーが決定、Issue #872）
  - スクロールする箱は、スクロールの位置と最大（`accesskit_node_set_scroll_y`・`_max` と x）を書く。accesskit_windows 0.35.1 には UIA の Scroll のパターンが無く、スクロールの操作は UIA から届かない。スクロールの操作（ScrollUp・ScrollDown・ScrollLeft・ScrollRight・SetScrollOffset）とその受け手は、上流を待たずに行 AX4 で木に書く。Windows で届くのは、行 AX2 で上流に Scroll のパターンが入ってからである（Grill の 7 巡目でオーナーが決定、Issue #912）。スクロールする箱は `clips_children` を書き、AccessKit は箱の矩形の外の節を木から外す（隣の 1 つとフォーカスを持つ節は残す、accesskit_consumer 0.39.1 の `accesskit_consumer/src/filters.rs` 17〜19・65〜88 行目）。すべての節は ScrollIntoView の操作（UIA の ScrollItem）を持ち、見える所まで動かす。任意のノードを見える所まで動かす口を Core に置き（§7「Bring into view」、今はフォーカスのあるノードだけ）、仮想化した行は `ScrollToIndex(Nearest)` で動かす（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）
  - 文字の欄の TextPattern（キャレットと選択）は、AccessKit の形の文字の run（`TextRun` の節と文字の長さ）を欄が渡すことで出る。その形と作り方は行 P02g2 で決める。P02g では、欄の中身を値として出す。値は、a11y の段が節を直す時に欄の文字の signal から読む。文字が変わると欄の中の文字の葉に印が付き、その節が直る。打鍵ごとに情報を作らない（#627 の実装。打鍵ごとに情報を作る形では、`input` の文字の欄の入力の段が 0.6 µs から 0.7〜0.8 µs になった）
- **部品の既定の役:** ボタン Button、文字の欄 Edit（AccessKit の `TextInput`）、ラベルと文字の葉 Text（ほかの節の名前にたたまれない時だけ節になる）、リンクの範囲 Hyperlink（§4.8、テキストのノードの子の節）、メニュー Menu、メニューバー MenuBar、メニューの項目 MenuItem、Select ComboBox とその一覧 ListBox と選択肢 ListBoxItem（行 AX1 から。P02g では一覧 List と選択肢 ListItem で、AccessKit には `ListBox`・`ListBoxOption` として渡していた）、Tooltip ToolTip、ダイアログ Dialog、スクロールする箱 ScrollViewer、仮想化した並び List とその行 ListItem。`SemanticsRole` から AccessKit の役（accesskit-c 0.23.2 が使う accesskit 0.25.2 の `Role`。0.25.1 と同じ）への対応は次のとおりで、括弧の中は accesskit_windows 0.35.1 が UIA に出す制御の種類である（0.35.2 でも同じ行）（`adapters/windows/src/node.rs` 65〜211 行、#627 の実装）
  - Window → `Window`、Dialog → `Dialog`（Window）、Group → `Group`、ScrollViewer → `ScrollView`（Pane）、Separator → `Splitter`（Separator）
  - Text → `Label`（Text）、Hyperlink → `Link`、Image → `Image`
  - Button → `Button`、CheckBox → `CheckBox`、RadioButton → `RadioButton`、ComboBox → `ComboBox`、Slider → `Slider`、ProgressBar → `ProgressIndicator`（ProgressBar）
  - Edit → `TextInput`（Edit）。複数行の欄は `MultilineTextInput`、パスワードの欄は `PasswordInput` にする。どちらも同じ Edit で出る。欄の種類は、部品が内部の状態（`AccessibilityStates.Multiline`・`Password`）として節に書く（#633 の実装）。パスワードの欄は、部品が値を書かない。アプリが `AccessibilityInfo.Value` で値を与えた時は、AccessKit が UIA に出す値を伏せる。同じ文字だけの値（伏せ字）はそのまま出し、ほかは文字の数だけ `•`（U+2022）にする（accesskit_consumer 0.39.2 の `write_password_value`、上流 #841。0.23.1 までは与えた値がそのまま出た。Issue #913）
  - List → `List`、ListItem → `ListItem`。Select の一覧と選択肢は、行 AX1 から公開の役 ListBox・ListBoxItem で `ListBox`・`ListBoxOption` にする。UIA の制御の種類は同じ List と ListItem だが、UIA の Selection はこちらにしか付かない（「選択」、Issue #637）
  - 行 AX1 で足す役の対応は、下の「AX1 で足す形」の役の表に書く
  - Menu → `Menu`、MenuBar → `MenuBar`、MenuItem → `MenuItem`、Tab → `TabList`（Tab）、TabItem → `Tab`（TabItem）、ToolTip → `Tooltip`
- **id:** AccessKit の節の id（64 ビット、`AccessibilityNodeId`）は、節を作るたびに 1 つずつ増える番号で、同じ番号を 2 度使わないので、ノードの場所を使い回しても重ならない（#627 の実装。ノードの番号と世代を詰める形は、世代が 64 ビットで詰めきれない）。Avalonia は `GetHashCode()` から RuntimeId を作る（`AutomationNode.cs` 64 行目）。UIA の AutomationId は `.TestId` を `accesskit_node_set_author_id` に渡し、テストと UIA の自動テストが同じ名前で探せる。ノードが消えたら、その節を親の子から外す `TreeUpdate` を渡す
- **イベント:** AccessKit は、前の木との違いから UIA のイベント（フォーカス、プロパティの変化、ダイアログの開閉、選択、文字、ライブリージョン）を出し、変わらない節には出さない。構造の変化のイベント（`UIA_StructureChangedEventId`）は出さず、クライアントが子を読み直す（accesskit_windows 0.35.1 の `adapters/windows/src/adapter.rs`）。フォーカスのイベントは、窓がキーボードのフォーカスを持つ間だけ出る（`update_window_focus_state`）。イベントを出すのは、聞いているクライアントが無くても、変わった節のある受け渡し 1 回で約 25 µs かかる。accesskit-c には、イベントを出さずに捨てる関数が無い（#633 の計測、`docs/benchmarks/p02g.md`）。聞き手が無い時に出さないようにするのは行 Q10 で、upstream に提案する。`TreeUpdate` は木が有効な間だけ渡す（`accesskit_windows_adapter_update_if_active`）
- **仮想化した並び（§3.4.2）:** a11y の木には Active の行だけを載せる。行は ListItem で、番号と項目の数から PositionInSet と SizeOfSet（`accesskit_node_set_position_in_set`・`set_size_of_set`）を書く。行の ScrollIntoView は `ScrollToIndex(Nearest)` で動かす。PositionInSet は 0 から数えて行に、SizeOfSet は項目の数を並びの節に書く（AccessKit は SizeOfSet を親から読む、`adapters/windows/src/node.rs` 682〜693 行目）。項目の数は `IVirtualHost` から読む。範囲の外に持った行のうち、フォーカスのある行だけを木に載せる（キャプチャ・ドラッグ・KeepAlive で持った行は載せない）。AccessKit は IsOffscreen を出さない（同 `properties!` に無い）。範囲の外に持った行は、並びの箱の `clips_children` の外でもフォーカスを持つので木に残る（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。フォーカスが a11y の木に無いノードに残る状態は作らない
- **Platform との境:** Core は a11y の木（節は Core の型で、`UiNode` ではない）を持ち、変わった節を `IAccessibilityBridge`（§6）に渡す。Platform.Windows の実装が、それを AccessKit の節に変えて adapter に渡す（Invariant 10: Platform は Core の型を変えない）。操作は、UI のキューから Core の a11y の木の口を通して、入力と同じ経路で配る。macOS と Linux の adapter（AccessKit の `accesskit_macos`・`accesskit_unix`）を使うかは、行 P06 と P04 で決める
- **確かめ方:**
  - Core: 木の形（役の無いノードを落とす、子が親の節につく、`Hidden`、ポップアップの順）、名前のたたみ、状態の読み取り、印の付いた節だけを渡すこと（印の無い節は渡さない）、木の無い間は印を付けないこと、仮想化した並びの Active の行と位置
  - `XylemUI.Testing`: 役と名前で探す口（§12.5）
  - Platform: 本物の UIA のクライアント（UIAutomationClient、S10 と同じ）が窓の木を読み、役・名前・状態・矩形・パターンが合い、フォーカスとプロパティの変化のイベントが届く（実装の 2 つ目の PR）。Invoke と Toggle と Expand が働く（3 つ目）
  - 実機: ナレーターで、Todo のサンプルのボタン・欄・一覧・メニュー・ダイアログが読み上げられ、操作できることを、実装の 3 つ目の PR の CI が通った後にオーナーが確かめる
  - 割り当て 0: 木の無い窓のフレームは今と同じ。木がある窓の、変化の無いフレームも割り当て 0（AccessKit の節は AccessKit が持つ）
  - 大きさ: 実行ファイルの増え方を、実装の 2 つ目の PR で測って記録する（S10 の最小の使い方で +253 KB）。`XylemUI.E2E.exe` は 5,762,560 バイトから 6,032,384 バイト（+263 KB）になった（#633、`docs/benchmarks/p02g.md`）
  - PR は、`AccessibilityInfo` の API・a11y の木・部品の既定の役・Testing の口（1 つ目）、AccessKit の取り込み・Windows の adapter・節への変換（2 つ目）、操作・仮想化した並び・リンクの範囲の節（3 つ目）に分ける。2 つ目と 3 つ目は、読むだけの木と操作を分けてレビューを小さくするために分けた（Issue #633）

**AX1 で足す形（Grill の 5 巡目でオーナーが決定、Issue #872）:** 部品の行（B1〜B12）が使う役・状態・関係・ライブリージョンを、部品の行より前に 1 回でそろえる。公開の列挙型を行ごとに足さない（Grill の 3 巡目、Issue #863）。範囲は、同梱の AccessKit が UIA に運べるものと、運べないものの XylemUI の側の代替までにする。上流の AccessKit の変更が要るものは行 AX2 に送る（下の「行 AX2 まで待つもの」）。型・列挙の値・拡張メソッドの名前は、上の型のとおりとする（Issue #878 の Grill でオーナーが決定）。同梱の版は、accesskit-c 0.23.1 が使う accesskit 0.25.1・accesskit_consumer 0.39.1・accesskit_windows 0.35.1 で、`.repos/accesskit` の tag `accesskit_windows-v0.35.1`（3 つの crate の tag が同じ commit）で読んだ。以下、`node.rs` は accesskit_windows の `adapters/windows/src/node.rs`、`adapter.rs` は同じ crate の `adapters/windows/src/adapter.rs`、consumer は accesskit_consumer の `accesskit_consumer/src/node.rs`、`lib.rs` は accesskit の `accesskit/src/lib.rs`、ヘッダーは accesskit-c 0.23.1 の release の `include/accesskit.h` を指す。同梱の版は後に accesskit-c 0.23.2（accesskit 0.25.2・accesskit_consumer 0.39.2・accesskit_windows 0.35.2、tag `accesskit_windows-v0.35.2`）に上げた（Issue #913）。ヘッダーは 0.23.1 と同じ（SHA-256 が一致）で、ヘッダーの行は変わらない。`node.rs` は 728 行目の 1 行だけが変わり、`adapter.rs` と consumer の `filters.rs`・`tree.rs` は変わらないので、引いた行はそのまま 0.35.2 を指す。consumer の `node.rs` は、586 行目の後に 4 行、709 行目の後に 8 行が入り、847 行目の 1 行が 5 行になり、856 行目の後に 20 行が入る。587 行目から後の行番号は、709 行目までは 4 つ、846 行目までは 12、848〜856 行目は 16、857 行目から後は 36 ずれる（たとえば 744〜746 行目は 0.39.2 では 756〜758 行目）。`lib.rs` は 2116 行目の後に 4 行のドキュメントが入り、それより後の行番号は 4 つずれる。以下の行番号は、どれも上の tag `accesskit_windows-v0.35.1` のものである。

AccessKit の Windows の adapter がどう決めるか（下の表のもと）:

- **制御の種類:** 役だけから決まる（`node.rs` 58〜265 行目の `control_type`）
- **パターン:** adapter が持つのは Toggle・Invoke・Value・RangeValue・ScrollItem・SelectionItem・Selection・Text・ExpandCollapse・Window だけである（`node.rs` 790〜804 行目）。Grid・GridItem・Table・TableItem・Scroll は無い
- **プロパティ:** 答えるのは `node.rs` 1306〜1330 行目の一覧と、FrameworkId・ProviderDescription・ControllerFor（1037〜1055 行目）である。LabeledBy・DescribedBy・IsDataValidForForm・HeadingLevel・LandmarkType・AcceleratorKey・AccessKey は無い
- **読まれない値:** `described_by`・`error_message`・`invalid` は、accesskit_consumer と Windows・macOS・Linux（atspi-common）の adapter のどこからも読まれない（同じ tag で `git grep` して 0 件）。節に書いても、どの OS にも出ない

**役:** 部品の行が要る役（調査の A）と、それに並ぶ役（調査の B。DV1・CT1・CH1・XS1-D12 の Grill が名前を挙げた）を足す。既にある値は動かさず後ろに足し、基底の型は `byte` のまま（24 と 41 で 65 個）にする。AccessKit の役の全部は写さない。多くは UIA の Group になり、使われない公開の面が増える。`ListBox`・`ListBoxItem`・`SearchBox`・日付の入力は、部品の内部の状態でなく公開の役にする。アプリも、選べる一覧や検索の欄を自分で作るからである。

各役の対応は次の表のとおりである。「たたむ」は中身の文字から名前を作る役（上の「名前のたたみ」）、「子なし」は子の節を持たない役、「既定」は `Live` が `Inherit` の時のライブリージョンの設定である。役の名前と、たたむ役・子なしの役の分け方は、この表のとおりとする（Issue #878 の Grill でオーナーが決定。SpinButton も子を持たない）。括弧の中の数は、AccessKit の役はヘッダーの行、UIA の制御の種類は `node.rs` の行である。

| 役 | AccessKit の役 | UIA の制御の種類 | 名前と子 | UIA のパターンと注意 |
| --- | --- | --- | --- | --- |
| Navigation | `Navigation`（389） | Group（167） | — | LandmarkType は行 AX2 |
| TitleBar | `TitleBar`（417） | Pane（204） | — | — |
| TabPanel | `TabPanel`（413） | Pane（200） | — | タブとの対応は `Controls`（下の「関係」） |
| Toolbar | `Toolbar`（418） | ToolBar（205） | — | Selection が付く（consumer 951 行目）。読み取り専用が既定（consumer 897 行目） |
| Region | `Region`（394） | Group（172） | — | LandmarkType は行 AX2 |
| Status | `Status`（407） | StatusBar（194） | たたむ。既定 Polite | — |
| Alert | `Alert`（335） | Text（105） | たたむ。既定 Assertive | — |
| AlertDialog | `AlertDialog`（336） | Window（106〜111） | — | Window のパターン。`Modal` で IsModal（`node.rs` 735〜741・1496〜1497 行目） |
| Meter | `Meter`（388） | ProgressBar（166） | 子なし | RangeValue は常に読み取り専用（consumer 861〜879 行目の一覧に無い） |
| Switch | `Switch`（320） | Button（102） | たたむ | Toggle（`node.rs` 576〜578 行目）。CheckBox と同じく、オフでも `Toggled::False` を書く |
| RadioGroup | `RadioGroup`（393） | Group（171） | — | Selection（consumer 949 行目）。中の RadioButton は Toggle でなく SelectionItem になる（`node.rs` 576〜578・654〜656 行目） |
| SpinButton | `SpinButton`（405） | Spinner（192） | 子なし | RangeValue は書ける（consumer 579 行目で文字の入力に数え、861〜863 行目で読み取り専用を持てる） |
| SearchBox | `SearchInput`（323） | Edit（81） | 子なし | Value。Edit と同じく SetValue を受ける |
| ScrollBar | `ScrollBar`（398） | ScrollBar（185） | 子なし | RangeValue は常に読み取り専用（consumer 861〜879 行目に無い）。UIA から値を動かせない |
| MenuItemCheckBox | `MenuItemCheckBox`（385） | CheckBox（163） | たたむ | Toggle。オフでも `Toggled::False` を書く |
| MenuItemRadio | `MenuItemRadio`（386） | RadioButton（164） | たたむ | SelectionItem（`node.rs` 654〜656 行目）。オフでも `Toggled::False` を書く |
| ListBox | `ListBox`（378） | List（156） | — | Selection。向きの既定は縦（consumer 587〜597 行目） |
| ListBoxItem | `ListBoxOption`（296） | ListItem（72） | たたむ | SelectionItem（`node.rs` 659〜663 行目）。ListItem と同じく、選ばれていなくても false を書く |
| Tree | `Tree`（420） | Tree（207） | — | Selection |
| TreeItem | `TreeItem`（295） | TreeItem（71） | たたむ | ExpandCollapse が常に付き（consumer 661〜668 行目）、`Expandable` が無ければ LeafNode（`node.rs` 718〜725 行目）。選ばれたかは ListBoxItem と同じに書く |
| TreeGrid | `TreeGrid`（421） | DataGrid（208） | — | Selection。Grid のパターンは行 AX2 |
| Table | `Table`（316） | Table（98） | — | Table のパターンは行 AX2 |
| Grid | `Grid`（367） | DataGrid（146） | — | Selection は付くが、選ばれた項目は常に空（下の「行 AX2 まで待つもの」） |
| Row | `Row`（289） | DataItem（68） | — | — |
| Cell | `Cell`（285） | DataItem（64） | たたむ | — |
| GridCell | `GridCell`（368） | DataItem（64） | たたむ | SelectionItem が常に付く（`node.rs` 664 行目） |
| ColumnHeader | `ColumnHeader`（313） | DataItem（95） | たたむ | — |
| RowHeader | `RowHeader`（312） | DataItem（94） | たたむ | — |
| Heading | `Heading`（371） | Text（149） | たたむ | 深さは `Level` で、UIA の Level に出る（HeadingLevel は行 AX2） |
| Disclosure | `DisclosureTriangle`（358） | Button（137） | たたむ | ExpandCollapse が常に付く（consumer 666 行目） |
| DateInput | `DateInput`（324） | Edit（82） | 子なし | Value。Edit と同じく SetValue を受ける |
| TimeInput | `TimeInput`（328） | Edit（86） | 子なし | Value。Edit と同じく SetValue を受ける |
| DateTimeInput | `DateTimeInput`（325） | Edit（83） | 子なし | Value。Edit と同じく SetValue を受ける |
| Log | `Log`（379） | Group（157） | 既定 Polite | — |
| Feed | `Feed`（362） | Group（141） | — | — |
| Article | `Article`（338） | Group（113） | — | 読み取り専用が既定（consumer 884 行目） |
| Document | `Document`（359） | Document（138） | — | — |
| Paragraph | `Paragraph`（299） | Group（75） | — | — |
| Code | `Code`（345） | Text（120） | — | — |
| Figure | `Figure`（364） | Group（143） | — | — |
| Pane | `Pane`（311） | Pane（93） | — | ほかの UIA の provider は埋め込めない（`node.rs` 1125〜1127 行目、行 D12） |

- **オフでも書く値:** オフの時に `Toggled::False` を書く役は、CheckBox・RadioButton に Switch・MenuItemCheckBox・MenuItemRadio を足す。書かないと Toggle（SelectionItem）が付かない。選ばれていない時に false を書く役は、ListItem に ListBoxItem・TreeItem を足す
- **Select の役:** Select の一覧と選択肢は ListBox と ListBoxItem にし、内部の状態 `SelectableList` を消す（上の「選択」）。`FindByRole(SemanticsRole.ListItem)` で選択肢を探していたテストは、`ListBoxItem` で探す

**状態:** `SemanticsStates` を `ushort` に広げ、6 つを足す。内部の `AccessibilityStates`（`ushort`、16 ビットのうち 15 を使う）は `uint` に広げる。足す状態は次のとおりである。

| 状態 | AccessKit（ヘッダーの行） | Windows（UIA） |
| --- | --- | --- |
| Invalid | `accesskit_node_set_invalid` に `ACCESSKIT_INVALID_TRUE`（2146・208） | 出ない（上の「読まれない値」）。代わりに、下の「Windows での折り込み」で説明に入れる |
| Multiselectable | `accesskit_node_set_multiselectable`（1193） | Selection の CanSelectMultiple（`node.rs` 1417 行目）。選択の変化は AddedToSelection と RemovedFromSelection になる（`adapter.rs` 189〜224 行目） |
| Busy | `accesskit_node_set_busy`（1211） | AriaProperties の `busy=true` だけ（`node.rs` 456〜458 行目） |
| Modal | `accesskit_node_set_modal`（1223） | Dialog と AlertDialog の Window のパターンの IsModal（`node.rs` 735〜741・1496〜1497 行目、consumer 599〜605 行目）。ほかの役では出ない |
| Expandable・Expanded | `accesskit_node_set_expanded`（2132） | ExpandCollapse の状態（`node.rs` 718〜725・1485〜1495 行目） |

- **2 つのビットの開閉:** `Expandable` が無ければ開閉の状態を書かない。`Expandable` があれば、`Expanded` の有無で開いているか閉じているかを書く。`Expanded` だけを付けた値は読まない。Flutter も、開閉を持つか（`hasExpandedState`）と開いているか（`isExpanded`）の 2 つの印で表す（3.47.8 の `engine/src/flutter/lib/ui/semantics.dart` 983〜1000 行目）
- **ポップアップのアンカー:** 開閉は今までどおり疑似状態 `Open` から読み、アプリの `Expandable`・`Expanded` は使わない。開閉の真の値は 1 つにする
- **部品の値との合わせ方:** アプリの `States` と部品の `States` は OR で合わせる。上の型の説明（部品の States は外せない、#627 の実装）のとおりである。アプリの `Invalid` が部品の `Selected` を消さない。今の `AccessibilityInfo.Over` はアプリの `States` で部品のものを置き換えているので、実装で OR に直す（Issue #878 の Grill でオーナーが決定）

**範囲:** `SemanticsRange` に `Step` と `LargeStep` を足す。0 は書かない。負・NaN・無限大は `ArgumentOutOfRangeException` にする（Issue #878 の Grill でオーナーが決定）。`with` の式はコンストラクターを通らないので、検査は `Step`・`LargeStep` の init アクセサーで行う。`Step` は `accesskit_node_set_numeric_value_step`（ヘッダー 1946 行目）で RangeValue の SmallChange（`node.rs` 630〜632・1361 行目）に、`LargeStep` は `accesskit_node_set_numeric_value_jump`（1954 行目）で LargeChange（`node.rs` 634〜638・1362 行目）になる。`LargeStep` が 0 なら、adapter は LargeChange に `Step` を出す（同 634〜638 行目）。`SemanticsRange` は 24 バイトから 40 バイトになる（`double` が 5 つ）。置き場所は、付けたノードだけの表の `AccessibilityInfo` と a11y の木の節で、`UiNode` は大きくならない。

**操作（クリックのほかの操作）:** 増やす・減らす・数値を書く・開く・閉じるは、Click と同じくハンドラで受ける（上の型の `OnIncrement` など）。状態はデータ、操作はハンドラという、この節の初めの決まりに合わせる。

- **持ち方:** ハンドラは、付けたノードだけを持つ `AccessibilityTables` の表に置く。`UiNode` にも `UiTree` の欄にも足さない。足すか外すと、そのノードに自分だけの印を付ける（上の「直し方」。木が無い間は付けない）
- **呼ぶスレッド:** 操作の要求は今と同じく窓の HWND への `PostMessage` で UI スレッドに送り（上の「スレッド」）、ハンドラは UI スレッドで呼ぶ。ハンドラを付ける拡張メソッドも、ほかの `Element` のメソッドと同じく UI スレッドで呼ぶ
- **何度も付ける:** 同じノードに `OnIncrement`・`OnDecrement`・`OnSetRangeValue`・`OnExpand`・`OnCollapse` を 2 度付けると、後のハンドラが前のものに置き換わる。前のハンドラを付けたスコープが終わっても、後のハンドラは外れない（PR #896 の Grill でオーナーが決定）
- **Disabled:** Disabled のノードには届けない。adapter も Disabled の節への要求を拒む（`node.rs` 934〜950 行目）
- **数値を書く:** UIA の RangeValue の SetValue は、`ACCESSKIT_ACTION_SET_VALUE` に `ACCESSKIT_ACTION_DATA_NUMERIC_VALUE`（ヘッダー 145・1012 行目）を付けて届く（`node.rs` 1364〜1368 行目）。adapter は節の宣言も読み取り専用も見ずに送る（同 934〜950 行目）。Core は NaN を捨て、`Minimum` から `Maximum` に切ってから `OnSetRangeValue` を呼ぶ。今は Edit の役の文字だけを受け（行 AX1 で SearchBox と日付の入力にも広げる、上の「SetValue の操作」）、数値の要求は落としている（`Win32Accessibility.Perform`）。`Range` を持つ Slider では、UIA が書ける RangeValue を見せたまま値が捨てられる。これを直す
- **読み取り専用:** `Range` を持つノードに、`OnSetRangeValue`・`OnIncrement`・`OnDecrement` のどれも無ければ、`accesskit_node_set_read_only` を書く。RangeValue の IsReadOnly は節の読み取り専用を先に見る（consumer 469〜476 行目）ので、書けない値を書けると見せない。逆は成り立たない。同じ 469〜476 行目は、読み取り専用を書いていない節でも、consumer が読み取り専用を許す役（`accesskit_consumer/src/node.rs` 861〜879 行目。文字の入力と CheckBox・ComboBox・Grid・ListBox・MenuItemCheckBox・MenuItemRadio・MenuListPopup・RadioButton・RadioGroup・Slider・Switch・TreeGrid）に無い役なら、IsReadOnly を true にする。Separator（AccessKit の Splitter）と ScrollBar は、ハンドラがあっても IsReadOnly が true で、SetValue だけは届く（adapter は読み取り専用を見ない、`node.rs` 934〜950 行目）。行 B3 の区切りは、これを UIA のクライアントのテストと Narrator で確かめる（Grill の 8 巡目でオーナーが決定、Issue #914。ロードマップの行 B3）
- **増やす・減らす:** Windows の adapter は Increment と Decrement を送らない（`adapters/windows/src` に `Increment` が無い。UIA の RangeValue は SetValue だけを持つ）。macOS の adapter は、節が Increment を宣言していれば送る（accesskit_macos の `adapters/macos/src/node.rs` 712〜729 行目）。宣言は P06・P04 で書く（上の「状態と操作」）。Windows では、`OnSetRangeValue` が無く `OnIncrement` か `OnDecrement` があるノードの SetValue を、次の代替で届ける: 今の値より大きければ `OnIncrement` を 1 回、小さければ `OnDecrement` を 1 回呼び、等しければ何もしない。どちらのハンドラも無い向きは捨てる（Issue #878 の Grill でオーナーが決定）
- **開く・閉じる:** UIA の Expand と Collapse は、ポップアップのアンカーなら今までどおりポップアップを開閉し（上の「Expand と Collapse の操作」）、そうでなければ `OnExpand`・`OnCollapse` を呼ぶ。adapter は、節が開閉の状態を持ち、今の状態と違う時だけ送る（`node.rs` 956〜978 行目）。`Expandable` を付けたのに、アンカーでもなくハンドラも無いノードは、Debug のビルドでは a11y の段で不変条件の失敗にする。Release のビルドでは要求を捨てる（Issue #878 の Grill でオーナーが決定）
- **比べたもの（GPUI は読んでいない）:** Flutter は `SemanticsProperties` に `onIncrease`・`onDecrease`・`onExpand`・`onCollapse` のハンドラを持つ（3.47.8 の `packages/flutter/lib/src/semantics/semantics.dart` 2413・2426・2587・2596 行目）。Avalonia の `IRangeValueProvider` は `SetValue(double)` と SmallChange・LargeChange を持ち、増やす・減らすは持たない（12.1.4 の `src/Avalonia.Controls/Automation/Provider/IRangeValueProvider.cs` 93・115・135 行目）

**関係:** 関係は相手の `Element` で指す。拡張メソッドは関係を持つ側（名前を受ける欄など）にだけ付け（上の型）、相手の側から結ぶ形（`label.Labels(field)`）は持たない（Issue #878 の Grill でオーナーが決定）。

- **何度も呼ぶ:** `LabelledBy`・`DescribedBy`・`Controls` は、呼ぶたびに相手を足し、呼んだ順に並べる。`ErrorMessage` は相手を 1 つだけ持ち、2 度目は置き換える（AccessKit の error-message も 1 つ、ヘッダー 1416 行目）
- **誤った相手:** 別の木の `Element`、自分自身、消えたノードは `ArgumentException` にする
- **作る順:** `Element` はノードを作った時にできるので、相手を後で作る時は、両方を作ってから呼ぶ（`field.LabelledBy(label);` を文として書ける）
- **持ち方:** 付けたノードだけを持つ `AccessibilityTables` の表（`NodeHandle` から関係へ）に置き、ノードを消すと消える。木が無い間は、宣言は表に 1 つ書くだけで、フレームの経路を通らない。相手から関係を持つ側への逆引きの表は、木がある間だけ作る
- **解決:** a11y の段が、相手の `NodeHandle` からその節を引く。相手が消えた、`Hidden` の中にある、`Excluded`、仮想化で木に載っていない、節を持たない、のどれかなら、その相手を AccessKit に渡さない。相手の節ができたり消えたり、相手の名前が変わったりすると、逆引きで関係を持つ側に自分だけの印を付ける。印の付いたノードの上と下にある相手（節を持たない相手の文字が変わる、祖先が相手を隠す）の関係を持つ側も直す。下にある相手を引くため、各ノードの下にある相手の表を持つ。表は、相手の集まりが変わった時と、相手か相手を下に持つノードが親の下に入った時（`AppendChild`・`InsertAfter`）だけ作り直す。外すだけでは作り直さない。表に残った外れた相手は、関係を持つ側を余分に直すだけで、名前を変えない。相手を持たない行の入れ替えは表を作り直さない（行 AX3）。相手が戻れば関係も戻る。関係はノードとの間にあり、「戻る」は、同じノードが `Hidden` から見えるようになるか、仮想化した並びの範囲に戻ることを言う。相手を作り直すと（`Show` を切って入れ直すと新しいノードになる）、`LabelledBy` などをもう一度呼ぶまで関係は無い
- **AccessKit への書き方:** labelled-by は `accesskit_node_push_labelled_by`（ヘッダー 1372 行目）、described-by は `accesskit_node_push_described_by`（1344 行目）、error-message は `accesskit_node_set_error_message`（1416 行目）、controls は `accesskit_node_push_controlled`（1316 行目）、active-descendant は `accesskit_node_set_active_descendant`（1408 行目）で書く
- **Windows に出るもの:** controls は UIA の ControllerFor になる（`node.rs` 1044〜1053 行目）。active-descendant は、UIA のフォーカスをその節に移す（accesskit_consumer の `accesskit_consumer/src/tree.rs` 538〜541 行目）。相手は同じ AccessKit の木の中に要る（consumer 966〜971 行目）。開いているポップアップは同じ木の根の子なので（上の「a11y の木」）、欄から候補の一覧の選択肢も指せる。labelled-by は、節に名前が無い時だけ、相手の節の名前（`Label` の節は値）を名前にする（consumer 775〜794 行目）。described-by と error-message は出ない
- **active-descendant:** フォーカスを持つ入れ物の側から、`IReadOnlySignal<Element>` で渡す。`Element` は構造体で、`default`（`Element.IsNone`）がノードの無いことを表すので、null 許容にしない。アプリの `Signal<Element>` をそのまま渡せる。キーで選択肢を移るたびに `AccessibilityInfo` を作り直さず（打鍵ごとに情報を作らない、上の「文字の欄」と同じ理由）、Signal に書くだけにする。木がある間だけ Signal の変化を購読し、入れ物の節に自分だけの印を付ける。`default` の `Element` は「無し」である。GPUI は選ばれた子の側で宣言し、フォーカスを持つ祖先がある時だけ使う（zed v1.25.3 の `crates/gpui/src/elements/div.rs` 1365〜1371 行目）。その形では、ポップアップの中の候補は欄の子孫でないので指せない
- **比べたもの（Flutter は読んでいない）:** Avalonia の `AutomationProperties.LabeledBy` は `Control` を直に指す（12.1.4 の `src/Avalonia.Controls/Automation/AutomationProperties.cs` 228 行目）。名前が無い時に相手の名前を名前にし（`src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 102〜114 行目）、UIA の LabeledBy は「not yet implemented」である（`src/Avalonia.Controls/Automation/Peers/AutomationPeer.cs` 222 行目）

**Windows での折り込み（行 AX2 まで）:** described-by・error-message・invalid は Windows のどこにも出ない（上の「読まれない値」）。labelled-by は、相手の節の名前を 1 段だけ読む（consumer 766〜794 行目）。そこで XylemUI の a11y の木が、名前と説明を自分で作って節に書く。macOS と Linux のために、関係そのものも AccessKit に書く。

- **名前:** アプリの `AccessibilityInfo.Name`、labelled-by の相手の文字、部品の名前、中身のたたみ（上の「名前のたたみ」）の順に、最初にあるものを名前にする（PR #881 のレビューの後、Issue #878 の Grill でオーナーが決定）。アプリが書いた 2 つ（名前と labelled-by）が、部品の既定の名前より先に来る。そのため a11y の木は、アプリの情報と部品の情報の名前を、合わせる前の 2 つの表（`AccessibilityTables` の `Info` と `Part`）から別々に読む。ARIA の名前の求め方（Accessible Name and Description Computation 1.2 の手順 2B）は aria-labelledby を aria-label（手順 2D）より先に使うので、アプリの名前と labelled-by の順が XylemUI と逆である。Avalonia の `ControlAutomationPeer.GetNameCore` は、`AutomationProperties.Name` が空白の時だけ LabeledBy の相手の名前を使い（12.1.4 の `src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 108〜118 行目）、この 2 つの順は XylemUI と同じである。相手の文字は、相手の節の名前か、節が無ければ相手の下の文字の葉を前順につないだもので、相手が複数なら呼んだ順に空白 1 つでつなぐ。XylemUI が名前を label に書くので、Windows では AccessKit の labelled-by からの名前は使われない（節の label が先、consumer 776 行目）
- **説明:** `Invalid` の間は error-message の相手の文字を先頭に、続けて `AccessibilityInfo.Description`、described-by の相手の文字を、空白 1 つでつないで説明にする。説明は UIA の FullDescription になる（`node.rs` 415〜421・1311 行目）
- **invalid:** error-message の相手が無い時、Windows では `Invalid` は何も伝わらない。名前にも説明にも言葉を足さない。UIA の IsDataValidForForm は行 AX2 で出す（Issue #878 の Grill でオーナーが決定）
- **割り当て:** 折り込んだ文字列は、文字が変わった時だけ作る（名前のたたみと同じ）
- **行 AX2 の後:** AccessKit が LabeledBy・DescribedBy・IsDataValidForForm を出すようになったら、説明への折り込みを続けるかを行 AX2 で決める。名前への折り込みは、Avalonia と同じく残す

**ライブリージョン:** `AccessibilityInfo.Live` で宣言する。命令でその場に読ませる口（announce）は持たない。AccessKit の Windows の adapter は UIA の通知のイベントを出さず（`adapters/windows/src` に `Notification` が無い）、上流にも命令で読ませる口が無い。XylemUI が通知のイベントを自分で出すかは、Narrator と NVDA で測ってから行 AX5 で決める（行 AX2 から分けた。Grill の 7 巡目でオーナーが決定、Issue #912）。

- **値:** `Off`・`Polite`・`Assertive` は `accesskit_node_set_live`（ヘッダー 2162 行目、値は 240〜242 行目）で書く。`Inherit`（既定）は、Alert なら Assertive、Status と Log なら Polite を書き、ほかの役では書かない。書かない節は、AccessKit が親の節の値を継ぐ（consumer 906〜910 行目）。AccessKit は役から既定の値を作らない（同じ行）ので、役の既定は XylemUI が書く。既定の値は WAI-ARIA 1.2 の alert・status・log の役の「Implicit Value for Role」（aria-live がそれぞれ assertive・polite・polite）に合わせた
- **UIA:** 値は LiveSetting に出る（`node.rs` 546〜553・1319 行目）。LiveRegionChanged のイベントは、名前を持ちライブの設定がオフでない節が足された時（`adapter.rs` 256〜263 行目）と、そういう節の名前かライブの設定が変わった時（同 313〜324 行目）に出る。名前の変化だけが引き金である
- **名前をたたむ理由:** Status と Alert は中身の文字をたたんで名前にする（上の役の表）。知らせの文字が変わると名前が変わり、イベントが出て、知らせの全部が読まれる。Log はたたまず、足された行の Text の節が親から Polite を継ぎ、足された時にイベントが出る。WAI-ARIA 1.2 で alert と status の aria-atomic の既定が true なのと同じ読まれ方になる
- **atomic:** 持たない。Windows の adapter は AriaProperties の `atomic` にしか書かない（`node.rs` 441〜444 行目）
- **費用:** 木がある間だけで、文字が変わった時だけ節を 1 つ直す（変わった節のある受け渡し 1 回で約 25 µs、上の「イベント」）
- **比べたもの（GPUI は読んでいない）:** Flutter は `liveRegion` を bool で持つ（3.47.8 の `packages/flutter/lib/src/semantics/semantics.dart` 1960 行目）。Avalonia の `AutomationLiveSetting` は Off・Polite・Assertive の 3 つである（12.1.4 の `src/Avalonia.Controls/Automation/AutomationLiveSetting.cs` 6〜26 行目）。XylemUI は、役の既定と親から継ぐことを残すために `Inherit` を足す

**深さ・位置・数:** `Level`・`PositionInSet`・`SizeOfSet` は 1 から数える整数で、0 は「無し」、負は `ArgumentOutOfRangeException` にする。検査は init アクセサーで行い、`with` の式でも効く。UIA と ARIA は 1 から数え、Avalonia の `PositionInSet`・`SizeOfSet` も `int` である（`AutomationProperties.cs` 266・282 行目）。

- **AccessKit への書き方:** AccessKit の level と position-in-set は 0 から数える（`lib.rs` 2291〜2292・2308〜2309 行目）。Core の節が 1 を引いた値を持ち、ブリッジがそれをそのまま `accesskit_node_set_level`・`accesskit_node_set_position_in_set`（ヘッダー 2018・2032 行目）で書き、adapter が 1 を足して UIA の Level と PositionInSet に出す（`node.rs` 682〜687・695〜700 行目）
- **数は入れ物に:** AccessKit の size-of-set は項目でなく入れ物に書く（`lib.rs` 2299〜2300 行目）。adapter は、項目から上へ最も近い、数を持つ祖先の値を読む（`node.rs` 689〜693 行目、consumer 629〜641 行目）。そこで `SizeOfSet` は入れ物に付ける。項目に付けた `SizeOfSet` は、その項目の子の数として読まれる
- **仮想化した並び:** 並びの節の数と行の位置は今までどおり `IVirtualHost` から書く（上の「仮想化した並び」）。アプリが値を付けた時は、ほかの欄と同じくアプリの値を使う（Issue #878 の Grill でオーナーが決定）
- **見出し:** Heading の深さは `Level` で書く。ほかの節と同じく 1 を引いた値が渡るので、UIA の Level は正しい（`node.rs` 695〜700 行目が 1 を足す）。AriaProperties の `level` は、adapter が AccessKit の値をそのまま書く（`node.rs` 500〜502 行目）ので、1 小さくなる。これは上流の食い違いで、直すのは行 AX2 である（PR #881 のレビューの後、Issue #878 の Grill でオーナーが決定）。UIA の HeadingLevel も行 AX2 で出す
- **平らに並べたツリー:** 兄弟の組ごとに数を持たせるには、a11y の木の中で TreeItem を深さごとに入れ子にする必要がある。それを行うかは行 B4 で決める。この行が決めるのは値を置く場所（入れ物）までである

**向き:** `Orientation` は `None`・`Horizontal`・`Vertical` の列挙で、`None` は書かない。ほかは `accesskit_node_set_orientation`（ヘッダー 2177 行目、値は 256・260 行目）で書き、UIA の Orientation に出る（`node.rs` 568〜574・1322 行目）。書かない時、AccessKit は ListBox を縦、TabList を横とする（consumer 587〜597 行目）。

**描く関数の節（行 CH1 から送られた口、Grill の 4 巡目でオーナーが決定、Issue #868）:** 描く関数（`DrawFunc`）で描くノード（チャートの描画域）が、自分の子の a11y の節を足す口を、この行で入れる。今の a11y の木は、1 つの `UiNode` から子の節を作るのを、テキストのリンクの範囲だけで行う（上の「v1 の契約」）。形は次のとおりにする（Issue #878 の Grill でオーナーが決定）。

```csharp
public delegate void AccessibleChildrenFunc(AccessibleChildren children, Rect bounds);   // bounds はノードの箱（ノードの座標）
public static Element AccessibleChildren(this Element element, AccessibleChildrenFunc build);

public sealed class AccessibleChildren
{
    public void Add(int key, Rect bounds, AccessibilityInfo info);     // 葉の節（点、棒）
    public void Begin(int key, Rect bounds, AccessibilityInfo info);   // 子を持つ節（系列）。End で閉じる
    public void End();
}

public static Element ActiveDescendant(this Element element, IReadOnlySignal<int?> childKey);   // 自分の子の節を key で指す。null は無し
```

- **呼ぶ時:** a11y の段が、木がある間だけ、ノードの節を直す時に呼ぶ。木が無ければ呼ばない。関数が読んだ Signal が変わると、ノードに印を付ける（木がある間だけ購読する）
- **節の id:** 同じノードの中で同じ `key` の節は、作り直しても同じ AccessKit の id を使う。`key` が重なれば Debug のビルドで不変条件の失敗にする。Release のビルドでは最初の節を残し、後の節（とその子）を捨てる
- **役:** 役の無いノードに `AccessibleChildren` を付けると、そのノードは Group の節になる。子の節を持たない役（上の役の表の「子なし」と Image・Slider など）を明示したノードに付けると、Debug のビルドで不変条件の失敗にし、Release のビルドでは子の節を作らない（PR #896 の Grill でオーナーが決定）
- **スクロール:** 関数の座標はノードの箱で、スクロールでは動かない。ノードがスクロールする箱なら、子の節の位置からスクロールのずれを引き戻して書く（AccessKit は箱の子をずれの分動かす）
- **操作:** 子の節は操作を持たない。ScrollIntoView はノード自身を見える所まで動かす。キーで点を移る描画域は、フォーカスをノードに持ち、`ActiveDescendant` の key を取る形で子の節を指す。key の節がその時に無ければ「無し」とする（Issue #878 の Grill でオーナーが決定）
- **比べたもの（Avalonia は読んでいない）:** GPUI は、要素が prepaint の後に合成の子の節を足す（zed v1.25.3 の `crates/gpui/src/window/a11y.rs` 67〜82 行目、`crates/gpui/src/element.rs` 123〜137 行目の `a11y_synthetic_children`）。Flutter の `CustomPainter` は `semanticsBuilder` で、箱と `SemanticsProperties` と key を持つ節の一覧を返す（3.47.8 の `packages/flutter/lib/src/rendering/custom_paint.dart` 26・222・307〜354 行目）

**行 AX2 まで待つもの:** 次は、AccessKit の Windows の adapter に無く、上流の変更と同梱する版の更新が要る（行 AX2、Grill の 5 巡目でオーナーが決定、Issue #872）。上流は外の人のプルリクエストを受けないので、オーナーが書く issue とコメントで、見出し、ランドマーク、フォームと関係のプロパティ、表、スクロールの順に進め、今はフォークしない（Grill の 7 巡目でオーナーが決定、Issue #912）。XylemUI が上流を待たずに木に書けるもの（表の番号・数・広がり・並び、ショートカットとアクセスキー、スクロールの操作）は行 AX4 で書き、Windows で読まれるのは下の上流の変更が入ってからである。通知のイベントは行 AX5、独自の操作は行 P06 と P04、埋め込みの fragment root は行 D12 に移した（同じ決定）。

- 表とグリッドのパターン（Grid・GridItem・Table・TableItem。`node.rs` 790〜804 行目に無く、650 行目に `TODO: tables (#29)`）。表の行と列の番号・数・広がり・並び（`RowIndex`・`ColumnIndex`・`RowCount`・`ColumnCount`・`RowSpan`・`ColumnSpan`・`SortDirection`）の公開の欄は、上流を待たずに行 AX4 で入れる（Grill の 7 巡目でオーナーが決定、Issue #912）。今の adapter は、並びを AriaProperties の `sort` にしか書かず（`node.rs` 514〜525 行目）、番号と数はどこにも出さない。上流には自分のパッチを出さず、上流の #10 と #29 の計画を支える（先頭の列の見出しの行は、#10 のコメントの計画どおり行の数に入れない。同じ決定）
- Grid と TreeGrid の選ばれた項目。Selection の `GetSelection` は項目らしい子だけを数え（`node.rs` 1420〜1430 行目、consumer 1064〜1073 行目）、Row・Cell・GridCell は項目らしい役に入らない（consumer 920〜936 行目）ので、常に空である
- UIA の LabeledBy・DescribedBy・IsDataValidForForm（上の「Windows での折り込み」の終わり）
- Scroll のパターン（上の「スクロールする箱」）
- 見出しの深さ（HeadingLevel）と、ランドマークの種類（LandmarkType。Navigation・Region など）
- AriaProperties の `level` が UIA の Level より 1 小さいこと（上の「見出し」。`node.rs` 500〜502 行目が 0 から数える値をそのまま書く）
- AcceleratorKey と AccessKey（値は行 AX4 で書く）

**確かめ方（行 AX1）:** 上の文ごとにテストを 1 つ以上置く。

- Core（`IAccessibilityBridge` の記録で読む、`AccessibilityTests`）
  - 新しい役の名前のたたみと子の節が、役の表のとおりになる
  - `Live` が `Inherit` の Alert は Assertive、Status と Log は Polite になり、ほかの役は書かれない。`Off` を付けた Alert は Off になる
  - 部品の `Selected` とアプリの `Invalid` が両方残る（OR で合わせる）
  - アンカーでないノードの開閉は `Expandable`・`Expanded` から読み、`Expanded` だけの値は読まない。ポップアップのアンカーは、アプリの値でなく疑似状態 `Open` から読む
  - `SemanticsRange` の `Step`・`LargeStep` の負・NaN・無限大と、`Level`・`PositionInSet`・`SizeOfSet` の負は、コンストラクターでも `with` の式でも `ArgumentOutOfRangeException` になる
  - `Level` と `PositionInSet` は 1 を引いて節に書かれ、0 は書かれない
  - 関係は、相手を後で作っても結ばれる。相手が消える、`Hidden` になる、`Excluded` になる、仮想化した並びの範囲から出ると落ち、戻ると戻る。別の木の相手と自分自身は `ArgumentException`、`ErrorMessage` の 2 度目は置き換える
  - 名前はアプリの `Name`、labelled-by の相手の文字、部品の名前、たたみの順に決まり、相手の文字が変わると名前が変わる。部品の名前と labelled-by の両方があるノードでは、labelled-by の相手の文字が名前になる
  - 説明は、`Invalid` の間だけ error-message の文字を先頭に持つ
  - active-descendant の Signal を書くと、入れ物の節だけが直る。相手はポップアップの中の節でもよい
  - ハンドラを足すか外すと自分だけの印が付く。Disabled のノードには届かない。数値の要求の NaN は捨て、範囲の外は切ってから届く。`OnSetRangeValue` が無い時は、大きい値で `OnIncrement`、小さい値で `OnDecrement` が 1 回呼ばれる
  - `Range` を持ちハンドラの無いノードは、読み取り専用として節に書かれる
  - アンカーでもハンドラも無い `Expandable` のノードは、Debug のビルドで不変条件の失敗になる
  - 描く関数の節: 関数は木がある間だけ呼ばれ、同じ `key` の節は id を保ち、読んだ Signal の変化で作り直される
  - 木の無い間は、関係・ハンドラ・ライブ・描く関数の節を足しても、印も節も作らない（`Marks_AreNone_WhileTheTreeIsNotMade` を広げる）
  - 関係・ライブ・ハンドラ・描く関数の節を持つ木の、変化の無いフレームは割り当て 0（`SteadyState_FocusAndHoverWithTheTree_AllocatesNothing` を広げる）
- Platform（AccessKit の節の値を、AccessKit の読む関数で読み戻す。UIA を通さない）
  - すべての `SemanticsRole` が役の表の AccessKit の役になる。対応の無い役を足すと落ちる
  - 状態・範囲のステップ・関係・ライブ・深さ・位置・数・向きが、上の関数で節に書かれる。読む関数は試験のためだけに `AccessKit.cs` に宣言する
- Platform（本物の UIA のクライアント、`UiaTests`）
  - 役の表の全部の役の制御の種類を、1 回の木の読みで確かめる（`Tree_IsReadByUia_WithRolesNamesStatesAndBoxes` と同じ形）
  - Switch と MenuItemCheckBox に Toggle が付き、オフで Off になる。RadioGroup の中の RadioButton と MenuItemRadio に SelectionItem が付く
  - ListBox・Tree・RadioGroup に Selection が付き、CanSelectMultiple は `Multiselectable`、IsSelectionRequired は `Required` に従う。複数選択の入れ物では AddedToSelection のイベントが出る
  - TreeItem の Expand が `OnExpand` を呼ぶ。`Expandable` の無い TreeItem は LeafNode
  - RangeValue の SmallChange と LargeChange がステップに従い、`LargeStep` が 0 なら LargeChange はステップになる。SetValue(42) が `OnSetRangeValue` に 42 で届き、Disabled では拒まれる。ハンドラの無いノード、Meter、ScrollBar は IsReadOnly が true
  - LiveSetting を id で読む（`VirtualListRows_GiveTheirPlaceAndCount` と同じ読み方）。Status の文字を変えると LiveRegionChanged のイベントが届く
  - Level・PositionInSet・SizeOfSet・Orientation を id で読む。`Level` 2 の Heading は UIA の Level が 2 で、AriaProperties の `level` は 1 である（上流の食い違いを固定し、行 AX2 で書き直す）
  - SearchBox・DateInput・TimeInput・DateTimeInput の Value の SetValue が欄の文字を置き換え、`ReadOnly` か Disabled の欄では置き換えない（`SetValue_WritesTheField_NotAReadOnlyOne` と同じ形）
  - Controls が ControllerFor に、error-message の文字が FullDescription に、labelled-by の相手の文字が Name に出る
  - active-descendant を移すと、相手の節にフォーカスのイベントが届く
  - `Modal` の AlertDialog の IsModal が true になる
  - 上流の穴を固定する試験: Grid に Grid のパターンが無く、Selection の GetSelection が空で、LabeledBy が空である。行 AX2 で AccessKit を上げた時に落ち、行 AX2 がそれを書き直す
- `XylemUI.Testing`: `AccessibilityOf` が新しい値を返す（§12.5）
- macOS と Linux: Increment・Decrement・SetValue・Expand・Collapse の宣言は、行 P06・P04 で書いて確かめる
- 実機: ナレーターで、Status の知らせ、TreeItem の開閉、`OnSetRangeValue` を持つ Slider の値の変更が読み上げられ、操作できることを、実装の PR の CI が通った後にオーナーが確かめる

Windows の UIA は、AccessKit の Windows の adapter が COM サーバー（`IRawElementProviderSimple` 等）として出す（上の「P02g で入れる形」、S10）。source-generated COM（`[GeneratedComClass]` と `StrategyBasedComWrappers`）は、インターフェースの属性をリフレクションで読むので、NativeAOT のリフレクションの実行時とメタデータがリンクされ、`XylemUI.E2E.exe` が 4.28 MB でなく 4.71 MB になった（F1）。

### 4.5 フォント調達：OS API + 最小サブセット同梱のハイブリッド

比較対象: OSインストール済みフォントのみ利用、フォールバックフォント全同梱、ハイブリッド。

**採用: ハイブリッド。** OS側のフォールバック解決に失敗した場合のみ同梱フォントを使う。フォールバック解決ロジック自体（文字列/Unicode範囲→適切なフォント）は自作せず各OS APIに委譲する。

| プラットフォーム | フォント列挙                        | フォールバック解決      |
| ---------------- | ----------------------------------- | ----------------------- |
| Windows          | DirectWrite `IDWriteFontCollection` | `IDWriteFontFallback`   |
| macOS            | Core Text `CTFontManager`           | `CTFontCreateForString` |
| Linux            | fontconfig `FcFontList`             | `FcFontMatch`           |

```csharp
public interface IFontProvider
{
    // text の start から、1 つのフォントで描ける長さ、そのフォントと拡大率。どの OS のフォントでも描けない範囲は
    // Font が null で、Length はその範囲の長さ（1 以上）
    FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request);
}

// Family が null なら既定のフォント（下の「既定のフォント」）
public readonly record struct FontRequest(string? Family, FontWeight Weight, FontSlant Slant, FontStretch Stretch);

// Scale は、返したフォントの em の大きさに掛ける倍率（DirectWrite の MapCharacters の scale）
public readonly record struct FontMatch(Font? Font, int Length, float Scale);

static FontMatch ResolveWithFallback(IFontProvider provider, ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
{
    FontMatch match = provider.ResolveFont(text, start, language, request);
    return match.Font is null ? match with { Font = FontFallback.Bundled, Scale = 1 } : match;
}
```

**F1 の方式（F1 の Grill で決定、Issue #145）:** フォールバックは、文字列の範囲ごとに OS に任せる。Windows は DirectWrite の `IDWriteFontFallback::MapCharacters` に範囲を渡し、返ってきた「同じフォントで描ける長さ」をそのまま 1 つの run にする。GPUI も同じく、アプリのフォールバックに `GetSystemFontFallback` を足して DirectWrite に任せる（Zed v1.24.3 の `crates/gpui_windows/src/direct_write.rs`）。Avalonia は Skia の `SKFontManager.MatchCharacter`（`FontManagerImpl.cs`）、Flutter はプラットフォームの既定のフォントに任せる（`TextStyle.fontFamilyFallback` の API ドキュメント）。

- **言語:** 漢字は日本語と中国語で同じ文字コードを使うので、OS は言語でフォントを選ぶ（DirectWrite は `IDWriteTextAnalysisSource::GetLocaleName` で読み、日本語なら Yu Gothic、中国語なら Microsoft YaHei）。言語を渡さないと、日本語の漢字に中国語のフォントが選ばれうる。S8b でシェーピングが言語（`TextLanguage`）を必ず取ると決めたのと同じく、`ResolveFont` も取る（PR #146 のレビュー）
- **描けない範囲:** どの OS のフォントでも描けない範囲は、`Font` が null で、`Length` がその範囲の長さ。`MapCharacters` も、フォントが null のとき `mappedLength` を「飛ばす文字の数（欠けたグリフで描く）」として返す（Microsoft Learn の `IDWriteFontFallback::MapCharacters`）。`ResolveWithFallback` はその範囲を同梱フォントの run にする
- **拡大率:** `MapCharacters` は、フォールバックのフォントの em の大きさに掛ける倍率（`scale`）も返す。DirectWrite が自分の layout で掛けるのと同じく、シェーピングとラスタライズの大きさに掛ける。捨てると、倍率を持つフォールバックの対応付け（`IDWriteFontFallbackBuilder::AddMapping` の `scale`）を指定したアプリで、字の大きさが DirectWrite と変わる
- **grapheme cluster:** run は grapheme cluster（ZWJ の並び、結合文字、異体字セレクタ、絵文字の修飾子）の途中で切らない。grapheme の区切り（UAX#29）は行 T1 なので、F1 では DirectWrite が切らないことをテストで確かめる。切ることがあれば、T1 で cluster の境界に合わせて切り直す。F1 で確かめると、DirectWrite（Windows 11 26300）は、ZWJ でつないだ家族の絵文字（8 文字）、肌の色の修飾子つきの絵文字、結合文字のアクセント、絵文字の異体字セレクタのどれも、1 つの範囲に入れた（`DirectWriteFontProviderTests`）
- **既定のフォント:** アプリもテーマもフォントを指定しないときは、OS の UI のフォント。Windows は GPUI と同じく `SystemParametersInfoW(SPI_GETICONTITLELOGFONT)` の `lfFaceName` で、取れなければ Segoe UI（Zed v1.24.3 の `direct_write.rs` の `get_system_ui_font_name`）。英語の Windows では Segoe UI、日本語の Windows（ja-JP）では Yu Gothic UI になる（F1 で確かめた）。Flutter・Avalonia・GPUI も OS の既定のフォントを使う。§13 の Fluent テーマは自分のフォント（Windows 11 の Segoe UI Variable）を指定し、それが無い環境ではこの既定に戻る。同梱するフォントは既定の見た目には使わない
- **扱う OS:** F1 は Windows だけ。macOS の Core Text（`CTFontCreateForString`）は行 P06、Linux の fontconfig（`FcFontMatch`）は行 P04 で、同じインターフェースの実装として入れる

**アプリのフォント（IC1 の Grill の Q6、Issue #708）:** アプリとテーマは、フォントのファイルのバイト列を登録できる。登録したフォントは、OS のフォントより先に探す。比べた 3 つも、バイト列から登録し、OS のフォントより先に探す。GPUI は `TextSystem::add_fonts` で登録し（Zed v1.25.3 の `crates/gpui/src/text_system.rs` 295〜301 行目）、Windows では登録したフォントのコレクション、OS のコレクションの順に探す（`crates/gpui_windows/src/direct_write.rs` 320 行目）。Flutter は `loadFontFromList` で登録し（3.47.8 の `engine/src/flutter/lib/ui/text/font_collection.cc` 151〜176 行目）、登録したフォントのマネージャを OS のものより前に置く（`engine/src/flutter/txt/src/txt/font_collection.cc` 61〜76 行目）。Avalonia は `FontManager.AddFontCollection` で登録する（12.1.4 の `src/Avalonia.Base/Media/FontManager.cs` 249 行目）。Fluent のテーマは、アイコンのフォント（§5.0.4）をこの口で登録する。

```csharp
namespace XylemUI;

public static class AppFonts
{
    // data の中のフォントをすべて登録する（.ttc なら面ごと）。配列は写さずに持つので、渡した後に書き換えない
    public static void Add(byte[] data);
}
```

- **名前:** ファミリー・太さ・傾き・幅は、フォントの `name` と `OS/2` の表から読む（GPUI と Avalonia と同じ。Flutter は名前を渡すこともできる）。`FontRequest.Family` が登録したファミリーの名前なら、登録したフォントの中から、太さ・傾き・幅の一番近いものを選ぶ。OS に同じ名前のファミリーがあっても、登録したほうを使う。Windows では面を選ぶのは DirectWrite で、DirectWrite は太さを `STAT` の表から `OS/2` より先に読む（IC1 の 1 つ目の PR のテストのフォントで、`STAT` が 400 と書いた太字の面を、DirectWrite は 400 と読んだ）。テストモードの選び方は `OS/2` を読み、CSS の順（CSS Fonts 4 の §5.2）で一番近い面を選ぶ
- **足りない文字:** 登録したフォントに無い文字は、今のフォールバック（OS のフォント、その後に同梱フォント）に回す。Windows では、`MapCharacters` に、登録したフォントのコレクションを基のコレクションとして渡す
- **消さない:** 登録したフォントは、プロセスが終わるまで持つ。GPUI と Flutter も、消す口を持たない
- **写す回数:** 渡した配列は写さずに持つ（GPUI の `Cow<'static, [u8]>` と同じ）。埋め込みのリソースから読むアプリは、`GetManifestResourceStream` から `byte[]` へ 1 回写して渡す。同梱フォント（下）も、リソースのストリームから `byte[]` へ 1 回写す（`FontFallback.OpenBundled`）。そこから先は、どちらも写さない
- **呼べる時:** UI スレッドから、いつでも呼べる。ほかの公開 API と同じく、入口で `UiThread.VerifyAccess` を呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。登録は、`IFontProvider` が探すコレクション（Windows では `MapCharacters` に渡す基のコレクション）を差し替え、文字のノードに測り直しの印を付けるので、シェーピングと同じスレッドで行う。GPUI は `RwLock` と `font_generation` でほかのスレッドからの登録を守るが、XylemUI の Text と Core にはその仕組みが無い。フォントのバイト列をワーカーで読むアプリは、結果をメッセージで UI スレッドへ渡してから `Add` を呼ぶ（§2.12）。`UiThread` は Core にあるので、`AppFonts` は Core に置き、Text の内部の登録の表（`InternalsVisibleTo`）に渡す。登録すると、開いている窓は、次のフレームで文字のノードをすべて測り直す。測った文字は、登録の前に選んだフォントを持っているためである。GPUI も、登録で版を進め、行の layout のキャッシュを捨てる（`crates/gpui/src/text_system/line_layout.rs` 875 行目）
- **読めないデータ:** フォントとして読めないバイト列には `ArgumentException` を投げる
- **テスト:** テストのフォント（下）だけで描くテストモードでも、登録したフォントは使う。アプリが持つフォントは、OS が変わっても変わらないためである
- **OS:** Windows は、DirectWrite の `IDWriteInMemoryFontFileLoader`（写さずに読む。グリフのラスタライザがすでに使う）と `IDWriteFontSetBuilder` でコレクションを作る（GPUI と同じ。`direct_write.rs` 360〜395 行目）。macOS は行 P06、Linux は行 P04 で、同じ契約を入れる

同梱フォントは SIL Open Font License（OFL、静的リンク・改変・同梱に制約なし）のもので、OS のフォールバックがどのフォントも返さなかったときの終点にだけ使う（F1 の Grill で決定）。中身は `.notdef`（幅 1 em の矩形）と基本ラテン文字（U+0020–007E）だけで、Regular の 1 つ。Noto Sans（`notofonts/latin-greek-cyrillic`、OFL 1.1、Reserved Font Name なし）の Regular から fontTools で抜き、`.notdef` を幅 1 em の矩形に描き直し、ファミリー名を「XylemUI Fallback」に変える。作り方のコマンドと元のファイルの SHA-256 は、テスト用のフォントと同じ形で README に書く。CJK・絵文字・キリル文字などは同梱しない。比べる相手のどれも CJK のフォールバック用のフォントを同梱せず、デスクトップ版の Windows は日本語（Yu Gothic など）と絵文字（Segoe UI Emoji）のフォントを持つ（Server Core やコンテナの Windows は持たないことがあり、そこでは日本語が豆腐になる）。CJK の基本範囲（約 2 万字）のサブセットだけで数 MB になり、配布物の目安（§11.3 の受け入れ、5 MB 以下、今は 4.1 MB）を超える。同梱フォントは埋め込みリソースとして実行ファイルに含め、リソースのストリームから `byte[]` へ 1 回だけ写し、その配列を写さずに HarfBuzz とラスタライザに渡す（Windows は DirectWrite の `IDWriteInMemoryFontFileLoader`、Linux は FreeType の `FT_New_Memory_Face`、§5.0.3）。OS のフォントは、ファイルを読み取り専用で写像して開き（`Font.FromFile`）、バイト列を写さない。日本語・韓国語・絵文字のフォントは 1 つ 13〜14 MB あり、読んで写すと、最初のフォールバックで private bytes が 65.0 MB 増え、39.7 ms かかった。写像すると、ページはファイルのもので DirectWrite の写像とも共有され、+0.6 MB（プロバイダを作る分を含む）、1.2 ms 前後になった（NativeAOT、`XylemUI.E2E` の `font-fallback`、`docs/benchmarks/f1-fallback.md`）。

**テストのフォント（S8 の Grill でオーナーが決定）:** テキストのテストは、OS のフォントに依らないよう、Noto Sans JP（OFL）から ASCII とテストで使う日本語だけを抜いた小さなサブセットをテストに置き、ライセンスと作り方（`pyftsubset` のコマンド）を添える。製品の同梱フォントと DirectWrite のフォールバックは行 F1（上の「F1 の方式」）

**フォールバック解決の終端保証**: OSフォントにも同梱フォールバックフォントにもグリフが存在しない文字（未知の言語、最新のUnicode絵文字、未インストールの特殊記号等）が入力された場合の挙動を定義する。対策なしでは、フォールバック解決が終端せず無限ループに陥るか、HarfBuzzがグリフID`0`（`.notdef`、いわゆる「豆腐」）を返した後のアドバンス幅計算が想定外の値になり、以降の文字の配置座標がすべてずれるリスクがある。

**採用: 同梱フォールバックフォントには、明確に規格化されたサイズ（幅1emの矩形）を持つ`.notdef`グリフを必ず含める。フォールバック解決チェーン（§4.1のステップE）の最後は、OS解決・同梱フォント双方で見つからない場合、必ず同梱フォントの`.notdef`を返して探索を打ち切るという終端規則で確定させる。** これにより、どのような入力に対しても`ResolveWithFallback`（§4.5）は有限時間で必ず `Font` が null でない `FontMatch` を返し、`Length` は 1 以上なので文字列の終わりまで必ず進むことが保証され、後続のシェーピング・レイアウト計算が未定義状態に陥ることを防ぐ。

エンジンが `.notdef` の矩形を描く形は採らない（D3 の Grill、Issue #441）。理由は要件である。OS にフォントが無い環境（Server Core、コンテナ、CI）でも、フォールバックが必ず終わる（GPUI はどの候補も解決しないと panic する、`crates/gpui/src/text_system.rs` 370〜389 行目）。豆腐が、ふつうのグリフと同じ経路で、切り抜き・変換・ClearType・キャレットの位置を通って同じ見た目になる。比べた 3 つも、エンジンで箱を描かず、フォントの `.notdef` を使う（skparagraph の `modules/skparagraph/src/OneLineShaper.cpp` 147〜160 行目、Avalonia の `src/Avalonia.Base/Media/TextFormatting/TextCharacters.cs` 217〜245 行目）。費用は、フォントのファイルが 14,416 バイト（`src/XylemUI.Text/Fonts/XylemUIFallback.ttf`）で、NativeAOT の実行ファイルの中では約 14 KB である（`docs/benchmarks/f1-fallback.md` 45 行目のマップファイル）。

### 4.6 カラー絵文字フォーマットのv1範囲

カラー絵文字にはCOLR/CPAL、CBDT/CBLC、sbix、SVGの複数形式があり、フォントによって採用形式が異なる。

**採用（v1）: 色のグリフは、グリフと同じラスタライザ（§5.0.3）で描く。** Windows は、DirectWrite の `IDWriteFactory4::TranslateColorGlyphRun` で色のグリフを COLRv0 の層に分け、層ごとのグレースケールのカバレッジを層の色で CPU の上で重ねる（GPUI と同じく COLRv0 を描く。Zed v1.24.3 の `crates/gpui_windows/src/direct_write.rs` 938〜967 行目。§5.0.3「色のグリフ」）。T6 の Grill では、OS が描く形式すべて（COLRv1 のペイントの木・SVG・ビットマップを含む）を Direct2D で描くと決めた（Issue #187）が、実装して測ると、Direct2D の COLRv1 は初めて出る絵文字 1 つに 4〜4.6 ms（COLRv0 の 10〜30 倍）かかり、Direct2D と WIC を読み込むとプライベートメモリが 8.5 MB 増えた（§11.3 の目安の 64 MB を超える）。比べた 3 つ（GPUI・Flutter・Avalonia）は、この機械（Windows 11 26300）でどれも COLRv0 で描いていた（Skia の COLRv1 の経路は Windows 11 の SDK でビルドしたときだけ入る。`src/ports/SkScalerContext_win_dw.cpp` 433 行目。Flutter 3.47.7 と Avalonia 12.1.4 は、画面では COLRv0 の絵文字だった）。そこで COLRv0 だけを描く形に決め直した（PR #192 で Q11、オーナー決定）。Windows 11 の Segoe UI Emoji は COLR の version 1 で、3,487 グリフのそれぞれが v0 の層と v1 のペイントの木を持つ（fontTools で読んだ）ので、どの絵文字も v0 の層で描ける。T9 の Grill（Issue #207）で、PNG のビットマップの色のグリフ（sbix・CBDT。DirectWrite の `DWRITE_GLYPH_IMAGE_FORMATS_PNG`）も描くと決めた（Flutter と Avalonia と同じ。§5.0.3「色のグリフ」の「PNG のビットマップ」）。COLRv1 のペイントの木と SVG は、比べた 3 つがどれも Windows の出荷されたビルドで描かず（Skia の COLRv1 の経路は Flutter と SkiaSharp の SDK では入らず、SVG のデコーダーはどちらも登録しない）、Windows のフォントにもそれだけのグリフが無い（Windows 11 26300 の色のフォントは Segoe UI Emoji だけで、どのグリフも COLRv0 の層を持つ）ので、v1.x の行 T11 に送る。macOS は Core Text が描くので、Apple Color Emoji（sbix）も描ける。Linux は FreeType の COLR/CPAL（Noto Color Emoji は COLRv1 に移行済みで、ベクターベースのため HiDPI や拡大縮小で画質が落ちない）（T4 の Grill）。色のグリフは、単色のグリフとは別の種類のページ（premultiplied の BGRA）に入れる（GPUI も色のグリフを別のアトラスで描く）。T4 では行 T6 に送り（T4 の Grill）、T6 で入れた。

**対象外（v1では実装しない）**: Linux の FreeType の経路での sbix、CBDT/CBLC（旧Android/旧Noto Color Emojiのビットマップ形式）、SVG-in-OpenType。同梱フォントは絵文字を持たない（§4.5、F1 の Grill）ので、絵文字は OS のフォールバックが返すフォントで描く。Linux で OS側フォールバック解決で得られたフォントがsbix等の非対応形式だった場合、色情報のないモノクロ輪郭で表示するフォールバック処理を用意する（クラッシュを避けるための最低限の縮退動作）。

**ロードマップへの明記**: macOS の Apple Color Emoji は Core Text が描く（T4 の Grill）。Linux の FreeType の経路での sbix・SVG・CBDT/CBLC は§10.4の段階的実装順序における**v1.x（v1.0達成後の追加フェーズ）**として明示的にロードマップへ位置づける。「対象外」は「いつか対応する」の曖昧な先送りではなく、v1.0の後続フェーズとして具体的に追跡する。

### 4.7 IME（P02c の Grill でオーナーが決定、Issue #506）

変換中の文字（未確定の文字）を欄の中に描き、OS の IME と文書をやりとりする。実装は行 P02c で、PR を 3 つに分ける。1 つ目は Core の口と欄の描き方とヘッドレスの道具、2 つ目は Windows の TSF、3 つ目はタッチキーボードと入力の種類と計測である。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）・Chromium・WPF と、Microsoft の文書を読んで決めた。

**比べた 5 つ:**

- Flutter・Avalonia・GPUI の Windows は IMM32 である。3 つとも IME 自身の変換の窓を隠し、変換中の文字を欄の中に下線 1 本で描く。文節の区切りは描かず、IME の問い合わせ（`WM_IME_REQUEST`）にも答えない。Flutter の `OnImeRequest` は空で、TODO だけがある（`engine/src/flutter/shell/platform/windows/flutter_window.cc` 997〜1003 行目）
- Chromium は 2019 年に TSF を既定にし（コミット ddcdbef496）、2024 年に IMM32 のコードを消した（cc3c872a63、"Remove IMM32 from Windows"）
- WPF は TSF の文書の口（`System.Windows.Documents.TextStore`、`ITextStoreACP` の実装）を持つ

**方式: Windows は TSF。** 要件に挙げた再変換・周辺の文字・タッチキーボードを、すべて満たせるのは TSF だけである。

- IMM32 でも、`WM_IME_REQUEST` に答えれば、再変換（`IMR_RECONVERTSTRING`）と周辺の文字（`IMR_DOCUMENTFEED`）は扱える。`IMR_DOCUMENTFEED` は、IME が変換の精度のために、変換した文字を文書から取り直す問い合わせである（Microsoft Learn の IMR_DOCUMENTFEED）。この節の前の版は「IMM32 には周辺の文字を渡す仕組みが無い」と書いていたが、誤りだった
- TSF でしか届かないものがある。タッチキーボードの予測と自動修正（`TS_STATUS` の `TS_SS_TKBAUTOCORRECTENABLE`・`TS_SS_TKBPREDICTIONENABLE`）、入力の種類の通知、候補の窓を欄にそろえること（`TS_SD_UIINTEGRATIONENABLE`）である。`SetInputScope` の文書は、文書の管理（Document Manager）に結び付いていない窓では、タッチキーボードなどへ通知しないと書く。WPF の `TextStore` の説明は、文書の口が IME の入力・音声入力・手書きを可能にすると書く
- IME そのものは TSF で作ることが求められ、IMM32 の IME は止められる（Microsoft Learn の Input Method Editor requirements）。TSF の働きは、TSF も IMM32 も使うように書かれていないアプリにも、Windows XP から与えられる（Microsoft Learn の ImmDisableTextFrameService の説明）
- 実装は、OS から呼ばれる文書の口 `ITextStoreACP2`（25 のメソッド）と、変換の始まりと終わりを受ける `ITfContextOwnerCompositionSink`、表示の属性を読む `ITfTextEditSink` である。OS から呼ばれる COM なので、`XylemUI.Platform.Windows` のほかの COM と同じく、手書きの vtable で書く。宣言は TerraFX.Interop.Windows（`ITextStoreACP2`・`ITfThreadMgr` などを持つ）、OS から呼ばれる側は、最初の欄が `[UnmanagedCallersOnly]` の関数の表を指す構造体（`TextAnalysisSource`・`DirectManipulationViewport` と同じ）にする。source-generated COM（`[GeneratedComClass]`・`StrategyBasedComWrappers`）は、インターフェースの属性をリフレクションで読み、F1 で実行ファイルを 0.43 MB 大きくしたので使わない（`docs/design-decisions.md`、`.cursor/rules/interop.mdc`。スパイク #510 は試作なので使った。Issue #535）。組み込みの COM 相互運用は、実行時に IL を作るので NativeAOT で使えない。スレッドの管理（`ITfThreadMgr`）は UI スレッドに 1 つで、WPF の `TextServicesHost` と同じく、欄の文書の管理と文脈を作って積む（`CreateDocumentMgr`・`CreateContext`・`Push`）。作るのは、木が欄の相手を結ぶとき（`Attach`）で、外すとき（`Detach`）に捨てる。TSF に渡すのはフォーカスのある 1 つの欄の文書だけである（P02c の 2 つ目の PR）。フォーカスは `AssociateFocus` で窓に結ぶ。窓を壊す前に外す（壊した後の `AssociateFocus` は `E_INVALIDARG` を返した、スパイク #510）
- 変換中に IME が文書に書いた文字（`SetText`・`InsertTextAtSelection`）は、欄に変換中の文字として渡す（`Compose`）。変換していない間は確定した文字として渡す（`Replace`）。編集が終わったとき（`ITfTextEditSink::OnEndEdit`）に、変換中の範囲と文節の表示の属性を読み直し、欄の変換中の文字をその範囲と文節に合わせる（P02c の 2 つ目の PR）
- 変換中の範囲は、変換の見え方（`ITfCompositionView::GetRange`）から読む。`OnUpdateComposition` の新しい範囲は、Google 日本語入力では毎回 null だった（スパイク #510）

**文字の入力の相手（Core）:** OS の IME は、欄の文字・選択・位置を読みに来て、書き換えを頼む。この節の前の版の `ITextInputBackend` は、アプリから OS へ押し付ける形で、TSF とは向きが逆だった。GPUI の `InputHandler` は、macOS の `NSTextInputClient` と 1 対 1 の口で、Windows でも同じ口を使う（`crates/gpui/src/platform.rs` 2236〜2420 行目）。XylemUI もこの形にする。

```csharp
// XylemUI（Core）。欄が実装し、フォーカスを得たときに木に登録する。位置は UTF-16 コード単位
internal interface ITextInputClient
{
    int Length { get; }                                         // 変換中の文字を含む、欄の文字の長さ
    void CopyText(int start, Span<char> into);                  // 範囲の文字
    TextSelection Selection { get; }
    void Select(TextSelection selection);                       // IME が選ぶ。IME へは知らせない
    (int Start, int End)? Composition { get; }                  // 変換中の範囲。無ければ null
    bool BoundsOf(int start, int end, out Rect bounds);         // 範囲の画面の位置。ウィンドウの論理の画素。レイアウトの前は false（TS_E_NOLAYOUT）
    bool PositionAt(Vector2 point, out int position);           // 窓の点の下の位置。文字の外なら最も近い位置（TSF の GetACPFromPoint）
    void Replace(int start, int end, ReadOnlySpan<char> text);  // start〜end を確定した文字で置き換える
    // start〜end を text で置き換え、変換中の文字にする。変換が無いときも、置き換えるのは選択ではなく
    // この範囲（TSF の SetText と同じ）。cursor と clauses は text の中の位置
    void Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses);
    void EndComposition();                                      // 変換が終わった（確定か取り消し）
    bool ReadOnly { get; }
    TextInputKind Kind { get; }
}

public enum TextInputKind { Text, Url, Email, Number, Telephone, Password }

// 変換中の文字の中の位置。線の形・太さ・色は、IME の表示の属性（TF_DISPLAYATTRIBUTE）のとおり
public readonly record struct ImeAttributeRun(
    int Start,
    int End,
    DecorationStyle? Line,      // §4.8。null なら線を引かない（TF_LS_NONE）
    bool Thick,                 // fBoldLine
    Color? LineColor = null,    // crLine。null なら、この範囲の文字を描く色（TextColor があればそれ、無ければ欄の文字の色）
    Color? TextColor = null);   // crText。null なら欄の文字の色
```

- 変換の状態（変換中の文字、その中のキャレット、文節）は欄が持つ。木のノードには持たせない。この節の前の版の `ImeCompositionState` と `SurroundingText` は使わない。周辺の文字は、OS が `CopyText` で直接読む。文字のシグナルには、確定した文字だけを書く。アプリが確定の前の文字を受け取らないためで、Avalonia も変換中の文字を `PreeditText` に分け、`Text` に入れない（`TextBoxTextInputMethodClient.cs` 147〜157 行目の `SetPreeditText`、12.1.4。P02c の 1 つ目の PR）
- 木は、フォーカスのあるノードの相手を持つ。フォーカスが相手を持つノードへ移ると、プラットフォームは IME を有効にし、相手を持たないノードへ移ると無効にする。Avalonia と GPUI も、文字を受け付けない部品にフォーカスがあるときは IME を外す（GPUI の `crates/gpui_windows/src/events.rs` 683〜711 行目の `ImmAssociateContextEx`）。Windows では、文書の管理を外す（`AssociateFocus` に null）だけでは IME は止まらない。半角/全角で IME を入れ直すと IMM32 の道が働き、既定の変換の窓が出た。入力の文脈も外す（`ImmAssociateContextEx` に null。外した後の `ImmGetContext` は 0、スパイク #510）。無効の間、キーは命令として配る。窓が非活性の間も、相手は結んだままにする。OS は窓ごとに入力の文脈を保ち、窓に戻ると変換を続けられるためである（P02c の 1 つ目の PR）
- macOS と Linux は、後の行で同じ口につなぐ

**アプリから OS への知らせ:** OS の IME は欄の文書の写しを持つので、OS を通さずに欄が変わったら、欄から OS へ知らせる。知らせないと、再変換・周辺の文字・候補の窓の位置が古い内容で動く。TSF では文書の口の相手（`ITextStoreACPSink`）の `OnTextChange`・`OnSelectionChange`・`OnLayoutChange` に当たる。

```csharp
// XylemUI（Core）。プラットフォームが実装し、木と欄が呼ぶ
internal interface ITextInputPlatform
{
    void Attach(ITextInputClient client, bool showKeyboard); // 木が呼ぶ。フォーカスが相手を持つノードへ移った。前の相手の代わりなら、その変換を確定してから。showKeyboard は指かペンの押下
    void Detach();                                          // 木が呼ぶ。相手を持たないノードへ移った。変換中なら先に確定する
    void TextChanged(int start, int oldEnd, int newEnd);    // 欄が呼ぶ。start〜oldEnd が start〜newEnd になった
    void SelectionChanged();                                // 欄が呼ぶ
    void LayoutChanged();                                   // 欄が呼ぶ。範囲の画面の位置が変わった
    void CommitComposition();                               // 欄が呼ぶ。IME に変換中の文字を確定させる（変換中のアプリの書き込みの前）
}
```

- 文字と選択の知らせは、欄が `Changed` の道（§4.9「値の流れ」）で送る。アプリの書き込み・貼り付け・元に戻す・キーやポインタによる選択の移動が当たる。OS が `Replace`・`Compose`・`Selection` で変えた分は送らない。TSF も、文書の口のメソッドで変えた分には `OnTextChange` を呼ばない（Microsoft Learn の OnTextChange の説明）
- 位置の知らせは、フレームの後に、欄の矩形かスクロールの位置が変わったときに送る。`BoundsOf` が `TS_E_NOLAYOUT` を返したときも、レイアウトが済んだら送る（TSF が求める。Microsoft Learn の OnLayoutChange の説明）
- TSF では、OS は文書を読み書きする前にロックを求める（`RequestLock`、同期と非同期がある）。ロックの間に文書を変えるのは、OS が呼ぶ文書の口のメソッドだけである。アプリはロックの間に文書を変えず、知らせも送らない（Microsoft Learn の RequestLock の説明）。TSF の実装は、ロックの間に欄から来た知らせを溜め、ロックが終わってから送る。送っていない知らせがある間は、同期のロックを断り（`TS_E_SYNCHRONOUS`）、非同期のロックだけを受ける

**変換中の文字の描き方:** 欄は、変換中の文字を選択の位置に入れて文字の葉に書き、文節ごとに下線を付ける。線の形・太さ・色は、IME が表示の属性（`GUID_PROP_ATTRIBUTE` の `TF_DISPLAYATTRIBUTE`）で示すとおりにする。Google 日本語入力は、変換中の文節を太い実線、未変換の文字とほかの文節を点線で示した（スパイク #510）。Chromium も WPF も、IME の線の形（実線・点線・破線・波線）と太さのとおりに描く（Chromium の `ui/base/ime/win/tsf_text_store.cc` 1708〜1751 行目、86c7d7a6。WPF の `CompositionAdorner.cs` 159〜228 行目、bd4acbb1）。Chromium は、IME が示した文字の色と線の色も使う。比べた 3 つの UI フレームワークは下線 1 本だけで、文節を見分けない。下線は範囲のスタイル（§4.8 の `TextDecoration`）で描く。太い線は、ふつうの線の 2 倍の太さにする（Blink は 1 px と 2 px、`third_party/blink/renderer/core/paint/styleable_marker_painter.cc` 176〜188 行目、19cfb62b）。波線（`TF_LS_SQUIGGLE`）は、`DecorationStyle.Wavy` を足す行 R5 までは実線で描く。文節の下線は、両端を 1 論理画素ずつ縮める。変換中の文字の最初の文節の左端と最後の文節の右端も縮める（Blink と同じ。Blink のコメントは、これを害のない副作用と書く）。同じ形の文節が隣り合っても区切りが見えるためで、Google 日本語入力は未変換の文字とほかの文節を同じ点線で示した。Blink も両端を 1 px ずつ縮め（`styleable_marker_painter.cc` 163〜170 行目、19cfb62b）、WPF も文字の高さの 0.09 倍の隙間を空ける（`CompositionAdorner.cs` 178・421 行目、bd4acbb1）。縮めるのは変換中の文節の範囲だけで、公開の `TextDecoration` には足さない（Issue #518）。同じ見た目の文節が隣り合っても、範囲を 1 つにつながず、文節ごとに範囲を持つ。つなぐと、間の端が縮まない（PR #523 のレビュー）。文節の印は `DecorationLines` の使っていないビットに持たせ、範囲の大きさ（§4.8）を変えない。`bool` を足すと、見た目の範囲が 60 バイトから 64 バイトに、リンクが 144 バイトから 152 バイトになった（P02c の 1 つ目の PR）。文節の下線は、字形と重なる所も空けずに引く。範囲の装飾の下線は字形を避けるが（§4.8）、漢字の下端が下線に掛かると、太い下線が字の下で途切れた（P02c の 1 つ目の PR の画素のテスト）。Blink は文節の下線を行の下端に引くので、字形と重ならない（`styleable_marker_painter.cc` 195〜198 行目、19cfb62b）。キャレットは変換中の文字の中の、IME が示す位置に描く。

**最大の長さと元に戻す（Issue #518）:**

- 変換中の文字は `MaxLength` を超えてよく、確定のときに収まる分で切る。切ったら、IME の写しが古くならないよう、欄は `TextChanged` と `SelectionChanged` で知らせる（キャレットも切った位置へ動く）。Avalonia（`TextBox.cs` 1190〜1215 行目、12.1.4）・WPF（`TextStore.cs` 1944〜1955 行目、6e82b1f8）・Blink（`typing_command.cc` 437〜444 行目、e8b9ab62）も確定のときに切る。Flutter の Windows の既定は、変換中も打つたびに切る（`services/text_formatter.dart` 517〜531・578〜584 行目、3.47.8）
- 1 回の変換（始まりから確定まで）を、元に戻す 1 回分にまとめる。直前に打った文字とはまとめず、変換の途中の文字は履歴に入れない。取り消した変換は履歴に残さない。WPF は 1 回の変換の記録を 1 つにまとめ（`TextStore.cs` 4040〜4077 行目の `MergeCompositionUndoUnits`）、zed も変換の更新と確定を 1 つの記録にまとめる（`crates/editor/src/input.rs` 2858〜2946・2948〜3086 行目の `ime_transaction`、v1.25.3）。Flutter は変換中の値を履歴に入れない（`widgets/editable_text.dart` 5863〜5890 行目）

**フォーカスとアプリの書き込み:**

- 変換中にフォーカスが移ったら、変換中の文字を確定する。Avalonia と GPUI も確定する（GPUI は `CPS_COMPLETE`、同じ 683〜711 行目）。Flutter は取り消すので、打った文字が消える（`text_input_manager.cc` 126〜143 行目の `CPS_CANCEL`）。TSF では `ITfContextOwnerCompositionServices::TerminateComposition` で確定する。確定は呼び出しの中で終わり、`OnEndComposition` は戻る前に届く（スパイク #510）
- 変換中にアプリが文字のシグナルに書いたら、先に変換を確定してから、アプリの値を置く（§4.9「値の流れ」）。欄だけで確定すると、IME は変換を続けたままになるので、欄は `ITextInputPlatform.CommitComposition` で IME に確定させる。TSF では `TerminateComposition` に当たり、`EndComposition` は呼び出しが戻る前に欄へ届く（スパイク #510）
- 変換中に欄を押したときも、キャレットを動かす前に `CommitComposition` で確定させる。押すと選択が IME を通さずに動くので、変換を続けたままにすると、IME の写しと欄がずれる（P02c の 1 つ目の PR）

**候補の窓:** TSF の IME は、範囲の画面の位置を問い合わせる（`ITextStoreACP2::GetTextExt`）。欄は `BoundsOf` で、葉の行とグリフから求めた位置を返し、プラットフォームが画面の物理の画素に直す。レイアウトが済む前は `TS_E_NOLAYOUT` を返す。`OnLayoutChange` を送ると、TSF は位置を問い合わせ直し、候補の窓は欄についてくる（スパイク #510）。

**タッチキーボード:** 指かペンで欄を押してフォーカスが入ったら、`InputPane` の `TryShow`（`IInputPaneInterop::GetForWindow` で窓の分を取る、Windows 10 1607 から）で出し、相手を持たないノードへフォーカスが移ったら `TryHide` で隠す。マウスやキーでフォーカスが移ったときは出さない。Chromium は、TSF に任せる形を一度入れたが、出たり消えたりがそろわず、2020 年に外して自分で出す形にした（コミット 125cf9f247、"Cleanup TSF InputPanelPolicy changes"）。

フォーカスを入れた押下の種類は、木のフォーカスの管理が持つ（押下で指・ペン・マウスを覚え、キーで消す）。相手を結ぶとき（`Attach`）に、指かペンの押下なら `showKeyboard` を真にして渡す。ある欄から別の欄へフォーカスが移るときは、外して結び直すのではなく 1 回の `Attach` にする。タッチキーボードが欄の間で消えて出直さないためである。相手を持たないノードへ移ったとき（`Detach`）に隠す（P02c の 3 つ目の PR）。

**入力の種類:** `TextFieldOptions.InputKind`（ふつう・URL・メール・数字・電話番号）を、TSF の入力の種類として伝える。文書の属性 `GUID_PROP_INPUTSCOPE` を求められたら、`ITfInputScope` のオブジェクトを返す（`IS_URL`・`IS_EMAIL_SMTPEMAILADDRESS`・`IS_NUMBER`・`IS_TELEPHONE_FULLTELEPHONENUMBER`・`IS_PASSWORD`、ふつうは `IS_DEFAULT`）。Chromium も同じ形で渡す（`ui/base/ime/win/tsf_text_store.cc` 884〜950 行目、86c7d7a6。P02c の 3 つ目の PR）。伏せ字の欄はパスワードの種類にする。

**伏せ字と読み取り専用:** 伏せ字の欄は IME を使わない。打った文字を変換の窓や候補に出さないためである。読み取り専用の欄は、文書の口を読むだけ（`TS_SD_READONLY`）として渡す。

**再変換と周辺の文字:** 文書の口は欄の文字の全体を見せる。IME は確定した文字の再変換も、変換の精度のための周辺の文字も、自分で読む。

**変換中のキー:** TSF の下では、IME が使うキーはウィンドウに届かない。変換中は、F2 や F5 のように IME が変換に使わないキーも届かなかった。メッセージのループで `ITfKeystrokeMgr` を呼ばなくてよい（スパイク #510）。それでも、変換中のキーは欄の命令として配らない。IMM32 の道（縮退）では、IME が使ったキーは `VK_PROCESSKEY` で届くので配らない（§7）。Flutter も `VK_PROCESSKEY` を配らない（`keyboard_key_embedder_handler.cc` 177〜183 行目）。

**縮退:** TSF のスレッドの管理を作れないときは、変換を OS の既定の IME の窓に任せ、確定した文字を `WM_CHAR` で受ける（行 P02b の形、§4.9「IME の前」）。

**費用:**

- 変換していないフレームの割り当ては 0 のまま（§11.3）。変換中の文字の更新は、OS から受け取る新しい文字列の分だけ割り当てる
- `input` に、1,000 文字の欄での変換中の文字の更新 1 回と確定 1 回を足す（配送・レイアウト・描く段に分ける）。今ある `input`・`lists`・`rich-text` と、欄の 4 つの計測が遅くならないこと

**確かめ方:**

- Primitives（ヘッドレス、全 OS）: 変換の開始・更新・確定・取り消し、文節の下線と隙間、確定のときの `MaxLength` と元に戻すの 1 回分、変換中のキャレット、フォーカスが移ったときの確定、変換中のアプリの書き込み、変換中のキー、伏せ字と読み取り専用の欄、IME の有効と無効、欄から OS への知らせ（アプリの書き込み・貼り付け・元に戻す・選択の移動・位置の変化で送り、OS の書き換えでは送らない）
- Windows: 文書の口のメソッドを直接呼ぶ（文字を読む、選択を読む、確定した文字を入れる、ロックの順、`GetTextExt`）。ロックの間に来た知らせが、ロックの後に送られること。`TryShow` と `TryHide` が呼ばれること
- 実機（オーナー）: 実装の前のスパイク（#510）で、作業用のウィンドウに最小の文書の口を付け、Google 日本語入力で変換中の文字・文節の属性・候補の窓の位置・キーの届き方・確定と IME の無効を確かめた。Windows の既定の Microsoft IME は確かめていない。最後に、Todo の欄で、Microsoft IME と Google 日本語入力の両方で、変換・候補の窓の位置・確定した文字の再変換を確かめる。タッチの画面での確かめは行 Q8 に残す（オーナーの機械はデスクトップ）

### 4.8 リッチテキスト（D9 の Grill でオーナーが決定、Issue #417）

1 つのテキストの葉の中で、範囲ごとにスタイル・装飾・リンクを持ち、行の中に部品（インラインオブジェクト）を置く。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter の枠組みは `packages/flutter/lib/src/` から、Flutter の engine は `engine/src/flutter/` から、SkParagraph は Flutter の `DEPS` の `skia_revision`（8df24be6）の `modules/skparagraph/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。

実装は 2 つの行に分ける。T12 は範囲のスタイル・装飾・リンク・文字の単位の当たり判定で、行 P02 の前に入れる。IME の変換中の下線（§4.7 の `ImeAttributeRun`）を、同じ範囲の仕組みで描けるためである。T13 はインラインオブジェクトで、T12 の後に入れる。型は 2 つとも、ここで決める（§10.4 の「型・フックは最初から」）。文字の影は行 T14、波線は行 R5、範囲をまたぐ選択は行 P02b で入れる。

```csharp
// 範囲のスタイル（公開）。null の欄は外側を受け継ぐ: 外の範囲、無ければ葉の TextStyle と文字の色（§3.2）
public readonly record struct SpanStyle(
    FontRequest? Font = null,           // 書体・太さ・斜体・幅（§4.5）
    float? Size = null,                 // 論理画素
    TextLanguage? Language = null,
    float? LetterSpacing = null,        // 論理画素。字の送りに足す
    FontFeatures? Features = null,      // OpenType の機能（'liga' を切るなど）。利用者が 1 度作って使い回す
    Color? Color = null,
    Color? Background = null,
    TextDecoration? Decoration = null,
    TextShadow? Shadow = null);         // 描くのは行 T14

[Flags] public enum DecorationLines : byte { None = 0, Underline = 1, Overline = 2, LineThrough = 4 }
public enum DecorationStyle : byte { Solid, Double, Dotted, Dashed }   // 波線（Wavy）は、曲線を描く行 R5 で足す
public readonly record struct TextDecoration(
    DecorationLines Lines,
    DecorationStyle Style = DecorationStyle.Solid,
    Color? Color = null,                // null は範囲の文字の色
    float Thickness = 1);               // フォントの太さに掛ける倍率（Flutter の decorationThickness）
public readonly record struct TextShadow(Color Color, Vector2 Offset, float BlurRadius);
public enum PlaceholderAlignment : byte { Baseline, AboveBaseline, BelowBaseline, Top, Bottom, Middle }

// 書き手に足す（公開、NodeTextWriterExtensions の拡張メソッド。今の Write と同じく ref NodeTextWriter で受ける）
public static TextSpanScope Style(this ref NodeTextWriter writer, in SpanStyle style);
public static TextSpanScope Link(this ref NodeTextWriter writer, PointerHandler onClick,
    PointerHandler? onEnter = null, PointerHandler? onLeave = null, in SpanStyle hovered = default);
public static void Inline(this ref NodeTextWriter writer, Element child,
    PlaceholderAlignment alignment = PlaceholderAlignment.Baseline);   // 行 T13

// using で閉じる範囲。ref の欄で書き手を指す（NodeTextWriter は ref struct でないので指せる）
public ref struct TextSpanScope { public void Dispose(); }

// 葉の範囲（internal）。2 つ以上のスタイルか、リンクか、インラインオブジェクトを持つ葉だけが持つ
internal sealed class TextRanges
{
    LayoutRun[] Layout; int LayoutCount;   // (Start, Length, 書体・大きさ・言語・字間・機能)。シェーピングとキャッシュの鍵はこれだけ
    PaintRun[] Paint; int PaintCount;      // (Start, Length, 色・背景・装飾・影・リンクの番号)
    TextLink[] Links; int LinkCount;       // ハンドラ、ホバー中のスタイル
    Placeholder[] Inlines; int InlineCount;   // 行 T13: 子の番号、揃え方、測った大きさ
}
// TextLeaf に足す欄
internal TextRanges? Ranges;   // 範囲を持たない葉は null で、葉の大きさは 8 バイトだけ増える
```

```csharp
// 書き方の例
Text((ref NodeTextWriter w) =>
{
    w.Write("詳しくは ");
    using (w.Link(OpenHelp, hovered: Underlined))
    {
        w.Write("ヘルプ");
    }

    w.Write(" を読む。");
    using (w.Style(Bold)) { w.Write("太字"); }
});
```

- **書き方:** スコープは入れ子にでき、内側の範囲は外側の範囲の欄を受け継ぐ。Flutter の `ParagraphBuilder` の `pushStyle` と `pop`（`painting/text_span.dart` 286〜322 行目）と同じ考えである。書き手は、今の作業用のバッファ（§2.13）と同じく、作業用の `TextRanges` に、閉じた範囲を平らな並びとして書く。書き終えたら、文字と 2 つの並びを葉の物と比べ、文字かレイアウトの範囲が違えば layout の印を、描画の範囲だけが違えば描画の印（`ChangeKind.Color`）を付ける。同じなら何もしない。スタイルとハンドラは、利用者が 1 度作って使い回すもので、書き手は範囲ごとに割り当てない。閉じていないスコープが残ったまま書き手が終わったら、`InvalidOperationException` を投げる
  - Flutter と Avalonia は木（`TextSpan`、`Inline`）で書き、平らな（範囲, スタイル）の並びにしてエンジンに渡す（SkParagraph の `ParagraphCache.cpp` 104〜107 行目、Avalonia の `TextBlock.cs` 700〜718 行目）。GPUI は平らな `TextRun` の並びを直に渡す（`gpui/src/elements/text.rs` 391〜397 行目）
- **2 つの並び:** レイアウトの範囲（書体・大きさ・言語・字間・機能）と描画の範囲（色・背景・装飾・影・リンク）を分ける。シェーピングの単位と `ShapedTextCache` の無効化は、文字とレイアウトの範囲だけで決まる。色や装飾やリンクのホバーだけが変わっても、レイアウトもシェーピングもし直さない
  - Avalonia も、描画だけの違いではシェーピングの単位を分けない（`CanShapeTogether`、`Avalonia.Base/Media/TextFormatting/TextFormatterImpl.cs` 526〜529 行目）
  - GPUI は、色が変わるとシェーピングの単位を分け、キャッシュの鍵も変わる（`gpui/src/text_system.rs` 897〜923 行目、`gpui/src/text_system/line_layout.rs` 937〜952 行目）
  - Flutter は、色だけの変更（`RenderComparison.paint`）でも、文章を作り直して同じ幅でレイアウトし直す（`painting/text_painter.dart` 1342〜1348 行目）
  - XylemUI は V1a で、色を `TextStyle` から外し、色だけの変更でレイアウトを飛ばす形にした（`docs/design-decisions.md`）。範囲に広げても同じ考えである
- **シェーピング（§4.1）:** HarfBuzz の単位は、グラフェム・BiDi・スクリプト・フォントの代替の交わりに、レイアウトの範囲の境界を加えたものになる。単位ごとに、大きさ・言語・機能を HarfBuzz に渡す。字間は、シェーピングの後に、各クラスタの送りに足す。行の上下の大きさは、その行に載る範囲の大きさの最大に、葉の `LineHeight` の倍率を掛ける。今の `ShapingResult` の大きさと言語は文章で 1 つで、T12 で範囲ごとにする（`src/XylemUI.Text/LineBreak/ShapingResult.cs` の `Size` と `_language`、`FontFallback.Split` の言語）
- **描き方（§5.0）:** Flutter と同じ順で、背景、影（T14）、文字、装飾の順に描く（SkParagraph の `src/TextLine.cpp` 201〜233 行目）
  - 文字の色: 描画の範囲の境界で、グリフの並びを分ける。分けた並びが、それぞれの色を持つ（今の `DisplayList.DrawLine` は葉に 1 つの色を取る）
  - 背景: 範囲が載る行ごとに、その範囲のグリフの左端から右端、行の上から下までを塗る
  - 装飾の位置と太さ: フォントの値を、HarfBuzz の `hb_ot_metrics_get_position`（`UNDERLINE_OFFSET`・`UNDERLINE_SIZE`・`STRIKEOUT_OFFSET`・`STRIKEOUT_SIZE`・`X_HEIGHT`、HarfBuzz 14.5.1 の `hb-ot-metrics.h` 89〜109 行目）で読む。無いときは Flutter と同じく、太さは大きさの 1/14、下線の位置は太さ 1 つ分の下、取り消し線は x の高さの半分の上にする（SkParagraph の `src/Decorations.cpp` 139〜185 行目）。上線はアセンダの位置に引く。`TextDecoration.Thickness` は太さに掛ける。線は、その中心を位置に置く。OpenType は下線と取り消し線の位置を線の上端とするが、SkParagraph（`Decorations.cpp` 18 行目）も Avalonia（`TextDecoration.cs` 193・196・258〜261 行目）も、線の中心を置く。GPUI はフォントの位置を読まず、行の ascent と descent から決める（`gpui/src/text_system/line.rs` 550 行目）。T12 の実装で、2 つに合わせた
  - 線の形: 実線は、端の平らな線（`DrawLine`）で、太さのとおりに塗る。SkParagraph も、実線を太さのとおりの矩形として塗る（`Decorations.cpp` 11〜19 行目の `draw_line_as_rect`。線の中心を位置に置く）。`FillRect` は辺を画素に揃えるので（§6.1.1）、14 px の文字の 0.7 px の下線が 0 か 1 px になる（T12 の実装で分かった）。二重線は、Flutter と同じく、2 本目を 3 論理画素下に引く（`Decorations.cpp` 21・58〜69 行目）。点線と破線は今の `Stroke` の `Dash` で引き、間隔は Flutter と同じく、大きさを 14 で割った s に対して、点線が 1·s と 1.5·s、破線が 4·s と 2·s、端は平らにする（189〜204 行目）。波線は 2 次の曲線が要るので、曲線の命令を入れる行 R5 で、`DecorationStyle.Wavy` と一緒に足す。描けない値を先に出さない（Flutter は 2 次ベジェで描く、`Decorations.cpp` 215〜242 行目）
  - 字形との重なり: 下線と上線は、字形の輪郭と重なる所を空ける（取り消し線は空けない）。Avalonia と同じ形で、線の帯と輪郭の交わりを求め、交わりの両側を太さ 1 つ分ずつ広げ、残る線が em の 1/12 より短ければ捨てる（Avalonia の `Avalonia.Base/Media/TextDecoration.cs` 213〜252 行目。コメントは Chrome の計算と書く）。輪郭は HarfBuzz の `hb_font_draw_glyph` で読み、交わりは、字形・大きさ・帯の組ごとに覚えて、同じ組では求め直さない。覚え方は Skia と同じ形にする（Issue #423）。（フォント、字形）の輪郭を決まった大きさで 1 度読み、帯（上下を大きさで割った値）ごとの交わりの区間を、その輪郭に覚える。全体に上限を持ち、超えたら最も長く使っていない字形から捨てる。上限は 1,024 字形にした（T12）。1,920 × 1,080 の窓の 14 px の文字は約 7,400 文字（54 行 × 137 文字）で、この設計書の日本語を 7,400 文字ずつ（半分ずつ重ねて 99 か所）区切ると、異なる文字は 336〜561、中央値 470 だった。すべてに下線を引いた画面のほぼ 2 つ分である。輪郭は線分（16 バイト）の並びで、テストのフォントの「日」「本」「語」は 16〜90 の線分（約 0.3〜1.5 KB）だった。上限まで覚えても、この大きさの字形なら 1.5 MB 程度である。Skia の strike のキャッシュの既定の上限（`SK_DEFAULT_FONT_CACHE_LIMIT`、2 MB、`src/core/SkStrikeCache.h` 36 行目）と同じ桁である。Skia も、決まった大きさの輪郭の上で、帯の組ごとの区間を字形のキャッシュ（strike）に覚え、strike ごと LRU で捨てる（`src/core/SkTextBlob.cpp` 890〜926 行目、`src/core/SkGlyph.cpp` 567〜610 行目、`src/core/SkStrikeCache.cpp` 206・240〜242 行目、`.repos/skia` の fae1d2bd）。グリフのアトラスと同じ寿命にはしない。アトラスの鍵はサブピクセルの段・塗りの種類・色を含むので（`GlyphKey`）、同じ字形の交わりを何度も持つことになる。Flutter は空けない。SkParagraph の既定の `kThrough` のままで、Flutter の engine は空ける形（`kGaps`）に切り替えない（SkParagraph の `include/TextStyle.h` 304〜305 行目）
- **リンク（§7、§4.3）:** リンクを持つ葉は、葉の箱をヒット領域に書く（§7「ポインタの入力」）。その葉の上の Move と Down で、`WindowInput` は、位置から行を選び、`HitTestText` で文字の位置にし、その位置の描画の範囲のリンクを引く。Flutter も、押した位置に最も近いグリフのクラスタから範囲を引き（`rendering/paragraph.dart` 851〜870 行目）、GPUI も、位置から文字の番号を求めて範囲と比べる（`gpui/src/elements/text.rs` 1175〜1222 行目）
  - ホバー: ポインタごとに、ホバー中のリンク（葉と番号）を持つ。変わったら、前のリンクの `onLeave` と、次のリンクの `onEnter` を呼ぶ。ホバー中のリンクの範囲には、`hovered` の描画のスタイルを重ね、葉に描画の印を付ける（レイアウトはし直さない）。リンクの上のカーソルは手の形（`CursorKind.Hand`）で、葉や祖先のカーソルより先に選ぶ。Flutter も、`recognizer` を持つ範囲のカーソルの既定を手の形にする（`painting/text_span.dart` 193〜211 行目）
  - Click: 左ボタンの Down と Up が同じリンクの上なら、Up の後に `onClick` を呼ぶ（GPUI の `InteractiveText.on_click` と同じ、`text.rs` 1056〜1071 行目）。タッチは、タップ（閾値 18 を超えない、§7「タッチとペン」）がリンクの上なら Click にする。ハンドラの `PointerEvent` の `Target` と `CurrentTarget` は葉である。リンクの `onClick` が呼ばれたら、葉と祖先の Click のハンドラには配らない
  - フォーカス: リンクの範囲は Tab の順に入れず、キーボードのフォーカスを持たない（Issue #423）。Flutter の `recognizer` もポインタの入力だけを受け（`painting/text_span.dart` 114〜122 行目）、GPUI の `InteractiveText` もマウスだけである（`crates/gpui/src/elements/text.rs` 1014〜1040 行目）。キーボードで押すリンクは、T13 のインラインオブジェクトに、フォーカスできるボタンを置いて作る。Avalonia も、文の中のリンクを持たず、`InlineUIContainer` に `HyperlinkButton`（`Button` を継ぎ、`Focusable` が true、`Avalonia.Controls/Button.cs` 109 行目）を置く形である。スクリーンリーダーからは、P02g の a11y の木のリンクの節の Click の操作（UIA の Invoke）で押せる
  - a11y: 行 P02g の a11y の木で、テキストのノードは、リンクの範囲を自分の節の子の節として出す。役は Hyperlink、名前は範囲の文字、Click の操作で `onClick` を呼ぶ。UiNode ごとに 1 つの節の形（§4.4.1）のまま、範囲ごとの子の節を足せる（UIA は AccessKit が出す、§4.4.1「P02g で入れる形」）。範囲の矩形は、範囲の背景を描く時と同じ行ごとの切れ目を足し上げた 1 つの矩形にする（行をまたぐ範囲は、またいだ行を囲む）。Click は入力と同じ形（`CallLink`）で `onClick` を呼ぶ。名前をたたむ役（ボタンなど）の中の文字のリンクは節にしない（その役の Click と重なる）（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。Flutter も、`TapGestureRecognizer` を持つ範囲ごとに、`isLink` の意味のノードを作る（`rendering/paragraph.dart` 1362〜1450 行目）
- **文字の単位の当たり判定（§4.3）:** `HitTestText` と `CaretGeometry` を、T12 で葉の `LineBreakCache` の確定した結果の上に入れる。リンクの当たり判定と、P02b の選択とキャレットが同じ物を使う
- **インラインオブジェクト（T13）:** 部品は、テキストのノードの子にする。書き手の `Inline` は、子を指す空き（U+FFFC の 1 文字）を書く。layout は、子を幅だけの制約（行の幅）で測り、その大きさの空きを、改行で分けられない 1 つの塊としてシェーピングの結果に入れる。揃え方は Flutter と同じ 6 つで、`Baseline` のときだけ子の最初のベースラインを使う（`rendering/paragraph.dart` 146〜204 行目、`engine/src/flutter/lib/ui/text.dart` 2816〜2853 行目）。子は、空きの矩形に置く。当たり判定・フォーカス・a11y は、ふつうの子のノードとして動く。Avalonia の `InlineUIContainer` も、子を `TextBlock` の見た目の子として、空きの位置に置く（`Avalonia.Controls/TextBlock.cs` 878〜911 行目）。GPUI はインラインオブジェクトを持たず、zed の Markdown は画像を文章の外に重ねる（`crates/markdown/src/markdown.rs` 4829〜4831 行目）。今のテキストの葉は子を持たないので、テキストのノードが子を持てるようにすることも T13 で入れる
- **インラインオブジェクトの決まり（T13 の Grill、Issue #431）:**
  - 子の持ち方: 子は書き手の外（部品の本体）で作り、その部品のスコープが持つ。書き手は子を指すだけで、書き直しのたびに子を作り直さない。書いたときにテキストのノードの子にし、書かなくなったらテキストのノードから外す（消さない。消すのは子を持つスコープ）。同じ要素を 1 回の書き込みで 2 回書くこと、ほかの親を持つ要素を書くことは、`InvalidOperationException` を投げる。Avalonia も、`InlineUIContainer.Child` を持ち続け、子が替わったときだけ付け替える（`src/Avalonia.Controls/Documents/InlineUIContainer.cs` 84〜104 行目）。Flutter は書き手の中で子を作り、位置で突き合わせる（`widgets/widget_span.dart` 96〜143 行目、`widgets/framework.dart` 4161〜4214 行目）が、XylemUI には突き合わせの仕組みが無い
  - 最小と最大の内容の幅: 子の min-content と max-content を、それぞれ改行で分けない 1 つの塊の幅として入れる。Flutter も、子の最小と最大の固有幅を、空きの幅にして測る（`rendering/paragraph.dart` 787〜815 行目、SkParagraph の `src/TextWrapper.cpp` 154〜163 行目）。Avalonia は固有幅を持たない
  - 測り直しとキャッシュ: 子の layout の変化は、ふつうの子と同じく、親のテキストのノードに印を伝える。葉は layout のたびに子を測り（子は自分のキャッシュで返る）、空きの大きさの並びが前と同じなら、整形の結果も行の分け方のキャッシュも使い回す。違えば、整形の結果の空きの幅だけを付け替え（HarfBuzz を通し直さない）、前の大きさで分けた行のキャッシュを捨てる。幅によって大きさの変わる子（折り返す文字など）は、min-content・max-content・決まった幅で測るたびに大きさが変わるので、そのたびに行のキャッシュを捨てる。大きさの決まった子（アイコン、ボタン）は、どの幅でも同じ大きさなので、キャッシュが残る。Flutter も、layout のたびに子を全部測り、大きさの並びが同じなら整形し直さない（`painting/text_painter.dart` 1064〜1080 行目）。Avalonia は、子の大きさが変わると整形の結果を残して行を組み直す（`src/Avalonia.Controls/TextBlock.cs` 764〜769 行目、844〜849 行目）
  - 見た目: 周りの範囲の背景は空きの矩形にも描き、装飾（下線・上線・取り消し線）は空きの上で切る。CSS の inline-block と同じである。Flutter は両方を描き（SkParagraph の `src/TextLine.cpp` 227〜274 行目）、Avalonia はどちらも描かない（`src/Avalonia.Controls/Documents/InlineRun.cs` の `EmbeddedControlRun.Draw` は何もしない）
  - 改行: 前後の文字によらず、空きの前と後で改行できる。行より広い空きは、その行に 1 つだけ置いてはみ出させる。SkParagraph も前後で改行でき（`src/ParagraphImpl.cpp` 546〜547 行目）、行より広い空きを 1 つで置く（`src/TextWrapper.cpp` 74〜91 行目）
  - ベースライン: `Baseline` の揃えは子の最初のベースラインを使う。子がベースラインを持たなければ、子の下端をベースラインに置く（`AboveBaseline` と同じ）。Flutter と同じである（`engine/src/flutter/lib/ui/text.dart` 3500〜3505 行目）。行の高さは、空きの上下の端を含むように広がる（SkParagraph の `src/Run.cpp` 236〜290 行目）
  - 描く順と当たり判定: 子は文字の後に描き、ふつうの子として、文字より先に当たり判定をする。Flutter も文字の後に子を描く（`rendering/paragraph.dart` 1030〜1075 行目）
  - キャレットと選択: 空きは 1 つのクラスタで、キャレットと `HitTestText` は 1 文字として数える。範囲をまたぐ選択（行 P02b2、§4.10）は空きを選ばず、子が選べるなら子が選ぶ（Flutter の `rendering/paragraph.dart` 447〜474 行目）
  - リンク: リンクのスコープの中に置いた子は、リンクのホバーと Click を受けない。子の当たり判定が先に当たる。Flutter でも、認識器（`recognizer`）は `TextSpan` の欄で、その文字に当たった入力だけを受け（`painting/text_span.dart` 114〜122 行目）、`WidgetSpan` が継ぐ `PlaceholderSpan` は認識器を持たない（`painting/placeholder_span.dart` 39 行目、`widgets/widget_span.dart` 71 行目）
  - 実装（T13、Issue #437）: 空きは長さ 1 のフォントの run で、HarfBuzz を通さず、グリフ番号 `LaidGlyph.Placeholder`（`uint.MaxValue`。OpenType のグリフ番号は 16 ビットに収まる）の 1 つのグリフになる。空きの幅はそのグリフの送りに持ち、`ShapingResult` に欄を足さない。範囲を持たない葉の大きさは、T12 のままである。空きの run のフォントは、その範囲で空白が取るフォントで、行の高さに周りの文字と同じ値を入れる。SkParagraph の空きの run も、そのスタイルのフォントを持つ（`src/OneLineShaper.cpp` 563〜642 行目）。改行の機会は、UAX #14 の LB20（U+FFFC は CB で、前と後で改行できる）がそのまま与える。子を持つテキストのノードは、子を持たない葉と同じく葉として測り、確定のときに子を空きに置く。測った空きの箱（`InlineBox`：余白を含む大きさとベースライン）は `TextRanges` に持つ。min-content と max-content の幅で葉を測るときは、子も同じ幅で測るので、空きのグリフの送りがそのまま子の内容の幅になる。空きごとに内容の幅を差し替える計算は、届く場面が無かった（ミュータントで確かめた）ので持たない。行の端を整形し直す範囲には空きが入らない。空きの後の文字は自分の run の先頭で、HarfBuzz はそこに「切ると危ない」の印を付けないので、Pass2 は空きかその後に安全な位置を見つける。テキストのノードが消えるときは、その前に子を外す。スコープの片付けは新しい順なので、ノードを消す片付けより先に走る。描画では、範囲を持つ葉の道だけが空きのグリフを飛ばす。範囲を持たない葉が通る表示リストの `DrawLine` は変わらない
- **費用:** 範囲を持たない葉は、`Ranges` の 8 バイトだけ大きくなり、ほかは今のままである。範囲を持つ葉の `TextRanges` の大きさは $H + s_L L + s_P P + s_K K + s_I I$ バイト（$L$・$P$・$K$・$I$ はレイアウトの範囲・描画の範囲・リンク・インラインオブジェクトの配列の長さで、2 から始まり、足りないときに 2 倍にする）。T13 で `Unsafe.SizeOf` を読むと、$H = 160$（オブジェクト 88 と配列の頭 24 が 3 つ。T12 では 64 と 3 つで 136）、$s_L = 80$（`LayoutRun`）、$s_P = 60$（`PaintRun`）、$s_K = 144$（`TextLink`。ホバー中のスタイルの `SpanStyle` だけで 120）、$s_I = 36$（`InlineObject` の 24 と `InlineBox` の 12）だった。`InlineObject` は 16 バイトのノードのハンドルを先に置き、位置と揃え方をその後の 8 バイトに収める。位置を先に置くと 32 バイトだった。リンクの無い葉はリンクの配列が空で、その頭の 24 バイトも無い。インラインオブジェクトの無い葉も、その 2 つの配列が空で、頭の 48 バイトが無い。テストは、この式と割り当てたバイト数を比べる（`Ranges_Memory_IsTheFormula`）。割り当て 0 は、範囲を持つ葉の作り直し（内容が同じとき）、色だけの変更、リンクのホバーの変化と Click の配送、インラインオブジェクトを持つ葉の作り直しと、子の大きさが変わらない layout である
- **確かめ方:**
  - Text: 範囲ごとの大きさと言語でシェーピングすること、字間、行の高さ、描画の範囲だけの違いでシェーピングの単位が分かれないこと
  - Core: 書き手の入れ子と受け継ぎ、閉じないスコープで投げること、描画の範囲だけの変更でレイアウトしないこと、リンクのホバー・カーソル・Click（マウスとタッチ）、リンクの Click が葉の Click に配られないこと、`HitTestText`
  - 画素（WARP）: 範囲の色、背景、下線・上線・取り消し線と 4 つの線の形、字形との重なりの空き、CPU で組んだ参照の画像と比べる（§12.1）

### 4.9 文字の入力と TextField（P02b の Grill でオーナーが決定、Issue #481）

1 行と複数行の文字の欄 `Primitive.TextField` を、打ち込み・キャレット・選択・クリップボード・元に戻すとともに入れる。実装は行 P02b で行う。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter の枠組みは `packages/flutter/lib/src/` から、Flutter の Windows の engine は `engine/src/flutter/shell/platform/windows/` から、Avalonia の部品は `src/Avalonia.Controls/` から、zed の Windows は `crates/gpui_windows/src/` から引く。

**範囲:** P02b は欄だけを入れる。静的な文字の、範囲をまたぐ選択（Flutter の `SelectionArea`）は、行 P02b2 で P02b の後に入れる（§4.10）。Flutter の欄の選択は欄の `TextEditingValue` に持ち、`editable_text.dart` は `SelectionContainer` を参照しない。Avalonia の `SelectableTextBlock` は自分の中だけを選ぶ（`SelectableTextBlock.cs` 20〜22 行目）。どちらでも、静的な文字の選択と欄の編集は互いに依らない。IME の組み立て（§4.7）は行 P02c で足す。

```csharp
// XylemUI.Primitives（§2.6 の一覧）
public static Element TextField(Signal<string> text, TextFieldOptions? options = null);

public sealed record TextFieldOptions
{
    public bool Multiline { get; init; }                     // false: 1 行。true: 折り返し、縦にスクロール
    public Signal<TextSelection>? Selection { get; init; }   // null なら欄が自分で持つ
    public Action<string>? OnSubmit { get; init; }           // 1 行の欄の Enter
    public string? Placeholder { get; init; }                // 文字が空のとき
    public bool ReadOnly { get; init; }                      // 選んでコピーはできる
    public bool Password { get; init; }                      // 伏せ字
    public int? MaxLength { get; init; }                     // 書記素の数
    public Color? CaretColor { get; init; }                  // 既定は文字の色
    public Color? SelectionBackground { get; init; }         // 既定は OS の選択色
    public Color? SelectionForeground { get; init; }         // 既定は OS の選択した文字の色
    public TextInputKind InputKind { get; init; }            // P02c。タッチキーボードの配列（§4.7）。伏せ字はパスワード
    public Func<Element>? ContextMenu { get; init; }         // P02d、KM2c。右クリックのメニュー（下の「右クリックのメニュー」）
}

// XylemUI（Core）
public readonly record struct TextSelection(int Anchor, int Caret)   // UTF-16 コード単位。Anchor は選び始め
{
    public int Start { get; }
    public int End { get; }
    public int Length { get; }
    public bool IsCollapsed { get; }
    public static TextSelection Collapsed(int offset);
}

public readonly struct TextInputEvent   // §7 の統一イベント
{
    public Element Target { get; }           // フォーカスしたノード
    public Element CurrentTarget { get; }
    public string Text { get; }          // 1 つ以上のコードポイント。制御文字は含まない
    public TimeSpan Timestamp { get; }
    public void StopPropagation();
}

public delegate void TextInputHandler(in TextInputEvent e);

// ElementExtensions（§2.6 の一覧）
public static Element OnTextInput(this Element element, EventPhase phase, TextInputHandler handler);
public static Element KeepsFocusOnPress(this Element element, bool keeps = true);   // 押してもフォーカスを移さない
```

**値の流れ:** 文字は双方向のシグナルである。欄の中の編集はシグナルに書き、アプリがシグナルに書くと、欄はキャレットを末尾に移して元に戻す履歴を消す。Avalonia も、バインディングなど外からの書き換えで履歴を消す（`TextBox.cs` 652〜679 行目）。選択は、アプリが `Selection` を渡せばそのシグナルに、渡さなければ欄の中に持つ。Flutter は文字と選択を `TextEditingController` 1 つに持ち、アプリが渡さなければ欄が作る（`material/text_field.dart` 1151〜1152・1353〜1360 行目）。Avalonia は `Text` を双方向にし、`CaretIndex`・`SelectionStart`・`SelectionEnd` を別のプロパティに持つ（`TextBox.cs` 84〜86・159〜163 行目）。XylemUI は、シグナルを 2 つに分ける Avalonia の形にする。文字だけを結ぶアプリは選択を気にしなくてよい。

**Windows の文字の入力:**

- **翻訳の前に配る:** メッセージのループは、`WM_KEYDOWN` と `WM_SYSKEYDOWN` を `TranslateMessage` の前にウィンドウへ配り、キーが止められたら `TranslateMessage` も `DispatchMessage` も呼ばない。止めたキーからは `WM_CHAR` が生まれない。GPUI と同じ形である（`platform.rs` 501〜515・604〜610 行目、`events.rs` 417〜443 行目）。Avalonia は配った後に `_ignoreWmChar = e.Handled` とし、キーの Up で戻す（`WindowImpl.AppWndProc.cs` 251〜259・964〜979 行目）。この形は印の状態を持ち、`WM_SYSKEYDOWN` では立てない。Flutter はキーの Down を次の `WM_CHAR` まで持ち、2 つを 1 つのイベントで送り、止められなかったときだけ文字を送る（`keyboard_manager.cc` 182〜218・368〜385 行目）
- **`TextInputEvent`:** `WM_CHAR` を文字にする。サロゲートペアの前半は持っておき、後半と合わせて 1 つの文字列にする。0x20 未満と 0x7F は落とす。Tab（0x09）も落ちるので、複数行の欄でも Tab は文字にせず、フォーカスの移動（§7.1）に使う。GPUI もペアをつなぎ、制御文字を落とす（`events.rs` 1375〜1404 行目）。Avalonia は 1 つの `WM_CHAR` を 1 文字の文字列にするので、絵文字は 2 つのイベントで届く（`WindowImpl.AppWndProc.cs` 261〜276 行目）。`WM_SYSCHAR` は文字にしない（Flutter も、`keyboard_manager.cc` 377〜382 行目）。経路は `KeyEvent` と同じで、フォーカスしたノードへ、capture を根から、bubble を根へ配る（§7「配る経路」）
- **AltGr:** Windows は AltGr を左の Ctrl と右の Alt で送る（§7）。プラットフォームは、`KeyChar` を読む `ToUnicodeEx` を、Ctrl・Alt・Win を外したキーボードの状態でもう 1 回呼び、結果が違うかデッドキーなら `KeyEvent.PrefersCharacter` を立てる。`ToUnicodeEx` は、呼ぶとキーボードのデッドキーの状態を進めるので、2 回とも `wFlags` の bit 2（「キーボードの状態を変えない」、Windows 10 1607 以降、文書）で呼ぶ。1 回目は §7 の `KeyChar` の読み取りのとおり、すでにこの印で呼んでいる。印が無いと、2 回目の呼び出しがデッドキー（US-International の `'` の後の `a` など）の組み立てを壊す。GPUI と同じ比べ方で、GPUI も 2 回とも `0x4` を渡す（`events.rs` 1613〜1630・1641〜1688 行目）。GPUI は、その印があり、フォーカスした受け手が文字を受けるなら、キーの割り当てを飛ばす（`gpui/src/window.rs` 5988〜6007 行目）。TextField は、印のあるキーを命令にしない。命令は修飾キーの完全な一致で比べるので、AltGr の Ctrl+Alt+A は Ctrl+A にならない。Flutter は、左の Ctrl のすぐ後の右の Alt を見て、右の Alt を離したときに偽の Ctrl の Up を作る（`keyboard_manager.cc` 256〜279 行目）。XylemUI は作らない（K1 の決定のまま）
- **IME の前:** P02c からは §4.7 の TSF に替わり、この形は TSF のスレッドの管理を作れないときの縮退として残る。XylemUI は P02c まで `WM_IME_*` を扱わず、`DefWindowProc` に渡す。`WM_IME_COMPOSITION` の文書は、`DefWindowProc` がそれを既定の IME ウィンドウに渡すと書く。日本語は、ウィンドウの隅に浮かぶ既定の IME ウィンドウで組み立てる。`WM_IME_CHAR` の文書は、このメッセージを「IME が変換の結果の文字を得たときに」送り、「Unicode のウィンドウでは `WM_CHAR` と同じ」と書く。`DefWindowProc` に渡すと `WM_CHAR` に直すと書いているのは、Unicode でないウィンドウについてだけである。確定した文字が `WM_CHAR` で届くかは、P02b の実装の最初に実機で確かめる。届くなら、そのまま `TextInputEvent` にする。届かなければ、`WM_IME_CHAR` を `WM_CHAR` と同じに文字にし、`DefWindowProc` には渡さない（渡すと、後から `WM_CHAR` でも届いて二重になりうる）。どちらでも、Todo の欄は P02b に残す（PR #482 のレビューへの対応で、オーナーが決めた）

**キャレット:**

- **点滅:** 間隔は Windows の `GetCaretBlinkTime`（既定 530 ms）で、`INFINITE` なら点滅しない。Windows の設定を変えると `WM_SETTINGCHANGE` で読み直す。比べた 3 つは決まった 500 ms で、OS の設定を読まない（Flutter の `_kCursorBlinkHalfPeriod`、`editable_text.dart` 109 行目。Avalonia の `CaretBlinkInterval`、`TextBox.cs` 121〜122 行目。zed の `CURSOR_BLINK_INTERVAL`、`editor/src/editor.rs` 301 行目）。Windows の「テキストカーソル」の設定はアクセシビリティの設定で、XylemUI は「動きを減らす」設定（§2.14）と同じく、OS のアクセシビリティの設定に従う
- **いつ点滅するか:** フォーカスがあり、ウィンドウがアクティブで、選択が閉じているときだけ。打ち込みとキャレットの移動で、見えた状態からやり直す。Flutter も、フォーカスがあり選択が閉じているときだけ点滅させ（`editable_text.dart` 4817〜4822 行目）、3 つとも打ち込みと移動でやり直す
- **動かし方:** `TimeProvider` のタイマーで、切り替えのたびにノードを描き直させ、フレームを 1 つ頼む。アニメーションの一覧（§2.14）は使わない。一覧は空でない間、毎回の垂直同期でフレームを予約するためである。Flutter も、デスクトップでは `Timer.periodic` で切り替える（`editable_text.dart` 4864〜4866・4891〜4894 行目）
- **幅:** Windows の `SPI_GETCARETWIDTH`（既定 1）を論理画素として使い、描くときに物理の画素にそろえる。Flutter の既定は 2.0（`editable_text.dart` 880 行目）、zed の縦棒は 2 px（`editor/src/element.rs` 11017〜11020 行目）、Avalonia は既定の太さのペンの線（`TextPresenter.cs` 477 行目）である。違う理由は点滅と同じで、「テキストカーソルの太さ」はアクセシビリティの設定である
- **ヘッドレス:** `HeadlessApp` の既定では点滅させず、キャレットをいつも描く（§12.2 の `PumpAndSettle` はタイマーを待ち、終わりの検査は残ったタイマーで失敗するため）。`HeadlessOptions.CaretBlink = true` で、仮想の時計の上で点滅を確かめられる。幅と選択の色も、`HeadlessOptions` の決まった値を使う

**キーの命令（Windows）:** Flutter の Windows の一覧（`widgets/default_text_editing_shortcuts.dart` 172〜343・779〜826 行目）を元にし、Avalonia にある Ctrl+Y のやり直しを足す（Flutter は Ctrl+Y を割り当てない）。

| キー | 動き |
| --- | --- |
| ←・→ | 1 書記素。選択があれば、その端へ閉じる |
| Ctrl+←・Ctrl+→ | 1 単語 |
| Home・End | 表示の行の端 |
| Ctrl+Home・Ctrl+End | 文書の端 |
| ↑・↓・PageUp・PageDown | 複数行の欄で、表示の行・1 画面分。1 行の欄では止めない |
| 上のキー + Shift | 選択を広げる |
| Backspace・Delete | 1 書記素を消す。選択があれば選択を消す |
| Ctrl+Backspace・Ctrl+Delete | 単語の境界まで消す |
| Ctrl+A | すべて選ぶ |
| Ctrl+C・Ctrl+Insert | コピー |
| Ctrl+X・Shift+Delete | 切り取り |
| Ctrl+V・Shift+Insert | 貼り付け |
| Ctrl+Z | 元に戻す |
| Ctrl+Y・Ctrl+Shift+Z | やり直す |
| Enter | 1 行の欄: `OnSubmit` があれば今の文字で呼んで止める。無ければ止めない。Shift+Enter は止めない。複数行の欄: Enter と Shift+Enter で改行を入れる（Avalonia の `TextBox.cs` 1700 行目は修飾キーを見ず、zed は `default-windows.json` 131〜132 行目）。Ctrl+Enter は止めない（zed でも場所ごとに違う。133 行目は下に行を足し、381 行目は送信） |

- 命令にしたキーは止める（§7 の `StopPropagation`）。命令にしないキーは止めないので、Tab のフォーカスの移動（§7.1）とスクロールのキー（§7 の既定の動作）は欄の外へ届く
- Enter で、フォーカスは欄に残す。Flutter の 1 行の欄は `onSubmitted` を呼んでフォーカスを手放す（`editable_text.dart` 3738〜3763 行目）が、Avalonia は `AcceptsReturn` でなければ Enter を扱わずに親へ送り、zed の 1 行の編集は `menu::Confirm` へ渡す（`assets/keymaps/default-windows.json` 18 行目）。Todo で続けて項目を足すには、フォーカスが残るほうがよい
- **単語の境界:** UAX #29 の単語の規則を `XylemUI.Text` に足し、`tools/UnicodeTableGen` で表を作る。Flutter は UAX #29 の境界を使う（`painting/text_painter.dart` 164〜186 行目）。Avalonia は文字を空白・英数字・その他の 3 つに分けて歩き、サロゲートを扱わない（`Utils/StringUtils.cs` 237〜250 行目）。単語の移動は、Flutter と同じく、空白と句読点で終わる境界を飛ばす。辞書を持たないので、漢字とひらがなは 1 字ずつ分かれ、続いたカタカナは 1 語になる

**ポインタ:** 回数は `PointerEvent.ClickCount`（OS のダブルクリックの時間と範囲、§7）で数える。Flutter の Windows の動きにする（`widgets/text_selection.dart` 3055〜3071 行目）。

- 1 回でキャレットを置く。Shift+クリックは選択を広げる
- 2 回で単語を選ぶ。3 回で、1 行の欄は全体、複数行の欄は段落を選ぶ。Avalonia は 3 回で全体を選び（`TextBox.cs` 1887〜1890 行目）、zed は行を選んで 4 回目で全体を選ぶ（`editor/src/selection.rs` 1220〜1278 行目）
- ドラッグは選択を広げ、2 回か 3 回の後は単語か段落の単位で広げる。押したときの暗黙のキャプチャ（§7）で、欄の外へ出ても選択は動き続け、欄はキャレットが見えるようにスクロールする
- 左ボタンの Down は、欄が受けて止める。欄を中に持つ D&D のドラッグ元は、その押下からはドラッグを始めない（§7「ドラッグ＆ドロップ」の「押下を使う部品との取り合い」、行 DD1）

**スクロール:** 1 行の欄は横に、複数行の欄は縦にスクロールし、キャレットが見えるいちばん近い位置へ動かす。Flutter と同じ形である（`editable_text.dart` 4053〜4069 行目）。スクロールの仕組みは §3.4 のものを使う。

**選択の描き方とフォーカス:**

- 選択は行ごとの矩形で、文字の後ろに塗る。欄は、フォーカスがある間、選択した範囲を自分の文字の葉に置き、描く段が矩形と文字の色を描く（§4.10「描き方」、P02b2 の Grill）。P02b の実装は、選択を範囲のスタイル（§4.8 の `SpanStyle`）で書き直していたが、選択が変わるたびに葉を書き直し、ドラッグの描く段が点滅だけのフレームより長かった（`docs/benchmarks/p02b-text-field.md`）。既定の色は背景が `COLOR_HIGHLIGHT`、選択した文字が `COLOR_HIGHLIGHTTEXT`（`GetSysColor`、`WM_SYSCOLORCHANGE` で読み直す）。Avalonia も矩形を先に塗ってから文字を描き（`TextPresenter.cs` 423〜449 行目）、選択した文字の色を `SelectionForegroundBrush` で変えられる（同じファイルの 593〜601 行目）。Windows の選択色は濃いので、文字の色を変えないと読みにくい
- 選択が空でない間は、キャレットを描かない（Avalonia、`TextPresenter.cs` 450〜453 行目）
- フォーカスを失っても選択は消さず、フォーカスの無い間は選択もキャレットも描かない。Flutter はフォーカスの変化で選択に触れない（`editable_text.dart` 4939〜4961 行目）。Avalonia は既定で選択を消す（`ClearSelectionOnLostFocus`、`TextBox.cs` 66〜67・1153〜1166 行目）
- 1 行の欄は、フォーカスを得ると全体を選ぶ。複数行の欄は選択を変えない。Flutter のデスクトップと同じである（`selectAllOnFocus`、`editable_text.dart` 1824〜1832・2115〜2125・4963〜4983 行目）。クリックで得たときは、その後のクリックの処理がキャレットを置き直す
- **押してもフォーカスを移さない印:** `.KeepsFocusOnPress()` を付けたノードとその子孫を押すと、§7「押したときのフォーカス」はフォーカスを動かさない。押した所から祖先へたどり、各ノードでこの印を、フォーカスできるかより先に見る。フォーカスできるノードより先にこの印のノードに着けば（そのノード自身がフォーカスできても）動かさず、印の中のフォーカスできる子孫を押したときは、その子孫がフォーカスを取る。zed のボタンは、マウスの Down で `prevent_default` を呼び（`ui/src/components/button/button_like.rs` 877〜885 行目）、祖先へのフォーカスの移動を止める（`gpui/src/elements/div.rs` 2771〜2786 行目）。Avalonia は `Focusable=false` のときだけ、ボタンがフォーカスを取らない。Flutter のボタンは押してもフォーカスを取らないが、デスクトップの欄は外を押されるとフォーカスを手放す（`editable_text.dart` 6898〜6904 行目）。`Primitive.Button` の既定では付けない。Windows では、押したボタンがフォーカスを取るのがふつうの動きだからである

**クリップボード:** §6.0 の `IClipboardBackend` は同期で、プレーンテキストだけを扱う。

```csharp
public interface IClipboardBackend
{
    string? GetText();          // 文字が無い、または開けなければ null
    bool SetText(string text);  // 開けなければ false
    bool HasText();             // P02d。文字があるか（右クリックのメニューの「貼り付け」）
}
```

- Windows は `OpenClipboard` を 1 回だけ呼び、`CF_UNICODETEXT` を読み書きする。開けなければ、やり直さずに失敗を返し、欄は何もしない。GPUI と同じ形である（`clipboard.rs` 346〜355 行目）。Avalonia は 100 ms おきに 10 回やり直してから例外を投げる（`ClipboardImpl.cs` 16〜39 行目）が、待ちながらやり直すと UI スレッドが止まる。Flutter と Avalonia の API は非同期だが、Windows のクリップボードは同期で開くので、非同期の形は要らない
- 1 行の欄への貼り付けは、最初の改行より前だけを残す。Avalonia と同じ形である（`TextBox.cs` 1257〜1279 行目）。Flutter は `\n` を取り除くだけなので（`editable_text.dart` 967〜972 行目、`services/text_formatter.dart` 425 行目）、2 行が間に何も挟まずにつながる
- `HeadlessApp` は、メモリに持つクリップボードを使う（§12.4）
- `HasText` は、Windows では `IsClipboardFormatAvailable(CF_UNICODETEXT)` で確かめる（P02d。下の「右クリックのメニュー」）。Microsoft の文書も、メニューを開くときにこの関数で「貼り付け」を使えるかを決める、と書く（`IsClipboardFormatAvailable` の Remarks）

**右クリックのメニュー（P02d の Grill の Q7、Issue #547。KM2c の Grill で形を変えた、Issue #818）:** 欄は `TextFieldOptions.ContextMenu` があるとき、§13.1 の `ContextMenu` の形でメニューを開く。関数は、開くたびに呼ばれ、動作を指す `MenuItem`（§7「メニューの項目が動作を指す形」）を並べたメニューの見た目を返す。項目は `text::Cut`・`text::Copy`・`text::Paste`・`text::SelectAll` を指し、欄が、その動作を今受けられるかを答える。見た目は部品の外で付け（§13.1）、Todo のサンプルで付ける。null ならメニューを出さない。テーマの既定の見た目は、Theme.Fluent の行（§13.2）で付ける。

- **KM2c より前の形:** 関数は、開くたびに作る `TextMenuCommands`（4 つの `MenuCommand`。`Enabled` と `Run()`）を受け取っていた。欄の動作のハンドラが同じ条件を答えるようになると、条件が 2 か所になるので、`MenuCommand`・`TextMenuCommands`・`SelectionMenuCommands` を消した
- **項目:** 4 つを常に出し、使えない項目は使えない状態にする（動作を指す `MenuItem` は、受けられない動作の項目を使えない状態にする）。Avalonia も、使えない項目を灰色で出す（`Avalonia.Themes.Fluent/Controls/TextBox.xaml` 24〜33 行目）。Flutter は使えない項目を出さない（`widgets/editable_text.dart` 2147〜2178 行目）
- **使える条件:** Flutter と同じ（`widgets/editable_text.dart` 2649〜2697 行目）。欄の動作のハンドラが答える（§7「メニューの項目が動作を指す形」の「部品の動作」）
  - 切り取り: 読み取り専用でも伏せ字でもなく、選択が空でない
  - コピー: 伏せ字でなく、選択が空でない
  - 貼り付け: 読み取り専用でなく、クリップボードに文字がある（`HasText`）。Flutter も、メニューを出す前にクリップボードを確かめる（`editable_text.dart` 5201 行目）。Avalonia の `CanPaste` は確かめない（`Avalonia.Controls/TextBox.cs` 1116〜1122 行目）
  - すべて選ぶ: 文字が空でなく、まだ全部は選んでいない（Flutter の Windows と Linux。macOS では使えない）
- **開く位置:** 右ボタンの Up では、ポインタの位置に開く（比べた 3 つとも同じ。Flutter の `editable_text.dart` 3210〜3226 行目、Avalonia の `PopupFlyoutBase.cs` 544〜547・597〜599 行目、GPUI の `editor/src/element/mouse.rs` 802〜842 行目）。Shift+F10 とアプリケーションキーでは、キャレットの矩形の左下に開く。Microsoft の文書も、キーボードから出たメニューは今の選択の位置に出すとする（`WM_CONTEXTMENU`）。GPUI はキャレットから文字の幅と行の高さだけずらす（`editor/src/editor.rs` 10955〜10966 行目）
- **選択:** 右ボタンの Down の位置が選択の外なら、先にキャレットをその位置に動かす（GPUI の `editor/src/mouse_context_menu.rs` 193〜199 行目）。中なら選択を保つ。欄にフォーカスが無ければ、フォーカスを取る（Flutter は、フォーカスが無ければ位置を選ぶ、`widgets/text_selection.dart` 2895〜2916 行目）。§7「押したときのフォーカス」は左ボタンだけなので、欄が自分で取る
- **選んだ後:** メニューを閉じ、フォーカスを欄に戻してから動作を配る（§13.1 の `MenuItem`）。動作は、キーの Ctrl+X・Ctrl+C・Ctrl+V・Ctrl+A の行のものと同じで、元に戻すのまとまりも同じである
- **変換中:** 変換中（§4.7）に右クリックしたら、先に確定する（§4.7 の、変換中に欄を押したときと同じ）
- **戻ってきたフォーカス（P02d の 2 つ目の PR で決めた）:** 1 行の欄はフォーカスを得ると全体を選ぶが、自分の右クリックのメニューが閉じて戻したフォーカスでは選ばない。選ぶと、メニューの命令（貼り付けなど）が、右クリックで決めた選択でなく全体に効いてしまう。メニューが開いているか閉じる途中の間に得たフォーカスを、戻ってきたフォーカスとみなす

**元に戻す:** zed のまとめ方にする（`text/src/text.rs` 225〜230 行目の 300 ms）。IME の 1 回の変換は 1 回分にまとめる（§4.7「最大の長さと元に戻す」）。

- 前の編集から 300 ms より短い間隔の編集は、同じまとまりに入れる。貼り付け、切り取り、キャレットの移動は、それぞれ新しいまとまりを始める
- 1 つの記録は編集そのもの（範囲、消した文字、入れた文字）と、前後の選択である。文字全体の写しは持たない
- 上限は持たない。Flutter も上限を持たない（`widgets/undo_history.dart`）。Avalonia は 10 の状態までで（`Utils/UndoRedoHelper.cs` 7 行目）、7 文字ごとに保存する（`TextBox.cs` 397 行目）。Flutter は 500 ms に 1 回まで保存する（`undo_history.dart` 100〜106 行目）
- 戻した後に編集すると、やり直しの記録を捨てる。アプリが文字のシグナルに書くと、履歴を消す（上の「値の流れ」）

**付属機能:** 3 つとも欄に持つ（Avalonia の `PlaceholderText`・`IsReadOnly`・`PasswordChar`・`MaxLength`、`TextBox.cs` 91・97・141・195 行目。Flutter の `hintText`・`readOnly`・`obscureText`・`maxLength`。zed の `set_placeholder_text`・`set_read_only`・`set_masked`、`editor/src/editor.rs` 3310・3428・9056 行目）。

- **プレースホルダー:** 文字が空のとき、文字の色を半分の不透明度にして描く。文字の葉と同じ箱に重ね、欄の余白の内側の、文字が始まる位置に出す。選択とキャレットは、その上に描く。空の欄のキャレットは、行を持たない空の文字の葉の、計測が返す 1 行の高さで、文字の始まりに描く
- **読み取り専用:** 選択・コピー・キャレットの移動はでき、文字を変える命令と打ち込みは何もしない
- **伏せ字:** 書記素ごとに ● を 1 つ描く。コピーと切り取りはせず、単語の移動と削除は文書の端までになる（Flutter の `obscureText` の単語の移動と同じ、`editable_text.dart` 5501〜5502 行目）
- **最大の長さ:** 書記素で数え、打ち込みと貼り付けを収まる分で切る（Avalonia も収まる分で切るが、UTF-16 のコード単位で数える、`TextBox.cs` 1212〜1216 行目）。IME の変換中の文字は、確定のときに切る（§4.7「最大の長さと元に戻す」）
- **無効:** 今の `.Disabled`（§7）を使う。フォーカスできず、押しても何もしない

**行の上端:** `TextCaret.LineAt` は、呼ぶたびに行の上端を積み直すので、費用が行の数 × run の数になる（PR #426 のレビュー）。選択の描画と ↑・↓ の移動は、1 フレームに何度も行を引く。TextField は、描くときとキーを処理するときに、自分の葉の各行の上端と高さを 1 回積んで持ち、行を二分探索で引く。レイアウトが行を作り直したら捨てて積み直す。ほかの葉と `LineAt` は今のままで、リンクの当たり判定はポインタの操作 1 回に 1 回しか引かない。Grill では「レイアウトが `LaidLine` に書く」と決めたが、P02b の実装で測ると、行の結果（`LineLayoutResult`）を大きくすると、使わないフィールドを足しただけでも、`resize-text` の折り返す 1 万の葉の最初のレイアウトが 71〜76 ms になった（main は 59〜61 ms）。この結果は、葉の幅の項目ごとにある。オーナーが、TextField が持つ形に改めた（`docs/benchmarks/p02b-text-field.md`）。

**Todo:** `samples/Todo` に欄を足す。Enter（`OnSubmit`）でも「Add」でも、前後の空白を取った文字が空でなければ項目を足して欄を空にし、空なら何もしない。「Add」には `.KeepsFocusOnPress()` を付け、フォーカスを欄に残す。V3 は欄を足すことを退けた（`docs/design-decisions.md` の「`Show` と `For`」）が、理由は「IME の無い欄では日本語を打てない」で、上の「IME の前」の形で打てるようにする。

- **費用:** 1 回の編集は、新しい文字列と元に戻す記録を確保する（Flutter も Avalonia も、編集ごとに新しい文字列を作る）。描くだけのフレーム（キャレットの点滅、変わらない選択）は割り当て 0 にする（§11.3）。`input` に、1,000 文字の欄への 1 文字の打ち込み（配送からフレームまで）、点滅の 1 フレーム、選択のドラッグの 1 フレームを足す
- **確かめ方:**
  - Text: UAX #29 の単語の規則を、Unicode の `WordBreakTest.txt` のすべての行で確かめる
  - Core: `TextInputEvent` の経路と止め方、`KeepsFocusOnPress`
  - Primitives: 行の上端と行の引き方、上の命令の表の行ごと、ポインタの回数ごと、元に戻すのまとめ方、付属機能、値の流れ（アプリが書いたとき）、ヘッドレスの点滅と仮想の時計
  - Platform: 止めたキーから `WM_CHAR` が生まれないこと、サロゲートペアがつながること、`PrefersCharacter`（キーの状態と `ToUnicodeEx` の結果を引数で受ける関数を、§7 と同じく直接確かめる）、クリップボードの読み書き、点滅と幅の設定の読み直し
  - Todo: 欄から項目を足す（`HeadlessApp`）

### 4.10 範囲をまたぐ文字の選択（P02b2 の Grill でオーナーが決定、Issue #495）

静的な文字を、複数の文字の葉にまたがって選び、コピーできるようにする。実装は行 P02b2 で、PR を 2 つに分ける。1 つ目は文字の葉が選択を持って描く仕組みで、§4.9 の欄もこれに移す。2 つ目は `Primitive.SelectionArea` で、`samples/Todo` の見出しと一覧を包む。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。

**比べた 3 つ:** 範囲をまたいで選べるのは Flutter の `SelectionArea` と、zed のマークダウンの文書だけである。

- Flutter: `SelectableRegion` が領域の中の `Text` を集め、子が自分の選択を持つ。領域は選び始めるたびに子を画面の位置で並べ直す（`widgets/selectable_region.dart` 3179〜3183 行目）
- Avalonia: `SelectableTextBlock` は自分の中だけを選ぶ（`SelectableTextBlock.cs` 20〜26 行目）。複数のコントロールをまたぐ仕組みは無い
- zed: GPUI に選べる静的な文字は無い。マークダウンの文書が、元の文字の位置で 1 つの範囲を持ち、段落ごとの行が自分の分を描く（`markdown/src/markdown.rs`）

**領域:** `Primitive.SelectionArea(child, options)` が包む部分木の中の、文字の葉をまたいで選ぶ。

```csharp
// XylemUI.Primitives
public static Element SelectionArea(Element child, SelectionAreaOptions? options = null);

public sealed record SelectionAreaOptions
{
    public Color? SelectionBackground { get; init; }   // null は OS の色（COLOR_HIGHLIGHT、§4.9）
    public Color? SelectionForeground { get; init; }   // null は OS の色（COLOR_HIGHLIGHTTEXT）
    public Func<Element>? ContextMenu { get; init; }   // P02d。右クリックのメニュー
}

// XylemUI.Core の ElementExtensions（§2.6 の一覧）
public static Element Unselectable(this Element element);   // 子孫の文字を領域の選択に加えない
```

- 領域は 1 つの選択を持ち、押されるとフォーカスを取る（§7「押したときのフォーカス」）。選択の中身を外から読む API（Flutter の `onSelectionChanged`）は、使う場面がまだ無いので持たない
- **加わる葉:** 領域の中の文字の葉のうち、`.Unselectable()` の部分木の中に無いもの。`.Unselectable()` は Flutter の `SelectionContainer.disabled`（`widgets/selection_container.dart` 65〜66 行目）に当たる。欄（§4.9）の文字は加わらない。欄は自分の選択を持ち、Flutter の欄も領域に加わらない（`editable_text.dart` は `SelectionContainer` を参照しない）
- **押せる部品:** 押下の後にフォーカスが領域に無ければ、選択を始めない。フォーカスできる子孫（ボタンや欄）がフォーカスを取った押下と、`.KeepsFocusOnPress()` の部品がフォーカスを動かさなかった押下である（§7「押したときのフォーカス」は、経路を配る前にフォーカスを決める）。`Primitive.Button` は押下を止めないので、子孫が止めた押下だけを見る形では、ボタンを押しても選択が始まる（P02b2 の実装で改めた）。ボタンの文字も、ほかの場所から始めたドラッグなら選ぶ。Flutter も、ボタンの中の `Text` を選べる。`Text` は上に登録先があれば必ず加わり（`widgets/text.dart` 745〜756 行目）、フレームワークで `SelectionContainer.disabled` を使うのは `raw_tooltip.dart` 835 行目だけである
- **リンク:** 文字の中のリンク（§4.8）を押すと、リンクのクリックとして扱い、選択は始めない。zed も、リンクを押したときは選択を始めない（`markdown.rs` 2341〜2354 行目）。ほかの場所から始めたドラッグは、リンクの上も選ぶ

**並べる順:** 選択の始まりと終わりの間の葉は、木の順（文書の順）で決める。zed も文書の位置で決める。Flutter は選び始めるたびに、すべての葉を画面の位置で並べ替え、3 px 以内の重なりを同じ行とみなす目安を持つ（`selectable_region.dart` 52 行目、2578〜2624 行目）。木の順では、逆向きの並び（`RowReverse`・`ColumnReverse`）と絶対配置で、見た目の順と選ぶ順が食い違う。領域は選び始めるときに、中の葉を木の順に集めて持ち、選択の間は持ったものを使う。

- **当たりの領域:** 領域に加わる文字の葉は、描く段で当たりの領域を書く（§5.0「ヒット領域と `DrawingContext`」）。領域は、表示リストの当たりの領域を後ろから 1 回たどり、点の上の葉と、点より前の最後の葉を同時に見つける。葉の中の点は、領域の変換とスクロールを戻した位置で、§4.8 の `HitTestText` に渡す。木に領域が 1 つも無い間（`UiTree.SelectionAreas` が 0）は、描く段はこの確かめをしない
- **選択の持ち方:** 起点と終点を、それぞれ（集めた葉の番号、葉の中の位置）で持つ。2 つの間の葉はすべて選ばれ、両端の葉は一部が選ばれる。終点が動いたときは、前と今の終点の間の葉だけ、選択の範囲を置き直す
- **葉の外の点:** 点が葉の上に無いときは、木の順で、点より前（点より上の行、同じ行なら左）にある最後の葉の終わりとみなす。前に葉が無ければ、最初の葉の始まりとみなす。Flutter も、段落の間の点では前の段落を最後まで選ぶ（`rendering/selection.dart` 321〜332 行目）

**ポインタ:** Flutter の Windows の動きにする（`selectable_region.dart` 749〜804 行目）。

- 1 回のクリックで選択を消し、押した位置を始めの点にする。Shift+クリックは、前の押下の始めの点から選択を広げる。始めの点が無いとき（領域がフォーカスを失った後など）は、1 回のクリックと同じにする（Flutter、`selectable_region.dart` 753〜762 行目）
- 2 回で単語（§4.9 の UAX #29 の単語の境界）、3 回で段落（葉の中の、改行から改行まで）を選ぶ。回数は 3 で止める（同じファイルの 641〜648 行目）。zed は 3 回で行、4 回で全体を選び（`markdown.rs` 2369〜2400 行目）、Avalonia は 3 回で全体を選ぶ
- ドラッグは選択を広げる。2 回と 3 回の後は、単語と段落の単位で広げる。押したときの暗黙のキャプチャ（§7）で、領域の外へ出ても続く
- カーソルは、加わる文字の葉の上だけ I ビームにする。葉と葉の間は既定の矢印のまま（Flutter、`widgets/text.dart` 752〜756 行目）。§7「カーソル形状」は当たったノードから祖先へたどるので、加わる葉は、自分が `Cursor` を持たなければ I ビームを持つものとして数える。領域のノードには `Cursor` を置かない（置くと葉と葉の間も I ビームになる）。ボタンの中の葉も I ビームで、Flutter も `Text` の `MouseRegion` がいちばん内側で勝つ。リンクの手のカーソル（§4.8）は、これより先に決まる
- 右クリックは選択を変えない。右クリックのメニュー（コピー・すべて選ぶ）は、`SelectionAreaOptions.ContextMenu`（`Func<Element>?`）があるとき、§4.9「右クリックのメニュー」と同じ形で開く（行 P02d、Issue #547）。項目は `text::Copy` と `text::SelectAll` を指し、領域が、受けられるか（コピーは選択が空でない、すべて選ぶは加わる葉に文字がある）を答える（行 KM2c、§7「メニューの項目が動作を指す形」）。Shift+F10 とアプリケーションキーでは、選択の終点の行の左下に開き、選択が無ければ領域の箱の下に開く。Flutter の `SelectionArea` は `contextMenuBuilder` で（`material/selection_area.dart` 54・92 行目）、Avalonia はテーマの `ContextFlyout` で（`Avalonia.Themes.Fluent/Controls/SelectableTextBlock.xaml` 8〜19 行目）、どちらもメニューを出す。メニューがあるとき、右ボタンの Down で領域がフォーカスを取る（窓が押下でフォーカスを動かすのは左ボタンだけ）。領域はフォーカスを失うと選択を消すが、フォーカスが自分から開いたポップアップ（自分のメニュー）に移ったときは消さない（P02d の 2 つ目の PR で決めた）。消すと、メニューのコピーで写すものが無くなる

**ドラッグでのスクロール:** ドラッグが、領域の祖先でいちばん近いスクロールの箱の端を越えたら、越えた距離 × 30（論理画素毎秒）の速さで、その箱をスクロールし続ける。Flutter の `EdgeDraggingAutoScroller` と同じ式である（`widgets/scrollable.dart` 1185 行目、`widgets/scrollable_helpers.dart` 150〜156 行目）。ポインタが止まっていても続くので、フレームの時計で動かす（§2.14 のアニメーションの一覧に載せ、端の内側に戻るかドラッグが終わると外す）。スクロールした後は、ポインタの位置で終点を置き直す。zed は、終点の行が見える範囲の端から 3 行の内側に入るまでスクロールする（`markdown.rs` 2510〜2554 行目）。Avalonia の `SelectableTextBlock` はスクロールしない。

**キー:** 領域がフォーカスを持つ間、Ctrl+A で領域の中をすべて選び、Ctrl+C と Ctrl+Insert でコピーする。どちらも止める（§7 の `StopPropagation`）。Shift+矢印・Shift+Home・Shift+End で選択を広げることはしない。キャレットの無い文字の上で、葉をまたいで上下の行へ移る仕組みが要るためで、Avalonia と zed も広げない。Flutter は広げる。

**選択が消える時:** ウィンドウの中で、領域がフォーカスを失ったときに消す。別のウィンドウへ移っただけなら残す。Flutter と同じである（`selectable_region.dart` 526〜542 行目）。フォーカスを取る別の部品を押すと消え、何も無い所を押しても、フォーカスは動かないので残る。Avalonia もフォーカスを失うと消し（`SelectableTextBlock.cs` 180〜191 行目）、zed は外を押すと消してフォーカスを失っても残す（`markdown.rs` 2414〜2418 行目）。

**コピー:** 選んだ範囲の文字を、葉ごとに切り出し、葉と葉の間に改行（`\n`）を 1 つ入れてつなぐ。葉の中の改行はそのまま残す。インラインオブジェクトの空き（§4.8）の文字は入れない。zed も段落を改行 1 つでつなぐ（`markdown.rs` 5062〜5094 行目）。Flutter は区切りを入れない（`selectable_region.dart` 2829〜2842 行目）ので、Todo の見出しの「todos: 3」と「left: 3」が 1 語につながる。クリップボードは §4.9 の `IClipboardBackend` を使う。

**描き方:** 文字の葉（Core）が、選択の範囲（葉の文字の中の始まりと終わり）を持つ。描く段は、その範囲の行ごとの矩形を文字の後ろに塗り、選んだ文字を選択の文字の色で描く。範囲の変更は描画だけの変更（`ChangeKind.Color`）で、レイアウトをやり直さない。Flutter（`rendering/paragraph.dart` 1043〜1054 行目、3625〜3641 行目）も zed（`markdown.rs` 4400〜4415 行目）も、文字を描く部品が自分の選択を、文字より先に塗る。

- 色は、領域の `SelectionAreaOptions`、なければ OS の色（§4.9 の `TextEditingSettings`）である
- §4.9 の欄も、この描き方に移る。欄はフォーカスがある間、自分の葉に選択を置き、フォーカスを失うと葉の選択を空にする（欄の選択は持ったまま）。範囲のスタイルで選択を書き直す形は取り除く

**費用:**

- 描くだけのフレーム（選択の変わらないフレーム）と、ドラッグで選択が変わるフレーム、選び始める押下のフレームの割り当てを 0 にする（§11.3）。押下で集める葉の一覧は、領域が持ち続けて使い回す（中身を空にして詰め直し、容量は残す）。コピーは文字列を作るので、0 の対象にしない
- ドラッグの 1 回の仕事は、終点の葉の当たり判定（§4.8 の `HitTestText`）と、前と今の終点の間の葉の選択の範囲を置き直すことである。葉の外の点では、集めた葉を木の順に見る
- `input` に、1,000 の文字の葉を持つ領域での、50 の葉にまたがるドラッグの 1 フレーム（配送・レイアウト・描く段に分ける。終点が葉の上にある場合と、葉の無い所にあって集めた葉を木の順に見る場合を、別に測る）、Ctrl+A の 1 回、1,000 の葉のコピーの 1 回を足す。今ある `input`・`lists`・`rich-text` と、欄の 4 つの計測（`docs/benchmarks/p02b-text-field.md`）が遅くならないこと

**確かめ方:**

- Core: 葉の選択の矩形と色（行をまたぐ範囲、葉の終わりまでの範囲）、範囲の変更でレイアウトしないこと
- Primitives: 欄の既存のテストが、新しい描き方でそのまま通ること。上の決まりの行ごとに 1 つのテスト（並ぶ順、葉の外の点、クリックの回数、Shift+クリック、ドラッグの単位、キー、消える時、コピーのつなぎ方、リンク、除外、押せる部品、ドラッグでのスクロール、欄が加わらないこと）
- 画素: 2 つの葉にまたがる選択のゴールデン画像
- Todo: 見出しと一覧を領域で包み、複数の項目にまたがって選んでコピーできることを、オーナーが実機で確かめる

### 4.11 ローカライズ（D15 の Grill でオーナーが決定、Issue #170）

アプリの文言のローカライズを、フレームワークの要件にする（§1 の 3）。持つものは 5 つで、メッセージの辞書、複数形と選択、ロケールに応じた数値と日付の書式、ロケールの解決、部品の文言である。Flutter は枠組みを本体に持つ（`packages/flutter/lib/src/widgets/localizations.dart` 114 行目の `LocalizationsDelegate`、479 行目の `Localizations`）。部品の組 B12（Calendar など、§13.1）は、月と曜日の名前と週の始まりが無いと作れない。実装は行 RC1 と LC1〜LC4 で、部品の行 B1 より前に入れる（行の分け方と順は LC1 の Grill でオーナーが決定、Issue #825）。

- **RC1:** Reactive Context（§2.13）を作る。ロケールの配り方はこれに乗る。テーマや密度も同じ仕組みに乗るので、ローカライズの行の中に埋めず、LC1 の前の行にする。
- **LC1:** ロケールの型、Reactive Context の中のシグナル、OS の言語の一覧からの解決、OS の変更での読み直し、書字の向きの値（下の「ロケール」）。
- **LC2:** CLDR の表（複数形と序数の規則、数値、日付、地域から文字体系を補う表）と、書式と解析の API（下の「書式」）。解決に、地域から文字体系を補う推定を足す（下の「解決」）。
- **LC3:** ARB から型付きのメソッドを作る生成器（下の「メッセージの辞書」）。
- **LC4:** 部品の文言と翻訳のパッケージ（下の「部品の文言」）。

生成器を CLDR の表の後にするのは、生成器が表を使うからである。`plural` と `selectordinal` の区分（`one`・`few` など）を選ぶには、CLDR の複数形と序数の規則が要る。`plural` の中の数（`#`）を出すには、ロケールの数値の書式が要る。

**前提: `InvariantGlobalization=true` は保つ（§0.1、§6.3）。** このもとでは .NET の書式は使えない。日付と時刻は固定のパターン、数値は不変カルチャの書式になり、不変カルチャのほかのカルチャは既定では作れない（.NET の `docs/design/features/globalization-invariant-mode.md`、Microsoft Learn の「Globalization config settings」の `PredefinedCulturesOnly`）。外すと、Linux では `libicu` が無いプロセスは起動時に終わる（Microsoft Learn の「Globalization and ICU」）。そこで、辞書も書式も .NET のカルチャを通さずに自前で持つ。

**ロケール（細部は LC1 の Grill でオーナーが決定、Issue #825）:**

- **値:** `XylemUI.Core` に値型 `Locale` を置く。欄は言語・文字体系・地域の 3 つである。BCP 47 のタグから作り、大文字と小文字を正規の形に揃える。言語は小文字、文字体系は先頭だけ大文字、地域は大文字にする（`ZH-hant-tw` は `zh`・`Hant`・`TW`）。変種（`ca-ES-valencia` の `valencia`）と拡張（`-u-` など）は、読めるが捨てる。変種で分かれる CLDR のロケールは、表の組に入れない（下の「書式」の「ロケールの組」）。`-u-` の拡張（数字の種類、12 時間か 24 時間か、暦）は、書式でも使わない（LC2 の Grill の 2 巡目でオーナーが決定、Issue #860）。`Locale` は 3 つの欄のままである。Flutter の `Locale` も、拡張を持たない（`engine/src/flutter/lib/ui/platform_dispatcher.dart` 2845〜2847 行目）。24 時間表示かどうかは、下の「書式のロケール」の別の値で持つ。`CultureInfo` は使わない。
- **`TextLanguage` を使わない理由:** `TextLanguage`（`src/XylemUI.Text/TextLanguage.cs` 13〜47 行目）は HarfBuzz の言語を包む値で、作る時に `hb_language_from_string` を呼ぶ。HarfBuzz が無いと作れないので、HarfBuzz を作らない所（Linux と macOS の Core のテスト）では、文字の無い木もロケールを持てなくなる（`src/XylemUI.Core/Layout/UiTree.cs` 194〜200 行目の `UiLanguage` の説明が、同じ理由で、木の中では作らないと書いている）。そこで Core の型にはせず、文字を整形する時に、`Locale` のタグから `TextLanguage` を作る。
- **Flutter との違い:** Flutter の `Locale`（Flutter 3.47.8 の `engine/src/flutter/lib/ui/platform_dispatcher.dart` 2860〜3140 行目）は、大文字と小文字を揃えない。正しい形の文字列を渡すことを使う側に求め、検査もしない（2876〜2887 行目）。廃止された言語コードと地域コードは、新しいコードに読み替える（2947・3066 行目）。
- **廃止されたコードの読み替え（LC1 の Grill の 2 ラウンド目でオーナーが決定、Issue #835）:** 廃止された言語コードと地域コードは、`Locale` を作る時に、今のコードに読み替える（`iw` は `he`、`in` は `id`、地域の `BU` は `MM`）。大文字と小文字を揃えるのと同じ所で 1 度だけ行い、元の値は残さない。そのため、`Language` の値、等しさ、`ToLanguageTag` の結果は食い違わない。読み替えないと、設定ファイルに残った `iw` が、アプリの宣言した `he` に一致しない（下の「解決」は欄ごとに比べる）。
  - Flutter は読み替えを getter で行い、元の値を欄に残す（`platform_dispatcher.dart` 2947・3066 行目。等しさは getter の値で比べるので、`Locale('he')` と `Locale('iw')` は等しい、`operator ==` の 3081〜3099 行目）。Avalonia は自前の型を持たず、.NET の `CultureInfo` に任せる。GPUI はロケールの型を持たない。XylemUI は `InvariantGlobalization=true` なので（上の前提）、`CultureInfo` には任せられない。
  - **表:** IANA の登録簿（Language Subtag Registry）で、置き換え先（Preferred-Value）を持つ項目から、ツールで作る。使うのは、廃止された言語と地域、拡張言語、古い形のまま登録されたタグ、冗長なタグ（下）の項目である（`tools/UnicodeTableGen` と同じく、生成したコードをリポジトリに置く）。表に登録簿の日付（File-Date）を書く。Flutter の表（言語 78 個、地域 6 個）は写さない。2019-02-27 の登録簿から作ったまま更新されていないからである（2950〜2951 行目のコメント）。項目の数は、LC1 の実装の PR が書く。
- **形の誤ったタグ（同じ Grill）:** `Locale.Parse` は、形の誤ったタグで `FormatException` を投げる。例外にしない `TryParse` も置き、こちらは `false` を返す。黙って `und` を返す形は採らない。壊れた設定と、意図して書いた `und` を見分けられなくなるからである。
  - **使い分け:** アプリがコードに書いたタグは `Parse` で読み、誤りは開発中に例外で見つかる。設定ファイルなど、信頼できない所から来たタグは `TryParse` で読み、失敗した時の扱いはアプリが決める。ウィンドウの host は、OS の一覧を `TryParse` で読み、読めない項目を一覧から落とす。一覧が空になった時の扱いは、今と変わらない。アプリがロケールを宣言していれば、解決が対応の一覧の最初を返し（下の「解決」）、宣言していなければ `und` になる（下の「文字の既定の言語」の「読めなければ `und`」）。
  - **`langtag` のほかの形（PR #836 でオーナーが決定）:** RFC 5646 §2.1 は、タグを 3 つの形に分ける（`Language-Tag = langtag / privateuse / grandfathered`）。
    - **私用だけのタグ（`x-foo`）:** 形の誤ったタグである。言語を持たないので、`Locale` にできない。
    - **古い形のまま登録されたタグ（grandfathered）:** `langtag` に合わない 17 個（`i-klingon`、`en-GB-oed` など）と、合う 9 個（`zh-min-nan`、`art-lojban` など）がある。登録簿に置き換え先があるものは、タグの全体を置き換え先に読み替える（`art-lojban` は `jbo`）。置き換え先が無いものは、`langtag` に合えば下の基準で読み、合わなければ形の誤ったタグである。
    - **照合するタグ（PR #848 でオーナーが決定）:** 古い形のタグと冗長なタグは、まずタグの全体で照合し、当たらなければ、拡張（`-u-…` など）と私用（`-x-…`）を除いた残りでもう一度照合する。大文字と小文字は区別しない。拡張と私用は読んで捨てるものなので、付いているかどうかで言語を変えない（`sgn-BR-u-nu-latn` も `bzs`）。除いた拡張と私用も、構文に合うかを確かめる。合わなければ形の誤ったタグである（`sgn-BR-u` は、`en-US-u` と同じく読めない。PR #859 のレビュー）。変種は除かない。古い形のタグには、変種の位置の副タグで意味が決まるものがある（`en-GB-oed`、`zh-min-nan`）。RFC の手順 2（§4.5）は、拡張の付いたタグの扱いを書いていない。
    - **冗長なタグ（redundant）:** 登録簿は、古い形のタグとは別に、副タグに分けて読めるタグを 67 個載せ、そのうち 25 個が置き換え先を持つ。古い形のタグと同じく、タグの全体を置き換え先に読み替える（LC1 の実装の Grill でオーナーが決定）。RFC の正規化の手順 2（§4.5）も、この 2 つを同じに扱う。19 個は手話のタグで（`sgn-BR` は `bzs`、`sgn-JP` は `jsl`）、読み替えないと「手話の総称・ブラジル」として読まれ、アプリの宣言した `bzs` に一致しない。
    - **拡張言語（`zh-yue` の `yue`）:** 拡張言語の置き換え先に読み替える（`zh-yue` は `yue`）。RFC は、この 2 つを同じタグとして扱うべきだと書く（§3.1.7）。読んで捨てて `zh` にする形は採らない。広東語が中国語の全体に変わり、アプリの宣言した `yue` に一致しなくなる。
      - **読み替えるのは、登録簿の前置き（Prefix）が前の言語と合う時だけである（LC1 の実装の Grill でオーナーが決定）。** 合わない時と、登録簿に無い時は、読んで捨てて前の言語を残す（`zh-min` は `zh`、`zh-abc` も `zh`）。RFC は、拡張言語を登録簿の前置きの後でだけ使うと書く（§2.2.2）。`min` は登録された拡張言語だが、前置きは `ms`（ミナンカバウ語）であり、副タグだけで表を引くと、閩語を指す古い形のタグ `zh-min`（置き換え先が無い）がミナンカバウ語になる。2 つ目と 3 つ目の拡張言語は、どの登録簿でも正しくならない（§2.2.2 の 4）ので、読んで捨てる。
    - **原文で確かめたこと:** RFC 5646 の本文（rfc-editor.org）と、IANA の登録簿（File-Date 2026-09-17）を原文で読んだ。古い形のタグの数（17 個と 9 個）、§3.1.7 の「同じタグとして扱うべき」、§2.2.9 の「形が正しい = ABNF に合う」は、上の文と一致した。登録簿の置き換え先は、言語 112、地域 6、拡張言語 258（どれも自分と同じ言語の副タグ）、古い形のタグ 21、冗長なタグ 25、文字体系 0、変種 1（`heploc`。変種は読んで捨てるので使わない）である。置き換え先の無い古い形のタグのうち、`i-default`・`i-mingo`・`i-enochian` は `langtag` に合わないので形の誤ったタグになり、`cel-gaulish` は `gaulish` を変種として捨てて `cel` になる。
  - **「形が誤っている」の基準:** BCP 47 の構文（RFC 5646 §2.1 の `langtag`）に合うかだけで決める。登録簿にあるコードかは見ない（`xx-YY` は読める）。Flutter も、登録されているかを確かめない。変種と拡張は、構文に合えば読んで捨てる。区切りは `-` だけで、`ja-JP` は形の誤ったタグである。null は `Parse` では `ArgumentNullException`、`TryParse` では `false` である。
  - 比べた 3 つでは、Flutter の `Locale` は検査をせず、壊れた値をそのまま持つ（2886〜2887 行目）。Windows の embedder は、OS の文字列を `-` で切って欄に振り分けるだけである（`engine/src/flutter/shell/platform/windows/system_utils.cc` 71〜99 行目）。Avalonia は、XAML の `ConverterCulture` のタグを `CultureInfo.GetCultureInfoByIetfLanguageTag` に渡す（`src/Avalonia.Base/Data/CultureInfoIetfLanguageTagConverter.cs` 13〜21 行目）。自分では検査せず、作れない名前の扱いは .NET に任せる。
- **配り方:** ロケールは `IReadOnlySignal<T>` として Reactive Context（§2.13）に置く。ロケールの鍵は `Localization.Locale`（`Context<IReadOnlySignal<Locale>>`、LC1 の実装の Grill でオーナーが決定、Issue #849）で、既定値を持たず、ウィンドウが根で置く（§2.13「値が無い時」）。読む側は `Localization.Locale.Use().Get()` と書く。Flutter の `Localizations.localeOf(context)` と名前の形を合わせた。ロケールを変えると、それを読んでいる所（メッセージ、書式、書字の向き、既定の言語の文字）だけが再実行される。サブツリーを `Localization.Provide`（LC2 で足す。下の「書式」の「配り方」）で包んで別の表の Signal を置けば、そこだけ、文字の言語も書式も別のロケールになる（Flutter の `Localizations.override` に当たる）。ロケールの鍵の `Provide` だけで包むと、書式は外側の表のままである。Avalonia の公式の手順（`.resx` と `x:Static`）は、カルチャを変えても表示が更新されないと自分で書いている。
- **文字の既定の言語:** 言語を指定しない文字（§2.13「`Text` の既定」）は、いちばん近くで置かれたロケールの言語で整形する（LC1 の実装の Grill でオーナーが決定、Issue #849）。画面の一部を別のロケールで包めば、その中の文字はそのロケールの言語になる。包んでいなければ、ウィンドウの解決したロケールである。ロケールが置かれていない所（ウィンドウの外）で作った文字は `und` になる。アプリがロケールを 1 つも宣言しない時は、今と同じく OS の 1 番目の言語を使う（読めなければ `und`）。ロケールが変わると、既定の言語を使っている文字は整形し直される。Flutter の `Text` も、`locale` を指定しなければローカライズのロケールを使う（`packages/flutter/lib/src/widgets/text.dart` 784 行目。既定を入れるのは `widgets/basic.dart` 6651 行目の `Localizations.maybeLocaleOf`）。
  - **整形し直す仕組み:** 文字の葉は、作る時に引いたロケールのシグナルを覚える。木は、ロケールのシグナル 1 つにつき Effect を 1 つだけ持ち（ウィンドウの根の Scope に作る）、シグナルが変わった時に、そのシグナルを覚えている葉だけに新しい言語を入れる。文字 1 つごとに Effect は作らない。ロケールを読むのはこの Effect なので、文字を作った Effect（一覧の行など）は、ロケールが変わっても走り直さない。`.Language(...)` で言語を付けた葉は、覚えたシグナルを捨て、ロケールが変わっても変わらない。別のロケールで包んだ部分が無くなっても、そのシグナルの Effect はウィンドウが閉じるまで残る。ウィンドウを持たない木（Core のテストなど）では、この Effect を文字を作った Scope に作り、その Scope が消える時に言語の表の項目も消す。同じロケールの下で後から作った文字は、Effect を作り直す（同じレビュー）。
  - **英語だけのアプリを日本語の OS で動かす時:** 今は既定の文字を `ja` で整形している。LC1 からは、英語だけを宣言したアプリでは `en` で整形する。シェーピングの `locl`（§4.1 の S8b）と、漢字のフォントの選び方（§4.5「言語」）が変わる。利用者が入れた日本語の名前のように、英語の画面に出る漢字は、日本語の字形で描かれるとは限らなくなる。日本語の字形にしたい文字には、アプリが `.Language(...)`（§2.13）で言語を付ける。
- **OS の言語:** ウィンドウの host は、OS の優先言語の一覧を全部読む。Windows は `GetUserPreferredUILanguages` で読む（`src/XylemUI.Platform.Windows/Win32UiLanguage.cs` の `ReadAll`）。読めないタグは一覧から落とす（上の「使い分け」）。ヘッドレスのアプリは OS を読まず、`HeadlessOptions.SystemLocales` の一覧を OS の一覧として使う。既定は空なので、テストは走らせる PC に依らない（アプリのロケールは、対応の一覧の最初か、宣言が無ければ `und` になる）。Flutter のテストは、決まった一覧（`en_US`・`zh_CN`）を OS の一覧として渡す（`engine/src/flutter/shell/testing/tester_main.cc` 366〜371 行目）。走らせる PC に依らない点は同じである。
- **OS の変更:** ほかの設定と同じく、ホストの窓が `WM_SETTINGCHANGE` を受けるたびに、アプリの段の OS の設定（§6.0「OS の設定」）が一覧を読み直し、変わっていたら知らせ、窓の核が解決し直す。設定の名前（`lParam`）は見ない。文字の描き方などの設定と同じ扱いである（`src/XylemUI.Platform.Windows/Win32Window.cs` 426〜427 行目のコメントと 532〜540 行目、`src/XylemUI.Platform.Windows/Win32PlatformSettings.cs` 92〜96 行目）。Flutter も、OS の一覧が変わると解決し直し、結果が変わった時だけ知らせる（`packages/flutter/lib/src/widgets/localizations.dart` 872〜888 行目の `didChangeLocales` と `_updateResolvedLocale`）。
  - **実機で確かめたこと（Windows 11 26300、2026-11-13）:** 優先言語の一覧の順を入れ替えると（`Set-WinUserLanguageList`、`ja`・`en-US` を `en-US`・`ja` に）、トップレベルのウィンドウに `WM_SETTINGCHANGE` が届く。`lParam` は "intl" で、1 回の変更につき 2 回届いた。**ただし、その時に `GetUserPreferredUILanguages` を呼んでも、一覧は起動時のままだった**（入れ替えた直後も、戻した直後も `ja-JP,en-US`）。変更が効くのは、サインインし直した後である。つまり、読み直しは、動いている間の一覧の順の変更では何も変えない。読み直すコードは残す（Windows がいつ一覧を変えるかを、文書が書いていないため）。表示の言語の切り替えは、サインアウトが要るので確かめていない。
  - **Microsoft の文書で確かめたこと:** `WM_SETTINGCHANGE` の文書（learn.microsoft.com の「WM_SETTINGCHANGE message」）は、ロケールの設定（locale settings）が変わった時に `lParam` が文字列 "intl" を指すと書く。表示の言語や優先言語の一覧を変えた時にこのメッセージが届くかは、書いていない。「User Interface Language Management」は、利用者の UI の言語を変えても、効くのはサインアウトしてサインインし直した後だと書く。そこで、一覧を変えた時にメッセージが届くか、その時に `GetUserPreferredUILanguages` が新しい一覧を返すかは、LC1 の実装で実機のテストで確かめ、結果を実装の PR に書く。
- **解決:** アプリは対応するロケールの一覧を宣言する。解決は、Flutter の `basicLocaleListResolution` の本体（`packages/flutter/lib/src/widgets/app.dart` 146〜239 行目）と同じ動きにする。6 段の優先度の一覧（同じ関数の説明の 133〜140 行目と、`supportedLocales` の説明の 972〜979 行目）は、次の 1 の空の一覧と、2 の 5 の言語だけの一致をすぐ返す条件を書いていない。
  1. OS の一覧が空なら、対応の一覧の最初を返す（153〜155 行目）。
  2. OS の一覧を先頭から順に見て、OS の言語ごとに次を試す（180〜233 行目）。
     1. 言語・文字体系・地域の 3 つが一致すれば、それを返す（183〜187 行目）。
     2. OS の言語に文字体系があり、言語・文字体系が一致すれば、それを返す（189〜195 行目）。
     3. OS の言語に地域があり、言語・地域が一致すれば、それを返す（197〜203 行目）。
     4. 前の OS の言語で言語だけの一致を見つけていれば、それを返す（207〜209 行目）。
     5. 言語だけが一致すれば、それを覚える。すぐ返すのは、OS の 1 番目の言語で、OS の 2 番目の言語が同じ言語でない時だけである（211〜222 行目）。
     6. 地域だけが一致すれば、最初に見つけたものを覚える（227〜232 行目）。
  3. 最後まで返らなければ、言語だけの一致、地域だけの一致、対応の一覧の最初の順に返す（237 行目）。
  - 対応の一覧の中で同じ条件に合うものが 2 つ以上あれば、一覧の前のものを使う（164〜169 行目）。
  - 例: OS が `fr-CA`・`fr-FR` の順で、アプリが `fr`・`fr-FR` を宣言すると、`fr-CA` の言語だけの一致 `fr` はすぐ返さず、次の `fr-FR` の 3 つの一致を返す。OS が `de-AT`・`en-US` の順で、アプリが `de-DE`・`en-US` を宣言すると、`de-AT` の言語だけの一致 `de-DE` をすぐ返す。
  - **返す値:** 対応の一覧の側のロケールを返す。Flutter は 3 つの一致の時だけ OS の側の値を返す（186 行目の `userLocale`）。3 つの一致では 3 つの欄が同じなので、値は変わらない。
  - **地域から文字体系を補う推定を入れる（CLDR のスパイク（PR #870）の後でオーナーが決定）:** LC1 では入れず、入れるかは CLDR の表（likelySubtags）の大きさを測ってから決めることにしていた（LC2 の Grill でオーナーが決定、Issue #853）。測ると、表は 7,868 件で、実行ファイルを 80,384 バイト増やす。宣言したロケールの数には依らない（`docs/benchmarks/lc2-cldr-size.md`）。推定が無いと、OS が `zh-TW` で、アプリが `zh-Hans`・`zh-Hant` の順に宣言していると `zh-Hans` が選ばれる。Flutter は、解決では推定しないが、部品の訳を選ぶ所では `zh` と地域 `TW`・`HK` から繁体字の訳を選び（`packages/flutter_localizations/lib/src/l10n/generated_material_localizations.dart` 46958〜46978 行目）、自分の道具でも `zh` と `sr` だけを決め打ちで補う（`packages/flutter_tools/lib/src/localizations/localizations_utils.dart` 67〜72 行目）。XylemUI は、決め打ちでなく CLDR の表で、すべての言語について補う。
    - **推定の手順:** UTS #35 第 1 部（CLDR 49 の版）§4.3「Likely Subtags」の Add Likely Subtags である。表を、言語・文字体系・地域、言語・文字体系、言語・地域、言語の順に引き、最初に当たった値で、空の欄（無い文字体系と地域、言語の `und`）だけを埋める。書いてある欄は変えない。どれにも当たらなければ、元のままにする（同じ節は、誤りを知らせる形の 1 つに「入力をそのまま返す」を挙げる）。同じ手順の 1 は、引く前に CLDR の LocaleID Canonicalization（別名は `cldr-core/supplemental/aliases.json`）で読み替えると書く。XylemUI は読み替えを LC1 の IANA の登録簿だけで行い、CLDR の別名では読み替えない。そのため、CLDR だけが読み替える言語は、そのまま表を引く。CLDR 49.0.0 の `aliases.json` には、サブタグ 1 つの言語の別名が 437 個あり、そのうち likelySubtags に自分のキーを持つのは 6 個（`in`・`iw`・`ji`・`jw`・`mo`・`tl`）である。`tl` のほかの 5 個は、LC1 が IANA の登録簿で先に読み替える。残りの 431 個（`sh`（CLDR では `sr-Latn`）、`cmn`、`arb`、`swh` など）はキーが無く、推定した文字体系が無い（LC1 と同じ動きになる）。`tl`（CLDR では `fil`）は自分のキーで `Latn` になり、`tl` の表は `CldrLocales.Tl` の入口（下の「書式」の「ロケールの組」）で補う。`mo` は登録簿にも置き換え先（`ro`）があり、LC1 が読み替える（`src/XylemUI.Core/Localization/LocaleSubtags.g.cs` 95 行目）。`zh-TW` は `zh-Hant-TW`、`sr-ME` は `sr-Latn-ME`、`zh` は `zh-Hans-CN`、`sr` は `sr-Cyrl-RS`、`en-AU` は表に無く `en` の `en-Latn-US` に当たって `en-Latn-AU` になる（値は spike の表で確かめた。CLDR 49.0.0）。
    - **解決のどこで使うか（Issue #880 の Grill でオーナーが決定）:** 推定した文字体系だけを、言語だけで比べる手順で使う。上の手順の 2 の 3（言語と地域）と 2 の 5（言語だけ）では、OS の言語と、推定した文字体系が同じ対応ロケールを先に探す。文字体系を見ずに探すのは、2 の 3 と 2 の 5 のどちらにも、推定した文字体系が同じロケールが無い時だけである（PR #936 でオーナーが決定）。順は、言語と地域（文字体系が同じ）、言語だけ（文字体系が同じ）、言語と地域（文字体系を見ない）、言語だけ（文字体系を見ない）である。OS が `zh-TW` で、アプリが `zh-Hans-TW`・`zh-Hant` を宣言していれば、`zh-Hant` を選ぶ。言語と地域の手順の中だけで文字体系を見る形（PR #936 の初めの形）は採らない。地域が合うというだけで `zh-Hans-TW` を返し、繁体字の訳があるのに簡体字を出す。言語だけで文字体系が同じロケールは、言語だけの一致と同じに扱う（手順の 2 の 4 と 2 の 5 のとおり、次の OS の言語が同じ言語なら保留する）。OS が `zh-TW`・`zh-HK` で、アプリが `zh-Hans-TW`・`zh-Hant`・`zh-Hant-HK` なら、`zh-Hant` を保留し、2 つ目の言語の「言語と地域（文字体系が同じ）」で `zh-Hant-HK` を返す。推定した文字体系が同じロケールが 1 つも無ければ、今のとおり文字体系を見ずに探す（`zh-Hans-TW`・`en` なら `zh-Hans-TW`）。OS の言語の文字体系を推定できない時（表に無い言語）は、LC1 の手順のままである。推定した文字体系の違うロケールを候補から外しはしない。Flutter 3.47.8 は推定をしないので、この入力では `zh-Hans-TW` になる（`basicLocaleListResolution` は言語と地域の一致を先に返す。行は読み直していない）。ICU の LocaleMatcher は読んでいない。OS が `zh-TW` だけで、アプリが `en`・`zh-Hans` を宣言していれば、今のとおり `zh-Hans` を選ぶ（繁体字の利用者には、英語より簡体字のほうが読める）。手順の 2 の 1（3 つの一致）と 2 の 2（OS の言語が文字体系を書いている時）は、書いてある欄だけで比べ、今と変わらない。地域だけの一致（2 の 6）も、OS の言語に書いてある地域だけで比べる。推定した地域は使わない。返す値は、今のとおり対応の一覧の側の値で、推定で埋めた欄は付けない。
    - **例:** OS が `zh-TW` で、アプリが `zh-Hans`・`zh-Hant` の順に宣言していると、`zh-Hans` の推定は `Hans`、`zh-Hant` は `Hant` なので、2 の 5 で `zh-Hant` を選ぶ。OS が `sr-ME`（推定は `Latn`）で、アプリが `sr`（推定は `Cyrl`）・`sr-Latn` を宣言していると、`sr-Latn` を選ぶ。推定が無いと `sr` のキリル文字になる。OS が `zh-Hant-HK` で、アプリが `zh-CN`・`zh-TW` を宣言していると、2 の 2 は書いてある文字体系で比べて当たらず、2 の 5 で推定が `Hant` の `zh-TW` を選ぶ。
    - **変わらない例:** 推定した文字体系がどれも同じなら、結果は LC1 と同じである。上の `fr-CA`・`fr-FR` の例は、`fr` も `fr-FR` も `Latn` なので、今のとおり `fr-FR` を返す。推定した文字体系を手順の 2 の 2 にも使う形は採らない。`fr-CA` が `fr-Latn-CA` になって 2 の 2 に入り、言語と文字体系の一致で `fr` をすぐ返してしまう。
    - **表の置き場所:** likelySubtags の表は 1 つで、`Localization.Resolve` が読む。ウィンドウを持つアプリは、宣言したロケールの数に依らず、いつもこの表を持つ。実行時に使うのは推定した文字体系だけである（地域は、表を作るツールがビルドの前に使う）。そこで実装の PR は、値を文字体系だけに縮めた表を、全部の値の表（80,384 バイト）と同じ方法で測り、小さければ縮めた表を入れる（Issue #880 の Grill でオーナーが決定）。測った結果、縮めた表を入れた（PR #936）。表は、文字体系を書いたキー 331 件と、言語と地域のキー 253 件のうち、文字体系がその言語だけのキーと同じ 132 件を外した 7,405 件である。外した 132 件は、どれも `und` と地域のキー（`und-FR`、`und-419` など。文字体系は `und` と同じ `Latn`）で、言語だけで引いても同じ文字体系になる。3 桁の地域のキーは `und-419` だけで、これも外れる。
- **差し替え:** アプリは解決の関数を差し替えられる（`WindowOptions.ResolveLocale`。ヘッドレスは `HeadlessOptions.ResolveLocale`）。型は LC1 のまま `Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>?` で、LC2 でも変えない。2 つ目の引数には、宣言した表（`SupportedLocales`）の `Locale` を同じ順に並べて渡す。返したロケールから表を選ぶ規則は、下の「書式」の「表の無い時」に書く。ロケールを OS によらず固定するには、決まったロケールを返す関数を渡す。アプリの中の設定で言語を切り替えるには、アプリが自分のシグナルを作り、根の関数を `Localization.Provide(自分のシグナル, …)` で包む。シグナルの値は、宣言したロケールの表（`LocaleData`、下の「書式」）である。`Localization.Provide` は、ロケールの鍵と表の鍵の 2 つを、同じシグナルから置く（LC2 で足す。鍵の片方だけを置くと、文字の言語と書式のロケールが食い違う）。ウィンドウの持つシグナルに書き込む口は足さない（LC1 の実装の Grill でオーナーが決定、Issue #849）。OS の変更とアプリの書き込みのどちらが勝つかを決めることになるからである。Flutter も、固定はアプリの部品に `locale` を渡す形で、渡した値は同じ解決を通る（`packages/flutter/lib/src/widgets/localizations.dart` 819〜821 行目。この行は調査の報告によるもので、自分では読んでいない）。
- **宣言する所:** アプリが対応するロケールの一覧は、`WindowOptions.SupportedLocales`（ヘッドレスは `HeadlessOptions.SupportedLocales`）に渡す（同じ決定）。LC2 で、一覧の要素の型を `Locale` から `LocaleData` に変える（`SupportedLocales = [CldrLocales.En, CldrLocales.Ja]`。鍵 `Localization.Data` と `Localization.Use24HourFormat`、`Localization.Provide` と一緒に、Issue #880 の Grill でオーナーが決定）。この参照が、そのロケールの表をバイナリに残す（下の「書式」の「宣言と参照」）。解決は、各要素の `Locale` で行う。
- **書字の向き:** 向きの値（`Direction`、左から右と右から左）を Core に置く。§3.2 の `LayoutStyle.Direction` と同じ型である。既定は、解決したロケールの言語コードから出す。右から左にするのは ar・fa・he・ps・sd・ur の 6 つで、Flutter の `GlobalWidgetsLocalizations` の説明（`packages/flutter_localizations/lib/src/widgets_localizations.dart` 26〜34 行目）と同じである。Flutter の生成したコード（`lib/src/l10n/generated_widgets_localizations.dart`）が右から左にするのは、そのうち sd を除く 5 つである（141・1750・2218・3954・5049 行目）。sd は、Flutter の部品が対応する言語（同じファイルの 5430 行目からの `kWidgetsSupportedLanguages`）に無い。Flutter は向きをロケールの訳の値として持つ（`localizations.dart` 171 行目の `WidgetsLocalizations.textDirection`）。レイアウトを反転する実装は行 P03b のままで、P03b はこの値を読む。言語コードのほかに文字体系も見るか（`sd-Deva` は左から右に書く）は、P03b の Grill で決める。

LC1 の 7 点で決まる公開の形は、次のとおりである。

```csharp
namespace XylemUI;

// ロケール（§4.11）。等しいかは 3 つの欄で比べる
public readonly struct Locale : IEquatable<Locale>
{
    public string Language { get; }   // 小文字（"ja"）。既定値（default）では "und"
    public string? Script { get; }    // 先頭だけ大文字（"Hant"）。無ければ null
    public string? Region { get; }    // 大文字（"TW"）か 3 桁の数字（"419"）。無ければ null

    // BCP 47 のタグ。大文字と小文字を揃え、廃止されたコードを読み替え、変種と拡張は読んで捨てる。
    // 形の誤ったタグは FormatException
    public static Locale Parse(string tag);
    public static bool TryParse([NotNullWhen(true)] string? tag, out Locale locale);   // 形の誤ったタグと null は false
    public string ToLanguageTag();           // "zh-Hant-TW"。3 つの欄だけ
}

// 書字の向き（§4.11）。§3.2 の LayoutStyle.Direction と同じ型
public enum Direction : byte
{
    Ltr,
    Rtl,
}

public static partial class Localization
{
    // ロケールの鍵。ウィンドウが根で置く。既定値は無い
    public static Context<IReadOnlySignal<Locale>> Locale { get; }

    // 解決。preferred は OS の一覧（優先の順）、supported はアプリの対応の一覧。
    // LC2 から、言語だけで比べる手順では、推定した文字体系が同じものを先に探す（上の「解決」）
    public static Locale Resolve(IReadOnlyList<Locale> preferred, IReadOnlyList<Locale> supported);

    // ロケールの言語コードから出す、既定の書字の向き
    public static Direction DirectionOf(Locale locale);
}
```

**メッセージの辞書（行 LC3。Issue #910 の Grill の 6 巡目と、Issue #982 の Grill の 6 巡でオーナーが決定）:**

この節の「推奨（オーナーの確認待ち）」は、行 LC3 の設計の PR が出した案で、オーナーが確かめるまで決定ではない。

- **入力:** ARB（JSON）。ロケールごとに 1 ファイルで、メッセージごとに `@キー` の欄へ説明と差し込みの型を書く。Flutter の `gen-l10n` と同じ形式なので、ARB を読む翻訳ツールをそのまま使える。ただし、メッセージの意味は ICU MessageFormat 1 に合わせるので、`=0`・`=1`・`=2` と、`'` のエスケープでは、同じ ARB が Flutter と違う結果になる場合がある（下の「構文」。Issue #910 の Grill でオーナーが決定）。
- **生成:** `XylemUI.Generators` の Source Generator が、ビルド時に ARB を読み、メッセージごとに C# のメンバーを生成する。差し込みはメソッドの引数になる。実行時には構文を解釈しない。リフレクションも使わない（§0.1）。
- **ARB を読む所（Issue #982 の Grill でオーナーが決定）:** ARB の JSON は、生成器の中の小さな読み手で読む。依存は足さない。

**宣言とロケール:**

- **宣言（Issue #910 の Grill でオーナーが決定）:** 辞書はアセンブリの属性で宣言する（`[assembly: Messages("AppStrings", Template = "en")]`）。1 つ目の引数が生成するクラスの名前（名前空間を含めて書ける。下の「生成する API」の「名前空間」）、`Template` が雛形のロケールである。KM1a の生成器（§7 の「動作」）と同じく属性を読む。1 つのアセンブリに辞書を複数置ける。
- **ARB の置き場所（Issue #982 の Grill でオーナーが決定）:** 属性の `Directory` でフォルダを指す（`[assembly: Messages("AppStrings", Template = "en", Directory = "l10n")]`）。そのフォルダにある AdditionalFiles の `*.arb` を、その辞書の ARB とする。Flutter の `arb-dir` と同じ形である。
  - **フォルダの基準（推奨、オーナーの確認待ち）:** `Directory` は、プロジェクトのフォルダ（`.csproj` のあるフォルダ）からの相対のパスとする。生成器は、そのフォルダを MSBuild の `build_property.ProjectDir` で読み、AdditionalFiles の絶対パスと比べる。SDK がこの値を既定でコンパイラに見せるかは実装の 1 つ目で確かめ、見せなければ `CompilerVisibleProperty` を足す。理由: アプリが `.csproj` に書く AdditionalFiles のパスも、同じフォルダからの相対である。ほかの基準のうち、属性を書いた `.cs` のファイルのフォルダはそのファイルを動かすと、ソリューションのフォルダはプロジェクトを別のソリューションでビルドすると、指すフォルダが変わる。
  - **AdditionalFiles に入れる所（推奨、オーナーの確認待ち）:** アプリが `.csproj` に `<AdditionalFiles Include="l10n\*.arb" />` と書く。生成器は、AdditionalFiles に入っていないファイルを読めない。パッケージの `.targets` が `*.arb` を入れる形は、アプリがどのフォルダに ARB を置くかをパッケージが知れないので採らない。
  - **辞書の ARB が無い時（推奨、オーナーの確認待ち）:** `Directory` のフォルダに ARB が 1 つも無い時と、`Template` のロケールの ARB が無い時は、エラー（下の「診断」の XYLEM016）にする。雛形の文が無ければ、基底のメンバーの本体（下の「基底のメンバーの本体」）を書けない。
- **ARB のロケール（Issue #910 の Grill でオーナーが決定）:** `@@locale` から取り、無ければファイル名の後ろ（`app_zh_TW.arb` の `zh_TW`）から取る。`_` は `-` に直してから `Locale.Parse` と同じ規則で読む。両方あって食い違えばエラーにする。どちらも無い時もエラー（下の「診断」の XYLEM013）にする（推奨、オーナーの確認待ち。ロケールが無ければ、どのロケールの束かを決められない）。地域か文字体系を持つファイル（`app_zh_TW.arb`）には、同じ言語だけのファイル（`app_zh.arb`）が要り、無ければエラーにする。Flutter と同じ規則である。廃止されたコードの読み替え（上の「廃止されたコードの読み替え」。`iw` は `he`）は、ARB のロケールにも効く。
  - **生成器の中でタグを読む（推奨、オーナーの確認待ち）:** 生成器（`XylemUI.Generators`）は netstandard2.0 で、Core を参照しないので、`Locale.Parse` を呼べない。そこで、`tools/LanguageSubtagGen` が、Core の `LocaleSubtags.g.cs` を書くのと同じ IANA の登録簿から、廃止されたコードの読み替えの表を `XylemUI.Generators` にも書く。タグの形の確かめ（`Locale.Parse` が受ける形）は、生成器が自分で持つ。2 つが Core と食い違わないことは、生成器のテストで、同じタグを Core の `Locale.Parse` と生成器の両方に読ませて比べて確かめる。下の「区分の一覧」を `tools/CldrTableGen` が生成器にも書くのと同じ形である。
  - **1 つの辞書に同じロケールの ARB が 2 つある時（推奨、オーナーの確認待ち）:** エラー（下の「診断」の XYLEM014）にする。`app_ja.arb` と `@@locale` が `ja` の別のファイルが両方あれば、どちらの文を取るかを決める規則が無い。2 つのファイルを 1 つのロケールに合わせる形は、同じ鍵が両方にある時に、どちらかを黙って捨てることになる。
- **ARB のロケールと `CldrLocales`（Issue #982 の Grill でオーナーが決定）:** ARB のロケールは、LC2 と同じ解決で `CldrLocales` のロケールに当てる。`tools/CldrTableGen` は、複数形の区分（下の「診断」の「区分の一覧」）と一緒に、CLDR のロケールの組と、文字体系を補う表（likelySubtags。上の「推定の手順」）も `XylemUI.Generators` に書く。生成器はこの表で、`Localization.Resolve` と同じ手順で当てる。`zh_TW` は `CldrLocales.ZhHant` になる。当てられなければ「CLDR に無いロケール」の警告にする。
- **独自の属性（Issue #910 の Grill でオーナーが決定）:** わざと英語に落とすメッセージは、その言語の ARB に `"@@x-xylem-untranslated": ["key", ...]` と書く。下の「翻訳漏れ」の警告から外れる。ARB の仕様は、独自の大域の属性を `@@x-` で書くことを認める（仕様の例は `@@x-version`。Issue #982 の Grill で確かめた）。値が文字列の配列でなければ、ARB を読めない誤り（下の「診断」の XYLEM012）にする（推奨、オーナーの確認待ち。黙って捨てると、挙げたつもりの鍵が翻訳漏れの警告になり、理由が分からない）。
- **対応するロケールの一覧（Issue #982 の Grill でオーナーが決定）:** 生成器は、辞書の ARB のロケールから、対応するロケールの一覧 `AppStrings.SupportedLocales`（`CldrLocales.X` の並び）を生成する。アプリはこれを `WindowOptions.SupportedLocales`（上の「宣言する所」）に渡す。Flutter の `AppLocalizations.supportedLocales` と同じ形である。生成器が警告にするのは、ARB にあって CLDR の表の組（下の「ロケールの組」）に当てられないロケール（上の「ARB のロケールと `CldrLocales`」）だけである。Issue #910 で決めた「`SupportedLocales` に並べた `LocaleData` と食い違えば警告する」は、この決定で改めた。

**構文（Issue #910 の Grill でオーナーが決定）:**

ICU MessageFormat 1 の範囲で、意味も ICU に合わせる。名前付きの差し込み（`{name}`）、`plural`、`select`、`selectordinal` を持つ。Flutter の範囲（`packages/flutter_tools/lib/src/localizations/message_parser.dart` 19〜20 行目の `plural` と `select`）に、序数の `selectordinal` を足した。CLDR が序数の規則も持ち、複数形と同じ表から出せるためである。細部は、ICU User Guide の「Formatting Messages」（https://unicode-org.github.io/icu/userguide/format_parse/messages/ ）と、そこが構文の正本とする ICU4J の API の文書（ICU4J 79 の `PluralFormat`、`MessageFormat`、`MessagePattern`、`MessagePattern.ApostropheMode`。https://unicode-org.github.io/icu-docs/apidoc/released/icu4j/com/ibm/icu/text/ の下）を読んで決めた。User Guide の頁は `#` と `offset:` の意味と、`=N` と区分のどちらを先に見るかを書いていない。そこで、この 3 つは `PluralFormat` の文書から引く。

- **`=N`:** 任意の数を書ける。区分より先に、値と完全に一致するかで見る。`PluralFormat` の文書は "When formatting, the input number is first matched against the explicitValue clauses." と書き、続けて "If there is no exact-number match, then a keyword is selected by calling the `PluralRules` with the input number minus the offset." と書く。構文は `explicitValue = '=' number  // adjacent, no white space in between` である。Flutter は `=0`・`=1`・`=2` だけを受け、区分の `zero`・`one`・`two` に読み替える（同じフォルダの `gen_l10n.dart` 249〜259 行目）。この形は採らない（Issue #910 の Grill でオーナーが決定）。
- **`offset:n`:** 受ける。構文は `pluralStyle = [offsetValue] (selector '{' message '}')+`、`offsetValue = "offset:" number` である。区分は、値から `n` を引いた数で選ぶ（上の引用の "minus the offset"）。`=N` は、引く前の値と比べる。上の引用は、`=N` との照合を "the input number" とし、引くのは区分を選ぶ時だけと書く。
- **`#`:** `plural` と `selectordinal` の文の中の `#` は、値から `offset:` の数を引いた数に置き換わる。`PluralFormat` の文書は "An unquoted pound sign (`#`) in the selected sub-message itself (i.e., outside of arguments nested in the sub-message) is replaced by the input number minus the offset." と書く。数はロケールの小数の書式（`LocaleData.DecimalFormat`、下の「確保する所」）で出す。同じ文書は "The number-minus-offset value is formatted using a `NumberFormat` for the `PluralFormat`'s locale." と書く。`plural` の中で差し込みとして書いた `{count}` は、引く前の値を出す。同じ文書は "That argument is formatting without subtracting the offset!" と書く。
  - **入れ子の `select` の中の `#`:** 置き換えず、`#` の文字のまま出す。上の引用の "outside of arguments nested in the sub-message" のとおりである。`MessagePattern` の文書も "The REPLACE_NUMBER Part can occur only in an immediate sub-message of the pluralStyle." と書く。`plural` の中に `select` を入れた文で数を出すには、`#` でなく `{count}` を書く。User Guide は、`select` を外に置き、`plural` を中に入れる形を勧める（"and nest the plural arguments (hopefully at most one) inside."）。
  - **書式を書かない差し込み:** `plural` の値を `{count}` と書き、ARB の `format` を書かなければ、`#` と同じロケールの小数の書式で出す。
  - **`decimal` の値の区分（推奨、オーナーの確認待ち）:** `plural` の値が `decimal` の時、区分は、値から `offset:` の数を引いた数を `#` の書式（`LocaleData.DecimalFormat`）の `Round` に通した数で選ぶ。下の「複数形」の「数の渡し方」の「書式で桁を決めた数は、その書式の `Round` を通してから渡す」を、`#` に当てたものである。`DecimalFormat` はロケールのパターンの桁で出す（`en` の `#,##0.###` は小数 3 桁まで、最後の桁で偶数に丸める）ので、`en` の `1.2345m` は `1.234` と出る。丸める前の値で選ぶと、出した数と区分が食い違いうる。`=N` は、上の「`=N`」のとおり、引く前の値と数として比べ（`1.0m` は `=1` に当たる）、見える桁は見ない。ICU の `PluralFormat` が書式にした数で区分を選ぶかは、ICU のコードを読んでいないので、実装の 2 つ目の前に読む。
- **書式の指定（Issue #982 の Grill でオーナーが決定）:** 数値と日付の差し込みの書式は、ARB の `@キー` の `placeholders` に書く Flutter のメタデータ（`format` と `optionalParameters`）だけで決める（下の「数値の書式」と「日付の書式」）。文の中に ICU の書式を書く形（`{n, number, percent}`、`{d, date, short}`）はエラーにする。`plural`・`select`・`selectordinal` のほかの語（`choice`、`number`、`date`、`time`、`spellout`、`ordinal`、`duration` など）は、どれも未知の語としてエラーにする（Issue #910 の Grill でオーナーが決定）。ICU の `MessageFormat` の文書も "The `choice` argument type is deprecated." と書く。
- **エスケープ（Issue #982 の Grill でオーナーが決定）:** ICU の標準の規則（`MessagePattern.ApostropheMode` の `DOUBLE_OPTIONAL`）にする。1 つの `'` が引用を始めるのは、`{`・`}` の前と、`plural`・`selectordinal` のすぐ中の `#` の前だけである。
  - **`''`:** いつも 1 つの `'` になる。引用の中でも外でも同じである。`ApostropheMode` の文書は "A pair of adjacent apostrophes always results in a single apostrophe in the output." と書く。
  - **引用が始まる所:** 1 つの `'` は、すぐ後ろが構文の文字の時だけ引用を始める。`DOUBLE_OPTIONAL` の文書は、その文字を "a curly brace {}"、"a pipe symbol | if inside a choice format"、"a pound symbol # if inside a plural format" と挙げる。User Guide は "an ASCII apostrophe only starts quoted text if it immediately precedes a character that requires quoting" と書き、入れ子の文でも外と同じに働くと書く。XylemUI は `choice` を受けないので、`'|` は引用を始めない。`'#` が引用を始めるのは、`plural` と `selectordinal` のすぐ中の文だけである（`MessageFormat` の文書の "plus the '#' sign in a messageText immediately inside a pluralStyle"）。入れ子の `select` の中では `#` は構文の文字でないので、`'#` は `'` と `#` の 2 文字になる。
  - **ほかの `'`:** 文字の `'` のままである（`don't` は `don't`）。引用は次の 1 つの `'` で終わる（`'{name}'` は `{name}` の文字）。
  - **縦棒の前の `'`:** ただの文字である。XylemUI は `choice` を受けないためである。Issue #910 の決定の「`'` は `{`・`}`・`#`・縦棒の前でだけ引用を始める」は、この決定で改めた（Issue #982 の Grill でオーナーが決定）。
  - **閉じない引用:** 引用を始めた `'`（`'{` と、`plural`・`selectordinal` のすぐ中の `'#`）の後ろに `'` が無い文は、書き間違いとしてビルドのエラーにする。ICU は文の終わりまでを引用と読むが、この形は採らない（Issue #982 の Grill でオーナーが決定）。

**差し込みの型（Issue #910 の Grill でオーナーが決定）:**

- **型の名前:** ARB の `type` は、Dart の名前と C# の名前の両方を、次の対応表で受ける。表に無い名前はエラーにする（対応表は Issue #982 の Grill でオーナーが決定）。

  | ARB の `type` | C# の型 |
  | --- | --- |
  | Dart の `int`、C# の `int`・`long` | `long` |
  | `double` | `double` |
  | Dart の `num`、C# の `decimal` | `decimal` |
  | `String`、`string` | `string` |
  | `DateTime`（Dart と C#） | `DateTime` |
  | `DateOnly` | `DateOnly` |
  | `TimeOnly` | `TimeOnly` |
  | `DateTimeOffset` | `DateTimeOffset` |

  Dart の `num` は `double` も取るが、生成するメソッドの引数は `decimal` なので、アプリの書き手は `double` の値をそのまま渡せない。C# に `double` から `decimal` への暗黙の変換は無く、明示の変換は `NaN`・無限大・`decimal` の範囲の外の値で `OverflowException` を投げる。`double` の値を渡すなら、ARB の `type` を `double` にする。

  **C# の `int` も `long` にする（推奨、オーナーの確認待ち）:** 表の 1 行目は、C# の `int` と書いた差し込みも `long` の引数にする。書いた名前と違う型になるが、この形を保つ。C# は `int` から `long` へ暗黙に変換するので、呼ぶ側は `int` の値をそのまま渡せる。区分を選ぶ `PluralRules.Select` と `SelectOrdinal` も `long` で受ける（下の「`plural` と `selectordinal`」）ので、`int` の引数にしても、中で `long` に広げるだけで、呼ぶ側に得が無い。一方で、同じ ARB を `int` と `long` の 2 つの型で読めると、雛形と訳で `type` を書き分けた時に、XYLEM021（型の食い違い）にするかを決める規則が要る。1 つの型に読めば、その規則は要らない。

- **`plural` と `selectordinal`:** `plural` を動かせるのは、整数の型と `decimal` である。`selectordinal` は整数の型だけである（Issue #982 の Grill でオーナーが決定）。`decimal` を受けるのは、見える小数の桁を保つためである。英語の `1` と `1.0` は区分が違う（下の「複数形」の「数の渡し方」）。区分は、`PluralRules.Select` と `SelectOrdinal`（下の「複数形」）で選ぶ。`SelectOrdinal` は `long` だけを受ける。Flutter は `plural` に `num` と `int` を受ける（`gen_l10n_types.dart` 591〜596 行目）。
- **型を書かない差し込み:** `plural` に使えば `long`、`select` に使えば `string` と推す。ほかはエラーにする。`object` は箱に入れるので使わない。Flutter は、型の無い差し込みを `plural` なら `num`、`select` なら `String`、ほかは `Object` にする（同じファイルの 591〜612 行目）。
- **テンプレートの差し込みを使わない訳:** 許す。
  - **許す所とエラーの境目（推奨、オーナーの確認待ち）:** 下の「診断」の「差し込みの名前か型がロケールの間で食い違う時」のエラー（XYLEM021）は、次の 3 つとする。訳が、雛形に無い名前の差し込みを使う時。訳の ARB が `@キー` に型を書き、雛形の型と違う時。同じ名前の差し込みを、雛形と訳で違う使い方（雛形で `plural`、訳で `select`）にする時。訳が雛形の差し込みを使わない時と、訳の ARB が `@キー` を書かない時は許す。理由: 生成するメソッドの引数は雛形から作るので、雛形に無い差し込みは訳のメソッドに渡せない。型と使い方が違えば、引数の型が 1 つに決まらない。`@キー` を書かない訳の差し込みは、雛形の型で読む。
- **書式を書かない数の差し込み（推奨、オーナーの確認待ち）:** `plural` の外で、数の型の差し込みを `format` なしで書いた時（`{n}`）も、`plural` の値の `{count}`（上の「書式を書かない差し込み」）と同じく、ロケールの小数の書式（`LocaleData.DecimalFormat`）で出す。上の「書式を書かない差し込み」は `plural` の値だけを書いていた。理由: ロケールの既定の数字（下の「既定の数字」。アラビア語はアラビア・インド数字）と桁区切りが、同じ文の `#` と揃う。.NET の `ToString()` は `InvariantGlobalization` のもとでロケールを見ない（§0.1）。

**数値の書式（Issue #982 の Grill でオーナーが決定）:**

差し込みの型が数で、`format` を書いた時は、その名前で `NumberFormatter`（下の「数値」）を作る。Flutter が受ける名前は 11 個である（Flutter 3.47.8 の `packages/flutter_tools/lib/src/localizations/gen_l10n_types.dart` 93〜105 行目の `_validNumberFormats`）。`optionalParameters` を受けるのはそのうち 8 個である（同じファイルの 119〜128 行目）。各名前の引数（`decimalDigits`、`name`、`symbol`、`customPattern`）は、`intl` の `NumberFormat` の引数で、`intl` は `.repos` に無いので読んでいない。下の表の「引数」の列は、数値の書式を入れる実装の 3 つ目の前に、`intl` 0.20.3 の `number_format.dart` を読んで確かめる。

| Flutter の `format` | XylemUI | 引数 |
| --- | --- | --- |
| `decimalPattern` | `NumberFormatter.Decimal(locale)` | なし |
| `decimalPatternDigits` | `NumberFormatter.Decimal(locale, options)` | `decimalDigits` を `MinimumFractionDigits` と `MaximumFractionDigits` にする |
| `percentPattern` | `NumberFormatter.Percent(locale)` | なし |
| `decimalPercentPattern` | `NumberFormatter.Percent(locale, options)` | `decimalDigits` を同じく 2 つの桁にする |
| `currency` | `NumberFormatter.Currency(locale, isoCode, options)` | `name` を `isoCode`、`decimalDigits` を 2 つの桁にする。`symbol` と `customPattern` はエラー |
| `simpleCurrency` | `NumberFormatter.Currency(locale, isoCode, options)` に `NarrowCurrencySymbol = true` を渡す | `name`、`decimalDigits` |
| `compact` | `NumberFormatter.Compact(locale, CompactStyle.Short)` | なし |
| `compactLong` | `NumberFormatter.Compact(locale, CompactStyle.Long)` | なし |
| `compactCurrency` | エラー（XylemUI に対応する書式が無い） | |
| `compactSimpleCurrency` | エラー（同じ） | |
| `scientificPattern` | エラー（同じ） | |

`NumberFormatter` に対応の無い書式（`compactCurrency`・`compactSimpleCurrency`・`scientificPattern` と、`currency` の `symbol`・`customPattern`）は、名前を挙げてビルドのエラーにする。黙ってほかの書式に落とさない。要ると分かったら、ロードマップの名前のある行で足す。`simpleCurrency` は、`Currency` の狭い記号に当てる（どちらも Issue #982 の Grill でオーナーが決定）。

- **`name` の無い通貨（Issue #982 の Grill の 6 巡目でオーナーが決定）:** `currency` と `simpleCurrency` で `name` を書かない差し込みは、エラー（下の「診断」の XYLEM022）にする。`intl` はロケールの既定の通貨を使うが、XylemUI の表はロケールの既定の通貨を持たない。黙ってほかの通貨に落とすと、利用者に違う通貨が出る。
- **表に無い `optionalParameters` の名前（同じ決定）:** エラー（XYLEM022）にする。書き間違い（`decimalDigit`）を黙って捨てると、書いた桁が効かない。

**日付の書式（Issue #982 の Grill でオーナーが決定）:**

差し込みの型が日付か時刻で、`format` を書いた時は、`DateFormatter.FromSkeleton`（下の「日付と時刻」）で作る。受ける名前は Flutter の 41 個（`gen_l10n_types.dart` 31〜73 行目の `validDateFormats`）で、下の「日付と時刻」の「スケルトン」と同じである。

- **`+` の連結（Issue #982 の Grill でオーナーが決定）:** Flutter と同じく、`format` に `+` でつないだ名前（`yMd+jm`。同じファイルの 75 行目の `_dateFormatPartsDelimiter` と 258〜260 行目）を受け、`DateFormatter.FromSkeletons` に当てる。
- **12 時間と 24 時間（同じ決定）:** `j` を含むスケルトン（`jm` など）の 12 時間と 24 時間は、窓の `Localization.Use24HourFormat` から取る。
- **`isCustomDateFormat`（同じ決定）:** Flutter の `isCustomDateFormat`（同じファイルの 238 行目。任意のパターンを書く）はエラーにする。
- **`format` の無い日付（Issue #982 の Grill の 6 巡目でオーナーが決定）:** 型が日付か時刻（`DateTime`・`DateOnly`・`TimeOnly`・`DateTimeOffset`）で `format` を書かない差し込みは、エラー（下の「診断」の XYLEM022）にする。Flutter も日付の書式を要るものとする（同じファイルの 566〜569 行目）。既定のスケルトンを黙って選ぶと、選んだスケルトンに無い欄（`yMd` なら時刻）が消える。

**生成する API:**

- **クラスの形（Issue #982 の Grill でオーナーが決定）:** Flutter と同じ形にする。抽象の基底クラス（属性の名前。例えば `AppStrings`）に、引数の無い文を `virtual` のプロパティ、引数のある文を `virtual` のメソッドとして置き、ロケールごとに子クラスを生成する。地域や文字体系のロケールの子クラスは、言語のロケールの子クラスを継ぐ（`zh-Hant` は `zh` を継ぐ。下の「子クラスの継ぎ方」）。行 LC4 の部品の文言の上書き（下の「部品の文言」の「差し替え」）は、この基底を継いで行う。Flutter の生成したコードの形は、`packages/flutter_tools/lib/src/localizations/gen_l10n_templates.dart` で確かめた（Issue #982 の Grill）。
- **不変のオブジェクトと `Use()`（Issue #910 の Grill でオーナーが決定）:** オブジェクトは不変である。`AppStrings.Use()` が、解決したロケールのオブジェクトをシグナルで返す（Flutter の `AppLocalizations.of(context)` に当たる）。差し込みのあるメッセージには、`ref NodeTextWriter` に書く版も生成する（§2.13。フレームの経路で文字列を作らないため）。
  - **1 つのオブジェクトが持つもの（推奨、オーナーの確認待ち。Issue #910 の決定の「解決したロケールのオブジェクト」の読み方）:** オブジェクトは、束（ARB のロケールの子クラス）ごとでなく、表の鍵（`Localization.Data`）の表（`LocaleData`）ごとに 1 つとする。オブジェクトは、子クラスの文と、その表の書式（`LocaleData.DecimalFormat` と、差し込みの `format` から作る書式のオブジェクト）を持つ。理由: 書式は解決したロケールの表で出す（下の「書式のロケール」。LC2 の Grill でオーナーが決定）。ARB が `zh` だけの辞書で `zh-Hant-HK` の表が解決した時、文は `zh` の束から取り、`#` と数値と日付は `zh-Hant-HK` の表で書く。束ごとのオブジェクトでは、`zh` の束のオブジェクトが 1 つの表の書式しか持てず、`zh-Hant-HK` と `zh-Hans` の表で同じ書式になる。行 LC4 で鍵に渡すもの（下の「部品の文言」の「差し替え」の「鍵に渡すもの」）も、この読み方で決まる。
  - **オブジェクトの持ち方（推奨、オーナーの確認待ち）:** 表の `LocaleData` を鍵にした `ConditionalWeakTable` に持ち、同じ表には同じオブジェクトを返す。`Use()` のシグナルも、表の鍵のシグナルごとに 1 つを `ConditionalWeakTable` に持つ。`Localization.Provide` が表のシグナルごとにロケールのシグナルを 1 つ持つ形（下の「ロケールのシグナルは表のシグナルごとに 1 つ」）と同じである。表は等しさを参照で比べる（下の「表の等しさ」）ので、同じ表のオブジェクトを作り直すことはない。行 LC3 の設計の PR の計測（下の「決める前に測ること」の 1 と 2）の手書きの辞書も、この形である。
  - **24 時間表示の届け方（推奨、オーナーの確認待ち）:** `j` を含むスケルトンの差し込み（下の「日付の書式」の「12 時間と 24 時間」）を持つ辞書では、`Use()` の `Computed` が表の鍵と 24 時間表示の鍵（`Localization.Use24HourFormat`）の 2 つを読み、オブジェクトを（表、24 時間表示）の組ごとに 1 つ持つ。書式のオブジェクトは、作った後に 24 時間表示を変えられない（`DateFormatter.FromSkeleton` の引数で決まる）ので、24 時間表示が変われば別のオブジェクトにする。下の「確保する所」の「作るのは、部品を作る時と、ロケールか 24 時間表示のシグナルが変わった時だけ」と同じである。`j` のスケルトンを持たない辞書は 24 時間表示の鍵を読まず、24 時間表示が変わっても読む所は走り直さない。どちらの辞書かは、生成器が ARB から知っている。
- **名前（Issue #982 の Grill でオーナーが決定）:** ARB の鍵は PascalCase にしてメンバーの名前にする（`itemCount` は `ItemCount`）。変えた名前がぶつかれば（`itemCount` と `ItemCount`）エラーにする。
  - **名前にできない鍵（推奨、オーナーの確認待ち）:** PascalCase にしても C# の識別子にならない鍵（`1st`、`a-b`）と、生成するメンバー（`Use`、`SupportedLocales`、`UntranslatedFor`）か辞書のクラス（`AppStrings`。C# はメンバーにクラスと同じ名前を許さない、CS0542）と同じ名前になる鍵は、どちらもエラー（下の「診断」の XYLEM017）にする。C# のキーワードはどれも小文字で始まるので、PascalCase にした名前はキーワードにならない（`class` は `Class`）。生成するメンバーと同じ名前を許すと、どちらかを隠すか、別の名前に変えることになり、ARB の鍵から名前が読めなくなる。
- **辞書に無いロケール（Issue #910 の Grill でオーナーが決定し、Issue #982 の Grill で保った）:** 投げずに雛形のロケールに落とす。Flutter の `lookupAppLocalizations` は `FlutterError` を投げるが、XylemUI は投げない。
- **束を探す順（Issue #910 の Grill でオーナーが決定）:** 解決したロケールに likelySubtags で文字体系を補い（上の「推定の手順」）、そのロケールから、地域、文字体系、言語、雛形の順に束を探す。
  - **文字体系を補う口（推奨、オーナーの確認待ち）:** 補うのは生成したコード（アプリのアセンブリ）だが、Core の文字体系の推定（`src/XylemUI.Core/Localization/LikelyScripts.cs` の `LikelyScripts.Infer`）は `internal` である。そこで、Core に公開の口を足す（例えば、文字体系を補った `Locale` を返す `Locale.WithLikelyScript()`）。生成器が束ごとに探す表を前もって書く形は採らない。表の鍵の `Locale` は、解決したロケール（OS の `zh-TW` のような、文字体系を持たないタグ）になりうる（下の「表のタグ」）ので、どのタグが来るかは生成器から見えず、実行時に補う口がやはり要る。表は Core にすでにあり（上の「費用」の文字体系だけの likelySubtags、39,146 バイト）、公開の口は表を増やさない。
- **基底のメンバーの本体（Issue #982 の Grill でオーナーが決定）:** 基底の `virtual` のメンバーは、雛形の言語（`Template`）の文を返す。ロケールごとの子クラスは、訳した文だけを上書きする。訳し漏れたメッセージは、上書きが無いので、継いだ言語の訳、それも無ければ雛形の文になる（下の「翻訳漏れ」と合う）。行 LC4 のアプリは、部品の文言の一部だけを上書きできる。Flutter の基底は本体の無い抽象のメンバーだが、LC4 の上書きのためにこの形にする。
- **子クラスの継ぎ方（Issue #982 の Grill でオーナーが決定）:** 地域や文字体系のロケール（`zh-Hant`・`pt-PT`）の子クラスは、言語のロケール（`zh`・`pt`）の子クラスを継ぎ、そのロケールにある文だけを上書きする。言語のロケールの子クラスは基底を継ぐ。訳し漏れは、言語の訳、雛形の文の順に落ち、上の「束を探す順」の地域・文字体系・言語・雛形と同じになる。言語の子クラスは継がれるので `sealed` にせず、継がれないロケールの子クラスだけを `sealed` にする。Flutter 3.47.8 の gen-l10n も、地域や文字体系の子クラスが言語のクラスを継ぐ（`packages/flutter_tools/lib/src/localizations/gen_l10n_templates.dart` の `subclassTemplate` の `extends @(baseLanguageClassName)`、`gen_l10n.dart` 1065〜1085 行目）。
- **雛形のロケールの子クラス（推奨、オーナーの確認待ち）:** 基底は `abstract`（上の「クラスの形」）なので、`Use()` が雛形のロケールと辞書に無いロケールに返すオブジェクトには、具象のクラスが要る。生成器は、雛形のロケールにも子クラス（`AppStringsEn`、`internal`）を書く。雛形の文は基底の本体にあるので、この子クラスは何も上書きしない。雛形の言語の地域や文字体系の ARB（`app_en_GB.arb`）があれば、その子クラスがこれを継ぎ、無ければ `sealed` にする（上の「子クラスの継ぎ方」）。行 LC3 の設計の PR が、下の公開の形の例をコンパイルして見つけた穴である。
- **基底のコンストラクター（推奨、オーナーの確認待ち）:** 基底は `protected AppStrings(LocaleData tables)` で、オブジェクトを作る表を受け、`protected LocaleData Tables { get; }` で子クラスと行 LC4 の上書きのクラスに見せる。オブジェクトは表ごとなので（上の「1 つのオブジェクトが持つもの」）、`#` と数値と日付を書く表は、作る時に決まる。これも、公開の形の例のコンパイルで見つけた。
- **名前空間（Issue #982 の Grill の 6 巡目でオーナーが決定）:** 属性の 1 つ目の引数に名前空間を含めて書ける（`[assembly: Messages("MyApp.Strings.AppStrings", ...)]`）。最後の `.` の前が名前空間、後ろがクラスの名前である。含めない時は、プロジェクトの `RootNamespace` にする。生成器は `build_property.RootNamespace` で読む（SDK が既定でコンパイラに見せるかは実装の 1 つ目で確かめ、見せなければ `CompilerVisibleProperty` を足す）。
- **子クラスの名前（同じ決定）:** 基底の名前の後ろに、ロケールの名前をつなぐ（`AppStringsJa`、`AppStringsZhHant`、`AppStringsPtPT`、`AppStringsEs419`）。ロケールの名前は、`CldrLocales` のプロパティの名前（下の「宣言と参照」の「名前」。タグの副タグをつないだもの）と同じ規則で作る。子クラスは `internal` で、基底と同じ名前空間に置く。
  - **どのタグから作るか（推奨、オーナーの確認待ち）:** ARB のロケール（`@@locale` かファイル名から読んだタグ）から作る。`app_zh_TW.arb` の子クラスは `AppStringsZhTW` で、当てた `CldrLocales.ZhHant`（上の「ARB のロケールと `CldrLocales`」）の名前ではない。理由: 翻訳者が書いたタグとクラスの名前が一致し、`zh_TW` と `zh_Hant` の 2 つの ARB が同じ `CldrLocales` に当たっても、クラスの名前がぶつからない。上の決定の例の `AppStringsZhHant` は、ARB が `app_zh_Hant.arb` なら、この読み方でも同じ名前になる。2 つの読み方が違う名前を作るのは、`app_zh_TW.arb` のように、ARB のタグと当てた `CldrLocales` のタグが違う時だけである。
- **書き手の版を上書きする時（Issue #982 の Grill の 6 巡目でオーナーが決定）:** LC4 の上書きのクラス（下の「部品の文言」の「差し替え」）は、差し込みのあるメッセージを上書きするなら、文字列の版と書き手の版の両方を上書きする。片方だけならビルドのエラー（下の「診断」の XYLEM140）にする。基底の書き手の版が文字列の版を呼ぶ形は、上書きしていない文まで文字列を作るので、雛形のロケールで書き手の版の確保 0（下の「確保とスレッド」の「フレームの経路」）が崩れる。
  - **調べる所（推奨、オーナーの確認待ち）:** アナライザー（`XylemUI.Analyzers`）が、辞書の基底を継ぐ C# のクラスの上書きを調べる。生成器は基底に `System.CodeDom.Compiler.GeneratedCodeAttribute`（道具の名前は `XylemUI.Generators`）を付け、アナライザーはこの属性で辞書の基底を見つける。属性はメタデータに残るので、別のアセンブリの基底も同じに見つかる。行 LC4 の上書きが継ぐ `PrimitiveStrings` は Primitives のアセンブリにあり、アプリのコンパイルから見えるのはそのシンボルと属性だけなので、アプリの生成器が調べても、手がかりはアナライザーと同じである。アプリが書いた C# のコードを調べる診断は、§2.2 の分け方ではアナライザーの番号（100 から）である。
- **生成するファイルの名前（推奨、オーナーの確認待ち）:** 辞書の基底とロケールごとの子クラスを、1 つずつ別のファイルにする。雛形のロケールの子クラス（上の「雛形のロケールの子クラス」）も別のファイルにする。ファイルの名前（生成器の hint name）は、名前空間を付けた名前で、`MyApp.AppStrings.g.cs`、`MyApp.AppStrings.En.g.cs`、`MyApp.AppStrings.Ja.g.cs` とする。hint name は 1 つのコンパイルの全部の辞書で一意でなければならないので、名前空間を付ける。訳の ARB を 1 つ直した時に、書き直すのはその子クラスのファイルだけになる。
- **書き手の版の名前（推奨、オーナーの確認待ち）:** 文字列の版と同じ名前の多重定義にし、書き手を 1 つ目の引数にする（`ItemCount(ref NodeTextWriter writer, long count)`）。`NodeTextWriter` に書く拡張（`src/XylemUI.Core/Elements/NodeTextWriter.cs` の `NodeTextWriterExtensions.Write`）も書き手を 1 つ目に取る。別の名前（`WriteItemCount`）にすると、ARB の鍵 `writeItemCount` の PascalCase とぶつかりうる名前が増える。

公開の形の例:

```csharp
// アプリが書く。名前空間を書かなければ RootNamespace
[assembly: Messages("MyApp.AppStrings", Template = "en", Directory = "l10n")]

// 生成する（名前空間は MyApp。ファイルは MyApp.AppStrings.g.cs で、ファイルの名前は推奨）
public abstract partial class AppStrings
{
    // オブジェクトを作る表を受ける（推奨、オーナーの確認待ち。上の「基底のコンストラクター」）
    protected AppStrings(LocaleData tables);

    // #・数値・日付を書く表。子クラスと行 LC4 の上書きのクラスが読む（推奨）
    protected LocaleData Tables { get; }

    // ARB のロケールの表（CldrLocales.X の並び）。WindowOptions.SupportedLocales に渡す
    public static IReadOnlyList<LocaleData> SupportedLocales { get; }

    // 解決したロケールの表のオブジェクト。辞書に無いロケールは雛形に落とす
    public static IReadOnlySignal<AppStrings> Use();

    // わざと英語に落としたメッセージの鍵（下の「翻訳漏れ」。どの辞書にも生成するのは推奨、オーナーの確認待ち）
    public static IReadOnlyList<string> UntranslatedFor(Locale locale);

    public virtual string Title { get; }                                   // 引数の無い文。本体は雛形の文
    public virtual string ItemCount(long count);                           // 引数のある文
    public virtual void ItemCount(ref NodeTextWriter writer, long count);  // 書き手に書く版（名前は推奨）
}

// 生成する（MyApp.AppStrings.En.g.cs）。雛形のロケールの子クラスで、何も上書きしない（推奨。上の「雛形のロケールの子クラス」）
internal sealed class AppStringsEn(LocaleData tables) : AppStrings(tables);

// 生成する（MyApp.AppStrings.Ja.g.cs。ファイルの名前は推奨）
internal sealed class AppStringsJa(LocaleData tables) : AppStrings(tables) { /* 訳した文だけを override */ }

// 行 LC4 の形の上書き（アプリが書く。部品の文言なら基底は PrimitiveStrings）。差し込みのある文は 2 つの版の両方を上書きする
internal sealed class ShortAppStrings(LocaleData tables) : AppStrings(tables) { /* 変えたい文だけを override */ }

// 鍵に渡すのは、表から上書きのオブジェクトを作る関数（推奨、オーナーの確認待ち。下の「部品の文言」の「差し替え」）
Func<LocaleData, AppStrings> overrides = static tables => new ShortAppStrings(tables);
```

**アセンブリをまたぐ辞書（Issue #910 の Grill でオーナーが決定）:**

Primitives の英語の辞書と、行 LC4 の翻訳のパッケージは、モジュールの初期化子での登録でつなぐ。KM2a のキーの既定と同じ形である（ホストの登録とテーマの登録も同じ形。§6.0 と §13.2）。アプリの生成器は、アプリが宣言したロケールの分だけを登録する。宣言しないロケールの訳は、参照されないので NativeAOT が落とす。行 LC2 の表と同じ形である（下の「宣言と参照」）。

登録の形は、下の「決める前に測ること」の 3 を測った後に、実装の 4 つ目（アセンブリをまたぐ辞書）の設計で決める（Issue #982 の Grill の 6 巡目でオーナーが決定）。その時に決めることが 1 つある。

- **「アプリが宣言したロケール」とは何か（推奨、オーナーの確認待ち。実装の 4 つ目の設計で決める）:** アプリの生成器から見えるのは、アプリの辞書の ARB のロケールだけである。実行時に `WindowOptions.SupportedLocales` に渡す並びは、ふつうは生成した `AppStrings.SupportedLocales` だが、生成器はそれを確かめられない。そこで、アプリの辞書の ARB のロケールを「宣言したロケール」とする案を推す。アプリが辞書を持たない時（Primitives の文言だけを使う時）に何を登録するか（英語の辞書だけか、属性で並べたロケールか）も、その設計で決める。

**診断（Issue #910 の Grill でオーナーが決定）:**

- **エラー:** 差し込みの名前か型がロケールの間で食い違う時、構文が誤っている時、上の各節でエラーと書いた時である。
- **警告:** 「ロケールが持たない複数形の区分を書いた」（英語の `few`）、「ロケールが要る区分が無い」（ポーランド語の `few`）、「雛形に無いメッセージが訳にある」の 3 つと、下の「翻訳漏れ」と、上の「ARB にあって CLDR に無いロケール」である。Flutter は前の 3 つを調べない。
- **項目と番号:** Issue #910 の Grill の準備で挙げた 16 項目を採る。番号は、行 PL1 の XYLEM008・009 と行 TH1 の XYLEM010・011 の後の XYLEM012 から振る（§2.2 の「診断の番号」）。
- **一覧と番号（推奨、オーナーの確認待ち）:** 下の表を推す。表は、この節の各所でエラーや警告と書いた条件から組んだ。Issue #910 の 16 項目そのものとは、まだ突き合わせていない。違う所があれば、オーナーが #910 の一覧と比べて決める。「決まっていること」の列は、条件と重さを設計が決めている時にその所を挙げ、組み分けと番号はどの行も推奨である。

  | 番号 | 重さ | 条件 | メッセージが挙げるもの | 決まっていること |
  | --- | --- | --- | --- | --- |
  | XYLEM012 | Error | ARB を読めない（JSON の誤り、メッセージの値が文字列でない、`@キー` の欄の形の誤り、`@@x-xylem-untranslated` の値が文字列の配列でない） | ファイル、行と桁 | 推奨（オーナーの確認待ち。最後の 1 つは上の「独自の属性」） |
  | XYLEM013 | Error | ARB のロケールが無い（`@@locale` もファイル名の後ろも無い）、タグの形が誤っている、`@@locale` とファイル名の後ろが食い違う | ファイル、読んだタグ | 食い違いは上の「ARB のロケール」。無い時は推奨（同じ所） |
  | XYLEM014 | Error | 1 つの辞書に、同じロケールの ARB が 2 つある | ロケール、2 つのファイル | 推奨（上の「1 つの辞書に同じロケールの ARB が 2 つある時」） |
  | XYLEM015 | Error | 地域か文字体系のファイルに、同じ言語だけのファイルが無い | ファイル、要る言語 | 上の「ARB のロケール」 |
  | XYLEM016 | Error | 属性の誤り（名前が識別子でない、`Template` のタグが誤っている、`Directory` に ARB が無い、`Template` の ARB が無い、2 つの辞書が同じ名前） | 属性の引数 | 推奨（上の「辞書の ARB が無い時」） |
  | XYLEM017 | Error | 鍵からメンバーの名前を作れない（識別子にならない、生成するメンバーか辞書のクラスと同じ名前）、または 2 つの鍵が同じ名前になる | 鍵、作った名前 | 衝突は上の「名前」。ほかは推奨（上の「名前にできない鍵」） |
  | XYLEM018 | Error | 構文の誤り（括弧の対、閉じない引用、`plural`・`select`・`selectordinal` に `other` が無い、`=N` の中の空白、同じ選択肢が 2 つ） | 鍵、ロケール、文の中の位置 | 構文の誤りは下の「エラー」、閉じない引用は上の「閉じない引用」。項目の分け方は推奨 |
  | XYLEM019 | Error | 未知の語（`choice`・`number`・`date` などと、文の中に書いた ICU の書式） | 鍵、語 | 上の「書式の指定」 |
  | XYLEM020 | Error | 差し込みの型が対応表に無いか、その使い方に使えない（`plural` に `string`・`double`、`selectordinal` に `decimal`、型を書かない差し込みを `plural`・`select` の外で使う） | 鍵、差し込み、型 | 上の「差し込みの型」 |
  | XYLEM021 | Error | 差し込みの名前か型か使い方が、ロケールの間で食い違う | 鍵、ロケール、差し込み | 下の「エラー」。境目は推奨（上の「許す所とエラーの境目」） |
  | XYLEM022 | Error | 書式に対応が無いか誤っている（数値の 3 つの名前、`currency` の `symbol`・`customPattern`、知らない名前、`isCustomDateFormat`、`name` の無い通貨、表に無い `optionalParameters`、`format` の無い日付） | 鍵、差し込み、書式の名前 | 上の「数値の書式」と「日付の書式」（最後の 3 つは Issue #982 の Grill の 6 巡目） |
  | XYLEM023 | Warning | ロケールが持たない複数形の区分を書いた（英語の `few`） | 鍵、ロケール、区分 | 下の「警告」 |
  | XYLEM024 | Warning | ロケールが要る区分が無い（ポーランド語の `few`） | 鍵、ロケール、区分 | 下の「警告」 |
  | XYLEM025 | Warning | 雛形に無いメッセージが訳にある。`@@x-xylem-untranslated` が雛形に無い鍵を挙げた時も含める | 鍵、ロケール | 前半は下の「警告」。後半は推奨 |
  | XYLEM026 | Warning | 翻訳漏れ（訳に無く、`@@x-xylem-untranslated` にも無い） | 鍵、ロケール | 下の「翻訳漏れ」 |
  | XYLEM027 | Warning | ARB のロケールが CLDR の表の組に当たらない | ロケール | 上の「ARB のロケールと `CldrLocales`」 |
  | XYLEM140 | Error | LC4 の上書きのクラスが、差し込みのあるメッセージの文字列の版と書き手の版の片方だけを上書きした | クラス、メンバー | エラーにすることは上の「書き手の版を上書きする時」。アナライザーが調べることと番号は推奨（上の「調べる所」） |

  XYLEM140 は、ARB でなく C# のクラスを調べるので、16 項目の外である。アプリの C# のコードを調べるので、アナライザーの番号（100 から。§2.2）の、メッセージの辞書の組の 14x の最初にする（推奨、オーナーの確認待ち）。`@@x-xylem-untranslated` が、そのロケールで訳した鍵を挙げた時は、害が無いので警告しない（推奨、オーナーの確認待ち）。
- **区分の一覧（Issue #982 の Grill でオーナーが決定）:** 上の区分の警告のために、ロケールごとの複数形と序数の区分の一覧を、`tools/CldrTableGen` が `XylemUI.Generators` にも書く。書いたファイルはコミットする。テストで、Core の `PluralRules` が返しうる区分と一致することを確かめる（下の「複数形」の「LC3 との関係」）。

**翻訳漏れ:**

あるロケールにメッセージが無い時は、そのロケールの子クラスがメンバーを上書きしないので、継いだ言語の子クラスの訳、それも無ければ基底の雛形の文になる（上の「基底のメンバーの本体」と「子クラスの継ぎ方」）。生成器はこれをビルドの警告にする。Flutter も雛形の文でメソッドを生成し、漏れを数えて報告する（`packages/flutter_tools/lib/src/localizations/gen_l10n.dart` 1033〜1038 行目）。このリポジトリは警告をエラーにするので（`engineering` の規則）、フレームワーク自身の翻訳では漏れがビルドを止める。わざと英語に落とすメッセージは、上の `@@x-xylem-untranslated` に書けば警告にしない（Issue #910 の Grill でオーナーが決定）。G1 の一覧は、生成したコード（`PrimitiveStrings.UntranslatedFor(Locale)`）から読む（下の「部品の文言」）。

- **`UntranslatedFor` を持つ辞書（推奨、オーナーの確認待ち）:** `UntranslatedFor` は、`PrimitiveStrings` だけでなく、どの辞書にも生成する（上の「公開の形の例」の `AppStrings.UntranslatedFor`）。生成器は 1 つで、`PrimitiveStrings` もアプリの辞書と同じ属性で宣言するので、辞書の名前で分ける理由が無い。アプリも、自分の翻訳の進み具合を同じ口から読める。返すのは、そのロケールの ARB が `@@x-xylem-untranslated` に挙げた鍵で、ARB の順のままである。呼ばないアプリでは一覧が参照されないので、NativeAOT が落とすはずである。落ちることは、実装の 1 つ目が ILC のマップファイルで確かめる。

**決める前に測ること（Issue #910 の Grill でオーナーが決定。3 の時期は Issue #982 の Grill の 6 巡目でオーナーが改めた）:**

次の 3 つを測り、数を設計に書く。1 と 2 は上の「生成する API」を、3 は上の「アセンブリをまたぐ辞書」の登録の形を確かめる。

1 と 2 は、行 LC3 の設計の PR で測る。場面は `benchmarks/XylemUI.E2E` の `messages-switch` と `messages-plural`（`MessagesCost.cs`）で、窓を開かない（描かない target の木）。辞書は、生成するコードの代わりに手で書いた。抽象の基底が雛形の文を返す `virtual` のメンバーを持ち、`ja` の子クラスが上書きし、表ごとに 1 つの不変のオブジェクトを `Use()` のシグナルで返す（上の「不変のオブジェクトと `Use()`」）。生成器はメッセージごとに `virtual` のメンバーを 1 つ書くが、手書きの辞書は、番号を取る `virtual` のメソッド 1 つで 1,000 のメッセージを持つ。1 回の読みはどちらも仮想呼び出し 1 回で、手書きの辞書は配列から文字列を読み、生成したコードは文字列の定数を返す。この差は、行 LC3 の実装の 1 つ目が生成したコードで 1 と 2 を測り直して確かめる（`docs/roadmap.md` の行 LC3 の (1)）。受け入れは NativeAOT の Release の数で見る（`bench` の規則）。

「生成する API」のうち、クラスの形、基底のメンバーの本体、子クラスの継ぎ方は Issue #982 の Grill で、`Use()` が返す不変のオブジェクトと書き手の版は Issue #910 の Grill で、1 と 2 の数より先に決まった。1 と 2 は、それらの決定を確かめる。数が下の条件に合わなければ、その決定を開き直してオーナーに持ち帰る。下の 1 と 2 の条件（1 フレームの予算と 0 バイト）は、推奨（オーナーの確認待ち）である。条件は、数と同じ行 LC3 の設計の PR で書いたので、数より先に書いたとは示せない。下の結果は、この条件に照らした読みで、決定のままにするかは、オーナーが条件と一緒に決める。

場面を流す前の見込み（`bench` の規則。`MessagesCost.cs` の頭の注釈）は次のとおりである。1 の切り替えは、1,000 個の葉の文字の形と組版をし直すので、葉 1 個に 1〜15 µs（行 S8b の文字の 1 行は、ループで 1.35 µs、フレームの最初の呼び出しで約 15 µs）、合わせて 2〜20 ms。2 の文字列の版は、葉ごと・フレームごとに約 40〜50 バイトの文字列（`"1,234 items"`）を確保し、書き手の版は 0 バイト。2 つの版の時間の差は、葉の組版よりずっと小さい。

1. **ロケールの切り替え（場面 `messages-switch`）:** 訳した文字の葉が 1,000 個ある木で、表の鍵を `en` と `ja` で交互に替えたフレーム。最初の切り替えと、20 回の後の 200 回の系列、1 フレームの確保、変化の無いフレームを測り、切り替えのたびに 1,000 個のメッセージが読まれたことを数える（読まれなければ場面が止まる）。確かめるのは、切り替えで `Use()` のオブジェクトを丸ごと替える形（上の「不変のオブジェクトと `Use()`」）である。切り替えのフレームの CPU の時間の p95 が、§11.3 の 1 フレームの予算（60 Hz で 16.6 ms、120 Hz で 8.33 ms）に収まれば、この形のままにする。収まらなければ、利用者が頼んだ切り替えで 1 フレーム落ちる。その時は時間を、メッセージを読む所と、葉の文字の形と組版とに分けて測る。読む所が目立てば、オブジェクトを丸ごと替える形を開き直す。形と組版が目立てば、`Use()` の形でなく、文字の葉の組版の行の問題として Issue にする。GPU の描画と Present も同じ予算に入る（§11.3）が、場面は描かないので、CPU の時間が収まっても、フレームが収まったとまでは言えない。変化の無いフレームは 0 バイトでなければならない（§11.3）。
2. **複数形の文字の割り当て（場面 `messages-plural`）:** 毎フレーム変わる数を `one {# item} other {# items}` の文で、文字列の版（`Elements.Text(Func<string>)`）と書き手の版（`Elements.Text(TextBuilder)`）に書く。葉は 1 個と 100 個で、それぞれ 1,000 フレームの時間の系列と 1 フレームの確保を測り、書いた数を数える。確かめるのは、差し込みのあるメッセージに書き手の版を生成する決定（上の「不変のオブジェクトと `Use()`」）である。書き手の版が 0 バイトで、文字列の版が葉ごと・フレームごとに文字列を確保すれば、書き手の版を生成する理由（フレームの経路で確保しない、§11.3）が数で立ち、決定のままにする。書き手の版も確保するなら、確保の元を突き止める。元が生成するメソッドの形にあれば、書き手の版の形を開き直す。

**1 と 2 の結果（2026-11-29、NativeAOT の Release、論理プロセッサ 2 に固定、各 3 回。記録は `docs/benchmarks/lc3-messages.md`）:**

- **1:** 切り替えのフレーム（`Tables.Set` と `RunFrame`。CPU だけ）は、各回 200 回の p50 が 7.35〜7.59 ms、p95 が 8.67〜8.97 ms、p99 が 9.03〜12.24 ms、最大が 9.46〜16.23 ms だった。最初の切り替えは 7.08〜7.34 ms で、見込みの 2〜20 ms の内にある。p95 は、3 回とも 60 Hz の予算（16.6 ms）に収まり、120 Hz の予算（8.33 ms）には収まらなかった。上の条件では、120 Hz の時は時間をメッセージを読む所と文字の形と組版とに分けて測る側になる。系列は `en` への切り替えと `ja` への切り替えを 1 つにまとめたもので、向きごとの数は出していない。2 回目の最大 16.23 ms と p99 12.24 ms は、何がその切り替えを長くしたかを分けていない。切り替えのフレームの確保は 0 バイト、変化の無いフレーム（p50 0.1 µs）も 0 バイトで、どの切り替えでも 1,000 個のメッセージが読まれた。
- **2:** 確保は 3 回とも同じ値だった。書き手の版は、1,000 フレームのうち 2 フレームが確保し（合わせて 11,160 バイト。大きい方が 7,528 バイトなので、もう 1 つは 3,632 バイト）、残りの 998 フレームは 0 バイトだった。葉が 1 個でも 100 個でも同じである。文字列の版は、どのフレームも確保した。1 フレームの平均は、葉 1 個で 59.16 バイト、葉 100 個で 4,811.16 バイトで、葉 1 個・1 フレームに 48 バイトの文字列（見込みの 40〜50 バイトの内）と、書き手の版と同じ 11.16 バイト（11,160 バイト ÷ 1,000 フレーム）の和に当たる。文字列の版の 1 フレームの最大（7,576 と 12,328 バイト）も、7,528 バイトにそのフレームの文字列（48 と 4,800 バイト）を足した値である。2 フレームの確保の元は、まだ突き止めていない。上の条件（書き手の版も確保するなら、確保の元を突き止める）のとおり、元が分かるまで、書き手の版を生成する決定を数で確かめたとは書かない。

3. **アセンブリをまたぐ辞書の大きさ:** 116 ロケールすべてを登録した時と、宣言したロケールだけを登録した時で、NativeAOT の実行ファイルの大きさを比べる。訳のデータには、Flutter の material の 150 メッセージを代わりに使う。測るのは、実装の 4 つ目（アセンブリをまたぐ辞書）の前で、登録の形はその後に決める（Issue #982 の Grill の 6 巡目でオーナーが決定）。116 個 × 150 メッセージの、生成したのと同じ形のコードは、実装の 1〜3 つ目の生成器で Flutter 3.47.8 の `packages/flutter_localizations/lib/src/l10n/material_*.arb` を変換して作る（同じ決定）。手書きの代わりでなく、測る対象そのもの（生成したコード）の大きさになる。3 が確かめるのは登録の形（上の「アセンブリをまたぐ辞書」）だけで、生成する API の形は 1 と 2 で確かめる。そのため、「決める前に」の順は、登録の形について守る。

**書式（数値と日付）:**

- **書式のロケール（LC2 の Grill でオーナーが決定、Issue #853）:** 書式は、メッセージと同じ 1 つのロケール（解決したロケール）で出す。OS の地域の書式のロケール（Windows の `GetUserDefaultLocaleName`）は、2 つ目のロケールとしては持たない。持つと、アプリが宣言していないロケールの表まで要るようになり、宣言したロケールの表だけをバイナリに残す形（下の「表の持ち方」）と合わない。英語の表示で日本の地域設定、という利用者には、日付が英語圏の形で出る。
  - **OS から取るのは、24 時間表示かどうかだけである。** 別の値として持ち、時刻の表示にだけ使う。Flutter と同じ形である。Flutter は、言語は UI の言語の一覧だけを読み、地域設定からは、時刻の書式に `H` があるかだけを取り出し（Flutter 3.47.8 の `engine/src/flutter/shell/platform/windows/system_utils.cc` 101〜115 行目の `GetUserTimeFormat` と `Prefer24HourTime`）、`alwaysUse24HourFormat` として渡して（`engine/src/flutter/lib/ui/platform_dispatcher.dart` 1124〜1128 行目）、時刻の書式にだけ使う（`packages/flutter_localizations/lib/src/material_localizations.dart` 442〜447 行目）。XylemUI は、短い時刻の書式（`LOCALE_SSHORTTIME`）から読む（Issue #906 でオーナーが決定）。鍵が決めるのは短い時刻（`"jm"`）の形で、利用者は短い時刻を `HH:mm`、長い時刻を `h:mm:ss tt` にできるからである。Microsoft の「LOCALE_SSHORTTIME」の頁は、この値を「Windows 7 and later: Short time formatting string for the locale」とし、ふつうは長い時刻の書式から秒（"ss"）を除いて作る（"typically derived by removing the "ss" (seconds) value from the long time format pattern"）と書く（2026-11-21 に原文を確かめた）。同じ頁は、この値がセミコロンで区切った複数の書式を持ちうるとし、使うのは最初の値だと書く（"This constant can specify multiple formats in a semicolon-delimited list. However, the preferred short time format should be the first value listed."）。XylemUI は、最初の `;` の前の書式だけを読む（`h:mm tt;HH:mm` は 12 時間の書式）。単一引用符の中の `;` は、下の引用符の読み方のとおり文字で、区切りではない。Flutter 3.47.8 は長い時刻の書式（`LOCALE_STIMEFORMAT`）を読む（`system_utils.cc` 101〜115 行目）が、XylemUI は意図して変える。また、Flutter の `GetUserTimeFormat` は、`GetLocaleInfoEx` が書いた長さを使わず、100 文字のバッファの全部を文字列にするので、終わりの NUL の後ろの中身に `H` があると誤って 24 時間表示と読む。XylemUI は、戻り値の長さまでで切る（PR #854 のレビュー）。また、単一引用符で囲んだ文字は数えない（Issue #906 でオーナーが決定）。Microsoft の「Hour, Minute, and Second Format Pictures」は、単一引用符で囲んだ文字はそのまま表示し、引用符そのものは引用符を 2 つ続けて書く（`'abc''bar'` は `abc'bar`）と書き、`GetTimeFormatEx` の説明も、引用符で囲んだ文字は変えずに出すと書く。そのため `h'H'mm` は 12 時間の書式である。Flutter の `Prefer24HourTime`（`system_utils.cc` 113〜115 行目の `time_format.find(L"H")`）も、Avalonia 12.1.4 の `TimePicker`（`src/Avalonia.Controls/DateTimePickers/TimePicker.cs` 101〜102 行目の `timePattern.IndexOf("H")`）も、引用符の中の `H` を数えるが、XylemUI は意図して変える。引用符を開いて閉じない書式の扱いは、どちらの文書も書いていない（`GetTimeFormatEx` は、誤った書式でも誤りを返さず、できるだけの文字列を作るとだけ書く）。XylemUI は、閉じない引用符の後ろを終わりまで引用の中として読み、`H` を数えない。24 時間表示かどうかの値はシグナルにし、ほかの設定（文字の描き方、動きを減らす設定、言語の一覧）と同じく、`WM_SETTINGCHANGE` のたびに読み直す（PR #854 でオーナーが決定）。地域の設定を変えると、`lParam` が "intl" の `WM_SETTINGCHANGE` が届く（上の「OS の変更」）。Avalonia は .NET の地域のカルチャで整形するが、XylemUI はカルチャを使わない（§0.1）。
- **既定の数字（LC2 の Grill の 2 巡目でオーナーが決定、Issue #860）:** 数字は、CLDR がそのロケールの既定とする数字で出す（アラビア語ならアラビア・インド数字）。Flutter の日付のデータも、アラビア語とペルシャ語で固有の数字を持つ（`packages/flutter_localizations/lib/src/l10n/generated_date_localizations.dart` 334・3639 行目の `ZERODIGIT`）。ロケールの `-u-nu-` で上書きする口は持たない（上の「値」）。
- **表の持ち方（CLDR のスパイク（PR #870）の後でオーナーが決定）:** パッケージは CLDR の全部のロケールの表を持つ。アプリは宣言したロケールだけを参照し、参照しないロケールの表は NativeAOT が落とす。測り方を決めたのは LC2 の Grill の 2 巡目である（Issue #860）。spike（Issue #862、記録は `docs/benchmarks/lc2-cldr-size.md`）は、宣言したロケールの分だけをソースに入れる形と、420 個の全部を入れて宣言したロケールだけを参照する形を比べた。ロケール 1 個でも 10 個でも、2 つの形の実行ファイルは 1 バイトも違わなかった。ILC のマップファイルで数えたデータの増分も、参照したロケールの生のデータの大きさと一致した。複数形・数値・日付の 3 つの表は、10 個で約 28 KB（108,544 − 80,384 バイト）、420 個の全部で 613,376 バイト（693,760 − 80,384）である。Flutter は、日付のデータを 98 ロケールの全部について持つ（同じファイルの 13 行目の `dateSymbols` の表）。
- **並べ替え（同じ Grill）:** 文字列の並べ替えと比較は Ordinal のままにする（§0.1）。ロケールに合わせた並べ替え（CLDR の照合の表）は、行 LC2 の範囲（複数形、数値、日付）と独立で、表が大きいので、ロードマップの行 CL1 に分ける。zed は、数字の並びを数として比べ、ほかの文字は大文字と小文字を区別せずに比べる自然順を持つ（zed v1.25.3 の `crates/util/src/paths.rs` 960〜966 行目の `natural_sort` の説明）。Avalonia の `AutoCompleteBox` は、候補の絞り込み（並べ替えではない）で、カルチャで比べる形と Ordinal で比べる形の両方を持ち、使う側が選ぶ（Avalonia 12.1.4 の `src/Avalonia.Controls/AutoCompleteBox/AutoCompleteBox.cs` 1845〜1849・1896〜1899 行目の `StringComparison.CurrentCulture`。PR #854 のレビュー）。Avalonia の並べ替えそのもの（`DataGrid` など）と、Flutter に並べ替えの仕組みが無いことは、まだ読んでいない。行 CL1 の Grill で読む。
- **出所:** CLDR から作った表をパッケージに入れ、アプリのバイナリには、アプリが参照したロケールの分だけが残る（上の「表の持ち方」）。どの OS でも同じ結果になる。Flutter も `package:intl` のデータをアプリに入れている（`packages/flutter_localizations/pubspec.yaml` 16 行目、`lib/src/material_localizations.dart` 197 行目の `dateSymbols.FIRSTDAYOFWEEK`）。
- **範囲:**
  - 複数形と序数の規則（区分は `zero`・`one`・`two`・`few`・`many`・`other`。LDML 第 3 部「Language Plural Rules」）
  - 数値: 小数、百分率、通貨、短縮（1.2万、1.2K）
  - 数値の解析（行 B9 の数値の欄が使う。LC2 の Grill の 3 巡目でオーナーが決定、Issue #863）
  - 日付と時刻: Flutter の `DateFormat` と同じスケルトンの組、月・曜日・午前と午後の名前、週の始まり
  - 短い日付の解析（B12 の日付の入力欄が使う）
  - 期間の書式、日付と時刻をつなぐパターン、日時の文字の解析、最初の週の最小の日数と週の番号、週末の曜日、通貨の記号、時間帯のスケルトンの GMT からの差（下の「範囲に足したもの」。Issue #880 の Grill でオーナーが決定）
  - 地域から文字体系を補う表（上の「解決」）
- **暦:** グレゴリオ暦だけ。Flutter の `intl` も Avalonia の Calendar（`src/Avalonia.Controls/Calendar/DateTimeHelper.cs` 84〜107 行目）も、グレゴリオ暦だけで描く。
- **費用:** spike の計測（`docs/benchmarks/lc2-cldr-size.md`、CLDR 49.0.0、NativeAOT の Release、win-x64）で、実行ファイルの増分は、複数形・数値・日付の 3 つの表がロケール 1 個で 2,560 バイト（82,944 − 80,384）、10 個で約 28 KB、420 個で 613,376 バイトである。likelySubtags は、全部の値の表（7,868 件）なら、ロケールの数に依らず 80,384 バイトである。実装は文字体系だけに縮めた表（7,405 件）を入れ、データは 37,505 バイト、引くコードなどを合わせて 39,146 バイトである（同じ記録の「文字体系だけの likelySubtags」、PR #936）。spike が入れなかったもののうち、期間の書式と通貨の記号は実装の前に測り（下の「実装の前に測ること」）、週末の曜日、`gmtFormat`、表を読んで整形するコードは、実装の PR が同じ方法で測って書く。

**表の作り方:**

- **ツール:** `tools/CldrTableGen`（C# のコンソール。LC1 の `tools/LanguageSubtagGen` と同じ扱い）が、cldr-json の json-full の zip を展開せずに読み、表の C# を `src/XylemUI.Core/Localization/Cldr/` に書く。生成したコードはリポジトリに置き、ゲート（`./build.ps1`）はツールを走らせない。
- **CLDR の版:** 49.0.0 に固定する（`cldr-49.0.0-json-full.zip`、SHA-256 `3B1F5D684D29C541D3ACF91FE834B3FE36AE0F34775E3EE50E93558BF14CA174`、spike と同じ）。版、URL、SHA-256 は、`tools/UnicodeTableGen` の UCD と同じく `vendor/versions.lock` に 1 行で書く。ツールは zip の SHA-256 を確かめ、合わなければ止まる。生成したファイルの先頭に、版、SHA-256、Unicode のライセンスの表示（§9）を書く。版を上げる時は、ツールを走らせ直す PR を出し、ロケールの数と、10 個と全部の時の増分を書く。
- **ロケールの組（Issue #880 の Grill でオーナーが決定）:** CLDR の `coverageLevels.json` で網羅の水準が modern のロケールのうち、数値と日付の両方のファイルを持つもの（CLDR 49 で 420 個）と、`root`（CLDR の根のロケール）と、行 LC4 の 82 言語（Flutter 3.47.8 の `packages/flutter_localizations/lib/src/l10n/generated_material_localizations.dart` 46518〜46601 行目の `kMaterialSupportedLanguages`）のうち 420 個に無いものである。spike の 420 個の言語と比べると、82 言語のうち `bo`、`gsw`、`nb`、`tl`、`ug` の 5 つが無かった。cldr-json 49.0.0 で確かめたことは、次のとおりである（PR #884 のレビュー）。
  - **`nb`、`bo`、`gsw`、`ug`:** どれも `cldr-numbers-full/main/<言語>/numbers.json` と `cldr-dates-full/main/<言語>/ca-gregorian.json` を持つ。ツールは、この 4 つを、ほかのロケールと同じく自分のデータから作る（`CldrLocales.Nb` など）。`nb` の親は `no` である（`parentLocales.json`）が、json-full のファイルは親から受け継ぐ値を全部持つので、`nb` の表はそれだけで足りる。
  - **`tl`:** 数値と日付のファイルを持たない。`cldr-core/supplemental/aliases.json` の `languageAlias` が `tl` を `fil` に読み替える（理由は legacy）。LC1 の `Locale` は IANA の登録簿だけで読み替え、`tl` は登録簿で廃止されていないので、OS の `tl-PH` は `tl` のままで、`fil` の表の `Locale` と一致しない。そこでツールは、`CldrLocales.Tl` を、`fil` の表に `tl` のタグを付けた入口として書く。別名の入口が要るのは、82 言語のうち `tl` だけである。
  - **変種を持つロケールは入れない（PR #884 のレビューの後、Issue #880 の Grill でオーナーが決定）:** 420 個のうち、タグに変種を持つのは `be-tarask`、`ca-ES-valencia`、`el-polyton` の 3 つである（spike の `manifest.json` の一覧から数えた）。`Locale` は変種を読んで捨てる（上の「値」）ので、この 3 つの表は `be`、`ca-ES`、`el` の表と見分けられない。そこで組から外す。OS のタグ `ca-ES-valencia` は `ca-ES` として読まれ、上の「解決」で `ca` などの宣言したロケールに解決する（`be-tarask` は `be`、`el-polyton` は `el`）。
  - **数:** 表は、420 − 3 = 417 個と 4 つの言語の 421 個と `root` である。`CldrLocales` の入口は、421 個の表と `tl` の 422 個で、`root` は `LocaleData.Root` である。420 と 3 は spike の一覧から数えた値である。4 つの言語が数値と日付のファイルを持ち、変種を持たないことは、cldr-json 49.0.0 で確かめた事実（PR #884 のレビュー）による。ツールは、この数を数えて出力に書き、テストが固定する。spike の 420 個に、`root` と、この 4 つと、`tl` の入口は入っていないので、その大きさは実装の PR が測る。json-full の `availableLocales.json` の modern の一覧は空なので、`coverageLevels.json` を使う（spike で確かめた）。json-full のロケールのファイルは、親から受け継ぐ値を全部持つので、1 つのロケールの表はそれだけで足りる。
- **ロケールごとの値を決める地域:** 週の始まりと、12 時間か 24 時間かの既定は、CLDR では地域ごとの値（`weekData`、`timeData`）である。ツールは、ロケールのタグに地域が無ければ、上の推定で補った地域で引く（`ja` は `JP`）。`timeData` は、言語と地域の組を先に引く（下の「`timeData` の引き方」）。実行時には引かない。UTS #35 第 1 部の「Region-Priority Inheritance」も、週の値のような地域ごとの値について、地域の無いロケールを likely subtags で補ってから引くと書く（"If, after performing step 1, the locale is missing the region subtag (language or language_script), the region subtag should be filled in from likely subtags data."）。
  - **`weekData` に無い地域:** `001`（世界）の値を使う（`es-419` の週は月曜から）。第 4 部の「Week Data」は "For most elements, the default is provided by the element with territories="001"" と書く。
  - **`root` の週（PR #925 でオーナーが決定）:** `root`（`LocaleData.Root`）は、地域 `001` の値を持つ。CLDR 49 では、月曜始まり、最小の日数 1、週末は土曜から日曜である。上の「Region-Priority Inheritance」の手順をそのまま `und` に当てると、`und` の likely subtags は `en-Latn-US` なので、地域は `US`（日曜始まり）になる。`root` は、特定の言語と地域を指さない表なので、推定で米国の値を選ばず、データが世界に与える値にする。spike（Issue #887）も `001` で数えた。
- **スケルトンの書式:** Flutter のスケルトン 41 個（`packages/flutter_tools/lib/src/localizations/gen_l10n_types.dart` 31〜73 行目の `validDateFormats`）の書式をロケールごとに出す。`j` を含む 7 個は、言語と地域の既定（`timeData` の `_preferred`。下の「`timeData` の引き方」）の書式を持ち、24 時間の書式がそれと違う時だけ、24 時間の書式も持つ（Issue #906 でオーナーが決定）。既定が 24 時間の地域（`ja`）の 12 時間の書式は、どの API からも届かない（下の「12 時間か 24 時間か」）ので持たない。CLDR の `availableFormats` に無いスケルトン（spike では 20,160 個のうち 5,650 個）は、UTS #35 第 4 部の「Matching Skeletons」の手順で、近いスケルトンから作る。spike は長さの近い書式で埋めただけである。
  - **近さと長さ合わせ:** ICU の `DateTimePatternGenerator` の値に従う。2026-11-21 に、ICU の main の `icu4c/source/i18n/dtptngen.cpp`・`dtptngen_impl.h` と、CLDR 49 の版の UTS #35 第 4 部（tr35-dates）を読んで確かめた。書式の骨格が要求に無い欄を持てば 0x10000（`EXTRA_FIELD`）、要求の欄を持たなければ 0x1000（`MISSING_FIELD`）を距離に足す。欄の種類が同じで形が違えば近く、`MMM` と `MMMM` の差は 1、`v` と `z` の差は 0x20 である。選んだ書式の欄の長さは要求に合わせる。要求の `E` が 1 文字か 2 文字なら、3 文字と見なす（ICU の `adjustFieldTypes` の「1-3 for E are equivalent to 3」。Issue #906 でオーナーが決定）。CLDR 49 の `nb`・`nn`・`no` の `availableFormats` は `E` を `cccccc`（短い名前）とするので、`E` は略した名前の `ccc`（`tir.`）になる。ほかのロケールの `E`（1,726 か所）は `EEE` になり、書く文字は変わらない。ただし時・分・秒の長さは合わせない。`availableFormats` の項目（骨格を与えられた項目）では、骨格の欄がすでに要求の長さの時と、パターンの欄と要求の欄で数字の形と文字の形が違う時も合わせない（`ja` の `LLLL` は `M月` のまま）。標準の書式と canonical items は骨格を与えられていないので、ICU と同じく、この 2 つの例外を当てない。要求の年が 2 桁でなければ、2 桁の年の骨格（`en` の `yyMMMd`）は候補にしない（ICU の main の `yearLengthIsCompatible`。ICU 78 には無く、CLDR 49 の出力はどちらでも同じ）。骨格の無い記号（`GyQMwWEDFdaHmsSv`）は、その記号だけの書式として足す（ICU の canonical items。`dtptngen.cpp` 140〜145 行目の `Canonical_Items`。`QQQ`・`m`・`s` はこれで決まる）。
  - **ロケールの標準の書式（Issue #906 でオーナーが決定）:** `ca-gregorian.json` の `dateFormats` と `timeFormats`（full・long・medium・short の 8 個）も候補に入れる。ICU の `DateTimePatternGenerator::addICUPatterns` と同じである。パターンの欄から骨格を作り（`EEEE d MMMM, y` は `yMMMMEEEEd`）、ICU と同じ順と衝突の規則で足す。ICU は、canonical items、標準の書式（時刻の 4 つ、日付の 4 つの順）、`availableFormats`（ロケールの資源の表なので、骨格のバイトの順）の順に足す。標準の書式は、同じ基の骨格（base skeleton）の項目が先にあれば足さない。`availableFormats` の項目は、基と、欄ごとの形がどちらも同じ項目を、その場で置き換える（ICU の `PatternMap::getDuplicateElem`）。基が同じでも形の違う標準の書式（`d` と `dd` など）は残る。基の骨格は、ICU の `DateTimeMatcher::set` の `baseOriginal` と同じく、欄ごとにその形の最短の長さで記号を並べたものである（`M` と `MM` は同じ基、`MMM` と `MMMM` は別の基）。欄の表に無い記号を持つパターンと、同じ種類の欄を 2 つ持つパターンは足さない。標準の書式を入れる前の版（PR #951 の 1 回目のレビューの前の `13f74a8`。同じ距離を、長さを合わせた後のパターンの近さで選んでいた）と比べると、CLDR 49 の 57 か所（54 ロケールの `yMMMMEEEEd`、`gsw`・`kk-Arab`・`ug` の `yMMMMd`。56 ロケール）が変わり、ICU と同じになる。標準の書式が無いまま ICU の順で選ぶと、`ky` と 11 の `pt` のロケールの `yMMMMEEEEd` が数字だけの `EEEE, d/MM/y` になるので、その形と比べると 68 か所、67 ロケールである（`ha` の `yMMMMEEEEd` は `EEEE d MMMM, y`、`gsw` の `yMMMMd` は `d. MMMM y`）。
  - **同じ距離（Issue #906 でオーナーが決定）:** 距離の同じ書式が 2 つ以上あれば、ICU と同じく、先に見つけた書式を選ぶ。順は ICU の `PatternMap` をたどる順で、基の骨格の最初の文字（`A`〜`Z`、`a`〜`z`）ごとに、足した順である（`DateTimePatternGenerator::getBestRaw`）。前の決定（長さを合わせた後のパターンが要求に近いものを先にし、次に骨格の序数順）は、標準の書式を候補に入れる前は、`pt-PT` など 11 ロケールの `yMMMMEEEEd` を数字の月（`EEEE, d/MM/y`）にしないために入れた。標準の書式を入れた後は、その書式が距離 0 で選ばれる。生成し直して 20,256 か所（422 の表、41 の骨格と 24 時間の 7）を比べると、ICU の順でも前の規則でも、選ぶ書式は同じだった（PR #951 のレビューの計算と、2 つの規則で生成した表の比べ）。`ja` と `ko` の `MMMMEEEEd` は `M月d日EEEE` で、Flutter の `intl` のデータと同じである。
  - **午前と午後の欄の記号（Issue #906 でオーナーが決定）:** 年・月・曜日と時は、書式のパターンの記号を残す。午前と午後の欄（`a`・`b`・`B`）と時間帯の欄（`z`・`v`）は、要求の記号にする。ICU の `adjustFieldTypes`（`dtptngen.cpp`）と同じである。`j` は午前と午後の欄 `a` を要求するので、`zh-Hant` の `Bh:mm` は `ah:mm` になり、7 時 3 分は `上午7:03` である。この結果、CLDR 49 の表のどのパターンも `B`（flexible day periods）を持たないので、XylemUI は `B` を書かない。ツールは `B` の欄を持つパターンで止まる。
  - **`timeData` の引き方（PR #951 のレビュー）:** `j` の記号は、`timeData` を、ロケールの言語と地域の組（`en-001`、`fr-CA`）、地域、世界（`001`）の順に引いて決める。ICU の `DateTimePatternGenerator::getAllowedHourFormats`（`dtptngen.cpp`）と同じ順である。CLDR 49 の `001` は `H` だが `en-001` は `h` なので、`en-001` の `jm` は `h:mm a` である。`CA` は `h` だが `fr-CA` は `H` なので、`fr-CA` の `jm` は `HH 'h' mm` である。
  - **足りない欄（`appendItems`）:** 実装しない（Issue #906 でオーナーが決定）。CLDR 49 の 41 個は、全部のロケールで要らない（実装の 5 つ目で確かめた）。要るスケルトンがあれば、ツールが止まる。
  - **週の年（同じ決定）:** `gd` の `yMMM` は、CLDR のデータが `LLL Y`（`Y` は週の年）なので、そのとおり週の年で書く。2027 年 1 月 1 日は `Faoi 2026` である。
- **複数形の規則（Issue #880 の Grill でオーナーが決定）:** 規則（`n % 10 = 1 and n % 100 != 11` など）は、ツールが C# のメソッドに変える。実行時に規則の文を解釈しない。同じ規則の組は 1 つのメソッドを共有する。組の数はツールが数え、テストで固定する（spike の README は、420 個のロケールに 52 組と書く。この数は main の `docs/benchmarks/lc2-cldr-size.md` には無く、ブランチ `spike/862-cldr-size` の `spike/CldrSize/README.md` にある）。spike は規則の文を入れる形で測った（同じ README で、全部の文が 5,340 バイト）ので、実装の PR は、メソッドの形の増分を同じ方法で測り、文の形と並べて書く。
  - **ロケールの規則の引き方（PR #925 でオーナーが決定）:** ツールは、ロケールのタグで `plurals.json` と `ordinals.json` を引き、無ければ、`parentLocales.json` の複数形の親（`plurals`）に挙がっていればその親で、挙がっていなければタグを後ろから 1 つ切り詰めて引き直す。どれにも無ければ `und`（root の規則）にする。UTS #35 第 1 部の「Parent Locales」の "Following the inheritance path, using parentLocale where available and otherwise truncating the locale, must always lead eventually to the root locale." のとおりである。そのため、`pt-AO` と `pt-MZ` は `pt` の規則（`one` は `i = 0..1`）、つまりブラジルの形で選び、0 が `one` になる。`pt-PT` の規則（`one` は `i = 1 and v = 0`、0 は `other`）ではない。`pt-AO` の main の親は `pt-PT` である（`parentLocales.json` の `parentLocale`）が、複数形には使わない。UTS #35 第 1 部（CLDR 49 の版、tr35-79）の「Parent Locales」は、部品ごとの親について "the component-specific parent locales are now not merged, but instead are treated as stand-alone." と書き、文字体系の規則（`nonlikelyScript`）について "It is not used to components where text is not mixed, such as the collations component or the plurals component." と書く。CLDR 49 の `parentLocales.json` の `plurals` は空なので、今の版で働くのは同じ節の基本の形 "The basic inheritance model for locales of the form lang_script_region_variant1_…variantN is to truncate from the end." だけである。後の版で `plurals` に項目が入れば、ツールはそれに従う。第 3 部の「Language Plural Rules」は、規則をロケールの一覧（`pluralRules` の `locales`）で与え、親のたどり方は書いていない。どちらも節の全文を読んだ。ICU と Flutter の `intl` の引き方は読んでいない。テストは、`pt`・`pt-AO` で 0 が `one`、`pt-PT` で `other` になることを確かめる。
  - **範囲は整数の時だけ当たる:** 規則の `=` と `!=` の範囲（`n % 100 = 3..10`）は、値が整数の時だけ当たる（`ar` の 3 は `few`、3.5 は `other`）。第 3 部の同じ節は、`=` を古い `in` と同じ関係として書き（`in_relation = expr (('not')? 'in' | '=' | '!=') range_list`）、"The difference between in and within is that in only includes integers in the specified range, while within includes all values." と書く。
- **置く所（同じ Grill）:** 表は `XylemUI.Core` に置く。`Locale` と `Localization.Resolve` が Core にあり、`Resolve` が likelySubtags の表を読むからである。JIT で動かす開発のビルドでは、`XylemUI.Core.dll` が表の分だけ大きくなる。目安は、spike の README（ブランチ `spike/862-cldr-size` の `spike/CldrSize/README.md`。main の記録には無い）が書く、420 個の全部を参照した時の生のデータ（重複を除き、likelySubtags を含む）の 655,130 バイトである。これは参照したデータのバイト数で、DLL の増分を測った値ではない。DLL の増分は実装の PR が測る。NativeAOT の実行ファイルには、参照した分だけが残る。
- **一緒に置かない:** ロケールの名前から表を引く辞書は置かない。辞書が参照されると、全部のロケールが残る。全部のロケールを並べた一覧（下の `CldrLocales.All`）は、それだけを持つ別のクラスに置き、`All` を呼んだ時にだけ参照される形にする。同じ理由で、全部のロケールに触れる静的コンストラクターも置かない。

**宣言と参照:**

- **ロケールごとの入口:** ツールは、ロケールごとに `LocaleData` を継承した内部のクラスを 1 つ書く。表は、そのクラスの中の、式の本体で書いた `static ReadOnlySpan<byte>` のプロパティである（spike の形 (b)）。公開の入口は `CldrLocales` の静的なプロパティで、ロケールごとに 1 つ、`public static LocaleData Ja => CldrJa.Instance;` の形で書く。インスタンスは、そのクラス自身の静的な欄に持つ。
- **宣言が参照になる:** アプリは `WindowOptions.SupportedLocales = [CldrLocales.En, CldrLocales.Ja]` と書く。この 2 つのプロパティを呼ぶコードが、その 2 つのクラスと表を参照する。参照の無いクラスと表は、NativeAOT が落とす。spike は、プロパティを `switch` で参照する形で、落ちることを確かめた。クラスに分けた形で同じに落ちるかは、実装の PR が ILC のマップファイルで確かめる。
- **全部が要るアプリ:** 利用者が任意の言語を選べるアプリは、`CldrLocales.All`（全部のロケールの一覧）を渡す。全部が残り、増分は 613,376 バイトである（上の「費用」）。
- **名前:** プロパティの名前は、タグの副タグをつないだもの（`En`、`EnGB`、`ZhHant`、`ZhHantHK`、`SrLatn`、`Es419`）である。`root` は `LocaleData.Root` にする。
- **CLDR に無いロケール:** 表の組に無いロケール（`tlh`、`en-RU` など。spike の 420 個の一覧で確かめた）を宣言するアプリは、`CldrLocales.En.WithLocale(Locale.Parse("en-RU"))` のように、別のロケールの表に自分のタグを付けて宣言する。解決と文字の言語はそのタグで、書式は渡した表で出す。地域ごとの値（週の始まり、最小の日数、週末、12 時間か 24 時間か）も渡した表のもので、タグの地域からは引き直さない。`en` の表は地域 `US` の値を持つので、`en-RU` の週は日曜から始まる（ロシアの値ではない）。地域の値が要るアプリは、その地域の値を持つロケールの表（`CldrLocales.Ru`。推定した地域 `RU` の値を持つ）を渡す。

**表の無い時:**

- **アプリが何も宣言しない時:** LC1 のとおり、解決したロケールは OS の 1 番目の言語である（上の「文字の既定の言語」）。参照した表が無いので、書式は `root` の表で出す。`root` は、ウィンドウを持つアプリがいつも参照する。OS の言語の表を黙って入れはしない。入れると、宣言しないアプリにも全部の表が残る。
- **差し替えの関数が、宣言に無いロケールを返した時:** 表の鍵には、宣言した表のうち、`Locale` が等しいものを置く。無ければ、言語が同じで推定した文字体系が同じもの、それも無ければ `root` を置く。文字体系を推定できない 2 つ（likelySubtags の表に無い言語の `xx` と `xx-YY` など）は、同じ文字体系とみなさず、`root` を置く。上の「解決」で、推定した文字体系が同じ対応ロケールを先に探す手順も、推定できない時は文字体系を見ない（`Localization.Resolve`）ので、それと揃える（Issue #906 でオーナーが決定）。
- **Flutter との違い:** Flutter は、ロケールの名前、言語コード、`intl` の既定のロケールの順に `DateFormat` と `NumberFormat` のデータを探す（`packages/flutter_localizations/lib/src/material_localizations.dart` 751〜775・779〜788 行目）。`intl` の既定のロケールが何かは、`intl` が `.repos` に無いので読んでいない。

**配り方:**

- **表の鍵:** `Localization.Data`（`Context<IReadOnlySignal<LocaleData>>`）を足す。ウィンドウが根で、解決したロケールの表を置く。ウィンドウと `Localization.Provide`（上の「差し替え」）は、2 つの鍵を同じシグナルから置くので、ロケールの鍵（`Localization.Locale`）の値は、表の鍵の値の `Locale` と食い違わない。アプリが `Localization.Locale.Provide` でロケールの鍵だけを置くと、書式は外側の表のままになる。既定値は無く、ロケールの鍵と同じく、ウィンドウの外で読むと例外になる。
  - **表のタグ（Issue #906 でオーナーが決定）:** ウィンドウが選んだ表（下の「表の無い時」の、宣言に無いロケールの時の表と `root`）の `Locale` が解決したロケールと違う時は、表の鍵に `WithLocale(解決したロケール)` を置く。そうしないと、ロケールの鍵と表の鍵の `Locale` が食い違う。何も宣言しないアプリの文字の言語は、LC1 のとおり OS の言語のままである。解決したロケールと選んだ表が前と同じなら、前と同じオブジェクトを置き、シグナルは変わらない。
  - **ロケールのシグナルは表のシグナルごとに 1 つ（Issue #906 でオーナーが決定）:** `Localization.Provide` は、ロケールの鍵のシグナルを、表のシグナルから作る `Computed` にし、表のシグナルごとに 1 つを持ち続ける（`ConditionalWeakTable`）。呼ぶたびに作ると、既定の言語の文字を整形し直す Effect（上の「整形し直す仕組み」。ロケールのシグナル 1 つにつき 1 つで、ウィンドウが閉じるまで残る）が、`Provide` を呼ぶたびに増える。
  - **表の等しさ（Issue #906 でオーナーが決定）:** `LocaleData` は `Equals` を上書きしない。表のシグナルは参照で比べ、別のオブジェクトを入れれば、同じロケールの表でも表を読む所は走り直す（ロケールの鍵を読む所は、ロケールが同じなら走らない）。
- **24 時間表示の鍵:** `Localization.Use24HourFormat`（`Context<IReadOnlySignal<bool>>`）を足す。ウィンドウが根で置く。Windows では、上の「書式のロケール」のとおり `GetLocaleInfoEx` の短い時刻の書式（`LOCALE_SSHORTTIME`。一覧なら最初の書式）に `H` があるかで決め、`WM_SETTINGCHANGE` のたびに読み直す。ヘッドレスは `HeadlessOptions.Use24HourFormat`（既定は `false`）を最初の値にし、走らせる PC に依らない。動いている間に変えるには `HeadlessApp.SetUse24HourFormat(bool)` を呼ぶ（PR #884 のレビューの後、Issue #880 の Grill でオーナーが決定）。OS の言語の一覧の `HeadlessApp.SetSystemLocales`（`src/XylemUI.Testing/HeadlessApp.cs` 520〜526 行目）と同じ形で、デスクトップのウィンドウが `WM_SETTINGCHANGE` で読み直す時と同じく、シグナルに値を入れ、変わった時だけ読んでいる所が走り直し、その後に溜まった仕事を流す。`SetSystemLocales` に前と等しい一覧（タグとその順が同じ）を渡すと、何も知らせず、アプリの `HeadlessOptions.ResolveLocale` も走らない（行 PL1 の PR 5、Issue #945。それより前は、呼ぶたびに走っていた）。`SetSystemLocales` と同じく、破棄した後は `ObjectDisposedException`、UI スレッドの外では `InvalidOperationException` である（同じファイル 834〜838 行目の `VerifyRunning`）。Linux と macOS で読む口は、その OS の host の行（Linux は P04、macOS は P06）で、OS の言語の一覧と一緒に入れる。

**複数形:**

- **区分:** `PluralCategory`（`Zero`・`One`・`Two`・`Few`・`Many`・`Other`）。複数形（cardinal）と序数（ordinal）の 2 つの規則を、ロケールごとに持つ。規則に無い区分は返さない。
- **数の渡し方:** 規則は、数の絶対値（`n`）、整数の部分（`i`）、見える小数の桁の数（`v`、`w`）と値（`f`、`t`）、短縮の指数（`c`）で決まる（UTS #35 第 3 部（CLDR 49 の版）の「Plural Operand Meanings」の表）。見える小数の桁で区分が変わる（英語の `1` は `one`、`1.0` は `other`）ので、小数は `decimal` で受け、`decimal` の桁（`1.0m` の 1 桁）を見える桁にする。`double` は受けない。見える桁が決まらないからである。書式で桁を決めた数は、その書式の `Round` を通してから渡す。短縮の書式は、区分を選ぶ時に短縮の指数を 0 にする（下の「短縮のパターンの選び方」）。
- **LC3 との関係:** LC3 の生成器は、`plural` と `selectordinal` の区分を、生成したメソッドの中でこの `PluralRules` で選ぶ。ロケールがどの区分を使うかの一覧は、`tools/CldrTableGen` が `XylemUI.Generators` にも書き、生成器が区分の警告に使う。書いたファイルはコミットし、Core の `PluralRules` と一致することをテストで確かめる（Issue #982 の Grill でオーナーが決定。上の「メッセージの辞書」の「診断」）。

**数値:**

- **書式:** 小数、百分率、通貨、短縮（短い形と長い形）の 4 つ。記号（小数点、桁区切り、マイナス、百分率など）と数字は、ロケールの既定の数字の種類のものである（上の「既定の数字」）。桁区切りの位置は、CLDR のパターン（インドの `#,##,##0.###` など）と `minimumGroupingDigits` に従う。
- **作り方:** 数字の並びは、不変カルチャの `TryFormat`（`InvariantGlobalization=true` でも使える）で作り、記号と数字をロケールのものに置き換え、桁区切りを入れる。丸めは偶数への丸め（`MidpointRounding.ToEven`）である。不変カルチャの `TryFormat` の書式文字列（`"F2"` など）は 0 から遠い方へ丸める（`0.125m` の `"F2"` は `0.13`）ので、書式文字列で丸めない。先に `decimal.Round(value, digits, MidpointRounding.ToEven)` で最大の小数の桁に丸め、その値の数字の並びを作る。`0.125` は 2 桁で `0.12` になる。`Round`（下のコード）も同じ丸めを返す。
  - **`double` の丸め（PR #944 のレビューの後、Issue #906 でオーナーが決定）:** `double` は、読み戻すと同じ `double` になる最短の数字の並び（書式文字列なしの不変カルチャの `TryFormat`。.NET Core 3.0 からの既定の書式）を、確保しない `stackalloc` の領域に書いて読み、その 10 進の数字を、`decimal` と同じ偶数への丸めで最大の小数の桁に丸める。`Math.Round` は使わない。`Math.Round` は 2 進の値を丸めるので、`1.015` は `1.01` になり、`1.015m` の `1.02` と食い違う。最短の数字で丸めると、`1.015` は `$1.02`、`4.525` は `$4.52` で、`decimal` と同じになる。前の版にあった 15 桁と 16 桁の境目（`Math.Round` は 15 桁までしか受けない）も無くなる。百分率の 100 倍は、2 進の掛け算でなく、数字の並びの小数点を 2 つ動かして行う（`4.525` は 452.5 になり、偶数への丸めで `452%`）。
  - **桁の数の上限（同じ決定）:** `MinimumIntegerDigits`・`MinimumFractionDigits`・`MaximumFractionDigits` は 999 までで、超えれば書式を作る時に `ArgumentOutOfRangeException` である。999 は ICU の `kMaxIntFracSig`（icu4c の `number_types.h`）と同じである。上限が無いと、桁を書くループと `FormattedNumber.ToString` が伸ばす領域が、渡された数のとおりに大きくなる。
  - **`Round` の返す数（Issue #906 でオーナーが決定）:** 書式が見せる数で、見せる小数の桁をスケールにする（2 桁の書式の 1.5 は `1.50m`）。百分率は記号の前の数（0.125 は 12）、短縮は短縮の形が表す数（`1.2K` は 1200）である。短縮の書式は見せる数（`1.2K` なら 1.2）で複数形を選ぶので、この数を `PluralRules.Select` に渡すと、書式が使ったのと違う区分になることがある。`decimal` の範囲を超えれば `OverflowException` である。
  - **負のゼロ（同じ決定。`double` の -0.0 は、PR #944 のレビューの後、Issue #906 でオーナーが決定）:** 丸めて 0 になる負の数は `-0` と書く。`double` の -0.0 は、`decimal` の 0 と同じく `0` と書く（前の決定では `-0` だった）。
  - **片方だけの小数の桁（同じ決定）:** `MinimumFractionDigits` だけを渡すと、パターン（通貨は通貨の桁）の最大をそこまで上げ、`MaximumFractionDigits` だけなら、最小をそこまで下げる。
  - **NaN と無限大:** パターンの前後の文字を付ける（`NaN%`、`-$∞`）。通貨の記号と数字の間の扱いはしない（Issue #906 でオーナーが決定）。
- **短縮の丸めと桁区切り（Issue #906 でオーナーが決定。ICU の既定に合わせた形。ICU のコードは読んでいない）:** 型（10 の冪）は、数の最上位の桁の冪で決め、パターンのある最大の冪で止める。その型の `other` のパターンが `0` なら、短縮せずに書く。そうでなければ、パターンの 0 の数を z として、数を 10 の（型 − z + 1）乗で割った数を見せる。見せる数は、整数部が 1 桁以下なら有効数字 2 桁、2 桁以上なら小数を持たないように、偶数への丸めで丸める（`1234` は `1.2K`、`12345` は `12K`、`0.0123` は `0.012`）。丸めで最上位の桁が繰り上がれば（`999,999` は `1000K`）、型を 1 つ上げて 1 度だけ選び直す（`1M`）。桁区切りは、整数部が 5 桁以上の時だけ入れる（`minimumGroupingDigits` を 2 以上にする。`ja` の 1234 は `1234`、`en` の 1.23 × 10^15 は最大のパターンで `1235T`）。
- **短縮のパターンの選び方（PR #944 のレビューの後、Issue #906 でオーナーが決定）:** 見せる数が整数の 1 で、ロケールが `1000-count-1` の形（フランス語の `mille`）を持てば、それを使う。そうでなければ、見せる数（`2M` なら 2、長い形の `1.2 thousand` なら 1.2。見せる小数の桁を `v` にする）と、短縮の指数 c = 0 で複数形の区分を選ぶ。区分のパターンが無ければ `other` を使う。ICU の `CompactHandler::processQuantity` も、割った後の数で区分を選び、指数はその後で設定する（"Change the exponent only after we select appropriate plural form"）。結果は、`pl` の 1000 は `1 tysiąc`、2000 は `2 tysiące`、`ru` の 2,000,000 は `2 миллиона`、1234 は `1,2 тысячи`、`fr` の 1,000,000 は `1 million`、1500 は `1,5 millier` である。前の決定（丸めた元の数と c で選ぶ。`fr` の 1,000,000 は c = 6 の `many` から `other` の `1 millions`、`pl` の 1000〜9000 は i % 10 = 0 で `tysięcy`）は、この決定で替えた。表が持つ数のキーは `1` だけで、生成器はほかの数のキー（`1000-count-0` など）で止まる。
- **表の持ち方（Issue #906 でオーナーが決定）:** 数値（記号と 4 つのパターン）、短縮のパターン、通貨の記号の 3 つの表を、中身が同じロケールで共有し、ロケールのクラスはそれを返す 3 つの override を持つ。通貨の桁は全ロケールで 1 つの表である。`Currency` を呼ばないアプリに通貨の表は残らず、`Compact` を呼ばないアプリに短縮の表は残らない見込みで、実装の PR が ILC のマップで確かめる。
- **通貨:** ISO 4217 のコード（`"JPY"`）で渡す。小数の桁は、CLDR の通貨の補足データ（`currencyData`）の桁による（円は 0 桁）。記号は、ロケールの標準の形を出す。narrow の形（`US$` に対する `$` など）は、`NumberOptions.NarrowCurrencySymbol` で選ぶ。通貨の名前は持たない（下の「範囲に足したもの」）。
  - **記号と数字の間（Issue #906 でオーナーが決定）:** 記号の、数字に接する側の書記素クラスタ（記号が前なら最後のクラスタ、後ろなら最初のクラスタ）の最初の文字が文字（General Category L）なら、ロケールの `standard-alphaNextToNumber` のパターンを使う（英語の `CHF` は `CHF` と U+00A0 と `1,234.50`）。符号位置 1 つでなくクラスタで決めるのは、UTS #35 がクラスタで決めるからである（PR #944 のレビュー）。`kn` の RON の記号 `ಲೀ` は、最後の符号位置が結合する母音記号 U+0CC0 だが、クラスタは文字の U+0CB2 で始まるので、`ಲೀ` と U+00A0 と `1,234.50` になる。この判定は実行時にはせず、`tools/CldrTableGen` が表に書く（Issue #906 でオーナーが決定）。生成器は、書き出す記号（標準と narrow）ごとに、最後のクラスタと最初のクラスタがそれぞれ文字で始まるかを UAX #29 の拡張書記素クラスタで決め、記号の長さのバイトの上の 2 ビットに入れる（ビット 7 が最後のクラスタ、ビット 6 が最初のクラスタ。長さは下の 6 ビットで、63 バイトまで。超える記号があれば生成器が止まる）。書式は、パターンの `¤` が数字の前ならビット 7 を、後ろならビット 6 を読む。コードを記号にするとき（記号がコードと同じ通貨と、下の「知らない通貨」）は、英大文字なので両方とも文字である。実行時に `StringInfo` で判定すると、通貨を書式にするアプリすべての NativeAOT の実行ファイルに、.NET の書記素の区切りの表（約 14 KB）が入るからである。生成器は配布しないので `StringInfo` を使ってよい。記号ごとに 1 バイトを足さず長さのバイトに入れるのは、通貨の表が記号の数だけ大きくならないようにするためである。そうでなければ標準のパターンのままで、間を空けない（`Cg.` は `Cg.1,234.50`）。そのパターンを持たないロケールだけが `currencySpacing` を使う。UTS #35 第 3 部（CLDR 49 の版）は、この形を「the preferred way」と書き、`currencySpacing` は「is still present」と書く。CLDR 49 では、778 個の通貨の書式のうち 746 個がこのパターンを持つ（327 個は標準と違う）。421 個の表と `root` では、持たないのは 23 個（`ar-EG` など）で、どれも記号が数字に接しないので、`currencySpacing` が働く所は今の版には無い。
  - **知らない通貨:** 表に記号の無いコード（`ZZZ`）は、コードを記号にし、桁は `currencyData` の `DEFAULT`（2 桁）にする（Issue #906 でオーナーが決定）。
- **解析（行 B9 が使う）:** `Decimal` と `Percent` の書式だけが解析を持つ。受けるのは、ロケールの小数点、桁区切り、マイナス、プラス、百分率の記号と、ロケールの数字と ASCII の数字と全角の数字（U+FF10〜U+FF19）である。全角の数字は ASCII の数字として読む（Issue #880 の Grill でオーナーが決定。B9 の調査が、日本語の IME のかなの入力と貼り付けで来うると書いた）。桁区切りは、整数の部分の数字の間でだけ受けて読み飛ばし、位置は確かめない。無くてもよい。位置を確かめないため、桁区切りが `.` のロケール（`de` など）では `3.14` を 314 と読む。小数のつもりで打った数が別の数になるこの危険は、知った上で残している。桁区切りが空白の類（U+00A0、U+202F）のロケールでは、U+0020 と、2 つのうちのもう一方も桁区切りとして受ける。利用者が打つのは U+0020 で、ほかから貼り付けた文字にはどちらの空白も来うる（`fr` は U+202F、`ru` と `pl` は U+00A0 で区切る）。3 つとも、数の中でほかの意味を持たない（PR #944 のレビュー）。前後の空白は読み飛ばす。それ以外の文字があれば `false` を返す。短縮と通貨の解析は持たない。数値の欄はそれを出さないからである。
  - **足したもの（Issue #906 でオーナーが決定）:** ロケールのマイナスが U+2212 の時（`sv`、`fi` など）は、ASCII の `-` もマイナスとして受ける。双方向の印（U+200E、U+200F、U+061C）は、文字のどこにあっても読み飛ばし、記号もこの印を除いて比べる（`ar` のマイナス U+200E と `-` は、`-` だけでも読む）。UTS #35 第 3 部は、緩い解析では双方向の書式の文字を無視すべきだと書き（"lenient parsing should ignore bidi format characters"）、符号などには「その役をしうる文字の全部の集合」を受けると書く。
  - **符号と百分率の記号（同じ決定）:** 符号は先頭だけで、百分率の記号の前に置く（`-%25` は読み、`%-25` は読まない）。百分率の書式は、記号が前でも後ろでもよく、無くてもよい。どれでも 100 で割る（`25` も 0.25）。小数の書式は百分率の記号を受けない。小数点の前か後ろに数字が無くてもよい（`-.5`、`5.`）。
- **比べたもの:** Avalonia の `NumericUpDown` は、確定の時に `decimal.TryParse(text, ParsingNumberStyle, NumberFormat, out …)` で読む（Avalonia 12.1.4 の `src/Avalonia.Controls/NumericUpDown/NumericUpDown.cs` 1176 行目。`ParsingNumberStyle` の既定は 89〜90 行目の `NumberStyles.Any`）。.NET のカルチャのデータを使うので、XylemUI は使えない。zed の数値の欄は、Rust の `parse::<T>()` で読み、読めなければ前の値に戻す（zed v1.25.3 の `crates/settings_ui/src/components/number_field.rs` 449〜450 行目）。ロケールを見ない。

**日付と時刻:**

- **スケルトン:** 書式はスケルトンの文字列（`"yMd"`、`"jm"`）で選ぶ。受けるのは Flutter の 41 個（上の「スケルトンの書式」）だけで、ほかは `ArgumentException` である。ARB のメッセージの日付の差し込み（行 LC3）も、同じ 41 個を使う。Flutter の `gen-l10n` と同じである。
- **12 時間か 24 時間か:** `j` を含むスケルトンは、`use24HourFormat` が `true` なら 24 時間の書式を、`false` ならロケールの既定（CLDR の `timeData`）の書式を使う。OS の値が `false` でも、ロケールの既定が 24 時間なら（`ja`、`de`）24 時間で出す。`H` と `h` を書いたスケルトンは、OS の値を見ない。部品は `Localization.Use24HourFormat` を読んで渡す。Flutter も、`alwaysUse24HourFormat` が `true` の時だけ 24 時間の形に変え、`false` ならロケールの形のままである（`packages/flutter_localizations/lib/src/material_localizations.dart` 442〜447 行目）。ただし Flutter の時刻の書式は、CLDR のパターンでなく、訳の値の 6 つの形（`TimeOfDayFormat`）の 1 つで組み立てる（同じファイルの 205〜229 行目。206〜213 行目のコメントが理由を書く）。XylemUI は CLDR のパターンで出す。午前と午後を前に置くロケール（`ko`）も、パターンがそう書く。
- **値の型:** `DateTime`、`DateTimeOffset`、`DateOnly`、`TimeOnly` を受ける。`DateTime` の `Kind` は見ず、欄の値をそのまま出す。`DateTimeOffset` は、欄の値と、時間帯のスケルトンの GMT からの差に使う。時間帯の変換はしない。時刻の欄を持つ書式に `DateOnly` を、日付の欄を持つ書式に `TimeOnly` を渡すと `ArgumentException` である。
- **名前と週:** 月、曜日、四半期、紀元、午前と午後の名前（幅と、文中か単独かの別）と、週の始まり（`LocaleData.FirstDayOfWeek`）を持つ。名前は、初めて読んだ時に `string` にして `LocaleData` が持ち続ける。
- **短い日付の解析（B12 が使う）:** `"yMd"` の書式だけが解析を持つ。書式の並び（年・月・日の順と区切り）のとおりの文字だけを受け、Flutter の `parseCompactDate` と同じく厳しく読む（`packages/flutter_localizations/lib/src/material_localizations.dart` 183〜189 行目の `parseStrict`。読めなければ `null`）。数字は、ロケールの数字と ASCII の数字と全角の数字（U+FF10〜U+FF19）を受け、全角の数字は数値の解析と同じく ASCII の数字として読む（PR #884 のレビューの後、Issue #880 の Grill でオーナーが決定）。日時の文字の解析も同じである。存在しない日（2 月 30 日）は `false` である。数字は、欄の長さ（`M` と `MM`、`d` と `dd`）によらず、あるだけ読む（`intl` の `_nextInteger`。fr の `dd/MM/y` でも `3/2/2026` を読む）。値があふれないよう桁の数に上限を置き、範囲は読んだ後に確かめる。Avalonia の `CalendarDatePicker` は、.NET の `DateTime.Parse` で緩く読む（`src/Avalonia.Controls/CalendarDatePicker/CalendarDatePicker.cs` 741〜743 行目）。
  - **年の読み方（Issue #880 の Grill でオーナーが決定。Flutter と同じ `intl` を読んでから決める）:** Flutter 3.47.8 が固定する `intl` は 0.20.3 である（`pubspec.lock` 541〜548 行目、`packages/flutter_tools/pubspec.yaml` 28 行目の `intl: 0.20.3`。`packages/flutter_localizations/pubspec.yaml` 16 行目は `^0.20.3`）。dart-lang/i18n の `intl-v0.20.3` のタグの `pkgs/intl` を読んだ。年の欄は、書式の `y` の数で読み方が変わる。
    - **`y` が 2 つ（`yy`）の時の `intl`:** 世紀が無いとみなす（`lib/src/intl/date_format_field.dart` 488〜491 行目の `parseYear` が、幅 2 の時だけ `hasAmbiguousCentury` を立てる）。読んだ 2 桁の年は、今から 80 年前より後、20 年後まで（両端は、20 年後を含み、80 年前を含まない）の中の年にする（`lib/src/intl/date_builder.dart` 219〜264 行目の `_estimatedYear`。窓の幅は 239 行目の `lookBehindYears = 80`、両端の扱いは 246〜253 行目のコメント）
    - **`y` が 1 つの時:** 数字をあるだけ読み、書いたとおりの年にする（`date_format_field.dart` 442〜461 行目の `_nextInteger`）。`26` は 26 年である。
    - XylemUI は `y` が 1 つの読み方だけを持つ（Issue #880 の Grill でオーナーが決定）。CLDR の `"yMd"` の書式は、`en` の `M/d/y`、`ja` の `y/M/d` のように `y` が 1 つである。`26` と打つと 26 年になり、B12 の欄は、範囲の外の日として扱い、打った年が範囲の外であることを利用者にはっきり伝える（行 B12。PR #884 のレビュー）。
    - **`yy` の窓は持たない（Issue #906 の実装の 7 つ目の Grill でオーナーが決定）:** 生成器は `yy` を含むパターンを表に入れない（`tools/CldrTableGen/DateTables.cs` の `CheckPattern`。CLDR 49 の 41 個のスケルトンの書式に `yy` は無い）。窓はどの公開の API からも届かないので、作らない。`intl` の窓の「今」のための `TimeProvider` の引数も、`TryParse` に持たない。
    - Flutter の `parseStrict` は、読んだ後に文字が残るか、欄の値が日付として正しくなければ失敗する（`lib/src/intl/date_format.dart` 445〜446・464〜481 行目）。上の厳しい読み方と同じである。
  - **区切り、午前と午後、全角の記号（Issue #906 の実装の 7 つ目の Grill でオーナーが決定）:** `intl` の厳しい読み方は、区切りも午前と午後の文字も、生成した文字とそのまま比べる（`date_format_field.dart` 55〜57 行目の `parseLiteral`、472〜486 行目の `parseEnumeratedString`）。XylemUI は、次の 3 点でそれより緩く読む
    - 区切りは、上の数値の解析と同じ規則で読む。空白の区切りには U+0020・U+00A0・U+202F のどれか 1 つが当たり、双方向の印（U+200E・U+200F・U+061C）は読み飛ばし、前後の空白は切る。ほかの区切りは、パターンの順のとおりに同じ文字を求める。`en` の時刻（生成した文字では `1:05` と `PM` の間が U+202F）に、普通の空白を打っても読める
    - 午前と午後は、大文字と小文字を区別せずに序数で比べる（ICU の `matchString` と .NET の `TryParseExact` と同じ。`InvariantGlobalization` の下でも動く）。受けるのは、パターンが書く略の形だけで、広い形と狭い形は受けない。午前と午後の文字の中の空白と全角の記号も、区切りと同じ規則で比べる。CLDR 49（cldr-json 49.0.0 の `cldr-dates-full` の 657 個のロケール）の略の形の午前と午後を別々に数えると、49 個のロケールの 94 個が、中に空白（U+0020・U+00A0・U+202F。多くは U+202F）を持ち、`es-CO` の午後は `p.`U+202F`m.` である（実装の 7 つ目の Grill でオーナーが決定、Issue #906）
    - 全角の記号（U+FF01〜U+FF5E）は対応する ASCII として、全角の空白（U+3000）は空白として比べる。全角の数字を受ける理由（IME の入力と貼り付け）が、区切りの記号にもそのまま当てはまる（`ja` の `２０２６／１１／１４`、`１３：０５`）。比べた 3 つ（`intl`・ICU・.NET）は読まない
  - **時の欄と結果（同じ Grill で、エージェントが比べた形から決めた）:** パターンの `h` は 1〜12 を受けて午前・午後の印を求め、12 時の午前を 0 時にする（`intl` の `parse1To12Hours`、562 行目）。`H` は 0〜23 である。24 時間表示でない書式に `13:05` は読まない。`intl` の `verify`（`date_builder.dart` 113〜118 行目）は 24 時間に直した時を 0〜23 で確かめるだけで `13:05 AM` を通すが、XylemUI は `h` を 1〜12 に限る。日時の結果は `Kind` が `Unspecified`、秒は 0 で、夏時間の飛ぶ時刻は確かめない（書式は時間帯を変換しないため。`intl` の `verify` は地方時に直して比べる）
  - **生成器の止め:** `"yMd"` に数字の `y`・`M`・`d` 以外の欄があるロケールか、`"jm"` に `h`・`H`・`m`・`a` 以外の欄があるロケールでは、CldrTableGen が止まる。解析が読めない欄を表に入れないためである
- **時間帯:** Flutter の 41 個には、時間帯を出す 4 個（`jmv`、`jmz`、`jv`、`jz`）がある。名前は出さず、GMT からの差を出す（下の「範囲に足したもの」）。

**確保とスレッド:**

- **フレームの経路:** 整形と解析は、`Span<char>` に書く `TryFormat` と、`ReadOnlySpan<char>` を読む `TryParse` で、何も確保しない。書式の値を `NodeTextWriter` の差し込み（§2.13）に渡すには、書式の `Of(value)` が返す struct（`ISpanFormattable`）を使う。`NodeTextWriterHandler.AppendFormatted<T>` は `ISpanFormattable` の制約付きの総称なので（`src/XylemUI.Core/Elements/NodeTextWriter.cs` 252〜253 行目）、箱に入れずに書ける。`string` を返す `Format` は確保するので、フレームの経路では使わない。
- **確保する所:** 書式のオブジェクト（`NumberFormatter`、`DateFormatter`）は、作る時に表を読んで記号と書式を持つ。作るのは、部品を作る時と、ロケールか 24 時間表示のシグナルが変わった時だけである。よく使う書式（`LocaleData.DecimalFormat`、`PercentFormat`）と名前は、`LocaleData` が初めて読まれた時に作って持ち続ける。LC3 の生成したメソッドの `#` は、これを使う。
- **スレッド:** 書式のオブジェクトと `PluralRules` は、作った後は変わらないので、どのスレッドからも呼べる。`LocaleData` の、初めて読んだ時に作る値は、`Interlocked.CompareExchange` で 1 つに決める（2 つのスレッドが同時に作っても、残るのは 1 つである）。鍵（`Localization.Data` など）を読むのは、ほかの鍵と同じく UI スレッドである（§2.12）。

**範囲に足したもの（行 B12・CH1・SC1 の調査が挙げたもの。Issue #880 の Grill でオーナーが決定）:**

- **期間の書式（CLDR の `intervalFormats`。「Nov 3 – 9, 2026」）:** 2 つの日付を、同じ欄は 1 度だけ書いてつなぐ書式である。要るのは、B12 の日付の範囲の選択（閉じた欄の表示）、SC1 の週の表示の見出し、CH1 の時間の軸の範囲の目盛りである。書式の選び方は、ICU の `DateIntervalFormat`（ICU main の `dtitvfmt.cpp`・`dtitvinf.cpp`、2026-11-27 に読んだ）の手順を写す（Issue #906 でオーナーが決定）。UTS #35 第 4 部（CLDR 48 の版）の「Element intervalFormats」の手順と同じ向きである。
  - **違う欄:** 2 つの日時を、年・月・日・午前と午後・時・分・秒の順に比べ、最初に違う欄（greatest difference）で書式を選ぶ（`DateIntervalFormat::formatImpl`）。四半期と曜日は比べない（曜日だけが違うことは無い）。紀元も、`DateTime` と `DateOnly` が紀元後の年（1〜9999 年）しか持たず、違うことが無いので、比べない。午前と午後を時の前に比べるので、`Hm` で 09:00 と 21:00 は午前と午後の違いになり、時の書式を使う。どの欄も同じ時と、骨格の欄より小さい欄だけが違う時（`yMd` で同じ日の違う時刻）は、始まりの日時を骨格の書式で 1 つ書く。小さいかどうかは、ICU の `SimpleDateFormat::isFieldUnitIgnored` と同じく、骨格の書式の欄の段（紀元 0、年 10、四半期と月 20、日と曜日 30、午前午後 40、時 50、分 60、秒 70）で比べる。CLDR の項目は秒の書式を持たないので、秒だけが違う時は、骨格に秒が無ければ 1 つ書き、あれば `intervalFormatFallback` でつなぐ。
  - **骨格の選び方:** 骨格に同じ鍵の項目が無ければ、`intervalFormats` の骨格の中で一番近いものを選ぶ（`DateIntervalInfo::getBestSkeleton`）。距離は、欄の文字ごとの長さの差の和で、片方にしか無い文字は 0x1000、`M` の数字の形と文字の形の違いは 0x100 である。同じ距離なら、骨格のバイトの順で先のものを選ぶ（ICU は表のハッシュの順で先に見つけたものを選び、その順は再現できない）。選ぶ前に、`j` を地域の時の記号と午前午後の欄に読み替え（`normalizeHourMetacharacters`）、`z` を `v` と見なし、午前午後の欄を外す。ICU は `k` を `H`、`K` を `h` とも見なし、骨格がそれらか `b` を持てば、選んだパターンの文字も書き換える（`adjustFieldWidth`）。生成器はこれを写さない。41 の骨格は `k`・`K`・`b` を持たず、読み替えた時の文字と午前午後の欄は、ロケールの時のパターン（表の `j` と `H` のパターン）から来る。そのパターンの `K` と `k` では、生成器は日付の表を作る所で止まる。午前午後の欄は、12 時間の骨格が求める `a` である（上の「午前と午後の欄の記号」）。それでも時のパターンが `K`・`k`・`b`・`B` を持てば、生成器は止まる（PR #966 のレビュー）。引く骨格は、ICU の `getDateTimeSkeleton` と同じく、欄を年・月・曜日・日の順に並べ直し、`M` は 2 文字以下なら 1 文字、`E` は 3 文字以下なら 1 文字、`d` は 1 文字にした形である（`y` は元の数のまま。ICU main の `dtitvfmt.cpp` 1146〜1172 行目）。ほかの日付の欄（`G`・`Q`・`L`・`w`・`D`・`e`・`c` など）は、見つけた順に、その前にそのまま置く（`yQQQ` は `QQQy`）。41 の骨格では、`y` と `d` はもともと 1 文字なので、効くのは `E` と並びだけである。選んだパターンの欄は、骨格の長さに合わせて伸ばす（`adjustFieldWidth`。縮めない。`L` は `M` と同じに数える）。近い骨格が無い骨格（`LLL`・`LLLL`・四半期・`E`・`EEEE`・`m`・`ms`・`s`。どれも、ほかの文字を持たない骨格が CLDR に無い）は、`intervalFormatFallback` で 2 つの日時をつなぐ。
  - **時刻だけの骨格で日が違う時:** `yMd` と骨格の時刻のパターンをつないだ書式で 2 つの日時を書き、`intervalFormatFallback` でつなぐ（`initializePattern` の時刻だけの道）。`yMd` と時刻をつなぐのは、下の「日付と時刻をつなぐパターン」の `short` である。ICU の `getBestPattern` が同じパターンでつなぐ。`pt` の `Hm` で 2026-03-04 09:05 から 2026-03-05 11:30 は、ICU 78.3（Node 26）と同じく「04/03/2026, 09:05 – 05/03/2026, 11:30」である（`dateTimeFormats` の `short` の `{1} {0}` なら、日付の後ろの `,` が無い）。`Hms`・`jms`・`m`・`ms`・`s` は時刻の違いでも項目が無いので、同じく fallback でつなぐ。
  - **2 つに分ける:** 選んだパターンは、最初に繰り返す欄の文字で 2 つに分け、前を始まりの日時で、後ろを終わりの日時で書く（`splitPatternInto2Part`）。引用符の中は見ない。比べるのは文字そのもので、`M` と `L` は別の文字である。`latestFirst:` と `earliestFirst:` の前置きは順を決める。繰り返す欄の無いパターンは、`splitPatternInto2Part` が全体を前にし、後ろを空にする。`formatImpl` は、後ろが空なら、前のパターンで 1 つの日時を書く（終わりの日時を先にするパターンなら、終わりの日時）。表も前と空の後ろを持ち、実行時は前だけを書く。前が空になるのは空のパターンだけで、CLDR の文字は空でないので、前置きの後ろに何も無いパターンだけである。生成器はそれに当たると止まる（PR #966 のレビュー）。日付と時刻の両方を持つ骨格の分岐（`formatDatePlusTimeRange`、同じ日の時刻の違いを「日付、時刻 1 – 時刻 2」と書く）は、41 の骨格が日付だけか時刻だけなので、届かない。`intervalFormatFallback` が `{1}` を `{0}` の前に置くロケールは、終わりの日時を先に書く。
  - **表:** 生成器が、41 の骨格と違う欄（年・月・日・午前午後・時・分・秒）ごとに、選んで長さを合わせたパターンを表に書く。実行時は表を読むだけで、骨格を選ばない（日付の書式と同じ形）。書式は、期間を初めて書く時に期間の表を読む。期間を書かないアプリでは、NativeAOT が期間の表を落とす。読むのは書式ごとに 1 度で、その時だけ割り当てる。表の大きさは実装の PR が測る（spike の値は、同じ鍵の項目だけを入れた時のもの）。期間の口（`TryFormatRange`・`OfRange`）は `DateOnly` と `DateTime` だけを受け、`TimeOnly` と `DateTimeOffset` の口は置かない。期間を使う行（上の「期間の書式」の B12 の日付の範囲、SC1 の週の見出し、CH1 の時間の軸の目盛り）は、どれも `DateOnly` と `DateTime` で足りる。`DateTimeOffset` の期間が要るかは、時間帯を扱うかと一緒に、行 SC1 の Grill で決める（PR #966 のレビューの後、Issue #906 でオーナーが決定）。時間帯の 4 個の骨格（`jmv`・`jmz`・`jv`・`jz`）は `DateTimeOffset` だけを受け、期間は差を持たないので、期間の口は `ArgumentException` を投げる（同じ決定）。時刻の欄を持つ骨格の `DateOnly` の期間と、始まりが終わりより後の時も `ArgumentException` である。どれも引数の名前は `start` である。日付と時刻をつないだ書式（`FromSkeletons`）は、Flutter の 41 の骨格の 1 つでなく、期間の表を持たないので、期間の口は `InvalidOperationException` を投げる。
  - **`intervalFormatRanges`:** CLDR 49 の全部のロケールが持つ、両端が数字か文字かでつなぐ文字を変える表は、読まない。ICU は読まない（Issue #906 でオーナーが決定）。
- **日付と時刻をつなぐパターン（CLDR の `dateTimeFormats-atTime` と `dateTimeFormats`）:** 日付のスケルトンと時刻のスケルトンを 1 つの書式にする。要るのは、B12 の日付と時刻を 1 つで選ぶ欄である。パターンは、ICU の `DateTimePatternGenerator::loadDateTimeFormats` と同じく、ロケールが `dateTimeFormats-atTime` を持てば、その `standard` の `full`・`long`・`medium`・`short` を、持たなければ `dateTimeFormats` の `full`・`long`・`medium`・`short` を読む（PR #966 のレビューの後、Issue #906 でオーナーが決定）。CLDR 49 の `pt` の `short` は、`dateTimeFormats` が `{1} {0}`、`atTime` が `{1}, {0}` で、ICU 78.3（Node 26）は `pt` の `yMd` と `jm` を「04/03/2026, 09:05」と書く。`en` の `atTime` は `full` と `long` が `{1} 'at' {0}`、`medium` と `short` が `{1}, {0}` で、ICU 78.3 は `dateStyle` が full、`timeStyle` が short の時に「Wednesday, March 4, 2026 at 9:05 AM」と書く。期間の書式の、時刻だけの骨格で日が違う時のつなぎ（上の「時刻だけの骨格で日が違う時」）も、同じパターンの `short` である（同じ決定）。4 つの長さのどれを使うかは、UTS #35 第 4 部の「Matching Skeletons」の結合の手順による。日付の欄に幅の広い月（`MMMM`、`LLLL`）と曜日があれば `full`、幅の広い月だけなら `long`、略した月（`MMM`、`LLL`）なら `medium`、ほかは `short` である。`FromSkeletons` は、いつもこのパターンでつなぎ、日付と時刻を合わせたスケルトンの全体（`Ehm` など）では照合しない（Issue #906 でオーナーが決定）。`en` の `E` と `jm` は `Tue, 1:05 PM`（`1:05` と `PM` の間は U+202F）で、CLDR の `Ehm` の `E h:mm a` ではない。日付の欄が曜日だけの時は、`appendItems` の `Time-Day-Of-Week` を使い、日付のスケルトンのパターン（`en` は単独の形の `ccc`）を `{1}` に入れる。つなぐパターンの `{0}`・`{1}` の外の文字は文字そのものである（UTS #35 第 4 部は、これらを simple formatter とする）。実行時はつないだ全体を 1 つの日付のパターンとして読むので、ツールは、`{0}`・`{1}` と引用符の外にある ASCII の英字の並びを引用符で囲んで表に入れる（`sl` の `{1} ob {0}` は `{1} 'ob' {0}`。囲まないと `o` と `b` が欄になる。PR #951 のレビュー）。英字の並びが引用符と隣り合う時は、囲むと引用符が 2 つ続いて引用符の文字になるので、ツールが止まる。実行時は、書けない欄の記号を持つパターンを不変条件の違反（`Invariant.Fail`）とする。時刻の欄が時間帯だけのスケルトンは 41 個に無く、届かないので、`Date-Timezone` は持たない（同じ決定）。spike は日付の表に `dateTimeFormats` を入れて測った（10 個で約 28 KB の中にある）。
- **日時の文字の解析:** 上の「短い日付の解析」と同じ厳しい読み方で、`"yMd"` と `"jm"` をつないだ書式を読む。`"jm"` が 12 時間か 24 時間かは、上の「12 時間か 24 時間か」と同じ規則で決める。要るのは、B12 の日付と時刻を 1 つで選ぶ欄である。データは上のパターンのほかに要らない。
- **最初の週の最小の日数（CLDR の `weekData` の `minDays`）と週の番号:** 値（`LocaleData.MinimalDaysInFirstWeek`）と、その値で週の番号を出す関数（`LocaleData.WeekOfYear`）を入れる。値だけを出して関数を出さない形は採らない（`scope.mdc`）。週の番号は、UTS #35 第 4 部の「Week Data」のとおりに数える。`FirstDayOfWeek` から始まる週が、新しい年の日を `minDays` 日以上含めば、その年の第 1 週である。含まなければ前の年の最後の週である。年は 52 週か 53 週になる。同じ節は、`minDays` は月の中の週の番号にも同じに使うと書くが、月の中の週の番号は、要る部品の行が無いので出さない。要るのは、B12 の Calendar の週の番号（B12 の Grill で出すと決めた時）と、SC1 の週の番号である。spike は日付の表に `minDays` を入れて測った（ロケールに 1 バイト）。
- **週末の曜日（CLDR の `weekData` の `weekendStart`・`weekendEnd`）:** `LocaleData.WeekendStart` と `WeekendEnd` に持つ。要るのは、SC1 の稼働日の表示と、B12 の Calendar で週末を別の見た目にする時（テーマが読む状態）である。同じ節は、週末は週の始まりの前の日とは限らないので、週末の値から決めるべきだと書く。地域ごとに 2 つの曜日で、ロケールの地域は、週の始まりと同じく推定で補った地域である。増分は実装の PR が測って書く。
- **通貨の記号:** 記号は、標準の形と narrow の形だけを入れ、名前は入れない。名前を出す部品は、今の行に無い。spike は通貨のパターンだけを入れたので、記号の大きさは実装の前に測る（下の「実装の前に測ること」）。
- **時間帯の 4 個のスケルトン（`jmv`、`jmz`、`jv`、`jz`）:** ロケールの `gmtFormat` と `hourFormat` で、短い形の GMT からの差（「GMT+9」）を出す。時間帯の名前（metazone）は入れない。UTS #35 第 4 部は、`z` と `v` の書式が名前を持たない時に、短い形の GMT からの差に落とすと書く（`v` は地域の名前を経て落ちる）。名前を入れない XylemUI の結果は、その落ちた先と同じである。差を出すので、この 4 個は `DateTimeOffset` だけを受け、`DateTime`、`DateOnly`、`TimeOnly` では `ArgumentException` である。
  - **差 0（Issue #906 でオーナーが決定）:** 差 0 は、正の差のパターンで書く。短い形は `GMT+0`、長い形は `GMT+00:00` で、`fi` と `fr` は `UTC+0` である。ICU 78 の `TimeZoneFormat::formatOffsetLocalizedGMT` と同じである。UTS #35 第 4 部（CLDR 49 の版）の例にも「GMT+00:00」と「UTC+0」がある。
  - **短い形と長い形:** 短い形は時を詰めて書き、分が 0 なら、`hourFormat` の時より後ろ（区切り、分、その後ろの文字）を省く（`GMT+9`、`GMT+5:30`、`fi` の `UTC+5.30`）。ICU の `TimeZoneFormat::truncateOffsetPattern` が `hourFormat` を時の後ろで切るのと同じで、`he` の負の差（`-HH:mm` の後ろに U+200E）の `-8` には、その U+200E が付かない。長い形（`zzzz`、`vvvv`）は、`hourFormat` が `H` でも `HH` でも、時を 2 桁で書く（`GMT+09:00`。`cs` の `+H:mm` も `GMT+09:00`、`fi` の `+H.mm` は `UTC+09.00`）。ICU の `TimeZoneFormat::formatOffsetLocalizedGMT` と同じである（Issue #906 でオーナーが決定）。`vvvv` も長い GMT の形にする（同じ決定）。数字はロケールの既定の数字である。
- **2 桁の年:** 上の「短い日付の解析」の中に書いた（`yy` の窓は持たない）。

**実装の前に測ること（行 LC2 の手順。Issue #880 の Grill でオーナーが決定）:**

行 LC2 は、実装の PR の前に、次の 2 つを測って記録する（`docs/benchmarks/lc2-cldr-size.md` に足す）。spike（Issue #862）の生成器に表を足し、同じ方法（NativeAOT の Release、win-x64、ロケール 1 個・10 個・全部、ILC のマップファイル）で測る。

1. **期間の書式:** 41 個のスケルトンのうち CLDR が `intervalFormatItem` を持つものと、`intervalFormatFallback` の表。
2. **通貨の記号:** ロケールごとの、全部の通貨の標準と narrow の記号。

記録の後に実装の PR を出す。実装の PR はほかに、週末の曜日、`gmtFormat`、`root`、`tl` の入口、ロケールの組に足す 4 つの言語（`nb`、`bo`、`gsw`、`ug`。上の「ロケールの組」）、複数形の規則のメソッド（文の形と並べる）、文字体系だけに縮めた likelySubtags の表（上の「解決」の「表の置き場所」）、表を読んで整形するコード、`XylemUI.Core.dll` の増分を、同じ方法で測って書く。

LC2 で足す公開の形は、次のとおりである。

```csharp
namespace XylemUI;

// ロケール 1 つの CLDR の表（§4.11「書式」）。アプリは継承できない（コンストラクターは internal）
public abstract class LocaleData
{
    public Locale Locale { get; }
    public PluralRules Plurals { get; }            // 初めて読んだ時に作る
    public NumberFormatter DecimalFormat { get; }  // 同じ
    public NumberFormatter PercentFormat { get; }  // 同じ
    public DateNames Names { get; }                // 同じ
    public DayOfWeek FirstDayOfWeek { get; }
    public int MinimalDaysInFirstWeek { get; }     // 1〜7（CLDR の minDays）
    public DayOfWeek WeekendStart { get; }
    public DayOfWeek WeekendEnd { get; }

    // 年の中の週の番号（UTS #35 第 4 部の Week Data）。year は週が属する年（前の年の最後の週もある）
    public int WeekOfYear(DateOnly date, out int year);

    // CLDR の root の表。表の無い時に使う
    public static LocaleData Root { get; }

    // この表に別のタグを付けた表（CLDR に無いロケールの宣言）
    public LocaleData WithLocale(Locale locale);
}

// ツールが書く。ロケールの組（modern の 420 個から変種を持つ 3 つを除き、LC4 の言語の 4 つを足した 421 個と、tl の入口）ごとに 1 つ。
// 参照したプロパティのロケールだけがバイナリに残る
public static partial class CldrLocales
{
    public static LocaleData En => CldrEn.Instance;
    public static LocaleData EnGB => CldrEnGB.Instance;
    public static LocaleData Ja => CldrJa.Instance;
    public static LocaleData ZhHans => CldrZhHans.Instance;
    public static LocaleData ZhHant => CldrZhHant.Instance;
    public static LocaleData Nb => CldrNb.Instance;   // nb 自身のデータの表
    public static LocaleData Tl => CldrTl.Instance;   // fil の表に tl のタグを付けた入口（aliases.json の languageAlias）
    // ……

    // 全部のロケール。呼ぶと全部が残る（+613,376 バイト）
    public static IReadOnlyList<LocaleData> All => CldrAll.Locales;
}

public static partial class Localization
{
    // 解決したロケールの表の鍵。ウィンドウが根で置く。既定値は無い
    public static Context<IReadOnlySignal<LocaleData>> Data { get; }

    // OS が 24 時間表示を選んでいるか。ウィンドウが根で置く。既定値は無い
    public static Context<IReadOnlySignal<bool>> Use24HourFormat { get; }

    // ロケールの鍵と表の鍵を、同じシグナルから置く（アプリの中の言語の切り替え）
    public static Element Provide(IReadOnlySignal<LocaleData> data, Func<Element> content);
}

// XylemUI.Testing（LC2 で足す欄とメソッドだけ）
public sealed class HeadlessOptions
{
    public bool Use24HourFormat { get; init; }   // 24 時間表示の最初の値。既定は false
}

public sealed class HeadlessApp
{
    // 24 時間表示を変える（OS の設定の変更に当たる）。SetSystemLocales と同じ形
    public void SetUse24HourFormat(bool use24HourFormat);
}

public enum PluralCategory : byte
{
    Zero,
    One,
    Two,
    Few,
    Many,
    Other,
}

public sealed class PluralRules
{
    public PluralCategory Select(long value);
    public PluralCategory Select(decimal value);   // decimal の桁を見える小数の桁にする（1.0m は v = 1）
    public PluralCategory SelectOrdinal(long value);
}

public enum CompactStyle : byte
{
    Short,   // 1.2万、1.2K
    Long,    // 1.2 million
}

public sealed class NumberOptions
{
    public int MinimumIntegerDigits { get; init; } = 1; // 1〜999
    public int? MinimumFractionDigits { get; init; }   // 0〜999。null はパターンの値
    public int? MaximumFractionDigits { get; init; }   // 同じ
    public bool UseGrouping { get; init; } = true;
    public bool NarrowCurrencySymbol { get; init; }    // 通貨の書式だけが見る。true は narrow の記号
}

public sealed class NumberFormatter
{
    public static NumberFormatter Decimal(LocaleData locale, NumberOptions? options = null);
    public static NumberFormatter Percent(LocaleData locale, NumberOptions? options = null);
    public static NumberFormatter Currency(LocaleData locale, string isoCode, NumberOptions? options = null);
    public static NumberFormatter Compact(LocaleData locale, CompactStyle style);

    // 確保しない。destination が足りなければ false
    // ulong の版は、ulong を渡した時に decimal と double のどちらとも決まらないのを避ける
    public bool TryFormat(long value, Span<char> destination, out int charsWritten);
    public bool TryFormat(ulong value, Span<char> destination, out int charsWritten);
    public bool TryFormat(decimal value, Span<char> destination, out int charsWritten);
    public bool TryFormat(double value, Span<char> destination, out int charsWritten);

    // NodeTextWriter の差し込みに渡す struct（ISpanFormattable）。確保しない
    public FormattedNumber Of(long value);
    public FormattedNumber Of(ulong value);
    public FormattedNumber Of(decimal value);
    public FormattedNumber Of(double value);

    // string を作る。フレームの経路では使わない。long の版は、int を渡した時に decimal と double のどちらとも決まらないのを避ける
    public string Format(long value);
    public string Format(ulong value);
    public string Format(decimal value);
    public string Format(double value);
    public decimal Round(decimal value);           // この書式で見える桁に丸めた値（PluralRules.Select に渡す）

    // Decimal と Percent の書式だけ。ほかは InvalidOperationException。確保しない
    public bool TryParse(ReadOnlySpan<char> text, out decimal value);
    public bool TryParse(ReadOnlySpan<char> text, out double value);
}

public sealed class DateFormatter
{
    // skeleton は Flutter の 41 個（"yMd"、"jm" など）。ほかは ArgumentException。
    // use24HourFormat は j のスケルトンだけが見る
    public static DateFormatter FromSkeleton(LocaleData locale, string skeleton, bool use24HourFormat);

    // 日付のスケルトンと時刻のスケルトンを、ロケールの日付と時刻をつなぐパターン（dateTimeFormats-atTime か dateTimeFormats）でつないだ書式
    public static DateFormatter FromSkeletons(
        LocaleData locale,
        string dateSkeleton,
        string timeSkeleton,
        bool use24HourFormat
    );

    // 確保しない。destination が足りなければ false。
    // 時間帯のスケルトン（jmv・jmz・jv・jz）は DateTimeOffset だけを受ける
    public bool TryFormat(DateTime value, Span<char> destination, out int charsWritten);
    public bool TryFormat(DateTimeOffset value, Span<char> destination, out int charsWritten);
    public bool TryFormat(DateOnly value, Span<char> destination, out int charsWritten);
    public bool TryFormat(TimeOnly value, Span<char> destination, out int charsWritten);

    // 期間の書式（intervalFormats）。start が end より後なら ArgumentException
    // TimeOnly と DateTimeOffset の期間は置かない。時間帯のスケルトン（jmv・jmz・jv・jz）は ArgumentException
    public bool TryFormatRange(DateOnly start, DateOnly end, Span<char> destination, out int charsWritten);
    public bool TryFormatRange(DateTime start, DateTime end, Span<char> destination, out int charsWritten);

    public FormattedDate Of(DateTime value);        // ISpanFormattable の struct
    public FormattedDate Of(DateTimeOffset value);
    public FormattedDate Of(DateOnly value);
    public FormattedDate Of(TimeOnly value);
    public FormattedDateRange OfRange(DateOnly start, DateOnly end);
    public FormattedDateRange OfRange(DateTime start, DateTime end);

    public string Format(DateTime value);          // string を作る。フレームの経路では使わない

    // "yMd" の書式だけ。ほかは InvalidOperationException。確保しない
    public bool TryParse(ReadOnlySpan<char> text, out DateOnly value);

    // "yMd" と "jm" をつないだ書式（FromSkeletons）だけ。ほかは InvalidOperationException。確保しない
    public bool TryParse(ReadOnlySpan<char> text, out DateTime value);
}

// 書式と値の組。TryFormat は書式の TryFormat を呼び、format と provider は見ない。
// ToString は string を作るので、フレームの経路では使わない
public readonly struct FormattedNumber : ISpanFormattable { }
public readonly struct FormattedDate : ISpanFormattable { }
public readonly struct FormattedDateRange : ISpanFormattable { }

// 名前の幅（CLDR の abbreviated・wide・narrow・short。short は曜日だけ）
public enum DateNameWidth : byte
{
    Abbreviated,
    Wide,
    Narrow,
    Short,
}

// 名前の表。standAlone は単独で出す形（CLDR の stand-alone）、false は文中の形（format）。
// 返す string は LocaleData が持ち続けるもので、呼ぶたびには作らない
public sealed class DateNames
{
    public string Month(int month, DateNameWidth width, bool standAlone);       // month は 1〜12
    public string Weekday(DayOfWeek day, DateNameWidth width, bool standAlone);
    public string Quarter(int quarter, DateNameWidth width, bool standAlone);   // quarter は 1〜4
    public string Era(bool commonEra, DateNameWidth width);                     // false は紀元前
    public string DayPeriod(bool pm, DateNameWidth width, bool standAlone);     // 午前と午後
}
```

範囲の外の値（13 月、`Short` の月）は `ArgumentOutOfRangeException` である。`NumberOptions` の負の桁、999 を超える桁、`MinimumFractionDigits` が `MaximumFractionDigits` より大きい組、`MinimumIntegerDigits` の 0 以下は、書式を作る時に `ArgumentOutOfRangeException` である。`double` の NaN と無限大は、ロケールの記号（CLDR の `nan`、`infinity`）で出す。解析は NaN と無限大を読まない。ISO 4217 の形（英大文字 3 つ）でない通貨のコードは `ArgumentException` である。

**テスト（§12.1 の Core の層。HarfBuzz も GPU も要らないので、どの OS でも走る）:**

- **表のツール:** 同じ zip から 2 回作ると、同じバイト列になる。SHA-256 の違う zip では止まる。ロケールの数（表は 421 個と `root`、`CldrLocales` の入口は `tl` を含めて 422 個。変種を持つ 3 つが無いこと）と、複数形の規則の組の数（ツールが数えた数をテストで固定する）と、CLDR の json の値の抜き取り（`ja` の小数点、`ar` の数字、`en-GB` の週の始まり）を確かめる。日付と時刻をつなぐパターンは、`dateTimeFormats-atTime` を持つロケールではその `standard` を、持たないロケールでは `dateTimeFormats` を、日付の表と、期間の表の時刻だけの骨格のつなぎの両方に入れることを確かめる。
- **複数形:** CLDR の `plurals.json` と `ordinals.json` の、規則ごとの例（`@integer`、`@decimal`）を、全部のロケールについて選び、例の書かれた区分になる。例の文は、ツールがテストのための表に書く。テストはすべてのロケールを参照してよい（バイナリの大きさは、下の発行で測る）。
- **数値の書式:** `en`、`ja`、`de`、`fr`、`ar`、`hi`、`es-419` などで、小数、百分率、通貨、短縮の結果を、CLDR の json から書き写した期待値と比べる。インドの桁区切り、アラビア・インド数字、`minimumGroupingDigits` が 2 のロケール、偶数への丸め（`0.125` を 2 桁で `0.12`。書式文字列の丸めでは `0.13` になる。`0.135` は `0.14`）、`double` と同じ数字の `decimal` が同じ文字になること（`1.015`、`4.525`、`2.675`。百分率を含む）、桁の数の上限（999 は書け、1000 は例外）を含める。
- **数値の解析:** 全部のロケールで、書式の出した文字を読むと元の値に戻る。桁区切りの無い文字、ASCII の数字、U+0020 ともう一方の空白の桁区切り（`fr`、`ru`、`pl`）、マイナスの記号、読めない文字（`false`）を確かめる。
- **日付と時刻:** 41 個のスケルトンを、決めた日時で `en`、`ja`、`ko`、`de`、`ar` について出し、期待値と比べる。`j` のスケルトンは `use24HourFormat` の `true` と `false` の両方で、`en`（既定は 12 時間）と `ja`（既定は 24 時間）を確かめる。短い日付の解析は、全部のロケールで、出した文字を読むと元の日付に戻ること、存在しない日と書式に合わない文字が `false` であることを確かめる。
- **範囲に足したもの:** 期間の書式は、違う欄が日・月・年・時・分の時、同じ鍵の項目が無く近い骨格を使う時（`en` の `yMMMMd` は `January 3 – 9, 2026`）、近い骨格が無く `intervalFormatFallback` に落ちる時、時刻だけの骨格で日が違う時、骨格より小さい欄だけが違う時を、`en` と `ja` で、ICU の出力を書き写した期待値と比べる。つないだ書式は、`full`・`long`・`medium`・`short` の 4 つが選ばれる日付のスケルトンで確かめる。日時の解析は、出した文字を読むと元に戻ること。週の番号は、`minDays` が 1 と 4 の地域で、年の初めと終わりの週（前の年の最後の週、53 週の年）を確かめる。週末は、週末の違う地域を確かめる。固定した版（cldr-json 49.0.0 の `cldr-core/supplemental/weekData.json`）では、`IN` は日曜だけ（`weekendStart` が日曜、`weekendEnd` は `001` の日曜）、`SA` は金曜から土曜、`AF` は木曜から金曜（`ps` の推定した地域）で、木曜から始まるのは `AF` だけである。UTS #35 第 4 部の「Week Data」の例は、`weekendStart` が木曜の地域に `SA` を挙げるが、これは説明の例で、固定した版の値ではない（PR #925 でオーナーが決定）。通貨は、標準と narrow の記号を確かめる。時間帯の 4 個のスケルトンは、差が 0、正、負、分を含む（`+05:30`）時の GMT の形と、`DateTime` を渡すと `ArgumentException` であることを確かめる。
- **年の読み方:** `y` の書式で `26` が 26 年になることを確かめる。
- **区切り、午前と午後、全角の記号:** `en` の時刻を、U+202F でなく U+0020 と U+00A0 で打っても読めること、`ar` の `"yMd"` の文字から双方向の印を外しても読めること、`pm` と `PM` が同じに読めること、`ja` の `２０２６／１１／１４` と `１３：０５` が読めることを確かめる。`h` に 13 や 0 を打った文字、24 時間表示でない書式に `13:05` を打った文字は `false` である。
- **全角の数字と別名:** 数値の解析、短い日付の解析、日時の文字の解析が、全角の数字を ASCII の数字として読む（`ja` の `２０２６/１１/１４` が 2026 年 11 月 14 日になる）。全角と ASCII の混ざった文字も読む。`CldrLocales.Nb` は `nb` 自身の表で、OS の `nb-NO` に解決される。`CldrLocales.Tl` の `Locale` は `tl` で、OS の `tl-PH` に解決され、書式は `fil` の表で出る。
- **推定と解決:** UTS #35 の節の例（`zh-TW`、`zh`、`zh-HK`、`zh-SG` は `zh-Hans-SG`）と、上の「解決」の例（`zh-TW`、`sr-ME`、`zh-Hant-HK`、推定した文字体系が同じなら LC1 と同じ結果になる `fr-CA`・`de-AT`）。LC1 の解決のテストは、変えずに通る。
- **表の無い時:** 何も宣言しないヘッドレスのアプリで、`Localization.Data` が `root` の表になる。`WithLocale` で付けたタグが、解決と文字の言語に使われ、書式は元の表で出る。
- **鍵:** `Localization.Provide` で包んだ部分で、2 つの鍵が同じロケールを返す。シグナルを変えると、書式を読んでいる Effect だけが走り直す。`HeadlessOptions.Use24HourFormat` が鍵に入る。`HeadlessApp.SetUse24HourFormat(true)` を呼ぶと、`"jm"` で `en` の時刻を出している文字が、12 時間の形（`1:05 PM`。CLDR 49 の `en` では `1:05` と `PM` の間が U+202F である）から 24 時間の形（`13:05`）に変わり、同じ値でもう 1 度呼んでも Effect は走り直さない（書式を読んでいない文字の Effect も走らない）。`false` に戻すと 12 時間の形に戻る。破棄した後に呼ぶと `ObjectDisposedException` である。Windows の 24 時間表示の読み取りは、短い時刻の書式（`LOCALE_SSHORTTIME`）を読み、長い時刻の書式でないことを確かめる。`GetLocaleInfoEx` の戻り値の長さまでで切る（PR #854 のレビュー）。単一引用符の中の `H` は数えない（上の「書式のロケール」）。セミコロンで区切った一覧は、最初の書式だけを読み、単一引用符の中の `;` では区切らない（`h:mm tt;HH:mm` は 12 時間、`HH:mm;h:mm tt` は 24 時間、`'a;b'H:mm` は 24 時間）。`"jm"` の文字の確かめは、日付と時刻の書式が入る実装の 5 つ目の PR が行い、宣言と鍵の PR（実装の 3 つ目）は、シグナルの値と Effect の走り直しだけを確かめる（Issue #906 でオーナーが決定）。
- **確保:** 数値と日付の `TryFormat`、`TryParse`、`Of(value)` を `NodeTextWriter` に書く時に、確保が 0 バイトである（`GC.GetAllocatedBytesForCurrentThread`。§11.3 の Zero-Alloc ゲートと同じ確かめ方）。
- **時間:** `XylemUI.E2E` の `number-format` の場面（窓を開かない）で、`en` と `ja` の小数・百分率・USD・短い compact の書式について、decimal と double の 1 回の `TryFormat` と、`Of(value)` を `NodeTextWriter` の差し込みに書く 1 回の時間（7 回のバッチの中央値・最小・最大）と、1 回あたりの確保を測る。受け入れは NativeAOT の数で見る。
- **日付の時間:** 同じく窓を開かない `date-format` の場面で、`en` と `ja` の `yMd` と `yMMMMEEEEd`（`DateOnly`）、`jm` の 12 時間と 24 時間（`TimeOnly`）、`jmz`（+9 時間の `DateTimeOffset`）、`yMd` と `jm` をつないだ書式（`DateTime`）について、同じ 2 通りの 1 回の時間と 1 回あたりの確保を測る。受け入れは NativeAOT の数で見る。
- **大きさ（実装の PR の Verification）:** `samples/` のアプリで、`CldrLocales.En` と `Ja` だけを宣言して NativeAOT で発行し、ILC のマップファイルに、ほかのロケールの表とクラスが無いことを確かめる。増分を、宣言 1 個と 10 個と `All` で測り、spike の値と並べて書く。

**部品の文言:**

- **本体:** `XylemUI.Primitives` の部品は、英語の文言だけを持ち、アプリの文言と同じ辞書の仕組みから読む。C# やテーマに英語を直に書かない。Avalonia は 3 通りが混ざっている（リソースのキー: `src/Avalonia.Themes.Fluent/Strings/InvariantResources.xaml` 13〜15 行目、C# の直書き: `src/Avalonia.Controls/ToggleSwitch.cs` 57 行目の `"Off"`、.NET のカルチャ）。
- **翻訳:** 別のパッケージに、Flutter と同じ 82 言語を持つ（`packages/flutter_localizations/lib/src/l10n/` の `material_*.arb` は 116 ファイル）。Flutter に同じ意味のメッセージがあるもの（切り取り、コピー、貼り付け、OK、キャンセルなど）は、Flutter の ARB の訳を、BSD 3 条項の表示を付けて使う。
- **Flutter に対応する文が無いメッセージ:** 英語と日本語だけを持ち、ほかの言語は英語に落とす。82 言語の訳を確かめられる人がいないためである。どのメッセージがどの言語で英語に落ちるかの一覧を、Gallery（G1）で見せる。
- **読み方（Issue #910 の Grill でオーナーが決定）:** 部品は文言を、フレームワークの Context の鍵（`PrimitiveStrings`）から、アプリの文言と同じ形（解決したロケールの不変のオブジェクトをシグナルで返す。上の「メッセージの辞書」の「生成する API」の「不変のオブジェクトと `Use()`」。オブジェクトを表ごとに 1 つにするのは推奨で、オーナーの確認待ち）で読む。部分木ごとに替えられる。
- **つなぎ方（同じ決定）:** Primitives の英語の辞書と翻訳のパッケージは、行 LC3 のモジュールの初期化子での登録でつなぐ（上の「アセンブリをまたぐ辞書」）。アプリが宣言したロケールの訳だけが実行ファイルに残る。
- **英語に落とすメッセージ（同じ決定）:** 翻訳のパッケージの ARB に `@@x-xylem-untranslated` で書く（上の「独自の属性」）。G1 は、一覧を生成したコードの `PrimitiveStrings.UntranslatedFor(Locale)` から読む。
- **差し替え:** アプリは、部品の文言を上書きできる。生成した部品の文言の基底を継いだクラスを、部品が文言を読む Context の鍵（`PrimitiveStrings`）で渡す形にする（Flutter の形。メッセージごとの上書きと、実行時に文字列のキーで引く形は採らない。Issue #910 の Grill でオーナーが決定）。基底は、上の「生成する API」の抽象の基底クラスで、文は雛形の文を返す `virtual` のメンバーである。アプリは、変えたい文だけを上書きすればよい（Issue #982 の Grill でオーナーが決定。上の「基底のメンバーの本体」）。
  - **鍵に渡すもの（推奨、オーナーの確認待ち）:** オブジェクトを表ごとに 1 つにする（上の「生成する API」の「1 つのオブジェクトが持つもの」。推奨）と、上書きのクラスも基底のコンストラクターに表を渡す（上の「基底のコンストラクター」）。そこで、アプリが鍵に渡すのは、上書きのクラスの 1 つのオブジェクトでなく、表から上書きのオブジェクトを作る関数（`Func<LocaleData, PrimitiveStrings>`）とする。部品は、解決した表ごとに関数を 1 度だけ呼び、作ったオブジェクトを表を鍵にして持つ（上の「オブジェクトの持ち方」と同じ形）。1 つのオブジェクトを渡す形では、そのオブジェクトを作った時の表の書式が、別の表が解決した部分木でも使われる。

---

## 5. レンダリングアーキテクチャ：DisplayList + GPUバックエンド

### 5.0 DisplayList/PaintCommandとDamage

UiNodeとGPUバックエンドの間にDisplayListという中間表現を挟む。これにより2つの問題が同時に解決する。

1. **UiNodeとGPUバックエンドの結合度低下**: Metal/D3D11/wgpuの3バックエンドに加え、将来的なソフトウェアレンダラ・テストレンダラも同一のDisplayListから描画できる。
2. **Damageの正確な計算**: 「dirtyなノード」と「実際に再描画すべき画面領域」は別物である。矩形の移動・変形・不透明度変化を考慮すると、`old_rect ∪ new_rect`のunionを取る必要がある。

**DisplayListの原則**: `DisplayList`は「描画命令の列」であり、「GPU APIに近い中間表現」ではない。`PaintCommand`はGPU概念（頂点バッファ、シェーダー、テクスチャユニット等）を一切知らず、`FillRect→quad`、`GlyphRun→glyph instances`、`ClipRect→stencil/scissor`、`Transform→matrix`という変換はレンダラ側（`IRenderTarget` を実装する §5.2 のバックエンド）の責務とする。この境界を強く保つことで、将来`SoftwareRenderer`/`TestRenderer`/`PdfRenderer`等を同じDisplayListから構築できる。

```csharp
public readonly record struct CornerRadii(float TopLeft, float TopRight, float BottomRight, float BottomLeft);
// Paint・Border・BoxShadow は下の「形・塗り・影の API」（R4 の Grill）で決める。

// 論理表現。テスト・デバッガ表示・レンダラの単体テストで使う。
// 毎フレームの実体は DisplayListBuffer（§5.0.1）であり、このレコードは生成しない
public abstract record PaintCommand
{
    public sealed record FillRect(Rect Rect, Paint Fill, CornerRadii Radii, Border? Border) : PaintCommand;  // 非一様な角丸・ボーダー合成に対応(下記参照)
    public sealed record Shadow(Rect Rect, CornerRadii Radii, BoxShadow BoxShadow) : PaintCommand;
    public sealed record Image(Rect Rect, ImageHandle Handle) : PaintCommand;
    public sealed record GlyphRun(Rect Rect, GlyphInstance[] Glyphs, Color Color) : PaintCommand;
    public sealed record ClipRect(Rect Rect) : PaintCommand;
    public sealed record ClipRoundedRect(Rect Rect, CornerRadii Radii) : PaintCommand;
    public sealed record Transform(Matrix3x2 Matrix) : PaintCommand;   // System.Numerics。2Dアフィン（6要素）
    public sealed record Opacity(float Alpha) : PaintCommand;
}

public readonly record struct DamageRegion(Rect[] Rects);  // 前フレームとの差分領域(old_rect ∪ new_rect)の集合。用途は§5.0.1参照

internal static (DisplayList DisplayList, DamageRegion Damage) BuildDisplayList(UiTree tree, NodeHandle root)
{
    // dirty subtree(§2.4)が存在する場合のみ呼び出される。DisplayList全体を毎回
    // 線形に再構築する（差分パッチはしない、§5.0.1）。DamageRegionはこの再構築が
    // 必要だったことを示すフラグ的な用途と、オプションのOS通知用に算出するのみ。
    // DisplayList は FrameResource の DisplayListBuffer（§5.0.1）を指す軽量なビューである。
    ...
}
```

**SDF角丸矩形の実務上の制約**: 単一半径のSDF角丸矩形は、タブUI等で頻出する「4角の半径が異なる」形状（例: 上端のみ角丸）や、塗り色とボーダー色が異なる合成に対して、素朴な実装では表現力不足・シェーダー負荷増大・半透明時のフリンジ（黒ずみ/白抜け）を起こしやすい。`PaintCommand.FillRect`に`CornerRadii`（4角独立）と`Border?`（幅・色）を持たせ、シェーダー側で外側SDFと内側SDFを1パスで評価し、`border_color`と`fill_color`をアンチエイリアス領域で正しく線形補間する仕様をレンダリングパイプライン（§5.2各バックエンド実装）に固定する。

**描く語彙とオフスクリーンの層（D10 の Grill でオーナーが決定、Issue #167）:** Flutter（Impeller）・Avalonia（Skia）・GPUI の Windows の実装を読んで決めた（Issue #167 に行番号）。上の `PaintCommand` の一覧は、この語彙に広げる。実装は行 R4（V1 の前）と R5（V1 の後）で行う。

- **レンダラの形（Q1）:** レンダラは層を持てる形にする。層とは、中間のテクスチャに描いてから親に合成するものである。ただし、影・不透明度・矩形と角丸のクリップは、速い道として層を作らずに描く。
  - GPUI は、パスを 4× MSAA の中間テクスチャに描く所のほかは、1 パスで描く（`gpui_windows/src/directx_renderer.rs` 28・615〜720 行目）
  - Flutter は層（saveLayer）と背景のぼかしを持つ（`impeller/display_list/canvas.cc` 1736〜1780・2415〜2470 行目）
  - Avalonia は、影とぼかしを Skia の画像フィルタで描くので、どれも層になる（`Avalonia.Skia/DrawingContextImpl.cs` 330〜345 行目、`skia/src/core/SkCanvas.cpp` 261〜280 行目）
  - 層のテクスチャは、プールで使い回す。D3D11 の試作（NativeAOT、1,000 × 750 の描き先、400 × 300 の層に四角形 20 個、600 フレームの中央値、2 回）では、次のとおりだった
    - 使い回すと、層 1 つで CPU はほぼ変わらず（1.6〜2.4 µs に対して 1.8 µs）、GPU は 1 つ約 2.2 µs 増えた（10 個で 33.8 µs に対して 56.3 µs）
    - 毎フレーム作ると、CPU が層 1 つで 5〜6 µs 増え、10 個の p95 は 213〜224 µs だった
    - プールの持つメモリは、1 画素 4 バイト（400 × 300 で 480 KB）
- **グループの不透明度（Q5）:** Flutter と同じ形にする。表示リストを書くときに、子が重ならず、混ぜ方が通常の合成（SrcOver）で、色のフィルタなどが無いかを見分ける。そうなら、アルファを子に配って層を作らない。そうでないときだけ層に描いて、アルファを掛けて合成する（`display_list/dl_builder.h` 732〜773 行目、`impeller/display_list/canvas.cc` 1728〜1734 行目）。GPUI と Avalonia の既定は命令ごとのアルファだけで、子が重なる所の色が正しくないので採らない。子が重なるかの検査は、子の外接矩形を比べるので、子が多いと O(N²) になりうる（PR #239 のレビュー）。R4c の Grill で、Flutter と同じく、それまでの子の外接矩形の和集合と子ごとに 1 回比べる形に決めた。子 1 つに 1 回なので、打ち切りの上限は要らない（下の「層・クリップ・変換・`DrawingContext` の API」）
- **影（Q2）:** 角丸の矩形の影は、シェーダで解析的に描く（GPUI と同じ。`gpui_windows/src/shaders.hlsl` 913〜953 行目、x 方向は erf の近似の閉じた式、y 方向は 4 点）。
  - 持つもの: 角ごとの半径、外側と内側の影、広げ（spread）、ぼかしの半径、ずらし
  - Flutter の `rrect_blur.frag` が解析的に描くのは、4 隅が同じ半径のときだけである
  - Fluent のエレベーション（§13.2）は、これで表す。パスの形の影は行 R5 で決める
- **塗り（Q3）:** 矩形の塗りとボーダー、文字、パスの塗りに、塗り（`Brush`）を当てる。
  - 種類: 単色・線形・放射・円錐（sweep）
  - 色の数: 上限は設けない。色の並びはバッファで渡して、フラグメントシェーダで求める（Flutter の SSBO の経路、`impeller/entity/contents/linear_gradient_contents.cc` 209〜225 行目）
  - 補間: 既定は sRGB で、Oklab を選べる（GPUI と同じ、`shaders.hlsl` 317〜392 行目）
  - 色の帯を目立たせないため、ディザを掛ける
  - GPUI は線形の 2 色だけ、Flutter と Avalonia は 4 種類と 3 種類で、色の数に上限が無い
- **線・楕円・円弧（Q4）:** シェーダの SDF で描くので、1 パスのままである（Flutter の `uber_sdf.frag` と同じ）。
  - 線: 太さ、端の形（平ら・丸・四角）、破線
  - 楕円と円弧: 塗りと線
  - API と細部は、下の「線・楕円・円弧と文字の塗りの API」で決めた（R4b の Grill）。楕円の破線と楕円の円弧は行 R5 で入れる
  - 任意のパス（曲線、塗りと線、つなぎ目の形、破線）は、行 R5 の Grill で描き方を決める。候補は、CPU で三角形にして MSAA の中間テクスチャに描く GPUI の形と、ステンシルで塗ってから覆う Flutter の形
- **角丸のクリップ（Q6）:** 角丸の矩形のクリップは、命令ごとにシェーダの SDF で掛け、層を作らない。文字のグリフの命令（グレースケール・ClearType・色のグリフ）にも掛ける。角丸の枠の中のテキスト入力で、文字が角からはみ出さないためである（PR #239 のレビュー）。入れ子の扱いと矩形のクリップの掛け方は、R4c の Grill で決めた（下の「層・クリップ・変換・`DrawingContext` の API」）
- **層・不透明度・変換の中の文字（§5.0.3「ClearType」の契約、PR #239 のレビュー）:** 次のグリフは、ウィンドウの `GlyphCoverage` を上書きして `Gray` で描く（白黒の設定のときは `Aliased` のまま）。ClearType のカバレッジは下の画素の色が分からないと正しく混ぜられず、透明な ClearType の文字は意味が無いためである（GPUI のブレンドの状態の注記、`directx_renderer.rs` 1513〜1530 行目）。
  - 不透明度が 1 でないグループの中のグリフ。速い道でアルファを子に配った場合も含む
  - 層の中のグリフ
  - 変換（`Transform`）の中のグリフ。整数の画素の平行移動だけは、ClearType のまま描ける
  - この状態は、表示リストが自分の積んだ状態から知り、`DrawText` がそれを見る（R4c の Grill、下の「層・クリップ・変換・`DrawingContext` の API」）
- **背景のぼかし（Q7）:** アプリ内の Acrylic は、§13.2 のとおり v1.x のままにする。v1 の部品の範囲に要らないためである。形は、層の上に乗せる Flutter の形とする。今描いた分をテクスチャに取ってぼかし、新しい層の最初に描く（`impeller/display_list/canvas.cc` 2415〜2470 行目）。Avalonia はアプリ内ではぼかさず、OS の合成に任せている
- **利用者が描く拡張点（Q8）:** 表示リストの語彙を記録する公開の API（`DrawingContext`）を持つ。GPUI の `canvas()`、Flutter の `CustomPainter`、Avalonia の `Render` と同じ形である。生の GPU に触れる口（Avalonia の Skia のリースは `[Unstable]`）は持たず、GPU を直接使う描画は行 D11 のネイティブ描画領域に任せる
- **ヒット領域（Q9）:** v1 は、矩形と角丸の矩形にする（GPUI は矩形だけ）。任意のパスの当たり判定（Avalonia の `Geometry.FillContains`）は、行 R5 で入れる

**形・塗り・影の API（R4 の Grill でオーナーが決定、Issue #242）:** 行 R4 は 3 つに分けて実装する。

- **R4a:** 角丸の矩形（角ごとの半径）とボーダー（辺ごとの幅、1 つの塗り）、塗りを矩形の塗りとボーダーに当てること、影
- **R4b:** 線・楕円・円弧と、それらと文字に塗りを当てること
- **R4c 以降:** 角丸のクリップ（文字にも掛ける）、`Transform`、層とグループの不透明度、その中の文字のグレースケール、`DrawingContext`、角丸のヒット領域。R4c の Grill で、R4c・R4d・R4e の 3 つに分けた（下の「層・クリップ・変換・`DrawingContext` の API」）

型は次のとおりである。上の `PaintCommand.FillRect` の塗りと `Border` の色は、`Paint` である。

```csharp
// 塗り。Gradient が null なら Color の単色で、今の速い道で描く。
public readonly record struct Paint(Color Color, GradientBrush? Gradient = null);

// 作ったら変わらない。スタイルの値として 1 回作って使い回すので、フレームごとの確保は無い。
public sealed class GradientBrush
{
    public GradientKind Kind { get; }
    public float Angle { get; }                    // 線形: CSS と同じく 0 度が上、時計回り
    public Vector2 Center { get; }                 // 放射・円錐: 塗る形の箱に対する割合（0〜1）
    public float Radius { get; }                   // 放射: 箱の幅と高さの大きい方に対する割合
    public float StartAngle { get; }               // 円錐: 0 度が上、時計回り
    public ReadOnlySpan<GradientStop> Stops { get; } // 2 つ以上、位置の順。上限は無い
    public GradientColorSpace ColorSpace { get; }  // 補間の色空間
}

public enum GradientKind { Linear, Radial, Conic }
public enum GradientColorSpace { Srgb, Oklab }
public readonly record struct GradientStop(float Offset, Color Color);  // Offset は 0〜1

public readonly record struct BorderWidths(float Left, float Top, float Right, float Bottom);
public readonly record struct Border(BorderWidths Widths, Paint Paint);

// 角丸の矩形の影。Inset なら形の内側に描く。
public readonly record struct BoxShadow(Color Color, Vector2 Offset, float BlurRadius, float Spread, bool Inset = false);
```

- **表示リスト:** `DisplayList.FillRect` は、論理座標の矩形・`Paint`・`CornerRadii`・`Border?` を受け取る。今の `FillRect(x, y, width, height, Color)` は、単色・角丸なし・ボーダーなしの形として残す。`DisplayList.DrawShadow` は、論理座標の矩形・`CornerRadii`・`BoxShadow` を受け取る
  - 描く順は呼び出し側が決める。外側の影は形の前に、内側の影は塗りの後でボーダーの前に書く（Avalonia の順、`DrawingContextImpl.cs` 416〜540 行目）
  - 表示リストは、`GradientBrush` の参照を参照の並びに入れる。同じブラシが同じフレームに何度出ても、色の並びは GPU に 1 回だけ送る
- **グラデーションの位置:** 塗る形の箱に対する割合で持つ（CSS と Avalonia の `RelativePoint` の既定と同じ）。大きさの変わる部品に、そのまま使える
- **グラデーションの細部（PR #243 のレビュー、オーナー決定）:**
  - 補間は、アルファを掛けた値（premultiplied）で行う（CSS と同じ）。透明へ向かうフェードが灰色にくすまない。Oklab を選んだときも、アルファを掛けた Oklab で補間する。Skia・Flutter・GPUI の既定は掛けない値で補間する
  - 線形の長さは、色の両端が箱の角に来る CSS の長さ（|w·sin θ| + |h·cos θ|）にする
  - 放射は、v1 は円だけにする。半径は箱の幅と高さの大きい方に対する割合で、CSS の既定の楕円（farthest-corner）とは違う。楕円は要るときに足す
  - 0〜1 の外は端の色にし、繰り返し（CSS の `repeating-*`、Flutter の `TileMode`）は v1 に入れない。位置の等しい 2 つの色は、硬い境目にする
- **影の細部（PR #243 のレビュー、オーナー決定）:**
  - `BlurRadius` は CSS と同じく、ガウス分布の標準偏差の 2 倍である（σ = `BlurRadius` / 2）。Fluent 2 のエレベーションのトークン（§13.2）は CSS の `box-shadow` の値なので、そのまま渡せる。換算は 4 つとも違う。CSS の仕様は σ = 半径 / 2、Flutter は σ = 0.57735 × 半径 + 0.5（`lib/ui/painting.dart` 8712〜8714 行目）、Avalonia は σ = 0.288675 × 半径 + 0.5（`DrawingContextImpl.cs` 311〜316 行目）、GPUI は半径をそのまま σ に使う（`shaders.hlsl` 885〜930 行目）
  - `Offset`・`Spread`・`BlurRadius` は論理座標で、倍率を掛けるが画素には丸めない。影の矩形の辺は、塗りと同じく画素に丸める（W1 の丸め）。塗りの縁と影の縁がずれないためで、広げとぼかしは丸めた辺から描く
  - 外側の影は、形の内側では描かない（形で切り抜く）。CSS と同じで、半透明の塗りの下に影は透けない。Avalonia も、形の外側だけに描くクリップ（`ClipOperation = Difference`、`DrawingContextImpl.cs` 342・452・465 行目）で同じ結果になる。GPUI と Flutter は切り抜かない。シェーダが形の内側で影のアルファを 0 にする
- **角丸とボーダーの細部（PR #248 のレビュー）:**
  - 一辺の 2 つの半径の和が辺を超えるときは、表示リストが、すべての半径を同じ比で縮める。比は、辺の長さをその辺の和で割った値の最小である（CSS Backgrounds 3 の 5.5 節。Flutter と Avalonia が描く Skia の `SkRRect::scaleRadii` も同じ）。GPUI は縮めず、シェーダが各半径を短い辺の半分で切る
  - 縮めた後の半径は、短い辺の半分を超えることがある（幅 40 の箱の左上が 30、右上が 10 など）。シェーダの距離の場は、辺までの距離と、画素を含む角の正方形の円弧までの距離の最大にする。同じ辺の 2 つの角の正方形は重ならないので、画素を含みうるのは対角の 2 つの角までで、円弧の距離は 2 回求める。どの半径も短い辺の半分以下なら GPUI の式と同じ値になる
  - 距離の場に分岐は入れない。分岐を入れると、形のすべての画素が同じ側へ進む分岐でも、形の場面の GPU が 6〜10 % 延びた。2 回求める式は、半径を半分で切る式より 5 % 遅い（`docs/benchmarks/r4a-shapes.md`）
  - 影のぼかしは GPUI の式のままで、各半径を短い辺の半分で切った形をぼかす。影の切り抜き（外側の影を形の内側で消すこと、内側の影を形の内側に限ること）は塗りと同じ距離の場を使うので、影が形からはみ出さない
  - ボーダーは塗りの上に重ねる。塗りは箱全体に塗る（CSS の `background-clip` の既定、Flutter の `BoxDecoration`、Avalonia の `Border`、GPUI の `over`）。半透明のボーダーの下に塗りが透ける
  - ボーダーのある箱のグラデーションは、箱の外側の縁を基準にする。CSS はボーダーの内側の縁を基準にする（`background-origin` の既定が `padding-box`）
- **シェーダ:** 矩形のシェーダは 1 つにまとめ、角丸・ボーダー・塗りの種類・影を、インスタンスの種類で分ける。XylemUI は表示リストの順に描くので、影を別のシェーダにすると（GPUI の形）、影が来るたびに描く回数が増えるためである。インスタンスは、形の行の番号を足して 28 バイトから 32 バイトになった。R4a で測ると、今の場面（矩形 1,000 個と文字 1 行）の CPU の段は main と範囲が重なり、GPU は 110.6〜112.6 µs から 113.7〜114.7 µs になった。影 1,000 個とグラデーションの角丸 1,000 個の場面の GPU は約 1.10 ms で、そのうち影が約 0.72 ms だった（レビューの前の版で測った内訳。`docs/benchmarks/r4a-shapes.md`）
- **確かめ方:** WARP で描いた画素を読み戻し、CPU で求めた画素と、各チャネル 1 以内で比べる（今の文字のテストと同じ形）。影の CPU の基準は、シェーダの式の写しにしない。ガウス分布を数値で積分した値と比べ、erf の近似と y 方向 4 点の誤差がどれだけかを確かめる（PR #243 のレビュー）。加えて、CSS の `box-shadow` と並べた画像を、オーナーが 100・125 % で目で確かめる

**線・楕円・円弧と文字の塗りの API（R4b の Grill でオーナーが決定、Issue #251）:** Flutter（Impeller）・Avalonia と Skia・GPUI を読んで決めた（Issue #251 に行番号）。Flutter の SDF の道（`uber_sdf.frag`）は既定では切られていて、円弧と破線はいつも三角形に分けて描く。Avalonia に円弧の命令は無い。GPUI には線・楕円・円弧の命令が無く、文字の色は単色だけである。

```csharp
public enum LineCap { Flat, Round, Square }

// 破線。On を描き、Off を空ける。Offset は、線の始まりが模様のどこから始まるか。どれも論理座標。
public readonly record struct Dash(float On, float Off, float Offset = 0);

// 線。太さは論理座標で、線は形の線の中心に引く。
public readonly record struct Stroke(Paint Paint, float Width, LineCap Cap = LineCap.Flat, Dash? Dash = null);

// DisplayList に足す命令。座標・半径・太さは論理座標、角度は度（0 度が上、時計回り）。
public void DrawLine(float x1, float y1, float x2, float y2, in Stroke stroke);
public void FillEllipse(float centerX, float centerY, float radiusX, float radiusY, in Paint fill);
public void DrawEllipse(float centerX, float centerY, float radiusX, float radiusY, in Stroke stroke);
public void DrawArc(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Stroke stroke);
public void FillSector(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Paint fill);

// 文字をグラデーションで描く。箱は、ブラシの割合を測る箱で、論理座標。単色の DrawText はそのまま残す。
public float DrawText(ReadOnlySpan<ShapedGlyph> glyphs, Font font, float size, GlyphAtlas atlas, float x, float baseline,
    GradientBrush brush, float boxX, float boxY, float boxWidth, float boxHeight,
    GlyphCoverage coverage = GlyphCoverage.Gray, bool aliased = false);
```

- **線の型（Q1）:** 太さ・端の形・破線と塗りを、1 つの値の `Stroke` にまとめる（Avalonia の `Pen` と同じ形）。スタイルの値として 1 回作って使い回すので、R4a の `Border` と同じく、フレームごとの確保は無い
- **太さ（Q2）:** 太さ 0 は描かない（Avalonia と同じ）。Skia と Flutter では、太さ 0 は拡大しても 1 画素のまま描くヘアラインだが、部品にそれは要らない。1 画素より細い線は細くせず、覆う面積の分だけ薄く描く（Flutter の `ExpandRectToPixelMinimum` と同じ見え方）。太さが負か数でなければ、`ArgumentOutOfRangeException` を投げる
- **線の位置（Q3）:** 線は形の線の中心に引き、太さの半分ずつが両側に出る（Flutter・Avalonia・Skia・SVG と同じ）。内側や外側にそろえるときは、部品が形を太さの半分だけ縮めるか広げる（Flutter の `BorderSide.strokeAlign`、Avalonia の `Ellipse` が境界を縮めるのと同じ）。線の座標は画素に丸めない（Skia と Flutter と同じ。Flutter が丸めるのは軸に平行なヘアラインだけで、XylemUI はヘアラインを持たない）。画素にそろった区切り線は、`FillRect` で描く
- **端の形:** `Flat` は端で切る。`Round` は太さの半分の半円を、`Square` は太さの半分の正方形の半分を、端の先に足す（SVG の `stroke-linecap`）。長さ 0 の線と掃く角度 0 の円弧は、`Flat` なら描かず、`Round` と `Square` なら端の形だけを描く（SVG と同じ。Flutter も、長さ 0 で端の形が `Flat` なら描かない）
- **破線（Q4・Q5）:** 描く長さと空ける長さの 2 つで、論理座標である（SVG の単位、Flutter の `DrawDashedLine`、Skia の破線の速い道の 2 つの間隔）。端の形は破線の 1 本ごとに付けるので、`On` が 0 で `Round` なら点の並びになる。重なった端も 1 回だけ塗る（SVG と同じく、線全体を 1 つの形として塗る）。`On` と `Off` が負か数でないか、2 つとも 0 なら、`ArgumentException` を投げる
  - 付けられる形は、線・円（`DrawEllipse` の 2 つの半径が等しいとき）・円の円弧である。長さは、円では中心線の弧の長さ（角度 × 半径）で、円の模様は 0 度（上）から時計回りに始まる
  - 楕円の破線は行 R5 で入れる。楕円の周りの長さは画素ごとに楕円積分が要り、Skia も楕円の破線はパスに回す。それまでは、半径の違う `DrawEllipse` に破線を渡すと `ArgumentException` を投げる
  - 一点鎖線のような 3 つ以上の間隔は、行 R5 のパスの線で入れる（Avalonia は太さの倍数の配列を持つ）
- **円弧（Q6〜Q8）:** 中心と半径で決める円の円弧だけにする。部品の円弧（進み具合の輪、回るしるし）は円である。楕円の円弧は、行 R5 のパスで描く（Flutter は三角形に分けて描き、Skia もパスに回す）
  - 角度は度で、0 度が上、時計回りが正である。XylemUI の線形と円錐のグラデーション（CSS）と同じにして、円錐のグラデーションと円弧の始まりをそろえる。Flutter・Avalonia・SVG は 0 度が右（3 時）である
  - 掃く角度が負なら反時計回りで、絶対値が 360 度以上なら円になる（`DrawArc` は端の形の無い円、`FillSector` は円板）
  - `DrawArc` は開いた円弧の線で、両端に端の形を付ける。`FillSector` は中心を含む扇形の塗りである（Flutter の `useCenter`、Avalonia の `Sector`）。弓形の塗りと、中心まで閉じた扇形の線は入れない
- **太い線:** 太さの半分が半径を超える円・楕円・円弧の線は、内側の穴が無くなり、円板（円弧では、端の形を含めた扇形に近い形）になる。形の線までの距離から太さの半分を引くので、シェーダも CPU の基準も同じ形を描く（PR #252 のレビュー）
- **楕円（Q9）:** 半径が 0 なら描かない。負か数でなければ、`ArgumentOutOfRangeException` を投げる。線は楕円までの距離が正しくないと、太い線の幅がむらになる。CPU で求めた正しい距離（数値で求めた最も近い点までの距離）の基準と、各チャネル 1 以内で一致させる。式（Flutter の `uber_sdf.frag` のニュートン法 5 回、または近似式）は、実装で測って選ぶ
- **形の塗りの箱（Q10）:** グラデーションの割合を測る箱は、塗りでは形の箱（楕円の箱、扇形では円全体の箱）とし、線ではそれを太さの半分だけ広げる（Avalonia と同じ）。線分は、両端を含む箱を太さの半分だけ広げる。Avalonia は線分の箱を広げないので、水平な線で高さが 0 になる。端の形と破線は、箱に入れない
- **文字の塗り（Q11・Q12）:** グラデーションの文字は、箱を必ず受け取る。部品は自分の箱（何行もあるテキストなら全体の箱）を渡すので、行をまたいで 1 つのグラデーションになる（CSS の `background-clip: text` が要素の箱を使うのと同じ）。Avalonia はグリフのインクの箱、Flutter はキャンバスの座標を使う。既定の箱は持たない。R4b の当時は `Font` が文字の縦の大きさ（アセンダとディセンダ）を持たず、V1 の `Text` の行の高さと一緒に決めるとした。今は `Font.Ascent`・`Descent` を持つが、既定の箱は持たないままである（D9 の設計で文を直した）
  - グリフアトラスのまま描き、画素ごとにグラデーションの色を求めてカバレッジに掛ける。グレースケールと ClearType のコントラストの補正も、その画素の色で行う。Flutter はグラデーションの文字をパスに直して塗るので、ClearType にならない
  - 色のグリフ（絵文字）は、今と同じく色の不透明度だけを受け取り、その画素のグラデーションのアルファを掛ける
  - 文字の色で塗る層を持つ色のグリフ（T6・T9、パレットの 0xFFFF）は、その層をブラシの最初の色（不透明にした色）で描く。層の色はアトラスに焼き込まれるので、画素ごとに変えられない。アトラスに頼むときの文字の色（`GlyphRequest.TextColor`、キーに入る）も、この色にする。Segoe UI Emoji にこうしたグリフは無い（T6 で 3,487 個を調べた）が、ほかのフォントのために契約として決めておく（PR #252 のレビュー）
  - **表示リストの記録（PR #252 のレビュー）:** グリフの run は、今の色に加えて、形の行の番号を持つ。単色の run は -1、グラデーションの run は、ブラシの添え字と箱を書いた形の行を指す（R4a の形の行と同じ並び）。T5 の `ResolveGlyphs` が run を作り直すとき（`Rebuild`）、色のグリフの所で割った両側の run に、同じ色と形の行の番号を写す。グラデーションの run の待ちのグリフは、上の文字の色でアトラスに頼む。テストは、色のグリフと、アトラスにまだ無いグリフが混ざったグラデーションの文字を `ResolveGlyphs` に通し、割った両側の run がブラシを持つことを確かめる
  - 箱は、ほかの命令（`FillRect(x, y, width, height)`）と同じく、4 つの `float` で受け取る。公開の矩形の型（`Rect` は layout の中の型で公開していない）を、この命令のためだけに足さないためである（PR #252 のレビュー）
- **費用（Q13）:** 単色の文字と矩形の費用は変えない。`draw-text` と `frames` の GPU を main と交互に測り、ばらつきの範囲に収める。R4a で、画素シェーダの分岐はすべての画素を遅くした（PR #248）。グリフのシェーダにグラデーションを入れる形（分岐の無い形か、別のシェーダにして描く回数を増やす形か）と、線・楕円・円弧を矩形のシェーダの種類に足す形は、実装で測って選び、ここに書く
  - **選んだ形（R4b の実装、`docs/benchmarks/r4b-curves.md`）:** 線・楕円・円弧・扇形と、グラデーションの文字（グレースケールと色のグリフ、ClearType）は、それぞれ画素シェーダを分ける。描く回数は、画素シェーダの種類が変わる所で増える。矩形とグリフの画素シェーダは R4a のままである
  - 線・楕円・円弧を矩形のシェーダの種類として足した版は、矩形だけの場面（`frames`）の GPU が 3〜4 µs、R4a の形の場面（`frames --shapes`）が 3 % 延びた。そのシェーダに入った分だけ、すべての画素が遅くなる（R4a と同じ）。分けた版は、どちらも main とばらつきの範囲で同じで、線・楕円・円弧の場面の GPU も 1,073 µs から 1,050 µs に下がった
  - 線・楕円・円弧の値は、形と影の記録（`ShapeRecord`）に入れず、別の並び（`CurveRecord`）に入れる。`ShapeRecord` に足した版は、R4a の形の場面の表示リストの段が 3 µs 延びた
  - 破線は、画素の位置から近い破線だけを測る。線では前後の 2 本（画素の位置を線の長さの中に収めてから選ぶ）、円弧では 3 本である。円弧の平らな端と四角い端は円の外へまっすぐ伸びるので、円の外では 1 つ前の破線の端のほうが近いことがある。円全体では、継ぎ目（始まり）の両側の最初と最後の破線も測り、継ぎ目で接する 2 本は 1 本としてつなぐ。破線の無い円は端の無い輪である
- **確かめ方:** WARP で描いた画素を読み戻し、CPU の基準と各チャネル 1 以内で比べる（R4a と同じ）。基準は線分・円・円弧までは正しい式、楕円は数値で求めた最も近い点で求める。仕様の端の場合（`.cursor/rules/spec-checks.mdc`）として、半透明の線と破線の重なった端（`Off` が太さより短い `Round` の破線）、1 画素より細い線、長さ 0 の線、360 度を超える円弧、太さの半分が半径を超える円・楕円・円弧の線、半透明のグラデーションの文字を入れる。加えて、同じ形を SVG で描いたページと並べた画像を、オーナーが 100・125 % で目で確かめる

**層・クリップ・変換・`DrawingContext` の API（R4c の Grill でオーナーが決定、Issue #259）:** Flutter（Impeller・DisplayList）・Avalonia と Skia・GPUI を読んで決めた（Issue #259 に行番号）。

- **分け方（Q1）:** 次の順に 3 つの Issue で入れる。Q4 で上限を超えたクリップの受け皿が層なので層を先にし、全部を記録する `DrawingContext` を最後にする
  - **R4c:** 層、グループの不透明度、その中の文字のグレースケール
  - **R4d:** 角丸のクリップ（文字にも掛ける）と `Transform`
  - **R4e:** `DrawingContext` と角丸のヒット領域（§7 の `HitTestList` を作る）

```csharp
// DisplayList に足す。Pop は最後に積んだものを戻す。座標と半径は論理座標。
public void PushOpacity(float alpha);                                                       // 0〜1（R4c）
public void PushClip(float x, float y, float width, float height, in CornerRadii radii);    // R4d
public void PushTransform(in Matrix3x2 transform);                                          // System.Numerics、R4d
public void Pop();

// 利用者が描く関数に渡す値型（R4e）。DisplayList と描くノードを持つ。描く命令（FillRect、DrawText など）は
// DisplayList と同じ名前と引数で、ヒット領域も書く。
public readonly ref struct DrawingContext
{
    public DrawingScope PushOpacity(float alpha);
    public DrawingScope PushClip(float x, float y, float width, float height, in CornerRadii radii);
    public DrawingScope PushTransform(in Matrix3x2 transform);
    public void HitRegion(float x, float y, float width, float height, in CornerRadii radii);   // 描くノードの当たり（論理座標）
}

// using で終える。Dispose が Pop を呼ぶ。確保は無い（Avalonia の PushedState と同じ形）。
public readonly ref struct DrawingScope : IDisposable { public void Dispose(); }
```

- **積む API（Q2）:** 押すと戻すを、平らな命令の並びに並べて書く（Avalonia の命令の並びと同じ形）
  - 不透明度 1 と単位行列は記録しない。何も描かなかったスコープは捨てる（Avalonia の `RenderDataDrawingContext.cs` 77〜87 行目と同じ）
  - 積んでいない `Pop` は `InvalidOperationException` を投げる。積んだまま読もうとすると不変条件に反する。`Reset` は積んだものを忘れる
  - `PushOpacity` の `alpha` が NaN・負・1 より大きいときは、`ArgumentOutOfRangeException` を投げる（`Stroke` の太さと同じ扱い。PR #260 のレビュー）。クリップの幅と高さ、半径も同じで、変換の行列の要素が数でなければ同じく投げる
  - 変換・クリップ・不透明度は、押した後に書いた命令にだけ効く
- **グループの不透明度（Q3）:** 子が重ならないときは、アルファを子の色に掛けて層を作らない（D10 の Q5）
  - 重なりの検査は Flutter と同じ形にする。子の外接矩形（変換とクリップを掛けた後の物理座標）を、それまでの子の外接矩形の和集合と比べ、交われば層にする（`dl_accumulation_rect.cc` 31〜50 行目）。子 1 つに 1 回なので打ち切りの上限は要らない。和集合で比べるので、重ならない子を重なると見ることはあるが、その逆は無い
  - 入れ子のグループは、外のグループから見て 1 つの子である。文字の命令が入ったグループは層にする。グリフどうしが重なるかを調べられないためである（Flutter の `dl_builder.cc` 1849〜1855 行目）
  - 文字を含むグループの外側のグループも、すべて層にする（R4c の実装で決めた）。初めて出るグリフの箱は `ResolveGlyphs` まで分からないので、`Pop` の時点では、外側のグループが文字とほかの子の重なりを判定できないためである。層の外接矩形には、`ResolveGlyphs` が置いたグリフの四角形を足す
  - 和集合で比べるので、2 行以上に並べた子は、2 行目の 2 つ目の子が和集合と交わり、重ならなくても層になる（R4c の `frames --groups` の場面で 2 行のカードがどれも層になった）。見た目は変わらず、層の費用だけがかかる
  - GPUI と Avalonia の既定は重なりを調べないので、子が重なる所の色が正しくない
- **層（Q7）:** 層は、外接矩形の大きさの premultiplied の RGBA8 のテクスチャに描き、`Pop` の所で、アルファを掛けて親に重ねる。表示リストの順は保つ
  - 層の外接矩形は、そのときの累積のクリップと描き先の範囲との共通部分に切ってから、整数の画素に外側へ丸める（Flutter も層の範囲をクリップとの共通部分に切ってから確保する）。共通部分が空なら、子を描かない。子の位置で決まる外接矩形は、スクロールする内容や遠くへ動かした変換で描き先の外へ大きく出ることがあり、そのまま確保すると D3D11 のテクスチャの辺の上限（16,384 画素）を超えるか、1 枚で 1 GB を超えるためである（PR #260 のレビュー）
  - テクスチャはプールで使い回す（D10 の試作で、使い回すと層 1 つの GPU は約 2.2 µs）。プールには上限と、上限で断った数の数えを持たせる（`.cursor/rules/perf.mdc`）。上限は、プールが持つテクスチャの合計のバイト数である。1 枚の大きさは、上の切り方で描き先の大きさを超えない。上限のために層を作れないとき、またはデバイスにテクスチャのメモリが無いとき（`E_OUTOFMEMORY`。上限の内でも起こりうる）は、子を層なしで描き、アルファを子に配る（子が重なる所の色は正しくない。GPUI と Avalonia の既定と同じ見え方になる）。断った数は数え、層の中の文字はそれでもグレースケールで描く。デバイスを失ったとき（`GpuDeviceLostException`）とほかの失敗は、例外のまま上へ渡す
  - **プールの決めごと（R4c の実装、`docs/benchmarks/r4c-groups.md`）:**
    - 層の幅と高さは 64 画素の倍数に切り上げ、層は入る中で最も小さい空いたテクスチャを使う。大きさが数画素変わる層も、同じテクスチャのまま描ける。D10 の試作では、層のテクスチャを毎フレーム作ると CPU が層 1 つで 5〜6 µs 増えた
    - 上限は 32 MB（2,560 × 1,440 のウィンドウの層 2 枚分）。場所を空けるために捨てるのは、前のフレームでも使わなかったテクスチャだけにする。このフレームでまだ頼まれていないテクスチャを捨てると、次の層がそれを作り直す。R4c の最初の版は、画面の幅いっぱいの層が上限を超えたとき、毎フレーム作り直して GPU の p95 が 1.5 ms になった
    - 120 フレーム（60 Hz で 2 秒）使わなかったテクスチャは捨てる
    - 層は `Push` から `Pop` までテクスチャを持ち、`Pop` で重ねる描画を出した後に返す。同じフレームの後の層（兄弟の層）は、返されたテクスチャを、間にほかの層を 1 つ挟んでから使う。テクスチャの数は、同時に開いている層の数（入れ子の深さ）と 1 枚で決まり、フレームの層の総数には依らない。返したらすぐに渡す形は、層が直前の重ねる描画の読んだテクスチャに描くので、層 50 個の GPU が 657〜671 µs から 685〜733 µs に延びた。1 つ挟むと 2 枚が交互に使われ、510〜520 µs になった。2 つ・4 つ挟んでも速くならなかった。層ごとに別のテクスチャを使うと、300 × 200 の項目 100 個が不透明度を変える画面（リストの入場のアニメーション）では、層 1 つが約 330 KB で合計が 32 MB に届き、残りの層が断られる（PR #264 のレビューの見積もり）。D3D11 の即時コンテキストは命令を順に実行するので、重ねる描画がテクスチャを読んだ後に、次の層がそれを消去して描いてよい。重ねる描画は、描いた直後にテクスチャを SRV から外す
  - **描き方（R4c の実装）:** 層への描画は描き先を層のテクスチャに替えて行い、ビューポートは層の大きさにする。層の中の命令は、レンダラが書くときに座標から層の原点を引き、層の画素に移す。シェーダで原点を足す形は、層の無い場面でもすべての画素の費用になった（`frames --shapes` の GPU が約 6 µs 延びた）ので採らない。書いた後にマップしたバッファから読み戻して移す形は、そのバッファが write-combined なので遅く、層の中の矩形 1,000 個で Draw の段が約 120 µs 延びた
  - アルファを子に配るとき、単色の矩形・影・線・楕円・円弧は色のアルファに掛ける。形（角丸の矩形）は、塗りとボーダーを別々に薄くするとボーダーの下の塗りが透けるので、形の行にアルファを書き、重ねた結果に掛ける。グラデーションの線・楕円・円弧・文字は、インスタンスの色のアルファに掛ける。掛けるのは、同じシェーダを `FADED` を定義してコンパイルした変種で、グループの中の命令だけが使う。`FADED` の無いシェーダは、グループの無い表示リストのシェーダと同じ機械語になる（`D3DDisassemble` で比べた）。いつものシェーダに掛け算を入れた版は層の無い `frames --shapes` の GPU を約 5 µs 延ばし、`false` に畳まれる `bool` の引数で分けた版も、コンパイラの命令の並べ方が変わって約 2 % 延ばした
  - **層の費用（R4c の実装、`docs/benchmarks/r4c-groups.md`）:** 1 行 10 個の矩形のカード 100 枚の場面で、層 1 つの GPU は約 8 µs、CPU（Draw の段）は約 0.3 µs だった。D10 の試作の約 2.2 µs より大きい。層ごとに別のテクスチャを使った版（約 10〜11 µs）では、層への描き込み（約 6 µs）と重ねる描画（約 4.5 µs）に分かれ、描く回数（200 回増やして 21 µs）・消去・定数バッファの書き込み・描き先の切り替えのどれを抜いても下がらなかった。下げる仕事は行 Q4 で行う
- **文字のグレースケール（Q6）:** 表示リストは自分の積んだ状態を知っている。`DrawText` は、層・1 でない不透明度・物理座標で整数の平行移動でない変換の中にいるとき、グリフの種類を `Gray` にする。引数は足さない
- **角丸のクリップ（Q4）:** どの種類の命令にも掛ける（矩形・形・影・線・楕円・円弧・扇形・どの種類のグリフも）
  - 画面の軸に沿った矩形のクリップは、表示リストが 1 つの矩形にまとめ、状態の画素のシェーダが距離で掛ける（R4d の実装で決めた）。設計は頂点シェーダの `SV_ClipDistance` の 4 つの面で掛けるとしていた（GPUI の `shaders.hlsl` 111〜115 行目）。しかし、100 枚のカードを矩形で切る場面（`frames --scopes rect`）の GPU は、面で 204〜324 µs、距離で 118〜174 µs だった（RTX 3060 Ti）。画素に合わせた矩形では、画素の中心は辺から半画素離れているので、距離で掛けても覆いは 1 か 0 になり、面と同じ画素になる。変換が回すか斜めにする矩形のクリップは、半径 0 の角丸のクリップとして、画素ごとにその座標の距離で掛ける。面のクリップは縁をなめらかにできず、回った縁が階段状になる
  - 矩形のクリップの辺も、W1 の丸め（§6.1.1「ピクセルスナップ」）で画素に合わせる。条件は矩形の命令と同じで、変換が物理座標で整数の平行移動のときだけである。丸めないと、画素に丸めた子の矩形の辺とクリップの辺が半画素ずれ、クリップの縁に細い線や隙間が出る（PR #260 のレビュー）
  - 角丸のクリップは、画素ごとに距離で掛け、縁は覆う面積でなめらかにする。距離は、押したときの変換の逆でクリップの座標に戻してから求める
  - 入れ子は、矩形どうしを 1 つの矩形にまとめ、一方が他方を含む角丸どうしを内側の 1 つにまとめる（Skia の `ClipStack.cpp` 654〜710 行目）。含むかは、同じ座標の 2 つのクリップで、一方の矩形の四隅がもう一方の中にあるかで調べる。両方とも凸なので、含むと判定したものは本当に含む（含んでいても判定しないことはある）。角丸のクリップが矩形のクリップを含むときは、角丸のほうを落とす
  - まとめた後に解析的に掛ける角丸の数の上限は 2 である（R4d の実装で測って決めた。Skia は 4、`ClipStack.cpp` 1185 行目）。上限を超えたら、外側のクリップの中を層に描き、層を重ねるときに外側のクリップを掛ける。画素ごとのクリップは、命令が覆う画素の数だけ費用がかかり、層を重ねる描画は外側のクリップを 1 画素に 1 回だけ掛ける。窓を 4.5 回覆う場面では、角丸を 3 つ画素ごとに掛けると GPU が 1,638 µs、3 つ目から層にすると 957 µs だった。0.5 回覆う場面では 323 µs と 410 µs だった。損（87 µs）より得（681 µs）が大きいので 2 にした（`docs/benchmarks/r4d-clips.md`）
  - クリップの層の子は、上限を超えた角丸のクリップ（とその内側のもの）だけで描く。層がプールの上限やメモリで断られたときは、子をクリップの層の外側の状態で描き、層のクリップは掛けない
  - グループの層の中では、グループの外側のクリップを子に掛けず、層を重ねるときに一度だけ掛ける。子ごとに掛けると、クリップの縁で重なる子の色が変わる（縁の覆いが c の画素で、赤の上の黒が c・赤 + c・黒・(1 - 0.5c) になる。R4d のテストで見つけた）。そのため、角丸のクリップは押したときのグループの数を持ち、層の中の状態は、層のグループより外で押したクリップを落とす。アルファを子に配るグループは、子が重ならないので、子ごとに掛けても同じである
  - Flutter は深度バッファで掛け、縁のなめらかさを MSAA に頼る（`clip_contents.cc` 70〜166 行目）。XylemUI は MSAA を使わないので採らない
  - クリップの無い命令の費用は変えない。R4b で、画素シェーダに入ったコードの分だけすべての画素が遅くなった（`.cursor/rules/perf.mdc`）。クリップか、移動でない変換の中の命令だけを、`STATED` を定義してコンパイルした別の変種で描く（R4d の実装で測って選んだ）。どの命令もその変種で描く版は、`frames` の GPU が 114 µs から 156〜158 µs、`frames --shapes` が 1,102〜1,103 µs から 1,351〜1,352 µs、`frames --curves` が 1,048〜1,051 µs から 1,345〜1,346 µs に延びた。`STATED` の無いシェーダは main と同じ機械語である（`fxc` で比べた）。変種の 10 個は、レンダラを作るときから 1 つずつ別のスレッドでコンパイルし、状態の最初の描画が待つ。スレッドは .NET のスレッドプールでなくレンダラが作る（アプリの仕事でスレッドプールが埋まると後回しになる。T5 のグリフのワーカーと同じ理由、`docs/design-decisions.md`）。スレッドはデバイスの参照を持つので、レンダラを閉じるときはコンパイルを待たず、最後のスレッドがシェーダとデバイスを放す。ほかのシェーダと一緒にコンパイルすると、起動から最初の表示までが約 730 ms から約 1,420 ms に延びた。裏でコンパイルしても、クリップの無い起動は main より 40〜60 ms 長い（`docs/benchmarks/r4d-clips.md`）。アプリの最初のフレームにはたいていクリップがあるので、作るときから始めて最初のフレームと重ねる。コンパイルを実行時にしない仕事は行 C0 で、この差もそこで無くなる
  - **状態（R4d の実装）:** クリップと変換は、表示リストの命令の並びに `PushState` として書く（`PushOpacity` と同じ形）。状態は、レンダラが掛ける変換（物理画素への変換）、文字の拡大率、まとめた矩形、画素ごとに掛ける角丸のクリップ（上限まで）、描けるものの外接矩形を持つ。命令は並びの位置で状態を受け取り、グリフの run も同じである（run の属性にはしない）。`ResolveGlyphs` の `Rebuild` は並びの順を保つので、割った run は同じ状態の中にある。状態の中の命令は、インスタンスの横の 2 つ目の頂点バッファで状態の番号を持つ
  - グループの外接矩形は、子の外接矩形を変換を通した物理画素で、状態の外接矩形に切ってから足す。層の大きさは、子が描けるものだけになる
- **`Transform`（Q5）:** `System.Numerics.Matrix3x2` の 2 次元のアフィン変換で、遠近は持たない（Flutter も遠近の無いときは 2×3 で記録する、`dl_op_records.h` 422〜441 行目）
  - 論理座標の変換である。物理座標は、変換した論理座標に表示リストの倍率（`Scale`）を掛けたものである。押した変換は、今の変換の内側に掛かる（後に押したものが先に点に掛かる）
  - 頂点シェーダが四隅に掛ける。形の距離は、変換の逆で戻した座標で求める。四隅は 1 物理画素だけ外へ広げ、回った縁も覆う面積でなめらかにする。距離は、変換が 1 単位で覆う物理画素（面積の拡大率の平方根）を掛けてから覆いにする。拡大率が軸で違う変換では近似である。x に 1 倍・y に 4 倍の変換（1 単位が 2 物理画素）では、左右の縁は 0.5 画素、上下の縁は 2 画素でなめらかになる。平面を潰す変換（拡大率 0）の中は何も描かない。その中のクリップは空の矩形になり、グループの外接矩形も空になるので、層を作らない
  - 平行移動だけの変換は、表示リストが命令を書くときに座標へ足し、状態を作らない（R4d の実装で決めた）。スクロールのような移動の中の命令は、移動の無い命令と同じ道で描ける
  - 矩形の辺を画素に合わせる W1 の丸めは、変換が物理座標で整数の平行移動のときだけ行う。丸めてから整数の移動を足すので、移動しても矩形の幅は変わらない
  - 変換の中のグリフは、変換の拡大率の大きいほうの大きさでアトラスに描き、回転と斜めは双線形でサンプルする（Flutter の `text_contents.cc` 216〜235・325〜333 行目）。グレースケールで描く（上の契約）。双線形は 4 つのテクセルを読み、グリフの箱の外は 0 とする（アトラスのグリフの周りの 1 画素の余白と同じ）
  - 文字の拡大率は状態が持つ。グリフの箱とアトラスのテクセルは、ほかの命令の座標より拡大率だけ細かい画素にあり、レンダラが拡大率で割って命令の座標に戻す。物理画素で与えるグリフの run（`GlyphRun`）は、拡大率 1 の状態を自分で書く。グリフのインスタンスは今の整数の矩形のままで、回転した四角形は頂点シェーダが状態の変換から作る
  - 拡大率はアトラスのキー（`GlyphKey.PixelSize`）に入るので、拡大率が毎フレーム変わる変換の中の文字は、フレームごとに新しいグリフをアトラスに描く。同じ 1 行を 10 行（毎フレーム新しいグリフが約 23 個）拡大率を変えながら描く場面（`frames --scopes zoom`）の表示リストの段は 358〜381 µs で、拡大率を変えない場面の 50〜52 µs より約 310 µs 長かった（p95 は 467〜483 µs）。グリフ 1 つ約 13 µs で、T5 のワーカーが初めて出るグリフを描く費用（8 個で 281〜555 µs、1 つ 35〜69 µs、`docs/benchmarks/t5-glyph-workers.md`）に収まる
- **ヒット判定（Q8）:** §7 の `HitTestList` の項目は、ノードの矩形と角の半径を持ち、クリップ（まとめた矩形と、上限までの角丸）と変換は表示リストの状態から読む（R4e の Grill）。点は、描画と同じ距離の式で、ノードの角丸の内側で、どのクリップの内側でもあるときに当たる。Flutter の `ClipRRect` は、`clipper` を渡さないと大きさの矩形で判定し（渡すと `RRect.contains` で角まで判定する）、Avalonia は表示リストの中の角丸のクリップを矩形で判定するので、見えない角の子に当たる（`proxy_box.dart` 1733〜1742 行目、`src/Avalonia.Base/Rendering/Composition/Drawing/RenderDataStream.HitTest.cs` 85〜91 行目）
- **`DrawingContext`（Q9）:** 表示リストとヒットテストの一覧の両方に書く値型で、利用者が描く関数に渡す（GPUI の `canvas`、Flutter の `CustomPainter`、Avalonia の `Render` と同じ）。`Push*` は `using` で終える `DrawingScope` を返す
- **ヒット領域と `DrawingContext`（R4e の Grill でオーナーが決定、Issue #272）:** GPUI・Flutter・Avalonia を読んで決めた（Issue #272 に行番号）
  - **書き方:** 描く関数は `DrawingContext.HitRegion` で当たりを明示する（GPUI の `insert_hitbox` と同じ形、`crates/gpui/src/window.rs` 5205 行目）。描いた命令から当たりを作らない（Avalonia は命令ごとに判定し、背景を描かない部品は当たらない）。レイアウトの矩形を当たりにもしない（Flutter の `CustomPainter.hitTest` の既定は矩形全体）。フレームワークの部品も、自分の箱（矩形と角の半径）を同じ `HitRegion` で書く
  - **書くノード:** ポインタのハンドラ・ホバー・カーソルを持つノードだけが書く（GPUI の `should_insert_hitbox`、`elements/div.rs` 2407〜2432 行目）。飾りのノードは後ろへのポインタを遮らない（GPUI と、Flutter の既定 `deferToChild`）。ハンドラが無くても遮る印（GPUI の `BlockMouse`、Flutter の `opaque`）は、V1c で `BlocksPointer` にした（§7「ポインタの入力」の「遮る印」）。逆に、ハンドラを持つノードの部分木を当たらなくする印は、P02d で `.HitTestVisible(false)` にした。印のあるノードの部分木では、どのノードも書かない（§7.3「後ろへ通す印」）。ホバーの見た目（`Hovered`・`Pressed` の `PaintStyle`）を持つノードも書く（GPUI の `should_insert_hitbox` も hover のスタイルで入れる）。capture と bubble の経路は、当たったノードから木の親をたどって作る
  - **呼ぶ時機:** 利用者の描く関数は、表示リストを作るたびに呼ぶ（§5.0.1 の全体線形再構築。GPUI と同じ）。ヒット領域も表示リストと一緒に作り直す。無効にされたときだけ呼んで命令を取っておく形（Avalonia、Flutter の `markNeedsPaint`）は採らない。変わらない部分木の描き直しを省く仕組み（Flutter の `RepaintBoundary`、GPUI の `reuse_paint`）は、行 R6 で測って決める（§5.0.1、D16 の Grill）。どのノードの関数を呼ぶかの順と段は、§5.0「描画の段とフレームの駆動」で決めた（V1b の Grill、Issue #308）
  - **クリップと変換:** 項目は、ノードの矩形と角の半径を命令と同じ座標（物理画素、移動を足し、整数の画素の移動なら辺を画素に置いた値）で持ち、表示リストの状態の番号（R4d の `StateRecord`：変換、まとめた矩形、上限までの角丸）を持つ。クリップの層の中の項目は、層を重ねる状態も、グループの記録を通してたどる。描画と同じ値と同じ距離の式で判定するので、見える画素と当たりが一致する
  - **座標:** `HitRegion` は論理座標で受け取り、表示リストの命令と同じ倍率と丸めで物理画素の項目にする。`HitTest` は、Win32 のクライアント座標（物理画素）をそのまま受け取る。整数の座標は画素の左上の角を指すので、0.5 を足した画素の中心で判定する。描画が画素の覆いを決めるのと同じ点で、角のまま判定すると、右と下の辺の 1 画素外まで当たる（PR #277 のレビュー）。論理座標に割ってから掛け直すと、描画の画素の丸めと当たりが食い違うことがあるためである。§6.1.1 の「ポインター」の倍率で割る変換は、当たったノードのハンドラに渡す座標にだけ掛ける
  - **置き場:** 一覧は `DisplayList` の中に置き、同じ `Reset` とスコープの積み重ねを使う。理由は、描画と同じ状態の記録（切り抜き・変換・層）で当たり判定をし、角丸や回転した切り抜きでも画素と一致させるためである（D3 の Grill、Issue #441）。GPUI は一覧を分けるが、判定は矩形で、角丸と回転を持たない（`crates/gpui/src/window.rs` 1165〜1187 行目）。Avalonia も角丸の切り抜きを矩形で判定する（`src/Avalonia.Base/Rendering/Composition/Drawing/RenderDataStream.HitTest.cs` 85〜91 行目）。分けると、状態の記録を写すことになる（項目ごとに写す形は R4e の Grill で採らなかった）。描画のスレッドを分ける、描画をキャッシュする、同じフレームのホバーが要ると測って分かる、のどれかが来たら、分ける形を考え直す。ヒット領域だけを書いたスコープも「何も描かなかったスコープ」として捨てない
  - **確かめ方:** 点を 1 つずつ当て、CPU で計算した描画の覆い（0.5 以上）と一致する。覆いは、ノードの形とそれぞれのクリップについて別々に見る（距離が 0 以下）。画素の色は覆いの積なので、形の縁とクリップの縁が同じ画素を通る所では、色と当たりが半画素ほど違うことがある（R4e の実装で決めた）。端の場合として、角丸の角のすぐ外、回転した角丸のクリップの中、上限を超えた入れ子のクリップ（層）の中、拡大率 0 の変換の中（何も当たらない）、重なったノードの手前と奥を入れる。費用は、下の R4c・R4d の「確かめ方」の場面（ヒット領域も無い）に加えて、項目を書く費用（1 項目の ns）と 1,000 項目の判定の時間を測る。どれも割り当て 0。R4e の実装では、1 項目を書くのが約 21 ns（矩形 1 つは約 9 ns。項目が 56 バイトあり、半径を確かめて縮めるため）、1,000 項目の判定はスコープの外で約 9 µs、回転と角丸のクリップの中で約 39 µs だった（`docs/benchmarks/r4e-hits.md`）
- **確かめ方:** WARP の画素を CPU の基準と比べる（R4a・R4b と同じ）。仕様の端の場合として、重なる子と重ならない子のグループ、入れ子のグループ、文字の入ったグループ、描き先の外へ大きく出る層と描き先の外だけにある層、プールの上限で作れない層、NaN と範囲外の不透明度、変換の中のクリップの辺と子の矩形の辺、上限を超える入れ子の角丸のクリップ、回転した変換の中の角丸のクリップとグリフ、整数と端数の平行移動の中の ClearType を入れる。費用は、層・クリップ・変換の無い場面（`frames`・`frames --shapes`・`frames --curves`）が main とばらつきの範囲で同じであることを確かめる

**描画の段とフレームの駆動（V1b の Grill でオーナーが決定、Issue #308）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。木をたどって表示リストを作る段と、フレームを頼んで回す型を足す。型は V1b で internal として入れた。V1d で、描く関数（`DrawFunc`）と `Rect` を公開し、ノードの見た目は `Element` のメソッドチェーンで書く形にした（§2.13「部品の API」）。

```csharp
// 箱の見た目と描く関数。持つノードだけが UiNode.Visual に参照を持つ（見た目の無いノードは null）。
// 木が、最初の setter のときに作ってノードに持たせる。呼び出し側は作らず、ほかのノードと分け合わない
internal sealed class NodeVisual
{
    public BoxShadow? Shadow { get; internal set; }   // 影（R4a）
    public Paint? Background { get; internal set; }   // 背景（色かグラデーション）
    public CornerRadii Radii { get; internal set; }   // 角の半径
    public Paint? BorderPaint { get; internal set; }  // 枠線の塗り。幅は LayoutStyle.Border（下の「枠線の幅」）
    public DrawFunc? Draw { get; internal set; }      // 利用者の描く関数
    // 以下は V1c（下の「不透明度・変換・擬似状態」）
    public Color? Foreground { get; internal set; }   // 子孫の文字の葉に渡す色。null なら祖先から受け継ぐ
    public float Opacity { get; internal set; } = 1;  // 部分木の不透明度（0〜1）
    public Matrix3x2? Transform { get; internal set; } // 部分木の変換。原点はノードの中心
    public PseudoStyles? States { get; internal set; } // Hovered・Pressed の見た目。持つノードだけ（下の「大きさ」）
}

// 疑似状態ごとに重ねる値（§2.13）。SetHoveredStyle か SetPressedStyle の最初の呼び出しで木が作る（V1c、PR #319 のレビュー）
internal sealed class PseudoStyles
{
    public PaintStyle? Hovered { get; internal set; }
    public PaintStyle? Pressed { get; internal set; }
}

public delegate void DrawFunc(DrawingContext context, Rect bounds);   // bounds は絶対座標の箱（論理座標）

// TextLeaf（§3.2「文字の葉」）に足す
public Color? Color;                         // 文字の葉の自分の色。null なら祖先から受け継ぐ（V1c で Color? にした）

// UiTree に足す
// 描画の状態の setter。前と等しい値なら何もしない（デリゲートは参照で比べるので、描く関数は同じ実体を渡し続ける）。
// 違えば ChangeKind.Color で描画だけをやり直す。
// 最初の 1 回だけ NodeVisual を作り、その後の変更は割り当てない
public void SetShadow(NodeHandle node, BoxShadow? shadow);
public void SetBackground(NodeHandle node, Paint? background);
public void SetCornerRadii(NodeHandle node, CornerRadii radii);
public void SetBorderPaint(NodeHandle node, Paint? paint);
public void SetDraw(NodeHandle node, DrawFunc? draw);
public void SetTextColor(NodeHandle node, Color? color);     // 文字の葉でなければ InvalidOperationException。V1c で Color? にした
public void SetForeground(NodeHandle node, Color? color);     // V1c。どのノードでも。子の文字の葉が受け継ぐ
public void SetOpacity(NodeHandle node, float opacity);       // V1c。0〜1 の数でなければ ArgumentOutOfRangeException
public void SetTransform(NodeHandle node, Matrix3x2? transform); // V1c。要素が有限の数でなければ ArgumentOutOfRangeException
public void SetHoveredStyle(NodeHandle node, PaintStyle? style); // V1c。Opacity と Transform は上と同じ検査
public void SetPressedStyle(NodeHandle node, PaintStyle? style);
internal Action? FrameNeeded;                // 印の無い状態から最初の印が付いたときに 1 回呼ぶ

// 描く先。D3D11Renderer が実装する（Core から Rendering.D3D11 へ InternalsVisibleTo）
internal interface IRenderTarget
{
    void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas);   // P02d。奥から順に重ねる。消すのは最初の前だけ（§7.3）
    void Present();
}

// ウィンドウ 1 つのフレームを動かす
internal sealed class WindowFrames
{
    public WindowFrames(UiTree tree, NodeHandle root, IRenderTarget target, GlyphAtlas atlas, IFrameScheduler scheduler);
    public void RunFrame();                                       // IFrameScheduler のコールバック
    public void Resize(Size size, float scale);                   // 同期リサイズ（§2.11.1）
}
```

- **ノードが描くもの:** 箱の見た目（影・背景・角の半径・枠線）はフレームワークが描き、利用者の自由な描画は描く関数で受ける。比べた 3 つも、箱の見た目はフレームワークが描く（Flutter の `RenderDecoratedBox`、`proxy_box.dart` 2473〜2512 行目。Avalonia の `Border.Render`、`Border.cs` 179〜189 行目。GPUI の `Style::paint`、`style.rs` 688〜753 行目）。自由な描画は別の口で受ける（Flutter の `CustomPaint`、GPUI の `canvas`）。文字の色は文字の葉が持ち（`TextLeaf.Color`）、§3.2 の `TextStyle` には入れない（layout に効かないため）。V1c で、持たない文字の葉は祖先の `NodeVisual.Foreground` を受け継ぐ形にした（下の「不透明度・変換・擬似状態」の「文字の色」）
- **描画の状態の変え方:** 箱の見た目は、`UiTree` のフィールドごとの setter で変える。`NodeVisual` は木が最初の setter のときに作ってノードに持たせ、その後の変更は同じ実体のフィールドを書き換えるだけなので、割り当てない（ホバーの遷移のように毎フレーム色が変わる場面、§2.7）。呼び出し側は `NodeVisual` を作らず、書き換えもしない（setter が internal）。書き換えたのに印が付かない誤りと、1 つの実体を複数のノードで分け合う誤りを、型で防ぐ（PR #309 のレビュー）。`PaintStyle`（§2.13 の疑似状態）は、この `NodeVisual` の値の上に重ねる。不透明度と変換（`PaintStyle.Opacity`・`Transform`、§2.7 の退場のアニメーション）の基本の値も `NodeVisual` に持つ（V1c の Grill、下の「不透明度・変換・擬似状態」）
- **枠線の幅:** 枠線の幅の持ち主は `LayoutStyle.Border` で、layout はこの幅で中身を置く。描画の段も同じ幅で枠線を描き、`NodeVisual` は塗り（`BorderPaint`）だけを持つ。2 か所に幅を持つと、枠線の太さと中身の位置がずれる（PR #309 のレビュー）。描画の段は幅を解き直さず、layout が確定（commit）したときに解いた枠線の幅を、確定した矩形と一緒に `LayoutState` に残して読む（`LayoutState.Border`）。文字の葉の行を置く内容の箱にも、同じ理由で、確定したときの余白と枠線の幅を残す。使うのは文字の葉だけなので、`TextLeaf.PaddingBorder` に持ち、ほかのノードを大きくしない（V1b の実装で足した。PR #313 のレビュー）。layout は、% の幅を解く基準を場合ごとに変える。Block と Flex の子は親の幅の入力（`input.ParentSize.Width`）、親の幅が未定のときは自分の外側の幅（`LayoutEngine.Block.cs` の `Maybe.Or(parent.Width, outerWidth)`）、Flex の項目は容器の内側の幅、絶対配置の子は containing block の幅、根はビューポートである。描画の段がこの規則をもう 1 つ持つと、% の枠線で layout と食い違う（PR #309 の再レビュー）。V1b の実装で `Unsafe.SizeOf<UiNode>` は 536 から 560 バイトになり（描画の状態の参照 8 と、枠線の幅の `Edges` 16。詰め物には入らなかった）、L1a の layout の場面は main と交互に 4 巡測って、どの指標も遅くならなかった（`docs/benchmarks/v1b-draw-stage.md`）
- **箱の見た目は参照 1 つ:** `NodeVisual` を class にして、`UiNode` は参照を 1 つ持つ（8 バイト）。struct で埋め込むと、見た目の無いノードも約 104 バイト大きくなる（見積もり: 影 `BoxShadow?` 32、背景 `Paint?` 24、半径 16、枠線の塗り `Paint?` 24、関数の参照 8。詰め物の分は実装で `Unsafe.SizeOf` で確かめる）。文字の葉の状態（§3.2）と同じ考え方である。§2.5 の `PaintState` の struct は作らない
- **座標:** 描画の段は、根から木を上にたどる順に下りながら、親の原点に `LayoutState.Rect` の位置を足していき、絶対座標の箱を作る。描く関数にはその箱を渡す。GPUI も絶対座標の箱を渡す（`window.rs` 5285〜5286 行目）。Flutter は親から積み上げた原点を渡し（`box.dart` 3390 行目）、Avalonia は自分の座標で描いて、合成の段で原点を足す（`Visual.Composition.cs` 137 行目）。表示リストの命令とヒット領域は、もう絶対座標の論理座標で受け取る（R4e）ので、同じ座標をそのまま渡す
- **描く順:** 1 つのノードの中では、影（`DrawShadow`）、背景と枠線（`FillRect` の 1 つの命令、R4a）、描く関数、子の順。ノードどうしは木の順（親が先、子は並びのとおり）。枠線を子より先に描くのは、Flutter（`box_decoration.dart` 571〜582 行目）・Avalonia（`ServerCompositionVisual.Render.cs` 165 行目で自分の命令を子より先に描く）と CSS で、GPUI は子の後に描く（`style.rs` 742〜753 行目）。z-index は持たない。Flutter は子の並びのとおり（`stack.dart` 712〜713 行目）、Avalonia は `ZIndex`（`Visual.Composition.cs` 51〜61 行目）、GPUI は `defer_draw` の優先度（`window.rs` 4504 行目）。前面に出す仕組みは、ポップアップの行 P02d で、描画ルートごとの表示リストを重ねる形にした（§7.3「表示リスト」）。`overflow` が `Visible` でない箱は、文字の後、子の前に、子を padding の箱で切る。スクロールする箱は、その中で子を −offset 平行移動する（§3.4.1「スクロールする箱」、V2 の Grill）
- **文字の葉:** layout で確定した幅の項目（§3.2 の `LineBreakCache.Committed`）の行を、表示リストに描く。`LaidGlyph`（論理ピクセルの幅とずれ、run の番号）の行を描く命令を、`DisplayList` に internal で足す。行のベースラインは、計測と同じ行の高さの関数（§3.2「行の高さ」）で求める。色は、解決した後の文字の色（下の「不透明度・変換・擬似状態」の「文字の色」）。比べた 3 つも、layout の結果をそのまま描く（Flutter の `TextPainter.paint`、`text_painter.dart` 1322〜1358 行目。Avalonia の `TextLayout.Draw`、`TextLayout.cs` 295〜307 行目。GPUI の `WrappedLine::paint`、`text_system/line.rs` 460 行目）
- **描く関数の例外（V1d の Grill、PR #313 で送った点）:** 描く段は、利用者の描く関数の呼び出しを囲む。投げた例外は `ReactiveRuntime.UnhandledExceptionHandler` に渡し、関数が開いたスコープ（`PushOpacity`・`PushClip`・`PushTransform`）を呼ぶ前の深さまで閉じてから、そのノードの文字の葉と子、兄弟を描き続け、フレームを Present する。表示リストに、スコープの深さを読む口と、その深さまで閉じる口（internal）を足す。V1d の前は、印を消した後に表示リストが途中で終わり、Present しなかった。Flutter は描画の例外を `FlutterError.reportError` で報告して、親が兄弟を描き続け、フレームを出す（`rendering/object.dart` 3579〜3585 行目、`PaintingContext.paintChild` 249〜267 行目。`CustomPainter` の `canvas.save()` は戻さない、`rendering/custom_paint.dart` 583〜593 行目）。Avalonia は、`Dispatcher.UnhandledException` を受ける人がいなければアプリを落とす（`Avalonia.Base/Threading/DispatcherOperation.cs` 290〜317 行目、`Dispatcher.Exceptions.cs` 49〜133 行目）。GPUI は描く関数の panic を捕まえない（`gpui/src/elements/canvas.rs` 74〜88 行目）
- **`Hidden`:** 描画の段は、`LayoutStyle.Hidden` のノードを部分木ごと飛ばす。ヒット領域は描画と一緒に書く（R4e）ので、当たりも同時に消える。Avalonia の `IsVisible`（`ServerCompositionVisual.Render.cs` 61 行目）、GPUI の `display: none`（`div.rs` 2084 行目）、Flutter の `Offstage`（`proxy_box.dart` 3939〜3943 行目）と同じ
- **不透明度・変換・擬似状態（V1c の Grill でオーナーが決定、Issue #318）:** 描画の段は、1 つのノードで次の順に進む
  1. `Hidden` なら部分木ごと飛ばす（上の「`Hidden`」）
  2. 見た目を解決する。`NodeVisual` の基本の値に、Hovered のフラグ（§7「ポインタの入力」）が立っていれば `States.Hovered` の `PaintStyle` を、Pressed が立っていれば `States.Pressed` を、この順に重ねる。`PaintStyle` の値が `null` の欄は下の値のまま、値のある欄は置き換える。`Transform` も掛け合わせずに置き換える。Avalonia のスタイルの setter は値を置き換え（`:pointerover` などの擬似クラスは `Avalonia.Base/Input/InputElement.cs` 980〜982・1069〜1072 行目で立つ）、GPUI の `hover` と `active` もスタイルを上書きする（`gpui/src/elements/div.rs` 844〜860・1565〜1580 行目）
  3. 変換があれば `PushTransform` で部分木（影・箱・ヒット領域・描く関数・文字・子）を包む。原点はノードの境界の箱の中心で、絶対座標の中心を `c` として、`Matrix3x2.CreateTranslation(-c) * transform * Matrix3x2.CreateTranslation(c)` を積む（System.Numerics の行ベクトルの順）。Avalonia の `RenderTransformOrigin` の既定は中心で（`Avalonia.Base/Visual.cs` 64〜101 行目、`Visual.Composition.cs` 137〜169 行目で `-origin · RenderTransform · origin`）、CSS の `transform-origin` の既定も中心である。Flutter の `RenderTransform` は、`origin` も `alignment` も渡さなければ変換をそのまま使うので、左上が原点になる（`rendering/proxy_box.dart` 2689〜2692 行目）。GPUI は要素の変換を持たない（`Svg::with_transformation` は描画だけを変え、ヒットボックスもレイアウトも変えない、`gpui/src/elements/svg.rs` 64〜69 行目）
  4. 不透明度が 1 より小さければ、`PushOpacity` で部分木を包む（R4c のグループ。1 なら包まず、層も作らない）。0 なら、部分木の命令を描かず、ヒット領域だけを書いて部分木をたどる。利用者の描く関数は呼ばないので、描く関数が自分で書くヒット領域（`DrawingContext.HitRegion`）も書かれない。描く関数は命令とヒット領域を同じ呼び出しで書き、命令だけを捨てる口は無い（`DrawText` は描いた幅を返す）。描く関数を公開する行 V1d で見直した（V1c の実装で決め、PR #327 のレビューでオーナーが承認した）。V1d の Grill で、今の形のままにすると決めた。命令だけを捨てる口は、表示リストのすべての書く関数に分岐が入るので入れない。Flutter は不透明度 0 で子を描かないが、当たりは残る（`rendering/proxy_box.dart` 872〜941 行目は `hitTest` を上書きしない）。Avalonia もヒットテストで不透明度を見ない（`Rendering/Composition/CompositionTarget.cs` 122 行目は `Visible` だけを見る）
  5. 影、背景と枠線、ヒット領域、描く関数、文字の葉の行、子の順に描く。ヒット領域は、`NodeInput` がハンドラ・カーソル・`BlocksPointer` のどれかを持つか、`NodeVisual.States` が `Hovered` か `Pressed` の `PaintStyle` を持つノードだけが、境界の箱と角の半径（解決した後の値）で書く（§7「ポインタの入力」）。描く関数が自分で書くヒット領域（`DrawingContext.HitRegion`）は、その後に続く。子の領域は親より後に書くので、親より前面になる
- **文字の色:** 文字の葉は、自分の色（`TextLeaf.Color`）があればそれで描き、無ければ、自分の解決した後の文字の色で描く。ノードの解決した後の文字の色は、自分の解決した後の `Foreground`（状態の `PaintStyle` を重ねた後）があればそれ、無ければ親の解決した後の文字の色である。文字の葉の自分の色は `TextLeaf` に持ち、`NodeVisual` を作らない。一覧の 1 万行のように、行ごとに色を付けた文字の葉も、`NodeVisual`（V1c の後で約 170 バイト。V1b の欄の見積もり 104 に、上の 48 と、オブジェクトの頭の 16）を持たずに済む（PR #319 のレビュー）。根の親の値は黒（`Color.FromRgb(0x000000)`。V1b の `TextLeaf.Color` の既定と、Avalonia の `Foreground` の既定 `Brushes.Black` と同じ）。描画の段は、木を下りながらこの色を引数で渡す。行 TS1 で、文字のフォント・大きさ・行の高さも祖先の容器から受け継ぐ（§3.2「容器が渡す文字のスタイル」）。こちらは描く時に渡さず、値が変わった時に葉へ書いて layout の前に済ませる。大きさ・太さ・行の高さは整形と測る大きさを変えるので、描く時に決めては遅いからである。比べた 3 つとも、文字の色は親から子へ受け継がれる（Avalonia の `TextElement.ForegroundProperty` は `inherits: true`、`Avalonia.Controls/Documents/TextElement.cs` 73〜77 行目。GPUI の `text_color` は文字のスタイルとして子へ流れる、`gpui/src/elements/div.rs` 2386 行目の `with_text_style`。Flutter の `Text` は `DefaultTextStyle.of(context)` に自分のスタイルを重ねる、`widgets/text.dart` 717〜721 行目）。そのため、ボタンの Hovered の `Foreground` は、自分の色を持たない子の文字に効く。子の背景などを親の状態で変える形（GPUI の `group_hover`、`div.rs` 844〜860 行目）は、テーマの部品が要る行 G1 で決める（V1d の Grill。V1 は文字の色の受け継ぎで足りる。Flutter のボタンも、子の文字の色を `DefaultTextStyle` で変える、`material/button_style_button.dart` 601 行目）。範囲を持つ文字の葉（§4.8、D9 の Grill）は、描画の範囲の境界でグリフの並びを分け、範囲ごとの色（無ければ上の葉の色）で描き、背景を文字の前に、装飾を文字の後に描く（行 T12）
- **setter の検査:** `SetOpacity` と、`PaintStyle` の `Opacity` は、0〜1 の数でなければ `ArgumentOutOfRangeException`（`PushOpacity` と同じ範囲）。`SetTransform` と `PaintStyle` の `Transform` は、要素が有限の数でなければ同じ例外（`PushTransform` と同じ）。描画の段では投げないように、受け取るときに確かめる。どの setter も、前と等しい値なら何もせず、違えば `ChangeKind.Color` で表示リストとヒット領域を作り直す。どちらもレイアウトを変えない（§2.13）
- **大きさ:** `UiNode` は `NodeInput?` の参照（8 バイト）と `PseudoState`（1 バイト）が増える。V1b の 560 バイトから、詰め物を含めて 576 バイト以下であることをテストで確かめる（`Unsafe.SizeOf<UiNode>()`）。`NodeVisual` は約 48 バイト大きくなる（見積もり: 不透明度 4、変換の `Matrix3x2?` 28、文字の色の `Color?` 8、`PseudoStyles` への参照 8）。見た目を持つノードだけが払う。Hovered と Pressed の値は `PseudoStyles` に分け、`SetHoveredStyle` か `SetPressedStyle` を呼んだノードだけが持つ。1 つ約 200 バイト（`PaintStyle?` 2 つで 1 つ約 100。`PaintStyle` は `Paint?` 24 が 2 つ、`Color?` 8、`float?` 8、`Matrix3x2?` 28 の 92 バイトに、詰め物と null の印が付く）。`NodeVisual` に直接持つと、背景を持つだけのノード（一覧の 1 万行など）も約 200 バイトずつ払い、1 万ノードで約 2 MB になる（PR #319 のレビュー）。大きさは実装で測り、テストで上限を確かめる。struct の `UiNode` と `PaintStyle` は `Unsafe.SizeOf` で、class の `NodeVisual` と `PseudoStyles` は 1 つ作ったときの割り当ての増え（`GC.GetAllocatedBytesForCurrentThread`）で測る。class に `Unsafe.SizeOf` を使うと、参照の 8 バイトが返るためである。`NodeInput` は、ハンドラ 1 つにつき一覧の 1 項目（種類・フェーズ・デリゲートの参照と、V1d で足す登録した Scope の `ScopeRef` 16 バイト。項目は 32 バイト）と、デリゲートの実体を持つ
- **フレームの合図を戻す時機:** `UiTree.ClearFrameRequest` は、手順 1 の layout の pass の後に呼ぶ。pass が例外の後に戻した要求と、pass の回数の上限で残った要求は、それだけではフレームを頼まず、ほかの何かが頼んだ次のフレームで試す（§2.4.1 の「次の pass で試す」）。pass の前に戻すと、計測が投げ続ける葉が、毎フレーム描いて Present させ続ける（PR #313 のレビュー）。`WindowFrames.Resize` は、自分が今流すフレームのほかには、フレームを頼まない
- **文字の描き方:** `WindowFrames.TextRendering`（`TextRenderingParameters`）は、ウィンドウの文字の描き方（ClearType かグレースケールか、平滑化しないなら 2 値）を持ち、ウィンドウの値が変わったら設定し直す（T2 の `TextRenderingChanged`）。変わったら、次のフレームで木の全体を描き直す。文字の葉の行は、`DrawText` と同じく、2 値ならグリフの鍵に `Aliased` を入れ、整数の画素に置く
- **フレームの中身:** `WindowFrames.RunFrame` は、次の順に進む。effect は、batch を閉じたときに同期して流れ終わっている（§2.2）ので、フレームでは流さない
  1. layout の要求（`UiTree.LayoutRoots`）があったかを覚えてから、`LayoutEngine.RunLayoutPass`
  2. 1 で覚えた layout の要求か、描画の印（`PaintUpdates`）があったかを見る。どちらも無ければ、ここで終える（下の「変わらないフレーム」）
  3. `PaintUpdates` を作業用の一覧と入れ替え、取り出したノードの Layout 以外の印を消す。これより後に付いた印（描く関数やグリフを解く処理の中の変更）は、空になった `PaintUpdates` に入り、`FrameNeeded` で次のフレームを頼む。印を Draw の後で消すと、その間に付いた印が、次のフレームを頼まないまま消える。すでに印のあったノードは一覧に積み直されない（`MarkSelfForPaint`）ので、その変更も消える（PR #309 のレビュー）
  4. `GlyphAtlas.BeginFrame`。§5.0.3 のとおり、これを呼ばないと、アトラスの場所はどれも追い出せず、入らないグリフを `TryGet` が断って描かれない。作り直さないフレームでは呼ばない（場所の使った記録を進めない）。ポップアップ（P02d、§7.3）があるときは、主のリストを作り直すフレームでだけ呼ぶ。ポップアップのリストだけを作り直したフレームでグリフが断られたら、次のフレームで主のリストを作り直す
  5. 表示リストを全体で作り直す（`Reset` と木のたどり、§5.0.1）。ポップアップ（P02d、§7.3）があれば、描画ルートごとに、自分の部分木に 1 の layout の要求か `PaintUpdates` の印があったルートのリストだけを作り直す。主のリストを作り直すフレームでは、ポップアップのリストもすべて作り直す（§7.3「表示リスト」）
  6. グリフをそろえる（`ResolveGlyphs`）。作り直したリストごとに行う
  7. `IRenderTarget.Draw`（主のリスト、ポップアップのリストを開いた順に）と `Present`
  8. `WindowInput.Rehit` を呼ぶ（§7「ポインタの入力」の「当て直し」、V1c）。5 でヒット領域を作り直したので、動かないポインタのホバーとカーソルを新しい領域に合わせる
- **変わらないフレーム:** 2 の条件に当たらないフレームでは、作り直しも Draw も Present もしない。比べた 3 つも、変わらないときは描き直さない。GPUI は dirty でないとき描き直さない。ただし、描いたのにまだ Present していない frame があるときと、入力が高い頻度で続くとき（`is_high_rate`）は、描かずに Present だけをする（`window.rs` 1880〜1906 行目の `needs_present`）。XylemUI は、描いたフレームはその場で Present するので、Present していない frame が残らない。Avalonia は dirty の矩形が空なら描かない（`ServerCompositionTarget.cs` 183〜189 行目）。Flutter は、印が無ければフレームを予約しない（`scheduler/binding.dart` 946〜958 行目）。Present しなかったフレームの後は、§2.11 の「Present しないフレーム」のとおり、待ちの上限で次の予約を回す。GPU のデバイスを作り直した後は、変わらないフレームでも 1 度描き直す必要がある（GPUI も復旧の後に `force_render` で描き直す）。これは、デバイス消失からの復帰の行 R1 で入れる
- **フレームを頼む合図:** 木は、印の無い状態から最初の印（layout の要求か `PaintUpdates`）が付いたときに、`FrameNeeded` を 1 回呼ぶ。`WindowFrames` はそれを登録して `IFrameScheduler.RequestFrame` を呼ぶ。フレームの中で付いた印は、次のフレームを頼む。Flutter の `requestVisualUpdate` から `scheduleFrame`（予約済みなら何もしない、`scheduler/binding.dart` 946〜958 行目）と同じ形である
- **同期リサイズ:** `WM_SIZE` の同期描画（§2.11.1、`Win32Window.SynchronousRender`）は、`IRenderTarget` の大きさを変えた後に `WindowFrames.Resize` を呼ぶ。`Resize` は `Invalidation.NotifyWindowResized` で根に新しい大きさを渡し、`RunFrame` と同じ処理をその場で行う。リサイズの間も別の経路を作らない
- **確かめ方:** WARP の画素を CPU の基準と比べる（R4a と同じ）。場面は、箱（影・背景・角丸・枠線）と文字の葉の木、描く順（重なる兄弟と、子と枠線）、`Hidden` の部分木、描く関数（絶対座標の箱を受け取ること）である。枠線の幅は、layout が `LayoutState.Rect` を書くすべての経路（Block・Flex・葉・絶対配置・L7 で前回の置き場所を使い回す経路・根）で、その経路が使った幅を一緒に書く。% の枠線を、根・普通の子・絶対配置の子・親の幅が未定の子で描き、layout が置いた中身の位置と合うことを確かめる。書き忘れた経路があれば、この場面が落ちる（PR #309 の再レビュー）。変わらないフレームの Present の回数は 0。変わるフレーム（色の変更、文字の変更、リサイズ）と変わらないフレームの割り当ては 0。費用は、`frames` と同じ場面（1,000 個の矩形と文字）を木で作り、表示リストを直接書く今の場面と、描画の段の時間を比べる。差は CPU のプロファイルで説明する

### 5.0.1 レンダリング更新方式：全体線形再構築

**決め直し（D16 の Grill でオーナーが決定、Issue #629）:** この節の契約は保つ。理由は、比べた 3 つのソースと、測った数字に書き直した。前の理由のうち、「CPU 側の差分パッチは過剰設計」「コード量が増える」は手間の理由で、「線形書き出しは 0.1〜0.3 ms で差分追跡を下回る」は測っていない仮説だったので、消した。

**比べた 3 つ（Windows）:**

| | 変わらない部分の CPU の描き直し | GPU の描画 | Present |
| --- | --- | --- | --- |
| Flutter 3.47.8 | 省く | 全画面 | 全画面 |
| Avalonia 12.1.4 | 省く | dirty rect だけ（保持した層へ） | 全画面 |
| GPUI（zed v1.25.3） | 一部省く | 全画面 | 全画面 |
| XylemUI | 省かない | 全画面 | 全画面 |

- **Flutter:** 汚れた `RepaintBoundary` の部分木だけを記録し直し、ほかの層はそのまま渡す（`packages/flutter/lib/src/rendering/object.dart` 275・3358 行目、`layer.dart` 707〜708 行目の `addRetained`）。一覧の子は既定で境界になる（`widgets/scroll_delegate.dart` 369・561 行目）。エンジンの部分描画は既定で切れていて（`engine/src/flutter/flow/surface_frame.h` 41 行目）、Windows の embedder には有効にするコードが無い。部分描画には、大きな resolve テクスチャと最後の転送の費用があると書いている（`flow/compositor_context.cc` 199〜211 行目）。部分木をテクスチャに取っておく raster cache は、Impeller では切られている（`shell/gpu/gpu_surface_metal_impeller.mm` 372〜374 行目）。
- **Avalonia:** dirty rect で切り抜き、交わらない部分木を飛ばす（`src/Avalonia.Base/Rendering/Composition/Server/ServerCompositionVisual/ServerCompositionVisual.Render.cs` 40・86 行目）。全画面の層を保持し、汚れた所だけそこへ描いてから、層の全体を転送する（`ServerCompositionTarget.cs` 198〜201・259〜270 行目）。Present は全画面（`src/Windows/Avalonia.Win32/DirectX/DxgiRenderTarget.cs` 139 行目）。`Present1` は宣言だけで、呼ぶ所が無い。部分木のテクスチャは、アプリが明示する `BitmapCache`。
- **GPUI:** 汚れたフレームは Scene を空にして作り直す（`crates/gpui/src/window.rs` 3513〜3514 行目）。汚れていないビューは、前のフレームのプリミティブを複製して入れ直す（`view.rs` 530〜538 行目、`scene.rs` 141〜149 行目）。レンダラは毎フレーム全体を消して描く（`crates/gpui_windows/src/directx_renderer.rs` 224・251 行目）。

**測った形（Issue #629 の spike）:** `frames 600` の `--tree`・`--tree --list for`・`--shapes` で、GPU の時間（Draw を囲む timestamp query、ms、3 巡の中央値）を比べた。dirty は、描き直す矩形が画面に占める割合である。

| 形 | dirty | `--tree` | `--tree --list for` | `--shapes` |
| --- | --- | --- | --- | --- |
| 今の形（`FLIP_DISCARD`、全画面を描く） | 100 % | 0.074 | 0.210 | 0.736 |
| `FLIP_SEQUENTIAL` に替えるだけ | 100 % | 0.073 | 0.209 | 0.736 |
| 全画面を描き、`Present1` に dirty rect を渡す | 1 % | 0.073 | 0.212 | 0.736 |
| バックバッファに dirty rect だけを描き、`Present1` に dirty rect を渡す | 1 % | 0.011 | 0.100 | 0.035 |
| 同上 | 25 % | 0.021 | 0.119 | 0.234 |
| 保持したテクスチャに dirty rect だけを描き、全体を転送する | 1 % | 0.126 | 0.246 | 0.203 |
| 同上 | 25 % | 0.135 | 0.268 | 0.374 |
| 同上 | 100 % | 0.137 | 0.282 | 0.809 |

- **保持したテクスチャの形（Avalonia の形）は採らない。** 全体の転送が毎フレーム約 0.05〜0.07 ms 乗り、軽い場面では dirty が 1 % でも今の形より長い。重い場面で短くなる分も、下の形のほうが大きい。
- **全画面を描いて `Present1` に dirty rect を渡す形は採らない。** GPU の時間は変わらず、Present の呼び出しが約 0.01 ms 長い。DWM の側の費用は測っていない。
- **バックバッファに dirty rect だけを描く形は、行 R7 で決める。** GPU の時間は 3 つの場面とも短い。ただし、決め手になる 2 つを測れていない。汚れていない所を DXGI が `Present1` の中で前のフレームから写す処理の GPU の時間（上の表に入っていない）と、`FLIP_SEQUENTIAL` に替えたときの、覆われた窓での表示の遅れ（§11.3、R3）である。`FLIP_DISCARD` は部分 Present に使えない（Microsoft Learn の `DXGI_SWAP_EFFECT`）。
- 前の版の「ダーティ領域だけシザー描画するとフリッカーする」は、前のフレームを持ち越さない形（`FLIP_DISCARD` のバックバッファに直に描く形）にだけ当たる。`FLIP_SEQUENTIAL` と `Present1` の dirty rect なら、汚れていない所はランタイムが写す（Microsoft Learn「Flip model, dirty rectangles, scrolled areas」）。

**変わらない部分木の CPU の描き直し（行 R6）:** 比べた 3 つは省き、XylemUI だけが全部たどる。今の値は予算の内側である（表示リストの段は、1 万行を `For` で全部描いて 0.47〜0.56 ms、`VirtualFor` で 0.012〜0.013 ms、§11.3 の予算は 1.0 ms 未満。`docs/benchmarks/p02e.md`）。前のフレームの表示リストの範囲を写して、変わらない部分木をたどらない形（Flutter の `RepaintBoundary`、GPUI の `reuse_paint`）を、行 R6 で、写す形と全部書く形を測ってから決める。

**部分木をテクスチャに取っておく仕組み（行 R8、v1.x）:** アプリが明示する形（Avalonia の `BitmapCache`）と自動の形（Flutter の raster cache。Impeller では切られている）を、行 R8 で測って決める。層の土台は §5.0「描く語彙とオフスクリーンの層」にあり、層 1 つの GPU の費用（行 Q4）の後に載せる。

**変化の無いウィンドウ（要件 9 のバッテリー消費の受け入れ）:** 変化の無いウィンドウは、フレームを回さず、描かず、Present しない（§11.3）。ワット数の予算は持たない。比べた 3 つのどれも数字を持たず、基準にできる値が無いためである。Flutter の embedder の API は、部分描画の目的にエネルギー消費を挙げている（`shell/platform/embedder/embedder.h` 790〜802 行目）。

**v1の契約:** dirty が存在するフレームでは DisplayList・頂点バッファを全体リニアに生成・アップロードする。DamageRegion はフレームスキップ判定と任意の OS DirtyRect 通知にだけ使う。GPU 描画と Present は画面全体。画面への描画は 1 パスを基本とし、層（§5.0「描く語彙とオフスクリーンの層」）が要るときだけ、中間のテクスチャへの描画を挟む。Fine-grained reactive（§2.1）は UI 状態と Layout の範囲限定であり、Paint は v1 では coarse のままにする。この契約は、行 R6（CPU の描き直し）と行 R7（dirty rect だけの描画）が決まるまで保つ。

DisplayList は再利用バッファに書く。配列は解放せず使用済み長さだけリセットする。定常状態は allocation-free（Gen0 回収を起こさない）。容量不足のときだけその場で grow（`Array.Resize`）し、以降のフレームは拡張後の容量を再利用する。固定容量で打ち切らない。打ち切ると、黙って誤ったフレームを描き、ヒット領域も落とすためである（D3 の Grill、Issue #441）。比べた相手も、どれも広げる（Flutter の `engine/src/flutter/display_list/dl_storage.cc` 33〜58 行目、Skia の `src/core/SkRecord.cpp` 19〜22 行目、GPUI の `crates/gpui/src/scene.rs` 41〜52 行目、Avalonia の `RenderDataWriter.cs` 21〜26 行目）。GPU のバッファは、GPUI と同じく上限を置き、超えたら診断に知らせる（GPUI は 256 MB、`crates/gpui_windows/src/directx_renderer.rs` 30・1130〜1160 行目）。行 R1 で入れる。

**S7（C# 版で検証済み、Issue #34）:** 設計の `DisplayListBuffer` は公開の `DisplayList`（Core）になった。レンダラは別のアセンブリなので、読み出し（`DisplayListReader`）と書き込み（`FillRect`）は public で、ストリームの配列は internal。S7 のコマンドは FillRect だけで、ストリームは `Commands`・`Rects`・`Colors` の 3 つ（他の種類とストリームはそれぞれの行で足す）。どのストリームもコマンドの配列と一緒に 2 倍に伸ばすので、書き込みの検査は 1 回で済む。読み出しは、読まずに次へ進む・種類の違う読み出し・終わりに残ったデータを不変条件違反にする。頂点データは中間の配列を作らず、`Map(WRITE_DISCARD)` した頂点バッファを `Span<QuadInstance>` として直接書く（`QuadInstance` は矩形と色だけ。角丸とボーダーは V1）。定常状態のフレーム（DisplayList の書き込み → アップロード → 描画 → Present）はアロケーション 0（1,000 矩形、100 フレーム）。NativeAOT・ハードウェアで 1,000 矩形のフレームの CPU 時間は、DisplayList の書き込み 6 µs、`Draw`（読み出し・アップロード・発行）15〜17 µs、`Present` 52〜61 µs（中央値、3 回）

**S8b（C# 版で検証済み、Issue #51）:** GlyphRun を足した。ストリームは、コマンドごとの `RunLengths`（グリフの数。色は `Colors` に 1 つ）と、グリフの `Glyphs` の 2 つ。グリフは `GlyphInstance`（画面上の位置と大きさ、アトラスのページとその中の位置。どれも整数の画素）の 1 本の配列にした。上の設計のように属性ごとの配列に分けないのは、レンダラがグリフ 1 つの全部の値を一緒に読むためである。T4 で測ると、40 行の画面の 2,947 グリフで、書き込みとインスタンスへの変換は、1 本の配列で 1 グリフ 3.0 ns、属性ごとの 7 本の配列で 4.6〜4.8 ns（範囲は重ならない）だった。どちらも `DrawText` 全体（145 ns）の 2〜3 % である（`docs/benchmarks/t4-glyphs.md`）。入れ子の配列は置かない点は設計のまま。グリフのストリームはコマンドとは別に伸びる。`DisplayList.DrawText` は、シェーピングの結果をアトラスに入れながら（§5.0.3）ペンの位置に並べる。ペンはフォント単位で進め、グリフごとに 1 回だけ画素に換算して丸めるので、丸めの誤差は行に沿って溜まらない。インクのないグリフはペンを進めるだけで、アトラスのプロットより大きいグリフは描かない（行 T3）。Core は Text を参照する（テキストのノードもシェーピングするため、§4.3）。D3D11 は矩形とグリフを同じ `QuadInstance` の 1 回の描画で描くので、DisplayList の順がそのまま塗る順になる。グリフの画素は、アトラスのテクセルを `Load` で 1 対 1 に読み、カバレッジを色のアルファに掛ける。合成は premultiplied の over（`ONE, INV_SRC_ALPHA`）で、矩形の透過もこれで合成する。WARP の readback で、各グリフの箱とその周り 1 画素が、CPU でアトラスのカバレッジから合成した画像と各チャネル 1 以内で一致した（不透明と、アルファ 128 の色）。定常状態のフレーム（アトラスのフレーム開始 → 矩形 100 個と 10 行のテキスト → アップロード → 描画 → Present）はアロケーション 0（100 フレーム）。NativeAOT・ハードウェアの HelloWindow（1,000 矩形と 22 文字のテキスト 1 行）は単一の exe（3.2 MB）として動き、フレームの CPU 時間は DisplayList の書き込み 22〜28 µs、`Draw` 16〜24 µs、`Present` 52〜80 µs（中央値、3 回）だった。テキストを除くと書き込みは 7 µs（S7 の 6 µs と同じ）なので、1 行目のテキストは約 15 µs かかる。同じフレームに 2 行目を足すと 2〜6 µs 増えるだけで、HelloText で 1,000 回続けた更新は 1.35 µs なので、フレームの最初の呼び出しはキャッシュが冷えているために遅いと推定する（未確認）。T2 で、グリフの並びごとのカバレッジの種類のストリーム（`RunCoverages`）を足した。ClearType の並びは別のブレンドの状態で描くので、レンダラはブレンドの状態が変わる所でだけ描画を分ける（§5.0.3「ClearType」）。

**S7（MoonBit 版の到達点、参考）:** `DisplayListBuffer` の `Reset` は `UsedCommands` だけ戻し、2フレーム目は既存スロットを上書きした。FillRect を単色 quad（三角形2枚）として D3D11 で Present できた。画素はバックバッファ readback で確認した（目視に依存しない）。clean フレームは Present しない。`ResizeBuffers` は RTV 解放 → ResizeBuffers → RTV 再生成の順で、その後も Present できた。Glyph は S8。SDF 角丸は V1 以降。Frame-in-flight プールは 1 スロットで足りた。MoonBit 版では矩形を little-endian の `Bytes` へ手動でパックしていたが、C# 版では下記のとおり unmanaged struct 配列をそのまま転送する。

GPU が前フレームを読んでいる間に次フレームを書くため、概念上の「ダブルバッファ」ではなく **Frame-in-flight resource pool** を使う。バッファ A/B の交互だけでは、GPU が 2 フレーム以上遅延すると未完了バッファを再利用してしまう。

```csharp
internal sealed class FrameResource
{
    public required DisplayListBuffer DisplayList;
    public required GpuBuffer VertexBuffer;
    public required GpuBuffer UploadBuffer;
    public IGpuSync? GpuSync;              // §5.0.2。完了するまでこのスロットは再利用しない
}

internal sealed class FrameResourcePool
{
    private readonly List<FrameResource> _slots;  // 初期 2〜3。不足時は GPU 完了待ち、またはスロット追加
}
```

空きスロットは `GpuSync` 完了後にだけ返す。§5.0.2 の `CpuRefCount` / `GpuRefCount` と同じ寿命契約である。

**DisplayListBuffer** は SoA の再利用配列である。

```csharp
internal sealed class DisplayListBuffer
{
    // すべて毎フレーム Used* をリセットして使い回す。不足時のみ grow
    internal CommandTag[] Commands = new CommandTag[1024];  // タグのみの配列（種別の列）
    internal float[] Rects = new float[4096];               // x, y, w, h をフラットに詰める
    internal uint[] Colors = new uint[1024];                 // RGBAパック値
    internal float[] Radii = new float[4096];                // 角丸情報(CornerRadii、非一様対応込み)
    internal float[] Borders = new float[1024];              // Border(幅・色)
    internal float[] Transforms = new float[1024];           // Matrix3x2 の6要素
    internal ImageHandle[] Images = new ImageHandle[64];
    // GlyphInstance も SoA。入れ子の配列は置かない
    internal uint[] GlyphIds = new uint[8192];
    internal float[] GlyphX = new float[8192];
    internal float[] GlyphY = new float[8192];
    internal float[] GlyphU = new float[8192];               // アトラス UV
    internal float[] GlyphV = new float[8192];
    internal int[] GlyphRunStarts = new int[256];            // 各 GlyphRun の Glyph* 配列上の開始オフセット
    internal int[] GlyphRunCounts = new int[256];
    internal int UsedCommands;
    internal int UsedGlyphs;

    public void Reset()
    {
        UsedCommands = 0;
        UsedGlyphs = 0;
    }
}

internal enum CommandTag : byte { FillRect, Image, GlyphRun, ClipRect, ClipRoundedRect, Transform, Opacity }

internal struct DisplayListWriter
{
    private readonly DisplayListBuffer _buf;
    // 各 SoA ストリームの書き込みカーソル。CommandTag ごとの消費量は固定
}

internal ref struct DisplayListReader
{
    private readonly DisplayListBuffer _buf;
    private int _cmd, _rect, _color, _radii, _border, _transform, _image, _glyph;
}
```

`PaintCommand` の record（§5.0 冒頭）は論理表現。GPU へ送る実体は `DisplayListBuffer`。エンコード/デコードは `DisplayListWriter` / `DisplayListReader` だけが行う。タグごとのストリーム消費量:

```text
FillRect          → Rects×4, Colors×1, Radii×4, Borders（あれば）
ClipRect          → Rects×4
ClipRoundedRect   → Rects×4, Radii×4
Transform         → Transforms×6
Opacity           → Colors×1（alpha）
GlyphRun          → Rects×4, Colors×1, GlyphRunStarts/Counts, Glyph* を count 個
Image             → Rects×4, Images×1
```

Reader のカーソルが `Used*` を超える、または終端で余りが出るのはエンコードバグであり、debug assert する。Writer は容量不足時に対象配列を grow してから書く。

**頂点データのアップロード（C# 版）:** Renderer は `DisplayListReader` で読みながら、頂点（インスタンス）データを `[StructLayout(LayoutKind.Sequential)]` の unmanaged struct 配列に書き出す。GPU への転送は `MemoryMarshal.AsBytes(span)` でバイト列として見て、マップしたアップロードバッファへ `CopyTo` する。中間のバイト配列は作らない。

```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct QuadInstance
{
    public Vector4 Rect;        // x, y, w, h（ピクセルスナップ済み、§6.1.1）
    public Vector4 Radii;
    public uint FillColor;
    public uint BorderColor;
    public Vector4 BorderWidths;
}

// 転送: QuadInstance[] → Span<byte> → マップしたバッファ
// MemoryMarshal.AsBytes(instances.AsSpan(0, count)).CopyTo(mappedSpan);
```

**v2拡張点の明記**: v1の全体線形再構築は現時点で最も安全な選択だが、将来的に「10万ノード＋カーソル点滅1個」のような局所変化のみのケースで非効率になりうる。将来的な部分再構築（Retained DisplayList、サブツリー単位のキャッシュ）への拡張点として、`NodeVersions`（§11.5.2、すべてのノードが持つ）に `PaintVersion`/`SubtreeVersion`（§11.5.2の`NodeVersions`と連動）を持たせておき、v2でサブツリー単位のDisplayListキャッシュを追加する余地を残す。v1では参照しない（実装しない）が、型としては予約しておく。

### 5.0.2 GPUリソースのライフタイム管理

`ImageHandle`の裏にはCPU画像・GPUテクスチャ・サンプラー・アップロード状態・参照カウントがあり（画像の形式・キャッシュ・テクスチャは §5.0.4）、グリフアトラスも「ラスタライズ→アトラス割当→テクスチャアップロード→エビクション」というライフサイクルを持つ。特にグリフアトラスはGUIの性能の中心的なボトルネックになりやすく、この管理を欠いたまま実装するのは危険である。

```csharp
internal sealed class ResourceManager
{
    public required TextureCache Images;
    public required GlyphAtlas GlyphAtlas;
    public required BufferPool Buffers;
    public required FrameResourcePool Frames;    // §5.0.1。GPU completion 後にだけスロット再利用
    public required ShaderCache Shaders;
    public required PipelineCache Pipelines;
}

internal sealed class GlyphAtlas
{
    public readonly Dictionary<GlyphKey, AtlasRegion> Allocations = new();  // グリフ→アトラス内の割当領域
    public readonly List<Rect> DirtyRegions = new();                        // 今フレームで新規ラスタライズされた領域(§5.0.3で使用)
    public required IEvictionPolicy EvictionPolicy;                         // ページ + プロット単位の LRU（下記）。                         // アトラス容量超過時の追い出し方針(LRU等)
}
```

**GPUリソースのフェンスベース状態遷移**: 「リソースを誰が持つか」だけでなく「いつ安全に解放できるか」という寿命契約が必要である。例えばフレーム$N$で`DisplayList`が参照した`ImageHandle`のテクスチャを、フレーム$N+1$で即座に解放すると、GPUがまだフレーム$N$の描画コマンドを実行中の場合にuse-after-freeになる。GPUの実行はCPUの発行から非同期に遅延するため、CPU側の「もう参照していない」という判断と、GPU側の「まだ使用中」という実態がズレる。

GPU リソースの解放を `IDisposable` の `Dispose` やファイナライザで即座に行ってはならない。`Dispose` は「CPU 側の論理参照を手放す」意味に限り、実際の破棄は下記の状態機械に委ねる。

リソースにGPUタイムライン（フェンス）と連動した明示的な状態機械を持たせる。

```text
Created → Uploaded → InFlight(frame N) → Retired → Destroyed
```

```csharp
internal enum ResourceState : byte { Created, Uploaded, InFlight, Retired, Destroyed }

// GPU の完了通知を抽象化する。各バックエンドが実装する
internal interface IGpuSync
{
    bool IsCompleted { get; }
}
// 実装例:
//   D3D11EventQuerySync  — D3D11.0: ID3D11Query(D3D11_QUERY_EVENT)。v1 の必須経路
//   D3D11FenceSync       — D3D11.3+: ID3D11Fence。任意の最適化
//   MetalCompletionSync  — MTLCommandBuffer の completed handler
//   WgpuSubmissionSync   — wgpu の queue submission 完了通知

internal sealed class TrackedGpuResource
{
    public ResourceState State;
    public FrameId InFlightFrame;   // State == InFlight のときのみ有効
    public uint CpuRefCount;        // ImageHandle・アトラス使用者などCPU側の論理参照
    public uint GpuRefCount;        // 未完了フレームからの in-flight 参照。GpuSync 完了で減算
    public IGpuSync? GpuSync;
}

internal void Release(TrackedGpuResource resource)
{
    // CpuRefCount が 0 になっても即 Destroy しない。
    // フレーム送出時に InFlight(N) へ遷移させ GpuRefCount を立て、
    // GpuSync が完了して GpuRefCount==0 かつ CpuRefCount==0 のときだけ Retired→Destroyed。
}
```

MoonBit 版の `ManagedResource` は、C# では「マネージドリソース」と紛らわしいため `TrackedGpuResource` と呼ぶ。

**論理参照とGPU in-flight参照は別物**: `ImageHandle`が誰からも参照されなくなったこと（`CpuRefCount == 0`）と、GPUがそのテクスチャを使い終わったこと（`GpuRefCount == 0`）を混同しない。Destroyの必要十分条件は両方ゼロ、かつ`Retired`であること。

**D3D11 では明示的な同期は要らない（S8b の Grill でオーナーが決定）:** D3D11 のランタイムは、GPU が使用中のリソースへの書き込み（`UpdateSubresource`、`Map(WRITE_DISCARD)`）の順序と、`Release` したリソースの寿命（GPU が使い終わるまで実体を残す）を保証する。したがって D3D11 バックエンドは `IGpuSync` も FrameResourcePool も持たない。S8b で、描画に使っているアトラスを同じフレームの後や次のフレームで更新しても画素が正しいことを確かめる。明示的な同期が要るのは、完了をアプリが管理する Metal と wgpu で、`IGpuSync` と FrameResourcePool は最初に要る P04（wgpu）で作る。以前の「D3D11.0 は `D3D11_QUERY_EVENT` を必須経路とする」は取り消す。

**S8b（C# 版で検証済み、Issue #51）:** 確かめた。フレーム 1 で読んだアトラスの領域を、フレーム 2 の追い出しで別のグリフに書き換え、フレーム 1 の後に記録した back buffer の写しを後から読むと、フレーム 1 の画素は書き換える前のカバレッジのままだった（WARP）。こちらでフェンスは使っていない。

Metal / wgpu のバックエンド（§5.2）は`IGpuSync`を実装する責務を負う。バッファプール（`BufferPool`）・テクスチャキャッシュ・グリフアトラスのエビクションは、いずれもこの状態機械を経由してのみリソースを実際に破棄する。

### 5.0.3 グリフアトラス更新とDisplayList構築の同期

DisplayList構築中に未キャッシュのグリフ（アトラスに存在しない文字）に遭遇した場合の同期タイミングを定義する。DisplayList構築とGPUへの描画コマンド発行が分離されている以上、「構築フェーズで発生したテクスチャのdirty領域をいつGPUへ転送するか」の順序を明示する必要がある。

```mermaid
flowchart TD
    Layout["レイアウト確定(§2.4.1)"] --> BuildDL["DisplayList線形構築(§5.0.1)"]
    BuildDL -->|未キャッシュのグリフに遭遇| CacheAtlas["ラスタライズ（§5.0.3 のグリフの描き方）→アトラスCPUメモリ更新<br/>+ DirtyRegions(§5.0.2)へ蓄積"]
    BuildDL --> DLComplete["DisplayList完成"]
    DLComplete --> UploadAtlas["GPUテクスチャ同期<br/>(DirtyRegionsの一括転送、その後クリア)"]
    UploadAtlas --> UploadVB["頂点バッファ一括転送(§5.0.1のリニア書き込み)"]
    UploadVB --> RenderPass["GPUレンダリング実行(画面全体Present、§5.0.1)"]
```

グリフアトラスのテクスチャアップロードは、DisplayList構築とグリフをそろえる段（下の「初めて出るグリフ」）が完了した後・頂点バッファ転送の前という一箇所に固定する。これにより、同一フレーム内でアトラスへの書き込みと読み出し（頂点バッファのUV座標参照）が競合しない。§2.10のフレーム実行サイクルにこの工程を含める。

**初めて出るグリフ（T5 の Grill でオーナーが決定、Issue #218）:** 1 フレームで初めて出るグリフを、ワーカーのスレッドで並べて描き、UI スレッドはそろうのを待ってからそのフレームを描く。見え方は今と同じで、描けていないグリフを空けて後のフレームで埋めることはしない。比べた実装はどれもフレームの中で待ち（GPUI は UI スレッドで 1 つずつ、`crates/gpui/src/window.rs` 4735〜4808 行目。Flutter は raster スレッドで描く前にフレーム全体を集めて 1 つずつ、`impeller/typographer/lazy_glyph_atlas.cc` 50〜77 行目。Avalonia はレンダースレッドで Skia の中。Chromium は raster のワーカーでタイルごと）、後から埋めるものは無い。描画スレッドを分けないことは §2.11 の「GPU が重いときの Present」で決めてあるので、Flutter・Avalonia のように別のスレッドで描く形は採らない。

- **測った値（T5 の試作、NativeAOT、毎回新しいプロセス、游ゴシック、論理 16 コア）:** 常駐のワーカーに 1 フレーム分を渡し、UI スレッドも 1 本として一緒に描いて待つと、新しいグリフ 431 個（S8b の画面を 1 画面ずつ送るときの最大）は 1 本 42 ms、2 本 24 ms、4 本 16 ms、8 本 12 ms。1 個だけではワーカーを起こすぶん遅くなり（+0〜40 µs）、5 個で速くなった。Skia は Windows 10 以降（`IDWriteFontFace4` がある）では、ロックなしで複数のスレッドから `CreateGlyphRunAnalysis` を呼ぶ（`src/ports/SkScalerContext_win_dw.cpp` 56〜64 行目）。Microsoft の文書に DirectWrite のスレッドの記述は無い
- **実装で測った値（T5、NativeAOT、毎回新しいプロセス、游ゴシックと Segoe UI Emoji をバイト列から開く、論理 16 コア）:** 新しいグリフ 431 個は 1 本 39 ms、2 本 21 ms、4 本 12 ms（7〜9 プロセスの中央値）。新しい絵文字 64 個は 1 本 25 ms、2 本 11 ms、4 本 6 ms。グリフがすべてアトラスにある定常状態では、`DrawText` の 1 グリフ（40 行の画面）は main と同じ 46〜47 ns で、フレームの段の時間も main と範囲が重なった。キャッシュを追い出してから 1 行（22 グリフ）を書くと、main の 4.0〜4.3 µs に対して 4.6〜4.9 µs で、原因は行 Q3 で調べる（Issue #227、`docs/benchmarks/t5-glyph-workers.md`）
- **流れ:** `DisplayList.DrawText` は、アトラスにあるグリフだけをその場で書く（今と同じ）。アトラスに無いグリフは、その `GlyphInstance` の場所を空けて、キー・文字の色・ペンの位置・run を、表示リストが持つ待ちの表に書く。送り幅はシェーピングの結果なので、`DrawText` が返す幅は今と同じ。表示リストを作り終えたら、フレームの流れ（§2.10）が `DisplayList.ResolveGlyphs(GlyphAtlas)` を呼ぶ。待ちの表の同じキーを 1 つにまとめ、(1) ワーカーで並べて `Measure` し（色のグリフなら色のキーも）、(2) UI スレッドでアトラスの場所を取り（追い出し、ページの上限、断られたグリフの扱いは今と同じ）、(3) ワーカーで並べて、取った場所に `Rasterize` で直接書く（場所はグリフごとに別なので、書き込みは重ならない）。最後に、空けた `GlyphInstance` を埋める。レンダラは、そろっていない表示リストを受け取ると不変条件の違反にする（`Invariant.Fail`）
- **`ResolveGlyphs` が書き換えるもの（PR #219 のレビュー）:** 測った後に要らないと分かったグリフ（インクの無いグリフ、アトラスが断ったグリフ）は、今の `DrawText` と同じく `GlyphInstance` を残さない。`ResolveGlyphs` は空けた `GlyphInstance` の並びを詰め、色のグリフが出た所では run を割る。そのため表示リストの run は、`GlyphInstance` の範囲と種類の表として持ち、`ResolveGlyphs` がその表を作り直す（形は実装で決める）。レンダラとダメージの合成が読む `GlyphInstance` と run の表は、`ResolveGlyphs` の後のものである。大きさ 0 の `GlyphInstance` を残す形は採らない（シェーダが空白ごとにインスタンスを処理し続ける）
- **色のグリフ（Q7）:** 絵文字もまとめに入れる。どのプロセスもまだ描いていない絵文字は 1 つ 0.49〜0.66 ms（T6）で、単色のグリフの約 5 倍なので、新しい絵文字が一面に並ぶフレームほど並べる効果が大きい。色のグリフかどうかは描いた後で分かるので、`ResolveGlyphs` は、色のグリフが出た所でその run を分ける（色のグリフは整数の画素に置く。上の「色のグリフ」）。これが起きるのは色のフォントで書いた run だけである
- **スレッドの数とワーカー（Q3・Q4）:** UI スレッドを含めて、論理コア数 ÷ 2 を 1〜4 本に収めた数（Chromium の raster のワーカーと同じ決め方、`content/browser/gpu/compositor_util.cc` 402〜434 行目）。4 本で 2.7 倍、8 本で 3.5 倍と伸びが小さくなるので、4 本までにした。ワーカーは .NET のスレッドプールではなく専用の常駐スレッドで、初めて要るときに作り、仕事の無い間は待つ。UI スレッドは渡した後、自分も 1 本として描く。スレッドプールは、アプリの仕事で埋まるとフレームが待たされる
- **スレッドごとのラスタライザ（Q5）:** `GlyphAtlas` にラスタライザを作る関数（`Func<IGlyphRasterizer>`）を渡すと、アトラスはスレッドごとに 1 つ作る。`IGlyphRasterizer` は 1 本のスレッドで使う（作業領域を持つ）が、別々の実装のインスタンスは別々のスレッドで同時に使えることを契約にする。今の `GlyphAtlas(IGlyphRasterizer)` は、1 本だけで描く形として残す
- **ワーカーとラスタライザの寿命（PR #219 のレビュー）:** 作る関数を渡したアトラスは `IDisposable` で、作ったラスタライザとワーカーを持つ。ワーカーのスレッドは `IsBackground` で、アプリの終了を止めない。`Dispose` はワーカーを止めて終わるのを待ち、作ったラスタライザのうち `IDisposable` のものをすべて `Dispose` する（DirectWrite のラスタライザは、共有のファクトリに登録したメモリのフォントのローダーを、`Dispose` で解除する）。`Dispose` しなければ、プロセスの終わりまで残る。スレッドを作れなかったとき（`Thread.Start` の失敗）は、ワーカーなしで UI スレッドだけで描く。1 つのラスタライザを渡したアトラスは、今と同じくラスタライザを持たない（呼び出し側が `Dispose` する）
- **並べる閾値（Q6）:** 1 フレームの新しいキーが 2 個以上のときワーカーに渡し、1 個なら UI スレッドだけで描く（`GlyphAtlas.ParallelThreshold`）。T5 の実装で 2〜4 個を測ると、どれもワーカーに渡したほうが速かった。游ゴシック 16 px、4 本、21 プロセスの中央値で、2 個は 130 µs（UI スレッドだけなら 146 µs）、3 個は 188 µs（222 µs）、4 個は 247 µs（308 µs）。2 本なら 2 個は 88 µs だった。1 個は分けられないので渡さない（`docs/benchmarks/t5-glyph-workers.md`）
- **断られたグリフ（M1a の Grill）:** アトラスの上限で断られたグリフは、箱の大きさをそのフレームの間だけ覚え、同じフレームの次の要求はラスタライズせずに断る
- **アロケーション:** 待ちの表とまとめる表は、表示リストとアトラスが持つ配列を使い回す。すべてのグリフがアトラスにある定常状態のフレームでは、`ResolveGlyphs` は何もせず、アロケーションは 0 のまま
- **DirectWrite のプロセスをまたぐ共有:** 頼らない。T5 の試作では、多くの大きさを描いた後、ほかのプロセスが描いた大きさでも 1 グリフ約 50 µs（T4 では 1.5〜3 µs）で、数時間前の大きさは初めての費用に戻っていた。0〜300 秒の待ちでは変わらなかったので、時間ではなく、どれだけ描いたかで効き方が変わる
- **ほかの OS:** macOS の Core Text（行 P06）と Linux の FreeType（行 P04）のラスタライザも、同じ契約（スレッドごとに 1 つ）で作る
- **正しさの確かめ（PR #219 のレビュー）:** DirectWrite のスレッドは文書に無く、根拠は Skia の呼び方だけなので、速さとは別に正しさを確かめる。同じ入力（S8b の画面の 40 行を 3 つの倍率で、と絵文字の行）を、ワーカー 0 本と 4 本でアトラスに入れ、ページの画素と `GlyphInstance` が 1 バイトも違わないこと。それを数百回繰り返し（毎回新しいアトラスとラスタライザで、各スレッドが最初のグリフで font face を作り、メモリのフォントのローダーを登録するところも含めて）、一度も食い違わず、例外も出ないこと。Skia の根拠は `CreateGlyphRunAnalysis` などの呼び出しだけで、XylemUI のようにスレッドごとに別のローダーを共有のファクトリに登録・解除する形は試していないため、そこも確かめに入れる
- **比べ方と測るもの:** T5 の受け入れは Issue に書く。S8b の 1 画面ずつ送る場面の最悪のフレーム、閾値の前後（1〜8 個。2〜4 個の境目を測って閾値を決める）、絵文字が一面に並ぶフレーム、定常状態のアロケーション、コア数による違い（1〜4 本）を測る

**S8a（C# 版で検証済み、Issue #44）:** CPU 側の `GlyphAtlas` は 8 ビットのカバレッジを 1 つのピン留めした配列（`GC.AllocateArray(pinned: true)`、既定 1024 × 1024）に持ち、FreeType の出力を直接写す。グリフは棚詰め（行に左から並べ、行の高さは最も高いグリフ。周りに 1 画素の余白）。キーは（フォント、グリフ、画素の大きさ）。T4 で横のサブピクセルの段階が加わり、大きさは `float` になった（`GlyphKey`、下の「グリフの描き方」）。2 回目の要求はラスタライズせずに同じ領域を返し、新しく詰めたインクのある領域だけが `DirtyRegions` に積まれる。満杯のアトラスは新しいグリフを断る（`false`）。インクのないグリフ（空白）は場所を取らないので、満杯でも常に通る。アトラスより幅の広いグリフは、行を進める前に断る（行を無駄にしない）。追い出しは S8b（GPU のテクスチャと一緒に）

**追い出し（S8b の Grill でオーナーが決定）: ページ + プロット単位の LRU（Skia の `GrDrawOpAtlas` と同じ）。** アトラスは決まった大きさのページ（テクスチャ）の集まりで、各ページを決まった大きさのプロットに分け、プロットの中にグリフを詰める。プロットは最後に使ったフレームを持つ。空きが無いとき、そのフレームで使っていない最も古いプロットを空けて使う。全プロットがそのフレームで使用中ならページを足す（上限を超えた分は一時的に許し、使われなくなったページを後で捨てる）。比べた方式と却下の理由: 満杯で全消去、または Impeller の「拡大して最大なら作り直す」は、作り直すフレームでそのフレームのグリフをまとめてラスタライズし直す（日本語の画面で数百グリフ × 約 20 µs）ので §11.3 のフレーム予算を超える。GPUI の「ページを足し続け、自動では追い出さない」はメモリが増え続け §5.3 の目標を守れない。WebRender の項目ごとの LRU は、任意の大きさの空きを再利用するアロケータの断片化の管理が要り、プロット単位で足りる。ページとプロットの大きさ・ページの上限は、S8b で日本語の画面を使って測って決める

**アンチエイリアス（S8b の Grill でオーナーが決定）: グレースケール。** 1 画素 1 値のカバレッジで透過を合成する。透過の背景・変換・アニメーションでも崩れず、3 つの GPU バックエンドで同じになる。Windows では、条件がそろうときだけ ClearType で描く（下の「ClearType」、行 T2）

**ClearType（T2 の Grill でオーナーが決定、Issue #178）:** 比べた版は T4 と同じ（Zed v1.24.3 の GPUI、Avalonia 12.1.4、Flutter 3.47.7）。

- **使うか:** Windows では使う。GPUI（不透明なウィンドウで、`crates/gpui/src/window.rs` 4813〜4830 行目）と Avalonia（既定の `SubpixelAntialias`、`src/Skia/Avalonia.Skia/GlyphRunImpl.cs` 108〜113 行目と 134〜142 行目）が使い、Windows の他のアプリの見た目に合う。Flutter は使わない（Impeller はいつも `kAntiAlias`、`impeller/typographer/backends/skia/typographer_context_skia.cc` 265 行目）。macOS は使わない（GPUI も使わない、`crates/gpui_macos/src/window.rs` 1905 行目）。Linux は行 P04 で、wgpu がデュアルソースのブレンドを持つときだけ使う（GPUI と同じ）
- **使う条件:** Windows のフォントのスムージングが有効で（`SPI_GETFONTSMOOTHING`。無効なら下の「なめらかにしない設定」の白黒、行 T8）、次の 3 つがそろうときだけ ClearType、どれかが欠ければグレースケール。(1) と (2) は GPUI と同じで、(3) は XylemUI が足した。(1) Windows のフォントのスムージングの設定が ClearType（`SystemParametersInfoW(SPI_GETFONTSMOOTHINGTYPE)` が `FE_FONTSMOOTHINGCLEARTYPE`。GPUI の `crates/gpui_windows/src/direct_write.rs` 1882〜1897 行目も同じ値を読む。いつ読むかは下の「読む単位と時機」）。(2) ウィンドウが不透明。§13.2 の Mica のように背景を DWM が描くウィンドウでは、文字はグレースケールになる。(3) 画素の並びが RGB か BGR（`IDWriteRenderingParams::GetPixelGeometry` が `FLAT` でない）。GPUI は `GetPixelGeometry` を BGR の入れ替えにだけ使い（`directx_renderer.rs` 863 行目）、`FLAT` の画面にも横の RGB の並びの色を出す。Avalonia は Windows の設定を読まず、いつも横の RGB で描く（`SKPixelGeometry.RgbHorizontal`）が、利用者が切った設定に従う GPUI の形にする。ウィンドウの層（`Win32Window.TextRendering`、型は `XylemUI.Text` の `TextRenderingParameters`）が、この条件からウィンドウの `GlyphCoverage` を決め、`DisplayList.DrawText` に渡す。レンダラは同じ値（`D3D11Renderer.TextRendering`）から、ガンマ・2 つのコントラスト・BGR かどうかを受け取る。値が変わると、ウィンドウは `TextRenderingChanged` を出す
- **読む単位と時機（T2 の Grill の Q9 でオーナーが決定）:** 画素の並び・ガンマ・コントラストは、ウィンドウのいるモニタの値を `IDWriteFactory::CreateMonitorRenderingParams(HMONITOR)` で読む。モニタごとに画素の並びが違うことがあるためである。GPUI は起動のときに 1 回、モニタを指定しない `CreateRenderingParams` で読み（`directx_renderer.rs` 853〜865 行目。ClearType の設定は `direct_write.rs` 184 行目）、そのあと設定を変えても、別のモニタに移っても読み直さない（`WM_SETTINGCHANGE` で読み直すのはホイールの設定だけ、`system_settings.rs` 38〜43 行目）。XylemUI は、ウィンドウを作ったとき、ウィンドウが別のモニタに移ったとき（`WM_DPICHANGED`。DPI が同じモニタの間では `WM_DPICHANGED` が来ないので、`WM_WINDOWPOSCHANGED` で `MonitorFromWindow` が変わったときも）、`WM_SETTINGCHANGE`（フォントのスムージングの設定が変わったとき。スムージングが有効かどうか（行 T8）も同じときに読む）に読み直す。ガンマとコントラスト（下の「ガンマとコントラスト」）も同じ単位と時機で読む。T2 では、ウィンドウを作ったときと `WM_SETTINGCHANGE` を入れる。モニタを移ったときの読み直しは、行 W1 で入れた（§6.1.1「Windows の表示の倍率」）。`GlyphCoverage` が変わると、そのあとのグリフは新しいキー（もう一方の種類のページ）で描かれる。古い種類のグリフはそのページに残り、その種類に場所が要るときにアトラスの LRU で追い出される（消すための処理は足さない）。ページは種類ごとに上限までなので、使わなくなった種類のページは、多くてその上限までメモリに残る（T2 の実装で、種類ごとにページの列を持つ形から分かった。`GlyphAtlasTests.TryGet_KindsAreBoundedOnTheirOwn`）。上限は、既定で定常状態に、グレースケールが 4 MB（1 MB のページを 4 枚）、ClearType が 16 MB（1 MB のページを 16 枚）、1 フレームが求めるときだけその 2 倍まで。CPU のピン留めした配列と GPU のテクスチャ配列の両方に載る。種類が切り替わった後は、2 つの種類の分（定常状態で合わせて 20 MB）が残りうる（T6 のレビューで、それまで「どちらも 4 MB、合わせて 8 MB」と書いていた誤りを直した）
- **グリフとアトラス:** ClearType のグリフは、DirectWrite の `DWRITE_TEXT_ANTIALIAS_MODE_CLEARTYPE` と `DWRITE_TEXTURE_CLEARTYPE_3x1`（1 画素 3 バイト）で描き、R8 のアトラスとは別の、`R8G8B8A8_UNORM` のページのテクスチャ配列に 1 画素 4 バイトで入れる（GPUI の `directx_atlas.rs` 189〜193 行目と同じ）。`GlyphKey` にカバレッジの種類（`GlyphCoverage`）が加わる。そのグリフのメモリは 4 倍になる。ClearType のページは一辺がグレースケールのページの半分（既定 512 px）で、1 枚のバイト数はグレースケールのページと同じ（既定 1 MB）。種類ごとの上限の枚数は 4 倍（既定 16 枚）なので、プロットの数（64）とメモリの上限（16 MB）は 1024 px のページのときと変わらず、ページは使った分だけ取る（T2 のレビューでオーナーが決定、Q10。1024 px の RGBA のページでは、1 行のテキストのためにアイドルのプライベートメモリが 9.5 MB 増え、§11.3 の目安の 64 MB を超えた。512 px にすると、増えなかった）。GPUI は 1024 px の RGBA のテクスチャから始める（`directx_atlas.rs` 164〜174 行目）が、CPU 側の写しを持たない。1 つの `GlyphAtlas` が種類ごとのページの列（`R8` と `R8G8B8A8`。T6 で色のグリフの BGRA の列が加わる）を持ち、`AtlasGlyph` と `GlyphInstance` のページの番号は、その種類の列の中の番号である（GPUI の `directx_atlas.rs` 21〜23 行目も、1 つのアトラスに種類ごとのテクスチャの列を持つ）。ページの id はプロセスの中で一意のまま。`GlyphRun` のコマンドがカバレッジの種類を持ち、レンダラはその種類のテクスチャ配列（`R8` か `R8G8B8A8`）を結びつけて描く
- **ブレンドと描く順:** ClearType のグリフの並びは、デュアルソースのブレンド（`SRC1_COLOR` と `INV_SRC1_COLOR`、アルファは書かない。GPUI の `directx_renderer.rs` 1513〜1530 行目）で描く。DisplayList の順は保ち、ブレンドの状態が変わる所でだけ描画を分ける（グレースケールのグリフと矩形は 1 回の描画のまま）。デュアルソースのブレンドは Direct3D 10 の API にある（`D3D10_BLEND_SRC1_COLOR`）。XylemUI のシェーダは機能レベル 10 で、T2 で、WARP とハードウェア（NVIDIA GeForce RTX 3060 Ti）の両方で、機能レベル 10.0 だけを求めたデバイスでも、色ごとの合成が CPU で同じ式を計算した結果と各色 1/255 以内で合うことを確かめた（`ClearTypeRenderTests`）
- **補正と位置:** 色ごとに補正する（GPUI の `apply_contrast_and_gamma_correction3`。コントラストは `IDWriteRenderingParams1::GetEnhancedContrast`、ガンマの比は T4 と同じ）。BGR の画面ではシェーダで並びを入れ替える。¼ 画素の 4 段階のサブピクセル位置は ClearType でも同じに使う（GPUI と同じ）
- **透過・変換・レイヤー:** 不透明度・変換・画面外のレイヤーの中のグリフはグレースケールで描く。LCD のカバレッジは下の画素の色が分からないと正しく混ぜられないためである（Avalonia もレイヤーでない画面外の描き先で切る、`DrawingContextImpl.cs` 1509 行目）。DisplayList はまだこの 3 つを持たないので、契約だけを今決め、実装は、この 3 つを入れる行 R4 で行う（§5.0「描く語彙とオフスクリーンの層」、D10 の Grill）。層と不透明度は R4c、変換は R4d で入れる（§5.0「層・クリップ・変換・`DrawingContext` の API」）
- **比べ方と測るもの:** T2 の受け入れは Issue に書く。T4 の場面（`benchmarks/compare/text.ps1`）で GPUI と Avalonia（どちらも LCD）と並べ、WARP の読み戻しで色ごとの合成を CPU の合成と比べ、アトラスのメモリ・描画の回数・初めてのラスタライズを測る。T2 で測ると、125 % の T4 の場面の 16 行は、白地でも黒地でも GPUI と同じ画素になった（行の縦の位置だけが違う）。アトラスは、游ゴシックの 150 % の画面で 3.0 MB（1024 px を 3 枚）から 12.0 MB（512 px を 12 枚）になり、追い出しは 0 のまま。アイドルのプライベートメモリは、ClearType で 59.0〜59.4 MB、グレースケールで 57.9〜59.2 MB（§11.3 の目安の 64 MB 以下）。1 フレームの描画は 1 回から 2 回になり、`Draw` の CPU の時間に差は見えず、GPU の時間は 384 グリフの場面で 0.009〜0.011 ms 増えた。初めて出るグリフは、同じ大きさのグレースケールの 1.05〜1.21 倍だった（`docs/benchmarks/t2-cleartype.md`）

**色のグリフ（T6 の Grill でオーナーが決定、Issue #187）:** 比べた版は T4 と同じ（Zed v1.24.3 の GPUI、Avalonia 12.1.4 の SkiaSharp 3.119.4 が使う Skia m119、Flutter 3.47.7）。形式と描き方の理由は §4.6。

- **描き方（PR #192 で Q11、オーナー決定）:** Windows のラスタライザは、`IDWriteFactory4::TranslateColorGlyphRun` で色のグリフを COLRv0 の層（と色の無い部分の輪郭）に分け、層ごとに `CreateGlyphRunAnalysis` でグレースケールのカバレッジを作り（GPUI が層に使う形: `NATURAL_SYMMETRIC`、grid fit は既定、`direct_write.rs` 956〜967 行目）、層の色で premultiplied の BGRA に CPU の上で順に重ねる（"over"）。GPUI は層を GPU で重ねて CPU に読み戻す（885〜1080 行目）。Direct2D・WIC・COM は使わない。T6 で測ると、初めて出る絵文字 1 つは、どのプロセスもまだその大きさで描いていないとき中央値 0.49〜0.66 ms、ほかのプロセスが描いた後は 13〜41 µs、同じプロセスで 2 回目は 10〜30 µs で、最初の絵文字でプライベートメモリは 0.2〜0.4 MB 増えた（`docs/benchmarks/t6-color-glyphs.md`）。COLRv1 か SVG だけを持つグリフは色のグリフとして見分けられず、輪郭を文字の色で描く（§4.6 の縮退動作、行 T11）。PNG のビットマップは下の「PNG のビットマップ」
- **COM の初期化:** PR #188 のレビューの後に Q8 で、WIC のために UI スレッドで `OleInitialize`（STA）を呼ぶと決めた。Q11 で Direct2D と WIC を使わなくなったので、T6 では COM を初期化しない。UI スレッドの STA（GPUI・Avalonia・Flutter はどれも UI スレッドで COM を STA で初期化する。GPUI は `crates/gpui_windows/src/platform.rs` 182 行目、Avalonia は `src/Windows/Avalonia.Win32/OleContext.cs` 29 行目、Flutter のランナーは `windows/runner/main.cpp` 18 行目）は、それを使う最初の行で入れる。最初の行は I1c の DirectManipulation で、`XylemApp.Run` が `OleInitialize` を呼ぶ形で入れた（§7「タッチとペン」の I1c、Issue #400）。行 PL1 で、呼ぶのは Windows のホスト（`Win32PlatformApp`、§6.0）になった。後のクリップボード・ドラッグアンドドロップ・UIA（行 P02b・DD1・P02g）も、それを使う。T6 の実装で分かったこと: .NET はスレッドを COM の MTA で始めるので、UI スレッドで `OleInitialize` を呼ぶと `RPC_E_CHANGED_MODE` が返る（NativeAOT でも同じ）。そのため、その行では、ウィンドウを作るアプリの `Main` に `[STAThread]` を付ける（WPF・WinForms・Avalonia と同じ）
- **見分け方:** 色のグリフかどうかは、ラスタライザが決める。`Measure` は、色のフォント（`IDWriteFontFace2::IsColorFont`）のグリフのうち、COLRv0 の層を求めた `TranslateColorGlyphRun` が `DWRITE_E_NOCOLOR` を返さないものを色のグリフとして返す（GPUI と同じ判定、`direct_write.rs` 1562 行目と 1925〜1952 行目）。色のフォントでなければ調べないので、単色のフォントのグリフの費用は増えない（T6 で、初めても 2 回目も main と同じ範囲だった）。run の形式はフラグの重なりで返る（COLRv0 の層は `TRUETYPE | COLR`。Windows 11 26300 の Segoe UI Emoji で確かめた）ので、フラグとして読む（GPUI も `TRUETYPE` を外してから比べる、954 行目）。アトラスは、単色のキーで聞かれたグリフが色のグリフだと分かると、そのキーを色のグリフへの参照として覚え、色のキーで描いて入れる。`AtlasGlyph` は、入れた種類（`Coverage`）を持つ。`DisplayList.DrawText` は、種類が変わる所でグリフの並びを分ける
- **文字の色:** 層の色が文字の色のとき（COLRv0 のパレットの番号 `0xFFFF`、または色の無い輪郭）は、文字の色で描く（Skia も同じ、`SkScalerContext_win_dw.cpp` 2222 行目）。そのため、そうした層を持つ色のグリフだけ、キーに文字の色を入れる（`GlyphKey.TextColor`。`Color` は `XylemUI.Core` にあり、`XylemUI.Text` から参照できないので、詰めた RGB の `uint` で持つ）。キーに入れる色は不透明（アルファ 255）で、文字の色のアルファ（不透明度）は画素のシェーダだけが掛ける。アルファをキーに入れると、文字の色の層に 2 回掛かり、不透明度だけが違う文字が別のグリフになるためである。Windows 11 26300 の Segoe UI Emoji の色のグリフ 3,487 個には、文字の色の層を持つものは無かった。`GlyphAtlas.TryGet` は文字の色も受け取る
- **PNG のビットマップ（T9 の Grill でオーナーが決定、Issue #207）:** COLRv0 の層を持たず、PNG の絵を持つグリフ（sbix・CBDT）を、色のグリフとして描く。PNG の絵は、IM1 から画像と同じ Wuffs で読む（§5.0.4。T9 の自前のデコーダは、ゴールデン画像の読み手として `XylemUI.Testing` に移した、§12.3）。Flutter と Avalonia は Skia の DirectWrite の経路で描き（`src/ports/SkScalerContext_win_dw.cpp` 1727〜1775 行目と 2346〜2381 行目）、GPUI は描かない（輪郭を黒で描き、輪郭が無ければ何も描かない、`direct_write.rs` 752〜814 行目）。T9 の試作で Noto Color Emoji の CBDT 版を読むと、DirectWrite は色のフォントとして扱い、グリフの形式は PNG だけ（輪郭が無い）、PNG の段は 109 ppem の 1 つだけだった
  - **見分け方:** 色のフォントのグリフで、COLRv0 の層が無く（`TranslateColorGlyphRun` が `DWRITE_E_NOCOLOR`）、`IDWriteFontFace4::GetGlyphImageFormats` が `DWRITE_GLYPH_IMAGE_FORMATS_PNG` を含むものを、PNG の色のグリフとする。COLRv0 の層があれば層で描く（Skia も COLRv0 を PNG より先に試す、1796・1810 行目）。JPEG・TIFF・premultiplied の BGRA の形式は描かない（Skia も描かない）
  - **読み方:** `IDWriteFontFace4::GetGlyphImageData` で、描く大きさ（`PixelSize` を切り上げた整数の ppem）の PNG を取り出す。段は DirectWrite が選ぶ。段が複数あるとき（sbix には 20・32・40・64・96・160 ppem などが入る）にどの段を返すかは、文書（`IDWriteFontFace4::GetGlyphImageData`）に書かれていない。T9 の実装で、20 と 64 ppem の段を持つ試験用のフォント（`XylemUITestBitmap.ttf`）で測ると、求めた ppem 以上でいちばん小さい段を返し、どの段より大きければいちばん大きい段を返した（1〜20 ppem で 20、21〜300 ppem で 64。Windows 11 26300）。PNG があるかは、`GetGlyphImageFormats` にすべての大きさ（1〜65,535 ppem）を範囲として渡して聞く。この呼び出しは範囲の中の段の形式だけを返し、10〜10 ppem では PNG が無かった。縮める比は返った段の `pixelsPerEm` から計算するので、どの段が返っても大きさは合う（PR #208 のレビュー）。PNG は、`XylemUI.Text` の自前のデコーダー（`ZLibStream` で展開する）で premultiplied の BGRA にする。WIC は使わない（T9 の試作で、WIC は最初の 1 回が 3.7〜4.0 ms で COM が要り、2 回目からも 53 µs。自前は 1 回目 134〜152 µs、2 回目から 23 µs で、2,000 グリフの画素は WIC と 1 バイトも違わなかった。プライベートメモリは自前 +0.3 MB、WIC +0.1〜0.2 MB、実行ファイルは自前 +120 KB）。Flutter と Avalonia も、OS のデコーダーではなく Skia に組み込んだ libpng で読む。デコーダーは PNG の仕様のすべての形（色の種類 0・2・3・4・6、ビット深度 1〜16、パレットと `tRNS`、Adam7 のインターレース）を読む。16 ビットの値は `(v + 128) / 257` で 8 ビットに丸める。色を補正するチャンク（`gAMA`・`sRGB`・`iCCP`・`cHRM`）は読み飛ばし、色は sRGB として扱う（Skia の libpng も既定では色を変換しない）。PNG はフォントの中にあり、アプリが同梱するフォントや利用者のフォントから来るので、信頼できない入力として上限を決める（`.cursor/rules/dependencies.mdc` が HarfBuzz について言うのと同じ理由。PR #208 のレビュー）。(1) 大きさ: IHDR の幅と高さは、それぞれ 1 以上で、返った段の `pixelsPerEm` の 4 倍と 4,096 の小さい方以下。展開した後のバイト数（Adam7 の 7 つの段を含む）は 64 ビットで計算する。(2) 展開の量: `ZLibStream` の出力は、IHDR から計算した期待のバイト数だけを読み、それ以上は読まない（期待より短ければ壊れている）。期待のバイト数が、圧縮されたデータの 1,032 倍（deflate が広げられる上限）と 1,024 バイトの和を超えるときは、確保も展開もせずに壊れている。4 MB を超えて広げた作業領域は、その画像の後で小さく戻す（PR #212 のレビューで、68 バイトの PNG が展開の前に 128 MB を確保させ、それがラスタライザの間ずっと残ることが見つかった）。(3) チャンク: どのチャンクの長さも、PNG のデータの残りを超えない。IDAT は続けて並び、合計は PNG のデータの長さを超えない。IHDR が先頭に 1 つだけある。必須のチャンクの CRC が合わないとき（補助のチャンクなら、そのチャンクだけを読み飛ばす。libpng と同じ扱い。PngSuite の `xhdn0g08` と `xcsn0g01` はデータの形が正しく、CRC を見なければ読めてしまう）、色の種類とビット深度の組が仕様に無いとき、圧縮と前処理の方法が 0 でないとき、パレットの画像にパレットが無いとき、行の前処理の種類が 0〜4 でないときも、壊れた PNG とする。このどれかを満たさない PNG と、展開に失敗した PNG を「壊れた PNG」とし、そのグリフの絵が無いものとして輪郭で描く（輪郭が無ければ何も描かない）。例外は投げない。PNG の適合テスト画像（PngSuite）で、すべての形を確かめる。テストに入れる画像は、取得元（http://www.schaik.com/pngsuite/ の `PngSuite-2017jul19.tgz`）・版・ライセンス（同梱の `PngSuite.LICENSE`: 「Permission to use, copy, modify and distribute these images for any purpose and without fee is hereby granted.」、(c) Willem van Schaik, 1996, 2011）を `tests/XylemUI.Text.Tests/` の README に書く（同梱フォントの `OFL.txt` と README と同じ形）。上限のそれぞれを超える最小の PNG（数百バイト）もテストに入れる。デコーダーを `XylemUI.Text` に置くのは、Linux の FreeType の CBDT（v1.x）でも使うためである
  - **縮め方:** 絵を、描く大きさと段の大きさの比（`PixelSize` / `pixelsPerEm`）で、premultiplied のまま面積の平均で縮める（縮めた 1 画素に重なる元の画素を、重なった面積の割合で混ぜる）。Skia は `drawImage` の既定のサンプリング（最近傍）で縮める（2346〜2381 行目）が、T9 の試作で 109 ppem から 16〜24 px に縮めると、最近傍はふちがギザギザになり細部が欠けた。段より大きく描くとき（比が 1 を超えるとき）は、双線形で拡げる（面積の平均で拡げると最近傍と同じになるため。PR #208 で Q4、オーナー決定）
  - **位置と白黒:** 絵の原点（`horizontalLeftOrigin`、段の画素で絵の左上から）に同じ比を掛けて箱の位置にし、ほかの色のグリフと同じく整数の画素に置き、色のページに入れる。Skia は PNG の絵もサブピクセルの位置にずらす（`isSubpixel()` のとき `translate`）が、XylemUI は T6 で決めたとおり整数の画素に置く。文字の色の層は無いので、キーに文字の色は入らない。白黒の設定（下の「なめらかにしない設定」）でも絵は同じに描く（PNG は絵なので、COLRv0 の層のように白黒にはしない。Skia も PNG の絵は設定によらず同じ最近傍で描く。PR #208 で Q5、オーナー決定）
  - **測るもの:** T9 の受け入れは Issue に書く。初めて描く PNG のグリフの費用（新しいプロセスで）、プライベートメモリ、実行ファイルの大きさを測り、テストには fontTools で作った小さな sbix のフォント（`tests/XylemUI.Text.Tests/Fonts/XylemUITestBitmap.ttf`）を使う。T9 の実装で測ると（`docs/benchmarks/t9-png-glyphs.md`）、PngSuite の正しい 162 枚は WIC と同じ画素（16 ビットは設計の丸めで比べた）、壊れた 14 枚はどれも壊れた PNG になった。Noto Color Emoji の PNG のグリフは、読むのに 27〜31 µs、16〜48 px に縮めるのに 39〜68 µs（150 px に拡げるのは 280 µs）。10 MB のこのフォントを初めて開くのに、DirectWrite の `CreateFontFace` が 4.2〜5.4 ms かかった。`XylemUI.E2E.exe` は 36,864 バイト大きくなった（`XylemUI.E2E` はもともと `ZLibStream` を使っていた。使っていないアプリでは +120 KB ほど）
- **位置:** 色のグリフは ¼ 画素の段階を作らず、ペンを最も近い整数の画素に丸めて置く（GPUI と同じ。`crates/gpui/src/window.rs` 4850〜4856 行目で、`round_half_toward_zero` で丸め、段階は 0）。Skia は色のグリフも段階だけずらすが、1 画素 4 バイトで大きいグリフに 4 段階を作るとアトラスが最大 4 倍になるので、GPUI の形にした（T2 でメモリの目安を超えかけた）
- **アトラスと描画:** `GlyphCoverage` に 3 つ目の種類 `Color` を足す。ページは ClearType と同じ形（一辺がグレースケールの半分の 512 px、1 枚 1 MB、上限 16 枚）。画素のシェーダは、テクセル（premultiplied）に文字の色のアルファ（不透明度）を掛ける。ブレンドはグレースケールと同じ `ONE, INV_SRC_ALPHA` なので、色のグリフはグレースケールのグリフと矩形と同じ描画に入る。色のグリフは ClearType で描かない（GPUI も Skia も、色のグリフは ARGB で持つ）。色のページのメモリの上限は、ClearType と同じく定常状態で 16 MB で、3 つの種類を合わせると、定常状態で多くて 36 MB（CPU と GPU のそれぞれに）
- **比べ方と測るもの:** T6 の受け入れは Issue に書く。T4 の場面に絵文字の行を足し、Flutter・Avalonia・GPUI にも同じ行を足して並べる。初めて出る絵文字のラスタライズの時間、単色のグリフの初めての費用の増え方、アトラスのメモリ、アイドルのメモリ（§11.3）を測る（`docs/benchmarks/t6-color-glyphs.md`）

**なめらかにしない設定（T8 の Grill でオーナーが決定、Issue #199）:** Windows の「スクリーン フォントの縁を滑らかにする」を切ると（`SystemParametersInfoW(SPI_GETFONTSMOOTHING)` が `FALSE`）、文字を白黒で描く。比べた 3 つ（GPUI・Flutter・Avalonia）はこの値を読まずになめらかに描くが、Windows の主なアプリは従う（Chromium は `ui/gfx/font_render_params_win.cc` 78〜93 行目、Firefox は `gfx/thebes/gfxDWriteFonts.cpp` 36〜57 行目、WPF は `WpfGfx/core/common/display.cpp` 1771〜1799 行目）。T2 で利用者が切った設定に従う形にした（上の「ClearType」）のと同じ理由である。

- **読む値と時機:** スムージングが無効なら、ClearType の種類（`SPI_GETFONTSMOOTHINGTYPE`）によらず白黒にする（Chromium も種類はスムージングが有効なときだけ見る）。値を読めなければ有効とみなす（種類を読めないときに ClearType とみなす GPUI の形と同じ向き）。従う 3 つはこれと逆で、読めなければ白黒になる（Chromium は `SystemParametersInfo(...) && enabled`、WPF は初期値が `BiLevel`、Firefox は `DEFAULT_QUALITY`）。この呼び出しが失敗することはほぼ無く、Windows の既定は有効なので、XylemUI は既定の見た目の側に倒す（PR #200 のレビュー）。読む時機は ClearType の設定と同じ（ウィンドウを作ったときと `WM_SETTINGCHANGE`）。`TextRenderingParameters` は白黒かどうか（`IsAliased`）を持ち、値が変わるとウィンドウは `TextRenderingChanged` を出す。白黒のときの `Coverage` は `Gray`
- **描き方:** DirectWrite の `DWRITE_RENDERING_MODE1_ALIASED` と `DWRITE_TEXTURE_ALIASED_1x1` で描く（Firefox の WebRender、Skia の白黒の経路と同じ、`src/ports/SkScalerContext_win_dw.cpp` 331〜337 行目）。カバレッジは 0 と 255 だけになる。WPF は既定の文字配置（Ideal）ではグレースケールにするが、それは WPF の文字配置では白黒を描けないためで（`glyphrunslave.cpp` 730〜776 行目）、XylemUI の `IDWriteFactory3::CreateGlyphRunAnalysis` では描けた（T8 の試作、125 %。Skia の注記「`IDWriteFactory2::CreateGlyphRunAnalysis` は白黒が苦手」（1572 行目）の崩れは起きなかった）。描き直しの費用は 0.47〜0.49 µs で、グレースケールと同じだった。測定モードは `NATURAL` のままにする。Skia と Firefox は `ALIASED` を `DWRITE_MEASURING_MODE_GDI_CLASSIC` と組にする（Skia は 331〜337 行目、Firefox は `font.rs` 95〜101 行目）が、PR #200 のレビューの後の試作で、1 つのグリフを描く今の形では、`GDI_CLASSIC` にしても画素は 1 つも変わらなかった（Segoe UI と Yu Gothic UI、12・14・16・20 px、100・125・150 % を、場面の倍率を差し替えて描いた）。縦線の太さは、どの行でも 16 本が同じ幅だった
- **位置:** 白黒のグリフは ¼ 画素の段階を作らず、色のグリフと同じく、ペンを最も近い整数の画素に丸めて置く（`GlyphPosition.Round`、キーの段階は 0）。白黒は ¼ 画素を表せないので、試作で段階を作っても、縦線の位置の誤差は 0.45〜0.50 画素で同じだった。Chromium も、アンチエイリアスしないときはサブピクセルの位置を切る（`third_party/blink/renderer/platform/fonts/win/font_platform_data_win.cc` 61〜69 行目。間隔がそろわなくなるため）
- **送り幅:** 変えない。HarfBuzz の送り幅のまま描き方だけを変えるので、設定を切り替えても文字の幅とレイアウトは変わらない（ClearType とグレースケールを切り替えるときと同じ）。Chromium と Firefox は、Skia の白黒の経路で `DWRITE_MEASURING_MODE_GDI_CLASSIC` の丸めた大きさになる。代わりに、文字の間隔がそろわない。送り幅が端数を持つまま、グリフごとにペンを最も近い画素に丸めるので、隣り合うグリフの間隔は 1 画素の幅でばらつく（試作で、16 個の `l` の間隔は、どの行・どの倍率でも最小と最大が 1 画素違った。100 % の Segoe UI 12 px で 2 と 3 画素、150 % の 20 px で 7 と 8 画素）。Chromium がサブピクセルの位置を切るのはこのばらつきを避けるためで、Chromium は丸めた送り幅の側にいる。XylemUI はばらつきを受け入れる。各グリフは正確なペンの位置から 0.5 画素以内にあり、行の長さはグレースケールと同じになる。丸めた送り幅では、ずれが行の中で足し合わさり、設定を切り替えると折り返しとレイアウトが変わる（PR #200 のレビュー）
- **色のグリフ:** 層も `ALIASED` で描き、層のカバレッジは 0 と 255 だけになる（Skia も白黒のときは層をアンチエイリアスしない、2204 行目）。位置は今と同じ整数の画素
- **キーとアトラス:** `GlyphKey` に白黒かどうか（`Aliased`）を足す。白黒の単色のグリフは、グレースケールと同じ R8 のページに入り、同じ LRU で追い出される（種類を増やさないので、設定を切り替えても残るページは増えず、メモリの上限は変わらない）。白黒の色のグリフは色のページに入り、色のキーも `Aliased` を持つ。描画はグレースケールと同じで、グレースケールの補正は 0 と 1 を変えないので、画素のシェーダもブレンドも変えない。`DisplayList.DrawText` は白黒かどうかを受け取る（ウィンドウが決める。種類と同じ）
- **比べ方と測るもの:** T8 の受け入れは Issue に書く。エージェントはシステムの設定を変えないので、テストと T4 の場面（`--aliased`）は白黒を指定して描く。カバレッジが 0 と 255 だけで、グリフが整数の画素にあり、送り幅がグレースケールと同じことを確かめる。T4 の 16 個の `l` の行で、隣り合う縦線の間隔のばらつきが 1 画素以内で、縦線の太さが行の中でそろうことを、100・125・150 % で確かめる（場面に倍率を指定する引数を足し、システムの表示の倍率は変えない）。初めて描く白黒のグリフの費用（どのプロセスもまだその大きさで描いていないとき）とアトラスのグリフの数を測る。設定を切ったときにウィンドウが描き直すことは、オーナーが設定を切って確かめる。そのとき、Chromium（Edge）の白黒の画素も 1 回取り込んで、参考として並べる。T8 の実装で測ると（`docs/benchmarks/t8-aliased.md`）、3 つの倍率の白地と黒地のどれでも、文字の画素の値は 0 と 255 だけ、間隔のばらつきは 1 画素以内、縦線の太さは行の中でそろった。T4 の場面でラスタライズするグリフは 244 個で、グレースケールの 270〜276 個より 1 割ほど少なく、ページと描画の回数は同じだった。初めて描く白黒のグリフは 85〜104 µs（グレースケールは 103〜124 µs）で、DirectWrite のプロセスをまたぐ共有は描き方ごとなので、設定を切り替えた直後はどのグリフも初めての費用になる（行 T5 の材料）

**グリフの描き方（T4 の Grill でオーナーが決定、Issue #157）:** 比べた版は Flutter 3.47.7（とその DEPS が固定する Skia）、Avalonia 12.1.4（SkiaSharp 3.119.4）、Zed v1.24.3 の GPUI。

- **ラスタライザ:** Windows は DirectWrite（`IDWriteFactory3::CreateGlyphRunAnalysis` でグレースケールのカバレッジを作る）、macOS は Core Text（行 P06）、Linux は FreeType。3 つとも Windows と macOS では OS のラスタライザで描くためである。Flutter は Windows で `SkFontMgr_New_DirectWrite`、macOS で `SkFontMgr_New_CoreText` を使う（`engine/src/flutter/txt/src/txt/platform_windows.cc` 15 行目、`platform_mac.mm` 42 行目）。Avalonia の SkiaSharp は GDI のフォントマネージャを外してビルドし、Windows では DirectWrite で描く（SkiaSharp の `native/windows/build.cake` 64 行目）。GPUI は Windows で DirectWrite、macOS で Core Text、Linux で swash。OS のラスタライザは、フォントの `gasp` 表とフォントに書かれたヒントを使い、Windows の他のアプリと同じ見た目になる。シェーピングは HarfBuzz のまま（§4.1）。Windows の `IGlyphRasterizer`（下の「置き場所」）が、`Font` ごとに DirectWrite の font face を作る。OS のフォント（`Font.FromFile`、§4.5）はそのファイルから（`CreateFontFileReference`）、同梱フォントとテストのフォントはバイト列から写さずに作る（`IDWriteInMemoryFontFileLoader`、`IDWriteFactory5`）。DirectWrite は、ファイルのフォントについて、ある大きさで描いたグリフをほかのプロセスと共有し、メモリのフォントについては共有しない。T4 で測ると、どのプロセスもまだその大きさで描いていないグリフは 1 つ 78〜103 µs（ほぼすべてが `CreateGlyphRunAnalysis`、grid fit を切っても同じ）、どこかのプロセスが描いた後は 1.5〜3.0 µs、同じプロセスで 2 回目からは 1.0〜2.7 µs だった（main の FreeType は初めてでも 4.0〜6.7 µs）。GPUI も Skia（Flutter・Avalonia）も同じ `CreateGlyphRunAnalysis` で描くので、同じ費用を払う（オーナー決定、T4。この値は行 T5 の材料。`docs/benchmarks/t4-glyphs.md`）。Windows と macOS のビルドは FreeType をリンクしない（macOS は P06 で Core Text にするときに外す）
- **位置:** 横に ¼ 画素の 4 段階のサブピクセル位置を作り分け、縦は作り分けない。GPUI（`SUBPIXEL_VARIANTS_X` が 4、`SUBPIXEL_VARIANTS_Y` が 1、`crates/gpui/src/text_system.rs` 49・52 行目）と Impeller（横に ¼ 画素、`impeller/typographer/font_glyph_pair.h` 86〜112 行目と `backends/skia/text_frame_skia.cc` 59〜62 行目）と同じ。グリフの位置を ¼ 画素に丸め、整数の部分にグリフの四角を置き、端数の段階だけずらしてラスタライズしたものをアトラスに入れる（GPUI の `crates/gpui/src/window.rs` 4748〜4757 行目と同じ）。DirectWrite は `CreateGlyphRunAnalysis` の `baselineOriginX` に端数を渡し、FreeType はアウトラインを端数だけ動かしてから描く。ベースラインは整数の画素で、`GlyphInstance` も整数の画素のまま
- **ヒンティング:** Windows は DirectWrite の推奨に従う（`IDWriteFontFace3::GetRecommendedRenderingMode` が返す描き方と grid fit。`OUTLINE` は `NATURAL_SYMMETRIC` に替える。GPUI の `crates/gpui_windows/src/direct_write.rs` 709〜728 行目と同じ）。Skia の DirectWrite の経路も、ヒンティングが「なし」でなければ grid fit を有効にし、描き方をフォントの `gasp` 表と大きさで決める（Flutter の Skia の `src/ports/SkScalerContext_win_dw.cpp` 357〜411 行目）ので、Windows の Flutter と Avalonia も同じ考え方になる。Linux は FreeType の light（`FT_LOAD_TARGET_LIGHT`、縦だけ画素に合わせる。Skia の `kSlight` と同じ、`SkFontHost_FreeType.cpp` 969 行目。Flutter の既定は `kSlight`、`modules/skparagraph/include/TextStyle.h` 319 行目）。大きさや倍率で切り替えない
- **ガンマとコントラスト:** グリフの画素のシェーダで、カバレッジを文字の色で補正する（GPUI の `crates/gpui_windows/src/alpha_correction.hlsl`。Windows Terminal の `dwrite.hlsl` から）。値は、Windows では `IDWriteRenderingParams1` の `GetGamma` と `GetGrayscaleEnhancedContrast` を読む（GPUI の `directx_renderer.rs` 853〜865 行目は起動のときに 1 回読む）。T4 では起動のときに 1 回読み、T2 からは上の「ClearType」の「読む単位と時機」に従って、ウィンドウのいるモニタの値を読み直す。ほかの OS では GPUI の既定のガンマ 1.8、グレースケールのコントラスト 1.0、ClearType のコントラスト 0.5（`crates/gpui_wgpu/src/wgpu_renderer.rs` 2585〜2602 行目。`TextRenderingParameters.Default`）。アトラスは色によって増えない
- **置き場所（T4 の Grill）:** `XylemUI.Text` に `IGlyphRasterizer` を置き、`GlyphAtlas` は FreeType を直接呼ばずにこれを呼ぶ。Windows の実装（DirectWrite）は `XylemUI.Platform.Windows` に置き、`Font` に対応する `IDWriteFontFace3` を手元の表に持つ（`Font` 自身は font face を持たない）。Linux の実装（FreeType）は `XylemUI.Text` に置く（行 P04）。フォントを探すのは F1 の `IFontProvider`（§4.5）、描くのは `IGlyphRasterizer` と分ける。GPUI は 2 つを OS ごとの 1 つの `PlatformTextSystem` にまとめる（`crates/gpui/src/platform.rs` 1441 行目）が、XylemUI は F1 で `IFontProvider` を分けたので、それに並べる。`XylemUI.Text` から DirectWrite を直接呼ぶと、`Text` を Windows の TFM に分けることになり、OS を問わないパッケージ（§4.1）でなくなる。色のグリフは T6 で足した（上の「色のグリフ」）

```csharp
// XylemUI.Text
public interface IGlyphRasterizer
{
    // ペンを整数の画素に置いたときの、グリフのインクの箱（整数の画素）。インクが無ければ幅 0
    GlyphBox Measure(in GlyphKey glyph);
    // カバレッジを destination に書く。Gray は 1 画素 1 バイト、Rgb は 1 画素 4 バイト（R・G・B と使わない 1 バイト）、
    // Color は 1 画素 4 バイト（premultiplied の B・G・R・A）。
    // destination は Measure の箱の大きさで、行は stride バイトずつ離れる
    void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride);
}
// 1 つのインスタンスは 1 本のスレッドで使う。別々のインスタンスは別々のスレッドで同時に使える（行 T5）。
// GlyphAtlas(Func<IGlyphRasterizer> create, ...) はスレッドごとに 1 つ作り、GlyphAtlas(IGlyphRasterizer, ...) は 1 本だけで描く

// カバレッジの種類: グレースケール、ClearType の色ごとのカバレッジ（行 T2）、色のグリフ（行 T6）
public enum GlyphCoverage : byte { Gray, Rgb, Color }

// PixelSize は 1 em の画素数（論理ピクセルの大きさ × スケールファクタ、丸めない）。SubpixelX は横の段階（0〜3、¼ 画素ずつ右へ）
// TextColor は、文字の色の層を持つ色のグリフだけが持つ文字の色（不透明。赤を下位のバイトに詰め、アルファは 255）。ほかのグリフは 0
// Aliased は白黒（Windows のフォントのスムージングが無効、行 T8）。白黒のグリフの SubpixelX は 0 で、Coverage は Gray か Color
public readonly record struct GlyphKey(Font Font, uint GlyphId, float PixelSize, int SubpixelX, GlyphCoverage Coverage, uint TextColor, bool Aliased);

// Left はペンから右へ、Top はベースラインから上へ。IsColor は色のグリフ、UsesTextColor は文字の色の層を持つ色のグリフ
public readonly record struct GlyphBox(int Left, int Top, int Width, int Height, bool IsColor, bool UsesTextColor);
```

  `GlyphAtlas` は `Measure` で箱の大きさを知ってから場所を取り、その場所に `Rasterize` で直接書く（確保もコピーも増やさない）。アトラスのキーは `GlyphKey`。`Rasterize` のカバレッジは、グレースケールが 1 画素 1 バイト、ClearType が 1 画素 4 バイトで、2 つは別のアトラスのページに入る（上の「ClearType」、行 T2）。色のグリフは 1 画素 4 バイトの premultiplied の BGRA で、3 つ目の種類のページに入る（上の「色のグリフ」、行 T6）
- **大きさ（PR #158 のレビュー）:** `GlyphKey.PixelSize` は、論理ピクセルの文字の大きさにスケールファクタを掛けた `float` で、整数に丸めない（§6.1 の Fractional Scaling）。125 % の 14 px は 17.5 px で描く。整数に丸めると、HarfBuzz のアドバンス（フォント単位から正確な大きさで換算する）と最大で半画素ずれる。`DisplayList.DrawText` も同じ `float` を取り、アドバンスをこの値で換算する。GPUI の `RenderGlyphParams` も `font_size`（f32）と `scale_factor`（f32）をキーに持つ（`crates/gpui/src/text_system.rs` 1264〜1273 行目）。DirectWrite は大きさを `float` で、FreeType は 1/64 画素（`FT_Set_Char_Size`）で受け取る。ただし DirectWrite は、ヒントを実行するフォントを描くとき、端数の大きさを整数の画素に丸める（T8 で、游ゴシックの 2,000 グリフが、17.5 px と 18 px でグレースケールも白黒も同じ箱とカバレッジだった。`docs/benchmarks/t8-aliased.md`）。アドバンスは丸めないので、ヒントのあるフォントでは、グリフとアドバンスが最大で半画素ずれる（グリフは送り幅より最大 3% ほど大きい）。行 T10（Issue #215）で調べると、Segoe UI も同じで、最も近い整数に丸め（ちょうど半分は上）、grid fit を切っても、GPUI のように変換で倍率を掛けても変わらなかった。GPUI・Skia（Flutter・Avalonia）も 17.5 px を丸めずに DirectWrite に渡し、丸めた分を補う変換を持たないので、同じに描く。そのため直さない（T10、オーナー決定）。端数のまま描くには DirectWrite のラスタライザを使わず輪郭から描くことになり、Windows の他のアプリと見た目が違ってくる。送り幅を整数に丸めると、上の半画素のずれがレイアウトに戻る
- **FreeType を外す道筋（PR #158 のレビュー）:** `Font` は FreeType を呼ばない。`FamilyName` は HarfBuzz の `hb_ot_name_get_utf16` から、FreeType と同じ順で読む（OS/2 の `fsSelection` の bit 8 が立っていれば name ID 16、1。立っていなければ 21、16、1。FreeType 2.14.3 の `src/sfnt/sfobjs.c` 1048〜1068 行目）。T4 で、Windows のフォントの 393 個の face のすべてで FreeType と同じ名前になった。`UnitsPerEm` はもともと HarfBuzz から読んでいる。ネイティブのライブラリは P04 / P06 まで Windows でしか作らないので、T4 で FreeType の P/Invoke と `vendor/` のビルドも外した（残すと、どこでもビルドもテストもされないコードになる）。FreeType の face は Linux の `IGlyphRasterizer` が `Font` ごとに作って持ち（Windows の実装が font face を持つのと同じ形）、P04 で FreeType のビルドと一緒に入れる。S8a のインクの箱のテスト（アウトラインの箱との一致）は DirectWrite の実装のテスト（Platform.Windows）に移し、FreeType の実装のテストは P04 で書く。`XylemUI.E2E.exe` は 0.58 MB 小さくなった（4,485,632 → 3,896,832 バイト）
- **アトラスの見込み（PR #158 のレビュー）:** 1 つのグリフが取る段階は、そのグリフが出るペンの位置の端数で決まる。最悪は 4 倍。ラテン文字はアドバンスが端数を持つので、よく出るグリフは 4 段階に近づく。日本語の全角の文字はアドバンスが 1 em なので、1 em が整数の画素の大きさ（100 % の 14 px、150 % の 21 px）では行の中で端数が変わらず 1 倍に近い。1 em が半画素を持つ大きさ（125 % の 14 px は 17.5 px）では 2 段階を使う。S8b の日本語の画面（150 % で 525 グリフ）は、大半が全角なので 1〜2 倍になると見込む。測った値がこの見込みを外れたら、理由を調べる。T4 で測ると、最初の画面は 1,076 グリフ（2.05 倍。125 % で 1,068、100 % で 1,093）で、見込みを少し超えた。全角の文字のうち整数の画素に乗ったのは 1,543 個中 153 個だけで、全角の文字は 1.87 倍、それ以外は 2.70 倍だった。設計書の文書は行の中に半角の文字（コードの名前や数字）が多く、その後ろの全角の文字もペンの位置が端数を持つためである。既定の大きさ（ページ 1024 px・プロット 256 px・上限 4 ページ）のままで、どの倍率でも追い出しは 0（ページは 3 枚まで）なので、既定は変えない
- **比べ方と測るもの:** T4 の受け入れは Issue に書く。4 つのアプリ（XylemUI・Flutter・Avalonia・GPUI）で同じ文字列を描いた画素を並べてオーナーが目で判断し、アトラスの大きさを 4 段階の位置で測り直し、`GlyphInstance` を 1 本の配列にした理由を測る

**S8b（C# 版で検証済み、Issue #51）:** アトラスのページは GPU では 1 枚のテクスチャ配列（`R8_UNORM`）のスライスで、ページの番号がそのままスライスになる。ページごとに別のテクスチャにすると、ページが変わるたびに描画を分けることになるためである。各ページはプロセスの中で一意な id を持つ。レンダラは、id が変わったページ（新しいページ、捨ててから足し直したページ）だけを丸ごと送り、他のページは変わった領域（`DirtyRegions`）だけを `UpdateSubresource` で送る。送るのは DisplayList ができた後・インスタンスを書く前（上の図の順）。テクスチャ配列は、ページがスライスより多くなったときと、上限を超えた分のページが捨てられたときに作り直す。まだ有効なスライスは GPU の上で写すので、送り直さない。こうして GPU のメモリも上限のページ数に戻る（§5.3）。レンダラは送った後に変わった領域を消すので、1 つのアトラスを描くレンダラは 1 つだけ（共有は行 MW1 が行 P10 から引き取り、測ってから決める。§6.0.1）。ページは `MaxPages` の 2 倍（`PageLimit`）を超えない。1 フレームで上限を超えて新しいグリフを求めたとき、または `BeginFrame` を呼ばないとき、入らないグリフは `TryGet` が `false` を返し、描かない（S8b のレビュー）。プロットの LRU は、そのフレームで使っていないプロットのうち最後に使ったフレームが最も古いものを選ぶ。キャッシュから返したグリフも、そのプロットを使ったことにする。追い出したプロットは画素を 0 にして、プロット全体を変わった領域に加える。大きさは `samples/HelloText --atlas-sizing` で決めた。`docs/design.ja.md` を 1 行 80 字に切り、40 行の画面（10 行に 1 行が 20 px の見出し、他は 14 px の本文、それぞれ表示の倍率倍）を、1 フレームに 1 画面ずつ送る（毎フレーム新しい画面になる、最も重い場合）。フォントは游ゴシック（`YuGothR.ttc`）。150 % の画面は 525 グリフで、1024 px のページ 1 枚に収まる。300 % では 1024 px のページが 4 枚要る。ページ 1024 px・プロット 256 px・上限 4 ページでは、150 % でも 300 % でも追い出しは 0 で、1 フレームのラスタライズは初めて出る文字の分だけ（中央値 14、p95 57、最大 184）、GPU のメモリは 4 MB 以下だった。300 % で 128 px のプロットか上限 1〜2 ページにすると、1 フレームに 9〜11 プロットを追い出し、53〜68 グリフをラスタライズし直した。2048 px のページは 100 % の画面でも 4 MB を取る。したがって既定はページ 1024 px・プロット 256 px・上限 4 ページ（Skia の既定と同じ大きさ）。初めて出る文字が多いフレーム（最大 184 グリフ、S8a の約 20 µs で約 3.7 ms）は §11.3 の DisplayList 構築の 1.0 ms を超えるので、M1a で測る。

アトラスの CPU 側メモリは、GC ヒープの断片化を避けるため `NativeMemory.Alloc` で確保するか、`GC.AllocateUninitializedArray<byte>(size, pinned: true)` でピン留めヒープ（POH）に置く。FreeType のラスタライズ結果を直接書き込み、そのまま GPU へ転送する。

**S8（MoonBit 版で検証済み。C# 版で再検証）:** HarfBuzz（LTR Latin / Han）→ FreeType ラスタライズ → CPU アトラス一括アップロード → 頂点 quad → D3D11 Present が通った。英字・日本語は readback のインク画素で確認。欠落文字は glyph 0（`.notdef`）で終端し、後続グリフの id は残った。BiDi・改行2パス・フォントフォールバック連鎖は入れていない。

### 5.0.4 画像とアイコン（D13 の Grill で決定、Issue #165）

画像の形式・デコーダ・キャッシュ・テクスチャと、アイコンの描き方を決める。比べたのは Flutter 3.47.8・Avalonia 12.1.4・GPUI（Zed v1.25.3）である。行は IC1（アイコン）・S11（デコーダの spike）・IM1（画像）で、R3 の後、G1 の前に置く。

- **形式:** PNG・JPEG・WebP・GIF・BMP・ICO を読む。Flutter と Avalonia が共通して読む形式である（Flutter の `engine/src/flutter/lib/ui/painting/image_generator_registry.cc` 34〜40 行目、Avalonia の `src/Skia/Avalonia.Skia/ImmutableBitmap.cs` 28 行目の `SKBitmap.Decode`）。WBMP は読まない。HEIF と AVIF は行 IM2（v1.x）に置く。Flutter は HEIF を OS のデコーダでだけ読み、Windows の WIC で読むには Store の拡張機能が要る
- **アニメーション:** GIF と WebP のアニメーションを再生する（Flutter と GPUI。Avalonia は最初のフレームだけ）。次に出すフレームだけを、出す前にワーカーのスレッドでデコードする（Flutter の `getNextFrame`、`multi_frame_codec.cc` 269〜311 行目）。GPUI のように全フレームを先にデコードしないので、長いアニメーションでもメモリが一度に膨らまない。次のフレームの時刻はタイマーで待ち、鳴ったら行 AN1 のフレームの時計（§2.14）の一覧に入って次の画素を出す。動きを減らす設定のとき、窓を隠しているか最小化しているとき、要素が描かれないときは進めない。行 IM1 の 3c で実装した（Issue #783）
  - **比べたもの（IM1 の Grill の 6〜8 ラウンド目、Issue #765）:** Flutter 3.47.8（Skia は commit `8df24be`）、GPUI（zed v1.25.3）、libwebp 1.6.0。Avalonia 12.1.4 は最初のフレームだけを出し、画像のキャッシュも持たないので、下の項目には出てこない
  - **アニメーションかどうか:** デコードの前に画像の大きさを読む shim の `xi_info` が、アニメーションかどうかも返す。WebP はヘッダの印（libwebp の `WebPBitstreamFeatures.has_animation`）、GIF は 2 つ目のフレームがあるかで見分ける（Wuffs の `decode_frame_config` は、デコードしなかったフレームの画素を飛ばして次のフレームへ進む）。フレームが 1 つの GIF と WebP は、今の静止画の道のまま読む。静止画の口（`xi_decode`）は、アニメーションの WebP を読まない（`has_animation` を見て「読めない」を返す）。アニメーションは、下の「デコードと合成」の口で読む
  - **フレームの時間と繰り返し（同じ Grill の Q34）:** 各フレームを出しておく時間は、ファイルの値をそのまま使い、下限を設けない。Flutter も、前のフレームを出してからの時間がファイルの値以上かを見るだけである（`packages/flutter/lib/src/painting/image_stream.dart` 1101 行目）。ブラウザは 10 ms 以下の値を 100 ms に上げるが、Flutter も GPUI も上げない。WebP の仕様は、0（と多くは 10 ms 以下）の扱いを実装に任せている。1 回の UI のフレームで進めるのは 1 フレームまでなので、時間が 0 のファイルは画面の更新の速さで進む。繰り返しの回数はファイルの値に従い、終わったら最後のフレームで止まる（Flutter の同じファイル 1080〜1082 行目）
  - **進め方（同じ Grill の Q42）:** 項目（キャッシュの 1 件、下の「キャッシュ」）は、今のフレームが描かれたフレームの終わりに、次のフレームのデコードをワーカーに頼み、今のフレームの時間のタイマーを掛ける。タイマーは Tooltip や TextField と同じ `TimeProvider` のタイマー（§12.2）で、項目ごとに 1 つ作り、掛け直して使う。タイマーが鳴り、次のフレームの画素も届いていたら、項目は行 AN1 の一覧に入る。一覧に入れることが、次の UI のフレームを頼む（§2.14「フレームの時計」）。そのフレームで項目は、画素をテクスチャに渡し、その画像を出している要素のノードに描き直しの印を付けて、一覧から出る。フレームの時間は、そのフレームの時刻から数え直す。遅れた分を取り戻して先のフレームへ飛ぶことはしない（Flutter も、出したフレームの時刻 `_shownTimestamp` から数える）。Flutter も次のフレームをタイマーで待つ（`image_stream.dart` 1090〜1091 行目と 1148〜1153 行目）。GPUI は、アニメーションの画像の layout を求めるたびに次のフレームを頼む（`crates/gpui/src/elements/img.rs` 382〜388 行目）。画像が出ている間は毎フレーム頼むことになり、フレームの時間が長い画像でも UI スレッドが毎フレーム起きるので、取らない。3c で、NativeAOT で、実際のフレームの間隔をファイルの値と比べ、UI スレッドが起きた回数を測った（`docs/benchmarks/im1-animation.md`、60 Hz、512 × 512 の GIF と WebP）。フレームの時間が 100 ms と 40 ms のファイルでは、遅れ（前のフレームを出してから次を出すまでの時間から、ファイルの値を引いたもの）は p50 で 6.6〜9.4 ms、最大で 12.4 ms で、UI の 1 フレーム（16.7 ms）を超えなかった。メッセージループは、アニメーションの 1 フレームにつき 3 回起きる（ワーカーの結果、タイマー、UI のフレーム）。100 ms のファイルでは 1 秒に 28 回である。フレームの時間が 0 ms の GIF は、画面の更新ごとに 1 フレーム進み、出し始めの 3 フレームだけ、遅れが 18・33・48 ms になった。UI の 1 フレームを超えたのでオーナーに戻し、3c を止めずに、窓を開いた直後のフレームの間隔を調べる行 Q13（Issue #788）に分けた
  - **デコードと合成（同じ Grill の Q35）:** ワーカーは、合成の済んだキャンバスの全体を渡す。GIF は Wuffs でフレームごとにデコードし、shim が、前のフレームの後始末（disposal）と重ね方を当てる。「前の絵に戻す」後始末のために、キャンバスを 2 枚持つ（Flutter も前のフレームを 1 枚持つ、`engine/src/flutter/lib/ui/painting/multi_frame_codec.cc` 131〜138 行目）。WebP は libwebp の `WebPAnimDecoder` で読む。合成の済んだキャンバスの全体を返すデコーダで（libwebp 1.6.0 の `src/webp/demux.h` 316〜320 行目）、中にキャンバスを 2 枚持つ（`src/demux/anim_decode.c` 50〜51 行目の `curr_frame` と `prev_frame_disposed`、確保は 138〜143 行目）。`WebPAnimDecoder` は、libwebp の配布の中の libwebpdemux にある。今の libwebp のビルドがすでに作って install している（libwebp 1.6.0 の `CMakeLists.txt` 433 行目と 457 行目）ので、3c で足したのは、shim に入れるライブラリの一覧（`vendor/build.ps1`）と、NativeAOT のリンクの一覧（`XylemUI.Imaging.targets`）である（§9）。shim には、アニメーションのデコーダを開く・次のフレームを合成して出す・閉じる、の口（`xi_animation_open`・`xi_animation_next`・`xi_animation_close`）を足した。画像のバイト列は、デコーダを閉じるまで C# が動かない場所に留める。項目が自分で読んだバイト列（ファイル、リソース）は、GC が動かさないヒープ（pinned object heap）の配列に写してから留め、`FromBytes` のバイト列は写さずにその場で留める。閉じ忘れたデコーダは、ファイナライザがネイティブのデコーダを閉じて留めを外す（PR #794 のレビュー）
  - **色（同じ Grill の Q47）:** sRGB でない ICC を持つアニメーションの WebP は、すべてのフレームを sRGB に直す。ワーカーが、合成の済んだキャンバスから、渡すバッファへ skcms で変換する。順は静止画（下の「EXIF の向きと色」の Q23）と同じで、premultiply していない値で変換し、premultiply し、それから縮める。デコーダのキャンバスは書き換えない（次のフレームの合成に使うため）。ICC があって縮める画像だけ、キャンバスと同じ大きさの作業のバッファが 1 つ増える。費用はワーカーのスレッドで 1 画素 1 フレームあたり約 6.5 ns（`docs/benchmarks/im1-color.md` の 6.3〜6.6 ns）で、512 × 512 なら 262,144 画素 × 6.5 ns = 約 1.7 ms。GIF は直さない（`ColorReader` は GIF の色の情報を読まない。Skia の Wuffs の道も読まない、`src/codec/SkWuffsCodec.cpp` 739〜742 行目）。Flutter（Impeller）とは違う。Flutter は、アニメーションのフレームを画像の色空間のままデコードし（`multi_frame_codec.cc` 65 行目）、sRGB に直すのはフレームが 1 つの道だけである（`image_decoder_impeller.cc` 119〜154 行目）。GPUI と Avalonia は色を直さない。違える理由は、下の「EXIF の向きと色」で「埋め込みの ICC は sRGB に直す」と決めているからで、直さなければ、同じファイルの色が静止画とアニメーションで変わる。費用はワーカーのスレッドの上で、sRGB でない ICC を持つファイルにだけ掛かる。Skia のコーデックは、フレームを変換してから重ねる（`src/codec/SkWebpCodec.cpp` 659〜669 行目と 726〜747 行目）。この順は `WebPAnimDecoder` では取れないので、重ねてから変換する。2 つの順で値が違うのは、半透明で重ねた画素だけである（`WebPAnimDecoder` は premultiply していない値で重ねる、libwebp 1.6.0 の `src/demux/anim_decode.c` 219〜228 行目）
  - **デコードの大きさ（同じ Grill の Q43）:** 静止画と同じく、目標の大きさ（下の「デコードの大きさ」）と一辺 8,192 画素の上限を当てる。合成は元の大きさのキャンバスで行い、ワーカーが渡す前に縮める。キャッシュの鍵も静止画と同じである。Flutter とは違う。Flutter は、フレームが 2 つ以上の画像に目標の大きさを当てない（`engine/src/flutter/lib/ui/painting/image_descriptor.cc` 194〜208 行目）。違える理由は、フレームごとの費用（アップロードと mipmap、下の「テクスチャ」）がテクスチャの大きさに比例するからである
  - **止めるとき（同じ Grill の Q37）:** 次の間、項目は次のフレームのデコードもタイマーも頼まない。入り方と出方は次のとおり
    - 動きを減らす設定（§2.14）: 最初のフレームを出して止まる。再生の途中で設定が入ったら、出しているフレームで止まり、設定が外れたら、そのフレームの時間のタイマーから続ける（Flutter の `packages/flutter/lib/src/widgets/image.dart` 1147 行目）。設定が変わったとき、窓のキャッシュが、出ているアニメーションの項目を止めるか、続けさせる
    - 窓を隠しているか最小化している（§2.11「隠した窓と最小化した窓のフレーム」）: フレームが回らないので進まない。止まっている間に鳴ったタイマーは、項目を一覧に 1 回入れるだけで、次のタイマーは、窓が戻ってフレームが回るまで掛からない。戻ったら、そのフレームの時刻から続ける。一覧に入ったままの項目を放すときの扱いは、下の「デコーダの持ち主と寿命」
    - 要素が描かれない: 進めた後に 1 回も描かれなかった項目は、次を頼まずに止まり、また描かれたフレームの終わりから続ける。遷移（§2.14）と同じ見方である。自分か祖先が隠れているノードは、描く関数が呼ばれないので止まる。仮想化で作っていない行には要素が無いので、項目を出している要素に数えない。スクロールで見えない所にあるだけのノードは、描く関数が呼ばれる（描画は範囲の外のノードを省かない）ので進み続ける
    - 前面でない窓（ほかの窓がキーボードを持っている）は止めない。Flutter も、前面でないだけの間はフレームを回す（`packages/flutter/lib/src/scheduler/binding.dart` 414〜428 行目の `inactive`）。GPUI は、窓が前面でないとアニメーションの画像の次のフレームを頼まない（`img.rs` 384 行目）。並べて見ている窓の画像が止まるので、取らない
    - どの要素も出していない（キャッシュが持っているだけ）: 下の「キャッシュの中のアニメーション」
    - 繰り返しが終わった: 最後のフレームで止まり、戻らない
    - ヘッドレスの既定（下の「ヘッドレス」）
  - **キャッシュの中のアニメーション（同じ Grill の Q41）:** 同じ鍵の要素は 1 つの項目を分け合い、同じ時刻に同じフレームを出す。どの要素も出していない項目は、キャッシュに残っている間、デコーダを持ったまま止まり、また使われたら止まったフレームから続ける（Flutter も、聞き手がいなくなるとタイマーを止め、戻ると続きをデコードする、`image_stream.dart` 1173 行目と 1162〜1163 行目）。繰り返しが終わったら、デコーダを放し、項目は最後のフレームの静止画になる（Flutter もコーデックを捨てる、同じファイル 1086 行目）
  - **数えるバイト数（同じ Grill の Q41）:** アニメーションの項目は、実際に持つバイト数で数える。目標の幅 × 目標の高さ × 4 の 2 つ分（テクスチャと、アップロードのバッファ）、キャンバスの幅 × キャンバスの高さ × 4 の 2 つ分（デコーダの 2 枚のキャンバス、元の大きさ）、項目が自分で読んだファイルのバイト列（`FromBytes` のバイト列はアプリのメモリなので数えない）、ICC があって縮める画像の作業のバッファ（キャンバスと同じ大きさ）1 つ、の合計である。デコーダの構造体と Wuffs の作業のバッファは数えない（キャンバスに比べて小さい）。デコーダを放した項目は、静止画と同じに数える。Flutter とは違う。Flutter は最初のフレームの大きさだけを数える（`packages/flutter/lib/src/painting/image_cache.dart` 401〜405 行目）。縮めないアニメーションの項目は、幅 × 高さ × 4 の 4 つ分とファイルを持つので、1 つ分だけを数えると、実際のメモリが上限の 4 倍を超えうる
  - **デコーダの持ち主と寿命:** ネイティブのデコーダは、最初のフレームをデコードするワーカーが作り、項目が持つ。作れなければ（壊れたファイル、メモリが足りない）、失敗のときの要素を出す。使うのは一度に 1 つのワーカーだけである（次のデコードは、前の画素を UI スレッドが受け取り、そのフレームが描かれてから頼む）。アップロードのバッファも項目が 1 つ持ち、同じ順で、ワーカーと UI スレッドが同時に触らない。レンダラがまだアップロードしていないバッファにも、ワーカーに書かせない。フレームの終わりにアップロードが待ったままなら（レンダラの無い木、レンダラが描かなかったフレーム）、`TextureCache` の待ちから取り下げてから、次のデコードを頼む。テクスチャは前のフレームのままで、次の画素が届けば、それをアップロードする。放すのは、繰り返しが終わったとき、どの要素も出していない項目が追い出されたか消されたとき、木を捨てたときである。ワーカーがデコードしている間に放すことになったら、ワーカーが戻ってから放す。放すときは、タイマーを止め、行 AN1 の一覧に入っていれば外す。窓が止まっている間は、鳴ったタイマーが入れた項目が一覧に残っているので、`Evict`・`Clear`・上限で放した項目が、戻った最初のフレームで進められることが無いようにする。要素が出している項目は、`Evict` や上限で索引から外れても放さない（下の「キャッシュ」）。一覧にも残り、その要素が出している間は再生を続ける。Flutter も、聞き手のいる画像は `evict` してもメモリから消えず（`image_cache.dart` 237〜238 行目）、タイマーを止めるのは聞き手がいなくなったときだけである（`image_stream.dart` 1170〜1176 行目）
  - **信頼できない入力:** キャンバスの画素のバイト数（幅 × 高さ × 4）には、静止画と同じ上限（`Array.MaxLength`）を当てる。上限を超えるか、キャンバスを確保できなければ、失敗のときの要素を出す。フレームの数に上限は要らない（持つのは次の 1 フレームだけ）。途中のフレームがデコードできなければ、デコーダを放し、失敗のときの要素に替える。静止画で、途中で切れた GIF を断るのと同じ扱いである（下の「置き場所と呼び方」）。Flutter も、次のフレームのデコードの失敗を画像の失敗として知らせ、`errorBuilder` の要素に替える（`image_stream.dart` 1109〜1120 行目、`packages/flutter/lib/src/widgets/image.dart` 1217〜1220 行目と 1376〜1378 行目）
  - **アロケーション:** 再生の間、UI スレッドのアロケーションは 0。項目は、アップロードのバッファ 1 つ、ワーカーに渡す作業 1 つ、タイマー 1 つを使い回す。Core のテスト（`ImagePlaybackTests.Playing_AllocatesNothingOnTheUiThread`）が確かめる（§2.14「テストとアロケーション」）。デコードのワーカーを始めるときにスレッドプールへ渡す作業も、1 つの `IThreadPoolWorkItem` を使い回す。デリゲートを渡す形は、アニメーションの 1 フレームごとに、UI スレッドで 32 バイトをアロケーションした（3c の実装で測った）
  - **ヘッドレス（同じ Grill の Q46）:** `HeadlessApp` の既定では、アニメーションの画像は最初のフレームを出し、タイマーを作らない（`HeadlessOptions.ImageAnimation`、既定は false、§12.2）。無限に繰り返す画像はタイマーを持ち続け、`PumpAndSettle` が静止せず、終わりの検査にも掛かるからで、点滅するキャレット（`HeadlessOptions.CaretBlink`、§4.9）と同じ扱いである。Core は、木に内部のスイッチを 1 つ持つ。既定は再生する側で、切るのはテストの土台だけである（OS の設定は後ろに無い）。Flutter にこの種のスイッチは無い。Flutter の `pumpAndSettle` は頼まれたフレームだけを見て、タイマーを見ない（`flutter_test` の `lib/src/widget_tester.dart` 692〜724 行目）ので、再生中の画像があっても静止し、終わりの検査は木を外した後に行う（`lib/src/binding.dart` 1959〜1974 行目と 2524〜2545 行目）。この設計の `PumpAndSettle` はタイマーも待つ（§12.2）ので、同じ形は取れない
- **SVG の画像:** 入れない。行 IM3（v1.x、SVG の色のグリフの行 T11 と同じ時期）に置く。Flutter と Avalonia も本体では読まない。GPUI は resvg で読む（`crates/gpui/src/svg_renderer.rs`）
- **デコーダ（S11 の spike、Issue #730、オーナーが決定）:** 形式ごとに分ける。PNG・GIF・BMP は Wuffs（Google、MIT と Apache-2.0）、JPEG は libjpeg-turbo、WebP は libwebp で読み、静的リンクする。行 T9 の自前の PNG のデコーダ（色のグリフの sbix・CBDT）も Wuffs に替え、PNG のデコーダを 1 つにまとめる（行 IM1）。BMP と ICO の入れ物は自前で読む（ICO の中身は PNG か BMP）。OS のデコーダ（WIC・ImageIO）は使わない。WIC は WebP を Store の拡張機能で読むので、6 つの形式をどの PC でも読めるとは限らず、EXIF の向きと色の変換も呼ぶ側が書く。spike は、Wuffs に統一する案を、Skia と同じ組（libpng・libjpeg-turbo・libwebp、GIF は Wuffs）と T9 のデコーダと比べた（MSVC、Wuffs は `WUFFS_CONFIG__ENABLE_MSVC_CPU_ARCH__X86_64_V3` で SIMD を有効にして）。読めるか: 6 つの形式を読んだ（読めないのは算術符号の JPEG と 12 ビットの JPEG。12 ビットは、spike で使った libjpeg-turbo の 8 ビットの API（`jpeg_read_scanlines`）でも読まなかったが、libjpeg-turbo 3 は同じ作りに 12 ビットの API（`jpeg12_read_scanlines`）を持ち、読める）。JPEG と WebP の画素は Skia の組とすべて同じ、PNG は T9 と 1 段以内。速さ（デコード 1 回の中央値）: PNG は Wuffs が libpng より 1.3〜1.6 倍速い（写真の PNG 1920 × 1080 で 17.1〜17.5 ms と 27.2〜27.7 ms）。JPEG は Wuffs が 1.25〜1.5 倍、ロッシーの WebP は 1.3 倍、ロスレスの WebP は 2 倍遅い。T9 は libpng より 2.6〜3.5 倍遅い。大きさ（何も読まない実行ファイルからの増分）: 分ける組 +871,936 バイト、Skia の組 +947,200 バイト、Wuffs だけ +372,224 バイト。大きいのは libjpeg-turbo（+524,288 バイト）。JPEG の EXIF の向き（APP1 の IFD0 のタグ 0x0112）と ICC（APP2 をつなぐ）は、デコーダの外で自前で読める（spike で 100 行ほどの C# が libjpeg-turbo と同じ値を読んだ）。Wuffs は既定で PNG のチェックサムを確かめない（PngSuite の壊れた 2 枚を読んだ。チェックサムを確かめない quirk を立てていたのは C++ の `wuffs_aux` で、C の API は既定で確かめる）。製品では確かめる（IM1 の Grill の Q4、Issue #737。libpng と T9 と同じく、壊れた PNG を黙って読まない。遅くなる分は行 IM1 の 1a で測り、5〜9 % だった、`docs/benchmarks/im1-decoders.md`）。12 ビットの JPEG は読まず、失敗のときの要素を出す（Q5。Skia の JPEG のデコーダも 8 ビットだけを読む）
- **置き場所と呼び方（IM1 の Grill の 2 ラウンド目、Issue #739）:** デコーダは新しいプロジェクト `XylemUI.Imaging` に置き（§2.9.1、Q7）、文字の経路（色のグリフの PNG、T9 の自前のデコーダを替える）と Core が参照する。3 つのライブラリは直に P/Invoke せず、`vendor` で作る小さな C の shim を 1 つ通して呼ぶ（Q8）。shim は、画像の大きさと形式を読む（`xi_info`）、BGRA の premultiplied にデコードする（`xi_decode`）、の 2 つを C# に見せる（`native/imaging/xylemui_image.c`）。行 IM1 の 3c で、`xi_info` がアニメーションかどうかも返すようにし、アニメーションのデコーダを開く・次のフレームを合成して出す・閉じる、の 3 つの口を足した（上の「アニメーション」の「アニメーションかどうか」と「デコードと合成」）。JPEG の EXIF の向き（と 2 つ目の PR の ICC）は、shim の外の C# が、最初のスキャンの前のセグメントを境界を確かめながら読む（`XylemUI.Imaging` の `Exif`。spike S11 で、同じ読み手が libjpeg-turbo と同じ値を読んだ）。範囲を返す口を shim に持たせるより、マネージドで境界を確かめる形のほうが安全なので、IM1 の 1a で決め直した（Issue #743）。ICO の入れ物と、中のビットマップ（32・24・8・4・1 ビット、AND マスク。32 ビットで AND マスクの無いものはアルファだけ）も C# が読み、中の PNG は shim に渡す。途中で切れた JPEG は、libjpeg-turbo が足りない行を補って読む（Skia も、そろわない JPEG を、そろった分まで出す）。PNG・GIF・BMP は途中で切れると断る。Wuffs の C の API は、多くが `static inline`（`wuffs_base__make_pixel_format` など）で、形式を見分けて読む `wuffs_aux` は C++ なので、P/Invoke で書けない（§0 の表「ネイティブ連携」の例外）。libjpeg-turbo と libwebp は直に呼べるが、同じ shim の口にそろえ、C# は 3 つのデコーダを 1 つの口で呼ぶ（§0 の同じ行に書いた）。shim と 3 つのライブラリは HarfBuzz と同じく、NativeAOT では静的ライブラリを、JIT では DLL を、同じ宣言から読む（§9）。libjpeg-turbo の SIMD は NASM で作るので、NASM の zip を `vendor/versions.lock` に版と SHA-256 で固定し、`vendor/build.ps1` が取って PATH に足す（Q9）。開発の機械にも CI にも何も入れない
- **EXIF の向きと色:** EXIF の向きを当てる（Flutter の `image_generator.cc` 155〜188 行目、GPUI の `platform.rs` 3243〜3247 行目）。埋め込みの ICC は sRGB に直す（Flutter の Impeller、`image_decoder_impeller.cc` 119〜154 行目）。変換には Skia の skcms（BSD-3）を使う。Avalonia は向きも色も当てない。GPUI は色を直さない。アニメーションの WebP も、すべてのフレームを sRGB に直す（上の「アニメーション」の「色」）
  - **比べたもの（IM1 の Grill の 5 ラウンド目、Issue #759）:** Flutter 3.47.8 と、Flutter が固定する Skia の commit `8df24be`（2026-07-08、Flutter の `DEPS` 19 行目）。Avalonia 12.1.4 は、デコードで色空間を渡さない（`src/Skia/Avalonia.Skia/ImmutableBitmap.cs` 28 行目の `SKBitmap.Decode`）。GPUI（zed v1.25.3）の `image` クレートは、ICC を読まずに sRGB とみなす（`crates/gpui/src/platform.rs` 3230〜3255 行目）
  - **どこで直すか・アルファの順（同じ Grill の Q23）:** ICC のバイト列は C# が形式ごとに読む（JPEG は APP2 をつなぎ、PNG は iCCP を `ZLibStream` で展開し、WebP は RIFF の ICCP の chunk）。1a で決めたとおり、境界はマネージドで確かめる。変換の要る画像だけ、shim を premultiply しない出力でデコードさせ、shim が skcms で sRGB に直してから premultiply する（`skcms_Transform` の Unpremul から PremulAsEncoded へ）。Skia も、変換は premultiply していない値で行い、最後に premultiply する（`src/codec/SkCodec.cpp` 884〜889 行目）。premultiply した 8 ビットの値を変換し直す形は、アルファの小さい画素で精度が落ちるので取らない。色の情報が無いか、sRGB とみなせる画像は、今のまま premultiply した出力でデコードし、変換しない
  - **iCCP の無い PNG（同じ Grill の Q24）:** iCCP は sRGB の chunk より先に見る。PNG の仕様は両方あるときの順を決めていないが、Skia は「ICC の方が具体的で、sRGB の chunk は色を扱わないデコーダのための予備」としている（`SkPngCodec.cpp` の read_color_profile のコメント、PR #760 のレビュー）。iCCP が無ければ、sRGB の chunk があれば sRGB。無ければ cHRM（原色）と gAMA（ガンマ）から色の情報を作る。gAMA が無ければ sRGB の曲線、cHRM が無ければ sRGB の原色にする。Skia と同じ（`src/codec/SkPngCodec.cpp` 330〜378 行目。Skia のコメントによると、Blink はこの場合に色の情報を作らない）
  - **CMYK の JPEG（同じ Grill の Q25）:** CMYK の ICC があれば skcms で直す。skcms は、Photoshop の反転した CMYK を前提にする（`modules/skcms/skcms.cc` 2882〜2888 行目、「これまで見たのはこれだけ」）。無ければ、今の扱い（反転した Adobe の CMYK を素直に計算する）のまま。Skia と同じ
  - **読めない ICC・種類の合わない ICC（同じ Grill の Q26）:** skcms が解析できない ICC と、画像と種類の合わない ICC は無視して sRGB とする。種類の合わない ICC は Skia の規則と同じで、JPEG は CMYK の画像に CMYK でない ICC・グレーの画像にグレーでも RGB でもない ICC・それ以外の画像に RGB でない ICC（`src/codec/SkJpegCodec.cpp` 151〜179 行目）、PNG は CMYK の ICC とカラーの画像のグレーの ICC（`src/codec/SkPngCodecBase.cpp` 71〜89 行目）、WebP は RGB でない ICC（`src/codec/SkWebpCodec.cpp` 275〜287 行目）。GIF と BMP は色の情報を読まない（Skia も読まない）。ICO の中の PNG は PNG の規則に従う
  - **出力（同じ Grill の Q27）:** 8 ビットの sRGB にし、範囲の外の色は端に抑える。Flutter の Impeller も目標の色空間は常に sRGB で（`engine/src/flutter/lib/ui/painting/image_decoder_impeller.cc` 137・147・152 行目）、広い色域の出力（F16 など）を使うのは、GPU が広い範囲の形式を扱えて画像の色域が sRGB より広いときだけである。D3D11 のスワップチェーンは 8 ビットの BGRA なので、広い色域は扱わない
  - **sRGB とみなせる色の情報（同じ Grill の Q29）:** 色の情報が sRGB と近ければ（`skcms_ApproximatelyEqualProfiles`）、変換しない。Skia と同じ（`src/codec/SkCodec.cpp` 849〜858 行目）。sRGB の ICC を埋め込んだ写真の変換の費用がなくなる
  - **skcms の取り込み（同じ Grill の Q28）:** Flutter 3.47.8 が固定する Skia の commit `8df24be` の `modules/skcms` から、`skcms.cc`・`skcms.h`・`src` の 7 つのファイル（ヘッダ、`Transform_inl.h`、Baseline・Hsw・Skx の 3 つの変換）と Skia の `LICENSE`（BSD-3）を、`raw.githubusercontent.com/google/skia/<commit>/...` からファイルごとに取り、`vendor/versions.lock` に SHA-256 を書く（Wuffs と同じ形）。skcms は C++ なので、shim のライブラリに C++ として入れる。Hsw は `/arch:AVX2`、Skx は `/arch:AVX512` で作り、skcms が実行時に CPU を見て選ぶ。skcms は SIMD を Clang と GCC のベクタ拡張で書き、MSVC では SIMD を持たない portable の道になる（`src/skcms_internals.h` 103〜122 行目）ので、skcms だけを LLVM の clang-cl で作る（IM1 の Grill の Q31、オーナーが決定）。LLVM の Windows 向けの配布（23.1.3、xz）を版と SHA-256 で固定し、`vendor/build.ps1` が clang-cl とその組み込みのヘッダだけを取り出す。NASM と同じく配らず、開発の機械にも CI にも何も入れない。Skia も Windows では clang で作る。1,220 万画素を Display P3 から sRGB に直す変換は、clang-cl で 1 画素 6.3〜6.6 ns、MSVC で 39.5〜41.4 ns だった。skcms には版のタグが無く、`skia.googlesource.com/skcms` の archive は同じバイト列になる保証が無く、GitHub の `google/skcms` は 2025-10 で止まっていて Skia の使う commit（`6010f358`）が無いので、使わない
  - **受け入れ（同じ Grill の Q30）:** LittleCMS の変換は relative colorimetric の intent に固定する（skcms はこの intent だけを持つ。PR #760 のレビュー）。色を確かめる画像は Pillow で作る（Display P3・Adobe RGB・CMYK の ICC を埋め込んだ JPEG・PNG・WebP と、gAMA と cHRM だけの PNG）。正しい値は Pillow の `ImageCms`（LittleCMS）で sRGB に変換した画素とし、各チャンネル 2 以内（skcms と LittleCMS は計算の精度が違うので、ぴったりにはならない）。変換の費用を 100 万画素あたりで測る
- **読み込み元:** ファイルのパス、バイト列、アセンブリに埋め込んだリソースの 3 つ。ネットワークからは読まない。アプリが取ってきたバイト列を渡す（Avalonia も本体に持たない）
- **デコードの大きさ:** アプリが目標の幅か高さを指定できる。指定が無ければ元の大きさでデコードする（Flutter の `cacheWidth`・`ResizeImage`、`image_provider.dart` 1227〜1263 行目。Avalonia の `Bitmap.DecodeToWidth`）。デコードはワーカーのスレッドで行い、結果は UI スレッドへ渡す（下の「デコードのスレッド」）。アニメーションの画像にも、同じ目標の大きさと下の上限を当てる（上の「アニメーション」の「デコードの大きさ」）
  - **単位（IM1 の Grill の 4 ラウンド目の Q16、Issue #753）:** 目標の幅と高さは、デコードした画像の画素の数で指定する。窓の表示の倍率は掛けない。大きさを指定しない箱は、その画素の数を論理ピクセルにする（上の Q12）。Flutter の `cacheWidth` も画素で、表示の倍率では割らない。倍率で物理と論理を換えるなら、呼ぶ側が `devicePixelRatio` で換える（3.47.8 の `packages/flutter/lib/src/painting/image_provider.dart` 1254〜1255 行目の See also。同じ所の例、1247 行目は、画面の幅の半分を倍率を掛けずに渡す）。Avalonia の `DecodeToWidth` も画素で、DPI は 96 に固定する（12.1.4 の `src/Skia/Avalonia.Skia/ImmutableBitmap.cs` 116〜119 行目）。論理ピクセルで指定させて倍率を掛ける形は、倍率の違うモニタへ窓を移すとデコードし直すことになり、比べた 3 つのどれも取らない
  - **片方だけ・拡大（同じ Grill の Q17）:** 幅か高さの片方だけを指定したら、縦横の比で他方を決める（Flutter の `painting.dart` 9115〜9119 行目）。両方を指定したら、その大きさにする。元の画像より大きい値は、辺ごとに元の大きさに抑え、拡大しない。Flutter の既定（`ResizeImagePolicy.exact`、`allowUpscaling = false`、`image_provider.dart` 1270〜1271 行目と 1368〜1378 行目）と同じである。Avalonia は抑えず、拡大もする（`ImmutableBitmap.cs` 99〜105 行目）
  - **縮め方（同じ Grill の Q18）:** ワーカーのスレッドの CPU で、2 段で縮める。JPEG は、libjpeg-turbo の DCT の段階（1/8〜7/8）のうち、目標以上で最も小さい大きさにデコードする（shim に倍率の引数を足す）。そこから目標の大きさまで、面積の平均（box）で縮める。Flutter も Avalonia も 1 段目は同じ（Skia の `SkCodec::getScaledDimensions`、Flutter の `engine/src/flutter/lib/ui/painting/image_decoder_impeller.cc` 383〜387 行目、Avalonia の `ImmutableBitmap.cs` 75〜79 行目）。2 段目は、Flutter は普通は GPU で縮め、テクスチャの上限を超える画像などは CPU の mipmap なしの bilinear で縮める（同じファイル 421〜425 行目と 244〜246 行目）。Avalonia は linear と mipmap で縮める（`src/Skia/Avalonia.Skia/SkiaSharpExtensions.cs` 25〜28 行目）。GPU で縮める形は元の大きさでアップロードすることになり、1b-1 の計測では一辺 4,096 画素の 1 枚で 8.3 ms かかる。bilinear だけでは大きく縮めたときに模様が出るので、面積の平均にする
  - **テクスチャの上限（同じ Grill の Q19）:** デコードした画像が一辺 8,192 画素（`TextureCache.MaxSide`）を超えたら、縦横の比を保って長い辺を 8,192 画素に縮める（上の縮め方で）。目標の大きさを決めた後に当てるので、目標が 8,192 画素を超えて指定されたときも同じに縮める。Flutter もテクスチャの上限へ縮めるが、辺ごとに抑えるので比が崩れることがある（`image_decoder_impeller.cc` 349〜353 行目）。GPUI はアトラスに入らず描かない（zed v1.25.3 の `crates/gpui/src/elements/img.rs` 495〜504 行目は `log_err` だけ）
- **キャッシュ:** デコードした画像を、窓ごとのキャッシュに持つ。同じ読み込み元を同じ目標の大きさで出す要素は、1 回のデコードと 1 つの `ImageHandle` を分け合う。枚数とバイト数の上限を超えたら、最近使っていないものから外す。出ている画像は、外されても、出ている間は放さない。形は Flutter の `ImageCache` と同じで、違うのは、窓ごとに持つこと、`Clear` の範囲、アニメーションの数え方（上の「数えるバイト数」）である。行 IM1 の 3a で実装した（Issue #769）
  - **比べたもの（IM1 の Grill の 6〜8 ラウンド目、Issue #765）:** Flutter 3.47.8 の `ImageCache`（`packages/flutter/lib/src/painting/image_cache.dart`）と、GPUI（zed v1.25.3）の `RetainAllImageCache`（`crates/gpui/src/elements/image_cache.rs`）。GPUI のキャッシュには上限が無く、アプリが `clear` か `remove` を呼ぶまで画像を持ち続ける（同じファイル 251〜282 行目）。Avalonia 12.1.4 は画像のキャッシュを持たない
  - **範囲と鍵（同じ Grill の Q32）:** キャッシュは木が持ち、窓ごとに 1 つである。`ImageHandle` とテクスチャが、その窓の `TextureCache` とレンダラのものだからである（下の「持ち主と寿命」）。Flutter のキャッシュはプロセスに 1 つで（`packages/flutter/lib/src/painting/binding.dart` 28 行目）、ここが違う。同じ画像を 2 つの窓で出すと、窓ごとにデコードして持つ。鍵は、読み込み元と、アプリが指定した目標の幅と高さの組である（Flutter の `ResizeImageKey`、`packages/flutter/lib/src/painting/image_provider.dart` 800〜831 行目）。読み込み元の等しさは `ImageSource` の等しさで、同じパスの文字列、同じアセンブリと名前、同じメモリの範囲（配列・位置・長さ。中身は比べない）のどれかである。指定の無い辺は、無いこととして鍵に入る。元の画像より大きい目標は、元の大きさに抑えるので同じ画素になるが、鍵は別のままにする（元の大きさは、デコードするまで分からない）
  - **項目と 3 つの組（同じ Grill の Q32 と Q40）:** 索引は、鍵から項目を引く。項目は、`ImageHandle`、出している要素の数、数えるバイト数を持つ。項目は、次の 3 つの組のうち 1 つ以上に入っている。Flutter の `_pendingImages`・`_cache`・`_liveImages` と同じ分け方である（`image_cache.dart` 87・88・94 行目）
    - デコード中: デコードを頼んで、結果を待っている
    - 数える組: 上限の勘定に入っていて、最近使った順に並ぶ
    - 出ている: 出している要素が 1 つ以上ある
  - **規則（同じ Grill の Q32・Q33・Q40）:** キャッシュを触るのは UI スレッドだけである（デコードの結果は UI スレッドに届く、下の「デコードのスレッド」）
    - 要素が鍵を求める: 項目があれば、要素の数を 1 つ足し、数える組の中なら、いちばん新しい側へ移す。数える組の外の項目（出ているので生きている）は、下の「デコードが済む」と同じ検査を通して、数える組へ戻す（Flutter の `putIfAbsent`、`image_cache.dart` 342〜360 行目）。デコード中の項目なら、そのデコードを分け合い、もう 1 回は頼まない（同じファイル 330〜337 行目）。項目が無ければ、作ってデコードを頼む
    - デコードが済む: 項目のバイト数が `MaximumBytes` 以下で、`MaximumCount` が 0 でなければ、数える組に入れる。それから、枚数かバイト数が上限を超えている間、数える組のいちばん古い項目を、出ているかどうかを見ずに組から外す（Flutter の `_touch` と `_checkCacheSize`、同じファイル 285〜293 行目と 490〜515 行目）。`MaximumBytes` より大きい画像は、数える組に入れず、ほかの画像も追い出さない。表示はする（同じファイル 318〜319 行目）
    - 数える組から外れた項目: 出している要素が無ければ、その場で `TextureCache.Release` し、索引から消す。要素があれば、出ている間は生きていて、索引からも引ける（Flutter の `_liveImages`、同じファイル 94 行目と 295〜304 行目）
    - 要素が外れる（Scope が捨てられた、読み込み元が変わった）: 要素の数を 1 つ引く。0 になった項目は、数える組の中なら残り、次に同じ鍵を求めた要素がデコードせずに使う。組の外なら放す
    - 出ている画像も数える（Q40）: 出ている画像は、上限の一部を使う。出ていない画像だけを数える形は、生きている画像の合計が「出ている分 + 上限」まで増えるので取らない
    - デコードの失敗: 失敗した項目は残さない。待っていた要素は失敗のときの要素を出し、後から同じ鍵を求めた要素はデコードをやり直す（Flutter も、失敗した鍵をキャッシュから外す、`image_provider.dart` 1431〜1441 行目）
    - 待つ要素がいなくなったデコード: 始まる前なら飛ばし、項目を消す（1b-2 のまま、下の「1b-2 の実装」）。走っているデコードは、済んだら、出ていない項目として上の検査を通す。済んだ画素を捨てると、同じ鍵が次に来たときにもう一度デコードするからである。Flutter も、聞き手のいなくなった読み込みを、済んだらキャッシュに入れる（キャッシュ自身が読み込みの聞き手になる、`image_cache.dart` 401〜416 行目）
  - **上限（同じ Grill の Q33）:** 枚数とバイト数で数える。静止画のバイト数は、幅 × 高さ × 4 である（Flutter の `ImageInfo.sizeBytes`、`packages/flutter/lib/src/painting/image_stream.dart` 115 行目）。既定は 1,000 枚と 100 MiB（104,857,600 バイト）で、Flutter の既定と同じである（`image_cache.dart` 18〜19 行目）。100 MiB は、一辺 512 画素の画像（512 × 512 × 4 = 1 MiB）の 100 枚分に当たる。3a で、§11 の 100 枚の画像の場面を作り、この既定のまま、スクロールの定常状態のアロケーションが 0 であることを確かめる。上限はアプリが変えられる（下の API）
  - **数えないもの:** 数えるのはデコードした画素で、GPU の上の mipmap は数えない。mipmap は 1/4 + 1/16 + … = 1/3 を足すので、テクスチャは数えたバイト数の 4/3 倍になり、100 MiB の上限は GPU の上で約 133 MiB（100 × 4/3）に当たる。CPU の画素はアップロードが済んだら捨てる（下の「持ち主と寿命」）ので、アップロードの後は二重に持たない。`FromBytes` のバイト列はアプリのメモリなので数えない
  - **上界（3a のテストで確かめる）:** 上の検査の後、数える組は 2 つの上限の中にある（枚数 ≦ `MaximumCount`、バイト数の合計 ≦ `MaximumBytes`）。窓が生かしている画像は、数える組と、組の外で出ている画像の合計である。キャッシュは窓ごとなので、N 個の窓は、数える組を合わせて上限の N 倍まで持つ
  - **API（同じ Grill の Q39）:** Core の `public static class ImageCache`（名前空間は `XylemUI`）に、`static int MaximumCount { get; set; }`、`static long MaximumBytes { get; set; }`、`static void Evict(ImageSource source)`、`static void Clear()` を置く。`AppFonts`（§4.5）と同じく、UI スレッドからだけ呼ぶ。入口で `UiThread.VerifyAccess` を呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。キャッシュは窓ごとのままで、この API は、その UI スレッドの開いている窓すべてのキャッシュに効く。上限の値は UI スレッドごとに 1 組で、後から開く窓も同じ値を使う
    - `MaximumCount`（既定 1,000）と `MaximumBytes`（既定 104,857,600）: 下げると、その場で、開いている窓それぞれの数える組を、古いものから外す。0 にすると、出ていない画像を残さない。負の値は `ArgumentOutOfRangeException` を投げる（Flutter の `maximumSize` と `maximumSizeBytes`、`image_cache.dart` 109〜123 行目と 147〜161 行目。Flutter は負の値を assert で断る）
    - `Evict(source)`: その読み込み元の項目を、目標の大きさに関わらず、索引から外す。出ていない項目は、その場で放す。出している要素は今の画像を出し続け、最後の要素が外れたら放す。後から同じ読み込み元で作った要素は、デコードし直す。鍵がパスなので、この口が無いと、ディスクの上で書き換えたファイルを読み直せない（Flutter の `ImageCache.evict`、同じファイル 244〜270 行目と、`ImageProvider.evict`、`image_provider.dart` 615〜622 行目。GPUI の `App::remove_asset`、`crates/gpui/src/app.rs` 3010〜3013 行目と、`RetainAllImageCache::remove`、`image_cache.rs` 275〜282 行目）。デコード中の項目も外す。待っている要素は結果を受け取って出すが、結果は索引に入らず、後から同じ読み込み元を求めた要素は新しくデコードする（Flutter の `evict` も、デコード中の項目を外す）。`source` が null なら `ArgumentNullException` を投げる
    - `Clear()`: すべての項目を索引から外す。出ている画像も外し、出している要素は今の画像を出し続ける。すべての読み込み元に `Evict` を当てたのと同じである（GPUI の `RetainAllImageCache::clear`、`image_cache.rs` 266〜272 行目）。Flutter とは違う。Flutter の `clear` は、出ている画像を索引に残し（`image_cache.dart` 180 行目のコメント）、それを外す `clearLiveImages` を別に持つ（481〜486 行目）。口を 1 つにするのは、`Clear` の後に作った要素が、`Evict` の後と同じく、必ず読み直すようにするためである
  - **木を捨てたとき:** 木は、キャッシュのすべての項目を放す。デコード中のものは、結果が届いたら捨てる
  - **アロケーション:** 索引は、構造体の鍵の辞書である。最近使った順は、項目の中の前後の参照でつなぐ。鍵を引く・順を移す・組から外す、はアロケーションしない。項目を作るのは、デコードを頼むときだけである
- **表示:** 読み込み中と失敗のときに、それぞれ代わりの要素を渡せる（GPUI の `with_loading`・`with_fallback`、`crates/gpui/src/elements/img.rs` 166〜173 行目。Flutter の `loadingBuilder`・`errorBuilder`）。枠への合わせ方は `Fill`・`Contain`・`Cover`・`ScaleDown`・`None` の 5 つで、既定は `Contain`（GPUI の `ObjectFit`、`crates/gpui/src/style.rs` 29 行目）。`Cover` と `None` で切り取った範囲を縮めて描くと、範囲の端の画素に、範囲の外の画素が少し混ざる。trilinear は小さい mipmap を読み、mipmap の画素は範囲の外の画素との平均だからである（IM1 の Grill の Q21、PR #750 のレビュー）
- **API（IM1 の Grill の Q1、Issue #737）:** 要素は `Elements.Image(ImageSource source, ImageOptions? options = null)`。読み込み元は `ImageSource.FromFile(string path)`・`ImageSource.FromBytes(ReadOnlyMemory<byte> data)`・`ImageSource.FromResource(Assembly assembly, string name)` の 3 つ（上の「読み込み元」）。`ImageOptions` は、`Fit`（型は `ImageFit`、既定 `Contain`）、デコードの目標の幅と高さ（`DecodeWidth`・`DecodeHeight`、上の「デコードの大きさ」）、読み込み中と失敗のときの要素（`Loading`・`Error`、`Func<Element>`、上の「表示」）、`Label` を持つ。Flutter の `Image` の引数（既定のコンストラクタの `image`・`fit`・`loadingBuilder`・`errorBuilder`・`semanticLabel`、3.47.8 の `packages/flutter/lib/src/widgets/image.dart` 358〜372 行目。`cacheWidth`・`cacheHeight` は `Image.network`・`Image.file`・`Image.memory` などの名前付きのコンストラクタの引数、402 行目から）を 1 つの値にまとめた形である。読み込み元はバイト列までで、ストリームは受けない（アプリは読んでからバイト列で渡す。#738 のレビュー）。読み込み元を後から変える `Elements.Image(Func<ImageSource> source, ImageOptions? options = null)` も置く（`Text(Func<string>)` と同じ形、IM1 の Grill の Q20、Issue #753）。読み込み元が変わったら、古い画像はすぐに手放し、新しい画像が来るまで読み込み中の要素を出す。手放すとは、3a からは、キャッシュの項目から要素の数を 1 つ引くことで、`Release` はキャッシュが行う（上の「キャッシュ」の規則）。新しい読み込み元の項目がキャッシュにあれば、読み込み中の要素を挟まずに、その画像を出す。値の等しい読み込み元に変わったときは何もしない（Flutter も、新しい読み込みの鍵が今のものと等しければ何もしない、`image.dart` 1277〜1279 行目の `_updateSourceStream`）。Flutter の既定（`gaplessPlayback = false`、`packages/flutter/lib/src/widgets/image.dart` 1285〜1289 行目）と同じで、GPUI も新しい読み込み元を読む間は古い画像を出さない。古い画像を出し続ける欄（Flutter の `gaplessPlayback`）は、要る場面が出たら足す。キャッシュの上限と、読み込み元を外す口は、`ImageCache` に置く（上の「キャッシュ」の API）
- **読み上げ（同じ Grill の Q2）:** `Label` があれば画像の役（`SemanticsRole.Image`）でその名前を出し、無ければ `AccessibilityInfo.Excluded` を付けて飾りにする（アイコンと同じ、下の「アイコン」の API）。Flutter の `Image` は、`excludeFromSemantics` でなければ、`semanticLabel` が無くても名前の空の画像の節を出す（`image.dart` 1425〜1429 行目）。UIA では名前の無い画像の節は「イメージ」とだけ読まれ、何の画像か伝わらないので、取らない。HTML の `alt=""` も飾りの扱いである
- **デコードのスレッド（同じ Grill の Q3）:** デコードは .NET のスレッドプールで流し、同時に流すデコードを `max(1, Environment.ProcessorCount / 2)` までにする。待つデコードは頼まれた順に並ぶ。大きな写真を何枚も同時に開いて、デコードの途中のメモリが一度に膨らむのを避ける。Flutter は IO のスレッドと並列のワーカーでデコードする。結果（画素・大きさ・成否のただの値）は、要素を作ったときに UI スレッドで取った `SynchronizationContext` に `Post` し、UI スレッドで 1 件ずつ batch に包まれて動く（Tooltip や TextField の時計と同じ道）。フレームワークの中の知らせは、アプリの受け手と取り合わない内部の作業として流す、という §2.12 の D3 の決定に合わせた（IM1 の Grill の Q22、Issue #755）。Avalonia の `Dispatcher.Post(Action)` も GPUI の `ForegroundExecutor::spawn` も、作業の結果をそのまま UI スレッドの作業として流す。`ImageHandle` は、UI スレッドで `TextureCache.Add` するときに作る（`TextureCache` は UI スレッドのもの）。`SynchronizationContext` の無いところ（ループを回さない木）で作った要素は、その場でデコードする
- **2 つ目の PR の実装（Issue #761、`docs/benchmarks/im1-color.md`）:** C# の `ColorReader` が、JPEG の APP2 の ICC の chunk（番号の順につなぎ、数が合わない・番号が重なる・欠けるものは捨てる。Skia の `SkJpegMetadataDecoderImpl.cpp` と同じ）、PNG の iCCP（`ZLibStream` で 4 MB まで展開）・sRGB・gAMA・cHRM、WebP の ICCP を読み、skcms が先読みする 4 バイトの余白を付けて shim の `xi_decode` に渡す。shim は skcms で解析し、画像と種類の合わないもの・sRGB に近いものを捨て、premultiply しない出力（JPEG は不透明、CMYK の ICC の CMYK の JPEG は CMYK のまま）でデコードしてから、同じバッファの上で 8 ビットの sRGB に直す（入力と出力の画素が同じ大きさなら、skcms は同じバッファの上で変換できる、`skcms.cc` 2780 行目）。グレーの JPEG は、PR #760 のレビューが挙げた 1 チャンネルの形でなく、BGRA に広げてから変換する。skcms はグレーの ICC を、3 つのチャンネルに同じ曲線と、白の点の対角の行列にする（`skcms.cc` 1474〜1488 行目）ので、同じ値になる。色を直すのは画像の要素の道（`TryDecodeTo`）だけで、色のグリフ（sbix・CBDT）の PNG は直さない。skcms は、lut16 の表の中の CIELAB を ICC v4 の符号化で読み（`Transform_inl.h` 1139〜1143 行目の lab_to_xyz）、v2 の古い符号化で読む LittleCMS と、テストの CMYK の ICC で各チャンネル最大 8 違った。Skia の読み方なので合わせ、テストの ICC は両方が同じに読む v4 の lutAtoBType にした
- **大きさ（IM1 の Grill の 3 ラウンド目の Q12、Issue #745）:** 大きさを指定しない `Image` の箱は、デコードした画像の画素の数を、そのまま論理ピクセルの大きさにする（Flutter の `Image` は `scale` 1.0 の画像をこの大きさで置く。HTML の `<img>` と Avalonia の `Image` も同じ）。幅か高さの片方だけを指定したら、縦横の比で他方を決める。読み込み中と失敗のときは、代わりの要素の大きさにし、代わりの要素が無ければ 0 にする。デコードが済むと、箱の大きさが変わって layout が走る
- **持ち主と寿命（同じ Grill の Q13）:** `ImageHandle` は、UI スレッドの表 `TextureCache` の世代付きハンドルである（§2.5 の arena と同じ形）。表は、デコードした CPU の画素と、レンダラが作ったテクスチャを持つ。CPU の画素は、アップロードが済んだら捨てる。要素の Scope が捨てられたら論理参照を外し、テクスチャは §5.0.2 の状態機械で解放する（D3D11 は明示の同期が要らない）。行 IM1 の 3a から、要素は `TextureCache` を直に触らない。木が持つキャッシュ（上の「キャッシュ」）が、鍵から `ImageHandle` への索引と要素の数を持ち、`Add` と `Release` を呼ぶ。要素は、キャッシュに鍵を求め、Scope が捨てられたら、項目から要素の数を 1 つ引く。アニメーションの項目のアップロードのバッファは、アップロードの後も捨てず、次のフレームに使い回す（上の「アニメーション」の「デコーダの持ち主と寿命」）。そのために 3c で、`TextureCache` に、今ある枠の画素を書き換える口（`Rewrite`）と、待っているアップロードを取り下げる口（`Withdraw`）を足した。再生を終えた項目は、使い回していたバッファを放す（`DropPixels`）
- **レンダラへの渡し方（同じ Grill の Q14）:** `IRenderTarget.Draw` に、グリフのアトラスと同じく `TextureCache` を渡す。レンダラは、まだアップロードしていない画像を、そのフレームの描画の前にアップロードする（D3D11 は、`D3D11_USAGE_DEFAULT`、シェーダリソースとレンダーターゲットのバインド、`D3D11_RESOURCE_MISC_GENERATE_MIPS`、`MipLevels` 0 で作ったテクスチャに書き、`GenerateMips` で mipmap を作る）。描画の命令 `Image` は、描く四角、`ImageHandle`、元の画像の描く範囲（`Fit` の `Cover` と `None` で切り取る範囲）を持つ。画素のシェーダは mipmap の線形の補間で読み、切り抜き・変換・不透明度は今の描画と同じに当てる
- **テクスチャ:** 画像ごとに 1 枚のテクスチャを作り、アップロードで mipmap も作る。縮めて描くときは mipmap を使った線形の補間にする（Flutter の既定の品質）。アトラスには入れない（GPUI はアトラスに入れるが、自動では追い出さない）。テクスチャの解放は §5.0.2 の状態機械を通す。アニメーションの画像は、フレームごとに同じテクスチャへ画素を書き（`UpdateSubresource`）、mipmap を作り直す（`GenerateMips`）。`ImageHandle` は変わらないので、表示リストは変わらず、描き直すだけである（IM1 の Grill の Q36、Issue #765）。フレームごとに新しいテクスチャを作る形は、フレームのたびにテクスチャの確保と解放が走るので取らない。費用の目安は、1b-1 で測った新しい画像 1 枚のアップロード（テクスチャを作ってから GPU が終わるまで）で、一辺 256 画素で 0.06 ms、1,024 画素で 0.36 ms、2,048 画素で 1.90 ms である（`docs/benchmarks/im1-draw.md`）。大きさに比例するので、アニメーションの画像にも目標の大きさを当てる（上の「アニメーション」の「デコードの大きさ」）。同じテクスチャへ書くフレームごとの費用は、3c で測った（`docs/benchmarks/im1-animation.md`）。描画の呼び出しの始まりから GPU が終わるまでの時間は、新しいテクスチャへのアップロードとほぼ同じで、一辺 256 画素で 0.16〜0.18 ms、1,024 画素で 0.45〜0.47 ms、2,048 画素で 1.55〜1.57 ms である
- **1b-1 の実装（Issue #749、`docs/benchmarks/im1-draw.md`）:** `TextureCache` は、アップロードを待つ枠と、`Release` された枠の 2 つの待ち行列を持つ。どちらも 1 つの枠を 1 回だけ持つので、レンダラが無い間も枠の数より長くならない。レンダラは描画の前に、`Release` された枠のテクスチャを放し（枠が次の画像を持っていれば、その世代のテクスチャは残す）、それから待っている画像をアップロードする。`Release` の後のハンドルを描くのは、表示リストを書く側の誤りで、不変条件の違反にする。描画の命令の元の範囲が画像の大きさの外に出るのも、1b-2 から不変条件の違反にする（`Fit` の計算の誤りを、端の伸びた絵でなく失敗として見せる。IM1 の Grill の Q21）。表示リストは画像の大きさを知らないので、検査はレンダラが行う。画像の一辺は 8,192 画素まで（D3D11 のレンダラが動く最も低い機能レベル 10.0 のテクスチャの上限）。画像ごとにテクスチャを結ぶので、描画の命令は画像ごとに分かれる（同じ画像が続けば 1 回）。1,000 個の四角を 100 枚の画像で描く場面で、Draw の段は 33.7 µs、GPU は 36.9 µs 延びた。画像の画素のシェーダは、起動の時間を延ばさないよう、変換の中の命令のシェーダと同じくスレッドで作る。アップロードは、一辺 1,024 画素の 1 枚で 0.36 ms、4,096 画素の 1 枚で 8.3 ms（GPU が終わるまで）
- **1b-2 の実装（Issue #755、`docs/benchmarks/im1-element.md`）:** 要素のノードは、アプリが持ってスタイルを当てるノードのまま変えない。読み込み中と失敗のときは、代わりの要素をそのノードの子にし（子の大きさが箱の大きさになる）、画像が来たら子を外して葉にする。葉の中身の大きさは、測る関数が画像の画素の数を返す。画像の縦横の比は、アプリが比を指定していなければ、箱のスタイルの `AspectRatio` に入れる（CSS の `aspect-ratio` と同じく、片方の辺だけ指定された箱が他方を比で決める）。画像は、箱から枠線とパディングを除いた内側に、`Fit` で描く。CSS の `object-fit` と同じく中央に置き、切り取る合わせ方は、箱の内側にかかる部分だけを描くので、切り抜きは要らない。描く元の範囲は、画像の範囲に収める。範囲は箱の座標から求めて倍率で割るので、0 から遠い座標の float の丸めが 1 / 倍率 倍になり、箱よりずっと大きな画像では画像の外に 0.1 画素ほど出て、レンダラの不変条件（Q21）に当たった（PR #756 のレビュー）。デコードは、待つ列（`ConcurrentQueue`）と、走っている数の数えで上限を守り、スレッドプールで流す。手放したデコード（読み込み元が変わった、要素が捨てられた）は、始まる前なら飛ばし、終わっていたら結果を捨てる。JPEG の DCT の段階は shim の `xi_decode` に引数を足して渡す。面積の平均の縮め方は、元の画素が出力の画素 2 つまでにしか掛からないことを使い、元の行と画素を 1 回ずつ読む。4,032 × 3,024 の JPEG を幅 1,024 にするデコードは 42.5 ms（元の大きさでは 46.7 ms）、幅 400 では 25.8 ms
- **3a の実装（Issue #769、`docs/benchmarks/im1-cache.md`）:** キャッシュは、木（`UiTree`）が 1 つ持つ `WindowImageCache` である。要素は鍵を求め（`Acquire`）、Scope が捨てられたときと読み込み元が変わったときに項目から外れる（`Leave`）。項目は、数える組の前後の参照のほかに、デコードを待つ要素の並びを持つ（要素の中の、次の要素への参照でつなぐ）。`ImageCache` は、UI スレッドごとに、上限の 1 組と、そのスレッドで作った木のキャッシュへの弱い参照の並びを持ち、上限の変更・`Evict`・`Clear` をそれぞれのキャッシュに当てる。弱い参照なので、閉じた窓のキャッシュを生かし続けない。「木を捨てたとき」は、ホストが窓の根の Scope を捨てるところ（デスクトップとヘッドレスのアプリが使う窓の核 `WindowCore`、§6.0。行 PL1 の前は `DesktopWindow` と `HeadlessApp`）で、キャッシュの `ReleaseAll` を呼ぶ。Scope を捨てて要素が外れても、数える組の画像は残るからである。2 回呼んでも結果は同じで、その後に鍵を求められたら新しくデコードする。待つ要素がいなくなってから済んだデコードは、数える組に入らないなら、`TextureCache.Add` をせずに画素を捨てる（入れても、その場で `Release` することになる）。キャッシュにある画像を出すときは、読み込み中の要素を出す関数を通らない。その関数は入口でクロージャを確保するので、子を外す処理だけを別の関数にした。キャッシュは、計測のために 4 つの数を持つ: デコードを頼んだ回数、求められた鍵が索引にあった回数、上限が数える組から外した項目の数、済んだ画像が数える組に入らなかった回数。§11.3 の 100 枚の画像の場面は 2 つ作った。ゲートのテスト（16 × 16 の画像 100 個を、200 × 150 のスクロールする箱に）と、NativeAOT の場面 `image-scroll`（512 × 512 にデコードした 100 枚で、既定のバイト数の上限と同じ 104,857,600 バイト。32 × 32 に描く）である。どちらも既定の上限のまま、スクロールの定常状態のアロケーションは 0 だった。`image-scroll` のフレームの CPU は p50 で 7.4〜8.0 µs（同じ格子の箱 100 個は 4.4〜4.7 µs）。1b-2 の場面 `image-tree` は、main が 6.9 µs、この実装が 7.0 µs の回が多く、時計の 1 目盛り（0.1 µs）の差である。要素を main の形に戻したビルドも 7.0 µs が多く、フレームの経路の命令は main と同じで、違うのはフィールドの位置（変位が 8 増えた）と機械語の置き場所だった。実行ファイルは 33,280 バイト増えた
- **アイコン:** Fluent UI System Icons（MIT）のフォントの字形として描く（Flutter の `Icon` は字形を `RichText` で描く、`packages/flutter/lib/src/widgets/icon.dart` 328〜332 行目）。文字の経路（シェーピング、グリフアトラス、文字の色の継承）で描き、新しい依存は要らない。アイコンのフォントは、§4.5 の「アプリのフォント」の口で登録する。それまでの文字の経路は OS のフォントしか探さなかったので、IC1 の Grill の Q6（Issue #708）でこの口を足した。GPUI は SVG をアルファのマスクにし、Avalonia は図形のパスで描く。フォントは、microsoft/fluentui-system-icons のリリース 1.1.344（コミット `a347af9`、2026-10-09）の Regular（2,844,788 バイト）と Filled（2,509,328 バイト）で、そのままでは配布物の目標（§11.3）に合わないので、アプリが使う字形だけをビルドで残す（Flutter の `icon_tree_shaker.dart`）。削る仕組みは HarfBuzz の subset で、IC1 の spike（Issue #716）で確かめた。版は、出てから 2 週間の決まり（`.cursor/rules/dependencies.mdc`）で選び、IC1 の 1 回目の Grill のときの最新（2026-10-30、Regular 2,900,836 バイト）は使わない。どのフォントにも使える `Icon`（フォントと文字のコード）は Primitives に置き、Fluent のフォントと名前の一覧は Theme.Fluent が持つ（§2.9.1、Core は特定のデザインのアセットを持たない）
  - **フォント（IC1 の Grill でオーナーが決定、Issue #704）:** Regular と Filled を使う。どちらも、大きさごとに描き分けた字形を持つ（名前は `ic_fluent_add_16_regular`・`ic_fluent_add_24_regular` など）。Flutter の `fluentui_system_icons` パッケージも、この 2 つを使う。同じリポジトリの Resizable（1,621,748 バイト）は、1 つのアイコンに 20 px の字形を 1 つだけ持ち、どの大きさにも拡大して使う。小さい大きさで線が細る字形になるので使わない。使う字形だけを残すので、元のフォントの大きさは配布物に響かない
  - **API（同じ Grill）:** Primitives に `IconGlyph`（フォントのファミリー、文字のコード、字形を描いた大きさ、を持つ readonly の値）と、要素 `Icon(IconGlyph glyph, float? size = null, Color? color = null, string? label = null)` を置く。Flutter の `IconData`（`codePoint`・`fontFamily`）と `Icon` の形である。大きさの既定は、`IconGlyph.Size` の字形を描いた大きさ（`add_24` なら 24 論理ピクセル）。Flutter の `IconData` は大きさを持たず、`Icon` の既定は 24 である。Fluent は大きさごとに字形を描き分けるので、`add_16` を 24 で描くと描き分けた意味がなくなる。そこで `IconGlyph` が大きさを持つ（IC1 の Grill の Q11、Issue #720）。色の既定は文字の色（`Foreground`）を受け継ぐ。`label` が無ければ飾りとして `AccessibilityInfo.Excluded` を付け、読み上げの木にも祖先の名前のたたみにも出さず（§4.4.1「外すノード」）、あれば画像の役（`SemanticsRole.Image`、UIA の `Image`、§4.4.1）でその名前を出す（`AccessibilityInfo`）。Flutter の `semanticLabel` は名前だけを出し、役を付けない（`icon.dart` 348〜350 行目の `Semantics(label: semanticLabel, ...)`）。UIA では、役の無い名前は何の要素か伝わらず、ナレーターは画像の役なら「イメージ」と読むので、役を付ける（IC1 の Grill の Q8、Issue #708）。描くのは、文字の経路で 1 つの字形を描くのと同じである。右から左の書字で左右を反転する欄（Flutter の `matchTextDirection`）は、まだ持たない。Core に書字の向きが無く、反転を決める元が無いためで（向きの値は行 LC1 で Core に入る、§4.11「ロケール」の「書字の向き」）、行 P03b（RTL のレイアウトの向き）で足す（IC1 の Grill の Q10、Issue #720）
  - **名前の一覧（同じ Grill）:** Theme.Fluent に、`FluentIcons.Add24Regular` のような静的なプロパティ（`IconGlyph` を返す）を置く。フォントの版（リポジトリのコミット）を固定し、その版の JSON（`FluentSystemIcons-Regular.json` と `-Filled.json`、名前から文字のコードへの表）からスクリプトで生成して、生成したものをリポジトリに置く。文字のコードを `const int` で置かない。`const` の値は、使う側の IL に数として埋め込まれ、どのアイコンを使ったかを下の仕組みが見つけられない。静的なプロパティか `static readonly` のフィールドなら、使う側の IL に、そのプロパティを読む命令（`call`・`ldsfld`）が残る。プロパティは式の本体（`public static IconGlyph AccessTime24Regular => new(Regular, 61697);`）で書く。`{ get; } = new(...)` の初期化子で書くと、静的コンストラクタが 19,683 個（Regular 9,779 個と Filled 9,904 個）をすべて作るので、NativeAOT で使わないものを削れない。式の本体なら、使わないゲッターは削られる（spike #716 で、100 個を使うアプリと 1 個を使うアプリの実行ファイルの差が 26,624 バイトで、残したフォントの差とほぼ同じ）。同じ名前のアイコンでも、Regular と Filled で文字のコードは違うことが多い（両方にある 9,743 個のうち 7,580 個。`ic_fluent_home_24` は Regular が U+F481、Filled が U+F488）。文字のコードはどちらも U+E000〜U+F0DAF の範囲にある。そこで `IconGlyph` はフォントのファミリーと文字のコードの組で持ち、名前の一覧は各フォントの JSON から別々に生成する
  - **使う字形だけを残す（同じ Grill）:** Theme.Fluent が持つ MSBuild のタスクが、アプリのビルドの中で次を行う。アプリと参照するアセンブリの IL から `FluentIcons` のプロパティへの参照を集める。その文字のコードだけを、HarfBuzz の subset（`harfbuzz-subset`）でフォントから抜き出す。subset はビルドする機械で動かし、実行ファイルには入らない。実行時にリンクする HarfBuzz は subset を含まない（`-DHB_BUILD_SUBSET=OFF`、`vendor/build.ps1` 27 行目）ので、subset はビルドの機械の向けに `HB_BUILD_SUBSET=ON` で別に作り、Theme.Fluent のビルドの道具として持つ（§0 の表）。できたフォントをアプリに埋め込み、Theme.Fluent はそれを読む。Flutter の `icon_tree_shaker.dart` と同じく、使うものがビルドで分からない書き方（名前の文字列から探す、`IconGlyph` を実行時に作る）をするアプリのために、全部の字形を残す設定（Flutter の `--no-tree-shake-icons`）を用意する。IL から参照を読めることは、spike #716 で確かめた。`System.Reflection.Metadata` で、アプリと、Theme.Fluent を参照するか Theme.Fluent そのもののアセンブリの全メソッドの IL を読み、`FluentIcons` のゲッターを呼ぶ命令を集める。アプリの 100 個と、ライブラリの中の 1 個を、50〜56 ms ですべて見つけた。subset した字形は、輪郭も送り幅も元と同じで、ファミリー名も元のまま（fontTools で比べた）
  - **埋め込み方（IC1 の Grill の Q7、Issue #708）:** 使うアイコンが分かるのは、アプリをコンパイルした後である。そこで、コンパイルの後、NativeAOT のコンパイル（ILC）の前に、ビルドの道具が、残したフォントをアプリのアセンブリへ埋め込みのリソースとして書き足す。道具には Mono.Cecil（MIT）を使う。Mono.Cecil はビルドの機械で動くだけで、実行ファイルには入らない（§0 の表）。Theme.Fluent は、残したフォントのリソース（`XylemUI.Icons.Regular.ttf` と `XylemUI.Icons.Filled.ttf`）を持つアセンブリを探して読み、§4.5 の `AppFonts.Add` で登録する。探すのは、入口のアセンブリ（`Assembly.GetEntryAssembly()`）、無ければ読み込まれているアセンブリ（`AppDomain.CurrentDomain.GetAssemblies()`、NativeAOT でもコンパイルしたアセンブリが並ぶ）の順で、最初にリソースを持つもの。入口のアセンブリが別のホスト（テストのホスト、アプリを読み込む別のプログラム）でも、`.targets` を取り込んだアセンブリが読み込まれていれば見つかる（PR #721 のレビュー）。登録するのは、`FluentIcons` のゲッターが最初に呼ばれたときで、1 度だけである（IC1 の Grill の Q12、Issue #720）。アプリは何も呼ばずにアイコンを使え、アイコンを使わないアプリは何も登録しない。ゲッターが増やすのは真偽の値の比べ 1 つ。ゲッターは要素を作る UI スレッドで呼ばれる。ほかのスレッドで初めて呼ばれると、`AppFonts.Add` と同じく `InvalidOperationException` を投げる。リソースが無い（アプリが Theme.Fluent の `.targets` を取り込んでいない）ときも `InvalidOperationException` を投げ、取り込み方を言う。ILC は書き足した後のアセンブリを読むので、リソースは実行ファイルに入る。spike #716 で、JIT と NativeAOT の publish の両方で `GetManifestResourceStream` が書き足したリソースを読み、trim と AOT の警告が 0 だった。書き足すのは `AfterTargets="CoreCompile"` のターゲットで、2 回目のビルドでは `CoreCompile` が飛ばされ、道具は同じリソースがあれば書き直さない。publish は RID ごとの `obj` にコンパイルし直すので、そこでもう一度書き足す。道具の 1 回は 150〜230 ms
  - **フォントの置き場所（IC1 の Grill の Q13、Issue #720）:** 2 つの TTF と 2 つの JSON は、リポジトリに入れない。`vendor/versions.lock` に版と SHA-256 で 1 行ずつ固定し、`vendor/build.ps1` が取って確かめ、`vendor/out` に置く（HarfBuzz と同じ形、§9）。JSON から生成した `FluentIcons.g.cs` は、リポジトリに入れる。ビルドの機械の向けの subset を含めた HarfBuzz の DLL も、`vendor/build.ps1` が今の HarfBuzz と同じ source から作る
  - **受け入れの値（同じ Grill）:** アイコンを 100 個使うアプリで、残したフォントの大きさが 150 KB 以下。M1a のアプリの配布物は 5 MB 以下のまま（§11.3）。spike #716 で、Regular 51 個が 15,004 バイト、Filled 50 個が 11,944 バイト、合わせて 26,948 バイト（字形 1 つ約 270 バイト）だったので、値は 150 KB のままにする。IC1 の 2 つ目の PR で、E2E の `icons` の場面（Regular と Filled から 50 個ずつ）は 26,696 バイトで、`XylemUI.E2E.exe` は main より 60,928 バイト増えた（`docs/benchmarks/ic1-icons.md`）。E2E は main ですでに 6.0 MB で、M1a の目安の 5 MB を超えていた。M1a の後に計測の場面が増え続けたためで、M1a の場面のアプリだけの大きさは Issue #725 で測る

### 5.0.5 外部サーフェス（D11 の Grill、Issue #162）

アプリが自分の GPU のコードで描いた絵（3D のビューポート、動画、地図）を、UI の木の中の矩形に出す口を持つ。Windows の実装は v1.0 に入れる（行 XS1、G1 の前）。Core の公開 API を固める前に、実装で契約を確かめるためである。macOS と Linux のハンドルの種類は、契約に名前だけ入れ、実装はその OS の行で行う。

**比べた 3 つ（Windows）:**

- **Flutter 3.47.8:** `Texture` ウィジェットが、登録されたテクスチャを矩形に写す。大きさは親が決め、テクスチャは拡縮される（`packages/flutter/lib/src/widgets/texture.dart` 19〜27 行目）。アプリが渡せるのは、`ID3D11Texture2D`、DXGI の共有ハンドル（`engine/src/flutter/shell/platform/common/public/flutter_texture_registrar.h` 35〜40 行目）と、CPU の画素バッファ（同 26 行目の `kFlutterDesktopPixelBufferTexture`、135 行目の `FlutterDesktopPixelBufferTextureConfig`）。アプリが新しいフレームを知らせると、エンジンがフレームを 1 つ予約し（`shell/common/shell.cc` 1343〜1347 行目）、描くときに最新の 1 枚だけを取りに行く（`shell/platform/embedder/embedder_external_texture_gl.cc` 45〜51・203〜204 行目）。同期の仕組みは無い。形式は RGBA のプリマルチプライド（同 114〜115 行目）。大きさを変えるには新しいハンドルを渡す（`shell/platform/windows/external_texture_d3d.cc` 84 行目）。ヒットテストには当たるが、入力は転送しない（`packages/flutter/lib/src/rendering/texture.dart` 95 行目）。アプリに公開するのはアダプタで、デバイスではない（`shell/platform/windows/flutter_windows.cc` 297〜312 行目）。子ウィンドウを埋める形は未対応（`shell/platform/windows/compositor.h` 21 行目）。
- **Avalonia 12.1.4:** `ICompositionGpuInterop.ImportImage` で共有ハンドルを取り込む（`src/Avalonia.Base/Rendering/Composition/CompositionExternalMemory.cs` 11〜32 行目）。同期は、キー付きミューテックスかセマフォ（同 71〜88 行目）。更新のたびに、ミューテックスを取ってテクスチャを写し取り（`src/Skia/Avalonia.Skia/Gpu/OpenGl/GlSkiaExternalObjectsFeature.cs` 191〜209 行目）、最新の 1 枚だけを持つ（`Server/ServerCompositionDrawingSurface.cs` 56〜59 行目）。`OpenGlControlBase` は普通の `Control` で、コンテキストの消失には通知と作り直しがあり（`src/Avalonia.OpenGL/Controls/OpenGlControlBase.cs` 154〜159 行目）、次のフレームを頼む口を持つ（同 256〜263 行目）。子ウィンドウを置く `NativeControlHost` は、回転を軸に沿った箱に直す（`src/Avalonia.Controls/NativeControlHost.cs` 151〜155 行目）。
- **GPUI（zed v1.25.3）:** `surface` は macOS だけ（`crates/gpui/src/elements/surface.rs` 13〜17 行目）。Windows のレンダラは空の実装（`crates/gpui_windows/src/directx_renderer.rs` 816〜821 行目）。zed は、macOS のほかでは、動画のフレームを CPU の画像として毎フレーム送り直す（`crates/livekit_client/src/remote_video_track_view.rs` 78〜90 行目）。

**契約（Grill の 1 回目、オーナーが決定）:**

- **アプリが渡せるもの:** 種別つきのハンドルの 1 つの契約にする。種類は 2 つで、アプリが自分のデバイスで描いたテクスチャの共有ハンドル（D3D11 の共有ハンドルと NT ハンドル）と、CPU の画素バッファである。画素バッファは、ヘッドレスのテスト（§12.3）でも使う。
- **フレームの受け渡し:** 最新の 1 枚だけを出す。アプリの描画が遅くても、UI のフレームは待たない。
- **リサイズ:** 新しい大きさのフレームが来るまで、古いフレームを矩形に拡縮して出す。同期リサイズ（§2.11.1）の中で、アプリを待たない。
- **入力:** サーフェスは普通のノードとしてヒット領域に載る。イベントは UI スレッドで、サーフェスの中の座標で渡す。描画のスレッドへの転送は、アプリが書く。上に重ねた UI が先に当たる。
- **フレームの駆動:** アプリのスレッドが自分の間隔で描き、「新しいフレームがある」と知らせると、UI スレッドがフレームを 1 つ頼む。この知らせは、どのスレッドからでも呼べ、UI スレッドを起こすだけである。ほかの公開 API は UI スレッドの外から呼ぶと `InvalidOperationException` を投げるので（§2.12）、その例外になる。フレームごとに取り込んだテクスチャを渡す「更新」も、どのスレッドからでも呼べる 2 つ目の例外になる（Grill の 13 巡目でオーナーが決定、Issue #931。形は行 XS1 の設計で書く）。何も来なければ、UI スレッドは起きない（§11.3「変化の無いウィンドウ」）。
- **形式とアルファ:** 8 ビットの RGBA と BGRA、プリマルチプライド、sRGB。画像（§5.0.4）と同じ扱いにする。
- **描く形:** サーフェスは 1 枚の矩形として描く。切り抜き・変形・不透明度・重ね描きは、画像と同じに効く。
- **子ウィンドウを埋める形:** この契約に入れない。行 D12（WebView などのネイティブ部品）で決める。
- **描画の API（カメラ、シーン）:** 入れない。比べた 3 つのどれも持たない。アプリは自分のエンジンで描く。

**契約（Grill の 2 回目の案。この節を入れる PR のマージで、オーナーの決定とする）:**

- **XylemUI のデバイスは貸さない。** 代わりに、レンダラのアダプタの識別子（LUID）を公開する。アプリは、同じアダプタの上に自分のデバイスを作る。Flutter の公開 API と同じ形である。デバイスを貸すと、D3D11 のデバイスという GPU の型がレンダラの外の公開 API に出て（§5.0「DisplayListの原則」は、描画の命令が GPU 概念を持たないと定める。同じ線をアプリとの境界にも引く）、デバイスを作り直すたび（行 R1）にアプリの資源もすべて無効になる。共有ハンドルの経路の費用は行 XS1 の spike で測り、§11.3 の予算に収まらなければ、この点を諮り直す。
- **同期:** 同期も、ハンドルと同じく種別つきにする。v1.0 の Windows の実装が受ける種別は、キー付きミューテックスだけである（`D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX`）。同期なしの共有テクスチャは受けない。D3D12 と Vulkan で描くアプリは、キー付きミューテックスを持てない（D3D12 の資源は NT ハンドルで D3D11 と共有できるが、同期は共有のフェンスである。Vulkan は外部メモリとセマフォ）。共有のフェンスの種別は、公開 API を壊さずに後の行で足せる形にしておく。Avalonia も、同期の種類を列挙で持つ（上の 71〜88 行目の `KeyedMutex`・`Semaphores`・`TimelineSemaphores`）。それまで、D3D12 と Vulkan のアプリは、D3D11 のテクスチャへ写すか、CPU の画素バッファで渡す（PR #804 のレビュー）。Windows 8 以降は NT ハンドルとの組み合わせが推奨で、作ったデバイスも開いたデバイスも、描画の命令の前に `AcquireSync` を、後に `ReleaseSync` を呼ぶ（Microsoft Learn の `D3D11_RESOURCE_MISC_FLAG`）。共有できるのは、ミップマップの無い 2D のテクスチャだけである（同）。
- **写し取るか、直に読むか:** 行 XS1 の最初の spike で測ってから決める。知らせを受けたときにミューテックスを取って XylemUI のテクスチャへ写す形（Avalonia）と、フレームを描く間ミューテックスを持ってアプリのテクスチャを直に読む形である。測るのは、サーフェス 1 枚を 1280 × 720 と 3840 × 2160 で出したときの GPU の時間と、アプリの側が `AcquireSync` で待つ時間。
- **デバイス消失:** 「取り込んだテクスチャが無効になった」という通知を持つ。通知は UI スレッドで届き、アプリはハンドルを出し直す。それまでサーフェスは何も描かない。行 XS1 では、通知の型と、出し直しで元に戻ることをテストで確かめる。実際の消失の経路は、行 R1 でつなぐ。
- **UI のフレームに合わせて描く口:** 「次のフレームの始めに UI スレッドで呼ぶ」という登録の口を、公開で足す。登録がある間だけ、フレームの時計が回る。アニメーションの時計（§2.14）の上に置く。サーフェスに限らず、アプリが自分でアニメーションを進める用途にも使う。名前と形は、行 XS1 の Grill で決める。

**行 XS1 で決めること:** 上の spike の結果（D3D12 のテクスチャを D3D11 のテクスチャへ写す費用も測る）、隠した窓と最小化した窓ではフレームが回らないので（§2.11）、窓が見えているかをアプリが読める口か、止まった・戻ったの知らせ（アプリが描き続けて GPU を使わないようにする。要件 9）、要素と持ち主の型の名前、a11y の役（§4.4.1）、取り込んだテクスチャを `TextureCache`（§5.0.4）に載せるか別に持つか、ヘッドレスのレンダラでの共有ハンドルの扱い。

### 5.1 前提の訂正

GPUドライバの不具合対応は「一度作れば終わり」ではなく「作り続けなければならない」領域であり、テキストシェーピングにおけるUnicode追従と構造的に同種の問題である。GPUI(Zed)の変遷:

- macOS: 当初からMetal直叩きを継続（単一ベンダー・単一APIのため安定）
- Linux: 当初Vulkanを薄くラップした`blade`を使用していたが、ドライバ起因の不具合（フリーズ等）対応が開発チームのキャパシティを超え、より広くメンテナンスされる`wgpu`への置き換えを進めている
- Windows: 当初Linuxと同じVulkanベースだったが、Vulkan非対応環境（VM等）での起動失敗報告が多発したため、より広範に保証されるDirectX 11直叩きの新バックエンドに置き換えた（メモリフットプリントも改善）

### 5.2 採用方針

| プラットフォーム | 採用                              | 根拠                                                                                                                                                                                                                   |
| ---------------- | --------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| macOS            | Metal直叩き                       | 単一ベンダー・単一API。GPUI自身が今も直叩きを維持。Obj-C ランタイム経由で呼ぶ（§2.9）                                                                                                                                  |
| Windows          | DirectX 11直叩き                  | Vulkanより広範な互換性（VM含む）。GPUIが実際にVulkanから乗り換えた実例に倣う。D3D12ではなくD3D11を選ぶのも同じ理由。GPU 資源の寿命と書き込みの順序はランタイムが保証するので、明示的な同期は持たない（§5.0.2、S8b）。UI スレッドを `Present` で止めないための `ID3D11Fence` は行 R2（§2.11）                     |
| Linux            | wgpu-native経由（自作原則の例外） | ディストロ・コンポジタ・ベンダーの組み合わせ数に対し、個人〜小規模チームが単独でドライバ回避策を書き続けるのは非現実的。GPUI自身がこの壁にぶつかり方針転換した実例がある。C API（`webgpu.h`）を `LibraryImport` で呼ぶ |

.NET には Silk.NET・Vortice.Windows 等の GPU 抽象・ラッパーがあるが、§0 の Dependency Decision Matrix のとおり採用しない。Windows は TerraFX.Interop.Windows の宣言（抽象層を持たない生成バインディング）だけを使って D3D11 / DXGI の COM vtable を直接呼ぶ。macOS は Metal の Obj-C メッセージ呼び出しを自前で書く。

**新たに生じるコスト**: 3プラットフォームで異なるシェーダー言語（MSL/HLSL/WGSL）が必要になる。GPUI自身もこれをコストとして認識していた。SDFベースの矩形・グリフ描画シェーダーはロジックを単純に保ち、3言語間で機械的に対応づけられる範囲に抑える。

**シェーダーのコンパイル（C# 版で追加）:** スパイクではランタイムの `D3DCompile`（`d3dcompiler_47.dll`）を使ってよいが、本番は HLSL をビルド時に `fxc` / `dxc` でバイトコードへコンパイルし、埋め込みリソースとして同梱する。起動時間を短くし、ランタイムのコンパイラ DLL への依存をなくすためである。MSL も同様にビルド時に `.metallib` にする。WGSL は wgpu がランタイムで扱う。

**S7（C# 版で検証済み、Issue #34）:** `XylemUI.Rendering.D3D11` の `D3D11Renderer` が、TerraFX の宣言で D3D11 / DXGI の COM vtable を直接呼び、ハードウェア（無ければ WARP）のデバイスと flip モデル（`FLIP_DISCARD`、2 バッファ）のスワップチェーンで FillRect を描いた。1 矩形は 1 インスタンスで、頂点シェーダが `SV_VertexID` から 4 隅を作る（頂点バッファは無い）。シェーダは実行時の `D3DCompile`（ビルド時のコンパイルは C0）。画素はバックバッファの readback で確かめた（JIT・NativeAOT）。COM の参照は `Dispose` と `Resize` の中で順に `Release` する。GPU との同期（Frame-in-flight と Event Query）は S8、デバイス消失は検出して `GpuDeviceLostException` を投げるだけで、作り直しは R1。`D3D11` という名前空間を自分で持つと TerraFX の `D3D11` クラスが隠れるので、`TerraFX.Interop.DirectX.D3D11` と書く。

**失敗の後の後始末（S7 のレビューで追加）:** コンストラクタが途中で失敗したら（ウィンドウがすでにスワップチェーンを持っている、シェーダがコンパイルできない）、作ったものを解放してから投げる。`Resize` の `ResizeBuffers` が失敗すると（デバイス消失が典型）、レンダラはビューを持たないまま残る。`Draw` は `InvalidOperationException` を投げ、`Dispose` はすべての COM 参照を解放できる（R1 の作り直しの前提）。`DXGI_ERROR_DRIVER_INTERNAL_ERROR` もデバイス消失として扱う

**作成にかかる時間（S7、M1a の起動時間の材料）:** NativeAOT・ハードウェアで `D3D11Renderer.Create` は 161〜167 ms。そのうち `D3D11CreateDevice` が 160〜175 ms（プロセスで最初の作成。別に測った値）で、実行時の `D3DCompile` は頂点 3.2 ms・ピクセル 1.3 ms（最初の呼び出し、DLL の読み込みを含む）。C0 でビルド時のコンパイルに替えて削れるのは数 ms で、起動時間の大部分はデバイスの作成

### 5.3 Linuxのメモリフットプリント問題（決着）

wgpu採用によりLinuxのみメモリフットプリントが増加する問題（空ウィンドウで約100MBという実例報告、対してGPUI自前レンダラは約10MB）について、完全な解決策はない。以下の理由から、**§11.3のメモリ目標をLinuxに限り明示的に緩和し、段階的な見直し余地を残す**方針で決着させる。

**検討した代替案とその却下理由**
- **blade(薄いVulkanラッパー)へ回帰する**: §5.1で確認した通り、Zed自身がまさにこのアプローチでドライバ起因のフリーズ問題に苦しみ、wgpuへの移行を進めている最中である。同じ問題を自チームで再現することになり、5.1の判断根拠と正面から矛盾するため却下。
- **対応GPU/ドライバの組み合わせを最初から狭く限定し、自前の薄い実装で済ませる**: 「主要ディストロの直近数世代、Mesa最新版のみ公式サポート」のように対応範囲を絞れば、blade程度の薄い実装でも保守可能かもしれない。ただしこれは§1のプラットフォーム対応範囲（Linuxの主要ディストロ対応）を狭める判断であり、今回は要件を落とさない方針のため、v1では採用しない。**ただし将来的な選択肢として残す**（後述）。

**決定事項**
1. アイドル時メモリ目標（15〜25MB）は macOS/Windowsのみを対象とし、**Linuxは別途目標値を設ける**（暫定値として150MB程度を上限の目安とし、実装後に実測して見直す）。これは要件の後退ではなく、プラットフォーム間の技術的制約差を反映した目標の分離として扱う。C# 版では NativeAOT のランタイム（GC ヒープの初期確保を含む）の分が全プラットフォームに上乗せされるため、15〜25MB という値自体も §10.5 の P0 スパイクで実測してから確定する。GC ヒープの初期サイズは `GCHeapHardLimit` 等の設定で調整できる。
2. まず**wgpuのデバッグ/検証レイヤーを無効化したリリースビルドで実際にメモリ使用量を計測する**ことを先行タスクとする。参照した約100MBという数値は公式サンプルでの計測であり、検証レイヤー込みかどうかが明記されておらず、リリースビルドでは相当程度圧縮される可能性がある。この実測を経ずに目標値を確定させない。
3. 将来的な選択肢として、**「対応GPU/ドライバ範囲を限定した自前の薄いVulkan実装」への段階的移行**をロードマップ上のフェーズ2候補として明記する。v1のリリース後、実際のユーザー環境分布（対応漏れの報告状況）を見てから投資判断を行う。

### 5.4 プラットフォーム別バックエンド振り分け図

```mermaid
flowchart LR
    subgraph macOS
        M1a["GPU: Metal直叩き"]
        M2["ウィンドウ: AppKit直叩き"]
    end
    subgraph Windows
        W1["GPU: DirectX 11直叩き"]
        W2["ウィンドウ: Win32直叩き"]
    end
    subgraph Linux["Linux（自作原則の例外）"]
        L1["GPU: wgpu-native経由"]
        L2["ウィンドウ/トレイ: SDL3経由"]
        L3["a11y: AT-SPI直叩き（SDL3対象外のため）"]
    end
```

---

## 6. ウィンドウ管理 / OS統合：プラットフォームごとのハイブリッド方針

GPUバックエンドと同型の判断構造。

| プラットフォーム | 採用                       | 根拠                                                                                                                                            |
| ---------------- | -------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| macOS            | AppKit直叩き               | カスタムタイトルバー、トレイ、通知、a11y連携、IME候補位置制御のいずれもOS API直接呼び出しが必要になる場面が残るため、中途半端な抽象化を挟まない |
| Windows          | Win32直叩き                | 同上。WinForms / WPF / WinUI のウィンドウ基盤は使わない                                                                                         |
| Linux            | SDL3経由（自作原則の例外） | X11/Wayland複数プロトコル、DBus経由のトレイ/通知規約、ディストロ差異の吸収をコミュニティに委ねる。GPUバックエンドのLinux判断と一貫              |

ただしa11y API連携（AT-SPI接続）はSDL3の対象外のため、Linuxでもこの部分のみ直接AT-SPIを叩く層を別途持つ。

```csharp
internal interface IAccessibilityBridge
{
    // Core の UiNode は渡さない。Core が持つ a11y の木の節（§4.4.1「P02g で入れる形」）を読むだけで、変えない（§11.6 Invariant 10）
    void NodesChanged(ReadOnlySpan<AccessibilityChange> changes);   // a11y の段が直した節。フォーカスを持つ節も Platform が木から読む
}

// AccessibilityChange は節の id と、作った・変わった・消えたの別（AccessibilityChangeKind）の組。変わった節は、Platform が木から全部を読む
// （AccessKit は節を全部書き直す）。AccessibilityNodeId は節を作るたびに増える 64 ビットの番号（#627 の実装）
```

`IAccessibilityBridge` はコードと同じく internal である（§6.0「公開の範囲」）。OS の種類の列挙 `PlatformKind` と、種類付きの窓のハンドル `PlatformWindowHandle` は、どのコードも使っていないので設計から外した（行 PL1、Grill の 5 巡目でオーナーが決定、Issue #872）。ヘッドレスとテストのホストには OS の種類が無い。

### 6.0 共通Platform Contract

OS ごとの機能（窓、ループ、フレームの時計、描画、文字、IME、クリップボード、a11y、OS の設定）を、Core に置く 2 段の契約にまとめる。`XylemUI.Desktop` は契約だけを通して OS のホストを使い、Win32・D3D11・DirectWrite・TSF・AccessKit の型を直に作らない。行 PL1 で入れ、Windows のホストだけを書く（行 P04・P06 の前）。行 PL1 の前は、`DesktopWindow` が Windows の型をつないでいた。4a（Issue #928）から `XylemUI.Desktop` は契約を通して窓を開き、6 つ目の実装の PR（Issue #959）からフォントの提供者とグリフのラスタライザもホストから引く。6 つ目までは `net10.0-windows10.0.17763.0` で、Windows のホスト（`Win32PlatformApp`）を直に作り、macOS と Linux のホストを差し込む口が無かった。下の実装の PR 7（Issue #968）で `net10.0` になり、ビルド時に選ばれて登録されたホストから作る（下の「ホストの選び方」）。

**決まったこと（行 PL1 の Grill の 5 巡目でオーナーが決定、Issue #872）:**

- **公開の範囲:** 契約は internal のまま、`InternalsVisibleTo` でホストに見せる（§2.9.1「今の形」）。公開の境界は行 C0 で決める。契約のメンバーの引数と戻り値には Core の internal の型（`UiTree`・`KeyInput`・`PointerInput`・`TextEditingSettings`）があり、C# は公開のインターフェースが internal の型を見せることを許さない
- **2 段:** アプリの段（`IPlatformApp`、UI スレッドに 1 つ）と、ウィンドウの段（`IPlatformWindow`、窓ごと）に分ける
- **レンダラとフレームの時計:** OS のホストの中で組にする。Windows ではフレームの時計がレンダラ（スワップチェーンの待機オブジェクト）にあり、macOS（`CADisplayLink`）と Wayland（`wl_surface` の frame callback）では窓にある（§2.11）。組にしたものの外には、描き先（`IRenderTarget`）とスケジューラ（`IFrameScheduler`）だけを見せる
- **ループ:** `Run`・`Quit`・`Wake` はホストが持つ。取り出し（`UiDispatcher.Drain`）は今どおり Core の呼び出しで、ループが毎回呼ぶ（§2.12）
- **スケジューラ:** 契約はウィンドウごと（`IPlatformWindow.FrameScheduler`）、Windows の実装はループごと（今の `Win32FrameScheduler` の 1 つ）にする
- **OS の設定:** アプリの段の 1 つのオブジェクト（`IPlatformSettings`）にする。文字の描き方（`TextRenderingParameters`）だけはウィンドウごとに持つ。窓のモニタごとに読むためである（§5.0.3「ClearType」の「読む単位と時機」、§6.1.1）
- **フォントの提供者:** 寿命は UI スレッドと同じ（§3.2「整形の道具は UI スレッドに 1 つ」のとおり）。行 PL1 の前のコードは窓ごとに作っていた。6 つ目の実装の PR（Issue #959）から、ホストが 1 つ持つ
- **契約の形:** インターフェースと sealed の実装にする。前後を測る（下の「測ること」）
- **置き場所と選び方:** 契約は Core に置く。ホストはビルド時に RID で選ぶ（§2.9.1）
- **窓の核:** `HeadlessApp` と本物の窓は、1 つの窓の核（`WindowCore`）を共有する
- **範囲:** Windows が今持つ機能だけを契約にする。2 つ目の窓を作る口は行 MW1 で決める（§6.0.1。行 MW1 の実装の PR が、下の契約を §6.0.1「変わる契約」のとおり変える）。ダイアログ（旧版の `IDialogBackend`）は実装が無いので契約に入れず、行 D6 で決める
- **外した型:** `PlatformKind` と `PlatformWindowHandle`（§6 の冒頭）
- **`UiDispatcher.Current`:** UI スレッドのディスパッチャを引く入口を Core に足し、ホストが置く（§2.12）。ワーカーが積む先（行 U1 の `Post<T>`）は、Windows の型である `Win32MessageLoop.Dispatcher` の代わりにこれで引く

**形の決まったこと（Issue #877 の Grill でオーナーが決定）:** 上の決定から直接は決まらない点である。

- **ホストの置き場所:** Windows のホストは `XylemUI.Platform.Windows` に置き、Platform.Windows が `XylemUI.Rendering.D3D11` を参照する。V1d の向き（Platform は Rendering を参照しない）を改める
- **ホストの登録:** ホストはアセンブリの属性で名乗り、アプリの Source Generator がモジュールの初期化子から登録する
- **TFM:** `XylemUI.Desktop` と Windows のホスト（Platform.Windows、Rendering.D3D11）は素の `net10.0` にする。CA1416 と NU1201 は実装の PR で確かめる
- **クリップボード:** アプリの段に置き、持ち主はループのメッセージ専用の窓にする（Issue #928 で、起床の窓でなく、クリップボード専用のメッセージ専用の窓と改めた。下の「4a の形」）
- **IME と a11y:** ウィンドウの段に置く
- **OS からの知らせ:** ホストが sealed の `WindowCore` にデリゲートを 1 回だけ結ぶ。知らせのインターフェースは作らない
- **OS の設定の知らせ:** イベントは 1 つで、変わった値の印（`PlatformSettingsChanges`）を付ける
- **ラスタライザの工場:** `IPlatformApp` に置く
- **2 つ目の窓:** 窓が開いている間の 2 つ目の `OpenWindow` は、行 MW1 を名指しした `InvalidOperationException` を投げる。行 MW1 の実装の 1 つ目の PR で、投げるのをやめる（§6.0.1「変わる契約」）
- **ヘッドレス:** `HeadlessApp` はヘッドレスの部品を `IPlatformWindow` にまとめて窓の核に渡す。ループはヘッドレスのまま
- **`UiDispatcher.Current`:** 型は `IUiDispatcher` で（PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定。Issue #877 では `UiDispatcher` と決めていたのを改めた）、ホストを捨てたら前の値に戻す（§2.12）
- **`Win32MessageLoop`:** 静的のまま残す。公開のメンバーから外すのは `Dispatcher` だけで、ほかは行 C0 まで残す
- **E2E:** 木の場面と `External.App` はホストを通す。`WM_SIZE` から Present までを測る場面を足す
- **メンバー:** 窓の核と `IPlatformWindow` のメンバーは、下のコードのとおり
- **§2.11.1 の順の一覧:** コードの順に直す（この PR）
- **実装の PR:** 次の 7 つに分け、この順に入れる。どれも Windows の振る舞いを変えない
  1. 窓の核（`WindowCore`）にコードを移し、`HeadlessApp` をそれに載せる
  2. `UiDispatcher.Current`
  3. ループの契約（`IPlatformApp` の `Dispatcher`・`Run`・`Quit`・`Wake`）と、OLE の初期化と `UiDispatcher.Current`・`SynchronizationContext` を置くことをホストへ移すこと
  4. 窓の契約（`IPlatformWindow`）、レンダラと時計の組、アプリの段のクリップボード（`IPlatformApp.Clipboard`。持ち主をクリップボード専用のメッセージ専用の窓に替える）、E2E の場面（クリップボードをこの PR に入れるのは PR #926 でオーナーが決定）。次の 2 つに分ける（Issue #928 でオーナーが決定）
     - 4a（Issue #928）: `IPlatformWindow`、窓の核の最後の形（`Connect(IPlatformWindow, …)`・`Resize`・`TextRenderingChanged`・`WindowClosed`・`Closed`・`Dispose`）、行 MW1 を名指しして投げる `OpenWindow`、`Clipboard`、窓・レンダラ・時計を組にする `Win32PlatformWindow`、ヘッドレスの窓（`HeadlessWindow`）、契約を通す `XylemApp`、`DesktopWindow` を外すこと
     - 4b（Issue #933）: E2E の木の場面と `External.App` をホストに通すこと、`WM_SIZE` から Present までの場面、フレームとリサイズの前後の計測。時間は、ホストが窓の核に渡す描き先を包む internal の口で測り、場面は自分のフレームの回し方を保って、前の数と比べられるようにする（Issue #928 でオーナーが決定）。PR 7 は 4b の後に入れる
  5. OS の設定の 1 つのオブジェクト（`IPlatformSettings`）
  6. フォントの提供者を UI スレッドに 1 つにすること（`IPlatformApp.Fonts`）と、グリフのラスタライザの工場（`IPlatformApp.CreateRasterizer`）（ラスタライザの工場をこの PR に入れるのは PR #926 でオーナーが決定）
  7. `XylemUI.Desktop` と Windows のホストを `net10.0` にし、ホストを RID で選ぶこと。この PR は次も行う
     - `XylemUI.Platform.Windows.csproj` から `<InternalsVisibleTo Include="XylemUI.Desktop" />` を外し、`XylemUI.Desktop.csproj` から Platform.Windows への `ProjectReference` を外す（Rendering.D3D11 への `ProjectReference` は、Desktop のコードが D3D11 の型を使わなくなった 4a で外した。PR #937 のレビュー）
     - Rendering.D3D11 から Platform.Windows への `InternalsVisibleTo` は足さない。ホストが使う `D3D11Renderer` のメンバー（`Create`・`Resize`・`TextRendering`・`FrameLatencyWaitableObject`・`TryReadLastRefresh`・`RefreshRate`・`Dispose`）はどれも public で、`IRenderTarget` は Core の型で、Platform.Windows には Core の `InternalsVisibleTo` がある
     - Platform.Windows と Rendering.D3D11 に `[assembly: SupportedOSPlatform("windows10.0.22000")]` を付け（版は §1 の最も古い Windows。Issue #897 でオーナーが決定）、CA1416 で、ほかの OS から Windows の API に届く呼び出しが無いことを確かめる。NU1201 も確かめる

**4a の形（Issue #928 でオーナーが決定）:**

- **クリップボードの持ち主:** ループの起床の窓（`XylemUI.Wake`）でなく、クリップボード専用のメッセージ専用の窓（`XylemUI.Clipboard`）にする。最初にクリップボードを開く時に UI スレッドで作り、起床の窓と同じくプロセスの間残す。起床の窓を使うと、それをループの開始前に作ることになり、「ループの開始前の `Wake` は何もしない」が正しくなくなるためである
  - 作れない時（PR #937 のレビュー）: UI スレッドの外の呼び出しは窓を作らない。窓は作ったスレッドのもので、そのスレッドが終わると消えるためである。窓が無い時、`GetText` は持ち主なしで開いて読み（読むのに持ち主は要らない）、`SetText` は `false` を返す。`IClipboardBackend` の「開けなければ null か false」に合わせ、投げない。作れなかった時は、次の UI スレッドの呼び出しが作り直す。クラスが登録済み（`ERROR_CLASS_ALREADY_EXISTS`。前の試みがクラスだけを登録した）なら、そのクラスで作る。ループの起床の窓も同じ作り方で、作れなければ `Run` が投げ、次の `Run` が作り直す
- **PR 5 までの OS の設定（PR 5、Issue #945 で替えた）:** 4a と行 LC2 の実装の 3 つ目では、設定はまだ窓ごとの値（`Win32Window` の `ReducesMotion`・`TextEditing`・`UiLanguages`・`Use24HourFormat`）で、`Win32PlatformWindow.Attach` が今の値を木に渡し、変わった知らせを窓の核（`SetSystemLocales`・`SetUse24HourFormat`）につないでいた。最初の `Mount` に渡す OS の言語と 24 時間表示は、具体のホストの internal のメンバー（`Win32PlatformApp.UiLanguages`・`Use24HourFormat`。開いている窓が読んだ値）から読んでいた。PR 5 で、アプリの段の 1 つのオブジェクト（`IPlatformSettings`。Windows は `Win32PlatformSettings`）に替え、これらの値、知らせ、つなぎ、internal のメンバー、窓の核の 2 つのメソッド、`Mount` の 2 つの引数を外した。今の形は下の「機能ごとの置き場所」の「OS の設定」である
- **窓の核の寿命:** 窓の核は `Connect` から窓とアトラスを持ち（`Connect` が投げた時も持つ）、自分の `Dispose` で、フレームを取り消し、根を捨て、窓、アトラスの順に捨てる。`WindowClosed` はフレームを取り消し、根を捨て、`Closed` を上げる。`DisposeRoot` はフレームを取り消さない。`HeadlessApp.AssertNoLeakedScopes` は根を捨てた後に、残ったフレームを回すためである
- **開いている窓の数え方:** 2 つ目の `OpenWindow` を投げる間の「開いている」は、窓を捨てるまでを言う。時計をタイマーに戻すのは窓の `Dispose` だからである（Issue #928 でオーナーが決定）
- **本物の窓のテスト:** `XylemApp.Run` と同じ作る順（`XylemApp.OpenWindow`）を通す。テストのホスト（`XylemUI.Desktop.Tests` の `TestHost`）は Windows の窓（`Win32PlatformWindow`）を WARP で開き、2 つ目の窓を確かめず、ディスパッチャ、`SynchronizationContext`、OLE を置かない（行 PL1 の前の `DesktopWindow` と同じ。Issue #928 でオーナーが決定）。フォントの提供者はテストのホストが持ち、テストの窓（`TestWindow`）がホストを持って、`TextContext` の後に捨てる（Issue #959）

```csharp
// XylemUI.Core（src/XylemUI.Core/Platform/、internal。ホストには InternalsVisibleTo で見せる）

// アプリの段: UI スレッドに 1 つ。XylemApp.Run が、ビルド時に選ばれたホストから作る
internal interface IPlatformApp : IDisposable
{
    UiDispatcher Dispatcher { get; }          // ホストが作った具体の型。作った時に UiDispatcher.Current（IUiDispatcher として）と UI スレッドの
                                              // SynchronizationContext に置き、Dispose で前の値に戻す。取り出し（Drain）はこれで呼ぶ
    IFontProvider Fonts { get; }              // UI スレッドに 1 つ（§3.2）。TextContext は XylemApp.Run が 1 つ作る
    IGlyphRasterizer CreateRasterizer();      // GlyphAtlas に Func<IGlyphRasterizer> として渡す。スレッドごとに 1 つ作られる（§5.0.3）
    IPlatformSettings Settings { get; }       // OS の設定。文字の描き方を除く
    IClipboardBackend Clipboard { get; }      // 同期、プレーンテキストだけ（P02b、§4.9）。持ち主はクリップボード専用のメッセージ専用の窓

    // OS の窓・レンダラ・フレームの時計・IME・a11y の adapter を組にして作る。core の木を a11y が読む。窓は隠して作り、
    // IPlatformWindow.Show で見せる（Issue #907）。窓が開いている間にもう 1 つ開くと InvalidOperationException（2 つ目の窓は行 MW1）
    IPlatformWindow OpenWindow(WindowCore core, string title, float width, float height);

    int Run();                                // Quit まで、OS のメッセージ・取り出し・フレームを回す。戻り値は Quit の値
    void Quit(int exitCode);                  // UI スレッドから
    void Wake();                              // どのスレッドからでも。ループの開始前は何もしない（§2.11、§2.12）
    // Dispose: UI スレッドから。ほかのスレッドからは InvalidOperationException を投げ、何も変えない。UI スレッドでの 2 回目は
    // 何もしない。スレッドは、2 回目かを見る印より先に確かめる。ほかのスレッドで捨てると、そのスレッドの SynchronizationContext を
    // 書き換え、OLE を初期化していないそのスレッドで OleUninitialize を呼び、印が立つので後で UI スレッドで捨てても何もせず、
    // UI スレッドの OLE が初期化されたまま残るためである（PR #926 のレビューの後、オーナーが決定。同じ PR で一度「スレッドは
    // 確かめない」と決めたのを改めた）
}

// OS の設定: アプリの段に 1 つ。読み直して値が変わったときだけ、変わった値の印を付けて 1 回知らせる
internal interface IPlatformSettings
{
    bool ReducesMotion { get; }                   // §2.14「動きを減らす設定」
    TextEditingSettings TextEditing { get; }      // キャレットの点滅と幅、選択の色、キーボードの印、ドラッグの閾値（§4.9）
    IReadOnlyList<string> UiLanguages { get; }    // OS の優先言語の一覧（§4.11）
    bool Use24HourFormat { get; }                 // 24 時間表示（§4.11「24 時間表示の鍵」。行 LC2 の値を PR 5 で足した）
    event Action<PlatformSettingsChanges>? Changed;   // SynchronousRenderGuard.RunOrDefer を通して上げる（§2.11.1）
}

[Flags]
internal enum PlatformSettingsChanges : byte { None = 0, ReducesMotion = 1, TextEditing = 2, UiLanguages = 4, Use24HourFormat = 8 }

// ウィンドウの段: 窓ごとに 1 つ。大きさは物理画素（§6.1.1）
internal interface IPlatformWindow : IDisposable
{
    (int Width, int Height) ClientSize { get; }
    float ScaleFactor { get; }
    bool IsShowing { get; }                         // 隠していない、最小化していない（§2.11「隠した窓と最小化した窓のフレーム」）
    bool IsActive { get; }
    TextRenderingParameters TextRendering { get; }  // 窓のモニタの文字の描き方
    IRenderTarget Target { get; }                   // ホストが組にしたレンダラ
    IFrameScheduler FrameScheduler { get; }         // Windows の窓はループの 1 つを返す
    IPointerPlatform Pointer { get; }               // カーソル、キャプチャ、ポインタの履歴、タッチパッド、OS への持ち出し（§7）
    ITextInputPlatform? TextInput { get; }          // OS の IME。作れなければ null で、欄は WM_CHAR の文字を受ける（§4.9）

    void Attach();        // 窓の核の Frames と Input ができた後に 1 回。OS の知らせを窓の核へ渡し始める
    void RootMounted();   // 根の関数が終わり、最初のフレームを描いた。それまでに問い合わせた支援技術に木を出す（§4.4.1）
    void Show();          // 隠して作った窓を見せる。最初のフレームの Present と RootMounted の後に 1 回（作る順の 7、Issue #907）
    void RequestClose();
    void SetDarkTitleBar(bool dark);   // 題名の棒の明暗（§13.2「題名の棒」）。行 TH1 の 5 つ目の PR（#986）で足した
}

// 窓の核: OS によらない窓の半分。本物の窓と HeadlessApp が使う（Core、internal sealed）
internal sealed class WindowCore : IDisposable
{
    public WindowCore(TextContext text, IPlatformSettings settings, IClipboardBackend clipboard,
        IReadOnlyList<Locale>? supportedLocales, Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>? resolveLocale);

    public UiTree Tree { get; }
    public WindowFrames Frames { get; }      // Connect の後
    public WindowInput Input { get; }        // Connect の後
    public ScopeHandle RootScope { get; }
    public event EventHandler? Closed;       // 窓が閉じ、根の Scope を破棄した後

    public void Connect(IPlatformWindow window, GlyphAtlas atlas, Color background, TimeProvider? time = null);
    // 根の関数と最初のフレーム（CancelFrame の後に Resize(size, scale)）。size は論理画素で、呼ぶ側が決める:
    // Windows のホストは ClientSize（物理画素）を ScaleFactor で割り、HeadlessApp は HeadlessOptions の Width・Height と Scale をそのまま渡す
    // wrapper はテーマの根の包み（§13.2「根で置くもの」）。デスクトップのホストは WindowRoot.ReadWrapper() を、HeadlessApp は
    // HeadlessOptions.RootWrapper を渡し、null なら包まない。appearance は OS の見た目の今の値（§13.2「OS の見た目」）。
    // ロケール、OS の見た目、WindowSurface を置いた内側で包みを呼び、その中で根の関数を呼ぶ（行 TH1 の 2 つ目の PR。Issue #907 でオーナーが決定）。
    // 行 PL1 の 5 つ目の PR の前は、OS の言語の一覧（systemLocales）も引数で受けていた
    public void Mount(Func<Element> root, Func<Func<Element>, Element>? wrapper, SystemAppearance appearance, string scopeName, Size size, float scale);
    public WindowSurface Surface { get; }      // 根で置く窓の口。受けた最後の値を持つ（§13.2「根の箱」）

    // OS からの知らせ。ホストが呼ぶ。HeadlessApp も同じものを呼ぶ
    public void SetSystemAppearance(SystemAppearance value);   // 値が変わった時だけ読む所が走り直す。Mount の前は何もしない
    public void Resize(Size size, float scale);   // 同期の描画（§2.11.1）。size は論理画素で、WindowFrames.Resize と同じ形。割るのは呼ぶ側
    public void TextRenderingChanged(TextRenderingParameters value);
    public void WindowClosed();
}

// ホストの登録（下の「ホストの選び方」）
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class PlatformHostAttribute(Type host) : Attribute   // ホストに IVT で見せる。host は public static void Register() を持つ公開の静的クラス
{
    public Type Host { get; } = host;
}

internal static class PlatformHostRegistry
{
    public static Func<IPlatformApp>? Factory { get; set; }   // ホストの Register が置く。XylemApp.Run が読み、無ければ RID を名指しして投げる
}

// XylemUI.Platform.Windows
[assembly: XylemUI.PlatformHost(typeof(XylemUI.Platform.Windows.Win32Host))]

public static class Win32Host
{
    public static void Register();   // PlatformHostRegistry.Factory = static () => new Win32PlatformApp();
}

internal sealed class Win32PlatformApp : IPlatformApp { }        // Win32MessageLoop（静的）を呼ぶ。OLE の初期化と戻し。DirectWriteFontProvider を持つ
internal sealed class Win32PlatformWindow : IPlatformWindow { }  // Win32Window・D3D11Renderer・TsfTextInput・Win32Accessibility の組
```

**機能ごとの置き場所:** 各項目は、契約と段、Windows での実装、窓の核が持つものの順に書く。

- **窓とその知らせ（ウィンドウの段）:** `IPlatformWindow`。Windows では `Win32PlatformWindow`（sealed）が `Win32Window` を持つ。OS の知らせ（ポインタ、キー、文字、活性化、可視性、タッチパッドの `GestureFrameNeeded`、OS からのドロップ、閉じた）は、`Attach` でホストが窓の核の `Input`・`Frames`・`WindowClosed` にデリゲートを 1 回だけ結んで渡す。行 PL1 の前の `DesktopWindow` の結び方を、4a でそのままホストに移した形で、知らせ 1 つの呼び出しは、その前と同じ 1 回である。知らせの型（`PointerInput`・`KeyInput`・`TextInput`）は Core の internal の型のままである。窓の核は sealed のクラスとして直に呼び、知らせのインターフェースは作らない
- **ループ、ディスパッチャ、アプリの寿命（アプリの段）:** `IPlatformApp` の `Run`・`Quit`・`Wake`・`Dispatcher`。Windows では `Win32PlatformApp`（sealed）が今の `Win32MessageLoop`（静的。UI スレッドはプロセスに 1 つなので、ループごとの実装になる）を呼ぶ。OLE の初期化（§7「タッチとペン」の「COM の初期化」）は `XylemApp.Run` から `Win32PlatformApp` に移し、作る時に呼び、捨てる時に戻す。コールバックの例外の受け口（`Win32MessageLoop.CallbackExceptionHandler`）は Windows のホストの中に残し、契約に入れない（`XylemUI.Desktop` は使っていない）。最後の窓を閉じたらループを終える数え方は OS によらないので `XylemApp` に残し、`Quit` だけを契約で呼ぶ。行 MW1 で、数え方は Core の `AppCore` に移り、終わり方のモードに従う（§6.0.1「アプリが終わる時」）
- **フレームの時計とスケジューラ（契約はウィンドウの段、Windows の実装はループごと）:** `IPlatformWindow.FrameScheduler`。Windows の窓は、ループの 1 つの `Win32FrameScheduler` を返す。スワップチェーンの待機オブジェクトを時計にする `Win32MessageLoop.SetFrameClock`（§2.11 の S7 と「遅く描き始めるフレーム」）は、ホストがレンダラを作った所で呼び、窓を捨てる時に、レンダラが待機オブジェクトを閉じる前に 0 に戻す。窓の核と `XylemUI.Desktop` は時計を見ない。今のスケジューラは時計を 1 つしか持たず、2 つ目の窓が開くと前の窓の時計を置き換えるので、窓が開いている間の 2 つ目の `OpenWindow` は投げる（上の「形の決まったこと」）。窓ごとの予約は行 MW1 で入れる（§6.0.1「フレームの段」）
- **レンダラ、Present、同期のリサイズ（ウィンドウの段。ホストの中で組にする）:** 窓の核が見るのは `IRenderTarget`（`Draw`・`Present`）だけである。ホストが `D3D11Renderer` を作り（隠した窓の大きさで。窓を見せるのは最初のフレームの後、下の「作る順」）、窓のモニタの文字の描き方を渡す。`WM_SIZE` の同期の描画では、ホストがレンダラの大きさを変えてから、物理画素の大きさを倍率で割り、窓の核の `Resize(size, scale)` を呼ぶ（§2.11.1）。割る所はホスト（`Win32PlatformWindow` の `Render`。行 PL1 の前の `DesktopWindow.Render` と同じ）にあり、窓の核は `Win32Window.ScaleFactor` を読まない。`HeadlessApp` は今と同じく論理画素の大きさをそのまま渡す。ガード（`SynchronousRenderGuard`）に入るのは今どおり `Win32Window` である
- **グリフのラスタライザとアトラス（アプリの段）:** `IPlatformApp.CreateRasterizer`。呼ぶたびに新しいラスタライザを返す。`XylemApp.OpenWindow` はこれを窓のアトラスに渡し、アトラスは UI スレッドで自分とワーカーの分を作り、自分の `Dispose` で捨てる。`HeadlessApp` はレンダラが作った 1 つをアトラスに渡し、アトラスはそれを捨てないので、アプリがアトラスの後、レンダラの前に捨てる（6 つ目の実装の PR、Issue #959）。アトラスは OS によらない CPU のページで、レンダラが `DirtyRegions` を読んで送る（§5.0.3）ので、契約は要らない。アトラスは今と同じく窓ごとに 1 つで、窓の核が持つ。複数のレンダラでの共有は、行 MW1 が行 P10 から引き取り、Todo の sample を 2 つと 4 つ開いて測ってから決める（§6.0.1「デバイス、アトラス、資源」）
- **フォントの提供者（アプリの段）:** `IPlatformApp.Fonts`。`XylemApp.Run` が UI スレッドに 1 つの `TextContext` を作って窓の核に渡し、ループを抜けたら捨てる。提供者はホストが作る時に作り、捨てる時に捨てる（Windows は `Win32PlatformApp` の `DirectWriteFontProvider`。OLE を初期化する前に作るので、作れなければ何も戻さなくてよい）。`TextContext` はホストより先に捨てるので、捨てた提供者を読む物は残らない。4a（Issue #928）から 5 つ目の実装の PR までの `XylemApp.Run` は、`DirectWriteFontProvider` を 1 回の走りに 1 つ直に作り、それで `TextContext` を作って、ループを抜けたら窓の核の後に捨てていた（行 PL1 の前は、`DesktopWindow` が窓ごとに作っていた）。提供者を `IPlatformApp.Fonts` から引くのは 6 つ目の実装の PR（Issue #959）からである。窓が 1 つの間は、振る舞いは変わらない
- **文字の入力と IME（ウィンドウの段）:** `IPlatformWindow.TextInput`（旧版の `IPlatform` はアプリの段に置いていた）。Windows の `TsfTextInput` は窓に結び付き（`AssociateFocus`）、窓を壊す前に放す（スパイク #510）。タッチキーボード（`ITouchKeyboard`）もこの中にある
- **クリップボード（アプリの段）:** `IPlatformApp.Clipboard`。クリップボードは OS に 1 つである。行 PL1 の前の `Win32Clipboard` は `OpenClipboard` に渡す持ち主として窓を取った（`Win32Clipboard(Win32Window)`）。4a で、クリップボード専用のメッセージ専用の窓（`XylemUI.Clipboard`）に替えた。ループの起床の窓は使わない（Issue #928 でオーナーが決定。上の「4a の形」）。窓を開かずに読み書きできることと、持ち主がその窓であることは、`TextEditingPlatformTests` で確かめる
- **ドラッグ＆ドロップ（ウィンドウの段）:** 契約を足さない。OS への持ち出しは `IPointerPlatform.StartExternalDrag`、OS からのドロップは窓の核の `Input`（`IExternalDropTarget`）が受ける（§7「ドラッグ＆ドロップ」）。`DoDragDrop` の間のフレーム（`Win32MessageLoop.RunPendingFrame`、§2.11.1）は Windows のホストの中に残る
- **カーソルとキャプチャ（ウィンドウの段）:** `IPlatformWindow.Pointer`（`IPointerPlatform`、今のまま）。キャプチャは窓ごとである。ポインタの履歴、タッチパッド（DirectManipulation）、タッチキーボードの Windows の型（`IPointerReader`・`ITouchpadViewport`・`ITouchKeyboard`）は Platform.Windows の中にとどまる
- **DPI、倍率、モニタ（ウィンドウの段）:** `IPlatformWindow.ScaleFactor` と、`Resize` が受ける倍率。PerMonitorV2 の宣言は今どおり最初の窓のクラスを登録する所で行う（§6.1.1）。モニタの一覧は、使う機能（行 MW1、行 D6）が来るまで契約に入れない。行 MW1 で、開く時の窓の位置と状態を `WindowOptions` に足す（PR #921 でオーナーが決定、§6.0.1「窓の位置と状態」）。モニタの一覧は足さない
- **OS の設定（アプリの段。文字の描き方はウィンドウの段）:** `IPlatformSettings` と `IPlatformWindow.TextRendering`。Windows の設定のオブジェクト（`Win32PlatformSettings`、sealed）は `Win32PlatformApp` が作る時に読み、ホストのトップレベルの窓が受けた `WM_SETTINGCHANGE` と `WM_SYSCOLORCHANGE`（選択の色）で読み直し（窓は `Win32Window.SettingsMessageReceived` で渡す。`Win32PlatformWindow` が作る時に結び、捨てる時に外す）、値が変わったときだけ、変わった値の印を付けて 1 回知らせる。窓が N 個なら N 回読み直すが、2 つ目からは値が変わらないので知らせない。1 回の同期の描画の間に知らせが 2 つ溜まったら、印を合わせて 1 回にする。ループのメッセージ専用の窓は受け手にできない。メッセージ専用の窓はブロードキャストのメッセージを受けないためである（Microsoft の Window Features の頁の「Message-Only Windows」）。窓の核は、`Connect` で動きを減らす設定と文字の欄の設定を木に渡して知らせを受け始め、`Mount` で言語と 24 時間表示を `WindowLocale` に渡し、知らせの印に従って `Tree.Animations.ReduceMotion`、`Tree.SetTextEditing`、`WindowLocale.Update`（行 LC1）、`WindowLocale.SetUse24HourFormat`（行 LC2）に渡す。根を捨てる（`DisposeRoot`。閉じた時と捨てた時）と知らせを受けなくなる。設定はアプリのもので、窓より長く残るためである。ヘッドレスの設定（`HeadlessSettings`）は `HeadlessOptions` から作り、`HeadlessApp.SetSystemLocales`・`SetUse24HourFormat` が値を変え、変わった時だけすぐ知らせる（同期の描画が無いので `RunOrDefer` を通さない）。前と等しい言語の一覧（タグとその順が同じ）は変わったことにならないので、アプリの `ResolveLocale` も走らない。PR 5 より前は、`SetSystemLocales` を呼ぶたびに走っていた。行 TH1 の OS の見た目（明暗、ハイコントラスト、アクセントの色）も、この 1 つのオブジェクトに足す。文字の描き方は窓ごとで、変わるとホストがレンダラに渡し、窓の核の `TextRenderingChanged` を呼ぶ
  - 読み直す窓（Issue #945 でオーナーが決定）: 行 MW1 までは、設定を読み直すのはホストのトップレベルの窓だけである。窓が 1 つも開いていない間は、何も読み直さない。窓が開いたり閉じたりするのは行 MW1 からなので、それまでは困らない。Avalonia は、プラットフォームが自分で持つ隠れたトップレベルの窓で受ける（`src/Windows/Avalonia.Win32/Win32Platform.cs` 243 行目）
  - 窓を開く時に 1 回読み直す: 設定を読むのは `Win32PlatformApp` を作る時で、`Win32PlatformWindow` が窓のメッセージを `ReadAgain` に結ぶのはその後である。その間に来た `WM_SETTINGCHANGE` は、どの窓にも届かない。そこで `Win32PlatformWindow` は、結んだすぐ後に 1 回 `ReadAgain` を呼ぶ。値が変わっていれば、ほかの読み直しと同じく 1 回知らせる（PR #948 のレビュー）
  - 読んでから入れる: `ReadAgain` は UI スレッドだけが呼べる（`[UiThreadOnly]`。最初にスレッドを確かめる）。4 つの値をすべて読んでから、変わった値を入れる。読む途中で投げたら、どの値も変わらず、何も知らせない（PR #948 のレビュー）
  - 印ごとに渡す: 窓の核は、知らせの印の付いた値を 1 つずつ木に渡す。1 つが投げても残りを渡し、最後に投げる。投げたのが 1 つならその例外を `ExceptionDispatchInfo` で投げ直し、2 つ以上なら `AggregateException` にまとめる。`SynchronousRenderGuard` が溜めたコールバックを流す時と同じ形である（PR #948 のレビュー）
  - 1 つの知らせはバッチにしない（Issue #945 でオーナーが決定）: 言語と 24 時間表示が一緒に変わった知らせでも、`ReactiveRuntime.Batch` でまとめない。ロケールと 24 時間表示の両方を読むエフェクトは、2 つの書き込みの間に 1 回走りうる。2 つの知らせが別だった PR 5 より前と同じである
- **a11y の adapter（ウィンドウの段）:** Windows のホストの中（`Win32Accessibility`）。契約は今の `IAccessibilityBridge`（`NodesChanged`）だけで、ホストは窓の核の木を読み（§4.4.1。読むだけで変えない、§11.6 Invariant 10）、操作を窓の核の `Input` に渡す。旧版の `IPlatform` はアプリの段に置いていた。AccessKit の adapter は窓の `WM_GETOBJECT` に答え、窓を壊す時は provider を先に外すので、窓の後始末に属する。`RootMounted` で、表示中に問い合わせた支援技術に木を出す（今の `StartIfAsked`）
- **ポップアップと 2 つ目の窓:** 契約に入れない。ポップアップは窓の中に描く（§7.3）。別ウィンドウのポップアップは行 P04・P06・P10、2 つ目の窓を作る口は行 MW1 である（§6.0.1）
- **ヘッドレス:** `HeadlessApp` は同じ窓の核を使う。ウィンドウの段は、ヘッドレスの部品（`HeadlessTarget`・`HeadlessScheduler`・`HeadlessPlatform`・`HeadlessIme`）を `IPlatformWindow` にまとめて渡す（Avalonia と GPUI の形の窓の半分）。`HeadlessOptions` から作る OS の設定（`IPlatformSettings`）とクリップボードは、`IPlatformWindow` でなく、窓の核のコンストラクタに渡す。ループはヘッドレスのままにし、`IPlatformApp` は実装しない。`PumpAndSettle` は仮想の時間を進めるので、待ち続ける本物のループと形が合わない（§12.2）

**窓の核（`WindowCore`）が持つもの:** 木（`UiTree`）、根のノード、`WindowFrames`、`WindowInput`、窓のアトラス、ロケールの根の値（`WindowLocale`、行 LC1）と行 TH1 のテーマの根の値、根の関数を呼ぶ `Mount`、最初のフレーム、閉じた時の `DisposeRoot`（木の `FrameNeeded` を外し、`CancelFrame` を呼び、根の Scope を破棄し、画像のキャッシュを放す、§5.0.4）、OS の設定を木に渡すこと。行 PL1 の前は、`DesktopWindow` と `HeadlessApp` が `Mount` をほぼ同じコードで 2 つ持ち、根の値も 2 か所で置いていた（1 つ目の実装の PR で窓の核に移した）。窓の核は Core に置くので、`XylemUI.Testing` は `XylemUI.Desktop` を参照しなくてよい（Core の internal は IVT で見えている）。

**ホストが持つもの:** OS の窓、レンダラとその時計、IME、a11y の adapter、クリップボード、OS の設定、フォントの提供者と、それぞれを作る順と壊す順である。壊す順は行 PL1 の前の `DesktopWindow.Dispose` のとおり（4a の `Win32PlatformWindow.Dispose`）で、TSF は窓を壊す前に放し、a11y の provider を先に外し、ループはレンダラが待機オブジェクトを閉じる前に時計を待たなくなる。

**作る順（`XylemApp.Run`）:** 行 PL1 の前の `XylemApp.Run` と `DesktopWindow` のコンストラクタの順を保つ。ただし窓を見せるのは、最初のフレームを Present した後である（Issue #907 でオーナーが決定）。手順 4〜7 は `XylemApp.OpenWindow` で、本物の窓のテストも通る（4a）。§2.13「ウィンドウ」はここを指す。

1. 既定のキーの行を確かめ（§7「既定のキーと動作」）、呼んだスレッドを UI スレッドにする
2. 登録されたホストから `IPlatformApp` を作る。ホストはディスパッチャを作って `UiDispatcher.Current` と `SynchronizationContext` に置き（窓の根の関数が作る要素の画像のデコードが、その文脈に戻るため、§5.0.4）、Windows では OLE を初期化する
3. `IPlatformApp.Fonts` から UI スレッドに 1 つの `TextContext` を作る
4. 窓の核を作る（木と根のノード）
5. `IPlatformApp.OpenWindow` で、隠した窓を作る。Windows のホストは、窓、a11y の provider、レンダラ、時計、IME（TSF）の順に作る。隠した窓も、クライアント領域の大きさと、置かれたモニタの倍率を持つので、レンダラはその大きさで作る。IME は `Connect` が `TextInput` を読む前に要るので、ここで作る（4a。行 PL1 の前の `DesktopWindow` は、フレームと入力を作った後に作っていた）
6. 窓の核の `Connect` で、窓の描き先とスケジューラから `WindowFrames` を、`IPointerPlatform` から `WindowInput` を作り、今の可視性・活性化・設定の値を渡す。続けて `IPlatformWindow.Attach` で知らせをつなぐ
7. `Mount` で根の関数を呼び、最初のフレームを窓の大きさで描く。大きさは論理画素で、Windows のホストは `ClientSize` を `ScaleFactor` で割って渡す（行 PL1 の前の `DesktopWindow` と同じ）。`HeadlessApp` は `HeadlessOptions` の `Width`・`Height`・`Scale` を今と同じく割らずに渡すので、丸めは入らない。根の包みは、根の関数を呼ぶ間に、題名の棒と根の箱の背景を窓の表面に知らせる（§13.2「題名の棒」と「根の箱」）。最初のフレームは `Mount` の中で走り、その背景で描いて Present する。`RootMounted` で a11y に木を出し、`IPlatformWindow.Show` で窓を見せる（Windows は `ShowWindow` の `SW_SHOW`）。窓は、題名の棒と最初のフレームを持って見える。Flutter の Windows のテンプレートも、最初のフレームの後に窓を見せる（`packages/flutter_tools/templates/app/windows.tmpl/runner/flutter_window.cpp` の `SetNextFrameCallback` が `Show()` を呼ぶ）。Flutter のフレームは engine のスレッドで描くので、コールバックを待つ。ここの最初のフレームは `Mount` の中で同期に描くので、ループの回を待たずに見せる。そのため、根の関数か最初のフレームが投げれば、窓の核を捨てて（窓も壊れる）例外が呼び手に届き、隠れたままの窓は残らない。見せる時に、知らせはもうつながっている。活性化は `WindowInput` に届き、見せる時の大きさの変更（プロセスの最初の `ShowWindow` は、起動した側が渡した表示の指定を使う。最大化など）は、同期のリサイズの経路で描く（§2.11.1）。`HeadlessApp` は `XylemApp.OpenWindow` を通らず、ヘッドレスの窓は初めから見えているので、`Show` は何もしない
8. `IPlatformApp.Run` でループを回す。窓が閉じたら窓の核の `Closed` で数を減らし、0 になったら `Quit` を呼ぶ。ループを抜けたら、窓の核（窓を含む）、`TextContext`、ホストの順に捨てる。行 MW1 で、2 の後にアプリの根の Scope を作り、数え方を終わり方のモードに従わせ、ループを抜けた後に窓の核より先にアプリの根を破棄する（§6.0.1）

**ホストの選び方:** ビルド時に RID で選ぶ（§2.9.1）。`XylemUI.Desktop` はどのホストも参照せず、`net10.0` になる。アプリは RID（`win-x64` など。RID が無い `dotnet run` ではビルドする OS）に合うホストを参照する。リポジトリの中では、`XylemApp.Run` だけで起動するサンプル（Counter・Todo）が、`samples/PlatformHost.targets` で RID を条件にホストを参照する。Windows のホストの型を直に使うプロジェクト（HelloText・HelloWindow・`benchmarks/XylemUI.E2E`・Windows のテスト）は Windows の TFM のままで、ホストを条件なしに参照する。条件にすると、ホストの無いビルドで自分のコードが型を失うためである（実装の PR 7、Issue #968）。パッケージでどう参照させるかは決めておらず、行 C0 で決める。`XylemUI.Desktop` の `buildTransitive` の targets が RID ごとの `PackageReference` を足す形は、確かではない。NuGet の restore は、パッケージの中の targets を読む前に走るので、その targets が足す参照は、同じ restore では取り込まれない。restore の依存の図は RID ごとに別になるので、RID を変えたビルドでも同じ形で取り込めるかを、確かめる必要がある。ホストのアセンブリは `[assembly: XylemUI.PlatformHost(typeof(Win32Host))]` で自分を名乗り、アプリの Source Generator が作るモジュールの初期化子が、既定のキーの行（`[assembly: DefaultKeyBindings]`、§7）と同じ形でホストを登録する。Generator は、アプリが参照するすべてのアセンブリの `PlatformHost` を、間接に参照するものまで読む（ビルドは推移的な参照もすべてコンパイラに渡す）。たとえば、`XylemUI.Testing.D3D11` を参照するテストの実行ファイルは、それが参照する Platform.Windows のホストを登録する。パッケージのアプリがホストをどう参照するかは、上のとおり行 C0 で決める。属性が名指すのは、ジェネリックでない公開の静的クラスで、`public static void Register()` を持つ。初期化子はそれを呼び、`Register` は Core の internal の `PlatformHostRegistry.Factory` に `Win32PlatformApp` を作る関数を置く（名前は PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定）。`[assembly: DefaultKeyBindings]` の型が `public static void AddDefaults(Keymap)` を持つのと同じ形である（`ActionTableGenerator` の診断 `NoAddDefaults`、XYLEM007）。リフレクションは使わない。Source Generator は、同じ形で 2 つの誤りを診断のエラーにする（PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定）。1 つのアプリが参照するアセンブリに `PlatformHost` が 2 つあるとき（XYLEM008。どのホストも登録しない）と、属性が名指す型に `public static void Register()` が無いとき（XYLEM009。そのホストは登録しない）である。ID は、今の Generator の最後（XYLEM007）の次から取る。ホストが登録されていなければ、`XylemApp.Run` は RID を名指しした `InvalidOperationException` を投げる。Windows のホストは `XylemUI.Platform.Windows` に置き、Platform.Windows が `XylemUI.Rendering.D3D11` を参照する。V1d の「Platform は Rendering を参照しない」（§2.13「ウィンドウ」）を改める。

**比べたもの（Flutter 3.47.8、Avalonia 12.1.4、GPUI（zed v1.25.3））:** 3 つとも、アプリの段の物と窓の段の物の 2 段を持ち、どちらも動的な呼び出し（仮想関数、インターフェース、`Box<dyn …>`）で呼ぶ。

- GPUI: アプリの段は `Platform`（`crates/gpui/src/platform.rs` 363 行目）で、`text_system`（366 行目）、`run`・`quit`（368・369 行目）、窓を返す `open_window`（416〜420 行目）、クリップボード（573・574 行目）、OS の見た目 `window_appearance`（423 行目）を持つ。窓の段は `PlatformWindow`（1193 行目）で、フレームの要求 `on_request_frame`（1257 行目）、入力 `on_input`（1258 行目）、大きさと倍率を一緒に渡す `on_resize`（1265 行目）、IME の `set_input_handler`（1225 行目）、描く `draw`（1276 行目）を持つ。core は窓を `Box<dyn PlatformWindow>` で持つ（`crates/gpui/src/window.rs` 1220 行目）。Windows ではレンダラが窓の状態の欄にあり（`crates/gpui_windows/src/window.rs` 67 行目、作るのは 145 行目）、`draw` はそれに渡す（1036〜1042 行目）。`WM_SIZE` ではレンダラの大きさを変えてから、論理の大きさと倍率で core の resize を呼ぶ（`crates/gpui_windows/src/events.rs` 256〜277 行目）。ここの `Resize` と同じ形である。vsync のスレッドは 1 つで、すべての窓を無効にする（`crates/gpui_windows/src/platform.rs` 479〜493 行目）。契約は窓ごと、Windows の実装は 1 つ、というここの形に当たる。ホストはビルド時に OS で選ぶ（`crates/gpui_platform/Cargo.toml` 50〜51 行目、`crates/gpui_platform/src/gpui_platform.rs` 67〜79 行目）。テストは `Platform` と `PlatformWindow` とディスパッチャを差し替える（`crates/gpui/src/platform/test/platform.rs` 430 行目、`test/window.rs` 308 行目、`test/dispatcher.rs` 114 行目）
- Avalonia: Windows のプラットフォームが、アプリの段の物を登録する（`src/Windows/Avalonia.Win32/Win32Platform.cs` 93〜113 行目。クリップボードは 93・94 行目、OS の設定 `IPlatformSettings` は 97 行目、窓を作る `IWindowingPlatform` は 100 行目）。描く時計も 1 つである（同 88 行目の `IRenderTimer`）。窓は `IWindowingPlatform.CreateWindow` で作る（`src/Avalonia.Controls/Platform/IWindowingPlatform.cs` 9 行目）。IME は窓ごとの機能で（`src/Windows/Avalonia.Win32/WindowImpl.cs` 340・347 行目）、クリップボードは窓ごとの機能としても引ける（同 362 行目）。OS の設定はアプリの段の 1 つの物で、色が変わると知らせる（`src/Avalonia.Base/Platform/IPlatformSettings.cs` 13〜54 行目）。ループは `IControlledDispatcherImpl.RunLoop`（`src/Avalonia.Base/Threading/IDispatcherImpl.cs` 42 行目）、起床は `Signal`（同 15 行目）で、プラットフォームが差し込む（`Win32Platform.cs` 86 行目）。ヘッドレスは `IWindowingPlatform` の実装を差し替える（`src/Headless/Avalonia.Headless/AvaloniaHeadlessPlatform.cs` 17・55 行目、`HeadlessWindowImpl.cs` 18 行目）
- Flutter（Windows の embedder）: 窓の段は、窓へ向かう `WindowBindingHandler`（`engine/src/flutter/shell/platform/windows/window_binding_handler.h` 41 行目。`GetWindowHandle` 50 行目、`GetDpiScale` 53 行目、IME の位置の `OnCursorRectUpdated` 59 行目）と、窓から来る `WindowBindingHandlerDelegate`（`window_binding_handler_delegate.h` 18 行目。`OnWindowSizeChanged` 28 行目、`OnPointerMove` 36 行目、`OnKey` 93 行目、`OnComposeChange` 132 行目）の 2 つである。文字の入力、設定、クリップボード、カーソル、a11y は engine に 1 つずつある（`flutter_windows_engine.h` 487・490・477・474・471 行目）。platform のタスクの runner を UI の runner にも使い（`flutter_windows_engine.cc` 352〜373 行目）、vsync の要求は engine に 1 つである（415〜418 行目）。同期のリサイズでは、platform のスレッドは `WM_SIZE` から戻らず、新しい大きさのフレームが出るまで（またはタイムアウトまで）、task runner を `PollOnce` で回しながら待つ（`flutter_windows_view.cc` 238 行目で `kResizeStarted` にし、248〜258 行目の繰り返しで待つ）
- ここと違う所: IME と a11y を窓の段に置くのは Avalonia（IME）と GPUI（IME）と同じで、engine に 1 つ置く Flutter と違う。TSF と AccessKit の adapter は窓に結び付くためである。文字の描き方を窓の段に置くのはここだけで、モニタごとに読むためである（3 つとも、OS の設定はアプリの段だけに置く）。ホストを実行時に OS で選ぶ形（Avalonia、`src/Avalonia.Desktop/AppBuilderDesktopExtensions.cs` 20〜33 行目）は採らない（`docs/design-decisions.md`「プラットフォームの契約」）

**測ること（実装の PR）:** 契約にする前と後を、`.cursor/rules/bench.mdc` のとおり、同じ機械で NativeAOT Release の 2 つのビルドを交互に、3 回以上ずつ測る。フレームの道で契約を通る呼び出しは、今もインターフェースかデリゲートの呼び出しで、フレームか OS の知らせ 1 つに 1 回である（`RequestFrame`、`Draw`・`Present`、`FramePresented`、`UpdateGestures`、ポインタの知らせ）。新しく増えるのは窓の核への 1 段の呼び出しだけで、それも測る。

- 起動: `XylemUI.E2E app-startup <counter>/Counter.exe --at 20,40` と `app-startup <todo>/Todo.exe --at 24,60 --idle`（起動から中身が画面に出るまで、何もしていない時の CPU・working set・private bytes、`docs/benchmarks/v1d-components.md`、`v3c-todo.md`）。4b が製品のコードに足すのは、E2E だけが使う internal の口（`Win32PlatformApp.WrapTarget` と、それを受ける `Win32PlatformWindow` の引数）だけである。口を使わなければ、描き先は今までどおりレンダラ 1 つで、フレームの経路に呼び出しも割り当ても増えない。そのため、`main` との比べは同じ経路の対照になる。契約にする前と後は、PL1 の前（6ad46ae）のビルドとも比べる（Issue #933 でオーナーが決定）
- フレーム: `frames 600 --tree`（フレームの間隔、Present から表示まで、取りこぼし、タイムアウトで回したフレーム）
- 入力の遅延: `input-latency --app <dir>/XylemUI.E2E.exe --app-args "app --tree"`（ホストを通る道）と `--app-args "app"`（`docs/benchmarks/r3-late-start.md`。木の無い対照で、PL1 の前のビルドとも比べる。Issue #933 でオーナーが決定）、`event-latency`（ワーカーの投函から Present まで。起床の経路）
- リサイズ: `frames 600 --tree --resizes 100` と `--resizes-late N`（§2.11「待たずに出した Present」）は、窓の核の `Resize` を直に呼ぶ（`TreeScene.PresentOnResizePath`）ので、`WM_SIZE` とスワップチェーンの大きさの変更を通らない。前の数と比べるため、この形を残す。ホストの `WM_SIZE` の経路（`Win32PlatformWindow` の `Render`）は、新しい場面 `wm-size [frames] --resizes N`・`--resizes-late N` で測る。ホストの窓に `SetWindowPos` で大きさを変え、`WM_SIZE` から Present の終わりまで（`wm_size_to_present_ms`）と、その内訳を測る（Issue #933 でオーナーが決定）。`WM_SIZE` から Draw の始まりまで（`wm_size_to_draw_ms`）の中身は 4b では分けておらず、行 M1c（Issue #947）で測る。`wm_size_to_present_ms` には、窓の核の `Resize` が走らせる a11y の段も入り、`a11y_ms` としては出ない

E2E の場面とホスト（4b、Issue #933 でオーナーが決定）:

- **木の場面:** `frames --tree`（`--hover`・`--scroll`・`--list` を含む）、`wm-size`、`app --tree` は、Windows のホストを通る。`Win32PlatformApp.OpenWindow` で窓を開き、窓の核（`WindowCore`）の `Connect` と `Attach` でつなぐ。木・`WindowFrames`・`WindowInput`・スケジューラは窓の核とループのもので、Present をスケジューラに知らせるのは `WindowFrames` である。フレームを回すのは今までどおり場面のコールバックで、前の数と比べられる。時間は、ホストが窓の核に渡す描き先を包む internal の口（`Win32PlatformApp.WrapTarget`）で測る。場面は根の関数を `Mount` せず、箱を窓の核の根のノードの下に置き、`Mount` の最後と同じく `CancelFrame` の後に同期のリサイズの経路で最初のフレームを描く
- **木の無い場面:** `frames`（木なし）、`frames-heavy`、`app`（木なし）、`startup`、`idle`、`event-latency` は、M1a で他のフレームワークと比べる場面なので、直の窓（`Win32Window` と `D3D11Renderer`）のまま残す。`image-play`（行 IM1）も直の窓のまま残す
- **窓を開く順:** ホストの窓は隠して開き、モニタに置いてから見せ、その後に窓の核をつなぐ。見えている窓を動かすと起動が遅れるため（`.cursor/rules/bench.mdc`）である。レンダラが窓を見せる前にできるのはアプリと同じだが、アプリは最初のフレームの後に見せ（Issue #907）、場面は窓の核をつなぐ前に見せる。`app --tree` の起動は 4b では比べない
- **スレッド:** ホストは OLE を UI スレッドで初期化し、MTA のスレッドでは投げる。ホストを通す場面だけを、COM の STA の新しいスレッドで回す。E2E の `Main` に `[STAThread]` は付けず、ほかの場面のスレッドの状態を変えない
- **証拠:** `frames --tree` の出力に `host`・`presents`・`frames_not_presented`・`main_builds`・`text_input`・`accessibility_tree`・`a11y_ms`（a11y の段を場面がフレームの前に走らせ、別に測る）・`uia_provider`・`os_pointer`・`layout_width`・`layout_height` を足す。`build_ms` は、a11y の段を含まない点で main の直の窓の時と同じ意味である。ただし、ホストを通すと窓の核は常に `WindowInput` を持つので、`RunFrame` の `UpdateGestures`・`AdvanceFlings`・`AdvanceDragScroll` が `build_ms` に入る（main の直の窓には無い）。環境変数 `XYLEMUI_E2E_NO_UIA=1` は UIA の提供をやめ、a11y の段の費用を比べるのに使う。`XYLEMUI_E2E_NO_OS_POINTER=1` は OS のマウスのメッセージを窓の核に渡さず、ホバーの場面の動きが OS のポインタに乱されないかを比べるのに使う。2 つは出力の `uia_provider` と `os_pointer` に読み返す。`--hover` では `hover_misses`（動きの点で窓の当たりの判定が返すノードがホバーされなかった回）と `hover_on_other_box`（その点が狙った箱でなく、上に重なる後ろの箱のものだった回）と `hover_other_box_index`（その後ろの箱の番号）を足す。PR #943 の計測では、窓の論理サイズが 798 × 599 で、674 番の箱が 1 番の箱の中心を覆い、600 回の動きのうち 300 回が別の箱に当たった。main の時からそうで、場面を直すかは行 M1c（Issue #947）で決める。`wm-size` は 1 回ごとに、`WM_SIZE` が 1 回来て Present が 1 回あり、レンダラが新しい大きさになったことを確かめ、外れたら投げる。`wm-size` の `--resizes` と `--resizes-late` は偶数に限る（1 回ごとに 2 つの大きさを行き来するので、奇数だと後のフレームが大きい方のまま走り、`frames --tree` と比べられない）。`--resizes-late` は、300 フレームの後に遅い描き始めを待つフレームが無ければ 1 回も走らないので、走らなかった時は投げる（PR #943 のレビュー）
- **固定:** 論理プロセッサ 2 に固定し優先度を高くするのは、プロセスの中で完結する場面（`frames`、`wm-size`、`event-latency`）だけである。子のアプリと PresentMon を起こす `input-latency` と `app-startup` は、固定が子に受け継がれてコアを取り合うので、固定しない
- Zero-Alloc のテスト（§11.3）の数が変わらないこと
- Counter と Todo の NativeAOT の発行で、警告が 0 であることと、実行ファイルの大きさを main と比べること（`.cursor/rules/aot.mdc`）。増えたら map ファイルで理由を書く

**テスト（§12.1 の層）:**

- 層 2（`XylemUI.Core.Tests`）: 偽の `IPlatformWindow` と設定で、窓の核の `Mount`、最初のフレーム、閉じた時の後始末、設定の知らせ 1 回で木の値が変わることを、すべての OS で確かめる。`CurrentDispatcher` の物を作り、置く前は投げること、`Exchange` が前の値を返すことも確かめる（静的な `Current` は使わない。§2.12）
- 層 5（`XylemUI.Desktop.Tests`）: `HeadlessApp` が窓の核を通ってもゴールデンと振る舞いが変わらないこと。本物の窓（WARP）のテストは Windows のホストを通す
- `XylemUI.Platform.Windows.Tests`（本物の窓）: ホストを作ると OLE を初期化し、`UiDispatcher.Current` と `SynchronizationContext` を置き、捨てると戻すこと（2 回捨てても 2 回目は何もしないこと、ほかのスレッドから捨てると投げて何も変えないこと）。`Run` が `Quit` の値を返すこと、ワーカーからの `Wake` で待っているループが起きること。「ループの開始前の `Wake` は何もしない」はテストしない。起床の窓は最初に `Run` した時に作られ、テストのプロセスが終わるまで残るので、前のテストがループを回した後では、開始前の状態を作れないためである（PR #926 でオーナーが決定）。新しいプロセスで確かめるなら、E2E がすでに使っている、自分を別のプロセスで起こす形（`External`・`Startup`）か、このテストだけを持つテストのプロジェクト（xUnit v3 はテストのアセンブリごとにプロセスを分ける）を使う。どちらにするかは後で決める。2 つ目の `OpenWindow` が投げること、メッセージ専用の窓を持ち主にしたクリップボードの読み書き、`WM_SETTINGCHANGE` 1 つで設定の知らせが 1 回であること、壊す順
- `XylemUI.Generators.Tests`: `PlatformHost` を持つアセンブリを 1 つ参照するアプリで、生成した初期化子がその型の `Register()` を呼ぶこと。2 つ参照するアプリで XYLEM008 が出て、初期化子がどのホストも登録しないこと。`Register` の無い型を名指すホストで XYLEM009 が出ること。既定のキーの行の診断（XYLEM007）のテストと同じ形で書く

**機能ごとのサポート状況マトリクス（例、実装時に全項目を埋める）**

| 機能                               | Windows                                              | macOS               | Linux(Wayland)                              | Linux(X11)                      |
| ---------------------------------- | ---------------------------------------------------- | ------------------- | ------------------------------------------- | ------------------------------- |
| カスタムタイトルバー               | Supported（§8.8のDWM API）                           | Supported           | Best effort（コンポジタ依存）               | Supported                       |
| システムトレイ                     | Supported                                            | Supported           | Requires compositor support（§8.6）         | Supported                       |
| ファイルダイアログ                 | Supported                                            | Supported           | Requires portal（xdg-desktop-portal）       | Best effort                     |
| Fractional Scaling                 | Supported(Per-Monitor DPI v2)                        | N/A(2x固定)         | Supported(`wp_fractional_scale_v1`、§6.1.1) | Unsupported（整数スケールのみ） |
| ウィンドウ背景 Mica                | Supported（Windows 11 22H2+、§13.2）。それ以前は単色 | Unsupported（単色） | Unsupported（単色）                         | Unsupported（単色）             |
| 別ウィンドウのポップアップ（§7.3） | v1.0 で Supported                                    | v1.0（P06）         | v1.0（P04・P05）                            | v1.0（P04・P05）                |

### 6.0.1 複数ウィンドウ（行 MW1）

1 つのアプリが、一番上の窓をいくつも開き、窓に持ち主のある窓（浮いたパネルなど）を付けられるようにする。UI スレッドは 1 つで、リアクティブのグラフは全ウィンドウで共有する（Grill の 4 巡目でオーナーが決定、Issue #868）。§6.0 の契約（行 PL1）の上に載せ、Windows のホストだけを書く。今のコードは、窓が開いている間の 2 つ目の `IPlatformApp.OpenWindow` を投げる（§6.0「形の決まったこと」）。この節はその口を開ける形を決める。

Grill の答えから直接は決まらなかった 9 点（下の MW1-a〜MW1-i）は、設計の PR のレビューで、推奨の形をオーナーが選んだ（PR #921 でオーナーが決定）。その答えでも決まらなかった 3 点（窓の位置の単位、開いた後の位置と状態を読む口と全画面、アプリの段の動作の `can`）も、推奨の形をオーナーが選んだ（PR #921 でオーナーが決定）。持ち主のある窓の位置を読む口も、その後にオーナーが決めた（下の「窓の位置と状態」）。

**決まったこと（Grill の 8 巡目でオーナーが決定、Issue #914）:**

- **Scope の持ち主（Q25）:** 一番上の窓の根の Scope は、すべての一番上の窓の上にある 1 つのアプリの根の Scope の子にする。持ち主のある窓（ダイアログ、浮いたパネル、窓のポップアップ）の根は、開いた側の Scope の子にする。アプリの `Provide` はアプリの根に置き、ロケールと OS の見た目は今どおり窓の根で置く（行 LC1・TH1）
  - Q25 の言葉の読み方: Q25 は「持ち主のある窓」に、ダイアログ、浮いたパネル、窓のポップアップを並べる。決まったのは Scope の親（開いた側の Scope の子）で、この 3 つはどれもそれに従う。ただし、作り方は 3 つで違う。浮いたパネルは、この節の `Window` の要素（自分の窓の核と木を持つ窓）である。窓のポップアップ（行 P10）は、§7.3 のとおり持ち主の窓の木の中の根で、別の HWND に描くだけで、窓の核を持たない。ダイアログを別の窓に出すかは、行 B7 の Grill の問いである（MW1-g）
- **D3D11 のデバイス（Q26）:** プロセスで 1 つにし、スワップチェーンを窓ごとに持つ。デバイスの喪失（行 R1）は全ウィンドウに効く。グリフアトラスを共有するかは、測ってから決める（下の「グリフアトラス」）
- **開く API（Q27）:** 一番上の窓は命令で開く（`XylemApp.OpenWindow` が `WindowHandle` を返し、`Close()`・取り消せる `Closing`・`Closed` を持つ）。持ち主のある窓は `Popup` と同じ形の宣言する要素（`Window(Signal<bool> isOpen, …)`）で開く。持ち主を閉じると、持ち主のある窓を先に閉じる。どちらも UI スレッドだけから呼べる
- **アプリが終わる時（Q28）:** モード（最後のウィンドウを閉じた時・明示だけ）で選ぶ。既定は macOS で明示、ほかで最後のウィンドウ。macOS の実装は行 P06 だが、API は今入れる（§10.4）
- **窓のポップアップの a11y（Q29）:** 別の窓に出したポップアップの節は、今どおり持ち主の窓の AccessKit の木に入れる
- **窓をまたぐドラッグ（Q30）:** DD1 のドラッグ（今は窓ごとに 1 つ）を、アプリの段に移し、窓をまたいで動けるようにする
- **ヘッドレス（Q31）:** `HeadlessApp` に、窓の一覧（`app.Windows`）、コードから開く・閉じる、窓の間のフォーカスの移動を足す

#### Scope の持ち主とアプリの根

```mermaid
flowchart TD
    App["アプリの根の Scope（XylemApp.Run が作る）"]
    A["窓 A の根の Scope（OpenWindow）"]
    B["窓 B の根の Scope（A のハンドラから OpenWindow）"]
    AL["窓 A の根の値: ロケール・OS の見た目・テーマの包み"]
    AH["A のボタンのハンドラの Scope"]
    C["持ち主のある窓 C の根の Scope（A の中の Window 要素）"]
    P["A のポップアップの Scope（§7.3）"]
    App --> A
    App --> B
    A --> AL
    AL --> AH
    AL --> C
    AL --> P
```

- **アプリの根:** `XylemApp.Run` が、最初の窓を開く前に、親の無い Scope を 1 つ作る。ループを抜けた後、窓の核とホストを捨てる前に破棄する。アプリの根の中で作った Effect と後始末は、そこで消える。`HeadlessApp` も、最初の窓の前に同じ形で作り、`DisposeAsync` で破棄する
- **一番上の窓:** `OpenWindow` を呼んだ所がどこでも（ほかの窓のボタンのハンドラの中でも）、根の Scope はアプリの根の子にする。今の `WindowCore.Mount` は `Scope.Create` で根を作るので、呼んだ時の今の Scope の子になる（`src/XylemUI.Core/Platform/WindowCore.cs` 179〜202 行目）。ハンドラの Scope の子にすると、そのハンドラを登録した部分が `Show` で作り直されたときに、開いた窓まで消える。窓の核は `Mount` の間だけ今の Scope をアプリの根に替える
- **持ち主のある窓:** `Window` の要素を作った時の今の Scope の子に、窓の Scope を作る。`PopupBlock.Create` がポップアップの Scope を作るのと同じ形である（§2.13「ポップアップの中身は、宣言した場所の値を引く」）。開いた側の Scope が破棄されれば、窓も閉じる
- **値の引き方:** Reactive Context の値は、Scope を作る時に親のリストの頭を写す（§2.13「値の置き場所」）。アプリの根に置いた値は、その後に作ったすべての窓が引ける。窓を作った後にアプリの根へ値を足しても、その窓の Scope には届かない。そこで、アプリの根に値を置けるのは、最初の窓を開く前だけにする（下の `XylemApp.Provide`）
- **親の無い Scope の印:** §2.13「引ける所」は、ウィンドウの根の Scope を「親を持たない正しい使い方」として、属する所の無い Effect の Scope と印で見分ける。行 MW1 からは、親を持たない正しい Scope はアプリの根になり、窓の根は親を持つ。印はアプリの根に付ける
- **ロケールと OS の見た目:** 一番上の窓は、今どおり根でロケールと OS の見た目を置き、テーマの包み（§13.2「テーマの鍵」）を通す。窓ごとに `WindowOptions.ResolveLocale` で解決し、窓ごとに `FluentTheme.RequestForWindow` でテーマを求められる。アプリの根に置いた値は、窓の根の値より遠いので、同じ鍵なら窓の根の値が勝つ（§2.13「近い方が勝つ」）
- **テーマの根の包み（行 TH1、§13.2「根で置くもの」）:** 包むのは窓の核の `Mount` で、窓ごとに 1 回である。デスクトップでは、`XylemApp.Run` の最初の窓だけでなく、`XylemApp.OpenWindow` で開いた一番上の窓と、`Window` の要素で開いた持ち主のある窓のどれも、`WindowRoot.SetWrapper` で置かれた包みで根の関数を包む。ヘッドレスでは、`StartAsync` の窓、`app.OpenWindow` の窓、アプリのコードが開いた窓のどれも、`HeadlessOptions.RootWrapper` で包む。どの窓も、根で自分の `WindowSurface.Current`（§13.2「根の箱」）を置く。テスト（層 5）: `RootWrapper` を渡したヘッドレスのアプリで、`app.OpenWindow` の窓と `Window` の要素の窓のどちらも包まれ、その窓の `WindowSurface` に背景の色が届き、持ち主の窓の値は変わらないこと
- **持ち主のある窓のロケールとテーマ（MW1-a、PR #921 でオーナーが決定）:** 持ち主のある窓の根では、ロケールを置き直さず、開いた側の値を受け継ぐ。部分木を `Localization.Provide` で包んだ所から開いたダイアログは、その部分木のロケールで出る（ポップアップと同じ）。OS の見た目のシグナルも受け継ぐ。テーマの包みは窓の背景と題名の棒を持つので通すが、窓のテーマの既定は、持ち主の窓が `RequestForWindow` で求めたテーマにする。Q25 の「ロケールと OS の見た目は窓の根で置く」は、一番上の窓のことである。持ち主のある窓が開いた側を受け継ぐのは、ポップアップと同じ理由で、置き直すと、フランス語の部分木から開いたダイアログが窓のロケールで出る
  - 窓そのものの鍵は受け継がない: 窓の背景と題名の棒をホストに知らせる `WindowSurface.Current`（§13.2「根の箱」）は窓ごとの物なので、持ち主のある窓の根でも必ず置き直す。受け継ぐと、持ち主のある窓のテーマの包みが持ち主の窓の背景を塗り替える。テーマの包みが窓ごとに作る、求めたテーマの Signal（§13.2「窓のテーマ」）も、持ち主のある窓の根で作り直し、その初めの値を持ち主の窓の値にする。ヘッドレスでは `HeadlessOptions.RootWrapper` が持ち主のある窓の根も包む

**アプリの根に値を置く口（MW1-b、PR #921 でオーナーが決定）:** `Context<T>.Provide` は本体を包んで要素を返す形だけで（§2.13「置き方は、本体を包む形だけ」）、アプリの根には包む要素が無い。そこで、アプリの始まりの関数（`XylemApp.Run(Action start, …)`）の中でだけ呼べる `XylemApp.Provide(key, value)` を足す。始まりの関数は、アプリの根の Scope の中で、どの窓よりも前に走る。窓を開いた後か、始まりの関数の外で呼ぶと `InvalidOperationException` を投げる。この縛りで、書く順で結果が変わる問題（文として書く形を §2.13 が退けた理由）は起きない。GPUI のアプリ全体の値（`globals_by_type`、zed v1.25.3 の `crates/gpui/src/app.rs` 871 行目）と Avalonia の `Application` の資源に当たる。

#### API

```csharp
// XylemUI.Desktop
public static class XylemApp
{
    [UiThreadOnly] public static int Run(Func<Element> root, WindowOptions? options = null, AppOptions? app = null);  // Run(() => OpenWindow(root, options), app)
    [UiThreadOnly] public static int Run(Action start, AppOptions? app = null);   // MW1-b。start はアプリの根の Scope の中で、ループの前に走る
    [UiThreadOnly] public static WindowHandle OpenWindow(Func<Element> root, WindowOptions? options = null);
    [UiThreadOnly] public static IReadOnlyList<WindowHandle> Windows { get; }     // 開いている一番上の窓。開いた順
    [UiThreadOnly] public static bool Quit(int exitCode = 0);                      // MW1-e。下の「アプリが終わる時」
    [UiThreadOnly] public static void Provide<T>(Context<T> key, T value);         // MW1-b。start の中で、最初の窓の前だけ
    [UiThreadOnly] public static void OnAction<TAction>(ActionHandler<TAction> handler, Func<TAction, bool>? can = null)
        where TAction : class, IAction;   // MW1-f。can は行 B1 の OnActionsOf<T> と同じ形（PR #921 でオーナーが決定）。下の「キーとフォーカス」
}

// XylemUI（Core）。XylemUI.Testing の HeadlessApp も使うので、XylemUI.Desktop から Core へ移す
public sealed record WindowOptions(string Title = "XylemUI", float Width = 800, float Height = 600)
{
    public IReadOnlyList<LocaleData> SupportedLocales { get; init; } = [];   // 行 LC2 で要素を LocaleData にした（§4.11「宣言する所」）
    public Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>? ResolveLocale { get; init; }
    public ScreenPoint? Position { get; init; }                        // MW1-h。クライアント領域でなく窓の左上。null は OS の既定（CW_USEDEFAULT）
    public WindowState State { get; init; } = WindowState.Normal;      // MW1-h
}

public enum WindowState : byte { Normal, Maximized, Minimized, FullScreen }   // MW1-h。FullScreen は PR #921 でオーナーが決定

public readonly record struct ScreenPoint(int X, int Y);   // 仮想画面の物理画素（PR #921 でオーナーが決定、下の「窓の位置と状態」）

// 元に戻した時の窓の左上と、元に戻した時のクライアント領域の大きさ（論理画素）と、今の状態
public readonly record struct WindowPlacement(ScreenPoint Position, float Width, float Height, WindowState State);

public sealed record AppOptions
{
    public QuitMode QuitMode { get; init; } = QuitMode.Default;
}

public enum QuitMode : byte
{
    Default,           // macOS は Explicit、ほかは LastWindowClosed
    LastWindowClosed,  // 一番上の窓が 1 つも無くなったら終える
    Explicit,          // XylemApp.Quit でだけ終える
}

public sealed class WindowHandle
{
    [UiThreadOnly] public bool IsOpen { get; }
    [UiThreadOnly] public void Close();      // Closing を上げ、取り消されなければ、持ち主のある窓を先に閉じてから閉じる
    [UiThreadOnly] public void Activate();   // OS の窓を前に出して活性化する
    public event EventHandler<WindowClosingEventArgs>? Closing;   // UI スレッドで上げる。Cancel で取り消す
    public event EventHandler? Closed;                            // 根の Scope を破棄した後
    [UiThreadOnly] public WindowPlacement Placement { get; }      // 開いた後の位置と状態（PR #921 でオーナーが決定）。閉じた後は閉じる直前の値
    public event EventHandler? PlacementChanged;                  // 動かす・大きさを変える・状態を変える操作の終わりに 1 回。UI スレッドで、今の Scope は無い
    [UiThreadOnly] public void SetState(WindowState state);       // 開いた後に状態を変える（PR #921 でオーナーが決定）。今の状態と同じなら OS を呼ばない。閉じた後は何もしない。通常・最大化・全画面にした窓は活性にする。反応の流れの中では流れの後で行う（下の「活性化」の規則）
}

public sealed class WindowClosingEventArgs : EventArgs
{
    public WindowCloseReason Reason { get; }
    public bool Cancel { get; set; }
}

public enum WindowCloseReason : byte
{
    User,           // 閉じるボタン、Alt+F4、タスクバー（WM_CLOSE）
    Code,           // WindowHandle.Close
    OwnerClosing,   // 持ち主の窓が閉じる
    AppQuit,        // XylemApp.Quit
}

// XylemUI（Core）。Elements に足す。持ち主のある窓
[UiThreadOnly] public static Element Window(Signal<bool> isOpen, Func<Element> render, OwnedWindowOptions? options = null);

public sealed record OwnedWindowOptions(string Title = "", float Width = 400, float Height = 300)
{
    public Action<WindowClosingEventArgs>? Closing { get; init; }   // MW1-i。User・OwnerClosing・AppQuit で呼ぶ
    public ScreenPoint? Position { get; init; }                     // MW1-h。null は持ち主の中央
    public Signal<WindowState>? State { get; init; }                // 両方向。開く時の値が初めの状態、null は Normal（PR #921 でオーナーが決定）
    public Action<WindowPlacement>? PlacementChanged { get; init; } // PR #921 でオーナーが決定。下の「窓の位置と状態」
}
```

- **置き場所:** 窓の一覧、アプリの根、終わり方のモード、アプリの段のドラッグは、Core の internal の `AppCore`（窓の核 `WindowCore` と同じ置き方）が持つ。`XylemApp` は `AppCore.Current`（`XylemApp.Run` と `HeadlessApp.StartAsync` が置く）に渡すだけの薄い入口である。`HeadlessApp` で動かすアプリのコードが `XylemApp.OpenWindow` を呼んでも、ヘッドレスの窓が開く。`Window` の要素も `AppCore.Current` で開く。`WindowOptions` は、Core の `Window` の要素と `HeadlessApp` が使えるように、名前空間 `XylemUI` のまま `XylemUI.Desktop` から Core へ移す
- **`AppCore.Current` の置き換えと戻し:** `UiDispatcher.Current`（§2.12「置く所」）と同じく、`XylemApp.Run` と `HeadlessApp.StartAsync` は、走り始めに前の値を取っておいて置き換え、終わる時（`Run` が戻る時、`DisposeAsync`）に前の値へ戻す。`XylemUI.Desktop.Tests` は、ヘッドレスの UI スレッドの仕事の中で本物のループを回し、終わった後もそのヘッドレスのアプリを使う（今の `XylemApp.cs` 48〜51 行目のコメントの場面）。戻さないと、その後の `XylemApp.OpenWindow` が終わった本物のアプリへ行く。テスト（層 5）: `HeadlessApp` の中で `XylemApp.Run` を回して戻った後、`XylemApp.Windows` がヘッドレスの窓を返すこと
- **スレッド（§2.12）:** どの入口も `UiThread.VerifyAccess` で UI スレッドを確かめ、`[UiThreadOnly]` を付ける（アナライザー XYLEM100 が、ワーカーのラムダからの呼び出しを知らせる）。ワーカーから窓を開くには、`IUiDispatcher.Post` で UI スレッドへ渡す。`Closing` と `Closed` は UI スレッドで上げる。ハンドラはアプリのコールバックなので、同期の描画の間は `SynchronousRenderGuard.RunOrDefer`（§2.11.1）を通す
- **`Closing` と `Closed` の中の Scope:** `WindowHandle` の 2 つのイベントは C# のイベントで、登録した時の Scope を覚えないので、今の Scope の無い所で上げる。中で `Context<T>.Use` を呼ぶと、§2.13「引ける所」のとおり `InvalidOperationException` になる。使う値は、登録する前に引いて変数に取る。`OwnedWindowOptions.Closing` は、`Window` の要素を作った時の今の Scope を覚え、その中で呼ぶ（ノードのハンドラと同じ、§2.13「ハンドラを動かす Scope」）。その Scope は窓が開いている間は生きている。テスト（層 5）: `WindowHandle.Closing` の中の `Use` が投げること、`OwnedWindowOptions.Closing` の中の `Use` が開いた側の値を返すこと
- **`OpenWindow` がすること:** 根の関数を呼び、最初のフレームを描いてから戻る（今の `Mount` と同じ）。GPUI の `open_window` も、返す前に 1 回描く（`crates/gpui/src/app.rs` 1516〜1521 行目）。窓のハンドラ、Effect、ほかの窓の根の関数の中からも呼べる。Computed の計算の中では、ほかの Scope の操作と同じく `InvalidOperationException` を投げる
- **フレームの中の `OpenWindow`:** ほかの窓のフレーム（`WindowFrames.RunFrame` の中、Effect が流れる段を含む）か同期の描画（`SynchronousRenderGuard` の中）の間に呼ばれた `OpenWindow` と `Window` の要素は、窓を作り、根の関数を呼んで木を作るが、最初のフレームはその場で描かず、新しい窓のスケジューラに頼んで戻る。フレームの中でもう 1 つの窓のフレームを回すと、`GlyphAtlas`・`TextContext` の作業の配列（UI スレッドに 1 つ、§3.2）と a11y の段が入れ子になるためである。最初のフレームは、走っているフレームが戻った後のループで回る。テスト（層 5）: 窓 A のフレームの中で流れる Effect が窓 B を開くと、B の最初のフレームが A のフレームの後に回り、`RunFrame` が入れ子にならないこと（入れ子の深さを数える）
- **アプリが走っていない時（MW1-c、PR #921 でオーナーが決定）:** `XylemApp.Run` の外（`Main` の中で `Run` より前、`Run` が戻った後）で `OpenWindow`・`Windows`・`Quit`・`Provide` を呼ぶと、`InvalidOperationException` を投げる。最初の窓は `Run` の引数で開くか、`Run(Action start)` の `start` の中で開く。Avalonia はライフタイムを作る前の `Window.Show` を許す。GPUI は `Application::run` のコールバックの中だけで窓を開ける（`App` がそこにしか無い）。XylemUI は GPUI の形にする。走る前に開いた窓には、フレームの時計もディスパッチャも無いためである
- **`Windows`:** 一番上の窓だけを開いた順に返す。持ち主のある窓は入れない（`Window` の要素の持ち主が持つ）。GPUI の `windows()`（`app.rs` 1476 行目）は全部の窓を返す。Avalonia の `ClassicDesktopStyleApplicationLifetime.Windows`（`src/Avalonia.Controls/ApplicationLifetimes/ClassicDesktopStyleApplicationLifetime.cs` 51 行目）も、開いた窓を持ち主によらず入れる（85〜93 行目。終える時に `w.Owner is null` で選び分ける、203 行目）。持ち主のある窓はアプリが `WindowHandle` を持たないので、XylemUI の一覧には入れない
- **`Window` の要素:** `Dialog`（§13.1）と同じく、大きさ 0 で流れの外のアンカーのノードを返す。開閉の Signal が true の間、窓を開き、開いた側の Scope の子で `render` を呼んで、窓の木の根に付ける。false になるか開いた側の Scope が破棄されたら、窓を閉じる（`Closing` は上げない。アプリが決めたので）。利用者が閉じるボタンで閉じ、取り消されなければ、Signal に false を書く（`Popup` と同じく書き込める Signal、§7.3「開閉の signal は書き込める」）。持ち主は、アンカーのある木の窓である。持ち主のある窓は、自分の `UiTree`・`WindowFrames`・`WindowInput`・a11y の木を持つ（窓の核を 1 つ持つ）。ポップアップ（§7.3）は持ち主の木の中の根であり、持ち主のある窓とは違う
- **Win32 の持ち主のある窓:** `CreateWindowEx` の親に持ち主の HWND を渡す。Microsoft の「Window Features」の頁の「Owned Windows」は、持ち主のある窓はいつも持ち主より z の順で上にあり、持ち主を壊すと OS が壊し、持ち主を最小化すると隠れる、と書く。XylemUI は、持ち主の HWND を壊す前に、持ち主のある窓を自分で閉じる（下の「閉じる順」）ので、OS が壊すのを当てにしない。持ち主の最小化で隠れたことは、§2.11「隠した窓と最小化した窓のフレーム」の `WM_WINDOWPOSCHANGED` で読めるかを、実装の PR の本物の窓のテストで確かめる
- **モーダルの持ち主のある窓（MW1-g、PR #921 でオーナーが決定）:** 行 MW1 の `Window` の要素は、持ち主を使えなくしない（モードレス）。持ち主を使えなくする窓（Avalonia の `ShowDialog`、`src/Avalonia.Controls/Window.cs` 1153 行目。持ち主を `UpdateEnabled` で使えなくする、1194〜1206 行目）を足すかは、ダイアログを窓に出すかと一緒に、行 B7 の Grill の問いにする（行 B7 の文）。今の `Dialog` は窓の中のモーダルのまま（§7.3 Q2）

#### 窓の位置と状態（MW1-h、PR #921 でオーナーが決定）

- **開く時の位置と状態:** `WindowOptions` と `OwnedWindowOptions` に、窓の左上の位置（`Position`）と状態（`State`: 通常・最大化・最小化・全画面）を足す。`WindowOptions.State` は初めの値、`OwnedWindowOptions.State` は両方向の `Signal<WindowState>?` で、開く時の値が初めの状態である（下の「持ち主のある窓の状態の Signal」）。一番上の窓の `Position` が null なら OS の既定の位置（Win32 は `CW_USEDEFAULT`）、持ち主のある窓の `Position` が null なら持ち主の窓の中央に出す。Avalonia の `WindowStartupLocation.CenterOwner`（`src/Avalonia.Controls/Window.cs` 1265・1281・1339 行目）に当たる。`State` が通常でなければ、`Width`・`Height`・`Position` は元に戻した時の大きさと位置である。GPUI の `WindowBounds`（`crates/gpui/src/platform.rs` 2629〜2638 行目）も、最大化と全画面に元に戻す時の矩形を持つ
- **全画面（PR #921 でオーナーが決定）:** `WindowState.FullScreen` を持つ。窓の枠を外し、窓のあるモニタ全体を覆う。GPUI の `WindowBounds::Fullscreen`（同 2637 行目）と Avalonia の `WindowState.FullScreen`（`src/Avalonia.Controls/WindowState.cs` 26 行目）も持つ。持たないと、動画や発表の画面を作るアプリが Win32 を直に呼ぶことになる。枠を外すのは、行 TB1 の自前のタイトルバーと同じ窓の様式（`WS_OVERLAPPEDWINDOW`）を変える操作なので、TB1 はこの状態を前提に設計する（行 TB1 の文）
  - **入り方と出方（Win32）:** Windows には全画面の表示の状態が無い（`ShowWindow` の値にも `showCmd` にも無い）。The Old New Thing の「How do I switch a window between normal and fullscreen?」（2010-04-12）の形で、入る時は `GetWindowPlacement` で今の配置を取っておき、様式から `WS_OVERLAPPEDWINDOW` を外し、`MonitorFromWindow` と `GetMonitorInfo` で得た窓のモニタの矩形へ `SetWindowPos`（`SWP_FRAMECHANGED`）で広げる。出る時は様式を戻し、取っておいた配置の元に戻した時の矩形を `SetWindowPlacement` で戻す。出た先の状態（通常か最大化）は、出る時に求められた状態で決まる（下の「開いた後に状態を変える」）
  - **全画面の間の `Placement`:** 全画面の間、窓は表示の状態が「通常」のままモニタの矩形に置かれているので、`GetWindowPlacement` の `showCmd` は `SW_SHOWNORMAL`、`rcNormalPosition` は全画面の矩形になる。そのまま返すと、行 DK1 は全画面の矩形を元の位置として保存してしまう。そこでホストは、入る時に取っておいた配置（元に戻した時の矩形と、通常か最大化か）を持ち、全画面の間の `Placement` は、その矩形から作った `Position`・`Width`・`Height` と `State = FullScreen` を返す。出たら、その配置を捨て、また `GetWindowPlacement` から読む。全画面の間に `WM_EXITSIZEMOVE` は来ない（枠が無く、動かせない）が、モニタの倍率か配置が変わって窓が動いても、取っておいた配置は変えない
  - **全画面に入る前が最大化だった時:** `Placement` は、取っておいた元に戻した時の矩形（最大化の前の通常の矩形）を返し、`State` は `FullScreen` である。全画面を出る先は、出る時に求めた状態（`SetState(Normal)` か `SetState(Maximized)`、OS の最大化なら最大化）で決まり、入る前が最大化だったことは使わない。そのため、`WindowPlacement` に「入る前が最大化」を入れなくても、保存して戻した窓と結果は変わらない
  - **全画面で開く時:** `State = FullScreen` の `WindowOptions` と、開く時の値が `FullScreen` の `OwnedWindowOptions.State` は、まず `Position`・`Width`・`Height` の通常の窓として配置を作り（`Position` が null なら上の既定の位置）、その窓のモニタで全画面に入る。`Position` は、どのモニタで全画面にするかと、全画面を出た時に戻る矩形を決める
- **開いた後に状態を変える（PR #921 でオーナーが決定）:** 一番上の窓は `WindowHandle.SetState(WindowState)`、持ち主のある窓は `OwnedWindowOptions.State` の Signal で変える。全画面は枠を外すので、利用者が枠の操作で出ることはできず、動画や発表の画面は開いた後に入って出る口が要る（Avalonia も `Window.WindowState` に書ける、`Window.cs` 435 行目）
  - **スレッド:** `SetState` は UI スレッドだけから呼べる（`UiThread.VerifyAccess`、`[UiThreadOnly]`）。Signal も UI スレッドで書く（§2.12）。窓が閉じた後の `SetState` と Signal への書き込みは何もしない
  - **今と同じ状態:** 今の状態と同じなら OS を呼ばず、`PlacementChanged` も上げない。比べるのは、OS を呼ぶ直前の窓の状態である。反応の流れの中で呼ばれた求めは、呼んだ時でなく、流れの後で比べる。今と同じ状態の `SetState` も、残っている求めは捨てる（どちらも下の「活性化」の「反応の流れの中」の規則）
  - **通常・最大化・最小化の間（Win32）:** `ShowWindow` で変える。通常は `SW_SHOWNORMAL`（最小化か最大化の窓を元の大きさと位置に戻して活性化する）、最大化は `SW_SHOWMAXIMIZED`、最小化は `SW_MINIMIZE`（最小化して、z の順の次の一番上の窓を活性化する）である（Microsoft の `ShowWindow` の頁の値の表）。最小化に `SW_SHOWMINIMIZED`（最小化した窓を活性にする）を使わないのは、最小化した窓がキーを受け続けないためである。`SW_RESTORE` は使わない。頁は「元の大きさと位置に戻す」と書くだけで、最小化の前の状態（通常か最大化か）のどちらに戻るかを書いていないためである。活性にするかは、下の「活性化」
  - **最小化の前の状態:** ホストは、最小化でない最後の状態（通常・最大化・全画面）を自分で持つ。`WM_SIZE` の `SIZE_RESTORED` で通常、`SIZE_MAXIMIZED` で最大化にし、全画面の印があれば全画面である（`SIZE_MINIMIZED` では変えない）。`GetWindowPlacement` の `flags` の `WPF_RESTORETOMAXIMIZED` は読まない。`GetWindowPlacement` の頁の Remarks は、この関数が返す `flags` はいつも 0 だと書き、`WINDOWPLACEMENT` の頁は、この印を `SetWindowPlacement` で次の戻しを最大化にするための物（`showCmd` が `SW_SHOWMINIMIZED` の時だけ効く）と書くので、読む口にならない。自分で持つ形は、OS の操作（タスクバー、Win+Down）で最小化した時も、`WM_SIZE` を通るので同じに保たれる
  - **全画面へ（通常・最大化・最小化から）:** 最小化からは、上の「最小化の前の状態」が通常なら `SW_SHOWNORMAL`、最大化なら `SW_SHOWMAXIMIZED` で先に戻してから入る。入り方は上の「入り方と出方」のとおりで、取っておく配置は、入る直前の通常か最大化である。ただし、最小化の前の状態が全画面（下の「全画面から最小化へ」で全画面の印を持ったまま最小化した窓）なら、この一般の入り方は使わず、元に戻すだけで全画面に戻す（様式も取っておいた配置も、すでに全画面のものである）
  - **全画面から（通常・最大化へ）:** 様式を戻し、取っておいた配置の矩形を元に戻した時の矩形として、`SetWindowPlacement` に求められた表示の状態（`SW_SHOWNORMAL` か `SW_SHOWMAXIMIZED`）を付けて渡す。取っておいた配置の通常か最大化かは使わず、求められた状態に行く。取っておいた配置を捨てる
  - **全画面から最小化へ:** 全画面のまま `SW_MINIMIZE` で最小化し、様式と取っておいた配置は持ったままにする。`Placement.State` は `Minimized`、位置と大きさは取っておいた配置の矩形である。そこから元に戻る（`SetState(FullScreen)` は `SW_SHOWNORMAL` で戻すだけ、またはタスクバーで利用者が戻す）と、`WM_SIZE` の `SIZE_RESTORED` で全画面に戻る（OS は窓を全画面の矩形に戻す。全画面の間の `rcNormalPosition` が全画面の矩形のため）。最小化から `SetState(Normal)` か `SetState(Maximized)` なら、上の「全画面から」と同じく様式を戻して配置を戻す
  - **全画面の間に OS が送る大きさの知らせ:** `WM_SIZE` の `wParam` は、最大化なら `SIZE_MAXIMIZED`、最小化なら `SIZE_MINIMIZED`、どちらでもない大きさの変化なら `SIZE_RESTORED` である（Microsoft の `WM_SIZE` の頁）。頁は全画面に触れないので、ホストの全画面の印で読み分ける。全画面の間の `SIZE_MINIMIZED`（タスクバーのボタンや Win+D での最小化）は、全画面から出たこととして扱わない。上の「全画面から最小化へ」と同じく、全画面の印と取っておいた配置を持ったまま `Minimized` にする（出たこととして扱うと、タスクバーから戻した時に、枠の無い通常の窓が残る）。`SIZE_MAXIMIZED`（Win+Up などで OS が最大化した時）は、全画面から最大化へ出たこととして扱い、様式を戻し、取っておいた配置の矩形を元に戻した時の矩形にして、取っておいた配置を捨てる。全画面の間の `SIZE_RESTORED` は、最小化から戻った時（上）とモニタの矩形が変わった時で、全画面のままにする
  - **`PlacementChanged`:** 1 回の変化につき 1 回上げる。`SetState` が `ShowWindow` と `SetWindowPos` を何度か呼んでも、その途中の `WM_SIZE` では上げず、`SetState` が戻る前に 1 回上げる。反応の流れの中で呼ばれた時は、`SetState` はすぐ戻り、流れの後の OS の呼び出しの後に 1 回上げる。OS を呼ばなかった求め（置き換えられた、捨てられた、今と同じ）では上げない（下の「活性化」の「反応の流れの中」の規則）。OS からの変化（利用者の最大化、上の `WM_SIZE`）は、その知らせで 1 回上げる
  - **活性化（PR #921 でオーナーが決定）:** `SetState` と状態の Signal で通常・最大化・全画面にした窓は、活性にする。最小化は `SW_MINIMIZE` で、z の順の次の一番上の窓が活性になる。通常は `SW_SHOWNORMAL`、最大化は `SW_SHOWMAXIMIZED`（どちらも活性にする、`ShowWindow` の頁）、全画面への出入りは `SetWindowPos` の後に `SetForegroundWindow` で活性にする。後ろの窓の状態を変えると、その窓が前に出て、`WM_ACTIVATE` から §7「ウィンドウの活性化」の FocusOut と FocusIn が流れる
    - 比べたもの: Avalonia 12.1.4 は、`WindowState` の設定で、最小化のほかは活性にする（`src/Windows/Avalonia.Win32/WindowImpl.cs` 311〜320 行目が `ShowWindow(value, value != WindowState.Minimized)` を呼び、1262〜1313 行目の `ShowWindow` は、最大化に `SW_MAXIMIZE`、最小化に `SW_MINIMIZE`、見えている窓の通常に `SW_RESTORE` を使い、活性にする時は `SetFocus` と `SetForegroundWindow` を呼ぶ）。GPUI（zed v1.25.3）は、最大化（`zoom`）に `SW_MAXIMIZE`、最小化に `SW_MINIMIZE` を `ShowWindowAsync` で使い（`crates/gpui_windows/src/window.rs` 943〜956 行目）、最大化は活性にする。全画面の出入りだけは `SWP_NOACTIVATE` を付けた `SetWindowPos` で、活性にしない（同 304〜365 行目）。WinUI の指針は読んでいない
    - 理由: 状態を変えるのは、アプリがその窓を利用者に見せる時である（最大化、全画面）。比べた 2 つは最大化で活性にし、Avalonia は全画面でも活性にする。`ShowWindow` の値の表には、活性にしない最大化が無い（`SW_SHOWNOACTIVATE` と `SW_SHOWMINNOACTIVE` は通常と最小化だけ）。`SetWindowPlacement` に `SW_SHOWMAXIMIZED` を渡す形は、`SetWindowPlacement` の頁が活性化について何も書いていないので、活性にしないとは言えない。通常と最小化だけを活性にしない形にすると、状態によって振る舞いが分かれる
    - 反応の流れの中: 活性化は `WM_ACTIVATE` を同期で呼び返す（§6.0.1「反応の流れの中で閉じる時」と同じ）。そこで、反応の流れの中（バッチの中と、Effect の実行の中。状態の Signal を窓に当てる Effect を含む）の `SetState` は、OS を呼ばずに「求めた状態」を窓に覚え、流れの後で OS を呼ぶ。窓が覚える求めは 1 つだけで、規則は「最後に求めた状態、または最後に起きた変化が勝つ」である。場合は次の 7 つで、これで全部である
      1. 流れの中の `SetState(s)`: 求めを `s` に置き換える（前の求めは消える）。求めが無かった時は、流す処理を `IUiDispatcher.Post` で 1 つ回す。OS を呼ばず、`Placement` も変えず、`PlacementChanged` も上げずに戻る。`s` が今の状態と同じでも、求めは置き換える
      2. 流れの外の `SetState(s)`: まず残っている求めを捨てる。次に `s` を今の状態と比べ、同じなら何もせず、違えばその場で OS を呼び、戻る前に `PlacementChanged` を 1 回上げる。捨てるのを先にするのは、`s` が今と同じ時にも、古い求めを後から走らせないためである
      3. 流す処理（回した `Post` が走る時。流れの外である）: 求めが無ければ何もしない（2・4・5 で捨てられた後）。あれば、求めを取り出して消し、今の状態と比べ、同じなら何もせず、違えば OS を 1 度呼んで、その後に `PlacementChanged` を 1 回上げる
      4. OS からの変化（利用者の最大化・最小化・元に戻す、OS が全画面から出す。窓が自分で OS を呼んでいる途中の `WM_SIZE` は含まない）が、求めが残っている間に届いた時: 求めを捨てる。求めより後に起きた変化だからである。持ち主のある窓では、窓がこの変化を状態の Signal に書くので、Signal と窓は同じ状態で揃う（書き戻しで Effect が走ると 1 になり、求めは今の状態と同じ値で、3 は何もしない）
      5. 窓を閉じた時: 求めを捨てる。閉じた後の `SetState` は、流れの中でも外でも何もしない（求めも覚えない）
      6. `PlacementChanged` のハンドラの中の `SetState`: `PlacementChanged` は、その変化の OS の呼び出しが全部終わった後に上げるので、ハンドラの中の `SetState` は、流れの中なら 1、外なら 2 の普通の呼び出しである
      7. 窓が自分で OS を呼んでいる途中（2 か 3 の `ShowWindow`・`SetWindowPos` が戻る前）に、同じ窓の `SetState` が呼ばれた時: OS は `WM_ACTIVATE` を同期で送るので、FocusIn・FocusOut のハンドラがここで呼べる。流れの外でも 1 と同じに扱い、求めを覚えて流す処理に任せる。OS の呼び出しの中から、同じ窓の OS の呼び出しをもう 1 度始めない。ほかの窓の `SetState` は、その窓の規則で普通に扱う
    - 採らない形: 呼んだ時の状態と比べる形（通常の窓に、1 つのバッチの中で `SetState(Maximized)` と `SetState(Normal)` を続けて呼ぶと、2 つ目が「今と同じ」で何もせず、流れの後で窓が `Maximized` になる）。流れの終わりに同期で流す形（閉じる時と同じ `IUiDispatcher.Post` を使う。流れの終わりは、まだ別のハンドラの呼び出しの途中でありうる）。流す処理を `Post` で回すので、求めが残っている間に、別のメッセージ（入力など）のハンドラが `SetState` を呼べ、OS からの変化も届ける。2 と 4 はそのための規則である
    - テスト（2 つ目の PR、本物の窓）: 活性でない窓 B に `SetState(Maximized)` を呼ぶと、B が活性になり、A のフォーカスしたノードが FocusOut を、B の覚えていたノードが FocusIn を受けること。`SetState(Minimized)` では B は活性にならないこと。Effect の中で状態の Signal を書くと、FocusIn と FocusOut がバッチの深さ 0 で届くこと（3 つ目の PR）。通常の窓に、1 つのバッチの中で `SetState(Maximized)` と `SetState(Normal)` を続けて呼ぶと、バッチの後も `Normal` のままで、`ShowWindow` が 1 度も呼ばれず、`PlacementChanged` が上がらないこと。`SetState(Normal)` と `SetState(Maximized)` の順なら、バッチの後に `Maximized` になり、`ShowWindow` が 1 度、`PlacementChanged` が 1 回であること。バッチの中の `SetState(Maximized)` が戻った時は `Placement.State` がまだ `Normal` で、バッチの後に `Maximized` になること。バッチの中で `SetState(Maximized)` を呼び、キューを流す前に流れの外で `SetState(Minimized)` を呼ぶと、キューを流した後も `Minimized` のままで、`ShowWindow` が 1 度であること。通常の窓で、バッチの中で `SetState(Maximized)` を呼び、キューを流す前に流れの外で `SetState(Normal)`（今と同じ状態）を呼ぶと、キューを流した後も `Normal` のままで、`ShowWindow` が 1 度も呼ばれず、`PlacementChanged` が上がらないこと（規則の 2）。バッチの中で `SetState(Maximized)` を呼び、キューを流す前に OS からの最小化（`SIZE_MINIMIZED`）が届くと、キューを流した後も `Minimized` のままであること（規則の 4）。バッチの中で `SetState(Maximized)` を呼び、キューを流す前に窓を閉じると、流す処理が OS を呼ばず、例外も出ないこと（規則の 5）。`PlacementChanged` のハンドラの中で流れの外の `SetState(Normal)` を呼ぶと、その場で通常に戻り、`PlacementChanged` がもう 1 回上がること（規則の 6）。1 つのバッチの中で `SetState` を 3 度呼んでも、`Post` で回す流す処理は 1 つであること（規則の 1）。活性でない窓 B の `SetState(Maximized)` の途中に届く B の FocusIn のハンドラが、流れの外で `B.SetState(Minimized)` を呼ぶと、最大化の呼び出しが戻った後の流す処理で最小化され、`PlacementChanged` が `Maximized`、`Minimized` の順に 1 回ずつ上がること（規則の 7）
  - **持ち主のある窓の状態の Signal:** `OwnedWindowOptions.State` は、`Window(Signal<bool> isOpen, …)` の開閉の Signal と同じく両方向にする。アプリが書けば窓がその状態になり、利用者が最大化・最小化・元に戻した時と、OS が全画面から出した時は、窓がその Signal に新しい状態を書く。書き戻しは回り続けない。利用者が最大化すると、窓が Signal を `Normal` から `Maximized` に書き換え、値が変わるので、Signal を窓に当てる Effect がもう 1 度走る。その Effect は `Maximized` を求めとして覚えさせるが（上の「活性化」の規則の 1）、流す処理が比べる時に窓はもう `Maximized` なので、上の「今と同じ状態」のとおり何もしない（OS を呼ばず、Signal にも書かない）。止めるのは Signal の等しい値の比べでなく、この「今と同じなら何もしない」である（3 つ目の PR のテストが `ShowWindow` の回数で確かめる）。初めの値を別の欄（`WindowState State { get; init; }`）で持つ形は採らない。`Window` の要素は、開閉の初めの値を `isOpen` の今の値で決め、別の初めの値を持たない。状態も同じく、開く時の Signal の値を初めの状態にする。初めの値の欄と Signal の 2 つがあると、開く時にどちらが勝つかを決めることになる。Signal を渡さない（null）なら、初めの状態は `Normal` で、アプリは後から変えられない（読むのは `PlacementChanged`）。一番上の窓は命令の形（`OpenWindow` と `WindowHandle`）なので、初めの値は `WindowOptions.State`、変えるのは `SetState` である
  - **ヘッドレス:** `HeadlessWindow` は、一番上の窓では `Handle.SetState` を、持ち主のある窓では Signal を、本物と同じに使う。利用者の操作の代わりは今の `MoveTo(WindowPlacement)` で、`State` を変えた配置を渡すと、利用者が変えた時と同じく、持ち主のある窓の Signal に書き戻し、`PlacementChanged` を 1 回上げる。ヘッドレスの全画面は、仮の画面の矩形を覆い、取っておいた配置の規則は本物と同じである
  - **どの PR か:** 2 つ目の PR が `SetState` と全画面の入り方・出方を、3 つ目の PR が持ち主のある窓の Signal を入れる。テストは下の「位置と状態のテスト」に書く
- **位置の単位（PR #921 でオーナーが決定）:** 仮想画面の物理画素（`ScreenPoint(int X, int Y)`）にする。倍率の違うモニタが並ぶと、論理画素の画面の座標は 1 つに決まらないためである。Avalonia の `Window.Position` も物理画素の `PixelPoint`（`Window.cs` 533 行目）。GPUI は `Bounds<Pixels>`（論理画素）で、モニタをまたぐ時の換算は読んでいない。大きさ（`Width`・`Height`）は今どおり論理画素で、窓の出るモニタの倍率で物理画素にする（§6.1.1）
- **開いた後の位置と状態（PR #921 でオーナーが決定）:** `WindowHandle.Placement`（`WindowPlacement`: 元に戻した時の左上、元に戻した時のクライアント領域の大きさ、今の状態）で読み、`PlacementChanged` で変わったことを知る。行 DK1 は、閉じる前の `Placement` を保存し、次の起動で `WindowOptions` の `Position`・`Width`・`Height`・`State` に渡して戻す。Win32 では、全画面でない間は `GetWindowPlacement` で読む。`showCmd` は最大化なら `SW_SHOWMAXIMIZED`、最小化なら `SW_SHOWMINIMIZED`、ほかは `SW_SHOWNORMAL` で（Microsoft の `GetWindowPlacement` の頁の Remarks）、`rcNormalPosition` が元に戻した時の矩形である。`WINDOWPLACEMENT` の頁の Remarks は、`WS_EX_TOOLWINDOW` でない一番上の窓ではこの矩形が作業領域の座標（タスクバーなどを除いた領域の左上が (0, 0)）で、画面の座標を受ける関数（`SetWindowPos`）に渡すと位置がずれると書く。そこで、窓のモニタの作業領域の左上を足して画面の座標に直してから返す。開く時は逆に、画面の座標を作業領域の座標に直し、`SetWindowPlacement` で、表示の状態と元に戻した時の矩形を一緒に渡す（最大化して開く窓も、元に戻した時の矩形を持てる）。`SetWindowPlacement` の頁の Remarks は、矩形が画面の外に完全に出る時は OS が見える所へ直すと書くので、行 DK1 が、今は無いモニタの上で保存した位置を渡しても、窓は見える所に出る。全画面の間は、下の「全画面の間の `Placement`」のとおり、`GetWindowPlacement` を読まない。`PlacementChanged` は、`WM_EXITSIZEMOVE`（動かす・大きさを変える操作の終わり）と状態の変化（`WM_SIZE` の `SIZE_MAXIMIZED` など）で 1 回ずつ上げ、ドラッグの途中では上げない
- **持ち主のある窓の位置を読む口（PR #921 でオーナーが決定）:** 行 DK1 の浮いた窓は持ち主のある窓（`Window` の要素）で、アプリは `WindowHandle` を持たない。そこで、`OwnedWindowOptions.PlacementChanged`（`Action<WindowPlacement>`、`OwnedWindowOptions.Closing` と同じく `Window` の要素を作った時の Scope の中で呼ぶ）で知らせる。上げる時は `WindowHandle.PlacementChanged` と同じである
- **ほかの OS:** Wayland は窓の位置をアプリに決めさせない。位置を読まず、`Placement` の位置は (0, 0) を返す。行 P04 の文にこれを足した

#### 閉じる順と取り消し

```mermaid
sequenceDiagram
    participant U as 利用者・コード
    participant O as 持ち主の窓
    participant C as 持ち主のある窓（子）
    U->>O: Close（WM_CLOSE・Close()・Quit）
    O->>C: 子の Closing（OwnerClosing。孫から先に）
    alt どれかが取り消した
        O-->>U: 何も閉じない
    else 取り消しなし
        O->>O: 自分の Closing
        alt 取り消した
            O-->>U: 何も閉じない
        else
            O->>C: 子を閉じる（孫から先に、根の Scope を破棄、Closed）
            O->>O: 自分を閉じる（根の Scope を破棄、Closed）
        end
    end
```

- **聞く順:** 閉じる窓の持ち主のある窓（子）に、開いた順に 1 つずつ聞く。子に聞く時は、先にその子の子に同じ順で聞き、最後にその子自身の `Closing` を上げる（子の部分木ごとに深さ優先）。子の理由は、閉じる窓の理由が `User` か `Code` なら `OwnerClosing`、`AppQuit` なら `AppQuit` のままである（Avalonia も、`WindowClosing` の時だけ子に `OwnerWindowClosing` を渡す、`Window.cs` 650〜652 行目）。ある部分木で誰かが取り消せば、その部分木の上の窓には聞かない。1 つの子が取り消しても、残りの子の部分木には聞き続ける。子のどれも取り消さなければ、閉じる窓自身の `Closing` を聞く。1 つでも取り消しがあれば、何も閉じず、閉じる窓自身の `Closing` は上げない。Avalonia の既定（`WindowClosingBehavior.OwnerAndChildWindows`、`Window.cs` 73〜86 行目）の `ShouldCancelClose`（641〜680 行目）と同じ順である。Avalonia も、子のループ（654〜660 行目）で取り消しを覚えたまま残りの子に聞き続け、各子の `ShouldCancelClose` がその子の子に先に聞く。聞き続けるので、保存していない窓が 2 つあれば、利用者は 2 つの問いを 1 度に見る。テスト（層 5）: 子 2 つ（1 つ目が取り消す）と孫 1 つで、`Closing` を受けた窓の順（孫、1 つ目の子、2 つ目の子）と、持ち主の `Closing` が上がらないこと
- **閉じる順:** 聞き終えたら、持ち主のある窓を深い方から閉じ、最後に自分を閉じる。Avalonia の `CloseInternal` も子を先に閉じる（`Window.cs` 627〜639 行目）。窓 1 つを閉じる手順は §6.0 の窓の核の `DisposeRoot` とホストの壊す順のとおりで、`Closed` は根の Scope を破棄した後に上げる
- **取り消された時の子:** 子の `Closing` が呼ばれた後に、別の子か持ち主が取り消すと、先の子は `Closing` を受けたまま閉じない。Avalonia と同じで、`Closing` は「閉じてよいか」の問いであり、閉じたことの知らせは `Closed` だけである
- **Signal で閉じる時:** `Window` の Signal に false を書いた時と、開いた側の Scope が破棄された時は、`Closing` を聞かずに閉じる（その窓の子も聞かずに閉じる）。アプリのコードがすでに閉じると決めているためである。`Popup` も同じ
- **反応の流れの中で閉じる時:** 開いた側の Scope の破棄（Effect の中の `Show` の作り直しなど）と Signal への false は、バッチと Effect の流れの途中で起きる。そこで窓の核は、根の Scope の破棄、フレームを止めること、`Closed` までをその場で行い、OS の窓を隠して壊すこと（`IPlatformWindow.Destroy`）は UI スレッドのキュー（`IUiDispatcher.Post`）に回し、流れが終わった後のループで行う。活性の窓を隠すか壊すと、OS は同じ入力の待ち行列の窓に `WM_ACTIVATE` を同期で送る（Microsoft の `WM_ACTIVATE` の頁: 非活性になる窓、活性になる窓の順に同期で送る）。その場で壊すと、ほかの窓の `SetActive` と FocusIn・FocusOut のハンドラが、流れの途中で呼び返される。回している間、OS の窓は最後に描いた画を出したまま、入力を窓の核へ渡さない（根が無い）。`WM_CLOSE` からの閉じ方（下）は、ループのメッセージの中で、流れの外なので、その場で壊す。テスト（本物の窓、3 つ目の PR）: 活性の持ち主のある窓を Effect の中で閉じると、持ち主の窓の FocusIn が Effect の流れの外（バッチの深さ 0）で届くこと
- **OS の閉じる要求:** `WM_CLOSE` は今 `DestroyWindow` をすぐ呼ぶ（`src/XylemUI.Platform.Windows/Win32Window.cs` 525〜527 行目）。行 MW1 から、ホストは `WM_CLOSE` を窓の核へ渡し（`WindowCore.CloseRequested`、下の「変わる契約」）、窓の核が上の手順で決め、閉じる時だけ `IPlatformWindow.Destroy` を呼ぶ。`WM_CLOSE` が同期の描画の中で来たら、`SynchronousRenderGuard.RunOrDefer` で描画の後に回す
- **比べたもの:** GPUI は利用者の閉じる操作でだけ、窓の `on_window_should_close` の答え（bool）を聞く（`crates/gpui/src/window.rs` 6868〜6879 行目）。持ち主のある窓を閉じる順は、GPUI では読んでいない。Flutter 3.47.8 の実験の `DialogWindowController` は、持ち主のあるダイアログは持ち主と一緒に閉じると書く（`packages/flutter/lib/src/widgets/_window.dart` 554〜562 行目）。取り消しの形は読んでいない

#### アプリが終わる時

- **モード:** `AppOptions.QuitMode`。`Default` は、macOS で `Explicit`、ほかで `LastWindowClosed` である。GPUI の `QuitMode`（`crates/gpui/src/app.rs` 457〜466 行目。`Default` を読む所は 3181〜3183 行目の `cfg!(not(target_os = "macos"))`）と同じ 3 つにする。Avalonia の `ShutdownMode`（`src/Avalonia.Controls/ShutdownMode.cs` 13・18・23 行目）の `OnMainWindowClose` は持たない。どれを主の窓とするかの印を API に足すことになり、決定の Q28 に無い
- **数え方:** 数えるのは一番上の窓だけである。持ち主のある窓が残っていても、一番上の窓が 0 になれば終える（その時には、持ち主のある窓は持ち主と一緒に閉じている）。GPUI は窓が空になったら `quit` を呼ぶ（`app.rs` 3186〜3188 行目）
- **最後の窓で終える時:** 最後の窓の `Closed` の後に `IPlatformApp.Quit` を呼ぶ。`Closing` を聞き直すことはしない（その窓は聞き終えて閉じている）
- **`XylemApp.Quit`（MW1-e、PR #921 でオーナーが決定）:** 開いている一番上の窓すべてに、開いた順に、上の「聞く順」の手順で `Closing`（理由 `AppQuit`）を聞く。ある窓が取り消しても、残りの窓には聞き続ける。1 つでも取り消せば、どの窓も閉じず `false` を返す。どれも取り消さなければ、開いた順の逆に窓を閉じ、アプリの根を破棄し、ループを終えて `true` を返す（`Run` は `exitCode` を返す）。聞かずに終える形は持たない。Avalonia は、聞く `TryShutdown` と聞かない `Shutdown` の 2 つを持ち（`ClassicDesktopStyleApplicationLifetime.cs` 67〜75 行目）、`TryShutdown` は取り消さなかった窓から順に閉じてしまう（201〜211 行目）。GPUI の `quit` は窓に聞かずにプラットフォームを終える（`app.rs` 1231〜1233 行目）。ここは、聞いて全部か無しかにする。途中まで閉じたアプリは、利用者から見て半端だからである
- **OS の終了（MW1-g、PR #921 でオーナーが決定）:** サインアウトやシャットダウンの `WM_QUERYENDSESSION` で窓に聞くかは、行 MW1 に入れず、行 D6（OS の統合）の Grill の問いにする（行 D6 の文）。Avalonia は `OSShutdown` の理由で聞く（同 206〜208 行目）。D6 が聞くと決めたら、`WindowCloseReason` に理由を 1 つ足すことになる
- **Explicit で窓が無い時:** ループは窓が無くても回る（メッセージ専用の窓、§2.11）。Windows では見える物が無くなるので、Explicit を選んだアプリは、トレイ（行 D6）か自分の `Quit` で終える

#### フレームの段（ループ 1 つで窓がいくつも）

- **契約:** スケジューラの契約は窓ごと（`IPlatformWindow.FrameScheduler`）、Windows の実装はループごと（行 PL1、§2.11「スケジューラの単位」）。行 MW1 は、Windows の 1 つの `Win32FrameScheduler` の中に、窓ごとの項目（保留のコールバック、時計の待機オブジェクト、最後のフレームが Present したか、余った合図の数、遅く描き始めるためのタイマー）を持たせる。今は 1 つずつしか持たないので、2 つ目の窓の `RequestFrame` が前の窓のコールバックを置き換え、片方を閉じると時計が両方で止まる
- **時計（MW1-d、PR #921 でオーナーが決定）:** 窓ごとに自分のスワップチェーンの待機オブジェクトを時計にする。ループは、フレームを頼んでいる窓の待機オブジェクト（遅く描き始める待ちの間はその窓のタイマー、Present しなかった後は S3 のタイマー）を、メッセージと一緒に 1 回の `MsgWaitForMultipleObjectsEx` で待つ。窓 1 つが同時に待つ物は 1 つなので、待つ物の数は頼んでいる窓の数と同じである
  - 理由: §2.11 の「遅く描き始めるフレーム」は、窓のスワップチェーンのフレーム統計から次のリフレッシュを求め、主ディスプレイの時刻を返す DWM の `DwmGetCompositionTimingInfo` を、60 Hz のパネルの上の窓と合わないとして退けた。リフレッシュレートの違う 2 つのモニタに窓を置くと、1 つの時計では片方の窓の測った契約（Present から表示まで、取りこぼし、入力から表示まで）が守れない
  - 比べた 3 つは、どれも 1 つの時計ですべての窓を回す。GPUI は vsync のスレッド 1 つが `DwmFlush` で待ち（`crates/gpui_windows/src/vsync.rs` 30〜59 行目）、リフレッシュのたびにすべての窓を無効にする（`crates/gpui_windows/src/platform.rs` 437〜493 行目）。Flutter 3.47.8 の Windows のエンジンは vsync の待ちを 1 つ持ち（`engine/src/flutter/shell/platform/windows/flutter_windows_engine.cc` 415〜418・717〜723 行目）、1 回の `drawFrame` がすべての描画のビューを描く（`packages/flutter/lib/src/rendering/binding.dart` 691〜702 行目）。Avalonia は描く時計を 1 つ持ち（`src/Windows/Avalonia.Win32/Win32Platform.cs` 88 行目）、描くループと Compositor もプロセスに 1 つである（同 99・137〜138 行目）。ここが窓ごとに分けるのは、上の理由で、測った契約がスワップチェーンごとだからである
  - 1 つの時計の形を採ると、1 つの `Batch` で動いた 2 つの木が同じリフレッシュで描かれる利点がある。窓ごとの時計では、2 つの窓に同じ変化が出るのが最大 1 リフレッシュずれることがある（下の「1 つのバッチで 2 つの木」）
- **窓ごとのタイマー:** 今の `Win32FrameScheduler` は、S3 の高分解能のタイマー（`_timer`、Present しなかった後に 16 ms ごとに鳴る）と、遅く描き始める待ちのタイマー（`_lateTimer`）を 1 つずつ持ち、待つ物を `WaitHandle` で 1 つ選ぶ（`src/XylemUI.Platform.Windows/Win32FrameScheduler.cs` 141〜148・162〜165 行目）。行 MW1 から、2 つのタイマーは窓の項目ごとに持つ。共有にすると、ある窓の Present しなかった状態で、ほかの窓まで 16 ms のタイマーで回ることになり、窓ごとの時計の意味が無くなる。窓 1 つにつき、待つのは今どおり 3 つのうちの 1 つである
- **窓ごとの期限（50 ms のタイムアウト）:** 今のループは、待機オブジェクトを `SwapChainWaitTimeoutMilliseconds`（50 ms）を限りに待ち、`WAIT_TIMEOUT` でもその結果を `RunFrame` に渡す（`src/XylemUI.Platform.Windows/Win32MessageLoop.cs` 157〜176 行目。`RunFrame` の呼び出しは 176 行目。§2.11「Present しないフレーム」）。待つ物が N 個になると、1 つの `WAIT_TIMEOUT` では、どの窓の期限が過ぎたかが分からない。そこで、窓の項目が待機オブジェクトを待ち始める時に、期限（今の時刻 + 50 ms）を持つ。ループは、待機オブジェクトを待っている項目の期限の最も早いものから今を引いた時間（0 未満なら 0）をタイムアウトにして待つ。タイマーを待つ項目は期限を持たない（今の `WaitTimeoutMilliseconds` がタイマーでは `INFINITE` なのと同じ）。待ちから戻ったら、理由（鳴った・タイムアウト・メッセージ）によらず、期限の過ぎた項目を次の順で扱う。まず、その項目の待機オブジェクトをタイムアウト 0 で確かめ、鳴っていれば `WAIT_OBJECT_0` として、その窓の `RunFrame` に渡す（期限ちょうどに鳴った合図を、タイムアウトと数えない）。鳴っていなければ、`WAIT_TIMEOUT` として渡す（今のタイムアウトと同じく、`ClockTimeouts` を数え、合図の数え直しの守りが働く、§2.11「待たずに出した Present」）
- **待つ物の上限と窓の数:** `MsgWaitForMultipleObjectsEx` に渡せるハンドルは `MAXIMUM_WAIT_OBJECTS` から 1 を引いた数（Windows SDK 10.0.26100.0 の `um/winnt.h` 2681 行目で `MAXIMUM_WAIT_OBJECTS` は 64 なので、63）までである（Microsoft の `MsgWaitForMultipleObjectsEx` の頁の `nCount`）。窓 1 つが待つのは 1 つなので、同時にフレームを頼んでいる窓が 63 までなら全部を 1 回で待てる。開ける窓の数は縛らない。頼んでいる窓が 63 を超えた時は、前の回で待たなかった窓から順に 63 を選んで待ち、選ばなかった窓があればタイムアウトを 16 ms 以下にする。戻ったら、選ばなかった窓の待つ物もタイムアウト 0 で確かめる（下の「順と公平さ」）。63 を超える窓が同時に動く場面は測らず、テストで、64 の窓が頼んでいてもどの窓のフレームも 2 回の待ちのうちに回ることを確かめる
- **順と公平さ:** 同じ頁は、いくつかが鳴っていても、配列の最も前の鳴ったものを返すと書く。いつも同じ窓が先に返らないよう、ループは 1 回の待ちから戻ったら、鳴ったものを返した窓に結果を渡した後、残りの頼んでいる窓の待つ物をタイムアウト 0 で順に確かめ、鳴っていればその窓にも渡す。確かめる順は、前の回で最後に渡した窓の次から始める。タイムアウト 0 の確かめも待機オブジェクトの合図を 1 つ使う（同じ頁の Remarks: 鳴って戻った物の状態を変え、セマフォなら数を 1 つ減らす）ので、鳴っていた窓の結果（`WAIT_OBJECT_0`）は、必ずその場でその窓の `RunFrame` に渡す。確かめて渡さないことはしない。渡された `RunFrame` は、今のとおり窓ごとの数え方で決める。負っている合図（`_owed`）があればその合図を返すだけでフレームを回さず（`src/XylemUI.Platform.Windows/Win32FrameScheduler.cs` 324〜347 行目）、遅く描き始める時はタイマーを掛けて戻る（353 行目）。そうすれば、§2.11 の合図の数え方（待った数と Present した数の差）は、窓ごとに、1 つの窓の時と同じに保たれる
- **窓のフレームの中身:** 窓 1 つのフレームは §2.10 の段（§5.0「フレームの中身」）のとおりで、変えない。窓の核ごとの `WindowFrames` が自分の木だけを進める。アニメーションの一覧、フレームの時刻、`GlyphAtlas.BeginFrame`、Present の数え方、隠した窓の止め方（§2.11）は、どれも窓ごとである
- **1 つのバッチで 2 つの木:** 1 つの `Batch`（§2.2.1）が 2 つの窓のシグナルを動かすと、閉じた所で Effect が流れ（窓によらない）、それぞれの木の印が付き、それぞれの木の `FrameNeeded` が自分の窓の `RequestFrame` を呼ぶ。layout と描画は、それぞれの窓のフレームで行う。同じバッチの変化は、各木の次のフレームに必ず入る。2 つの木の印が付く時はバッチの閉じた時で同じなので、片方の木だけが古い値で描かれるフレームは無い。窓ごとの時計（上の MW1-d）なので、描かれるリフレッシュがずれることはある
- **同期の描画:** `WM_SIZE` の同期の描画（§2.11.1）は、今どおりその窓だけを描く。ほかの窓の保留のフレームは、描画の後のループで回る。GPUI も、ある窓を描いている間のほかの窓の描画の要求を後に回す（`crates/gpui_windows/src/events.rs` 35〜68・1320〜1335 行目の `DrawCoordinator`）。XylemUI では `SynchronousRenderGuard` がこれに当たる
- **閉じた窓:** 窓を閉じる時、ホストは、レンダラが待機オブジェクトを閉じる前に、その窓の項目を待つ物の一覧から外す（今の `SetFrameClock(0)` に当たる。§6.0「ホストが持つもの」）。同じ頁は、待っている間にハンドルを閉じると振る舞いが決まらないと書く。ほかの窓の項目には触れない

#### デバイス、アトラス、資源

- **デバイス:** Windows のホストのアプリの段（`Win32PlatformApp`）が、D3D11 のデバイスと即時のコンテキストを 1 組持ち、窓ごとのレンダラはそれを借りてスワップチェーンを作る。作る時は最初の窓を開く時（`XylemApp.Run` の中）で、捨てる時は最後の窓とループの後である。WARP への切り替え（§5.0）はデバイスを作る時の 1 回で、全部の窓が同じアダプタで描く。GPUI も DirectX のデバイスをプラットフォームに 1 つ持ち（`crates/gpui_windows/src/platform.rs` 100・413〜420 行目）、全部の窓に渡す（319 行目）。Flutter はエンジンに `egl::Manager` を 1 つ持つ（`flutter_windows_engine.h` 461 行目）。即時のコンテキストは UI スレッドだけが使うので、鍵は要らない。`D3D11Renderer.Render` は、毎フレーム、使う状態を全部結び直すので、2 つのレンダラが 1 つのコンテキストを交互に使っても、前の窓の状態は残らない
- **デバイスの共有の物（シェーダと状態）:** デバイスを借りるだけでは、2 つ目の窓でもコンパイルが走る。今の `D3D11Renderer` は、作るたびに頂点シェーダと入力の並び（`CreateVertexShader`）、9 つのピクセルシェーダ（`CreatePixelShader`。中で `D3DCompile`）、変種のシェーダの裏のコンパイル（`StatedShaders.Start`）、サンプラー、2 つのブレンドの状態を作り、レンダラの欄に持つ（`src/XylemUI.Rendering.D3D11/D3D11Renderer.cs` 181〜198 行目）。2 つ目の窓を開く時に、もう 1 度約 0.6 秒（行 C0 までの実行時のコンパイル、§2.13「ウィンドウ」）を払わないことが要件なので、これらを、Rendering.D3D11 の internal sealed の `D3D11DeviceResources` に移す
  - 持つ物: デバイスと即時のコンテキスト、頂点シェーダと入力の並び、9 つのピクセルシェーダ、`StatedShaders`、トリリニアのサンプラー、通常と ClearType のブレンドの状態。どれも作った後に変えない物である
  - レンダラに残す物: スワップチェーン、描き先、`_targetConstants`、インスタンスと行のバッファ（`RowBuffer`）、層の pool、画像のテクスチャ、オフスクリーンのテクスチャ。窓の大きさか中身で変わる物である
  - 持ち主: `Win32PlatformApp` が最初の窓を開く時に作り、最後のレンダラを捨てた後、ループの後に捨てる。レンダラは借りるだけで、解放しない。テストとベンチマークがレンダラだけを作る形（`D3D11Renderer.Create` に共有の物を渡さない）は、レンダラが自分の `D3D11DeviceResources` を作って持ち、捨てる時に一緒に捨てる
  - 見せ方: `D3D11DeviceResources` は Rendering.D3D11 の internal の型で、持ち主の `Win32PlatformApp` は Platform.Windows にある。今の `XylemUI.Rendering.D3D11.csproj` の `InternalsVisibleTo` は、`XylemUI.Rendering.D3D11.Tests`・`XylemUI.E2E`・`XylemUI.Desktop.Tests`・`XylemUI.Testing.D3D11` の 4 つで、Platform.Windows は無い（18〜24 行目）。そこで、`<InternalsVisibleTo Include="XylemUI.Platform.Windows" />` を足し、`D3D11DeviceResources.Create(bool useWarp)` と、それを受ける internal の多重定義 `D3D11Renderer.Create(D3D11DeviceResources shared, nint window, int width, int height)` を足す。公開の `D3D11Renderer.Create(nint window, int width, int height, bool useWarp = false)`（368 行目）は、公開のメンバーの引数に internal の型を置けないので、そのまま残し、自分の共有の物を作る形になる。§6.0 は行 PL1 の 7 つ目の PR について「Rendering.D3D11 から Platform.Windows への `InternalsVisibleTo` は足さない」と書く。理由は、その時ホストが使う `D3D11Renderer` のメンバーがどれも public だからである。行 MW1 の 1 つ目の PR は、internal の `D3D11DeviceResources` を使うので、これを足す。§6.0 のその文は PL1 の 7 つ目の PR の範囲の話で、MW1 の 1 つ目の PR が足した時に「行 MW1 で足した」と書き足す
  - `StatedShaders` を止める者: `StatedShaders` は変種のシェーダを裏のスレッドで作り、今はレンダラの `Dispose` が `Abandon` で止める（`D3D11Renderer.cs` 520 行目、2634〜2641 行目）。共有にした後は、`D3D11DeviceResources` の `Dispose` が `Abandon` を呼び、レンダラの `Dispose` は呼ばない。レンダラが 1 つ閉じても、ほかの窓の変種のシェーダは作り続ける。自分の共有の物を持つレンダラ（上のテストとベンチマークの形）は、捨てる時にその共有の物を捨てるので、今と同じく `Abandon` が走る
  - デバイスの喪失（行 R1）: 共有の物はどれもデバイスの子なので、デバイスと一緒に 1 度作り直し（古い `StatedShaders` は `Abandon` する）、各レンダラは作り直した物を借り直す
  - 確かめ方: 2 つ目の窓を開く時間（下の「測ること」）に、`D3DCompile` の呼び出しが 0 回であることを、レンダラを 2 つ作るテストで数える
- **契約:** デバイスは Windows のホストの中のことで、Core の契約（§6.0）には出ない。外部サーフェス（§5.0.5）の LUID も、窓によらず同じになる
- **デバイスの喪失（行 R1）:** デバイスはプロセスに 1 つなので、喪失は全部の窓に一度に効く。R1 は、デバイスを 1 度作り直し、全部の窓のスワップチェーンと GPU の資源を作り直し、どの窓も変わらないフレームでも 1 度描き直す形で設計する。GPUI も喪失を見つけたら、デバイスを作り直して全部の窓に知らせる（`crates/gpui_windows/src/platform.rs` 1709〜1745 行目）。行 MW1 は R1 を入れない。R1 までは、喪失で落ちるのは今と同じで、落ちる窓が全部になる
- **グリフアトラス（残りの作業）:** 行 MW1 の実装の 1 つ目の PR では、今どおり窓（窓の核）ごとにアトラスを 1 つ持ち、それぞれのレンダラが送る（§5.0.3 の S8b、「1 つのアトラスを描くレンダラは 1 つだけ」）。GPUI もアトラスをレンダラごとに持つ（`crates/gpui_windows/src/directx_renderer.rs` 165・200〜201 行目）。共有するかは、次を測ってから決める（Grill の 8 巡目でオーナーが決定、Issue #914）
  - Todo の sample を 2 つと 4 つ開いた時の private bytes と GPU のメモリ（アトラスのページ）を、窓ごとのアトラスと、共有したアトラスの試作で比べる
  - 共有した時の毎フレームの送りの費用。共有するアトラスは、送った後に変わった領域を消せないので、レンダラごとに送った版を持ち、自分が送っていない領域を送る（行 P10 の未決事項の形）。2 つの窓が別々に新しいグリフを出すフレームで、Draw の段の時間を測る
  - 結果と決定は `docs/benchmarks/mw1-atlas.md` に書き、共有にするなら実装の PR を 1 つ足す（下の「実装の PR」）
- **フォントと整形:** `TextContext` は UI スレッドに 1 つ（§3.2、行 PL1 の 6 つ目の PR）。窓が増えても 1 つのままである
- **画像のキャッシュ:** 木ごと（§5.0.4）のまま。上限は、その UI スレッドの開いている窓すべてに効く（同じ節）
- **OS の設定:** アプリの段の 1 つのオブジェクト（§6.0）。`WM_SETTINGCHANGE` はトップレベルの窓すべてに届くので、窓が N 個なら N 回読み直すが、値が変わったときだけ 1 回知らせる（§6.0「OS の設定」）。知らせは、開いている窓の核すべてに渡す

#### キーとフォーカス

- **フォーカス:** フォーカスは木ごと（窓の核ごとの `FocusManager`、§7.2）で、どの窓がキーを受けるかは OS の活性化で決まる（窓の核の `Input.SetActive`、§7「キーの入力とフォーカス」）。同時に活性の窓は 1 つである。非活性の窓のノードに `Focus()` を呼ぶと、その木のフォーカスを移すが、OS の窓は活性化しない。窓を前に出すのは `WindowHandle.Activate`（ホストの `IPlatformWindow.Activate`）である。窓が活性になると、その木が覚えていたフォーカスのノードに戻る（今の一つの窓と同じ）。GPUI もフォーカスを窓ごとに持つ（`crates/gpui/src/window.rs` 1288 行目）
- **キーの経路:** キーは活性の窓の木の、フォーカスのあるノードから窓の根まで配る（今のとおり）。持ち主のある窓の経路は、自分の根で終わり、持ち主の木へは続かない。ポップアップ（§7.3 Q14）が開いた側へ続くのは、同じ木の中だからである。Avalonia と GPUI の持ち主のある窓のキーの経路は読んでいない
- **アプリの動作（MW1-f、PR #921 でオーナーが決定）:** どの窓でも効くショートカット（Ctrl+N で新しい窓）のために、`XylemApp.OnAction<TAction>` でアプリの根に動作のハンドラを置く。活性の窓の経路の bubble の最後（窓の根の後）に呼ぶ。経路のどのノードも動作を受けなかった時だけ走る。GPUI のアプリ全体の動作のハンドラ（`cx.on_action`、`crates/gpui/src/app.rs` 2621〜2635 行目の説明「bubble の終わりに走る」）と同じ位置である。GPUI はそれを、フォーカスした窓の経路の capture の前にも回す（`crates/gpui/src/window.rs` 6497〜6520 行目）。ここは bubble だけにする（`OnAction` の既定の段と同じ）。ハンドラは、呼んだ時の今の Scope に属し、その Scope が破棄されると外れる（ノードの `OnAction` と同じ、§2.13「持ち主と外し方」）。始まりの関数の中で呼べば、アプリの根と一緒に生きる
  - 受けられるか（PR #921 でオーナーが決定）: `XylemApp.OnAction` は、行 B1 の Q13 で公開にした `OnActionsOf<T>` と同じ `Func<TAction, bool>? can`（null はいつも受けられる）を取る。メニューとコマンドパレットが動作を受けられるかを問う時（`CanDispatch`、§7「メニューの項目が動作を指す形」）は、問いの経路の窓の根の後に、アプリの段のハンドラにも聞く。`can` は、`OnActionsOf<T>` と同じく問う側の計算の中で走るので、読んだ Signal が変われば問いが計算し直される。テスト（層 5）: アプリの段の `can` が false の間、その動作を指すメニューの項目が Disabled で、Signal で true にすると次のフレームで Enabled になること。経路のノードが受ける時は、アプリの段の `can` を呼ばないこと

#### ポップアップの窓の a11y（行 P10 への約束）

- 行 P10 の別ウィンドウのポップアップ（`WindowedPopupHost`、§7.3）の節は、今どおり持ち主の窓の AccessKit の木に、主の木の後に入れる（§4.4.1「a11y の木」）。ポップアップの HWND には adapter を作らない。Avalonia も、ポップアップの根の peer を `Popup` の peer の子にする（`src/Avalonia.Controls/Automation/Peers/PopupAutomationPeer.cs` 18〜22・27〜40 行目）
- 節の矩形は持ち主の窓のクライアント領域の外に出る。§4.4.1 のとおり、窓の節の `transform` と各節の `bounds` で表せる
- **Avalonia と違う所:** Avalonia のポップアップの窓は `WindowImpl` を継ぎ（`src/Windows/Avalonia.Win32/PopupImpl.cs` 12 行目）、自分の `WM_GETOBJECT` にポップアップの根の peer を返す（`src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 930〜936 行目）。持ち主の木に接いだのと同じ peer なので、UIA の `ElementFromPoint` はポップアップの上でもその節に着く。XylemUI のポップアップの HWND は AccessKit の provider を持たないので、`ElementFromPoint` はポップアップの HWND の既定の provider に着くおそれがある
- **残りの作業（行 P10）:** 実機で、Narrator が別ウィンドウのメニューを読むことと、S10 の形の UIA のクライアントのテストで、ポップアップの上の `ElementFromPoint` が持ち主の木の節を返すことを確かめる（Grill の 8 巡目でオーナーが決定、Issue #914）。別ウィンドウのポップアップは行 P10 で作るので、確かめるのも P10 である。返さなければ、ポップアップの HWND の `WM_GETOBJECT` の答え方を P10 の Grill に持ち帰る
- 一番上の窓と持ち主のある窓は、窓ごとに adapter と a11y の木を持つ（今の窓と同じ。GPUI も窓ごとに adapter を作る、`crates/gpui_windows/src/window.rs` 1084 行目）

#### 窓をまたぐドラッグ

- **持ち場所:** ドラッグの状態（運ぶ値、ドラッグ元、像、ドロップ先、効果）を、窓の `WindowInput` から `AppCore` へ移す。アプリに同時に 1 つのドラッグだけを持つ。GPUI の `active_drag` もアプリの段に 1 つである（`crates/gpui/src/app.rs` 822 行目）。§7「ドラッグ＆ドロップ」の「窓ごとに、同時に 1 つのドラッグだけを持つ」は、行 MW1 から「アプリに 1 つ」になる
- **ポインタ:** ドラッグ元の窓はポインタをキャプチャしたままである。Microsoft の `SetCapture` の頁は、キャプチャした窓の上でボタンを押し、押したままなら、マウスの入力をその窓に送ると書く。タッチとペンは、触れている間 OS がキャプチャする（行 I1a、PR #389）。ドラッグ元の窓の核は、ポインタがクライアント領域の外へ出るたびに、画面の座標（物理画素）で `IPlatformApp.WindowAt` を引く。アプリのほかの窓（一番上の窓か持ち主のある窓）の上なら、その窓の座標に直し、その窓の木でドロップ先を探す（§7「ドロップ先」と同じ規則）。どの窓の上でもなければ、今どおり、ドラッグ元の `External` が中身を返せば OS のドラッグに渡す
- **像:** 像（`DragSourceOptions.Preview`）は、ポインタの下の窓の木に、ドラッグの像の根（§7.3「ドラッグの像の根」）として作る。窓を移るたびに、前の窓の像の根を外し、新しい窓の木で `Preview` を呼び直す。像の Scope はドラッグの Scope の子で、木は窓ごとである（Scope の木と `UiTree` は別、§2.13「部品の関数が木を見つける方法」）。像を窓の外にも描く形（別ウィンドウの像）は、行 P10 の別ウィンドウのポップアップと同じ仕組みになるので、P10 で決める
- **取り消し:** §7 の取り消しの 4 つのうち「窓が非アクティブになったとき」は、アプリのどの窓も活性でなくなった時に読み替える。ドラッグの間は、OS の活性化は変わらない（キャプチャしたまま、ほかの窓を押していない）
- **窓を閉じる:** ドラッグ元の窓が閉じたら、取り消す（`Ended(None)`）。ドロップ先の窓が閉じたら、次の移動でドロップ先を探し直す（§7「ドロップ先のノードが外れたら」と同じ）
- **入れないもの:** パネルを窓の外へ出して浮いた窓にする操作（窓の外へのドロップで新しい窓を作る）は、行 DK1 で決める
- **比べたもの:** GPUI の Windows で、ドラッグ中にポインタの下の窓をどう見つけるかは読んでいない。GPUI はドラッグを OS に渡し、戻ったら戻す口を持つ（`crates/gpui/src/app.rs` 2914〜2970 行目の `hand_active_drag_to_platform`・`restore_platform_drag`・`end_platform_drag`）

#### 変わる契約（§6.0）

行 MW1 の実装の PR が、行 PL1 で入れた契約（§6.0 のコード）を次のように変える。どれも internal で、行 PL1 の 7 つの PR の後に入れる。行 PL1 の PR は変えない（PL1 は Windows の振る舞いを変えない約束で、2 つ目の `OpenWindow` を投げるまま終える）。

- `IPlatformApp.OpenWindow(WindowCore core, WindowSpec spec, IPlatformWindow? owner)`: 窓が開いている間の 2 つ目を投げるのをやめる。窓は今どおり隠して作り、`IPlatformWindow.Show` で見せる（Issue #907 で `show` の引数を外した）。`WindowSpec` は題・論理画素の大きさ・位置（null なら一番上の窓は OS の既定、持ち主のある窓は持ち主の中央）・状態を持つ internal の値で、`WindowOptions` と `OwnedWindowOptions` から作る。`owner` が null でなければ、持ち主のある窓として作る（Win32 は持ち主の HWND を親に渡す）。行 MW1 の 1 つ目の PR
- `IPlatformApp.WindowAt(Vector2 screenPoint)`（物理画素の画面の座標）: その点の一番上のアプリの窓の核を返し、無ければ null。Win32 は `WindowFromPoint` と `GetAncestor(GA_ROOT)` で引き、自分の窓の表で窓の核に直す。4 つ目の PR
- `IPlatformWindow` に `Activate()`、`Destroy()`、`ClientToScreen(Vector2)`・`ScreenToClient(Vector2)`（物理画素）を足す。`RequestClose()` は、今どおり利用者の閉じる操作と同じ要求（`WM_CLOSE`）を出す。`Activate` と `Destroy` は 2 つ目の PR、座標の 2 つは 4 つ目の PR
- `WindowCore` に `CloseRequested()`（ホストが `WM_CLOSE` で呼ぶ）を足し、`AppCore` に窓を登録する入口を足す。2 つ目の PR
- Windows のホストの中: `Win32FrameScheduler` を窓ごとの項目に、`Win32MessageLoop.SetFrameClock` を窓を指す形にし、ループが待つ物を窓ごとに集め、窓ごとの期限の最も早いものをタイムアウトにする。シェーダと状態を `D3D11DeviceResources` に移し、`D3D11Renderer.Create` にそれを渡す（上の「デバイスの共有の物」）。1 つ目の PR
- 変えないもの: `IPlatformSettings`（アプリの段に 1 つのまま）、`IClipboardBackend`（アプリの段に 1 つのまま。持ち主は窓の数によって変わらず、§6.0 が名指す窓である。今はループのメッセージ専用の窓で、行 PL1 の PR 4a（Issue #928）が、クリップボードだけのメッセージ専用の窓に移す。どちらの PR が先に入っても、行 MW1 は持ち主に触れない）、`IAccessibilityBridge`（窓ごと）、`ITextInputPlatform`（窓ごと）
- TSF: `TsfTextInput` は窓ごとに `ITfThreadMgr` を作って活性化する。同じスレッドで 2 回活性化した時の振る舞いは確かめていない（`a11y-multiwindow.md` の MW-Q9 の記録）。2 つ目の PR の本物の窓のテストで、欄を持つ窓を 2 つ開き、両方で IME の変換が確定することを確かめる

#### ヘッドレス

```csharp
// XylemUI.Testing
public sealed class HeadlessApp
{
    public IReadOnlyList<HeadlessWindow> Windows { get; }        // 開いている一番上の窓と持ち主のある窓。開いた順
    public HeadlessWindow OpenWindow(Func<Element> root, WindowOptions? options = null);   // XylemApp.OpenWindow と同じ道
    public int? ExitCode { get; }                                 // アプリが終わっていなければ null
    // 今の Pointer・Keyboard・Ime・Find・FindAll・FindByRole・AccessibilityOf・Popups・Focus・SetActive・SetVisible は、
    // StartAsync が開いた窓（Windows[0]）に効く。その窓が閉じた後に呼ぶと InvalidOperationException
}

public sealed class HeadlessWindow
{
    public WindowHandle? Handle { get; }      // 一番上の窓。持ち主のある窓は null
    public HeadlessWindow? Owner { get; }
    public bool IsActive { get; }
    // HeadlessApp と同じ Pointer・Keyboard・Ime・Find・FindAll・FindByRole・AccessibilityOf・Popups・Focus・SetVisible
    public void SetActive(bool active);       // true なら、ほかの窓を非活性にしてから活性にする（OS と同じく 1 つだけ）
    public void Close();                      // 利用者の閉じる操作（WindowCloseReason.User）。Closing を通る
    public WindowPlacement Placement { get; } // 本物の窓の WindowHandle.Placement と同じ規則（全画面の間は入る前の矩形）
    public void MoveTo(WindowPlacement placement);   // 利用者が動かした・大きさや状態を変えたとき。操作の終わりと同じく PlacementChanged を 1 回上げる
}
```

- **ヘッドレスの位置:** ヘッドレスには OS の画面が無いので、モニタが 1 つの仮の画面を持つ。`HeadlessOptions.Screen`（物理画素の矩形、既定は (0, 0) から 1920 × 1080）が、仮想画面とそのモニタの矩形で、作業領域もそれと同じにする（作業領域の座標と画面の座標の変換は本物の窓のテストで確かめる）。「位置」は、この仮の画面の物理画素の座標で、描画にも入力の座標にも効かない（ヘッドレスの入力の座標は今どおり窓の論理画素、§12.4）。`Position` が null の一番上の窓は (0, 0) に、持ち主のある窓は持ち主の `Placement` の矩形の中央に置く。全画面は仮の画面の矩形を覆う。`MoveTo` は、OS の操作の代わりで、`Width`・`Height` が変われば窓の大きさを変えて `Resize` を通す

- **道:** ヘッドレスの窓も、アプリのコードの `XylemApp.OpenWindow` と `Window` の要素から開く（`AppCore.Current` がヘッドレスのアプリを指す）。ヘッドレスの窓は、窓ごとに `HeadlessScheduler` を持ち、`PumpAndSettle` はすべての窓のフレームを、開いた順に、どの窓にも保留のフレームが無くなるまで回す
- **終わり方:** モードは本物と同じ規則で動き、`ExitCode` に値が入る。`HeadlessOptions.QuitMode`（既定は `LastWindowClosed`。テストは走らせる OS によらない）を足す
- **注入の後:** 今の口と同じく、窓の口も注入の後に UI キューを空にする
- **テスト（はじめの 3 つは Grill の 8 巡目でオーナーが決定、Issue #914。取り消しと `Quit` のテストは PR #921 の決定から）:** 層 5（`XylemUI.Desktop.Tests`、§12.1）で次を確かめる
  - 持ち主を閉じると、持ち主のある窓が消える（`Windows` から外れ、根の Scope が破棄され、`AssertNoLeakedScopes` が通る）。子の `Closing` の取り消しで、持ち主も閉じないこと。聞く順と閉じる順
  - 1 つのシグナルが 2 つの木を 1 つのバッチで動かす。2 つの窓の文字の葉が同じシグナルを読み、`Set` の後の `PumpAndSettle` で、両方の木が新しい値で描かれ、どちらの木の Effect もバッチの閉じた所で 1 回だけ走る
  - 2 つの窓が定常で割り当て 0 である。2 つの窓でそれぞれ遷移を動かし、両方のフレームを回す間の割り当てが 0 バイト（§11.3 の Zero-Alloc のテストと同じ測り方）
  - 窓の間のフォーカスの移動: 窓 B を活性にすると、A のフォーカスしたノードが FocusOut を受けて Focused・FocusVisible・FocusWithin を下ろし（§7「キーの入力とフォーカス」の「ウィンドウの活性化」、`FocusManager.SetActive`）、B の覚えていたノードが FocusIn を受け、キーが B の木に届く。A に戻すと、A の覚えていたノードが FocusIn を受け、B のノードが FocusOut を受ける。FocusOut と FocusIn は窓ごとに 1 回ずつで、順は非活性になる窓が先（OS が `WM_ACTIVATE` を非活性の窓から先に送る順に従う。`HeadlessWindow.SetActive(true)` も、前の活性の窓を先に非活性にする）
  - ハンドラから開いた一番上の窓は、そのハンドラを登録した部分を `Show` で作り直しても閉じない（根の Scope がアプリの根の子であること）
  - モードごとの終わり方（`LastWindowClosed` と `Explicit`）と、`Quit` の取り消し
  - 窓をまたぐドラッグ（4 つ目の PR）: 窓 A のドラッグ元から窓 B のドロップ先へ落とす。座標の注入で再現する（§12.4）
- **位置と状態のテスト（PR #921 のレビュー）:**
  - 2 つ目の PR（本物の窓、`XylemUI.Platform.Windows.Tests`）: 作業領域の座標から画面の座標への変換。タスクバーの位置によらないよう、作業領域の左上が (0, 0) でないモニタの値を偽の `GetMonitorInfo` で入れ、`Placement.Position` が `rcNormalPosition` に作業領域の左上を足した値になり、その値で開き直すと同じ矩形に出ること
  - 2 つ目の PR（本物の窓）: `PlacementChanged` は、`WM_ENTERSIZEMOVE` から `WM_EXITSIZEMOVE` までの間に送った `WM_MOVE` と `WM_SIZE` では上がらず、`WM_EXITSIZEMOVE` で 1 回だけ上がること。`SIZE_MAXIMIZED` と元に戻す時に 1 回ずつ上がること
  - 2 つ目の PR（本物の窓とヘッドレス）: 全画面に入って出ること。入る前の `Placement`（通常の矩形と `Normal`）、全画面の間（同じ矩形と `FullScreen`、`GetWindowPlacement` の全画面の矩形でないこと）、出た後（入る前と同じ矩形と `Normal`）。入るのも出るのも `SetState` で行う。最大化から入った時は、全画面の間の矩形が最大化の前の通常の矩形で、`SetState(Maximized)` で出ると最大化、`SetState(Normal)` で出るとその通常の矩形に戻ること。全画面から `SetState(Minimized)` で最小化し、`SetState(FullScreen)` で全画面に戻ること。全画面の間の `SIZE_MINIMIZED` の後の `SIZE_RESTORED` で全画面に戻り、`SIZE_MAXIMIZED` で最大化へ出ること（本物の窓）。今と同じ状態の `SetState` で `PlacementChanged` が上がらず、変化 1 回で 1 回だけ上がること。`State = FullScreen` で開いた窓の `Placement` が、渡した `Position`・`Width`・`Height` を返すこと
  - 3 つ目の PR（ヘッドレスと本物の窓）: 持ち主のある窓の状態の Signal。アプリが `FullScreen` を書くと全画面に入り、`Normal` を書くと出ること。利用者が最大化すると（本物の窓は `SW_SHOWMAXIMIZED` を OS の操作として送る、ヘッドレスは `MoveTo`）Signal に `Maximized` が書き戻され、その書き戻しで窓の操作がもう 1 度走らないこと（`ShowWindow` の回数を数える）。開く時の Signal の値が初めの状態になること。Signal が null の窓は `Normal` で開くこと
  - 3 つ目の PR（ヘッドレス）: `OwnedWindowOptions.PlacementChanged` が、持ち主のある窓の `MoveTo` で 1 回、`Window` の要素を作った時の Scope の中で呼ばれること（中の `Use` が開いた側の値を返す）。`Position` が null の持ち主のある窓が持ち主の中央に置かれること

#### 定常の割り当て

2 つの窓が動いている間のフレームの道（§2.10、`.cursor/rules/perf.mdc`）は割り当てない。

- 窓ごとの項目は、窓を開く時に作る配列（窓の数で伸びる）に置き、フレームの間は増やさない
- ループが待つ物の配列は、待つ物の上限の大きさで 1 度作り、頼んでいる窓が変わった時に中身を詰め直す（割り当てない）
- 窓の一覧（`AppCore`）は、窓を開く・閉じる時だけ変わる。フレームの道は一覧を `CollectionsMarshal.AsSpan` で読む
- アプリの段のドラッグは、今の窓の段のドラッグ（§7「費用」）と同じく、動くフレームで割り当てない。窓を移る時に像を作り直すのは、作る時の割り当てである
- 確かめ方: 上のヘッドレスのテストと、`XylemUI.E2E` の `frames 600 --tree --windows 2`（同じプロセスで木の場面を 2 つの窓に出す。足す）

#### 測ること

`.cursor/rules/bench.mdc` のとおり、NativeAOT Release で main と交互に、3 回以上ずつ測る。

- 1 つの窓の起動・フレーム・入力の遅延・リサイズ（§6.0「測ること」の場面）が main と変わらないこと（1 つ目の PR）
- 2 つ目の窓を開く時間（`D3D11DeviceResources` を借りるので、シェーダのコンパイルが無い。1 つ目の窓との差を書く）
- 2 つの窓が同時にアニメーションする時の、窓ごとのフレームの間隔と取りこぼし（`frames --windows 2`）。リフレッシュレートの違うモニタがあれば、そこにも 1 つ置く
- 窓 B がアニメーションしている間の、窓 A の入力から表示（`input-latency`、行 R3）
- グリフアトラス（上の「デバイス、アトラス、資源」）

#### 行 MW1 に入れないもの

- ドッキング（パネルを浮いた窓にする、タブにまとめる、窓の外へ出す）: 行 DK1。行 MW1 は、DK1 が使う持ち主のある窓と窓をまたぐドラッグまでを入れる
- 生きた部分木を窓の間で動かすこと: 行 RP1（部分木のつなぎ替え）。窓は窓ごとに `UiTree` を持つ（ノードのアリーナも木ごと）ので、窓をまたぐ移動は木をまたぐ移動であり、ノードの番号、フォーカス、ポインタのキャプチャ、IME の相手、a11y の節の ID、画像のキャッシュ（§5.0.4、木ごと）を、元の木から先の木へ移すことになる。どう移すかは RP1 の設計で決める。もう 1 つの形は、DK1 の浮いた窓を、持ち主の木の 2 つ目の根として別の HWND に描く形（行 P10 の別ウィンドウのポップアップと同じ）で、これなら移動は 1 つの木の中で済む。どちらにするかは RP1 と DK1 の Grill で決める。行 MW1 は、どちらも閉じないために、次を守る: Scope の木は `UiTree` に縛らない（今のとおり、§2.13「部品の関数が木を見つける方法」）、`Element` はどの木のノードかを持つ（同じ）、窓の核と木を 1 対 1 に固定する前提を `AppCore` の外に出さない（窓の一覧は窓の核の一覧で、木の一覧ではない）
- 自前のタイトルバー: 行 TB1
- 外部サーフェス: 行 XS1。デバイスがプロセスに 1 つになっても、契約（§5.0.5）は変わらない
- macOS と Linux のホスト: 行 P06（macOS の `QuitMode.Default` の振る舞いを含む）と行 P04・P05
- 別ウィンドウのポップアップと、その節の実機の確かめ: 行 P10
- モーダルの持ち主のある窓とダイアログを窓に出すか: 行 B7 の Grill の問い（MW1-g）
- トレイ、OS の終了の問い合わせ: 行 D6（OS の終了は D6 の Grill の問い、MW1-g）

#### 実装の PR

行 MW1 の実装は次の 5 つに分け、この順に入れる。行 PL1 の 7 つの PR の後で、行 G1 の後に始める（行 MW1 の文）。どの PR も単独で入れられ、公開の機能を半分だけ出さない。

1. **ループの中の窓ごとのフレームと、プロセスに 1 つのデバイス（公開の API は変えない）:** `Win32FrameScheduler` の窓ごとの項目と、ループが待つ物を集めること、窓ごとのタイマーと期限、`Win32PlatformApp` のデバイスと `D3D11DeviceResources` をレンダラが借りること、`AppCore` とアプリの根の Scope（`AppCore.Current` の置き換えと戻し）、`IPlatformApp.OpenWindow` の 2 つ目を投げるのをやめること。テスト: 本物の窓（`XylemUI.Platform.Windows.Tests`、テストから internal の口で窓を 2 つ開く）で、2 つの窓が両方フレームを受けること、片方を閉じてももう片方の時計が動き続けること、2 つのレンダラが 1 つのデバイスを使い、2 つ目で `D3DCompile` が 0 回であること、Present しない窓の 50 ms の期限が、ほかの窓が動いていても期限どおりに回ること。スケジューラの層のテストで、64 の窓が頼んでいても 2 回の待ちのうちに全部が回ること。層 2 で、`AppCore` のアプリの根と窓の根の親子。測る: 1 つの窓が main と変わらないこと、2 つ目の窓を開く時間、2 つの窓のフレームの間隔、アトラスの測定（決定はオーナー）
2. **一番上の窓の公開の API とヘッドレス:** `XylemApp.OpenWindow`・`Windows`・`Run` の 2 つ目の形・`Quit`・`Provide`・`OnAction`、`WindowHandle`、`WindowOptions` の Core への移動と位置・状態（全画面の入り方と出方、`WindowHandle.Placement` と `PlacementChanged`、`HeadlessWindow.Placement` と `MoveTo`、`HeadlessOptions.Screen`、`WindowHandle.SetState`）、`AppOptions` と `QuitMode`、`WM_CLOSE` から `Closing` への道、`Activate`、`HeadlessApp.Windows`・`OpenWindow`・`ExitCode`・`HeadlessWindow`。テスト: 上の「ヘッドレス」のうち持ち主のある窓とドラッグを除くもの、本物の窓で `WM_CLOSE` の取り消し、2 つの窓の IME の確かめ。サンプル: Todo に「新しい窓」の動作を足す
3. **持ち主のある窓:** `Window` の要素、`OwnedWindowOptions`、Win32 の持ち主の HWND、聞く順と閉じる順、持ち主のある窓のロケールとテーマ、持ち主の中央に出すこと、`OwnedWindowOptions.PlacementChanged`、両方向の `OwnedWindowOptions.State`。テスト: 持ち主を閉じると持ち主のある窓が消えること、部分木のロケールから開いた窓がそのロケールで出ること、取り消しの連鎖、Signal で閉じる時に `Closing` を聞かないこと、本物の窓で持ち主の最小化と z の順
4. **窓をまたぐドラッグ:** ドラッグの状態をアプリの段へ移すこと、`IPlatformApp.WindowAt`、座標の変換、像を窓ごとに作り直すこと。テスト: 窓 A から窓 B へのドロップ、窓を移る時の Leave と Enter、どの窓の上でもない時の OS への持ち出し、ドラッグ元の窓を閉じた時の取り消し。測る: 窓をまたいで動くフレームの割り当て 0
5. **（アトラスを共有すると決めた時だけ）共有するグリフアトラス:** レンダラごとに送った版を持つアトラス。測る: 1 つ目の PR と同じ場面

#### 残っていること

- **測ること:** グリフアトラス（Todo の 2 つと 4 つの窓のメモリ、共有した時の送りの費用）、2 つの窓のフレームの間隔と取りこぼし、2 つ目の窓を開く時間、窓 B のアニメーション中の窓 A の入力から表示、窓をまたぐドラッグの割り当て 0（上の「測ること」と「実装の PR」）
- **本物の窓で確かめること:** 2 つの窓の TSF、持ち主の最小化で隠れた窓の `WM_WINDOWPOSCHANGED`、全画面の間に OS が送る `WM_SIZE`（Win+D とタスクバーでの最小化と戻し、Win+Up。上の「開いた後に状態を変える」）
- **行 P10 で確かめること:** 別ウィンドウのメニューを Narrator が読むこと、ポップアップの上の `ElementFromPoint`（上の「ポップアップの窓の a11y」）

### 6.1 Linuxプラットフォーム層の構造化

SDL3が扱うのはウィンドウ・入力・（部分的な）トレイまでである。通知・xdg-desktop-portal経由の各種ダイアログ・IME・クリップボードの一部・a11yはSDL3の対象外か部分対応にとどまる。Linux Platform層は機能ごとに個別バックエンドを持つ。

```csharp
internal sealed class LinuxPlatform : IPlatformApp   // §6.0。窓ごとの部品（窓、IME、a11y）は、ウィンドウの段（IPlatformWindow）の実装が持つ
{
    private readonly SdlClipboardBackend _clipboard;           // SDL3が対応する範囲、必要に応じてWayland/X11直接補完
    private readonly DBusNotificationBackend _notification;    // freedesktop.org通知仕様、D-Bus経由
    private readonly SdlTrayBackend _tray;                     // §8.6、ベストエフォート
    private readonly XdgPortalBackend _portal;                 // xdg-desktop-portal（ファイルダイアログ等、§8で詳細検討）
}
```

`Notification`・`Portal`と、ウィンドウの段の a11y（AT-SPI）は、いずれもD-Bus IPCを前提とする。SDL3 の窓（§6）と IME（§8.7、SDL3 の text-input-area API）も、ウィンドウの段の実装が持つ。

**補足**: 上記`LinuxPlatform`は概念整理のためのクラス表現であり、実装時は`XylemUI.Platform.Linux`配下で機能ごとに独立したファイル・クラスへ分割する。将来的にfile dialog・open URI・theme・scale factor・monitor等の項目が増えても、単一の巨大クラスに追記し続けるのではなく機能単位で追加できるようにする。

### 6.1.1 Wayland/X11の分離とHiDPI Fractional Scaling

クリップボード・IME・D&D・ウィンドウアクティベーション・カーソル・ポップアップ・モーダル・分数スケーリング・装飾・トレイの挙動はWaylandとX11で実質的に別物である。`LinuxPlatform`のウィンドウ層配下をさらに`WindowSystem`として`Wayland`/`X11`で分岐させる。SDL3がこの差異の多くを吸収するとはいえ、吸収しきれない部分（特にHiDPI）は明示的に設計する。

**Fractional Scaling:** macOSは論理ポイント(2x固定)でOSが仮想化し、Windowsは`WM_DPICHANGED`によるPer-Monitor DPI v2、Waylandでは125%・150%等の分数スケール（`wp_fractional_scale_v1`）がある。`ScaleFactor: float` を第一級市民とし、SDF・グリフアトラスは「論理ピクセル×スケールファクタ」でラスタライズサイズを決める。この値は DisplayList 構築（§5.0）とグリフラスタライズ（§4.1）が共有する。Windows での形は、下の「Windows の表示の倍率」で決める。

**ピクセルスナップ:** 分数スケールでは論理 float 矩形をそのまま GPU へ出すと 1px ボーダーの滲みや隣接コンテナ間の隙間（seam）が出る。責務は次で固定する。

1. Layout 層: 論理ピクセル（float）のまま計算し、丸めない。
2. DisplayList / Renderer 層: 頂点を GPU バッファへ詰める直前（または SDF 内）で `MathF.Round(logicalPos * scaleFactor) / scaleFactor` を適用する。
3. テキスト: 行頭 X だけスナップし、文字の Advance はスナップしない。グリフの横の位置は ¼ 画素に丸め（サブピクセル位置、§5.0.3）、ベースラインは整数の画素に置く。

**Windows の表示の倍率（W1 の Grill でオーナーが決定、Issue #231）:** Flutter・Avalonia・GPUI の Windows の実装を読んで決めた（Issue #231 に行番号）。

- **宣言:** `Win32Window` が最初のウィンドウクラスを登録するとき（最初のウィンドウを作る前）に `SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)` を呼ぶ。アプリは何もしなくてよい（Avalonia はプラットフォームの初期化で呼ぶ。XylemUI の Windows 層でウィンドウより前に必ず通る所は、最初のウィンドウの前である）。初めは `UiThread.Initialize` で呼ぶと書いたが、`UiThread` は OS の型を参照しない Core にあるので、呼ぶ場所を直した（W1 の Q6・Q7 でオーナー決定）。プロセスの DPI の認識は、プロセスが DPI を一度読むと変えられなくなるので、最初のウィンドウより前に DPI を読む API を呼ばない。ウィンドウより前に作れる XylemUI の型（`DirectWriteFontProvider`、`DirectWriteGlyphRasterizer`）が DPI を読まないことは、新しいプロセスで確かめる（PR #232 のレビュー）。アプリのマニフェストで既に宣言されていれば、呼び出しは失敗し、宣言のとおりになる。対象の Windows 11（§1）では、PerMonitorV2 がいつも使える（Windows 10 1703 から使える）。マニフェストだけで宣言する形（GPUI。Flutter はアプリのひな形に任せる）は採らない。XylemUI はライブラリなので、マニフェストはアプリの .csproj の設定次第になるためである
- **倍率:** ウィンドウごとの `ScaleFactor` は `GetDpiForWindow / 96` の float で、丸めない（3 つとも同じ）。ウィンドウを作ったときと `WM_DPICHANGED` で読む
- **表示リストの座標:** `DisplayList` は論理座標で受け取り、書くときにフレームの倍率（`Reset(scale)` で渡す）を掛けて画素に合わせる。表示リストの中身とレンダラは画素のままである（GPUI がシーンを作るときに CPU で倍率を掛けて画素に合わせるのと同じ、`window.rs` 3219〜3234 行目）。
  - 矩形の辺は `MathF.Round(logical × scale)` の画素に置く。上の 2 の「頂点を詰める直前に画素へ合わせる」は、表示リストに書くときに行う
  - `DrawText` は、文字の大きさ × 倍率を `GlyphKey.PixelSize` にする。行頭とペンの位置も倍率を掛けてから、上の 3 のとおりに丸める。返す送り幅は、呼び出し側のレイアウトが論理座標で足すので、論理座標の幅である（PR #232 のレビュー）
- **`WM_DPICHANGED`:** 次の順に扱う。アプリには `ScaleChanged` のイベントで知らせる。
  1. `ScaleFactor` を新しい値にする
  2. 移る先のモニタの `TextRendering` を読む（§5.0.3「ClearType」の「読む単位と時機」）。ウィンドウはまだ前のモニタにいるので、モニタは `MonitorFromWindow` ではなく、提案された RECT の `MonitorFromRect` で決める
  3. Windows が提案する RECT（lParam）を `SetWindowPos` で当てる（3 つとも同じ）。1 と 2 を先にするので、その中で来る `WM_SIZE` の同期の描画（§2.11.1）は、新しい倍率と新しいモニタの描き方で描く。2 を後にすると、ClearType のモードが変わるモニタの間では、1 フレームだけ前のモニタの描き方で描く（PR #232 のレビュー）
  - 倍率が同じモニタへ移ったとき（`WM_DPICHANGED` は来ない）は、`WM_WINDOWPOSCHANGED` で `MonitorFromWindow` が変わったときに `TextRendering` を読み直す。ウィンドウはもう新しいモニタにいる
  - `WM_GETDPISCALEDSIZE` は扱わない（3 つとも扱わない）
- **ウィンドウの大きさ:** `Win32Window` は、クライアント領域の大きさを論理座標で受け取る。作った後に、そのモニタの倍率と枠の厚さ（`AdjustWindowRectExForDpi`）から外の大きさを決め直す（GPUI・Avalonia と同じ。Flutter は作る前に主モニタの倍率を使う）。`ClientSize` と同期の描画が渡す大きさは、レンダラが使うので画素のままである
- **レイアウトの根の大きさ:** `Invalidation.NotifyWindowResized`（§2.4.1）に渡す大きさは論理座標で、ウィンドウと木をつなぐ側が、画素の `ClientSize` を `ScaleFactor` で割って渡す。割り切れなければ小数になり（125 % で 1,001 画素なら 800.8）、レイアウトは上の 1 のとおり丸めない（PR #232 のレビュー）
- **ポインター:** 入力の座標を倍率で割って論理座標にする（Avalonia・GPUI・Flutter）。割るのはハンドラに渡す座標（`PointerEvent.Position` と `LocalPosition`）で、Platform が Core に渡す `PointerInput` と、ヒットテストは、物理画素の座標のまま判定する（§5.0「ヒット領域と `DrawingContext`」の「座標」、R4e の Grill。§7「ポインタの入力」の「座標」、V1c の Grill）。割る倍率は `WindowFrames` が持つウィンドウの今の倍率で、`WM_DPICHANGED` の後は新しい倍率になる

### 6.2 AT-SPIのD-Bus依存

AT-SPIはD-Bus IPCを前提とするプロトコルであり、SDL3はD-Busの生インターフェースを露出しない。したがって`libdbus-1`を動的リンクするか、Unixドメインソケット経由でD-Busワイヤプロトコルを自前実装する必要がある。.NET には Tmds.DBus 等のマネージド D-Bus 実装もあるが、AT-SPI と通知だけのために追加の依存を持つ利点は小さい。

**採用: `libdbus-1`を動的リンク。** fontconfig（§8.11）と同じ理由（実機のD-Busセッションバスと通信する必要があり、静的同梱では実機の状態と整合しない）で動的リンクとする。§9の依存ライブラリ一覧に記載する。

### 6.3 Linuxバイナリのglibc互換性戦略

**自己完結した実行ファイルであっても、NativeAOT の成果物が要求する`glibc`のバージョンが配布先ディストリビューションより新しい場合は起動できない。** NativeAOT の Linux 向け出力はビルド環境の glibc にリンクされる。

**採用: 古い世代のglibcをベースラインとしたコンテナ環境でビルドする。** 具体的な最小サポートバージョンは、対象ユーザー層の実際のディストロ分布を見てから確定するが（現時点でRocky Linux 8やUbuntu 20.04相当のglibcを想定。.NET 10 の NativeAOT がサポートする下限とも照合する）、CI（`build-linux.yml`）のビルドコンテナをこのベースラインに固定し、新しいglibc環境でビルドして古い環境で動かないという事故を防ぐ。Microsoft が配布しているクロスビルド用コンテナイメージの利用を第一候補とする。muslベースの完全静的バイナリ化（`linux-musl-x64`）は将来的な選択肢として残すが、glibc動的リンク前提のfontconfig/libdbus-1（§6.2/§8.11）と相性が悪くなるため、v1では採用しない。

**ICU 依存の排除:** .NET は Linux でグローバリゼーションに `libicu` を動的に読み込む。§0.1 のとおりフレームワーク本体はカルチャ依存 API を使わないため、テンプレートの既定で `InvariantGlobalization=true` を設定し、`libicu` を配布先に要求しない。ロケールに応じた日付と数値の書式は、フレームワークが CLDR から作った表で出すので（§4.11）、そのために無効化する必要は無い。

---

## 7. 入力 / インタラクション

- **イベントディスパッチ**: DOM方式（capture+bubble）を採用。モーダルのフォーカストラップとグローバル/ローカルショートカットの共存に伝播の概念が必須で、WPF/Avaloniaも同じ理由でTunneling+Bubblingを採用している。Fine-grained reactive（§2）の各ノードが自スコープでハンドラを登録する設計とも整合する。メッセージキュー方式(Elm)は中央集権的でノード単位に閉じる設計思想と衝突するため却下。
- **ヒットテスト**: v1 の正本は DisplayList 構築と同時に作るフラットな `HitTestList` である。`HitTestList` は、表示リストの中のヒット領域の一覧（`DisplayList.HitEntries`、R4e）を指す呼び名で、その名前の型は無い（PR #319 のレビュー）。入力は直近完成リストを末尾（最前面）から走査する。ポップアップ（P02d、§7.3）があれば、描画ルートごとのリストを手前のルートから順に走査し、最後に主のリストを走査する。祖先への木登りはしない。空間索引は持たない。将来 Canvas 等で O(N) がボトルネックになった場合に備え `IHitTester` で差し替え可能にしておく。木探索実装は将来の `TreeHitTester` 用であり、v1 の入力経路では使わない。ヒット領域は矩形と角丸の矩形で、任意のパスの当たり判定は行 R5 で入れる（§5.0「描く語彙とオフスクリーンの層」、D10 の Grill）。項目は表示リストの状態の番号を通して角丸のクリップを判定し、描画と同じ距離の式で角まで判定する（§5.0「層・クリップ・変換・`DrawingContext` の API」、R4c の Grill。`HitTestList` は行 R4e で作る）。

**Transform とクリップ:** 項目は表示リストの状態の番号を持ち、変換とクリップを写さない（R4e の Grill）。判定は、点を状態の変換の逆（`Matrix3x2.Invert`。逆行列が無い変換の中では何も当たらない）でノードの座標に移し、ノードの角丸と、状態のまとめた矩形と角丸のクリップを、描画と同じ距離の式で試す。クリップの層の中の項目は、層を重ねる状態も試す。

**HitTestList の無効化:** Paint とは別の寿命を持たせない。次のいずれかが変わったら DisplayList と同時に再構築する。

```text
HitTestList is valid iff the producing frame's
  layout / descendant_layout / paint（clip） / transform / children / materialization
  versions match the current node versions used by BuildDisplayList.
```

描画ルートごとのリスト（§7.3）では、この条件をルートの部分木のノードで見る。作り直さなかったルートのリストは、前のフレームのまま正しい。スクロール offset（`ChangeKind.TransformProp`）だけでも再構築する。pointer move だけでは Layout/DisplayList を走らせないが、ヒット判定は常に直近完成のリストを使う。

```csharp
internal readonly record struct HitTestEntry(
    NodeHandle Node,
    float Left, float Top, float Right, float Bottom,   // ノードの矩形（命令と同じ座標: 物理画素、移動を足し、画素に置いた値）
    CornerRadii Radii,             // ノードの角の半径（物理画素、R4c の Grill）
    int State,                     // 表示リストの状態の番号（R4d の StateRecord）。状態の外なら -1
    int Group);                    // 項目を囲む最も内側のクリップの層のグループの番号。無ければ -1（層を重ねる状態をたどる）

// DisplayList が持ち、同じ Reset で空にする。配列は使い回す（R4e の Grill）。
internal NodeHandle HitTest(int x, int y)   // DisplayList のメソッド。Win32 のクライアント座標の画素を、その中心で試す
{
    // 末尾(最前面)から走査。ノードの角丸と、状態のクリップと、囲むクリップの層の状態に収まった最初のノードを返す。
    // 無ければ default（どのノードにも当たらない）
    var center = new Vector2(x + 0.5f, y + 0.5f);
    ReadOnlySpan<HitTestEntry> entries = HitEntries;
    for (int i = entries.Length - 1; i >= 0; i--)
    {
        ref readonly HitTestEntry entry = ref entries[i];
        if (Holds(entry, center)) return entry.Node;
    }
    return default;
}
```
- **ドラッグ&ドロップ**: アプリ内はポインタキャプチャ＋独自視覚フィードバックで自前実装（Flutter と GPUI と同じ方式）。アプリ外とは、Windows では OLE の `IDropTarget` と `DoDragDrop` でつなぐ。形は下の「ドラッグ＆ドロップ」（行 DD1）に書く。
- **カーソル形状**: ノードごとに `Cursor: CursorKind?` を持たせ、当たったノードから祖先へたどって最初に値を持つノードの形を、ヒットの結果が変わったときに OS に反映する（下の「ポインタの入力」の「カーソル」、V1c の Grill）。選べる領域（§4.10）に加わる文字の葉は、自分が値を持たなければ I ビームを持つものとして数える。
- **ジェスチャー認識**: 基本ポインタイベントのみをコア機能とし、マルチタッチジェスチャーはオプション拡張として分離（v1のブロッカーにしない）。

**段階的な入力パイプライン**: pointer/mouse/touch/pen/keyboard/IME/drag-drop/gesture/pointer capture/focus/shortcutを単一のモデルで扱うと肥大化するため、明確な段階に分ける。

```text
RawInput（OS固有のイベント）
   ↓
PlatformInput（§6のプラットフォーム層が正規化）
   ↓
PointerEvent / KeyEvent / TextInputEvent（§7が扱う統一イベント型）
   ↓
GestureRecognizer（オプション拡張、マルチタッチ等）
   ↓
Widget event（capture/bubbleでコンポーネントに配送）
```

統一イベント型（`PointerEvent` 等）は高頻度に発生するため、`readonly struct` とし、ハンドラへは `in` で渡す。

**ポインタキャプチャとモーダル境界の優先順位**: §7.2の`IsModal`なスコープは「スコープ外へのフォーカス移動を断り、外のノードへのポインタを遮る」が、これとポインタキャプチャが衝突するケースを定める。モーダルダイアログ内のスライダーをドラッグしたまま、マウスがダイアログ矩形の外（あるいはウィンドウ外）まで大きく移動した場合、遮断ルールが優先されるとポインタ移動イベントがキャプチャ先に届かなくなり、`PointerUp`まで取りこぼしてドラッグ状態が解除不能になるという典型的なUIバグが発生する。**明確な優先規約: アクティブなポインタキャプチャは、モーダル境界による遮断より常に優先される。** キャプチャ中のポインタ対象ノードがモーダルスコープ内部に属している限り、グローバルなポインタ移動および`PointerUp`は、モーダル境界の内外を問わず常にキャプチャ先へバイパス配送する。この例外規約はイベントルーティングパイプライン（§7.2の captureフェーズ処理）に組み込む。P02d では、モーダルの根が窓全体のヒット領域で後ろを遮り（§7.3「閉じ方」）、キャプチャ中の Move と Up は当たりによらずキャプチャ先へ送る（§7「ポインタの入力」）。モーダルを開いたときに後ろのノードが持っていたキャプチャは外す。

**ポインタの入力（V1c の Grill でオーナーが決定、Issue #318）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。以下、Flutter のパスは `packages/flutter/lib/src/` から、Flutter の Windows の組み込みは `engine/src/flutter/shell/platform/windows/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。GPUI の Windows の層は、この版で `gpui_windows` の crate に移っている。型は V1c で internal として入れ、V1d で `PointerEvent`・`PointerEventKind`・`EventPhase`・`PointerButton`・`PointerButtons`・`KeyModifiers`・`PointerType`・`PointerHandler`・`CursorKind` を公開した（§2.13「部品の API」、V1d の Grill）。`NodeHandle` は internal のままなので、公開した `PointerEvent` の `Target` と `CurrentTarget` は、木とノードの組の `Element` を返す（V1d の実装。公開の型が internal の型を見せると CS0053 になる）。`PointerInput`・`IPointerPlatform`・`WindowInput`・`NodeInput` は internal のまま。

```csharp
// Platform が正規化して Core に渡す 1 つの入力（上の図の PlatformInput）
internal readonly record struct PointerInput(
    PointerInputKind Kind,      // Move / Down / Up / Leave（ウィンドウから出た）/ CaptureLost（キャプチャを奪われた）/ Wheel（V2）/ PanStart・PanUpdate・PanEnd（I1c）
    int X, int Y,               // Win32 のクライアント座標（物理画素。Wheel は lParam の画面の座標を ScreenToClient で直す）。Leave と CaptureLost では使わない
    PointerButton Button,       // Down と Up で変わったボタン。ほかでは None
    PointerButtons Buttons,     // 今押されているボタン
    KeyModifiers Modifiers,     // Control・Shift・Alt
    int ClickCount,             // Down と Up だけ。Platform が数える（下の「Click」）
    TimeSpan Timestamp,         // Platform がメッセージを受けた時刻（Stopwatch）
    PointerType PointerType,    // Mouse / Touch / Pen
    Vector2 Delta);             // Wheel の量（論理画素、正は位置が増える向き、§3.4.1、V2）。I1c からは PanUpdate のパンの量も入れる（論理画素、指の動きの向き）。ほかの種類では 0

public enum PointerButton : byte { None, Left, Right, Middle, XButton1, XButton2 }
[Flags] public enum PointerButtons : byte { None = 0, Left = 1, Right = 2, Middle = 4, XButton1 = 8, XButton2 = 16 }
[Flags] public enum KeyModifiers : byte { None = 0, Control = 1, Shift = 2, Alt = 4 }
public enum PointerType : byte { Mouse, Touch, Pen, Touchpad }   // Touchpad は I1c
public enum PointerEventKind : byte { Down, Up, Move, Enter, Leave, Cancel, Click, Wheel, PanStart, PanUpdate, PanEnd }   // Wheel は V2、Pan の 3 つは I1c

// ハンドラに渡すイベント。in で渡す。V1d で公開した（§2.13）
public readonly struct PointerEvent
{
    public PointerEventKind Kind { get; }
    public Element Target { get; }           // 経路の元のノード（当たったノードか、キャプチャしたノード）
    public Element CurrentTarget { get; }    // 今呼んでいるハンドラのノード（DOM の currentTarget、PR #319 のレビュー）
    public Vector2 Position { get; }         // ウィンドウの論理座標（物理画素を ScaleFactor で割った値）
    public Vector2 LocalPosition { get; }    // ハンドラのノードの論理座標（下の「座標」）
    public Vector2 WheelDelta { get; }       // Wheel の量（論理画素、正は位置が増える向き）。ほかの種類では 0（V2、§3.4.1）
    public PointerButton Button { get; }
    public PointerButtons Buttons { get; }
    public KeyModifiers Modifiers { get; }
    public int ClickCount { get; }
    public TimeSpan Timestamp { get; }
    public PointerType PointerType { get; }
    public void StopPropagation();           // 経路の残りのハンドラを呼ばない。配送の状態（class）への参照を通して書く
}

public delegate void PointerHandler(in PointerEvent e);

// ハンドラ・カーソル・遮る印。持つノードだけが UiNode.Input に参照を持つ（NodeVisual と同じ作り方）
internal sealed class NodeInput
{
    public CursorKind? Cursor { get; internal set; }
    public bool BlocksPointer { get; internal set; }
    // ハンドラの一覧（種類・フェーズ・デリゲート）と、そのフレームに書いたヒット領域の項目の番号
}

public enum CursorKind : byte
{
    Arrow, IBeam, Hand, Crosshair, Wait, Progress, Help, NotAllowed,
    ResizeAll, ResizeEW, ResizeNS, ResizeNWSE, ResizeNESW,
}

// UiTree に足す。前と等しい値なら何もしない。違えば ChangeKind.Color で表示リストとヒット領域を作り直す
public void AddPointerHandler(NodeHandle node, PointerEventKind kind, EventPhase phase, PointerHandler handler);
public bool RemovePointerHandler(NodeHandle node, PointerEventKind kind, EventPhase phase, PointerHandler handler);
public void SetCursor(NodeHandle node, CursorKind? cursor);
public void SetBlocksPointer(NodeHandle node, bool blocks);

// Platform が実装する（Core は OS の型を参照しない）
internal interface IPointerPlatform
{
    void Capture();                          // Win32 の SetCapture
    void ReleaseCapture();                   // Win32 の ReleaseCapture
    void SetCursor(CursorKind cursor);
}

// ウィンドウ 1 つの入力を配る
internal sealed class WindowInput
{
    public WindowInput(UiTree tree, WindowFrames frames, IPointerPlatform platform);
    public void Handle(in PointerInput input);   // Platform がウィンドウ手続きから呼ぶ
    internal void Rehit();                       // WindowFrames が、表示リストを作り直したフレームの後に呼ぶ
}
```

- **Win32 のメッセージ:** マウスは `WM_MOUSEMOVE` と `WM_LBUTTONDOWN` などのボタンのメッセージで受ける。ウィンドウから出たことは `TrackMouseEvent(TME_LEAVE)` と `WM_MOUSELEAVE` で知る（入ったときに 1 回だけ頼む）。キャプチャは `SetCapture` と `ReleaseCapture` で取る。`WM_CAPTURECHANGED` は、自分で放したときを除いて、奪われた知らせ（CaptureLost）にする
  - Avalonia はマウスを `WM_MOUSE*` で受け、`WM_POINTER` は、アプリがマウスを pointer に入れたときだけマウスに使う（`Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 283・318・349 行目などで `IsMouseInPointerEnabled` なら抜ける。`EnableMouseInPointer` は呼ばない）。`TrackMouseEvent` は 358〜369 行目、`WM_CAPTURECHANGED` は 452〜470 行目
  - GPUI もマウスに `WM_POINTER` を使わない（`gpui_windows/src/events.rs` 112〜149 行目）。`TrackMouseEvent` は 1414〜1436 行目、`SetCapture` はどのボタンでも押したとき（476 行目）、`ReleaseCapture` は離したとき（506 行目）
  - Flutter は `WM_POINTER*` でタッチ・ペン・マウスを受け（`flutter_window.cc` 613〜676 行目）、`WM_MOUSEMOVE` も受ける（678〜698 行目）
  - OS がタッチとペンから作るマウスのメッセージは、マウスとして受ける。`PointerType` は `GetMessageExtraInfo()` の印で入れる。`& 0xFFFFFF00` が `0xFF515700` ならタッチかペンで、`0x80` のビットが立っていればタッチ（Flutter の `flutter_window.cc` 56〜69 行目と同じ判別。Flutter はこの印のメッセージを捨て、`WM_POINTER` で受ける）。`WM_POINTER` でタッチとペンを受ける形（複数のポインタ、筆圧、傾き）は行 I1 で入れた。I1a からは、この印のメッセージを Flutter と同じく捨て、タッチとペンは `WM_POINTER` で受ける（下の「タッチとペン」）
  - 修飾キーは、Control と Shift を `wParam` の `MK_CONTROL`・`MK_SHIFT` から読み、`wParam` に無い Alt を `GetKeyState(VK_MENU)` から読む（PR #319 のレビュー）。K1 で足す Meta（Windows キー）も、`wParam` に無いので `GetKeyState(VK_LWIN)`・`GetKeyState(VK_RWIN)` から読み、ポインタのイベントとキーのイベントで `Modifiers` の意味をそろえる（PR #352 のレビュー）
  - ホイール（`WM_MOUSEWHEEL`・`WM_MOUSEHWHEEL`）は V2 で入れる（§3.4.1「スクロールする箱」、V2 の Grill）。`wParam` の上の語が、符号付きの回した量（`WHEEL_DELTA` 120 で 1 ノッチ）。`lParam` の位置は画面の座標なので、`ScreenToClient` でクライアントの座標にする（ほかのマウスのメッセージはクライアントの座標）。下の語の `MK_*` のボタンとキー、`GetMessageExtraInfo` の印は、ほかのマウスのメッセージと同じに読む。Avalonia（`Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 403〜433 行目）と GPUI（`gpui_windows/src/events.rs` 543〜628 行目）も、`lParam` を画面の座標として読む。量は論理画素の `PointerInput.Delta`（V2 では `WheelDelta`。I1c でパンの量と同じ欄にした）にして Core に渡す
- **イベントの種類:** Down・Up・Move・Cancel・Click・Wheel（V2）は経路で配る。Enter と Leave は、ホバーの集合に入ったノードと出たノードに 1 回ずつ送る直接のイベントで、伝播しない。直接のイベントは、登録したフェーズによらず、そのノードのハンドラだけを呼ぶ。Avalonia の `PointerEntered`・`PointerExited` は Direct で（`Avalonia.Base/Input/InputElement.cs` 107〜219 行目）、Flutter の Enter と Exit は MouseTracker が注釈ごとに作る（`gestures/mouse_tracker.dart` 399〜428 行目）。Cancel は、キャプチャを奪われたときに送る（Avalonia の `PointerCaptureLost`、Flutter の `PointerCancelEvent`）
- **座標:** ヒットテストは物理画素の座標のまま試す（§5.0「ヒット領域と `DrawingContext`」の「座標」）。`Position` は物理画素を `WindowFrames` の倍率で割った論理座標で、Avalonia（`WindowImpl.AppWndProc.cs` 1398〜1401 行目の `DipFromLParam`）・GPUI（`gpui_windows/src/util.rs` 151〜156 行目の `logical_point`）・Flutter（`gestures/converter.dart` 62〜80 行目）と同じく、画素の中心に寄せない。`LocalPosition` は、ハンドラのノードのヒット領域の項目の状態の変換の逆で `Position` を戻し、ノードの境界の箱の左上を引いた値である。ハンドラを持つノードは必ずヒット領域を書く（§5.0）ので、項目はある。ただし、直近のフレームでヒット領域を書かなかったノード（直近のフレームの後に初めてハンドラを足した祖先が、次のフレームの前に経路に入るときなど）では、`LocalPosition` は NaN になる。木から外したノードは解放されるので、Leave も届かない（PR #340 のレビュー）。公開の API の XML ドキュメントにそう書く（V1d の Grill）。Flutter は `localPosition`（`gestures/events.dart` 326 行目）、Avalonia は `GetPosition(relativeTo)`（`Avalonia.Base/Input/PointerEventArgs.cs` 86〜114 行目）を持つ。GPUI はウィンドウの座標だけを渡す
- **届ける時機:** `Handle` は、ウィンドウ手続きがメッセージを受けたその場で、直近に完成した表示リストのヒット領域で試し、ハンドラを呼ぶ。3 つとも同じである（Avalonia の `PresentationSource.Input.cs` 19〜41 行目、GPUI の `gpui/src/window.rs` 2041〜2049 行目、Flutter の `gestures/binding.dart` 302〜311 行目。Flutter のリサンプリングは既定で切ってある、610 行目）。`WM_MOUSEMOVE` の間引きは OS に任せる。1 回の `Handle` の全体（Enter・Leave と、経路の配送）を 1 つの `Batch` で包み、Effect はその後に流れる（§2.2）。ハンドラが変えた木は次のフレームで描かれ、その前に来たイベントは古いヒット領域で試す（§2.10 の「直近完成」）
- **経路:** 元のノードから木の親をたどって経路を作り、capture のフェーズは根から元へ、bubble のフェーズは元から根へ呼ぶ（§7 の DOM 方式）。経路は使い回す配列に、配送の前に作る。ハンドラがノードを外しても、外されたノードは `TryGet` で飛ばす（§2.5 の「ソフトな文脈」）。`StopPropagation` の後は、同じフェーズの残りも、bubble も呼ばない（GPUI の `gpui/src/window.rs` 5930〜5980 行目で、Capture の中で止めると Bubble も飛ぶ。Avalonia は `Handled` で、`handledEventsToo` のハンドラだけは呼ぶ、`Avalonia.Base/Interactivity/EventRoute.cs` 158〜160 行目）。Flutter は葉から根へ呼ぶだけで、止める仕組みを持たない（`gestures/binding.dart` 497〜534 行目）
- **ハンドラの例外:** ハンドラが投げた例外は `ReactiveRuntime.UnhandledExceptionHandler` に渡し、経路の次のハンドラへ続ける（§2.2 の Effect と同じ）。ウィンドウ手続きの外へは出さない（§2.11.1）。Flutter は例外を `FlutterError.reportError` で報告して次の項目へ続ける（`gestures/binding.dart` 506〜533 行目の `dispatchEvent`）
- **キャプチャ:** どのボタンでも、キャプチャが無いときに押したら、当たったノードへ暗黙にキャプチャし、`IPointerPlatform.Capture` を呼ぶ。キャプチャ中の Move・Down・Up は、当たりによらず、キャプチャしたノードを元に経路を作る。Wheel は、キャプチャ中も当たったノードから配る（§3.4.1「スクロールする箱」、V2 の Grill）。すべてのボタンを離した Up を配った後に放す。CaptureLost では、キャプチャしたノードに Cancel を経路で配って放し、Pressed を下ろし、Click を取り消す。キャプチャしたノードが外されていたら、黙って放す。§7 の「キャプチャはモーダル境界より優先する」は、この経路で満たす
  - Avalonia はどのボタンでも押したときに暗黙に取り、Move・Up をキャプチャした要素に送る（`Avalonia.Base/Input/MouseDevice.cs` 144〜148・183・207 行目）。Win32 の `SetCapture` も取る（`Windows/Avalonia.Win32/Input/WindowsMouseDevice.cs` 36〜45 行目）
  - Flutter は Down のヒットテストの結果を Up まで使い回し（`gestures/binding.dart` 363〜376・437〜444 行目）、`SetCapture` は左ボタンだけで取る（`flutter_window.cc` 738〜745 行目）
  - GPUI は経路を持たず、すべてのリスナーにすべてのイベントを送る。`capture_pointer` で取ると、そのヒットボックスは常に hover 扱いになる（`gpui/src/window.rs` 784〜804・3366〜3384 行目）
  - 明示のキャプチャの API は、行 DD1 で `PointerEvent.Capture` として入れる（下の「ドラッグ＆ドロップ」の「明示のキャプチャ」）
- **Click:** 左ボタンの Down を配ったとき、その元のノードを覚える。左ボタンの Up を配った後、離した点のヒットテストが覚えたノードかその子孫に当たれば、覚えたノードを元に Click を bubble で配る。当たらなければ配らない。動いた距離では取り消さない
  - Avalonia の `Button` は、離した点のヒットテストが自分か子孫を含むときだけ Click にする（`Avalonia.Controls/Button.cs` 439〜454 行目）
  - GPUI は、Up のときに押した要素のヒットボックスが hover でなければ取り消す（`gpui/src/elements/div.rs` 3087〜3103 行目）
  - Flutter のタップは、Down からの距離が 18 論理画素（マウスでも `kTouchSlop`）を超えると取り消し、外へ出たことでは取り消さない（`gestures/recognizer.dart` 721〜741 行目、`gestures/constants.dart` 65 行目）
  - 右と中のボタンは Down・Up で受ける。GPUI は右と中に aux の Click を持つ（`gpui/src/elements/div.rs` 3104〜3128 行目）。要る部品が出たら足す
  - `ClickCount` は Platform が Down で数え、Up は同じ値を使う。同じボタンで、`GetDoubleClickTime` の時間の中で、`SM_CXDOUBLECLK`・`SM_CYDOUBLECLK` の範囲の中なら 1 つ増やし、そうでなければ 1 に戻す（GPUI の `gpui_windows/src/window.rs` 1290〜1356 行目と同じ。Avalonia は OS のダブルクリックの時間と大きさで数える、`MouseDevice.cs` 150〜165 行目。Flutter は自前の 300 ms、`gestures/constants.dart` 35 行目）
- **ホバー:** ホバーの集合は、当たったノードとその祖先である。キャプチャ中は、当たったのがキャプチャしたノードかその子孫のときだけ、キャプチャしたノードとその祖先で、それ以外は空である（Avalonia は、当たった要素がキャプチャした要素でなければ何も pointer-over にしない、`Avalonia.Base/Input/PointerOverPreProcessor.cs` 114〜117 行目）。`Handle` の始めに今の点で集合を求め、出たノードに内側から順に Leave、入ったノードに外側から順に Enter を送り（Flutter の `mouse_tracker.dart` 399〜428 行目と同じ順）、Hovered のフラグを付け替える。Leave（ウィンドウから出た）では、キャプチャが無ければ集合を空にする。キャプチャ中は `WM_MOUSEMOVE` がウィンドウの外でも届くので、それで決める
- **当て直し:** 表示リストを作り直したフレームでは、Present の後に `WindowFrames` が `Rehit` を呼ぶ。`Rehit` は最後のポインタの位置（ウィンドウの中にあるとき）で集合を求め直し、Enter・Leave とフラグとカーソルを更新する。Move は送らない。`Handle` と同じく全体を 1 つの `Batch` で包み、ハンドラの例外も同じに扱う。Enter・Leave を送っている間に来た当て直し（ハンドラがその場でフレームを回したときの `Rehit`、ハンドラの中で回したメッセージ）は、その場では行わず、送り終えてから最後のポインタの位置で行う。送っている間の鎖を書き換えないためである（PR #327 のレビュー）。ハンドラが付けた印は、フレームの手順 3 で入れ替えた後の `PaintUpdates` に入るので、次のフレームを頼む。変われば印が付き、次のフレームを頼む。3 つとも、ポインタが動かなくても、絵が変わったら当て直す（Flutter は毎フレームの後の `updateAllDevices`、`rendering/binding.dart` 557〜576 行目。Avalonia は描いた後の `SceneInvalidated`、`Rendering/Composition/CompositingRenderer.cs` 197〜207 行目。GPUI は描く途中の `mouse_hit_test`、`gpui/src/window.rs` 3740 行目）
- **擬似状態のフラグ:** Hovered はホバーの集合のノードに立てる。Pressed は、左ボタンの Down で、キャプチャしたノードとその祖先に立て、左ボタンの Up と CaptureLost で下ろす。外へ出ても押下のままである（GPUI の active は、どの Up でも下ろすまで残る、`gpui/src/elements/div.rs` 3233〜3270 行目。Avalonia の `IsPressed` は、離すかキャプチャを失うまで残る、`Button.cs` 439〜469 行目）。フラグが変わっても、その状態の `PaintStyle`（§2.13）を持つノードにだけ `ChangeKind.Color` の印を付ける。Disabled のノードには Hovered も Pressed も立てない。Focused・FocusVisible・FocusWithin・Disabled は、下の「キーの入力とフォーカス」に書く（K1）
- **遮る印:** `BlocksPointer` は、ハンドラ・カーソル・ホバーの見た目が無くてもヒット領域を書くノードの印である。`HitTest` は最前面の 1 項目だけを返すので、ヒット領域を書いたノードは、それだけで後ろのノードを遮る。当たったら、そのノードから木の祖先へ経路を作る。Flutter の `HitTestBehavior.opaque` と同じく祖先に届く（`rendering/proxy_box.dart` 148〜195 行目）。GPUI の `BlockMouse` は、祖先のヒットボックスも遮る。親は子より先にヒットボックスを入れ（`gpui/src/elements/div.rs` 2390〜2398 行目で、子を prepaint する前に `insert_hitbox`）、当てるときは後ろから試して `BlockMouse` で止まる（`gpui/src/window.rs` 1165〜1187 行目）が、ここでは経路を木で作るので祖先に届く。当たっても後ろへ通す印は、ポップアップの行 P02d で `.HitTestVisible(false)` にした（部分木がヒット領域を書かない。Flutter の `translucent` は採らない、§7.3「後ろへ通す印」）
- **カーソル:** カーソルを求める元は、キャプチャ中はキャプチャしたノード、そうでなければ当たったノードである。元から祖先へたどり、最初に `NodeInput.Cursor` を持つノードの形を使う。どれも持たないか、どこにも当たらなければ `Arrow`。求めた形が前と変わったら `IPointerPlatform.SetCursor` を呼ぶ。Win32 は `WM_SETCURSOR` が `HTCLIENT` のとき今の形で `SetCursor` して `TRUE` を返し、ほかは `DefWindowProc` に渡す
- **テキストの中のリンク（§4.8、D9 の Grill）:** リンクを持つテキストの葉の上の Move と Down では、位置を文字の当たり判定（§4.3 の `HitTestText`）で文字の位置にし、その位置のリンクを引く。リンクのカーソル（既定は手の形）は、葉と祖先のカーソルより先に選ぶ。リンクのホバー（`onEnter`・`onLeave`）と Click は、ノードのホバーと Click とは別に、§4.8 のとおり配る（行 T12）
  - Avalonia はカーソルを継承し、キャプチャ中はキャプチャした要素から求める（`Avalonia.Base/Input/PointerOverPreProcessor.cs` 248 行目）
  - Flutter はヒットした経路で最初の、defer でないカーソルを選ぶ（`services/mouse_cursor.dart` 61〜80 行目）
  - GPUI は描いた後と、ヒットテストが変わったときに反映する（`gpui/src/window.rs` 3554・5932〜5935 行目）
  - `CursorKind` の形は、Win32 の `IDC_*` にそれぞれある形だけにする（`IDC_ARROW`・`IBEAM`・`HAND`・`CROSS`・`WAIT`・`APPSTARTING`・`HELP`・`NO`・`SIZEALL`・`SIZEWE`・`SIZENS`・`SIZENWSE`・`SIZENESW`）。Linux と macOS の形は、その行で対応を書く
- **費用:** 経路の配列・ホバーの集合の 2 つの配列は使い回し、足りないときだけ伸ばす。定常状態の Move・Enter と Leave・Click と、`Rehit` は割り当て 0（§11.3 の Zero-Alloc の場面「ホバーの出入り」）
- **確かめ方:**
  - Core: 作った表示リストに `PointerInput` を入れて確かめる（§12.4 の注入と同じ入口）。capture と bubble の順、`StopPropagation`、キャプチャ（外へ出た Move と Up、CaptureLost、キャプチャしたノードを外したとき）、Click の条件、Enter と Leave の順、Hovered と Pressed の立ち方と印、カーソルを求めること、ハンドラの例外、`Rehit`、`LocalPosition`（変換の中）
  - Platform: 本物のウィンドウに `SendMessage` で `WM_MOUSEMOVE`・`WM_LBUTTONDOWN`・`WM_LBUTTONUP`・`WM_MOUSELEAVE`・`WM_CAPTURECHANGED`・`WM_SETCURSOR` を送り、論理座標・ボタン・修飾キー・`ClickCount`・`PointerType`・キャプチャを確かめる。Alt は `SendMessage` では作れない（キーの状態はメッセージに乗らない）ので、メッセージを `PointerInput` に直す関数に Alt の状態を引数で渡す形にし、その関数を直接確かめる
  - WARP: ホバーと押下の絵と、変換・不透明度の絵を CPU の基準と比べる（§5.0）
  - 費用: `benchmarks/XylemUI.E2E` にホバーの出入りの場面を足し、イベント 1 つの配送の µs、深さ 50 の経路の配送、ホバーで変わるフレームの段ごとの時間を測る。どれも割り当て 0

**タッチとペン（I1 の Grill でオーナーが決定、Issue #384）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter の Windows の組み込みは `engine/src/flutter/shell/platform/windows/` から、Flutter の枠組みは `packages/flutter/lib/src/` から、Avalonia の Win32 の層は `src/Windows/Avalonia.Win32/` から、Avalonia の入力は `src/Avalonia.Base/Input/` から、GPUI の Windows の層は `crates/gpui_windows/src/` から書く。実装は 3 つに分け、この順に入れる。I1a は `WM_POINTER`・複数のポインタ・ペンの値・タッチのタップ、I1b はタッチのドラッグでのスクロールと慣性、I1c は DirectManipulation で受けるタッチパッドのパンと慣性である。複数の指のジェスチャー（ピンチ・長押し・DirectManipulation の拡大）は、この統一したポインタの上に、行 I2 で組む（§8.10）。

```csharp
// PointerInput に足す（上の「ポインタの入力」の形に続けて）
internal readonly record struct PointerInput(
    /* … V1c と V2 の欄 … */
    int PointerId,              // マウスはいつも 0。タッチとペンは、Win32 の pointerId を 1 から順の小さい番号に写す
    bool IsPrimary,             // マウスはいつも true。タッチとペンは、それぞれの種類で今いるもののうち最初に来たもの
    float Pressure,             // 0〜1。ペンは POINTER_PEN_INFO.pressure / 1024。マウスとタッチは押している間 0.5、ほかは 0
    float TiltX, float TiltY,   // 度（−90〜90。X は正で右へ、Y は正で使う人の側へ。POINTER_PEN_INFO のまま）。ペンだけ。ほかは 0
    float Twist,                // 度（0〜359）。ペンだけ。ほかは 0
    PenFlags PenFlags,          // Eraser・Inverted。ペンだけ
    int HistoryCount);          // そのメッセージにまとめて届いた点の数（POINTER_INFO.historyCount）。自身を含む。マウスは 1

// PointerEvent に足す（公開）
public int PointerId { get; }
public bool IsPrimary { get; }
public float Pressure { get; }
public float TiltX { get; }
public float TiltY { get; }
public float Twist { get; }
public bool IsEraser { get; }
public bool IsInverted { get; }
public ReadOnlySpan<PointerPoint> GetIntermediatePoints();   // まとめて届いた途中の点。古い順。読まれたときに作る

// 途中の点の 1 つ（公開）。位置は PointerEvent.Position と同じく、ウィンドウの論理座標
public readonly record struct PointerPoint(Vector2 Position, float Pressure, float TiltX, float TiltY, float Twist, TimeSpan Timestamp);

[Flags] internal enum PenFlags : byte { None = 0, Eraser = 1, Inverted = 2 }

// IPointerPlatform に足す。Win32 の履歴の 1 点（物理画素のクライアントの座標）。書いた点の数を返す
internal readonly record struct PointerHistoryPoint(int X, int Y, float Pressure, float TiltX, float TiltY, float Twist, TimeSpan Timestamp);
int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination);

// I1c では PointerInput に欄を足さない。PanUpdate の量は、Wheel の量と同じ Delta に入れる（上の「ポインタの入力」の形）。
// 1 つの入力は Wheel か PanUpdate のどちらか 1 つなので、2 つの量が同時に要ることはない。PointerInput は 64 バイト以下に保つ
// （I1a で 80 バイトのとき、NativeAOT がコピーを Memmove の呼び出しにした。docs/benchmarks/i1a-touch-pen.md）。欄を足すと 72 バイトになる
// （I1c の Q13、Issue #407）

// I1c で PointerEvent に足す（公開）
public Vector2 PanDelta { get; }   // PanUpdate の量（論理画素。指の動きの向きで、正は右と下）。ほかの種類では 0

// I1c で IPointerPlatform に足す。フレームの最初に、フレームの時刻を読んだ直後に WindowInput.UpdateGestures から呼ぶ。
// Platform は DirectManipulation の Update を呼び、溜めたパンの入力を配る。接触が続いて次のフレームが要るなら true
bool UpdateGestures(TimeSpan frameTime);
```

- **受けるメッセージ:** タッチとペンは `WM_POINTERDOWN`・`WM_POINTERUPDATE`・`WM_POINTERUP`・`WM_POINTERLEAVE`・`WM_POINTERCAPTURECHANGED` で受け、`GetPointerType` で種類を決め、`GetPointerInfo`・`GetPointerPenInfo`・`GetPointerTouchInfo` で読む。座標は画面の座標を `ScreenToClient` でクライアントの座標にする。マウスは今の `WM_MOUSE*` のままで、OS がタッチとペンから作るマウスのメッセージは捨てる（V1c の `GetMessageExtraInfo` の判別で、タッチかペンなら受けない）。`POINTER_FLAG_CANCELED` と `WM_POINTERCAPTURECHANGED` は、そのポインタの CaptureLost にする
  - Flutter は `WM_POINTERDOWN`・`UPDATE`・`UP`・`LEAVE` で受け、`GetPointerInfo` と、ペンなら `GetPointerPenInfo` を読む（`flutter_window.cc` 613〜676 行目）。合成のマウスは 57〜69 行目の判別で捨てる（733〜736・762〜765 行目）
  - Avalonia は Windows 8 以降で `WM_POINTER*` を受け（`WindowImpl.cs` 153 行目、`WindowImpl.AppWndProc.cs` 567〜622 行目）、`GetPointerType` の後にペンなら `GetPointerPenInfo`、タッチなら `GetPointerTouchInfo` を読む（1191〜1238 行目）。合成のマウスは捨てる（1408〜1418 行目）
  - GPUI は Windows でタッチとペンを受けず、OS が作るマウスのメッセージを、マウスとして受ける（`events.rs` 89〜164・352〜384 行目）
  - `EnableMouseInPointer`（マウスも `WM_POINTER` で受ける形）は、3 つとも呼ばない（Avalonia は宣言だけ、`Interop/UnmanagedMethods.cs` 1219 行目）
- **ポインタの番号:** マウスはいつも 0 である。タッチとペンは、最初に受けたときに 1 から順の空いている番号を取り、`WM_POINTERLEAVE` で返す。Windows はタッチでも `WM_POINTERUP` の後に `WM_POINTERLEAVE` を送るので、タッチもペン（範囲から出たとき）も同じ所で返す（Flutter と同じ）。キャプチャはポインタごとに持ち、押したノードへ暗黙に取る（上の「キャプチャ」の規則を、ポインタごとに当てる）。ただし `IPointerPlatform.Capture`（Win32 の `SetCapture`）を呼ぶのはマウスだけである。タッチとペンは、接触したウィンドウへ Win32 が暗黙にキャプチャし、接触が切れるまでそのウィンドウに入力を届ける（Microsoft の WM_POINTERDOWN の頁）
  - Flutter は Win32 の pointerId を 0〜128 の番号に写し、`WM_POINTERLEAVE` で返す（`flutter_window.cc` 29〜30・639・671〜673 行目）。ヒットテストの結果をポインタごとに持つ（`gestures/binding.dart` 409〜438 行目）
  - Avalonia はデバイスごとに pointerId から `Pointer` を引く表を持ち、最初のポインタを primary にする（`TouchDevice.cs` 24・43〜52 行目、`PenDevice.cs` 20・44〜52 行目）
- **ホバー:** マウスとペンだけがホバーし、デバイスごとに自分のホバーの集合を持つ。ノードの Hovered は、どれか 1 つの集合に入っていれば立てる。タッチはホバーせず、Enter と Leave を送らない。押した間の Pressed は、タッチでも立てる。ペンが範囲から出たら（`WM_POINTERLEAVE`）、ペンの集合のノードに Leave を送り、番号を返す
  - Flutter は、マウスとスタイラスだけを、デバイスごとに追う（`rendering/mouse_tracker.dart` 179・302 行目）
  - Avalonia はホバーを 1 つだけ持ち、タッチを外す（`PointerOverPreProcessor.cs` 8〜9・79〜88 行目）
  - W3C Pointer Events は、タッチでも押したときに over と enter を、離したときに leave を送る。XylemUI は Flutter と Avalonia に合わせ、指の下で Hovered の見た目を立てない
- **ペンの値:** 圧力は `POINTER_PEN_INFO.pressure` を 1024 で割った 0〜1、傾き X・Y は `tiltX`・`tiltY` の度、ひねりは `rotation` の度。消しゴムは `PEN_FLAG_ERASER` を `IsEraser` に、裏返しは `PEN_FLAG_INVERTED` を `IsInverted` にする。バレルボタン（`PEN_FLAG_BARREL`）は `PointerButton.Right` として渡す。W3C Pointer Events がペンのバレルを右ボタン（button 2）と同じに扱うので、右クリックのメニューなどが、ペンでもそのまま動く。触れずに近づけている間の `WM_POINTERUPDATE` は Move で、ペンのホバーになる
  - Avalonia はこの値を持つ（`AppWndProc.cs` 1207〜1218・1284〜1296 行目、`PointerPoint.cs` 71〜107 行目）。バレルは `IsBarrelButtonPressed` の印である
  - Flutter は圧力を 0〜1024 のまま渡し（`flutter_windows_view.cc` 22〜25・709〜712 行目）、傾きは渡さない。組み込みの API に傾きの欄が無い（`embedder.h` 1352〜1399 行目）。バレルは `StylusPrimary` のボタンである（`flutter_window.cc` 111〜126 行目）
- **途中の点:** 1 つのメッセージにまとめて届いた点は、`GetIntermediatePoints()` が、読まれたときに `GetPointerInfoHistory`（ペンは `GetPointerPenInfoHistory`、タッチは `GetPointerTouchInfoHistory`）から古い順に作る。最大 512 点で、読まれなければ何もしない。手書きや描画のアプリが、点を飛ばさずに線を引ける
  - Avalonia が同じ形である（`AppWndProc.cs` 1062〜1117 行目、上限は `WindowImpl.cs` 113 行目の 512）。Flutter と GPUI は読まない
  - **層の分け方:** Platform は、メッセージの `POINTER_INFO.historyCount` を `PointerInput.HistoryCount` に入れる。`IPointerPlatform.ReadHistory` は、Win32 の履歴を物理画素のクライアントの座標で書き、書いた点の数を返す。`WindowInput` は、配っている入力の番号と件数を覚え、使い回す配列（最大 512 点、足りないときだけ伸ばす）を持つ。`PointerEvent` は、今の `WindowInput` への参照を通して、最初の `GetIntermediatePoints()` で `ReadHistory` を呼ばせ、論理座標に直して古い順に並べる。最後の点がそのイベント自身の点である。同じ配送の中の 2 回目からは、同じ点を返す
  - **読める時:** Win32 の履歴は、呼んだスレッドが最後に受けたポインタのメッセージのもので、新しい順に並ぶ（Microsoft の `GetPointerPenInfoHistory` の頁）。そのため `GetIntermediatePoints()` が読めるのは、そのイベントを配っている間（ハンドラの中）だけである。ハンドラが `PointerEvent` を持ち出して後で呼ぶと `InvalidOperationException` を投げる。返す `ReadOnlySpan` も、配送が終わるまでしか使えない。マウスは `WM_MOUSE*` で受けるので履歴が無く、自身の 1 点だけを返す
- **タッチのタップ:** タッチの Down と Up は、左ボタンとして配る。Down から閾値（下の「タッチのドラッグ」と同じ 18 論理画素）を超えずに離せば Click になる。`ClickCount` は、マウスと同じ `GetDoubleClickTime` の時間の中で、50 論理画素の中に続いたタップを数える。マウスの `SM_CXDOUBLECLK`（4 画素）は指には狭い
  - Avalonia はタッチとペンのダブルタップの距離を 50 にする（`Platform/DefaultPlatformSettings.cs` 17〜33 行目）
- **タッチとペンのドラッグ（I1b）:** タッチとペンのドラッグが閾値（18 論理画素）を超えたら、スクロールする箱を動かす。マウスのドラッグでは動かさない。動かすのは、ドラッグの向きに範囲を持つ、最も内側のスクロールする箱で、範囲の端に着いても外の箱へは渡さない。スクロールに変わったら、押したノードに Cancel を送って Click を出さず、キャプチャはスクロールする箱が取る。離したときの速さで慣性をつけて流す。慣性は Flutter の `ClampingScrollSimulation` の式で、最小の速さ 50、最大 8,000 論理画素毎秒である。細部は次のとおりで、I1b の Grill（Issue #392）で決めた
  - **スクロールに変わる時:** タッチかペンが押している間の Move を、いつものように経路で配る。bubble が、まだドラッグを持たないスクロールする箱に着いたら、箱は、押した点からの動きを自分のスクロールの軸に沿って測る。縦の箱は $|\Delta y|$、横の箱は $|\Delta x|$、両方の軸の箱は直線の距離である。両方の軸の箱も 18 にする。Flutter の両軸のドラッグ（`PanGestureRecognizer`）は `kPanSlop` の 36 で判定するが（`gestures/monodrag.dart` 1058・1090 行目、`gestures/events.dart` 2566〜2576 行目、`constants.dart` 76 行目）、XylemUI は、タップの閾値（18）と、スクロールに変わる閾値を揃える。それが 18 を超え、その向きにまだ動ける範囲があれば、箱がドラッグを取る。ホイールやキーと同じく、箱のハンドラの後で決め（§3.4.1・K1b）、内側の箱から先に決める。中のノードのハンドラが、その Move を `StopPropagation` で止めたら、箱には着かないので、スクロールに変わらない。スライダーや描く面は、こうして自分でドラッグを取る。マウスの Move では決めない
  - **動き始める位置:** 閾値を越えた点から動かし始める。それまでの 18 は動かさない。その後の Move は、前の Move からの差だけ位置を変える。位置は範囲の中に切る
  - **複数の指:** 同じ箱を 2 本以上でドラッグしているときは、最後に下りた指の動きだけで動かす。その指が離れたら、残りの指のうち最初に下りたものに移る
  - **離したときの速さ:** ドラッグしている指の Down と Move ごとに、論理画素の位置と `PointerInput.Timestamp` を 1 点として覚える。途中の点（`GetIntermediatePoints()`）は入れない。離したとき、最も新しい点から古い方へ、20 点まで、最も新しい点から 100 ms 以内で、点と点の間が 40 ms 以内のものを集める。3 点以上あれば、時刻に対する位置へ 2 次の多項式を最小二乗で当てはめ、1 次の係数を速さとする。3 点に足りなければ速さは 0 である。最後の点から 40 ms 以上たって離したときも 0 である。Flutter の `VelocityTracker` と同じである
  - **流す条件:** 軸の速さを $v$ として、$|v| > 50$ で、速さを集めた点の最初から最後までの軸の動きが 18 を超えたときだけ流す。$v$ は $\pm 8000$ に切る。$|v|$ が許容値 $1 / (0.05 \cdot s)$（$s$ は窓の倍率）より小さいとき、$v$ の向きの端にすでに着いているときは流さない
  - **流し方:** 離した位置を $p_0$、速さを $v$ として、経過時間 $t$ 秒の位置を次の式で決める。$t$ は、上の §2.11「フレームの時刻」の、流し始めたフレームからの経過時間である

    $$x(t) = p_0 + D\left(1 - \left(1 - \min(t / T, 1)\right)^{r}\right)$$

    $$r = \frac{\ln 0.78}{\ln 0.9}, \quad v_{\mathrm{ref}} = \frac{0.015\,c}{0.35}, \quad c = 9.80665 \cdot 39.37 \cdot 160 \cdot 0.84, \quad T = 0.35\,r\left(\frac{|v|}{v_{\mathrm{ref}}}\right)^{1/(r-1)}, \quad D = \frac{v\,T}{r}$$

    両方の軸の箱は、軸ごとに別の流れを持つ。流れている間は、フレームごとに位置を変え、次のフレームを頼む
  - **流れの終わり:** $t \ge T$ になったとき、または範囲の端に着いたとき（位置を範囲に切ったとき）に止まる。端を越えて跳ね返らない
  - **流れている間の入力:** 流れている箱の上の押下は、ポインタの種類によらず、流れを止めるだけである。その押下は、箱の中のノードに Down・Up・Click を送らない。止めた指は、そのまま箱をまたドラッグできる。別の指がドラッグしている箱の上の押下も、箱の中のノードに Down・Up・Click を送らない。タッチとペンは、すぐにその指がドラッグを動かす（Flutter の `monodrag.dart` 739〜741 行目）。マウスの押下と、加わらないペンの押下は、中に届けないだけである（Flutter の `DragScrollActivity.shouldIgnorePointer`、`scroll_activity.dart` 538 行目）。ホイールとキーは、流れを止めてから、いつもどおりスクロールする
  - Flutter の閾値は `kTouchSlop` の 18（`gestures/constants.dart` 65 行目）で、縦や横のドラッグは軸に沿った距離で測る（`gestures/monodrag.dart` 697〜701・965〜970 行目）。閾値を越えた点から動かす（`DragStartBehavior.start`、806〜808 行目）。速さは Windows で `VelocityTracker`（`widgets/scroll_configuration.dart` 222〜223 行目、`gestures/velocity_tracker.dart` 142〜145・179〜256 行目）で、点は合成でない Down と Move ごとに 1 つ入れる（`monodrag.dart` 656〜667 行目）。時刻はメッセージを処理した時刻である（`shell/platform/windows/flutter_windows_view.cc` 716〜719 行目）。流す条件は `monodrag.dart` 942〜947・954〜955 行目と `widgets/scroll_physics.dart` 442・914〜922 行目、`kMinFlingVelocity` 50 と `kMaxFlingVelocity` 8,000 は `constants.dart` 90・95 行目。式は `ClampingScrollSimulation`（`widgets/scroll_simulation.dart` 165〜266 行目）で、端に着いたら止まる（`widgets/scroll_activity.dart` 620〜621 行目）。ドラッグと、その後の流れの間は、中にポインタを届けない（トラックパッド以外。`scroll_activity.dart` 538 行目、`widgets/scroll_position_with_single_context.dart` 153 行目）。ホイールは流れを止める（224 行目）。Apple 以外では最後に下りた指で動かし（`scroll_configuration.dart` 122〜131 行目、`monodrag.dart` 450〜457・739〜741 行目）、その指が離れたら残りの最初の指に移る（781〜782 行目）。タッチ・スタイラス・タッチパッドでドラッグし、マウスではしない（29〜36・115〜120 行目）
  - Avalonia の閾値は 5（`ScrollGestureRecognizer.cs` 22〜23 行目）、慣性は `v·0.15^t` で 5 px/s で止まる（284〜330 行目）。タッチとペンだけで動かす（161〜170 行目）
  - GPUI の閾値は 8、慣性は iOS の減衰（毎 ms 0.998）で、最小 50・最大 8,000（`gpui/src/gestures.rs` 114〜142・458〜476 行目）
  - 慣性の式を Flutter に合わせるのは、タッチとタッチパッド（I1c）を同じ流し方にする実装が Flutter だけだからである
- **タッチパッドのパンと慣性（I1c）:** 精密タッチパッドの 2 本指のパンは DirectManipulation で受け、パンのイベント（PanStart・PanUpdate・PanEnd）として配る。スクロールは I1b のタッチのドラッグと同じ規則で、閾値・箱の選び方・速さ・流す条件・流し方を共有する。OS の慣性の段は捨て、離したときの速さから I1b の式で流す。細部は次のとおりで、I1c の Grill（Issue #400）で決めた。文書は Microsoft の DirectManipulation の各頁と、Windows SDK 10.0.26100 の `directmanipulation.h`・`winuser.h` を読んだ。Chromium は 159.0.8130.1 の `content/browser/renderer_host/` から書く
  - **作る物と寿命:** Platform が、ウィンドウごとに 1 組、ウィンドウを作った直後に作る。順に `CoCreateInstance(CLSID_DirectManipulationManager, CLSCTX_INPROC_SERVER)`、`GetUpdateManager`、`CreateViewport(null, hwnd)`、`ActivateConfiguration(INTERACTION | TRANSLATION_X | TRANSLATION_Y | TRANSLATION_INERTIA)`、`SetViewportOptions(MANUALUPDATE)`、`AddEventHandler(hwnd, ハンドラ)`、`SetViewportRect`（クライアントの大きさ、物理画素。Flutter と同じで、`direct_manipulation.cc` 179〜214 行目、`flutter_window.cc` 455〜460 行目。GPUI は 1000 × 1000 で固定する、`direct_manipulation.rs` 16〜19 行目）、`Activate(hwnd)`、`Enable`、`Update` を 1 回呼ぶ。`WM_SIZE` で `SetViewportRect` を直す。ウィンドウを壊すときは、`Stop`、`RemoveEventHandler`、`Abandon`、`Deactivate(hwnd)` の順に呼び、参照を返す（Chromium の `direct_manipulation_helper_win.cc` 290〜301 行目。292 行目の `UpdateEventHandler(nullptr, nullptr)` が、173 行目で `Stop`、177 行目で `RemoveEventHandler` を呼び、296 行目で `Abandon`、300 行目で `Deactivate` を呼ぶ。GPUI も `Stop`・`Abandon`・`Deactivate` の順、`direct_manipulation.rs` 119〜126 行目）。DirectManipulation は Windows 8 から、`PT_TOUCHPAD` は 8.1 から（`winuser.h` 6306 行目）、`DM_POINTERHITTEST` の頁の最小は Windows 10 である
  - **作れなかったとき:** どれかの呼び出しが失敗したら、作った物を返し、そのウィンドウは DirectManipulation なしで動く。タッチパッドは、OS が送るホイールのメッセージを今の Wheel として受ける。COM を初期化していないスレッド（`CO_E_NOTINITIALIZED`）も同じである。Flutter と同じ形である（`direct_manipulation.cc` 14〜21・210・240・251 行目）。GPUI は、ウィンドウを作るのに失敗する（`gpui_windows/src/window.rs` 158〜159 行目）
  - **COM の初期化:** Windows のホスト（`Win32PlatformApp`、§6.0）が、作る時に UI スレッドで `OleInitialize` を呼び、捨てる時に `OleUninitialize` を呼ぶ。`XylemApp.Run` は、ウィンドウを作る前にホストを作り、ウィンドウを捨てた後にホストを捨てる。I1c では `XylemApp.Run` が呼んでいたのを、行 PL1 でホストに移した。.NET はスレッドを MTA で始めるので、`Main` に `[STAThread]` が無いと `RPC_E_CHANGED_MODE` が返る（§5.0.3「色のグリフ」の「COM の初期化」）。そのときは、`Main` に `[STAThread]` が要ると書いた `InvalidOperationException` を投げる。サンプルとベンチマークの、`XylemApp.Run` を呼ぶ `Main` に `[STAThread]` を付ける。NativeAOT の実行ファイルで `[STAThread]` が効くことを、実装で確かめる。Microsoft の文書は STA を求めるとは書かず、コールバックはウィンドウを持つスレッドで呼ばれるとだけ書く（`IDirectManipulationViewport::AddEventHandler` の頁）。比べる 3 つは、どれも UI スレッドを STA にする。後の行のクリップボード・ドラッグアンドドロップ・UIA（P02b・DD1・P02g）も STA が要る
  - **ハンドラ:** `IDirectManipulationViewportEventHandler` と `IDirectManipulationInteractionEventHandler`（Windows 8.1 から。`QueryInterface` で両方を返す）は、XylemUI が書く 1 つの COM の物である。`TextAnalysisSource` と同じく、最初の欄が `[UnmanagedCallersOnly]` の関数の表を指す native の構造体にする（`.cursor/rules/interop.mdc`）。参照の数は `Interlocked` で数える。ハンドラの各インターフェイスの頁が、スレッド安全な数え方を求めるためである。ウィンドウは `NativeHandleTable` の番号で引き、例外は入口で捕まえる。コールバックは、受けた状態と変換を Platform の待ち行列（使い回す配列）に入れるだけで、Core に配らない。`Update` の後に、待ち行列を古い順に配る（GPUI の `pending_events` と同じ、`direct_manipulation.rs` 137〜146 行目）。文書は、コールバックが `Update` の中で呼ばれるとは書かず、同じメソッドの続いた呼び出しはまとめられうると書く（`AddEventHandler` の頁）。外で呼ばれても、次のフレームで配る
  - **接触:** `DM_POINTERHITTEST`（0x0250、`winuser.h` 2424 行目）の `wParam` の下の語（`GET_POINTERID_WPARAM`、6445 行目）がポインタの番号である。`GetPointerType` が `PT_TOUCHPAD` なら、viewport に `SetContact` する。ほかの種類と、`GetPointerType` の失敗では何もしない。どちらも `DefWindowProc` に渡す。Microsoft の頁は `wParam` を「使わない」と書くが、Flutter（`flutter_window.cc` 805〜815 行目）・GPUI（`events.rs` 163〜171・1315〜1318 行目、`direct_manipulation.rs` 97〜106 行目）・Chromium（`direct_manipulation_helper_win.cc` 235〜264 行目）は、どれもこの形で番号を読む。Chromium は、タッチパッドの入力の列の最初のメッセージになりうるのは `DM_POINTERHITTEST` だけだと書く（256 行目）。`SetContact` では、フレームを頼まない（Chromium と同じ、248〜268 行目。下の「フレームと `Update`」）
  - **フレームと `Update`:** 操作の始まりの通知（`OnInteraction` の `DIRECTMANIPULATION_INTERACTION_BEGIN`）から、終わりの通知（`INTERACTION_END`）まで、そして中身を元の位置に戻し終えるまで、ウィンドウのフレームを回す。始まりの通知で、`Win32Window` が `GestureFrameNeeded` を呼び、Windows のホストがそれを窓の核の `WindowFrames.RequestFrame` につなぐ（§6.0。行 PL1 の前は `DesktopWindow` がつないでいた）。Chromium と同じ形である（`direct_manipulation_event_handler_win.cc` 291〜305 行目、`direct_manipulation_helper_win.cc` 148〜151 行目）。Chromium は、回していない間も始まりの通知が届く前提で作られている（`Update` を呼ぶのは、ハンドラを登録した直後の 1 回、207 行目と、回している間だけ）。`SetContact` から回すと、2 本指を置いただけで動かさなかったとき（タップなど）に状態が RUNNING にならず、フレームが止まらない（I1c の Q12、Issue #407）。回している間は、ウィンドウのフレームの最初（フレームの時刻を読んだ直後、layout の前）に `WindowFrames` が `Input?.UpdateGestures(FrameTime)` を呼び、`WindowInput` が自分の `IPointerPlatform.UpdateGestures` に渡す（`AdvanceFlings` と同じく、`WindowFrames` は `IPointerPlatform` を持たず、`WindowInput` を通す）。Platform は、回している間だけ `Update` を呼び、待ち行列を配り、まだ続くなら true を返す。回していない間（ほかの理由で回ったフレーム）は `Update` を呼ばず、コールバックが入れた待ち行列だけを配る（I1c の後、CI の Desktop のテストがフレームの中で止まったので、設計どおりに直した、行 Q5、Issue #419）。true なら次のフレームを頼む。同期のリサイズの経路（§2.11.1）のフレームは要求を頼まないので、この要求は、そのフレームが要求を止めている間を抜けた後（layout の pass の後）に頼む（I1c の実装）。指を止めている間は描くものがなく Present しないが、次のフレームは 16 ms のタイマーで来る（§2.11「Present しないフレーム」）。触れていない間は回さない
    - Flutter は 14 ms のタイマーを、ウィンドウの寿命の間ずっと回す（`flutter_window.cc` 507〜513・799〜803 行目）
    - GPUI は vsync ごとにすべてのウィンドウを描き直させ、描くたびの最初に `Update` を呼ぶ（`gpui_windows/src/platform.rs` 479〜494 行目、`events.rs` 1321〜1347 行目）
    - Chromium は、操作の始まり（`DIRECTMANIPULATION_INTERACTION_BEGIN`）から終わりまで、vsync ごとに `Update` を呼ぶ（`direct_manipulation_helper_win.cc` 148〜151 行目、`direct_manipulation_event_handler_win.cc` 291〜305 行目）
    - Microsoft の文書は、compositor が更新するたびに `Update` を呼ぶよう勧め、アプリに更新を知らせる仕組みを示さない（`IDirectManipulationUpdateManager::Update` の頁）
  - **変換からパンへ:** Flutter の embedder と同じ形である（`direct_manipulation.cc` 49〜63・65〜127・134〜158 行目）
    - 状態が RUNNING になったら、その時の中身の変換（`GetContentTransform` の 6 つの値の 5 番目と 6 番目が平行移動、物理画素）を始まりの値として覚え、PanStart を配る
    - RUNNING の間の `OnContentUpdated` は、始まりからの累計を求め、前の累計との差を `ScaleFactor` で割って、PanUpdate の `PointerInput.Delta`（ハンドラには `PointerEvent.PanDelta`）にする。差が 0 なら配らない
    - RUNNING から離れたら（指が離れて INERTIA に入るか、READY に戻る）、PanEnd を配る
    - INERTIA の間の変換は捨てる
    - INERTIA から離れたら、`GetViewportRect` の矩形へ `ZoomToRect(…, animate: false)` で中身を元に戻し、それが起こす状態の変化は、READY になるまで捨てる。戻し終えたのは、READY の通知が来たときか、フレームの `UpdateGestures` で中身の平行移動が (0, 0) に戻ったと読めたときである。通知だけを待つと、来なかったときにフレームが回り続ける（I1c の実装、Issue #404）
    - 始まり（PanStart）の無い更新と終わりは配らない
    - 構成に `SCALING` を入れないので、拡大は来ない。拡大は行 I2 で足す。`RAILS_X`・`RAILS_Y`（GPUI と Chromium は付ける）は付けない。両方の軸の箱は、I1b と同じくベクトルで動かすためである
  - **パンの入力の値:** PanStart・PanUpdate・PanEnd の `PointerInput` は、次の値を持つ
    - `PointerType` は `Touchpad`。位置は、PanStart の時のカーソルの位置（`GetCursorPos` を `ScreenToClient` で直した物理画素）を、そのパンの間ずっと使う（Flutter の `flutter_windows_view.cc` 553〜593 行目）
    - `Timestamp` は、その `UpdateGestures` のフレームの時刻である
    - `PointerId` は、タッチとペンと同じく空いている番号を PanStart で取り、PanEnd で返す。`IsPrimary` は true。ボタン・`ClickCount`・圧力・傾きは 0 である
    - パンの量（`PointerInput.Delta`、ハンドラには `PointerEvent.PanDelta`）は指の動きの向きで、正は右と下である。`PointerEvent` は、Wheel では `Delta` を `WheelDelta` に、PanUpdate では `PanDelta` に入れ、もう一方を 0 にする。中身は指と同じ向きに動くので、スクロールの位置は `PanDelta` だけ減る。正で位置が増える `WheelDelta` とは、向きが逆になる。Flutter も DirectManipulation の平行移動をそのまま渡し、中身を指と同じ向きに動かす（`widgets/scroll_activity.dart` 400〜415 行目）。DirectManipulation の量は倍率で割らずに来るので、Platform が `ScaleFactor` で割る（Flutter は枠組みが `devicePixelRatio` で割る、`gestures/converter.dart` 250〜252 行目。GPUI も割る、`direct_manipulation.rs` 268〜277 行目）
  - **配り方:** PanStart の位置で 1 回だけヒットテストし、当たったノードへ capture と bubble で配る。PanUpdate と PanEnd は、同じパンの間、PanStart で当たったノードへ配る（Flutter の `gestures/binding.dart` 407〜438 行目）。パンはホバーを変えない
  - **スクロールに変わる時:** I1b のタッチの Move と同じく決める
    - PanUpdate の bubble で、箱のハンドラの後に、まだパンを持たないスクロールする箱が、PanStart からの累計を自分の軸に沿って測る。両方の軸の箱は直線の距離で、I1b と同じく 18 にする。18 を超え、その向きに動ける範囲があれば、箱がパンを取る。Flutter はトラックパッドにも、タッチと同じ `kTouchSlop` を使う（`gestures/events.dart` 2552〜2562 行目、`monodrag.dart` 965〜970 行目）。GPUI は閾値なしで動かす
    - 閾値を越えた点から動かし、端に着いても外の箱へは渡さない
    - 中のハンドラが PanUpdate を `StopPropagation` で止めたら、箱には着かないので、スクロールに変わらない
    - 箱がパンを取った後の PanUpdate と PanEnd は、その箱へ配る。押していないので、Cancel は送らない
    - タッチでドラッグ中の箱は、パンを取らない。パンは、タッチのドラッグに加わらない。逆に、パンがドラッグしている箱の上のタッチとペンの押下は、中のノードに届き、その箱のドラッグに加わらず、その箱をタッチのドラッグで取ることもない。1 つの箱は 1 つのドラッグだけを持つ（I1c の実装、Issue #404）
    - Flutter は、閾値を最初に越えた認識器が勝ち、内側が先である（`gestures/arena.dart` 226〜240 行目）。端に着いた内側の箱は外に譲らない（`widgets/scroll_physics.dart` 218〜227 行目）。GPUI はイベントごとにカーソルの下でヒットテストし直し、重なった箱がすべて同じ量を受ける（`gpui/src/elements/div.rs` 3339〜3384 行目、`gpui/src/window.rs` 5931〜5966 行目）
  - **速さと流す条件:** PanStart で追跡器を空にして 0 を入れ、PanUpdate ごとに累計のパンを 1 点として入れる（Flutter の `monodrag.dart` 661〜666 行目）。時刻は `Timestamp`（フレームの時刻）である。PanEnd のフレームの時刻で速さを求め、I1b の「流す条件」と「流し方」で流す。点はフレームごとに 1 つなので、60 Hz では 100 ms の窓に 6 点ほど入る
  - **流れている間の入力:** タッチパッドから始まったパンとその慣性は、箱の中への入力を止めない（Flutter の `DragScrollActivity.shouldIgnorePointer` はトラックパッドで false、`scroll_activity.dart` 538 行目。慣性はこれを引き継ぐ、`widgets/scroll_position.dart` 291 行目）
    - マウスのホバーとクリックは、中のノードに届く。マウスの押下は、流れを止めない
    - タッチとペンの押下は、流れを止め、中のノードにも届く
    - タッチパッドに新しく触れたら（PanStart）、その位置の経路の箱の流れを止める（`widgets/scrollable.dart` 863〜866 行目）
    - ホイールとキーは、I1b と同じく、止めてからスクロールする
    - I1b のタッチとペンの流れの上の押下は、今までどおり止めるだけで、中に届けない
  - **接触の間のホイール:** PanStart（viewport の状態が RUNNING になったとき）から、OS の慣性が終わって READY に戻るまでは、`WM_MOUSEWHEEL`・`WM_MOUSEHWHEEL` を捨てる。二重のスクロールが起こりうるのは、OS が操作として認識して中身を動かしている間（RUNNING と INERTIA）だけである。`SetContact` から数えると、2 本指を置いて動かさずに離したとき（RUNNING にならない）に終わりが来ず、それ以降のマウスのホイールまで捨て続ける（PR #406 のレビュー）。`SetContact` の後も同じ動きのホイールが届くかは、文書からもソースからも決められない。`SetContact` の頁は、操作として認識された接触の入力はアプリに届かないとだけ書き、Flutter と GPUI はホイールを無条件に受け、ソースにもテストにも書いていない。捨てる形なら、届かないときは捨てる物が無いだけで、届くときは二重のスクロールを防ぐ。失うのは、タッチパッドでパンしている間と、その後の OS の慣性の間に、別のマウスのホイールを回したときの量だけである（I1c の Grill の Q11、Issue #405）
  - **スクロールの方向:** Windows の「スクロールの方向」の設定値は読まず、平行移動をそのまま使う。Flutter と GPUI も読まない（両方の checkout で `PrecisionTouchPad`・`ScrollDirection` を探して 0 件）。設定が平行移動に効くかは、文書に書かれていない（Q11）
  - **実機で確かめること:** オーナーの機械にタッチパッドが無いので、次は行 G1 で、Gallery が揃った後にオーナーの実機で確かめる（Q11。今確かめると、環境を用意する手間が増える）
    - タッチパッドでスクロールし、離すと流れること
    - 接触の間にホイールが届くか（届いても二重に動かないこと）と、スクロールの方向の設定に合った向きに動くこと。合わないときは、設定値を読む形を G1 で決める
    - I1b の慣性の最初のフレームの経過時間が 0 で、離してから 1 フレーム位置が動かないことが、OS の慣性を捨てた直後に見えるか
    - 内側の箱が流れ、外側の箱がドラッグ中のときの押下（I1b では内側の箱が受け、どのドラッグにも加わらない）の場面（PR #397 のレビュー）
    - 慣性なしで離したとき（RUNNING から READY に直に戻る）は中身を元に戻さず、次のパンはその位置を始まりとして読む（Flutter と同じ形）。同じ向きに何度もパンしても、平行移動が viewport の端に溜まって量が欠けないこと（PR #410 のレビュー）
  - Avalonia は DirectManipulation を使わず、タッチパッドのスクロールはホイールのメッセージだけで受ける（`AppWndProc.cs` 403〜433・607〜622・653〜658 行目）。慣性はタッチとペンだけである（`Avalonia.Base/Input/GestureRecognizers/ScrollGestureRecognizer.cs` 161〜162 行目）
  - GPUI は OS の慣性を、そのままスクロールのイベントとして渡す（`direct_manipulation.rs` 166〜249・319〜333 行目）
- **費用:** 割り当て 0 は、タッチとペンの `WM_POINTER` の 1 回の配送と、慣性で流れるフレーム（`GetIntermediatePoints()` は読んだときだけ配列を使い回して作る）。`benchmarks/XylemUI.E2E` の `input` の場面にタッチとペンの配送を足し、マウスの配送と同じ程度であることを main と交互に測る。I1b では、フレームの時刻の読み出し（`TimeProvider.GetTimestamp` の 1 回）と、慣性で流れる 1 フレームの位置の更新の時間を記録に書く。I1c では、パンの 1 回の配送（PanUpdate、`input` の場面）と、DirectManipulation の 1 回の `Update`（接触の無い viewport の `Update` と、待ち行列を配る所）の時間を測る。I1c の割り当て 0 は、パンの配送、`UpdateGestures`、Present しないフレームの後のタイマーへの切り替えである
- **確かめ方:**
  - Core: `PointerInput` を直接入れる（§12.4 の注入の入口）。複数のポインタのキャプチャ・ホバー・primary、ペンの値、タッチの Enter と Leave が無いこと、タップの Click と `ClickCount`、ドラッグがスクロールに変わるときの Cancel、慣性のフレーム。I1b は、スクロールに変わる閾値を軸ごとに（横の箱の中の縦の動き）、越えた点から動くこと、中のハンドラが Move を止めたらスクロールしないこと、複数の指、決まった点の列から求めた速さ（Flutter の `velocity_tracker_test.dart` と同じ点の列で同じ値）、流す条件の境、偽の時計で進めたフレームごとの式の位置と終わり、流れている間の押下とホイールを確かめる。途中の点は、`PointerInput.HistoryCount` と、履歴を返す偽の `IPointerPlatform` を入れて、古い順に並ぶこと、最後が自身の点であること、配送の後に呼ぶと投げること、マウスが 1 点だけであることを確かめる。I1c は、PanStart から PanEnd を入れて、閾値を軸ごとに、PanStart で決めた箱へ配ること、中のハンドラが PanUpdate を止めたらスクロールしないこと、流れること、流れている間にマウスのクリックが中に届いて流れが止まらないこと、タッチの押下と新しい PanStart で止まることを確かめる。`UpdateGestures` が true を返す間フレームを頼み続けることは、偽の `IPointerPlatform` で確かめる
  - Platform: ポインタの情報を読む所（`GetPointerType`・`GetPointerInfo`・`GetPointerPenInfo`・`GetPointerTouchInfo`・履歴）を差し替えられる形にし、テストは偽の情報を入れて `WM_POINTER*` を `SendMessage` で送る。Flutter の `MockWindowsProcTable` と同じ形である（`flutter_window_unittests.cc` 86・291〜333 行目）。3 つとも `InjectSyntheticPointerInput` は使わない。DirectManipulation は、viewport と中身の呼び出しを差し替えられる形にし、偽物で確かめる。Flutter の `direct_manipulation_unittests.cc` と `window_unittests.cc` と同じ場面を持つ: `DM_POINTERHITTEST` で `PT_TOUCHPAD` なら 1 回 `SetContact` し、ほかの種類と `GetPointerType` の失敗ではしない。`SetContact` だけではフレームを頼まず、`INTERACTION_BEGIN` で頼み、`INTERACTION_END` の後（元に戻し終えた後）は `UpdateGestures` が false を返す。状態と変換の列から PanStart・PanUpdate・PanEnd が出て、量が `ScaleFactor` で割られる。INERTIA の間の変換は捨て、INERTIA から READY で `ZoomToRect` を 1 回呼び、それが起こす状態の変化を捨てる。始まりの変換が 0 でないときは差だけを渡す。作るのに失敗したウィンドウは、ホイールでスクロールする。本物の DirectManipulation の物は、STA のテストのスレッドで作れて、壊せることだけを確かめる。`XylemApp.Run` は MTA のスレッドで `InvalidOperationException` を投げる。スケジューラは、Present しなかったフレームの次がタイマーを待ち、Present したフレームの次がスワップチェーンの待機オブジェクトを待つことを確かめる。Present しなかったフレームが次を頼まずに終わり、その後にコールバックの外から頼んだフレームも、タイマーを待つことを確かめる

**ドラッグ＆ドロップ（DD1 の Grill でオーナーが決定、Issue #594）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。パスの書き方は上の「ポインタの入力」と同じである。Win32 は Microsoft の文書（`RegisterDragDrop`・`IDropTarget`・`DoDragDrop`・`IDropSource`・`SHCreateDataObject`・`GetSystemMetrics` の頁）を読んだ。実装は 2 つの PR に分ける。1 つ目は明示のキャプチャ、アプリ内の D&D、端の自動スクロール、2 つ目は OS からのドロップと OS への持ち出しである。

```csharp
// XylemUI（Core）。ElementExtensions に足す
public static Element DragSource<T>(this Element source, Func<T> value, DragSourceOptions? options = null) where T : notnull;
public static Element DropTarget<T>(this Element target, DropTargetOptions<T> options) where T : notnull;
public static Element DragOver(this Element e, PaintStyle style);   // §2.13。型の合うドラッグが上にあり、受ける判定が true の間

[Flags] public enum DragEffects : byte { None = 0, Copy = 1, Move = 2, Link = 4 }

public sealed record DragSourceOptions
{
    public Func<Element>? Preview { get; init; }            // ドラッグ中の像。null ならカーソルだけ
    public DragEffects Allowed { get; init; } = DragEffects.Move;
    public Func<ExternalDragData?>? External { get; init; } // OS 向けの中身。null なら窓の外へ出てもアプリ内のまま
    public Action<DragEffects>? Ended { get; init; }        // 落とした効果。取り消しと、どこにも落とさなかったときは None
}

public sealed record DropTargetOptions<T>
{
    public Func<T, bool>? CanDrop { get; init; }            // null なら型が合えば受ける
    public DragEffects Accepts { get; init; } = DragEffects.Copy | DragEffects.Move | DragEffects.Link;
    public DragHandler<T>? Enter { get; init; }
    public DragHandler<T>? Over { get; init; }
    public DragHandler<T>? Leave { get; init; }
    public required DragHandler<T> Drop { get; init; }
}

public delegate void DragHandler<T>(in DragEvent<T> e);
public readonly struct DragEvent<T>  // Value、Position（ドロップ先の箱の左上からの論理座標）、Effect、Modifiers

public sealed record DroppedFiles(IReadOnlyList<string> Paths);  // OS から来たファイル
public sealed record DroppedText(string Text);                   // OS から来た文字
public sealed record ExternalDragData(IReadOnlyList<string>? Files, string? Text);
```

- **アプリ内は自前（Q2）:** アプリ内のドラッグは OLE を通さず、XylemUI のポインタの経路で行う（Flutter と GPUI の形）。Avalonia は、OLE が使えるときはアプリ内のドラッグも OLE の `DoDragDrop` を通す（`Windows/Avalonia.Win32/Win32Platform.cs` 132〜133 行目、`DragSource.cs` 28 行目）。`DoDragDrop` は、終わるまで戻らない呼び出しである
- **運ぶもの（Q3）:** 型付きの値 `T` を運び、ドロップ先は型で受ける。ドロップ先の `T` に、運ぶ値が代入できれば型が合う。Flutter の `Draggable<T>` は `T? data` を運び（`widgets/drag_target.dart` 174・202 行目）、GPUI の `on_drag` は値を、`on_drop::<T>` は型で受ける（`gpui/src/elements/div.rs` 568〜575・615〜635 行目）。Avalonia は形式付きの `IDataTransfer` を運び（`Avalonia.Base/Input/DragDrop.cs` 129〜133 行目）、型付きの値はアプリ内だけの形式で運ぶ（`DataFormat.cs` 149〜151 行目）。OS から来たファイルと文字は `DroppedFiles` と `DroppedText` の値として、同じ API で受ける（GPUI の `ExternalPaths` の形、`gpui/src/window.rs` 5658〜5672 行目）
- **始まる距離（Q5）:** マウスは、左ボタンを押した点から、横に `SM_CXDRAG`、縦に `SM_CYDRAG`（OS の設定、物理画素）より動いたら始める（`GetSystemMetrics` の頁: ドラッグが始まる前にポインタが動ける幅）。値は `TextEditingSettings` と同じく窓が読み、`HeadlessApp` は Windows の既定の 4 を使う。Flutter はマウスで 1 px（`gestures/multidrag.dart` 344 行目、`gestures/constants.dart` 103 行目）、GPUI は 2 px（`div.rs` 52・2980〜2986 行目）、Avalonia は距離を持たず、アプリが押した時に始める。タッチとペンは、押してから 18 論理画素の中で 500 ms 動かなければ始める（Flutter の `LongPressDraggable`、`drag_target.dart` 426 行目と `constants.dart` 29 行目。§13.1 の Tooltip の長押しと同じ値）。タッチのドラッグはスクロールの箱を動かす（行 I1b）ので、長押しより前に 18 px 動いたら D&D は始めない
- **始まったとき:** ドラッグ元のノードにポインタをキャプチャし（下の「明示のキャプチャ」）、そのボタンの Click は配らない（GPUI は押した状態を消す、`div.rs` 2986 行目）。窓ごとに、同時に 1 つのドラッグだけを持つ（GPUI の `App.active_drag` は 1 つ、Q12）。行 MW1 で、ドラッグの状態をアプリの段へ移し、アプリに 1 つにして、窓をまたいで動けるようにする（Grill の 8 巡目でオーナーが決定、Issue #914。§6.0.1「窓をまたぐドラッグ」）。ドラッグ中は、ほかのポインタの押下で新しいドラッグを始めない
- **押下を使う部品との取り合い（PR #595 のレビューでオーナーが決定）:** ドラッグ元は、左ボタンの Down を bubble で受けたときだけ、その押下を覚えて始まる距離を数える。ドラッグ元より内側のノードが Down を止めた押下からは、D&D を始めない（GPUI はドラッグ元が bubble で受けた押下だけを覚える、`gpui/src/elements/div.rs` 2959〜2966 行目）。文字の欄（§4.9）は、左ボタンの Down を止める。押下を自分の編集に使う部品だからである。ドラッグ元より外側（祖先）の部品が同じ押下で始めた操作は、D&D が始まった時点で終える。D&D はキャプチャをドラッグ元へ移すので、前にキャプチャしていたノードの経路に CaptureLost が届き、選べる領域（§4.10）はそれで選択のドラッグを終える。ドラッグ元自身も、その経路にあれば CaptureLost を受けるが、自分が始めた移しでは取り消さない。Todo のサンプルでは、項目の文字の上のドラッグは並べ替えになり、項目の中から始まる文字の選択はできない
- **像（Q6）:** `Preview` の要素を、ポップアップのどれよりも前の独立した描画ルート（§7.3）に描く。像の根はヒット領域を書かない。置き場所は、ポインタの位置から、押した点とドラッグ元の箱の左上の差を引いた所で、ポインタについていく（GPUI の `cursor_offset`、`window.rs` 3730〜3735 行目。Flutter の `childDragAnchorStrategy`）。像は中身の大きさで置く（GPUI の `AvailableSpace::min_size`）。`Preview` が無ければ像を描かない。Avalonia は像を持たず、カーソルだけである
- **ドロップ先（Q7）:** ポインタが動くたびに、像を除くヒットテストをし、当たったノードから根へたどって、`DropTarget<T>` を持ち、型が合い、Disabled でなく、`CanDrop` が true の最初のノードをドロップ先にする。3 つとも動くたびにヒットテストし（Flutter の `drag_target.dart` 903 行目、GPUI はふつうのヒットテスト）、Flutter は内側から順に聞いて最初に受けたものにする（932〜947 行目）。ドロップ先が変わったら、前のものに Leave、新しいものに Enter を配り、変わらなければ Over を配る。ドロップ先のノードには、その間、疑似状態 `DragOver` を付ける
- **効果（Q9）:** 効果は、ドラッグ元の `Allowed` とドロップ先の `Accepts` の両方にあるものから選ぶ。修飾キーで、Alt なら Link、Ctrl なら Copy、どちらも無ければ Move を選び、それが両方に無ければ Move・Copy・Link の順で両方にある最初のものにする（Avalonia のアプリ内のドラッグ、`Avalonia.Controls/Platform/InProcessDragSource.cs` 83〜96 行目）。どれも無ければ、そのノードはドロップ先にしない
- **落とす:** ボタンを離したとき、ドロップ先があれば、その `Drop` を呼び、ドラッグ元の `Ended` に選んだ効果を渡す。無ければ `Ended(None)` を呼ぶ。GPUI は、どこにも落とさなかったドラッグを黙って捨てる（`window.rs` 5974〜5978 行目）。Flutter は `onDraggableCanceled` を呼ぶ（`drag_target.dart` 544〜545 行目）
- **取り消し（Q8）:** Esc の Down、窓が非アクティブになったとき、キャプチャを失ったとき（CaptureLost）に取り消し、ドロップ先に Leave を、ドラッグ元に `Ended(None)` を配る。Esc はドラッグが受け、経路には配らない。Avalonia は Esc で取り消す（OLE は `Windows/Avalonia.Win32/OleDragSource.cs` 23〜24 行目、アプリ内は `InProcessDragSource.cs` 140〜146 行目）。Flutter と GPUI は Esc で取り消さない。キーボードだけで行う D&D は持たない（3 つとも持たない、Q12）
- **ドラッグに入る道と出る道（`.cursor/rules/design-docs.mdc` の、モードを持つ部品の決まり）:**
  - 入る: マウスの左ボタンの、始まる距離を超えた移動。タッチとペンの長押し。OS の `DragEnter`
  - 出る: ボタンを離す（落とす）。Esc。窓の非アクティブ化。キャプチャを失う（モーダルが開いて後ろのキャプチャを外したときを含む、§7.3「閉じ方」）。窓の外へ出て OS のドラッグに渡す（持ち出し）。OS の `DragLeave` と `Drop`
  - 出るときは、どの道でも、ドロップ先に Leave か Drop を、ドラッグ元に `Ended` を 1 回だけ配り、像の根を外し、`DragOver` を消す
  - ドラッグ元のノードが木から外れても、ドラッグは続け、出るときに `Ended` を呼ぶ。ドロップ先のノードが外れたら、次の移動でドロップ先を探し直す
- **ドラッグの間のほかの入力（`.cursor/rules/design-docs.mdc` の、キーボードを握る状態の決まり）:** Esc の Down はドラッグが受ける。ほかのキーは、フォーカスのあるノードへふつうに配る。修飾キーが変わったら、効果を選び直して Over を配る（OLE も `DragOver` で `grfKeyState` を渡す）。ホイールは当たったノードへふつうに配る。ドラッグを始めるときに、出ている Tooltip は §13.1 のとおり押下で隠れている。開いているメニューの中からのドラッグは、ほかの押下と同じく、メニューの外を押したときの閉じ方には当たらない（押したのはメニューの中）
- **端の自動スクロール（Q10）:** ドラッグ中、像の矩形（像が無ければポインタの点）が、最後に当たったノードの祖先のスクロールの箱の見える範囲の外へ出たら、その軸で箱を動かす。速さは、はみ出した距離（20 論理画素で頭打ち）に 50 を掛けた論理画素毎秒で、フレームごとに進める（Flutter の `EdgeDraggingAutoScroller`、`widgets/scrollable_helpers.dart` 153〜155・256・313〜314 行目、並べ替えのリストの既定 `velocityScalar` 50 は `widgets/reorderable_list.dart` 611 行目）。端に着いたら止め、外側の箱へは渡さない。3 つとも、部品の仕組みとしては持たない（Flutter は並べ替えのリストで、zed はプロジェクトのパネルで、それぞれ自前で持つ）
- **明示のキャプチャ（Q11）:** `PointerEvent.Capture(Element? element)` で、そのポインタのキャプチャを別のノードへ移し、null で外す（Avalonia の `Pointer.Capture(element)`、`Avalonia.Base/Input/Pointer.cs` 65〜68 行目）。キャプチャを失ったノードの経路に CaptureLost を配る（Avalonia は `Pointer.cs` 130〜136 行目）。暗黙のキャプチャと同じく、ボタンがすべて上がると外れる（Avalonia はボタンを離すたびに外す、`MouseDevice.cs` 223 行目）。GPUI の `capture_pointer` は、キャプチャしたヒットボックスを常にホバー扱いにするだけで、経路は変えない（`window.rs` 3372〜3379・786〜788 行目）
- **OS からのドロップ（Q3・Q14・Q15）:** 窓を作ったら `RegisterDragDrop` で `IDropTarget` を登録し、窓を壊すときに `RevokeDragDrop` する（GPUI の `gpui_windows/src/window.rs` 1516〜1527 行目、Avalonia の `OleContext.cs` 50 行目）。`IDropTarget` は OS から呼ばれる COM なので、TSF と同じく手書きの vtable で書く（§4.7）。`DragEnter` で、`CF_HDROP` があれば `DragQueryFileW` でパスを読んで `DroppedFiles`、無くて `CF_UNICODETEXT` があれば `DroppedText` を値とする、アプリ内のドラッグを始める。どちらも無ければ受けない（`DROPEFFECT_NONE`）。`DragOver` は動く、`DragLeave` は取り消し、`Drop` は落とすとして、アプリ内のドラッグと同じ道で配る（GPUI の形）。効果は、OS が許す効果（`*pdwEffect`）を `Allowed` とし、`grfKeyState` の修飾キーで選ぶ。アプリ内のドラッグと違い、修飾キーが無いときと Ctrl は Copy、Shift は Move、Ctrl+Shift は Link で、両方に無ければ Copy・Move・Link の順で両方にある最初のものにする（PR #603 のレビューでオーナーが決定）。`DROPEFFECT_MOVE` は「ドラッグ元はデータを消してよい」の返事なので（Microsoft の「DROPEFFECT Constants」の頁、「Handling Shell Data Transfer Scenarios」の頁の「Handling Optimized Move Operations」）、素のドロップでエクスプローラーが元のファイルを消すことがないようにする。Microsoft の `IDropTarget::DragOver` の頁の表は、キー無しと Shift を Move、Ctrl を Copy、Ctrl+Shift を Link とするが、キー無しだけを、GPUI と同じ Copy にした（GPUI はどの段でも `DROPEFFECT_COPY` を返す、`gpui_windows/src/window.rs` 1176・1224・1266 行目）。4 つのメソッドは、シェルの `IDropTargetHelper` にもそのまま渡し、エクスプローラーの像を窓の上に出す（GPUI、`gpui_windows/src/window.rs` 1210 行目）
- **OS への持ち出し（Q13・Q14・Q15）:** アプリ内のドラッグで、左ボタンを押したポインタが窓のクライアント領域の外へ出たとき、ドラッグ元の `External` が中身を返せば、OS のドラッグに渡す（GPUI の `promote_external_drag_to_platform`、`gpui/src/window.rs` 5763〜5791 行目。`can_start_external_drag` は `PlatformWindow` の既定の実装が false を返し、Windows の窓はそれを上書きしないので、Windows では使われない、`gpui/src/platform.rs` 1326〜1331 行目）。データオブジェクトは `SHCreateDataObject` で作り、`IDataObject::SetData` でファイル（`CF_HDROP`）と文字（`CF_UNICODETEXT`）を入れる（`SHCreateDataObject` の頁: 任意の形式を `SetData` で入れられる）。`IDropSource` は手書きの vtable で書き、Esc で取り消し、ボタンが上がったら落とす（Avalonia の `OleDragSource.cs` 23〜31 行目と同じ）。像は付けず、OS の既定のカーソルにする（Avalonia、`OleDragSource.cs` 36〜38 行目）。`DoDragDrop` は終わるまで戻らないが、中でメッセージを回すので、窓の描画は続く。ただし、その入れ子のループはメッセージループのフレームの時計（`Win32FrameScheduler` の待つ印）を待たないので、フレームの予約は届かない（§2.11.1「OSモーダルループへの対策」と同じ問題）。`DoDragDrop` の間は、窓のタイマー（`WM_TIMER`、16 ms）で、待っているフレームを走らせる（`Win32MessageLoop.RunPendingFrame`、行 DD1 の 2 つ目の PR）。メッセージ専用の窓への Post は、もとから届く。OS がボタンの Up を取るので、渡したポインタの押下は、ドラッグが終わったところで、キャプチャを失ったものとして終える。アプリ内の像は渡したときに消す。終わったら、OS が選んだ効果をドラッグ元の `Ended` に渡す。OS へ渡したドラッグが自分の窓の上へ戻ったときは、元の型付きの値ではなく、OS からのドロップ（`DroppedFiles`・`DroppedText`）として受ける（GPUI は `restore_platform_drag` で元のドラッグに戻す、`gpui/src/app.rs` 2925 行目。PR #603 のレビュー）。画像の形式は、画像の経路を決める行 D13 の後に足す
- **費用:** ドラッグ中にポインタが動くフレーム（ヒットテスト、ドロップ先の判定、像の根の置き直し）は、定常状態で割り当てない。ドラッグの無い経路の時間は main と変わらないこと
- **確かめ方:**
  - Core: `PointerInput` を直接入れる。始まる距離（マウス）と長押し（タッチ）、長押しより前に動いたタッチはスクロールすること、Click を配らないこと、ドロップ先の決め方（内側から、型、`CanDrop`、Disabled）、Enter・Over・Leave・Drop の順、`DragOver`、効果の選び方、取り消しの 4 つ、どこにも落とさなかったとき、端の自動スクロール、明示のキャプチャと CaptureLost
  - Platform: `IDropTarget` に、`CF_HDROP` と `CF_UNICODETEXT` を持つデータオブジェクトを渡し、アプリ内のドラッグと同じ道で届くこと。持ち出しの `IDropSource` の Esc とボタン
  - golden: ドラッグ中の像と、`DragOver` のドロップ先の 1 枚
  - サンプル: Todo の項目を、ドラッグで並べ替えられるようにする
  - 計測: E2E にドラッグ中に動くフレームの場面を足し、割り当て 0 と、ドラッグの無い経路を main と比べる

**キーの入力とフォーカス（K1 の Grill でオーナーが決定、Issue #351）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。パスの書き方は上の「ポインタの入力」と同じで、Flutter の `fm` は `widgets/focus_manager.dart`、zed の Button は `crates/ui/src/components/button/` から書く。Win32 のメッセージは Microsoft の文書（`WM_KEYDOWN`・`WM_SYSKEYDOWN`・`WM_ACTIVATE`・`WM_SYSCOMMAND`・`WM_MENUCHAR`・`ToUnicodeEx` の頁）を読んだ。実装は 2 つに分ける。K1a はキーのイベントと配送、Win32 のキーのメッセージ、フォーカス・Tab・押したときのフォーカス・Focused の 3 つの擬似状態・ウィンドウの活性化。K1b は Disabled、ボタンの Enter と Space、キーボードでのスクロール、フォーカスしたノードを見える所まで動かすこと。

```csharp
// Platform が正規化して Core に渡すキーの入力（上の図の PlatformInput。§12.4 の注入の入口）
internal readonly record struct KeyInput(
    KeyEventKind Kind,          // Down / Up
    Key Key,                    // 論理キー（Win32 の VK から。配列に依存する）
    PhysicalKey PhysicalKey,    // 物理キー（スキャンコードと拡張の印から。配列に依存しない）
    Rune KeyChar,               // 押したキーの文字（ToUnicodeEx）。無いか、制御文字なら default
    KeyModifiers Modifiers,     // 押されている修飾キー
    bool IsRepeat,              // Down の自動の繰り返し（lParam の bit 30）。Up では false
    TimeSpan Timestamp,         // Platform がメッセージを受けた時刻（Stopwatch）
    bool PrefersCharacter = false);   // 修飾キーを外すと文字が変わるか、デッドキー（AltGr、P02b、§4.9）

public enum Key : ushort { None, Back, Tab, Enter, Escape, Space, PageUp, PageDown, End, Home, Left, Up, Right, Down, /* … */ }
public enum PhysicalKey : ushort { None, Backquote, Digit1, KeyA, Enter, ShiftLeft, ArrowLeft, /* … */ }
public enum KeyEventKind : byte { Down, Up }
[Flags] public enum KeyModifiers : byte { None = 0, Control = 1, Shift = 2, Alt = 4, Meta = 8 }   // Meta（Windows キー）は K1 で足す
public enum FocusEventKind : byte { FocusIn, FocusOut }

// ハンドラに渡すイベント。in で渡す。PointerEvent と同じ作り
public readonly struct KeyEvent
{
    public KeyEventKind Kind { get; }
    public Element Target { get; }           // 経路の元のノード（フォーカスしたノードか、根）
    public Element CurrentTarget { get; }    // 今呼んでいるハンドラのノード
    public Key Key { get; }
    public PhysicalKey PhysicalKey { get; }
    public Rune KeyChar { get; }
    public bool PrefersCharacter { get; }    // P02b（§4.9）
    public KeyModifiers Modifiers { get; }
    public bool IsRepeat { get; }
    public TimeSpan Timestamp { get; }
    public void StopPropagation();
}

public readonly struct FocusEvent
{
    public FocusEventKind Kind { get; }
    public Element Target { get; }           // フォーカスを得た（FocusIn）か失った（FocusOut）ノード
    public Element CurrentTarget { get; }
    public void StopPropagation();
}

public delegate void KeyHandler(in KeyEvent e);
public delegate void FocusHandler(in FocusEvent e);

// NodeInput（上）に足す。持つノードだけが払う（§2.5）
//   bool Focusable;  int TabIndex;  bool Disabled（自分の印。受け継いだ値は UiNode.Pseudo の Disabled）

// ウィンドウ（木）に 1 つ。K1 は根のスコープ 1 つ（§7.2）。UiTree から引ける（Element.Focus() のため）
internal sealed class FocusManager
{
    public NodeHandle Focused { get; }        // フォーカスしているノード（非アクティブの間も覚えている）。無ければ default
    public bool IsWindowActive { get; }
    public bool LastInputWasKeyboard { get; } // FocusVisible の元
}

// WindowInput（上）に足す
//   public bool Handle(in KeyInput input);   // 止めたら true（Platform は 0 を返す）。止めなければ false（DefWindowProc に渡す）
//   public void SetActive(bool active);      // Platform が WM_ACTIVATE から呼ぶ
```

- **`Key` と `PhysicalKey` の名前:** `Key` は Avalonia の `Key`（WPF の系統、`Avalonia.Base/Input/Key.cs` 15〜760 行目）の名前にそろえ、同じ値の別名（`Return` と `Enter`、`Prior` と `PageUp`）は持たない。左右の修飾キーは分ける（`LeftShift`・`RightShift` など。Avalonia の `Key.cs` 630 行目）。`PhysicalKey` は W3C の UI Events の `code` の名前にそろえる（Avalonia の `PhysicalKey.cs` 11 行目、`KeyA`・`Digit1`・`ShiftLeft`）。値の一覧は実装の PR で、Win32 の VK とスキャンコードの表と一緒に書く
- **Win32 のメッセージ:** `WM_KEYDOWN`・`WM_SYSKEYDOWN` を Down に、`WM_KEYUP`・`WM_SYSKEYUP` を Up にする（Avalonia の `Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 231〜259 行目。Flutter も 4 つと文字のメッセージを `KeyboardManager` に渡す、`flutter_window.cc` 862〜869 行目）。値ごとの元は次のとおり
  - `Key`: `wParam` の VK。`VK_SHIFT`・`VK_CONTROL`・`VK_MENU` は左右を区別しないので、`lParam` のスキャンコード（bit 16〜23）と拡張の印（bit 24、右の Ctrl と Alt で 1、文書）で左右を決める
  - `PhysicalKey`: `lParam` の bit 16〜23 のスキャンコードに、bit 24 が立てば `0xE000` を足した値を表で引く（Avalonia の `Input/KeyInterop.cs` 380〜392・475〜491 行目、Flutter の `keyboard_manager.cc` 250〜254 行目）。スキャンコードが 0 のメッセージ（`SendInput` で VK だけを与えたキー）は、Avalonia と同じく `MapVirtualKey` で VK からスキャンコードを引き直す。そのメッセージは拡張の印も立てず、`MAPVK_VK_TO_VSC_EX` も矢印に `0xE0` を付けなかった（Windows 11 26300）ので、拡張の印は、拡張のキーにしか無い VK（文書「About Keyboard Input」の「Extended-Key Flag」の一覧から、VK を主の Enter と共有するテンキーの Enter と、Control+Pause の Break を除いたものと、Windows キーと Application キー）から立てる（PR #356 のレビュー）
  - `IsRepeat`: `lParam` の bit 30（「キーがメッセージの前から押されていたら 1」、文書）。GPUI の `is_held` も bit 30 から読む（`gpui_windows/src/events.rs` 425 行目）。Flutter は自分の押下の記録から繰り返しを決める（`keyboard_key_embedder_handler.cc` 240〜245 行目）
  - `Modifiers`: メッセージに無いので、`GetKeyState` で `VK_CONTROL`・`VK_SHIFT`・`VK_MENU`・`VK_LWIN`・`VK_RWIN` を読む
  - `KeyChar`: `ToUnicodeEx` を `wFlags` の bit 2（「キーボードの状態を変えない」、Windows 10 1607 以降、文書）で呼ぶ。GPUI も同じ印で呼ぶ（`events.rs` 1613〜1689 行目）。デッドキー（負の戻り値）、何も書かなかったとき（0）、1 つの `Rune` にならないとき、制御文字（U+0000〜U+001F と U+007F）は `default`。Flutter も Ctrl+A の 0x01 のような制御文字を文字にしない（`keyboard_manager.cc` 191〜202 行目）
  - Down と Up は修飾キーそのものにも送る（Flutter と Avalonia。GPUI は修飾キーを `ModifiersChanged` にして、Down を送らない、`events.rs` 1490〜1538 行目）
  - 配らないもの: IME が使う `VK_PROCESSKEY`（Flutter も配らない、`keyboard_key_embedder_handler.cc` 177〜183 行目）と、`SendInput` の文字の `VK_PACKET`（GPUI も捨てる、`events.rs` 1490〜1538 行目）は、`DefWindowProc` に渡すだけにする
  - Windows は AltGr を左の Ctrl と右の Alt の 2 つの Down で送る。K1 はそのまま 2 つを配る（`Modifiers` は Control と Alt）。Flutter は偽の Ctrl の Up を作り（`keyboard_manager.cc` 20〜42・256〜279 行目）、GPUI は文字の入力を優先する印を立てる（`gpui/src/interactive.rs` 25〜35 行目）。文字の入力では、修飾キーを外した `ToUnicodeEx`（キーボードの状態を変えない印で呼ぶ）と比べて `PrefersCharacter` を立て、TextField はその印のキーを命令にしない（P02b の Grill、§4.9）
  - メッセージを `KeyInput` に直す関数は、修飾キーの状態と `ToUnicodeEx` の結果を引数で受ける。`SendMessage` ではキーの状態と配列を作れないので、本物のウィンドウのテストではその関数を直接確かめる（上の「ポインタの入力」の Alt と同じ）
- **OS に返す値:** `Handle` が止めた（`StopPropagation` された）キーには 0 を返し（「処理したら 0」、文書）、止めなかったものは `DefWindowProc` に渡す（Avalonia の `AppWndProc.cs` 987〜993 行目、GPUI の `events.rs` 417〜442 行目）。Flutter は止めなかったキーを送り直して `DefWindowProc` に届け、`WM_SYS*` は答えによらず OS に渡す（`keyboard_manager.cc` 109〜121・218〜220 行目）。P02b から、メッセージループは `WM_KEYDOWN` と `WM_SYSKEYDOWN` を `TranslateMessage` の前に配り、止めたキーは翻訳しないので、止めた Down からは `WM_CHAR` が生まれない（GPUI の形、§4.9）。K1 の間は、すべてのキーを `TranslateMessage` してから配り、`WM_CHAR` と `WM_SYSCHAR` を `DefWindowProc` に渡していた。`WM_CHAR` は `TextInputEvent` になり、`WM_SYSCHAR` は今のまま `DefWindowProc` に渡す
- **Alt とメニューのキー:** XylemUI のウィンドウにはメニューが無いので、`WM_SYSCOMMAND` の `wParam & 0xFFF0`（下の 4 ビットはシステムが使う、文書）が `SC_KEYMENU`（キーで開くウィンドウメニュー）なら 0 を返し、`DefWindowProc` に渡さない。Alt を押して離したとき、F10（`WM_KEYDOWN` の文書の Remarks）、Alt と文字、Alt+Space のどれも開かない。`SC_KEYMENU` の `lParam` は Alt と押した文字の文字コードである（文書）。Avalonia も上の語が 0 以下の `SC_KEYMENU` に 0 を返す（`AppWndProc.cs` 239〜243 行目）が、文字コードの上の語は常に 0 なので同じになる。`WM_MENUCHAR` には `MNC_CLOSE` を上の語にして返し、警告音を止める（Avalonia の 245〜249 行目、文書）。マウスで開く `SC_MOUSEMENU` は止めない。Alt+F4 は `WM_SYSKEYDOWN` を `DefWindowProc` に渡すと閉じる（アプリが止めれば閉じない。Avalonia と同じ）
- **配る経路:** 元は、ウィンドウがアクティブでフォーカスしたノードがあればそのノード、なければ根である（Avalonia の `KeyboardDevice.cs` 238 行目、GPUI の `gpui/src/window.rs` 6463〜6471 行目）。ウィンドウ（デスクトップとヘッドレスの両方が使う窓の核 `WindowCore`、§6.0。行 PL1 の前は `DesktopWindow` と `HeadlessApp`）は、根の関数が返したノードを自分の根の子に付けるので、フォーカスが無いときの元は、木の根でなく、根の関数が返したノード（`UiTree.KeyRoot`）にする。アプリが自分の根に付けたキーと動作のハンドラが、フォーカスが無くても経路に入る（行 KM1a で直した。それまでは木の根が元で、アプリのハンドラはフォーカスが無いと呼ばれなかった）。ポインタと同じく、capture のフェーズを根から元へ、bubble のフェーズを元から根へ呼び、`StopPropagation` で止める（Avalonia の Tunnel と Bubble、`InputElement.cs` 109 行目。GPUI の `window.rs` 6260〜6289 行目。Flutter は葉から根の bubble だけ、`fm` 2273〜2303 行目）。届ける時機、`Batch`、ハンドラの例外、ハンドラを動かす Scope は、上の「ポインタの入力」と同じ。止められなかった Down には、次の既定の動作をこの順で行う
  1. スクロールする箱のキー（下の「キーボードでのスクロール」）は、bubble の各ノードのハンドラの後に、そのノードで行う（ホイールと同じ場所）
  2. Tab（下の「Tab の順」）は、既定のキーマップの行 `tab`・`shift-tab` が動作 `focus::Next`・`focus::Previous` を頼み、木が受ける（行 KM2a、下の「既定のキーと動作」。キーのハンドラより先になった）。K1 では、bubble の最後、根の後で行っていた（Avalonia の `KeyboardNavigationHandler` は TopLevel の bubble のハンドラ、`KeyboardNavigationHandler.cs` 36・127〜133 行目）
  3. ボタンの Enter と Space は、`Primitive.Button` が自分に付けるふつうのハンドラである（下の「ボタンのキー」）
  4. 窓全体のアクセスキー（Alt+文字）と、メニューバーを選ぶ Alt と F10 は、Tab と同じく bubble の最後、根の後で行う（§13.1「窓全体のアクセスキー・Label・メニューバー」、行 P02d3）
- **フォーカスできるノード:** `NodeInput.Focusable` が立ち、自分も祖先も Disabled でなく、自分も祖先も `Hidden` でなく、ウィンドウの木にあるノード（Avalonia の `FocusManager.cs` 225・315〜319 行目と同じ条件）。`.Focusable()` の既定は false（Avalonia の `InputElement.cs` 24〜25 行目）。`Primitive.Button` は立てる（Avalonia の `Button.cs` 109 行目、Flutter の `material/ink_well.dart` 1333〜1336 行目）。フォーカスできるノードは Tab で止まる（Avalonia の `IsTabStop` の既定 true、`KeyboardNavigation.cs` 48〜52 行目。GPUI は `tab_stop` を付けたものだけ、`gpui/src/window.rs` 538〜560 行目）。`Focusable` のノードは、ハンドラが無くてもヒット領域を書く。押したときのフォーカスは当たったノードから祖先をたどるので、書かなければ、子の無い所を押しても後ろのノードに当たり、そのノードはフォーカスを得ない。後ろのノードへのポインタは、`BlocksPointer` と同じく遮る（K1a の実装で決めた）
- **Tab の順:** 下の §7.1。Tab の Down（繰り返しを含む）で、修飾キーが無ければ次へ、Shift だけなら前へ動かす。Control・Alt・Meta が付いた Tab は動かさない。動かしたら止める。フォーカスできるノードが 1 つも無ければ止めず、`DefWindowProc` に渡す（Flutter も動かせないときは OS に渡す、`focus_traversal.dart` 2333〜2349 行目）
- **押したときのフォーカス:** 左ボタンの Down で、経路を配る前に、元のノード（キャプチャ中はキャプチャしたノード）から祖先へたどり、最初のフォーカスできるノードにフォーカスする。何も無ければ変えない（何も無い所を押してもフォーカスを外さない、3 つとも）。Avalonia は PointerPressed の Tunnel のクラスのハンドラで同じことをする（`FocusManager.cs` 31〜41・289〜313 行目）。GPUI も、フォーカスを持つ要素は押すとフォーカスする（`div.rs` 2771〜2786 行目）が、zed の Button はそれを止める（`ui/button_like.rs` 877〜881 行目）。Flutter はボタンを押してもフォーカスしない（`ink_well.dart` の `handleTap`、1216〜1226 行目）。経路を配る前にフォーカスするので、アプリがこれを止める口は `.Focusable(false)` と、P02b の `.KeepsFocusOnPress()` である。後者を付けたノードとその子孫を押しても、フォーカスは動かない（zed の Button の形、§4.9。PR #352 のレビューの問い）
- **擬似状態:** Focused はフォーカスしたノードに、FocusWithin はそのノードと祖先に立てる。FocusVisible は、Focused で、`LastInputWasKeyboard` のときに立てる。`LastInputWasKeyboard` は、キーの Down で true、ポインタの Down と Move で false になり、false から始まる（GPUI の `window.rs` 5600〜5609・2178 行目、`focus_visible_style` は `div.rs` 3416〜3434 行目）。マウスでフォーカスした後にキーを押すと輪が出る。Avalonia は Tab と方向キーで来たフォーカスだけに `:focus-visible` を立てる（`InputElement.cs` 599 行目）。フラグが変わったら、その状態の `PaintStyle` を持つノードにだけ `ChangeKind.Color` の印を付ける（V1c と同じ）
- **ウィンドウの活性化:** Platform は `WM_ACTIVATE` の `wParam` の下の語で `SetActive` を呼ぶ。`WA_INACTIVE` なら false、`WA_ACTIVE` と `WA_CLICKACTIVE` なら true である（文書）。メッセージは `DefWindowProc` にも渡す（最小化されていなければキーボードのフォーカスをウィンドウに置く、文書）。非アクティブになると、フォーカスしたノードに FocusOut を配り、Focused・FocusVisible・FocusWithin を下ろし、ノードは覚えておく。アクティブに戻ると、覚えたノードのフラグを立て直して FocusIn を配る。非アクティブの間に、覚えたノードを外す・隠す・`.Focusable(false)` にすると、その場で（イベント無しで）フォーカスが空になるので、戻ったときに覚えたノードはいつもフォーカスできる（下の「外す・隠す・Disabled にする」、PR #356 のレビュー）。3 つとも同じ形である（Avalonia の `TopLevel.cs` 867〜873 行目と `WindowBase.cs` 332〜344 行目、Flutter の `fm` 1868〜1891 行目、GPUI の `window.rs` 3519〜3549 行目）。Core は OS の状態を読まず、`SetActive` だけで決める（§12.4）
- **フォーカスの知らせ:** フォーカスが移るときは、フラグと `IsFocused` を書き換えてから、前のノードに FocusOut を、新しいノードに FocusIn を、それぞれのノードを元とする経路（capture と bubble）で配る（Avalonia は `LostFocus` の後に `GotFocus`、どちらも bubble、`KeyboardDevice.cs` 203〜218 行目と `InputElement.cs` 82〜101 行目。DOM の `focusout`・`focusin`）。自分のことかは、ハンドラが `Target` で見分ける。GPUI は自分だけの `on_focus`・`on_blur` と、経路の `on_focus_in`・`on_focus_out` を持つ（`app/context.rs` 558〜621 行目）。FocusIn と FocusOut を配っている間にフォーカスを動かすこと（ハンドラの中の `Element.Focus()`、Tab）は、その場では行わず、配り終えてから行う。配っている途中の経路とフラグを書き換えないためである（上の「当て直し」と同じ、PR #327 のレビュー）
- **`Element.Focus()` と `IsFocused()`:** `Focus()` はフォーカスできるノードにフォーカスして true を返し、できなければ何もせず false を返す（Avalonia の `Focus()` も bool を返す）。`LastInputWasKeyboard` は変えないので、輪はその前の入力で決まる。非アクティブの間に呼ぶと、覚えるノードを替えるだけで、アクティブに戻ったときにそこへ戻す。`IsFocused()` は Focused のフラグと同じ値の `IReadOnlySignal<bool>` で、初めて求めたときに作り、`UiTree` の表に持ち、ノードを解放すると捨てる（`ScrollState` と同じ置き方、§3.4.1）
- **外す・隠す・Disabled にする:** フォーカスしたノードかその祖先を木から外す（`UiTree.Remove`）と、外す前に、そのノードから FocusOut を配ってから、フォーカスを空にする。Scope を破棄している途中なら、破棄された Scope のハンドラは呼ばない（§2.13「ハンドラを動かす Scope」）。`Hidden` にする、Disabled にする（自分か祖先）、`.Focusable(false)` にしたときも、フォーカスを空にして FocusOut を配る。空になった後のキーは根へ配り、次の Tab は先頭から始める。兄弟へは移さない（Avalonia の `FocusManager.cs` 81〜104・134〜146 行目と `InputElement.cs` 523〜527・564〜576 行目。Flutter は囲むスコープの前のノードに戻す、`fm` 950〜960 行目。GPUI は id を持ったまま失ったと知らせる、`window.rs` 3521〜3531 行目）
- **Disabled（K1b）:** `.Disabled(bool)` と `.Disabled(IReadOnlySignal<bool>)` は自分の印（`NodeInput.Disabled`）を書き、自分か祖先の印が立つノードに `PseudoState.Disabled` を立てる（Avalonia の `IsEffectivelyEnabled`、`InputElement.cs` 1043〜1059 行目。Flutter と zed は部品ごとの印で受け継がない、`ink_well.dart` 1292〜1294 行目と `ui/button_like.rs` 486 行目）
  - 自分の印が変わると、部分木をたどってビットを立て直す（自分の印を持つ子孫の部分木は、その印のまま）。Disabled の親に子を付けると、付けた部分木にビットを立てる。費用は変わった部分木のノードの数で、変化のときだけ払う
  - Disabled のノードとその子孫のハンドラ（ポインタ・キー・フォーカス）は呼ばない。ヒット領域は今のまま書くので、ポインタは Disabled のノードで止まり、後ろへ通らない。経路の元は、当たったノードから祖先へたどった最初の Disabled でないノードにする（Avalonia のヒットテストは Disabled の要素を飛ばす、`Input/InputExtensions.cs` 45〜49 行目）。Hovered・Pressed・カーソルもその元から決める
  - Disabled のノードはフォーカスできない。フォーカスしたノードが Disabled になったら、上の「外す・隠す」と同じにする
- **ボタンのキー（K1b）:** `Primitive.Button` は、修飾キー（Control・Alt・Meta・Shift）の無い Enter と Space を、自分の bubble のハンドラで受けて止める。受けるのは、ボタン自身がキーの元（`Target`）のときだけで、フォーカスした子孫のキーは子孫のものにする。Space の Up は、修飾キーによらず Click にする（Down は修飾キーの無いときだけ受ける）。Space を押している間にボタンが Disabled になると、`UiTree` が Disabled にするノードの Pressed を下ろすので、ボタンは Click せずに離れる。Disabled のノードのハンドラは呼ばないので、FocusOut からは下ろせない（PR #360 のレビュー）
  - Enter は Down（繰り返しを含む）で Click にする
  - Space は Down（繰り返しでないもの）で自分に Pressed を立て、Up で Pressed が立っていれば下ろして Click にする。Pressed の間にフォーカスを失ったら（非アクティブを含む）、Click せずに下ろす
  - Avalonia と同じ形である（`Button.cs` 307〜344・465〜469 行目。Avalonia の Enter はフォーカスを要らないが、ここではフォーカスしたボタンだけ）。Flutter は Enter と Space を Down と繰り返しのたびに Click にし（`widgets/app.dart` 1265〜1269 行目、`widgets/shortcuts.dart` 576〜580 行目）、GPUI はどちらも Up で Click にする（`div.rs` 3016〜3079 行目）
  - キーでの Click も、ボタンを元に `PointerEventKind.Click` を bubble で配る。`OnClick` と、祖先の Click のハンドラが同じに受ける。`ClickCount` は 0、`Position`・`LocalPosition` は NaN、`Button` と `Buttons` は `None`、`Modifiers` は `None`（修飾キーの無い Enter と Space だけが Click になる）、`PointerType` は `Mouse` にする。ハンドラは `ClickCount` の 0 でキーからの Click と見分ける。`PointerType` にキーボードの値は足さない（ポインタの機器の種類の列挙で、Touch と Pen の行 I1 が使う）（PR #352 のレビュー）。I1 で足した欄は、`PointerId` が 0、`IsPrimary` が true、`Pressure`・`TiltX`・`TiltY`・`Twist` が 0、`IsEraser`・`IsInverted` が false、`GetIntermediatePoints()` が空である（§7「タッチとペン」）
- **キーボードでのスクロール（K1b）:** 既定のキーマップの行が動作 `scroll::` を頼み、どのハンドラも受けなければ木が受ける（行 KM2a、下の「既定のキーと動作」。K1b では、bubble の各ノードのハンドラの後で、そのノードが受けていた。今は、キーのハンドラより先である）。フォーカスしたノードから祖先へたどり、`Scroll` の軸を持つ箱が、修飾キーの無い Down（繰り返しを含む）を次のように受ける。位置が実際に変わったときだけ受け、端なら外側の箱へ渡す（ホイールと同じ連鎖、§3.4.1）。量は論理画素で、アニメーションは付けない（V2 と同じ。Flutter は 100 ms で動かす、`scrollable_helpers.dart` 512〜516 行目）
  - 上下の矢印: 縦が `Scroll` なら ±50（Flutter の 1 行、`scrollable_helpers.dart` 445〜446 行目）
  - 左右の矢印: 横が `Scroll` なら ±50
  - PageUp と PageDown: 縦が `Scroll` なら、見える大きさ（`ScrollState.Viewport`）の高さの ±0.8 倍（Flutter の 1 ページ、同 438〜442 行目。Avalonia は見える大きさの 1 倍、`ScrollViewer.cs` 428〜433・797〜809 行目）
  - Home と End: 縦が `Scroll` なら縦の 0 と最大へ、縦が無く横が `Scroll` なら横の 0 と最大へ
  - Flutter は Ctrl+矢印と PageUp・PageDown を割り当て、矢印だけはデスクトップではフォーカスの方向移動に使う（`app.dart` 1275〜1305 行目）。XylemUI は矢印でのフォーカス移動を部品に任せる（§7.2）ので、部品が止めなかった矢印を行のスクロールにし、Home と End を端にあてる（K1 の Grill の Q15）。GPUI はキーでスクロールしない（`div.rs` 2833 行目のホイールだけ）
- **見える所まで動かす（K1b）:** キーボード（Tab）か `Element.Focus()` でフォーカスが移ったら、次のフレームの layout の pass の後（スクロールの範囲を書いた後、§3.4.1）、フォーカスしたノードから祖先へ、スクロールする箱（`Hidden` か `Scroll` の軸）ごとに、ノードの枠の箱が見える大きさに入るよう最小の量だけ位置を動かす。箱より大きいノードは、始まりの辺をそろえる。外側の箱へは、内側の箱で動かした後の位置で続ける。押したときのフォーカスでは動かさない。Flutter は移動の後に `Scrollable.ensureVisible` を呼び（`focus_traversal.dart` 202〜215 行目）、Avalonia は `BringIntoViewOnFocusChange`（既定 true、`ScrollViewer.cs` 22〜23・789〜795 行目）で同じことをする
- **費用:** キーの経路は、ポインタの経路の配列を使い回す。Tab は木を 1 回たどるだけで（§7.1）、割り当てない。定常状態のキーの配送、Tab の移動、キーボードでのスクロールのフレーム、フォーカスが変わるフレームは割り当て 0
- **確かめ方（§12.1 の層）:**
  - 第 2 層（Core、すべての OS）: `KeyInput` と `SetActive` を `WindowInput` に注入する（§12.4）。capture と bubble の順と `StopPropagation`、フォーカスの無いときの根、Tab の順（`TabIndex`、同じ値の木の順、端で先頭へ、Shift で前、`Hidden` と Disabled を飛ばす、候補が無ければ止めない）、押したときのフォーカス（最も近い祖先、何も無い所）、Focused・FocusVisible・FocusWithin の立ち方と印、非アクティブと戻り、FocusIn と FocusOut の順と経路、配っている途中の `Focus()`、外す・隠す・Disabled にしたとき、Disabled の受け継ぎとハンドラ、ボタンの Enter と Space（Space を押している間に失ったフォーカス）、キーボードでのスクロール（量・連鎖・修飾キー）、見える所まで動かすこと
  - 第 3 層（表示リスト）: Focused・FocusVisible・Disabled の `PaintStyle` が表示リストに出ること、キーボードでスクロールした後の子の位置
  - Platform の本物のウィンドウ: メッセージを `KeyInput` に直す関数（VK・スキャンコード・拡張の印・bit 30・修飾キー・`ToUnicodeEx` の結果を引数で）、`WM_KEYDOWN` を止めたときに 0 を返すこと、`SC_KEYMENU` に 0 を返すこと、`WM_MENUCHAR`、`WM_ACTIVATE` から `SetActive`
  - WARP: 足さない。擬似状態の見た目の画素は、V1c の WARP のテストが確かめている
  - 費用: `input` に、キー 1 つの配送（深さ 1 と 50）と、10,101 ノードの木での Tab 1 回を足す。どれも割り当て 0
- **後の行に送るもの:**
  - 文字の入力（`TextInputEvent`）、止めた Down の後の `WM_CHAR`、AltGr の扱いは行 P02b で決めた（§4.9）。IME は §4.7（行 P02c）
  - スコープを積むことと `IsModal` のフォーカストラップ（§7.2）、`XylemUI.Testing` の `app.Keyboard` と `app.Focus`（§12.4）は行 P02d（スコープとトラップ。§7.2「P02d で入れる形」）と P02a（`app.Keyboard` と `app.Focus`）
  - 仮想化の境界でのキーボードの移動（§3.4.2 の `IVirtualizedFocusHost`）は行 P02e、a11y へのフォーカスの知らせ（§4.4.1。AccessKit への毎回の更新にフォーカスを持つ節を書く。フォーカスの変化は前か次の節の Focused も変えるので、その節と一緒に渡る。別の知らせの口は #633 の実装で外した）は行 P02g（P02e の Grill、Issue #606）
  - キーの組み合わせから動作への仕組み（Flutter の `Shortcuts` と `Actions`、Avalonia の `KeyBindings`、GPUI の keymap と action）は行 K2

**ショートカットと動作（K2 の Grill でオーナーが決定、Issue #805）:** キーの組み合わせから動作を呼ぶ仕組みを持つ。「名前を持つ動作」と「キーの並びから動作への表（キーマップ）」の 2 つに分ける。実装は行 KM1a・KM1b・KM2 で、ローカライズの行 LC1 の前に入れる。

比べた 3 つ:

- **Flutter 3.47.8:** キーの組み合わせを `Intent`（型）に結び、フォーカスしたノードから上へたどって `Action` を探す（`packages/flutter/lib/src/widgets/shortcuts.dart` 922〜937 行目、`actions.dart` 759〜778 行目の `_visitActionsAncestors` と 959 行目）。Tab、Enter と Space、Esc、スクロールのキーは既定の表にあり、アプリが差し替えられる（`widgets/app.dart` 1263〜1275・1408〜1418 行目）。キーの処理は文字の入力より前（`services/hardware_keyboard.dart` 978〜986 行目）。文字の欄は、Space と Enter を IME に返す指定を自分で持つ（`widgets/default_text_editing_shortcuts.dart` 326〜329 行目）。メニューのショートカットは表示だけ（`material/menu_anchor.dart` 802〜805 行目）。照合は論理キーで、記号は文字で照合できる（`shortcuts.dart` 576〜580・766 行目）。動作に名前は無い。
- **Avalonia 12.1.4:** `KeyBinding` はキーと `ICommand` の組で、フォーカスした要素から親へたどり、KeyDown のハンドラより前に試す（`src/Avalonia.Base/Input/KeyboardDevice.cs` 262〜292 行目）。名前の付いた動作の仕組みは無い。Tab、ボタンの Enter と Space、スクロールは、各コントロールに直書き（`src/Avalonia.Controls/Button.cs` 303〜312 行目）。`MenuItem.InputGesture` は表示だけ（`MenuItem.cs` 262〜268 行目）。照合は論理キーだけで、記号には使うなと書いている（`src/Avalonia.Base/Input/KeyEventArgs.cs` 18〜34 行目）。
- **GPUI（zed v1.25.3）:** 動作は名前を持つ型で、名前と JSON から作れる（`crates/gpui/src/action.rs` 351〜358 行目）。キーマップは「キーの並び、動作、文脈の条件」の表で、深い文脈が勝ち、同じ深さでは後から足したものが勝ち、`null` で外せる（`crates/gpui/src/keymap.rs` 150〜164 行目）。複数のキーを続けて押す形を持ち、待つ時間は 1 秒（`crates/gpui/src/window.rs` 1367 行目）。動作のハンドラは、フォーカスから根へたどり、既定でそこで止まる（同 6561 行目）。`secondary` は macOS で Cmd、ほかで Ctrl（`crates/gpui/src/platform/keystroke.rs` 143〜149 行目）。

決めたこと:

- **動作:** 動作は型で書く（引数を持てる）。名前は `XylemUI.Generators` の Source Generator が登録する。リフレクションは使わない（§0.1）。`XylemUI.Generators` のプロジェクトは、行 KM1a が最初の Source Generator として作った（`src/XylemUI.Generators`、PR #810）。ローカライズの行 LC3（§4.11 の ARB の生成器）がそこへ足す。名前から動作を作る口を持つ（利用者のキーマップ、メニュー）。
- **届け方:** 動作のハンドラはノードに付ける。フォーカスしたノードから根へたどり、最初に受けたハンドラで止まる。ハンドラは「受けない」と返して上へ送れる。Flutter の、最も近い対応が無効なら外側を試さずに終わる動きは採らない。
- **キーマップ:** 行は「キーの並び、動作、文脈の条件」。文脈は、ノードが名前で名乗る（GPUI の `key_context`）。フォーカスに近い文脈の行が勝ち、同じ深さでは後から足した行が勝つ。動作を `null` にした行は、その割り当てを外す。
- **順:** キーが押されたら、キーマップ、キーのハンドラ（`KeyEvent`、上）、文字の入力（§4.9）の順に試す。修飾キーを外すと文字が変わるキー（`PrefersCharacter`）は、文字の欄がフォーカスにあれば、先に文字の入力へ送る（GPUI の `prefer_character_input`）。
- **照合:** 論理キー（`Key`）と修飾キーで照合する。記号のために、文字（`KeyChar`）で照合する指定も持つ。修飾キーに、Windows と Linux で Ctrl、macOS で Cmd になる `secondary` を持つ。
- **続けて押す形:** 複数のキーを続けて押す割り当てを持つ（Ctrl+K の後に Ctrl+S）。途中まで合った状態で 1 秒待ち、合わなければ、溜めたキーをキーのハンドラと文字の入力へ流し直す。溜めている間にフォーカスが動いたら、溜めたキーは流さずに捨てる（GPUI も、フォーカスを移す時と外す時に溜めた入力を捨てる。zed v1.25.3 の `crates/gpui/src/window.rs` の `focus` と `blur`。PR #811 のレビュー）。
- **既定のキー:** K1 が既定のハンドラとして組み込んだ Tab と Shift+Tab、Enter と Space、Esc、スクロールのキー（上の「キーの入力とフォーカス」）と、文字の欄の編集のキー（§4.9）を、既定のキーマップと動作に載せ直す。アプリは差し替えられる。載せ直す前と後で、キーの配送の時間と割り当て（§11.3 の Zero-Alloc の場面）を測り、遅くなれば PR に書いてオーナーに諮る。
- **OS ごとの既定:** 既定のキーマップは OS ごとの表にする。行 KM2 は Windows の分を書く。
- **メニュー:** メニューとメニューバーの項目（§13.1）は、動作を指せる。キーの表示はキーマップから引き、有効か無効かは、今のフォーカスからその動作のハンドラが見つかるかで決める（GPUI の `MenuItem::action`）。出すキーは、キーを押したら見つかる行のものである（`element.KeyBindingFor<T>()`）: 今のフォーカスの文脈で条件が成り立ち、同じキーの並びのほかの行（動作を外す行、別の動作の行）に負けていない行。外した割り当てや、その文脈で効かない行のキーは出さない（PR #811 のレビュー）。表示と登録を別に持つ形（Flutter、Avalonia）は採らない。
- **利用者のキーマップ:** フレームワークは、実行中に行を足す・外す API と、キーの並びの文字列（`ctrl-shift-p`）の解析と表示を持つ。優先は、利用者の行が既定の行より上。設定ファイルの形式と読み込みは、アプリの側に置く（GPUI と zed の分け方）。

**細部（KM1 の Grill でオーナーが決定、Issue #807）:**

- **登録:** 動作の型に属性を付ける（`[Action("editor::Save")]`）。Source Generator が「名前から動作を作る関数」の表を生成する。名前の重複はビルドのエラーになる。アプリが起動時に 1 行ずつ登録する形は採らない。書き忘れた動作が、キーマップから実行時まで見つからないためである。GPUI はマクロで自動に登録する（`crates/gpui/src/action.rs` 351〜358 行目が、その表を引く）。
- **ハンドラ:** `element.OnAction<T>(handler)`。ハンドラは動作の値を受け取り、「受けない」と返すと上へ送る。キーのイベントと同じく、capture と bubble の 2 つの段を持つ（GPUI の `capture_action` と `on_action`、`crates/gpui/src/elements/div.rs` 430〜460 行目）。
- **コードからの実行:** `Dispatch(action)` を公開する。フォーカスしたノードから届ける。ボタン、メニュー、コマンドパレットが使う。
- **文脈の条件:** GPUI と同じ文法にする。ノードは `.KeyContext("Editor")` と名乗り、`mode = full` のような値も持てる。条件は `&&`・`||`・`!`・`==`・`!=` と、子孫を表す `>`（`crates/gpui/src/keymap/context.rs` 221〜248 行目）。
- **キーの並びの書き方:** GPUI と同じにする。`ctrl-shift-p` の形で、続けて押す形は空白で区切り（`ctrl-k ctrl-s`）、`secondary-` を持つ（`crates/gpui/src/platform/keystroke.rs` 115〜120 行目）。書き損じは、行を足したときに例外にする。
- **キーの表示:** Windows では `Ctrl+Shift+P` の形にする。区切りは `+`、修飾キーの順は Ctrl、Alt、Shift、Win。WinUI は、修飾キーを `VirtualKeyModifiers` の列挙の順（Control = 1、Menu = 2、Shift = 4、Windows = 8）に並べ、`+` で区切る（Microsoft Learn の「Keyboard accelerators」と `VirtualKeyModifiers`）。Flutter の Apple のほかの順（Alt、Ctrl、Meta、Shift。`packages/flutter/lib/src/material/menu_anchor.dart` 2536〜2562 行目）には合わせない。修飾キーとキーの名前は、ローカライズの辞書（§4.11、行 LC4 の部品の文言）から読める形にする。
- **アクセスキーとの順:** キーマップを、ウィンドウのアクセスキー（Alt+文字）とメニューバーのキー（上の「Alt とメニューのキー」）より先に試す。`alt-f` を割り当てたら、そちらが勝つ。Avalonia も、`KeyBindings` を KeyDown の配送より前に試す。
- **実行できるかの読み取り:** 「今のフォーカスから、その動作のハンドラが見つかるか」を、リアクティブな読み取りにする。フォーカスが移るか、ハンドラが増減したときにだけ、読んだ所が再実行される。
- **受け入れ:** 割り当てに合うキーを押して動作が届くまでの割り当てが 0（Zero-Alloc のテスト、§11.3）。キーの配送の時間を、今の値（`docs/benchmarks/k1a-keys-focus.md`）と同じ回の中で比べる。
- **PR:** 2 つに分ける。KM1a は、`XylemUI.Generators`、動作、ハンドラ、配送、`Dispatch`、実行できるかの読み取り。KM1b は、キーマップ、照合、続けて押す形、キーの並びの文字列。公開の型の名前は、それぞれの PR で出す。

**キーと文字の入力の順（KM1b の Grill でオーナーが決定。PR #806 のレビューの 3 点）:**

- **文字になるキー:** 文字を受ける欄にフォーカスがあり、キーが文字になる（Ctrl・Alt・Win が無く、`KeyChar` を持つ）ときは、そのキーをキーマップで引かず、キーのハンドラと文字の入力へ送る。「文字を受ける欄」は、フォーカスしたノードが文字の入力の相手（§4.7 の `ITextInputClient`）を持ち、読み取り専用でないことである。キーが下りた時点では、後から来る文字を欄が受けるかは分からないので、「欄が受けなかったときだけキーマップを試す」形にはしない（行 KM1b の実装で決めた）。Space は文字になるキーなので、欄が先である。Enter は文字にならない。複数行の欄が Enter を取るのは、欄の文脈の行が、文脈の無い行より深いからである（行 KM2 で、欄の編集のキーを欄の文脈の行にする）。途中まで合ったキーがある間（下の「素の文字で始まる並び」）は、欄にフォーカスがあっても、次のキーをキーマップで引く。上の「順」の `PrefersCharacter` の規則を、文字になるキーの全部に広げる。Flutter の形（欄が Space と Enter を止める割り当てを持つ、`packages/flutter/lib/src/widgets/default_text_editing_shortcuts.dart` 326〜329 行目）は採らない。利用者が素の文字のキーを割り当てると、欄ごとに止める行を足さない限り、文字が打てなくなるためである。GPUI は、同じ判定（入力ハンドラが `accepts_text_input` と答えるか）を `prefer_character_input` のキーにだけ使う（`crates/gpui/src/window.rs` 5986〜6008 行目）。エディタのモードで素のキーを割り当てたいアプリは、そのモードの間、欄が文字を受けないと答える。
- **IME の変換中:** 変換中は、キーマップを試さず、キーを IME に渡す（§4.7）。変換中の Enter・Esc・矢印を、既定のキーの動作が取らない。行 KM2 で既定のキーを載せ直すときに、変換を壊さないことをテストにする。
- **素の文字で始まる並び:** 許す（`g g` など。GPUI の `assets/keymaps/vim.json` 96 行目）。文字を受ける欄にフォーカスがある間は、上の規則で文字が先なので、並びは始まらず、欄への文字は遅れない。

**引数のある動作を名前から作る口（KM1b の Grill でオーナーが決定）:** Source Generator が、動作の型の公開のプロパティ（整数、小数、真偽、文字列、列挙）ごとに、名前と値の文字列から設定するコードを生成する。`ActionRegistry` は、名前と引数から動作を作れる。利用者のキーマップの行に、動作の名前と引数を書ける（GPUI は `["picker::ConfirmInput", { "secondary": false }]` の形で、名前と JSON から作る。`assets/keymaps/default-windows.json` 23 行目）。プロパティの型がその 5 種類のほかなら、ビルドの警告にして、その動作は名前から引数つきでは作れない。コードから動作の実体を渡す割り当ては、どの型の引数でも使える。行 KM1a の表は、引数なしのコンストラクタだけを呼ぶ。


**既定のキーと動作（KM2 の Grill でオーナーが決定、Issue #812）:** K1 と部品がコードに直書きしているキーを、既定のキーマップの行と動作に載せ直す。実装は行 KM2a・KM2b・KM2c。

- **ボタンの Enter と Space は載せ直さない。** K2 の決定（Enter と Space も載せ直す）を変えた。動作は「頼まれた 1 つの時点」しか持たない。Space は、押した時に押した見た目になり、離した時にクリックする（上の「キーの入力とフォーカス」、Windows の動き）ので、押下と解放の 2 つの時点が要る。GPUI も、ボタンの Enter と Space だけは要素に組み込み、キーマップを通さない（`crates/gpui/src/elements/div.rs` 3016〜3071 行目）。Flutter の `ActivateIntent` は押した時に動き、離した時の形を持たない。アプリが変えたければ、文脈を付けて `space` や `enter` を別の動作に割り当てる（キーマップが先である）。
- **順が変わる。** 今は、Tab・Esc・スクロールのキーは「キーのハンドラが止めなかったときの既定」で、キーのハンドラが先である。載せ直すと、キーマップが先になる（上の「順」）。キーのハンドラで Tab や矢印を止めて自分で使っていた部品とアプリは、自分の文脈の行で上書きする形に変える（深い文脈の行が勝つ）。GPUI と同じ順である。Flutter は、既定の `Shortcuts` をアプリの根に置くので、子孫のキーのハンドラが先になる。その形は採らない。キーマップを 2 か所（キーのハンドラの前と後）で引くことになるためである。たとえば、スクロールできる箱の中で、矢印をキーのハンドラで受けて選択を動かしていたアプリは、そのままだと矢印が `scroll::` に取られる。自分のノードに文脈を付け、その文脈の行で矢印を自分の動作に割り当てる。
- **Core の既定の行は、文脈 `Window` を持つ（PR #813 のレビュー。このマージで決定とする）。** 木は、文脈の並びの先頭に、根の文脈 `Window` を持つ（どのノードにも付けない）。Core の既定の行（下の表の `focus::`・`popup::`・`scroll::` と `menu::OpenContextMenu`）は条件 `Window` を持つので、深さが 1 で最も浅く、部品とアプリのどの文脈の行にも、文脈の無い行にも負ける。したがって、アプリが文脈なしで足した行は、Core の既定に必ず勝つ（`tab` を文脈なしで別の動作に割り当てると、どこでも Tab がその動作になる。PR #813 の再レビュー）。文脈の無い行は「最も深い文脈」として数えるので（上の「キーマップ」）、Core の既定を文脈なしにすると、フォーカスが部品の文脈のノードの子孫にあるとき（メニューの項目、Select の一覧の行、ListBox やツリーの行）、部品の行より Core の `scroll::LineDown` が先に試され、経路の上にスクロールの箱があると、選択が動かずにページがスクロールする。足す順（Core が先、部品が後）に頼る形も採らない。zed の既定のキーマップも文脈の無い `up`・`down`・`tab`・`escape` を持つが、割り当て先は `menu::` で、メニューのハンドラが経路に無ければ誰も受けない。ここの `scroll::` は経路の上の箱が受けるので、受け手がいる場面がずっと広い。
- **動作を受ける所:** Core の動作（下の表の `focus::`・`popup::`・`scroll::`）は、どのノードのハンドラも受けなかったときに、木が受ける。`scroll::` は、経路の上の、その向きにスクロールできる最も近いスクロールの箱が受ける。受ける箱が無いか、端にいて動かなければ、動作は受けられず、キーはキーのハンドラへ進む。部品の動作（`text::`・`menu::` など）は、部品が自分のノードに付けたハンドラが受ける。
- **既定の行を足す所:** 各パッケージ（Core、Primitives）が、自分の既定の行を足すメソッドを公開する。Source Generator が、アプリのモジュール初期化子に、動作の表（上の「登録」）と同じ仕組みで、参照するパッケージのそのメソッドを呼ぶコードを書く。既定の行は、アプリと利用者の行より前に入るので、後から足した行が勝つ。パッケージの間は、依存の順（Core、Primitives、テーマ）に呼ぶ。名前の順には頼らない。アプリが手で呼ぶ形は、呼び忘れが実行時まで見つからないので採らない。`XylemUI.Desktop` は `XylemUI.Primitives` を参照しないので、起動のコードから直には呼べない。
- **キーマップが取った Down のキーの Up は、キーのハンドラへ届く（行 KM2a でオーナーが決定、Issue #814）。** 比べた 3 つとも、Up は割り当てと無関係にハンドラへ届く。GPUI は、キーストロークを持たないイベントを、照合を通さずにキーのリスナーへ進める（`crates/gpui/src/window.rs` 6061〜6071 行目）。Avalonia が `KeyBindings` を引くのは `KeyDown` の時だけである（`Avalonia.Base/Input/KeyboardDevice.cs` 262 行目）。Flutter の `SingleActivator.accepts` は `KeyDownEvent` と `KeyRepeatEvent` だけを受ける（`packages/flutter/lib/src/widgets/shortcuts.dart` 576〜581 行目）。
- **KM2a の形（Issue #814）:** Core の動作は `FocusActions.Next`・`Previous`、`PopupActions.Dismiss`、`ScrollActions.LineUp` などの型で、どれも `CoreAction` を継ぐ。`OnAction<ScrollActions.LineDown>` で受けたノードが先に受け、受けないか `Propagate()` したら木が受ける。木が受ける動作は、`CanDispatch` では常に「実行できる」と答える（動くかどうかは聞かない）。既定の行を足すメソッドは、パッケージが `[assembly: DefaultKeyBindings(typeof(X))]` で名指しするクラスの `public static void AddDefaults(Keymap keymap)` で、Core は `CoreKeyBindings`、Primitives は `PrimitiveKeyBindings` である。Source Generator は、アプリのモジュール初期化子に、動作の表の登録の後、`Keymap.RegisterDefaults(X.AddDefaults)` を依存の順に書く（参照し合わないアセンブリの間は名前の順、アプリ自身のものは最後。メソッドが無いか呼べなければエラー XYLEM007）。登録の後に作るキーマップ（`new Keymap()` と `Keymap.Default`）は、どれも既定の行から始まる。`Keymap.Default` は、最初に読んだ時に作る。
- **部品のキー（行 KM2b、Issue #816）:** 文字の欄・メニュー・Select・メニューバー・選択の領域は、自分のノードに部品の文脈（`TextField`、複数行なら `multiline` も、`Menu`、`Select`、`SelectList`、`MenuBar`、`SelectionArea`）を付け、下の表の行（`PrimitiveKeyBindings`）が頼む動作を、ノードの動作のハンドラで受ける。部品が受けられない動作（読み取り専用の欄の編集、1 行の欄の上下、`OnSubmit` の無い欄の `text::Submit`）は受けず、キーの次の行が試される。最後は Core の行である。動作の型は `TextActions`・`MenuActions`・`SelectActions`・`MenuBarActions` の中にあり、アプリは部品の文脈の行で、キーを別の動作に割り当てるか外す。部品の動作は、部品ごとに基底の型（`TextAction`・`MenuAction`・`SelectAction`・`MenuBarAction`）を持ち、部品はその型に 1 つのハンドラを付ける（Core の内部の `OnActionsOf<T>`。派生の型の動作も受ける）。動作の型ごとに `OnAction<T>` を付ける形は、欄 1 個の割り当てが 5.3 KB から 19.9 KB になり、メニューバーのメニューを開くフレームが約 11 µs 延びたので、採らない（`docs/benchmarks/km2b-part-keys.md`）。公開の `OnAction<T>` は、その型だけを受けるままである。1 つの動作にキーが 2 つある行（切り取り・コピー・貼り付け・やり直し）は、メニューに出すキー（`ctrl-x`・`ctrl-c`・`ctrl-v`・`ctrl-y`）を後に足す。`KeyBindingFor` は、後から足した行を返すためである。
- **メニューが使わない矢印は、ページをスクロールしない（KM2b の前にオーナーが決定、Issue #816）。** メニューのパネルは、`menu::SelectPrevious`・`SelectNext`・`SelectFirst`・`SelectLast` を、フォーカスが動かなくても受ける。`menu::OpenSubmenu`（項目にサブメニューが無い）と `menu::CloseSubmenu`（サブメニューでない）も、何もせずに受ける。メニューバーから開いたメニューだけは受けず、次の行（`MenuBar` の `menubar::Next`・`Previous`）が隣のメニューを開く。Avalonia は、メニューが使わない矢印を処理済みにしないが（`Avalonia.Controls/Platform/DefaultMenuInteractionHandler.cs` 445〜475・512〜538 行目）、ポップアップが別の最上位の木（`PopupRoot` は `WindowBase`、`Primitives/PopupRoot.cs` 19 行目）なので、下のページには届かない。XylemUI は、ポップアップのキーと動作をアンカーの祖先へ流す（§7.3）ので、メニューの側で受けて止める。K1 では、メニューが受けなかった矢印は外側のスクロールの箱へ進んでいた。
- **部品の文脈とアプリの文脈（同じ決定）:** ノードは、部品の文脈（`PartKeyContext`、部品が付ける）と、アプリの文脈（`KeyContext`）を別に持つ。条件には、2 つを合わせた 1 つの文脈として見せる（名前は両方、同じキーの値はアプリのもの）。アプリが欄に `KeyContext("Search")` を付けると、ノードの文脈は `TextField Search` になり、欄の行は効いたままである。アプリがもう一度呼ぶと、アプリの分だけが置き換わる。GPUI は、要素に文脈が 1 つで、設定すると置き換わる（`crates/gpui/src/elements/div.rs` 830〜836 行目）。XylemUI は、部品が返した要素にアプリが続けて呼ぶ形なので、置き換えると、部品の行が黙って効かなくなる（PR #815 のレビュー）。
- **`new Keymap()` は、どのスレッドでも作れる（同じ決定）。** 既定の行を足す間は、UI スレッドの検査を通さない。作っている途中のキーマップは、まだどの木にも渡っていない。作った後の `Bind`・`Remove` は UI スレッドだけである。
- **既定の行が 1 つも登録されていないアプリは、起動で止める（同じ決定）。** `XylemApp.Run` と `HeadlessApp.StartAsync` は、`Keymap.RegisterDefaults` が 1 度も呼ばれていなければ、`InvalidOperationException` を投げる。文に、Generator を参照するか `Keymap.RegisterDefaults` を呼ぶ、と書く。黙って動くと、Tab も Esc も部品のキーも効かないアプリが、気づかれずに出荷される。Flutter は既定の `Shortcuts` を `WidgetsApp` が組み込むので、この問題が無い。GPUI は、キーマップが無くても何も知らせない。Core だけが自分の行を組み込む形は、部品の行だけが抜けて、欄の矢印がページをスクロールする半端な状態になるので、採らない。既定の行を使わないアプリは、何も足さないメソッドを登録する。
- **表から変えた所（行 KM2b）:**
  - `select::Open` を 2 つに分けた。Alt+上下と F4 は、箱でも一覧でも開閉する（`select::Toggle`）。Enter と Space は、閉じた箱を開くだけである（`select::Open`）。一覧の中の Enter と Space は `menu::Confirm` で、フォーカスした行が無くて受けられなかったとき、次の行の `select::Open` が一覧を閉じてはならない。
  - 一覧の Tab と Shift+Tab は、値を変えずに一覧を閉じ、箱からフォーカスを先へ進める（今の動き）。名前を `select::CloseAndFocusNext`・`CloseAndFocusPrevious` にした。表の `select::ConfirmAndClose` は、動きと合っていなかった。
  - メニューバーの上の矢印は、最後の項目にフォーカスしてメニューを開く（今の動き）。`menubar::Open` に引数 `Last` を足し、`up` の行は `Last = true` で頼む。
  - アプリケーションキー（`menu`）は、行にしない。Windows は、このキーの Up でコンテキストメニューを出す（`WM_CONTEXTMENU`）。キーマップの行は Down のキーなので、行にすると、開く時点が Down に変わる。Up は、部品のキーのハンドラが受けて、同じメニューを開く。Shift+F10 は Down なので、`Window` の行 `shift-f10` → `menu::OpenContextMenu` にした。
  - 選択の領域（`SelectionArea`）の Ctrl+A と Ctrl+C・Ctrl+Insert も、文脈 `SelectionArea` の行にした。動作は、欄と同じ `text::SelectAll` と `text::Copy` を使う。表には無かったが、部品がキーのハンドラで受けるキーを残さないためである。
  - メニューとメニューバーのアクセスキー（文字）と、メニューバーの Esc は、キーのハンドラのままである。文字は行にできず、Esc は、ポップアップが無ければ `popup::Dismiss` が受けられずにバーのハンドラへ進む。
- **既定の行の表は OS ごと。** 下は Windows の表である。

| 文脈 | キー | 動作 |
| --- | --- | --- |
| `Window` | `tab` / `shift-tab` | `focus::Next` / `focus::Previous` |
| `Window` | `escape` | `popup::Dismiss`（前面のポップアップを閉じる。開いていなければ受けない） |
| `Window` | `up` / `down` / `left` / `right` | `scroll::LineUp` / `LineDown` / `LineLeft` / `LineRight` |
| `Window` | `pageup` / `pagedown` | `scroll::PageUp` / `scroll::PageDown` |
| `Window` | `home` / `end` | `scroll::ToStart` / `scroll::ToEnd` |
| `TextField` | `left` / `right`（`shift-` で選択、`ctrl-` で単語） | `text::MoveLeft` / `MoveRight`、`SelectLeft` / `SelectRight`、`MoveWordLeft` / `MoveWordRight`、`SelectWordLeft` / `SelectWordRight` |
| `TextField` | `home` / `end`（`shift-` で選択、`ctrl-` で文書の端） | `text::MoveToLineStart` / `MoveToLineEnd`、`MoveToStart` / `MoveToEnd` と、それぞれの `Select…` |
| `TextField && multiline` | `up` / `down` / `pageup` / `pagedown`（`shift-` で選択） | `text::MoveUp` / `MoveDown` / `MovePageUp` / `MovePageDown` と、それぞれの `Select…` |
| `TextField` | `backspace` / `delete`（`ctrl-` で単語） | `text::DeleteBackward` / `DeleteForward`、`DeleteWordBackward` / `DeleteWordForward` |
| `TextField` | `ctrl-x`・`shift-delete` / `ctrl-c`・`ctrl-insert` / `ctrl-v`・`shift-insert` | `text::Cut` / `text::Copy` / `text::Paste` |
| `TextField` | `ctrl-a` / `ctrl-z` / `ctrl-y`・`ctrl-shift-z` | `text::SelectAll` / `text::Undo` / `text::Redo` |
| `TextField && multiline` | `enter` / `shift-enter` | `text::InsertNewline` |
| `TextField && !multiline` | `enter` | `text::Submit`（`OnSubmit` が無ければ受けない） |
| `Menu` | `up` / `down` / `home` / `end` | `menu::SelectPrevious` / `SelectNext` / `SelectFirst` / `SelectLast` |
| `Menu` | `enter`・`space` / `right` / `left` | `menu::Confirm` / `menu::OpenSubmenu` / `menu::CloseSubmenu` |
| `Window` | `shift-f10` | `menu::OpenContextMenu`（アプリケーションキーは、Up でキーのハンドラが開く） |
| `Select` | `alt-up`・`alt-down`・`f4` / `enter`・`space` | `select::Toggle`（一覧の中でも効く） / `select::Open` |
| `Select` | `up` / `down` | `select::Previous` / `select::Next`（閉じたまま値を変える） |
| `SelectList` | `up` / `down` / `home` / `end` / `pageup` / `pagedown` / `enter`・`space` / `tab`・`shift-tab` | `menu::SelectPrevious` / `SelectNext` / `SelectFirst` / `SelectLast` / `select::PageUp` / `select::PageDown` / `menu::Confirm` / `select::CloseAndFocusNext`・`CloseAndFocusPrevious` |
| `MenuBar` | `left` / `right` / `down`・`enter`・`space` / `up` | `menubar::Previous` / `menubar::Next` / `menubar::Open` / `menubar::Open`（`Last = true`） |
| `SelectionArea` | `ctrl-a` / `ctrl-c`・`ctrl-insert` | `text::SelectAll` / `text::Copy` |

- 表のキーと動きは、今のコードのもの（§4.9 の欄のキーの表、§13.1 の Menu・Select・MenuBar のキー、上のスクロールのキー）と同じで、変えない。zed と同じ意味のメニューの動作は、同じ綴りにした（`menu::SelectNext`・`SelectPrevious`・`SelectFirst`・`SelectLast`・`Confirm`、`assets/keymaps/default-windows.json` 5〜21 行目）。
- Alt 単独と F10（メニューバーを選ぶ）、Alt+文字（アクセスキー）は、キーマップの後の既定のまま残す（上の「Alt とメニューのキー」）。Alt 単独は、押下と解放の組で決まるので、動作にしない。
- 変換していない欄で Esc を「入力を取り消す」に使う部品（検索の欄、その場で編集するラベル。部品の組 B9）は、欄の文脈の行で `escape` を自分の動作に割り当てる。`popup::Dismiss` は `Window` の行なので、欄の行が勝つ。
- **アクセスキーを隠す割り当て:** `alt-f` のような、ウィンドウのアクセスキーと重なる行を足したら、黙って行が勝つ。GPUI も Avalonia も、知らせる仕組みを持たない。

**メニューの項目が動作を指す形（同じ Grill）:** メニューとメニューバーの項目（§13.1）は、動作を指せる。

- キーの表示は、キーマップから引く（`element.KeyBindingFor<T>()`）。行が増減すると、表示が変わる。
- 有効か無効かは、今のフォーカスからその動作のハンドラが見つかるか（`CanDispatch`）で決める。capture のハンドラも数える（GPUI の `is_action_available` と同じ、`crates/gpui/src/key_dispatch.rs` 382〜394 行目）。メニューの中身は開くたびに作るので、読むのはメニューが開いている間だけである。
- 選ぶと、その動作を配る（`Dispatch`）。メニューを開く前にフォーカスがあったノードから配る（メニューは閉じるときにフォーカスを戻す、§13.1）。

**細部（KM2c の Grill でオーナーが決定、Issue #818）:**

```csharp
// XylemUI.Primitives
public static Element MenuItem(IAction action, Func<Computed<KeyBinding?>, Element> content);

// XylemUI（Core）。from は、経路の始まりのノード
public static KeyBinding? KeyBindingFor(this Element element, IAction action, Element? from = null);
public static bool CanDispatch(this Element element, IAction action, Element? from = null);
public static bool Dispatch(this Element element, IAction action, Element? from);
```

- **文脈のノード:** メニューが開いている間、フォーカスはメニューの項目にある。項目は、一番外のメニューが開く前にフォーカスがあったノード（文脈のノード）から、キーの表示、有効・無効、動作を配る先を読む。メニューバーから開いたメニューでは、バーを選ぶ前にフォーカスがあったノードである。
  - zed は、メニューを作る時に今のフォーカスを渡し（`crates/title_bar/src/application_menu.rs` 132〜133 行目）、キーをそのフォーカスで引き（`crates/ui/src/components/context_menu.rs` 1798〜1803 行目の `for_action_in`）、選ぶとそこへフォーカスを戻してから配る（同 717〜720 行目）。GPUI は、ノードを指定する `is_action_available_in` を持つ（`crates/gpui/src/window.rs` 3354〜3359 行目）。
  - コンテキストメニューで、フォーカスがメニューを付けたノードの中に無い時は、メニューを付けたノードを文脈にする。右クリックしたノードの「コピー」は、そのノードのコピーだからである。これは要件から決めた。比べた 3 つの行では確かめていない。
  - 文脈のノードが無い（フォーカスがどこにも無かった）か、メニューが開いている間に消えた時は、フォーカスが無い時に経路が始まるノード（ウィンドウのルート関数が返したノード）から読み、選ぶとそこから配る。今フォーカスがあるノードからは配らない。消えた欄への「切り取り」が、別の欄に届かないようにするためである。Core の `from` も同じで、渡したノードが消えていれば、そこから読み、そこから配る（PR #819 のレビュー）。
  - Core の `KeyBindingFor`・`CanDispatch`・`Dispatch` に、経路の始まりのノードを渡す形（`from`）を足す。コマンドパレットも、開く前のフォーカスから読むのに使う。
- **API:** `MenuItem(action, content)` を足す。`content` は、キーの行を読める値を受け取り、項目の中身を返す。行が増減すると、表示が変わる。有効・無効は部品が付け、選ぶと部品が、メニューを閉じてから動作を配る。
  - 動作を持たない項目のために、`MenuItem(content, onSelect, enabled)` は残す。
  - メニューバーの一番上の項目（`MenuBarItem`）は、メニューを開く項目のままにする。上の「メニューバーの項目」は、バーのメニューの中の項目である。
  - チェックの付く項目（zed の `action_checked`、`context_menu.rs` 692〜699 行目）は、部品の組の行で扱う。
- **引数を持つ動作のキー:** キーの行は、動作の型が同じで、引数も等しいものだけを採る。`menubar::Open`（`Last = true`）を指す項目に、`Last = false` の行のキーを出さないためである。GPUI は値で比べる（`crates/gpui/src/keymap.rs` 108 行目の `partial_eq`。その実装をマクロが型の等しさから作る所は、読んでいない）。
  - 比べるコードは、Source Generator が生成する。名前を付けた動作（`[Action]`）の引数、つまり外から書き込める公開のプロパティを、型ごとの既定の比べ方（`EqualityComparer<T>.Default`）で全部比べる。名前を付けた動作は引数なしで作るので、引数はこのプロパティでしか渡せない。読むだけのプロパティと、外から書けないプロパティは比べない。名前から入れられない型のプロパティ（上の 5 種類のほか）も、比べる。名前から引数を入れるコード（上の「引数のある動作を名前から作る口」）と同じ所に出し、`ActionRegistry` に登録する。動作を書く人は、何も実装しない。
  - 引数の無い動作は、型だけで比べる。名前を付けていない動作も、型だけで比べる。
  - 型で読む `KeyBindingFor<T>()` は、今のまま型だけで比べる。
  - 最初は「動作が `IEquatable<IAction>` を実装していれば、値も比べる」と決めた（KM2c の Grill の Q3）。record が自動で実装するのは `IEquatable<自分の型>` なので、引数のある動作を record で書いた人は、値で比べられると思っても、型だけで比べられる（PR #819 のレビュー）。`Equals(object)` を使う形は採らない。クラスが上書きしていなければ参照の比較になり、引数の無い動作どうしが等しくならない。上書きしているかを実行時に調べるにはリフレクションが要る（§0.1）。オーナーが、生成する形に決め直した。
- **Core の動作:** `CanDispatch` は、木が受ける動作（`CoreAction`）に、いつも真を返していた（行 KM2a）。`CoreAction` が「今、実行すると何かが起きるか」を答え、`CanDispatch(IAction)` がそれを聞く（PR #815 のレビュー）。
  - `focus::Next`・`focus::Previous`: 一番上のフォーカスの範囲（§7.2）に、移れるノードがある。フォーカスの位置では変わらない（フォーカスを取れるノードが 1 つなら、そこへ戻る）。
  - `popup::Dismiss`: 閉じるポップアップがある。
  - `scroll::…`: 経路に、その向きへ動かせるスクロールがある。
  - 型で読む `CanDispatch<T>()` は、値が無いので、`CoreAction` には今のまま真を返す。
- **部品の動作:** 部品は、動作の基底の型にハンドラを 1 つ付ける（行 KM2b の `OnActionsOf<T>`）。そのままでは、選択が空のコピーも、履歴が空の取り消しも、読み取り専用の欄の貼り付けも「実行できる」になる（PR #817 のレビュー）。`OnActionsOf<T>` に、動作を今受けられるかを答える関数を渡せるようにし、`CanDispatch(IAction)` がそれを聞く。
  - 欄: 切り取り・コピー・貼り付け・すべて選ぶは、§4.9「右クリックのメニュー」の「使える条件」。取り消しとやり直しは、履歴がある。ほかの動作は、ハンドラが受ける条件（読み取り専用の欄の編集は受けない、など）と同じ。
  - 選択の領域: コピーは選択が空でない。すべて選ぶは、加わる葉に文字がある。
  - Avalonia は `CanCut`・`CanCopy`・`CanPaste`・`CanUndo`・`CanRedo` を持つ（`Avalonia.Controls/TextBox.cs` 261〜305 行目）。Flutter は `cutEnabled`・`copyEnabled`・`pasteEnabled` を持つ（`widgets/editable_text.dart` 2649〜2670 行目）。GPUI は、型のハンドラがあるかだけを見て（`crates/gpui/src/key_dispatch.rs` 382〜394 行目）、zed のアプリのメニューは無効を項目ごとに渡す（`application_menu.rs` 140〜146 行目）。
  - 答える関数は、読む側の計算の中で走る。選択が変わると、ツールバーのボタンのような、開いたままの読み手も変わる。
  - 型で読む `CanDispatch<T>()` は、値が無いので、ハンドラがあれば真を返す。状態を見るのは、値で読む口だけである。型で読む口を「引数なしで作って値で読む」形には寄せない。名前を付けていない動作と、引数なしでは作れない動作があるからである。違いは XML コメントに書く（PR #819 のレビュー）。
- **`MenuCommand` を消す:** 欄と選択の領域の `ContextMenu` は、`Func<Element>` にする（§4.9「右クリックのメニュー」、§4.10）。アプリは `MenuItem(new TextActions.Cut(), …)` と書く。公開の API を変える。
- **読み直しの知らせ（行 KM2c の実装で決めた、Issue #820。行 KM3 の Grill で「それ以外」を分け直した、Issue #829）:** 「実行できるか」とキーを読んだ計算は、答えを変えうる変化の後に読み直す。変化の知らせは 4 つに分ける。
  - **フォーカス:** フォーカスの移動と、ウィンドウの活性。フォーカスから読む計算だけが読む。
  - **ポップアップ:** ポップアップが開いた時と、閉じ始めた時。`popup::Dismiss` と、フォーカスの移動（一番上の範囲が替わる）だけが読む。
  - **経路:** 読み手の経路（読み始めのノードから、キーの親をたどって根まで）の上のノードに起きた変化。ハンドラ、文脈、無効、そのノードを付けた時と外した時、スクロールの箱が状態を初めて持った時。フォーカスが無い時の始まりのノードが替わった時も、ここで知らせる。どの計算も読む。
    - 読み手は、読むたびに、経路の上のノードに「読まれている」の印を付ける。変化の側は、印のあるノードで起きた時だけ知らせる。読み手がいなくなっても、印は消さない。読み手がいなくなったノードの変化も知らせることになるが、余分に読み直すだけで、答えは誤らない。印を下ろすのは、ノードの枠を解放する時だけである。ノードの表は枠を使い回すので、下ろさないと、新しいノードが前のノードの印を引き継ぎ、長く動かすうちに印が木の全体に広がる（PR #831 のレビュー）。
    - 印の無いノードを付けても外しても、すでにある経路は変わらない。経路は親をたどるだけなので、変わるのは、付け外しするノードそのものを通る経路だけである。新しく作ったノードは、まだ誰にも読まれていない。
  - **木の形:** フォーカスを取れるノードの増減。フォーカスを取れるか、無効、隠したか、ノードを付けた時と外した時。フォーカスの移動（`focus::Next`・`focus::Previous`）が実行できるかを読む計算だけが読む。この答えは、経路ではなく木の全体で決まるためである。
  - 1 つにまとめた形は採らない。メニューの項目は、決まった文脈のノードから読むので、メニューの中でフォーカスが動いても答えは変わらない。まとめた形では、フォーカスが動くたびに 10 個の項目がキーを引き直し、フォーカスを動かすフレームが 880 バイトを割り当てた（JIT で 113 → 242 µs。`docs/benchmarks/km2c-menu-actions.md`）。分けた後は 0 バイトである。
  - **「経路」を、木のどこの変化でも知らせる形は採らない（行 KM3）。** 行 KM2c はそうしていた。仮想化した一覧は、行が 1 つ入れ替わるたびに、箱の子を全部外して全部付け直す（`VirtualBlock.Relink`）。開いたままの読み手（ツールバーのボタンが `CanDispatch(action)` と `KeyBindingFor(action)` を読む形）が 20 個あるウィンドウで、1 万行の一覧を 1 行ぶんスクロールすると、1 フレームに読み手 1 個あたり 78 回、合わせて 1,560 回ずつ読み直した。フレームは 9.3 µs から 1,161 µs になり、137.9 KB を割り当てた（NativeAOT、`docs/benchmarks/km3-keymap-readers.md`）。スクロールは定常状態のフレームである（§11.3）。
  - **付け外しの知らせは、木のつなぎが揃った後に出す。** ノードを付ける、外す、子を全部外す、のどれも、親・子・兄弟のつなぎを全部書き終えてから知らせる。途中で知らせると、Effect が読んでいる計算がその場で読み直し、つなぎかけの木をたどる（フォーカスを取れる行を持つ仮想化した一覧を片付ける時に、`focus::Next` の読み手が古いハンドルを踏んだ。行 KM3 の実装）。経路の知らせと木の形の知らせは、1 つのバッチで出す。
  - **1 回の入れ替えの知らせは、1 つにまとめる。** 仮想化した一覧と `For` が行を付け外しする間は、知らせをためて、終わりに 1 回だけ読み直させる。仮想化した一覧は、入れ替えをバッチで包む。`For` の入れ替えは Effect の中で走るので、もともと 1 回になる。フォーカスが一覧の行の中にあって、経路の上のノードが付け外しされる時も、読み直しは 1 回になる。
  - **キーを引く読みは、割り当てない。** 文脈を集める配列を、読むたびに作らない（行 KM2c は 1 回 88 バイトだった）。
  - **最初のキーで行を引く索引は、入れない（行 KM3 の Grill）。** キー 1 回の時間は行の数にほぼ比例し、深さ 1 で、87 行（今の既定）の 0.21〜0.38 µs が、800 行で 1.6〜2.9 µs になる（深さ 50 で 3.5〜5.4 µs）。キーは 1 秒に多くて数十回で、フレームの予算にも入力の遅延にも現れない。GPUI も、キーの照合では全部の割り当てを端から見る（zed v1.25.3 の `crates/gpui/src/keymap.rs` 165〜174 行目。動作から引く時だけ索引を使う、20 行目）。
  - メニューが開く時、項目は「実行できるか」を 2 回読む（作った時と、パネルにハンドラと文脈が付いた後）。キーは、配置の時に 1 回引く。
  - スクロールの動作は、箱が状態（`ScrollState`）を持てば、位置と範囲のシグナルを読む。状態の無い箱は、最初にスクロールした時に状態を持ち、その時に「経路」を知らせる。
  - 欄の選択と履歴は、変わると読み直させる。読み取り専用・伏せ字・複数行は、欄を作る時に決まる。欄の貼り付けは、聞かれた時にクリップボードを読む。OS のクリップボードの変化は知らせない。メニューは開くたびに作るので、開いた時の値になる。ツールバーの「貼り付け」のような開いたままの読み手は、ほかの知らせで読み直すまで、古い答えを持つ（PR #819 のレビュー）。
- **文脈のノードの持ち方（PR #821 のレビュー、行 RC1 で Reactive Context に載せ替えた）:** メニューは、文脈のノードを Reactive Context（§2.13）の値として、パネルを包んで置く。項目は、作る時にその値を引く。メニューが開いている間に、パネルの中の `Show` や `For` が作った項目も、パネルの Scope の下で作られるので、同じ値を引く。サブメニューは、外のメニューのパネルの中で作られるので、外のメニューと同じ文脈のノードを引き、自分のパネルにも同じ値を置く。
  - スレッドの値だけの形は採らない。開いた後に作られた項目が、今のフォーカス（メニューの項目自身）から読み、使えない状態になる。
  - 載せ替える前は、開いた後の項目のために、ポップアップの根ごとの表を持ち、項目は木に付いた時の知らせで読み直していた（項目は、木に付く前の自分のノードから根まで印を付けた）。載せ替えた後は、項目は作る時に値を引けるので、表も、木に付く前の印も無い。

**受け入れ:** それぞれの PR で、キーの配送の時間を、載せ直す前と同じ回の中で比べる（`input` の `us_per_key_depth_*`・`us_per_tab_*`・`us_per_scroll_key_*`、`keymap`）。既定の行が入った状態での、合わないキーの時間を測る（行 KM1b は 200 行で約 0.62 µs）。KM2b で、IME の変換中に Esc と Enter が変換を壊さないことをテストにする。アプリの起動の時間を、既定の行と動作の表を足す前と比べる。

### 7.1 フォーカス順序

**フォーカスナビゲーションのデフォルトはUIツリー順（§2.5のアリーナにおける`FirstChild`/`NextSibling`の並び）とし、BiDiはこの順序決定に関与しない。** BiDi論理順はテキストノード内部でのみ意味を持つ。明示的なタブインデックス（`TabIndex`スタイルプロパティ）による上書きを許可するハイブリッド方式とする。視覚的な配置とツリー順が乖離するレイアウト（CSSの`order`相当の視覚並び替えを使った場合等）でのみ、明示的な上書きが必要になる。

**K1 の決め方（K1 の Grill、Issue #351）:** Tab で止まるのは、§7「キーの入力とフォーカス」のフォーカスできるノードである。その並びは、`TabIndex`（`.TabIndex(int)`、既定 0）の小さい順、同じ値どうしは木の前順（`FirstChild` / `NextSibling`）である。Tab は今のノードより後ろで最初のノード、Shift+Tab は前で最後のノードへ動かし、どちらも端で反対の端へ戻る。フォーカスが無ければ、Tab は先頭、Shift+Tab は末尾から始める。`Hidden` の部分木と Disabled の部分木は、中へ入らずに飛ばす。

- GPUI と同じく、`TabIndex` の値の組と木の順で並べる（`tab_stop.rs` 39〜59・78〜101 行目、既定 0 は `gpui/src/window.rs` 538〜560 行目、端で戻るのは `tab_stop.rs` 112〜132 行目）。Avalonia も、同じ `TabIndex` の中は木の順で、無ければ次に大きい `TabIndex` へ進み、TopLevel の `Cycle` で端に戻る（`Navigation/TabNavigation.cs` 422〜475 行目、`TopLevel.cs` 159 行目）。Avalonia の既定は `int.MaxValue` で、値を付けたノードが付けないノードより先になる（`KeyboardNavigation.cs` 11〜15 行目）。XylemUI は GPUI の 0 にし、先にしたいノードには負の値を付ける
- Flutter の既定は位置から読む順（`ReadingOrderTraversalPolicy`、`focus_traversal.dart` 2049 行目）で、採らない（上の「UIツリー順」）
- 求め方は、木を §2.6 の走査器で 1 回たどり、(TabIndex, 前順の番号) が今のノードの組より大きいものの最小（Shift+Tab は小さいものの最大）を覚えるだけにする。並べた一覧を作らず、割り当てない。費用は木のノードの数に比例し、10,101 ノードでの 1 回を `input` で測る（Tab は 1 回のキーで 1 回）
- 仮想化のコンテナの境界（§3.4.2 の `IVirtualizedFocusHost`）は、仮想化を入れる行 P02e で、この走査に足す。走査が仮想化した箱を出ようとして、作った範囲の先にまだ項目があるときは、箱に次の行を作らせてから走査を続ける（§3.4「P02e で入れる形」の「キーボードでの移動」）

### 7.2 FocusManager

モーダルのフォーカストラップ・Tab順序・IME/メニュー/ダイアログを扱うため、独立した`FocusManager`を導入する。

**FocusScopeの木構造:** Dialog・Menu・Popup・ComboBox・埋め込みコントロールのようにフォーカススコープは多重にネストする。単一の`FocusScope : NodeHandle?`ではなく、スコープを重ねて持つ。P02d では、ポップアップは開いた順に重なり、閉じる順もその逆の範囲に収まる（親を閉じると子も閉じる、§7.3「入れ子」）ので、親の参照を持つ木ではなく、開いた順の積み重ね（`List<FocusScope>`）にした。ウィンドウ自身のスコープは積み重ねに入れず、最後にフォーカスしたノードだけを持つ。

```csharp
internal struct FocusScope
{
    public NodeHandle Owner;               // このスコープを持つノード（P02d ではポップアップの根）
    public NodeHandle FocusedChild;        // このスコープ内で現在フォーカスされているノード（なければ default）
    public NodeHandle RestoreTo;           // P02d。積んだときにフォーカスしていたノード（閉じたら戻す先）
    public bool IsModal;                   // trueの場合、このスコープの外へフォーカスが移らない。ポインタは根が遮る（下の「P02d で入れる形」）
}

internal sealed class FocusManager
{
    private readonly List<FocusScope> _scopes = [];              // P02d。開いた順に積む。最後が最も内側（Tab が回る）スコープ
    private NodeHandle _rootFocused;                             // ウィンドウのスコープが最後にフォーカスしたノード
}
```

**K1 で入れる範囲（K1 の Grill、Issue #351）:** K1 の `FocusManager` は、ウィンドウ（木）ごとに 1 つで、根のスコープ 1 つだけを持つ（フォーカスしたノード、ウィンドウがアクティブか、最後の入力がキーボードか。§7「キーの入力とフォーカス」）。下のスコープを積むことと `IsModal` のフォーカストラップは、それを使うダイアログとポップアップを入れる行 P02d で入れる。K1 には確かめる相手が無いためである。

Dialog/Menu/Popupが開くと新しい`FocusScope`を積み、閉じるとその下のスコープへ戻す。`IsModal`なスコープが積まれている間は、そのスコープ外へのフォーカス移動を断り、外のノードへのポインタを遮る（フォーカストラップの実装。キーの経路は遮らない。下の「P02d で入れる形」）。`Tab`/`Shift+Tab`によるフォーカス移動は現在の`FocusScope`内でのみ§7.1のツリー順（明示的上書き込み）に従い、スコープの境界を越えない。仮想化リスト内では §3.4.2 の `IVirtualizedFocusHost` を先に適用する。矢印キーによるナビゲーション（メニュー・リスト内移動等）はコンポーネント側が独自に処理する。IME（§4.7 の文字の入力の相手、`ITextInputClient`）は、フォーカスしたノードがテキスト入力可能な場合にのみ有効化される。

**P02d で入れる形（P02d の Grill の Q6、Issue #547）:** スコープは、ポップアップ（§7.3）を開くたびに 1 つ積む。ただし、一時のポップアップ（Tooltip、§7.3 の `PopupOptions.IsTransient`）は積まない。積むと、Tooltip が出ている間、Tab が空のスコープで回る（行 P02d2）。ドラッグの像（§7.3 の `PopupOptions.IsDragImage`）も積まない。像はフォーカスを取らない（行 DD1）。持ち主はポップアップの根のノードで、親は開いた側のノードが入っているスコープである。比べた 3 つは次のとおり。
- Flutter は、ルートごとに `FocusScopeNode` を持ち（`widgets/routes.dart` 1095・1201 行目）、閉じたら、スコープが覚えたフォーカスの履歴をさかのぼって戻す（`widgets/focus_manager.dart` 1503〜1523 行目）
- GPUI は、開く前にフォーカスしていた要素を覚えて戻す（`ui/src/components/popover_menu.rs` 281〜293 行目、`workspace/src/modal_layer.rs` 160・254〜258 行目）
- Avalonia は、ウィンドウ内のポップアップの Tab を `Cycle` にする（`Avalonia.Controls/Primitives/OverlayPopupHost.cs` 32〜33 行目）

XylemUI の規則:
- **Tab:** 一番上のスコープの中だけで、§7.1 の順に回る。端では、そのスコープの反対の端へ戻る。モーダルでもメニューでも同じである
- **戻す先:** 積んだときにフォーカスしていたノードを `RestoreTo` に覚える。閉じたら、そのノードがまだフォーカスできれば戻す（GPUI の形）。できなければ、1 つ下のスコープ（その前に開いたポップアップか、ウィンドウ）が最後にフォーカスしたノードに戻す（Flutter の履歴の形を予備にする）。どちらもできなければ、フォーカスを外す。外を押して閉じたときは、先に戻してから、その押下を配る（§7.3「閉じ方」）。押下が当たったノードは、§7「押したときのフォーカス」のとおりフォーカスを取る
- **`IsModal`:** モーダルのスコープが積まれている間は、その外のノードへのフォーカスの移動（`Focus()`、押下、Tab）を断る。外のノードの `Focus()` は false を返す。ポインタは、モーダルの根が窓全体のヒット領域を書いて遮る（§7.3「閉じ方」）
- **キーの経路:** キーは、スコープの境界でも止めない（§7.3「イベントの経路」）
- **閉じる動き:** 閉じる動きの間（§7.3「動き」）は、スコープの中のノードがフォーカスできない。スコープは、閉じ始めたときに外す

### 7.3 ポップアップ（メニュー・フライアウト・ツールチップ・ドロップダウン）

主なフレームワークの方式は2つに分かれる。描画エンジンを自前で持つ Flutter（`Overlay`）と GPUI は、ウィンドウ内に重ねて描く方式で、ウィンドウの外へははみ出せない。デスクトップで成熟した WPF・Avalonia・WinUI 3・Qt は、最終的に別の OS ウィンドウとして出す方式に行き着いている。Avalonia は出す先を抽象化し、デスクトップでは別ウィンドウを既定、`OverlayPopups` 指定やモバイル/ブラウザではウィンドウ内オーバーレイを使う。

**採用: Avalonia と同じ構造にする。** ポップアップを出す先を `IPopupHost` で抽象化し、2つの実装を持つ。

| 実装                | 内容                                                                                     | 時期                                          |
| ------------------- | ---------------------------------------------------------------------------------------- | --------------------------------------------- |
| `OverlayPopupHost`  | メインウィンドウと同じスワップチェーンに重ねて描く。ウィンドウ外へははみ出せない         | v0.2 / G1                                     |
| `WindowedPopupHost` | 枠なしの別 OS ウィンドウ（Windows ではアクティブにならないポップアップウィンドウ）に描く | v1.0 までに 3 つの OS。デスクトップの既定にする |

ポップアップごとに出す先を指定できる（Avalonia の `OverlayPopups` 相当）。別ウィンドウを作れない環境では自動的にオーバーレイへフォールバックする（§11.2）。

**3 つの OS とも v1.0 で別ウィンドウ（D3 の Grill、Issue #441）:** Windows で別ウィンドウを既定にした理由（メニューがウィンドウの端で切れる）は、どの OS にも当てはまる。Avalonia は 4 つのバックエンドすべてで別ウィンドウのポップアップを持つ（Win32 の `WindowImpl.cs` 654 行目、X11 の `X11Window.cs` 1431〜1432 行目、macOS の `native/.../OSX/PopupImpl.mm`、Wayland の `src/Avalonia.Wayland/PopupImpl.cs`）。Flutter 3.47.8 も、実験として 3 つのデスクトップに同時に入れた（`widgets/_window.dart` 779・921 行目）。GPUI は Wayland だけで、ほかは「まだ入れていない」として窓の中に描く（`crates/gpui_windows/src/window.rs` 443〜446 行目）。macOS は行 P06、Linux（Wayland の xdg_popup、X11）は行 P04 と P05 で、それぞれの OS の窓の扱いと一緒に入れる。行 P10 で既定にする。

**P02d の決め方（P02d の Grill、Issue #547）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。以下、Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/` から、GPUI と zed は `crates/` から書く。#365 で手間だけを理由にしていた 2 つの判断（独立した描画ルートにすること、v0.2 で別ウィンドウを必須にしないこと）は、下の Q1 と Q2 の理由に置き換えた。

**ポップアップは独立した描画ルートである（Q1）。** どちらに出す場合でも、ポップアップは自分のレイアウトの根・`DisplayList`（ヒット領域を含む、§5.0）・`FocusScope`（§7.2）を持つ。Reactive graph・`ScopeArena`・木のアリーナは主の木と共有し、ポップアップの内容は開いた側の Scope の子が持つ。理由は次の 2 つである。
- 比べた 3 つとも、ポップアップのレイアウトを開いた側から切り離している。Flutter は `Overlay` の子に窓の大きさを tight な制約で渡す（`widgets/overlay.dart` 1466〜1484 行目）。GPUI の右クリックのメニューは `prepaint_as_root`（`layout_as_root` の後に prepaint）で、ツールチップは `layout_as_root` で、自分を根にして測る（`editor/src/element/mouse.rs` 346 行目、`gpui/src/window.rs` 3814 行目）
- v1.0 で 3 つの OS の既定にする別ウィンドウ（上の D3）を出荷している Avalonia は、別ウィンドウの `PopupRoot` を、レイアウト・描画・入力・フォーカスを自分で持つ TopLevel にしている（`Avalonia.Controls/PresentationSource/PresentationSource.cs` 22〜45 行目）

ウィンドウ内に重ねる実装では、3 つとも主の木の中に置く。Flutter は `_RenderTheater` の子（`widgets/overlay.dart` 1194 行目）、GPUI は同じフレームの最後に描く `deferred`（`gpui/src/elements/deferred.rs` 15〜16・65 行目）、Avalonia は窓の木の `PopupOverlayLayer`（`Avalonia.Controls/Primitives/VisualLayerManager.cs` 57〜65 行目）である。XylemUI は、ウィンドウ内でも別ウィンドウと同じ境界を持つ。

- **v0.2 の形:** ポップアップの根は、同じ `UiTree` の中で親を持たない 2 つ目以降の根（`Box`）である。`WindowFrames` は根の並びを持ち、レイアウトは主の根の後に、開いた順に根ごとに走らせる。根には窓のクライアント領域の大きさを tight な制約で渡し（Flutter と同じ）、内容は根の中で「置き場所」の位置に置く。内容は、窓の大きさを上限にした制約で測る
- **別ウィンドウは P10（Q2）:** v0.2 はウィンドウ内に重ねる方式（`OverlayPopupHost`）だけにし、ダイアログもウィンドウ内のモーダルにする。別ウィンドウ（`WindowedPopupHost`）は行 P10 で入れる。理由は次の 2 つである
  - 安定版の Flutter と GPUI は、メニューもダイアログもウィンドウ内で出荷している。Flutter の別ウィンドウは `windowing` のフラグの裏の実験で（`foundation/_features.dart` 23 行目）、`menu_anchor.dart`・`tooltip.dart`・`dialog.dart` のどれも使わない。GPUI の `AnchoredPopup`（`gpui/src/platform.rs` 2714〜2720 行目）は、gpui の外のどこからも作られていない
  - 別ウィンドウには、グリフアトラスを 2 つのレンダラで共有するかという行 P10 の未決事項が要る。この事項は、窓が 2 つあればどれにも起きるので、行 MW1 が引き取り、測ってから決める（§6.0.1「デバイス、アトラス、資源」）。別ウィンドウのポップアップの節は持ち主の窓の a11y の木に入れる（§6.0.1「ポップアップの窓の a11y」）
- **表示リスト（Q15）:** 根ごとに `DisplayList` を持ち、作り直すのは、自分の部分木のノードに描画の印かレイアウトがあった根のリストだけである。主のリストを作り直すフレームでは、置き場所を求め直したポップアップのリストもすべて作り直す。ポップアップのリストだけを作り直すフレームでは、グリフアトラスのフレームを進めない（`GlyphAtlas.BeginFrame` を呼ばない、§5.0「フレームの中身」の手順 4）。進めると、作り直さなかった主のリストのグリフの場所が、使われていないものとして追い出されうるためである。進めないので、アトラスが上限にあると、場所はどれも今のフレームで使われたままで、ポップアップの新しいグリフは断られる。そのフレームで断られたグリフがあれば、次のフレームで主のリストも作り直す。そのフレームはアトラスのフレームを進めるので、ポップアップが前に描いていたグリフの場所を追い出せ、断られたグリフは 1 フレーム遅れて描かれる（PR #552 のレビュー）。描画先は、主のリストの上に、ポップアップのリストを開いた順（後に開いたものほど手前）に重ね、1 回 Present する。`IRenderTarget.Draw` はリストの並びを受け取り、消す色で消すのは最初のリストの前だけである（§5.0）
  - 比べた 3 つは、ウィンドウ内のポップアップを窓と同じ 1 つの場面に描く。XylemUI はフレームごとに表示リストを全部作り直す（§5.0.1）ので、1 つのリストにすると、メニューの中でホバーが動いただけでも主の木のリストを作り直す。Avalonia は変わったビジュアルだけを描き直すので、主の木を描き直さない
- **ヒットテスト:** 手前のポップアップのリストから順に試し、どこにも当たらなければ主のリストを試す。GPUI もヒットボックスを後ろから試し、`deferred` のものは後に入る（`gpui/src/window.rs` 1168 行目）。Flutter も最後の entry から試す（`widgets/overlay.dart` 1444〜1461 行目）。ポップアップの根はハンドラを持たないのでヒット領域を書かず、内容の外を押すと後ろに当たる（モーダルを除く、下の「閉じ方」）。内容を入れる箱（根と内容の間のノード）は、`Fill` のときを除いて自分の矩形で押下を受ける（`BlocksPointer`）。メニューの余白のようにハンドラの無い所を押しても、ポップアップの外にならず閉じない。GPUI のメニューも、内容を `occlude` で包む（`ui/src/components/popover_menu.rs` 384 行目）
- **イベントの経路（Q14）:** キー（`KeyEvent`・`TextInputEvent`）の bubble は、ポップアップの根から開いた側のノード（アンカー）へ、さらにその祖先へ続く。capture はその逆順である。ポインタの経路は、ポップアップの根で止まる。フォーカスのイベントと `FocusWithin` の擬似状態も、ポップアップの根で止まる（メニューを開いている間、開いた側の欄が `FocusWithin` の見た目にならない）
  - キーは 3 つとも開いた側へ伝える。Flutter は、フォーカスしたノードから祖先へキーを渡し（`widgets/focus_manager.dart` 2278〜2281 行目）、ポップアップの中のフォーカスは、InheritedWidget を通して開いた側のスコープの子になる（`OverlayPortal` の子は開いた側と同じ InheritedWidget に依存する、`widgets/overlay.dart` 1798 行目。`Focus.maybeOf` はそれを引く、`widgets/focus_scope.dart` 460〜462 行目）。GPUI の `deferred` は、開いた側の dispatch tree の位置を残す（`gpui/src/window.rs` 4504〜4524 行目）。Avalonia は、ポップアップの親を `Popup` にし（`Avalonia.Controls/Primitives/Popup.cs` 462 行目）、そこから祖先へ伝える（`OverlayPopupHost.cs` 67 行目、`PopupRoot.cs` 100 行目）。ウィンドウの根に付けたキーのハンドラ（Ctrl+S など）は、メニューやダイアログを開いている間も働く
  - ポインタは 3 つで分かれる。Flutter は描画の木（`_RenderTheater`）で経路を作り、GPUI はリスナーごとに自分のヒットボックスで判定するので、どちらもポップアップの中の押下を開いた側に渡さない。Avalonia はキーと同じ経路で渡す。開いた側の Click は自分の箱の押下のために書いてあり、渡すと、メニューの項目の押下で、メニューを開いたボタンの Click まで走る
- **置き場所（Q3）:** xdg_positioner の型にする（Avalonia の `Avalonia.Controls/PopupPositioning/ManagedPopupPositioner.cs` 104〜235 行目と同じ）。アンカーの矩形、アンカー（矩形のどの点か）、重力（その点からどちらへ広げるか）、ずらし、直し方の印で決める
  - はみ出したら、X、Y の軸の順に、軸ごとに反転、スライド、縮小の順で直す。反転は、反転した位置が範囲に入るときだけ採る。スライドは範囲の中へ寄せ、縮小は範囲の端で切る。縮小は、印のある軸で、内容を入れる箱の最大の大きさを範囲の大きさにして行う（レイアウトの前に大きさを決めるため）。スライドを外して縮小を残したときに、アンカーから範囲の端までの大きさへ縮めることはしない。既定は 3 つともオン（Avalonia の `Popup.cs` 61〜66 行目）。範囲は、v0.2 では窓のクライアント領域、別ウィンドウ（P10）ではアンカーのある画面の作業領域である
  - GPUI は反転の後に 8 px の余白を残して寄せ（`gpui/src/elements/anchored.rs` 155〜205 行目）、Flutter のメニューは反転し、入らなければ寄せる（`material/menu_anchor.dart` 3478〜3530 行目）。XylemUI は余白を持たず、要るならずらしで付ける。この型の印は、Wayland の xdg_popup と Flutter の `widgets/_window_positioner.dart`（198〜261 行目）の印と同じなので、P10 の別ウィンドウにもそのまま渡せる
  - 座標は論理画素である。アンカーの矩形は、開いた側のノードの境界の箱を窓の座標にしたもの（変換を含む）である。含める変換はノードの見た目の `Transform` で、擬似状態の `PaintStyle`・`Transition`・`Show` の動きの変換は含めない（動いている間に置き場所を追わない）。右クリックのメニューは、ポインタの位置の 1×1 の矩形を使う（Avalonia の `PlacementMode.Pointer`、`PopupPositioning/IPopupPositioner.cs` 480〜546 行目）
  - 置き場所は、レイアウトの pass の後、レイアウトか描画の印があったフレームで求め、内容を入れる箱の位置に書く。スクロールは描画の印だけを付けるので、描画の印のフレームでも求める（下の「閉じ方」のスクロール）
- **閉じ方（Q4）:**
  - **メニュー（モーダルでないポップアップ）:** 外を押したら閉じる。その押下は下のノードにも届く。Flutter の `MenuAnchor` の既定（`consumeOutsideTaps: false`、`material/menu_anchor.dart` 258 行目）、Avalonia の `ContextMenu`（`Avalonia.Controls/ContextMenu.cs` 314〜315 行目、`Primitives/Popup.cs` 902〜917 行目）、GPUI の `on_mouse_down_out`（`gpui/src/elements/div.rs` 263〜275 行目）と同じである。`PopupOptions.ConsumeOutsidePress` で、押下を消費する側にできる（Avalonia の flyout の既定）。届けるときは、閉じたポップアップを除いて同じ押下を当て直し、次のフレームを待たない
  - **モーダル:** 根が窓全体のヒット領域を書き（`BlocksPointer`、§7「遮る印」）、後ろへの押下・ホバー・ホイールをすべて遮る。Flutter の `ModalBarrier`（`HitTestBehavior.opaque`、`widgets/modal_barrier.dart` 441 行目）、GPUI の `ModalLayer` の背景（`occlude`、`workspace/src/modal_layer.rs` 288〜330 行目）と同じである。背景を押して閉じるかは `DialogOptions.DismissOnBackdropPress` で選び、既定は閉じない。`Popup` を `IsModal` で直接使うときは `PopupOptions.DismissOnOutsidePress` で選び、既定（null）はモーダルなら閉じず、モーダルでなければ閉じる。Avalonia の `ShowDialog` は持ち主の窓を OS の側で使えなくし（`Avalonia.Controls/Window.cs` 1195〜1207 行目）、外を押しても閉じない
  - **ほかの閉じる時機:** メニューは、Esc、窓が非アクティブになったとき（Avalonia の `Popup.cs` 994〜1033 行目）、アンカーの祖先のスクロールの箱がスクロールしたとき（Flutter の `widgets/raw_menu_anchor.dart` 512〜570 行目）に閉じる。モーダルは Esc だけで閉じ、窓が非アクティブになっても閉じない。Avalonia のダイアログも別の窓で、持ち主が非アクティブになっても閉じない（Q4 の推奨は「どちらも」と書いたが、設計を書くときに、ダイアログを Alt+Tab で閉じる誤りと分かって直した）。モーダルの後ろはスクロールできないので、スクロールでも閉じない
  - ポップアップが自分で閉じたら、開閉の signal に false を書く。開いた側のノードが木から外れたら、ポップアップも閉じる（開いた側の Scope が持つため）
  - ドラッグの像（`PopupOptions.IsDragImage`）は、外の押下・Esc・窓の非アクティブ化・アンカーの祖先のスクロールのどれでも閉じない。閉じるのは、そのドラッグが終わったときだけである（§7「ドラッグ＆ドロップ」、行 DD1）
  - モーダルを開いたとき、後ろのノードがポインタをキャプチャしていれば外す（CaptureLost）。モーダルの中のノードのキャプチャは、§7「ポインタキャプチャとモーダル境界の優先順位」のとおり、外へ出ても続く
- **後ろへ通す印（Q5）:** `.HitTestVisible(false)` を付けたノードの部分木は、どのノードもヒット領域を書かない（描く関数が書く `DrawingContext.HitRegion` も捨てる）。ポインタは後ろのノードに当たる。Avalonia の `IsHitTestVisible`（`Avalonia.Base/Input/InputExtensions.cs` 82 行目。部分木ごと外す、`Rendering/Composition/CompositionTarget.cs` 118〜126 行目）、Flutter の `IgnorePointer`（`rendering/proxy_box.dart` 3797 行目）と同じである
  - 使う場面は、ハンドラを持つノードの部分木を、一時的に当たらなくするときである（閉じる動きの間のポップアップ、操作させない間のカード）。飾りのノードは、もともとヒット領域を書かない（§5.0「ヒット領域と `DrawingContext`」）
  - Flutter の `translucent`（自分も受け、後ろも試す、`rendering/proxy_box.dart` 183〜195 行目）は採らない。`HitTest` は最前面の 1 項目だけを返し、押したときの暗黙のキャプチャ（§7）も 1 つのノードに付く。1 回の押下に当たり先が 2 つあると、どちらがキャプチャするかが決まらない
- **入れ子（Q10）:** サブメニューは、親のポップアップの中のノードを開いた側とする、子のポップアップである。ポップアップは開いた側のポップアップを覚えておき、親を閉じると子も閉じる。兄弟を開くと、前の兄弟は閉じる（Flutter の `widgets/raw_menu_anchor.dart` 746〜747 行目）。ただし、一時のポップアップ（`PopupOptions.IsTransient`、下の `PopupOptions`。Tooltip のもの）は、開くときに兄弟を閉じない。逆に、ほかのポップアップが開くと、親によらず、出ている一時のポップアップはすべて閉じる（行 P02d2、PR #560 のレビュー）。「外を押した」かは、親子の組のどれかの中なら内側として判定する（Flutter の `TapRegion` の groupId、`widgets/tap_region.dart` 319〜400 行目）。GPUI も、フォーカスがサブメニューにある間は親を閉じない（`ui/src/components/context_menu.rs` 307〜328 行目）
  - ドラッグの像（`PopupOptions.IsDragImage`、行 DD1）は、開くときに兄弟を閉じず、ほかのポップアップが開いても閉じない。ほかのポップアップがドラッグの間に開いたら、像の後ろに入れ、像をいつも一番手前に保つ
- **動き（Q11）:** `PopupOptions.Motion` は `Show` と同じ `ShowMotion`（§2.14）で、既定は動きなしである。閉じる動きの間は、根に `HitTestVisible(false)` を付け、部分木をフォーカスできなくする（Flutter の `material/menu_anchor.dart` 693〜704 行目の `IgnorePointer` と `ExcludeFocus`）。動きが終わったら根を外す
- **ドラッグの像の根（行 DD1）:** ドラッグ中の像（§7「ドラッグ＆ドロップ」）は、`PopupOptions.IsDragImage` を持つポップアップで描く。ポップアップの仕組みの例外は 6 つである。(1) フォーカスのスコープを積まない（§7.2）。(2) 開くときに兄弟を閉じず、ほかのポップアップが開いても閉じない（上の「入れ子」）。(3) 外の押下・Esc・窓の非アクティブ化で閉じない（「閉じ方」）。(4) いつも一番手前に置く。(5) アンカーに対してではなく、ドラッグが置いた所（`OverlayPopupHost.DragImageAt`）に置く。(6) アンカーの祖先のスクロールで閉じない（自動スクロールで、ドラッグ元の箱が動くため）。枠も中身もヒット領域を書かない。枠がポインタを遮ると、像の下のドロップ先が見つからない（PR #599 のレビュー）。リストは、ポップアップのリストと同じく、自分の部分木に印のあるときだけ作り直す
- **アンカーの Open（行 P02d4、P02d4 の Grill、Issue #588）:** ポップアップが開いている間、Core のポップアップの仕組みが、そのアンカーのノードに疑似状態 `Open`（§2.13）を付ける。見た目は `.Open(PaintStyle)` で付ける。メニューが開くとフォーカスはメニューの中へ移るので、アンカーには `Focused` も `FocusWithin` も付かない。`Open` が無いと、開いているメニューバーの項目や Select の箱を、アプリが見た目で示せない
  - 付けるのは、一時のポップアップ（`PopupOptions.IsTransient`、Tooltip のもの）を除く、すべてのポップアップのアンカーである。メニュー・サブメニュー・メニューバーの項目・コンテキストメニューの相手・Select の箱に、部品が何もしなくても効く。Tooltip は、ホバーで出るだけで「開いた」ものではない
  - 閉じ始めたとき（`Closing`）に外し、出ていく動き（上の「動き」）の終わりは待たない。動きの終わりまで残すと、閉じたメニューの項目が、しばらく開いたままに見える
  - 開く・閉じるときに描き直すのは、`Open` の見た目を持つアンカーだけである（Paint dirty。Hovered と同じ、§2.13）。見た目を持たないアンカーには何もしない
  - GPUI は、ポップオーバーが開いている間、きっかけの部品に `toggle_state(open)` を付ける（`ui/src/components/popover_menu.rs` 182〜186 行目）。同じく仕組みが付ける形である。Avalonia は部品ごとに疑似クラスを持つ（`MenuItem` の `:open` は `MenuItem.cs` 880・886 行目、`ComboBox` の `:dropdownopen` は `ComboBox.cs` 29・422 行目、`Button` の `:flyout-open` は `Button.cs` 39・727 行目）。Flutter の `SubmenuButton` の状態は disabled・hovered・focused だけで（`material/menu_anchor.dart` 2123〜2127 行目）、アプリは builder に渡る `MenuController` の `isOpen`（`widgets/raw_menu_anchor.dart` 1029 行目）を読んで見た目を作る
- **IME:** ウィンドウ内のポップアップの中の欄は、主の木の欄と同じく、フォーカスを取ったときに文字の入力の相手を登録する（§4.7）。ComboBox の検索欄のようにポップアップ内でテキスト入力する場合、別ウィンドウ実装（P10）では IME の対象ウィンドウを切り替える
- **DPI:** 別ウィンドウ実装（P10）では、ポップアップが表示されるモニタの `ScaleFactor`（§6.1.1）で描く

**API（Q9）:** `Show`（§2.7）と同じ宣言の形にする。開閉の signal が true の間、開いた側の Scope の子の Scope で内容を作る関数を走らせ、返した要素を新しい根に付ける。false になったら、その Scope を破棄して根を外す（動きがあれば終わってから）。アンカーは、ポップアップを付けたノードである。Avalonia の `Popup.IsOpen` と Radix の `open` も、値で開閉する。Flutter は `OverlayPortal` のコントローラーで、GPUI は描く関数の中で `deferred` に書いて開く。

アンカーがまだどの根にも付いていないときに signal が true なら、ポップアップは次のフレームの初めまで開くのを待つ（P02d の 2 つ目の PR で決めた）。作っている途中の部品のノードがこれに当たり、ポップアップの中身もその 1 つである。中身を作っている途中で、最初から開いた状態のポップアップを作ると、そのアンカーからたどってもまだ親のポップアップの根に着かない。そのため、親の無いポップアップとして開き、続けて開く親に兄弟として閉じられていた。フレームの初めに、アンカーが根に付いたものから順に開き、1 つ開くたびに初めから見直す。親が先に開くので、子は親を見つけられる。待っている間に signal が false になったり、Scope が破棄されたりしたものは、待ちから外す。フレームの初めはまだ主の木のレイアウトの前なので、ホストは、窓が最後に渡した大きさ（`ResizeAll`）を覚えておき、それでポップアップの根を測る。

```csharp
// XylemUI（Core）。ElementExtensions に足す
public static Element Popup(this Element anchor, Signal<bool> isOpen, Func<Element> render, PopupOptions? options = null);
public static Element HitTestVisible(this Element e, bool visible);

public sealed record PopupOptions
{
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public bool IsModal { get; init; }               // 根が窓全体を遮り、FocusScope.IsModal を立てる
    public bool ConsumeOutsidePress { get; init; }   // モーダルでないとき、外の押下を下に届けない
    public bool? DismissOnOutsidePress { get; init; }   // null は !IsModal（メニューは閉じ、モーダルは閉じない）。モーダルでは背景の押下
    public ShowMotion? Motion { get; init; }
    internal bool IsTransient { get; init; }         // P02d2。一時のポップアップ（Tooltip）。フォーカスのスコープを積まず（§7.2）、兄弟を閉じない
    internal bool IsDragImage { get; init; }         // DD1。ドラッグの像（§7「ドラッグ＆ドロップ」）。下の「ドラッグの像の根」の 6 つの例外を持つ
}

public readonly record struct PopupPlacement(
    PopupAnchor Anchor, PopupAnchor Gravity, Vector2 Offset = default,
    PopupAdjustment Adjustment = PopupAdjustment.All, Rect? AnchorRect = null)   // AnchorRect は窓の座標。null はアンカーのノードの箱
{
    public static PopupPlacement Below { get; }          // (BottomLeft, BottomRight)
    public static PopupPlacement Right { get; }          // (TopRight, BottomRight)。サブメニュー
    public static PopupPlacement Fill { get; }           // 内容を根いっぱいに置く（モーダルの背景）
    public static PopupPlacement AtPoint(Vector2 point); // ポインタの位置。(TopLeft, BottomRight)
}

public enum PopupAnchor : byte { Center, Top, Bottom, Left, Right, TopLeft, TopRight, BottomLeft, BottomRight }   // Gravity も同じ値

[Flags]
public enum PopupAdjustment : byte
{
    None = 0, FlipX = 1, FlipY = 2, SlideX = 4, SlideY = 8, ResizeX = 16, ResizeY = 32, All = 63,
}

// internal。v0.2 の実装は OverlayPopupHost だけ（P10 で WindowedPopupHost）
internal interface IPopupHost
{
    PopupHandle Open(NodeHandle anchor, NodeHandle root, in PopupPlacement placement, PopupOptions options);
    void Close(PopupHandle popup);
}
```

- 開閉の signal は書き込める `Signal<bool>` である。ポップアップが自分で閉じるとき（外の押下、Esc、非アクティブ、スクロール）に false を書くためで、Avalonia の `IsOpen` も双方向である。Q9 の推奨は `IReadOnlySignal<bool>` と書いたが、設計を書くときに、自分で閉じるには書き込める signal が要ると分かって直した。`TextField` の `Signal<string>` と同じ形である
- `Fill` は、根と同じ矩形に内容を置く（直し方は使わない）。`Dialog` の背景と中央に置く箱は、部品がこの中で並べる
- 部品（`Menu`・`ContextMenu`・`Dialog`）は §13.1 の `XylemUI.Primitives` に置く

**範囲（Q8）:** P02d で入れるのは、`Popup` と `OverlayPopupHost`、`Menu`（サブメニューとキー）、右クリックのメニュー（`ContextMenu`、欄と選べる領域、§4.9・§4.10）、モーダルの `Dialog`（§13.1）である。Tooltip・Select（ComboBox）・メニューのアクセスキーは、行 P02d2 で入れる。

**確かめ方（Q12）:**
- 第 1 層（Core）: 置き場所の反転・スライド・縮小（4 辺と、窓より大きい内容）、手前から試すヒットテスト、`HitTestVisible(false)` の部分木、キーとポインタの経路、`FocusScope` の Tab の循環と戻す先、`IsModal` で外の `Focus()` が false を返すこと、外の押下で閉じて下に届くこと（`ConsumeOutsidePress` では届かない）、入れ子のポップアップを閉じる順、閉じる動きの間に当たらないこと、開いた側の Scope の破棄で閉じること
- 回数: メニューの中のホバーとキーの移動では、主の木のレイアウトと主の表示リストを作り直さない（作り直した回数を数える）
- golden: メニューとモーダルの 2 枚（`HeadlessPixelTests`）
- 費用（`XylemUI.E2E`）: 10 項目のメニューを開くフレーム（作る・レイアウト・描く）、開いたまま上下キーで項目を移るフレーム、開いたままポインタを動かすフレーム。後の 2 つは割り当て 0
- `HeadlessApp` に、開いているポップアップの根の一覧（`app.Popups`）と、ボタンと座標を指定するクリックを足す（§12.4）

---

## 8. 未決定事項の決着（第2ラウンド）

以下の項目は決定済みである。

### 8.1 `Show`のdispose猶予期間 — §2.7
`exit: TimeSpan?`パラメータを追加。省略時（`null`）は条件がfalseになった瞬間に即disposeする。値を指定した場合のみサブツリーを維持しつつアニメーション補間を継続し、期間終了後にdisposeする。D7 の Grill（Issue #166）で、この引数は `motion: ShowMotion?`（長さ・カーブ・プリセット）にした。`Show` は部分の根のノードの出ている度合いを動かし（AN1 で、子の木を包むノードを足す D7 の形から改めた）、退場の長さは `motion` の長さである（§2.14「`Show` の登場と退場」）。V3 の `Show` は `exit` を持たず、いつも即 dispose した。`motion` は行 AN1 で足した（D7 の前の文言は「`exit` は、アニメーションの API を決める行 D7 と、それを入れる行で足す」、V3 の Grill、Issue #363）。

### 8.2 Signal読み取りのAPI形状 — §2
`signal.Get()` / `signal.Set(v)`の明示的メソッドを採用する。MoonBit 版では「演算子オーバーロード的な糖衣構文のサポート有無を前提にしない」ことが理由だった。C# ではプロパティ（`signal.Value`）が通常の言語機能として使えるが、それでもメソッドを採る。getter に依存登録という副作用があるため、プロパティにするとデバッガのウォッチ・データヒント・`DebuggerDisplay` の評価が getter を呼び、ブレークポイントで止まっている Computation に意図しない依存を登録してしまうからである（デバッガはメソッドを自動評価しない）。暗黙の型変換演算子（`Signal<T>` → `T`）も同じ理由で定義しない。

### 8.3 縦書き（vertical writing mode） — §3/§4
「後回し＝要件から外す」ではなく、a11yと同じく設計に今フックだけ組み込み実装順序のみ後にする。`LayoutStyle`に`WritingMode`（`HorizontalTb` / `VerticalRl` / `VerticalLr`）を追加。HarfBuzzの`vert`/`vrt2`フィーチャーと垂直メトリクス(vhea/vmtx)により、シェーピング自体は§4方針の範囲内で対応可能。Flex/Blockのmain/cross軸入れ替えロジックは水平レイアウト確立後に着手。

### 8.4 改行アルゴリズム（UAX#14） — §4.3
BiDi(UAX#9)と同じ判断基準で自前実装する。UAX#14 は改行可能位置だけを決める。v1 のハイフンは明示的 soft hyphen のみ。辞書ハイフネーションは v2 以降（§4.1）。

### 8.5 D3D11とMetalのdamage tracking整合 — §5
GPU描画コマンドとPresentは毎フレーム画面全体に対して行う。DamageRegion（§5.0）はフレームスキップ判定と任意のOS DirtyRect通知に使う。詳細は§5.0.1。

### 8.6 SDL3トレイのWaylandフォールバック — §6
トレイ作成をベストエフォートとして扱い、失敗を実行時検知してもアプリの動作は継続する。トレイの機能はメインウィンドウ内のメニュー項目として同等の代替導線を必ず用意することを設計上義務付ける。

### 8.7 LinuxのIME候補ウィンドウ位置制御 — §6
SDL3のテキスト入力矩形指定APIが内部的にXIM/`text-input-v3`を経由してIBus/Fcitxへ位置情報を渡す仕組みを持つため、これを一次経路として採用する。IBus/Fcitxへの直接リンクは不要。

### 8.8 カスタムタイトルバーとOSスナップ機構の統合 — §6
Windowsは`DwmExtendFrameIntoClientArea`+`WM_NCHITTEST`、macOSは`titlebarAppearsTransparent`+フルコンテンツビューという、両OSで公式に文書化された解法を採用する。「継続対応が必要なリスク」ではなく「標準的な実装パターン」として扱い、OSメジャーアップデート時の通常保守に含める。

### 8.9 capture/bubbleハンドラ登録APIのシグネチャ — §7
```csharp
public enum EventPhase { Capture, Bubble }

public static class ElementExtensions
{
    public static Element On(this Element e, PointerEventKind kind, EventPhase phase, PointerHandler handler);
    public static Element OnClick(this Element e, Action handler);   // On(PointerEventKind.Click, EventPhase.Bubble, ...) と同じ
}

public delegate void PointerHandler(in PointerEvent e);
```
V1d の Grill（Issue #335）で、上の形にした。前の形は、ジェネリックの `On<TEvent>(EventType<TEvent>, EventPhase, EventHandler<TEvent>)` と `public delegate void EventHandler<TEvent>(in TEvent e)` だった。`EventHandler<TEvent>` は、implicit usings で見える `System.EventHandler<TEventArgs>` と名前がぶつかるのでやめた。V1 の入力はポインタだけなので、種類は `PointerEventKind` で選ぶ。キーボードのハンドラ（`KeyHandler`）は、行 K1 で同じ形の多重定義として足す。`OnClick` は引数を取らない `Action` で、Flutter の `onPressed: VoidCallback`（`material/button_style_button.dart` 107 行目）と同じ形である。GPUI の `on_click` は `ClickEvent` を受け（`gpui/src/elements/div.rs` 1590 行目）、Avalonia の `Click` は `EventHandler<RoutedEventArgs>` である（`Avalonia.Controls/Button.cs` 123〜128 行目）。イベントの値が要るときは `On(PointerEventKind.Click, ...)` を使う。
登録は当該ノードの`Scope`（§2.3）にクリーンアップ関数として紐づき、ノード破棄時に自動解除される。C# の `event` キーワード（`+=` / `-=`）は使わない。解除をScope に紐づけられず、フェーズも指定できないためである。

### 8.10 タッチ/ペン入力の正規化 — §7
W3C Pointer Events同様、マウス・タッチ・ペンを単一の`PointerEvent`（`PointerType: Mouse | Touch | Pen | Touchpad`、Pen限定で圧力・傾き等。Touchpad は I1c のパンの PanStart・PanUpdate・PanEnd だけに付く）に統一する。ChromiumもFlutterも同じ設計。マルチタッチジェスチャー認識（§7でオプション拡張と位置づけ済み）はこの統一ポインタイベント列を`PointerType`でフィルタして上位に構築する。形は §7「タッチとペン」（I1 の Grill、Issue #384）で決めた。値の約束は W3C Pointer Events に合わせ、圧力はマウスとタッチでも押している間 0.5 にし、傾きとひねりはペンだけが持つ。ジェスチャーの認識は行 I2 で組む。

### 8.11 fontconfigの静的/動的リンク — §4.5
Linuxのみ動的リンクとする。fontconfigの正当性はユーザー実機の実際のフォント・設定ファイル(`/etc/fonts`等)と一致する必要があり、静的同梱は実機の状態と乖離するリスクがある。§4.5で「フォールバック解決自体はOSに委譲する」と決めた判断の自然な帰結。`libfontconfig`は`libc`/`libX11`同様、ほぼ全Linuxデスクトップに標準で存在する共有ライブラリであり、許容範囲内の動的依存として扱う（Linuxに限り完全な単一静的バイナリは成立しない。配布形態は§0）。P/Invoke 先は `NativeLibrary.SetDllImportResolver` で `libfontconfig.so.1` を解決する。

### 8.12 同梱フォントのサブセット範囲 — §4.5
同梱フォントは `.notdef`（幅 1 em の矩形）と基本ラテン文字（U+0020–007E）だけで、OS のフォールバックがどのフォントも返さなかったときの終点にだけ使う（§4.5、F1 の Grill、Issue #145）。日本語・中国語・韓国語・キリル文字・絵文字は OS のフォントで描き、漢字の字形（Han unification）は、`IFontProvider` に渡す言語で OS が選ぶ（§4.5）。以前の決定（ラテン / キリル / ギリシャ文字＋基本絵文字＋日本語の CJK 統合漢字を同梱）は、配布物の目安（§11.3、5 MB 以下）を超え、比べる相手のどれも同梱しないので改めた（`docs/design-decisions.md`）。

### 8.13 UAX#9自前実装の適合性テスト — §4.2
Unicode公式の`BidiCharacterTest.txt`・`BidiTest.txt`をCIテストスイート（`tests/XylemUI.Text.Tests`）に組み込み、適合をBiDi実装完了の受け入れ基準とする。§8.4で改行アルゴリズム(UAX#14)、§4.1でグラフェムクラスタ検出(UAX#29)も自前実装を決めたため、同様に`LineBreakTest.txt`・`GraphemeBreakTest.txt`も適合性テストとして組み込む。テストデータ1行を1ケースとして xUnit の `[Theory]` で回す。

**Unicodeバージョンの固定**: UAX#9/#14/#29の自前実装が参照するUnicodeデータテーブル（`tools/UnicodeTableGen`の生成元）は、特定のUnicodeバージョン（Unicode 18.0.0。公開は 2026 年 9 月 16 日、T1 の Grill、Issue #280）に固定し、リポジトリの `vendor/versions.lock` に記録してCIで検証する。「UAX#9アルゴリズム自体」よりも「Unicodeプロパティテーブルの更新作業」の方が長期的な保守負担になりやすいため、バージョンを曖昧にせず明示的に管理する。.NET ランタイムが内蔵する Unicode データ（`char.GetUnicodeCategory`、`Rune`、`StringInfo`）のバージョンとは独立に管理し、テキストパイプラインの判定にはそれらを使わない。

### 8.14 解決済み事項（第1ラウンド、参考）

- Grid実装のカバー範囲 → §3.3で決着
- wgpu-native採用によるLinuxのメモリフットプリント増大 → §5.3で決着

---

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
| 同梱フォールバックフォント | フォント                           | SIL OFL                 | 可（埋め込みリソースとして同梱）                                    |
| CLDR のデータ              | 複数形の規則、数値と日付の書式、地域から文字体系を補う表（§4.11） | Unicode のライセンス（`unicode-org/cldr` の `LICENSE`。データに著作権と許諾の表示を付ける。ツールが zip の `LICENSE` を `src/XylemUI.Core/LICENSE-CLDR.txt` に書き、`XylemUI.Core` のパッケージに入れる（PR #925 でオーナーが決定）） | ライブラリではない。CLDR 49.0.0 からツールで表を作ってリポジトリに置き、全部のロケールを `XylemUI.Core` に入れる。アプリのバイナリには、アプリが参照したロケールの分だけが残る（行 LC2） |
| Flutter の ARB の訳        | 部品の文言の翻訳（§4.11）          | BSD-3-Clause            | ライブラリではない。同じ意味のメッセージの訳を、翻訳のパッケージに入れる（行 LC4） |
| Fluent UI System Icons     | Fluent のアイコンのフォント（§5.0.4） | MIT（`src/XylemUI.Theme.Fluent/LICENSE-FluentSystemIcons.txt`） | ライブラリではない。アプリが使う字形だけを、ビルドでアプリのアセンブリに埋め込む（行 IC1） |
| Fluent UI（microsoft/fluentui） | テーマの色・余白・角丸・文字の組・影の値（`packages/tokens`、§13.2「トークンの元」）と、ブランドの 16 段の作り方（`packages/react-components/theme-designer` の `colors/csswg.ts`・`geometry.ts`・`palettes.ts`、§13.2「ブランドの 16 段の作り方」） | MIT（`src/XylemUI.Theme.Fluent/LICENSE-FluentUI.txt`）。theme designer の 2 つのファイルは、ほかの作品から写した部分を持つ。`csswg.ts` は CSS Color 4 の見本のコード（W3C Software and Document License 2023 年版。許諾の全文と、写した元の表示を、写した物の利用者が見られる所に置くことを求める）と Lea Verou の css.land（MIT、Copyright (c) 2021 Lea Verou）、`geometry.ts` のベジェと重なる点を落とす処理は three.js（MIT、Copyright © 2010-2021 three.js authors。ファイルの頭に「Many of these functions are ported from ThreeJS」とある）。この 3 つの表示を `src/XylemUI.Theme.Fluent/LICENSE-ColorConversions.txt` に置く（PR #929 でオーナーが決定） | ライブラリではない。コミット `1f59fc2` のトークンから道具で生成した C# と、手で写した色の変換（`CieLab`・`BrandRamp`）を `XylemUI.Theme.Fluent` に入れる（行 TH1） |

**ネイティブライブラリの用意（S8 の Grill でオーナーが決定）:** `vendor/build.ps1` が、`vendor/versions.lock` に固定した版のソースを取得し（同じファイルの SHA-256 で確かめる）、CMake と MSVC で静的ライブラリ（`.lib`、NativeAOT のリンク用）と共有ライブラリ（`.dll`、JIT 用）を作る。AccessKit だけは作らず、release の zip にある MSVC 用の静的ライブラリと DLL をそのまま取る（§4.4.1、#633 の実装）。成果物はコミットしない。CI は成果物をキャッシュする。Linux / macOS のビルドは、それぞれの行（P04・P06）で足す。AccessKit（§4.4.1、行 P02g）だけは、ソースではなく C の bindings の release の zip を版と SHA-256 で固定して取り、中の静的ライブラリと共有ライブラリを `vendor/out` に置く。ソースから作るには Rust のツールチェーンが要るからである

**S8a（C# 版で検証済み、Issue #44）:** `vendor/build.ps1` は CMake（NMake）と MSVC で、HarfBuzz（subset・raster・vector・gpu・utils は切る）と FreeType（zlib・bzip2・png・harfbuzz・brotli は切る）を作る。**静的ライブラリは静的 CRT（`/MT`）、DLL は動的 CRT（`/MD`）で作る**。NativeAOT のランタイムは静的 CRT なので、`/MD` の静的ライブラリはリンクで `LNK2038`（RuntimeLibrary の不一致）になる。版と SHA-256 と `build.ps1` 自身のハッシュをスタンプに書き、どれかが変われば作り直す。`versions.lock` の 1 行は複数の URL（取得元とミラー）を持て、答えたものを SHA-256 で確かめる。新しい版は出てから 2 週間で取り込むが、セキュリティの修正は待たない（`dependencies.mdc`）。FreeType の FTL は配布物のドキュメントに謝辞を求めるので、第三者ライセンスの一覧を P10（配布）で用意する。`build.ps1`（ゲート）が毎回呼び（最新なら何もしない）、CI はキャッシュする。NativeAOT のアプリは `src/XylemUI.Text/XylemUI.Text.targets` を取り込み、`DirectPInvoke` と `NativeLibrary` で両ライブラリを実行ファイルに入れ、JIT 用の DLL を発行物から外す。`samples/HelloText` の発行物は 2.64 MB の `HelloText.exe` 1 つで、`dumpbin /dependents` に出るのは OS の DLL（`KERNEL32` など、UCRT の `api-ms-win-crt-*`）だけだった

**静的リンクの方法:** NativeAOT では、ネイティブの静的ライブラリ（`.lib` / `.a`）を `NativeLibrary` 項目でリンカに渡し、`DirectPInvoke` で該当ライブラリへの P/Invoke を直接呼び出しに解決させる。これにより HarfBuzz 等は実行ファイルに取り込まれ、別の `.dll` / `.so` / `.dylib` を配布しない。開発時の JIT 実行では同じライブラリを共有ライブラリとして読み込む（`vendor/` のビルド成果物）。両構成で同じ `LibraryImport` 宣言を使う。

FriBidi・ICUは不採用（§4.2）。.NET の ICU 依存は `InvariantGlobalization` で外す（§6.3）。macOS/Windowsのウィンドウ管理・GPUバックエンドはOS標準APIのみで追加の外部ライブラリ依存なし（Win32 / COM / Obj-C の呼び出し宣言は自前、§2.9）。Linuxは自己完結した実行ファイル＋システムABI/サービス依存（fontconfig・libdbus-1・glibc 等、§0・§6.3）。Windows/macOS の「単一静的バイナリ」という言葉を Linux に流用しない。

---

## 10. 実装順序と技術スパイク

全要件を維持する。以下は着手順であり、後段の項目も型・フックには最初から含める。

### 10.4 段階的な実装順序

全要件を維持する方針（既存）は変更しない。以下はあくまで実装に着手する順序であり、後段のフェーズにある項目も設計（型・フック）には最初から含める。

1. **Core**: Reactive/Scope/UiNode(アリーナ)/Invalidation/Layout(Block+Flex)/DisplayList/GPU 1バックエンド/基本テキスト表示/マウス・キーボード — 実際に動くデスクトップアプリ1個を作れる最小構成
2. **v0.2**: Grid（行 P02f）、Materialization(仮想化、行 P02e)、アニメーション（設計は行 D7、実装は AN1）、IME（行 P02c）、クリップボード（文字の入力と一緒に行 P02b）、D&D（行 DD1）、a11y（行 P02g）、ポップアップ（オーバーレイ実装、§7.3、行 P02d。Tooltip・Select・メニューのアクセスキーは行 P02d2、窓全体のアクセスキーとメニューバーは行 P02d3）、`XylemUI.Testing`（§12、操作は行 P02a、描画は P02a2）。行の順は P02a → P02a2 → D7 → AN1 → P02b → P02b2 → P02c → P02d → P02d2 → P02d3 → P02d4 → DD1 → P02e → P02f → P02g（D5 の Grill、Issue #163）。リッチテキスト（範囲のスタイル・装飾・リンクは行 T12 で IME の前に、インラインオブジェクトは行 T13、§4.8。文字の影の行 T14 の時期は、その行の Grill で決める）
3. **G1: XylemUI Gallery（Windowsのみ）**: `XylemUI.Primitives` と `XylemUI.Theme.Fluent` の最初の完成点。§13.1「出す部品の範囲」の 12 の組の部品をすべて、仮想化リスト・ポップアップ・ダーク/ライト切り替えと一緒に 1 本のアプリで動かす（§13.3、D14 の Grill）。Gallery の E2E（§12.1 第5層）を CI で回し始める
4. **v0.3**: RTL（レイアウトの向き、行 P03b）、BiDi と複雑スクリプト（行 P03a）、縦書き（行 P03c）、カラー絵文字（COLRv0 は済み、COLRv1 と SVG は行 T11 で v1.x）（D5 の Grill、Issue #163）
5. **v0.4**: Wayland/X11双方でのwindow/input/clipboard/基本IME/GPU(wgpu)のみ。ヘッドレスの画素テストを Linux（lavapipe 経由の wgpu）でも回す（§12.3）。Linuxが抱える要素（SDL3・wgpu・fontconfig・D-Bus・AT-SPI・xdg-desktop-portal・Wayland/X11・IME・fractional scaling・tray・notification）は実質「Linuxデスクトップ互換性プロジェクト」に相当する規模であり、個人開発で最も危険な領域という認識のもと、必須の基盤部分のみに絞る。
6. **v0.5（Linux extended）**: xdg-desktop-portal、通知、トレイ、AT-SPI、Fractional Scaling
7. **v0.6（macOS）**: AppKit の window/input/clipboard/IME、Metal、Core Text のフォールバック、NSAccessibility。グリフを Core Text で描き（§5.0.3）、HarfBuzz を静的リンクして、外部 dylib の無い単一のアプリバンドルになるかを確かめる
8. **v1.0**: 3プラットフォーム揃った状態＋3 つの OS の別ウィンドウのポップアップ（§7.3）＋パッケージング/署名/自動アップデート

**v1.x（v1.0 後の追加フェーズ）**: sbix / SVG / CBDT カラー絵文字（§4.6）、アプリ内 Acrylic（§13.2）、MVVM の互換パッケージ（§2.13、行 MV1）。macOS / Linux の別ウィンドウのポップアップ（§7.3）と、ノードの上の情報から作る a11y の木（§4.4.1）は、D3 の Grill で v1.0 に移した。

**XylemUI.Core と XylemUI.Text の版**: §4.1で`XylemUI.Text`を独立アセンブリとして切り出す。`XylemUI.Core`側の`TextNode`は最初はLTR+CJKのみで成立させ、BiDi/複雑スクリプト/縦書き/高度な絵文字対応は段階的に追加する。パッケージは分けたまま、版は Core と同じにする（D3 の Grill、Issue #441）。Core は `InternalsVisibleTo` で Text の内部の型を使うので、版の違う 2 つを組み合わせると、公開 API の検査に掛からない所で黙って壊れる。Avalonia も、`Avalonia.HarfBuzz` と `Avalonia.Skia` を含むすべてのパッケージを 1 つの版で出す（`build/SharedVersion.props` 5 行目）。機能は、版を分けずにリリースごとに足す。`Directory.Build.props` は既に、`src/` のすべてのプロジェクトに同じ版を付ける。

### 10.5 次に着手すべき技術スパイク

進捗・着手単位・Issue 番号の正本は [roadmap.md](./roadmap.md)。本節は検証したい仮説の一覧である。Spike #1 は「Win32 UI スレッド上で NativeAOT の C# が生きられるか」に切り、Vsync 待機・同期リサイズ・ワーカーは後続スパイクへ送る。

MoonBit 版のスパイク（S1〜S9）で得た知見のうち、OS・GPU の挙動に関するもの（`MsgWaitForMultipleObjectsEx` の多重待機、`ResizeBuffers` の順序、再入ガードは depth で持つ、HarfBuzz/FreeType→アトラス→D3D11 の経路等）は本ドキュメントの設計に反映済みである。言語ランタイムに依存する部分（GC、FFI、スレッド、アロケーション量）は C# で前提が変わるため、以下で検証し直す。

本ドキュメントの前提を崩さないため、本格実装より先に以下を検証する。.NET GC の特性とイベントループ統合をP0として先頭に据える。

1. **P0: .NET GC特性 + NativeAOT + イベントループ統合**: Signal更新の頻発、UiNodeアリーナへの大量アロケーション、Scope内クロージャの生成（§2.5で注記したリスク）を伴う負荷下で、GCポーズがフレーム予算を圧迫しないか。Workstation GC の concurrent / non-concurrent、`GCSettings.LatencyMode = SustainedLowLatency`、Gen0 予算（`GCgen0size`）の効果を比較する。フレームあたりのアロケーション量は `GC.GetAllocatedBytesForCurrentThread()`、ポーズは `GC.GetTotalPauseDuration()` と EventPipe の GC イベントで測る。§2.11で設計したEvent Loop Waiterのブロッキング待機⇄Vsync待機の切り替えが自然に実装できるか。これが崩れると本ドキュメントのアーキテクチャ全体（Fine-grained reactive、Arena、Scope）の前提が崩れるため、他のどのスパイクより先に検証する。追加の検証項目:
   - (a) NativeAOT ビルドで `[UnmanagedCallersOnly]` の `WndProc` を登録し、`NativeHandleTable`（§2.12）経由でウィンドウオブジェクトを解決できること。`GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true)` を挟んでも結果が正しいこと。
   - (b) §2.11.1の同期リサイズ描画パス（メインループを介さず `WndProc` 内から直接 layout/paint/present を呼ぶ経路）が動作し、`WndProc` 入口の例外バリアが機能すること。
   - (c) UIスレッド/ワーカースレッドの規約（§11.5のThreading model）: `UiMessage` のキュー（S5 で `ConcurrentQueue` に確定）+ `PostMessage(WM_NULL)` による起床と、独自 `SynchronizationContext` 経由の `await` 継続が UI スレッドで再開すること。
   - (d) §2.12 の UI スレッドアフィニティ検査（公開 API 入口のスレッド ID 比較）が、他スレッドからの `Signal.Set` を確実に拒否すること。
   - (e) フレームワーク一式（Core + Platform.Windows + Rendering.D3D11）を trim / AOT 警告ゼロでビルドできること。起動時間と、空ウィンドウでのアイドル時メモリ（§5.3）を測る。
2. **P1: Interop**: TerraFX.Interop.Windows の宣言による Win32 呼び出しと COM vtable 直接呼び出し（D3D11 / DXGI）が NativeAOT で動き、トリミング後のバイナリに未使用の宣言が残らないこと（MoonBit 版の P1「MoonBit ↔ C FFI」に相当）。HarfBuzz / FreeType の静的ライブラリを `DirectPInvoke` で実行ファイルに取り込めること（§9）。
3. **P1: Arena + generation handle**: §2.5の`NodeHandle`実装の妥当性検証。Arenaはほぼ全レイヤー（Layout/Paint/Invalidation/Materialization/Focus等）から参照される基盤であり、他の全機能実装に先立って早期に妥当性を確定させる。`ref` 返しのアクセスと「値コピー→再帰→`ref`を取り直して書き戻し」パターンが書きやすいか、配列の再確保で古い `ref` に書き込んだ場合を debug の検査で確実に検出できるかを確かめる。
4. **P1: OS Window**: C#→Win32→ウィンドウ生成→イベントループの最小疎通
5. **P1: Signal→Reactive→Invalidation→Layout**: §2.4.1の`LayoutRoots` worklist（LayoutRequest、`SelfDirty || SubtreeDirty`でのalgorithm実行、制約源の解決、pass中再invalidation）と§2.2.2のスケジューラ状態機械（Depth再構築、lazy Computedのpull、Effect内Signal.Setの次cycle）が正しく動作するかを含める
6. **P2: DisplayList→GPU**: C#→D3D11→三角形→角丸矩形（SDFシェーダー、§5.0の非一様角丸・ボーダー対応込み）の最小疎通、§5.0.1で確定した全体線形再構築+再利用バッファ方式と `MemoryMarshal.AsBytes` による転送で実施
7. **P2: Text**: string→BiDi→HarfBuzz→FreeType→グリフアトラス→GPU表示の最小疎通、§5.0.3のアトラス更新タイミングと§4.5の`.notdef`終端規則を含める
8. **P3: Scope lifecycle**: §2.5で注記したクロージャのアロケーションの実測（キャプチャするラムダと `static` ラムダの比較を含む）

**垂直スライス（vertical slice）方針**: スパイクのあと、最初の到達点は **Button / Text / Column だけでウィンドウに描画・クリックできること**。その次に ScrollView を足し、TODO アプリ相当にする。Flex/Grid/BiDi/IME/a11y/Linux を並行して広げない。これが動いた時点で骨格（Signal→Arena→Invalidation→DisplayList→GPU）が成立したと判断し、§10.4 の v0.2 以降へ進む。

**MoonBit 版（lunaria）での到達記録**: MoonBit 版では垂直スライスを V1〜V3 で閉じ、C0 で Core とシムを分離した。C# 版でも同じ到達点と判定基準（各段階4問 Yes）を使う。

| 段階 | MoonBit 版での到達内容（日付）                                                                                                                                                                         | 詳細                                                 |
| ---- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ---------------------------------------------------- |
| V1   | Column に Text と Button を載せ、FillRect + HarfBuzz グリフを同一 Present で出した。ボタン中心の画素は `0x3366CC`。Button のヒットで `clicks=1`。clean フレームの Present 回数は増えない（2026-09-11） | [#19](https://github.com/YUKIKEDA/lunaria/issues/19) |
| V2   | ScrollView を `ChangeKind.TransformProp` だけで動かした。子の `y` は 64 のまま、layout 回数は 1 のまま。clip 外だった Button は offset=40 のあと画素 `0x3366CC`（2026-09-11）                          | [#21](https://github.com/YUKIKEDA/lunaria/issues/21) |
| V3   | ヘッダ件数 + Add + ScrollView 内の項目 Button。Add×3 で `todos: 3`。item2 は `y=232` のまま、offset=64 のあとギャップ位置の画素が `0x3366CC`（2026-09-12）                                             | [#23](https://github.com/YUKIKEDA/lunaria/issues/23) |
| C0   | V3 の骨格を Core とシムに抽出。サンプルは `cmd/todo`。Core はシムを import しない（2026-09-12）                                                                                                        | [#25](https://github.com/YUKIKEDA/lunaria/issues/25) |

C# 版の C0 相当は、§2.9.1 の `XylemUI.Core` と `XylemUI.Platform.Windows` / `XylemUI.Rendering.D3D11` への分離、サンプル `samples/Todo` とする。上流のファイル単位の索引は [references.md](./references.md)。

**垂直スライスで意図的に実装しないものの明示**: 迷いなく最速でこの到達点に着くため、以下を垂直スライス時点では意図的に除外する。これらを削ってもアーキテクチャの骨格（Signal→Arena→Invalidation→DisplayList→GPU）の検証には影響しない。

- BiDi/RTL（LTR英語・日本語のみで検証する）
- SDF角丸矩形（まずは角丸なしの単色矩形で十分）
- IME候補ウィンドウ位置制御（まずは英数字入力＋OS任せのインラインIMEで済ませる）
- a11y同期（OS a11yブリッジはモックスタブに差し替える）

---

## 11. 受け入れ基準と実行モデル

### 11.1 Requirement と Acceptance Criteria の分離

**「Flutter級を目指す」という目標を、いつまで経っても達成判定できない曖昧な目標にしないため、要件（Requirement）と受け入れ基準（Acceptance Criteria）を分離する。** §1の要件一覧は「何を持つべきか」のみを列挙しているため、「どう検証できたら満たしたと言えるか」を別途定義する。全13カテゴリ全項目を今すぐ詳細化するのは本ドキュメントのスコープを超えるため、代表例のみ示し、残りは実装着手時の課題とする。

```text
Requirement: RTL/BiDi対応（§1-2, §4.2）
Acceptance:
  - Unicode公式BidiTest.txt / BidiCharacterTest.txtに100%適合（§8.13）
  - アラビア語・ヘブライ語の実サンプルテキストが正しい視覚順で表示される（golden image比較）
  - LTR/RTL混在UIでフォーカス移動・テキスト選択が破綻しない

Requirement: 性能（§1-9）
Acceptance: 下記11.3のフレーム予算・ベンチマークで定量的に検証する
```

### 11.2 Failure / Degradation ポリシーの一元化

個別に決めてきた縮退動作を一覧化する。散在させたままでは一貫性が失われるため、今後新しい縮退動作を追加する際もこの一覧に追記する運用とする。

| 状況                                      | 縮退動作                                                                                                           | 参照    |
| ----------------------------------------- | ------------------------------------------------------------------------------------------------------------------ | ------- |
| GPU利用不可                               | v1では非対応（将来的なソフトウェアレンダラ対応はDisplayListの原則§5.0により拡張可能）                              | §5.0    |
| フォント解決失敗                          | 同梱フォールバックフォントを使用                                                                                   | §4.5    |
| カラー絵文字フォーマット非対応（sbix等）  | モノクロ輪郭で表示                                                                                                 | §4.6    |
| Windows の TSF のスレッドの管理を作れない | 変換は OS の既定の IME の窓に任せ、確定した文字を `WM_CHAR` で受ける（行 P02b の形）                                 | §4.7    |
| a11y API利用不可                          | アプリの動作は継続（a11y機能のみ欠落）                                                                             | §6.2    |
| トレイ作成失敗（Wayland等）               | メインウィンドウ内メニュー項目に代替導線                                                                           | §8.6    |
| Grid の §3.3 の外の指定（`grid-template-areas`） | 型付きの API に口が無いので書けない。縮退は起きない                                                                | §3.3    |
| Pass2後の行幅再オーバーフロー             | Pass1へ戻らず、最大1回の緊急グラフェムブレーク。それでも溢れる場合は視覚的オーバーフロー（clipまたははみ出し描画） | §4.1    |
| OS コールバック内のマネージド例外         | `WndProc` 等の入口で捕捉し、診断ログを出して既定処理へ戻す。不変条件違反はクラッシュ・ファスト                     | §2.11.1 |
| Scope の cleanup が例外を投げた           | 残りの cleanup を最後まで実行し、まとめて `AggregateException` で報告する                                          | §2.3    |
| Mica 非対応（Windows 11 22H2 未満・他OS） | ウィンドウ背景をテーマの単色で塗る                                                                                 | §13.2   |
| 別ウィンドウのポップアップを作れない      | ウィンドウ内オーバーレイ（`OverlayPopupHost`）にフォールバック                                                     | §7.3    |
| システムUIフォントが見つからない          | OS のフォールバック（§4.5）で描き、どの OS のフォントにも無い文字は同梱フォントで描く                              | §13.2   |

### 11.3 性能受け入れ基準

**「フル再描画でも十分軽量」「120fpsで安定動作する」といった記述を設計上の前提として書いてきたが、実測していない主張は仮説として明示し、ベンチマークで検証する対象とする。** 以下はあくまで暫定的な目標値であり、§10.5のスパイクおよびその後の実装で実測・改訂する。

**指標の分離:** Presentはブロッキング・キューイング・compositor待ち・vsync待ちのいずれにもなりうる非決定的な処理であり、単純なCPU実行時間として扱えない。以下の4指標を分離する。CPU frame timeの範囲は「Input→GPU submission complete」までとし、GPU submitはその内訳の一部である。

| 指標                    | 意味                                                                                    |
| ----------------------- | --------------------------------------------------------------------------------------- |
| CPU frame time          | Input → GPU submission complete までのCPU処理時間（GPU submitを含む）                   |
| GPU execution time      | GPU側の実際の描画コマンド実行時間（CPU frame timeとは別軸、GPU submit後に非同期に進行） |
| Present latency         | Present呼び出しからcompositorに引き渡されるまでの時間（ブロッキング/キュー待ちを含む）  |
| Input-to-photon latency | ユーザー入力から実際に画面に反映されるまでの総遅延                                      |

**リフレッシュレート相対のAcceptance:** ディスプレイのリフレッシュレートに対してフレーム時間が収まっているかで判断する。p99は正式なAcceptance基準からは外し、p95とmissed-frame ratioの2つを正式基準とする。p99は診断用の補助指標としてのみ計測・記録する。

```text
60Hz環境:  CPU frame time p95 < 16.6ms, missed-frame ratio < 0.1%（p99は補助指標として記録）
120Hz環境: CPU frame time p95 < 8.33ms,  missed-frame ratio < 0.1%（p99は補助指標として記録）
```

最終 Acceptance は CPU budget・GPU budget・Input-to-photon budget の3段で判定する。CPU だけ 8.33ms 以内でも GPU 5ms + Present 3ms なら 120Hz に間に合わない。GPU / Present の数値目標は §10.5 の P0 スパイクの後、ロードマップの M1a で実測して確定した。Input-to-photon の数値目標は、行 R3 で 4 つのフレームワークを同じ場面で測ってから確定した（下の「Input-to-photon の目標」）。

**変化の無いウィンドウ（D16 の Grill でオーナーが決定、Issue #629）:** layout の要求も、描き直しの印も、ポップアップの根の変化も、動いているアニメーションも無いウィンドウは、フレームのコールバックを頼まず、表示リストを作らず、Draw も Present もしない。要件 9 の「バッテリー消費」の受け入れである。確かめ方は、変わらないフレームの Present の回数が 0 であること（§5.0「描画の段とフレームの駆動」の確かめ方）。ワット数の予算は持たない（§5.0.1）。

**Input-to-photon の目標（R3 の Grill でオーナーが決定、Issue #685）:** 下の「Input-to-photon の測り方」で、M1a の比べる場面のアプリ（800 × 600、1,000 個の矩形と 1 行の日本語）を 60 Hz で測り、Flutter・Avalonia・GPUI と比べた（`docs/benchmarks/r3-input.md`、各 3 回の中央値）。

| 場面 | XylemUI | Flutter | GPUI | Avalonia |
| --- | --- | --- | --- | --- |
| 静止の画面でキーを押す | 13.5〜16.6 ms | 17.2〜21.5 ms | 25.5〜25.7 ms | 27.3〜28.1 ms |
| アニメーション中にキーを押す | 26.3〜27.1 ms | 17.9〜28.1 ms | 25.1〜26.1 ms | 41.6〜42.5 ms |

- **静止の画面:** 中央値 1 リフレッシュ以下（60 Hz で 16.7 ms）、かつ 4 つの中で最も短い。今は満たしていて、悪くならないための守りとして置く
- **アニメーション中:** 3 回の中央値が、ほかの 3 つの最も良いもの以下（測った時点では Flutter の 20.0 ms）。M1a の起動の目標と同じく「比べた 3 つの最も良いものより良い」の形にした。キーの後の次の描き始めを待つ分が平均で半リフレッシュ（8.3 ms）あり、遅く描き始めることでそれを縮める
- **どちらも:** p95 が 2 リフレッシュ（33.3 ms）以下。測った時点のアニメーション中は 33.5〜34.6 ms で、わずかに超えていた。静止も、アプリの経路を測った回（Issue #683）の直の経路の 3 回のうち 1 回が 35.0 ms だった（ほかは 27.6・27.8 ms）。静止の目標を守りとして見るときも、p95 を見る
- **試す順:** 遅く描き始める（待機オブジェクトが鳴った後、次の合成の時刻から描く時間と余裕の分だけ前まで待ち、そこで入力を読んで描く）を先に作って測る。届かなければ `DXGI_PRESENT_ALLOW_TEARING` と同期の間隔 0 を試す。Composition Swapchain は Windows 11 でしか使えないので最後にする
  - 遅く描き始める形の試作（スパイク #687）で、アニメーション中の 3 回の中央値は 13.8〜14.6 ms、p95 は 20.9〜21.4 ms になり、目標に届いた。製品の形は §2.11「遅く描き始めるフレーム」。目標に届いたので、tearing と Composition Swapchain は試さない
- 角を別のウィンドウに覆われると、XylemUI のアニメーション中だけ中央値が 3〜4 ms、p95 が 11〜15 ms 長くなった。Present する時刻の話なので、試作と一緒に行 R3 で調べる、とした。遅く描き始める形でアニメーション中が目標に届いたので、行 R3 では調べずに閉じた（PR #699）。遅く描き始める形の後、覆われた場面は測っていない

**フレーム予算（120Hz環境の内訳、暫定値）:** コア処理・フレームワークオーバーヘッド・安全マージンを明示的に分離する。

```text
Core CPU budget:      6.0ms（内訳は以下、CPU frame timeの範囲＝Input→GPU submission complete）
  Input処理              < 0.5ms
  Reactive更新            < 0.5ms（§2.2.2のインクリメンタルスケジューラ含む）
  Invalidation伝播        < 0.3ms
  Materialization         < 0.3ms
  Layout                 < 2.0ms（DescendantLayout の O(depth) 伝播を含む。境界で停止）
  Text計測(キャッシュ命中時)   < 0.4ms
  DisplayList構築          < 1.0ms（§5.0.3のグリフアトラス更新含む、§5.0.1のSoAバッファ利用）
  GPU submit              < 1.0ms
Framework overhead:    1.0ms（.NET GCポーズ、ランタイムオーバーヘッド。NativeAOTのためJITは含まない。§10.5のP0スパイクで実測）
Safety margin:         1.33ms（OSスケジューラ、ドライバ、compositorの揺らぎ吸収）
合計:                  8.33ms（120Hz環境のCPU frame time予算）

別軸（CPU frame timeの外、非同期に進行）:
GPU execution time     計測対象（目標値は§10.5のP0スパイク後、ロードマップの M1a で設定）
Present latency        計測対象（同上）
Input-to-photon latency  入力を OS に注入してから、画面の変わったデスクトップの画像を DWM が Present するまでを直接測る（下の「Input-to-photon の測り方」）。
                         CPU frame time・GPU execution time・Present latency は、その内訳として測る
```

開発時の JIT 実行では、初回実行時の JIT コンパイルと Tiered Compilation による再コンパイルがフレーム時間に混入する。性能の受け入れ判定は必ず NativeAOT のリリースビルドで行う。

**追加すべき指標**: フレーム時間だけでなく、以下もFlutter/GPUI級を目指す上でのAcceptance Criteriaに含める。

- 起動時間（cold start latency）
- 実行ファイルのサイズ
- アイドル時CPU使用率・アイドル時メモリ（§2.11のEvent Loop Waiterの実効性を測る指標でもある）
- タイピングレイテンシ（キー入力→画面反映。測り方は下記）
- ポインタレイテンシ（マウス移動→カーソル/ホバー状態反映）
- スクロールレイテンシ（§3.4のMaterializationの実効性を測る指標でもある）
- 定常状態（入力なし・アニメーションのみ）でのフレームあたりのアロケーション量（目標 0 バイト、§5.0.1）

**検証すべきベンチマークシナリオ**

- 1,000ボタン、10,000グリフ、100画像の同時描画
- 10,000ノード / 100,000ノード（Materialization経由）のツリー
- 100,000件のSignal更新、1,000件のアニメーション、1,000件のイベントハンドラが同時に走る負荷
- 深い依存関係チェーン（Signal→Computed→Text→intrinsic size→親Layout→兄弟位置→HitTest→Paint→Damageのような長い連鎖、Fine-grained reactiveの実コスト検証）
- ウィンドウのライブリサイズ中の同期描画パス（§2.11.1）が実際にフレーム落ちなく追従するか
- 10,000件の日本語テキストノード、10,000件のアラビア語テキストノード（BiDi込み）
- **TextField+IME入力を独立ベンチマークとする**（テキストフィールドへのタイピング、カーソル点滅、選択ドラッグ、IME変換中の入力レイテンシ）
- ウィンドウリサイズ・スクロール・テーマ切り替え・a11yツリー更新それぞれの応答性

計測項目: CPU frame time/GPU execution time/Present latency/Input-to-photon latencyそれぞれのp95/p99/missed-frame ratio、フレームあたりのアロケーション量、GC発生頻度（世代別）とポーズ時間、起動時間、アイドル時CPU/メモリ。これらは§10.5のP0スパイク（GC+イベントループ）で最初に計測基盤を作る。Core 単体のマイクロベンチマーク（Scheduler・Layout・DisplayList 構築）は BenchmarkDotNet の `[MemoryDiagnoser]` でアロケーション量も含めて測る。

**サイズ・起動時間の数値は仮説:** 「単一の実行ファイルで約 15MB」「起動 10ms」「コールドスタート 30ms 未満」といった数値は、現時点では実測していない仮説である。D3D11 デバイスの作成だけで数十 ms かかる環境もあるため、目標値は、D3D11 とテキスト（S7・S8）が揃った後のロードマップの M1a で、NativeAOT のバイナリサイズと、D3D11 初期化・フォント読み込みを含む起動時間を実測してから確定する（S1 で測ったのは空ウィンドウの exe サイズ約 1.4 MB だけ）。それまで対外的な説明にも数値は使わない。

**タイピングレイテンシの測り方:** CI では「入力イベントを注入してから、そのフレームの Present を発行するまで」をソフトウェアで測り、代理指標として記録する。

**Input-to-photon の測り方（R3 の Grill でオーナーが決定、Issue #667）:** CI のランナーには画面が無いので、実機で `benchmarks/XylemUI.E2E` が測る。

- **送る:** `SendInput` でスペースのキーを OS に注入する。OS の入力のキューを通るので、4 つのフレームワークが同じ条件になる。`SendInput` は前面のウィンドウに届くため、送る直前に毎回、前面のウィンドウが測るアプリのものかを確かめ、違えば送らずに止める
- **読む:** アプリは、キーを押されるたびに目印の矩形（起動の測定と同じもの）の色を切り替える。Desktop Duplication で、目印の画素が新しい色になった最初のデスクトップの画像を DWM が Present した時刻（`LastPresentTime`）を読み、`SendInput` を呼ぶ直前の QPC からの時間とする。起動の測定と同じ定義で、パネルが画素を出すのはその次のリフレッシュである
- **場面:** 何も動いていない画面と、1,000 個の矩形が動いている画面の 2 つ。ほかのウィンドウが一部を覆ったときも測る（覆われたウィンドウは DWM の合成になる。`docs/benchmarks/r3-latency.md`）。押す間隔は 100 ms に 0〜16.7 ms の乱数を足し、リフレッシュの中のどこで押しても均等にする。ウィンドウは選んだモニタの上の最前面に置く
- **複製する出力:** Desktop Duplication は、測るウィンドウがあるモニタの出力を名前で選んで複製する。アダプタの最初の出力がそのモニタとは限らない（測る機械では、最初の出力が主ディスプレイの仮想モニタで、ウィンドウは 60 Hz のパネルにある）
- **照らし合わせ:** PresentMon の入力から表示までの列と、表示方式（`PresentMode`）を、同じ回で記録する。画面の複製が測るウィンドウを合成に落とすなら、Desktop Duplication の値はその分だけ長くなる。測る機械では、60 Hz のパネルを 6 秒複製している間も、`frames` は MPO（`Hardware Composed: Independent Flip`）のまま、表示まで 16.4〜16.5 ms だった（2 回、PR #668 のレビューで確かめた）。表示方式が合成に変わる機械では、PresentMon の列を主の値にし、その機械の記録に書く
- **比べる:** Avalonia・Flutter・GPUI の同じ場面のアプリ（`benchmarks/compare/`）を、同じ方法で測る

パネルの走査と画素の応答の時間は含まないので、ハイスピードカメラ等で画面の変化を捉える Dan Luu 式の計測は、その差を見るためにリリース前に実機で手動で行う。

**M1 の測り方（M1 の Grill でオーナーが決定）:** M1 を、今のコードで測れるもの（M1a）と、部品が要るシナリオ（M1b、V3 の後）に分ける。計測は `benchmarks/XylemUI.E2E`（NativeAOT。シナリオを名前で選び、結果を JSON で出す）に置き、基準値を `docs/benchmarks/m1-baseline.md` にコミットとコマンドと一緒に記録する。GPU execution time は D3D11 のタイムスタンプのクエリ（`TIMESTAMP_DISJOINT` と描画の前後の `TIMESTAMP`、数フレーム後に待たずに読む）で、Present latency は `IDXGISwapChain::GetFrameStatistics` の `SyncQPCTime` で測り、1 回は PresentMon（ETW）で照らし合わせる（M1a で一致した: 中央値 37.48 / 37.477 ms）。アイドルは最初の画面の後の 10 秒の CPU 時間・ワーキングセット・プライベートメモリ。**M1a で変えた測り方:** 他のフレームワークと同じ方法で比べるため、起動・アイドル・フレームはプロセスの外から測る（`XylemUI.E2E external`）。起動は、起動役がプロセスを作る直前から、アプリのウィンドウの合成済みの中身（`PrintWindow`）に場面の目印の矩形が出るまで（10 ラウンド、フレームワークを交互に）。管理者でない PresentMon は、遅れて知ったプロセスの最初の Present を取りこぼすので、起動には使わない。フレームは、ウィンドウを最前面にしたアプリを起動の 2 秒後から PresentMon でプロセス id を指定して 10 秒。Avalonia の既定の合成（Windows.UI.Composition）の Present は PresentMon に記録されないので、フレームだけは合成を変えた変種で測る。目標値は、Avalonia（NativeAOT）・Flutter（Windows のリリース）・GPUI で同じ内容のアプリ（1,000 個の矩形と 1 行の日本語テキスト）を作り、同じ機械で測った表から提案して決める（公開されている数字は機械も測り方も違うので使わない）。

**M1a の目標値（M1a の Grill でオーナーが決定、レビューの後に決め直した）:** 基準値と比べた表は `docs/benchmarks/m1-baseline.md`（同じ機械、10 ラウンド交互、中央値）。目標は、その場面のアプリ（800 × 600、1,000 個の矩形と 1 行の日本語）について次のとおり。起動・サイズ・メモリは「比べた 3 つの最も良いものより良い」が主の目標で、数値は目安（起動の大部分はドライバに依存する `D3D11CreateDevice` で、ドライバや OS の更新で動くため）。

| 指標 | 目標 | M1a の XylemUI | 比べた 3 つ（Avalonia / Flutter / GPUI） |
| --- | --- | --- | --- |
| 起動（下の定義） | 3 つの最も速いものより速い。目安は中央値 250 ms 以下 | 227 ms | 288 / 357 / 465 ms |
| 配布物のサイズ | 3 つの最も小さいものより小さい。目安は 5 MB 以下（部品が揃った後は G1 で決め直す） | 4.1 MB | 34.6 / 20.3 / 6.1 MB |
| アイドルのプライベートメモリ | 3 つの最も小さいものより小さい。目安は 64 MB 以下 | 57.1 MB（T2 で ClearType にして 59.0〜59.4 MB） | 81.3 / 90.0 / 75.6 MB |
| アイドルの CPU（10 秒） | 計測の分解能（15.6 ms）未満 | 0 ms | 0 / 16 / 23 ms |
| Present から表示まで | 中央値 1 リフレッシュ以下、p95 2 リフレッシュ以下（60 Hz で 16.7 / 33.3 ms） | 31.6 / 37.3 ms（未達、行 R3。46 ms 間隔で描いても 23.4 ms） | 14.6 / 12.6 / 30.9 ms |
| missed-frame ratio | 0.1 % 未満（上の受け入れ基準のまま） | PresentMon で 10 秒に 2.0 回（0.3 %、未達、行 R3） | 189 / 28 / 0 回 |
| GPU execution time | 予算は M1b で決める。判定は PresentMon の `MsGPUBusy`（下の定義） | 0.7 ms | 1.2 / 0.9 / 1.1 ms |
| CPU frame time | 上の予算のまま（120 Hz で p95 8.33 ms 未満）。判定は部品の揃う M1b | p95 0.22〜0.26 ms | — |

**起動の定義（M1a のレビューの後にオーナーが決定）:** 起動役がプロセスを作る直前から、中身を含むデスクトップの画像を合成器（DWM）が Present するまで（Desktop Duplication の `LastPresentTime`）。画面に出るのはその次のリフレッシュで、同じ実行で比べると、アプリのフレーム統計が報告するリフレッシュより 5〜13 ms 前だった。DWM はどのフレームワークにも共通なので、同じ物差しで比べられる。

**GPU execution time の定義（M1a のレビューの後にオーナーが決定）:** PresentMon の `MsGPUBusy`（そのフレームが GPU を実際に使った時間）で判定する。アプリの中のタイムスタンプのクエリ（アトラスのアップロードから描画の命令の終わりまでの経過時間）は、レンダラの中の内訳に使う。クエリは Present まわりの GPU の仕事を含まず（軽い場面でクエリ 0.09 ms、`MsGPUBusy` 0.63 ms）、間に GPU が他の仕事をした時間を含む（重い場面でクエリ 83 ms、`MsGPUBusy` 67 ms）。

テキスト込みのリサイズ（10,101 個のテキストの葉）は、幅を覚えた葉で 2.0〜2.3 ms、毎回シェーピングすると 25 ms だった。Layout の予算（120 Hz で 2.0 ms）は変えず、テキストの計測のキャッシュ（§3.2 の `ShapedTextCache`）を作る行 V1a で、キャッシュが当たったときのリサイズを 2.0 ms 以下にする。測るのは、計測関数で代わりをした葉ではなく、本物の文字の葉（§3.2「文字の葉」）である。アトラスの上限で断られたグリフは要求のたびに 6.4 µs かけてラスタライズし直されるので、断ったグリフの箱の大きさをそのフレームの間だけ覚え、同じフレームの次の要求はラスタライズせずに断る（行 T5）。依存を読む順が交互に変わる Effect は同じ順の 1.4〜1.7 倍（連鎖 100 で `Set` 1 回 9〜11 µs）で、Reactive の予算に対して十分小さいので直さない。

**CI のゲート方針:** PR を失敗させるのは**正しさのテスト（§12.1 の全層）と Zero-Alloc ゲート**だけとする。時間を測るベンチマーク（10k Rows・タイピングレイテンシ・Jank 率・起動時間）は共有 CI ランナーの揺れが大きいため、結果を記録して推移を追うだけにし、PR は失敗させない。

**Zero-Alloc ゲート:** `XylemUI.Testing` の `PerformanceAssert.DoesNotAllocate` が、ウォームアップ（N フレーム）の後の区間で `GC.GetAllocatedBytesForCurrentThread()` の差分が 0 であることを検査する。1バイトでも確保されたら失敗する。慣らしの 1 区間の後に 10 区間を測り、失敗したときは区間ごとのバイト数・JIT したメソッドの数・GC の回数を書く（テストの中の `SteadyStateAllocation` の測り方を移す）。テストのランナーには頼らず、自前の例外を投げる。利用者のテストのプロジェクトでは並行 GC を切れず、背景の GC が区間に重なると最大約 8 KB を数える（#332）ので、区間の前後で `GC.GetGCMemoryInfo(GCKind.Background).Index` が変わった区間と、区間の中で第 2 世代の GC が始まった区間はやり直す（最大 3 回）。最初の区間の前と各区間の後に、ブロックする第 2 世代の GC を 1 回回し、走っている背景の GC を終わらせてから番号を読む。背景の GC は区間の前に始まって区間の中で mark を終えることがあり、そのとき `Index` は区間の後で変わるので、番号だけでは重なりを見逃す（並行 GC のままの Core のテストで、8 回に 2 回、1 つの区間が 5〜8 KB を数えた。Issue #460）。区間の前の GC の直後に始まり、区間の後に終わる背景の GC は、区間の後の GC が終わりを待つので見逃さない（CI の Windows で、重なりの見えないまま 1 つの区間が 7,912 バイトを数えた。Issue #526）。やり直した区間は、すべての回のうち最も少ないバイト数で判定する。定常状態のコードは毎回同じだけ確保し、重なりはバイトを足すだけなので、0 バイトの回があればコードは確保していない（Issue #526）。3 回やり直しても重なった区間のバイト数は、失敗の一覧に「背景の GC が毎回重なった」と添えて書く。どの区間も 0 バイトなら、重なっていても通す。重なりは数えるバイトを増やすだけで、0 バイトを作らないためである（Issue #460）。リポジトリのテストも利用者と同じ条件で動かし、並行 GC を切る設定を外す（P02a の Grill、Issue #456）。対象は次の5シナリオ。ノードの生成・テキストの変更・リストの更新は確保が避けられないため対象外とする。

1. アイドル（再描画なし）
2. ホバーの出入り（疑似状態の切り替え、§2.13）
3. カーソルの点滅
4. スクロール（`TransformProp` のみ、§3.4.1）
5. アニメーション1本の再生

**version propagation cost**: `NodeVersions.DescendantLayout`の親方向伝播は1回のrect変化につきO(depth)で、Layout Boundaryで止まる。10万ノードでもGUIツリーの深さは通常数十以下なので、このコストは上表のLayout予算に含める。伝播をキャッシュキーから外すかは、行 L12 の実験で決める（D3 の Grill、Issue #441）。比べた 4 つ（Flutter・Avalonia・Taffy・GPUI）は子孫の版を持たず、汚れの印だけで足りる（Taffy 0.13.0 の `mark_dirty`、`src/tree/taffy_tree.rs` 877〜898 行目）。L12 は、鍵から外して Debug の確かめとして残し、無作為のテスト・Taffy の XML のテスト・ミュータントで、増分の結果が全部し直しと同じかを確かめる。同じなら外す。誤って当たる場面が出たら、大きさと位置の 2 つの版に分け、同じ回で既に上げた祖先で歩くのを止める。

### 11.4 Requirement / Acceptance Criteria の管理表化とv1.0終了条件

**§11.1でRequirementとAcceptance Criteriaを分離したが、さらにPhase・Priority・Benchmark・Statusを加えた管理表形式にすると、設計書がそのまま開発管理表として機能する。** 全13カテゴリ全項目を今すぐこの形式で埋めるのはスコープが大きいため、代表例のみ示し、実装着手時に埋めていく運用とする。

| Requirement    | Acceptance                                          | Phase | Priority |
| -------------- | --------------------------------------------------- | ----- | -------- |
| Text rendering | Latin/CJK の golden test 通過                       | Core  | P0       |
| BiDi / Arabic  | Unicode公式テスト100%（§8.13）と Arabic golden test | v0.3  | P1       |
| Virtualization | 10万件、60fpsスクロール（§11.3のシナリオ）          | v0.2  | P1       |
| IME(日本語)    | JP IME composition test通過                         | v0.2  | P1       |
| a11y           | NVDA/VoiceOver/AT-SPI経由の読み上げ確認             | v0.2  | P1       |
| GPU            | 1,000ボタンベンチマーク（§11.3）                    | Core  | P0       |

**v1.0の終了条件の明示**: 「v1.0 = Flutter/Avalonia/GPUI級」という定義のままでは事実上終了条件が存在しない。§10.4の段階的実装順序における「v1.0」を、以下の個別条件を満たした状態と定義し直す。

**Accessibility要件とスコープ**: §4.4.1で、a11y の情報（`AccessibilityInfo`）はノードの上（`UiTree` の表）に書き、そこから別の a11y の木を作ると決定している。**v1.0 の終了条件は、ノードの上の情報（`AccessibilityInfo`）から作る a11y の木（複数UiNodeの集約・decorative node・virtualized itemのsemantics等を扱う）による a11y 対応とする（D3 の Grill、Issue #441、行 P02g）。**

```text
- Core API freeze（§8で決定した公開APIが破壊的変更なしに安定。公開 API は PublicApiAnalyzers で追跡する）
- Windows production readiness（§10.5スパイク+実機QA通過）
- macOS production readiness（同上）
- Linux production readiness（Wayland/X11双方、§6.1.1）
- Accessibility (v1.0範囲): §4.4.1のノードの上のAccessibilityInfoから作るa11yの木がOS a11y API
  (UIA/NSAccessibility/AT-SPI)と連携し、上表のAcceptanceを満たす。
  仮想化リストではActiveなmaterialize済みノードだけをノードとして載せ、項目の数と位置を報告する（§3.4.2）。
  v1 の対象 control は Button / Text / TextField / Checkbox / Slider / List / Dialog（§4.4.1）。
  merged semantics・decorative node も扱う
- IME（日本語 IME。§4.7 の文字の入力の相手を通して、変換中の文字を欄の中に描く。Windows は TSF で、周辺の文字と再変換は IME が文書の口から読む）
- Performance（§11.3の全ベンチマークシナリオがAcceptance内に収まる）
- NativeAOT（3プラットフォームとも trim / AOT 警告ゼロでリリースビルドが成立する）
- ポップアップ（3 つの OS とも別ウィンドウ実装が既定として動く、§7.3）
- Gallery（§13.3 の全ページが3プラットフォームで動き、Gallery の E2E と Zero-Alloc ゲートが CI で通る）
```

**Vision と Engineering Requirement:** 「Flutter/Avalonia/GPUI級」は Vision として残す。工学的な受け入れ基準は§11.3・§11.4の表で切る。

### 11.5 6つのライフサイクル契約

「Reactive→Invalidation→Materialization→Layout→Paint→DisplayList→Renderer→Present」について、dirty・所有・clear・再構築範囲を横断して固定する。

1. **Node lifecycle**: create → mount → update → unmount → dispose（§2.5のアリーナ、§2.7のShow/For revival semantics）
2. **Dirty lifecycle**: clean → dirty → processing → re-dirty → clear。`SelfDirty`/`SubtreeDirty`の意味と、`SubtreeDirty.Layout`でも親のlayout algorithmを実行する契約は§2.4.1。pass中の再invalidationはフラグの差し引きとLayoutRootsのworklistで扱う。
3. **Frame lifecycle**: OS event → input（直近 HitTestList）→ reactive(batch, §2.2.2) → invalidation → materialization → layout → paint（DisplayList+HitTestList）→ render(§5.0.3のアトラス同期含む) → present
4. **Resource lifecycle**: CPU論理参照（`CpuRefCount`）とGPU in-flight参照（`GpuRefCount` + `IGpuSync`）は別（§5.0.2）。Destroyは両方ゼロのときのみ。FrameResource は GPU 完了後に再利用（§5.0.1）。OS に渡すオブジェクト参照は§2.12のハンドルテーブル、購読は§2.5のScopeArena。ファイナライザは後始末に使わない。
5. **Identity lifecycle**: NodeHandle（§2.5） → ItemKey（§3.4） → NodeId → Focus identity（§7.2のFocusScope） → A11y identity（§4.4.1）
6. **Threading model**: UIスレッド・ワーカースレッド・GPUスレッド/キュー・ネイティブコールバック・非同期I/Oの関係。§2.12で「Core engine の型は UI スレッドでのみ操作する」（§11.6 Invariant 8）と固定した。ワーカーからは `IUiDispatcher` / `SynchronizationContext` 経由でのみ UI スレッドへ戻る。GPUキューとの関係の詳細は§10.5のP0スパイクの結果を待つ。

### 11.5.1 状態遷移表：Node lifecycle / Frame lifecycle

**§11.5のNode lifecycleとFrame lifecycleについて、実コードに落とし込むための厳密な状態遷移表を示す。**

| 現状態      | トリガー                                                    | 遷移先     | 実行される副作用                                                                      |
| ----------- | ----------------------------------------------------------- | ---------- | ------------------------------------------------------------------------------------- |
| `Unmounted` | `Show`/`For`で条件合致                                      | `Mounted`  | Scope生成、Signal購読開始、`MarkDirty(Layout)`                                        |
| `Mounted`   | Signal更新                                                  | `Dirty`    | `Invalidate`→`MarkDirty`伝播（§2.4）、`LayoutRoots`登録                               |
| `Dirty`     | Materialization / Text パイプライン完了後に `RunLayoutPass` | `Clean`    | サイズ・位置確定、`Versions.Layout`更新（下記11.5.2）、DisplayList再構築キューへ      |
| `Mounted`   | `Show`条件false（`motion`あり）                             | `Exiting`  | スコープの一時停止（`Scope.Pause`、§2.14）、描画状態のフリーズ、アニメーション登録（§2.7） |
| `Exiting`   | `motion` の退場の終了                                       | `Disposed` | アリーナ解放、generationインクリメント（§2.5）、Externalリソース破棄（§2.7の3層方針） |
| `Exiting`   | 条件がtrueに復帰                                            | `Mounted`  | スコープの再開（`Scope.Resume`）、出ている度合いを今の値から 1 へ、`MarkDirty(Paint)` |

`Exiting` の 3 行は、`Show` の `motion`（§2.14、§8.1）を入れる行 AN1 のもので、V3 の `Show` と `For` には無い。V3 では、`Show` の条件が false になったときも、`For` が行を消すときも、`Mounted` からすぐ `Disposed` になる（V3 の Grill、Issue #363）。

Frame lifecycleは§2.10のフレーム実行サイクル図（シーケンス図）が状態遷移表に相当する。両者は`UiNode`の状態と`UiTree`全体の処理サイクルという異なる粒度の遷移であり、Node lifecycleの`Dirty→Clean`遷移がFrame lifecycleの`invalidation→layout`区間の中で発生する、という関係にある。

### 11.5.2 NodeVersions：横断的なキャッシュ無効化の統一

**§2.4で導入した`LayoutCacheKey`は、実はレイアウトに限らずPaint・Text・Semanticsのキャッシュ妥当性判定にも同じ考え方が使える。** サブシステムごとにバージョン番号を持たせ、Reactive Invalidation（何が変わったか）とキャッシュ無効化（何を再計算すべきか）の対応を統一的に扱う。

```csharp
internal struct NodeVersions
{
    public ulong LayoutStyle;       // LayoutStyle が変わったとき。LayoutCacheKey が参照
    public ulong Layout;            // このノード自身の最終rectが実際に変わったとき（再実行しただけでもrectが同じなら増やさない）
    public ulong DescendantLayout;  // 子孫のいずれかのrectが実際に変わったとき。境界まで親へ伝播
    public ulong Paint;             // 描画の状態（`NodeVisual` と文字の色、§5.0）の変化
    public ulong Text;              // このノードでMeasureTextを再実行したとき
    public ulong Semantics;         // このノードのAccessibilityInfoが変わったとき
    public ulong Children;          // 子の追加/削除/並び替え（identity/order）のとき
}
```

| Version            | increment条件                                                             |
| ------------------ | ------------------------------------------------------------------------- |
| `LayoutStyle`      | このノードの LayoutStyle が変化。色などの描画の状態だけでは増やさない |
| `Layout`           | このノードの最終rectが前回と異なる値に確定                                |
| `DescendantLayout` | 子孫のrectが実際に変化。親へO(depth)伝播しLayout Boundaryで停止           |
| `Paint`            | 描画の状態の変化（`UiTree` の描画の状態の setter、§5.0「描画の段とフレームの駆動」） |
| `Text`             | このノードの`MeasureText`を再実行                                         |
| `Semantics`        | このノードのAccessibilityInfoが変化                                       |
| `Children`         | 子の追加・削除・並び替え                                                  |

`LayoutCacheKey`は`LayoutStyle` / `Children` / `DescendantLayout` / `AvailableSpace`を使う。`Layout`（自身のrect）はPaintやヒットテスト側の差分判定用。`DescendantLayout`は子孫rect変化の伝播用。分けるか外すかは、行 L12 で決める（D3 の Grill）。

## 11.6 Architectural Invariants

**本ドキュメントの各章は個別の設計判断として妥当だが、それらを貫く不変条件を明文化する。** 以下は実装時に「このコードはどの層に置くべきか」「この操作は許可されるか」を判断するための不変条件であり、今後の実装・レビューはこれらに違反しないことを前提とする。

```text
Invariant 1  UiNodeは親Nodeを所有しない（NodeHandle経由の弱い参照のみ、§2.5）
Invariant 2  NodeHandleは必ずgenerationを含む（§2.5のSlotMapパターン）
Invariant 3  Reactive graph（Signalの依存関係）はUiTreeを所有しない（§2.8）
Invariant 4  ScopeはReactive dependency graphとは独立する（§2.8、§2.5のScopeArena分離）
Invariant 5  Layout pass（§2.4.1/§3.2）はPaintを直接実行しない。Signal の読み書きもしない
Invariant 6  Paint pass（§5.0）はLayoutの結果を変更しない（読み取り専用）
Invariant 7  Render pass（§5.0.1のGPU submit以降）はSignalを変更しない
Invariant 8  OS側はマネージドオブジェクトのアドレスを保持しない（世代付き整数IDのみ、§2.12）。
             Core engine の型は UI スレッドでのみ操作する
Invariant 9  GPUバックエンド（§5.2）はUiNodeを直接参照しない。DisplayList（§5.0）を介してのみ描画する
Invariant 10 PlatformバックエンドはCore engine型（UiNode, UiTree, Signal等）を直接変更しない。
             OS入力・通知はUiMessage等の公開メッセージ/APIを経由してのみCoreへ伝達される
Invariant 11 Windows同期リサイズでは、RTV/DSV解放 → ResizeBuffers → ビュー再生成の後にのみ描画する（§2.11.1）
Invariant 12 アリーナ要素への ref は、スロット確保を伴う処理をまたいで保持しない（§2.5）。ノードを生成しない pass は ForbidAllocation の中で走る
Invariant 13 マネージド例外は [UnmanagedCallersOnly] の境界を越えてネイティブ側へ伝播させない（§2.11.1）
Invariant 14 疑似状態の変化はレイアウトを無効化しない（PaintStyle は Paint 系のプロパティしか持たない、§2.13）
Invariant 15 フレームワーク内の時刻とタイマーは TimeProvider 経由でのみ得る（§12.2）
```

Invariant 9 / 10 はアセンブリ構成（§2.9.1）でも担保する。Core の型は `internal` であり、Platform / Rendering のアセンブリからは参照できない。ただし今は `InternalsVisibleTo` で見せており（§2.9.1「今の形」）、行 PL1 の契約（§6.0）も同じ形である。窓の核（`WindowCore`）は Core にあり、ホストは木を読むだけで、Core の型を変えるのは窓の核である。境界は行 C0 で決める。

これらの不変条件は、実装フェーズで新しいコードを書く際に「どの層に置くべきか」の判断基準として機能する。違反が疑われる設計変更は、変更前にこの一覧との整合性を確認する。

---

## 12. テスト基盤（XylemUI.Testing）

ヘッドレスのアプリホスト・仮想クロック・入力の注入・スクリーンショットを、別パッケージ `XylemUI.Testing` として公開する。フレームワーク自身のテスト、アプリ開発者のテスト、AI エージェントによる生成と自己評価（§0）は、すべて同じ API を使う。製品のバイナリ（`XylemUI.Core`）には含めない。

**作る行:** 操作の土台（`HeadlessApp`、仮想の時計と `PumpAndSettle`、ポインタ・キーボード・フォーカスの注入、`Find` / `FindAll`、`AssertNoLeakedScopes`、`PerformanceAssert.DoesNotAllocate`、テスト用のフォント）は行 P02a、描画の土台（PNG、`SaveScreenshotAsync`、ゴールデン比較は `XylemUI.Testing` に、ウィンドウなしの WARP の描画と読み戻しは別のパッケージ `XylemUI.Testing.D3D11` に置き、`HeadlessOptions.Renderer` で差し込む、§12.3「差し込み」）は行 P02a2 で作る。テスト用のフォントは、`HeadlessApp` がどの OS でも文字を測れるように P02a に入れた。`XylemUI.Testing` は Windows だけの DirectWrite のフォント解決に頼れない（P02a の実装の前のオーナーの決定、Issue #460）。ほかの行の土台が要るものは、その行で足す。`app.Ime` は P02c（`ITextInputClient`、§4.7）、文字の入力の `app.Keyboard.Type` は P02b（`TextInputEvent`）、アクセシブル名での検索は P02g（§4.4）、アニメーションを待つことは AN1 である（P02a の Grill、Issue #456）。

**Core との関係:** `XylemUI.Testing` は Core と同じ版で出し、`InternalsVisibleTo` で Core の internal（`WindowInput`、`PointerInput`、`KeyInput`、`UiTree`、`WindowFrames`）を使う。これらを公開すると、Platform との間の内部の型が公開の API になるためである。テストのための公開の口を Core に置かない（`D3D11Renderer.ReadPixel` は S7 でサンプルの検査のために公開したが、P02a2 で公開の API から外す。ウィンドウなしの読み戻しは `XylemUI.Testing.D3D11` が持ち、レンダラのテストは internal の読み戻しを使う（§12.3「差し込み」）。HelloWindow の自己検査はテストへ移す）。`HeadlessApp` は、本物の窓と同じ窓の核（`WindowCore`、Core の internal）を使う（行 PL1、§6.0）。根の値（ロケール、テーマ）、`Mount`、最初のフレーム、閉じた時の後始末は、2 つのホストで同じコードになる。

### 12.1 テストピラミッド（5層）

| 層                              | 内容                                                            | 実行するOS                  | プロジェクト              |
| ------------------------------- | --------------------------------------------------------------- | --------------------------- | ------------------------- |
| 1. Unicode 適合性               | UAX#9 / #14 / #29 の公式テストデータ（§8.13）                   | 全OS                        | `XylemUI.Text.Tests`      |
| 2. Core の単体テスト            | Reactive・Invalidation・Layout・Focus をレンダラなしで検証      | 全OS                        | `XylemUI.Core.Tests`      |
| 3. DisplayList スナップショット | `BuildDisplayList` の結果をテキストに直して比較。GPU を使わない | 全OS                        | `XylemUI.Core.Tests`      |
| 4. 画素のゴールデン画像         | WARP で描画して読み戻し、許容差つきで比較                       | Windows（v0.4 で Linux も） | `XylemUI.Rendering.D3D11.Tests`（今は画素を CPU の基準と比べる。ゴールデンの画像は第 5 層の Counter と Todo の 2 枚から始め、この層に置くゴールデンは描く語彙を足す行で足す） |
| 5. E2E                          | アプリを丸ごと `HeadlessApp` で動かす。今は Counter と Todo、G1 から Gallery（§13.3） | Windows（文字を整形する HarfBuzz を P04 / P06 まで Windows 向けにしか作らない） | `XylemUI.Desktop.Tests`（G1 で `XylemUI.Gallery.Tests` を足す） |

この 5 層のほかに、OS の API を直接確かめる `XylemUI.Platform.Windows.Tests`（本物のウィンドウを使うテストはここに置く）と、見た目のない部品の `XylemUI.Primitives.Tests` がある。

画素を使わずに検証できることは第3層で検証し、第4層は最小限にする。第3層は GPU にもフォントのラスタライズ結果にも依存しないため、全OSの CI で同じ結果になる。

### 12.2 仮想クロックと PumpAndSettle

フレームワーク内の時刻・タイマー・アニメーションの経過時間は、すべて .NET 標準の `TimeProvider` 経由で得る（§11.6 Invariant 15）。`DateTime.Now`・`Stopwatch`・`Task.Delay` の直接使用は Core では禁止する（アナライザで検出する）。テストでは `TimeProvider` を仮想クロック（`XylemUI.Testing` の `TestTime`。タイマー（`CreateTimer`）も持つ自前の実装で、テストの中にあった 4 つの写しを置き換える。Flutter の `fake_async`（`flutter_test` 3.47.8 の `pubspec.yaml` 28 行目）、GPUI の `TestScheduler`（zed v1.25.3 の `crates/scheduler/src/test_scheduler.rs`）も自前）に差し替え、`IFrameScheduler`（§2.11）もテスト用の実装に差し替える。実時間は一切進まない。フレームの時刻（§2.11）も `TimeProvider` から読むので、慣性の位置は、テストが進めた仮想の時間で決まる。

`PumpAndSettle()` は、次の4つがすべて空になるまで、仮想時間を進めながらフレームを離散的に回し続ける。

1. 予約済みのフレーム（`IFrameScheduler.RequestFrame`）
2. 実行中のアニメーション（ウィンドウのアニメーションの一覧、§2.14）
3. UI キュー（`UiMessage` と `SynchronizationContext` に積まれた `await` の継続、§2.12）
4. 予約済みのタイマー

`Task.Run` 等でスレッドプールに投げた処理は待たない。フレームワークの管理下にないためである。テストで待つ必要がある場合は、その `Task` をテストコードから明示的に `await` してから `PumpAndSettle()` を呼ぶ。無限アニメーション等で静止しない場合に備えて、反復の上限（既定 1,000 回、`HeadlessOptions.MaxIterations`。フレームもタイマーも 1 回と数える）を超えたら失敗させる。

**1 回の反復（P02a の Grill、Issue #456）:** UI キューを空にする。予約したフレームがあれば、時計を 1 フレーム分（`HeadlessOptions.FrameInterval`、既定 1/60 秒）進めて 1 フレーム回す。無ければ、次のタイマーの時刻まで時計を飛ばしてそのタイマーを動かす（GPUI の `advance_clock_to_next_timer` と同じ。zed v1.25.3 の `crates/scheduler/src/test_scheduler.rs` 442〜449 行目）。どちらも無く UI キューも空なら静止とする。上限を超えたら `InvalidOperationException` を投げ、残っている待ちの種類を書く。時間を決めて進める `Pump(TimeSpan)` も出す（Flutter の `pump(duration)`、`flutter_test` 3.47.8 の `lib/src/binding.dart` 2249〜2265 行目）。

**終わりの検査:** `DisposeAsync` のとき、予約したフレームかタイマーが残っていればテストを失敗させる（Flutter の「A Timer is still pending」と同じ。`lib/src/binding.dart` 2543 行目）。止め忘れたタイマーは、別のテストの時計を動かすためである。点滅するキャレットはタイマーを持ち続けるので、`HeadlessApp` の既定では点滅させない（`HeadlessOptions.CaretBlink`、§4.9）。無限に繰り返すアニメーションの画像もタイマーを持ち続けるので、既定では再生せず、最初のフレームを出す（`HeadlessOptions.ImageAnimation`、既定は false、§5.0.4「アニメーション」の「ヘッドレス」、行 IM1 の 3c）。

**隠した窓（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）:** `SetVisible(false)`（§12.4）の後は、フレームを頼んでも予約されない。隠す前に予約されていたフレームは、次の反復で回り、何もせずに戻る。遷移の途中で隠すと、アニメーションの一覧（上の 2 つ目）は空にならない。`PumpAndSettle` は、一覧を、それが予約するフレームを通して見ているので、隠した窓では一覧が残っていても静止とする。予約したフレームもタイマーも残らないので、終わりの検査も通る。`SetVisible(true)` で、覚えていたフレームが予約され、次の `PumpAndSettle` が一覧を空になるまで回す。

```csharp
await using var app = await HeadlessApp.StartAsync(() => Counter());

app.Pointer.Click(app.Find("+1"));
app.PumpAndSettle();

Assert.Single(app.FindAll("clicks: 1"));   // 文字で探す（§12.5「鍵」）
```

### 12.3 ヘッドレス描画と PNG 出力

**方式（行 P02a2）:** Core〜v0.3 の間、画素を出すヘッドレス描画は **Windows の D3D11 WARP**（Microsoft 純正のソフトウェアラスタライザ）に限る。OS のウィンドウもスワップチェーンも作らず、オフスクリーンのレンダーターゲットに描いて CPU へ読み戻す。

**差し込み（P02a2 の Grill、Issue #464）:** 描画は別のパッケージ `XylemUI.Testing.D3D11`（`net10.0-windows`）から差し込む。`HeadlessOptions.Renderer` にそのレンダラを渡したアプリだけが画素を出し、渡さないアプリは描かずに動く（§12.4「土台」）。`XylemUI.Testing` は `net10.0` のままで、Windows の依存を持たない。GPUI のヘッドレスもレンダラを外から渡し（zed v1.25.3 の `crates/gpui/src/app/headless_app_context.rs` 1〜37 行目）、Avalonia 12.1.4 も、描く仕組みを別のパッケージから差し込む（`UseHeadlessDrawing` を切って Avalonia.Skia で描く、`src/Headless/Avalonia.Headless/AvaloniaHeadlessPlatform.cs` 110〜115 行目）。差し込む型は、`XylemUI.Testing` の公開の抽象クラス `HeadlessRenderer` で、渡すものは internal のメンバー（描き先の `IRenderTarget`、フレーム全体の読み戻し、グリフを描く `IGlyphRasterizer`）である。`XylemUI.Testing` は `XylemUI.Testing.D3D11` に `InternalsVisibleTo` で見せる（どちらも Core と同じ版で出す）。レンダラがあるとき、`HeadlessApp` はグリフに空の箱を返す今のラスタライザを、レンダラのものに置き換える。レンダラを渡していないアプリの `SaveScreenshotAsync` と `MatchesGoldenAsync` は、`InvalidOperationException` を投げる（PR #465 のレビュー）。v0.4 の lavapipe も、同じ形の別のパッケージにする。`D3D11Renderer` は、スワップチェーンの代わりにテクスチャへ描く internal の作り方を持つ。その `Present` は何もせず、読み戻しはフレーム全体を CPU に写す。グリフは Windows のレンダラと同じく DirectWrite で描く。公開の `D3D11Renderer.ReadPixel`（S7 でサンプルの検査のために公開した）は外し、レンダラのテストは internal の読み戻しを使う。HelloWindow の `--auto` の画素の検査はテストへ移し、フレームの時間の計測はサンプルに残す。WARP は Windows にしかないため、Linux / macOS では画素を出せない。v0.4（Linux 基盤、§10.4）で Linux の wgpu バックエンドができた時点で、lavapipe（CPU 上で動く Vulkan 実装）経由の Linux 対応を足す。

**フォント:** テストモードでは OS のフォント解決を使わず、**テスト用のフォント**（§4.5 の「テストのフォント」、Noto Sans JP の ASCII とテストで使う日本語のサブセット）だけで描く（テスト用の `IFontProvider`、`XylemUI.Testing` の `TestFontProvider`。フォントは `XylemUI.Testing` に埋め込み、文字が初めて出るときに開くので、文字の無い木は HarfBuzz の無い OS でも動く。行 P02a）。製品の同梱フォントは基本ラテン文字だけなので、Latin / CJK のゴールデンテストを描けない（PR #146 のレビュー）。CI イメージの更新で OS のフォントが変わると、WARP を使っていてもゴールデン画像がずれるためである。

**比較:** ゴールデン画像との比較は、チャンネルごとの差の許容値と、差のある画素数の上限の2つで判定する。`await app.MatchesGoldenAsync("counter.png")` は、合わなければ例外を投げ、実際の画像と差の画像を結果のフォルダに書く。ゴールデンはテストのプロジェクトの `Goldens/` に置き、環境変数 `XYLEMUI_UPDATE_GOLDENS=1` のときは比べずに書き直す（Flutter の `--update-goldens`、Zed の `UPDATE_BASELINE`）。ゴールデンの場所は、`XylemUI.Testing` が配る MSBuild の targets が、テストのプロジェクトのフォルダをテストのアセンブリの属性（`AssemblyMetadata`）に埋め込み、そこから読む。`[CallerFilePath]` は使わない。リポジトリの CI は `ContinuousIntegrationBuild` と `Deterministic` でソースのパスを `/_/` に書き換えるので、呼んだファイルのパスから元のフォルダに戻れないためである（PR #465 のレビュー）。属性に入るのはビルドしたマシンのテストのプロジェクトの絶対パスなので、ビルドしたマシンとは別のマシンでテストを走らせる形（ビルドの成果物を渡す）では見つからない。今の CI はビルドと実行が同じジョブである（PR #469 のレビュー）。ゴールデンは CI の Windows の画像（`windows-latest`）の WARP で作り、手元の Windows の版で合わないときの扱いは `CONTRIBUTING.md` に書く。環境変数が無く、ゴールデンも無いときは、作らずに失敗にする。CI で黙って通らないためである。合わなかったときの実際の画像と差の画像は、テストの出力のフォルダ（`AppContext.BaseDirectory`）の `GoldenFailures/` に書き、CI は失敗したジョブでそれを成果物に載せる。既定の許容差は、チャンネルごとに ±2、それを超える画素は 0 個で、呼ぶときに変えられる。Zed のアプリの比較は ±2 で 99 % の画素（zed v1.25.3 の `crates/zed/src/visual_test_runner.rs` 139 行目、784〜835 行目）、Flutter の `LocalFileComparator` は完全一致である（`flutter_test` 3.47.8 の `lib/src/_goldens_io.dart` 95〜108 行目）。WARP は同じ版なら同じ結果を出すので、超えてよい画素は 0 から始める。最初のゴールデンは Counter と Todo の 2 枚である（P02a2 の Grill）。WARP のバージョンや、グリフを描く DirectWrite のバージョンが変わった場合はゴールデン画像を更新する（§5.0.3）。

**PNG:** PNG の書き出しと読み込みは、BCL の `ZLibStream`（deflate）を使って自前で書く。RGBA 8bit・非インターレースの最小限の実装とし、追加の依存は持たない。読み込みは、行 T9 で色のグリフのために書いたマネージドのデコーダ（`XylemUI.Testing` の `PngDecoder`）で、3 つの OS で読む。製品の PNG は IM1 から Wuffs で読む（§5.0.4）が、Wuffs を含む shim を Linux と macOS で作るのは行 P04・P06 なので、それまでゴールデン画像はこのデコーダで読み、P04・P06 で Imaging に替えて消す（IM1 の Grill の Q11、Issue #743）

```csharp
app.PumpAndSettle();
await app.SaveScreenshotAsync("counter.png");   // AI エージェントはこの画像を見て UI を評価・修正できる
```

### 12.4 入力と IME のシミュレーション

入力は OS のウィンドウサーバーやマウスカーソルを使わず、§7 の統一イベント層（`PointerEvent` / `KeyEvent` / `TextInputEvent`）へ直接注入する。ヒットテスト・capture/bubble・ポインタキャプチャ・モーダル境界の規約（§7）は本番と同じ経路を通る。ドラッグ中にポインタがウィンドウ外へ出るケースも、座標を注入するだけで再現できる。注入の入口は、Platform が OS のメッセージを直した値を渡すのと同じ `WindowInput.Handle(in PointerInput)`（V1c。タッチパッドのパンの PanStart・PanUpdate・PanEnd も、I1c でここから入れる）、`Handle(in KeyInput)` とウィンドウの活性化の `SetActive(bool)`（K1、§7「キーの入力とフォーカス」）である。窓を隠した・最小化したという知らせは、Platform が渡すのと同じ `WindowFrames.SetVisible(bool)` から入れる（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）。キーボードの注入（`app.Keyboard`）とフォーカス（下の `app.Focus`、`Element.Focus()` を包む）は、`XylemUI.Testing` を作る行 P02a で、この入口の薄い包みとして入れる。

**土台（P02a の Grill、Issue #456）:** `HeadlessApp` は OS のウィンドウもスワップチェーンも作らない。テスト用の `IPointerPlatform`（カーソルの形とキャプチャを覚えるだけ）、テスト用の `IFrameScheduler`（予約を 1 つ持ち、`PumpAndSettle` が回す）、`TestTime` で組む。Avalonia 12.1.4 の `Avalonia.Headless`（`src/Headless/Avalonia.Headless/HeadlessWindowImpl.cs`）と GPUI の `TestWindow`（zed v1.25.3 の `crates/gpui/src/platform/test/window.rs`）も、OS のウィンドウを作らない。`app.Pointer` は `Click(Element)`（矩形の中央）と、座標を取る `Down` / `Move` / `Up`、`app.Keyboard` は `Press(Key, KeyModifiers)` と `Down` / `Up`、`app.Focus(Element)` と `app.SetActive(bool)` を持つ。P02b で、`app.Keyboard.Type(string)`（`TextInputEvent` を注入する）、メモリに持つクリップボード `app.Clipboard`、`app.Pointer.Down` のクリックの回数（`clickCount`、ダブルクリックとトリプルクリック）を足す（§4.9）。P02d で、開いているポップアップの根の一覧 `app.Popups`（奥から手前の順、§7.3）と、ボタンを指定する `app.Pointer.Click(Element, PointerButton)`・座標を指定する `app.Pointer.Click(int x, int y, PointerButton)`（右クリックと、外の押下）を足す。`Find` と `FindAll` は、主の木の後に、開いているポップアップの根を奥から順に探す（P02d の 2 つ目の PR。1 つ目の PR は主の木だけを探していた）。行 IM1 の 3b で、`app.SetVisible(bool)` を足した。`SetActive` と同じ形で、`WindowFrames.SetVisible` を呼ぶ。`false` は窓を隠したか最小化したとき、`true` は戻したときに当たる。走っていない `HeadlessApp` で呼ぶと、ほかの口と同じく `InvalidOperationException` を投げる。どれも注入の後に UI キューを空にする。P02d2 で、`app.Keyboard.Press` の文字と数字のキーに、US 配列の文字（`KeyChar`、Shift で大文字、Control では無し）を付けた。Windows のキーのメッセージと同じで、メニューのアクセスキーはこの文字で比べる。行 MW1 で、窓の一覧 `app.Windows`（`HeadlessWindow`）、コードから開く `app.OpenWindow`、窓ごとの `Close` と `SetActive`（窓の間のフォーカスの移動）、終わった時の `app.ExitCode` を足す。今の口は `StartAsync` が開いた窓に効く（§6.0.1「ヘッドレス」）。アプリの層のテスト（Counter と Todo）は、本物のウィンドウを使わずに `HeadlessApp` で書く。本物のウィンドウとメッセージループを確かめるテストは、Platform の層（`XylemUI.Platform.Windows.Tests`）に残す。

**IME:** 模擬するのは、IME からフレームワークへ届く**呼び出しの列**だけである。`app.Ime`（`HeadlessIme`、行 P02c）は、木の `ITextInputPlatform` で、`Compose(text, cursor, clauses)`・`Commit(text)`・`Cancel()` を、フォーカスのある欄の相手に流し込む。変換が無いときは選択を、あるときは変換中の範囲を置き換え、取り消しは変換の始めに置き換えた文字に戻す。相手の無いとき・伏せ字の欄・読み取り専用の欄への流し込みは `InvalidOperationException` を投げる（IME が無効、§4.7）。欄から受けた知らせ（`TextChanges`・`SelectionChanges`・`LayoutChanges`）を数え、`BoundsOf(start, end)` で候補の窓の位置を読める。フォーカスのある欄の文字の入力の相手（§4.7 の `ITextInputClient`）を、TSF の文書の口が呼ぶのと同じ順で呼び、変換中の文字の更新・文節・確定・取り消しを流し込む。本物の IME の変換エンジンや、OS の IME API との往復は対象外で、これらは手動の実機 QA（§11.4）で確認する。

```csharp
app.Focus(app.Find("name"));
app.Ime.Compose("にほんご", cursor: 4)
       .Compose("日本語", cursor: 3, clauses: [new(0, 3, DecorationStyle.Solid, Thick: true)])
       .Commit("日本語");
app.PumpAndSettle();
```

### 12.5 木の検索とリーク検査

`XylemUI.Testing` は、テストと AI エージェントが UI を操作・検査するための検索 API を持つ。Core の内部走査器（§2.6）の上に作り、Core には公開の検索 API を置かない。

```csharp
Element button = app.Find("+1");                       // テスト ID か文字で1つ探す。0件・複数件は失敗
IReadOnlyList<Element> items = app.FindAll("todo-item");  // 同じ鍵で、0 件以上を前順に返す
app.AssertNoLeakedScopes();                            // ScopeTracker（§2.3）で破棄されていない Scope がないことを確かめる
```

- `HeadlessApp` は起動時に `ScopeTracker.IsEnabled` を有効にし、`AssertNoLeakedScopes()` はウィンドウを閉じて `PumpAndSettle()` した後に、残っている Scope を生成スタックつきで報告する。行 MW1 からは、開いている窓（`app.Windows`、§6.0.1「ヘッドレス」）をすべて閉じた後に確かめ、アプリの根の Scope と、その下で窓の根の下に無いもの（アプリの始まりの関数が作った Effect など）は数えない。それらは `DisposeAsync` でアプリの根と一緒に破棄される（§6.0.1「Scope の持ち主とアプリの根」）
- 検索は前順（`FirstChild` / `NextSibling` の順）で、a11y の順序（§4.4）と同じ順に結果を返す
- **鍵（P02a の Grill、Issue #456）:** `Find(string)` は、テスト ID が一致するノードを探し、無ければ文字が一致する文字の葉（§3.2）を探す。テスト ID は Core のノードの属性 `.TestId(string)` で付け、付けたノードだけを持つ表（`UiTree` の `NodeHandle` から文字列への表、ノードを消すと消える）に入れる。付けないノードの費用は増えない。Flutter の `Key`（`find.byKey`、`flutter_test` 3.47.8 の `lib/src/finders.dart`）、Avalonia 12.1.4 の `Name`（`src/Avalonia.Base/Controls/NameScopeExtensions.cs` 20〜107 行目）、GPUI（zed v1.25.3）の `debug_selector`（`crates/gpui/src/elements/div.rs` 885 行目）に当たる。`FindAll(string)` は `Find` と同じ鍵で探し、0 件以上を前順に返す（例外にしない）。アクセシブル名と役（`SemanticsRole`）での検索は、行 P02g で `app.FindByRole(SemanticsRole role, string? name = null)` として足す。a11y の木を作り（`HeadlessApp` は最初の呼び出しで木を作り始める）、その前順に、役と、指定があれば名前の一致する節のノードを返す。節の役・名前・状態は `app.AccessibilityOf(Element)` で読む（P02g の Grill、Issue #620）。行 AX1 で、返す `AccessibilityNodeInfo` に、ライブの設定（`Inherit` を解いた後の値）・向き・深さ・位置・数（どれも 1 から数える）と、関係の相手（`LabelledBy`・`DescribedBy`・`Controls` は `IReadOnlyList<Element>`、`ErrorMessage` と `ActiveDescendant` は `Element` で、無ければ `default`。木に載らず落ちた相手は入れない）を足す。`IsExpanded` は、アンカーの疑似状態か `Expandable` の値で、開閉を持たないノードでは null である（§4.4.1「AX1 で足す形」）。`AccessibilityInfo.Excluded` のノードとその子孫（`label` 無しの `Icon` など、§4.4.1「外すノード」）は a11y の木に出ないので、`FindByRole` では見つからない。テスト ID で探す。アイコンを描くテストのプロジェクトは、アプリと同じく Theme.Fluent の `.targets` を取り込み、道具がテストのアセンブリに残したフォントを書き足す（IC1、§5.0.4「埋め込み方」）。型を指定して中身を読む `Find<T>` は作らない。文字は文字で探して確かめる（Flutter の `find.text` と `findsOneWidget`、`flutter_test` 3.47.8 の `lib/src/finders.dart` 124〜623 行目と `lib/src/matchers.dart` 45〜165 行目）
- **スレッド:** Core の UI スレッドはプロセスで 1 つなので（§2.12）、`XylemUI.Testing` は UI スレッドを 1 つ持ち、テストの本体をそこで動かす口 `HeadlessSession.Run(Func<Task>)` を出す。xUnit v3 の `[UiFact]` / `[UiTheory]` は、その上の薄い別のアセンブリ `XylemUI.Testing.XUnit` に置く（Avalonia 12.1.4 の `src/Headless/Avalonia.Headless.XUnit/Avalonia.Headless.XUnit.csproj` 8・12 行目と同じ分け方）。テストの本体が UI スレッドで動くので、§12 の例は同期の呼び出しのまま書ける。このスレッドの `SynchronizationContext` は、UI キューの仕事を 1 つずつバッチ（§2.2.1）で包まない。テストの本体はキューの 1 つの仕事なので、包むと本体が終わるまで Effect が流れないためである。テストが `Set` したシグナルの Effect はすぐ流れる。アプリの中では `await` の継続が 1 つのバッチになるが、テストの中ではならない（Issue #460）。ほかのスレッドから渡されたテストの本体は 1 つずつ動く。`await` で待つ本体があっても、次の本体はそれが終わるまで待つ。追跡（`ScopeTracker`）と UI キューはプロセスに 1 つなので、2 つのテストの本体が UI スレッドの上で入り混じると、`AssertNoLeakedScopes` が他のテストの Scope を数えてしまう（PR #461 のレビュー）

---

## 13. デザインシステムと Gallery

### 13.1 XylemUI.Primitives（見た目のない部品）

Web の Radix UI / shadcn/ui と同じ考え方で、**振る舞いだけを持ち見た目を持たない部品**を `XylemUI.Primitives` に置く。各部品が提供するのは、状態（開閉・選択・押下・値）、キーボード操作、フォーカスの扱い（§7.2）、a11y の役割と状態（§4.4.1）、ポップアップの開閉（§7.3）である。見た目はテーマ（§13.2）またはアプリが被せる。Core には部品を一切置かない（§2.9.1）。

**出す部品の範囲（D14 の Grill でオーナーが決定、Issue #169）:** 出す部品は、デスクトップのアプリでよく使う部品を網羅する。比べた 3 つ（Flutter 3.47.8、Avalonia 12.1.4、GPUI と zed v1.25.3 の `ui`）と WinUI 3 Gallery にあるかどうかで絞らない。部品は機能ごとに 1 つに数え、同じ機能の別名と見た目の違い（Flutter の `ElevatedButton`・`FilledButton`・`OutlinedButton`・`TextButton`、Material と Cupertino の対）は 1 つにする。

- **一覧の元:** Flutter・Avalonia・zed の `ui` の本体（下の表の宣言は、それぞれのタグで読んだ）、WinUI 3 Gallery のページ（`microsoft/WinUI-Gallery` の `WinUIGallery/SampleSupport/Data/ControlInfoData.json`、コミット `6de91fecca`、19 の組で 126 ページ）、デスクトップのツールキット（Qt Widgets と Qt Quick Controls、WPF、Windows Forms、GTK 4、libadwaita）と Web の部品のライブラリ（MUI と MUI X、Ant Design、Radix Primitives、shadcn/ui、Fluent 2 の React、WAI-ARIA APG のパターン）の公式の一覧のページ。Apple の HIG の一覧は読めなかったので、元にしていない
- **Primitives とテーマ:** 振る舞い（キーの操作、フォーカス、a11y の役と状態）を持つ部品は、`XylemUI.Primitives`（見た目なし）とテーマ（§13.2）の両方に置く。見た目だけの部品（Card、区切り線、InfoBadge、Chip の飾り、人のアイコン、重ねたアバター、在席の印、Skeleton、空の状態、結果の画面、数値の強調、時系列、キーと値の一覧、キーの表記）は、テーマだけに置く。Switch は、Primitive としては ToggleButton と同じ振る舞いなので、テーマが ToggleButton に被せる見た目にする（Avalonia の `ToggleSwitch` も `ToggleButton` の派生、`src/Avalonia.Controls/ToggleSwitch.cs` 19 行目）
- **時期:** 下の 12 の組の部品は、G1（§13.3）の前に入れる。組ごとにロードマップの 1 行（B1〜B12）とし、行ごとに Grill、設計の PR、実装の PR の順で進める。部品ごとの API とキーの表は、その行の Grill で決めて、この節に足す
- **別の行にするもの:** 編集できる表（並べ替え、絞り込み、セルの編集、行のグループ、列の固定。行 DG1）、チャート（行 CH1）、予定表（行 SC1）、文書とコードの表示（行 DV1）、チャットの UI（行 CT1）は、部品 1 つでなく機能のまとまりなので、それぞれの行で Grill から始める。時期は G1 の後。ドッキング（パネルをドラッグして分け、タブにまとめる）は、比べた相手の本体にも WinUI 3 Gallery にも無いが、エディタ型のデスクトップのアプリに要るので、行 DK1 として G1 の後に Grill から始める。土台は、行 B3 の SplitView と Tabs、§7 のドラッグ＆ドロップである
- **入れないもの:** タッチとモバイルが前提の形、Web のページに特有の形、用途の狭いもの、OS が持つ機能を包むもの、レイアウトの道具は入れない。一覧と理由は `docs/design-decisions.md`「デザインシステム / Gallery」

| 組（行） | 部品（**太字**は実装済み） |
| --- | --- |
| ボタン（B1） | Button、ToggleButton、RepeatButton、SplitButton、ToggleSplitButton、DropDownButton、HyperlinkButton、まとめたトグル（SegmentedButton）、ボタンの束（ButtonGroup）、副題付きのボタン、長押しで働くボタン |
| 選ぶ（B2） | Checkbox、RadioGroup、Slider、範囲のスライダー、**Select**、Switch（テーマ）、評価（RatingControl）、色の選択（ColorPicker）、見本から選ぶ（SwatchPicker）、つまみ（Dial）、ツリーから選ぶ Select、多段の Select（Cascader）、2 つの一覧の間で移す（Transfer）、フォントの選択 |
| 入れ物（B3） | Tabs、Expander、Accordion（Expander の束）、SplitView と区切りのドラッグ、見出し付きの箱（GroupBox）、重ねて 1 つだけ見せる入れ物と切り替え（Stack と Switcher）、Stepper、Viewbox |
| 一覧とデータ（B4） | ListBox（仮想化対応）、格子の一覧（GridView）、ツリー、表（列と見出し、読むだけ）、列のあるツリー、並べ替えのできる一覧、めくる一覧（FlipView）、チェックや切り替えの付いた行の一覧、列で階層を見せる一覧、プロパティの一覧（PropertyGrid）、設定の行 |
| ナビゲーション（B5） | NavigationView、BreadcrumbBar、Pivot と SelectorBar（TabStrip）、PipsPager、PagerControl、ステータスバー、タイトルバー（HeaderBar）、タブの一覧（TabOverview） |
| 状態と知らせ（B6） | **Tooltip**、ProgressBar、ProgressRing、計器（Meter）、InfoBar、通知（Toast）、TeachingTip。テーマだけ: InfoBadge、Skeleton、空の状態、結果の画面、数値の強調、時系列、キーと値の一覧 |
| ダイアログとフライアウト（B7） | **Dialog**、メッセージと確認のダイアログ、近くに出る小さな確認、値を 1 つ聞くダイアログ、進み具合のダイアログ、ダイアログのボタンの並び、About のダイアログ、Flyout（Popover）、端から出るパネル（Drawer）、ホバーで出るカード |
| メニューとツールバー（B8） | **Menu**、**MenuBar**、**ContextMenu**、CommandBar（ツールバー）、CommandBarFlyout、収まらない項目をメニューへ逃がす（Overflow）、コマンドパレット、ショートカットの入力と表示、絵文字の選択。コマンドパレットとショートカットの入力は、行 K2 の仕組みの上に作る |
| 文字の入力（B9） | **TextField**、パスワードの欄、数値の欄（NumberBox）、型のある欄（MaskedTextBox）、AutoComplete、検索の欄、トークンの欄、1 文字ずつの欄（OTP）、`@` で候補を出す欄、内容で伸びる複数行の欄、欄の前後の付属物（InputGroup）、その場で編集できるラベル、フォームの枠（ラベル・補助の文・検証の知らせ）、情報ボタン付きのラベル、リッチテキストの欄と表示 |
| スクロール（B10） | ScrollBar、目盛り付きの ScrollBar |
| そのほか（B11） | テーマだけ: 人のアイコン（Avatar）、重ねたアバター、人の表示（Persona と在席の印）、区切り線、Card、Chip、キーの表記 |
| 日付と時刻（B12） | Calendar、CalendarDatePicker、DatePicker、TimePicker、日付の範囲の選択、日付と時刻を 1 つで選ぶ欄とその範囲。月と曜日の名前と週の始まりが要るので、ローカライズの書式（§4.11、行 LC2）の後に入れる |

読んだ宣言と一覧（部品の名前がそこにあることを確かめた。振る舞いは、それぞれの行の Grill で読む）:

- Flutter（`packages/flutter/lib/src/`）: `LinearProgressIndicator`・`CircularProgressIndicator`（`material/progress_indicator.dart` 414・863 行目）、`Expansible`（`widgets/expansible.dart` 239 行目）、`TreeSliver`（`widgets/sliver_tree.dart` 398 行目）、`DataTable`（`material/data_table.dart` 446 行目）、`CalendarDatePicker`（`material/calendar_date_picker.dart` 93 行目）、`Switch`（`material/switch.dart` 94 行目）、`SnackBar`（`material/snack_bar.dart` 271 行目）、`RawAutocomplete`（`widgets/autocomplete.dart` 172 行目）、`RangeSlider`（`material/range_slider.dart` 121 行目）、`Badge`（`material/badge.dart` 40 行目）、`Stepper`（`material/stepper.dart` 204 行目）。`TreeView`・`TableView`・`SplitView` は本体に無い
- Avalonia（`src/Avalonia.Controls/`）: `ProgressBar`（`ProgressBar.cs` 18 行目）、`Expander`（`Expander.cs` 44 行目）、`SplitView`（`SplitView/SplitView.cs` 23 行目）、`GridSplitter`（`GridSplitter.cs` 23 行目）、`TreeView`（`TreeView.cs` 26 行目）、`TableView`（`TableView.cs` 17 行目）、`Calendar`（`Calendar/Calendar.cs` 229 行目）、`DatePicker`（`DateTimePickers/DatePicker.cs` 28 行目）、`NumericUpDown`（`NumericUpDown/NumericUpDown.cs` 24 行目）、`AutoCompleteBox`（`AutoCompleteBox/AutoCompleteBox.cs` 76 行目）、`WindowNotificationManager`（`Notifications/WindowNotificationManager.cs` 17 行目）。`src/` の `Avalonia.Controls.*` は `Avalonia.Controls.ColorPicker` だけで、DataGrid のプロジェクトは無い
- zed（`crates/ui/src/components/`）: `ProgressBar`（`progress/progress_bar.rs` 11 行目）、`CircularProgress`（`progress/circular_progress.rs` 9 行目）、`Disclosure`（`disclosure.rs` 9 行目）、`Table`（`data_table.rs` 356 行目）、`TreeViewItem`（`tree_view_item.rs` 8 行目）、`Switch`（`toggle.rs` 338 行目）、`Banner`（`banner.rs` 22 行目）、`TabBar`（`tab_bar.rs` 8 行目）。分けて並べるペインと通知は `ui` でなくアプリの側にある（`crates/workspace/src/pane_group.rs` 30 行目の `PaneGroup`、`crates/workspace/src/toast_layer.rs` 98 行目の `ToastLayer`）。数値の欄は `crates/settings_ui/src/components/number_field.rs` 258 行目
- 公式の一覧のページで名前を確かめたもの:
  - Qt（`doc.qt.io/qt-6/widget-classes.html`、`qtwidgets-module.html`、`qtquick-controls-qmlmodule.html`）: `QStatusBar`、`QColumnView`、`QToolBox`、`QStackedWidget`、`QDial`、`QDateTimeEdit`、`QFontComboBox`、`QTableView`、`QKeySequenceEdit`、`QMessageBox`、`QInputDialog`、`QProgressDialog`、`QDialogButtonBox`、`QFontDialog`、Qt Quick の `DelayButton`・`Dial`・`CheckDelegate`・`SwitchDelegate`・`StackView`・`Drawer`・`DialogButtonBox`
  - WPF（`learn.microsoft.com` の「Controls by Category」）: `StatusBar`、`DataGrid`、`Frame`、`GridSplitter`、`DocumentViewer`
  - Windows Forms（「Controls by Function」と `PropertyGrid` のクラスのページ）: `StatusStrip`、`DataGridView`、`CheckedListBox`、`DateTimePicker`、`FontDialog`、`PropertyGrid`
  - GTK 4（`docs.gtk.org/gtk4/visual_index.html`）: `GtkStatusbar`、`GtkLevelBar`、`GtkEditableLabel`、`GtkHeaderBar`、`GtkStack`、`GtkStackSwitcher`、`GtkEmojiChooser`、`GtkAboutDialog`、`GtkFontDialogButton`、`GtkShortcutsWindow`
  - libadwaita（widget gallery）: `AdwViewSwitcher`、`AdwStatusPage`、`AdwTabOverview`、`AdwActionRow`、`AdwSwitchRow`、`AdwComboRow`、`AdwExpanderRow`、`AdwAlertDialog`、`AdwAboutDialog`、`AdwShortcutLabel`、`AdwHeaderBar`
  - MUI（「All components」）: Accordion、Button Group、Drawer、Skeleton、Transfer List、Textarea Autosize、Timeline。MUI X（「Introduction」）: Data Grid、Charts、Date and Time Pickers、Tree View、Scheduler、Chat
  - Ant Design（「Components Overview」）: Collapse、Popconfirm、Drawer、Skeleton、Empty、Result、Statistic、Timeline、Descriptions、TreeSelect、Cascader、Transfer、Mentions、Form
  - Radix Primitives（components の一覧）: Accordion、Alert Dialog、Hover Card、One-Time Password Field、Form。shadcn/ui（components の一覧）: Accordion、Alert Dialog、Hover Card、Drawer、Sheet、Skeleton、Empty、Input OTP、Input Group、Field、Button Group、Command、Kbd、Data Table、Chart
  - Fluent 2 の React（`fluent2.microsoft.design/components/web/react/` と Storybook の索引）: Accordion、Drawer、Skeleton、Tag picker、Field、Info label、Avatar group、Persona、CompoundButton、Overflow、PresenceBadge、SwatchPicker、DataGrid
  - WAI-ARIA APG（patterns の一覧）: Accordion、Alert and Message Dialogs、Meter、Grid、Treegrid

**最初の 13 個（V1 から P02d まで）:** この節の下の API は、最初に v1 の対象とした部品のものである: Button / ToggleButton / Checkbox / RadioGroup / Slider / TextField / Select（ComboBox）/ Menu / Tooltip / Dialog / Tabs / ListBox（仮想化対応）/ NavigationView。

各部品は、既定の役と状態を a11y の表に書く（ボタン Button、文字の欄 Edit、メニューの項目 MenuItem、Select ComboBox など。一覧と、状態とパターンの決め方は §4.4.1「P02g で入れる形」）。アプリは `.Accessible(...)` でその上に重ねる（P02g の Grill、Issue #620）。

**Menu と Dialog（行 P02d、P02d の Grill、Issue #547）:** ポップアップ（§7.3 の `Popup`）の上に作る。Tooltip・Select とメニューのアクセスキーは行 P02d2 で入れる（下の「Tooltip・Select・メニューのアクセスキー」）。

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element Menu(this Element anchor, Signal<bool> isOpen, Func<Element> panel, MenuOptions? options = null);
public static Element MenuItem(Element content, Action onSelect, bool enabled = true);
public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true);
public static Element ContextMenu(this Element target, Func<Element> panel);
public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null);

public sealed record MenuOptions
{
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
}

public sealed record DialogOptions
{
    public bool DismissOnBackdropPress { get; init; }   // 既定は閉じない（§7.3「閉じ方」）
    public Paint? Backdrop { get; init; }               // 背景の塗り。null は塗らない（遮るのは同じ）
    public ShowMotion? Motion { get; init; }
}
```

- **見た目:** `panel` が返す要素が、メニューの見た目（背景・枠・影と、`MenuItem` を並べた列）である。部品は見た目を付けない。項目の見た目は、`.Hovered`・`.Focused`・`.Disabled` の `PaintStyle` でアプリが付ける
- **`MenuItem`:** フォーカスでき、押すか Enter か Space で選ばれる。`enabled: false` の項目は Disabled（§7「キーの入力とフォーカス」）で、押しても選ばれず、キーの移動でも止まらない（Tab が Disabled を飛ばすのと同じ、§7.1）。選ばれたら、メニューの組を全部閉じ、フォーカスを開いた側に戻してから `onSelect` を走らせる。GPUI も、開いたときのフォーカスに戻してから命令を送る（`ui/src/components/context_menu.rs` 717〜720・751〜754 行目）。ポインタが入った項目はフォーカスを取る
- **キー:** 上下キーで前後の項目へ移り、端では反対の端へ回る（Avalonia の `DefaultMenuInteractionHandler.cs` 418〜545 行目、GPUI の `context_menu.rs` 1093〜1109 行目）。Home と End で最初と最後の項目へ移る（zed の `assets/keymaps/default-windows.json` 6〜21 行目）。Enter と Space で選ぶ。Esc で、サブメニューなら自分だけを閉じて親の項目にフォーカスを戻し、根のメニューならメニューを閉じる。右キーでサブメニューを開いて最初の項目にフォーカスし、左キーでサブメニューを閉じる。左右は、右から左に書く向き（P03b）では入れ替える
- **開いたとき:** 最初の使える項目にフォーカスする（Avalonia の flyout は最初のタブストップにフォーカスする、`Avalonia.Controls/Flyouts/PopupFlyoutBase.cs` 315〜326 行目）。ポインタで開いたときは最後の入力がポインタなので、フォーカスの輪（FocusVisible）は出ない
- **`SubmenuItem`:** ポインタが入るか右キーで、`PopupPlacement.Right` に子のポップアップを開く（Flutter の既定の `hoverOpenDelay` は 0、`material/menu_anchor.dart` 1768 行目）。兄弟の項目にポインタが入ると閉じる（§7.3「入れ子」）
- **`ContextMenu`:** 付けたノードの上で右ボタンの Up があったら、そのポインタの位置（`PopupPlacement.AtPoint`）に開く。フォーカスがあるときの Shift+F10 の Down とアプリケーションキー（`Key.Apps`）の Up では、ノードの箱の下に開く（Avalonia の `ContextMenu` はポインタ以外の要求で `PlacementMode.Bottom`、`Avalonia.Controls/ContextMenu.cs` 427〜430 行目）。欄と選べる領域は、キャレットか選択の位置に開く（§4.9・§4.10）。Windows も、右ボタンの Up、Shift+F10、アプリケーションキーで `WM_CONTEXTMENU` を出す（`WM_CONTEXTMENU` の文書）
- **`Dialog`:** 置いた所に大きさ 0 のノードを置き、それをアンカーにしてモーダル（`IsModal`、`PopupPlacement.Fill`）で開く。背景（`Backdrop`）の上の中央に `content` を置く。開いたら、`content` の中で最初のフォーカスできるノードにフォーカスする。ただし、行 B7 の壊す確認のダイアログは、ボタンの並びのうち一番害の少ないボタンに最初のフォーカスを置く（APG。Grill の 11 巡目でオーナーが決定、Issue #918。形は行 B7 の設計で書く）。Esc で閉じる（§7.3「閉じ方」）
- **実装で決めた形（P02d の 2 つ目の PR）:**
  - 項目は、メニューのポップアップのスコープの中でフォーカスできるノードを、Tab の順に並べたものである。上下キー・Home・End は、そのスコープで Tab の順に動かす（`FocusManager.MoveToTabEnd` を足した）。パネルの中にフォーカスできるノードを項目のほかに置くと、それも項目として数える。項目の一覧は持たないので、`For` で項目を足し引きしても数え直しは要らない
  - 上下キー・Home・End は、パネルから開いているサブメニューを先に閉じる。閉じないと、そのサブメニューのスコープが一番上のままで、移る先がサブメニューの項目になる
  - `SubmenuItem` は、Enter と Space でも、サブメニューを開いて最初の項目にフォーカスする（右キーと同じ）。押すとフォーカスを動かさずに開く。ポインタが入ったときも、フォーカスはサブメニューの項目でなく `SubmenuItem` に置く
  - メニューを閉じる組は、選ばれた項目のポップアップから親へたどり、メニューのポップアップが続く所までである。ダイアログの中から開いたメニューで項目を選んでも、ダイアログは閉じない
  - `ContextMenu` は、開いている間に次の要求が来たら、閉じてから新しい位置に開き直す
  - `Dialog` のアンカーは絶対配置で大きさ 0 のノードで、親の並びに場所も flex の隙間も取らない。`content` にフォーカスできるノードが無ければ、フォーカスを空にして、後ろのノードにキーが届かないようにする
- **確かめ方:** `XylemUI.Primitives.Tests` に、キーの表の各行、使えない項目を飛ばすこと、選んだ後の閉じる順とフォーカス、サブメニューの開閉、`Dialog` のフォーカスの閉じ込めと戻す先。Todo のサンプルに、欄の右クリックのメニューと、項目を消す前に確かめるダイアログを足す

**Tooltip・Select・メニューのアクセスキー（行 P02d2、P02d2 の Grill、Issue #559）:** どれも §7.3 の `Popup` の上に作る。比べた版は Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3。窓全体の Alt+文字（ラベルから欄へフォーカスを移す）とメニューバー（Alt を押して離すと開く、F10）は、行 P02d3 で入れる。

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element Tooltip(this Element anchor, Func<Element> content, TooltipOptions? options = null);
public static Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T>? selectOptions = null);
public static Element AccessText(string text);   // "_File"。"__" は "_" そのもの

public sealed record TooltipOptions
{
    public TimeSpan ShowDelay { get; init; } = TimeSpan.FromMilliseconds(400);
    public TimeSpan BetweenShowDelay { get; init; } = TimeSpan.FromMilliseconds(100);   // 閉じてからこの間に別の Tooltip に移ったら待たない
    public TimeSpan HideDelay { get; init; } = TimeSpan.FromMilliseconds(100);          // アンカーからも Tooltip からも離れてから隠すまで
    public PopupPlacement? Placement { get; init; }                                       // null はポインタの位置の 20 px 下
    public ShowMotion? Motion { get; init; }
}

public sealed record SelectOptions<T>
{
    public Func<T, bool>? Enabled { get; init; }       // null はすべて使える
    public Func<T, string>? TextOf { get; init; }      // 文字で探すときの文字。null は探さない
    public float MaxDropDownHeight { get; init; } = 200;
    public Func<Element, Element>? Panel { get; init; }   // 一覧の見た目。一覧を受け取り、それを含む要素を返す。null は見た目なし
    public ShowMotion? Motion { get; init; }
}
```

- **Tooltip の中身:** `content` は、出すたびに開いた側の子の Scope で作り、隠れたら Scope ごと捨てる（GPUI の `.tooltip` は出すときに作る、`gpui/src/elements/div.rs` 696〜736 行目）。出ていない間は、アンカーに付けたハンドラとタイマーのほかに何も持たない。窓ごとに同時に 1 つだけ出し、新しい Tooltip が出るときに前のものを隠す（3 つとも同じ。Flutter の `raw_tooltip.dart` 738〜757 行目、Avalonia の `ToolTipService.cs` 219〜222 行目、GPUI の `window.rs` 3802 行目）
- **出るまで:** ポインタがアンカーに入ってから 400 ms。前の Tooltip が閉じてから 100 ms 以内なら待たずに出す（Avalonia の `ToolTip.cs` 64・70 行目、`ToolTipService.cs` 231〜238 行目。Windows のホバーの時間 `SPI_GETMOUSEHOVERTIME` の既定も 400 ms）。Flutter は 0 ms（`material/tooltip.dart` 394 行目）、GPUI は 500 ms で待ちを省かない（`div.rs` 53 行目）。タイマーは窓の時計（`TimeProvider`）の 1 つのタイマーで数え、UI スレッドへ送る。欄のキャレットの点滅（§4.9）と同じ形で、待つ間はフレームを回さない。ヘッドレスでは `TestTime` で進む（P02d2 の 1 つ目の PR で決めた。設計の最初の版は「窓のフレームの時計で数える」と書いたが、それでは 400 ms の間、毎フレームを回すことになる）
- **隠れるとき:**
  - アンカーからも Tooltip からも離れてから 100 ms 後に隠す（Flutter の `dismissDelay`、`raw_tooltip.dart` 248 行目）。その間にポインタがどちらかに戻れば隠さない。ポインタは Tooltip の中に入れる。Tooltip の根の中身の箱はポインタを受ける（Flutter の既定、Avalonia の `ToolTipService.cs` 118〜121 行目）
  - どのボタンの押下でも隠す（3 つとも同じ）。外の押下は §7.3 の「閉じ方」のまま隠れ、Tooltip の中の押下は Tooltip が自分で隠す
  - アンカーか Tooltip の上のホイールで隠す（GPUI の `div.rs` 3793〜3800 行目）。アンカーの祖先のスクロールの箱がスクロールしたときは、§7.3 の「閉じ方」のまま隠れる
  - Esc で隠す（§7.3 の、一番手前のポップアップを閉じる既定の動作）。3 つとも Esc では隠さないが、WCAG 1.4.13 は、ポインタを動かさずに消せることを求める
  - 時間切れでは隠さない（Avalonia と GPUI。Flutter はタッチのときだけ 1.5 秒）
- **置き場所:** 既定は、出すときのポインタの位置の 20 px 下（`PopupPlacement.AtPoint`）。Avalonia は既定がポインタの位置で、縦に 20 px ずらす（`ToolTip.cs` 42・54 行目）。GPUI もポインタの位置から (1, 1) に出す（`window.rs` 3816〜3817 行目）。Flutter は、アンカーの中心の 24 px 下に出す（`material/tooltip.dart` 389 行目）。はみ出したときの反転とスライドは §7.3 の「置き場所」のまま。`TooltipOptions.Placement` を渡したときは、ポインタでなくアンカーに対して置き、ポインタでもタッチとペンの長押しでも同じ場所に出す
- **ポップアップの形:** Tooltip のポップアップは一時のポップアップ（`PopupOptions.IsTransient`、§7.3「入れ子」）である。フォーカスのスコープを積まず、開くときに兄弟のポップアップを閉じない。ほかのポップアップ（メニュー、Select、ダイアログ）が開くと閉じる。Tooltip はそれらの前置きの案内なので、開いたものの上に残さない。積むと、Tooltip が出ている間 Tab が空のスコープで回る。兄弟を閉じると、メニューの項目の Tooltip が、その項目のサブメニューを閉じる。Avalonia の Tooltip も、フォーカスを取らない（`ToolTip.cs` 435〜438 行目、`TakesFocusFromNativeControl = false`）
- **フォーカスとタッチ:** キーボードのフォーカスでは出さない（3 つとも出さない）。タッチとペンの長押しで、待たずに出し、離したら隠す（GPUI の `div.rs` 3759〜3790 行目。Flutter も長押しで出す）。長押しは、タッチかペンの押下が、押した所から §7 の「タッチとペンのドラッグ」の閾値（18 論理画素）を超えて動かずに 500 ms 続くことで、Tooltip が自分で判定する（Flutter の `kLongPressTimeout` は 500 ms、`gestures/constants.dart` 29 行目。GPUI の `long_press_duration` も 500 ms、`gpui/src/gestures.rs` 138 行目）。Core の長押しの判定（`WindowInput.DragDrop.cs` 17 行目の 500 ms）は、ドラッグの元の上のタッチとペンの押下だけに働く DD1 の内部のもので、部品からは使えない。そこで Tooltip は自分の判定を持つ。行 B1 の長押しで働くボタンは Core の判定にそろえるので（Grill の 7 巡目でオーナーが決定、Issue #912）、2 つの部品が判定をどう共有するかは、行 B1 の設計で決める。Disabled のアンカーには出さない（Avalonia の `ShowOnDisabled` の既定は false、`ToolTip.cs` 76 行目）
- **Select の箱:** 箱はフォーカスでき、選ばれている値を `item(value)` で作って中に見せる。値が変わったら作り直す。値が `options` に無いときも、その値を `item` で見せる。箱は見た目を付けない（§13.1）。一覧が開いている間、フォーカスは一覧の行へ移るので、箱の `Focused` の見た目は消える。開いている箱は `.Open(PaintStyle)` で示す（§7.3「アンカーの Open」、行 P02d4）
- **一覧の見た目（P02d2 の 2 つ目の PR で決めた）:** 一覧の行は、`item(option)` が作る要素そのもので、部品が包まない。行はフォーカスでき、使えない選択肢の行は Disabled なので、行の見た目はアプリが `item` の `.Hovered`・`.Focused`・`.Disabled` で付ける。箱の中の要素はフォーカスできないので、`.Focused` の見た目は出ない。一覧全体の見た目（背景・枠・余白）は `SelectOptions.Panel` で付ける。設計の最初の版の API では、アプリが一覧の背景も行の強調も付けられなかった。§13.1 のメニューは `panel` が見た目で、同じ考え方である
- **閉じているときのキー**（Avalonia の `ComboBox.cs` 258〜292 行目。Windows の標準のコンボボックスも同じ）:
  - 上下キーで、開かずに値を次と前の使える選択肢に変える。端で止まる。値が `options` に無いときは、下キーで最初の、上キーで最後の使える選択肢にする
  - Alt+上下キーと F4 で開閉する。Enter と Space で開く
  - Flutter の `DropdownButton` は Enter と Space で開くだけで、GPUI には標準の Select が無い（チェック付きの項目を並べたメニュー、`ui/src/components/dropdown_menu.rs`）
- **開いているとき:**
  - 選ばれている選択肢にフォーカスを置き、見える所までスクロールする（Avalonia の `ComboBox.cs` 525〜537 行目、Flutter の `DropdownButton`）。値が無いときは、最初の使える選択肢に置く
  - 上下キーで次と前の使える選択肢へフォーカスを移し、端で止まる（Avalonia は `WrapFocus` が false）。Home・End で最初と最後、PageUp・PageDown で一覧の高さ分だけ移る。§13.1 のメニューは端で回るが、Select は Windows のリストと同じく止める
  - フォーカスを動かしても値は変えない。Enter・Space・押下で値を決めて閉じ、フォーカスを箱に戻す
  - Esc と外の押下は、値を変えずに閉じる。外の押下は消費し、下のノードに届けない（`PopupOptions.ConsumeOutsidePress`）。Avalonia の `ComboBox` も、一覧の外の押下を後ろへ届けない。届けると、一覧が開いている間に箱を押したとき、閉じた直後の押下が箱を開き直す（P02d2 の 2 つ目の PR で決めた）。Tab は、閉じてから箱からフォーカスを次へ進める（Avalonia は Tab を処理済みにしない、`ComboBox.cs` 277〜280 行目）
  - ポインタが入った選択肢はフォーカスを取る（§13.1 の `MenuItem` と同じ）
- **開く場所と幅:** 箱の下に開き（`PopupPlacement.Below`）、一覧の幅は箱の幅以上にする（Avalonia の `ComboBox.xaml` 163 行目、Flutter の `DropdownMenu`）。高さが `MaxDropDownHeight`（既定 200 px、Avalonia の `ComboBox.cs` 54 行目）を超えたら、一覧の中でスクロールする。Flutter の `DropdownButton` の、選ばれている項目を箱に重ねる置き方は採らない
- **文字で探す:** `TextOf` があるとき、打った文字で始まる使える選択肢を探す。続けて打った文字は、前の文字から 1 秒以内ならつなげて探す。閉じていれば値を変え、開いていればフォーカスを移す（Avalonia の `SelectingItemsControl.cs` 631〜650 行目。Windows のリストも同じ）。大文字と小文字は区別しない
- **アクセスキーの書き方:** `AccessText("_File")` は、`_` の次の文字をアクセスキーにし、`_` を取り除いた文字を描く。`__` は `_` そのものを描く（Avalonia の `AccessText.cs` 140・143 行目、WPF も同じ。Flutter は `&`、`material/menu_anchor.dart` 2986 行目。GPUI には無い）。キーの文字は大文字と小文字を区別しない。`MenuItem` と `SubmenuItem` は、中身の部分木の最初の `AccessText` からキーを読む
- **下線を見せるとき:**
  - Windows の「キーボードの合図を常に表示する」（`SPI_GETKEYBOARDCUES`）が on なら、常に見せる。off なら、Alt の Down と、キーで開いたメニュー（Shift+F10、アプリケーションキー、メニューの Enter と右キー）で見せ始め、ポインタの押下で隠す。メニューで見せ始めたものは、そのメニューが閉じたら隠す
  - 比べた 3 つは、この設定を読まない。Avalonia は Alt を押してから押下かメニューが閉じるまで見せ（`AccessKeyHandler.cs` 199〜201 行目、`AccessText.cs` 70 行目）、Flutter は Alt を押している間だけ見せる（`menu_anchor.dart` 3134〜3139 行目）。Windows の標準のメニューは、この設定に従う
  - 見せるかどうかは窓ごとの状態で、`AccessText` はそれを読んで、キーの文字に下線の範囲（§4.8 の装飾、`DecorationLines.Underline`）を付ける。ヘッドレスでは `HeadlessOptions` で設定を選ぶ
  - 実装で決めた形（P02d2 の 3 つ目の PR）: 設定は `TextEditingSettings.KeyboardCues` として、欄の設定と同じく窓が読み、`WM_SETTINGCHANGE` で読み直す。木は、設定・Alt・メニューの 3 つから見せるかどうかを 1 つの signal にまとめ、`AccessText` はその signal を読んで書き直す。「キーで開いたメニュー」は、開いたときに最後の入力がキーボードだったメニューとする（`FocusManager.LastInputWasKeyboard`）。Shift+F10、アプリケーションキー、Enter と右キーで開くサブメニュー、アプリがキーで開く `Menu` のどれも、この 1 つの規則に入る
- **開いたメニューの中の文字:** 開いたメニューでは、Alt と Shift の有無によらず（Control と Meta が無いとき）、打った文字で項目を選ぶ。文字はキーの `KeyChar`（配列どおりの文字）で比べる（Avalonia の `MenuItemAccessKeyHandler.cs` 22〜34 行目。Windows の標準のメニューも同じ。Flutter は Alt+文字が要る）。そのパネルの使える項目のうち、キーが合うものが 1 つなら、選ぶかサブメニューを開いて最初の項目にフォーカスする。複数あれば、選ばずに今のフォーカスの次のものへフォーカスを移し、端では最初に戻る（Avalonia の `DefaultMenuInteractionHandler.cs` 86〜90 行目）。合うものが無ければ何もしない
- **確かめ方:**
  - `XylemUI.Primitives.Tests`: Tooltip の出るまでの時間・続けて移ったとき・隠れる 6 つの場合・置き場所・同時に 1 つ・スコープを積まないこと・長押し。Select の閉じているときと開いているときのキーの表の各行・使えない選択肢・値が無いとき・決めると取り消し・文字で探す。アクセスキーの `_` と `__`・下線を見せる 3 つの場合・1 つと複数の文字。アクセスキーのテストは、`AccessText` が文字の葉を作り HarfBuzz が要るので、Windows の `XylemUI.Desktop.Tests` に置く（P02d2 の 3 つ目の PR）
  - golden: Tooltip と、開いた Select の 2 枚（`HeadlessPixelTests`）
  - 費用（`XylemUI.E2E`）: Tooltip を出すフレームと、開いた Select の中でキーとポインタで移るフレーム。後の 2 つは割り当て 0

**窓全体のアクセスキー・Label・メニューバー（行 P02d3、P02d3 の Grill、Issue #573）:** P02d2 のアクセスキー（上の節）の上に作る。比べた版は Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3。Flutter と GPUI には、メニューの外のアクセスキーも、Alt で選ぶメニューバーも無い（Flutter の `MenuBar` は Alt を押している間に下線を見せるだけ）。

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element MenuBar(params ReadOnlySpan<Element> items);
public static Element MenuBarItem(Element content, Func<Element> panel);   // content の AccessText がキー
public static Element Label(Element content, Element target);              // content の AccessText がキー
```

- **窓全体のアクセスキーの相手:** `AccessText` は窓のどこにあってもキーを登録する。キーで何をするかは、文字のノードから根へたどって最初に見つかった相手で決める
  - `MenuBarItem`: そのメニューを開き、最初の項目にフォーカスする
  - ボタン（`Primitive.Button`）: クリックする
  - `Label`: `target` にフォーカスを移す
  - それ以外のフォーカスできるノード: フォーカスを移す
  - Avalonia は、ボタン・ラベル・タブ・メニューの項目が相手を決め（`AccessKeyPressed` の祖先のハンドラ）、相手の無い `AccessText` は何もしない（`Avalonia.Base/Input/AccessKeyHandler.cs` 382 行目）。最後の「フォーカスできるノード」は Avalonia に無い追加で、相手の無い文字のキーが黙って効かないのを避ける
- **`Label`:** アクセスキーと、左ボタンの押下で、`target` にフォーカスを移す（Avalonia の `Label.cs` 44〜47・74〜80 行目）。`Label` 自身はフォーカスを取らない
- **探す範囲:** 窓全体（主の木と、開いているポップアップ）から探す。モーダルのダイアログが開いている間は、その中だけから探す。Avalonia は窓（TopLevel）全体から探し、モーダルかどうかで絞らない。絞らないと、ダイアログの外のボタンがキーで押される。開いたメニューと、選んだ状態のメニューバーの中では、上の節の「開いたメニューの中の文字」を先に使い、どの項目にも合わない文字は窓全体のアクセスキーにしない。メニューの後ろのボタンが、メニューを開いたまま押されないためである。Win32 も、メニューが開いている間に項目に合わないキーが来ると `WM_MENUCHAR` を送り、既定の戻り値（`MNC_IGNORE`）はその文字を捨てる（Microsoft Learn の「WM_MENUCHAR message」）
- **Alt:** メニューの外では Alt+文字が要る。Ctrl+Alt（AltGr）は除く（Avalonia の `AccessKeyHandler.cs` 235〜238 行目）。文字だけでよいのは、開いたメニューと、選んだ状態のメニューバーの中だけである
- **同じキーと、使えないもの:** 同じキーの相手が複数あるときは、何もせず、今のフォーカスの次の相手へフォーカスを回す。ボタンも押さない（Avalonia の 342〜346・357 行目）。Disabled と、見えていないものは飛ばす（401〜402 行目）。フォーカスを回す先には、フォーカスを取れる相手だけを入れる。選んでいないメニューバーの項目はフォーカスを取らないので入らない（PR #584 のレビュー）
- **処理する時:** フォーカスのあるノードの経路を流し終えた後の、既定の動作として処理する（§7「キーの入力とフォーカス」の 4 つ目）。Alt+文字を自分で使う部品があれば、そちらが先に受ける。文字の欄は Alt+文字を命令にしないので、欄にフォーカスがあってもアクセスキーが効く
- **メニューバーの形:** `MenuBar` は `MenuBarItem` を横に並べる。項目は見た目を付けず、パネルは §13.1 のメニューと同じもの（`panel` がメニューの見た目）である。開いている項目は、`.Open(PaintStyle)` で強調できる（§7.3「アンカーの Open」、行 P02d4）。Avalonia は `Menu` と上の段の `MenuItem`、Flutter は `MenuBar` と `SubmenuButton` の形である
- **選んだ状態:** Alt だけを押して離すか F10 で、メニューバーを選んだ状態にし、最初の項目を強調して、メニューは開かない。Windows の標準のメニューバーと Avalonia（`AccessKeyHandler.cs` 256〜263 行目）の形である。zed の F10 は、最初のメニューを開く（`assets/keymaps/default-windows.json` 662 行目）。Alt が Down の間にほかのキーを押したら、Alt の Up では選ばない（Avalonia の `_ignoreAltUp`、`AccessKeyHandler.cs` 216〜218・256〜258 行目）
- **抜けるとき:** Alt・F10・メニューの開いていないときの Esc で選んだ状態を抜け、選ぶ前にフォーカスしていたノードへフォーカスを戻す。メニューの開いているときの Esc は、メニューだけを閉じ、選んだ状態は残す。Avalonia は Esc でフォーカスを戻さない（`Platform/DefaultMenuInteractionHandler.cs` 496〜506 行目）。zed は閉じるときに前のフォーカスへ戻す（`ui/src/components/popover_menu.rs` 281〜292 行目）
- **選んだ状態のキー:**
  - 左右キーで上の段を移り、端で回る（Avalonia、zed、Windows の標準）
  - 下キー・Enter・Space でメニューを開き、最初の項目にフォーカスする。上キーでも開き、最後の項目にフォーカスする（Flutter の `menu_anchor.dart` の `_SubmenuDirectionalFocusAction`）
  - メニューが開いている間の左右キーは、隣の上の段の項目のメニューを開く
  - 開いたメニューの中で、サブメニューの無い項目での右キーと、1 段目のパネルでの左キーは、隣の上の段の項目のメニューへ移る（Avalonia、Flutter、Windows の標準）
- **ポインタ:** 上の段の項目を押すと、そのメニューを開閉する（3 つとも同じ）。項目にポインタが入っただけでは開かず、ほかのメニューが開いているときだけ、その項目のメニューに切り替わる（3 つとも同じ。Flutter の `menu_anchor.dart` 2189〜2195 行目）
- **Tab:** 選んでいない間のメニューバーは、Tab で止まらない。Flutter はメニューが開くまでフォーカスを取らない（2773〜2777 行目）。Windows の標準も止まらない。Avalonia はバー全体で 1 つの止まり所（`Menu.cs` 40〜42 行目）、zed は項目ごとに止まる
- **実装で決めた細部（Issue #580）:**
  - Alt の Down は、選んだ状態か、メニューの開いているメニューバーを抜け、その Up では選び直さない（Avalonia の `AccessKeyHandler.cs` 203〜214 行目）
  - メニューの項目を選ぶと、メニューを閉じ、選んだ状態も抜けて、前のフォーカスへ戻してから項目の動作を行う
  - 選んだ状態の間に、フォーカスがメニューバーとそのメニューの外へ移ったら（押下や Tab）、フォーカスを戻さずに抜ける
  - Alt だけと F10 は、Tooltip のほかのポップアップが開いている間は選ばない
  - 項目のアクセスキーでメニューを開くと、選んだ状態にもなる。モーダルのダイアログが開いている間は、項目のアクセスキーは効かない
  - メニューバーのメニューの外の押下は、メニューを閉じ、その先のノードへは届かない（`PopupOptions.ConsumeOutsidePress`）。開いている項目を押すと、メニューを閉じるだけで、同じ押下のクリックで開き直さない
- **確かめ方:**
  - `XylemUI.Desktop.Tests`（文字を使うので Windows）: 相手の 4 つの種類、`Label` の押下、モーダルの中だけ、Alt が要ることと Ctrl+Alt、同じキーと使えないもの、欄にフォーカスがあるとき。メニューバーの選んだ状態に入る 2 つと抜ける 3 つ、キーの表の各行、ポインタの開閉と切り替え、Tab で止まらないこと
  - golden: 選んだ状態のメニューバーの 1 枚。開いたメニューバー（開いている項目を `Open` で強調）の 1 枚は、行 P02d4 で撮る

### 13.2 XylemUI.Theme.Fluent

**目標:** Microsoft の **Fluent 2 のデザイントークン**（色・角丸・余白・タイポグラフィ・モーション・エレベーション）に準拠する。モーションのトークンは、8 つの長さ（`durationUltraFast` 50 ms 〜 `durationUltraSlow` 500 ms）と 9 つの 3 次ベジェのカーブ（`curveAccelerate*`・`curveDecelerate*`・`curveEasyEase*`・`curveLinear`）で、Core の `Curve` と `TimeSpan` の定数として持つ（§2.14「カーブ」）。WinUI 3 とピクセル単位で同一の見た目は約束しない。**全OSで同じ見た目**にし、OS ごとにネイティブ風へ切り替えることはしない。トークンは C# の静的な値として持つ。テーマ（ライト・ダーク・ハイコントラスト）の値の形、鍵、切り替え方、部品がテーマに付いていく形は、下の「テーマの土台」に書く。テーマの鍵は既定値を持たない（§2.13「値が無い時」）。この節の前の版は「既定値を持つ」と書き、§2.13 と食い違っていた（行 TH1 で直した。Issue #868）。

**テーマの土台（行 TH1。行は B1・B2 の Grill の 1 巡目で立てた、Issue #860。形は Grill の 4 巡目と 5 巡目、Issue #868・#872 と、設計の Grill、Issue #879 でオーナーが決定）:** 部品の行 B1〜B12 が、同じ形でテーマの見た目を被せるための土台である。決まったことは次のとおりで、下の各項に、どの Issue で決めたかを書く。

- テーマの値は、1 つの不変のオブジェクトを丸ごと差し替える。密度とアクセントの色も、その欄である（Issue #868）
- OS の見た目（明暗、ハイコントラスト、アクセントの色）は、Core の型と鍵として、ウィンドウが根で置く。行 LC1 のロケールと同じ形である（Issue #868）
- 部品は、部品ごとに Effect を 1 つ持ってテーマの変更に付いていく（Issue #872）
- §13.2 の「テーマの鍵は既定値を持つ」を、§2.13 の「値がシグナルの鍵は既定値を持たない」に合わせて直す（Issue #868。上の段落で直した）
- 型と鍵の置き場所、根で置く方法、Windows の読み方、ハイコントラストとアクセントの色と密度、トークンの元、部品の関数の形、Core に足す API、根の箱と題名の棒、部分木の明暗、切り替えの動き、密度の切り替えの割り当て（Issue #879 の Grill でオーナーが決定。それぞれ下の項）

**行 TH1 の手順:**

1. **スパイク:** `UISettings` を、WinRT の投影を使わずに NativeAOT で作って読めるか（`RoActivateInstance` と手で書いた vtable）、`GetColorValue` の `Foreground`・`Accent`・`AccentLight1〜3`・`AccentDark1〜3` が返るかを確かめる。あわせて、明暗とハイコントラストを切り替えた時に届くウィンドウのメッセージを実機で確かめる。OS のアクセントの色から Fluent のブランドの 16 段を作る規則（下の「アクセントの色」）は、このスパイクで読んだ 7 つの色を見て決めた（Issue #899 の Grill でオーナーが決定。`docs/benchmarks/th1-accent-ramp.md`）。題名の棒は、属性 `DWMWA_USE_IMMERSIVE_DARK_MODE` の文書の値 20 で実際に暗く見えるかを確かめる。文書に無い値 19 は Windows 10 の 1809〜1909 のためのものだったので、§1 の最も古い Windows が Windows 11 になった今は試さない（Issue #897 でオーナーが決定）。済んだものは Issue #888 の `docs/benchmarks/th1-os-appearance.md` にある。結果を `docs/benchmarks/` に記録し、変わる所があれば設計を直してから実装に入る（Issue #879 の Grill でオーナーが決定）
2. **実装:** Core（`SystemAppearance`、`WindowAppearance`、アプリが付ける属性 `WindowThemeAttribute` と包みを書く口 `WindowRoot.SetWrapper`、ホストへの窓の口 `WindowSurface`（`SetBackdrop`・`SetDarkTitleBar`）、`BorderPaint`、`WidthFraction`・`HeightFraction`、`MinWidth`）、Desktop と Testing（`WindowSurface` を根で置き、塗る色と題名の棒をホストと Platform に渡す。`HeadlessOptions.RootWrapper`）、Platform.Windows（OS の見た目の読み方、題名の棒）、Generators（`WindowTheme` からモジュール初期化子を書く、XYLEM010・011）、Theme.Fluent（トークンの生成、`FluentTheme`、`FluentRoot`、`RequestForWindow`、`ProvideVariant`）、計測の場面
3. **計測:** 下の「採らなかった形」の場面を本物の部品で測り直す

**テーマの値（Issue #868。置き場所と名前は Issue #879 の Grill でオーナーが決定）:**

```csharp
// XylemUI.Theme.Fluent
public sealed record FluentTheme
{
    public ThemeVariant Variant { get; }                  // Create が決める
    public Density Density { get; }                       // Create が決める
    public Color? Accent { get; }                         // Create が決める。null は Fluent の既定の段
    public required FluentColors Colors { get; init; }    // 中立の色、ブランドの色、状態の色、枠線の色（別名のトークン）
    public required FluentSpacing Spacing { get; init; }  // 余白と隙間。密度で変わる
    public required FluentSizes Sizes { get; init; }      // 部品の高さと線の太さ。密度で変わる
    public required FluentRadii Radii { get; init; }      // 角丸
    public required FluentTypography Typography { get; init; }   // 文字の組（body1・caption1・title1 など）
    public required FluentShadows Shadows { get; init; }  // エレベーションの影。明暗で変わる

    public static Context<IReadOnlySignal<FluentTheme>> Current { get; }   // テーマの鍵。既定値なし
    public static FluentTheme Create(ThemeVariant variant, Density density, Color? accent, HighContrastColors? contrast = null);
    public static void RequestForWindow(IReadOnlySignal<FluentTheme>? theme);          // 下の「窓のテーマ」
    internal static IReadOnlySignal<FluentTheme> UseForControl();                      // 部品が引く。TryUse で引き、無ければ属性を名指しして投げる
    public static Element ProvideVariant(ThemeVariant variant, Func<Element> body);   // 下の「一部だけ別のテーマ」
}

public enum ThemeVariant { Light, Dark, HighContrast }
public enum Density { Standard, Compact }
```

- **1 つのオブジェクト:** 切り替えは、新しい `FluentTheme` を鍵のシグナルに入れることである。トークンごとのシグナルは持たない（下の「採らなかった形」の A）。比べた 3 つでは、Flutter の `ThemeData` が 1 つの不変のオブジェクトで、密度と色の組を欄に持つ（Flutter 3.47.8 の `packages/flutter/lib/src/material/theme_data.dart` 1184 行目の `visualDensity`、1201 行目の `colorScheme`）。zed のテーマも 1 つのオブジェクトで、丸ごと差し替える（zed v1.25.3 の `crates/theme/src/theme.rs` 322〜337 行目の `GlobalTheme` と `update_theme`）。Avalonia は、明暗ごとの資源の辞書を名前で引き、部品の設定ごとに `DynamicResource` で結ぶ（Avalonia 12.1.4 の `src/Avalonia.Themes.Fluent/Controls/Button.xaml` 14〜19 行目）。密度は `FluentTheme` の `DensityStyle`（Normal と Compact）で、Compact の辞書を先に引く（`src/Avalonia.Themes.Fluent/FluentTheme.xaml.cs` 10〜13・72〜77 行目）
- **作り方:** 明暗、密度、アクセントの色は `Create` でしか決めない。`accent` が null なら、Fluent の既定のブランドの 16 段（`brandWeb`）をそのまま使う。`ThemeVariant.HighContrast` で `contrast` が null なら `ArgumentNullException` を投げる（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）。`Light` か `Dark` に `contrast` を渡すと `ArgumentException` を投げる。渡した色はどの欄にも入らず、黙って捨てることになるからである。`FluentRoot` が渡す `SystemAppearance.Contrast` はハイコントラストが off の間は null で、`ProvideVariant` はハイコントラストの親をそのまま置くので、どちらもここで投げない（PR #929 でオーナーが決定）。`accent` のアルファは読まず、赤・緑・青だけで 16 段を作る。theme designer も 16 進の 6 桁だけを読み（`packages/react-components/theme-designer/src/colors/palettes.ts` 148〜153 行目の `hex_to_sRGB`）、OS のアクセントの色は不透明である（PR #929 でオーナーが決定）。この 3 つから、色の段階、余白、部品の高さが決まるので、`with` で 1 つだけを書き換えると、欄の間が食い違う。アプリが色や角丸を変える時は、トークンの組を `with` で差し替える（Flutter の `ThemeData.copyWith` と同じ使い方。`theme_data.dart` 1484 行目）
- **密度（Issue #879 の Grill でオーナーが決定）:** `Standard` と `Compact` の 2 つで、既定は `Standard` である。Avalonia の Fluent と同じ数である。Flutter はデスクトップで既定を compact にし（`theme_data.dart` 3252〜3256 行目）、zed は 3 つ（`crates/theme/src/ui_density.rs` 21〜32 行目、間隔の比は 0.75・1.0・1.25、37〜42 行目）を持つ。Fluent 2 のトークンのパッケージは密度を持たないので（下の「トークンの元」）、`Compact` の余白と部品の高さは Theme.Fluent が決める。値は、行 B1 の設計で WinUI の Compact の寸法を読んでから決める（Issue #879 の Grill でオーナーが決定）。TH1 が持つのは、`Density` の型と、切り替えで値が入れ替わる仕組みまでである。行 B1 が値を決めるまで、`Create` は `Compact` でも `Density` に `Compact` を持ち、余白と部品の大きさは `Standard` のものを使う（PR #929 でオーナーが決定。値の 1 つのオブジェクトを密度ごとに持つ形は、Avalonia の Compact の辞書と同じである）
  - **高さの置き場所（PR #929 のレビューの後でオーナーが決定）:** `FluentSizes` は手で書いた型で、生成した線の太さ `FluentStrokeWidths`（欄 `StrokeWidths`）を持つ。部品の高さはトークンのパッケージに無いので、行 B1 が `FluentSizes` に欄と密度ごとの値を足す。`Compact` の余白は、生成した `FluentSpacing` と同じ欄の別の値なので、行 B1 が手で書く部分の型（生成した型はどれも `partial`）に `Compact` の値を足す。どちらも道具の出力の形を変えない
- **アプリのトークン:** アプリが自分のトークンを足す時は、自分の鍵（`Context<IReadOnlySignal<MyTokens>>`）を作って置く。鍵はオブジェクトなので（§2.13「鍵は文脈のオブジェクト」）、型で引く表は要らない
- **名前:** 型を `Theme` でなく `FluentTheme` にするのは、`XylemUI.*` の名前空間の中では `Theme` が名前空間 `XylemUI.Theme` に当たるからである（`Text` と同じ CS0118、§2.13「名前空間 `XylemUI.*` の中から `Text` を呼ぶ」）。型と鍵は Theme.Fluent に置く。Core はデザインを持たない（§2.9.1）

**トークンの元（Issue #879 の Grill でオーナーが決定）:** microsoft/fluentui の `packages/tokens`（`@fluentui/tokens` 1.0.0-alpha.24、MIT。リポジトリの `LICENSE`）を、コミット `1f59fc2121f828b57713915f6aa035b4e77c7d47`（2026-10-30。§2.14 のカーブと同じコミット）に固定する。`packages/tokens` は、このコミットの後、2026-11-12 の `f9720c35` まで変わっていない（`git diff` で確かめた）。下の行は、どれも `packages/tokens/src/` からの道のりで、このコミットで読んだ。道具（`tools/FluentTokensTool`、`tools/FluentIconsTool` と同じ扱い、§5.0.4）が TypeScript の値の表を読み、C# の静的な値を生成して、生成したもの（`src/XylemUI.Theme.Fluent/FluentTokens.g.cs`）をリポジトリに置く。

| 入るもの | ファイルと行 | `FluentTheme` のどこへ |
| --- | --- | --- |
| 中立の色の段（`grey` の 2〜99） | `global/colors.ts` 6〜57 行目 | 別名のトークンが引く。直には欄にしない |
| ブランドの色の 16 段（`brandWeb` の 10〜160） | `global/brandColors.ts` 3〜20 行目 | アクセントの色が無い時の既定の段 |
| ハイコントラストの 8 色（`hcCanvas` など） | `global/colors.ts` 128〜142 行目 | OS の 8 色に置き換える（下の「OS の見た目からテーマを選ぶ」） |
| 明の別名の色（184 個、`colorNeutralForeground1` など） | `alias/lightColor.ts` 7〜192 行目（`generateColorTokens(brand)`） | `Colors`（`Light`） |
| 暗の別名の色（184 個） | `alias/darkColor.ts` 7〜192 行目 | `Colors`（`Dark`） |
| ハイコントラストの別名の色（184 個） | `alias/highContrastColor.ts` 17〜202 行目 | `Colors`（`HighContrast`） |
| 状態の色（成功・警告・危険）と色の組 | 色の元は `global/colorPalette.ts`（41〜49 行目の `statusSharedColors`、82〜86 行目の `mappedStatusColors`）。状態の名前と色の対応は `statusColorMapping.ts`（`src/` の直下。success は green、warning は orange、danger は cranberry）。明・暗・ハイコントラストの欄は `alias/lightColorPalette.ts`・`darkColorPalette.ts`・`highContrastColorPalette.ts` | `Colors` の状態の欄 |
| 余白（`spacingHorizontal*`・`spacingVertical*`、0〜32 px の 11 段） | `global/spacings.ts` 4〜44 行目 | `Spacing`（`Standard`） |
| 線の太さ（1〜4 px） | `global/strokeWidths.ts` 3〜8 行目 | `Sizes.StrokeWidths` |
| 角丸（0〜40 px と円） | `global/borderRadius.ts` 3〜15 行目 | `Radii` |
| 文字の大きさ・行の高さ・太さ | `global/fonts.ts` 3〜36 行目 | `Typography` が引く |
| 文字の組（`body1` から `display` までの 17 個） | `global/typographyStyles.ts` 7〜110 行目 | `Typography` |
| 影（`shadow2`〜`shadow64` とブランドの影） | `utils/shadows.ts` 6〜15 行目。色は別名の `colorNeutralShadowAmbient`・`colorNeutralShadowKey`（`alias/lightColor.ts` 184〜185 行目など） | `Shadows` |
| 組み立て方 | `utils/createLightTheme.ts`・`createDarkTheme.ts`・`createHighContrastTheme.ts` 11〜33 行目 | `Create` が同じ順に組む |

- **別名の色の作り方:** 明と暗の別名の色は、ブランドの段（`brand[80]` など）と中立の段を引く関数である（`alias/lightColor.ts` 7 行目の `generateColorTokens(brand)`、たとえば 124 行目の `colorBrandBackground: brand[80]`）。道具は、この関数を「どの段を引くか」の表として C# に写し、`Create` が、アクセントの色から作った 16 段に当てて色を決める。表は道具が作るので、手で写さない
- **ハイコントラスト:** 別名の色のほとんどは 8 つの色を引く（`alias/highContrastColor.ts` 4〜14 行目の import）。行の末尾のコメントが CSS のシステムの色の名前を持つ（`Canvas`・`CanvasText`・`Highlight`・`HighlightText`・`ButtonFace`・`ButtonText`・`GrayText`・`LinkText`。たとえば 41・43・77・134 行目）。道具はこの名前で、OS の 8 色（Windows の `COLOR_WINDOW`・`COLOR_WINDOWTEXT`・`COLOR_HIGHLIGHT`・`COLOR_HIGHLIGHTTEXT`・`COLOR_3DFACE`・`COLOR_BTNTEXT`・`COLOR_GRAYTEXT`・`COLOR_HOTLIGHT`）に当てる。8 色を引かないものは、決まった値のまま写す。透明（`'transparent'`。110・117・121 行目の `colorSubtleBackground`・`colorSubtleBackgroundInverted`・`colorTransparentBackground`）、幕の半透明の黒（132 行目の `colorBackgroundOverlay: blackAlpha[50]`）、影の 8 つの色（194〜201 行目の `rgba(...)`）である
- **使わないもの:** 文字の書体（`global/fonts.ts` 38〜44 行目の `fontFamilyBase` は Web の並び）は使わず、§13.2「フォントとアイコン」の OS のフォントにする。モーション（`global/durations.ts`・`curves.ts`）は明暗で変わらないので、テーマの値に入れず静的な値で持つ（§2.14「カーブ」）。Teams と Office の段（`brandTeams` など）と、Teams 用の別名（`alias/teamsDarkColor.ts`）は使わない
- **ファイルの置き場所（PR #929 でオーナーが決定）:** アイコンの JSON と同じ形にする（§5.0.4「フォントの置き場所」）。道具が読む 17 個のファイル（上の表のファイルと、`sharedColorNames.ts`）を、`vendor/versions.lock` に 1 つずつ、固定したコミットの `raw.githubusercontent.com` の URL と SHA-256 で書く。`vendor/build.ps1` が取って確かめ、`vendor/out/fluent/tokens` に `packages/tokens/src/` からの道のりのまま置く。TypeScript のファイルはリポジトリに入れず、生成したものだけを入れる
- **読み方:** 道具は、各ファイルを全部、行ごとに読む。どの行も、読む行（要素、別名の色、テンプレート、上書き、影、名前）か、どのファイルにもあってよい行（空の行、コメント、import）か、固定したコミットのファイルにある JavaScript の枠の行（読む関数ごとに一覧で持つ。`reduce` の呼び出しや `return Object.assign(acc, …)` など）でなければ止まる。読まないオブジェクト（`fonts.ts` の書体、ほかの製品のブランドの段、人の色の組）とパレットの人の色のテンプレートは、閉じる行まで丸ごと飛ばす。ほかに、184 個でない別名の色のファイル、明と名前の組が違う暗かハイコントラストの色、コメントの CSS のシステムの色と引く定数が合わない行でも止まる。新しいコミットで `Object.assign(colorStatusTokens, …)` のような文が足されても、黙って落とさないためである（PR #929 のレビュー）
- **欄の名前（PR #929 でオーナーが決定）:** 生成した型（`FluentColors`・`FluentSpacing`・`FluentStrokeWidths`・`FluentRadii`・`FluentTypography`・`FluentShadows`。どれも `sealed partial record`）の欄は、トークンの名前を PascalCase にしたものである（`colorNeutralForeground1` は `ColorNeutralForeground1`、`borderRadius2XLarge` は `BorderRadius2XLarge`、`body1` は `Body1`、`shadow4Brand` は `Shadow4Brand`）。Fluent の文書、TypeScript、C# で同じ名前になる。Fluent v9 のアプリも `tokens.colorNeutralForeground1` と書く（`packages/tokens/src/tokens.ts` 5 行目）。`borderRadius2XLarge` は、接頭辞を残さないと C# の名前にならない
- **半透明の色（PR #929 でオーナーが決定）:** `rgba(...)` のアルファは、255 を掛けて最も近い整数に丸め、ちょうど半分は 0 から遠い方にする（`0.12` は 31、`0.5` は 128）。`'transparent'` は透明の黒、`'#00000000'` は 8 桁の 16 進として読む
- **色の組は状態の色だけ（PR #929 でオーナーが決定）:** `Colors` に入る色の組は、状態の 7 色（`statusSharedColors` の red・green・darkOrange・yellow・berry・lightGreen・marigold。`colorPalette{Red,…}*` の 66 個）と、状態の色（`colorStatus{Success,Warning,Danger}*` の 32 個）である。人の 28 色（`personaSharedColors`、`global/colorPalette.ts` 51〜80 行目）は入れない。これを使う部品は §13.1 の行 B11 の人のアイコン（Avatar）で、Fluent v9 の Avatar は名前から選ぶ色にこの組を使う（`packages/react-components/react-avatar/library/src/components/Avatar/useAvatarStyles.styles.ts` 262〜478 行目に 90 個）。人の色の組は、行 B11 が Avatar と一緒に道具に足す
- **ライセンス（PR #929 でオーナーが決定）:** トークンの値は fluentui の MIT で、リポジトリの `LICENSE` を `src/XylemUI.Theme.Fluent/LICENSE-FluentUI.txt` に置いた（アイコンの `LICENSE-FluentSystemIcons.txt` と同じ形）。ブランドの 16 段の色の変換（`CieLab`）は、theme designer の `colors/csswg.ts` を写したもので、そのファイルの元は CSS Color 4 の見本のコード（`drafts.csswg.org/css-color-4/conversions.js`。W3C Software and Document License）と、色域に収める関数（Lea Verou の `css.land` の `lch/lch.js`。MIT）である。曲線の点の取り方（`BrandRamp`）は `colors/geometry.ts` を写したもので、そのファイルは関数の多くを three.js（MIT）から移したと書く。この 3 つの表示を `src/XylemUI.Theme.Fluent/LICENSE-ColorConversions.txt` に置く（§9。three.js は PR #929 のレビュー）

**テーマの鍵（Issue #868。根で置く方法は PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** `FluentTheme.Current`（`Context<IReadOnlySignal<FluentTheme>>`）は、既定値を持たない。置かれていない所で `Use` を呼ぶと、`Context` の `InvalidOperationException` を投げる（§2.13「値が無い時」）。Theme.Fluent の部品は `TryUse` で引き、値が無ければ、`[assembly: WindowTheme(typeof(FluentRoot))]` と `HeadlessOptions.RootWrapper` を名指しする文の `InvalidOperationException` を投げる。

- **根で置くもの（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** `XylemUI.Desktop` と `XylemUI.Testing` は Theme.Fluent を参照しない（§2.9.1 の依存の向き）。根の包みは、アプリが選んだ時だけ付く。アプリは自分のアセンブリに `[assembly: WindowTheme(typeof(FluentRoot))]` を書く。`WindowThemeAttribute` は Core の型で、渡す型は `public static Element Wrap(Func<Element> root)` を持つ。アプリ（出力が実行ファイルのアセンブリ）では、Source Generator が、既定のキーの行（§7「既定のキーと動作」の「既定の行を足す所」）と同じモジュール初期化子で `WindowRoot.SetWrapper(FluentRoot.Wrap)` を呼ぶ。呼ぶのは初期化子の最後で、既定のキーの行を登録した後である（Issue #907 でオーナーが決定）。`WindowRoot.SetWrapper` は Core の公開の口で、プロセスに 1 回だけ書ける（別の包みの 2 回目は `InvalidOperationException`。同じメソッドの 2 回目は下の「包みは 1 つ」）。包みは最初の窓が開く前に書く（モジュール初期化子が書く）。デスクトップの窓が `Mount` で包みを読むと（`XylemApp.OpenWindow` が窓ごとに 1 度 `WindowRoot.ReadWrapper` を呼ぶ）、読んだ印が付き、その後の `SetWrapper` は、包みが無かった時も、「包みは最初の窓より前に書く」と書いた `InvalidOperationException` を投げる。開いた窓が包まれないまま、テーマの値を読む部品が後で落ちるのを、書いた所で止めるためである。ヘッドレスのアプリは包みを読まないので、印を付けない。値と印は 1 つの不変の値にまとめて `Interlocked.CompareExchange` で入れ替え、どのスレッドのモジュール初期化子とも食い違わない（Issue #907 でオーナーが決定）。包みは、`Mount` が渡す「根の関数を走らせる関数」をちょうど 1 度呼ぶ。2 度目の呼び出しは、根の関数をもう 1 度走らせる前に `InvalidOperationException` を投げ（親の無いノードを木に残さない）、呼ばずに戻った包みは、戻った後で `Mount` が `InvalidOperationException` を投げる。どちらも、包みが投げた時と同じく、根の Scope を残さず `UiTree.Current` を戻す（Issue #907 でオーナーが決定）。読むのはデスクトップのホスト（`XylemApp.Run` の窓の `Mount`）だけで、ロケールと OS の見た目を置いた内側で包みを呼び、その中でアプリの根の関数を呼ぶ。`XylemApp.OpenWindow` が `WindowRoot.ReadWrapper()` を読んで窓の核の `Mount` に渡す配線は、行 TH1 の 2 つ目の PR が入れる。値を書く生成器（3 つ目の PR）より先に入るが、値が無い間は包まないので、Windows の振る舞いは変わらない（Issue #907 でオーナーが決定）。行 MW1 からは、`XylemApp.OpenWindow` と `Window` の要素で開いたどの窓の `Mount` も読む（§6.0.1「テーマの根の包み」）。Theme.Fluent を参照するだけ（アイコンだけを使う `benchmarks/XylemUI.E2E` など）では何も包まず、トークンとテーマの型はトリミングで落ちる
  - **前の決定を改めた:** Issue #879 の 1 巡目は、Theme.Fluent が自分の包みを属性で示し、参照するだけで登録される形と、包みを依存の順に重ねる形を決めていた。PR #882 のレビューで、参照だけで包むとアイコンだけを使うアプリも包まれてトークンが残ること、包みが 2 つあると窓の背景と題名の棒の持ち主が 2 つになることが分かり、オーナーが改めた（`docs/design-decisions.md`「デザインシステム / Gallery」の TH1 の Rejected）
  - **包みは 1 つ:** 窓の背景と題名の棒を持つ包みは 1 つである。アプリのアセンブリに `WindowTheme` が 2 つあれば、生成器がビルドのエラー XYLEM010 を出す。XYLEM010 は 1 つだけで、2 つ目の属性の場所に出し、文は名指されたすべての型を挙げる（Issue #907 でオーナーが決定）。属性は `AllowMultiple = true` にする。既定の `false` では 2 つ目がコンパイラの CS0579 になり、XYLEM010 の出る場面が無いからである（Issue #907 でオーナーが決定）。属性が 2 つの時は、どちらの `Wrap` も `SetWrapper` に渡さない。行 PL1 の XYLEM008 がどのホストも登録しないのと同じである（Issue #907 でオーナーが決定）。2 つのうち 1 つが無効な時は、両方の診断を出す。XYLEM010 は 2 つ目の属性の場所で両方の型を名指し、XYLEM011 は無効な方の属性の場所に出る（Issue #907 でオーナーが決定）。渡した型に `Wrap` が無ければ XYLEM011（エラー）である。`Wrap` は、static で、抽象でも仮想でもなく（インターフェースの `static abstract` と `static virtual` は、インターフェースの名前からは呼べない）、ジェネリックでなく、`Func<Element>` を値で 1 つ受けて `Element` を返し、アプリのアセンブリから呼べればよい。型は null 許容の注釈を見ずに比べる（`Func<Element>? root` も通す。PR #942 のレビュー）。引数が名前のある型でない属性（`typeof(T[])`、`null`）も、飛ばさずに XYLEM011 にし、XYLEM010 の数に入れる（PR #942 のレビュー）。アプリ自身の internal の型の internal の `Wrap` も通す。XYLEM007 の `AddDefaults` と同じ判定である（Issue #907 でオーナーが決定）。実行ファイルでないアセンブリに書いた属性は、何も起こさない。番号は `src/XylemUI.Generators/ActionTableGenerator.cs` の XYLEM001〜007 の続きで、XYLEM008 と 009 は行 PL1 のもの（PR #883）である。重ねる順は無い。同じメソッドの `SetWrapper` の 2 回目は、窓が読んだ後でも何もしない。アプリの実行ファイルを参照するテストの実行ファイルでは、両方に同じ `[assembly: WindowTheme]` があり、2 つのモジュール初期化子が同じ `Wrap` を書くためである。同じかどうかはデリゲートの等しさ（同じメソッドと同じ対象）で決める。別のメソッドの 2 回目（違うテーマを選んだ 2 つの実行ファイル）は、窓が読む前でも後でも `InvalidOperationException` を投げる（Issue #907 でオーナーが決定）
  - **ヘッドレスとテスト:** `HeadlessApp` は `WindowRoot.SetWrapper` の値を読まない。テストは `HeadlessOptions.RootWrapper`（`Func<Func<Element>, Element>?`、既定は null で包まない）で包みを渡す（`new HeadlessOptions { RootWrapper = FluentRoot.Wrap }`）。xUnit v3 のテストのプロジェクトも実行ファイルなので、生成器が書いた値がテストのプロセスに残っても、テストの結果は変わらない。生成器の振る舞い（1 つ、2 つ、`Wrap` が無い、ライブラリ）は `XylemUI.Generators.Tests` で確かめる
  - **比べた 3 つ:** どれも、アプリがテーマを選んで根に置く。Flutter はアプリが `MaterialApp` を書き、その `theme`・`darkTheme`・`highContrastTheme`・`themeMode`（`packages/flutter/lib/src/material/app.dart` 425・447・460・502 行目）から選んだテーマを、子の上に `Theme` か `AnimatedTheme` で置く（1019〜1020・1056〜1065 行目）。Avalonia はアプリの資源か書式に `FluentTheme` を書く（ControlCatalog の `samples/ControlCatalog/App.xaml` 32 行目）。zed はアプリの初期化で `theme::init` を呼び、テーマを置く（`crates/theme/src/theme.rs` 125〜145 行目）
- **`FluentRoot.Wrap` がすること:** ウィンドウの OS の見た目のシグナルを `SystemAppearance.Current.Use()` で引き、窓のテーマを作る `Computed` を、テーマの鍵に置く。窓のテーマは、アプリが窓に求めたテーマ（下の「窓のテーマ」）があればそれ、無ければ OS の見た目から作ったテーマである（下の「OS の見た目からテーマを選ぶ」）
- **窓のテーマ（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** アプリは、根の関数の中（またはその窓の木のハンドラや Effect の中）から `FluentTheme.RequestForWindow(IReadOnlySignal<FluentTheme>? theme)` を呼び、その窓のテーマを求める。値は窓ごとで、`FluentRoot.Wrap` が窓ごとに作る `Signal<IReadOnlySignal<FluentTheme>?>` に入る（Theme.Fluent の中の鍵で引く）。2 回目の呼び出しは前の値を置き換える。null を渡すと、OS の見た目から作ったテーマに戻る。包みの無い窓で呼ぶと、`WindowTheme` の属性を名指しする `InvalidOperationException` を投げる。求めたテーマは、根の箱の背景と文字の色、題名の棒、窓の中のすべての部品に効く。Avalonia の窓の `RequestedThemeVariant`（`src/Avalonia.Controls/TopLevel.cs` 401〜406 行目）に当たる。Avalonia も、求めた値が `Default` なら OS の値に戻る（`src/Avalonia.Base/Styling/ThemeVariant.cs` 87〜99 行目）
- **根の箱（Issue #879 の Grill でオーナーが決定）:** `FluentRoot.Wrap` は、アプリの根の要素を窓いっぱいの箱で包み、その箱の背景と文字の色を、部品と同じ Effect 1 つで窓のテーマ（下の「窓のテーマ」）に合わせる。窓いっぱいにするのは、Core の公開の `WidthFraction(1)` と `HeightFraction(1)` である（§2.13「割合の幅と高さ」。Core の内部を Theme.Fluent に見せない、Issue #907 でオーナーが決定）。箱の背景はトークン `colorNeutralBackground1`、文字の色は `colorNeutralForeground1` で、Fluent v9 の `FluentProvider` が根に塗る 2 つと同じである（microsoft/fluentui `1f59fc2` の `packages/react-components/react-provider/library/src/components/FluentProvider/useFluentProviderStyles.styles.ts` 13〜20 行目。Issue #907 でオーナーが決定）。ホストが木の前に塗る色（§2.13「木の後ろの色は白」）は、この箱の背景の色を使う。根の包みの Effect は、その色を `WindowSurface.SetBackdrop(Color)` でホストに知らせる。`WindowSurface` は Core の型で、ウィンドウが根で置く鍵 `WindowSurface.Current`（`Context<WindowSurface>`、既定値なし）で引く。デスクトップのホストは次のフレームからその色で塗り、ヘッドレスのホストは受けた値を持ってテストに見せる。行 TH1 の 2 つ目の PR の `WindowSurface` は、受けた最後の値を持つだけである。デスクトップのホストが背景の色と題名の棒を塗るのは 5 つ目の PR で、それまでデスクトップの窓は値を読まない（Issue #907 でオーナーが決定）。ヘッドレスでは、`HeadlessApp.Backdrop`（`Color?`、まだ受けていなければ null）と `HeadlessApp.DarkTitleBar`（`bool?`、同じ）が、最後に受けた値である。`HeadlessApp` がホストの状態をプロパティで見せるのと同じ形にする（PR #929 でオーナーが決定。行 TH1 の 2 つ目の PR）。Mica を使う窓（下の「Mica と Acrylic」）では、箱の背景を塗らない
- **題名の棒（Issue #879 の Grill でオーナーが決定）:** Windows では、窓のテーマが `Dark` なら `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE, TRUE)` を、`Light` なら `FALSE` を設定する（learn.microsoft.com の「Support Dark and Light themes in Win32 apps」。この文書は属性の値を 20 とする）。値 20 はビルド 22000 から使えるので（learn.microsoft.com の「DWMWINDOWATTRIBUTE」）、§1 の最も古い Windows でいつも使える。文書に無い 19 で試し直す道は持たない（Issue #897 でオーナーが決定）。ハイコントラストでは、`COLOR_WINDOW` が暗ければ `TRUE` にする。暗いかは、根の箱の背景（ハイコントラストのテーマでは `colorNeutralBackground1` が OS の `Window` の色、上の「トークンの元」の「ハイコントラスト」）に、下の「Windows で読むもの」と同じ Microsoft の明るさの式を当て、$5G + 2R + B \le 8 \times 128$（1,024）なら暗とする。式は文書の `IsColorLight` の `((5 * G) + (2 * R) + B) > (8 * 128)` の否定で、ちょうど 1,024 は暗である（https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-windows-themes 。2026-11-21 に頁で確かめた。頁はこの式を前景の色に当て、前景が明るければ暗いモードと読む。ここでは同じ式を背景の色に当てる。Issue #907 でオーナーが決定）。題名の棒の明暗は、明と暗ではテーマの明暗（`Variant`）に従い、背景の色は見ない。ハイコントラストでだけ背景の色を見る。そのため、`with` で `colorNeutralBackground1` を白に差し替えた暗のテーマでも題名の棒は暗く、黒に差し替えた明のテーマでも明るい（`FluentRootTests.Wrap_ReplacedBackground_TheTitleBarFollowsTheVariant`。PR #950 のレビューの指摘）。`FluentRoot.Wrap` の Effect が `WindowSurface.SetDarkTitleBar(bool)` で明暗を知らせ、ホストが Platform のウィンドウに渡す。渡す口は、ウィンドウの段の契約 `IPlatformWindow` の `void SetDarkTitleBar(bool dark)` である（§6.0。PR #929 でオーナーが決定）。Avalonia も、窓の実装の口（`src/Avalonia.Controls/Platform/ITopLevelImpl.cs` 152 行目の `SetFrameThemeVariant`）で受け、Windows の実装が属性 20 を設定する（`src/Windows/Avalonia.Win32/WindowImpl.cs` 940〜955 行目）。この口は、行 PL1 の窓の契約の PR ではなく、行 TH1 の 5 つ目の PR（#986）で足した。根の箱の色は、窓の核が `WindowFrames` の背景の色として持つ
- **アプリが選ぶ時:** 明暗を OS によらず決める、密度やアクセントの色を変える、自分のトークンを使う、自分のハイコントラストのテーマを使う時は、アプリが自分のシグナルを作り、上の `FluentTheme.RequestForWindow` で窓に求める。`FluentTheme.Current.Provide(自分のシグナル, …)` は部分木だけのためのもので、その中の部品には効くが、窓の背景と題名の棒には届かない（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）。近い方が勝つ（§2.13）。ウィンドウの OS の見た目のシグナルに書き込む口は足さない。ロケールと同じく、OS の変更とアプリの書き込みのどちらが勝つかを決めることになるからである（§4.11「差し替え」）

**OS の見た目（Core。Issue #868。型と鍵の形は Issue #879 の Grill でオーナーが決定）:**

```csharp
// XylemUI.Core
public readonly record struct SystemAppearance(
    ColorScheme Scheme,              // 明か暗か
    bool HighContrast,               // ハイコントラストが on か
    Color? Accent,                   // OS のアクセントの色。読めなければ null
    HighContrastColors? Contrast)    // ハイコントラストが on の時の OS の色。off なら null
{
    public static Context<IReadOnlySignal<SystemAppearance>> Current { get; }   // 既定値なし。ウィンドウが根で置く
}

public enum ColorScheme { Light, Dark }

// Windows 10 と 11 が対応する 8 つのシステムの色（GetSysColor の文書の「Windows 10/11 system colors」）
public readonly record struct HighContrastColors(
    Color Window, Color WindowText, Color Hotlight, Color GrayText,
    Color Highlight, Color HighlightText, Color ButtonFace, Color ButtonText);
```

- **置き方:** 行 LC1 の `WindowLocale`（`src/XylemUI.Core/Localization/WindowLocale.cs`）と同じ形の internal の `WindowAppearance` を Core に置く。ホストがウィンドウごとに 1 つ作り、根の関数を `SystemAppearance.Current.Provide` で包み、OS が変わったら `Update` で入れ直す。シグナルは、値が変わった時だけ知らせる。`HighContrast` と `Contrast` が食い違う値（on で色が無い、off で色がある）は、値を受ける所（`WindowAppearance` を作る時と `Update`、窓の核の `Mount` と `SetSystemAppearance`、`HeadlessApp.StartAsync` の `HeadlessOptions.SystemAppearance` と `HeadlessApp.SetSystemAppearance`）で `ArgumentException` を投げる。食い違った値を通すと、`FluentTheme.Create` が `Light` か `Dark` に渡された色で投げ、原因から離れた所で止まるからである（Issue #907 でオーナーが決定）
- **Windows で読むもの（Issue #879 の Grill でオーナーが決定）:** 明暗は、WinRT の `UISettings.GetColorValue(UIColorType.Foreground)` の色が明るければ暗にする。明るさの式は Microsoft の文書のもの（`((5 * G) + (2 * R) + B) > (8 * 128)`。learn.microsoft.com の「Support Dark and Light themes in Win32 apps」、https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-windows-themes ）である。アクセントの色は `UIColorType.Accent` で読む（Avalonia も同じ、`src/Windows/Avalonia.Win32/Win32PlatformSettings.cs` 50〜51 行目）。ハイコントラストは `SystemParametersInfo(SPI_GETHIGHCONTRAST)` の `HIGHCONTRAST.dwFlags` の `HCF_HIGHCONTRASTON`（learn.microsoft.com の「HIGHCONTRASTW」）で読み、on の時は 8 つの色を `GetSysColor` で読む（`COLOR_WINDOW`・`COLOR_WINDOWTEXT`・`COLOR_HOTLIGHT`・`COLOR_GRAYTEXT`・`COLOR_HIGHLIGHT`・`COLOR_HIGHLIGHTTEXT`・`COLOR_3DFACE`・`COLOR_BTNTEXT`。learn.microsoft.com の「GetSysColor」は、Windows 10 以降ではほかの番号に対応しないと書く）。ハイコントラストの時の明暗は、`COLOR_WINDOWTEXT` が明るければ暗にする
- **WinRT の呼び方:** `UISettings` は、WinRT の投影（CsWinRT）を使わずに、`RoActivateInstance` と手で書いた vtable で呼ぶ（`.cursor/rules/interop.mdc`。Avalonia も自前の `NativeWinRTMethods.CreateInstance` で作る、同じファイルの 50 行目）。NativeAOT で動くことは、上の「行 TH1 の手順」の 1 のスパイクで確かめた（`docs/benchmarks/th1-os-appearance.md`）。作れない時は、明、アクセントの色なしとして読む（§11.2）。この道は古い Windows のためのものではない。`RoActivateInstance` は Windows 11 でも HRESULT で失敗を返しうる呼び出しで、OS の見た目を読めないだけでアプリを止めないためである
- **読み直す時（Issue #879 の Grill でオーナーが決定）:** ほかの設定と同じく、`WM_SETTINGCHANGE` のたびに読み直す。`WM_SYSCOLORCHANGE` と `WM_DWMCOLORIZATIONCOLORCHANGED` でも読み直す（`WM_DWMCOLORIZATIONCOLORCHANGED` は Issue #897 でオーナーが決定）。手順の 1 のスパイク（`docs/benchmarks/th1-os-appearance.md`）では、最初に届くメッセージは、明暗では `WM_SETTINGCHANGE`（lParam が `"ImmersiveColorSet"`）、ハイコントラストでは `WM_SYSCOLORCHANGE`、アクセントの色では `WM_DWMCOLORIZATIONCOLORCHANGED` だった。どれも、届いた時点で値はもう新しかった。アクセントの色の `"ImmersiveColorSet"` は、最初の `WM_DWMCOLORIZATIONCOLORCHANGED` の約 0.3 秒後（307・308・290 ms）に届く。DWM のメッセージで読み直さないと、アクセントの色の変化が約 0.3 秒遅れて見える
  - **同じ値はまとめる:** 1 回の切り替えで、メッセージは最大 10 個届く。読み直した値が前と同じなら何もしない（シグナルは値が変わった時だけ知らせる。上の「置き方」）
  - **`ColorValuesChanged` は使わない:** Microsoft の文書の例は `UISettings.ColorValuesChanged` で知るが、スパイクでは 31 回とも UI スレッドでないスレッドで呼ばれた。ウィンドウのメッセージだけで同じ変化がすべて分かる
- **macOS と Linux:** OS の見た目を読むのは、行 D6（Windows と macOS の OS 統合の Grill）と、その後の OS の行である。行 TH1 は Windows だけを読む（Issue #879 の Grill でオーナーが決定）。読まない OS のホストは、明、ハイコントラストなし、アクセントの色なしを置く
- **ヘッドレス:** OS を読まず、`HeadlessOptions.SystemAppearance`（既定は明、ハイコントラストなし、アクセントの色なし）を使う。テストは `HeadlessApp.SetSystemAppearance` で変える（`SetSystemLocales` と同じ形）
- **比べた 3 つ:** どれも、OS の見た目をデザインシステムより下の層に置く。Flutter は `MediaQueryData` の `platformBrightness` と `highContrast`（`packages/flutter/lib/src/widgets/media_query.dart` 481・652 行目）で、`highContrast` は iOS と Android でしか更新しないと書く（650〜651 行目）。zed は `SystemAppearance` をアプリに 1 つ持ち（`crates/theme/src/theme.rs` 159〜161・196〜201 行目）、ウィンドウの見た目が変わると入れ直してテーマを読み直す（`crates/workspace/src/workspace.rs` 2062〜2068 行目）。GPUI の `WindowAppearance` は明暗の 4 つだけで、ハイコントラストを持たない（`crates/gpui/src/platform.rs` 2740〜2761 行目）。Avalonia は `PlatformColorValues`（`src/Avalonia.Base/Platform/PlatformColorValues.cs` 26〜44 行目）で、Windows のハイコントラストを、配色の名前で明か暗に写すだけで、OS の色を持たない（`Win32PlatformSettings.cs` 54〜71 行目）。XylemUI は、要件 5（ハイコントラスト対応、§1）のために、OS の色を値に持つ

**OS の見た目からテーマを選ぶ（Issue #879 の Grill でオーナーが決定）:** `FluentRoot.Wrap` の `Computed` は、OS の見た目から次のように選ぶ。

- `HighContrast` が on なら、`ThemeVariant.HighContrast` にする。色は、トークンのハイコントラストの別名の色を、OS の 8 つの色に当てて作る（上の「トークンの元」の「ハイコントラスト」）。利用者の選んだ色を使うためである。アプリは、自分のハイコントラストのテーマのシグナルで包めば、それを使える
- そうでなければ、`Scheme` が暗なら `Dark`、明なら `Light` にする
- **アクセントの色:** OS のアクセントの色を使い、無ければ Fluent の既定のブランドの段（`brandWeb`）を使う。OS の色から 16 段を作る規則は、下の「ブランドの 16 段の作り方」に書く
- **ブランドの 16 段の作り方（Issue #899 の Grill でオーナーが決定）:** `Create` は、`accent` の 1 色をキーにして 16 段を作る。曲線は Fluent の theme designer のもの、各段の明度は `brandWeb` のものである。OS の 7 色のうち使うのは `Accent` だけで、`AccentLight1〜3`・`AccentDark1〜3` は読まない。計算の元は、microsoft/fluentui のコミット `1f59fc2`（上の「トークンの元」と同じ）の `packages/react-components/theme-designer/src/` である。下の行はこのディレクトリからの道のりで、このコミットで読んだ。値と確かめた結果は `docs/benchmarks/th1-accent-ramp.md` にある
  1. **色の空間:** CIE Lab で計算し、白は D50（$X_w = 0.96422$、$Y_w = 1$、$Z_w = 0.82521$）である。キーの sRGB（D65）は、成分を 255 で割って線形にし、XYZ にして、Bradford の行列で D50 に移してから Lab にする。出す時は逆の順にたどる（`colors/csswg.ts` 69〜130 行目の sRGB の線形化と行列、359〜384 行目の D65 と D50 の移し、388〜449 行目の Lab と LCH）
  2. **曲線:** キーの Lab を $(L_k, a_k, b_k)$ とする。Lab の中の 2 本の 2 次ベジェを使い、1 本目は黒 $(0, 0, 0)$ からキー、2 本目はキーから白 $(100, 0, 0)$ を結ぶ。制御点は、1 本目が $(L_k (1 - c_d), a_k, b_k)$、2 本目が $(L_k + (100 - L_k) c_l, a_k, b_k)$ で、$c_d = 2/3$、$c_l = 1/3$ とする（`colors/palettes.ts` 176〜193 行目の `curvePathFromPalette`。値は `utils/getBrandTokensFromPalette.ts` 27 行目の既定。PR #900 でオーナーが決定）。theme designer の画面の「Vibrancy」は、この 2 つを同じ値にする入力で、既定は 0 である（`Context/ThemeDesignerContext.tsx` 74〜80 行目、`components/Sidebar/Form.tsx` 103・116 行目）。0 は使わない。キーを `brandWeb` の段 80 にすると、0 ではキーより明るい段の彩度が早く落ち、`brandWeb` との色差（CIE76 の ΔE）が最大 18.7 になる。2/3 と 1/3 なら最大 10.9 である。色相のねじれ（画面の「Hue Torsion」）は 0 で、色相を回す段（`palettes.ts` 163〜168 行目）は省く。0 の時は、省いても結果は同じである（4,105 個のキーの 65,680 段で確かめた）
  3. **点:** 1 本ごとに $t = i / 24$（$i = 0, 1, \ldots, 24$）の 25 点を取り、2 本を続けて並べる。続けて同じ値の点は 1 つにする（`colors/geometry.ts` 51〜57・186〜205 行目。24 は `palettes.ts` 129 行目の、ねじれが 0 の時の値）
  4. **各段の明度:** 段 $s$ の目標は、`brandWeb` の段 $s$（`packages/tokens/src/global/brandColors.ts` 3〜20 行目）の 16 進を、1 の変換で Lab にした $L^*$ である。値は次のとおりで、道具がトークンと同じく固定したコミットの値から求め、生成した C# に定数として置く。定数は小数 10 桁に丸めて書く。`Math.Pow` と `Math.Cbrt` の最後の桁は数学のライブラリで違い、固定した `csswg.ts` を Node v22 で動かすと、16 の目標のうち 7 つで Windows と最後の桁が違った（段 80 は `44.14896900820197` と `…196`。PR #929 のレビュー）。どの目標も、小数 10 桁の 2 つの値の中間から 191 ulp 以上離れているので、どの数学のライブラリでも同じ 10 桁になり、生成したファイルは道具を動かした所に依らない。丸めは目標を最大 5×10⁻¹¹ 動かす。赤が 0・1・16・17・…・240・241 で緑と青がすべての 2,097,152 個のキー（33,554,432 段）で比べると、小数 6 桁に丸めた目標では 83 段の 16 進が変わり、小数 10 桁では 0 段だった（PR #929 のレビューの後の確かめ。numpy で写した同じ計算）。16 進が変わるのは、段の色の成分が `floor(256 x)` の境のごく近くにある時だけで、その数は目標を動かす大きさに比例する。10 桁の動きは 6 桁の 1 万分の 1 なので、すべてのキー（268,435,456 段）で変わる段は、見込みで 0.07 段である。すべてのキーで 0 であることは確かめていない。道具は、1 の変換に `colors/csswg.ts`（69〜130・359〜384 行目）と同じ行列の値を使う。よく使われる 7 桁の行列（Lindbloom の表）では、小数 4 桁目が変わる（段 80 は 44.1486 になる。PR #900 のレビュー）。段の取り出しの結果は変わらないが、定数のテストが記録の値と合わなくなる。10 は 6.8804、20 は 12.5995、30 は 17.6508、40 は 23.3234、50 は 28.6248、60 は 34.0902、70 は 38.4971、80 は 44.1490、90 は 54.0170、100 は 62.8844、110 は 67.6112、120 は 72.0205、130 は 77.9129、140 は 84.0472、150 は 89.5312、160 は 95.4287。theme designer は、この代わりに色相ごとの表（`colors/hueMap.ts` 36 行目）から目標を作る。青では $L^*$ が 0.9〜86.0 になり、暗の `colorBrandForeground1`（`brand[100]`）が `#292929` の上で対比 3.75 になる。そのため、theme designer は暗のこのトークンを `brand[110]` に替える（`utils/getOverridableTokenBrandColors.ts` 70〜75 行目）。XylemUI は、固定したトークンの対応（`brand[100]`）をそのまま使う
  5. **取り出し:** 段を 10 から 160 の順に進める。点の番号を、次の点の $L$ が目標以上になるまで進め、その 2 点の間を、目標の $L$ で Lab の 3 つの成分とも線形に補間する（`palettes.ts` 101〜117 行目）。目標はどれも 6.88〜95.43 で、0 と 100 の間にあるので、補間の分母は 0 にならない
  6. **色域と丸め:** sRGB の外に出た色は、$L$ と色相を保ち、$C$ を二分探索で縮めて縁に置く。幅 0.0001 まで探し、各成分が $-0.000005$〜$1.000005$ の内を中とする（`colors/csswg.ts` 736〜774 行目）。16 進には、各成分 $x$ を $\lfloor 256 x \rfloor$ にして、0 未満を 0、$x \ge 1$ を 255 にする（`palettes.ts` 135〜142 行目）。丸めのため、段の $L^*$ は目標から最大 0.35 ずれる
  - **色の無いキー:** 灰・黒・白のキーは、3 つとも同じ灰色の 16 段になる。$a_k$ と $b_k$ がほぼ 0 なので、曲線は $L^*$ の軸を通る。黒では 1 本目が 1 点に縮み、白では 2 本目を使わないが、どちらも上の手順のままで、特別な扱いは要らない
  - **対比:** Fluent の別名の色が組む 4 組がある。明と暗の `colorBrandBackground` とホバー（`brand[80]` と `brand[70]`）の上の白の文字、白の上の明の `colorBrandForeground1`（`brand[80]`）、`#292929` の上の暗の `colorBrandForeground1`（`brand[100]`）である。この 4 組は、`brandWeb` では 6.66・5.38・5.38・5.18 である。sRGB の各成分を 17 刻みにした 4,096 色と、測った青など 9 色のキーでは、最小が 6.35・5.23・5.23・4.90 だった。どれも WCAG 2.x の 4.5 を超える。明度は D50 の $L^*$ で揃え、WCAG の輝度は D65 の $Y$ なので、色の付いたキーでは 0.3 ほど動く
  - **ハイコントラスト:** ハイコントラストのテーマはブランドの段を使わない（`packages/tokens/src/utils/createHighContrastTheme.ts` 11 行目は引数を持たない）。OS がハイコントラストの間は、7 色が 1 色になる（`docs/benchmarks/th1-os-appearance.md` では、`COLOR_HIGHLIGHT` と同じ `#A1BFDE` になった）。その間にアプリが明か暗を求めると、その 1 色がキーになる。その時も段の明度は目標どおりで、白の文字と `brand[80]` の対比は 5.53 である
  - **OS の 6 段との違い:** 測った青（`#0078D4`）では、段 80 が `#006cc0` になる。WinUI が明のテーマで塗る AccentDark1（`#0067C0`）とほぼ同じで、ΔE は 4.1 である。OS の 6 段は、暗い側で紫へ、明るい側で水色へ色相が回る。この規則は回さないので、端の段は OS の色と離れる（AccentDark3 と段 20 の ΔE が 31.6、AccentLight3 と段 150 が 22.3）
  - **比べたもの:** theme designer は 1 色のキーから 16 段を作る（`utils/getBrandTokensFromPalette.ts` 26〜38 行目）。Avalonia 12.1.4 は、Windows の `UIColorType.Accent` だけを読み（`src/Windows/Avalonia.Win32/Win32PlatformSettings.cs` 51 行目）、6 段は HSL の明度をずらして作る（`src/Avalonia.Themes.Fluent/Accents/SystemAccentColors.cs` 129〜153 行目）。WinUI は 7 色を `UISettings` から読む（microsoft/microsoft-ui-xaml のコミット `9402930` の `dxaml/xcp/components/theminginterop/SystemThemingInterop.cpp` 244〜296 行目）。WinUI は、暗のテーマで AccentLight2 を塗り、その上の文字を黒にする（同じコミットの `controls/dev/CommonStyles/Common_themeresources_any.xaml` 12・125 行目）。Fluent v9 の暗のトークンは `brand[70]` の上に白を置くので、この組は写せない。Flutter 3.47.8 と zed v1.25.3 は、Windows のアクセントの色を読まない（Flutter は `engine/src/flutter/lib/ui/platform_dispatcher.dart` 1722 行目で `platformProvidesSystemColors` が false、GPUI は `crates/gpui_windows/src/util.rs` 160〜170 行目で `Foreground` だけを読む）。キーが 1 色なので、macOS と Linux のアクセントの色（1 色）でも同じ規則で作れ、全OSで同じ見た目になる
- Flutter の `MaterialApp` も、OS の明暗とハイコントラストからテーマを選ぶ（`packages/flutter/lib/src/material/app.dart` 995〜1011 行目）。Flutter はハイコントラストのテーマをアプリが渡す形で、XylemUI は OS の色から作る
- **切り替えの動き（Issue #879 の Grill でオーナーが決定）:** テーマの切り替えは、その場で変える。動きを付けない。Flutter は `MaterialApp` がテーマを動かして変える（`AnimatedTheme`）。動かす形が要る時は、別の行を立てて Grill から始める

**部品がテーマに付いていく形（Issue #872。部品の関数の形は Issue #879 の Grill でオーナーが決定）:** テーマの部品は、Theme.Fluent の静的なクラス `Fluent` の関数で、`XylemUI.Primitives` の見た目のない部品を作り、部品ごとの見た目の record を引数で受け、部品ごとに Effect を 1 つ作る。Effect はテーマのシグナルを読み、部品の見た目をすべて木の setter で書く。

```csharp
// XylemUI.Theme.Fluent（形を示す抜粋。TH1 の欄は下の「TH1 のボタンの値」、残りの欄は行 B1 で足す）
public static class Fluent
{
    public static Element Button(Element content, Action onClick, ButtonAppearance appearance = ButtonAppearance.Standard, ButtonStyle? style = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();   // 作る時に 1 度だけ引く（§2.13「引ける所」）。無ければ属性を名指しして投げる
        Element centered = Elements.Row(content)                           // 中身を縦と横の真ん中に置く Row（下の「中身の位置」）
            .JustifyContent(JustifyContent.Center)
            .AlignItems(AlignItems.Center)
            .HeightFraction(1);
        Element button = Primitive.Button(centered, onClick)               // テーマを引いてから作る（下の「テーマを引く順」）
            .MinWidth(ButtonLooks.MinWidth);                                // 最小の幅 96 はどのテーマでも同じなので、作る時に 1 度だけ書く
        ButtonLooks? applied = null;
        _ = Effect.Create(() =>
        {
            ButtonLooks looks = ButtonLooks.Of(theme.Get(), appearance);   // テーマごとに 1 度作った見た目を返す。割り当てない
            FluentTextStyle label = theme.Get().Typography.Body1Strong;    // 太さ 600、大きさ 14、行の高さ 20（下の「文字のスタイル」）
            _ = centered                                                    // 中身の文字の葉が受け継ぐ（§3.2「容器が渡す文字のスタイル」）
                .FontWeight(label.Weight)
                .FontSize(label.FontSize)
                .LineHeight(label.LineHeight);
            _ = button
                .Background(style?.Background ?? looks.Background)        // アプリの record の値のある欄が勝つ
                .BorderPaint(style?.Border ?? looks.Border)
                .Foreground(style?.Foreground ?? looks.Foreground)
                .CornerRadius(style?.Radius ?? looks.Radius)
                .Hovered(style?.Hovered ?? looks.Hovered)
                .Pressed(style?.Pressed ?? looks.Pressed)
                .FocusVisible(looks.FocusVisible)                           // ButtonStyle に欄は無い（下の「TH1 のボタンの値」）
                .Disabled(style?.Disabled ?? looks.Disabled);
            if (applied is null || applied.Padding != looks.Padding || applied.BorderWidth != looks.BorderWidth)
            {
                // レイアウトの値（余白と枠の幅）は、変わった時だけ書く。Border は幅と色を書き、色は上の BorderPaint が毎回書き直す
                _ = button
                    .Padding(looks.Padding.Horizontal, looks.Padding.Vertical)
                    .Border(looks.BorderWidth, style?.Border ?? looks.Border);
            }

            applied = looks;
        });
        return button;
    }
}
```

- **クラスの名前:** `Fluent.Button(...)` と、クラスの名前を付けて呼ぶ。`Primitive` と同じ名前の関数（`Button` など）を `using static` で並べると、C# は、省いた引数の無い方（`Primitive.Button(content, onClick)`）を黙って選ぶ（省略できる引数を埋める候補より、埋めない候補が良いとする規則）。そのため、`using static XylemUI.Theme.Fluent.Fluent;` は勧めず、例とテンプレートは `Fluent.` を付けて書く。`XylemUI.Theme.*` の名前空間の中では `Fluent` が名前空間 `XylemUI.Theme.Fluent` に当たるので、Theme.Fluent の外の `XylemUI.Theme.*` のコードは型の名前を名前空間から書く
- **テーマを引く順（Issue #907 でオーナーが決定）:** 部品の関数は、テーマを `UseForControl` で引いてから、見た目のない部品を作る。テーマが無くて投げる時に、親の無いノードを木に残さないためである（§13.2「根で置くもの」の、包みが根の関数を 2 度呼ぶ時と同じ考え）。引数の確かめ（null のハンドラ、範囲外の `ButtonAppearance`）も、ノードを作る前にする
- **Effect は部品に 1 つ:** 見た目の欄がいくつあっても、Effect は 1 つである。Effect は今の Scope が持ち、部品を消すと一緒に消える（§2.3）。最初の実行で見た目を書くので、作る時の書き方と切り替えの書き方は同じコードである
- **setter:** 塗りの setter（背景、枠の色、文字の色、角丸、疑似状態の見た目）は、同じ値なら何もせず、割り当てない（§2.13「Signal とノード」）。だから、明暗の切り替えは Paint の変更だけで、レイアウトは走らない。レイアウトの値（余白、高さ）は、前のテーマと違う時だけ書く。密度を変えた時だけレイアウトが走る。部品の種類ごとの見た目（`ButtonLooks` など）は、テーマの値ごとに 1 度だけ作って持ち、Effect の中では作らない。切り替えで割り当てないためである（スパイクの場面も同じ形で 0 バイトだった）
- **密度の切り替えの割り当て（Issue #879 の Grill でオーナーが決定）:** `Padding` はレイアウトのスタイルを書き換える関数を `Layout` に渡すので（`src/XylemUI.Core/Elements/ElementExtensions.cs` 53〜58 行目）、密度を変えると部品ごとに割り当てる。定常のフレームの経路ではないので許し、密度の切り替え 1 回のバイトを計測の記録に書く
- **足す Core の API（Issue #879 の Grill でオーナーが決定）:** 枠の色だけを書く `BorderPaint(this Element, Paint)`（`ChangeKind.Color`）を足す。今の `Border(width, paint)` は幅もレイアウトに書くので、切り替えのたびに書くとレイアウトの印が付く。部品は枠の幅を `Border` で、余白と同じく変わった時だけ書く。ほかに Core に足すのは、アプリが付ける属性 `[assembly: WindowTheme(typeof(T))]`（`T` は `public static Element Wrap(Func<Element> root)` を持つ）と、生成したコードが包みを書く `WindowRoot.SetWrapper(Func<Func<Element>, Element>)`（1 回だけ書ける）、ホストへの窓の口 `WindowSurface`（`SetBackdrop(Color)`・`SetDarkTitleBar(bool)`、鍵 `WindowSurface.Current`）、`SystemAppearance` と `WindowAppearance` である（上の「テーマの鍵」と「OS の見た目」）。根の箱を窓いっぱいにする割合の幅と高さ `WidthFraction(this Element, float)`・`HeightFraction(this Element, float)` も足す（§2.13「割合の幅と高さ」。Core に `InternalsVisibleTo XylemUI.Theme.Fluent` を足す代わりに、Issue #907 でオーナーが決定）。ボタンの最小の幅のために、`MinWidth(this Element, float)` も足す（§2.13「最小の幅」。PR #950 のレビューの後、同じ考えで足した）
- **`Bind` との関係:** §2.13「Signal とノード」は `NodeProperty<T>` の `Bind` を、シグナルからノードへ書く経路とする。テーマの部品は、`Bind` を見た目ごとに使わず、1 つの Effect の中で setter を呼ぶ。`Bind` を見た目ごとに使う形は、下の A で、測って採らなかった
- **疑似状態の見た目:** 疑似状態の見た目（`.Hovered()` など）に、シグナルを受ける多重定義は足さない。部品の Effect が `PaintStyle` を書き直すからである（行 G1 にあった「擬似状態の見た目に Signal を受ける多重定義が要るか」（PR #356 のレビュー）に、行 TH1 が答えた。Issue #879 の Grill でオーナーが決定）。Checked などの状態は行 B1、親の状態で子の見た目を変える形（`group_hover`）は行 G1 のまま（同じ決定）
- **アプリが重ねた見た目:** アプリが部品の見た目を変える時は、部品の関数の引数（部品ごとの見た目の record。値のある欄が、テーマの値より勝つ）で渡す。部品の後にメソッドチェーンで付けた見た目は、次のテーマの切り替えで部品の Effect に上書きされる。Flutter のボタンも、部品の引数、部品の種類のテーマ、既定の順に引く（`packages/flutter/lib/src/material/button_style_button.dart` 382〜387 行目）。部品ごとの record の欄は、部品の行 B1〜B12 で決める
- **TH1 のボタンの見た目の種類（PR #929 でオーナーが決定）:** 行 TH1 の `ButtonAppearance` は `Standard` と `Primary` の 2 つである。Fluent v9 の `secondary`（既定）と `primary` に当たる（`packages/react-components/react-button/library/src/components/Button/Button.types.ts` 32 行目）。`Primary` はブランドの段を塗るので、アクセントの色から作った段が部品に届くことを、テストと golden で確かめられる。残りの `Outline`・`Subtle`・`Transparent` は行 B1 が足す
- **TH1 のボタンの値（Issue #907 でオーナーが決定）:** 値は Fluent v9 の medium のボタン（microsoft/fluentui `1f59fc2` の `packages/react-components/react-button/library/src/components/Button/useButtonStyles.styles.ts`）を、テーマの別名のトークンで読んだものである。
  - **ハイコントラスト:** 明・暗・ハイコントラストのどれでも、見た目は別名のトークンだけで決める。XylemUI のハイコントラストは、OS の 8 色を当てた別名のトークンだからである（上の「トークンの元」の「ハイコントラスト」）。Fluent の Web のボタンが持つ forced-colors の上書き（同じファイルの 83〜100・168〜185・371〜405 行目）は写さない。そのため、ハイコントラストの `Primary` のホバーは、トークンの組のまま `Highlight` の上に `ButtonText` になる。上書きを写すかは、行 B1 の Grill で決める
  - **`Primary` の枠:** Fluent は `'transparent'` と書くが、トークン `colorTransparentStroke` を使う。明と暗では透明で、ハイコントラストでは `WindowText` になる。disabled の枠も同じトークンである。zed の Filled のボタンも、枠は透明である（zed v1.25.3 の `crates/ui/src/components/button/button_like.rs` 217〜219 行目）。`Standard` の disabled の枠は `colorNeutralStrokeDisabled` である
  - **最小の幅（PR #950 のレビューの指摘で入れた。`WidthFraction` と同じく公開の API にしたのは、実装した側の判断である）:** medium のボタンの base のクラスの `minWidth: '96px'`（同じファイルの 64 行目）を、Core の公開の `MinWidth(96)`（§2.13「最小の幅」）で書く。トークンではなくボタンのスタイルの定数で、どのテーマでも同じなので、Effect の外で、作る時に 1 度だけ書く（`ButtonLooks.MinWidth`）。中身と余白と枠が 96 より狭いボタンは 96 になり、広いボタンはそのままである
  - **中身の位置（Issue #907 と #952 でオーナーが決定）:** Fluent のボタンは中身を縦と横の真ん中に置く。`Fluent.Button` は、中身を `Elements.Row(content).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center)` で包み、その `Row` をボタンの中身にする（行 P02h1、§2.13「容器の揃え」）。`Row` は Block の子なのでボタンの内容の箱の幅いっぱいになり、`HeightFraction(1)` で高さもいっぱいになる。高さの割合が効くのは、ボタンの高さが定まっている時（行がボタンを伸ばした時。Taffy の Chrome の fixture `blockflex_percentage_height_in_stretched_flex_item` と同じ）だけで、余白だけで高さが決まる時は `Row` の高さは中身の高さになり、縦に動く余地は無い。最小の幅 96 より狭い中身や、親が広げたボタンの中身は、横の真ん中に来る。ボタンごとにノードが 1 つ増える。初めは 1fr・auto・1fr の `Grid` で包んだが、Grid のレイアウトのコードが入り、ボタンを使う Counter が NativeAOT で 114,936 バイト（マップ）大きくなったので、Flex のコードで済む `Row` と、そのために先に入れた揃えの公開の口（行 P02h1）にした
  - **文字のスタイル（Issue #907 と #960 でオーナーが決定）:** medium のボタンの base のクラスの文字（同じファイルの 67〜69 行目、`fontWeightSemibold`・`fontSizeBase300`・`lineHeightBase300`。`FluentTypography.Body1Strong` の 14 / 20 / 600）は、TH1 では付けなかった。ボタンの中身は任意の要素で、TH1 の時の Core の文字のスタイルは葉ごとに持ち、容器から受け継がなかったからである。行 TS1 で、容器が下の文字の葉に渡す文字のスタイルを Core に足した（§2.13・§3.2「容器が渡す文字のスタイル」）。`Fluent.Button` は、中身を包む `Row`（上の「中身の位置」）に、テーマの `FluentTypography.Body1Strong` の太さ（600）、大きさ（14）、行の高さ（20 論理画素）を付ける。タイポグラフィはテーマの値（`FluentTheme.Typography`）なので、色と同じく、部品の Effect の中で、テーマが変わった時に書く。同じ値なら何も変わらない（§3.2「容器が渡す文字のスタイル」）。中身の文字の葉で、自分で欄を付けたものは、その欄だけ自分の値のままになる `ButtonStyle`（公開の 7 つの欄）は文字の欄を持たない。アプリがボタンの文字を変える時は、中身の文字の葉に自分で付ける。自分で付けた欄は受け継がない。
  - **focus-visible（PR #950 のレビューの指摘で入れた）:** Fluent の focus-visible の見た目（同じファイルの 105〜114 行目）は、枠の色 `colorStrokeFocus2`、枠の内側の 1 px の影（同じ色の inset の `box-shadow`）、外側の 2 px の透明な `outline` の 3 つである。TH1 は、Core の疑似状態 focus-visible（§7「キーとフォーカス」）に、枠の色 `colorStrokeFocus2` だけを `FocusVisible(PaintStyle)` で置く（明で黒、暗で白、ハイコントラストで OS の `Highlight`）。残りの 2 つは今の Core では描けない。疑似状態の見た目 `PaintStyle` は影を持たず（ノードの影 `BoxShadow` は inset を描けるが、状態ごとには変えられない）、Core には `outline` が無い。この 2 つは行 B1 が足す。`ButtonStyle` には focus-visible の欄を足さず、アプリは変えられない（下の「公開の形」の 7 つの欄のまま）
  - **公開の形:** `ButtonStyle` は public の `sealed record` で、上のコードが使う 7 つの欄（`Background`・`Border`（`Paint?`）、`Foreground`（`Color?`）、`Radius`（`float?`）、`Hovered`・`Pressed`・`Disabled`（`PaintStyle?`））を持つ。これが TH1 の公開の形である。テーマごとの見た目 `ButtonLooks` は internal にし、公開の型を増やさない。ほかの欄は行 B1 が足す
- **比べた 3 つ:** Flutter は、テーマが変わると `Theme.of` を引いた要素だけを作り直し、`State` は残す（`packages/flutter/lib/src/material/theme.dart` 232 行目の `updateShouldNotify`）。zed の部品は、描くたびにテーマから色を引く（`crates/ui/src/components/button/button_like.rs` 200〜229 行目）。どちらも部品の単位で付いていく。XylemUI の部品の関数は 1 度しか走らないので（§2.1）、その単位を Effect 1 つにした。Avalonia は、設定ごとに資源を結ぶ（上の `Button.xaml` 14〜19・48〜52 行目）。これは A に近い

**一部だけ別のテーマ（Issue #879 の Grill でオーナーが決定。`ProvideVariant` の細部は PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** `FluentTheme.Current.Provide(別のシグナル, body)` で包んだ所だけが、別のテーマになる（§2.13）。窓の背景と題名の棒には届かない（上の「アプリが選ぶ時」）。明るい画面の中の暗いカードのように、今のテーマの密度とアクセントの色のまま明暗だけを変える時は、`FluentTheme.ProvideVariant(ThemeVariant.Dark, body)` を使う。この関数は、今のテーマのシグナルを引き、明暗だけを変えた `Computed` を置く。メニューやダイアログの中身は、宣言した所のテーマを引くので（§2.13「ポップアップの中身は、宣言した場所の値を引く」）、足す仕組みは無い。Avalonia の `ThemeVariantScope`（`src/Avalonia.Controls/ThemeVariantScope.cs` 8・15〜28 行目）に当たる。

- **求められるのは明か暗だけ（Issue #907 でオーナーが決定）:** `ProvideVariant` が受けるのは `ThemeVariant.Light` と `Dark` だけで、`HighContrast` と範囲外の値は `ArgumentOutOfRangeException` を投げる。ハイコントラストの色は OS の 8 色からしか作れず、OS のハイコントラストが off の間は作れないからである。Avalonia の `ThemeVariant` も、Default・Light・Dark だけを持つ（`src/Avalonia.Base/Styling/ThemeVariant.cs` 20〜32 行目）。`body` が null なら `ArgumentNullException` を投げる
- **ハイコントラストの親:** 親のテーマが `HighContrast` なら、`ProvideVariant` は明暗を変えず、親のテーマをそのまま置く。利用者の選んだ色を、部分木で外さないためである
- **親と同じ明暗（Issue #907 でオーナーが決定）:** 親のテーマがすでに求めた明暗なら、`ProvideVariant` は親のテーマそのもの（`with` で差し替えたトークンの組を含む）を置く。作り直すテーマが無いので、下の「`with` の差し替えは運ばない」には当たらない
- **同じテーマを返す:** 親のテーマと明暗の組から作ったテーマは覚えておき、同じ組には同じインスタンスを返す。覚える表は `ConditionalWeakTable<FluentTheme, FluentTheme?[]>`（親のテーマを弱い鍵にし、明と暗の 2 つの欄。Issue #907 でオーナーが決定）で、親のテーマが使われなくなれば項目も消えるので、テーマを切り替え続けても増えない。同じインスタンスなので、部品の Effect はシグナルの値が同じなら走らない
- **`with` の差し替えは運ばない:** 作り直すテーマは、親の密度とアクセントの色と、求めた明暗から `Create` で作る。親が `with` で差し替えたトークンの組は運ばない。トークンを差し替えるアプリは、`ProvideVariant` でなく、自分で作ったテーマのシグナルを `Provide` で置く

**採らなかった形（Issue #872。測った値は `docs/benchmarks/th1-theme-follow.md`）:** 1,000 個のボタンを 4 つの形で作り、NativeAOT で測った。測った時の CPU の負荷は 77〜100% で、時間の絶対値は静かな PC より大きい。形の間の比と、数・バイトを読む。採った形（B、部品ごとに Effect 1 つ）は、切り替え 1 回が 1.4 ms、作る時の割り当てがボタン 1 つに 2.6 KB、生きている Scope が 1,002 だった。

- **A、見た目ごとのシグナル:** 見た目ごとに、テーマの `Computed` を `Bind` する（ボタン 1 つに Computed 8 個と Effect 8 個）。切り替え 1 回は 3.5 ms、作る時間は 11.0 ms（B は 3.6 ms）、作る時の割り当てはボタン 1 つに 8.0 KB、生きている Scope は 8,002 だった。作る時間は B の 3.0 倍、作る時の割り当ては 3.1 倍、切り替えは 2.6 倍である
- **C、描く時にトークンを引く:** ノードの塗りにトークンの番号を持ち、描く段で今のテーマの表から引く（Avalonia の `DynamicResource` や CSS の変数に近い）。描く段（`DrawNode`）のすべての塗りに、トークンかどうかの確認が入り、テーマを使わない木もその費用を払うので採らない（`.cursor/rules/perf.mdc`）。木を 1 度歩いて書き直す近い形（C'）は、切り替え 1 回が 1.2 ms で、B より 0.18 ms 短く、メモリはボタン 1 つに 320 バイト少なかった
- **D、部分木を作り直す:** 切り替え 1 回は 12.5 ms で、3.6 MB を割り当てた。フォーカス、欄の文字、スクロールの位置などの状態も失う
- 3 つの形（A・B・C'）の切り替えは 0 バイトで、ホバーのフレームは 4 つとも 0 バイトだった。ホバーのフレームの時間に、形の間の差は見えなかった
- 計測の記録と場面（`benchmarks/XylemUI.E2E/ThemeFollowCost.cs`、`theme-follow`）は、ブランチ `spike/th1-theme-follow` にある。行 TH1 の実装の PR で main に入れ、本物の Theme.Fluent の部品で測り直して、記録を書き足す（上の「行 TH1 の手順」の 3）

**確かめ方（行 TH1 の実装）:**

- `XylemUI.Core.Tests`: `SystemAppearance.Current` はウィンドウの外の `Use` で投げる。`WindowAppearance.Update` は、値が変わった時だけシグナルを変える。窓の核の `Mount` が、ロケール、OS の見た目、`WindowSurface` の内側で包みを呼ぶ。`HighContrast` と `Contrast` の食い違いを投げる。包みが根の関数を 2 度呼ぶと 2 度目が投げ、呼ばずに戻ると `Mount` が投げ、どちらも根の Scope を残さない。包みが無いまま窓が読んだ後の `WindowRoot.SetWrapper` は投げる。`BorderPaint` は Color の変更だけを付け、同じ値では何もしない。`WidthFraction` と `HeightFraction` は親の内容の箱の割合の大きさになり、親の大きさが変わると付いていき、負、NaN、無限大を投げる。高さが auto の親の下では高さの割合が効かず、ノード自身の余白と枠は割合の中に入る。`MinWidth` は狭いノードを広げ、広いノードは変えず、負、NaN、無限大を投げる
- `WindowRoot` の値はプロセスに 1 つで戻せないので、テストは走る順に依らない形にする。1 つのテストのプロジェクトで値に触るのは、次の 1 か所だけにする（PR #882 のレビュー、Issue #907 でオーナーが決定）。`XylemUI.Core.Tests` は包みを書かず、1 つのテストが読んでから書く。`XylemUI.Testing.Tests` は 1 つのテストが書き、ヘッドレスの窓が読まないこと、同じメソッドの 2 回目が何もしないこと、別のメソッドが投げることを確かめる。`XylemUI.Desktop.Tests` は、生成器と同じくテストのアセンブリのモジュール初期化子で書き、窓が読んだ後に、同じメソッドが何もしないことと、別のメソッドが投げることを確かめる。「何も書かず、何も読んでいない時の 1 回目は通る」は `XylemUI.Testing.Tests`、「読んだ後の 1 回目は投げる」は `XylemUI.Core.Tests` と、別のプロセスで確かめる
- `XylemUI.Testing.Tests`（`HeadlessApp` を使う確かめ。`XylemUI.Core.Tests` は `XylemUI.Testing` を参照しないので、ここに置く。Issue #907 でオーナーが決定）: `HeadlessApp.SetSystemAppearance` で変えると、読んでいる所だけが走り直す。`HeadlessOptions.RootWrapper` の包みが、ロケールと OS の見た目の内側で呼ばれ、null なら包まない。`HeadlessApp` は `WindowRoot.SetWrapper` の値を読まず、読んだ印も付けない。包みが投げると `StartAsync` が `Free()` の道を通る。`WindowSurface` の塗る色と題名の棒の明暗を、ヘッドレスのホストが受けて見せる。`HeadlessOptions.SystemAppearance` の食い違いを投げる
- `XylemUI.Desktop.Tests`（行 TH1 の 2 つ目の PR）: `XylemApp.OpenWindow` の窓が `WindowRoot.ReadWrapper()` の包みを、ロケール、OS の見た目、`WindowSurface` の内側で呼ぶ。窓が読んだ後の `WindowRoot.SetWrapper` は、同じメソッドなら何もせず、別のメソッドなら投げる
- `XylemUI.Desktop.Tests`（Windows）: 読んだ値から `SystemAppearance` を作る写し（明るさの式、ハイコントラストの時の明暗、8 つの色）。`UISettings` が作れない時は明として読む。テーマの明暗で題名の棒の属性を設定すること
- 道具: 固定したコミットのトークンから生成した C# が、リポジトリに置いたものと同じであること（アイコンの道具と同じ確かめ方）。明・暗・ハイコントラストの別名の色が 184 個ずつ揃うこと。184 個でないファイルで止まること。読む関数ごとに、知らない行を 1 つ足したファイルで止まること。明度の目標が決まった桁で書かれ、生成したファイルが数学のライブラリの最後の桁に依らないこと
- 生き残る変異: ブランドの 16 段の手順 3 の「続けて同じ値の点は 1 つにする」を外す変異は、どの段の色も変えない（PR #929 の変異の確かめ）。どの目標の明度も、補間する 2 点のうち前の点の明度より厳しく大きいので、同じ値の点が補間の端になることが無いからである。手順は theme designer の `getPointsOnCurvePath` と同じに保つために残し、この変異を殺すテストは書かない
- `XylemUI.Generators.Tests`: アプリの `WindowTheme` 1 つでモジュール初期化子が `WindowRoot.SetWrapper` を呼ぶこと。2 つで XYLEM010、`Wrap` の無い型で XYLEM011、実行ファイルでないアセンブリでは何も書かないこと。属性の無いアプリ（Theme.Fluent を参照するだけ）では何も書かないこと
- `XylemUI.Theme.Fluent.Tests`: `Create` の明暗・密度・アクセントの色の組み合わせ。`accent` が null で `brandWeb` の段になること。ブランドの 16 段の作り方（上の「ブランドの 16 段の作り方」）が、`docs/benchmarks/th1-accent-ramp.md` の 7 つのキー（測った青、黄、赤、青緑、灰、黒、白）と `#0F6CBD` と `#A1BFDE` で、記録の 16 進と同じ段を返すこと。生成した 16 の明度の目標が記録の値と小数 4 桁まで同じであること（道具が `csswg.ts` の行列を使っていることの確かめ）。キーのアルファで段が変わらないこと。`HighContrast` で `contrast` が null なら投げること、`Light` と `Dark` に `contrast` を渡すと投げること。`Compact` の余白と大きさが、行 B1 まで `Standard` と同じであること。半透明の色が、アルファを丸めた値になること（`rgba(0,0,0,0.12)` が 31）。`RequestForWindow` で窓のテーマが変わり、根の箱と題名の棒（`WindowSurface` の値）と部品に効くこと、2 回目が置き換えること、null で OS のテーマに戻ること、窓ごとであること（2 つのヘッドレスのアプリ）、包みの無い窓で投げること。包みの無い窓で部品を作ると、属性を名指しする例外になること。部分木の `Provide` が窓の背景と題名の棒を変えないこと。`ProvideVariant` がハイコントラストの親をそのまま置くこと、同じ組に同じインスタンスを返すこと。ハイコントラストの色のトークンが OS の 8 つの色から来ること。根の箱の背景と文字の色がテーマに付いていくこと。部品ごとの record の値のある欄がテーマの値より勝ち、切り替えの後も勝つこと。`HeadlessOptions.RootWrapper` を渡したヘッドレスのアプリの中でテーマの鍵が引けること。近い `Provide` が勝つこと、`ProvideVariant`、ポップアップの中身が宣言した所のテーマを引くこと。OS の見た目を変えると、すべての部品の見た目が新しいテーマのものになること。切り替えの前後で、フォーカス、欄の文字、スクロールの位置が変わらないこと。明暗の切り替えでレイアウトが走らず、密度の切り替えで走ること。部品 1 つにつき Effect が 1 つであること（`Scope.LiveCount`）。ボタンが最小の幅 96 を持ち、それより広い中身では広がること。中身が横の真ん中に来て、行が伸ばしたボタンでは縦の真ん中にも来ること。1,000 個のボタンの割り当ての確かめで、どのボタンも窓の中にあること。focus-visible の見た目の枠の色が、明・暗・ハイコントラストで `colorStrokeFocus2` であること。`with` で背景を差し替えた明と暗のテーマで、題名の棒がテーマの明暗に従うこと
- 割り当て: 1,000 個のボタンの明暗の切り替えは 0 バイト。ホバーのフレームは 0 バイト（§11.3 の Zero-Alloc の場面）
- golden: ボタンを明・暗・ハイコントラストの 3 枚（WARP）
- 費用（`XylemUI.E2E`）: 上の `theme-follow` の場面を本物の部品で流し、作る時間と割り当て、生きている Scope、明暗の切り替え、密度の切り替え（時間とバイト）、ホバーのフレームを記録する
- 実機: 手順の 1 のスパイクの結果（NativeAOT の `UISettings`、届いたメッセージ、7 つのアクセントの色）を記録する。実装では、Windows で明暗とハイコントラストを切り替え、読んだ値、題名の棒、画面の変化を実装の PR に書く

**Mica と Acrylic:**
- **v1 で入れるもの**: ウィンドウ背景の **Mica**（Mica のウィンドウは背景が不透明でないので、文字は ClearType でなくグレースケールで描く。§5.0.3「ClearType」）。DWM のシステムバックドロップ（Windows 11 22H2 以降）を使い、フレームワーク側ではぼかしの描画をしない。対応しない環境（Windows 11 21H2・macOS・Linux）ではテーマの単色にフォールバックする（§11.2）
- **v1.x に送るもの**: アプリ内の **Acrylic**（背後の UI をぼかす効果）。v1 の部品の範囲に要らないためである。レンダラは層を持てる形にしたので（§5.0「描く語彙とオフスクリーンの層」、D10 の Grill）、背景のぼかしはその上に乗せる。以前の理由「v1 の 1 パスのレンダラの前提が崩れる」は、D10 で 1 パスにこだわらないと決めたので取り下げた（Issue #54 の見直し）

**フォントとアイコン:** Segoe UI Variable と Segoe Fluent Icons は再配布できないため同梱しない。テキストは各 OS のシステム UI フォント（Windows: Segoe UI Variable、macOS: SF、Linux: fontconfig の sans）を指定し、Segoe UI Variable が無ければ、エンジンの既定のフォント（§4.5、Windows は `SPI_GETICONTITLELOGFONT` のフォント）に戻る。どのフォントにも無い文字は、OS のフォールバックと同梱フォント（§4.5）で描く。アイコンは MIT ライセンスの **Fluent UI System Icons** を同梱する（リポジトリの LICENSE を、固定した版のまま `src/XylemUI.Theme.Fluent/LICENSE-FluentSystemIcons.txt` に置いた。IC1。パッケージにも入れる。PR #925 でオーナーが決定）。フォント（Regular と Filled）の字形として描き、アプリが使う字形だけをビルドで残す。どのフォントにも使える `Icon` は Primitives に、Fluent のフォントと名前の一覧はこのテーマに置く（§5.0.4、行 IC1）。

### 13.3 XylemUI Gallery（マイルストーン G1）

WinUI 3 Gallery に相当するショーケースアプリ `samples/XylemUI.Gallery` を、v0.2 と v0.3 の間のマイルストーン **G1**（§10.4）とする。G1 は Windows のみで、`XylemUI.Primitives` と `XylemUI.Theme.Fluent` の最初の完成点を兼ねる。

**G1 の範囲:** §13.1「出す部品の範囲」の 12 の組（行 B1〜B12）の部品をすべて、組ごとの一覧と部品ごとのページで見せる（WinUI 3 Gallery と同じ作り）。左サイドバー（NavigationView）、大量リストの仮想化スクロール（§3.4）、ポップアップ（オーバーレイ実装、§7.3）、ダーク/ライトの切り替えを含む。別の行にした機能（編集できる表、チャート、予定表、文書とコードの表示、チャットの UI、ドッキング）のページは、それぞれの行で足す（D14 の Grill、Issue #169。もとは「基本入力（§13.1 の部品）」の 13 個だった）。

**役割:**
1. **ドッグフーディング**: フレームワークの全機能を1本の実アプリで使い、API の使いにくさを早く見つける
2. **E2E テスト**: Gallery 自体を第5層のテスト（§12.1）として CI で回す。Zero-Alloc ゲート（§11.3）のシナリオも Gallery のページで測る
3. **正解データ**: AI エージェントが XylemUI のコードを生成するときの、正しい書き方の見本として使う

配布サイズ・起動時間の訴求は、§11.3 の実測で数値が確定してから行う。
