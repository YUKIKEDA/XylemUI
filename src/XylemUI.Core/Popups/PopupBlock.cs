using System.Numerics;

namespace XylemUI;

/// <summary>
/// What a <see cref="ElementExtensions.Popup"/> keeps (design §7.3, "API"): while its signal is true, a part made in a scope of its
/// own under the block's, put in a new root that the host opens; when the signal turns false, the part leaves (with the motion, if
/// any) and its scope is disposed. A popup that closes itself (an outside press, Esc, the window's deactivation, a scroll) writes
/// false to the signal.
/// </summary>
internal sealed class PopupBlock
{
    private readonly UiTree _tree;
    private readonly Signal<bool> _isOpen;
    private readonly Func<Element> _render;
    private readonly Action<NodeHandle>? _opened;
    private readonly ScopeRef _owner;

    // The frame's motion (PopupOptions.Motion), kept from one opening to the next; and every motion of the open popup, the frame's
    // and those its content asked for while it was made (Animate), which it waits for before it is gone.
    private readonly Presence? _framePresence;
    private readonly List<Presence> _presences = [];

    // The name of the scope that made the block, which the report of content that failed carries.
    private readonly string? _maker;

    // The node the popup opens against: the one given, or the one it was last opened at (OpenAt).
    private NodeHandle _anchor;

    // The window it opens in: the anchor's once that one is in a root.
    private UiWindow _window;
    private ScopeHandle _part;
    private PopupHandle? _popup;
    private PopupOptions _options;

    // The signs of the motions' offsets: -1 on an axis the placement flipped to the other side (Placed).
    private Vector2 _flip = Vector2.One;

    // The reader of the side the popup was placed on, made the first time the content asks for it (PlacedSide).
    private PopupPlacedSide? _placedSide;

    private PopupBlock(
        UiTree tree,
        NodeHandle anchor,
        Signal<bool> isOpen,
        Func<Element> render,
        PopupOptions options,
        Action<NodeHandle>? opened,
        ScopeRef owner,
        string? maker
    )
    {
        _tree = tree;
        _window = tree.WindowOfPart(anchor);
        _maker = maker;
        _anchor = anchor;
        _isOpen = isOpen;
        _render = render;
        _options = options;
        _opened = opened;
        _owner = owner;
        _framePresence = options.Motion is { } motion ? new Presence(this, motion) : null;

        // A standard or attached popup the anchor opens makes it expandable to assistive technology; a tooltip, a drag's preview,
        // a popup that takes no focus, a popup of the window, and the context menu of a node with an open state of its own do not
        // (§4.4.1, "Expandable anchors").
        if (options.MarksAnchor && !options.LeavesAnchorState && !anchor.IsNone)
        {
            tree.AddPopupAnchor(anchor, this);
        }
    }

    /// <summary>
    /// Gets the open popup, or <see langword="null"/> while it is closed.
    /// </summary>
    internal PopupHandle? Popup => _popup;

    /// <summary>
    /// Gets or sets how the popup is placed and closed the next time it opens: a context menu places each opening at its own point
    /// (design §13.1, <c>ContextMenu</c>). The motion stays the one the block was made with.
    /// </summary>
    internal PopupOptions Options
    {
        get => _options;
        set => _options = Verified(value) with { Motion = _options.Motion };
    }

    /// <summary>
    /// Gets or sets what runs when the popup has left: its root out of the tree and its part's scope disposed, after the motions of
    /// its leaving (design §13.1, "The dialog and flyout group": the awaited dialog's scope goes then). It does not run when the
    /// block's own scope is disposed.
    /// </summary>
    internal Action? Closed { get; set; }

    /// <summary>
    /// Gets or sets the node of a modal popup's content that is its surface, whose box a point outside of is the backdrop (design
    /// §6.0.2, "モーダルのポップアップ"); none for the content's own box. A dialog's content fills the window and centers its surface
    /// (design §13.1, "Dialog"), so that its own box would leave no backdrop for the window's title bar. Set while the content is made,
    /// for that opening.
    /// </summary>
    internal NodeHandle Surface { get; set; }

