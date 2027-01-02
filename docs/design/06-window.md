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
- **範囲:** Windows が今持つ機能だけを契約にする。2 つ目の窓を作る口は行 MW1 で足した（§6.0.1。行 MW1 の実装の PR が、下の契約を §6.0.1「変わる契約」のとおり変えた）。ダイアログ（旧版の `IDialogBackend`）は実装が無いので契約に入れず、行 D6 で決める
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
- **2 つ目の窓:** 窓が開いている間の 2 つ目の `OpenWindow` は、行 MW1 を名指しした `InvalidOperationException` を投げる。行 MW1 の実装の 1 つ目の PR で、投げるのをやめた（§6.0.1「変わる契約」）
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
     - Rendering.D3D11 から Platform.Windows への `InternalsVisibleTo` は足さない。ホストが使う `D3D11Renderer` のメンバー（`Create`・`Resize`・`TextRendering`・`FrameLatencyWaitableObject`・`TryReadLastRefresh`・`RefreshRate`・`Dispose`）はどれも public で、`IRenderTarget` は Core の型で、Platform.Windows には Core の `InternalsVisibleTo` がある。行 MW1 の 1 つ目の PR が、internal の `D3D11DeviceResources` を使うために足した（§6.0.1「デバイスの共有の物」）
     - Platform.Windows と Rendering.D3D11 に `[assembly: SupportedOSPlatform("windows10.0.22000")]` を付け（版は §1 の最も古い Windows。Issue #897 でオーナーが決定）、CA1416 で、ほかの OS から Windows の API に届く呼び出しが無いことを確かめる。NU1201 も確かめる

**4a の形（Issue #928 でオーナーが決定）:**

- **クリップボードの持ち主:** ループの起床の窓（`XylemUI.Wake`）でなく、クリップボード専用のメッセージ専用の窓（`XylemUI.Clipboard`）にする。最初にクリップボードを開く時に UI スレッドで作り、起床の窓と同じくプロセスの間残す。起床の窓を使うと、それをループの開始前に作ることになり、「ループの開始前の `Wake` は何もしない」が正しくなくなるためである
  - 作れない時（PR #937 のレビュー）: UI スレッドの外の呼び出しは窓を作らない。窓は作ったスレッドのもので、そのスレッドが終わると消えるためである。窓が無い時、`GetText` は持ち主なしで開いて読み（読むのに持ち主は要らない）、`SetText` は `false` を返す（行 PL4 からは、UI スレッドの外の呼び出しは投げる。下の「アプリから使うクリップボード」）。`IClipboard` の「開けなければ null か false」に合わせ、投げない。作れなかった時は、次の UI スレッドの呼び出しが作り直す。クラスが登録済み（`ERROR_CLASS_ALREADY_EXISTS`。前の試みがクラスだけを登録した）なら、そのクラスで作る。ループの起床の窓も同じ作り方で、作れなければ `Run` が投げ、次の `Run` が作り直す
- **PR 5 までの OS の設定（PR 5、Issue #945 で替えた）:** 4a と行 LC2 の実装の 3 つ目では、設定はまだ窓ごとの値（`Win32Window` の `ReducesMotion`・`TextEditing`・`UiLanguages`・`Use24HourFormat`）で、`Win32PlatformWindow.Attach` が今の値を木に渡し、変わった知らせを窓の核（`SetSystemLocales`・`SetUse24HourFormat`）につないでいた。最初の `Mount` に渡す OS の言語と 24 時間表示は、具体のホストの internal のメンバー（`Win32PlatformApp.UiLanguages`・`Use24HourFormat`。開いている窓が読んだ値）から読んでいた。PR 5 で、アプリの段の 1 つのオブジェクト（`IPlatformSettings`。Windows は `Win32PlatformSettings`）に替え、これらの値、知らせ、つなぎ、internal のメンバー、窓の核の 2 つのメソッド、`Mount` の 2 つの引数を外した。今の形は下の「機能ごとの置き場所」の「OS の設定」である
- **窓の核の寿命:** 窓の核は `Connect` から窓とアトラスを持ち（`Connect` が引数の null を確かめた後に投げた時も持つ）、自分の `Dispose` で、フレームを取り消し、根を捨て、窓、アトラスの順に捨てる。`WindowClosed` はフレームを取り消し、根を捨て、`Closed` を上げる。`DisposeRoot` はフレームを取り消さない。`HeadlessApp.AssertNoLeakedScopes` は根を捨てた後に、残ったフレームを回すためである
- **`Connect` と `Mount` は 1 回ずつ:** `Mount` は `Connect` の後に呼ぶ。2 回目の呼び出し（1 回目が始まった後に投げた時も）と、`Connect` の前の `Mount` は `InvalidOperationException` を投げ、窓もアトラスも受け取らず、根の関数も呼ばない。2 回目を通すと、設定の知らせを 2 度たどり、1 つ目の窓と根の Scope を誰も捨てなくなる（PR #948 のレビュー）。`Connect` は引数の null を、`Mount` は外観を確かめた後に始まり、確かめで投げた時はやり直せる
- **開いている窓の数え方:** 2 つ目の `OpenWindow` を投げる間の「開いている」は、窓を捨てるまでを言う。時計をタイマーに戻すのは窓の `Dispose` だからである（Issue #928 でオーナーが決定）。行 MW1 の 1 つ目の PR で投げるのをやめ、この数え方は無くなった
- **本物の窓のテスト:** `XylemApp.Run` と同じ作る順（`XylemApp.OpenWindow`）を通す。テストのホスト（`XylemUI.Desktop.Tests` の `TestHost`）は Windows の窓（`Win32PlatformWindow`）を WARP で開き、ディスパッチャ、`SynchronizationContext`、OLE を置かない（行 PL1 の前の `DesktopWindow` と同じ。Issue #928 でオーナーが決定）。フォントの提供者はテストのホストが持ち、テストの窓（`TestWindow`）がホストを持って、`TextContext` の後に捨てる（Issue #959）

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
    IClipboard Clipboard { get; }             // 同期。文字・HTML・画像（§4.9、下の「アプリから使うクリップボード」。行 PL4 の前の名前は IClipboardBackend）。持ち主はクリップボード専用のメッセージ専用の窓
    Rune KeyCharacter(Key key);               // 今の配列でそのキーが打つ文字。無ければ default。キーの表示を組み立てる時だけ引く（行 LC4 の実装の 1 つ目、§7「名前の無いキー」）
    Task<bool> LaunchUriAsync(Uri uri);       // URI を OS の既定のアプリで開く。UI スレッドから。拒んだ URI と OS が受け付けなかった時は false（行 PL2、下の「URI を開く口」）
    Task<bool> LaunchFileAsync(string path);  // ファイルかフォルダを OS の既定のアプリで開く。UI スレッドから。完全修飾でないパスと OS が受け付けなかった時は false（行 PL3、下の「ファイルを開く口と選んで示す口」）
    Task<bool> RevealPathAsync(string path);  // エクスプローラ（macOS は Finder）で、親のフォルダを開いてその項目を選ぶ。UI スレッドから。false は LaunchFileAsync と同じ（行 PL3）

    // OS の窓・レンダラ・フレームの時計・IME・a11y の adapter を組にして作る。core の木を a11y が読む。窓は隠して作り、
    // IPlatformWindow.Show で見せる（Issue #907）。窓が開いている間にもう 1 つ開くと InvalidOperationException（2 つ目の窓は行 MW1）
    // titleBar（実装の PR 1）と backdrop（PR 4）は行 TB1 で足す（§6.0.2）。窓を作る時に決まり、開いた後は変わらない。行 MW1 の WindowSpec がこの 2 つも持つ
    // 型 TitleBarKind と WindowBackdrop は §6.0.2 の決定（PR #1012 の問い 1・2）
    IPlatformWindow OpenWindow(WindowCore core, WindowSpec spec);   // WindowSpec は §6.0.1「変わる契約」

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
    SystemAppearance Appearance { get; }          // OS の見た目（明暗、ハイコントラストとその色、アクセントの色。§13.2「OS の見た目」）。行 TH1 で足した
    KeyboardRepeat KeyboardRepeat { get; }        // キーの繰り返しの遅れと間隔（RepeatButton の既定）。2 つの値を足すことは行 B1 で決定（Issue #996）。名前と形は PR #997 の問い 8 で決定（§13.1「ボタンの組」）
    TimeSpan MessageDuration { get; }             // 通知を出しておく時間（行 B6 の通知の既定）。決定（[行 B6 の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)、§13.1「状態と知らせの組」）。Windows は SPI_GETMESSAGEDURATION（秒）、読めない OS は 5 秒
    bool AutoHideScrollBars { get; }              // 棒を隠すか（Windows の UISettings.AutoHideScrollBars）。読めない OS は true。読むことは行 B10 の 12 巡目で決定（Issue #927）。名前は行 B10 の設計の PR の問い 16 で決定（§13.1「スクロールの組」）
    bool PasswordRevealDisabled { get; }          // 今のコード。OS が、パスワードの欄の文字を見せる口を禁じるか（§13.1「文字の入力の組」）
    float TextScaleFactor { get; }                // OS の文字の大きさ（Windows の UISettings.TextScaleFactor、1〜2.25）。読めない OS は 1。行 AX11 で足す（§4.17「OS から読む」）
    event Action<PlatformSettingsChanges>? Changed;   // SynchronousRenderGuard.RunOrDefer を通して上げる（§2.11.1）
}

internal readonly record struct KeyboardRepeat(TimeSpan Delay, TimeSpan Interval);   // 読めない OS は 300 ms と 100 ms。行 B1 の形（PR #997 の問い 8）。ToString は §0.1「record の文字」の形

[Flags]
internal enum PlatformSettingsChanges : ushort
{
    None = 0, ReducesMotion = 1, TextEditing = 2, UiLanguages = 4, Use24HourFormat = 8, Appearance = 16,   // 今のコード
    KeyboardRepeat = 32,   // 行 B1 で足す。名前と値 32 は PR #997 の問い 8 で決定。16 は Appearance が使う
    MessageDuration = 64,  // 行 B6 で足した（実装の PR #1418）。決定（[行 B6 の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）。64 は MessageDuration が使う
    AutoHideScrollBars = 128,   // 行 B10 で足した。名前と値は行 B10 の設計の PR の問い 16 で決定。64 は行 B6 の MessageDuration が使う。128 で byte の最後のビットになり、次の設定は型を ushort に広げる
    PasswordRevealDisabled = 256,   // 今のコード（§13.1「文字の入力の組」）。128 の次で、型を ushort に広げた
    TextScaleFactor = 512,      // 行 AX11 で足す（§4.17）
}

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

    // 行 TB1 で足す（§6.0.2「変わる契約」）。窓の核が Connect で 1 回読み、WindowControls と WindowSurface に渡す
    // どの欄も §6.0.2 の決定（PR #1012 の問い 1・2・9・10・11）。UsesMica は実装の PR 4、ほかは PR 1
    string Title { get; }                 // WindowSpec.Title
    TitleBarKind TitleBar { get; }        // WindowSpec.TitleBar
    bool UsesMica { get; }                // backdrop が Mica で、OS が Mica を描ける（22621 から）。描けなければ false
    bool IsMaximized { get; }             // 今、最大化しているか。変わった時はホストが WindowCore.SetMaximized を呼ぶ
    void Minimize();                      // 決定（PR #1012 の問い 10）: WM_SYSCOMMAND の SC_MINIMIZE を積む（§6.0.2「窓の操作」）
    void ToggleMaximize();                // 同じ決定: 要求を積み、処理する時に最大化していれば SC_RESTORE、していなければ SC_MAXIMIZE（PR #1066 のレビューの O4）

    // 行 MW1 の 2 つ目の PR で足した（§6.0.1「変わる契約」）
    WindowPlacement Placement { get; }    // 窓の左上、元に戻した時の大きさ、状態。壊した後は最後の値
    void SetState(WindowState state);     // 状態を変え、最小化のほかは活性にする。見せる前は、開く時の状態を変える
    void Activate();                      // 前に出して活性にする
    void Detach();                        // 窓の核が閉じた: 入力と知らせを止める。壊すのは Dispose
}

// 窓の核: OS によらない窓の半分。本物の窓と HeadlessApp が使う（Core、internal sealed）
internal sealed class WindowCore : IDisposable
{
    public WindowCore(TextContext text, IPlatformSettings settings, IClipboard clipboard,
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

    // 行 TB1 で足す（§6.0.2）。ホストが呼ぶ。HeadlessApp も同じものを呼ぶ
    public WindowControls Controls { get; }                         // 根で置く窓の操作の口（Connect の後）。型は PR #1012 の問い 9 で決定
    public WindowControlArea? HitTestWindowControl(int x, int y);   // WM_NCHITTEST の答え。クライアント領域の物理画素。null はクライアント領域
    public void SetActive(bool active);                             // 活性化の知らせ。Input.SetActive を呼び、Controls.IsActive を書く
    public void SetMaximized(bool maximized);                       // WM_SIZE の最大化と元に戻すで、同期の描画の前に呼ぶ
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
- **ループ、ディスパッチャ、アプリの寿命（アプリの段）:** `IPlatformApp` の `Run`・`Quit`・`Wake`・`Dispatcher`。Windows では `Win32PlatformApp`（sealed）が今の `Win32MessageLoop`（静的。UI スレッドはプロセスに 1 つなので、ループごとの実装になる）を呼ぶ。OLE の初期化（§7「タッチとペン」の「COM の初期化」）は `XylemApp.Run` から `Win32PlatformApp` に移し、作る時に呼び、捨てる時に戻す。コールバックの例外は、Windows のホストが Core の `ErrorReporting` に渡す（行 ER1 で `Win32MessageLoop.CallbackExceptionHandler` を消した。§2.2.2「未処理の例外の行き先」）。最後の窓を閉じたらループを終える数え方は OS によらないので `XylemApp` に残し、`Quit` だけを契約で呼ぶ。行 MW1 で、数え方は Core の `AppCore` に移り、終わり方のモードに従う（§6.0.1「アプリが終わる時」）
- **フレームの時計とスケジューラ（ウィンドウの段）:** `IPlatformWindow.FrameScheduler`。Windows の窓は、自分の `Win32FrameScheduler` を返す。ループは、すべての窓のスケジューラを `Win32FrameClocks` に集めて 1 回で待つ（§6.0.1「フレームの段」、行 MW1 の 1 つ目の PR）。スワップチェーンの待機オブジェクトを時計にする `Win32FrameScheduler.SetFrameClock`（§2.11 の S7 と「遅く描き始めるフレーム」）は、ホストがレンダラを作った所で呼ぶ。窓を捨てる時は、レンダラが待機オブジェクトを閉じる前に、スケジューラを `Win32FrameClocks` から外す。窓の核と `XylemUI.Desktop` は時計を見ない。`Win32MessageLoop.FrameScheduler` と `Win32MessageLoop.SetFrameClock` は、窓とレンダラを自分で作る物（`HelloWindow` のサンプル、レンダラのテスト、ベンチマークの直接の場面）のための、ループの自分のスケジューラである
- **レンダラ、Present、同期のリサイズ（ウィンドウの段。ホストの中で組にする）:** 窓の核が見るのは `IRenderTarget`（`Draw`・`Present`）だけである。ホストが `D3D11Renderer` を作り（隠した窓の大きさで。窓を見せるのは最初のフレームの後、下の「作る順」）、窓のモニタの文字の描き方を渡す。`WM_SIZE` の同期の描画では、ホストがレンダラの大きさを変えてから、物理画素の大きさを倍率で割り、窓の核の `Resize(size, scale)` を呼ぶ（§2.11.1）。割る所はホスト（`Win32PlatformWindow` の `Render`。行 PL1 の前の `DesktopWindow.Render` と同じ）にあり、窓の核は `Win32Window.ScaleFactor` を読まない。`HeadlessApp` は今と同じく論理画素の大きさをそのまま渡す。ガード（`SynchronousRenderGuard`）に入るのは今どおり `Win32Window` である
- **グリフのラスタライザとアトラス（アプリの段）:** `IPlatformApp.CreateRasterizer`。呼ぶたびに新しいラスタライザを返す。`XylemApp.Run` はこれをアトラスに渡し、アトラスは UI スレッドで自分とワーカーの分を作り、自分の `Dispose` で捨てる。`HeadlessApp` はレンダラが作った 1 つをアトラスに渡し、アトラスはそれを捨てないので、アプリがアトラスの後、レンダラの前に捨てる（6 つ目の実装の PR、Issue #959）。アトラスは OS によらない CPU のページで、レンダラが `DirtyRegions` を読んで送る（§5.0.3）ので、契約は要らない。アトラスは全部の窓で 1 つで、`XylemApp.Run` が持ち、窓の核は借りる（2026-12-26 にオーナーが決定、§6.0.1「デバイス、アトラス、資源」）。`HeadlessApp` は窓ごとに 1 つを作る
- **フォントの提供者（アプリの段）:** `IPlatformApp.Fonts`。`XylemApp.Run` が UI スレッドに 1 つの `TextContext` を作って窓の核に渡し、ループを抜けたら捨てる。提供者はホストが作る時に作り、捨てる時に捨てる（Windows は `Win32PlatformApp` の `DirectWriteFontProvider`。OLE を初期化する前に作るので、作れなければ何も戻さなくてよい）。`TextContext` はホストより先に捨てるので、捨てた提供者を読む物は残らない。4a（Issue #928）から 5 つ目の実装の PR までの `XylemApp.Run` は、`DirectWriteFontProvider` を 1 回の走りに 1 つ直に作り、それで `TextContext` を作って、ループを抜けたら窓の核の後に捨てていた（行 PL1 の前は、`DesktopWindow` が窓ごとに作っていた）。提供者を `IPlatformApp.Fonts` から引くのは 6 つ目の実装の PR（Issue #959）からである。窓が 1 つの間は、振る舞いは変わらない
- **文字の入力と IME（ウィンドウの段）:** `IPlatformWindow.TextInput`（旧版の `IPlatform` はアプリの段に置いていた）。Windows の `TsfTextInput` は窓に結び付き（`AssociateFocus`）、窓を壊す前に放す（スパイク #510）。タッチキーボード（`ITouchKeyboard`）もこの中にある
- **クリップボード（アプリの段）:** `IPlatformApp.Clipboard`。クリップボードは OS に 1 つである。行 PL1 の前の `Win32Clipboard` は `OpenClipboard` に渡す持ち主として窓を取った（`Win32Clipboard(Win32Window)`）。4a で、クリップボード専用のメッセージ専用の窓（`XylemUI.Clipboard`）に替えた。ループの起床の窓は使わない（Issue #928 でオーナーが決定。上の「4a の形」）。窓を開かずに読み書きできることと、持ち主がその窓であることは、`TextEditingPlatformTests` で確かめる
- **URI を開く口と、ファイルを開く口と選んで示す口（アプリの段）:** `IPlatformApp.LaunchUriAsync`・`LaunchFileAsync`・`RevealPathAsync`。Windows では `Win32PlatformApp` が、URI とファイルを `ShellExecuteExW` で開き、選んで示すのは `SHOpenFolderAndSelectItems` で行う。アプリと部品には、公開の `ILauncher` を Reactive Context の鍵 `Launcher.Current` で渡す。窓の核が根で置く（下の「URI を開く口」と「ファイルを開く口と選んで示す口」。行 PL2 の `IUriLauncher` と `UriLauncher.Current` は、行 PL3 で改めた名前である）
- **ドラッグ＆ドロップ（ウィンドウの段）:** 契約を足さない。OS への持ち出しは `IPointerPlatform.StartExternalDrag`、OS からのドロップは窓の核の `Input`（`IExternalDropTarget`）が受ける（§7「ドラッグ＆ドロップ」）。`DoDragDrop` の間のフレーム（`Win32MessageLoop.RunPendingFrame`、§2.11.1）は Windows のホストの中に残る
- **カーソルとキャプチャ（ウィンドウの段）:** `IPlatformWindow.Pointer`（`IPointerPlatform`、今のまま）。キャプチャは窓ごとである。ポインタの履歴、タッチパッド（DirectManipulation）、タッチキーボードの Windows の型（`IPointerReader`・`ITouchpadViewport`・`ITouchKeyboard`）は Platform.Windows の中にとどまる
- **DPI、倍率、モニタ（ウィンドウの段）:** `IPlatformWindow.ScaleFactor` と、`Resize` が受ける倍率。PerMonitorV2 の宣言は今どおり最初の窓のクラスを登録する所で行う（§6.1.1）。モニタの一覧は、使う機能が来るまで契約に入れない。行 MW1 で、開く時の窓の位置と状態を `WindowOptions` に足した（PR #921 でオーナーが決定、§6.0.1「窓の位置と状態」）。モニタの一覧は足さない
- **OS の設定（アプリの段。文字の描き方はウィンドウの段）:** `IPlatformSettings` と `IPlatformWindow.TextRendering`。Windows の設定のオブジェクト（`Win32PlatformSettings`、sealed）は `Win32PlatformApp` が作る時に読み、ホストのトップレベルの窓が受けた `WM_SETTINGCHANGE` と `WM_SYSCOLORCHANGE`（選択の色）で読み直し（窓は `Win32Window.SettingsMessageReceived` で渡す。`Win32PlatformWindow` が作る時に結び、捨てる時に外す）、値が変わったときだけ、変わった値の印を付けて 1 回知らせる。窓が N 個なら N 回読み直すが、2 つ目からは値が変わらないので知らせない。1 回の同期の描画の間に知らせが 2 つ溜まったら、印を合わせて 1 回にする。ループのメッセージ専用の窓は受け手にできない。メッセージ専用の窓はブロードキャストのメッセージを受けないためである（Microsoft の Window Features の頁の「Message-Only Windows」）。窓の核は、`Connect` で動きを減らす設定と文字の欄の設定を木に渡して知らせを受け始め、`Mount` で言語と 24 時間表示を `WindowLocale` に渡し、知らせの印に従って `Tree.Animations.ReduceMotion`、`Tree.SetTextEditing`、`WindowLocale.Update`（行 LC1）、`WindowLocale.SetUse24HourFormat`（行 LC2）に渡す。根を捨てる（`DisposeRoot`。閉じた時と捨てた時）と知らせを受けなくなる。設定はアプリのもので、窓より長く残るためである。ヘッドレスの設定（`HeadlessSettings`）は `HeadlessOptions` から作り、`HeadlessApp.SetSystemLocales`・`SetUse24HourFormat` が値を変え、変わった時だけすぐ知らせる（同期の描画が無いので `RunOrDefer` を通さない）。前と等しい言語の一覧（タグとその順が同じ）は変わったことにならないので、アプリの `ResolveLocale` も走らない。PR 5 より前は、`SetSystemLocales` を呼ぶたびに走っていた。行 TH1 の OS の見た目（明暗、ハイコントラスト、アクセントの色）も、この 1 つのオブジェクトに足す。文字の描き方は窓ごとで、変わるとホストがレンダラに渡し、窓の核の `TextRenderingChanged` を呼ぶ。OS の文字の大きさ（行 AX11）は、`WM_SETTINGCHANGE` でなく `UISettings` の `TextScaleFactorChanged` で読み直す（§4.17「OS から読む」。棒を隠す設定と同じ形）。窓の核は、知らせの印に従って木に倍率を渡し、`TextScale.Current` のシグナルを書く
  - 読み直す窓（Issue #945 でオーナーが決定）: 行 MW1 までは、設定を読み直すのはホストのトップレベルの窓だけである。窓が 1 つも開いていない間は、何も読み直さない。窓が開いたり閉じたりするのは行 MW1 からなので、それまでは困らない。Avalonia は、プラットフォームが自分で持つ隠れたトップレベルの窓で受ける（`src/Windows/Avalonia.Win32/Win32Platform.cs` 243 行目）
  - 窓を開く時に 1 回読み直す: 設定を読むのは `Win32PlatformApp` を作る時で、`Win32PlatformWindow` が窓のメッセージを `ReadAgain` に結ぶのはその後である。その間に来た `WM_SETTINGCHANGE` は、どの窓にも届かない。そこで `Win32PlatformWindow` は、結んだすぐ後に 1 回 `ReadAgain` を呼ぶ。値が変わっていれば、ほかの読み直しと同じく 1 回知らせる（PR #948 のレビュー）
  - 読んでから入れる: `ReadAgain` は UI スレッドだけが呼べる（`[UiThreadOnly]`。最初にスレッドを確かめる）。4 つの値をすべて読んでから、変わった値を入れる。読む途中で投げたら、どの値も変わらず、何も知らせない（PR #948 のレビュー）
  - 印ごとに渡す: 窓の核は、知らせの印の付いた値を 1 つずつ木に渡す。1 つが投げても残りを渡し、最後に投げる。投げたのが 1 つならその例外を `ExceptionDispatchInfo` で投げ直し、2 つ以上なら `AggregateException` にまとめる。`SynchronousRenderGuard` が溜めたコールバックを流す時と同じ形である（PR #948 のレビュー）
  - 1 つの知らせはバッチにしない（Issue #945 でオーナーが決定）: 言語と 24 時間表示が一緒に変わった知らせでも、`ReactiveRuntime.Batch` でまとめない。ロケールと 24 時間表示の両方を読むエフェクトは、2 つの書き込みの間に 1 回走りうる。2 つの知らせが別だった PR 5 より前と同じである
- **a11y の adapter（ウィンドウの段）:** Windows のホストの中（`Win32Accessibility`）。契約は今の `IAccessibilityBridge`（`NodesChanged`）だけで、ホストは窓の核の木を読み（§4.4.1。読むだけで変えない、§11.6 Invariant 10）、操作を窓の核の `Input` に渡す。旧版の `IPlatform` はアプリの段に置いていた。AccessKit の adapter は窓の `WM_GETOBJECT` に答え、窓を壊す時は provider を先に外すので、窓の後始末に属する。`RootMounted` で、表示中に問い合わせた支援技術に木を出す（今の `StartIfAsked`）
- **ポップアップと 2 つ目の窓:** 契約に入れない。ポップアップは窓の中に描く（§7.3）。別ウィンドウのポップアップは行 P04・P06・P10、2 つ目の窓を作る口は行 MW1 である（§6.0.1）
- **ヘッドレス:** `HeadlessApp` は同じ窓の核を使う。ウィンドウの段は、ヘッドレスの部品（`HeadlessTarget`・`HeadlessScheduler`・`HeadlessPlatform`・`HeadlessIme`）を `IPlatformWindow` にまとめて渡す（Avalonia と GPUI の形の窓の半分）。`HeadlessOptions` から作る OS の設定（`IPlatformSettings`）とクリップボードと、起動の口（`HeadlessLauncher`。URI は行 PL2、ファイルと選んで示すのは行 PL3）は、`IPlatformWindow` でなく、窓の核のコンストラクタに渡す。ループはヘッドレスのままにし、`IPlatformApp` は実装しない。`PumpAndSettle` は仮想の時間を進めるので、待ち続ける本物のループと形が合わない（§12.2）

**窓の核（`WindowCore`）が持つもの:** 木（`UiTree`）、根のノード、`WindowFrames`、`WindowInput`、窓のアトラス、ロケールの根の値（`WindowLocale`、行 LC1）と行 TH1 のテーマの根の値、根の関数を呼ぶ `Mount`、最初のフレーム、閉じた時の `DisposeRoot`（木の `FrameNeeded` を外し、`CancelFrame` を呼び、根の Scope を破棄する。画像のキャッシュはアプリの物なので放さない、§5.0.4「窓を閉じたとき」）、OS の設定を木に渡すこと。行 PL1 の前は、`DesktopWindow` と `HeadlessApp` が `Mount` をほぼ同じコードで 2 つ持ち、根の値も 2 か所で置いていた（1 つ目の実装の PR で窓の核に移した）。窓の核は Core に置くので、`XylemUI.Testing` は `XylemUI.Desktop` を参照しなくてよい（Core の internal は IVT で見えている）。

**ホストが持つもの:** OS の窓、レンダラとその時計、IME、a11y の adapter、クリップボード、OS の設定、フォントの提供者と、それぞれを作る順と壊す順である。URI を開くスレッド（行 PL2）と、ファイルを開くスレッドと選んで示すスレッド（行 PL3）は持ち続けず、呼ぶたびに作って、OS の呼び出しが戻ると終わる（下の「URI を開く口」と「ファイルを開く口と選んで示す口」）。壊す順は行 PL1 の前の `DesktopWindow.Dispose` のとおり（4a の `Win32PlatformWindow.Dispose`）で、TSF は窓を壊す前に放し、a11y の provider を先に外し、ループはレンダラが待機オブジェクトを閉じる前に時計を待たなくなる。

**URI を開く口（行 PL2。問い 1〜11 は Grill の 1 巡目と 2 巡目でオーナーが決定（[Issue #1064 の Grill の記録](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7437794232)）。問い 12 は[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438618960)、問い 13 は[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438784395)で決定）:** URI を OS の既定のアプリで開く。項の見出しの問いの番号は、決めた問いを指す。Grill の記録に無く、この設計の PR が足した細部は「提案」と書いていたが、行 PL3 の設計の PR #1098 の 2 巡目の問い 26（[Issue #1093 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）で、同じ PR の 3 巡目に問うと決まった。決まった規則から決まる物はその根拠を書き、選ぶ余地のある 5 つは 3 巡目の問い 27〜31 にし、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「推奨案で進めてください」。[Issue #1093 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)）。行 B1 の HyperlinkButton（§13.1）と文の中のリンク（§4.8）が使い、アプリも自分のボタンやメニューから呼べる。ファイルとフォルダを開く口とエクスプローラで選んで示す口は、行 PL3 で同じインターフェースに足し、そのインターフェースと鍵の名前を `ILauncher` と `Launcher.Current` に改めた（行 PL3 の問い 1、下の「ファイルを開く口と選んで示す口」）。行 PL2 で入れた時の名前は `IUriLauncher` と `UriLauncher.Current` で、届き方と振る舞いは変えていない。

```csharp
// XylemUI.Core（公開）。行 PL2 の IUriLauncher を、行 PL3 で改めた
public interface ILauncher
{
    // uri を OS の既定のアプリに渡す。OS が受け付けたら true。相対の URI と file: は OS に渡さずに false。
    // OS が受け付けなかった時も投げずに false。扱うアプリが無いスキームは、OS の「アプリの選択」の窓が出て true（問い 12）。uri が null なら ArgumentNullException
    [UiThreadOnly] Task<bool> LaunchUriAsync(Uri uri);

    // 行 PL3（下の「ファイルを開く口と選んで示す口」）。ファイルかフォルダを OS の既定のアプリで開く
    [UiThreadOnly] Task<bool> LaunchFileAsync(string path);

    // 行 PL3。エクスプローラ（macOS は Finder）で、親のフォルダを開いてその項目を選ぶ
    [UiThreadOnly] Task<bool> RevealPathAsync(string path);
}

public static class Launcher
{
    public static Context<ILauncher> Current { get; }   // 窓が根で置く。既定値なし（窓の外の Use は投げる）
}

// XylemUI.Testing（公開）。HeadlessApp.Launcher が持つ
public sealed class HeadlessLauncher : ILauncher
{
    public IReadOnlyList<Uri> Launched { get; }          // 渡した URI。拒んだ URI は入らない（名前は行 PL3 の設計の PR #1098 の問い 14 で決定）
    public IReadOnlyList<string> LaunchedFiles { get; }  // LaunchFileAsync に渡したパス。拒んだパスは入らない（行 PL3 の設計の PR #1098 の問い 14 と 25 で決定）
    public IReadOnlyList<string> RevealedPaths { get; }  // RevealPathAsync に渡したパス。拒んだパスは入らない（行 PL3 の設計の PR #1098 の問い 14 と 25 で決定）
    public bool Result { get; set; } = true;             // 3 つのメソッドが返す値（既定の true は問い 7。名前と、3 つに共通にするのは行 PL3 の設計の PR #1098 の問い 15 で決定）
}
```

- **置き場所（問い 1）:** アプリの段に置く。OS に 1 つの物で、窓によらないためである。GPUI はアプリの段の `Platform` に `open_url` を置き（zed v1.25.3 の `crates/gpui/src/platform.rs` 440 行目）、`App::open_url` はそれを呼ぶだけである（`crates/gpui/src/app.rs` 1809〜1811 行目）。Avalonia 12.1.4 は `TopLevel.Launcher`（`src/Avalonia.Controls/TopLevel.cs` 535 行目）で窓ごとに引くが、どのデスクトップの窓も窓によらない `new BclLauncher()` を返す（`src/Windows/Avalonia.Win32/WindowImpl.cs` 372〜374 行目、`src/Avalonia.X11/X11Window.cs` 1122〜1124 行目、`src/Avalonia.Native/TopLevelImpl.cs` 373〜375 行目）。名前は Avalonia の `ILauncher.LaunchUriAsync`（`src/Avalonia.Base/Platform/Storage/ILauncher.cs` 20 行目）と WinUI の `Windows.System.Launcher.LaunchUriAsync` に合わせる
- **結果（問い 2）:** `Task<bool>` を返す。拒んだ URI と、OS が受け付けなかった時は、投げずに `false` を返す。扱うアプリが無いスキームは、OS が「アプリの選択」の窓を出して `true` になる（下の問い 12）。Avalonia の `ILauncher` は「True, if launch operation was successful. False, if unsupported or failed.」（`ILauncher.cs` 19 行目）で、`BclLauncher` は例外を捕まえて `false` を返す（`BclLauncher.cs` 80〜85 行目）。WinUI の `LaunchUriAsync` も「When the launch fails for any of the above reasons, the API will succeed and return FALSE from its asynchronous operation.」（Microsoft Learn）である。`true` は OS が受け付けたことで、開いた先のアプリが URI を扱えたことではない
- **拒む URI（問い 4）:** 相対の URI と、スキームが `file` の URI を拒む。ほかのスキームは許し、アプリが許すスキームを狭める仕組みは持たない。ShellExecute は URI だけでなく、ファイルのパスや実行ファイルも開く（Microsoft Learn の `ShellExecuteW` の `lpFile`）ので、`file:///…/x.exe` を通すとプログラムが動く。WinUI の `HyperlinkButton.NavigateUri` と `Hyperlink.NavigateUri` の形で、「You don't have to use http: or https: schemes. … However, the file: scheme is specifically blocked.」（Microsoft Learn）である。Avalonia は `IsAbsoluteUri` だけを見て（`BclLauncher.cs` 14 行目）、GPUI は空かどうかだけを見る（`crates/gpui_windows/src/platform.rs` 787 行目）。ファイルを開くのは行 PL3 の口にする。拒む判定は Core の internal の 1 つの関数にし、Windows のホストもヘッドレスも呼ぶ。ホストは `Uri.AbsoluteUri` だけを OS に渡す。相対の URI を拒むことも、Issue #1064 の本文の決定 4 にある
- **安全（問い 4 の帰結）:** ホストが OS に渡すのは `Uri.AbsoluteUri` の 1 つの文字列だけで、動詞や引数を足さない。`file` のほかのスキームは、どれも OS に渡る。`shell:`・`search-ms:`・`ms-settings:`・`ms-msdt:` のような、Windows がエクスプローラや設定、診断の道具を起こすスキームも含む。問い 4 で許可リストを持たないと決めたので、これは決定として受ける。WinUI の `NavigateUri` も `file:` のほかを OS に渡す。信頼できないデータ（受け取った文書やネットワークの値）から URI を作るアプリは、渡す前に自分でスキームを確かめる。XylemUI は部品の外でそれを決めない。Linux の `xdg-open` は、シェルを通さずに引数の列で起こし（URI は 1 つの引数）、ポータルの `OpenURI` は D-Bus の引数で渡す。macOS は `NSWorkspace` を呼び、プロセスを起こさない（問い 9 の `NSWorkspace` と、`Process` を禁じた問い 14 から決まる）
- **スレッド（問い 3）:** `LaunchUriAsync` は UI スレッドから呼ぶ（`[UiThreadOnly]`、入口で `UiThread.VerifyAccess`）。ホストは呼ぶたびに新しいスレッドを作り、`Thread.SetApartmentState(ApartmentState.STA)` で COM の STA にしてから走らせ、その上で `ShellExecuteExW` を呼ぶ（問い 13。決定（[Issue #1064 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438784395)）、2026-12-05）。.NET のスレッドは、CoreCLR でも NativeAOT でも、走り出す時にランタイムが COM を MTA に初期化するので、スレッドの中で `CoInitializeEx(COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE)` を呼ぶと `RPC_E_CHANGED_MODE`（0x80010106）で失敗する（net10.0、SDK 10.0.404 の JIT と NativeAOT で確かめた。STA を指定したスレッドでは `S_FALSE`）。STA を指定すると、ランタイムは `COINIT_APARTMENTTHREADED` だけで初期化する（dotnet/runtime v10.0.0 の `src/coreclr/nativeaot/System.Private.CoreLib/src/System/Threading/Thread.NativeAot.Windows.cs` 335〜347 行目）ので、`COINIT_DISABLE_OLE1DDE` は付かない。この印は OLE1 の埋め込みのための DDE を止めるもので、シェルが ddeexec で使う DDE（DDEML）や、URI の扱い手のプロセスを起こすことには関わらない。.NET の `Process` も、同じく `SetApartmentState(ApartmentState.STA)` のスレッドで `ShellExecuteExW` を呼ぶ（`Process.Win32.cs` 165〜186 行目）。結果は UI の待ち行列に積み、Task を UI スレッドで完了させる（§2.12）。UI スレッドでは呼ばない。設計の前のスパイク（Issue #1064、NativeAOT Release、論理プロセッサ 2 に固定）で、UI（STA）スレッドの上の `ShellExecuteExW` は、プロセスで 1 回目が中央値 308.8 ms（298.8〜380.3 ms、6 回）、2 回目からが中央値 9.45 ms（8.11〜16.45 ms、120 回）止めた。1 フレーム（16.6 ms）の中に収まらない。スレッドを作る形で UI スレッドが止まるのは `Thread.Start` までで、1 回目が 0.94〜2.20 ms、2 回目からが中央値 0.223 ms（最大 0.279 ms）だった。Microsoft Learn の `ShellExecuteW` は、シェルの拡張が COM で動くので、呼ぶ前に COM を STA に初期化するよう書く（「COM should be initialized before ShellExecute is called. Some Shell extensions require the COM single-threaded apartment (STA) type.」）。Avalonia の `BclLauncher` は UI スレッドで同期に `Process.Start` を呼び（`BclLauncher.cs` 16・62〜73 行目。`HyperlinkButton` は `Dispatcher.UIThread.Post` の中で待つが、`LaunchUriAsync` は `Task.FromResult` を返す）、url_launcher_windows 3.1.7 もプラットフォームのスレッドで `ShellExecuteW` を呼ぶ（`windows/url_launcher_plugin.cpp` 122〜124 行目）。GPUI はスレッドプールで呼ぶが（`crates/gpui_windows/src/platform.rs` 791〜797 行目、`crates/gpui_windows/src/dispatcher.rs` 54〜68 行目の `TrySubmitThreadpoolCallback`）、そのスレッドで COM を初期化しない。.NET の `Process` は、呼ぶスレッドが STA でなければ STA のスレッドを作って待つ（`Process.Win32.cs` 165〜186 行目）。ここの形はその考えで、UI スレッドは待たない。スパイクのスレッドも、`SetApartmentState(ApartmentState.STA)` で作って `Start` した（ほかに、スレッドの中で `CoInitializeEx` を呼んで `S_FALSE` を受けていたが、`Start` の後なので、UI スレッドの止まる時間には入らない）ので、0.223 ms はこの形の数である。問い 3 の決定は「スパイクで UI スレッドの上でも短いと分かれば決め直す」だった。数は 1 フレームに収まらないと示したので、決め直さずに決定のままにした。スレッドを使い回さないのは、呼ばない間にスレッドとそのスタックを持たないためで、作る 0.2 ms はクリックの時に 1 回だけ払う
- **失敗と終わり（背景のスレッドにするかは決定（設計の PR #1098 の 3 巡目の問い 28。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)）。ほかは問い 2 と §2.12 と、下の仕組みから決まる）:** スレッドを作れなかった時（`Thread.Start` が投げた時）は、投げずに `false` を返す（問い 2）。スレッドは背景のスレッド（`IsBackground`）にし、プロセスの終わりを待たせない（決定（設計の PR #1098 の 3 巡目の問い 28。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)））。`SEE_MASK_NOCLOSEPROCESS` を付けないので、起こしたプロセスのハンドルは受け取らず、閉じる物も無い。COM の後始末はランタイムに任せる。CoreCLR はスレッドが終わる時に `CoUninitialize` を呼ぶ（dotnet/runtime v10.0.0 の `src/coreclr/vm/threads.cpp` の `OnThreadTerminate` から `CleanupCOMState`、2667〜2697 行目）。NativeAOT は呼ばない（同じ版の `src/coreclr/nativeaot/System.Private.CoreLib/src/System/Threading/Thread.NativeAot.cs` 423〜482 行目の `StartThread` と `StopThread`）。どちらも .NET の `Process` の STA のスレッドと同じである。起動の途中で `Quit` か `Dispose` が来ても、スレッドは `ShellExecuteExW` を終えてから結果を UI の待ち行列に積む。ループが終わった後に積んだ物は走らない（§2.12）ので、その Task は完了しない。アプリは終わるところなので、待つ物は無い
- **Windows の実装（問い 8）:** `Win32PlatformApp` が TerraFX.Interop.Windows の `ShellExecuteExW` を直に呼ぶ。動詞は `open`（決定（設計の PR #1098 の 3 巡目の問い 27。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)））、`nShow` は `SW_SHOWNORMAL`、`fMask` は `SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI` にする。`nShow` と `SEE_MASK_FLAG_NO_UI` は、行 PL3 の設計の PR #1098 の問い 18・19 で、行 PL2 の URI と同じ形として決まった。`SEE_MASK_NOASYNC` は、戻るとすぐ終わるスレッドに Microsoft Learn が求める印である。`SEE_MASK_FLAG_NO_UI` は、開けない時の誤りの窓を出さない印である（扱うアプリの無いスキームの「アプリの選択」の窓は止めない、下の問い 12）。.NET の `Process` も、`ErrorDialog` が false の時は同じ印を付ける（dotnet/runtime v10.0.0 の `src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.Win32.cs` 64・70 行目）。`Process.Start` は使わない。`Process` は F1 の map で NativeAOT の実行ファイルに約 286 KB を足した（`.cursor/rules/aot.mdc`）。`Process` と `ProcessStartInfo` は、`src/` のすべてのライブラリで `BannedSymbols.Library.txt` によって禁じる（問い 14。決定（[Issue #1064 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7439111389)）、2026-12-05）。`tests/` と `benchmarks/` は禁じない。禁止（`BannedSymbols.Library.txt` と、`Directory.Build.props` の付け方）は、PL2 の実装の PR で入れた。`src/` のすべてのプロジェクトに付くので、netstandard2.0 の `XylemUI.Generators`・`XylemUI.Analyzers`・`XylemUI.Analyzers.CodeFixes` にも付く（この 3 つは、今の `BannedSymbols.txt` もすでに受けている）
- **扱うアプリの無いスキーム（問い 12。決定（[Issue #1064 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438618960)）、2026-12-05）:** OS に任せる。スパイクで、登録の無いスキームを `SEE_MASK_FLAG_NO_UI` で開くと、`ShellExecuteExW` は TRUE を返し（`hInstApp` は 42）、Windows の「アプリの選択」（`OpenWith.exe`）の窓が出た。`SEE_MASK_FLAG_NO_UI` ではこの窓を止められない。ホストはこの窓を止めず、`true` を返す。`true` は OS が受け付けたことで、開けたことではない。Windows はこの窓から、扱うアプリを選ぶかストアで探す道を出す。Avalonia（`Process.Start`）、GPUI（`ShellExecuteW`）、url_launcher_windows（`ShellExecuteW`）も同じ ShellExecute を呼ぶので、同じく窓を出して成功を返すはずである（3 つを動かして確かめてはいない）。先に `HKEY_CLASSES_ROOT\<scheme>` の `URL Protocol` の値を調べて（url_launcher_windows の `canLaunchUrl`、`url_launcher_plugin.cpp` 84〜101 行目）、無ければ `false` を返す形は採らない（`docs/design-decisions.md`）
- **macOS（行 P06。API は問い 9 で決定、待ち行列の扱いは問い 2・3 と §2.12 から決まる）:** `NSWorkspace` の `openURL:configuration:completionHandler:`（Swift では `open(_:configuration:completionHandler:)`、macOS 10.15 から）で開く。ハンドラは AppKit の concurrent queue で呼ばれる（Apple の文書）ので、結果は UI の待ち行列に積んで Task を UI スレッドで完了させる（§2.12）。GPUI は戻り値の無い `openURL:` を呼ぶ（`crates/gpui_macos/src/platform.rs` 831〜842 行目）。Avalonia は `open` のプロセスを起こす（`BclLauncher.cs` 60〜73 行目）
- **Linux（行 P04・P05。順は問い 9 で決定、活性化のトークンは決定（設計の PR #1098 の 3 巡目の問い 29。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)））:** `xdg-open` を先に起こし、失敗したら xdg-desktop-portal の `OpenURI` に回す。GPUI の形で（`crates/gpui_linux/src/linux/platform.rs` 1128〜1177 行目）、活性化のトークン（`XDG_ACTIVATION_TOKEN`）も渡す。Flatpak のような箱の中ではポータルしか通らない。ポータルは v0.5 の範囲（行 P05）なので、v0.4 は `xdg-open` だけにする。Avalonia は `xdg-open` だけである（`BclLauncher.cs` 44〜58 行目）
- **届き方（問い 6）:** 公開の `ILauncher`（行 PL2 では `IUriLauncher`）を、Reactive Context の鍵 `Launcher.Current`（行 PL2 では `UriLauncher.Current`）で渡す。窓の核はコンストラクタで `ILauncher` を受け、根で置く（ロケールの鍵と同じ、§4.11）。`XylemApp` は、`IPlatformApp` の起動のメソッドを呼ぶだけの internal の `ILauncher`（`PlatformLauncher`。行 PL2 の `PlatformUriLauncher` を、行 PL3 の問い 1 で改めた）を作って渡す（決定（設計の PR #1098 の 3 巡目の問い 30。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)））。ホストそのものを渡すと、文脈から引いたアプリがホストを捨てられるためである。契約（`IPlatformApp`）は internal のままで、公開の境界は行 C0 で決める。比べた 4 つも、どれもアプリに開いている。Avalonia は公開の `ILauncher` を `TopLevel.GetTopLevel(this).Launcher` で引き（`src/Avalonia.Controls/HyperlinkButton.cs` 86 行目）、GPUI は `cx.open_url` を呼び（zed の `ButtonLink` は `crates/ui/src/components/button/button_link.rs` 74 行目）、Flutter は url_launcher の公開の関数 `launchUrl` で、WinUI は公開の静的クラスである。木から引く形にしたので、テストは偽物を `Provide` で木の一部に置ける。部品は作る時に引いて取っておく。アプリはクリックのハンドラの中でも引ける（ハンドラは登録した Scope の中で動く、§2.13「引ける所」）が、`await` の後では引けないので、待つ前に引く
- **ヘッドレス（問い 7。`HeadlessApp.Launcher` は決定（設計の PR #1098 の 3 巡目の問い 31。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962)）。`Launched`・`Result` の名前は行 PL3 の設計の PR #1098 の問い 14・15 で決定）:** `HeadlessApp.Launcher` は `HeadlessLauncher` で、渡した URI を `Launched` に記録し、`Result` を返す（既定は `true`）。拒む判定はホストと同じ関数を通し、拒んだ URI は記録せずに `false` を返す。GPUI のテストのプラットフォームも、開いた URL を記録する（`crates/gpui/src/platform/test/platform.rs` 581〜583 行目、テストは `crates/gpui/src/app/test_context.rs` 430 行目の `opened_url` で読む）。Avalonia のヘッドレスの窓は `ILauncher` を返さず（`src/Headless/Avalonia.Headless/HeadlessWindowImpl.cs` 285〜298 行目）、`TopLevel` が `NoopLauncher`（いつも `false`）を返す（`ILauncher.cs` 30〜34 行目）。テストのホスト（`XylemUI.Desktop.Tests` の `TestHost`）も記録するだけで、ブラウザを開かない
- **テスト:** 層 2（`XylemUI.Core.Tests`）で拒む判定（相対の URI、`file:`、大文字の `FILE:`、ほかのスキームは通す）。層 5（`XylemUI.Desktop.Tests`）で、`HeadlessApp` の HyperlinkButton と文の中のリンクを押すと `onClick` の後に URI が記録されること、a11y の節が URL を持つこと。`XylemUI.Platform.Windows.Tests` で、本物の `ShellExecuteExW` で、テストの間だけ HKCU に登録したスキームを開き、`true` が UI スレッドで返ることを確かめる。扱い手は `rundll32.exe kernel32.dll,GetCurrentProcessId` で、窓を出さずにすぐ終わる（行 PL3 の設計の PR #1098 の問い 23 で、行 PL2 と同じ形として決定）。開く前に `AssocQueryStringW` でスキームの扱い手がそれだと確かめ、登録が見えない時は開かない。登録の無いスキームは、テストで開かない。開くと、問い 12 のとおり「アプリの選択」の窓が画面に出るからである。拒む URI（相対の URI と `file:`）は、OS に渡さずに `false` を返すことを、本物のホストでも確かめる。起動のスレッドは、`ShellExecuteExW` の代わりにテストが渡す関数（`Win32Launcher.Start` の継ぎ目。行 PL2 の名前は `Win32UriLauncher.Start`）で、STA であることと UI スレッドでないことを確かめ、その関数の `false` も UI スレッドで返ることを確かめる（PR #1080 のレビュー）。`ShellExecuteExW` そのものの `false` は、存在しないパスで確かめる。登録したスキームの 4,000 文字の URI は開き、40,000 文字の URI は窓を出さずに `false` になる（`docs/benchmarks/pl2-launch-uri.md`）。1 文字のスキーム（`c:foo`）は `Uri` が作れず、根から始まるドライブのパスは `file` の URI になって拒まれることも、層 2 で確かめる

**ファイルを開く口と選んで示す口（行 PL3。問い 1〜10 は Grill の 1 巡目でオーナーが決定（[Issue #1093 の Grill の記録](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7454487130)））:** ファイルとフォルダを OS の既定のアプリで開く口と、エクスプローラ（macOS は Finder）で親のフォルダを開いてその項目を選ぶ口である。項の見出しの問いの番号は、決めた問いを指す。Grill の記録が「この巡で問わないこと」として挙げた 6 点のうち、すでに決まった規則から決まる 4 点（置き場所、`[UiThreadOnly]`、`Process` を使わないこと、部品が使わないこと）は、その根拠の決定を書く。選ぶ余地のある残り（結果と投げる時、ヘッドレスの記録の形と返す値）、スパイクの後に残った問い、この設計の PR が選んだ細部は、設計の PR #1098 で問い 11〜25 にし、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「すべて推奨案で進めてください」。[Issue #1093 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）。仕組みとして決まる細部は、その理由を書く。ファイルの一覧を持つアプリ（エディタの「既定のアプリで開く」と「エクスプローラで表示」）が呼ぶ。部品（Primitives）で、この口を使う物は無い（ロードマップの部品の行に、ファイルを開く部品は無い）。コードは上の「URI を開く口」の `ILauncher` と `HeadlessLauncher` にある。

- **1 つのインターフェース（問い 1）:** 行 PL2 の `IUriLauncher` に 2 つのメソッドを足し、名前を `ILauncher` に、鍵を `Launcher.Current` に改める。`IPlatformApp` にも同じ 2 つを足し、`XylemApp` の内側の包み `PlatformUriLauncher` は `PlatformLauncher` にする。`HeadlessLauncher` は名前を保つ。Windows のホストの `Win32UriLauncher`（行 PL2 の内部の型）は、3 つの口を持つので、実装の PR で `Win32Launcher` に改めた（設計の PR が出した提案のとおり。オーナーの決定ではなく、実装の PR のレビューで確かめる）。テストも `Win32LauncherTests` に、層 2 の `UriLauncherTests` も `LauncherTests` に改めた。比べた 4 つは、どれも 1 つの口に並べる。Avalonia 12.1.4 の `ILauncher` は `LaunchUriAsync` と `LaunchFileAsync` を持つ（`src/Avalonia.Base/Platform/Storage/ILauncher.cs` 13〜28 行目）。WinUI の `Windows.System.Launcher` は、URI、ファイル、フォルダを 1 つのクラスに持つ。GPUI（zed v1.25.3）は `App` に `open_url`・`reveal_path`・`open_with_system` を並べ（`crates/gpui/src/app.rs` 1809〜1811・1913〜1920 行目、`crates/gpui/src/platform.rs` 440・454・455 行目）、Flutter の url_launcher 6.3.3 は 1 つの関数 `launchUrl` で URI もファイルも開く（README 115 行目、「`file:<path>` … Open file or folder using default app association, supported on desktop platforms」、184〜188 行目）。名前を改めても、まだパッケージを出していない（行 C0 は not-started）ので、外のアプリは壊れない
- **置き場所（行 PL3 の行の文と、行 PL2 の問い 1 と、上の問い 1 から決まる）:** アプリの段に置く。OS に 1 つの物で、窓によらない
- **パスの型と拒むパス（問い 2）:** `string` の完全修飾のパスを受ける。`Path.IsPathFullyQualified` が `false` のもの（相対のパス、`C:foo`、空の文字列、`https://…` や `shell:…` のような URI の文字列）と、NUL を含むものは、OS に渡さずに `false` を返す。OS はパスを最初の NUL までと読むので、`C:\a` に NUL と `b` が続くパスは `C:\a` を開いてしまう（実装の PR #1102 の[レビュー](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7456683455)の任意の点。Issue #1345 の後始末で拒むようにした）。ShellExecute はパスの無い名前を今のディレクトリから探し（Microsoft Learn の `SHELLEXECUTEINFOW` の `lpFile`、「If the path is not included with the name, the current directory is assumed.」）、URI の文字列も開くので、完全修飾に絞ると、パスの口から URI や相対の名前が開く道が無くなる。行 PL2 が相対の URI を拒んだのと同じ考えである。UNC のパス（`\\server\share\…`）と `\\?\` で始まるパスは完全修飾なので、OS に渡す。パスがあるかは先に調べず、OS の答えに任せる（設計の PR #1098 の問い 17 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)。Avalonia の `FileInfo` を受ける拡張は先に `Exists` を読む、`ILauncher.cs` 43〜68 行目）。`null` だけ `ArgumentNullException` を投げる（設計の PR #1098 の問い 12 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）。拒む判定は Core の internal の 1 つの関数にし、Windows のホストもヘッドレスも呼ぶ（設計の PR #1098 の問い 16 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)。行 PL2 の問い 4 の `UriLauncher.Accepts` と同じ形。実装の PR で、URI の判定は `Launcher.Accepts`、パスの判定は `Launcher.AcceptsPath` にした）。GPUI の `&Path`（`platform.rs` 454・455 行目）と、WinUI の `LaunchFolderPathAsync(string)` と同じく文字列のパスを受ける。保存場所の型（Avalonia の `IStorageItem`、WinUI の `IStorageFile`）は行 D6 のファイルダイアログが返す型と一緒に決めるもので、この行では作らない
- **ファイルとフォルダを 1 つのメソッドで開く（問い 3）:** `LaunchFileAsync(string path)` がファイルもフォルダも開く。フォルダのパスなら、エクスプローラがそのフォルダを開く（`SHELLEXECUTEINFOW` の `lpVerb` の `open`、「The file can be an executable file, a document file, or a folder.」）。Avalonia の `LaunchFileAsync` もファイルとフォルダの両方に使い（`ILauncher.cs` 22〜27 行目）、GPUI の `open_with_system` も両方を開く。選んで示すのは `RevealPathAsync(string path)` で、名前は GPUI の `reveal_path` に合わせた
- **結果（設計の PR #1098 の問い 12 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)。行 PL2 の問い 2 の `LaunchUriAsync` と同じ形）:** どちらも `Task<bool>` を返し、Task は UI スレッドで完了する。`true` は OS が受け付けたことで、開いた先のアプリがファイルを扱えたことではない。拒んだパス、OS が受け付けなかった時（パスが無い時など）、スレッドを作れなかった時は、投げずに `false` を返す。投げるのは `null` と、UI スレッドの外から呼んだ時だけである
- **選ぶのは 1 つ（問い 4）:** `RevealPathAsync` は 1 つのパスを受ける。フォルダのパスなら、その親のフォルダを開いて、そのフォルダを選ぶ。GPUI の `reveal_path(&Path)` と同じで、zed の呼び手もすべて 1 つのパスを渡す（`crates/workspace/src/pane.rs` 3405〜3412 行目、`crates/zed/src/zed.rs` 234 行目）。xdg-desktop-portal の `OpenDirectory` は 1 つのファイル記述子しか受けない。複数を受ける形（WinUI の `FolderLauncherOptions.ItemsToSelect`）は採らない。別のフォルダの項目が混ざった時の振る舞いが OS ごとに違うためである（`docs/design-decisions.md`）
- **実行ファイルを拒まない（問い 5）:** `.exe` のような実行ファイルのパスも OS に渡す。ShellExecute に渡すと、プログラムが起動する。GPUI（`ShellExecuteW`、`crates/gpui_windows/src/platform.rs` 1468〜1488 行目）、Avalonia（`Process.Start` の `UseShellExecute = true`、`src/Avalonia.Base/Platform/Storage/FileIO/BclLauncher.cs` 26〜36・60〜74 行目）、url_launcher_windows 3.1.7（`windows/url_launcher_plugin.cpp` 103〜124 行目）も拒まない。WinUI の `LaunchFileAsync` だけが「Many file types that contain executable code, for example .exe, .msi, and .js files, are blocked from launching.」（Microsoft Learn）で、拒んだ時も「the API succeeds and returns FALSE」である
- **安全（問い 5 の帰結）:** OS の確認が残るのは、ゾーンの情報を持つファイル（インターネットから来た印の Mark of the Web を持つ物）と、遠い出どころのファイルだけである。ゾーンの情報を持たないローカルの `.exe`・`.bat`・`.lnk` は、確認なしで走る。`ShellExecuteEx` は `AssocIsDangerous` でゾーンの確認をかけ（Microsoft Learn の `AssocIsDangerous` の Remarks、「ShellExecuteEx uses AssocIsDangerous to trigger zone checking using the methods of the IInternetSecurityManager interface in conjunction with the URLACTION_SHELL_SHELLEXECUTE flag.」）、`SEE_MASK_FLAG_NO_UI` でもセキュリティの確認は出る（`SHELLEXECUTEINFOW` の `fMask`、「Security prompts are exempted and will still be shown.」）。行 PL2 の `file:` と違い、この口はアプリがパスを明示して呼ぶ口で、リンクの文字から呼ばれる口ではない。信頼できないデータ（受け取った文書やネットワークの値）からパスを作るアプリは、渡す前に自分で確かめる。XylemUI はそれを決めない。UNC のパス（`\\server\share\…`）は完全修飾なので拒まず、開くと SMB の接続が起き、Windows が NTLM の資格情報をそのサーバーに送りうる。信頼できないデータから作った UNC のパスは、アプリが渡す前に拒む
- **パスの端の場合（実装の PR #1102 で確かめた。そろえ方と期待値の固定は、[オーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7456642255)の問 1・問 2）:** 末尾の区切り（`C:\x\`）、Windows での `/` の区切り（`C:/x/y.txt`）、`\\?\` と `\\.\` で始まるパスは、どれも完全修飾として判定を通る（層 2 のテスト）。CI の runner（windows-latest、Windows Server）で、テストのためだけに登録した種類のファイルを使って確かめた結果は次のとおりである（`Win32LauncherTests.OpenFile_PathForms` と `ParseDisplayName_PathForms`）
  - 開く口（`ShellExecuteExW`）は、試したすべての形を受けた。ふつうのパス、`/` の区切り、UNC（`\\localhost\C$\…`）、`\\?\UNC\` の UNC、シンボリックリンク、MAX_PATH（260 文字）を超えるパス（`\\?\` の有り無しとも）、`\\?\` 付きのパス、`\\.\` 付きのファイルのパス（`\\.\C:\…\a.ext`）である。`\\.\` は「OS が断って `false`」と見込んでいたが、ファイルのパスなら開いた。名前の無いデバイス（`\\.\XylemUINoSuchDevice`）と無いパスは `false` である
  - 示す口の 1 つ目（`SHParseDisplayName`）は、ふつうのパス、UNC、シンボリックリンク、MAX_PATH を超えるパス（接頭辞なし）、フォルダ（末尾の区切りの有り無しとも）、ドライブの根を解析し、`/` の区切り、`\\?\` 付き、`\\.\` 付きのパスは解析しなかった。Microsoft Learn は、シェルがこれらの形を受けるかを書いていない（「Maximum Path Length Limitation」は `/` を `\` に変えるのをファイルの I/O の関数についてだけ書き、「The shell and the file system have different requirements.」とする）
  - 開けるパスは示せる、という 1 つの決まりにするため、示す口だけが `SHParseDisplayName` の前にパスの形をそろえる（問 1 の (b)）。`/` を `\` に、`\\?\X:\` を `X:\` に、`\\?\UNC\` を `\\` にする（`Win32Launcher.ShellPath`）。そろえたパスは解析できる。`\\.\` で始まるパスはそのまま残すので、示す口は `false` を返す。開く口にはパスを変えずに渡す。親のフォルダも、そろえたパスから求める
  - テストは、runner で測った値を期待値として固定する（問 2 の (a)）。Windows の版で振る舞いが変われば、テストが見つける
  - シンボリックリンクは OS がたどる。ネットワークドライブ（文字を割り当てた物）はテストで割り当てない。割り当てはその利用者のすべてのプロセスとエクスプローラに見えるためで、UNC のパスで同じ道を確かめた。フォルダを示すと、親のフォルダを開いてそのフォルダを選ぶ（問い 4）。本物の選ぶ呼び出しは窓を出すので、手での確かめで見る
- **動詞（問い 6）:** `LaunchFileAsync` は `lpVerb` を `NULL` にする。その種類の既定の動詞を使い、無ければ `open`、それも無ければ登録の最初の動詞を使う（`SHELLEXECUTEINFOW` の `lpVerb`、「This parameter can be NULL, in which case the default verb is used if available. If not, the "open" verb is used. If neither verb is available, the system uses the first verb listed in the registry.」）。.NET の `Process` は動詞が空なら `NULL` を渡し（dotnet/runtime v10.0.0 の `src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.Win32.cs` 53・61 行目）、それを使う Avalonia の `BclLauncher` も動詞を付けない（`BclLauncher.cs` 62〜73 行目）。GPUI（`platform.rs` 1473 行目）と url_launcher_windows（`url_launcher_plugin.cpp` 123 行目）は `open` を渡す。URI を開く口（行 PL2）の `open` は変えない
- **スレッド（問い 7。`[UiThreadOnly]` と入口の確かめは、問い 7 の UI スレッドから呼ぶ形と §2.12「UIスレッド境界の強制」から決まる）:** どちらも UI スレッドから呼び（`[UiThreadOnly]`、入口で `UiThread.VerifyAccess`）、ホストは行 PL2 と同じく、呼ぶたびに `Thread.SetApartmentState(ApartmentState.STA)` の新しいスレッドを作って、その上で OS を呼ぶ。開く口は `ShellExecuteExW`、示す口は `SHParseDisplayName`・`SHOpenFolderAndSelectItems`・`ILFree` である。結果は UI の待ち行列に積み、Task を UI スレッドで完了させる（§2.12）。`SHOpenFolderAndSelectItems` は呼ぶ前に COM の初期化が要り（Microsoft Learn、「CoInitialize or CoInitializeEx must be called before using SHOpenFolderAndSelectItems. Not doing so causes SHOpenFolderAndSelectItems to fail.」）、STA を指定したスレッドはランタイムが初期化する（上の「URI を開く口」の「スレッド」）。GPUI も、どちらもスレッドプールで呼び、UI スレッドを止めない（`crates/gpui_windows/src/platform.rs` 838〜864 行目）。設計の前のスパイク（Issue #1093、NativeAOT Release、論理プロセッサ 2 に固定、`docs/benchmarks/pl3-design.md`）で、UI（STA）スレッドの上で呼ぶと、開く口（`ShellExecuteExW`）は、プロセスで 1 回目が中央値 118.1 ms（106.3〜246.4 ms、6 回）、2 回目からが中央値 48.1 ms（39.1〜256.4 ms、120 回）UI スレッドを止めた。示す口は、1 回目が 528.3 ms と 758.8 ms、2 回目からは新しい窓が開いた 8 回で中央値 378.0 ms（313.2〜446.6 ms）止めた。新しい窓が開かずに 9.3 ms と 9.5 ms で戻った 2 回の理由は確かめていない（`docs/benchmarks/pl3-design.md`）。どちらも 1 フレーム（16.6 ms）の中に収まらない。スレッドを作る形で UI スレッドが止まるのは `Thread.Start` までで、開く口で 1 回目が 1.06〜2.63 ms、2 回目からが中央値 0.341 ms（0.260〜10.989 ms、120 回）、示す口で 1 回目が 1.01 ms と 3.52 ms、2 回目からが中央値 0.663 ms（0.560〜25.259 ms、10 回）だった。2 回目からの外れ値（同じ形のもう 1 回の走りでは最大 216.4 ms）は時間の上でまとまっていて、原因は確かめていない（`docs/benchmarks/pl3-design.md`「スレッドを作る時間の外れ値」）。スレッドの失敗と終わりは、行 PL2 の「失敗と終わり」と同じである（問い 7 の「行 PL2 と同じく」作るスレッドの形に含まれる）
- **関連付けの無いファイル:** 扱うアプリの無い種類のファイルも OS に任せる（設計の PR #1098 の問い 11 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）。スパイク（`docs/benchmarks/pl3-design.md`）で、関連付けの無い拡張子に `AssocQueryStringW`（`ASSOCSTR_COMMAND`）は `C:\WINDOWS\system32\OpenWith.exe "%1"` を返し、`ShellExecuteExW` は、Windows の「このファイルを開く方法を選んでください」の窓の `OpenWith.exe` を、COM のサーバーとして起こした（親のプロセスは `svchost`）。オーナーの画面に窓を出さないため、スパイクは `OpenWith.exe` を窓を作る前に終わらせたので、窓を残した時の戻り値はスパイクでは確かめていない。実装の PR #1102 のオーナーの手での確かめ（head c22b9842、Windows NT 10.0.26300.0、[コメント](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459190611)）で、関連付けの無い拡張子のファイルを開くと「このファイルを開く方法を選んでください」の窓が出て、`ShellExecuteExW` は `true` を返した（369.0 ms）。`true` は、アプリが選ばれたことを言わない。行 PL2 の問い 12（扱うアプリの無いスキームは、「アプリの選択」の窓が出て `true`）と同じく、ホストはこの窓を止めず、`ShellExecuteExW` の戻り値を返す。先に `AssocQueryStringW` で扱い手を調べ、`OpenWith.exe` なら `false` を返す形は採らない（`docs/design-decisions.md`）。戻り値は、実装の PR の手での確かめで 1 回読むと決め（設計の PR #1098 の問い 11 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）、上のとおり `true` だった。決定は変わらない
- **選べなかった時（問い 8）:** `SHParseDisplayName` が失敗した時（パスが無い時など）は、何も開かずに `false` を返す。`SHOpenFolderAndSelectItems` が失敗した時は、パスはあるので、親のフォルダを `LaunchFileAsync` と同じ呼び出し（`ShellExecuteExW`、動詞 `NULL`）で開き、その戻り値を返す。この時 `true` は、項目を選んだことを保証しない。GPUI は、`SHOpenFolderAndSelectItems` の誤りが `ERROR_FILE_NOT_FOUND` の時に、親のフォルダを `ShellExecuteW` で開くだけに切り替える（`platform.rs` 1519〜1525 行目。コメントは「On some systems, the above call mysteriously fails with "file not found" even though the file is there.」）。xdg-desktop-portal の `OpenDirectory` も、`org.freedesktop.FileManager1.ShowItems()` が無ければ、項目を含むフォルダを `OpenURI` で開く（ポータルの文書、「if that service doesn't exist falls back to the OpenURI method on the directory of the file or directory」）。親の無いパスで `SHOpenFolderAndSelectItems` が失敗した時は、開くフォルダが無いので `false` を返す。ドライブの根（`C:\`）は、ほかの項目と同じ道を通る。オーナーの手での確かめ（実装の PR #1102、head c22b9842、[結果](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459168512)）で、`C:\` を示すと `SHParseDisplayName` が解析し、`SHOpenFolderAndSelectItems` が成功し、「PC」の窓が開いて `C:` のドライブが選ばれ、`true` を返した（1382.7 ms）。設計の PR #1098 の問い 21 は「根では選ぶ呼び出しが失敗する」を前提に、根を `false` と決めていた。前提が実測と違ったので、実装の PR #1102 で問い直し、シェルに任せる形に[決定](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459247344)した（問い 21 の (a)）。「選べず、親も無い」時の `false` は残す。その時に何が起きるか（共有の根 `\\server\share` で選べない時など）は測っていない。GPUI は根では何も開かない（`crates/gpui_windows/src/platform.rs` の `open_target_in_explorer` は、先に `target.parent()` を求める）。これは親と項目を別々に PIDL にする作り（問い 20 で退けた形）から来る結果である
- **Windows の実装（問い 6 と 8。細部の問いの番号は各項に書く）:** `Win32PlatformApp` が TerraFX.Interop.Windows の関数を直に呼ぶ。`Process` は使わない（行 PL2 の問い 8 と 14。`BannedSymbols.Library.txt` で禁じてある）
  - 開く口: `ShellExecuteExW` に、`lpVerb` は `NULL`、`lpFile` はパス、`nShow` は `SW_SHOWNORMAL`、`fMask` は `SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI` を渡す。`fMask` と `nShow` は行 PL2 の URI と同じである。`SEE_MASK_FLAG_NO_UI`（設計の PR #1098 の問い 18 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）と `SW_SHOWNORMAL`（設計の PR #1098 の問い 19 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）は決めた物で、`SEE_MASK_NOASYNC` は、`ShellExecuteExW` が戻るとすぐ終わるスレッドに Microsoft Learn が求める印である（.NET の `Process` が付ける `SEE_MASK_FLAG_DDEWAIT` と同じ値）
  - 示す口: `SHParseDisplayName(path, null, &pidl, 0, null)` で PIDL を作り、`SHOpenFolderAndSelectItems(pidl, 0, null, 0)` に渡す（設計の PR #1098 の問い 20 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）。`cidl` が 0 の時、`pidlFolder` は選ぶ 1 つの項目を表し、関数は親のフォルダを開いてその項目を選ぶ（Microsoft Learn、「If cidl is zero, then pidlFolder must point to a fully specified ITEMIDLIST describing a single item to select. This function opens the parent folder and selects that item.」）。PIDL は、`SHOpenFolderAndSelectItems` が成功しても失敗しても、その後で `ILFree` で放す。GPUI は、親のフォルダと項目を別々に `IShellFolder::ParseDisplayName` で PIDL にし、項目を選ぶ配列に入れて渡す（`platform.rs` 1490〜1529 行目）。ここでは文書の `cidl` が 0 の形で、PIDL を 1 つだけ作る
  - 失敗の `HRESULT` は投げない（上の「結果」）
- **macOS（行 P06。API は問い 9 で決定、示す口のスレッドは設計の PR #1098 の問い 22 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）:** 開く口は、行 PL2 の URI と同じ `NSWorkspace` の `openURL:configuration:completionHandler:` に、ファイルの URL（`fileURLWithPath:`）を渡し、ハンドラの結果を UI の待ち行列に積む。示す口は `selectFile:inFileViewerRootedAtPath:` に、根のパスとして空の文字列を渡し、戻り値の `BOOL` を返す（Apple の文書の `selectFile(_:inFileViewerRootedAtPath:)`、戻り値は「true if the file was successfully selected; otherwise, false.」。空の文字列なら「this method selects the file in the main viewer」）。文書は「You can safely call this method from any thread of your app.」と書くので、.NET のスレッドプールで呼び、結果を UI の待ち行列に積む。Windows で呼ぶたびに STA のスレッドを作る理由（COM）は macOS に無い。メインスレッドの外なので、呼ぶ前に自動解放プールを作り（`objc_autoreleasePoolPush`）、後で閉じる。GPUI も同じ関数をバックグラウンドの executor で、根を空の文字列にして呼ぶ（`crates/gpui_macos/src/platform.rs` 1023〜1041 行目）。GPUI の開く口は `open -- <path>` のプロセスを起こす（同 1043〜1061 行目）が、`Process` を禁じたので採らない。`activateFileViewerSelecting(_:)` は戻り値が無く、`Task<bool>` に入れる結果が無いので採らない
- **Linux（行 P04・P05。順は問い 9 で決定）:** 開く口は、v0.4 は `xdg-open` だけで、v0.5 から、失敗した時に xdg-desktop-portal の `OpenFile` に回す（行 PL2 の URI と同じ順）。示す口は、v0.5 からポータルの `OpenDirectory`（項目を選ぶ）を先に試し、だめなら親のフォルダを `xdg-open` で開く。ポータルの無い v0.4 は、親のフォルダを `xdg-open` で開くだけで、項目は選ばない（下のサポート状況の表）。GPUI の Linux も、ポータルの `OpenDirectory` を先に試し、失敗したら `xdg-open` に回す（`crates/gpui_linux/src/linux/platform.rs` 1187〜1218 行目）。ただし GPUI は、パスがフォルダならそのフォルダ自身を開き、ファイルならその親を開く（同 1204〜1208 行目）。ポータルの `OpenDirectory` の代わりの形は、フォルダでも「the directory of the file or directory」を開くので、ここはポータルにそろえ、フォルダでも親を開く（設計の PR #1098 の問い 13 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）。GPUI の開く口は `xdg-open` だけである（同 897〜914 行目）
- **ヘッドレス（記録の形は設計の PR #1098 の問い 14、3 つのメソッドで `Result` を共にするのは問い 15、`LaunchedFiles`・`RevealedPaths` の名前は問い 25 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）:** `HeadlessLauncher` は、`LaunchFileAsync` に渡したパスを `LaunchedFiles` に、`RevealPathAsync` に渡したパスを `RevealedPaths` に、別の一覧として記録し、3 つのメソッドで同じ `Result` を返す。拒む判定はホストと同じ関数を通し、拒んだパスは記録せずに `false` を返す。GPUI のテストのプラットフォームは、どちらも `unimplemented!()` である（`crates/gpui/src/platform/test/platform.rs` 646〜648・784〜786 行目）。テストのホスト（`XylemUI.Desktop.Tests` の `TestHost`）も記録するだけで、何も開かない
- **テスト（問い 10。扱い手は設計の PR #1098 の問い 23、継ぎ目の形は問い 24 で[決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120)）:** テストは、オーナーの画面に窓を出さない
  - 層 2（`XylemUI.Core.Tests`）: パスの判定。相対のパス、`C:foo`、空の文字列、`https://example.com`、`shell:Downloads`、NUL を含むパスを拒み、`C:\x\y.txt`、`\\server\share\y.txt` を通す。`null` は `ArgumentNullException`。判定は動く OS の `Path.IsPathFullyQualified` なので、macOS と Linux では `/` で始まるパスだけを通し、`C:\x\y.txt` も拒む（層 2 のテストは、Windows と macOS・Linux を分けて確かめる。実装の PR で書いた）
  - 層 5（`XylemUI.Desktop.Tests`）: `HeadlessApp` の木から `Launcher.Current` を引いて呼ぶと、`HeadlessLauncher` の一覧に記録されること
  - `XylemUI.Platform.Windows.Tests`（本物の `ShellExecuteExW`）: テストの間だけ HKCU に登録した拡張子のファイルを開き、`true` が UI スレッドで返ることを確かめる。扱い手は行 PL2 と同じ `rundll32.exe kernel32.dll,GetCurrentProcessId` で、窓を出さずにすぐ終わる。開く前に `AssocQueryStringW` で扱い手がそれだと確かめ、登録が見えない時は開かない。無いパスは `false` になる（スパイクで、窓を出さずに 行 PL2 のスパイクと `Win32LauncherTests.OpenUri_PathThatDoesNotExist_ReturnsFalse`（行 PL2 の名前は `Win32UriLauncherTests.Open_PathThatDoesNotExist_ReturnsFalse`） で、動詞 `open` の時に FALSE を返した。動詞 `NULL` の時も、実装の PR の `Win32LauncherTests.OpenFile_PathsThatDoNotExist_ReturnFalse` で FALSE を返した）。動詞が `NULL` であることは、`open` を持たず既定の動詞だけを持つ種類のファイルが開くことで確かめる（`OpenFile_UsesTheTypesDefaultVerb`）。拒むパスは、OS に渡さずに `false` を返すことを本物のホストでも確かめる。関連付けの無いファイルとフォルダは、テストで開かない。前者は「アプリの選択」の窓を、後者はエクスプローラの窓を出すからである
  - `XylemUI.Platform.Windows.Tests`（示す口）: 無いパスは、`SHParseDisplayName` が失敗して窓を出さずに `false` になることを、本物の呼び出しで確かめる（スパイクで `0x80070002` を返し、`SHOpenFolderAndSelectItems` に進まず、窓は出なかった）。`SHOpenFolderAndSelectItems` はエクスプローラの窓を出すので、テストでは呼ばない。行 PL2 の `Win32Launcher.Start`（行 PL2 の名前は `Win32UriLauncher.Start`）と同じく、OS の呼び出しの代わりにテストが渡す関数（継ぎ目）で、STA のスレッドで UI スレッドでないこと、結果が UI スレッドで返ること、選ぶ呼び出しが失敗した時に親のフォルダを開く呼び出しに回り、その戻り値を返すことを確かめる
  - 走らせる所（[オーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7456642255)の問 3 の (b)）: HKCU にスキームか種類を登録するテストと、シェルに URI かパスを渡すテストは、CI の runner でだけ走らせ、ほかの機械では飛ばす（`GITHUB_ACTIONS` が `true` の時だけ走る。`Win32LauncherTests.SkipUnlessCi`）。開発者の機械のファイルの関連付けに触れないためである。行 PL2 の URI のテストも同じにした。オーナーの Windows 11 での振る舞いは、下の手での確かめで見る。継ぎ目のテスト、パスのそろえ方、親のフォルダの求め方、拒むパスのテストは、OS を呼ばないので、どこでも走る
  - 本物の `SHOpenFolderAndSelectItems`: 実装の PR #1102 の中で、オーナーが手で確かめた。一時のフォルダのファイルを示し、エクスプローラがそのフォルダを開いてそのファイルを選んだことを PR に記録した。続けてドライブの根を示し、選ぶ呼び出しが失敗するか（問い 21 の前提）も読んだ。関連付けの無いファイルを開いた時の戻り値（問い 11）も、同じく手で読んだ。2026-12-06 にオーナーが読んだ結果（[結果](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459168512)）: 示す口はエクスプローラで一時のフォルダを開いてそのファイルを選び、`true` を返した。ドライブの根と問い 11 の結果は、上の「選べなかった時」と「関連付けの無いファイル」に書いた。1 回目の示す口は 13483.1 ms かかった。その内訳を見るため、示す口の手での確かめは、段ごとの時間（スレッドの始まりから解析まで、`SHParseDisplayName`、`SHOpenFolderAndSelectItems`）と、先に開いていたエクスプローラの窓の数を書くようにした（実装の PR #1102 の問い 24 の (a)、[決定](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459247344)）。2 回目（head 7a5c970、[結果](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459389690)）では、ファイルの示す口は 3440.2 ms で、うち `SHOpenFolderAndSelectItems` が 3342.8 ms、`SHParseDisplayName` が 89.4 ms、スレッドの始まりが 3.9 ms だった（先に開いていた窓は 1 つ）。根は 1327.9 ms で、うち `SHOpenFolderAndSelectItems` が 1302.9 ms だった。時間のほとんどは、エクスプローラが窓を開いて項目を選ぶ `SHOpenFolderAndSelectItems` の中にあり、XylemUI のコードは関わらない。同じ呼び出しの時間は走りごとに揺れた（ファイルの示す口の全体で 13483.1 ms、10994.4 ms、3440.2 ms）。エクスプローラの窓が 1 つも開いていない時の内訳は取っていない。どの場合も呼び出しは背景の STA のスレッドで走るので、UI スレッドは止まらず、task の完了が遅れるだけである。どちらも `Win32LauncherTests.HandCheck_*` で、`XYLEMUI_HAND_CHECK` が `1` の時だけ走る。手での確かめは、`.cursor/rules/consent.mdc` のとおり、何を見るかを先に書いてから始める。比べた 4 つのフレームワークも、この呼び出しをテストで確かめていない
- **測ること（実装の PR）:** フレームの道は変えない。`samples/Counter` の NativeAOT の発行で、警告が 0 であることと、実行ファイルの大きさを main と比べ、増えた分を `docs/benchmarks/pl2-launch-uri.md` と同じ 4 段で分ける（`.cursor/rules/aot.mdc`）。実装の PR #1102 で測った結果: 警告は main（5612a6a）とブランチ（0fe949d）のどちらも 0 だった。`Counter.exe` は 5,784,576 バイトのまま（+0）で、ILC の map の合計は +7 バイトだった。`Counter` は 3 つの口のどれも呼ばないので、ファイルを開く口と示す口のコードは入らない。map の差は名前の変更と、URI を開く呼び出しを `Execute` に分けたことだけなので、4 段に分ける増えた分は無い

**アプリから使うクリップボード（行 PL4）:** アプリの自分のボタンやメニューから、クリップボードを読み書きする。「リンクをコピー」や「画像をコピー」がこれに当たる。行 PL4 の前は、使えるのは文字の欄などの部品だけである。鍵 `Clipboard.Current`、型の名前 `IClipboard`、画像を書く `SetImage` と `ClipboardImage.FromPixels`、コピーした時にすぐ書くことは決定（[オーナーの答え](https://github.com/YUKIKEDA/XylemUI/issues/2090#issuecomment-8096779318)）。細かい決まりも、オーナーが決定した（[8 つ](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)、[残りの 4 つ](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8097406009)）。

```csharp
// XylemUI.Core（公開）。どれも UI スレッドから呼ぶ。ほかのスレッドからは InvalidOperationException
public interface IClipboard
{
    [UiThreadOnly] string? GetText();            // 無い、または開けなければ null
    [UiThreadOnly] string? GetHtml();            // 同じ
    [UiThreadOnly] ClipboardImage? GetImage();   // 同じ
    [UiThreadOnly] bool HasText();               // 読まずに調べる。ほかのアプリが開いていても答える
    [UiThreadOnly] bool HasImage();              // 同じ

    // 書くメンバーは、前の中身を全部置き換える。書けなければ false
    [UiThreadOnly] bool SetText(string text);
    [UiThreadOnly] bool SetText(string text, string? html);
    [UiThreadOnly] bool SetImage(ClipboardImage image, string? text = null, string? html = null);   // 行 PL4
}

public static class Clipboard
{
    public static Context<IClipboard> Current { get; }   // 窓が根で置く。既定値なし（窓の外の Use は投げる）
}

// Data はファイルのバイト列、MediaType は "image/png" など
public sealed record ClipboardImage(ReadOnlyMemory<byte> Data, string MediaType)
{
    // 行 PL4。左上から行ごとに並べた色から PNG を作る。どのスレッドからでも呼べる
    public static ClipboardImage FromPixels(ReadOnlySpan<Color> pixels, int width, int height);
}
```

- **届き方:** 窓の核が、`Launcher.Current` と同じく、根で置く。クリップボードは OS に 1 つなので、どの窓でも同じ物である。トレイのメニューなど、窓の外で使うアプリは、窓の中で引いた `IClipboard` を持っておく（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)。`ILauncher` と同じ）
- **ほかのアプリが開いている時:** 読むメンバーは `null`、書くメンバーは `false` を返し、やり直さず、投げない（§4.9 の決まりと同じ）。この時は、前の中身が残る。アプリは `false` を見て、「コピーできませんでした」と出せる
- **途中で書けなくなった時:** 前の中身を消した後に、メモリの不足などで 1 つの形でも書けなければ、クリップボードを空にして `false` を返す。形の一部だけが残ることはない（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)。HTML の付いた `SetText` と同じ）
- **UI スレッドの外:** `InvalidOperationException` を投げる（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)。`ILauncher` と同じ）。Windows では、書いた物の持ち主の窓が UI スレッドにあるためである
- **OS の実装が無い時:** 窓を開ける OS のホストは、必ず `IPlatformApp.Clipboard` を持つ。無いホストは作らない。ある形（画像など）を書けないホストは `false` を返す（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8097406009)）。今あるのは Windows だけで、Linux は行 P04、macOS は行 P06 で作る
- **`FromPixels` の引数:** 色は、アルファを掛けていない `Color` である。`width × height` が 67,108,864（8,192 × 8,192）を超えると `ArgumentOutOfRangeException`（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。`width` か `height` が 1 より小さい時も同じ例外、`pixels` の長さが `width × height` でなければ `ArgumentException`（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8097406009)）。上限の時の画素は 4 × 67,108,864 = 268,435,456 バイト（256 MiB）で、Windows に渡す 1 つのメモリに収まる。4K の画面を横に 3 枚並べた写し（11,520 × 2,160 = 24,883,200 画素）は通る。辺ごとの上限は置かない
- **PNG にする所:** `FromPixels` の中で PNG にする（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。どのスレッドからでも呼べるので、大きな画像を持つアプリは、スレッドプールで `FromPixels` を呼び、できた `ClipboardImage` を UI スレッドで `SetImage` に渡せる。`SetImage` は、できた物を写すだけになる。`ClipboardImage` は、写す時に使う画素も内部に持つ
- **ファイルのバイト列から作った画像:** アプリは、手元の PNG や JPEG のファイルから `new ClipboardImage(bytes, "image/jpeg")` を作って `SetImage` に渡せる。読める形は、画像の要素（§5.0.4）と同じである（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。形は中身で見分け、`MediaType` は見ない（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8097406009)）。読めない物と、上の画素の上限を超える物は、前の中身を残して `false` を返す（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。この時は、画像を開く処理が UI スレッドで走る
- **`text` と `html`:** 画像と同じ物を文字と HTML でも置く。画像を貼れないアプリは文字を貼る。空の文字は、置かないのと同じにする（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8097406009)）
- **Windows の形:** `PNG`（登録した形）、`CF_DIBV5`、`HTML Format`、`CF_UNICODETEXT` の順に書く（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。`PNG` は透明を保ち、`CF_DIBV5` は 32 ビットで、アルファを掛けない値と、アルファのマスクを持つ（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。`CF_DIB` と `CF_BITMAP` は、Windows が `CF_DIBV5` から作る（Microsoft の「Clipboard Formats」の「Synthesized Clipboard Formats」）。同じページは、作られる形を自分で置く利点は無いと書く。Chromium も PNG、DIBV5 の順である（`ui/base/clipboard/clipboard_win.cc` の `WriteBitmap`。初めに合う形を取るアプリがあり、Word は PNG の方をうまく扱う、というコメントがある）。ペイント・Word・Excel がどれを読むかは、確かめていない
- **比べた物:** Avalonia 12 は `SetBitmapAsync`（`ClipboardExtensions.cs` 213 行目）で書き、`image/png`・`PNG`・`CF_DIB`・`CF_DIBV5`・`CF_BITMAP` を並べる（`ClipboardFormatRegistry.cs` 25 行目）。GPUI は `ClipboardItem::new_image`（`crates/gpui/src/platform.rs` 3047 行目）で、元の形と PNG の写しをすぐ書き、DIB は書かない（`crates/gpui_windows/src/clipboard.rs` 200〜220 行目）。WinUI は `DataPackage.SetBitmap` で、符号化した画像の流れを渡す。Flutter の標準の口は文字だけである（`platform_handler.cc` 204 行目）
- **ヘッドレス:** `HeadlessClipboard` は `SetImage` の画像・文字・HTML を持ち、`Image`・`Text`・`Html` で読める。`Fails`（`bool`、初めは `false`）を `true` にすると、ほかのアプリが開いている時と同じ値を返す（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。アプリは、コピーに失敗した時の画面をテストできる
- **テスト:** 窓の中の `Clipboard.Current`、窓の外で投げること、UI スレッドの外で投げること、`FromPixels` の上限と引数、作った PNG と DIB の画素（半分透けた色と、透けた色を含む）、`Fails` は、窓を出さずに確かめる。本物のクリップボードの往復は、ホストのテストにして CI で走らせる
- **手で確かめること（実装の PR）:** 書いた画像を、ペイント・Word・Excel・ブラウザーに貼る。透けた所の見え方も見る
- **測ること（実装の PR）:** 実行ファイルの大きさ（main と比べる）と、3,840 × 2,160 の画像の `FromPixels` と `SetImage` の時間。フレームの道は変えない

**履歴に残さない書き方（行 PL5）:** パスワードなどをコピーするアプリが、Windows のクリップボードの履歴（Win+V）と、ほかの機器への同期に残さずに書く。行 PL4 の口で書いた中身は、どちらにも残る。形は 3 段から選ぶ種類で、文字・HTML・画像のどれにも付けられる。Windows では 3 つの印をすべて書く。時間で消す機能は、行 PL6 に分けた（どれも[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2202#issuecomment-8114480066)）。名前（`ClipboardPrivacy` とその 3 つ、`privacy` の引数、`HeadlessClipboard.Privacy`）も決定（[オーナーの答え](https://github.com/YUKIKEDA/XylemUI/issues/2202#issuecomment-8114553873)）。

```csharp
// XylemUI.Core（公開）
public enum ClipboardPrivacy
{
    Normal,    // 今までの書き方。印を足さない。OS の履歴と同期に入り、管理ソフトも記録できる
    Private,   // 履歴と同期に残さず、管理ソフトにも記録しないよう印で頼む（Chromium の MarkAsOffTheRecord）
    Secret,    // Private に加え、中身が秘密だと印で知らせる（Chromium の MarkAsConfidential）
}

public interface IClipboard
{
    // 行 PL4 の 3 つは、そのまま残す（Normal で書く）
    [UiThreadOnly] bool SetText(string text);
    [UiThreadOnly] bool SetText(string text, string? html);
    [UiThreadOnly] bool SetText(string text, ClipboardPrivacy privacy);                  // 行 PL5
    [UiThreadOnly] bool SetText(string text, string? html, ClipboardPrivacy privacy);    // 行 PL5
    [UiThreadOnly] bool SetImage(ClipboardImage image, string? text = null, string? html = null,
        ClipboardPrivacy privacy = ClipboardPrivacy.Normal);                             // 行 PL5 で引数を足す
}
```

- **使い方:** パスワード管理の「パスワードをコピー」は `clipboard.SetText(password, ClipboardPrivacy.Secret)`、プライベートな画面からのコピーは `Private` で書く。画像は `SetImage(image, privacy: ClipboardPrivacy.Secret)` である
- **呼び出しが曖昧にならないこと:** 今ある `SetText(text, null)` は、`null` を列挙型に変えられないので、HTML を取る形のままである。`SetText(text, default)` だけは 2 つに当てはまり、コンパイルの誤り CS0121 になる（`default` は `string?` にも列挙型にもなる）。4 つの形を写した小さなプロジェクトをビルドして確かめた。数の `0` は列挙型にしか変えられないので、`ClipboardPrivacy.Normal` を取る形になる
- **種類ごとに起きること:** 下の各 OS の形から決まる。「管理ソフト」は、Windows の履歴（Win+V）のほかに、クリップボードを記録するアプリである
  - `Normal`: どの OS でも印を足さない。OS の履歴と同期に入り、管理ソフトも記録できる
  - `Private`: Windows では履歴と同期から外れ、3 つ目の形は、名前のとおりクリップボードを見張るアプリに処理しないよう頼む。macOS では、ほかの Apple の機器へ送らず、`TransientType` で管理ソフトに記録も表示もしないよう頼む。Linux では、`x-kde-passwordManagerHint` を読む管理ソフトが記録しない
  - `Secret`: `Private` の全部に加え、macOS では `ConcealedType` で、それでも記録する管理ソフトに、画面で中身を伏せ、平文のままファイルに残さないよう頼む（nspasteboard.org）。Linux では、中クリックで貼る PRIMARY の選択に写さない。Windows では `Private` と同じである
  - 管理ソフトが印を読むかは、それぞれのソフトによる。XylemUI が約束するのは、印を置くことまでである
- **種類でない値:** `ClipboardPrivacy` の値でない数（`(ClipboardPrivacy)3` など）は、クリップボードを開く前に `ArgumentOutOfRangeException` を投げる。`FontSlant` などを受ける要素の拡張メソッドと同じく、`Enum.IsDefined` でなく範囲で確かめる（作り手の選択。今ある要素の拡張メソッドの決まりに合わせた）
- **`Normal` の書き方:** 置く形は行 PL4 と同じで、印を足さない
- **Windows の形:** `Private` と `Secret` は、`CanIncludeInClipboardHistory`・`CanUploadToCloudClipboard`・`ExcludeClipboardContentFromMonitorProcessing`（どれも登録した形）に、それぞれ 0 の DWORD を置く。Microsoft の「Clipboard Formats」の「Cloud Clipboard and Clipboard History Formats」は、1 つ目の 0 で履歴から、2 つ目の 0 で同期から外れ、3 つ目はどんな値でも両方から外れると書く。Firefox も 3 つを 0 で書く（`widget/windows/nsClipboard.cpp` 526〜541 行目）。Chromium は 1 つ目と 2 つ目だけを書く（`ui/base/clipboard/clipboard_win.cc` 1222〜1245 行目）
  - `Private` も 3 つ目を書く（導いた）。3 つ目の意味は「履歴にも同期にも入れない」で、`Private` の意味と同じだからである
  - Windows では、`Private` と `Secret` は同じ形を置く。Windows には中身を伏せさせる形が無い（Chromium の `clipboard_win.cc` 1059 行目のコメント。Microsoft の同じページにも無い）。違いは macOS と Linux に出る
  - 印は中身の形の後に、同じ 1 回の `OpenClipboard` の中で置く。途中で 1 つでも置けなければ、行 PL4 の決まりのとおり、クリップボードを空にして `false` を返す。中身だけが残って履歴に入ることはない
- **macOS（行 P06）:** 案は、`Private` が、ほかの Apple の機器へ送らない `NSPasteboardContentsCurrentHostOnly` と、管理ソフトに記録させない `org.nspasteboard.TransientType` を置き、`Secret` はさらに `org.nspasteboard.ConcealedType` を置く（印の意味は nspasteboard.org）。Chromium は、履歴に残さない時に非公開の呼び出し（`_setExpirationDate:` で 5 分の期限、`clipboard_mac.mm` 537〜555 行目）も使う。非公開の呼び出しを使うかは、行 P06 の Grill で決める
- **Linux（行 P04）:** `Private` と `Secret` は、MIME の `x-kde-passwordManagerHint` に `secret` を置く（Chromium の `clipboard_ozone.cc` 774〜788 行目、Firefox の `widget/gtk/nsClipboard.cpp` 334〜339 行目）。Chromium のコメントでは、KDE の Klipper、CopyQ、GPaste、cliphist が読む。`Secret` の文字は、中クリックで貼る PRIMARY の選択に写さない（Chromium の `clipboard_ozone.cc` 747〜753 行目）
- **ヘッドレス:** `HeadlessClipboard.Privacy`（`ClipboardPrivacy`、初めは `Normal`）に、最後に書いた種類を持つ。アプリは、パスワードのコピーが `Secret` で書かれたことをテストできる。`Fails` の時は書かないので、前の値が残る
- **XylemUI のパスワードの欄:** 変えない。伏せ字の欄は、見せている間もコピーと切り取りをしない（§13「PasswordField」、Issue #1151 の 12 巡目）
- **時間で消す機能:** 含まない。行 PL6 の下の「時間で消す」で決めた
- **比べた物:** Chromium は `ScopedClipboardWriter` の `MarkAsConfidential`（3 つの印。パスワードの管理画面が使う）と `MarkAsOffTheRecord`（シークレット窓。2 つの印）を持つ（`ui/base/clipboard/scoped_clipboard_writer.cc`）。WinRT は `ClipboardContentOptions` の `IsAllowedInHistory` と `IsRoamable` を `Clipboard.SetContentWithOptions` に渡す。Avalonia 12（`IClipboard.SetDataAsync`）、GPUI（`ClipboardItem`）、Flutter（`Clipboard.setData`）は、この指定を持たない。Avalonia では、アプリが OS の形を名前で書けば作れる（`DataFormat.CreateBytesPlatformFormat`、`DataFormat.cs` 174 行目。試していない）
- **テスト:** 3 つの種類で、置いた形と値（3 つの印が 0 の DWORD であること）、`Normal` で印が無いこと、印を置く途中で失敗した時に空になって `false` であること、`HeadlessClipboard.Privacy` を確かめる。本物のクリップボードの往復は、行 PL4 と同じくホストのテストにする
- **測ること（実装の PR）:** 実行ファイルの大きさ（NativeAOT、main と比べる）。フレームの道は変えない

**時間で消す（行 PL6）:** パスワードなどをコピーしたアプリが、しばらくしたらクリップボードから消せるようにする。利用者が後から別の物をコピーしていたら、それは消さない。頼み方、アプリを終える時、時間の既定は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2240#issuecomment-8116982759)した。

```csharp
public interface IClipboard
{
    // 行 PL6。直前に書いた物を、delay の後に消すよう頼む
    [UiThreadOnly] bool ClearAfter(TimeSpan delay);
}

// 使い方: パスワードを、履歴に残さずに書き、30 秒の後に消す
if (clipboard.SetText(password, ClipboardPrivacy.Secret))
{
    clipboard.ClearAfter(TimeSpan.FromSeconds(30));
}
```

- **頼み方（決定）:** 書いた後に `ClearAfter(delay)` を呼ぶ。待つことと、まだ自分の中身かの確かめは XylemUI が持つ。アプリはタイマーを持たない。時間の既定は無く、アプリが必ず渡す（KeePass は 12 秒、1Password は 90 秒、Bitwarden は利用者が選び、既定は消さない）
- **何を消すか（導いた）:** そのクリップボードで最後に書き終えた物（`SetText` か `SetImage` が `true` を返した物）である。頼みは 1 つだけ持つ。もう一度 `ClearAfter` を呼ぶと、前の頼みの時間を、新しい時間で置き換える。同じアプリが後から書き終えると（`true` を返すと）、前の頼みは取り消す（新しく書いた物は、`ClearAfter` を呼ばない限り消さない）
  - **後の書き込みが失敗した時（導いた）:** 頼みを置き換えるのは、書き終えた書き込みだけである。失敗した後は、クリップボードに残った物で決まる。`OpenClipboard` そのものが失敗した時（ほかのプログラムが開いていた）と、最初の `EmptyClipboard` が失敗した時は、クリップボードは前のままで、前に書いた物（パスワードなど）が残っている。番号も変わらないので、頼みは前の時間のまま残り、時間が来たら消す。失敗した書き込みで頼みを取り消すと、パスワードが残ってしまう。前の中身を消した後に途中で書けなくなった時は、行 PL4 の決まりのとおりクリップボードを空にするので、自分の物はもう無い。この時は、自分の `EmptyClipboard` で番号が増え、時間が来た時の確かめが「自分の物ではない」と答え、頼みは何もせずに終わる。番号が増えたのが自分の空にしたことでも、ほかのプログラムの書き込みでも、空か他人の物なので、消す物は無く、扱いは同じになる。失敗した後の `ClearAfter` は、新しく頼む物が無いので `false` を返し、残っている前の頼みは変えない
  - 失敗はどれも同じに扱う（導いた）。クリップボードを開けない時、持ち主の窓が無い時、画像が読めない時と大きすぎる時（クリップボードを開く前に分かる）、形の途中で書けなくなった時のどれでも、書くメソッドは `false` を返し、`ClearAfter` が頼む物は無くなる。前の頼みは、時間も確かめる番号もそのまま残る。引数が誤っていて投げる時（`null`、種類でない値）は、書き込みではないので、何も変えない
- **戻り値（導いた）:** 頼みを持った時に `true` を返す。まだ何も書いていない時と、最後に書いた物がもうクリップボードに無い時（ほかのプログラムが書いたか、空にした）は、頼みを持たずに `false` を返し、持っていた頼みも捨てる。書くのに失敗した後は、新しく頼む物が無いので `false` を返し、前の頼みは上のとおりそのままにする。書くメソッドと同じく、アプリは頼みが効かなかったことを知れる。`ClearAfter` そのものは、クリップボードを開かず、消さない。消すのは、時間が来た後の UI スレッドである
- **時間（導いた）:** `delay` は 0 以上で、`Task.Delay` と同じく 4,294,967,294 ms（約 49.7 日）までである。負の時間（`Timeout.InfiniteTimeSpan` を含む）と、それより長い時間は `ArgumentOutOfRangeException` を投げ、前の頼みは変えない。0 は、UI の待ち行列の次の 1 件で消す。呼んだその場では消さない（呼んだ中で消すと、下の「開けない時」の待ちを、呼び出しの中で扱うことになる）
- **まだ自分の中身か（導いた）:** 行 PL6 の工程表の行が決めたとおり、Windows では `GetClipboardSequenceNumber` で確かめる。この番号は、ウィンドウステーションごとに 1 つあり、中身が変わるか空にするたびに増える（Microsoft Learn の `GetClipboardSequenceNumber`）。書く時は、`CloseClipboard` の後に番号を読んで覚える。閉じる時にも番号が増えるからである。Windows が、置いた形から変換できる形を閉じる時に足すためで、GitHub の Windows のランナーでは、文字を 1 回書くたびに閉じる所で 3 増えた（PR #2269 の調べ。クリップボードの履歴を入れても同じで、閉じた後の 1 秒の間、ほかのプログラムは番号を変えなかった）。閉じる前に読んだ番号は、自分の中身の番号にならず、`ClearAfter` がいつも `false` になる。閉じた後は、ほかのプログラムが書けるので、番号を読んだ後に `GetClipboardOwner` が自分の窓かを確かめ、違えば消す物は無いとする（導いた）。番号を読む前にほかのプログラムが書いていれば、持ち主はそのプログラムの窓になっている。中身の文字は比べない。そのため、利用者が同じ文字をコピーし直した時も、利用者の物として残す
  - macOS（行 P06）は `NSPasteboard` の `changeCount`、Linux（行 P04）は選択の持ち主を失ったことで、同じことを確かめる
- **消す時の確かめ（導いた）:** 時間が来たら、UI スレッドで、クリップボードを開き、番号が覚えた物と同じ時だけ `EmptyClipboard` し、閉じる。確かめと消すことを 1 回の `OpenClipboard` の中で行うので、確かめた後にほかのプログラムが書いた物を消すことは無い。開く前に番号を読み、もう違えば、開かずに頼みを捨てる
- **開けない時（導いた）:** 時間が来た時に、ほかのプログラムがクリップボードを開いていたら、100 ms ごとに開き直す。番号が変わったら、やめる。消すまで続けるのは、目的がパスワードを残さないことだからである。UI スレッドは待たない。開き直しは、次の時間を待つ頼みとして積む（行 PL4 の「待たない」は、アプリが呼ぶメソッドの決まりで、ここでもアプリの呼び出しは待たない）
- **PC が眠っている間（導いた）:** 時間は、眠っている間も進む。目的が「しばらくしたら残さない」なので、夜に眠らせて朝に起こしたら、起きた時に消す。.NET のタイマーは、Windows 8 からは眠っている間を数えない `QueryUnbiasedInterruptTime` で進む（dotnet/runtime v10.0.0 の `TimerQueue.Windows.cs` のコメント）。そこで、期限はアプリの `TimeProvider` の `GetTimestamp` で覚える。Windows のこの値は `QueryPerformanceCounter` で、眠っている間も進む（Learn の「Acquiring high-resolution time stamps」は、standby、hibernate、connected standby の間も数えると書く）。テストの偽の時計もそのまま使える。期限は、タイマーが鳴った時と、起きた知らせ（`WM_POWERBROADCAST` の `PBT_APMRESUMEAUTOMATIC`）で比べる。期限を過ぎていれば、すぐに消す
- **アプリを終える時（決定）:** 時間が来る前にアプリが終わる時（`Quit` か、最後の窓を閉じてループが終わった後）、頼みがあれば、まだ自分の中身の時だけ消す。ほかのプログラムが開いていたら、100 ms ごとに、終わりを 1 秒まで待って開き直す（作り手の選択。終わるアプリを長く止めないため）。異常終了と強制終了では消せない
  - **サインアウトとシャットダウン（導いた）:** `WM_ENDSESSION` の `wParam` が `TRUE` の時も、同じく消す。§6.0.3 の「終わる時」の手順（窓を閉じ、トレイのアイコンを消し、アプリの根を破棄する）の後、0 を返す前に、同じ確かめで消す。開き直しも同じく 1 秒までである。Learn の「Shutdown Changes for Windows Vista」は、`WM_ENDSESSION` に 5 秒まで待つと書くので、その中に収まる。この後 OS がプロセスを終えるので、`Run` が戻らなくても消える。`FALSE`（ほかのアプリが終了を止めた）なら、アプリは続くので、頼みはそのまま残す。アプリから見ると、どの終わり方でも、時間が来る前に終わったら、まだ自分の中身なら消える
- **履歴には残る:** 消すのはクリップボードの今の中身だけである。`Normal` で書いた物は、Windows の履歴（Win+V）やほかの機器への同期に残ったままになる。履歴に残したくない物は、`Private` か `Secret` で書く（行 PL5）。XML の文書にもこう書く
- **ヘッドレス:** `HeadlessClipboard` も同じ決まりで消す。時間はアプリの `TimeProvider`（`HeadlessApp.Time`）で進むので、テストは `Pump` で時間を進めて確かめる。ほかのプログラムが書いたことは、テストが `Text` などを書き換えることで表す（書き換えると、番号に当たる物が変わる）。公開の名前は足さない。頼みがあるかは、`ClearAfter` の戻り値と、時間を進めた後の中身で確かめる
- **使わないアプリ:** `ClearAfter` を呼ばないアプリは、タイマーも、起きた知らせの扱いも持たない。番号を覚えるのは、書くたびに 1 回 `GetClipboardSequenceNumber` を呼ぶことだけである
- **比べた物:** KeePass 2（設定 `ClipboardClearAfterSeconds` が 12、`ClipboardClearOnExit` が既定で有効）、1Password 8（90 秒で消す。終える時にも消す。コミュニティでの社員の説明）、Bitwarden（「Clear clipboard」。既定は消さない）は、どれもアプリ自身がタイマーを持つ。iOS は `UIPasteboard` の `setItems(_:options:)` に期限（`expirationDate`）を渡す。Android 13 からは、OS が一定の時間の後に消す（Android Developers の「Secure clipboard handling」）。Chromium は macOS でだけ、履歴に残さない中身に、非公開の呼び出しで 5 分の期限を付ける。Avalonia 12 はすぐに空にする `ClearAsync` だけを持ち、Flutter と GPUI は持たない
- **テスト:** 偽の時計で、時間が来ると消えること、来る前は消えないこと。後からほかの物が書かれると消さないこと。同じ文字を書き直されると消さないこと。同じアプリが後から書くと前の頼みが消えること。二度の `ClearAfter` で後の時間になること。0 で次の 1 件で消えること。負と長すぎる時間で投げること。書く前と失敗の後に `false` であること。終える時に消えること。Windows では、本物のクリップボードで、番号の確かめと、開けない時の開き直し（テストが開いたまま持つ）を確かめる。眠りは、期限の比べを、時計を差し替えて確かめる
- **測ること（実装の PR）:** 呼ばないアプリの実行ファイルの大きさ（NativeAOT、main と比べる）。フレームの道は変えない

**作る順（`XylemApp.Run`）:** 行 PL1 の前の `XylemApp.Run` と `DesktopWindow` のコンストラクタの順を保つ。ただし窓を見せるのは、最初のフレームを Present した後である（Issue #907 でオーナーが決定）。手順 4〜7 は `XylemApp.OpenWindow` で、本物の窓のテストも通る（4a）。§2.13「ウィンドウ」はここを指す。

1. 既定のキーの行を確かめ（§7「既定のキーと動作」）、呼んだスレッドを UI スレッドにする
2. 登録されたホストから `IPlatformApp` を作る。ホストはディスパッチャを作って `UiDispatcher.Current` と `SynchronizationContext` に置き（窓の根の関数が作る要素の画像のデコードが、その文脈に戻るため、§5.0.4）、Windows では OLE を初期化する
3. `IPlatformApp.Fonts` から UI スレッドに 1 つの `TextContext` を作る
4. 窓の核を作る（木と根のノード）
5. `IPlatformApp.OpenWindow` で、隠した窓を作る。Windows のホストは、窓、a11y の provider、レンダラ、時計、IME（TSF）の順に作る。隠した窓も、クライアント領域の大きさと、置かれたモニタの倍率を持つので、レンダラはその大きさで作る。IME は `Connect` が `TextInput` を読む前に要るので、ここで作る（4a。行 PL1 の前の `DesktopWindow` は、フレームと入力を作った後に作っていた）
6. 窓の核の `Connect` で、窓の描き先とスケジューラから `WindowFrames` を、`IPointerPlatform` から `WindowInput` を作り、今の可視性・活性化・設定の値を渡す。続けて `IPlatformWindow.Attach` で知らせをつなぐ
7. `Mount` で根の関数を呼び、最初のフレームを窓の大きさで描く。大きさは論理画素で、Windows のホストは `ClientSize` を `ScaleFactor` で割って渡す（行 PL1 の前の `DesktopWindow` と同じ）。`HeadlessApp` は `HeadlessOptions` の `Width`・`Height`・`Scale` を今と同じく割らずに渡すので、丸めは入らない。根の包みは、根の関数を呼ぶ間に、題名の棒と根の箱の背景を窓の表面に知らせる（§13.2「題名の棒」と「根の箱」）。最初のフレームは `Mount` の中で走り、その背景で描いて Present する。`RootMounted` で a11y に木を出し、`IPlatformWindow.Show` で窓を見せる（Windows は `ShowWindow` の `SW_SHOW`）。窓は、題名の棒と最初のフレームを持って見える。Flutter の Windows のテンプレートも、最初のフレームの後に窓を見せる（`packages/flutter_tools/templates/app/windows.tmpl/runner/flutter_window.cpp` の `SetNextFrameCallback` が `Show()` を呼ぶ）。Flutter のフレームは engine のスレッドで描くので、コールバックを待つ。ここの最初のフレームは `Mount` の中で同期に描くので、ループの回を待たずに見せる。そのため、根の関数か最初のフレームが投げれば、窓の核を捨てて（窓も壊れる）例外が呼び手に届き、隠れたままの窓は残らない。見せる時に、知らせはもうつながっている。活性化は `WindowInput` に届き、見せる時の大きさの変更（プロセスの最初の `ShowWindow` は、起動した側が渡した表示の指定を使う。最大化など）は、同期のリサイズの経路で描く（§2.11.1）。`HeadlessApp` は `XylemApp.OpenWindow` を通らず、ヘッドレスの窓は初めから見えているので、`Show` は何もしない
8. `IPlatformApp.Run` でループを回す。窓が閉じたら窓の核の `Closed` で数を減らし、0 になったら `Quit` を呼ぶ。ループを抜けたら、窓の核（窓を含む）、`TextContext`、ホストの順に捨てる。行 MW1 からは、2 の後にアプリの根の Scope を作り、数え方は終わり方のモードに従い、ループを抜けた後に窓の核より先にアプリの根を破棄する（§6.0.1）

**ホストの選び方:** ビルド時に RID で選ぶ（§2.9.1）。`XylemUI.Desktop` はどのホストも参照せず、`net10.0` になる。アプリは RID（`win-x64` など。RID が無い `dotnet run` ではビルドする OS）に合うホストを参照する。リポジトリの中では、`XylemApp.Run` だけで起動するサンプル（Counter・Todo）が、`samples/PlatformHost.targets` で RID を条件にホストを参照する。Windows のホストの型を直に使うプロジェクト（HelloText・HelloWindow・`benchmarks/XylemUI.E2E`・Windows のテスト）は Windows の TFM のままで、ホストを条件なしに参照する。条件にすると、ホストの無いビルドで自分のコードが型を失うためである（実装の PR 7、Issue #968）。パッケージでどう参照させるかは決めておらず、行 C0 で決める。`XylemUI.Desktop` の `buildTransitive` の targets が RID ごとの `PackageReference` を足す形は、確かではない。NuGet の restore は、パッケージの中の targets を読む前に走るので、その targets が足す参照は、同じ restore では取り込まれない。restore の依存の図は RID ごとに別になるので、RID を変えたビルドでも同じ形で取り込めるかを、確かめる必要がある。ホストのアセンブリは `[assembly: XylemUI.PlatformHost(typeof(Win32Host))]` で自分を名乗り、アプリの Source Generator が作るモジュールの初期化子が、既定のキーの行（`[assembly: DefaultKeyBindings]`、§7）と同じ形でホストを登録する。Generator は、アプリが参照するすべてのアセンブリの `PlatformHost` を、間接に参照するものまで読む（ビルドは推移的な参照もすべてコンパイラに渡す）。たとえば、`XylemUI.Testing.D3D11` を参照するテストの実行ファイルは、それが参照する Platform.Windows のホストを登録する。パッケージのアプリがホストをどう参照するかは、上のとおり行 C0 で決める。属性が名指すのは、ジェネリックでない公開の静的クラスで、`public static void Register()` を持つ。初期化子はそれを呼び、`Register` は Core の internal の `PlatformHostRegistry.Factory` に `Win32PlatformApp` を作る関数を置く（名前は PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定）。`[assembly: DefaultKeyBindings]` の型が `public static void AddDefaults(Keymap)` を持つのと同じ形である（`ActionTableGenerator` の診断 `NoAddDefaults`、XYLEM007）。リフレクションは使わない。Source Generator は、同じ形で 2 つの誤りを診断のエラーにする（PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定）。1 つのアプリが参照するアセンブリに `PlatformHost` が 2 つあるとき（XYLEM008。どのホストも登録しない）と、属性が名指す型に `public static void Register()` が無いとき（XYLEM009。そのホストは登録しない）である。ID は、今の Generator の最後（XYLEM007）の次から取る。ホストが登録されていなければ、`XylemApp.Run` は RID を名指しした `InvalidOperationException` を投げる。Windows のホストは `XylemUI.Platform.Windows` に置き、Platform.Windows が `XylemUI.Rendering.D3D11` を参照する。V1d の「Platform は Rendering を参照しない」（§2.13「ウィンドウ」）を改める。

**比べたもの（Flutter 3.47.8、Avalonia 12.1.4、GPUI（zed v1.25.3））:** 3 つとも、アプリの段の物と窓の段の物の 2 段を持ち、どちらも動的な呼び出し（仮想関数、インターフェース、`Box<dyn …>`）で呼ぶ。

- GPUI: アプリの段は `Platform`（`crates/gpui/src/platform.rs` 363 行目）で、`text_system`（366 行目）、`run`・`quit`（368・369 行目）、窓を返す `open_window`（416〜420 行目）、クリップボード（573・574 行目）、OS の見た目 `window_appearance`（423 行目）を持つ。窓の段は `PlatformWindow`（1193 行目）で、フレームの要求 `on_request_frame`（1257 行目）、入力 `on_input`（1258 行目）、大きさと倍率を一緒に渡す `on_resize`（1265 行目）、IME の `set_input_handler`（1225 行目）、描く `draw`（1276 行目）を持つ。core は窓を `Box<dyn PlatformWindow>` で持つ（`crates/gpui/src/window.rs` 1220 行目）。Windows ではレンダラが窓の状態の欄にあり（`crates/gpui_windows/src/window.rs` 67 行目、作るのは 145 行目）、`draw` はそれに渡す（1036〜1042 行目）。`WM_SIZE` ではレンダラの大きさを変えてから、論理の大きさと倍率で core の resize を呼ぶ（`crates/gpui_windows/src/events.rs` 256〜277 行目）。ここの `Resize` と同じ形である。vsync のスレッドは 1 つで、すべての窓を無効にする（`crates/gpui_windows/src/platform.rs` 479〜493 行目）。契約は窓ごと、Windows の実装は 1 つ、というここの形に当たる。ホストはビルド時に OS で選ぶ（`crates/gpui_platform/Cargo.toml` 50〜51 行目、`crates/gpui_platform/src/gpui_platform.rs` 67〜79 行目）。テストは `Platform` と `PlatformWindow` とディスパッチャを差し替える（`crates/gpui/src/platform/test/platform.rs` 430 行目、`test/window.rs` 308 行目、`test/dispatcher.rs` 114 行目）
- Avalonia: Windows のプラットフォームが、アプリの段の物を登録する（`src/Windows/Avalonia.Win32/Win32Platform.cs` 93〜113 行目。クリップボードは 93・94 行目、OS の設定 `IPlatformSettings` は 97 行目、窓を作る `IWindowingPlatform` は 100 行目）。描く時計も 1 つである（同 88 行目の `IRenderTimer`）。窓は `IWindowingPlatform.CreateWindow` で作る（`src/Avalonia.Controls/Platform/IWindowingPlatform.cs` 9 行目）。IME は窓ごとの機能で（`src/Windows/Avalonia.Win32/WindowImpl.cs` 340・347 行目）、クリップボードは窓ごとの機能としても引ける（同 362 行目）。OS の設定はアプリの段の 1 つの物で、色が変わると知らせる（`src/Avalonia.Base/Platform/IPlatformSettings.cs` 13〜54 行目）。ループは `IControlledDispatcherImpl.RunLoop`（`src/Avalonia.Base/Threading/IDispatcherImpl.cs` 42 行目）、起床は `Signal`（同 15 行目）で、プラットフォームが差し込む（`Win32Platform.cs` 86 行目）。ヘッドレスは `IWindowingPlatform` の実装を差し替える（`src/Headless/Avalonia.Headless/AvaloniaHeadlessPlatform.cs` 17・55 行目、`HeadlessWindowImpl.cs` 18 行目）
- Flutter（Windows の embedder）: 窓の段は、窓へ向かう `WindowBindingHandler`（`engine/src/flutter/shell/platform/windows/window_binding_handler.h` 41 行目。`GetWindowHandle` 50 行目、`GetDpiScale` 53 行目、IME の位置の `OnCursorRectUpdated` 59 行目）と、窓から来る `WindowBindingHandlerDelegate`（`window_binding_handler_delegate.h` 18 行目。`OnWindowSizeChanged` 28 行目、`OnPointerMove` 36 行目、`OnKey` 93 行目、`OnComposeChange` 132 行目）の 2 つである。文字の入力、設定、クリップボード、カーソル、a11y は engine に 1 つずつある（`flutter_windows_engine.h` 487・490・477・474・471 行目）。platform のタスクの runner を UI の runner にも使い（`flutter_windows_engine.cc` 352〜373 行目）、vsync の要求は engine に 1 つである（415〜418 行目）。同期のリサイズでは、platform のスレッドは `WM_SIZE` から戻らず、新しい大きさのフレームが出るまで（またはタイムアウトまで）、task runner を `PollOnce` で回しながら待つ（`flutter_windows_view.cc` 238 行目で `kResizeStarted` にし、248〜258 行目の繰り返しで待つ）
- ここと違う所: IME と a11y を窓の段に置くのは Avalonia（IME）と GPUI（IME）と同じで、engine に 1 つ置く Flutter と違う。TSF と AccessKit の adapter は窓に結び付くためである。文字の描き方を窓の段に置くのはここだけで、モニタごとに読むためである（3 つとも、OS の設定はアプリの段だけに置く）。ホストを実行時に OS で選ぶ形（Avalonia、`src/Avalonia.Desktop/AppBuilderDesktopExtensions.cs` 20〜33 行目）は採らない（`docs/design-decisions.md`「プラットフォームの契約」）

**測ること（実装の PR）:** 契約にする前と後を、`.cursor/rules/bench.mdc` のとおり、同じ機械で NativeAOT Release の 2 つのビルドを交互に、3 回以上ずつ測る。フレームの道で契約を通る呼び出しは、今もインターフェースかデリゲートの呼び出しで、フレームか OS の知らせ 1 つに 1 回である（`RequestFrame`、`Draw`・`Present`、`FramePresented`、`UpdateGestures`、ポインタの知らせ）。新しく増えるのは窓の核への 1 段の呼び出しだけで、それも測る。

- 起動: `XylemUI.E2E app-startup <counter>/Counter.exe --at 20,40` と `app-startup <todo>/Todo.exe --at-logical 282,52 --idle`（ほかの窓を最小化してから流す。アプリの窓は最前面にならず、印の点をほかの窓が覆うと場面が投げる。行 M1c、`docs/benchmarks/m1c-scenes.md`。起動から中身が画面に出るまで、何もしていない時の CPU・working set・private bytes、`docs/benchmarks/v1d-components.md`、`v3c-todo.md`）。4b が製品のコードに足すのは、E2E だけが使う internal の口（`Win32PlatformApp.WrapTarget` と、それを受ける `Win32PlatformWindow` の引数）だけである。口を使わなければ、描き先は今までどおりレンダラ 1 つで、フレームの経路に呼び出しも割り当ても増えない。そのため、`main` との比べは同じ経路の対照になる。契約にする前と後は、PL1 の前（6ad46ae）のビルドとも比べる（Issue #933 でオーナーが決定）
- フレーム: `frames 600 --tree`（フレームの間隔、Present から表示まで、取りこぼし、タイムアウトで回したフレーム）
- 入力の遅延: `input-latency --app <dir>/XylemUI.E2E.exe --app-args "app --tree"`（ホストを通る道）と `--app-args "app"`（`docs/benchmarks/r3-late-start.md`。木の無い対照で、PL1 の前のビルドとも比べる。Issue #933 でオーナーが決定）、`event-latency --presentmon <exe>`（ワーカーの投函から Present まで。起床の経路。表示までは PresentMon から取る。この機械では、間を空けて Present する合成の窓でフレーム統計が 1 秒以上止まったため。行 M1c でオーナーが決定、`docs/benchmarks/m1c-scenes.md`）
- リサイズ: `frames 600 --tree --resizes 100` と `--resizes-late N`（§2.11「待たずに出した Present」）は、窓の核の `Resize` を直に呼ぶ（`TreeScene.PresentOnResizePath`）ので、`WM_SIZE` とスワップチェーンの大きさの変更を通らない。前の数と比べるため、この形を残す。ホストの `WM_SIZE` の経路（`Win32PlatformWindow` の `Render`）は、新しい場面 `wm-size [frames] --resizes N`・`--resizes-late N` で測る。ホストの窓に `SetWindowPos` で大きさを変え、`WM_SIZE` から Present の終わりまで（`wm_size_to_present_ms`）と、その内訳を測る（Issue #933 でオーナーが決定）。`WM_SIZE` から Draw の始まりまで（`wm_size_to_draw_ms`）は、行 M1c（Issue #947）で 3 つに分けた。窓の同期の描画が呼ばれるまで（`wm_size_to_render_ms`）、スワップチェーンの大きさの変更（`swap_chain_resize_ms`）、窓の核の `Resize` から Draw の始まりまで（`core_resize_to_draw_ms`）である。`frames --tree --resizes` も、窓の核の `Resize` から Draw の始まりまでを同じ名前で出すので、2 つの経路の同じ段を比べられる。`wm_size_to_present_ms` には、窓の核の `Resize` が走らせる a11y の段も入り、`a11y_ms` としては出ない

E2E の場面とホスト（4b、Issue #933 でオーナーが決定）:

- **木の場面:** `frames --tree`（`--hover`・`--scroll`・`--list` を含む）、`wm-size`、`app --tree` は、Windows のホストを通る。`Win32PlatformApp.OpenWindow` で窓を開き、窓の核（`WindowCore`）の `Connect` と `Attach` でつなぐ。木・`WindowFrames`・`WindowInput`・スケジューラは窓の核とループのもので、Present をスケジューラに知らせるのは `WindowFrames` である。フレームを回すのは今までどおり場面のコールバックで、前の数と比べられる。時間は、ホストが窓の核に渡す描き先を包む internal の口（`Win32PlatformApp.WrapTarget`）で測る。場面は根の関数を `Mount` せず、箱を窓の核の根のノードの下に置き、`Mount` の最後と同じく `CancelFrame` の後に同期のリサイズの経路で最初のフレームを描く
- **木の無い場面:** `frames`（木なし）、`frames-heavy`、`app`（木なし）、`startup`、`idle`、`event-latency` は、M1a で他のフレームワークと比べる場面なので、直の窓（`Win32Window` と `D3D11Renderer`）のまま残す。`image-play`（行 IM1）も直の窓のまま残す
- **窓を開く順:** ホストの窓は隠して開き、モニタに置いてから見せ、その後に窓の核をつなぐ。見えている窓を動かすと起動が遅れるため（`.cursor/rules/bench.mdc`）である。レンダラが窓を見せる前にできるのはアプリと同じだが、アプリは最初のフレームの後に見せ（Issue #907）、場面は窓の核をつなぐ前に見せる。`app --tree` の起動は 4b では比べない
- **スレッド:** ホストは OLE を UI スレッドで初期化し、MTA のスレッドでは投げる。ホストを通す場面だけを、COM の STA の新しいスレッドで回す。E2E の `Main` に `[STAThread]` は付けず、ほかの場面のスレッドの状態を変えない
- **証拠:** `frames --tree` の出力に `host`・`presents`・`frames_not_presented`・`main_builds`・`text_input`・`accessibility_tree`・`a11y_ms`（a11y の段を場面がフレームの前に走らせ、別に測る）・`uia_provider`・`os_pointer`・`layout_width`・`layout_height` を足す。`build_ms` は、a11y の段を含まない点で main の直の窓の時と同じ意味である。ただし、ホストを通すと窓の核は常に `WindowInput` を持つので、`RunFrame` の `UpdateGestures`・`AdvanceFlings`・`AdvanceDragScroll` が `build_ms` に入る（main の直の窓には無い）。環境変数 `XYLEMUI_E2E_NO_UIA=1` は UIA の提供をやめ、a11y の段の費用を比べるのに使う。`XYLEMUI_E2E_NO_OS_POINTER=1` は OS のマウスのメッセージを窓の核に渡さず、ホバーの場面の動きが OS のポインタに乱されないかを比べるのに使う。2 つは出力の `uia_provider` と `os_pointer` に読み返す。`--hover` では `hover_misses`（動きの点で窓の当たりの判定が返すノードがホバーされなかった回）と `hover_on_other_box`（その点が狙った箱でなく、上に重なる後ろの箱のものだった回）と `hover_other_box_index`（その後ろの箱の番号）を足す。PR #943 の計測では、窓の論理サイズが 798 × 599 で、674 番の箱が 1 番の箱の中心を覆い、600 回の動きのうち 300 回が別の箱に当たった。main の時からそうだった。行 M1c（Issue #947）で、狙う 2 つの箱を、最初のフレームの当たりの判定が自分の中心を自分に返す箱のうち、木の順で最初の 2 つにした（箱の論理の位置から計算すると、800 × 600 なら 0 番と 1 番、798 × 599 なら 0 番と 21 番）。その番号を `hover_targets` に出し、`hover_misses` か `hover_on_other_box` が 0 でなければ場面が投げる。`wm-size` は 1 回ごとに、`WM_SIZE` が 1 回来て Present が 1 回あり、レンダラが新しい大きさになったことを確かめ、外れたら投げる。`wm-size` の `--resizes` と `--resizes-late` は偶数に限る（1 回ごとに 2 つの大きさを行き来するので、奇数だと後のフレームが大きい方のまま走り、`frames --tree` と比べられない）。`--resizes-late` は、300 フレームの後に遅い描き始めを待つフレームが無ければ 1 回も走らないので、走らなかった時は投げる（PR #943 のレビュー）
- **固定:** 論理プロセッサ 2 に固定し優先度を高くするのは、プロセスの中で完結する場面（`frames`、`wm-size`、`event-latency`）だけである。子のアプリと PresentMon を起こす `input-latency` と `app-startup` は、固定が子に受け継がれてコアを取り合うので、固定しない
- Zero-Alloc のテスト（§11.3）の数が変わらないこと
- Counter と Todo の NativeAOT の発行で、警告が 0 であることと、実行ファイルの大きさを main と比べること（`.cursor/rules/aot.mdc`）。増えたら map ファイルで理由を書く

**テスト（§12.1 の層）:**

- 層 2（`XylemUI.Core.Tests`）: 偽の `IPlatformWindow` と設定で、窓の核の `Mount`、最初のフレーム、閉じた時の後始末、設定の知らせ 1 回で木の値が変わることを、すべての OS で確かめる。`CurrentDispatcher` の物を作り、置く前は投げること、`Exchange` が前の値を返すことも確かめる（静的な `Current` は使わない。§2.12）
- 層 5（`XylemUI.Desktop.Tests`）: `HeadlessApp` が窓の核を通ってもゴールデンと振る舞いが変わらないこと。本物の窓（WARP）のテストは Windows のホストを通す
- `XylemUI.Platform.Windows.Tests`（本物の窓）: ホストを作ると OLE を初期化し、`UiDispatcher.Current` と `SynchronizationContext` を置き、捨てると戻すこと（2 回捨てても 2 回目は何もしないこと、ほかのスレッドから捨てると投げて何も変えないこと）。`Run` が `Quit` の値を返すこと、ワーカーからの `Wake` で待っているループが起きること。「ループの開始前の `Wake` は何もしない」はテストしない。起床の窓は最初に `Run` した時に作られ、テストのプロセスが終わるまで残るので、前のテストがループを回した後では、開始前の状態を作れないためである（PR #926 でオーナーが決定）。新しいプロセスで確かめるなら、E2E がすでに使っている、自分を別のプロセスで起こす形（`External`・`Startup`）か、このテストだけを持つテストのプロジェクト（xUnit v3 はテストのアセンブリごとにプロセスを分ける）を使う。どちらにするかは後で決める。2 つ目の `OpenWindow` が投げること、メッセージ専用の窓を持ち主にしたクリップボードの読み書き、`WM_SETTINGCHANGE` 1 つで設定の知らせが 1 回であること、壊す順。URI を開く口のテストは、上の「URI を開く口」の「テスト」に書く
- `XylemUI.Generators.Tests`: `PlatformHost` を持つアセンブリを 1 つ参照するアプリで、生成した初期化子がその型の `Register()` を呼ぶこと。2 つ参照するアプリで XYLEM008 が出て、初期化子がどのホストも登録しないこと。`Register` の無い型を名指すホストで XYLEM009 が出ること。既定のキーの行の診断（XYLEM007）のテストと同じ形で書く

**機能ごとのサポート状況マトリクス（例、実装時に全項目を埋める）**

| 機能                               | Windows                                              | macOS               | Linux(Wayland)                              | Linux(X11)                      |
| ---------------------------------- | ---------------------------------------------------- | ------------------- | ------------------------------------------- | ------------------------------- |
| カスタムタイトルバー               | Supported（§6.0.2、行 TB1）                          | Supported           | Best effort（コンポジタ依存）               | Supported                       |
| システムトレイ                     | Supported（§6.0.3、行 D6）                           | Supported           | Requires compositor support（§8.6）         | Supported                       |
| ファイルダイアログ                 | Supported（§6.0.3、行 D6）                           | Supported           | Requires portal（xdg-desktop-portal）       | Best effort                     |
| 通知                               | Supported（§6.0.3、行 D6）                           | Supported（行 D6m） | ポータルか `org.freedesktop.Notifications`（行 D6l） | 同じ（行 D6l）                  |
| Fractional Scaling                 | Supported(Per-Monitor DPI v2)                        | N/A(2x固定)         | Supported(`wp_fractional_scale_v1`、§6.1.1) | Unsupported（整数スケールのみ） |
| ウィンドウ背景 Mica                | Supported（Windows 11 22H2+、§6.0.2・§13.2）。それ以前は単色 | Unsupported（単色） | Unsupported（単色）                         | Unsupported（単色）             |
| 別ウィンドウのポップアップ（§7.3） | v1.0 で Supported                                    | v1.0（P06）         | v1.0（P04・P05）                            | v1.0（P04・P05）                |
| URI を既定のアプリで開く（行 PL2） | Supported（`ShellExecuteExW`）                       | Supported（`NSWorkspace`、P06） | v0.4 は `xdg-open`（P04）、v0.5 でポータルの `OpenURI` も（P05） | v0.4 は `xdg-open`（P04）、v0.5 でポータルの `OpenURI` も（P05） |
| ファイルとフォルダを既定のアプリで開く（行 PL3） | Supported（`ShellExecuteExW`）                       | Supported（`NSWorkspace`、P06） | v0.4 は `xdg-open`（P04）、v0.5 でポータルの `OpenFile` も（P05） | v0.4 は `xdg-open`（P04）、v0.5 でポータルの `OpenFile` も（P05） |
| ファイルを選んで示す（行 PL3） | Supported（`SHOpenFolderAndSelectItems`）            | Supported（`selectFile:inFileViewerRootedAtPath:`、P06） | v0.4 は親のフォルダを `xdg-open` で開くだけで、項目は選ばない（P04）。v0.5 でポータルの `OpenDirectory` で選ぶ（P05） | v0.4 は親のフォルダを `xdg-open` で開くだけで、項目は選ばない（P04）。v0.5 でポータルの `OpenDirectory` で選ぶ（P05） |
| OS の文字の大きさ（行 AX11、§4.17） | Supported（`IUISettings2::TextScaleFactor`、行 AX11a） | 1 倍のまま（ほかのアプリが読める口は未確認。行 P06 で調べ直す） | GNOME の `text-scaling-factor`（行 P04） | 同じ（行 P04） |

### 6.0.1 複数ウィンドウ（行 MW1）

1 つのアプリが、一番上の窓をいくつも開き、窓に持ち主のある窓（浮いたパネルなど）を付けられるようにする。UI スレッドは 1 つで、リアクティブのグラフは全ウィンドウで共有する（Grill の 4 巡目でオーナーが決定、Issue #868）。§6.0 の契約（行 PL1）の上に載せ、Windows のホストだけを書く。今のコードは、窓が開いている間の 2 つ目の `IPlatformApp.OpenWindow` を投げる（§6.0「形の決まったこと」）。この節はその口を開ける形を決める。

Grill の答えから直接は決まらなかった 9 点（下の MW1-a〜MW1-i）は、設計の PR のレビューで、推奨の形をオーナーが選んだ（PR #921 でオーナーが決定）。その答えでも決まらなかった 3 点（窓の位置の単位、開いた後の位置と状態を読む口と全画面、アプリの段の動作の `can`）も、推奨の形をオーナーが選んだ（PR #921 でオーナーが決定）。持ち主のある窓の位置を読む口も、その後にオーナーが決めた（下の「窓の位置と状態」）。

**決まったこと（Grill の 8 巡目でオーナーが決定、Issue #914）:**

- **Scope の持ち主（Q25）:** 一番上の窓の根の Scope は、すべての一番上の窓の上にある 1 つのアプリの根の Scope の子にする。持ち主のある窓（ダイアログ、浮いたパネル、窓のポップアップ）の根は、開いた側の Scope の子にする。アプリの `Provide` はアプリの根に置き、ロケールと OS の見た目は今どおり窓の根で置く（行 LC1・TH1）
  - Q25 の言葉の読み方: Q25 は「持ち主のある窓」に、ダイアログ、浮いたパネル、窓のポップアップを並べる。決まったのは Scope の親（開いた側の Scope の子）で、この 3 つはどれもそれに従う。ただし、作り方は 3 つで違う。浮いたパネルは、この節の `Window` の要素（自分の窓の核と木を持つ窓）である。窓のポップアップ（行 P10）は、§7.3 のとおり持ち主の窓の木の中の根で、別の HWND に描くだけで、窓の核を持たない。ダイアログは別の窓に出さず、窓の中のモーダルである（行 B7 の Grill の 1 巡目の 5 でオーナーが決定、Issue #1065。下の「モーダルの持ち主のある窓」）
- **D3D11 のデバイス（Q26）:** プロセスで 1 つにし、スワップチェーンを窓ごとに持つ。デバイスの喪失（行 R1）は全ウィンドウに効く。グリフアトラスも、全部の窓で 1 つにする（2026-12-26 にオーナーが決定。下の「グリフアトラス」）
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
        // 受け手を付けると、TAction の組も登録する（Issue #1604。§7「使わない部品の動作を exe に入れない」の「登録する口」）
}

// XylemUI（Core）。XylemUI.Testing の HeadlessApp も使うので、XylemUI.Desktop から Core へ移す
public sealed record WindowOptions(string Title = "XylemUI", float Width = 800, float Height = 600)
{
    public IReadOnlyList<LocaleData> SupportedLocales { get; init; } = [];   // 行 LC2 で要素を LocaleData にした（§4.11「宣言する所」）
    public Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>? ResolveLocale { get; init; }
    public ScreenPoint? Position { get; init; }                        // MW1-h。クライアント領域でなく窓の左上。null は OS の既定（CW_USEDEFAULT）
    public WindowState State { get; init; } = WindowState.Normal;      // MW1-h
    public TitleBarKind TitleBar { get; init; } = TitleBarKind.System; // 行 TB1（§6.0.2）。開いた後は変わらない。型は決定（PR #1012 の問い 1）
    public WindowBackdrop Backdrop { get; init; } = WindowBackdrop.Solid;   // 行 TB1（§6.0.2）。開いた後は変わらない。決定（PR #1012 の問い 2）
    public WindowSizeLimits SizeLimits { get; init; }                  // 下の「窓の大きさの範囲」。既定は制限なし
}

// クライアント領域の最小と最大の大きさ（論理画素）。0 は制限なし（下の「窓の大きさの範囲」）
public readonly record struct WindowSizeLimits(float MinWidth = 0, float MinHeight = 0, float MaxWidth = 0, float MaxHeight = 0);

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
    [UiThreadOnly] public void SetSizeLimits(WindowSizeLimits limits);   // 開いた後に大きさの範囲を変える。下の「窓の大きさの範囲」
}

public sealed class WindowClosingEventArgs : EventArgs
{
    public WindowCloseReason Reason { get; }
    public bool Cancel { get; set; }
    public string? ShutdownBlockReason { get; set; }   // 行 D6（§6.0.3「OS の終了」）。OSShutdown で取り消す時に OS の画面に出す文
}

public enum WindowCloseReason : byte
{
    User,           // 閉じるボタン、Alt+F4、タスクバー（WM_CLOSE）
    Code,           // WindowHandle.Close
    OwnerClosing,   // 持ち主の窓が閉じる
    AppQuit,        // XylemApp.Quit
    OSShutdown,     // 行 D6。サインアウト、シャットダウン（§6.0.3「OS の終了」）
}

// XylemUI（Core）。Elements に足す。持ち主のある窓
[UiThreadOnly] public static Element Window(Signal<bool> isOpen, Func<Element> render, OwnedWindowOptions? options = null);

public sealed record OwnedWindowOptions(string Title = "", float Width = 400, float Height = 300)
{
    public Action<WindowClosingEventArgs>? Closing { get; init; }   // MW1-i。User・OwnerClosing・AppQuit・OSShutdown（行 D6、§6.0.3）で呼ぶ
    public ScreenPoint? Position { get; init; }                     // MW1-h。null は持ち主の中央
    public Signal<WindowState>? State { get; init; }                // 両方向。開く時の値が初めの状態、null は Normal（PR #921 でオーナーが決定）
    public Signal<WindowSizeLimits>? SizeLimits { get; init; }      // 片方向（窓は書かない）。null は制限なし。下の「窓の大きさの範囲」
    public Action<WindowPlacement>? PlacementChanged { get; init; } // PR #921 でオーナーが決定。下の「窓の位置と状態」
    public bool IsModal { get; init; }                              // 行 B7 の Grill（Issue #1065）でオーナーが決定。下の「モーダルの持ち主のある窓」
    public TitleBarKind TitleBar { get; init; } = TitleBarKind.System; // 行 TB1（§6.0.2）。行 TB1 が先に入るので、この型を入れる 3 つ目の PR が一緒に入れる。PR #1012 の問い 1・24 で決定
    public WindowBackdrop Backdrop { get; init; } = WindowBackdrop.Solid;   // 同じ。PR #1012 の問い 2 で決定
}
```

- **置き場所:** 窓の一覧、アプリの根、終わり方のモード、アプリの段のドラッグは、Core の internal の `AppCore`（窓の核 `WindowCore` と同じ置き方）が持つ。`XylemApp` は `AppCore.Current`（`XylemApp.Run` と `HeadlessApp.StartAsync` が置く）に渡すだけの薄い入口である。`HeadlessApp` で動かすアプリのコードが `XylemApp.OpenWindow` を呼んでも、ヘッドレスの窓が開く。`Window` の要素も `AppCore.Current` で開く。`WindowOptions` は、Core の `Window` の要素と `HeadlessApp` が使えるように、名前空間 `XylemUI` のまま `XylemUI.Desktop` から Core へ移す
- **`AppCore.Current` の置き換えと戻し:** `UiDispatcher.Current`（§2.12「置く所」）と同じく、`XylemApp.Run` と `HeadlessApp.StartAsync` は、走り始めに前の値を取っておいて置き換え、終わる時（`Run` が戻る時、`DisposeAsync`）に前の値へ戻す。`XylemUI.Desktop.Tests` は、ヘッドレスの UI スレッドの仕事の中で本物のループを回し、終わった後もそのヘッドレスのアプリを使う（今の `XylemApp.cs` 48〜51 行目のコメントの場面）。戻さないと、その後の `XylemApp.OpenWindow` が終わった本物のアプリへ行く。テスト（層 5）: `HeadlessApp` の中で `XylemApp.Run` を回して戻った後、`XylemApp.Windows` がヘッドレスの窓を返すこと
- **スレッド（§2.12）:** どの入口も `UiThread.VerifyAccess` で UI スレッドを確かめ、`[UiThreadOnly]` を付ける（アナライザー XYLEM100 が、ワーカーのラムダからの呼び出しを知らせる）。ワーカーから窓を開くには、`IUiDispatcher.Post` で UI スレッドへ渡す。`Closing` と `Closed` は UI スレッドで上げる。ハンドラはアプリのコールバックなので、同期の描画の間は `SynchronousRenderGuard.RunOrDefer`（§2.11.1）を通す
- **`Closing` と `Closed` の中の Scope:** `WindowHandle` の 2 つのイベントは C# のイベントで、登録した時の Scope を覚えないので、今の Scope の無い所で上げる。中で `Context<T>.Use` を呼ぶと、§2.13「引ける所」のとおり `InvalidOperationException` になる。使う値は、登録する前に引いて変数に取る。`OwnedWindowOptions.Closing` は、`Window` の要素を作った時の今の Scope を覚え、その中で呼ぶ（ノードのハンドラと同じ、§2.13「ハンドラを動かす Scope」）。その Scope は窓が開いている間は生きている。テスト（層 5）: `WindowHandle.Closing` の中の `Use` が投げること、`OwnedWindowOptions.Closing` の中の `Use` が開いた側の値を返すこと
- **`OpenWindow` がすること:** 根の関数を呼び、最初のフレームを描いてから戻る（今の `Mount` と同じ）。GPUI の `open_window` も、返す前に 1 回描く（`crates/gpui/src/app.rs` 1516〜1521 行目）。窓のハンドラ、Effect、ほかの窓の根の関数の中からも呼べる。Computed の計算の中では、ほかの Scope の操作と同じく `InvalidOperationException` を投げる
- **フレームの中の `OpenWindow`:** ほかの窓のフレーム（`WindowFrames.RunFrame` の中、Effect が流れる段を含む）か同期の描画（`SynchronousRenderGuard` の中）の間に呼ばれた `OpenWindow` と `Window` の要素は、窓を作り、根の関数を呼んで木を作るが、最初のフレームはその場で描かず、新しい窓のスケジューラに頼んで戻る。フレームの中でもう 1 つの窓のフレームを回すと、`GlyphAtlas`・`TextContext` の作業の配列（UI スレッドに 1 つ、§3.2）と a11y の段が入れ子になるためである。最初のフレームは、走っているフレームが戻った後のループで回る。テスト（層 5）: 窓 A のフレームの中で流れる Effect が窓 B を開くと、B の最初のフレームが A のフレームの後に回り、`RunFrame` が入れ子にならないこと（入れ子の深さを数える）
- **アプリが走っていない時（MW1-c、PR #921 でオーナーが決定）:** `XylemApp.Run` の外（`Main` の中で `Run` より前、`Run` が戻った後）で `OpenWindow`・`Windows`・`Quit`・`Provide` を呼ぶと、`InvalidOperationException` を投げる。最初の窓は `Run` の引数で開くか、`Run(Action start)` の `start` の中で開く。Avalonia はライフタイムを作る前の `Window.Show` を許す。GPUI は `Application::run` のコールバックの中だけで窓を開ける（`App` がそこにしか無い）。XylemUI は GPUI の形にする。走る前に開いた窓には、フレームの時計もディスパッチャも無いためである。アプリが終わった後（`Quit` の後など）で `Run` が戻る前の `OpenWindow` も、同じ例外を投げる（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994586219)でオーナーが決定）
- **`Windows`:** 一番上の窓だけを開いた順に返す。持ち主のある窓は入れない（`Window` の要素の持ち主が持つ）。GPUI の `windows()`（`app.rs` 1476 行目）は全部の窓を返す。Avalonia の `ClassicDesktopStyleApplicationLifetime.Windows`（`src/Avalonia.Controls/ApplicationLifetimes/ClassicDesktopStyleApplicationLifetime.cs` 51 行目）も、開いた窓を持ち主によらず入れる（85〜93 行目。終える時に `w.Owner is null` で選び分ける、203 行目）。持ち主のある窓はアプリが `WindowHandle` を持たないので、XylemUI の一覧には入れない
- **`Window` の要素:** `Dialog`（§13.1）と同じく、大きさ 0 で流れの外のアンカーのノードを返す。開閉の Signal が true の間、窓を開き、開いた側の Scope の子で `render` を呼んで、窓の木の根に付ける。false になるか開いた側の Scope が破棄されたら、窓を閉じる（`Closing` は上げない。アプリが決めたので）。利用者が閉じるボタンで閉じ、取り消されなければ、Signal に false を書く（`Popup` と同じく書き込める Signal、§7.3「開閉の signal は書き込める」）。持ち主は、アンカーのある木の窓である。持ち主のある窓は、自分の `UiTree`・`WindowFrames`・`WindowInput`・a11y の木を持つ（窓の核を 1 つ持つ）。ポップアップ（§7.3）は持ち主の木の中の根であり、持ち主のある窓とは違う
  - 開く時（導いた）: 開いた側の窓がまだ開いている途中（根の関数の中で、Signal が初めから true の時）なら、その窓が出た後に開く。先に開くと、持ち主のある窓が持ち主より先に画面に出る。Signal への書き込みは Effect で窓に届くので、窓と木はその場で作り、画面に出すことと `IsModal` で持ち主を使えなくすることは、流れの後に UI スレッドのキューで行う。`ShowWindow` は持ち主に `WM_ACTIVATE` を同期で送り、持ち主の FocusOut のハンドラが流れの途中で走るためである（下の「反応の流れの中で閉じる時」と同じ理由）
  - 開けなかった時（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8072888477)）: レンダラを作れないなどで窓が開かないか画面に出せなければ、作りかけた窓を閉じて `ErrorReporting` に知らせ、Signal は true のまま変えない。アプリが false と true を書けば、もう一度開く
- **Win32 の持ち主のある窓:** `CreateWindowEx` の親に持ち主の HWND を渡す。Microsoft の「Window Features」の頁の「Owned Windows」は、持ち主のある窓はいつも持ち主より z の順で上にあり、持ち主を壊すと OS が壊し、持ち主を最小化すると隠れる、と書く。XylemUI は、持ち主の HWND を壊す前に、持ち主のある窓を自分で閉じる（下の「閉じる順」）ので、OS が壊すのを当てにしない。持ち主の最小化で隠れたことは、§2.11「隠した窓と最小化した窓のフレーム」の `WM_WINDOWPOSCHANGED` で読める。本物の窓のテスト `AppRunTests.OwnedWindow_StaysAboveItsOwner_AndHidesWithIt` が確かめる（PR #1943）
  - 持ち主のある窓が、さらに窓を持つ時: 窓 A が B を、B が C を持つ時、A を最小化すると B も C も隠れ、A を戻すとどちらも戻る。B を自分で最小化していた時は、A を戻しても C は出ず、B を戻した時に出る（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8305506418)、Issue #2537）。Windows が自分で隠すのは、最小化した窓が直接持つ窓だけである（2027-01-02 に Windows 11 の PC で実測）。そこで、持ち主と一緒に隠れる窓は、その知らせ（`WM_SHOWWINDOW` の `SW_PARENTCLOSING`）で `ShowOwnedPopups` を呼んで自分が持つ窓を隠し、また出る時に、自分が最小化していなければ同じ関数で戻す。自分で最小化していた窓は、最小化したまま戻す。`DefWindowProc` に任せると、元の大きさに戻ってしまう（2027-01-02 に同じ PC で実測）ので、この時は渡さずに `SW_SHOWNA` で出す。`ShowOwnedPopups` が戻すのは、この関数か持ち主の最小化が隠した窓だけである。ヘッドレスの窓も同じ結果にする。本物の窓のテストは `AppRunTests.OwnedWindow_OfAnOwnedOne_HidesWithTheFirst`
  - 持ち主が替わる時: `Window` の要素が `MovableContent` の中にあり、その中身が別の窓へ移った時は、移した先の窓が持ち主になる（2027-01-02 にオーナーが決定。§2.7「別の窓へ移す時」）。行 RP1 の 4 つ目の PR で作る
- **モーダルの持ち主のある窓（MW1-g、PR #921 でオーナーが決定）:** 行 MW1 の `Window` の要素は、持ち主を使えなくしない（モードレス）。持ち主を使えなくする窓（Avalonia の `ShowDialog`、`src/Avalonia.Controls/Window.cs` 1153 行目。持ち主を `UpdateEnabled` で使えなくする、1194〜1206 行目）を足すかは、ダイアログを窓に出すかと一緒に、行 B7 の Grill の問いにした（行 B7 の文）。答え（行 B7 の Grill の 1 巡目の 5、2026-12-05 にオーナーが決定、Issue #1065）: 行 B7 のダイアログは窓の中のモーダルのままで、OS の窓に出さない（§7.3 Q2、§13.1「ダイアログとフライアウトの組」）。持ち主を使えなくする窓は、行 MW1 の実装の 3 つ目で `OwnedWindowOptions.IsModal` として足した。開いている間、持ち主の窓を Avalonia の `UpdateEnabled` と同じく使えなくする（Win32 では持ち主の `EnableWindow(false)`、閉じたら戻す）。WinUI の `ContentDialog` も既定は窓の中で、窓に出すのは `UnconstrainedPopup` の時だけである（`ContentDialog_Partial.cpp` 670 行目）
  - 使えなくするのは、モーダルの窓を出す直前である。戻すのは、モーダルの窓を閉じると決まった時、その OS の窓を壊す前である。使えない持ち主のまま壊すと、OS はほかのアプリの窓を活性にする。持ち主のコードと描画は止めない。ヘッドレスでは、使えない窓へ注入したポインタとキーは届かない。本物の窓では、`EnableWindow(false)` にした窓へ OS が入力を届けないので、同じにする（導いた）

#### 窓の位置と状態（MW1-h、PR #921 でオーナーが決定）

- **開く時の位置と状態:** `WindowOptions` と `OwnedWindowOptions` に、窓の左上の位置（`Position`）と状態（`State`: 通常・最大化・最小化・全画面）を足す。`WindowOptions.State` は初めの値、`OwnedWindowOptions.State` は両方向の `Signal<WindowState>?` で、開く時の値が初めの状態である（下の「持ち主のある窓の状態の Signal」）。一番上の窓の `Position` が null なら OS の既定の位置（Win32 は `CW_USEDEFAULT`）、持ち主のある窓の `Position` が null なら持ち主の窓の中央に出す。Avalonia の `WindowStartupLocation.CenterOwner`（`src/Avalonia.Controls/Window.cs` 1265・1281・1339 行目）に当たる。中央に置くと持ち主のモニタの作業領域からはみ出す時は、作業領域の中へ寄せる（Avalonia の `ApplyScreenConstraint`、同 1357〜1371 行目、WPF も同じ。題名の棒と閉じるボタンにマウスが届くように、2026-12-26 に[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8094684816)）。窓が作業領域より大きい軸では、作業領域の始まり（左か上）にそろえる。題名の棒と閉じるボタンに、マウスが届くようにするためである。WPF と同じで（dotnet/wpf 6bdc37ec の `Window.cs` 3842〜3849 行目）、Avalonia は持ち主の中央のまま両端がはみ出す（1364〜1367 行目。[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8072889412)）。持ち主が最小化されている時は、持ち主のモニタの作業領域の中央にする（Avalonia の 1281〜1289・1331 行目と、WPF の 3803〜3806 行目と同じ。[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8072889812)）。`State` が通常でなければ、`Width`・`Height`・`Position` は元に戻した時の大きさと位置である。GPUI の `WindowBounds`（`crates/gpui/src/platform.rs` 2629〜2638 行目）も、最大化と全画面に元に戻す時の矩形を持つ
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
  - **全画面の間に OS が送る大きさの知らせ:** `WM_SIZE` の `wParam` は、最大化なら `SIZE_MAXIMIZED`、最小化なら `SIZE_MINIMIZED`、どちらでもない大きさの変化なら `SIZE_RESTORED` である（Microsoft の `WM_SIZE` の頁）。頁は全画面に触れないので、ホストの全画面の印で読み分ける。全画面の間の `SIZE_MINIMIZED`（タスクバーのボタンやシステムメニューでの最小化）は、全画面から出たこととして扱わない。上の「全画面から最小化へ」と同じく、全画面の印と取っておいた配置を持ったまま `Minimized` にする（出たこととして扱うと、タスクバーから戻した時に、枠の無い通常の窓が残る）。`SIZE_MAXIMIZED`（OS が最大化した時）は、全画面から最大化へ出たこととして扱い、様式を戻し、取っておいた配置の矩形を元に戻した時の矩形にして、取っておいた配置を捨てる。全画面の間の `SIZE_RESTORED` は、最小化から戻った時（上）とモニタの矩形が変わった時で、全画面のままにする。利用者のキーの Win+↑ と Win+D では、全画面の窓に `WM_SIZE` は来ない。窓は全画面のままで、Win+D でも最小化されず（`IsIconic` は 0）、前から外れるだけである。システムメニューの最小化と復帰（`SC_MINIMIZE`、`SC_RESTORE`）では来る（2027-01-01 に、行 MW1 の使い捨てのテストで、125 % のノート PC で確かめた）
  - **`PlacementChanged`:** 1 回の変化につき 1 回上げる。`SetState` が `ShowWindow` と `SetWindowPos` を何度か呼んでも、その途中の `WM_SIZE` では上げず、`SetState` が戻る前に 1 回上げる。反応の流れの中で呼ばれた時は、`SetState` はすぐ戻り、流れの後の OS の呼び出しの後に 1 回上げる。OS を呼ばなかった求め（置き換えられた、捨てられた、今と同じ）では上げない（下の「活性化」の「反応の流れの中」の規則）。OS からの変化（利用者の最大化、上の `WM_SIZE`）は、その知らせで 1 回上げる。タイトルバーを押して、窓を動かさずに離した時は上げない（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7995441469)でオーナーが決定）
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

#### 窓の大きさの範囲

アプリは、窓の最小と最大の大きさを `WindowSizeLimits` で決める。渡さなければ、窓の大きさは今までどおり OS だけが決める。

**決まったこと（オーナーが決定、[Issue #1630 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8120140150)と[その次のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8120199010)、7〜9 は [2027-01-02 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8285030404)、10 と 11 は[その次のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8285092860)）:**

1. 書き方は `SizeLimits` という 1 つの値にする。一番上の窓は `WindowOptions.SizeLimits` で渡し、開いた後は `WindowHandle.SetSizeLimits` で変える。持ち主のある窓は `OwnedWindowOptions.SizeLimits`（`Signal<WindowSizeLimits>?`）で、Signal に書けば変わる
2. 最小だけでなく、最大も決められる
3. 最大を決めた窓を最大化すると、決めた大きさで止まる
4. アプリが決めない時に、窓の中身から自動で決めることはしない
5. 最小と最大が同じ窓は、利用者が大きさを変えられない。最大化のボタンは、OS のタイトルバーでも自前のタイトルバーでも灰色で、押せない。端を引いても大きさは変わらず、Win+Up も効かない
6. 自分でタイトルバーを描くアプリには、`WindowControls.CanMaximize` で、最大化できるかを知らせる
7. 開く時の大きさが範囲の外なら、一番近い範囲の中の大きさで開く（Avalonia も同じ。保存した大きさで開くアプリが、範囲を変えた版でも開ける）
8. 最大の大きさで止まった最大化の窓は、作業領域の左上に出る。Windows が、大きさだけを止めて場所を変えないのと同じである
9. 最小と最大が同じ窓に、アプリのコードが `SetState(Maximized)` を呼ぶと、状態は最大化になり、大きさは変わらない。5 は利用者の操作を止める物で、アプリの呼び出しは止めない
10. 開いた後に範囲を変えて今の大きさが外になると、左上の角を動かさずに、すぐに一番近い範囲の中の大きさへ変える。`PlacementChanged` を 1 回上げる。Flutter もすぐ変える（下の表）
11. 最大化している間に最小と最大が同じになった窓は、最大化のままその大きさになり、元に戻すボタンだけは押せる。戻した後は灰色になり、最大化できない。この場合の上流の動きは調べていない

**導いたこと:** 上の答えと、ほかの決定から決まる点である。

| 点 | 動き | 理由 |
| --- | --- | --- |
| 単位と測る所 | クライアント領域の論理画素。倍率の違うモニタへ移ると、その倍率で物理画素になる | `Width`・`Height` と同じ。Avalonia と Flutter も、枠を除いた大きさに倍率を掛ける |
| 制限が無い値 | 0。幅だけ、最小だけ、のように一部だけを決められる | 既定の値がそのまま「制限なし」になる |
| 最大化・最小化・全画面の間に範囲を変えた | 状態は変えず、元に戻した時の大きさを変える。最大化の窓は、新しい最大の大きさにもすぐなる | `Placement` は元に戻した時の大きさを持つ（上の「窓の位置と状態」） |
| 全画面 | 範囲に関わらずモニタを覆う | 全画面はモニタを覆う状態である。Flutter も全画面の間は保存した大きさだけを直す |
| OS の決めた最小より小さい最小 | OS の最小が残る | 自前のタイトルバーの最小の幅（§6.0.2）と同じく、大きい方を使う |
| 負の値、有限でない値、最大を超える最小 | `ArgumentException` を投げる | 書き間違いなので、開く前に知らせる。`WindowOptions` のほかの値と同じ |
| 反応の流れの中での `SetSizeLimits` | 流れの後で行い、最後の値だけを使う | `SetState` と同じ |

- **Windows での実装:** `WM_GETMINMAXINFO` の `ptMinTrackSize` と `ptMaxTrackSize` に、範囲に倍率を掛けて枠を足した値を書く。枠と倍率は、聞かれた時の窓の DPI の物である。Windows は最大化の大きさも `ptMaxTrackSize` で止める。最小と最大が同じ窓は、様式から `WS_THICKFRAME` と `WS_MAXIMIZEBOX` を外す。これで、システムのボタンが灰色になり、端を引いても大きさが変わらない（Flutter と Avalonia も同じ様式を外す）。最大化の間だけは、元に戻すボタンのために `WS_MAXIMIZEBOX` を残す。Avalonia も、大きさは変えられて最大化はできない窓で、同じようにする（`src/Windows/Avalonia.Win32/WindowImpl.cs` 1485 行目）。`SC_MAXIMIZE` は、様式に関わらず受けない。自前のタイトルバーでは、上端の帯の当たりを無くし、システムメニューの「最大化」と「サイズ変更」を灰色にする
- **自前のタイトルバーの部品:** `Primitive.TitleBarButton` の最大化のボタンは、`CanMaximize` が false で最大化もしていない間、使えない（`Disabled`）。支援技術にも使えないと伝わる。`Fluent.TitleBar` は、アイコンをテーマの使えない前景色（`ColorNeutralForegroundDisabled`）で描く
- **スナップ:** Windows のスナップのレイアウトは、窓の最小の幅より狭い区画に窓を収められない。Microsoft は、最小の幅を 500 epx 以下にすることを求め、330 epx 以下を勧めている（「Support snap layouts for desktop apps on Windows 11」の頁）。XylemUI は止めず、XML docs に書く
- **ヘッドレス:** `HeadlessOptions.SizeLimits` で主の窓の範囲を渡す（`TitleBar`・`Backdrop` と同じ形なので導いた）。利用者の操作の代わり（`Resize`・`MoveTo`）は範囲の中の大きさになり、最大化は画面と最大の小さい方になる。最小と最大が同じ窓は、`ToggleMaximize` で最大化しない
- **ほかの OS:** `IPlatformWindow.SizeLimits` と `SetSizeLimits` が口である。macOS は `NSWindow` の `contentMinSize` と `contentMaxSize`、X11 は `WM_NORMAL_HINTS`、Wayland は `xdg_toplevel` の `set_min_size` と `set_max_size` が当たる。どれも実装する時に確かめる

**比べたもの:**

| | 書き方 | 最大化 | 変えられない窓 |
| --- | --- | --- | --- |
| Avalonia 12.1.4 | `MinWidth`・`MinHeight`・`MaxWidth`・`MaxHeight`。クライアント領域に枠を足す（`src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 786〜815 行目）。開いた後に変えられる（`src/Avalonia.Controls/Window.cs` 279〜284 行目） | `ptMaxTrackSize` で止まる | `CanResize` と `CanMaximize` の別の値で、様式を外す（`WindowImpl.cs` 1485〜1489 行目） |
| Flutter 3.47.8 | 1 つの制約（`smallest` と `biggest`）。クライアント領域に倍率を掛け、枠を足す（`engine/src/flutter/shell/platform/windows/host_window.cc` 445〜469 行目）。変えるとすぐ大きさを直す（547〜585 行目） | 同じ | 大きさを変えられない窓は `WS_THICKFRAME` と `WS_MAXIMIZEBOX` を外す（`host_window_regular.cc` 16〜21 行目） |
| GPUI（zed v1.25.3） | `window_min_size` だけ（`crates/gpui_windows/src/events.rs` 210〜219 行目） | 止める口は無い | 最小と最大が同じ形は無い |

WPF と WinUI は最小と最大の両方を持つ。WPF の頁は、最大化した窓も `MaxWidth` と `MaxHeight` までの大きさだと書く。GTK は、窓の最小を中身から決める（`gtk/gtkwindow.c` 4325〜4355 行目）。答えの 4 のとおり、XylemUI は決めない。

**テスト:** 値の規則は `WindowSizeLimitsTests`（Core と Desktop）、使えないボタンと読み上げは `TitleBarTests.MaximizeButton_IsDisabled_WhileTheSizeIsFixed`、見た目は `fluent-titlebar-{light,dark,high-contrast}-fixed.png` のゴールデンで確かめる。本物の窓は `Win32WindowSizeLimitsTests` で、100 % と 150 % の範囲、最大化の大きさと場所、開いている間の変更、OS のタイトルバーの最大化のボタンが使えないと答えること（`WM_GETTITLEBARINFOEX`）を確かめる。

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

- **聞く順:** 閉じる窓の持ち主のある窓（子）に、開いた順に 1 つずつ聞く。子に聞く時は、先にその子の子に同じ順で聞き、最後にその子自身の `Closing` を上げる（子の部分木ごとに深さ優先）。子の理由は、閉じる窓の理由が `User` か `Code` なら `OwnerClosing`、`AppQuit` なら `AppQuit`、`OSShutdown`（行 D6、§6.0.3「OS の終了」）なら `OSShutdown` のままである（Avalonia も、`WindowClosing` の時だけ子に `OwnerWindowClosing` を渡す、`Window.cs` 650〜652 行目）。ある部分木で誰かが取り消せば、その部分木の上の窓には聞かない。1 つの子が取り消しても、残りの子の部分木には聞き続ける。子のどれも取り消さなければ、閉じる窓自身の `Closing` を聞く。1 つでも取り消しがあれば、何も閉じず、閉じる窓自身の `Closing` は上げない。Avalonia の既定（`WindowClosingBehavior.OwnerAndChildWindows`、`Window.cs` 73〜86 行目）の `ShouldCancelClose`（641〜680 行目）と同じ順である。Avalonia も、子のループ（654〜660 行目）で取り消しを覚えたまま残りの子に聞き続け、各子の `ShouldCancelClose` がその子の子に先に聞く。聞き続けるので、保存していない窓が 2 つあれば、利用者は 2 つの問いを 1 度に見る。テスト（層 5）: 子 2 つ（1 つ目が取り消す）と孫 1 つで、`Closing` を受けた窓の順（孫、1 つ目の子、2 つ目の子）と、持ち主の `Closing` が上がらないこと
- **閉じる順:** 聞き終えたら、持ち主のある窓を深い方から閉じ、最後に自分を閉じる。Avalonia の `CloseInternal` も子を先に閉じる（`Window.cs` 627〜639 行目）。同じ持ち主の窓どうしは、開いた順に閉じる。窓 1 つを閉じる手順は §6.0 の窓の核の `DisposeRoot` とホストの壊す順のとおりで、`Closed` は根の Scope を破棄した後に上げる
- **取り消された時の子:** 子の `Closing` が呼ばれた後に、別の子か持ち主が取り消すと、先の子は `Closing` を受けたまま閉じない。Avalonia と同じで、`Closing` は「閉じてよいか」の問いであり、閉じたことの知らせは `Closed` だけである
- **聞いている途中の閉じ方（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8072890583)）:** 持ち主のある窓に聞いている間、その上の窓も聞いている途中と数える。持ち主のある窓の `Closing` の中で、持ち主の `Close()` や `XylemApp.Quit` を呼んでも、何も閉じない。1 つの窓の `Closing` の中でその窓の `Close()` が何もしないのと同じである
- **Signal で閉じる時:** `Window` の Signal に false を書いた時と、開いた側の Scope が破棄された時は、`Closing` を聞かずに閉じる（その窓の子も聞かずに閉じる）。アプリのコードがすでに閉じると決めているためである。`Popup` も同じ
- **反応の流れの中で閉じる時:** 開いた側の Scope の破棄（Effect の中の `Show` の作り直しなど）と Signal への false は、バッチと Effect の流れの途中で起きる。そこで窓の核は、根の Scope の破棄、フレームを止めること、`Closed` までをその場で行い、OS の窓を隠して壊すこと（`IPlatformWindow.Dispose`）は UI スレッドのキュー（`IUiDispatcher.Post`）に回し、流れが終わった後のループで行う。活性の窓を隠すか壊すと、OS は同じ入力の待ち行列の窓に `WM_ACTIVATE` を同期で送る（Microsoft の `WM_ACTIVATE` の頁: 非活性になる窓、活性になる窓の順に同期で送る）。その場で壊すと、ほかの窓の `SetActive` と FocusIn・FocusOut のハンドラが、流れの途中で呼び返される。回している間、OS の窓は最後に描いた画を出したまま、入力を窓の核へ渡さない（根が無い。`IPlatformWindow.Detach`）。`WM_CLOSE` からの閉じ方（下）は、ループのメッセージの中で、流れの外なので、その場で壊す。窓の根の cleanup か `Closed` のハンドラが、別の窓を閉じた時は、どちらの OS の窓も、外側の窓を閉じ終えてから壊す。内側で壊すと、まだ cleanup が走っている外側の窓まで壊れるためである。テスト（本物の窓、3 つ目の PR）: 活性の持ち主のある窓を Effect の中で閉じると、持ち主の窓の FocusIn が Effect の流れの外（バッチの深さ 0）で届くこと
- **OS の閉じる要求:** `WM_CLOSE` は今 `DestroyWindow` をすぐ呼ぶ（`src/XylemUI.Platform.Windows/Win32Window.cs` 525〜527 行目）。行 MW1 から、ホストは `WM_CLOSE` を窓の核へ渡し（`WindowCore.CloseRequested`、下の「変わる契約」）、窓の核が上の手順で決め、閉じる時だけ `IPlatformWindow.Dispose` を呼ぶ。`WM_CLOSE` が同期の描画の中で来たら、`SynchronousRenderGuard.RunOrDefer` で描画の後に回す。窓が開いている途中（根の関数か `Show` が自分でループを回した時）に来たら、`OpenWindow` が戻った後に、UI スレッドのキューから聞く。OS の窓そのものが途中で壊れたら、`OpenWindow` は閉じた窓を返し、終わり方のモードの判定もふつうに行う（Issue #1180）
- **`Closing` のハンドラが例外を投げた時（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7986778273)でオーナーが決定）:** 窓は開いたままにする。例外は、`WindowHandle.Close` と `XylemApp.Quit` では呼んだ側へ、利用者の閉じる操作では呼んだ側が OS なので `ErrorReporting`（`ExceptionSource.Window`）へ行く。Avalonia 12.1.4 は、コードから閉じる時は逆で、ハンドラが投げても窓を閉じる（`Window.cs` 591〜609 行目の `CloseCore`: `close` を先に `true` にし、`finally` で `CloseInternal` を呼ぶ）。利用者の閉じる操作では、投げると `CloseInternal` に進まない（616〜625 行目の `HandleClosing`）
- **比べたもの:** GPUI は利用者の閉じる操作でだけ、窓の `on_window_should_close` の答え（bool）を聞く（`crates/gpui/src/window.rs` 6868〜6879 行目）。持ち主のある窓を閉じる順は、GPUI では読んでいない。Flutter 3.47.8 の実験の `DialogWindowController` は、持ち主のあるダイアログは持ち主と一緒に閉じると書く（`packages/flutter/lib/src/widgets/_window.dart` 554〜562 行目）。取り消しの形は読んでいない

#### アプリが終わる時

- **モード:** `AppOptions.QuitMode`。`Default` は、macOS で `Explicit`、ほかで `LastWindowClosed` である。GPUI の `QuitMode`（`crates/gpui/src/app.rs` 457〜466 行目。`Default` を読む所は 3181〜3183 行目の `cfg!(not(target_os = "macos"))`）と同じ 3 つにする。Avalonia の `ShutdownMode`（`src/Avalonia.Controls/ShutdownMode.cs` 13・18・23 行目）の `OnMainWindowClose` は持たない。どれを主の窓とするかの印を API に足すことになり、決定の Q28 に無い
- **数え方:** 数えるのは一番上の窓だけである。持ち主のある窓が残っていても、一番上の窓が 0 になれば終える（その時には、持ち主のある窓は持ち主と一緒に閉じている）。GPUI は窓が空になったら `quit` を呼ぶ（`app.rs` 3186〜3188 行目）
  - 開発者の道具の窓（§12.6「画面」、行 DT4）は、アプリの窓に数えない。`XylemApp.Windows` にも出ず、`Closing` を聞く相手でもない。アプリの最後の窓が閉じたら、道具の窓も閉じる
- **最後の窓で終える時:** 最後の窓の `Closed` の後に `IPlatformApp.Quit` を呼ぶ。`Closing` を聞き直すことはしない（その窓は聞き終えて閉じている）
- **ループを終える順:** 最後の窓が閉じても、`IPlatformApp.Quit` は OS の窓を壊し終えてから呼ぶ。先に `WM_QUIT` を入れると、窓を壊す途中で OS か COM がメッセージを回した時に取られ、ループが終わらなくなるおそれがある
- **`Closed` のハンドラが次の窓を開く時（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994379987)でオーナーが決定）:** 最後の窓の `Closed` の中で別の窓を開くと、アプリは終わらない。始まりの画面から本体の窓へ移るアプリのためである
- **始まりの関数が窓を開かない時（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994379987)でオーナーが決定）:** `Run(Action start)` の `start` が窓を 1 つも開かずに戻ると、`LastWindowClosed` でもループを回す。後から開いた窓が全部閉じるか、`Quit` を呼ぶと終わる。`start` の中で開いた窓が全部閉じていれば、ループを回さずに 0 を返す
- **`XylemApp.Quit`（MW1-e、PR #921 でオーナーが決定）:** 開いている一番上の窓すべてに、開いた順に、上の「聞く順」の手順で `Closing`（理由 `AppQuit`）を聞く。ある窓が取り消しても、残りの窓には聞き続ける。1 つでも取り消せば、どの窓も閉じず `false` を返す。どれも取り消さなければ、開いた順の逆に窓を閉じ、アプリの根を破棄し、ループを終えて `true` を返す（`Run` は `exitCode` を返す）。聞かずに終える形は持たない。Avalonia は、聞く `TryShutdown` と聞かない `Shutdown` の 2 つを持ち（`ClassicDesktopStyleApplicationLifetime.cs` 67〜75 行目）、`TryShutdown` は取り消さなかった窓から順に閉じてしまう（201〜211 行目）。GPUI の `quit` は窓に聞かずにプラットフォームを終える（`app.rs` 1231〜1233 行目）。ここは、聞いて全部か無しかにする。途中まで閉じたアプリは、利用者から見て半端だからである。`Closing` のハンドラの中（どの窓の、どの理由でも）の `Quit` は、聞いている途中なので何もせず `false` を返す（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994586219)でオーナーが決定）
- **OS の終了（MW1-g、PR #921 でオーナーが決定）:** サインアウトやシャットダウンの `WM_QUERYENDSESSION` で窓に聞くかは、行 MW1 に入れず、行 D6（OS の統合）の Grill の問いにする（行 D6 の文）。Avalonia は `OSShutdown` の理由で聞く（同 206〜208 行目）。行 D6 の Grill の問い 4 で聞くと決まり（2026-12-23、Issue #164）、`WindowCloseReason` に `OSShutdown` を足した（§6.0.3「OS の終了」）
- **Explicit で窓が無い時:** ループは窓が無くても回る（メッセージ専用の窓、§2.11）。Windows では見える物が無くなるので、Explicit を選んだアプリは、トレイ（行 D6）か自分の `Quit` で終える

#### フレームの段（ループ 1 つで窓がいくつも）

- **契約:** スケジューラの契約は窓ごと（`IPlatformWindow.FrameScheduler`）、Windows の実装はループごと（行 PL1、§2.11「スケジューラの単位」）。行 MW1 は、窓ごとの項目（保留のコールバック、時計の待機オブジェクト、最後のフレームが Present したか、余った合図の数、遅く描き始めるためのタイマー）を持つ。`Win32FrameScheduler` がその窓 1 つの項目で、ループの `Win32FrameClocks` が項目を束ね、待つ物を集め、結果を渡す。行 MW1 の前は、ループに `Win32FrameScheduler` が 1 つで、項目を 1 つずつしか持たないので、2 つ目の窓の `RequestFrame` が前の窓のコールバックを置き換え、片方を閉じると時計が両方で止まる
- **時計（MW1-d、PR #921 でオーナーが決定）:** 窓ごとに自分のスワップチェーンの待機オブジェクトを時計にする。ループは、フレームを頼んでいる窓の待機オブジェクト（遅く描き始める待ちの間はその窓のタイマー、Present しなかった後は S3 のタイマー）を、メッセージと一緒に 1 回の `MsgWaitForMultipleObjectsEx` で待つ。窓 1 つが同時に待つ物は 1 つなので、待つ物の数は頼んでいる窓の数と同じである
  - 理由: §2.11 の「遅く描き始めるフレーム」は、窓のスワップチェーンのフレーム統計から次のリフレッシュを求め、主ディスプレイの時刻を返す DWM の `DwmGetCompositionTimingInfo` を、60 Hz のパネルの上の窓と合わないとして退けた。リフレッシュレートの違う 2 つのモニタに窓を置くと、1 つの時計では片方の窓の測った契約（Present から表示まで、取りこぼし、入力から表示まで）が守れない
  - 比べた 3 つは、どれも 1 つの時計ですべての窓を回す。GPUI は vsync のスレッド 1 つが `DwmFlush` で待ち（`crates/gpui_windows/src/vsync.rs` 30〜59 行目）、リフレッシュのたびにすべての窓を無効にする（`crates/gpui_windows/src/platform.rs` 437〜493 行目）。Flutter 3.47.8 の Windows のエンジンは vsync の待ちを 1 つ持ち（`engine/src/flutter/shell/platform/windows/flutter_windows_engine.cc` 415〜418・717〜723 行目）、1 回の `drawFrame` がすべての描画のビューを描く（`packages/flutter/lib/src/rendering/binding.dart` 691〜702 行目）。Avalonia は描く時計を 1 つ持ち（`src/Windows/Avalonia.Win32/Win32Platform.cs` 88 行目）、描くループと Compositor もプロセスに 1 つである（同 99・137〜138 行目）。ここが窓ごとに分けるのは、上の理由で、測った契約がスワップチェーンごとだからである
  - 1 つの時計の形を採ると、1 つの `Batch` で動いた 2 つの木が同じリフレッシュで描かれる利点がある。窓ごとの時計では、2 つの窓に同じ変化が出るのが最大 1 リフレッシュずれることがある（下の「1 つのバッチで 2 つの木」）
- **窓ごとのタイマー:** 今の `Win32FrameScheduler` は、S3 の高分解能のタイマー（`_timer`、Present しなかった後に 16 ms ごとに鳴る）と、遅く描き始める待ちのタイマー（`_lateTimer`）を 1 つずつ持ち、待つ物を `WaitHandle` で 1 つ選ぶ（`src/XylemUI.Platform.Windows/Win32FrameScheduler.cs` 141〜148・162〜165 行目）。行 MW1 から、2 つのタイマーは窓の項目ごとに持つ。共有にすると、ある窓の Present しなかった状態で、ほかの窓まで 16 ms のタイマーで回ることになり、窓ごとの時計の意味が無くなる。窓 1 つにつき、待つのは今どおり 3 つのうちの 1 つである
- **窓ごとの期限（50 ms のタイムアウト）:** 今のループは、待機オブジェクトを `SwapChainWaitTimeoutMilliseconds`（50 ms）を限りに待ち、`WAIT_TIMEOUT` でもその結果を `RunFrame` に渡す（`src/XylemUI.Platform.Windows/Win32MessageLoop.cs` 157〜176 行目。`RunFrame` の呼び出しは 176 行目。§2.11「Present しないフレーム」）。待つ物が N 個になると、1 つの `WAIT_TIMEOUT` では、どの窓の期限が過ぎたかが分からない。そこで、窓の項目が待機オブジェクトを待ち始める時に、期限（今の時刻 + 50 ms）を持つ。ループは、待機オブジェクトを待っている項目の期限の最も早いものから今を引いた時間（0 未満なら 0）をタイムアウトにして待つ。タイマーを待つ項目は期限を持たない（今の `WaitTimeoutMilliseconds` がタイマーでは `INFINITE` なのと同じ）。待ちから戻ったら、理由（鳴った・タイムアウト・メッセージ）によらず、期限の過ぎた項目を次の順で扱う。まず、その項目の待機オブジェクトをタイムアウト 0 で確かめ、鳴っていれば `WAIT_OBJECT_0` として、その窓の `RunFrame` に渡す（期限ちょうどに鳴った合図を、タイムアウトと数えない）。鳴っていなければ、`WAIT_TIMEOUT` として渡す（今のタイムアウトと同じく、`ClockTimeouts` を数え、合図の数え直しの守りが働く、§2.11「待たずに出した Present」）
- **待つ物の上限と窓の数:** `MsgWaitForMultipleObjectsEx` に渡せるハンドルは `MAXIMUM_WAIT_OBJECTS` から 1 を引いた数（Windows SDK 10.0.26100.0 の `um/winnt.h` 2681 行目で `MAXIMUM_WAIT_OBJECTS` は 64 なので、63）までである（Microsoft の `MsgWaitForMultipleObjectsEx` の頁の `nCount`）。ループは、窓のほかに、デバイスの喪失とアダプターの変化のイベントを 1 つずつ待つ（行 R1、§5.0.2「デバイスの喪失からの復帰」の「見つけ方」）ので、窓に使えるのは 61 である。窓 1 つが待つのは 1 つなので、同時にフレームを頼んでいる窓が 61 までなら全部を 1 回で待てる。開ける窓の数は縛らない。頼んでいる窓が 61 を超えた時は、前の回で待たなかった窓から順に 61 を選んで待ち、選ばなかった窓があればタイムアウトを 16 ms 以下にする。戻ったら、選ばなかった窓の待つ物もタイムアウト 0 で確かめる（下の「順と公平さ」）。61 を超える窓が同時に動く場面は測らず、テストで、62 の窓が頼んでいてもどの窓のフレームも 2 回の待ちのうちに回ることを確かめる
- **順と公平さ:** 同じ頁は、いくつかが鳴っていても、配列の最も前の鳴ったものを返すと書く。いつも同じ窓が先に返らないよう、ループは 1 回の待ちから戻ったら、鳴ったものを返した窓に結果を渡した後、残りの頼んでいる窓の待つ物をタイムアウト 0 で順に確かめ、鳴っていればその窓にも渡す。確かめる順は、前の回で最後に渡した窓の次から始める。タイムアウト 0 の確かめも待機オブジェクトの合図を 1 つ使う（同じ頁の Remarks: 鳴って戻った物の状態を変え、セマフォなら数を 1 つ減らす）ので、鳴っていた窓の結果（`WAIT_OBJECT_0`）は、必ずその場でその窓の `RunFrame` に渡す。確かめて渡さないことはしない。渡された `RunFrame` は、今のとおり窓ごとの数え方で決める。負っている合図（`_owed`）があればその合図を返すだけでフレームを回さず（`src/XylemUI.Platform.Windows/Win32FrameScheduler.cs` 324〜347 行目）、遅く描き始める時はタイマーを掛けて戻る（353 行目）。そうすれば、§2.11 の合図の数え方（待った数と Present した数の差）は、窓ごとに、1 つの窓の時と同じに保たれる
- **窓のフレームの中身:** 窓 1 つのフレームは §2.10 の段（§5.0「フレームの中身」）のとおりで、変えない。窓の核ごとの `WindowFrames` が自分の木だけを進める。アニメーションの一覧、フレームの時刻、`GlyphAtlas.BeginFrame`、Present の数え方、隠した窓の止め方（§2.11）は、どれも窓ごとである
- **1 つのバッチで 2 つの木:** 1 つの `Batch`（§2.2.1）が 2 つの窓のシグナルを動かすと、閉じた所で Effect が流れ（窓によらない）、それぞれの木の印が付き、それぞれの木の `FrameNeeded` が自分の窓の `RequestFrame` を呼ぶ。layout と描画は、それぞれの窓のフレームで行う。同じバッチの変化は、各木の次のフレームに必ず入る。2 つの木の印が付く時はバッチの閉じた時で同じなので、片方の木だけが古い値で描かれるフレームは無い。窓ごとの時計（上の MW1-d）なので、描かれるリフレッシュがずれることはある
- **同期の描画:** `WM_SIZE` の同期の描画（§2.11.1）は、今どおりその窓だけを描く。ほかの窓の保留のフレームは、描画の後のループで回る。GPUI も、ある窓を描いている間のほかの窓の描画の要求を後に回す（`crates/gpui_windows/src/events.rs` 35〜68・1320〜1335 行目の `DrawCoordinator`）。XylemUI では `SynchronousRenderGuard` がこれに当たる。OS のモーダルループ（窓の移動とリサイズ、メニュー）の間、ほかの窓のフレームは窓のタイマーで回す（§2.11.1）
- **閉じた窓:** 窓を閉じる時、ホストは、レンダラが待機オブジェクトを閉じる前に、その窓の項目を待つ物の一覧から外す（今の `SetFrameClock(0)` に当たる。§6.0「ホストが持つもの」）。同じ頁は、待っている間にハンドルを閉じると振る舞いが決まらないと書く。ほかの窓の項目には触れない

#### デバイス、アトラス、資源

- **デバイス:** Windows のホストのアプリの段（`Win32PlatformApp`）が、D3D11 のデバイスと即時のコンテキストを 1 組持ち、窓ごとのレンダラはそれを借りてスワップチェーンを作る。作る時は最初の窓を開く時（`XylemApp.Run` の中）で、捨てる時は最後の窓とループの後である。WARP への切り替え（§5.0）はデバイスを作る時の 1 回で、全部の窓が同じアダプタで描く。2 つ目からの窓のレンダラを作れない時は、WARP に変えず、`OpenWindow` が投げる（§5.0.2「作る時の WARP への切り替え」、PR #1652 でオーナーが決定）。GPUI も DirectX のデバイスをプラットフォームに 1 つ持ち（`crates/gpui_windows/src/platform.rs` 100・413〜420 行目）、全部の窓に渡す（319 行目）。Flutter はエンジンに `egl::Manager` を 1 つ持つ（`flutter_windows_engine.h` 461 行目）。即時のコンテキストは UI スレッドだけが使うので、鍵は要らない。`D3D11Renderer.Render` は、毎フレーム、使う状態を全部結び直すので、2 つのレンダラが 1 つのコンテキストを交互に使っても、前の窓の状態は残らない
- **デバイスの共有の物（シェーダと状態）:** デバイスだけでなく、シェーダ、入力の並び、サンプラー、2 つのブレンドの状態も、窓の間で共有する。2 つ目の窓のために同じ物を作り直さないことが要件なので、これらを、Rendering.D3D11 の internal sealed の `D3D11DeviceResources` に置く。シェーダは exe の中のバイトコードから作る（§5.2「シェーダーのコンパイル」）
  - 持つ物: デバイスと即時のコンテキスト、4 つの頂点シェーダと入力の並び（パスの 2 つを含む）、22 個のピクセルシェーダ（11 種類を、状態の外と中の 2 つずつ）、トリリニアのサンプラー、通常と ClearType のブレンドの状態。どれも作った後に変えない物である
  - レンダラに残す物: スワップチェーン、描き先、`_targetConstants`、インスタンスと行のバッファ（`RowBuffer`）、層の pool、画像のテクスチャ、オフスクリーンのテクスチャ。窓の大きさか中身で変わる物である
  - 持ち主: `Win32PlatformApp` が最初の窓を開く時に作り、最後のレンダラを捨てた後、ループの後に捨てる。レンダラは借りるだけで、解放しない。テストとベンチマークがレンダラだけを作る形（`D3D11Renderer.Create` に共有の物を渡さない）は、レンダラが自分の `D3D11DeviceResources` を作って持ち、捨てる時に一緒に捨てる
  - 見せ方: `D3D11DeviceResources` は Rendering.D3D11 の internal の型で、持ち主の `Win32PlatformApp` は Platform.Windows にある。今の `XylemUI.Rendering.D3D11.csproj` の `InternalsVisibleTo` は、`XylemUI.Rendering.D3D11.Tests`・`XylemUI.E2E`・`XylemUI.Desktop.Tests`・`XylemUI.Testing.D3D11` の 4 つで、Platform.Windows は無い（18〜24 行目）。そこで、`<InternalsVisibleTo Include="XylemUI.Platform.Windows" />` を足し、internal の `D3D11Renderer.CreateFirst(…, out D3D11DeviceResources)` と `D3D11Renderer.Create(D3D11DeviceResources shared, nint window, int width, int height, bool composed)` を足す。最初の窓は `CreateFirst` で開き、共有の物とその窓のレンダラを一緒に作る。ハードウェアで作れなければ、どちらも放して WARP で作り直すためである（§5.0.2）。2 つ目からの窓は `Create` で共有の物を借りる。`Win32PlatformApp` では `Win32Graphics` がこの 2 つを選ぶ。公開の `D3D11Renderer.Create(nint window, int width, int height, bool useWarp = false)`（368 行目）は、公開のメンバーの引数に internal の型を置けないので、そのまま残し、自分の共有の物を作る形になる。§6.0 は行 PL1 の 7 つ目の PR について「Rendering.D3D11 から Platform.Windows への `InternalsVisibleTo` は足さない」と書く。理由は、その時ホストが使う `D3D11Renderer` のメンバーがどれも public だからである。行 MW1 の 1 つ目の PR は、internal の `D3D11DeviceResources` を使うので、これを足す。§6.0 のその文は PL1 の 7 つ目の PR の範囲の話で、MW1 の 1 つ目の PR が足した時に「行 MW1 で足した」と書き足す
  - 借りるレンダラを捨てる時: 自分の物を放した後、即時のコンテキストの `ClearState` と `Flush` を呼ぶ。D3D11 は物を遅れて壊すので、`Flush` しないと、放したスワップチェーンがデバイスの次の `Flush` まで残る。フリップのスワップチェーンは HWND に 1 つしか付かないので、残ると同じ窓に作り直せない（Microsoft の `ID3D11DeviceContext::Flush` の頁の「Deferred Destruction Issues with Flip Presentation Swap Chains」）。行 MW1 の前は、デバイスも一緒に捨てていた。テストで、開いて閉じるのを繰り返しても、生きている物の数が増えないことを確かめる
  - デバイスの喪失（行 R1）: 共有の物はどれもデバイスの子なので、デバイスと一緒に 1 度作り直し、各レンダラは作り直した物を借り直す
  - 確かめ方: 2 つ目の窓を開く時間（下の「測ること」）は計測で見る。2 つ目のレンダラが 1 つ目と同じシェーダを使うことは、レンダラを 2 つ作るテストで確かめる
- **契約:** デバイスは Windows のホストの中のことで、Core の契約（§6.0）には出ない。外部サーフェス（§5.0.5）の LUID も、窓によらず同じになる
- **デバイスの喪失（行 R1）:** 見つけ方、作り直す順、回数は §5.0.2「デバイスの喪失からの復帰」に書く。デバイスはプロセスに 1 つなので、喪失は全部の窓に一度に効く。R1 は、デバイスを 1 度作り直し、全部の窓のスワップチェーンと GPU の資源を作り直し、どの窓も変わらないフレームでも 1 度描き直す形で設計する。GPUI も喪失を見つけたら、デバイスを作り直して全部の窓に知らせる（`crates/gpui_windows/src/platform.rs` 1709〜1745 行目）。行 MW1 は R1 を入れない。R1 までは、喪失で落ちるのは今と同じで、落ちる窓が全部になる
- **グリフアトラス（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8082120441)）:** 全部の窓で 1 つにする。GPU のテクスチャも 1 組である。Todo の窓 4 つで、private bytes が 32.3 MB から 13.4 MB に、GPU のメモリが 11.1 MB から 5.1 MB に減り、`Draw` の時間は変わらなかった（`docs/benchmarks/mw1-atlas.md`）。アトラスは、アプリの段（`XylemApp.Run`）が最初の窓を開く前に作り、最後の窓の後に捨てる。窓の核は借りるだけである（`WindowCore.Connect`）。ヘッドレスの窓は、デバイスは 1 つを分け合い（§2.7「別の窓へ移す時」）、レンダラとアトラスは窓ごとに持つ。描く窓が替わると、その窓のアトラスのページをテクスチャへ送り直す
  - **持ち主:** テクスチャは `D3D11DeviceResources` が持ち、レンダラが借りる。どのレンダラが送っても全部の窓に効くので、変わった領域は、送った時に一覧から消せる。レンダラごとに送った版を持つ必要は無い
  - **追い出し:** 1 つの窓が新しい字を置くと、ほかの窓の表示の一覧が使う区画を追い出すことがある。一覧の字の場所が古くなるので、その窓は、一覧をもう 1 度描く前に作り直す。画面に出ている絵は、描き直すまで変わらない。動かない窓は、追い出しだけでは描き直さない。一覧を作り直さずに描くのは、ポップアップだけを描き直すフレームと、開発者の道具が重ねる絵（§12.6）だけを描き直すフレームである。このフレームの前か途中に追い出しがあれば、同じフレームで窓の一覧とポップアップの一覧を全部作り直す。追い出しがあったことは、アトラスの世代（`GlyphAtlas.Generation`）で知る。どの区画が追い出されたかは見ないので、自分の字が残っていても作り直すことがある
  - **フレームの番号（実装の PR で決めた。導いた）:** アトラスのフレームの番号は、今のフレームが使う区画を追い出しから守る。窓は、一覧を全部作る時に、自分が最後に作った番号と今の番号を比べる。同じなら番号を進め、違えばほかの窓が始めた番号に加わる。こうすると、交代で描く窓は同じ番号の中で描き、互いの字を追い出さない。2 つの窓の字を合わせると上限（`MaxPages`）を超える時は、どちらかを毎フレーム描き直すのでなく、ページを足す（`PageLimit` まで）。加わった番号の中で場所が足りなければ、窓は自分の番号を始めて、同じフレームで一覧を作り直す。窓が 1 つの時は、いつも番号を進めるので、前と同じ動きになる
    - 窓ごとに番号を進める形は採らない。2 つの窓が毎フレーム描き、字の合計が上限を超えると、互いの字を毎フレーム追い出し、ラスタライズし直す
  - **ポップアップの窓（行 P10）:** 別ウィンドウのポップアップも、同じアトラスを使う
- **フォントと整形:** `TextContext` は UI スレッドに 1 つ（§3.2、行 PL1 の 6 つ目の PR）。窓が増えても 1 つのままである
- **画像のキャッシュ:** アプリに 1 つ（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8300755865)、§5.0.4「範囲と鍵」）。アプリで 1 つの木（`UiTree`）が持つ（§2.7「別の窓へ移す時」）
- **OS の設定:** アプリの段の 1 つのオブジェクト（§6.0）。`WM_SETTINGCHANGE` はトップレベルの窓すべてに届くので、窓が N 個なら N 回読み直すが、値が変わったときだけ 1 回知らせる（§6.0「OS の設定」）。知らせは、開いている窓の核すべてに渡す

#### キーとフォーカス

- **フォーカス:** フォーカスは窓ごと（窓の核ごとの `FocusManager`、§7.2）で、どの窓がキーを受けるかは OS の活性化で決まる（窓の核の `Input.SetActive`、§7「キーの入力とフォーカス」）。同時に活性の窓は 1 つである。非活性の窓のノードに `Focus()` を呼ぶと、その窓のフォーカスを移すが、OS の窓は活性化しない。窓を前に出すのは `WindowHandle.Activate`（ホストの `IPlatformWindow.Activate`）である。窓が活性になると、その窓が覚えていたフォーカスのノードに戻る（今の一つの窓と同じ）。GPUI もフォーカスを窓ごとに持つ（`crates/gpui/src/window.rs` 1288 行目）
- **キーの経路:** キーは活性の窓の木の、フォーカスのあるノードから窓の根まで配る（今のとおり）。持ち主のある窓の経路は、自分の根で終わり、持ち主の窓へは続かない。ポップアップ（§7.3 Q14）が開いた側へ続くのは、同じ窓の中だからである。Avalonia と GPUI の持ち主のある窓のキーの経路は読んでいない
- **アプリの動作（MW1-f、PR #921 でオーナーが決定）:** どの窓でも効くショートカット（Ctrl+N で新しい窓）のために、`XylemApp.OnAction<TAction>` でアプリの根に動作のハンドラを置く。活性の窓の経路の bubble の最後（窓の根の後）に呼ぶ。経路のどのノードも動作を受けなかった時だけ走る。GPUI のアプリ全体の動作のハンドラ（`cx.on_action`、`crates/gpui/src/app.rs` 2621〜2635 行目の説明「bubble の終わりに走る」）と同じ位置である。GPUI はそれを、フォーカスした窓の経路の capture の前にも回す（`crates/gpui/src/window.rs` 6497〜6520 行目）。ここは bubble だけにする（`OnAction` の既定の段と同じ）。ハンドラは、呼んだ時の今の Scope に属し、その Scope が破棄されると外れる（ノードの `OnAction` と同じ、§2.13「持ち主と外し方」）。始まりの関数の中で呼べば、アプリの根と一緒に生きる。XylemUI の既定の動き（Tab での移動、キーでのスクロールなど、§7「既定のキー」）より先に走り、アプリが受けた動作では既定の動きは走らない（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994586219)でオーナーが決定）
  - 受けられるか（PR #921 でオーナーが決定）: `XylemApp.OnAction` は、行 B1 の Q13 で公開にした `OnActionsOf<T>` と同じ `Func<TAction, bool>? can`（null はいつも受けられる）を取る。メニューとコマンドパレットが動作を受けられるかを問う時（`CanDispatch`、§7「メニューの項目が動作を指す形」）は、問いの経路の窓の根の後に、アプリの段のハンドラにも聞く。`can` は、`OnActionsOf<T>` と同じく問う側の計算の中で走るので、読んだ Signal が変われば問いが計算し直される。テスト（層 5）: アプリの段の `can` が false の間、その動作を指すメニューの項目が Disabled で、Signal で true にすると次のフレームで Enabled になること。経路のノードが受ける時は、アプリの段の `can` を呼ばないこと

#### ポップアップの窓の a11y（行 P10 への約束）

- 行 P10 の別ウィンドウのポップアップ（`WindowedPopupHost`、§7.3）の節は、今どおり持ち主の窓の AccessKit の木に、主の木の後に入れる（§4.4.1「a11y の木」）。ポップアップの HWND には adapter を作らない。Avalonia も、ポップアップの根の peer を `Popup` の peer の子にする（`src/Avalonia.Controls/Automation/Peers/PopupAutomationPeer.cs` 18〜22・27〜40 行目）
- 節の矩形は持ち主の窓のクライアント領域の外に出る。§4.4.1 のとおり、窓の節の `transform` と各節の `bounds` で表せる
- **Avalonia と違う所:** Avalonia のポップアップの窓は `WindowImpl` を継ぎ（`src/Windows/Avalonia.Win32/PopupImpl.cs` 12 行目）、自分の `WM_GETOBJECT` にポップアップの根の peer を返す（`src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 930〜936 行目）。持ち主の木に接いだのと同じ peer なので、UIA の `ElementFromPoint` はポップアップの上でもその節に着く。XylemUI のポップアップの HWND は AccessKit の provider を持たないので、`ElementFromPoint` はポップアップの HWND の既定の provider に着くおそれがある
- **残りの作業（行 P10）:** 実機で、Narrator が別ウィンドウのメニューを読むことと、S10 の形の UIA のクライアントのテストで、ポップアップの上の `ElementFromPoint` が持ち主の木の節を返すことを確かめる（Grill の 8 巡目でオーナーが決定、Issue #914）。別ウィンドウのポップアップは行 P10 で作るので、確かめるのも P10 である。返さなければ、ポップアップの HWND の `WM_GETOBJECT` の答え方を P10 の Grill に持ち帰る
- 一番上の窓と持ち主のある窓は、窓ごとに adapter と a11y の木を持つ（今の窓と同じ。GPUI も窓ごとに adapter を作る、`crates/gpui_windows/src/window.rs` 1084 行目）

#### 窓をまたぐドラッグ

2026-12-26 にオーナーが、下の「値を戻す」「窓を前に出さない」「落とせない所」と細かい点を決めた（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8096056090)）。

- **持ち場所:** ドラッグの状態（運ぶ値、ドラッグ元、像、ドロップ先、効果）を、窓の `WindowInput` から `AppCore` へ移す（`AppDrag`）。アプリに同時に 1 つのドラッグだけを持つ。GPUI の `active_drag` もアプリの段に 1 つである（`crates/gpui/src/app.rs` 822 行目）。行 MW1 の前は、窓ごとに 1 つだった
- **ポインタ:** ドラッグ元の窓はポインタをキャプチャしたままである。Microsoft の `SetCapture` の頁は、キャプチャした窓の上でボタンを押し、押したままなら、マウスの入力をその窓に送ると書く。タッチとペンは、触れている間 OS がキャプチャする（行 I1a、PR #389）。ドラッグ元の窓の核は、アプリに窓が 2 つ以上ある時、ポインタが動くたびに画面の座標（物理画素）で `IPlatformApp.WindowAt` を引く。クライアント領域の外へ出た時だけでは足りない。窓 B が窓 A の上に重なっていれば、A の領域の中の点でも、見えているのは B だからである（導いた）。返った窓の座標に直し、その窓の木でドロップ先を探す（§7「ドロップ先」と同じ規則）。どの窓の上でもなければ、今どおり、ドラッグ元の `External` が中身を返せば OS のドラッグに渡す。ほかのアプリの窓がドラッグ元の窓を覆う所は、今どおりドラッグ元の窓の中として扱う。渡す中身が無い時は、どの窓の上でもない間、ドラッグは最後にいた窓に残る。その窓の一覧は、縁の外でもスクロールを続ける（1 つの窓の中のドラッグと同じ。導いた）。窓が 1 つのアプリは `WindowAt` を呼ばない
- **値を戻す（オーナーが決定。#603 の決まりを変える）:** OS のドラッグに渡した物が、ドラッグ元の窓を含む同じアプリのどれかの窓に入ったら、`DroppedFiles`・`DroppedText` ではなく、元の型付きの値のアプリ内のドラッグに戻す。効果もアプリ内の規則（修飾キー無しは Move）で選ぶ。窓を出れば、また OS のドラッグとして続く。`Ended` は、OS のドラッグが終わった時に 1 回だけ呼ぶ。Win32 は、渡すデータオブジェクトに、登録した形式 `XylemUI.Drag`（プロセスの番号と、渡した回の番号）を入れ、`DragEnter` でその形式を読んで、自分が今渡しているドラッグかを見分ける。ほかのプロセスの XylemUI のアプリから来た物は、番号が違うので、OS からのドロップとして受ける。Avalonia は、自分のデータオブジェクトなら包みを外して元のデータを返す（12.1.4 の `Windows/Avalonia.Win32/OleDropTarget.cs` 220〜230 行目）。GPUI は、ドラッグ元の窓に戻った時だけ元に戻す（`crates/gpui/src/app.rs` 2914〜2942 行目）
- **窓を前に出さない（オーナーが決定）:** 落とした後、ドロップ先の窓を活性にしない。アプリは `Drop` の中で `WindowHandle.Activate()` を呼べる。Avalonia の落とす処理にも、窓を活性にする呼び出しは無い（`OleDropTarget.cs`・`InProcessDragSource.cs`・`DragDropDevice.cs`）。エクスプローラーの動きは確かめていない
- **落とせない所（オーナーが決定）:** ドロップ先が無い間、カーソルを `NotAllowed` にする。1 つの窓の中のドラッグも、窓が 1 つのアプリも同じで（[記録](https://github.com/YUKIKEDA/XylemUI/pull/2144#issuecomment-8112330864)）、どの窓の外でも同じである（§7「ドロップ先」）
- **使えない窓（オーナーが決定）:** モーダルの窓かファイルのダイアログが開いていて使えない窓は、ドロップ先を持たない。点がその窓の上にある間は、その後ろの別の窓にも落ちず、OS のドラッグにも渡さない。OS から来たドラッグも同じである。`WindowFromPoint` は使えない窓を飛ばす（Microsoft の `WindowFromPoint` の頁: 隠れた窓と使えない窓のハンドルは返さない）ので、下の `WindowAt` は自分で見つける
- **像:** 像（`DragSourceOptions.Preview`）は、ポインタの下の窓の木に、ドラッグの像の根（§7.3「ドラッグの像の根」）として作る。窓を移るたびに、前の窓の像の根を外し、新しい窓の木で `Preview` を呼び直す。像の Scope は `DragSource` を宣言した Scope の子で、木は窓ごとである（Scope の木と `UiTree` は別、§2.13「部品の関数が木を見つける方法」）。論理画素の大きさと、押した点からの差は窓によらず同じで、描く拡大率はその窓のものになる。像は窓の中にだけ出る。像を窓の外にも描く形（別ウィンドウの像）は、行 P10 の別ウィンドウのポップアップと同じ仕組みになるので、P10 で決める
- **端の自動スクロール:** ポインタのある窓の、最後に当たったスクロールの箱だけが動く（§7「端の自動スクロール」）。窓 B に入ったら、窓 A の箱は止まる
- **読み上げ:** 自動では何も知らせない。1 つの窓の中のドラッグと同じである。知らせたい部品は `Announcer` を使う
- **取り消し:** アプリのどの窓も活性でなくなった時に取り消す。1 つの窓が非活性になっただけでは取り消さない。OS は、非活性になる窓に先に知らせるので、窓が 2 つ以上ある時は、その場では決めず、メッセージの後で活性な窓があるかを見る。Esc は、アプリのどの窓に届いてもドラッグが受ける
- **窓を閉じる:** ドラッグ元の窓が閉じたら、取り消す（`Ended(None)`）。ポインタの下の窓が閉じたら、ドロップ先に Leave を配り、次の移動でドロップ先を探し直す（§7「ドロップ先のノードが外れたら」と同じ）
- **入れないもの:** パネルを窓の外へ出して浮いた窓にする操作（窓の外へのドロップで新しい窓を作る）は、行 DK1 で決める
- **比べたもの:** Avalonia のアプリ内のドラッグは、窓が変わるたびに前の窓に Leave、次の窓に Enter を配り、落とせない所では `StandardCursorType.No` を出す（12.1.4 の `InProcessDragSource.cs` 99〜107・200〜204 行目）。Flutter 3.47.8 は、始めた時のビューの中だけで当たり判定をする（`widgets/drag_target.dart` の `hitTestInView`）。GPUI は OS のドラッグに渡し、戻す口を持つ（上の「値を戻す」）

#### 変わる契約（§6.0）

行 MW1 の実装の PR が、行 PL1 で入れた契約（§6.0 のコード）を次のように変えた。どれも internal で、行 PL1 の 7 つの PR の後に入れた。行 PL1 の PR は変えなかった（PL1 は Windows の振る舞いを変えない約束で、2 つ目の `OpenWindow` を投げるまま終えた）。

- `IPlatformApp.OpenWindow(WindowCore core, WindowSpec spec, IPlatformWindow? owner)`: 窓が開いている間の 2 つ目を投げるのをやめる。窓は今どおり隠して作り、`IPlatformWindow.Show` で見せる（Issue #907 で `show` の引数を外した）。`WindowSpec` は題・論理画素の大きさ・位置（null なら一番上の窓は OS の既定、持ち主のある窓は持ち主の中央）・状態と、行 TB1 のタイトルバーと背景（§6.0.2、PR #1012 の問い 1・2 で決定。行 TB1 が先に入るので（問い 24）、その時の `OpenWindow` の 2 つの引数）を持つ internal の値で、`WindowOptions` と `OwnedWindowOptions` から作る。`owner` が null でなければ、持ち主のある窓として作る（Win32 は持ち主の HWND を親に渡す）。行 MW1 の 1 つ目の PR。1 つ目の PR の `WindowSpec` は題・大きさ・タイトルバー・背景だけを持ち、引数の `owner` も無い。位置と状態は、それを使う 2 つ目の PR が、`owner` は 3 つ目の PR が足す（使われない口を先に置かない）
- `IPlatformApp.WindowAt(Vector2 screenPoint)`（物理画素の画面の座標）: その点で一番手前にあるのがアプリの窓ならその核を返し、ほかのアプリの窓か、何も無ければ null。使えない窓も返す。`IAppHost` にも同じ口を置き、`AppCore` はそれを呼ぶ。Win32 は `WindowFromPoint` と `GetAncestor(GA_ROOT)` で引く。`WindowFromPoint` は使えない窓を飛ばすので、アプリに使えない窓がある時だけ、`EnumWindows` で手前から順にたどり、その点を含む使えない自分の窓が、見つけた窓より手前にあれば、それを返す。`WindowFromPoint` の頁が勧める `ChildWindowFromPoint` は、画面に出ていない（DWM が隠した）ほかのアプリの窓も返しうるので使わない。4 つ目の PR
- `IPlatformWindow` に `Activate()`、`Detach()`、`Placement`、`SetState(WindowState)`、`ClientToScreen(Vector2)`・`ScreenToClient(Vector2)`（物理画素）を足す。`RequestClose()` は、今どおり利用者の閉じる操作と同じ要求（`WM_CLOSE`）を出す。座標の 2 つは 4 つ目の PR、ほかは 2 つ目の PR。窓を壊す口は、新しい `Destroy()` でなく今の `Dispose()` のままにした（2 つ目の PR、内部の選択）。窓を壊すこととレンダラと時計を片付けることの間に、ほかの仕事が無いためである。`Detach()` は、窓の核が閉じた時に入力と知らせを止める。OS の窓は、反応の流れの中で閉じた時、流れの後の `Dispose()` まで残る
- `IPlatformWindow` に `SizeLimits` と `SetSizeLimits(WindowSizeLimits)`、`WindowSpec` に `SizeLimits` を足す（上の「窓の大きさの範囲」）。行 MW1 の最後の PR
- `WindowCore` に `CloseRequested()`（ホストが `WM_CLOSE` で呼ぶ）を足し、`AppCore` に窓を登録する入口を足す。2 つ目の PR
- Windows のホストの中: `Win32FrameScheduler` を窓ごとの項目にし、時計は窓のスケジューラの `SetFrameClock` で渡し、`Win32FrameClocks` がループの待つ物を窓ごとに集め、窓ごとの期限の最も早いものをタイムアウトにする。シェーダと状態を `D3D11DeviceResources` に移し、`D3D11Renderer.Create` にそれを渡す（上の「デバイスの共有の物」）。1 つ目の PR
- 変えないもの: `IPlatformSettings`（アプリの段に 1 つのまま）、`IClipboard`（アプリの段に 1 つのまま。持ち主は窓の数によって変わらず、§6.0 が名指す窓である。今はループのメッセージ専用の窓で、行 PL1 の PR 4a（Issue #928）が、クリップボードだけのメッセージ専用の窓に移す。どちらの PR が先に入っても、行 MW1 は持ち主に触れない）、`IAccessibilityBridge`（窓ごと）、`ITextInputPlatform`（窓ごと）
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

- **ヘッドレスの位置:** ヘッドレスには OS の画面が無いので、モニタが 1 つの仮の画面を持つ。`HeadlessOptions.Screen`（物理画素の矩形、既定は (0, 0) から 1920 × 1080）が、仮想画面とそのモニタの矩形で、作業領域もそれと同じにする（作業領域の座標と画面の座標の変換は本物の窓のテストで確かめる）。「位置」は、この仮の画面の物理画素の座標で、描画にも入力の座標にも効かない（ヘッドレスの入力の座標は今どおり窓の論理画素、§12.4）。`Position` が null の一番上の窓は (0, 0) に、持ち主のある窓は持ち主の `Placement` の矩形の中央に置く。全画面は仮の画面の矩形を覆う。持ち主を最小化すると、本物の窓と同じく、持ち主のある窓も隠れてフレームを回さず、活性にならない（本物の窓と同じにする。2026-12-26 に[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8094684816)）。`MoveTo` は、OS の操作の代わりで、`Width`・`Height` が変われば窓の大きさを変えて `Resize` を通す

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
- 2 つ目の窓を開く時間（`D3D11DeviceResources` を借りるので、シェーダを作らない。1 つ目の窓との差を書く）
- 2 つの窓が同時にアニメーションする時の、窓ごとのフレームの間隔と取りこぼし（`frames --windows 2`）。リフレッシュレートの違うモニタがあれば、そこにも 1 つ置く
- 窓 B がアニメーションしている間の、窓 A の入力から表示（`input-latency`、行 R3）
- グリフアトラス（上の「デバイス、アトラス、資源」）

#### 行 MW1 に入れないもの

- ドッキング（パネルを浮いた窓にする、タブにまとめる、窓の外へ出す）: 行 DK1。行 MW1 は、DK1 が使う持ち主のある窓と窓をまたぐドラッグまでを入れる
- 生きた部分木を窓の間で動かすこと: 行 RP1（§2.7「窓をまたぐ移動」）。行 MW1 の実装は、窓ごとに `UiTree` を持っていた（ノードのアリーナも木ごと）。行 RP1 の PR 2 が、これをアプリ全体で 1 つの木に替え、窓をその木の根の 1 つにした（作り方は §2.7「アプリで 1 つの木」）。行 DK1 の浮いた窓も、その根の 1 つになる。行 MW1 は、そのために次を守る: Scope の木は `UiTree` に縛らない（今のとおり、§2.13「部品の関数が木を見つける方法」）、`Element` はどの木のノードかを持つ（同じ）、窓の核と木を 1 対 1 に固定する前提を `AppCore` の外に出さない（窓の一覧は窓の核の一覧で、木の一覧ではない）
- 自前のタイトルバー: 行 TB1（§6.0.2）。ただし、行 TB1 の実装が行 MW1 より先に入った（§6.0.2「実装の PR」、PR #1012 の問い 24 で決定）ので、全画面の間に自前のタイトルバーの窓を OS の既定に戻すこと（§6.0.2「全画面（行 MW1）との関係」）は、全画面を入れた 2 つ目の PR が入れた
- 外部サーフェス: 行 XS1。デバイスがプロセスに 1 つになっても、契約（§5.0.5）は変わらない
- macOS と Linux のホスト: 行 P06（macOS の `QuitMode.Default` の振る舞いを含む）と行 P04・P05
- 別ウィンドウのポップアップと、その節の実機の確かめ: 行 P10
- モーダルの持ち主のある窓: 行 MW1 の実装の 3 つ目（`OwnedWindowOptions.IsModal`。行 B7 の Grill の 1 巡目の 5、Issue #1065）。ダイアログは窓に出さない（同じ問い）
- トレイ、OS の終了の問い合わせ: 行 D6（§6.0.3。OS の終了は D6 の Grill の問い 4 で聞くと決まった、MW1-g）

#### 実装の PR

行 MW1 の実装は次の 5 つに分け、この順に入れる。行 PL1 の 7 つの PR の後で、1 つ目から 3 つ目は今、4 つ目は行 RP1 の 1a（PR #1960）のすぐ後（[2026-12-26 にオーナーが変更](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8096056090)。前は行 G1 の後）、5 つ目は行 G1 の後に始める（オーナーが決定、Issue #1630。行 D6 の OS の終了・トレイ・通知が、2 つ目の PR を待つため。3 つ目を今にしたのは[Issue #1630 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8069139101)）。どの PR も単独で入れられ、公開の機能を半分だけ出さない。

1. **ループの中の窓ごとのフレームと、プロセスに 1 つのデバイス（公開の API は変えない）:** `Win32FrameScheduler` の窓ごとの項目と、ループが待つ物を集めること、窓ごとのタイマーと期限、`Win32PlatformApp` のデバイスと `D3D11DeviceResources` をレンダラが借りること、`AppCore` とアプリの根の Scope（`AppCore.Current` の置き換えと戻し）、`IPlatformApp.OpenWindow` の 2 つ目を投げるのをやめること。テスト: 本物の窓（`XylemUI.Platform.Windows.Tests`、テストから internal の口で窓を 2 つ開く）で、2 つの窓が両方フレームを受けること、片方を閉じてももう片方の時計が動き続けること、2 つのレンダラが 1 つのデバイスを使い、2 つ目が 1 つ目と同じシェーダを使うこと、Present しない窓の 50 ms の期限が、ほかの窓が動いていても期限どおりに回ること。スケジューラの層のテストで、62 の窓が頼んでいても 2 回の待ちのうちに全部が回ること（窓に使える待つ物は 61、行 R1 の 2 つのイベントの後）。層 2 で、`AppCore` のアプリの根と窓の根の親子。測る: 1 つの窓が main と変わらないこと、2 つ目の窓を開く時間、2 つの窓のフレームの間隔、アトラスの測定（決定はオーナー）
2. **一番上の窓の公開の API とヘッドレス:** `XylemApp.OpenWindow`・`Windows`・`Run` の 2 つ目の形・`Quit`・`Provide`・`OnAction`、`WindowHandle`、`WindowOptions` の Core への移動と位置・状態（全画面の入り方と出方、`WindowHandle.Placement` と `PlacementChanged`、`HeadlessWindow.Placement` と `MoveTo`、`HeadlessOptions.Screen`、`WindowHandle.SetState`）、`AppOptions` と `QuitMode`、`WM_CLOSE` から `Closing` への道、`Activate`、`HeadlessApp.Windows`・`OpenWindow`・`ExitCode`・`HeadlessWindow`。テスト: 上の「ヘッドレス」のうち持ち主のある窓とドラッグを除くもの、本物の窓で `WM_CLOSE` の取り消し、2 つの窓の IME の確かめ。サンプル: Todo に「新しい窓」の動作を足す
3. **持ち主のある窓:** `Window` の要素、`OwnedWindowOptions`、Win32 の持ち主の HWND、聞く順と閉じる順、持ち主のある窓のロケールとテーマ、持ち主の中央に出すこと、`OwnedWindowOptions.PlacementChanged`、両方向の `OwnedWindowOptions.State`、`OwnedWindowOptions.IsModal`。テスト: 持ち主を閉じると持ち主のある窓が消えること、部分木のロケールから開いた窓がそのロケールで出ること、取り消しの連鎖、Signal で閉じる時に `Closing` を聞かないこと、本物の窓で持ち主の最小化と z の順
4. **窓をまたぐドラッグ:** ドラッグの状態をアプリの段へ移すこと、`IPlatformApp.WindowAt`、座標の変換、像を窓ごとに作り直すこと、OS へ渡したドラッグの値を戻すこと、落とせない所のカーソル。テスト（ヘッドレス）: 窓 A から窓 B へのドロップ、窓を移る時の Leave と Enter、重なった窓の手前だけに落ちること、使えない窓とその後ろに落ちないこと、どの窓の上でもない時の OS への持ち出しと、戻った時の元の値、像が窓を移ること、B の一覧の端の自動スクロール、カーソル、Esc と非活性、それぞれの窓を閉じた時。本物の窓（CI の窓のテスト）: `WindowAt` が重なりと使えない窓を見分けること、`XylemUI.Drag` を持つデータオブジェクトが元の値で届くこと、OS のドラッグの 2 つの窓の間の動き。測る: 窓 B の上で動くフレームの割り当て 0（窓を移る時の像の作り直しは、窓を移った 1 回だけ割り当てる）
5. **全部の窓で 1 つのグリフアトラス（決定は上の「デバイス、アトラス、資源」）:** アトラスと GPU のテクスチャを 1 つにし、レンダラが借りる。テスト: 2 つの窓が同じ字を 1 度だけラスタライズすること、片方の窓が追い出した字を使う窓が作り直した一覧で正しく描くこと。測る: 1 つ目の PR と同じ場面と、追い出しの後に動かない窓を描き直す費用

この 5 つの後の、行 MW1 の最後の PR が、窓の大きさの範囲（上の「窓の大きさの範囲」）を入れた。

#### 残っていること

- **行 P10 で確かめること:** 別ウィンドウのメニューを Narrator が読むこと、ポップアップの上の `ElementFromPoint`（上の「ポップアップの窓の a11y」）

### 6.0.2 自前のタイトルバー（行 TB1）

窓ごとに OS のタイトルバーを外し、アプリの木がタイトルバーを描けるようにする。木は最小化・最大化・閉じるのボタンと、窓を動かす所を領域の印で示し、Windows のホストは OS の当たり判定の問い（`WM_NCHITTEST`）に、その印で答える。この節は Windows のホストだけを書く。macOS と Linux のホストは行 P06 と行 P04 で入れる（下の「ほかの OS」）。§6.0 の契約（行 PL1）の上に載せる。

形は、Grill の 1 巡目（Issue #995 の本文）と 2 巡目（Issue #995 のコメント「Grill の 2 巡目」）で、推奨の形をオーナーが選んだ。1 巡目はスパイクの前で、窓の様式の違いと Mica は「スパイクで確かめてから確定する」「スパイクで測ってから決める」とした（Issue #995 の本文の 1 巡目の 4 と 6）。2 巡目は、実機のスパイク（`docs/benchmarks/tb1-title-bar.md`、PR #1010）の結果の上で決めた。スパイクは、XylemUI を参照しない GDI の窓で、1 巡目の形をそのまま試した。下でスパイクの記録を引く時は、記録の節の名で書く。2 つの巡の答えから直接は決まらない点は、設計の PR #1012 が推奨を付けて問い 1〜27 にし、2026-11-29 にオーナーがすべて推奨のまま決めた（Issue #995 のコメント「設計の PR（#1012）の問いへの答え」）。下の「決定（PR #1012 の問い N）」は、その問いの番号である。

**決まったこと（Grill の 1 巡目でオーナーが決定、Issue #995）:**

1. **選び方:** 窓ごとに選ぶ。`WindowOptions`（と、行 MW1 の `OwnedWindowOptions`）の値で、既定は OS のタイトルバーである。開いた後は変えない
2. **誰が描くか:** アプリの木が描く。振る舞い（印、ボタン、a11y）は Primitives の部品、Fluent の見た目は Theme.Fluent に置く（§13.1 の「振る舞いのある部品は両方に置く」）
3. **領域の印:** Core に公開の印を 4 つ置く: Drag（窓を動かす所）、Minimize、Maximize、Close。リサイズの辺は印にせず、プラットフォームが当てる。当たったノードから根へ歩き、`Drag` の印より手前に操作できるノードがあれば、その点はクライアント領域にする
4. **窓の様式:** `WS_OVERLAPPEDWINDOW` のまま持ち（Avalonia・Windows Terminal・Flutter のプラグインと同じ。GPUI だけが `WS_CAPTION` を外す）、`WM_NCCALCSIZE` で上の辺だけを消す（この計算は GPUI の形）。スパイクでは、`WS_CAPTION` の有無で、最小化と最大化のアニメーション、Win+Z、スナップレイアウトに違いが見えなかった（オーナーが見た）。ダブルクリックの最大化は、OS のタイトルバーの窓と `WS_CAPTION` のある窓でログに残り、外した窓ではログに無い（スパイクの記録の「3. `WS_CAPTION` の有無と OS の動き」）
5. **OS に任せる操作:** ダブルクリックと Alt+Space は `DefWindowProc` に任せる。Alt+Space は、今の §7「Alt とメニューのキー」が `SC_KEYMENU` を止めるので、そのままでは `DefWindowProc` に届かない。扱いは下の「システムメニュー、ダブルクリック、キー」（PR #1012 の問い 23 で決定）
6. **行の範囲:** 行 TB1 は、Core の印、Windows のホスト（`WM_NCCALCSIZE`、`WM_NCHITTEST`、クライアント領域でない所の入力）、Primitives の `TitleBar`、その Fluent の見た目を出す。行 B5 の「タイトルバー（HeaderBar）」は、この部品を指す（§13.1 の表）

**決まったこと（Grill の 2 巡目でオーナーが決定、Issue #995）:**

1. **当たり判定:** `WM_NCHITTEST` のたびに、メッセージの点で最後の表示リストを試す。スパイクでは、`WM_NCHITTEST` は窓の上でマウスを動かす間に、40 秒の平均 15.0 回/秒、最大の秒で 109 回（1 つのマウスの 1 回の走らせ方。マウスの報告の速さは記録していない）で、10,101 個の当たりの一覧を後ろから試す答えは、実際のメッセージの中で p50 10.6 µs、p99 25.9 µs、最大 72.8 µs、割り当て 0 B だった。答えの数 580 回は、598 回の `WM_NCHITTEST` から、上の帯で答えた 12 回とクライアントの外で `DefWindowProc` に渡した 6 回を引いた数で、p99 はその上位 1%（約 6 回）から出た値である。109 回/秒は観測した最大で、最悪の場合ではない。1,000 Hz のマウスの動きがまとまらずに届くとした上限でも、p50 で 1 秒の 1.06% である（スパイクの記録の「1. 秒あたりの `WM_NCHITTEST`」と「2. 1 回の答えの時間と割り当て」）。1 回の答えの最大が 60 Hz の 1 フレームの 1% 未満（167 µs 未満）、という基準は、数を見た後に置き、オーナーが PR #1010 で確かめた（記録の「設計への意味」）
2. **右クリックのメニュー:** 棒（`HTCAPTION`）の右クリックでは、ホストが自分でシステムメニューを出す（`GetSystemMenu`、`TrackPopupMenu`、`WM_SYSCOMMAND`）。スパイクでは、`WM_NCRBUTTONUP` が届いても `DefWindowProc` はメニューを出さず、窓が自分で `GetSystemMenu` と `TrackPopupMenu` を呼ぶと出た。1 巡目の 5 のうち、右クリックだけをこれで改めた
3. **ボタンの入力:** ボタンの上のマウス・タッチ・ペンは、木のポインタの入力に作り直し、部品のクリックで働かせる。閉じるは `WM_CLOSE` を通り、行 MW1 の閉じる問い（§6.0.1「閉じる順と取り消し」）を通る
4. **Mica:** Mica の窓は、DirectComposition の premultiplied のスワップチェーンで描く。ほかの窓は今の不透明のスワップチェーンのままにする。すべての窓を DirectComposition に移すかは、実装の PR 4（PR #1082）が測った後に、移さないと決めた（下の「すべての窓を DirectComposition にするか」、決定（Issue #995 の問い 6）、2026-12-06）。例外は、WebView を初めて置いた窓だけである（§5.0.6）。22621 より前の Windows では単色にする（§1、§13.2）。スパイクでは、GDI の窓で Mica の素材は出たが、透明度を持たない GDI の文字とボタンはその上で読めなかった（スパイクの記録の「7. Mica（GDI で描いた窓）」）
5. **a11y:** 棒は役 `TitleBar`（`main` にある値。行 AX1 の PR #896 が §4.4.1 で足した）、名前は窓の題。ボタンの名前は行 LC4 の辞書から読み、最大化のボタンは最大化の間「元に戻す」に名前を変える。ボタンは Tab で止まらない
6. **大きさと状態:** 棒の高さは部品のレイアウトで決まる。上のリサイズの帯の厚さは、窓の DPI で読む（GPUI の形）。非活性の色はテーマのトークンで決める。全画面の間は OS の既定の扱いに戻す。右から左では、ボタンを左上に置く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/163#issuecomment-8302271692)、§3.5。行 P03b8 で入れる）
7. **スパイクで流していない項目:** 4（150% の `DWMWA_CAPTION_BUTTON_BOUNDS`）、5（縁と角の見た目）、9（`HTCAPTION` を押したまま止めた時の止まり）、10（タッチとペン）は、実装の PR の確かめに回す（下の「確かめ方」）

**比べたもの:** GPUI（zed v1.25.3、`.repos/zed` は `8dd255c` の v1.25.3）、Avalonia 12.1.4、Flutter 3.47.8。

- GPUI: 窓は `WS_CAPTION` を付けず（`crates/gpui_windows/src/window.rs` 492〜512 行目）、DirectComposition を使う時は `WS_EX_NOREDIRECTIONBITMAP` を足す（513〜515 行目）。`WM_NCCALCSIZE` は、OS のタイトルバーの窓、全画面、`wParam` が 0 の時は何もせず、ほかは `DefWindowProc` に計算させて上の辺だけを元に戻し、最大化の時は上に枠の厚さを足す（`crates/gpui_windows/src/events.rs` 764〜785 行目）。枠の厚さは `GetSystemMetricsForDpi(SM_CXSIZEFRAME)` と `SM_CXPADDEDBORDER` の和である（1771〜1781 行目）。`WM_CREATE` で `SWP_FRAMECHANGED` を送る（853〜860 行目、1783 行目からの `notify_frame_changed`）。`WM_NCHITTEST` は、全画面なら `DefWindowProc` に任せ、印を `HTCAPTION`・`HTCLOSE`・`HTMAXBUTTON`・`HTMINBUTTON` に写し（955〜980 行目）、上から枠の厚さの帯を自分で `HTTOP`・`HTTOPLEFT`・`HTTOPRIGHT` にする（987〜1018 行目）。印は、メッセージの点でなく、最後のマウスの事象の当たり（`mouse_hit_test`）に含まれるかで引く（`crates/gpui/src/window.rs` 2050〜2065 行目）。ボタンの上の `WM_NCLBUTTONDOWN` は `DefWindowProc` に渡さずに覚え（`events.rs` 1079〜1090 行目）、同じボタンの上の `WM_NCLBUTTONUP` で `ShowWindowAsync` か `PostMessageW(WM_CLOSE)` を呼ぶ（1123〜1154 行目）。`WM_NCMOUSEMOVE` を `TME_LEAVE | TME_NONCLIENT` で追う（1023〜1044 行目）。`WM_NCLBUTTONDBLCLK` は押下として扱う（118〜120 行目）。`WM_MOUSEACTIVATE` には常に `MA_ACTIVATE` を返す（96 行目）。Mica は 22621 からで、`DWMWA_SYSTEMBACKDROP_TYPE` を 2 にする（`window.rs` 932〜935 行目、1604〜1626 行目）。DirectComposition のスワップチェーンは、`DXGI_SCALING_STRETCH`、`DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL`、`DXGI_ALPHA_MODE_PREMULTIPLIED`、印なし（`Flags: 0`）で作る（`crates/gpui_windows/src/directx_renderer.rs` 1314〜1321 行目）。窓の的は `CreateTargetForHwnd(hwnd, true)` である（1017 行目）
- Avalonia: `WM_NCHITTEST` で、まず `DwmDefWindowProc` に聞き（`src/Windows/Avalonia.Win32/WindowImpl.CustomCaptionProc.cs` 96 行目）、窓の 3×3 の区画が `HTNOWHERE` か `HTCAPTION` なら、メッセージごとにビジュアルの木を試す（104〜123 行目）。役を `HTCAPTION`・`HTMINBUTTON`・`HTMAXBUTTON`・`HTCLOSE` に写し、入力を通す役（`DecorationsElement`・`User`）は `HTCLIENT` にする（224〜256 行目）。ボタンの上の `WM_NCMOUSEMOVE`・`WM_NCLBUTTONDOWN`・`WM_NCLBUTTONUP` と `WM_NCPOINTER*` を、クライアント領域のポインタの事象に作り直して木に渡し（125〜208 行目。ボタンの上だけ、280〜294 行目）、テーマのボタンの `Click` で動作する。ボタンの名前は英語の固定で、最大化と元に戻すで変わらない（`src/Avalonia.Controls/Chrome/WindowDrawnDecorations.cs` 455〜478 行目）
- Flutter: Windows の embedder の普通の窓は `WS_OVERLAPPEDWINDOW` で、サイズを変えられない時に `WS_THICKFRAME` と `WS_MAXIMIZEBOX` を外すだけである（`engine/src/flutter/shell/platform/windows/host_window_regular.cc` 18〜24 行目）。embedder（`engine/src/flutter/shell/platform/windows`）を `WM_NCHITTEST` で検索すると、当たるのは `host_window.cc` 415 行目だけで、`WM_NCLBUTTONDOWN` の点が `HTCAPTION` かを自分に聞き、500 ms の止まりの対策の `WM_MOUSEMOVE` を積む所である（411〜425 行目）。領域を答える所は無い。parity は GPUI と Avalonia で判断する
- ここと違う所: 当たりは GPUI と違い、メッセージの点で試す（2 巡目の 1）。GPUI は前のマウスの事象の当たりを使うので、`WM_NCHITTEST` が同じ位置の `WM_NCMOUSEMOVE` より先に来る時は、1 つ前の位置で答える。`Drag` の手前の操作できるノードは、GPUI では押下を木に渡して木が使ったかで決まり、Avalonia ではアプリが `User` の役を付けて決める。ここは木の形だけで決める（1 巡目の 3）ので、アプリは役を足さなくてよく、`HTCAPTION` の押下を木に渡す回り道（GPUI の `WM_MOUSEACTIVATE` の対策）も要らない。ボタンの名前を状態で変えるのは、Avalonia と違う（2 巡目の 5）

#### 選び方と型

```csharp
// XylemUI（Core）。行 MW1 の 2 つ目の PR が WindowOptions を Core に移すまで、WindowOptions は XylemUI.Desktop にある
public enum TitleBarKind : byte   // 決定（PR #1012 の問い 1）。窓ごとの値と既定は 1 巡目の 1
{
    System,   // OS のタイトルバー（既定）
    Custom,   // OS のタイトルバーを外し、アプリの木が描く（行 TB1）
}

public enum WindowBackdrop : byte   // 決定（PR #1012 の問い 2）。下の「Mica の描き方」。実装の PR 4 で入れる
{
    Solid,    // テーマの単色（既定）
    Mica,     // Mica。22621 より前の Windows とほかの OS では Solid と同じに描く
}

public sealed record WindowOptions(string Title = "XylemUI", float Width = 800, float Height = 600)
{
    // 今の欄（SupportedLocales・ResolveLocale）と行 MW1 の欄（Position・State）は §6.0.1「API」のとおり
    public TitleBarKind TitleBar { get; init; } = TitleBarKind.System;      // 問い 1 の決定。実装の PR 2
    public WindowBackdrop Backdrop { get; init; } = WindowBackdrop.Solid;   // 問い 2 の決定。実装の PR 4
}
```

- **型（決定（PR #1012 の問い 1））:** 1 巡目の 1 は窓ごとの値と既定だけを決めた。値は `bool` でなく列挙 `TitleBarKind` にする。行 P04 の Linux では、コンポジタが枠を描く形とアプリが描く形がある（GPUI の `WindowDecorations { Server, Client }`、`crates/gpui/src/platform.rs` 783〜789 行目）。OS ごとの値が増えても、`WindowOptions` の型を変えずに済む。GPUI の `TitlebarOptions.appears_transparent` と Avalonia の `ExtendClientAreaToDecorationsHint` は `bool` である
- **変えない:** 開いた後は変えない（1 巡目の 1）。`WindowOptions` は開く時にだけ読まれ、窓の様式と枠の計算は `WM_CREATE` の後の 1 回で決まる。Avalonia は開いた後も変えられる（`ExtendClientAreaToDecorationsHint` は StyledProperty で、`src/Avalonia.Controls/Window.cs` 276 行目が窓に結び付ける）。WinUI も変えられる、という下調べの読みは、この PR では確かめていない。開いた後に変える場面は、§13.3 の Gallery の範囲に無い。開いた後は変えないことは、Issue #995 の 1 巡目の 1 でオーナーが決めた
- **持ち主のある窓:** `OwnedWindowOptions`（§6.0.1）にも同じ 2 つの欄を置く。行 MW1 の 3 つ目の PR が型と一緒に入れた
- **ヘッドレス:** `HeadlessOptions` に `TitleBar`（`TitleBarKind`、実装の PR 2）と `Backdrop`（`WindowBackdrop`、PR 4）を足す。`HeadlessApp` は行 MW1 の前は `WindowOptions` を受けないためである。どちらも、本物の窓の `WindowOptions` の欄と同じ PR で入れる。ヘッドレスの窓は Mica を描かない（下の「ヘッドレス」）

#### 領域の印（Core の公開の API）

```csharp
// XylemUI（Core）
public enum WindowControlArea : byte
{
    Drag = 1,       // 窓を動かす所。Windows は HTCAPTION
    Minimize = 2,   // HTMINBUTTON
    Maximize = 3,   // HTMAXBUTTON。Windows 11 のスナップレイアウトはこれで出る
    Close = 4,      // HTCLOSE
}

public static class ElementExtensions
{
    // ノードに印を付ける。範囲の外の値は ArgumentOutOfRangeException。もう 1 度呼ぶと置き換える
    public static Element WindowControlArea(this Element element, WindowControlArea area);
}
```

- **スレッドの属性:** `.WindowControlArea` には `[UiThreadOnly]` を付けない。`KeepsFocusOnPress` などのノードの印と同じく、スレッドを確かめる道に届かないためで、属性の analyzer のテストが付けたものを拒む（PR #1066 の `d00d02ee`）
- **値:** 0 は印なしの意味で使うので、印の値は 1 から始める。`default(WindowControlArea)` は範囲の外で、メソッドは投げる。名前は GPUI の `WindowControlArea`（`crates/gpui/src/window.rs` 751〜760 行目。`Drag`・`Close`・`Max`・`Min`）に合わせ、値の名前は 1 巡目の 3 のとおり略さない
- **置き場所:** 印はノードの入力の部分（`NodeInput`）の 1 バイトに置く。印のあるノードは当たりを書く。今の `NodeInput.WritesHitRegion` はハンドラ・カーソル・遮り・フォーカスの 4 つで当たりを書くので（`src/XylemUI.Core/Input/NodeInput.cs` 183 行目）、ハンドラの無い `Drag` の箱は、印を足さないと当たりを書かず、後ろのノードが当たる。印を 5 つ目の条件にする
- **メソッドの名前と型の名前:** メソッドと列挙は同じ名前である。`ElementExtensions` の中の式で列挙を名前だけで書くと、メソッドの群れに当たる（CS0119）ので、本体では `XylemUI.WindowControlArea` と書く。`Cursor(this Element, CursorKind)` と違い、型の名前を変えない理由は、GPUI の名前と同じにして、印の語彙を 1 つに保つためである
- **OS のタイトルバーの窓:** 印は付けられるが、ホストは読まない（下の「当たり判定」の手順 1）。棒の部品は、OS のタイトルバーの窓では 3 つのボタンを出さない（§13.1「タイトルバー」、PR #1012 の問い 18 で決定）

#### 当たり判定（WM_NCHITTEST から窓の核へ）

ホストは、自前のタイトルバーの窓の `WM_NCHITTEST` に、次の順で答える。GPUI の順（`events.rs` 955〜1021 行目）に、窓の核の当たりを足した形である。

1. OS のタイトルバーの窓か、全画面の間（行 MW1）なら、`DefWindowProc` に任せる
2. 最大化していなければ、クライアント領域の上から枠の厚さ（窓の DPI の `GetSystemMetricsForDpi(SM_CXSIZEFRAME)` と `SM_CXPADDEDBORDER` の和、2 巡目の 6。GPUI の上の帯の `frame_y` も、990 行目で横の `SM_CXSIZEFRAME` の値を使う。`WM_NCCALCSIZE` の最大化の時に足す値と同じである）の帯を、左端は `HTTOPLEFT`、右端は `HTTOPRIGHT`、ほかは `HTTOP` にする。端の決め方は GPUI 1000〜1016 行目のとおりで、帯は y が 0 以上で厚さ以下の行である。x が 0 以下なら `HTTOPLEFT` で、これはクライアント領域の左の外の、OS の残した枠の列（x が −枠の横の厚さから 0）も含む。x がクライアント領域の幅 − 1 以上なら `HTTOPRIGHT` で、右の枠の列も含む。GPUI は右端を「窓の幅 − 1 − 2 × 枠の横の厚さ」で決める。OS が描いた枠が窓の DPI の厚さである間は、これはクライアント領域の幅 − 1 と同じ列である。XylemUI はクライアント領域の矩形（`GetClientRect`）から読む。帯の厚さだけを別の DPI で読む時（テストで 150% を確かめる時）も、右端が最後の列から動かないためである（決定（実装の PR 2 の問い 1、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7438649808)）、2026-12-05）。枠の上の点も、手順 3 より先にこの帯で答える。GPUI はサイズを変えられる窓（`is_resizable`）だけで帯を答えるが、XylemUI の窓にはまだサイズを変えられない窓が無い（今の様式は常に `WS_THICKFRAME` を含む）。上の辺を消した窓では、`DefWindowProc` は上の 1 px しかリサイズに当てないためである（GPUI 987〜989 行目のコメント）。厚さは `WM_NCHITTEST` のたびに `GetDpiForWindow` で読む
3. 点（`lParam` の画面の座標を `ScreenToClient` で直した物理画素）がクライアント領域の外（左右と下の、OS の残した枠）なら、`DefWindowProc` に任せる
4. 窓の核の `HitTestWindowControl(x, y)` を呼び、`Drag` は `HTCAPTION`、`Minimize` は `HTMINBUTTON`、`Maximize` は `HTMAXBUTTON`、`Close` は `HTCLOSE`、null は `HTCLIENT` を返す

窓の核の `HitTestWindowControl` は、ポインタの当たりと同じ規則で、最後の表示リストを試す（2 巡目の 1）。

- **当たるノード:** 今のポインタの当たり（`WindowInput.HitAt`、`src/XylemUI.Core/Input/WindowInput.cs` 1512〜1526 行目）と同じものを使う。開いたポップアップの一覧を前から試し（`HitPopups`）、無ければ窓の表示リストを後ろから試し（`DisplayList.HitTestAt`、`src/XylemUI.Core/Rendering/DisplayList.Hits.cs` 100〜112 行目）、使えない（disabled）ノードは使えるいちばん近い祖先にする。使えない最大化のボタンの点は、祖先の棒の `Drag` に当たる
- **歩き方（1 巡目の 3）:** 当たったノードから親へ歩く。ノードに印があれば、その印を返す。印が無く、操作できるノードなら null（クライアント領域）を返す。根を過ぎたら null を返す。ポップアップの中の点は、ポップアップの根で歩きが終わるので、印が無ければクライアント領域になる
- **モーダルのポップアップ（決定（PR #1012 の問い 25））:** モーダルのポップアップの根は窓全体のヒット領域を書き（`BlocksPointer`、§7.3「閉じ方」）、手前から試されるので、上の歩きのままでは、モーダルが開いている間は棒の点がすべてポップアップの根に当たり、クライアント領域になる。窓を動かすこと、最小化、最大化、閉じるが、モーダルを閉じるまで効かない。そこで、当たったのがモーダルの根そのもので、しかも点が内容の箱の外（背景）にある時だけ、窓の表示リストを後ろから試し直し、当たったノードからの歩きで印（`Drag`・`Minimize`・`Maximize`・`Close`）が見つかればそれを返し、見つからなければ null を返すことである。理由は、OS のタイトルバーの窓では、窓の中のモーダル（§7.3 の、同じ窓の中に重ねるダイアログ）が開いていても、OS の棒で窓を動かし、最小化し、閉じられるためで、自前のタイトルバーの窓もそれに合わせる。閉じるは `WM_CLOSE` を通るので、行 MW1 からはアプリが `Closing` で取り消せる。この形では、ボタンの上の入力（下の「クライアント領域でない所の入力」）を木に渡す時も、モーダルの背景を越えてボタンに当てる必要があり、§7.3 の「後ろへの押下をすべて遮る」の例外になる。`Drag` だけを通す形（`HTCAPTION` は木に入力を渡さないので、§7.3 の規則を変えない）と、今の歩きのまま遮る形は採らない（`docs/design-decisions.md`「タイトルバー（行 TB1）」）。Avalonia の `ShowDialog` は持ち主の窓を OS の側で使えなくする（§7.3）が、それは別の窓のダイアログの場合で、窓の中のモーダルの時の Avalonia・GPUI の棒の振る舞いは確かめていない。WinUI の `ContentDialog` は、背景（smoke layer）を出している間、自前のタイトルバーのドラッグを止め、キャプションのボタンは残す（microsoft-ui-xaml `061fb6b0` の `dxaml/xcp/dxaml/lib/ContentDialog_Partial.cpp` 1052・1127・1438 行目）。これを確かめた上で、OS のタイトルバーの窓と同じく背景の上でもドラッグを効かせる形を保つ（決定（PR #1107 の問い 11、PR #1012 の問い 25 の問い直し、2026-12-06、[コメント](https://github.com/YUKIKEDA/XylemUI/pull/1107#issuecomment-7459174910)））
  - 支援技術（Issue #1747 でオーナーが決定）: モーダルの間、窓の中身は支援技術に見せないが、最小化・最大化・閉じるのボタンは見せて、押せる（§4.4.1「モーダルの後ろ」）
  - ダイアログの面（決定（PR #1066 のレビューの O3）、2026-12-05、[コメント](https://github.com/YUKIKEDA/XylemUI/pull/1066#issuecomment-7437506880)）: 内容の箱の中の点は、面が自分の当たりを持たなくても押下を止め、null を返す。窓を埋めるモーダル（`PopupPlacement.Fill`）では、内容を入れる箱が押下を受けない（§7.3「ヒットテスト」）ので、ハンドラも `BlocksPointer` も無い面の上の点は根に当たり、背景と区別できない。根に当たったことだけで背景とみなすと、見えている面の押下が棒の下でドラッグ・最小化・閉じるになる。内容の箱は、レイアウトの矩形（内容を入れる箱の根の中の位置と、内容のその中の位置）を物理画素に直して比べる。OS のタイトルバーの窓では、ダイアログの面は OS の棒に重ならないので、面の上の押下が窓を動かすことは起きない。面の矩形を使わず、根に当たれば通す形は採らない（`docs/design-decisions.md`「タイトルバー（行 TB1）」）
  - 行 B7 の `Dialog`（決定（PR #1107 の問い 5、[PR #1107 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1107#issuecomment-7459069406)））: 背景がポップアップの最初の子で窓全体を覆うので、内容の箱として面（`PopupBlock.Surface`、§13.1「ダイアログとフライアウトの組」の「実装の 1 つ目で決めた細部」）を使う
- **操作できるノード（決定（PR #1012 の問い 3））:** ポインタのハンドラのうち押下の種類（`PointerEventKind.Down`・`Up`・`Click`）を持つノードと、フォーカスを取るノード（`NodeInput.Focusable`）にする。ホバーだけのハンドラ（`Enter`・`Leave`・`Move`）、ホイールとタッチパッドのパン、カーソル、遮り（`BlocksPointer`）は、操作に数えない。題の文字にカーソルやホバーの見た目を付けても、窓を動かせるようにするためである。ハンドラの配列を前から見るだけで、割り当ては無い。Avalonia は入力を通す役をアプリが付け、GPUI は押下を木が使ったかで決めるので、どちらにもこの判定は無い
  - Tooltip（決定（PR #1012 の問い 4））: 今の `Tooltip` は、アンカーに押下（`Down`）のハンドラを付ける（§13.1 の行 B1 の「Tooltip の仕組み」）。上の判定のままでは、Tooltip を付けた題の文字の上が、クライアント領域になる。Tooltip が付けるハンドラに、Core の内部の印（「操作に数えない」）を付ける。印は、Tooltip がアンカーに付ける 6 つのハンドラ（入る・出る・動く・押下・離し・ホイール）のすべてに付ける（決定（PR #1066 の問い 2）、2026-12-05）。操作に数えるのは押下・離し・クリックだけなので、今効くのは押下と離しの 2 つだが、Tooltip はどのハンドラでもアンカーの操作を自分のものにしないので、印を揃える。数える種類が後で増えても、Tooltip の答えは変わらない。WinUI の `ToolTipService` と Avalonia の `ToolTip` も、アンカーのイベントを見るだけである。Primitives は Core の internal を見られる（`src/XylemUI.Core/XylemUI.Core.csproj` の `InternalsVisibleTo`）。なお、`Drag` の上の点は `HTCAPTION` なので、マウスはそこで木に届かず、Tooltip は出ない（下の「クライアント領域でない所の入力」）。Avalonia と同じである
- **どの表示リストか（決定（PR #1012 の問い 5））:** 窓の表示リストは 1 つを作り直して使う（`WindowFrames` の `_building` は `_list` を指す、`src/XylemUI.Core/Rendering/WindowFrames.cs` 93 行目）。フレームの表示リストを作る途中に `WM_NCHITTEST` が来た時（UI スレッドが送られたメッセージを処理する呼び出しに入った時）は、一覧が半分なので試さず、null（クライアント領域）を返す。スパイクでは、ほかのスレッドから送られた `WM_NCHITTEST` は 0 回だった。実装の PR で、作る途中に来た回を数える。数は internal の `WindowInput.WindowControlHitsWhileBuilding` に置き、PR 2 の測定で読む（決定（PR #1066 の問い 6）、2026-12-05）。同期の描画（§2.11.1）とモーダルループの間は、フレームの外であれば、最後に作った一覧を試す
- **費用:** フレームの道の外で、マウスが動くたびに 1 回である。割り当ては 0 でなければならない（`.cursor/rules/perf.mdc`）。木を変えず、Effect を走らせない。測り方は下の「測ること」

#### 枠（WM_NCCALCSIZE）と窓の様式

- **様式（1 巡目の 4）:** `WS_OVERLAPPEDWINDOW`（`src/XylemUI.Platform.Windows/Win32Window.cs` 30 行目）のまま持つ。GPUI は `WS_CAPTION` を外すが、スパイクで違いが見えなかった
- **`WM_NCCALCSIZE`:** OS のタイトルバーの窓、全画面の間、`wParam` が 0 の時は `DefWindowProc` に任せる。ほかは、提案の矩形の上の辺を取っておき、`DefWindowProc` に計算させてから上の辺を戻す。最大化の時は、上に枠の厚さ（上の手順 2 と同じ値）を足す（GPUI 764〜785 行目）。スパイクでは、この形で最大化した窓のクライアント領域は、125% と 100% のモニタで作業領域とちょうど重なり、上は切れなかった（スパイクの記録の「6. 最大化と、自動で隠れるタスクバー」）。自動で隠れるタスクバーは、ログで確かめられていない（記録の `taskbar_state` はすべて 0）。実装の PR 2 で、自動で隠す設定にして確かめ、隠れたタスクバーが出なければ、Windows Terminal の 2 px の対策を足すかをオーナーに問う
- **作った後:** `WM_CREATE` で `SWP_FRAMECHANGED` を付けた `SetWindowPos` を呼び、枠を計算し直させる（GPUI 853〜860 行目）
- **クライアント領域の大きさ:** 今の `ResizeClient` は `AdjustWindowRectExForDpi` で標準の枠を足す（`Win32Window.cs` 411〜425 行目）。自前のタイトルバーの窓では、結果の上の辺を 0 にした矩形（左右と下の枠だけを足した窓）にする。`WM_NCCALCSIZE` と同じ枠である
- **DPI:** `WM_DPICHANGED` は今どおり OS の提案の矩形に従う。枠の厚さは、上の手順 2 のとおり、使うたびに窓の DPI で読む
- **最小の幅（決定（狭い幅の問い 2）、2026-12-06、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7456482977)）:** 自前のタイトルバーの窓では、ホストが `WM_GETMINMAXINFO` で、窓を縮められる最小の幅（`ptMinTrackSize.x`）を、クライアント領域が最小化・最大化・閉じるの 3 つのボタンの幅（46 × 3 = 138 論理画素、§13.2「タイトルバーの見た目」の「大きさ」）を窓の DPI で持てる幅に上げる。138 に窓の DPI の倍率を掛けて切り上げ、`AdjustWindowRectExForDpi` で同じ DPI の左右の枠を足した幅である。OS の値の方が広ければ、OS の値のままにする。この機械の OS の最小の窓の幅（`SM_CXMINTRACK`）は 100% で 136 で、上の辺を消した窓のクライアント領域は左右の枠（8 と 8）を引いて 120 になり、どの棒でも閉じるのボタンが欠けた（PR #1082 の実機の確かめ）。WinUI の `TitleBar` はボタンが OS の描くもので、右端に常に場所を取る（microsoft-ui-xaml の `controls/dev/TitleBar/TitleBar.cpp` 466〜476 行目の `RightInset`）。GPUI は窓の最小の大きさを `WM_GETMINMAXINFO` の `ptMinTrackSize` に書き（zed の `crates/gpui_windows/src/events.rs` 218〜221 行目）、Zed は 360 × 240 にする。最初の `WM_GETMINMAXINFO` は `WM_NCCREATE` より前に来て、窓の物がまだ答えないが、窓は作った後に `ResizeClient` で大きさを決める。DPI は問い合わせの時の窓の DPI（`GetDpiForWindow`）を読むので、DPI の違う画面へ移る途中で `WM_DPICHANGED` より前に来る問い合わせは、前の DPI の幅で答え、次の問い合わせから新しい DPI になる。GPUI も、`WM_DPICHANGED` で書き換える倍率で答えるので同じである（PR #1121 のレビュー）。答えは `DefWindowProc` を呼ばずに返す。`lParam` の `MINMAXINFO` は、最大化の位置と大きさ、最小と最大の追跡の大きさの既定の値を持って届く（Microsoft の `WM_GETMINMAXINFO` の文書）ので、`ptMinTrackSize.x` だけを書き換え、ほかは OS の値のままにする（GPUI も同じく `DefWindowProc` を呼ばず、0 を返す）。テストが見るのは `ptMinTrackSize.x` だけで、最大化の大きさと位置は実機で確かめる（下の「実機」）。OS のタイトルバーの窓は OS の値のままである。アプリが決める窓の最小の大きさ（`WindowSizeLimits`）は行 MW1 で入れた。この 3 つのボタンの幅より小さい最小の幅は、この幅になる（§6.0.1「窓の大きさの範囲」）

#### クライアント領域でない所の入力

ボタン（`HTMINBUTTON`・`HTMAXBUTTON`・`HTCLOSE`）の上の入力は、OS からはクライアント領域でない所のメッセージで来る。ホストはそれを木のポインタの入力（`PointerInput`）に作り直す（2 巡目の 3）。座標は、`lParam` の画面の座標を `ScreenToClient` で直したクライアント領域の物理画素で、今の `Decode` と同じ形の入力にする（`src/XylemUI.Platform.Windows/Win32Window.Pointer.cs` 412〜449 行目）。

- **マウスの移動:** 当たりがボタンの `WM_NCMOUSEMOVE` は、`TME_LEAVE | TME_NONCLIENT` で離れたことを追い（GPUI 1024 行目、Avalonia 140〜151 行目）、移動として木に渡す。`DefWindowProc` にも渡す（返す値で止めない）。スナップレイアウトの飛び出しの合図を OS から取らないためである（決定（PR #1012 の問い 6）。スパイクの `--eat-ncmousemove` の比べは記録が無いので、実装の PR で、渡さない時に飛び出しが出るかを確かめる）。当たりが `HTCAPTION` などボタンでない `WM_NCMOUSEMOVE` は、ボタンを追っていた時だけ、木に離れた（`Leave`）を渡す（Avalonia 167〜178 行目）
- **離れた:** `WM_NCMOUSELEAVE` は、クライアント領域の離れたの追い（今の `_trackingLeave`）が働いていない時だけ、木に `Leave` を渡す。ボタンからクライアント領域へ動くと、`WM_NCMOUSELEAVE` がクライアント領域の移動の後に来ることがあり、そのまま渡すと木のホバーが消えるためである（決定（PR #1012 の問い 7）。GPUI は `WM_MOUSELEAVE` と同じに扱う、`events.rs` 113 行目）
- **押下:** 当たりがボタンの `WM_NCLBUTTONDOWN`・`WM_NCLBUTTONDBLCLK`（GPUI 118〜120 行目と同じく押下として扱う）・`WM_NCRBUTTONDOWN`・`WM_NCMBUTTONDOWN` は、押下として木に渡し、0 を返して `DefWindowProc` に渡さない。渡すと、`DefWindowProc` が OS の古いボタンの動き（押している間のループ）をする（GPUI 1079〜1090 行目のコメント）。押下で木はマウスをキャプチャするので（§7「キャプチャ」、`IPointerPlatform.Capture`）、離す時はクライアント領域の `WM_LBUTTONUP` で届く。キャプチャが無いまま `WM_NCLBUTTONUP` などが来た時も、離したとして渡す
- **タッチとペン:** 当たりがボタンの `WM_NCPOINTERDOWN`・`WM_NCPOINTERUPDATE`・`WM_NCPOINTERUP` は、今の `WM_POINTER*` の道（`HandleTouchOrPen`、`Win32Window.Pointer.cs` 454 行目から）と同じ入力にする（Avalonia 191〜208 行目）。`HTCAPTION` のタッチとペンは `DefWindowProc` に任せ、OS が窓を動かす。スパイクの項目 10 は流していないので、実装の PR で確かめる
  - `DefWindowProc` に渡すか（決定（PR #1012 の問い 26））: ボタンの上の `WM_NCPOINTER*` は、木に渡した後に 0 を返し、`DefWindowProc` に渡さない。渡すと、`DefWindowProc` が同じ接触からマウスのメッセージ（`WM_NCLBUTTONDOWN` など）を作って送り、同じ入力が木に 2 度届くか、上の「押下」で止めた OS の古いボタンの動きに入るためである。それでも作られたマウスのメッセージが届いた時のために、ボタンの上の `WM_NCMOUSEMOVE`・`WM_NCLBUTTON*` も、クライアント領域の道と同じく `GetMessageExtraInfo` の印でタッチとペンから作られたものを捨てる（`Win32Window.Pointer.cs` 41 行目の `TouchOrPenSignature`、123〜125 行目の `Decode` の `extraInfo`）。`HTCAPTION` の上の `WM_NCPOINTER*` は、上のとおり `DefWindowProc` に渡す。スパイクは `WM_NCPOINTER*` を流していない（記録の「流していない項目」の 10）ので、実装の PR 2 で、渡さない時にタッチでボタンが 1 回だけ押されること、渡した時に何が届くかを確かめる
- **`Drag` の上:** `HTCAPTION` の上のマウスは木に渡さない。木から見ると、ポインタは窓を離れている（クライアント領域の `WM_MOUSELEAVE`）。押下はすぐ `DefWindowProc` が受け、移動、ダブルクリックの最大化、Aero Snap になる（1 巡目の 5）
- **カーソル:** `WM_SETCURSOR` は今どおり `HTCLIENT` の時だけ木のカーソルにし（`Win32Window.Pointer.cs` 396〜406 行目）、ボタンと帯と棒は `DefWindowProc` のカーソルになる
- **活性化:** GPUI は `WM_MOUSEACTIVATE` に常に `MA_ACTIVATE` を返す（96 行目）。`HTCAPTION` の押下を木が使うと窓が活性にならないことへの対策で、ここでは `HTCAPTION` の押下を木に渡さないので足さない。ただし、GPUI の注釈（`events.rs` 90〜95 行目）は、活性化が `DefWindowProc` の `WM_NCLBUTTONDOWN` の処理で起きると言う。ここでは最小化・最大化・閉じるのボタンの `WM_NCLBUTTONDOWN` を `DefWindowProc` に渡さない（上の「押下」）ので、この理由づけが覆うのは `HTCAPTION` だけである。実装の PR で、非活性の窓の棒を押した時と、非活性の窓の最小化・最大化・閉じるのボタンを押した時に、活性になるか、ボタンが 1 回のクリックで働くかを確かめる（スパイクの項目 9）。ボタンで活性にならず、OS のタイトルバーの窓と振る舞いが違えば、GPUI の `MA_ACTIVATE` を足すかをオーナーに問う（条件つきの決定（PR #1012 の問い 22）: 今は足さず、この条件の時に問う）

#### システムメニュー、ダブルクリック、キー

- **右クリック（2 巡目の 2）:** 当たりが `HTCAPTION` の `WM_NCRBUTTONUP` で、ホストが `GetSystemMenu(hwnd, FALSE)` のメニューを `TrackPopupMenu` で点の位置に出す。`TPM_RETURNCMD` で選んだコマンドを受け、0 でなければ `WM_SYSCOMMAND` を窓に積む（`PostMessageW`）。出す前に、今の状態に合わせて項目を使える・使えないにする（決定（PR #1012 の問い 8））: 最大化の間は「元のサイズに戻す」（`SC_RESTORE`）を使え、「最大化」（`SC_MAXIMIZE`）・「移動」（`SC_MOVE`）・「サイズ変更」（`SC_SIZE`）を使えなくし、通常の間はその逆にする。`DefWindowProc` が自分でメニューを出す時に行うことの代わりである。メニューの間は OS のモーダルループで、§2.11.1 のシステムメニューの対策がそのまま効く。スパイクは項目を選んだ時の動きを確かめていないので、実装の PR で 6 つの項目を確かめる
  - 出す前後（決定（PR #1012 の問い 8））: 出す前に `SetForegroundWindow(hwnd)` を呼び、`TrackPopupMenu` が戻った後に `PostMessageW(hwnd, WM_NULL, 0, 0)` を積む。Microsoft Learn の `TrackPopupMenu` の頁の Remarks が、前面でない窓のメニューの外を押しても閉じないことと、2 度目に出したメニューがすぐ消えることへの対策として書く形である（その記述は通知領域のアイコンのメニューについてで、この PR では頁を開いていない。非活性の窓の棒を右クリックした時に要るかを、実装の PR 2 で確かめる）。「閉じる」（`SC_CLOSE`）を `SetMenuDefaultItem` で既定の項目（太字）にする。OS が自分で出すメニューと同じ見た目にするためで、OS のメニューで太字であることは実装の PR 2 の実機で並べて確かめる
  - 右から左: 右から左の窓で `TPM_RIGHTALIGN` と `TPM_LAYOUTRTL` は、ボタンの並びと一緒に行 P03b8 で付ける（2 巡目の 6、[決定](https://github.com/YUKIKEDA/XylemUI/issues/163#issuecomment-8302271692)、§3.5）。それまでは付けない
- **ダブルクリック（1 巡目の 5）:** `HTCAPTION` の `WM_NCLBUTTONDBLCLK` は `DefWindowProc` に任せる。最大化と元に戻すを OS が行う。スパイクで、OS のタイトルバーの窓と同じに動いた
- **Alt+Space（1 巡目の 5 と 2 巡目の 2 で、`DefWindowProc` に任せると決まった）:** 今の窓は、§7「Alt とメニューのキー」のとおり、`WM_SYSCOMMAND` の `SC_KEYMENU` に 0 を返して `DefWindowProc` に渡さない（`src/XylemUI.Platform.Windows/Win32Window.Keyboard.cs` の `WmSysCommand`、360〜367 行目）。そのため、このままでは Alt+Space は何も開かず、決まった形にならない
  - 決定（PR #1012 の問い 23）: 自前のタイトルバーの窓では、`lParam` が空白（`' '`、0x20）の `SC_KEYMENU` だけを `DefWindowProc` に渡す。ほかの `SC_KEYMENU`（Alt を押して離した時、F10、Alt と文字）は、今どおり 0 を返す。Alt+Space のキーの押下は、その前に木のキーの入力を通るので、Space で働くフォーカスのある部品（ボタン）が Alt の有無を見ずに押下を処理済みにすると、`SC_KEYMENU` は作られない。PR 2 のテストに、フォーカスのあるボタンの上で Alt+Space がシステム メニューを開くことを足す
  - 決定（PR #1012 の問い 23）: OS のタイトルバーの窓でも、同じく空白の `SC_KEYMENU` を通す。§7 の文と `WmSysCommand` のテストは、行 TB1 の PR 2 で直す。OS のタイトルバーの窓で、OS の標準の Alt+Space が働かない理由が無いためである。§7 の「Alt とメニューのキー」の止め方は、メニューバーの無い窓で Alt を離した時と F10 に当たり、空白は当たらない
  - 理由: §7 が止める理由は「XylemUI のウィンドウにはメニューが無い」ことである。Alt を離した時、F10、Alt と文字は、窓に無いメニューバーを選ぶ操作で、止めても失うものが無い。Alt+Space が開くのはシステムメニューで、自前のタイトルバーの窓にも在る（右クリックで出すのと同じ `GetSystemMenu` のメニュー）。空白の時だけを通しても、§7 の理由は崩れない。`SC_KEYMENU` の `lParam` が押した文字であることは、§7 が引く文書のとおりである。ホストが右クリックと同じ形で自分で出す形より `DefWindowProc` を先に選ぶのは、1 巡目の 5 の決定のとおりで、キーで開いた時のメニューの位置と、矢印・Enter・Esc・項目の下線の文字の操作を OS が持つためである
  - スパイク: A の窓（`SC_KEYMENU` を止めない GDI の窓）では、`SC_KEYMENU` の後に `WM_ENTERMENULOOP` が 1 回来た（記録の「3. `WS_CAPTION` の有無と OS の動き」の表）。押したキーを記録していないので、それが Alt+Space だったとは言えない（記録の「設計への意味」）。実装の PR 2 で、自前のタイトルバーの窓で Alt+Space がメニューを出し、項目が働くことを確かめる。`DefWindowProc` が出さなければ、ホストが右クリックと同じ形で、窓の左上に出す
- **キーボードだけの道:** 自前のボタンは Tab で止まらず（下の「a11y」）、支援技術の Invoke には支援技術が要る。キーボードで窓を操作する道は、上の Alt+Space のシステムメニューと、OS のショートカットである: Win+↑（最大化）、Win+↓（元に戻す、最小化）、Alt+F4（閉じる、下の「Alt+F4」）。Win+↑ と Win+↓ は OS が窓に対して行い、ホストは何も足さない。実装の PR 2 の実機で、3 つが OS のタイトルバーの窓と同じに働くことを確かめる
- **Alt+F4:** 今どおり `DefWindowProc` が `WM_CLOSE` を送る
- **Alt+F4 と Alt+Space の例外:** フォーカスしたノードが「キーを生で受けるモード」（§7、行 K3）の間は、2 つともそのノードに渡し、OS には渡さない。窓は閉じず、システムメニューも開かない（[行 K3 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7977866013)）

#### 窓の操作と状態（WindowControls）

ボタンは部品のクリックで働く（2 巡目の 3）。そのため、部品とアプリのボタンが、自分の窓を最小化・最大化・閉じる公開の口を Core に足す。口の形（`WindowControls`）は PR #1012 の問い 9 で決まった。窓の活性（2 巡目の 6 の非活性の色）と最大化の状態（2 巡目の 5 の名前の切り替え）も、ここで読む。

```csharp
// XylemUI（Core）。窓の根で置く窓の口。WindowSurface（§13.2「根の箱」）と同じ置き方。決定（PR #1012 の問い 9）
public sealed class WindowControls
{
    public static Context<WindowControls> Current { get; }   // 窓が根で置く。既定値なし（窓の外の Use は投げる）
    public string Title { get; }                    // 窓の題。棒の a11y の名前
    public TitleBarKind TitleBar { get; }           // 窓を開いた時の値
    public IReadOnlySignal<bool> IsActive { get; }  // 窓が活性か
    public IReadOnlySignal<bool> IsMaximized { get; }
    public IReadOnlySignal<bool> CanMaximize { get; }   // 利用者が最大化できるか（行 MW1、§6.0.1「窓の大きさの範囲」）
    [UiThreadOnly] public void Minimize();
    [UiThreadOnly] public void ToggleMaximize();    // 最大化していれば元に戻し、していなければ最大化する（CanMaximize が false なら最大化しない）
    [UiThreadOnly] public void Close();             // 閉じるボタンと同じ要求（IPlatformWindow.RequestClose、WM_CLOSE）
}
```

- **置き方:** 窓の核が `Mount` で、`WindowSurface.Current` と同じ所に置く。持ち主のある窓（行 MW1）の根でも置き直す（窓ごとの物なので、§6.0.1「窓そのものの鍵は受け継がない」と同じ）
- **操作（決定（PR #1012 の問い 10））:** 3 つとも、窓にメッセージを積んで、すぐ戻る。`Minimize` は `WM_SYSCOMMAND` の `SC_MINIMIZE`、`ToggleMaximize` は窓が自分に積む要求（`WM_APP + 2`、下の「最大化か元に戻すか」）、`Close` は今の `RequestClose`（`WM_CLOSE` を `PostMessageW` で積む、`Win32Window.cs` 250〜257 行目）である。クリックのハンドラは木の入力の配りの中で走るので、`ShowWindow` をその場で呼ぶと、`WM_SIZE` の同期の描画（§2.11.1）が配りの中で走る。GPUI も `ShowWindowAsync` で積む（`events.rs` 1129〜1137 行目）。`WM_SYSCOMMAND` にするのは、システムメニューの項目と同じ道を通り、OS のアニメーションと Aero Snap の扱いを OS に任せるためである。行 MW1 の `WindowHandle.SetState` は `ShowWindow` を使うが（§6.0.1「開いた後に状態を変える」）、それは呼んだ時の状態を返す口で、ここはボタンの代わりである。どちらも UI スレッドだけから呼べ、閉じた後は何もしない。積めなかった時（スレッドのメッセージの列が満ちた時）は `Win32Exception` を投げ、要求を黙って捨てない（PR #1066 のレビューの O8）
  - 最大化か元に戻すか（決定（PR #1066 のレビューの O4）、2026-12-05、[コメント](https://github.com/YUKIKEDA/XylemUI/pull/1066#issuecomment-7437506880)）: 呼んだ時でなく、ループが要求を処理する時に窓の状態を読んで決める。処理する時は窓のプロシージャの中で、入力の配りの外なので、`WM_SYSCOMMAND` の `SC_MAXIMIZE` か `SC_RESTORE` を `SendMessageW` で送る。呼んだ時に決めると、ループが走る前に 2 回呼んだ時に 2 回とも `SC_MAXIMIZE` を積み、2 回目は何もしない。ボタンを 2 回押した時と同じく、最大化してから元に戻す。最小化している窓は `IsZoomed` で読めないので、配置（`GetWindowPlacement` の `WPF_RESTORETOMAXIMIZED`）から最小化の前の状態を読み、その逆の状態にする（最大化から最小化した窓は普通の大きさに、普通から最小化した窓は最大化に戻す）。`WindowControls.IsMaximized` は最小化で変わらないので、その値を反転させることと同じである。呼んだ時に決めて `SC_*` を積む形は採らない（`docs/design-decisions.md`「タイトルバー（行 TB1）」）。要求は、窓の大きさや位置を変える OS のモーダルなループ（棒を押して動かす間、縁を引く間）の中でも、そのループがメッセージを配る時に処理される。そこで送る `SC_MAXIMIZE` か `SC_RESTORE` は、ループの中で窓の状態を変え、`WM_SIZE` が来る。その同期の描画がフレームの中で来ても、`SynchronousRenderGuard` が入れ子の描画を落とし、待たせた大きさを外側の描画の後に描く（§2.11.1）ので、木はフレームの中で変わらない（PR #1066 の再レビューの N4）
- **閉じる（2 巡目の 3）:** `WM_CLOSE` を通るので、行 MW1 の前は今どおり窓を壊し、行 MW1 からは `Closing`（理由 `User`）を通る（§6.0.1「OS の閉じる要求」）
- **状態の値:** `IsActive` は、ホストが活性化の知らせで呼ぶ `WindowCore.SetActive`（今の `Window.ActivationChanged = input.SetActive`、`src/XylemUI.Platform.Windows/Win32PlatformWindow.cs` 146 行目、を置き換える）が書く。`IsMaximized` は、ホストが `WM_SIZE` の `SIZE_MAXIMIZED` と `SIZE_RESTORED` で、同期の描画の前に呼ぶ `WindowCore.SetMaximized` が書く。最大化した `WM_SIZE` のフレームが、新しい名前と字形で描かれるためである。初めの値は `Connect` で `IPlatformWindow.IsActive`・`IsMaximized` から読む。値が変わった時だけ Signal を書く。同期の描画の最中に来た `WM_SIZE` の最大化と `WM_ACTIVATE` の知らせは、核がフレームの中にいるので、どちらも `SynchronousRenderGuard.RunOrDefer` で描画の終わりまで待たせてから渡す（PR #1066 の問い 5 の決定を、レビューの B2 の訂正の後に決め直した。決定、2026-12-05、[コメント](https://github.com/YUKIKEDA/XylemUI/pull/1066#issuecomment-7437506880)）。問い 5 は「活性の知らせは既に待たせている」という前提で決めたが、その前提は誤りで、`WM_ACTIVATE` は知らせをその場で呼んでいた。この PR で活性の知らせが `WindowControls.IsActive` の Signal を書き、ポップアップも閉じるようになったので、`WM_SIZE` と同じ危険（フレームの中で木が変わる）がある。活性の知らせは出来事なので、値ごとに 1 つずつ持つ delegate で積み、順と値を保つ（割り当てない）。値を後で読む 1 つの delegate にすると、非活性と活性が続けて待った時に 2 つとも活性で届き、非活性で閉じるはずのポップアップが閉じない。最大化は状態なので、待つ知らせは 1 つで、渡す時に最後の値を読む。その知らせは、待たせた大きさの描画（§2.11.1）より先に積まれるので、描画は最後の大きさの値で描く。活性の知らせを待たせる間は、OS の活性とフォーカス（`DefWindowProc` が `WM_ACTIVATE` で `SetFocus` する）が、核の `IsActive` より先に進む。この間に核へ届くキーの入力は無い。キーのメッセージは積まれるメッセージで、同期の描画（窓のプロシージャの中）が終わり、待たせた知らせを渡した後にループが配るためである（PR #1066 の再レビューの N3）
- **全画面と最小化:** 全画面の間（行 MW1）は `IsMaximized` を変えない。最小化は棒が見えないので値にしない

#### Mica の描き方

2 巡目の 4 のとおり、Mica の窓だけを DirectComposition で描き、ほかの窓は今の `CreateSwapChainForHwnd`（`DXGI_SWAP_EFFECT_FLIP_DISCARD`、`DXGI_ALPHA_MODE_UNSPECIFIED`、`src/XylemUI.Rendering.D3D11/D3D11Renderer.cs` 1133〜1139 行目）のままにする。§5.2 の S7 のスワップチェーンに、もう 1 つの作り方を足す形である。

- **選び方（決定（PR #1012 の問い 2））:** 窓を開く時の `WindowOptions.Backdrop`（上の「選び方と型」）。この欄と `WindowBackdrop`、`HeadlessOptions.Backdrop`、`IPlatformWindow.UsesMica` と `WindowSurface.UsesMica` は、Mica を描く実装の PR 4 で一緒に入れる。前の PR で `Mica` を選べて、何も変わらない間を作らないためである（`.cursor/rules/scope.mdc`）。スワップチェーンの種類と窓の拡張様式を作る時に決めるので、開いた後は変えない。Mica は自前のタイトルバーと別に選べる（OS のタイトルバーの窓でも、Mica は OS のタイトルバーの後ろに広がる）
- **使う時:** `Backdrop` が `Mica` で、OS のビルドが 22621 以上の時だけである。それより前は、その窓も今の不透明のスワップチェーンで、テーマの単色で塗る（§1、§11.2 の表）。§1「Windows 10 で起動した時」の GPUI と同じく、起動を止めず、この機能の所でビルドを比べる
- **窓:** 拡張様式に `WS_EX_NOREDIRECTIONBITMAP` を付けて作る（GPUI 513〜515 行目）。作った後に `DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_MAINWINDOW)`（値 2。GPUI 932〜935 行目）を設定する。`DwmExtendFrameIntoClientArea` は、まず呼ばない形で作る（GPUI は呼ばない）。スパイクの GDI の窓は、余白 -1 で呼んで Mica を出した（記録の「7. Mica（GDI で描いた窓）」）。リダイレクトのビットマップを持たない DirectComposition の窓でも、呼ばずにクライアント領域に Mica が透けるかは、実装の PR 4 で確かめる。透けなければ、余白 -1 で呼ぶ。これは Mica の素材をクライアント領域に透かすためだけの呼び方で、§8.8 が採らない形（DWM の枠を広げてタイトルバーとボタンを DWM に描かせる形）とは別である
- **スワップチェーン:** `CreateTargetForHwnd(hwnd, TRUE)` の的（GPUI 1017 行目）と visual を作り、`CreateSwapChainForComposition` のスワップチェーンを visual の中身にして `Commit` する。装置は、行 NV1 から、`DCompositionCreateDevice3` に null を渡して作る（下の「デバイスの喪失」、§5.0.6）。形は `DXGI_ALPHA_MODE_PREMULTIPLIED`、`DXGI_SCALING_STRETCH`（GPUI のコメントは、コンポジションのスワップチェーンは STRETCH だけと書く、`directx_renderer.rs` 1315 行目）、2 バッファである。flip の種類は `DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL` である。Microsoft Learn の `IDXGIFactory2::CreateSwapChainForComposition` の頁は「SwapEffect に `DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL` を指定しなければならない」「Scaling に `DXGI_SCALING_STRETCH` を指定しなければならない」と書くので、それに従い、今の窓の `FLIP_DISCARD` でなく `FLIP_SEQUENTIAL` にする（GPUI も `FLIP_SEQUENTIAL`）。`FLIP_DISCARD` が作れないとは、この設計は言わない。Windows Terminal の AtlasEngine は、別の作り方（`IDXGIFactoryMedia::CreateSwapChainForCompositionSurfaceHandle`）のコンポジションのスワップチェーンで、`FLIP_DISCARD` も使う（`src/renderer/atlas/AtlasEngine.r.cpp` 352・376 行目。`.repos/terminal` は `9e6cf22`）。フレームの時計（§2.11 の S7）を保つため、今と同じ `DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT` を付け、待つ数は `IDXGISwapChain2::SetMaximumFrameLatency` で決める（決定（PR #1012 の問い 12））。GPUI は印を付けない（1319 行目）。この印がコンポジションのスワップチェーンで使えるかは、`CreateSwapChainForComposition` の頁にも `DXGI_SWAP_CHAIN_FLAG` の頁にも書かれていない（2026-11-29 に読んだ）。Windows Terminal は、上の作り方のスワップチェーンにこの印を付け、`GetFrameLatencyWaitableObject` と `SetMaximumFrameLatency(1)` を使う（同じファイルの 327・356・381・386 行目）。作る関数が違うので、`CreateSwapChainForComposition` で使えることの証拠にはならない。実装の PR 4 で確かめ、この印を付けて作れ、待機オブジェクトでフレームが回った（WARP、`FrameClockTests` の `FrameWithoutPresent_NextFrameComesOnTheTimer` を、不透明と Mica の両方のスワップチェーンで流した）
- **色:** 木の後ろの色（`WindowFrames` の背景の色）の代わりに、透明（0, 0, 0, 0）で消す。§13.2 のとおり、Mica の窓のテーマは根の箱の背景を塗らない。今のブレンドの状態は premultiplied のアルファで書く（`D3D11Renderer.cs` 1395〜1399 行目の `ONE` と `INV_SRC_ALPHA`）ので、バックバッファの中身は、そのまま premultiplied のスワップチェーンに出せる。ClearType のブレンド（1416〜1420 行目、アルファは `ONE` と `ZERO`）は、Mica の窓の文字がグレースケールなので（§5.0.3「ClearType」）使わない
- **窓が前面でない時と、透明の効果が切られた時:** Microsoft Learn の「Mica material」の頁（2026-12-06 に読んだ）は、窓が非アクティブになった時、設定で透明の効果が切られた時、バッテリー節約の時などに、Mica が単色（`SolidBackgroundFillColorBase`）で出ると書く。その単色は、Mica の代わりに OS が窓の後ろに描く。窓は透明で消したままで、`UsesMica` も true のままである。テーマの単色には切り替えない。DWM の system backdrop でこう見えるかは、オーナーの実機の確かめ（PR #1082）で見る
- **テーマに知らせる:** 窓の核は `IPlatformWindow.UsesMica` を `WindowSurface` に渡し、公開の `WindowSurface.UsesMica`（`bool`）で読ませる（決定（PR #1012 の問い 11））。`FluentRoot.Wrap` は、これが true の窓で根の箱の背景を塗らず、`SetBackdrop` に透明を渡す
- **寿命:** DirectComposition の装置・的・visual は、レンダラが窓ごとに作って持ち、スワップチェーンの後に放す。作れなければ、その窓は不透明のスワップチェーンで作り直し、単色で塗る（§11.2）。この時、窓の system backdrop を `DWMSBT_NONE` に戻す。`WS_EX_NOREDIRECTIONBITMAP` は付けたままにする。実装の PR 4 で、作った後に `SetWindowLongPtrW` と `SetWindowPos(SWP_FRAMECHANGED)` で外そうとしたが、拡張様式の値に残った。付けたままでも、不透明の flip のスワップチェーンはリダイレクトのビットマップなしで画面に出る（`MicaWindowTests` の `MicaWindow_WithoutACompositionSwapChain_IsShownOnTheScreen` が、DWM が出す窓の画素を `PrintWindow`（`PW_RENDERFULLCONTENT`）で読んで確かめる）。`DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE)` が失敗した時も、窓を開くのを止めず、同じく不透明の窓にする。デバイスがプロセスに 1 つになった後（行 MW1）も、装置は窓ごとに作る（`WindowComposition`）
- **スレッドと COM:** DirectComposition の装置・的・visual は、レンダラが D3D11 を呼ぶのと同じ UI スレッドで作り、`Commit` もそのスレッドで呼ぶ（決定（PR #1012 の問い 12））。Microsoft Learn の頁を実装の PR 4 の前に読んだ（2026-12-06、`.cursor/rules/interop.mdc`）。「Basic concepts (DirectComposition)」は、「DirectComposition objects are not thread bound」、「Your application can call DirectComposition from multiple threads at the same time」と書き、同時の呼び出しの順だけを保証しない。`DCompositionCreateDevice`、`IDCompositionDevice`、「Basic concepts」のどの頁も、`CoInitializeEx` やアパートメントを求めていない。実装の PR 4 は、使い捨てのテストで次を走らせて確かめた（WARP、Windows 11 ビルド 26300）。自分で `CoInitializeEx` を呼ばないスレッド（`CoGetApartmentType` は暗黙の MTA を返した）で、`DCompositionCreateDevice`、`CreateVisual`、`Commit`、`CheckDeviceState` がどれも `S_OK` を返した。UI スレッド（STA）で作った装置・的・visual に、別のスレッドから `SetOffsetX` と `Commit` を呼んでも `S_OK` だった。この設計は、物を作ったスレッドに縛られないことに頼らず、すべてを UI スレッドで作って呼ぶので、同時の呼び出しは起きない。`DCompositionCreateDevice` の頁は、D3D11 のデバイスを `D3D11_CREATE_DEVICE_BGRA_SUPPORT` で作ることを、Direct2D と組む時の条件として書く
- **デバイスの喪失:** 行 NV1 から、DirectComposition の装置は D3D11 のデバイスに結び付けない。デバイスを失っても、装置・的・visual は残し、スワップチェーンだけを作り直して visual に入れ直す。窓に置いたネイティブの部品も残る（§5.0.6）。ここから下は、装置を D3D11 のデバイスの上に作っていた時（行 TB1）に調べた事である。装置そのものの状態は `IDCompositionDevice::CheckDeviceState` で読める。その頁（2026-12-06 に読んだ）は、DXGI のデバイスが失われると DirectComposition の装置も失われ、その時は装置で合成しているすべての窓に `WM_PAINT` を送る、と書く。アプリは `WM_PAINT` のたびに `CheckDeviceState` を呼び、無効なら DXGI と DirectComposition の装置を両方作り直して中身をすべて作り直す。新しい DXGI のデバイスだけを今の装置に結ぶことはできない。装置は `WM_PAINT` と次の `WM_PAINT` の間は有効なままである。実装の PR 4 の同じテストでは、失われていない装置の `CheckDeviceState` が `S_OK` と有効を返した。デバイスを失わせて `WM_PAINT` が来ることは走らせていない（D3D11 のデバイスを失わせる口がテストに無い）。同じテストで、的を持ったまま同じ窓に 2 つ目の的を作ると `DCOMPOSITION_ERROR_WINDOW_ALREADY_COMPOSED`（0x88980800）で失敗し、1 つ目を放した後は作れた。作り直しの順は、デバイスの作り直しを入れる行 R1 の設計に、不透明の窓の作り直しと並べて書いた（§5.0.2「デバイスの喪失からの復帰」の「作り直す形」）。実装の PR 4 は、前の的を放してから新しい的を作ることをテストに入れた（`MicaWindowTests` の `CompositionRenderer_MadeAgainForTheWindow_IsComposed`）
- **リサイズの間:** 設計の時は、`DXGI_SCALING_STRETCH` のスワップチェーンは visual の大きさと違う大きさの絵を伸ばして合成する、と見ていた。§2.11.1 の同期の描画は、`WM_SIZE` の中で新しい大きさの絵を描いて Present するので、多くの場合は伸びた絵の時間は短い。実装の PR 4（PR #1082）のオーナーの実機の確かめで、不透明の窓でも Mica の窓でも、ドラッグの間に中身が遅れてついてきて伸び縮みし、Mica の窓では広がった所に絵が無く、右のキャプションのボタンがときどき消えた。直し方（同期の Present の後の `DwmFlush`）と測り方は行 RS1 に分けた（[PR #1082 の問い 1・2](https://github.com/YUKIKEDA/XylemUI/pull/1082#issuecomment-7456334409)、2026-12-06。§2.11.1「画面に出る時期」）。行 TB1 の Mica の PR は行 RS1 を待たない。行 RS1 の実装の PR の測定（`docs/benchmarks/rs1-resize.md`）では、コンポジションのスワップチェーンは STRETCH でも絵を伸ばさず、遅れて出た絵の右に Mica の色の帯が出た。直す前は帯が最大 32 px で、右端のキャプションのボタンの右側を隠した。`DwmFlush` の後は 8 px 以下になり、ボタンが欠けた絵は 0 だった
- **遅れ（実装の PR 4 が測った値。手順と回ごとの値は `docs/benchmarks/tb1-mica.md`）:** DirectComposition のスワップチェーンは、Independent Flip に上がらず、毎フレーム DWM の合成を通る。そのため、表示が約 1 リフレッシュ遅れる。PresentMon は、不透明の窓で `Hardware Composed: Independent Flip` を 1,502・1,503 回数えた。Mica の窓では、約 1,500 回の Present のうち 1 回しか数えなかった（コンポジションのスワップチェーンの Present を窓に結び付けられない）。60 Hz の DISPLAY1、NativeAOT で、`input-latency` は 200 回の押下を窓の形ごとに 2 回、`frames 600 --tree` は 4 回流した。試しただけの行は、コミットしない一時の変更で同じ手順を流した

| 窓 | 入力から画面 p50 | p95 | `frames 600` の Present から表示 p50 |
| --- | --- | --- | --- |
| 不透明（hwnd のスワップチェーン） | 14.0・14.4 ms | 20.3・20.6 ms | 2.79〜2.85 ms |
| Mica | 25.86・25.90 ms | 33.6・33.7 ms | 19.54〜19.66 ms（統計が答えたのは 600 フレームのうち 0〜66 回） |
| 不透明を DirectComposition で描く（試しただけ。`WS_EX_NOREDIRECTIONBITMAP`、窓全面の visual 1 つ、`DXGI_ALPHA_MODE_IGNORE`） | 25.8・25.9 ms | 33.1・33.6 ms | 測っていない |

- **上がる条件:** Microsoft Learn の「For best performance, use DXGI flip model」と DirectX の devblog「DXGI flip model」は、DirectFlip と Independent Flip に上がる条件を hwnd のスワップチェーンについてだけ書く。`CreateSwapChainForComposition` のスワップチェーンが上がる条件は、どの頁にも無い（2026-12-06 に読んだ）。上の 2 行目は、条件を揃えて測っても上がらなかったことを示す
- **遅く描き始める形:** §2.11「遅く描き始めるフレーム」が Mica の窓で働くかは、画面の数で違った。画面が 1 枚の RTX 3060 Ti の PC では、`GetFrameStatistics` が 600 フレームのうち 554〜587 回答え、563〜571 フレームが遅く描き始め、描き始めから表示までの中央値は 20.4 ms だった（遅く描き始めない形は 33.2 ms。Issue #2088）。次は、画面が 2 枚つながっていた時の測定で、ほとんど働かなかった。`IDXGISwapChain::GetFrameStatistics` が 600 フレームのうち 0〜66 回しか答えず、遅く描き始めたフレームは 42〜176 回だった（不透明の窓は 571〜591 回）。遅く描き始める時刻を合わせる時計を、ほかに 3 つ試した。`DwmGetCompositionTimingInfo`（主ディスプレイの時計）、窓のある出力で `IDXGIOutput::WaitForVBlank` を待つスレッド、`IDCompositionDevice::GetFrameStatistics`（合成器の時計）である。どれも、ほぼ毎フレーム遅く描き始め、中央値は 16.5〜20.3 ms に下がった。しかし、`frames 600` の取りこぼしは回によって 1〜232 回とばらつき、4 割近いフレームが合成に間に合わない回があった。`input-latency` の p95 は、どの回も 51.7〜54.2 ms に悪化した。余裕を 4 ms から 12 ms まで広げても、取りこぼしは減らなかった。時計を窓のある出力のものにしても変わらなかったので、主ディスプレイ（この機械では 59 Hz の仮想モニタ）との周期のずれは原因ではない。DWM が合成を始める位相が起動ごとに変わる、と見ているが、確かめていない。窓のある出力の `IDXGIOutput::GetFrameStatistics` は、窓のモードでは答えなかった。コンポジションのスワップチェーンの `GetContainingOutput` も失敗した。なので Mica の窓は、今の形（スワップチェーンの統計が答えた時だけ遅く描き始める）のままにする。新しい時計は不透明の窓を変えなかった（`WaitForVBlank` の時計で 13.4〜14.1 ms、p95 20.7〜20.9 ms）
- **§11.3 との関係（決定（Issue #995 の問い 7）、2026-12-06、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7449465747)）:** Mica を選んだ窓は、§11.3 の Input-to-photon の目標の対象から外す。見た目と引き換えにする。既定の窓は `Solid`（不透明、Independent Flip）のままである
- **すべての窓を DirectComposition にするか（2 巡目の 4。決める場所は決定（PR #1012 の問い 13））:** 移さない。DirectComposition は Mica を選んだ窓だけで使う（決定（Issue #995 の問い 6）、2026-12-06、同じコメント）。例外は 1 つだけで、WebView を初めて置いた窓は、その時に自動で DirectComposition に移す（§5.0.6、2026-12-23 にオーナーが決定、[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)）。その窓は、下の値のとおり §11.3 の入力から画面までの目標を外れるので、Mica の窓と同じく目標の対象から外す（§5.0.6 の決定 10、2026-12-23 にオーナーが決定、[Issue #172 の入力から画面までの記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7996808806)）。移さない理由は上の「遅れ」の 2 行目である。不透明の窓を DirectComposition で描くと、入力から画面までが p50 で約 11.5 ms 延び、§11.3 の目標（中央値 20.0 ms 以下、p95 33.3 ms 以下）を外れる。比べたもののうち、Avalonia 12.1.4 と GPUI は、既定ですべての窓を合成で描く。Avalonia の `Win32PlatformOptions.CompositionMode` の既定は、WinUI Composition、DirectComposition、リダイレクトの面の順である（`src/Windows/Avalonia.Win32/Win32PlatformOptions.cs` 132〜135 行目）。GPUI（zed v1.25.3）は、環境変数 `ZED_DISABLE_DIRECT_COMPOSITION` の時だけ DirectComposition をやめる（`crates/gpui_windows/src/platform.rs` 249〜250 行目、`directx_renderer.rs` 135・174 行目の分かれ道）。Flutter の Windows の組み込みは、hwnd に結んだ EGL（ANGLE）の面に描く（flutter/flutter `f1b05b4` の `engine/src/flutter/shell/platform/windows/egl/manager.cc` 427・449〜450 行目の `Manager::CreateWindowSurface` が、`eglCreateWindowSurface` に hwnd を渡す。このファイルと `window_surface.cc` に DirectComposition は無い。ANGLE の中で DirectComposition を使うかは、この 2 つのファイルからは分からない）

#### a11y（2 巡目の 5）

- **棒:** 役 `SemanticsRole.TitleBar`（`main` にある。`src/XylemUI.Core/Elements/Accessibility.cs` 89 行目、行 AX1 の PR #896 が §4.4.1 の「AX1 で足す形」で足した。AccessKit 0.35.1 の Windows のアダプタは UIA の Pane にする、§4.4.1 の役の表）、名前は `WindowControls.Title`
- **ボタン:** 役 `Button`。名前は行 LC4 の辞書（`PrimitiveStrings`）から読み、窓のロケールで出す。最大化のボタンは、`IsMaximized` が true の間「元に戻す」の名前にする。Avalonia は名前を変えない（上の「比べたもの」）
- **フォーカス:** ボタンは Tab で止まらず、押してもフォーカスを取らない（決定（PR #1012 の問い 14））。押してもフォーカスを動かさないのは、今ある `.KeepsFocusOnPress()`（`src/XylemUI.Core/Elements/ElementExtensions.cs` 810 行目、行 P02b。`FocusManager` が押下の時に読む、`src/XylemUI.Core/Input/FocusManager.cs` 324 行目）を部品が付けて行う。新しい印は足さない。OS のタイトルバーのボタンもフォーカスを取らず、キーボードの道は上の「キーボードだけの道」（Alt+Space のシステムメニューと OS のショートカット。Alt+Space は PR #1012 の問い 23 の決定）である。押下でフォーカスを取ると、文字の欄の利用者が最小化のボタンを押した時に、欄のフォーカスが外れる。支援技術の Invoke は、フォーカスなしで今どおりクリックを呼ぶ
- **OS の代理（確かめていない）:** 上の辺を消すと、OS の代理のタイトルバーの要素も無くなる、と読む。そうなら、木の棒と OS の要素が二重に読まれることは起きない。ただし確かめていない。PR #1016 の記録の「8. UIA の木」の「確かめ直し（2026-11-29）」で分かったのは、次の 2 つだけである。スパイクのスクリプトが使う .NET の UIA の口（`System.Windows.Automation`）は、OS の標準のタイトルバーを持つ文字コード表（`charmap.exe`）でも TitleBar を見せなかった（前の結論はこの口の性質だった）。Windows の UIA を使う Inspect（Watch Cursor）は、文字コード表とプローブの OS のタイトルバーの窓では、題の文字と閉じるボタンの上で要素を拾い、上の辺を消したプローブの棒の上では何も拾わなかった（オーナーが見た）。拾った要素の型と名前は記録しておらず、ナレーターは流していない。OS の棒が TitleBar（システム メニュー・最小化・最大化・閉じるの子）を出すことも、観察でなく伝聞である。棒の上で窓の要素さえ拾わなかったことは、道具の癖かもしれない
  - **2 巡目の 5 の前提:** 2 巡目の 5 は「OS のタイトルバーも UIA に TitleBar を出さない」という前の記録の上で決まった。その前提は崩れた。二重に読まれないとしても、OS の棒と同じには並ばない所がある。自前の棒にはシステム メニューの子が無く、ボタンの名前は OS のロケールの文字でなく行 LC4 の辞書から来る。AccessKit は役 `TitleBar` を UIA の Pane に写す（§4.4.1）。それでも 2 巡目の 5 の形（木の棒が役 `TitleBar` を持つ）を保ち、下の受け入れの確かめを入れる（決定（PR #1012 の問い 27））。OS の棒と並びを揃える形（システム メニューの子を足す、名前を OS の文字にする）は、その確かめの結果で改めてオーナーに聞く（条件つきの決定（PR #1012 の問い 27））
  - **受け入れの確かめ:** 実装の PR 2（本物の窓）と PR 3（部品の棒）の受け入れに、Inspect（型と名前を控える）とナレーターの読み上げを入れる。OS のタイトルバーの窓と、上の辺を消した窓の両方で見る
#### 変わる契約（§6.0）

下の `D3D11Renderer` の 2 つのほかは internal である。§6.0 のコードに書いた。

- `IPlatformApp.OpenWindow` に `TitleBarKind titleBar`（実装の PR 1）と `WindowBackdrop backdrop`（PR 4）を足す。行 MW1 の `WindowSpec`（§6.0.1「変わる契約」）がこの 2 つを持つ。PR 1 の間、Windows のホストの `OpenWindow` は `TitleBarKind.Custom` を受けず、窓を開かずに `ArgumentOutOfRangeException` を投げる（決定（PR #1066 の問い 1）、2026-12-05）。受けると `TitleBar` は `Custom` と答えるのに OS のタイトルバーが残り、PR 3 の棒の部品がボタンを二重に出すためである。WinUI の `AppWindowTitleBar.IsCustomizationSupported()`、GPUI の `WindowDecorations`、Avalonia の `ExtendClientAreaToDecorationsHint` も、頼んだ形と実際の形を分けて答える。PR 2 で受ける
- `IPlatformWindow` に `Title`・`TitleBar`・`IsMaximized`・`Minimize()`・`ToggleMaximize()`（PR 1）と `UsesMica`（PR 4）を足す。閉じるは今の `RequestClose()` を使う。型と欄は PR #1012 の問い 1・2・9・10・11 の決定に従う
- `WindowCore` に `Controls`・`HitTestWindowControl(int, int)`・`SetActive(bool)`・`SetMaximized(bool)` を足す。`HitTestWindowControl` の座標は、`WindowInput` の入力と同じクライアント領域の物理画素（§6.1.1）である
- Windows のホストの中: `Win32Window` の `HandleMessage`（`Win32Window.cs` 506〜573 行目）に、`WM_CREATE`・`WM_NCCALCSIZE`・`WM_NCHITTEST`・クライアント領域でない所のマウスとポインタのメッセージ・`WM_NCRBUTTONUP` を足す。`ResizeClient` の枠を変える。Mica の窓のレンダラの作り方を足す（上の「Mica の描き方」）
- `D3D11Renderer` に、公開の `Create(nint window, int width, int height, bool useWarp, bool composed)` と `IsComposed`（`bool`）を足す（PR 4）。D3D11 のアセンブリは Platform.Windows に internal を見せないので、Windows のホストが呼ぶこの 2 つは public にする。今の `Create(nint, int, int, bool useWarp = false)` も public である。`composed` が true の時はコンポジションのスワップチェーンを作り、作れなければ不透明のスワップチェーンにして、`IsComposed` が false を返す

#### 全画面（行 MW1）との関係

2 巡目の 6 のとおり、全画面の間は OS の既定の扱いに戻す。`WM_NCCALCSIZE` と `WM_NCHITTEST` は `DefWindowProc` に任せ（GPUI 770 行目と 956〜958 行目も同じ）、クライアント領域は窓全体になり、棒の点は `HTCLIENT` になる。棒の部品は描かれたままで、ボタンはクライアント領域の普通のボタンとして働く（決定（PR #1012 の問い 15）。全画面の間に棒を隠すかはアプリが決める）。全画面から戻る時は、行 MW1 が様式を戻す `SetWindowPos` に `SWP_FRAMECHANGED` を付けるので（§6.0.1「入り方と出方」）、枠は計算し直される。この扱いは、全画面を入れた行 MW1 の 2 つ目の PR が入れた（§6.0.1「行 MW1 に入れないもの」）

#### ヘッドレス

- `HeadlessOptions.TitleBar`（実装の PR 2）と `Backdrop`（PR 4）（上の「選び方と型」）。ヘッドレスの窓は Mica を描かず、`UsesMica` は false である
- `HeadlessApp.WindowControlAt(float x, float y)`（決定（PR #1012 の問い 16）。PR 2）: 窓の論理画素の点の答え（`WindowControlArea?`）を返す。ヘッドレスの入力の座標と同じ論理画素で受け（§12.4）、倍率を掛けて窓の核の `HitTestWindowControl` を呼ぶ
- `HeadlessApp.IsMaximized` と `HeadlessApp.SetMaximized(bool)`: 最大化の状態を読み、OS の最大化の代わりに変える。`WindowControls.Minimize`・`ToggleMaximize`・`Close` は、ヘッドレスの窓が受けた回数（`HeadlessApp.MinimizeRequests` など）として見せ、`ToggleMaximize` は状態を変える。行 MW1 の 2 つ目の PR から、`Minimize` は窓を最小化し、`ToggleMaximize` は大きさも変え（[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7995441469)でオーナーが決定）、`Close` は UI キューを通して窓を閉じる（`Closing` を通る。[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994586219)でオーナーが決定）。最大化と全画面の窓の大きさは `HeadlessOptions.Screen` である。`HeadlessApp` のこの口は、`StartAsync` の窓に効く
- ヘッドレスの `ToggleMaximize` は、その場で状態を変える（決定（PR #1066 の問い 3）、2026-12-05）。ヘッドレスには OS のメッセージの列が無く、Avalonia.Headless の `WindowState` の書き込みもその場で値が変わる。Windows のホストは要求を積み、ループが処理する時に変える
- ヘッドレスの窓の題は "XylemUI" に固定し、`HeadlessOptions.Title` は足さない（決定（PR #1066 の問い 4）、2026-12-05）。別の題が要るテストが出た時に、その PR で改めて聞く

#### 測ること

`.cursor/rules/bench.mdc` のとおり、NativeAOT Release で main と交互に、3 回以上ずつ測る。

1. **本物の表示リストの当たり:** `XylemUI.E2E` に `nchittest` の場面を足す。1 万個の箱の木（`frames --tree` の場面）の窓の上に Fluent の棒を置き、`SendMessage(WM_NCHITTEST)` を棒の `Drag`・閉じる・中身の最初の行・最後の行の 4 つの点に送って、1 回の時間（p50・p99・最大）と割り当て（0 B であること）を測る。スパイクの偽の一覧（p50 10.6 µs）との違いを書く。印のある先祖を探す歩きの時間も分けて出す
   - **Fluent の棒で測り直した値（実装の PR 3、2026-12-07。中身の箱と素の箱の棒の題を切る形（§13.2「大きさ」）で測った）:** `nchittest --fluent` が、素の箱の棒の代わりに `Fluent.TitleBar` を置く。素の箱の棒と A,B,B,A,A,B の順に 3 回ずつ（NativeAOT Release、論理プロセッサ 2 に固定）。p50 は Fluent の棒で `Drag` 63.9〜66.5 µs、閉じる 70.7〜72.2、中身の最初の行 62.9〜64.4、最後の行 0.9〜1.0 で、素の箱の棒（64.2〜65.1、70.6〜74.5、62.8〜64.6、0.9〜1.0）と同じ幅に入った。割り当てはどの点も 0 B、先祖を探す歩き（答え全体の平均 − 一覧の当たりの平均）は、どちらの棒でも −2.0〜2.7 µs で、一覧の当たりの揺れの中だった。Fluent の棒の当たりの項目は、素の箱の棒と同じ 4 つ（棒と 3 つのボタン。題の文字はハンドラを持たない）なので、答えの時間は 1 万個の一覧を歩く分で決まる
   - **矩形の外の点を先に外した値（行 HT1、2026-12-25）:** 同じ箱 10,000 個を窓なしで判定する時間（`hit-region`、前と後を交互に 5 回ずつ、p50 の中央値）は、69.9 → 9.2 µs である。窓を出した場面（`nchittest`）でも、一覧を最後まで歩く 3 つの点の p50 は 64〜72 → 9〜11 µs である。窓なしの値と同じ大きさなので、窓のメッセージの往復は時間のほとんどを占めない。割り当てはどちらも 0 B（`docs/benchmarks/ht1-hit-rectangles.md`）
2. **Mica の経路:** 同じ場面を、不透明の窓と Mica の窓で、`frames 600 --tree`（フレームの間隔、Present から表示まで、取りこぼし）、`app-startup`（起動から中身が画面に出るまで）、何もしていない時の CPU と working set で比べる。`input-latency` も比べる。DirectComposition の窓の Present が DWM の合成を通る時の遅れを、PresentMon の表示の形（`PresentMode`）と一緒に書く
3. **大きさ:** Counter と Todo の NativeAOT の実行ファイルの大きさを main と比べ、増えた分を内訳とともに書く（`.cursor/rules/aot.mdc`）。窓が自前のタイトルバーかどうかは実行時に決まる値なので、ILC はホストの非クライアント領域の処理を削れず、自前のタイトルバーを使わないアプリにも入る。GPUI と Avalonia も、この処理を窓の型にいつも持つ。削れる形（feature switch とアプリの MSBuild のプロパティ）は採らない（決定（実装の PR 2 の問い 3）、2026-12-06、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7440342605)）
4. Zero-Alloc のテスト（§11.3）の数が変わらないこと。棒のボタンのホバーのフレームが 0 B であること

#### 確かめ方

- **層 2（`XylemUI.Core.Tests`）:** 印の値の範囲の外が投げること。印のある箱が、ハンドラが無くても当たりを書くこと。`HitTestWindowControl` の歩き: `Drag` の箱の点が `Drag`、その中のボタン（押下のハンドラ）の点が null、ホバーだけのハンドラの子の点が `Drag`、フォーカスを取る子の点が null、印のあるボタンの中の文字の点がそのボタンの印、使えない `Maximize` のボタンの点が `Drag`、ポップアップの点が null、作る途中の点が null、モーダルのポップアップが開いている間の棒とボタンの点（問い 25 の決定のとおり、モーダルの背景の点は、窓の表示リストを試し直した答え）。答えが 0 B であること（`PerformanceAssert.DoesNotAllocate`）。`SetActive` と `SetMaximized` が値の変わった時だけ Signal を書くこと
- **層 5（`XylemUI.Primitives.Tests`・`XylemUI.Theme.Fluent.Tests`）:** `HeadlessApp.WindowControlAt` で、部品の棒・3 つのボタン・棒の上の検索の欄の点。ボタンのクリックが `WindowControls` の操作を呼ぶこと。a11y の木（棒の役と名前、ボタンの名前、最大化の間の名前、Tab で止まらないこと）。OS のタイトルバーの窓でボタンを出さないこと（問い 18）。非活性の色（`SetActive(false)`）。中身より狭い窓で、ボタンが右端に残り、中身がボタンの上に描かれず、棒より高い中身は棒の下にも描かれること（横だけを切る。狭い幅の問い 1 と PR #1121 のレビュー。WARP の画素で見る）。文字を置くテストがあるが、`XylemUI.Theme.Fluent.Tests` の対象は `net10.0-windows` なので、Linux と macOS の CI では `build.ps1` が飛ばし、HarfBuzz の無い所で文字を形にしない（`.cursor/rules/testing.mdc`）
- **本物の窓（`XylemUI.Platform.Windows.Tests`、WARP）:** `SendMessage(WM_NCHITTEST)` で、棒の `Drag`（`HTCAPTION`）、3 つのボタン、上の帯（左端・中・右端）、左右と下の枠、最大化の時（帯が無いこと）の値を、100% と 150% で確かめる。`WM_NCCALCSIZE` の後のクライアント領域の矩形（通常と最大化）。`WM_NCMOUSEMOVE` と `WM_NCLBUTTONDOWN` で、ボタンのホバーと押下の疑似状態が付き、`WM_LBUTTONUP` で `WM_SYSCOMMAND` か `WM_CLOSE` が積まれること。OS のタイトルバーの窓では `WM_NCHITTEST` を横取りしないこと。自前と OS のタイトルバーの窓の両方で、`lParam` が空白の `SC_KEYMENU` を `DefWindowProc` に渡し、ほかの `SC_KEYMENU` に 0 を返すこと（問い 23）。タッチとペンから作られた `WM_NCLBUTTONDOWN`（`GetMessageExtraInfo` の印）が木に入力を渡さないこと。自前のタイトルバーの窓の `WM_GETMINMAXINFO` が、最小の幅を 100% と 150% で 3 つのボタンと左右の枠の幅に上げ、より広い値は残し、OS のタイトルバーの窓は OS の値のままであること。`SetWindowPos` でボタンより狭くした窓のクライアント領域が、3 つのボタンの幅であること（狭い幅の問い 2）。全画面は、行 MW1 の 2 つ目の PR のテストにある（`Win32WindowPlacementTests.FullScreen_WithACustomTitleBar_LeavesTheFrameToTheOS`）
- **Mica の窓（`XylemUI.Platform.Windows.Tests` と `XylemUI.Rendering.D3D11.Tests`、WARP、PR 4）:** 何も描かない所のアルファが 0 であること（バックバッファを読み戻す。手で見るだけにしない）。待てるオブジェクトを 1 つ取って返さない使い手（Present せずに戻るフレーム）の後も、フレームの時計が期限で戻ること（`.cursor/rules/interop.mdc` の待てるオブジェクトの規則。印なしで作る時は、その時の時計で同じことを確かめる）。デバイスを失った後に、DirectComposition の装置と的を作り直して描けること（行 R1 の後）
- **golden:** Fluent の棒を、明・暗・ハイコントラスト、活性と非活性、ボタンのホバーと押下で（WARP）
- **実機（手で見る。スパイクの項目 4・5・9・10 を含む）:** 実装の PR で、オーナーに手順を先に伝えてから行う（`.cursor/rules/consent.mdc`）。100% と 150% の `DWMWA_CAPTION_BUTTON_BOUNDS` と、Fluent のボタンの大きさとの比べ（項目 4）。上の辺を消した窓の縁・丸い角・影・アクセントの色の縁（項目 5）。`HTCAPTION` を押して止めた時の 15 ms の時計の間隔と、非活性の窓の棒のクリックで活性になること、非活性の窓の最小化・最大化・閉じるのボタンを押した時の活性と動作（項目 9）。タッチとペンで棒を動かすこととボタンを押すこと（項目 10。機材が無ければそう書く）。実装の PR 2 の確かめには、`XylemUI.E2E` の `titlebar` の場面（印を付けた素の箱の棒と 3 つのボタン、窓の状態、モーダルのポップアップを開く箱）を使う（決定（実装の PR 2 の問い 2、同じコメント）、2026-12-05）。スナップレイアウトの飛び出しと、飛び出しの領域を選んで押した時に窓がその配置になること、Win+Z、システムメニューの 6 つの項目と、非活性の窓で出した時のメニューの閉じ方、Alt+Space、Win+↑・Win+↓・Alt+F4、モーダルのポップアップが開いている間の棒とボタン、自動で隠すタスクバーの最大化、UIA の木（上の「OS の代理」。OS のタイトルバーの窓で Inspect が拾う要素の型と、自前の棒で OS の要素が無いこと）と Narrator の読み上げ、Mica が透けることと非活性で単色に戻ること。実装の PR 3 では次を足す。OS のタイトルバーの窓に `Fluent.TitleBar` を置いた時、Inspect で、木の棒の TitleBar の役が OS の棒の要素と並んで二重に出ないか（木の棒は OS のタイトルバーの窓でも役 `TitleBar` を書く）。自前の棒の窓を最大化した時に、窓が作業領域いっぱいになり、棒とボタンが画面の上端に揃って欠けないこと（`WM_GETMINMAXINFO` が `ptMax*` を OS の値のまま返すため）（PR #1121 のレビュー）

#### 実装の PR（決定（PR #1012 の問い 20 と 24））

行 TB1 の実装は、次の 4 つの PR に分ける。PR 1、PR 2 の順に入れる。PR 3 と PR 4 は、どちらも PR 2 の後に入れ、どちらが先でもよい（決定（Issue #995 の問い 5）、2026-12-06）。PR 4 は PR 3 の部品を使わず、Mica は自前のタイトルバーと別に選べるためである（上の「選び方」）。PR 3 は行 LC4 の後に入れる（ボタンの名前を辞書から読むため。行 LC4 は行 LC3 の後である）。辞書を読むのは PR 3 だけなので、PR 1 と PR 2 は行 LC4 を待たない（決定（PR #1066 の問い 7）、2026-12-05）。どの PR も公開の機能を半分だけ出さない。自前のタイトルバーを選ぶ口（`WindowOptions.TitleBar` と `HeadlessOptions.TitleBar`）は、本物の窓とヘッドレスの窓が両方とも答えられる PR 2 で入れ、Mica を選ぶ口（`WindowBackdrop` と 2 つの `Backdrop`）は、Mica を描く PR 4 で入れる。選べて何も変わらない間や、ヘッドレスの窓だけが自前のタイトルバーを持つ間を作らないためである（`.cursor/rules/scope.mdc`）。

1. **Core の印と口:** `WindowControlArea` と `.WindowControlArea(...)`、印が当たりを書くこと、`HitTestWindowControl` の歩き、`WindowControls`、`TitleBarKind`、契約の足し（`titleBar` の引数、`IPlatformWindow` の `Title`・`TitleBar`・`IsMaximized`・`Minimize`・`ToggleMaximize`。ホストは自前のタイトルバーを持たないまま、OS のタイトルバーの窓として答える）、ヘッドレスの `IsMaximized`・`SetMaximized` と受けた操作の回数。層 2 のテスト（自前のタイトルバーの窓は internal の口で作る）。この PR の後、`WindowControls.TitleBar` はいつも `System` である
2. **Windows のホスト:** `WindowOptions.TitleBar` と `HeadlessOptions.TitleBar`、`HeadlessApp.WindowControlAt`、`WM_CREATE`・`WM_NCCALCSIZE`・`WM_NCHITTEST`・上の帯・`ResizeClient`、クライアント領域でない所の入力、システムメニュー、Alt+Space（問い 23）、`WM_SYSCOMMAND` の操作。本物の窓のテスト、上の「測ること」の 1（棒は印を付けた素の箱で測る）、スパイクの項目 4・5・9・10 の実機。この PR から、アプリは自分の箱に印を付けて自前のタイトルバーを作れる。§7「Alt とメニューのキー」の文と `WmSysCommand` のテストも、この PR で直す（問い 23）
3. **部品と見た目:** Primitives の `TitleBar` と `TitleBarButton`、行 LC4 の辞書の 4 つの文言とその訳、a11y、Fluent の `TitleBar`、golden、sample の場面（行 TB1 は行 G1 の前なので、Gallery のページは行 G1 が足す）。「測ること」の 1 を Fluent の棒で測り直す
4. **Mica:** `WindowBackdrop`、`WindowOptions.Backdrop` と `HeadlessOptions.Backdrop`、`backdrop` の引数と `IPlatformWindow.UsesMica`、DirectComposition のスワップチェーン、`WindowSurface.UsesMica` と `FluentRoot` の根の箱、22621 より前の単色。「測ること」の 2 と 3、すべての窓を移すかのオーナーへの問い

**行 MW1 との順（決定（PR #1012 の問い 24））:** 行 TB1 の実装は、行 MW1 の実装の前に入れる。順は行 TB1 → 行 G1 → 行 MW1 で、行 G1 の文に「行 TB1 の後」を書いた（`docs/roadmap.md`）。その後、行 MW1 の実装は行 G1 を待たずに始めた（オーナーが決定、[Issue #1630](https://github.com/YUKIKEDA/XylemUI/issues/1630)。§6.0.1「実装の PR」）。

- 理由: §13.3 は、G1 が「§13.1「出す部品の範囲」の 12 の組の部品をすべて」見せると書き、§13.1 の表のナビゲーションの組（B5）は「タイトルバー（HeaderBar。行 TB1 の `TitleBar` を指す）」を含む。G1 は Primitives と Theme.Fluent の最初の完成点（§13.3）なので、§13.1 の表にある部品を欠いた Gallery は完成点にならない。G1 は行 TB1 の部品を要る
- 行 MW1 の受け持ち: 全画面の間に `WM_NCCALCSIZE` と `WM_NCHITTEST` を `DefWindowProc` に任せること（上の「全画面（行 MW1）との関係」、2 巡目の 6 でオーナーが決定）は、全画面を入れた行 MW1 の 2 つ目の PR が入れた。その本物の窓のテストに、全画面の間の `WM_NCHITTEST`（棒の点が `HTCLIENT`）と `WM_NCCALCSIZE`（クライアント領域が窓全体）、全画面から戻った時の枠、全画面の間の棒の部品の扱い（問い 15）がある。`OwnedWindowOptions` の `TitleBar` と `Backdrop` は、型を入れた行 MW1 の 3 つ目の PR が入れ、`WindowSpec` が 2 つの値を持つ
- `WindowControls.IsMaximized` は、行 MW1 の `WindowState` が入っても、今の形のまま置く（全画面の間は変えない、上の「全画面と最小化」）

#### ほかの OS（決定（PR #1012 の問い 21））

Core の印、`WindowControls`、部品と見た目は OS によらない。macOS のホストは行 P06 で、`titlebarAppearsTransparent` とフルサイズの中身のビュー（§8.8）の上に、印の `Drag` で窓を動かし、3 つのボタンは OS の信号機のボタンを残すかを P06 の Grill で決める。Linux のホストは行 P04 で、コンポジタに枠を任せるか、アプリが描くか（`TitleBarKind` の値を足すか）を、その行の Grill で決める。どちらの行の文にもこの点を書いた。

#### 残っていること

- **実装の PR 2 の前に読むこと:** Microsoft Learn の `WM_NCPOINTERUPDATE` の頁で、`wParam` の上の語が当たりの値であること。`TrackPopupMenu` の頁の Remarks（上の「出す前後」）
- **実機:** 上の「確かめ方」の「実機」

### 6.0.3 ファイルのダイアログ、OS の終了、トレイ、通知（行 D6 の Windows）

Windows の v1.0 に、OS の 4 つの仕組みを入れる。ファイルのダイアログ、サインアウトとシャットダウンの問い合わせ、通知領域のアイコン（以下、トレイ）、トースト通知（以下、通知）である。macOS は行 D6m、Linux は行 D6l で、同じ公開の API に OS の実装を足す。

**決まったこと:** 行 D6 の Grill の 1 巡目（問い 1〜8、[Issue #164 のコメント 7975442041](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7975442041)）と 2 巡目（問い 9〜12、[コメント 7975609777](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7975609777)）で、2026-12-23 にオーナーが決めた。次の文の問いの番号は、このコメントの番号である。問いに無く、この設計が足した細部は「提案」と書く。

| # | 決めたこと |
| --- | --- |
| 1 | 4 つとも v1.0 に入れる。この順に、別々の PR で作る |
| 2 | ダイアログで選んだ物は、パスの文字列で返す |
| 3 | アプリが指定できる項目は、Windows App SDK のピッカーと同じ組にする |
| 4 | OS の終了の時に窓の `Closing` に聞き、取り消したら、止める理由を OS の画面に出す |
| 5 | ダイアログの持ち主の窓は、呼んだ部品のある窓にする（窓ごとの Context の鍵） |
| 6 | アプリは `CancellationToken` で、開いているダイアログを閉じられる |
| 7 | トレイのメニューは Windows のメニュー（`TrackPopupMenu`）で出す |
| 8 | アプリが閉じた後に通知を押されたら、アプリを起動して伝える。登録は HKCU に書き、消す口も持つ |
| 9 | `CancellationToken` で閉じた時は `OperationCanceledException` で終える。利用者が閉じた時は null（複数なら空の一覧） |
| 10 | 同じ窓で 2 つ目のダイアログを頼まれたら、1 つ目が閉じてから開く |
| 11 | 通知のアプリの ID は、アプリが文字列で渡す。渡さずに通知を出すと投げる |
| 12 | トレイのアイコンは関数で足し、返った持ち手の `Remove()` で消す（`OpenWindow` と同じ形） |

**ほかの行との順:** ファイルのダイアログは、今の 1 つの窓の上で入れられる。残りの 3 つは、行 MW1 の実装の 2 つ目（`AppOptions`、`WindowHandle.Closing`、`XylemApp.Quit`、`QuitMode`、§6.0.1「実装の PR」）の後に入れる。OS の終了は `Closing` と `Quit` の手順を使い、トレイは `QuitMode.Explicit` のアプリが窓なしで残るための物で、通知の ID は `AppOptions` に置くためである。行 MW1 の実装の 1 つ目と 2 つ目は、2026-12-23 にオーナーが今から並行で書くと決めた（[Issue #1630](https://github.com/YUKIKEDA/XylemUI/issues/1630)）。残りの 3 つは行 G1 の後のままなので、この 3 つの PR は行 G1 を待たない。トレイのメニューの項目は、行 B8 がアプリのメニューバーのために決めたデータの型（§13.1「macOS へ書き出せる項目の形」の問い 11。型の名前は行 B8 の実装の 6 つ目が書く）を使う。

#### ファイルのダイアログ

```csharp
// XylemUI（Core、公開）
public interface IFileDialogs
{
    [UiThreadOnly] Task<string?> OpenFileAsync(OpenFileOptions? options = null, CancellationToken cancellationToken = default);
    [UiThreadOnly] Task<IReadOnlyList<string>> OpenFilesAsync(OpenFileOptions? options = null, CancellationToken cancellationToken = default);
    [UiThreadOnly] Task<string?> SaveFileAsync(SaveFileOptions? options = null, CancellationToken cancellationToken = default);
    [UiThreadOnly] Task<string?> PickFolderAsync(PickFolderOptions? options = null, CancellationToken cancellationToken = default);
    [UiThreadOnly] Task<IReadOnlyList<string>> PickFoldersAsync(PickFolderOptions? options = null, CancellationToken cancellationToken = default);
}

public static class FileDialogs
{
    public static Context<IFileDialogs> Current { get; }   // 窓が根で置く。その窓が持ち主になる。既定値なし（窓の外の Use は投げる）
}

public sealed record FileTypeChoice(string Name, IReadOnlyList<string> Patterns);   // ("画像", ["*.png", "*.jpg"])

public sealed record OpenFileOptions
{
    public string? Title { get; init; }
    public string? CommitButtonText { get; init; }
    public IReadOnlyList<FileTypeChoice> FileTypeChoices { get; init; } = [];   // 空なら絞らない
    public int InitialFileTypeIndex { get; init; }                               // FileTypeChoices の添字（0 から）
    public string? SuggestedFolder { get; init; }        // いつもこのフォルダで開く（IFileDialog::SetFolder）
    public string? SuggestedStartFolder { get; init; }   // 前に使ったフォルダが無い時だけ（SetDefaultFolder）
    public string? SettingsIdentifier { get; init; }     // 前に使ったフォルダなどを、この名前ごとに覚える（SetClientGuid）
}

public sealed record SaveFileOptions
{
    // OpenFileOptions と同じ 7 つに、次の 3 つを足す
    public string? DefaultFileExtension { get; init; }   // ".txt"。利用者が拡張子を打たなかった時に付ける
    public string? SuggestedFileName { get; init; }
    public bool ShowOverwritePrompt { get; init; } = true;
}

public sealed record PickFolderOptions
{
    // Title、CommitButtonText、SuggestedFolder、SuggestedStartFolder、SettingsIdentifier
}

// XylemUI.Testing（公開）。HeadlessApp.FileDialogs が持つ
public sealed class HeadlessFileDialogs   // 窓の待ちの列（本物と同じ）の後ろで、頼みを記録する
{
    public IReadOnlyList<HeadlessFileDialogRequest> Requests { get; }   // 開いている頼み。開いた順。1 つの窓は 1 つずつ開くので、窓ごとに多くて 1 つ
}

public sealed class HeadlessFileDialogRequest
{
    public HeadlessWindow Window { get; }      // どの窓の頼みか。FileDialogs.Current を読んだ部品のある窓（提案、PR #1641）
    public FileDialogKind Kind { get; }        // OpenFile・OpenFiles・SaveFile・PickFolder・PickFolders
    public object Options { get; }             // 渡した options。null なら既定の値
    public void Choose(params string[] paths); // 利用者が選んだことにする
    public void Cancel();                      // 利用者が閉じたことにする
}
```

- **名前（提案）:** メソッドとオプションの名前は、Windows App SDK のピッカー（`dev/Interop/StoragePickers/Microsoft.Windows.Storage.Pickers.idl`、188f36c9 の 33〜133 行目）に合わせる。ピッカーは種類ごとに型を分ける（`FileOpenPicker`・`FileSavePicker`・`FolderPicker`）が、ここでは窓ごとに 1 つの鍵から引けるように、1 つのインターフェースのメソッドにする。鍵が 1 つなのは `Launcher.Current`（§6.0「URI を開く口」の問い 6）と同じ理由である
- **項目（問い 3）:** ピッカーの項目のうち、ファイルの種類の絞り込みは、開く時の `FileTypeFilter`（名前の無い拡張子の一覧）と `FileTypeChoices`（名前の付いた組）の 2 つを、`FileTypeChoices` 1 つにまとめる（提案）。名前の無い絞り込みは、組が 1 つの `FileTypeChoices` で書ける。ピッカーの `ViewMode` と `SuggestedStartLocation` は持たない（提案）。`IFileDialog` には表示の形を決めるメソッドが無い。`SuggestedStartLocation` は既知のフォルダの列挙で、アプリが `Environment.GetFolderPath` で得たパスを `SuggestedStartFolder` に渡せば同じになる（ピッカーも、両方あれば `SuggestedStartFolder` を先に使う。`PickerCommon.cpp` 645〜654 行目）。`SettingsIdentifier` は、ピッカーと同じく、アプリの ID（無ければ実行ファイルのパス）と名前をつないだ文字列の hash を `SetClientGuid` に渡す（同 680〜691 行目）
- **持ち主（問い 5）:** 窓の核が根で `FileDialogs.Current` に、その窓の HWND を持ち主にする `IFileDialogs` を置く。持ち主のある窓（§6.0.1）の中の部品が引けば、その持ち主のある窓が持ち主になる。部品は `Launcher.Current` と同じく、作る時か、ハンドラの中の `await` の前に引く
- **スレッド（Grill で聞かずに伝えたこと。1 巡目の記録の「聞かずに伝えたこと」）:** 呼ぶたびに STA のスレッドを作り、その上で `IFileOpenDialog` か `IFileSaveDialog` を作って `Show(owner)` を呼ぶ。`Show` が戻るとスレッドは終わる。行 PL2 の `ShellExecuteExW` のスレッド（§6.0「URI を開く口」の問い 13）と同じ形である。UI スレッドで `Show` を呼ぶと、OS のモーダルループの間、ディスパッチャの取り出しが止まる（§2.12「取り出し」）。別のスレッドなら、ほかの窓のフレームとアニメーションは止まらない。Avalonia は呼ぶたびにスレッドを作り（`Win32StorageProvider.cs` 109〜115 行目）、Windows App SDK は `resume_background` で UI スレッドを離れ（`FileOpenPicker.cpp` 136 行目）、GPUI は専用のスレッドで出す（`crates/gpui_windows/src/dialog.rs` 81〜90 行目）。`Task` は、UI スレッドへ積んだ仕事が完了させる（`IUiDispatcher.Post`）。続きは UI スレッドで走る
- **DPI（提案）:** プロセスは Per Monitor v2 にしてある（`Win32Window.cs` 653 行目の `SetProcessDpiAwarenessContext`）。新しいスレッドは、プロセスの既定の DPI の扱いで始まる（Microsoft Learn の `SetThreadDpiAwarenessContext` は、このメソッドがアプリの既定の値から変えると書く）。窓は作ったスレッドの DPI の扱いを持つ（Learn の「Mixed-Mode DPI Scaling」）。そのため、ダイアログのスレッドでは DPI の扱いを設定しない。GPUI も設定せず、manifest の Per Monitor v2 に頼る（`crates/gpui/resources/windows/gpui.manifest.xml` 18 行目）。実装の PR の本物の窓のテストで、ダイアログのスレッドの `GetThreadDpiAwarenessContext` が Per Monitor v2 であることを確かめる
- **結果（問い 2・9）:** 選んだ物の絶対パスを返す。利用者が閉じた時（`Show` が `HRESULT_FROM_WIN32(ERROR_CANCELLED)` を返した時、Learn の `IModalWindow::Show`）は、1 つを選ぶメソッドが null、複数のメソッドが空の一覧を返す。どの結果もパスを持つように、`FOS_FORCEFILESYSTEM` を付ける（提案）。付けないと、ファイルシステムに無い項目（携帯の中など）を選べ、`SIGDN_FILESYSPATH` で名前を取れない。保存のダイアログはファイルを作らない。`Show` が取り消し以外の失敗を返したら、その HRESULT の例外で `Task` を終える（提案）
- **取り消し（問い 6・9）:** `CancellationToken` で閉じると、`Task` は `OperationCanceledException` で終わる。.NET の `CancellationToken` を取るメソッドの決まりで、アプリは利用者が閉じたのか自分が閉じたのかを区別できる。Windows App SDK は `Show` の後に取り消しを見て null を返す（`FileOpenPicker.cpp` 148 行目）が、ここではそうしない。場面ごとの振る舞いは次のとおり
  - 呼んだ時にもう取り消されていれば、スレッドを作らず、すぐ `OperationCanceledException` で終える
  - 下の「2 つ目」で待っている間に取り消されたら、待つのをやめ、開かずに `OperationCanceledException` で終える（オーナーが 2 巡目で書くように指示した）
  - 開いている間に取り消されたら、ダイアログのスレッドで `IFileDialog::Close(HRESULT_FROM_WIN32(ERROR_CANCELLED))` を呼ぶ。Learn の `IFileDialog::Close` は、開いている間にコールバックから呼べると書く。ダイアログのスレッドは、OS のモーダルループの中にいるので、そのスレッドの `SetTimer`（窓なし、`TIMERPROC`）を 100 ms ごとに回し、取り消しの印を見たら `Close` を呼ぶ（提案）。ただし、ダイアログが最初のフォルダーを知らせる（`IFileDialogEvents::OnFolderChange` の最初の 1 回）までは呼ばない。それより前の `Close` は、S_OK を返してもダイアログを閉じないことがあった（PR #1641 の CI、run 51276430533: 窓が出て 63 ms 後の `Close` が S_OK で、10 秒後も開いたまま）。最初のフォルダーが 2 秒（20 回）来なければ、待たずに呼ぶ。失敗した `Close` は次の回にまた呼ぶ。GitHub Actions の窓のある実行器では、最初のフォルダーより後でも、`Close` が 100 ms ごとに S_OK を返したまま、10 秒たってもダイアログが閉じなかった（PR #1641 の CI、run 51295729095。窓は見えていて使える状態で、前に別の窓は無かった）。そのため、成功した `Close` の 2 回目からは、利用者のキャンセルと同じ道を使う。ダイアログの窓（`IOleWindow::GetWindow`）に `WM_COMMAND` の `IDCANCEL` を送り、`Show` が返るまで、タイマーの回ごとに送り直す。回数に上限は付けない。PC がどれだけ遅くても、取り消しはダイアログを閉じなければならないからである。同じ CI の実行器では、窓が出てから約 1 秒は、送ったコマンドにダイアログが応えなかった（PR #1641 の CI、run 51481087981: 開いて 100 ms 後の取り消しは 1 回あたり約 1.4 秒かかり、1 秒後の取り消しは約 0.3 秒で閉じた）。取り消しを待っていない時は、タイマーの回は印を見るだけで、ほかに何もしない。`Show` が返るとタイマーを止めるので、送り直しもそこで止まる。ダイアログが持つ使える窓が前にあれば（`GetWindow` の `GW_ENABLEDPOPUP`。上書きの確認）、先にその窓へ `WM_CLOSE` を送る（提案。本物の窓のテストで確かめる）。GPUI も、ダイアログのスレッドで 100 ms のタイマーを回して取り消しを見る（`dialog.rs` 175〜194 行目）。GPUI はダイアログの窓（クラス `#32770`）に `WM_CLOSE` を送る（同 196〜204・234〜244 行目）。ここでは、まず文書のある `Close` を使い、それが S_OK を返しても閉じない時だけ、上の窓への `IDCANCEL` と `WM_CLOSE` を使う（PR #1641 の 3c4df31d の CI で、`Close` は毎回 S_OK を返し、ダイアログは開いたままだった）。採らなかった形は 3 つある。
    - `Close` の回数や待つ時間を増やす形: 同じ CI で、最初のフォルダーから 10 秒呼び続けても閉じなかったので、増やしても閉じない。
    - 窓を `DestroyWindow` や `EndDialog` で壊す形: ダイアログの COM の中の状態を飛ばす。`Show` の戻りも、文書に無い。
    - 初めから `WM_CLOSE` だけを送る形（GPUI の形）: `Close` が効く環境では、文書のある道を先に使う。
    - ダイアログが手前に開いた問いの箱（上書きの確認など）には、安全な答えを返して閉じる。答えは Yes にしない。取り消したダイアログがファイルを書かないためである。CI（PR #1641 のジョブ 160112326608）で、上書きの確認に `WM_CLOSE` を 100 ms ごとに 10 秒送っても閉じなかった。Yes と No だけの箱は Cancel を持たず、閉じるボタンを使えなくするので、`WM_CLOSE` と Esc を受けない。そのため、ダイアログのスレッドの箱（クラス `#32770`）は、その箱のボタンと同じく `EndDialog` で終える。答えは、箱の Cancel、無ければ No、Yes が無い時だけ OK の順に選ぶ。どのボタンも窓として見えない箱は Cancel で終える。ほかのスレッドの窓には、今までどおり `WM_CLOSE` を送る。ダイアログ自身の窓を `EndDialog` で壊さない理由（上）は、問いの箱には当たらない。箱は自分のボタンでも `EndDialog` で終わるからである
      - ファイルを置き換えるか（`FOS_OVERWRITEPROMPT`）: No
      - 無いファイルを作るか（`FOS_CREATEPROMPT`）: No
      - Yes・No・Cancel の箱: Cancel
      - 名前やパスの誤り、読み取り専用（`FOS_PATHMUSTEXIST`・`FOS_FILEMUSTEXIST`・`FOS_NOREADONLYRETURN`）の OK だけの箱: OK。ダイアログに戻り、次の刻みでダイアログを取り消す
  - 取り消しの印がダイアログのスレッドに届く前に、利用者が選んで `Show` が戻ったら、選んだ物を返す（提案）。利用者の選んだ結果を捨てないためである。GPUI はこの時も取り消しにする（`dialog.rs` 121〜127 行目）
- **2 つ目（問い 10）:** 窓ごとに、開いているダイアログを 1 つにする。開いている間に同じ窓で頼まれた物は、頼まれた順に待ち、前の物の `Show` が戻ってから開く。UI スレッドは止めない。違う窓のダイアログは、同時に開ける。GPUI は持ち主ごとの非同期の鍵で同じことをする（`dialog.rs` 32〜36・101〜108 行目）。理由は GPUI の注釈（同 99〜100 行目）のとおりで、モーダルループが重なると、先に閉じた方が持ち主を使えるように戻してしまう
- **持ち主を使えなくすること:** `Show(owner)` は、開いている間、持ち主を使えなくし、閉じる時に戻す。行 MW1 の `OwnedWindowOptions.IsModal`（§6.0.1「モーダルの持ち主のある窓」）も、持ち主を `EnableWindow(false)` にする。片方が閉じた時にもう片方の分まで戻さないように、窓の核は、持ち主を使えなくしている物の数（モーダルの持ち主のある窓と、開いているダイアログ）を持つ。両方が閉じるまで、持ち主は使えない（2026-12-26 に[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8094684816)）。この数は、`IsModal` を入れる行 MW1 の実装の 3 つ目が足した（`WindowCore.AddModal`・`RemoveModal`）。ダイアログは数えるだけで、使えなくするのは `Show` に任せる。先に使えなくすると、`Show` が持ち主を戻すかが分からないためである。`Show` が戻ったら、UI スレッドで、数が 0 なら使えるようにし、0 でなければもう一度 `EnableWindow(false)` にする。`Show` が戻してから UI スレッドが直すまでの間、持ち主は使える状態になる。この間に入力が届くかを、実装の PR の本物の窓のテストで確かめる
- **持ち主の窓が閉じる時（2026-12-26 に[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8085998620)）:** ダイアログが開いている間に持ち主が閉じたら（コードの `Close`、`Window` の要素の Signal、OS の終了）、上の取り消しと同じ道でダイアログを閉じる。`Task` は利用者が閉じた時と同じ値（null か空の一覧）で終える。アプリが取り消したのではないので、`OperationCanceledException` にはしない。持ち主の HWND は、隠してから、ダイアログのスレッドが終わった後に壊す。GPUI も、隠して、ダイアログが終わるのを待ってから `DestroyWindow` を呼ぶ（`window.rs` 611〜631 行目）。開いている間に持ち主を壊すと、ダイアログの持ち主が無くなるためである。持ち主のある窓（§6.0.1）がダイアログを待っている間は、その持ち主の窓も隠して待つ（導いた。Windows は、窓を壊す時に、その窓が持つ窓も壊す。持ち主を先に壊すと、待っている窓も、ダイアログが開いている間に壊れる）
- **ヘッドレス（提案）:** 本物の窓とヘッドレスの窓は、同じ待ちの列（2 つ目、取り消し、持ち主が閉じる時の決まり）を通り、その後ろの OS の口だけが違う。ヘッドレスの窓の口は `HeadlessFileDialogs` で、`HeadlessApp.FileDialogs` から読める。どの窓の頼みかは `Window` が示す（PR #1641。行 MW1 の実装の 2 つ目、PR #1702 が公開の `HeadlessWindow` を足したので、同じ PR に入れた）。窓が 2 つあれば、2 つの窓の頼みは同時に `Requests` に並び、テストは `Window` で見分ける。頼まれた物は `Requests` に積まれ、テストが `Choose` か `Cancel` で答えるまで、`Task` は終わらない。2 つ目と取り消しの決まりは本物と同じにする（同じ窓の 2 つ目は `Requests` に入らずに待ち、取り消すと `Requests` から消える）。`DisposeAsync` の時に答えていない頼みが残っていれば、終わりの検査（§12.2）の失敗にする。Avalonia のヘッドレスの層には、ストレージの偽物が無い（`src/Headless/Avalonia.Headless` に `IStorageProvider` の実装が無い）

#### OS の終了

```csharp
// XylemUI（Core）。§6.0.1 の型に足す
public enum WindowCloseReason : byte
{
    User, Code, OwnerClosing, AppQuit,
    OSShutdown,   // 行 D6。サインアウト、シャットダウン、再起動、インストーラーの再起動マネージャー
}

public sealed class WindowClosingEventArgs : EventArgs
{
    public WindowCloseReason Reason { get; }
    public bool Cancel { get; set; }
    public string? ShutdownBlockReason { get; set; }   // 行 D6（Issue #164 の issuecomment-7999602817）。OSShutdown で取り消す時に、OS の画面に出す文。ほかの理由では使わない
}
```

- **受ける窓（作り手の選択: 下のとおり、メッセージ専用の窓ではブロードキャストが届かないため。アプリの外からは見えない）:** `Win32PlatformApp` は、見えない一番上の窓（`WS_POPUP`、一度も見せない）を、初めて要った時に 1 つ作り、`Dispose` で壊す。初めて要るのは、`Run` の初めか、それより前に足された最初のトレイのアイコンである（作り手の選択: アプリの開始の関数はループの前に走り、そこで `AddTrayIcon` を呼べるため）。ループの起床の窓はメッセージ専用の窓（§2.11）だが、Learn の「Window Features」は、メッセージ専用の窓はブロードキャストを受けないと書く。`WM_QUERYENDSESSION` と下のトレイの `TaskbarCreated` は一番上の窓に送られる。GPUI も同じ理由で、見えない一番上の窓を作る（`crates/gpui_windows/src/platform.rs` 220〜222 行目）。アプリの窓も `WM_QUERYENDSESSION` を受けるので、どの窓が先に受けても、1 回の問い合わせでは 1 回だけ窓に聞き、その答えを全部の窓で返す。`WM_ENDSESSION` を受けたら、覚えた答えを消す
- **覚えた答えの期限（作り手の選択）:** 覚えた答えは 5 秒で消し、それより後の問い合わせは、別の問い合わせとして窓に聞き直す。理由は 2 つある。1 つは、終了を止めたアプリに `WM_ENDSESSION` が届くかを、Learn（`WM_QUERYENDSESSION`・`WM_ENDSESSION`・「Shutdown Changes for Windows Vista」）が書いていないことである。届かなければ、止めた答えが残り続け、後の終了を、窓に聞かずに止めてしまう。もう 1 つは、Learn の「Shutdown Changes for Windows Vista」が、OS が答えを待つ時間を 5 秒と書くことである。1 回の問い合わせが全部の窓に届くのは、この間である
- **聞く順（問い 4）:** `XylemApp.Quit`（§6.0.1「アプリが終わる時」）と同じ手順で、開いている一番上の窓すべてに、開いた順に `Closing`（理由 `OSShutdown`）を聞く。持ち主のある窓は、§6.0.1「聞く順」のとおり持ち主より先に聞き、子にも理由 `OSShutdown` を渡す（`OwnerClosing` にしない。閉じる元は持ち主ではなく OS であるため）。1 つでも取り消せば `FALSE` を返し、どの窓も閉じない。どれも取り消さなければ `TRUE` を返し、その時は窓を閉じない。Avalonia も `WM_QUERYENDSESSION` で窓に聞き、取り消せば 0 を返す（`Win32Platform.cs` 151〜175 行目）。GPUI は聞かずに 1 を返す（`platform.rs` 1198〜1199 行目）
- **止める理由（問い 4）:** 取り消したハンドラが `ShutdownBlockReason` に文を入れていれば、最初に入れた窓の HWND で `ShutdownBlockReasonCreate` を呼んでから `FALSE` を返す（Issue #164 の issuecomment-7999602817）。文が無ければ、XylemUI は理由を作らない。理由は、次の問い合わせの初め、`WM_ENDSESSION` を受けた時、その窓が閉じた時に `ShutdownBlockReasonDestroy` で消す。Learn の `ShutdownBlockReasonCreate` は、窓を作ったスレッドから呼ぶこと（ほかのスレッドからは `ERROR_ACCESS_DENIED`）と、長い文は `MAX_STR_BLOCKREASON` 文字で切って表示することを書く。Learn は、止める作業を始める時に呼ぶように勧めるが、XylemUI が理由を知るのは `Closing` の中なので、問い合わせの中で呼ぶ。この形で OS の画面に文が出るかは、実装の PR の手の確かめ（実機でサインアウトを試す）で見る
- **時間:** Learn の「Shutdown Changes for Windows Vista」は、`WM_QUERYENDSESSION` と、`TRUE` を返した後の `WM_ENDSESSION` に、それぞれ 5 秒まで待つと書く。その後は利用者が、続けるか取り消すかを選ぶ。`Closing` は同期のハンドラなので、アプリはその中で重い仕事をしない。この決まりを `OSShutdown` の XML の文書に書く
- **終わる時:** `WM_ENDSESSION` の `wParam` が `TRUE` なら、`Closing` を聞き直さずに、開いた順の逆に窓を閉じ（`Closed` を上げる）、トレイのアイコンを消し、アプリの根を破棄して 0 を返す。その後 OS がプロセスを終えるので、`Run` は戻らないことがある（Learn の `WM_ENDSESSION` は、戻った後いつでもセッションが終わると書く）。GPUI の注釈も、この時点の終了は取り消せないと書く（`crates/gpui/src/app.rs` 2713 行目）。`FALSE`（ほかのアプリが止めた）なら、止める理由を消すだけにする
- **開いているファイルのダイアログ（Issue #164 の issuecomment-7999607095）:** ダイアログが開いているだけでは、終了を止めない。窓には上の順で聞く。ダイアログの窓は別のスレッドにあり、`WM_QUERYENDSESSION` には Windows のダイアログ自身が答える。`WM_ENDSESSION` で窓を閉じる時は、上の「持ち主の窓が閉じる時」のとおり、待っている呼び出しは null で終わり、窓は隠れて、ダイアログが閉じた後に壊れる。その前に OS がプロセスを終えることがあるが、Learn の `WM_ENDSESSION` のとおり、それで構わない
- **`lParam` の印（`ENDSESSION_CRITICAL` は Issue #164 の issuecomment-7999603820）:** `ENDSESSION_LOGOFF`・`ENDSESSION_CLOSEAPP`・0（シャットダウンと再起動）は、どれも同じに聞く。`ENDSESSION_CRITICAL` が立っていれば、窓に聞かずに `TRUE` を返し、`WM_ENDSESSION` で上と同じに閉じる。Learn はこの印を「The application is forced to shut down」と書き、取り消せるかは書いていない。Avalonia は `lParam` が 0 かどうかだけを見る（`Win32Platform.cs` 151〜175 行目）
- **窓が無い時:** `QuitMode.Explicit` で窓が 1 つも無ければ、聞く窓が無いので `TRUE` を返す。Learn は、見える窓の無いアプリは終了を取り消せないと書く（「Shutdown Changes for Windows Vista」）ので、トレイだけのアプリが取り消せないのは OS の決まりのとおりである
- **ヘッドレス（Issue #164 の issuecomment-7999683403）:** `HeadlessApp.EndSession()` が、上の聞く順で聞き、取り消されなければ窓を閉じて `true` を返す。取り消されれば、窓を残して `false` を返し、`HeadlessApp.ShutdownBlockReason` に文を残す

#### トレイ

```csharp
// XylemUI.Desktop。XylemApp に足す。下の 2 つの型は、行 MW1 の WindowOptions と同じく XylemUI.Core に置く（作り手の選択: AppCore と HeadlessApp が扱うため）
[UiThreadOnly] public static TrayIcon AddTrayIcon(TrayIconOptions options);   // 問い 12

public sealed record TrayIconOptions(ImageSource Icon, string ToolTip)
{
    public ImageSource? HighContrastIcon { get; init; }   // Issue #164 の issuecomment-8001254465。ハイコントラストの間は XylemUI がこれに取り替える。null なら Icon
    public Func<IReadOnlyList<AppMenuItem>>? Menu { get; init; }   // 開くたびに呼ぶ。型の名前は行 B8 の実装の 6 つ目が決める（ここでは仮の名前）
    public Action? Invoked { get; init; }   // 左クリック、Enter、Space（NIN_SELECT・NIN_KEYSELECT）
}

public sealed class TrayIcon
{
    [UiThreadOnly] public bool IsAdded { get; }                                                   // 決定、[Issue #164 のコメント 8001253667](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8001253667)
    [UiThreadOnly] public void SetIcon(ImageSource icon, ImageSource? highContrastIcon = null);   // 決定、[Issue #164 のコメント 7996495756](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7996495756)
    [UiThreadOnly] public void SetToolTip(string toolTip);                                        // 決定、[Issue #164 のコメント 7996495756](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7996495756)
    [UiThreadOnly] public void Remove();   // 2 回目は何もしない
}
```

- **形（問い 12）:** アプリの段の関数で足し、返った持ち手で変えて消す。トレイは窓が無くても残るので、窓の木の中には置かない。`XylemApp.Run` の外で呼ぶと、`OpenWindow` と同じく `InvalidOperationException` を投げる（§6.0.1 MW1-c）。アプリが終わる時（`Run` が戻る時と、上の `WM_ENDSESSION`）は、残っているアイコンを全部消す
- **Win32（作り手の選択: どれもアプリの外から見えない作りで、理由は各文に書いたとおり。説明の 127 文字は OS の上限）:** 上の見えない一番上の窓を、`NOTIFYICONDATAW.hWnd` にする。アイコンは `uID`（アプリの中の連番。版 4 では 16 ビットまで、Learn の `NOTIFYICONDATAW`）で区別し、`NIF_GUID` は使わない。Learn の `NOTIFYICONDATAW` は、GUID の登録が実行ファイルのパスに結び付き、変えられないと書く。1 つのファイルの実行ファイルは、利用者が動かせる。`NIM_ADD` のたびに `NIM_SETVERSION` で `NOTIFYICON_VERSION_4` にする（Learn の `Shell_NotifyIconW` は、版は `NIM_ADD` のたびに設定すると書く）。版 4 の既定では標準のツールチップが出ないので、`NIF_SHOWTIP` を付ける。`szTip` は終端を含めて 128 文字で、長い文は 127 文字で切る。`NIM_ADD` や `NIM_MODIFY` が失敗しても、アイコンが通知領域に残っていることがある。そのため、アプリがアイコンを消す時は、成否にかかわらず必ず `NIM_DELETE` を送る（無いアイコンの `NIM_DELETE` は何もしない）。`NIM_MODIFY` が失敗しても、アイコンは出ているものとして扱う。変更は覚えておき、次の `NIM_ADD` で渡す。`TaskbarCreated` の後は、各アイコンに `NIM_DELETE` を送ってから `NIM_ADD` する。主の画面の DPI が変わった時は、通知領域がまだアイコンを持っていることがあり、同じ ID の `NIM_ADD` は失敗するためである。Chromium も同じく、`NIM_DELETE` の後に `NIM_ADD` する（`chrome/browser/ui/views/status_icons/status_icon_win.cc` の `StatusIconWin::ResetIcon`）。WinForms の `NotifyIcon` は消さずに足し、結果を見ない
- **キー操作:** 版 4 では、通知領域でキーで選んで Enter か Space を押すと `NIN_KEYSELECT`、マウスで選ぶと `NIN_SELECT`、メニューのキー（Shift+F10 など）で `WM_CONTEXTMENU` が届く（Learn の `Shell_NotifyIconW`）。`NIN_SELECT` と `NIN_KEYSELECT` は `Invoked` を呼び、`WM_CONTEXTMENU` はメニューを出す。メニューの位置は `wParam` の座標で、キーで出した時はアイコンの左上になる（Learn の `NOTIFYICONDATAW`）。メニューを Esc で閉じたら、`NIM_SETFOCUS` で通知領域にフォーカスを返す。Enter では `NIN_KEYSELECT` が 2 回届く（Learn は書かず、OpenJDK の `awt_TrayIcon.cpp` 418〜429 行目の注釈が書く）。1 回目からダブルクリックの時間（既定 0.5 秒）の内に、ほかの選択を挟まずに来た同じアイコンの物は、同じ押下として 1 回と数える（決定、[PR #1912 のコメント 8088159113](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8088159113)。OpenJDK は同じミリ秒の物だけを 1 回と数える）。Avalonia は `WM_LBUTTONUP` と `WM_RBUTTONUP` だけを受け（`TrayIconImpl.cs` 206〜214 行目）、キーでは使えない
- **メニュー（問い 7）:** `Menu` が返したデータから `HMENU` を作り、`SetForegroundWindow`（見えない窓）、`TrackPopupMenuEx`（`TPM_RETURNCMD`）、`PostMessageW(WM_NULL)` の順に呼ぶ。システムメニュー（§6.0.2「システムメニュー、ダブルクリック、キー」）と同じ形である。選んだ項目は、戻った後に UI スレッドで動作を送る（`XylemApp.OnAction` の道、§6.0.1 MW1-f）。送り先は、最後に前面になった窓の木で、フォーカスのある部品（無ければ根）から送る。持ち主のある窓（§6.0.1）も数える（2026-12-26 に[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8094684816)。理由: 前面になる窓であり、モーダルな窓が開いている間、入力を受けない持ち主へ動作を送らないため）。トレイを押すと見えない窓が前面になり、アプリの窓はどれも前面でなくなるためである。窓が 1 つも無ければ、アプリのハンドラだけに送り、ハンドラの `Target` は要素を持たない（決定、[PR #1912 のコメント 8068768322](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8068768322)）。チェック、区切り、サブメニュー、使えない項目はメニューの印で出し、キーの表示は付けない（トレイのメニューでは、そのキーは効かないため。決定、[PR #1912 のコメント 8088158789](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8088158789)）。`TrackPopupMenuEx` は UI スレッドでモーダルループを回すので、メニューが開いている間はディスパッチャの取り出しが止まる（§2.12「取り出し」）。システムメニューと同じで、メニューを閉じれば続きが走る。開いている間は、開発者の道具の単位の外にする（§12.6「引く時間」。システムメニューと同じく、利用者が開いたままにする時間は、アプリの仕事ではないため）
- **DPI とハイコントラスト（読めない画像は決定、[PR #1912 のコメント 8068767888](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8068767888)。ハイコントラストの絵は Issue #164 の issuecomment-8001254465 で決定。絵を読み終えてから足す順は決定、[PR #1912 のコメント 8088158347](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8088158347)。ほかは作り手の選択: 大きさは OS の小さいアイコンの値、足し直しは Learn の「The Taskbar」のとおりで、選べる形が無い）:** アイコンの絵は、画像のデコードの列のワーカーで読み（大きな画像を読む間も UI スレッドを止めない）、読み終えてから通知領域に足す。読めない画像は透明の四角にして、説明とメニューは使えるようにする。`GetSystemMetricsForDpi(SM_CXSMICON, dpi)` の大きさに縮めて `CreateIconIndirect` で作る。dpi は、見えない窓を置いた主のモニターの値である。`TaskbarCreated`（`RegisterWindowMessageW`）を受けたら、アイコンを作り直して全部を足し直す。Learn の「The Taskbar」は、エクスプローラーが作り直された時と、Windows 10 では主のモニターの DPI が変わった時にもこれを送ると書く。Avalonia は、この知らせを `ChangeWindowMessageFilterEx` で窓に通す（`TrayIconImpl.cs` 32〜37 行目）ので、同じにする。`SystemAppearance.HighContrast`（§13.2）が変わったら、`HighContrastIcon` と取り替える
- **ヘッドレス（決定、[PR #1912 のコメント 8068767477](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8068767477)）:** `HeadlessApp.TrayIcons` が今あるアイコン（`HeadlessTrayIcon`: `Icon`、`ToolTip`、`Invoke()`、`OpenMenu()` がデータを返し、`Choose(item)` が動作を送る）を持つ。Avalonia のヘッドレスの層は、トレイを作らない（`AvaloniaHeadlessPlatform.cs` 24 行目の `CreateTrayIcon() => null`）

#### 通知

```csharp
// XylemUI.Desktop
public sealed record AppOptions
{
    public QuitMode QuitMode { get; init; } = QuitMode.Default;   // 行 MW1
    public string? AppId { get; init; }            // 問い 11（名前は仮）。"Contoso.Notes" の形
    public string? AppDisplayName { get; init; }   // 決定、[Issue #164 のコメント 8089518675](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089518675)。通知に出すアプリの名前。null なら実行ファイルの名前
    public Action<NotificationActivation>? NotificationActivated { get; init; }   // 決定、[Issue #164 のコメント 8089521188](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089521188)。押された通知を受ける 1 つの口
}

public static class XylemApp
{
    [UiThreadOnly] public static bool ShowNotification(AppNotification notification);   // 出せなければ false（下の「権限の高いプロセス」。決定、[Issue #164 のコメント 8089520154](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089520154)）
    [UiThreadOnly] public static void RemoveNotificationRegistration();                // 問い 8。HKCU の登録を消す。残っている通知も消す（決定、[Issue #164 のコメント 8089519290](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089519290)。上流の部品に同じ形は見つけていない）
}

// 型の名前（AppNotification と NotificationActivation）は決定、[Issue #164 のコメント 7996496481](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7996496481)。`Tag` は決定、[Issue #164 のコメント 8089521597](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089521597)。`Arguments` の既定 "" は導いた（押された時にアプリへ返す文字列なので、渡さなければ空の文字列を返す）
public sealed record AppNotification(string Title, string Body)
{
    public string Arguments { get; init; } = "";   // 押された時に NotificationActivated へ渡す文字列
    public string? Tag { get; init; }              // 同じ Tag の通知を置き換える（決定、上のコメント）
}

public readonly record struct NotificationActivation(string Arguments, bool LaunchedByNotification);
```

- **ID（問い 11）:** `AppId` を、Windows のアプリの ID（AUMID）として使う。`AppId` が null のまま `ShowNotification` か `RemoveNotificationRegistration` を呼ぶと、`InvalidOperationException` を投げる。Windows App SDK は、実行ファイルのパスの `\` を `.` に替えた名前のキーに GUID を作って ID にする（`dev/AppNotifications/AppNotificationUtility.cpp` 54〜94 行目、`AppNotificationUtility.h` 22〜32 行目）。この形では、実行ファイルを動かすと別のアプリになり、古いキーが残る。全部を消す `UnregisterAll` が消すのは `AppUserModelId\{ID}` のキーで（同 160〜175 行目）、パスの名前のキーを消す所は見つからない。GPUI は、アプリが渡した名前で通知を出す（`crates/gpui_windows/src/system_notifications.rs` 133〜153 行目）。プロセスの AUMID（`SetCurrentProcessExplicitAppUserModelID`）は設定しない（決定、[Issue #164 のコメント 8089521992](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089521992)）。設定すると、タスクバーのボタンのまとまり方も変わるためである。通知は `CreateToastNotifierWithId(AppId)` で出す（GPUI と同じ）
- **HKCU に書く物（問い 8。書く時機は導いた: 下の「消す口」の、消した後は次の `ShowNotification` まで登録し直さない決まりから。`Run` の時に書くと、消した登録が次の起動で戻る）:** プロセスの中で初めて `ShowNotification` を呼んだ時に、次を書く。`Run` の起動の時には書かない（下の「消す口」が次の起動で戻らないように）。どれも HKCU の下だけで、管理者の権限は要らない
  - `Software\Classes\AppUserModelId\{AppId}` の `DisplayName`（`AppDisplayName`）と `CustomActivator`（下の CLSID）。Windows App SDK の `RegisterAssets` と同じ値である（`AppNotificationUtility.cpp` 298〜327 行目）。`IconUri` は書かない
  - `Software\Classes\CLSID\{CLSID}\LocalServer32` に、`"<実行ファイルのパス>" -XylemNotificationActivated`。CLSID は `AppId` から名前で決まる UUID（RFC 9562 の版 5）にするので、何度起動しても同じ値になる
- **動かした実行ファイル（作り手の選択: アプリの外から見えず、読むのは値 1 つ。書き直さないと、動かした後に押した通知が古いパスを起こそうとして届かない）:** `AppId` のある `Run` の起動のたびに `LocalServer32` を読み、キーがあって今の実行ファイルのパスと違えば書き直す。キーが無ければ、何も書かない。読むのはレジストリの値 1 つである。Windows App SDK は、CLSID が新しい時にだけ書く（`AppNotificationUtility.cpp` 246〜268 行目）ので、アプリが自分の ID を渡した時は、動かした後も古いパスが残る
- **消す口（問い 8。残っている通知も消すことは決定、[Issue #164 のコメント 8089519290](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089519290)。消えている間の決まりは問い 8 のとおり）:** `RemoveNotificationRegistration` は、上の 2 つのキーを消し、通知センターに残っているこのアプリの通知を消す（`IToastNotificationHistory::Clear`）。消した後は、アプリが次に `ShowNotification` を呼ぶまで、登録は無いままである。起動しても戻らない（上の 2 つ）。次の `ShowNotification` は、初めての時と同じに登録し直してから出す。Windows App SDK の、レジストリから COM のサーバーとアプリの ID を消す `UnregisterAll`（`dev/AppNotifications/AppNotificationManager.cpp` 275 行目）も、消したことを覚えない。アプリが次に `Register` を呼べば、登録し直す（`Unregister` は 252 行目で、走っているプロセスの COM の登録を外すだけで、レジストリは消さない）。消す口の使い道は、アンインストールの代わり（1 つのファイルの実行ファイルにはアンインストーラーが無い）と、アプリの設定の「通知を止める」である。止めている間に出さないことは、アプリが `ShowNotification` を呼ばないことで守る。XML の文書にそう書く
- **押された時（問い 8。COM の受け方は作り手の選択: アプリの外から見えず、理由は下のとおり。60 秒の時間切れは COM の決まり）:** `AppId` のある `Run` は、アプリの始めの関数が戻った後、ループを回す前に、UI スレッドで `CoRegisterClassObject(CLSID, CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE)` を呼んで `INotificationActivationCallback` の工場を登録し、`Run` が戻る時に `CoRevokeClassObject` で外す。工場と、工場が作る `INotificationActivationCallback` の 2 つの物は、参照を数える。外した後も、外す前に渡した物を、呼び出し元（通知の仕組みの代理）が持っていることがある。なので、どちらも最後の `Release` で解放する。外した後の `Activate` は何もせず `S_OK` を返す。UI スレッドは STA である（ホストが UI スレッドで `OleInitialize` を呼ぶ、§7 の「COM の初期化」）。Learn の「Single-Threaded Apartments」は、STA の中の物への呼び出しは、COM が STA ごとに作る見えない窓へのメッセージとして届き、その STA のスレッドがメッセージを取り出して配った時に呼ばれると書く。なので `Activate` は COM のスレッドではなく、UI スレッドのループ（`PeekMessageW` と `DispatchMessageW`）の中で呼ばれる。`REGCLS_AGILE` は付けない。Windows App SDK は付けて（`AppNotificationManager.cpp` 195〜207 行目）、別のスレッドで受ける。Windows App SDK は、起動した時に主のスレッドを止めて引数を待つ（同 93〜103 行目）ので、STA に結び付けると止まるためである。XylemUI は引数を待って止まらないので、UI スレッドで受けてよい
  - **受け取り:** `Activate(appUserModelId, invokedArgs, data, count)` の `invokedArgs` が、出した通知の `Arguments` である。`Activate` は、引数を写して UI のディスパッチャに積み（§2.12）、すぐ `S_OK` を返す。`NotificationActivated` は、積んだ物を取り出した時に呼ぶ。メニューやウィンドウの移動のモーダルループの中でも COM の呼び出しは配られる（同じページの、メッセージを取り出すと入れ子で呼ばれることがあるという記述）が、ハンドラはディスパッチャの順で、入れ子にならずに走る
  - **起動していない時:** COM は `LocalServer32` の値 `"<実行ファイルのパス>" -XylemNotificationActivated` の後ろに ` -Embedding` を付けて、実行ファイルを起動する（Learn の「LocalServer32」）。引数（`Arguments`）はコマンドラインには載らず、起動したプロセスが工場を登録した後の `Activate` で届く。Learn の「LocalServer32」は、COM が起動したサーバーは既定で 60 秒以内に工場を登録しないと、時間切れになると書く。XylemUI は、アプリの始めの関数（最初の窓を開く）が戻った直後に登録するので、始めの関数が 60 秒より長くかかる時は届かない。この決まりを `NotificationActivated` の XML の文書に書く。コマンドラインに `-XylemNotificationActivated` があるプロセスでは、最初の `Activate` の知らせを `LaunchedByNotification` が true で出し、それより後の知らせは false で出す。印の無いプロセスの知らせは、どれも false である。Windows App SDK も、コマンドラインの印で、通知から起動されたことを見分ける（`AppNotificationManager.cpp` 376〜379 行目）
  - **二重の呼び出し:** 1 回の `Activate` から、`NotificationActivated` を 1 回だけ呼ぶ。コマンドラインからは引数を読まないので、起動していない時にも 2 回にはならない。走っている間に 2 つ押されれば、`Activate` が 2 回届き、押された順に 2 回呼ぶ。`AppId` があっても `NotificationActivated` が null なら、受けた物は捨てる
- **最初の通知の準備（決定、[PR #2059 のコメント 8111982721](https://github.com/YUKIKEDA/XylemUI/pull/2059#issuecomment-8111982721)。待ち方と失敗の扱いは導いた: 戻り値と例外の意味を変えないことから）:** `AppId` のあるアプリは、`Run` の起動の時に、通知の部品をスレッドプールのスレッドで作っておく。作るのは、トーストの factory（`IToastNotificationFactory`）と、`AppId` の notifier（`CreateToastNotifierWithId`）で、XML の文書も 1 つ作って捨てる（WinRT の部品を読み込ませるため）。UI スレッドの apartment から呼べるように、`IAgileObject` に答える物はそのまま持ち、答えない物は agile reference（`RoGetAgileReference`）にして持つ。agile reference は、最初の `ShowNotification` が UI スレッドで解いて、その apartment の proxy にする。解けなかった物は、`ShowNotification` がその時に作る。どれが agile かは Windows の版で違う（この PC の Windows 11 では factory も notifier も答えず、CI の Windows Server では factory が答え、notifier は答えなかった）。管理者の権限のプロセスは、通知を出さないので準備もしない。HKCU の登録は、今までどおり最初の `ShowNotification` で書く
  - **待ち方:** 準備が終わる前に `ShowNotification` が来た時は、UI スレッドが準備の終わりを待ち、作った物を使う。同じ物を 2 度作らない。準備のスレッドは UI スレッドの何も待たないので、待ちは必ず終わる。待つのは、準備の残りの時間だけである。準備は、`ShowNotification` が自分で部品を作る時と同じ仕事なので、最も長くても、準備をしない形で UI スレッドが止まる時間と同じくらいである（測った準備は、別のスレッドで 10〜79 ms。冷えたプロセスで UI スレッドが自分で作ると 310〜423 ms）。準備のスレッドがスレッドプールの順番を待つ分だけは長くなりうる
  - **失敗:** 準備が失敗しても、起動では何も投げない。`ShowNotification` は、部品を自分で作り直し、その失敗を今までどおり例外で知らせる
  - **戻り値:** `ShowNotification` は、今までどおり出し終わってから true を返す
  - **測った物（この PC、NativeAOT、新しいプロセス、各 3 回）:** 部品を UI スレッドで初めて作ると 310〜423 ms だった（`ToastNotificationManager` の activation factory が 247〜360 ms）。先に別のスレッドで作ると、別のスレッドで 10〜79 ms、その後の UI スレッドの 1 回目は 5.1〜6.2 ms だった。アプリの中では、最初の `ShowNotification` が 71.4 ms（2 回目 8.3 ms）の回と 491 ms の回があった。491 ms は 1 回だけの値で、何が冷えていたかは示せていない
  - **比べたもの（担当の調べ）:** Windows App SDK の `AppNotificationManager::Show` は、呼んだスレッドで出し、終わるまで待つ（`dev/AppNotifications/AppNotificationManager.cpp` 453〜465 行目、`188f36c9a1`）。Chromium は、通知の仕事を全部スレッドプールの 1 本の列で行う（`chrome/browser/notifications/notification_platform_bridge_win.cc` 1056〜1062 行目、`28cd251444`）。Electron は、トーストを別のスレッドで作り、`IToastNotifier::Show` だけを UI スレッドで呼ぶ（`shell/browser/notifications/win/windows_toast_notification.cc` 228〜235、455〜479 行目、`54b8578b4d`）
- **2 つのプロセス（確かめた事実、CI の `NotificationTwoProcessTests`）:** 同じアプリが 2 つ走っていれば、どちらも同じ CLSID を登録する。1 回押すと、どちらか 1 つにだけ届き、両方には届かない。どちらに届くかは COM が決め、XylemUI は約束しない（CI で届いた側は PR #2059 の本文に書いた）。届いた方が終わる（`Run` が戻る時に外す）と、次に押した物はもう 1 つに届く。両方が終わった後は、走っている工場は無い。`LocalServer32` があれば、COM が実行ファイルを起動する（上の「起動していない時」）。テストは、本物と同じく HKCU のキーを書いてから押し（押せるのは出した後なので、キーはいつもある）、最後に両方が終わってキーを消した後は、`CoCreateInstance` が失敗することを確かめる。テストで押すのは、Windows の通知の仕組みではなくテスト自身である。通知の仕組みと同じく、`CoCreateInstance(CLSCTX_LOCAL_SERVER)` で工場から `INotificationActivationCallback` を作り、`Activate` を呼ぶ。どのプロセスに届くかは、COM が走っている工場の表から選ぶので、呼び手には寄らないと読む。これは推測で、本物の通知を押して確かめてはいない。1 つのプロセスにまとめる仕組みは、XylemUI には無い。Windows App SDK にも、2 つ目のプロセスのための処理は見つからない
- **権限の高いプロセス（決定、[Issue #164 のコメント 8089520154](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089520154)）:** 管理者として走っている時は、`ShowNotification` は何もせずに false を返す。Windows App SDK は、権限が高い時を対象外にし（`IsSupported = !IsElevated()`、`AppNotificationManager.cpp` 105〜109 行目）、Learn の手引きは、その時は何も出ずに失敗すると書く
- **呼び方（作り手の選択: アプリの外から見えず、理由は下のとおり。使えない文字で投げることは決定、[Issue #164 のコメント 8089519769](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-8089519769)）:** WinRT の型は、TerraFX の vtable（`IToastNotificationManagerStatics`、`IToastNotificationFactory`、`IXmlDocumentIO`、`INotificationActivationCallback`）で呼ぶ。COM を TerraFX の vtable で呼ぶ決まり（`.cursor/rules/interop.mdc`）のとおりで、CsWinRT は入れない（実行ファイルが MB の単位で増えるため、下の「費用」）。通知の XML は、文字列をつないで組み立て、`IXmlDocumentIO::LoadXml` で読む。`Title` と `Body` は `<text>` の中に、`Arguments` は `<toast>` の `launch` の属性に入れる。どれも `&`・`<`・`>`・`"`・`'` を `&amp;` などの文字参照に直す（属性は `"` で囲む）。タブ・改行・復帰も `&#9;`・`&#10;`・`&#13;` に直す。そのまま書くと、XML を読む側が、属性の中では空白に変え（XML 1.0 の 3.3.3「属性値の正規化」）、文の中では復帰を改行に変える（2.11「行末の扱い」）。文字参照は、どちらでも変わらない。XML 1.0 で使えない文字（タブ・改行・復帰を除く U+0000〜U+001F、対にならないサロゲート）を含む時は、`ShowNotification` が `ArgumentException` を投げる（決定、上の「呼び方」の印のとおり）。確かめるのはアプリの核（`AppCore`）で、ヘッドレスのアプリも同じ文字で投げる。投げた時は、何も出さず、何も登録しない。`Activate` に届く `invokedArgs` は、文字参照を戻した元の文字列である。組み立ては層 2 のテストで、`& < > " '`、日本語、タブ、改行、復帰を含む `Arguments` が、読み直して同じ文字列に戻ることを確かめる
- **ヘッドレス（決定、[PR #2059 のコメント 8090719355](https://github.com/YUKIKEDA/XylemUI/pull/2059#issuecomment-8090719355) と [8090719848](https://github.com/YUKIKEDA/XylemUI/pull/2059#issuecomment-8090719848)）:** `HeadlessApp.Notifications`（`IReadOnlyList<AppNotification>`）が、出した通知を、出した順にそのまま持つ。同じ `Tag` の通知は前の物と入れ替わり、`RemoveNotificationRegistration` で空になる。`Activate(notification)` は、持っている通知なら `NotificationActivated` を待ちの列から 1 回呼んで true を返し、持っていなければ何もせず false を返す。押した通知は残る。アプリの ID と押された時の口は、`HeadlessOptions.AppId` と `HeadlessOptions.NotificationActivated` で渡す。`HeadlessOptions.LaunchedByNotification` に文字列を渡すと、起動の後に、その文字列で `LaunchedByNotification` が true の知らせを 1 回出す。使えない文字の確かめはアプリの核で行うので、ヘッドレスのアプリも同じ文字で投げる。

#### 変わる契約（§6.0）

- `IPlatformApp` に足す（どれも internal）: ファイルのダイアログを持ち主の窓で出す口、OS の終了の問い合わせを `AppCore` に渡す口（聞く、閉じる）、トレイのアイコンを足す・変える・消す口、通知を出す口と登録を消す口
- `IPlatformWindow` は変えない。持ち主の HWND は、今の窓の持ち手から取れる
- 見えない一番上の窓は `Win32PlatformApp` が持ち、`Run` の初めに作り、終わりに壊す。メッセージ専用の起床の窓（§2.11）とクリップボードの窓はそのままにする

#### 費用（見積もり。測っていない）

| 機能 | 実行ファイル | ほか | 実装の PR で測ること |
| --- | --- | --- | --- |
| ファイルのダイアログ | +10〜30 KB（TerraFX の vtable） | 呼ぶたびにスレッド 1 つ（既定のスタック） | ボタンの見本の NativeAOT の大きさ（前と後、ILC の map の内訳）、開くまでの時間（`Show` を呼んでから窓が見えるまで） |
| OS の終了 | 数 KB | 見えない窓 1 つ | 大きさ。窓を 1 つ足しても、起動の時間が変わらないこと |
| トレイ | +約 19 KB（測った値、下の注）。画像を読まないアプリは、画像のデコーダーの分（約 20 KB）も増える | アイコン 1 つに HICON 1 つ | 大きさ、`AddTrayIcon` の時間 |
| 通知 | +30〜80 KB（WinRT の vtable） | レジストリの値 1 つを起動ごとに読む | 大きさ、起動の時間の差、最初の `ShowNotification` の時間 |

トレイの大きさの注（PR #1912、645ebfcb の NativeAOT、Release、win-x64）: samples/Counter に 32×32 の PNG のトレイのアイコンを 1 つ足すと、同じ PNG を `Image` で出す Counter より 18,944 B 大きい（5,947,392 B と 5,928,448 B）。2 つは同じ画像のデコーダーを持つので、これがトレイの分である。NativeAOT の map ファイルで見ると、トレイの型（`Win32NotifyArea`、`Win32TrayIcons`、`TrayIconList`、`TrayIconPixels`、`Win32TrayMenu`、`TrayIcon`、`TrayIconOptions`、`TrayIconInput` と、それぞれの `List` の型の情報）が約 22 KB、メタデータと表が約 4 KB、ほかの XylemUI（`ActionDispatch` など）が約 5 KB、`ushort` を受ける委譲の型が約 3 KB、ほかのランタイムが約 2 KB で、合わせて 35,879 B である。ここから、`Image` の部品の分（18,757 B）を引くと 17,122 B になる。exe の差との違いの 1,822 B は、リンカーの map（`/MAP`）で確かめた。内訳は次のとおりで、合わせて 1,822 B になる。ベースの再配置の表（`.reloc`）が +1,316 B、関数の表（`.pdata`）が +432 B である。`.managedcode` の外の `.text` が +288 B で、うちアプリのオブジェクトが +296 B、ほかのライブラリは並びがずれた分の −8 B である。NativeAOT の map に出る節（`.managedcode`・`.unbox`・`.rdata`・`.xdata`・`.data`）はファイルの中で +17,192 B になり、map の 17,122 B より 70 B 多い。これは、物と物の間の並びの余白から、ファイルに場所を取らない静的なデータ（`.bss` の +608 B）を除いた分である。exe の名前が長い分の版の情報（`.rsrc`）が +40 B で、これはトレイの分ではない。リンカーと CRT の小さな節が +24 B ある。節を 512 B にそろえる余白は −348 B である。最初の見込みは +5〜15 KB だった。最初の実装は、`ushort` を鍵にする辞書と並べ替えで、さらに約 22 KB 大きかった。アイコンは数個なので、今は順に探すリストにしている。

- どれもフレームの道に入らない。フレームの割り当て 0 の検査（`perf`）は変わらない
- CsWinRT を使えば通知の呼び出しは短く書けるが、実行ファイルが MB の単位で増える（`design-decisions.md` の「OS の統合（行 D6）」）

#### 確かめ方

- **層 2（Core）:** 窓の核の、持ち主を使えなくしている物の数（行 MW1 の実装の 3 つ目）。`OSShutdown` の聞く順（取り消しの全部か無しか、持ち主のある窓が先、子にも `OSShutdown`）。通知の XML の組み立て（文字参照と、使えない文字で投げること）
- **層 5（`XylemUI.Desktop.Tests`、ヘッドレス）:** ダイアログの頼み、2 つ目が待つこと、待っている間の取り消しで開かないこと、開いている間の取り消しが `OperationCanceledException` になること、持ち主が閉じると null になること、`EndSession`、トレイのメニューの動作、通知の起動
- **本物の窓（`XylemUI.Platform.Windows.Tests`）:** ダイアログのスレッドの DPI、`Close` で閉じること（上書きの確認が開いている時を含む）、`Show` が戻った後の持ち主の使える・使えない、`WM_QUERYENDSESSION` を窓に送った時の答え、`Shell_NotifyIcon` の足す・消す（通知領域に出たかは見ず、呼び出しの結果を見る）、HKCU の書き込みと消去（テスト用の `AppId` を使い、テストの終わりに消す）
- **手の確かめ（CI では試せない）:** 実機でサインアウトを試し、止める理由が OS の画面に出ること。通知を押して、走っているアプリと閉じたアプリの両方に届くこと（`Activate` が UI スレッドで呼ばれること、閉じたアプリでは `LaunchedByNotification` が true の知らせが 1 回だけ出ること）。`RemoveNotificationRegistration` の後、起動し直してもキーが無いこと。通知領域のアイコンをキーで選んで Enter とメニューのキーを試すこと

#### 実装の PR

問い 1 のとおり、次の 4 つに分け、この順に入れる。どの PR も単独で入れられ、公開の機能を半分だけ出さない。

1. **ファイルのダイアログ:** `IFileDialogs`・`FileDialogs.Current`・3 つのオプションの型・`FileTypeChoice`、Win32 の STA のスレッドと `IFileOpenDialog`・`IFileSaveDialog`、窓ごとの待ち、取り消し、`HeadlessFileDialogs`。サンプル: Todo に「書き出す」と「読み込む」を足す。`HeadlessFileDialogRequest.Window`（どの窓の頼みか）も、この PR に入れる。行 MW1 の実装の 2 つ目（PR #1702）が先に main に入り、ヘッドレスの窓が 2 つ以上開けるようになったためである。この PR に入れず、行 MW1 の後に足す物が 1 つある。窓の核の、持ち主を使えなくしている物の数は、`IsModal` を入れる行 MW1 の実装の 3 つ目で足す。それまで持ち主を使えなくする物はダイアログだけで、窓のダイアログは 1 つずつ開くので、`Show` が使えなくして戻すだけで足りる
2. **OS の終了:** 見えない一番上の窓、`WindowCloseReason.OSShutdown`、`ShutdownBlockReason`、`HeadlessApp.EndSession`。行 MW1 の実装の 2 つ目の後
3. **トレイ:** `XylemApp.AddTrayIcon`・`TrayIconOptions`・`TrayIcon`、`HMENU` のメニュー、`TaskbarCreated`、`HeadlessApp.TrayIcons`。行 MW1 の実装の 2 つ目と、行 B8 のメニューのデータの型の後
4. **通知:** `AppOptions.AppId`・`AppDisplayName`・`NotificationActivated`、`ShowNotification`・`RemoveNotificationRegistration`、HKCU の登録、COM の起動、`HeadlessApp.Notifications`。行 MW1 の実装の 2 つ目の後

#### ほかの OS

- **macOS（行 D6m）:** `NSOpenPanel`・`NSSavePanel`、`applicationShouldTerminate:`、`NSStatusItem`、`UNUserNotificationCenter`。行 P06 の後。ID は、macOS ではバンドルの ID になるので、`AppId` との関係を行 D6m で決める
- **Linux（行 D6l）:** xdg-desktop-portal の `FileChooser`（§6.0 の表の「Requires portal」）、logind の inhibitor、StatusNotifierItem、ポータルか `org.freedesktop.Notifications` の通知。行 P05 の後
- テーマの検知の macOS と Linux（行 D6 にあった分、Issue #879）も、行 D6m と D6l に移す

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

1. Layout 層: 論理ピクセル（float）のまま計算し、丸めない（枠と区切り線の太さだけは、下の「枠と区切り線の太さ」のとおり丸める）。
2. DisplayList / Renderer 層: 頂点を GPU バッファへ詰める直前（または SDF 内）で `round(logicalPos * scaleFactor) / scaleFactor` を適用する。
3. テキスト: 行頭 X だけスナップし、文字の Advance はスナップしない。グリフの横の位置は ¼ 画素に丸め（サブピクセル位置、§5.0.3）、ベースラインは整数の画素に置く。

**Windows の表示の倍率（W1 の Grill でオーナーが決定、Issue #231）:** Flutter・Avalonia・GPUI の Windows の実装を読んで決めた（Issue #231 に行番号）。

- **宣言:** `Win32Window` が最初のウィンドウクラスを登録するとき（最初のウィンドウを作る前）に `SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)` を呼ぶ。アプリは何もしなくてよい（Avalonia はプラットフォームの初期化で呼ぶ。XylemUI の Windows 層でウィンドウより前に必ず通る所は、最初のウィンドウの前である）。初めは `UiThread.Initialize` で呼ぶと書いたが、`UiThread` は OS の型を参照しない Core にあるので、呼ぶ場所を直した（W1 の Q6・Q7 でオーナー決定）。プロセスの DPI の認識は、プロセスが DPI を一度読むと変えられなくなるので、最初のウィンドウより前に DPI を読む API を呼ばない。ウィンドウより前に作れる XylemUI の型（`DirectWriteFontProvider`、`DirectWriteGlyphRasterizer`）が DPI を読まないことは、新しいプロセスで確かめる（PR #232 のレビュー）。アプリのマニフェストで既に宣言されていれば、呼び出しは失敗し、宣言のとおりになる。対象の Windows 11（§1）では、PerMonitorV2 がいつも使える（Windows 10 1703 から使える）。マニフェストだけで宣言する形（GPUI。Flutter はアプリのひな形に任せる）は採らない。XylemUI はライブラリなので、マニフェストはアプリの .csproj の設定次第になるためである
- **倍率:** ウィンドウごとの `ScaleFactor` は `GetDpiForWindow / 96` の float で、丸めない（3 つとも同じ）。ウィンドウを作ったときと `WM_DPICHANGED` で読む
- **表示リストの座標:** `DisplayList` は論理座標で受け取り、書くときにフレームの倍率（`Reset(scale)` で渡す）を掛けて画素に合わせる。表示リストの中身とレンダラは画素のままである（GPUI がシーンを作るときに CPU で倍率を掛けて画素に合わせるのと同じ、`window.rs` 3219〜3234 行目）。
  - 矩形の辺は、logical × scale に最も近い画素に置く。上の 2 の「頂点を詰める直前に画素へ合わせる」は、表示リストに書くときに行う
  - **ちょうど中間（行 W2、2026-12-23 にオーナーが決定、[Issue #247](https://github.com/YUKIKEDA/XylemUI/issues/247)）:** 2 つの画素のちょうど中間に来た辺は、大きい方の画素に置く（$\lfloor x + 0.5 \rfloor$。262.5 は 263、−1.5 は −1）。WinUI のレイアウトの丸め（`XcpRound`）と Chromium の `LayoutUnit::Round` と同じである。整数の移動を足しても丸めの結果が変わらないので、画素で割り切れる大きさの箱は、0 をまたぐ所も含めて、どこに置いても同じ大きさになる
    - **使う所:** 矩形・図形・影・画像の辺、クリップとヒット領域の辺、文字の行の縦の位置、物理画素で渡したグリフの移動量、ウィンドウを作るときのクライアント領域の大きさ。箱は丸めてから移動を足し、文字の行は移動を足してから丸めるので、順によらない丸めでないと、1 画素のスクロールで文字と箱がずれる
    - **使わない所:** グリフの横の位置（上の 3 の ¼ 画素）と、色のグリフ・白黒のグリフの横の位置は、GPUI と同じくゼロに近い方にする（§5.0.3）。拡大縮小した絵のグリフの箱は、ゼロから遠い方にする（§5.0.3）。枠と区切り線の太さは、次の項目のとおり別に丸める。`DrawLine` などの線（R4b）の座標と太さは丸めない
    - **中間のすぐ下（行 W2。2026-12-24 にオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1777#issuecomment-8014212664)）:** 中間より 1/256 画素以内だけ小さい値も、中間として大きい方へ置く。125 % では 0.4 の奇数倍がどれも中間に来るが、同じ位置でも、足す順によって float の最後の桁が違う（文字のベースライン 45.2 は 56.5 画素で、フォントの上の高さを別に計算すると 56.499996 になる）。スクロールの移動を足すとその桁が丸められるので、許す幅が無いと、文字が箱に対して 1 画素ずれ、スクロールする間に行き来する。WinUI（`uielement.cpp` 4886〜4920 行目）は double で掛けてから、GPUI v1.25.3（`crates/gpui/src/util.rs` 128〜132 行目）は float のまま丸め、どちらも許す幅を持たない。Avalonia 12.1.4 は、切り上げの時だけ小数 8 桁に丸めてこの誤差を消す（`LayoutHelper.RoundLayoutValueUp`）
    - **計算:** $\lceil \lfloor 2x + 1/128 \rfloor / 2 \rceil$ で求める（SSE4.1 の `ROUNDSS` 2 つ。無ければ `MathF.Floor` と `MathF.Ceiling`）。整数とちょうど中間は、どの大きさの値でも正しい。float で 0.5 を足すと、2²³ を超える奇数が 1 画素ずれる。float の桁は大きい値ほど粗いので、許す幅は 65,536 画素から先で桁 1 つ分になり、131,072 画素から先では無くなる
  - **枠と区切り線の太さ（行 W3、[Issue #1779](https://github.com/YUKIKEDA/XylemUI/issues/1779)）:** 辺の位置だけを丸めると、1 論理画素の線は 150 % で 1.5 画素になり、`FillRect` の線は場所によって 1 画素か 2 画素に、枠は内側の縁が半分の濃さになる。太さは、位置とは別に整数の画素へ丸める
    - **丸め方（2026-12-23 にオーナーが決定）:** 辺と同じ $\lfloor x + 0.5 \rfloor$ にする。太さ 1 は、125 % で 1 画素、150 % と 175 % で 2 画素になる。WinUI の `CBorder::GetLayoutRoundedThickness`（`Border.cpp` 392〜411 行目）と同じである。Avalonia は中間を偶数へ（150 % で 2）、GPUI はゼロに近い方へ（1）、Chromium は切り捨てる（1）
    - **最小（2026-12-23 にオーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-7995337379)）:** 0 より大きい太さは、1 画素より細くしない。GPUI（`round_stroke_to_device_pixel`）と Chromium（`ClampLineWidth`）と同じである。WinUI と Avalonia は 0 にする
    - **枠を描く:** `DisplayList` が `ShapeRecord.BorderWidths` を書く時に丸める。変換の条件は辺と同じで、変換が物理座標で整数の平行移動のときだけ丸める
    - **枠の内側（2026-12-23 にオーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-7995337379)）:** レイアウトも、丸めた太さで中身を置く（`LayoutState.Border` に、丸めた画素の数を倍率で割った値を残す）。枠は子より先に描くので、1.5 画素の内側に置いた子の地は、150 % では置く場所の半分で、2 画素の枠の 1 画素を隠す。整数の画素だけ内側に置けば、丸めた辺もちょうどその画素の数だけ内側に来て、隠れない。WinUI（同じファイルの 343〜374 行目）・Avalonia（`LayoutHelper.cs` 37〜79 行目）・GPUI（`taffy.rs` 416〜432 行目）も、丸めた枠でレイアウトする。上の 1 の「レイアウトは丸めない」の例外は、これと、次の区切り線の太さの 2 つだけである。丸めた画素の数を倍率で割った値は、float では割り切れない（2 ÷ 1.5 など）。誤差で辺がちょうど中間のすぐ下に落ちても、上の「中間のすぐ下」の許す幅が中間として扱うので、太さの側で足し引きしない（125〜250 % の 5 つの倍率で、¼ 刻みの論理座標 0〜1,999.75 を計算して、ずれは 0 件。許す幅が無いと、右と下で 175 % などにずれが出た）
    - **区切り線（2026-12-23 にオーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-7996809476)）:** 線の部品が太さを丸め、レイアウトでも、描く太さと同じ画素の分の場所を取る。太さ 1 の線は、150 % で 2 画素（論理座標で約 1.33）、125 % で 1 画素（0.8）を取る。線の後の部品は、150 % で線 1 本につき 0.5 画素だけ後ろへ、125 % で 0.25 画素だけ前へずれる。箱と線の太さが同じなので、線は切り抜きの端でも、地を塗る兄弟の間でも細くならず、兄弟に重ならない。GPUI（書いた長さを丸める。`taffy.rs` 291〜298 行目）と WinUI（測った大きさを丸める。`framework.cpp` 1828〜1832 行目）でも、線は丸めた太さの分の場所を取る。ほかの部品の大きさと、アプリが自分で描く細い矩形は丸めない
    - **線を箱の中に置く所（作り手の選択）:** 描く段は、線の箱の終わりの辺（横の線は下、縦の線は右）を丸めた画素から、太さの画素の分だけ手前へ描く。同じ許す幅があるので、兄弟と並ぶ線の始まりは、丸めた箱の始まりと同じ画素になる。終わりの辺を基準にするのは、`Absolute` で終わりの辺に付けた線（表の見出しの区切りなど）では、終わりの辺だけが誤差の無い値だからである
    - **太さをレイアウトに渡す形:** 部品とアプリは、要素の `.PixelThickness(LineAxis.Height)` で、高さ（縦の線は `LineAxis.Width` で幅）が線の太さだと示す（公開することは 2026-12-24 にオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8014176707)。2 つの名前も決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8282229395)）。`Theme.Fluent` は公開の API だけで作るので、内部の印では使えない。`LayoutStyle` に、この軸を 1 バイトのビットで持つ。`Width`・`Height` は書いた論理の値（1）のまま残し、layout がその軸の px の大きさを解く時に、窓の倍率（`UiWindow.Scale`）で丸めた値に変える。アプリが後から高さを書いた線（メニューの区切りなど）は、その値を同じように丸める。枠の太さも、`EdgeInsets` を解く所で同じ倍率を使う。印も枠も無いノードは、ビットか 0 を見るだけにする
    - **倍率が変わった時（作り手の選択）:** 別のモニタへ動かした窓は、論理の大きさが同じでも、layout をやり直す。`WindowFrames.Resize` は、渡された倍率が前と違う時に、木のノードを一度たどり、線の印か枠を持つノードを、layout を変えた時と同じ印（`Invalidation.MarkDirty`）で汚してから、フレームを走らせる。印は祖先の境界まで上がるので、古い太さで取っておいた結果は使われない。根だけを汚すと、入力の同じ子は取っておいた結果を返し、前の倍率の太さが残る。ポップアップの根も同じ木にあるので、一緒に直る。作っていない仮想の行は、覚えた高さのまま残り、次に作った時の測り直しで直る。提案された RECT が同じ画素の大きさで `WM_SIZE` が来ない時は、ホストが `Resize` を呼ぶ。たどる費用は、倍率が変わった時の 1 回だけである
    - **描く口:** 描く段は、線の印を持つノードの背景の矩形を、上の形で描く。`Background` と状態の見た目、色の遷移はそのまま使える。描く関数の中の線は、`DrawingContext.FillLine` で描く（公開することは 2026-12-24 にオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8014254492)。名前も決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8282229395)。引数の形は作り手の選択）。矩形と太さの軸、そろえる辺（始まりか終わり）を受け取り、丸めた太さで描く。角の半径がそろえる辺だけにあり、太さより大きい時は、その角を持つ箱の縁を線の太さで切り取った形にする（入力欄のフォーカスの線の形）。印の無いノードの描く段の費用は変えない
    - **使う部品（2026-12-25 にオーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8068410340)）:** 太さ 3 以下のまっすぐな塗りの矩形を、すべて線の部品とする。`src/XylemUI.Theme.Fluent` と `src/XylemUI.Primitives` の描く関数（`FillRect`・`DrawLine`・`DrawArc`）と、幅か高さが 4 以下の箱を検索して分けた
      - 自分の箱が線である部品（印を付け、レイアウトで丸めた太さの分の場所を取る）: `Fluent.Divider`（中身なし）、メニューと `CommandBar` の区切り、コマンドパレットの区切り、`NavigationView` の項目の間の区切りと、下の一覧の上の線、`ListBox` のグループの見出しの線、文書のタブの線と区切り、表の見出しの区切りと列幅を変える線、`SplitView` の線（太さ 1 と 2）、`Stepper` の段をつなぐ線、`ListBox`・`Tree`・`Cascader` と、横に並ぶ `NavigationView` の選択の棒（太さ 3）、太さ 2 の `ProgressBar` と `Meter`、ワンタイムコードの欄のカーソル。`SplitView` の太い線（2）は、細い線（1）の両側へのはみ出しを、丸めた太さの差から整数の画素で決める
      - 大きい箱の中に線を描く部品（描く太さだけを丸める。線は箱の中に収まるので、場所は変えない）: `Fluent.Divider`（中身つき）、`SplitButton` の間の線、`Timeline` の線、`Slider` の目盛り（レールの中の切れ目と外の線）、`Tabs` と `PagerControl` の選択の線、入力欄のフォーカスの線、押し続けるボタンの進みの棒（太さ 2。枠の内側を占める箱に描き、丸めた枠に重ねない）、文字の欄とコードの欄（`CodeField`）のカーソル、予定表（`Schedule`）の 1 時間と 30 分の線、今の時刻の線、月の表示の週と日の線。カーソルは、文字の始まりで切り抜かれないように、始まりの辺にそろえる
      - 枠として丸める物: 表の見出しの下の線、`Avatar` の輪、`Expander` のボタンの枠など、`Border` で描く線。入力欄の下の線も、下だけの `Border` である
      - 対象外: `Slider` のレール、太さ 4 の `ProgressBar`、縦に並ぶ `NavigationView` の選択の棒（太さ 4。25 % 刻みの倍率では、太さが整数の画素になる）、スクロールバーのつまみと地（太さが動きの途中で変わる）、スクロールバーの上の印（長さが示す範囲を表す）、色のスライダーのレールと市松模様・`Skeleton`（線でない）、`ProgressRing` と `Dial` の円弧と目盛り（向きが画素の並びに沿わない）、アイコンと印の図形
    - **内側の輪（輪と、輪の内側のすき間を画素の境目にそろえることは、2026-12-24 にオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8017208905)。細部と、小さい `Slider` のつまみの中の丸が約 0.5 画素大きくなることは、この決定から導いた）:** `InnerRing` は、1 つ目の輪の外の縁から測った縁の位置を丸める。1 つ目の太さは `Width` を丸めた値、2 つ目は、2 つの和を丸めた値から 1 つ目を引いた値にする。色の見本の輪（1.5 と 1.5、2.5 と 2.5）は 100 % で 2 と 1、3 と 2 画素になり、合計は Fluent の 3 と 5 のまま変わらず、4 辺の太さがそろう。2 つ目の箱も、丸めた太さだけ内側に置く
    - **確かめ方:** 100・125・150・175・200 % で、太さ 0.4・1・1.5・2 の枠、線、輪を、整数の論理座標 0〜19 に置き、画素の太さがどこでも同じで、枠の縁に半分の濃さの画素が無いことを読み戻しで確かめる。枠に接して地を塗る子、線の前と後の地を塗る兄弟、スクロールする部品の最初の子の線も、同じように確かめる。倍率を 100 % から 150 % へ、論理の大きさを変えずに変え、深い所の線と枠、開いたポップアップの線の太さと、後の兄弟の位置が変わることを確かめる
    - **時間（Intel N100、[PR #1916](https://github.com/YUKIKEDA/XylemUI/pull/1916) の「Measurements」。前後それぞれ、コードの置き場所を 4 通りにずらした exe で 80 回）:** 枠つきの箱 1 つの書き込みは 45.0 → 49.0 ns（+8.9 %）、枠つきの箱 1 万個の最初のレイアウトは +6.6 %（1 つ約 49 ns）になった。4 辺を整数の画素へ丸める計算の分である。同じ木で 1 つを変える時と、窓の幅を変える時は、−1.0 % と +0.5 % だった。枠の無い箱は、書き込みも最初のレイアウトも遅くなっていない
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

