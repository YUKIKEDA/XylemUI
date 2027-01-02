using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text.LineBreak;

/// <summary>
/// A glyph of shaped text, in logical pixels: the shaped glyph's values times the size of its font run over the font's units.
/// </summary>
/// <param name="GlyphId">The glyph in its run's font.</param>
/// <param name="Cluster">The UTF-16 offset in the text of the first code unit of the glyph's cluster.</param>
/// <param name="Advance">How far the pen moves after the glyph.</param>
/// <param name="OffsetX">The horizontal shift of the glyph from the pen.</param>
/// <param name="OffsetY">The vertical shift of the glyph from the pen, up positive.</param>
/// <param name="Run">The font run the glyph was shaped with (its index in <see cref="ShapingResult"/>).</param>
internal readonly record struct LaidGlyph(uint GlyphId, int Cluster, float Advance, float OffsetX, float OffsetY, int Run)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LaidGlyph";
        }

        var text = RecordText.Begin("LaidGlyph");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// The glyph of the room an inline object takes (design §4.8): no font has it (OpenType counts glyphs in 16 bits), its advance
    /// is the object's width, and no glyph is drawn for it.
    /// </summary>
    public const uint Placeholder = uint.MaxValue;

    /// <summary>
    /// Gets a value indicating whether the glyph is the room of an inline object.
    /// </summary>
    public bool IsPlaceholder => GlyphId == Placeholder;
}

