using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The window tier of the platform contract (design §6.0): one OS window, with the renderer and the frame clock that the host pairs
/// with it, the OS's input method, and the accessibility adapter. The window core sees the renderer only as <see cref="Target"/>,
/// and the clock only through <see cref="FrameScheduler"/>. Sizes are in physical pixels (design §6.1.1).
/// </summary>
/// <remarks>
/// It belongs to the UI thread. The host makes it in <see cref="IPlatformApp.OpenWindow"/>; the window core reads its members once
/// in <see cref="WindowCore.Connect"/>, then calls <see cref="Attach"/>, and disposes it with itself. The OS's notices reach the core
/// through delegates the host binds once in <see cref="Attach"/>: one call for each notice, with no interface between them.
/// </remarks>
internal interface IPlatformWindow : IDisposable
{
    /// <summary>
    /// Gets the size of the client area, in physical pixels.
    /// </summary>
    (int Width, int Height) ClientSize { get; }

    /// <summary>
    /// Gets the window's scale, from logical to physical pixels.
    /// </summary>
    float ScaleFactor { get; }

    /// <summary>
    /// Gets a value indicating whether the window shows: neither hidden nor minimized (design §2.11, "Frames of hidden and
    /// minimized windows").
    /// </summary>
    bool IsShowing { get; }

    /// <summary>
    /// Gets a value indicating whether the window is the active window, which takes the keyboard.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// Gets how the text of the window's monitor is drawn (design §5.0.3, "ClearType").
    /// </summary>
    TextRenderingParameters TextRendering { get; }

    /// <summary>
    /// Gets the window's title: the text <see cref="IPlatformApp.OpenWindow"/> was given.
    /// </summary>
    string Title { get; }

    /// <summary>
    /// Gets who draws the window's title bar: the value <see cref="IPlatformApp.OpenWindow"/> was given (design §6.0.2).
    /// </summary>
    TitleBarKind TitleBar { get; }

    /// <summary>
    /// Gets a value indicating whether the window shows the OS's Mica material behind its tree: <see cref="IPlatformApp.OpenWindow"/> was given
    /// <see cref="WindowBackdrop.Mica"/> and the OS draws it (Windows 11 build 22621 and later, design §6.0.2, "Mica の描き方").
    /// <see langword="false"/> when the OS cannot, and the window draws the theme's color.
    /// </summary>
    bool UsesMica { get; }

    /// <summary>
    /// Gets a value indicating whether the window is maximized. When it changes, the host calls
    /// <see cref="WindowCore.SetMaximized"/>.
    /// </summary>
    bool IsMaximized { get; }

    /// <summary>
    /// Gets the smallest and the largest size of the client area, as opened with or as <see cref="SetSizeLimits"/> last set them.
    /// </summary>
    WindowSizeLimits SizeLimits { get; }

    /// <summary>
    /// Gets what shows the file dialogs this window owns (design §6.0.3, "ファイルのダイアログ"); the window core puts its queue in
    /// front of it.
    /// </summary>
    IFileDialogHost FileDialogs { get; }

    /// <summary>
    /// Gets where the window is and how it is shown (design §6.0.1, "窓の位置と状態"): the corner and the client size it has or
    /// returns to, also in the full screen, and its state. After the window is destroyed, it is the last one. When the user or the
    /// OS changes it, the host calls <see cref="WindowCore.PlacementChanged"/> once.
    /// </summary>
    WindowPlacement Placement { get; }

    /// <summary>
    /// Gets what the window's frames draw on: the renderer the host paired with the window.
    /// </summary>
    IRenderTarget Target { get; }

    /// <summary>
    /// Gets the frame scheduler of the window. Each window has its own (design §2.11; §6.0.1, "フレームの段").
    /// </summary>
    IFrameScheduler FrameScheduler { get; }

    /// <summary>
    /// Gets the window's pointer platform: the cursor, the capture, the pointer's history, the touchpad, and the drags handed to the
    /// OS (design §7).
    /// </summary>
    IPointerPlatform Pointer { get; }

    /// <summary>
    /// Gets the OS's input method of the window; <see langword="null"/> when it could not be made, and the fields then take the
    /// committed characters (design §4.9).
    /// </summary>
    ITextInputPlatform? TextInput { get; }

    /// <summary>
    /// Starts to pass the OS's notices to the window core, once its frames and input are made: called once, after
    /// <see cref="WindowCore.Connect"/>.
    /// </summary>
    void Attach();

    /// <summary>
    /// Tells the window that the root function ran and the first frame was drawn: assistive technology that asked before then gets
    /// the tree (design §4.4.1).
    /// </summary>
    void RootMounted();

