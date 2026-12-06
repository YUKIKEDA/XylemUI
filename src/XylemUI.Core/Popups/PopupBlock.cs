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
    private readonly NodeHandle _anchor;
    private readonly Signal<bool> _isOpen;
    private readonly Func<Element> _render;
    private readonly Action<NodeHandle>? _opened;
    private readonly ScopeRef _owner;
    private readonly Presence? _presence;

    // The name of the scope that made the block, which the report of content that failed carries.
    private readonly string? _maker;
    private ScopeHandle _part;
    private PopupHandle? _popup;
    private PopupOptions _options;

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
        _maker = maker;
        _anchor = anchor;
        _isOpen = isOpen;
        _render = render;
        _options = options;
        _opened = opened;
        _owner = owner;
        _presence = options.Motion is null ? null : new Presence(this);

        // A standard popup the anchor opens makes it expandable to assistive technology; a tooltip, a drag's preview, and a popup
        // that takes no focus do not (§4.4.1, "Expandable anchors").
        if (options.IsStandard)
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
    /// Gets or sets what made the block, for a primitive to know its own popups: the menus that a chosen item closes together
    /// (design §13.1, <c>MenuItem</c>).
    /// </summary>
    internal object? Owner { get; set; }

    /// <summary>
    /// Makes a block in a scope of its own under the current one, which opens the popup while the signal is true.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="anchor">The node the popup is placed against.</param>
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
            },
            "Popup"
        );
        return block!;
    }

    /// <summary>
    /// Opens the popup as the anchor's app opens it, by writing true to its signal: assistive technology's Expand (design §4.4.1).
    /// </summary>
    internal void Expand() => _isOpen.Set(true);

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
    internal bool AnchorInRoot => !_tree.Nodes.IsAlive(_anchor) || _tree.Nodes.GetRef(_anchor).IsAttached;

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
        if (!_tree.Nodes.IsAlive(_anchor))
        {
            return;
        }

        if (!_tree.Nodes.GetRef(_anchor).IsAttached)
        {
            OverlayHost().Wait(this);
            return;
        }

        (NodeHandle content, ScopeHandle part) = Build();
        NodeHandle root = _tree.CreateNode(new LayoutStyle());
        bool fills = _options.Placement.Fills;
        LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
        NodeHandle frame = _tree.CreateNode(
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
        // "Hit testing"); a modal popup's root takes it everywhere. A drag's preview takes none: the drag's hit tests find the targets
        // under it (design §7.3, "The drag's preview root", PR #599's review).
        if (!fills && !_options.IsDragImage)
        {
            _tree.SetBlocksPointer(frame, true);
        }

        if (_options.IsModal)
        {
            // The modal root takes the pointer over the whole window, behind its content (design §7.3, "Closing").
            _tree.SetBlocksPointer(root, true);
        }

        _part = part;
        _popup = OverlayHost().Open(_anchor, root, frame, _options, this);
        if (_presence is not null)
        {
            _presence.Start(0);
            _presence.Run(1);
        }

        _opened?.Invoke(root);
    }

    // The popup leaves: at once, or with the motion, taking neither the pointer nor the focus meanwhile.
    private void Leave()
    {
        PopupHandle popup = _popup!;
        OverlayHost().BeginClose(popup);
        if (_presence is null)
        {
            Finish();
            return;
        }

        _presence.Run(0);
    }

    // The popup is gone: its root out of the tree and its part's scope disposed.
    private void Finish()
    {
        PopupHandle? popup = _popup;
        if (popup is null)
        {
            return;
        }

        _popup = null;
        _presence?.Stop();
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
    }

    // The block's scope was disposed (its anchor's part went away): the popup goes at once, its signal left as it is.
    private void CloseNow()
    {
        OverlayHost().StopWaiting(this);
        if (_popup is { Closing: false } popup)
        {
            OverlayHost().BeginClose(popup);
        }

        Finish();
    }

    private static PopupOptions Verified(PopupOptions options)
    {
        PopupOptions.Verify(options);
        return options;
    }

    private OverlayPopupHost OverlayHost() => _tree.Popups;

    // Makes the part in a new scope under the block's own, with the tree as the current one, as Show makes its parts: content that
    // throws, or that is a node that cannot be the popup's root, is reported, and the error node is the root (design §2.2.2).
    private (NodeHandle Node, ScopeHandle Scope) Build()
    {
        Element element = default;
        ScopeHandle made = default;
        UiTree? previousTree = UiTree.Current;
        Computation? running = ReactiveRuntime.Current;
        if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope of Popup was disposed.");
        }

        UiTree.Current = _tree;
        ReactiveRuntime.Current = null;
        try
        {
            made = Scope.Create(
                () =>
                {
                    try
                    {
                        element = _render();
                        ErrorNode.Verify(_tree, element, "The content of Popup must be a node of the same tree with no parent.");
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
            ReactiveRuntime.Current = running;
            UiTree.Current = previousTree;
            Scope.Exit(previousScope);
        }

        return (element.Node, made);
    }

    // How far the popup is in, moved on the window's frames along the motion's curve (design §2.14): its frame's presence, as Show's.
    private sealed class Presence(PopupBlock block) : Ticking
    {
        private float _value = 1;
        private float _from;
        private float _to = 1;
        private bool _started;
        private TimeSpan _start;

        public void Start(float value)
        {
            _value = value;
            Write();
        }

        public void Run(float to)
        {
            _from = _value;
            _to = to;
            if (block._tree.Animations.ReduceMotion || _value == to)
            {
                Stop();
                _value = to;
                Write();
                Arrived();
                return;
            }

            _started = false;
            block._tree.Animations.Add(this);
        }

        public void Stop() => block._tree.Animations.Remove(this);

        internal override bool Tick(TimeSpan now)
        {
            if (!_started)
            {
                _started = true;
                _start = now;
            }

            ShowMotion motion = block._options.Motion!;
            TimeSpan length = motion.Duration * Math.Abs(_to - _from);
            double progress = length <= TimeSpan.Zero ? 1 : (now - _start) / length;
            if (progress < 1)
            {
                float p = (float)progress;
                _value = _to > _from ? _from + ((_to - _from) * motion.Curve.Transform(p)) : _to + ((_from - _to) * motion.Curve.Transform(1 - p));
                Write();
                return true;
            }

            _value = _to;
            Write();
            Arrived();
            return false;
        }

        private void Arrived()
        {
            if (_to == 0 && block._popup is { Closing: true })
            {
                block.Finish();
            }
        }

        private void Write()
        {
            if (block._popup is { } popup && block._tree.Nodes.IsAlive(popup.Frame))
            {
                block._tree.SetPresence(popup.Frame, _value, block._options.Motion!.Offset);
            }
        }
    }
}
