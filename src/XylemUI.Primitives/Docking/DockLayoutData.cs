namespace XylemUI.Primitives;

/// <summary>
/// The JSON of a <see cref="DockLayout"/>.
/// </summary>
internal sealed class DockLayoutData
{
    /// <summary>Gets or sets the form's version.</summary>
    public int Format { get; set; }

    /// <summary>Gets or sets the app's version.</summary>
    public int Version { get; set; }

    /// <summary>Gets or sets the documents' tree.</summary>
    public DockNodeData? Documents { get; set; }

    /// <summary>Gets or sets the left edge.</summary>
    public DockEdgeData? Left { get; set; }

    /// <summary>Gets or sets the top edge.</summary>
    public DockEdgeData? Top { get; set; }

    /// <summary>Gets or sets the right edge.</summary>
    public DockEdgeData? Right { get; set; }

    /// <summary>Gets or sets the bottom edge.</summary>
    public DockEdgeData? Bottom { get; set; }

    /// <summary>Gets or sets the floating windows.</summary>
    public List<DockWindowData?>? Floating { get; set; }

    /// <summary>Gets or sets the closed tools.</summary>
    public List<DockPlaceData?>? Hidden { get; set; }

    /// <summary>Gets or sets the places floating panels came from.</summary>
    public List<DockPlaceData?>? Returns { get; set; }

    /// <summary>Gets or sets the panel whose documents' group was used last.</summary>
    public string? Active { get; set; }
}
