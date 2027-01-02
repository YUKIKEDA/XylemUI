using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of scrolling a long document in the document view (row DV6, design §13.1, "行"; row DV4's "長い文書のスクロールのフレーム"):
// a document of one list of 10,000 items ("list"), and one of 10,000 paragraphs ("paragraphs"), each item and paragraph a line of
// text, in a view of 640 x 720 with text and no GPU. The app sets the position 7 px further a frame, over 2,520 px and back, so
// that the view makes rows and drops them. A frame is timed in three stages: the input (the position's write), the
// materialization with its layout passes and the batch after them, and the rest of the frame (the draw stage); with the median
// and the largest of each over the samples. Then over 1,000 such frames: the bytes each stage allocates, and the frames that
// made or dropped no row with the bytes they allocated (0 is the threshold: making a row allocates). Row DV6's end condition names the frame
// path's bytes, and its before is the view that makes the whole list as one row.
internal static class DocumentScrollCost
{
    private const int Count = 10_000;
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const float Width = 640;
    private const float Height = 720;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("document-scroll");
        report.Number("blocks", Count);
        using (var scene = new DocumentScene(ListDocument()))
        {
            scene.Write(report, "list");
        }

        using (var scene = new DocumentScene(ParagraphDocument()))
        {
            scene.Write(report, "paragraphs");
        }

        return 0;
    }

    private static Document ListDocument()
    {
        var items = new ListItemBlock[Count];
        for (int i = 0; i < Count; i++)
        {
            items[i] = new ListItemBlock(null, new ParagraphBlock(new InlineText($"Item {i + 1} of the list, with a few words")));
        }

        return new Document(new ListBlock(null, items));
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

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // The tree with text tools, its frames, and the document view mounted over the document, with the list's state that scrolls it.
    private sealed class DocumentScene : IDisposable
    {
        private readonly XylemUI.Platform.Windows.DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new XylemUI.Platform.Windows.DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly VirtualListState _state = new();
        private int _step;

        public DocumentScene(Document document)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);

            // The window's size first, as a window lays its root out before the app's function mounts.
            _frames.Resize(new Size(Width, Height), 1);
            UiTree.Current = _tree;
            try
            {
                // The view reads the primitives' strings of the locale, for the names of its quotes. Its height is the window's: with
                // none, the box takes the height of all its rows, and every row is made and drawn.
                Func<Element> view = () => Primitive.DocumentView(document, DocumentLook.Plain, null, _state).Height(Height);
                _scope = Scope.Create(() => _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            Frame();
        }

        // Times the stages over the samples, then counts the bytes and the frames that made no row over 1,000 frames.
        public void Write(Report report, string name)
        {
            _step = 0;
            for (int i = 0; i < 400; i++)
            {
                _ = Step(out _, out _, out _);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _ = Step(out input[i], out layout[i], out draw[i]);
            }

            report.Number(name + "_input_us_p50", Median(input));
            report.Number(name + "_input_us_max", input.Max());
            report.Number(name + "_layout_us_p50", Median(layout));
            report.Number(name + "_layout_us_max", layout.Max());
            report.Number(name + "_frame_us_p50", Median(draw));
            report.Number(name + "_frame_us_max", draw.Max());

            int quiet = 0;
            long quietBytes = 0;
            var bytes = default(StageBytes);
            for (int i = 0; i < Frames; i++)
            {
                StageBytes step = Step(out _, out _, out _);
                bytes = new StageBytes(bytes.Input + step.Input, bytes.Layout + step.Layout, bytes.Frame + step.Frame, false);
                if (!step.Made)
                {
                    quiet++;
                    quietBytes += step.Input + step.Layout + step.Frame;
                }
            }

            report.Number(name + "_input_bytes_per_frame", (double)bytes.Input / Frames);
            report.Number(name + "_layout_bytes_per_frame", (double)bytes.Layout / Frames);
            report.Number(name + "_frame_bytes_per_frame", (double)bytes.Frame / Frames);
            report.Number(name + "_frames_making_nothing", quiet);
            report.Number(name + "_bytes_of_frames_making_nothing", quietBytes);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // One frame: the position 7 px further down, over 2,520 px and back; the materialization with its layout passes and the
        // batch after them, as RunFrame runs them; and the frame. A frame made or dropped a row when the first materialization round did.
        private StageBytes Step(out double input, out double layout, out double draw)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int t = _step++ % 720;
            float at = (t < 360 ? t : 720 - t) * 7;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            _ = _state.Scroll.SetOffset(new Vector2(0, at));
            long t1 = Stopwatch.GetTimestamp();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            bool made = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            _tree.PublishLayoutValues();
            long t2 = Stopwatch.GetTimestamp();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long t3 = Stopwatch.GetTimestamp();
            long b3 = GC.GetAllocatedBytesForCurrentThread();
            input = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
            layout = Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds;
            draw = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
            return new StageBytes(b1 - b0, b2 - b1, b3 - b2, made);
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }
    }

    // The bytes each stage of a frame allocated: the input, the materialization with its layout passes, and the rest of the frame;
    // and whether the frame made or dropped a row.
    private readonly record struct StageBytes(long Input, long Layout, long Frame, bool Made);

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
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
