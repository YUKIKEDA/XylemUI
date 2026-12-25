using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// The states a code field reads its lines from (row DV3, design §13.1, "文書とコードの表示", "色分け"): how far an edit is read again, the
// parts read on the pool, the limit, and a tokenizer that throws. The pool and the UI thread's queue are the test's own.
public sealed class CodeTokensTests
{
    /// <summary>
    /// After an edit, the lines are read again from the edited one to the first that ends in the state it ended in before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 100 lines "x", all read; a tokenizer whose state is whether a comment is open ("/*" opens, "*/" closes).
    ///
    /// Steps:
    /// - Write "y" in line 10 and read on; open a comment in line 20 and read on; close it in line 30 and read on; take lines 40 to
    ///   49 away and read on.
    ///
    /// Expected:
    /// - 2 lines read (the line before the change's first character is counted in only at a line's start), 80 lines (the comment goes
    ///   to the end), the lines from 30 to the end, and a few lines; after each, every state is what reading the whole text gives.
    /// </remarks>
    [Fact]
    public void AfterAnEdit_LinesAreReadToTheFirstThatEndsAsBefore()
    {
        var tokenizer = new Comments();
        var buffer = new TextBuffer(string.Join('\n', Enumerable.Repeat("x", 100)));
        var tokens = new CodeTokens(buffer, tokenizer, new TokenizeLimit(1_000_000, 1_000), static () => { });
        Follow(buffer, tokens);
        tokens.Advance(100);
        var reads = new List<int>();

        Edit(buffer.LineStart(10) + 1, 0, "y");
        Edit(buffer.LineStart(20) + 1, 0, "/*");
        Edit(buffer.LineStart(30) + 1, 0, "*/");
        Edit(buffer.LineStart(40) + 1, buffer.LineStart(50) - buffer.LineStart(40), string.Empty);

        Assert.InRange(reads[0], 1, 3);
        Assert.InRange(reads[1], 79, 81);
        Assert.InRange(reads[2], 69, 71);
        Assert.InRange(reads[3], 1, 3);

        void Edit(int start, int length, string text)
        {
            tokenizer.Lines = 0;
            buffer.Replace(start, length, text);
            tokens.Advance(buffer.LineCount);
            reads.Add(tokenizer.Lines);
            AssertStates(buffer, tokens);
        }
    }

    /// <summary>
    /// Edits of any kind, read on after some of them and only partly after others, leave the states that reading the whole text gives.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 60 lines, and a seeded random sequence of 600 edits that add and take away lines and comment marks.
    ///
    /// Steps:
    /// - After each edit, read up to a random line, or nothing.
    ///
    /// Expected:
    /// - Every state known is what reading the whole text gives.
    /// </remarks>
    /// <param name="seed">The seed.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomEdits_LeaveTheStatesOfTheWholeText(int seed)
    {
        var random = new Random(seed);
        string[] parts = ["x", "/*", "*/", "\n", "\r\n", "a\nb\nc", "\r"];
        var buffer = new TextBuffer(string.Join('\n', Enumerable.Repeat("x", 60)));
        var tokens = new CodeTokens(buffer, new Comments(), new TokenizeLimit(1_000_000, 1_000), static () => { });
        Follow(buffer, tokens);
        for (int i = 0; i < 600; i++)
        {
            int start = random.Next(buffer.Length + 1);
            int length = random.Next(3) == 0 ? random.Next(Math.Min(20, buffer.Length - start) + 1) : 0;
            buffer.Replace(start, length, parts[random.Next(parts.Length)]);
            if (random.Next(3) > 0)
            {
                tokens.Advance(random.Next(buffer.LineCount + 1));
            }

            AssertStates(buffer, tokens);
        }
    }

    /// <summary>
    /// The lines a frame does not reach are read in parts on the pool; a part read before an edit is thrown away and read again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 5,000 lines, none read; a pool and a UI queue that run when the test says.
    ///
    /// Steps:
    /// - Ask to go on; run the pool; open a comment in line 0; run the UI queue; then run both until nothing is left.
    ///
    /// Expected:
    /// - Nothing is known after the first part, which is of the text before the edit; at the end all lines are known, with the comment
    ///   open to the last.
    /// </remarks>
    [Fact]
    public void Continue_ReadsInParts_AndThrowsAwayWhatAnEditMadeOld()
    {
        var buffer = new TextBuffer(string.Join('\n', Enumerable.Repeat("x", 5_000)));
        var ui = new QueueContext();
        var pool = new Queue<Action>();
        int told = 0;
        var tokens = new CodeTokens(buffer, new Comments(), new TokenizeLimit(1_000_000, 10_000), () => told++) { Worker = pool.Enqueue };
        Follow(buffer, tokens);
        ui.Run(() =>
        {
            tokens.Continue();
            pool.Dequeue()();
            buffer.Replace(0, 0, "/*");
            ui.Drain();
            Assert.Equal(0, tokens.Done);
            while (pool.TryDequeue(out Action? work))
            {
                work();
                ui.Drain();
            }
        });

        Assert.Equal(5_000, tokens.Done);
        Assert.True(told >= 3);
        AssertStates(buffer, tokens);
        Assert.True(tokens.TryStateBefore(4_999, out object? last));
        Assert.Equal(true, last);
    }

