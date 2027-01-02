using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The focus of one window's tree (design §7, "Keys and the focus", and §7.2): the focused node, whether the window is active, and
/// whether the last input was the keyboard. It keeps the focus pseudo-states, routes the focus events, and moves the focus in the
/// order of Tab (§7.1). Each open popup pushes a scope over the window's (§7.2, "The form P02d puts in"): Tab goes round the top
/// scope, a modal scope keeps the focus in, and a scope popped gives the focus back to the node focused when it was pushed.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as the tree does, which makes it (<see cref="UiWindow.Focus"/>). Each change runs as one batch. The
/// routes are an array it reuses: the steady state allocates nothing.
/// </remarks>
internal sealed partial class FocusManager
{
    // A handler that keeps moving the focus from the focus events is not followed past a few moves (as the window's rehit).
    private const int PendingMoves = 4;

    private readonly UiWindow _window;

    // The scopes of the open popups, the first pushed first, over the window's scope.
    private readonly List<FocusScope> _scopes = [];

    // The nodes of the routes being delivered, innermost first; a route delivered from a handler goes after the one around it.
    private NodeHandle[] _route = new NodeHandle[16];
    private int _routeCount;
    private bool _stopped;

    // Whether focus events are being sent, and the move a handler asked for meanwhile, which waits for them to end.
    private bool _sending;
    private bool _hasPending;
    private int _holds;
    private NodeHandle _pending;

    // The node Tab or Focus moved the focus to, which the next frame scrolls into view; or any node, when _revealAny is set.
    private NodeHandle _reveal;

    // The link of a leaf whose links take the focus (design §4.8, "文書の表示だけの例外") that has it, and the link that a move to such
    // a leaf enters at: its first, its last for Shift+Tab, or the one pressed.
    private int _link;
    private NodeHandle _enterNode;
    private int _enterLink;
    private bool _revealAny;

    // Whether a node larger than a viewport shows its center there, not its start.
    private bool _revealCenter;

    // The link of the leaf _revealAny brings into view, whose box is shown and not the leaf's; -1 for none.
    private int _revealLink = -1;

    // The node the window's scope had focused last, for a popup's scope that gives the focus back to it.
    private NodeHandle _rootFocused;

    // The scopes of popups of Transient among _scopes: pushed while the focus is in their popup (design §7.3, "Entering from the
    // keyboard").
    private int _transientScopes;

    // The anchors a walk in the order of Tab is in the popups of Transient of, innermost last, reused: the walk allocates nothing
    // while it is no deeper than the array.
    private TabFrame[] _tabFrames = new TabFrame[4];

    // Whether the end of a key capture is being told: no capture begins then, so that a part cannot take back the keys a user has
    // just got free of.
    private bool _endingKeyCapture;

    /// <summary>
    /// Initializes a new instance of the <see cref="FocusManager"/> class.
    /// </summary>
    /// <param name="window">The window whose focus it is.</param>
    public FocusManager(UiWindow window)
    {
        _window = window;
        Tree = window.Tree;
    }

    /// <summary>
    /// Gets the tree.
    /// </summary>
    public UiTree Tree { get; }

    /// <summary>
    /// Gets the focused node, kept while the window is not active; none when no node has the focus.
    /// </summary>
    public NodeHandle Focused { get; private set; }

    /// <summary>
    /// Gets the index of the link that has the focus in the focused leaf, when the leaf's links take the focus (design §4.8,
    /// "文書の表示だけの例外"); -1 otherwise.
    /// </summary>
    internal int FocusedLink =>
        Tree.Nodes.IsAlive(Focused) && Tree.Nodes.GetRef(Focused).Text?.Ranges is { IsLinkStop: true } ranges
            ? Math.Min(_link, ranges.Links.Length - 1)
            : -1;

    /// <summary>
    /// Gets the capture of the keys by the focused node (design §7, "Taking the keys as they come"); <see langword="null"/> until a
    /// node of the window first captures them.
    /// </summary>
    public KeyCapture? KeyCapture { get; private set; }

    /// <summary>
    /// Gets or sets what runs when a key capture begins or ends, before the part is told: the window's input forgets what it kept of
    /// the keys before.
    /// </summary>
    internal Action? KeyCaptureChanged { get; set; }

    // The node that had the focus when the window last stopped being active; none when no node had it, or before the first time.
    private NodeHandle _leftWithWindow;

    // The client of the text input attached to the tree's platform: the focused node's (design §4.7).
    private ITextInputClient? _attached;

    // The native view that was given the keyboard while the window is active, and where the move being made enters one (design §5.0.6).
    private INativeView? _keyboardView;
    private NativeViewEntryPoint _entry;

