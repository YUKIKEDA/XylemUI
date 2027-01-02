## 7. 入力 / インタラクション

- **イベントディスパッチ**: DOM方式（capture+bubble）を採用。モーダルのフォーカストラップとグローバル/ローカルショートカットの共存に伝播の概念が必須で、WPF/Avaloniaも同じ理由でTunneling+Bubblingを採用している。Fine-grained reactive（§2）の各ノードが自スコープでハンドラを登録する設計とも整合する。メッセージキュー方式(Elm)は中央集権的でノード単位に閉じる設計思想と衝突するため却下。
- **ヒットテスト**: v1 の正本は DisplayList 構築と同時に作るフラットな `HitTestList` である。`HitTestList` は、表示リストの中のヒット領域の一覧（`DisplayList.HitEntries`、R4e）を指す呼び名で、その名前の型は無い（PR #319 のレビュー）。入力は直近完成リストを末尾（最前面）から走査する。ポップアップ（P02d、§7.3）があれば、描画ルートごとのリストを手前のルートから順に走査し、最後に主のリストを走査する。祖先への木登りはしない。空間索引は持たない。将来 Canvas 等で O(N) がボトルネックになった場合に備え `IHitTester` で差し替え可能にしておく。木探索実装は将来の `TreeHitTester` 用であり、v1 の入力経路では使わない。ヒット領域は矩形と角丸の矩形で（描く大きさを持つノードの矩形はその大きさ。§5.0「描く大きさ」、行 R14）、任意のパスの当たり判定は行 R5 で入れる（§5.0「描く語彙とオフスクリーンの層」、D10 の Grill）。項目は表示リストの状態の番号を通して角丸のクリップを判定し、描画と同じ距離の式で角まで判定する（§5.0「層・クリップ・変換・`DrawingContext` の API」、R4c の Grill。`HitTestList` は行 R4e で作る）。
  - 自前のタイトルバーの窓（行 TB1）では、OS の当たり判定の問い（`WM_NCHITTEST`）にも、同じ一覧と同じ当たりの規則で答える。当たったノードから根へ歩き、領域の印（`WindowControlArea`）を探す（§6.0.2「当たり判定」）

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
    // P02d5。.StateGroup の鍵と、この印で解けるグループの見た目を持つ子孫の数。鍵があれば当たりを書く（§2.13「親の状態に従う子の見た目」）
    public StateGroup? Group { get; internal set; }
    public int GroupDependents { get; internal set; }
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
- **経路:** 元のノードから木の親をたどって経路を作り、capture のフェーズは根から元へ、bubble のフェーズは元から根へ呼ぶ（§7 の DOM 方式）。経路は使い回す配列に、配送の前に作る。ハンドラがノードを外しても、外されたノードは `TryGet` で飛ばす（§2.5 の「ソフトな文脈」）。配送の後にそのノードを使う処理（ホバーとカーソル、スクロールする箱のドラッグ、D&D のドロップ先）も、使う前に生きているかを確かめ、外されていれば無いものとして続ける（Issue #1169）。`StopPropagation` の後は、同じフェーズの残りも、bubble も呼ばない（GPUI の `gpui/src/window.rs` 5930〜5980 行目で、Capture の中で止めると Bubble も飛ぶ。Avalonia は `Handled` で、`handledEventsToo` のハンドラだけは呼ぶ、`Avalonia.Base/Interactivity/EventRoute.cs` 158〜160 行目）。Flutter は葉から根へ呼ぶだけで、止める仕組みを持たない（`gestures/binding.dart` 497〜534 行目）
- **ハンドラの例外:** ハンドラが投げた例外は `ErrorReporting` に出どころ `Input` で渡し（§2.2.2「未処理の例外の行き先」）、経路の次のハンドラへ続ける（§2.2 の Effect と同じ）。ウィンドウ手続きの外へは出さない（§2.11.1）。Flutter は例外を `FlutterError.reportError` で報告して次の項目へ続ける（`gestures/binding.dart` 506〜533 行目の `dispatchEvent`）
- **キャプチャ:** どのボタンでも、キャプチャが無いときに押したら、当たったノードへ暗黙にキャプチャし、`IPointerPlatform.Capture` を呼ぶ。キャプチャ中の Move・Down・Up は、当たりによらず、キャプチャしたノードを元に経路を作る。Wheel は、キャプチャ中も当たったノードから配る（§3.4.1「スクロールする箱」、V2 の Grill）。すべてのボタンを離した Up を配った後に放す。CaptureLost では、キャプチャしたノードに Cancel を経路で配って放し、Pressed を下ろし、Click を取り消す。キャプチャしたノードが外されていたら、黙って放す。§7 の「キャプチャはモーダル境界より優先する」は、この経路で満たす
  - Avalonia はどのボタンでも押したときに暗黙に取り、Move・Up をキャプチャした要素に送る（`Avalonia.Base/Input/MouseDevice.cs` 144〜148・183・207 行目）。Win32 の `SetCapture` も取る（`Windows/Avalonia.Win32/Input/WindowsMouseDevice.cs` 36〜45 行目）
  - Flutter は Down のヒットテストの結果を Up まで使い回し（`gestures/binding.dart` 363〜376・437〜444 行目）、`SetCapture` は左ボタンだけで取る（`flutter_window.cc` 738〜745 行目）
  - GPUI は経路を持たず、すべてのリスナーにすべてのイベントを送る。`capture_pointer` で取ると、そのヒットボックスは常に hover 扱いになる（`gpui/src/window.rs` 784〜804・3366〜3384 行目）
  - 明示のキャプチャの API は、行 DD1 で `PointerEvent.Capture` として入れる（下の「ドラッグ＆ドロップ」の「明示のキャプチャ」）
- **最後の移動と違う位置で離した時（Issue #2279）:** Up の位置が、そのポインタの最後の位置と違う時は、Up の前に、その位置への Move を 1 回配る（導いた）。Move の `Buttons` は、離す前に押していたボタンである。クリックの数は、OS の Move と同じ 0 である。筆圧は、離す前の最後の値である（Up の筆圧は 0 で、ボタンを押したまま筆圧が無い Move になるため）。キャプチャを失って取り消した押下では、離しても Move を作らない（押下はもう終わっている）。部品は最後の Move の結果でドラッグを終えるので、移動が 1 つ抜けると、離した所の手前で終わるためである。結果は、OS がその Move を送ってきた時と同じになる（閾値を超えていればドラッグが始まり、タッチは 18 論理画素を超えれば Click を配らない）。ただし、離した時の Move では、アプリ内のドラッグを OS のドラッグへ渡さない（ボタンはもう上がっている）
  - Flutter も Up の前に Move を作る（flutter/flutter `6407ed4a` の `engine/src/flutter/lib/ui/window/pointer_data_packet_converter.cc` 253〜262 行目）
  - Avalonia は作らない（AvaloniaUI/Avalonia `8fda205b` の `Avalonia.Base/Input/MouseDevice.cs` 235〜264 行目。`Avalonia.Controls/Slider.cs` 358〜361 行目の `TrackReleased` は、離した位置を読まずにドラッグを終える）
  - GPUI も作らない（zed-industries/gpui `ae352876` の `crates/gpui/src/window.rs` 6605〜6609 行目。離した位置を今の位置として覚え、MouseUp だけを配る）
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

**タッチとペン（I1 の Grill でオーナーが決定、Issue #384）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter の Windows の組み込みは `engine/src/flutter/shell/platform/windows/` から、Flutter の枠組みは `packages/flutter/lib/src/` から、Avalonia の Win32 の層は `src/Windows/Avalonia.Win32/` から、Avalonia の入力は `src/Avalonia.Base/Input/` から、GPUI の Windows の層は `crates/gpui_windows/src/` から書く。実装は 3 つに分け、この順に入れる。I1a は `WM_POINTER`・複数のポインタ・ペンの値・タッチのタップ、I1b はタッチのドラッグでのスクロールと慣性、I1c は DirectManipulation で受けるタッチパッドのパンと慣性である。複数の指のジェスチャー（ピンチ・長押し・DirectManipulation の拡大）は、この統一したポインタの上に、行 I2 で組む（§8.10。形は下の「ジェスチャー」）。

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
- **タッチとペンのドラッグ（I1b）:** タッチとペンのドラッグが閾値（18 論理画素）を超えたら、スクロールする箱を動かす。マウスのドラッグでは動かさない。動かすのは、ドラッグの向きに範囲を持つ、最も内側のスクロールする箱で、範囲の端に着いても外の箱へは渡さない。スクロールに変わったら、押したノードに Cancel を送って Click を出さず、キャプチャはスクロールする箱が取る。離したときの速さで慣性をつけて流す。慣性は Flutter の `ClampingScrollSimulation` の式で、最小の速さ 50、最大 8,000 論理画素毎秒である。細部は次のとおりで、I1b の Grill（Issue #392）で決めた。スワイプする Stack（§13.1「中身のタッチのスワイプ」、行 B5）も同じ道でドラッグを取る。横の $|\Delta x|$ だけで測り、離した時はスナップの箱と同じばねで隣のページか元の場所へ動かす
  - **スクロールに変わる時:** タッチかペンが押している間の Move を、いつものように経路で配る。bubble が、まだドラッグを持たないスクロールする箱に着いたら、箱は、押した点からの動きを自分のスクロールの軸に沿って測る。縦の箱は $|\Delta y|$、横の箱は $|\Delta x|$、両方の軸の箱は直線の距離である。両方の軸の箱も 18 にする。Flutter の両軸のドラッグ（`PanGestureRecognizer`）は `kPanSlop` の 36 で判定するが（`gestures/monodrag.dart` 1058・1090 行目、`gestures/events.dart` 2566〜2576 行目、`constants.dart` 76 行目）、XylemUI は、タップの閾値（18）と、スクロールに変わる閾値を揃える。それが 18 を超え、その向きにまだ動ける範囲があれば、箱がドラッグを取る。ホイールやキーと同じく、箱のハンドラの後で決め（§3.4.1・K1b）、内側の箱から先に決める。中のノードのハンドラが、その Move を `StopPropagation` で止めたら、箱には着かないので、スクロールに変わらない。スライダーや描く面は、こうして自分でドラッグを取る。マウスの Move では決めない
  - **動き始める位置:** 閾値を越えた点から動かし始める。それまでの 18 は動かさない。その後の Move は、前の Move からの差だけ位置を変える。位置は範囲の中に切る
  - **複数の指:** 同じ箱を 2 本以上でドラッグしているときは、最後に下りた指の動きだけで動かす。その指が離れたら、残りの指のうち最初に下りたものに移る
  - **離したときの速さ:** ドラッグしている指の Down と Move ごとに、論理画素の位置と `PointerInput.Timestamp` を 1 点として覚える。途中の点（`GetIntermediatePoints()`）は入れない。離したとき、最も新しい点から古い方へ、20 点まで、最も新しい点から 100 ms 以内で、点と点の間が 40 ms 以内のものを集める。3 点以上あれば、時刻に対する位置へ 2 次の多項式を最小二乗で当てはめ、1 次の係数を速さとする。3 点に足りなければ速さは 0 である。最後の点から 40 ms 以上たって離したときも 0 である。Flutter の `VelocityTracker` と同じである
  - **流す条件:** 軸の速さを $v$ として、$|v| > 50$ で、速さを集めた点の最初から最後までの軸の動きが 18 を超えたときだけ流す。$v$ は $\pm 8000$ に切る。$|v|$ が許容値 $1 / (0.05 \cdot s)$（$s$ は窓の倍率）より小さいとき、$v$ の向きの端にすでに着いているときは流さない。スナップを付けた箱（§3.4.1「スナップ」）は流さず、この条件を満たせば速さの向きの次の境目へ、満たさなければ近い方の境目へ、ばねで動く（行 B4 の実装の 3 つ目の問い 54・55）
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
    - 構成の `SCALING` は、行 I2 で足した（下の「ジェスチャー」の「タッチパッドのピンチ」）。`RAILS_X`・`RAILS_Y`（GPUI と Chromium は付ける）は付けない。両方の軸の箱は、I1b と同じくベクトルで動かすためである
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

**ジェスチャー（I2 の Grill でオーナーが決定、Issue #1803）:** Flutter 3.47.8、Avalonia 12.1.4（`.repos/avalonia12`）、GTK 4.18.6、WinUI（`.repos/microsoft-ui-xaml`）を読んで決めた。Flutter は `packages/flutter/lib/src/` と `engine/src/flutter/shell/platform/windows/` から引く。Avalonia は `src/Avalonia.Base/Input/` と `src/Avalonia.Controls/` から、GTK は `gtk/` から引く。WinUI は `dxaml/xcp/` と `controls/dev/` から引く。長押し、2 本の指のピンチ（回す角度を含む）、タッチパッドのピンチ（DirectManipulation の拡大）を、上の「タッチとペン」の統一したポインタの上に組み、スクロールする箱の拡大に使う。オーナーが決めたのは次の 31 個である（Issue #1803、PR #1817、PR #1917 の答え。2026-12-23 から 2026-12-26）。この段落で、決定と書かずに「提案（オーナーの確認待ち）」と書いたものは、オーナーに聞いていない。

1. 2 本の指で触った時は、スクロールと拡大のうち、閾値を先に超えた方にする
2. 拡大は、スクロールする箱の設定にする。既定は切である
3. 長押しはタッチとペンだけで、マウスでは出さない
4. タッチパッドのピンチと画面のピンチは、同じイベントで届ける。どちらかは `PointerType` で分かる
5. タッチやペンの長押しで、右クリックのメニュー（`ContextMenu`）を開く
6. 拡大できる箱の上のホイールは、Ctrl を押している時だけ拡大し、ほかはスクロールする
7. 長押しが成立した後に指が動いたら、離すまで動きを知らせ続ける
8. ピンチのイベントは、回した角度も持つ。スクロールする箱は回らない
9. アプリは、拡大を箱に `.Zoom(下限, 上限)` で付ける。倍率は箱の状態（`ScrollState`）から読み、変える
10. 拡大は、キーボード（Ctrl+プラス・Ctrl+マイナス・Ctrl+0）でも操作できるようにする
11. 読み上げソフトから直接拡大する操作（UIA の Zoom）は、上流の AccessKit に拡大が入るのを待つ。XylemUI で AccessKit を直して同梱しない。キーの操作は I2 で入れた（PR #1917）
12. 拡大できる箱をスクロールしている途中で 2 本目の指が下りたら、ピンチを始め、移動と拡大を一緒に行う。ピンチの間、中身は指の中心に付いて動く。決定 1 の「先に超えた方」は、操作の始まりだけに使う
13. ドラッグもメニューもある物を長押しした時は、500 ms でドラッグを始め、動かないままさらに 500 ms たったらメニューを開く
14. 指を離した後も、拡大は勢いで少し続く
15. Ctrl+プラスと Ctrl+マイナスは、決まった段の表で倍率を上げ下げする
16. 右クリックのメニューと Tooltip の両方が付いた物を指で長押しした時は、メニューだけを開く（[#1817 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1817#issuecomment-8014252686)、2026-12-23）
17. HoldButton が、右クリックのメニューの付いた領域の中にある時、指で押し続けたらボタンを優先する（[#1817 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1817#issuecomment-8014253274)、2026-12-23）
18. 縮めて中身が箱より小さくなった時は、中身を真ん中に置く（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8022519674)、2026-12-24）
19. アプリの `ZoomTo` は、動きを付けずに、すぐ倍率を変える（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8022520784)、2026-12-24）
20. ピンチの途中で指が 1 本になったら、ピンチを終え、残った指でそのままスクロールを続ける（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8066836260)、2026-12-25）
21. ピンチを離した後は、倍率だけを勢いで流し、スクロールの位置は流さない（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8066836854)、2026-12-25）
22. 倍率が段と段の間にある時、Ctrl+プラスはすぐ上の段へ、Ctrl+マイナスはすぐ下の段へ動かす（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8066837250)、2026-12-25）
23. Ctrl とホイールは、回した量に合わせて倍率を変える。Flutter の式で、1 目盛り（100 論理画素）でおよそ 1.65 倍である（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069080129)、2026-12-25）
24. キーでの拡大は、動きを付けずに、すぐ次の段へ変える（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069080481)、2026-12-25）
25. 見える行だけを作る一覧（`VirtualFor`）の箱には、`.Zoom` を付けられない（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069080869)、2026-12-25）
26. 縦か横の一方だけスクロールする箱でも、拡大した中身がもう一方にはみ出たら、その向きにも動かせる（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069081239)、2026-12-25）
27. 表のいちばん上の段より上で拡大する時は箱の上限へ、いちばん下の段より下で縮める時は箱の下限へ動かす（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069098349)、2026-12-25）

```csharp
// PointerEventKind に足す（公開）
LongPress,      // タッチかペンの押下が、18 論理画素を超えて動かずに 500 ms 続いた。Position は押した点
LongPressMove,  // 長押しの後の動き。LongPressOffset は押した点からのずれ
LongPressEnd,   // 長押しの後に離した。LongPressOffset は離した点のずれ
PinchStart,     // 2 本の指かタッチパッドのピンチが閾値を超えた。Position は指の中心
PinchUpdate,    // PinchScale と PinchRotation は PinchStart からの累計
PinchEnd,       // 指が 1 本以下になったか、タッチパッドから離れた

// PointerEvent に足す（公開）。どれも今の Delta の欄を読む（下の「欄を足さない」）
public Vector2 LongPressOffset { get; }   // LongPressMove・LongPressEnd のときだけ。ほかは 0
public float PinchScale { get; }          // PinchStart・PinchUpdate・PinchEnd のときだけ。ほかは 1
public float PinchRotation { get; }       // 度。時計回りが正。ピンチのときだけ。ほかは 0

// Element の修飾子（公開）。スクロールする箱に付ける
public static Element Zoom(this Element element, float minimum, float maximum);

// ScrollState に足す（公開）
public IReadOnlySignal<float> ZoomFactor { get; }          // 今の倍率。Zoom の無い箱では 1
public void ZoomTo(float factor, Vector2? center = null);  // 下限と上限に切る。center は箱の中の論理画素。null なら箱の中心

// PointerInputKind に足す（internal）。タッチパッドのピンチだけが使う。画面のピンチは Core が指の入力から認める
PinchStart, PinchUpdate, PinchEnd,
```

- **名前:** 長押しの名前（`LongPress`・`LongPressMove`・`LongPressEnd`・`LongPressOffset`）は、オーナーが決めた（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8017902404)、2026-12-24。Flutter 3.50.4 の `gesture_detector.dart` 559・585・615 行目の `onLongPress`・`onLongPressMoveUpdate`・`onLongPressEnd` と同じ組）。ほかのイベント・欄・修飾子・命令の名前は、提案（オーナーの確認待ち）である。`.Zoom(下限, 上限)` の形と、倍率を `ScrollState` が持つことは決定 9 である
- **長押し（決定 3・5・7）:** 認め方は、DD1 のドラッグ元の長押しと同じ数にする（`WindowInput.DragDrop.cs` 16〜17 行目の 500 ms）
  - タッチかペンで押し、18 論理画素（I1b の閾値）を超えて動かずに 500 ms たったら、押したノードへ LongPress を capture と bubble で配る。Flutter の `kLongPressTimeout` は 500 ms である（`gestures/constants.dart` 29 行目）。マウスでは出さない。Avalonia の `IsHoldWithMouseEnabled` の既定は false である（`InputElement.Gestures.cs` 20 行目）
  - 長押しを待つのは、押したノードかその祖先に、LongPress・LongPressMove・LongPressEnd のどれかのハンドラがある時だけである（`ContextMenu` も LongPress のハンドラを付ける）。どれも無い押下は長押しにならず、500 ms より長く押してから離しても、今のとおり Click を出す。Flutter のタップの認識器は、押している時間に上限を持たない（`gestures/tap.dart` 212 行目の `kPressTimeout` は TapDown を送るまでの時間で、Up は 378〜385 行目で、アリーナに勝っていれば時間によらず送る）。タップが負けるのは、長押しの認識器が期限で勝った時だけである（`gestures/long_press.dart` 641〜646 行目）。長押しの認識器は、`onLongPress` などを渡したウィジェットだけがアリーナに入れる
  - 長押しが成立した押下は、Click を出さない。18 を超えて動いた押下は長押しにならず、I1b のとおりスクロールする箱がドラッグを取りうる
  - 成立した後の動きは、指を離すまで LongPressMove で配る。動ける距離に上限は付けない。配る先は、LongPress を受けたノードである。Flutter は、成立の後の動きを `onLongPressMoveUpdate` で送り（`gestures/long_press.dart` 682〜684・783〜795 行目）、既定では動ける距離に上限が無い（268〜272 行目）。Avalonia は、Holding の後に 4 px を超えて動くと Canceled を出す（`Gestures.cs` 160〜182 行目）。GTK は、ドラッグの閾値を超えると長押しを終える（`gtkgesturelongpress.c` 167〜177 行目）
  - 離したら LongPressEnd を配る。capture を失ったら、今の Cancel を配る
  - 長押しの後の動きは、ふつうの Move としても配る（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8017899618) でオーナーが決定、2026-12-24）。今の Move のハンドラ（ドラッグ元の動きなど）が、そのまま動くためである
- **長押しで開くメニュー（決定 5・13）:** `ContextMenu` を付けたノードは、タッチかペンの LongPress で、押した点にメニューを開く。今は、右ボタンの Up と、Shift+F10 とアプリケーションキーで開く（`Menu.cs` 155〜174 行目）
  - WinUI は、Holding の Started で `ContextRequested` を出す（`InputServices.cpp` 2431〜2459 行目）。ドラッグできる物とパンできる物の上では、500 ms のタイマーの後に出す（`ContextMenuProcessor.cpp` 21・78〜111 行目）。右タップで出すのはマウスとペンだけである（`InputServices.cpp` 2473〜2479 行目）。Avalonia の `Control` は、マウスの右ボタンの Up とキーでだけ開く（`Control.cs` 467〜478 行目）
  - ドラッグ元（DD1）の上では、500 ms でドラッグが始まる今の動きを変えない。ドラッグ元に `ContextMenu` も付いている時は、ドラッグを始めた後、指が 18 を超えて動かずにさらに 500 ms たったら、ドラッグを取り消してメニューを開く（決定 13）。WinUI の待ち方に合わせる
  - **今ある押し続けの部品との関係:** Tooltip（§13.1、タッチとペンの 500 ms で出す）と HoldButton（§13.1、既定 3000 ms）は、自分のタイマーで数え、LongPress は使わない。Tooltip は、HoldButton の上の押下では待たない（`Tooltip.cs` 252 行目）
    - Tooltip だけのノードでは、今のまま、500 ms で Tooltip が出て、離すと Click も出す（ほかに LongPress のハンドラが無いので、上のとおり長押しにならない）
    - Tooltip と `ContextMenu` の両方がかかる押下では（[#1817 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1817#issuecomment-8014252686) でオーナーが決定）、500 ms でメニューを開き、Tooltip は出さない。メニューは窓のキャプチャを取り、押下を受けていたノードに Cancel が届く。Tooltip は Cancel で隠れる（§13.1「フォーカスとタッチ」）。WinUI も、持ち主の PointerCaptureLost と PointerCanceled で Tooltip を閉じる（`ToolTipService_Partial.cpp` 186〜201 行目）。Flutter では、長押しの認識器どうしがアリーナで競い、先に期限が来た 1 つだけが勝つ（`long_press.dart` 641〜646 行目、`material/tooltip.dart` の `RawTooltip` は `widgets/raw_tooltip.dart` 643〜650 行目で自分の認識器を入れる）
    - HoldButton は（[#1817 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1817#issuecomment-8014253274) でオーナーが決定）、LongPress を bubble で止める（`StopPropagation`）。HoldButton を中に持つノードに `ContextMenu` があっても、HoldButton の上の押下では 500 ms でメニューを開かず、3000 ms まで押し続けを数える。HoldButton は押し続けること自体が操作なので、途中でメニューが開くと働かせられない。Flutter のアリーナでも、内側のウィジェットの認識器が先に入り、先に期限が来て勝つ。押下は、ヒットテストの経路の順に配られ（`gestures/binding.dart` 506〜508 行目）、経路の最初は最も内側である（`gestures/hit_test.dart` 144 行目）
  - 長押しでメニューを開いた指は、項目の上へ滑らせて離しても、項目を選ばない（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8017900944) でオーナーが決定、2026-12-24）。開いた時の指の Up は、項目の Click にしない。ここから導いて、メニューを開いた長押しは、その後の LongPressMove と LongPressEnd も配らない。指はメニューの上に移っているので、押したノードの長押しは、メニューを開いた時に終わっている
- **ピンチと、スクロールとの取り合い（決定 1・4・8・12・20）:** 画面のピンチは、Core がタッチの入力から認める。Flutter のスケールの認識器と同じ量を使う
  - 指の中心は、押しているタッチの位置の平均である。広がりは、各指の中心からの距離の平均である。Flutter は、広がりの変化が `kScaleSlop`（18、`constants.dart` 80 行目）を超えたか、中心の動きが閾値を超えたか、倍率が 1.05 を超えたかで決める（`scale.dart` 743〜749 行目）
  - 2 本目の指が下りた時、どちらの閾値もまだ超えていなければ、先に超えた方にする（決定 1。操作の始まりだけに使う）。広がりの変化が 18 を超えたか、倍率が 1.05 を超えたら、ピンチにする。中心が 18（I1b の閾値）を超えて動いたら、今のスクロールにする
  - 1 本の指でスクロールが始まった後に 2 本目の指が下りたら、拡大できる箱ではピンチを始める（決定 12）。それまでのスクロールの位置は、そのまま引き継ぐ。拡大できない箱では、I1b の「複数の指」のとおり、スクロールに加わる。Flutter の認識器は、指が増えると始まりの中心と広がりを今の値にし（`scale.dart` 557〜562・591〜592・677〜680 行目）、操作を終えて同じイベントで始め直す（695 行目から、755〜758 行目）。`InteractiveViewer` は、最初はパンと見た操作も、後で拡大に見直す（`interactive_viewer.dart` 733〜737 行目）。Chromium は、続いているスクロールの中でピンチを始め、スクロールの更新も続ける（main の c0255adc の `ui/events/gesture_detection/gesture_provider.cc` 278〜284 行目。ScrollEnd はピンチも終える、265〜272 行目）。WinUI の `ScrollPresenter` は、1 つの `VisualInteractionSource` に位置と拡大を両方入れる（`ScrollPresenter.cpp` 2350〜2358・2709〜2739 行目）
  - 決定 1・4 から導いた（Flutter のスケールの認識器と同じ量を使う）: 指が増えたり減ったりしたら、Flutter と同じく、始まりの中心・広がり・線を今の値にして倍率と角度を数え直す。PinchEnd と PinchStart は配り直さず、PinchScale と PinchRotation は前の累計に続けて積む
  - 指が 1 本になったらピンチを終え、残った指でそのままスクロールを続ける（決定 20、[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8066836260) でオーナーが決定、2026-12-25）
  - 決定 1 から導いた（先に越えた閾値で決める。Flutter のアリーナと同じ）: 長押しを待っている間に 2 本目の指が下りても、それだけでは長押しを取り消さない。ピンチが始まった時に取り消す。Flutter の長押しの認識器は最初の指だけを見て（`gestures/recognizer.dart` 721〜741 行目）、スケールの認識器が受け入れた時に、その指のアリーナを取られて負ける（`scale.dart` 748〜749 行目、`recognizer.dart` 464〜470 行目）
  - 決定 28（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8073069895)、2026-12-26）: 閾値を超えても、配る先とその祖先に、ピンチのイベント（PinchStart・PinchUpdate・PinchEnd）のハンドラも、拡大できる箱も無い時は、ピンチを始めない。それぞれの指は、自分の押下のまま続く。2 つのボタンを 2 本の指で押した時と同じである。長押しと同じ待ち方で、Flutter のスケールの認識器も、コールバックを渡したウィジェットにだけある
  - 提案（オーナーの確認待ち）: ピンチを配る先は、両方の指のヒットテストの結果に共通する、いちばん深い祖先である。ピンチが始まったら、その指の押下を受けていたノードに Cancel を配る（I1b のドラッグがスクロールに変わる時と同じ）
  - 倍率は、PinchStart の時の広がりに対する今の広がりの比である。角度は、最初に下りた 2 本の指を結ぶ線の、PinchStart の時からの回転である（Flutter の `scale.dart` 487〜510 行目）。提案（オーナーの確認待ち）: 角度は度で、時計回りを正にする（ペンの傾きとひねりも度である）。Avalonia の `PinchEventArgs` も角度とその差を持つ（`PinchGestureRecognizer.cs` 43〜46 行目）。GTK には `GtkGestureRotate` がある（`gtkgesturerotate.c` 22〜27 行目）
  - スクロールする箱は、角度を使わない（決定 8）。Flutter の `InteractiveViewer` も回さない
