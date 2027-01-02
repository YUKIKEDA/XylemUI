namespace XylemUI;

// The OS's hit test of a window drawn without the OS's title bar (design §6.0.2, "当たり判定"): which window control area, if any,
// a point of the client area is. It tests the last display lists as the pointer's hit test does, and walks from the node hit to the
// root for a mark.
internal sealed partial class WindowInput
{
    // Whether the input being delivered is a window control's (HandleWindowControlInput): it passes a modal popup's backdrop.
    private bool _nonClient;

    /// <summary>
    /// Gets the number of times <see cref="HitTestWindowControl"/> was asked while a display list was being built, and answered with
    /// the client area (design §6.0.2, "どの表示リストか").
    /// </summary>
    internal int WindowControlHitsWhileBuilding { get; private set; }

    /// <summary>
    /// Returns the window control area at a point of the client area, from the last display lists (design §6.0.2, "当たり判定"): the
    /// node hit, the popups' first and then the window's, or its nearest enabled ancestor when it is disabled, is walked to the root;
    /// the first mark is the answer, and a node that takes a press (<see cref="NodeInput.TakesPress"/>) before it makes the point
    /// the client area. Where a modal popup's root itself is hit outside its content's box (its backdrop), the window's list is
    /// tested again, so that the window's title bar still moves, minimizes, maximizes, and closes the window; inside the box, a
    /// dialog's surface with no region of its own stops the point, as a surface with one does. It changes nothing and allocates
    /// nothing.
    /// </summary>
    /// <param name="x">The point's column, in physical pixels of the client area.</param>
    /// <param name="y">The point's row, in physical pixels of the client area.</param>
    /// <returns>The area, or <see langword="null"/> for the client area: no mark, a node that takes a press, a point in a popup
    /// with no mark, and any point while a display list is being built.</returns>
    internal WindowControlArea? HitTestWindowControl(int x, int y)
    {
        if (_frames.IsBuilding)
        {
            WindowControlHitsWhileBuilding++;
            return null;
        }

        // The app's own title bar is picked, and does not move the window.
        if (IsPicking && DevToolsSupport.IsSupported)
        {
            return null;
        }

        if (_window.Popups.Count > 0 && FrontPopupAt(x, y, out NodeHandle inPopup) is { } popup)
        {
            if (!PassesModalBackdrop(popup, inPopup, x, y))
            {
                return WindowControlFrom(inPopup);
            }
        }

        return WindowControlFrom(_frames.List.HitTest(x, y));
    }

    /// <summary>
    /// Delivers one input of a pointer over a window control: a button the OS reports outside the client area of a window drawn
    /// without the OS's title bar (design §6.0.2, "クライアント領域でない所の入力"), and the inputs of a press that began there until
    /// its release. It is delivered as <c>Handle</c> delivers it, except that a modal popup's backdrop (its root, outside the content's
    /// box) does not take it: the point is tested again in the window's list, so that the title bar's buttons work while a modal popup is open (design §6.0.2,
    /// decided in PR #1012's question 25, an exception to §7.3's "the backdrop takes every press behind it").
    /// </summary>
    /// <param name="input">The input, in the window's physical pixels.</param>
    internal void HandleWindowControlInput(in PointerInput input)
    {
        bool outer = _nonClient;
        _nonClient = true;
        try
        {
            Handle(input);
        }
        finally
        {
            _nonClient = outer;
        }
    }

    // Whether a hit in a popup's list passes to the window's list: a modal popup's root hit on its backdrop (design §6.0.2,
    // "モーダルのポップアップ"). The OS's hit test and a window control's input both use it.
    private bool PassesModalBackdrop(PopupHandle popup, NodeHandle hit, int x, int y) =>
        popup.Options.IsModal && hit == popup.Root && IsModalBackdrop(popup, x, y);

    // Whether a point where a modal popup's root is hit is its backdrop (design §6.0.2, "モーダルのポップアップ"): outside the
    // content's box, or outside the surface a dialog names in its content (PopupBlock.Surface). The root's region covers the whole
    // window (design §7.3, "Closing"), and the frame's own region covers the content unless the popup fills the window
    // (PopupPlacement.Fill), when the frame takes no pointer; a dialog's surface with no region of its own is then hit as the root,
    // and must stop the press, not move or close the window. The box is the one the content is drawn in, in the window's logical
    // pixels (UiTree.WindowBoxOf): a dialog's surface moved by its motion stops the point where it is drawn.
    private bool IsModalBackdrop(PopupHandle popup, int x, int y)
    {
        ref UiNode frame = ref _tree.Nodes.GetRef(popup.Frame);
        NodeHandle content = popup.Block.Surface;
        if (content.IsNone)
        {
            content = frame.FirstChild;
        }

        if (!_tree.Nodes.IsAlive(content))
        {
            return true;
        }

        Rect box = _tree.WindowBoxOf(content);
        float scale = _frames.Scale;
        float px = ((x + 0.5f) / scale) - box.X;
        float py = ((y + 0.5f) / scale) - box.Y;
        return px < 0 || py < 0 || px >= box.Width || py >= box.Height;
    }

    // Walks from the node hit, or its nearest enabled ancestor, to the root: a mark answers, a node that takes a press first makes
    // the point the client area, and past the root (the window's or a popup's) it is the client area too.
    private WindowControlArea? WindowControlFrom(NodeHandle hit)
    {
        if (!_tree.Nodes.IsAlive(hit))
        {
            return null;
        }

        if ((_tree.Nodes.GetRef(hit).Pseudo & PseudoState.Disabled) != 0)
        {
            hit = EnabledAncestor(hit);
        }

        // A native view takes every press over it (design §5.0.6), so a title bar around it does not move the window there.
        if (IsNativeView(hit))
        {
            return null;
        }

        for (NodeHandle node = hit; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (_tree.Nodes.GetRef(node).Input is { } input)
            {
                if (input.WindowControl != 0)
                {
                    return input.WindowControl;
                }

                if (input.TakesPress)
                {
                    return null;
                }
            }
        }

        return null;
    }
}
