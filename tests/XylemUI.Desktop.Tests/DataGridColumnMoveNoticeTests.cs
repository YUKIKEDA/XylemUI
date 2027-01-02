using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What a screen reader is told when the user moves a data grid's column (row DG1h, design §13.1, "列の順", the owner's answers on Issue
// #1822's comment 8088014485 and Issue #2360's comment 8287417814) over a headless window. The grid has two rows and the columns Name,
// Kind, Size, Date, and Owner, each 100 wide, which the app moves as the grid asks unless the test refuses.
public sealed class DataGridColumnMoveNoticeTests
{
    private static readonly string[] Keys = ["Name", "Kind", "Size", "Date", "Owner"];

    /// <summary>
    /// A move by the keys is announced with the column's name, its new place, and the count of the columns; while the keys are held, the
    /// first move is announced, and the last once they rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Name's header focused.
    ///
    /// Steps:
    /// - Control+Shift+Right three times with no time between; read the announcements. A second passes; read them.
    ///
    /// Expected:
    /// - "Moved Name to column 2 of 5" alone, with the normal priority; then "Moved Name to column 4 of 5" after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_AnnounceTheFirstMoveAndTheLast()
    {
        var columns = Columns();
        await using HeadlessApp app = await StartAsync(columns, (key, to) => Move(columns, key, to));
        _ = app.Focus(app.FindByRole(SemanticsRole.ColumnHeader, "Name").Single());
        _ = app.PumpAndSettle();

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Shift);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }

        HeadlessAnnouncement[] held = [.. app.Announcements];
        app.Pump(TimeSpan.FromSeconds(1));

        var first = new HeadlessAnnouncement("Moved Name to column 2 of 5", AnnouncePriority.Normal);
        Assert.Equal([first], held);
        Assert.Equal([first, new HeadlessAnnouncement("Moved Name to column 4 of 5", AnnouncePriority.Normal)], app.Announcements);
    }

    /// <summary>
    /// A move by a drag is announced at the drop and not during the drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The columns in their first order.
    ///
    /// Steps:
    /// - Drag Name's header 220 to the right, over Size; read the announcements. Release; read them.
    ///
    /// Expected:
    /// - None; then "Moved Name to column 3 of 5".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_IsAnnouncedAtTheDrop()
    {
        var columns = Columns();
        await using HeadlessApp app = await StartAsync(columns, (key, to) => Move(columns, key, to));
        Rect box = app.Frames.WindowBox(app.FindByRole(SemanticsRole.ColumnHeader, "Name").Single().Node);
        (int x, int y) = ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Move(x + 10, y);
        app.Pointer.Move(x + 220, y);
        _ = app.PumpAndSettle();
        int dragged = app.Announcements.Count;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(0, dragged);
        Assert.Equal([new HeadlessAnnouncement("Moved Name to column 3 of 5", AnnouncePriority.Normal)], app.Announcements);
    }

    /// <summary>
    /// Nothing is announced when the app does not move the column, nor when the app moves one that the user did not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that leaves its columns as they are; Name's header focused.
    ///
    /// Steps:
    /// - Control+Shift+Right; a second passes. The app moves Owner to the start, then Name to index 1 by itself.
    ///
    /// Expected:
    /// - One request; no announcement.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoMoveOfTheUsers_IsNotAnnounced()
    {
        int requests = 0;
        var columns = Columns();
        await using HeadlessApp app = await StartAsync(columns, (_, _) => requests++);
        _ = app.Focus(app.FindByRole(SemanticsRole.ColumnHeader, "Name").Single());
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Shift);
        app.Pump(TimeSpan.FromSeconds(1));
        Move(columns, "Owner", 0);
        _ = app.PumpAndSettle();
        Move(columns, "Name", 0);
        _ = app.PumpAndSettle();
        Move(columns, "Name", 1);
        _ = app.PumpAndSettle();

        Assert.Equal(1, requests);
        Assert.Empty(app.Announcements);
    }

    private static Signal<IReadOnlyList<IDataGridColumn<string, string>>> Columns() =>
        Signal.Create<IReadOnlyList<IDataGridColumn<string, string>>>([
            .. Keys.Select(key => new DataGridColumn<string, string, string>(
                key,
                () => Elements.Text(key),
                static row => row,
                Signal.Create(ColumnWidth.Fixed(100))
            )),
        ]);

    private static void Move(Signal<IReadOnlyList<IDataGridColumn<string, string>>> columns, string key, int to)
    {
        List<IDataGridColumn<string, string>> list = [.. columns.Get()];
        IDataGridColumn<string, string> moved = list.First(column => column.Key == key);
        _ = list.Remove(moved);
        list.Insert(to, moved);
        columns.Set(list);
    }

    private static async Task<HeadlessApp> StartAsync(Signal<IReadOnlyList<IDataGridColumn<string, string>>> columns, Action<string, int> requested)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DataGrid(
                    Signal.Create<IReadOnlyList<string>>(["r0", "r1"]),
                    static row => row,
                    columns,
                    new SelectionModel<string>(SelectionMode.Single),
                    new DataGridOptions<string, string, string> { MoveColumnRequested = requested }
                )
                .Width(550)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        return app;
    }
}
