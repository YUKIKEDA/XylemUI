using System.Diagnostics;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the field that edits a document (row RT1's second part, design §13.1, "書式のある文字を編集する欄"), over a
// document of 10,000 paragraphs in a window of 640 x 720 with text and no GPU: the field as high as the window, which makes the
// blocks that show and the caret's block (the maker's choice A of the design), against the field with no height, which is as high
// as all its blocks and makes every one (Q2 of the part's brief). For each, the scene times the mount with its first frame, and a
// character typed at the end of the first block through the field's client of the input method, as the input method types, per
// sample, each more than 300 ms after the last: the change and the frame after it, which lays out and draws only what the change
// marked, what a user typing pays, and the bytes of that frame. After each sample, the scene checks that the block holds the new
// text, and stops when it does not.
internal static class RichTextFieldCost
{
    private const int Count = 10_000;
    private const int Samples = 31;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("rich-text-field");
        report.Number("blocks", Count);
        Measure(report, "bounded", bounded: true);
        Measure(report, "unbounded", bounded: false);
        return 0;
    }

    private static Document ParagraphDocument()
    {
        var blocks = new Block[Count];
        for (int i = 0; i < Count; i++)
        {
            blocks[i] = new ParagraphBlock(new InlineText($"Paragraph {i + 1} of the document, with a few words"));
        }

        return new Document(blocks);
    }

    private static void Measure(Report report, string name, bool bounded)
    {
        Document document = ParagraphDocument();
        long mountStart = Stopwatch.GetTimestamp();
        using var scene = new FieldScene(document, bounded);
        report.Number($"{name}_mount_ms", Stopwatch.GetElapsedTime(mountStart).TotalMilliseconds);
        var typed = new double[Samples];
        var frame = new double[Samples];
        long frameBytes = 0;
        for (int i = -3; i < Samples; i++)
        {
            scene.Advance(TimeSpan.FromSeconds(1));
            string before = ((ParagraphBlock)document.Blocks[0]).Text.Text;
            (double c, double f, long fb) = scene.TimeTyping();
            if (((ParagraphBlock)document.Blocks[0]).Text.Text != before + "x")
            {
                throw new InvalidOperationException("The field did not type.");
            }

            if (i >= 0)
            {
                (typed[i], frame[i]) = (c, f);
                frameBytes += fb;
            }
        }

        report.Number($"{name}_typed_us_p50", Median(typed));
        report.Number($"{name}_typed_frame_us_p50", Median(frame));
        report.Number($"{name}_typed_frame_bytes", (double)frameBytes / Samples);
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // The tree with text tools, its frames, and the field mounted over the document.
    private sealed class FieldScene : IDisposable
    {
        private readonly XylemUI.Platform.Windows.DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new XylemUI.Platform.Windows.DirectWriteGlyphRasterizer());
        private readonly ManualTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly ScopeHandle _scope;
        private NodeHandle _field;

        public FieldScene(Document document, bool bounded)
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            UiTree.Current = _tree;
            try
            {
                // The field reads the primitives' strings of the locale. With no height, the box takes the height of all its rows,
                // the viewport covers the document, and every row is made and drawn.
                Func<Element> view = () =>
                {
                    Element field = Primitive.RichTextField(document);
                    _field = field.Node;
                    return bounded ? field.Height(720) : field;
                };
                _scope = Scope.Create(() => _tree.AppendChild(_root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(640, 720), 1);
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            _frames.RunFrame();
        }

        public void Advance(TimeSpan by) => _time.Advance(by);

        // The microseconds of a character typed at the end of the first block through the field's client, and of the frame after
        // it, with no mark of its own; the bytes of the frame.
        public (double Change, double Frame, long FrameBytes) TimeTyping()
        {
            ITextInputClient client = _tree.TextInputClientOf(_field) ?? throw new InvalidOperationException("The field has no client.");
            int end = client.Length;
            long start = Stopwatch.GetTimestamp();
            client.Replace(end, end, "x");
            long changed = Stopwatch.GetTimestamp();
            long before = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long after = GC.GetAllocatedBytesForCurrentThread();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, drawn).TotalMicroseconds,
                after - before
            );
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }
    }

    // A clock whose time moves only when told to, and whose timers, if anything in the window sets one, never tick.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by) => _now += by.Ticks;

        private sealed class Timer(ManualTime time) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => _ = time._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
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
}
