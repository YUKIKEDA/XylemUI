namespace XylemUI;

// The contents that move between places (row RP1, design §2.7, "移せる中身"). Each place is a box of its own with the content's root as
// its one child: the parent of the place sets its own properties on the box (hidden, a grid's cell, a motion), which do not follow
// the content to its next place.
internal sealed partial class UiTree
{
    // The content shown in each place's box.
    private readonly Dictionary<NodeHandle, MovableContent> _places = [];

    // The boxes whose content went elsewhere while they stay: out of the layout, with no gap around them, as the empty part of a Show.
    private readonly HashSet<NodeHandle> _emptyPlaces = [];
    private bool _settles;

    /// <summary>
    /// Returns whether a node is the box of a place that shows a content now.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsPlace(NodeHandle node)
    {
        if (_places.Count == 0)
        {
            return false;
        }

        // A place's box has one child: most nodes answer with no look in the table.
        ref UiNode n = ref Nodes.GetRef(node);
        return !n.FirstChild.IsNone && n.FirstChild == n.LastChild && _places.ContainsKey(node);
    }

    /// <summary>
    /// Returns the content shown in a place's box.
    /// </summary>
    /// <param name="box">A live node, or none.</param>
    /// <returns>The content; <see langword="null"/> when the node is no place's box.</returns>
    internal MovableContent? PlacedIn(NodeHandle box) => _places.Count > 0 && !box.IsNone && IsPlace(box) ? _places[box] : null;

    // Whether a node is the box of a place whose content went elsewhere.
    private bool IsEmptyPlace(NodeHandle node) => _emptyPlaces.Count > 0 && _emptyPlaces.Contains(node);

    // Takes the box of a place out of the layout: its content went elsewhere, and none comes back to it.
    private void EmptyPlace(NodeHandle box)
    {
        _ = _emptyPlaces.Add(box);
        SetStyle(box, WrittenStyleOf(box) with { Hidden = true });
    }

    /// <summary>
    /// Forgets the box of a place that goes away.
    /// </summary>
    /// <param name="box">The box.</param>
    internal void ForgetPlace(NodeHandle box) => _ = _emptyPlaces.Remove(box);

    // Whether a node is a place whose content has not taken what its new ancestors give yet (ArriveContents).
    private bool IsNewPlace(NodeHandle node) => PlacedIn(node) is { Arriving: true };

    /// <summary>
    /// Puts a content's root in a place's box, a new node with no parent and no child, out of the place it is in. The subtree is not
    /// walked: it takes its depth when the box is put under an attached parent, and the rest before the next layout
    /// (<see cref="ArriveContents"/>).
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="box">The new place's box.</param>
    internal void PlaceContent(MovableContent content, NodeHandle box)
    {
        NodeHandle root = content.Root;
        NodeHandle left = content.Box;
        TakeContentOut(content);
        if (!left.IsNone)
        {
            EmptyPlace(left);
        }

        ref UiNode b = ref Nodes.GetRef(box);
        b.FirstChild = root;
        b.LastChild = root;
        b.Versions.Children++;
        LayoutCacheKey.ForgetHeightReads(this, box);
        ref UiNode r = ref Nodes.GetRef(root);
        r.Parent = box;
        if (!r.Layout.Style.IsInFlow)
        {
            b.Layout.OutOfFlowChildren++;
        }

        content.Box = box;
        content.Arriving = true;
        _places.Add(box, content);
        Invalidation.MarkChildrenChanged(this, box);
        if (WindowOf(box).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.ContentPlaced();
        }

        NoteMoved(content);
    }

    /// <summary>
    /// Takes a content's root out of the place it is in, whose box stays empty; the content keeps its nodes and its focus. Nothing when it
    /// is in none.
    /// </summary>
    /// <param name="content">The content.</param>
    internal void TakeContentOut(MovableContent content)
    {
        NodeHandle box = content.Box;
        if (box.IsNone)
        {
            return;
        }

        NodeHandle root = content.Root;
        _ = _places.Remove(box);
        content.Box = default;
        if (content.Arriving)
        {
            // It never took the text style of this place: that of the one before still stands.
            content.Arriving = false;
            Detach(box, default, root, Nodes.GetRef(root).Layout.Style.IsInFlow);
            Invalidation.MarkChildrenChanged(this, box);
        }
        else
        {
            DetachAfter(box, default, root);
        }

        NoteMoved(content);
    }

    /// <summary>
    /// Forgets a content that goes away, whose nodes were removed.
    /// </summary>
    /// <param name="content">The content.</param>
    internal void ForgetContent(MovableContent content)
    {
        if (!content.Box.IsNone)
        {
            NodeHandle box = content.Box;
            _ = _places.Remove(box);
            content.Box = default;
            EmptyPlace(box);
        }

        content.Arriving = false;
        if (content.NotedIn is { } rows)
        {
            content.NotedIn = null;
            _ = rows.MovedContents.Remove(content);
        }
    }

    /// <summary>
    /// Notes a content whose places changed, for the end of the frame (<see cref="SettleContents"/>), and asks for one.
    /// </summary>
    /// <param name="content">The content.</param>
    internal void NoteMoved(MovableContent content)
    {
        NodeHandle at = content.Box.IsNone ? content.Root : content.Box;
        UiWindow window = WindowOf(at);
        WindowRows rows = MarkRows(at);
        if (content.NotedIn != rows)
        {
            _ = content.NotedIn?.MovedContents.Remove(content);
            content.NotedIn = rows;
            rows.MovedContents.Add(content);
        }

        window.NoteWork();
    }

