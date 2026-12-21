using System.Diagnostics;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The draw stage of a tree whose leaves have a state group's look (row P02d5, design §2.13, "親の状態に従う子の見た目"), with no window
// and no GPU: a window of 800 x 600 whose root holds one box marked with a state group's key, and under it 1,000 leaves of 10 x 10
// in rows of 40, each the end of a chain of boxes that puts it 1 or 10 levels below the mark. Three trees of each depth take turns:
// "plain", whose leaves have a background alone; "group", whose leaves also have a group hovered look, with the mark not hovered, so
// that each leaf walks its ancestors to the mark and finds it in no state; and "group_hovered", the same with the mark hovered, so
// that each leaf also lays the look over its values. Each frame changes the background of a node of 1 x 1 at the root's end, so
// that the frame draws the whole tree again as frames --tree does, and changes no layout. The draw stage is the time from the frame's
// start to the target's Draw (the display list from the tree), in blocks of 60 frames for each tree in turn, after 480 unmeasured,
// 4,800 frames for each depth.
internal static class StateGroupDrawCost
{
    private const int Leaves = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("group-draw");
        string[] names = ["plain", "group", "group_hovered"];
        foreach (int depth in new[] { 1, 10 })
        {
            Scene[] scenes = [new Scene(depth, group: false, hovered: false), new Scene(depth, true, false), new Scene(depth, true, true)];
            var times = names.Select(static _ => new List<double>()).ToArray();
            for (int i = 0; i < 4_800; i++)
            {
                int side = (i / 60) % 3;
                double us = scenes[side].Frame();
                if (i >= 480 && i % 60 >= 2)
                {
                    times[side].Add(us);
                }
            }

            for (int side = 0; side < names.Length; side++)
            {
                report.Series($"draw_us_depth_{depth}_{names[side]}", times[side]);
                report.Number($"walks_per_frame_depth_{depth}_{names[side]}", scenes[side].WalksPerFrame);
            }

            foreach (Scene scene in scenes)
            {
                scene.Dispose();
            }
        }

        return 0;
    }

    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly Target _target = new();
        private readonly NodeHandle _changed;
        private int _frameCount;
        private long _walksBefore;

        public Scene(int depth, bool group, bool hovered)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle { Width = Length.Px(800), Height = Length.Px(600) });
            NodeHandle mark = _tree.CreateNode(new LayoutStyle { Width = Length.Px(800), Height = Length.Px(600) });
            _tree.AppendChild(root, mark);
            var key = new StateGroup();
            _tree.SetStateGroup(mark, key);
            var look = new PaintStyle { Background = new Paint(Color.FromRgb(0xC42B1C)) };
            var fill = new Paint(Color.FromRgb(0x0F6CBD));
            for (int i = 0; i < Leaves; i++)
            {
                NodeHandle parent = mark;
                var place = new LayoutStyle
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Px((i % 40) * 20),
                        LengthPercentageAuto.Px((i / 40) * 20),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    ),
                    Width = Length.Px(10),
                    Height = Length.Px(10),
                };
                for (int level = 1; level < depth; level++)
                {
                    NodeHandle box = _tree.CreateNode(level == 1 ? place : new LayoutStyle { Width = Length.Px(10), Height = Length.Px(10) });
                    _tree.AppendChild(parent, box);
                    parent = box;
                }

                NodeHandle leaf = _tree.CreateNode(depth == 1 ? place : new LayoutStyle { Width = Length.Px(10), Height = Length.Px(10) });
                _tree.AppendChild(parent, leaf);
                _tree.SetBackground(leaf, fill);
                if (group)
                {
                    _tree.SetGroupStyle(leaf, key, PseudoState.Hovered, look);
                }
            }

            _changed = _tree.CreateNode(new LayoutStyle { Width = Length.Px(1), Height = Length.Px(1) });
            _tree.AppendChild(root, _changed);
            if (hovered)
            {
                _tree.SetPseudoState(mark, PseudoState.Hovered, true);
            }

            _frames = new WindowFrames(_tree, root, _target, _atlas, new NoScheduler(), default);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            if (_tree.GroupLookNodes != (group ? Leaves : 0))
            {
                throw new InvalidOperationException("The tree does not count the leaves' group looks.");
            }
        }

        // The walks of the leaves to their mark in each measured frame: the leaves of a group tree, 0 for the plain one.
        public double WalksPerFrame => _frameCount == 0 ? 0 : (double)(_tree.GroupWalks - _walksBefore) / _frameCount;

        // The microseconds from the frame's start to the target's Draw.
        public double Frame()
        {
            _tree.SetBackground(_changed, new Paint(Color.FromRgb((_frameCount & 1) == 0 ? 0x000000u : 0xFFFFFFu)));
            if (_frameCount == 0)
            {
                _walksBefore = _tree.GroupWalks;
            }

            _frameCount++;
            long start = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            if (_target.DrawnAt == 0)
            {
                throw new InvalidOperationException("The frame drew nothing.");
            }

            double us = Stopwatch.GetElapsedTime(start, _target.DrawnAt).TotalMicroseconds;
            _target.DrawnAt = 0;
            return us;
        }

        public void Dispose() => _atlas.Dispose();
    }

    // Records when the frame's display lists reach it.
    private sealed class Target : IRenderTarget
    {
        public long DrawnAt { get; set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            DrawnAt = Stopwatch.GetTimestamp();

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
