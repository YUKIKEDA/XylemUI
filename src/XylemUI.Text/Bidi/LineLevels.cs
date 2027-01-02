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
    public LineLevels(ShapingResult result, in TrimmedText trim, in LineSpan line, byte paragraph)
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
    /// Returns the level a glyph of the line is drawn at.
    /// </summary>
    /// <param name="glyph">The glyph.</param>
    /// <returns>The level; an odd one is right to left.</returns>
    public byte LevelOf(in LaidGlyph glyph)
    {
        int cluster = glyph.Cluster;
        return (cluster >= _spaces && cluster < _end) || (cluster >= _hiddenStart && cluster < _hiddenEnd) || _result.IsEllipsis(glyph)
            ? _paragraph
            : _result.Runs[glyph.Run].Level;
    }
}
