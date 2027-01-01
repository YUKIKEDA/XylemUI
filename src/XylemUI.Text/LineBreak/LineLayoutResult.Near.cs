using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text.LineBreak;

/// <summary>
/// The glyphs of a line that are drawn: all of them, or the ones near the clip (<see cref="LineLayoutResult.Near"/>).
/// </summary>
/// <param name="Start">The first glyph, from the line's first one.</param>
/// <param name="End">The glyph after the last one.</param>
/// <param name="Pen">Where the first glyph is from the line's left edge, in logical pixels.</param>
internal readonly record struct GlyphWindow(int Start, int End, float Pen)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "GlyphWindow";
        }

        var text = RecordText.Begin("GlyphWindow");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The edges of what the glyphs of any line of a text and their backgrounds can cover, in logical pixels.
/// </summary>
/// <param name="left">The left edge, from a line's left edge: 0 or less.</param>
/// <param name="right">The right edge, from a line's left edge.</param>
/// <param name="above">How far above a line's baseline.</param>
/// <param name="below">How far below a line's baseline.</param>
internal readonly struct LineReach(float left, float right, float above, float below)
{
    /// <summary>Gets the left edge, from a line's left edge: 0 or less.</summary>
    public float Left { get; } = left;

    /// <summary>Gets the right edge, from a line's left edge.</summary>
    public float Right { get; } = right;

    /// <summary>Gets how far above a line's baseline the glyphs reach.</summary>
    public float Above { get; } = above;

    /// <summary>Gets how far below a line's baseline the glyphs reach.</summary>
    public float Below { get; } = below;
}

/// <content>
/// Which glyphs of a long line are near the clip (design §5.0, "Glyphs beside the clip"), without walking the line: where each block
/// of its glyphs starts, and how far left and right the block can draw. A font without a box has no edges, and its blocks are drawn.
/// </content>
internal sealed partial class LineLayoutResult
{
    /// <summary>
    /// The glyphs of a block: a part of a line is drawn from the start of a block to the end of one.
    /// </summary>
    internal const int BlockLength = 64;

    /// <summary>
    /// The glyphs a line has at least to be drawn in part. A shorter line is drawn whole, and costs no more than this comparison.
    /// </summary>
    internal const int LongLine = 256;

    // Null until a long line is drawn in part, or a line of a text that is partly in the clip is beside it: most texts have neither,
    // and each pays for this reference only (design §3.2, the memory of a leaf).
    private LongLines? _long;

    /// <summary>
    /// Returns what the glyphs of any of the lines can cover. The call walks the glyphs, unless a call since the last layout kept
    /// the edges.
    /// </summary>
    /// <param name="runs">The text's font runs, with the ellipsis's.</param>
    /// <param name="styles">What each run was shaped with.</param>
    /// <param name="keep">Whether to keep the edges for the next frame, in an object that the text then has.</param>
    /// <returns>The edges, which are the widest of the lines.</returns>
    public LineReach Reach(ReadOnlySpan<FontRun> runs, ReadOnlySpan<RunStyle> styles, bool keep)
    {
        if (_long?.Reach is { } kept)
        {
            return kept;
        }

        LineReach reach = ReadReach(runs, styles);
        if (keep)
        {
            (_long ??= new LongLines()).Reach = reach;
        }

        return reach;
    }

    /// <summary>
    /// Returns the glyphs of a line that can draw inside a part of it: whole blocks, none of whose glyphs outside the window reaches
    /// into the part.
    /// </summary>
    /// <param name="line">The line's index, of a line of <see cref="LongLine"/> glyphs or more.</param>
    /// <param name="runs">The text's font runs, with the ellipsis's.</param>
    /// <param name="styles">What each run was shaped with.</param>
    /// <param name="from">The left edge of the part, from the line's left edge, in logical pixels.</param>
    /// <param name="to">Its right edge.</param>
    /// <returns>The glyphs; none where the line has no glyph near the part.</returns>
    public GlyphWindow Near(int line, ReadOnlySpan<FontRun> runs, ReadOnlySpan<RunStyle> styles, float from, float to)
    {
        LongLines made = _long ??= new LongLines();
        if (!made.IsMade)
        {
            made.Make(this, runs, styles);
        }

        int count = _lines[line].GlyphCount;
        ReadOnlySpan<Block> blocks = made.Of(line, BlocksOf(count));
        int first = 0;
        while (first < blocks.Length && blocks[first].IsBeside(from, to))
        {
            first++;
        }

        if (first == blocks.Length)
        {
            return default;
        }

        int last = blocks.Length - 1;
        while (blocks[last].IsBeside(from, to))
        {
            last--;
        }

        return new GlyphWindow(first * BlockLength, Math.Min(count, (last + 1) * BlockLength), blocks[first].Pen);
    }

