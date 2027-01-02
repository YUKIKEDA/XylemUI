using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

// What the developer tools draw over the window, and the nodes as they were drawn (design §12.6, "アプリの窓に重ねる物"). A publish without
// the tools leaves it out.
internal sealed partial class WindowFrames
{
    private bool _overlayChanged;
    private DisplayList? _overlayList;
    private DisplayList? _graphList;

    // A region for every node drawn, and not only for those that take the pointer; and the build of the lists it was made for.
    private DisplayList? _outlines;
    private int _outlinesBuild = -1;
    private bool _outlining;

    /// <summary>
    /// Gets what is drawn over the window.
    /// </summary>
    internal IWindowOverlay? Overlay { get; private set; }

    /// <summary>
    /// Gets what draws the graph of the frames, over everything else of the window.
    /// </summary>
    internal IWindowOverlay? Graph { get; private set; }

    private bool HasOverlays => Overlay is not null || Graph is not null;

    /// <summary>
    /// Sets what is drawn over the window, and asks for a frame that shows it.
    /// </summary>
    /// <param name="overlay">What draws; <see langword="null"/> for nothing.</param>
    internal void SetOverlay(IWindowOverlay? overlay)
    {
        Overlay = overlay;
        RedrawOverlay();
    }

    /// <summary>
    /// Sets what draws the graph of the frames, and asks for a frame that shows it. The graph asks for none after that: it is drawn again
    /// in the frames that the app draws.
    /// </summary>
    /// <param name="graph">What draws, over the window and every popup; <see langword="null"/> for nothing.</param>
    internal void SetGraph(IWindowOverlay? graph)
    {
        Graph = graph;
        RedrawOverlay();
    }

    /// <summary>
    /// Asks for a frame that draws the overlay again; the window's lists are built again only when the app changed something.
    /// </summary>
    internal void RedrawOverlay()
    {
        _overlayChanged = true;
        RequestFrame();
    }

    /// <summary>
    /// Finds the nodes drawn at a point, those that take no pointer too: the regions are those of the last frame, clipped, moved, and in
    /// front of each other as it drew them. An overlay calls it while it draws, which is when the regions are brought up to date.
    /// </summary>
    /// <param name="point">The point, in the window's physical pixels.</param>
    /// <param name="into">Takes the nodes, the front one first. One whose own or whose ancestor's opacity is 0 is left out, and so are the
    /// parts of an open dialog that are not in its surface: what is behind its backdrop is found through it.</param>
    internal void NodesAt(Vector2 point, List<NodeHandle> into)
    {
        into.Clear();
        if (_inStages && _outlinesBuild != Builds)
        {
            Outline();
        }

        _outlines?.HitTestAll(point, into);
        _ = into.RemoveAll(node => !_tree.Nodes.IsAlive(node) || IsUnseen(node));
    }

