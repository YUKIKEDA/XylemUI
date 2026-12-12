using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The pinned child of a scroll container and the notice of a scroll (row B10, design §13.1, "The scroll group"): a pinned child
// is placed against the container's inner border edge, adds nothing to the range, and is drawn and hit over the content with no
// scroll translation; Scrolled tells once what moved the position.
[Collection(UiThreadGroup.Name)]
public sealed class PinnedScrollTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);
    private static readonly Color Red = Color.FromRgb(0xCC3333);

    /// <summary>
    /// A pinned child is placed against the inner border edge, in the scrollbar's room; it adds nothing to the range; and after a
    /// scroll it is drawn where it was, over the content, which moved, and the window places it there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 x 100 whose height scrolls, with a scrollbar's room 10 wide, holding a column of four boxes 50 high
    ///   (content 200 high) and a pinned child 10 x 400 at the top right, red; the boxes are gray.
    ///
    /// Steps:
    /// - Mount; read the pinned child's rectangle and the range. Scroll to (0, 100); run the frame; read the fills.
    ///
    /// Expected:
    /// - The pinned child is at x = 190, y = 0. The largest position is (0, 100): the content's, not the 400 of the pinned child.
    /// - The first gray fill is at y = −100; the last fill is the red one, at (190, 0); its window box is (190, 0, 10, 400).
    /// </remarks>
    [Fact]
    public void Pinned_StaysInPlace_AddsNoRange_AndIsDrawnLast()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element pinned = default;
            scene.Mount(() =>
            {
                (Element view, pinned) = View(state, background: true);
                return view;
            });

            Rect at = scene.Tree.Nodes.GetRef(pinned.Node).Layout.Rect;
            Vector2 max = state.MaxOffset.Get();
            state.ScrollTo(new Vector2(0, 100));
            scene.Scheduler.Run();

            Assert.Equal(new Rect(190, 0, 10, 400), at);
            Assert.Equal(new Vector2(0, 100), max);
            List<FillRectCommand> fills = Fills(scene.Frames.List);
            Assert.Equal(-100, fills[0].Y);
            Assert.Equal(Gray, fills[0].Color);
            Assert.Equal(Red, fills[^1].Color);
            Assert.Equal((190f, 0f), (fills[^1].X, fills[^1].Y));
            Assert.Equal(new Rect(190, 0, 10, 400), scene.Frames.WindowBox(pinned.Node));
            scene.Dispose();
        });
    }

    /// <summary>
    /// A pinned child is hit over the content where it is drawn, and a wheel over it scrolls its container.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the first test, whose boxes and pinned child count their clicks.
    ///
    /// Steps:
    /// - Scroll to (0, 50); run the frame. Click at (195, 50), over the pinned child and a box's right end. Click at (10, 50). Send a
    ///   wheel of (0, 30) at (195, 50).
    ///
    /// Expected:
    /// - The first click reaches the pinned child alone; the second the box at index 2; the position is then (0, 80).
    /// </remarks>
    [Fact]
    public void Pinned_IsHitOverTheContent_AndTheWheelOverItScrolls()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            var clicked = new List<int>();
            scene.Mount(() =>
            {
                (Element view, Element pinned) = View(state, clicked: clicked);
                _ = pinned.OnClick(() => clicked.Add(-1));
                return view;
            });
            state.ScrollTo(new Vector2(0, 50));
            scene.Scheduler.Run();

            scene.Click(195, 50);
            int[] afterPinned = [.. clicked];
            scene.Click(10, 50);
            scene.Wheel(195, 50, new Vector2(0, 30));

            Assert.Equal([-1], afterPinned);
            Assert.Equal([-1, 2], clicked);
            Assert.Equal(new Vector2(0, 80), state.Offset.Get());
            scene.Dispose();
        });
    }

    /// <summary>
    /// Bringing a focused pinned child into view does not scroll its container: the child does not move with the content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the first test, whose pinned child is 10 x 400, reaching below the viewport.
    ///
    /// Steps:
    /// - Bring the pinned child into view; run the reveal.
    ///
    /// Expected:
    /// - The position stays (0, 0), and no notice is told.
    /// </remarks>
    [Fact]
    public void BringIntoView_APinnedChild_DoesNotScroll()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element pinned = default;
            scene.Mount(() =>
            {
                (Element view, pinned) = View(state);
                return view;
            });
            var told = new List<ScrollSource>();
            state.Scrolled += told.Add;

            scene.Tree.Focus.BringIntoView(pinned.Node);
            scene.Tree.Focus.RevealPending(scene.Input);

            Assert.Equal(Vector2.Zero, state.Offset.Get());
            Assert.Empty(told);
            scene.Dispose();
        });
    }

    /// <summary>
    /// Scrolled tells once what moved the position, for each source a window handles here: the wheel, a key's scroll, the app's
    /// ScrollTo, a scroll bar's write, and bringing a node into view. A move that changes nothing, and a layout that keeps the
    /// position in a range that shrank, tell nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 x 100 holding a column of ten boxes 50 high (largest position 400), with a handler that records the
    ///   notices.
    ///
    /// Steps:
    /// - A wheel of (0, 10) at (10, 10). A line down from the column (the key's scroll). ScrollTo (0, 200). A scroll bar's write of
    ///   (0, 220). Bring the eighth box into view after ScrollTo (0, 0) and run the reveal. ScrollTo the same position again. Scroll
    ///   to the end and make the last box 0 high; run the frame.
    ///
    /// Expected:
    /// - The notices are Wheel, Key, App, ScrollBar, App, BringIntoView, App, in that order: none for the repeated position or the
    ///   layout's correction, which still moved the position to (0, 350).
    /// </remarks>
    [Fact]
    public void Scrolled_TellsEachSourceOnce_AndNothingWithoutAnInput()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element column = default;
            Element[] boxes = new Element[10];
            scene.Mount(() =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Box().Height(50);
                }

                column = Column(boxes);
                return ScrollView(column, state).Width(200).Height(100);
            });
            var told = new List<ScrollSource>();
            state.Scrolled += told.Add;

            scene.Wheel(10, 10, new Vector2(0, 10));
            _ = scene.Input.ScrollFrom(column.Node, ScrollStep.LineDown);
            state.ScrollTo(new Vector2(0, 200));
            state.MoveTo(new Vector2(0, 220), ScrollSource.ScrollBar);
            state.ScrollTo(Vector2.Zero);
            scene.Tree.Focus.BringIntoView(boxes[7].Node);
            scene.Tree.Focus.RevealPending(scene.Input);
            Vector2 revealed = state.Offset.Get();
            state.ScrollTo(revealed);
            state.ScrollTo(new Vector2(0, 400));
            _ = boxes[9].Height(0);
            scene.Scheduler.Run();

            Assert.Equal(new Vector2(0, 300), revealed);
            Assert.Equal(new Vector2(0, 350), state.Offset.Get());
            Assert.Equal(
                [
                    ScrollSource.Wheel,
                    ScrollSource.Key,
                    ScrollSource.App,
                    ScrollSource.ScrollBar,
                    ScrollSource.App,
                    ScrollSource.BringIntoView,
                    ScrollSource.App,
                ],
                told
            );
            scene.Dispose();
        });
    }

    // A scroll view of 200 x 100 whose height scrolls, with a scrollbar's room 10 wide, holding a column of four boxes 50 high and a
    // child 10 x 400 pinned at the top right.
    private static (Element View, Element Pinned) View(ScrollState state, bool background = false, List<int>? clicked = null)
    {
        Element[] boxes = new Element[4];
        for (int i = 0; i < boxes.Length; i++)
        {
            int index = i;
            boxes[i] = Box().Height(50);
            if (background)
            {
                _ = boxes[i].Background(new Paint(Gray));
            }

            if (clicked is not null)
            {
                _ = boxes[i].OnClick(() => clicked.Add(index));
            }
        }

        Element view = ScrollView(Column(boxes), state).Width(200).Height(100);
        UiTree tree = UiTree.Current!;
        tree.SetStyle(view.Node, tree.Nodes.GetRef(view.Node).Layout.Style with { ScrollbarWidth = 10 });
        Element pinned = Box()
            .Width(10)
            .Height(400)
            .Pinned(
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Auto
                )
            );
        if (background)
        {
            _ = pinned.Background(new Paint(Red));
        }

        tree.AppendChild(view.Node, pinned.Node);
        return (view, pinned);
    }

    private static List<FillRectCommand> Fills(DisplayList list)
    {
        var fills = new List<FillRectCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    fills.Add(reader.ReadFillRect());
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                case CommandTag.Shape:
                    _ = reader.ReadShape();
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return fills;
    }

    // A window of 200 x 100, in logical pixels at scale 1, with no text: its tree, frames, and input.
    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private ScopeHandle _scope;

        public UiTree Tree { get; } = new();

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; private set; } = null!;

        public WindowInput Input { get; private set; } = null!;

        public void Mount(Func<Element> root)
        {
            NodeHandle rootNode = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, rootNode, Target, _atlas, Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(rootNode, root().Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            Frames.Resize(new Size(200, 100), 1);
        }

        public void Click(int x, int y)
        {
            Send(PointerInputKind.Down, x, y, PointerButton.Left, PointerButtons.Left, default);
            Send(PointerInputKind.Up, x, y, PointerButton.Left, PointerButtons.None, default);
        }

        public void Wheel(int x, int y, Vector2 delta) => Send(PointerInputKind.Wheel, x, y, PointerButton.None, PointerButtons.None, delta);

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private void Send(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons, Vector2 delta) =>
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Wheel ? 0 : 1,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    delta
                )
            );
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
