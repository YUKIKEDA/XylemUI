using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace DataGrid;

/// <summary>
/// The app of the check of row DG1's data grid with a screen reader (design §13.1, "編集できる表", "キーボードのフォーカス"): a grid of
/// four files with the columns Name, Kind, and Size, so that what a screen reader reads at each move of the current cell can be
/// compared with the cells, and what it reads in the filter of the rows by a header (row DG1c). The grid is the Fluent one, whose
/// current cell draws the focus ring: the check reads its roles and its focus, which the look does not change. Its columns move by
/// their headers, so that what is read of a move can be checked too. With "--wide", twelve more columns follow, so that the grid
/// scrolls across and its current cell can be scrolled out of the range of columns it makes (design §3.4, "2 軸の仮想化の残り"): the
/// check of the current cell that the grid keeps there. Then the window announces "Name column: only the current cell" when the grid
/// lets go of the other cells of Name, so that the check knows the column left the range.
/// </summary>
public static class DataGridApp
{
    // The count of the columns that "--wide" adds.
    private const int MoreColumns = 12;

    // What the wide grid announces when the Name column has left the range of columns it makes.
    private const string OnlyTheCurrentName = "Name column: only the current cell";

    // The rows: a file's name, its kind, and its size.
    private static readonly FileRow[] Rows =
    [
        new("notes.txt", "Text", "4 KB"),
        new("photo.png", "Image", "2 MB"),
        new("Reports", "Folder", "1 KB"),
        new("song.mp3", "Audio", "5 MB"),
    ];

    /// <summary>
    /// Makes the root: the grid of the files, with twelve more columns when wide.
    /// </summary>
    /// <param name="wide">Whether the grid has the twelve more columns, "Note 1" to "Note 12", each a file's name and the column's number.</param>
    /// <returns>The column.</returns>
    public static Element Root(bool wide)
    {
        // The Name cells the grid has made: the announcement comes when only the current one is left.
        IAnnouncer announcer = Announcer.Current.Use();
        int made = 0;
        Element NameCell(IReadOnlySignal<FileRow> item)
        {
            made++;
            Scope.OnCleanup(() =>
            {
                if (--made == 1)
                {
                    announcer.Announce(OnlyTheCurrentName);
                }
            });
            return Text(() => item.Get().Name);
        }

        return Column(Files(new SelectionModel<string>(SelectionMode.Single), wide, wide ? NameCell : null).Width(420).Height(200)).Padding(24);
    }

    /// <summary>
    /// Makes the grid of the files: a header and a cell of text in each column, 140 wide, with the columns "Note 1" to "Note 12" after
    /// Size when wide.
    /// </summary>
    /// <param name="selection">The selection of the rows, by the files' names.</param>
    /// <param name="wide">Whether the grid has the twelve more columns.</param>
    /// <param name="nameCell">The cell of the Name column, or <see langword="null"/> for a text of the file's name.</param>
    /// <returns>The grid.</returns>
    public static Element Files(SelectionModel<string> selection, bool wide, Func<IReadOnlySignal<FileRow>, Element>? nameCell = null)
    {
        List<IDataGridColumn<FileRow, string>> columns =
        [
            nameCell is null
                ? TextColumn("Name", static file => file.Name)
                : new TableColumn<FileRow, string>("Name", static () => Text("Name"), nameCell, Signal.Create(ColumnWidth.Fixed(140))),
            TextColumn("Kind", static file => file.Kind),
            TextColumn("Size", static file => file.Size),
        ];
        for (int k = 1; wide && k <= MoreColumns; k++)
        {
            string number = k.ToString(System.Globalization.CultureInfo.InvariantCulture);
            columns.Add(TextColumn("Note " + number, file => file.Name + " " + number));
        }

        Signal<IReadOnlyList<IDataGridColumn<FileRow, string>>> shown = Signal.Create<IReadOnlyList<IDataGridColumn<FileRow, string>>>(columns);
        return Fluent.DataGrid(
            Signal.Create<IReadOnlyList<FileRow>>(Rows),
            static file => file.Name,
            shown,
            selection,
            new DataGridOptions<FileRow, string, string>
            {
                MoveColumnRequested = (key, index) =>
                {
                    List<IDataGridColumn<FileRow, string>> list = [.. shown.Get()];
                    int from = list.FindIndex(column => column.Key == key);
                    IDataGridColumn<FileRow, string> moved = list[from];
                    list.RemoveAt(from);
                    list.Insert(index, moved);
                    shown.Set(list);
                },
            }
        );
    }

    // A column of text from a file, under a header of the column's key, which sorts and filters the rows by the text.
    private static DataGridColumn<FileRow, string, string> TextColumn(string key, Func<FileRow, string> text) =>
        new(key, () => Text(key), text, Signal.Create(ColumnWidth.Fixed(140)));

    /// <summary>
    /// A row of the grid: a file.
    /// </summary>
    /// <param name="Name">The file's name, the row's key.</param>
    /// <param name="Kind">The file's kind.</param>
    /// <param name="Size">The file's size.</param>
    public sealed record FileRow(string Name, string Kind, string Size);
}
