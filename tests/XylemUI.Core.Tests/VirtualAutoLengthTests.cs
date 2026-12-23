using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A virtualized list whose box takes its length from its rows (design §3.4, "フレームの中の段", Issue #1188's item 5a): the frame
// lays the box out again while the content length its rows measure to differs from the one its box was sized with.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualAutoLengthTests(UiThreadFixture ui)
{
    /// <summary>
    /// A list with no length of its own, in a column, is as long as its rows measure to after the first frame, whether the estimate
    /// is too small, right, or too large; only a wrong estimate costs a round more than the one that makes the rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column holding a list box with no length and an estimated extent of 20, of 3 rows each <paramref name="row"/> high.
    ///
    /// Steps:
    /// - Run the first frame; read the box's height and the frame's extra rounds.
    ///
    /// Expected:
    /// - The box is 3 × <paramref name="row"/> high; the rounds are <paramref name="rounds"/>: 1 makes the rows, which the first
    ///   pass has none of, and a wrong estimate takes 1 more. Before Issue #1188's item 5a, every case took 1 round, and the box
    ///   was 80 for rows of 40 and 50 for rows of 10.
    /// </remarks>
    /// <param name="row">The height of each row.</param>
    /// <param name="rounds">The extra rounds the frame runs.</param>
    [Theory]
    [InlineData(40f, 2)]
    [InlineData(20f, 1)]
    [InlineData(10f, 2)]
    public void AutoList_InAColumn_TakesTheLengthOfItsRows(float row, int rounds) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(3, row, box => box);
            Assert.Equal((3 * row, rounds), (scene.BoxHeight, scene.Frames.MaterializationRounds));
        });

    /// <summary>
    /// A list that a column shrinks to less than its content stays at the column's length, and the frame's rounds stop once its rows
    /// are measured: the content lengths are compared, not the box's length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 100 high holding a list box with no length that may shrink, with an estimated extent of 20, of 10 rows 40 high and
    ///   no cache extent.
    ///
    /// Steps:
    /// - Run one frame, then another; read the box's height and the rounds of each frame.
    ///
    /// Expected:
    /// - The box is 100 high; the first frame runs fewer rounds than the limit, and the second runs none.
    /// </remarks>
    [Fact]
    public void ShrunkList_StaysAtItsColumnsLength_AndStops() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(10, 40, box => box.FlexShrink(1), columnHeight: 100);
            int first = scene.Frames.MaterializationRounds;
            scene.Invalidate();

            Assert.Equal((100f, true, 0), (scene.BoxHeight, first < 32, scene.Frames.MaterializationRounds));
        });

    // A window 400 × 300 whose root holds a column (of the given height, or of its content's) that holds the list box.
    private sealed class Scene : IDisposable
    {
        private static readonly Color Gray = Color.FromRgb(0x808080);

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly CountingScheduler _scheduler = new();
        private readonly TestTime _time = new();
        private NodeHandle _box;

        public Scene(int count, float row, Func<Element, Element> dress, float? columnHeight = null)
        {
            _root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, _root, new CountingTarget(), _atlas, _scheduler, Gray, time: _time);
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, count).ToArray());
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = dress(Box().Width(200).Overflow(Overflow.Visible, Overflow.Scroll))
                        .VirtualFor(
                            items,
                            static i => i,
                            _ => Box().Height(row),
                            new VirtualListState(),
                            new VirtualOptions { EstimatedExtent = 20, CacheExtent = 0 }
                        );
                    _box = box.Node;
                    Element column = Column(box);
                    Tree.AppendChild(_root, (columnHeight is { } height ? column.Height(height) : column).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            Frames.Resize(new Size(400, 300), 1);
        }

        public UiTree Tree { get; } = new();

        public WindowFrames Frames { get; }

        public float BoxHeight => Tree.GetRect(_box).Height;

        // Marks the root's layout and runs a frame.
        public void Invalidate()
        {
            Invalidation.Invalidate(Tree, _root, ChangeKind.Size);
            RunFrame();
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private void RunFrame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Run();
        }
    }
}
