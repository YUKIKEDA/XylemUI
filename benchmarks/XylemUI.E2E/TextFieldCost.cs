using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a text field (row P02b, design §4.9, "Cost"), in the input report, with no window: a field of many lines, 400 x 300,
// holding 1,000 characters of an English sentence at 14 px in the Windows fonts, which wrap into about 20 lines, with the focus.
// Each sample is the input's delivery and the frame it asks for; *_us is the whole, and *_input_us, *_layout_us, and *_draw_us its
// three parts: the delivery (the handlers and the signals), the layout pass, and the rest of the frame (the display list).
//
// - text_field_type_1000_chars_us: a character typed at the end; a Backspace after each, untimed, keeps the length.
// - text_field_word_move_us: Control+Left from the end, whose word boundary is walked from the text's start; a Control+End after
//   each, untimed.
// - text_field_blink_frame_us: a tick of the caret's timer, which hides or shows it, and the frame that draws it.
// - text_field_drag_frame_us: a move of the mouse with its left button down, from a press on the first line, alternately to two
//   points on other lines; the selection changes at each.
// - text_field_compose_update_us: an update of the text being composed at the end, alternately "にほんご" and "日本語" in two
//   clauses, as an input method sends it (row P02c, design §4.7, "Cost"); a composition goes on throughout.
// - text_field_compose_commit_us: the commit of "日本語" composed at the end; after each, untimed, the committed text is erased and
//   the next composition starts. The two run in a scene of their own, which has an input method; the others have none, as before.
internal static partial class TextFieldCost
{
    private const string Sentence = "The quick brown fox jumps over the lazy dog. ";
    private const int Samples = 400;
    private const int Warm = 20;

    public static void Run(Report report)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;

