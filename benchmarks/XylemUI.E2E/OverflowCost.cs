using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a toolbar that hides the commands that do not fit (row B5, design §13.1, "Measures" 4, carried over from row B8's
// round 11): a row the window's width stretches, of 20 commands, each an 16 x 16 icon and a label ("Command 1" to "Command 20")
// with padding, and a "More" button of 32 x 32 after them, in a window 600 high with text and no GPU. Two forms are measured:
// - a, the mechanism of Core: the row is an OverflowItems box, whose layout decides which commands to hide in the same pass.
// - b, the trial: a plain row; after the layout pass, the first command that does not fit is found from the row's width and the
//   commands' widths (taken from a layout with every command shown), written to a signal, and an effect hides the commands from
//   it with their style and shows the button; a second layout pass then lays the row out again.
// Two kinds of resize are timed for each, alternating between two widths: one that hides and shows commands each frame (900 and
// 1,200), and one that keeps them (900 and 910). A frame is timed in stages: the input (the new size marked on the root), the
// layout pass, the step after it (a: the count written; b: the signal, the effect, and the second layout pass), and the rest of the
// frame (the draw stage); with the median and the largest of each. Over 1,000 such frames it counts the bytes and the layouts the algorithm
// runs. Each frame checks that the number of hidden commands is the one its width gives.
internal static class OverflowCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Commands = 20;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("overflow");
        foreach (bool trial in (bool[])[false, true])
        {
            using var scene = new OverflowScene(trial);
            scene.Write(report, "change", 900, 1_200);
            scene.Write(report, "keep", 900, 910);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class OverflowScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly bool _trial;
        private readonly string _name;
        private readonly OverflowState _state = new();
        private readonly Signal<int> _fit = Signal.Create(Commands);
        private readonly Element[] _commands = new Element[Commands];
        private readonly float[] _widths = new float[Commands];
        private Element _row;
        private Element _button;
        private int _layouts;

        public OverflowScene(bool trial)
        {
            _trial = trial;
            _name = trial ? "b" : "a";
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < Commands; i++)
                    {
                        _commands[i] = Row(Box().Width(16).Height(16).Background(Color.FromRgb(0x0078D4)), Elements.Text($"Command {i + 1}"))
                            .Gap(8)
                            .Padding(8, 8, 8, 8)
                            .Focusable();
                    }

                    _button = Box().Width(32).Height(32).Focusable();
                    _row = Row([.. _commands, _button]);
                    if (trial)
                    {
                        // b: the effect hides the commands from the first that does not fit, and shows the button only then.
                        _ = Effect.Create(() =>
                        {
                            int fit = _fit.Get();
                            for (int i = 0; i < Commands; i++)
                            {
                                SetHidden(_commands[i].Node, i >= fit);
                            }

                            SetHidden(_button.Node, fit >= Commands);
                        });
                    }
                    else
                    {
                        _ = _row.OverflowItems(_state);
                        _ = _button.OverflowButton();
                    }

                    _tree.AppendChild(root, _row.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            // The commands' widths, from a window wide enough for all of them.
            _frames.Resize(new Size(4_000, 600), 1);
            _frames.RunFrame();
            for (int i = 0; i < Commands; i++)
            {
                _widths[i] = _tree.GetRect(_commands[i].Node).Width;
            }

            _tree.LayoutRunHook = _ => _layouts++;
        }

        // Times the stages over the samples; then the bytes and the layouts of 1,000 frames.
        public void Write(Report report, string kind, float first, float second)
        {
            string prefix = $"{_name}_{kind}_";
            int expectedFirst = Hidden(first);
            int expectedSecond = Hidden(second);
            report.Number(prefix + "hidden_first", expectedFirst);
            report.Number(prefix + "hidden_second", expectedSecond);
            if ((kind == "change") == (expectedFirst == expectedSecond))
            {
                throw new InvalidOperationException($"The widths {first} and {second} do not give the kind {kind}.");
            }

            int step = 0;
            for (int i = 0; i < 200; i++)
            {
                Frame(step++ % 2 == 0 ? first : second);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var trial = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float width = step++ % 2 == 0 ? first : second;
                long start = Stopwatch.GetTimestamp();
                Resize(width);
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                if (_trial)
                {
                    LayOutAgain();
                }
                else
                {
                    // What the frame writes after its own layout pass, which this sample ran apart.
                    _tree.PublishOverflow();
                }

                long marked = Stopwatch.GetTimestamp();

                // The frame's draw stage runs after a layout pass of its own; with the passes run apart, a paint mark on the root, made
                // untimed, has it build the whole list as that frame does.
                Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
                long again = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                Check(width);
                input[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                trial[i] = Stopwatch.GetElapsedTime(laidOut, marked).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(again, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(input));
            report.Number(prefix + "input_us_max", input.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "after_us_p50", Median(trial));
            report.Number(prefix + "after_us_max", trial.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int layouts = _layouts;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame(step++ % 2 == 0 ? first : second);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts_per_frame", (double)(_layouts - layouts) / Frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The number of commands a row of the width hides: none when all fit; else the ones after those that fit beside the button.
        private int Hidden(float width)
        {
            float all = _widths.Sum();
            if (all <= width)
            {
                return 0;
            }

            float used = 32;
            for (int i = 0; i < Commands; i++)
            {
                used += _widths[i];
                if (used > width)
                {
                    return Commands - i;
                }
            }

            return 0;
        }

        // The frame hid the number of commands its width gives, in both forms.
        private void Check(float width)
        {
            int hidden = 0;
            for (int i = 0; i < Commands; i++)
            {
                hidden += _tree.Nodes.GetRef(_commands[i].Node).HidesSubtree ? 1 : 0;
            }

            int expected = Hidden(width);
            if (hidden != expected || (!_trial && _state.HiddenCountValue != expected))
            {
                throw new InvalidOperationException($"{_name}: at {width} the row hid {hidden} commands, not {expected}.");
            }
        }

        // b's step after the layout pass: the first command that does not fit, written to the signal, whose effect hides the commands
        // from it; then the second layout pass, when the effect changed a style.
        private void LayOutAgain()
        {
            _fit.Set(Commands - Hidden(_tree.GetRect(_row.Node).Width));
            LayoutEngine.RunLayoutPass(_tree);
        }

        private void SetHidden(NodeHandle node, bool hidden)
        {
            LayoutStyle style = _tree.Nodes.GetRef(node).Layout.Style;
            if (style.Hidden != hidden)
            {
                _tree.SetStyle(node, style with { Hidden = hidden });
            }
        }

        // A new width of the window's root, which asks for a layout.
        private void Resize(float width) => Invalidation.NotifyWindowResized(_tree, _root, new Size(width, 600));

        private void Frame(float width)
        {
            Resize(width);
            if (_trial)
            {
                // The draw stage after the passes run apart, as in the timed samples.
                LayoutEngine.RunLayoutPass(_tree);
                LayOutAgain();
                Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            }

            _frames.RunFrame();
            Check(width);
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
