using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The drawn size (row R14, design §5.0, "The drawn size"): every place that reads a node's own box reads the box at its drawn size
// (its look, its draw function's box, its transform's center, its content clip, its cut-out, its hit region, its box for assistive
// technology and in the window), the layout and the children's places stay, NaN on an axis keeps the layout's, NaN on both removes
// it, and a change marks the paint and the hit test with no layout and allocates nothing.
[Collection(UiThreadGroup.Name)]
public sealed class DrawnSizeTests(UiThreadFixture ui)
{
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Blue = Color.FromRgb(0x3366CC);

    /// <summary>
    /// A node's shadow, background, draw function, and hit region take its drawn size from its layout's top left; its layout and its
    /// child's place do not change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 whose root holds a row of a box of 20 x 40 and a box of 60 x 40 at (20, 0) with a shadow, a red
    ///   background, a draw function that keeps its box, and a block of the pointer; its child is a box of 10 x 10 at (5, 5) with a
    ///   blue background and a block.
    ///
    /// Steps:
    /// - Give the box the drawn size 100 x 30 and run the frame; read the shadow's and the backgrounds' rectangles, the box the draw
    ///   function took, the box's layout, and the hits at (110, 20), (110, 35), and (27, 7).
    ///
    /// Expected:
    /// - The shadow and the red background are at (20, 0, 100, 30), and the draw function took that box. The blue background is at
    ///   (25, 5, 10, 10). The layout is still (20, 0, 60, 40). (110, 20) hits the box, (110, 35), below the drawn box, hits nothing,
    ///   and (27, 7) hits the child.
    /// </remarks>
    [Fact]
    public void DrawnSize_DrawsAndHitsTheBoxAtIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element child = default;
            Rect drawn = default;
            scene.Mount(() =>
            {
                child = Box().Width(10).Height(10).Margin(5).Background(new Paint(Blue)).BlocksPointer();
                box = Box(child)
                    .Width(60)
                    .Height(40)
                    .Shadow(new BoxShadow(Red, Vector2.Zero, 2))
                    .Background(new Paint(Red))
                    .Draw((context, bounds) => drawn = bounds)
                    .BlocksPointer();
                return Row(Box().Width(20).Height(40), box);
            });

            scene.Tree.SetDrawnSize(box.Node, 100, 30);
            scene.Scheduler.Run();
            DisplayList list = scene.Frames.List;
            List<FillRectCommand> fills = Fills(list);
            ShadowCommand shadow = Shadows(list)[0];

