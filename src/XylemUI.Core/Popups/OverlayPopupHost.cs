using System.Numerics;

namespace XylemUI;

/// <summary>
/// Where popups are put (design §7.3): over the window, in its own swap chain, or (row P10) in a window of their own.
/// </summary>
internal interface IPopupHost
{
    /// <summary>
    /// Opens a popup: its root, a node of the tree with no parent, becomes a render root of its own.
    /// </summary>
    /// <param name="anchor">The node the popup is placed against, whose ancestors get its keys.</param>
    /// <param name="root">The popup's root.</param>
    /// <param name="frame">The node between the root and the content, which is placed against the anchor.</param>
    /// <param name="options">How the popup is placed and closed.</param>
    /// <param name="block">What closes the popup, when it closes itself.</param>
    /// <returns>The open popup.</returns>
    PopupHandle Open(NodeHandle anchor, NodeHandle root, NodeHandle frame, PopupOptions options, PopupBlock block);

    /// <summary>
    /// Closes a popup and its children, and gives the focus back (design §7.2).
    /// </summary>
    /// <param name="popup">The popup.</param>
    void Close(PopupHandle popup);
}

/// <summary>
/// An open popup (design §7.3): its root, the frame placed against its anchor, its display list, and the popup its anchor is in.
/// </summary>
internal sealed class PopupHandle
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PopupHandle"/> class.
    /// </summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="root">The root.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="options">The options.</param>
    /// <param name="block">The block that owns it.</param>
    /// <param name="parent">The popup the anchor is in, or <see langword="null"/>.</param>
    /// <param name="list">The display list it draws into.</param>
    public PopupHandle(
        NodeHandle anchor,
        NodeHandle root,
        NodeHandle frame,
        PopupOptions options,
        PopupBlock block,
        PopupHandle? parent,
        DisplayList list
    )
    {
        Anchor = anchor;
        Root = root;
        Frame = frame;
        Options = options;
        Block = block;
        Parent = parent;
        List = list;
    }

    /// <summary>
    /// Gets the node the popup is placed against.
    /// </summary>
    public NodeHandle Anchor { get; }

    /// <summary>
    /// Gets the popup's root: a node with no parent, laid out at the window's size.
    /// </summary>
    public NodeHandle Root { get; }

    /// <summary>
    /// Gets the node that holds the content, placed against the anchor after each layout.
    /// </summary>
    public NodeHandle Frame { get; }

    /// <summary>
    /// Gets or sets how the popup is placed and closed: what it opened with, or the standard options it turned to while open
    /// (<see cref="OverlayPopupHost.ShowStandard"/>).
    /// </summary>
    public PopupOptions Options { get; internal set; }

    /// <summary>
    /// Gets the block that opened the popup, which closes it.
    /// </summary>
    public PopupBlock Block { get; }

    /// <summary>
    /// Gets the popup the anchor is in, or <see langword="null"/> for one opened from the window's tree.
    /// </summary>
    public PopupHandle? Parent { get; }

    /// <summary>
    /// Gets the display list the popup draws into (design §7.3, "Display lists").
    /// </summary>
    public DisplayList List { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the list must be built again in the next frame that draws.
    /// </summary>
    public bool NeedsBuild { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the list was built with gray text, as the popup is drawn over a native view (design
    /// §5.0.6).
    /// </summary>
    public bool HasGrayText { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the popup is leaving: it takes neither the pointer nor the focus.
    /// </summary>
    public bool Closing { get; set; }

    /// <summary>
    /// Gets or sets the scroll positions of the anchor's scroll containers when the popup was placed first, and the sum of their zoom
    /// factors less 1 (Z); a scroll or a zoom of one closes a popup that is not modal, a <see cref="PopupShowMode.Transient"/> one
    /// only with light dismiss (design §7.3, "Closing").
    /// </summary>
    public Vector3 AnchorScroll { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="AnchorScroll"/> was read.
    /// </summary>
    public bool Placed { get; set; }
}

/// <summary>
/// Puts popups over the window (design §7.3, <c>OverlayPopupHost</c>): each one's root is a render root of the window's tree, laid
/// out at the window's size and drawn into a display list of its own over the window's list. It keeps the open popups, back to front.
/// </summary>
/// <param name="window">The window.</param>
internal sealed class OverlayPopupHost(UiWindow window) : IPopupHost
{
    private readonly UiTree _tree = window.Tree;
    private readonly List<PopupHandle> _open = [];
    private readonly Stack<DisplayList> _lists = new();
    private readonly List<PopupBlock> _waiting = [];

    // The window's client size the window gave last (ResizeAll): a popup that opens before the window's tree is laid out, at the start
    // of a frame, cannot read it from the root's box.
    private Size? _window;

    /// <summary>
    /// Gets the open popups, the first opened first: the order they are drawn in, back to front.
    /// </summary>
    public IReadOnlyList<PopupHandle> Opened => _open;

    /// <summary>
    /// Gets the number of open popups.
    /// </summary>
    public int Count => _open.Count;

    /// <summary>
    /// Gets or sets what the window's input does when a modal popup opens: it releases the captures of the nodes behind it.
    /// </summary>
    public Action<NodeHandle>? ModalOpened { get; set; }

    /// <inheritdoc/>
    public PopupHandle Open(NodeHandle anchor, NodeHandle root, NodeHandle frame, PopupOptions options, PopupBlock block)
    {
        PopupHandle? parent = PopupContaining(anchor);

        // A standard or attached popup that opens closes the ones its parent had open (Flutter's raw_menu_anchor.dart lines 746 to
        // 747), modal ones aside, and every tooltip, whatever its parent. A tooltip closes none (design §7.3, "Nesting"); a drag's
        // preview and a popup that takes no focus close none and are closed by none (design §7.3, "Siblings and parent").
        if (options.ClosesSiblings)
        {
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                if (i < _open.Count && _open[i] is { Closing: false } other && !other.Options.IsDragImage && !other.Options.IsTransientShow)
                {
                    if (other.Options.IsTooltip || (other.Parent == parent && !other.Options.IsModal))
                    {
                        other.Block.Dismiss();
                    }
                }
            }
        }

        var popup = new PopupHandle(anchor, root, frame, options, block, parent, _lists.Count > 0 ? _lists.Pop() : new DisplayList());

        // A drag's preview stays in front: a popup that opens during the drag goes behind it. A popup that takes no focus whose anchor
        // is outside the top modal popup goes right behind that popup, which keeps the pointer and the focus from it (design §7.3,
        // "Layers").
        int at = _open.Count;
        if (!options.IsDragImage && at > 0 && _open[at - 1].Options.IsDragImage)
        {
            at--;
        }

        if (options.IsTransientShow && TopModalBelow(at) is int modal && !InChain(parent, _open[modal]))
        {
            at = modal;
        }

        _open.Insert(at, popup);
        if (options.IsTransientShow)
        {
            TransientCount++;
        }

        // An attached popup's content takes no focus, and a press on it leaves the focus in its field (design §7.3, "The focus of the
        // second kind"), as a node that keeps the focus on a press (design §4.9).
        if (options.IsAttachedShow)
        {
            AttachedCount++;
            _tree.SetKeepsFocusOnPress(frame, keeps: true);
        }

        // Whether popup::Dismiss can run may be another answer now (HasFront), here and where a popup starts to leave.
        window.Actions.PopupsChanged();

        _tree.AttachRoot(window, root);
        Rect laid = window.Root.IsNone ? default : _tree.Nodes.GetRef(window.Root).Layout.Rect;
        Resize(popup, _window ?? new Size(laid.Width, laid.Height));
        if (options.IsStandard)
        {
            window.Focus.PushScope(root, options.IsModal);
        }

        // The anchor shows that its popup is open (design §7.3, "The anchor's Open"); the window's root does not.
        if (options.MarksAnchor && _tree.Nodes.IsAlive(anchor))
        {
            _tree.SetPseudoState(anchor, PseudoState.Open, on: true);
        }

        if (options.IsModal)
        {
            ModalOpened?.Invoke(root);

            // The keys do not reach what is behind either (design §7.2, IsModal): the node focused there loses the focus now, so that
            // a popup with nothing to focus, or one opened while the window is not active, does not leave the keys and the input
            // method to it. Its scope, pushed above, gives the focus back when the popup closes.
            window.Focus.Lose(window.Focus.Focused, subtree: false);
        }

        window.NoteWork();
        return popup;
    }

    /// <summary>
    /// Turns an open popup of <see cref="PopupShowMode.Transient"/> into a standard one (design §7.3, "The three kinds of popup"),
    /// as WinUI's CommandBarFlyout turns to <c>FlyoutShowMode.Standard</c> once its overflow opens (CommandBarFlyout.cpp lines 345
    /// to 352): from now on it closes and passes on the press outside it as the options say, and keeps a focus scope that gives the
    /// focus back where it was when it closes. The scope the focus opened in it, if any, becomes that scope, giving the focus back
    /// to the node it came from; otherwise a scope is pushed that gives it back to the node focused now. The focus does not move.
    /// The next opening takes its block's options again.
    /// </summary>
    /// <param name="popup">The popup.</param>
    /// <param name="options">The standard options: <see cref="PopupShowMode.Standard"/>, not modal, with the placement and the
    /// motion the popup opened with, made once by the caller so that turning allocates nothing.</param>
    /// <returns>Whether it turned: <see langword="false"/> for a popup that leaves or is not of Transient.</returns>
    public bool ShowStandard(PopupHandle popup, PopupOptions options)
    {
        if (options.ShowMode != PopupShowMode.Standard || options.IsModal || options.IsTooltip || options.IsDragImage)
        {
            throw new ArgumentException("A popup turns into a standard one that is not modal.", nameof(options));
        }

        if (popup.Closing || !popup.Options.IsTransientShow || !_open.Contains(popup))
        {
            return false;
        }

        popup.Options = options;
        TransientCount--;
        window.Focus.MakeScopeStandard(popup.Root);
        window.Actions.PopupsChanged();
        window.NoteWork();
        return true;
    }

    /// <summary>
    /// Gets a value indicating whether a popup waits for its anchor to join a root.
    /// </summary>
    public bool HasWaiting => _waiting.Count > 0;

    /// <summary>
    /// Keeps a popup asked for while its anchor is in no root, to open at the next frame (<see cref="OpenWaiting"/>).
    /// </summary>
    /// <param name="block">The popup's block.</param>
    public void Wait(PopupBlock block)
    {
        if (!_waiting.Contains(block))
        {
            _waiting.Add(block);
        }

        window.NoteWork();
    }

    /// <summary>
    /// Forgets a popup that waited: it closed, or its scope went away.
    /// </summary>
    /// <param name="block">The popup's block.</param>
    public void StopWaiting(PopupBlock block)
    {
        if (_waiting.Count > 0)
        {
            _ = _waiting.Remove(block);
        }
    }

    /// <summary>
    /// Opens the popups that waited, at the start of a frame, each once its anchor is in a root: a popup opened from a popup's content
    /// finds its parent popup, which opened before it, in this same call. One whose anchor is still in no root waits on.
    /// </summary>
    public void OpenWaiting()
    {
        for (int i = 0; i < _waiting.Count; )
        {
            PopupBlock block = _waiting[i];
            if (!block.AnchorInRoot)
            {
                i++;
                continue;
            }

            _waiting.RemoveAt(i);
            block.OpenWaiting();

            // A popup that opened may have put the anchors of others in a root: look again from the start.
            i = 0;
        }
    }

    /// <inheritdoc/>
    public void Close(PopupHandle popup)
    {
        // The children first, so that their anchors are alive while they give the focus back.
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (i < _open.Count && _open[i].Parent == popup)
            {
                _open[i].Block.Dismiss();
            }
        }

        int index = _open.IndexOf(popup);
        if (index < 0)
        {
            return;
        }

        _open.RemoveAt(index);
        if (popup.Options.IsTransientShow)
        {
            TransientCount--;
        }

        if (popup.Options.IsAttachedShow)
        {
            AttachedCount--;
        }

        // A list taken again is not built until the next frame; until then, the pointer tests skip it, not the closed popup's hits.
        popup.List.Build = 0;
        _lists.Push(popup.List);

        // The main list is drawn again without the popup's.
        window.RebuildWindow();
    }

    /// <summary>
    /// Starts a popup's exit (design §7.3, "Motion"): it takes neither the pointer nor the focus from now on, and its focus scope is
    /// popped, so that the focus goes back while it leaves.
    /// </summary>
    /// <param name="popup">The popup.</param>
    public void BeginClose(PopupHandle popup)
    {
        popup.Closing = true;
        window.Actions.PopupsChanged();
        _tree.SetInert(popup.Root, inert: true);
        window.Focus.PopScope(popup.Root);

        // A popup with no scope, a tooltip's, can hold the focus too (Issue #1167).
        window.Focus.Lose(popup.Root);
        if (popup.Options.MarksAnchor && _tree.Nodes.IsAlive(popup.Anchor) && !OpenAgainst(popup.Anchor))
        {
            _tree.SetPseudoState(popup.Anchor, PseudoState.Open, on: false);
        }
    }

    // Whether another popup that marks its anchor is open against a node and not leaving.
    private bool OpenAgainst(NodeHandle anchor)
    {
        foreach (PopupHandle popup in _open)
        {
            if (popup.Anchor == anchor && !popup.Closing && popup.Options.MarksAnchor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives each popup's root the window's new size: the window was resized (design §2.11.1).
    /// </summary>
    /// <param name="size">The window's client size, in logical pixels.</param>
    public void ResizeAll(Size size)
    {
        _window = size;
        foreach (PopupHandle popup in _open)
        {
            Resize(popup, size);
        }
    }

    /// <summary>
    /// Returns the open popup whose root is <paramref name="root"/>, or <see langword="null"/>.
    /// </summary>
    /// <param name="root">A node with no parent.</param>
    /// <returns>The popup.</returns>
    public PopupHandle? PopupOf(NodeHandle root)
    {
        foreach (PopupHandle popup in _open)
        {
            if (popup.Root == root)
            {
                return popup;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the open popup a node is in, or <see langword="null"/> for a node of the window's tree.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The popup.</returns>
    public PopupHandle? PopupContaining(NodeHandle node)
    {
        if (_open.Count == 0 || !_tree.Nodes.IsAlive(node))
        {
            return null;
        }

        NodeHandle at = node;
        while (!_tree.Nodes.GetRef(at).Parent.IsNone)
        {
            at = _tree.Nodes.GetRef(at).Parent;
        }

        return PopupOf(at);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the popups stay open when a press outside them, the window's deactivation, or the focus
    /// that leaves would close them: the developer tools' "Keep popups open" (design §12.6, "画面で選ぶ"). It is always
    /// <see langword="false"/> in a publish without the tools.
    /// </summary>
    internal bool KeepsOpen
    {
        get => field && DevToolsSupport.IsSupported;
        set;
    }

    /// <summary>
    /// Closes the popups a press outside them closes (design §7.3, "Closing"): with the press in <paramref name="pressed"/>, each
    /// popup that is not modal, dismisses on an outside press, and is neither that popup nor one of its ancestors or descendants, nor
    /// an <see cref="PopupShowMode.Attached"/> one whose anchor's subtree the press is in (Flutter's <c>TextFieldTapRegion</c>); on a
    /// modal popup's backdrop, that popup when it dismisses on it.
    /// </summary>
    /// <param name="pressed">The popup the press is in, or <see langword="null"/> for the window's tree.</param>
    /// <param name="hit">The node pressed; none for a press on no node. A popup the press closes whose anchor's subtree holds it is
    /// marked <see cref="PopupBlock.ClosedByAnchorPress"/>.</param>
    /// <param name="onBackdrop">Whether the press is on a modal popup's root itself, outside its content.</param>
    /// <returns>Whether the press stops here: it was on a modal backdrop, or a popup it closed consumes outside presses.</returns>
    public bool PressOutside(PopupHandle? pressed, NodeHandle hit, bool onBackdrop)
    {
        if (onBackdrop && pressed is not null)
        {
            // A popup not drawn yet is not closed (design §7.3, "Closing", the owner's decision on PR #1734): its root is hit
            // everywhere then, and a dialog the user has not seen would be gone without being shown.
            if (!KeepsOpen && pressed.List.Build != 0 && pressed.Options.DismissesOnOutsidePress && pressed.Block.KeepsOpen?.Invoke() != true)
            {
                pressed.Block.Dismiss();
            }

            return true;
        }

        bool consumed = false;
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (i >= _open.Count)
            {
                continue;
            }

            PopupHandle popup = _open[i];
            if (popup.Options.IsModal || popup.Closing || !popup.Options.DismissesOnOutsidePress || Related(popup, pressed))
            {
                continue;
            }

            // A press in the field, or in the row around it that the popup is placed against (its buttons), is inside: the press of
            // an editable combo box's open button closes the list itself (design §7.3, "Closing" of "The three kinds of popup"). A target
            // that is none or no longer lives needs no check: the walk stops before none, and a handle carries its generation, so a dead
            // target equals no live node.
            if (popup.Options.IsAttachedShow && !hit.IsNone && (InSubtree(hit, popup.Anchor) || InSubtree(hit, popup.Options.PlacementTarget)))
            {
                continue;
            }

            consumed |= popup.Options.ConsumeOutsidePress;
            if (KeepsOpen)
            {
                continue;
            }

            popup.Block.ClosedByAnchorPress = !hit.IsNone && InSubtree(hit, popup.Anchor);
            popup.Block.Dismiss();
            popup.Block.OutsidePressed?.Invoke(hit);
        }

        return consumed;
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="CloseFront"/> would close a popup or give the focus back from one.
    /// </summary>
    public bool HasFront
    {
        get
        {
            window.Actions.TrackPopups();
            return Front(track: true) is not null;
        }
    }

    /// <summary>
    /// Gets the number of open popups of <see cref="PopupShowMode.Transient"/>, the ones that are leaving included.
    /// </summary>
    public int TransientCount { get; private set; }

    /// <summary>
    /// Gets the number of open popups of <see cref="PopupShowMode.Attached"/>, the ones that are leaving included.
    /// </summary>
    public int AttachedCount { get; private set; }

    /// <summary>
    /// Closes each <see cref="PopupShowMode.Attached"/> popup whose anchor the focus left: the focus moved to a node outside the
    /// anchor's subtree, or went nowhere (design §7.3, "Closing" of "The three kinds of popup"; Flutter's <c>autocomplete.dart</c>
    /// lines 427 to 433, WinUI's <c>AutoSuggestBox_Partial.cpp</c> lines 915 to 923).
    /// </summary>
    /// <param name="focused">The node that has the focus now; none for no node.</param>
    public void FocusMoved(NodeHandle focused)
    {
        if (AttachedCount == 0 || KeepsOpen)
        {
            return;
        }

        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (
                i < _open.Count
                && _open[i] is { Closing: false, Options.IsAttachedShow: true } popup
                && (focused.IsNone || !_tree.Nodes.IsAlive(focused) || !InSubtree(focused, popup.Anchor))
            )
            {
                popup.Block.Dismiss();
            }
        }
    }

    /// <summary>
    /// Returns whether a node is in an <see cref="PopupShowMode.Attached"/> popup that is open, whose content takes no focus (design
    /// §7.3, "The focus of the second kind").
    /// </summary>
    /// <param name="root">The root of the node's tree: a node with no parent.</param>
    /// <returns>Whether the root is such a popup's.</returns>
    public bool IsAttachedRoot(NodeHandle root) => AttachedCount > 0 && PopupOf(root) is { Options.IsAttachedShow: true };

    // Whether a node is the anchor or one of its descendants, in the anchor's own root.
    private bool InSubtree(NodeHandle node, NodeHandle anchor)
    {
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (at == anchor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Closes the front popup that is not leaving, Esc's default action after no handler stopped the key (design §7.3), or gives the
    /// focus back from it: a <see cref="PopupShowMode.Transient"/> popup without light dismiss keeps open and gives the focus in it
    /// back, and one without the focus is passed over (design §7, "The actions of Core"); a dialog whose cancel button is disabled
    /// keeps open, and the key is taken (<see cref="PopupBlock.KeepsOpen"/>).
    /// </summary>
    /// <returns>Whether a popup was closed, gave the focus back, or was kept open.</returns>
    public bool CloseFront()
    {
        if (Front(track: false) is not { } front)
        {
            return false;
        }

        if (front.Options.IsTransientShow && !front.Options.IsLightDismissEnabled)
        {
            window.Focus.PopScope(front.Root);
            return true;
        }

        // A dialog whose cancel button is disabled, or a progress dialog while its work runs, stays open, as at a press on its
        // backdrop: its row takes Esc while the focus is in it, and this takes it while the focus is not, as after the focused cancel
        // button was disabled (design §13.1, "The dialog and flyout group").
        if (front.Block.KeepsOpen?.Invoke() == true)
        {
            return true;
        }

        front.Block.Dismiss();
        return true;
    }

    // The front popup that is not leaving and is no drag image, passing a popup of Transient without light dismiss and without the
    // focus, and an attached one, which closes with candidates::Close of its field's row (design §7.3, "Closing"): the one Esc acts
    // on. A reader of the answer reads the moves of the focus only when such a popup is open.
    private PopupHandle? Front(bool track)
    {
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            PopupHandle popup = _open[i];
            if (popup.Closing || popup.Options.IsDragImage || popup.Options.IsAttachedShow)
            {
                continue;
            }

            if (popup.Options.IsTransientShow && !popup.Options.IsLightDismissEnabled)
            {
                if (track)
                {
                    window.Actions.TrackFocus();
                }

                if (!window.Focus.HasScope(popup.Root))
                {
                    continue;
                }
            }

            return popup;
        }

        return null;
    }

    /// <summary>
    /// Closes every popup that is not modal, but a <see cref="PopupShowMode.Transient"/> one without light dismiss: the window stopped
    /// being active (Avalonia's <c>Popup.cs</c> lines 994 to 1033, design §7.3, "Closing").
    /// </summary>
    public void CloseNonModal()
    {
        if (KeepsOpen)
        {
            return;
        }

        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (i < _open.Count && _open[i].Options.ClosesOnDeactivation && !_open[i].Closing)
            {
                _open[i].Block.Dismiss();
            }
        }
    }

    /// <summary>
    /// Gets where a drag's preview goes: its frame's top left, in the window's logical pixels (design §7.3, "The drag's preview
    /// root").
    /// </summary>
    public Vector2 DragImageAt { get; private set; }

    /// <summary>
    /// Puts a drag's preview at a point: its frame's top left, in the window's logical pixels. The preview's list is built again in
    /// the next frame; with no popup open yet, the point waits for it.
    /// </summary>
    /// <param name="popup">The preview's popup, or <see langword="null"/> while it opens.</param>
    /// <param name="topLeft">The point.</param>
    public void MoveDragImage(PopupHandle? popup, Vector2 topLeft)
    {
        DragImageAt = topLeft;
        if (popup is null || popup.Closing || !_tree.Nodes.IsAlive(popup.Frame))
        {
            return;
        }

        ref LayoutState frame = ref _tree.Nodes.GetRef(popup.Frame).Layout;
        if (frame.Rect.X != topLeft.X || frame.Rect.Y != topLeft.Y)
        {
            frame.Rect = frame.Rect with { X = topLeft.X, Y = topLeft.Y };
            Invalidation.Invalidate(_tree, popup.Root, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Returns whether a modal popup that is not leaving is in front of a popup: a popup that takes no focus, opened against a node
    /// outside the top modal popup, is put behind it (design §7.3, "Layers"), and a toast's time stops there (design §13.1, "Toast").
    /// A computation that reads it after <see cref="ActionDispatch.TrackPopups"/> runs again when a popup opens or starts to leave.
    /// </summary>
    /// <param name="popup">The popup.</param>
    /// <returns>Whether a modal popup is in front of it; <see langword="false"/> for a popup that is not open.</returns>
    public bool IsBehindModal(PopupHandle popup)
    {
        int index = _open.IndexOf(popup);
        return index >= 0 && TopModalBelow(_open.Count) is int modal && modal > index;
    }

    /// <summary>
    /// Gets the root of the top modal popup that is not leaving, or none.
    /// </summary>
    public NodeHandle TopModalRoot => TopModalBelow(_open.Count) is int modal ? _open[modal].Root : default;

    /// <summary>
    /// Returns whether a modal popup that is not leaving is in front of a node: the node is in the window's own tree, or in a popup
    /// behind the modal one. No action of assistive technology reaches such a node (design §7.2, IsModal). The window's minimize,
    /// maximize, and close buttons count as not behind: the pointer reaches them through the modal popup's backdrop (design §6.0.2),
    /// and so does assistive technology.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether a modal popup is in front of it.</returns>
    public bool IsBehindModal(NodeHandle node)
    {
        if (TopModalBelow(_open.Count) is not int modal || !_tree.Nodes.IsAlive(node) || _tree.Nodes.GetRef(node).Input is { IsWindowButton: true })
        {
            return false;
        }

        NodeHandle top = _tree.TopOf(node);
        for (int i = modal; i < _open.Count; i++)
        {
            if (_open[i].Root == top)
            {
                return false;
            }
        }

        return true;
    }

    // The index of the top modal popup that is not leaving below an index, or null.
    private int? TopModalBelow(int end)
    {
        for (int i = end - 1; i >= 0; i--)
        {
            if (_open[i].Options.IsModal && !_open[i].Closing)
            {
                return i;
            }
        }

        return null;
    }

    // Whether a popup is ancestor or one of its ancestors: the anchor of a popup opened from ancestor is inside ancestor.
    private static bool InChain(PopupHandle? popup, PopupHandle ancestor)
    {
        for (PopupHandle? at = popup; at is not null; at = at.Parent)
        {
            if (at == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // A popup in the same chain as the pressed one: the pressed one, an ancestor, or a descendant (Flutter's TapRegion group).
    private static bool Related(PopupHandle popup, PopupHandle? pressed)
    {
        if (pressed is null)
        {
            return false;
        }

        for (PopupHandle? at = pressed; at is not null; at = at.Parent)
        {
            if (at == popup)
            {
                return true;
            }
        }

        for (PopupHandle? at = popup; at is not null; at = at.Parent)
        {
            if (at == pressed)
            {
                return true;
            }
        }

        return false;
    }

    // The root takes the window's size, and the frame no more than it on the axes the popup resizes on (design §7.3, "Placement").
    private void Resize(PopupHandle popup, Size size)
    {
        PopupAdjustment adjust = popup.Options.Placement.Adjustment;
        ref readonly LayoutStyle written = ref _tree.WrittenStyleOf(popup.Frame);
        LayoutStyle style = written with
        {
            MaxWidth = (adjust & PopupAdjustment.ResizeX) != 0 ? Length.Px(size.Width) : default,
            MaxHeight = (adjust & PopupAdjustment.ResizeY) != 0 ? Length.Px(size.Height) : default,
        };
        if (style != written)
        {
            _tree.SetStyle(popup.Frame, style);
        }

        Invalidation.NotifyPopupResized(_tree, popup.Root, size);
    }
}
