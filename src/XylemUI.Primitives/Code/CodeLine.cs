using System.Buffers;
using System.Globalization;
using XylemUI.Text.LineBreak;

namespace XylemUI.Primitives;

/// <summary>
/// One line of a code field as it is drawn: its text with the tabs as spaces, cut at a length, its number, and the looks of its parts.
/// A field keeps one for each line it shows and uses it again for another (design §13.1, "描く範囲").
/// </summary>
internal sealed class CodeLine
{
    /// <summary>
    /// The characters of a line that are drawn; "…" stands for the rest (design §13.1, "長い行"; VS Code's
    /// <c>stopRenderingLineAfter</c>).
    /// </summary>
    public const int Longest = 10_000;

    // The characters that are drawn as they are, a column each.
    private static readonly SearchValues<char> Plain = SearchValues.Create(
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~"
    );

    // Where each tab is in the text and the columns it takes, in their order.
    private readonly List<(int At, int Width)> _tabs = [];

    private char[] _written = new char[64];

    // Where each character starts in the text drawn, while those of a line with something right to left are placed.
    private int[] _shownAt = [];

    // The characters of the text that are drawn.
    private int _drawn;

    /// <summary>
    /// Initializes a new instance of the <see cref="CodeLine"/> class.
    /// </summary>
    /// <param name="style">The style its texts start with.</param>
    public CodeLine(TextStyle style)
    {
        Text = new TextLayout(string.Empty, style);
        Number = new TextLayout(string.Empty, style);
        Text.Leaf.RunAsCode();
        Text.Leaf.NeverWraps = true;
    }

    /// <summary>Gets the line's text.</summary>
    public TextLayout Text { get; }

    /// <summary>Gets the line's number, from 1.</summary>
    public TextLayout Number { get; }

    /// <summary>Gets or sets the line; -1 for none.</summary>
    public int Line { get; set; } = -1;

    /// <summary>Gets or sets a value indicating whether the text is the line's now.</summary>
    public bool Fresh { get; set; }

    /// <summary>Gets or sets a value indicating whether the looks are those of the text, the theme, and the composition now.</summary>
    public bool Looked { get; set; }

    /// <summary>Gets or sets a value indicating whether the looks have the line's tokens, read from <see cref="Before"/>.</summary>
    public bool Colored { get; set; }

    /// <summary>Gets or sets the state the tokens were read from.</summary>
    public object? Before { get; set; }

    /// <summary>
    /// Writes the line's text.
    /// </summary>
    /// <param name="text">The line without its line break, or its start past <see cref="Longest"/>.</param>
    /// <param name="tabSize">The columns from one tab stop to the next.</param>
    public void Write(ReadOnlySpan<char> text, int tabSize)
    {
        _drawn = Math.Min(text.Length, Longest);
        if (_drawn < text.Length && char.IsHighSurrogate(text[_drawn - 1]))
        {
            _drawn--;
        }

        _tabs.Clear();
        int at = 0;
        int column = 0;
        for (int i = 0; i < _drawn; )
        {
            // Most code is plain: its pieces are copied whole.
            int plain = text[i.._drawn].IndexOfAnyExcept(Plain);
            plain = plain < 0 ? _drawn - i : plain;
            if (plain > 0)
            {
                Fit(at + plain + 1);
                text.Slice(i, plain).CopyTo(_written.AsSpan(at));
                at += plain;
                column += plain;
                i += plain;
                continue;
            }

            int width = CodeColumns.WidthAt(text, i, column, tabSize, out int length);
            Fit(at + Math.Max(width, length) + 1);
            if (text[i] == '\t')
            {
                _tabs.Add((i, width));
                _written.AsSpan(at, width).Fill(' ');
                at += width;
            }
            else
            {
                for (int k = 0; k < length; k++)
                {
                    _written[at++] = Shown(text[i + k]);
                }
            }

            column += width;
            i += length;
        }

        if (_drawn < text.Length)
        {
            Fit(at + 1);
            _written[at++] = '…';
        }

        if (Text.Leaf.TakeWritten(_written, at, out char[]? released))
        {
            Looked = false;
        }

        _written = released ?? new char[64];
        Colored = false;
        Fresh = true;
    }

