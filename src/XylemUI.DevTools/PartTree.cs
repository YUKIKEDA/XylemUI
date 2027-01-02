namespace XylemUI;

/// <summary>
/// The tree of the tools' window (design §12.6, "画面"): every open window of the app, the parts under each, and the open popups at its
/// end. The parts that XylemUI made inside the app's are left out until they are asked for, and the app's parts in them are then under
/// the nearest part that is shown.
/// </summary>
internal sealed class PartTree
{
    // Also those that a walk left out, while their nodes are there: one that comes back has its open branches.
    private readonly Dictionary<(int Window, NodeHandle Node), PartRow> _rows = [];
    private readonly List<(int Window, NodeHandle Node)> _gone = [];
    private readonly Signal<IReadOnlyList<PartRow>> _roots = Signal.Create<IReadOnlyList<PartRow>>([]);

    // The rows a walk put in the place of others, whose parts came under another row.
    private readonly Dictionary<PartRow, PartRow> _moved = [];

    // The windows of the walk before.
    private readonly HashSet<PartRow> _known = [];
    private int _walk;

    /// <summary>
    /// Gets the rows of the windows, in the order the windows opened.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<PartRow>> Roots => _roots;

    /// <summary>
    /// Gets the rows of the windows now, without following them.
    /// </summary>
    public IReadOnlyList<PartRow> Windows => _roots.Peek();

    /// <summary>
    /// Gets the keys of the open rows.
    /// </summary>
    public Signal<IReadOnlySet<PartRow>> Expanded { get; } = Signal.Create<IReadOnlySet<PartRow>>(new HashSet<PartRow>());

    /// <summary>
    /// Returns whether the tree tells the app's parts from those that XylemUI made: a build without the lines of the code does not, and
    /// shows them all.
    /// </summary>
    /// <param name="windows">The app's open windows.</param>
    /// <returns>Whether it does.</returns>
    public static bool TellsParts(IReadOnlyList<InspectedWindow> windows) => windows.Any(window => window.Core.Tree.KnowsAppParts);

    /// <summary>
    /// Reads the app's trees. A list of rows is written only when it changed.
    /// </summary>
    /// <param name="windows">The app's open windows.</param>
    /// <param name="library">Whether the parts that XylemUI made are shown too.</param>
    public void Read(IReadOnlyList<InspectedWindow> windows, bool library)
    {
        _walk++;
        var roots = new List<PartRow>();
        foreach (InspectedWindow window in windows)
        {
            UiTree tree = window.Core.Tree;
            if (window.Core.IsClosed || !tree.Nodes.IsAlive(window.Core.RootNode))
            {
                continue;
            }

            bool all = library || !tree.KnowsAppParts;
            PartRow root = RowOf(window, window.Core.RootNode, null);
            roots.Add(root);
            ReadChildren(window, window.Core.RootNode, root, all);
            foreach (PopupHandle popup in window.Core.UiWindow.Popups.Opened)
            {
                ReadChildren(window, popup.Root, RowOf(window, popup.Root, root), all);
            }
        }

        foreach ((var key, PartRow row) in _rows)
        {
            if (row.Walk == _walk)
            {
                row.TakeFound();
            }
            else if (!row.IsAlive)
            {
                _gone.Add(key);
            }
        }

        foreach (var key in _gone)
        {
            _ = _rows.Remove(key);
        }

        _gone.Clear();
        if (!_roots.Peek().SequenceEqual(roots))
        {
            _roots.Set(roots);
        }

        // A window comes open; a branch stays open while its node is there, also while its row is hidden.
        IReadOnlySet<PartRow> expanded = Expanded.Peek();
        if (roots.Exists(root => !_known.Contains(root)) || expanded.Any(row => !row.IsAlive || _moved.ContainsKey(row)))
        {
            Expanded.Set(
                new HashSet<PartRow>(
                    expanded
                        .Where(static row => row.IsAlive)
                        .Select(row => _moved.GetValueOrDefault(row, row))
                        .Concat(roots.Where(root => !_known.Contains(root)))
                )
            );
        }

        _moved.Clear();
        _known.Clear();
        _known.UnionWith(roots);
    }

    /// <summary>
    /// Returns the row of a node, or of the nearest one it is in that the tree shows.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>The row; <see langword="null"/> when the tree has not read the window.</returns>
    public PartRow? Nearest(InspectedWindow window, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = window.Core.Tree.Nodes.GetRef(at).Parent)
        {
            if (_rows.TryGetValue((window.Id, at), out PartRow? row) && row.Walk == _walk)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>
    /// Opens the rows a row is under.
    /// </summary>
    /// <param name="row">The row.</param>
    public void Reveal(PartRow row)
    {
        IReadOnlySet<PartRow> expanded = Expanded.Peek();
        HashSet<PartRow>? opened = null;
        for (PartRow? above = row.Parent; above is not null; above = above.Parent)
        {
            if (!expanded.Contains(above))
            {
                _ = (opened ??= [.. expanded]).Add(above);
            }
        }

        if (opened is not null)
        {
            Expanded.Set(opened);
        }
    }

    /// <summary>
    /// Returns the place of a row among those that are not under a closed one.
    /// </summary>
    /// <param name="row">The row, whose rows above are open.</param>
    /// <returns>The index; -1 when the tree does not have it.</returns>
    public int IndexOf(PartRow row)
    {
        int index = 0;
        return Count(_roots.Peek(), row, ref index) ? index : -1;
    }

    private bool Count(IReadOnlyList<PartRow> rows, PartRow until, ref int index)
    {
        foreach (PartRow row in rows)
        {
            if (row == until)
            {
                return true;
            }

            index++;
            if (Expanded.Peek().Contains(row) && Count(row.Rows, until, ref index))
            {
                return true;
            }
        }

        return false;
    }

    private void ReadChildren(InspectedWindow window, NodeHandle parent, PartRow above, bool all)
    {
        UiTree tree = window.Core.Tree;
        for (NodeHandle child = tree.Nodes.GetRef(parent).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            ReadChildren(window, child, all || tree.IsMadeByApp(child) ? RowOf(window, child, above) : above, all);
        }
    }

    private PartRow RowOf(InspectedWindow window, NodeHandle node, PartRow? parent)
    {
        if (!_rows.TryGetValue((window.Id, node), out PartRow? row))
        {
            row = new PartRow(window, node);
            _rows.Add((window.Id, node), row);
        }
        else if (row.Parent != parent)
        {
            // Another row, and so another key: the lists of the two rows change one after the other, and the tree would meet one key in
            // both between the two.
            var other = new PartRow(window, node);
            _rows[(window.Id, node)] = other;
            _moved.Add(row, other);
            row = other;
        }

        row.Walk = _walk;
        row.PutUnder(parent);
        return row;
    }
}
