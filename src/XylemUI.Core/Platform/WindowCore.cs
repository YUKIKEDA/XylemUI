using System.Runtime.ExceptionServices;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The half of a window that does not depend on the OS (design §6.0, "The window core"): the tree with a root node that takes the
/// window's size, the frames and the input, the locale keys, the OS's appearance, the window's surface, and the URI launcher provided
/// around the root function and its wrapper, the root scope, the first frame, the OS's settings given to the tree, and what closing the window
/// does. A desktop window and the headless app each hold one, and give it their window tier (<see cref="IPlatformWindow"/>)
/// and the app tier's settings (<see cref="IPlatformSettings"/>).
/// </summary>
/// <remarks>
/// It belongs to the UI thread. A host makes it, then calls <see cref="Connect"/> once, then <see cref="Mount"/> once, and a call
/// out of that order throws; the order in which the host makes its own parts around these calls is its own (design §6.0, "The
/// order of creation"). From <see cref="Connect"/> on it owns the window, and disposes it with itself. It follows
/// the settings' changes from <see cref="Connect"/> until the root is disposed; the settings are the app's, and outlive it.
/// </remarks>
internal sealed class WindowCore : IDisposable
{
    [ThreadStatic]
    private static int _activations;

    private readonly IPlatformSettings _settings;
    private readonly Action<PlatformSettingsChanges> _onSettingsChanged;
    private readonly IReadOnlyList<LocaleData>? _supportedLocales;
    private readonly Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>? _resolveLocale;
    private readonly ILauncher? _launcher;
    private readonly IClipboard? _clipboard;

    // Whether the window's images are its tree's alone: the window is made in no app.
    private readonly bool _ownsImages;

    private IPlatformWindow? _window;
    private IRenderTarget? _target;
    private FileDialogQueue? _fileDialogs;
    private IFrameScheduler? _scheduler;
    private WindowLocale? _locale;

    // The node the app's root function returned the last time, under the theme's wrapper when there is one. It becomes the tree's key
    // root when the root made with it goes into the tree, so a rebuild that fails leaves the key root as it was.
    private NodeHandle _appRoot;
    private WindowAppearance? _appearance;
    private Signal<bool>? _motion;
    private ScopeHandle _rootScope;
    private Func<Element>? _body;
    private Func<Func<Element>, Element>? _wrapper;
    private ScopeRef _rootParent;
    private string _scopeName = string.Empty;
    private int _serial;
    private bool _firstFrameWaits;
    private bool _shown;
    private bool _disposed;

    // The windows this one owns that wait to open (WhenOwns), and what keeps it from taking input: its open modal windows and file
    // dialog.
    private List<Action>? _waiting;

    // What waits for the window's handle (WhenHandled).
    private List<Action<bool>>? _unhandled;
    private int _modals;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowCore"/> class: makes the window of the tree and its root node.
    /// </summary>
    /// <param name="tree">The app's tree (<see cref="AppCore.Tree"/>), which the window's nodes are in beside those of the other
    /// windows.</param>
    /// <param name="settings">The OS's settings of the app tier.</param>
    /// <param name="clipboard">The clipboard the root provides under <see cref="Clipboard.Current"/> (design §6.0, "アプリから使うクリップボード");
    /// <see langword="null"/> for a window that provides none, where the text fields copy and paste nothing.</param>
    /// <param name="launcher">The launcher the root provides under <see cref="Launcher.Current"/> (design §6.0, "URI を開く口");
    /// <see langword="null"/> for a window that provides none, as the benchmarks' windows.</param>
    /// <param name="supportedLocales">The tables of the locales the app supports; <see langword="null"/> for none.</param>
    /// <param name="resolveLocale">What resolves the app's locale; <see langword="null"/> for <see cref="Localization.Resolve"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> or <paramref name="settings"/> is <see langword="null"/>.</exception>
    public WindowCore(
        UiTree tree,
        IPlatformSettings settings,
        IClipboard? clipboard,
        ILauncher? launcher,
        IReadOnlyList<LocaleData>? supportedLocales,
        Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>? resolveLocale
    )
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;

