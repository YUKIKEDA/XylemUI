using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using XylemUI.Text;

namespace XylemUI.Testing;

/// <summary>
/// A window of a headless app (design §6.0.1, "ヘッドレス"): the one <see cref="HeadlessApp.StartAsync"/> opened, one a test opens with
/// <see cref="HeadlessApp.OpenWindow"/>, or one the app's code opens with <c>XylemApp.OpenWindow</c> or <see cref="Elements.Window"/>. It has its own mouse, keyboard,
/// and input method, finds the nodes of its own tree, and stands in for what the user does with the window.
/// </summary>
/// <remarks>
/// Every member runs on the UI thread of <see cref="HeadlessSession"/>. After the window closed, the members that act on it or read its
/// tree throw <see cref="InvalidOperationException"/>.
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "A test closes a window; the app disposes what the window holds."
)]
public sealed class HeadlessWindow
{
    private readonly HeadlessApp _app;
    private readonly HeadlessScheduler _scheduler = new();
    private readonly HeadlessPlatform _platform = new();
    private readonly HeadlessTarget _target;
    private readonly HeadlessRenderer? _renderer;

    // The atlas and its one rasterizer, which it leaves to the window that made it (GlyphAtlas.Dispose). A desktop app's windows share
    // one atlas; here each window has its own, and the textures of the shared device take the pages of the one that draws (design
    // §6.0.1, "グリフアトラス").
    private readonly IGlyphRasterizer _rasterizer;
    private readonly GlyphAtlas _atlas;
    private readonly WindowCore _core;
    private readonly HeadlessPlatformWindow _window;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessWindow"/> class: the window's parts, connected to its core, with no
    /// content yet. What was made is freed when a part throws.
    /// </summary>
    /// <param name="app">The app.</param>
    /// <param name="options">The window.</param>
    /// <param name="active">Whether the window is active from the start, as the app's first one is.</param>
    /// <param name="tool">What a window of the developer tools is made from; <see langword="null"/> for a window of the app.</param>
    /// <param name="owned">What declared the window, for one that another window owns.</param>
    internal HeadlessWindow(HeadlessApp app, WindowOptions options, bool active, ToolWindow? tool = null, OwnedWindow? owned = null)
    {
        _app = app;
        Owner = owned is null ? null : app.WindowOf(owned.Owner);
        _renderer = app.Options.Renderer?.Invoke();
        bool connected = false;

        // A renderer that fails to size, or a part made after it that throws, does not leave its device behind (PR #469's review).
        try
        {
            _renderer?.Connect(app.Time, TargetLost, TargetRecreated);
            if (app.FirstRenderer is { } first)
            {
                _renderer?.ShareDeviceOf(first);
            }

            float scale = app.Options.Scale;
            _scheduler.RefreshInterval = app.Options.FrameInterval;
            _target = new HeadlessTarget(_renderer);
            _rasterizer = _renderer?.CreateRasterizer() ?? new HeadlessGlyphs();
            _atlas = new GlyphAtlas(_rasterizer);
            _core = new WindowCore(app.Tree, app.Settings, app.Clipboard, app.Launcher, options.SupportedLocales, options.ResolveLocale)
            {
                Tool = tool,
                Owned = owned,
            };
            Tree.AnimatesImages = app.Options.ImageAnimation;
            Tree.WatchesMidnight = app.Options.TodayTimer;
            _core.UiWindow.Keymap = app.Keymap;
            Ime = new HeadlessIme(this);

            // The headless parts as the window tier (design §6.0, "Headless"): from it the core gives the tree the input method, and
            // takes that the window shows. The core gives the tree the options' settings in Connect.
            _window = new HeadlessPlatformWindow(
                this,
                _target,
                _scheduler,
                _platform,
                Ime,
                app.FileDialogs,
                options,
                scale,
                app.Options.Screen,
                active,
                Owner?._window
            );
            _renderer?.Resize(_window.ClientSize.Width, _window.ClientSize.Height);

            // The core owns the window from Connect on, also when Connect throws (design §6.0).
            connected = true;
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF), app.Time);
            _window.Attach();
            Pointer = new HeadlessPointer(this);
            Keyboard = new HeadlessKeyboard(this);
        }
        catch
        {
            if (connected)
            {
                _core!.Dispose();
            }

            FreeRenderer();
            throw;
        }
    }

    /// <summary>
    /// Gets the handle the app holds of the window; <see langword="null"/> for a window that another one owns, whose signal and options
    /// stand for it (<see cref="Elements.Window"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The window is still opening: its root function runs.</exception>
    public WindowHandle? Handle =>
        Owner is not null ? null : _core.Handle ?? throw new InvalidOperationException("The window has not opened yet: its root function runs.");

    /// <summary>
    /// Gets the window that owns this one (<see cref="Elements.Window"/>); <see langword="null"/> for a top-level window.
    /// </summary>
    public HeadlessWindow? Owner { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window is the active one, which has the keyboard. The first window is active from the start,
    /// a window that opens later becomes active, and after the active one closed the one that was active before it is.
    /// </summary>
    public bool IsActive => _window.IsActive;

    /// <summary>
    /// Gets the mouse of the window.
    /// </summary>
    public HeadlessPointer Pointer { get; }

    /// <summary>
    /// Gets the keyboard of the window.
    /// </summary>
    public HeadlessKeyboard Keyboard { get; }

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
            VerifyOpen();
            IReadOnlyList<PopupHandle> open = _core.UiWindow.Popups.Opened;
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
    internal int PresentCount => _target.Presents;

    /// <summary>
    /// Gets the cursor the input set last over the pointer.
    /// </summary>
    internal CursorKind Cursor => _platform.Cursor;

    /// <summary>
    /// Gets the color the root wrapper told the host to paint behind the tree last (<see cref="WindowSurface.SetBackdrop"/>, design
    /// §13.2, "根の箱"); <see langword="null"/> before it told any.
    /// </summary>
    internal Color? Backdrop => _core.Surface.Backdrop;

    /// <summary>
    /// Gets whether the root wrapper told the host last that the title bar is dark (<see cref="WindowSurface.SetDarkTitleBar"/>,
    /// design §13.2, "題名の棒"); <see langword="null"/> before it told any. It is what the window core gave the headless window,
    /// as it gives a desktop window's title bar.
    /// </summary>
    internal bool? DarkTitleBar => _window.DarkTitleBar;

    /// <summary>
    /// Gets a value indicating whether the window is maximized: <see cref="SetMaximized"/> and
    /// <see cref="WindowControls.ToggleMaximize"/> change it. It is not maximized at the start.
    /// </summary>
    internal bool IsMaximized => _window.IsMaximized;

    /// <summary>
    /// Gets the number of times the window was asked to minimize (<see cref="WindowControls.Minimize"/>, design §6.0.2,
    /// "ヘッドレス"). A headless window does not minimize.
    /// </summary>
    internal int MinimizeRequests => _window.MinimizeRequests;

    /// <summary>
    /// Gets the number of times the window was asked to maximize or restore (<see cref="WindowControls.ToggleMaximize"/>); each
    /// request changes <see cref="IsMaximized"/>.
    /// </summary>
    internal int ToggleMaximizeRequests => _window.ToggleMaximizeRequests;

    /// <summary>
    /// Gets the number of times the window was asked to close (<see cref="WindowControls.Close"/>). A headless window closes when the
    /// app is disposed.
    /// </summary>
    internal int CloseRequests => _window.CloseRequests;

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
    /// Gets the renderer; <see langword="null"/> for an app that draws nothing.
    /// </summary>
    internal HeadlessRenderer? Renderer => _renderer;

    /// <summary>
    /// Gets the window's glyph atlas, whose counts the tests of text under a moving scale read (row R13).
    /// </summary>
    internal GlyphAtlas Atlas => _atlas;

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
        VerifyOpen();
        return TreeSearch.FindAll(Tree, _core.RootNode, key);
    }

    /// <summary>
    /// Finds the nodes of the accessibility tree that have a role, and a name when one is given, in the tree's preorder (design
    /// §12.5): the window's tree first, then each open popup's, back to front. What a modal popup hides is left out. The
    /// accessibility tree is made at the first call, as when assistive technology first asks for it, and brought up to date with the
    /// frame drawn last.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <returns>The nodes; empty when none matches.</returns>
    [UiThreadOnly]
    public IReadOnlyList<Element> FindByRole(SemanticsRole role, string? name = null)
    {
        VerifyOpen();
        _ = AccessibilityTree();
        return TreeSearch.FindByRole(_core.UiWindow, role, name);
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
        VerifyOpen();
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
    /// Moves the focus to a node, as <see cref="ElementExtensions.Focus"/> does, then runs the work that queued.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns><see langword="true"/> when the node took the focus; <see langword="false"/> when it cannot take it.</returns>
    [UiThreadOnly]
    public bool Focus(Element element)
    {
        VerifyOpen();
        bool focused = element.Focus();
        _ = _app.DrainQueue();
        return focused;
    }

    /// <summary>
    /// Hides the window or shows it again, as the OS does when a window is hidden or minimized and when it is back (design §2.11,
    /// "Frames of hidden and minimized windows"); it shows from the start. A hidden window runs no frame: its transitions do not
    /// advance and <see cref="HeadlessApp.PumpAndSettle"/> settles, and the first frame after it shows again advances them to that time.
    /// </summary>
    /// <param name="visible"><see langword="false"/> to hide or minimize the window; <see langword="true"/> to bring it
    /// back.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    public void SetVisible(bool visible)
    {
        VerifyOpen();
        Frames.SetVisible(visible);
        _ = _app.DrainQueue();
    }

    /// <summary>
    /// Activates the window, after the one that was active became inactive, as the OS does; or leaves the app with no active window, as
    /// when the user goes to another app.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    /// <exception cref="InvalidOperationException">The window closed, or the calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    [UiThreadOnly]
    public void SetActive(bool active)
    {
        VerifyOpen();
        _app.SetActiveWindow(this, active);
        _ = _app.DrainQueue();
    }

    /// <summary>
    /// Gets where the window is and how it is shown, by the rules of <see cref="WindowHandle.Placement"/>. The headless screen has
    /// one monitor (<see cref="HeadlessOptions.Screen"/>); a window with no <see cref="WindowOptions.Position"/> opens at its corner, and
    /// one that another window owns opens centered on its owner's placement.
    /// </summary>
    public WindowPlacement Placement => _window.Placement;

    /// <summary>
    /// Gets the messages the app had assistive technology read for the window, in order (<see cref="IAnnouncer.Announce"/>,
    /// <see cref="WindowHandle.Announce"/>). A headless window takes them as if assistive technology listened; nothing is read.
    /// </summary>
    public IReadOnlyList<HeadlessAnnouncement> Announcements => _window.Announcements;

    /// <summary>
    /// Gets or sets a value indicating whether the window tells its parts that assistive technology listens; one that does not is a
    /// window nobody reads.
    /// </summary>
    internal bool HearsAnnouncements
    {
        get => _window.HearsAnnouncements;
        set => _window.HearsAnnouncements = value;
    }

    /// <summary>
    /// Moves the window, or changes its size or its state, as the user does: <see cref="WindowHandle.PlacementChanged"/> or
    /// <see cref="OwnedWindowOptions.PlacementChanged"/> is raised once, as at the end of the user's operation. The position does not change where the pointer's input goes: its coordinates are
    /// the window's.
    /// </summary>
    /// <param name="placement">The placement; its size is the one the window returns to when it is not normal.</param>
    /// <exception cref="ArgumentException">The size is not a positive number, or the state is none of the values of
    /// <see cref="WindowState"/>.</exception>
    /// <exception cref="InvalidOperationException">The window closed, or the calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    [UiThreadOnly]
    public void MoveTo(WindowPlacement placement)
    {
        VerifyOpen();
        new WindowOptions(Width: placement.Width, Height: placement.Height) { State = placement.State }.Verify(nameof(placement));
        _window.MoveTo(placement);
        _ = _app.DrainQueue();
    }

    /// <summary>
    /// Asks the window to close, as the user does with its close button: <see cref="WindowHandle.Closing"/> or
    /// <see cref="OwnedWindowOptions.Closing"/> is asked with <see cref="WindowCloseReason.User"/>, and a handler can keep the window
    /// open.
    /// </summary>
    /// <exception cref="InvalidOperationException">The window closed, or the calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    [UiThreadOnly]
    public void Close()
    {
        VerifyOpen();
        _ = _core.CloseRequested();
        _ = _app.DrainQueue();
    }

    /// <summary>
    /// Gets the accessibility tree, made and brought up to date with the frame drawn last.
    /// </summary>
    /// <returns>The tree.</returns>
    internal AccessibilityTree AccessibilityTree()
    {
        AccessibilityTree accessibility = _core.UiWindow.Accessibility;
        bool made = !accessibility.IsActive;
        accessibility.Start();
        if (made && accessibility.Bridge is null)
        {
            accessibility.Bridge = HeadlessApp.MakeBridge?.Invoke(accessibility);
        }

        accessibility.Update();
        return accessibility;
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
    internal WindowControlArea? WindowControlAt(float x, float y)
    {
        VerifyOpen();
        if (_window.TitleBar != TitleBarKind.Custom)
        {
            return null;
        }

        float scale = _app.Options.Scale;
        return _core.HitTestWindowControl((int)MathF.Floor(x * scale), (int)MathF.Floor(y * scale));
    }

    /// <summary>
    /// Maximizes the window or restores it, as the OS does (design §6.0.2, "ヘッドレス"): <see cref="WindowControls.IsMaximized"/>
    /// changes when the value differs; then the work that queued runs. It is not maximized at the start.
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    internal void SetMaximized(bool maximized)
    {
        VerifyOpen();
        _window.SetMaximized(maximized);
        _ = _app.DrainQueue();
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
        VerifyOpen();
        _window.SetNormalSize(new Size(width, height));
        _ = _app.DrainQueue();
    }

    /// <summary>
    /// Gives the core and the renderer the window's new size.
    /// </summary>
    /// <param name="size">The size, in logical pixels.</param>
    internal void SizeTo(Size size)
    {
        float scale = _app.Options.Scale;
        _renderer?.Resize((int)MathF.Ceiling(size.Width * scale), (int)MathF.Ceiling(size.Height * scale));
        _core.Resize(size, scale);
    }

    /// <summary>
    /// Returns the center of a node's box in the window's physical pixels (<see cref="TreeSearch.CenterOf"/>).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The point.</returns>
    internal (int X, int Y) CenterOf(Element element)
    {
        VerifyOpen();
        UiTree tree = element.TreeOrThrow();
        if (!element.IsIn(_core.UiWindow))
        {
            throw new ArgumentException("The node is not in this app's tree.", nameof(element));
        }

        return TreeSearch.CenterOf(tree, element.Node, _app.Options.Scale);
    }

    /// <summary>
    /// Reads back the frame drawn last, after the pictures that the app's windows wait for are decoded and drawn
    /// (<see cref="HeadlessApp.WaitForPictures"/>).
    /// </summary>
    /// <param name="width">Its width, in physical pixels.</param>
    /// <param name="height">Its height.</param>
    /// <returns>Its colors.</returns>
    /// <exception cref="InvalidOperationException">The app has no renderer, or a picture's decode did not end in time.</exception>
    internal Color[] Capture(out int width, out int height)
    {
        VerifyOpen();
        if (_renderer is null)
        {
            throw new InvalidOperationException(
                "The app draws no pixels: give HeadlessOptions.Renderer a renderer, such as XylemUI.Testing.D3D11's WARP renderer."
            );
        }

        _app.WaitForPictures();
        return _renderer.Capture(out width, out height);
    }

    /// <summary>
    /// Gets the window's core.
    /// </summary>
    internal WindowCore Core => _core;

    /// <summary>
    /// Gets the window's virtual clock, the app's.
    /// </summary>
    internal TestTime Time => _app.Time;

    /// <summary>
    /// Runs the root function and the first frame, and shows the window.
    /// </summary>
    /// <param name="root">The root function.</param>
    /// <param name="scopeName">The owner the root scope is tracked under.</param>
    /// <param name="options">The window.</param>
    internal void Mount(Func<Element> root, string scopeName, WindowOptions options)
    {
        // The size is the logical one, given as it is: no rounding. The wrapper is the headless options' alone: the one an
        // app's assembly set for its desktop windows (WindowRoot) stays in the test process and is not read (design §13.2).
        _core.Mount(
            root,
            _core.Tool is { } tool ? tool.Wrapper : _app.Options.RootWrapper,
            _app.Settings.Appearance,
            scopeName,
            _window.Size,
            _app.Options.Scale
        );
        _core.AfterFirstFrame(() =>
        {
            _window.RootMounted();
            _window.Show();
        });
    }

    /// <summary>
    /// Gets a value indicating whether the window takes input: the owner of an open modal window does not.
    /// </summary>
    internal bool TakesInput => _window.IsEnabled;

    /// <summary>
    /// Gets a value indicating whether the window is minimized, or hidden with a minimized owner.
    /// </summary>
    internal bool IsHidden => _window.IsHidden;

    /// <summary>
    /// Returns whether the window is on the screen at a point.
    /// </summary>
    /// <param name="screenPoint">The point, in physical pixels of the screen.</param>
    /// <returns>Whether it is.</returns>
    internal bool Covers(Vector2 screenPoint) => _window.Covers(screenPoint);

    /// <summary>
    /// Puts the window in front of the others, as the OS does with a window that is pressed.
    /// </summary>
    internal void Raise() => _app.Raise(this);

    /// <summary>
    /// Takes that the OS gave the window another owner: it is hidden with that one.
    /// </summary>
    /// <param name="owner">The owner.</param>
    internal void TakeOwner(HeadlessWindow owner)
    {
        Owner = owner;
        UpdateVisible();
    }

    /// <summary>
    /// Runs or stops the frames of the window and of the windows it owns, after one was minimized or came back.
    /// </summary>
    internal void UpdateVisible()
    {
        _window.UpdateVisible();
        foreach (HeadlessWindow owned in _app.Windows)
        {
            if (owned.Owner == this)
            {
                owned.UpdateVisible();
            }
        }
    }

    /// <summary>
    /// Runs the frame the window asked for, if there is one.
    /// </summary>
    internal void RunPendingFrame() => _scheduler.Run();

    /// <summary>
    /// Tells the window that the OS made it active or inactive.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    internal void TellActive(bool active) => _window.TellActive(active);

    /// <summary>
    /// Takes the window out of the app's list: its core told the OS's window that it closes.
    /// </summary>
    internal void Closing() => _app.RemoveWindow(this);

    /// <summary>
    /// Tells the app that the OS's window is gone.
    /// </summary>
    internal void Gone() => _app.WindowGone(this);

    /// <summary>
    /// Activates the window (<see cref="IPlatformWindow.Activate"/>).
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    internal void SetActiveNow(bool active) => _app.SetActiveWindow(this, active);

    /// <summary>
    /// Gives the activation to the next window, after the window was minimized.
    /// </summary>
    internal void ActivateNext() => _app.ActivateNext(this);

    /// <summary>
    /// Queues work on the UI thread.
    /// </summary>
    /// <param name="action">The work.</param>
    internal void Post(Action action) => _app.Post(action);

    /// <summary>
    /// Runs what is queued on the UI thread.
    /// </summary>
    /// <returns>Whether something was.</returns>
    internal bool DrainQueue() => _app.DrainQueue();

    /// <summary>
    /// Throws when the window closed or the app was disposed, or on another thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The window closed, or the calling thread is not the UI thread.</exception>
    internal void VerifyOpen()
    {
        _app.VerifyRunning();
        if (_window.IsDetached)
        {
            throw new InvalidOperationException("The window has closed.");
        }
    }

    /// <summary>
    /// Frees the atlas, the renderer, and what it made; the core, which draws with them, is disposed before.
    /// </summary>
    internal void FreeRenderer()
    {
        _atlas?.Dispose();
        (_rasterizer as IDisposable)?.Dispose();
        _renderer?.Dispose();
    }

    // A window that closed keeps its renderer until the app ends, and draws no more.
    private void TargetLost()
    {
        if (!_core.IsClosed)
        {
            _core.Frames.TargetLost();
        }
    }

    private void TargetRecreated()
    {
        if (!_core.IsClosed)
        {
            _core.Frames.TargetRecreated();
        }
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
}
