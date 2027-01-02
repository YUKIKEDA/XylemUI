using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// One glyph at one size, one horizontal subpixel step, one kind of coverage, antialiased or bilevel: what an <see cref="IGlyphRasterizer"/> draws
/// and what the <see cref="GlyphAtlas"/> keeps (design §5.0.3).
/// </summary>
/// <param name="Font">The font.</param>
/// <param name="GlyphId">The glyph, from shaping.</param>
/// <param name="PixelSize">
/// The pixels per em: the text's size in logical pixels times the display's scale, not rounded (14 px at 125 % is 17.5).
/// </param>
/// <param name="SubpixelX">
/// How far right of a whole pixel the glyph is drawn, in quarters of a pixel: 0 to <see cref="GlyphPosition.SubpixelSteps"/> − 1.
/// </param>
/// <param name="Coverage">Grayscale, ClearType, or color; each is a different glyph in the atlas.</param>
/// <param name="TextColor">
/// For a color glyph with a layer painted in the text's color, that color, opaque, packed as red in the low byte, then green and
/// blue, and 255 in the high byte; 0 for every other glyph. The text's alpha is applied when the glyph is drawn, not here (design
/// §5.0.3, "Color glyphs").
/// </param>
/// <param name="Aliased">
/// Whether the glyph is drawn bilevel, with coverage 0 or 255 only, because Windows does not smooth the edges of fonts (design
/// §5.0.3, "When fonts are not smoothed", roadmap row T8). A bilevel glyph has subpixel step 0 and grayscale or color coverage;
/// it is a different glyph from the antialiased one.
/// </param>
public readonly record struct GlyphKey(
    Font Font,
    uint GlyphId,
    float PixelSize,
    int SubpixelX,
    GlyphCoverage Coverage = GlyphCoverage.Gray,
    uint TextColor = 0,
    bool Aliased = false
)
{
    private const byte AliasedMark = 1;
    private const byte SidewaysMark = 2;

    // The two marks in one byte, which the atlas compares and hashes as it did Aliased alone: it looks a key up for each glyph of each
    // frame.
    private readonly byte _marks = Aliased ? AliasedMark : (byte)0;

    /// <summary>
    /// Gets a value indicating whether the glyph is drawn bilevel, with coverage 0 or 255 only, because Windows does not smooth the edges of fonts
    /// (design §5.0.3, "When fonts are not smoothed", roadmap row T8).
    /// </summary>
    public bool Aliased
    {
        get => (_marks & AliasedMark) != 0;
        init => _marks = (byte)(value ? _marks | AliasedMark : _marks & ~AliasedMark);
    }

    /// <summary>
    /// Gets a value indicating whether the glyph is drawn turned 90 degrees to the right, as a sideways run of vertical text lies
    /// (design §4.16, "寝かせた字の描画"): another glyph in the atlas from the one that stands. Its <see cref="SubpixelX"/> is along the
    /// line, downwards.
    /// </summary>
    internal bool Sideways
    {
        get => (_marks & SidewaysMark) != 0;
        init => _marks = (byte)(value ? _marks | SidewaysMark : _marks & ~SidewaysMark);
    }

    /// <summary>
    /// Gets <see cref="Aliased"/> and <see cref="Sideways"/> in one value, for <see cref="GlyphKeyComparer"/>.
    /// </summary>
    internal byte Marks => _marks;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "GlyphKey";
        }

        var text = RecordText.Begin("GlyphKey");
        _ = PrintMembers(text);
        if (Sideways)
        {
            text.Append(", Sideways = True");
        }

        return RecordText.End(text, true);
    }
}
