using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The UI tree of an app, whose windows are roots of it (design §2.7, "アプリで 1 つの木"): the nodes in an arena, and what is kept by
/// node (design §2.4.1, §2.5). What a window holds once, with the work its next frame owes, is in <see cref="UiWindow"/>.
/// </summary>
/// <remarks>
/// It belongs to the UI thread. Structure changes go through these methods, so that versions and dirty flags stay right.
/// </remarks>
internal sealed partial class UiTree
{
    private readonly Comparison<LayoutRequest> _shallowestFirst;

    // The measurement caches, by the node's slot index: apart from the nodes, so that reading a node does not load them.
    private MeasureCache[] _measures = new MeasureCache[256];
    private OverflowMemo[] _overflows = new OverflowMemo[256];

    // The windows whose nodes the tree holds, by number (DirtyState.Window); null for a number that is free.
    private UiWindow?[] _windows = [];

    // The line of the app that made each node, by its slot; null when no lines are kept, as without the developer tools.
    private ChangePlace?[]? _madeAt;

    // Whether a call in the app returned the node, by its slot, as _madeAt.
    private bool[] _madeByApp = [];

    // The values the developer tools try on the nodes; null until the first.
    private TriedStyles? _tried;

    /// <summary>
    /// Initializes a new instance of the <see cref="UiTree"/> class.
    /// </summary>
    /// <param name="text">
    /// The text tools of the UI thread, which its text leaves are measured with (design §3.2, "Text leaves"); <see langword="null"/>
    /// for a tree without text leaves.
    /// </param>
    public UiTree(TextContext? text = null)
    {
        _shallowestFirst = CompareDepth;
        Text = text;
        if (text is not null)
        {
            AppFonts.Track(this);
        }

        if (CreationPlaces.IsActive)
        {
            _madeAt = [];
        }
    }

    /// <summary>
    /// Gets the first window of the tree, made here when it has none: that of a tree that belongs to no app, as the tests and the
    /// benchmarks make. Code of the framework asks for a node's window (<see cref="WindowOf(NodeHandle)"/>), or for the one that is
    /// current where it has no node (<see cref="CurrentWindow"/>).
    /// </summary>
    internal UiWindow MainWindow => _windows.Length == 0 ? new UiWindow(this) : WindowAt(0);

    /// <summary>
    /// Gets the window whose parts are made now (<see cref="UiWindow.Current"/>), which new nodes belong to; in a tree that is not the
    /// current one, <see cref="MainWindow"/>. An app's tree with no current window is a bug: another window than the right one would get
    /// the node, and debug builds stop there.
    /// </summary>
    internal UiWindow CurrentWindow
    {
        get
        {
            if (UiWindow.Current is { } window && window.Tree == this)
            {
                return window;
            }

            VerifyNoApp();
            return MainWindow;
        }
    }

    /// <summary>
    /// Gets or sets what a window's access key, Alt and a letter or a digit that no handler stopped, does (design §13.1, "The
    /// window's access keys"): the primitives set it, given the window's input, the letter, and the key's time, and it returns whether
    /// the key did something.
    /// </summary>
    internal Func<WindowInput, char, TimeSpan, bool>? AccessKeys { get; set; }

    /// <summary>
    /// Gets or sets the scale of the window whose nodes are laid out or given a style now, by which borders and lines get whole
    /// physical pixels (row W3, design §6.1.1): what lays out, measures, or sets a style writes it first, so that no node of a pass
    /// asks for its window.
    /// </summary>
    internal float LayoutScale { get; set; } = 1;

    /// <summary>
    /// Gets how many numbers the windows of the tree take, those that are free among them.
    /// </summary>
    internal int WindowNumbers => _windows.Length;

    /// <summary>
    /// Returns the window a node is in: the one of the root above it, or, for a node with no root above, the one it was in last, at
    /// first the one that was current when it was made.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The window, whose queues, focus, and popups a change of the node goes to.</returns>
    internal UiWindow WindowOf(in UiNode node) => _windows[node.Dirty.Window]!;

    /// <inheritdoc cref="WindowOf(in UiNode)"/>
    /// <remarks>
    /// For a node that lives. It has no branch for one that does not (<see cref="WindowOfPart"/>, <see cref="Element.Window"/>): with
    /// one, NativeAOT calls it instead of inlining it, once for each node a layout moves (PR 1 of row RP1, Issue #1897).
    /// </remarks>
    internal UiWindow WindowOf(NodeHandle node) => _windows[Nodes.GetRef(node).Dirty.Window]!;

    [Conditional("DEBUG")]
    private void VerifyNoApp()
    {
        if (Array.Exists(_windows, static window => window?.Core is not null))
        {
            Invariant.Fail("A node of an app was made, or its window asked for, while no window was current.");
        }
    }

    /// <summary>
    /// Returns the window of a control's part, as <see cref="WindowOf(NodeHandle)"/> does; for no node,
    /// <see cref="CurrentWindow"/>: a control's effects run while its parts are made, before its own node is.
    /// </summary>
    /// <remarks>
    /// It stays a call: inlined at the hundreds of places that ask, it made the E2E binary 66 KB larger (PR 1 of row RP1, Issue #1897).
    /// </remarks>
    /// <param name="node">The node, which lives; or none.</param>
    /// <returns>The window.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal UiWindow WindowOfPart(NodeHandle node) => node.IsNone ? CurrentWindow : WindowOf(node);

    /// <summary>
    /// Adds a window whose nodes the tree holds; <see cref="UiWindow"/>'s constructor calls it.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>Its number, which its nodes keep.</returns>
    internal ushort AddWindow(UiWindow window)
    {
        int number = Array.IndexOf(_windows, null);
        if (number < 0)
        {
            number = _windows.Length;
            if (number > ushort.MaxValue)
            {
                Invariant.Fail("A UI tree has more windows than a node's number tells apart.");
            }

            // Exactly as long as the most windows at a time: a tree has few, and one that opens is not on the frame path.
            Array.Resize(ref _windows, number + 1);
        }

        _windows[number] = window;
        return (ushort)number;
    }

    /// <summary>
    /// Takes back the number of a window that closed, once no node has it (<see cref="UiWindow.Release"/>).
    /// </summary>
    /// <param name="window">The window.</param>
    internal void RemoveWindow(UiWindow window) => _windows[window.Number] = null;

    /// <summary>
    /// Returns the window of a number.
    /// </summary>
    /// <param name="number">The number, which a window has.</param>
    /// <returns>The window.</returns>
    internal UiWindow WindowAt(int number)
    {
        UiWindow? window = _windows[number];
        if (window is null)
        {
            Invariant.Fail("A window that closed was asked for by its number.");
        }

        return window;
    }

    /// <summary>
    /// Gets the elements of the main window that show an app's pictures.
    /// </summary>
    internal List<ExternalSurfaceBlock> Surfaces => MainWindow.Rows.Surfaces;