/// <summary>
/// One line of a text: where it starts and ends, and how it ends.
/// </summary>
/// <param name="Start">The first code unit of the line.</param>
/// <param name="End">The code unit after the line's last one; the next line starts here.</param>
/// <param name="Hyphenated">Whether the line ends at a soft hyphen, drawn as a hyphen.</param>
/// <param name="Mandatory">Whether the line ends at a hard line break or the end of the text.</param>
/// <param name="Emergency">Whether the line was cut at a grapheme cluster boundary because no break opportunity fit.</param>
internal readonly record struct LineSpan(int Start, int End, bool Hyphenated, bool Mandatory, bool Emergency)
{
    private readonly byte _order;

    /// <summary>
    /// Gets a value indicating whether the paragraph of a line laid out runs right to left: the spaces at its end hang on its left.
    /// </summary>
    public bool RightToLeft
    {
        get => (_order & 1) != 0;
        init => _order = (byte)(value ? _order | 1 : _order & ~1);
    }

    /// <summary>
    /// Gets a value indicating whether the glyphs of a line laid out are drawn in another order than the text's.
    /// </summary>
    public bool Turned
    {
        get => (_order & 2) != 0;
        init => _order = (byte)(value ? _order | 2 : _order & ~2);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LineSpan";
        }

        var text = RecordText.Begin("LineSpan");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// One line of a text laid out: its span, its glyphs, and its widths.
/// </summary>
/// <param name="Span">Where the line starts and ends.</param>
/// <param name="GlyphStart">The line's first glyph in <see cref="LineLayoutResult.Glyphs"/>.</param>
/// <param name="GlyphCount">The number of the line's glyphs.</param>
/// <param name="Width">The width without the spaces and hard line breaks at the line's end, which hang past it.</param>
/// <param name="WidthWithSpaces">The width with them.</param>
internal readonly record struct LaidLine(LineSpan Span, int GlyphStart, int GlyphCount, float Width, float WidthWithSpaces)
{
    /// <summary>
    /// Gets the width that hangs on the left of the line: that of the spaces at the end of a line whose paragraph runs right to left
    /// (design §4.2). The first glyph starts that far left of the line's left edge.
    /// </summary>
    public float HangsLeft => Span.RightToLeft ? WidthWithSpaces - Width : 0;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LaidLine";
        }

        var text = RecordText.Begin("LaidLine");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The line breaks of a text at one width (design §4.1, Pass1; cached by width, §3.2's <c>LineBreakCache</c>). Reused: a text
/// broken again into as many lines allocates nothing.
/// </summary>
internal sealed class LineBreakResult
{
    /// <summary>
    /// The number of lines the work array of a thread's shaper holds (<see cref="TextShaper.LineScratch"/>): 3 KB. A wrap writes its
    /// first lines there and goes on in the result's own array past them.
    /// </summary>
    public const int ScratchLines = 256;

    // Empty until the first break, then made at the number of its lines, and grown to the larger of the need and twice its size
    // (design §3.2, the memory of a leaf).
    private LineSpan[] _lines = [];

    /// <summary>
    /// Gets the width the text was broken at.
    /// </summary>
    public float Width { get; private set; }

    /// <summary>
    /// Gets the lines, in order.
    /// </summary>
    public ReadOnlySpan<LineSpan> Lines => _lines.AsSpan(0, Count);

    private int Count { get; set; }

    /// <summary>
    /// Forgets the lines, for a new width.
    /// </summary>
    /// <param name="width">The width.</param>
    public void Reset(float width)
    {
        Width = width;
        Count = 0;
    }

    /// <summary>
    /// Sets the lines to a copy of <paramref name="lines"/>.
    /// </summary>
    /// <param name="lines">The lines, in order.</param>
    public void Set(ReadOnlySpan<LineSpan> lines)
    {
        if (_lines.Length < lines.Length)
        {
            _lines = new LineSpan[Math.Max(lines.Length, _lines.Length * 2)];
        }

        lines.CopyTo(_lines);
        Count = lines.Length;
    }

    /// <summary>
    /// Keeps the first lines and forgets the rest: the lines a trimmed text shows (design §4.13).
    /// </summary>
    /// <param name="count">The lines kept, no more than there are.</param>
    public void Truncate(int count) => Count = Math.Min(Count, count);

    /// <summary>
    /// Copies the lines a <see cref="LineWriter"/> has written into the result's own array, grown to hold one more line, and returns
    /// the array.
    /// </summary>
    /// <param name="written">The lines written so far, in the work array or in the own array.</param>
    /// <returns>The own array.</returns>
    internal LineSpan[] Grow(ReadOnlySpan<LineSpan> written)
    {
        if (_lines.Length <= written.Length)
        {
            var grown = new LineSpan[Math.Max(written.Length + 1, _lines.Length * 2)];
            written.CopyTo(grown);
            _lines = grown;
        }
        else if (!written.Overlaps(_lines))
        {
            written.CopyTo(_lines);
        }

        return _lines;
    }

    /// <summary>
    /// Ends a wrap whose lines a <see cref="LineWriter"/> wrote in the result's own array.
    /// </summary>
    /// <param name="count">The number of lines.</param>
    internal void SetCount(int count) => Count = count;
}

/// <summary>
/// The lines of a wrap as it finds them (design §3.2, "the memory of a leaf"): first in the work array of the thread's shaper, then
/// copied to the result at their number, so that a text of L lines keeps an array of L. Past the work array's
/// <see cref="LineBreakResult.ScratchLines"/>, the lines go on in the result's own array, grown to the larger of the need and twice
/// its size: the work array does not grow after a long text, and the long text's array grows as it did before.
/// </summary>
internal ref struct LineWriter
{
    private readonly LineBreakResult _result;
    private LineSpan[] _lines;
    private int _count;
    private bool _own;

    /// <summary>
    /// Initializes a new instance of the <see cref="LineWriter"/> struct, for a result reset to its width.
    /// </summary>
    /// <param name="result">The result the lines go to.</param>
    /// <param name="shaper">The shaper of this thread, whose work array the lines are written to first.</param>
    public LineWriter(LineBreakResult result, TextShaper shaper)
    {
        _result = result;
        _lines = shaper.LineScratch;
    }

    /// <summary>
    /// Appends a line.
    /// </summary>
    /// <param name="line">The line.</param>
    public void Add(in LineSpan line)
    {
        if (_count == _lines.Length)
        {
            _lines = _result.Grow(_lines.AsSpan(0, _count));
            _own = true;
        }

        _lines[_count++] = line;
    }

    /// <summary>
    /// Gives the result its lines.
    /// </summary>
    public readonly void End()
    {
        if (_own)
        {
            _result.SetCount(_count);
        }
        else
        {
            _result.Set(_lines.AsSpan(0, _count));
        }
    }
}

/// <summary>
/// The lines of a text laid out for drawing (design §4.1, Pass2): each line's glyphs, its ends shaped again where the break changes
/// the shaping, and a hyphen at a soft hyphen it ends at. Reused: a steady state allocates nothing.
/// </summary>
internal sealed partial class LineLayoutResult
{
    // Empty until the first layout, which makes them at the size of its lines and glyphs (design §3.2, the memory of a leaf).
    private LaidLine[] _lines = [];
    private LaidGlyph[] _glyphs = [];

    /// <summary>
    /// Gets the lines, in order.
    /// </summary>
    public ReadOnlySpan<LaidLine> Lines => _lines.AsSpan(0, LineCount);

    /// <summary>
    /// Gets the glyphs of every line, line after line.
    /// </summary>
    public ReadOnlySpan<LaidGlyph> Glyphs => _glyphs.AsSpan(0, GlyphCount);

    private int LineCount { get; set; }

    private int GlyphCount { get; set; }

    /// <summary>
    /// Forgets the lines and glyphs, and makes room for as many as a layout is expected to write.
    /// </summary>
    /// <param name="glyphs">The glyphs expected.</param>
    /// <param name="lines">The lines expected.</param>
    public void Reset(int glyphs, int lines)
    {
        LineCount = 0;
        GlyphCount = 0;
        ForgetBlocks();
        if (_glyphs.Length < glyphs)
        {
            _glyphs = new LaidGlyph[Math.Max(glyphs, _glyphs.Length * 2)];
        }

        if (_lines.Length < lines)
        {
            _lines = new LaidLine[Math.Max(lines, _lines.Length * 2)];
        }
    }

    /// <summary>
    /// Appends a glyph to the line being written.
    /// </summary>
    /// <param name="glyph">The glyph.</param>
    public void AddGlyph(in LaidGlyph glyph)
    {
        if (GlyphCount == _glyphs.Length)
        {
            Array.Resize(ref _glyphs, Math.Max(GlyphCount + 1, GlyphCount * 2));
        }

        _glyphs[GlyphCount++] = glyph;
    }

    /// <summary>
    /// Ends a line: the glyphs appended since the last line are its glyphs.
    /// </summary>
    /// <param name="span">The line's span.</param>
    /// <param name="glyphStart">The line's first glyph.</param>
    /// <param name="width">The width without the hanging spaces.</param>
    /// <param name="widthWithSpaces">The width with them.</param>
    public void EndLine(in LineSpan span, int glyphStart, float width, float widthWithSpaces)
    {
        if (LineCount == _lines.Length)
        {
            Array.Resize(ref _lines, Math.Max(LineCount + 1, LineCount * 2));
        }

        _lines[LineCount++] = new LaidLine(span, glyphStart, GlyphCount - glyphStart, width, widthWithSpaces);
    }

    /// <summary>
    /// Adds room after a glyph, which its advance takes (design §4.12, "Justified text").
    /// </summary>
    /// <param name="glyph">The glyph's index.</param>
    /// <param name="room">The room, in logical pixels.</param>
    /// <param name="rightToLeft">Whether the glyph is drawn right to left: what comes after it is on its left, where the room goes.</param>
    public void Widen(int glyph, float room, bool rightToLeft)
    {
        ref LaidGlyph widened = ref _glyphs[glyph];
        widened = widened with { Advance = widened.Advance + room, OffsetX = widened.OffsetX + (rightToLeft ? room : 0) };
        ForgetBlocks();
    }

    /// <summary>
    /// Gives a line the width its widened glyphs fill.
    /// </summary>
    /// <param name="line">The line's index.</param>
    /// <param name="width">The width without the hanging spaces.</param>
    public void FillLine(int line, float width) =>
        _lines[line] = _lines[line] with { Width = width, WidthWithSpaces = _lines[line].WidthWithSpaces + width - _lines[line].Width };

    /// <summary>
    /// Gives a line's glyphs an order they are drawn in, which is not the text's (design §4.2, "組む流れ").
    /// </summary>
    /// <param name="line">The line's index.</param>
    /// <param name="rightToLeft">Whether the line's paragraph runs right to left.</param>
    /// <param name="turned">Whether the glyphs are in another order than the text's.</param>
    /// <returns>The line's glyphs, to write.</returns>
    public Span<LaidGlyph> Order(int line, bool rightToLeft, bool turned)
    {
        ref LaidLine laid = ref _lines[line];
        laid = laid with { Span = laid.Span with { RightToLeft = rightToLeft, Turned = turned } };
        ForgetBlocks();
        return _glyphs.AsSpan(laid.GlyphStart, laid.GlyphCount);
    }

    /// <summary>
    /// Returns a glyph laid out.
    /// </summary>
    /// <param name="index">The glyph's index, below <see cref="NextGlyph"/>.</param>
    /// <returns>The glyph.</returns>
    public LaidGlyph GlyphAt(int index) => _glyphs[index];

    /// <summary>
    /// Replaces a glyph laid out: a hard line break of a joined line takes a space's (design §4.13).
    /// </summary>
    /// <param name="index">The glyph's index, below <see cref="NextGlyph"/>.</param>
    /// <param name="glyph">The glyph.</param>
    public void SetGlyph(int index, in LaidGlyph glyph) => _glyphs[index] = glyph;

    /// <summary>
    /// Gets the index the next glyph is written at.
    /// </summary>
    public int NextGlyph => GlyphCount;

    /// <summary>
    /// Forgets the glyphs written from an index on, for a line laid out again.
    /// </summary>
    /// <param name="glyph">The index of the first glyph to forget.</param>
    public void Rewind(int glyph) => GlyphCount = glyph;
}
