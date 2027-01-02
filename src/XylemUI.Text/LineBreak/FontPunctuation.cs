using XylemUI.Text.Interop;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.LineBreak;

/// <summary>
/// What a font gives the trimming of the spaces of punctuation (design §4.14, "字の種類" and "halt を持たない書体"): whether it trims
/// with the OpenType <c>halt</c> feature at all, and the classes of the dots, the colons, and the quotes, which its glyphs decide.
/// The upright runs of vertical text (design §4.16, "整形") have a record of their own, with <c>vhal</c> and the glyphs' boxes along the
/// line. Read once for each font and language, as Chromium's <c>HanKerning::FontData</c> (han_kerning.cc at 320d40ac, lines 401 to 532).
/// </summary>
internal sealed class FontPunctuation
{
    private const uint Vhal = ((uint)'v' << 24) | ((uint)'h' << 16) | ((uint)'a' << 8) | 'l';
    private const uint Halt = ((uint)'h' << 24) | ((uint)'a' << 16) | ((uint)'l' << 8) | 't';

    // The characters whose class the font decides, in Chromium's order: the dots, the colon, the semicolon, and the quotes.
    private const string Decided = "\u3001\u3002\uFF0C\uFF0E\uFF1A\uFF1B\u201C\u2018\u201D\u2019";
    private const int Dots = 4;
    private const int ColonAt = 4;
    private const int SemicolonAt = 5;
    private const int QuotesAt = 6;

    private readonly PunctuationClass _dot;
    private readonly PunctuationClass _colon;
    private readonly PunctuationClass _semicolon;
    private readonly bool _fullWidthQuotes;
    private readonly RunOrientation _orientation;

    // The close marks whose halved advance was read (design §4.14, "行の終わり"), what halt takes off the advance of each, and how
    // far it moves the glyph, in font units.
    private char[] _halved = [];
    private int[] _savings = [];
    private int[] _shifts = [];
    private int _halvedCount;

    private FontPunctuation(
        TextLanguage language,
        RunOrientation orientation,
        bool trims,
        PunctuationClass dot,
        PunctuationClass colon,
        PunctuationClass semicolon,
        bool fullWidthQuotes
    )
    {
        Language = language;
        _orientation = orientation;
        Trims = trims;
        _dot = dot;
        _colon = colon;
        _semicolon = semicolon;
        _fullWidthQuotes = fullWidthQuotes;
    }

    /// <summary>
    /// Gets the language the classes were read for: a language can give a character another glyph (<c>locl</c>).
    /// </summary>
    public TextLanguage Language { get; }

    /// <summary>
    /// Gets a value indicating whether the font trims: it has <c>halt</c>, it is not Yu Gothic UI, and it has one glyph for each character whose class
    /// it decides.
    /// </summary>
    public bool Trims { get; }

    /// <summary>
    /// Returns the class of a character in this font: the class of the table, or for a dot, a colon, or a quote, the one the
    /// font's glyph gives.
    /// </summary>
    /// <param name="table">The class of the table (<see cref="UnicodeData.Punctuation"/>).</param>
    /// <returns>The class, one of <see cref="PunctuationClass.Other"/> to <see cref="PunctuationClass.CloseNarrow"/>.</returns>
    public PunctuationClass Resolve(PunctuationClass table) =>
        table switch
        {
            PunctuationClass.Dot => _dot,
            PunctuationClass.Colon => _colon,
            PunctuationClass.Semicolon => _semicolon,
            PunctuationClass.OpenQuote => _fullWidthQuotes ? PunctuationClass.Open : PunctuationClass.OpenNarrow,
            PunctuationClass.CloseQuote => _fullWidthQuotes ? PunctuationClass.Close : PunctuationClass.CloseNarrow,
            _ => table,
        };

