using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// One glyph of an upright part of vertical text, shaped top to bottom (design §4.16, "整形"), in the font's units
/// (<see cref="Font.UnitsPerEm"/>). The pen runs down the line's center; the offsets take the glyph's horizontal origin, where it
/// is drawn as in horizontal text, from the pen.
/// </summary>
/// <param name="GlyphId">The glyph in the font, after <c>vert</c>; 0 is <c>.notdef</c>.</param>
/// <param name="Cluster">The UTF-16 offset in the text of the first code unit of the glyph's cluster.</param>
/// <param name="Advance">How far the pen moves down after the glyph: the font's <c>vmtx</c> advance, or without one the font's
/// ascender less its descender.</param>
/// <param name="XOffset">The horizontal shift of the glyph's horizontal origin from the pen, right positive: minus half its
/// horizontal advance.</param>
/// <param name="YOffset">The vertical shift of the glyph's horizontal origin from the pen, up positive: minus the height of the
/// glyph's vertical origin above its baseline, which the font's <c>VORG</c> gives, or the top of the glyph's box and its
/// <c>vmtx</c> top side bearing, or without <c>vmtx</c> the top of the glyph's box and half of the advance less the box's
/// height.</param>
internal readonly record struct VerticalGlyph(uint GlyphId, int Cluster, int Advance, int XOffset, int YOffset)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "VerticalGlyph";
        }

        var text = RecordText.Begin("VerticalGlyph");
        return RecordText.End(text, PrintMembers(text));
    }
}
