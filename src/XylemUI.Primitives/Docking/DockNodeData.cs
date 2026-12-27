namespace XylemUI.Primitives;

/// <summary>
/// The JSON of a <see cref="DockNode"/>: a split has an axis, children, and sizes; a group has panels and their recent order.
/// </summary>
internal sealed class DockNodeData
{
    /// <summary>Gets or sets a split's axis.</summary>
    public SemanticsOrientation Axis { get; set; }

    /// <summary>Gets or sets a split's children.</summary>
    public List<DockNodeData?>? Children { get; set; }

    /// <summary>Gets or sets a split's shares.</summary>
    public List<double>? Sizes { get; set; }

    /// <summary>Gets or sets a group's panels.</summary>
    public List<string?>? Panels { get; set; }

    /// <summary>Gets or sets a group's panels, the most recently used first.</summary>
    public List<string?>? Recent { get; set; }

    /// <summary>
    /// Makes the JSON of a node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The JSON.</returns>
    public static DockNodeData Of(DockNode node) =>
        node switch
        {
            DockSplit split => new()
            {
                Axis = split.Axis,
                Children = [.. split.Children.Select(Of)],
                Sizes = [.. split.Sizes],
            },
            DockGroup group => new() { Panels = [.. group.Panels], Recent = [.. group.Recent] },
            _ => throw new ArgumentException("A dock's node is a group or a split.", nameof(node)),
        };
}
