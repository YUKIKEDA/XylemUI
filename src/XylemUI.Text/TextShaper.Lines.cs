using System.Runtime.CompilerServices;
using XylemUI.Text.Interop;

namespace XylemUI.Text;

/// <content>
/// The runs of vertical text shaped in the coordinates of their line (design §4.16, "整形" and "行"), as the line breaking takes every
/// run: x along the line, downwards, and y across it from the line's center, to the right, where the top of a sideways glyph is.
/// </content>
public sealed unsafe partial class TextShaper
{
    private const uint Vmtx = ((uint)'v' << 24) | ((uint)'m' << 16) | ((uint)'t' << 8) | 'x';
    private const char IdeographicComma = '\u3001';
    private const char IdeographicFullStop = '\u3002';

    /// <summary>
    /// Shapes the part of <paramref name="text"/> from <paramref name="start"/>, of a run of vertical text: an upright one top to
    /// bottom with <c>vert</c>, and <c>vhal</c> for the trimmed punctuation, a sideways one as horizontal text with <c>vrtr</c> and
    /// <c>halt</c>, its baseline put where the middle of the font's ascent and descent is on the line's center (CSS Writing Modes 4
    /// §4.2, the <c>central</c> baseline). The text before and after the part is its context.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="orientation">How the part lies: <see cref="RunOrientation.Upright"/> or <see cref="RunOrientation.Sideways"/>.</param>
    /// <param name="text">The whole text, UTF-16.</param>
    /// <param name="start">The first code unit to shape.</param>
    /// <param name="length">The number of code units to shape.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="features">The OpenType features over the whole part; <see langword="null"/> for the font's defaults.</param>
    /// <param name="script">The script to shape the part in; 0 for the script of its first character that has one.</param>
    /// <param name="halt">The code units of <paramref name="text"/> whose space is trimmed (design §4.14).</param>
    /// <param name="rightToLeft">Whether a sideways part is shaped right to left, which then runs from the bottom up (design
    /// §4.2).</param>
    /// <returns>The glyphs in the order of the text, in font units: <see cref="ShapedGlyph.XAdvance"/> and
    /// <see cref="ShapedGlyph.XOffset"/> along the line, <see cref="ShapedGlyph.YOffset"/> across it. The span is valid until the
    /// next call.</returns>
    internal ReadOnlySpan<ShapedGlyph> ShapeInLine(
        Font font,
        RunOrientation orientation,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features,
        uint script,
        ReadOnlySpan<int> halt,
        bool rightToLeft
    )
    {
        int count = ShapeInLine(font, orientation, text, start, length, language, features, script, halt, rightToLeft, out _);
        return _glyphs.AsSpan(0, count);
    }

    /// <summary>
    /// Shapes as the other overload does, and writes whether a line break before each glyph's cluster changes the shaping around it,
    /// as <see cref="ShapeRange(Font, ReadOnlySpan{char}, int, int, TextLanguage, FontFeatures, uint, ref bool[], int, ReadOnlySpan{int}, bool)"/>
    /// does.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="orientation">How the part lies.</param>
    /// <param name="text">The whole text, UTF-16.</param>
    /// <param name="start">The first code unit to shape.</param>
    /// <param name="length">The number of code units to shape.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="features">The OpenType features over the whole part; <see langword="null"/> for the font's defaults.</param>
    /// <param name="script">The script to shape the part in; 0 for the script of its first character that has one.</param>
    /// <param name="unsafeToBreak">The caller's flags, which grow as needed.</param>
    /// <param name="at">The index of the flag of the first glyph.</param>
    /// <param name="halt">The code units of <paramref name="text"/> whose space is trimmed (design §4.14).</param>
    /// <param name="rightToLeft">Whether a sideways part is shaped right to left.</param>
    /// <returns>The glyphs, as the other overload gives them.</returns>
    internal ReadOnlySpan<ShapedGlyph> ShapeInLine(
        Font font,
        RunOrientation orientation,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features,
        uint script,
        ref bool[] unsafeToBreak,
        int at,
        ReadOnlySpan<int> halt,
        bool rightToLeft
    )
    {
        int count = ShapeInLine(font, orientation, text, start, length, language, features, script, halt, rightToLeft, out HarfBuzz.GlyphInfo* infos);
        bool turned = rightToLeft && orientation == RunOrientation.Sideways;
        WriteFlags(infos, count, turned, ref unsafeToBreak, at);
        return _glyphs.AsSpan(0, count);
    }

