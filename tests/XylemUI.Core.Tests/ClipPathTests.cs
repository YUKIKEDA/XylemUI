using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The clip to a path (row R5, design §5.0, "The clip to a path" and "An element's clip to a path"): the layer the display list writes for
// it, the hit test, and Clip and ClipToSize on a node.
[Collection(UiThreadGroup.Name)]
public sealed class ClipPathTests(UiThreadFixture ui)
{
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Blue = Color.FromRgb(0x3366CC);
    private static readonly NodeHandle First = new(1, 1);

    /// <summary>
    /// A clip to a path is a layer cut to the path, around a state cut to the whole pixels around the path, which holds when no layer can be
    /// made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.25.
    ///
    /// Steps:
    /// - Fill a path; push a clip to the triangle (10, 10), (50, 10), (10, 33); fill (0, 0, 100, 100); pop. Fill a path again.
    ///
    /// Expected:
    /// - A path, a group with the triangle's path, a state cut to (12, 12, 63, 42) with no rounded clip, a rectangle, two Pops, and a path.
    ///   The group's bounds are the state's rectangle.
    /// - The paths read are the first and the third the list holds; the triangle is the second.
    /// </remarks>
    [Fact]
    public void PushClip_Path_IsALayerCutToThePath()
    {
        var list = new DisplayList();
        list.Reset(1.25f);
        PathGeometry triangle = Triangle(10, 10, 50, 10, 10, 33);
        PathGeometry other = Triangle(0, 0, 5, 0, 0, 5);

        list.FillPath(other, Red);
        list.PushClip(triangle);
        list.FillRect(0, 0, 100, 100, Red);
        list.Pop();
        list.FillPath(other, Blue);

        GroupCommand group = Assert.Single(Groups(list));
        (StateCommand state, ClipCommand[] clips) = Assert.Single(States(list));
        Assert.Equal(["Path", "group", "state", "FillRect", "Pop", "Pop", "Path"], Commands(list));
        Assert.Equal((1, 1f, true, true), (group.Path, group.Alpha, group.Layer, group.Clip));
        Assert.Equal((12f, 12f, 51f, 30f), (group.X, group.Y, group.Width, group.Height));
        Assert.Equal(new Vector4(12, 12, 63, 42), state.ClipRect);
        Assert.Empty(clips);
        Assert.Equal(3, list.Paths.Length);
        Assert.Same(triangle, list.Paths[1].Path);
    }

    /// <summary>
    /// A clip in which nothing is drawn leaves the list, with its path; one to a path without an inside shows nothing and takes no layer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.
    ///
    /// Steps:
    /// - Push a clip to a triangle and pop it. Push a clip to a path with no contour, fill a rectangle, write a hit region around it, and
    ///   pop. Do the same with a triangle in a transform that flattens the plane.
    ///
    /// Expected:
    /// - No group and no path. Nothing is hit.
    /// </remarks>
    [Fact]
    public void PushClip_NothingInIt_TakesNoLayer()
    {
        var list = new DisplayList();
        PathGeometry triangle = Triangle(10, 10, 50, 10, 10, 50);

        list.PushClip(triangle);
        list.Pop();
        list.PushClip(new PathBuilder().Build());
        list.FillRect(0, 0, 40, 40, Red);
        list.HitRegion(First, 0, 0, 40, 40, default);
        list.Pop();
        list.PushTransform(Matrix3x2.CreateScale(0, 1));
        list.PushClip(triangle);
        list.FillRect(0, 0, 40, 40, Red);
        list.HitRegion(First, 0, 0, 40, 40, default);
        list.Pop();
        list.Pop();

        Assert.Empty(Groups(list));
        Assert.Equal(0, list.Paths.Length);
        Assert.True(list.HitTest(15, 15).IsNone);
    }