    /// <summary>
    /// Shows the window, which the host opened hidden: called once, after the first frame was presented and
    /// <see cref="RootMounted"/>, so that the window shows with its first frame, its title bar, and its backdrop (design §6.0, "The
    /// order of creation"; Issue #907).
    /// </summary>
    void Show();

    /// <summary>
    /// Stops telling the window core anything, the input and the window's changes, when the window closes; it may stay on the screen
    /// until it is disposed (design §6.0.1, "反応の流れの中で閉じる時"). A second call does nothing.
    /// </summary>
    void Detach();

    /// <summary>
    /// Brings the window to the front and activates it, as far as the OS allows it; a minimized window is restored first.
    /// </summary>
    void Activate();

    /// <summary>
    /// Puts the window over the app's others and leaves the keyboard where it is; a minimized window is restored first. A platform that
    /// cannot leaves it where it is.
    /// </summary>
    void BringToFront() { }

    /// <summary>
    /// Changes how the window is shown, and activates it unless it is minimized. Before the window shows, it is the state it opens
    /// with. The OS tells the app's windows of the change inside the call, so it is not called in the reactive flow or in a frame.
    /// </summary>
    /// <param name="state">The state, another than the window has.</param>
    void SetState(WindowState state);

    /// <summary>
    /// Changes the smallest and the largest size of the client area, and gives the window the nearest size inside them: the one it has,
    /// or the one it returns to when it is not normal (design §6.0.1, "窓の大きさの範囲"). As <see cref="SetState"/>, it is not
    /// called in the reactive flow or in a frame.
    /// </summary>
    /// <param name="limits">The limits.</param>
    void SetSizeLimits(WindowSizeLimits limits);

    /// <summary>
    /// Sets whether the window takes the pointer and the keyboard, which it does from the start: its owner does not while a modal
    /// window is open (design §6.0.1, "モーダルの持ち主のある窓"). After the window closed it does nothing.
    /// </summary>
    /// <param name="enabled">Whether it does.</param>
    void SetEnabled(bool enabled);

    /// <summary>
    /// Gives a window that another one owns another owner: it stays above the new one and hides while that one is minimized (design
    /// §2.7, "別の窓へ移す時"). It keeps its place on the screen, and no window is activated. As <see cref="SetState"/>, it is not called
    /// in the reactive flow or in a frame.
    /// </summary>
    /// <param name="owner">The window that owns it from now on.</param>
    void SetOwner(IPlatformWindow owner);

    /// <summary>
    /// Returns a point of the client area as a point of the screen, both in physical pixels.
    /// </summary>
    /// <param name="clientPoint">The point, from the client area's top left.</param>
    /// <returns>The point of the screen.</returns>
    Vector2 ClientToScreen(Vector2 clientPoint);

    /// <summary>
    /// Returns a point of the screen as a point of the client area, both in physical pixels.
    /// </summary>
    /// <param name="screenPoint">The point of the screen.</param>
    /// <returns>The point, from the client area's top left; outside the area too.</returns>
    Vector2 ScreenToClient(Vector2 screenPoint);

    /// <summary>
    /// Gets a value indicating whether <see cref="Announce"/> does anything now: a message that has to be put together first is not
    /// when nothing listens.
    /// </summary>
    bool HearsAnnouncements { get; }

    /// <summary>
    /// Has assistive technology read a message, when any listens (design §4.4.1, "命令で読ませる口"). The core calls it for a window
    /// that is open, in front or not.
    /// </summary>
    /// <param name="message">The message, not empty.</param>
    /// <param name="priority">How much it matters.</param>
    void Announce(string message, AnnouncePriority priority);

    /// <summary>
    /// Asks the window to close, as its close button does.
    /// </summary>
    void RequestClose();

    /// <summary>
    /// Asks the window to minimize and returns at once: the window changes after the caller returns, as from the system menu
    /// (design §6.0.2, decided in PR #1012's question 10). After the window closed it does nothing.
    /// </summary>
    void Minimize();

    /// <summary>
    /// Asks the window to restore when it is maximized, and to maximize otherwise, and returns at once, as <see cref="Minimize"/>
    /// does. The window reads its state when it carries out the request, not when the request is made: two requests before the
    /// window changes maximize and then restore (design §6.0.2, "操作").
    /// </summary>
    void ToggleMaximize();

    /// <summary>
    /// Makes the window's title bar dark or light (design §13.2, "題名の棒"). The window core calls it each time the root wrapper
    /// tells the window's surface another value (<see cref="WindowSurface.SetDarkTitleBar"/>).
    /// </summary>
    /// <param name="dark"><see langword="true"/> for a dark title bar; <see langword="false"/> for a light one.</param>
    void SetDarkTitleBar(bool dark);
}