    /// <summary>
    /// Returns the font's punctuation for a language, reading it the first time and again when the language changes.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="shaper">The shaper, of this thread, which shapes the characters whose class the font decides.</param>
    /// <param name="orientation">How the run lies. A sideways one is shaped as horizontal text is, and has its punctuation.</param>
    /// <returns>The punctuation.</returns>
    public static FontPunctuation Of(Font font, TextLanguage language, TextShaper shaper, RunOrientation orientation = RunOrientation.Horizontal)
    {
        bool upright = orientation == RunOrientation.Upright;
        FontPunctuation? kept = upright ? font.UprightPunctuation : font.Punctuation;
        if (kept is not null && kept.Language.Handle == language.Handle)
        {
            return kept;
        }

        FontPunctuation read = Read(font, language, shaper, upright ? RunOrientation.Upright : RunOrientation.Horizontal);
        if (upright)
        {
            font.UprightPunctuation = read;
        }
        else
        {
            font.Punctuation = read;
        }

        return read;
    }

    private static unsafe FontPunctuation Read(Font font, TextLanguage language, TextShaper shaper, RunOrientation orientation)
    {
        // Chromium leaves Yu Gothic UI out for its glyphs (crbug.com/331123676); its version of Windows 11 has no halt anyway.
        bool upright = orientation == RunOrientation.Upright;
        if (!HasFeature(font.HarfBuzzFace, upright ? Vhal : Halt) || font.FamilyName.StartsWith("Yu Gothic UI", StringComparison.Ordinal))
        {
            return With(language, orientation);
        }

        // Shaped, not looked up in the character map: a feature such as locl can give the character another glyph.
        ReadOnlySpan<ShapedGlyph> glyphs = Shape(font, Decided, language, default, shaper, orientation);
        if (glyphs.Length != Decided.Length)
        {
            return With(language, orientation);
        }

        Span<int> advances = stackalloc int[Decided.Length];
        Span<int> lefts = stackalloc int[Decided.Length];
        Span<int> rights = stackalloc int[Decided.Length];
        nint harfBuzzFont = font.HarfBuzzFont;
        for (int i = 0; i < glyphs.Length; i++)
        {
            ShapedGlyph glyph = glyphs[i];
            if (glyph.Cluster != i)
            {
                return With(language, orientation);
            }

            HarfBuzz.GlyphExtents extents;
            if (glyph.GlyphId == 0 || HarfBuzz.FontGetGlyphExtents(harfBuzzFont, glyph.GlyphId, &extents) == 0)
            {
                advances[i] = 0;
                continue;
            }

            advances[i] = glyph.XAdvance;

            // Along the line: from the left of the box to its right, or for an upright glyph from its top to its bottom (HarfBuzz's
            // height is negative downwards).
            lefts[i] = glyph.XOffset + (upright ? -extents.YBearing : extents.XBearing);
            rights[i] = lefts[i] + (upright ? -extents.Height : extents.Width);
        }

        PunctuationClass dot = ClassOf(advances, lefts, rights, 0, Dots);
        PunctuationClass colon = ClassOf(advances, lefts, rights, ColonAt, 1);
        PunctuationClass semicolon = ClassOf(advances, lefts, rights, SemicolonAt, 1);
        bool fullWidthQuotes =
            ClassOf(advances, lefts, rights, QuotesAt, 2) == PunctuationClass.Open
            && ClassOf(advances, lefts, rights, QuotesAt + 2, 2) == PunctuationClass.Close;
        return new FontPunctuation(language, orientation, true, dot, colon, semicolon, fullWidthQuotes);
    }

