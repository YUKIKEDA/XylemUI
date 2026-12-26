using XylemUI.Text.Unicode;

namespace XylemUI.Text.LineBreak;

// The trimming of the spaces of punctuation marks that follow each other (design §4.14, "詰める組"; Chromium's
// HanKerning::AppendFontFeatures, han_kerning.cc at 320d40ac, lines 224 to 330): the mark whose half space meets another mark's
// takes the font's halt feature, over its own code unit, in the same shaping call as its run.
internal sealed partial class ShapingResult
{
    private int[] _halt = [];
    private int _haltCount;
    private int[] _trimUnsafe = [];
    private int _trimUnsafeCount;
    private bool _hasPunctuationPair;

    // On the thread, not in each result: a field would add 8 bytes to every text leaf.
    [ThreadStatic]
    private static int _punctuationWalks;

    /// <summary>
    /// Gets the number of runs and line ends whose classes of punctuation the results of this thread have walked, for the tests of
    /// design §4.14, "費用". Only a walk gives the shaper halt ranges.
    /// </summary>
    internal static int PunctuationWalks => _punctuationWalks;

    // The code units of the part [start, end) of `text` that take halt, the neighbors read in [low, high), as positions in
    // `text`; empty when the run does not trim. With `note`, also keeps the position after each trimmed pair, before which a break
    // changes the shaping, for MarkTrimmedPairs.
    private ReadOnlySpan<int> TrimmedPunctuation(
        ReadOnlySpan<char> text,
        int start,
        int end,
        int low,
        int high,
        Font font,
        in RunStyle style,
        TextShaper shaper,
        bool note
    )
    {
        _haltCount = 0;
        if (!_hasPunctuationPair || !style.TrimPunctuation || end <= start || SetsTheSpacing(style.Features))
        {
            return default;
        }

        FontPunctuation punctuation = FontPunctuation.Of(font, style.Language, shaper);
        if (!punctuation.Trims)
        {
            return default;
        }

        _punctuationWalks++;
        PunctuationClass type = ClassAt(text, start, punctuation);
        if (start > low && Opens(type, ClassAt(text, start - 1, punctuation)))
        {
            Trim(start, start, note);
        }

        for (int i = start + 1; i < end; i++)
        {
            PunctuationClass last = type;
            type = ClassAt(text, i, punctuation);
            if (Closes(type, last))
            {
                Trim(i - 1, i, note);
            }
            else if (Opens(type, last))
            {
                Trim(i, i, note);
            }
        }

        if (end < high && Closes(ClassAt(text, end, punctuation), type))
        {
            Trim(end - 1, end, note);
        }

        return _halt.AsSpan(0, _haltCount);
    }

    // Marks the glyph at each position after a trimmed pair unsafe to break before (design §4.14, "行の端の整形し直しとの関係"), as
    // Chromium adds it to unsafe_to_break_before_: a line that breaks there shapes its end again without the other mark.
    private void MarkTrimmedPairs()
    {
        for (int i = 0; i < _trimUnsafeCount; i++)
        {
            int position = _trimUnsafe[i];
            if (position < Length && _glyphAt[position] >= 0)
            {
                _unsafe[_glyphAt[position]] = true;
            }
        }

        _trimUnsafeCount = 0;
    }

    private void Trim(int position, int pair, bool note)
    {
        if (_haltCount == 0 || _halt[_haltCount - 1] != position)
        {
            Grow(ref _halt, _haltCount + 1);
            _halt[_haltCount++] = position;
        }

        if (note)
        {
            Grow(ref _trimUnsafe, _trimUnsafeCount + 1);
            _trimUnsafe[_trimUnsafeCount++] = pair;
        }
    }

    private static PunctuationClass ClassAt(ReadOnlySpan<char> text, int position, FontPunctuation punctuation) =>
        punctuation.Resolve(UnicodeData.Punctuation(UnicodeData.Properties(text[position])));

    // An open mark after an open, a middle, a close, or a narrow open trims its left half (han_kerning.h lines 164 to 168).
    private static bool Opens(PunctuationClass type, PunctuationClass last) =>
        type == PunctuationClass.Open
        && last is PunctuationClass.Open or PunctuationClass.Middle or PunctuationClass.Close or PunctuationClass.OpenNarrow;

    // A close mark before a close, a middle, or a narrow close trims its right half (han_kerning.h lines 170 to 174).
    private static bool Closes(PunctuationClass type, PunctuationClass last) =>
        last == PunctuationClass.Close && type is PunctuationClass.Close or PunctuationClass.Middle or PunctuationClass.CloseNarrow;

    // Whether the app set a feature that changes the advances of the marks itself, which wins over the trimming (han_kerning.cc
    // lines 24 to 36).
    private static bool SetsTheSpacing(FontFeatures? features)
    {
        if (features is null)
        {
            return false;
        }

        foreach (FontFeature feature in features.Features)
        {
            if (feature.Value != 0 && IsSpacingFeature(feature.Tag))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSpacingFeature(uint tag) =>
        tag
            is 0x68616C74 // halt
                or 0x68776964 // hwid
                or 0x70616C74 // palt
                or 0x70776964 // pwid
                or 0x71776964 // qwid
                or 0x74776964 // twid
                or 0x76616C74 // valt
                or 0x7668616C // vhal
                or 0x7670616C; // vpal

    private static void Grow(ref int[] array, int length)
    {
        if (array.Length < length)
        {
            Array.Resize(ref array, Math.Max(length, array.Length * 2));
        }
    }
}