    /// <summary>
    /// Writes the line's number.
    /// </summary>
    public void WriteNumber()
    {
        Span<char> digits = stackalloc char[11];
        _ = (Line + 1).TryFormat(digits, out int count, default, CultureInfo.InvariantCulture);
        Number.SetText(digits[..count]);
    }

    /// <summary>
    /// Returns where a position of the line is in the text drawn.
    /// </summary>
    /// <param name="offset">The position, from the line's start.</param>
    /// <returns>The position in the text drawn; before "…" for one past what is drawn.</returns>
    public int ToShown(int offset)
    {
        offset = Math.Min(offset, _drawn);
        int shown = offset;
        foreach ((int at, int width) in _tabs)
        {
            if (at >= offset)
            {
                break;
            }

            shown += width - 1;
        }

        return shown;
    }

    /// <summary>
    /// Returns the position of the line at one of the text drawn; inside a tab, the nearer of its sides.
    /// </summary>
    /// <param name="shown">The position in the text drawn.</param>
    /// <returns>The position, from the line's start.</returns>
    public int FromShown(int shown)
    {
        int added = 0;
        foreach ((int at, int width) in _tabs)
        {
            int inside = shown - (at + added);
            if (inside <= 0)
            {
                break;
            }

            if (inside < width)
            {
                return inside * 2 < width ? at : at + 1;
            }

            added += width - 1;
        }

        return Math.Min(shown - added, _drawn);
    }

    /// <summary>
    /// Writes where characters of the line are drawn (<see cref="ITextRunLines.PlaceCharacters"/>): a tab is as wide as its columns, and
    /// one past what is drawn is at the end, the first of them as wide as "…".
    /// </summary>
    /// <param name="offsets">The characters' places from the line's start, in order.</param>
    /// <param name="end">Where the last character ends.</param>
    /// <param name="positions">Where each character's left goes.</param>
    /// <param name="widths">Where each character's width goes.</param>
    public void PlaceCharacters(ReadOnlySpan<int> offsets, int end, Span<float> positions, Span<float> widths)
    {
        ReadOnlySpan<LaidGlyph> glyphs = default;
        if (TextCaret.CommittedLayout(Text.Leaf) is { } layout)
        {
            glyphs = layout.Glyphs;
            if (layout.Lines is [{ Span.Turned: true }, ..])
            {
                PlaceTurned(offsets, glyphs, positions, widths);
                return;
            }
        }

        int glyph = 0;
        int tab = 0;
        int added = 0;
        float x = 0;
        int from = 0;
        if (_tabs.Count == 0)
        {
            // The characters of one code unit and one glyph each, which most code is: no search for the glyphs of a character.
            int most = Math.Min(Math.Min(offsets.Length, glyphs.Length), _drawn) - 1;
            for (; from < most && offsets[from + 1] == from + 1 && glyphs[from].Cluster == from && glyphs[from + 1].Cluster == from + 1; from++)
            {
                positions[from] = x;
                x += glyphs[from].Advance;
                widths[from] = x - positions[from];
            }

            glyph = from;
        }

        for (int i = from; i <= offsets.Length; i++)
        {
            int offset = i < offsets.Length ? offsets[i] : end;
            while (tab < _tabs.Count && _tabs[tab].At < offset)
            {
                added += _tabs[tab++].Width - 1;
            }

            int shown = offset > _drawn ? Text.Leaf.Length : offset + added;
            while (glyph < glyphs.Length && glyphs[glyph].Cluster < shown)
            {
                x += glyphs[glyph++].Advance;
            }

            if (i > from)
            {
                widths[i - 1] = x - positions[i - 1];
            }

            if (i < offsets.Length)
            {
                positions[i] = x;
            }
        }
    }