        // The caret's blink posts itself to the UI thread's context and does not run with none.
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        try
        {
            using var scene = new Scene();
            Write(report, "text_field_type_1000_chars", scene.Time(scene.Type, scene.Erase));
            Write(report, "text_field_word_move", scene.Time(scene.WordLeft, scene.ToEnd));
            Write(report, "text_field_blink_frame", scene.Time(scene.Blink, null));
            scene.PressForDrag();
            Write(report, "text_field_drag_frame", scene.Time(scene.Drag, null));
            scene.ReleaseDrag();
            report.Number("text_field_chars", scene.Text.Get().Length);
            using (var ime = new Scene(withIme: true))
            {
                ime.StartComposition();
                Write(report, "text_field_compose_update", ime.Time(ime.ComposeUpdate, null));
                Write(report, "text_field_compose_commit", ime.Time(ime.Commit, ime.EraseCommit));
            }

            RunSelectionArea(report);
            RunCreate(report);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static void Write(Report report, string name, Parts samples)
    {
        report.Series(name + "_us", samples.Total);
        report.Number(name + "_input_us_p50", Median(samples.Input));
        report.Number(name + "_layout_us_p50", Median(samples.Layout));
        report.Number(name + "_draw_us_p50", Median(samples.Draw));
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private sealed record Parts(List<double> Total, List<double> Input, List<double> Layout, List<double> Draw);

    // The microseconds of each run of a delivery, of the layout pass after it, and of the rest of its frame; then an untimed run of
    // what undoes it.
    private static Parts Measure(UiTree tree, HeldFrames scheduler, Action deliver, Action? undo)
    {
        var samples = new Parts(new List<double>(Samples), new List<double>(Samples), new List<double>(Samples), new List<double>(Samples));
        for (int i = 0; i < Samples + Warm; i++)
        {
            long start = Stopwatch.GetTimestamp();
            deliver();
            long delivered = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(tree);
            long laidOut = Stopwatch.GetTimestamp();
            scheduler.Run();
            long drawn = Stopwatch.GetTimestamp();
            undo?.Invoke();
            if (i >= Warm)
            {
                samples.Total.Add(Stopwatch.GetElapsedTime(start, drawn).TotalMicroseconds);
                samples.Input.Add(Stopwatch.GetElapsedTime(start, delivered).TotalMicroseconds);
                samples.Layout.Add(Stopwatch.GetElapsedTime(delivered, laidOut).TotalMicroseconds);
                samples.Draw.Add(Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds);
            }
        }

        return samples;
    }

    private sealed class Scene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly DirectWriteGlyphRasterizer _rasterizer = new();
        private readonly GlyphAtlas _atlas;
        private readonly TextContext _context;
        private readonly UiTree _tree;
        private readonly HeldFrames _scheduler = new();
        private readonly ManualTime _time = new();
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly BenchIme? _ime;
        private TimeSpan _now = TimeSpan.FromSeconds(1);
        private int _drags;
        private int _updates;

        public Scene(bool withIme = false)
        {
            _atlas = new GlyphAtlas(_rasterizer);
            _context = new TextContext(_fonts);
            _tree = new UiTree(_context);
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, Color.FromRgb(0xFFFFFF), time: _time);
            string text = string.Concat(Enumerable.Repeat(Sentence, (1_000 / Sentence.Length) + 1))[..1_000];
            Text = Signal.Create(text);
            NodeHandle field = default;
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the multiline field's scroll bar reads for its name (PR #1377 gave the field the
                    // bar): without them the field throws while it is made.
                    Element view = Localization.Provide(Signal.Create(CldrLocales.En), () =>
                    {
                        Element made = Primitive
                            .TextField(Text, new TextFieldOptions { Multiline = true, Selection = Selection })
                            .Width(400)
                            .Height(300);
                        field = made.Node;
                        return made;
                    });
                    _tree.AppendChild(root, view.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            frames.Resize(new Size(420, 320), 1);
            frames.RunFrame();
            _input = new WindowInput(_tree, frames, new NoPlatform());
            if (withIme)
            {
                _ime = new BenchIme();
                _tree.SetTextInput(_ime);
            }

            _input.SetActive(true);
            if (!_tree.Focus.Focus(field))
            {
                throw new InvalidOperationException("The text field did not take the focus.");
            }

            Press(Key.End, KeyModifiers.Control);
        }

        public Signal<string> Text { get; }

        public Signal<TextSelection> Selection { get; } = Signal.Create(default(TextSelection));

        // Delivers a character typed at the end.
        public void Type() => _ = _input.Handle(new TextInput("a", Next()));

        // Deletes the character, with its frame, and checks that the typing went in.
        public void Erase()
        {
            if (Text.Get().Length != 1_001)
            {
                throw new InvalidOperationException("The typed character did not go in.");
            }

            Press(Key.Back, KeyModifiers.None);
        }

        // Delivers Control+Left.
        public void WordLeft() => Down(Key.Left, KeyModifiers.Control);

        // Releases Control+Left, checks that it moved, and goes back to the end, with its frame.
        public void ToEnd()
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, Key.Left, PhysicalKey.None, default, KeyModifiers.Control, false, Next()));
            if (Selection.Get().Caret == Text.Get().Length)
            {
                throw new InvalidOperationException("The caret did not move a word.");
            }

