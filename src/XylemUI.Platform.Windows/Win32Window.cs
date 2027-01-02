using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// A top-level Win32 window.
/// </summary>
/// <remarks>
/// Create, use, and dispose the window on the UI thread (<see cref="UiThread"/>). Native code identifies the window only by a
/// generational id from the handle table, never by its address (design §2.12, Invariant 8).
/// </remarks>
public sealed unsafe partial class Win32Window : IDisposable
{
    /// <summary>
    /// The message that carries <see cref="ToggleMaximize"/>'s request to the window itself, to be decided when the loop handles it
    /// (<c>WM_APP + 1</c> is <see cref="WmAccessKitAction"/>).
    /// </summary>
    internal const uint WmToggleMaximize = WM.WM_APP + 2;

    private const string ClassName = "XylemUI.Window";
    private const uint WmClose = WM.WM_CLOSE;
    private const uint WmDestroy = WM.WM_DESTROY;
    private const uint WmNcCreate = WM.WM_NCCREATE;
    private const uint WmNcDestroy = WM.WM_NCDESTROY;
    private const uint WmSize = WM.WM_SIZE;
    private const uint WmSettingChange = WM.WM_SETTINGCHANGE;
    private const uint WmSysColorChange = WM.WM_SYSCOLORCHANGE;
    private const uint WmDwmColorizationColorChanged = WM.WM_DWMCOLORIZATIONCOLORCHANGED;
    private const uint WmDpiChanged = WM.WM_DPICHANGED;
    private const uint WmWindowPosChanged = WM.WM_WINDOWPOSCHANGED;
    private const uint WmShowWindow = WM.WM_SHOWWINDOW;
    private const float BaseDpi = 96;
    private const nuint SizeMinimized = SIZE_MINIMIZED;
    private const nuint SizeMaximized = SIZE_MAXIMIZED;
    private const nuint SizeRestored = SIZE_RESTORED;

    private static bool _classRegistered;

    private readonly nint _id;
    private readonly Win32Window? _owner;
    private HWND _hwnd;

    // The windows this one owns that wait for their file dialog before they are destroyed, whether this one waits for them to be
    // destroyed itself, and whether its own owner counts it among those that wait.
    private int _ownedWaiting;
    private bool _destroyAfterOwned;
    private bool _waitsForDialog;
    private Action? _renderPendingResize;
    private bool _resizePending;

    // Hidden by a change of the window's position, and hidden or minimized (ReadVisibility).
    private bool _hidden;
    private bool _stopped;

