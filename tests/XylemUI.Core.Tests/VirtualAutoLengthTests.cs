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

    /// <summary>
    /// A list whose content length depends on the length its box is given stops repeating once its rows are measured: a gap in
    /// percent, which a run that does not know the box's length takes as 0; rows that fill the viewport; and tiles.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 100 high holding a list box with no length that may shrink, 10 items, no cache extent: (0) rows 40 high with an
    ///   estimate of 40 and a gap of 10 %; (1) rows that fill the viewport; (2) in a column that aligns at the start, tiles of 2
    ///   columns 40 long, in a box with no width.
    ///
    /// Steps:
    /// - Run the first frame, then another after the root's layout is marked; read the rounds of each.
    ///
    /// Expected:
    /// - The first frame runs 1 round, which makes the rows, and the second none. Before PR #1724's review, the gap's case ran the
    ///   limit of 32 rounds in every frame: the run that sized the box took the gap as 0, and its layout as 10 % of the box.
    /// </remarks>
    /// <param name="form">Which list: 0, 1, or 2 above.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ContentLengthThatFollowsTheBox_StopsRepeating(int form) =>
        ui.Invoke(() =>
        {
            using Scene scene = form switch
            {
                0 => new Scene(
                    10,
                    40,
                    box => box.FlexShrink(1),
                    columnHeight: 100,
                    options: new VirtualOptions { EstimatedExtent = 40, CacheExtent = 0 },
                    edit: static (tree, box) =>
                    {
                        LayoutStyle style = tree.Nodes.GetRef(box).Layout.Style;
                        tree.SetStyle(box, style with { Algorithm = style.Algorithm.WithGap(LengthPercentage.Percent(0.1f))! });
                    }
                ),
                1 => new Scene(
                    10,
                    40,
                    box => box.FlexShrink(1),
                    columnHeight: 100,
                    options: new VirtualOptions { FillsViewport = true, CacheExtent = 0 }
                ),
                _ => new Scene(
                    10,
                    40,
                    static box => box,
                    options: new VirtualOptions
                    {
                        CacheExtent = 0,
                        Tiles = new TileLayout { Columns = 2, TileExtent = 40 },
                    },
                    edit: static (tree, box) => tree.SetStyle(box, tree.Nodes.GetRef(box).Layout.Style with { Width = Length.Auto }),
                    startAligned: true
                ),
            };
            int first = scene.Frames.MaterializationRounds;
            scene.Invalidate();
            Assert.Equal((1, 0), (first, scene.Frames.MaterializationRounds));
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

        public Scene(
            int count,
            float row,
            Func<Element, Element> dress,
            float? columnHeight = null,
            VirtualOptions? options = null,
            Action<UiTree, NodeHandle>? edit = null,
            bool startAligned = false
        )
        {
            _root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, _root, new CountingTarget(), _atlas, _scheduler, Gray, time: _time);
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, count).ToArray());
            UiWindow.Current = Tree.MainWindow;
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
                            options ?? new VirtualOptions { EstimatedExtent = 20, CacheExtent = 0 }
                        );
                    _box = box.Node;
                    Element column = startAligned ? Column(box).AlignItems(AlignItems.FlexStart) : Column(box);
                    Tree.AppendChild(_root, (columnHeight is { } height ? column.Height(height) : column).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            edit?.Invoke(Tree, _box);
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
