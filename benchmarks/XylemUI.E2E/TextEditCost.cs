using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a text field's edit path (row B9's second implementation PR, design §13.1, "測ること" 1 and 7, and the stages the PR
// adds to a keystroke): the field of TextFieldCost (many lines, 1,000 characters of an English sentence at 14 px in the Windows
// fonts, about 20 lines, with the focus), with no window. Each sample is a character typed, with its layout pass and the rest of its
// frame, after 20 unmeasured, of 400; then an untimed Backspace, with its frame, which the scene checks took the character out.
// *_us is the whole of a sample; *_input_us_p50, *_layout_us_p50, and *_draw_us_p50 its three stages; *_bytes the bytes one sample
// allocates on the UI thread, the median of the samples (each counted around its delivery, layout pass, and frame); *_input_bytes
// and *_layout_bytes the medians of the bytes of its delivery and of its layout pass.
//
// - plain_end_: no formatter, typed at the end (TextFieldCost's text_field_type_1000_chars).
// - identity_end_: a formatter that returns the value after the edit as it is (measure 1: it allocates nothing more than plain_end_).
// - plain_start_: no formatter, typed at the start.
// - ranges_start_: a TextEditing holding 10 atomic ranges, the words at every 100th character, after the caret, typed at the start:
//   each keystroke moves the 10 ranges (measure 7: as many bytes as plain_start_, with no decorator).
// - decorated_start_: ranges_start_ with a decorator that writes nothing: the decorated way of writing the text, with no look.
// - mentions_start_: ranges_start_ with a decorator that colors each range, as the mention field's theme does.
// - grow_end_ and lines_end_: the field with no height of its own, typed at the end; lines_end_ with MinLines 2 and MaxLines 10, so
//   that the leaf's height is held at 10 lines and its lines past them overflow it; grow_end_ with neither, as high as its lines.
internal static class TextEditCost
{
    private const string Sentence = "The quick brown fox jumps over the lazy dog. ";
    private const int Samples = 400;
    private const int Warm = 20;
    private static readonly SpanStyle Mention = new(Color: Color.FromRgb(0x0F6CBD));

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("text-edit");
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        try
        {
            TextFormatter identity = static (in TextEdit _, in TextEdit after) => after;
            Run(report, "plain_end", new TextFieldOptions { Multiline = true }, atStart: false);
            Run(report, "identity_end", new TextFieldOptions { Multiline = true, Formatters = [identity] }, atStart: false);
            Run(report, "plain_start", new TextFieldOptions { Multiline = true }, atStart: true);
            Run(report, "ranges_start", new TextFieldOptions { Multiline = true, Editing = new TextEditing() }, atStart: true, ranges: true);
            Run(
                report,
                "decorated_start",
                new TextFieldOptions
                {
                    Multiline = true,
                    Editing = new TextEditing(),
                    Decorate = static (string _, IReadOnlyList<AtomicRange> _, ref TextDecorationWriter _) => { },
                },
                atStart: true,
                ranges: true
            );
            Run(
                report,
                "mentions_start",
                new TextFieldOptions
                {
                    Multiline = true,
                    Editing = new TextEditing(),
                    Decorate = DecorateMentions,
                },
                atStart: true,
                ranges: true
            );
            Run(report, "grow_end", new TextFieldOptions { Multiline = true }, atStart: false, ownHeight: false);
            Run(
                report,
                "lines_end",
                new TextFieldOptions
                {
                    Multiline = true,
                    MinLines = 2,
                    MaxLines = 10,
                },
                atStart: false,
                ownHeight: false
            );
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        return 0;
    }

    // Colors each atomic range, by index: a foreach over the interface would box its enumerator.
    private static void DecorateMentions(string text, IReadOnlyList<AtomicRange> ranges, ref TextDecorationWriter writer)
    {
        for (int i = 0; i < ranges.Count; i++)
        {
            writer.Style(ranges[i].Start, ranges[i].Length, in Mention);
        }
    }