    // Hidden because its owner was minimized or hidden with its own owner (FollowOwner).
    private bool _hiddenWithOwner;
    private int _pendingWidth;
    private int _pendingHeight;
    private Action? _raiseTextRenderingChanged;
    private Action? _raiseScaleChanged;
    private Action? _raiseMaximizedChanged;
    private bool _maximized;
    private bool _maximizedPending;
    private HMONITOR _monitor;
    private bool _mica;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Window"/> class. The window is hidden until <see cref="Show"/> is called.
    /// </summary>
    /// <param name="title">The title bar text.</param>
    /// <param name="width">The width of the client area, in logical pixels: times <see cref="ScaleFactor"/> on the screen.</param>
    /// <param name="height">The height of the client area, in logical pixels.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="Win32Exception">The window could not be created.</exception>
    /// <exception cref="InvalidOperationException">
    /// DirectWrite could not read how the window's text is drawn (<see cref="TextRendering"/>); the window was destroyed.
    /// </exception>
    [UiThreadOnly]
    public Win32Window(string title, int width, int height)
        : this(title, width, height, TitleBarKind.System) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Window"/> class, with who draws its title bar. The window is hidden until
    /// <see cref="Show"/> is called.
    /// </summary>
    /// <param name="title">The title bar text.</param>
    /// <param name="width">The width of the client area, in logical pixels: times <see cref="ScaleFactor"/> on the screen.</param>
    /// <param name="height">The height of the client area, in logical pixels.</param>
    /// <param name="titleBar">Who draws the title bar: with <see cref="TitleBarKind.Custom"/>, the client area takes the place of
    /// the OS's title bar, and the tree's window control areas answer the OS's hit test (design §6.0.2).</param>
    /// <param name="mica">Whether the window shows the OS's Mica material behind a DirectComposition swap chain (design §6.0.2,
    /// "Mica の描き方"): the window has no redirection bitmap, DWM draws its system backdrop, and its text is grayscale. The caller
    /// passes <see langword="true"/> only from build 22621 on.</param>
    /// <param name="position">The window's corner on the virtual screen, in physical pixels; <see langword="null"/> where Windows
    /// puts it.</param>
    /// <param name="state">How <see cref="Show"/> shows the window; the size and the position are the ones it returns to.</param>
    /// <param name="owner">The window that owns this one: Windows keeps this one above it and hides it when the owner is minimized. With
    /// no position, the window is centered on it.</param>
    /// <param name="sizeLimits">The smallest and the largest size of the client area, which the size is inside.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="titleBar"/> is neither of the values of
    /// <see cref="TitleBarKind"/>.</exception>
    /// <exception cref="Win32Exception">The window could not be created.</exception>
    /// <exception cref="InvalidOperationException">
    /// DirectWrite could not read how the window's text is drawn (<see cref="TextRendering"/>); the window was destroyed.
    /// </exception>
    [UiThreadOnly]
    internal Win32Window(
        string title,
        float width,
        float height,
        TitleBarKind titleBar,
        bool mica = false,
        XylemUI.ScreenPoint? position = null,
        WindowState state = WindowState.Normal,
        Win32Window? owner = null,
        WindowSizeLimits sizeLimits = default
    )
    {
        ArgumentNullException.ThrowIfNull(title);
        UiThread.VerifyAccess();
        if (titleBar is not (TitleBarKind.System or TitleBarKind.Custom))
        {
            throw new ArgumentOutOfRangeException(nameof(titleBar), titleBar, "The title bar is neither the OS's nor the tree's.");
        }

        // Before the window exists: its WM_NCCALCSIZE and WM_CREATE come from inside CreateWindowExW.
        _titleBar = titleBar;
        SizeLimits = sizeLimits;
        _mica = mica;
        _owner = owner;
        _openState = state;
        EnsureClassRegistered();

        // Made on the owner's monitor, so that it is sized for that monitor's scale before it is centered.
        XylemUI.ScreenPoint? corner = position ?? owner?.WorkAreaCorner();
        _id = NativeHandleTable.Register(this);
        HWND hwnd;
        fixed (char* className = ClassName)
        {
            fixed (char* windowName = title)
            {
                // A Mica window's content is a DirectComposition visual, so it needs no redirection bitmap (GPUI's events.rs
                // lines 513 to 515), and DWM's material shows where the visual is transparent.
                hwnd = CreateWindowExW(
                    mica ? (uint)WS.WS_EX_NOREDIRECTIONBITMAP : 0,
                    className,
                    windowName,
                    Style,
                    corner?.X ?? CW_USEDEFAULT,
                    corner?.Y ?? CW_USEDEFAULT,
                    CW_USEDEFAULT,
                    CW_USEDEFAULT,
                    owner?._hwnd ?? HWND.NULL,
                    HMENU.NULL,
                    GetModuleHandleW(null),
                    (void*)_id
                );
            }
        }

        if (hwnd == HWND.NULL)
        {
            int error = Marshal.GetLastSystemError();
            NativeHandleTable.Release(_id);
            throw new Win32Exception(error);
        }

        _hwnd = hwnd;

        // The window is made where Windows puts it and then sized for the scale of the monitor it is on, as GPUI and Avalonia do
        // (design §6.1.1, "Windows' display scale"). A window whose size or text rendering cannot be set is destroyed, so that no
        // native window or handle-table entry outlives the constructor that threw.
        try
        {
            ScaleFactor = GetDpiForWindow(hwnd) / BaseDpi;
            ResizeClient(hwnd, width, height);
            if ((position ?? CenterOn(owner)) is { } place)
            {
                PlaceAt(place, width, height);
            }

            _monitor = MonitorFromWindow(hwnd, MONITOR.MONITOR_DEFAULTTONEAREST);

            // A backdrop DWM refuses leaves the window opaque, drawn with the theme's color, as one made before build 22621 (design
            // §6.0.2, "使う時"): opening the window does not fail for it.
            if (mica && BackdropSetter(hwnd, DWM_SYSTEMBACKDROP_TYPE.DWMSBT_MAINWINDOW) < 0)
            {
                _mica = false;
            }

            TextRendering = ReadTextRenderingFor(_monitor);
            CreateTouchpad(hwnd);
            CreateDropTarget(hwnd);
        }
        catch
        {
            _ = DestroyWindow(hwnd);
            throw;
        }
    }

    /// <summary>
    /// Occurs on the UI thread when <see cref="ScaleFactor"/> changed: the window moved to a monitor of another scale, or the
    /// monitor's scale changed (<c>WM_DPICHANGED</c>). The window has its new size by then.
    /// </summary>
    public event EventHandler? ScaleChanged;

    /// <summary>
    /// Gets or sets what receives whether the window shows, when that changes: <see langword="false"/> when it was hidden or
    /// minimized, <see langword="true"/> when it is neither again (<c>WM_WINDOWPOSCHANGED</c>, design §2.11, "Frames of hidden and
    /// minimized windows"); <see langword="null"/> for nothing. It is called inside the message, before the <c>WM_SIZE</c> the
    /// message sends.
    /// </summary>
    internal Action<bool>? VisibilityChanged { get; set; }

    /// <summary>
    /// Gets a value indicating whether the window shows: <see langword="false"/> while it is hidden or minimized. A window that
    /// was never shown shows, since hiding is read from the changes; for a host that starts to listen to
    /// <see cref="VisibilityChanged"/> after the window was shown.
    /// </summary>
    internal bool IsShowing => !_stopped;

    /// <summary>
    /// Gets or sets what receives whether the window is maximized, when a size change maximizes or restores it (<c>WM_SIZE</c>'s
    /// <c>SIZE_MAXIMIZED</c> and <c>SIZE_RESTORED</c>, design §6.0.2, "状態の値"); <see langword="null"/> for nothing. It is called
    /// before the synchronous resize path of the same <c>WM_SIZE</c>; during a synchronous render, after it, before the size kept
    /// for later is rendered. Minimizing calls nothing: the value stays.
    /// </summary>
    internal Action<bool>? MaximizedChanged { get; set; }

