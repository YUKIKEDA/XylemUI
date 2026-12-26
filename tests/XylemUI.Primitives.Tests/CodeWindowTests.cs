using System.Globalization;
using System.Text;
using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// The lines of a code field that assistive technology reads (row DV3, design §13.1, "コードの欄", "読み上げる範囲"). It reads no font, so
// it runs on every OS.
public sealed class CodeWindowTests
{
    /// <summary>
    /// A text of up to 100,000 code units is given whole, and a longer one as the lines around those on the screen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts of lines of nine characters and LF: 10,000 lines, which are 100,000 code units less the last LF, and 50,000 lines.
    ///
    /// Steps:
    /// - Ask for the lines around lines 20,000 to 20,020 of the long text, then with those on the screen moved by 400, by 600, and to
    ///   the start; ask the short text at line 5,000. Take steps until none follows, applying each to a copy of the text before it.
    ///
    /// Expected:
    /// - The short text is whole. The long one gives 1,000 lines before and after, stays while 500 are left, and then moves; at the start
    ///   it gives lines 0 to 1,020. Each step that names a part changes that part alone.
    /// </remarks>
    [Fact]
    public void Advance_GivesTheWholeOrTheLinesAroundTheScreen()
    {
        var small = new CodeWindow(Numbered(10_000));
        Assert.False(small.Advance(5_000, 5_020, 0));
        Assert.Equal((0, 10_000, 99_999), (small.First, small.Starts.Length, small.Text.Length));

        TextBuffer buffer = Numbered(50_000);
        var window = new CodeWindow(buffer);
        List<(int First, int Count)> given = [];
        var copy = new Copy();
        foreach (int top in (int[])[20_000, 20_400, 20_600, 0])
        {
            Settle(window, buffer, top, top + 20, top, copy);
            given.Add((window.First, window.Starts.Length));
        }

        Assert.Equal([(19_000, 2_021), (19_000, 2_021), (19_600, 2_021), (0, 1_021)], given);
    }

    /// <summary>
    /// While the caret is away from the screen, its line is given with those around it, and one line stands for those between.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 50,000 lines of nine characters and LF, the caret at line 10,000.
    ///
    /// Steps:
    /// - Move the lines on the screen from the caret's to 1,200 lines below it, to line 20,000, back to 11,200, and to the caret. Then
    ///   from line 20,000 again, delete a line between the two parts.
    ///
    /// Expected:
    /// - One part while the lines around both meet, then lines 9,500 to 10,500, the line with the ellipsis, and lines 19,000 to 21,020. A
    ///   place in that line is the start of the first line left out, and the places of the lines left out are its start; its row and
    ///   those after it are the lines' numbers. The deletion moves the rows after it by one, and the text stays.
    /// </remarks>
    [Fact]
    public void Advance_GivesTheCaretsLinesToo_WithALineForThoseBetween()
    {
        TextBuffer buffer = Numbered(50_000);
        var window = new CodeWindow(buffer);
        int lines = buffer.LineCount;
        buffer.Changed += change =>
        {
            window.Changed(LineChange.Of(buffer, change, lines));
            lines = buffer.LineCount;
        };
        List<(int Count, int LastRow)> given = [];
        var copy = new Copy();
        foreach (int top in (int[])[10_000, 11_200, 20_000, 11_200, 10_000, 20_000])
        {
            Settle(window, buffer, top, top + 20, 10_000, copy);
            given.Add((window.Starts.Length, window.Rows[^1]));
        }

        Assert.Equal((9_500, 1_001 + 1 + 2_021, 21_020 - 9_500), (window.First, given[^1].Count, given[^1].LastRow));
        Assert.All((int[])[0, 1, 3, 4], i => Assert.Equal(given[i].Count - 1, given[i].LastRow));
        Assert.Equal(given[2], given[^1]);
        int gap = window.Starts[1_001];
        Assert.Equal(CodeWindow.Gap, copy.Text.Slice(gap, CodeWindow.Gap.Length));
        Assert.Equal((1_001, 9_500), (window.Rows[1_001], window.Rows[1_002]));
        Assert.Equal((buffer.LineStart(10_501), gap), (window.ToBuffer(gap + 1), window.FromBuffer(buffer.LineStart(15_000) + 3)));

        buffer.Replace(buffer.LineStart(15_000), 10, []);
        string before = copy.Text.ToString();
        Settle(window, buffer, 19_999, 20_019, 10_000, copy);
        Assert.Equal(before, copy.Text);
        Assert.Equal((21_019 - 9_500, 9_499), (window.Rows[^1], window.Rows[1_002]));
    }