    private static int BlocksOf(int glyphs) => glyphs < LongLine ? 0 : (glyphs + BlockLength - 1) / BlockLength;

    private LineReach ReadReach(ReadOnlySpan<FontRun> runs, ReadOnlySpan<RunStyle> styles)
    {
        float left = 0;
        float right = 0;
        float above = 0;
        float below = 0;
        foreach (LaidLine line in Lines)
        {
            float pen = 0;
            foreach (LaidGlyph glyph in Glyphs.Slice(line.GlyphStart, line.GlyphCount))
            {
                if (!glyph.IsPlaceholder)
                {
                    FontRun run = runs[glyph.Run];
                    Font font = run.Font;
                    float size = styles[glyph.Run].Size * run.Scale;
                    float at = pen + glyph.OffsetX;
                    font.Cover(glyph.GlyphId);
                    left = MathF.Min(left, at - (font.ReachLeft * size));
                    right = MathF.Max(right, at + (font.ReachRight * size));
                    above = MathF.Max(above, (font.ReachUp * size) + glyph.OffsetY);
                    below = MathF.Max(below, (font.ReachDown * size) - glyph.OffsetY);
                }

                // The advance too, which a background fills.
                pen += glyph.Advance;
                left = MathF.Min(left, pen);
                right = MathF.Max(right, pen);
            }
        }

        // An edge that is not a number is no edge: the lines are drawn.
        return float.IsNaN(left + right + above + below)
            ? new LineReach(float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity)
            : new LineReach(left, right, above, below);
    }

    // The lines or their glyphs changed: the blocks and the reach are made again when they are next asked for.
    private void ForgetBlocks()
    {
        if (_long is { } made)
        {
            made.IsMade = false;
            made.Reach = null;
        }
    }

    // The blocks of a text's long lines, line after line, and each line's first one, made when one is first asked for after a layout; and
    // what the lines can cover.
    private sealed class LongLines
    {
        private Block[] _blocks = [];
        private int[] _firstBlocks = [];

        public bool IsMade { get; set; }

        // What any line can cover; null until it is asked for after a layout.
        public LineReach? Reach { get; set; }

        public ReadOnlySpan<Block> Of(int line, int count) => _blocks.AsSpan(_firstBlocks[line], count);

        public void Make(LineLayoutResult layout, ReadOnlySpan<FontRun> runs, ReadOnlySpan<RunStyle> styles)
        {
            int count = 0;
            foreach (LaidLine line in layout.Lines)
            {
                count += BlocksOf(line.GlyphCount);
            }

            if (_blocks.Length < count)
            {
                _blocks = new Block[Math.Max(count, _blocks.Length * 2)];
            }

            if (_firstBlocks.Length < layout.LineCount)
            {
                _firstBlocks = new int[Math.Max(layout.LineCount, _firstBlocks.Length * 2)];
            }

            int next = 0;
            for (int i = 0; i < layout.LineCount; i++)
            {
                LaidLine line = layout._lines[i];
                _firstBlocks[i] = next;
                if (BlocksOf(line.GlyphCount) == 0)
                {
                    continue;
                }

                float pen = 0;
                ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount);
                while (!glyphs.IsEmpty)
                {
                    int length = Math.Min(BlockLength, glyphs.Length);
                    float start = pen;
                    float left = pen;
                    float right = pen;
                    foreach (LaidGlyph glyph in glyphs[..length])
                    {
                        if (!glyph.IsPlaceholder)
                        {
                            FontRun run = runs[glyph.Run];
                            float size = styles[glyph.Run].Size * run.Scale;
                            float at = pen + glyph.OffsetX;
                            run.Font.Cover(glyph.GlyphId);
                            left = MathF.Min(left, at - (run.Font.ReachLeft * size));
                            right = MathF.Max(right, at + (run.Font.ReachRight * size));
                        }

                        // The advance too, which a background fills (a wide space, the room of an inline object).
                        pen += glyph.Advance;
                        left = MathF.Min(left, pen);
                        right = MathF.Max(right, pen);
                    }

                    _blocks[next++] = new Block(start, left, right);
                    glyphs = glyphs[length..];
                }
            }

            IsMade = true;
        }
    }

    // Where a block's first glyph is, and the edges of what its glyphs and their backgrounds can cover, from the line's left edge in logical pixels.
    private readonly struct Block(float pen, float left, float right)
    {
        public float Pen { get; } = pen;

        public bool IsBeside(float from, float to) => right < from || left > to;
    }
}
