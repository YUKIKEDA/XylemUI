using System.Globalization;
using System.Numerics;
using System.Text;
using XylemUI.Text;

namespace XylemUI.Testing;

/// <summary>
/// Runs an app's root function in a window that is not there (design §12): no OS window, no swap chain, and no GPU. The frames lay
/// the tree out and build its display list on a virtual clock, input goes into the same entry points the OS's input does, and the
/// tests find nodes by test ID or text.
/// </summary>
/// <remarks>
/// Every member runs on the UI thread of <see cref="HeadlessSession"/>: in a test's body that
/// <see cref="HeadlessSession.Run(Func{Task})"/> or <c>[UiFact]</c> runs. Text is measured with the test font
/// (<see cref="TestFontProvider"/>).
/// </remarks>
public sealed class HeadlessApp : IAsyncDisposable
{
    // What the apps give for the keys' characters, made once so that each app sets the same function.
    private static readonly Func<Key, Rune> UsKeys = static key => HeadlessKeyCharacters.Of(key);

    private readonly HeadlessOptions _options;
    private readonly TestFontProvider _fonts = new();
    private readonly TextContext _text;

    // The atlas's one rasterizer, which the atlas leaves to the app that made it (GlyphAtlas.Dispose).
    private readonly IGlyphRasterizer _rasterizer;
    private readonly GlyphAtlas _atlas;
    private readonly HeadlessScheduler _scheduler = new();
    private readonly HeadlessPlatform _platform = new();
    private readonly HeadlessTarget _target;
    private readonly HeadlessRenderer? _renderer;
    private readonly UiDispatcher _dispatcher;
    private readonly HeadlessSettings _settings;
    private readonly WindowCore _core;
    private readonly AppCore _app;
    private readonly HeadlessWindow _window;
    private readonly bool _trackerWasEnabled;

    // The source of the keys' characters the app replaced (design §7, "名前の無いキー"); Free puts it back.
    private readonly Func<Key, Rune>? _keysBefore;
    private readonly HashSet<int> _scopesBefore = [];

    private bool _disposed;

