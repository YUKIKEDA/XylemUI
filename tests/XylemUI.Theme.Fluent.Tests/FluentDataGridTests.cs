using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent data grid of row DG1 (design §13.1, "編集できる表"; the owner's form A, Issue #1822's comment 8018120785): the Fluent
// table's looks with the focus ring on the current cell, WCT's DataGridCell focus visual. A grid of 300 by 200 is at the window's top
// left, of three columns 100 wide and the rows r0 to r49; the header is 32 high and row n is at y 32 (n + 1).
public sealed class FluentDataGridTests
{
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// While a row has the focus, its current cell draws a ring of 2 in colorStrokeFocus2 with one of 1 in colorStrokeFocus1
    /// inside it, in high contrast WindowText and Window, over the cell from 1 below its top to the cell's line at its end, with the
    /// corners 4; the other cells and the row's ground draw no ring; the selected row keeps its frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid with r1 selected and the current cell (r1, 1).
    ///
    /// Steps:
    /// - Settle; read the rings of r1's cells, r1's ground, and its selection's frame.
    ///
    /// Expected:
    /// - Column 1's ring: the inner ring of the two strokes in the variant's colors while the row has the focus, the box of the cell less 1
    ///   at its top and the line of 1 at its end, the corners 4; columns 0 and 2: no ring; the ground: no ring; the frame at opacity 1.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task CurrentCell_DrawsTheRingOfTwoStrokes_AndTheRowNone(ThemeVariant variant)
    {
        var contents = new Dictionary<(string, int), Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("r1");
        var current = Signal.Create<DataGridCellKey<string, int>?>(new DataGridCellKey<string, int>("r1", 1));
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .DataGrid(Items(50), s => s, Columns(contents), selection, new DataGridOptions<string, string, int> { CurrentCell = current })
                    .Width(300)
                    .Height(200),
            Options(Appearance(variant)) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        InnerRing expected =
            variant == ThemeVariant.HighContrast
                ? new InnerRing(c.ColorNeutralForeground1, 2, c.ColorNeutralBackground1, 1)
                : new InnerRing(c.ColorStrokeFocus2, 2, c.ColorStrokeFocus1, 1);
        NodeHandle cell = Parent(app, contents[("r1", 1)].Node);
        NodeHandle ring = app.Tree.Nodes.GetRef(cell).LastChild;
        NodeHandle root = Parent(app, Parent(app, cell));
        NodeHandle ground = app.Tree.Nodes.GetRef(root).FirstChild;
        NodeHandle indicator = app.Tree.Nodes.GetRef(root).LastChild;
        Rect box = app.Frames.WindowBox(cell);

        Assert.Equal((InnerRing?)expected, RingOf(app, ring));
        Assert.Equal(new Rect(box.X, box.Y + 1, box.Width - 1, box.Height - 1), app.Frames.WindowBox(ring));
        Assert.Equal(new CornerRadii(4), app.Tree.Nodes.GetRef(ring).Visual!.Radii);
        Assert.Null(RingOf(app, app.Tree.Nodes.GetRef(Parent(app, contents[("r1", 0)].Node)).LastChild));
        Assert.Null(RingOf(app, app.Tree.Nodes.GetRef(Parent(app, contents[("r1", 2)].Node)).LastChild));
        Assert.Null(RingOf(app, ground));
        Assert.Equal(1f, app.Tree.Nodes.GetRef(indicator).Visual!.Opacity);
    }