        // Made once: the core adds it to the settings' event in Connect and takes it out when the root is disposed.
        _onSettingsChanged = OnSettingsChanged;
        _supportedLocales = supportedLocales;
        _resolveLocale = resolveLocale;
        _launcher = launcher;
        Announcer = new WindowAnnouncer(this);
        _clipboard = clipboard;
        _ownsImages = AppCore.Current?.Tree != tree;
        Tree = tree;
        UiWindow = new UiWindow(tree);
        UiWindow.Core = this;
        RootNode = Tree.CreateNode(UiWindow, new LayoutStyle());
        UiWindow.WindowRoot = RootNode;
    }

    /// <summary>
    /// Occurs on the UI thread after the window closed and the root scope was disposed.
    /// </summary>
    public event EventHandler? Closed;

    /// <summary>
    /// Gets or sets the handle the app holds of the window (<see cref="AppCore.OpenWindow"/>); <see langword="null"/> while the window
    /// opens, and for a window that belongs to no app.
    /// </summary>
    public WindowHandle? Handle { get; set; }

    /// <summary>
    /// Gets what a window of the developer tools is made from; <see langword="null"/> for a window of the app.
    /// </summary>
    public ToolWindow? Tool { get; init; }

    /// <summary>
    /// Gets a value indicating whether the window is the developer tools' and none of the app's (design §12.6, "画面").
    /// </summary>
    public bool IsTool => DevToolsSupport.IsSupported && Tool is not null;

    /// <summary>
    /// Gets or sets what declared the window, for one that another window owns (<see cref="Elements.Window"/>); <see langword="null"/> for a
    /// top-level one.
    /// </summary>
    public OwnedWindow? Owned { get; set; }

    /// <summary>
    /// Gets the announcer the root provides under <see cref="XylemUI.Announcer.Current"/>, which the handle calls too.
    /// </summary>
    public IAnnouncer Announcer { get; }

    /// <summary>
    /// Gets a value indicating whether the OS window closed (<see cref="WindowClosed"/>), which it can also do while it opens.
    /// </summary>
    public bool IsClosed { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window closed or failed to open: it owns no window from then on.
    /// </summary>
    internal bool IsGone => IsClosed || _disposed;

    /// <summary>
    /// Gets a value indicating whether the window takes the pointer and the keyboard: not while a modal window that it owns or its file
    /// dialog is open.
    /// </summary>
    public bool TakesInput => _modals == 0;

    /// <summary>
    /// Gets a value indicating whether a request to close the window came while it opened (<see cref="CloseRequested"/>): the app asks
    /// its handle once it has one.
    /// </summary>
    public bool CloseWaits { get; private set; }

    /// <summary>
    /// Takes the host's notice that the user or the OS moved the window, changed its size, or changed its state.
    /// </summary>
    public void PlacementChanged() => Handle?.OnPlacementChanged();

    /// <summary>
    /// Gets the window, from <see cref="Connect"/> on.
    /// </summary>
    public IPlatformWindow Window => _window!;

    /// <summary>
    /// Gets the tree the window's nodes are in, which the app's windows share.
    /// </summary>
    public UiTree Tree { get; }

    /// <summary>
    /// Gets the window's part of the tree: its root, queues, focus, and popups.
    /// </summary>
    public UiWindow UiWindow { get; }

    /// <summary>
    /// Gets the node the root function's node is appended to, which takes the window's size.
    /// </summary>
    public NodeHandle RootNode { get; }

    /// <summary>
    /// Gets when the window last became active, counted over the UI thread's windows; 0 for a window that never was. The tray's menu
    /// sends its actions through the window that was active last (design §6.0.3, "トレイ", "メニュー").
    /// </summary>
    public int ActivatedAt { get; private set; }

    /// <summary>
    /// Gets the window's frames; made by <see cref="Connect"/>.
    /// </summary>
    public WindowFrames Frames { get; private set; } = null!;

    /// <summary>
    /// Gets the window's input; made by <see cref="Connect"/>.
    /// </summary>
    public WindowInput Input { get; private set; } = null!;

    /// <summary>
    /// Gets the root scope, which owns what the root function made; none before <see cref="Mount"/> and after
    /// <see cref="DisposeRoot"/>.
    /// </summary>
    public ScopeHandle RootScope => _rootScope;

    /// <summary>
    /// Gets the window's surface, which the core provides at the root under <see cref="WindowSurface.Current"/>: what the root
    /// wrapper set last of the color behind the tree and of the title bar. From <see cref="Connect"/> until the root is disposed, a
    /// value that differs from the last one is painted: the color as the frames' <see cref="WindowFrames.ClearColor"/>, and the
    /// title bar through <see cref="IPlatformWindow.SetDarkTitleBar"/> (design §13.2, "根の箱" and "題名の棒").
    /// </summary>
    public WindowSurface Surface { get; } = new();

    /// <summary>
    /// Gets the window's controls, which the core provides at the root under <see cref="WindowControls.Current"/> (design §6.0.2,
    /// "窓の操作と状態"): the window's title, who draws its title bar, whether it is active and maximized, and the operations that
    /// reach the window until the root is disposed. Made by <see cref="Connect"/> from the window's values then.
    /// </summary>
    public WindowControls Controls { get; private set; } = null!;

    /// <summary>
    /// Makes the window's frames and input from the window's target, scheduler, and pointer platform, and gives them the window's
    /// values now: whether it shows, whether it is active, and how its text is drawn; makes the window's controls with its title,
    /// its title bar, and whether it is active and maximized now; then gives the tree the window's input method
    /// and the OS's settings now, less motion and the text fields' settings, follows the settings' changes from here on, and paints
    /// what the window's surface is told from here on. The frames ask the window's scheduler for a frame whenever the tree queues
    /// work. The core owns the window from this call on, also when it throws once it has begun, past the null checks of its arguments;
    /// the atlas is the caller's, which disposes it after the core.
    /// </summary>
    /// <param name="window">The window tier.</param>
    /// <param name="atlas">The glyph atlas the target draws glyphs from.</param>
    /// <param name="background">The color behind the tree; a window that shows Mica (<see cref="IPlatformWindow.UsesMica"/>)
    /// clears with transparency instead.</param>
    /// <param name="time">The clock a frame reads its time from; the system's when not given.</param>
    /// <exception cref="ArgumentException">The window's text rendering is bilevel with ClearType coverage.</exception>
    /// <exception cref="InvalidOperationException">The core was connected before, also when that call threw once it had begun, past
    /// the null checks of its arguments; the core then takes nothing of this call, and keeps the window of the first.</exception>
    public void Connect(IPlatformWindow window, GlyphAtlas atlas, Color background, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(atlas);

        // A second call would follow the settings twice and leave the first window and its frames to nobody (PR #948's
        // review).
        if (_window is not null)
        {
            ThrowHelper.ThrowWindowCoreConnectedTwice();
        }

        _window = window;
        _fileDialogs = new FileDialogQueue(window.FileDialogs, () => _modals++, FileDialogClosed);
        IFrameScheduler scheduler = window.FrameScheduler;

        // A Mica window clears with transparency, so the OS's material shows behind the tree (design §6.0.2, "色").
        Color clear = window.UsesMica ? default : background;
        Frames = new WindowFrames(UiWindow, RootNode, window.Target, atlas, scheduler, clear, window.TextRendering, time);
        _target = window.Target;
        ExternalSurface.AddTarget(_target);
        Input = new WindowInput(UiWindow, Frames, window.Pointer);
        window.Target.UseNativeCursor(() => UiWindow.NativeCursorChanged?.Invoke());

        // Until the window closes, a change of the OS's fonts builds its lists again, and waits for its frame before the fonts the
        // change retired are closed (design §4.5, "退いたフォント").
        Tree.Text?.FontChanges.Attach(Frames);
        _scheduler = scheduler;

        // The values now: a window shown, minimized, or activated before there were frames and input told nobody, and its later
        // notices tell only a change (design §2.11, "Frames of hidden and minimized windows").
        Frames.SetVisible(window.IsShowing);
        Input.SetActive(window.IsActive);
        Controls = new WindowControls(window);
        UiWindow.SetTextInput(window.TextInput);

        // The settings now and their changes (design §6.0, "The order of creation", step 6). The languages and the 24-hour form
        // reach the locale, which Mount makes from the values at that time.
        UiWindow.Animations.ReduceMotion = _settings.ReducesMotion;
        Tree.SetTextEditing(_settings.TextEditing);
        Tree.KeyboardRepeat = _settings.KeyboardRepeat;
        Tree.MessageDuration = _settings.MessageDuration;
        Tree.SetAutoHideScrollBars(_settings.AutoHideScrollBars);
        Tree.SetPasswordRevealDisabled(_settings.PasswordRevealDisabled);
        _settings.Changed += _onSettingsChanged;

        // The root wrapper tells the surface its values from Mount on (design §13.2, "根の箱" and "題名の棒").
        Surface.Bind(Frames.SetClearColor, window.SetDarkTitleBar, Frames.SetPopupText, window.UsesMica);
    }

    /// <summary>
    /// Runs the root function once, in a new scope that becomes the root scope, with the window as the current one (<see cref="UiWindow.Current"/>) and, around it,
    /// the resolved locale, its tables, the OS's 24-hour form (design §4.11, "Distribution"), the OS's appearance, the window's
    /// <see cref="Surface"/>, and the window's <see cref="Controls"/> provided, and inside them the root wrapper when there is one (design §13.2, "根で置くもの");
    /// appends the node it returned to the root node; then runs the first frame at the window's size. A window that another one owns
    /// (<see cref="Owned"/>) has the scope it was declared in above its root scope, and takes from there what is the app's or the
    /// opener's: the locale, its tables, the 24-hour form, the appearance, the reduced motion, and the launcher. Mount is called after
    /// <see cref="Connect"/>. The locale is resolved against the OS's languages of the settings at this time, and the 24-hour
    /// form is the settings' at this time.
    /// </summary>
    /// <remarks>
    /// The wrapper and the root function run in one batch (design §2.2.1): an effect that reads a signal they write runs again after
    /// the root function returned and before the first frame, or, when a batch or a flush is already running, when that one ends.
    /// The frame the root function's nodes asked for is the first one, which the size runs at once: without the cancel, an empty
    /// frame ran after it (found by the headless app's check at its end, row P02a). A frame that one asks for stays. A root function
    /// that throws, or that returns no node of the window with no parent, goes to <see cref="ErrorReporting"/>, and the error
    /// node is the window's content (design §2.2.2, "未処理の例外の行き先").
    /// </remarks>
    /// <param name="root">The root function.</param>
    /// <param name="wrapper">
    /// The root wrapper, which is given a function that runs the root function, calls it exactly once, and returns the window's
    /// node; <see langword="null"/> to run the root function alone. The desktop host passes <see cref="WindowRoot.ReadWrapper"/>,
    /// and the headless app its options' wrapper.
    /// </param>
    /// <param name="appearance">The OS's appearance now.</param>
    /// <param name="scopeName">The owner the root scope is tracked under (<see cref="ScopeTracker"/>).</param>
    /// <param name="size">The window's client size, in logical pixels.</param>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    /// <exception cref="ArgumentException">Only one of <see cref="SystemAppearance.HighContrast"/> and
    /// <see cref="SystemAppearance.Contrast"/> of <paramref name="appearance"/> says high contrast is on.</exception>
    /// <exception cref="InvalidOperationException">The wrapper returned no node of the window, or one that has a parent; or
    /// the wrapper called the root function a second time (the second call throws, and the root function
    /// does not run again), or returned without calling it (design §13.2, "根で置くもの"); or the core was not connected, or was
    /// mounted before, also when that call threw once it had begun, past the check of its appearance.</exception>
    public void Mount(
        Func<Element> root,
        Func<Func<Element>, Element>? wrapper,
        SystemAppearance appearance,
        string scopeName,
        Size size,
        float scale
    )
    {
        // A second call would make a second root scope and leave the first to nobody; a call before Connect has no frames to run.
        if (_scheduler is null)
        {
            ThrowHelper.ThrowWindowCoreNotConnected();
        }

        if (_body is not null)
        {
            ThrowHelper.ThrowWindowCoreMountedTwice();
        }

        appearance = WindowAppearance.Check(appearance, nameof(appearance));
        _wrapper = wrapper;

        // For an owned window too, which provides no appearance of its own: its frames draw its text.
        Frames.HighContrast = appearance.HighContrast;
        _scopeName = scopeName;
        _body = Owned is null ? ProvideForApp(Guard(root), appearance) : BodyOf(root);

        // Under the app's root wherever the window was opened from: under a button's handler, the window would go when the part that
        // has the button is made again (design §6.0.1, "Scope の持ち主とアプリの根"). An owned window belongs to the scope it was declared
        // in, and goes with it. A rebuild makes the root under the same scope, and an owned window's under the one that declares it then.
        // The developer tools' window is under no scope of the app: what the app provides does not reach it.
        _rootParent = IsTool ? default : Owned?.Scope ?? AppCore.Current?.RootScope.Value ?? default;
        UiWindow.Actions.IsTool = IsTool;

        // The root's scope is keyed by the window's serial number (design §2.13, the table of scope keys), and the window is
        // rebuilt on a hot reload under the same number. An owned window's scope is keyed as the scopes around its element are, and
        // the window is rebuilt with its owner (OwnedWindow.TakeOver). The developer tools' window stays as it is.
        if (KeptSignals.IsActive && Owned is null && !IsTool)
        {
            _serial = HotReloadKeys.TakeWindowSerial();
            HotReload.Opened(this);
        }

        // One batch around the scope: each signal the root writes would otherwise run every effect made before it, which grows
        // with the square of the parts (Issue #1614). A root that throws has its scope disposed before the batch ends, so none of
        // its effects runs again.
        UiWindow? previous = UiWindow.Current;
        UiWindow.Current = UiWindow;
        try
        {
            ReactiveRuntime.Batch(() =>
            {
                _rootScope = MakeRoot(_body, _rootParent, out NodeHandle content);
                Tree.AppendChild(RootNode, content);

                // From the app's root, then the wrapper's nodes, then the window's root (design §7.2, "配る経路", Issue #1953).
                UiWindow.KeyRoot = _appRoot;
            });
        }
        finally
        {
            UiWindow.Current = previous;
        }

        if (IsClosed)
        {
            // The window closed inside the root function, before there was a root scope to dispose: a root function that runs a loop of
            // its own, as a message box does, can handle the window's close.
            DisposeRoot();
            return;
        }

        _scheduler!.CancelFrame();
        if (WindowFrames.IsRunning || SynchronousRenderGuard.IsActive)
        {
            // Another window's frame runs: the frames share the work arrays of the text and of the atlas, so this window's first one
            // comes after it, from the loop (design §6.0.1, "フレームの中の OpenWindow").
            _firstFrameWaits = true;
            Frames.SetSize(size, scale);
            Frames.RequestFrame();
            return;
        }

        Frames.Resize(size, scale);
    }

    /// <summary>
    /// Runs what the host does once the first frame is drawn, as showing the window: now, or after that frame when
    /// <see cref="Mount"/> left it to the loop. A window that another one owns is opened by an effect, and is shown after the reactive
    /// flow: the OS tells the owner inside the call that it is not active any more. It does nothing when the window closed meanwhile.
    /// </summary>
    /// <param name="action">What the host does.</param>
    public void AfterFirstFrame(Action action)
    {
        if (_firstFrameWaits && !IsClosed)
        {
            Frames.AfterFrame = () => Show(action);
        }
        else
        {
            Show(action);
        }
    }

    /// <summary>
    /// Opens a window that this one owns: now, or once this one has its handle and shows, so that the owned window does not come before
    /// its owner. It does nothing when this window closes before that.
    /// </summary>
    /// <param name="open">What opens the owned window.</param>
    public void WhenOwns(Action open)
    {
        if (_shown && Handle is not null)
        {
            // A window that a hot reload's new tree has first opens once the rebuild has ended: one that fails opens none, and a root
            // made in a rebuild that throws would fail it (design §2.13, "作り直しで例外が出た時").
            if (KeptSignals.IsActive && HotReloadKeys.IsRebuilding)
            {
                HotReload.AfterRebuild(open);
                return;
            }

            open();
        }
        else if (!IsClosed)
        {
            (_waiting ??= []).Add(open);
        }
    }

    /// <summary>
    /// Runs a callback once it is known whether the window opens: now, or when it has its handle, before it shows
    /// (<see cref="Handled"/>), or fails to open (<see cref="Dispose"/>).
    /// </summary>
    /// <param name="callback">The callback, given whether the window is open.</param>
    public void WhenHandled(Action<bool> callback)
    {
        if (Handle is null && !IsGone)
        {
            (_unhandled ??= []).Add(callback);
        }
        else
        {
            callback(!IsGone);
        }
    }

    /// <summary>
    /// Runs what waited for the window's handle, in order.
    /// </summary>
    public void Handled()
    {
        if (_unhandled is { } callbacks)
        {
            _unhandled = null;
            foreach (Action<bool> callback in callbacks)
            {
                callback(!IsGone);
            }
        }
    }

    /// <summary>
    /// Opens the owned windows that waited, when the window has its handle and shows.
    /// </summary>
    public void OpenWaiting()
    {
        if (!_shown || Handle is null || _waiting is not { } waiting)
        {
            return;
        }

        _waiting = null;
        foreach (Action open in waiting)
        {
            open();
        }
    }

    /// <summary>
    /// Counts a modal window that this one owns: the window takes no input while there is one, or a file dialog (design §6.0.3,
    /// "持ち主を使えなくすること"). It is not called in the reactive flow.
    /// </summary>
    public void AddModal()
    {
        _modals++;
        if (!IsClosed)
        {
            Window.SetEnabled(false);
        }
    }

    /// <summary>
    /// Takes one of <see cref="AddModal"/> away; the window takes input again after the last one.
    /// </summary>
    public void RemoveModal()
    {
        if (--_modals == 0 && !IsClosed)
        {
            Window.SetEnabled(true);
        }
    }

    /// <summary>
    /// Gives the tree the window's new size and runs a frame at once: the synchronous resize path (design §2.11.1). The host calls
    /// it from the OS's size notice after it resized its renderer, with the physical size divided by the scale.
    /// </summary>
    /// <param name="size">The client size, in logical pixels.</param>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    public void Resize(Size size, float scale) => Frames.Resize(size, scale);

    /// <summary>
    /// Tells the frames that the window's text is drawn otherwise (design §5.0.3): the host gave its renderer the value first, and
    /// the next frame draws the whole tree again with it.
    /// </summary>
    /// <param name="value">How the text of the window's monitor is drawn now.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is bilevel with ClearType coverage.</exception>
    public void TextRenderingChanged(TextRenderingParameters value) => Frames.TextRendering = value;

    /// <summary>
    /// Returns the window control area at a point of the client area (design §6.0.2, "当たり判定"): the answer to the OS's hit test
    /// of a window drawn without the OS's title bar. It tests the last display lists as the pointer does, and changes nothing.
    /// </summary>
    /// <param name="x">The point's column, in physical pixels of the client area, as the window's input takes it.</param>
    /// <param name="y">The point's row, in physical pixels of the client area.</param>
    /// <returns>The area, or <see langword="null"/> for the client area.</returns>
    public WindowControlArea? HitTestWindowControl(int x, int y) => Input.HitTestWindowControl(x, y);

    /// <summary>
    /// Tells the core that the window became active or inactive: the input takes it (design §7, "Keys and the focus"), and
    /// <see cref="WindowControls.IsActive"/> changes when it differs.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    public void SetActive(bool active)
    {
        if (active)
        {
            ActivatedAt = ++_activations;
        }

        // The window's value is written even when the input's part throws (a FocusOut handler can): IsActive follows the OS, as
        // the other state of the window does.
        try
        {
            Input.SetActive(active);
        }
        finally
        {
            Controls.SetActive(active);
        }
    }

    /// <summary>
    /// Tells the core that the window was maximized or restored: <see cref="WindowControls.IsMaximized"/> changes when it differs.
    /// The host calls it before the synchronous resize path of the same size change, so that the frame draws with the new value
    /// (design §6.0.2, "状態の値").
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    public void SetMaximized(bool maximized) => Controls.SetMaximized(maximized);

    /// <summary>
    /// Gives the window its size limits, and tells <see cref="WindowControls.CanMaximize"/> first, so that the frame of a new size
    /// draws with the new value. Equal limits do nothing.
    /// </summary>
    /// <param name="limits">The limits.</param>
    public void SetSizeLimits(WindowSizeLimits limits)
    {
        if (limits != Window.SizeLimits)
        {
            Controls.SetCanMaximize(!limits.IsFixed);
            Window.SetSizeLimits(limits);
        }
    }

    /// <summary>
    /// Takes another appearance of the OS (design §13.2, "置き方"): the readers of <see cref="SystemAppearance.Current"/> run again
    /// when the value changed, and only then. Before <see cref="Mount"/> it does nothing: <see cref="Mount"/> takes the appearance of
    /// that time.
    /// </summary>
    /// <param name="value">The OS's appearance now.</param>
    /// <exception cref="ArgumentException">Only one of <see cref="SystemAppearance.HighContrast"/> and
    /// <see cref="SystemAppearance.Contrast"/> says high contrast is on.</exception>
    public void SetSystemAppearance(SystemAppearance value)
    {
        // Checked before Mount too, where nothing else reads it: `_appearance?.Update(...)` would not evaluate its argument.
        SystemAppearance checkedValue = WindowAppearance.Check(value, nameof(value));
        _appearance?.Update(checkedValue);
        if (_body is not null)
        {
            Frames.HighContrast = checkedValue.HighContrast;
        }
    }

    /// <summary>
    /// Tells the core that the OS window closed: the frame asked for is cancelled, the root is disposed (<see cref="DisposeRoot"/>),
    /// and <see cref="Closed"/> is raised. The window stays until <see cref="Dispose"/>. A second call does nothing.
    /// </summary>
    public void WindowClosed()
    {
        if (IsClosed)
        {
            return;
        }

        IsClosed = true;

        // A cleanup that throws does not keep the window counted as open.
        try
        {
            Close();
        }
        finally
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Takes the user's request to close the window from the host (<c>WM_CLOSE</c>), which does nothing else with it when the window
    /// belongs to an app: the app asks its handle and closes it (design §6.0.1, "OS の閉じる要求"). A request that comes while the
    /// window opens waits until the app has the handle.
    /// </summary>
    /// <returns><see langword="false"/> when the window belongs to no app, as in a benchmark: the host destroys it.</returns>
    public bool CloseRequested()
    {
        if (IsTool)
        {
            AppCore.Current?.CloseToolWindow(this);
            return true;
        }

        if (Handle is not { } handle)
        {
            CloseWaits = AppCore.Current is { IsOpening: true };
            return CloseWaits;
        }

        handle.CloseByUser();
        return true;
    }

    /// <summary>
    /// Stops the tree from asking for frames, from following the OS's settings, from painting what the window's surface is told,
    /// and the window's controls from reaching the window, and disposes the root scope. It may be called more than once, and before
    /// <see cref="Connect"/>. It does not cancel a frame already asked for, so that the headless app can run the frames left after
    /// it (<c>AssertNoLeakedScopes</c>); <see cref="WindowClosed"/> and <see cref="Dispose"/> cancel it.
    /// </summary>
    public void DisposeRoot()
    {
        UiWindow.FrameNeeded = null;
        Input?.LeaveDrag();
        Input?.StopTimers();
        Frames?.StopTimers();

        // A window that closed is not waited for: its lists are never drawn again (design §4.5, "退いたフォント").
        if (Frames is not null)
        {
            Tree.Text?.FontChanges.Detach(Frames);
        }

        // The settings are the app's and outlive the window: a change after it closed reaches no tree of it.
        _settings.Changed -= _onSettingsChanged;

        // An app may keep the surface and the controls past its window: what they are told then reaches no window that closed.
        Surface.Bind(null, null, null, Surface.UsesMica);
        Controls?.Unbind();
        if (!_rootScope.IsNone && Scope.IsAlive(_rootScope))
        {
            Scope.Dispose(_rootScope);
        }

        _rootScope = default;

        // No frame comes to end this one: a movable content that outlived the scope that made it goes with the window that showed it.
        Tree.SettleContents(UiWindow);

        // No frame runs in it from here on: an animated image that another window shows too goes on there. The images the cache keeps
        // for a later element are the app's and stay; with no app they go with the window (design §5.0.4, "Cache").
        UiWindow.SetVisible(false);
        UiWindow.CachedImages.WindowClosed(UiWindow);
        if (_ownsImages)
        {
            UiWindow.CachedImages.ReleaseAll();
        }
    }

    /// <summary>
    /// Cancels the frame asked for, disposes the root, disposes the window, and frees the nodes the app's tree holds for it
    /// (<see cref="UiWindow.Release"/>, design §2.7, "窓を閉じる時"); it raises no <see cref="Closed"/>. A second call does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Close();
        if (_target is { } target)
        {
            ExternalSurface.RemoveTarget(target);
        }

        try
        {
            _window?.Dispose();
        }
        finally
        {
            UiWindow.Release();

            // What waits for a window that failed to open waits no more.
            Handled();
        }
    }

    private void Show(Action action)
    {
        if (IsClosed)
        {
            return;
        }

        if (Owned is not { } owned)
        {
            action();
        }
        else if (AppCore.IsInFlow)
        {
            AppCore.Current!.Post(() => ShowLater(action));
            return;
        }
        else
        {
            owned.Show(action);
        }

        _shown = true;
        OpenWaiting();
    }

    // Shows an owned window after the flow that opened it. One that cannot show closes, as nothing of it is on the screen; its signal
    // stays true, as when it cannot open.
    private void ShowLater(Action action)
    {
        try
        {
            Show(action);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
            if (Handle is { IsOpen: true } handle)
            {
                handle.App.CloseOwnedWindow(handle);
            }
        }
    }

    // The values at the root of a top-level window (design §2.13, §4.11, §13.2).
    private Func<Element> ProvideForApp(Func<Element> wrapped, SystemAppearance appearance)
    {
        var windowAppearance = new WindowAppearance(appearance);
        var locale = new WindowLocale(_supportedLocales, _resolveLocale, _settings.UiLanguages, _settings.Use24HourFormat);
        _locale = locale;
        _appearance = windowAppearance;
        Signal<bool> motion = Signal.Create(_settings.ReducesMotion);
        _motion = motion;
        ILauncher? launcher = _launcher;
        Func<Element> launched = launcher is null ? wrapped : () => Launcher.Current.Provide(launcher, wrapped);
        IClipboard? clipboard = _clipboard;
        Func<Element> body = clipboard is null ? launched : () => Clipboard.Current.Provide(clipboard, launched);
        return () =>
            locale.Provide(UiWindow, () => windowAppearance.Provide(() => ProvideWindow(() => SystemMotion.IsReduced.Provide(motion, body))));
    }

    // Only the window's own values (design §6.0.1, MW1-a): the rest comes from the scope it was declared in, the locale of a subtree
    // among them, as a popup's content has it.
    private Element ProvideForOwned(Func<Element> wrapped)
    {
        UiWindow.LocaleScope = Scope.Current;
        return ProvideWindow(wrapped);
    }

    // The values of the window alone. Its dialogs and its announcer are among them: a part that reads the keys opens the dialogs over
    // this window, not over the one that owns it (design §6.0.3, "持ち主"), and announces in this one (design §4.4.1, "呼び方").
    private Element ProvideWindow(Func<Element> body)
    {
        FileDialogQueue? fileDialogs = _fileDialogs;
        Func<Element> inner = fileDialogs is null ? body : () => FileDialogs.Current.Provide(fileDialogs, body);
        Func<Element> announced = () => XylemUI.Announcer.Current.Provide(Announcer, inner);
        return WindowSurface.Current.Provide(Surface, () => WindowControls.Current.Provide(Controls, announced));
    }

    /// <summary>
    /// Gets a value indicating whether a hot reload makes the root again: a window with no root, or closed, is not rebuilt.
    /// </summary>
    internal bool CanRebuild => !_disposed && _body is not null && !_rootScope.IsNone && Scope.IsAlive(_rootScope);

    /// <summary>
    /// Gets the name of the window's root scope, which the report of a rebuild that failed names.
    /// </summary>
    internal string ScopeName => _scopeName;

    /// <summary>
    /// Makes the new root of a hot reload (design §2.13, "作り直しの手順"): the root function and its wrapper run in a new root scope
    /// under the window's serial number, in a batch of its own with the window as the current one. The old root stays in the
    /// tree until <see cref="SwapRebuiltRoot"/>. The caller runs it outside every computation, between
    /// <see cref="HotReloadKeys.BeginRebuild"/> and the rebuild's end.
    /// </summary>
    /// <remarks>
    /// An exception of the root function, as of the wrapper, comes out of this call: the rebuild fails, and the old roots of all the
    /// windows stay (design §2.13, "作り直しで例外が出た時"). What the throwing root made was disposed with its scope.
    /// </remarks>
    /// <param name="owned">What declares the window in its owner's new tree (<see cref="OwnedWindow"/>), whose root function it runs;
    /// <see langword="null"/> for a top-level window.</param>
    /// <param name="content">The new root's node, which has no parent.</param>
    /// <returns>The new root scope.</returns>
    internal ScopeHandle MakeRebuiltRoot(OwnedWindow? owned, out NodeHandle content)
    {
        ScopeHandle scope = default;
        NodeHandle made = default;
        Func<Element> body = owned is null ? _body! : BodyOf(owned.Render);
        ScopeRef parent = owned?.Scope ?? _rootParent;
        UiWindow? previous = UiWindow.Current;
        UiWindow.Current = UiWindow;
        try
        {
            ReactiveRuntime.Batch(() => scope = MakeRoot(body, parent, out made));
        }
        finally
        {
            UiWindow.Current = previous;
        }

        content = made;
        return scope;
    }

    /// <summary>
    /// Puts a new root from <see cref="MakeRebuiltRoot"/> in the old one's place and disposes the old root scope, in one batch with the
    /// window as the current one.
    /// </summary>
    /// <remarks>
    /// The new root was made before the old one is disposed, so that the old one's cleanup runs after the signals the new one took
    /// from it are in the live table; the old effects are stopped before the batch ends.
    /// </remarks>
    /// <param name="scope">The new root scope.</param>
    /// <param name="content">The new root's node.</param>
    /// <param name="owned">What <see cref="MakeRebuiltRoot"/> took.</param>
    internal void SwapRebuiltRoot(ScopeHandle scope, NodeHandle content, OwnedWindow? owned)
    {
        NodeHandle old = Tree.Nodes.GetRef(RootNode).FirstChild;
        ScopeHandle oldScope = _rootScope;
        UiWindow? previous = UiWindow.Current;
        UiWindow.Current = UiWindow;
        try
        {
            ReactiveRuntime.Batch(() =>
            {
                if (owned is not null)
                {
                    // The next rebuild is told by the element of the tree then.
                    _body = BodyOf(owned.Render);
                    _rootParent = owned.Scope;
                    Owned = owned;
                }

                _rootScope = scope;
                UiWindow.Focus.Lose(old);
                Tree.ReplaceChild(old, content);
                UiWindow.KeyRoot = _appRoot;
                Scope.Dispose(oldScope);
            });
        }
        finally
        {
            UiWindow.Current = previous;
        }
    }

    /// <summary>
    /// Disposes a new root from <see cref="MakeRebuiltRoot"/> that a failed rebuild does not use, after
    /// <see cref="HotReloadKeys.AbortRebuild"/>, or that belongs to a window that closed meanwhile; the old root stays.
    /// </summary>
    /// <param name="scope">The new root scope.</param>
    internal void DropRebuiltRoot(ScopeHandle scope)
    {
        UiWindow? previous = UiWindow.Current;
        UiWindow.Current = UiWindow;
        try
        {
            ReactiveRuntime.Batch(() =>
            {
                if (Scope.IsAlive(scope))
                {
                    Scope.Dispose(scope);
                }
            });
        }
        finally
        {
            UiWindow.Current = previous;
        }
    }

    /// <summary>
    /// Runs the frame that lays out a rebuilt root, so that a virtualized list makes its rows, and takes their signals, before
    /// the rebuild ends. A hidden window runs none, and its lists make their rows with new signals when it shows.
    /// </summary>
    internal void LayOutRebuiltRoot() => Frames.RunFrame();

    /// <summary>
    /// Reads, before a rebuild, what the rebuilt root takes back at the same places (design §2.13, "フォーカス、キャレット、スクロール"):
    /// the focus, the scroll positions, and the nodes' own state. A press that goes on is cancelled first: its node goes with the old
    /// root.
    /// </summary>
    /// <returns>The values with their places; none for a window with no root.</returns>
    internal HotReloadPlaces.Saved SavePlaces()
    {
        NodeHandle content = Tree.Nodes.GetRef(RootNode).FirstChild;
        if (_disposed || content.IsNone)
        {
            return new HotReloadPlaces.Saved();
        }

        Input.CancelPresses();
        return HotReloadPlaces.Save(Tree, content);
    }

    /// <summary>
    /// Puts back, after a rebuild's layout, what <see cref="SavePlaces"/> read, runs the frame that shows it, and tests the pointers
    /// again where they last were, so that the hovered state comes back without a move.
    /// </summary>
    /// <param name="saved">What <see cref="SavePlaces"/> read.</param>
    internal void RestorePlaces(HotReloadPlaces.Saved saved)
    {
        UiWindow? previous = UiWindow.Current;
        UiWindow.Current = UiWindow;
        try
        {
            // The scroll first, and a frame that makes the rows of a virtualized list there; then the focus and the caret, which may
            // be in such a row.
            ReactiveRuntime.Batch(() => HotReloadPlaces.RestoreScrolls(Tree, Tree.Nodes.GetRef(RootNode).FirstChild, saved));
            Frames.RunFrame();
            ReactiveRuntime.Batch(() => HotReloadPlaces.RestoreFocusAndStates(Tree, Tree.Nodes.GetRef(RootNode).FirstChild, saved));

            // The frame in which the focus and the caret bring their nodes into view; then the positions as they were.
            Frames.RunFrame();
            ReactiveRuntime.Batch(() => HotReloadPlaces.RestoreScrolls(Tree, Tree.Nodes.GetRef(RootNode).FirstChild, saved));
        }
        finally
        {
            UiWindow.Current = previous;
        }

        Frames.RunFrame();
        Input.Rehit();
    }

    // Makes the root scope: the root function inside the wrapper and the values provided at the root (Mount); returns the node the
    // root returned. A rebuild after a hot reload makes the same, so the rebuilt parts open their dialogs over the same window. The
    // caller makes the window the current one, around the batch it runs in, so that the effects the batch runs at its end see it too.
    private ScopeHandle MakeRoot(Func<Element> body, ScopeRef parent, out NodeHandle content)
    {
        NodeHandle made = default;
        if (KeptSignals.IsActive && Owned is null && !IsTool)
        {
            HotReloadKeys.NextIsWindow(_serial);
        }

        ScopeHandle scope = Scope.CreateUnder(
            parent,
            () =>
            {
                Element element = body();
                if (!element.IsIn(UiWindow))
                {
                    throw new InvalidOperationException("The wrapper must return a node of the window.");
                }

                if (!Tree.Nodes.GetRef(element.Node).Parent.IsNone)
                {
                    throw new InvalidOperationException("The wrapper must return a node with no parent.");
                }

                made = element.Node;
            },
            _scopeName
        );
        content = made;
        return scope;
    }

    // What the root scope of a window that another one owns runs.
    private Func<Element> BodyOf(Func<Element> root)
    {
        Func<Element> wrapped = Guard(root);
        return () => ProvideForOwned(wrapped);
    }

    // The root function inside its guard and the window's wrapper.
    private Func<Element> Guard(Func<Element> root)
    {
        Func<Element> guarded = () => BuildRoot(root, _scopeName);
        return _wrapper is { } wrapper ? () => Wrap(wrapper, guarded) : guarded;
    }

    // Runs the root function. One that throws, or that returns no node of the window with no parent, is reported, and the error
    // node is the root content (design §2.2.2, question 5). In a hot reload's rebuild the exception goes on, and the rebuild keeps the
    // old roots instead (design §2.13, "作り直しで例外が出た時").
    private Element BuildRoot(Func<Element> root, string scopeName)
    {
        // Read before the try: a call in the filter is not inlined, so a NativeAOT publish would keep the switch's getter.
        bool rebuilding = KeptSignals.IsActive && HotReloadKeys.IsRebuilding;
        try
        {
            // In a scope of its own, as a part of Show and a row of For: what a root function that throws has made goes with it, so its
            // effects do not run when the batch ends.
            Element content = default;
            _ = Scope.Create(
                () =>
                {
                    content = root();
                    ErrorNode.Verify(Tree, content, "The root function must return a node of the window with no parent.");
                },
                scopeName
            );
            _appRoot = content.Node;
            return content;
        }
        catch (Exception exception) when (exception is not InvariantViolationException && !rebuilding)
        {
            Element error = ErrorNode.Create(Tree, exception, scopeName);
            _appRoot = error.Node;
            return error;
        }
    }

    // Runs the wrapper with a function that runs the root function at most once (Issue #907): a second call throws before the root
    // function makes its nodes again, which would stay in the tree with no parent, and a wrapper that never called it is refused.
    private static Element Wrap(Func<Func<Element>, Element> wrapper, Func<Element> root)
    {
        bool called = false;
        Element content = wrapper(() =>
        {
            if (called)
            {
                ThrowHelper.ThrowRootCalledTwice();
            }

            called = true;
            return root();
        });

        if (!called)
        {
            ThrowHelper.ThrowRootNotCalled();
        }

        return content;
    }

    // The OS disabled the window while its dialog was open, and enabled it again as the dialog closed, also when a modal window that this
    // one owns is still open; and a modal window that closed before the dialog left the window disabled (design §6.0.3,
    // "持ち主を使えなくすること").
    private void FileDialogClosed()
    {
        bool enabled = --_modals == 0;
        if (!IsClosed)
        {
            Window.SetEnabled(enabled);
        }
    }

    // No frame of the window's scheduler runs for a root that is gone. The frame is cancelled before the root scope is disposed;
    // DisposeRoot's first step, which stops the tree from asking for frames, only clears a delegate, so it may come after.
    private void Close()
    {
        _scheduler?.CancelFrame();

        // A dialog open over the window closes with it, and the ones waiting do not open (design §6.0.3, "持ち主の窓が閉じる時").
        _fileDialogs?.WindowClosed();
        if (KeptSignals.IsActive)
        {
            HotReload.Closed(this);
        }

        if (_window is not null)
        {
            // The OS's window may stay a moment longer (AppCore.CloseNow): it gives the tree nothing more, and a frame of the window
            // that runs now presents nothing, so the window keeps its last picture.
            _window.Detach();
            Frames?.Close();
        }

        DisposeRoot();
    }

    // A reading of the OS's settings changed the values it marks (design §6.0, "OS settings"): each goes where the tree reads it, and
    // the values it does not mark stay. Before Mount there is no locale or appearance yet: Mount takes the languages and the 24-hour
    // form then, and the appearance its caller gives.
    // Every marked value is given, also after one throws (an effect the locale runs, say); the exceptions are thrown together at
    // the end, as SynchronousRenderGuard runs its deferred callbacks.
    private void OnSettingsChanged(PlatformSettingsChanges changes)
    {
        List<Exception>? errors = null;
        if ((changes & PlatformSettingsChanges.ReducesMotion) != 0)
        {
            try
            {
                UiWindow.Animations.ReduceMotion = _settings.ReducesMotion;
                _motion?.Set(_settings.ReducesMotion);
            }
            catch (Exception motionError)
            {
                (errors ??= []).Add(motionError);
            }
        }

        if ((changes & PlatformSettingsChanges.TextEditing) != 0)
        {
            try
            {
                Tree.SetTextEditing(_settings.TextEditing);
            }
            catch (Exception textEditingError)
            {
                (errors ??= []).Add(textEditingError);
            }
        }

        if ((changes & PlatformSettingsChanges.UiLanguages) != 0)
        {
            try
            {
                _locale?.Update(_settings.UiLanguages);
            }
            catch (Exception languagesError)
            {
                (errors ??= []).Add(languagesError);
            }
        }

        if ((changes & PlatformSettingsChanges.Use24HourFormat) != 0)
        {
            try
            {
                _locale?.SetUse24HourFormat(_settings.Use24HourFormat);
            }
            catch (Exception formError)
            {
                (errors ??= []).Add(formError);
            }
        }

        if ((changes & PlatformSettingsChanges.Appearance) != 0)
        {
            try
            {
                SetSystemAppearance(_settings.Appearance);
            }
            catch (Exception appearanceError)
            {
                (errors ??= []).Add(appearanceError);
            }
        }

        if ((changes & PlatformSettingsChanges.KeyboardRepeat) != 0)
        {
            try
            {
                Tree.KeyboardRepeat = _settings.KeyboardRepeat;
            }
            catch (Exception repeatError)
            {
                (errors ??= []).Add(repeatError);
            }
        }

        if ((changes & PlatformSettingsChanges.MessageDuration) != 0)
        {
            try
            {
                Tree.MessageDuration = _settings.MessageDuration;
            }
            catch (Exception durationError)
            {
                (errors ??= []).Add(durationError);
            }
        }

        if ((changes & PlatformSettingsChanges.AutoHideScrollBars) != 0)
        {
            try
            {
                Tree.SetAutoHideScrollBars(_settings.AutoHideScrollBars);
            }
            catch (Exception scrollBarsError)
            {
                (errors ??= []).Add(scrollBarsError);
            }
        }

        if ((changes & PlatformSettingsChanges.PasswordRevealDisabled) != 0)
        {
            try
            {
                Tree.SetPasswordRevealDisabled(_settings.PasswordRevealDisabled);
            }
            catch (Exception revealError)
            {
                (errors ??= []).Add(revealError);
            }
        }

        if (errors is not null)
        {
            ThrowSettingsErrors(errors);
        }
    }

    private static void ThrowSettingsErrors(List<Exception> errors)
    {
        if (errors.Count == 1)
        {
            ExceptionDispatchInfo.Throw(errors[0]);
        }

        throw new AggregateException("Giving the tree the changed OS settings threw.", errors);
    }
}