    private static void Run(Report report, string name, TextFieldOptions options, bool atStart, bool ranges = false, bool ownHeight = true)
    {
        using var scene = new Scene(options, atStart, ranges, ownHeight);
        List<double> total = new(Samples);
        List<double> input = new(Samples);
        List<double> layout = new(Samples);
        List<double> draw = new(Samples);
        List<double> bytes = new(Samples);
        List<double> inputBytes = new(Samples);
        List<double> layoutBytes = new(Samples);
        for (int i = 0; i < Samples + Warm; i++)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scene.Type();
            long delivered = Stopwatch.GetTimestamp();
            long afterInput = GC.GetAllocatedBytesForCurrentThread();
            LayoutEngine.RunLayoutPass(scene.Tree);
            long laidOut = Stopwatch.GetTimestamp();
            long afterLayout = GC.GetAllocatedBytesForCurrentThread();
            scene.Frame();
            long drawn = Stopwatch.GetTimestamp();
            long made = GC.GetAllocatedBytesForCurrentThread() - allocated;
            scene.Erase();
            if (i >= Warm)
            {
                total.Add(Stopwatch.GetElapsedTime(start, drawn).TotalMicroseconds);
                input.Add(Stopwatch.GetElapsedTime(start, delivered).TotalMicroseconds);
                layout.Add(Stopwatch.GetElapsedTime(delivered, laidOut).TotalMicroseconds);
                draw.Add(Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds);
                bytes.Add(made);
                inputBytes.Add(afterInput - allocated);
                layoutBytes.Add(afterLayout - afterInput);
            }
        }

        report.Series(name + "_us", total);
        report.Number(name + "_input_us_p50", Median(input));
        report.Number(name + "_layout_us_p50", Median(layout));
        report.Number(name + "_draw_us_p50", Median(draw));
        report.Number(name + "_bytes", Median(bytes));
        report.Number(name + "_input_bytes", Median(inputBytes));
        report.Number(name + "_layout_bytes", Median(layoutBytes));
        report.Number(name + "_height", scene.Height);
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
        private readonly Signal<string> _text;
        private readonly TextEditing? _editing;
        private readonly NodeHandle _field;
        private readonly int _lastStart;
        private readonly InputClock _clock = new();

        public Scene(TextFieldOptions options, bool atStart, bool ranges, bool ownHeight)
        {
            _atlas = new GlyphAtlas(_rasterizer);
            _context = new TextContext(_fonts);
            Tree = new UiTree(_context);
            NodeHandle root = Tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(Tree, root, new NoTarget(), _atlas, _scheduler, Color.FromRgb(0xFFFFFF), time: _clock);
            _text = Signal.Create(string.Concat(Enumerable.Repeat(Sentence, (1_000 / Sentence.Length) + 1))[..1_000]);
            _editing = options.Editing;
            NodeHandle field = default;
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the multiline field's scroll bar reads for its name (PR #1377 gave the field the
                    // bar): without them the field throws while it is made.
                    Func<Element> view = () =>
                    {
                        Element made = Primitive.TextField(_text, options).Width(400);
                        made = ownHeight ? made.Height(300) : made;
                        field = made.Node;
                        return made;
                    };
                    Tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _field = field;
            frames.Resize(new Size(420, 800), 1);
            frames.RunFrame();
            _input = new WindowInput(Tree, frames, new NoPlatform());
            _input.SetActive(true);
            if (!Tree.MainWindow.Focus.Focus(field))
            {
                throw new InvalidOperationException("The text field did not take the focus.");
            }

            // The words at every 100th character become atomic ranges of the same text, after the caret at the start.
            if (ranges)
            {
                for (int at = 100; at < 1_000; at += 100)
                {
                    int word = _text.Peek()[at] == ' ' ? at + 1 : at;
                    int start = _text.Peek().LastIndexOf(' ', word) + 1;
                    int end = _text.Peek().IndexOf(' ', word);
                    _editing!.InsertAtomic(new TextSelection(start, end), _text.Peek()[start..end], at);
                }

                _editing!.InsertAtomic(new TextSelection(0, 3), "The", 0);
                if (_editing.AtomicRanges.Get().Count != 10)
                {
                    throw new InvalidOperationException("The field does not hold 10 atomic ranges.");
                }

                _lastStart = _editing.AtomicRanges.Get()[^1].Start;
            }

            Press(atStart ? Key.Home : Key.End, KeyModifiers.Control);
            _scheduler.Run();
        }

        public UiTree Tree { get; }

        public float Height => Tree.Nodes.GetRef(_field).Layout.Rect.Height;

        // Delivers a character typed at the caret.
        public void Type() => _ = _input.Handle(new TextInput("a", Next()));

        public void Frame() => _scheduler.Run();

        // Deletes the character, with its frame, after checking that it went in and moved the ranges after it.
        public void Erase()
        {
            if (_text.Peek().Length != 1_001)
            {
                throw new InvalidOperationException("The typed character did not go in.");
            }

            if (_editing is { } editing && editing.AtomicRanges.Get()[^1].Start != _lastStart + 1)
            {
                throw new InvalidOperationException("The typed character did not move the atomic ranges.");
            }

            Press(Key.Back, KeyModifiers.None);
            if (_text.Peek().Length != 1_000)
            {
                throw new InvalidOperationException("The Backspace did not take the character out.");
            }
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
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, Next()));
            _scheduler.Run();
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, Next()));
        }

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _clock.Next();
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

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