    /// <summary>
    /// Returns whether the focus is in a content placed in or under a node that is hidden or goes away, and waits for the frame's end:
    /// a content placed elsewhere by then keeps it. Of contents inside each other, the outermost under the node waits: the focus stays when
    /// that one is placed elsewhere with the others in it, and an inner one placed elsewhere takes the focus out of it.
    /// </summary>
    /// <param name="focused">The focused node, in the subtree of <paramref name="node"/>.</param>
    /// <param name="node">The node.</param>
    /// <returns>Whether it waits.</returns>
    internal bool WaitsForPlace(NodeHandle focused, NodeHandle node)
    {
        if (_places.Count == 0 || _settles)
        {
            return false;
        }

        NodeHandle place = default;
        for (NodeHandle at = focused; !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            if (IsPlace(at))
            {
                place = at;
            }

            if (at == node)
            {
                break;
            }
        }

        if (place.IsNone)
        {
            return false;
        }

        MovableContent content = _places[place];
        content.FocusWaitsIn = place;
        NoteMoved(content);
        return true;
    }

    // Takes the contents out of the places under a node about to be freed: they stay alive (design §2.7).
    private void LetContentsGo(NodeHandle node)
    {
        if (_places.Count == 0)
        {
            return;
        }

        NodeHandle child = Nodes.GetRef(node).FirstChild;
        if (IsPlace(node))
        {
            TakeContentOut(_places[node]);
            return;
        }

        while (!child.IsNone)
        {
            NodeHandle next = Nodes.GetRef(child).NextSibling;
            LetContentsGo(child);
            child = next;
        }
    }

    /// <summary>
    /// Gives the contents placed since the last layout what their new ancestors give: the text style and the direction, where they
    /// differ from those they had, and the disabled state; the readers of the routes and the orders are told. A content whose place
    /// is in no window yet waits.
    /// </summary>
    /// <param name="window">The window, whose contents alone take it.</param>
    internal void ArriveContents(UiWindow window)
    {
        List<MovableContent> moved = window.Rows.MovedContents;

        // From the last: a reader told here may place or dispose a content, and none is left out when the list gets shorter.
        for (int i = moved.Count - 1; i >= 0; i--)
        {
            if (i >= moved.Count)
            {
                continue;
            }

            MovableContent content = moved[i];
            NodeHandle box = content.Box;
            if (!content.Arriving || !Nodes.GetRef(box).IsAttached)
            {
                continue;
            }

            content.Arriving = false;
            NodeHandle root = content.Root;
            if (_textStyles is { } tables)
            {
                _ = tables.Detached.Remove(root, out InheritedTextStyle before);
                InheritedTextStyle given = TextStyleGivenBy(box);
                if (!given.SameAs(in before))
                {
                    ResolveTextStyles(root, in given, TextStyleFields.All);
                }
            }

            DirectionAttached(box, root);
            bool disabled = (Nodes.GetRef(box).Pseudo & PseudoState.Disabled) != 0;
            if (disabled != ((Nodes.GetRef(root).Pseudo & PseudoState.Disabled) != 0))
            {
                SetDisabledStates(root, inherited: disabled, parentChanged: true);
                content.DisabledChanged = true;
            }

            WindowOf(root).Actions.LinkChanged(root);
            ItemsChanged(box);
            NoteAttached(root);
        }
    }

    /// <summary>
    /// Ends a frame for the contents whose places changed in it: one placed nowhere is paused and loses the focus and the pointer, or
    /// goes away with the scope that made it; one placed in two is reported (design §2.7, "移せる中身").
    /// </summary>
    /// <param name="window">The window, whose contents alone are ended.</param>
    internal void SettleContents(UiWindow window)
    {
        WindowRows rows = window.Rows;
        if (rows.MovedContents.Count == 0)
        {
            return;
        }

        // Swapped, for a frame that moves a content allocates nothing here; a content noted while these end waits for the next frame.
        List<MovableContent> settling = rows.TakeMovedContents();
        foreach (MovableContent content in settling)
        {
            content.NotedIn = null;
        }

        _settles = true;
        try
        {
            for (int i = 0; i < settling.Count; i++)
            {
                settling[i].Settle();
            }
        }
        finally
        {
            _settles = false;
            settling.Clear();
        }
    }

    /// <summary>
    /// Tells what <see cref="SetDisabled"/> tells once a move disabled or enabled a content: the focus, the watchers, and the input method.
    /// </summary>
    /// <param name="root">The content's root.</param>
    internal void ContentDisabledChanged(NodeHandle root)
    {
        if ((Nodes.GetRef(root).Pseudo & PseudoState.Disabled) != 0)
        {
            WindowOf(root).Focus.LoseIfDisabled(root);
        }

        WindowOf(root).Rows.RunWatchers(static watcher => watcher.DisabledChanged());

        if (FocusableWhenDisabledNodes > 0)
        {
            WindowOf(root).Focus.SyncTextInput();
        }
    }
}