    private int ShapeInLine(
        Font font,
        RunOrientation orientation,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features,
        uint script,
        ReadOnlySpan<int> halt,
        bool rightToLeft,
        out HarfBuzz.GlyphInfo* infos
    )
    {
        if (orientation == RunOrientation.Sideways)
        {
            Part part = rightToLeft ? Part.SidewaysRightToLeft : Part.Sideways;
            int sideways = ShapeGlyphs(font, text, start, length, language, features, script, halt, part, out infos);
            int center = (font.Ascent - font.Descent) / 2;
            for (int i = 0; i < sideways; i++)
            {
                _glyphs[i] = _glyphs[i] with { YOffset = _glyphs[i].YOffset - center };
            }

            return sideways;
        }

        // Top to bottom, HarfBuzz gives the glyphs in the order of the text whatever the embedding level; a part of an odd level is
        // turned round with its line (TextOrder).
        VerticalShapes++;
        int count = ShapeGlyphs(font, text, start, length, language, features, script, halt, Part.TopToBottom, out infos);
        if (count > _glyphs.Length)
        {
            Grow(count);
        }

        for (int i = 0; i < count; i++)
        {
            VerticalGlyph glyph = _vertical[i];
            int along = -glyph.YOffset;
            int across = glyph.XOffset;
            if (text[glyph.Cluster] is IdeographicComma or IdeographicFullStop && IsHorizontalForm(font, text[glyph.Cluster], glyph.GlyphId))
            {
                // The mark of a font without a vertical form of it is in the lower left of its cell, and goes half an em to the
                // right and up, to the upper right (design §4.16, "vert の無い書体の約物").
                along = (HasVerticalMetrics(font) ? along : font.Ascent) - (font.UnitsPerEm / 2);
                across += font.UnitsPerEm / 2;
            }

            _glyphs[i] = new ShapedGlyph(glyph.GlyphId, glyph.Cluster, glyph.Advance, along, across);
        }

        return count;
    }

    private static bool IsHorizontalForm(Font font, char mark, uint glyph) => font.TryGetGlyph(mark, out uint nominal) && nominal == glyph;

    // Without vmtx, HarfBuzz puts a glyph's box in the middle of its advance, so that a mark's place in its cell is lost: its baseline
    // goes where the text's is then, the ascent below the top of the advance (the ascent and the descent).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasVerticalMetrics(Font font)
    {
        nint table = HarfBuzz.FaceReferenceTable(font.HarfBuzzFace, Vmtx);
        uint length;
        _ = HarfBuzz.BlobGetData(table, &length);
        HarfBuzz.BlobDestroy(table);
        return length > 0;
    }

    // Whether a line break before each glyph changes the shaping, from HarfBuzz's flags, into the caller's array from `at`; the
    // glyphs of a part shaped right to left are in the reverse order of HarfBuzz's.
    private static void WriteFlags(HarfBuzz.GlyphInfo* infos, int count, bool reversed, ref bool[] unsafeToBreak, int at)
    {
        if (at + count > unsafeToBreak.Length)
        {
            Array.Resize(ref unsafeToBreak, Math.Max(at + count, unsafeToBreak.Length * 2));
        }

        for (int i = 0; i < count; i++)
        {
            unsafeToBreak[at + i] = (infos[reversed ? count - 1 - i : i].Mask & HarfBuzz.GlyphFlagUnsafeToBreak) != 0;
        }
    }
}