            Press(Key.End, KeyModifiers.Control);
        }

        // Starts the composition at the end, with its frame.
        public void StartComposition()
        {
            ITextInputClient client = Client();
            int end = client.Length;
            client.Compose(end, end, "にほんご", 4, Kana);
            _scheduler.Run();
        }

        // Delivers an update of the text being composed, alternately the kana and the kanji.
        public void ComposeUpdate()
        {
            ITextInputClient client = Client();
            (int start, int end) = client.Composition ?? throw new InvalidOperationException("No composition goes on.");
            bool kanji = (_updates++ & 1) == 0;
            client.Compose(start, end, kanji ? "日本語" : "にほんご", kanji ? 3 : 4, kanji ? Kanji : Kana);
        }

        // Delivers the commit of "日本語" in place of the text being composed.
        public void Commit()
        {
            ITextInputClient client = Client();
            (int start, int end) = client.Composition ?? throw new InvalidOperationException("No composition goes on.");
            client.Compose(start, end, "日本語", 3, Kanji);
            client.EndComposition();
        }

        // Erases the committed text, with its frame, checks that it went in, and starts the next composition.
        public void EraseCommit()
        {
            ITextInputClient client = Client();
            if (Text.Get().Length != 1_003)
            {
                throw new InvalidOperationException("The committed text did not go in.");
            }

            client.Replace(1_000, 1_003, string.Empty);
            _scheduler.Run();
            StartComposition();
        }

        // Ticks the caret's timer.
        public void Blink()
        {
            if (_time.Fire() != 1)
            {
                throw new InvalidOperationException("The caret's timer did not tick.");
            }
        }

        // Presses the left button on the first line, which starts the drag.
        public void PressForDrag()
        {
            _input.Handle(Pointer(PointerInputKind.Down, 20, 10, PointerButton.Left));
            _scheduler.Run();
        }

        // Delivers a move of the drag, alternately to two points on other lines.
        public void Drag()
        {
            bool far = (_drags++ & 1) == 0;
            _input.Handle(Pointer(PointerInputKind.Move, far ? 300 : 150, far ? 150 : 90, PointerButton.None));
        }

        // Releases the button, after checking that the drag selected.
        public void ReleaseDrag()
        {
            if (Selection.Get().IsCollapsed)
            {
                throw new InvalidOperationException("The drag selected nothing.");
            }

            _input.Handle(Pointer(PointerInputKind.Up, 150, 90, PointerButton.Left));
            _scheduler.Run();
        }

        // The microseconds of each run of a delivery, of the layout pass after it, and of the rest of its frame; then an untimed run
        // of what undoes it.
        public Parts Time(Action deliver, Action? undo)
        {
            Parts samples = Measure(_tree, _scheduler, deliver, undo);
            if (Text.Get().Length != 1_000)
            {
                throw new InvalidOperationException($"The text is {Text.Get().Length} characters long after the runs.");
            }

            return samples;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _context.Dispose();
            _atlas.Dispose();
            _rasterizer.Dispose();
            _fonts.Dispose();
        }

        private void Press(Key key, KeyModifiers modifiers)
        {
            Down(key, modifiers);
            _scheduler.Run();
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, Next()));
        }

        private void Down(Key key, KeyModifiers modifiers) =>
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, Next()));

        private PointerInput Pointer(PointerInputKind kind, int x, int y, PointerButton button) =>
            new(kind, x, y, button, PointerButtons.Left, KeyModifiers.None, kind == PointerInputKind.Down ? 1 : 0, Next(), PointerType.Mouse);

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _now += TimeSpan.FromSeconds(1);

        private ITextInputClient Client() => _ime?.Client ?? throw new InvalidOperationException("The scene has no input method.");
    }

    // The clauses of the kana, not converted (dotted), and of the kanji, the first clause the target (thick).
    private static readonly ImeAttributeRun[] Kana = [new(0, 4, DecorationStyle.Dotted, Thick: false)];
    private static readonly ImeAttributeRun[] Kanji =
    [
        new(0, 2, DecorationStyle.Solid, Thick: true),
        new(2, 3, DecorationStyle.Dotted, Thick: false),
    ];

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

    // A clock whose timers tick only when told to.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state, period != Timeout.InfiniteTimeSpan);
            _timers.Add(timer);
            return timer;
        }

        // Ticks every timer that repeats once, as the caret's does; returns how many ticked. A timer that fires once, as the hide
        // delay of the field's scroll bar (PR #1377), is left alone.
        public int Fire()
        {
            int count = 0;
            for (int i = 0; i < _timers.Count; i++)
            {
                if (_timers[i].Repeats)
                {
                    _timers[i].Tick();
                    count++;
                }
            }

            return count;
        }

        private sealed class Timer(ManualTime time, TimerCallback callback, object? state, bool repeats) : ITimer
        {
            public bool Repeats => repeats;

            public void Tick() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => _ = time._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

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

        public void Present() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
