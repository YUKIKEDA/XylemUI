using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of a code field over many lines (row DV3, design §13.1, "文書とコードの表示", "コードの欄"), with no window: a field of 800 x
// 800 with 40 lines of 20 px on the screen, line numbers, and a tokenizer that tells words, numbers, strings, and comments over
// lines, over a text of N lines of C#-like code of 0 to 60 characters, in the Windows fonts at 14 px. All lines are read by the
// tokenizer before the samples. Each sample is an input and the frame after it, after 20 unmeasured, of 400:
//
// - type_: a character typed in the middle of the text; then an untimed Backspace.
// - enter_: Enter there; then an untimed Control+Z.
// - scroll3_: a scroll by 3 lines, so that 3 lines come in; scroll_page_: by 40 lines, so that all are new.
// - paint_: the same lines drawn again.
// - widen_: a character typed in the widest line, which makes the box of the text wider with each.
// - down_: the caret walked on from the start by one line a sample, which scrolls the field once the caret is past the lines shown; over
//   fewer than 420 lines it stops at the last.
// - type_end_ (--long): a character typed at the end of a line, where type_ types near its start; then an untimed Backspace.
//
// With --long each line has 10,000 characters: the most a line gives to assistive technology, for the most lines given around the caret.
// With --find T the bar that finds a text is open on T, and the focus is in the text: type_, scroll3_, and paint_ alone, each after the
// search of the one before is done; and search_, one search of the whole text, which a thread of the pool makes after each edit.
// matches is their number.
// With --mixed, five of every nine lines have Hebrew words, in comments and strings, and so has each of the long lines of --long.
// *_us is the whole of a sample; *_input_us_p50 the delivery of its input; *_bytes the bytes it allocates on this thread, the median.
// With --a11y the tree for assistive technology is active, and each frame makes the update AccessKit takes, freed at once: no
// adapter and no client. *_nodes is the number of nodes of the last sample's update.
// make_ms is the time from the text to the first frame; read_ms from there until the tokenizer has read all lines.
internal static class CodeFieldCost
{
    private const int Samples = 400;
    private const int Warm = 20;
    private const float LineHeight = 20;

    private static readonly string[] Code =
    [
        "    /// The start of the line in the text.",
        "    public int LineStart(int line)",
        "    {",
        "        if (line == 0 || _starts is null) { return 0; }",
        string.Empty,
        "        /* The rope keeps the number of breaks",
        "           below each node. */",
        "        return _root.Find(line, \"the line\") + 1;",
        "    }",
    ];

    // The same with Hebrew words.
    private static readonly string[] MixedCode =
    [
        "    /// \u05EA\u05D7\u05D9\u05DC\u05EA \u05D4\u05E9\u05D5\u05E8\u05D4 in the text, \u05E1\u05E4\u05D9\u05E8\u05D4 \u05DE 0.",
        "    public int LineStart(int line) // \u05DE\u05E1\u05E4\u05E8 12 \u05E9\u05DC \u05E9\u05D5\u05E8\u05D4",
        "    {",
        "        if (name == \"\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD 12\") { return 0; }",
        string.Empty,
        "        /* \u05D4\u05D7\u05D1\u05DC keeps the number of \u05E9\u05D5\u05E8\u05D5\u05EA",
        "           below each node. */",
        "        return _root.Find(line, \"\u05D4\u05E9\u05D5\u05E8\u05D4\") + 1;",
        "    }",
    ];

    private static readonly string Long = string.Concat(Enumerable.Repeat("total = Add(12, name); ", 435))[..10_000];
    private static readonly string MixedLong = string.Concat(Enumerable.Repeat("total = Add(12, \u05E9\u05D5\u05E8\u05D4); ", 435))[..10_000];

