namespace XylemUI.Primitives;

/// <summary>
/// The JSON of a <see cref="DockWindow"/>.
/// </summary>
internal sealed class DockWindowData
{
    /// <summary>Gets or sets the window's tree.</summary>
    public DockNodeData? Content { get; set; }

    /// <summary>Gets or sets the window's left edge.</summary>
    public float X { get; set; }

    /// <summary>Gets or sets the window's top edge.</summary>
    public float Y { get; set; }

    /// <summary>Gets or sets the window's width.</summary>
    public float Width { get; set; }

    /// <summary>Gets or sets the window's height.</summary>
    public float Height { get; set; }

    /// <summary>Gets or sets how the window is shown.</summary>
    public WindowState State { get; set; }

    /// <summary>
    /// Makes the JSON of a window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The JSON.</returns>
    public static DockWindowData Of(DockWindow window) =>
        new()
        {
            Content = DockNodeData.Of(window.Content),
            X = window.Bounds.X,
            Y = window.Bounds.Y,
            Width = window.Bounds.Width,
            Height = window.Bounds.Height,
            State = window.State,
        };
}
