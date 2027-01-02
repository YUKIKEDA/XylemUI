using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The table (row B4, design §13.1, "Table") over a headless window of 800 × 600: the cells of the columns' range, the header that
// follows the box across, the roles and the indices, the keys of the rows and of the header, Tab, the widths of the three kinds, the
// changes of a width by a drag, by Alt and the arrows, and by the column menu, and the steady state. The table is 400 × 300 between
// two focusable 50 × 20 boxes, at y 20; its rows are "r0" to "r99", 20 high, and its columns 0 to 19 are 100 wide unless a test gives
// others, with headers 20 high.
public sealed partial class TableTests
{
    /// <summary>
    /// The header and each row make the cells of the columns that show and of those within the cache extent, at their columns, and
    /// the header follows the box's position across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, with a cache extent of 100.
    ///
    /// Steps:
    /// - Read the cells of row r0 and of the header, the box of r0's cell of column 2, and the header's transform. Scroll to 250
    ///   across; settle; read them again.
    ///
    /// Expected:
    /// - Columns 0 to 5 (the range reaches 500, where column 5 starts) in r0 and in the header; the cell at x 200, 100 wide; no transform of the
    ///   header but a translation by 0. Columns 1 to 7; the header moved 250 to the left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cells_OfTheRange_AndTheHeaderFollowsAcross()
    {
        await using Scene scene = await Scene.StartAsync(options: new() { Virtual = new VirtualOptions { CacheExtent = 100 } });

        int[] row = scene.MadeColumns("r0");
        int[] header = scene.MadeHeaders();
        Rect cell = scene.App.Tree.GetRect(scene.Cell("r0", 2).Node);
        float before = scene.HeaderShift();
        scene.Scroll.ScrollTo(new Vector2(250, 0));
        _ = scene.App.PumpAndSettle();

        Assert.Equal([0, 1, 2, 3, 4, 5], row);
        Assert.Equal([0, 1, 2, 3, 4, 5], header);
        Assert.Equal((200f, 100f), (cell.X, cell.Width));
        Assert.Equal(0, before);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], scene.MadeColumns("r0"));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], scene.MadeHeaders());
        Assert.Equal(-250, scene.HeaderShift());
    }

    /// <summary>
    /// The table is a table of the rows' count and the columns' count, with the selection's many; the header row is no node, so that
    /// each header is a column header in the table itself; each cell a cell, both with their column's index from 1; each row a row
    /// with its item's index from 1, selected or not, in the box of the rows, a row group after the headers that holds the rows'
    /// count (row AX9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended table, r1 selected.
    ///
    /// Steps:
    /// - Read the information of the table, the header row, the header of column 2, r1, r1's parent, and r1's cell of column 3.
    ///
    /// Expected:
    /// - Table, multiselectable, 100 rows, 20 columns. No node for the header row. ColumnHeader, column 3, in the table. Row, row 2,
    ///   selected, in a RowGroup of 100, the table's last child. Cell, column 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TableRowsCellsAndHeaders_WithTheirIndices()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        scene.Selection.Select("r1");
        _ = scene.App.PumpAndSettle();
        AccessibilityTree tree = scene.App.AccessibilityTree();

        AccessibilityNode table = tree.Find(scene.Table.Node)!;
        AccessibilityNode? headerRow = tree.Find(scene.HeaderRow);
        AccessibilityNode header = tree.Find(scene.Header(2))!;
        AccessibilityNode row = tree.Find(scene.RowOf("r1"))!;
        AccessibilityNode cell = tree.Find(scene.Cell("r1", 3).Node)!;

        Assert.Equal(
            (SemanticsRole.Table, AccessibilityStates.Multiselectable, 100, 20),
            (table.Role, table.States & AccessibilityStates.Multiselectable, table.RowCount, table.ColumnCount)
        );
        Assert.Null(headerRow);
        Assert.Equal((SemanticsRole.ColumnHeader, 2), (header.Role, header.ColumnIndex));
        Assert.Same(table, header.Parent);
        Assert.Equal((SemanticsRole.Row, 1, AccessibilityStates.Selected), (row.Role, row.RowIndex, row.States & AccessibilityStates.Selected));
        AccessibilityNode rows = row.Parent!;
        Assert.Equal((SemanticsRole.RowGroup, 100), (rows.Role, rows.SizeOfSet));
        Assert.Same(table, rows.Parent);
        Assert.Same(rows, table.Children[^1]);
        Assert.Equal((SemanticsRole.Cell, 3), (cell.Role, cell.ColumnIndex));
    }

    /// <summary>
    /// The rows take a list box's keys, and the left and the right arrows scroll the box across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single table, r0 focused.
    ///
    /// Steps:
    /// - Down, Down; read the focus and the selection. Right; settle; read the position across. Left; read it.
    ///
    /// Expected:
    /// - r2 focused and selected. A position above 0, and 0 again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_TakeTheListKeys_AndTheArrowsAcrossScroll()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Down);
        scene.Press(Key.Down);
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        scene.Press(Key.Right);
        float across = scene.Scroll.Offset.Get().X;
        scene.Press(Key.Left);

        Assert.Equal(scene.RowOf("r2"), focused);
        Assert.Equal(["r2"], scene.Selection.SelectedKeys(scene.Rows, s => s));
        Assert.True(across > 0);
        Assert.Equal(0, scene.Scroll.Offset.Get().X);
    }

    /// <summary>
    /// A move of the focus from row to row, by a key or a press, leaves the position across of a table wider than its view (design §7,
    /// "Bring into view"); it scrolls down as it must.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single table, r0 focused, the box scrolled to 300 across.
    ///
    /// Steps:
    /// - Down; read the position across. Press r2 in the view; read the focus and the position across. End; read the position.
    ///
    /// Expected:
    /// - 300; r2 and 300; 300 across and a position down above 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusFromRowToRow_KeepsThePositionAcross()
    {
        await using Scene scene = await Scene.StartAsync();
        ScrollState scroll = scene.Scroll;
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();
        scroll.ScrollTo(new Vector2(300, 0));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Down);
        float down = scroll.OffsetValue.X;
        Rect row = scene.App.Frames.WindowBox(scene.RowOf("r2"));
        scene.App.Pointer.Move(50, (int)row.Y + 5);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (string Focused, float X) pressed = (scene.Focused(), scroll.OffsetValue.X);
        scene.Press(Key.End);

        Assert.Equal(300, down);
        Assert.Equal(("row r2", 300f), pressed);
        Assert.Equal(300, scroll.OffsetValue.X);
        Assert.True(scroll.OffsetValue.Y > 0);
    }

    /// <summary>
    /// Each key that moves from row to row leaves the position across of a table wider than its view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single table, r5 focused, the box scrolled to 300 across.
    ///
    /// Steps:
    /// - The key; read the focus and the position across.
    ///
    /// Expected:
    /// - A row other than r5 has the focus; 300.
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Key.Up)]
    [InlineData(Key.Down)]
    [InlineData(Key.PageUp)]
    [InlineData(Key.PageDown)]
    [InlineData(Key.Home)]
    [InlineData(Key.End)]
    public async Task EachKeyToAnotherRow_KeepsThePositionAcross(Key key)
    {
        await using Scene scene = await Scene.StartAsync();
        ScrollState scroll = scene.Scroll;
        _ = scene.App.Focus(scene.RowElement("r5"));
        _ = scene.App.PumpAndSettle();
        scroll.ScrollTo(new Vector2(300, 0));
        _ = scene.App.PumpAndSettle();

        scene.Press(key);

        Assert.StartsWith("row r", scene.Focused(), StringComparison.Ordinal);
        Assert.NotEqual("row r5", scene.Focused());
        Assert.Equal(300, scroll.OffsetValue.X);
    }

    /// <summary>
    /// Tab into a part of a row that is out of the view across scrolls the table to the part, though the move from row to row does
    /// not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of 8 columns whose column 5 holds a focusable box 100 wide in each row, all columns made; r0 focused.
    ///
    /// Steps:
    /// - Tab; read whether r0's box has the focus, and the position across.
    ///
    /// Expected:
    /// - It has it, at 200: column 5 ends at 600, the view is 400 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_IntoAPartOfAWideRow_ScrollsToThePart()
    {
        var parts = new Dictionary<string, Element>();
        await using Scene scene = await Scene.StartAsync(
            columns: 8,
            edit: (i, column) =>
                i != 5
                    ? column
                    : new TableColumn<string, int>(
                        5,
                        () => Box().Height(20),
                        item => parts[item.Get()] = Box().Width(100).Height(20).Focusable(),
                        Signal.Create(ColumnWidth.Fixed(100))
                    ),
            options: new() { Virtual = new VirtualOptions { CacheExtent = 1_000 } }
        );
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Tab);

        Assert.Equal(parts["r0"].Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(200, scene.Scroll.OffsetValue.X);
    }

    /// <summary>
    /// Tab stops once in the header, before the rows, and once in the rows: at the header focused last, also after the box scrolled it
    /// out, and at first at the first column's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, the box before it focused.
    ///
    /// Steps:
    /// - Tab; read the focus. Tab; read. Shift+Tab; Right; read. Scroll to 1,500 across (column 1 is not made); settle; Tab from the
    ///   box before; read the focus and the position across.
    ///
    /// Expected:
    /// - The header of column 0; row r0; the header of column 1; the header of column 1 again, with the box scrolled back to show it
    ///   (100 across).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsInTheHeaderThenTheRows_AtTheHeaderFocusedLast()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Tab);
        string first = scene.Focused();
        scene.Press(Key.Tab);
        string second = scene.Focused();
        scene.Press(Key.Tab, KeyModifiers.Shift);
        scene.Press(Key.Right);
        string third = scene.Focused();
        scene.Scroll.ScrollTo(new Vector2(1_500, 0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Tab);

        Assert.Equal(["header 0", "row r0", "header 1", "header 1"], [first, second, third, scene.Focused()]);
        Assert.Equal(100, scene.Scroll.Offset.Get().X);
    }

    /// <summary>
    /// A table whose header has the focus stays where it was scrolled when its window is active again (design §7, "The window's
    /// activation"); only entering the header scrolls its column into view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 columns of 100 in a table 400 wide; the header of column 0 has the focus.
    ///
    /// Steps:
    /// - Scroll to 50 across, which cuts the header and leaves it made; make the window not active, then active; read the focus and
    ///   the position across.
    ///
    /// Expected:
    /// - The header of column 0, and 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowReturn_WithTheFocusInTheHeader_KeepsTheScroll()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Tab);
        scene.Scroll.ScrollTo(new Vector2(50, 0));
        _ = scene.App.PumpAndSettle();

        scene.App.SetActive(false);
        scene.App.SetActive(true);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("header 0", scene.Focused());
        Assert.Equal(50, scene.Scroll.Offset.Get().X);
    }

    /// <summary>
    /// In the header, the arrows across, Home, and End move among the headers and scroll their column into view, the headers of
    /// columns the range did not hold included, in the same key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, with a cache extent of 0; the header of column 0 focused.
    ///
    /// Steps:
    /// - End; read the focus and the position across before a frame runs; settle. Left; read the same way. Home; read. Left; read.
    ///
    /// Expected:
    /// - Column 19, 1,600 across (2,000 less the viewport of 400); column 18, 1,600; column 0, 0; column 0, 0: each header has the
    ///   focus in the key's own frame (the answer to question 7).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeaderKeys_MoveAmongTheHeaders_AndScrollThemIntoView()
    {
        await using Scene scene = await Scene.StartAsync(options: new() { Virtual = new VirtualOptions { CacheExtent = 0 } });
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();

        string[] seen = [scene.HeaderStep(Key.End), scene.HeaderStep(Key.Left), scene.HeaderStep(Key.Home), scene.HeaderStep(Key.Left)];

        Assert.Equal(["header 19 1600", "header 18 1600", "header 0 0", "header 0 0"], seen);
    }

    /// <summary>
    /// With two columns frozen, a frozen column's header takes the focus where it is, and another column's header scrolls into the part
    /// of the viewport past the frozen ones (design §3.4, "先頭の列の固定").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with two columns frozen (200 wide of the viewport's 400) and a cache extent of 0; the header of column 0 focused.
    ///
    /// Steps:
    /// - End; Home; Right; Right; read the focus and the position across after each, before a frame runs. Scroll to 500 across;
    ///   focus the header of column 7; settle; Left; read.
    ///
    /// Expected:
    /// - Column 19 at 1,600; column 0 and column 1 at 1,600 still; column 2 at 0, its start right after the frozen ones; column 7
    ///   stays at 500, and column 6, hidden under the frozen ones, brings the box to 400.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeaderKeys_WithFrozenColumns_ScrollPastTheFrozenOnes()
    {
        await using Scene scene = await Scene.StartAsync(
            options: new()
            {
                FrozenCount = Signal.Create(2),
                Virtual = new VirtualOptions { CacheExtent = 0 },
            }
        );
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();

        string[] seen = [scene.HeaderStep(Key.End), scene.HeaderStep(Key.Home), scene.HeaderStep(Key.Right), scene.HeaderStep(Key.Right)];
        scene.Scroll.ScrollTo(new Vector2(500, 0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(7)));
        _ = scene.App.PumpAndSettle();
        float kept = scene.Scroll.Offset.Get().X;
        string under = scene.HeaderStep(Key.Left);

        Assert.Equal(["header 19 1600", "header 0 1600", "header 1 1600", "header 2 0"], seen);
        Assert.Equal((500f, "header 6 400"), (kept, under));
    }

    /// <summary>
    /// Alt and an arrow across change the focused header's column by the keyboard step, four times as much with Shift; a column that
    /// does not resize keeps its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with a keyboard step of 5, column 1 not resizable; the header of column 0 focused.
    ///
    /// Steps:
    /// - Alt+Right; Alt+Shift+Right; Alt+Left; read column 0's width. Right; Alt+Right; read column 1's width.
    ///
    /// Expected:
    /// - Fixed 120 (100 + 5 + 20 - 5); fixed 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrows_ChangeTheWidthByTheStep_FourTimesWithShift()
    {
        await using Scene scene = await Scene.StartAsync(options: new() { KeyboardStep = 5 }, edit: (i, column) =>
            i == 1 ? column with { IsResizable = false } : column
        );
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Right, KeyModifiers.Alt);
        scene.Press(Key.Right, KeyModifiers.Alt | KeyModifiers.Shift);
        scene.Press(Key.Left, KeyModifiers.Alt);
        ColumnWidth first = scene.Widths[0].Get();
        scene.Press(Key.Right);
        scene.Press(Key.Right, KeyModifiers.Alt);

        Assert.Equal(ColumnWidth.Fixed(120), first);
        Assert.Equal(120, scene.WidthOf(0));
        Assert.Equal(ColumnWidth.Fixed(100), scene.Widths[1].Get());
    }

    /// <summary>
    /// A width a key gives a column is announced with the header's text: at once for one press, the first and the last for a held key,
    /// the width put back by Esc, and the width a fit measured; a drag's is not (design §4.4.1, "命令で読ませる口", the table of the
    /// parts' scenes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the headers of an image named "Name 0", "Name 1", and so on, 100 wide, whose cells of column 0 are 30 wide;
    ///   a step of 5; the header of column 0 focused.
    ///
    /// Steps:
    /// - Alt+Right, and settle; Alt+Right 5 times with no time between, and settle; the column menu's "Resize column", Left, and
    ///   settle, then Esc, and settle; its "Fit column", and settle; drag the edge of column 1 by 10.
    ///
    /// Expected:
    /// - 105; 110 and 130; 125; 130; the width the column then has. Each is "Column Name 0 width: … pixels.", of normal priority.
    /// - Nothing for the drag.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WidthsFromKeys_AreAnnounced_TheFirstAndTheLastOfAHeldKey()
    {
        await using Scene scene = await Scene.StartAsync(
            contentWidth: static (_, column) => column == 0 ? 30 : 0,
            headerName: static i => $"Name {i}",
            options: new()
            {
                KeyboardStep = 5,
                ColumnMenu = static _ =>
                    Column(
                        MenuItem(new TableActions.ResizeColumn(), _ => Box().Width(100).Height(20)),
                        MenuItem(new TableActions.FitColumn(), _ => Box().Width(100).Height(20))
                    ),
            }
        );
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();
        var said = new List<string[]>();
        void Take()
        {
            _ = scene.App.PumpAndSettle();
            scene.App.Pump(TimeSpan.FromSeconds(1));
            said.Add([.. scene.App.Announcements.Skip(said.Sum(static one => one.Length)).Select(static one => one.Message)]);
        }

        static string Width(float width) => $"Column Name 0 width: {width} pixels.";

        scene.Press(Key.Right, KeyModifiers.Alt);
        Take();
        for (int i = 0; i < 5; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Alt);
        }

        Take();
        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Enter);
        scene.Press(Key.Left);
        Take();
        scene.Press(Key.Escape);
        Take();
        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Down);
        scene.Press(Key.Enter);
        Take();
        float fitted = scene.WidthOf(0);
        Rect dragged = scene.App.Frames.WindowBox(scene.Header(1));
        scene.App.Pointer.Move((int)(dragged.X + dragged.Width) - 3, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move((int)(dragged.X + dragged.Width) + 7, 30);
        scene.App.Pointer.Up();
        Take();

        Assert.Equal([Width(105)], said[0]);
        Assert.Equal([Width(110), Width(130)], said[1]);
        Assert.Equal([Width(125)], said[2]);
        Assert.Equal([Width(130)], said[3]);
        Assert.Equal([Width(MathF.Round(fitted))], said[4]);
        Assert.NotEqual(130, fitted);
        Assert.NotEqual(ColumnWidth.Fixed(100), scene.Widths[1].Get());
        Assert.Empty(said[5]);
        Assert.All(scene.App.Announcements, static one => Assert.Equal(AnnouncePriority.Normal, one.Priority));
    }

    /// <summary>
    /// The column menu opens from a header on Shift+F10; its item "Resize column" starts the change from the keys, where the arrows
    /// change the width, Enter keeps it, and Esc puts back the width from before; the focus leaving the header keeps it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with a column menu of the two items; the header of column 0 focused.
    ///
    /// Steps:
    /// - Shift+F10; Enter (the first item, Resize column); Right; Right; Shift+Right; read the width; Esc; read. Shift+F10; Enter;
    ///   Left; Enter; read; Left; read. Shift+F10; Enter; Right; Tab; read.
    ///
    /// Expected:
    /// - The menu's panel made for column 0; fixed 160; the width from before (fixed 100). Fixed 90, and the left arrow then moves to
    ///   no column before (fixed 90 still). Fixed 100 kept after Tab.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnMenu_ResizeColumn_ArrowsChange_EnterKeeps_EscPutsBack()
    {
        var opened = new List<int>();
        await using Scene scene = await Scene.StartAsync(
            options: new()
            {
                ColumnMenu = column =>
                {
                    opened.Add(column);
                    return Column(
                        MenuItem(new TableActions.ResizeColumn(), _ => Box().Width(100).Height(20)),
                        MenuItem(new TableActions.FitColumn(), _ => Box().Width(100).Height(20))
                    );
                },
            }
        );
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Enter);
        scene.Press(Key.Right);
        scene.Press(Key.Right);
        scene.Press(Key.Right, KeyModifiers.Shift);
        ColumnWidth changed = scene.Widths[0].Get();
        scene.Press(Key.Escape);
        ColumnWidth putBack = scene.Widths[0].Get();
        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Enter);
        scene.Press(Key.Left);
        scene.Press(Key.Enter);
        ColumnWidth kept = scene.Widths[0].Get();
        scene.Press(Key.Left);
        ColumnWidth afterMode = scene.Widths[0].Get();
        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Enter);
        scene.Press(Key.Right);
        scene.Press(Key.Tab);

        Assert.Equal([0, 0, 0], opened);
        Assert.Equal(ColumnWidth.Fixed(160), changed);
        Assert.Equal(ColumnWidth.Fixed(100), putBack);
        Assert.Equal(ColumnWidth.Fixed(90), kept);
        Assert.Equal(ColumnWidth.Fixed(90), afterMode);
        Assert.Equal(ColumnWidth.Fixed(100), scene.Widths[0].Get());
    }

    /// <summary>
    /// A column that fits its content is the widest cell made, its header's included, and 120 while none of its cells is made; it
    /// does not narrow when the wide row scrolls out; the column menu's "Fit column to contents" measures it again from the cells made
    /// then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with a cache extent of 0, whose columns 0 and 15 fit their content; column 0's cells are 30 wide, but r3's, 250
    ///   wide, and its header 60 wide; a column menu of the fit item.
    ///
    /// Steps:
    /// - Read the width of column 0. Scroll to 1,780 across, past column 15 (it starts at 1,650: 250 and 14 columns of 100); settle;
    ///   read whether column 15's header is made, and where column 16's starts. Scroll to 1,000 down (r3 is let go); settle; read column 0's. Focus its header;
    ///   Shift+F10; Enter; settle; read.
    ///
    /// Expected:
    /// - 250; not made, and column 16 at 1,770 (column 15 is 120); 250; 60 (the header, wider than the cells made).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Fit_FromTheCellsMade_GrowsOnly_AndTheMenuMeasuresAgain()
    {
        await using Scene scene = await Scene.StartAsync(
            width: i => i is 0 or 15 ? ColumnWidth.Fit : ColumnWidth.Fixed(100),
            contentWidth: (row, column) => column == 0 ? (row == "r3" ? 250 : 30) : 0,
            headerWidth: column => column == 0 ? 60 : 0,
            options: new()
            {
                Virtual = new VirtualOptions { CacheExtent = 0 },
                ColumnMenu = _ => Column(MenuItem(new TableActions.FitColumn(), _ => Box().Width(100).Height(20))),
            }
        );

        float grown = scene.WidthOf(0);
        scene.Scroll.ScrollTo(new Vector2(1_780, 0));
        _ = scene.App.PumpAndSettle();
        bool made15 = scene.MadeHeaders().Contains(15);
        float unmade = scene.App.Tree.GetRect(scene.Header(16)).X - 1_650;
        scene.Scroll.ScrollTo(new Vector2(0, 1_000));
        _ = scene.App.PumpAndSettle();
        float scrolled = scene.WidthOf(0);
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Enter);

        Assert.Equal(250, grown);
        Assert.False(made15);
        Assert.Equal(120, unmade);
        Assert.Equal(250, scrolled);
        Assert.Equal(60, scene.WidthOf(0));
    }

    /// <summary>
    /// The shares divide the room the fixed columns leave by their weights; a share below its minimum is held there and the others
    /// divide what is left; with no room left, each share is its minimum.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of 4 columns: fixed 100, a share of 1, a share of 3 with a minimum of 0, and a share of 1 with a minimum of 100, in a
    ///   table 400 wide.
    ///
    /// Steps:
    /// - Read the widths. Set column 0 to fixed 500; settle; read.
    ///
    /// Expected:
    /// - 300 of room: the share of 1 with a minimum of 100 would be 60, so it is held at 100, and 200 left goes 50 and 150. Then
    ///   0, 0, 100 (the minimums).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ratio_DividesTheRoom_HoldsAShareAtItsMinimum()
    {
        await using Scene scene = await Scene.StartAsync(
            columns: 4,
            width: i =>
                i switch
                {
                    0 => ColumnWidth.Fixed(100),
                    1 => ColumnWidth.Ratio(1),
                    2 => ColumnWidth.Ratio(3),
                    _ => ColumnWidth.Ratio(1),
                },
            edit: (i, column) => i == 3 ? column with { MinWidth = 100 } : column
        );

        float[] first = [scene.WidthOf(0), scene.WidthOf(1), scene.WidthOf(2), scene.WidthOf(3)];
        scene.Widths[0].Set(ColumnWidth.Fixed(500));
        _ = scene.App.PumpAndSettle();

        Assert.Equal([100f, 50f, 150f, 100f], first);
        Assert.Equal([500f, 0f, 0f, 100f], [scene.WidthOf(0), scene.WidthOf(1), scene.WidthOf(2), scene.WidthOf(3)]);
    }

    /// <summary>
    /// A share above its maximum is held there and the other shares divide what is left by their weights.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of 4 columns 400 wide: fixed 100, a share of 1 with a maximum of 50, a share of 1, and a share of 2.
    ///
    /// Steps:
    /// - Read the widths. Set column 0 to fixed 340; settle; read.
    ///
    /// Expected:
    /// - 300 of room would give 75, 75, 150: column 1 is held at 50, and the 250 left goes 83.33 and 166.67. Then 60 of room: 15,
    ///   15, 30, under the maximum, so nothing is held.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ratio_HoldsAShareAtItsMaximum_AndTheOthersShareTheRest()
    {
        await using Scene scene = await Scene.StartAsync(
            columns: 4,
            width: i =>
                i switch
                {
                    0 => ColumnWidth.Fixed(100),
                    3 => ColumnWidth.Ratio(2),
                    _ => ColumnWidth.Ratio(1),
                },
            edit: (i, column) => i == 1 ? column with { MaxWidth = 50 } : column
        );

        float[] first = [scene.WidthOf(0), scene.WidthOf(1), scene.WidthOf(2), scene.WidthOf(3)];
        scene.Widths[0].Set(ColumnWidth.Fixed(340));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(100, first[0]);
        Assert.Equal(50, first[1]);
        Assert.Equal(250f / 3, first[2], 0.01f);
        Assert.Equal(500f / 3, first[3], 0.01f);
        Assert.Equal([340f, 15f, 15f, 30f], [scene.WidthOf(0), scene.WidthOf(1), scene.WidthOf(2), scene.WidthOf(3)]);
    }

    /// <summary>
    /// A column whose width already fits its content is not measured again when the app writes Fit to it once more; written from
    /// another kind of width, Fit is measured again from the cells made then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, whose column 0 fits its content: its cells 30 wide, but r3's 250 wide, and its header 60 wide.
    ///
    /// Steps:
    /// - Read column 0's width. Scroll to 1,000 down (r3 is let go); settle. Write Fit to the column; settle; read. Write fixed 100;
    ///   settle; write Fit; settle; read.
    ///
    /// Expected:
    /// - 250; 250 (the same value tells no reader); 60 (measured again: the header, wider than the cells made).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Fit_WrittenAgain_MeasuresOnlyFromAnotherKind()
    {
        await using Scene scene = await Scene.StartAsync(
            width: i => i == 0 ? ColumnWidth.Fit : ColumnWidth.Fixed(100),
            contentWidth: (row, column) => column == 0 ? (row == "r3" ? 250 : 30) : 0,
            headerWidth: column => column == 0 ? 60 : 0
        );

        float grown = scene.WidthOf(0);
        scene.Scroll.ScrollTo(new Vector2(0, 1_000));
        _ = scene.App.PumpAndSettle();
        scene.Widths[0].Set(ColumnWidth.Fit);
        _ = scene.App.PumpAndSettle();
        float again = scene.WidthOf(0);
        scene.Widths[0].Set(ColumnWidth.Fixed(100));
        _ = scene.App.PumpAndSettle();
        scene.Widths[0].Set(ColumnWidth.Fit);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(250, grown);
        Assert.Equal(250, again);
        Assert.Equal(60, scene.WidthOf(0));
    }

    /// <summary>
    /// The focus leaving the header whose width the keys change keeps the width and ends the change: back in the header, the arrows
    /// move among the headers and Esc puts nothing back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with a column menu of the resize item; the header of column 0 focused.
    ///
    /// Steps:
    /// - Shift+F10; Enter; Right; focus the box before the table; settle; read the width. Focus column 0's header; Right; read the
    ///   focus; Esc; read the width.
    ///
    /// Expected:
    /// - Fixed 110; the header of column 1; fixed 110.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ResizeMode_FocusLeaving_KeepsTheWidth_AndEndsTheMode()
    {
        await using Scene scene = await Scene.StartAsync(
            options: new() { ColumnMenu = _ => Column(MenuItem(new TableActions.ResizeColumn(), _ => Box().Width(100).Height(20))) }
        );
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F10, KeyModifiers.Shift);
        scene.Press(Key.Enter);
        scene.Press(Key.Right);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        ColumnWidth kept = scene.Widths[0].Get();
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Right);
        string moved = scene.Focused();
        scene.Press(Key.Escape);

        Assert.Equal(ColumnWidth.Fixed(110), kept);
        Assert.Equal("header 1", moved);
        Assert.Equal(ColumnWidth.Fixed(110), scene.Widths[0].Get());
    }

    /// <summary>
    /// Esc does not cancel a drag of a header's edge: the drag goes on, and the release keeps its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table; the header of column 0 focused.
    ///
    /// Steps:
    /// - Press at x 97 of the header; move to x 127; Esc; read the width; move to x 147; release; settle; read.
    ///
    /// Expected:
    /// - Fixed 130; fixed 150.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_DuringADrag_DoesNotCancelIt()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(0)));
        _ = scene.App.PumpAndSettle();

        scene.App.Pointer.Move(97, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(127, 30);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Escape);
        ColumnWidth afterEscape = scene.Widths[0].Get();
        scene.App.Pointer.Move(147, 30);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(ColumnWidth.Fixed(130), afterEscape);
        Assert.Equal(ColumnWidth.Fixed(150), scene.Widths[0].Get());
    }

    /// <summary>
    /// From right to left, the header and its grips are not mirrored: the first column's header is at the left, over the first
    /// column's cells, and the band at each header's right edge drags its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table in the locale "ar".
    ///
    /// Steps:
    /// - Read the boxes of the headers of columns 0 and 1 and of row r0's cells of the same columns, in the window. Press at x 97 of
    ///   the header (column 0's right edge); move to x 127; release; settle; read column 0's width.
    ///
    /// Expected:
    /// - Column 0's header left of column 1's, each at its cells' left and as wide; fixed 130.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RightToLeft_KeepsTheHeaderAndItsGrips_LeftToRight()
    {
        await using Scene scene = await Scene.StartAsync(locale: "ar");

        Rect header0 = scene.App.Frames.WindowBox(scene.Header(0));
        Rect header1 = scene.App.Frames.WindowBox(scene.Header(1));
        Rect cell0 = scene.App.Frames.WindowBox(scene.Cell("r0", 0).Node);
        Rect cell1 = scene.App.Frames.WindowBox(scene.Cell("r0", 1).Node);
        scene.App.Pointer.Move((int)header0.X + 97, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move((int)header0.X + 127, 30);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(header0.X < header1.X);
        Assert.Equal((cell0.X, cell0.Width), (header0.X, header0.Width));
        Assert.Equal((cell1.X, cell1.Width), (header1.X, header1.Width));
        Assert.Equal(ColumnWidth.Fixed(130), scene.Widths[0].Get());
    }

    /// <summary>
    /// A drag of a header's right edge sets the column's width in pixels, within its bounds, in a table that grows; a second press of
    /// a double click there fits it to its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, column 0 with a maximum of 150 and cells 30 wide.
    ///
    /// Steps:
    /// - Press at x 97 of the header (the band of column 0's edge, the table at x 0); move to x 127; read the width; move to x 297;
    ///   read; release. Double click at x 147; settle; read.
    ///
    /// Expected:
    /// - Fixed 130; fixed 150 (the maximum); fit, 30 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_TheEdge_SetsPixels_AndADoubleClickFits()
    {
        await using Scene scene = await Scene.StartAsync(
            edit: (i, column) => i == 0 ? column with { MaxWidth = 150 } : column,
            contentWidth: (_, column) => column == 0 ? 30 : 0
        );

        scene.App.Pointer.Move(97, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(127, 30);
        _ = scene.App.PumpAndSettle();
        ColumnWidth dragged = scene.Widths[0].Get();
        scene.App.Pointer.Move(297, 30);
        _ = scene.App.PumpAndSettle();
        ColumnWidth bounded = scene.Widths[0].Get();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(147, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(ColumnWidth.Fixed(130), dragged);
        Assert.Equal(ColumnWidth.Fixed(150), bounded);
        Assert.Equal(ColumnWidth.Fit, scene.Widths[0].Get());
        Assert.Equal(30, scene.WidthOf(0));
    }

    /// <summary>
    /// In a table that keeps its width, a column that grows takes the width from the columns after it, each down to its minimum, and
    /// one that shrinks gives it to the next; the columns changed become shares, and the table's width stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of 4 shares of 1 (100 each in 400) that redistributes, each with a minimum of 50; the header of column 0 focused.
    ///
    /// Steps:
    /// - Press at x 97 of the header; move to x 177 (80 more); read the widths and whether columns 0 to 2 are shares; release. Focus
    ///   column 3's header; Alt+Right; read. Focus column 1's header; Alt+Left; read the widths.
    ///
    /// Expected:
    /// - 180, 50, 70, 100 (column 1 down to its minimum, column 2 the rest); shares; the sum 400. Column 3 stays at 100, with no
    ///   column after it to take from. Column 1's right edge moves 10 to the left: column 1 is at its minimum, so the column before it
    ///   gives the 10, and column 2 after the edge takes them: 170, 50, 80, 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Redistribute_TakesFromTheColumnsAfter_KeepsTheTableWidth()
    {
        await using Scene scene = await Scene.StartAsync(
            columns: 4,
            width: _ => ColumnWidth.Ratio(1),
            edit: (_, column) => column with { MinWidth = 50 },
            options: new() { ResizeMode = ColumnResizeMode.Redistribute }
        );

        scene.App.Pointer.Move(97, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(177, 30);
        _ = scene.App.PumpAndSettle();
        float[] dragged = [scene.WidthOf(0), scene.WidthOf(1), scene.WidthOf(2), scene.WidthOf(3)];
        bool shares = scene.Widths[0].Get().IsRatio && scene.Widths[1].Get().IsRatio && scene.Widths[2].Get().IsRatio;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(3)));
        scene.Press(Key.Right, KeyModifiers.Alt);
        float last = scene.WidthOf(3);
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Header(1)));
        scene.Press(Key.Left, KeyModifiers.Alt);

        Assert.Equal([180f, 50f, 70f, 100f], dragged);
        Assert.True(shares);
        Assert.Equal(100, last);
        Assert.Equal([170f, 50f, 80f, 100f], [scene.WidthOf(0), scene.WidthOf(1), scene.WidthOf(2), scene.WidthOf(3)]);
    }

    /// <summary>
    /// A table made from a list signal takes its splices: a row put in is made, and its cells are those of the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of the list signal of "r0" to "r9".
    ///
    /// Steps:
    /// - Insert "new" at index 1; settle; read the made columns of "new" and the table's row count.
    ///
    /// Expected:
    /// - Columns 0 to 5 (the range reaches 500, where column 5 starts); 11 rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_TakesTheSplices()
    {
        await using Scene scene = await Scene.StartAsync(spliced: true, options: new() { Virtual = new VirtualOptions { CacheExtent = 100 } });

        scene.Spliced!.Splice(1, 0, ["new"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([0, 1, 2, 3, 4, 5], scene.MadeColumns("new"));
        Assert.Equal(11, scene.App.AccessibilityTree().Find(scene.Table.Node)!.RowCount);
    }

    /// <summary>
    /// A scroll across within the range, with the header following, and a drag of a column's width over 100 columns, a share
    /// dividing the room again at each step, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of 100 columns, column 99 a share of 1, the rest fixed 100; settled, scrolled to 40 across.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: scroll 4 px right or left by the iteration's
    ///   number, and settle. Press column 0's edge; 1,000 iterations: move the pointer 1 px right or left by the iteration's number,
    ///   and settle.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ScrollAcrossAndDragAWidth_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(columns: 100, width: i => i == 99 ? ColumnWidth.Ratio(1) : ColumnWidth.Fixed(100));
        ScrollState scroll = scene.Scroll;
        scroll.ScrollTo(new Vector2(40, 0));
        _ = scene.App.PumpAndSettle();
        void Across(int i)
        {
            scroll.ScrollTo(new Vector2(i % 2 == 0 ? 44 : 40, 0));
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Across(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Across);
        scroll.ScrollTo(Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(97, 30);
        scene.App.Pointer.Down();
        void Drag(int i)
        {
            scene.App.Pointer.Move(i % 2 == 0 ? 98 : 97, 30);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Drag(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Drag);
        scene.App.Pointer.Up();
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<(string Row, int Column), Element> _cells = [];
        private readonly Dictionary<int, Element> _headers = [];

        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>>? Plain { get; private set; }

        public IReadOnlyList<string> Rows => Spliced?.Get() ?? Plain!.Get();

        public ListSignal<string, string>? Spliced { get; private set; }

        public SelectionModel<string> Selection { get; }

        public Signal<ColumnWidth>[] Widths { get; private set; } = [];

        public Element Table { get; private set; }

        public Element Before { get; private set; }

        public Signal<IReadOnlyList<TableColumn<string, int>>> Columns { get; private set; } = null!;

        public ScrollState Scroll => App.Tree.ScrollStateOf(App.Tree.Nodes.GetRef(RowOf("r0")).Parent)!;

        public NodeHandle HeaderRow => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Table.Node).FirstChild).FirstChild;

        public static async Task<Scene> StartAsync(
            SelectionMode mode = SelectionMode.Single,
            int columns = 20,
            Func<int, ColumnWidth>? width = null,
            Func<int, TableColumn<string, int>, TableColumn<string, int>>? edit = null,
            TableOptions<string, string, int>? options = null,
            Func<string, int, float>? contentWidth = null,
            Func<int, float>? headerWidth = null,
            Func<int, string>? headerName = null,
            bool spliced = false,
            string? locale = null,
            Func<string, int, IReadOnlySignal<string?>>? cellName = null,
            Func<LocaleData, PrimitiveStrings?>? strings = null
        )
        {
            var scene = new Scene(new SelectionModel<string>(mode));
            scene.Widths = [.. Enumerable.Range(0, columns).Select(i => Signal.Create(width?.Invoke(i) ?? ColumnWidth.Fixed(100)))];
            var list = new TableColumn<string, int>[columns];
            for (int i = 0; i < columns; i++)
            {
                int column = i;
                var made1 = new TableColumn<string, int>(
                    column,
                    () => scene.MakeHeader(column, headerWidth?.Invoke(column) ?? 0, headerName?.Invoke(column)),
                    item => scene.MakeCell(item.Get(), column, contentWidth?.Invoke(item.Get(), column) ?? 0, cellName),
                    scene.Widths[i]
                );
                list[i] = edit?.Invoke(i, made1) ?? made1;
            }

            Signal<IReadOnlyList<TableColumn<string, int>>> columnList = Signal.Create<IReadOnlyList<TableColumn<string, int>>>(list);
            scene.Columns = columnList;
            string[] rows = [.. Enumerable.Range(0, spliced ? 10 : 100).Select(i => $"r{i}")];
            Element View()
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                if (spliced)
                {
                    ListSignal<string, string> source = Signal.CreateList<string, string>(rows, static s => s);
                    scene.Spliced = source;
                    scene.Table = Table(source, columnList, scene.Selection, options);
                }
                else
                {
                    Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(rows);
                    scene.Plain = items;
                    scene.Table = Table(items, s => s, columnList, scene.Selection, options);
                }

                _ = scene.Table.Width(400).Height(300);
                return Column(scene.Before, scene.Table, Box().Width(50).Height(20).Focusable());
            }

            Element Root() => strings is null ? View() : PrimitiveStrings.Override.Provide(strings, View);

            scene.App = await HeadlessApp.StartAsync(() =>
                locale is null ? Root() : Localization.Locale.Provide(Signal.Create(Locale.Parse(locale)), Root)
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        // The column of the focused header and the position across, read after a key before any frame runs.
        public string HeaderStep(Key key)
        {
            _ = App.Keyboard.Press(key);
            string seen = $"{Focused()} {Scroll.Offset.Get().X}";
            _ = App.PumpAndSettle();
            return seen;
        }

        // What has the focus: "header" and a column, "row" and a row, or "other".
        public string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            foreach ((int column, Element header) in _headers)
            {
                if (IsMade(header) && App.Tree.Nodes.GetRef(header.Node).Parent == focused)
                {
                    return $"header {column}";
                }
            }

            foreach (((string row, _), Element cell) in _cells)
            {
                if (IsMade(cell) && App.Tree.Nodes.GetRef(cell.Node).Parent == focused)
                {
                    return $"row {row}";
                }
            }

            return "other";
        }

        public Element Cell(string row, int column) => _cells[(row, column)];

        // A row's node: the parent of its made cells.
        public NodeHandle RowOf(string row) =>
            App.Tree.Nodes.GetRef(_cells.First(pair => pair.Key.Row == row && IsMade(pair.Value)).Value.Node).Parent;

        public Element RowElement(string row) => new(App.Tree, RowOf(row));

        // The header cell of a column: the node that holds the header's content.
        public NodeHandle Header(int column) => App.Tree.Nodes.GetRef(_headers[column].Node).Parent;

        // A column's width as the layout put its header.
        public float WidthOf(int column) => App.Tree.GetRect(Header(column)).Width;

        // The columns of the made cells of a row, in their order.
        public int[] MadeColumns(string row) =>
            [.. _cells.Where(pair => pair.Key.Row == row && IsMade(pair.Value)).Select(pair => pair.Key.Column).Order()];

        public int[] MadeHeaders() => [.. _headers.Where(pair => IsMade(pair.Value)).Select(pair => pair.Key).Order()];

        // How far the header row is moved across.
        public float HeaderShift() => App.Tree.Nodes.GetRef(HeaderRow).Visual?.Transform?.Translation.X ?? 0;

        private bool IsMade(Element element) => App.Tree.Nodes.IsAlive(element.Node);

        private Element MakeHeader(int column, float width, string? name)
        {
            Element header = Box().Width(width).Height(20);
            if (name is not null)
            {
                _ = header.Accessible(new AccessibilityInfo { Role = SemanticsRole.Image, Name = name });
            }

            _headers[column] = header;
            return header;
        }

        private Element MakeCell(string row, int column, float width, Func<string, int, IReadOnlySignal<string?>>? name)
        {
            Element cell = Box().Width(width).Height(20);
            if (name?.Invoke(row, column) is { } text)
            {
                _ = cell.Accessible(Computed.Create(() => new AccessibilityInfo { Name = text.Get() }));
            }

            _cells[(row, column)] = cell;
            return cell;
        }
    }
}
