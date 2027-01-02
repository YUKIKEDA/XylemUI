using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the frames in which the shadows of text move (row T14, design §4.8), with no window and no GPU: a column of 100 texts of
// 33 characters of Japanese at 14 px, whose shadows go from one list to the other and back over 500 ms each. Each sample moves the clock
// by 16 ms and times one whole frame: the mixing of the shadows, the build of the list, and the images of the glyphs, whose bytes the
// atlas gets.
//
// - still: every text has a shadow with a blur radius of 4 that does not move; the window is drawn again.
// - color: the shadow's color and offset move, which need no image of their own.
// - blur: the blur radius moves from 4 to 16 too: every step of it needs an image of each glyph. blur_first is the first move alone, in
//   which the images are made; blur, the moves after it, which find them in the atlas.
// - one: as blur, for one text of the 100; the others have no shadow. one_first as blur_first.
//
// Each form has a tree and an atlas of its own.
internal static class TextShadowMoveCost
{
    private const int Texts = 100;
    private const int Length = 33;
    private const int MoveFrames = 33;
    private const int Moves = 40;
    private const string Sentence = "朝の駅前では、店の人が看板を出し、通りを掃いていた。雨が上がったので、傘を畳んで川沿いの道を歩くことにした。";

    private static readonly TextShadows Low = [new(Color.FromRgb(0x3060C0), new Vector2(1, 2), 4)];
    private static readonly TextShadows Far = [new(Color.FromRgb(0xC06030), new Vector2(2, 4), 4)];
    private static readonly TextShadows High = [new(Color.FromRgb(0xC06030), new Vector2(2, 4), 16)];

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("text-shadow-move");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        Time(report, context, "still", Low, one: false);
        Time(report, context, "color", Far, one: false);
        Time(report, context, "blur", High, one: false);
        Time(report, context, "one", High, one: true);
        return 0;
    }

    private static void Time(Report report, TextContext context, string name, TextShadows other, bool one)
    {
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        var tree = new UiTree(context);
        var time = new StepClock();
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new NoScheduler(), Color.FromRgb(0xFFFFFF), time: time);
        Signal<TextShadows?> shadows = Signal.Create<TextShadows?>(Low);
        string text = Sentence + Sentence + Sentence;
        ScopeHandle scope;
        UiWindow.Current = tree.MainWindow;
        try
        {
            scope = Scope.Create(() =>
            {
                var texts = new Element[Texts];
                for (int i = 0; i < Texts; i++)
                {
                    texts[i] = Elements.Text(text.Substring(i % Sentence.Length, Length)).FontSize(14).Foreground(Color.FromRgb(0x202020));
                }

                Element column = Column(texts);
                Element moving = one ? texts[Texts / 2] : column;
                _ = moving.TextShadows(shadows).Transition(NodeProperties.TextShadows, TimeSpan.FromMilliseconds(500));
                tree.AppendChild(root, column.Node);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        frames.Resize(new Size(1_200, 2_400), 1);
        frames.RunFrame();
        var first = new List<double>(MoveFrames);
        var rest = new List<double>(MoveFrames * Moves);
        long bytes = 0;
        int moved = 0;
        for (int move = 0; move < Moves; move++)
        {
            shadows.Set(move % 2 == 0 ? other : Low);
            for (int i = 0; i < MoveFrames; i++)
            {
                time.Now += TimeSpan.FromMilliseconds(16);
                Invalidation.Invalidate(tree, root, ChangeKind.Color);
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                frames.RunFrame();
                double took = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                (move == 0 ? first : rest).Add(took);
                bytes += move < 2 ? 0 : GC.GetAllocatedBytesForCurrentThread() - before;
                moved += tree.MainWindow.Animations.Count > 0 ? 1 : 0;
            }
        }

        Scope.Dispose(scope);
        report.Series($"{name}_first_us", first);
        report.Series($"{name}_us", rest);
        report.Number($"{name}_bytes", bytes);
        report.Number($"{name}_moved", moved);
        report.Number($"{name}_pages", atlas.GetPageCount(GlyphCoverage.Gray));
        report.Number($"{name}_evictions", atlas.EvictionCount);
    }

    // A clock that moves only when the scene moves it.
    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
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
