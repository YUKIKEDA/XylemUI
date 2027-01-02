using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A virtualized list whose items are tiles (VirtualOptions.Tiles, design §3.4, "タイルの格子"). The grid is a box at the window's top
// left, 200 wide and 300 high unless a test says otherwise, that scrolls down; each tile is an empty box, each item that takes a line
// a box 30 high. The frames run on a scheduler the test runs.
[Collection(UiThreadGroup.Name)]
public sealed class TileGridTests(UiThreadFixture ui)
{
    /// <summary>
    /// A grid of a fixed number of tiles puts item i at place i % n of line i / n, stretches the tiles to fill the line with the
    /// space across between them, and gives them the length along it was given, with the space along between the lines (design §3.4,
    /// "置き場所", "タイルの長さ", "間隔").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 4 tiles a line, 50 long, 10 between the lines and 8 between the tiles.
    ///
    /// Steps:
    /// - Read the boxes of items 0, 5, and 11.
    ///
    /// Expected:
    /// - The tiles are (200 − 24) / 4 = 44 wide: item 0 at (0, 0), item 5 at (52, 60), item 11 at (156, 120), each 44 by 50.
    /// </remarks>
    [Fact]
    public void Columns_PlaceTheItems_AndStretchTheTiles() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(
                new TileLayout
                {
                    Columns = 4,
                    TileExtent = 50,
                    MainSpacing = 10,
                    CrossSpacing = 8,
                }
            );

