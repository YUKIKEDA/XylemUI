using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The input part of a node (design §7, "Pointer input" and "Keys and the focus"): its handlers, its cursor, whether it blocks the
/// pointer without a handler, and whether it takes the focus. Only a node with any of them has one (<see cref="UiNode.Input"/>); the
/// tree makes it at the first setter, as it makes <see cref="NodeVisual"/>.
/// </summary>
/// <remarks>
/// The handlers are arrays that a change replaces, so that a handler that adds or removes one while the event is delivered does not
/// change the array being walked. Adding or removing allocates; delivering does not.
/// </remarks>
internal sealed class NodeInput
{
    // The rarer marks share one byte, so that the count of the group looks that set a visibility (GroupShowDependents) fits the
    // object's 128 bytes (row G1; WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds).
    private const byte UnselectableBit = 1;
    private const byte SelectsTextBit = 2;
    private const byte IsItemSetBit = 4;
    private const byte HitTestInvisibleBit = 8;
    private const byte InvisibleBit = 16;
    private const byte OwnInvisibleBit = 32;
    private const byte SwipesBit = 64;

    private byte _bits;

    /// <summary>
    /// Gets the pointer handlers, in the order they were added.
    /// </summary>
    public HandlerEntry[] Handlers { get; private set; } = [];

    /// <summary>
    /// Gets the key handlers, in the order they were added.
    /// </summary>
    public KeyHandlerEntry[] KeyHandlers { get; private set; } = [];

    /// <summary>
    /// Gets the focus handlers, in the order they were added.
    /// </summary>
    public FocusHandlerEntry[] FocusHandlers { get; private set; } = [];

    /// <summary>
    /// Gets the text input handlers, in the order they were added.
    /// </summary>
    public TextHandlerEntry[] TextHandlers { get; private set; } = [];

    /// <summary>
    /// Gets the action handlers (design §7, "Shortcuts and actions"), in the order they were added.
    /// </summary>
    public ActionHandlerEntry[] ActionHandlers { get; private set; } = [];

    /// <summary>
    /// Gets what the node calls itself for the key bindings (design §7, "Shortcuts and actions"): the context of the part that
    /// made the node and the context the app gave it, as one; <see langword="null"/> for a node with neither.
    /// </summary>
    public KeyContext? KeyContext { get; private set; }

    /// <summary>
    /// Gets the context of the part that made the node; <see langword="null"/> for none.
    /// </summary>
    public KeyContext? PartKeyContext { get; private set; }

    /// <summary>
    /// Gets the context the app gave the node; <see langword="null"/> for none.
    /// </summary>
    public KeyContext? AppKeyContext { get; private set; }

    /// <summary>
    /// Sets one of the node's two contexts; the other stays.
    /// </summary>
    /// <param name="context">The context; <see langword="null"/> for none.</param>
    /// <param name="part">Whether it is the part's context; otherwise the app's.</param>
    internal void SetKeyContext(KeyContext? context, bool part)
    {
        if (part)
        {
            PartKeyContext = context;
        }
        else
        {
            AppKeyContext = context;
        }

        KeyContext = KeyContext.Join(PartKeyContext, AppKeyContext);
    }

