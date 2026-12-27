// A window with a Fluent data grid of five columns that edit (DataGridSize.csproj).
using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace DataGridSize;

internal static class Program
{
    private static readonly Row[] Rows = [new(1, 0.5, new DateTime(2026, 12, 26), "a", false), new(2, 1.5, new DateTime(2026, 12, 27), "b", true)];

    [STAThread]
    private static int Main() => XylemApp.Run(View, new WindowOptions("DataGridSize", 640, 360));

    private static Element View() =>
        Fluent.DataGrid(
            Signal.Create<IReadOnlyList<Row>>(Rows),
            static row => row.Id,
            Signal.Create<IReadOnlyList<IDataGridColumn<Row, int>>>(Columns()),
            new SelectionModel<int>(SelectionMode.Single)
        );

#if TYPED
    private static IDataGridColumn<Row, int>[] Columns() =>
        [
            Column(0, static row => row.Id),
            Column(1, static row => row.Ratio),
            Column(2, static row => row.At),
            Column(3, static row => row.Name),
            Column(4, static row => row.Done),
        ];
#else
    private static IDataGridColumn<Row, int>[] Columns() =>
        [
            Column(0, static row => row.Name),
            Column(1, static row => row.Name),
            Column(2, static row => row.Name),
            Column(3, static row => row.Name),
            Column(4, static row => row.Name),
        ];
#endif

    // A column that edits: the commit accepts the value and keeps nothing.
    private static DataGridColumn<Row, int, TValue> Column<TValue>(int key, Func<Row, TValue> value) =>
        new(key, () => Text("Column"), value, Signal.Create(ColumnWidth.Fixed(120))) { Commit = static (_, _) => null };

    private sealed record Row(int Id, double Ratio, DateTime At, string Name, bool Done);
}