    /// <summary>
    /// Gets or sets what tells that a press on the modal popup's backdrop does not close it now, though its options say it does, and
    /// that <see cref="OverlayPopupHost.CloseFront"/> (Esc) does not either: a dialog whose cancel button is disabled (design §13.1,
    /// "The dialog and flyout group", PR #1107's question 2), or a progress dialog while its work runs. Set while the content is made,
    /// for that opening.
    /// </summary>
    internal Func<bool>? KeepsOpen { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the popup was last closed by a press outside it that landed on its anchor (design
    /// §13.1, "The dialog and flyout group", "Flyout", PR #1137's question 1): the press goes on to the anchor, whose click would
    /// open the popup again at once. A flyout of <see cref="PopupShowMode.Transient"/> reads it, and clears it.
    /// </summary>
    internal bool ClosedByAnchorPress { get; set; }

    /// <summary>
    /// Gets or sets what runs when a press outside the popup has closed it, after <see cref="Dismiss"/>, with the node the press
    /// landed on (none when it landed on no node): a date and time field reads what was typed then, though the press is consumed and
    /// the focus comes back to the field, unless the press landed in the field itself (design §13.1, "カレンダーのボタン（行 B12a）").
    /// </summary>
    internal Action<NodeHandle>? OutsidePressed { get; set; }

    /// <summary>
    /// Gets the block whose popup's content is being made now, on the UI thread; <see langword="null"/> outside it. The content asks
    /// it for the motions of its own nodes (<see cref="Animate"/>).
    /// </summary>
    internal static PopupBlock? Building { get; private set; }

    /// <summary>
    /// Gets or sets what made the block, for a primitive to know its own popups: the menus that a chosen item closes together
    /// (design §13.1, <c>MenuItem</c>).
    /// </summary>
    internal object? Owner { get; set; }

    /// <summary>
    /// Makes a block in a scope of its own under the current one, which opens the popup while the signal is true.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="anchor">The node the popup is placed against; none for the tree's root, read each time the popup opens, which a
    /// popup that does not mark its anchor (<see cref="PopupOptions.MarksAnchor"/>) may take before the tree has its root, and for a
    /// popup of many anchors (<see cref="AddAnchor"/>).</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="render">What the popup shows.</param>
    /// <param name="options">How it is placed and closed.</param>
    /// <param name="opened">What runs each time the popup has opened, with its root: a menu focuses its first item there.</param>
    /// <param name="owner">What made the block (<see cref="Owner"/>), set before the popup first opens.</param>
    /// <returns>The block.</returns>
    /// <exception cref="ArgumentException">The options are modal and not <see cref="PopupShowMode.Standard"/>.</exception>
    internal static PopupBlock Create(
        UiTree tree,
        NodeHandle anchor,
        Signal<bool> isOpen,
        Func<Element> render,
        PopupOptions options,
        Action<NodeHandle>? opened = null,
        object? owner = null
    )
    {
        PopupOptions.Verify(options);
        PopupBlock? block = null;
        string? maker = Scope.NameOf(Scope.CurrentRef);
        _ = Scope.Create(
            () =>
            {
                block = new PopupBlock(tree, anchor, isOpen, render, options, opened, Scope.CurrentRef, maker) { Owner = owner };
                PopupBlock made = block;
                Scope.OnCleanup(made.CloseNow);
                _ = Effect.Create(() => made.Change(isOpen.Get()));

                // A new range of an attached popup's anchor places it again in the next frame (design §7.3, "Where the second kind
                // goes"); a frame with a layout or a paint update places it anyway.
                if (options.IsAttachedShow && options.AnchorRange is { } range)
                {
                    _ = Effect.Create(() =>
                    {
                        _ = range.Get();
                        if (made._popup is { Closing: false } popup)
                        {
                            Invalidation.Invalidate(tree, popup.Root, ChangeKind.Color);
                        }
                    });
                }
            },
            "Popup"
        );
        return block!;
    }

    /// <summary>
    /// Records a node as one more the popup opens against (<see cref="OpenAt"/>): one block then serves every cell of a list, and a
    /// cell made while the list scrolls makes no block (design §13.1, "絵文字の選択").
    /// </summary>
    /// <param name="node">The node, which is expandable to assistive technology as an anchor is.</param>
    internal void AddAnchor(NodeHandle node) => _tree.AddPopupAnchor(node, this);

    /// <summary>
    /// Opens the popup against a node, by writing true to its signal, as the anchor's app does: a popup open against another node
    /// leaves that one first. Assistive technology's Expand comes here (design §4.4.1).
    /// </summary>
    /// <param name="node">The block's anchor, or one of <see cref="AddAnchor"/>.</param>
    internal void OpenAt(NodeHandle node)
    {
        bool moves = _anchor != node && _popup is not null;
        if (moves && _popup is { Closing: false })
        {
            Leave();
        }

        _anchor = node;
        _isOpen.Set(true);

        // The signal may have been true all along, and then runs no effect.
        if (moves)
        {
            Change(true);
        }
    }

    /// <summary>
    /// Turns the open popup, of <see cref="PopupShowMode.Transient"/>, into a standard one (<see cref="OverlayPopupHost.ShowStandard"/>);
    /// the next opening takes <see cref="Options"/> again.
    /// </summary>
    /// <param name="options">The standard options.</param>
    /// <returns>Whether it turned.</returns>
    internal bool ShowStandard(PopupOptions options) => _popup is { } popup && OverlayHost().ShowStandard(popup, Verified(options));

    /// <summary>
    /// Closes the popup as it closes itself, and writes false to its signal (design §7.3, "Closing").
    /// </summary>
    internal void Dismiss()
    {
        if (_popup is { Closing: false })
        {
            Leave();
        }

        // The effect then sees the popup closing already.
        _isOpen.Set(false);
    }

    /// <summary>
    /// Moves a node of the popup's content when the popup opens and leaves, apart from the frame (design §7.3, "Motion"): a dialog
    /// moves its surface and its backdrop each with its own motion (design §13.1, "The dialog and flyout group", "Motion"). It is
    /// called while the content is made (<see cref="Building"/>), and holds for that opening; the popup is gone once every motion of
    /// it has left.
    /// </summary>
    /// <param name="node">The node of the content.</param>
    /// <param name="motion">How it enters and leaves.</param>
    internal void Animate(NodeHandle node, ShowMotion motion) => _presences.Add(new Presence(this, motion) { Node = node });

    /// <summary>
    /// Takes where the placement put the popup: the axes it flipped the popup on (design §2.14, "Extending ShowMotion"), on which the
    /// motions' offsets turn, so that a popup that went to the other side of its anchor slides in from that side, a change writing
    /// the presences again; and the side it faces its anchor with, for the reader the content took (design §7.3, "The side it was
    /// placed on").
    /// </summary>
    /// <param name="flippedX">Whether the popup went to the other side horizontally.</param>
    /// <param name="flippedY">Whether the popup went to the other side vertically.</param>
    /// <param name="side">The side of the popup that faces its anchor (design §7.3, "The side it was placed on"); not read when the
    /// content took no reader.</param>
    /// <param name="anchorAt">Where the anchor's center falls along the side.</param>
    /// <returns>Whether the side or the place along it changed, which the content's draw functions read.</returns>
    internal bool Placed(bool flippedX, bool flippedY, PopupSide side, float anchorAt)
    {
        bool changed = _placedSide?.Write(side, anchorAt) == true;
        var flip = new Vector2(flippedX ? -1 : 1, flippedY ? -1 : 1);
        if (flip == _flip)
        {
            return changed;
        }

        _flip = flip;
        foreach (Presence presence in _presences)
        {
            presence.Write();
        }

        return changed;
    }

    /// <summary>
    /// Gets the reader of the side the popup was placed on (design §7.3, "The side it was placed on"), made the first time its
    /// content asks for it and kept for every opening.
    /// </summary>
    internal PopupPlacedSide PlacedSide => _placedSide ??= new PopupPlacedSide();

    /// <summary>
    /// Gets a value indicating whether the popup's content took the reader of the side it was placed on: the placement finds the
    /// side only then.
    /// </summary>
    internal bool ReadsPlacedSide => _placedSide is not null;

    private void Change(bool open)
    {
        if (open)
        {
            if (_popup is { Closing: true })
            {
                Finish();
            }

            if (_popup is null)
            {
                Open();
            }

            return;
        }

        OverlayHost().StopWaiting(this);
        if (_popup is { Closing: false })
        {
            Leave();
        }
    }

    /// <summary>
    /// Gets a value indicating whether the anchor is in a root, or gone: a popup that waited can then open, or be dropped.
    /// </summary>
    internal bool AnchorInRoot => Anchor is { IsNone: false } anchor && (!_tree.Nodes.IsAlive(anchor) || _tree.Nodes.GetRef(anchor).IsAttached);

    /// <summary>
    /// Gets the node the popup is placed against: the one given or last opened at, or, when there is none, the tree's root as it is
    /// now. A teaching tip with no target is declared while the window's root function runs, before the tree has its root (design
    /// §13.1, "TeachingTip").
    /// </summary>
    internal NodeHandle Anchor => _anchor.IsNone ? _window.Root : _anchor;

    /// <summary>
    /// Opens the popup that waited for its anchor to join a root, when it is still asked for (<see cref="OverlayPopupHost.OpenWaiting"/>).
    /// </summary>
    internal void OpenWaiting()
    {
        if (_popup is null && _isOpen.Peek())
        {
            Open();
        }
    }

    // The part made, put in a frame placed against the anchor, in a root of its own. An anchor that is in no root yet (a node of a
    // part being made, a popup's content among them) waits for the next frame: the popup it is in, if any, is not known before.
    private void Open()
    {
        NodeHandle anchor = Anchor;
        if (anchor.IsNone)
        {
            OverlayHost().Wait(this);
            return;
        }

        if (!_tree.Nodes.IsAlive(anchor))
        {
            return;
        }

        if (!_tree.Nodes.GetRef(anchor).IsAttached)
        {
            OverlayHost().Wait(this);
            return;
        }

        _window = _tree.WindowOfPart(anchor);
        _presences.Clear();
        _flip = Vector2.One;
        _ = _placedSide?.Write(PopupSide.None, 0);
        Surface = default;
        KeepsOpen = null;
        (NodeHandle content, ScopeHandle part) = Build();
        NodeHandle root = _tree.CreateNode(_window, new LayoutStyle());
        bool fills = _options.Placement.Fills;
        LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
        NodeHandle frame = _tree.CreateNode(
            _window,
            new LayoutStyle
            {
                Position = Position.Absolute,
                Inset = fills
                    ? new EdgeInsets<LengthPercentageAuto>(zero, zero, zero, zero)
                    : new EdgeInsets<LengthPercentageAuto>(zero, zero, default, default),
            }
        );
        _tree.AppendChild(frame, content);
        _tree.AppendChild(root, frame);

        // The content's box takes the pointer, so that a press on it does not reach the window behind and close it (design §7.3,
        // "Hit testing"); a modal popup's root takes it everywhere. A drag's preview, and a popup that lets the pointer through, take
        // none, frame or content: the drag's hit tests find the targets under it (design §7.3, "The drag's preview root", PR #599's
        // review), and an annotated bar's detail label leaves the pointer over the bar (design §7.3, "Passing the pointer").
        if (_options.TakesNoPointer)
        {
            _tree.SetHitTestVisible(root, false);
        }
        else if (!fills)
        {
            _tree.SetBlocksPointer(frame, true);
        }

        if (_options.IsModal)
        {
            // The modal root takes the pointer over the whole window, behind its content (design §7.3, "Closing").
            _tree.SetBlocksPointer(root, true);
        }

        _part = part;
        _popup = OverlayHost().Open(anchor, root, frame, _options, this);
        if (_framePresence is not null)
        {
            _framePresence.Node = frame;
            _presences.Add(_framePresence);
        }

        foreach (Presence presence in _presences)
        {
            presence.Start(0);
        }

        // A list of its own, as a presence that arrives at once may finish the popup, which clears the list.
        for (int i = 0, count = _presences.Count; i < count && i < _presences.Count; i++)
        {
            _presences[i].Run(1);
        }

        _opened?.Invoke(root);
    }

    // The popup leaves: at once, or with the motion, taking neither the pointer nor the focus meanwhile.
    private void Leave()
    {
        PopupHandle popup = _popup!;
        OverlayHost().BeginClose(popup);
        if (_presences.Count == 0)
        {
            Finish();
            return;
        }

        // A presence that arrives at once finishes the popup when it is the last one out, which clears the list.
        for (int i = 0, count = _presences.Count; i < count && i < _presences.Count; i++)
        {
            _presences[i].Run(0);
        }
    }

    // A motion arrived at 0: the popup is gone once every one of them has.
    private void Left()
    {
        if (_popup is not { Closing: true })
        {
            return;
        }

        foreach (Presence presence in _presences)
        {
            if (!presence.Out)
            {
                return;
            }
        }

        Finish();
    }

    // The popup is gone: its root out of the tree and its part's scope disposed; Closed runs after a leave, not after a disposal.
    private void Finish(bool left = true)
    {
        PopupHandle? popup = _popup;
        if (popup is null)
        {
            return;
        }

        _popup = null;
        foreach (Presence presence in _presences)
        {
            presence.Stop();
        }

        _presences.Clear();
        OverlayHost().Close(popup);
        if (_tree.Nodes.IsAlive(popup.Root))
        {
            _tree.Remove(popup.Root);
        }

        ScopeHandle part = _part;
        _part = default;
        if (!part.IsNone)
        {
            Scope.Dispose(part);
        }

        if (left)
        {
            Closed?.Invoke();
        }
    }

    // The block's scope was disposed (its anchor's part went away): the popup goes at once, its signal left as it is.
    private void CloseNow()
    {
        OverlayHost().StopWaiting(this);
        if (_popup is { Closing: false } popup)
        {
            OverlayHost().BeginClose(popup);
        }

        Finish(left: false);
    }

    private static PopupOptions Verified(PopupOptions options)
    {
        PopupOptions.Verify(options);
        return options;
    }

    private OverlayPopupHost OverlayHost() => _window.Popups;

    // Makes the part in a new scope under the block's own, with the tree as the current one, as Show makes its parts: content that
    // throws, or that is a node that cannot be the popup's root, is reported, and the error node is the root (design §2.2.2).
    private (NodeHandle Node, ScopeHandle Scope) Build()
    {
        Element element = default;
        ScopeHandle made = default;
        UiWindow? previousWindow = UiWindow.Current;
        Computation? running = ReactiveRuntime.Current;
        if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope of Popup was disposed.");
        }

        PopupBlock? building = Building;
        UiWindow.Current = _window;
        ReactiveRuntime.Current = null;
        Building = this;
        try
        {
            made = Scope.Create(
                () =>
                {
                    try
                    {
                        element = _render();
                        ErrorNode.Verify(_tree, element, "The content of Popup must be a node of the same window with no parent.");
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        element = ErrorNode.Create(_tree, exception, _maker);
                    }
                },
                "Popup part"
            );
        }
        finally
        {
            Building = building;
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
            Scope.Exit(previousScope);
        }

        return (element.Node, made);
    }

    // How far a node of the popup is in, moved on the window's frames along a motion's curve (design §2.14): the frame's presence, as
    // Show's, or that of a node the content asked to move (Animate).
    private sealed class Presence(PopupBlock block, ShowMotion motion) : Ticking
    {
        private PresenceCourse _course = new();
        private bool _started;
        private TimeSpan _start;

        // The node it moves.
        public NodeHandle Node { get; set; }

        // Whether it is at 0 and not moving: it has left.
        public bool Out => _course.Value == 0 && Slot < 0;

        public void Start(float value)
        {
            _course.Set(value);
            Write();
        }

        public void Run(float to)
        {
            if (!_course.Begin(to, motion, block._window.Animations.ReduceMotion))
            {
                Stop();
                Write();
                Arrived();
                return;
            }

            _started = false;
            block._window.Animations.Add(this);
        }

        public void Stop() => LeaveClock();

        internal override bool Tick(TimeSpan now)
        {
            if (!_started)
            {
                _started = true;
                _start = now;
            }

            TimeSpan length = _course.Length(motion);
            double progress = length <= TimeSpan.Zero ? 1 : (now - _start) / length;
            if (progress < 1)
            {
                _course.At(motion, (float)progress);
                Write();
                return true;
            }

            _ = _course.End();
            Write();

            // Out of the clock's list before Arrived, so that Out reads that it has left; the clock's own removal then finds it gone.
            Stop();
            Arrived();
            return false;
        }

        // Writes the presence again, with the signs of the axes the placement flipped (Placed).
        public void Write()
        {
            if (block._tree.Nodes.IsAlive(Node))
            {
                block._tree.SetPresence(Node, _course.Value, motion, block._flip);
            }
        }

        private void Arrived()
        {
            if (_course.Value == 0)
            {
                block.Left();
            }
        }
    }
}