    /// <summary>
    /// Gets a value indicating whether the window is maximized (<c>IsZoomed</c>); in the full screen, whether it was before (design
    /// §6.0.2, "全画面と最小化"); <see langword="false"/> after it is destroyed.
    /// </summary>
    internal bool IsMaximized =>
        _hwnd != HWND.NULL && (_fullScreen ? _beforeFullScreen.showCmd == SW.SW_SHOWMAXIMIZED : IsZoomed(_hwnd) != BOOL.FALSE);

    /// <summary>
    /// Occurs on the UI thread after the window has been destroyed.
    /// </summary>
    public event EventHandler? Closed;

    /// <summary>
    /// Occurs on the UI thread when <see cref="TextRendering"/> changed: a setting of Windows changed (<c>WM_SETTINGCHANGE</c>), or
    /// the window moved to a monitor whose text is drawn otherwise.
    /// The renderer and the text of the window take the new value.
    /// </summary>
    public event EventHandler? TextRenderingChanged;

    /// <summary>
    /// Gets or sets what reads the app tier's OS settings again when the window receives <c>WM_SETTINGCHANGE</c>,
    /// <c>WM_SYSCOLORCHANGE</c>, or <c>WM_DWMCOLORIZATIONCOLORCHANGED</c> (design §6.0, "OS settings"; §13.2, "読み直す時");
    /// <see langword="null"/> for nothing. Windows sends the three messages to every top-level window, and none to a message-only
    /// window. It is called inside the message; for <c>WM_SETTINGCHANGE</c>, after the window read how its text is drawn again.
    /// </summary>
    internal Action? SettingsMessageReceived { get; set; }