    /// <summary>
    /// What is in a clip to a path is hit inside the path alone: with its transform, by its fill rule, and inside the clip around it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 2, in physical pixels: a clip to the square (10, 10) to (40, 40) with the square (20, 20) to (30, 30) in
    ///   it, EvenOdd, moved right by 50; in it a clip to the triangle (0, 0), (40, 0), (0, 40) and a hit region over everything.
    ///
    /// Steps:
    /// - Test the middles of pixels: left of the square; in the frame of the square and in the triangle; in the hole; in the frame but past
    ///   the triangle's long side.
    ///
    /// Expected:
    /// - Only the second hits.
    /// </remarks>
    [Fact]
    public void HitTest_InsideClipsToPaths_NeedsTheInsideOfEach()
    {
        var list = new DisplayList();
        list.Reset(2);
        PathGeometry frame = new PathBuilder()
            .MoveTo(10, 10)
            .LineTo(40, 10)
            .LineTo(40, 40)
            .LineTo(10, 40)
            .Close()
            .MoveTo(20, 20)
            .LineTo(30, 20)
            .LineTo(30, 30)
            .LineTo(20, 30)
            .Close()
            .Build(FillRule.EvenOdd);

        list.PushTransform(Matrix3x2.CreateTranslation(50, 0));
        list.PushClip(frame);
        list.PushClip(Triangle(0, 0, 40, 0, 0, 40));
        list.HitRegion(First, -100, -100, 400, 400, default);
        list.Pop();
        list.Pop();
        list.Pop();

        Assert.True(list.HitTest(30, 30).IsNone);
        Assert.Equal(First, list.HitTest(2 * 65, 2 * 15));
        Assert.True(list.HitTest(2 * 72, 2 * 22).IsNone);
        Assert.True(list.HitTest(2 * 85, 2 * 35).IsNone);
    }

    /// <summary>
    /// A node's clip cuts its own look and its subtree, drawn and hit, from the top left of its border box; its opacity is taken by the
    /// clip's layer, and its focus ring is drawn after the clip, with the opacity around both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at scale 1 with a box of 60 x 40, 20 from the left, that has a background, a child of the same size, an opacity of 0.5,
    ///   and a clip to the triangle (0, 0), (60, 0), (0, 40). Both take the pointer. Its look in focus has a ring.
    ///
    /// Steps:
    /// - Read the commands and test (25, 5) and (75, 35).
    /// - Give it the focus's state; read the commands.
    /// - Take that away and make the opacity 0; test the same points.
    ///
    /// Expected:
    /// - One group of opacity 0.5 cut to the path, with both rectangles in it. (25, 5) hits the child and (75, 35) nothing.
    /// - In focus: a group of opacity 0.5 without a path, the clip's in it, and the ring after the clip's end.
    /// - At opacity 0: nothing drawn, and the same hits.
    /// </remarks>
    [Fact]
    public void Clip_OnANode_CutsAllButItsOwnRing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element child = default;
            scene.Mount(() =>
            {
                box = Box(child = Box().Width(60).Height(40).Background(new Paint(Blue)).BlocksPointer())
                    .Width(60)
                    .Height(40)
                    .Background(new Paint(Red))
                    .BlocksPointer()
                    .FocusVisible(new PaintStyle { InnerRing = new InnerRing(Blue, 2) })
                    .Opacity(0.5f)
                    .Clip(Triangle(0, 0, 60, 0, 0, 40));
                return Row(Box().Width(20).Height(40), box);
            });

            GroupCommand group = Assert.Single(Groups(scene.Frames.List));
            Assert.Equal(["group", "state", "FillRect", "FillRect", "Pop", "Pop"], Commands(scene.Frames.List));
            Assert.Equal((0, 0.5f), (group.Path, group.Alpha));
            Assert.Equal((20f, 0f, 60f, 40f), (group.X, group.Y, group.Width, group.Height));
            Assert.Equal((child.Node, default), (scene.Frames.List.HitTest(25, 5), scene.Frames.List.HitTest(75, 35)));

            scene.Tree.SetPseudoState(box.Node, PseudoState.FocusVisible, on: true);
            scene.Scheduler.Run();
            List<GroupCommand> groups = Groups(scene.Frames.List);
            Assert.Equal(["group", "group", "state", "FillRect", "FillRect", "Pop", "Pop", "Shape", "Pop"], Commands(scene.Frames.List));
            Assert.Equal([(-1, 0.5f), (0, 1f)], groups.Select(g => (g.Path, g.Alpha)));

