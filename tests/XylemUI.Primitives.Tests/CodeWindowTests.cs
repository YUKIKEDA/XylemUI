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
        Assert.False(small.Advance(5_000, 5_020));
        Assert.Equal((0, 10_000, 99_999), (small.First, small.Starts.Length, small.Text.Length));

        TextBuffer buffer = Numbered(50_000);
        var window = new CodeWindow(buffer);
        List<(int First, int Count)> given = [];
        string copy = string.Empty;
        foreach (int top in (int[])[20_000, 20_400, 20_600, 0])
        {
            copy = Settle(window, buffer, top, top + 20, copy);
            given.Add((window.First, window.Starts.Length));
        }

        Assert.Equal([(19_000, 2_021), (19_000, 2_021), (19_600, 2_021), (0, 1_021)], given);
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
    ///   one, or delete much; move the lines on the screen; take steps until none follows.
    ///
    /// Expected:
    /// - After each: the lines on the screen are given; the text is that of the lines, each cut after 10,000 characters while the whole is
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
        string copy = string.Empty;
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
            copy = Settle(window, buffer, top, Math.Min(top + 20, buffer.LineCount - 1), copy);
        }
    }

    // Takes steps until none follows, applying those that name a part to a copy of the text before, and checks what is given then.
    private static string Settle(CodeWindow window, TextBuffer buffer, int top, int bottom, string copy)
    {
        int steps = 0;
        for (bool more = true; more; )
        {
            more = window.Advance(top, bottom);
            string now = window.Text.ToString();
            if (window.Step is { } step)
            {
                Assert.Equal(
                    now,
                    string.Concat(copy.AsSpan(0, step.Start), now.AsSpan(step.Start, step.End - step.Start), copy.AsSpan(step.ReplacedEnd))
                );
            }

            copy = now;
            Assert.True(++steps < 8, "The steps do not end.");
        }

        int last = window.First + window.Starts.Length - 1;
        Assert.True(
            window.First <= top && last >= bottom,
            string.Create(CultureInfo.InvariantCulture, $"{window.First}..{last} for {top}..{bottom}")
        );
        var expected = new StringBuilder();
        var starts = new List<int>();
        for (int line = window.First; line <= last; line++)
        {
            starts.Add(expected.Length);
            int from = buffer.LineStart(line);
            int to = line + 1 < buffer.LineCount ? buffer.LineStart(line + 1) : buffer.Length;
            string whole = buffer.GetText(from, to - from);
            string content = whole.TrimEnd('\r', '\n');
            if (buffer.Length > CodeWindow.Whole && content.Length > CodeLine.Longest)
            {
                int cut = char.IsHighSurrogate(content[CodeLine.Longest - 1]) ? CodeLine.Longest - 1 : CodeLine.Longest;
                whole = content[..cut] + whole[content.Length..];
            }

            _ = expected.Append(whole);
        }

        Assert.Equal(expected.ToString(), copy);
        Assert.Equal(starts, window.Starts.ToArray());
        for (int at = 0; at <= copy.Length; at += 97)
        {
            int there = window.ToBuffer(at);
            Assert.InRange(there, 0, buffer.Length);
            if (at == copy.Length || copy[at] is not ('\r' or '\n'))
            {
                Assert.Equal(at, window.FromBuffer(there));
            }
        }

        return copy;
    }

    private static TextBuffer Numbered(int lines) =>
        new(string.Join('\n', Enumerable.Range(0, lines).Select(i => i.ToString("D9", CultureInfo.InvariantCulture))));
}
