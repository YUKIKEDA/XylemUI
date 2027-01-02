using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What F2 tells a screen reader on a data grid's cell that cannot be edited (row DG1h, design §13.1, "読むだけのセル", the owner's answer on
// PR #1937's comment 8088014123) over a headless window. The grid has the rows "r0" to "r2" and the columns, 100 wide: 0 edits r0 alone
// (CanEdit), 1 holds a value and has no commit, 2 is a TableColumn that only shows its cells, 3 is a
// check box that edits, and 4 a check box whose column refuses every row.
public sealed class DataGridReadOnlyNoticeTests
{
    /// <summary>
    /// F2 on a cell that cannot be edited is announced once and starts no editing; on one that can, and on a check box that turns, nothing
    /// is announced.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, the cell of the case current.
    ///
    /// Steps:
    /// - F2; read the announcements and whether the row keeps the focus, which an editor would take.
    ///
    /// Expected:
    /// - "Read-only", with the normal priority, and the row's focus for a cell of the columns 1, 2 and 4 and for (r1, 0); nothing and an
    ///   editor for (r0, 0); nothing and the row's focus for the check box that edits.
    /// </remarks>
    /// <param name="row">The current cell's row.</param>
    /// <param name="column">The current cell's column.</param>
    /// <param name="announced">Whether F2 is announced.</param>
    /// <param name="edits">Whether F2 starts the editing.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("r0", 0, false, true)]
    [InlineData("r1", 0, true, false)]
    [InlineData("r0", 1, true, false)]
    [InlineData("r0", 2, true, false)]
    [InlineData("r0", 3, false, false)]
    [InlineData("r0", 4, true, false)]
    public async Task F2_IsAnnounced_OnACellThatCannotBeEdited(string row, int column, bool announced, bool edits)
    {
        var current = Signal.Create<DataGridCellKey<string, int>?>(null);
        await using HeadlessApp app = await StartAsync(current);
        current.Set(new DataGridCellKey<string, int>(row, column));
        _ = app.PumpAndSettle();
        NodeHandle before = app.Tree.MainWindow.Focus.Focused;

        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();

        Assert.Equal(announced ? [new HeadlessAnnouncement("Read-only", AnnouncePriority.Normal)] : [], app.Announcements);
        Assert.Equal(edits, app.Tree.MainWindow.Focus.Focused != before);
    }

    /// <summary>
    /// F2 held on a read-only cell is announced once, and F2 pressed again after a pause is announced again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 1) current, whose column has no commit.
    ///
    /// Steps:
    /// - F2 three times with no time between; a second passes; read the number of announcements. F2; read it.
    ///
    /// Expected:
    /// - 1, then 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F2_Held_IsAnnouncedOnce()
    {
        var current = Signal.Create<DataGridCellKey<string, int>?>(null);
        await using HeadlessApp app = await StartAsync(current);
        current.Set(new DataGridCellKey<string, int>("r0", 1));
        _ = app.PumpAndSettle();

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.F2);
        }

        app.Pump(TimeSpan.FromSeconds(1));
        int held = app.Announcements.Count;
        _ = app.Keyboard.Press(Key.F2);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 2), (held, app.Announcements.Count));
    }

    private static async Task<HeadlessApp> StartAsync(Signal<DataGridCellKey<string, int>?> current)
    {
        string[] rows = ["r0", "r1", "r2"];
        IDataGridColumn<string, int>[] columns =
        [
            new DataGridColumn<string, int, string>(0, () => Box().Height(20), static row => row, Signal.Create(ColumnWidth.Fixed(100)))
            {
                Commit = static (_, _) => null,
                CanEdit = static row => row == "r0",
            },
            new DataGridColumn<string, int, string>(1, () => Box().Height(20), static row => row, Signal.Create(ColumnWidth.Fixed(100))),
            new TableColumn<string, int>(2, () => Box().Height(20), static _ => Box().Width(50).Height(20), Signal.Create(ColumnWidth.Fixed(100))),
            new DataGridColumn<string, int, bool>(3, () => Box().Height(20), static _ => true, Signal.Create(ColumnWidth.Fixed(100)))
            {
                Commit = static (_, _) => null,
            },
            new DataGridColumn<string, int, bool>(4, () => Box().Height(20), static _ => true, Signal.Create(ColumnWidth.Fixed(100)))
            {
                Commit = static (_, _) => null,
                CanEdit = static _ => false,
            },
        ];
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DataGrid(
                    Signal.Create<IReadOnlyList<string>>(rows),
                    static row => row,
                    Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                    new SelectionModel<string>(SelectionMode.Single),
                    new DataGridOptions<string, string, int> { CurrentCell = current }
                )
                .Width(550)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.Row).First(row => app.AccessibilityOf(row).IsFocusable));
        _ = app.PumpAndSettle();
        return app;
    }
}
