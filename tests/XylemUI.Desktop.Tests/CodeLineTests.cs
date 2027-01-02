using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI.Desktop.Tests;

// One line of a code field as it is drawn (row DV3, design §13.1, "文書とコードの表示"): its tabs, its cut, and the positions of both.
// Its language is made by HarfBuzz, which the Linux and macOS runs do not have (testing.mdc).
public sealed class CodeLineTests
{
    /// <summary>
    /// A tab shows as spaces to its next stop, counted in columns; positions go both ways, one inside a tab to its nearer side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The line "a", tab, "漢", tab, "b"; tab stops of 4.
    ///
    /// Steps:
    /// - Write it; map each position to the text drawn, and each of that text back.
    ///
    /// Expected:
    /// - "a", 3 spaces, "漢", 2 spaces, "b"; 0, 1, 4, 5, 7, 8 and back.
    /// </remarks>
    [Fact]
    public void Tabs_ShowAsSpacesToTheirStops()
    {
        CodeLine line = Make();

        line.Write("a\t漢\tb", tabSize: 4);

        Assert.Equal("a   漢  b", line.Text.Leaf.Text.ToString());
        Assert.Equal([0, 1, 4, 5, 7, 8], Enumerable.Range(0, 6).Select(line.ToShown));
        Assert.Equal([0, 1, 1, 2, 2, 3, 4, 4, 5], Enumerable.Range(0, 9).Select(line.FromShown));
    }

    /// <summary>
    /// A line past 10,000 characters shows them and "…", no half of a pair at the cut; a position past the cut is at the "…".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 9,999 characters, an emoji (two code units), and 10 more characters.
    ///
    /// Steps:
    /// - Write it; map its end, and the end of the text drawn.
    ///
    /// Expected:
    /// - 9,999 characters and "…"; both at 9,999.
    /// </remarks>
    [Fact]
    public void ALongLine_IsCutWithAnEllipsis()
    {
        CodeLine line = Make();
        string text = new string('n', 9_999) + "😀" + new string('n', 10);

        line.Write(text, tabSize: 4);

        Assert.Equal(new string('n', 9_999) + "…", line.Text.Leaf.Text.ToString());
        Assert.Equal(9_999, line.ToShown(text.Length));
        Assert.Equal(9_999, line.FromShown(10_000));
    }

    /// <summary>
    /// A character that would break the line, or that has no look, is shown by one that does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line with NUL, a form feed, DEL, a next line, and a line separator.
    ///
    /// Steps:
    /// - Write it.
    ///
    /// Expected:
    /// - The pictures of the first three, and U+FFFD for the others.
    /// </remarks>
    [Fact]
    public void Controls_AreShownByPictures()
    {
        CodeLine line = Make();

        line.Write("\0\f\u007F\u0085\u2028", tabSize: 4);

        Assert.Equal("\u2400\u240C\u2421\uFFFD\uFFFD", line.Text.Leaf.Text.ToString());
    }

