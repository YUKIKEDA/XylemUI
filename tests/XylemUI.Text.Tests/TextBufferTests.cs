using System.Text;

namespace XylemUI.Text.Tests;

/// <summary>
/// Tests of <see cref="TextBuffer"/> and <see cref="TextBufferSnapshot"/> (design §13.1, "大きな文字の入れ物").
/// </summary>
public class TextBufferTests
{
    // Letters, both kinds of line end and their pair, and both halves of a surrogate pair, which edits also leave alone.
    private static readonly string[] Pieces = ["a", "bc", "あ", "\n", "\r", "\r\n", "\U0001F600", "\uD83D", "\uDE00", "word and word"];

    /// <summary>
    /// After any row of edits, the buffer says the same of its text as the string with the same edits.
    /// </summary>
    /// <param name="chunk">The most code units of a chunk: small, so that the edits cut and join chunks at every offset.</param>
    /// <remarks>
    /// Preconditions:
    /// - A buffer of 200 random pieces: letters, LF, CR, CR LF, surrogate pairs, and halves of them.
    ///
    /// Steps:
    /// - 1,500 times, replace a random part (often empty, sometimes long) with up to 6 random pieces, or with 300. Compare the text, its
    ///   length, its number of lines, the start of every line, the line of every offset, and a random part, with those of a string
    ///   edited in the same way; check the tree.
    ///
    /// Expected:
    /// - The same after each edit; a tree of one depth, with branches at least half full, and no chunk too long, too short, or with an
    ///   edge inside a CR LF or a surrogate pair.
    /// </remarks>
    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(32)]
    public void RandomEdits_SayTheSameAsAString(int chunk)
    {
        var random = new Random(chunk);
        string model = Some(random, 200);
        var buffer = new TextBuffer(model, chunk);
        AssertSame(model, buffer, chunk, random);
        for (int i = 0; i < 1_500; i++)
        {
            int start = random.Next(model.Length + 1);
            int length = random.Next(16) switch
            {
                < 8 => 0,
                < 15 => random.Next(Math.Min(8, model.Length - start) + 1),
                _ => random.Next(Math.Min(400, model.Length - start) + 1),
            };
            string text = Some(random, random.Next(40) == 0 ? 300 : random.Next(7));
            model = string.Concat(model.AsSpan(0, start), text, model.AsSpan(start + length));
            buffer.Replace(start, length, text);
            AssertSame(model, buffer, chunk, random);
        }

        buffer.Replace(0, buffer.Length, []);
        AssertSame(string.Empty, buffer, chunk, random);
    }

    /// <summary>
    /// A line end made of a CR and an LF that two edits put side by side is one line end, and is two again when they are parted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A buffer of 64 letters in chunks of 8.
    ///
    /// Steps:
    /// - At every offset: put a CR in, then an LF after it; then a letter between the two; then take the three out.
    ///
    /// Expected:
    /// - 2 lines after the CR, 2 after the LF, 3 with the letter between, and 1 at the end. The second line starts after the LF.
    /// </remarks>
    [Fact]
    public void ReturnAndFeedPutSideBySide_AreOneLineEnd()
    {
        var buffer = new TextBuffer(new string('a', 64), 8);
        for (int at = 0; at <= 64; at++)
        {
            buffer.Replace(at, 0, "\r");
            Assert.Equal(2, buffer.LineCount);
            buffer.Replace(at + 1, 0, "\n");
            Assert.Equal(2, buffer.LineCount);
            Assert.Equal(at + 2, buffer.LineStart(1));
            Assert.Equal(0, buffer.LineAt(at + 1));
            buffer.Replace(at + 1, 0, "b");
            Assert.Equal(3, buffer.LineCount);
            buffer.Replace(at, 3, []);
            Assert.Equal(1, buffer.LineCount);
        }
    }

    /// <summary>
    /// A snapshot keeps its text while the buffer is edited, and another thread may read it meanwhile.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A buffer of 20,000 numbered lines.
    ///
    /// Steps:
    /// - Take a snapshot; on another thread, read its lines and its whole text over and over. Meanwhile make 20,000 edits at random
    ///   places. Take a second snapshot, edit once more, and read both.
    ///
    /// Expected:
    /// - The other thread always reads the first text. The first snapshot has it at the end too; the second has the text before the last
    ///   edit; and a snapshot is the same object until an edit.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Snapshot_KeepsItsText()
    {
        string text = string.Concat(Enumerable.Range(0, 20_000).Select(static i => $"line {i}\n"));
        var buffer = new TextBuffer(text);
        TextBufferSnapshot first = buffer.Snapshot();
        Assert.Same(first, buffer.Snapshot());
        using var stop = new CancellationTokenSource();
        Task<int> reads = Task.Run(
            () =>
            {
                int count = 0;
                while (count == 0 || !stop.IsCancellationRequested)
                {
                    int line = (int)((count * 7919L) % 20_000);
                    Assert.Equal($"line {line}\n", first.GetText(first.LineStart(line), first.LineStart(line + 1) - first.LineStart(line)));
                    Assert.True(count % 100 != 0 || first.GetText(0, first.Length) == text);
                    count++;
                }

                return count;
            },
            TestContext.Current.CancellationToken
        );
        var random = new Random(1);
        for (int i = 0; i < 20_000; i++)
        {
            buffer.Replace(random.Next(buffer.Length - 20), random.Next(20), "x\n");
        }

        await stop.CancelAsync();
        Assert.True(await reads > 0);
        TextBufferSnapshot second = buffer.Snapshot();
        string before = buffer.GetText(0, buffer.Length);
        buffer.Replace(0, 0, "y");
        Assert.NotSame(second, buffer.Snapshot());
        Assert.Equal(text, first.GetText(0, first.Length));
        Assert.Equal(before, second.GetText(0, second.Length));
        Assert.Equal("y" + before, buffer.GetText(0, buffer.Length));
    }

    /// <summary>
    /// Reading allocates nothing, and a character typed into a long text allocates no more than into a short one, but for the few
    /// branches above its chunk.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A buffer of 1,000,000 code units in lines of 50, read and edited once, so that what runs is compiled.
    ///
    /// Steps:
    /// - Count the bytes this thread allocates over 1,000 reads each of a line's start, an offset's line, and 100 code units copied out;
    ///   then over one character typed in the middle.
    ///
    /// Expected:
    /// - 0 bytes for the reads; at most 4 KB for the character: one chunk (1 KB) and 4 branches with 16 children (about 0.3 KB each).
    /// </remarks>
    [Fact]
    public void Reading_AllocatesNothing_AndTypingLittle()
    {
        string line = new string('a', 49) + "\n";
        var buffer = new TextBuffer(string.Concat(Enumerable.Repeat(line, 20_000)));
        _ = Read(buffer);
        buffer.Replace(500_010, 0, "b");

        long start = GC.GetAllocatedBytesForCurrentThread();
        int sum = Read(buffer);
        long read = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        buffer.Replace(500_011, 0, "b");
        long typed = GC.GetAllocatedBytesForCurrentThread() - start;

        Assert.NotEqual(0, sum);
        Assert.Equal(0, read);
        Assert.InRange(typed, 1, 4_096);

        static int Read(TextBuffer buffer)
        {
            Span<char> part = stackalloc char[100];
            int sum = 0;
            for (int i = 0; i < 1_000; i++)
            {
                sum += buffer.LineStart(i * 20) + buffer.LineAt(i * 1_000);
                buffer.CopyTo(i * 999, part);
                sum += part[^1];
            }

            return sum;
        }
    }

    /// <summary>
    /// Each change is told once, after it is made; an edit that changes nothing is not; and a handler cannot change the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A buffer "abc" with a handler that keeps the changes and the text at each.
    ///
    /// Steps:
    /// - Replace "b" with "xyz"; replace nothing with nothing. Add a handler that edits, and edit; take it off, and edit again.
    ///
    /// Expected:
    /// - (1, 1, 3) with "axyzc", and nothing for the second. The handler's edit throws <see cref="InvalidOperationException"/>, and the
    ///   edits after it work.
    /// </remarks>
    [Fact]
    public void Changed_TellsEachChange()
    {
        var buffer = new TextBuffer("abc");
        List<(TextBufferChange Change, string Text)> told = [];
        buffer.Changed += change => told.Add((change, buffer.GetText(0, buffer.Length)));

        buffer.Replace(1, 1, "xyz");
        buffer.Replace(2, 0, []);
        Assert.Equal([(new TextBufferChange(1, 1, 3), "axyzc")], told);
        Assert.Equal((2, 4), (told[0].Change.OldEnd, told[0].Change.NewEnd));

        buffer.Changed += Edit;
        _ = Assert.Throws<InvalidOperationException>(() => buffer.Replace(0, 1, []));
        buffer.Changed -= Edit;
        buffer.Replace(0, 0, "b");
        Assert.Equal("bxyzc", buffer.GetText(0, buffer.Length));

        void Edit(TextBufferChange change) => buffer.Replace(0, 0, "z");
    }

    /// <summary>
    /// An empty buffer has one line, and offsets and lines outside a text are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty buffer, and one of "a\nb".
    ///
    /// Steps:
    /// - Read the first; read and edit the second one past each end.
    ///
    /// Expected:
    /// - Length 0, 1 line at 0. Each read or edit outside throws <see cref="ArgumentOutOfRangeException"/>, and the text stays.
    /// </remarks>
    [Fact]
    public void OutsideTheText_IsRefused()
    {
        var empty = new TextBuffer();
        Assert.Equal((0, 1, 0, 0, string.Empty), (empty.Length, empty.LineCount, empty.LineStart(0), empty.LineAt(0), empty.GetText(0, 0)));

        var buffer = new TextBuffer("a\nb");
        Action[] outside =
        [
            () => buffer.LineStart(-1),
            () => buffer.LineStart(2),
            () => buffer.LineAt(-1),
            () => buffer.LineAt(4),
            () => buffer.GetText(-1, 1),
            () => buffer.GetText(2, 2),
            () => buffer.GetText(0, -1),
            () => buffer.CopyTo(3, new char[1]),
            () => buffer.CopyTo(-1, new char[1]),
            () => buffer.Replace(-1, 0, "x"),
            () => buffer.Replace(3, 1, "x"),
            () => buffer.Replace(0, -1, "x"),
        ];
        Assert.All(outside, static read => Assert.Throws<ArgumentOutOfRangeException>(read));
        Assert.Equal("a\nb", buffer.GetText(0, 3));
    }

    private static string Some(Random random, int pieces)
    {
        var text = new StringBuilder();
        for (int i = 0; i < pieces; i++)
        {
            _ = text.Append(Pieces[random.Next(Pieces.Length)]);
        }

        return text.ToString();
    }

    private static void AssertSame(string model, TextBuffer buffer, int chunk, Random random)
    {
        Assert.Equal(model.Length, buffer.Length);
        Assert.Equal(model, buffer.GetText(0, buffer.Length));

        List<int> starts = [0];
        for (int i = 0; i < model.Length; i++)
        {
            if (model[i] == '\n' || (model[i] == '\r' && (i + 1 == model.Length || model[i + 1] != '\n')))
            {
                starts.Add(i + 1);
            }
        }

        Assert.Equal(starts.Count, buffer.LineCount);
        int line = 0;
        for (int offset = 0; offset <= model.Length; offset++)
        {
            if (line + 1 < starts.Count && starts[line + 1] == offset)
            {
                line++;
                Assert.Equal(offset, buffer.LineStart(line));
            }

            // Not Assert.Equal for each offset: it would make up most of the test's time.
            if (buffer.LineAt(offset) != line)
            {
                Assert.Fail($"Offset {offset} is in line {line}, not {buffer.LineAt(offset)}.");
            }
        }

        int start = random.Next(model.Length + 1);
        char[] part = new char[random.Next(model.Length - start + 1)];
        buffer.CopyTo(start, part);
        Assert.Equal(model.AsSpan(start, part.Length), part);

        char last = '\0';
        CheckNode(buffer.Root, chunk, isRoot: true, ref last);
    }

    private static void CheckNode(RopeNode node, int chunk, bool isRoot, ref char last)
    {
        if (node is RopeLeaf leaf)
        {
            Assert.Equal(0, leaf.Height);
            Assert.InRange(leaf.Length, isRoot ? 0 : chunk / 4, chunk);
            if (leaf.Length > 0)
            {
                Assert.False(last == '\r' && leaf.Text[0] == '\n');
                Assert.False(char.IsHighSurrogate(last) && char.IsLowSurrogate(leaf.Text[0]));
                last = leaf.Text[^1];
            }

            return;
        }

        var branch = (RopeBranch)node;
        Assert.InRange(branch.Children.Length, isRoot ? 2 : RopeBranch.Fewest, RopeBranch.Most);
        int length = 0;
        int breaks = 0;
        foreach (RopeChild child in branch.Children)
        {
            Assert.Equal(branch.Height - 1, child.Node.Height);
            Assert.Equal((child.Node.Length, child.Node.Breaks), (child.Length, child.Breaks));
            length += child.Length;
            breaks += child.Breaks;
            CheckNode(child.Node, chunk, isRoot: false, ref last);
        }

        Assert.Equal((length, breaks), (branch.Length, branch.Breaks));
    }
}