    /// <summary>
    /// Gets how the window's text is drawn (design §5.0.3, "ClearType"): read for the window's monitor when the window is created,
    /// when it moves to another monitor, and when a setting of Windows changes. Every window is opaque until Mica (§13.2), so the coverage is ClearType when
    /// Windows asks for it and the monitor has a row of subpixels. When Windows does not smooth the edges of fonts, the glyphs are
    /// bilevel (<see cref="TextRenderingParameters.IsAliased"/>, design §5.0.3, "When fonts are not smoothed").
    /// </summary>
    public TextRenderingParameters TextRendering { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window shows Mica: it was made with Mica, DWM took the system backdrop, and
    /// <see cref="StopMica"/> was not called. The host draws such a window with a composition swap chain (design §6.0.2, "Mica の描き方").
    /// </summary>
    internal bool UsesMica => _mica;

    /// <summary>
    /// Gets or sets what sets the window's system backdrop (<c>DwmSetWindowAttribute</c> with <c>DWMWA_SYSTEMBACKDROP_TYPE</c>) and
    /// returns its result. A test seam: the tests set one that fails, which no test machine's DWM does.
    /// </summary>
    internal static delegate* managed<HWND, DWM_SYSTEMBACKDROP_TYPE, HRESULT> BackdropSetter { get; set; } = &SetSystemBackdrop;

    /// <summary>
    /// Gets or sets what reads <see cref="TextRendering"/>, for the tests of the conditions without changing a setting of Windows.
    /// </summary>
    internal static Func<HMONITOR, TextRenderingParameters> TextRenderingReader { get; set; } =
        static monitor => Win32TextRendering.Read(monitor, isOpaque: true);

    /// <summary>
    /// Gets the window's scale: its monitor's DPI over 96, not rounded (1.25 at 125 %). The display list multiplies logical pixels
    /// by it (design §6.1.1, "Windows' display scale").
    /// </summary>
    public float ScaleFactor { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the native window still exists.
    /// </summary>
    public bool IsAlive => _hwnd != HWND.NULL;

    /// <summary>
    /// Gets or sets the synchronous render path: called inside the window procedure with the new client size in physical pixels
    /// whenever the size changes, also while the OS runs its own modal loop during a resize drag and the message loop is stopped
    /// (design §2.11.1). It runs inside <see cref="SynchronousRenderGuard"/>. A size change that arrives while a synchronous
    /// render is running is not rendered on the spot; the latest one is rendered once after the outermost render ends.
    /// Application callbacks raised meanwhile also run after it.
    /// </summary>
    public Action<Win32Window, int, int>? SynchronousRender { get; set; }

    /// <summary>
    /// Gets the number of size changes that arrived while a synchronous render was already running and were not rendered on the
    /// spot. The latest of them is rendered after the outermost render.
    /// </summary>
    internal int DroppedNestedResizes { get; private set; }

    /// <summary>
    /// Gets the native window handle, or zero after the window has been destroyed.
    /// </summary>
    internal HWND Hwnd => _hwnd;

    /// <summary>
    /// Gets the native window handle (<c>HWND</c>), for a renderer that draws into the window; zero after it is destroyed.
    /// </summary>
    public nint Handle => _hwnd;

    /// <summary>
    /// Gets the size of the client area, in physical pixels.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public (int Width, int Height) ClientSize
    {
        get
        {
            UiThread.VerifyAccess();
            RECT client;
            _ = GetClientRect(_hwnd, &client);
            return (client.right - client.left, client.bottom - client.top);
        }
    }

    /// <summary>
    /// Gets or sets a hook that sees every message before the window handles it. Returning <see langword="true"/> marks the
    /// message as handled. Used by tests, and by the E2E scenes that time a WM_SIZE, to run code inside the window procedure.
    /// </summary>
    internal Func<Win32Window, uint, bool>? MessageHook { get; set; }

    /// <summary>
    /// Shows the window, the first time in the state it was made with.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The window has been destroyed.</exception>
    [UiThreadOnly]
    public void Show()
    {
        UiThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(!IsAlive, this);
        if (_shown)
        {
            _ = ShowWindow(_hwnd, SW.SW_SHOW);
        }
        else
        {
            ShowFirst();
        }
    }

    /// <summary>
    /// Gets or sets what takes the request to close the window (<c>WM_CLOSE</c>) and returns whether it did; with none, or when it
    /// returns <see langword="false"/>, the window is destroyed.
    /// </summary>
    internal Func<bool>? CloseRequested { get; set; }

    /// <summary>
    /// Brings the window to the front and activates it: a minimized window is restored to the state it had. Windows refuses it for a
    /// process that is not in front, and flashes the taskbar button instead (Microsoft's page of <c>SetForegroundWindow</c>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal void Activate()
    {
        UiThread.VerifyAccess();

        // A window that opens inside a frame shows after its first frame, and is activated then.
        if (!_shown)
        {
            return;
        }

        if (IsIconic(_hwnd) != BOOL.FALSE)
        {
            _ = ShowWindow(_hwnd, SW.SW_RESTORE);
        }

        _ = SetForegroundWindow(_hwnd);
    }

    /// <summary>
    /// Puts the window over the others and activates none; a minimized window is restored first.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal void BringToFront()
    {
        UiThread.VerifyAccess();
        if (!_shown)
        {
            return;
        }

        if (IsIconic(_hwnd) != BOOL.FALSE)
        {
            _ = ShowWindow(_hwnd, SW.SW_SHOWNOACTIVATE);
        }

        _ = SetWindowPos(_hwnd, HWND.HWND_TOP, 0, 0, 0, 0, SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_NOACTIVATE | SWP.SWP_NOOWNERZORDER);
    }

    /// <summary>
    /// Sets whether the window takes the pointer and the keyboard (<c>EnableWindow</c>): not while a modal window that it owns is open.
    /// </summary>
    /// <param name="enabled">Whether it does.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal void SetEnabled(bool enabled)
    {
        UiThread.VerifyAccess();
        if (IsAlive)
        {
            _ = EnableWindow(_hwnd, enabled);
        }
    }

    /// <summary>
    /// Asks the window to close, as the close button does. The window is destroyed when the message loop handles the request.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="Win32Exception">The request could not be posted, as when the thread's message queue is full.</exception>
    [UiThreadOnly]
    public void RequestClose()
    {
        UiThread.VerifyAccess();
        Post(WmClose, 0);
    }

    /// <summary>
    /// Asks the window to minimize: posts <c>WM_SYSCOMMAND</c> with <c>SC_MINIMIZE</c>, the system menu's command, and returns at once
    /// (design §6.0.2, decided in PR #1012's question 10). After the window is destroyed it does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="Win32Exception">The request could not be posted, as when the thread's message queue is full.</exception>
    [UiThreadOnly]
    internal void Minimize() => PostSysCommand(SC.SC_MINIMIZE);

    /// <summary>
    /// Asks the window to restore when it is maximized and to maximize otherwise, and returns at once, as <see cref="Minimize"/>
    /// does. Which of the two is decided when the message loop handles the request, not when it is made (design §6.0.2, "操作"):
    /// two requests before the loop runs maximize and then restore, as two clicks of the button do. A minimized window turns to the
    /// other of the two states it was in before it was minimized. After the window is destroyed it does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="Win32Exception">The request could not be posted, as when the thread's message queue is full.</exception>
    [UiThreadOnly]
    internal void ToggleMaximize() => Post(WmToggleMaximize, 0);

    /// <summary>
    /// Destroys the window at once if it still exists.
    /// </summary>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (!IsAlive || DeferDestroy())
        {
            return;
        }

        Destroy();
        if (!_waitsForDialog || _owner is not { } owner)
        {
            return;
        }

        _waitsForDialog = false;
        if (--owner._ownedWaiting == 0 && owner._destroyAfterOwned)
        {
            owner.Dispose();
        }
    }

    /// <summary>
    /// Gets or sets what keeps the window from being destroyed while it owns an open file dialog: it returns
    /// <see langword="true"/> when one is open, and then destroys the window with <see cref="Dispose"/> once the dialog has closed
    /// (design §6.0.3, "持ち主の窓が閉じる時").
    /// </summary>
    internal Func<bool>? DestroyDeferral { get; set; }

    // Hides the window instead of destroying it while a dialog it owns is open, or a window it owns waits for one: Windows destroys the
    // windows a window owns with it. The last of those windows to go destroys this one (Dispose).
    private bool DeferDestroy()
    {
        bool dialog = DestroyDeferral?.Invoke() == true;
        if (!dialog && _ownedWaiting == 0)
        {
            return false;
        }

        _destroyAfterOwned = !dialog;
        if (!_waitsForDialog)
        {
            _waitsForDialog = true;
            if (_owner is { } owner)
            {
                owner._ownedWaiting++;
            }
        }

        _ = ShowWindow(_hwnd, SW.SW_HIDE);
        return true;
    }

    // A command of the system menu, posted: a click's handler runs inside the input's dispatch, where ShowWindow would run the
    // synchronous resize path (design §6.0.2, "操作"). GPUI posts too (ShowWindowAsync, events.rs lines 1129 to 1137).
    private void PostSysCommand(int command) => Post(WmSysCommand, (nuint)command);

    // A failed post throws: the request of a click would else be lost with no sign (Win32Accessibility.OnAction checks it too).
    private void Post(uint message, nuint wParam)
    {
        UiThread.VerifyAccess();
        if (IsAlive && PostMessageW(_hwnd, message, wParam, default) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }
    }

    // WmToggleMaximize, handled: the state is read now, so that the requests posted before it have already run. The command goes
    // through WM_SYSCOMMAND, as the system menu's does, in the window procedure and not inside the input's dispatch. A minimized
    // window has no IsZoomed state; its placement keeps whether it returns maximized, and the toggle sets the other one. A window whose
    // size the user cannot change is only restored.
    private void ToggleMaximizeNow()
    {
        if (SizeLimits.IsFixed && !_wasMaximized)
        {
            return;
        }

        if (IsIconic(_hwnd) == BOOL.FALSE)
        {
            _ = SendMessageW(_hwnd, WmSysCommand, (nuint)(IsZoomed(_hwnd) != BOOL.FALSE ? SC.SC_RESTORE : SC.SC_MAXIMIZE), default);
            return;
        }

        WINDOWPLACEMENT placement = default;
        placement.length = (uint)sizeof(WINDOWPLACEMENT);
        if (GetWindowPlacement(_hwnd, &placement) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        bool wasMaximized = (placement.flags & WPF_RESTORETOMAXIMIZED) != 0;
        placement.flags &= ~(uint)WPF_RESTORETOMAXIMIZED;
        placement.showCmd = (uint)(wasMaximized ? SW.SW_SHOWNORMAL : SW.SW_SHOWMAXIMIZED);
        if (SetWindowPlacement(_hwnd, &placement) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }
    }

    // WM_SIZE's maximized and restored kinds (design §6.0.2, "状態の値"): the value goes to the core before the frame of the size
    // runs. During a synchronous render the core is in a frame, so the value waits for its end, with the size the render keeps.
    // One notice waits, with the latest value: it is queued before the pending resize's render (RenderSynchronously queues that
    // after this), so the render draws with the value of the last size, also when a later WM_SIZE changed it. The state is a
    // value, not an event: an earlier value that a later one replaced is not told (WM_ACTIVATE's notices are events, each told).
    private void ReadMaximized(WPARAM wParam)
    {
        nuint kind = (nuint)wParam;
        if ((kind != SizeMaximized && kind != SizeRestored) || _fullScreen)
        {
            return;
        }

        _maximized = kind == SizeMaximized;
        if (!_maximizedPending)
        {
            _maximizedPending = true;
            SynchronousRenderGuard.RunOrDefer(_raiseMaximizedChanged ??= RaiseMaximizedChanged);
        }
    }

    private void RaiseMaximizedChanged()
    {
        _maximizedPending = false;
        MaximizedChanged?.Invoke(_maximized);
    }

    private void RenderSynchronously(WPARAM wParam, LPARAM lParam)
    {
        if (SynchronousRender is null || (nuint)wParam == SizeMinimized)
        {
            return;
        }

        // WM_SIZE packs the new client width and height into the low and high words of lParam.
        int width = (int)((nuint)lParam & 0xFFFF);
        int height = (int)(((nuint)lParam >> 16) & 0xFFFF);

        if (SynchronousRenderGuard.IsActive)
        {
            // The render changed the size again, or another window's render did. Running the pipeline inside itself would render
            // twice and re-enter layout. Keep the latest size and render it once when the outermost render ends: inside the OS
            // modal loop no frame comes to do it (design §2.11.1).
            DroppedNestedResizes++;
            _pendingWidth = width;
            _pendingHeight = height;
            if (!_resizePending)
            {
                _resizePending = true;
                SynchronousRenderGuard.RunOrDefer(_renderPendingResize ??= RenderPendingResize);
            }

            return;
        }

        RenderInsideGuard(width, height);
    }

    private void RenderPendingResize()
    {
        _resizePending = false;
        if (IsAlive && SynchronousRender is not null)
        {
            RenderInsideGuard(_pendingWidth, _pendingHeight);
        }
    }

    private void RenderInsideGuard(int width, int height)
    {
        // Not a using block: when the render throws and a deferred callback throws at the end of the scope as well, the window
        // procedure's barrier must see both (a using block would let the second replace the first).
        Exception? renderError = null;
        SynchronousRenderGuard.Scope scope = SynchronousRenderGuard.Enter();
        try
        {
            SynchronousRender?.Invoke(this, width, height);
        }
        catch (Exception exception)
        {
            renderError = exception;
        }

        try
        {
            scope.Dispose();
        }
        catch (Exception deferredError) when (renderError is not null)
        {
            throw new AggregateException("The synchronous render and a deferred callback both threw.", renderError, deferredError);
        }

        if (renderError is not null)
        {
            ExceptionDispatchInfo.Throw(renderError);
        }
    }

    /// <summary>
    /// Gets or sets what runs before the window is destroyed, while its window handle still works: the core closes the native views then
    /// (design §5.0.6, decision 12). It runs again for the <c>WM_DESTROY</c>, which a window Windows destroys with its owner gets alone;
    /// <see langword="null"/> for nothing.
    /// </summary>
    internal Action? Destroying { get; set; }

    private void Destroy()
    {
        Destroying?.Invoke();
        if (IsAlive)
        {
            _ = DestroyWindow(_hwnd);
        }
    }

    private void RaiseClosed() => Closed?.Invoke(this, EventArgs.Empty);

    // WM_CLOSE for a window with an owner that decides. One that has none left by now closes as a plain window does.
    private void AskToClose()
    {
        if (IsAlive && CloseRequested?.Invoke() != true && !DeferDestroy())
        {
            Destroy();
        }
    }

    // WM_DPICHANGED, in the order of design §6.1.1: the scale, then the text rendering of the monitor the suggested rectangle is
    // on (the window is still on the one before), then the rectangle, whose WM_SIZE renders with both.
    private void ChangeScale(HWND hwnd, WPARAM wParam, RECT* suggested)
    {
        // The new DPI is in the low word of wParam; the high word holds the same for the other axis.
        float scale = ((uint)(nuint)wParam & 0xFFFF) / BaseDpi;
        bool changed = scale != ScaleFactor;
        ScaleFactor = scale;
        _monitor = MonitorFromRect(suggested, MONITOR.MONITOR_DEFAULTTONEAREST);
        ReadTextRendering(_monitor);
        if (_fullScreen && IsIconic(hwnd) == BOOL.FALSE)
        {
            // Not the rectangle Windows suggests, which scales the window: it covers the monitor at every scale.
            CoverMonitor(_monitor);
        }
        else
        {
            _ = SetWindowPos(
                hwnd,
                HWND.NULL,
                suggested->left,
                suggested->top,
                suggested->right - suggested->left,
                suggested->bottom - suggested->top,
                SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE
            );
        }

        if (changed)
        {
            SynchronousRenderGuard.RunOrDefer(_raiseScaleChanged ??= () => ScaleChanged?.Invoke(this, EventArgs.Empty));
        }
    }

    // The window does not show while it is hidden or minimized. Hidden is read from the flags of the change, not from the window's
    // state now, so that a window that was never shown counts as showing and draws (the tests' and the benchmarks' windows).
    // Minimized is the window's state inside the message. Destroying a window that shows hides it first, so a window being closed
    // tells that it stopped showing.
    private void ReadVisibility(HWND hwnd, WINDOWPOS* position)
    {
        if ((position->flags & SWP.SWP_HIDEWINDOW) != 0)
        {
            _hidden = true;
        }
        else if ((position->flags & SWP.SWP_SHOWWINDOW) != 0)
        {
            _hidden = false;
        }

        bool stopped = _hidden || IsIconic(hwnd) != BOOL.FALSE;
        if (stopped != _stopped)
        {
            _stopped = stopped;
            VisibilityChanged?.Invoke(!stopped);
        }
    }

    // A minimized window hides only the windows it owns itself, so a window that is hidden with its owner hides its own, and shows them
    // again when it is back (design §6.0.1, "Win32 の持ち主のある窓"). ShowOwnedPopups shows no window but those it or a minimized owner
    // hid. A window that is minimized itself keeps its own hidden: restoring it shows them. It comes back minimized, where DefWindowProc
    // would restore it (SW_SHOWNOACTIVATE), so DefWindowProc does not get that message. Returns whether the message was handled.
    private bool FollowOwner(HWND hwnd, bool shown, int reason)
    {
        if (!shown)
        {
            if (reason == SW.SW_PARENTCLOSING)
            {
                _hiddenWithOwner |= IsWindowVisible(hwnd) != BOOL.FALSE;
                _ = ShowOwnedPopups(hwnd, BOOL.FALSE);
            }

            return false;
        }

        bool wasHidden = _hiddenWithOwner;
        _hiddenWithOwner = false;
        if (reason == SW.SW_PARENTOPENING)
        {
            if (!wasHidden)
            {
                // Hidden or shown by something else meanwhile. Windows may still count it as hidden with its owner, as it does after the
                // case below.
                return true;
            }

            if (IsIconic(hwnd) != BOOL.FALSE)
            {
                _ = ShowWindow(hwnd, SW.SW_SHOWNA);
                return true;
            }
        }

        if (IsIconic(hwnd) == BOOL.FALSE)
        {
            _ = ShowOwnedPopups(hwnd, BOOL.TRUE);
        }

        return false;
    }

    // A monitor of the same scale sends no WM_DPICHANGED (design §5.0.3, "ClearType"), so a move reads the text rendering again
    // when the monitor changed. The window procedure still calls DefWindowProc, so that WM_SIZE and WM_MOVE come.
    private void MoveMonitor(HWND hwnd)
    {
        // CreateWindowExW and the constructor's SetWindowPos send WM_WINDOWPOSCHANGED before the constructor reads the monitor and
        // its text rendering inside its own try; until then there is nothing to read again (PR #236 review).
        if (_monitor == HMONITOR.NULL)
        {
            return;
        }

        HMONITOR monitor = MonitorFromWindow(hwnd, MONITOR.MONITOR_DEFAULTTONEAREST);
        if (monitor != _monitor)
        {
            _monitor = monitor;
            ReadTextRendering(monitor);
        }
    }

    // Sizes the window so that its client area is the logical size at the window's scale, with the frame of that DPI; a window whose
    // tree draws its title bar has no top edge, as WM_NCCALCSIZE gives it (design §6.0.2, "クライアント領域の大きさ").
    private void ResizeClient(HWND hwnd, float width, float height)
    {
        var frame = new RECT
        {
            right = (int)DisplayList.RoundToPixel(width * ScaleFactor),
            bottom = (int)DisplayList.RoundToPixel(height * ScaleFactor),
        };
        if (AdjustWindowRectExForDpi(&frame, Style, BOOL.FALSE, 0, GetDpiForWindow(hwnd)) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        if (_titleBar == TitleBarKind.Custom)
        {
            frame.top = 0;
        }

        const uint Flags = SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE;
        if (SetWindowPos(hwnd, HWND.NULL, 0, 0, frame.right - frame.left, frame.bottom - frame.top, Flags) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }
    }

    // Every WM_SETTINGCHANGE reads again rather than matching the setting it names: the values come from several settings (font
    // smoothing, and the gamma and contrast the ClearType tuner writes), and the message is rare.
    private void ReadTextRendering(HMONITOR monitor)
    {
        TextRenderingParameters read = ReadTextRenderingFor(monitor);
        if (read != TextRendering)
        {
            TextRendering = read;
            SynchronousRenderGuard.RunOrDefer(_raiseTextRenderingChanged ??= () => TextRenderingChanged?.Invoke(this, EventArgs.Empty));
        }
    }

    // A Mica window is not opaque, so its text is grayscale (design §5.0.3, "ClearType", condition 2).
    private TextRenderingParameters ReadTextRenderingFor(HMONITOR monitor)
    {
        TextRenderingParameters read = TextRenderingReader(monitor);
        return _mica ? read with { Coverage = GlyphCoverage.Gray } : read;
    }

    private static HRESULT SetSystemBackdrop(HWND hwnd, DWM_SYSTEMBACKDROP_TYPE type)
    {
        int value = (int)type;
        return DwmSetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE, &value, sizeof(int));
    }

    /// <summary>
    /// Stops the window's Mica: DWM draws no system backdrop, and the text may be ClearType again. The host calls it when the
    /// DirectComposition swap chain could not be made and the window is drawn opaque with the theme's color instead (design
    /// §6.0.2, "寿命"). The window keeps <c>WS_EX_NOREDIRECTIONBITMAP</c>, which does not come off after the window is made; the
    /// opaque flip-model swap chain is shown without a redirection bitmap. A backdrop DWM refuses to take off is left: the opaque
    /// swap chain covers it.
    /// </summary>
    [UiThreadOnly]
    internal void StopMica()
    {
        UiThread.VerifyAccess();
        if (!_mica)
        {
            return;
        }

        _mica = false;
        _ = BackdropSetter(_hwnd, DWM_SYSTEMBACKDROP_TYPE.DWMSBT_NONE);
        ReadTextRendering(_monitor);
    }

    private static void EnsureClassRegistered()
    {
        if (_classRegistered)
        {
            return;
        }

        // Before the first window, so that every window of the process is drawn in the screen's pixels at every scale (design
        // §6.1.1, "Windows' display scale"). It fails when the app's manifest declared an awareness already, or when the process
        // has read a DPI; the process then keeps the one it has.
        _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        fixed (char* className = ClassName)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = (uint)(CS.CS_HREDRAW | CS.CS_VREDRAW),
                lpfnWndProc = &WindowProcedure,
                hInstance = GetModuleHandleW(null),
                hCursor = LoadCursorW(HINSTANCE.NULL, IDC.IDC_ARROW),
                lpszClassName = className,
            };

            if (RegisterClassExW(&windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastSystemError());
            }
        }

        _classRegistered = true;
        ReadWheelSettings();
    }