    /// <summary>
    /// Gets the kind of the pointer of the last press; <see langword="null"/> after a key, or before any press. A press of a
    /// finger or a pen that gives a text field the focus shows the touch keyboard (design §4.7).
    /// </summary>
    public PointerType? LastPress { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window is active. Only <see cref="SetActive"/> changes it: Core reads no state of the OS
    /// (design §12.4). A window is not active until the platform says so.
    /// </summary>
    public bool IsWindowActive { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the last input was the keyboard: a key's down sets it, and the pointer's down and move clear
    /// it. The focused node is focus-visible while it is set.
    /// </summary>
    public bool LastInputWasKeyboard { get; private set; }

    /// <summary>
    /// Gets the node the focus was on before the last move, which may have gone since: a part that the focus enters reads where it came
    /// from (a command bar dispatches its actions there, design §13.1, "The menu and toolbar group", "CommandBar").
    /// </summary>
    internal NodeHandle PreviousFocused { get; private set; }

    /// <summary>
    /// Gets the node the keys and the actions are routed from: the focused node while the window is active; otherwise the node the
    /// window's root function returned (<see cref="UiWindow.KeyRoot"/>), or the root when there is none.
    /// </summary>
    public NodeHandle KeyTarget => IsWindowActive && Tree.Nodes.IsAlive(Focused) ? Focused : NoFocusTarget;

    /// <summary>
    /// Gets the node a route starts from with no focus: the node the window's root function returned
    /// (<see cref="UiWindow.KeyRoot"/>), or the root when there is none. A route asked to start from a node that is gone starts
    /// here too, not from the focused node: an action meant for a node that was removed does not reach another one's handler.
    /// </summary>
    public NodeHandle NoFocusTarget => Tree.Nodes.IsAlive(_window.KeyRoot) ? _window.KeyRoot : _window.Root;

    /// <summary>
    /// Returns whether a node can take the focus: it is focusable, in the window's tree, neither it nor an ancestor is hidden, and it
    /// is not disabled, or disabled by its own mark alone with <see cref="NodeInput.FocusableWhenDisabled"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it can take the focus.</returns>
    public bool CanFocus(NodeHandle node)
    {
        if (!Tree.Nodes.IsAlive(node))
        {
            return false;
        }

        ref UiNode n = ref Tree.Nodes.GetRef(node);
        if (
            !n.IsAttached
            || (n.Input is not { Focusable: true } && !IsLinkStop(ref n))
            || ((n.Pseudo & PseudoState.Disabled) != 0 && !FocusableWhileDisabled(ref n))
        )
        {
            return false;
        }

        NodeHandle top = node;
        for (NodeHandle at = node; !at.IsNone; at = Tree.Nodes.GetRef(at).Parent)
        {
            // A node hidden by its own visibility that the focus shows takes it all the same (design §2.13, "状態の間だけ見せる").
            ref UiNode a = ref Tree.Nodes.GetRef(at);
            if ((a.HidesSubtree && (at != node || !Tree.TabsWhileHidden(node))) || a.IsInert)
            {
                return false;
            }

            top = at;
        }

        // A child taken out of its parent keeps its depth: it, and what is in it, is in no window until it is put back. Nor is a
        // movable content whose new place is in no window yet.
        if (Tree.Nodes.GetRef(top) is { Depth: > 0 } or { IsAttached: false })
        {
            return false;
        }

        // The content of an attached popup takes no focus: the focus stays in its field (design §7.3, "The focus of the second kind").
        if (_window.Popups.IsAttachedRoot(top))
        {
            return false;
        }

        // Inside the top modal scope, or in a popup opened from it (design §7.2, IsModal).
        return _scopes.Count == 0 || TopModal() is not { } modal || IsInside(node, modal);
    }

    /// <summary>
    /// Pushes the scope of a popup that opens (design §7.2): it remembers the focused node to give the focus back to.
    /// </summary>
    /// <param name="owner">The popup's root.</param>
    /// <param name="modal">Whether the focus cannot leave the scope.</param>
    public void PushScope(NodeHandle owner, bool modal) =>
        _scopes.Add(
            new FocusScope
            {
                Owner = owner,
                RestoreTo = Focused,
                IsModal = modal,
            }
        );

    /// <summary>
    /// Makes the scope of a popup that turns standard while open (<see cref="OverlayPopupHost.ShowStandard"/>) a standard one: the
    /// scope the focus opened in it, when there is one, stays with the node it gives the focus back to; otherwise a scope is pushed
    /// that gives the focus back to the node focused now.
    /// </summary>
    /// <param name="owner">The popup's root.</param>
    public void MakeScopeStandard(NodeHandle owner)
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].Owner == owner)
            {
                if (_scopes[i].IsTransientShow)
                {
                    FocusScope scope = _scopes[i];
                    scope.IsTransientShow = false;
                    _scopes[i] = scope;
                    _transientScopes--;
                }

                return;
            }
        }

        PushScope(owner, modal: false);
    }

    /// <summary>
    /// Pops the scope of a popup that closes, and, when the focus is in it, gives the focus back (design §7.2): to the node focused
    /// when it was pushed, if it can take the focus; otherwise to the node the scope below had focused last; otherwise nowhere.
    /// </summary>
    /// <param name="owner">The popup's root.</param>
    public void PopScope(NodeHandle owner)
    {
        int index = _scopes.Count - 1;
        while (index >= 0 && _scopes[index].Owner != owner)
        {
            index--;
        }

        if (index < 0)
        {
            return;
        }

        FocusScope popped = _scopes[index];
        _scopes.RemoveAt(index);
        if (popped.IsTransientShow)
        {
            _transientScopes--;
        }

        if (Tree.Nodes.IsAlive(Focused) && !IsInside(Focused, owner))
        {
            return;
        }

        NodeHandle below = index > 0 ? _scopes[index - 1].FocusedChild : _rootFocused;
        NodeHandle target =
            CanFocus(popped.RestoreTo) ? popped.RestoreTo
            : CanFocus(below) ? below
            : default;
        if (!target.IsNone)
        {
            Request(target);
        }
        else
        {
            Lose(owner);
        }
    }

    /// <summary>
    /// Returns whether a scope is pushed for a popup: a standard popup's while it is open, and a <see cref="PopupShowMode.Transient"/>
    /// one's while the focus is in it (design §7.3, "Entering from the keyboard").
    /// </summary>
    /// <param name="owner">The popup's root.</param>
    /// <returns>Whether its scope is pushed.</returns>
    public bool HasScope(NodeHandle owner)
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].Owner == owner)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Moves the focus between the popups of <see cref="PopupShowMode.Transient"/> and the node it came from:
    /// <see cref="PopupActions.ToggleFocus"/> (design §7.3, "Entering from the keyboard"). With the focus in such a popup, its scope is
    /// popped and the focus goes back to the node focused when it entered (<see cref="PopScope"/>). Otherwise the focus goes to the
    /// first node in the order of Tab of the front such popup that has one; while a modal popup is open, only a popup whose anchor is
    /// in it counts.
    /// </summary>
    /// <returns>Whether the focus moved.</returns>
    public bool ToggleTransientFocus()
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].IsTransientShow)
            {
                PopScope(_scopes[i].Owner);
                return true;
            }
        }

        NodeHandle entry = TransientEntry();
        if (entry.IsNone)
        {
            return false;
        }

        Request(entry);
        AskToReveal(entry);
        return true;
    }

    /// <summary>
    /// Returns whether <see cref="ToggleTransientFocus"/> would move the focus.
    /// </summary>
    /// <returns>Whether it would.</returns>
    public bool CanToggleTransientFocus()
    {
        _window.Actions.TrackPopups();
        _window.Actions.TrackFocus();
        _window.Actions.TrackOrder();
        return _transientScopes > 0 || !TransientEntry().IsNone;
    }

    // The node F6 moves the focus to from outside the popups of Transient: the first in the order of Tab of the front such popup that
    // has one that can take the focus; none otherwise. While a modal popup is open, only a popup anchored in it has one, as the
    // modal scope limits CanFocus to its own nodes and the popups opened from them.
    private NodeHandle TransientEntry()
    {
        if (_window.Popups.TransientCount == 0)
        {
            return default;
        }

        IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
        for (int i = open.Count - 1; i >= 0; i--)
        {
            PopupHandle popup = open[i];
            if (!popup.Options.IsTransientShow || popup.Closing)
            {
                continue;
            }

            NodeHandle first = Next(popup.Root, backward: false, current: default);
            if (!first.IsNone && CanFocus(first))
            {
                return first;
            }
        }

        return default;
    }

    // Keeps the scopes of the popups of Transient with the focus (design §7.3, "Entering from the keyboard"): the scope of each such
    // popup the focus left is popped, with no move of the focus, and the focus that enters such a popup pushes its scope, which gives
    // the focus back to the node it came from.
    private void SyncTransientScopes(NodeHandle node, NodeHandle previous)
    {
        if (_transientScopes > 0)
        {
            for (int i = _scopes.Count - 1; i >= 0; i--)
            {
                if (_scopes[i].IsTransientShow && !IsInside(node, _scopes[i].Owner))
                {
                    _scopes.RemoveAt(i);
                    _transientScopes--;
                }
            }
        }

        if (
            _window.Popups.TransientCount > 0
            && _window.Popups.PopupContaining(node) is { Closing: false, Options.IsTransientShow: true } popup
            && !HasScope(popup.Root)
        )
        {
            _scopes.Add(
                new FocusScope
                {
                    Owner = popup.Root,
                    RestoreTo = previous,
                    IsTransientShow = true,
                }
            );
            _transientScopes++;
        }
    }

    // The top modal scope's owner, or none.
    private NodeHandle? TopModal()
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].IsModal)
            {
                return _scopes[i].Owner;
            }
        }

        return null;
    }

    // Whether a node is in the subtree of owner, following a popup's root to its anchor.
    private bool IsInside(NodeHandle node, NodeHandle owner)
    {
        for (NodeHandle at = node; !at.IsNone; at = Tree.KeyParent(at))
        {
            if (at == owner)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives a node the focus (<see cref="ElementExtensions.Focus"/>); while the window is not active, the node is kept and takes the
    /// focus when it is active again. A move asked for while the focus events are sent waits for them to end.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether the node, or the node it passes the focus to, can take the focus; nothing changes when neither can.</returns>
    public bool Focus(NodeHandle node)
    {
        // A part's frame passes the focus to its field (design §7.1, "`Element.Focus()` と `IsFocused()`"), through a frame inside a
        // frame too; the node a target names is checked as any other, so a disabled field or one outside the modal scope takes none.
        for (int hops = 0; !CanFocus(node); hops++)
        {
            if (hops == UiTree.MaxFocusTargets || !Tree.TryGetFocusTarget(node, out node))
            {
                return false;
            }
        }

        Request(node);
        AskToReveal(node);
        return true;
    }

    /// <summary>
    /// Gives the focus to the first node of a subtree in the order of Tab, the subtree's root included, as <see cref="Focus"/> does:
    /// a virtualized list's <see cref="VirtualListState.FocusIndex"/>. A node that is no stop of Tab (design §7.1, ".TabStop(false)")
    /// is not in that order, so a subtree whose nodes are all such takes no focus here: a caller that must focus the subtree then
    /// calls <see cref="FocusAnyIn"/>, as <see cref="VirtualListState.FocusIndex"/> and the overflow of a row do.
    /// </summary>
    /// <param name="root">The subtree's root.</param>
    /// <returns>Whether a node took the focus; with none that can, nothing changes.</returns>
    internal bool FocusFirstIn(NodeHandle root)
    {
        NodeHandle first = FirstIn(root);
        return !first.IsNone && Focus(first);
    }

    /// <summary>
    /// Gives the focus to the first node of a subtree in the order of the tree that can take it, the subtree's root included, Tab
    /// stop or not (design §7.1, ".TabStop(false)"): a part of a group that keeps one Tab stop, when the part that had the stop is gone,
    /// and a row of a virtualized list whose parts are all no stops of Tab.
    /// </summary>
    /// <param name="root">The subtree's root.</param>
    /// <returns>Whether a node took the focus; with none that can, nothing changes.</returns>
    internal bool FocusAnyIn(NodeHandle root)
    {
        if (!Tree.Nodes.IsAlive(root))
        {
            return false;
        }

        NodeHandle node = root;
        while (true)
        {
            if (Focus(node))
            {
                return true;
            }

            ref UiNode n = ref Tree.Nodes.GetRef(node);
            if (!n.FirstChild.IsNone && !n.HidesSubtree)
            {
                node = n.FirstChild;
                continue;
            }

            while (node != root && Tree.Nodes.GetRef(node).NextSibling.IsNone)
            {
                node = Tree.Nodes.GetRef(node).Parent;
            }

            if (node == root)
            {
                return false;
            }

            node = Tree.Nodes.GetRef(node).NextSibling;
        }
    }

    /// <summary>
    /// Returns the first node of a subtree in the order of Tab, the subtree's root included, that <see cref="FocusFirstIn"/> would
    /// give the focus to: the node a group box's access key focuses (design §13.1, "GroupBox").
    /// </summary>
    /// <param name="root">The subtree's root.</param>
    /// <returns>The node; none when no node of the subtree can take the focus.</returns>
    internal NodeHandle FirstIn(NodeHandle root) => Next(root, backward: false, current: default);

    /// <summary>
    /// Asks the next frame to scroll a node into view, whether it has the focus or not, as <see cref="RevealPending"/> scrolls the
    /// focused node: assistive technology's ScrollIntoView (design §4.4.1, "States and actions"). A list whose position is a value
    /// (<see cref="IVirtualHost.PositionIsValue"/>) does not scroll for a row.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="center">Whether a node larger than a viewport shows its center there by the least move, and not its start: the
    /// developer tools press the center (design §12.6).</param>
    /// <param name="link">The index of a link of the leaf whose box is brought into view, as for the node of a link that assistive
    /// technology asks for (design §13.1, "文書の表示"); -1 for the node's own box.</param>
    internal void BringIntoView(NodeHandle node, bool center = false, int link = -1)
    {
        _reveal = node;
        _revealAny = true;
        _revealCenter = center;
        _revealLink = link;
        _window.NoteWork();
    }

    /// <summary>
    /// Scrolls the focused node into view when a move from Tab or <see cref="Focus"/> asked for it (design §7, "Bring into view"):
    /// from the node up, each scroll container moves its position on the axes that scroll (<see cref="Overflow.Hidden"/> or
    /// <see cref="Overflow.Scroll"/>) by the least that brings the node's border box into its viewport, or puts the node's start at
    /// the viewport's start when the node is larger; the containers outside go on from the position the inner one moved to. A
    /// container it moves stops its fling, as Flutter's <c>jumpTo</c> goes idle. The frame calls it after the layout pass has
    /// written the ranges (design §3.4.1).
    /// </summary>
    /// <param name="input">The window's input, whose flings a move stops; <see langword="null"/> for a window without input.</param>
    public void RevealPending(WindowInput? input)
    {
        NodeHandle node = _reveal;
        bool any = _revealAny;
        bool center = _revealCenter;
        int asked = _revealLink;
        _reveal = default;
        _revealAny = false;
        _revealCenter = false;
        _revealLink = -1;
        if (node.IsNone || (!any && node != Focused) || !Tree.Nodes.IsAlive(node))
        {
            return;
        }

        // A node in a row a virtualized list keeps outside its range has no position: the list scrolls to the row, and the node is
        // brought into view in the frame that lays the row out (design §3.4, "The rows that leave the range").
        if (FindListRow(node, out NodeHandle box, out NodeHandle row) && Tree.VirtualHostOf(box)!.RevealRow(row))
        {
            AskToReveal(node);
            _revealAny = any;
            _revealCenter = center;
            _revealLink = asked;
            return;
        }

        Rect rect = Tree.DrawnRectOf(node);

        // A leaf whose links take the focus shows its focused link, which a long paragraph may hold far from its start (design §13.1).
        int link =
            asked >= 0 ? asked
            : node == Focused ? FocusedLink
            : -1;
        if (link >= 0 && AccessibilityTree.LinkBoxOf(Tree, node, link) is { Width: > 0 } linkBox)
        {
            rect = new Rect(rect.X + linkBox.X, rect.Y + linkBox.Y, linkBox.Width, linkBox.Height);
        }

        var start = new Vector2(rect.X, rect.Y);
        var size = new Vector2(rect.Width, rect.Height);
        NodeHandle below = node;
        bool frozen = false;
        for (NodeHandle parent = Tree.Nodes.GetRef(node).Parent; !parent.IsNone; below = parent, parent = Tree.Nodes.GetRef(parent).Parent)
        {
            // start is in the parent's border box, before the parent's own scroll position.
            ref readonly LayoutState layout = ref Tree.Nodes.GetRef(parent).Layout;
            Overflow x = layout.Style.OverflowX;
            Overflow y = layout.Style.OverflowY;
            Vector2 origin = new(layout.Rect.X, layout.Rect.Y);

            // A row of a rolling column: scrolling the column would choose another value, so the column stays and is itself brought
            // into view by the containers around it. A screen reader that walks the rows past the ends asked for each of them, and the
            // year went from 2000 to 1990 (Issue #1934). The developer tools press the row next, which chooses it (center).
            if (!center && Tree.VirtualHostOf(parent) is { PositionIsValue: true })
            {
                start = origin;
                size = new Vector2(layout.Rect.Width, layout.Rect.Height);
                continue;
            }

            // The node is in a frozen cell, which the list does not move across (design §3.4, "先頭の列の固定").
            frozen |= layout.Style.Algorithm is LayoutAlgorithm.Cells { Host: { } cells } && cells.IsFrozen(below);

            // A pinned child does not move with its container's content: the container is not scrolled for it (design §13.1).
            if ((x >= Overflow.Hidden || y >= Overflow.Hidden) && !Tree.Nodes.GetRef(below).Layout.Style.Pinned)
            {
                var edge = new Vector2(layout.Border.Left + layout.Style.ScrollbarGutterLeft, layout.Border.Top);
                Size viewport = Tree.ViewportOf(parent);
                Vector2 offset = Tree.ScrollOffsetOf(parent);

                // A box that zooms shows the node scaled about the start of its padding box (UiTree.ScrolledPoint): the node's place
                // in the zoomed content is where the box shows it at the position 0.
                if (Tree.ScrollStateOf(parent) is { ZoomValue: not 1 } zoomed)
                {
                    start = Tree.ScrolledPoint(parent, start) + offset;
                    size *= zoomed.ZoomValue;
                }

                bool across = x >= Overflow.Hidden;
                bool down = y >= Overflow.Hidden;
                if (Tree.VirtualHostOf(parent) is { } list)
                {
                    // A row wider than the viewport, a table's, shows a part of itself wherever the list is across: the focus that
                    // goes from row to row leaves that position (design §7, "Bring into view").
                    if (below == node && !center)
                    {
                        across &= list.Horizontal || size.X <= viewport.Width;
                        down &= !list.Horizontal || size.Y <= viewport.Height;
                    }

                    // The frozen cells stay and cover the start of the viewport, past which any other node comes into view.
                    if (frozen)
                    {
                        across = false;
                        start.X += offset.X;
                        frozen = false;
                    }
                    else if (list.Columns is { FrozenWidthValue: > 0 and var width })
                    {
                        width += Tree.ScrollStateFor(parent).RowsStartX;
                        edge.X += width;
                        viewport = viewport with { Width = viewport.Width - width };
                    }
                }

                var next = new Vector2(
                    across ? Reveal(start.X, size.X, offset.X, edge.X, viewport.Width, center) : offset.X,
                    down ? Reveal(start.Y, size.Y, offset.Y, edge.Y, viewport.Height, center) : offset.Y
                );
                next = Vector2.Clamp(next, Vector2.Zero, Tree.ScrollRangeOf(parent));
                if (next != offset)
                {
                    // The reveal wins over a fling of the container, which would put the position back at its next frame: the fling
                    // stops, as Flutter's ensureVisible goes idle through jumpTo (scroll_position.dart lines 868-874,
                    // scroll_position_with_single_context.dart lines 197-206).
                    input?.StopFling(parent);
                    _ = Tree.ScrollStateFor(parent).SetOffset(next, ScrollSource.BringIntoView);
                }

                start -= next;
            }

            start += origin;
        }
    }

    // The scroll position that shows [start, start + length) of the content in the viewport [view, view + viewLength): unchanged
    // when it shows already, the least move otherwise, and the start at the viewport's start for a node larger than the viewport, or
    // with center the least move that shows the 2 pixels around its center.
    private static float Reveal(float start, float length, float offset, float view, float viewLength, bool center)
    {
        if (center && length > viewLength)
        {
            start += (length / 2) - 1;
            length = 2;
        }

        float shown = start - offset;
        if (length > viewLength || shown < view)
        {
            return start - view;
        }

        return shown + length > view + viewLength ? start + length - view - viewLength : offset;
    }

    /// <summary>
    /// Drops a pending reveal of a node inside a scroll container that an explicit scroll moved: the scroll that comes later wins, as it
    /// does where the focus scrolls at once (design §7, "Bring into view"; Avalonia's <c>ScrollContentPresenter.cs</c> lines 845–849).
    /// The owner decided it for the wheel and the other scrolls by a delta (a key, a drag, the auto-scroll at an edge) and for
    /// <see cref="ScrollState.ScrollTo"/> (Issue #1218), and for <see cref="VirtualListState.ScrollToIndex"/> (PR #1222). A fling's
    /// frames do not drop it: the reveal stops the fling instead (<see cref="RevealPending"/>, PR #1222). The callers call it only
    /// when the container's position changed; it drops the whole reveal, the outer containers' part too, of a node below the
    /// container, and leaves the reveal of the container itself, which moves only the containers around it (the owner's decision on
    /// PR #1222).
    /// </summary>
    /// <param name="container">The scroll container.</param>
    internal void YieldReveal(NodeHandle container)
    {
        if (_reveal.IsNone || !Tree.Nodes.IsAlive(_reveal))
        {
            return;
        }

        for (NodeHandle n = Tree.Nodes.GetRef(_reveal).Parent; !n.IsNone; n = Tree.Nodes.GetRef(n).Parent)
        {
            if (n == container)
            {
                _reveal = default;
                _revealAny = false;
                _revealCenter = false;
                _revealLink = -1;
                return;
            }
        }
    }

    /// <summary>
    /// Forgets the scroll into view that the last move of the focus asked for, for a move that keeps the place: a virtualized list's
    /// focus that goes to the row at its index after a change that keeps the place (<see cref="VirtualListState.KeepPlace"/>). A node
    /// asked for by <see cref="BringIntoView"/> stays asked for.
    /// </summary>
    internal void ForgetReveal()
    {
        if (!_revealAny)
        {
            _reveal = default;
        }
    }

    // Asks the next frame to scroll the node into view, once the move is done (Tab and Focus; not a press, design §7).
    private void AskToReveal(NodeHandle node)
    {
        _reveal = node;
        _revealCenter = false;
        _revealLink = -1;
        _window.NoteWork();
    }

    /// <summary>
    /// Gives the focus to the first node that can take it from a pressed node up to the root, before the press is routed (design
    /// §7, "Focus on a press"). A press where no node can take it leaves the focus, and so does one that reaches a node that keeps the
    /// focus on a press before a node that can take it, that node itself included: a focusable button with the mark does not take the
    /// focus (design §4.9, "A press that keeps the focus").
    /// </summary>
    /// <param name="pressed">The node the press is routed from.</param>
    /// <param name="linkLeaf">The text leaf whose link the press is on; none when it is on no link.</param>
    /// <param name="link">The index of that link, or -1.</param>
    /// <remarks>
    /// A leaf whose links take the focus (design §4.8, "文書の表示だけの例外") takes it from a press on one of its links, at that link,
    /// as a browser focuses a link that is clicked; a press on its other text passes it, as for a node that takes no focus.
    /// </remarks>
    public void FocusFromPress(NodeHandle pressed, NodeHandle linkLeaf = default, int link = -1)
    {
        for (NodeHandle node = pressed; !node.IsNone; node = Tree.Nodes.GetRef(node).Parent)
        {
            // A disabled node on the way, from a press that started under one (WindowInput.PressStart), takes the focus only with
            // its mark; its other marks are not read (design §13.1, "Focusable while disabled").
            if ((Tree.Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0)
            {
                if (CanFocus(node))
                {
                    Request(node);
                    return;
                }

                continue;
            }

            if (IsLinkStop(ref Tree.Nodes.GetRef(node)))
            {
                if (node == linkLeaf && link >= 0)
                {
                    _ = FocusLink(node, link, reveal: false);
                    return;
                }

                if (Tree.Nodes.GetRef(node).Input is not { Focusable: true })
                {
                    continue;
                }
            }

            if (Tree.Nodes.GetRef(node).Input is { KeepsFocusOnPress: true })
            {
                return;
            }

            if (CanFocus(node))
            {
                Request(node);
                RevealStuck(node);
                return;
            }
        }
    }

    // A press on a row that stays at a virtualized list's start scrolls the row to its own place (design §13.1, "The list and data
    // group"); a press on any other node brings nothing into view.
    private void RevealStuck(NodeHandle node)
    {
        if (node == Focused && FindListRow(node, out NodeHandle box, out NodeHandle row) && Tree.VirtualHostOf(box)!.StuckShift(row) != 0)
        {
            AskToReveal(node);
        }
    }

    /// <summary>
    /// Moves the focus in the order of Tab (design §7.1): to the first node after the focused one, or before it, in the order of
    /// (<see cref="NodeInput.TabIndex"/>, the tree's order), past the end to the other end. With no focus, from the first or the
    /// last node. A node that is no stop of Tab (<see cref="NodeInput.TabStop"/>) is passed: the move goes on from it when it has
    /// the focus, but does not stop at it. A disabled node is passed with its subtree, but for a node disabled by its own mark that
    /// takes the focus while disabled (<see cref="NodeInput.FocusableWhenDisabled"/>), which is a stop; its subtree is passed (design
    /// §13.1). One walk of the tree that skips hidden subtrees; it allocates nothing.
    /// </summary>
    /// <param name="backward">Whether to move to the node before (Shift+Tab).</param>
    /// <returns>Whether a node can take the focus; with none, nothing changes.</returns>
    public bool MoveInTabOrder(bool backward) => Move(backward, Tree.Nodes.IsAlive(Focused) && CanFocus(Focused) ? Focused : default);

    /// <summary>
    /// Returns whether <see cref="MoveInTabOrder"/> would find a node to move to, with the rows a virtualized list has made.
    /// </summary>
    /// <param name="backward">Whether the move is Shift+Tab's.</param>
    /// <returns>Whether there is a node to move to.</returns>
    public bool CanMoveInTabOrder(bool backward)
    {
        // The move is in the top scope, which is another when a popup opens or starts to leave, or when the focus enters or leaves
        // a popup of Transient. Where the focus is does not change the answer otherwise: a move from the only node that takes the
        // focus comes back to it.
        _window.Actions.TrackPopups();
        _window.Actions.TrackOrder();
        if (_window.Popups.TransientCount > 0)
        {
            _window.Actions.TrackFocus();
        }

        NodeHandle root = _scopes.Count > 0 ? _scopes[^1].Owner : _window.Root;
        NodeHandle current = Tree.Nodes.IsAlive(Focused) && CanFocus(Focused) ? Focused : default;
        return !root.IsNone && !Next(root, backward, current).IsNone;
    }

    /// <summary>
    /// Moves the focus to the first or the last node in the order of Tab in the top scope: a menu's Home and End, and the item a
    /// menu focuses when it opens (design §13.1). It passes the nodes <see cref="MoveInTabOrder"/> passes: a node that is no stop of
    /// Tab, and a disabled node but for one that takes the focus while disabled.
    /// </summary>
    /// <param name="last">Whether to move to the last node.</param>
    /// <returns>Whether a node can take the focus; with none, nothing changes.</returns>
    public bool MoveToTabEnd(bool last) => Move(last, current: default);

    // Moves in the order of Tab from a node, or to an end from none.
    private bool Move(bool backward, NodeHandle current)
    {
        // Round the top scope only (design §7.2).
        NodeHandle root = _scopes.Count > 0 ? _scopes[^1].Owner : _window.Root;
        if (root.IsNone)
        {
            return false;
        }

        // A leaf whose links take the focus moves through them first, and leaves past its last or its first (design §4.8).
        if (!current.IsNone && current == Focused && Tree.Nodes.GetRef(current).Text?.Ranges is { IsLinkStop: true } links)
        {
            int to = FocusedLink + (backward ? -1 : 1);
            if (to >= 0 && to < links.Links.Length)
            {
                FocusLink(current, to);
                return true;
            }
        }

        NodeHandle next = Next(root, backward, current, out bool wrapped);

        // A move that would leave a virtualized list, or pass over items it has not made, makes them first and walks again (design
        // §3.4.2, "Keyboard moves at a virtualized boundary"). A walk that went round past the end found no next row in the list.
        if (!current.IsNone && FindListRow(current, out NodeHandle box, out NodeHandle row))
        {
            NodeHandle nextRow = wrapped ? default : RowIn(next, box);
            if (Tree.VirtualHostOf(box)!.MaterializeBeyond(row, nextRow, backward))
            {
                next = Next(root, backward, current);
            }
        }

        if (next.IsNone)
        {
            return false;
        }

        next = EnteredAtEnd(next, current, backward);
        if (Tree.Nodes.GetRef(next).Text?.Ranges is { IsLinkStop: true } entered)
        {
            int at = backward ? entered.Links.Length - 1 : 0;
            if (next == Focused)
            {
                FocusLink(next, at);
                return true;
            }

            (_enterNode, _enterLink) = (next, at);
        }

        Request(next, backward ? NativeViewEntryPoint.End : NativeViewEntryPoint.First);
        AskToReveal(next);
        return true;
    }

    /// <summary>
    /// Gives the focus to a link of a leaf whose links take it (design §4.8, "文書の表示だけの例外"): a press on the link, or a move
    /// of Tab. The leaf is focused when it is not, and the link is brought into view when it is a move of Tab.
    /// </summary>
    /// <param name="leaf">The leaf.</param>
    /// <param name="link">The index of the link.</param>
    /// <param name="reveal">Whether to bring the link into view.</param>
    /// <returns>Whether the leaf can take the focus.</returns>
    internal bool FocusLink(NodeHandle leaf, int link, bool reveal = true)
    {
        if (!CanFocus(leaf))
        {
            return false;
        }

        if (leaf != Focused)
        {
            (_enterNode, _enterLink) = (leaf, link);
            Request(leaf);
        }
        else if (_link != link)
        {
            _link = link;
            LinkChanged(leaf);
        }

        if (reveal)
        {
            AskToReveal(leaf);
        }

        return true;
    }

    // The look and the accessibility of a leaf whose focused link, or whose focus, changed: its ring is drawn for each line the link
    // is on, and the focus of assistive technology is on the link's node (design §13.1, "文書の表示").
    private void LinkChanged(NodeHandle leaf)
    {
        Invalidation.Invalidate(Tree, leaf, ChangeKind.Color);
        Tree.MarkAccessibilitySelf(leaf);
    }

    // Whether a node takes the focus at its links, which are in the order of Tab (design §4.8, "文書の表示だけの例外").
    private static bool IsLinkStop(ref UiNode n) => n.Text is { Ranges: { IsLinkStop: true } };

    // Tells the lists that keep to their bottom which of their rows a node that took the focus is in.
    private void NoteInLists(NodeHandle node)
    {
        if (_window.Rows.VirtualHosts.Count == 0 || !Tree.Nodes.IsAlive(node))
        {
            return;
        }

        for (NodeHandle child = node; !child.IsNone; child = Tree.Nodes.GetRef(child).Parent)
        {
            NodeHandle parent = Tree.Nodes.GetRef(child).Parent;
            if (!parent.IsNone && Tree.VirtualHostOf(parent) is { EntersAtEnd: true } host)
            {
                host.NoteFocus(child);
            }
        }
    }

    // Where a move that enters a list that keeps to its bottom (VirtualOptions.BottomAligned) goes in place of the node the walk found:
    // the stop of the row that had the focus before, or of the last item's row, or with none there the last stop of the rows made
    // (design §3.4, "下にそろえる一覧"). The outermost list entered is asked. Any other move goes where the walk says.
    private NodeHandle EnteredAtEnd(NodeHandle next, NodeHandle current, bool backward)
    {
        NodeHandle box = default;
        for (NodeHandle n = Tree.Nodes.GetRef(next).Parent; !n.IsNone; n = Tree.Nodes.GetRef(n).Parent)
        {
            if (Tree.VirtualHostOf(n) is { EntersAtEnd: true } && (current.IsNone || !Tree.IsInSubtree(current, n)))
            {
                box = n;
            }
        }

        if (box.IsNone)
        {
            return next;
        }

        IVirtualHost host = Tree.VirtualHostOf(box)!;
        NodeHandle row = host.MakeEntryRow(out bool made);
        if (row.IsNone)
        {
            return next;
        }

        NodeHandle stop = Next(row, backward, default);
        if (!stop.IsNone)
        {
            if (made)
            {
                // Scrolled to by its index now, so that the next frame lays it out where it shows, as FocusIndex does.
                _ = host.RevealRow(row);
            }

            return stop;
        }

        if (made)
        {
            host.DropRow(row);
        }

        NodeHandle last = next;
        for (NodeHandle child = Tree.Nodes.GetRef(box).FirstChild; !child.IsNone; child = Tree.Nodes.GetRef(child).NextSibling)
        {
            if (host.IndexOf(child, out _) && Next(child, backward, default) is { IsNone: false } found)
            {
                last = found;
            }
        }

        return last;
    }

    // The innermost virtualized list's box a node is in, and the row of it the node is in; with no list in the tree, none.
    private bool FindListRow(NodeHandle node, out NodeHandle box, out NodeHandle row)
    {
        for (NodeHandle child = node; !child.IsNone; child = Tree.Nodes.GetRef(child).Parent)
        {
            NodeHandle parent = Tree.Nodes.GetRef(child).Parent;
            if (!parent.IsNone && Tree.VirtualHostOf(parent) is not null)
            {
                (box, row) = (parent, child);
                return true;
            }
        }

        (box, row) = (default, default);
        return false;
    }

    // The row of a list's box a node is in, or none when it is not in the box.
    private NodeHandle RowIn(NodeHandle node, NodeHandle box)
    {
        for (NodeHandle child = node; !child.IsNone; child = Tree.Nodes.GetRef(child).Parent)
        {
            if (Tree.Nodes.GetRef(child).Parent == box)
            {
                return child;
            }
        }

        return default;
    }

    // The node a move in the order of Tab goes to from a node, or none: one walk of the scope's subtree. A node that is no stop of
    // Tab is passed but has its place, so a move from it goes on in the order; a disabled subtree is passed, but for its top node
    // when it takes the focus while disabled (design §13.1). The content of each open popup of Transient follows its anchor's
    // subtree, in the order of the layers (design §7.3, "Entering from the keyboard").
    private NodeHandle Next(NodeHandle root, bool backward, NodeHandle current) => Next(root, backward, current, out _);

    // The same, and whether the walk went round past the end of the order (or the start, for Shift+Tab) to the node it returns.
    private NodeHandle Next(NodeHandle root, bool backward, NodeHandle current, out bool wrapped)
    {
        NodeHandle boundary = root;
        int depth = 0;
        int currentIndex = current.IsNone ? 0 : Tree.Nodes.GetRef(current).Input?.TabIndex ?? 0;
        bool passed = false;
        NodeHandle best = default;
        int bestIndex = 0;
        NodeHandle end = default;
        int endIndex = 0;

        // The outermost node the walk is below whose subtree Tab passes (UiTree.SetTabSkipsInside), and its depth: a node no deeper is
        // past its subtree.
        NodeHandle skipping = default;
        int skippingDepth = 0;
        NodeHandle node = root;
        while (!node.IsNone)
        {
            ref UiNode n = ref Tree.Nodes.GetRef(node);
            bool enabled = (n.Pseudo & PseudoState.Disabled) == 0;
            if (!skipping.IsNone && n.Depth <= skippingDepth)
            {
                skipping = default;
            }

            // A disabled subtree is passed over, but for its top node when it takes the focus while disabled (design §13.1); so is one
            // that takes no input (UiTree.SetInert), whose nodes CanFocus refuses. A hidden subtree is passed over, but for its top
            // node when the focus shows it (design §2.13, "状態の間だけ見せる"): its descendants stay hidden.
            bool shown = !n.HidesSubtree;
            if ((shown || Tree.TabsWhileHidden(node)) && !n.IsInert && (enabled || FocusableWhileDisabled(ref n)))
            {
                // A leaf whose links take the focus is a stop of Tab of its own (design §4.8, "文書の表示だけの例外").
                NodeInput? input = n.Input;
                bool focusable = input is { Focusable: true };
                if (focusable || IsLinkStop(ref n))
                {
                    bool isCurrent = node == current;
                    passed |= isCurrent;

                    // A node that is no stop of Tab is passed, as the current one is, but Tab does not stop at it (design §13.1); so is
                    // a node below one whose subtree Tab passes.
                    if ((!focusable || input!.TabStop) && skipping.IsNone)
                    {
                        int index = input?.TabIndex ?? 0;
                        if (!backward)
                        {
                            // The smallest pair after the current one; the first of the smallest index past the end.
                            bool after = index > currentIndex || (index == currentIndex && passed && !isCurrent);
                            if (after && (best.IsNone || index < bestIndex))
                            {
                                (best, bestIndex) = (node, index);
                            }

                            if (end.IsNone || index < endIndex)
                            {
                                (end, endIndex) = (node, index);
                            }
                        }
                        else
                        {
                            // The largest pair before the current one; the last of the largest index past the start.
                            bool before = index < currentIndex || (index == currentIndex && !passed);
                            if (before && (best.IsNone || index >= bestIndex))
                            {
                                (best, bestIndex) = (node, index);
                            }

                            if (end.IsNone || index >= endIndex)
                            {
                                (end, endIndex) = (node, index);
                            }
                        }
                    }
                }

                if (shown && enabled && !n.FirstChild.IsNone)
                {
                    if (skipping.IsNone && n.Input is { TabSkipsInside: true })
                    {
                        (skipping, skippingDepth) = (node, n.Depth);
                    }

                    node = n.FirstChild;
                    continue;
                }
            }

            node = NextAfterSubtree(node, ref boundary, ref depth);
        }

        wrapped = !current.IsNone && best.IsNone;
        return current.IsNone || best.IsNone ? end : best;
    }

    // Whether a disabled node takes the focus all the same: it is marked, and disabled by its own mark, not by an ancestor's (design
    // §13.1, "Focusable while disabled"); a disabled node whose parent is enabled is disabled by its own mark. Apart from the
    // walks, which call it only for a disabled node.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool FocusableWhileDisabled(ref UiNode n) =>
        n.Input is { Focusable: true, FocusableWhenDisabled: true }
        && (n.Parent.IsNone || (Tree.Nodes.GetRef(n.Parent).Pseudo & PseudoState.Disabled) == 0);

    /// <summary>
    /// Sets whether the window is active (design §7, "The window's activation"): when it stops being active, the focused node gets a
    /// focus-out and loses its focus states but is kept; when it is active again, the node kept takes them back with a focus-in. A
    /// node kept that is removed, hidden, or made not focusable meanwhile empties the focus then (<see cref="Lose"/>), with no event.
    /// The focus-in says whether the focus comes back to the node it left (<see cref="FocusEvent.IsWindowReturn"/>): one that another
    /// node took while the window was not active enters that node now.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    public void SetActive(bool active)
    {
        if (active == IsWindowActive)
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            IsWindowActive = active;

            // The OS's focus leaves with the window. As the window is active again, the OS gives it to the window itself next, and the view of
            // the focused node gets it then (WindowTookKeyboard), not here too.
            _keyboardView = active ? Tree.NativeViewOf(Focused) : null;
            HoldsKeyboard = false;
            _window.Actions.FocusChanged();
            NodeHandle focused = Focused;
            if (!active)
            {
                _leftWithWindow = focused;
                EndKeyCapture(KeyCaptureEnd.FocusLost);
                if (Tree.Nodes.IsAlive(focused))
                {
                    SetStates(focused, on: false, keepWithin: default);
                    Send(FocusEventKind.FocusOut, focused);
                }
            }
            else if (Tree.Nodes.IsAlive(focused))
            {
                // A node that stops being able to take the focus loses it at once (Lose), active or not, so the node kept can.
                SetStates(focused, on: true, keepWithin: default);
                Send(FocusEventKind.FocusIn, focused, windowReturn: focused == _leftWithWindow);
            }

            // A node focused by a handler as the window stops being active is kept, as one focused while it is not active is.
            RunPending();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Has the focused node capture the keys (<see cref="ElementExtensions.CaptureKeys"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="onKey">The handler of the keys.</param>
    /// <param name="onEnded">Called when the capture ends.</param>
    /// <returns>Whether the capture began.</returns>
    public bool BeginKeyCapture(NodeHandle node, KeyHandler onKey, Action<KeyCaptureEnd>? onEnded)
    {
        // A node that takes text has the input method, whose composition takes keys before they are the window's.
        if (
            !IsWindowActive
            || _endingKeyCapture
            || node != Focused
            || !Tree.Nodes.IsAlive(node)
            || (Tree.Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0
            || Tree.TextInputClientOf(node) is not null
            || KeyCapture is { Active: true }
        )
        {
            return false;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            (KeyCapture ??= new KeyCapture(Tree)).Begin(node, onKey, onEnded);
            KeyCaptureChanged?.Invoke();
            _window.HideAccessKeyCues();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }

        return true;
    }

    /// <summary>
    /// Ends the capture of the keys, if a node has it, and tells the part.
    /// </summary>
    /// <param name="end">How it ends.</param>
    public void EndKeyCapture(KeyCaptureEnd end)
    {
        if (KeyCapture is not { Active: true } capture)
        {
            return;
        }

        // A move of the focus the part asks for while the focus is moving waits, as one a focus handler asks for does.
        bool sending = _sending;
        _sending |= end == KeyCaptureEnd.FocusLost;
        _endingKeyCapture = true;
        ReactiveRuntime.EnterBatch();
        try
        {
            KeyCaptureChanged?.Invoke();
            capture.End(end);
        }
        finally
        {
            _endingKeyCapture = false;
            _sending = sending;
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Records a press of a pointer: the last input was not the keyboard, and the press's kind is kept for the focus it may give.
    /// </summary>
    /// <param name="kind">The pointer's kind.</param>
    public void SetLastPress(PointerType kind)
    {
        LastPress = kind;
        SetLastInputWasKeyboard(false);
    }

    /// <summary>
    /// Records whether the last input was the keyboard, and shows or hides the focused node's ring with it.
    /// </summary>
    /// <param name="keyboard">Whether the input was the keyboard.</param>
    public void SetLastInputWasKeyboard(bool keyboard)
    {
        if (keyboard)
        {
            LastPress = null;
        }

        if (keyboard == LastInputWasKeyboard)
        {
            return;
        }

        LastInputWasKeyboard = keyboard;
        if (IsWindowActive && Tree.Nodes.IsAlive(Focused))
        {
            Tree.SetPseudoState(Focused, PseudoState.FocusVisible, keyboard);
        }
    }

    /// <summary>
    /// Empties the focus as <see cref="Lose"/> does after a node became disabled, unless the focused node can still take the focus
    /// (<see cref="NodeInput.FocusableWhenDisabled"/>, design §13.1).
    /// </summary>
    /// <param name="node">The node that became disabled.</param>
    public void LoseIfDisabled(NodeHandle node)
    {
        if (Tree.FocusableWhenDisabledNodes > 0 && Tree.Nodes.IsAlive(Focused) && CanFocus(Focused))
        {
            // It keeps the focus, but its handlers are not called any more. No focus event follows the capture's end, so the move
            // that end asked for is made here.
            if ((Tree.Nodes.GetRef(Focused).Pseudo & PseudoState.Disabled) != 0)
            {
                EndKeyCapture(KeyCaptureEnd.FocusLost);
                RunPending();
            }

            return;
        }

        Lose(node);
    }

    /// <summary>
    /// Empties the focus when the focused node is <paramref name="node"/> or one of its descendants, with a focus-out from the
    /// focused node while the window is active: the node is being removed or hidden, or stopped being focusable (design §7, "Removed,
    /// hidden, or disabled"). The focus then goes where a handler of the focus-out moved it; when none did, the keys go to the root, and
    /// the next Tab starts from the first node.
    /// </summary>
    /// <param name="node">The node removed, hidden, or no longer focusable.</param>
    /// <param name="subtree">Whether the descendants stop taking the focus too: a handler cannot move the focus to one then.</param>
    public void Lose(NodeHandle node, bool subtree = true)
    {
        NodeHandle focused = Focused;
        if (!Tree.Nodes.IsAlive(focused) || !IsSelfOrDescendant(focused, node))
        {
            return;
        }

        // A movable content under the node may be placed elsewhere in this frame, and keeps its focus then: the frame's end tells.
        if (subtree && Tree.WaitsForPlace(focused, node))
        {
            return;
        }

        DropPendingIn(node, subtree);

        // The scopes of the popups of Transient the lost node is in go with the focus, as when the focus leaves them (design §7.3,
        // "Entering from the keyboard"); the focus moves nowhere.
        if (_transientScopes > 0)
        {
            for (int i = _scopes.Count - 1; i >= 0; i--)
            {
                if (_scopes[i].IsTransientShow && IsInside(focused, _scopes[i].Owner))
                {
                    _scopes.RemoveAt(i);
                    _transientScopes--;
                }
            }
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            Focused = default;
            _window.Actions.FocusChanged();
            _window.Popups.FocusMoved(default);
            SyncTextInput();
            EndKeyCapture(KeyCaptureEnd.FocusLost);
            if (IsWindowActive)
            {
                SetStates(focused, on: false, keepWithin: default);
                Send(FocusEventKind.FocusOut, focused);
            }

            // A node about to be removed can still take the focus.
            DropPendingIn(node, subtree);
            RunPending();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Makes the moves the focus handlers ask for wait until <see cref="ReleaseMoves"/>: for a removal of several nodes, none of which a
    /// handler can move the focus to, as they are out of the tree by then.
    /// </summary>
    internal void HoldMoves() => _holds++;

    /// <summary>
    /// Ends a <see cref="HoldMoves"/>, and makes the move that waits, if its node can still take the focus.
    /// </summary>
    internal void ReleaseMoves()
    {
        _holds--;
        if (_holds > 0 || _sending)
        {
            return;
        }

        if (!_hasPending)
        {
            // A removal held the moves, and with them the keyboard of a native view that lost the focus.
            SyncNativeView();
        }
        else
        {
            ReactiveRuntime.EnterBatch();
            try
            {
                RunPending();
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }
    }

    // Drops the move that waits when it goes to a node, or to one of its descendants with `subtree`.
    private void DropPendingIn(NodeHandle node, bool subtree)
    {
        if (_hasPending && (subtree ? IsSelfOrDescendant(_pending, node) : _pending == node))
        {
            _hasPending = false;
        }
    }

    /// <summary>
    /// Stops the focus event being delivered (<see cref="FocusEvent.StopPropagation"/>).
    /// </summary>
    internal void StopPropagation() => _stopped = true;

    // The node after a subtree in the order of Tab: the next sibling of the node or of its nearest ancestor that has one, below the
    // boundary; none at the end. A node whose subtree ends is followed by the roots of the open popups of Transient anchored at it, in
    // the order of the layers, each walked with its root as the boundary before the walk goes on after the anchor (design §7.3,
    // "Entering from the keyboard").
    private NodeHandle NextAfterSubtree(NodeHandle node, ref NodeHandle boundary, ref int depth)
    {
        bool anchorDone = false;
        while (true)
        {
            if (!anchorDone && _window.Popups.TransientCount > 0 && TransientAt(node, 0) is int first)
            {
                if (depth == _tabFrames.Length)
                {
                    Array.Resize(ref _tabFrames, depth * 2);
                }

                _tabFrames[depth++] = new TabFrame(node, first, boundary);
                boundary = _window.Popups.Opened[first].Root;
                return boundary;
            }

            anchorDone = false;
            if (node == boundary)
            {
                if (depth == 0)
                {
                    return default;
                }

                ref TabFrame frame = ref _tabFrames[depth - 1];
                if (TransientAt(frame.Anchor, frame.Popup + 1) is int next)
                {
                    frame.Popup = next;
                    boundary = _window.Popups.Opened[next].Root;
                    return boundary;
                }

                depth--;
                boundary = frame.Boundary;
                node = frame.Anchor;
                anchorDone = true;
                continue;
            }

            ref UiNode n = ref Tree.Nodes.GetRef(node);
            if (!n.NextSibling.IsNone)
            {
                return n.NextSibling;
            }

            node = n.Parent;
        }
    }

    // The index in the open popups, from an index on, of the first popup of Transient anchored at a node that is not leaving; null
    // when there is none.
    private int? TransientAt(NodeHandle anchor, int from)
    {
        IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
        for (int i = from; i < open.Count; i++)
        {
            if (open[i].Anchor == anchor && open[i].Options.IsTransientShow && !open[i].Closing)
            {
                return i;
            }
        }

        return null;
    }

    // Moves the focus to a node that can take it, now or after the focus events being sent.
    private void Request(NodeHandle node, NativeViewEntryPoint entry = NativeViewEntryPoint.Last)
    {
        _entry = entry;
        if (_sending)
        {
            _pending = node;
            _hasPending = true;
            return;
        }

        // This move is the later one when another waits for a removal to end (HoldMoves).
        _hasPending = false;
        ReactiveRuntime.EnterBatch();
        try
        {
            MoveTo(node);
            RunPending();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // Makes the move a handler asked for while the focus events were sent, and the moves the handlers ask for in it, up to a limit. While
    // events around these are still being sent, the move waits for those to end too.
    private void RunPending()
    {
        if (_sending || _holds > 0)
        {
            return;
        }

        for (int again = 0; _hasPending && again < PendingMoves; again++)
        {
            _hasPending = false;
            if (CanFocus(_pending))
            {
                MoveTo(_pending);
            }
        }

        _hasPending = false;

        // Once the focus has settled, so that a view the focus only passed is given no keyboard.
        SyncNativeView();
    }

    /// <summary>
    /// Attaches the focused node's client of the text input to the tree's platform, and detaches the one attached before, when
    /// they differ (design §4.7): the client follows the focused node, kept while the window is not active, as the OS keeps a
    /// window's input context. Detaching commits a composition first, before the old node's focus-out.
    /// </summary>
    public void SyncTextInput()
    {
        ITextInputClient? client = Tree.TextInputClientOf(Focused);
        if (client is not null && KeyCapture is { Active: true } capture && capture.Node == Focused)
        {
            EndKeyCapture(KeyCaptureEnd.Released);
        }

        if (ReferenceEquals(client, _attached))
        {
            return;
        }

        if (client is null || _window.TextInput is not { } platform)
        {
            DetachTextInput();
            return;
        }

        // A client in place of another is one attach, not a detach and an attach: the touch keyboard stays between two fields.
        _attached = client;
        platform.Attach(client, LastPress is PointerType.Touch or PointerType.Pen);
    }

    /// <summary>
    /// Detaches the client of the text input attached, if any.
    /// </summary>
    public void DetachTextInput()
    {
        if (_attached is null)
        {
            return;
        }

        _attached = null;
        _window.TextInput?.Detach();
    }

    // The move itself: the states and the signals change first, then the old node gets its focus-out and the new one its focus-in,
    // while the window is active (Avalonia's KeyboardDevice: LostFocus, then GotFocus).
    private void MoveTo(NodeHandle node)
    {
        NodeHandle previous = Focused;
        if (node == previous)
        {
            return;
        }

        PreviousFocused = previous;
        Focused = node;
        _link = node == _enterNode ? _enterLink : 0;
        (_enterNode, _enterLink) = (default, 0);
        NoteInLists(node);
        _window.Actions.FocusChanged();
        SyncTransientScopes(node, previous);
        _window.Popups.FocusMoved(node);
        Remember(node);
        SyncTextInput();
        if (!IsWindowActive)
        {
            return;
        }

        EndKeyCapture(KeyCaptureEnd.FocusLost);
        bool hadPrevious = Tree.Nodes.IsAlive(previous);
        if (hadPrevious)
        {
            SetStates(previous, on: false, keepWithin: node);
        }

        SetStates(node, on: true, keepWithin: default);
        if (hadPrevious)
        {
            Send(FocusEventKind.FocusOut, previous);
        }

        if (Tree.Nodes.IsAlive(node) && Focused == node)
        {
            Send(FocusEventKind.FocusIn, node);
        }
    }

    // Keeps the node as the last focused one of the top scope it is in, for a scope above it that gives the focus back.
    private void Remember(NodeHandle node)
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            if (IsInside(node, _scopes[i].Owner))
            {
                FocusScope scope = _scopes[i];
                scope.FocusedChild = node;
                _scopes[i] = scope;
                return;
            }
        }

        _rootFocused = node;
    }

    // Sets or clears the focus states of a node and the focus within of its ancestors, and its IsFocused signal. Clearing keeps the
    // focus within of the ancestors of keepWithin, the node that takes the focus, so that their looks are not marked twice.
    private void SetStates(NodeHandle node, bool on, NodeHandle keepWithin)
    {
        Tree.SetPseudoState(node, PseudoState.Focused, on);
        Tree.SetPseudoState(node, PseudoState.FocusVisible, on && LastInputWasKeyboard);
        for (NodeHandle at = node; !at.IsNone; at = Tree.Nodes.GetRef(at).Parent)
        {
            if (on || keepWithin.IsNone || !IsSelfOrDescendant(keepWithin, at))
            {
                Tree.SetPseudoState(at, PseudoState.FocusWithin, on);
            }
        }

        Tree.FocusSignalOf(node)?.Set(on);
    }

    // Routes a focus event from a node: the capture phase from the root down, then the bubble phase back up, until a handler stops
    // it. Moves of the focus asked for meanwhile wait (design §7, "Focus events", as the window's rehit, PR #327's review).
    private void Send(FocusEventKind kind, NodeHandle target, bool windowReturn = false)
    {
        int start = _routeCount;
        bool stopped = _stopped;
        bool sending = _sending;
        _stopped = false;
        _sending = true;
        try
        {
            for (NodeHandle node = target; !node.IsNone; node = Tree.Nodes.GetRef(node).Parent)
            {
                if (_routeCount == _route.Length)
                {
                    Array.Resize(ref _route, _routeCount * 2);
                }

                _route[_routeCount++] = node;
            }

            int end = _routeCount;
            for (int i = end - 1; i >= start && !_stopped; i--)
            {
                Invoke(kind, EventPhase.Capture, target, _route[i], windowReturn);
            }

            for (int i = start; i < end && !_stopped; i++)
            {
                Invoke(kind, EventPhase.Bubble, target, _route[i], windowReturn);
            }
        }
        finally
        {
            _routeCount = start;
            _stopped = stopped;
            _sending = sending;
        }
    }

    // Calls the focus handlers of one node for the kind and phase, in the scope each was added in; an exception goes to
    // ErrorReporting, and the next handler is called (as the pointer's).
    private void Invoke(FocusEventKind kind, EventPhase phase, NodeHandle target, NodeHandle node, bool windowReturn)
    {
        // A disabled node's handlers and its descendants' are not called (design §7, "Disabled").
        if (!Tree.Nodes.IsAlive(node))
        {
            return;
        }

        ref UiNode n = ref Tree.Nodes.GetRef(node);
        if (n.Input is not { } input || (n.Pseudo & PseudoState.Disabled) != 0)
        {
            return;
        }

        foreach (FocusHandlerEntry entry in input.FocusHandlers)
        {
            if (entry.Kind != kind || entry.Phase != phase)
            {
                continue;
            }

            ScopeRef previous = default;
            if (!entry.Scope.IsNone && !Scope.TryEnter(entry.Scope, out previous))
            {
                continue;
            }

            var e = new FocusEvent(this, kind, target, node, windowReturn);
            try
            {
                entry.Handler(in e);
                ErrorReporting.Succeeded(ExceptionSource.Input, Tree, node, entry.Handler);
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                ErrorReporting.Report(exception, ExceptionSource.Input, Scope.NameOf(entry.Scope), Tree, node, entry.Handler);
            }
            finally
            {
                if (!entry.Scope.IsNone)
                {
                    Scope.Exit(previous);
                }
            }

            if (_stopped)
            {
                return;
            }
        }
    }

    // Whether node is ancestor itself or one of its descendants.
    private bool IsSelfOrDescendant(NodeHandle node, NodeHandle ancestor)
    {
        for (; !node.IsNone; node = Tree.Nodes.GetRef(node).Parent)
        {
            if (node == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // An anchor whose popups of Transient a walk in the order of Tab is in: the one it walks, and the boundary to go on with after
    // the anchor.
    private struct TabFrame(NodeHandle anchor, int popup, NodeHandle boundary)
    {
        public NodeHandle Anchor = anchor;
        public int Popup = popup;
        public NodeHandle Boundary = boundary;
    }
}
