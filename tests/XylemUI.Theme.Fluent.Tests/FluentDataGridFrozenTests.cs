using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The look of a Fluent data grid whose first column is frozen (row DG1d, design §3.4, "先頭の列の固定"), in a window of 320 by 240: a grid
// of 304 by 228 at (6, 6) with six columns 100 wide.
public sealed class FluentDataGridFrozenTests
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
    /// A grid scrolled across draws its frozen column at its start, and the other columns end at the frozen one's end: in the header, in
    /// the selected row, and in the row under the pointer, with no line or shadow of its own at that edge (the owner's answer, Issue
    /// #2021's comment 8087789248). The current cell's ring is cut there too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the grid with one frozen column; r1 selected and focused, the current cell (r1, 2).
    ///
    /// Steps:
    /// - Scroll to 130 across, which puts column 2 from 30 before the frozen column's end; move the pointer to r3; settle; compare the
    ///   window with the golden.
    ///
    /// Expected:
    /// - The golden of the variant.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-datagrid-frozen-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-datagrid-frozen-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-datagrid-frozen-high-contrast.png")]
    public async Task ScrolledAcross_EachVariant_MatchesItsGoldens(ThemeVariant variant, string golden)
    {
        string[] names = ["Name", "Size", "Kind", "Owner", "Folder", "Changed"];
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var current = Signal.Create<DataGridCellKey<string, int>?>(null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Box(
                        Fluent
                            .DataGrid(
                                Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 8).Select(i => $"r{i}")]),
                                s => s,
                                Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>([
                                    .. names.Select(
                                        (name, i) =>
                                            new DataGridColumn<string, int, string>(
                                                i,
                                                () => Elements.Text(name),
                                                s => i == 0 ? s : $"{name} {s}",
                                                Signal.Create(ColumnWidth.Fixed(100))
                                            )
                                    ),
                                ]),
                                selection,
                                new DataGridOptions<string, string, int> { CurrentCell = current, FrozenCount = Signal.Create(1) }
                            )
                            .Width(304)
                            .Height(228)
                    )
                    .Padding(6),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 320,
                Height = 240,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        selection.Select("r1");
        current.Set(new DataGridCellKey<string, int>("r1", 2));
        Element row = app.FindByRole(SemanticsRole.Row)
            .First(r => app.AccessibilityOf(r).IsFocusable && app.AccessibilityOf(r).PositionInSet == 2);
        _ = app.Focus(row);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Right);
        _ = app.Keyboard.Press(Key.Left);
        _ = app.PumpAndSettle();
        app.Tree.ScrollStateOf(app.Tree.Nodes.GetRef(row.Node).Parent)!.ScrollTo(new System.Numerics.Vector2(130, 0));
        app.Pointer.Move(200, 6 + 32 + (3 * 32) + 16);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }
}
