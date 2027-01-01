using XylemUI.RecordTextSwitches.Text;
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

    // The close marks at the end of a piece that halt can halve when the line does not fit otherwise (design §4.14, "行の終わり"),
    // in the order of the text, with the width each gives up.
    private EndMark[] _endMarks = [];
    private int _endMarkCount;

    // The code units of the part [start, end) of `text` that take halt, the neighbors read in [low, high), as positions in
    // `text`; empty when the run does not trim. With `note`, also keeps the position after each trimmed pair, before which a break
    // changes the shaping, for MarkTrimmedPairs. `haltAt`, when in the part, also takes halt: a line's last close mark, halved.
    private ReadOnlySpan<int> TrimmedPunctuation(
        ReadOnlySpan<char> text,
        int start,
        int end,
        int low,
        int high,
        Font font,
        in RunStyle style,
        TextShaper shaper,
        bool note,
        int haltAt = -1
    )
    {
        _haltCount = 0;
        if (!style.TrimPunctuation || end <= start || SetsTheSpacing(style.Features))
        {
            return default;
        }

        bool halved = haltAt >= start && haltAt < end;
        if (!_hasPunctuationPair)
        {
            // No pair to walk for; a halved line end is a mark FindEndMarks found in a font that trims.
            if (halved)
            {
                Trim(haltAt, haltAt, false);
            }

            return _halt.AsSpan(0, _haltCount);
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

        if (halved)
        {
            Trim(haltAt, haltAt, false);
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

    // Finds the close marks at the end of a piece that halt can halve (design §4.14, "行の終わり"): a mark of the close class just
    // before a break opportunity, or before a hard break and the opportunity after it, one glyph, not trimmed already, in a run that
    // trims; each with the width halt takes off it.
    private void FindEndMarks(TextShaper shaper, ReadOnlySpan<int> closeMarks)
    {
        _endMarkCount = 0;
        int k = 0;
        foreach (int mark in closeMarks)
        {
            // Only a mark before a break opportunity may be halved: both lists are in order, so one walk over each.
            while (k < _breakCount && _breaks[k].Position <= mark)
            {
                k++;
            }

            int end = mark + 1;
            bool hardBreak = end < Length && IsHardBreak(_text[end]);
            if (hardBreak)
            {
                end += _text[end] == '\r' && end + 1 < Length && _text[end + 1] == '\n' ? 2 : 1;
            }

            if (k == _breakCount || _breaks[k].Position != end || mark >= Length)
            {
                continue;
            }

            int glyph = _glyphAt[mark];
            if (glyph < 0 || (glyph + 1 < _glyphCount && _glyphs[glyph + 1].Cluster == mark) || (!hardBreak && end < Length && _glyphAt[end] < 0))
            {
                continue;
            }

            int run = _glyphs[glyph].Run;
            RunStyle style = _styles[run];
            Font font = _runs[run].Font;
            if (!style.TrimPunctuation || SetsTheSpacing(style.Features))
            {
                continue;
            }

            FontPunctuation punctuation = FontPunctuation.Of(font, style.Language, shaper);
            if (!punctuation.Trims || ClassAt(_text, mark, punctuation) != PunctuationClass.Close)
            {
                continue;
            }

            // A mark trimmed by the one after it is half already.
            if (mark + 1 < Length && Closes(ClassAt(_text, mark + 1, punctuation), PunctuationClass.Close))
            {
                continue;
            }

            (int saving, int shift) = punctuation.HaltOf(font, _text[mark], shaper);
            if (saving > 0)
            {
                Grow(ref _endMarks, _endMarkCount + 1);
                _endMarks[_endMarkCount++] = new EndMark(end, mark, saving * _scales[run], shift * _scales[run]);
            }
        }
    }

    // The width the close mark before a break opportunity gives up when halved at a line's end; 0 when there is none.
    private float EndSaving(int position)
    {
        int at = EndMarkAt(position);
        return at < 0 ? 0 : _endMarks[at].Saving;
    }

    // The index in _endMarks of the close mark before a break opportunity; -1 when there is none.
    private int EndMarkAt(int position)
    {
        int low = 0;
        int high = _endMarkCount - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            int at = _endMarks[middle].Position;
            if (at == position)
            {
                return middle;
            }

            if (at < position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return -1;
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

    private static void Grow<T>(ref T[] array, int length)
    {
        if (array.Length < length)
        {
            Array.Resize(ref array, Math.Max(length, array.Length * 2));
        }
    }

    // A close mark at the end of a piece: the break opportunity after it (after a hard break that follows it), its position, the
    // width halt takes off it, and how far halt moves its glyph.
    private readonly record struct EndMark(int Position, int Mark, float Saving, float Shift)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "EndMark";
            }

            var text = RecordText.Begin("EndMark");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