    /// <summary>
    /// Gets the one cache of decoded images of the app, which its windows show (design §5.0.4, "Cache"). An image stays past the window
    /// that showed it, until a limit takes it out or the app ends.
    /// </summary>
    internal AppImageCache CachedImages { get; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the cache's animated images play; <see langword="true"/> unless a test's host turns it
    /// off, where an animated image shows its first frame and keeps no timer (design §5.0.4, "Headless").
    /// </summary>
    internal bool AnimatesImages
    {
        get => CachedImages.Animates;
        set => CachedImages.Animates = value;
    }

    /// <summary>
    /// Gets or sets what measures the layout and the drawing of each node, while a frame of a window that the developer tools measure
    /// runs (<see cref="FrameLog.StartDetails"/>); <see langword="null"/> otherwise. A field of the tree, which each node reads: one
    /// window's frame runs at a time, and it is set only during that.
    /// </summary>
    internal NodeTimes? NodeTimes { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the parts that show today read it again at the next midnight with a timer;
    /// <see langword="true"/> unless a test's host turns it off, where such a part keeps no timer (design §13.1, "The date and time
    /// group", "Today").
    /// </summary>
    internal bool WatchesMidnight { get; set; } = true;

    /// <summary>
    /// Gets the OS's settings text fields draw their caret and selection with (design §4.9).
    /// </summary>
    internal TextEditingSettings TextEditing { get; private set; } = TextEditingSettings.Default;

    /// <summary>
    /// Gets or sets the OS's key repeat, which a repeat button reads when it is pressed (design §13.1, "RepeatButton"): the window
    /// core sets it when it connects and when the OS's settings change it; <see cref="XylemUI.KeyboardRepeat.Default"/> before.
    /// </summary>
    internal KeyboardRepeat KeyboardRepeat { get; set; } = KeyboardRepeat.Default;

    /// <summary>
    /// Gets or sets how long the OS shows a notification, which a toast reads when it shows (design §13.1, "Toast"): the window core
    /// sets it when it connects and when the OS's settings change it; <see cref="IPlatformSettings.DefaultMessageDuration"/> before.
    /// </summary>
    internal TimeSpan MessageDuration { get; set; } = IPlatformSettings.DefaultMessageDuration;

    /// <summary>
    /// Gets whether the OS hides the scroll bars (design §13.1, "The scroll group"), which a scroll bar that follows the OS reads:
    /// the window core sets it when it connects and when the OS's settings change it; <see langword="true"/> before.
    /// </summary>
    internal IReadOnlySignal<bool> AutoHideScrollBars => _autoHideScrollBars;

    // Written only by SetAutoHideScrollBars, so that a part cannot change the OS's value.
    private readonly Signal<bool> _autoHideScrollBars = Signal.Create(true);

    /// <summary>
    /// Sets whether the OS hides the scroll bars; the window core calls it from the OS's settings.
    /// </summary>
    /// <param name="value">Whether the scroll bars hide.</param>
    internal void SetAutoHideScrollBars(bool value) => _autoHideScrollBars.Set(value);

    /// <summary>
    /// Gets whether the OS forbids showing the text of a password field (design §13.1, "文字の入力の組", "見せるボタンのキーとポリシー"),
    /// which a password field reads: the window core sets it when it connects and when the OS's settings change it;
    /// <see langword="false"/> before.
    /// </summary>
    internal IReadOnlySignal<bool> PasswordRevealDisabled => _passwordRevealDisabled;

    // Written only by SetPasswordRevealDisabled, so that a part cannot change the OS's value.
    private readonly Signal<bool> _passwordRevealDisabled = Signal.Create(false);

    /// <summary>
    /// Sets whether the OS forbids showing a password; the window core calls it from the OS's settings.
    /// </summary>
    /// <param name="value">Whether showing a password is forbidden.</param>
    internal void SetPasswordRevealDisabled(bool value) => _passwordRevealDisabled.Set(value);

    // The signals of IsFocused, made the first time a node's is asked for (design §7, "Element.Focus() and IsFocused()"): few nodes
    // read theirs, so they are kept apart from UiNode, as the scroll states.
    private readonly Dictionary<NodeHandle, Signal<bool>> _focusSignals = [];
    private readonly Dictionary<NodeHandle, bool> _keepAlive = [];

    // The ranges of the zoom of scroll containers: each is read by its node, and no step after layout walks them, so they stay here.
    private readonly Dictionary<NodeHandle, ZoomRange> _zooms = [];

    // The children marked to stay at the visible start of their span (ElementExtensions.PinToSpanStart), in a table of the tree and
    // not in a field of NodeVisual: a field made every node's visual part 8 bytes larger, past its bound of 208, for a rare mark.
    private readonly Dictionary<NodeHandle, SpanPin> _spanPins = [];

    // What a touch's horizontal drag moves on the nodes that swipe (design §13.1, "The content's touch swipe"): few stacks swipe, so
    // they are kept apart from UiNode too; the node's input marks it (NodeInput.Swipes), which the frame reads for its hit region.
    private readonly Dictionary<NodeHandle, ISwipeHost> _swipeHosts = [];

    // The test IDs that XylemUI.Testing finds nodes by (design §12.5, "The keys"): only the nodes given one are in it, so a node with
    // none costs nothing, and removing a node takes its ID with it.
    private readonly Dictionary<NodeHandle, string> _testIds = [];

    // The accessibility tables and tree, in an object of their own: as five fields of the tree, which moved its other fields, the
    // frames of `input`'s selection area of 1,000 leaves, which make no accessibility tree, took 2 to 4 % longer; in one object, as
    // long as before (docs/benchmarks/p02g.md).
    private readonly AccessibilityTables _a11y = new();

    /// <summary>
    /// Returns the language of text that sets none (design §4.11, "The default language of text"): the language of the nearest
    /// locale provided around where the text is made, or "und" (undetermined) where none is. The text is shaped again when that
    /// locale changes. A language is HarfBuzz's, so it is made only here, where a text leaf is made: a tree with no text runs
    /// where HarfBuzz is not built (the Core tests on Linux and macOS until rows P04 and P06).
    /// </summary>
    /// <param name="source">The locale the language came from; <see langword="null"/> where none is provided.</param>
    /// <param name="rightToLeft">Whether the locale's text runs right to left (<see cref="Localization.DirectionOf"/>), which the
    /// leaf's lines follow (design §4.12, "The direction of writing"); <see langword="false"/> where no locale is provided.</param>
    /// <returns>The language.</returns>
    internal TextLanguage DefaultTextLanguage(out IReadOnlySignal<Locale>? source, out bool rightToLeft)
    {
        TextLanguage language = LeafTextLanguage(out LocaleLeaves? leaves, out rightToLeft);
        source = leaves?.Source;
        return language;
    }

    /// <summary>
    /// Returns the language of a text leaf that sets none, as <see cref="DefaultTextLanguage"/>, with the leaves of its locale, which
    /// <see cref="RememberLocale"/> adds the leaf to once it is made.
    /// </summary>
    /// <param name="leaves">The leaves of the locale the language came from; <see langword="null"/> where none is provided.</param>
    /// <param name="rightToLeft">Whether the locale's text runs right to left.</param>
    /// <returns>The language.</returns>
    internal TextLanguage LeafTextLanguage(out LocaleLeaves? leaves, out bool rightToLeft)
    {
        if (!Localization.Locale.TryUseInside(out IReadOnlySignal<Locale>? source))
        {
            leaves = null;
            rightToLeft = false;
            return TextLanguage.FromTag("und");
        }

        // A window's texts nearly all have the window's locale: the last one asked for is kept beside the table.
        UiWindow window = CurrentWindow;
        if (window.LastLocale is { } last && ReferenceEquals(source, last.Source))
        {
            leaves = last;
        }
        else
        {
            if (!window.LocaleLeaves.TryGetValue(source, out leaves))
            {
                leaves = WatchLocale(window, source);
            }

            window.LastLocale = leaves;
        }

        rightToLeft = leaves.Text.RightToLeft;
        return leaves.Text.Language;
    }

    /// <summary>
    /// Gets the number of locales that text of the default language was made under and that a leaf still remembers, each counted for
    /// each window: one effect each.
    /// </summary>
    internal int LocaleCount
    {
        get
        {
            int count = 0;
            foreach (UiWindow? window in _windows)
            {
                count += window?.LocaleLeaves.Count ?? 0;
            }

            return count;
        }
    }

    /// <summary>
    /// Adds a text leaf to the leaves of the locale it was made under, which a change of the locale walks (design §4.11, "Shaping
    /// again"); none where no locale is provided.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="leaves">The leaves <see cref="LeafTextLanguage"/> gave.</param>
    internal void RememberLocale(NodeHandle node, LocaleLeaves? leaves)
    {
        if (leaves is null)
        {
            return;
        }

        Nodes.GetRef(node).Text!.LocaleLeaves = leaves;
        leaves.Add(node);
    }

    // The entries of a node's window, or null for a node that has none there, or that was freed.
    private WindowRows? RowsOf(NodeHandle node)
    {
        if (!Nodes.IsAlive(node))
        {
            return null;
        }

        ref readonly DirtyState dirty = ref Nodes.GetRef(node).Dirty;
        return dirty.HasWindowRows ? _windows[dirty.Window]!.Rows : null;
    }

    /// <summary>
    /// Marks a node as having an entry in its window's rows, for the caller to add.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The rows.</returns>
    internal WindowRows MarkRows(NodeHandle node)
    {
        ref DirtyState dirty = ref Nodes.GetRef(node).Dirty;
        dirty.HasWindowRows = true;
        return _windows[dirty.Window]!.Rows;
    }

    /// <summary>
    /// Returns the scroll state attached to a node, or <see langword="null"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The state.</returns>
    internal ScrollState? ScrollStateOf(NodeHandle node) =>
        RowsOf(node) is { } rows && rows.ScrollStates.TryGetValue(node, out ScrollState? state) ? state : null;

    /// <summary>
    /// Gets the number of nodes that have a test ID.
    /// </summary>
    internal int TestIdCount => _testIds.Count;

    /// <summary>
    /// Gives a node a test ID, replacing the one it had (design §12.5, "The keys").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="id">The ID.</param>
    internal void SetTestId(NodeHandle node, string id)
    {
        // A stale handle throws here, as the other setters' InputOf does.
        _ = Nodes.GetRef(node);
        _testIds[node] = id;
    }

    /// <summary>
    /// Returns the test ID of a node, or <see langword="null"/> when it has none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The ID.</returns>
    internal string? TestIdOf(NodeHandle node) => _testIds.Count > 0 && _testIds.TryGetValue(node, out string? id) ? id : null;

    /// <summary>
    /// Sets the accessibility information the app gives a node (<c>Accessible</c>), over the one its part gives.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="info">The information.</param>
    internal void SetAccessibility(NodeHandle node, AccessibilityInfo info)
    {
        _a11y.Info[node] = info;
        bool changed = Note(_a11y.ExcludedByApp, node, info.Excluded);
        MarkAccessibility(node);
        TellExcluded(node, changed);
        FramedInfoChanged(node);
    }

    /// <summary>
    /// Sets the accessibility information a part gives a node: its role and states by default (design §13.1).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="info">The information.</param>
    internal void SetPartAccessibility(NodeHandle node, AccessibilityInfo info)
    {
        if (_a11y.Theme.Count > 0 && _a11y.Theme.TryGetValue(node, out AccessibilityInfo? theme))
        {
            _a11y.PartOwn[node] = info;
            info = theme.Over(info);
        }

        WritePart(node, info);
    }

    /// <summary>
    /// Sets the accessibility information a theme gives a node on top of its primitive's, as the part's (design §4.4.1, "テーマの部品の情報"): each
    /// value the theme leaves unset is the primitive's, also after the primitive sets its own again, as a toggle button does when it turns;
    /// the app's information stays above both.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="info">The information.</param>
    internal void SetThemeAccessibility(NodeHandle node, AccessibilityInfo info)
    {
        AccessibilityInfo? own = _a11y.Theme.ContainsKey(node) ? _a11y.PartOwn.GetValueOrDefault(node) : PartAccessibilityOf(node);
        _a11y.Theme[node] = info;
        if (own is not null)
        {
            _a11y.PartOwn[node] = own;
        }

        WritePart(node, info.Over(own));
    }

    private void WritePart(NodeHandle node, AccessibilityInfo info)
    {
        _a11y.Part[node] = info;
        bool changed = Note(_a11y.ExcludedByPart, node, info.Excluded);
        MarkAccessibility(node);
        TellExcluded(node, changed);
        FramedInfoChanged(node);
    }

    /// <summary>
    /// Makes a node's node of the accessibility tree again under a new id at the next update (<see cref="AccessibilityTree.Renew"/>),
    /// once the tree is made: a part's node that stands for another thing now, as a calendar's cell that shows another day.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void RenewAccessibility(NodeHandle node)
    {
        if (WindowOf(node).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.Renew(node);
        }
    }

    /// <summary>
    /// Takes away the accessibility information a part gave a node, as if it had given none: a stack's panel that leaves gives back
    /// its own (design §13.1, "Stack").
    /// </summary>
    /// <param name="node">The node.</param>
    internal void ClearPartAccessibility(NodeHandle node)
    {
        if (_a11y.Theme.Count > 0 && _a11y.Theme.TryGetValue(node, out AccessibilityInfo? theme))
        {
            _ = _a11y.PartOwn.Remove(node);
            WritePart(node, theme);
            return;
        }

        if (_a11y.Part.Remove(node))
        {
            bool changed = _a11y.ExcludedByPart.Remove(node);
            MarkAccessibility(node);
            TellExcluded(node, changed);
            FramedInfoChanged(node);
        }
    }

    // A node left out of the accessibility tree, or put back, is an item less or more of its set (a menu's, a radio group's). One that
    // is in no tree yet is told when it is put in.
    private void TellExcluded(NodeHandle node, bool changed)
    {
        if (changed)
        {
            ItemsChanged(Nodes.GetRef(node).Parent);
        }
    }

    /// <summary>
    /// Returns a value indicating whether a node is left out of the accessibility tree with its subtree (design §4.4.1, "Excluded
    /// nodes"): read from sets of the excluded nodes, so that a tree with none looks up nothing for each node it walks.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the app's or the part's information excludes it.</returns>
    internal bool IsAccessibilityExcluded(NodeHandle node) =>
        (_a11y.ExcludedByApp.Count > 0 && _a11y.ExcludedByApp.Contains(node))
        || (_a11y.ExcludedByPart.Count > 0 && _a11y.ExcludedByPart.Contains(node));

    /// <summary>
    /// Sets the signal whose value is a node's value to assistive technology when no information gives one: a text field's text. The
    /// tree reads it when it makes the node again; a change of the text the node shows marks it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="value">The signal of its value.</param>
    internal void SetAccessibilityValue(NodeHandle node, Signal<string> value)
    {
        _a11y.Values[node] = value;
        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Sets what gives a node's value in a range to assistive technology when no information gives one (a slider's thumb); the tree
    /// reads it when it makes the node again. Freeing the node takes it away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="range">What gives the range.</param>
    internal void SetAccessibilityRange(NodeHandle node, IAccessibilityRange range)
    {
        _a11y.Ranges[node] = range;
        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Sets the text that tells assistive technology what kind of part a node is, over its role's own (AccessKit's role description,
    /// UIA's LocalizedControlType): a rating's "Rating Slider" (design §13.1, "The selection group", "Rating"). Freeing the node takes
    /// it away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="description">The text.</param>
    internal void SetAccessibilityRoleDescription(NodeHandle node, string description)
    {
        _a11y.RoleDescriptions[node] = description;
        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Sets the text that joins the names of a node's children into the node's name when the app, a relation, and the part give it
    /// none: a table's row, named by its cells (design §4.4.1, "A row's name"; §13.1, "Table"). Children with no name are left out.
    /// Freeing the node takes it away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="separator">The text between two names, in the window's language.</param>
    internal void SetAccessibilityNameSeparator(NodeHandle node, string separator)
    {
        if (_a11y.NameSeparators.TryGetValue(node, out string? was) && string.Equals(was, separator, StringComparison.Ordinal))
        {
            return;
        }

        _a11y.NameSeparators[node] = separator;
        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Returns the text that joins the names of a node's children (<see cref="SetAccessibilityNameSeparator"/>), or
    /// <see langword="null"/> for a node whose name does not join them.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The text.</returns>
    internal string? AccessibilityNameSeparatorOf(NodeHandle node) =>
        _a11y.NameSeparators.Count > 0 && _a11y.NameSeparators.TryGetValue(node, out string? separator) ? separator : null;

    /// <summary>
    /// Sets the states a part that wraps the node's own part adds to it, in place of those it added before, apart from the app's and
    /// the part's information, whose states it joins: a field's Invalid and Required on the node it relates to (design §13.1, "文字の入力の
    /// 組", "フォームの枠"). Freeing the node takes them away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="states">The states; <see cref="SemanticsStates.None"/> takes them away.</param>
    internal void SetAddedAccessibilityStates(NodeHandle node, SemanticsStates states)
    {
        if (states == SemanticsStates.None ? !_a11y.Added.Remove(node) : _a11y.Added.TryGetValue(node, out SemanticsStates was) && was == states)
        {
            return;
        }

        if (states != SemanticsStates.None)
        {
            _a11y.Added[node] = states;
        }

        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Sets a node's place in its set and the number of the items of the set the node holds, as numbers apart from the part's
    /// information: a list whose rows take other items as it scrolls or filters gives them without a new record for each row (design
    /// §4.4.1, "Level, place, and count"). The app's and the part's information win over them. Freeing the node takes them away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="place">The node's place in its set, from 1; 0 for none.</param>
    /// <param name="count">The number of the items of the set the node holds; 0 for none.</param>
    internal void SetAccessibilityPlace(NodeHandle node, int place, int count)
    {
        // A stale handle throws here, as the other setters' InputOf does.
        _ = Nodes.GetRef(node);
        if (AccessibilityPlaceOf(node) == (place, count))
        {
            return;
        }

        if (place == 0 && count == 0)
        {
            _ = _a11y.Places.Remove(node);
        }
        else
        {
            _a11y.Places[node] = (place, count);
        }

        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Returns a node's place and the number of the items it holds (<see cref="SetAccessibilityPlace"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The place, from 1, and the count; 0 for none.</returns>
    internal (int Place, int Count) AccessibilityPlaceOf(NodeHandle node) =>
        _a11y.Places.Count > 0 && _a11y.Places.TryGetValue(node, out (int Place, int Count) place) ? place : default;

    /// <summary>
    /// Returns the states a wrapping part adds to a node (<see cref="SetAddedAccessibilityStates"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The states; <see cref="SemanticsStates.None"/> for none.</returns>
    internal SemanticsStates AddedAccessibilityStatesOf(NodeHandle node) =>
        _a11y.Added.Count > 0 && _a11y.Added.TryGetValue(node, out SemanticsStates states) ? states : SemanticsStates.None;

    /// <summary>
    /// Returns the text of what kind of part a node is (<see cref="SetAccessibilityRoleDescription"/>), or <see langword="null"/> for
    /// none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The text.</returns>
    internal string? AccessibilityRoleDescriptionOf(NodeHandle node) =>
        _a11y.RoleDescriptions.Count > 0 && _a11y.RoleDescriptions.TryGetValue(node, out string? description) ? description : null;

    /// <summary>
    /// Returns what gives a node's value in a range (<see cref="SetAccessibilityRange"/>), or <see langword="null"/> for none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>What gives the range.</returns>
    internal IAccessibilityRange? AccessibilityRangeOf(NodeHandle node) =>
        _a11y.Ranges.Count > 0 && _a11y.Ranges.TryGetValue(node, out IAccessibilityRange? range) ? range : null;

    /// <summary>
    /// Returns a node's value from its signal (<see cref="SetAccessibilityValue"/>), or <see langword="null"/> for none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The value.</returns>
    internal string? AccessibilityValueOf(NodeHandle node) =>
        _a11y.Values.Count > 0 && _a11y.Values.TryGetValue(node, out Signal<string>? value) ? value.Peek() : null;

    /// <summary>
    /// Returns the accessibility information of a node: the app's over its part's, or <see langword="null"/> for neither.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The information.</returns>
    internal AccessibilityInfo? AccessibilityInfoOf(NodeHandle node)
    {
        AccessibilityInfo? part = PartAccessibilityOf(node);
        AccessibilityInfo? app = AppAccessibilityOf(node);
        return app is null ? part : app.Over(part);
    }

    /// <summary>
    /// Returns the accessibility information the app gave a node (<c>Accessible</c>), apart from its part's: the name the app gives
    /// comes before a relation's, and a relation's before the part's (design §4.4.1, "Folding on Windows"). A node a part's frame
    /// passes its focus to has the app's information of the frame under its own (design §4.4.1, "枠に付けた情報").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The information, or <see langword="null"/> for none.</returns>
    internal AccessibilityInfo? AppAccessibilityOf(NodeHandle node) => FramedOrOwnInfo(node);

    /// <summary>
    /// Returns the accessibility information a node's part gave it, apart from the app's.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The information, or <see langword="null"/> for none.</returns>
    internal AccessibilityInfo? PartAccessibilityOf(NodeHandle node) => _a11y.Part.Count > 0 ? _a11y.Part.GetValueOrDefault(node) : null;

    /// <summary>
    /// Returns the handlers of the actions other than a click that a node has, made the first time (design §4.4.1, "Actions other
    /// than a click"); <see cref="AccessibilityHandlersChanged"/> follows a change of them.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The node's handlers.</returns>
    internal AccessibilityHandlers AccessibilityHandlersFor(NodeHandle node)
    {
        // A stale handle throws here, as the other setters' InputOf does.
        _ = Nodes.GetRef(node);
        if (!_a11y.Handlers.TryGetValue(node, out AccessibilityHandlers? handlers))
        {
            handlers = new AccessibilityHandlers();
            _a11y.Handlers[node] = handlers;
        }

        return handlers;
    }

    /// <summary>
    /// Returns the handlers of the actions other than a click that a node has, or <see langword="null"/> for none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The handlers.</returns>
    internal AccessibilityHandlers? AccessibilityHandlersOf(NodeHandle node) =>
        _a11y.Handlers.Count > 0 && _a11y.Handlers.TryGetValue(node, out AccessibilityHandlers? handlers) ? handlers : null;

    /// <summary>
    /// Follows a change of a node's handlers: forgets them when none is left, and marks the node's own node (design §4.4.1, "How it
    /// changes").
    /// </summary>
    /// <param name="node">The node.</param>
    internal void AccessibilityHandlersChanged(NodeHandle node)
    {
        if (_a11y.Handlers.TryGetValue(node, out AccessibilityHandlers? handlers) && handlers.IsEmpty)
        {
            _ = _a11y.Handlers.Remove(node);
        }

        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Returns the relations a node holds, or <see langword="null"/> for none (design §4.4.1, "Relations").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The relations.</returns>
    internal AccessibilityRelations? AccessibilityRelationsOf(NodeHandle node) =>
        _a11y.Relations.Count > 0 && _a11y.Relations.TryGetValue(node, out AccessibilityRelations? relations) ? relations : null;

    /// <summary>
    /// Gets the relations of the nodes that hold one, by the node that holds them.
    /// </summary>
    internal IReadOnlyDictionary<NodeHandle, AccessibilityRelations> AccessibilityRelationHolders => _a11y.Relations;

    /// <summary>
    /// Adds a node to a relation a node holds, after those it holds (design §4.4.1, "Relations"); for the error message, the node
    /// replaces the one there. Unlike <see cref="ElementExtensions.LabelledBy"/>, a part may put the node itself among its labels,
    /// where it gives its part's name (an info button, design §13.1, "情報ボタン付きのラベル").
    /// </summary>
    /// <param name="holder">The node that holds the relation.</param>
    /// <param name="kind">The relation; <see langword="null"/> for the error message.</param>
    /// <param name="target">The node it names.</param>
    internal void AddAccessibilityRelation(NodeHandle holder, AccessibilityRelation? kind, NodeHandle target)
    {
        AccessibilityRelations relations = RelationsFor(holder);
        NodeHandle replaced = default;
        if (kind is { } several)
        {
            relations.Add(several, target);
        }
        else
        {
            replaced = relations.ErrorMessage;
            relations.ErrorMessage = target;
        }

        if (WindowOf(holder).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.NoteRelation(holder, target);

            // The error message replaced leaves the reverse table, unless another relation names it.
            if (!replaced.IsNone && replaced != target)
            {
                accessibility.ForgetRelation(holder, relations, replaced);
            }
        }

        MarkAccessibilitySelf(holder);
    }

    /// <summary>
    /// Removes a node from a relation that holds several, as a part does with the node it named while a popup was open (design §13.1,
    /// "The candidate list": the field controls the list of each opening).
    /// </summary>
    /// <param name="holder">The node that holds the relation.</param>
    /// <param name="kind">The relation.</param>
    /// <param name="target">The node it names.</param>
    internal void RemoveAccessibilityRelation(NodeHandle holder, AccessibilityRelation kind, NodeHandle target)
    {
        if (AccessibilityRelationsOf(holder) is not { } relations || !relations.Remove(kind, target))
        {
            return;
        }

        if (WindowOf(holder).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.ForgetRelation(holder, relations, target);
        }

        MarkAccessibilitySelf(holder);
    }

    /// <summary>
    /// Sets the signal of a node's active descendant: an element, or a key of the nodes its draw function adds, which replaces the
    /// other (design §4.4.1, "Relations").
    /// </summary>
    /// <param name="holder">The node that holds the focus.</param>
    /// <param name="element">The signal of the element; <see langword="null"/> when <paramref name="key"/> is given.</param>
    /// <param name="key">The signal of the key; <see langword="null"/> when <paramref name="element"/> is given.</param>
    internal void SetActiveDescendant(NodeHandle holder, IReadOnlySignal<Element>? element, IReadOnlySignal<int?>? key)
    {
        AccessibilityRelations relations = RelationsFor(holder);
        relations.ActiveElement = element;
        relations.ActiveKey = key;
        MarkAccessibilitySelf(holder);
    }

    /// <summary>
    /// Sets the signal of the node under whose node of the accessibility tree a node's node, or its children's when it has none, goes
    /// in place of under the nearest node above it (design §13.1, "列をまたぐ a11y の入れ子", question 46; ARIA's <c>aria-owns</c>). It
    /// replaces what was set before.
    /// </summary>
    /// <param name="node">The node that is owned.</param>
    /// <param name="owner">The signal of the owner.</param>
    internal void SetAccessibleOwner(NodeHandle node, IReadOnlySignal<Element> owner)
    {
        // A stale handle throws here, as the other setters' InputOf does.
        _ = Nodes.GetRef(node);
        _a11y.Owners[node] = owner;
        if (WindowOf(node).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.NoteOwned(node, owner);
        }
    }

    /// <summary>
    /// Gets the signals of the owners of the nodes that have one (<see cref="SetAccessibleOwner"/>), by the node owned.
    /// </summary>
    internal IReadOnlyDictionary<NodeHandle, IReadOnlySignal<Element>> AccessibleOwners => _a11y.Owners;

    /// <summary>
    /// Sets the function that adds the nodes of the accessibility tree a node drawn by a draw function holds (design §4.4.1, "The
    /// nodes of a draw function"). A node with no role becomes a Group with it, so a node that has no node of the accessibility tree
    /// yet takes the node's mark, which makes the node above it again, as <see cref="SetFocusable"/> does; a node that has one takes
    /// the mark of its own node alone.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="build">The function.</param>
    internal void SetAccessibleChildren(NodeHandle node, AccessibleChildrenFunc build)
    {
        // A stale handle throws here, as the other setters' InputOf does.
        _ = Nodes.GetRef(node);
        _a11y.Children[node] = build;
        if (WindowOf(node).MadeAccessibility is { IsActive: true } accessibility)
        {
            if (accessibility.Find(node) is null)
            {
                accessibility.Mark(node);
            }
            else
            {
                accessibility.MarkSelf(node);
            }
        }
    }

    /// <summary>
    /// Returns the function that adds the nodes a node's draw function holds, or <see langword="null"/> for none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The function.</returns>
    internal AccessibleChildrenFunc? AccessibleChildrenOf(NodeHandle node) =>
        _a11y.Children.Count > 0 && _a11y.Children.TryGetValue(node, out AccessibleChildrenFunc? build) ? build : null;

    /// <summary>
    /// Records a node as the anchor of a popup it opens, which is expandable to assistive technology.
    /// </summary>
    /// <param name="node">The anchor.</param>
    /// <param name="block">The popup's block, which assistive technology's Expand and Collapse open and close.</param>
    internal void AddPopupAnchor(NodeHandle node, PopupBlock block)
    {
        _a11y.Anchors[node] = block;
        MarkAccessibilitySelf(node);
    }

    /// <summary>
    /// Returns whether a node anchors a popup it opens.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it does.</returns>
    internal bool IsPopupAnchor(NodeHandle node) => _a11y.Anchors.Count > 0 && _a11y.Anchors.ContainsKey(node);

    /// <summary>
    /// Opens or closes the popup a node anchors, as assistive technology's Expand and Collapse do (design §4.4.1).
    /// </summary>
    /// <param name="node">The anchor.</param>
    /// <param name="open">Whether to open it.</param>
    /// <returns>Whether the node anchors a popup.</returns>
    internal bool SetPopupOpen(NodeHandle node, bool open)
    {
        if (_a11y.Anchors.Count == 0 || !_a11y.Anchors.TryGetValue(node, out PopupBlock? block))
        {
            return false;
        }

        if (open)
        {
            block.OpenAt(node);
        }
        else if (block.Anchor == node)
        {
            block.Dismiss();
        }

        return true;
    }

    /// <summary>
    /// Sets what writes a node's value from outside, as assistive technology's SetValue does (a text field's text, design §4.4.1).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="set">What writes the value.</param>
    internal void SetAccessibilityValueSetter(NodeHandle node, Action<string> set) => _a11y.Setters[node] = set;

    /// <summary>
    /// Writes a node's value from outside through its setter (<see cref="SetAccessibilityValueSetter"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether the node has a setter.</returns>
    internal bool SetAccessibilityValueFromOutside(NodeHandle node, string value)
    {
        if (_a11y.Setters.Count == 0 || !_a11y.Setters.TryGetValue(node, out Action<string>? set))
        {
            return false;
        }

        set(value);
        return true;
    }

    /// <summary>
    /// Marks a node for the accessibility tree; nothing while the tree is not made (design §4.4.1, "How it changes").
    /// </summary>
    /// <param name="node">The node.</param>
    internal void MarkAccessibility(NodeHandle node)
    {
        if (WindowOf(node).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.Mark(node);
        }
    }

    /// <summary>
    /// Marks a node whose change may change its own node of the accessibility tree alone (<see cref="AccessibilityTree.MarkSelf"/>),
    /// once the tree is made.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void MarkAccessibilitySelf(NodeHandle node)
    {
        if (WindowOf(node).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.MarkSelf(node);
        }
    }

    /// <summary>
    /// Returns whether the accessibility tree of a node's window is made and read: marks for it are taken only then.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsAccessibilityRead(NodeHandle node) => WindowOf(node).MadeAccessibility is { IsActive: true };

    /// <summary>
    /// Marks a node drawn in another place with no layout, once the tree is made: its own node of the accessibility tree, whose
    /// descendants' boxes count from it, or, for a node with none, the nodes its subtree gives.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void MarkAccessibilityMoved(NodeHandle node)
    {
        if (WindowOf(node).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.MarkMoved(node);
        }
    }

    // A node put under a parent may put a node relations name below new ancestors (AccessibilityTree.Attached), once the tree is made.
    private void NoteAttached(NodeHandle child)
    {
        if (WindowOf(child).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.Attached(child);
        }
    }

    // The relations a node holds, made the first time.
    private AccessibilityRelations RelationsFor(NodeHandle holder)
    {
        // A stale handle throws here, as the other setters' InputOf does.
        _ = Nodes.GetRef(holder);
        if (!_a11y.Relations.TryGetValue(holder, out AccessibilityRelations? relations))
        {
            relations = new AccessibilityRelations();
            _a11y.Relations[holder] = relations;
        }

        return relations;
    }

    /// <summary>
    /// Returns the scroll state attached to a node, attaching a new one when it has none: the wheel scrolls a scroll container
    /// that the app gave no state (design §3.4.1).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The state.</returns>
    internal ScrollState ScrollStateFor(NodeHandle node)
    {
        if (ScrollStateOf(node) is { } state)
        {
            return state;
        }

        state = new ScrollState();
        SetScrollState(node, state);

        // Whether a scrolling action can run was read from the container's boxes until now (WindowInput.CanScrollByStep).
        WindowOf(node).Actions.RouteChanged(node);
        return state;
    }

    /// <summary>
    /// Attaches a scroll state to a node, in place of the one it had; a state attached to another node is moved here. The node is
    /// drawn again with the state's position. A node already laid out writes its range to the state here, since a position change
    /// runs no layout pass to write it (PR #348's review: the wheel gave a container without a state a new one whose range stayed
    /// 0, and the next wheel brought it back to 0).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="state">The state.</param>
    internal void SetScrollState(NodeHandle node, ScrollState state)
    {
        SetScrollStateCore(node, state);
    }

    // A failed rebuild gives the state back to the node of the old tree, when it is alive (design §2.13, "作り直しで例外が出た時").
    private void SetScrollStateIfAlive(NodeHandle node, ScrollState state)
    {
        if (Nodes.IsAlive(node))
        {
            SetScrollStateCore(node, state);
        }
    }

    private void SetScrollStateCore(NodeHandle node, ScrollState state)
    {
        if (state.Tree is { } previousTree && previousTree.Nodes.IsAlive(state.Node))
        {
            _ = previousTree.RowsOf(state.Node)?.ScrollStates.Remove(state.Node);
            if (KeptSignals.IsActive && (previousTree != this || state.Node != node))
            {
                NodeHandle from = state.Node;
                HotReloadKeys.NoteMove(() => previousTree.SetScrollStateIfAlive(from, state));
            }

            // The node it leaves is drawn again, at no scroll.
            if (previousTree != this || state.Node != node)
            {
                Invalidation.Invalidate(previousTree, state.Node, ChangeKind.TransformProp);
            }
        }

        WindowRows rows = MarkRows(node);
        if (rows.ScrollStates.Remove(node, out ScrollState? replaced))
        {
            replaced.Detach();
        }

        rows.ScrollStates[node] = state;
        state.Attach(this, node);
        if (Nodes.GetRef(node).Layout.WasLaidOut)
        {
            ReactiveRuntime.EnterBatch();
            try
            {
                PublishScrollRange(node, state);
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }

        Invalidation.Invalidate(this, node, ChangeKind.TransformProp);
    }

    /// <summary>
    /// Attaches a layout size state to a node, in place of the one it had; a state attached to another node is moved here (design
    /// §3.4.1). A node already laid out writes its size to the state here, since no layout pass may run to write it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="state">The state.</param>
    internal void SetLayoutSizeState(NodeHandle node, LayoutSizeState state)
    {
        UiThread.VerifyAccess();
        _ = Nodes.GetRef(node);
        if (state.Tree is { } previousTree && previousTree.Nodes.IsAlive(state.Node))
        {
            _ = previousTree.RowsOf(state.Node)?.LayoutSizeStates.Remove(state.Node);
            if (KeptSignals.IsActive && (previousTree != this || state.Node != node))
            {
                NodeHandle from = state.Node;
                HotReloadKeys.NoteMove(() =>
                {
                    if (previousTree.Nodes.IsAlive(from))
                    {
                        previousTree.SetLayoutSizeState(from, state);
                    }
                });
            }
        }

        WindowRows rows = MarkRows(node);
        if (rows.LayoutSizeStates.Remove(node, out LayoutSizeState? replaced) && replaced != state)
        {
            replaced.Detach();
        }

        rows.LayoutSizeStates[node] = state;
        state.Attach(this, node);
        if (Nodes.GetRef(node).Layout.WasLaidOut)
        {
            ReactiveRuntime.EnterBatch();
            try
            {
                PublishLayoutSize(node, state);
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }
    }

    /// <summary>
    /// Returns the layout size state attached to a node, or <see langword="null"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The state.</returns>
    internal LayoutSizeState? LayoutSizeStateOf(NodeHandle node) =>
        RowsOf(node) is { } rows && rows.LayoutSizeStates.TryGetValue(node, out LayoutSizeState? state) ? state : null;

    /// <summary>
    /// Gives a scroll container a snap, or changes its interval (design §3.4.1, "スナップ").
    /// </summary>
    /// <param name="node">The container.</param>
    /// <param name="interval">The interval in logical pixels, or 0 for the viewport's size on each axis.</param>
    internal void SetScrollSnap(NodeHandle node, float interval)
    {
        UiThread.VerifyAccess();
        WindowRows rows = MarkRows(node);
        if (rows.Snaps.TryGetValue(node, out SnapPoints? snap))
        {
            snap.Interval = interval;
        }
        else
        {
            rows.Snaps[node] = new SnapPoints(interval);
        }
    }

    /// <summary>
    /// Lets a scroll container's content zoom from a factor to another (design §7, "Gestures", the box's zoom), or changes them: the
    /// container gets a scroll state if it has none, whose factor is kept in the range.
    /// </summary>
    /// <param name="node">The container.</param>
    /// <param name="minimum">The smallest factor, above 0.</param>
    /// <param name="maximum">The largest factor, at least <paramref name="minimum"/>.</param>
    internal void SetZoom(NodeHandle node, float minimum, float maximum)
    {
        UiThread.VerifyAccess();
        _ = Nodes.GetRef(node);
        _zooms[node] = new ZoomRange(minimum, maximum);
        ScrollStateFor(node).KeepZoomIn(minimum, maximum);
    }

    /// <summary>
    /// Returns the axes the wheel, a drag, and the keys move a scroll container along: those that scroll (<see cref="Overflow.Scroll"/>),
    /// and, while a box that zooms shows its content at a factor other than 1, an axis the zoomed content overflows too (design §7,
    /// "Gestures", the box's zoom).
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>Whether it moves horizontally, and vertically.</returns>
    internal (bool X, bool Y) ScrollAxesOf(NodeHandle node)
    {
        ref readonly LayoutStyle style = ref Nodes.GetRef(node).Layout.Style;
        bool x = style.OverflowX == Overflow.Scroll;
        bool y = style.OverflowY == Overflow.Scroll;
        if ((x == y) || _zooms.Count == 0 || !_zooms.ContainsKey(node) || ScrollStateOf(node) is not { ZoomValue: not 1 } state)
        {
            return (x, y);
        }

        Vector2 max = state.MaxOffsetValue;
        return (x || max.X > 0, y || max.Y > 0);
    }

    /// <summary>
    /// Gets a value indicating whether a scroll container of the tree zooms.
    /// </summary>
    internal bool HasZoom => _zooms.Count > 0;

    /// <summary>
    /// Returns the range of a scroll container's zoom, or <see langword="null"/> for one that does not zoom.
    /// </summary>
    /// <param name="node">The container.</param>
    /// <returns>The range.</returns>
    internal ZoomRange? ZoomRangeOf(NodeHandle node) => _zooms.Count > 0 && _zooms.TryGetValue(node, out ZoomRange range) ? range : null;

    /// <summary>
    /// Returns the transform a scroll container draws its children with (design §3.4.1 and §7, "Gestures"): its scroll position's
    /// translation, and with a zoom other than 1 the scale about the start of its padding box, moved by the room the smaller content
    /// leaves (<see cref="ScrollState.ZoomShift"/>). <see cref="ScrolledPoint"/> moves one point the same way.
    /// </summary>
    /// <param name="node">The container.</param>
    /// <param name="box">The start of the container's border box, in the coordinates its children's boxes are in.</param>
    /// <returns>The transform.</returns>
    internal Matrix3x2 ContentTransformOf(NodeHandle node, Vector2 box)
    {
        if (ScrollStateOf(node) is not { } state)
        {
            return Matrix3x2.Identity;
        }

        Vector2 offset = state.OffsetValue;
        float zoom = state.ZoomValue;
        if (zoom == 1)
        {
            return Matrix3x2.CreateTranslation(-offset);
        }

        Edges border = Nodes.GetRef(node).Layout.Border;
        return Matrix3x2.CreateScale(zoom, box + new Vector2(border.Left, border.Top)) * Matrix3x2.CreateTranslation(state.ZoomShift - offset);
    }

    /// <summary>
    /// Moves a point of a scroll container's content, in the coordinates of its children's boxes, to where the container shows it, in
    /// its border box: as <see cref="ContentTransformOf"/> with the border box at 0.
    /// </summary>
    /// <param name="node">The container.</param>
    /// <param name="point">The point of the content.</param>
    /// <returns>The point in the container's border box.</returns>
    internal Vector2 ScrolledPoint(NodeHandle node, Vector2 point)
    {
        if (ScrollStateOf(node) is not { } state)
        {
            return point;
        }

        Vector2 offset = state.OffsetValue;
        float zoom = state.ZoomValue;
        if (zoom == 1)
        {
            return point - offset;
        }

        Edges border = Nodes.GetRef(node).Layout.Border;
        var start = new Vector2(border.Left, border.Top);
        return start + ((point - start) * zoom) - offset + state.ZoomShift;
    }

    /// <summary>
    /// Moves a point in the coordinates of a node's box and its siblings' to its parent's border box: a scroll container moves it as
    /// it shows its content (<see cref="ScrolledPoint"/>), except a pinned child (<see cref="LayoutStyle.Pinned"/>), which it draws
    /// outside the scroll; another parent does not move it.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <param name="point">The point.</param>
    /// <returns>The point in the parent's border box.</returns>
    internal Vector2 IntoParent(NodeHandle node, Vector2 point)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        NodeHandle parent = n.Parent;
        return parent.IsNone || n.Layout.Style.Pinned || !Nodes.GetRef(parent).Layout.Style.IsScrollContainer ? point : ScrolledPoint(parent, point);
    }

    /// <summary>
    /// Moves a point in a node's parent's border box to the coordinates of the node's box and its siblings': the inverse of
    /// <see cref="IntoParent"/>, which a scroll container's zoom and scroll position are taken back from, except for a pinned child.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <param name="point">The point in the parent's border box.</param>
    /// <returns>The point in the coordinates of the node's box.</returns>
    internal Vector2 FromParent(NodeHandle node, Vector2 point)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        NodeHandle parent = n.Parent;
        if (parent.IsNone || n.Layout.Style.Pinned || !Nodes.GetRef(parent).Layout.Style.IsScrollContainer || ScrollStateOf(parent) is not { } state)
        {
            return point;
        }

        Vector2 offset = state.OffsetValue;
        float zoom = state.ZoomValue;
        if (zoom == 1)
        {
            return point + offset;
        }

        Edges border = Nodes.GetRef(parent).Layout.Border;
        var start = new Vector2(border.Left, border.Top);
        return start + ((point - start + offset - state.ZoomShift) / zoom);
    }

    /// <summary>
    /// Makes a vertical wheel move a snapping container that scrolls only across (<see cref="SnapPoints.WheelAcross"/>).
    /// </summary>
    /// <param name="node">The container, given a snap by <see cref="SetScrollSnap"/>.</param>
    /// <exception cref="InvalidOperationException">The container has no snap.</exception>
    internal void SetSnapWheelAcross(NodeHandle node)
    {
        UiThread.VerifyAccess();
        if (SnapOf(node) is not { } snap)
        {
            throw new InvalidOperationException("The container has no snap.");
        }

        snap.WheelAcross = true;
    }

    /// <summary>
    /// Returns the snap of a scroll container, or <see langword="null"/> for one that does not snap.
    /// </summary>
    /// <param name="node">The container.</param>
    /// <returns>The snap.</returns>
    internal SnapPoints? SnapOf(NodeHandle node) => RowsOf(node) is { } rows && rows.Snaps.TryGetValue(node, out SnapPoints? snap) ? snap : null;

    /// <summary>
    /// Makes a touch's or a pen's horizontal drag move a node, or stops it (design §13.1, "The content's touch swipe").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="host">What the drag moves; <see langword="null"/> for none.</param>
    internal void SetSwipeHost(NodeHandle node, ISwipeHost? host)
    {
        UiThread.VerifyAccess();
        if (host is null)
        {
            if (!_swipeHosts.Remove(node))
            {
                return;
            }
        }
        else
        {
            _swipeHosts[node] = host;
        }

        InputOf(node).Swipes = host is not null;
        Invalidation.Invalidate(this, node, ChangeKind.Color);
    }

    /// <summary>
    /// Returns what a touch's horizontal drag of a node moves, or <see langword="null"/> for a node that does not swipe.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The host.</returns>
    internal ISwipeHost? SwipeHostOf(NodeHandle node) =>
        Nodes.GetRef(node).Input is { Swipes: true } && _swipeHosts.TryGetValue(node, out ISwipeHost? host) ? host : null;

    /// <summary>
    /// Returns a node's scroll position, in logical pixels: its state's, or none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The position.</returns>
    internal Vector2 ScrollOffsetOf(NodeHandle node) => ScrollStateOf(node)?.OffsetValue ?? Vector2.Zero;

    /// <summary>
    /// Writes, in one batch, the rows that show of each virtualized list after a frame that ran no layout pass, whose scroll may still
    /// have moved them (design §3.4, §3.4.1); a frame with a layout pass writes them with the ranges.
    /// </summary>
    /// <param name="window">The window.</param>
    internal static void NoteVirtualPositions(UiWindow window)
    {
        WindowRows rows = window.Rows;
        if (rows.VirtualHosts.Count == 0)
        {
            return;
        }

        if (rows.HoldsPlaces)
        {
            rows.HeldPlaces.Clear();
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
            {
                pair.Value.NotePosition();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Tells the watchers of nodes that the layout pass ran (<see cref="INodeWatcher.AfterLayout"/>), before the frame's request is
    /// cleared: a transform one writes from its node's new box is a paint update of this frame, which asks for no other frame.
    /// </summary>
    /// <param name="window">The window.</param>
    internal static void TellWatchersAfterLayout(UiWindow window) => window.Rows.RunWatchers(static watcher => watcher.AfterLayout());

    /// <summary>
    /// Tells the watchers of the main window, as the tests and the benchmarks do.
    /// </summary>
    internal void TellWatchersAfterLayout() => TellWatchersAfterLayout(MainWindow);

    /// <summary>
    /// Writes what the last layout gave the nodes, in one batch, after the layout pass and before the draw stage (design §3.4.1,
    /// "layout が出す値を Signal に書く時"): the range of each node with a scroll state (its largest position and its viewport, and
    /// its position kept in the range), and the size of each node with a layout size state. The effects that read them run when the
    /// batch ends.
    /// </summary>
    /// <param name="window">The window, whose nodes alone are written.</param>
    internal void PublishLayoutValues(UiWindow window)
    {
        WindowRows rows = window.Rows;
        if (
            rows.ScrollStates.Count == 0
            && rows.LayoutSizeStates.Count == 0
            && rows.Columns.Count == 0
            && rows.Spans.Count == 0
            && rows.Surfaces.Count == 0
            && !rows.TrimmedToPublish
        )
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            // A snapping container whose interval is its viewport keeps its page when the viewport changes, before a virtualized
            // list writes the position its anchor gives on its own axis (design §3.4.1, "スナップ", question 57).
            if (rows.Snaps.Count > 0)
            {
                KeepSnappedPages(rows);
            }

            // A virtualized list writes the position its anchor gives first, and notes the one its range kept (design §3.4).
            foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
            {
                pair.Value.AfterLayout();
            }

            // The containers around the lists as long as their rows move before the ranges keep their positions.
            if (rows.HoldsPlaces)
            {
                MoveToHeldPlaces(rows);
            }

            foreach (KeyValuePair<NodeHandle, ScrollState> pair in rows.ScrollStates)
            {
                if (Nodes.IsAlive(pair.Key) && Nodes.GetRef(pair.Key).Layout.WasLaidOut)
                {
                    PublishScrollRange(pair.Key, pair.Value);
                }
            }

            if (rows.HoldsPlaces)
            {
                foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
                {
                    pair.Value.EndHold();
                }
            }

            foreach (KeyValuePair<NodeHandle, LayoutSizeState> pair in rows.LayoutSizeStates)
            {
                if (Nodes.IsAlive(pair.Key) && Nodes.GetRef(pair.Key).Layout.WasLaidOut)
                {
                    PublishLayoutSize(pair.Key, pair.Value);
                }
            }

            foreach (ExternalSurfaceBlock surface in rows.Surfaces)
            {
                surface.Measure();
            }

            if (rows.TrimmedToPublish)
            {
                PublishTrimmed(rows);
            }

            foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
            {
                pair.Value.NotePosition();
            }

            // The widest content of the columns of a table's rows (design §13.1, "列の仮想化").
            foreach (VirtualColumns columns in rows.Columns)
            {
                columns.PublishRowsStart();
                columns.PublishMeasured();
            }

            // Where each strip of spans is in its list's content, from which it finds the items to make (design §3.4, "列をまたぐ項目").
            foreach (KeyValuePair<NodeHandle, SpansHost> pair in rows.Spans)
            {
                pair.Value.PublishPlace();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Writes what the last layout gave the nodes of the main window, as the tests and the benchmarks do.
    /// </summary>
    internal void PublishLayoutValues() => PublishLayoutValues(MainWindow);

    /// <summary>
    /// Takes in a strip of spans, whose place in its list is written after each layout of its window.
    /// </summary>
    /// <param name="spans">The strip's items.</param>
    internal void AddSpans(SpansHost spans) => MarkRows(spans.Node).Spans.Add(spans.Node, spans);

    /// <summary>
    /// Lets go of a strip of spans whose scope ended. A strip whose node was freed first is gone already (<see cref="WindowRows.Free"/>).
    /// </summary>
    /// <param name="spans">The strip's items.</param>
    internal void RemoveSpans(SpansHost spans) => RowsOf(spans.Node)?.RemoveSpans(spans.Node);

    /// <summary>
    /// Notes whether a strip of spans keeps an item outside its range, which the materialization stage of each frame then looks at.
    /// </summary>
    /// <param name="spans">The strip's items.</param>
    /// <param name="keeps">Whether it keeps one.</param>
    internal void KeepsSpans(SpansHost spans, bool keeps)
    {
        List<SpansHost> keeping = MarkRows(spans.Node).KeepingSpans;
        if (keeps)
        {
            keeping.Add(spans);
        }
        else
        {
            _ = keeping.Remove(spans);
        }
    }

    /// <summary>
    /// Gets the number of children marked to stay at the visible start of their span (<see
    /// cref="ElementExtensions.PinToSpanStart"/>): the strips and the tables' columns look for them after a scroll only while there is one.
    /// </summary>
    internal int SpanPins => _spanPins.Count;

    /// <summary>
    /// Returns the mark of a child that stays at the visible start of its span (<see cref="ElementExtensions.PinToSpanStart"/>): the
    /// draw stage, the hit test, and the accessibility tree move the node across by <see cref="SpanPin.ShiftOf"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The mark, or <see langword="null"/> for a node with none.</returns>
    internal SpanPin? SpanPinOf(NodeHandle node) => _spanPins.Count > 0 && _spanPins.TryGetValue(node, out SpanPin? pin) ? pin : null;

    /// <summary>
    /// Takes the mark of <see cref="PinToSpanStart"/> from a node, when the scope that marked it is disposed.
    /// </summary>
    /// <param name="node">The node, which may be freed already.</param>
    internal void UnpinFromSpanStart(NodeHandle node) => _ = _spanPins.Remove(node);

    /// <summary>
    /// Marks a child of a strip's item or of a cell to stay at the visible start of its span (<see
    /// cref="ElementExtensions.PinToSpanStart"/>), and counts it.
    /// </summary>
    /// <param name="node">The child.</param>
    /// <returns>Whether the node had no mark before.</returns>
    internal bool PinToSpanStart(NodeHandle node)
    {
        // The draw stage looks for the mark among the parts of a node with a visual part.
        _ = VisualOf(node);
        return _spanPins.TryAdd(node, new SpanPin());
    }

    // The positions of the snapping containers whose viewport the layout changed, kept on their pages.
    private void KeepSnappedPages(WindowRows rows)
    {
        foreach (KeyValuePair<NodeHandle, SnapPoints> pair in rows.Snaps)
        {
            if (
                pair.Value.Interval > 0
                || !Nodes.IsAlive(pair.Key)
                || !Nodes.GetRef(pair.Key).Layout.WasLaidOut
                || ScrollStateOf(pair.Key) is not { HasRange: true } state
            )
            {
                continue;
            }

            Vector2 offset = state.OffsetValue;
            Vector2 kept = pair.Value.Resized(offset, state.ViewportValue, ViewportOf(pair.Key));
            if (kept != offset)
            {
                _ = state.SetOffset(kept);
            }
        }
    }

    // Writes the size of a laid-out node's border box to its state.
    private void PublishLayoutSize(NodeHandle node, LayoutSizeState state)
    {
        Rect rect = Nodes.GetRef(node).Layout.Rect;
        state.Publish(new Size(rect.Width, rect.Height));
    }

    // Writes the range a laid-out node's last layout gave it to its state: the largest position, and the viewport (the padding box
    // less the scrollbars' room). A box that zooms also gets its content's size, which a content smaller than the viewport makes
    // other than the two together; another box needs none, and walks no overflow again.
    private void PublishScrollRange(NodeHandle node, ScrollState state)
    {
        Vector2 reach = ScrollReachOf(node);
        Vector2 max = Vector2.Max(Vector2.Zero, reach);
        Size viewport = ViewportOf(node);
        Vector2 size = new(viewport.Width, viewport.Height);
        Vector2 extent = _zooms.Count > 0 && _zooms.ContainsKey(node) ? Vector2.Max(Vector2.Zero, reach + size) : max + size;
        bool startsAtRight =
            state.StartLeaf != default
            && Nodes.IsAlive(state.StartLeaf)
            && Nodes.GetRef(state.StartLeaf).Text is { } leaf
            && TextCaret.StartsAtRight(leaf);
        state.Publish(max, viewport, extent, startsAtRight);
    }

    /// <summary>
    /// Returns the largest scroll position of a container: the one the last layout wrote to its state, or, for a container without
    /// a state yet, the one its boxes give (<see cref="MaxScrollOffsetOf"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The largest position on each axis.</returns>
    internal Vector2 ScrollRangeOf(NodeHandle node)
    {
        if (ScrollStateOf(node) is { } state)
        {
            return state.MaxOffsetValue;
        }

        Size range = MaxScrollOffsetOf(node);
        return new Vector2(range.Width, range.Height);
    }

    /// <summary>
    /// Returns the part of a scroll container that shows its content, from its last committed layout, in logical pixels: the padding
    /// box less the scrollbars' room (design §3.4.1).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The viewport.</returns>
    internal Size ViewportOf(NodeHandle node)
    {
        ref readonly LayoutState layout = ref Nodes.GetRef(node).Layout;
        Size gutter = layout.Style.ScrollbarGutter;
        return new Size(
            Math.Max(0, layout.Rect.Width - layout.Border.Left - layout.Border.Right - gutter.Width),
            Math.Max(0, layout.Rect.Height - layout.Border.Top - layout.Border.Bottom - gutter.Height)
        );
    }

    /// <summary>
    /// Returns the largest scroll position of a node from its last committed layout, in logical pixels: the reachable end of its
    /// scrollable overflow less its padding box, without the scrollbars' room, and at least 0. A vertical scrollbar's room at the left
    /// is already before the content, in the overflow's right edge (Taffy main's
    /// <c>Layout.scroll_width</c> and <c>scroll_height</c>, design §3.4.1).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The largest position on each axis.</returns>
    internal Size MaxScrollOffsetOf(NodeHandle node)
    {
        Vector2 reach = ScrollReachOf(node);
        return new Size(Math.Max(0, reach.X), Math.Max(0, reach.Y));
    }

    // The end of a node's scrollable overflow less its viewport's end: the largest position, before it is kept at 0 or more.
    private Vector2 ScrollReachOf(NodeHandle node)
    {
        (float right, float bottom) = LayoutEngine.ScrollableOverflowOf(this, node);
        ref readonly LayoutState layout = ref Nodes.GetRef(node).Layout;
        Size gutter = layout.Style.ScrollbarGutter;
        Rect rect = layout.Rect;
        Edges border = layout.Border;
        float trailing = gutter.Width - layout.Style.ScrollbarGutterLeft;
        return new Vector2(
            right + Math.Min(trailing, rect.Width) - rect.Width + border.Left + border.Right,
            bottom + Math.Min(gutter.Height, rect.Height) - rect.Height + border.Top + border.Bottom
        );
    }

    /// <summary>
    /// Gets the text tools its text leaves are measured with; <see langword="null"/> for a tree without text leaves.
    /// </summary>
    public TextContext? Text { get; }

    /// <summary>
    /// Gets the number of text leaves whose ranges have a link (design §4.8). While it is 0 and no pointer is over a link, the input
    /// does not look for links: a tree without links takes the pointer path it took before row T12.
    /// </summary>
    internal int LinkLeaves { get; private set; }

    /// <summary>
    /// Counts a text leaf whose ranges were written again: one more when they have a link and had none, one less the other way.
    /// </summary>
    /// <param name="before">Whether the ranges had a link before.</param>
    /// <param name="after">Whether they have one now.</param>
    internal void CountLinkLeaf(bool before, bool after) => LinkLeaves += (after ? 1 : 0) - (before ? 1 : 0);

    /// <summary>
    /// Gets the number of selection areas in the tree (design §4.10). While it is 0, the draw stage does not look for the text
    /// leaves an area selects: a tree without one draws as it did before row P02b2.
    /// </summary>
    internal int SelectionAreas { get; private set; }

    /// <summary>
    /// Gets or sets the number of exceptions of a leaf's measurement that the layout passes counted and did not report: the same type
    /// again from the same leaf, before a change of the leaf (design §2.4.1).
    /// </summary>
    internal int SuppressedLayoutExceptions { get; set; }

    /// <summary>
    /// Gets the nodes.
    /// </summary>
    internal Arena<UiNode> Nodes { get; } = new();

    /// <summary>
    /// Gets the cached order of the layout roots: shallowest first. Created once, so sorting allocates nothing.
    /// </summary>
    internal Comparison<LayoutRequest> ShallowestFirst => _shallowestFirst;

    /// <summary>
    /// Gets or sets a hook that runs each time a node's layout algorithm or measure function runs. Tests count layouts with it.
    /// </summary>
    internal Action<NodeHandle>? LayoutRunHook { get; set; }

    /// <summary>
    /// Gets or sets a hook that runs each time a <c>For</c> moves a row (design §2.7). Tests count the moves with it.
    /// </summary>
    internal Action<NodeHandle>? RowMovedHook { get; set; }

    /// <summary>
    /// Gets the number of siblings walked to find a previous sibling (the removal of a node nobody gave the previous sibling of,
    /// and <c>Show</c>'s replacement): tests check that <c>For</c> walks none.
    /// </summary>
    internal long SiblingWalks { get; private set; }

    /// <summary>
    /// Gets the containers that a <c>For</c> fills: each takes one, and no other child.
    /// </summary>
    internal HashSet<NodeHandle> ForContainers { get; } = [];

    /// <summary>
    /// Gets the number of times the app's fonts changed (<see cref="MeasureTextAgain"/>): widths of text measured before a change are
    /// not those after it.
    /// </summary>
    internal int FontChanges { get; private set; }

    /// <summary>
    /// Returns the virtualized list whose box a node is, or <see langword="null"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The list.</returns>
    internal IVirtualHost? VirtualHostOf(NodeHandle node) =>
        RowsOf(node) is { } rows && rows.VirtualHosts.TryGetValue(node, out IVirtualHost? host) ? host : null;

    /// <summary>
    /// Returns how far the draw stage moves a node from its place in its parent: a virtualized list's row that stays at the viewport's
    /// start (<see cref="IVirtualHost.StuckShift"/>) is moved along the list's axis; a frozen column's cell of a row (<see
    /// cref="VirtualColumns.FrozenCount"/>) across by the list's position across, which keeps it at the viewport's start; a child of a
    /// strip's item or of a cell marked to stay at the visible start of its span (<see cref="ElementExtensions.PinToSpanStart"/>)
    /// across, by <see cref="SpanPin.ShiftOf"/>; any other node is not. A pinned child of a scroll container is not moved by the container's
    /// scroll (<see cref="IntoParent"/>).
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The distance, in logical pixels.</returns>
    internal Vector2 StuckShiftOf(NodeHandle node)
    {
        NodeHandle parent = Nodes.GetRef(node).Parent;

        if (!parent.IsNone && Nodes.GetRef(parent).Layout.Style.Algorithm is LayoutAlgorithm.Cells { Host: { FrozenCells: > 0 } cells })
        {
            return new Vector2(cells.ShiftOf(node), 0);
        }

        if (SpanPinOf(node) is not null)
        {
            return new Vector2(SpanPin.ShiftOf(this, node), 0);
        }

        if (parent.IsNone || VirtualHostOf(parent) is not { StickyCount: > 0 } host)
        {
            return Vector2.Zero;
        }

        float shift = host.StuckShift(node);
        return host.Horizontal ? new Vector2(shift, 0) : new Vector2(0, shift);
    }

    /// <summary>
    /// Refuses a virtualized list on a box that zooms (design §7, "Gestures", the box's zoom): the list makes its rows for the
    /// viewport at a factor of 1.
    /// </summary>
    /// <param name="tree">The tree the box is in.</param>
    /// <param name="box">The box.</param>
    /// <exception cref="NotSupportedException">The box zooms.</exception>
    internal static void RefuseZoomedVirtualHost(UiTree tree, NodeHandle box)
    {
        if (tree.ZoomRangeOf(box) is not null)
        {
            throw new NotSupportedException(
                "A box that zooms does not take a virtualized list: the list makes its rows for the viewport at a factor of 1."
            );
        }
    }

    /// <summary>
    /// Makes a virtualized list the host of its box, or, with <see langword="null"/>, ends it.
    /// </summary>
    /// <param name="node">The box.</param>
    /// <param name="host">The list, or <see langword="null"/>.</param>
    internal void SetVirtualHost(NodeHandle node, IVirtualHost? host)
    {
        if (host is null)
        {
            _ = RowsOf(node)?.VirtualHosts.Remove(node);
        }
        else
        {
            MarkRows(node).VirtualHosts[node] = host;
        }
    }

    /// <summary>
    /// Makes a part the watcher of its node (<see cref="INodeWatcher"/>). A node has one watcher at most; freeing the node ends it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="watcher">The watcher.</param>
    /// <exception cref="InvalidOperationException">The node has another watcher.</exception>
    internal void SetNodeWatcher(NodeHandle node, INodeWatcher watcher)
    {
        WindowRows rows = MarkRows(node);
        if (rows.Watchers.TryGetValue(node, out INodeWatcher? other) && other != watcher)
        {
            throw new InvalidOperationException("A node has one watcher at most.");
        }

        rows.Watchers[node] = watcher;
    }

    /// <summary>
    /// Runs one round of the materialization stage on every virtualized list (design §3.4, "The frame's stages").
    /// </summary>
    /// <param name="round">The round of the frame, from 0: before the layout pass, then after each pass whose rows did not fill a
    /// list's range.</param>
    /// <returns>Whether a list made or took out a row, or must be laid out again since its length changed.</returns>
    internal bool Materialize(int round) => Materialize(MainWindow, round);

    /// <summary>
    /// Runs one round of the materialization stage on every virtualized list of a window, as <see cref="Materialize(int)"/> does for the
    /// main one.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="round">The round of the frame, from 0.</param>
    /// <returns>Whether a list made or took out a row, or must be laid out again since its length changed.</returns>
    internal bool Materialize(UiWindow window, int round)
    {
        WindowRows rows = window.Rows;

        // A table's rows let go of the cells kept outside the columns' range that nothing holds any longer, before the lists' rows
        // are made or taken out (design §3.4, "2 軸の仮想化の残り"): the focus or a KeepAlive signal changes with no layout.
        if (round == 0 && (rows.Columns.Count > 0 || rows.KeepingSpans.Count > 0))
        {
            LetGoOfCells(rows);
        }

        if (rows.VirtualHosts.Count == 0)
        {
            return false;
        }

        // A row made or taken out may make or end a list inside it: the lists are read into a list of their own first.
        rows.HostsToRun.Clear();
        foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
        {
            rows.HostsToRun.Add(pair.Key);
        }

        // Only a window with a list as long as its rows looks at the boxes around one.
        rows.HoldsPlaces = HasUnlimitedLists && AnyUnlimited(rows);
        if (rows.HoldsPlaces)
        {
            HoldPlaces(rows, round);
        }

        bool changed = false;
        foreach (NodeHandle node in rows.HostsToRun)
        {
            if (Nodes.IsAlive(node) && rows.VirtualHosts.TryGetValue(node, out IVirtualHost? host))
            {
                // A box whose own length the last pass took from a content length its rows then changed is laid out again from its
                // parent, as a change of its size is (design §3.4, "フレームの中の段", Issue #1188's item 5a).
                if (host.LengthChanged)
                {
                    host.LengthChanged = false;
                    Invalidation.MarkStages(this, node, DirtyFlags.Layout);
                    changed = true;
                }

                host.SizedByContent = false;
                changed |= host.Materialize(round);
            }
        }

        rows.HostsToRun.Clear();
        return changed;
    }

    // In one batch, so that the cells' windows change when every row has looked at its cells.
    private static void LetGoOfCells(WindowRows rows)
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            foreach (VirtualColumns columns in rows.Columns)
            {
                columns.LetGoOfCells();
            }

            for (int i = rows.KeepingSpans.Count - 1; i >= 0; i--)
            {
                rows.KeepingSpans[i].LetGoOfItems();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Records whether a virtualized list's row is kept outside the range (design §3.4, "The rows that leave the range"): the value
    /// its KeepAlive signal had when it last changed. A change asks for a frame, whose materialization takes the row out when it is
    /// false.
    /// </summary>
    /// <param name="node">The row's node.</param>
    /// <param name="keep">Whether to keep it.</param>
    internal void SetKeepAlive(NodeHandle node, bool keep)
    {
        if (_keepAlive.TryGetValue(node, out bool before) && before == keep)
        {
            return;
        }

        _keepAlive[node] = keep;
        WindowOf(node).NoteWork();
    }

    /// <summary>
    /// Returns whether a node is kept by its KeepAlive signal.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it is kept.</returns>
    internal bool KeepsAlive(NodeHandle node) => _keepAlive.Count > 0 && _keepAlive.TryGetValue(node, out bool keep) && keep;

    /// <summary>
    /// Returns whether a table's cell or a strip's item outside its range stays (design §3.4, "2 軸の仮想化の残り"): while it holds the
    /// focus, the pointer's capture, or a drag's source, or while its KeepAlive signal is true, a list's rule for its rows
    /// (VirtualBlock.Held, design §3.4, "範囲の外へ出た行").
    /// </summary>
    /// <param name="node">The cell's or the item's node.</param>
    /// <returns>Whether it stays.</returns>
    internal bool HoldsKept(NodeHandle node)
    {
        UiWindow window = WindowOf(node);
        NodeHandle focused = window.Focus.Focused;
        return (Nodes.IsAlive(focused) && IsInSubtree(focused, node)) || window.HoldsPointer?.Invoke(node) == true || KeepsAlive(node);
    }

    /// <summary>
    /// Creates a node of the current window (<see cref="CurrentWindow"/>) that is not in the tree yet. It needs a layout. A leaf with
    /// content has <paramref name="measure"/>, and may have <paramref name="intrinsicWidths"/>, which must agree with it.
    /// </summary>
    /// <param name="style">The layout style.</param>
    /// <param name="measure">The measure function of a leaf with content, or <see langword="null"/>.</param>
    /// <param name="intrinsicWidths">The content widths of a leaf with <paramref name="measure"/>, or <see langword="null"/>.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="intrinsicWidths"/> is given without <paramref name="measure"/>.</exception>
    public NodeHandle CreateNode(LayoutStyle style, MeasureFunc? measure = null, IntrinsicWidthsFunc? intrinsicWidths = null) =>
        CreateNode(CurrentWindow, style, measure, intrinsicWidths);

    /// <summary>
    /// Creates a node of a window, as <see cref="CreateNode(LayoutStyle, MeasureFunc?, IntrinsicWidthsFunc?)"/> does of the current one:
    /// for what makes a node where none is current.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="style">The layout style.</param>
    /// <param name="measure">The measure function of a leaf with content, or <see langword="null"/>.</param>
    /// <param name="intrinsicWidths">The content widths of a leaf with <paramref name="measure"/>, or <see langword="null"/>.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="intrinsicWidths"/> is given without <paramref name="measure"/>.</exception>
    internal NodeHandle CreateNode(UiWindow window, LayoutStyle style, MeasureFunc? measure = null, IntrinsicWidthsFunc? intrinsicWidths = null)
    {
        if (intrinsicWidths is not null && measure is null)
        {
            throw new ArgumentException("A node with intrinsic widths needs a measure function.", nameof(intrinsicWidths));
        }

        LayoutScale = window.Scale;
        var node = new UiNode
        {
            Layout = new LayoutState
            {
                Style = style,
                UsesPercentOfParentWidth = style.UsesPercentOfParentWidth,
                UsesPercentOfParentHeight = style.UsesPercentOfParentHeight,
                HasBox = LayoutEngine.TryResolveBox(this, in style, out ResolvedBox box),
                HasInset = style.Inset != default,
                HasKeywordLimits = style.HasSizingKeywordLimit,
                IsBare = style.IsBare,
                IsPlainGridItem = style.IsPlainGridItem,
                IsSubgrid = style.IsSubgrid,
                Line = style.Line,
                Measure = measure,
                IntrinsicWidths = intrinsicWidths,
                FirstBaseline = float.NaN,
                CacheGeneration = 1,
            },
            Dirty = new DirtyState
            {
                SelfDirty = DirtyFlags.Layout,
                SubtreeDirty = DirtyFlags.Layout,
                Window = window.Number,
            },
        };
        NodeHandle handle = Nodes.Allocate(in node);
        window.NodeMade();
        if (handle.Index >= _measures.Length)
        {
            Array.Resize(ref _measures, Math.Max(_measures.Length * 2, handle.Index + 1));
            Array.Resize(ref _overflows, _measures.Length);
        }

        _measures[handle.Index] = default;
        _measures[handle.Index].Box = box;

        // A slot used again would keep the freed node's edges as known (design §3.4.1).
        _overflows[handle.Index] = default;
        if (_madeAt is not null && CreationPlaces.IsActive)
        {
            KeepPlace(handle);
        }

        return handle;
    }

    /// <summary>
    /// Returns the line of the app's code that made a node, for the developer tools (design §12.6).
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>The line, or <see langword="null"/> when none is known: XylemUI made it by itself, the build has no lines, or the tools do not run.</returns>
    internal ChangePlace? PlaceOf(NodeHandle node) => _madeAt is { } places && node.Index < places.Length ? places[node.Index] : null;

    /// <summary>
    /// Gets a value indicating whether a node of the tree was ever told to be the app's (<see cref="MarkMadeByApp"/>): in a build
    /// without the lines, none is.
    /// </summary>
    internal bool KnowsAppParts { get; private set; }

    /// <summary>
    /// Returns whether a call in the app's code returned a node, and XylemUI did not make it inside a part by itself.
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>Whether it did.</returns>
    internal bool IsMadeByApp(NodeHandle node) => node.Index < _madeByApp.Length && _madeByApp[node.Index];

    /// <summary>
    /// Tells that a call in the app's code returned a node (<see cref="CreationPlaces.Made"/>).
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    internal void MarkMadeByApp(NodeHandle node)
    {
        // A tree made while no lines were kept has no table.
        if (node.Index < _madeByApp.Length)
        {
            _madeByApp[node.Index] = true;
            KnowsAppParts = true;
        }
    }

    // By the slot alone: the node that takes a freed one writes its own place over the last.
    private void KeepPlace(NodeHandle node)
    {
        if (node.Index >= _madeAt!.Length)
        {
            Array.Resize(ref _madeAt, Math.Max(_madeAt.Length * 2, node.Index + 1));
            Array.Resize(ref _madeByApp, _madeAt.Length);
        }

        _madeByApp[node.Index] = false;

        _madeAt[node.Index] = CreationPlaces.Now;
    }

    /// <summary>
    /// Creates a text leaf that is not in the tree yet, with no text: it measures its text with the tree's
    /// <see cref="TextContext"/> (design §3.2, "Text leaves"). It needs a layout.
    /// </summary>
    /// <param name="style">The layout style.</param>
    /// <param name="textStyle">The text style.</param>
    /// <param name="own">The fields of <paramref name="textStyle"/> that are the leaf's own (design §3.2, "The text style a container
    /// gives"): every field by default, so that the leaf takes nothing from its ancestors. The other fields take their ancestors'
    /// values when the leaf is put in the tree, or the defaults of text, which they hold until then.</param>
    /// <returns>The leaf.</returns>
    /// <exception cref="InvalidOperationException">The tree has no <see cref="TextContext"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The text style's size or line height is out of its range.</exception>
    /// <exception cref="ArgumentException">The text style's language is the default value.</exception>
    public NodeHandle CreateTextNode(LayoutStyle style, TextStyle textStyle, TextStyleFields own = TextStyleFields.All)
    {
        if (Text is null)
        {
            throw new InvalidOperationException("The UI tree has no text context, so it cannot measure a text leaf.");
        }

        TextStyle.Validate(in textStyle, nameof(textStyle));
        NodeHandle handle = CreateNode(style);
        ref UiNode created = ref Nodes.GetRef(handle);
        created.Text = new TextLeaf(in textStyle)
        {
            OwnAlignment = (own & TextStyleFields.Alignment) != 0,
            OwnSpacing = (own & TextStyleFields.Spacing) != 0,
            OwnReadingOrder = (own & TextStyleFields.ReadingOrder) != 0,
        };
        created.TextOwnFields = own;
        return handle;
    }

    /// <summary>
    /// Writes the text of a text leaf. A text equal to the one there changes nothing; another drops the leaf's caches and marks
    /// its layout, as a change of content (row L5).
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    public void SetText(NodeHandle node, ReadOnlySpan<char> text)
    {
        if (TextLeafOf(node).SetContent(text))
        {
            Invalidation.Invalidate(this, node, ChangeKind.TextContent);
        }
    }

    /// <summary>
    /// Replaces the text style of a text leaf, every field of it but the color as the leaf's own: the leaf takes no field of a
    /// style from its ancestors after, and keeps the alignment of its lines (design §4.12), which a style does not hold (design §3.2, "The text style a container gives"), and its line height stays the multiple given. The color
    /// replaces the leaf's, as <see cref="SetTextColor"/> does, so the later of the two wins; a <see langword="null"/> color takes
    /// the ancestors' again. A style equal to the one there changes nothing; one whose font, size, language, or line height
    /// differs drops the leaf's caches and marks its layout, as a change of content (row L5); one whose color or shadows alone
    /// differ keeps the caches and marks the leaf to be drawn again, with no layout (rows T15 and T14).
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="style">The text style.</param>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size or the line height is out of its range.</exception>
    /// <exception cref="ArgumentException">The language is the default value.</exception>
    public void SetTextStyle(NodeHandle node, TextStyle style)
    {
        TextStyle.Validate(in style, nameof(style));
        TextLeaf leaf = TextLeafOf(node);
        if (TriedStyles.IsActive && _tried is { } tried)
        {
            style = style with
            {
                Font = style.Font with { Weight = tried.Keep<FontWeight?>(node, StyleSlot.FontWeight, style.Font.Weight) ?? style.Font.Weight },
                Size = tried.Keep<float?>(node, StyleSlot.FontSize, style.Size) ?? style.Size,
                Color = tried.Keep(node, StyleSlot.Foreground, style.Color),
            };
        }

        // A style holds no alignment of the lines (design §4.12): the leaf keeps taking its ancestors', or keeps its own.
        Nodes.GetRef(node).TextOwnFields = TextStyleFields.All;
        if (_textStyles is { OwnLineHeights.Count: > 0 } tables)
        {
            _ = tables.OwnLineHeights.Remove(node);
        }

        TextStyleChange change = leaf.SetStyle(in style);
        if (change != TextStyleChange.Same)
        {
            Invalidation.Invalidate(this, node, change == TextStyleChange.Layout ? ChangeKind.Font : ChangeKind.Color);
        }
    }

    /// <summary>
    /// Returns the text style of a text leaf as <see cref="SetTextStyle"/> takes it (design §3.2, row T15): the font, size,
    /// language, and line height the leaf takes, and its own color and shadows (<see cref="TextLeaf.Color"/>,
    /// <see cref="TextLeaf.Shadows"/>), so that a style read here,
    /// changed by <c>with</c>, and written back keeps what a <c>Foreground</c> or an earlier style gave the leaf.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <returns>The style.</returns>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    internal TextStyle TextStyleOf(NodeHandle node)
    {
        TextLeaf leaf = TextLeafOf(node);
        TextStyleKey key = leaf.Style;
        return new TextStyle(key.Font, key.Size, key.Language, key.LineHeight, leaf.Color, leaf.Shadows);
    }

    /// <summary>
    /// Sets how many lines high a text leaf's content is (design §13.1, "Fields that grow with their content"): at least
    /// <paramref name="min"/> lines of its style's font and at most <paramref name="max"/>, the lines past it overflowing its box.
    /// Other limits drop the leaf's caches and mark its layout.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="min">The fewest lines, at least 1.</param>
    /// <param name="max">The most lines, at least <paramref name="min"/>; 0 for no limit.</param>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    internal void SetTextLineLimits(NodeHandle node, int min, int max)
    {
        TextLeaf leaf = Nodes.GetRef(node).Text ?? throw new InvalidOperationException("Only a text node has line limits.");
        if (leaf.SetLineLimits(min, max))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Font);
        }
    }

    /// <summary>
    /// Sets the language of a text leaf's text, which chooses its fonts (design §4.5), as its own: a change of the locale no longer
    /// gives it another (design §4.11). The same language changes nothing; another drops the leaf's caches and marks its layout.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="language">The language.</param>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    internal void SetTextLanguage(NodeHandle node, TextLanguage language)
    {
        TextLeaf leaf = Nodes.GetRef(node).Text ?? throw new InvalidOperationException("Only a text node has a language.");
        if (language.Handle == 0)
        {
            throw new ArgumentException("The language is the default value; use TextLanguage.FromTag.", nameof(language));
        }

        leaf.OwnLanguage = true;
        if (leaf.SetStyle(leaf.Style with { Language = language }))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Font);
        }
    }

    /// <summary>
    /// Drops the caches of every text leaf and marks it, as a change of font, and marks every node with a draw function to be
    /// drawn again: a font registered since (design §4.5, "App fonts") may be the one a leaf's family resolves to now. The marks ask
    /// for a frame.
    /// </summary>
    internal void MeasureTextAgain()
    {
        FontChanges++;
        MeasureTextAgainCore();
    }

    // One effect for each locale that text of the default language was made under in a window, in a scope of its own: it keeps the locale's
    // language, and gives it to the leaves made under that locale when it changes. It reads the locale itself, so the effect that
    // makes a text (a row of a list) does not run again for a change of the locale. The scope is under the window's root scope, or,
    // in a tree with no window, under the scope of the text; it goes when the locale's last leaf is freed, or with the scope above
    // it, and the entry with it (Flutter's InheritedElement, which drops a dependent that goes: framework.dart line 6398).
    private LocaleLeaves WatchLocale(UiWindow window, IReadOnlySignal<Locale> source)
    {
        var leaves = new LocaleLeaves(source);
        window.LocaleLeaves[source] = leaves;
        void Watch()
        {
            Scope.OnCleanup(() => DropLocale(window, leaves));
            _ = Effect.Create(() =>
            {
                Locale locale = source.Get();
                var text = new LocaleText(TextLanguage.FromTag(locale.ToLanguageTag()), Localization.DirectionOf(locale) == Direction.Rtl);
                LocaleText before = leaves.Text;
                bool known = leaves.Known;
                leaves.Text = text;
                leaves.Known = true;
                if (known && (before.Language != text.Language || before.RightToLeft != text.RightToLeft))
                {
                    ShapeDefaultTextAgain(leaves, text);
                }
            });
        }

        leaves.Scope = Scope.CreateUnder(Scope.IsAlive(window.LocaleScope) ? window.LocaleScope.Value : Scope.CurrentRef, Watch, nameof(WatchLocale));
        return leaves;
    }

    // The locale's scope went: its entry goes, and text made later under the same locale makes the effect again. A leaf left (in a
    // tree with no window, made in another scope) keeps its language and is shaped again no more, as before row LC5.
    private static void DropLocale(UiWindow window, LocaleLeaves leaves)
    {
        leaves.Dropped = true;
        if (window.LocaleLeaves.TryGetValue(leaves.Source, out LocaleLeaves? kept) && ReferenceEquals(kept, leaves))
        {
            _ = window.LocaleLeaves.Remove(leaves.Source);
        }

        if (ReferenceEquals(window.LastLocale, leaves))
        {
            window.LastLocale = null;
        }
    }

    // A text leaf is freed: it leaves its locale's leaves, and the last leaf's going disposes the locale's scope.
    private static void ForgetLocale(NodeHandle node, TextLeaf leaf)
    {
        LocaleLeaves leaves = leaf.LocaleLeaves!;
        leaf.LocaleLeaves = null;
        if (leaves.Dropped)
        {
            return;
        }

        leaves.Remove(node);
        if (leaves.Count == 0)
        {
            Scope.Dispose(leaves.Scope);
        }
    }

    // Gives the leaves made under a locale its new language, unless they have their own, and its direction (design §4.12, "The
    // direction of writing"), which a leaf of its own language follows too: so a leaf given a language stays among the leaves.
    private void ShapeDefaultTextAgain(LocaleLeaves leaves, LocaleText text)
    {
        foreach (int index in leaves.Nodes)
        {
            _ = Nodes.TryGetHandleAt(index, out NodeHandle node);
            TextLeaf leaf = Nodes.GetRef(node).Text!;
            bool shaped = !leaf.OwnLanguage && leaf.SetStyle(leaf.Style with { Language = text.Language });
            bool placed = leaf.SetPlacement(leaf.Alignment, text.RightToLeft);
            if (shaped || placed)
            {
                Invalidation.Invalidate(this, node, shaped ? ChangeKind.Font : ChangeKind.Layout);
            }
        }
    }

    /// <summary>
    /// The text leaves made under a locale that sets no language of their own, with the locale's language and direction, and the
    /// scope of the effect that gives them a new one (design §4.11, "Shaping again"): Flutter's list of an InheritedElement's
    /// dependents (<c>framework.dart</c> line 6269), which a change tells alone (line 6427).
    /// </summary>
    /// <param name="source">The locale.</param>
    internal sealed class LocaleLeaves(IReadOnlySignal<Locale> source)
    {
        /// <summary>
        /// Gets the locale.
        /// </summary>
        public IReadOnlySignal<Locale> Source { get; } = source;

        /// <summary>
        /// Gets or sets the locale's language and direction.
        /// </summary>
        public LocaleText Text { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether <see cref="Text"/> was read from the locale.
        /// </summary>
        public bool Known { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the locale's scope went, so that the leaves left are walked no more.
        /// </summary>
        public bool Dropped { get; set; }

        /// <summary>
        /// Gets or sets the scope of the locale's effect.
        /// </summary>
        public ScopeHandle Scope { get; set; }

        /// <summary>
        /// Gets the slots of the leaves in the tree's arena: a set, so that a leaf freed leaves it at once with no place kept in the
        /// leaf, which design §3.2 keeps from growing (a place of 4 bytes made each leaf 8 bytes larger). An entry is 16 bytes (the
        /// slot, its hash, the next entry's number, and the bucket), against 24 for a list of handles (16) with the place in the leaf
        /// (8); a slot is a live leaf's alone, as the leaf leaves the set when it is freed.
        /// </summary>
        public HashSet<int> Nodes { get; } = [];

        /// <summary>
        /// Gets the number of leaves.
        /// </summary>
        public int Count => Nodes.Count;

        /// <summary>
        /// Adds a leaf.
        /// </summary>
        /// <param name="node">The leaf.</param>
        public void Add(NodeHandle node) => _ = Nodes.Add(node.Index);

        /// <summary>
        /// Removes a leaf.
        /// </summary>
        /// <param name="node">The leaf.</param>
        public void Remove(NodeHandle node) => _ = Nodes.Remove(node.Index);
    }

    /// <summary>
    /// The language of a locale's text and whether it runs right to left.
    /// </summary>
    /// <param name="language">The language.</param>
    /// <param name="rightToLeft">Whether the text runs right to left.</param>
    internal readonly struct LocaleText(TextLanguage language, bool rightToLeft)
    {
        /// <summary>
        /// Gets the language.
        /// </summary>
        public TextLanguage Language { get; } = language;

        /// <summary>
        /// Gets a value indicating whether the text runs right to left.
        /// </summary>
        public bool RightToLeft { get; } = rightToLeft;
    }

    private void MeasureTextAgainCore()
    {
        for (int index = 0; index < Nodes.SlotCount; index++)
        {
            if (!Nodes.TryGetHandleAt(index, out NodeHandle node))
            {
                continue;
            }

            ref UiNode value = ref Nodes.GetRef(node);
            if (value.Text is { } leaf)
            {
                leaf.DropCaches();
                Invalidation.Invalidate(this, node, ChangeKind.Font);
            }
            else if (value.Visual?.Draw is not null)
            {
                Invalidation.Invalidate(this, node, ChangeKind.Color);
            }
        }
    }

    /// <summary>
    /// Sets the shadow under a node's box; equal to the one there, nothing changes. Another marks the node to be drawn again,
    /// with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="shadow">The shadow, or <see langword="null"/> for none.</param>
    public void SetShadow(NodeHandle node, BoxShadow? shadow)
    {
        shadow = Shown(node, StyleSlot.Shadow, shadow);
        NodeVisual visual = VisualOf(node);
        if (visual.Shadow != shadow)
        {
            visual.Shadow = shadow;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets a node's background; equal to the one there, nothing changes. Another marks the node to be drawn again, with no
    /// layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="background">The background, or <see langword="null"/> for none.</param>
    public void SetBackground(NodeHandle node, Paint? background)
    {
        background = Shown(node, StyleSlot.Background, background);
        NodeVisual visual = VisualOf(node);
        if (visual.Background != background)
        {
            visual.Background = background;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the corner radii of a node's box; equal to the ones there, nothing changes. Others mark the node to be drawn again,
    /// with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="radii">The corner radii.</param>
    public void SetCornerRadii(NodeHandle node, CornerRadii radii)
    {
        radii = Shown(node, StyleSlot.CornerRadius, radii);
        NodeVisual visual = VisualOf(node);
        if (visual.Radii != radii)
        {
            visual.Radii = radii;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the paint of a node's border, which is drawn at the widths of its <see cref="LayoutStyle.Border"/>; equal to the one
    /// there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="paint">The border's paint, or <see langword="null"/> for no border.</param>
    public void SetBorderPaint(NodeHandle node, Paint? paint)
    {
        paint = Shown(node, StyleSlot.BorderPaint, paint);
        NodeVisual visual = VisualOf(node);
        if (visual.BorderPaint != paint)
        {
            visual.BorderPaint = paint;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets a node's draw function. The same delegate instance as the one there changes nothing (delegates compare by reference,
    /// so a caller hands the same instance on); another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="draw">The draw function, or <see langword="null"/> for none.</param>
    public void SetDraw(NodeHandle node, DrawFunc? draw)
    {
        NodeVisual visual = VisualOf(node);
        if (!ReferenceEquals(visual.Draw, draw))
        {
            visual.Draw = draw;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the selection a text leaf draws (design §4.10, "Drawing"): the range of its text, from <paramref name="start"/> to
    /// <paramref name="end"/> in UTF-16 code units, with its colors; an empty range draws none. Equal to the one there, nothing
    /// changes. Another marks the leaf to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="start">The first code unit of the range.</param>
    /// <param name="end">The end of the range; at or before <paramref name="start"/>, no selection.</param>
    /// <param name="background">The color behind the selected glyphs; <see langword="null"/> for the OS's
    /// (<see cref="TextEditing"/>), read when the leaf is drawn.</param>
    /// <param name="foreground">The color of the selected glyphs; <see langword="null"/> for the OS's.</param>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    internal void SetTextSelection(NodeHandle node, int start, int end, Color? background, Color? foreground)
    {
        TextLeaf leaf = TextLeafOf(node);
        if (leaf.Selection is null && end <= start)
        {
            return;
        }

        leaf.Selection ??= new LeafSelection();
        if (leaf.Selection.Set(start, end, background, foreground))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Returns a text leaf's selection, made the first time (design §4.10): a selection area keeps its place in it.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <returns>The leaf's selection.</returns>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    internal LeafSelection TextSelectionOf(NodeHandle node) => TextLeafOf(node).Selection ??= new LeafSelection();

    /// <summary>
    /// Sets a text leaf's own color for its text, or <see langword="null"/> to take the color its ancestors resolve; equal to the
    /// one there, nothing changes. Another marks the leaf to be drawn again, with no layout. It writes the color
    /// <see cref="SetTextStyle"/> writes, so the later of the two wins.
    /// </summary>
    /// <param name="node">The text leaf.</param>
    /// <param name="color">The text color, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">The node is not a text leaf.</exception>
    public void SetTextColor(NodeHandle node, Color? color)
    {
        TextLeaf leaf = TextLeafOf(node);
        color = Shown(node, StyleSlot.Foreground, color);
        if (leaf.Color != color)
        {
            leaf.Color = color;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the color that the text leaves of a node's subtree take when they have none of their own, or <see langword="null"/> to
    /// take the parent's; equal to the one there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="color">The text color for the subtree, or <see langword="null"/>.</param>
    public void SetForeground(NodeHandle node, Color? color)
    {
        color = Shown(node, StyleSlot.Foreground, color);
        NodeVisual visual = VisualOf(node);
        if (visual.Foreground != color)
        {
            visual.Foreground = color;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the shadows of text (design §4.8, row T14): a text leaf's own, or those the text leaves of another node's subtree take when
    /// they have none of their own; <see langword="null"/> takes the parent's. Equal to those there, nothing changes. Others mark the node
    /// to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="shadows">The shadows, <see cref="TextShadows.None"/> for no shadow, or <see langword="null"/>.</param>
    public void SetTextShadows(NodeHandle node, TextShadows? shadows)
    {
        if (Nodes.GetRef(node).Text is { } leaf)
        {
            if (TextShadows.Same(leaf.Shadows, shadows))
            {
                return;
            }

            leaf.Shadows = shadows;
        }
        else
        {
            NodeVisual visual = VisualOf(node);
            if (TextShadows.Same(visual.TextShadows, shadows))
            {
                return;
            }

            visual.TextShadows = shadows;
        }

        Invalidation.Invalidate(this, node, ChangeKind.Color);
    }

    /// <summary>
    /// Sets the opacity of a node and its subtree; equal to the one there, nothing changes. Another marks the node to be drawn
    /// again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="opacity">The opacity, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="opacity"/> is not a number from 0 to 1.</exception>
    public void SetOpacity(NodeHandle node, float opacity)
    {
        CheckOpacity(opacity, nameof(opacity));
        opacity = Shown(node, StyleSlot.Opacity, opacity);
        NodeVisual visual = VisualOf(node);
        if (visual.Opacity != opacity)
        {
            visual.Opacity = opacity;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the transform of a node and its subtree, about the center of the node's border box, or <see langword="null"/> for
    /// none; equal to the one there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="transform">The transform, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException">An element of <paramref name="transform"/> is not a finite number.</exception>
    public void SetTransform(NodeHandle node, Matrix3x2? transform)
    {
        CheckTransform(transform, nameof(transform));
        NodeVisual visual = VisualOf(node);
        if (visual.Transform != transform)
        {
            visual.Transform = transform;
            Invalidation.Invalidate(this, node, ChangeKind.Color);

            // The node's box and its subtree's move for assistive technology too, as a layout that moves the node marks it.
            MarkAccessibility(node);
        }
    }

    /// <summary>
    /// Sets the rounded rectangle cut out of a node and its subtree, from the node's border box (design §5.0, "The clip that cuts
    /// out", row R11), in place of the one there; a width or a height of 0 cuts out nothing. Equal to the one there, nothing
    /// changes. Another marks the node to be drawn and hit tested again, with no layout (<see cref="ChangeKind.Clip"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="box">The rectangle, in logical pixels from the top left of the node's border box.</param>
    /// <param name="radii">The radius of each corner.</param>
    public void SetClipOut(NodeHandle node, Rect box, CornerRadii radii)
    {
        // A node with no look and no cut-out is given no look for a cut-out of nothing.
        NodeClipOut? old = Nodes.GetRef(node).Visual?.ClipOut;
        bool empty = box.Width == 0 || box.Height == 0;
        if (empty ? old is null : old is not null && old.Box == box && old.Radii == radii)
        {
            return;
        }

        VisualOf(node).ClipOut = empty ? null : new NodeClipOut(box, radii);
        Invalidation.Invalidate(this, node, ChangeKind.Clip);
    }

    /// <summary>
    /// Sets the path a node and its subtree are cut to (design §5.0, "An element's clip to a path", row R5), in place of the path or the
    /// shape there. The same path, not written again since, changes nothing. Another marks the node to be drawn and hit tested again, with
    /// no layout (<see cref="ChangeKind.Clip"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="path">The path, in logical pixels from the top left of the node's border box; <see langword="null"/> for none.</param>
    public void SetClip(NodeHandle node, PathGeometry? path)
    {
        if (path is null && Nodes.GetRef(node).Visual?.Clips is null)
        {
            return;
        }

        if (VisualOf(node).SetClipPath(path))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Clip);
        }
    }

    /// <summary>
    /// Sets the function that writes the path a node and its subtree are cut to for the size of its border box, in place of the path or the
    /// function there. The draw stage calls it. The same function and rule change nothing.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="shape">The function.</param>
    /// <param name="fillRule">Which points are inside the path.</param>
    public void SetClip(NodeHandle node, ClipShape shape, FillRule fillRule)
    {
        if (VisualOf(node).SetClipShape(shape, fillRule))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Clip);
        }
    }

    /// <summary>
    /// Sets the width and the height the draw stage reads as a node's own box in place of its layout's (design §5.0, "The drawn
    /// size", row R14): its shadow, background, and border, the box its draw function takes, the center of its transform, the clip of
    /// its content, its cut-out, its hit region, and its box for assistive technology. The box keeps the layout's top left, and the
    /// layout, the children's places in it, and the scroll range do not change. An axis given NaN keeps the layout's; NaN on both
    /// removes the drawn size. Equal to the one there, nothing changes. Another marks the node to be drawn and hit tested again, and
    /// its box for assistive technology, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="width">The width in logical pixels, or NaN for the layout's.</param>
    /// <param name="height">The height in logical pixels, or NaN for the layout's.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is negative or
    /// infinite.</exception>
    internal void SetDrawnSize(NodeHandle node, float width, float height)
    {
        CheckDrawnLength(width, nameof(width));
        CheckDrawnLength(height, nameof(height));
        NodeDrawnSize? old = Nodes.GetRef(node).Visual?.DrawnSize;
        bool none = float.IsNaN(width) && float.IsNaN(height);
        if (none ? old is null : old is not null && old.Width.Equals(width) && old.Height.Equals(height))
        {
            return;
        }

        NodeVisual visual = VisualOf(node);
        if (none)
        {
            visual.DrawnSize = null;
        }
        else
        {
            NodeDrawnSize drawn = visual.DrawnSize ??= new NodeDrawnSize();
            (drawn.Width, drawn.Height) = (width, height);
        }

        Invalidation.Invalidate(this, node, ChangeKind.Clip);

        // The node's box changes for assistive technology too, as a layout that resizes the node marks it.
        MarkAccessibility(node);
    }

    /// <summary>
    /// Returns a node's own box as the draw stage reads it: its layout's box, with its drawn size on each axis that has one
    /// (<see cref="SetDrawnSize"/>).
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The box, in its parent's coordinates.</returns>
    internal Rect DrawnRectOf(NodeHandle node)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        return n.Visual?.DrawnSize is { } drawn ? drawn.Apply(n.Layout.Rect) : n.Layout.Rect;
    }

    /// <summary>
    /// Returns a node's border box in the window's logical pixels, as the frame draws it (its drawn size included, row R14):
    /// its position in each parent, the scroll positions of the scroll containers above it, and the transforms of its own and
    /// its ancestors' looks, up to its render root. A transformed box is the rectangle around its corners.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The box.</returns>
    internal Rect WindowBoxOf(NodeHandle node)
    {
        Rect rect = DrawnRectOf(node);
        Span<Vector2> corners = [new(0, 0), new(rect.Width, 0), new(0, rect.Height), new(rect.Width, rect.Height)];
        for (NodeHandle at = node; !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            ref UiNode n = ref Nodes.GetRef(at);
            Rect box = DrawnRectOf(at);
            var origin = new Vector2(box.X, box.Y) + StuckShiftOf(at);
            Matrix3x2? transform = n.Visual?.Transform;
            var center = new Vector2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f));
            for (int c = 0; c < corners.Length; c++)
            {
                Vector2 p = corners[c] + origin;
                if (transform is { } matrix)
                {
                    p = Vector2.Transform(p - center, matrix) + center;
                }

                corners[c] = IntoParent(at, p);
            }
        }

        Vector2 min = Vector2.Min(Vector2.Min(corners[0], corners[1]), Vector2.Min(corners[2], corners[3]));
        Vector2 max = Vector2.Max(Vector2.Max(corners[0], corners[1]), Vector2.Max(corners[2], corners[3]));
        return new Rect(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    private static void CheckDrawnLength(float length, string name)
    {
        if (length < 0 || float.IsInfinity(length))
        {
            throw new ArgumentOutOfRangeException(name, length, "A drawn length is NaN, or a finite number of 0 or more.");
        }
    }

    /// <summary>
    /// Sets what the hovered state lays over a node's look, or <see langword="null"/> for nothing; equal to the one there, nothing
    /// changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The hovered look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetHoveredStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        if (TriedStyles.IsActive && _tried is { } tried)
        {
            style = tried.Keep(node, StyleSlot.Hovered, style);
        }

        PseudoStyles states = StatesOf(node);
        if (states.Hovered != style)
        {
            states.Hovered = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the pressed state lays over a node's hovered look, or <see langword="null"/> for nothing; equal to the one there,
    /// nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The pressed look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetPressedStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        if (TriedStyles.IsActive && _tried is { } tried)
        {
            style = tried.Keep(node, StyleSlot.Pressed, style);
        }

        PseudoStyles states = StatesOf(node);
        if (states.Pressed != style)
        {
            states.Pressed = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the checked state lays over a node's own look, under its hovered look, or <see langword="null"/> for nothing; equal
    /// to the one there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The checked look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetCheckedStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        RareStyles states = RareStatesOf(node);
        if (states.Checked != style)
        {
            states.Checked = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the selected state lays over a node's checked look, under its hovered look, or <see langword="null"/> for nothing;
    /// equal to the one there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The selected look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetSelectedStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        RareStyles states = RareStatesOf(node);
        if (states.Selected != style)
        {
            states.Selected = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the open state lays over a node's pressed look, or <see langword="null"/> for nothing; equal to the one there,
    /// nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The open look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetOpenStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        RareStyles states = RareStatesOf(node);
        if (states.Open != style)
        {
            states.Open = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the drag-over state lays over a node's open look, or <see langword="null"/> for nothing; equal to the one there,
    /// nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The drag-over look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetDragOverStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        RareStyles states = RareStatesOf(node);
        if (states.DragOver != style)
        {
            states.DragOver = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    // The node's looks of the rare states, made the first time one is set.
    private RareStyles RareStatesOf(NodeHandle node)
    {
        PseudoStyles states = StatesOf(node);
        return states.Rare ??= new RareStyles();
    }

    /// <summary>
    /// Adds a pointer handler to a node (design §7, "Pointer input"). The node then writes a hit region, so it is drawn again.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of a routed event.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="passive">Whether the handler leaves the node out of the nodes a press belongs to, for the walk of the window's
    /// control areas (<see cref="NodeInput.TakesPress"/>, design §6.0.2).</param>
    public void AddPointerHandler(NodeHandle node, PointerEventKind kind, EventPhase phase, PointerHandler handler, bool passive = false)
    {
        ArgumentNullException.ThrowIfNull(handler);
        InputOf(node).Add(new HandlerEntry(kind, phase, handler, Scope.CurrentRef, passive));
        Invalidation.Invalidate(this, node, ChangeKind.Color);

        // A click handler makes the node clickable to assistive technology (design §4.4.1).
        if (kind == PointerEventKind.Click)
        {
            MarkAccessibilitySelf(node);
        }
    }

    /// <summary>
    /// Removes the first pointer handler of a node added with the same kind, phase, and delegate; the node is drawn again when one
    /// was there.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of a routed event.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>Whether a handler was removed.</returns>
    public bool RemovePointerHandler(NodeHandle node, PointerEventKind kind, EventPhase phase, PointerHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (Nodes.GetRef(node).Input is not { } input || !input.Remove(kind, phase, handler))
        {
            return false;
        }

        Invalidation.Invalidate(this, node, ChangeKind.Color);

        // The node may stop being clickable to assistive technology (design §4.4.1).
        if (kind == PointerEventKind.Click)
        {
            MarkAccessibilitySelf(node);
        }

        return true;
    }

    /// <summary>
    /// Sets the cursor over a node and its descendants that set none, or <see langword="null"/> for none; equal to the one there,
    /// nothing changes. Another marks the node to be drawn again, as whether it writes a hit region may change.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="cursor">The cursor, or <see langword="null"/> for none.</param>
    public void SetCursor(NodeHandle node, CursorKind? cursor)
    {
        NodeInput input = InputOf(node);
        if (input.Cursor != cursor)
        {
            input.Cursor = cursor;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets what a node stands for to the OS in a window drawn without the OS's title bar (design §6.0.2, "領域の印"); equal to the
    /// mark there, nothing changes. Another marks the node to be drawn again, since a marked node writes a hit region.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="area">The mark.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="area"/> is not one of the values of
    /// <see cref="WindowControlArea"/>.</exception>
    public void SetWindowControlArea(NodeHandle node, WindowControlArea area)
    {
        if (area is < WindowControlArea.Drag or > WindowControlArea.Close)
        {
            ThrowHelper.ThrowNotAWindowControlArea(area);
        }

        NodeInput input = InputOf(node);
        if (input.WindowControl != area)
        {
            input.WindowControl = area;
            if (input.IsWindowButton)
            {
                WindowOf(node).NoteWindowButton(node);
            }

            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Returns the top node above a node, or the node itself: the window's root, a popup's root, or the top of what is in no window.
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>The top node.</returns>
    internal NodeHandle TopOf(NodeHandle node)
    {
        NodeHandle top = node;
        for (NodeHandle at = node; !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            top = at;
        }

        return top;
    }

    /// <summary>
    /// Sets whether a node writes a hit region with no handler, so that the pointer does not reach the nodes behind it; equal to the
    /// value there, nothing changes. Another marks the node to be drawn again.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="blocks">Whether the node blocks the pointer.</param>
    public void SetBlocksPointer(NodeHandle node, bool blocks)
    {
        NodeInput input = InputOf(node);
        if (input.BlocksPointer != blocks)
        {
            input.BlocksPointer = blocks;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets what the focus-within state lays over a node's pressed look, or <see langword="null"/> for nothing; equal to the one
    /// there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The focus-within look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetFocusWithinStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        FocusStyles states = FocusStatesOf(node);
        if (states.FocusWithin != style)
        {
            states.FocusWithin = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the focused state lays over a node's focus-within look, or <see langword="null"/> for nothing; equal to the one
    /// there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The focused look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetFocusedStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        FocusStyles states = FocusStatesOf(node);
        if (states.Focused != style)
        {
            states.Focused = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets what the focus-visible state lays over a node's focused look, or <see langword="null"/> for nothing; equal to the one
    /// there, nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The focus-visible look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetFocusVisibleStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        FocusStyles states = FocusStatesOf(node);
        if (states.FocusVisible != style)
        {
            states.FocusVisible = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Adds a key handler to a node (design §7, "Keys and the focus"). The node writes no hit region for it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    public void AddKeyHandler(NodeHandle node, KeyEventKind kind, EventPhase phase, KeyHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        InputOf(node).Add(new KeyHandlerEntry(kind, phase, handler, Scope.CurrentRef));
    }

    /// <summary>
    /// Removes the first key handler of a node added with the same kind, phase, and delegate.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>Whether a handler was removed.</returns>
    public bool RemoveKeyHandler(NodeHandle node, KeyEventKind kind, EventPhase phase, KeyHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Nodes.GetRef(node).Input is { } input && input.Remove(kind, phase, handler);
    }

    /// <summary>
    /// Sets what a node calls itself for the key bindings (design §7, "Shortcuts and actions"). A node has two contexts, the
    /// one of the part that made it and the one the app gave it; the conditions see them as one, so that a context the app gives
    /// a part's node does not take the part's away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="context">The context, as <c>Editor mode = full</c>; <see langword="null"/> or empty for none.</param>
    /// <param name="part">Whether it is the context of the part that made the node; otherwise the app's.</param>
    /// <exception cref="FormatException">The text is not a context.</exception>
    public void SetKeyContext(NodeHandle node, string? context, bool part = false)
    {
        if (string.IsNullOrWhiteSpace(context))
        {
            if (Nodes.GetRef(node).Input is { } input && (part ? input.PartKeyContext : input.AppKeyContext) is not null)
            {
                input.SetKeyContext(null, part);
                WindowOf(node).Actions.RouteChanged(node);
            }

            return;
        }

        InputOf(node).SetKeyContext(KeyContext.Parse(context), part);

        // The rows whose conditions hold on the routes through the node may be others now (KeyBindingFor).
        WindowOf(node).Actions.RouteChanged(node);
    }

    /// <summary>
    /// Sets the context of the part that made a node to one already read, as <see cref="SetKeyContext"/> does with its text: a part
    /// that swaps two contexts while a state holds reads each once (design §7.3, the flag <c>candidates</c>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="context">The context; <see langword="null"/> for none.</param>
    internal void SetPartKeyContext(NodeHandle node, KeyContext? context)
    {
        if (ReferenceEquals(Nodes.GetRef(node).Input?.PartKeyContext, context))
        {
            return;
        }

        InputOf(node).SetKeyContext(context, part: true);
        WindowOf(node).Actions.RouteChanged(node);
    }

    /// <summary>
    /// Adds a handler of an action to a node (design §7, "Shortcuts and actions"). The node writes no hit region for it. The
    /// action's group of default rows and actions is registered with it (<see cref="IAction.RegisterGroup"/>).
    /// </summary>
    /// <typeparam name="TAction">The type of the action.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="derived">Whether the handler is also called for the types derived from the action's.</param>
    /// <param name="can">What answers whether the handler can take an action now; <see langword="null"/> when it always can.</param>
    public void AddActionHandler<TAction>(
        NodeHandle node,
        EventPhase phase,
        ActionHandler<TAction> handler,
        bool derived = false,
        Func<TAction, bool>? can = null
    )
        where TAction : class, IAction
    {
        ArgumentNullException.ThrowIfNull(handler);

        // A handler of a part's action brings the part's group, its actions and default rows, the first time (design §7, "アプリが受ける
        // 部品の動作"); later it reads one static field.
        TAction.RegisterGroup();
        InputOf(node).Add(new ActionHandlerEntry<TAction>(phase, handler, Scope.CurrentRef, derived, can));
        WindowOf(node).Actions.RouteChanged(node);
    }

    /// <summary>
    /// Removes the first handler of an action of a node added with the same type, phase, and delegate.
    /// </summary>
    /// <typeparam name="TAction">The type of the action.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>Whether a handler was removed.</returns>
    public bool RemoveActionHandler<TAction>(NodeHandle node, EventPhase phase, ActionHandler<TAction> handler)
        where TAction : class, IAction
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (Nodes.GetRef(node).Input is { } input && input.Remove(typeof(TAction), phase, handler))
        {
            WindowOf(node).Actions.RouteChanged(node);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Adds a text input handler to a node (design §4.9, "Text input on Windows"). The node writes no hit region for it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    public void AddTextHandler(NodeHandle node, EventPhase phase, TextInputHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        InputOf(node).Add(new TextHandlerEntry(phase, handler, Scope.CurrentRef));
    }

    /// <summary>
    /// Removes the first text input handler of a node added with the same phase and delegate.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>Whether a handler was removed.</returns>
    public bool RemoveTextHandler(NodeHandle node, EventPhase phase, TextInputHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Nodes.GetRef(node).Input is { } input && input.Remove(phase, handler);
    }

    /// <summary>
    /// Sets the OS's settings text fields draw with, from the host; a change draws the tree again, so that every field takes it.
    /// </summary>
    /// <param name="settings">The settings.</param>
    internal void SetTextEditing(TextEditingSettings settings)
    {
        if (TextEditing != settings)
        {
            TextEditing = settings;
            foreach (UiWindow? window in _windows)
            {
                if (window is null)
                {
                    continue;
                }

                if (!window.Root.IsNone && Nodes.IsAlive(window.Root))
                {
                    Invalidation.Invalidate(this, window.Root, ChangeKind.Color);
                }

                window.UpdateAccessKeyCues();
            }
        }
    }

    /// <summary>
    /// Gets or sets what finds the access key that acts on a node, for its node of the accessibility tree (design §4.4.1, "The shape of
    /// AX4"): the primitives set it, given the tree and a node the stage writes, and it returns the character of the access text whose
    /// key acts on the node, or <c>'\0'</c> for none.
    /// </summary>
    internal Func<UiTree, NodeHandle, char>? AccessKeyOf { get; set; }

    /// <summary>
    /// Gets or sets the drop targets of the tree, by node (design §7, "Drag and drop"); made with the first.
    /// </summary>
    internal Dictionary<NodeHandle, DropTargetEntry>? DropTargets { get; set; }

    /// <summary>
    /// Sets whether a press on a node, or on a descendant with no node that takes the focus between them, leaves the focus where it
    /// is (design §4.9, "A press that keeps the focus").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="keeps">Whether the press keeps the focus.</param>
    public void SetKeepsFocusOnPress(NodeHandle node, bool keeps) => InputOf(node).KeepsFocusOnPress = keeps;

    /// <summary>
    /// Keeps the text of a node's subtree out of a selection area's selection (design §4.10).
    /// </summary>
    /// <param name="node">The node.</param>
    public void SetUnselectable(NodeHandle node) => InputOf(node).Unselectable = true;

    /// <summary>
    /// Gives a node the client of the text input that the OS's input method reads while the node has the focus (design §4.7), or
    /// takes it away.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="client">The client; <see langword="null"/> for none.</param>
    internal void SetTextInputClient(NodeHandle node, ITextInputClient? client)
    {
        InputOf(node).TextInputClient = client;
        WindowOf(node).Focus.SyncTextInput();
    }

    /// <summary>
    /// Returns the client of the text input a node has (design §4.7); a disabled node has none, also one that has the focus while
    /// disabled (design §13.1, "Focusable while disabled"), so that the input method is off and its keys go to the keymap.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The client; <see langword="null"/> for none.</returns>
    internal ITextInputClient? TextInputClientOf(NodeHandle node) =>
        Nodes.IsAlive(node) && (Nodes.GetRef(node).Pseudo & PseudoState.Disabled) == 0 ? Nodes.GetRef(node).Input?.TextInputClient : null;

    /// <summary>
    /// Marks a node as a selection area (design §4.10), whose text leaves show the I-beam.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void SetSelectsText(NodeHandle node)
    {
        NodeInput input = InputOf(node);
        if (!input.SelectsText)
        {
            input.SelectsText = true;
            SelectionAreas++;
        }
    }

    /// <summary>
    /// Returns whether a text leaf takes part in a selection area's selection (design §4.10): a selection area is above it, and no
    /// node marked unselectable is between them.
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <returns>Whether the leaf is selectable.</returns>
    internal bool IsSelectableText(NodeHandle leaf)
    {
        for (NodeHandle node = leaf; !node.IsNone; node = Nodes.GetRef(node).Parent)
        {
            if (Nodes.GetRef(node).Input is { } input)
            {
                if (input.Unselectable)
                {
                    return false;
                }

                if (input.SelectsText)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Adds a focus handler to a node (design §7, "Keys and the focus"). The node writes no hit region for it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    public void AddFocusHandler(NodeHandle node, FocusEventKind kind, EventPhase phase, FocusHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        InputOf(node).Add(new FocusHandlerEntry(kind, phase, handler, Scope.CurrentRef));
    }

    /// <summary>
    /// Removes the first focus handler of a node added with the same kind, phase, and delegate.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>Whether a handler was removed.</returns>
    public bool RemoveFocusHandler(NodeHandle node, FocusEventKind kind, EventPhase phase, FocusHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Nodes.GetRef(node).Input is { } input && input.Remove(kind, phase, handler);
    }

    /// <summary>
    /// Sets whether a node takes the focus (design §7, "Keys and the focus"); equal to the value there, nothing changes. Another marks
    /// the node to be drawn again, as a focusable node writes a hit region; a focused node that stops being focusable loses the focus, and a
    /// descendant that has it keeps it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="focusable">Whether the node takes the focus.</param>
    public void SetFocusable(NodeHandle node, bool focusable)
    {
        NodeInput input = InputOf(node);
        if (input.Focusable != focusable)
        {
            input.Focusable = focusable;
            Invalidation.Invalidate(this, node, ChangeKind.Color);

            // A move of the focus has one node more or fewer to go to (FocusActions); so with Hidden below.
            WindowOf(node).Actions.OrderChanged();
            if (!focusable && WindowOf(node).Focus.Focused == node)
            {
                WindowOf(node).Focus.Lose(node, subtree: false);
            }

            // A node that takes the focus has a node of the accessibility tree, a Group when it has no role of its own.
            MarkAccessibility(node);
        }
    }

    /// <summary>
    /// Sets what the disabled state lays over a node's other looks, or <see langword="null"/> for nothing; equal to the one there,
    /// nothing changes. Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The disabled look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetDisabledStyle(NodeHandle node, PaintStyle? style)
    {
        CheckStyle(style, nameof(style));
        PseudoStyles states = StatesOf(node);
        if (states.Disabled != style)
        {
            states.Disabled = style;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
            ShowLooksChanged(node);
        }
    }

    /// <summary>
    /// Sets whether a node itself is disabled (design §7, "Disabled"); equal to the value there, nothing changes. Another sets the
    /// disabled state of the node and its descendants again, which costs the subtree's nodes; a descendant with its own mark stays
    /// disabled. A focused node in a subtree that becomes disabled loses the focus, unless it can still take it (the node itself, marked
    /// <see cref="SetFocusableWhenDisabled"/>), and the node is drawn again, so that the pointer's
    /// hover is tested again with the new state.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="disabled">Whether the node itself is disabled.</param>
    public void SetDisabled(NodeHandle node, bool disabled)
    {
        NodeInput input = InputOf(node);
        if (input.Disabled == disabled)
        {
            return;
        }

        input.Disabled = disabled;
        ref UiNode n = ref Nodes.GetRef(node);
        bool inherited = !n.Parent.IsNone && (Nodes.GetRef(n.Parent).Pseudo & PseudoState.Disabled) != 0;
        SetDisabledStates(node, inherited, parentChanged: false);
        Invalidation.Invalidate(this, node, ChangeKind.Color);
        if (disabled)
        {
            WindowOf(node).Focus.LoseIfDisabled(node);
        }

        // After the subtree's states are written: a watcher reads its own node's (a slider ends its drag, design §13.1).
        WindowOf(node).Rows.RunWatchers(static watcher => watcher.DisabledChanged());

        // A node that keeps the focus while disabled takes no text and no native view's keys then, and takes them again when enabled
        // (TextInputClientOf, NativeViewOf).
        if (FocusableWhenDisabledNodes > 0)
        {
            WindowOf(node).Focus.SyncTextInput();
            WindowOf(node).Focus.SyncNativeView();
        }
    }

    /// <summary>
    /// Sets a node's place in the order of Tab (design §7.1): a smaller index comes first; the nodes of one index come in the order
    /// of the tree.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="index">The node's tab index.</param>
    public void SetTabIndex(NodeHandle node, int index) => InputOf(node).TabIndex = index;

    /// <summary>
    /// Sets whether Tab stops at a node that takes the focus (design §13.1, "The mark that takes the focus but is no stop of Tab");
    /// equal to the value there, nothing changes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="tabStop">Whether Tab stops at the node.</param>
    public void SetTabStop(NodeHandle node, bool tabStop)
    {
        NodeInput input = InputOf(node);
        if (input.TabStop != tabStop)
        {
            input.TabStop = tabStop;

            // A move of the focus has one node more or fewer to go to (FocusActions).
            if (input.Focusable)
            {
                WindowOf(node).Actions.OrderChanged();
            }
        }
    }

    /// <summary>
    /// Sets whether Tab and Shift+Tab pass the nodes below a node without stopping at them, whatever their own <see
    /// cref="NodeInput.TabStop"/> says, which stays as the app set it: a data grid's rows but the one Tab stops at, and its cells but
    /// the current one (design §13.1, "行の詳細", derived from the owner's answer on Issue #1822's comment 8088157657). The walk of
    /// Tab reads the mark as it enters the node; a press and <see cref="ElementExtensions.Focus"/> still give the nodes the focus.
    /// Equal to the value there, nothing changes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="skips">Whether Tab passes the nodes below it.</param>
    internal void SetTabSkipsInside(NodeHandle node, bool skips)
    {
        NodeInput input = InputOf(node);
        if (input.TabSkipsInside != skips)
        {
            input.TabSkipsInside = skips;

            // A move of the focus has nodes more or fewer to go to (FocusActions).
            WindowOf(node).Actions.OrderChanged();
        }
    }

    /// <summary>
    /// Gets the number of nodes marked to take the focus while disabled (design §13.1, "Focusable while disabled"). While it is 0, a
    /// press does not look for one under a disabled node: a tree without the mark takes the press path it took before row B1.
    /// </summary>
    internal int FocusableWhenDisabledNodes { get; private set; }

    /// <summary>
    /// Marks a node to take the focus while it is disabled by its own mark (design §13.1, "Focusable while disabled"); a node marked
    /// already changes nothing.
    /// </summary>
    /// <param name="node">The node.</param>
    public void SetFocusableWhenDisabled(NodeHandle node)
    {
        NodeInput input = InputOf(node);
        if (input.FocusableWhenDisabled)
        {
            return;
        }

        input.FocusableWhenDisabled = true;
        FocusableWhenDisabledNodes++;

        // A disabled node that takes the focus is one node more for a move of the focus to go to (FocusActions).
        if (input.Focusable && (Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0)
        {
            WindowOf(node).Actions.OrderChanged();
        }
    }

    /// <summary>
    /// Returns the signal of whether a node is focused, made the first time (design §7, "Element.Focus() and IsFocused()"): it has
    /// the value of the focused state, and it is dropped when the node is freed.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The signal.</returns>
    internal IReadOnlySignal<bool> IsFocusedSignal(NodeHandle node)
    {
        if (!_focusSignals.TryGetValue(node, out Signal<bool>? signal))
        {
            signal = Signal.Create((Nodes.GetRef(node).Pseudo & PseudoState.Focused) != 0);
            _focusSignals[node] = signal;
        }

        return signal;
    }

    /// <summary>
    /// Returns the signal of whether a node is focused, or <see langword="null"/> when no one asked for it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The signal, or <see langword="null"/>.</returns>
    internal Signal<bool>? FocusSignalOf(NodeHandle node) =>
        _focusSignals.Count > 0 && _focusSignals.TryGetValue(node, out Signal<bool>? signal) ? signal : null;

    /// <summary>
    /// Sets or clears a pseudo-state of a live node. A change marks the node to be drawn again only when it has a look for that
    /// state, or when it is a state group's mark with a descendant whose look resolves to it and the state is not Disabled, which a
    /// group does not pass on (design §2.13, "親の状態に従う子の見た目"): the list is built again whole, so the descendants are not
    /// marked.
    /// </summary>
    /// <param name="node">The live node.</param>
    /// <param name="state">The pseudo-state.</param>
    /// <param name="on"><see langword="true"/> to set <paramref name="state"/>; <see langword="false"/> to clear it.</param>
    internal void SetPseudoState(NodeHandle node, PseudoState state, bool on)
    {
        if (WriteState(node, state, on))
        {
            ShowOnStateChange(node, state);
        }
    }

    // SetPseudoState but for the visibility its looks set: returns whether the change may set one, which the caller sets.
    private bool WriteState(NodeHandle node, PseudoState state, bool on)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        PseudoState now = WrittenStatesOf(node);
        PseudoState next = Shown(node, StyleSlot.States, on ? now | state : now & ~state);
        if (next == n.Pseudo)
        {
            return false;
        }

        n.Pseudo = next;
        if (n.Visual?.States?.Has(state) == true || (n.Input is { GroupDependents: > 0 } && (state & ~PseudoState.Disabled) != 0))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }

        // Disabled, focused, and open are states of the node's accessibility (design §4.4.1).
        if ((state & (PseudoState.Disabled | PseudoState.Focused | PseudoState.Open)) != 0)
        {
            MarkAccessibilitySelf(node);
        }

        // A look that sets a visibility sets the node's, or its group's dependents', again (design §2.13, "状態の間だけ見せる"): only
        // where one can change, so that a change of a node with none walks nothing.
        ref UiNode changed = ref Nodes.GetRef(node);
        return changed.Visual?.States is { OwnShows: true } || changed.Input is { GroupShowDependents: > 0 };
    }

    /// <summary>
    /// Sets the pressed state of a node that a key holds, or clears it when the key lets it go. The key's node has the focus, so there
    /// is one at most.
    /// </summary>
    /// <param name="node">The live node.</param>
    /// <param name="on">Whether the key holds the node.</param>
    internal void PressByKey(NodeHandle node, bool on)
    {
        WindowOf(node).PressedByKey = on ? node : default;
        SetPseudoState(node, PseudoState.Pressed, on);
    }

    /// <summary>
    /// Asks a window for a frame when the pointer's capture or a drag ends in it while a table's row keeps a cell outside the columns'
    /// range, or a strip keeps an item outside its range: a cell or an item it held goes in that frame's materialization stage (design
    /// §3.4, "2 軸の仮想化の残り"), also when the release changes nothing else. A tree that keeps no cell and no item asks for nothing.
    /// </summary>
    /// <param name="window">The window the pointer let go in.</param>
    internal static void NotePointerLetGo(UiWindow window)
    {
        if (window.Rows.KeepingSpans.Count > 0)
        {
            window.NoteWork();
            return;
        }

        foreach (VirtualColumns columns in window.Rows.Columns)
        {
            if (columns.KeepsCells)
            {
                window.NoteWork();
                return;
            }
        }
    }

    /// <summary>
    /// Returns the measurement cache of a live node.
    /// </summary>
    /// <param name="node">The live node.</param>
    /// <returns>A reference to its measurement cache.</returns>
    internal ref MeasureCache MeasuresOf(NodeHandle node) => ref _measures[node.Index];

    /// <summary>
    /// Returns the remembered scrollable overflow of a node (design §3.4.1).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>A reference to its memo.</returns>
    internal ref OverflowMemo OverflowOf(NodeHandle node) => ref _overflows[node.Index];

    /// <summary>
    /// Gets or sets the number of containers whose scrollable overflow was found again rather than taken from their memo (design
    /// §3.4.1). Tests read it to show that writing a range costs the path that changed.
    /// </summary>
    internal long OverflowFinds { get; set; }

    /// <summary>
    /// Gets the bytes the measurement caches take: one per slot of the arena, grown by doubling (row L1a's layout scenario
    /// reports it).
    /// </summary>
    internal long MeasureCacheBytes => (long)_measures.Length * Unsafe.SizeOf<MeasureCache>();

    /// <summary>
    /// Appends <paramref name="child"/>, a node with no parent, as the last child of <paramref name="parent"/>, and marks the
    /// parent's layout dirty.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="child">The node to append; it has no parent.</param>
    public void AppendChild(NodeHandle parent, NodeHandle child)
    {
        ref UiNode c = ref Nodes.GetRef(child);
        if (!c.Parent.IsNone)
        {
            Invariant.Fail("AppendChild was given a node that already has a parent.");
        }

        if (WouldCycle(parent, child))
        {
            Invariant.Fail("AppendChild was given the parent, or a node around it, as the child.");
        }

        ref UiNode p = ref Nodes.GetRef(parent);
        if (c.Dirty.Window != p.Dirty.Window)
        {
            ThrowHelper.ThrowChildOfAnotherWindow();
        }

        c.Parent = parent;
        if (p.LastChild.IsNone)
        {
            p.FirstChild = child;
        }
        else
        {
            Nodes.GetRef(p.LastChild).NextSibling = child;
        }

        p.LastChild = child;
        p.Versions.Children++;
        LayoutCacheKey.ForgetHeightReads(this, parent);
        if (!c.Layout.Style.IsInFlow)
        {
            p.Layout.OutOfFlowChildren++;
        }

        SetDepth(child, p.Depth + 1, p.IsAttached, WindowOf(in p));

        // A subtree appended to a disabled parent becomes disabled (design §7, "Disabled"); a new subtree is enabled unless marked.
        if ((Nodes.GetRef(parent).Pseudo & PseudoState.Disabled) != 0)
        {
            SetDisabledStates(child, inherited: true, parentChanged: true);
        }

        TextStyleAttached(parent, child);
        Invalidation.MarkChildrenChanged(this, parent);

        // The subtree is in the order of Tab now, and a route that was read from inside it goes on through the parent: a menu's
        // item made while its menu is open finds its menu (PR #821's review). A subtree no reader read from changes no route
        // (row KM3). The readers are told last, when the links are whole: one that runs in the middle walks a tree whose
        // parent does not list the child yet. So in InsertAfter, DetachChildren, and Detach.
        WindowOf(child).Actions.LinkChanged(child);
        ItemsChanged(parent);
        NoteAttached(child);
        GroupSubtreeJoined(child);
        if (TriedStyles.IsActive && Nodes.GetRef(child).IsAttached)
        {
            WindowOf(child).PartWatcher?.Attached(child);
        }
    }

    /// <summary>
    /// Puts <paramref name="child"/>, a node with no parent, among the children of <paramref name="parent"/> right after
    /// <paramref name="previous"/>, or first when <paramref name="previous"/> is none, and marks the parent's layout dirty
    /// (design §2.7, "The tree's moves"). It costs no walk of the children: <c>For</c> knows each row's previous sibling. A node
    /// put back in the parent it came from keeps its depth, so a move walks no subtree. It does not move a node to another parent:
    /// it takes a node back to the parent it came from, or a node that never had one. A disabled parent disables the node, but a
    /// node that took Disabled from another parent keeps it here.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="previous">The child that goes before it, or none.</param>
    /// <param name="child">The node.</param>
    internal void InsertAfter(NodeHandle parent, NodeHandle previous, NodeHandle child)
    {
        ref UiNode c = ref Nodes.GetRef(child);
        if (!c.Parent.IsNone)
        {
            Invariant.Fail("InsertAfter was given a node that already has a parent.");
        }

        if (WouldCycle(parent, child))
        {
            Invariant.Fail("InsertAfter was given the parent, or a node around it, as the child.");
        }

        ref UiNode p = ref Nodes.GetRef(parent);
        if (c.Dirty.Window != p.Dirty.Window)
        {
            ThrowHelper.ThrowChildOfAnotherWindow();
        }

        c.Parent = parent;
        if (previous.IsNone)
        {
            c.NextSibling = p.FirstChild;
            p.FirstChild = child;
        }
        else
        {
            ref UiNode before = ref Nodes.GetRef(previous);
            if (before.Parent != parent)
            {
                Invariant.Fail("InsertAfter was given a previous sibling of another parent.");
            }

            c.NextSibling = before.NextSibling;
            before.NextSibling = child;
        }

        if (p.LastChild == previous)
        {
            p.LastChild = child;
        }

        p.Versions.Children++;
        LayoutCacheKey.ForgetHeightReads(this, parent);
        if (!c.Layout.Style.IsInFlow)
        {
            p.Layout.OutOfFlowChildren++;
        }

        if (c.Depth != p.Depth + 1 || c.IsAttached != p.IsAttached)
        {
            SetDepth(child, p.Depth + 1, p.IsAttached, WindowOf(in p));
        }

        if ((Nodes.GetRef(parent).Pseudo & PseudoState.Disabled) != 0 && (Nodes.GetRef(child).Pseudo & PseudoState.Disabled) == 0)
        {
            SetDisabledStates(child, inherited: true, parentChanged: true);
        }

        TextStyleAttached(parent, child);
        Invalidation.MarkChildrenChanged(this, parent);
        WindowOf(child).Actions.LinkChanged(child);
        ItemsChanged(parent);
        NoteAttached(child);
        GroupSubtreeJoined(child);
        if (TriedStyles.IsActive && Nodes.GetRef(child).IsAttached)
        {
            WindowOf(child).PartWatcher?.Attached(child);
        }
    }

    /// <summary>
    /// Takes <paramref name="node"/> out of the children of <paramref name="parent"/>, given the child right before it (none for the
    /// first child), and marks the parent's layout dirty; the node and its subtree stay alive, with no parent (design §2.7, "The tree's
    /// moves"). It costs no walk of the children. Its focus is the caller's: a move keeps it, a removal loses it first.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="previous">The child right before <paramref name="node"/>, or none.</param>
    /// <param name="node">The node.</param>
    internal void DetachAfter(NodeHandle parent, NodeHandle previous, NodeHandle node)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.Parent != parent)
        {
            Invariant.Fail("DetachAfter was given a node that is not a child of the parent.");
        }

        NodeHandle first = Nodes.GetRef(parent).FirstChild;
        if (previous.IsNone ? first != node : Nodes.GetRef(previous).NextSibling != node)
        {
            Invariant.Fail("DetachAfter was given a previous sibling that is not right before the node.");
        }

        Detach(parent, previous, node, n.Layout.Style.IsInFlow);
        TextStyleDetached(parent, node);
        Invalidation.MarkChildrenChanged(this, parent);
    }

    /// <summary>
    /// Puts <paramref name="replacement"/>, a node with no parent, in the place of <paramref name="node"/> among the children of its
    /// parent, and leaves <paramref name="node"/> with no parent (design §2.7, <c>Show</c>). It walks the children before the node
    /// to find its previous sibling: one walk of its siblings for one change of a condition.
    /// </summary>
    /// <param name="node">The child replaced, which has a parent.</param>
    /// <param name="replacement">The node put in its place.</param>
    internal void ReplaceChild(NodeHandle node, NodeHandle replacement)
    {
        NodeHandle parent = Nodes.GetRef(node).Parent;
        NodeHandle previous = default;
        for (NodeHandle child = Nodes.GetRef(parent).FirstChild; child != node; child = Nodes.GetRef(child).NextSibling)
        {
            previous = child;
            SiblingWalks++;
        }

        Detach(parent, previous, node, Nodes.GetRef(node).Layout.Style.IsInFlow);
        TextStyleDetached(parent, node);
        InsertAfter(parent, previous, replacement);
    }

    /// <summary>
    /// Takes every child out of a parent in one pass and marks its layout dirty; the children stay alive, with no parent (design
    /// §2.7: a <c>For</c> that goes away leaves its rows so, and their removal then walks no siblings).
    /// </summary>
    /// <param name="parent">The parent.</param>
    internal void DetachChildren(NodeHandle parent)
    {
        if (TriedStyles.IsActive)
        {
            WindowOf(parent).PartWatcher?.Leaving(parent);
        }

        NodeHandle child = Nodes.GetRef(parent).FirstChild;
        if (GroupLookNodes > 0)
        {
            for (NodeHandle leaving = child; !leaving.IsNone; leaving = Nodes.GetRef(leaving).NextSibling)
            {
                GroupSubtreeLeaving(leaving);
            }
        }

        // What the children took from the parent's text styles, kept for each (TextStyleDetached), read once for them all.
        bool keepsTextStyle = TakesTextStyle(parent, out InheritedTextStyle given);

        // A child that a reader's route passes, or else the first child: the one the readers are told of (LinkChanged).
        NodeHandle told = default;
        while (!child.IsNone)
        {
            ref UiNode c = ref Nodes.GetRef(child);
            NodeHandle next = c.NextSibling;
            c.Parent = default;
            if (told.IsNone || c.RouteWatched)
            {
                told = child;
            }

            c.NextSibling = default;
            if (keepsTextStyle)
            {
                _textStyles!.Detached[child] = given;
            }

            child = next;
        }

        ref UiNode p = ref Nodes.GetRef(parent);
        p.FirstChild = default;
        p.LastChild = default;
        p.Layout.OutOfFlowChildren = 0;
        p.Versions.Children++;
        LayoutCacheKey.ForgetHeightReads(this, parent);
        Invalidation.MarkChildrenChanged(this, parent);

        // The route of an action from a focused node of a subtree ends at its child now, and the order of Tab is without them.
        if (!told.IsNone)
        {
            WindowOf(parent).Actions.LinkChanged(told);
            ItemsChanged(parent);
        }
    }

    /// <summary>
    /// Takes every child out of a parent as <see cref="DetachChildren"/> does, after the focus inside them is lost. A focus-out handler
    /// that moves the focus moves it after they are out, so not to one of them (design §7, "Removed, hidden, or disabled").
    /// </summary>
    /// <param name="parent">The parent, which keeps the focus when it has it itself.</param>
    internal void DropChildren(NodeHandle parent)
    {
        WindowOf(parent).Focus.HoldMoves();
        try
        {
            NodeHandle focused = WindowOf(parent).Focus.Focused;
            if (Nodes.IsAlive(focused) && focused != parent && IsInSubtree(focused, parent) && !WaitsForPlace(focused, parent))
            {
                WindowOf(parent).Focus.Lose(focused);
            }

            DetachChildren(parent);
        }
        finally
        {
            WindowOf(parent).Focus.ReleaseMoves();
        }
    }

    /// <summary>
    /// Returns whether a node with no parent, put under another, would be under itself. The parents are walked only when the
    /// depths and the attachment allow it: a new node under an attached parent, and a move, which goes back under the parent it came
    /// from, walk none.
    /// </summary>
    /// <param name="parent">The node to put it under.</param>
    /// <param name="child">The node, with no parent.</param>
    /// <returns>Whether <paramref name="parent"/> is the node or in its subtree.</returns>
    internal bool WouldCycle(NodeHandle parent, NodeHandle child)
    {
        ref UiNode c = ref Nodes.GetRef(child);
        ref UiNode p = ref Nodes.GetRef(parent);
        return parent == child || (p.Depth > c.Depth && p.IsAttached == c.IsAttached && IsInSubtree(parent, child));
    }

    /// <summary>
    /// Returns whether a node is <paramref name="ancestor"/> or one of its descendants.
    /// </summary>
    /// <param name="node">The node to check, or <see langword="default"/>.</param>
    /// <param name="ancestor">The root of the subtree.</param>
    /// <returns><see langword="true"/> if <paramref name="node"/> is in the subtree; otherwise, <see langword="false"/>.</returns>
    internal bool IsInSubtree(NodeHandle node, NodeHandle ancestor)
    {
        for (; !node.IsNone; node = Nodes.GetRef(node).Parent)
        {
            if (node == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Takes a node and its subtree out of the tree and frees their slots (design §2.13, "The component API"): the parent, if any,
    /// is marked for layout, and the pending layout requests, content snapshots, and deferred requests of the subtree's nodes are
    /// dropped, so that no pass reads a freed node. A node that is the root stops being the root.
    /// </summary>
    /// <param name="node">The node, alive.</param>
    internal void Remove(NodeHandle node)
    {
        if (TriedStyles.IsActive)
        {
            WindowOf(node).PartWatcher?.Leaving(node);
        }

        // First: a movable content below stays alive, and keeps the focus in it.
        LetContentsGo(node);

        // The focused node gets its focus-out while it is still in the tree (design §7, "Removed, hidden, or disabled").
        WindowOf(node).Focus.Lose(node);
        ref UiNode n = ref Nodes.GetRef(node);
        NodeHandle parent = n.Parent;
        bool inFlow = n.Layout.Style.IsInFlow;
        if (!parent.IsNone)
        {
            Unlink(parent, node, inFlow);
            Invalidation.MarkChildrenChanged(this, parent);
        }

        UiWindow window = WindowOf(node);
        if (window.Root == node)
        {
            window.Root = default;
        }

        // The nodes of a subtree are of one window, whose queues alone hold work of them.
        FreeSubtree(node);
        window.DropDeadWork();
    }

    /// <summary>
    /// Replaces the layout style of a node and marks it and its parent for layout: the parent's algorithm reads the style (the
    /// size, the margins, the flex factors), so a boundary does not stop the change at the node itself.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The layout style.</param>
    /// <exception cref="ArgumentException">
    /// The node hides the children that do not fit (<see cref="ElementExtensions.OverflowItems"/>), and the style is not a flex
    /// container, or it wraps its children.
    /// </exception>
    public void SetStyle(NodeHandle node, LayoutStyle style)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.IsOverflowRow)
        {
            CheckOverflowRowStyle(in style, nameof(style));
        }

        if (TriedStyles.IsActive && _tried is { } tried)
        {
            style = tried.Keep(node, StyleSlot.Layout, style);
        }

        // The part that holds the place may show it again: the box stays out of the layout for as long as it is empty.
        if (!style.Hidden && IsEmptyPlace(node))
        {
            style = style with { Hidden = true };
        }

        if (!n.Parent.IsNone && n.Layout.Style.IsInFlow != style.IsInFlow)
        {
            Nodes.GetRef(n.Parent).Layout.OutOfFlowChildren += style.IsInFlow ? -1 : 1;
        }

        ref UiNode changed = ref Nodes.GetRef(node);
        bool hides = style.Hidden && !changed.Layout.Style.Hidden;
        bool orderChanges = style.Hidden != changed.Layout.Style.Hidden;
        if (orderChanges)
        {
            NoteTrimmedSubtreeChanged(WindowOf(in changed));
        }

        changed.Layout.Style = style;
        LayoutScale = WindowOf(in changed).Scale;
        changed.Layout.UsesPercentOfParentWidth = style.UsesPercentOfParentWidth;
        changed.Layout.UsesPercentOfParentHeight = style.UsesPercentOfParentHeight;
        changed.Layout.HasBox = LayoutEngine.TryResolveBox(this, in style, out MeasuresOf(node).Box);
        changed.Layout.Line = style.Line;
        changed.Layout.HasInset = style.Inset != default;
        changed.Layout.HasKeywordLimits = style.HasSizingKeywordLimit;
        changed.Layout.IsBare = style.IsBare;
        changed.Layout.IsPlainGridItem = style.IsPlainGridItem;
        changed.Layout.IsSubgrid = style.IsSubgrid;
        changed.Versions.LayoutStyle++;
        LayoutCacheKey.ForgetHeightReads(this, node);
        NodeHandle parent = changed.Parent;
        Invalidation.Invalidate(this, node, ChangeKind.Size);

        // The parent's layout reads the style. The node's own mark (Invalidate) already makes again the node above it, whose children
        // the style may change (Hidden); the parent's own node does not depend on a child's style, so the parent takes no mark of the
        // accessibility tree, which would make again the node above the parent's too.
        if (!parent.IsNone)
        {
            Invalidation.MarkStages(this, parent, DirtyFlags.Layout);
        }

        // A hidden subtree takes no focus (design §7, "Removed, hidden, or disabled").
        if (hides)
        {
            WindowOf(node).Focus.Lose(node);
        }

        // A move of the focus has a node more or fewer to go to (FocusActions). It is told once the style is in place: a part's effect
        // that tracks the order runs at once and reads whether the node is hidden (the stop of Tab in a radio group, for one).
        if (orderChanges)
        {
            WindowOf(node).Actions.OrderChanged();
            ItemsChanged(parent);
        }
    }

    /// <summary>
    /// Sets the node's <see cref="LayoutStyle.HeightFactor"/>; equal to the one there, nothing changes. Another replaces the style
    /// as <see cref="SetStyle"/> does, which marks the node and its parent for layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="factor">The factor, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is below 0, above 1, or NaN.</exception>
    public void SetHeightFactor(NodeHandle node, float factor)
    {
        ref readonly LayoutStyle style = ref WrittenStyleOf(node);
        if (style.HeightFactor != factor)
        {
            SetStyle(node, style with { HeightFactor = factor });
        }
    }

    /// <summary>
    /// Returns the rectangle of the node's last layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The node's rectangle.</returns>
    public Rect GetRect(NodeHandle node) => Nodes.GetRef(node).Layout.Rect;

    /// <summary>
    /// Makes <paramref name="node"/> the root, the first time a window size is given. The root has no parent, and a tree has one.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="node">The node with no parent to make the root.</param>
    internal void SetRoot(UiWindow window, NodeHandle node)
    {
        if (window.Root == node)
        {
            return;
        }

        if (!window.Root.IsNone)
        {
            Invariant.Fail("A UI tree has one root; a window size was given to another node.");
        }

        if (!Nodes.GetRef(node).Parent.IsNone)
        {
            Invariant.Fail("The root of a UI tree cannot have a parent.");
        }

        window.Root = node;
        SetDepth(node, 0, attached: true, window);
        if (TriedStyles.IsActive)
        {
            WindowOf(node).PartWatcher?.Attached(node);
        }
    }

    // The node's visual, made the first time: the tree owns it, and a later change writes into it.
    private NodeVisual VisualOf(NodeHandle node) => Nodes.GetRef(node).Visual ??= new NodeVisual();

    /// <summary>
    /// Sets how far a <c>Show</c>'s part is in, and where and how large it is when wholly out (design §2.14, "Extending
    /// ShowMotion"); a change marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The part's root node.</param>
    /// <param name="presence">How far it is in, 0 to 1.</param>
    /// <param name="motion">The motion that moves it, for its offset and its scale; <see langword="null"/> for neither.</param>
    /// <param name="flip">The signs the offset is multiplied by on each axis: -1 on an axis a popup's placement flipped.</param>
    internal void SetPresence(NodeHandle node, float presence, ShowMotion? motion, Vector2 flip)
    {
        NodeVisual visual = VisualOf(node);
        Vector2 offset = motion is null ? Vector2.Zero : motion.Offset * flip;
        bool bySize = motion is { OffsetBySize: true };
        float scale = motion?.OutScale ?? 1;
        if (visual.Presence != presence || visual.PresenceOffset != offset || visual.PresenceBySize != bySize || visual.PresenceScale != scale)
        {
            visual.Presence = presence;
            visual.PresenceOffset = offset;
            visual.PresenceBySize = bySize;
            visual.PresenceScale = scale;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Makes one of a node's paint values follow its changes over a duration along a curve (design §2.14, "Transitions"); a
    /// duration of 0 stops it following.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="kind">The value.</param>
    /// <param name="duration">The duration.</param>
    /// <param name="curve">The curve.</param>
    internal void SetTransition(NodeHandle node, NodeTransitions.Kind kind, TimeSpan duration, Curve curve)
    {
        NodeVisual visual = VisualOf(node);
        (visual.Transitions ??= new NodeTransitions(this, node)).Set(kind, duration, curve);
    }

    // The node's pseudo-state looks, made the first time one is set (PR #319's review).
    private PseudoStyles StatesOf(NodeHandle node) => VisualOf(node).States ??= new PseudoStyles();

    // The node's focus looks, made the first time one is set.
    private FocusStyles FocusStatesOf(NodeHandle node) => StatesOf(node).Focus ??= new FocusStyles();

    // The node's input part, made the first time.
    private NodeInput InputOf(NodeHandle node) => Nodes.GetRef(node).Input ??= new NodeInput();

    /// <summary>
    /// Makes a node with no parent a render root of the tree: a popup's root (design §7.3). It is attached, as the tree's root is, so
    /// that its nodes can take the focus and are laid out.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="node">The node with no parent.</param>
    internal void AttachRoot(UiWindow window, NodeHandle node)
    {
        if (!Nodes.GetRef(node).Parent.IsNone)
        {
            Invariant.Fail("A popup's root cannot have a parent.");
        }

        SetDepth(node, 0, attached: true, window);
        if (TriedStyles.IsActive)
        {
            WindowOf(node).PartWatcher?.Attached(node);
        }
    }

    /// <summary>
    /// Returns the node a key's route goes on to after <paramref name="node"/>: its parent, or, for a popup's root, the popup's anchor
    /// (design §7.3, "The route of events").
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The next node, or none after the window's root.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal NodeHandle KeyParent(NodeHandle node)
    {
        NodeHandle parent = Nodes.GetRef(node).Parent;
        return !parent.IsNone || WindowOf(node).Popups.Count == 0 ? parent : AnchorOf(node);
    }

    // A popup root's anchor, apart from KeyParent, which each node of a key's route calls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private NodeHandle AnchorOf(NodeHandle root) => WindowOf(root).Popups.PopupOf(root)?.Anchor ?? default;

    /// <summary>
    /// Sets whether a node and its subtree write hit regions (design §7.3, "Passing the pointer"); equal to the value there, nothing
    /// changes. Another marks the node to be drawn again.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="visible">Whether the subtree takes the pointer.</param>
    public void SetHitTestVisible(NodeHandle node, bool visible)
    {
        NodeInput input = InputOf(node);
        if (input.HitTestInvisible == visible)
        {
            input.HitTestInvisible = !visible;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets whether a node and its subtree are shown while the node keeps its place (design §3.2, "Nodes not shown"); equal to the
    /// value there, nothing changes. Another runs no layout: it marks the node to be drawn again, tells the moves of the focus that
    /// the nodes they go to changed, and marks the node for the accessibility tree. A focused node in a subtree that becomes hidden
    /// loses the focus, as when it is removed. While a look of the node's states sets a visibility (<see cref="PaintStyle.Visibility"/>),
    /// the look's holds, and the value set here comes back when the look no longer does (design §2.13, "状態の間だけ見せる").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="visibility">The visibility.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="visibility"/> is not a value of <see cref="Visibility"/>.</exception>
    public void SetVisibility(NodeHandle node, Visibility visibility)
    {
        CheckVisibility(visibility, nameof(visibility));

        // A node with no input part is visible: writing Visible to it makes no part (a list's rows bound to a signal would make one
        // each).
        bool invisible = visibility == Visibility.Hidden;
        if ((Nodes.GetRef(node).Input?.OwnInvisible ?? false) == invisible)
        {
            return;
        }

        InputOf(node).OwnInvisible = invisible;
        Show(node);
    }

    /// <summary>
    /// Sets whether a node's subtree takes neither the pointer nor the focus: a popup that leaves (design §7.3, "Motion"). The caller
    /// moves the focus out of it, or lets it go: a popup's goes back where it came from.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="inert">Whether the subtree is inert.</param>
    internal void SetInert(NodeHandle node, bool inert)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.IsInert != inert)
        {
            n.IsInert = inert;
            Invalidation.Invalidate(this, node, ChangeKind.Color);
        }
    }

    // The checks of DisplayList.PushOpacity and PushTransform, made when the value is given so that the draw stage does not throw.
    private static void CheckOpacity(float opacity, string name)
    {
        if (!(opacity >= 0) || opacity > 1)
        {
            throw new ArgumentOutOfRangeException(name, opacity, "The opacity is not a number from 0 to 1.");
        }
    }

    private static void CheckTransform(Matrix3x2? transform, string name)
    {
        if (
            transform is { } t
            && !(
                float.IsFinite(t.M11)
                && float.IsFinite(t.M12)
                && float.IsFinite(t.M21)
                && float.IsFinite(t.M22)
                && float.IsFinite(t.M31)
                && float.IsFinite(t.M32)
            )
        )
        {
            throw new ArgumentOutOfRangeException(name, "The transform's elements are finite numbers.");
        }
    }

    private static void CheckStyle(PaintStyle? style, string name)
    {
        if (style is { } s)
        {
            if (s.Opacity is { } opacity)
            {
                CheckOpacity(opacity, name);
            }

            CheckTransform(s.Transform, name);
            if (s.Visibility is { } visibility)
            {
                CheckVisibility(visibility, name);
            }
        }
    }

    private static void CheckVisibility(Visibility visibility, string name)
    {
        if (visibility is not (Visibility.Visible or Visibility.Hidden))
        {
            throw new ArgumentOutOfRangeException(name, visibility, "The visibility is not Visible or Hidden.");
        }
    }

    private TextLeaf TextLeafOf(NodeHandle node) =>
        Nodes.GetRef(node).Text ?? throw new InvalidOperationException("The node is not a text leaf; create one with CreateTextNode.");

    private int CompareDepth(LayoutRequest a, LayoutRequest b) => Nodes.GetRef(a.Node).Depth.CompareTo(Nodes.GetRef(b.Node).Depth);

    // Takes node out of parent's list of children, walking the children before it to find its previous sibling: the removal of a
    // node whose previous sibling nobody knows. For gives the previous sibling of its rows (DetachAfter).
    private void Unlink(NodeHandle parent, NodeHandle node, bool inFlow)
    {
        NodeHandle previous = default;
        for (NodeHandle child = Nodes.GetRef(parent).FirstChild; child != node; child = Nodes.GetRef(child).NextSibling)
        {
            previous = child;
            SiblingWalks++;
        }

        Detach(parent, previous, node, inFlow);
    }

    // Takes node out of parent's list of children, given the child right before it.
    private void Detach(NodeHandle parent, NodeHandle previous, NodeHandle node, bool inFlow)
    {
        if (TriedStyles.IsActive)
        {
            WindowOf(node).PartWatcher?.Leaving(node);
        }

        GroupSubtreeLeaving(node);
        ref UiNode p = ref Nodes.GetRef(parent);
        NodeHandle next = Nodes.GetRef(node).NextSibling;
        if (previous.IsNone)
        {
            p.FirstChild = next;
        }
        else
        {
            Nodes.GetRef(previous).NextSibling = next;
        }

        if (p.LastChild == node)
        {
            p.LastChild = previous;
        }

        p.Versions.Children++;
        LayoutCacheKey.ForgetHeightReads(this, parent);
        if (!inFlow)
        {
            p.Layout.OutOfFlowChildren--;
        }

        // A child the box hid is shown again under its next parent, whose layout decides for itself (design §13.1, "The overflow").
        ref UiNode n = ref Nodes.GetRef(node);
        n.Parent = default;
        n.NextSibling = default;
        if (n.OverflowHidden && n.HasOverflowEntry)
        {
            NoteOverflowItemLeft(node);
        }

        n.OverflowHidden = false;
        WindowOf(node).Actions.LinkChanged(node);
        ItemsChanged(parent);
    }

    // Frees a node and its subtree, children first. The links are read before each slot is freed (design §2.5).
    private void FreeSubtree(NodeHandle node)
    {
        NodeHandle child = Nodes.GetRef(node).FirstChild;
        while (!child.IsNone)
        {
            NodeHandle next = Nodes.GetRef(child).NextSibling;
            FreeSubtree(child);
            child = next;
        }

        RowsOf(node)?.Free(node);

        if (_spanPins.Count > 0)
        {
            _ = _spanPins.Remove(node);
        }

        if (_zooms.Count > 0)
        {
            _ = _zooms.Remove(node);
        }

        if (_swipeHosts.Count > 0)
        {
            _ = _swipeHosts.Remove(node);
        }

        FreeTrimmed(node, Nodes.GetRef(node).Text);

        FreeOverflow(node);
        if (_focusSignals.Count > 0)
        {
            _ = _focusSignals.Remove(node);
        }

        if (_testIds.Count > 0)
        {
            _ = _testIds.Remove(node);
        }

        if (_a11y.Info.Count > 0)
        {
            _ = _a11y.Info.Remove(node);
            _ = _a11y.ExcludedByApp.Remove(node);
        }

        if (_a11y.Part.Count > 0)
        {
            _ = _a11y.Part.Remove(node);
            _ = _a11y.ExcludedByPart.Remove(node);
        }

        if (_a11y.Theme.Count > 0 && _a11y.Theme.Remove(node))
        {
            _ = _a11y.PartOwn.Remove(node);
        }

        if (_a11y.Values.Count > 0)
        {
            _ = _a11y.Values.Remove(node);
        }

        if (_a11y.Ranges.Count > 0)
        {
            _ = _a11y.Ranges.Remove(node);
        }

        if (_a11y.RoleDescriptions.Count > 0)
        {
            _ = _a11y.RoleDescriptions.Remove(node);
        }

        if (_a11y.NameSeparators.Count > 0)
        {
            _ = _a11y.NameSeparators.Remove(node);
        }

        if (_a11y.Added.Count > 0)
        {
            _ = _a11y.Added.Remove(node);
        }

        if (_a11y.Places.Count > 0)
        {
            _ = _a11y.Places.Remove(node);
        }

        if (_itemSets is { Count: > 0 })
        {
            _ = _itemSets.Remove(node);
        }

        if (_a11y.Setters.Count > 0)
        {
            _ = _a11y.Setters.Remove(node);
        }

        FreeFocusTarget(node);

        ForgetContainIntrinsicSize(node);

        if (_a11y.Anchors.Count > 0)
        {
            _ = _a11y.Anchors.Remove(node);
        }

        if (_a11y.Handlers.Count > 0)
        {
            _ = _a11y.Handlers.Remove(node);
        }

        if (
            _a11y.Relations.Count > 0
            && _a11y.Relations.Remove(node, out AccessibilityRelations? relations)
            && WindowOf(node).MadeAccessibility is { IsActive: true } accessibility
        )
        {
            accessibility.ForgetRelations(node, relations);
        }

        // A node that relations name: its holders are marked, and the tree keeps nothing for it.
        if (WindowOf(node).MadeAccessibility is { IsActive: true, RelationTargetCount: > 0 } named)
        {
            named.ForgetTarget(node);
        }

        // A node kept while it was hidden goes: it is never shown again.
        if (WindowOf(node).MadeAccessibility is { IsActive: true, HiddenCount: > 0 } hidden)
        {
            hidden.ForgetHidden(node);
        }

        // Its watches stop now: a freed node gets no later update that would take its node away.
        if (WindowOf(node).MadeAccessibility is { IsActive: true, WatchCount: > 0 } watched)
        {
            watched.ForgetWatches(node);
        }

        if (_a11y.Children.Count > 0)
        {
            _ = _a11y.Children.Remove(node);
        }

        // A node owned, or an owner: the tree puts the owned nodes back under the nodes above them.
        if (_a11y.Owners.Count > 0)
        {
            _ = _a11y.Owners.Remove(node);
            if (WindowOf(node).MadeAccessibility is { IsActive: true } owners)
            {
                owners.ForgetOwnership(node);
            }
        }

        if (ForContainers.Count > 0)
        {
            _ = ForContainers.Remove(node);
        }

        // The scope that made the node a drop target can live on: it is where DropTarget was called.
        if (DropTargets is { Count: > 0 } targets)
        {
            _ = targets.Remove(node);
        }

        if (_keepAlive.Count > 0)
        {
            _ = _keepAlive.Remove(node);
        }

        if (Nodes.GetRef(node).Text is { LocaleLeaves: not null } localized)
        {
            ForgetLocale(node, localized);
        }

        if (LinkLeaves > 0 && Nodes.GetRef(node).Text?.Ranges?.HasLinks == true)
        {
            LinkLeaves--;
        }

        if (SelectionAreas > 0 && Nodes.GetRef(node).Input?.SelectsText == true)
        {
            SelectionAreas--;
        }

        if (FocusableWhenDisabledNodes > 0 && Nodes.GetRef(node).Input?.FocusableWhenDisabled == true)
        {
            FocusableWhenDisabledNodes--;
        }

        ForgetGroupLook(node);
        if (TriedStyles.IsActive)
        {
            _tried?.Forget(node);
        }

        _textStyles?.Forget(node, (Nodes.GetRef(node).TextStyleMarks & TextStyleMarks.Holds) != 0);
        ErrorReporting.Forget(this, node);
        UiWindow window = WindowOf(node);
        Nodes.Free(node);
        window.NodeGone();
    }

    // The disabled state of a node and its subtree: its own mark or its parent's state; parentChanged says whether the parent's
    // state, or the parent, is new. Values are copied before each step down.
    private void SetDisabledStates(NodeHandle node, bool inherited, bool parentChanged)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        bool disabled = inherited || n.Input?.Disabled == true;

        // What an action does may be another answer now: the node's handlers and its scrolling are passed over while it is
        // disabled, and a move of the focus has one node more or fewer to go to (FocusActions).
        bool changed = ((n.Pseudo & PseudoState.Disabled) != 0) != disabled;
        if (changed)
        {
            WindowOf(node).Actions.RouteChanged(node);
            if (n.Input is { Focusable: true })
            {
                WindowOf(node).Actions.OrderChanged();
            }
        }
        else if (parentChanged && FocusableWhenDisabledNodes > 0 && n.Input is { Focusable: true, FocusableWhenDisabled: true, Disabled: true })
        {
            // Its own mark keeps it disabled, but whether it takes the focus follows its parent's state (design §13.1, "Focusable
            // while disabled"), so a move of the focus has one node more or fewer to go to.
            WindowOf(node).Actions.OrderChanged();
        }

        // The visibility the looks set follows with the focus where it is: SetDisabled takes the focus from a subtree it disables
        // afterwards (LoseIfDisabled), and a subtree put under a disabled parent holds no focus (ShowJoined).
        if (WriteState(node, PseudoState.Disabled, disabled))
        {
            ShowOnStateChangeKeepingFocus(node, PseudoState.Disabled);
        }

        // A disabled node is neither hovered nor pressed (design §7): a press a key made, which no pointer's up clears, ends here
        // (PR #360's review). The pointer's press list clears its own nodes on the up.
        if (disabled)
        {
            if (WriteState(node, PseudoState.Pressed, on: false))
            {
                ShowOnStateChangeKeepingFocus(node, PseudoState.Pressed);
            }

            UiWindow window = WindowOf(node);
            if (window.PressedByKey == node)
            {
                window.PressedByKey = default;
            }
        }

        NodeHandle child = Nodes.GetRef(node).FirstChild;
        while (!child.IsNone)
        {
            NodeHandle next = Nodes.GetRef(child).NextSibling;
            SetDisabledStates(child, disabled, changed);
            child = next;
        }
    }

    /// <summary>
    /// Gives a subtree that hangs from no node to a window, with the work that waits for it, so that it can be put under a node there:
    /// <see cref="AppendChild"/> and <see cref="InsertAfter"/> take a child of their own window alone (design §2.7, "今の窓"). Only a
    /// movable content goes to another window.
    /// </summary>
    /// <param name="top">The top of the subtree.</param>
    /// <param name="window">The window.</param>
    internal void GiveToWindow(NodeHandle top, UiWindow window)
    {
        if (!Nodes.GetRef(top).Parent.IsNone)
        {
            Invariant.Fail("A subtree that hangs from a node was given to another window.");
        }

        SetDepth(top, 0, attached: false, window);
    }

    // Whether an attached node has the depth and the window it would be given.
    private bool IsRightAt(NodeHandle node, int depth, UiWindow window)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        return n.Depth == depth && n.IsAttached && n.Dirty.Window == window.Number;
    }

    // Values are copied before each step down, so no ref is held across the recursion (design §2.5).
    private void SetDepth(NodeHandle node, int depth, bool attached, UiWindow window)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        n.Depth = depth;
        n.IsAttached = attached;
        if (n.Dirty.Window != window.Number)
        {
            window.TakeNode(node, ref n);
        }

        // A content keeps its depth, its attachment, and its window until its place hangs from the root, as a node taken out does: the
        // parts made around the place are put together from the inside, and each step would walk the content.
        // One that comes to the depth it had, in the window it was in, is right already.
        if (IsPlace(node) && (!attached || IsRightAt(n.FirstChild, depth + 1, window)))
        {
            return;
        }

        NodeHandle child = n.FirstChild;
        while (!child.IsNone)
        {
            NodeHandle next = Nodes.GetRef(child).NextSibling;
            SetDepth(child, depth + 1, attached, window);
            child = next;
        }
    }

    // The accessibility information of the tree's nodes and the tree made from it (design §4.4.1).
    // Adds a node to a set of the excluded nodes, or takes it out.
    private static bool Note(HashSet<NodeHandle> excluded, NodeHandle node, bool isExcluded) =>
        isExcluded ? excluded.Add(node) : excluded.Count > 0 && excluded.Remove(node);

    private sealed class AccessibilityTables
    {
        // The app's information of the nodes that have one.
        public Dictionary<NodeHandle, AccessibilityInfo> Info { get; } = [];

        // The parts' information of the nodes that have one.
        public Dictionary<NodeHandle, AccessibilityInfo> Part { get; } = [];

        // The themes' information of the nodes that have one (SetThemeAccessibility), which Part holds over the primitive's.
        public Dictionary<NodeHandle, AccessibilityInfo> Theme { get; } = [];

        // The primitives' own information of the nodes a theme gave information, before the theme's went over it.
        public Dictionary<NodeHandle, AccessibilityInfo> PartOwn { get; } = [];

        // The nodes the app's or the part's information leaves out of the tree (AccessibilityInfo.Excluded).
        public HashSet<NodeHandle> ExcludedByApp { get; } = [];

        public HashSet<NodeHandle> ExcludedByPart { get; } = [];

        // The signals of the nodes' values (a text field's text).
        public Dictionary<NodeHandle, Signal<string>> Values { get; } = [];

        // What gives the nodes' values in a range (a slider's thumbs).
        public Dictionary<NodeHandle, IAccessibilityRange> Ranges { get; } = [];

        // The texts of what kind of part the nodes are (a rating's).
        public Dictionary<NodeHandle, string> RoleDescriptions { get; } = [];

        // The texts that join the names of the nodes' children into their names (a table's row).
        public Dictionary<NodeHandle, string> NameSeparators { get; } = [];

        // The states a part that wraps the nodes' parts adds to them (a field's Invalid and Required).
        public Dictionary<NodeHandle, SemanticsStates> Added { get; } = [];

        // The nodes' places in their sets, and the numbers of the items they hold (a candidate list's rows and the list).
        public Dictionary<NodeHandle, (int Place, int Count)> Places { get; } = [];

        // The anchors of the popups, with the popup each opens.
        public Dictionary<NodeHandle, PopupBlock> Anchors { get; } = [];

        // What writes the nodes' values from outside (a text field's text).
        public Dictionary<NodeHandle, Action<string>> Setters { get; } = [];

        // The handlers of the actions other than a click (OnIncrement and the others).
        public Dictionary<NodeHandle, AccessibilityHandlers> Handlers { get; } = [];

        // The relations the nodes hold (LabelledBy and the others).
        public Dictionary<NodeHandle, AccessibilityRelations> Relations { get; } = [];

        // The functions that add the nodes a node's draw function holds (AccessibleChildren).
        public Dictionary<NodeHandle, AccessibleChildrenFunc> Children { get; } = [];

        // The signals of the owners of the nodes that have one (AccessibleOwner), by the node owned.
        public Dictionary<NodeHandle, IReadOnlySignal<Element>> Owners { get; } = [];
    }
}