    // The places of the characters of a line that is not drawn in the text's order, in one walk of its glyphs from left to right.
    private void PlaceTurned(ReadOnlySpan<int> offsets, ReadOnlySpan<LaidGlyph> glyphs, Span<float> positions, Span<float> widths)
    {
        if (_shownAt.Length < offsets.Length)
        {
            _shownAt = new int[Math.Max(offsets.Length, _shownAt.Length * 2)];
        }

        int tab = 0;
        int added = 0;
        for (int i = 0; i < offsets.Length; i++)
        {
            for (; tab < _tabs.Count && _tabs[tab].At < offsets[i]; tab++)
            {
                added += _tabs[tab].Width - 1;
            }

            _shownAt[i] = offsets[i] > _drawn ? Text.Leaf.Length : offsets[i] + added;
        }

        positions[..offsets.Length].Fill(float.NaN);
        widths[..offsets.Length].Clear();
        ReadOnlySpan<int> shown = _shownAt.AsSpan(0, offsets.Length);
        float pen = 0;
        foreach (LaidGlyph glyph in glyphs)
        {
            int at = shown.BinarySearch(glyph.Cluster);
            at = at < 0 ? ~at - 1 : at;
            if (at >= 0)
            {
                positions[at] = float.IsNaN(positions[at]) ? pen : positions[at];
                widths[at] += glyph.Advance;
            }

            pen += glyph.Advance;
        }
    }

    /// <summary>
    /// Writes the looks of the line's parts: the color, the background, and the decoration of each token, and over them the looks of
    /// the clauses of the text being composed.
    /// </summary>
    /// <param name="writer">The writer of the ranges.</param>
    /// <param name="tokens">The line's tokens.</param>
    /// <param name="styles">The look of each kind.</param>
    /// <param name="clauses">The clauses, from the line's start.</param>
    /// <param name="clauseLooks">The look of each clause.</param>
    public void Look(
        TextRangeWriter writer,
        ReadOnlySpan<Token> tokens,
        ReadOnlySpan<SpanStyle> styles,
        ReadOnlySpan<ImeAttributeRun> clauses,
        ReadOnlySpan<SpanStyle> clauseLooks
    )
    {
        writer.Reset();
        if (clauses.IsEmpty && !tokens.IsEmpty)
        {
            // The tokens alone, side by side.
            foreach (Token token in tokens)
            {
                if (token.Start >= _drawn)
                {
                    break;
                }

                writer.Append(ToShown(token.Start), default);
                writer.Append(ToShown(Math.Min(token.End, _drawn)), styles[(int)token.Kind]);
            }

            writer.Append(Text.Leaf.Length, default);
        }
        else if (!clauses.IsEmpty)
        {
            // One range around them all keeps the ranges of a line whose tokens come and go, so that they are used again.
            writer.Open(0, default, -1);
            int token = 0;
            for (int at = 0; at < _drawn; )
            {
                while (token < tokens.Length && tokens[token].End <= at)
                {
                    token++;
                }

                int next = _drawn;
                bool inToken = false;
                if (token < tokens.Length)
                {
                    inToken = tokens[token].Start <= at;
                    next = Math.Min(next, inToken ? tokens[token].End : tokens[token].Start);
                }

                int clause = -1;
                for (int i = 0; i < clauses.Length; i++)
                {
                    if (clauses[i].Start <= at && at < clauses[i].End)
                    {
                        clause = i;
                        next = Math.Min(next, clauses[i].End);
                    }
                    else if (clauses[i].Start > at)
                    {
                        next = Math.Min(next, clauses[i].Start);
                    }
                }

                int from = ToShown(at);
                int to = ToShown(next);
                if (inToken)
                {
                    writer.Open(from, styles[(int)tokens[token].Kind], -1);
                }

                if (clause >= 0)
                {
                    writer.Open(from, clauseLooks[clause], -1);
                    writer.Close(to);
                }

                if (inToken)
                {
                    writer.Close(to);
                }

                at = next;
            }

            writer.Close(Text.Leaf.Length);
        }

        writer.Finish(Text.Leaf.Length);
        _ = Text.Leaf.TakeRanges(writer, out _);
        Looked = true;
    }

    private void Fit(int length)
    {
        if (_written.Length < length)
        {
            Array.Resize(ref _written, Math.Max(length, _written.Length * 2));
        }
    }

    // A character that would break the line, or that has no look, is shown by a picture of it.
    private static char Shown(char c) =>
        c < ' ' ? (char)(0x2400 + c)
        : c == 0x7F ? '\u2421'
        : c is '\u0085' or '\u2028' or '\u2029' ? '\uFFFD'
        : c;
}
