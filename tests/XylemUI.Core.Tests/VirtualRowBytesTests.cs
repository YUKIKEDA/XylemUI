using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// What the frame work of a row costs when VirtualFor makes it (row Q32, Issue #1384): a box 200 wide and 100 high of 100,000 rows
// 20 high, each a box with no look, with no cache beyond the view. The rows are made, not reused (P02e's decision).
[Collection(UiThreadGroup.Name)]
public sealed class VirtualRowBytesTests(UiThreadFixture ui)
{
    private const int Count = 100_000;
    private const float RowHeight = 20;
    private const float Page = 100;

    // A box that registers its removal with the scope, and nothing else.
    private static readonly Action MakeBox = static () => _ = Box();

    /// <summary>
    /// A box made in a scope registers its removal with no closure, so that a scope that makes one and is disposed allocates nothing
    /// once the arenas have room (row Q32: with the closure put back, the runs allocated, #2596's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree that is the current tree.
    ///
    /// Steps:
    /// - Make a scope whose body makes a box, and dispose it, 1,000 times in <see cref="PerformanceAssert.DoesNotAllocate(int, Action{int})"/>.
    ///
    /// Expected:
    /// - No run allocates; the box is removed with its scope each time.
    /// </remarks>
    [Fact]
    public void BoxInAScope_RegistersItsRemoval_AndAllocatesNothing() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiTree? previous = UiTree.Current;
            UiTree.Current = tree;
            try
            {
                int before = tree.Nodes.Count;
                _ = PerformanceAssert.DoesNotAllocate(1_000, static _ => Scope.Dispose(Scope.Create(MakeBox)));

                Assert.Equal(before, tree.Nodes.Count);
            }
            finally
            {
                UiTree.Current = previous;
            }
        });

    /// <summary>
    /// A row that VirtualFor makes allocates at most the bytes of its own objects: no closure for its scope's body, and none for its
    /// box's removal (row Q32).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, drawn once; ten frames that jump a page down each, to warm the paths and let the arenas and tables grow.
    ///
    /// Steps:
    /// - Jump a page down a frame, 20 times, and count the thread's bytes and the rows made, after the end of a background GC in
    ///   progress (<see cref="PerformanceAssert.EndBackgroundGc"/>).
    ///
    /// Expected:
    /// - Each frame makes the rows of a page; a row allocates at most 168 bytes (167 measured): the signal of its item (48), its
    ///   record in the block (80), and the rest of the frame's work spread over the 5 rows of a page. With the closure of the box's
    ///   removal put back, a row allocated 271 bytes; with the closure of the scope's body put back, 287 (JIT, #2596's review).
    /// </remarks>
    [Fact]
    public void RowOfVirtualFor_AllocatesOnlyItsOwnObjects() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            for (int i = 1; i <= 10; i++)
            {
                scene.JumpTo(i * Page);
            }

            PerformanceAssert.EndBackgroundGc();
            int made = scene.Made;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 11; i <= 30; i++)
            {
                scene.JumpTo(i * Page);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            int rows = scene.Made - made;

            Assert.Equal(20 * (int)(Page / RowHeight), rows);
            Assert.InRange(bytes / rows, 0, 168);
        });

    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly ScopeHandle _scope;
        private readonly CountingScheduler _scheduler = new();
        private readonly VirtualListState _list = new();

        public Scene()
        {
            NodeHandle root = Tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(Tree, root, new CountingTarget(), _atlas, _scheduler, Color.FromRgb(0x808080));
            int[] items = [.. Enumerable.Range(0, Count)];
            var options = new VirtualOptions { CacheExtent = 0 };
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box()
                        .Width(200)
                        .Height(Page)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(Signal.Create<IReadOnlyList<int>>(items), static item => item, Render, _list, options);
                    Tree.AppendChild(root, box.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            frames.Resize(new Size(400, 300), 1);
            _scheduler.Run();
        }

        public UiTree Tree { get; } = new();

        public int Made { get; private set; }

        public void JumpTo(float y)
        {
            _list.Scroll.ScrollTo(new Vector2(0, y));
            _scheduler.Run();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private Element Render(IReadOnlySignal<int> item)
        {
            Made++;
            return Box().Height(RowHeight);
        }
    }
}
