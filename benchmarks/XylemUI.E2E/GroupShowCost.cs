using System.Diagnostics;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The hover change of a list's row whose button its group's look shows (row G1, design §2.13, "状態の間だけ見せる"), with no window
// and no GPU: a window of 800 x 20,000 whose root holds 1,000 rows of 200 x 20, one under another, each marked with one state
// group's key and holding a label of 160 x 16 and a focusable button of 30 x 16 after it, the accessibility tree made. In "shown"
// each button is hidden and its group hovered and focus-within looks set Visibility.Visible, as the todo sample's remove button; in
// "colored", the control, each button is shown and its group hovered look sets a background instead, so that the same hover change
// marks the same mark with no visibility to set. The pointer moves between the first and the second row, right of their button (x 195),
// so that each move changes which row is hovered. One hover change is timed in three parts: the move (the input's work, the states,
// and in "shown" the two buttons' visibility with the focus order and the accessibility marks), the accessibility stage after it,
// and the frame that draws it; the bytes the three allocate are counted around them (in "shown" they hold the accessibility node
// the stage makes for the button shown again, 288 bytes in the headless tests). 400 unmeasured moves, then 4,000 measured, by turns
// of 100 between the two trees. A tree whose moves do not change what they should throws.
internal static class GroupShowCost
{
    private const int Rows = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("group-show");
        report.Number("rows", Rows);
        string[] names = ["shown", "colored"];
        Scene[] scenes = [new Scene(shows: true), new Scene(shows: false)];
        var input = names.Select(static _ => new List<double>()).ToArray();
        var stage = names.Select(static _ => new List<double>()).ToArray();
        var frame = names.Select(static _ => new List<double>()).ToArray();
        var total = names.Select(static _ => new List<double>()).ToArray();
        long[] bytes = new long[names.Length];
        for (int i = 0; i < 4_400; i++)
        {
            int side = (i / 100) % scenes.Length;
            (double move, double a11y, double draw, long allocated) = scenes[side].Change();
            if (i >= 400)
            {
                input[side].Add(move);
                stage[side].Add(a11y);
                frame[side].Add(draw);
                total[side].Add(move + a11y + draw);
                bytes[side] += allocated;
            }
        }

        for (int side = 0; side < names.Length; side++)
        {
            report.Series($"move_us_{names[side]}", input[side]);
            report.Series($"a11y_stage_us_{names[side]}", stage[side]);
            report.Series($"frame_us_{names[side]}", frame[side]);
            report.Series($"hover_change_us_{names[side]}", total[side]);
            report.Number($"bytes_{names[side]}", bytes[side]);
            report.Number($"mark_show_dependents_{names[side]}", scenes[side].ShowDependents);
        }

        foreach (Scene scene in scenes)
        {
            scene.Dispose();
        }

        return 0;
    }

    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly Target _target = new();
        private readonly WindowInput _input;
        private readonly bool _shows;
        private readonly NodeHandle[] _rows = new NodeHandle[2];
        private readonly NodeHandle[] _buttons = new NodeHandle[2];
        private int _moves;

        public Scene(bool shows)
        {
            _shows = shows;
            NodeHandle root = _tree.CreateNode(new LayoutStyle { Width = Length.Px(800), Height = Length.Px(Rows * 20) });
            var key = new StateGroup();
            var label = new Paint(Color.FromRgb(0x0F6CBD));
            var button = new Paint(Color.FromRgb(0x3366CC));
            PaintStyle look = shows ? new PaintStyle { Visibility = Visibility.Visible } : new PaintStyle { Background = Color.FromRgb(0x4477DD) };
            for (int i = 0; i < Rows; i++)
            {
                NodeHandle row = _tree.CreateNode(
                    new LayoutStyle
                    {
                        Position = Position.Absolute,
                        Inset = new EdgeInsets<LengthPercentageAuto>(
                            LengthPercentageAuto.Px(0),
                            LengthPercentageAuto.Px(i * 20),
                            LengthPercentageAuto.Auto,
                            LengthPercentageAuto.Auto
                        ),
                        Width = Length.Px(200),
                        Height = Length.Px(20),
                        Algorithm = LayoutAlgorithm.Flex.Row,
                    }
                );
                _tree.AppendChild(root, row);
                _tree.SetStateGroup(row, key);
                NodeHandle text = _tree.CreateNode(new LayoutStyle { Width = Length.Px(160), Height = Length.Px(16) });
                _tree.AppendChild(row, text);
                _tree.SetBackground(text, label);
                NodeHandle remove = _tree.CreateNode(new LayoutStyle { Width = Length.Px(30), Height = Length.Px(16) });
                _tree.AppendChild(row, remove);
                _tree.SetBackground(remove, button);
                _tree.SetFocusable(remove, true);
                _tree.SetGroupStyle(remove, key, PseudoState.Hovered, look);
                if (shows)
                {
                    _tree.SetVisibility(remove, Visibility.Hidden);
                    _tree.SetGroupStyle(remove, key, PseudoState.FocusWithin, look);
                }

                if (i < 2)
                {
                    (_rows[i], _buttons[i]) = (row, remove);
                }
            }

            _frames = new WindowFrames(_tree, root, _target, _atlas, new NoScheduler(), default);
            _frames.Resize(new Size(800, Rows * 20), 1);
            _frames.RunFrame();
            _tree.MainWindow.Accessibility.Start();
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            ShowDependents = _tree.Nodes.GetRef(_rows[0]).Input!.GroupShowDependents;
            if (ShowDependents != (shows ? 1 : 0))
            {
                throw new InvalidOperationException("The row does not count its button's look that sets a visibility.");
            }
        }

        public int ShowDependents { get; }

        // One move to the other row: the microseconds of the move, of the accessibility stage, and of the frame, and the bytes the
        // three allocated.
        public (double Move, double Stage, double Frame, long Bytes) Change()
        {
            int to = _moves & 1;
            _moves++;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    195,
                    (to * 20) + 10,
                    PointerButton.None,
                    PointerButtons.None,
                    0,
                    1,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
            long t1 = Stopwatch.GetTimestamp();
            _tree.MainWindow.Accessibility.Update();
            long t2 = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long t3 = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            // The move must hover the row it goes to, and in "shown" show that row's button and hide the other's.
            bool hovered = (_tree.Nodes.GetRef(_rows[to]).Pseudo & PseudoState.Hovered) != 0;
            bool shown = !_shows || (!_tree.Nodes.GetRef(_buttons[to]).Input!.Invisible && _tree.Nodes.GetRef(_buttons[1 - to]).Input!.Invisible);
            if (!hovered || !shown || _target.DrawnAt == 0)
            {
                throw new InvalidOperationException("The move did not change the row's hover, its button, or the frame.");
            }

            _target.DrawnAt = 0;
            return (
                Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds,
                allocated
            );
        }

        public void Dispose() => _atlas.Dispose();
    }

    // Records when the frame's display lists reach it.
    private sealed class Target : IRenderTarget
    {
        public long DrawnAt { get; set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            DrawnAt = Stopwatch.GetTimestamp();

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

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