- **タッチパッドのピンチ（決定 4・12）:** I1c の DirectManipulation の構成に `SCALING` を足す。Flutter は構成に入れる（`direct_manipulation.cc` 188〜193 行目）
  - 倍率は、中身の変換の 1 番目の値を、RUNNING になった時の値で割ったものにする（Flutter の 145 行目）。Windows のタッチパッドに回す角度は無く、角度は 0 である。Flutter も 0 を渡す（153〜154 行目）
  - 始まりは、画面のピンチと同じ規則で決める（決定 1）。倍率が 1.05 を超えたら PinchStart を配る。パンの累計が先に 18 を超えて箱がパンを取った後でも、拡大できる箱の上なら、倍率が 1.05 を超えた時にピンチを始める（決定 12）
  - ピンチの間は、パンを PanUpdate として配らず、PinchUpdate の位置を動かす。位置は、PinchStart の時のカーソルの位置に、そこからのパンの累計を足したもの（物理画素）である。中身は、画面のピンチと同じく、この位置に付いて動く。Flutter の組み込みも、パンと倍率を 1 回の更新で一緒に送る（`direct_manipulation.cc` 145〜154 行目）。`PointerId` はパンと同じく取って返す
  - DirectManipulation の無い窓は、OS が送る Ctrl 付きのホイールとして受け、決定 6 の Ctrl のホイールになる
  - パンを箱が取っていない時も、ピンチを始める。拡大できる箱が無ければ倍率は変わらず、ピンチのイベントだけを配る（決定 4）。配る先は、パンの始まりの位置で当てたノードである（パンと同じ。決定 4 から導いた）。パンを拡大できない箱が先に取っていた時は、ピンチのイベントを配らず、PinchUpdate の位置の動きをパンとして、その箱のスクロールを続ける。画面のピンチで、中心が先に動いた時と同じである（決定 1 から導いた）
  - 決定 31（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8082194813)、2026-12-26。画面の指を優先する）: 画面のピンチが始まりうる間（2 本の指が押している間）は、タッチパッドのピンチを始めず、パンのままにする。タッチパッドのピンチの間に下りた指は、ピンチに加わらない。ピンチは窓に 1 つである
  - 上の「タッチパッドのパンと慣性（I1c）」から導いた（「RUNNING から離れたら、PanEnd を配る」と、「`PointerId` は PanStart で取り、PanEnd で返す」）: PinchEnd の後にも PanEnd を配る。PanStart と組にして、パンのハンドラが終わりを受けられるようにするためである
  - タッチパッドのパンの始まり（PanStart）は、その位置の箱の倍率の流れ（決定 14）も止める。タッチの押下と同じである（Flutter の `_onScaleStart`、`interactive_viewer.dart` 712 行目）
- **欄を足さない:** `PointerInput` と `PointerEvent` に欄を足さない。タッチパッドのピンチの累計の倍率と角度は、`PointerInput.Delta`（X が倍率、Y が角度）に入れる。1 つの入力は Wheel・PanUpdate・PinchUpdate のどれか 1 つなので、量が同時に要ることはない（I1c の Q13 と同じ理由。欄を足すと 72 バイトになり、NativeAOT のコピーが Memmove の呼び出しになる。`docs/benchmarks/i1a-touch-pen.md`）。DirectManipulation の 1 回の更新が倍率と平行移動を両方変えても、ピンチの間は平行移動を PinchUpdate の位置（`X`・`Y`）に入れるので、1 つの入力で足りる。`PointerEvent` も、`LongPressOffset`・`PinchScale`・`PinchRotation` を、今の `PanDelta` と同じく `Delta` の 1 つの欄から種類で読み分ける。画面のピンチは Core が指の入力から作るので、Platform の入力の形は変わらない
- **箱の拡大（決定 2・9・12・14・18・19・21・25・26）:** `.Zoom(minimum, maximum)` を付けたスクロールする箱だけが拡大する。付けない箱は、今のまま拡大しない。WinUI の `ScrollView` は `ZoomMode`・`MinZoomFactor`・`MaxZoomFactor` を持ち（`ScrollView.idl` 64〜73 行目）、既定は Disabled・0.1・10 である（`ScrollView.h` 40・44・45 行目）。命令は `ZoomTo` と `ZoomBy` である（`ScrollView.cpp` 295〜346 行目）
  - 決定（[PR #1917 のコメント 8111137326](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8111137326)）: `minimum` が 0 以下、どちらかが有限の数でない、`minimum` が `maximum` より大きい時は `ArgumentOutOfRangeException` を投げる。倍率の始まりは 1 を範囲に切った値である
  - 中身の layout は倍率 1 のまま変えない（§3.4.1 の「位置は描画とヒットテストでの平行移動」から導いた。スクロールの位置と同じく、描く段とヒットテストの変換で、layout の印を付けない）。箱は中身に倍率の変換（今の `Transform` の修飾子と同じ描き方）を掛け、スクロールの範囲は中身の大きさに倍率を掛けた大きさにする。スクロールの位置は、拡大した後の論理画素で持つ。WinUI も、拡大した後の大きさで位置を数える（`ScrollPresenterAutomationPeer.cpp` 294 行目の `GetZoomedExtentWidth`）。ヒットテストは変換を逆にたどる
  - 縮めて中身が箱より小さくなった軸では、中身を箱の真ん中に置く（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8022519674) でオーナーが決定、2026-12-24）。WinUI も、中身の既定の揃え（Stretch）では、拡大した中身が箱より小さい時に真ん中に置く（`controls/dev/ScrollPresenter/ScrollPresenter.cpp` 1403〜1419 行目、1410 行目のコメント）
  - 決定 29（[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8073069549)、2026-12-26）: 倍率 1 でもう箱より小さい中身は、箱の真ん中ではなく、倍率 1 の時に中身があった所の真ん中へ縮める。真ん中は $\max(0, (\min(\text{箱}, \text{中身}) - \text{中身} \times Z) / 2)$ だけずらした所で、倍率 1 では layout が置いた所と同じになり、1 を下回った時に中身が飛ばない。もう 1 つの案は、どの中身も箱の真ん中に置く形で、こちらは 1 を下回った時に中身が箱の真ん中へ飛ぶ
  - `ZoomTo` は、動きを付けずに、すぐ倍率を変える（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8022520784) でオーナーが決定、2026-12-24）。今の `ScrollTo` と同じである。WinUI の `ZoomTo` は、既定で動きを付ける（`ScrollingZoomOptions.h` 21 行目の `Auto`）
  - 仮想化した一覧（`VirtualFor`）と `.Zoom` は、同じ箱に付けられない（決定 25、[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069080869)）。拡大する箱に一覧を入れる時も、一覧の箱を拡大する時も、`NotSupportedException` を投げる。一覧は、倍率 1 の見えている範囲に合わせて行を作るので、縮めると箱の下が空く。拡大した大きさで行を作る形は、Flutter の `InteractiveViewer.builder` が見えている範囲を受け取って中身を作る形（`widgets/interactive_viewer.dart` 36・107〜113 行目）に近いが、行の高さの見積もり・固定する行・読み上げの範囲も倍率で数え直す必要があるので、入れない
  - 縦か横の一方だけスクロールする箱でも、倍率が 1 でない間に拡大した中身がもう一方の向きにはみ出たら、その向きにも、ふつうのホイール・指・キー・ピンチ・Ctrl のホイールで動かせる（決定 26、[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069081239)）。倍率 1 では、今のとおりスクロールする向きだけを動かす
  - 内部の選択（アプリから見える違いは無い）。オーナーに聞いた決定ではない: 中身の点と画面の点の変換は、UiTree の 1 つの関数（`ContentTransformOf`・`ScrolledPoint`）にまとめ、描画・ヒットテスト・窓の中の箱（`WindowBoxOf`）・固定した子・フォーカスを見える所へ動かす処理・読み上げの木が同じ関数を使う。倍率は `ScrollState` が持ち、スクロールの範囲は $\max(0, \text{中身} \times Z - \text{箱})$ である。倍率が 1 の箱は、今と同じ平行移動だけを積む
  - 決定 30（[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8082194813)、2026-12-26）: ピンチ・Ctrl のホイール・キー・`ZoomTo` で位置が動いた時、`Scrolled` は今の `ScrollSource` の値で知らせ、値を足さない。ピンチは `Pan`、Ctrl のホイールは `Wheel`、キーは `Key`、`ZoomTo` は `App` である。WinUI も、スクロールと拡大を 1 つの `ViewChanged` で知らせる（`controls/dev/ScrollView/ScrollView.idl` 128 行目）
  - ピンチの間は、PinchStart の時に指の中心の下にあった中身の点が、今の指の中心（`Position`）の下に来るように、倍率とスクロールの位置を変える。指の中心が動けば、中身もそれに付いて動く（決定 12）。Flutter の `InteractiveViewer` と同じである（`interactive_viewer.dart` 757〜771 行目）。倍率は下限と上限に切り、位置は範囲に切る。端に着いたら、その時の中心の下の点を新しい基準にする（771 行目までと同じ）。端を越えて跳ね返らない（I1b の流れと同じ）
  - 指を離した後は、倍率を勢いで少し続ける（決定 14）。Flutter の `InteractiveViewer` は、離した時の倍率の速さが 0.1 以上なら、摩擦の式（係数は `_kDrag` の 0.0000135 に `scaleFactor` の 200 を掛けた値、速さは 1/10）で倍率を流し、最後の指の中心を基準にする（`interactive_viewer.dart` 392・855〜876・1003〜1006・1209〜1211 行目）
  - 決定 14 から導いた: 倍率の流し方は、この Flutter の数と式を写す。摩擦の式（`FrictionSimulation`）は、実装の PR で `physics/friction_simulation.dart` を読んで写す
  - ピンチを離した後のスクロールの位置は流さない（決定 21、[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8066836854) でオーナーが決定、2026-12-25）。Flutter の拡大の終わりも、位置を流さない
  - 中の文字は、変換の拡大率の大きさでアトラスに描き直すので、ぼけない（§5.0 の「変換の中のグリフ」）。拡大率が毎フレーム変わる間は、フレームごとに新しいグリフを描く。その費用は下の「測ること」で測る
