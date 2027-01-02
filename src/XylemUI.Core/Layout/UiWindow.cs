using System.Runtime.InteropServices;

namespace XylemUI;

/// <summary>
/// What a window holds once, however many nodes it shows: its root, the work its next frame owes, its focus, its popups, its images,
/// its animations, its scale, its input method, its accessibility tree, and its title (design §2.7, "窓をまたぐ移動").
/// </summary>
/// <remarks>
/// It belongs to the UI thread. What is kept by node (<see cref="UiTree.Nodes"/> and the tables beside it), the text tools, and the OS's
/// settings are the tree's.
/// </remarks>
internal sealed class UiWindow
{
    private readonly UiTree _tree;

    // Whether the access keys are underlined (design §13.1); _altCues and _menuCues below say why.
    private readonly Signal<bool> _accessKeyCues = Signal.Create(false);

    private List<LayoutRequest> _layoutRoots = [];
    private List<LayoutRequest> _layoutRootsSpare = [];
    private List<NodeHandle> _paintUpdates = [];
    private List<NodeHandle> _paintUpdatesSpare = [];
    private bool _frameRequested;

    // The virtualized lists with new items for assistive technology to read after the next layout (NoteUnread); made with the first.
    private List<IVirtualHost>? _unread;

    // Why the access keys are underlined: Alt went down, or menus opened from the keys are open.
    private bool _altCues;
    private int _menuCues;

    /// <summary>
    /// Initializes a new instance of the <see cref="UiWindow"/> class.
    /// </summary>
    /// <param name="tree">The tree its nodes are in.</param>
    public UiWindow(UiTree tree)
    {
        _tree = tree;
        Number = tree.AddWindow(this);
        Rows = new WindowRows(this);
        Focus = new FocusManager(this);
        Actions = new ActionDispatch(tree);
        Animations = new AnimationClock(this);
        Popups = new OverlayPopupHost(this);
        CachedImages = new WindowImageCache(Images, this);
    }

    /// <summary>
    /// Gets the tree the window's nodes are in.
    /// </summary>
    public UiTree Tree => _tree;

    /// <summary>
    /// Gets the window's number in the tree, which its nodes keep (<see cref="DirtyState.Window"/>).
    /// </summary>
    public ushort Number { get; }

    /// <summary>
    /// Gets what a frame of the window goes through after its layout.
    /// </summary>
    internal WindowRows Rows { get; }

    /// <summary>
    /// Gets a value indicating whether the window is neither hidden nor minimized (<see cref="SetVisible"/>).
    /// </summary>
    internal bool IsVisible { get; private set; } = true;

    /// <summary>
    /// Gets or sets the core of the window; <see langword="null"/> for a tree without one.
    /// </summary>
    internal WindowCore? Core { get; set; }

    /// <summary>
    /// Gets or sets the root: the node the window's size is given to (<see cref="Invalidation.NotifyWindowResized(UiWindow, NodeHandle, Size)"/>); none before.
    /// </summary>
    public NodeHandle Root { get; set; }

    /// <summary>
    /// Gets or sets the window's own root, which every route of a key or an action ends at, known before the root function runs, when
    /// <see cref="Root"/> is not set yet; none for a tree without a window. A part of the whole window handles its action there
    /// wherever the focus is: the command palette's <c>palette::Toggle</c> (design §13.1, "The command palette").
    /// </summary>
    internal NodeHandle WindowRoot { get; set; }

    /// <summary>
    /// Gets or sets the node a key and an action are routed from while no node has the focus, when it is alive; the root
    /// otherwise. A window sets it to the node its root function returned, a child of the window's own root or, under a theme's
    /// wrapper, of the wrapper's nodes: a handler the app adds to its root is then on the route with no focus, before the wrapper's
    /// (design §7, "Shortcuts and actions"; design §7.2, "配る経路").
    /// </summary>
    internal NodeHandle KeyRoot
    {
        get;
        set
        {
            field = value;

            // The route with no focus starts from another node now.
            Actions.AvailabilityChanged();
        }
    }

