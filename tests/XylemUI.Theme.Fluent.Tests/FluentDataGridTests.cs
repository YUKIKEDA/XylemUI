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
    /// A refused value draws a border of 1 over the cell, #C50500 in light, #FFFF00 in dark, and WindowText in high contrast, over the
    /// current cell's ring, and its reason in the theme's tooltip below the editor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid whose column 1 edits with a Fluent text field and refuses an empty value with "Enter a size"; r1
    ///   selected and focused, the current cell (r1, 1).
    ///
    /// Steps:
    /// - F2; empty the value; Enter; settle; compare the window with the golden.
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
        string[] names = ["Name", "Size", "Kind"];
        Signal<string>? editing = null;
        var columns = new IDataGridColumn<string, int>[3];
        for (int i = 0; i < 3; i++)
        {
            int column = i;
            columns[i] = new DataGridColumn<string, int, string>(
                column,
                () => Elements.Text(names[column]),
                s => column == 0 ? s : $"{s}.{column}",
                Signal.Create(ColumnWidth.Fixed(100))
            )
            {
                Commit = static (_, value) => value.Length == 0 ? "Enter a size" : null,
                Editor = look =>
                {
                    editing = look.Value;
                    return Fluent.TextField(look.Value);
                },
            };
        }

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
                                Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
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
        selection.Select("r1");
        current.Set(new DataGridCellKey<string, int>("r1", 1));
        _ = app.PumpAndSettle();
        _ = app.Focus(
            app.FindByRole(SemanticsRole.Row)
                .First(r => app.AccessibilityOf(r).IsFocusable && app.AccessibilityOf(r).States.HasFlag(SemanticsStates.Selected))
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();
        editing!.Set(string.Empty);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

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

    private static InnerRing? RingOf(HeadlessApp app, NodeHandle node) =>
        app.Tree.Nodes.GetRef(node).Visual?.States?.Group?.Focus?.Focused?.InnerRing;

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;
}
