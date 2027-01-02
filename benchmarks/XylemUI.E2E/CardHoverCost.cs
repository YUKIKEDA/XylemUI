using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The hover of a selectable Fluent card (row B11, design §13.1, "Card", "確かめ方" on costs): a filled card that can be selected
// lifts to shadow8 while the pointer is over it. No window opens: a window core is connected to the theme-follow scene's window
// tier (no GPU, a target that draws nothing) and mounted with FluentRoot.Wrap, light, as SelectionCost mounts its parts. The window
// is 1,920 x 1,600 at scale 1, with text by DirectWrite.
//
// The tree: a row of 20 selectable filled cards of 160 wide, each with a header and a description, over the todo sample with 200
// items. A transition is the pointer moved onto the first card's middle, or off it to a point of the row's right with no card;
// each frame makes one. It is timed in three stages over 31 samples after 200 unmeasured frames: the input (the move, with the
// effects it runs), the layout pass, and the rest of the frame (the draw stage). Then 1,000 frames of it are counted: the bytes,
// the layouts that ran, the frames that changed the card's shadow, and the window's main display lists built again.
internal static class CardHoverCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Width = 1_920;
    private const int Height = 1_600;
    private const int Cards = 20;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("card-hover");
        using var scene = new CardScene();
        scene.Write(report, "hover_");
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class CardScene : IDisposable
    {
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly (int X, int Y) _onCard;
        private readonly (int X, int Y) _offCard;
        private Element _first;
        private int _step;
        private int _layouts;
        private int _shadowChanges;

        public CardScene()
        {
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF));
            _window.Attach();
            _core.Mount(Root, FluentRoot.Wrap, Os, "card-hover", new Size(Width, Height), 1);
            _window.RootMounted();
            _core.Frames.RunFrame();
            (float x, float y, float w, float h) = WindowRect(_first.Node);
            _onCard = ((int)(x + (w / 2)), (int)(y + (h / 2)));
            _offCard = (Width - 20, (int)(y + (h / 2)));
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // Times the move, the layout pass, and the frame after it over the samples; then the bytes, the layouts, the shadow's changes,
        // and the main display lists built of 1,000 frames.
        public void Write(Report report, string prefix)
        {
            for (int i = 0; i < 200; i++)
            {
                Frame();
            }

            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Move();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _core.Frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                change[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(change));
            report.Number(prefix + "input_us_max", change.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int layouts = _layouts;
            int shadows = _shadowChanges;
            int builds = _core.Frames.MainBuilds;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts", _layouts - layouts);
            report.Number(prefix + "shadow_changes", _shadowChanges - shadows);
            report.Number(prefix + "window_builds", _core.Frames.MainBuilds - builds);
        }

        public void Dispose()
        {
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The root function: the row of cards over the todo sample. The first card's shadow is watched by the frames: a frame that
        // changed it is counted after the frame (CountShadow).
        private Element Root()
        {
            var model = new TodoModel();
            for (int i = 0; i < 200; i++)
            {
                _ = model.Add($"Item {i + 1}");
            }

            var cards = new Element[Cards];
            for (int i = 0; i < Cards; i++)
            {
                var options = new CardOptions { Selected = Signal.Create(false) };
                cards[i] = Fluent.Card(options, Fluent.CardHeader(Elements.Text($"Card {i + 1}"), Elements.Text("A description"))).Width(160);
            }

            _first = cards[0];
            return Elements.Column(Elements.Row(cards).Gap(8), TodoApp.Todo(model)).Padding(40).AlignItems(AlignItems.FlexStart);
        }

        // The pointer onto the first card's middle, or off it.
        private void Move()
        {
            (int x, int y) = _step++ % 2 == 0 ? _onCard : _offCard;
            _core.Input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
        }

        private void Frame()
        {
            BoxShadow before = Shadow();
            Move();
            _core.Frames.RunFrame();
            if (!Shadow().Equals(before))
            {
                _shadowChanges++;
            }
        }

        // The key shadow of the first card's face: the card's root holds its face.
        private BoxShadow Shadow() => _tree.Nodes.GetRef(_tree.Nodes.GetRef(_first.Node).FirstChild).Visual?.Shadow ?? default;

        // A node's rectangle in the window: its own, moved by each of its ancestors'.
        private (float X, float Y, float Width, float Height) WindowRect(NodeHandle node)
        {
            Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
            float x = rect.X;
            float y = rect.Y;
            for (NodeHandle parent = _tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.Nodes.GetRef(parent).Layout.Rect;
                x += box.X;
                y += box.Y;
            }

            return (x, y, rect.Width, rect.Height);
        }
    }
}
