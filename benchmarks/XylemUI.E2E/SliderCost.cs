using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a slider's drag and keys (row B2a, design §13.1, "The selection group", "Measures" 1, 2, and 5): a slider of 0 to 100
// with the step 1, a 300 × 20 track and a 20 × 20 thumb, and a range slider below it, over the todo sample with 200 items, in a
// window of 420 x 360 with text and no GPU. A drag presses every 50 moves and moves 3 px a time, more than the 2.8 px of one step,
// over a sawtooth: from the start of its span to its end, then back at the start (DragAt). It is timed in three stages: the input
// (the move, the effect that writes the thumb's transform), the layout pass (which the frame runs only when something asks for one:
// none does, so it shows the cost of the check), and the rest of the frame (the draw
// stage); with the median and the largest of each, the layouts that run, the moves that changed the value, and the bytes 1,000 such
// frames allocate. The same for a key (Right, Left at the end) on the focused thumb, and for a drag of the range slider's end thumb.
// Last, frames that the window's resize lays out (420 and 440 wide in turn): the frame runs the layout itself and tells the two
// sliders' watchers after it (UiTree.TellWatchersAfterLayout), which the stages time apart, between the layout and the draw stage.
internal static class SliderCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("slider");
        using var scene = new SliderScene();
        scene.Write(report, "drag_", scene.Drag);
        scene.Write(report, "key_", scene.Key);
        scene.Write(report, "range_drag_", scene.RangeDrag);
        scene.Write(report, "resize_", scene.Resize, watchers: true);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class SliderScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly Signal<double> _value = Signal.Create(0.0);
        private readonly Signal<SliderRange> _range = Signal.Create(new SliderRange(20, 80));
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private NodeHandle _thumb;
        private int _step;
        private int _layouts;
        private int _changes;

        public SliderScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var model = new TodoModel();
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < 200; i++)
                    {
                        _ = model.Add($"Item {i + 1}");
                    }

                    // The sliders write their values in the locale's numbers, and the Todo sample has a dialog, which reads the
                    // primitives' strings of the locale: all are made under it.
                    Func<Element> window = () =>
                    {
                        Element slider = Slider(
                            _value,
                            new SliderOptions
                            {
                                Step = 1,
                                Track = () => Box().Width(300).Height(20).Background(Color.FromRgb(0x3F4A66)),
                                Thumb = _ => Box().Width(20).Height(20).Background(Color.FromRgb(0x0078D4)),
                            }
                        );
                        _thumb = _tree.Nodes.GetRef(slider.Node).LastChild;
                        Element range = Slider(
                            _range,
                            new SliderOptions
                            {
                                Step = 1,
                                Track = () => Box().Width(300).Height(20).Background(Color.FromRgb(0x3F4A66)),
                                Thumb = _ => Box().Width(20).Height(20).Background(Color.FromRgb(0x0078D4)),
                            }
                        );
                        return Column(Row(slider), Row(range), TodoApp.Todo(model));
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);

                    // Counts the changes of the values, so that the report says how many moves changed one.
                    _ = Effect.Create(() =>
                    {
                        _ = _value.Get();
                        _ = _range.Get();
                        _changes++;
                    });
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 360), 1);
            _frames.RunFrame();
            _ = _tree.MainWindow.Focus.Focus(_thumb);
            _frames.RunFrame();
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // One move of a drag on the slider: a press every 50 moves, then moves of 3 px over x 20 to 278, back to 20 at the end.
        public void Drag() => DragAt(10, 258);

        // One move of a drag of the range slider's end thumb, over x 190 to 283: the values 61 to 98 (the report's
        // range_drag_range_end_min and range_drag_range_end_max), as the thumb moves by the pointer's offset from where it was grabbed
        // (Slider's _grab).
        public void RangeDrag() => DragAt(30, 96, from: 190);

        // A new size of the window's root, 420 or 440 wide in turn, which asks for a layout: the next frame lays the tree out (the
        // window's Resize would run that frame itself).
        public void Resize()
        {
            _step++;
            Invalidation.NotifyWindowResized(_tree, _root, new Size(420 + ((_step & 1) * 20), 360));
        }

        // Right on the focused thumb, Left at the end of 100 steps.
        public void Key()
        {
            _step++;
            XylemUI.Key key = (_step / 100) % 2 == 0 ? XylemUI.Key.Right : XylemUI.Key.Left;
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
        }

        // Times the input, the layout pass, the watchers when asked (as the frame tells them after its own pass), and the frame after
        // it over the samples; then the bytes and the layouts of 1,000 frames, which run their own passes and tell the watchers.
        public void Write(Report report, string prefix, Action input, bool watchers = false)
        {
            _step = 0;
            for (int i = 0; i < 200; i++)
            {
                Frame(input);
            }

            var change = new double[Samples];
            var layout = new double[Samples];
            var told = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                if (watchers)
                {
                    _tree.TellWatchersAfterLayout();
                }

                long watched = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                change[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                told[i] = Stopwatch.GetElapsedTime(laidOut, watched).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(watched, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(change));
            report.Number(prefix + "input_us_max", change.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            if (watchers)
            {
                report.Number(prefix + "watchers_us_p50", Median(told));
                report.Number(prefix + "watchers_us_max", told.Max());
            }

            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int layouts = _layouts;
            int changes = _changes;
            int builds = _frames.MainBuilds;
            double low = double.MaxValue;
            double high = double.MinValue;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame(input);

                // The range slider's end value the frame shows, which the record gives for its drag (no allocation, a struct read).
                double end = _range.Peek().End;
                (low, high) = (Math.Min(low, end), Math.Max(high, end));
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number(prefix + "range_end_min", low);
            report.Number(prefix + "range_end_max", high);
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts", _layouts - layouts);
            report.Number(prefix + "value_changes", _changes - changes);
            report.Number(prefix + "window_builds", _frames.MainBuilds - builds);
            Release();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A press at the first step and every 50th, then moves that sweep the span from the start.
        private void DragAt(int y, int span, int from = 20)
        {
            int x = from + ((_step * 3) % span);
            if (_step % 50 == 0)
            {
                Release();
                Pointer(PointerInputKind.Down, x, y, PointerButton.Left, PointerButtons.Left);
            }
            else
            {
                Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.Left);
            }

            _step++;
        }

        private void Release() => Pointer(PointerInputKind.Up, 0, 0, PointerButton.Left, PointerButtons.None);

        private void Pointer(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Down ? 1 : 0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );

        private void Frame(Action input)
        {
            input();
            _frames.RunFrame();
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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
