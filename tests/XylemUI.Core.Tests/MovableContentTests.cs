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
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiTree.Current = null;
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