            Assert.Equal((20f, 0f, 100f, 30f), (shadow.X, shadow.Y, shadow.Width, shadow.Height));
            Assert.Equal([new Rect(20, 0, 100, 30), new Rect(25, 5, 10, 10)], fills.Select(f => new Rect(f.X, f.Y, f.Width, f.Height)));
            Assert.Equal(new Rect(20, 0, 100, 30), drawn);
            Assert.Equal(new Rect(20, 0, 60, 40), scene.Tree.GetRect(box.Node));
            Assert.Equal((box.Node, default, child.Node), (list.HitTest(110, 20), list.HitTest(110, 35), list.HitTest(27, 7)));
            scene.Dispose();
        });

    /// <summary>
    /// A transform turns and scales a node about the center of its drawn box, in the frame, in the window's box of the node, and in
    /// its box for assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 whose root holds a box of 40 x 40 at (0, 0) with a background and the role of a figure, and a scale by
    ///   2 as its transform; assistive technology is on.
    ///
    /// Steps:
    /// - Give the box the drawn size 80 x NaN; run the frame and the accessibility tree's update. Read the transform of the frame's
    ///   state, the window's box of the node, and its box for assistive technology.
    ///
    /// Expected:
    /// - The state's transform is the scale by 2 about (40, 20), the center of the drawn box of 80 x 40, not about (20, 20). The
    ///   window's box and the accessibility box are both (-40, -20, 160, 80).
    /// </remarks>
    [Fact]
    public void DrawnSize_IsTheBoxATransformTurnsAbout() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() =>
                box = Box()
                    .Width(40)
                    .Height(40)
                    .Background(new Paint(Red))
                    .Transform(Matrix3x2.CreateScale(2))
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
            );
            AccessibilityTree accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            accessibility.Update();

            scene.Tree.SetDrawnSize(box.Node, 80, float.NaN);
            scene.Scheduler.Run();
            accessibility.Update();
            StateCommand state = States(scene.Frames.List)[0].State;
            var center = new Vector2(40, 20);
            Matrix3x2 expected = Matrix3x2.CreateTranslation(-center) * Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(center);

            Assert.Equal(expected, state.Transform);
            Assert.Equal(new Rect(-40, -20, 160, 80), scene.Frames.WindowBox(box.Node));
            Assert.Equal(new Rect(-40, -20, 160, 80), accessibility.Find(box.Node)?.Bounds);
            scene.Dispose();
        });

    /// <summary>
    /// A node's box for assistive technology takes its drawn size with no transform, each axis apart, and its layout's again when
    /// the drawn size is removed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 whose root holds a row of a box of 10 x 10 and a box of 40 x 20 at (10, 0) with the role of a figure;
    ///   assistive technology is on.
    ///
    /// Steps:
    /// - Give the box the drawn size NaN x 50, run the frame and the update, and read its accessibility box; then NaN x NaN, and read
    ///   it again.
    ///
    /// Expected:
    /// - (10, 0, 40, 50), then (10, 0, 40, 20).
    /// </remarks>
    [Fact]
    public void DrawnSize_IsTheBoxForAssistiveTechnology() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() =>
            {
                box = Box().Width(40).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure });
                return Row(Box().Width(10).Height(10), box);
            });
            AccessibilityTree accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            accessibility.Update();

            scene.Tree.SetDrawnSize(box.Node, float.NaN, 50);
            scene.Scheduler.Run();
            accessibility.Update();
            Rect? drawn = accessibility.Find(box.Node)?.Bounds;
            scene.Tree.SetDrawnSize(box.Node, float.NaN, float.NaN);
            scene.Scheduler.Run();
            accessibility.Update();

            Assert.Equal(new Rect(10, 0, 40, 50), drawn);
            Assert.Equal(new Rect(10, 0, 40, 20), accessibility.Find(box.Node)?.Bounds);
            scene.Dispose();
        });

    /// <summary>
    /// The clip of a node's content and its cut-out are in its drawn box: a child past the layout's box shows and is hit inside the
    /// drawn box, and the cut-out may lie past the layout's box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 whose root holds a box of 40 x 40 at (0, 0) whose overflow is hidden on both axes, with a border of 2,
    ///   a block of the pointer, and <c>ClipOut(60, 10, 10, 10)</c>; its child is a box of 100 x 20 with a background and a block.
    ///
    /// Steps:
    /// - Give the box the drawn size 80 x 40 and run the frame; read the clip of the content and the cut-out, and the hits at
    ///   (50, 5), (65, 15), and (90, 5).
    ///
    /// Expected:
    /// - The content's clip is the rectangle from (2, 2) to (78, 38), inside the drawn box's border; the cut-out is (60, 10, 10, 10). (50, 5), past the
    ///   layout's box, hits the child; (65, 15), in the cut-out, hits nothing; (90, 5), past the drawn box, hits nothing.
    /// </remarks>
    [Fact]
    public void DrawnSize_IsTheBoxOfTheContentClipAndTheCutOut() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element child = default;
            scene.Mount(() =>
                box = Box(child = Box().Width(100).Height(20).Background(new Paint(Blue)).BlocksPointer())
                    .Width(40)
                    .Height(40)
                    .Border(2, new Paint(Red))
                    .Overflow(Overflow.Hidden, Overflow.Hidden)
                    .BlocksPointer()
                    .ClipOut(60, 10, 10, 10, default)
            );

            scene.Tree.SetDrawnSize(box.Node, 80, 40);
            scene.Scheduler.Run();
            DisplayList list = scene.Frames.List;
            List<(StateCommand State, ClipCommand[] Clips)> states = States(list);
            ClipCommand cut = states[0].Clips.Single();
            Vector4 content = states[^1].State.ClipRect;

            Assert.True(cut.Outside);
            Assert.Equal((60f, 10f, 10f, 10f), (cut.X, cut.Y, cut.Width, cut.Height));
            Assert.Equal(new Vector4(2, 2, 78, 38), content);
            Assert.Equal((child.Node, default, default), (list.HitTest(50, 5), list.HitTest(65, 15), list.HitTest(90, 5)));
            scene.Dispose();
        });

    /// <summary>
    /// A drawn size marks the node to be drawn and hit tested again with no layout; the same value marks nothing; NaN on both axes
    /// removes it, and on a node with no look makes none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of two boxes of 40 x 40, the first with a background, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Give the first box the drawn size 20 x NaN; read its marks, the layout roots, the paint updates, and whether a frame is asked
    ///   for; run it. Give it 20 x NaN again and read the marks and whether a frame is asked for. Give it NaN x NaN and run the
    ///   frame. Give the second box NaN x NaN.
    ///
    /// Expected:
    /// - The first call marks the box for paint and the hit test, with no layout root queued and no layout mark on the path; the box
    ///   is in the paint updates and a frame is asked for. The same value marks nothing and asks for no frame. NaN x NaN leaves the
    ///   first box's look with no drawn size, and its background back at 40 x 40; the second box has no look and no mark.
    /// </remarks>
    [Fact]
    public void DrawnSize_Change_MarksPaintAndHitTestWithNoLayout() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element bare = default;
            scene.Mount(() => Row(box = Box().Width(40).Height(40).Background(new Paint(Red)), bare = Box().Width(40).Height(40)));
            scene.Scheduler.Run();
            Assert.False(scene.Scheduler.Pending);

            scene.Tree.SetDrawnSize(box.Node, 20, float.NaN);
            ref UiNode node = ref scene.Tree.Nodes.GetRef(box.Node);
            (DirtyFlags Self, DirtyFlags Subtree) marks = (node.Dirty.SelfDirty, node.Dirty.SubtreeDirty);
            DirtyFlags root = scene.Tree.Nodes.GetRef(scene.Root).Dirty.SubtreeDirty;
            bool queuedLayout = scene.Tree.MainWindow.LayoutRoots.Count > 0;
            bool inPaintUpdates = scene.Tree.MainWindow.PaintUpdates.Contains(box.Node);
            bool askedFor = scene.Scheduler.Pending;
            scene.Scheduler.Run();
            scene.Tree.SetDrawnSize(box.Node, 20, float.NaN);
            DirtyFlags again = scene.Tree.Nodes.GetRef(box.Node).Dirty.SelfDirty;
            bool askedAgain = scene.Scheduler.Pending;
            scene.Tree.SetDrawnSize(box.Node, float.NaN, float.NaN);
            scene.Scheduler.Run();
            FillRectCommand fill = Fills(scene.Frames.List)[0];
            scene.Tree.SetDrawnSize(bare.Node, float.NaN, float.NaN);
            ref UiNode plain = ref scene.Tree.Nodes.GetRef(bare.Node);

            Assert.Equal(DirtyFlags.Paint | DirtyFlags.HitTest, marks.Self);
            Assert.Equal(DirtyFlags.None, (marks.Subtree | root) & DirtyFlags.Layout);
            Assert.False(queuedLayout);
            Assert.True(inPaintUpdates);
            Assert.True(askedFor);
            Assert.Equal(DirtyFlags.None, again);
            Assert.False(askedAgain);
            Assert.Null(scene.Tree.Nodes.GetRef(box.Node).Visual!.DrawnSize);
            Assert.Equal((40f, 40f), (fill.Width, fill.Height));
            Assert.Null(plain.Visual);
            Assert.Equal(DirtyFlags.None, plain.Dirty.SelfDirty);
            scene.Dispose();
        });

    /// <summary>
    /// A drawn size with NaN on one axis keeps the layout's on that axis and takes the other: on each axis apart, and on the other
    /// axis after a change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a box of 40 x 30 at (0, 0) with a background, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Give the box the drawn size 70 x NaN, run the frame, and read the background's size; then NaN x 50; then 0 x 10; then make
    ///   the box's layout 60 x 30 with the drawn size NaN x 10 and run the frame.
    ///
    /// Expected:
    /// - 70 x 30, then 40 x 50, then 0 x 10 (no background drawn, a size of 0 being a size), then 60 x 10: the layout's new width
    ///   reaches the axis that keeps it.
    /// </remarks>
    [Fact]
    public void DrawnSize_NaNOnAnAxis_KeepsTheLayoutsOnIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => Row(box = Box().Width(40).Height(30).Background(new Paint(Red))));

            Rect Drawn(float width, float height)
            {
                scene.Tree.SetDrawnSize(box.Node, width, height);
                scene.Scheduler.Run();
                return scene.Tree.DrawnRectOf(box.Node);
            }

            Rect wide = Drawn(70, float.NaN);
            (float, float) wideFill = (Fills(scene.Frames.List)[0].Width, Fills(scene.Frames.List)[0].Height);
            Rect tall = Drawn(float.NaN, 50);
            (float, float) tallFill = (Fills(scene.Frames.List)[0].Width, Fills(scene.Frames.List)[0].Height);
            Rect empty = Drawn(0, 10);
            _ = box.Width(60);
            Rect relaid = Drawn(float.NaN, 10);
            (float, float) relaidFill = (Fills(scene.Frames.List)[0].Width, Fills(scene.Frames.List)[0].Height);

            Assert.Equal((new Rect(0, 0, 70, 30), (70f, 30f)), (wide, wideFill));
            Assert.Equal((new Rect(0, 0, 40, 50), (40f, 50f)), (tall, tallFill));
            Assert.Equal(new Rect(0, 0, 0, 10), empty);
            Assert.Equal((new Rect(0, 0, 60, 10), (60f, 10f)), (relaid, relaidFill));
            scene.Dispose();
        });

    /// <summary>
    /// A drawn size refuses a length that is negative or infinite, names it, and writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a background and no drawn size.
    ///
    /// Steps:
    /// - Give it the drawn sizes -1 x 10, 10 x -0.5, +∞ x 10, and 10 x −∞.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming width, height, width, and height; the box has no drawn size.
    /// </remarks>
    [Fact]
    public void DrawnSize_BadLengths_ThrowAndWriteNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box().Width(40).Height(40).Background(new Paint(Red)));

            string? Refused(float width, float height) =>
                Assert.Throws<ArgumentOutOfRangeException>(() => scene.Tree.SetDrawnSize(box.Node, width, height)).ParamName;

            Assert.Equal("width", Refused(-1, 10));
            Assert.Equal("height", Refused(10, -0.5f));
            Assert.Equal("width", Refused(float.PositiveInfinity, 10));
            Assert.Equal("height", Refused(10, float.NegativeInfinity));
            Assert.Null(scene.Tree.Nodes.GetRef(box.Node).Visual!.DrawnSize);
            scene.Dispose();
        });

    /// <summary>
    /// A change of a node's drawn size each frame, with the frame drawn and hit tested, allocates nothing once its arrays have grown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of 20 boxes of 40 x 40 with a background, a transform, and a block of the pointer; the first has a drawn size;
    ///   warmed up with the same iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: give the first box the drawn length 30 or 50
    ///   along x, run the frame, and hit test a pixel.
    ///
    /// Expected:
    /// - 0 bytes in every window; each iteration presents a frame.
    /// </remarks>
    [Fact]
    public void SteadyState_DrawnSizeChanges_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var boxes = new Element[20];
            scene.Mount(() =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Box().Width(40).Height(40).Background(new Paint(Red)).Transform(Matrix3x2.CreateTranslation(0, 1)).BlocksPointer();
                }

                return Row(boxes);
            });
            NodeHandle hit = default;

            void Iteration(int index)
            {
                scene.Tree.SetDrawnSize(boxes[0].Node, (index & 1) == 0 ? 30 : 50, float.NaN);
                scene.Scheduler.Run();
                hit = scene.Frames.List.HitTest(2, 10);
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            int before = scene.Target.Presents;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Equal(before + runs, scene.Target.Presents);
            Assert.Equal(boxes[0].Node, hit);
            scene.Dispose();
        });

    private static List<FillRectCommand> Fills(DisplayList list)
    {
        var fills = new List<FillRectCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.FillRect)
            {
                fills.Add(reader.ReadFillRect());
            }
            else
            {
                Skip(ref reader, tag);
            }
        }

        return fills;
    }

    private static List<ShadowCommand> Shadows(DisplayList list)
    {
        var shadows = new List<ShadowCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.Shadow)
            {
                shadows.Add(reader.ReadShadow());
            }
            else
            {
                Skip(ref reader, tag);
            }
        }

        return shadows;
    }

    private static List<(StateCommand State, ClipCommand[] Clips)> States(DisplayList list)
    {
        var states = new List<(StateCommand, ClipCommand[])>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.PushState)
            {
                StateCommand state = reader.ReadState(out ReadOnlySpan<ClipCommand> clips);
                states.Add((state, clips.ToArray()));
            }
            else
            {
                Skip(ref reader, tag);
            }
        }

        return states;
    }

    private static void Skip(ref DisplayListReader reader, CommandTag tag)
    {
        switch (tag)
        {
            case CommandTag.FillRect:
                _ = reader.ReadFillRect();
                break;
            case CommandTag.Shape:
                _ = reader.ReadShape();
                break;
            case CommandTag.Shadow:
                _ = reader.ReadShadow();
                break;
            case CommandTag.PushState:
                _ = reader.ReadState(out _);
                break;
            case CommandTag.PushOpacity:
                _ = reader.ReadGroup();
                break;
            case CommandTag.Pop:
                reader.ReadPop();
                break;
            default:
                throw new InvalidOperationException($"No reader for {tag}.");
        }
    }

    // A window of 200 x 100 logical pixels at scale 1 with no text: its tree and frames, and the root scope of what it mounted.
    private sealed class Scene
    {
        public Scene()
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Atlas = new GlyphAtlas(new NoGlyphs());
            Frames = new WindowFrames(Tree, Root, Target, Atlas, Scheduler, Color.FromRgb(0x808080));
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public GlyphAtlas Atlas { get; }

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public ScopeHandle RootScope { get; private set; }

        // Runs the root function as the window's host does, puts its element in the root, and draws the first frame.
        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                RootScope = Scope.Create(() => Tree.AppendChild(Root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Frames.Resize(new Size(200, 100), 1);
        }

        public void Dispose()
        {
            if (Scope.IsAlive(RootScope))
            {
                Scope.Dispose(RootScope);
            }

            Atlas.Dispose();
        }
    }
}