    /// <summary>
    /// The 20 lines on each side of the caret are given however long they are, at every line the caret comes to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 300 lines of 10,000 characters and LF, the caret at line 100; the screen at the caret, or at line 250.
    ///
    /// Steps:
    /// - Move the caret down by a line, 60 times, the screen with it in the first case; take steps until none follows after each.
    ///
    /// Expected:
    /// - Each time every line from 20 above the caret to 20 below it is given, and no more than 41 of them and those of the screen with
    ///   50,000 characters on each side.
    /// </remarks>
    /// <param name="away">Whether the screen is away from the caret.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Advance_GivesTheLinesNearTheCaret_HoweverLong(bool away)
    {
        var buffer = new TextBuffer(string.Join('\n', Enumerable.Repeat(new string('w', 10_000), 300)));
        var window = new CodeWindow(buffer);
        string copy = string.Empty;
        for (int caret = 100; caret <= 160; caret++)
        {
            int top = away ? 250 : caret;
            copy = Settle(window, buffer, top, top + 2, caret, copy);
            for (int line = caret - CodeWindow.Near; line <= caret + CodeWindow.Near; line++)
            {
                Assert.Equal(line, window.First + window.Rows[window.IndexOf(line)]);
            }

            Assert.InRange(window.Starts.Length, 41, away ? 41 + 1 + 3 + 10 : 61);
        }
    }

    /// <summary>
    /// The lines given follow the text through random edits and scrolls, and a place in them goes to the whole text and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of about 150,000 code units with lines that end in LF, CR LF, and CR, some empty, and one of 25,000 characters; a
    ///   random generator with the seed given.
    ///
    /// Steps:
    /// - 300 times: replace a random range near the lines on the screen, near the start, or anywhere with a random text, at times a long
    ///   one, or delete much; move the lines on the screen, and the caret with them or anywhere; take
    ///   steps until none follows.
    ///
    /// Expected:
    /// - After each: the lines on the screen and the caret's are given; the text is that of the lines, each cut after 10,000 characters while the whole is
    ///   longer than 100,000 code units; each step that names a part changes that part alone; a place in the text given goes to the
    ///   whole text and back to itself, but for one inside the line break after a cut.
    /// </remarks>
    /// <param name="seed">The random generator's seed.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Advance_FollowsRandomEdits(int seed)
    {
        var random = new Random(seed);
        string[] pieces = ["a", "word ", "\n", "\r\n", "\r", "\t", "\U0001F600", "x\ny\nz", new string('k', 300), "\n\n\n"];
        var text = new StringBuilder();
        while (text.Length < 125_000)
        {
            _ = text.Append(pieces[random.Next(pieces.Length)]);
        }

        _ = text.Append(new string('L', 9_999)).Append("\U0001F600").Append(new string('m', 15_000)).Append("\r\nend");
        var buffer = new TextBuffer(text.ToString());
        var window = new CodeWindow(buffer);
        int lines = buffer.LineCount;
        buffer.Changed += change =>
        {
            window.Changed(LineChange.Of(buffer, change, lines));
            lines = buffer.LineCount;
        };
        int top = 0;
        int caret = 0;
        var copy = new Copy();
        for (int i = 0; i < 300; i++)
        {
            int near = random.Next(3) switch
            {
                0 => buffer.LineStart(Math.Min(top, buffer.LineCount - 1)),
                1 => 0,
                _ => random.Next(buffer.Length + 1),
            };
            int start = Math.Min(buffer.Length, near + random.Next(50));
            int length = Math.Min(buffer.Length - start, random.Next(20) == 0 ? random.Next(60_000) : random.Next(5));
            string piece = random.Next(15) == 0 ? string.Concat(Enumerable.Repeat("a line of text\n", 2_000)) : pieces[random.Next(pieces.Length)];
            buffer.Replace(start, length, piece);
            top = random.Next(4) == 0 ? random.Next(buffer.LineCount) : Math.Clamp(top + random.Next(-300, 300), 0, buffer.LineCount - 1);
            caret = random.Next(3) switch
            {
                0 => top,
                1 => random.Next(buffer.LineCount),
                _ => Math.Min(caret, buffer.LineCount - 1),
            };
            Settle(window, buffer, top, Math.Min(top + 20, buffer.LineCount - 1), caret, copy);
        }
    }

