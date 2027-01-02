using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a candidate list, the popup of the second kind that leaves the focus in its field (row PP1's second implementation PR,
// design §7.3, "The three kinds of popup", what to measure 4 to 7 and 9): a single-line text field 300 wide at the top of a window of
// 800 x 600, with text by DirectWrite and no GPU, the caret's blink off. In one scene (plain_) the field has no list; in the other
// (list_) it has a candidate list over 1,000 candidates ("item 000" to "item 999"), filtered by the start of the text the field
// shows, each row a box 20 high over a text of its candidate with a selected look, at most 200 high.
//
// Figures, each sample the input's delivery and the frame it asks for, timed in three stages (*_input_us_p50, *_layout_us_p50,
// *_draw_us_p50: the delivery, the layout pass, the rest of the frame) after 20 unmeasured, of 400 samples; *_bytes are the bytes
// of 1,000 such samples, each counted around its delivery and frame:
// - type: from "item " (1,000 candidates), "1" typed (100 candidates); a Backspace after each, untimed, with its frame.
// - erase: the Backspace back to "item " from "item 1", the typing untimed.
// - none_type / none_erase (list_ only): "x" typed after "item " (no candidate: the list hides) and the Backspace back.
// - down / up, page_down / page_up, end / home (list_ only): the keys that move the selected candidate, each alternating with
//   the other of its pair (Ctrl+End and Ctrl+Home for end and home).
// - compose: an update of the text being composed after "item ", alternately "1" and "12" (100 and 10 candidates), with an input
//   method; a composition goes on throughout.
// - open / close (list_ only): from an empty field, the frame of "i" typed, which opens the list, and the frame of Esc, which closes
//   it (candidates::Close); a Backspace after each pair, untimed. 31 after 3 unmeasured, their medians, and the bytes of one
//   (open_first_bytes: of the first open).
// - caret: Left and Right by turns with the list open (in plain_, the field alone): a frame that draws the caret again and, in list_,
//   places the popup again against its anchor (WindowFrames.PlacePopups: HideOutOfView and the anchor's box).
// - scroll: the scroll container the field is in (600 high over 2,000 of content) at 1 and 0 by turns: in list_, the list moves with
//   the field and is not closed.
// - range (list_ only): the list's AnchorRange at 2 and 5 of the field's text by turns: the frame places the list at the range
//   again (ITextInputClient.BoundsOf).
// - The sizes of a node, a node's state looks, and its rare looks (what to measure 9), in bytes.
internal static class CandidateCost
{
    private const int Samples = 400;
    private const int Warm = 20;
    private const int Frames = 1_000;
    private const int Pairs = 31;
    private const int PairWarm = 3;
    private const int Candidates = 1_000;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("candidates");
        report.Number("candidates", Candidates);
        report.Number("ui_node_bytes", System.Runtime.CompilerServices.Unsafe.SizeOf<UiNode>());
        report.Number("pseudo_styles_bytes", Allocated(static () => new PseudoStyles()));
        report.Number("rare_styles_bytes", Allocated(static () => new RareStyles()));
        foreach (bool list in new[] { false, true })
        {
            string prefix = list ? "list_" : "plain_";
            using var scene = new CandidateScene(list);
            scene.Reset("item ");
            Write(report, prefix + "type", scene.Time(() => scene.Type("1"), scene.Erase, expect: list ? 100 : -1));
            Write(report, prefix + "erase", scene.Time(scene.Back, () => scene.Type("1"), expect: list ? Candidates : -1, undoFirst: true));
            if (list)
            {
                Write(report, prefix + "none_type", scene.Time(() => scene.Type("x"), scene.Erase, expect: 0));
                Write(report, prefix + "none_erase", scene.Time(scene.Back, () => scene.Type("x"), expect: Candidates, undoFirst: true));
                Write(report, prefix + "down", scene.Time(() => scene.Keys(Key.Down), () => scene.Keys(Key.Up), expect: Candidates));
                Write(report, prefix + "up", scene.Time(() => scene.Keys(Key.Up), () => scene.Keys(Key.Down), expect: Candidates, undoFirst: true));
                Write(report, prefix + "page_down", scene.Time(() => scene.Keys(Key.PageDown), () => scene.Keys(Key.PageUp), expect: Candidates));
                Write(
                    report,
                    prefix + "page_up",
                    scene.Time(() => scene.Keys(Key.PageUp), () => scene.Keys(Key.PageDown), expect: Candidates, undoFirst: true)
                );
                Write(
                    report,
                    prefix + "end",
                    scene.Time(() => scene.Keys(Key.End, KeyModifiers.Control), () => scene.Keys(Key.Home, KeyModifiers.Control), expect: Candidates)
                );
                Write(
                    report,
                    prefix + "home",
                    scene.Time(
                        () => scene.Keys(Key.Home, KeyModifiers.Control),
                        () => scene.Keys(Key.End, KeyModifiers.Control),
                        expect: Candidates,
                        undoFirst: true
                    )
                );
            }

            Write(report, prefix + "caret", scene.Time(() => scene.Keys(Key.Left), () => scene.Keys(Key.Right), expect: list ? Candidates : -1));
            Write(report, prefix + "scroll", scene.Time(() => scene.Scroll(1), () => scene.Scroll(0), expect: list ? Candidates : -1));
            if (list)
            {
                Write(report, prefix + "range", scene.Time(() => scene.Range(2), () => scene.Range(5), expect: Candidates));
                scene.Range(null);
            }

            scene.StartComposition();
            Write(report, prefix + "compose", scene.Time(scene.ComposeUpdate, null, expect: -1));
            scene.EndComposition();
            if (list)
            {
                OpenClose(report, scene);
            }
        }

        return 0;
    }

    private static void OpenClose(Report report, CandidateScene scene)
    {
        scene.Reset(string.Empty);
        var open = new double[3, Pairs];
        var close = new double[3, Pairs];
        long openBytes = 0;
        long closeBytes = 0;
        long firstBytes = 0;
        for (int i = -PairWarm; i < Pairs; i++)
        {
            (double oi, double ol, double od, long ob) = scene.Stages(() => scene.Type("i"));
            if (!scene.Shown)
            {
                throw new InvalidOperationException("Typing did not open the list.");
            }

            (double ci, double cl, double cd, long cb) = scene.Stages(() => scene.Keys(Key.Escape));
            if (scene.Open)
            {
                throw new InvalidOperationException("Esc did not close the list.");
            }

            scene.Erase();
            if (i == -PairWarm)
            {
                firstBytes = ob;
            }

            if (i >= 0)
            {
                (open[0, i], open[1, i], open[2, i]) = (oi, ol, od);
                (close[0, i], close[1, i], close[2, i]) = (ci, cl, cd);
                openBytes = ob;
                closeBytes = cb;
            }
        }

        report.Number("list_open_input_us_p50", Median(open, 0));
        report.Number("list_open_layout_us_p50", Median(open, 1));
        report.Number("list_open_draw_us_p50", Median(open, 2));
        report.Number("list_open_bytes", openBytes);
        report.Number("list_open_first_bytes", firstBytes);
        report.Number("list_close_input_us_p50", Median(close, 0));
        report.Number("list_close_layout_us_p50", Median(close, 1));
        report.Number("list_close_draw_us_p50", Median(close, 2));
        report.Number("list_close_bytes", closeBytes);
    }

    private static void Write(
        Report report,
        string name,
        (List<double> Input, List<double> Layout, List<double> Draw, List<double> Total, long Bytes) samples
    )
    {
        report.Number(name + "_us_p50", Median(samples.Total));
        report.Number(name + "_input_us_p50", Median(samples.Input));
        report.Number(name + "_layout_us_p50", Median(samples.Layout));
        report.Number(name + "_draw_us_p50", Median(samples.Draw));
        report.Number(name + "_bytes", samples.Bytes);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private static double Median(double[,] values, int stage)
    {
        var row = new double[Pairs];
        for (int i = 0; i < Pairs; i++)
        {
            row[i] = values[stage, i];
        }

        Array.Sort(row);
        return row[Pairs / 2];
    }

    private static long Allocated(Func<object> make)
    {
        _ = make();
        long before = GC.GetAllocatedBytesForCurrentThread();
        object made = make();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(made);
        return bytes;
    }

    private sealed class CandidateScene : IDisposable
    {
        private static readonly PaintStyle Look = new() { Background = new Paint(Color.FromRgb(0x336699)) };
        private static readonly ImeAttributeRun[] One = [new(0, 1, DecorationStyle.Dotted, Thick: false)];
        private static readonly ImeAttributeRun[] Two = [new(0, 2, DecorationStyle.Dotted, Thick: false)];

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly TextContext _context;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly BenchIme _ime = new();
        private readonly Signal<string> _text = Signal.Create(string.Empty);
        private readonly Signal<bool>? _open;
        private readonly TextEditing _editing = new();
        private readonly ScrollState _outer = new();
        private readonly Signal<TextSelection?> _range = Signal.Create<TextSelection?>(null);
        private readonly NodeHandle _field;
        private readonly InputClock _clock = new();
        private int _updates;

        public CandidateScene(bool list)
        {
            _context = new TextContext(_fonts);
            _tree = new UiTree(_context);
            _tree.SetTextEditing(TextEditingSettings.Default with { CaretBlink = null });
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _clock);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var items = new string[Candidates];
            for (int i = 0; i < Candidates; i++)
            {
                items[i] = "item " + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            }

            IReadOnlySignal<IReadOnlyList<string>> source = Signal.Create<IReadOnlyList<string>>(items);
            Element field = default;
            if (list)
            {
                _open = Signal.Create(false);
            }

            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the primitives' scroll bars read for their names (PR #1377): without them a part that
                    // puts a bar on its box throws while it is made.
                    Func<Element> view = () =>
                    {
                        field = Primitive.TextField(_text, new TextFieldOptions { Editing = _editing }).Width(300);
                        if (_open is { } open)
                        {
                            field = field.CandidateList(
                                source,
                                static c => Box(Elements.Text(() => c.Get())).Height(20).Selected(Look),
                                static _ => { },
                                new CandidateListOptions<string>(_editing)
                                {
                                    Filter = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal),
                                    IsOpen = open,
                                    AnchorRange = _range,
                                }
                            );
                        }

                        Element outer = Box(Column(field, Box().Height(2_000)))
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .ScrollState(_outer)
                            .Height(600);
                        return outer;
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _field = field.Node;
            _tree.MainWindow.SetTextInput(_ime);
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            if (!_tree.MainWindow.Focus.Focus(_field))
            {
                throw new InvalidOperationException("The text field did not take the focus.");
            }

            _frames.RunFrame();
        }

        // Whether the list is open (its signal), and whether it shows candidates (the frame not hidden).
        public bool Open => _open?.Get() == true;

        public bool Shown => Open && Count() > 0;

        // Sets the field's text as the app does (which opens no list); the list, when the scene has one, opens for a text and closes for
        // none.
        public void Reset(string text)
        {
            _text.Set(text);
            _frames.RunFrame();
            Press(Key.End);
            _frames.RunFrame();
            if (_open is { } open && open.Get() != text.Length > 0)
            {
                open.Set(text.Length > 0);
                _frames.RunFrame();
            }
        }

        // Delivers a character typed at the caret.
        public void Type(string text) => _ = _input.Handle(new TextInput(text, Next()));

        // Scrolls the container the field is in.
        public void Scroll(float y) => _outer.ScrollTo(new System.Numerics.Vector2(0, y));

        // Sets the list's range to a collapsed one at a position of the field's text, or to none (the field's box).
        public void Range(int? at)
        {
            _range.Set(at is { } position ? TextSelection.Collapsed(position) : null);
            if (at is null)
            {
                _frames.RunFrame();
            }
        }

        // Delivers a Backspace, down and up.
        public void Back() => Press(Key.Back);

        // Deletes the character before the caret, with its frame.
        public void Erase()
        {
            Press(Key.Back);
            _frames.RunFrame();
        }

        // Delivers a key, down and up.
        public void Keys(Key key, KeyModifiers modifiers = KeyModifiers.None) => Press(key, modifiers);

        // Starts a composition of "1" after the text, with its frame.
        public void StartComposition()
        {
            ITextInputClient client = Client();
            int end = client.Length;
            client.Compose(end, end, "1", 1, One);
            _frames.RunFrame();
        }

        // Delivers an update of the text being composed, alternately "12" and "1".
        public void ComposeUpdate()
        {
            ITextInputClient client = Client();
            (int start, int end) = client.Composition ?? throw new InvalidOperationException("No composition goes on.");
            bool two = (_updates++ & 1) == 0;
            client.Compose(start, end, two ? "12" : "1", two ? 2 : 1, two ? Two : One);
        }

        // Cancels the composition: its text goes, with its frame.
        public void EndComposition()
        {
            ITextInputClient client = Client();
            (int start, int end) = client.Composition ?? throw new InvalidOperationException("No composition goes on.");
            client.Compose(start, end, string.Empty, 0, []);
            client.EndComposition();
            _frames.RunFrame();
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

        // Each run of a delivery timed in its three stages, after the unmeasured ones; then the bytes of 1,000 runs, each counted
        // around its delivery and frame. An untimed undo (with its frame) follows each run, or comes before it with undoFirst. The
        // shown candidates are checked after the first timed run (-1: not checked).
        public (List<double> Input, List<double> Layout, List<double> Draw, List<double> Total, long Bytes) Time(
            Action deliver,
            Action? undo,
            int expect,
            bool undoFirst = false
        )
        {
            var input = new List<double>(Samples);
            var layout = new List<double>(Samples);
            var draw = new List<double>(Samples);
            var total = new List<double>(Samples);
            long bytes = 0;
            for (int i = 0; i < Warm + Samples + Frames; i++)
            {
                if (undoFirst && undo is not null)
                {
                    undo();
                    _frames.RunFrame();
                }

                (double di, double dl, double dd, long b) = Stages(deliver);
                if (i == Warm && expect >= 0 && Count() != expect)
                {
                    throw new InvalidOperationException($"The list shows {Count()} candidates, not {expect}.");
                }

                if (!undoFirst && undo is not null)
                {
                    undo();
                    _frames.RunFrame();
                }

                if (i >= Warm && i < Warm + Samples)
                {
                    input.Add(di);
                    layout.Add(dl);
                    draw.Add(dd);
                    total.Add(di + dl + dd);
                }
                else if (i >= Warm + Samples)
                {
                    bytes += b;
                }
            }

            return (input, layout, draw, total, bytes);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _context.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        // The candidates the list shows: its open frame not hidden and the field's a11y controls the list; 0 when none shows. The
        // count is the matches of the field's text (the composition included).
        private int Count()
        {
            if (_open is null || !_open.Get() || _tree.MainWindow.Popups.Count == 0)
            {
                return 0;
            }

            if (_tree.Nodes.GetRef(_tree.MainWindow.Popups.Opened[0].Frame).Layout.Style.Hidden)
            {
                return 0;
            }

            string shown = _editing.Value.Get().Text;
            int count = 0;
            for (int i = 0; i < Candidates; i++)
            {
                if (("item " + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)).StartsWith(shown, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        private void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, Next()));
        }

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _clock.Next();

        private ITextInputClient Client() => _ime.Client ?? throw new InvalidOperationException("The field has no input method.");
    }

    // An input method that keeps the focused field's client and is told nothing it needs.
    private sealed class BenchIme : ITextInputPlatform
    {
        public ITextInputClient? Client { get; private set; }

        public void Attach(ITextInputClient client, bool showKeyboard) => Client = client;

        public void Detach() => Client = null;

        public void TextChanged(int start, int oldEnd, int newEnd) { }

        public void SelectionChanged() { }

        public void LayoutChanged() { }

        public void CommitComposition() => Client?.EndComposition();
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
