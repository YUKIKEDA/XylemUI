namespace XylemUI;

/// <summary>
/// The nodes and the parts of one window that a frame goes through after its layout: the virtualized lists, the scroll states, the
/// layout sizes, the trimmed marks, the boxes that hide children, the watchers, the tables' columns, the strips of spans, the app's pictures,
/// and the contents that changed their place (design §2.7, "アプリで 1 つの木"). A frame of one window reads no other window's.
/// </summary>
/// <remarks>
/// A node with an entry here is marked (<see cref="DirtyState.HasWindowRows"/>): its entries follow it to another window
/// (<see cref="Take"/>), and a node without the mark is looked up nowhere.
/// </remarks>
/// <param name="window">The window.</param>
internal sealed class WindowRows(UiWindow window)
{
    private readonly Stack<List<INodeWatcher>> _watcherLists = new();
    private List<MovableContent> _settling = [];

    /// <summary>
    /// Gets the virtualized lists by their boxes.
    /// </summary>
    public Dictionary<NodeHandle, IVirtualHost> VirtualHosts { get; } = [];

    /// <summary>
    /// Gets the boxes of the lists one round of the materialization stage goes through; empty outside it.
    /// </summary>
    public List<NodeHandle> HostsToRun { get; } = [];

    /// <summary>
    /// Gets the places in scroll containers that the running layout pass keeps where they show; empty outside it, and without a list
    /// as long as its rows.
    /// </summary>
    public List<HeldPlace> HeldPlaces { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the last round of the materialization stage found a list as long as its rows.
    /// </summary>
    public bool HoldsPlaces { get; set; }

    /// <summary>
    /// Gets the columns of the tables whose cells are in the window.
    /// </summary>
    public List<VirtualColumns> Columns { get; } = [];

    /// <summary>
    /// Gets the strips of spans (design §3.4, "列をまたぐ項目") by their nodes, whose places in their lists are written after each layout.
    /// </summary>
    public Dictionary<NodeHandle, SpansHost> Spans { get; } = [];

    /// <summary>
    /// Gets the strips of spans that keep an item outside their range.
    /// </summary>
    public List<SpansHost> KeepingSpans { get; } = [];

    /// <summary>
    /// Gets the scroll states by their containers.
    /// </summary>
    public Dictionary<NodeHandle, ScrollState> ScrollStates { get; } = [];

    /// <summary>
    /// Gets the snaps by their containers.
    /// </summary>
    public Dictionary<NodeHandle, SnapPoints> Snaps { get; } = [];

    /// <summary>
    /// Gets the layout size states by their nodes.
    /// </summary>
    public Dictionary<NodeHandle, LayoutSizeState> LayoutSizeStates { get; } = [];

    /// <summary>
    /// Gets the trimmed states by their nodes.
    /// </summary>
    public Dictionary<NodeHandle, TextTrimmedState> TrimmedStates { get; } = [];

    /// <summary>
    /// Gets or sets the number of text leaves whose last committed lines were trimmed.
    /// </summary>
    public int TrimmedLeaves { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a change since the last write can change a trimmed state's value.
    /// </summary>
    public bool TrimmedChanged { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a trimmed state was left unwritten while its node was not laid out.
    /// </summary>
    public bool TrimmedPending { get; set; }

    /// <summary>
    /// Gets a value indicating whether the trimmed states have something to write after a layout pass.
    /// </summary>
    public bool TrimmedToPublish => TrimmedStates.Count > 0 && (TrimmedChanged || TrimmedPending);

    /// <summary>
    /// Gets the boxes that hide their children whose last layout changed what the next batch writes.
    /// </summary>
    public List<NodeHandle> OverflowLaid { get; } = [];

    /// <summary>
    /// Gets the states of the nodes that left a box while it hid them, written in the next batch.
    /// </summary>
    public List<OverflowItemState> OverflowLeft { get; } = [];

    /// <summary>
    /// Gets the watchers by their nodes.
    /// </summary>
    public Dictionary<NodeHandle, INodeWatcher> Watchers { get; } = [];

    /// <summary>
    /// Gets the elements that show an app's pictures (design §5.0.5).
    /// </summary>
    public List<ExternalSurfaceBlock> Surfaces { get; } = [];

    /// <summary>
    /// Gets the contents whose places changed since the last frame's end.
    /// </summary>
    public List<MovableContent> MovedContents { get; private set; } = [];

    /// <summary>
    /// Returns the contents whose places changed, and leaves an empty list in their place: a frame that moves a content allocates nothing
    /// here, and a content noted while these end waits for the next frame. The caller clears the list it takes.
    /// </summary>
    /// <returns>The contents.</returns>
    public List<MovableContent> TakeMovedContents()
    {
        (_settling, MovedContents) = (MovedContents, _settling);
        return _settling;
    }

    /// <summary>
    /// Runs each watcher from a list of its own: a watcher may change the tree and the watchers (a slider ends its drag and the app's
    /// ChangeEnd disables another node, which runs the watchers again inside), and the lists come back for the next run.
    /// </summary>
    /// <param name="action">What to do with each.</param>
    public void RunWatchers(Action<INodeWatcher> action)
    {
        if (Watchers.Count == 0)
        {
            return;
        }

        List<INodeWatcher> list = _watcherLists.Count > 0 ? _watcherLists.Pop() : [];
        try
        {
            foreach (KeyValuePair<NodeHandle, INodeWatcher> pair in Watchers)
            {
                list.Add(pair.Value);
            }

            foreach (INodeWatcher watcher in list)
            {
                action(watcher);
            }
        }
        finally
        {
            list.Clear();
            _watcherLists.Push(list);
        }
    }

    /// <summary>
    /// Takes the entries of a node that comes from another window.
    /// </summary>
    /// <param name="before">The rows of the window it was in.</param>
    /// <param name="node">The node.</param>
    /// <param name="text">Its text; <see langword="null"/> for a node with none.</param>
    public void Take(WindowRows before, NodeHandle node, TextLeaf? text)
    {
        Move(before.VirtualHosts, VirtualHosts, node);
        Move(before.ScrollStates, ScrollStates, node);
        Move(before.Snaps, Snaps, node);
        Move(before.LayoutSizeStates, LayoutSizeStates, node);
        Move(before.Watchers, Watchers, node);
        if (Move(before.Spans, Spans, node) && before.KeepingSpans.Remove(Spans[node]))
        {
            KeepingSpans.Add(Spans[node]);
        }

        if (Move(before.TrimmedStates, TrimmedStates, node))
        {
            TrimmedChanged = true;
        }

        if (text is { IsTrimmed: true })
        {
            before.TrimmedLeaves--;
            before.TrimmedChanged = true;
            TrimmedLeaves++;
            TrimmedChanged = true;
        }

        if (before.OverflowLaid.Remove(node))
        {
            OverflowLaid.Add(node);
        }

        for (int i = before.Surfaces.Count - 1; i >= 0; i--)
        {
            if (before.Surfaces[i] is { } surface && surface.Node == node)
            {
                before.Surfaces.RemoveAt(i);
                Surfaces.Add(surface);
                surface.MoveTo(window);
            }
        }

        for (int i = before.MovedContents.Count - 1; i >= 0; i--)
        {
            MovableContent content = before.MovedContents[i];
            if (content.Box == node)
            {
                before.MovedContents.RemoveAt(i);
                MovedContents.Add(content);
                content.NotedIn = this;
            }
        }

        for (int i = before.Columns.Count - 1; i >= 0; i--)
        {
            VirtualColumns columns = before.Columns[i];
            if (columns.HasCellsIn(node))
            {
                before.Columns.RemoveAt(i);
                Columns.Add(columns);
                columns.Rows = this;
            }
        }
    }

    /// <summary>
    /// Forgets the entries of a node that is freed. Its states keep their values.
    /// </summary>
    /// <param name="node">The node.</param>
    public void Free(NodeHandle node)
    {
        _ = VirtualHosts.Remove(node);
        if (ScrollStates.Remove(node, out ScrollState? scroll))
        {
            scroll.Detach();
        }

        _ = Snaps.Remove(node);
        if (LayoutSizeStates.Remove(node, out LayoutSizeState? size))
        {
            size.Detach();
        }

        if (TrimmedStates.Remove(node, out TextTrimmedState? trimmed))
        {
            trimmed.Detach();
        }

        _ = Watchers.Remove(node);
        RemoveSpans(node);
    }

    /// <summary>
    /// Forgets every entry, of a window that closed: what is left is of nodes that outlive it, whose states keep their values.
    /// </summary>
    public void Clear()
    {
        VirtualHosts.Clear();
        HostsToRun.Clear();
        Columns.Clear();
        Spans.Clear();
        KeepingSpans.Clear();
        ScrollStates.Clear();
        Snaps.Clear();
        LayoutSizeStates.Clear();
        TrimmedStates.Clear();
        OverflowLaid.Clear();
        OverflowLeft.Clear();
        Watchers.Clear();
        Surfaces.Clear();
        MovedContents.Clear();
    }

    /// <summary>
    /// Forgets the strip of spans of a node; nothing for a node with none.
    /// </summary>
    /// <param name="node">The node.</param>
    public void RemoveSpans(NodeHandle node)
    {
        if (Spans.Remove(node, out SpansHost? spans))
        {
            _ = KeepingSpans.Remove(spans);
        }
    }

    private static bool Move<T>(Dictionary<NodeHandle, T> from, Dictionary<NodeHandle, T> to, NodeHandle node)
    {
        if (!from.Remove(node, out T? value))
        {
            return false;
        }

        to[node] = value;
        return true;
    }
}
