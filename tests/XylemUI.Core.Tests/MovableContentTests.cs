using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The frame that moves a content between places (row RP1, design §2.7, "移せる中身"): what it allocates.
[Collection(UiThreadGroup.Name)]
public sealed class MovableContentTests(UiThreadFixture ui)
{
    /// <summary>
    /// The frame that moves a content to a place of the same size allocates nothing, however large the content is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show with a place of one content in each part. The content is a column of 200 boxes with a background.
    ///
    /// Steps:
    /// - Switch 20 times with a frame after each. Then switch 10 times, and count the bytes each frame allocates, with the switch
    ///   itself, which makes the new part, left out.
    ///
    /// Expected:
    /// - 0 bytes. The render ran once, and the content's root is alive in a new place each time.
    /// </remarks>
    [Fact]
    public void MovingFrame_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var first = Signal.Create(true);
            int renders = 0;
            Element root = default;
            scene.Mount(() =>
            {
                var content = MovableContent.Create(() =>
                {
                    renders++;
                    var rows = new Element[200];
                    for (int i = 0; i < rows.Length; i++)
                    {
                        rows[i] = Box().Height(1).Background(Color.FromRgb(0x808080));
                    }

                    return root = Column(rows);
                });
                return Column(Show(first, () => content.Place(), () => content.Place()));
            });
            bool value = true;
            for (int i = 0; i < 20; i++)
            {
                first.Set(value = !value);
                scene.Frame(16);
            }

            PerformanceAssert.EndBackgroundGc();
            long allocated = 0;
            for (int i = 0; i < 10; i++)
            {
                NodeHandle place = scene.Tree.Nodes.GetRef(root.Node).Parent;
                first.Set(value = !value);
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.Frame(16);
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.NotEqual(place, scene.Tree.Nodes.GetRef(root.Node).Parent);
            }

            Assert.Equal(0, allocated);
            Assert.Equal(1, renders);
        });

    /// <summary>
    /// A move to a place of the same size lays out nothing inside the content: the sizes it had are read again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show with a place of one content in each part, a column 100 wide and 200 high. The content is a column of 20 rows of a box
    ///   that grows and a box 8 wide.
    ///
    /// Steps:
    /// - Switch there and back. Switch again, and note the nodes under the content's root that a layout run enters. Make the last box 20
    ///   higher, and switch once more.
    ///
    /// Expected:
    /// - None. After the change the content is 20 higher.
    /// </remarks>
    [Fact]
    public void MoveToTheSameSize_LaysOutNothingInside() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var first = Signal.Create(true);
            Element root = default;
            Element last = default;
            scene.Mount(() =>
            {
                var content = MovableContent.Create(() =>
                {
                    var rows = new Element[20];
                    for (int i = 0; i < rows.Length; i++)
                    {
                        rows[i] = Row(Box().Flex(1), last = Box().Width(8).Height(3));
                    }

                    return root = Column(rows);
                });
                Element Part() => Column(content.Place()).Width(100).Height(200);
                return Row(Show(first, Part, Part));
            });
            first.Set(false);
            scene.Frame(16);
            first.Set(true);
            scene.Frame(16);
            var entered = new Dictionary<NodeHandle, int>();
            scene.Tree.LayoutRunHook = node =>
            {
                if (node != root.Node && scene.Tree.IsInSubtree(node, root.Node))
                {
                    entered[node] = entered.GetValueOrDefault(node) + 1;
                }
            };

            first.Set(false);
            scene.Frame(16);

            Assert.True(entered.Count == 0, $"{entered.Count} nodes, {entered.Values.Sum()} runs");

            // A change in the content is measured, though it is made while the content is on its way.
            float before = scene.Tree.Nodes.GetRef(root.Node).Layout.Rect.Height;
            _ = last.Height(23);
            first.Set(true);
            scene.Frame(16);

            Assert.Equal(before + 20, scene.Tree.Nodes.GetRef(root.Node).Layout.Rect.Height);
        });

    /// <summary>
    /// A transition that runs in a content goes on through a move, and ends when it would have ended.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show with a place of one content in each part: a box whose background goes to another in 100 ms.
    ///
    /// Steps:
    /// - Change the background and run a frame; 50 ms later switch the Show; run a frame 30 ms after that, one 30 ms
    ///   later, and one 16 ms later.
    ///
    /// Expected:
    /// - One animation runs at 80 ms. The frame at 110 ms ends it, and none is left at 126 ms; one started again by the move would run
    ///   until 150 ms.
    /// </remarks>
    [Fact]
    public void Move_KeepsATransitionRunning() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var first = Signal.Create(true);
            var paint = Signal.Create<Paint>(Color.FromRgb(0xFF0000));
            scene.Mount(() =>
            {
                var content = MovableContent.Create(() =>
                    Box().Width(10).Height(10).Background(paint).Transition(NodeProperties.Background, TimeSpan.FromMilliseconds(100))
                );
                return Column(Show(first, () => content.Place(), () => content.Place()));
            });
            paint.Set(Color.FromRgb(0x0000FF));
            scene.Frame(0);
            scene.Frame(50);
            first.Set(false);
            scene.Frame(30);
            int running = scene.Tree.MainWindow.Animations.Count;
            scene.Frame(30);
            scene.Frame(16);

            Assert.Equal((1, 0), (running, scene.Tree.MainWindow.Animations.Count));
        });

    // A window's frames with no GPU, on a clock the test moves.
    private sealed class Scene : IDisposable
    {
        private readonly NodeHandle _root;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly TestTime _time = new();
        private ScopeHandle _scope;

        public Scene()
        {
            Tree = new UiTree();
            _root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, _root, new CountingTarget(), _atlas, Scheduler, default, time: _time);
        }

        public UiTree Tree { get; }

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Scheduler.CancelFrame();
            Frames.Resize(new Size(200, 100), 1);
        }

        // Moves the clock and runs the frame asked for, if one is.
        public void Frame(int milliseconds)
        {
            _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            if (Scheduler.Pending)
            {
                Scheduler.Run();
            }
        }

        public void DisposeRoot()
        {
            if (!_scope.IsNone && Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }
        }

        public void Dispose()
        {
            DisposeRoot();
            _atlas.Dispose();
        }
    }
}