    /// <summary>
    /// Gets or sets the keymap the keys of the tree's window are looked up in (design §7, "Shortcuts and actions"): the app's,
    /// unless a test gives the window its own.
    /// </summary>
    internal Keymap Keymap
    {
        get;
        set
        {
            field = value;

            // The rows a reader found are another keymap's now.
            Actions.AvailabilityChanged();
        }
    } = Keymap.Default;

    /// <summary>
    /// Gets or sets the window's title, the name of the accessibility tree's root.
    /// </summary>
    internal string? Title { get; set; }

    /// <summary>
    /// Gets or sets the window's scale, from logical to physical pixels, which the window's frames set at each resize; 1 before. A
    /// scroll bar's step on a snapping container reads it for the snap's slack of one physical pixel (design §3.4.1, "スナップ"), and
    /// the layout gives borders and lines whole physical pixels by it (row W3, design §6.1.1): another scale marks each node that has
    /// one for layout, since the logical size alone may stay the same on a move to another monitor.
    /// </summary>
    internal float Scale
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            for (int i = 0; i < _tree.Nodes.SlotCount; i++)
            {
                if (!_tree.Nodes.TryGetHandleAt(i, out NodeHandle node))
                {
                    continue;
                }

                // Written again as the app wrote it: the setter lays the values the developer tools try over it.
                ref readonly LayoutStyle shown = ref _tree.Nodes.GetRef(node).Layout.Style;
                if (shown.IsLine || shown.HasBorder)
                {
                    _tree.SetStyle(node, _tree.WrittenStyleOf(node));
                }
            }
        }
    } = 1;

    /// <summary>
    /// Gets or sets the clock of the tree's window, which its frames read and a text field's caret blinks by (design §4.9, "The
    /// caret"): the window's frames set theirs; <see cref="TimeProvider.System"/> before.
    /// </summary>
    internal TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets the OS's input method (design §4.7); <see langword="null"/> for a tree no host gave one (<see cref="SetTextInput"/>),
    /// where a text field takes the committed text of <see cref="TextInputEvent"/> alone (§4.9, "Before the IME").
    /// </summary>
    internal ITextInputPlatform? TextInput { get; private set; }

    /// <summary>
    /// Gets or sets the scope the effects that shape the text of the default language again are made in: the window's root
    /// scope (<see cref="WindowLocale.Provide"/>); none for a tree with no window, where they are made in the scope of the text.
    /// </summary>
    internal ScopeHandle LocaleScope { get; set; }

    /// <summary>
    /// Gets the focus of the tree's window (design §7, "Keys and the focus").
    /// </summary>
    internal FocusManager Focus { get; }

    /// <summary>
    /// Gets the dispatch of the tree's actions (design §7, "Shortcuts and actions").
    /// </summary>
    internal ActionDispatch Actions { get; }

    /// <summary>
    /// Gets the popups open over the tree's window (design §7.3).
    /// </summary>
    internal OverlayPopupHost Popups { get; }

    /// <summary>
    /// Gets the animations of the tree's window that are running (design §2.14, "The frame clock").
    /// </summary>
    internal AnimationClock Animations { get; }

    /// <summary>
    /// Gets the images of the tree's window, which its display lists draw (design §5.0.4, "Owner and lifetime").
    /// </summary>
    internal TextureCache Images { get; } = new();

    /// <summary>
    /// Gets the cache of the images the tree's image elements decoded (design §5.0.4, "Cache"), which adds to and releases from
    /// <see cref="Images"/>.
    /// </summary>
    internal WindowImageCache CachedImages { get; }

    /// <summary>
    /// Gets what draws pictures of the tree's subtrees while the window's frames run (<see cref="ISubtreePictures"/>): the tab
    /// overviews that are open. Empty in an app that shows none.
    /// </summary>
    internal List<ISubtreePictures> Pictures { get; } = [];

    /// <summary>
    /// Gets a value indicating whether a popup closed since the last frame took it (<see cref="TakePopupsChanged"/>): the window's
    /// display list is drawn again without the popup's.
    /// </summary>
    internal bool PopupsChanged { get; private set; }

    /// <summary>
    /// Gets the dirty boundaries (or the root) to lay out from, with the source of their constraints.
    /// </summary>
    internal List<LayoutRequest> LayoutRoots => _layoutRoots;

    /// <summary>
    /// Gets or sets how many layout requests were made or updated since the tree was made: a change, a resize, or a list's new rows.
    /// A request put back after its layout threw does not count. A frame compares it before and after it writes what the layout gave
    /// the nodes, to know whether an effect changed the tree (design §3.4.1, "layout が出す値を Signal に書く時").
    /// </summary>
    internal int LayoutRequestsMade { get; set; }

    /// <summary>
    /// Gets the nodes whose change needs paint, hit testing, or semantics but no layout. A frame of <see cref="WindowFrames"/>
    /// takes them (<see cref="TakePaintUpdates"/>), clears their marks, and draws the tree again.
    /// </summary>
    internal List<NodeHandle> PaintUpdates => _paintUpdates;

    /// <summary>
    /// Gets the requests whose layout threw, which <see cref="RestoreDeferredRequests"/> puts back after the pass.
    /// </summary>
    internal List<LayoutRequest> DeferredRequests { get; } = [];

    /// <summary>
    /// Gets what the parents read from the leaves whose content changed since their last layout (row L5), one per leaf.
    /// </summary>
    internal List<ContentSnapshot> ContentSnapshots { get; } = [];

    /// <summary>
    /// Gets or sets what the tree calls when work is first queued after <see cref="ClearFrameRequest"/>: a layout request or a
    /// paint update (design §5.0, "The draw stage and the frame drive"). <see cref="WindowFrames"/> asks for a frame with it.
    /// </summary>
    internal Action? FrameNeeded { get; set; }

    /// <summary>
    /// Gets or sets what answers whether the pointer's capture or a drag's source is a node or one of its descendants: the window's
    /// input, which a virtualized list asks before it takes a row out (design §3.4, "The rows that leave the range").
    /// </summary>
    internal Func<NodeHandle, bool>? HoldsPointer { get; set; }

    /// <summary>
    /// Gets or sets what a native view calls when its own cursor (<see cref="INativeView.Cursor"/>) changes: the window's input, which shows it
    /// at once while the pointer is over the view.
    /// </summary>
    internal Action? NativeCursorChanged { get; set; }

    /// <summary>
    /// Gets or sets what a native view asks about a key it got, before it uses the key, as WebView2 does in <c>AcceleratorKeyPressed</c>
    /// (design §5.0.6, "フォーカスとキー"): the window's input, which returns whether the app took the key.
    /// </summary>
    internal Func<KeyInput, bool>? NativeViewKey { get; set; }

    /// <summary>
    /// Gets or sets what gives the OS's keyboard focus to the window itself, when the focus leaves a native view: the platform's window;
    /// <see langword="null"/> without one.
    /// </summary>
    internal Action? TakeKeyboard { get; set; }

    // The nodes given a native view; some may be gone, or have none since. Null for a window that never had one, or is closing.
    private List<NodeHandle>? _nativeViews;

    /// <summary>
    /// Gets or sets what takes back the press on a node or one of its descendants, so that its release makes no click: the window's
    /// input, which a row that takes another item asks (design §3.4, "行を使い回す列").
    /// </summary>
    internal Action<NodeHandle>? ForgetPress { get; set; }

    /// <summary>
    /// Gets or sets what takes the capture from the pointers captured by a node or one of its descendants: the window's input, which a
    /// movable content that is shown nowhere asks (design §2.7, "移せる中身").
    /// </summary>
    internal Action<NodeHandle>? LosePointer { get; set; }

    /// <summary>
    /// Gets or sets the node a key holds pressed (<see cref="UiTree.PressByKey"/>), or none: the end of a pointer's press leaves it pressed (design
    /// §13.1, "RepeatButton", Issue #1183).
    /// </summary>
    internal NodeHandle PressedByKey { get; set; }

    /// <summary>
    /// Gets the nodes marked as the window's minimize, maximize, and close buttons, in the order they were marked; some may be gone or
    /// marked otherwise since. <see langword="null"/> for a tree that never had one.
    /// </summary>
    internal List<NodeHandle>? WindowButtons { get; private set; }

    /// <summary>
    /// Gets or sets what the window's access key, Alt and a letter or a digit that no handler stopped, does (design §13.1, "The
    /// window's access keys"): the primitives set it, given the window's input, the letter, and the key's time, and it returns whether
    /// the key did something.
    /// </summary>
    internal Func<WindowInput, char, TimeSpan, bool>? AccessKeys { get; set; }

    /// <summary>
    /// Gets or sets what Alt alone and F10 do (design §13.1, "The menu bar"), after no handler stopped them: the primitives set it,
    /// given the window's input and the key, and it returns whether the key did something.
    /// </summary>
    internal Func<WindowInput, MenuBarKey, bool>? MenuBarKeys { get; set; }

    /// <summary>
    /// Gets whether the access keys are underlined now (design §13.1, "Access keys"): always with Windows' setting on, else after
    /// Alt went down or while a menu opened from the keys is open, until a pointer's press.
    /// </summary>
    internal IReadOnlySignal<bool> AccessKeyCues => _accessKeyCues;

    /// <summary>
    /// Gets the accessibility tree, or <see langword="null"/> while nothing has read <see cref="Accessibility"/>, which makes it.
    /// </summary>
    internal AccessibilityTree? MadeAccessibility { get; private set; }

    /// <summary>
    /// Gets the accessibility tree, made when assistive technology first asks for it (design §4.4.1).
    /// </summary>
    internal AccessibilityTree Accessibility => MadeAccessibility ??= new AccessibilityTree(this);

    /// <summary>
    /// Gets a value indicating whether the accessibility tree's object is made: <see cref="Accessibility"/> makes it when read.
    /// </summary>
    internal bool HasAccessibilityTree => MadeAccessibility is not null;

    /// <summary>
    /// Gets a value indicating whether the accessibility tree was made, so that a change marks its node for it.
    /// </summary>
    internal bool AccessibilityActive => MadeAccessibility?.IsActive == true;

    /// <summary>
    /// Gives the tree the OS's input method, or takes it away: the one before loses the focused node's client, and the new one
    /// gets it.
    /// </summary>
    /// <param name="platform">The input method; <see langword="null"/> for none.</param>
    internal void SetTextInput(ITextInputPlatform? platform)
    {
        Focus.DetachTextInput();
        TextInput = platform;
        Focus.SyncTextInput();
    }

    /// <summary>
    /// Returns the accessible text of a node (<see cref="AccessibilityTree.TextOf"/>), without making the tree for it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The text; empty for a node with none.</returns>
    internal string AccessibleTextOf(NodeHandle node) => (MadeAccessibility ?? new AccessibilityTree(this)).TextOf(node);

    /// <summary>
    /// Returns the name a node has in the accessibility tree, without making the tree for it: the name its information gives, or its
    /// text (<see cref="AccessibleTextOf"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The name; empty for a node with none.</returns>
    internal string AccessibleNameOf(NodeHandle node) => (MadeAccessibility ?? new AccessibilityTree(this)).NameIn(node);

    /// <summary>
    /// Notes a virtualized list whose new items assistive technology is to read after the next frame's layout
    /// (<see cref="IVirtualHost.ReadNewItems"/>), and asks for that frame.
    /// </summary>
    /// <param name="list">The list.</param>
    internal void NoteUnread(IVirtualHost list)
    {
        if (!(_unread ??= []).Contains(list))
        {
            _unread.Add(list);
        }

        NoteWork();
    }

    /// <summary>
    /// Has the lists noted read their new items. Those noted while it runs wait for the next frame.
    /// </summary>
    internal void ReadNewItems()
    {
        for (int count = _unread?.Count ?? 0; count > 0; count--)
        {
            IVirtualHost list = _unread![0];
            _unread.RemoveAt(0);
            list.ReadNewItems();
        }
    }

    /// <summary>
    /// Runs the accessibility stage of a frame (<see cref="AccessibilityTree.Update"/>) when the tree is made; a window nobody reads
    /// makes nothing.
    /// </summary>
    internal void UpdateAccessibility() => MadeAccessibility?.Update();

    /// <summary>
    /// Forgets the accessibility tree, so that a change marks nothing for it again; the next that asks makes a new one. The one that
    /// made it for itself calls this once it has read it. A tree that a Platform has taken stays.
    /// </summary>
    internal void DropAccessibility()
    {
        if (MadeAccessibility is { Bridge: null } made)
        {
            made.Stop();
            MadeAccessibility = null;
        }
    }

    /// <summary>
    /// Calls <see cref="FrameNeeded"/> once since the last <see cref="ClearFrameRequest"/>: work was queued.
    /// </summary>
    internal void NoteWork()
    {
        if (!_frameRequested)
        {
            _frameRequested = true;
            FrameNeeded?.Invoke();
        }
    }

    /// <summary>
    /// Forgets that a frame was asked for, at the start of one: work queued after it asks for the next.
    /// </summary>
    internal void ClearFrameRequest() => _frameRequested = false;

    /// <summary>
    /// Takes the paint updates for one frame and leaves an empty list in their place, so that a node marked while the frame is drawn
    /// goes into the next one. The returned list is cleared and handed back by the next call.
    /// </summary>
    /// <returns>The paint updates of this frame.</returns>
    internal List<NodeHandle> TakePaintUpdates()
    {
        (_paintUpdates, _paintUpdatesSpare) = (_paintUpdatesSpare, _paintUpdates);
        _paintUpdates.Clear();
        return _paintUpdatesSpare;
    }

    /// <summary>
    /// Returns the index of the content snapshot of <paramref name="node"/> in <see cref="ContentSnapshots"/>, or -1.
    /// </summary>
    /// <param name="node">A live node of the window.</param>
    /// <returns>The index, or -1.</returns>
    internal int FindContentSnapshot(NodeHandle node) => _tree.Nodes.GetRef(node).Layout.ContentSnapshotSlot - 1;

    /// <summary>
    /// Records what the parent read from a leaf whose content changed.
    /// </summary>
    /// <param name="snapshot">The snapshot; its node has none yet.</param>
    internal void AddContentSnapshot(in ContentSnapshot snapshot)
    {
        ContentSnapshots.Add(snapshot);
        _tree.Nodes.GetRef(snapshot.Node).Layout.ContentSnapshotSlot = ContentSnapshots.Count;
    }

    /// <summary>
    /// Removes a content snapshot; the last one takes its place.
    /// </summary>
    /// <param name="index">The index from <see cref="FindContentSnapshot"/>.</param>
    internal void RemoveContentSnapshotAt(int index)
    {
        int last = ContentSnapshots.Count - 1;
        _tree.Nodes.GetRef(ContentSnapshots[index].Node).Layout.ContentSnapshotSlot = 0;
        if (index != last)
        {
            ContentSnapshots[index] = ContentSnapshots[last];
            _tree.Nodes.GetRef(ContentSnapshots[index].Node).Layout.ContentSnapshotSlot = index + 1;
        }

        ContentSnapshots.RemoveAt(last);
    }

    /// <summary>
    /// Drops what the queues hold for nodes that were freed.
    /// </summary>
    internal void DropDeadWork()
    {
        DropDead(_layoutRoots);
        DropDead(DeferredRequests);
        for (int i = ContentSnapshots.Count - 1; i >= 0; i--)
        {
            if (!_tree.Nodes.IsAlive(ContentSnapshots[i].Node))
            {
                int last = ContentSnapshots.Count - 1;
                if (i != last)
                {
                    ContentSnapshots[i] = ContentSnapshots[last];
                    _tree.Nodes.GetRef(ContentSnapshots[i].Node).Layout.ContentSnapshotSlot = i + 1;
                }

                ContentSnapshots.RemoveAt(last);
            }
        }
    }

    /// <summary>
    /// Tells the surfaces the window shows whether it is neither hidden nor minimized (design §5.0.5, "窓が見えているか").
    /// </summary>
    /// <param name="visible">Whether it is.</param>
    internal void SetVisible(bool visible)
    {
        if (visible == IsVisible)
        {
            return;
        }

        IsVisible = visible;
        if (Rows.Surfaces.Count == 0)
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            foreach (ExternalSurfaceBlock view in Rows.Surfaces)
            {
                view.Surface.PublishShown();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Takes a node of another window of the tree with the work that waits for it: its layout request, its paint update, and its content
    /// snapshot wait for this window's next frame. What the other window's queues still hold for the node, its frame passes over.
    /// </summary>
    /// <param name="handle">The node.</param>
    /// <param name="node">The same node.</param>
    internal void TakeNode(NodeHandle handle, ref UiNode node)
    {
        UiWindow before = _tree.WindowOf(in node);
        node.Dirty.Window = Number;
        if (node.Dirty.HasWindowRows)
        {
            Rows.Take(before.Rows, handle, node.Text);
        }

        if (before.MadeAccessibility is { IsActive: true, HiddenCount: > 0 } hidden)
        {
            hidden.ForgetHidden(handle);
        }

        int snapshot = node.Layout.ContentSnapshotSlot - 1;
        if (snapshot >= 0)
        {
            ContentSnapshot kept = before.ContentSnapshots[snapshot];
            before.RemoveContentSnapshotAt(snapshot);
            AddContentSnapshot(in kept);
        }

        if (node.Dirty.LayoutQueued)
        {
            // A window's size, the one constraint a request brings itself, is given to a root, which is not moved.
            _layoutRoots.Add(new LayoutRequest { Node = handle, Reason = LayoutReason.IntrinsicSizeChanged });
            NoteWork();
        }

        if ((node.Dirty.SelfDirty & ~DirtyFlags.Layout) != 0)
        {
            _paintUpdates.Add(handle);
            NoteWork();
        }
    }

    /// <summary>
    /// Keeps a request whose layout threw, to put back after the pass (<see cref="RestoreDeferredRequests"/>).
    /// </summary>
    /// <param name="request">The request whose layout threw.</param>
    internal void DeferRequest(LayoutRequest request) => DeferredRequests.Add(request);

    /// <summary>
    /// Puts the requests whose layout threw back into the layout roots, for the next pass.
    /// </summary>
    internal void RestoreDeferredRequests()
    {
        foreach (LayoutRequest request in CollectionsMarshal.AsSpan(DeferredRequests))
        {
            Invalidation.RestoreRequest(_tree, request);
        }

        DeferredRequests.Clear();
    }

    /// <summary>
    /// Takes the current layout roots for one cycle of the worklist and leaves an empty list in their place, so that requests
    /// made during the cycle wait for the next one. The returned list is cleared and handed back by the next call.
    /// </summary>
    /// <returns>The layout roots of this cycle.</returns>
    internal List<LayoutRequest> TakeLayoutRoots()
    {
        (_layoutRoots, _layoutRootsSpare) = (_layoutRootsSpare, _layoutRoots);

        // The requests taken are no longer in the layout roots: a node marked during the cycle is requested again (Issue #1558).
        // One of a node that another window took since is that window's (TakeNode).
        int kept = 0;
        Span<LayoutRequest> taken = CollectionsMarshal.AsSpan(_layoutRootsSpare);
        for (int i = 0; i < taken.Length; i++)
        {
            NodeHandle node = taken[i].Node;
            if (_tree.Nodes.IsAlive(node))
            {
                ref DirtyState dirty = ref _tree.Nodes.GetRef(node).Dirty;
                if (dirty.Window != Number)
                {
                    continue;
                }

                dirty.LayoutQueued = false;
            }

            if (kept != i)
            {
                taken[kept] = taken[i];
            }

            kept++;
        }

        if (kept != taken.Length)
        {
            CollectionsMarshal.SetCount(_layoutRootsSpare, kept);
        }

        return _layoutRootsSpare;
    }

    /// <summary>
    /// Has the next frame build the window's list again (<see cref="MarkRootsToBuild"/>), and tells the developer tools that all of
    /// the window is drawn again (design §12.6, "描き直した理由"). A screenshot of the tools has it built without telling.
    /// </summary>
    internal void RebuildWindow()
    {
        if (ChangeLog.Current is { } log && DevToolsSupport.IsSupported && _tree.Nodes.IsAlive(WindowRoot))
        {
            log.Add(_tree, WindowRoot, ChangeLog.WindowChange);
        }

        MarkRootsToBuild();
    }

    /// <summary>
    /// Records that the next frame builds the window's list again: a render root went away, or a popup's list alone was built and
    /// the glyph atlas refused glyphs (design §7.3, "Display lists").
    /// </summary>
    internal void MarkRootsToBuild()
    {
        PopupsChanged = true;
        NoteWork();
    }

    /// <summary>
    /// Returns whether a render root went away since the last call, and clears it.
    /// </summary>
    /// <returns>Whether one went away.</returns>
    internal bool TakePopupsChanged()
    {
        bool changed = PopupsChanged;
        PopupsChanged = false;
        return changed;
    }

    /// <summary>
    /// Shows the access keys after Alt went down, until a pointer's press.
    /// </summary>
    internal void ShowAccessKeyCues()
    {
        _altCues = true;
        UpdateAccessKeyCues();
    }

    /// <summary>
    /// Shows the access keys while a menu opened from the keys is open: each call is matched by <see cref="ReleaseMenuCues"/> when
    /// the menu closes.
    /// </summary>
    internal void HoldMenuCues()
    {
        _menuCues++;
        UpdateAccessKeyCues();
    }

    /// <summary>
    /// Ends what <see cref="HoldMenuCues"/> began, for a menu that closed.
    /// </summary>
    internal void ReleaseMenuCues()
    {
        _menuCues = Math.Max(0, _menuCues - 1);
        UpdateAccessKeyCues();
    }

    /// <summary>
    /// Hides the access keys a pointer's press hides: those that Alt and the menus showed, not the setting's.
    /// </summary>
    internal void HideAccessKeyCues()
    {
        if (_altCues || _menuCues > 0)
        {
            _altCues = false;
            _menuCues = 0;
            UpdateAccessKeyCues();
        }
    }

    /// <summary>
    /// Shows or hides the access keys as <see cref="AccessKeyCues"/> says, after what it reads changed.
    /// </summary>
    internal void UpdateAccessKeyCues()
    {
        bool shown = _tree.TextEditing.KeyboardCues || _altCues || _menuCues > 0;
        if (_accessKeyCues.Peek() != shown)
        {
            _accessKeyCues.Set(shown);
        }
    }

    /// <summary>
    /// Notes a button of the window, and lets go of those that are gone: a title bar made again and again keeps no more than its own.
    /// </summary>
    /// <param name="node">The button's node.</param>
    internal void NoteWindowButton(NodeHandle node)
    {
        WindowButtons ??= [];
        for (int i = WindowButtons.Count - 1; i >= 0; i--)
        {
            if (!_tree.Nodes.IsAlive(WindowButtons[i]) || WindowButtons[i] == node)
            {
                WindowButtons.RemoveAt(i);
            }
        }

        WindowButtons.Add(node);
    }

    /// <summary>
    /// Keeps a node that was given a native view, for <see cref="CloseNativeViews"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void NoteNativeView(NodeHandle node)
    {
        _nativeViews ??= [];
        _ = _nativeViews.RemoveAll(other => other == node || !_tree.Nodes.IsAlive(other));
        _nativeViews.Add(node);
    }

    /// <summary>
    /// Tells the native views that the OS's window is about to be destroyed (<see cref="INativeView.WindowClosing"/>, design §5.0.6, decision
    /// 12). Each is told once; one that throws does not keep it from the others.
    /// </summary>
    internal void CloseNativeViews()
    {
        List<NodeHandle>? nodes = _nativeViews;
        _nativeViews = null;
        if (nodes is null)
        {
            return;
        }

        foreach (NodeHandle node in nodes)
        {
            try
            {
                if (_tree.Nodes.IsAlive(node))
                {
                    _tree.Nodes.GetRef(node).Input?.NativeView?.WindowClosing();
                }
            }
            catch (Exception exception)
            {
                ErrorReporting.Report(exception, ExceptionSource.Window);
            }
        }
    }

    private void DropDead(List<LayoutRequest> requests)
    {
        int kept = 0;
        for (int i = 0; i < requests.Count; i++)
        {
            if (_tree.Nodes.IsAlive(requests[i].Node))
            {
                requests[kept++] = requests[i];
            }
        }

        requests.RemoveRange(kept, requests.Count - kept);
    }
}