    /// <summary>
    /// Returns what <c>halt</c> does to a close mark alone, in font units: the half of its advance a line's last mark gives up so
    /// that the line fits (design §4.14, "行の終わり"), and how far it moves the glyph. Shaped once for each mark, without and with
    /// <c>halt</c>, and kept. <c>halt</c> is a single adjustment of the one glyph, so the mark halved in a line changes by the same.
    /// </summary>
    /// <param name="font">The font the classes were read for.</param>
    /// <param name="mark">The close mark.</param>
    /// <param name="shaper">The shaper, of this thread.</param>
    /// <returns>The saving, 0 when the mark is not one glyph or <c>halt</c> does not narrow it, and the change of the glyph's x
    /// offset.</returns>
    public (int Saving, int Shift) HaltOf(Font font, char mark, TextShaper shaper)
    {
        for (int i = 0; i < _halvedCount; i++)
        {
            if (_halved[i] == mark)
            {
                return (_savings[i], _shifts[i]);
            }
        }

        ReadOnlySpan<char> text = [mark];
        ReadOnlySpan<ShapedGlyph> full = Shape(font, text, Language, default, shaper, _orientation);
        int saving = 0;
        int shift = 0;
        if (full.Length == 1)
        {
            (int advance, int offset) = (full[0].XAdvance, full[0].XOffset);
            ReadOnlySpan<ShapedGlyph> halved = Shape(font, text, Language, [0], shaper, _orientation);
            if (halved.Length == 1 && advance > halved[0].XAdvance)
            {
                (saving, shift) = (advance - halved[0].XAdvance, halved[0].XOffset - offset);
            }
        }

        if (_halvedCount == _halved.Length)
        {
            Array.Resize(ref _halved, Math.Max(4, _halvedCount * 2));
            Array.Resize(ref _savings, _halved.Length);
            Array.Resize(ref _shifts, _halved.Length);
        }

        _halved[_halvedCount] = mark;
        _savings[_halvedCount] = saving;
        _shifts[_halvedCount++] = shift;
        return (saving, shift);
    }

    private static ReadOnlySpan<ShapedGlyph> Shape(
        Font font,
        ReadOnlySpan<char> text,
        TextLanguage language,
        ReadOnlySpan<int> halt,
        TextShaper shaper,
        RunOrientation orientation
    ) =>
        orientation == RunOrientation.Upright
            ? shaper.ShapeInLine(font, orientation, text, 0, text.Length, language, null, 0, halt, rightToLeft: false)
            : shaper.ShapeRange(font, text, 0, text.Length, language, null, halt: halt);

    private static FontPunctuation With(TextLanguage language, RunOrientation orientation) =>
        new(language, orientation, false, PunctuationClass.Other, PunctuationClass.Other, PunctuationClass.Other, false);

    // The class of a group of glyphs from their ink boxes (han_kerning.cc lines 48 to 137): all in the left half of the first's
    // advance is a close, all in the right half an open, all in the middle half no wider than half a middle. Glyphs of other
    // advances or classes, or a group with no glyph, are other. A glyph the font lacks (advance 0 here) is skipped.
    private static PunctuationClass ClassOf(ReadOnlySpan<int> advances, ReadOnlySpan<int> lefts, ReadOnlySpan<int> rights, int start, int count)
    {
        int first = -1;
        PunctuationClass found = PunctuationClass.Other;
        for (int i = start; i < start + count; i++)
        {
            if (advances[i] == 0)
            {
                continue;
            }

            if (first < 0)
            {
                first = i;
            }
            else if (advances[i] != advances[first])
            {
                return PunctuationClass.Other;
            }

            PunctuationClass own = FromBounds(advances[first] / 2f, lefts[i], rights[i]);
            if (i != first && own != found)
            {
                return PunctuationClass.Other;
            }

            found = own;
        }

        return found;
    }

    private static PunctuationClass FromBounds(float half, int left, int right) =>
        right <= half ? PunctuationClass.Close
        : left >= half ? PunctuationClass.Open
        : right - left <= half && left >= half / 2 ? PunctuationClass.Middle
        : PunctuationClass.Other;

    private static unsafe bool HasFeature(nint face, uint feature)
    {
        Span<uint> tags = stackalloc uint[32];
        uint offset = 0;
        while (true)
        {
            uint count = (uint)tags.Length;
            uint total;
            fixed (uint* pinned = tags)
            {
                total = HarfBuzz.OtLayoutTableGetFeatureTags(face, HarfBuzz.TagGpos, offset, &count, pinned);
            }

            if (tags[..(int)count].Contains(feature))
            {
                return true;
            }

            offset += count;
            if (count == 0 || offset >= total)
            {
                return false;
            }
        }
    }
}
