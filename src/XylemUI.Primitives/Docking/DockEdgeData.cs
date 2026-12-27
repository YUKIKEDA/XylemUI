namespace XylemUI.Primitives;

/// <summary>
/// The JSON of a <see cref="DockEdge"/>.
/// </summary>
internal sealed class DockEdgeData
{
    /// <summary>Gets or sets the edge's tree.</summary>
    public DockNodeData? Content { get; set; }

    /// <summary>Gets or sets the edge's size.</summary>
    public double Size { get; set; }

    /// <summary>Gets or sets the folded tools.</summary>
    public List<string?>? AutoHidden { get; set; }

    /// <summary>
    /// Makes the JSON of an edge.
    /// </summary>
    /// <param name="edge">The edge.</param>
    /// <returns>The JSON.</returns>
    public static DockEdgeData Of(DockEdge edge) =>
        new()
        {
            Content = edge.Content is null ? null : DockNodeData.Of(edge.Content),
            Size = edge.Size,
            AutoHidden = [.. edge.AutoHidden],
        };
}