    // Every message for every XylemUI window enters here. No managed exception may leave this method (Invariant 13).
    [UnmanagedCallersOnly]
    private static LRESULT WindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        // DefWindowProc, whose loops wait for the user, is outside the run.
        bool timed = UiWork.Begin(WorkKindOf(message));
        try
        {
            if (message == WmNcCreate)
            {
                // The id passed to CreateWindowExW comes back here before any message that needs the window object.
                var create = (CREATESTRUCTW*)lParam;
                _ = SetWindowLongPtrW(hwnd, GWLP.GWLP_USERDATA, (nint)create->lpCreateParams);
            }

            nint id = GetWindowLongPtrW(hwnd, GWLP.GWLP_USERDATA);
            LRESULT result = 0;
            if (id != 0 && NativeHandleTable.TryResolve(id, out Win32Window? window))
            {
                UiWork.LeaveOut(window.IsTool);
                if (window.HandleMessage(hwnd, message, wParam, lParam, ref result))
                {
                    return result;
                }
            }
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }
        finally
        {
            if (timed)
            {
                UiWork.End();
            }
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    /// <summary>
    /// Returns what a message brings, for the developer tools' times (design §12.6).
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The kind; <see cref="WorkKind.Window"/> for all but the input and the requests of assistive technology.</returns>
    internal static WorkKind WorkKindOf(uint message) =>
        message switch
        {
            WM.WM_GETOBJECT or WmAccessKitAction => WorkKind.Accessibility,
            WM.WM_CHAR => WorkKind.Text,
            >= WM.WM_KEYFIRST and <= WM.WM_KEYLAST => WorkKind.Key,
            >= WM.WM_NCMOUSEMOVE and <= WM.WM_NCXBUTTONDBLCLK => WorkKind.Pointer,
            >= WM.WM_MOUSEFIRST and <= WM.WM_MOUSELAST => WorkKind.Pointer,
            >= WM.WM_NCPOINTERUPDATE and <= WM.WM_POINTERROUTEDRELEASED => WorkKind.Pointer,
            WM.WM_NCHITTEST or WM.WM_SETCURSOR or WM.WM_CAPTURECHANGED or WM.WM_MOUSELEAVE or WM.WM_NCMOUSELEAVE => WorkKind.Pointer,
            _ => WorkKind.Window,
        };

    // Returns whether the message was handled; a handled message returns result, 0 unless the handler sets another. A handler that
    // answers 0 does not set it: result comes in as 0, and only WM_GETOBJECT's handler sets it before, to 0 when it does not handle
    // the message.
    private bool HandleMessage(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        if (MessageHook is { } hook && hook(this, message))
        {
            return true;
        }

        if (
            HandleAccessibilityMessage(message, wParam, lParam, ref result)
            || HandleTouchpadMessage(message, wParam)
            || HandleDragFrameTimer(message, wParam)
            || HandleTitleBarMessage(hwnd, message, wParam, lParam, ref result)
            || HandlePointerMessage(hwnd, message, wParam, lParam, ref result)
            || HandleKeyMessage(message, wParam, lParam, ref result)
            || HandlePlacementMessage(hwnd, message, wParam, lParam)
        )
        {
            return true;
        }

        switch (message)
        {
            case WmClose:
                if (CloseRequested is null)
                {
                    if (!DeferDestroy())
                    {
                        Destroy();
                    }
                }
                else
                {
                    // An application callback asks whether the window may close: during a synchronous render it runs after it.
                    SynchronousRenderGuard.RunOrDefer(AskToClose);
                }

                return true;
            case WM.WM_QUERYENDSESSION:
            case WM.WM_ENDSESSION:
                // One answer for every window of the app, whichever receives the query first (design §6.0.3, "受ける窓").
                return Win32SessionWindow.HandleMessage(message, wParam, lParam, out result);
            case WmToggleMaximize:
                ToggleMaximizeNow();
                return true;
            case WmSize:
                ResizeTouchpad(wParam, lParam);
                ReadMaximized(wParam);
                RenderSynchronously(wParam, lParam);
                ReadState(wParam);
                return false;
            case WmSettingChange:
                ReadTextRendering(_monitor);
                ReadWheelSettings();
                SettingsMessageReceived?.Invoke();
                return false;
            case WmSysColorChange:
                // The selection's colors are system colors (design §4.9, "Drawing the selection"), and so are high contrast's
                // (design §13.2, "読み直す時").
                SettingsMessageReceived?.Invoke();
                return false;
            case WmDwmColorizationColorChanged:
                // The accent color: this message came about 0.3 s before the first "ImmersiveColorSet" in spike #888, and the
                // value read in it was already new (design §13.2, "読み直す時").
                SettingsMessageReceived?.Invoke();
                return false;
            case WmDpiChanged:
                ChangeScale(hwnd, wParam, (RECT*)lParam);
                return true;
            case WmWindowPosChanged:
                // Before DefWindowProc, which sends WM_SIZE from inside this message: a window that is restored shows again
                // before that WM_SIZE renders it (design §2.11, "Frames of hidden and minimized windows").
                ReadVisibility(hwnd, (WINDOWPOS*)lParam);
                MoveMonitor(hwnd);
                return false;
            case WmShowWindow:
                return FollowOwner(hwnd, wParam != 0, (int)lParam);
            case WmDestroy:
                Destroying?.Invoke();
                Win32SessionWindow.WindowDestroyed(hwnd);
                KeepLastPlacement();
                DestroyTouchpad();
                DestroyDropTarget(hwnd);

                // An application callback: during a synchronous render it runs after the render returns.
                SynchronousRenderGuard.RunOrDefer(RaiseClosed);
                return true;
            case WmNcDestroy:
                // The last message for this window: no message after it can resolve the id.
                _ = SetWindowLongPtrW(hwnd, GWLP.GWLP_USERDATA, 0);
                NativeHandleTable.Release(_id);
                _hwnd = HWND.NULL;
                return false;
            default:
                return false;
        }
    }
}
