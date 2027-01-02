using XylemUI.Text.Unicode;

namespace XylemUI.Text;

/// <summary>
/// Splits a font run of vertical text into its upright and sideways parts (design §4.16, "字の向き" and "整形"): an upright part
/// is shaped top to bottom (<see cref="TextShaper.ShapeVertical"/>), a sideways one as horizontal text and turned
/// (<see cref="TextShaper.ShapeSideways"/>). A grapheme cluster takes the orientation of its first character.
/// </summary>
internal static class VerticalRuns
{
    /// <summary>
    /// Returns the end of the part that starts at <paramref name="start"/>: the grapheme clusters after it of the same
    /// orientation, up to <paramref name="end"/>.
    /// </summary>
    /// <remarks>
    /// In <see cref="TextOrientation.Mixed"/>, a character of Tr stands when the font gives it a vertical form: when the glyph the
    /// part shaped top to bottom has for it is not the one the font's character map gives it (HarfBuzz's <c>vert</c>, or the
    /// Unicode vertical form it takes for a font without <c>vert</c>). An upright part with such a character is shaped once for the
    /// test; a part without one is not.
    /// </remarks>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="start">The start of the part, at a grapheme cluster boundary.</param>
    /// <param name="end">The end of the font run.</param>
    /// <param name="orientation">The orientation of the run's characters.</param>
    /// <param name="font">The run's font.</param>
    /// <param name="shaper">The shaper for the test of a character of Tr; its last result is replaced.</param>
    /// <param name="language">The run's language.</param>
    /// <param name="features">The run's OpenType features; <see langword="null"/> for the font's defaults.</param>
    /// <param name="sideways">Whether the part lies on its side.</param>
    /// <returns>The end of the part.</returns>
    public static int Next(
        ReadOnlySpan<char> text,
        int start,
        int end,
        TextOrientation orientation,
        Font font,
        TextShaper shaper,
        TextLanguage language,
        FontFeatures? features,
        out bool sideways
    )
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(shaper);
        if (orientation != TextOrientation.Mixed)
        {
            sideways = orientation == TextOrientation.Sideways;
            return end;
        }

        VerticalOrientation first = OrientationAt(text, start);
        sideways = first == VerticalOrientation.R;
        bool turned = false;
        int partEnd = start;
        while (partEnd < end)
        {
            VerticalOrientation own = OrientationAt(text, partEnd);
            if ((own == VerticalOrientation.R) != sideways)
            {
                break;
            }

            turned |= own == VerticalOrientation.Tr;
            partEnd = Math.Min(end, Graphemes.NextBoundary(text, partEnd));
        }

        return !sideways && turned ? UprightEnd(text, start, partEnd, font, shaper, language, features, ref sideways) : partEnd;
    }

    // The end of an upright part with a character of Tr: the first such character without a vertical form ends it, or, when it
    // is the part's first, is a sideways part of its own with the characters of Tr without one right after it. A cluster shaped
    // as more than one glyph keeps its orientation.
    private static int UprightEnd(
        ReadOnlySpan<char> text,
        int start,
        int end,
        Font font,
        TextShaper shaper,
        TextLanguage language,
        FontFeatures? features,
        ref bool sideways
    )
    {
        ReadOnlySpan<VerticalGlyph> glyphs = shaper.ShapeVertical(font, text, start, end - start, language, features);
        int turnedEnd = start;
        for (int g = 0; g < glyphs.Length; g++)
        {
            int cluster = glyphs[g].Cluster;
            if ((g > 0 && glyphs[g - 1].Cluster == cluster) || cluster < turnedEnd)
            {
                continue;
            }

            bool single = g + 1 == glyphs.Length || glyphs[g + 1].Cluster != cluster;
            bool fallsBack =
                single
                && OrientationAt(text, cluster) == VerticalOrientation.Tr
                && font.TryGetGlyph(UnicodeData.CodePointAt(text, cluster, out _), out uint nominal)
                && nominal == glyphs[g].GlyphId;
            if (turnedEnd == start)
            {
                if (!fallsBack)
                {
                    continue;
                }

                if (cluster > start)
                {
                    return cluster;
                }

                sideways = true;
            }
            else if (!fallsBack || cluster != turnedEnd)
            {
                break;
            }

            turnedEnd = Math.Min(end, Graphemes.NextBoundary(text, cluster));
        }

        return turnedEnd > start ? turnedEnd : end;
    }

    private static VerticalOrientation OrientationAt(ReadOnlySpan<char> text, int position) =>
        VerticalOrientations.Of(UnicodeData.CodePointAt(text, position, out _));
}
