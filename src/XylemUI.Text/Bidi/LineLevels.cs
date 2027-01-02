using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Bidi;

/// <summary>
/// The embedding levels the glyphs of one line are drawn at (design §4.2, "組む流れ"): that of their run, but the paragraph's for the
/// spaces at the line's end (rule L1), for the ellipsis of a trimmed line, and for the spaces next to it, which end the text on that
/// side.
/// </summary>
internal readonly ref struct LineLevels
{
    private readonly ShapingResult _result;
    private readonly byte _paragraph;
    private readonly int _spaces;
    private readonly int _end;
    private readonly int _hiddenStart;
    private readonly int _hiddenEnd;

    /// <summary>
    /// Initializes a new instance of the <see cref="LineLevels"/> struct.
    /// </summary>
    /// <param name="result">The text shaped.</param>
    /// <param name="trim">What the lines hid; nothing for a text that is not trimmed.</param>
    /// <param name="line">The line.</param>
    /// <param name="paragraph">The embedding level of its paragraph.</param>
    public LineLevels(ShapingResult result, scoped in TrimmedText trim, scoped in LineSpan line, byte paragraph)
    {
        _result = result;
        _paragraph = paragraph;
        ReadOnlySpan<char> text = result.Text;
        _end = line.End;
        _spaces = line.End;
        while (_spaces > line.Start && BidiParagraph.HangsAtLineEnd(text[_spaces - 1]))
        {
            _spaces--;
        }

        if (!trim.Trimmed)
        {
            return;
        }

        _hiddenStart = trim.HiddenStart;
        _hiddenEnd = trim.HiddenEnd;
        while (_hiddenStart > line.Start && BidiParagraph.HangsAtLineEnd(text[_hiddenStart - 1]))
        {
            _hiddenStart--;
        }

        while (_hiddenEnd < line.End && BidiParagraph.HangsAtLineEnd(text[_hiddenEnd]))
        {
            _hiddenEnd++;
        }
    }

    /// <summary>
    /// Gets a value indicating whether these are the levels of no line.
    /// </summary>
    public bool IsEmpty => _result is null;

    /// <summary>
    /// Returns the level a glyph of the line is drawn at.
    /// </summary>
    /// <param name="glyph">The glyph.</param>
    /// <returns>The level; an odd one is right to left.</returns>
    public byte LevelOf(in LaidGlyph glyph)
    {
        int cluster = glyph.Cluster;
        return IsOnParagraph(cluster) || _result.IsEllipsis(glyph) ? _paragraph : _result.Runs[glyph.Run].Level;
    }

    /// <summary>
    /// Returns the level a character of the line is drawn at.
    /// </summary>
    /// <param name="position">Where the character starts in the text.</param>
    /// <param name="run">The font run that holds it or one before that; moved on to the one that does.</param>
    /// <returns>The level; an odd one is right to left.</returns>
    public byte LevelAt(int position, ref int run)
    {
        ReadOnlySpan<FontRun> runs = _result.Runs;
        while (runs[run].Start + runs[run].Length <= position)
        {
            run++;
        }

        return IsOnParagraph(position) ? _paragraph : runs[run].Level;
    }

    /// <summary>
    /// Returns the font run that holds a character.
    /// </summary>
    /// <param name="position">Where the character starts in the text.</param>
    /// <returns>The run's index.</returns>
    public int RunAt(int position)
    {
        ReadOnlySpan<FontRun> runs = _result.Runs;
        int low = 0;
        int high = runs.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            (low, high) = runs[middle].Start <= position ? (middle, high) : (low, middle - 1);
        }

        return low;
    }

    private bool IsOnParagraph(int position) => (position >= _spaces && position < _end) || (position >= _hiddenStart && position < _hiddenEnd);
}
