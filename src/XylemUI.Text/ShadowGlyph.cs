using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// Where the image of a glyph's shadow is in a <see cref="GlyphAtlas"/>, and how it is drawn (design §4.8, roadmap row T14).
/// </summary>
/// <param name="Image">
/// The image's region on a grayscale page, in texels; its bearings are those of the image drawn, in pixels, with the blur's margin.
/// </param>
/// <param name="Reduction">The pixels a texel covers when the image is drawn: 1 for an image that is not shrunk, else a power of 2.</param>
/// <param name="IsColor">Whether the glyph is a color glyph: it, and so its shadow when not shrunk, goes on a whole pixel.</param>
internal readonly record struct ShadowGlyph(AtlasGlyph Image, int Reduction, bool IsColor)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ShadowGlyph";
        }

        var text = RecordText.Begin("ShadowGlyph");
        return RecordText.End(text, PrintMembers(text));
    }
}
