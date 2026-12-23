using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The minimum and the maximum a row or a tile of a virtualized list writes for itself (design §3.4, "行の並べ方" and "タイルの長さ"; the
// owner's decision of 2026-12-23): the list's lengths kept to them, the minimum winning, the row at the start of its place.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualRowLimitsTests(UiThreadFixture ui)
{
    /// <summary>
    /// A row of a vertical list is as wide as the content box, kept to the row's own minimum and maximum width, and starts at the
    /// content box's start edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 × 300 whose root is a column holding a list box 200 wide and 100 high with a padding of 10, of rows 20 high with
    ///   the limit of the case; no cache extent.
    ///
    /// Steps:
    /// - Mount; read the first row's rectangle.
    ///
    /// Expected:
    /// - The row is at x 10 (the padding), with the width of the case: 180 with no limit; 60 under a maximum of 60; 250 over a minimum of
    ///   250; the minimum 120 over a maximum of 40; 90 under a maximum of 50 % of the content box (180). Before the decision, a row
    ///   (flex) was 180 in every case.
    /// </remarks>
    /// <param name="form">The limit: 0 none, 1 a maximum of 60, 2 a minimum of 250, 3 a minimum of 120 and a maximum of 40, 4 a maximum
    /// of 50 %.</param>
    /// <param name="kind">The row: 0 a box, 1 a row (flex), 2 a column (flex). A box and a column kept to their limits before the
    /// decision; a row kept none.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 0)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 0)]
    [InlineData(4, 1)]
    [InlineData(4, 2)]
    public void Row_KeepsToItsWidthLimits_AtTheStartEdge(int form, int kind) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element first = default;
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, 10).ToArray());
            scene.Mount(() =>
            {
                Element rows = Box()
                    .Width(200)
                    .Height(100)
                    .Padding(10)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static item => item,
                        item =>
                        {
                            Element row = kind switch
                            {
                                0 => Box().Height(20),
                                1 => Row(Box().Width(10)).Height(20),
                                _ => Column(Box().Width(10)).Height(20),
                            };
                            row = form switch
                            {
                                1 => row.MaxWidth(60),
                                2 => row.MinWidth(250),
                                3 => row.MinWidth(120).MaxWidth(40),
                                4 => WithStyle(row, static style => style with { MaxWidth = Length.Percent(0.5f) }),
                                _ => row,
                            };
                            if (item.Get() == 0)
                            {
                                first = row;
                            }

                            return row;
                        },
                        new VirtualListState(),
                        new VirtualOptions { CacheExtent = 0 }
                    );
                return Column(rows);
            });

            Rect rect = scene.Tree.GetRect(first.Node);
            float width = form switch
            {
                1 => 60,
                2 => 250,
                3 => 120,
                4 => 90,
                _ => 180,
            };
            Assert.Equal((10f, width), (rect.X, rect.Width));
        });

    /// <summary>
    /// Along a list, a measured row keeps to its own minimum and maximum height, and a row under a fixed extent keeps to them inside
    /// the extent's place, which the positions keep.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 × 300 whose root is a column holding a list box 200 wide and 100 high, of rows whose content is 20 high; no cache
    ///   extent. The case: (0) a minimum height of 30, measured; (1) a maximum height of 10, measured; (2) a fixed extent of 25 and a
    ///   maximum height of 15; (3) a fixed extent of 25 and a minimum height of 40.
    ///
    /// Steps:
    /// - Mount; read the first two rows' rectangles.
    ///
    /// Expected:
    /// - The first row's height is 30, 10, 15, 40; the second row starts at 30, 10, 25, 25: a measured row's length is its own, and a
    ///   fixed extent keeps the place of each row. Before the decision, a row under a fixed extent was 25 high in both cases.
    /// </remarks>
    /// <param name="form">The case above.</param>
    /// <param name="height">The first row's expected height.</param>
    /// <param name="second">The second row's expected top.</param>
    [Theory]
    [InlineData(0, 30, 30)]
    [InlineData(1, 10, 10)]
    [InlineData(2, 15, 25)]
    [InlineData(3, 40, 25)]
    public void Row_KeepsToItsHeightLimits_AlongTheList(int form, float height, float second) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var made = new Element[2];
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, 10).ToArray());
            scene.Mount(() =>
            {
                Element rows = Box()
                    .Width(200)
                    .Height(100)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static item => item,
                        item =>
                        {
                            Element row = Box(Box().Width(10).Height(20));
                            row = form switch
                            {
                                0 => row.MinHeight(30),
                                1 => row.MaxHeight(10),
                                2 => row.MaxHeight(15),
                                _ => row.MinHeight(40),
                            };
                            if (item.Get() < 2)
                            {
                                made[item.Get()] = row;
                            }

                            return row;
                        },
                        new VirtualListState(),
                        new VirtualOptions { CacheExtent = 0, FixedExtent = form >= 2 ? 25 : null }
                    );
                return Column(rows);
            });

            Assert.Equal((height, second), (scene.Tree.GetRect(made[0].Node).Height, scene.Tree.GetRect(made[1].Node).Y));
        });

    /// <summary>
    /// A tile keeps to its own minimum and maximum in both axes at the start of its place, the margins inside it, as Chrome keeps a
    /// stretched grid item (the pages grid_stretched_item_* of the fixtures).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 × 300 whose root is a column holding a list box 200 wide and 100 high, of tiles in 2 columns 50 long; no cache
    ///   extent. The first tile's case: (0) a maximum of 60 × 30; (1) a minimum of 120 × 80; (2) a minimum width of 80 and a maximum of
    ///   40; (3) a maximum width of 60 and margins of 5 and 10.
    ///
    /// Steps:
    /// - Mount; read the first tile's rectangle.
    ///
    /// Expected:
    /// - Chrome's grid item: (0, 0, 60, 30); (0, 0, 120, 80); (0, 0, 80, 50); (10, 5, 60, 40).
    /// </remarks>
    /// <param name="form">The case above.</param>
    /// <param name="x">The expected left.</param>
    /// <param name="y">The expected top.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <param name="kind">The tile: 0 a box, 1 a row (flex), which kept none of its limits before the decision.</param>
    [Theory]
    [InlineData(0, 0, 0, 60, 30, 0)]
    [InlineData(1, 0, 0, 120, 80, 0)]
    [InlineData(2, 0, 0, 80, 50, 0)]
    [InlineData(3, 10, 5, 60, 40, 0)]
    [InlineData(0, 0, 0, 60, 30, 1)]
    [InlineData(1, 0, 0, 120, 80, 1)]
    [InlineData(2, 0, 0, 80, 50, 1)]
    [InlineData(3, 10, 5, 60, 40, 1)]
    public void Tile_KeepsToItsLimits_AsAGridItem(int form, float x, float y, float width, float height, int kind) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element first = default;
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, 10).ToArray());
            scene.Mount(() =>
            {
                Element tiles = Box()
                    .Width(200)
                    .Height(100)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static item => item,
                        item =>
                        {
                            Element tile = kind == 0 ? Box() : Row(Box().Width(10));
                            if (item.Get() == 0)
                            {
                                tile = form switch
                                {
                                    0 => tile.MaxWidth(60).MaxHeight(30),
                                    1 => tile.MinWidth(120).MinHeight(80),
                                    2 => tile.MinWidth(80).MaxWidth(40),
                                    _ => tile.MaxWidth(60).Margin(10, 5),
                                };
                                first = tile;
                            }

                            return tile;
                        },
                        new VirtualListState(),
                        new VirtualOptions
                        {
                            CacheExtent = 0,
                            Tiles = new TileLayout { Columns = 2, TileExtent = 50 },
                        }
                    );
                return Column(tiles);
            });

            Rect rect = scene.Tree.GetRect(first.Node);
            Assert.Equal((x, y, width, height), (rect.X, rect.Y, rect.Width, rect.Height));
        });

    private static Element WithStyle(Element element, Func<LayoutStyle, LayoutStyle> change)
    {
        UiTree tree = UiTree.Current!;
        tree.SetStyle(element.Node, change(tree.Nodes.GetRef(element.Node).Layout.Style));
        return element;
    }

    private sealed class Scene(float width = 400, float height = 300) : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private ScopeHandle _scope;

        public UiTree Tree { get; } = new();

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; private set; } = null!;

        public Element Root { get; private set; }

        public void Mount(Func<Element> root)
        {
            NodeHandle rootNode = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, rootNode, Target, _atlas, Scheduler, Color.FromRgb(0x808080));
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Root = root();
                    Tree.AppendChild(rootNode, Root.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            Frames.Resize(new Size(width, height), 1);
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }
    }
}
