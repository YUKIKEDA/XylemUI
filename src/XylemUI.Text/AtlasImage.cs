namespace XylemUI.Text;

/// <summary>
/// Where an image that is not a glyph's is in a <see cref="GlyphAtlas"/>'s grayscale pages (<see cref="GlyphAtlas.TryAddImage"/>).
/// </summary>
/// <param name="page">The page.</param>
/// <param name="x">The left edge on the page.</param>
/// <param name="y">The top edge.</param>
/// <param name="plot">The plot.</param>
/// <param name="stamp">The number of the plot's contents: another one once it was emptied.</param>
internal readonly struct AtlasImage(int page, int x, int y, int plot, long stamp)
{
    /// <summary>The page.</summary>
    public readonly int Page = page;

    /// <summary>The left edge on the page.</summary>
    public readonly int X = x;

    /// <summary>The top edge.</summary>
    public readonly int Y = y;

    /// <summary>The plot.</summary>
    public readonly int Plot = plot;

    /// <summary>The number of the plot's contents, never 0 for an image that was added.</summary>
    public readonly long Stamp = stamp;
}