            scene.Tree.SetPseudoState(box.Node, PseudoState.FocusVisible, on: false);
            _ = box.Opacity(0);
            scene.Scheduler.Run();
            Assert.DoesNotContain("FillRect", Commands(scene.Frames.List));
            Assert.Equal((child.Node, default), (scene.Frames.List.HitTest(25, 5), scene.Frames.List.HitTest(75, 35)));
            scene.Dispose();
        });

    /// <summary>
    /// In a turned node the shape is hit where it is drawn, turned with the node: outside it the node behind is hit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at scale 1 with a node over all of it, and in front a box of 60 x 40 at (70, 30), turned about its center by the case's
    ///   angle and cut to the triangle (0, 0), (60, 0), (0, 40). Both take the pointer.
    ///
    /// Steps:
    /// - Test the pixels where the box's own points (40, 5), in the triangle, and (15, 35), in the box but outside the triangle, are drawn.
    ///   In a triangle that did not turn, the first would be outside and the second inside.
    ///
    /// Expected:
    /// - The first hits the box, and the second the node behind.
    /// </remarks>
    /// <param name="degrees">The angle.</param>
    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    public void HitTest_InATurnedNode_TurnsTheShape(float degrees) =>
        ui.Invoke(() =>
        {
            var turn = Matrix3x2.CreateRotation(float.DegreesToRadians(degrees));
            var scene = new Scene();
            Element behind = default;
            Element box = default;
            scene.Mount(() =>
            {
                behind = Box().Width(200).Height(100).Absolute(0, 0).BlocksPointer();
                box = Box().Width(60).Height(40).Absolute(70, 30).BlocksPointer().Transform(turn).Clip(Triangle(0, 0, 60, 0, 0, 40));
                return Row(behind, box).Width(200).Height(100);
            });

            Assert.Equal((box.Node, behind.Node), (Hit(40, 5), Hit(15, 35)));
            scene.Dispose();

            NodeHandle Hit(float x, float y)
            {
                Vector2 drawn = new Vector2(100, 50) + Vector2.Transform(new Vector2(x - 30, y - 20), turn);
                return scene.Frames.List.HitTest((int)MathF.Floor(drawn.X), (int)MathF.Floor(drawn.Y));
            }
        });

    /// <summary>
    /// A clip to a path and a cut-out both hold for the hit test, with the cut-out on the node itself or on its parent: what either cuts
    /// leaves the pointer to the node behind.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at scale 1 with a node over all of it, and in front a parent with a box of the same 60 x 40 at (20, 10), cut to the
    ///   triangle (0, 0), (60, 0), (0, 40). The case's node is cut out at (0, 0, 20, 20). All but the parent take the pointer.
    ///
    /// Steps:
    /// - Test the box's points (30, 5), in the triangle alone; (5, 5), in the triangle and the cut-out; and (50, 35), outside both.
    ///
    /// Expected:
    /// - The first hits the box, and the others the node behind.
    /// </remarks>
    /// <param name="onParent">Whether the parent has the cut-out.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HitTest_WithACutOut_NeedsTheShapeAndMissesTheCutOut(bool onParent) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element behind = default;
            Element box = default;
            scene.Mount(() =>
            {
                behind = Box().Width(200).Height(100).Absolute(0, 0).BlocksPointer();
                box = Box().Width(60).Height(40).BlocksPointer().Clip(Triangle(0, 0, 60, 0, 0, 40));
                Element parent = Box(box).Width(60).Height(40).Absolute(20, 10);
                _ = (onParent ? parent : box).ClipOut(0, 0, 20, 20, default);
                return Row(behind, parent).Width(200).Height(100);
            });

            Assert.Equal((box.Node, behind.Node, behind.Node), (Hit(30, 5), Hit(5, 5), Hit(50, 35)));
            scene.Dispose();

            NodeHandle Hit(int x, int y) => scene.Frames.List.HitTest(20 + x, 10 + y);
        });

    /// <summary>
    /// The same path marks nothing; one written again since, another one, and none are taken, with no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a box of 40 x 40 that has no look, drawn.
    ///
    /// Steps:
    /// - Set no path. Set a triangle that can be written again; run the frame. Set it again. Write it again and set it. Run the frame; set
    ///   no path; run the frame.
    ///
    /// Expected:
    /// - No path on a node without a look gives it none. The triangle marks the box for paint and the hit test alone; the same again marks
    ///   nothing; written again, it marks the same. Without a path the list has no group.
    /// </remarks>
    [Fact]
    public void Clip_SameOrWrittenAgain_MarksWhatChanged() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box().Width(40).Height(40));
            var path = new PathGeometry();
            Write(30);

            _ = box.Clip(null);
            Assert.Null(scene.Tree.Nodes.GetRef(box.Node).Visual);
            _ = box.Background(new Paint(Red));
            scene.Scheduler.Run();

            _ = box.Clip(path);
            DirtyFlags first = Marks();
            bool laidOut = scene.Tree.MainWindow.LayoutRoots.Count > 0;
            scene.Scheduler.Run();
            _ = Assert.Single(Groups(scene.Frames.List));
            _ = box.Clip(path);
            DirtyFlags same = Marks();
            Write(20);
            _ = box.Clip(path);
            DirtyFlags written = Marks();
            scene.Scheduler.Run();
            _ = box.Clip(null);
            scene.Scheduler.Run();

            Assert.Equal((DirtyFlags.Paint | DirtyFlags.HitTest, false), (first, laidOut));
            Assert.Equal((DirtyFlags.None, DirtyFlags.Paint | DirtyFlags.HitTest), (same, written));
            Assert.Empty(Groups(scene.Frames.List));
            scene.Dispose();

            DirtyFlags Marks() => scene.Tree.Nodes.GetRef(box.Node).Dirty.SelfDirty;
            void Write(float side) => new PathBuilder().MoveTo(0, 0).LineTo(side, 0).LineTo(0, side).Close().BuildInto(path);
        });

    /// <summary>
    /// A shape for the node's size is asked for once per size; when it throws, the exception is reported once and the shape before stays,
    /// and with none before the node is not cut.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a box of 40 x 30 and a shape that writes a triangle of the size, and throws when the width is 50.
    ///
    /// Steps:
    /// - Draw; make the box red and draw; make it 50 wide and draw twice; make it 60 wide and draw.
    /// - Give a second box, 50 wide, the same shape and draw.
    ///
    /// Expected:
    /// - The sizes asked for are 40 x 30, 50 x 30, 60 x 30, and 50 x 30 of the second box. Two reports, of the paint.
    /// - The bounds of the clip are 40, 40, and 60 wide; the second box has none.
    /// </remarks>
    [Fact]
    public void ClipToSize_FollowsTheSize_AndKeepsTheShapeBeforeAnException() =>
        ui.Invoke(() =>
        {
            Action<ErrorReport> before = ErrorReporting.Handler;
            var reports = new List<ErrorReport>();
            ErrorReporting.Handler = reports.Add;
            var scene = new Scene();
            try
            {
                var asked = new List<Size>();
                void Shape(PathBuilder path, Size size)
                {
                    asked.Add(size);
                    _ = path.MoveTo(0, 0).LineTo(size.Width, 0);
                    if (size.Width == 50)
                    {
                        throw new InvalidOperationException("The app's.");
                    }

                    _ = path.LineTo(0, size.Height).Close();
                }

                Element box = default;
                Element second = default;
                scene.Mount(() =>
                    Column(
                        box = Box().Width(40).Height(30).Background(new Paint(Blue)).ClipToSize(Shape),
                        second = Box().Width(50).Height(30).Background(new Paint(Blue))
                    )
                );
                _ = box.Background(new Paint(Red));
                scene.Scheduler.Run();
                Assert.Equal(new Vector4(0, 0, 40, 30), States(scene.Frames.List)[0].State.ClipRect);
                _ = box.Width(50);
                scene.Scheduler.Run();
                _ = box.Background(new Paint(Blue));
                scene.Scheduler.Run();
                Assert.Equal(new Vector4(0, 0, 40, 30), States(scene.Frames.List)[0].State.ClipRect);
                _ = box.Width(60);
                scene.Scheduler.Run();
                Assert.Equal(new Vector4(0, 0, 60, 30), States(scene.Frames.List)[0].State.ClipRect);
                _ = second.ClipToSize(Shape);
                scene.Scheduler.Run();

                _ = Assert.Single(Groups(scene.Frames.List));
                Assert.Equal([new Size(40, 30), new Size(50, 30), new Size(60, 30), new Size(50, 30)], asked);
                Assert.Equal([ExceptionSource.Paint, ExceptionSource.Paint], reports.Select(r => r.Source));
            }
            finally
            {
                ErrorReporting.Handler = before;
                scene.Dispose();
            }
        });

    /// <summary>
    /// Frames with clips to paths allocate nothing: a path that stays, and a shape whose node changes its size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a box cut to a triangle and a box with a shape for its size, drawn 20 times.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: change the first box's background and the second's
    ///   drawn width, and run the frame.
    ///
    /// Expected:
    /// - 0 bytes in every window; each iteration presents a frame.
    /// </remarks>
    [Fact]
    public void SteadyState_FramesWithClips_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element first = default;
            Element second = default;
            scene.Mount(() =>
            {
                first = Box().Width(40).Height(40).Background(new Paint(Red)).Clip(Triangle(0, 0, 40, 0, 0, 40));
                second = Box()
                    .Width(40)
                    .Height(40)
                    .Background(new Paint(Red))
                    .ClipToSize(static (path, size) => path.MoveTo(0, 0).LineTo(size.Width, 0).LineTo(0, size.Height).Close());
                return Row(first, second);
            });
            Paint red = new(Red);
            Paint blue = new(Blue);

            void Iteration(int index)
            {
                scene.Tree.SetBackground(first.Node, (index & 1) == 0 ? red : blue);
                scene.Tree.SetDrawnSize(second.Node, 30 + (index & 7), float.NaN);
                scene.Scheduler.Run();
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            int before = scene.Target.Presents;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Equal(before + runs, scene.Target.Presents);
            Assert.Equal(2, Groups(scene.Frames.List).Count);
            scene.Dispose();
        });

    /// <summary>
    /// The clips are the UI thread's, and a shape is needed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box mounted on the UI thread.
    ///
    /// Steps:
    /// - Call <c>ClipToSize</c> with no shape there, and both methods on the test's thread.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/>, and twice <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void Clip_WrongCall_IsRefused()
    {
        Scene? scene = null;
        Element box = default;
        ui.Invoke(() =>
        {
            scene = new Scene();
            scene.Mount(() => box = Box());
            _ = Assert.Throws<ArgumentNullException>(() => box.ClipToSize(null!));
        });

        _ = Assert.Throws<InvalidOperationException>(() => box.Clip(null));
        _ = Assert.Throws<InvalidOperationException>(() => box.ClipToSize((_, _) => { }));
        ui.Invoke(() => scene!.Dispose());
    }

    private static PathGeometry Triangle(float ax, float ay, float bx, float by, float cx, float cy) =>
        new PathBuilder().MoveTo(ax, ay).LineTo(bx, by).LineTo(cx, cy).Close().Build();

    private static List<GroupCommand> Groups(DisplayList list)
    {
        var groups = new List<GroupCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.PushOpacity)
            {
                groups.Add(reader.ReadGroup());
            }
            else
            {
                Skip(ref reader, tag);
            }
        }

        return groups;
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

    // The commands' tags, with "state", "group", and "Pop" for the scopes.
    private static List<string> Commands(DisplayList list)
    {
        var commands = new List<string>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            commands.Add(
                tag switch
                {
                    CommandTag.PushState => "state",
                    CommandTag.PushOpacity => "group",
                    CommandTag.Pop => "Pop",
                    _ => tag.ToString(),
                }
            );
            Skip(ref reader, tag);
        }

        return commands;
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
            case CommandTag.Path:
                _ = reader.ReadPath();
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
