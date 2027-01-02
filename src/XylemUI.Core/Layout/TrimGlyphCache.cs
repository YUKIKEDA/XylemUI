using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

/// <summary>
/// The ellipses and the spaces the trimmed lines of a tree draw (design §4.13, "Cache and cost"): each shaped once for a font, a
/// scale, and a style, and kept for the UI thread's text tools. The first of each allocates its entry; the rest allocate nothing.
/// </summary>
/// <remarks>
/// An entry holds the font its glyph is in, which the fallback may have chosen apart from the run's: the table is emptied when the
/// generation of fonts goes forward (a change of the OS's fonts, or a font registered), so that the glyphs are shaped again in the
/// fonts there are then and no entry keeps a font the change retired and closed (Issue #2107).
/// </remarks>
internal sealed class TrimGlyphCache : TrimGlyphs
{
    private const string EllipsisText = "\u2026";
    private const string SpaceText = " ";

    private readonly TextContext _context;
    private readonly Dictionary<(Font Font, float Scale, RunOrientation Orientation, RunStyle Style), TrimGlyph> _ellipses = [];
    private readonly Dictionary<(Font Font, float Scale, RunOrientation Orientation, RunStyle Style), TrimGlyph> _spaces = [];
    private int _generation = FontGeneration.Current;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrimGlyphCache"/> class.
    /// </summary>
    /// <param name="context">The text tools whose shaper and fonts it uses.</param>
    public TrimGlyphCache(TextContext context) => _context = context;

    /// <summary>
    /// Gets or sets the leaf whose text is trimmed now: its ranges give the font a run asked for, which an ellipsis missing from
    /// the run's font falls back from.
    /// </summary>
    public TextLeaf? Leaf { get; set; }

    /// <inheritdoc/>
    public override TrimGlyph Ellipsis(ShapingResult result, int run)
    {
        Follow();
        FontRun font = Turned(result.Runs[run]);
        RunStyle style = result.Styles[run];
        if (_ellipses.TryGetValue((font.Font, font.Scale, font.Orientation, style), out TrimGlyph glyph))
        {
            return glyph;
        }

        glyph = Shape(font, style, EllipsisText);
        if (glyph.GlyphId == 0)
        {
            // The run's font has no ellipsis: the fallback of the font the run asked for gives one (design §4.5), as for any other
            // character of the text.
            FontMatch match = FontFallback.ResolveWithFallback(_context.Fonts, EllipsisText, 0, style.Language, RequestAt(font.Start));
            if (match.Font is { } fallback && fallback != font.Font)
            {
                glyph = Shape(new FontRun(fallback, font.Start, font.Length, match.Scale) { Orientation = font.Orientation }, style, EllipsisText);
            }
        }

        _ellipses[(font.Font, font.Scale, font.Orientation, style)] = glyph;
        return glyph;
    }

    /// <inheritdoc/>
    public override TrimGlyph Space(ShapingResult result, int run)
    {
        Follow();
        FontRun font = Turned(result.Runs[run]);
        RunStyle style = result.Styles[run];
        if (!_spaces.TryGetValue((font.Font, font.Scale, font.Orientation, style), out TrimGlyph glyph))
        {
            glyph = Shape(font, style, SpaceText);
            _spaces[(font.Font, font.Scale, font.Orientation, style)] = glyph;
        }

        return glyph;
    }

    // The run the ellipsis or the space is shaped as. In a vertical text both lie on their side, whatever the run next to them does:
    // U+2026 and the space are of R (UAX #50), so that the dots go down the line's center.
    private static FontRun Turned(in FontRun run) =>
        run.Orientation == RunOrientation.Horizontal ? run : run with { Orientation = RunOrientation.Sideways };

    // The entries of an earlier generation of fonts dropped: one integer compared while the generation stays.
    private void Follow()
    {
        int generation = FontGeneration.Current;
        if (generation != _generation)
        {
            _generation = generation;
            _ellipses.Clear();
            _spaces.Clear();
        }
    }

    // One character shaped in a run's font and style, its advance with the style's letter spacing (design §4.8).
    private TrimGlyph Shape(in FontRun font, in RunStyle style, string character)
    {
        ReadOnlySpan<ShapedGlyph> shaped =
            font.Orientation == RunOrientation.Horizontal
                ? _context.Shaper.ShapeRange(font.Font, character, 0, character.Length, style.Language, style.Features)
                : _context.Shaper.ShapeInLine(
                    font.Font,
                    font.Orientation,
                    character,
                    0,
                    character.Length,
                    style.Language,
                    style.Features,
                    script: 0,
                    halt: default,
                    rightToLeft: false
                );
        float scale = style.Size * font.Scale / font.Font.UnitsPerEm;
        uint id = 0;
        float advance = 0;
        float x = 0;
        float y = 0;
        if (!shaped.IsEmpty)
        {
            id = shaped[0].GlyphId;
            x = shaped[0].XOffset * scale;
            y = shaped[0].YOffset * scale;
            foreach (ShapedGlyph glyph in shaped)
            {
                advance += glyph.XAdvance * scale;
            }
        }

        return new TrimGlyph(
            new FontRun(font.Font, 0, 0, font.Scale) { Orientation = font.Orientation },
            style,
            id,
            advance + style.LetterSpacing,
            x,
            y
        );
    }

    // The font the leaf asked for at a position: its range's, or its style's.
    private FontRequest RequestAt(int position)
    {
        TextLeaf leaf = Leaf!;
        if (leaf.Ranges is { } ranges)
        {
            foreach (LayoutRun range in ranges.Layout)
            {
                if (position >= range.Start && position < range.Start + range.Length)
                {
                    return range.Font ?? leaf.Style.Font;
                }
            }
        }

        return leaf.Style.Font;
    }
}
