using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.LineBreak;

// The space between Japanese and Latin text (design §4.14, "和文と欧文の間"; CSS Text 4 §8.4, text-autospace; Chromium's
// TextAutoSpace, text_auto_space.cc at 320d40ac): 1/8 em of the character before it, at each place where an ideograph and a Latin
// letter or digit meet, in runs whose leaf asks for it. The space goes into the advance of the last glyph before the place, as
// Chromium adds it, and the place is marked unsafe to break before, so that a line that ends there shapes its end again, without
// the space; a line that starts there has the space at the end of the line before.
internal sealed partial class ShapingResult
{
    // Made when a text first has a place: a field of a reference, not the arrays and their count, in every text leaf.
    private Spaces? _spaces;

    private enum AutoSpaceClass : byte
    {
        Other,
        Ideograph,
        LetterOrNumeral,
        Mark,
    }

    // Adds the spaces to the glyphs shaped and keeps their positions: a walk of the text, only when a run asks for them.
    private void AddAutoSpaces(ReadOnlySpan<char> text, bool asked)
    {
        if (_spaces is not null)
        {
            _spaces.Count = 0;
        }

        if (!asked)
        {
            return;
        }

        AutoSpaceClass before = AutoSpaceClass.Other;
        for (int i = 0; i < text.Length; )
        {
            int codePoint = UnicodeData.CodePointAt(text, i, out int length);
            AutoSpaceClass own = ClassOf(codePoint);
            if (own == AutoSpaceClass.Mark)
            {
                i += length;
                continue;
            }

            if (before != AutoSpaceClass.Other && own != AutoSpaceClass.Other && own != before)
            {
                AddAutoSpace(i);
            }

            before = own;
            i += length;
        }
    }

    // The space at a position where the classes change, on the last glyph before it: 1/8 of the size of the run before it. A place
    // inside one run takes it when the run asks; a place between two runs when either asks, so that a run of code, which does not,
    // takes it at its edges. A run drawn right to left takes none.
    private void AddAutoSpace(int position)
    {
        int run = RunAt(position - 1);
        int after = _runs[run].Start + _runs[run].Length > position ? run : run + 1;
        bool asks = _styles[run].AutoSpace || _styles[after].AutoSpace;
        int g = FirstGlyphAt(position) - 1;
        if (!asks || _runs[run].IsRightToLeft || _runs[after].IsRightToLeft || g < 0)
        {
            return;
        }

        float space = _styles[run].Size * _runs[run].Scale / 8;
        _glyphs[g] = _glyphs[g] with { Advance = _glyphs[g].Advance + space };

        // A line that ends here shapes its end again, without the space.
        if (_glyphAt[position] >= 0)
        {
            _unsafe[_glyphAt[position]] = true;
        }

        _spaces ??= new Spaces();
        _spaces.Add(position, space);
    }

    // The space before a position, which a line that ends there leaves out as it does its trailing spaces: 0 for a text without
    // one. Inlined, so that such a text tests one field.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float AutoSpaceAt(int position) => _spaces is { Count: > 0 } spaces ? spaces.Before(position) : 0;

    // The places of a text, in order, and their widths.
    private sealed class Spaces
    {
        private int[] _positions = new int[4];
        private float[] _widths = new float[4];

        public int Count { get; set; }

        public void Add(int position, float width)
        {
            if (Count == _positions.Length)
            {
                Array.Resize(ref _positions, 2 * Count);
                Array.Resize(ref _widths, 2 * Count);
            }

            _positions[Count] = position;
            _widths[Count++] = width;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public float Before(int position)
        {
            int found = Array.BinarySearch(_positions, 0, Count, position);
            return found >= 0 ? _widths[found] : 0;
        }
    }

    // CSS Text 4 §8.4.1: ideographs are the kana of U+3041 to U+30FF but their punctuation, the CJK strokes, the Katakana phonetic
    // extensions, and the characters of the Han script (Bopomofo, which ScriptRuns counts as Han, is not); letters and numerals are
    // the characters of L, M, and Nd whose East Asian width is not wide, full width, or half width (UAX #59, as Chromium takes it).
    private static AutoSpaceClass ClassOf(int codePoint)
    {
        if (codePoint < 0x80)
        {
            return char.IsAsciiLetterOrDigit((char)codePoint) ? AutoSpaceClass.LetterOrNumeral : AutoSpaceClass.Other;
        }

        if (!Rune.IsValid(codePoint))
        {
            return AutoSpaceClass.Other;
        }

        if (codePoint is >= 0x4E00 and <= 0x9FFF)
        {
            return AutoSpaceClass.Ideograph;
        }

        UnicodeCategory category = Rune.GetUnicodeCategory(new Rune(codePoint));
        if (codePoint is >= 0x3041 and <= 0x30FF)
        {
            return IsPunctuation(category) ? AutoSpaceClass.Other : AutoSpaceClass.Ideograph;
        }

        if (codePoint is >= 0x31C0 and <= 0x31FF)
        {
            return AutoSpaceClass.Ideograph;
        }

        bool bopomofo = codePoint is (>= 0x3100 and <= 0x312F) or (>= 0x31A0 and <= 0x31BF);
        if (!bopomofo && ScriptRuns.Of(codePoint) == ScriptRuns.Han)
        {
            return AutoSpaceClass.Ideograph;
        }

        switch (category)
        {
            case UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark:
                return AutoSpaceClass.Mark;
            case UnicodeCategory.UppercaseLetter
            or UnicodeCategory.LowercaseLetter
            or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter
            or UnicodeCategory.DecimalDigitNumber:
                return IsEastAsian(codePoint) ? AutoSpaceClass.Other : AutoSpaceClass.LetterOrNumeral;
            default:
                return AutoSpaceClass.Other;
        }
    }

    private static bool IsPunctuation(UnicodeCategory category) =>
        category
            is UnicodeCategory.ConnectorPunctuation
                or UnicodeCategory.DashPunctuation
                or UnicodeCategory.OpenPunctuation
                or UnicodeCategory.ClosePunctuation
                or UnicodeCategory.InitialQuotePunctuation
                or UnicodeCategory.FinalQuotePunctuation
                or UnicodeCategory.OtherPunctuation;

    // East Asian width W, F, or H: full-width letters and digits, half-width katakana, and Hangul are on neither side (design
    // §4.14, "和文と欧文の間"; UAX #59's Narrow, as Chromium takes it).
    private static bool IsEastAsian(int codePoint) => UnicodeData.IsEastAsian(UnicodeData.Properties(codePoint));
}
