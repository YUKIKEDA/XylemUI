using System.Diagnostics;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of one edit of a document shown by the document view (row RT1, design §13.1, "書式のある文字を編集する欄"), in a
// window of 640 x 720 with text, with no GPU: the end condition of the row's first part names the edit of one item in a document
// of one list of 10,000 items, and the edit of one block in a document of 10,000 paragraphs. Each edit puts the block at the top
// in place of the one that was there, the only way the document changes on main: for the list, a new list whose middle item has
// its text changed and the other items are the same objects. Each edit is timed in three parts, as the todo scene does: the
// change (the document's call, whose effects make the changed row again at once), the layout pass, and the rest of the frame.
// The bytes of the change and of the frame are counted too, as the mean of the samples. The edit is undone after each sample,
// untimed, so that every sample starts from the same document. After each edit, the scene checks that the document holds the new
// text, and stops when it does not.
internal static class DocumentEditCost
{
    private const int Count = 10_000;
    private const int Samples = 31;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("document-edit");
        report.Number("blocks", Count);
        Measure(report, "list", ListDocument());
        Measure(report, "paragraphs", ParagraphDocument());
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

    // The edit of the middle item of the list, or of the middle paragraph: its text with one character more.
    private static (int Index, Block Block) Edit(Document document, string text)
    {
        if (document.Blocks[0] is ListBlock list)
        {
            var items = new ListItemBlock[list.Items.Count];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = list.Items[i];
            }

            items[Count / 2] = new ListItemBlock(null, new ParagraphBlock(new InlineText(text)));
            return (0, new ListBlock(list.Start, items));
        }

        return (Count / 2, new ParagraphBlock(new InlineText(text)));
    }

    private static string TextAt(Document document) =>
        document.Blocks[0] is ListBlock list
            ? ((ParagraphBlock)list.Items[Count / 2].Blocks[0]).Text.Text
            : ((ParagraphBlock)document.Blocks[Count / 2]).Text.Text;

    private static void Measure(Report report, string name, Document document)
    {
        long mountStart = Stopwatch.GetTimestamp();
        using var scene = new DocumentScene(document);
        report.Number($"{name}_mount_ms", Stopwatch.GetElapsedTime(mountStart).TotalMilliseconds);
        string original = TextAt(document);
        string edited = original + "x";
        var change = new double[Samples];
        var layout = new double[Samples];
        var draw = new double[Samples];
        long changeBytes = 0;
        long frameBytes = 0;
        for (int i = -3; i < Samples; i++)
        {
            (int index, Block block) = Edit(document, edited);
            (double c, double l, double d, long cb, long fb) = scene.Time(() => document.Replace(index, block));
            if (TextAt(document) != edited)
            {
                throw new InvalidOperationException("The edit did not change the document.");
            }

            (index, block) = Edit(document, original);
            _ = scene.Time(() => document.Replace(index, block));
            if (i >= 0)
            {
                (change[i], layout[i], draw[i]) = (c, l, d);
                changeBytes += cb;
                frameBytes += fb;
            }
        }

        report.Number($"{name}_change_us_p50", Median(change));
        report.Number($"{name}_layout_us_p50", Median(layout));
        report.Number($"{name}_draw_stage_us_p50", Median(draw));
        report.Number($"{name}_change_us_max", change.Max());
        report.Number($"{name}_change_bytes", (double)changeBytes / Samples);
        report.Number($"{name}_frame_bytes", (double)frameBytes / Samples);
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // The tree with text tools, its frames, and the document view mounted over the document.
    private sealed class DocumentScene : IDisposable
    {
        private readonly XylemUI.Platform.Windows.DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new XylemUI.Platform.Windows.DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly ScopeHandle _scope;

        public DocumentScene(Document document)
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiTree.Current = _tree;
            try
            {
                // The view reads the primitives' strings of the locale, for the names of its quotes.
                Func<Element> view = () => Primitive.DocumentView(document);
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

        // The microseconds of a change, of the layout pass after it, and of the rest of the frame; the bytes of the change and of
        // the pass and frame.
        public (double Change, double Layout, double Draw, long ChangeBytes, long FrameBytes) Time(Action change)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            change();
            long changed = Stopwatch.GetTimestamp();
            long between = GC.GetAllocatedBytesForCurrentThread();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();

            // The pass ran apart, so the frame would see no work and skip the display list: a mark on the root makes it build the
            // list, which a frame that draws builds whole (design §5.0.1).
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long after = GC.GetAllocatedBytesForCurrentThread();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                between - before,
                after - between
            );
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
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
