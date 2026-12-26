using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// The blurred image of one glyph for a text shadow (design §4.8, roadmap row T14). It is a key of its own, not a field of
/// <see cref="GlyphKey"/>, so that finding the glyphs of text hashes and compares no more than without shadows.
/// </summary>
/// <param name="Glyph">
/// The glyph, in grayscale; its subpixel step is 0 when the image is shrunk (<see cref="GlyphBlur.IsShrunk"/>), since the image is
/// then drawn at the pen's own place.
/// </param>
/// <param name="Blur">The step of the blur (<see cref="GlyphBlur.StepOf"/>); 0 for the glyph as it is.</param>
internal readonly record struct ShadowKey(GlyphKey Glyph, int Blur)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ShadowKey";
        }

        var text = RecordText.Begin("ShadowKey");
        return RecordText.End(text, PrintMembers(text));
    }
}