    private HeadlessApp(Func<Element> root, HeadlessOptions options)
    {
        _options = options;
        _dispatcher = HeadlessSession.Dispatcher;
        _text = new TextContext(_fonts);
        _settings = new HeadlessSettings(options);
        _renderer = options.Renderer?.Invoke();
        bool connected = false;

        // A renderer that fails to size, or a part made after it that throws, does not leave its device behind (PR #469's review).
        try
        {
            _renderer?.Connect(Time, () => _core!.Frames.TargetLost(), () => _core!.Frames.TargetRecreated());
            _renderer?.Resize((int)MathF.Ceiling(options.Width * options.Scale), (int)MathF.Ceiling(options.Height * options.Scale));
            _target = new HeadlessTarget(_renderer?.Target);
            _rasterizer = _renderer?.CreateRasterizer() ?? new HeadlessGlyphs();
            _atlas = new GlyphAtlas(_rasterizer);
            _core = new WindowCore(_text, _settings, Clipboard, Launcher, options.SupportedLocales, options.ResolveLocale);
            Tree.AnimatesImages = options.ImageAnimation;
            Tree.WatchesMidnight = options.TodayTimer;
            Tree.Keymap = options.Keymap ?? new Keymap();
            Ime = new HeadlessIme(this);

            // The headless parts as the window tier (design §6.0, "Headless"): from it the core gives the tree the input method, and
            // takes that the window shows and is active from the start. The core gives the tree the options' settings in Connect.
            _window = new HeadlessWindow(_target, _scheduler, _platform, Ime, options);

            // The core owns the window and the atlas from Connect on, also when Connect throws (design §6.0).
            connected = true;
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF), Time);
            _window.MaximizedChanged = _core.SetMaximized;
            _window.Attach();
            Pointer = new HeadlessPointer(this);
            Keyboard = new HeadlessKeyboard(this);
        }
        catch
        {
            // From Connect on, the core disposes the atlas; before, the atlas is still the app's.
            if (connected)
            {
                _core!.Dispose();
            }
            else
            {
                _atlas?.Dispose();
            }

            // After the atlas that draws with it, before the renderer that made it.
            (_rasterizer as IDisposable)?.Dispose();
            _renderer?.Dispose();
            _text.Dispose();
            _fonts.Dispose();
            throw;
        }

        // The app's root scope, which the window's belongs to (design §6.0.1, "Scope の持ち主とアプリの根"); it goes with the app, so
        // it is no leak of the window either.
        _app = new AppCore("HeadlessApp");

        // Scopes made before the app are not its leaks (AssertNoLeakedScopes). The tracker keeps the scopes it recorded after it is
        // turned off, such as those of an app that was never disposed, so they are read with the tracker on or off (PR #1078).
        _trackerWasEnabled = ScopeTracker.IsEnabled;
        ScopeTracker.ForEachActiveScope(scope => _scopesBefore.Add(scope.Id));

        ScopeTracker.IsEnabled = true;

        // The menus read the characters of the keys that have no name from the US layout while the app lives, as a host gives them
        // from the OS's layout while its loop runs (XylemApp.Run).
        _keysBefore = KeyCharacters.Use(UsKeys);

        // A root wrapper or a first frame that throws leaves the process as it found it: the tracker as it was, and nothing of the
        // app held. A root function that throws, or returns a node it may not, is reported and shows the error node instead.
        try
        {
            // The size is the options' logical size, given as it is: no rounding. The wrapper is the options' alone: the one an app's
            // assembly set for its desktop windows (WindowRoot) stays in the test process and is not read (design §13.2).
            var size = new Size(options.Width, options.Height);
            _core.Mount(root, options.RootWrapper, options.SystemAppearance, "HeadlessApp.StartAsync", size, options.Scale);
            _window.RootMounted();
        }
        catch
        {
            Free();
            throw;
        }
    }

    /// <summary>
    /// Gets the virtual clock the frames read (design §12.2).
    /// </summary>
    public TestTime Time { get; } = new();

    /// <summary>
    /// Gets the mouse of the window.
    /// </summary>
    public HeadlessPointer Pointer { get; }

    /// <summary>
    /// Gets the keyboard of the window.
    /// </summary>
    public HeadlessKeyboard Keyboard { get; }

    /// <summary>
    /// Gets the keymap the app's keys are looked up in: <see cref="HeadlessOptions.Keymap"/>, or the app's own empty one.
    /// </summary>
    public Keymap Keymap => Tree.Keymap;

    /// <summary>
    /// Gets the clipboard the app's text fields copy to and paste from: one in memory, empty at the start (design §4.9, "The
    /// clipboard").
    /// </summary>
    public HeadlessClipboard Clipboard { get; } = new();

    /// <summary>
    /// Gets the launcher the window provides at its root under <see cref="XylemUI.Launcher.Current"/>: it records the URIs and the
    /// paths it is given and opens nothing (design §6.0, "URI を開く口" and "ファイルを開く口と選んで示す口").
    /// </summary>
    public HeadlessLauncher Launcher { get; } = new();

    /// <summary>
    /// Gets the OS's input method of the window, which sends the focused field the calls an input method sends (design §12.4, "IME").
    /// </summary>
    public HeadlessIme Ime { get; }

    /// <summary>
    /// Gets the roots of the popups open over the window, back to front (design §7.3, §12.4): the ones leaving with a motion
    /// included. The nodes in a popup are found with <see cref="Find"/> too.
    /// </summary>
    [UiThreadOnly]
    public IReadOnlyList<Element> Popups
    {
        get
        {
            VerifyRunning();
            IReadOnlyList<PopupHandle> open = Tree.Popups.Opened;
            var roots = new Element[open.Count];
            for (int i = 0; i < roots.Length; i++)
            {
                roots[i] = new Element(Tree, open[i].Root);
            }

            return roots;
        }
    }

    /// <summary>
    /// Gets the number of frames that presented: a frame that changed nothing presents nothing (design §2.11).
    /// </summary>
    public int PresentCount => _target.Presents;

    /// <summary>
    /// Gets the cursor the input set last over the pointer.
    /// </summary>
    public CursorKind Cursor => _platform.Cursor;

    /// <summary>
    /// Gets the color the root wrapper told the host to paint behind the tree last (<see cref="WindowSurface.SetBackdrop"/>, design
    /// §13.2, "根の箱"); <see langword="null"/> before it told any.
    /// </summary>
    public Color? Backdrop => _core.Surface.Backdrop;

    /// <summary>
    /// Gets whether the root wrapper told the host last that the title bar is dark (<see cref="WindowSurface.SetDarkTitleBar"/>,
    /// design §13.2, "題名の棒"); <see langword="null"/> before it told any. It is what the window core gave the headless window,
    /// as it gives a desktop window's title bar.
    /// </summary>
    public bool? DarkTitleBar => _window.DarkTitleBar;

    /// <summary>
    /// Gets a value indicating whether the window is maximized: <see cref="SetMaximized"/> and
    /// <see cref="WindowControls.ToggleMaximize"/> change it. It is not maximized at the start.
    /// </summary>
    public bool IsMaximized => _window.IsMaximized;

    /// <summary>
    /// Gets the number of times the window was asked to minimize (<see cref="WindowControls.Minimize"/>, design §6.0.2,
    /// "ヘッドレス"). A headless window does not minimize.
    /// </summary>
    public int MinimizeRequests => _window.MinimizeRequests;

    /// <summary>
    /// Gets the number of times the window was asked to maximize or restore (<see cref="WindowControls.ToggleMaximize"/>); each
    /// request changes <see cref="IsMaximized"/>.
    /// </summary>
    public int ToggleMaximizeRequests => _window.ToggleMaximizeRequests;

    /// <summary>
    /// Gets the number of times the window was asked to close (<see cref="WindowControls.Close"/>). A headless window closes when the
    /// app is disposed.
    /// </summary>
    public int CloseRequests => _window.CloseRequests;

    /// <summary>
    /// Gets the tree.
    /// </summary>
    internal UiTree Tree => _core.Tree;

    /// <summary>
    /// Gets the frames.
    /// </summary>
    internal WindowFrames Frames => _core.Frames;

    /// <summary>
    /// Gets a value indicating whether a frame is asked for and not run yet (a part that says it runs no frame while it waits is
    /// tested with it).
    /// </summary>
    internal bool FramePending => _scheduler.Pending;

    /// <summary>
    /// Gets the input.
    /// </summary>
    internal WindowInput Input => _core.Input;

    /// <summary>
    /// Gets what the window asks of the platform: the capture, the cursor, and the drags handed to the OS.
    /// </summary>
    internal HeadlessPlatform Platform => _platform;

    /// <summary>
    /// Gets the node the root function's node is appended to.
    /// </summary>
    internal NodeHandle RootNode => _core.RootNode;

    /// <summary>
    /// Starts an app: runs its root function, lays the tree out, and runs the first frame.
    /// </summary>
    /// <param name="root">The app's root function, which returns a node with no parent.</param>
    /// <param name="options">The window and the clock; the defaults when <see langword="null"/>.</param>
    /// <returns>The app.</returns>
    /// <exception cref="InvalidOperationException">
    /// The caller is not on <see cref="HeadlessSession"/>'s UI thread, or no default key bindings are registered (the test project
    /// is built without the source generator of <c>XylemUI.Core</c> and did not call <see cref="Keymap.RegisterDefaults"/>).
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The options' size, scale, frame interval, iterations, title bar, or backdrop are out of range, or their
    /// <see cref="HeadlessOptions.SupportedLocales"/> hold a <see langword="null"/>.
    /// </exception>
    public static Task<HeadlessApp> StartAsync(Func<Element> root, HeadlessOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        Keymap.RequireDefaults();
        options ??= new HeadlessOptions();
        if (!(options.Width > 0 && options.Height > 0 && float.IsFinite(options.Width) && float.IsFinite(options.Height)))
        {
            throw new ArgumentException("The window's width and height are finite numbers above 0.", nameof(options));
        }

        if (!(options.Scale > 0 && float.IsFinite(options.Scale)) || options.FrameInterval <= TimeSpan.Zero || options.MaxIterations < 1)
        {
            throw new ArgumentException("The scale and the frame interval are above 0, and the iterations at least 1.", nameof(options));
        }

        if (options.TitleBar is not (TitleBarKind.System or TitleBarKind.Custom))
        {
            throw new ArgumentException("The window's title bar is neither the OS's nor the tree's.", nameof(options));
        }

        if (options.Backdrop is not (WindowBackdrop.Solid or WindowBackdrop.Mica))
        {
            throw new ArgumentException("The window's backdrop is neither the theme's color nor Mica.", nameof(options));
        }

        WindowLocale.VerifySupported(options.SupportedLocales, nameof(options));
        _ = WindowAppearance.Check(options.SystemAppearance, nameof(options));

        _ = HeadlessSession.Dispatcher;
        if (!UiThread.CheckAccess())
        {
            throw new InvalidOperationException("A headless app runs on HeadlessSession's UI thread: in HeadlessSession.Run or a [UiFact] test.");
        }

        return Task.FromResult(new HeadlessApp(root, options));
    }

    /// <summary>
    /// Finds the one node whose test ID is <paramref name="key"/>, or, when no node has that ID, the one text leaf whose text is
    /// <paramref name="key"/> (design §12.5, "The keys").
    /// </summary>
    /// <param name="key">The test ID or the text.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">No node, or more than one node, matches.</exception>
    [UiThreadOnly]
    public Element Find(string key)
    {
        IReadOnlyList<Element> found = FindAll(key);
        return found.Count switch
        {
            1 => found[0],
            0 => throw new InvalidOperationException($"No node has the test ID or the text \"{key}\"."),
            _ => throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"{found.Count} nodes have the test ID or the text \"{key}\"; Find wants one.")
            ),
        };
    }

    /// <summary>
    /// Finds the nodes whose test ID is <paramref name="key"/>, or, when no node has that ID, the text leaves whose text is
    /// <paramref name="key"/>, in preorder, the order of the a11y tree (design §12.5): the window's tree first, then each open popup's,
    /// back to front.
    /// </summary>
    /// <param name="key">The test ID or the text.</param>
    /// <returns>The nodes; empty when none matches.</returns>
    [UiThreadOnly]
    public IReadOnlyList<Element> FindAll(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        VerifyRunning();
        var found = new List<Element>();
        if (Tree.TestIdCount > 0)
        {
            CollectAll(key, byText: false, found);
        }

        if (found.Count == 0)
        {
            CollectAll(key, byText: true, found);
        }

        return found;
    }

    /// <summary>
    /// Finds the nodes of the accessibility tree that have a role, and a name when one is given, in the tree's preorder (design
    /// §12.5): the window's tree first, then each open popup's, back to front. What a modal popup hides is left out. The accessibility tree is made at the first call, as
    /// when assistive technology first asks for it, and brought up to date with the frame drawn last.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <returns>The nodes; empty when none matches.</returns>
    [UiThreadOnly]
    public IReadOnlyList<Element> FindByRole(SemanticsRole role, string? name = null)
    {
        VerifyRunning();
        AccessibilityTree accessibility = AccessibilityTree();
        var found = new List<Element>();
        CollectByRole(accessibility.Root!, role, name, found);
        return found;
    }

    /// <summary>
    /// Returns what assistive technology reads of a node (design §12.5): its role, name, value, and states, its box in the window, its
    /// live setting, orientation, level, place and count (each from 1), the nodes its relations name that are in the tree, its table's
    /// numbers (from 1), sort, shortcut, and access key, and the scrolling it offers.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>What the accessibility tree holds of it.</returns>
    /// <exception cref="InvalidOperationException">The node is not in the accessibility tree: it has no role, is in a hidden
    /// subtree, or is hidden by a modal popup in front of it.</exception>
    [UiThreadOnly]
    public AccessibilityNodeInfo AccessibilityOf(Element element)
    {
        VerifyRunning();
        AccessibilityTree accessibility = AccessibilityTree();
        if (accessibility.Find(element.Node) is not { } node || accessibility.IsHidden(node))
        {
            throw new InvalidOperationException(
                "The node is not in the accessibility tree: it has no role, is in a hidden subtree, or is hidden by a modal popup in front of it."
            );
        }

        System.Numerics.Vector2 origin = new(node.Bounds.X, node.Bounds.Y);
        for (AccessibilityNode? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            origin += new System.Numerics.Vector2(parent.Bounds.X, parent.Bounds.Y) + parent.ChildOffset;
        }

        AccessibilityStates states = node.States;
        return new AccessibilityNodeInfo(
            node.Role,
            node.Name,
            node.Description,
            node.Value,
            OwnStates(states),
            (states & AccessibilityStates.Disabled) != 0,
            (states & AccessibilityStates.Focused) != 0,
            (states & AccessibilityStates.Focusable) != 0,
            (states & AccessibilityStates.Expandable) != 0 ? (states & AccessibilityStates.Expanded) != 0 : null,
            node.Range,
            new Rect(origin.X, origin.Y, node.Bounds.Width, node.Bounds.Height),
            node.Children.Count + node.OutlineCount,
            LiveOf(node),
            node.Orientation,
            node.Level + 1,
            node.PositionInSet + 1,
            Math.Max(node.SizeOfSet, 0),
            node.Current,
            node.Popup,
            ElementsOf(accessibility, node.LabelledBy),
            ElementsOf(accessibility, node.DescribedBy),
            ElementsOf(accessibility, node.Controls),
            ElementOf(accessibility, node.ErrorMessage),
            ElementOf(accessibility, node.ActiveDescendant),
            node.RowIndex + 1,
            node.ColumnIndex + 1,
            node.RowCount,
            node.ColumnCount,
            node.RowSpan,
            node.ColumnSpan,
            node.SortDirection,
            node.KeyboardShortcut,
            node.AccessKey,
            ScrollActionsOf(states)
        );
    }

    /// <summary>
    /// Gets the accessibility tree, made and brought up to date with the frame drawn last.
    /// </summary>
    /// <returns>The tree.</returns>
    internal AccessibilityTree AccessibilityTree()
    {
        AccessibilityTree accessibility = Tree.Accessibility;
        accessibility.Start();
        accessibility.Update();
        return accessibility;
    }

    private static AccessibilityScrollActions ScrollActionsOf(AccessibilityStates states) =>
        ((states & AccessibilityStates.ScrollsUp) != 0 ? AccessibilityScrollActions.Up : AccessibilityScrollActions.None)
        | ((states & AccessibilityStates.ScrollsDown) != 0 ? AccessibilityScrollActions.Down : AccessibilityScrollActions.None)
        | ((states & AccessibilityStates.ScrollsLeft) != 0 ? AccessibilityScrollActions.Left : AccessibilityScrollActions.None)
        | ((states & AccessibilityStates.ScrollsRight) != 0 ? AccessibilityScrollActions.Right : AccessibilityScrollActions.None)
        | ((states & AccessibilityStates.SetsScrollOffset) != 0 ? AccessibilityScrollActions.SetOffset : AccessibilityScrollActions.None);

    private static SemanticsStates OwnStates(AccessibilityStates states) =>
        ((states & AccessibilityStates.Checked) != 0 ? SemanticsStates.Checked : SemanticsStates.None)
        | ((states & AccessibilityStates.Mixed) != 0 ? SemanticsStates.Mixed : SemanticsStates.None)
        | ((states & AccessibilityStates.Selected) != 0 ? SemanticsStates.Selected : SemanticsStates.None)
        | ((states & AccessibilityStates.ReadOnly) != 0 ? SemanticsStates.ReadOnly : SemanticsStates.None)
        | ((states & AccessibilityStates.Required) != 0 ? SemanticsStates.Required : SemanticsStates.None)
        | ((states & AccessibilityStates.Invalid) != 0 ? SemanticsStates.Invalid : SemanticsStates.None)
        | ((states & AccessibilityStates.Multiselectable) != 0 ? SemanticsStates.Multiselectable : SemanticsStates.None)
        | ((states & AccessibilityStates.Busy) != 0 ? SemanticsStates.Busy : SemanticsStates.None)
        | ((states & AccessibilityStates.Modal) != 0 ? SemanticsStates.Modal : SemanticsStates.None)
        | ((states & AccessibilityStates.Checkable) != 0 ? SemanticsStates.Checkable : SemanticsStates.None)
        | ((states & AccessibilityStates.Selectable) != 0 ? SemanticsStates.Selectable : SemanticsStates.None);

    // The setting that reads out a change of the node's name, with Inherit taken from the nodes above: Off when none gives one.
    private static SemanticsLive LiveOf(AccessibilityNode node)
    {
        for (AccessibilityNode? at = node; at is not null; at = at.Parent)
        {
            if (at.Live != SemanticsLive.Inherit)
            {
                return at.Live;
            }
        }

        return SemanticsLive.Off;
    }

    private List<Element> ElementsOf(AccessibilityTree accessibility, List<AccessibilityNodeId>? ids)
    {
        var elements = new List<Element>();
        if (ids is not null)
        {
            foreach (AccessibilityNodeId id in ids)
            {
                if (ElementOf(accessibility, id) is { IsNone: false } element)
                {
                    elements.Add(element);
                }
            }
        }

        return elements;
    }

    // The element of a node of the tree; none for no node, and for a node a draw function added, which has no element of its own.
    private Element ElementOf(AccessibilityTree accessibility, AccessibilityNodeId id) =>
        id.Value != 0 && accessibility.Find(id) is { ChildKey: null } node && !accessibility.IsHidden(node) ? new Element(Tree, node.Node) : default;

    private void CollectByRole(AccessibilityNode node, SemanticsRole role, string? name, List<Element> found)
    {
        // A node written for a virtualized list's item with no row has no element of its own (design §4.4.1, "A flattened tree").
        if (node.Role == role && (name is null || node.Name == name) && node.ChildKey is null && !Tree.Accessibility.IsHidden(node))
        {
            found.Add(new Element(Tree, node.Node));
        }

        foreach (AccessibilityNode child in node.Children)
        {
            CollectByRole(child, role, name, found);
        }

        if (node.OutlineCount > 0)
        {
            foreach (AccessibilityNode item in node.Outline)
            {
                CollectByRole(item, role, name, found);
            }
        }
    }

    // The window's tree, then each open popup's, back to front (Popups).
    private void CollectAll(string key, bool byText, List<Element> found)
    {
        Collect(_core.RootNode, key, byText, found);
        IReadOnlyList<PopupHandle> open = Tree.Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            Collect(open[i].Root, key, byText, found);
        }
    }

    /// <summary>
    /// Writes the frame drawn last to a PNG file (design §12.3): what an agent looks at to judge the UI.
    /// </summary>
    /// <param name="path">The file; its folder is made when missing.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <exception cref="InvalidOperationException">The app has no renderer (<see cref="HeadlessOptions.Renderer"/>).</exception>
    [UiThreadOnly]
    public async Task SaveScreenshotAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Color[] pixels = Capture(out int width, out int height);
        string? folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder is not null)
        {
            _ = Directory.CreateDirectory(folder);
        }

        await File.WriteAllBytesAsync(path, Png.Encode(pixels, width, height)).ConfigureAwait(true);
    }

    /// <summary>
    /// Compares the frame drawn last with a golden of the test project's <c>Goldens/</c> folder (design §12.3, "Comparison"). With
    /// the environment variable <c>XYLEMUI_UPDATE_GOLDENS=1</c>, it writes the golden instead.
    /// </summary>
    /// <param name="name">The golden's file name, with <c>.png</c>; it may name a subfolder.</param>
    /// <param name="tolerance">How far the frame may be; <see cref="GoldenTolerance.Default"/> when <see langword="null"/>.</param>
    /// <returns>A task that completes when the comparison or the update is done.</returns>
    /// <exception cref="InvalidOperationException">The app has no renderer (<see cref="HeadlessOptions.Renderer"/>).</exception>
    /// <exception cref="GoldenMismatchException">The golden is missing, or differs by more than the tolerance; the frame and the
    /// image of the difference are written to the test's output folder's <c>GoldenFailures</c>.</exception>
    [UiThreadOnly]
    public Task MatchesGoldenAsync(string name, GoldenTolerance? tolerance = null)
    {
        Color[] pixels = Capture(out int width, out int height);
        return Goldens.MatchAsync(name, pixels, width, height, tolerance ?? GoldenTolerance.Default);
    }

    /// <summary>
    /// Moves the focus to a node, as <see cref="ElementExtensions.Focus"/> does, then runs the work that queued.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns><see langword="true"/> when the node took the focus; <see langword="false"/> when it cannot take it.</returns>
    [UiThreadOnly]
    public bool Focus(Element element)
    {
        VerifyRunning();
        bool focused = element.Focus();
        _ = DrainQueue();
        return focused;
    }

    /// <summary>
    /// Changes the languages the app sees as the OS's, as a change of the OS's settings does while a desktop window is open
    /// (design §4.11, "A change of the OS"): when the list differs, the app's locale is resolved again; then the work that queued
    /// runs.
    /// </summary>
    /// <remarks>
    /// A list equal to the one before, in its tags and their order, is no change: the app's resolving function
    /// (<see cref="HeadlessOptions.ResolveLocale"/>) does not run for it. Before row PL1's step 5 it ran for every call.
    /// </remarks>
    /// <param name="tags">The tags of the languages, most preferred first.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    public void SetSystemLocales(IReadOnlyList<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        VerifyRunning();
        _settings.SetUiLanguages(tags);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes whether the app sees the OS asking for times in 24-hour form, as a change of Windows' time format does while a
    /// desktop window is open (design §4.11, "The key of the 24-hour form"): the value of
    /// <see cref="Localization.Use24HourFormat"/> changes, and its readers run again only when the value differs; then the work that
    /// queued runs.
    /// </summary>
    /// <param name="use24HourFormat">Whether times are in 24-hour form.</param>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetUse24HourFormat(bool use24HourFormat)
    {
        VerifyRunning();
        _settings.SetUse24HourFormat(use24HourFormat);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes the appearance the app sees as the OS's, as a change of the OS's settings does while a desktop window is open
    /// (design §13.2, "ヘッドレス"): the readers of <see cref="SystemAppearance.Current"/> run again when the value changed, and only
    /// then; then the work that queued runs.
    /// </summary>
    /// <param name="value">The OS's appearance.</param>
    /// <exception cref="ArgumentException">The value has high-contrast colors while its high contrast is off, or none while it is
    /// on.</exception>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    public void SetSystemAppearance(SystemAppearance value)
    {
        VerifyRunning();
        _settings.SetAppearance(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes the key repeat the app sees as the OS's, as a change of Windows' keyboard settings does while a desktop window is
    /// open (design §6.0, "OS settings"): the window's tree takes the value when it differs, and a repeat button pressed after it
    /// uses it (design §13.1, "RepeatButton"); then the work that queued runs.
    /// </summary>
    /// <param name="value">The delay before the first repeat and the interval between the repeats after it.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetKeyboardRepeat(KeyboardRepeat value)
    {
        VerifyRunning();
        _settings.SetKeyboardRepeat(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes how long the app sees the OS as showing a notification, as a change of Windows' "Dismiss notifications after this
    /// amount of time" does while a desktop window is open (design §6.0, "OS settings"): the window's tree takes the value when it
    /// differs, and a toast shown after it uses it (design §13.1, "Toast"); then the work that queued runs.
    /// </summary>
    /// <param name="value">The time.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetMessageDuration(TimeSpan value)
    {
        VerifyRunning();
        _settings.SetMessageDuration(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes whether the app sees the OS as hiding the scroll bars, as turning "Always show scrollbars" on or off in Windows'
    /// accessibility settings does while a desktop window is open (design §13.1, "The scroll group"): the window's tree takes the
    /// value when it differs; then the work that queued runs.
    /// </summary>
    /// <param name="value">Whether the scroll bars hide.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetAutoHideScrollBars(bool value)
    {
        VerifyRunning();
        _settings.SetAutoHideScrollBars(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes whether the app sees the OS as forbidding showing a password, as a change of Windows' group policy
    /// <c>DisablePasswordReveal</c> does while a desktop window is open (design §13.1, "文字の入力の組"): the window's tree takes the
    /// value when it differs; then the work that queued runs.
    /// </summary>
    /// <param name="value">Whether showing a password is forbidden.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetPasswordRevealDisabled(bool value)
    {
        VerifyRunning();
        _settings.SetPasswordRevealDisabled(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Makes the window active or inactive, as the OS does when another window takes the keyboard (design §7, "Keys and the
    /// focus"): the input takes it, and <see cref="WindowControls.IsActive"/> changes when it differs; it is active from the start.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    [UiThreadOnly]
    public void SetActive(bool active)
    {
        VerifyRunning();
        _core.SetActive(active);
        _ = DrainQueue();
    }

    /// <summary>
    /// Returns what the OS's hit test of a desktop window whose tree draws its title bar answers at a point of the window (design
    /// §6.0.2, decided in PR #1012's question 16): the window control area of the tree's mark there, from the last display lists, as
    /// <c>WM_NCHITTEST</c> finds it in the client area. The point is in logical pixels and is tested in the physical pixel the
    /// window's scale puts it in (the scale times the point, rounded down).
    /// </summary>
    /// <param name="x">The point's column, in logical pixels of the window.</param>
    /// <param name="y">The point's row, in logical pixels of the window.</param>
    /// <returns>The area; <see langword="null"/> for the client area: no mark, a node that takes a press before one, a point in a
    /// popup with no mark, a point outside the window, and every point of a window with the OS's title bar
    /// (<see cref="HeadlessOptions.TitleBar"/>), whose host reads no mark (design §6.0.2, "OS のタイトルバーの窓").</returns>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    public WindowControlArea? WindowControlAt(float x, float y)
    {
        VerifyRunning();
        if (_options.TitleBar != TitleBarKind.Custom)
        {
            return null;
        }

        float scale = _options.Scale;
        return _core.HitTestWindowControl((int)MathF.Floor(x * scale), (int)MathF.Floor(y * scale));
    }

    /// <summary>
    /// Maximizes the window or restores it, as the OS does (design §6.0.2, "ヘッドレス"): <see cref="WindowControls.IsMaximized"/>
    /// changes when the value differs; then the work that queued runs. It is not maximized at the start.
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    public void SetMaximized(bool maximized)
    {
        VerifyRunning();
        _window.SetMaximized(maximized);
        _ = DrainQueue();
    }

    /// <summary>
    /// Gives the window a new size, as the OS does when the user drags its edge: the window lays out again at the next frame, and
    /// the renderer, if there is one, draws at the new size. Then the work that queued runs.
    /// </summary>
    /// <param name="width">The width, in logical pixels.</param>
    /// <param name="height">The height, in logical pixels.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    internal void Resize(float width, float height)
    {
        VerifyRunning();
        float scale = _options.Scale;
        _renderer?.Resize((int)MathF.Ceiling(width * scale), (int)MathF.Ceiling(height * scale));
        _core.Resize(new Size(width, height), scale);
        _ = DrainQueue();
    }

    /// <summary>
    /// Hides the window or shows it again, as the OS does when a window is hidden or minimized and when it is back (design §2.11,
    /// "Frames of hidden and minimized windows"); it shows from the start. A hidden window runs no frame: its transitions do not
    /// advance and <see cref="PumpAndSettle"/> settles, and the first frame after it shows again advances them to that time.
    /// </summary>
    /// <param name="visible"><see langword="false"/> to hide or minimize the window; <see langword="true"/> to bring it
    /// back.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    public void SetVisible(bool visible)
    {
        VerifyRunning();
        Frames.SetVisible(visible);
        _ = DrainQueue();
    }

    /// <summary>
    /// Runs frames and timers on the virtual clock until nothing is left to run (design §12.2). Each iteration runs the UI queue;
    /// then, if a frame is asked for, advances the clock by <see cref="HeadlessOptions.FrameInterval"/> and runs it; otherwise, if
    /// a timer is due, advances the clock to it and fires it. It returns when the queue is empty and no frame or timer is left.
    /// </summary>
    /// <returns>The number of iterations that ran something.</returns>
    /// <exception cref="InvalidOperationException">Something was left after <see cref="HeadlessOptions.MaxIterations"/>
    /// iterations, as an animation that never ends leaves a frame; the message names what was left.</exception>
    [UiThreadOnly]
    public int PumpAndSettle()
    {
        VerifyRunning();
        int iterations = 0;
        while (true)
        {
            bool queued = DrainQueue();
            bool frame = _scheduler.Pending;
            TimeSpan? timer = Time.UntilNextTimer();
            if (!queued && !frame && timer is null)
            {
                return iterations;
            }

            if (iterations == _options.MaxIterations)
            {
                throw new InvalidOperationException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"PumpAndSettle ran {iterations} iterations and did not settle: {Left(frame, queued)} was still left."
                    )
                );
            }

            iterations++;
            if (frame)
            {
                Time.Advance(_options.FrameInterval);
                _scheduler.Run();
            }
            else if (timer is { } until)
            {
                Time.Advance(until);
            }
        }
    }

    /// <summary>
    /// Advances the clock by <paramref name="duration"/>, firing the timers that fall due on the way, then runs the UI queue and
    /// one frame if a frame is asked for (Flutter's <c>pump(duration)</c>).
    /// </summary>
    /// <param name="duration">How far; 0 or more.</param>
    [UiThreadOnly]
    public void Pump(TimeSpan duration)
    {
        VerifyRunning();
        Time.Advance(duration);
        _ = DrainQueue();
        if (_scheduler.Pending)
        {
            _scheduler.Run();
            _ = DrainQueue();
        }
    }

    /// <summary>
    /// Closes the window, as the OS's close button does, runs what is left, and throws when a scope that the app made is still
    /// alive (design §12.5): an effect or a component that nothing disposes.
    /// </summary>
    /// <exception cref="InvalidOperationException">Scopes are alive; the message lists each with its owner and, when
    /// <see cref="ScopeTracker.CaptureStackTrace"/> is on, the stack that made it.</exception>
    [UiThreadOnly]
    public void AssertNoLeakedScopes()
    {
        VerifyRunning();
        _core.DisposeRoot();
        _ = PumpAndSettle();
        var leaked = new List<TrackedScope>();
        ScopeTracker.ForEachActiveScope(scope =>
        {
            if (!_scopesBefore.Contains(scope.Id))
            {
                leaked.Add(scope);
            }
        });
        if (leaked.Count == 0)
        {
            return;
        }

        var message = new StringBuilder();
        message.Append(CultureInfo.InvariantCulture, $"{leaked.Count} scopes are alive after the window closed:");
        foreach (TrackedScope scope in leaked)
        {
            message.Append(CultureInfo.InvariantCulture, $"\n  scope {scope.Id} of {scope.Owner}");
            if (scope.IsEffect)
            {
                message.Append(" (effect)");
            }

            if (scope.StackTrace is { } stack)
            {
                message.Append('\n').Append(stack);
            }
        }

        throw new InvalidOperationException(message.ToString());
    }

    /// <summary>
    /// Returns the reports that <see cref="ErrorReporting"/> received and the test did not take yet, and forgets them, as
    /// <see cref="HeadlessSession.TakeExceptions"/> does (design §12.5, "未処理の例外").
    /// </summary>
    /// <returns>The reports, oldest first.</returns>
    /// <exception cref="ObjectDisposedException">The app is disposed: take them from <see cref="HeadlessSession"/> then.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public IReadOnlyList<ErrorReport> TakeExceptions()
    {
        VerifyRunning();
        return HeadlessSession.TakeExceptions();
    }

    /// <summary>
    /// Closes the window and frees what the app holds. A report the test did not take (<see cref="TakeExceptions"/>), and a frame
    /// or a timer that is still due, fail the test (design §12.2, "The check at the end"): a timer left running moves another
    /// test's clock.
    /// </summary>
    /// <returns>A task that has completed.</returns>
    /// <exception cref="AggregateException">Reports were left; what the app held is freed first.</exception>
    /// <exception cref="InvalidOperationException">A frame or a timer was left; what the app held is freed first.</exception>
    [UiThreadOnly]
    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        bool frame = _scheduler.Pending;
        int timers = Time.PendingTimers;
        Free();

        // What the framework reported in the test, work on the UI thread that no test awaited included: the test sees it here.
        HeadlessSession.ThrowUntaken();

        if (frame || timers > 0)
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The app ended with {(frame ? "a frame" : "no frame")} and {timers} timers still due; call PumpAndSettle first."
                )
            );
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Runs the UI queue until it is empty. What its work throws goes to <see cref="ErrorReporting"/>, which keeps it for the test.
    /// </summary>
    /// <returns><see langword="true"/> when it ran something.</returns>
    internal bool DrainQueue()
    {
        bool ran = false;
        while (_dispatcher.Drain() > 0)
        {
            ran = true;
        }

        return ran;
    }

    /// <summary>
    /// Returns the center of a node's box in the window's physical pixels: its drawn box (its layout box with the drawn size of
    /// design §5.0 put on it, as a scroll bar's thumb has), moved by the scroll positions of the scroll containers it is in,
    /// except the container of a pinned child, which stays in place, and by the shift of a row that stays at a virtualized list's
    /// start, as the frame draws them. Transforms are not applied.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The point.</returns>
    internal (int X, int Y) CenterOf(Element element)
    {
        VerifyRunning();
        UiTree tree = element.TreeOrThrow();
        if (!ReferenceEquals(tree, Tree))
        {
            throw new ArgumentException("The node is not in this app's tree.", nameof(element));
        }

        Rect rect = tree.DrawnRectOf(element.Node);
        var point = new Vector2(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)) + tree.StuckShiftOf(element.Node);
        for (NodeHandle parent = tree.Nodes.GetRef(element.Node).Parent; !parent.IsNone; parent = tree.Nodes.GetRef(parent).Parent)
        {
            Rect box = tree.Nodes.GetRef(parent).Layout.Rect;
            point -= tree.ScrollOffsetOf(parent);
            point += new Vector2(box.X, box.Y) + tree.StuckShiftOf(parent);
        }

        float scale = _options.Scale;
        return ((int)MathF.Round(point.X * scale), (int)MathF.Round(point.Y * scale));
    }

    /// <summary>
    /// Reads back the frame drawn last.
    /// </summary>
    /// <param name="width">Its width, in physical pixels.</param>
    /// <param name="height">Its height.</param>
    /// <returns>Its colors.</returns>
    /// <exception cref="InvalidOperationException">The app has no renderer.</exception>
    internal Color[] Capture(out int width, out int height)
    {
        VerifyRunning();
        if (_renderer is null)
        {
            throw new InvalidOperationException(
                "The app draws no pixels: give HeadlessOptions.Renderer a renderer, such as XylemUI.Testing.D3D11's WARP renderer."
            );
        }

        return _renderer.Capture(out width, out height);
    }

    /// <summary>
    /// Throws when the app is disposed, or when the caller is not on the UI thread.
    /// </summary>
    internal void VerifyRunning()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        UiThread.VerifyAccess();
    }

    private static string Left(bool frame, bool queued) =>
        (frame, queued) switch
        {
            (true, true) => "a frame and work on the UI queue",
            (true, false) => "a frame",
            (false, true) => "work on the UI queue",
            _ => "a timer",
        };

    // The nodes under a node, in preorder, whose test ID (byText false) or text (byText true) is the key.
    private void Collect(NodeHandle node, string key, bool byText, List<Element> found)
    {
        ref UiNode n = ref Tree.Nodes.GetRef(node);
        bool match = byText ? n.Text is { } leaf && leaf.Text.SequenceEqual(key) : Tree.TestIdOf(node) == key;
        if (match)
        {
            found.Add(new Element(Tree, node));
        }

        for (NodeHandle child = n.FirstChild; !child.IsNone; child = Tree.Nodes.GetRef(child).NextSibling)
        {
            Collect(child, key, byText, found);
        }
    }

    // Frees what the app holds and gives the tracker back the state it had; the app is disposed after it.
    private void Free()
    {
        _disposed = true;

        // The app's root scope goes before the window core, as after a desktop app's loop. The core cancels the frame, disposes the root, then the window and the atlas; the atlas's rasterizer, and the renderer
        // behind the target and that made the rasterizer, go after.
        // What the app set on the thread goes back, and what it made is disposed, even when a cleanup of the root throws, so that
        // the next app on the thread reads neither this one's source of the keys' characters nor its scope tracker.
        try
        {
            try
            {
                _app.Dispose();
            }
            finally
            {
                _core.Dispose();
            }
        }
        finally
        {
            _ = KeyCharacters.Use(_keysBefore);
            ScopeTracker.IsEnabled = _trackerWasEnabled;
            (_rasterizer as IDisposable)?.Dispose();
            _renderer?.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }
    }
}
