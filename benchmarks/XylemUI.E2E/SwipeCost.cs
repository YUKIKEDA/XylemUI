using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a stack's touch swipe (row B5's tenth implementation PR, design §13.1, "The navigation group", "The content's touch
// swipe"), the scene of docs/benchmarks/b5-swipe.md measured again on the real code: a set of tabs of twenty pages whose stack
// swipes (StackOptions.Swipe), in a window of 800 x 600 with text and no GPU. Each page is a column of 200 rows, each a text that
// reads the page's count and eight boxes of 8 x 8: with its panel, 2,002 nodes. The clock is the scene's own and moves 16 ms a
// frame; a touch's moves come one a frame.
//
// One round swipes from page 0 to 19 (19 commits), then, on each page from 18 down to 0 that the app selects, swipes to the left and
// releases before half (19 cancels), then selects each page from 1 to 19 by the app (19 switches). The stages, each timed as input, layout pass, and the rest of the frame, with its bytes:
//
//   switch: the app's write of the next key (the stack of row B3, the base to compare with).
//   start:  the move past the slop that takes the drag: the page beside shows and its scope resumes.
//   move:   each later move of 20 to the left, which moves both pages by a transform (37 a commit, to 760 in).
//   release, spring, commit: the release (a fling); each frame of the spring after it; the frame the pages rest in, which hides and
//           pauses the page that left and writes the key.
//   cancel: the frame the pages rest in after a slow release before half (380 in), which hides and pauses the page beside.
//   commit_after, cancel_after: the frames after the rest until none is asked for: the layout pass of the page hidden, which the
//           rest frame asks for after its own layout pass (the window's input moves the spring after the layout).
//
// The `_pending` scene changes the count of every page between two swipes, so that the scope of the page beside runs its 200 text
// effects when it resumes at the start (the prototype's `resume_pending`). One warm round, then five measured.
internal static class SwipeCost
{
    private const int Pages = 20;
    private const int Rows = 200;
    private const int Rounds = 5;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("swipe");
        foreach (bool pending in (bool[])[false, true])
        {
            using var scene = new SwipeScene(pending);
            scene.MakeAll();
            report.Number("page_nodes", SwipeScene.PageNodes);
            var stages = new Stages();
            for (int round = 0; round <= Rounds; round++)
            {
                scene.Round(round == 0 ? null : stages);
            }

            stages.Write(report, pending ? "_pending" : string.Empty);
        }