    /// <summary>
    /// Returns what moves a node's border box, from its own top left, to where the last frame drew it: its place in each parent, the scroll
    /// positions, and the transforms, with those of its states and of a motion that goes on.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The transform, to the window's logical pixels.</returns>
    internal Matrix3x2 DrawnMatrixOf(NodeHandle node)
    {
        Matrix3x2 matrix = Matrix3x2.Identity;
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            Rect box = _tree.DrawnRectOf(at);
            matrix *= Matrix3x2.CreateTranslation(new Vector2(box.X, box.Y) + _tree.StuckShiftOf(at));
            if (DrawnTransformOf(at, out _) is { } transform)
            {
                var center = new Vector2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f));
                matrix *= Matrix3x2.CreateTranslation(-center) * transform * Matrix3x2.CreateTranslation(center);
            }

            NodeHandle parent = _tree.Nodes.GetRef(at).Parent;
            if (!parent.IsNone && !_tree.Nodes.GetRef(at).Layout.Style.Pinned && _tree.Nodes.GetRef(parent).Layout.Style.IsScrollContainer)
            {
                matrix *= _tree.ContentTransformOf(parent, Vector2.Zero);
            }
        }

        return matrix;
    }

    /// <summary>
    /// Gets the answers of <see cref="IsDrawn(NodeHandle, Dictionary{NodeHandle, bool})"/> that the window's motions share in a frame's
    /// ticks (Issue #2506): emptied after each shown frame, and by the motions in a tick of the clock that is not <see cref="SeenAt"/>.
    /// </summary>
    internal Dictionary<NodeHandle, bool> SeenNodes { get; } = [];

    /// <summary>
    /// Gets or sets the clock's tick (<see cref="AnimationClock.Passes"/>) that wrote <see cref="SeenNodes"/>, or
    /// <see langword="null"/> when it is empty.
    /// </summary>
    internal long? SeenAt { get; set; }

    /// <summary>
    /// Returns whether the last frame drew a node: it is in the window's tree or an open popup's, and neither it nor a node above it is
    /// hidden, is left out by its list, or has an opacity of 0.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>Whether it did.</returns>
    internal bool IsDrawn(NodeHandle node) => IsDrawn(node, null);

    /// <summary>
    /// Returns whether the last frame drew a node, as <see cref="IsDrawn(NodeHandle)"/>, in one walk up that stops at the first node
    /// whose answer is known: the walk writes the answer of each node it passes, so that the parts under the same nodes walk only
    /// up to them.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <param name="known">The answers of this frame by node, or <see langword="null"/> for none; the tree must not change while it is
    /// kept.</param>
    /// <returns>Whether it did.</returns>
    internal bool IsDrawn(NodeHandle node, Dictionary<NodeHandle, bool>? known)
    {
        List<NodeHandle> path = _drawnPath;
        path.Clear();
        NodeHandle top = node;
        bool? drawn = null;
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (known is not null && known.TryGetValue(at, out bool answer))
            {
                drawn = answer;
                break;
            }

            if (known is not null)
            {
                path.Add(at);
            }

            if (!IsShownHere(at))
            {
                drawn = false;
                break;
            }

            top = at;
        }

        // Every node on the path has the answer of the first node it stopped at, or of the top when it went up to the root.
        bool result = drawn ?? (top == _root || _window.Popups.PopupContaining(top) is not null);
        foreach (NodeHandle passed in path)
        {
            known![passed] = result;
        }

        return result;
    }

    // Whether a node itself lets what is under it be drawn: it is not hidden, not a row its list leaves out, and not of opacity 0.
    private bool IsShownHere(NodeHandle at)
    {
        ref UiNode n = ref _tree.Nodes.GetRef(at);
        if (n.Layout.Style.Hidden || n.OverflowHidden || n.Input is { Invisible: true })
        {
            return false;
        }

        // A row out of the viewport; the part of the list between the row and its box is the row itself.
        if (!n.Parent.IsNone && _tree.VirtualHostOf(n.Parent) is { } list && !list.Draws(at) && _tree.StuckShiftOf(at) == Vector2.Zero)
        {
            return false;
        }

        _ = DrawnTransformOf(at, out float opacity);
        return opacity > 0;
    }

    private bool IsUnseen(NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            _ = DrawnTransformOf(at, out float opacity);
            if (opacity <= 0)
            {
                return true;
            }
        }

        return false;
    }

    // The transform and the opacity DrawResolved gave a node in the last frame.
    private Matrix3x2? DrawnTransformOf(NodeHandle node, out float opacity)
    {
        ref UiNode n = ref _tree.Nodes.GetRef(node);
        opacity = 1;
        if (n.Visual is not { } visual)
        {
            return null;
        }

        opacity = visual.Opacity;
        Matrix3x2? transform = visual.Transform;
        if (visual.Transitions is { } moving)
        {
            // What it drew, with the looks of the states in it.
            opacity = moving.ShownOpacity;
            transform = moving.ShownTransform;
        }
        else if (visual.States is { } styles)
        {
            GroupStyles? group = styles.Grouped ? styles.Group : null;
            PseudoState marked = group is null ? PseudoState.None : _tree.GroupStateOf(node, group.Key);
            foreach (PseudoState one in LookOrder)
            {
                if ((marked & one) != 0 && group!.Of(one) is { } fromGroup)
                {
                    (opacity, transform) = (fromGroup.Opacity ?? opacity, fromGroup.Transform ?? transform);
                }

                if ((n.Pseudo & one) != 0 && styles.Of(one) is { } own)
                {
                    (opacity, transform) = (own.Opacity ?? opacity, own.Transform ?? transform);
                }
            }
        }

        if (visual.Presence < 1)
        {
            Rect box = _tree.DrawnRectOf(node);
            Enter(visual, box.Width, box.Height, ref opacity, ref transform);
        }

        return transform;
    }

    // Draws the lists of the tools and puts them among those of the frame. Returns how many there are.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddOverlays(int count)
    {
        SkipToMark();
        if (Overlay is not null)
        {
            _overlayList ??= new DisplayList(64, 64);
            NodeHandle over = DrawOverlay(Overlay, _overlayList);
            if (_overlayList.CommandCount > 0)
            {
                int at = 1;
                if (!over.IsNone && _tree.Nodes.IsAlive(over) && _window.Popups.PopupContaining(over) is { } popup)
                {
                    at = Math.Max(1, Array.IndexOf(_drawn, popup.List, 0, count) + 1);
                }

                Array.Copy(_drawn, at, _drawn, at + 1, count - at);
                _drawn[at] = _overlayList;
                count++;
            }
        }

        if (Graph is not null)
        {
            _graphList ??= new DisplayList(256, 64);
            _ = DrawOverlay(Graph, _graphList);
            if (_graphList.CommandCount > 0)
            {
                _drawn[count++] = _graphList;
            }
        }

        Mark(FrameStage.Tools);
        return count;
    }

    private NodeHandle DrawOverlay(IWindowOverlay overlay, DisplayList list)
    {
        list.Reset(_scale);

        // A text laid out on demand is drawn into the list being built.
        NodeHandle over;
        _building = list;
        try
        {
            over = overlay.Draw(this, list);
        }
        finally
        {
            _building = _list;
        }

        if (list.CommandCount > 0)
        {
            list.ResolveGlyphs(_atlas);
        }

        return over;
    }

    // Inside a frame, whose changes are all in the lists: a build at another time would start the app's transitions too early.
    private void Outline()
    {
        _outlines ??= new DisplayList(16, 16);
        _outlines.Reset(_scale);
        _outlinesBuild = Builds;
        NodeTimes? times = _tree.NodeTimes;
        _tree.NodeTimes = null;
        DisplayList building = _building;
        _building = _outlines;
        _outlining = true;
        try
        {
            DrawNode(_root, 0, 0, default, hitsOnly: true);
            foreach (PopupHandle popup in _window.Popups.Opened)
            {
                if (popup.Closing || !_tree.Nodes.IsAlive(popup.Root))
                {
                    continue;
                }

                // Not the root, which covers the window, nor a dialog's backdrop.
                int before = _outlines.HitEntries.Length;
                DrawNode(popup.Root, 0, 0, default, hitsOnly: true);
                NodeHandle within = popup.Options.IsModal && !popup.Block.Surface.IsNone ? popup.Block.Surface : popup.Frame;
                _outlines.KeepHits(before, node => node != popup.Root && _tree.IsInSubtree(node, within));
            }
        }
        finally
        {
            _outlining = false;
            _building = building;
            _noHitDepth = 0;
            _ringCount = 0;
            ResetShadows();
            _tree.NodeTimes = times;
        }
    }
}
