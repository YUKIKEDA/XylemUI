using System.Diagnostics;
using System.Globalization;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the @ field and the token field (row B9's fifth implementation PR, its third part, design §13.1, "測ること" 6 and 7):
// a single-line field 300 wide at the top of a window of 800 x 600, with text by DirectWrite and no GPU, the caret's blink off, over
// 1,000 candidates ("user000" to "user999"), each row a box 20 high over a text of its candidate.
//
// Each form times a delivery in three stages (*_input_us_p50, *_layout_us_p50, *_draw_us_p50: the delivery, the layout pass, the
// rest of the frame) after 20 unmeasured, of 400 samples; *_bytes is the median of the bytes of a sample, counted around its
// delivery, layout pass, and frame.
// - plain_type: a text field whose TextEditing holds 10 atomic ranges ("@user000 " to "@user009 "), "x" typed at the end and an
//   untimed Backspace after it: the keystroke of a field with ranges and no list.
// - mention_type: the @ field with the same text and ranges, "x" typed at the end: no word, so the list stays closed (measure 7: as
//   many bytes as plain_type).
// - mention_word: the @ field with the same ranges and "@user" after them, "1" typed: the word "@user1" filters the open list from
//   1,000 candidates to 100; an untimed Backspace back to "@user" (1,000 candidates) after it.
// - short_type: a text field holding "u", "x" typed and an untimed Backspace.
// - token_type: the token field with 10 chips and "u" typed (1,000 candidates), "x" typed: no candidate starts with "ux", so the list
//   hides its content; an untimed Backspace back to "u" after it (as many bytes as short_type: the list's filter allocates nothing).
// - token_none_type: token_type with no chip.
// - token_add / token_remove: the token field with 10 chips and FromText: "kiwi" typed untimed, then Enter makes its chip (token_add);
//   an untimed Backspace moves the focus to it, then Backspace removes it (token_remove); an untimed Right takes the focus back to
//   the text.
internal static class MentionTokenCost
{
    private const int Samples = 400;
    private const int Warm = 20;
    private const int Candidates = 1_000;
    private const int Ranges = 10;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("mention-token");
        var items = new string[Candidates];
        for (int i = 0; i < Candidates; i++)
        {
            items[i] = "user" + i.ToString("D3", CultureInfo.InvariantCulture);
        }

        string mentions = string.Concat(items.Take(Ranges).Select(static c => "@" + c + " "));
        using (var scene = new FieldScene(items, FieldKind.Plain, mentions))
        {
            Write(report, "plain_type", scene.Time(() => scene.Type("x"), scene.Back, check: () => scene.Length == mentions.Length + 1));
        }

        using (var scene = new FieldScene(items, FieldKind.Mention, mentions))
        {
            Write(
                report,
                "mention_type",
                scene.Time(() => scene.Type("x"), scene.Back, check: () => scene.Length == mentions.Length + 1 && !scene.Shown)
            );
        }

        using (var scene = new FieldScene(items, FieldKind.Mention, mentions + "@user"))
        {
            Write(report, "mention_word", scene.Time(() => scene.Type("1"), scene.Back, check: () => scene.Shown && scene.Rows == 100));
        }

        using (var scene = new FieldScene(items, FieldKind.Plain, "u"))
        {
            Write(report, "short_type", scene.Time(() => scene.Type("x"), scene.Back, check: () => scene.Length == 2));
        }

        using (var scene = new FieldScene(items, FieldKind.Token, string.Empty, chips: 0))
        {
            scene.Type("u");
            scene.Frame();
            Write(report, "token_none_type", scene.Time(() => scene.Type("x"), scene.Back, check: () => scene.Length == 2 && !scene.Shown));
        }

        using (var scene = new FieldScene(items, FieldKind.Token, string.Empty))
        {
            scene.Type("u");
            scene.Frame();
            Write(report, "token_type", scene.Time(() => scene.Type("x"), scene.Back, check: () => scene.Length == 2 && !scene.Shown));
            scene.Back();
            AddRemove(report, scene);
        }

        return 0;
    }

    // Enter makes the chip of "kiwi", and Backspace on it removes it, by turns.
    private static void AddRemove(Report report, FieldScene scene)
    {
        var add = new Stage();
        var remove = new Stage();
        for (int i = 0; i < Warm + Samples; i++)
        {
            scene.Type("kiwi");
            scene.Frame();
            (double ai, double al, double ad, long ab) = scene.Stages(() => scene.Keys(Key.Enter));
            if (scene.Chips != Ranges + 1 || scene.Length != 0)
            {
                throw new InvalidOperationException("Enter did not make a chip of the text.");
            }

            scene.Keys(Key.Back);
            scene.Frame();
            (double ri, double rl, double rd, long rb) = scene.Stages(() => scene.Keys(Key.Back));
            if (scene.Chips != Ranges)
            {
                throw new InvalidOperationException("Backspace did not remove the chip.");
            }

            scene.Keys(Key.Right);
            scene.Frame();
            if (!scene.FieldFocused)
            {
                throw new InvalidOperationException("Right from the last chip did not go back to the text.");
            }

            if (i >= Warm)
            {
                add.Add(ai, al, ad, ab);
                remove.Add(ri, rl, rd, rb);
            }
        }

        Write(report, "token_add", add);
        Write(report, "token_remove", remove);
    }

    private static void Write(Report report, string name, Stage stage)
    {
        report.Number(name + "_us_p50", Median(stage.Total));
        report.Number(name + "_input_us_p50", Median(stage.Input));
        report.Number(name + "_layout_us_p50", Median(stage.Layout));
        report.Number(name + "_draw_us_p50", Median(stage.Draw));
        report.Number(name + "_bytes", Median(stage.Bytes));
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private enum FieldKind : byte
    {
        Plain,
        Mention,
        Token,
    }

    // The samples of one form, in its three stages, their sums, and their bytes.
    private sealed class Stage
    {
        public List<double> Input { get; } = new(Samples);

        public List<double> Layout { get; } = new(Samples);

        public List<double> Draw { get; } = new(Samples);

        public List<double> Total { get; } = new(Samples);

        public List<double> Bytes { get; } = new(Samples);

        public void Add(double input, double layout, double draw, long bytes)
        {
            Input.Add(input);
            Layout.Add(layout);
            Draw.Add(draw);
            Total.Add(input + layout + draw);
            Bytes.Add(bytes);
        }
    }

    private sealed class FieldScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly TextContext _context;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly TextEditing _editing = new();
        private readonly Signal<string> _text;
        private readonly Signal<IReadOnlyList<string>> _values;
        private readonly NodeHandle _field;
        private readonly InputClock _clock = new();

        public FieldScene(string[] items, FieldKind kind, string text, int chips = Ranges)
        {
            _context = new TextContext(_fonts);
            _tree = new UiTree(_context);
            _tree.SetTextEditing(TextEditingSettings.Default with { CaretBlink = null });
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _clock);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _text = Signal.Create(text);
            _values = Signal.Create<IReadOnlyList<string>>(items[..chips]);
            IReadOnlySignal<IReadOnlyList<string>> source = Signal.Create<IReadOnlyList<string>>(items);
            static Element Row(IReadOnlySignal<string> c) => Box(Elements.Text(() => c.Get())).Height(20);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the token field's chips and the list's scroll bars read for their names.
                    Func<Element> view = () =>
                        kind switch
                        {
                            FieldKind.Plain => Primitive.TextField(_text, new TextFieldOptions { Editing = _editing }),
                            FieldKind.Mention => Primitive.MentionField(
                                _text,
                                source,
                                Row,
                                static c => "@" + c,
                                new MentionFieldOptions<string>
                                {
                                    Editing = _editing,
                                    Filter = static (word, c) => c.AsSpan().StartsWith(word.AsSpan(1), StringComparison.Ordinal),
                                }
                            ),
                            _ => Primitive.TokenField(
                                _values,
                                source,
                                Row,
                                static c => c,
                                new TokenFieldOptions<string>
                                {
                                    NameOf = static c => c,
                                    Filter = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal),
                                    FromText = static (string typed, out string value) =>
                                    {
                                        value = typed;
                                        return true;
                                    },
                                }
                            ),
                        };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), () => Column(view().Width(300))).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();

            // The text is the last tab stop of each form: the token field's chips come before it.
            if (!_tree.MainWindow.Focus.MoveToTabEnd(last: true))
            {
                throw new InvalidOperationException("The field did not take the focus.");
            }

            _field = _tree.MainWindow.Focus.Focused;

            _frames.RunFrame();

            // The mentions, when the text starts with them, become atomic ranges of the same text.
            if (kind != FieldKind.Token && text.Length >= Ranges * 9)
            {
                for (int i = 0; i < Ranges; i++)
                {
                    int start = i * 9;
                    _editing.InsertAtomic(new TextSelection(start, start + 8), text.Substring(start, 8), i);
                }

                if (_editing.AtomicRanges.Get().Count != Ranges)
                {
                    throw new InvalidOperationException("The field does not hold 10 atomic ranges.");
                }
            }

            Keys(Key.End);
            _frames.RunFrame();
        }

        public int Length => _tree.TextInputClientOf(_field)?.Length ?? -1;

        public int Chips => _values.Peek().Count;

        public bool FieldFocused => _tree.MainWindow.Focus.Focused == _field;

        // Whether the list shows candidates: open and the content in its frame not hidden (a list with no candidate hides it).
        public bool Shown =>
            _tree.MainWindow.Popups.Count > 0
            && !_tree.Nodes.GetRef(_tree.Nodes.GetRef(_tree.MainWindow.Popups.Opened[0].Frame).FirstChild).Layout.Style.Hidden;

        // The rows the open list shows.
        public int Rows
        {
            get
            {
                int count = 0;
                string word = _text.Peek()[(_text.Peek().LastIndexOf('@') + 1)..];
                for (int i = 0; i < Candidates; i++)
                {
                    if (("user" + i.ToString("D3", CultureInfo.InvariantCulture)).StartsWith(word, StringComparison.Ordinal))
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        // Delivers text typed at the caret.
        public void Type(string text) => _ = _input.Handle(new TextInput(text, Next()));

        // Deletes the character before the caret, with its frame.
        public void Back()
        {
            Keys(Key.Back);
            _frames.RunFrame();
        }

        public void Frame() => _frames.RunFrame();

        // Delivers a key, down and up.
        public void Keys(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
        }

        // The microseconds of a delivery, of the layout pass after it, and of the rest of its frame, and the bytes of the three.
        public (double Input, double Layout, double Draw, long Bytes) Stages(Action deliver)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            deliver();
            long delivered = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return (Us(start, delivered), Us(delivered, laidOut), Us(laidOut, end), bytes);
        }

        // Each run of a delivery timed in its three stages, after the unmeasured ones, with an untimed undo after each; the scene's
        // state is checked after the first timed run.
        public Stage Time(Action deliver, Action undo, Func<bool> check)
        {
            var stage = new Stage();
            for (int i = 0; i < Warm + Samples; i++)
            {
                (double di, double dl, double dd, long b) = Stages(deliver);
                if (i == Warm && !check())
                {
                    throw new InvalidOperationException(
                        $"The delivery did not do what the form measures: {Length} characters, list shown {Shown}, the text focused {FieldFocused}."
                    );
                }

                undo();
                if (i >= Warm)
                {
                    stage.Add(di, dl, dd, b);
                }
            }

            return stage;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _context.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _clock.Next();
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
