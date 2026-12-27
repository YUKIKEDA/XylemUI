using System.Buffers;
using System.Runtime.InteropServices;
using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Bidi;

/// <summary>
/// The order of a text with parts that run right to left (design §4.2, "組む流れ"): the direction of its paragraphs, its font runs cut
/// where the embedding level changes, and the glyphs of its lines in the order they are drawn. Reused by one thread for every text: a
/// steady state allocates nothing.
/// </summary>
internal sealed class TextOrder
{
    private const byte RightToLeftParagraph = 0x80;

    // The characters of the class B, which end a paragraph (rule P1).
    private static readonly SearchValues<char> Separators = SearchValues.Create("\n\r\u001C\u001D\u001E\u0085\u2029");
    private readonly BidiParagraph _paragraph = new();
    private byte[] _levels = [];
    private BidiRun[] _runs = [];
    private LaidGlyph[] _glyphs = [];

    /// <summary>
    /// Cuts the font runs of a text where the embedding level changes, and gives each run its level and its paragraph's. Nothing is
    /// done for a text that runs left to right as a whole, as most do.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="rightToLeft">Whether a paragraph that has no direction of its own runs right to left.</param>
    /// <param name="fromContent">Whether a paragraph takes the direction of its first strong character (rules P2 and P3).</param>
    /// <param name="joined">Whether the paragraphs are shown on one line, as one paragraph with the first one's direction (design
    /// §4.13).</param>
    /// <param name="runs">The font runs, which cover the text; cut in place.</param>
    /// <param name="styles">What each run is shaped with; cut as the runs are.</param>
    public void Cut(ReadOnlySpan<char> text, bool rightToLeft, bool fromContent, bool joined, List<FontRun> runs, List<RunStyle> styles)
    {
        if (!text.IsEmpty && (rightToLeft || BidiParagraph.CanTurn(text)))
        {
            CutTurned(text, rightToLeft, fromContent, joined, runs, styles);
        }
    }

    /// <summary>
    /// Puts the glyphs of each line in the order they are drawn, from left to right (rules L1 and L2). A line is given once, with its
    /// glyphs in the order of the text, after its gaps were widened.
    /// </summary>
    /// <param name="result">The text shaped, with runs <see cref="Cut"/> gave.</param>
    /// <param name="trim">What the lines hid; nothing for a text that is not trimmed.</param>
    /// <param name="lines">Its lines laid out.</param>
    public void Order(ShapingResult result, in TrimmedText trim, LineLayoutResult lines)
    {
        // Apart from the work: every layout of a text comes here, and the work's method clears its large frame before its first line.
        if (result.IsBidi)
        {
            OrderLines(result, trim, lines);
        }
    }

    private static ReadOnlySpan<char> FirstParagraph(ReadOnlySpan<char> text) => text.IndexOfAny(Separators) is int end and >= 0 ? text[..end] : text;

    private void CutTurned(ReadOnlySpan<char> text, bool rightToLeft, bool fromContent, bool joined, List<FontRun> runs, List<RunStyle> styles)
    {
        if (_levels.Length < text.Length)
        {
            _levels = new byte[Math.Max(text.Length, _levels.Length * 2)];
        }

        for (int start = 0; start < text.Length; )
        {
            int separator = joined ? -1 : text[start..].IndexOfAny(Separators);
            int end = separator < 0 ? text.Length : start + separator + 1;
            if (end < text.Length && text[end - 1] == '\r' && text[end] == '\n')
            {
                end++;
            }

            ReadOnlySpan<char> paragraph = text[start..end];
            int strong = !fromContent ? -1 : BidiParagraph.FirstStrong(joined ? FirstParagraph(paragraph) : paragraph);
            int level = strong >= 0 ? strong : (rightToLeft ? 1 : 0);
            _paragraph.Resolve(paragraph, level, joined);
            Span<byte> levels = _levels.AsSpan(start, paragraph.Length);
            _paragraph.Levels.CopyTo(levels);
            if (level != 0)
            {
                foreach (ref byte value in levels)
                {
                    value |= RightToLeftParagraph;
                }
            }

            start = end;
        }

        CutRuns(_levels.AsSpan(0, text.Length), runs, styles);
    }

