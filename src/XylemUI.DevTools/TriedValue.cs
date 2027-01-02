namespace XylemUI;

/// <summary>
/// A value that is tried on a part, or on all the parts that one line of the app makes, with what it takes to know them again when they are
/// made again (design §12.6, "部品が作り直された時").
/// </summary>
/// <param name="window">The window.</param>
/// <param name="state">The state whose look it is, or none.</param>
/// <param name="value">Which value it is.</param>
/// <param name="wanted">The value as it was asked for.</param>
/// <param name="node">The node it was asked for.</param>
/// <param name="forAll">Whether it is for all the parts of the node's line.</param>
internal sealed class TriedValue(InspectedWindow window, PseudoState state, StyleValue value, string wanted, NodeHandle node, bool forAll)
{
    // What the app gave the value in the nodes that showed it last; the parts of one line can differ.
    private readonly HashSet<string?> _appValues = [];

    private readonly int[] _withinCall = window.Core.Tree.WithinCallOf(node);

    /// <summary>
    /// Gets the window.
    /// </summary>
    public InspectedWindow Window { get; } = window;

    /// <summary>
    /// Gets the state whose look it is, or none.
    /// </summary>
    public PseudoState State { get; } = state;

    /// <summary>
    /// Gets which value it is.
    /// </summary>
    public StyleValue Value { get; } = value;

    /// <summary>
    /// Gets a value indicating whether it is for all the parts that the line makes.
    /// </summary>
    public bool ForAll { get; } = forAll;

    /// <summary>
    /// Gets the line that made the part, or <see langword="null"/> when none is known.
    /// </summary>
    public ChangePlace? Place { get; private set; } = window.Core.Tree.PlaceOf(node);

    /// <summary>
    /// Gets the part's test ID, or <see langword="null"/>.
    /// </summary>
    public string? TestId { get; private set; } = window.Core.Tree.TestIdOf(node);

    /// <summary>
    /// Gets the number of the node that has it, of the last one that had it, or, for all the parts of a line, of one of them.
    /// </summary>
    public string Id { get; private set; } = NodeWriter.IdOf(node);

    /// <summary>
    /// Gets the path to the part, or <see langword="null"/> for the parts of a line and for a node that hangs from no root.
    /// </summary>
    public PartPath? Path { get; private set; }

    /// <summary>
    /// Gets the value as the tools write it.
    /// </summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the nodes that show it.
    /// </summary>
    public List<NodeHandle> Nodes { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the code may have changed since the app's value was read: the next node is compared with it.
    /// </summary>
    public bool IsToCompare { get; set; }

    private UiTree Tree => Window.Core.Tree;

    /// <summary>
    /// Returns whether two values are for the same part or parts, whatever their names.
    /// </summary>
    /// <param name="other">The other.</param>
    /// <returns>Whether they are.</returns>
    public bool HasPartOf(TriedValue other) =>
        Window == other.Window && ForAll == other.ForAll && (ForAll ? IsOfLine(other.Place, other._withinCall) : Id == other.Id);

    /// <summary>
    /// Returns whether a node is one of the same line, at the same place in what the line makes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it is.</returns>
    public bool IsOfLine(NodeHandle node) => IsOfLine(Tree.PlaceOf(node), null) && _withinCall.AsSpan().SequenceEqual(Tree.WithinCallOf(node));

    /// <summary>
    /// Returns whether a value for one part is of the line of this one.
    /// </summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether it is.</returns>
    public bool IsOfLine(TriedValue other) => Window == other.Window && IsOfLine(other.Place, other._withinCall);

    /// <summary>
    /// Returns whether a node is the part, made again.
    /// </summary>
    /// <param name="node">The node, which hangs from a root.</param>
    /// <returns>Whether it is.</returns>
    public bool IsPart(NodeHandle node) =>
        ForAll ? IsOfLine(node) : Path is { } path && Tree.PlaceOf(node)?.Id == path.Made && Tree.PathOf(node) is { } other && path.IsSame(other);

    /// <summary>
    /// Shows the value on a node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <exception cref="DevToolsException">The node cannot take it; nothing was written.</exception>
    public void Show(NodeHandle node)
    {
        Text = Value.Try(Tree, node, wanted);
        if (!Nodes.Contains(node))
        {
            Nodes.Add(node);
        }

        Remember(node);
    }

    /// <summary>
    /// Shows the value on a node that a hot reload made, and keeps what the app gave before, which the node's is compared with.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <exception cref="DevToolsException">The node cannot take it; nothing was written.</exception>
    public void ShowAgain(NodeHandle node)
    {
        Text = Value.Try(Tree, node, wanted);
        Nodes.Add(node);
    }

    /// <summary>
    /// Reads what makes the part known again, and what the app gives it now.
    /// </summary>
    /// <param name="node">The node, which shows the value.</param>
    public void Remember(NodeHandle node)
    {
        if (!ForAll)
        {
            _appValues.Clear();
            Path = Tree.PathOf(node) ?? Path;
        }

        // A value for the parts of a line goes by the first of them, whichever of them was shown last.
        NodeHandle named = ForAll && Nodes.Count > 0 && Tree.Nodes.IsAlive(Nodes[0]) ? Nodes[0] : node;
        Id = NodeWriter.IdOf(named);
        Place = Tree.PlaceOf(named);
        TestId = Tree.TestIdOf(named);
        _ = _appValues.Add(Value.AppValueOf(Tree, node));
    }

    /// <summary>
    /// Reads what the app gives the nodes now, and forgets what it gave before.
    /// </summary>
    public void RememberAll()
    {
        _appValues.Clear();
        foreach (NodeHandle node in Nodes)
        {
            Remember(node);
        }
    }

    /// <summary>
    /// Returns whether the app gives a node a value it gave the part before.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it does.</returns>
    public bool HasSameAppValue(NodeHandle node) => _appValues.Contains(Value.AppValueOf(Tree, node));

    /// <summary>
    /// Returns the app's value: of the first node that shows the tried one, or the last that was read.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> when the app gave none.</returns>
    public string? AppValue() => Nodes.Count > 0 ? Value.AppValueOf(Tree, Nodes[0]) : _appValues.FirstOrDefault();

    /// <summary>
    /// Forgets the nodes that were freed.
    /// </summary>
    public void ForgetFreed()
    {
        _ = Nodes.RemoveAll(node => !Tree.Nodes.IsAlive(node));
        if (ForAll && Nodes.Count > 0)
        {
            Id = NodeWriter.IdOf(Nodes[0]);
        }
    }

    // A line without its name, as in a build that keeps none, is no line that another part can be of.
    private bool IsOfLine(ChangePlace? place, int[]? within) =>
        Place?.Id is { } made && place?.Id == made && (within is null || _withinCall.AsSpan().SequenceEqual(within));
}