    /// <summary>
    /// A text past the limit is not read, and is again when an edit brings it back under the limit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A limit of 3 lines and 100 characters; a text of 4 lines.
    ///
    /// Steps:
    /// - Read on; take one line away; read on; add 100 characters; read on.
    ///
    /// Expected:
    /// - Not active and no line read; active with all 3 read; not active, with none known.
    /// </remarks>
    [Fact]
    public void PastTheLimit_NothingIsRead()
    {
        var tokenizer = new Comments();
        var buffer = new TextBuffer("a\nb\nc\nd");
        var tokens = new CodeTokens(buffer, tokenizer, new TokenizeLimit(100, 3), static () => { });
        Follow(buffer, tokens);

        tokens.Advance(4);
        (bool, int) before = (tokens.Active, tokenizer.Lines);
        buffer.Replace(5, 2, string.Empty);
        tokens.Advance(3);
        (bool, int) under = (tokens.Active, tokens.Done);
        buffer.Replace(0, 0, new string('x', 100));
        tokens.Advance(3);

        Assert.Equal((false, 0), before);
        Assert.Equal((true, 3), under);
        Assert.Equal((false, 0), (tokens.Active, tokens.Done));
    }

    /// <summary>
    /// A line of more than 20,000 characters is not given to the tokenizer and passes on the state it was given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three lines: "/*", 20,001 characters that end in "*/", and "x".
    ///
    /// Steps:
    /// - Read each.
    ///
    /// Expected:
    /// - The tokenizer reads 2 lines, the last from an open comment.
    /// </remarks>
    [Fact]
    public void ALineTooLong_PassesTheStateOn()
    {
        var tokenizer = new Comments();
        var buffer = new TextBuffer("/*\n" + new string('x', CodeTokens.LongestLine - 1) + "*/\nx");
        var tokens = new CodeTokens(buffer, tokenizer, new TokenizeLimit(1_000_000, 10), static () => { });

        for (int line = 0; line < 3; line++)
        {
            _ = tokens.Tokenize(line);
        }

        Assert.Equal(2, tokenizer.Lines);
        Assert.True(tokens.TryStateBefore(2, out object? before));
        Assert.Equal(true, before);
    }

    // Compares the states known with those of the whole text read from its start.
    private static void AssertStates(TextBuffer buffer, CodeTokens tokens)
    {
        var whole = new Comments();
        object? state = null;
        var list = new TokenList();
        for (int line = 0; line < tokens.Done; line++)
        {
            Assert.True(tokens.TryStateBefore(line, out object? before));
            Assert.Equal(state, before);
            int start = buffer.LineStart(line);
            int end = line + 1 < buffer.LineCount ? buffer.LineStart(line + 1) : buffer.Length;
            var writer = new TokenWriter(list, end - start);
            state = whole.Tokenize(buffer.GetText(start, end - start).AsSpan().TrimEnd("\r\n"), state, ref writer);
        }
    }

    private static void Follow(TextBuffer buffer, CodeTokens tokens)
    {
        int count = buffer.LineCount;
        buffer.Changed += change =>
        {
            tokens.Changed(LineChange.Of(buffer, change, count));
            count = buffer.LineCount;
        };
    }

    // Comments from "/*" to "*/" over lines: the state is whether one is open.
    private sealed class Comments : LineTokenizer
    {
        private static readonly object Open = true;

        public int Lines { get; set; }

        public override object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens)
        {
            Lines++;
            tokens.Add(0, line.Length, state is null ? TokenKind.Text : TokenKind.Comment);
            int open = line.LastIndexOf("/*");
            int close = line.LastIndexOf("*/");
            return open > close ? Open
                : close >= 0 ? null
                : state;
        }
    }

    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state) => _posts.Enqueue((d, state));

        public void Drain()
        {
            while (_posts.TryDequeue(out (SendOrPostCallback Callback, object? State) post))
            {
                post.Callback(post.State);
            }
        }

        // Runs with this as the current context.
        public void Run(Action body)
        {
            SynchronizationContext? before = Current;
            SetSynchronizationContext(this);
            try
            {
                body();
            }
            finally
            {
                SetSynchronizationContext(before);
            }
        }
    }
}
