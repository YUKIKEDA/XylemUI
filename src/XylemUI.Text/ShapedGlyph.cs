namespace XylemUI.Text;

/// <summary>
/// One glyph of shaped text, in the font's units (<see cref="Font.UnitsPerEm"/>).
/// </summary>
/// <param name="GlyphId">The glyph in the font; 0 is <c>.notdef</c>, for a character the font lacks.</param>
/// <param name="Cluster">The UTF-16 offset in the text of the first code unit of the glyph's cluster.</param>
/// <param name="XAdvance">How far the pen moves after the glyph.</param>
/// <param name="XOffset">The horizontal shift of the glyph from the pen.</param>
/// <param name="YOffset">The vertical shift of the glyph from the pen, up positive.</param>
public readonly record struct ShapedGlyph(uint GlyphId, int Cluster, int XAdvance, int XOffset, int YOffset)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!global::XylemUI.RecordTextSwitches.Text.RecordText.IsEnabled)
        {
            return "ShapedGlyph";
        }

        var text = global::XylemUI.RecordTextSwitches.Text.RecordText.Begin("ShapedGlyph");
        return global::XylemUI.RecordTextSwitches.Text.RecordText.End(text, PrintMembers(text));
    }
}
