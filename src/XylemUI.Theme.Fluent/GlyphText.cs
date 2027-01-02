using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// One glyph of the icon font laid out once and drawn from a draw function, centered in a box: the mark of a check box and a
/// rating's star, which a draw function paints in the color of the part's state (design §13.1, "テーマ"). The layout is made once
/// with the part; each draw lays it out again through the text tools' cache, which the same text, style, and width hit.
/// It is never mirrored: none of the glyphs it draws has <see cref="IconGlyph.MatchDirection"/> (design §3.5, "部品").
/// </summary>
/// <param name="glyph">The glyph.</param>
/// <param name="size">The size it is drawn at, in logical pixels.</param>
internal sealed class GlyphText(IconGlyph glyph, float size)
{
    // An icon's glyph shapes alike in every language; the style takes one, as every text's does.
    private static readonly TextLanguage _language = TextLanguage.FromTag("und");

    private readonly TextLayout _layout = new(
        char.ConvertFromUtf32(glyph.CodePoint),
        new TextStyle(FontRequest.Default with { Family = glyph.Family }, size, _language, 1)
    );

    /// <summary>
    /// Draws the glyph centered in a box.
    /// </summary>
    /// <param name="context">The draw function's context.</param>
    /// <param name="x">The box's left.</param>
    /// <param name="y">The box's top.</param>
    /// <param name="width">The box's width.</param>
    /// <param name="height">The box's height.</param>
    /// <param name="color">The glyph's color.</param>
    public void Draw(DrawingContext context, float x, float y, float width, float height, Color color)
    {
        Size laid = context.LayoutText(_layout, float.PositiveInfinity);
        context.DrawText(_layout, x + ((width - laid.Width) / 2), y + ((height - laid.Height) / 2), color);
    }
}
