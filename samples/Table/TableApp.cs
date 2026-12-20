using XylemUI;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace Table;

/// <summary>
/// The app of the check of row B4's table with a screen reader (design §13.1, "Table"; Issue #1460): a table of four files with the
/// columns Name, Kind, and Size, one of whose sizes is empty, so that what a screen reader reads at each row can be compared with the
/// rows' cells.
/// </summary>
public static class TableApp
{
    // The rows: a file's name, its kind, and its size; the folder has no size.
    private static readonly FileRow[] Rows =
    [
        new("notes.txt", "Text", "4 KB"),
        new("photo.png", "Image", "2 MB"),
        new("Reports", "Folder", string.Empty),
        new("song.mp3", "Audio", "5 MB"),
    ];

    /// <summary>
    /// Makes the root: the table of the files.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root() => Column(Files(new SelectionModel<string>(SelectionMode.Single)).Width(420).Height(200)).Padding(24);

    /// <summary>
    /// Makes the table of the files: a header and a cell of text in each column, 140 wide.
    /// </summary>
    /// <param name="selection">The selection of the rows, by the files' names.</param>
    /// <returns>The table.</returns>
    public static Element Files(SelectionModel<string> selection) =>
        Primitive.Table(
            Signal.Create<IReadOnlyList<FileRow>>(Rows),
            static file => file.Name,
            Signal.Create<IReadOnlyList<TableColumn<FileRow, string>>>([
                TextColumn("Name", static file => file.Name),
                TextColumn("Kind", static file => file.Kind),
                TextColumn("Size", static file => file.Size),
            ]),
            selection
        );

    // A column of text from a file, under a header of the column's key.
    private static TableColumn<FileRow, string> TextColumn(string key, Func<FileRow, string> text) =>
        new(key, () => Box(Text(key)).Padding(8, 4), item => Box(Text(() => text(item.Get()))).Padding(8, 4), Signal.Create(ColumnWidth.Fixed(140)));

    /// <summary>
    /// A row of the table: a file.
    /// </summary>
    /// <param name="Name">The file's name, the row's key.</param>
    /// <param name="Kind">The file's kind.</param>
    /// <param name="Size">The file's size; empty for a folder.</param>
    public sealed record FileRow(string Name, string Kind, string Size);
}