    /// <summary>
    /// Gets or sets the cursor over the node and its descendants that set none; <see langword="null"/> for none.
    /// </summary>
    public CursorKind? Cursor { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether the node writes a hit region with no handler, cursor, or hovered look, so that the
    /// pointer does not reach the nodes behind it.
    /// </summary>
    public bool BlocksPointer { get; internal set; }

    /// <summary>
    /// Gets or sets what the node stands for to the OS in a window drawn without the OS's title bar (design §6.0.2, "領域の印"); 0
    /// for no mark. A marked node writes a hit region with no handler.
    /// </summary>
    public WindowControlArea WindowControl { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the node is the window's minimize, maximize, or close button.
    /// </summary>
    public bool IsWindowButton => WindowControl >= WindowControlArea.Minimize;

    /// <summary>
    /// Gets or sets a value indicating whether the node takes the focus: from a press on it or a descendant, from Tab, and from
    /// <see cref="ElementExtensions.Focus"/>, while neither it nor an ancestor is hidden (design §7, "Keys and the focus").
    /// </summary>
    public bool Focusable { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether a press on the node, or on a descendant with no node that takes the focus between them,
    /// leaves the focus where it is, even when the node takes the focus itself (design §4.9, "A press that keeps the focus"; zed's
    /// button).
    /// </summary>
    public bool KeepsFocusOnPress { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether the node's subtree keeps its text out of a selection area's selection
    /// (<see cref="ElementExtensions.Unselectable"/>, design §4.10).
    /// </summary>
    public bool Unselectable
    {
        get => Has(UnselectableBit);
        internal set => Set(UnselectableBit, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the node is a selection area, whose subtree's text leaves are selected across
    /// (design §4.10): a text leaf in it shows the I-beam (§7, "Cursor shape").
    /// </summary>
    internal bool SelectsText
    {
        get => Has(SelectsTextBit);
        set => Set(SelectsTextBit, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether a part counts the node's items (<see cref="UiTree.TrackItems"/>): a menu, a radio group.
    /// </summary>
    internal bool IsItemSet
    {
        get => Has(IsItemSetBit);
        set => Set(IsItemSetBit, value);
    }

    /// <summary>
    /// Gets or sets the client of the text input the OS's input method reads while the node has the focus (design §4.7).
    /// </summary>
    internal ITextInputClient? TextInputClient { get; set; }

    /// <summary>
    /// Gets or sets the native view that has the OS's keyboard focus while the node has the focus (design §5.0.6, "フォーカスとキー").
    /// </summary>
    internal INativeView? NativeView { get; set; }

    /// <summary>
    /// Gets or sets the node's place in the order of Tab (design §7.1): a smaller index comes first, and the nodes of the same index
    /// come in the order of the tree. 0 by default.
    /// </summary>
    public int TabIndex { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether Tab and Shift+Tab stop at the node when it takes the focus (design §13.1, "The mark
    /// that takes the focus but is no stop of Tab"): <see langword="false"/> leaves the node out of the order of Tab, while a press,
    /// the arrow keys a part handles, and <see cref="ElementExtensions.Focus"/> still give it the focus. <see langword="true"/> by
    /// default.
    /// </summary>
    public bool TabStop { get; internal set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether Tab and Shift+Tab pass the nodes below the node without stopping at them
    /// (<see cref="UiTree.SetTabSkipsInside"/>); the node itself is not changed. <see langword="false"/> by default.
    /// </summary>
    internal bool TabSkipsInside { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the node takes the focus while it is disabled by its own mark (design §13.1, "Focusable
    /// while disabled"): a press and Tab give it the focus, and its handlers are still not called. A node disabled by an ancestor
    /// takes no focus.
    /// </summary>
    public bool FocusableWhenDisabled { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether the node itself is disabled: the mark <see cref="ElementExtensions.Disabled(Element, bool)"/>
    /// writes. The node and its descendants have <see cref="PseudoState.Disabled"/> while it is set (design §7, "Disabled").
    /// </summary>
    public bool Disabled { get; internal set; }

    /// <summary>
    /// Gets or sets the index of the node's hit region in the display list (<see cref="DisplayList.HitEntries"/>), valid while
    /// <see cref="HitBuild"/> is the frame's build.
    /// </summary>
    internal int HitEntry { get; set; }

    /// <summary>
    /// Gets or sets the build of the display list <see cref="HitEntry"/> belongs to (<see cref="WindowFrames.Builds"/>).
    /// </summary>
    internal int HitBuild { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the node and its subtree write no hit region, and draw functions' regions are dropped:
    /// <see cref="ElementExtensions.HitTestVisible"/> set to false (design §7.3).
    /// </summary>
    public bool HitTestInvisible
    {
        get => Has(HitTestInvisibleBit);
        internal set => Set(HitTestInvisibleBit, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the node's <see cref="XylemUI.Visibility"/> is <see cref="Visibility.Hidden"/>: the node
    /// keeps its place in the layout, and the subtree is neither drawn nor hit, takes no focus, and is left out of the accessibility
    /// tree (design §3.2, "Nodes not shown"). It lives here, and not in the layout style, so that a change runs no layout. It is the
    /// node's own (<see cref="OwnInvisible"/>), or what a look of the node's states sets in its place (design §2.13, "状態の間だけ見せる").
    /// </summary>
    public bool Invisible
    {
        get => Has(InvisibleBit);
        internal set => Set(InvisibleBit, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the visibility the node was given (<see cref="UiTree.SetVisibility"/>) is
    /// <see cref="Visibility.Hidden"/>: kept apart from <see cref="Invisible"/>, so that it comes back when the look that replaced it
    /// no longer holds (design §2.13, "状態の間だけ見せる").
    /// </summary>
    public bool OwnInvisible
    {
        get => Has(OwnInvisibleBit);
        internal set => Set(OwnInvisibleBit, value);
    }

    /// <summary>
    /// Gets a value indicating whether the node writes a hit region for its input: a pointer handler, a cursor, the block, the
    /// focus, which a press on the node takes, a window control's mark, which the OS's hit test finds (design §6.0.2), or a state
    /// group's mark (design §2.13), or a swipe's host (design §13.1).
    /// </summary>
    public bool WritesHitRegion =>
        Handlers.Length > 0 || Cursor is not null || BlocksPointer || Focusable || WindowControl != 0 || Group is not null || Swipes;

    /// <summary>
    /// Gets or sets a value indicating whether a touch's or a pen's horizontal drag of the node moves it (design §13.1, "The
    /// content's touch swipe"): the tree keeps what the drag moves (<see cref="UiTree.SwipeHostOf"/>). A node that swipes writes a
    /// hit region, so that a drag over the parts of it no child takes moves it, as over a scroll container.
    /// </summary>
    public bool Swipes
    {
        get => Has(SwipesBit);
        internal set => Set(SwipesBit, value);
    }

    /// <summary>
    /// Gets or sets the key of the node's mark (<see cref="ElementExtensions.StateGroup"/>), which passes the node's states to the
    /// descendants with a look of the same key; <see langword="null"/> for no mark. A marked node writes a hit region with no handler,
    /// so that the pointer over its padding hovers it (design §2.13, "親の状態に従う子の見た目", question 7).
    /// </summary>
    public StateGroup? Group { get; internal set; }

    /// <summary>
    /// Gets or sets the number of the node's descendants whose looks of <see cref="Group"/> resolve to this mark: the nearest ancestor
    /// marked with their key. While it is 0, a change of the node's states asks for no frame (design §2.13, question 6).
    /// </summary>
    public int GroupDependents { get; internal set; }

    /// <summary>
    /// Gets or sets the number of those descendants (<see cref="GroupDependents"/>) whose looks of <see cref="Group"/> set a
    /// visibility (<see cref="PseudoStyles.GroupShows"/>): a change of the node's states sets their visibility again, and while it is
    /// 0, the change walks no descendant (design §2.13, "状態の間だけ見せる").
    /// </summary>
    public int GroupShowDependents { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether a press on the node is the node's own (design §6.0.2, "操作できるノード"): it takes the focus, or
    /// it has a handler of a press, a release, or a click that counts. A node with one ends the walk of the window's control areas
    /// at the client area. Handlers of hover, the wheel, and the touchpad's pan, a cursor, and the block do not count.
    /// </summary>
    public bool TakesPress
    {
        get
        {
            if (Focusable)
            {
                return true;
            }

            foreach (HandlerEntry entry in Handlers)
            {
                if (!entry.Passive && entry.Kind is PointerEventKind.Down or PointerEventKind.Up or PointerEventKind.Click)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Adds a pointer handler.
    /// </summary>
    /// <param name="entry">The handler, with its kind, phase, and scope.</param>
    internal void Add(in HandlerEntry entry) => Handlers = Added(Handlers, entry);

    /// <summary>
    /// Adds a key handler.
    /// </summary>
    /// <param name="entry">The handler, with its kind, phase, and scope.</param>
    internal void Add(in KeyHandlerEntry entry) => KeyHandlers = Added(KeyHandlers, entry);

    /// <summary>
    /// Adds a focus handler.
    /// </summary>
    /// <param name="entry">The handler, with its kind, phase, and scope.</param>
    internal void Add(in FocusHandlerEntry entry) => FocusHandlers = Added(FocusHandlers, entry);

    /// <summary>
    /// Adds a text input handler.
    /// </summary>
    /// <param name="entry">The handler, with its phase and scope.</param>
    internal void Add(in TextHandlerEntry entry) => TextHandlers = Added(TextHandlers, entry);

    /// <summary>
    /// Removes the first pointer handler of the kind and the phase with the same delegate.
    /// </summary>
    /// <param name="kind">The kind of event the handler is for.</param>
    /// <param name="phase">The phase the handler runs in.</param>
    /// <param name="handler">The delegate.</param>
    /// <returns>Whether there was such a handler.</returns>
    internal bool Remove(PointerEventKind kind, EventPhase phase, PointerHandler handler)
    {
        for (int i = 0; i < Handlers.Length; i++)
        {
            if (Handlers[i].Kind == kind && Handlers[i].Phase == phase && Handlers[i].Handler == handler)
            {
                Handlers = Removed(Handlers, i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Removes the first key handler of the kind and the phase with the same delegate.
    /// </summary>
    /// <param name="kind">The kind of event the handler is for.</param>
    /// <param name="phase">The phase the handler runs in.</param>
    /// <param name="handler">The delegate.</param>
    /// <returns>Whether there was such a handler.</returns>
    internal bool Remove(KeyEventKind kind, EventPhase phase, KeyHandler handler)
    {
        for (int i = 0; i < KeyHandlers.Length; i++)
        {
            if (KeyHandlers[i].Kind == kind && KeyHandlers[i].Phase == phase && KeyHandlers[i].Handler == handler)
            {
                KeyHandlers = Removed(KeyHandlers, i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Removes the first focus handler of the kind and the phase with the same delegate.
    /// </summary>
    /// <param name="kind">The kind of event the handler is for.</param>
    /// <param name="phase">The phase the handler runs in.</param>
    /// <param name="handler">The delegate.</param>
    /// <returns>Whether there was such a handler.</returns>
    internal bool Remove(FocusEventKind kind, EventPhase phase, FocusHandler handler)
    {
        for (int i = 0; i < FocusHandlers.Length; i++)
        {
            if (FocusHandlers[i].Kind == kind && FocusHandlers[i].Phase == phase && FocusHandlers[i].Handler == handler)
            {
                FocusHandlers = Removed(FocusHandlers, i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Adds an action handler.
    /// </summary>
    /// <param name="entry">The handler, with its action's type, phase, and scope.</param>
    internal void Add(ActionHandlerEntry entry) => ActionHandlers = Added(ActionHandlers, entry);

    /// <summary>
    /// Removes the first action handler of the action's type and the phase with the same delegate.
    /// </summary>
    /// <param name="actionType">The type of the action the handler is for.</param>
    /// <param name="phase">The phase the handler runs in.</param>
    /// <param name="handler">The delegate.</param>
    /// <returns>Whether there was such a handler.</returns>
    internal bool Remove(Type actionType, EventPhase phase, Delegate handler)
    {
        for (int i = 0; i < ActionHandlers.Length; i++)
        {
            ActionHandlerEntry entry = ActionHandlers[i];
            if (entry.ActionType == actionType && entry.Phase == phase && entry.Handler == handler)
            {
                ActionHandlers = Removed(ActionHandlers, i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Removes the first text input handler of the phase with the same delegate.
    /// </summary>
    /// <param name="phase">The phase the handler runs in.</param>
    /// <param name="handler">The delegate.</param>
    /// <returns>Whether there was such a handler.</returns>
    internal bool Remove(EventPhase phase, TextInputHandler handler)
    {
        for (int i = 0; i < TextHandlers.Length; i++)
        {
            if (TextHandlers[i].Phase == phase && TextHandlers[i].Handler == handler)
            {
                TextHandlers = Removed(TextHandlers, i);
                return true;
            }
        }

        return false;
    }

    private static T[] Added<T>(T[] entries, in T entry)
    {
        var added = new T[entries.Length + 1];
        entries.CopyTo(added, 0);
        added[^1] = entry;
        return added;
    }

    private static T[] Removed<T>(T[] entries, int index)
    {
        // The last handler out leaves the shared empty array, as a node with no handler of the kind has: a new one of length 0
        // would allocate 24 bytes.
        if (entries.Length == 1)
        {
            return [];
        }

        var removed = new T[entries.Length - 1];
        Array.Copy(entries, removed, index);
        Array.Copy(entries, index + 1, removed, index, removed.Length - index);
        return removed;
    }

    private bool Has(byte bit) => (_bits & bit) != 0;

    private void Set(byte bit, bool on) => _bits = on ? (byte)(_bits | bit) : (byte)(_bits & ~bit);
}

/// <summary>
/// A pointer handler of a node: the kind of event and the phase it is called for.
/// </summary>
/// <param name="Kind">The kind of event.</param>
/// <param name="Phase">The phase of a routed event; an enter and a leave call the handlers of either phase.</param>
/// <param name="Handler">The handler.</param>
/// <param name="Scope">The scope that was current when the handler was added, which the handler runs in (design §2.13); none for a
/// handler added outside every scope, which runs in none.</param>
/// <param name="Passive">Whether the handler leaves the node out of the nodes a press belongs to, for the walk of the window's
/// control areas (<see cref="NodeInput.TakesPress"/>): a tooltip's handlers on its anchor (design §6.0.2, "Tooltip").</param>
internal readonly record struct HandlerEntry(PointerEventKind Kind, EventPhase Phase, PointerHandler Handler, ScopeRef Scope, bool Passive = false)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "HandlerEntry";
        }

        var text = RecordText.Begin("HandlerEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A key handler of a node: the kind of event and the phase it is called for.
/// </summary>
/// <param name="Kind">The kind of event.</param>
/// <param name="Phase">The phase of the route.</param>
/// <param name="Handler">The handler.</param>
/// <param name="Scope">The scope the handler runs in, as <see cref="HandlerEntry.Scope"/>.</param>
internal readonly record struct KeyHandlerEntry(KeyEventKind Kind, EventPhase Phase, KeyHandler Handler, ScopeRef Scope)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "KeyHandlerEntry";
        }

        var text = RecordText.Begin("KeyHandlerEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A focus handler of a node: the kind of event and the phase it is called for.
/// </summary>
/// <param name="Kind">The kind of event.</param>
/// <param name="Phase">The phase of the route.</param>
/// <param name="Handler">The handler.</param>
/// <param name="Scope">The scope the handler runs in, as <see cref="HandlerEntry.Scope"/>.</param>
internal readonly record struct FocusHandlerEntry(FocusEventKind Kind, EventPhase Phase, FocusHandler Handler, ScopeRef Scope)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FocusHandlerEntry";
        }

        var text = RecordText.Begin("FocusHandlerEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A text input handler of a node: the phase it is called in.
/// </summary>
/// <param name="Phase">The phase of the route.</param>
/// <param name="Handler">The handler.</param>
/// <param name="Scope">The scope the handler runs in, as <see cref="HandlerEntry.Scope"/>.</param>
internal readonly record struct TextHandlerEntry(EventPhase Phase, TextInputHandler Handler, ScopeRef Scope)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextHandlerEntry";
        }

        var text = RecordText.Begin("TextHandlerEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}