    public static int Run(int lines, bool a11y, bool longLines, bool mixed, string? find)
    {
        UiThread.Initialize();
        using var report = new Report("code-field");
        report.Number("lines", lines);
        report.Number("a11y", a11y ? 1 : 0);
        report.Number("long", longLines ? 1 : 0);
        report.Number("mixed", mixed ? 1 : 0);
        SynchronizationContext? previous = SynchronizationContext.Current;
        var posts = new Posts();
        SynchronizationContext.SetSynchronizationContext(posts);
        try
        {
            using var scene = new Scene(report, lines, posts, a11y, longLines, mixed, find);
            Measure(report, "type", _ => scene.Type("a"), scene.Erase);
            if (find is not null)
            {
                Measure(report, "scroll3", i => scene.ScrollTo(i * 3), null);
                Measure(report, "paint", _ => scene.Repaint(), null);
                scene.Search(report);
                return 0;
            }

            Measure(report, "enter", _ => scene.Press(Key.Enter), scene.Undo);
            Measure(report, "scroll3", i => scene.ScrollTo(i * 3), null);
            Measure(report, "scroll_page", i => scene.ScrollTo(i * 40), null);
            Measure(report, "paint", _ => scene.Repaint(), null);

            // The line is the widest of the text before the samples: the others have as many characters as it had, or fewer than 80.
            for (int i = 0; i < 80; i++)
            {
                scene.Type("a");
                scene.Settle();
            }

            Measure(report, "widen", _ => scene.Type("a"), null);
            scene.Press(Key.Home, KeyModifiers.Control);
            scene.Settle();
            Measure(report, "down", _ => scene.Press(Key.Down), null);
            if (longLines)
            {
                // A line gives its first 10,000 characters to assistive technology: the one typed is to be among them.
                scene.Press(Key.End);
                for (int i = 0; i < 20; i++)
                {
                    scene.Press(Key.Back);
                }

                scene.Settle();
                Measure(report, "type_end", _ => scene.Type("a"), () => scene.Press(Key.Back));
            }

            void Measure(Report into, string name, Action<int> input, Action? after)
            {
                List<double> total = new(Samples);
                List<double> delivered = new(Samples);
                List<double> bytes = new(Samples);
                int nodes = 0;
                int collected = 0;
                (double Us, int Number, int Collections, long Bytes, int Nodes) slowest = default;
                for (int i = 0; i < Samples + Warm; i++)
                {
                    int collections = GC.CollectionCount(0);
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    input(i % Math.Max(1, (lines / 40) - 1));
                    long sent = Stopwatch.GetTimestamp();
                    scene.Frame();
                    long drawn = Stopwatch.GetTimestamp();
                    long made = GC.GetAllocatedBytesForCurrentThread() - allocated;
                    collections = GC.CollectionCount(0) - collections;
                    nodes = scene.UpdateNodes;
                    after?.Invoke();
                    scene.Settle();
                    if (i >= Warm)
                    {
                        total.Add(Stopwatch.GetElapsedTime(start, drawn).TotalMicroseconds);
                        delivered.Add(Stopwatch.GetElapsedTime(start, sent).TotalMicroseconds);
                        bytes.Add(made);
                        collected += collections > 0 ? 1 : 0;
                        if (total[^1] > slowest.Us)
                        {
                            slowest = (total[^1], i - Warm, collections, made, nodes);
                        }
                    }
                }

                into.Series(name + "_us", total);
                into.Number(name + "_input_us_p50", Median(delivered));
                into.Number(name + "_bytes", Median(bytes));

                // What the longest frame did: a collection, arrays that grew, or more nodes than the others.
                into.Number(name + "_collected_frames", collected);
                into.Number(name + "_slowest_number", slowest.Number);
                into.Number(name + "_slowest_collections", slowest.Collections);
                into.Number(name + "_slowest_bytes", slowest.Bytes);
                if (a11y)
                {
                    into.Number(name + "_nodes", nodes);
                    into.Number(name + "_slowest_nodes", slowest.Nodes);
                }
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        return 0;
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private sealed class Scene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly DirectWriteGlyphRasterizer _rasterizer = new();
        private readonly GlyphAtlas _atlas;
        private readonly TextContext _context;
        private readonly HeldFrames _scheduler = new();
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly TextBuffer _buffer;
        private readonly int _length;
        private readonly UiTree _tree;
        private readonly NodeHandle _field;
        private readonly Posts _posts;
        private readonly Lexer _lexer = new();
        private readonly InputClock _clock = new();
        private readonly Win32Accessibility? _accessibility;
        private readonly string? _find;
        private int _searches;

        public Scene(Report report, int lines, Posts posts, bool a11y, bool longLines, bool mixed, string? find)
        {
            _find = find;
            _posts = posts;
            string[] code = mixed ? MixedCode : Code;
            string wide = mixed ? MixedLong : Long;
            _buffer = new TextBuffer(string.Join('\n', Enumerable.Range(0, lines).Select(i => longLines ? wide : code[i % code.Length])));
            _length = _buffer.Length;
            long start = Stopwatch.GetTimestamp();
            _atlas = new GlyphAtlas(_rasterizer);
            _context = new TextContext(_fonts);
            _tree = new UiTree(_context);
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, Color.FromRgb(0xFFFFFF), time: _clock);
            NodeHandle field = default;
            FindBarLook? look = null;
            Func<FindBarLook, Element>? bar = find is null ? null : made => Primitive.TextField((look = made).Query).Width(200);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> view = () =>
                    {
                        Element made = Primitive
                            .CodeField(
                                _buffer,
                                new CodeFieldOptions
                                {
                                    Tokenizer = _lexer,
                                    TokenStyle = StyleOf,
                                    FindBar = bar,
                                    FindWorker = RunSearch,
                                }
                            )
                            .Width(800)
                            .Height(800)
                            .FontSize(14)
                            .LineHeight(LineHeight);
                        field = bar is null ? made.Node : _tree.Nodes.GetRef(made.Node).FirstChild;
                        return made;
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _field = field;
            frames.Resize(new Size(800, 800), 1);
            frames.RunFrame();
            report.Number("make_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            start = Stopwatch.GetTimestamp();
            while (Volatile.Read(ref _lexer.Lines) < lines)
            {
                Settle();
            }

            report.Number("read_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            _input = new WindowInput(_tree, frames, new NoPlatform());
            _input.SetActive(true);
            if (!_tree.MainWindow.Focus.Focus(field))
            {
                throw new InvalidOperationException("The code field did not take the focus.");
            }

            if (a11y)
            {
                _accessibility = new Win32Accessibility(_tree.MainWindow, AccessKit.TreeUpdateFree);
                _accessibility.StartIfAsked();
            }

            // The caret goes to the middle by a press on the text scrolled there.
            ScrollTo(lines / 2);
            Settle();
            _input.Handle(Pointer(PointerInputKind.Move, PointerButtons.None));
            _input.Handle(Pointer(PointerInputKind.Down, PointerButtons.Left));
            _input.Handle(Pointer(PointerInputKind.Up, PointerButtons.None));
            Settle();
            if (find is not null)
            {
                // F3 opens the bar and leaves the focus in the text; then the query is another.
                Press(Key.F3);
                Settle();
                look!.Query.Set(find);
                Settle();
                report.Number("matches", look.Count.Get());
                Press(Key.Home);
                Settle();
            }
        }

        // One search after another, on this thread.
        public void Search(Report report)
        {
            List<double> total = new(100);
            for (int i = 0; i < 110; i++)
            {
                long start = Stopwatch.GetTimestamp();
                _ = TextSearch.Find(_buffer.Snapshot(), _find!, matchCase: false, wholeWord: false, room: 0, static () => false);
                if (i >= 10)
                {
                    total.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
                }
            }

            report.Series("search_us", total);
        }

        public int UpdateNodes => _accessibility?.LastUpdateNodes ?? 0;

        public void Type(string text) => _ = _input.Handle(new TextInput(text, _clock.Next()));

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, _clock.Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, _clock.Next()));
        }

        // Takes the character typed out again, after checking that it went in.
        public void Erase()
        {
            if (_buffer.Length != _length + 1)
            {
                throw new InvalidOperationException("The typed character did not go in.");
            }

            Press(Key.Back);
            CheckLength();
        }

        public void Undo()
        {
            if (_buffer.Length <= _length)
            {
                throw new InvalidOperationException("Enter did not break the line.");
            }

            Press(Key.Z, KeyModifiers.Control);
            CheckLength();
        }

        public void ScrollTo(int line) => _tree.ScrollStateOf(_field)!.ScrollTo(new Vector2(0, line * LineHeight));

        public void Repaint() => Invalidation.Invalidate(_tree, _field, ChangeKind.Color);

        public void Frame() => _scheduler.Run();

        // The frames due and what the tokenizer read on the pool, until neither is left at once.
        public void Settle()
        {
            bool more = true;
            while (more)
            {
                _scheduler.Run();

                // The search that runs on the pool ends, and its matches come.
                SpinWait wait = default;
                while (Volatile.Read(ref _searches) > 0)
                {
                    wait.SpinOnce();
                }

                more = _posts.Run() || _scheduler.Due;
            }
        }

        // Runs a search on the pool, as the part does alone, and counts it until its matches are posted.
        private void RunSearch(Action work)
        {
            _ = Interlocked.Increment(ref _searches);
            _ = ThreadPool.UnsafeQueueUserWorkItem(
                _ =>
                {
                    work();
                    _ = Interlocked.Decrement(ref _searches);
                },
                null
            );
        }

        public void Dispose()
        {
            _accessibility?.Dispose();
            Scope.Dispose(_scope);
            _context.Dispose();
            _atlas.Dispose();
            _rasterizer.Dispose();
            _fonts.Dispose();
        }

        private void CheckLength()
        {
            if (_buffer.Length != _length)
            {
                throw new InvalidOperationException("The text did not come back.");
            }
        }

        private PointerInput Pointer(PointerInputKind kind, PointerButtons buttons) =>
            new(
                kind,
                200,
                410,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                buttons,
                KeyModifiers.None,
                1,
                _clock.Next(),
                PointerType.Mouse
            );

        private static SpanStyle StyleOf(TokenKind kind) =>
            kind switch
            {
                TokenKind.Comment => new SpanStyle(Color: Color.FromRgb(0x0E700E)),
                TokenKind.Keyword => new SpanStyle(Color: Color.FromRgb(0x0F6CBD)),
                TokenKind.String => new SpanStyle(Color: Color.FromRgb(0xB10E1C)),
                TokenKind.Number => new SpanStyle(Color: Color.FromRgb(0x00666D)),
                _ => default,
            };
    }

    // Tells the parts of C#-like code: comments over lines, strings, numbers, and some words.
    private sealed class Lexer : LineTokenizer
    {
        private static readonly object InComment = new();
        public int Lines;

        public override object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens)
        {
            _ = Interlocked.Increment(ref Lines);
            for (int at = 0; at < line.Length; )
            {
                int end;
                TokenKind kind = TokenKind.Text;
                if (state is not null || line[at..].StartsWith("/*"))
                {
                    int close = line[at..].IndexOf("*/");
                    state = close < 0 ? InComment : null;
                    end = close < 0 ? line.Length : at + close + 2;
                    kind = TokenKind.Comment;
                }
                else if (line[at..].StartsWith("//"))
                {
                    (end, kind) = (line.Length, TokenKind.Comment);
                }
                else if (line[at] == '"')
                {
                    int close = line[(at + 1)..].IndexOf('"');
                    (end, kind) = (close < 0 ? line.Length : at + close + 2, TokenKind.String);
                }
                else if (char.IsAsciiLetterOrDigit(line[at]))
                {
                    for (end = at + 1; end < line.Length && char.IsAsciiLetterOrDigit(line[end]); end++) { }

                    kind =
                        char.IsAsciiDigit(line[at]) ? TokenKind.Number
                        : line[at..end] is "public" or "int" or "if" or "is" or "null" or "return" ? TokenKind.Keyword
                        : TokenKind.Text;
                }
                else
                {
                    end = at + 1;
                }

                if (kind != TokenKind.Text)
                {
                    tokens.Add(at, end - at, kind);
                }

                at = end;
            }

            return state;
        }
    }

    // What the pool gives back to this thread, run when the scene says.
    private sealed class Posts : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state) => _posts.Enqueue((d, state));

        public bool Run()
        {
            bool any = false;
            while (_posts.TryDequeue(out (SendOrPostCallback Callback, object? State) post))
            {
                post.Callback(post.State);
                any = true;
            }

            return any;
        }
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public bool Due => _callback is not null;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