    // Takes steps until none follows, applying those that name a part to a copy of the text before, and checks what is given then.
    private static void Settle(CodeWindow window, TextBuffer buffer, int top, int bottom, int caret, Copy copy)
    {
        int steps = 0;
        for (bool more = true; more; )
        {
            more = window.Advance(top, bottom, caret);
            if (window.Step is { } step)
            {
                copy.Replace(step.Start, step.ReplacedEnd, window.Text[step.Start..step.End]);
                Assert.True(copy.Text.SequenceEqual(window.Text), "The step changed another part than the one it names.");
            }
            else
            {
                copy.Replace(0, copy.Text.Length, window.Text);
            }

            Assert.True(++steps < 12, "The steps do not end.");
        }

        // Every line from the screen's first to its last and the caret's are given, and a line stands for others where the rows skip.
        ReadOnlySpan<int> rows = window.Rows;
        int last = window.First + rows[^1];
        for (int line = top; line <= bottom; line++)
        {
            Assert.Equal(line, window.First + rows[window.IndexOf(line)]);
        }

        Assert.Equal(caret, window.First + rows[window.IndexOf(caret)]);
        Assert.True(
            window.FromBuffer(buffer.LineStart(caret)) == window.Starts[window.IndexOf(caret)],
            string.Create(CultureInfo.InvariantCulture, $"The caret's line {caret} is not at its place, for {window.First}..{last}.")
        );
        int gaps = 0;
        ReadOnlySpan<char> given = copy.Text;
        int length = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            int line = window.First + rows[i];
            Assert.Equal(length, window.Starts[i]);
            if (i + 1 < rows.Length && rows[i + 1] != rows[i] + 1)
            {
                gaps++;
                Assert.Equal(CodeWindow.Gap, given.Slice(length, CodeWindow.Gap.Length));
                length += CodeWindow.Gap.Length;
                continue;
            }

            int from = buffer.LineStart(line);
            int to = line + 1 < buffer.LineCount ? buffer.LineStart(line + 1) : buffer.Length;
            ReadOnlySpan<char> whole = copy.Line(buffer, from, to);
            ReadOnlySpan<char> content = whole.TrimEnd("\r\n");
            ReadOnlySpan<char> end = whole[content.Length..];
            if (buffer.Length > CodeWindow.Whole && content.Length > CodeLine.Longest)
            {
                content = content[..(char.IsHighSurrogate(content[CodeLine.Longest - 1]) ? CodeLine.Longest - 1 : CodeLine.Longest)];
            }

            if (!given[length..].StartsWith(content) || !given[(length + content.Length)..].StartsWith(end))
            {
                Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"The text of line {line} is not the buffer's."));
            }

            length += content.Length + end.Length;
        }

        Assert.InRange(gaps, 0, 1);
        Assert.Equal((given.Length, rows.Length), (length, window.Starts.Length));
        for (int at = 0; at <= given.Length; at += 97)
        {
            int there = window.ToBuffer(at);
            Assert.InRange(there, 0, buffer.Length);
            if (at == given.Length || given[at] is not ('\r' or '\n' or '\u2026'))
            {
                Assert.Equal(at, window.FromBuffer(there));
            }
        }
    }

    private static TextBuffer Numbered(int lines) =>
        new(string.Join('\n', Enumerable.Range(0, lines).Select(i => i.ToString("D9", CultureInfo.InvariantCulture))));

    // A copy of the text given, and room for one line of the buffer. They are used again for every check: these texts are longer than
    // 85,000 bytes, and a string for each starts background collections, which add bytes to the tests that count allocations beside
    // this one (PerformanceAssert.EndBackgroundGc).
    private sealed class Copy
    {
        private char[] _text = new char[1_000_000];
        private char[] _line = new char[100_000];
        private int _length;

        public ReadOnlySpan<char> Text => _text.AsSpan(0, _length);

        public void Replace(int start, int end, ReadOnlySpan<char> piece)
        {
            int length = _length - (end - start) + piece.Length;
            if (length > _text.Length)
            {
                Array.Resize(ref _text, 2 * length);
            }

            _text.AsSpan(end, _length - end).CopyTo(_text.AsSpan(start + piece.Length));
            piece.CopyTo(_text.AsSpan(start));
            _length = length;
        }

        public ReadOnlySpan<char> Line(TextBuffer buffer, int start, int end)
        {
            if (end - start > _line.Length)
            {
                _line = new char[2 * (end - start)];
            }

            buffer.CopyTo(start, _line.AsSpan(0, end - start));
            return _line.AsSpan(0, end - start);
        }
    }
}
