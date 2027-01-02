using XylemUI.Text.Unicode;

namespace XylemUI.Text;

/// <summary>
/// Splits a font run of vertical text into its upright and sideways parts (design §4.16, "字の向き" and "整形"): an upright part
/// is shaped top to bottom and a sideways one as horizontal text and turned (<c>TextShaper.ShapeInLine</c>). A grapheme cluster takes the orientation of its first character.
/// </summary>
internal static class VerticalRuns
{
    /// <summary>
    /// Writes the parts of a font run into <paramref name="parts"/>, in the order of the text; two parts next to each other lie
    /// differently.
    /// </summary>
    /// <remarks>
    /// In <see cref="TextOrientation.Mixed"/>, a character of Tr stands when the font gives it a vertical form: when the glyph the
    /// part shaped top to bottom has for it is not the one the font's character map gives it (HarfBuzz's <c>vert</c>, or the
    /// Unicode vertical form it takes for a font without <c>vert</c>). Each upright part with such a character is shaped once for
    /// the test, whatever the number of its characters of Tr; a part without one is not (design §4.16, "費用").
    /// </remarks>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="start">The start of the run, at a grapheme cluster boundary.</param>
    /// <param name="end">The end of the run.</param>
    /// <param name="orientation">The orientation of the run's characters.</param>
    /// <param name="font">The run's font.</param>
    /// <param name="shaper">The shaper for the test of a character of Tr; its last result is replaced.</param>
    /// <param name="language">The run's language.</param>
    /// <param name="features">The run's OpenType features; <see langword="null"/> for the font's defaults.</param>
    /// <param name="parts">The parts, cleared first; the caller keeps it for the next run.</param>
    /// <param name="script">The run's script (<see cref="FontRun.Script"/>); 0 for the script of its first character that has one.</param>
    public static void Split(
        ReadOnlySpan<char> text,
        int start,
        int end,
        TextOrientation orientation,
        Font font,
        TextShaper shaper,
        TextLanguage language,
        FontFeatures? features,
        VerticalParts parts,
        uint script = 0
    )
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(parts);
        parts.Clear();
        if (orientation != TextOrientation.Mixed)
        {
            parts.Add(end, orientation == TextOrientation.Sideways);
            return;
        }

        for (int partStart = start; partStart < end; )
        {
            bool sideways = OrientationAt(text, partStart) == VerticalOrientation.R;
            bool turned = false;
            int partEnd = partStart;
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

            if (!sideways && turned)
            {
                AddUpright(text, partStart, partEnd, font, shaper, language, features, script, parts);
            }
            else
            {
                parts.Add(partEnd, sideways);
            }

            partStart = partEnd;
        }
    }

    // The parts of an upright part with a character of Tr, from one shaping top to bottom: a HarfBuzz cluster of one glyph, of a
    // character of Tr, whose glyph is the character map's lies on its side; every other cluster stands, a cluster shaped as more
    // than one glyph too. HarfBuzz gives the clusters of a part shaped top to bottom in the order of the text.
    private static void AddUpright(
        ReadOnlySpan<char> text,
        int start,
        int end,
        Font font,
        TextShaper shaper,
        TextLanguage language,
        FontFeatures? features,
        uint script,
        VerticalParts parts
    )
    {
        ReadOnlySpan<VerticalGlyph> glyphs = shaper.ShapeVertical(font, text, start, end - start, language, features, script);
        int g = 0;
        while (g < glyphs.Length)
        {
            int cluster = glyphs[g].Cluster;
            int next = g + 1;
            while (next < glyphs.Length && glyphs[next].Cluster == cluster)
            {
                next++;
            }

            bool fallsBack =
                next == g + 1
                && OrientationAt(text, cluster) == VerticalOrientation.Tr
                && font.TryGetGlyph(UnicodeData.CodePointAt(text, cluster, out _), out uint nominal)
                && nominal == glyphs[g].GlyphId;
            parts.Add(next < glyphs.Length ? glyphs[next].Cluster : end, fallsBack);
            g = next;
        }
    }

    private static VerticalOrientation OrientationAt(ReadOnlySpan<char> text, int position) =>
        VerticalOrientations.Of(UnicodeData.CodePointAt(text, position, out _));
}