    /// <summary>
    /// The places and the widths of a line's characters are to the last bit those found by searching the glyphs of each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows' fonts, and 600 random lines: ASCII alone, ASCII with pieces of other kinds (combining marks, surrogate pairs, kana,
    ///   Devanagari, Arabic, Hebrew, controls), and the same with tabs. One in 50 goes past the 10,000 characters drawn.
    ///
    /// Steps:
    /// - Lay each line out, and place its characters, the line break with them; for one line in four, only some of
    ///   them, and for another, each code unit as a character, so that one glyph stands for several.
    /// - Place them again by walking the glyphs for each character: in the text's order, or all of them in a line with something right
    ///   to left.
    ///
    /// Expected:
    /// - The same bits in every place and width; NaN for a character with no glyph in a line with something right to left.
    /// - Some line has a glyph for two of the characters asked for, some has two glyphs of one, and some has a tab.
    /// </remarks>
    [UiFact]
    public void Places_AreThoseFoundOneByOne()
    {
        string[] others =
        [
            "e\u0301",
            "\u0301",
            "\U0001F600",
            "\u3042\u6F22",
            "\u0644\u0627",
            "\u0915\u094D\u0937",
            "\u05D0\u05D1 \u05D2",
            "\u0001",
            "fi",
            "\u200D",
        ];
        using var fonts = new DirectWriteFontProvider();
        using var context = new TextContext(fonts);
        var random = new Random(2296);
        (bool joined, bool doubled, bool tabbed) = (false, false, false);
        for (int i = 0; i < 600; i++)
        {
            var written = new System.Text.StringBuilder();
            int length = i % 50 == 49 ? CodeLine.Longest + 30 : random.Next(0, 120);
            while (written.Length < length)
            {
                _ = random.Next(i % 3 == 0 ? 6 : 10) switch
                {
                    < 6 => written.Append((char)random.Next(' ', '\u007F'), random.Next(1, 5)),
                    6 when i % 3 == 2 => written.Append('\t'),
                    _ => written.Append(others[random.Next(others.Length)]),
                };
            }

            string text = written.ToString();
            CodeLine line = Make();
            line.Write(text, tabSize: 4);
            _ = LayoutEngine.LayOutText(context, line.Text.Leaf, float.PositiveInfinity);
            var all = new List<int>();
            for (int at = 0; at < text.Length; at = i % 4 == 2 ? at + 1 : Graphemes.NextBoundary(text, at))
            {
                all.Add(at);
            }

            all.Add(text.Length);
            int[] offsets = [.. all.Where(_ => i % 4 != 3 || random.Next(4) > 0)];
            float[] positions = new float[offsets.Length];
            float[] widths = new float[offsets.Length];
            line.PlaceCharacters(offsets, text.Length + 1, positions, widths);

            (float[] expectedPositions, float[] expectedWidths) = PlacedOneByOne(line, offsets, text.Length + 1);
            Assert.Equal(expectedPositions.Select(BitConverter.SingleToUInt32Bits), positions.Select(BitConverter.SingleToUInt32Bits));
            Assert.Equal(expectedWidths.Select(BitConverter.SingleToUInt32Bits), widths.Select(BitConverter.SingleToUInt32Bits));

            int[] clusters = [.. Glyphs(line).ToArray().Select(glyph => glyph.Cluster)];
            doubled |= clusters.Zip(clusters.Skip(1)).Any(pair => pair.Second == pair.First);
            joined |= clusters.Length > 0 && offsets.Any(at => at < text.Length && Array.IndexOf(clusters, line.ToShown(at)) < 0);
            tabbed |= text.Contains('\t');
        }

        Assert.True(joined && doubled && tabbed, $"joined {joined}, doubled {doubled}, tabbed {tabbed}");
    }

    /// <summary>
    /// The text drawn and the ranges of the looks are those made one character, and one nested range, at a time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2,000 random lines of plain pieces, tabs, controls, wide characters, combining marks, and surrogate pairs; one in 50 is cut
    ///   at 10,000 characters. Random tokens of two looks, some next to each other, some empty, some past what is drawn, on a line
    ///   kept from the one before.
    ///
    /// Steps:
    /// - Write each line and its looks.
    /// - Make the text again one character at a time, and the ranges with a range opened in another for each token.
    ///
    /// Expected:
    /// - The same text, the same positions of its tabs, and the same ranges.
    /// </remarks>
    [Fact]
    public void TextAndLooks_AreThoseMadeOneByOne()
    {
        string[] pieces = ["foo(bar);", " ", "\t", "x", "~", "\u0001", "\u007F", "\u6F22", "e\u0301", "\U0001F600", "\u00E9", "\u2028"];
        SpanStyle[] styles = [default, new(Color: Color.FromRgb(0x112233)), new(Color: Color.FromRgb(0x445566), Background: Color.FromRgb(0x778899))];
        var random = new Random(2297);
        var writer = new TextRangeWriter();
        CodeLine line = Make();
        for (int i = 0; i < 2_000; i++)
        {
            var built = new System.Text.StringBuilder();
            int least = i % 50 == 0 ? 10_100 : random.Next(0, 120);
            while (built.Length < least)
            {
                built.Append(pieces[random.Next(pieces.Length)]);
            }

            string text = built.ToString();
            line.Write(text, tabSize: 4);
            (string shown, int[] places) = WrittenOneByOne(text, tabSize: 4);
            Assert.Equal(shown, line.Text.Leaf.Text.ToString());
            Assert.Equal(places, Enumerable.Range(0, text.Length + 1).Select(line.ToShown));

            var tokens = new List<Token>();
            for (int at = random.Next(0, 6); at < text.Length && random.Next(60) > 0; at += random.Next(0, 3))
            {
                int end = Math.Min(text.Length, at + random.Next(0, 9));
                tokens.Add(new Token(at, end - at, (TokenKind)random.Next(styles.Length)));
                at = end;
            }

            Token[] all = [.. tokens];
            line.Look(writer, all, styles, default, default);

            var nested = new TextRangeWriter();
            nested.Reset();
            if (all.Length > 0)
            {
                nested.Open(0, default, -1);
                int drawn = line.FromShown(int.MaxValue);
                foreach (Token token in all.Where(token => token.Start < drawn))
                {
                    nested.Open(line.ToShown(token.Start), styles[(int)token.Kind], -1);
                    nested.Close(line.ToShown(Math.Min(token.End, drawn)));
                }

                nested.Close(shown.Length);
            }

            nested.Finish(shown.Length);
            Assert.Equal(nested.Used, line.Text.Leaf.Ranges is not null);
            if (nested.Used)
            {
                Assert.Equal(nested.Ranges.Paint.ToArray(), line.Text.Leaf.Ranges!.Paint.ToArray());
                Assert.Equal(nested.Ranges.Layout.ToArray(), line.Text.Leaf.Ranges!.Layout.ToArray());
            }
        }
    }

