using System.Numerics;
using Counter;
using Todo;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The pixels of the samples and of a scroll view, drawn on WARP in a headless app with no window (design §12.3, row P02a2), and the
// first goldens: the counter and the todo list.
public sealed class HeadlessPixelTests
{
    private static readonly Color White = Color.FromRgb(0xFFFFFF);

    // The colors of the tiles of a grid, by the index modulo 3.
    private static readonly Color[] TileColors = [Color.FromRgb(0xCC3333), Color.FromRgb(0x33AA33), Color.FromRgb(0x3366CC)];

    /// <summary>
    /// The pixel at the center of the counter's button is the background the sample gives it, and the counter matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The counter in a headless app of 320 x 200 on WARP.
    ///
    /// Steps:
    /// - Read the pixel at the center of the button (the parent of the text "+1"); compare the frame with "counter.png".
    ///
    /// Expected:
    /// - The pixel is <c>CounterApp.ButtonBackground</c>; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Counter_ButtonCenterIsItsBackground_AndMatchesItsGolden()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(CounterApp.Counter, Options(320, 200));
        NodeHandle button = app.Tree.Nodes.GetRef(app.Find("+1").Node).Parent;

        Assert.Equal(CounterApp.ButtonBackground, Pixel(app, app.CenterOf(new Element(app.Tree, button))));
        await app.MatchesGoldenAsync("counter.png");
    }

    /// <summary>
    /// With ten items, the list clips the one below its bottom; scrolled to 64, the second item keeps its y and the clipped one shows
    /// in the buttons' color; the scrolled list matches its golden (MoonBit's V3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The todo list in a headless app of 420 x 360 on WARP.
    ///
    /// Steps:
    /// - Click the field; three times, type "Item n" in it and click Add; read the heading. Add seven items more the same way. Read
    ///   the second item's y, and the pixel of the first item below the list's bottom, 3 logical pixels into its button (away from
    ///   its text). Scroll the list to 64; pump; read them again; compare the frame with "todo-scrolled.png".
    ///
    /// Expected:
    /// - "todos: 3" after three items. Before the scroll the pixel is not the buttons' color; after it, the list's position is 64,
    ///   the second item's y is the same, the pixel is <c>TodoApp.ButtonBackground</c>, and the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Todo_ScrolledListShowsTheClippedRow_AndMatchesItsGolden()
    {
        var model = new TodoModel();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TodoApp.Todo(model), Options(420, 360));
        Element add = app.Find("Add");
        app.Pointer.Click(app.Find(TodoApp.Placeholder));
        void AddItem(int number)
        {
            app.Keyboard.Type($"Item {number}");
            app.Pointer.Click(add);
            _ = app.PumpAndSettle();
        }

        for (int i = 1; i <= 3; i++)
        {
            AddItem(i);
        }

        _ = app.Find("todos: 3");
        for (int i = 4; i <= 10; i++)
        {
            AddItem(i);
        }

        UiTree tree = app.Tree;
        List<NodeHandle> rows = Rows(app);
        float y = tree.GetRect(rows[1]).Y;
        NodeHandle hidden = rows.First(row => tree.GetRect(row).Y > TodoApp.ListHeight);
        NodeHandle button = tree.Nodes.GetRef(hidden).FirstChild;
        Color clipped = Pixel(app, InButton(app, button));
        NodeHandle list = tree.Nodes.GetRef(rows[0]).Parent;
        tree.ScrollStateOf(list)!.ScrollTo(new Vector2(0, 64));
        _ = app.PumpAndSettle();

        Assert.Equal(64, tree.ScrollOffsetOf(list).Y);
        Assert.Equal(y, tree.GetRect(rows[1]).Y);
        Assert.NotEqual(TodoApp.ButtonBackground, clipped);
        Assert.Equal(TodoApp.ButtonBackground, Pixel(app, InButton(app, button)));
        await app.MatchesGoldenAsync("todo-scrolled.png");
    }

    /// <summary>
    /// A box below the scroll view's height is clipped, and drawn where the view shows it once it scrolls.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 200 on WARP: a scroll view 100 high holding a column of five boxes 50 high, the first red, the
    ///   fourth blue, the others gray; the window behind is white.
    ///
    /// Steps:
    /// - Read the pixels at (20, 25) and (20, 175). Scroll to (0, 150); pump; read (20, 25).
    ///
    /// Expected:
    /// - Red at (20, 25) and white at (20, 175), where the fourth box would be without the clip; blue at (20, 25) after the scroll.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollView_ClippedBoxIsDrawnOnceScrolledIntoView()
    {
        Color first = Color.FromRgb(0xCC3333);
        Color below = Color.FromRgb(0x3366CC);
        var state = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var boxes = new Element[5];
                for (int i = 0; i < 5; i++)
                {
                    boxes[i] = Box()
                        .Height(50)
                        .Background(
                            new Paint(
                                i == 0 ? first
                                : i == 3 ? below
                                : Color.FromRgb(0x808080)
                            )
                        );
                }

                return Column(ScrollView(Column(boxes), state).Height(100));
            },
            Options(200, 200)
        );

        Assert.Equal(first, Pixel(app, (20, 25)));
        Assert.Equal(White, Pixel(app, (20, 175)));
        state.ScrollTo(new Vector2(0, 150));
        _ = app.PumpAndSettle();
        Assert.Equal(below, Pixel(app, (20, 25)));
    }

    /// <summary>
    /// A virtualized list draws the rows in its viewport alone, and a row scrolled into view shows where the viewport shows it; the
    /// rows of the cache extent are made and laid out, and not drawn (design §3.4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 200 on WARP: a box 100 high that scrolls vertically, holding a list of 1,000 rows 50 high, the even
    ///   red and the odd blue, each with a draw function that records its index.
    ///
    /// Steps:
    /// - Read the pixels at (20, 25) and (20, 75) and the rows drawn. Scroll to (0, 5,050); pump; read (20, 25) and the rows drawn
    ///   since.
    ///
    /// Expected:
    /// - Red, then blue, with rows 0 and 1 drawn of the 8 made (the cache's 5 after them included); after the scroll, blue at
    ///   (20, 25) (row 101), with rows 101 and 102 drawn.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualList_DrawsTheRowsInView_AndAScrolledRowShows()
    {
        Color even = Color.FromRgb(0xCC3333);
        Color odd = Color.FromRgb(0x3366CC);
        var state = new VirtualListState();
        var drawn = new SortedSet<int>();
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Box()
                        .Height(100)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(
                            items,
                            static i => i,
                            item =>
                            {
                                int i = item.Get();
                                return Box().Height(50).Background(new Paint(i % 2 == 0 ? even : odd)).Draw((_, _) => drawn.Add(i));
                            },
                            state
                        )
                ),
            Options(200, 200)
        );

        (Color, Color, string) top = (Pixel(app, (20, 25)), Pixel(app, (20, 75)), string.Join(',', drawn));
        int made = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(app.RootNode).FirstChild).FirstChild).FirstChild
            is { IsNone: false } first
            ? CountSiblings(app, first)
            : 0;
        drawn.Clear();
        state.Scroll.ScrollTo(new Vector2(0, 5_050));
        _ = app.PumpAndSettle();
        (Color, string) scrolled = (Pixel(app, (20, 25)), string.Join(',', drawn));

        Assert.Equal((even, odd, "0,1"), top);
        Assert.Equal(8, made);
        Assert.Equal((odd, "101,102"), scrolled);
    }

    /// <summary>
    /// A grid of tiles draws each tile in its line and column, along the scroll axis whichever it is, and a far line scrolled into
    /// view shows its tiles where the viewport shows them (design §3.4, "タイルの格子").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 200 on WARP. A box of 200 x 100 that scrolls vertically, or of 100 x 200 that scrolls horizontally,
    ///   holding 1,000 tiles, 4 a line and 50 along, the color of each the index modulo 3 (red, green, blue).
    ///
    /// Steps:
    /// - Read the pixels at the centers of items 0, 1, 3, 4, and 6. Scroll to 5,000 along the axis; pump; read the center of item 400.
    ///
    /// Expected:
    /// - Red, green, red, green, red; vertically, item 1 right of item 0 and item 4 below it; horizontally, item 1 below item 0 and
    ///   item 4 right of it. After the scroll, item 400 (line 100) is green at the first tile's place.
    /// </remarks>
    /// <param name="horizontal">Whether the box scrolls horizontally.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TileGrid_DrawsTheTilesInTheirLines_AlongEitherAxis(bool horizontal)
    {
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    (
                        horizontal
                            ? Box().Width(100).Height(200).Overflow(Overflow.Scroll, Overflow.Visible)
                            : Box().Width(200).Height(100).Overflow(Overflow.Visible, Overflow.Scroll)
                    ).VirtualFor(
                        Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]),
                        static i => i,
                        static item => Tile(item.Get()),
                        state,
                        new VirtualOptions
                        {
                            Tiles = new TileLayout { Columns = 4, TileExtent = 50 },
                        }
                    )
                ),
            Options(200, 200)
        );

        // The center of the tile in a line and a column, in the window.
        (int X, int Y) At(int line, int column) => horizontal ? ((line * 50) + 25, (column * 50) + 25) : ((column * 50) + 25, (line * 50) + 25);

        (Color, Color, Color, Color, Color) top = (
            Pixel(app, At(0, 0)),
            Pixel(app, At(0, 1)),
            Pixel(app, At(0, 3)),
            Pixel(app, At(1, 0)),
            Pixel(app, At(1, 2))
        );
        state.Scroll.ScrollTo(horizontal ? new Vector2(5_000, 0) : new Vector2(0, 5_000));
        _ = app.PumpAndSettle();

        Assert.Equal((TileColors[0], TileColors[1], TileColors[0], TileColors[1], TileColors[0]), top);
        Assert.Equal(TileColors[400 % 3], Pixel(app, At(0, 0)));
    }

    /// <summary>
    /// Tiles that keep their length and center their line leave the free space at both ends and the spacing between them
    /// (design §3.4, "交差軸の余り").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 200 on WARP: a box of 200 x 100 that scrolls vertically, holding 10 tiles of 50 x 50 at least 50
    ///   across with 10 between them, that keep their length and are centered: 3 a line, 170 of the 200, the first at 15.
    ///
    /// Steps:
    /// - Read the pixels at x = 5, 20, 70, 100, and 195 on y = 25.
    ///
    /// Expected:
    /// - White (before the line), red (item 0), white (the spacing), green (item 1), white (after the line).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TileGrid_NoneCentered_LeavesTheFreeSpaceAtBothEnds()
    {
        var layout = new TileLayout
        {
            MinTileExtent = 50,
            TileExtent = 50,
            CrossSpacing = 10,
            Stretch = TileStretch.None,
            Justify = TileJustify.Center,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Box()
                        .Width(200)
                        .Height(100)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(
                            Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10)]),
                            static i => i,
                            static item => Tile(item.Get()),
                            null,
                            new VirtualOptions { Tiles = layout }
                        )
                ),
            Options(200, 200)
        );

        Assert.Equal(
            (White, TileColors[0], White, TileColors[1], White),
            (Pixel(app, (5, 25)), Pixel(app, (20, 25)), Pixel(app, (70, 25)), Pixel(app, (100, 25)), Pixel(app, (195, 25)))
        );
    }

    /// <summary>
    /// An item that takes a line draws across the whole box, ends the line before it short, and the tiles after it start a new line
    /// (design §3.4, "段を占める項目").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 200 on WARP: a box of 200 x 200 that scrolls vertically, holding 20 items, 4 tiles of 50 a line;
    ///   each 6th item (0, 6, 12, …) is a header 20 high in gray, and the tiles take the color of their index modulo 3.
    ///
    /// Steps:
    /// - Read the pixels at (100, 10), (25, 45), (25, 95), (125, 95), and (100, 130).
    ///
    /// Expected:
    /// - Gray (header 0 across the box), green (item 1 on the first line), blue (item 5, alone on the second line), white (the
    ///   second line's third place, empty), and gray (header 6, at 120 below the two lines).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TileGrid_FullLineHeader_DrawsAcrossAndEndsTheLine()
    {
        Color gray = Color.FromRgb(0x808080);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Box()
                        .Width(200)
                        .Height(200)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(
                            Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 20)]),
                            static i => i,
                            item =>
                            {
                                int i = item.Get();
                                return i % 6 == 0 ? Box().Height(20).Background(new Paint(gray)) : Tile(i);
                            },
                            null,
                            new VirtualOptions
                            {
                                Tiles = new TileLayout
                                {
                                    Columns = 4,
                                    TileExtent = 50,
                                    FullLine = static i => i % 6 == 0,
                                },
                            }
                        )
                ),
            Options(200, 200)
        );

        Assert.Equal(
            (gray, TileColors[1], TileColors[2], White, gray),
            (Pixel(app, (100, 10)), Pixel(app, (25, 45)), Pixel(app, (25, 95)), Pixel(app, (125, 95)), Pixel(app, (100, 130)))
        );
    }

    /// <summary>
    /// A selection across two text leaves of an area draws its background behind the selected glyphs of each, line by line, and
    /// the selected glyphs in its text color; the frame matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection area around a column of "Selected text" and "across two leaves" in black at 14 px on white, in a headless app
    ///   of 200 x 60 on WARP, with the headless app's selection colors.
    ///
    /// Steps:
    /// - Drag from x = 30 on the first leaf to x = 60 on the second; read the pixel at the start of the first leaf (left of the
    ///   selection) and at its end; compare the frame with "selection-across-leaves.png".
    ///
    /// Expected:
    /// - The pixel left of the selection is white; the one at x = 40 is the selection's background; the frame matches
    ///   the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectionArea_AcrossTwoLeaves_MatchesItsGolden()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Primitives
                    .Primitive.SelectionArea(Column(Elements.Text("Selected text"), Elements.Text("across two leaves")))
                    .Background(White)
                    .Foreground(Color.FromRgb(0x000000)),
            Options(200, 60)
        );
        app.Pointer.Move(30, 10);
        app.Pointer.Down();
        app.Pointer.Move(60, 30);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(White, Pixel(app, (2, 2)));
        Assert.Equal(TextEditingSettings.Default.SelectionBackground, Pixel(app, (40, 2)));
        await app.MatchesGoldenAsync("selection-across-leaves.png");
    }

    /// <summary>
    /// A composition draws each clause's underline as its attribute says, the thick one twice the normal, not cut at the glyphs,
    /// each shortened at its ends so that two clauses side by side show a gap (design §4.7); the frame matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line in black at 14 px on white, in a headless app of 200 x 40 on WARP, with the focus.
    ///
    /// Steps:
    /// - Compose "日本語ab" with "日本" thick and solid, and "語" and "ab" each thin and solid, two clauses that look the same; find
    ///   the row of each underline under the middle of its clause; read the pixels of those rows 3 and 1 pixels left of the end of
    ///   "日本" and of "語"; compare the frame with "ime-composition.png".
    ///
    /// Expected:
    /// - At both ends, the pixel 3 left of the end is dark (the line), the one 1 left of it is lighter (the gap); the frame matches
    ///   the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Composition_ClausesAndTheirGaps_MatchTheirGolden()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(field = Primitives.Primitive.TextField(Signal.Create(string.Empty)).Width(180))
                    .Background(White)
                    .Foreground(Color.FromRgb(0x000000)),
            Options(200, 40) with
            {
                CaretBlink = false,
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(field));
        _ = app.Ime.Compose(
            "日本語ab",
            cursor: 5,
            clauses:
            [
                new(0, 2, DecorationStyle.Solid, Thick: true),
                new(2, 3, DecorationStyle.Solid, Thick: false),
                new(3, 5, DecorationStyle.Solid, Thick: false),
            ]
        );
        _ = app.PumpAndSettle();

        foreach ((int start, int end) in (ReadOnlySpan<(int, int)>)[(0, 2), (2, 3)])
        {
            Rect clause = app.Ime.BoundsOf(start, end)!.Value;
            int right = (int)MathF.Round(clause.X + clause.Width);
            int middle = (int)MathF.Round(clause.X + (clause.Width / 2));
            int row = LowestDark(app, middle, (int)clause.Y, (int)MathF.Ceiling(clause.Y + clause.Height) + 4);

            Assert.True(Darkness(Pixel(app, (right - 3, row))) > 64);
            Assert.True(Darkness(Pixel(app, (right - 1, row))) < Darkness(Pixel(app, (right - 3, row))));
        }

        await app.MatchesGoldenAsync("ime-composition.png");
    }

    // How dark a pixel is, from 0 (white) to 255 (black), by its green channel.
    private static int Darkness(Color color) => 255 - color.G;

    // The lowest row from top to bottom (exclusive) where a column's pixel is dark: the underline under a glyph.
    private static int LowestDark(HeadlessApp app, int x, int top, int bottom)
    {
        int found = -1;
        for (int y = Math.Max(0, top); y < bottom; y++)
        {
            if (Darkness(Pixel(app, (x, y))) > 128)
            {
                found = y;
            }
        }

        Assert.True(found >= 0);
        return found;
    }

    /// <summary>
    /// The point that the startup measurement of the todo list reads (<c>XylemUI.E2E app-startup --at-logical 282,52</c>) is in the
    /// Add button's background, away from its text and its corners, at every scale from 100 % to 200 % (row M1c, Issue #947).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The todo list in a headless app of 420 x 360 on WARP, at the scales 1, 1.25, 1.5, 1.75, and 2.
    ///
    /// Steps:
    /// - At each scale, read the Add button's rectangle, and the pixel at the physical pixel that holds the logical point (282, 52)
    ///   (each coordinate times the scale, rounded down, as the measurement's <c>DisplayWatch.PhysicalPoint</c> does; this project
    ///   does not reference the E2E executable, so the test writes the same rounding).
    ///
    /// Expected:
    /// - The point is at least 4 logical pixels inside the button's left, top, and bottom edges (its corner radius is 4), left of
    ///   its text, and the pixel is <c>TodoApp.ButtonBackground</c> at every scale.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Todo_StartupMarkerPoint_IsInTheAddButtonAtEveryScale()
    {
        const int X = 282;
        const int Y = 52;
        foreach (float scale in new[] { 1, 1.25f, 1.5f, 1.75f, 2 })
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(TodoApp.Todo, Options(420, 360) with { Scale = scale });
            _ = app.PumpAndSettle();
            Element text = app.Find("Add");
            NodeHandle button = app.Tree.Nodes.GetRef(text.Node).Parent;
            Rect box = AbsoluteRect(app.Tree, button);
            Rect label = AbsoluteRect(app.Tree, text.Node);

            Assert.InRange(X, box.X + 4, label.X - 1);
            Assert.InRange(Y, box.Y + 4, box.Y + box.Height - 4);
            Assert.Equal(TodoApp.ButtonBackground, Pixel(app, ((int)(X * scale), (int)(Y * scale))));
        }
    }

    /// <summary>
    /// The todo field's context menu is drawn over the window at the pointer, with its panel's background, and matches its golden
    /// (row P02d, design §7.3, "Checks").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The todo list in a headless app of 420 x 360 on WARP, with "Buy milk" typed in the field and an empty clipboard.
    ///
    /// Steps:
    /// - Click the right button at (100, 60), in the field; read the pixel 4 logical pixels into the panel; compare the frame with
    ///   "todo-menu.png".
    ///
    /// Expected:
    /// - One popup; the pixel is <c>TodoApp.PanelBackground</c>; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Todo_FieldContextMenu_MatchesItsGolden()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Todo.TodoApp.Todo, Options(420, 360));
        app.Pointer.Click(app.Find(TodoApp.Placeholder));
        _ = app.Keyboard.Type("Buy milk");
        _ = app.PumpAndSettle();

        app.Pointer.Click(100, 60, PointerButton.Right);
        _ = app.PumpAndSettle();

        _ = Assert.Single(app.Popups);
        Assert.Equal(TodoApp.PanelBackground, Pixel(app, (104, 62)));
        await app.MatchesGoldenAsync("todo-menu.png");
    }

    /// <summary>
    /// The dialog that asks before an item is removed is drawn over a backdrop that darkens the whole window, and matches its golden
    /// (row P02d, design §7.3, "Checks").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The todo list in a headless app of 420 x 360 on WARP, with the item "Buy milk".
    ///
    /// Steps:
    /// - Move the pointer over the item's remove button, which its row then shows (row G1), and pump; click it; read the pixel at
    ///   (2, 2); compare the frame with "todo-dialog.png".
    ///
    /// Expected:
    /// - One popup; the pixel is the window's white under the half-black backdrop, 127 or 128 in each channel; the frame matches the
    ///   golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Todo_RemoveDialog_MatchesItsGolden()
    {
        var model = new TodoModel();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TodoApp.Todo(model), Options(420, 360));
        _ = model.Add("Buy milk");
        _ = app.PumpAndSettle();

        (int x, int y) = app.CenterOf(app.Find("×"));
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();
        app.Pointer.Click(x, y);
        _ = app.PumpAndSettle();
        Color corner = Pixel(app, (2, 2));

        _ = Assert.Single(app.Popups);
        Assert.InRange(corner.R, 127, 128);
        Assert.Equal((corner.R, corner.R), (corner.G, corner.B));
        await app.MatchesGoldenAsync("todo-dialog.png");
    }

    /// <summary>
    /// A tooltip is drawn over the window 20 px below the pointer, with its content's background, and matches its golden (row
    /// P02d2, design §13.1, "Tooltip").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 240 x 120 on WARP: on white, a 100 x 30 gray box at (10, 10) with a tooltip of the text "Saves the
    ///   file" on a dark background with a padding of 6 by 3.
    ///
    /// Steps:
    /// - Move the pointer to (40, 25); pump 400 ms; read the pixel at (42, 47), inside the tooltip's padding; compare the frame with
    ///   "tooltip.png".
    ///
    /// Expected:
    /// - One popup; the pixel is the tooltip's background; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_BelowThePointer_MatchesItsGolden()
    {
        Color dark = Color.FromRgb(0x2B3245);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        Primitives.Primitive.Tooltip(Box().Width(100).Height(30).Background(Color.FromRgb(0xC0C0C0)), () =>
                            Elements.Text("Saves the file").Padding(6, 3).Background(dark).Foreground(White)
                        )
                    )
                    .Padding(10)
                    .Background(White),
            Options(240, 120)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(40, 25);
        app.Pump(TimeSpan.FromMilliseconds(400));
        app.Pump(TimeSpan.Zero);

        _ = Assert.Single(app.Popups);
        Assert.Equal(dark, Pixel(app, (42, 47)));
        await app.MatchesGoldenAsync("tooltip.png");
    }

    /// <summary>
    /// A menu whose items hold access texts underlines their keys while the window shows the access keys, and matches its golden
    /// (row P02d2, design §13.1, "Access keys").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 140 on WARP with Windows' "underline access keys" setting on: on white, a 120 x 24 gray box at
    ///   (10, 10) with an open menu of "_Open", "_Save as", and "E_xit" in a dark panel.
    ///
    /// Steps:
    /// - Settle; compare the frame with "menu-access-keys.png".
    ///
    /// Expected:
    /// - One popup; the frame matches the golden, with "O", "S", and "x" underlined.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Menu_AccessKeys_MatchesItsGolden()
    {
        Color dark = Color.FromRgb(0x2B3245);
        var open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        Primitives.Primitive.Menu(Box().Width(120).Height(24).Background(Color.FromRgb(0xC0C0C0)), open, () =>
                            Column(
                                    Primitives.Primitive.MenuItem(Primitives.Primitive.AccessText("_Open").Padding(8, 3), () => { }),
                                    Primitives.Primitive.MenuItem(Primitives.Primitive.AccessText("_Save as").Padding(8, 3), () => { }),
                                    Primitives.Primitive.MenuItem(Primitives.Primitive.AccessText("E_xit").Padding(8, 3), () => { })
                                )
                                .Width(120)
                                .Padding(4)
                                .Background(dark)
                                .Foreground(White)
                        )
                    )
                    .Padding(10)
                    .Background(White),
            Options(200, 140) with
            {
                KeyboardCues = true,
            }
        );
        _ = app.PumpAndSettle();

        _ = Assert.Single(app.Popups);
        await app.MatchesGoldenAsync("menu-access-keys.png");
    }

    /// <summary>
    /// An open select draws its list below its box in the panel the app gives, with the focused row's look, and matches its golden
    /// (row P02d2, design §13.1, "Select").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 240 x 160 on WARP: on white, a select of "Apple", "Banana", "Cherry", its value "Banana", 140 wide at
    ///   (10, 10), each option's look its text with a padding of 8 by 4 and a highlight when focused; the box gray, the panel dark
    ///   with a padding of 4.
    ///
    /// Steps:
    /// - Click the box; read the pixel 2 px into the panel; compare the frame with "select-open.png".
    ///
    /// Expected:
    /// - One popup; the pixel is the panel's background; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Select_Open_MatchesItsGolden()
    {
        Color dark = Color.FromRgb(0x2B3245);
        var value = Signal.Create("Banana");
        Element select = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        select = Primitives
                            .Primitive.Select(
                                value,
                                ["Apple", "Banana", "Cherry"],
                                option => Elements.Text(option).Padding(8, 4).Focused(new PaintStyle { Background = Color.FromRgb(0x3F4A66) }),
                                new Primitives.SelectOptions<string> { Panel = list => list.Padding(4).Background(dark).Foreground(White) }
                            )
                            .Width(140)
                            .Background(Color.FromRgb(0xC0C0C0))
                    )
                    .Padding(10)
                    .Background(White),
            Options(240, 160)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(select);
        _ = app.PumpAndSettle();

        _ = Assert.Single(app.Popups);
        Rect box = app.Tree.GetRect(select.Node);
        Assert.Equal(dark, Pixel(app, (12, (int)(10 + box.Height) + 2)));
        await app.MatchesGoldenAsync("select-open.png");
    }

    /// <summary>
    /// A selected menu bar draws its items in a row with the access keys underlined and the first item highlighted, with no menu open,
    /// and matches its golden (row P02d3, design §13.1, "The menu bar").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 160 x 60 on WARP: on white, a gray menu bar at (10, 10) of "_File" and "_Edit", each with a padding of 8
    ///   by 3 and a highlight when focused, and a menu each of "_New" and "E_xit".
    ///
    /// Steps:
    /// - F10; settle; compare the frame with "menu-bar-selected.png".
    ///
    /// Expected:
    /// - No popup; the frame matches the golden, with "F" and "E" underlined and "File" highlighted.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuBar_Selected_MatchesItsGolden()
    {
        Color dark = Color.FromRgb(0x2B3245);
        var focused = new PaintStyle { Background = Color.FromRgb(0x8090B0) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        Primitives
                            .Primitive.MenuBar(
                                Primitives
                                    .Primitive.MenuBarItem(Primitives.Primitive.AccessText("_File").Padding(8, 3), () => FilePanel(dark))
                                    .Focused(focused),
                                Primitives
                                    .Primitive.MenuBarItem(Primitives.Primitive.AccessText("_Edit").Padding(8, 3), () => FilePanel(dark))
                                    .Focused(focused)
                            )
                            .Background(Color.FromRgb(0xC0C0C0))
                    )
                    .Padding(10)
                    .Background(White),
            Options(160, 60)
        );
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.F10);
        _ = app.PumpAndSettle();

        Assert.Empty(app.Popups);
        await app.MatchesGoldenAsync("menu-bar-selected.png");
    }

    /// <summary>
    /// A menu bar whose item's menu is open draws the item with its open look while the focus is in the menu, and matches its golden
    /// (row P02d4, design §7.3, "The anchor's Open").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 220 x 120 on WARP: on white, a gray menu bar at (10, 10) of "_File" and "_Edit", each with a padding of 8
    ///   by 3, a light highlight when focused and a darker one when open; "_File"'s menu of "_New" and "E_xit" in a dark panel 100
    ///   wide, its items highlighted when focused.
    ///
    /// Steps:
    /// - Alt+F; settle; read the pixel 2 px into "File"; compare the frame with "menu-bar-open.png".
    ///
    /// Expected:
    /// - One popup; the pixel is the open look's color; the frame matches the golden, with "File" in its open look and "New" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuBar_Open_MatchesItsGolden()
    {
        Color dark = Color.FromRgb(0x2B3245);
        Color openColor = Color.FromRgb(0x5A6A90);
        var focused = new PaintStyle { Background = Color.FromRgb(0x8090B0) };
        var open = new PaintStyle { Background = openColor };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        Primitives
                            .Primitive.MenuBar(
                                Primitives
                                    .Primitive.MenuBarItem(Primitives.Primitive.AccessText("_File").Padding(8, 3), () => FocusedPanel(dark))
                                    .Focused(focused)
                                    .Open(open),
                                Primitives
                                    .Primitive.MenuBarItem(Primitives.Primitive.AccessText("_Edit").Padding(8, 3), () => FocusedPanel(dark))
                                    .Focused(focused)
                                    .Open(open)
                            )
                            .Background(Color.FromRgb(0xC0C0C0))
                    )
                    .Padding(10)
                    .Background(White),
            Options(220, 120)
        );
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        _ = Assert.Single(app.Popups);
        Assert.Equal(openColor, Pixel(app, (12, 12)));
        await app.MatchesGoldenAsync("menu-bar-open.png");
    }

    /// <summary>
    /// A drag draws its preview in front, where the pointer is less where the source was pressed, and the target under it with its
    /// drag-over look, and matches its golden (row DD1, design §7, "Drag and drop").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 220 x 140 on WARP: on white, at (10, 10), a gray source 100 x 30 dragging "a" with a preview of a blue box
    ///   60 x 20, and a light target 200 x 60 below it that takes strings, green while a drag is over it.
    ///
    /// Steps:
    /// - Press the source 10 px from its top left; move 10 px right; move to (60, 80); settle; read the pixel at (55, 75) and at
    ///   (150, 90); compare the frame with "drag-preview.png"; release.
    ///
    /// Expected:
    /// - The preview's top left is at (50, 70): (55, 75) is blue; (150, 90) is the target's green.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_Preview_MatchesItsGolden()
    {
        Color blue = Color.FromRgb(0x3366CC);
        Color green = Color.FromRgb(0x66AA66);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Box()
                            .Width(100)
                            .Height(30)
                            .Background(Color.FromRgb(0xC0C0C0))
                            .DragSource(() => "a", new DragSourceOptions { Preview = () => Box().Width(60).Height(20).Background(blue) }),
                        Box()
                            .Width(200)
                            .Height(60)
                            .Background(Color.FromRgb(0xE0E0E0))
                            .DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> _) => { } })
                            .DragOver(new PaintStyle { Background = green })
                    )
                    .Padding(10)
                    .Background(White),
            Options(220, 140)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(20, 20);
        app.Pointer.Down();
        app.Pointer.Move(30, 20);
        app.Pointer.Move(60, 80);
        _ = app.PumpAndSettle();

        Assert.Equal(blue, Pixel(app, (55, 75)));
        Assert.Equal(green, Pixel(app, (150, 90)));
        await app.MatchesGoldenAsync("drag-preview.png");
        app.Pointer.Up();
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A popup of Transient opened while a modal dialog is open, its anchor outside the dialog, is drawn behind the dialog's backdrop,
    /// and matches its golden (row PP1, design §7.3, "The three kinds of popup", "Layers").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 240 x 120 on WARP: on white, a 100 x 30 gray box at (10, 10) with a popup of Transient below it of the
    ///   text "Saved" on a dark background with a padding of 6 by 3, and a dialog of an 80 x 40 white box over a backdrop of black
    ///   at alpha 0x80.
    ///
    /// Steps:
    /// - Open the dialog and settle; open the popup of Transient and settle; read the popups and the pixel at (12, 41), inside the
    ///   popup's padding; compare the frame with "transient-behind-dialog.png".
    ///
    /// Expected:
    /// - Two popups, the popup of Transient first (behind); the pixel is the dark background under the backdrop, each channel
    ///   within 1 of its value times 127 / 255; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_BehindAModalDialog_MatchesItsGolden()
    {
        Color dark = Color.FromRgb(0x2B3245);
        var dialog = Signal.Create(false);
        var tip = Signal.Create(false);
        Element saved = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Box()
                            .Width(100)
                            .Height(30)
                            .Background(Color.FromRgb(0xC0C0C0))
                            .Popup(
                                tip,
                                () => saved = Elements.Text("Saved").Padding(6, 3).Background(dark).Foreground(White),
                                new PopupOptions { ShowMode = PopupShowMode.Transient }
                            ),
                        Primitives.Primitive.Dialog(
                            dialog,
                            () => Box().Width(80).Height(40).Background(White),
                            new Primitives.DialogOptions { Backdrop = new Color(0, 0, 0, 0x80) }
                        )
                    )
                    .Padding(10)
                    .Background(White),
            Options(240, 120)
        );
        dialog.Set(true);
        _ = app.PumpAndSettle();
        tip.Set(true);
        _ = app.PumpAndSettle();
        Color pixel = Pixel(app, (12, 41));

        Assert.Equal(2, app.Popups.Count);
        Assert.True(app.Tree.Nodes.IsAlive(saved.Node));
        NodeHandle root = saved.Node;
        while (!app.Tree.Nodes.GetRef(root).Parent.IsNone)
        {
            root = app.Tree.Nodes.GetRef(root).Parent;
        }

        Assert.Equal(root, app.Popups[0].Node);
        Assert.InRange(pixel.R, (dark.R * 127 / 255) - 1, (dark.R * 127 / 255) + 1);
        Assert.InRange(pixel.G, (dark.G * 127 / 255) - 1, (dark.G * 127 / 255) + 1);
        Assert.InRange(pixel.B, (dark.B * 127 / 255) - 1, (dark.B * 127 / 255) + 1);
        await app.MatchesGoldenAsync("transient-behind-dialog.png");
    }

    private static Element FocusedPanel(Color dark) =>
        Column(
                Primitives
                    .Primitive.MenuItem(Primitives.Primitive.AccessText("_New").Padding(8, 3), () => { })
                    .Focused(new PaintStyle { Background = Color.FromRgb(0x3F4A66) }),
                Primitives
                    .Primitive.MenuItem(Primitives.Primitive.AccessText("E_xit").Padding(8, 3), () => { })
                    .Focused(new PaintStyle { Background = Color.FromRgb(0x3F4A66) })
            )
            .Width(100)
            .Padding(4)
            .Background(dark)
            .Foreground(White);

    private static Element FilePanel(Color dark) =>
        Column(
                Primitives.Primitive.MenuItem(Primitives.Primitive.AccessText("_New").Padding(8, 3), () => { }),
                Primitives.Primitive.MenuItem(Primitives.Primitive.AccessText("E_xit").Padding(8, 3), () => { })
            )
            .Width(100)
            .Padding(4)
            .Background(dark)
            .Foreground(White);

    // A tile of a grid in the color of its index.
    private static Element Tile(int index) => Box().Background(new Paint(TileColors[index % 3]));

    private static HeadlessOptions Options(float width, float height) =>
        new()
        {
            Width = width,
            Height = height,
            Renderer = () => new WarpRenderer(),
        };

    // The number of siblings from `first` on, `first` included.
    private static int CountSiblings(HeadlessApp app, NodeHandle first)
    {
        int count = 0;
        for (NodeHandle node = first; !node.IsNone; node = app.Tree.Nodes.GetRef(node).NextSibling)
        {
            count++;
        }

        return count;
    }

    // The pixel of the frame drawn last at a point in physical pixels (the logical point times the app's scale).
    private static Color Pixel(HeadlessApp app, (int X, int Y) point)
    {
        Color[] frame = app.Capture(out int width, out _);
        return frame[(point.Y * width) + point.X];
    }

    // A node's rectangle in the window, in logical pixels: its own rectangle moved by its ancestors' positions.
    private static Rect AbsoluteRect(UiTree tree, NodeHandle node)
    {
        Rect rect = tree.GetRect(node);
        for (NodeHandle parent = tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = tree.Nodes.GetRef(parent).Parent)
        {
            Rect outer = tree.GetRect(parent);
            rect = new Rect(rect.X + outer.X, rect.Y + outer.Y, rect.Width, rect.Height);
        }

        return rect;
    }

    // A point 3 logical pixels into a button from its left, at its middle height: away from its text.
    private static (int X, int Y) InButton(HeadlessApp app, NodeHandle button)
    {
        (int x, int y) = app.CenterOf(new Element(app.Tree, button));
        Rect box = app.Tree.GetRect(button);
        return (x - (int)MathF.Round(box.Width / 2) + 3, y);
    }

    // The rows of the todo list: the children of the column the scroll view holds, found from the first item's text.
    private static List<NodeHandle> Rows(HeadlessApp app)
    {
        UiTree tree = app.Tree;
        NodeHandle label = app.FindAll("[ ] Item 1")[0].Node;
        NodeHandle row = tree.Nodes.GetRef(tree.Nodes.GetRef(label).Parent).Parent;
        var rows = new List<NodeHandle>();
        for (NodeHandle r = tree.Nodes.GetRef(tree.Nodes.GetRef(row).Parent).FirstChild; !r.IsNone; r = tree.Nodes.GetRef(r).NextSibling)
        {
            rows.Add(r);
        }

        return rows;
    }
}
