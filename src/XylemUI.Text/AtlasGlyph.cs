namespace XylemUI.Text;

/// <summary>
/// Where a rasterized glyph is in a <see cref="GlyphAtlas"/>, and how it sits on the pen position, in pixels.
/// </summary>
/// <param name="Page">The atlas page (one GPU texture) that holds the coverage, among the pages of the glyph's <see cref="GlyphCoverage"/>.</param>
/// <param name="X">The left edge of the glyph's coverage in the page.</param>
/// <param name="Y">The top edge of the glyph's coverage in the page.</param>
/// <param name="Width">The coverage width; 0 for a glyph with no ink (a space).</param>
/// <param name="Height">The coverage height.</param>
/// <param name="BearingX">The left edge of the coverage, right of the pen.</param>
/// <param name="BearingY">The top edge of the coverage, above the baseline.</param>
/// <param name="Coverage">
/// The kind of the page the glyph is on: the kind it was asked for, or <see cref="GlyphCoverage.Color"/> for a color glyph.
/// </param>
public readonly record struct AtlasGlyph(
    int Page,
    int X,
    int Y,
    int Width,
    int Height,
    int BearingX,
    int BearingY,
    GlyphCoverage Coverage = GlyphCoverage.Gray
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!global::XylemUI.RecordTextSwitches.Text.RecordText.IsEnabled)
        {
            return "AtlasGlyph";
        }

        var text = global::XylemUI.RecordTextSwitches.Text.RecordText.Begin("AtlasGlyph");
        return global::XylemUI.RecordTextSwitches.Text.RecordText.End(text, PrintMembers(text));
    }
}
