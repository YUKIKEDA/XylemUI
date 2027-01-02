using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A virtualized list whose rows fill its viewport (VirtualOptions.FillsViewport, design §13.1, "FlipView"), and a move by index that
// ends a running fling or spring (ScrollState.IndexMoves, row B4's tenth implementation PR). The list is a horizontal box of 200 x 100
// at the window's top left, with no cache extent, that snaps to its viewport; the inputs are made as the Win32 window gives them, on
// a clock the test moves.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualFillTests(UiThreadFixture ui)
{
    /// <summary>
    /// A row's percentage margins are a share of the list's content box's width, across a horizontal list too, as padding, border,
    /// and margin take the parent's width in CSS (design §3.3, "%"; Issue #1188): not of its height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The horizontal list 200 x 100 of 10 items, each row a box 30 wide, with no row filling the viewport and no snap.
    ///
    /// Steps:
    /// - Give the row 0 a margin of 10 % on its left and its top; run a frame; read the row's box.
    ///
    /// Expected:
    /// - The row starts at (20, 20), 10 % of the width of 200 on both sides; with the height as the basis, it would be (10, 10).
    /// </remarks>
    [Fact]
    public void Rows_PercentMargins_TakeTheWidthOfAHorizontalList() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { CacheExtent = 0 }, snap: false);
            NodeHandle row = scene.RowNode(0);
            LayoutStyle style = scene.Tree.Nodes.GetRef(row).Layout.Style;
            var tenth = LengthPercentageAuto.Percent(0.1f);
            scene.Tree.SetStyle(
                row,
                style with
                {
                    Margin = new EdgeInsets<LengthPercentageAuto>(tenth, tenth, LengthPercentageAuto.Px(0), LengthPercentageAuto.Px(0)),
                }
            );
            scene.Frames(1);

            Rect rect = scene.RowRect(0);
            Assert.Equal((20f, 20f), (rect.X, rect.Y));
        });

    /// <summary>
    /// Every row takes the content box's length along the axis and is not measured: a row whose content asks for 30 is 200 wide,
    /// and the next row starts at 200. When the box gets wider, the rows follow it and the list stays on its page.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of 10 items, each row a box 30 wide; drawn once.
    ///
    /// Steps:
    /// - Read the rows 0 and 1; move to index 2; make the box 300 wide and run a frame; read the row 2 and the position.
    ///
    /// Expected:
    /// - Row 0 is at 0 and 200 wide, row 1 at 200. After the move the position is 400; after the change the row 2 is 300 wide at 0
    ///   in the window, and the position is 600.
    /// </remarks>
    [Fact]
    public void Rows_FillTheViewport_AndFollowItsChange() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();

            Rect first = scene.RowRect(0);
            Rect second = scene.RowRect(1);
            scene.List.ScrollToIndex(2, ScrollAlign.Top);
            scene.Frames(1);
            float moved = scene.Offset.X;
            scene.Width(300);

            Assert.Equal(new Rect(0, 0, 200, 100), first);
            Assert.Equal(200, second.X);
            Assert.Equal(400, moved);
            Assert.Equal(new Rect(0, 0, 300, 100), scene.RowRect(2));
            Assert.Equal(600, scene.Offset.X);
        });

    /// <summary>
    /// A move by index while a release's spring runs ends the spring: the position stays where the move put it, as Flutter's jumpTo
    /// ends the running activity, and the spring does not pull it back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of 10 items, drawn once.
    ///
    /// Steps:
    /// - A touch moves 120 to the left, slowly, and is released: the list is dragged past the touch's slop, and the spring runs
    ///   toward a border. After 2 frames, move to index 5; run frames until none is asked for.
    ///
    /// Expected:
    /// - Just before the move the position is between two borders, 0 and 200. After it, and after the frames, it is 1,000.
    /// </remarks>
    [Fact]
    public void MoveByIndex_DuringASpring_EndsTheSpring() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();

            scene.Swipe(150, 12, -10, 50);
            scene.Frames(2);
            float running = scene.Offset.X;
            scene.List.ScrollToIndex(5, ScrollAlign.Top);
            float moved = scene.Offset.X;
            scene.Settle();

            Assert.InRange(running, 1f, 199f);
            Assert.Equal(1_000, moved);
            Assert.Equal(1_000, scene.Offset.X);
        });

    /// <summary>
    /// A move by index while a fling runs, in a list that does not snap, ends the fling: the inertia does not carry the position on
    /// from where the move put it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A horizontal list of 10 rows 40 wide that does not snap, drawn once.
    ///
    /// Steps:
    /// - A touch moves 150 to the left in 10 steps of 16 ms and is released, which flings; after 2 frames, move to index 2 at the
    ///   start; run frames until none is asked for.
    ///
    /// Expected:
    /// - Just before the move the position changed since the release; after the move and the frames it is 80.
    /// </remarks>
    [Fact]
    public void MoveByIndex_DuringAFling_EndsTheFling() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { FixedExtent = 40, CacheExtent = 0 }, snap: false);

            scene.Swipe(190, 10, -15, 16);
            float released = scene.Offset.X;
            scene.Frames(2);
            float running = scene.Offset.X;
            scene.List.ScrollToIndex(2, ScrollAlign.Top);
            scene.Settle();

            Assert.NotEqual(released, running);
            Assert.Equal(80, scene.Offset.X);
        });

    /// <summary>
    /// A move by index while a fling runs ends it in a list whose rows loop too, the list a date or a time picker's columns are made
    /// of, whose arrows move by index: the fling's end centers the middle row, which the move put there already.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A horizontal list of 10 rows 40 wide that loops, drawn once.
    ///
    /// Steps:
    /// - A touch moves 150 to the left in 10 steps of 16 ms and is released, which flings; after 2 frames, move to index 25 at the
    ///   center and read the position; run frames until none is asked for.
    ///
    /// Expected:
    /// - Just before the move the position changed since the release; the position after the frames is the one the move gave.
    /// </remarks>
    [Fact]
    public void MoveByIndex_DuringAFlingOfALoop_EndsTheFling() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { FixedExtent = 40, Loop = true }, snap: false);

            scene.Swipe(190, 10, -15, 16);
            float released = scene.Offset.X;
            scene.Frames(2);
            float running = scene.Offset.X;
            scene.List.ScrollToIndex(25, ScrollAlign.Center);
            float moved = scene.Offset.X;
            scene.Settle();

            Assert.NotEqual(released, running);
            Assert.Equal(moved, scene.Offset.X);
        });

    private sealed class Scene : IDisposable
    {
        private static readonly Color Gray = Color.FromRgb(0x808080);

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly Dictionary<int, NodeHandle> _rows = [];
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private Element _box;

        public Scene(VirtualOptions? options = null, bool snap = true)
        {
            _root = Tree.CreateNode(new LayoutStyle());
            FrameRunner = new WindowFrames(Tree, _root, Target, _atlas, Scheduler, Gray, time: Time);
            Input = new WindowInput(Tree, FrameRunner, new NoPlatform());
            FrameRunner.Input = Input;
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, 10).ToArray());
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box()
                        .Overflow(Overflow.Scroll, Overflow.Visible)
                        .Width(200)
                        .Height(100)
                        .VirtualFor(
                            items,
                            static i => i,
                            item =>
                            {
                                int index = item.Get();
                                Element row = Box().Width(30);
                                _rows[index] = row.Node;
                                return row;
                            },
                            List,
                            options ?? new VirtualOptions { FillsViewport = true, CacheExtent = 0 }
                        );
                    _box = snap ? box.ScrollSnap() : box;
                    Tree.AppendChild(_root, Column(_box).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            FrameRunner.Resize(new Size(400, 300), 1);
        }

        public UiTree Tree { get; } = new();

        public VirtualListState List { get; } = new();

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public TestTime Time { get; } = new();

        public WindowFrames FrameRunner { get; }

        public WindowInput Input { get; }

        public Vector2 Offset => List.Scroll.OffsetValue;

        public Rect RowRect(int index) => FrameRunner.WindowBox(_rows[index]);

        public NodeHandle RowNode(int index) => _rows[index];

        // Makes the box that wide and runs a frame.
        public void Width(float width)
        {
            _ = _box.Width(width);
            Frames(1);
        }

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Time.Advance(TimeSpan.FromMilliseconds(16));
                Scheduler.Run();
            }
        }

        // Runs frames while one is asked for, at most 200.
        public void Settle()
        {
            for (int i = 0; i < 200 && Scheduler.Pending; i++)
            {
                Frames(1);
            }
        }

        // A touch of number 1 down at (fromX, 50), moved `step` logical pixels on x `steps` times, one every `milliseconds`, and
        // released with the last move.
        public void Swipe(int fromX, int steps, int step, double milliseconds)
        {
            double now = Time.Elapsed.TotalMilliseconds;
            int x = fromX;
            Touch(PointerInputKind.Down, x, now);
            for (int i = 0; i < steps; i++)
            {
                now += milliseconds;
                x += step;
                Touch(PointerInputKind.Move, x, now);
            }

            Time.Advance(TimeSpan.FromMilliseconds(now) - Time.Elapsed);
            Touch(PointerInputKind.Up, x, now);
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private void Touch(PointerInputKind kind, int x, double milliseconds)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    50,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    down ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: down ? 0.5f : 0
                )
            );
        }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