        return 0;
    }

    // The figures of the stages over the rounds.
    private sealed class Stages
    {
        public Stage Switch { get; } = new();

        public Stage Start { get; } = new();

        public Stage Move { get; } = new();

        public Stage Release { get; } = new();

        public Stage Spring { get; } = new();

        public Stage Commit { get; } = new();

        public Stage Cancel { get; } = new();

        public Stage CommitAfter { get; } = new();

        public Stage CancelAfter { get; } = new();

        public void Write(Report report, string suffix)
        {
            Switch.Write(report, "switch" + suffix);
            Start.Write(report, "start" + suffix);
            Move.Write(report, "move" + suffix);
            Release.Write(report, "release" + suffix);
            Spring.Write(report, "spring" + suffix);
            Commit.Write(report, "commit" + suffix);
            Cancel.Write(report, "cancel" + suffix);
            CommitAfter.Write(report, "commit_after" + suffix);
            CancelAfter.Write(report, "cancel_after" + suffix);
        }
    }

    // One stage's frames: the input, the layout pass, the rest, the whole, and the bytes.
    private sealed class Stage
    {
        private readonly List<double> _inputs = [];
        private readonly List<double> _layouts = [];
        private readonly List<double> _rests = [];
        private readonly List<double> _frames = [];
        private readonly List<double> _bytes = [];

        public void Add(double input, double layout, double rest, long bytes)
        {
            _inputs.Add(input);
            _layouts.Add(layout);
            _rests.Add(rest);
            _frames.Add(input + layout + rest);
            _bytes.Add(bytes);
        }

        public void Write(Report report, string name)
        {
            report.Number(name + "_frames", _frames.Count);
            report.Number(name + "_input_us_p50", Median(_inputs));
            report.Number(name + "_layout_us_p50", Median(_layouts));
            report.Number(name + "_rest_us_p50", Median(_rests));
            report.Number(name + "_frame_us_p50", Median(_frames));
            report.Number(name + "_frame_us_max", _frames.Count == 0 ? 0 : _frames.Max());
            report.Number(name + "_bytes_p50", Median(_bytes));
            report.Number(name + "_bytes_max", _bytes.Count == 0 ? 0 : _bytes.Max());
        }

        private static double Median(List<double> values)
        {
            if (values.Count == 0)
            {
                return 0;
            }

            values.Sort();
            return values[values.Count / 2];
        }
    }

    // The window with the tabs, its input, and its clock.
    private sealed class SwipeScene : IDisposable
    {
        private const int Y = 300;

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<int> _selected = Signal.Create(0);
        private readonly Signal<int> _count = Signal.Create(0);
        private readonly Dictionary<int, NodeHandle> _pages = [];
        private readonly bool _pending;
        private int _x;

        public SwipeScene(bool pending)
        {
            _pending = pending;
            int[] keys = [.. Enumerable.Range(0, Pages)];
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _frames.Input = _input;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element tabs = Tabs(
                        Signal.Create<IReadOnlyList<int>>(keys),
                        static k => k,
                        _selected,
                        static look => Elements.Text(() => $"Tab {look.Item.Get()}").Padding(8, 4),
                        Page,
                        null,
                        new StackOptions { Swipe = true }
                    );
                    _tree.AppendChild(root, tabs.Width(800).Height(600).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            Settle();
        }

        // The nodes of one page with its panel.
        public static int PageNodes => 2 + (Rows * 10);

        // Shows every page once, so that each is made, and the first again.
        public void MakeAll()
        {
            for (int k = 1; k <= Pages; k++)
            {
                _selected.Set(k % Pages);
                Settle();
            }

            if (_pages.Count != Pages)
            {
                throw new InvalidOperationException($"{_pages.Count} pages are made, not {Pages}.");
            }
        }

        // One round: 19 swipes on, 19 swipes back that go back, and 19 switches by the app.
        public void Round(Stages? stages)
        {
            _selected.Set(0);
            Settle();
            for (int page = 0; page < Pages - 1; page++)
            {
                Swipe(stages, commit: true);
                Check(page + 1);
            }

            for (int page = Pages - 1; page > 0; page--)
            {
                _selected.Set(page - 1);
                Settle();
                Swipe(stages, commit: false);
                Check(page - 1);
            }

            _selected.Set(0);
            Settle();
            for (int page = 1; page < Pages; page++)
            {
                Change();
                Timed(stages?.Switch, () => _selected.Set(page));
                Settle();
                Check(page);
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A swipe to the left from x 780: the move that takes the drag, then moves of 20 a frame to 760 in and a fast release, or
        // moves to 380 in, a pause, and a slow release; then the frames until the pages rest.
        private void Swipe(Stages? stages, bool commit)
        {
            Change();
            _x = 780;
            _time.Advance(TimeSpan.FromSeconds(1));
            Touch(PointerInputKind.Down);
            Settle();
            Timed(stages?.Start, () => Step(-20));
            int moves = commit ? 37 : 18;
            for (int i = 0; i < moves; i++)
            {
                Timed(commit ? stages?.Move : null, () => Step(-20));
            }

            if (!commit)
            {
                _time.Advance(TimeSpan.FromMilliseconds(100));
            }

            Timed(commit ? stages?.Release : null, () => Touch(PointerInputKind.Up));
            int target = commit ? _selected.Peek() + 1 : _selected.Peek();
            bool rested = false;
            for (int frames = 0; _scheduler.Pending; frames++)
            {
                if (frames == 200)
                {
                    throw new InvalidOperationException("The pages did not rest in 200 frames.");
                }

                // A frame that ran while the pages were moved: a frame of the spring, or the frame they rest in. A frame after the rest:
                // the layout of the page hidden, which the rest frame asked for after its own layout pass.
                int before = _selected.Peek();
                bool moved = Shifted();
                (double input, double layout, double rest, long bytes) = Frame(null);
                Stage? stage =
                    rested ? (commit ? stages?.CommitAfter : stages?.CancelAfter)
                    : !moved ? null
                    : Shifted() ? (commit ? stages?.Spring : null)
                    : commit ? (_selected.Peek() != before ? stages?.Commit : null)
                    : stages?.Cancel;
                stage?.Add(input, layout, rest, bytes);
                rested |= moved && !Shifted();
            }

            Settle();
            Check(target);
        }

        // Whether a panel has a transform: the swipe has not come to rest.
        private bool Shifted()
        {
            foreach (NodeHandle page in _pages.Values)
            {
                if (_tree.Nodes.GetRef(_tree.Nodes.GetRef(page).Parent).Visual?.Transform is not null)
                {
                    return true;
                }
            }

            return false;
        }

        // A move of the touch by dx, one frame after the last.
        private void Step(int dx)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _x += dx;
            Touch(PointerInputKind.Move);
        }

        // In the pending scene, a change of every page's count, which the paused pages run when they resume.
        private void Change()
        {
            if (_pending)
            {
                _count.Set(_count.Peek() + 1);
                Settle();
            }
        }

        private void Timed(Stage? stage, Action input)
        {
            (double i, double layout, double rest, long bytes) = Frame(input);
            stage?.Add(i, layout, rest, bytes);
        }

        // One frame: the input, the layout pass apart, and the rest of the frame; its bytes.
        private (double Input, double Layout, double Others, long Bytes) Frame(Action? input)
        {
            if (input is null)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            input?.Invoke();
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _scheduler.Drop();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                bytes
            );
        }

        private void Check(int page)
        {
            if (_selected.Peek() != page || Shifted())
            {
                throw new InvalidOperationException($"The key is {_selected.Peek()}, not {page}, or a page is still moved.");
            }

            foreach ((int k, NodeHandle node) in _pages)
            {
                bool hidden = _tree.Nodes.GetRef(_tree.Nodes.GetRef(node).Parent).Layout.Style.Hidden;
                if (hidden == (k == page))
                {
                    throw new InvalidOperationException($"The page {k} is {(hidden ? "hidden" : "shown")} with the key {page}.");
                }
            }
        }

        private void Settle()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
            for (int i = 0; i < 200 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        private void Touch(PointerInputKind kind)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            _input.Handle(
                new PointerInput(
                    kind,
                    _x,
                    Y,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    down ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.FromTicks(_time.GetTimestamp()),
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: down ? 0.5f : 0
                )
            );
        }

        private Element Page(IReadOnlySignal<int> item)
        {
            int page = item.Get();
            var rows = new Element[Rows];
            for (int index = 0; index < Rows; index++)
            {
                int row = index;
                rows[index] = Row(
                    Elements.Text(() => $"Page {page} row {row}: {_count.Get()}"),
                    Dot(),
                    Dot(),
                    Dot(),
                    Dot(),
                    Dot(),
                    Dot(),
                    Dot(),
                    Dot()
                );
            }

            Element made = Column(rows).Width(800).Background(new Paint(Color.FromRgb(0x2B3245)));
            _pages[page] = made.Node;
            return made;
        }

        private static Element Dot() => Box().Width(8).Height(8).Background(new Paint(Color.FromRgb(0x8090B0)));
    }

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public bool Pending => _callback is not null;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Drop() => _callback = null;

        // Runs the frame asked for, if any; whether there was one.
        public bool Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
            return callback is not null;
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

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