- **Ctrl のホイール（決定 6・23）:** 拡大できる箱の上で、Ctrl を押しながらのホイールは、ポインタの下の点を中心に拡大する。ほかのホイールは、今のままスクロールする。WinUI は、ホイールで拡大するかを `ZoomMode` に従わせる（`ScrollPresenter.cpp` 2773 行目。Ctrl を見るのは OS の `InteractionTracker` の中で、ソースは読めない）。Flutter の `InteractiveViewer` は、Ctrl が無くてもホイールの縦の量をそのまま拡大に使う（`interactive_viewer.dart` 930〜936 行目）
  - 倍率の変化は、回した量に合わせ（決定 23、[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069080129)）、Flutter と同じ $e^{-\Delta y / 200}$ にする（$\Delta y$ はホイールの縦の量、論理画素。200 は `kDefaultMouseScrollToScaleFactor`、`scale.dart` 24 行目）
  - Ctrl のホイールは、動きを付けずに、1 回ごとにすぐ倍率を変える（Flutter の `InteractiveViewer` も、ホイールの 1 回ごとにその場で変える。`interactive_viewer.dart` 936〜954 行目）
  - Ctrl のホイールは、経路でいちばん内側の、拡大できる箱が取る（入れ子のスクロールする箱で、内側の箱から先にホイールを取る今の形、§3.4.1 の「軸ごとに渡す」から導いた）。Flutter のホイールの取り合いは、最初に名乗った物（いちばん内側）が取る（`gestures/pointer_signal_resolver.dart` 86〜90 行目）
  - 拡大できる箱が経路に無ければ、Ctrl が無い時と同じ、今のホイールとしてスクロールする（[#1817 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1817#issuecomment-8014611386) でオーナーが決定）。Avalonia 12.1.4 の `ScrollContentPresenter.cs` 764〜766 行目も、ホイールで見る修飾キーは Shift だけである
- **キーボード（決定 10・15・22・24・27）:** フォーカスが拡大できる箱の中にある時、Ctrl+プラスで拡大し、Ctrl+マイナスで縮小し、Ctrl+0 で倍率 1 に戻す。中心は箱の中心である。WinUI の `ScrollView` のキーはスクロールだけを扱い（`ScrollView.cpp` 2285〜2386 行目）、Flutter の `InteractiveViewer` にもキーの扱いは無い。キーは KM2 の既定のキーと動作の表の行にし、アプリが置き換えられるようにする
  - 1 回ごとに、決まった段の表で次の段へ上げ下げする（決定 15）。表は Chromium と同じ 0.25・1/3・0.5・2/3・0.75・0.8・0.9・1・1.1・1.25・1.5・1.75・2・2.5・3・4・5 である（`third_party/blink/common/page/page_zoom.cc` 13〜15 行目）。箱の下限と上限の外の段は使わない
  - 今の倍率が段と段の間にある時（ピンチの後など）は、上げる時はすぐ上の段へ、下げる時はすぐ下の段へ動かす（決定 22、[#1803 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1803#issuecomment-8066837250) でオーナーが決定、2026-12-25）
  - いちばん上の段より上で上げる時と、いちばん下の段より下で下げる時は、上限か下限へ動かす（決定 27、[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069098349)）。Chromium は、すぐ上かすぐ下の段へ動かし、表の端では何もしない（`components/zoom/page_zoom.cc` 92〜124 行目）
  - キーでの拡大も、動きを付けずに、すぐ次の段へ変える（決定 24、[PR #1917 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8069080481)）
  - 決定 10・15 から導いた（段の表を Chromium から写す）: 受けるキーは Chromium と同じにする。拡大は Ctrl+= とテンキーの +、縮小は Ctrl+− とテンキーの −、戻すのは Ctrl+0 とテンキーの 0 で、Ctrl+Shift+= と Ctrl+Shift+− も受ける。macOS では Ctrl の代わりに Cmd である（Chromium 320d40ac の `chrome/browser/ui/accelerator_table.cc` 105〜110・203〜205 行目）
  - 決定（[PR #1917 のコメント 8111137326](https://github.com/YUKIKEDA/XylemUI/pull/1917#issuecomment-8111137326)）: 動作の名前は `ScrollActions.ZoomIn`・`ZoomOut`・`ZoomReset` にし、文脈は箱の文脈にする。欄の中の Ctrl+プラスなど、ほかの行が先に取るキーは取らない
- **読み上げソフト（決定 11）:** UIA の Zoom（Transform のパターン）は、上流の AccessKit に拡大が入った時に出す。行 AX2 の上流待ちの一覧に足し、スクロールの操作と同じ扱いにする（§4「AX4 で足す形」、Issue #912）。同梱の AccessKit の操作の列挙（`accesskit/src/lib.rs` 289 行目から）に拡大は無く、`accesskit_windows` の `adapters/windows/src/node.rs` が出す UIA のパターンにも Transform は無い。キーは読み上げソフトを使う人も使えるので、それまでは決定 10 のキーで代わりにする
- **認識器の費用:** 長押しのタイマーは、DD1 のドラッグ元の長押しと同じく、ポインタの状態の中の 1 つを使い回す。ピンチの認識は、押しているタッチの位置を今のポインタの表から読み、割り当てない。認識器はノードごとに持たず、窓の入力（`WindowInput`）に 1 組だけ持つ
- **測ること:**
  - ポインタの入力 1 回の時間と割り当て: `benchmarks/XylemUI.E2E` の `input` の場面で、マウス・タッチ・ペンの配送を main と交互に測り、時間が変わらず、割り当てが 0 のままであることを示す（Issue #1803 の終わりの条件）
  - ピンチの間のフレーム: 文字の多い箱を拡大率を変えながら描く場面を足し、表示リストの段の時間を示す。§5.0 の `frames --scopes zoom` では、拡大率を変えない場面より約 310 µs 長かった。目標（§11）を超えたら、ピンチの間だけグリフの拡大率を段に丸める案を、数字を付けて Grill にかける
  - `PointerInput` が 64 バイトのままであることを、今の大きさのテストで確かめる
- **確かめ方:** Core は `PointerInput` を直接入れる（§12.4 の注入の入口）。時刻は偽の時計で進める。長押しの成立と取り消し（500 ms の前に 18 を超える、前に離す）、成立の後の動きと離した時、マウスで出ないこと、メニューが開くこと、ドラッグ元の上の待ち方を確かめる。ピンチは、先に超えた方が勝つこと、倍率と角度の累計、共通の祖先へ配ること、指の Cancel を確かめる。箱は、倍率の範囲、指の中心が留まること、Ctrl のホイール、3 つのキーを確かめる。Platform は、I1c の偽の viewport に倍率を返させ、PinchStart・PinchUpdate・PinchEnd の入力を確かめる。実機のタッチパッドとタッチの画面は、オーナーの機械に無いので、I1c と同じく行 G1 で確かめる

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
- **始まったとき:** ドラッグ元のノードにポインタをキャプチャし（下の「明示のキャプチャ」）、そのボタンの Click は配らない（GPUI は押した状態を消す、`div.rs` 2986 行目）。アプリに、同時に 1 つのドラッグだけを持ち（GPUI の `App.active_drag` は 1 つ、Q12）、ドラッグは窓をまたいで動ける（行 MW1。Grill の 8 巡目でオーナーが決定、Issue #914。§6.0.1「窓をまたぐドラッグ」）。ドラッグ中は、ほかのポインタの押下で新しいドラッグを始めない
- **押下を使う部品との取り合い（PR #595 のレビューでオーナーが決定）:** ドラッグ元は、左ボタンの Down を bubble で受けたときだけ、その押下を覚えて始まる距離を数える。ドラッグ元より内側のノードが Down を止めた押下からは、D&D を始めない（GPUI はドラッグ元が bubble で受けた押下だけを覚える、`gpui/src/elements/div.rs` 2959〜2966 行目）。文字の欄（§4.9）は、左ボタンの Down を止める。押下を自分の編集に使う部品だからである。ドラッグ元より外側（祖先）の部品が同じ押下で始めた操作は、D&D が始まった時点で終える。D&D はキャプチャをドラッグ元へ移すので、前にキャプチャしていたノードの経路に CaptureLost が届き、選べる領域（§4.10）はそれで選択のドラッグを終える。ドラッグ元自身も、その経路にあれば CaptureLost を受けるが、自分が始めた移しでは取り消さない。Todo のサンプルでは、項目の文字の上のドラッグは並べ替えになり、項目の中から始まる文字の選択はできない
- **像（Q6）:** `Preview` の要素を、ポップアップのどれよりも前の独立した描画ルート（§7.3）に描く。像の根はヒット領域を書かない。置き場所は、ポインタの位置から、押した点とドラッグ元の箱の左上の差を引いた所で、ポインタについていく（GPUI の `cursor_offset`、`window.rs` 3730〜3735 行目。Flutter の `childDragAnchorStrategy`）。像は中身の大きさで置く（GPUI の `AvailableSpace::min_size`）。`Preview` が無ければ像を描かない。Avalonia は像を持たず、カーソルだけである
- **ドロップ先（Q7）:** ポインタが動くたびに、像を除くヒットテストをし、当たったノードから根へたどって、`DropTarget<T>` を持ち、型が合い、Disabled でなく、`CanDrop` が true の最初のノードをドロップ先にする。3 つとも動くたびにヒットテストし（Flutter の `drag_target.dart` 903 行目、GPUI はふつうのヒットテスト）、Flutter は内側から順に聞いて最初に受けたものにする（932〜947 行目）。ドロップ先が変わったら、前のものに Leave、新しいものに Enter を配り、変わらなければ Over を配る。ドロップ先のノードには、その間、疑似状態 `DragOver` を付ける。ドロップ先が無い間は、カーソルを `NotAllowed` にする（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8096056090)。前は、始めた時のカーソルのまま。Avalonia も `StandardCursorType.No` を出す、12.1.4 の `InProcessDragSource.cs` 99〜107 行目）。ドロップ先がある間は、ドラッグ元のカーソルのままである
- **効果（Q9）:** 効果は、ドラッグ元の `Allowed` とドロップ先の `Accepts` の両方にあるものから選ぶ。修飾キーで、Alt なら Link、Ctrl なら Copy、どちらも無ければ Move を選び、それが両方に無ければ Move・Copy・Link の順で両方にある最初のものにする（Avalonia のアプリ内のドラッグ、`Avalonia.Controls/Platform/InProcessDragSource.cs` 83〜96 行目）。どれも無ければ、そのノードはドロップ先にしない
- **落とす:** ボタンを離したとき、ドロップ先があれば、その `Drop` を呼び、ドラッグ元の `Ended` に選んだ効果を渡す。無ければ `Ended(None)` を呼ぶ。GPUI は、どこにも落とさなかったドラッグを黙って捨てる（`window.rs` 5974〜5978 行目）。Flutter は `onDraggableCanceled` を呼ぶ（`drag_target.dart` 544〜545 行目）
- **取り消し（Q8）:** Esc の Down、アプリのどの窓もアクティブでなくなったとき、キャプチャを失ったとき（CaptureLost）に取り消し、ドロップ先に Leave を、ドラッグ元に `Ended(None)` を配る。Esc はドラッグが受け、経路には配らない。Avalonia は Esc で取り消す（OLE は `Windows/Avalonia.Win32/OleDragSource.cs` 23〜24 行目、アプリ内は `InProcessDragSource.cs` 140〜146 行目）。Flutter と GPUI は Esc で取り消さない。キーボードだけで行う D&D は持たない（3 つとも持たない、Q12）
- **ドラッグに入る道と出る道（`.cursor/rules/design-docs.mdc` の、モードを持つ部品の決まり）:**
  - 入る: マウスの左ボタンの、始まる距離を超えた移動。タッチとペンの長押し。OS の `DragEnter`
  - 出る: ボタンを離す（落とす）。Esc。アプリのどの窓もアクティブでなくなる。キャプチャを失う（モーダルが開いて後ろのキャプチャを外したときを含む、§7.3「閉じ方」）。窓の外へ出て OS のドラッグに渡す（持ち出し）。OS の `DragLeave` と `Drop`
  - 出るときは、どの道でも、ドロップ先に Leave か Drop を、ドラッグ元に `Ended` を 1 回だけ配り、像の根を外し、`DragOver` を消す
  - ドラッグ元のノードが木から外れても、ドラッグは続け、出るときに `Ended` を呼ぶ。ドロップ先のノードが外れたら、次の移動でドロップ先を探し直す
- **ドラッグの間のほかの入力（`.cursor/rules/design-docs.mdc` の、キーボードを握る状態の決まり）:** Esc の Down はドラッグが受ける。ほかのキーは、フォーカスのあるノードへふつうに配る。修飾キーが変わったら、効果を選び直して Over を配る（OLE も `DragOver` で `grfKeyState` を渡す）。ホイールは当たったノードへふつうに配る。ドラッグを始めるときに、出ている Tooltip は §13.1 のとおり押下で隠れている。開いているメニューの中からのドラッグは、ほかの押下と同じく、メニューの外を押したときの閉じ方には当たらない（押したのはメニューの中）
- **端の自動スクロール（Q10）:** ドラッグ中、像の矩形（像が無ければポインタの点）が、最後に当たったノードの祖先のスクロールの箱の見える範囲の外へ出たら、その軸で箱を動かす。速さは、はみ出した距離（20 論理画素で頭打ち）に 50 を掛けた論理画素毎秒で、フレームごとに進める（Flutter の `EdgeDraggingAutoScroller`、`widgets/scrollable_helpers.dart` 153〜155・256・313〜314 行目、並べ替えのリストの既定 `velocityScalar` 50 は `widgets/reorderable_list.dart` 611 行目）。端に着いたら止め、次のフレームも頼まない（Flutter の `scrollable_helpers.dart` 308〜310 行目と同じ。止まっている間に、ポインタが箱の端の外へ動けば、そのフレームを頼んで時計をまた始める。前のフレームと同じ時刻のフレームは、動かさずに続ける。行 Q25、Issue #1241）。外側の箱へは渡さない。3 つとも、部品の仕組みとしては持たない（Flutter は並べ替えのリストで、zed はプロジェクトのパネルで、それぞれ自前で持つ）
- **明示のキャプチャ（Q11）:** `PointerEvent.Capture(Element? element)` で、そのポインタのキャプチャを別のノードへ移し、null で外す（Avalonia の `Pointer.Capture(element)`、`Avalonia.Base/Input/Pointer.cs` 65〜68 行目）。キャプチャを失ったノードの経路に CaptureLost を配る（Avalonia は `Pointer.cs` 130〜136 行目）。暗黙のキャプチャと同じく、ボタンがすべて上がると外れる（Avalonia はボタンを離すたびに外す、`MouseDevice.cs` 223 行目）。GPUI の `capture_pointer` は、キャプチャしたヒットボックスを常にホバー扱いにするだけで、経路は変えない（`window.rs` 3372〜3379・786〜788 行目）。ボタンが上がっている間のキャプチャでも `IPointerPlatform.Capture` を呼び、null で外したときに `ReleaseCapture` を呼ぶ（Avalonia はキャプチャする要素が変わるたびに `PlatformCapture` を呼ぶ、`Pointer.cs` 126〜128 行目）。ボタンが下りている間の OS のキャプチャは、今までどおり押下が取り、すべてのボタンが上がると放す。ボタンが上がっている間に取ったキャプチャは、null で外すか、次の押下のボタンがすべて上がると外れる。ホバーとカーソルは、次の Move を待たずに、すぐ新しいキャプチャに合わせる（Issue #1169）
- **OS からのドロップ（Q3・Q14・Q15）:** 窓を作ったら `RegisterDragDrop` で `IDropTarget` を登録し、窓を壊すときに `RevokeDragDrop` する（GPUI の `gpui_windows/src/window.rs` 1516〜1527 行目、Avalonia の `OleContext.cs` 50 行目）。`IDropTarget` は OS から呼ばれる COM なので、TSF と同じく手書きの vtable で書く（§4.7）。`DragEnter` で、`CF_HDROP` があれば `DragQueryFileW` でパスを読んで `DroppedFiles`、無くて `CF_UNICODETEXT` があれば `DroppedText` を値とする、アプリ内のドラッグを始める。どちらも無ければ受けない（`DROPEFFECT_NONE`）。`DragOver` は動く、`DragLeave` は取り消し、`Drop` は落とすとして、アプリ内のドラッグと同じ道で配る（GPUI の形）。効果は、OS が許す効果（`*pdwEffect`）を `Allowed` とし、`grfKeyState` の修飾キーで選ぶ。アプリ内のドラッグと違い、修飾キーが無いときと Ctrl は Copy、Shift は Move、Ctrl+Shift は Link で、両方に無ければ Copy・Move・Link の順で両方にある最初のものにする（PR #603 のレビューでオーナーが決定）。`DROPEFFECT_MOVE` は「ドラッグ元はデータを消してよい」の返事なので（Microsoft の「DROPEFFECT Constants」の頁、「Handling Shell Data Transfer Scenarios」の頁の「Handling Optimized Move Operations」）、素のドロップでエクスプローラーが元のファイルを消すことがないようにする。Microsoft の `IDropTarget::DragOver` の頁の表は、キー無しと Shift を Move、Ctrl を Copy、Ctrl+Shift を Link とするが、キー無しだけを、GPUI と同じ Copy にした（GPUI はどの段でも `DROPEFFECT_COPY` を返す、`gpui_windows/src/window.rs` 1176・1224・1266 行目）。4 つのメソッドは、シェルの `IDropTargetHelper` にもそのまま渡し、エクスプローラーの像を窓の上に出す（GPUI、`gpui_windows/src/window.rs` 1210 行目）
- **OS への持ち出し（Q13・Q14・Q15）:** アプリ内のドラッグで、左ボタンを押したポインタが窓のクライアント領域の外へ出たとき、ドラッグ元の `External` が中身を返せば、OS のドラッグに渡す（GPUI の `promote_external_drag_to_platform`、`gpui/src/window.rs` 5763〜5791 行目。`can_start_external_drag` は `PlatformWindow` の既定の実装が false を返し、Windows の窓はそれを上書きしないので、Windows では使われない、`gpui/src/platform.rs` 1326〜1331 行目）。データオブジェクトは `SHCreateDataObject` で作り、`IDataObject::SetData` でファイル（`CF_HDROP`）と文字（`CF_UNICODETEXT`）を入れる（`SHCreateDataObject` の頁: 任意の形式を `SetData` で入れられる）。`IDropSource` は手書きの vtable で書き、Esc で取り消し、ボタンが上がったら落とす（Avalonia の `OleDragSource.cs` 23〜31 行目と同じ）。像は付けず、OS の既定のカーソルにする（Avalonia、`OleDragSource.cs` 36〜38 行目）。`DoDragDrop` は終わるまで戻らないが、中でメッセージを回すので、窓の描画は続く。ただし、その入れ子のループはメッセージループのフレームの時計（`Win32FrameScheduler` の待つ印）を待たないので、フレームの予約は届かない（§2.11.1「OSモーダルループへの対策」と同じ問題）。`DoDragDrop` の間は、窓のタイマー（`WM_TIMER`、16 ms）で、待っているフレームを走らせる（`Win32MessageLoop.RunPendingFrame`、行 DD1 の 2 つ目の PR）。メッセージ専用の窓への Post は、もとから届く。OS がボタンの Up を取るので、渡したポインタの押下は、ドラッグが終わったところで、キャプチャを失ったものとして終える。アプリ内の像は渡したときに消す。終わったら、OS が選んだ効果をドラッグ元の `Ended` に渡す。OS へ渡したドラッグが同じアプリの窓の上へ来たときは、元の型付きの値のアプリ内のドラッグに戻す（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8096056090)。前は OS からのドロップとして受けていた、PR #603 のレビュー。見分け方は §6.0.1「窓をまたぐドラッグ」の「値を戻す」）。画像の形式は、画像の経路を決める行 D13 の後に足す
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
  - `CharWithoutModifiers`（Issue #1661）: Ctrl・Alt・Win のどれかを押していて `KeyChar` が無い時だけ、その 3 つを外した状態（Shift は残す）で `ToUnicodeEx` をもう 1 回呼んだ文字。デッドキーなら、アクセントだけの文字。キーマップが記号の照合に使う（下の「照合」）。`KeyInput` だけが持ち、`KeyEvent` には出さない。Windows は、Ctrl と `/`・`=`・`-`・`,` の組に文字を返さず、Ctrl と `[` の組に U+001B を返す（日本語の配列 0x04110411 で測った）
  - Down と Up は修飾キーそのものにも送る（Flutter と Avalonia。GPUI は修飾キーを `ModifiersChanged` にして、Down を送らない、`events.rs` 1490〜1538 行目）
  - 配らないもの: IME が使う `VK_PROCESSKEY`（Flutter も配らない、`keyboard_key_embedder_handler.cc` 177〜183 行目）と、`SendInput` の文字の `VK_PACKET`（GPUI も捨てる、`events.rs` 1490〜1538 行目）は、`DefWindowProc` に渡すだけにする
  - Windows は AltGr を左の Ctrl と右の Alt の 2 つの Down で送る。K1 はそのまま 2 つを配る（`Modifiers` は Control と Alt）。Flutter は偽の Ctrl の Up を作り（`keyboard_manager.cc` 20〜42・256〜279 行目）、GPUI は文字の入力を優先する印を立てる（`gpui/src/interactive.rs` 25〜35 行目）。文字の入力では、修飾キーを外した `ToUnicodeEx`（キーボードの状態を変えない印で呼ぶ）と比べて `PrefersCharacter` を立て、TextField はその印のキーを命令にしない（P02b の Grill、§4.9）
  - メッセージを `KeyInput` に直す関数は、修飾キーの状態と `ToUnicodeEx` の結果を引数で受ける。`SendMessage` ではキーの状態と配列を作れないので、本物のウィンドウのテストではその関数を直接確かめる（上の「ポインタの入力」の Alt と同じ）。記号の割り当てだけは、`SetKeyboardState` と `LoadKeyboardLayoutW` でテストのスレッドの状態と配列を作り、メッセージから動作までを日本語・英語（米国）・ドイツ語の配列で確かめる（`WindowKeySymbolTests`、Issue #1661）
- **OS に返す値:** `Handle` が止めた（`StopPropagation` された）キーには 0 を返し（「処理したら 0」、文書）、止めなかったものは `DefWindowProc` に渡す（Avalonia の `AppWndProc.cs` 987〜993 行目、GPUI の `events.rs` 417〜442 行目）。Flutter は止めなかったキーを送り直して `DefWindowProc` に届け、`WM_SYS*` は答えによらず OS に渡す（`keyboard_manager.cc` 109〜121・218〜220 行目）。P02b から、メッセージループは `WM_KEYDOWN` と `WM_SYSKEYDOWN` を `TranslateMessage` の前に配り、止めたキーは翻訳しないので、止めた Down からは `WM_CHAR` が生まれない（GPUI の形、§4.9）。K1 の間は、すべてのキーを `TranslateMessage` してから配り、`WM_CHAR` と `WM_SYSCHAR` を `DefWindowProc` に渡していた。`WM_CHAR` は `TextInputEvent` になり、`WM_SYSCHAR` は今のまま `DefWindowProc` に渡す
- **Alt とメニューのキー:** XylemUI のウィンドウにはメニューが無いので、`WM_SYSCOMMAND` の `wParam & 0xFFF0`（下の 4 ビットはシステムが使う、文書）が `SC_KEYMENU`（キーで開くウィンドウメニュー）なら 0 を返し、`DefWindowProc` に渡さない。Alt を押して離したとき、F10（`WM_KEYDOWN` の文書の Remarks）、Alt と文字のどれも開かない。`SC_KEYMENU` の `lParam` は Alt と押した文字の文字コードである（文書）。Avalonia も上の語が 0 以下の `SC_KEYMENU` に 0 を返す（`AppWndProc.cs` 239〜243 行目）が、文字コードの上の語は常に 0 なので同じになる。`WM_MENUCHAR` には `MNC_CLOSE` を上の語にして返し、警告音を止める（Avalonia の 245〜249 行目、文書）。マウスで開く `SC_MOUSEMENU` は止めない。Alt+F4 は `WM_SYSKEYDOWN` を `DefWindowProc` に渡すと閉じる（アプリが止めれば閉じない。Avalonia と同じ）。ただし、`lParam` が空白の `SC_KEYMENU`（Alt+Space）だけは、自前と OS のタイトルバーのどちらの窓でも `DefWindowProc` に渡し、システムメニューを開かせる（行 TB1 の PR 2。PR #1012 の問い 23 でオーナーが決定。§6.0.2「システムメニュー、ダブルクリック、キー」）。ここで止める理由は窓にメニューバーが無いことで、Alt+Space が開くシステムメニューは窓に在るためである。下の「キーを生で受けるモード」（行 K3）の間は、Alt、F10、Alt+F4、Alt+Space もノードに渡り、OS には渡らない
- **配る経路:** フォーカスしたノードが下の「キーを生で受けるモード」（行 K3）の時は、この経路も既定の動作も通らない。それ以外の時、元は、ウィンドウがアクティブでフォーカスしたノードがあればそのノード、なければ根である（Avalonia の `KeyboardDevice.cs` 238 行目、GPUI の `gpui/src/window.rs` 6463〜6471 行目）。ウィンドウ（デスクトップとヘッドレスの両方が使う窓の核 `WindowCore`、§6.0。行 PL1 の前は `DesktopWindow` と `HeadlessApp`）は、根の関数が返したノードを自分の根の子に付けるので、フォーカスが無いときの元は、木の根でなく、根の関数が返したノード（`UiWindow.KeyRoot`）にする。アプリが自分の根に付けたキーと動作のハンドラが、フォーカスが無くても経路に入る（行 KM1a で直した。それまでは木の根が元で、アプリのハンドラはフォーカスが無いと呼ばれなかった）。テーマの包む関数（§13.2）がある窓でも、元は包む関数が返した箱でなく、根の関数が返したノードである。経路は、アプリの根、包む関数のノード、窓の根の順に通る（Issue #1953。それまでは包む関数の箱が元で、アプリの根のハンドラは経路に入らなかった）。ポインタと同じく、capture のフェーズを根から元へ、bubble のフェーズを元から根へ呼び、`StopPropagation` で止める（Avalonia の Tunnel と Bubble、`InputElement.cs` 109 行目。GPUI の `window.rs` 6260〜6289 行目。Flutter は葉から根の bubble だけ、`fm` 2273〜2303 行目）。届ける時機、`Batch`、ハンドラの例外、ハンドラを動かす Scope は、上の「ポインタの入力」と同じ。止められなかった Down には、次の既定の動作をこの順で行う
  - 開発者の道具を入れたアプリでは、道具を開くキー（F12）と、道具の窓が開いている間の Ctrl+Shift+C を、この経路より先に道具が取る（§12.6「画面」、行 DT4）
  1. スクロールする箱のキー（下の「キーボードでのスクロール」）は、bubble の各ノードのハンドラの後に、そのノードで行う（ホイールと同じ場所）
  2. Tab（下の「Tab の順」）は、既定のキーマップの行 `tab`・`shift-tab` が動作 `focus::Next`・`focus::Previous` を頼み、木が受ける（行 KM2a、下の「既定のキーと動作」。キーのハンドラより先になった）。K1 では、bubble の最後、根の後で行っていた（Avalonia の `KeyboardNavigationHandler` は TopLevel の bubble のハンドラ、`KeyboardNavigationHandler.cs` 36・127〜133 行目）
  3. ボタンの Enter と Space は、`Primitive.Button` が自分に付けるふつうのハンドラである（下の「ボタンのキー」）
  4. 窓全体のアクセスキー（Alt+文字）と、メニューバーを選ぶ Alt と F10 は、Tab と同じく bubble の最後、根の後で行う（§13.1「窓全体のアクセスキー・Label・メニューバー」、行 P02d3）
- **フォーカスできるノード:** `NodeInput.Focusable` が立ち、自分も祖先も Disabled でなく、自分も祖先も `Hidden` でなく、ウィンドウの木にあるノード（Avalonia の `FocusManager.cs` 225・315〜319 行目と同じ条件）。`.Focusable()` の既定は false（Avalonia の `InputElement.cs` 24〜25 行目）。`Primitive.Button` は立てる（Avalonia の `Button.cs` 109 行目、Flutter の `material/ink_well.dart` 1333〜1336 行目）。フォーカスできるノードは Tab で止まる（Avalonia の `IsTabStop` の既定 true、`KeyboardNavigation.cs` 48〜52 行目。GPUI は `tab_stop` を付けたものだけ、`gpui/src/window.rs` 538〜560 行目）。`Focusable` のノードは、ハンドラが無くてもヒット領域を書く。押したときのフォーカスは当たったノードから祖先をたどるので、書かなければ、子の無い所を押しても後ろのノードに当たり、そのノードはフォーカスを得ない。後ろのノードへのポインタは、`BlocksPointer` と同じく遮る（K1a の実装で決めた）
- **Tab の順:** 下の §7.1。Tab の Down（繰り返しを含む）で、修飾キーが無ければ次へ、Shift だけなら前へ動かす。Control・Alt・Meta が付いた Tab は動かさない。動かしたら止める。フォーカスできるノードが 1 つも無ければ止めず、`DefWindowProc` に渡す（Flutter も動かせないときは OS に渡す、`focus_traversal.dart` 2333〜2349 行目）
- **押したときのフォーカス:** 左ボタンの Down で、経路を配る前に、元のノード（キャプチャ中はキャプチャしたノード）から祖先へたどり、最初のフォーカスできるノードにフォーカスする。何も無ければ変えない（何も無い所を押してもフォーカスを外さない、3 つとも）。Avalonia は PointerPressed の Tunnel のクラスのハンドラで同じことをする（`FocusManager.cs` 31〜41・289〜313 行目）。GPUI も、フォーカスを持つ要素は押すとフォーカスする（`div.rs` 2771〜2786 行目）が、zed の Button はそれを止める（`ui/button_like.rs` 877〜881 行目）。Flutter はボタンを押してもフォーカスしない（`ink_well.dart` の `handleTap`、1216〜1226 行目）。経路を配る前にフォーカスするので、アプリがこれを止める口は `.Focusable(false)` と、P02b の `.KeepsFocusOnPress()` である。後者を付けたノードとその子孫を押しても、フォーカスは動かない（zed の Button の形、§4.9。PR #352 のレビューの問い）
- **擬似状態:** Focused はフォーカスしたノードに、FocusWithin はそのノードと祖先に立てる。FocusVisible は、Focused で、`LastInputWasKeyboard` のときに立てる。`LastInputWasKeyboard` は、キーの Down で true、ポインタの Down と Move で false になり、false から始まる（GPUI の `window.rs` 5600〜5609・2178 行目、`focus_visible_style` は `div.rs` 3416〜3434 行目）。マウスでフォーカスした後にキーを押すと輪が出る。Avalonia は Tab と方向キーで来たフォーカスだけに `:focus-visible` を立てる（`InputElement.cs` 599 行目）。フラグが変わったら、その状態の `PaintStyle` を持つノードにだけ `ChangeKind.Color` の印を付ける（V1c と同じ）
- **ウィンドウの活性化:** Platform は `WM_ACTIVATE` の `wParam` の下の語で `SetActive` を呼ぶ。`WA_INACTIVE` なら false、`WA_ACTIVE` と `WA_CLICKACTIVE` なら true である（文書）。メッセージは `DefWindowProc` にも渡す（最小化されていなければキーボードのフォーカスをウィンドウに置く、文書）。非アクティブになると、フォーカスしたノードに FocusOut を配り、Focused・FocusVisible・FocusWithin を下ろし、ノードは覚えておく。アクティブに戻ると、覚えたノードのフラグを立て直して FocusIn を配る。非アクティブの間に、覚えたノードを外す・隠す・`.Focusable(false)` にすると、その場で（イベント無しで）フォーカスが空になるので、戻ったときに覚えたノードはいつもフォーカスできる（下の「外す・隠す・Disabled にする」、PR #356 のレビュー）。3 つとも同じ形である（Avalonia の `TopLevel.cs` 867〜873 行目と `WindowBase.cs` 332〜344 行目、Flutter の `fm` 1868〜1891 行目、GPUI の `window.rs` 3519〜3549 行目）。Core は OS の状態を読まず、`SetActive` だけで決める（§12.4）
  - **窓と一緒に戻ったフォーカス（Issue #1889、すべての部品で状態を保つことは決定、[PR #1904 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1904#issuecomment-8068728447)）:** 非アクティブになった時にフォーカスのあったノードへ、アクティブに戻った時に配る FocusIn は、`FocusEvent.IsWindowReturn`（internal）が true である。利用者がそのノードに入ったのではないので、入った時に選ぶ・開く・スクロールする部品は、この時は何もせず、離れた時の状態を残す（1 行の欄の全選択、OTP の欄の選択、表の見出しのスクロール、ホバーカード、PipsPager と FlipView のボタン）。非アクティブの間に別のノードへフォーカスが移っていた時は false で、そのノードに入った時と同じに扱う。移った後で元のノードに戻っていれば true である。Flutter の欄も、アプリが戻った直後のフォーカスでは全体を選ばない（3.50.4 の `packages/flutter/lib/src/widgets/editable_text.dart` 3374〜3385 行目の `_justResumed` と 5013〜5021 行目）
- **フォーカスの知らせ:** フォーカスが移るときは、フラグと `IsFocused` を書き換えてから、前のノードに FocusOut を、新しいノードに FocusIn を、それぞれのノードを元とする経路（capture と bubble）で配る（Avalonia は `LostFocus` の後に `GotFocus`、どちらも bubble、`KeyboardDevice.cs` 203〜218 行目と `InputElement.cs` 82〜101 行目。DOM の `focusout`・`focusin`）。自分のことかは、ハンドラが `Target` で見分ける。GPUI は自分だけの `on_focus`・`on_blur` と、経路の `on_focus_in`・`on_focus_out` を持つ（`app/context.rs` 558〜621 行目）。FocusIn と FocusOut を配っている間にフォーカスを動かすこと（ハンドラの中の `Element.Focus()`、Tab）は、その場では行わず、配り終えてから行う。配っている途中の経路とフラグを書き換えないためである（上の「当て直し」と同じ、PR #327 のレビュー）。フォーカスの移動でなく、ノードを外した時や、窓の活性が変わった時に配ったものでも同じで、後の別の移動まで残さない（Issue #1169）
  - 窓が非アクティブになる時の FocusOut で動かした先は、`Focus()` を非アクティブの間に呼んだ時と同じく、覚えるノードにする。FocusIn は、アクティブに戻った時に配る（提案（オーナーの確認待ち）、Issue #1169）。GPUI は窓がアクティブかを見ずに、フォーカスを置き換える（zed v1.25.3 の `crates/gpui/src/window.rs` 2406〜2416 行目）。Flutter は、非アクティブになった後に頼まれたフォーカスがあれば、元のノードに戻さない（3.47.8 の `packages/flutter/lib/src/widgets/focus_manager.dart` 1873〜1885 行目）。Avalonia は、`LostFocus` のハンドラの中の移動もその場で行う（12.1.4 の `src/Avalonia.Base/Input/KeyboardDevice.cs` 189〜212 行目）
- **`Element.Focus()` と `IsFocused()`:** `Focus()` はフォーカスできるノードにフォーカスして true を返し、できなければ何もせず false を返す（Avalonia の `Focus()` も bool を返す）。部品が枠の箱を返し、中のノードがフォーカスを受ける時（飾りの付いた文字の欄、AutoComplete、TokenField、OtpField、日付の欄、検索できる TreeSelect、EditableLabel）は、枠の `Focus()` が中のノードへフォーカスを移して true を返す。移る先は、文字の欄では欄、日付の範囲では始まりの欄、EditableLabel では見えている方（ボタンか、編集中の欄）である。移る先も同じ条件で調べ、使えない時、隠れた部分木の中、上のモーダルのスコープの外では、何もせず false を返す。木から外れた枠も false を返す。Avalonia の `AutoCompleteBox` も、受けたフォーカスを中の `TextBox` へ移す（`AutoCompleteBox.cs` 753〜762 行目、12.2.2）。Avalonia はその時に文字を全部選ぶが、XylemUI は選ばない（決定、Issue #1950）。枠は部品が `UiTree` の表に登録し、表に無いノードの `Focus()` は今まで通りである。アプリが枠に `Accessible` で付けた情報も、同じ表をたどって移る先が受ける（§4.4.1「枠に付けた情報」、Issue #1952）。`LastInputWasKeyboard` は変えないので、輪はその前の入力で決まる。非アクティブの間に呼ぶと、覚えるノードを替えるだけで、アクティブに戻ったときにそこへ戻す。`IsFocused()` は Focused のフラグと同じ値の `IReadOnlySignal<bool>` で、初めて求めたときに作り、`UiTree` の表に持ち、ノードを解放すると捨てる（`ScrollState` と同じ置き方、§3.4.1）
- **外す・隠す・Disabled にする:** フォーカスしたノードかその祖先を木から外す（`UiTree.Remove`）と、外す前に、そのノードから FocusOut を配ってから、フォーカスを空にする。Scope を破棄している途中なら、破棄された Scope のハンドラは呼ばない（§2.13「ハンドラを動かす Scope」）。`Hidden` にする、Disabled にする（自分か祖先）、`.Focusable(false)` にしたときも、フォーカスを空にして FocusOut を配る。FocusOut のハンドラがほかのノードにフォーカスを移したら、配り終えてすぐ、そこへ移す（Issue #1169）。移す先が、外す・隠す・Disabled にするノードの中なら移さない。一覧の行（`For`・`VirtualFor`）、テキストの中の部品、Accordion の節のように、いくつかのノードを続けて外す時は、全部を外し終えてから移す。先に外したノードへも、これから外すノードへも移さない。`.Focusable(false)` にしたノードの子孫は、フォーカスできるので移せる。子孫がフォーカスを持っている時は、そのまま持ち続ける（Issue #2271。スクロールできる間だけフォーカスを受けるダイアログの箱が、中の欄のフォーカスを消していた）。移さなければ、空になった後のキーは根へ配り、次の Tab は先頭から始める。兄弟へは移さない（Avalonia の `FocusManager.cs` 81〜104・134〜146 行目と `InputElement.cs` 523〜527・564〜576 行目。Flutter は囲むスコープの前のノードに戻す、`fm` 950〜960 行目。GPUI は id を持ったまま失ったと知らせる、`window.rs` 3521〜3531 行目）
- **Disabled（K1b）:** `.Disabled(bool)` と `.Disabled(IReadOnlySignal<bool>)` は自分の印（`NodeInput.Disabled`）を書き、自分か祖先の印が立つノードに `PseudoState.Disabled` を立てる（Avalonia の `IsEffectivelyEnabled`、`InputElement.cs` 1043〜1059 行目。Flutter と zed は部品ごとの印で受け継がない、`ink_well.dart` 1292〜1294 行目と `ui/button_like.rs` 486 行目）
  - 自分の印が変わると、部分木をたどってビットを立て直す（自分の印を持つ子孫の部分木は、その印のまま）。Disabled の親に子を付けると、付けた部分木にビットを立てる。費用は変わった部分木のノードの数で、変化のときだけ払う
  - Disabled のノードとその子孫のハンドラ（ポインタ・キー・フォーカス）は呼ばない。ヒット領域は今のまま書くので、ポインタは Disabled のノードで止まり、後ろへ通らない。経路の元は、当たったノードから祖先へたどった最初の Disabled でないノードにする（Avalonia のヒットテストは Disabled の要素を飛ばす、`Input/InputExtensions.cs` 45〜49 行目）。Hovered・Pressed・カーソルもその元から決める
  - Disabled のノードはフォーカスできない。フォーカスしたノードが Disabled になったら、上の「外す・隠す」と同じにする
  - 例外（行 B1、PR #997 の問い 12 で決定）: `.FocusableWhenDisabled()` を付けたノードは、Disabled の見た目と a11y の Disabled を持ったまま、押下と Tab でフォーカスを取る。そのノード自身のクリックとキーのハンドラは呼ばず、フォーカスがそのノードにある時のキーは、Disabled でない祖先のハンドラへ届く（§13.1「ボタンの組」の「使えないがフォーカスできる」。行 B12 の Calendar の使えない日のセルが使う）
  - 細部（行 B1 の実装でオーナーが決定、Issue #996 のコメント 7432082885）: フォーカスを取るのは、自分の印で Disabled のときだけで、祖先の印で Disabled のときは取らない。Disabled にした日付ピッカーの中で、使えない日のセルだけがフォーカスを取ってしまわないためである。押下は、当たったノードから祖先へたどり、Disabled のノードには、この印で取れるときだけフォーカスを渡す。印の付いたノードが木に無いときは、前の道のまま通る（`UiTree` が印の数を持つ）。このノードが文字の欄なら、Disabled の間は打った文字を受けず、IME もつながない。Enabled に戻すと、またつなぐ（PR #1042 のレビュー）
- **ボタンのキー（K1b）:** `Primitive.Button` は、修飾キー（Control・Alt・Meta・Shift）の無い Enter と Space を、自分の bubble のハンドラで受けて止める。受けるのは、ボタン自身がキーの元（`Target`）のときだけで、フォーカスした子孫のキーは子孫のものにする。Space の Up は、修飾キーによらず Click にする（Down は修飾キーの無いときだけ受ける）。Space を押している間にボタンが Disabled になると、`UiTree` が Disabled にするノードの Pressed を下ろすので、ボタンは Click せずに離れる。Disabled のノードのハンドラは呼ばないので、FocusOut からは下ろせない（PR #360 のレビュー）。Space とポインタが同じボタンを重ねて押した時は、先に押した方だけが効く（Issue #1707、[PR #1721 でオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1721#issuecomment-7988471219)。§13.1 の RepeatButton と HoldButton も同じ）。後から押した方は、離しても Click を起こさず、押した見た目も終わらせない
  - Enter は Down（繰り返しを含む）で Click にする
  - Space は Down（繰り返しでないもの）で自分に Pressed を立て、Up で Pressed が立っていれば下ろして Click にする。Pressed の間にフォーカスを失ったら（非アクティブを含む）、Click せずに下ろす
  - Avalonia と同じ形である（`Button.cs` 307〜344・465〜469 行目。Avalonia の Enter はフォーカスを要らないが、ここではフォーカスしたボタンだけ）。Flutter は Enter と Space を Down と繰り返しのたびに Click にし（`widgets/app.dart` 1265〜1269 行目、`widgets/shortcuts.dart` 576〜580 行目）、GPUI はどちらも Up で Click にする（`div.rs` 3016〜3079 行目）
  - キーでの Click も、ボタンを元に `PointerEventKind.Click` を bubble で配る。`OnClick` と、祖先の Click のハンドラが同じに受ける。`ClickCount` は 0、`Position`・`LocalPosition` は NaN、`Button` と `Buttons` は `None`、`Modifiers` は `None`（修飾キーの無い Enter と Space だけが Click になる）、`PointerType` は `Mouse` にする。ハンドラは `ClickCount` の 0 でキーからの Click と見分ける。`PointerType` にキーボードの値は足さない（ポインタの機器の種類の列挙で、Touch と Pen の行 I1 が使う）（PR #352 のレビュー）。I1 で足した欄は、`PointerId` が 0、`IsPrimary` が true、`Pressure`・`TiltX`・`TiltY`・`Twist` が 0、`IsEraser`・`IsInverted` が false、`GetIntermediatePoints()` が空である（§7「タッチとペン」）
- **キーボードでのスクロール（K1b）:** 既定のキーマップの行が動作 `scroll::` を頼み、どのハンドラも受けなければ木が受ける（行 KM2a、下の「既定のキーと動作」。K1b では、bubble の各ノードのハンドラの後で、そのノードが受けていた。今は、キーのハンドラより先である）。フォーカスしたノードから祖先へたどり、`Scroll` の軸を持つ箱が、修飾キーの無い Down（繰り返しを含む）を次のように受ける。位置が実際に変わったときだけ受け、端なら外側の箱へ渡す（ホイールと同じ連鎖、§3.4.1）。量は論理画素で、アニメーションは付けない（V2 と同じ。Flutter は 100 ms で動かす、`scrollable_helpers.dart` 512〜516 行目）。スナップを付けた箱では、1 行と 1 ページはその向きの次の境目へ跳ぶ（§3.4.1「スナップ」、行 B4 の実装の 3 つ目の問い 56）
  - 上下の矢印: 縦が `Scroll` なら ±50（Flutter の 1 行、`scrollable_helpers.dart` 444 行目）
  - 左右の矢印: 横が `Scroll` なら ±50
  - PageUp と PageDown: 縦が `Scroll` なら、見える大きさ（`ScrollState.Viewport`）の高さの ±0.8 倍（Flutter の 1 ページ、同 445 行目。Avalonia は見える大きさの 1 倍、`ScrollViewer.cs` 428〜433・797〜809 行目）
  - Home と End: 縦が `Scroll` なら縦の 0 と最大へ、縦が無く横が `Scroll` なら横の 0 と最大へ
  - 縦書きのページ（§3.6「スクロール」、行 P03c）: 矢印は画面の向きのままである。横の位置は `VerticalRl` では右の端が 0 なので、Home は右の端（文の始まり）、End は左の端へ動く（導いた）。縦書きの入力欄の中のキーは §4.16「キー」
  - Flutter は Ctrl+矢印と PageUp・PageDown を割り当て、矢印だけはデスクトップではフォーカスの方向移動に使う（`app.dart` 1275〜1305 行目）。XylemUI は矢印でのフォーカス移動を部品に任せる（§7.2）ので、部品が止めなかった矢印を行のスクロールにし、Home と End を端にあてる（K1 の Grill の Q15）。GPUI はキーでスクロールしない（`div.rs` 2833 行目のホイールだけ）
- **見える所まで動かす（K1b）:** キーボード（Tab）か `Element.Focus()` でフォーカスが移ったら、次のフレームの layout の pass の後（スクロールの範囲を書いた後、§3.4.1）、フォーカスしたノードから祖先へ、スクロールする箱（`Hidden` か `Scroll` の軸）ごとに、ノードの枠の箱が見える大きさに入るよう最小の量だけ位置を動かす。箱より大きいノードは、始まりの辺をそろえる。ただし、一覧の箱は、見える幅より広い行（表の行）のために横へは動かさない（導いた。行は横のどの位置でも一部が見えていて、始まりにそろえると、行を移るたびに表が左へ戻る）。列を固定した表では、固定したセルの中のノードのために横へは動かさず、ほかのノードは固定した列の終わりより後に見せる（導いた、§3.4「先頭の列の固定」）。外側の箱へは、内側の箱で動かした後の位置で続ける。押したときのフォーカスでは動かさない。Flutter は移動の後に `Scrollable.ensureVisible` を呼び（`focus_traversal.dart` 202〜215 行目）、Avalonia は `BringIntoViewOnFocusChange`（既定 true、`ScrollViewer.cs` 22〜23・789〜795 行目）で同じことをする。フォーカスが移ってから次のフレームまでの間に、ホイール・`ScrollBy`・`ScrollTo` でその箱をスクロールしたときは、箱の中のノードを見える所まで動かす予約を取り消し、あとのスクロールを勝たせる。`ScrollBy` には、キー・ドラッグ・タッチパッドのパン・D&D の端での自動スクロールが通る（`WindowInput.ScrollBy`）。Avalonia はフォーカスが移ったその場で動かす（`ScrollContentPresenter.cs` 845〜849 行目）ので、あとから来たスクロールが勝つ。これと同じ結果にする（オーナーが決定、Issue #1218）
  - 取り消しの形（オーナーが決定、[PR #1222 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1222#issuecomment-7626675917)）: 取り消すのは、箱の位置が実際に動いたときだけにする。端に着いた箱へのホイールのように位置が動かないときは、予約を残す。取り消すのは予約全体で、外側の箱へ動かす分も含む。予約したノードがその箱自身のときは取り消さない（見える所まで動かすのは祖先の箱だけだから）
  - `ScrollToIndex` も取り消しの元にする。`ScrollTo` と同じ明示的なスクロールとして扱う。Avalonia 12.1.4 の `VirtualizingStackPanel.ScrollIntoView` は、その場で `BringIntoView` を呼ぶ（`VirtualizingStackPanel.cs` 644・678・701 行目）（オーナーが決定、[PR #1222 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1222#issuecomment-7626417512)）
  - フリングのフレームは取り消しの元にしない。代わりに、見える所まで動かす処理が箱の位置を動かしたら、その箱のフリングを止める。フレームの中では `AdvanceFlings` が `RevealPending` より先に走る（`WindowFrames.cs` 288・299 行目）。フリングは始まりからの絶対位置で進むので、止めないと、次のフリングのフレームが位置を戻す。Flutter 3.47.8 も、`ensureVisible` が `jumpTo` を呼び、`jumpTo` が `goIdle()` でフリングを止める（`focus_traversal.dart` 203〜216 行目、`scroll_position.dart` 868〜874 行目、`scroll_position_with_single_context.dart` 197〜206 行目）。位置が動かないときは止めない。これも Flutter と同じである（オーナーが決定、[PR #1222 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1222#issuecomment-7626417512)）。仮想化された一覧の、範囲の外の行にあるノードでは、そのフレームは一覧に行へのスクロールを頼んで予約を残すだけで（`FocusManager.RevealPending` の早い戻り）、フリングを止めない。ノードの位置は行を layout した次のフレームで決まり、そのフレームで箱の位置が動けば、そこでフリングを止める
- **費用:** キーの経路は、ポインタの経路の配列を使い回す。Tab は木を 1 回たどるだけで（§7.1）、割り当てない。定常状態のキーの配送、Tab の移動、キーボードでのスクロールのフレーム、フォーカスが変わるフレームは割り当て 0
- **確かめ方（§12.1 の層）:**
  - 第 2 層（Core、すべての OS）: `KeyInput` と `SetActive` を `WindowInput` に注入する（§12.4）。capture と bubble の順と `StopPropagation`、フォーカスの無いときの根、Tab の順（`TabIndex`、同じ値の木の順、端で先頭へ、Shift で前、`Hidden` と Disabled を飛ばす、候補が無ければ止めない）、押したときのフォーカス（最も近い祖先、何も無い所）、Focused・FocusVisible・FocusWithin の立ち方と印、非アクティブと戻り、FocusIn と FocusOut の順と経路、配っている途中の `Focus()`、外す・隠す・Disabled にしたとき、Disabled の受け継ぎとハンドラ、ボタンの Enter と Space（Space を押している間に失ったフォーカス）、キーボードでのスクロール（量・連鎖・修飾キー）、見える所まで動かすこと（あとから来たスクロールによる取り消しを含む。取り消すのはホイール・キー・ドラッグ・タッチパッドのパン・`ScrollTo`・`ScrollToIndex`・`BringIntoView` で頼んだもの・入れ子の箱・深い子孫。フリング中に予約した処理が箱を動かすと、そのフリングが止まること。取り消さないのは、別の箱をスクロールしたとき、位置が動かないとき、対象がその箱自身のとき）
  - 第 3 層（表示リスト）: Focused・FocusVisible・Disabled の `PaintStyle` が表示リストに出ること、キーボードでスクロールした後の子の位置
  - Platform の本物のウィンドウ: メッセージを `KeyInput` に直す関数（VK・スキャンコード・拡張の印・bit 30・修飾キー・`ToUnicodeEx` の結果を引数で）、`WM_KEYDOWN` を止めたときに 0 を返すこと、`SC_KEYMENU` に 0 を返すこと（空白の `SC_KEYMENU` はシステムメニューを開くこと）、`WM_MENUCHAR`、`WM_ACTIVATE` から `SetActive`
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
- **順:** キーが押されたら、キーマップ、キーのハンドラ（`KeyEvent`、上）、文字の入力（§4.9）の順に試す。修飾キーを外すと文字が変わるキー（`PrefersCharacter`）は、文字の欄がフォーカスにあれば、先に文字の入力へ送る（GPUI の `prefer_character_input`）。フォーカスしたノードが下の「キーを生で受けるモード」（行 K3）の時は、この 3 つのどれも試さず、キーをそのノードに渡す。
- **照合:** 論理キー（`Key`）と修飾キーで照合する。記号のために、文字で照合する指定も持つ。比べる文字は `KeyChar` で、それが無ければ `CharWithoutModifiers` である（Issue #1661）。`ctrl-/` は、Ctrl を押すと文字が出ない Windows でも当たる。AltGr の文字は `KeyChar` なので、変わらない。修飾キーに、Windows と Linux で Ctrl、macOS で Cmd になる `secondary` を持つ。
- **続けて押す形:** 複数のキーを続けて押す割り当てを持つ（Ctrl+K の後に Ctrl+S）。途中まで合った状態で 1 秒待ち、合わなければ、溜めたキーをキーのハンドラと文字の入力へ流し直す。溜めている間にフォーカスが動いたら、溜めたキーは流さずに捨てる（GPUI も、フォーカスを移す時と外す時に溜めた入力を捨てる。zed v1.25.3 の `crates/gpui/src/window.rs` の `focus` と `blur`。PR #811 のレビュー）。続きのある行のうち、動作の無い行（`null` で外した行）は、溜める理由に数えない。同じキーの並びの行は、後から足した行で決まる。続きのある行がどれも外されていれば、キーは溜めずにすぐ流す（GPUI の `crates/gpui/src/keymap.rs` 255〜267 行目と同じ。Issue #1187）。
- **既定のキー:** K1 が既定のハンドラとして組み込んだ Tab と Shift+Tab、Enter と Space、Esc、スクロールのキー（上の「キーの入力とフォーカス」）と、文字の欄の編集のキー（§4.9）を、既定のキーマップと動作に載せ直す。アプリは差し替えられる。載せ直す前と後で、キーの配送の時間と割り当て（§11.3 の Zero-Alloc の場面）を測り、遅くなれば PR に書いてオーナーに諮る。
- **OS ごとの既定:** 既定のキーマップは OS ごとの表にする。行 KM2 は Windows の分を書く。
- **メニュー:** メニューとメニューバーの項目（§13.1）は、動作を指せる。キーの表示はキーマップから引き、有効か無効かは、今のフォーカスからその動作のハンドラが見つかるかで決める（GPUI の `MenuItem::action`）。出すキーは、キーを押したら見つかる行のものである（`element.KeyBindingFor<T>()`）: 今のフォーカスの文脈で条件が成り立ち、同じキーの並びのほかの行（動作を外す行、別の動作の行）に負けていない行。外した割り当てや、その文脈で効かない行のキーは出さない（PR #811 のレビュー）。表示と登録を別に持つ形（Flutter、Avalonia）は採らない。
- **利用者のキーマップ:** フレームワークは、実行中に行を足す・外す API と、キーの並びの文字列（`ctrl-shift-p`）の解析と表示を持つ。優先は、利用者の行が既定の行より上。設定ファイルの形式と読み込みは、アプリの側に置く（GPUI と zed の分け方）。

**細部（KM1 の Grill でオーナーが決定、Issue #807）:**

- **登録:** 動作の型に属性を付ける（`[Action("editor::Save")]`）。Source Generator が「名前から動作を作る関数」の表を生成する。名前の重複はビルドのエラーになる。アプリが起動時に 1 行ずつ登録する形は採らない。書き忘れた動作が、キーマップから実行時まで見つからないためである。GPUI はマクロで自動に登録する（`crates/gpui/src/action.rs` 351〜358 行目が、その表を引く）。Primitives の動作は、名前の表だけをモジュール初期化子で登録し、作る関数は部品を初めて作る時に登録する（下の「使わない部品の動作を exe に入れない」。Issue #1604）。
- **ハンドラ:** `element.OnAction<T>(handler)`。ハンドラは動作の値を受け取り、「受けない」と返すと上へ送る。キーのイベントと同じく、capture と bubble の 2 つの段を持つ（GPUI の `capture_action` と `on_action`、`crates/gpui/src/elements/div.rs` 430〜460 行目）。
- **コードからの実行:** `Dispatch(action)` を公開する。フォーカスしたノードから届ける。ボタン、メニュー、コマンドパレットが使う。
- **文脈の条件:** GPUI と同じ文法にする。ノードは `.KeyContext("Editor")` と名乗り、`mode = full` のような値も持てる。条件は `&&`・`||`・`!`・`==`・`!=` と、子孫を表す `>`（`crates/gpui/src/keymap/context.rs` 221〜248 行目）。
- **キーの並びの書き方:** GPUI と同じにする。`ctrl-shift-p` の形で、続けて押す形は空白で区切り（`ctrl-k ctrl-s`）、`secondary-` を持つ（`crates/gpui/src/platform/keystroke.rs` 115〜120 行目）。書き損じは、行を足したときに例外にする。上の名前の無いキー（テンキー、CapsLock、メディアのキーなど）は、`Key` の名前を小文字で書く（`numpad1`、`add`、`capslock`。提案）。修飾キーだけは書けない。
- **キーの表示:** Windows では `Ctrl+Shift+P` の形にする。区切りは `+` である。修飾キーの順は Ctrl、Alt、Win、Shift で、WinUI に合わせる（Issue #1058 の Grill の問い 11 でオーナーが決定）。WinUI の `KeyboardAccelerator::GetStringRepresentation` は、Control、Menu（Alt）、Windows、Shift の順に名前を足す（microsoft-ui-xaml の `main` の 42ebcfc8、`dxaml/xcp/dxaml/lib/KeyboardAccelerator_Partial.cpp` 106〜123 行目）。この項の前の版は、WinUI が `VirtualKeyModifiers` の値の順（Control = 1、Menu = 2、Shift = 4、Windows = 8）に並べるとして Ctrl、Alt、Shift、Win にしていたが、WinUI のコードはその順ではない。Flutter の Apple のほかの順（Alt、Ctrl、Meta、Shift。`packages/flutter/lib/src/material/menu_anchor.dart` 2554〜2559 行目）には合わせない。
  - **組み立てる所（Issue #1058 の Grill の問い 2・10 でオーナーが決定）:** 表示は Primitives が、部品の文言の辞書（§4.11「部品の文言」）のキーの名前から組み立てる。口は Primitives の拡張 `ToDisplayString(this KeyBinding binding, PrimitiveStrings strings)` と、`Keystroke` の同じ形である。続けて押すキーは、空白で区切る。上書き（§4.11「差し替え」）が替えた名前も、そのまま効く。Core の `Keystroke`・`Keymap`・`KeyBinding` の `ToDisplayString()` は消し、英語にしかならない公開の表示を残さない。`Keystroke.ToString()`（`ctrl-shift-p` の文字の形）は残す。Flutter も、組み立ては material の `_LocalizedShortcutLabeler` が `MaterialLocalizations` から行い（`menu_anchor.dart` 2484・2535・2610〜2640・2661 行目）、widgets 層の activator は訳した表示を持たない。Avalonia は `KeyGesture.ToString(format, IFormatProvider)`（`src/Avalonia.Base/Input/KeyGesture.cs` 107・112 行目）が名前の表を受けるが、表は英語だけである（`src/Avalonia.Base/Input/Platform/KeyGestureFormatInfo.cs` 20〜24・71〜105 行目）。文字列の版だけを持ち、書き手の版は作らない。表示が変わるのは、キーマップの行、フォーカス、文脈が変わった時だけで（`ElementExtensions.KeyBindingFor`）、フレームの経路ではない。
    - **実装の 1 つ目が置いた形（Issue #1058）:** 拡張は `XylemUI.Primitives` の静的なクラス `KeyDisplayExtensions` に置いた。辞書は `[assembly: Messages("XylemUI.Primitives.PrimitiveStrings", Template = "en", Directory = "l10n")]` で宣言し、雛形の ARB は `src/XylemUI.Primitives/l10n/primitives_en.arb` である。Flutter に当てた 28 個の鍵（キーの名前 13 個と、テンキーの 15 個）の `@鍵` に `"x-xylem-flutter": "material"` を書いた。説明（`description`）は Flutter の文を写さず、XylemUI の文で書いた。
  - **名前（Issue #1058 の Grill の問い 3・12 でオーナーが決定）:** Flutter にメッセージのあるキー（Ctrl、Alt、Shift、Win、Esc、Space、Backspace、Delete、Insert、Home、End、PageUp、PageDown）は、Flutter の鍵（`keyboardKeyControl`、Win は `keyboardKeyMetaWindows` など）と英語（"PgUp"、"Space"、"Del" など。`material_en.arb`）にする。Flutter にメッセージの無いキー（Enter、Tab、4 つの矢印、アプリケーションキー）は英語と日本語のメッセージにし、英語は WinUI の語にする（`dxaml/xcp/dxaml/dllsrv/winrt/Microsoft.UI.Xaml.Common.rc` の "Enter" 282 行目、"Tab" 415 行目、"Left" 353 行目、"Right" 401 行目、"Up" 417 行目、"Down" 279 行目、"Application" 266 行目）。ARB の鍵は、Flutter の `LogicalKeyboardKey` の名前（`packages/flutter/lib/src/services/keyboard_key.g.dart` 705・710・790・895 行目の `tab`・`enter`・`arrowLeft`・`contextMenu`）に `keyboardKey` を付けた `keyboardKeyEnter`・`keyboardKeyTab`・`keyboardKeyArrowLeft`・`keyboardKeyArrowRight`・`keyboardKeyArrowUp`・`keyboardKeyArrowDown`・`keyboardKeyContextMenu` にする（決定（[PR #1059 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））。日本語は、Enter と Tab を英字のまま（"Enter"・"Tab"）、矢印を「左」「右」「上」「下」の語、アプリケーションキーを「アプリケーション」にする（決定（[PR #1059 の問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））。矢印を記号にしないのは、Enter と矢印を記号でなくメッセージにした理由（Issue #1058 の問い 12。下の文のとおり、WinUI は名前のあるキーをすべて訳す語の資源にしている）と同じである。Flutter の `ja` も、ほかのキーを刻印の英字のまま持つ（`keyboardKeySpace` は "Space"、`keyboardKeyPageUp` は "PageUp"）。WinUI の日本語の資源は、リポジトリに無く読めていない。Flutter は Enter と矢印を記号（↵ ← → ↑ ↓）にする（`menu_anchor.dart` 2489〜2496 行目）が、WinUI は名前のあるキーをすべて訳す資源にしている（`KeyboardAccelerator_Partial.cpp` 196〜378 行目）。文字・数字・F キーはメッセージにせず、そのまま出す。WinUI も、これらの資源を `{Locked}`（訳さない）にしている（"A" 263 行目、"F1" 286 行目）。テンキーの数字と演算子も、名前のあるキーにする（決定（[PR #1063 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1063#issuecomment-7438875171) の問い 1、2026-12-05 にオーナーが決定））。鍵は Flutter の `keyboardKeyNumpad0`〜`keyboardKeyNumpad9`、`keyboardKeyNumpadAdd`・`keyboardKeyNumpadSubtract`・`keyboardKeyNumpadMultiply`・`keyboardKeyNumpadDivide`・`keyboardKeyNumpadDecimal` で、英語は Flutter の "Num 1"、"Num +" などである（`material_en.arb`）。Flutter の material は、これらを名前の表で引く（`menu_anchor.dart` 2629〜2648 行目）。WinUI も、テンキーの数字に "Num 0"〜"Num 9" の資源を持つ（`KeyboardAccelerator_Partial.cpp` 327〜336 行目、`Microsoft.UI.Xaml.Common.rc` 382〜391 行目）。演算子は、WinUI が "+"・"-"・"*"・"/"・"." の資源にして上の段と同じに見せるが、ここは Flutter の鍵と訳に合わせる。Flutter にメッセージの無い `Key.Separator` は、下の「名前の無いキー」のとおり文字で出す。
  - **名前の無いキー（決定（[PR #1059 の問い 7](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7435407551)））:** 上の名前のどれにも当たらない `Key`（`OemComma` などの OEM キー、テンキーの `Separator`、メディアのキー）は、今の `Keystroke` では `Key.ToString()`（`OemComma` のような列挙の名前）に落ちる（`src/XylemUI.Core/Input/Keystroke.cs` 315 行目）。文字の形の `ctrl-,` は文字のキーストロークになり（同じファイルの 164〜187 行目）、文字のまま出るので、ここに来るのは `Key` を指定して作ったキーストロークだけである。OEM キーは、今のキーボードの配列でそのキーが打つ文字を出す。WinUI は、資源の無いキーを `MapVirtualKeyW(MAPVK_VK_TO_CHAR)` で文字にする（`KeyboardAccelerator_Partial.cpp` 138〜160 行目）。Flutter も、論理キーの `keyLabel`（配列で決まった文字）を出す。文字はホストが OS から読む（Windows は WinUI と同じ `MapVirtualKeyW`）。§6.0 の契約に置く口は、下の「文字を読む口」に書く。OS が文字を返さないキー（メディアのキーなど）は、今のとおり英語の名前のまま訳さない。Flutter も、メッセージの無いキーは英語の `keyLabel` に落とす。足すのは行 LC4 の実装の 1 つ目である。
    - **文字を読む口（決定（[PR #1059 の問い 8](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7436324240)））:** アプリの段の契約 `IPlatformApp` に `Rune KeyCharacter(Key key)` を足す。打つ文字が無いキーは `default` を返す。`IPlatformSettings` には置かない。そこは、OS が変えた時に印を付けて知らせる値（§6.0「OS の設定」）の置き場で、これは表示を組み立てる時に引く問い合わせだからである。WinUI も、表示の文字列を求める時に `MapVirtualKeyW` を呼ぶ（`KeyboardAccelerator_Partial.cpp` 138〜160 行目）。そのため、配列を切り替えても、表示は次に組み立て直す時（キーマップの行、フォーカス、文脈が変わった時。上の「組み立てる所」）まで前の文字のままである。ヘッドレスのホスト（§12）は US 配列の文字を返す。Primitives は、Core の内部の口から引く（Primitives は今も `InternalsVisibleTo` で Core の内部を見る。行 C0 まで）。
      - **実装の 1 つ目が置いた形（Issue #1058）:** Core の内部の口は静的なクラス `KeyCharacters` で、文字を返す関数を 1 つ持つ。`XylemApp.Run` は、ホストを作ってからループを抜けるまで、ホストの `KeyCharacter` を置く。ヘッドレスのアプリ（`HeadlessApp`）は、作ってから捨てるまで US 配列の表（Core の `UsKeyboard`。開発者の道具も同じ表で打つ、§12.6）を置く。表が持つのは、メニューが文字を読むキー（名前が無く、文字・上の段の数字・ファンクションキーでもないキー。OEM キーなど）だけである。どちらも、終わる時に前の関数を戻す（`UiDispatcher.Current` と同じ形）。どちらも置いていない間は、どのキーも文字を持たず、名前の無いキーは英語の名前で出る。Windows のホストは、`Win32Keys.FromVirtualKey` の逆の表で `Key` を仮想キーのコードに戻し、WinUI と同じく `MapVirtualKeyW(MAPVK_VK_TO_CHAR)` の下位の語を、空白以上の文字の時だけ取る。テンキーの数字と演算子は、名前のあるキーとして先に名前で出るので、ここには来ない。`MapVirtualKeyW` は `VK_NUMPAD1` に `1` を返し（Windows 11 26300）、文字で出すと上の段の数字と区別できない。デッドキー（ドイツ語の配列の `^` など）は、`MapVirtualKeyW` が最上位のビットを立てて返すが、下位の語の文字をそのまま出す。WinUI も、同じく下位の語だけを見る（`KeyboardAccelerator_Partial.cpp` 149〜158 行目。最上位のビットがデッドキーの印だとコメントに書いたうえで、印を見ない）。修飾キーそのものを 1 歩のキーにした時（`Key.LeftShift`、`Key.LWin` など）は、OS が文字を返さないので英語の名前（`LeftShift`）で出る。既定の `Keystroke` は `None`、`Key` に無い値は数（`999`）で出る。
      - **文字を読む口が空の時（決定（[PR #1063 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1063#issuecomment-7438875171) の問い 2、2026-12-05 にオーナーが決定））:** ホストもヘッドレスのアプリも口に関数を置いていない間（`XylemApp.Run` の外でキーの表示を作った時など）は、名前の無いキーを `Key` の英語の名前（`OemComma` など）で出す。Flutter も、名前の表に無く文字も生まないキーは、英語の `keyLabel` に落とす（`packages/flutter/lib/src/material/menu_anchor.dart` 2578 行目）。WinUI は、名前も文字も無いキーを表示から省く（`KeyboardAccelerator_Partial.cpp` 161〜167 行目）が、省くと修飾キーだけが残り、どのキーで動くのかが読めない。
- **アクセスキーとの順:** キーマップを、ウィンドウのアクセスキー（Alt+文字）とメニューバーのキー（上の「Alt とメニューのキー」）より先に試す。`alt-f` を割り当てたら、そちらが勝つ。Avalonia も、`KeyBindings` を KeyDown の配送より前に試す。下の「キーを生で受けるモード」（行 K3）は、キーマップより先に受ける。
- **WebView にフォーカスがある時（§5.0.6 の決定 5、2026-12-23 にオーナーが決定、[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)）:** キーは WebView2 自身の窓に入り、XylemUI の窓のメッセージには来ない。WebView2 が `AcceleratorKeyPressed` で知らせるキー（Ctrl か Alt の組み合わせ、文字にならないキー、Esc）のうち、次の物は XylemUI が受け、頁に渡さない。残りは頁が使う（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8298913145)）。
  - **アプリと利用者が足した行:** どのキーでも受ける（文字を打つキーは除く。WebView2 が知らせないからである）。
  - **頁を囲む部品の既定の行:** Ctrl・Alt・Win との組と、F1〜F24 だけを受ける。例えば、タブの中の頁での Ctrl+Tab である。矢印や Esc などは頁に渡すので、頁の中の Esc ではダイアログは閉じない。
  - **窓の既定の行（導いた）:** 文脈が `Window` の既定の行（Tab、スクロール、拡大、F6 など）は、組のキーでも頁に渡す。理由は、囲む部品の行ではなく、窓の既定の動作は頁に渡すと前に決めてある（§5.0.6）からである。
  - **Alt だけ・F10・Alt+文字:** メニューバーがあれば、Alt だけと F10 でそこへ移る。その文字を持つメニューやボタンがあれば、Alt+文字で動かす。相手が無ければ頁に渡す。
  - **2 回に分けて押すキー（例: Ctrl+K の次に T）:** 1 つ目を受けたら、続きを待つ間（長くて 1 秒）だけ、窓がキーボードを持つ。割り当てが済むか、合わないか、時間が過ぎたら、頁の元の所へ戻す。その間は頁のカーソルが消え、合わない文字は捨てる。続くキーが 3 つ以上ある割り当てでは、1 つ押すたびに 1 秒を数え直す（導いた。頁の外のキーマップと同じ数え方にするため）。
- **実行できるかの読み取り:** 「今のフォーカスから、その動作のハンドラが見つかるか」を、リアクティブな読み取りにする。フォーカスが移るか、ハンドラが増減したときにだけ、読んだ所が再実行される。
- **受け入れ:** 割り当てに合うキーを押して動作が届くまでの割り当てが 0（Zero-Alloc のテスト、§11.3）。キーの配送の時間を、今の値（`docs/benchmarks/k1a-keys-focus.md`）と同じ回の中で比べる。
- **PR:** 2 つに分ける。KM1a は、`XylemUI.Generators`、動作、ハンドラ、配送、`Dispatch`、実行できるかの読み取り。KM1b は、キーマップ、照合、続けて押す形、キーの並びの文字列。公開の型の名前は、それぞれの PR で出す。

**キーと文字の入力の順（KM1b の Grill でオーナーが決定。PR #806 のレビューの 3 点）:**

- **文字になるキー:** 文字を受ける欄にフォーカスがあり、キーが文字になる（Ctrl・Alt・Win が無く、`KeyChar` を持つ）ときは、そのキーをキーマップで引かず、キーのハンドラと文字の入力へ送る。「文字を受ける欄」は、フォーカスしたノードが文字の入力の相手（§4.7 の `ITextInputClient`）を持ち、読み取り専用でないことである。キーが下りた時点では、後から来る文字を欄が受けるかは分からないので、「欄が受けなかったときだけキーマップを試す」形にはしない（行 KM1b の実装で決めた）。Space は文字になるキーなので、欄が先である。Enter は文字にならない。複数行の欄が Enter を取るのは、欄の文脈の行が、文脈の無い行より深いからである（行 KM2 で、欄の編集のキーを欄の文脈の行にする）。途中まで合ったキーがある間（下の「素の文字で始まる並び」）は、欄にフォーカスがあっても、次のキーをキーマップで引く。上の「順」の `PrefersCharacter` の規則を、文字になるキーの全部に広げる。Flutter の形（欄が Space と Enter を止める割り当てを持つ、`packages/flutter/lib/src/widgets/default_text_editing_shortcuts.dart` 326〜329 行目）は採らない。利用者が素の文字のキーを割り当てると、欄ごとに止める行を足さない限り、文字が打てなくなるためである。GPUI は、同じ判定（入力ハンドラが `accepts_text_input` と答えるか）を `prefer_character_input` のキーにだけ使う（`crates/gpui/src/window.rs` 5986〜6008 行目）。エディタのモードで素のキーを割り当てたいアプリは、そのモードの間、欄が文字を受けないと答える。
- **IME の変換中:** 変換中は、キーマップを試さず、キーを IME に渡す（§4.7）。変換中の Enter・Esc・矢印を、既定のキーの動作が取らない。行 KM2 で既定のキーを載せ直すときに、変換を壊さないことをテストにする。
- **素の文字で始まる並び:** 許す（`g g` など。GPUI の `assets/keymaps/vim.json` 96 行目）。文字を受ける欄にフォーカスがある間は、上の規則で文字が先なので、並びは始まらず、欄への文字は遅れない。

**引数のある動作を名前から作る口（KM1b の Grill でオーナーが決定）:** Source Generator が、動作の型の公開のプロパティ（整数、小数、真偽、文字列、列挙）ごとに、名前と値の文字列から設定するコードを生成する。`ActionRegistry` は、名前と引数から動作を作れる。利用者のキーマップの行に、動作の名前と引数を書ける（GPUI は `["picker::ConfirmInput", { "secondary": false }]` の形で、名前と JSON から作る。`assets/keymaps/default-windows.json` 23 行目）。プロパティの型がその 5 種類のほかなら、ビルドの警告にして、その動作は名前から引数つきでは作れない。コードから動作の実体を渡す割り当ては、どの型の引数でも使える。行 KM1a の表は、引数なしのコンストラクタだけを呼ぶ。

**動作の題名（行 B8 の実装の 5 つ目）:** 動作の属性は、題名を持つ辞書のメッセージを名指せる（`TitleMessages`・`Title`）。生成器は、名指した動作の表に題名を読む関数を書き、`ActionRegistry.TitleOf` が題名を返す。名指さない動作は名前を人の読める形にする。規則と誤りは §13.1「コマンドパレット」の「題名」にある。


**既定のキーと動作（KM2 の Grill でオーナーが決定、Issue #812）:** K1 と部品がコードに直書きしているキーを、既定のキーマップの行と動作に載せ直す。実装は行 KM2a・KM2b・KM2c。

- **ボタンの Enter と Space は載せ直さない。** K2 の決定（Enter と Space も載せ直す）を変えた。動作は「頼まれた 1 つの時点」しか持たない。Space は、押した時に押した見た目になり、離した時にクリックする（上の「キーの入力とフォーカス」、Windows の動き）ので、押下と解放の 2 つの時点が要る。GPUI も、ボタンの Enter と Space だけは要素に組み込み、キーマップを通さない（`crates/gpui/src/elements/div.rs` 3016〜3071 行目）。Flutter の `ActivateIntent` は押した時に動き、離した時の形を持たない。アプリが変えたければ、文脈を付けて `space` や `enter` を別の動作に割り当てる（キーマップが先である）。
- **順が変わる。** 今は、Tab・Esc・スクロールのキーは「キーのハンドラが止めなかったときの既定」で、キーのハンドラが先である。載せ直すと、キーマップが先になる（上の「順」）。キーのハンドラで Tab や矢印を止めて自分で使っていた部品とアプリは、自分の文脈の行で上書きする形に変える（深い文脈の行が勝つ）。GPUI と同じ順である。Flutter は、既定の `Shortcuts` をアプリの根に置くので、子孫のキーのハンドラが先になる。その形は採らない。キーマップを 2 か所（キーのハンドラの前と後）で引くことになるためである。たとえば、スクロールできる箱の中で、矢印をキーのハンドラで受けて選択を動かしていたアプリは、そのままだと矢印が `scroll::` に取られる。自分のノードに文脈を付け、その文脈の行で矢印を自分の動作に割り当てる。
- **Core の既定の行は、文脈 `Window` を持つ（PR #813 のレビュー。このマージで決定とする）。** 木は、文脈の並びの先頭に、根の文脈 `Window` を持つ（どのノードにも付けない）。Core の既定の行（下の表の `focus::`・`popup::`・`scroll::` と `menu::OpenContextMenu`）は条件 `Window` を持つので、深さが 1 で最も浅く、部品とアプリのどの文脈の行にも、文脈の無い行にも負ける。したがって、アプリが文脈なしで足した行は、Core の既定に必ず勝つ（`tab` を文脈なしで別の動作に割り当てると、どこでも Tab がその動作になる。PR #813 の再レビュー）。文脈の無い行は「最も深い文脈」として数えるので（上の「キーマップ」）、Core の既定を文脈なしにすると、フォーカスが部品の文脈のノードの子孫にあるとき（メニューの項目、Select の一覧の行、ListBox やツリーの行）、部品の行より Core の `scroll::LineDown` が先に試され、経路の上にスクロールの箱があると、選択が動かずにページがスクロールする。足す順（Core が先、部品が後）に頼る形も採らない。zed の既定のキーマップも文脈の無い `up`・`down`・`tab`・`escape` を持つが、割り当て先は `menu::` で、メニューのハンドラが経路に無ければ誰も受けない。ここの `scroll::` は経路の上の箱が受けるので、受け手がいる場面がずっと広い。
- **動作を受ける所:** Core の動作（下の表の `focus::`・`popup::`・`scroll::`）は、どのノードのハンドラも受けなかったときに、木が受ける。`scroll::` は、経路の上の、その向きにスクロールできる最も近いスクロールの箱が受ける。受ける箱が無いか、端にいて動かなければ、動作は受けられず、キーはキーのハンドラへ進む。部品の動作（`text::`・`menu::` など）は、部品が自分のノードに付けたハンドラが受ける。
- **既定の行を足す所:** 各パッケージ（Core、Primitives）が、自分の既定の行を足すメソッドを公開する。Source Generator が、アプリのモジュール初期化子に、動作の表（上の「登録」）と同じ仕組みで、参照するパッケージのそのメソッドを呼ぶコードを書く。既定の行は、アプリと利用者の行より前に入るので、後から足した行が勝つ。パッケージの間は、依存の順（Core、Primitives、テーマ）に呼ぶ。名前の順には頼らない。アプリが手で呼ぶ形は、呼び忘れが実行時まで見つからないので採らない。`XylemUI.Desktop` は `XylemUI.Primitives` を参照しないので、起動のコードから直には呼べない。Primitives の部品の既定の行は、モジュール初期化子では足さず、部品を初めて作る時に足す（下の「使わない部品の動作を exe に入れない」。Issue #1604）。
- **キーマップが取った Down のキーの Up は、キーのハンドラへ届く（行 KM2a でオーナーが決定、Issue #814）。** 比べた 3 つとも、Up は割り当てと無関係にハンドラへ届く。GPUI は、キーストロークを持たないイベントを、照合を通さずにキーのリスナーへ進める（`crates/gpui/src/window.rs` 6061〜6071 行目）。Avalonia が `KeyBindings` を引くのは `KeyDown` の時だけである（`Avalonia.Base/Input/KeyboardDevice.cs` 262 行目）。Flutter の `SingleActivator.accepts` は `KeyDownEvent` と `KeyRepeatEvent` だけを受ける（`packages/flutter/lib/src/widgets/shortcuts.dart` 576〜581 行目）。
- **KM2a の形（Issue #814）:** Core の動作は `FocusActions.Next`・`Previous`、`PopupActions.Dismiss`、`ScrollActions.LineUp` などの型で、どれも `CoreAction` を継ぐ。`OnAction<ScrollActions.LineDown>` で受けたノードが先に受け、受けないか `Propagate()` したら木が受ける。木が受ける動作は、`CanDispatch` では常に「実行できる」と答える（動くかどうかは聞かない）。既定の行を足すメソッドは、パッケージが `[assembly: DefaultKeyBindings(typeof(X))]` で名指しするクラスの `public static void AddDefaults(Keymap keymap)` で、Core は `CoreKeyBindings`、Primitives は `PrimitiveKeyBindings` である。Source Generator は、アプリのモジュール初期化子に、動作の表の登録の後、`Keymap.RegisterDefaults(X.AddDefaults)` を依存の順に書く（参照し合わないアセンブリの間は名前の順、アプリ自身のものは最後。メソッドが無いか呼べなければエラー XYLEM007）。登録の後に作るキーマップ（`new Keymap()` と `Keymap.Default`）は、どれも既定の行から始まる。`Keymap.Default` は、最初に読んだ時に作る。Issue #1604 で、`PrimitiveKeyBindings.AddDefaults` は、部品の組ごとのメソッド（今の `AddTextField`・`AddTabs` などの形）に分ける。モジュール初期化子が呼ぶ `AddDefaults` は、組に入らない行だけを足し、組のメソッドは部品を初めて作る時に `Keymap` へ登録する（下の「使わない部品の動作を exe に入れない」）。
- **部品のキー（行 KM2b、Issue #816）:** 文字の欄・メニュー・Select・メニューバー・選択の領域・ラジオの組は、自分のノードに部品の文脈（`TextField`、複数行なら `multiline` も、`Menu`、`Select`、`SelectList`、`MenuBar`、`SelectionArea`、`RadioGroup`）を付け、下の表の行（`PrimitiveKeyBindings`）が頼む動作を、ノードの動作のハンドラで受ける。部品が受けられない動作（読み取り専用の欄の編集、1 行の欄の上下、`OnSubmit` の無い欄の `text::Submit`）は受けず、キーの次の行が試される。最後は Core の行である。動作の型は `TextActions`・`MenuActions`・`SelectActions`・`MenuBarActions`・`RadioGroupActions` の中にあり、アプリは部品の文脈の行で、キーを別の動作に割り当てるか外す。部品の動作は、部品ごとに基底の型（`TextAction`・`MenuAction`・`SelectAction`・`MenuBarAction`・`RadioGroupAction`）を持ち、部品はその型に 1 つのハンドラを付ける（Core の内部の `OnActionsOf<T>`。派生の型の動作も受ける）。動作の型ごとに `OnAction<T>` を付ける形は、欄 1 個の割り当てが 5.3 KB から 19.9 KB になり、メニューバーのメニューを開くフレームが約 11 µs 延びたので、採らない（`docs/benchmarks/km2b-part-keys.md`）。公開の `OnAction<T>` は、その型だけを受けるままである。1 つの動作にキーが 2 つある行（切り取り・コピー・貼り付け・やり直し）は、メニューに出すキー（`ctrl-x`・`ctrl-c`・`ctrl-v`・`ctrl-y`）を後に足す。`KeyBindingFor` は、後から足した行を返すためである。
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
| `Window` | `escape` | `popup::Dismiss`（前面のポップアップを閉じる。開いていなければ受けない。どの種類を数えるかは §7「Core の動作」） |
| `Window` | `f6`・`shift-f6` | `popup::ToggleFocus`（開いている一番手前のフォーカスを取らないポップアップと、元のノードの間を行き来する。無ければ受けない。行 PP1。行と名前は決定（[行 PP1 の 2 巡目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）） |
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
| `TextField && candidates` | `up` / `down` / `ctrl-home` / `ctrl-end` / `pageup` / `pagedown` / `enter` / `escape` | `menu::SelectPrevious` / `SelectNext` / `SelectFirst` / `SelectLast` / `select::PageUp` / `select::PageDown` / `menu::Confirm` / `candidates::Close`（候補の一覧が見えている間だけ。§7.3「ポップアップの 3 つの種類」の「種類 2 のキー」、行 PP1。旗と動作の名前は決定（[行 PP1 の 2 巡目の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）） |
| `SearchField` | `escape` | `search::Clear`（検索の欄の文字を消す。文字が空なら止めずに外へ通す。`TextField && candidates` の行より前に足すので、一覧が見えている間は `candidates::Close` が勝つ。§13.1「文字の入力の組」の「Esc」、行 B9） |
| `EditableLabelField` / `EditableLabel` | `escape` / `f2` | `editablelabel::Cancel` / `editablelabel::Edit`（その場で編集できるラベル。編集中の欄の文脈 `EditableLabelField` で Esc は書かずに編集を終え、変換中の文字があれば止めずに IME へ通す。編集していない間のボタンの文脈 `EditableLabel` で F2 は編集を始める。Enter と Space は、行 B1 のボタンのキー（部品のハンドラ）として編集を始め、情報ボタン付きのラベルの情報ボタンでは Flyout を開く（決定、[PR #1533 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1533#issuecomment-7910666012)）。動作と文脈の名前は提案。§13.1「文字の入力の組」の「その場で編集できるラベル」、行 B9） |
| `EditableComboBox` | `alt-down` / `alt-up` / `f4` | `select::Toggle`（開くボタンのある AutoComplete（打てる ComboBox）の一覧を、全部の候補で開くか閉じる。§13.1「文字の入力の組」の「打てる ComboBox」、行 B9、決定（[実装の 5 つ目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7886665752)）） |
| `TextField && TokenField` | `backspace` / `left` | `tokenfield::FocusLastChip`（トークンの欄の文字の頭で（右から左の文字の `left` は、文字の終わりで）選択が空の時、最後のチップへフォーカスを移す。それ以外は `text::DeleteBackward` / `text::MoveLeft` を送り直す。§13.1「文字の入力の組」の「チップの消し方」、行 B9、問い 48） |
| `TextField && TokenField && !candidates` | `enter` | `tokenfield::Commit`（一覧が見えていない時、`FromText` が値を作ればチップにする。作らなければ `text::Submit` を送り直す。問い 70） |
| `TokenChips` | `left`・`up` / `right`・`down` / `backspace`・`delete` | `tokenfield::FocusPrevious` / `FocusNext` / `Remove`（チップの間を動き、最初で止まり、最後の右は欄へ戻る。フォーカスのあるチップを消す。問い 48・49。上と下は PR #1499 の問い 8 で決定） |
| `Menu` | `up` / `down` / `home` / `end` | `menu::SelectPrevious` / `SelectNext` / `SelectFirst` / `SelectLast` |
| `Menu` | `enter`・`space` / `right` / `left` | `menu::Confirm` / `menu::OpenSubmenu` / `menu::CloseSubmenu` |
| `Window` | `shift-f10` | `menu::OpenContextMenu`（アプリケーションキーは、Up でキーのハンドラが開く） |
| `Select` | `alt-up`・`alt-down`・`f4` / `enter`・`space` | `select::Toggle`（一覧の中でも効く） / `select::Open` |
| `Select` | `up` / `down` | `select::Previous` / `select::Next`（閉じたまま値を変える） |
| `SelectList` | `up` / `down` / `home` / `end` / `pageup` / `pagedown` / `enter`・`space` / `tab`・`shift-tab` | `menu::SelectPrevious` / `SelectNext` / `SelectFirst` / `SelectLast` / `select::PageUp` / `select::PageDown` / `menu::Confirm` / `select::CloseAndFocusNext`・`CloseAndFocusPrevious` |
| `MenuBar` | `left` / `right` / `down`・`enter`・`space` / `up` | `menubar::Previous` / `menubar::Next` / `menubar::Open` / `menubar::Open`（`Last = true`） |
| `RadioGroup` | `left`・`up` / `right`・`down` / `ctrl-left`・`ctrl-up` / `ctrl-right`・`ctrl-down` | `radio::SelectPrevious` / `radio::SelectNext` / `radio::FocusPrevious` / `radio::FocusNext`（§13.1「選ぶ組」の「キー」。行 B2a の実装の 1 つ目） |
| `Slider` | `right`・`up` / `left`・`down` / `pageup` / `pagedown` / `home` / `end` | `slider::Increase` / `slider::Decrease`（`IsDirectionReversed` で逆。つまみの位置と押した位置から値への写しも逆になる。§13.1「Slider」） / `slider::IncreaseLarge` / `slider::DecreaseLarge` / `slider::ToMinimum` / `slider::ToMaximum`（§13.1「選ぶ組」の「キー」。行 B2a の実装の 2 つ目。名前は決定（PR #1056 の問い 6）。つまみ（Dial）も同じ文脈を名乗り、この行を使う（行 B2a の実装の 3 つ目）） |
| `Rating` | `right`・`up` / `left`・`down` / `home` / `end` | `slider::Increase` / `slider::Decrease` / `slider::ToMinimum` / `slider::ToMaximum`（評価の値。§13.1「選ぶ組」の「評価」と「キー」。行 B2a の実装の 3 つ目） |
| `SwatchPicker` | `left` / `right` / `up` / `down` / `ctrl-left` / `ctrl-right` / `ctrl-up` / `ctrl-down` | `radio::SelectPrevious` / `radio::SelectNext` / `swatch::SelectUp` / `swatch::SelectDown` / `radio::FocusPrevious` / `radio::FocusNext` / `swatch::FocusUp` / `swatch::FocusDown`（§13.1「選ぶ組」の「見本から選ぶ」と「キー」。行 B2a の実装の 3 つ目） |
| `Dialog` | `enter` / `escape` | `dialog::Confirm` / `dialog::Cancel`（§13.1「ダイアログとフライアウトの組」の「キー」。行 B7 の実装の 1 つ目。`DialogButtons` を持つダイアログの内容の箱が名乗る） |
| `SelectionArea` | `ctrl-a` / `ctrl-c`・`ctrl-insert` | `text::SelectAll` / `text::Copy` |
| `TabStrip && horizontal` / `TabStrip && !horizontal` | `left` / `right`、`up` / `down` | `tabstrip::SelectPrevious` / `tabstrip::SelectNext`（手動の選択の帯ではフォーカスだけを動かす。§13.1「入れ物の組」の「キー」。行 B3） |
| `TabStrip` | `home` / `end` / `delete` | `tabstrip::SelectFirst` / `tabstrip::SelectLast` / `tabstrip::Close`（行 B3） |
| `TabStrip && manual` | `enter`・`space` | `tabstrip::Select`（手動の選択の帯と Stepper。自動の選択の帯では受けずに祖先へ渡す。行 B3） |
| `Tabs` | `ctrl-tab`・`ctrl-pagedown` / `ctrl-shift-tab`・`ctrl-pageup` / `ctrl-shift-pageup` / `ctrl-shift-pagedown` / `ctrl-f4` | `tabs::SelectNext` / `tabs::SelectPrevious` / `tabs::MovePrevious` / `tabs::MoveNext` / `tabs::Close`（行 B3） |
| `Dock` | `ctrl-w` / `alt-1` から `alt-9` / `alt-0` / `f6` / `shift-f6` / `ctrl-alt-left`・`ctrl-alt-right`・`ctrl-alt-up`・`ctrl-alt-down` | `dock::Close` / `dock::SelectTab(n)` / `dock::SelectLastTab` / `dock::NextPart` / `dock::PreviousPart` / `dock::MoveLeft`・`dock::MoveRight`・`dock::MoveUp`・`dock::MoveDown`（できない時は祖先へ渡す。§13.1「ドッキング」の「キー」。行 DK3） |
| `Splitter && horizontal` / `Splitter && !horizontal` | `left` / `right`、`up` / `down` | `splitter::MoveBackward` / `splitter::MoveForward`（区切りの向きに沿った 2 つの矢印。もう一方の 2 つは束縛が無く、祖先へ渡る。§13.1「入れ物の組」の「キー」。行 B3） |
| `Splitter` | `home` / `end` / `enter` / `escape` | `splitter::ToMinimum` / `splitter::ToMaximum` / `splitter::ToggleCollapse`（たためる区画が無ければ受けずに祖先へ渡す） / `splitter::CancelDrag`（ドラッグ中だけ受ける。行 B3） |
| `NavigationView && !horizontal` / `NavigationView && horizontal` | `up` / `down`、`left` / `right` | `navigationview::FocusPrevious` / `navigationview::FocusNext`（左の形の一覧と Flyout と「その他」のメニューは上下、上の形の帯は左右。フォーカスだけを動かし、表示中の項目の端で止まって祖先へ渡す。§13.1「ナビゲーションの組」の「キー」。行 B5） |
| `NavigationView` | `home` / `end` / `enter`・`space` | `navigationview::FocusFirst` / `navigationview::FocusLast` / `navigationview::Invoke`（行 B5） |
| `OverflowList` | `up` / `down` / `home` / `end` | `overflowlist::FocusPrevious` / `overflowlist::FocusNext` / `overflowlist::FocusFirst` / `overflowlist::FocusLast`（動作と文脈の名前は提案。「+N」の一覧の各人の間でフォーカスだけを動かし、端で止まって祖先へ渡す。§13.1「そのほかの組」の「「+N」の一覧」。Issue #1462） |
| `BreadcrumbBar` | `left` / `right` | `breadcrumbbar::FocusPrevious` / `breadcrumbbar::FocusNext`（動作と文脈の名前は提案。帯の「…」と見えている項目の間でフォーカスだけを動かし、端で止まって祖先へ渡す。右から左の向きでは行 P03b6 で入れ替える（§3.5「キー」）。§13.1「BreadcrumbBar」。Issue #1258） |
| `PipsPager` | `left` / `right`（横）、`up` / `down`（縦） | `pager::FocusPrevious` / `pager::FocusNext`（動作と文脈 `PipsPager`・`PipsPagerVertical` の名前は提案。点の間でフォーカスだけを動かし、選択は変えない。端で止まって祖先へ渡す。横の帯は上下を、縦の帯は左右を取らない。右から左の向きでは行 P03b6 で入れ替える（§3.5「キー」）。§13.1「PipsPager」。Issue #1258） |
| `PagerControl` | `left` / `right` | `pager::FocusPrevious` / `pager::FocusNext`（文脈 `PagerControl` の名前は提案。番号のボタンの帯で、「…」を飛ばしてフォーカスだけを動かし、端で止まって祖先へ渡す。右から左の向きでは行 P03b6 で入れ替える（§3.5「キー」）。§13.1「PagerControl」。Issue #1258） |
| `FlipView` | `left`・`up`・`pageup` / `right`・`down`・`pagedown` / `home` / `end` | `flipview::Previous` / `flipview::Next` / `flipview::First` / `flipview::Last`（動作の名前は提案。アニメーションなしでページを替え、端でも受けて動かない。§13.1「一覧とデータの組」の「FlipView」。行 B4） |
| `GridView && !horizontal` / `GridView && horizontal` | `left` / `right` / `up` / `down`（横の格子は上下と左右を入れ替える）、`home` / `end` / `alt-left` / `alt-right` / `alt-up` / `alt-down` | `list::SelectPrevious` / `list::SelectNext` / `list::SelectAbove` / `list::SelectBelow`（矢印と Home・End は、ListBox と同じく Shift で `Extend`、Ctrl で `Keep` の値を持つ） / `list::SelectFirst` / `list::SelectLast` / `list::MovePrevious` / `list::MoveNext` / `list::MoveAbove` / `list::MoveBelow`（PageUp・PageDown、Space、Ctrl+A、Enter は ListBox と同じ動作。§13.1「一覧とデータの組」の「GridView」。行 B4 の実装の 12 番目） |
| `TextField && CodeField` | `tab` / `shift-tab` | `code::Indent` / `code::Outdent`（読むだけの欄と、Tab で移る形の時は受けず、`Window` の行へ通す。行 DV3。提案） |
| `TextField && CodeField` | `ctrl-m`（macOS は `ctrl-shift-m`） | `code::ToggleTabMovesFocus`（行 DV3。`ctrl-m` は[決定](https://github.com/YUKIKEDA/XylemUI/pull/1919#issuecomment-8069097996)、macOS は VS Code から導いた） |
| `CodeField` | `ctrl-g` | `code::GoToLine`（行へ移動の欄を持たない時は受けない。行 DV3。キーは[決定](https://github.com/YUKIKEDA/XylemUI/pull/1919#issuecomment-8111387223)、動作と文脈の名前は[決定](https://github.com/YUKIKEDA/XylemUI/pull/2081#issuecomment-8112290765)） |
| `GoToLineBar` | `enter` / `escape` | `code::ConfirmLine` / `code::CloseGoToLine`（行 DV3。キーは[決定](https://github.com/YUKIKEDA/XylemUI/pull/1919#issuecomment-8111387223)、動作と文脈の名前は[決定](https://github.com/YUKIKEDA/XylemUI/pull/2081#issuecomment-8112290765)） |
| `CodeField` | `ctrl-f`（macOS は `cmd-f`） / `f3` / `shift-f3`（macOS は `cmd-g` / `cmd-shift-g` も） | `find::Open` / `find::Next` / `find::Previous`（検索の欄を持たない時は受けない。行 DV3。名前と Windows のキーは[決定](https://github.com/YUKIKEDA/XylemUI/issues/1893#issuecomment-8303341000)、macOS のキーは zed と VS Code から導いた） |
| `FindBar` | `enter` / `shift-enter` / `escape` / `alt-c` / `alt-w`（macOS は後の 2 つが `cmd-alt-c` / `cmd-alt-w`） | `find::Next` / `find::Previous` / `find::Close` / `find::ToggleMatchCase` / `find::ToggleWholeWord`（行 DV3。名前と Windows のキーは[決定](https://github.com/YUKIKEDA/XylemUI/issues/1893#issuecomment-8303341000)、macOS のキーは VS Code から導いた） |

- 表のキーと動きは、今のコードのもの（§4.9 の欄のキーの表、§13.1 の Menu・Select・MenuBar のキー、上のスクロールのキー）と同じで、変えない。zed と同じ意味のメニューの動作は、同じ綴りにした（`menu::SelectNext`・`SelectPrevious`・`SelectFirst`・`SelectLast`・`Confirm`、`assets/keymaps/default-windows.json` 5〜21 行目）。
- Alt 単独と F10（メニューバーを選ぶ）、Alt+文字（アクセスキー）は、キーマップの後の既定のまま残す（上の「Alt とメニューのキー」）。Alt 単独は、押下と解放の組で決まるので、動作にしない。
- 変換していない欄で Esc を「入力を取り消す」に使う部品（検索の欄、その場で編集するラベル。部品の組 B9）は、欄の文脈の行で `escape` を自分の動作に割り当てる。`popup::Dismiss` は `Window` の行なので、欄の行が勝つ。消すものが無い時（空の検索の欄、確定していない文字の無い NumberBox）は受けず、Esc は外の行（行 B7 のダイアログの取り消し）へ進む（行 B9 の問い 6・14、§13.1「文字の入力の組」）。NumberBox の Up・Down・PageUp・PageDown・Home・End とパスワードの欄の Alt+F8 も、欄の文脈の行にする（§13.1「文字の入力の組」の NumberBox のキーの表と「パスワードの欄」）。
- ボタンの並び（`DialogButtons`）を持つダイアログは、内容の箱が文脈 `Dialog` を名乗り、`escape → dialog::Cancel` と `enter → dialog::Confirm` を持つ（§13.1「ダイアログとフライアウトの組」のキーの表、行 B7 の Grill の 1 巡目の 4、Issue #1065）。`Window` の `popup::Dismiss` より深いので、Esc は取り消しのボタンを押し、背景のポップアップをただ閉じはしない。`dialog::Confirm` は、フォーカスしたノードが Enter で押されるボタンの時は受けない（A1、2026-12-05 にオーナーが決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)）。Popconfirm の中の `dialog::Cancel` は受けず、Esc は `popup::Dismiss` へ進む（§13.1「ダイアログとフライアウトの組」の「キー」）。並びを持たない `Dialog` は、今のとおり `popup::Dismiss` で閉じる。
- **アクセスキーを隠す割り当て:** `alt-f` のような、ウィンドウのアクセスキーと重なる行を足したら、黙って行が勝つ。GPUI も Avalonia も、知らせる仕組みを持たない。

**使わない部品の動作を exe に入れない（Issue #1604 でオーナーが決定、[決定の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7973612270)）:** 部品の動作の作る関数・引数・既定のキーは、その部品を初めて作る時に登録する。名前の表は、今と同じく全部持つ。

- **今の形と量:** アプリのモジュール初期化子が、Primitives の動作 178 個のすべてを登録し（上の「登録」と「既定の行を足す所」）、既定の行を足すメソッドが動作の型を `new` する。そのため、アプリが使わない部品の動作も exe に残る。見本 Buttons の NativeAOT の map（コミット dd4b01fd、`-p:IlcGenerateMapFile=true` が書く map.xml のノードを名前で数えた）で、動作の型の節が 78,812 B、生成した表が 45,858 B、`PrimitiveKeyBindings` が 15,324 B、合わせて約 140 KB で、exe（6,376,448 B）の約 2 % である。Buttons が使う動作は 12 個（`dropdownbutton` 1、`splitbutton` 1、`segmentedbutton` 2、`menu` 8）で、その節は 5,860 B である。
- **名前の表:** 生成器は、Primitives の動作の名前だけの表（文字列の並び）を、今と同じくモジュール初期化子で登録する。表は型を名指さないので、表があっても使わない部品の型は exe に残らない。`ActionRegistry.Names` はこの表から作り、モジュール初期化子の後は変わらない。
- **部品を初めて作る時の登録:** 部品は、プロセスで初めて自分の動作の受け手を付けた時に、その部品の組を登録する（PR #1644。時は下の「登録する時」）。組は、部品がノードに付ける文脈の既定の行（上の表の行）と、その行と部品のハンドラが使う動作の、作る関数・引数を設定するコード・題名・比べるコードである。たとえば Select の組は、文脈 `Select` と `SelectList` の行と、`select::` と行が使う `menu::` の動作を持つ。ほかの部品の中で使われる部品（Select の中の文字の欄など）は、中の部品の関数が自分の組を登録する。登録はプロセスに 1 回で、取り消さない。2 回目からは、部品の関数は静的な真偽値を 1 つ読むだけである。使わない部品の関数は呼ばれないので、その組は NativeAOT の切り詰めで exe から落ちる。
  - **登録する時（PR #1644。内部の選択（アプリから見える違いは無い）。オーナーに聞いた決定ではない）:** 理由: 部品の関数の中で登録しても、受け手を付ける時に登録しても、部品の関数が呼ばれてから受け手が付くまでの間にキーの検索やパレットの一覧は走らない（下の文）ので、アプリが見るキーマップと動作の表は同じである。 部品の関数ごとに登録の呼び出しを書かず、部品が `OnAction<TAction>`・`OnActionsOf<TAction>` で受け手を付ける時（`UiTree.AddActionHandler<TAction>`、下の「登録する口」）に登録する。Primitives のキーを持つ部品は、どれも自分の動作の基底の型で受け手を付けるので（PR #1644 で `OnAction`・`OnActionsOf` の呼び出しを全部数えた）、部品の関数に書くのと同じ時に登録される。`OnAction` は、部品の関数の中で、その場で受け手を付ける（`ElementExtensions.OnAction` が `UiTree.AddActionHandler` を直に呼ぶ）。そのため、部品の関数が呼ばれてから受け手が付くまでの間に、キーの検索やパレットの一覧が走ることはない。キーとパレットは UI スレッドのメッセージの処理から走り、部品の関数の途中には入らないからである。一覧の項目のように後から作る中身も、文脈と受け手を同じ時に付ける（Select の一覧、ページ送りの `PagerRow.Attach`）。ダイアログのボタンの列（`DialogButtons`）は、受け手を付けずに文脈 `Dialog` だけを付けるが、その文脈の行の動作は、ダイアログとフライアウトの面が付けた受け手（`OnActionsOf<DialogAction>`）が受けるので、その時に組がある。受け手の無い面では、行の動作を受けるノードが無いので、組が無くても動きは同じである。部品の関数ごとに書く形は退けた。書き忘れた部品の行が黙って効かず、受け手で登録する形なら、書き忘れが起きないからである。
- **Core とアプリの動作:** Core の動作（`focus::`・`popup::`・`scroll::` など 12 個）は、木が受けるので、今のままモジュール初期化子で全部を登録する。アプリのアセンブリの `[Action]` も、今のままモジュール初期化子で全部を登録する。アプリの動作はアプリのコードが使うものなので、切り詰めて減るものがない。
- **既定のキーの順位は、部品を作る順に依らない:** 既定の行の順位は、ビルドの時に決まる。パッケージの依存の順（上の「KM2a の形」）、パッケージの中での部品の組の順、組の中での行の順の 3 つで、今の `AddDefaults` が足す順と同じになる。行がキーマップに入った時刻は使わない。GPUI は、同じ深さでは後から足した行が勝つ（zed 8dd255c3 の `crates/gpui/src/keymap.rs` 137・216〜217 行目）ので、足した時刻で順位を決めると、後で作った部品の行が先に作った部品の行に勝ってしまう。既定の行は、いつ入っても、アプリと利用者の行より下である（上の「既定の行を足す所」の、後から足した行が勝つ規則は、アプリと利用者の行の間だけに残る）。
- **前から有るキーマップ:** 部品の組を登録すると、その組の既定の行は、それより前に作ったキーマップ（`Keymap.Default` と `new Keymap()`）にも、上の順位の位置に入る。後で作るキーマップは、登録済みの組の行から始まる。
- **部品の前に押したキー:** 部品がまだ無ければ、その部品の文脈のノードも無いので、その部品の既定の行は合わない。キーは今と同じく次の行へ進み、最後はキーのハンドラへ行く。アプリと利用者が名前で足した行（`BindByName`）は、名前が表にあれば、部品がまだ無くても誤りにしない。その行は部品が出た時に効く。部品が出る前にその行のキーが押されたら、受け手のいない動作の行として扱い、次の行を試す。受けるのが部品だけなら、今も、まだ無い部品の動作は作れても受けるノードが無いので、同じ動きになる。ただし `OnAction<TAction>` と Primitives の動作の型は公開なので、アプリが自分のノードで部品の動作を受けることがある（自前のエディタが `text::Copy` を受けるなど）。その時は、`OnAction<TAction>` が受け手を付けた時にその動作の組を登録するので、名前で足した行は今と同じく効く（下の「アプリが受ける部品の動作」）。
- **設定ファイルの打ち間違い:** 表に無い名前は、今と同じく `BindByName` が `FormatException` を投げる。
- **コマンドパレット:** パレットは、今と同じく `ActionRegistry.Names` の名前ごとに動作を作り、`CanDispatch` で絞る（§13.1「コマンドパレット」の「並べる動作」）。一度も作っていない部品の動作は作れないので並ばない。受けるのが部品だけなら、その部品のハンドラは経路のどこにも無いので、今も並ばない。アプリが自分のノードで部品の動作を受けている時は、`OnAction<TAction>` がその組を登録するので、今と同じく並ぶ（下の「アプリが受ける部品の動作」）。部品の名前空間を既定で隠す形（PR #1582 の決定。`text` だけは出す）も変わらない。`text::` の動作が並ぶのは文字の欄にフォーカスがあった時だけで、その時には文字の欄の組が登録されている。
- **フレームの中の登録:** 部品はフレームの組み立ての中で受け手を付けるので（上の「登録する時」）、登録もフレームの中で起きる。割り当てるのは、部品の組ごとに、プロセスで初めて受け手を付けた時だけである。2 回目からは割り当てない。登録は `ActionRegistry` の lock の中で行う。
- **作る関数の形（実装に含める、PR #1624）:** 動作の表は、動作の型ごとの総称の関数（`Register<TAction>`）を使わず、`Func<IAction>` と型ごとの値を総称でない形で持つ。今は動作 1 個につき、`Func<TAction>` の型と、`Register<TAction>` が作るクロージャの型が exe に入る。動作の動きは変わらないが、生成器が書く表の呼ぶ公開の口の署名が変わる。`ActionRegistry.Register<TAction>(string, Func<TAction>, ActionArgumentSetter<TAction>?)` は `Register(string, Type, Func<IAction>, ActionArgumentSetter?)` に、`Title<TAction>(Func<string>)` は `Title(Type, Func<string>)` に、`Compare<TAction>(Func<TAction, TAction, bool>)` は `Compare(Type, Func<IAction, IAction, bool>)` になり、`ActionArgumentSetter<TAction>` は総称でない `ActionArgumentSetter`（`ref IAction` を受ける）になる。3 つとも、アプリではなく生成器が書く表が呼ぶ口である（それぞれの XML docs）。Buttons で exe が 68,096 B 減った（PR #1624 の計測）。
- **減る量（測った値、PR #1644）:** Buttons の NativeAOT の exe は、1 つ目の層（PR #1633、e6023d58）の 6,325,760 B から、2 つ目の層（PR #1644、259c0696）で 6,227,968 B になり、97,792 B 減った。map では 91,268 B 減り、内訳は PR #1644 の本文に書いた。設計の時の見積もり（総称でない形で約 52.7 KB、合わせて約 120 KB）は、上の map の節の大きさから掛け算で出した値で、測った値ではない。総称でない形（PR #1624）の分は main に入っていて、この差には含まない
- **アプリが受ける部品の動作（決定、[#1617 のレビューの後の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7974822379)）:** `OnAction<TAction>` で受け手を付けると、その動作の組も登録する。アプリは何も書き足さない。部品の動作を受けないアプリの exe には、何も増えない。アプリが自分のノードで部品の動作を受ける（自前のエディタが `text::Copy` を受けるなど）と、部品を作らなくても、名前で足した行とパレットの行が今と同じく効く。GPUI は、リンクしたすべての動作を最初から登録するので、この問題が無い（`crates/gpui/src/action.rs` 282〜291 行目）。退けた案: アプリが組を登録する呼び出しを書く（呼び忘れても誤りにならず、行が黙って効かない）。`text` の組だけを、今のままモジュール初期化子で登録する（どのアプリにも入り、ほかの組には同じ問題が残る）。
  - **登録する口（PR #1617 の再レビュー）:** 受け手を付ける公開の口のすべてが、`TAction` の組を登録する。`Element.OnAction<TAction>`、`Element.OnActionsOf<TAction>`（基底の型で受ける形。`TextAction` で受ければ text の組）、`UiTree.AddActionHandler<TAction>`、`XylemApp.OnAction<TAction>`（アプリの動作、§6「キーとフォーカス」の「アプリの動作」）の 4 つである。前の 2 つは `UiTree.AddActionHandler` を通るので、登録はそこと `XylemApp.OnAction` の 2 か所で行う。型で問い合わせる口（`KeyBindingFor<TAction>`・`CanDispatch<TAction>`・`ActionDispatch.IsAvailable<TAction>`）は、受け手を付けないので登録しない。受け手が無ければ `CanDispatch` は今も false で、まだ待っている名前の行のキーは出ない。動作の実体を渡す口（`Dispatch(IAction)`・`Keymap.Bind(string, IAction, …)`・`KeyBindingFor(IAction)`・`CanDispatch(IAction)`）は、型を持たないので登録しない。実体で足した行は、今と同じく組を待たずに効く。型を名指さない受け手（`ActionDispatch.Fallback`）は Core の動作を木が受けるための口で、部品の動作の組は登録しない。
  - **受け手より前に名前で足した行:** 部品の行と同じく、組が登録されるまで待つ。受け手を付けた時に効き始める。
  - **組を見つける形（PR #1644。内部の選択（アプリから見える違いは無い）。オーナーに聞いた決定ではない）:** 理由: `RegisterGroup` は internal で、アプリからは見えず、呼べず、実装もできない。アプリの動作の型は何も書かない。 公開の `IAction` に、既定の実装が何もしない `internal static virtual void RegisterGroup()` を 1 つ足す。内部のメンバーなので、アプリからは見えず、公開の API は増えない。呼ぶのは Core の `UiTree.AddActionHandler<TAction>` と `XylemApp.OnAction<TAction>` だけで、実装するのは Core の内部を見られる Primitives の動作の基底の型（`TextAction`・`MenuAction` など。明示的な実装 `static void IAction.RegisterGroup()`）だけである。派生の型（`TextActions.Copy` など）は、基底の型の実装を受け継ぐ。アプリの動作の型は何も実装せず、空の既定の実装になる。リフレクションは使わない。NativeAOT で、派生の型が基底の型の実装を見つけることは、PR #1644 のプローブを publish して確かめた（PR #1644 の本文）。公開にしない理由は `docs/design-decisions.md` に書いた
- **引数の打ち間違い（決定、[細部の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7973895244)）:** 名前の表は、引数を持つ動作の引数の名前と種類（整数、小数、真偽、文字列、列挙）も持つ。まだ作っていない部品の動作の行でも、`BindByName` が行を読んだ時に、今と同じく引数の打ち間違いを `FormatException` にする。GPUI も、キーマップを読んだ時に引数から動作を作り、失敗は `BuildError` になる（zed 8dd255c3 の `crates/gpui/src/action.rs` 363〜368 行目）。
- **`KeyBinding.ActionName`（決定、同じ記録）:** 行は、動作の名前を返す公開のプロパティ `ActionName` を持つ。キーの設定の画面が、まだ出ていない部品の行も名前で出せるようにするためである。名前で足した行の `Action` は、部品が出るまで null を返す。その間も、動作を外す行（`Action` を null にして足した行）としては扱わない。GPUI の `KeyBinding` は、いつも作った動作を持つ（`crates/gpui/src/keymap/binding.rs` 11・48〜50 行目）。
- **`Keymap.Bindings`（決定、同じ記録）:** 部品の既定の行は、その部品を初めて作った時に `Bindings` に現れる。それより前は並ばないので、アプリは既定の行を `Remove` で外せない。外したい既定の行は、動作を null にした行で外す。null の行は、いつ足しても効く。GPUI でも、行は `bind_keys` で足した時に現れる（`crates/gpui/src/app.rs` 2606 行目）。
- **外のライブラリ（決定、同じ記録）:** XylemUI の外のライブラリ（部品を配るほかのパッケージ）の `[Action]` は、今のままモジュール初期化子で全部を登録する。部品を初めて作る時に登録する仕組みは、XylemUI のパッケージの中だけのもので、公開しない。生成器は、ライブラリの部品がいつ作られるかを知らない。GPUI は、リンクしたすべての動作を `inventory` で登録する（`action.rs` 282〜291 行目）。
- **まだ作っていない部品の動作を名前から作る（決定、[同じ記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7974822379)）:** `ActionRegistry.TryCreate(name)` は false を返し、文の誤りに「その部品がまだ作られていない」と書く。Try の名前の口の決まり（作れなければ false）に従う。パレットは開くたびにすべての名前を試すので、例外を投げる形は退けた。GPUI の `build_action` が `NotFound` を返すのは表に無い名前の時だけで、すべての動作が最初から表にある（`action.rs` 286〜291・351〜362 行目）。
  - テストへの影響: 答えは、同じプロセスでその部品を前に作ったかどうかで変わり、登録は取り消さない。1 つのプロセスで走るテストは、別のテストがその部品を作ったかどうかに依ってしまう。`TryCreate` の答えを確かめるテストは、確かめる前にその部品を作る（作った後の答えを確かめる）か、部品の組を持たない別のテストのプロセスで走らせる。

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
  - チェックの付く項目（zed の `action_checked`、`context_menu.rs` 692〜699 行目）は、部品の組の行で扱う。行 B8 の `MenuCheckboxItem` と `MenuRadioItem` である（§13.1「メニューとツールバーの組」の「メニューの項目の種類」）。
- **引数を持つ動作のキー:** キーの行は、動作の型が同じで、引数も等しいものだけを採る。`menubar::Open`（`Last = true`）を指す項目に、`Last = false` の行のキーを出さないためである。GPUI は値で比べる（`crates/gpui/src/keymap.rs` 108 行目の `partial_eq`。その実装をマクロが型の等しさから作る所は、読んでいない）。
  - 比べるコードは、Source Generator が生成する。名前を付けた動作（`[Action]`）の引数、つまり外から書き込める公開のプロパティを、型ごとの既定の比べ方（`EqualityComparer<T>.Default`）で全部比べる。名前を付けた動作は引数なしで作るので、引数はこのプロパティでしか渡せない。読むだけのプロパティと、外から書けないプロパティは比べない。名前から入れられない型のプロパティ（上の 5 種類のほか）も、比べる。名前から引数を入れるコード（上の「引数のある動作を名前から作る口」）と同じ所に出し、`ActionRegistry` に登録する。動作を書く人は、何も実装しない。
  - 引数の無い動作は、型だけで比べる。名前を付けていない動作も、型だけで比べる。
  - 型で読む `KeyBindingFor<T>()` は、今のまま型だけで比べる。
  - 最初は「動作が `IEquatable<IAction>` を実装していれば、値も比べる」と決めた（KM2c の Grill の Q3）。record が自動で実装するのは `IEquatable<自分の型>` なので、引数のある動作を record で書いた人は、値で比べられると思っても、型だけで比べられる（PR #819 のレビュー）。`Equals(object)` を使う形は採らない。クラスが上書きしていなければ参照の比較になり、引数の無い動作どうしが等しくならない。上書きしているかを実行時に調べるにはリフレクションが要る（§0.1）。オーナーが、生成する形に決め直した。
- **Core の動作:** `CanDispatch` は、木が受ける動作（`CoreAction`）に、いつも真を返していた（行 KM2a）。`CoreAction` が「今、実行すると何かが起きるか」を答え、`CanDispatch(IAction)` がそれを聞く（PR #815 のレビュー）。
  - `focus::Next`・`focus::Previous`: 一番上のフォーカスの範囲（§7.2）に、移れるノードがある。フォーカスの位置では変わらない（フォーカスを取れるノードが 1 つなら、そこへ戻る）。
  - `popup::Dismiss`: Esc で閉じるか、フォーカスを戻すポップアップがある（行 PP1、§7.3「ポップアップの 3 つの種類」の「閉じ方」）。数えるのは、標準のポップアップと、light dismiss がオンの種類 1 と、中にフォーカスがある種類 1（オフでもフォーカスを戻す）である。中にフォーカスの無い、light dismiss がオフの種類 1 と、種類 2（`candidates::Close` で閉じる）は数えない。
  - `popup::ToggleFocus`（行 PP1）: フォーカスが種類 1 の中にある（戻す先がある）か、F6 で数える種類 1（一番上のモーダルが開いていれば、その中にアンカーがあるもの）に、フォーカスできるノードがある。
  - `scroll::…`: 経路に、その向きへ動かせるスクロールがある。
  - 型で読む `CanDispatch<T>()` は、値が無いので、`CoreAction` には今のまま真を返す。
- **部品の動作:** 部品は、動作の基底の型にハンドラを 1 つ付ける（行 KM2b の `OnActionsOf<T>`）。そのままでは、選択が空のコピーも、履歴が空の取り消しも、読み取り専用の欄の貼り付けも「実行できる」になる（PR #817 のレビュー）。`OnActionsOf<T>` に、動作を今受けられるかを答える関数を渡せるようにし、`CanDispatch(IAction)` がそれを聞く。
  - 欄: 切り取り・コピー・貼り付け・すべて選ぶは、§4.9「右クリックのメニュー」の「使える条件」。取り消しとやり直しは、履歴がある。ほかの動作は、ハンドラが受ける条件（読み取り専用の欄の編集は受けない、など）と同じ。
  - 選択の領域: コピーは選択が空でない。すべて選ぶは、加わる葉に文字がある。
  - 候補の一覧（行 PP1、§13.1「候補の一覧」）: `candidates::Close` と、旗 `candidates` の行の `menu::…`・`select::PageUp`・`PageDown` は、一覧が見えている（旗が立っている）。`menu::Confirm` は、さらに選んでいる候補がある。`SelectsFirst` が `false` の一覧で何も選んでいない時の Enter は、一覧を閉じてから欄の `text::Submit` に届く（§13.1「候補の一覧」の「先頭を選ばない一覧」）。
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

**キーを生で受けるモード（行 K3、Issue #1637）:** フォーカスしたノードが、キーを生で受けるモードを Core に足す。モードの間は、キーマップ、アクセスキー、Alt のメニューバーを飛ばし、キーの事象をそのノードに渡す（Grill の 12 巡目、Issue #927 でオーナーが決定）。使うのは、行 B8 のショートカットの入力（§13.1「メニューとツールバーの組」）である。抜け方（Esc を 3 回）と Alt+F4・Alt+Space の扱いは、オーナーが決定した（[Issue #1637 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7977866013)）。「提案」と書いた所は、オーナーの確認待ちである。

**今の道で足りないもの:** キーのハンドラは、アクセスキーとメニューバーの既定の動作より先に呼ばれる（上の「配る経路」の 4）。したがって、フォーカスしたノードのハンドラが止めれば、Alt だけの押下とアクセスキーの組は今も受けられる。今の道で困るのは、次の 4 つである。

- キーマップが取ったキー（上の「順」。Tab、Esc、アプリの `ctrl-s` など）は、ノードに届かない
- 祖先の capture のハンドラが先に止めたキーも、届かない
- 続けて押す形の途中のキーは、キーマップが溜めるので、すぐには届かない
- Alt を押した時のアクセスキーの下線（`ShowAccessKeyCues`）は、ハンドラより前に出るので、止められない

比べた 4 つ（パスの頭は、GPUI が zed v1.25.3 の `crates/`、Avalonia が 12.1.4 の `src/`、Flutter が 3.47.8 の `packages/flutter/lib/src/`、WinUI が microsoft-ui-xaml の 3f2cbed9 の `dxaml/xcp/components/`）:

- **GPUI:** 動作を配る前に呼ばれる横取りの口 `intercept_keystrokes` を持つ（`gpui/src/app.rs` 2579〜2583 行目）。横取りが伝わるのを止めると、キーマップの照合も、溜めることも行わない（`gpui/src/window.rs` 6076〜6093 行目）。口に渡るのは押下だけで、解放は渡らない。修飾キーだけの押下は、1 つの修飾キーを押し、ほかのキーを押さずに離した時に、1 つのキーストロークになる（同 6019〜6048 行目）。
- **Flutter:** フォーカスしたノードのハンドラより先に呼ばれる口 `FocusManager.addEarlyKeyEventHandler` を持つ（`widgets/focus_manager.dart` 1787 行目）。どれかが「受けた」と返すと、ノードのハンドラは呼ばれない（同 2247〜2273 行目）。`HardwareKeyboard.addHandler` は、結果によらず全部のハンドラと次の段に配るので、横取りにはならない（`services/hardware_keyboard.dart` 615〜650・990〜995 行目）。
- **Avalonia:** 横取りだけのための口は無い。`KeyBindings` は、KeyDown を配る前に、フォーカスした要素から親へたどって試す（`Avalonia.Base/Input/KeyboardDevice.cs` 261〜294 行目）。アクセスキーの下線と Alt の記録は、窓の根の Tunnel のハンドラが行う（`Avalonia.Base/Input/AccessKeyHandler.cs` 115〜118・177〜220 行目）。
- **WinUI:** アクセスキーを、要素のキーのイベントよりも先に処理し、アクセスキーが受けたキーは要素に届かない（`ContentRoot/KeyboardInputProcessor.cpp` 142〜152 行目）。

XylemUI は、GPUI と Flutter の「照合より先に受ける」形にする。ただし、受ける相手はフォーカスしたノードだけで、窓やアプリの全体に付ける口は持たない（提案）。フォーカスが離れれば必ず終わるので、消し忘れた横取りがキーを止め続けることが無い。

```csharp
public static class ElementExtensions
{
    // フォーカスしたノードで、モードを始める。始められなければ、何もせず false を返す
    public static bool CaptureKeys(this Element element, KeyHandler onKey, Action<KeyCaptureEnd>? onEnded = null);

    // このノードのモードを終える。モードでなければ何もしない
    public static void ReleaseKeys(this Element element);
}

public enum KeyCaptureEnd : byte
{
    Released,    // ReleaseKeys を呼んだ
    Escaped,     // Esc を続けて 3 回押した
    FocusLost,   // フォーカスがノードから離れた。窓が非アクティブになった時を含む
}
```

- **公開の口にする（提案）:** GPUI と Flutter の口も公開である。アプリが、キーボードの設定の画面を自分の部品で作れる。どちらの関数も UI スレッドで呼ぶ（§2.12）。
- **始める条件（提案）:** ノードにフォーカスがあり、窓がアクティブで、そのノードが使える状態（Disabled でない）で、文字の入力の相手（§4.7 の `ITextInputClient`）を持たず、まだモードでない時だけ始まる。`NodeInput.FocusableWhenDisabled` のノードは、使えない間もフォーカスを持てるが、そのハンドラは呼ばれないので、モードも始まらない。文字の入力の相手を持たないノードには IME がつながらない（`FocusManager.SyncTextInput`）ので、モードの間は変換が起きない。文字の欄で始められないのは、このためである。モードの間にノードが文字の入力の相手を持ったら、モードを終える（`Released`）。
- **始めた時（提案）:** 続けて押す形の途中で溜めたキーを捨て、アクセスキーの下線を消し、Alt だけの押下の記録を消す。
- **終わる道:** 次の 4 つである。どれも、モードを終えてから `onEnded` を 1 回呼ぶ（`onEnded` の形は提案）。`onEnded` の中から新しいモードは始められない（false を返す）。3 回の Esc で抜けた利用者を、部品がすぐ捕まえ直せないようにするためである。
  1. ノードが `ReleaseKeys` を呼ぶ（提案）。ハンドラの中から呼べる。その時のキーは、モードが受けたままにする
  2. Esc を続けて 3 回押す（決定。下の「必ず抜けられること」）
  3. フォーカスがノードから離れる（決定、12 巡目）。ほかの所の押下、`Element.Focus()`、フォーカスを取るポップアップやダイアログが開いた時、ノードが木から外れた・隠れた・Disabled になった・`.Focusable(false)` になった時である。`FocusableWhenDisabled` のノードは Disabled になってもフォーカスを保つが、ハンドラが呼ばれなくなるので、この時もモードを `FocusLost` で終える（提案）。FocusOut は起きない。`onEnded` は FocusOut より先に呼ぶ。破棄している途中の Scope のものは、フォーカスのハンドラと同じく呼ばない（上の「外す・隠す・Disabled にする」）
  4. Alt+Tab などでほかの窓へ移り、窓が非アクティブになる（決定）。アクティブに戻るとフォーカスは戻るが、モードは戻らない（提案）
- **必ず抜けられること（決定）:** Esc を続けて 3 回押すと、モードが終わる。時間の制限は無く、ゆっくり押しても効く。Tab と Shift+Tab は抜ける道にせず、ノードに渡す。既定のキーマップは `tab` と `shift-tab` の行を持つ（上の「既定のキーと動作」）ので、キーの設定の画面でこの 2 つを記録できるようにするためである。数え方は次のとおり（提案）。
  - 部品でなく、Core が数える。ハンドラの書き方によらず、ハンドラが例外を投げても数える。キーマップの行にもしないので、利用者やアプリが行を外して、抜けられなくなることも無い。
  - 数えるのは、修飾キーの無い Esc の Down である。押したままの繰り返しは数えない。間にほかのキーの Down（修飾キーだけの Down を含む）が 1 つでも入ると、0 から数え直す。
  - 初めの 2 回の Esc は、ふつうのキーとしてノードに渡す。3 回目が来るかは分からないので、溜めずにすぐ渡す。3 回目は渡さず、`Escaped` で終える。
  - 渡した 2 回の Esc を記録からどう除くかは、記録を持つ部品が決める。ショートカットの入力の決まりは §13.1「ショートカットの入力」にある。
  - 出方を画面に出し、読み上げでも伝える（決定）。WCAG 2.2 の達成基準 2.1.2 も、矢印や Tab などの普通の方法で出られない時は、出方を利用者に知らせるように求める。Core は知らせる手段を持たないので、伝えるのは使う部品であり、`CaptureKeys` の XML の文書にそのことを書く。
- **渡すキーの事象（提案）:** 今の `KeyEvent` をそのまま使い、そのノードの `onKey` 1 つだけに渡す。capture も bubble も通さず、`StopPropagation` は何も変えない。どのキーも、ほかの所では何も起こさない。
  - Down と Up の両方、修飾キーそのものの Down と Up、繰り返しの Down（`IsRepeat`）を渡す。修飾キーの Down と Up は、押している間だけ部品が見せるために渡す。ショートカットの入力は、修飾キーだけの押下を記録しない（§13.1）。
  - モードを始めたキーの Up（Enter で始めた時の Enter の Up など）は、Down の無い Up として届く。モードを終えたキーの Up は、普通の道を通る。Alt だけの押下の記録は、終わる時にも消すので、モードの中で押した Alt をモードの後で離しても、メニューバーは選ばれない。
  - AltGr は、今と同じく左の Ctrl と右の Alt の 2 つの Down で届き、文字のキーには `PrefersCharacter` が立つ（上の「Win32 のメッセージ」）。
  - 受けた Down は翻訳しないので、`WM_CHAR` は生まれない（上の「OS に返す値」）。キーを経ずに届く文字（`SendInput` の `VK_PACKET` など）は、モードの間は捨てる。
- **ほかの状態との関係（提案）:** アプリ内のドラッグの間の Esc は、今と同じくドラッグが先に受けて取り消す。上の 3 回にも数えない。開いているポップアップやダイアログの中のノードがモードの時、Esc はポップアップを閉じず、ノードに渡る。
- **Alt+F4 と Alt+Space（決定）:** ほかのキーと同じくノードに渡し、窓を閉じず、システムメニューも開かない。受けた `WM_SYSKEYDOWN` は、翻訳もせず `DefWindowProc` にも渡さない。GPUI（`gpui_windows/src/events.rs` 437〜441 行目、`gpui_windows/src/platform.rs` 502〜516 行目）と Avalonia（`Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 987〜990 行目）も、受けたキーを OS に渡さない。Flutter は、`WM_SYS*` を、受けたかどうかによらず OS に渡す（`engine/src/flutter/shell/platform/windows/keyboard_manager.cc` 96〜99・218〜220 行目）。窓を閉じたい利用者は、先にモードを抜ける。
- **OS が先に取るキー（提案）:** Ctrl+Alt+Del、Alt+Tab、Windows キーを含む組のうち OS が使うものは、届かない。Windows キーを含む組は OS のために予約されている（Microsoft Learn の `RegisterHotKey` の頁の `MOD_WIN`）。低いレベルのキーボードのフック（`WH_KEYBOARD_LL`）で取ることはしない。GPUI・Flutter・Avalonia の、上の版の Windows の層にも、フックを付ける所は無い。Alt+Tab では、Alt の Up が届かないまま終わることがあるので、部品は `FocusLost` で、押している途中の修飾キーを捨てる。
- **読み上げソフトが先に取るキー（提案）:** NVDA の操作（既定では Insert を修飾キーにする組）は、NVDA が取るので届かない。NVDA+F2 を押すと、NVDA は次のキーをアプリに渡す（NVDA のユーザーガイド「Pass next key through」）。XylemUI からは変えられない。
- **費用（提案）:** 窓ごとの `WindowInput` が、モードのノードと 2 つの関数を 1 組だけ持つ。ノードごとの欄は足さない。モードを使わないアプリの、キー 1 回の割り当ては増やさない。モードの間のキー 1 回も 0 B にする（始める時の関数の分は割り当てる）。
- **確かめ方（§12.1 の層。提案）:**
  - `XylemUI.Core.Tests`: モードの間、キーマップの行のキー、続けて押す形の初めのキー、Alt だけの押下、Alt+文字、F10、Tab、Esc がノードに届き、動作、祖先のハンドラ、アクセスキー、メニューバー、下線のどれも働かないこと。終わった後は、どれも元どおりに働くこと。4 つの終わる道と `KeyCaptureEnd` の値、`onEnded` が 1 回だけで FocusOut より先であること。Esc の 3 回は、間を何秒空けても終わり、ハンドラが投げても終わり、間に別のキーを挟むと数え直し、繰り返しでは終わらないこと。始められない場合。モードを使わない時と、モードの間のキー 1 回の割り当て
  - `XylemUI.Platform.Windows.Tests`（窓を開くので CI）: この行で OS の層は変えない。Core が受けたと返した `WM_SYSKEYDOWN` の Alt+F4 で窓が閉じないことは、今ある `Win32WindowKeyboardTests.KeyMessage_Handled_ReturnsZero` が確かめている。受けなかった Alt+F4 で窓が閉じることは、`DefWindowProc` が本物のキーボードの状態を読むので、`SendMessage` のテストでは確かめられない（同じテストの注記）

### 7.1 フォーカス順序

**フォーカスナビゲーションのデフォルトはUIツリー順（§2.5のアリーナにおける`FirstChild`/`NextSibling`の並び）とし、BiDiはこの順序決定に関与しない。** BiDi論理順はテキストノード内部でのみ意味を持つ。明示的なタブインデックス（`TabIndex`スタイルプロパティ）による上書きを許可するハイブリッド方式とする。視覚的な配置とツリー順が乖離するレイアウト（CSSの`order`相当の視覚並び替えを使った場合等）でのみ、明示的な上書きが必要になる。

**K1 の決め方（K1 の Grill、Issue #351）:** Tab で止まるのは、§7「キーの入力とフォーカス」のフォーカスできるノードである。その並びは、`TabIndex`（`.TabIndex(int)`、既定 0）の小さい順、同じ値どうしは木の前順（`FirstChild` / `NextSibling`）である。Tab は今のノードより後ろで最初のノード、Shift+Tab は前で最後のノードへ動かし、どちらも端で反対の端へ戻る。フォーカスが無ければ、Tab は先頭、Shift+Tab は末尾から始める。`Hidden` の部分木と Disabled の部分木は、中へ入らずに飛ばす。`.TabStop(false)` のノード（行 B1、PR #997 の問い 11 で決定。§13.1「ボタンの組」の「フォーカスは取れるが Tab では止まらない」印）は、フォーカスできても Tab と Shift+Tab では飛ばす。押下と `Element.Focus()` ではフォーカスを取る。部品が自分の矢印のキーのハンドラで `Element.Focus()` を呼ぶ時も取る。メニューの上下キーのように Tab の順で動かすキーでは飛ばす（行 B1 の実装でオーナーが決定、Issue #996 のコメント 7432082885）。

- GPUI と同じく、`TabIndex` の値の組と木の順で並べる（`tab_stop.rs` 39〜59・78〜101 行目、既定 0 は `gpui/src/window.rs` 538〜560 行目、端で戻るのは `tab_stop.rs` 112〜132 行目）。Avalonia も、同じ `TabIndex` の中は木の順で、無ければ次に大きい `TabIndex` へ進み、TopLevel の `Cycle` で端に戻る（`Navigation/TabNavigation.cs` 422〜475 行目、`TopLevel.cs` 159 行目）。Avalonia の既定は `int.MaxValue` で、値を付けたノードが付けないノードより先になる（`KeyboardNavigation.cs` 11〜15 行目）。XylemUI は GPUI の 0 にし、先にしたいノードには負の値を付ける
- Flutter の既定は位置から読む順（`ReadingOrderTraversalPolicy`、`focus_traversal.dart` 2049 行目）で、採らない（上の「UIツリー順」）
- 求め方は、木を §2.6 の走査器で 1 回たどり、(TabIndex, 前順の番号) が今のノードの組より大きいものの最小（Shift+Tab は小さいものの最大）を覚えるだけにする。並べた一覧を作らず、割り当てない。費用は木のノードの数に比例し、10,101 ノードでの 1 回を `input` で測る（Tab は 1 回のキーで 1 回）
- `.TabStop(false)`（行 B1）のノードは、Tab と Shift+Tab では止まらないが、今のノードとしては順の中の位置を持つ。そのノードから押した Tab は、順の続きへ進む。走査は Disabled の部分木へ降りない。`.FocusableWhenDisabled()` を付けた Disabled のノードは止まる先になるが、その下の Disabled の部分木へは降りない。その部分木の子の上の押下は、印の付いたノードにフォーカスを渡す（行 B1 の実装でオーナーが決定、Issue #996 のコメント 7432082885）
- 仮想化のコンテナの境界（§3.4.2 の `IVirtualizedFocusHost`）は、仮想化を入れる行 P02e で、この走査に足す。走査が仮想化した箱を出ようとして、作った範囲の先にまだ項目があるときは、箱に次の行を作らせてから走査を続ける（§3.4「P02e で入れる形」の「キーボードでの移動」）
- WebView（§5.0.6）は 1 つのフォーカスできるノードとして順に入る。Tab で入る時は、WebView2 の `MoveFocus` に向き（NEXT か PREVIOUS）を渡して頁の最初か最後の要素に入れ、頁から Tab で出る時は `MoveFocusRequested` を受けて、このノードの次か前へ移す（WinUI 3 と同じ形。microsoft-ui-xaml@316f5db7 の `controls/dev/WebView2/WebView2.cpp` 632〜694 行目。[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072543930)）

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

**P02d で入れる形（P02d の Grill の Q6、Issue #547）:** スコープは、ポップアップ（§7.3）を開くたびに 1 つ積む。ただし、一時のポップアップ（Tooltip、§7.3 の `PopupOptions.IsTooltip`）は積まない。積むと、Tooltip が出ている間、Tab が空のスコープで回る（行 P02d2）。ドラッグの像（§7.3 の `PopupOptions.IsDragImage`）も積まない。像はフォーカスを取らない（行 DD1）。行 PP1 の 2 つの種類も、開いた時には積まない。フォーカスを取らない種類は、中にフォーカスが入った時に積み、候補の一覧の種類は積まない（§7.3「ポップアップの 3 つの種類」）。持ち主はポップアップの根のノードで、親は開いた側のノードが入っているスコープである。比べた 3 つは次のとおり。
- Flutter は、ルートごとに `FocusScopeNode` を持ち（`widgets/routes.dart` 1095・1201 行目）、閉じたら、スコープが覚えたフォーカスの履歴をさかのぼって戻す（`widgets/focus_manager.dart` 1503〜1523 行目）
- GPUI は、開く前にフォーカスしていた要素を覚えて戻す（`ui/src/components/popover_menu.rs` 281〜293 行目、`workspace/src/modal_layer.rs` 160・254〜258 行目）
- Avalonia は、ウィンドウ内のポップアップの Tab を `Cycle` にする（`Avalonia.Controls/Primitives/OverlayPopupHost.cs` 32〜33 行目）

XylemUI の規則:
- **Tab:** 一番上のスコープの中だけで、§7.1 の順に回る。端では、そのスコープの反対の端へ戻る。モーダルでもメニューでも同じである。スコープの Tab の順には、そのスコープにアンカーがある、開いているフォーカスを取らない種類（行 PP1）の中身を、アンカーの後に挟む（§7.3「ポップアップの 3 つの種類」の「キーボードで入る」）
- **戻す先:** 積んだときにフォーカスしていたノードを `RestoreTo` に覚える。閉じたら、そのノードがまだフォーカスできれば戻す（GPUI の形）。できなければ、1 つ下のスコープ（その前に開いたポップアップか、ウィンドウ）が最後にフォーカスしたノードに戻す（Flutter の履歴の形を予備にする）。どちらもできなければ、フォーカスを外す。外を押して閉じたときは、先に戻してから、その押下を配る（§7.3「閉じ方」）。押下が当たったノードは、§7「押したときのフォーカス」のとおりフォーカスを取る
- **`IsModal`:** モーダルのスコープが積まれている間は、その外のノードへのフォーカスの移動（`Focus()`、押下、Tab）を断る。外のノードの `Focus()` は false を返す。外のノードにあったフォーカスは、開いた時に外す（上の「戻す先」のとおり、閉じた時に戻す）。フォーカスできる物が無いモーダルや、窓が非アクティブの間に開いたモーダルでも、キーと IME が後ろの欄に届かないようにするためである（Issue #1160）。ポインタは、モーダルの根が窓全体のヒット領域を書いて遮る（§7.3「閉じ方」）
- **ダイアログ（行 B7）:** ダイアログを開いた時の最初のフォーカスは、本文の最初のフォーカスできるノード、既定のボタン、並びの最初のボタンの順で、壊す確認は一番害の少ないボタンである（§13.1「ダイアログとフライアウトの組」の「最初のフォーカス」、行 B7 の Grill の 1 巡目の 7）。ダイアログの上にダイアログを重ねると、モーダルのスコープが 2 つ積まれ、Tab と `IsModal` の断りは一番上のスコープで決まる。閉じると、上の「戻す先」のとおり 1 つ下のダイアログの `RestoreTo` へ戻る（1 巡目の 6）
- **キーの経路:** キーは、スコープの境界でも止めない（§7.3「イベントの経路」）
- **モーダルの後ろと支援技術（Issue #1747）:** 支援技術の操作（クリック、値の書き込みなど）も、モーダルの後ろのノードには届かない。支援技術が後ろに何を見るかは、§4.4.1「モーダルの後ろ」にある
- **閉じる動き:** 閉じる動きの間（§7.3「動き」）は、スコープの中のノードがフォーカスできない。スコープは、閉じ始めたときに外す

### 7.3 ポップアップ（メニュー・フライアウト・ツールチップ・ドロップダウン）

主なフレームワークの方式は2つに分かれる。描画エンジンを自前で持つ Flutter（`Overlay`）と GPUI は、ウィンドウ内に重ねて描く方式で、ウィンドウの外へははみ出せない。デスクトップで成熟した WPF・Avalonia・WinUI 3・Qt は、最終的に別の OS ウィンドウとして出す方式に行き着いている。Avalonia は出す先を抽象化し、デスクトップでは別ウィンドウを既定、`OverlayPopups` 指定やモバイル/ブラウザではウィンドウ内オーバーレイを使う。

**採用: Avalonia と同じ構造にする。** ポップアップを出す先を `IPopupHost` で抽象化し、2つの実装を持つ。

| 実装                | 内容                                                                                     | 時期                                          |
| ------------------- | ---------------------------------------------------------------------------------------- | --------------------------------------------- |
| `OverlayPopupHost`  | メインウィンドウと同じスワップチェーンに重ねて描く。ウィンドウ外へははみ出せない         | v0.2 / G1                                     |
| `WindowedPopupHost` | 枠なしの別 OS ウィンドウ（Windows ではアクティブにならないポップアップウィンドウ）に描く | v1.0 までに 3 つの OS。デスクトップの既定にする |

ポップアップごとに出す先を指定できる（Avalonia の `OverlayPopups` 相当）。

**WebView の上（§5.0.6 の決定 2、2026-12-23 にオーナーが決定、[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)）:** WebView のある窓では、窓の中に描くポップアップ（`OverlayPopupHost`）の根を、WebView の visual の上に置く透明の層に描く。主の木の中で WebView より後に描く兄弟は、WebView の下になる。別ウィンドウのポップアップは、もともと上に出る。別ウィンドウを作れない環境では自動的にオーバーレイへフォールバックする（§11.2）。

**3 つの OS とも v1.0 で別ウィンドウ（D3 の Grill、Issue #441）:** Windows で別ウィンドウを既定にした理由（メニューがウィンドウの端で切れる）は、どの OS にも当てはまる。Avalonia は 4 つのバックエンドすべてで別ウィンドウのポップアップを持つ（Win32 の `WindowImpl.cs` 654 行目、X11 の `X11Window.cs` 1431〜1432 行目、macOS の `native/.../OSX/PopupImpl.mm`、Wayland の `src/Avalonia.Wayland/PopupImpl.cs`）。Flutter 3.47.8 も、実験として 3 つのデスクトップに同時に入れた（`widgets/_window.dart` 779・921 行目）。GPUI は Wayland だけで、ほかは「まだ入れていない」として窓の中に描く（`crates/gpui_windows/src/window.rs` 443〜446 行目）。macOS は行 P06、Linux（Wayland の xdg_popup、X11）は行 P04 と P05 で、それぞれの OS の窓の扱いと一緒に入れる。行 P10 で既定にする。

**P02d の決め方（P02d の Grill、Issue #547）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。以下、Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/` から、GPUI と zed は `crates/` から書く。#365 で手間だけを理由にしていた 2 つの判断（独立した描画ルートにすること、v0.2 で別ウィンドウを必須にしないこと）は、下の Q1 と Q2 の理由に置き換えた。

**ポップアップは独立した描画ルートである（Q1）。** どちらに出す場合でも、ポップアップは自分のレイアウトの根・`DisplayList`（ヒット領域を含む、§5.0）・`FocusScope`（§7.2）を持つ。Reactive graph・`ScopeArena`・木のアリーナは主の木と共有し、ポップアップの内容は開いた側の Scope の子が持つ。理由は次の 2 つである。
- 比べた 3 つとも、ポップアップのレイアウトを開いた側から切り離している。Flutter は `Overlay` の子に窓の大きさを tight な制約で渡す（`widgets/overlay.dart` 1466〜1484 行目）。GPUI の右クリックのメニューは `prepaint_as_root`（`layout_as_root` の後に prepaint）で、ツールチップは `layout_as_root` で、自分を根にして測る（`editor/src/element/mouse.rs` 346 行目、`gpui/src/window.rs` 3814 行目）
- v1.0 で 3 つの OS の既定にする別ウィンドウ（上の D3）を出荷している Avalonia は、別ウィンドウの `PopupRoot` を、レイアウト・描画・入力・フォーカスを自分で持つ TopLevel にしている（`Avalonia.Controls/PresentationSource/PresentationSource.cs` 22〜45 行目）

ウィンドウ内に重ねる実装では、3 つとも主の木の中に置く。Flutter は `_RenderTheater` の子（`widgets/overlay.dart` 1194 行目）、GPUI は同じフレームの最後に描く `deferred`（`gpui/src/elements/deferred.rs` 15〜16・65 行目）、Avalonia は窓の木の `PopupOverlayLayer`（`Avalonia.Controls/Primitives/VisualLayerManager.cs` 57〜65 行目）である。XylemUI は、ウィンドウ内でも別ウィンドウと同じ境界を持つ。

- **v0.2 の形:** ポップアップの根は、同じ `UiTree` の中で親を持たない 2 つ目以降の根（`Box`）である。`WindowFrames` は根の並びを持ち、レイアウトは主の根の後に、開いた順に根ごとに走らせる。根には窓のクライアント領域の大きさを tight な制約で渡し（Flutter と同じ）、内容は根の中で「置き場所」の位置に置く。内容は、窓の大きさを上限にした制約で測る
- **別ウィンドウは P10（Q2）:** v0.2 はウィンドウ内に重ねる方式（`OverlayPopupHost`）だけにし、ダイアログもウィンドウ内のモーダルにする。別ウィンドウ（`WindowedPopupHost`）は行 P10 で入れる。P10 で別ウィンドウをデスクトップの既定にしても、行 B7 のダイアログ・Drawer・メッセージと確認のダイアログ（モーダル）は窓の中に出す（行 B7 の Grill の 1 巡目の 5、Issue #1065）。Flyout・Popconfirm・ホバーカードは、メニューと同じく P10 の既定に従う。理由は次の 2 つである
  - 安定版の Flutter と GPUI は、メニューもダイアログもウィンドウ内で出荷している。Flutter の別ウィンドウは `windowing` のフラグの裏の実験で（`foundation/_features.dart` 23 行目）、`menu_anchor.dart`・`tooltip.dart`・`dialog.dart` のどれも使わない。GPUI の `AnchoredPopup`（`gpui/src/platform.rs` 2714〜2720 行目）は、gpui の外のどこからも作られていない
  - 別ウィンドウは、ほかの窓と同じグリフアトラスを使う。行 P10 の未決事項だったが、行 MW1 が引き取り、全部の窓で 1 つにすると決めた（2026-12-26 にオーナーが決定、§6.0.1「デバイス、アトラス、資源」）。別ウィンドウのポップアップの節は持ち主の窓の a11y の木に入れる（§6.0.1「ポップアップの窓の a11y」）
- **表示リスト（Q15）:** 根ごとに `DisplayList` を持ち、作り直すのは、自分の部分木のノードに描画の印かレイアウトがあった根のリストだけである。主のリストを作り直すフレームでは、置き場所を求め直したポップアップのリストもすべて作り直す。ポップアップのリストだけを作り直すフレームでは、グリフアトラスのフレームを進めない（`GlyphAtlas.BeginFrame` を呼ばない、§5.0「フレームの中身」の手順 4）。進めると、作り直さなかった主のリストのグリフの場所が、使われていないものとして追い出されうるためである。進めないので、アトラスが上限にあると、場所はどれも今のフレームで使われたままで、ポップアップの新しいグリフは断られる。そのフレームで断られたグリフがあれば、次のフレームで主のリストも作り直す。そのフレームはアトラスのフレームを進めるので、ポップアップが前に描いていたグリフの場所を追い出せ、断られたグリフは 1 フレーム遅れて描かれる（PR #552 のレビュー）。描画先は、主のリストの上に、ポップアップのリストを開いた順（後に開いたものほど手前）に重ね、1 回 Present する。ただし、一番上のモーダルの外にアンカーがあるフォーカスを取らない種類（行 PP1）は、そのモーダルの後ろに入れる（下の「ポップアップの 3 つの種類」の「重なり」）。`IRenderTarget.Draw` はリストの並びを受け取り、消す色で消すのは最初のリストの前だけである（§5.0）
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
  - **置かれた辺（行 B6。[Issue #1522](https://github.com/YUKIKEDA/XylemUI/issues/1522) でオーナーが決定。名前と細部は、設計の PR #1523 の提案 1〜6 を[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1523#issuecomment-7910427009)）:** ポップアップの中身は、反転とずらしの後に実際に置かれた辺と、アンカーの中心がその辺のどこに当たるかを、描く時に読める。TeachingTip の指す三角（§13.1 の行 B6）のための口である。中身を作っている間（`render` の中）に `PopupPlacedSide.Read()` でハンドルを 1 つ取り、`Draw` の関数（§5.0）がフレームごとにその `Side` と `AnchorAt` を読む
    - 辺（`PopupSide`）は、ポップアップの辺のうちアンカーに向いた辺である。下に置いたポップアップは `Top`、上は `Bottom`、右は `Left`、左は `Right` になる。軸ごとに、反転の後のアンカー（矩形の点）と重力が同じ向き（どちらも始まりか、どちらも終わり）なら、ポップアップはその軸でアンカーの外にある。外にある軸がちょうど 1 つなら、その軸の辺にする。角と角の置き方（`AtPoint` のように両方の軸で外）と、どちらの軸でも外にない置き方（`Center`、重なる置き方、`Fill`、窓の根の中に置く対象の無い TeachingTip）は `None` で、三角は描かない（Issue #1522 の問い 3）。WinUI も、対象の無い TeachingTip と置き方が Auto になった時は三角を出さない（microsoft-ui-xaml `3f2cbed9` の `controls/dev/TeachingTip/TeachingTip.cpp` 295〜304 行目）。外にある軸でも、ずらしと縮小の後の矩形がその軸でアンカーの矩形と重なる時は `None` にする（三角がアンカーの中に入るため。PR #1523 の提案 3 で決定）
    - `AnchorAt` は、アンカーの矩形の中心の、辺に沿った軸の座標から、置いたポップアップの枠の始まり（`Top`・`Bottom` は左の端、`Left`・`Right` は上の端）を引いた論理画素である。丸めないので、ずらしの後は 0 より小さくも、辺の長さより大きくもなる。角の丸みに合わせて丸めるのは、三角を描くテーマである（問い 2）。`None` の時は 0 である（原点と 0 は PR #1523 の提案 2 で決定）。Fluent v9 も、置いた側（`data-popper-placement`）と、arrow middleware が出す辺に沿った位置の両方で矢印を置く（`react-positioning/library/src/createPositionManager.ts` 125〜149 行目、`utils/writeArrowUpdates.ts` 12〜17 行目、`createArrowStyles.ts` 103〜119 行目。`1f59fc2`）
    - 時機: 2 つの値は、上の置き場所を求める時（`WindowFrames.PlacePopups`）に書き、表示リストはその後に作るので、反転したフレームの `Draw` は同じフレームで新しい辺を読む（問い 1）。値だけが変わり枠の位置が変わらない時も、そのポップアップの表示リストを作り直す。ほかのポップアップの中にあるアンカーが、窓の端までずらしたポップアップの辺に沿って動いた時がこれに当たる。このフレームは主のリストを作り直さないので（上の「表示リスト」）、枠が動かなければリストも作り直されない（PR #1523 の提案 6 で決定）。開いてから初めて置くまでは `None` と 0 で、開くたびにそこへ戻る（提案 5 で決定）。三角は layout に入らない。Fluent v9 の矢印も `position: absolute` で layout に関わらない（`createArrowStyles.ts` 73〜74 行目）
    - 費用: ハンドルは、ポップアップ（`Popup` の呼び出し 1 つ）ごとに、初めて `Read` した時に 1 つ作り、開き直しても同じものを返す（PR #1523 の提案 5 で決定）。フレームでは浮動小数 1 つと enum 1 つを書いて読むだけで、確保しない。辺は、中身がハンドルを取ったポップアップの分だけ求める。取らないポップアップは、置き場所を求めても辺を求めない（PR #1526 のレビューの O1。PR #1549 の提案 4 で決定、[PR #1549 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7932953305)、[決定の記録](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7933316754)）
    - スレッド: `Read` は UI のスレッドで、中身を作っている間だけ呼べる。外で呼ぶと `InvalidOperationException` を投げる（PR #1523 の提案 4 で決定）。`Side` と `AnchorAt` も UI のスレッド（`Draw` の中）で読む（§2.12）
- **閉じ方（Q4）:**
  - **メニュー（モーダルでないポップアップ）:** 外を押したら閉じる。その押下は下のノードにも届く。Flutter の `MenuAnchor` の既定（`consumeOutsideTaps: false`、`material/menu_anchor.dart` 258 行目）、Avalonia の `ContextMenu`（`Avalonia.Controls/ContextMenu.cs` 314〜315 行目、`Primitives/Popup.cs` 902〜917 行目）、GPUI の `on_mouse_down_out`（`gpui/src/elements/div.rs` 263〜275 行目）と同じである。`PopupOptions.ConsumeOutsidePress` で、押下を消費する側にできる（Avalonia の flyout の既定）。届けるときは、閉じたポップアップを除いて同じ押下を当て直し、次のフレームを待たない
  - **モーダル:** 根が窓全体のヒット領域を書き（`BlocksPointer`、§7「遮る印」）、後ろへの押下・ホバー・ホイールをすべて遮る。開いてから最初に描くまでは、ヒット領域のリストがまだ無いので、窓のどこでも根に当たったとみなして遮る。その間の押下は、背景を押して閉じる設定でもポップアップを閉じない（[PR #1734 でオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1734#issuecomment-7990139213)）。利用者がまだ見ていないダイアログが、見えないまま消えることを防ぐ。Flutter も、フレームの間に route を足した時は、次のフレームまでポインタを吸収する（`widgets/navigator.dart` 5908〜5923 行目、3.47.8）。Flutter の `ModalBarrier`（`HitTestBehavior.opaque`、`widgets/modal_barrier.dart` 441 行目）、GPUI の `ModalLayer` の背景（`occlude`、`workspace/src/modal_layer.rs` 288〜330 行目）と同じである。背景を押して閉じるかは `DialogOptions.DismissOnBackdropPress` で選び、既定は閉じない。`Popup` を `IsModal` で直接使うときは `PopupOptions.DismissOnOutsidePress` で選び、既定（null）はモーダルなら閉じず、モーダルでなければ閉じる。Avalonia の `ShowDialog` は持ち主の窓を OS の側で使えなくし（`Avalonia.Controls/Window.cs` 1195〜1207 行目）、外を押しても閉じない
  - **行 B7 の部品:** Flyout（フォーカスを取るか取らないかで外の押下を消費するかが変わる）、Popconfirm（外の押下と Esc は取り消し）、Drawer（背景の押下で閉じるのが既定）、ホバーカード（アンカーとカードの両方から離れて閉じる）の閉じ方は、§13.1「ダイアログとフライアウトの組」の「閉じ方」の表にある（行 B7 の Grill の 1 巡目の 11）。ボタンの並びを持つダイアログの Esc は、§7「既定のキーと動作」の文脈 `Dialog` の行で取り消しのボタンを押す
  - **ほかの閉じる時機:** メニューは、Esc、窓が非アクティブになったとき（Avalonia の `Popup.cs` 994〜1033 行目）、アンカーの祖先のスクロールの箱がスクロールしたとき（Flutter の `widgets/raw_menu_anchor.dart` 512〜570 行目）に閉じる。モーダルは Esc だけで閉じ、窓が非アクティブになっても閉じない。Avalonia のダイアログも別の窓で、持ち主が非アクティブになっても閉じない（Q4 の推奨は「どちらも」と書いたが、設計を書くときに、ダイアログを Alt+Tab で閉じる誤りと分かって直した）。モーダルの後ろはスクロールできないので、スクロールでも閉じない
  - 開発者の道具で「開いた物を閉じない」を入れている間は、窓の非アクティブ化と外の押下では閉じない（§12.6「画面」、行 DT4b）
  - 外の押下で閉じた時は、閉じた後に、そのポップアップの `PopupBlock.OutsidePressed`（内部）を、押下が当たったノードを渡して呼ぶ。押下を消費するポップアップでも、開いた側が閉じ方に応じて動ける。日付と時刻の欄は、ここで打った日時を読む（§13.1「カレンダーのボタン（行 B12a）」）
  - ポップアップが自分で閉じたら、開閉の signal に false を書く。開いた側のノードが木から外れたら、ポップアップも閉じる（開いた側の Scope が持つため）
  - ドラッグの像（`PopupOptions.IsDragImage`）は、外の押下・Esc・窓の非アクティブ化・アンカーの祖先のスクロールのどれでも閉じない。閉じるのは、そのドラッグが終わったときだけである（§7「ドラッグ＆ドロップ」、行 DD1）
  - 行 PP1 の 2 つの種類は、ここの規則と違う閉じ方を持つ。フォーカスを取らない種類は light dismiss のスイッチがオンの時だけ、上の 4 つの時機で閉じる。候補の一覧の種類は、欄の押下では閉じず、欄がフォーカスを失った時に閉じる（下の「ポップアップの 3 つの種類」の「閉じ方」）
  - モーダルを開いたとき、後ろのノードがポインタをキャプチャしていれば外す（CaptureLost）。モーダルの中のノードのキャプチャは、§7「ポインタキャプチャとモーダル境界の優先順位」のとおり、外へ出ても続く
- **後ろへ通す印（Q5）:** `.HitTestVisible(false)` を付けたノードの部分木は、どのノードもヒット領域を書かない（描く関数が書く `DrawingContext.HitRegion` も捨てる）。ポインタは後ろのノードに当たる。Avalonia の `IsHitTestVisible`（`Avalonia.Base/Input/InputExtensions.cs` 82 行目。部分木ごと外す、`Rendering/Composition/CompositionTarget.cs` 118〜126 行目）、Flutter の `IgnorePointer`（`rendering/proxy_box.dart` 3797 行目）と同じである
- **ポインタを通すポップアップ（行 B10）:** internal の印 `PopupOptions.PassesPointer` を持つポップアップは、根に `HitTestVisible(false)` を付け、枠も中身もヒット領域を書かない。ポインタはその下のノードに当たる。ドラッグの像（下の「ドラッグの像の根」）も同じ道を通る（`PopupOptions.TakesNoPointer`）。使うのは、注釈付きの ScrollBar の詳しいラベル（§13.1「目盛り付きの ScrollBar の形」の 9）である。ラベルはポインタのすぐ上に付いて動く。ラベルがポインタを受けると、上へ動いたポインタが前の位置のラベルに入ってバーから出たことになり、ラベルが閉じては開き直す。WinUI の ToolTip も当たり判定を持たない（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/ToolTip_Partial.cpp` 128〜129 行目）。決定の記録は Issue #1310 のコメントにある
  - 使う場面は、ハンドラを持つノードの部分木を、一時的に当たらなくするときである（閉じる動きの間のポップアップ、操作させない間のカード）。飾りのノードは、もともとヒット領域を書かない（§5.0「ヒット領域と `DrawingContext`」）
  - Flutter の `translucent`（自分も受け、後ろも試す、`rendering/proxy_box.dart` 183〜195 行目）は採らない。`HitTest` は最前面の 1 項目だけを返し、押したときの暗黙のキャプチャ（§7）も 1 つのノードに付く。1 回の押下に当たり先が 2 つあると、どちらがキャプチャするかが決まらない
- **入れ子（Q10）:** サブメニューは、親のポップアップの中のノードを開いた側とする、子のポップアップである。ポップアップは開いた側のポップアップを覚えておき、親を閉じると子も閉じる。兄弟を開くと、前の兄弟は閉じる（Flutter の `widgets/raw_menu_anchor.dart` 746〜747 行目）。ただし、一時のポップアップ（`PopupOptions.IsTooltip`、下の `PopupOptions`。Tooltip のもの）は、開くときに兄弟を閉じない。逆に、ほかのポップアップが開くと、親によらず、出ている一時のポップアップはすべて閉じる（行 P02d2、PR #560 のレビュー）。「外を押した」かは、親子の組のどれかの中なら内側として判定する（Flutter の `TapRegion` の groupId、`widgets/tap_region.dart` 319〜400 行目）。GPUI も、フォーカスがサブメニューにある間は親を閉じない（`ui/src/components/context_menu.rs` 307〜328 行目）
  - ドラッグの像（`PopupOptions.IsDragImage`、行 DD1）は、開くときに兄弟を閉じず、ほかのポップアップが開いても閉じない。ほかのポップアップがドラッグの間に開いたら、像の後ろに入れ、像をいつも一番手前に保つ
  - 行 PP1 のフォーカスを取らない種類も、開くときに何も閉じず、ほかのポップアップが開いても閉じない。親が閉じた時には閉じる（下の「ポップアップの 3 つの種類」の「兄弟と親」）
- **動き（Q11）:** `PopupOptions.Motion` は `Show` と同じ `ShowMotion`（§2.14）で、既定は動きなしである。閉じる動きの間は、根に `HitTestVisible(false)` を付け、部分木をフォーカスできなくする（Flutter の `material/menu_anchor.dart` 693〜704 行目の `IgnorePointer` と `ExcludeFocus`）。動きが終わったら根を外す。`Dialog` は、`DialogOptions.Motion` で面（内容の箱）だけを、`DialogOptions.BackdropMotion` で背景を別に動かす（行 B7 の Grill の 1 巡目の 12、§13.1「ダイアログとフライアウトの組」の「動き」）
- **ドラッグの像の根（行 DD1）:** ドラッグ中の像（§7「ドラッグ＆ドロップ」）は、`PopupOptions.IsDragImage` を持つポップアップで描く。ポップアップの仕組みの例外は 6 つである。(1) フォーカスのスコープを積まない（§7.2）。(2) 開くときに兄弟を閉じず、ほかのポップアップが開いても閉じない（上の「入れ子」）。(3) 外の押下・Esc・窓の非アクティブ化で閉じない（「閉じ方」）。(4) いつも一番手前に置く。(5) アンカーに対してではなく、ドラッグが置いた所（`OverlayPopupHost.DragImageAt`）に置く。(6) アンカーの祖先のスクロールで閉じない（自動スクロールで、ドラッグ元の箱が動くため）。枠も中身もヒット領域を書かない。枠がポインタを遮ると、像の下のドロップ先が見つからない（PR #599 のレビュー）。リストは、ポップアップのリストと同じく、自分の部分木に印のあるときだけ作り直す
- **アンカーの Open（行 P02d4、P02d4 の Grill、Issue #588）:** ポップアップが開いている間、Core のポップアップの仕組みが、そのアンカーのノードに疑似状態 `Open`（§2.13）を付ける。見た目は `.Open(PaintStyle)` で付ける。メニューが開くとフォーカスはメニューの中へ移るので、アンカーには `Focused` も `FocusWithin` も付かない。`Open` が無いと、開いているメニューバーの項目や Select の箱を、アプリが見た目で示せない
  - 付けるのは、一時のポップアップ（`PopupOptions.IsTooltip`、Tooltip のもの）と、行 PP1 のフォーカスを取らない種類を除く、すべてのポップアップのアンカーである（行 PP1 の Grill の 1 巡目の 11。下の「ポップアップの 3 つの種類」の「a11y」）。メニュー・サブメニュー・メニューバーの項目・コンテキストメニューの相手・Select の箱に、部品が何もしなくても効く。Tooltip は、ホバーで出るだけで「開いた」ものではない
  - 閉じ始めたとき（`Closing`）に外し、出ていく動き（上の「動き」）の終わりは待たない。動きの終わりまで残すと、閉じたメニューの項目が、しばらく開いたままに見える
  - 開く・閉じるときに描き直すのは、`Open` の見た目を持つアンカーだけである（Paint dirty。Hovered と同じ、§2.13）。見た目を持たないアンカーには何もしない
  - GPUI は、ポップオーバーが開いている間、きっかけの部品に `toggle_state(open)` を付ける（`ui/src/components/popover_menu.rs` 182〜186 行目）。同じく仕組みが付ける形である。Avalonia は部品ごとに疑似クラスを持つ（`MenuItem` の `:open` は `MenuItem.cs` 880・886 行目、`ComboBox` の `:dropdownopen` は `ComboBox.cs` 29・422 行目、`Button` の `:flyout-open` は `Button.cs` 39・727 行目）。Flutter の `SubmenuButton` の状態は disabled・hovered・focused だけで（`material/menu_anchor.dart` 2123〜2127 行目）、アプリは builder に渡る `MenuController` の `isOpen`（`widgets/raw_menu_anchor.dart` 1029 行目）を読んで見た目を作る
- **IME:** ウィンドウ内のポップアップの中の欄は、主の木の欄と同じく、フォーカスを取ったときに文字の入力の相手を登録する（§4.7）。ComboBox の検索欄のようにポップアップ内でテキスト入力する場合、別ウィンドウ実装（P10）では IME の対象ウィンドウを切り替える。行 PP1 の候補の一覧の種類は、フォーカスと文字の入力の相手を欄に残したまま出るので、IME の相手は変わらない（下の「ポップアップの 3 つの種類」）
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
    // 下の 3 つは行 PP1（下の「ポップアップの 3 つの種類」）。名前と形は決定（行 PP1 の 2 巡目の問い 1・2・8、Issue #1094 のコメント）
    public PopupShowMode ShowMode { get; init; }                  // 既定 Standard（今のポップアップ）
    public bool IsLightDismissEnabled { get; init; }              // Transient だけが読む。既定 false
    public IReadOnlySignal<TextSelection?>? AnchorRange { get; init; }   // null はアンカーの箱。アンカーの欄の文字の範囲（UTF-16）に置く
    internal bool IsTooltip { get; init; }           // P02d2。一時のポップアップ（Tooltip）。フォーカスのスコープを積まず（§7.2）、兄弟を閉じない。行 PP1 の実装の 1 つ目で IsTransient から改めた（行 PP1 の 2 巡目の問い 1 で決定）
    internal bool IsDragImage { get; init; }         // DD1。ドラッグの像（§7「ドラッグ＆ドロップ」）。下の「ドラッグの像の根」の 6 つの例外を持つ
    internal bool PassesPointer { get; init; }       // B10。枠も中身もヒット領域を書かない（上の「ポインタを通すポップアップ」）
}

public enum PopupShowMode : byte { Standard, Transient, Attached }   // 行 PP1。Transient は種類 1、Attached は種類 2。名前は行 PP1 の 2 巡目の問い 1 で決定。実装の 1 つ目（PR #1120）は Standard と Transient を入れ、実装の 2 つ目（PR #1146）が Attached と AnchorRange を入れた

public readonly record struct PopupPlacement(
    PopupAnchor Anchor, PopupAnchor Gravity, Vector2 Offset = default,
    PopupAdjustment Adjustment = PopupAdjustment.All, Rect? AnchorRect = null)   // AnchorRect は窓の座標。null はアンカーのノードの箱
{
    public static PopupPlacement Below { get; }          // (BottomLeft, BottomRight)
    public static PopupPlacement Right { get; }          // (TopRight, BottomRight)。サブメニュー。行 P03b4 で始まりと終わりの値を足し、Below は (BottomStart, BottomEnd)、サブメニューは End にする（§3.5）
    public static PopupPlacement Fill { get; }           // 内容を根いっぱいに置く（モーダルの背景）
    public static PopupPlacement AtPoint(Vector2 point); // ポインタの位置。(TopLeft, BottomRight)。行 P03b4 で (TopStart, BottomEnd) にする（§3.5）
}

public enum PopupAnchor : byte { Center, Top, Bottom, Left, Right, TopLeft, TopRight, BottomLeft, BottomRight }   // Gravity も同じ値

// 行 B6。置かれた辺を描く時に読む（上の「置き場所」の「置かれた辺」。Issue #1522 と PR #1523 の提案 1 で決定）
public enum PopupSide : byte { None, Top, Bottom, Left, Right }   // ポップアップの、アンカーに向いた辺
public sealed class PopupPlacedSide
{
    public static PopupPlacedSide Read();   // 中身を作っている間だけ。ポップアップごとに 1 つ
    public PopupSide Side { get; }
    public float AnchorAt { get; }          // アンカーの中心が辺のどこに当たるか。枠の始まりからの論理画素。丸めない
}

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
- 第 1 層（Core）: 置き場所の反転・スライド・縮小（4 辺と、窓より大きい内容）、置かれた辺（4 辺、反転とずらしの後、辺なしの場合、反転したフレームの `Draw` が読む値、割り当て 0。行 B6、Issue #1522）、手前から試すヒットテスト、`HitTestVisible(false)` の部分木、キーとポインタの経路、`FocusScope` の Tab の循環と戻す先、`IsModal` で外の `Focus()` が false を返すこと、外の押下で閉じて下に届くこと（`ConsumeOutsidePress` では届かない）、入れ子のポップアップを閉じる順、閉じる動きの間に当たらないこと、開いた側の Scope の破棄で閉じること
- 回数: メニューの中のホバーとキーの移動では、主の木のレイアウトと主の表示リストを作り直さない（作り直した回数を数える）
- golden: メニューとモーダルの 2 枚（`HeadlessPixelTests`）
- 費用（`XylemUI.E2E`）: 10 項目のメニューを開くフレーム（作る・レイアウト・描く）、開いたまま上下キーで項目を移るフレーム、開いたままポインタを動かすフレーム。後の 2 つは割り当て 0
- `HeadlessApp` に、開いているポップアップの根の一覧（`app.Popups`）と、ボタンと座標を指定するクリックを足す（§12.4）

**ポップアップの 3 つの種類（行 PP1。行 PP1 の Grill の 1 巡目、Issue #1094）:** 1 巡目の 12 の問いは、2026-12-06 にオーナーがすべて推奨のとおりに決めた（[Issue #1094 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454538191)）。下では、その項に「1 巡目の N で決定」と書く。決定が開けておいた名前・形・既定は、設計の PR #1097 の 2 巡目の 15 の問いとして問い、同じ日にオーナーがすべて推奨のとおりに決めた（[Issue #1094 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）。その項に「行 PP1 の 2 巡目の問い N」と書く。2 巡目までが決めなかった選び方（PR #1097 のレビューで見つかったもの）は、3 巡目の問い 16〜24 として問い、同じ日にオーナーがすべて推奨のとおりに決めた（[Issue #1094 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)）。その項に「行 PP1 の 3 巡目の問い N」と書く。比べた版は、Flutter 3.47.8（`packages/flutter/lib/src/` から）、Avalonia 12.1.4（`src/` から）、zed v1.25.3（リポジトリの根から）、WinUI の microsoft-ui-xaml のコミット `63a885f3d6`（リポジトリの根から。行 B7 と同じコミット）である。1 巡目の問いが引いた比べ先の行は、上の Issue のコメントにある。ここに書く行は、この設計で読み直したものである。

- **種類（1 巡目の 1 で決定）:** ポップアップの種類を、公開の `PopupOptions` の 1 つの列挙で選ぶ。組み合わせられない値（フォーカスを取らずに欄にも残さない、など）を作れない。アプリは、通知や候補の一覧を Core の上に自分で作れる
  - 標準: 今のポップアップである。開くとスコープを積み、兄弟を閉じ、アンカーに `Open` を付ける。メニュー、Select、Dialog、`Standard` の Flyout が使う
  - 種類 1（フォーカスを取らない）: 開いてもフォーカスを動かさず、ほかのポップアップの開閉で閉じない。通知、TeachingTip（行 B6）、ホバーカード、`Transient` の Flyout（行 B7）が使う
  - 種類 2（フォーカスを欄に残す）: 欄にフォーカスと IME の相手を残したまま、欄に付いて出る。候補の一覧（§13.1「候補の一覧」）が使う
  - **種類 1 から標準へ（行 B8 の PR #1489 の問い 3 で決定）:** 開いている種類 1 のポップアップは、内部の `OverlayPopupHost.ShowStandard` で、閉じずに標準へ変われる。WinUI の CommandBarFlyout が一覧を開いた時に `ShowMode(Standard)` へ切り替えるのに合わせた（`controls/dev/CommandBarFlyout/CommandBarFlyout.cpp` 345〜352 行目）。変わった後は、渡した標準の設定（モーダルでないもの）のとおりに外の押下を扱い、閉じる時にフォーカスを戻す。中でフォーカスを持った時の種類 1 のスコープはそのまま標準のスコープになり、フォーカスが外にあれば、今のフォーカスへ戻すスコープを積む。フォーカスは動かさず、兄弟は閉じない。次に開く時は、ブロックの設定（種類 1）で開く。標準から種類 1 へ戻す口は持たない（WinUI も戻さない）。使うのは §13.1 の CommandBarFlyout だけである
  - **名前（決定（[行 PP1 の 2 巡目の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）:** `PopupOptions.ShowMode` の `PopupShowMode { Standard, Transient, Attached }` にする。`Transient` は行 B7 の `FlyoutShowMode.Transient` と同じ語で、Flyout は値をそのまま渡す。Avalonia の Flyout も、フォーカスを取らない形を `FlyoutShowMode.Transient` と呼ぶ（`Avalonia.Controls/Flyouts/FlyoutShowMode.cs` 17 行目）。Tooltip の internal の `IsTransient` は、ほかのポップアップが開くと閉じるもので種類 1 と逆の働きなので、`IsTooltip` に改める
  - `IsModal` は `Standard` だけが持てる。`IsModal` が true で `ShowMode` が `Standard` でなければ、`Open` が `ArgumentException` を投げる（決定（[行 PP1 の 3 巡目の問い 22](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））。実装の 1 つ目は、この確かめを `Popup` を呼んだ時（開く前）に行い、`ArgumentException`（引数 `options`）を呼んだ側へ投げる。開くのは開閉のシグナルの effect の中なので、そこで投げると例外は呼んだ側に届かず `ErrorReporting` へ行くためである（決定（[行 PP1 の実装の 1 つ目の PR の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7459069144)））。種類 1 はフォーカスを取らないので、外を断るとフォーカスの行き場が無い。種類 2 はフォーカスを外の欄に残すので、外を断ると欄が操作できない。比べた 4 つのポップアップには、モーダルの印が無い（Avalonia と WinUI の `Popup` は light dismiss の印だけを持つ）
  - 一時のポップアップ（Tooltip）とドラッグの像は、今のまま internal の印で、種類の列挙とは別である。`IsTooltip`・`IsDragImage` を持つポップアップは `ShowMode` を読まない
- **兄弟と親（1 巡目の 2 で決定）:** 種類 1 は、開いても何も閉じず、ほかのポップアップが開いても閉じない（上の「入れ子」の兄弟の規則と、Tooltip を閉じる規則の外）。閉じるのは、開閉の signal に false が書かれた時、親のポップアップが閉じた時（今の `Close` が子を先に閉じる処理のまま）、アンカーが木から外れた時、下の「閉じ方」の時機だけである。種類 2 は、標準と同じく兄弟の規則に従う
  - 部品の中の規則も同じにする（決定（[行 PP1 の実装の 1 つ目の PR の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7459069144)））。メニューの項目の間を動いて、横に開いたサブメニューを閉じる処理（`Menu` の `CloseSubmenus`）は、項目から開いた種類 1 を閉じない。種類 1 はメニューが閉じた時に、親と一緒に閉じる。メニューバーの Alt と F10 は、ほかのポップアップが開いていると選ばないが、種類 1 は数えない。通知が出ている間もメニューバーを使える
  - 種類 2 も数えない（決定（[PR #1146 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1146#issuecomment-7475696155)）。オーナーの答えは「(a) 入れる (推奨)」）。候補の一覧が開いていても、Alt と F10 でメニューバーに入れる。メニューバーがフォーカスを取ると、欄のフォーカスが外れて一覧は閉じる（下の「閉じ方」の表）。数えると、候補の一覧が開いている間は Alt でメニューバーに入れない。`CloseSubmenus` は種類 2 を閉じる。種類 2 のアンカーはメニューの中の欄で、項目の間を動けば欄のフォーカスが外れ、どちらにしても閉じるためである
  - zed は、補完の一覧とホバーのポップオーバーを同時に出し、どちらも相手を閉じない（1 巡目の 2 の記録）。WinUI の Esc と外の押下は light dismiss のポップアップだけを閉じ、TeachingTip のような light dismiss でないものを残す（`dxaml/xcp/core/core/elements/Popup.cpp` 5350・5357〜5367 行目）
  - 行 B7 のホバーカードの「窓に 1 つ」は、兄弟の規則でなく、Tooltip と同じく部品が窓ごとの状態で前のカードを閉じる（§13.1「ダイアログとフライアウトの組」の「ホバーカード」）
- **閉じ方（1 巡目の 3・7 で決定）:**

  | 種類 | 外の押下 | Esc の既定（`popup::Dismiss`） | 窓の非アクティブ化 | アンカーの祖先のスクロール | ほかに閉じる時 |
  | --- | --- | --- | --- | --- | --- |
  | 種類 1、light dismiss がオン | 閉じて、押下を下へ届ける | 閉じる | 閉じる | 閉じる | — |
  | 種類 1、light dismiss がオフ（既定） | 閉じない | 閉じない（飛ばして奥のポップアップを閉じる） | 閉じない | 閉じない | — |
  | 種類 2 | 欄の押下（一覧を置く相手の行があればその行の押下も）は中として閉じない。それ以外は閉じて、押下を下へ届ける | 閉じる（`candidates::Close`。`popup::Dismiss` は種類 2 を飛ばす） | 閉じる（3 巡目の問い 17 で決定） | 閉じずに欄に付いて動く（3 巡目の問い 16 で決定） | 欄がフォーカスを失った時 |

  - light dismiss のスイッチは種類 1 に 1 つで、4 つの時機をまとめて選ぶ。既定はオフである。種類 1 の代表の通知と TeachingTip は、利用者の明示の操作（閉じるボタン）でしか消えないためである。ホバーカードと `Transient` の Flyout はオンで開く（行 B7 の「閉じ方」の表のまま）。WCAG 2.2 の 1.4.13 が求めるホバーカードの Esc は、オンなので満たす。Avalonia の `Popup.IsLightDismissEnabled` は外の押下と窓の非アクティブ化を、WinUI の `IsLightDismissEnabled` は外の押下と Esc を 1 つの値でまとめる（上の `Popup.cpp` の行）
  - Esc（`popup::Dismiss`）は、手前から層の順にたどり、表で「閉じる」ポップアップのうち最初のものを閉じる。light dismiss がオンの種類 1 は、フォーカスが別の種類 1 の中にあっても数える。オンの種類 1 が 2 つ（手前の A と奥の B）開いていて、フォーカスが B の中にある時は、A が閉じる。フォーカスのある B から Esc で出るのは、A が閉じた後の Esc である。標準のポップアップと同じく、どれを閉じるかを層の順で決める（行 PP1 の実装の 1 つ目の PR のレビュー）
  - スイッチの形は決定（[行 PP1 の 2 巡目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）: `bool PopupOptions.IsLightDismissEnabled`（既定 false）。`Transient` だけが読み、ほかの種類は今の規則のまま読まない。Avalonia と WinUI と同じ名前である
  - 種類 2 の「欄の押下は中」は、Flutter が欄と一覧の両方を `TextFieldTapRegion` で包む形（`widgets/autocomplete.dart` 648・723 行目）である。押下の外の判定で、種類 2 のアンカーの部分木の押下を、そのポップアップの中として扱う（上の「入れ子」の親子の組の判定に、アンカーの部分木を足す）。フォーカスを失って閉じる点は、比べた 4 つとも同じである（Flutter の 427〜433 行目、WinUI の `dxaml/xcp/dxaml/lib/AutoSuggestBox_Partial.cpp` 915〜923 行目）
  - 種類 1 のアンカーの押下は外として数え、light dismiss がオンなら閉じて、押下を下へ届ける。中として数えるのは種類 2 のアンカーだけである（決定（[行 PP1 の実装の 1 つ目の PR の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1120#issuecomment-7467974696)））。比べた 4 つのうち 3 つが、アンカーの押下で閉じる
    - Avalonia: light dismiss の層（`Primitives/LightDismissOverlayLayer.cs` 63〜74 行目）が押下を受け、ポップアップの中でなければ閉じる（`Primitives/Popup.cs` 880〜895 行目）。中かどうか（`IsChildOrThis`、954〜975 行目）はポップアップのホストだけを見るので、`PlacementTarget` は外である。`OverlayDismissEventPassThrough` の既定は false で、押下はアンカーに届かない（325〜339 行目）
    - WinUI: `Transient` の Flyout は、窓の根を素通しの要素にして、押下をすべて下へ届ける（`dxaml/xcp/dxaml/lib/FlyoutBase_partial.cpp` 1449〜1477・3986〜3990 行目）。そのうえで、ポインタの押下は開いた Flyout を閉じる（`dxaml/xcp/components/ContentRoot/PointerInputProcessor.cpp` 1028〜1033・1102〜1108・1150〜1167 行目）
    - zed: `PopoverMenu` は、トリガーの上の mouse-down で `DismissEvent` を出し、`stop_propagation` する（`crates/ui/src/components/popover_menu.rs` 484〜495 行目）。`ContextMenu` は外の mouse-down で閉じる（`crates/ui/src/components/context_menu.rs` 2345〜2367 行目）
    - Flutter: `RawMenuAnchor` だけが、アンカーと中身を同じ `TapRegion` の群（`groupId: root.menuController`）に入れ、アンカーを中として扱う（`widgets/raw_menu_anchor.dart` 68〜70・847〜850・994〜997 行目、`widgets/tap_region.dart` 103〜104 行目）。閉じるのはアンカーのボタン自身のトグルである。種類 1 の代表の通知はアンカーが窓の主の根なので（2 巡目の問い 12）、この形にすると外の押下が無くなる
    - アンカーのクリックで開き直すのを止めるのは、ボタンから種類 1 を開く部品の側の仕事である（行 B7 の `Transient` の Flyout）。WinUI の `Button_SuppressFlyoutOpening`（`PointerInputProcessor.cpp` 1117〜1133 行目）と zed の `stop_propagation` と同じ形である
  - 種類 2 の Esc は、旗 `candidates` の行の `candidates::Close` で閉じる（下の「種類 2 のキー」）。`popup::Dismiss` は種類 2 を数えず、飛ばして奥のポップアップを閉じる。一覧が見えている間は、欄の行の `candidates::Close` が `Window` の行より深いので先に受ける。0 件で隠した間（§13.1「候補の一覧」の「0 件の時」）は旗が下りるので、`popup::Dismiss` が隠れた一覧を数えると、ダイアログの中の欄の Esc が、見えない一覧を閉じるだけで飲み込まれる
  - 種類 2 の窓の非アクティブ化とアンカーの祖先のスクロール（1 巡目の 7 が決めなかった時機）は、[行 PP1 の 3 巡目の問い 16・17](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134) で決めた。非アクティブ化では閉じる。Flutter（`widgets/focus_manager.dart` 1868〜1893 行目、`widgets/autocomplete.dart` 425〜432 行目）、Avalonia（テーマの一覧が light dismiss で、`Popup.cs` 495〜501 行目）、zed（`crates/editor/src/editor.rs` 11038〜11057 行目）と同じである。スクロールでは閉じずに置き場所を求め直し、欄がスクロールの見える範囲から全部出たら、開いたまま隠す。Flutter（`widgets/autocomplete.dart` 595〜664 行目）、WinUI（`dxaml/xcp/core/core/elements/Popup.cpp` 1546〜1551 行目）、zed（`crates/editor/src/element.rs` 9622〜9624 行目）は欄に付いて動き、閉じるものは無い
- **キーボードで入る（1 巡目の 4 で決定）:** 種類 1 の中のフォーカスできるノードへは、Tab と F6 の 2 つで届く
  - Tab: アンカーのあるスコープの Tab の順に、種類 1 の中のフォーカスできるノードを、アンカーの後に挟む。挟む位置は、アンカーの部分木を回り終えた後にする（決定（[行 PP1 の 2 巡目の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）葉のアンカーでは、アンカーの直後と同じになる）。同じアンカーの後に種類 1 が 2 つ以上あれば、ポップアップの層に並ぶ順（下の「重なり」）に挟む（決定（[行 PP1 の 3 巡目の問い 18](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））。Tab は木の順で回る（§7.1）ので、ポップアップの木の順に当たる層の順にする。Flutter は画面の位置の順で並べる（`widgets/focus_traversal.dart` 1540〜1610 行目）が、Flutter の Tab の全体が位置の順だからである
  - 中にフォーカスが入ったら（Tab、F6、押下、`Focus()` のどれでも）、種類 1 のスコープを積み（行 B7 の決定）、Tab はその中を回る。Esc と閉じた時に、積んだ時のノード（`RestoreTo`）へ戻す。light dismiss がオフの種類 1 では、中の Esc は閉じずにフォーカスだけを戻す。オンなら閉じて戻す
  - Tab は中を回るので、中に入った利用者は Esc か F6 で外へ出る。Esc はどちらの設定でもフォーカスを戻し、標準の出方なので、WCAG 2.1 の 2.1.2（キーボードの罠が無い）を満たす。種類 1 を作る部品（行 B6・B7）は、Esc を自分の動作に割り当てて出方を塞がない
  - F6: 既定のキーマップの文脈 `Window` の行で、開いている一番手前の種類 1 の中の最初のフォーカスできるノードへ移す。中で押すと、移る前のノードへ戻す。アプリはこの行を外せる。WinUI の TeachingTip は、窓の内容の F6 で中へ入り、中の F6 で戻す（`controls/dev/TeachingTip/TeachingTip.cpp` 966〜984・1170〜1188 行目）。モーダルが開いている間は、そのモーダルの中にアンカーがある種類 1 だけを数える（下の「重なり」）
  - 行の形は決定（[行 PP1 の 2 巡目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）: `f6` と `shift-f6` の両方を `popup::ToggleFocus` に割り当てる。WinUI の TeachingTip は修飾キーを見ない（上の 1170〜1188 行目）
  - Flutter の `OverlayPortal` の中のフォーカスは、開いた側のスコープの子になり、既定の `ReadingOrderTraversalPolicy` で位置の順に回る（`widgets/focus_traversal.dart` 63・1566 行目）。Avalonia の `Transient` の Flyout はフォーカスを動かさない（`Avalonia.Controls/Flyouts/PopupFlyoutBase.cs` 315〜330 行目）。窓の中に重ねる形では、`OverlayPopupHost` が自分を Tab の持ち主にして `Cycle` にする（`Avalonia.Controls/Primitives/OverlayPopupHost.cs` 32〜33・40 行目）が、窓の Tab が中へ入るかは動かして確かめていない（確かめていない）。zed の F6 は作業領域の大きな部分を回り、トーストは行き先に入らない（`crates/workspace/src/workspace.rs` 8745〜8797 行目、`assets/keymaps/default-windows.json` 642〜644 行目）。トーストの操作は `shift-alt-enter` の `toast::RunAction` で走らせる（同 654 行目、`crates/workspace/src/toast_layer.rs` 20〜40 行目）
- **重なり（1 巡目の 5 で決定）:** 種類 1 は、アンカーのある層に入れる。アンカーが一番上のモーダルの外（主の木か、そのモーダルより下のポップアップ）にあれば、そのモーダルの直後ろに入れる。モーダルの中にアンカーがあれば、今どおり開いた順で手前に入れる。見えるものと操作できるもの（`IsModal` の断り）が一致する。ヒットテストも同じ順で試す。ドラッグの像は、今どおりいつも一番手前である
  - zed はモーダルの層を作業領域の後に描き、作業領域の中のトーストを覆う（1 巡目の 5 の記録）。Avalonia は通知を AdornerLayer に置き、ポップアップの層より奥にする（`Avalonia.Controls/Primitives/VisualLayerManager.cs` 11〜15 行目）。WinUI は開いたポップアップを `PopupRoot` の子に足し（`Popup.cpp` 537〜539 行目）、当たり判定を新しい順にたどる（4694〜4697 行目）ので、後に開いたものが手前である。描く順を決める合成の段は読んでいない（確かめていない）
  - モーダルの後ろに入れた種類 1 は、モーダルが閉じれば手前に見える。モーダルの間に開いた種類 1 の後にモーダルが閉じても、開いた順は保つ
- **種類 2 のフォーカス（1 巡目の 6 で決定）:** 種類 2 は、開いてもスコープを積まない。中のノードはフォーカスを取れず、中の押下はフォーカスを欄から動かさない。Core は、種類 2 の内容を入れる箱に、§4.9 の「押してもフォーカスを移さない印」（`.KeepsFocusOnPress()`）と同じ扱いを付け、中の部分木のノードを、フォーカスできるノードとして数えない（§7「押したときのフォーカス」と §7.1 の走査の両方）。選んでいる候補はシグナルで持ち、a11y の active-descendant で知らせる。フォーカスと IME の相手が欄から動かないので、押しても変換は確定しない（§4.7「フォーカスとアプリの書き込み」）。Flutter は一覧を `ExcludeFocus` で包み（`widgets/autocomplete.dart` 651〜658 行目）、WinUI の AutoSuggestBox はキーボードではフォーカスを TextBox に置いたままにする（`AutoSuggestBox_Partial.cpp` 915〜923 行目）。zed の補完の一覧もエディタがフォーカスを持ったまま動く（`crates/editor/src/editor.rs` 2822〜2827 行目）
- **種類 2 のキー（1 巡目の 8 で決定）:** 一覧が見えている間だけ（0 件で隠した間は下ろす。§13.1「候補の一覧」の「0 件の時」）、欄の部品の文脈に名前を足し、Up・Down・PageUp・PageDown・Ctrl+Home・Ctrl+End・Enter・Esc を、既定のキーマップの行から一覧の動作へ配る。欄は文脈 `Dialog` より深いので、ダイアログの中の欄で Esc を押すと、まず一覧が閉じ、2 度目の Esc でダイアログが取り消される。変換中は、これらのキーを TSF が IME に渡し、窓に届かない（§4.7「変換中のキー」）ので、一覧のキーが変換の操作を奪うことは無い。Tab の扱いは部品ごとに違うので行 B9 で決める（行 B9 の問い 32 で、Tab は候補を選ばずに一覧を閉じると決めた。§13.1「文字の入力の組」）
  - 名前は決定（[行 PP1 の 2 巡目の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）: 旗 `candidates`（行は `TextField && candidates`）。動作は、`up`・`down` が `menu::SelectPrevious`・`SelectNext`、`ctrl-home`・`ctrl-end` が `menu::SelectFirst`・`SelectLast`、`pageup`・`pagedown` が `select::PageUp`・`PageDown`、`enter` が `menu::Confirm`、`escape` が新しい `candidates::Close` である。行は `TextField` の行の後に足すので、同じ深さの `TextField && multiline` の上下キーより勝つ（§7「キーマップ」の、同じ深さでは後から足した行が勝つ規則）
  - zed は、一覧が見えている間エディタの文脈に `menu` と `showing_completions` を足し（`crates/editor/src/editor.rs` 2822〜2827 行目）、`Editor && showing_completions` と `Editor && (showing_code_actions || showing_completions)` の行で配る（`assets/keymaps/default-windows.json` 839〜846・889〜900 行目）
- **種類 2 の置き場所（1 巡目の 10 で決定）:** 既定は欄の箱（`PopupPlacement.Below`）に置く。欄の文字の範囲（キャレットや `@` の位置）にも置け、その時は範囲の位置を、欄の文字の入力の相手の `BoundsOf`（§4.7）で、置き場所を求めるのと同じ時機（上の「置き場所」のレイアウトか描画の印があったフレーム）に求め直す。1 打ごとにアプリが位置を書かない
  - 形は決定（[行 PP1 の 2 巡目の問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）: `PopupOptions.AnchorRange`（`IReadOnlySignal<TextSelection?>?`、null はアンカーの箱）。アンカーのノードが文字の入力の相手を持たないか、`BoundsOf` が false（レイアウトの前）を返す時は、アンカーの箱に置く。zed の補完の一覧はキャレットに置く（`crates/editor/src/code_context_menus.rs` 908〜910 行目の `ContextMenuOrigin::Cursor`）。範囲をキャレットの位置にすれば同じ形になる
- **a11y（1 巡目の 11 で決定）:** 種類 2 のアンカー（欄）にだけ、今どおり `Open`（開閉の状態 Expanded）を付ける。欄から一覧へ controls、選んでいる候補へ active-descendant を付ける（行 AX1 の形、§4.4.1「関係」）。選んでいる候補の無い間（§13.1「候補の一覧」の `SelectsFirst` が `false` の一覧）は、active-descendant を付けない。種類 1 のアンカーには `Open` を付けない（Tooltip と同じ）。通知のアンカーや TeachingTip の相手のボタンが、読み上げで「展開済み」と読まれないためである。欄の役（ComboBox か Edit か SearchBox か）は部品が決め、行 B9 で問う（行 B9 の問い 5 で、一覧を付けた欄は ComboBox、一覧の無い検索の欄は SearchBox と決めた。§13.1「文字の入力の組」）
- **IME（1 巡目の 9 で決定）:** 候補の一覧は、変換中の文字を含む欄の文字で絞れる。欄は、文字のシグナル（確定した文字だけ。§4.7 のまま）とは別に、変換中の文字を合わせた読み取り専用のシグナルを持つ（§4.7「変換中の文字を含むシグナル」）。変換中も一覧を出したままにする
- **前に要る行と後の行:** ポップアップ（行 P02d〜P02d4）、IME（行 P02c）、a11y の関係（行 AX1）、キーマップ（行 KM1〜KM3）は済んでいる。行 B7 の実装の 4 つ目（`Transient` の Flyout とホバーカード）は下の実装の 1 つ目を、行 B9 の AutoComplete・検索の欄・`@` の欄は実装の 2 つ目を待つ。行 B6 の通知と TeachingTip は種類 1 の上に作る。通知のアンカーは、窓の主の根のノードにする（決定（[行 PP1 の 2 巡目の問い 12](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）決まった形は §13.1「状態と知らせの組」の「通知（Toast）」に書いた）。アンカーが主の根なので、モーダルが開いている間に出した通知は、上の「重なり」の規則でそのモーダルの後ろに入り、モーダルを閉じるまで操作できない。モーダルの中から出す通知も、モーダルの層に置かず、この規則のまま後ろに入れ、後ろにある間は通知の時間を止める（決定（[行 B6 の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）。§13.1「状態と知らせの組」）
- **実装の PR の分け方（1 巡目の 12 で決定）:** 設計の PR 1 つと、実装の PR 2 つに分ける。どちらも、入れる種類のキーと a11y を同じ PR に持つ（`scope` の規則）
  1. Core の種類 1: `PopupShowMode`、light dismiss のスイッチ、上の「兄弟と親」「閉じ方」「重なり」、Tab の順に挟むことと中に入った時のスコープ、F6 の行と動作、`Open` を付けないこと、Tooltip の印の改名
  2. Core の種類 2 と、Primitives の候補の一覧: 種類 2 の閉じ方・フォーカス・キーの旗・置き場所（`AnchorRange`）・a11y、欄の変換中の文字を含むシグナル（§4.7）、疑似状態 `Selected` と `.Selected(PaintStyle)`（§2.13。見た目の置き場所は決定（[行 PP1 の 3 巡目の問い 23](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））、§13.1「候補の一覧」の部品（キー、選んでいる候補、a11y、変換中の文字での絞り込み）
  - 候補の一覧の Theme.Fluent の見た目は、行 B9 の AutoComplete と一緒に入れる
- **測ること（`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良。比べる main は、それぞれの PR の merge-base）:**
  1. 種類 1（実装の 1 つ目、`XylemUI.E2E` に場面を足す）: 1,000 ボタンの場面で、10 ノードの中身の種類 1 を開くフレームと閉じるフレームの、段ごとの時間と割り当て。同じ中身の標準のポップアップとの差の割り当ては 0 バイト（種類を見る分岐と重なりの挿入は割り当てない）。中身を作る分の割り当ては、数と大きさを書く（§7.3 の P02d の「確かめ方」と同じく、開くフレームは割り当て 0 を求めるフレームではない）
  2. 種類 1 を開いたまま、主の木でポインタを動かすフレームとキーでフォーカスを移すフレームの割り当て 0。種類 1 のリストを作り直す回数は、主のリストと同じで、種類に依らない（作り直した回数を数える）。主のリストを作り直すフレームは、グリフアトラスのために、ポップアップのリストもすべて作り直す（上の「表示リスト（Q15）」）。標準のポップアップも同じである（決定（[行 PP1 の実装の 1 つ目の PR の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7459069144)）。前の文言は「種類 1 のリストを作り直さないこと」で、Q15 と合わなかった）
  3. 種類 1 へ Tab で入る・出るフレームと、F6 で行き来するフレームの割り当て 0。`input` の Tab（10,101 ノード）の時間を、種類 1 を 1 つ開いた時と開かない時で比べる
  4. 種類 2（実装の 2 つ目）: 1,000 候補の一覧で、1 打ごとに絞り直すフレーム（配送・絞り込み・レイアウト・描く）の時間。割り当ては、候補の一覧を付けない欄の 1 打との差が 0 バイト
  5. 種類 2 を開いたまま上下・PageDown・Ctrl+End で選ぶ候補を移すフレームの割り当て 0。絞った結果が 0 件と 1 件以上の間を行き来する 1 打の割り当て 0（行 PP1 の 2 巡目の問い 11 で決定）
  6. 一覧を出したままの変換中の文字の更新 1 回のフレーム。割り当ては、§4.7 の更新 1 回の割り当てに、変換中の文字を含むシグナルの文字列 1 つを足した分で、数と大きさを書く
  7. 種類 2 を初めて開くフレーム（欄に最初の 1 文字を打った時）と閉じるフレームの時間と割り当て（中身を作る分。数と大きさを書く）
  8. 今ある `input`（キー 1 つの配送、Tab、変換の更新）・`menu`・`select`・`tooltip` の場面が遅くならないこと
  9. 実装の 2 つ目: `UiNode`・`PseudoStyles`・`RareStyles` の大きさ（`Selected` の前後）。`UiNode` と `PseudoStyles`（上限 344 バイト）は変わらないこと。`RareStyles` の増分（`PaintStyle?` 1 つ分）を書く
- **確かめ方:**
  - 第 1 層（Core、`XylemUI.Core.Tests`）: 上の「閉じ方」の表の各欄（light dismiss のオンとオフ、種類 2 の欄の押下と外の押下が下へ届くこと）、兄弟と親の規則（種類 1 が何も閉じず、何にも閉じられず、親と閉じること）、Esc が light dismiss のオフの種類 1 を飛ばすこと、Tab の順に挟む位置と中に入った時のスコープと戻す先、F6 の行き来、モーダルの後ろに入る重なりとヒットテストの順、種類 1 のアンカーに `Open` が付かないこと、種類 2 の中の押下でフォーカスが動かないこと、`AnchorRange` の置き場所と求め直す時機。実装の 1 つ目は、種類 1 の分を、P02d のポップアップのテスト（`PopupTests`）と同じく、`XylemUI.Desktop.Tests` のヘッドレスのアプリ（`HeadlessApp`）で確かめた。メニューとメニューバーが種類 1 を閉じないことは `MenuBarTests` にある
  - 第 2 層（Primitives、`XylemUI.Primitives.Tests`）: 候補の一覧のキーの表の各行、ダイアログの中の欄の Esc が一覧を先に閉じること、a11y の木（Expanded、controls、active-descendant）、ヘッドレスの IME の道具（§12.4、行 P02c の 1 つ目の PR）で変換中の文字が絞り込みに届くことと、変換中のキーが一覧へ配られないこと、`MaxLength` を超えた変換中の文字。実装の 2 つ目は、第 1 層の種類 2 の分と第 2 層を、実装の 1 つ目と同じく `XylemUI.Desktop.Tests` のヘッドレスのアプリで確かめた（`CandidateListTests`）。§13.1「候補の一覧」の `IsOpen` の両方向の書き込み、`Panel`、`Placement` が上に返ること、開いている間の `items` の差し替えと、種類 2 と標準のポップアップの兄弟の規則も確かめる（決定（[PR #1146 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1146#issuecomment-7475696155)）。オーナーの答えは「(a) 足す (推奨)」）。候補の一覧はポップアップと IME の道具の両方を使い、どちらも `HeadlessApp` にあるためである
  - golden: モーダルのダイアログの後ろに入った種類 1 の 1 枚（`HeadlessPixelTests`）
  - 費用（`XylemUI.E2E`）: 上の「測ること」

---