            Assert.Equal(new Rect(0, 0, 44, 50), grid.RowBox(0));
            Assert.Equal(new Rect(52, 60, 44, 50), grid.RowBox(5));
            Assert.Equal(new Rect(156, 120, 44, 50), grid.RowBox(11));
        });

    /// <summary>
    /// A grid counted from the least length of a tile holds floor((W + s) / (m + s)) tiles a line, at most MaxColumns, and
    /// stretches them (design §3.4, "段の中の数").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tiles at least 60 across and 40 along, 10 between the tiles; one grid without a bound and one with a bound of 2.
    ///
    /// Steps:
    /// - Read the number of tiles in a line and the box of item 4 in each.
    ///
    /// Expected:
    /// - Without the bound, 3 tiles of 60: item 4 at (70, 40). With it, 2 tiles of 95: item 4 at (0, 80).
    /// </remarks>
    [Fact]
    public void MinTileExtent_CountsTheTilesOfALine() =>
        ui.Invoke(() =>
        {
            var layout = new TileLayout
            {
                MinTileExtent = 60,
                TileExtent = 40,
                CrossSpacing = 10,
            };
            using var free = new Grid(layout);
            using var bound = new Grid(layout with { MaxColumns = 2 });

            Assert.Equal(3, free.Lines.Columns);
            Assert.Equal(new Rect(70, 40, 60, 40), free.RowBox(4));
            Assert.Equal(2, bound.Lines.Columns);
            Assert.Equal(new Rect(0, 80, 95, 40), bound.RowBox(4));
        });

    /// <summary>
    /// Tiles that keep their length place a line's tiles by each value of the justification, and a last line with fewer tiles keeps
    /// the places of the other lines' tiles (design §3.4, "交差軸の余り", PR #1505's proposal 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 5 items; tiles of 50 across and 20 along that keep their length, 10 between them: 3 tiles a line, which take 170 of the 200
    ///   and leave 30.
    ///
    /// Steps:
    /// - Read the left of items 0 to 4.
    ///
    /// Expected:
    /// - The places of the table for items 0 to 2, and the places of items 0 and 1 for items 3 and 4 on the second line.
    /// </remarks>
    /// <param name="justify">The justification.</param>
    /// <param name="first">The first tile's left.</param>
    /// <param name="second">The second's.</param>
    /// <param name="third">The third's.</param>
    [Theory]
    [InlineData(TileJustify.Start, 0f, 60f, 120f)]
    [InlineData(TileJustify.Center, 15f, 75f, 135f)]
    [InlineData(TileJustify.End, 30f, 90f, 150f)]
    [InlineData(TileJustify.SpaceAround, 5f, 75f, 145f)]
    [InlineData(TileJustify.SpaceBetween, 0f, 75f, 150f)]
    [InlineData(TileJustify.SpaceEvenly, 7.5f, 75f, 142.5f)]
    public void StretchNone_JustifiesTheLines(TileJustify justify, float first, float second, float third) =>
        ui.Invoke(() =>
        {
            var layout = new TileLayout
            {
                MinTileExtent = 50,
                TileExtent = 20,
                CrossSpacing = 10,
                Stretch = TileStretch.None,
                Justify = justify,
            };
            using var grid = new Grid(layout, count: 5);

            Assert.Equal(new Rect(first, 0, 50, 20), grid.RowBox(0));
            Assert.Equal(second, grid.RowBox(1).X);
            Assert.Equal(third, grid.RowBox(2).X);
            Assert.Equal(new Rect(first, 20, 50, 20), grid.RowBox(3));
            Assert.Equal(second, grid.RowBox(4).X);
        });

    /// <summary>
    /// A ratio gives the length along from the length across (design §3.4, "タイルの長さ", Flutter's childAspectRatio).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 4 tiles a line with a ratio of 2.
    ///
    /// Steps:
    /// - Read the box of item 4.
    ///
    /// Expected:
    /// - The tiles are 50 across and 25 along: item 4 at (0, 25).
    /// </remarks>
    [Fact]
    public void AspectRatio_GivesTheLengthAlong() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { Columns = 4, AspectRatio = 2 });

            Assert.Equal(new Rect(0, 25, 50, 25), grid.RowBox(4));
        });

    /// <summary>
    /// An item that takes a line ends the line before it with fewer tiles, is as long across as the content box, is measured along,
    /// and starts the next line after it; the index API counts items (design §3.4, "段を占める項目", "番号の API").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 items, 3 tiles of 40 a line; item 4 takes a line and is 20 high.
    ///
    /// Steps:
    /// - Read boxes, positions, items at positions, lines, and places.
    ///
    /// Expected:
    /// - Line 0 holds 0 to 2, line 1 item 3 alone at 40; item 4 at (0, 80), 200 by 20; item 5 at (0, 100), item 7 at (133.33, 100),
    ///   item 8 at (0, 140). PositionOf(8) is 140 and of 10 is 180; IndexAt(79) is 3, IndexAt(85) 4, IndexAt(105) 5. Item 4's place
    ///   is -1, item 3's line is 3 alone, item 9's is 8 and 9.
    /// </remarks>
    [Fact]
    public void FullLine_TakesALine() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(
                new TileLayout
                {
                    Columns = 3,
                    TileExtent = 40,
                    FullLine = static i => i == 4,
                },
                count: 10
            );

            Assert.Equal(new Rect(0, 40, 200 / 3f, 40), grid.RowBox(3));
            Assert.Equal(new Rect(0, 80, 200, 20), grid.RowBox(4));
            Assert.Equal(new Rect(0, 100, 200 / 3f, 40), grid.RowBox(5));
            Assert.Equal(400 / 3f, grid.RowBox(7).X, 0.01f);
            Assert.Equal(140, grid.RowBox(8).Y);
            Assert.Equal(140, grid.State.PositionOf(8));
            Assert.Equal(180, grid.State.PositionOf(10));
            Assert.Equal(3, grid.State.IndexAt(79));
            Assert.Equal(4, grid.State.IndexAt(85));
            Assert.Equal(5, grid.State.IndexAt(105));
            Assert.Equal(-1, grid.Lines.ColumnOf(4));
            Assert.Equal(new IndexRange(3, 4), grid.Lines.LineOf(3));
            Assert.Equal(new IndexRange(8, 10), grid.Lines.LineOf(9));
        });

    /// <summary>
    /// A grid that scrolls to the right puts the tiles of a line from the top down and the lines from left to right (design §3.4,
    /// "向き").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 300 wide and 200 high that scrolls along x; 4 tiles of 60 a line.
    ///
    /// Steps:
    /// - Read the box of item 5.
    ///
    /// Expected:
    /// - The tiles are 60 wide and 50 high: item 5 at (60, 50).
    /// </remarks>
    [Fact]
    public void Horizontal_PutsTheTilesDownAndTheLinesRight() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { Columns = 4, TileExtent = 60 }, width: 300, height: 200, horizontal: true);

            Assert.Equal(new Rect(60, 50, 60, 50), grid.RowBox(5));
        });

    /// <summary>
    /// The index API of the list's state counts items: PositionOf gives the start of the item's line, IndexAt the first item of the
    /// line at a position, VisibleRange runs from the first line's first item to the last line's last, and ScrollToIndex aligns the
    /// item's line (design §3.4, "番号の API", P9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,000 items, 4 tiles of 50 a line, a box 100 high with no cache extent.
    ///
    /// Steps:
    /// - Read PositionOf(9), PositionOf(1,000), IndexAt(120), IndexAt(−5), IndexAt(1,000,000); scroll to 120 and read the range; move
    ///   to item 41 at the top, the center, and the bottom; move to it again by the nearest while it shows.
    ///
    /// Expected:
    /// - 100, 12,500, 8, 0, 996; the range 8 to 20; the positions 500, 475, 450, and 450 again.
    /// </remarks>
    [Fact]
    public void IndexApi_CountsItems() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { Columns = 4, TileExtent = 50 }, count: 1_000, height: 100, cache: 0);

            float ninth = grid.State.PositionOf(9);
            float end = grid.State.PositionOf(1_000);
            int[] at = [grid.State.IndexAt(120), grid.State.IndexAt(-5), grid.State.IndexAt(1_000_000)];
            grid.ScrollTo(120);
            IndexRange shown = grid.State.VisibleRange.Get();
            float[] moved = new float[4];
            ScrollAlign[] aligns = [ScrollAlign.Top, ScrollAlign.Center, ScrollAlign.Bottom, ScrollAlign.Nearest];
            for (int i = 0; i < aligns.Length; i++)
            {
                grid.State.ScrollToIndex(41, aligns[i]);
                grid.Frames(1);
                moved[i] = grid.Offset;
            }

            Assert.Equal(100, ninth);
            Assert.Equal(12_500, end);
            Assert.Equal([8, 0, 996], at);
            Assert.Equal(new IndexRange(8, 20), shown);
            Assert.Equal([500f, 475f, 450f, 450f], moved);
        });

    /// <summary>
    /// FocusIndex makes the row of an item at once, focuses it, and scrolls its line into view (design §3.4, "番号の API").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,000 items whose tiles take the focus, 4 tiles of 50 a line, a box 100 high with no cache extent, at 0.
    ///
    /// Steps:
    /// - Focus item 77; run a frame.
    ///
    /// Expected:
    /// - The focus is on item 77's tile; the position is 900, which puts line 19 at the bottom.
    /// </remarks>
    [Fact]
    public void FocusIndex_FocusesTheItemsTile() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { Columns = 4, TileExtent = 50 }, count: 1_000, height: 100, cache: 0, focusable: true);

            bool focused = grid.State.FocusIndex(77);
            grid.Frames(1);

            Assert.True(focused);
            Assert.Equal(grid.Rows[77], grid.Tree.MainWindow.Focus.Focused);
            Assert.Equal(900, grid.Offset);
        });

    /// <summary>
    /// The grid makes the lines in view and in the cache extent before and after it, whole, and no more, whatever the number of items
    /// (design §3.4, "作る範囲").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 5 tiles of 20 a line, a box 100 high, a cache extent of 40; 1,000, 10,000, and 100,000 items.
    ///
    /// Steps:
    /// - Scroll each to 1,000 and count the rows made.
    ///
    /// Expected:
    /// - Lines 48 to 57 (from 960 to 1,140), 50 rows, the first item 240 and the last 289, in each.
    /// </remarks>
    [Fact]
    public void Range_MakesTheLinesInViewAndInTheCache() =>
        ui.Invoke(() =>
        {
            int[] counts = [1_000, 10_000, 100_000];
            foreach (int count in counts)
            {
                using var grid = new Grid(new TileLayout { Columns = 5, TileExtent = 20 }, count: count, height: 100, cache: 40);
                grid.ScrollTo(1_000);

                Assert.Equal((240, 289, 50), grid.Made());
            }
        });

    /// <summary>
    /// A resize that changes the number of tiles in a line keeps the tiles made, their nodes and their scopes, places them again, and
    /// keeps the anchor item's line where it was in the viewport (design §3.4, "段の中の数が変わるリサイズ", P10, PR #1505's proposal 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,000 items, tiles of at least 50 across and 50 along, a box 200 wide (4 a line) and 200 high, no cache extent; scrolled to
    ///   1,010, which shows item 80's line 10 above the top.
    ///
    /// Steps:
    /// - Note the rows of items 80 to 99; make the box 300 wide (6 a line).
    ///
    /// Expected:
    /// - Items 80 to 99 keep their nodes and none was disposed; item 80's line starts at 650 and its box is still 10 above the top,
    ///   at x 100; the position is 660; the rows made are 78 to 107.
    /// </remarks>
    [Fact]
    public void Resize_ChangingTheColumns_KeepsTheTiles() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { MinTileExtent = 50, TileExtent = 50 }, count: 1_000, height: 200, cache: 0);
            grid.ScrollTo(1_010);
            float before = grid.RowBox(80).Y;
            NodeHandle[] nodes = new NodeHandle[20];
            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i] = grid.Rows[80 + i];
            }

            grid.Width(300);

            Assert.Equal(-10, before);
            for (int i = 0; i < nodes.Length; i++)
            {
                Assert.Equal(nodes[i], grid.Rows[80 + i]);
                Assert.DoesNotContain(80 + i, grid.Disposed);
            }

            Assert.Equal(6, grid.Lines.Columns);
            Assert.Equal(650, grid.State.PositionOf(80));
            Assert.Equal(new Rect(100, -10, 50, 50), grid.RowBox(80));
            Assert.Equal(660, grid.Offset);
            Assert.Equal((78, 107, 30), grid.Made());
        });

    /// <summary>
    /// After random splices of a list signal, the grid places its items as a grid given the same items as a whole list does, items
    /// that take a line included (design §3.4, "置き場所", "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two grids of 3 tiles of 20 a line, a box 300 high: one of a list signal and one of a signal of a list, with the same 2,000
    ///   items; an item divisible by 7 takes a line, 15 to 25 high by its value.
    ///
    /// Steps:
    /// - 60 random splices of 1 to 300 items, each with new items, and each time the same items set on the other; scroll both to a
    ///   random position; run a frame.
    ///
    /// Expected:
    /// - After each, both give the same position for every index, the same range shown, and the same boxes for the rows that show.
    /// </remarks>
    [Fact]
    public void ListSignalSplices_PlaceAsAWholeList() =>
        ui.Invoke(() =>
        {
            var random = new Random(1503);
            var values = Enumerable.Range(0, 2_000).ToList();
            int next = 2_000;
            ListSignal<int, int> list = Signal.CreateList<int, int>(values.ToArray(), static i => i);
            var layout = new TileLayout
            {
                Columns = 3,
                TileExtent = 20,
                FullLine = i => list[i] % 7 == 0,
            };
            using var spliced = new Grid(layout, list: list);
            using var whole = new Grid(layout with { FullLine = i => values[i] % 7 == 0 }, values: values.ToArray());
            for (int step = 0; step < 60; step++)
            {
                int start = random.Next(values.Count + 1);
                int removed = Math.Min(random.Next(0, 300), values.Count - start);
                int[] added = new int[random.Next(0, 300)];
                for (int i = 0; i < added.Length; i++)
                {
                    added[i] = next++;
                }

                values.RemoveRange(start, removed);
                values.InsertRange(start, added);
                list.Splice(start, removed, added);
                whole.Items.Set(values.ToArray());
                float to = random.Next(0, 20_000);
                spliced.ScrollTo(to);
                whole.ScrollTo(to);
                spliced.Settle();
                whole.Settle();

                for (int i = 0; i <= values.Count; i += 7)
                {
                    Assert.Equal(whole.State.PositionOf(i), spliced.State.PositionOf(i));
                }

                IndexRange shown = whole.State.VisibleRange.Get();
                Assert.Equal(shown, spliced.State.VisibleRange.Get());
                for (int i = shown.Start; i < shown.End; i++)
                {
                    Assert.True(whole.Rows.ContainsKey(values[i]), $"whole {step} {i} {shown} {whole.Made()} {whole.Offset}");
                    Assert.True(spliced.Rows.ContainsKey(values[i]), $"spliced {step} {i} {shown} {spliced.Made()} {spliced.Offset}");
                    Assert.Equal(whole.RowBox(values[i]) with { Y = 0 }, spliced.RowBox(values[i]) with { Y = 0 });
                    Assert.Equal(whole.RowBox(values[i]).Y - whole.Top, spliced.RowBox(values[i]).Y - spliced.Top);
                }
            }
        });

    /// <summary>
    /// A list that is not a grid, after random changes of its items and a scroll, makes every row it shows: an offset past the new
    /// scroll range, which the clamp writes again unchanged and so asks for no frame, still makes the rows of the range the anchor
    /// moves to (design §3.4; the fix in <c>VirtualBlock.NotePosition</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two lists in a box 300 high, of rows 15 to 25 high by their value: one of a list signal and one of a signal of a list, with
    ///   the same 2,000 items.
    ///
    /// Steps:
    /// - 60 random splices of 1 to 300 items, each with new items, and each time the same items set on the other; scroll both to a
    ///   random position up to 40,000; run a frame.
    ///
    /// Expected:
    /// - After each, both show the same range, and both have made every row of it.
    /// </remarks>
    [Fact]
    public void ListSplices_PastTheScrollRange_MakeTheRowsShown() =>
        ui.Invoke(() =>
        {
            var random = new Random(1503);
            var values = Enumerable.Range(0, 2_000).ToList();
            int next = 2_000;
            ListSignal<int, int> list = Signal.CreateList<int, int>(values.ToArray(), static i => i);
            using var spliced = new Grid(null, list: list);
            using var whole = new Grid(null, values: values.ToArray());
            for (int step = 0; step < 60; step++)
            {
                int start = random.Next(values.Count + 1);
                int removed = Math.Min(random.Next(0, 300), values.Count - start);
                int[] added = new int[random.Next(0, 300)];
                for (int i = 0; i < added.Length; i++)
                {
                    added[i] = next++;
                }

                values.RemoveRange(start, removed);
                values.InsertRange(start, added);
                list.Splice(start, removed, added);
                whole.Items.Set(values.ToArray());
                float to = random.Next(0, 40_000);
                spliced.ScrollTo(to);
                whole.ScrollTo(to);
                spliced.Settle();
                whole.Settle();

                IndexRange shown = whole.State.VisibleRange.Get();
                Assert.Equal(shown, spliced.State.VisibleRange.Get());
                for (int i = shown.Start; i < shown.End; i++)
                {
                    Assert.True(whole.Rows.ContainsKey(values[i]), $"whole {step} {i} {shown} {whole.Made()} {whole.Offset}");
                    Assert.True(spliced.Rows.ContainsKey(values[i]), $"spliced {step} {i} {shown} {spliced.Made()} {spliced.Offset}");
                }
            }
        });

    /// <summary>
    /// The internal API of a grid view gives the rectangle of an item it has not made, in the coordinates the rows are laid out in,
    /// and the same rectangle for an item it has made as its box (design §3.4, "番号の API", PR #1505's proposal 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,000 items, 4 tiles of 50 a line with 6 between the tiles, a box with a padding of 5, 100 high with no cache extent; scrolled
    ///   to 30.
    ///
    /// Steps:
    /// - Read the rectangle of item 501, not made, and of item 1, made, and item 1's box in the window.
    ///
    /// Expected:
    /// - The tiles are (190 − 18) / 4 = 43 across. Item 501: (5 + 49, 5 + 125 × 50) = (54, 6,255), 43 by 50, and the rows made end
    ///   before it. Item 1's rectangle less the position is its box.
    /// </remarks>
    [Fact]
    public void RectOf_GivesAnItemsRectangle() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(
                new TileLayout
                {
                    Columns = 4,
                    TileExtent = 50,
                    CrossSpacing = 6,
                },
                count: 1_000,
                height: 100,
                cache: 0,
                padding: 5
            );
            grid.ScrollTo(30);

            Assert.True(grid.Made().Last < 501);
            Assert.Equal(new Rect(54, 6_255, 43, 50), grid.Lines.RectOf(501, horizontal: false));
            Rect one = grid.Lines.RectOf(1, horizontal: false);
            Assert.Equal(one with { Y = one.Y - 30 }, grid.RowBox(1));
        });

    /// <summary>
    /// A row that stays at the start works in a grid: an item that takes a line and is the parent of the tiles after it stays at the
    /// top while they scroll under it (design §3.4, "段を占める項目", StickyParent).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100 items, 4 tiles of 40 a line; items 0 and 41 take a line, and each tile's parent is the one of them before it.
    ///
    /// Steps:
    /// - Scroll to 200.
    ///
    /// Expected:
    /// - One row stays at the start, item 0, at the top of the viewport.
    /// </remarks>
    [Fact]
    public void StickyParent_KeepsAHeaderAtTheTop() =>
        ui.Invoke(() =>
        {
            var layout = new TileLayout
            {
                Columns = 4,
                TileExtent = 40,
                FullLine = static i => i is 0 or 41,
            };
            using var grid = new Grid(
                layout,
                count: 100,
                options: new VirtualOptions
                {
                    StickyParent = static i =>
                        i is 0 or 41 ? -1
                        : i < 41 ? 0
                        : 41,
                }
            );
            grid.ScrollTo(200);

            Assert.Equal(1, grid.Host.StickyCount);
            NodeHandle stuck = grid.Host.StickyRow(0, out float shift);
            Assert.Equal(grid.Rows[0], stuck);
            Assert.Equal(200, shift);
        });

    /// <summary>
    /// Tab past the rows made makes, at once, the tiles after the last one, up to one cache extent's length of lines (design §3.4,
    /// "キー", "キーボードでの移動").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,000 items, 4 tiles of 50 a line, a box 100 high with a cache extent of 100: rows 0 to 19 made.
    ///
    /// Steps:
    /// - Ask the list to make the rows after item 19.
    ///
    /// Expected:
    /// - It made rows: items 20 to 27, two lines, the one 100 after item 19's line ending the walk.
    /// </remarks>
    [Fact]
    public void MaterializeBeyond_MakesTheLinesOfOneCacheExtent() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { Columns = 4, TileExtent = 50 }, count: 1_000, height: 100, cache: 100);
            (int first, int last, _) = grid.Made();

            bool made = grid.Host.MaterializeBeyond(grid.Rows[19], default, backward: false);

            Assert.Equal((0, 19), (first, last));
            Assert.True(made);
            Assert.True(grid.Rows.ContainsKey(27));
            Assert.False(grid.Rows.ContainsKey(28));
        });

    /// <summary>
    /// The options a grid of tiles does not take throw, with the box and with the tiles' options (design §3.4, "受けない組み合わせ",
    /// PR #1505's proposal 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 200 by 300 that scrolls down.
    ///
    /// Steps:
    /// - Make a grid with each case.
    ///
    /// Expected:
    /// - <see cref="ArgumentException"/>.
    /// </remarks>
    /// <param name="name">The case.</param>
    [Theory]
    [InlineData("loop")]
    [InlineData("fixed")]
    [InlineData("fills")]
    [InlineData("viewport rows")]
    [InlineData("no columns")]
    [InlineData("both columns")]
    [InlineData("no length")]
    [InlineData("both lengths")]
    [InlineData("columns and none")]
    [InlineData("gap before")]
    public void UnacceptedCombinations_Throw(string name) =>
        ui.Invoke(() =>
        {
            var tiles = new TileLayout { Columns = 2, TileExtent = 10 };
            (VirtualOptions options, bool gap) = name switch
            {
                "loop" => (new VirtualOptions { Tiles = tiles, Loop = true }, false),
                "fixed" => (new VirtualOptions { Tiles = tiles, FixedExtent = 10 }, false),
                "fills" => (new VirtualOptions { Tiles = tiles, FillsViewport = true }, false),
                "viewport rows" => (new VirtualOptions { Tiles = tiles, ViewportRows = 3 }, false),
                "no columns" => (new VirtualOptions { Tiles = tiles with { Columns = null } }, false),
                "both columns" => (new VirtualOptions { Tiles = tiles with { MinTileExtent = 10 } }, false),
                "no length" => (new VirtualOptions { Tiles = tiles with { TileExtent = null } }, false),
                "both lengths" => (new VirtualOptions { Tiles = tiles with { AspectRatio = 1 } }, false),
                "columns and none" => (new VirtualOptions { Tiles = tiles with { Stretch = TileStretch.None } }, false),
                _ => (new VirtualOptions { Tiles = tiles }, true),
            };

            Assert.Throws<ArgumentException>(() => Make(options, gap));
        });

    /// <summary>
    /// A gap given to a grid's box after the grid is made throws: the tiles' options give the spaces (design §3.4, "受けない組み合わせ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of tiles.
    ///
    /// Steps:
    /// - Give its box a gap of 4, then one of 0.
    ///
    /// Expected:
    /// - Both throw <see cref="ArgumentException"/>.
    /// </remarks>
    [Fact]
    public void GapAfterTheGrid_Throws() =>
        ui.Invoke(() =>
        {
            using var grid = new Grid(new TileLayout { Columns = 2, TileExtent = 10 });

            Assert.Throws<ArgumentException>(() => grid.Element.Gap(4));
            Assert.Throws<ArgumentException>(() => grid.Element.Gap(0));
        });

    /// <summary>
    /// The columns of a table's rows do not go with a grid of tiles, in either order (design §3.4, "受けない組み合わせ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 200 by 300 that scrolls down.
    ///
    /// Steps:
    /// - Make columns for a state, then a grid with it; make a grid, then columns for its state.
    ///
    /// Expected:
    /// - Both throw <see cref="ArgumentException"/>.
    /// </remarks>
    [Fact]
    public void ColumnsWithAGrid_Throw() =>
        ui.Invoke(() =>
        {
            var options = new VirtualOptions
            {
                Tiles = new TileLayout { Columns = 2, TileExtent = 10 },
            };
            var tree = new UiTree();
            UiWindow.Current = tree.MainWindow;
            try
            {
                ScopeHandle scope = Scope.Create(() =>
                {
                    var before = new VirtualListState();
                    _ = new VirtualColumns(before);
                    Assert.Throws<ArgumentException>(() =>
                        GridBox().VirtualFor(Signal.Create<IReadOnlyList<int>>([1]), static i => i, static _ => Box(), before, options)
                    );
                    var after = new VirtualListState();
                    _ = GridBox().VirtualFor(Signal.Create<IReadOnlyList<int>>([1]), static i => i, static _ => Box(), after, options);
                    Assert.Throws<ArgumentException>(() => new VirtualColumns(after));
                });
                Scope.Dispose(scope);
            }
            finally
            {
                UiWindow.Current = null;
            }
        });

    /// <summary>
    /// A scroll whose lines stay the same, with the frame that draws it, allocates nothing, with items that take a line and without
    /// (design §3.4, "割り当て", Issue #1503's acceptance).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10,000 items, 4 tiles of 50 a line, a box 300 high; with headers, each 41st item takes a line. Scrolled to 5,000; warmed up.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: scroll 4 down or up by the iteration's number,
    ///   and run the frame.
    ///
    /// Expected:
    /// - No window allocates; the rows made stay the same.
    /// </remarks>
    /// <param name="headers">Whether items take a line.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SteadyState_ScrollKeepingTheLines_AllocatesNothing(bool headers) =>
        ui.Invoke(() =>
        {
            var layout = new TileLayout
            {
                Columns = 4,
                TileExtent = 50,
                FullLine = headers ? static i => i % 41 == 0 : null,
            };
            using var grid = new Grid(layout, count: 10_000);
            grid.ScrollTo(5_000);
            void Step(int i) => grid.ScrollTo(i % 2 == 0 ? 5_004 : 5_000);

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            (int, int, int) made = grid.Made();

            PerformanceAssert.DoesNotAllocate(1_000, Step);
            Assert.Equal(made, grid.Made());
        });

    // A grid's box: 200 by 300, scrolling down.
    private static Element GridBox() => Box().Overflow(Overflow.Visible, Overflow.Scroll).Width(200).Height(300);

    private static void Make(VirtualOptions options, bool gap)
    {
        var tree = new UiTree();
        UiWindow.Current = tree.MainWindow;
        try
        {
            ScopeHandle scope = Scope.Create(() =>
            {
                Element box = gap ? Row().Gap(4).Overflow(Overflow.Visible, Overflow.Scroll) : GridBox();
                _ = box.VirtualFor(Signal.Create<IReadOnlyList<int>>([1, 2]), static i => i, static _ => Box(), null, options);
            });
            Scope.Dispose(scope);
        }
        finally
        {
            UiWindow.Current = null;
        }
    }

    private sealed class Grid : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly CountingScheduler _scheduler = new();
        private readonly TestTime _time = new();
        private Element _box;

        // tiles: the grid's layout, or null for a list, whose rows are 15 to 25 high by their value.
        public Grid(
            TileLayout? tiles,
            int count = 100,
            float width = 200,
            float height = 300,
            bool horizontal = false,
            float cache = 250,
            bool focusable = false,
            float padding = 0,
            VirtualOptions? options = null,
            ListSignal<int, int>? list = null,
            int[]? values = null
        )
        {
            _root = Tree.CreateNode(new LayoutStyle());
            FrameRunner = new WindowFrames(Tree, _root, new CountingTarget(), _atlas, _scheduler, Color.FromRgb(0x808080), time: _time);
            Items = Signal.Create<IReadOnlyList<int>>(values ?? Enumerable.Range(0, count).ToArray());
            VirtualOptions given = (options ?? new VirtualOptions()) with { Tiles = tiles, CacheExtent = cache };
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = (horizontal ? Box().Overflow(Overflow.Scroll, Overflow.Visible) : Box().Overflow(Overflow.Visible, Overflow.Scroll))
                        .Width(width)
                        .Height(height)
                        .Padding(padding);
                    Func<IReadOnlySignal<int>, Element> render = item =>
                    {
                        int value = item.Get();
                        int index = value;
                        bool full =
                            tiles?.FullLine is { } fullLine
                            && fullLine(list is null ? Array.IndexOf((int[])Items.Peek(), value) : list.IndexOf(value));
                        Element row = full || tiles is null ? Box().Height(15 + ((value % 3) * 5)) : Box();
                        if (focusable)
                        {
                            row = row.Focusable();
                        }

                        NodeHandle node = row.Node;
                        Rows[index] = node;
                        Scope.OnCleanup(() =>
                        {
                            Disposed.Add(index);
                            if (Rows.TryGetValue(index, out NodeHandle held) && held == node)
                            {
                                _ = Rows.Remove(index);
                            }
                        });
                        return row;
                    };
                    _box = list is null ? box.VirtualFor(Items, static i => i, render, State, given) : box.VirtualFor(list, render, State, given);
                    Tree.AppendChild(_root, Column(_box).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            FrameRunner.Resize(new Size(400, 700), 1);
            Frames(2);
        }

        public UiTree Tree { get; } = new();

        public VirtualListState State { get; } = new();

        public Signal<IReadOnlyList<int>> Items { get; }

        public WindowFrames FrameRunner { get; }

        public Dictionary<int, NodeHandle> Rows { get; } = [];

        public HashSet<int> Disposed { get; } = [];

        public Element Element => _box;

        public IVirtualHost Host => State.Host!;

        public TileLines Lines => Host.Tiles!;

        public float Offset => State.Scroll.OffsetValue.Y + State.Scroll.OffsetValue.X;

        // The box's top in the window.
        public float Top => FrameRunner.WindowBox(_box.Node).Y;

        public Rect RowBox(int value) => FrameRunner.WindowBox(Rows[value]);

        // The rows made: the first index, the last, and their number.
        public (int First, int Last, int Count) Made()
        {
            int first = int.MaxValue;
            int last = -1;
            int made = 0;
            for (NodeHandle child = Tree.Nodes.GetRef(_box.Node).FirstChild; !child.IsNone; child = Tree.Nodes.GetRef(child).NextSibling)
            {
                if (Host.IndexOf(child, out int index))
                {
                    first = Math.Min(first, index);
                    last = Math.Max(last, index);
                    made++;
                }
            }

            return (first, last, made);
        }

        public void ScrollTo(float position)
        {
            State.Scroll.ScrollTo(new Vector2(0, position));
            Frames(1);
        }

        // Runs frames while one is asked for, at most 10.
        public void Settle()
        {
            for (int i = 0; i < 10 && _scheduler.Pending; i++)
            {
                Frames(1);
            }
        }

        public void Width(float width)
        {
            _ = _box.Width(width);
            Frames(1);
        }

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
                _scheduler.Run();
            }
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