    // The text drawn for a line, and the place in it of each position of the line, from the columns of each character.
    private static (string Shown, int[] Places) WrittenOneByOne(string text, int tabSize)
    {
        int drawn = Math.Min(text.Length, CodeLine.Longest);
        if (drawn < text.Length && char.IsHighSurrogate(text[drawn - 1]))
        {
            drawn--;
        }

        var shown = new System.Text.StringBuilder();
        int[] places = new int[text.Length + 1];
        int column = 0;
        for (int i = 0; i < drawn; )
        {
            int width = CodeColumns.WidthAt(text, i, column, tabSize, out int length);
            for (int k = 0; k < length; k++)
            {
                places[i + k] = shown.Length;
                char c = text[i + k];
                _ =
                    c == '\t'
                        ? shown.Append(' ', width)
                        : shown.Append(
                            c < ' ' ? (char)(0x2400 + c)
                            : c == 0x7F ? '\u2421'
                            : c is '\u0085' or '\u2028' or '\u2029' ? '\uFFFD'
                            : c
                        );
            }

            column += width;
            i += length;
        }

        places.AsSpan(drawn).Fill(shown.Length);
        return (drawn < text.Length ? shown.Append('…').ToString() : shown.ToString(), places);
    }

    private static ReadOnlySpan<LaidGlyph> Glyphs(CodeLine line) => TextCaret.CommittedLayout(line.Text.Leaf) is { } layout ? layout.Glyphs : default;

    // Each character from the glyphs whose cluster is before it: the rule that CodeLine.PlaceCharacters takes a short way to for the
    // characters of one code unit and one glyph.
    private static (float[] Positions, float[] Widths) PlacedOneByOne(CodeLine line, int[] offsets, int end)
    {
        ReadOnlySpan<LaidGlyph> glyphs = Glyphs(line);
        float[] positions = new float[offsets.Length];
        float[] widths = new float[offsets.Length];
        int drawn = line.FromShown(int.MaxValue);
        if (TextCaret.CommittedLayout(line.Text.Leaf) is { Lines: [{ Span.Turned: true }, ..] })
        {
            // Not drawn in the text's order: the glyphs of each character are looked for in the whole line.
            for (int i = 0; i < offsets.Length; i++)
            {
                int from = offsets[i] > drawn ? line.Text.Leaf.Length : line.ToShown(offsets[i]);
                int to =
                    i + 1 == offsets.Length ? int.MaxValue
                    : offsets[i + 1] > drawn ? line.Text.Leaf.Length
                    : line.ToShown(offsets[i + 1]);
                positions[i] = float.NaN;
                float pen = 0;
                foreach (LaidGlyph one in glyphs)
                {
                    if (one.Cluster >= from && one.Cluster < to)
                    {
                        positions[i] = float.IsNaN(positions[i]) ? pen : positions[i];
                        widths[i] += one.Advance;
                    }

                    pen += one.Advance;
                }
            }

            return (positions, widths);
        }

        int glyph = 0;
        float x = 0;
        for (int i = 0; i <= offsets.Length; i++)
        {
            int offset = i < offsets.Length ? offsets[i] : end;
            int shown = offset > drawn ? line.Text.Leaf.Length : line.ToShown(offset);
            for (; glyph < glyphs.Length && glyphs[glyph].Cluster < shown; glyph++)
            {
                x += glyphs[glyph].Advance;
            }

            if (i > 0)
            {
                widths[i - 1] = x - positions[i - 1];
            }

            if (i < offsets.Length)
            {
                positions[i] = x;
            }
        }

        return (positions, widths);
    }

    private static CodeLine Make() => new(Elements.DefaultTextStyle(TextLanguage.FromTag("und")));
}