    /// <summary>
    /// The ring goes with the current cell: after the right arrow, the next cell draws it and the one before draws none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the grid; r0's row focused from the keys, so that its focus shows.
    ///
    /// Steps:
    /// - Press Right; settle; read the rings of r0's cells 0 and 1.
    ///
    /// Expected:
    /// - Before: cell 0 has the ring and cell 1 none; after: cell 1 has it and cell 0 none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CurrentCell_Moved_TakesTheRingAlong()
    {
        var contents = new Dictionary<(string, int), Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.DataGrid(Items(50), s => s, Columns(contents), selection).Width(300).Height(200),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle Ring(int column) => app.Tree.Nodes.GetRef(Parent(app, contents[("r0", column)].Node)).LastChild;
        _ = app.Focus(new Element(app.Tree, Parent(app, Parent(app, Parent(app, contents[("r0", 0)].Node)))));
        _ = app.Keyboard.Press(Key.Home);
        _ = app.PumpAndSettle();
        (bool, bool) before = (RingOf(app, Ring(0)) is not null, RingOf(app, Ring(1)) is not null);

        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), before);
        Assert.Equal((false, true), (RingOf(app, Ring(0)) is not null, RingOf(app, Ring(1)) is not null));
    }

    /// <summary>
    /// The ring follows the grid's focus, not only the keys (Issue #1822's comment 8022661499; WCT's DataGridCell.cs lines 286 to
    /// 295): a press on a cell shows it there; a press outside the grid leaves no mark (comment 8022661084); Shift+Tab back into the
    /// rows shows it again; on the header, no cell shows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the grid and a focusable box below it.
    ///
    /// Steps:
    /// - Click (r1, 1); click the box; press Shift+Tab; press Shift+Tab again. After each, settle and read which of r1's cells shows a
    ///   ring: its row has the focus, and its ring's look for the row's focus is set.
    ///
    /// Expected:
    /// - After the click, cell 1 alone; after the box's click, none; after Shift+Tab, cell 1 alone; on the header, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ring_FollowsTheGridsFocus_AfterAPressToo()
    {
        var contents = new Dictionary<(string, int), Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements.Column(
                    Fluent.DataGrid(Items(50), s => s, Columns(contents), selection).Width(300).Height(200),
                    after = Elements.Box().Width(50).Height(20).Focusable()
                ),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        (bool, bool, bool) Shown()
        {
            NodeHandle cell = Parent(app, contents[("r1", 0)].Node);
            NodeHandle row = Parent(app, Parent(app, cell));
            bool focused = (app.Tree.Nodes.GetRef(row).Pseudo & PseudoState.Focused) != 0;
            bool Of(int column) => focused && RingOf(app, app.Tree.Nodes.GetRef(Parent(app, contents[("r1", column)].Node)).LastChild) is not null;
            return (Of(0), Of(1), Of(2));
        }

        app.Pointer.Click(contents[("r1", 1)]);
        _ = app.PumpAndSettle();
        (bool, bool, bool) pressed = Shown();
        app.Pointer.Click(after);
        _ = app.PumpAndSettle();
        (bool, bool, bool) outside = Shown();
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        (bool, bool, bool) back = Shown();
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        Assert.Equal((false, true, false), pressed);
        Assert.Equal((false, false, false), outside);
        Assert.Equal((false, true, false), back);
        Assert.Equal((false, false, false), Shown());
    }

    /// <summary>
    /// The grid matches its goldens in each variant, with the focus shown on the current cell (r2, 1), its row selected or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid of eight rows at the scale 1, through WARP.
    ///
    /// Steps:
    /// - Focus r1's row; press Down, so that the focus shows on r2's; clear the selection for the unselected golden; make (r2, 1) the
    ///   current cell; settle.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="selected">Whether the current cell's row is selected.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, true, "fluent-datagrid-light-selected.png")]
    [InlineData(ThemeVariant.Light, false, "fluent-datagrid-light.png")]
    [InlineData(ThemeVariant.Dark, true, "fluent-datagrid-dark-selected.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-datagrid-dark.png")]
    [InlineData(ThemeVariant.HighContrast, true, "fluent-datagrid-high-contrast-selected.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-datagrid-high-contrast.png")]
    public async Task DataGrid_EachVariant_MatchesItsGoldens(ThemeVariant variant, bool selected, string golden)
    {
        var contents = new Dictionary<(string, int), Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var current = Signal.Create<DataGridCellKey<string, int>?>(null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Box(
                        Fluent
                            .DataGrid(
                                Items(8),
                                s => s,
                                Columns(contents),
                                selection,
                                new DataGridOptions<string, string, int> { CurrentCell = current }
                            )
                            .Width(304)
                            .Height(228)
                    )
                    .Padding(6),
            Options(Appearance(variant)) with
            {
                Width = 320,
                Height = 240,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, Parent(app, Parent(app, Parent(app, contents[("r1", 0)].Node)))));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        if (!selected)
        {
            selection.Clear();
        }

        current.Set(new DataGridCellKey<string, int>("r2", 1));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The editing cell holds the Fluent text field, as wide and as high as the cell, with the text where the cell's text was, and
    /// the row keeps its height (the owner's form D, PR #1937's comment 8086111458).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid whose columns edit with the default editor; r1 selected and focused, the current cell (r1, 1).
    ///
    /// Steps:
    /// - F2; settle; compare the window with the golden.
    ///
    /// Expected:
    /// - The golden of the variant.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-datagrid-editing-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-datagrid-editing-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-datagrid-editing-high-contrast.png")]
    public async Task Editing_EachVariant_MatchesItsGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await StartEditingAsync(variant, 100, renders: true);
        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A sorted column's header shows the arrow of 16 at its end in the header's text color, pointing up while the rows rise and
    /// down while they fall (TableView's SortIndicator.xaml lines 21 to 60), and a header the rows are not sorted by shows none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid sorted by Name falling, then by Size rising; r1 selected and focused, the current cell (r1, 1).
    ///
    /// Steps:
    /// - Compare the window with the golden.
    ///
    /// Expected:
    /// - The golden of the variant: a down arrow on Name, an up arrow on Size, none on Kind.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-datagrid-sorted-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-datagrid-sorted-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-datagrid-sorted-high-contrast.png")]
    public async Task Sorted_EachVariant_MatchesItsGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await StartEditingAsync(
            variant,
            100,
            renders: true,
            sort: [new DataGridSort<int>(0, SortDirection.Descending), new DataGridSort<int>(1, SortDirection.Ascending)]
        );

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// Each header of a column that can filter shows Fluent's subtle small button with the Filter icon of 16 at its end, in the brand's
    /// foreground while its column filters the rows; the panel opens below the header on the popover's surface, with the search field
    /// focused, "(Select All)", the list of the column's texts checked while their rows show, and OK and Cancel; and a filter that
    /// leaves no row shows "No matching rows" in the rows' place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 480 × 480 of the grid; r1 selected and focused, the current cell (r1, 1). The scene "buttons" has no filter;
    ///   "filtered" hides "r2" in Name; "open" hides "r2" in Name and opens Name's filter with Alt+Down on its header; "empty" hides
    ///   "r0.1" to "r7.1" in Size, and its header takes the focus.
    ///
    /// Steps:
    /// - Settle; compare the window with the golden.
    ///
    /// Expected:
    /// - The golden of the scene and the variant.
    /// </remarks>
    /// <param name="scene">The scene.</param>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("buttons", ThemeVariant.Light)]
    [InlineData("buttons", ThemeVariant.Dark)]
    [InlineData("buttons", ThemeVariant.HighContrast)]
    [InlineData("filtered", ThemeVariant.Light)]
    [InlineData("filtered", ThemeVariant.Dark)]
    [InlineData("filtered", ThemeVariant.HighContrast)]
    [InlineData("open", ThemeVariant.Light)]
    [InlineData("open", ThemeVariant.Dark)]
    [InlineData("open", ThemeVariant.HighContrast)]
    [InlineData("empty", ThemeVariant.Light)]
    [InlineData("empty", ThemeVariant.Dark)]
    [InlineData("empty", ThemeVariant.HighContrast)]
    public async Task Filter_EachSceneAndVariant_MatchesItsGoldens(string scene, ThemeVariant variant)
    {
        DataGridFilter<int>[] filter = scene switch
        {
            "buttons" => [],
            "empty" => [new DataGridFilter<int>(1, new HashSet<string>(Enumerable.Range(0, 8).Select(i => $"r{i}.1"), StringComparer.Ordinal))],
            _ => [new DataGridFilter<int>(0, new HashSet<string>(["r2"], StringComparer.Ordinal))],
        };
        await using HeadlessApp app = await StartEditingAsync(variant, 100, renders: true, filter: filter, size: new Size(480, 480));
        if (scene == "open")
        {
            NodeHandle header = app.FindByRole(SemanticsRole.ColumnHeader).First(h => app.AccessibilityOf(h).Name == "Name").Node;
            _ = app.Focus(new Element(app.Tree, header));
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = app.PumpAndSettle();
        }

        string name = variant switch
        {
            ThemeVariant.Light => "light",
            ThemeVariant.Dark => "dark",
            _ => "high-contrast",
        };
        await app.MatchesGoldenAsync($"fluent-datagrid-filter-{scene}-{name}.png");
    }

    /// <summary>
    /// Fluent's panel of a column's filter names its search field "Search" (design §13.1, "絞り込み", the name
    /// <c>FilterSearchHint</c>), as the grid's own panel does, and not by its placeholder alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the Fluent grid that can filter, in en.
    ///
    /// Steps:
    /// - Focus Name's header; press Alt+Down.
    ///
    /// Expected:
    /// - The focus is in a field of role Edit named "Search".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Filter_Opened_NamesItsSearchField()
    {
        await using HeadlessApp app = await StartEditingAsync(ThemeVariant.Light, 100, renders: false, filter: []);
        NodeHandle header = app.FindByRole(SemanticsRole.ColumnHeader).First(h => app.AccessibilityOf(h).Name == "Name").Node;
        _ = app.Focus(new Element(app.Tree, header));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo focused = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));

        Assert.Equal((SemanticsRole.Edit, "Search"), (focused.Role, focused.Name));
    }

    /// <summary>
    /// The selected row shows its details below its cells, on the surface of Neutral Background 2, and the row's ground and its
    /// selection's frame stay on the cells' band, above the details (design §13.1, "行の詳細"; the owner's answer on Issue #1822's
    /// comment 8116220848); the row's line is below the details, and the rows below move down by their height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid whose rows' details are a text 12 in and 8 down; r1 selected and focused, the current cell
    ///   (r1, 1).
    ///
    /// Steps:
    /// - Compare the window with the golden.
    ///
    /// Expected:
    /// - The golden of the variant: "Details of r1" on its surface below r1's cells; no other row has details.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-datagrid-details-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-datagrid-details-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-datagrid-details-high-contrast.png")]
    public async Task RowDetails_EachVariant_MatchesItsGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await StartEditingAsync(variant, 100, renders: true, details: static look =>
            Elements.Text(() => $"Details of {look.Item.Get()}").Padding(12, 8, 12, 8)
        );

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A refused value draws a border over the cell, of 1 in #C50500 in light and in #FFFF00 in dark, and of 2 in WindowText in high
    /// contrast, whose lines are of 1 in the same color (the owner's answer, PR #1937's comment 8086112169), over the current
    /// cell's ring, and its reason in the theme's tooltip below the editor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid whose columns edit with the default editor and refuse an empty value with "Enter a size"; r1
    ///   selected and focused, the current cell (r1, 1).
    ///
    /// Steps:
    /// - F2; Ctrl+A and Backspace; Enter; settle; compare the window with the golden.
    ///
    /// Expected:
    /// - The golden of the variant.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-datagrid-invalid-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-datagrid-invalid-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-datagrid-invalid-high-contrast.png")]
    public async Task RefusedValue_EachVariant_MatchesItsGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await StartEditingAsync(variant, 100, renders: true);
        _ = app.Keyboard.Press(Key.F2);
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.Back);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The default editor stands where the cell's text was: its field starts its text's inset (its room of 12 and its border of 1)
    /// before the text, ends at the cell's line at its end, and stands in the middle of the cell's content, as the cell's text does; a row that
    /// is high because its text wraps keeps its height while it is edited and after, and no row moves (the owner's answers, PR
    /// #1937's comments 8086111458 and 8086111827).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid, light, whose columns edit with the default editor; column 1 100 wide, or 60 wide so that r1's
    ///   text "r1 longer size text" wraps; r1 selected and focused, the current cell (r1, 1).
    ///
    /// Steps:
    /// - Read the boxes of rows r0 to r3 and of (r1, 1)'s text; F2; read the rows and the field, the cell's first child; Esc; read
    ///   the rows again.
    ///
    /// Expected:
    /// - The field's left is the text's left less 13, its right the cell's right less its line of 1, its height 32, and its middle the middle of the
    ///   cell's content box (the cell less 6 above and 5 below); the rows' boxes are the same in the three readings; a wrapped r1 is
    ///   higher than 32.
    /// </remarks>
    /// <param name="width">Column 1's width.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(100f)]
    [InlineData(60f)]
    public async Task DefaultEditor_StandsWhereTheTextWas_AndTheRowKeepsItsHeight(float width)
    {
        await using HeadlessApp app = await StartEditingAsync(ThemeVariant.Light, width, renders: false);
        NodeHandle row = FocusedRow(app);
        NodeHandle cell = CellOf(app, row, 1);
        Rect[] before = Rows(app);
        Rect text = app.Frames.WindowBox(app.Tree.Nodes.GetRef(cell).FirstChild);

        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();
        Rect[] editing = Rows(app);
        Rect field = app.Frames.WindowBox(app.Tree.Nodes.GetRef(cell).FirstChild);
        Rect box = app.Frames.WindowBox(cell);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Rect[] after = Rows(app);

        Assert.Equal((text.X - 13, box.X + box.Width - 1, 32f), (field.X, field.X + field.Width, field.Height));
        Assert.Equal(box.Y + 6 + ((box.Height - 11) / 2), field.Y + (field.Height / 2), 0.01f);
        Assert.Equal(before, editing);
        Assert.Equal(before, after);
        Assert.Equal(width < 100, before[1].Height > 32);
    }

    /// <summary>
    /// In a compact grid, whose rows are 24 high, the default editor of 32 makes the editing row 32 high while it stands, and the
    /// rows below move down by 8; when the editing ends, the row is 24 again and the rows are where they were (derived from the
    /// owner's decision that an editor higher than its row makes the row higher while it stands, Issue #1822's comment 8066329112).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid, light, of the compact density, whose columns edit with the default editor; r1 selected and
    ///   focused, the current cell (r1, 1).
    ///
    /// Steps:
    /// - Read the boxes of rows r0 to r3; F2; read them; Esc; read them.
    ///
    /// Expected:
    /// - Before: r1 24 high. Editing: r0 where it was, r1 at the same top and 32 high, r2 and r3 8 lower. After: as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CompactGrid_EditingRowGrowsToTheEditor_AndBackWhenItEnds()
    {
        await using HeadlessApp app = await StartEditingAsync(
            ThemeVariant.Light,
            100,
            renders: false,
            new TableStyle { Density = TableDensity.Compact }
        );
        Rect[] before = Rows(app);

        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();
        Rect[] editing = Rows(app);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Rect[] after = Rows(app);

        Assert.Equal(24f, before[1].Height);
        Assert.Equal(before[0], editing[0]);
        Assert.Equal((before[1].Y, 32f), (editing[1].Y, editing[1].Height));
        Assert.Equal([before[2].Y + 8, before[3].Y + 8], [editing[2].Y, editing[3].Y]);
        Assert.Equal(before, after);
    }

    // A wrapped app of the grid: three columns that edit with the default editor and refuse an empty value with "Enter a size",
    // column 1 of the width given and the others 100 wide; r1's value in column 1 "r1 longer size text" when the column is narrow;
    // r1 selected and focused, the current cell (r1, 1); the grid's style given, else the default.
    /// <summary>
    /// The default editors of a column of another type than string stand in the cell as the text field does (design §13.1, "列の型
    /// ごとの既定の編集の部品"): the Fluent number box of an int's cell in editing, beside a day's cell in the date picker's form and
    /// the Fluent check boxes of a bool's cells, on and off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of a grid of three columns that edit with the defaults: Count (int), Day (DateOnly), and Done (bool, on in the
    ///   rows of an even number); r1 selected and focused, the current cell (r1, 0).
    ///
    /// Steps:
    /// - F2; settle; compare the window with the golden.
    ///
    /// Expected:
    /// - The golden of the variant.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-datagrid-typed-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-datagrid-typed-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-datagrid-typed-high-contrast.png")]
    public async Task TypedEditors_EachVariant_MatchesItsGoldens(ThemeVariant variant, string golden)
    {
        IDataGridColumn<string, int>[] columns =
        [
            new DataGridColumn<string, int, int>(
                0,
                () => Elements.Text("Count"),
                s => int.Parse(s[1..]) * 1000,
                Signal.Create(ColumnWidth.Fixed(100))
            )
            {
                Commit = static (_, _) => null,
            },
            new DataGridColumn<string, int, DateOnly>(
                1,
                () => Elements.Text("Day"),
                s => new DateOnly(2026, 12, 1 + int.Parse(s[1..])),
                Signal.Create(ColumnWidth.Fixed(100))
            )
            {
                Commit = static (_, _) => null,
            },
            new DataGridColumn<string, int, bool>(
                2,
                () => Elements.Text("Done"),
                s => int.Parse(s[1..]) % 2 == 0,
                Signal.Create(ColumnWidth.Fixed(100))
            )
            {
                Commit = static (_, _) => null,
            },
        ];
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var current = Signal.Create<DataGridCellKey<string, int>?>(null);
        HeadlessOptions options = Options(Appearance(variant)) with { Width = 320, Height = 240, Renderer = () => new WarpRenderer() };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Box(
                        Fluent
                            .DataGrid(
                                Items(8),
                                s => s,
                                Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                                selection,
                                new DataGridOptions<string, string, int> { CurrentCell = current }
                            )
                            .Width(304)
                            .Height(228)
                    )
                    .Padding(6),
            options
        );
        _ = app.PumpAndSettle();
        selection.Select("r1");
        current.Set(new DataGridCellKey<string, int>("r1", 0));
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, FocusedRow(app)));
        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static async Task<HeadlessApp> StartEditingAsync(
        ThemeVariant variant,
        float width,
        bool renders,
        TableStyle? style = null,
        IReadOnlyList<DataGridSort<int>>? sort = null,
        IReadOnlyList<DataGridFilter<int>>? filter = null,
        Size? size = null,
        Func<TableRowLook<string>, Element>? details = null
    )
    {
        string[] names = ["Name", "Size", "Kind"];
        var columns = new IDataGridColumn<string, int>[3];
        for (int i = 0; i < 3; i++)
        {
            int column = i;
            columns[i] = new DataGridColumn<string, int, string>(
                column,
                () => Elements.Text(names[column]),
                s =>
                    column == 0 ? s
                    : column == 1 && width < 100 && s == "r1" ? "r1 longer size text"
                    : $"{s}.{column}",
                Signal.Create(ColumnWidth.Fixed(column == 1 ? width : 100))
            )
            {
                Commit = static (_, value) => value.Length == 0 ? "Enter a size" : null,
            };
        }

        var selection = new SelectionModel<string>(SelectionMode.Single);
        var current = Signal.Create<DataGridCellKey<string, int>?>(null);
        Size window = size ?? new Size(320, 240);
        HeadlessOptions options = Options(Appearance(variant)) with { Width = window.Width, Height = window.Height };
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Box(
                        Fluent
                            .DataGrid(
                                Items(8),
                                s => s,
                                Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                                selection,
                                new DataGridOptions<string, string, int>
                                {
                                    CurrentCell = current,
                                    Sort = Signal.Create(sort ?? []),
                                    Filter = Signal.Create(filter ?? []),
                                    RowDetails = details,
                                },
                                style
                            )
                            .Width(window.Width - 16)
                            .Height(window.Height - 12)
                    )
                    .Padding(6),
            renders ? options with { Renderer = () => new WarpRenderer() } : options
        );
        _ = app.PumpAndSettle();
        selection.Select("r1");
        current.Set(new DataGridCellKey<string, int>("r1", 1));
        _ = app.PumpAndSettle();

        // A filter that hides every row leaves no row to focus: the grid's header takes the focus then.
        NodeHandle focused =
            filter is { Count: > 0 }
            && app.FindByRole(SemanticsRole.Row)
                .All(r => !app.AccessibilityOf(r).IsFocusable || !app.AccessibilityOf(r).States.HasFlag(SemanticsStates.Selected))
                ? app.FindByRole(SemanticsRole.ColumnHeader)[0].Node
                : FocusedRow(app);
        _ = app.Focus(new Element(app.Tree, focused));
        _ = app.PumpAndSettle();
        return app;
    }

    // The selected row, which takes the focus.
    private static NodeHandle FocusedRow(HeadlessApp app) =>
        app.FindByRole(SemanticsRole.Row)
            .First(r => app.AccessibilityOf(r).IsFocusable && app.AccessibilityOf(r).States.HasFlag(SemanticsStates.Selected))
            .Node;

    // The row's cell of a column: the node with the role GridCell at that place among the cells below the row, in the tree's order.
    private static NodeHandle CellOf(HeadlessApp app, NodeHandle row, int column)
    {
        AccessibilityTree tree = app.AccessibilityTree();
        var cells = new List<NodeHandle>();
        void Visit(NodeHandle node)
        {
            for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (tree.Find(child) is { Role: SemanticsRole.GridCell })
                {
                    cells.Add(child);
                }
                else
                {
                    Visit(child);
                }
            }
        }

        Visit(row);
        return column < cells.Count ? cells[column] : throw new InvalidOperationException($"The row has no cell {column}.");
    }

    // The window boxes of the rows r0 to r3.
    private static Rect[] Rows(HeadlessApp app) =>
        [
            .. app.FindByRole(SemanticsRole.Row)
                .Where(r => app.AccessibilityOf(r).PositionInSet is >= 1 and <= 4)
                .OrderBy(r => app.AccessibilityOf(r).PositionInSet)
                .Select(r => app.Frames.WindowBox(r.Node)),
        ];

    private static Signal<IReadOnlyList<string>> Items(int count) =>
        Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, count).Select(i => $"r{i}")]);

    // Three columns 100 wide: their headers "Name", "Size", and "Kind", and their cells the item and the column's index as text,
    // which the dictionary keeps.
    private static Signal<IReadOnlyList<TableColumn<string, int>>> Columns(Dictionary<(string Item, int Column), Element> contents)
    {
        string[] names = ["Name", "Size", "Kind"];
        return Signal.Create<IReadOnlyList<TableColumn<string, int>>>([
            .. Enumerable
                .Range(0, 3)
                .Select(i => new TableColumn<string, int>(
                    i,
                    () => Elements.Text(names[i]),
                    item =>
                    {
                        Element cell = Elements.Text(() => i == 0 ? item.Get() : $"{item.Get()}.{i}");
                        contents.TryAdd((item.Get(), i), cell);
                        return cell;
                    },
                    Signal.Create(ColumnWidth.Fixed(100))
                )),
        ]);
    }

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    /// <summary>
    /// samples/DataGrid with "--wide", which the NVDA test scrolls across (Issue #2021), announces that Name left the range of columns
    /// made only after a scroll takes it out, so the NVDA test's check of that announcement fails when the wheel moves nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root with the twelve more columns, in a window of 480 by 320, as the sample opens.
    ///
    /// Steps:
    /// - Tab to the header and Tab to the rows; at 200, 120, turn the wheel across by the case's amount.
    ///
    /// Expected:
    /// - With no turn, no announcement and the grid has every Name cell; with 2,000, the announcement "Name column: only the current
    ///   cell", and the row's active descendant is still notes.txt.
    /// </remarks>
    /// <param name="across">How far the wheel turns across, in logical pixels.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(2000)]
    public async Task Sample_Wide_AnnouncesOnlyWhenNameLeavesTheRange(int across)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => global::DataGrid.DataGridApp.Root(wide: true),
            Options(Light) with
            {
                Width = 480,
                Height = 320,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        app.Keyboard.Press(Key.Tab);
        app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        app.Pointer.Move(200, 120);
        if (across > 0)
        {
            app.Pointer.Wheel(new Vector2(across, 0));
        }

        _ = app.PumpAndSettle();

        bool announced = app.Announcements.Any(static told => told.Message == "Name column: only the current cell");
        Assert.Equal(across > 0, announced);
        Element current = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).ActiveDescendant;
        Assert.Equal("notes.txt", app.AccessibilityOf(current).Name);
    }

    private static InnerRing? RingOf(HeadlessApp app, NodeHandle node) =>
        app.Tree.Nodes.GetRef(node).Visual?.States?.Group?.Focus?.Focused?.InnerRing;

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;
}
