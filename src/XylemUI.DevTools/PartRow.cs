namespace XylemUI;

/// <summary>
/// A part of an app in the tree of the tools' window (design §12.6, "画面"): the same row for the same node while it is under
/// the same row, so that its selection and its open branches stay.
/// </summary>
/// <param name="window">The window the part is in.</param>
/// <param name="node">The part's node.</param>
internal sealed class PartRow(InspectedWindow window, NodeHandle node)
{
    private readonly Signal<IReadOnlyList<PartRow>> _children = Signal.Create<IReadOnlyList<PartRow>>([]);

    /// <summary>
    /// Gets the window the part is in.
    /// </summary>
    public InspectedWindow Window { get; } = window;

    /// <summary>
    /// Gets the part's node, which may be gone.
    /// </summary>
    public NodeHandle Node { get; } = node;

    /// <summary>
    /// Gets the row the part is under; <see langword="null"/> for a window.
    /// </summary>
    public PartRow? Parent { get; private set; }

    /// <summary>
    /// Gets the rows under the part.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<PartRow>> Children => _children;

    /// <summary>
    /// Gets the rows under the part now, without following them.
    /// </summary>
    public IReadOnlyList<PartRow> Rows => _children.Peek();

    /// <summary>
    /// Gets a value indicating whether the part's node is there.
    /// </summary>
    public bool IsAlive => !Window.Core.IsClosed && Window.Core.Tree.Nodes.IsAlive(Node);

    /// <summary>
    /// Gets or sets the number of the walk that met the part last.
    /// </summary>
    public int Walk { get; set; }

    // The rows found under it in the walk that goes on.
    private List<PartRow> Found { get; set; } = [];

    /// <summary>
    /// Puts the part under another in the walk that goes on.
    /// </summary>
    /// <param name="parent">The row it is under.</param>
    public void PutUnder(PartRow? parent)
    {
        Parent = parent;
        parent?.Found.Add(this);
    }

    /// <summary>
    /// Takes the rows the walk found under the part.
    /// </summary>
    public void TakeFound()
    {
        List<PartRow> found = Found;
        if (_children.Peek().SequenceEqual(found))
        {
            found.Clear();
            return;
        }

        Found = [];
        _children.Set(found);
    }
}