    private void OrderLines(ShapingResult result, in TrimmedText trim, LineLayoutResult lines)
    {
        for (int i = 0; i < lines.Lines.Length; i++)
        {
            LineSpan span = lines.Lines[i].Span;
            byte paragraph = result.ParagraphLevelAt(span.Start);
            var levels = new LineLevels(result, trim, span, paragraph);
            int count = Group(levels, lines.Glyphs.Slice(lines.Lines[i].GlyphStart, lines.Lines[i].GlyphCount), out byte highest, out byte lowestOdd);
            bool turned = lowestOdd <= highest;
            Span<LaidGlyph> glyphs = lines.Order(i, paragraph != 0, turned);
            if (!turned)
            {
                continue;
            }

            if (_glyphs.Length < glyphs.Length)
            {
                _glyphs = new LaidGlyph[Math.Max(glyphs.Length, _glyphs.Length * 2)];
            }

            glyphs.CopyTo(_glyphs);
            Span<BidiRun> runs = _runs.AsSpan(0, count);
            BidiParagraph.Reorder(runs, highest, lowestOdd);
            int at = 0;
            foreach (BidiRun run in runs)
            {
                Span<LaidGlyph> to = glyphs.Slice(at, run.Length);
                _glyphs.AsSpan(run.Start, run.Length).CopyTo(to);
                if ((run.Level & 1) != 0)
                {
                    to.Reverse();
                }

                at += run.Length;
            }
        }
    }

    // The glyphs of a line, in the order of the text, by the level they are drawn at.
    private int Group(in LineLevels levels, ReadOnlySpan<LaidGlyph> glyphs, out byte highest, out byte lowestOdd)
    {
        highest = 0;
        lowestOdd = byte.MaxValue;
        int count = 0;
        for (int g = 0; g < glyphs.Length; g++)
        {
            byte level = levels.LevelOf(glyphs[g]);
            if (count > 0 && _runs[count - 1].Level == level)
            {
                _runs[count - 1] = _runs[count - 1] with { Length = _runs[count - 1].Length + 1 };
                continue;
            }

            if (count == _runs.Length)
            {
                Array.Resize(ref _runs, Math.Max(8, count * 2));
            }

            _runs[count++] = new BidiRun(g, 1, level);
            highest = Math.Max(highest, level);
            if ((level & 1) != 0)
            {
                lowestOdd = Math.Min(lowestOdd, level);
            }
        }

        return count;
    }

    // From the end, so that each run is read before a run is written over it.
    private static void CutRuns(ReadOnlySpan<byte> levels, List<FontRun> runs, List<RunStyle> styles)
    {
        int count = runs.Count;
        foreach (FontRun run in runs)
        {
            ReadOnlySpan<byte> own = levels.Slice(run.Start, run.Length);
            for (int i = 1; i < own.Length; i++)
            {
                count += own[i] != own[i - 1] ? 1 : 0;
            }
        }

        int from = runs.Count - 1;
        int to = count - 1;
        CollectionsMarshal.SetCount(runs, count);
        CollectionsMarshal.SetCount(styles, count);
        for (; from >= 0; from--)
        {
            FontRun run = runs[from];
            RunStyle style = styles[from];
            for (int end = run.Start + run.Length; end > run.Start; )
            {
                byte level = levels[end - 1];
                int start = end - 1;
                while (start > run.Start && levels[start - 1] == level)
                {
                    start--;
                }

                runs[to] = run with { Start = start, Length = end - start, Bidi = level };
                styles[to] = style;
                to--;
                end = start;
            }
        }
    }
}
