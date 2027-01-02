using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Table;

/// <summary>
/// The app of the check of row B4's table with a screen reader (design §13.1, "Table"; Issue #1460): a table of four files with the
/// columns Name, Kind, and Size, one of whose sizes is empty, so that what a screen reader reads at each row can be compared with the
/// rows' cells. The table is the Fluent one (row B4's 13c), so that the check also reads the rows through the theme's looks.
/// It also shows a tree table of folders and a table with no rows, for the check of the box of the rows (row AX9, Issue #2455).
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

    // The folders of the tree table, and the files in Documents.
    private static readonly FileRow[] Folders = [new("Documents", "Folder", string.Empty), new("Music", "Folder", string.Empty)];
    private static readonly FileRow[] InDocuments = [new("notes.txt", "Text", "4 KB"), new("photo.png", "Image", "2 MB")];

    /// <summary>
    /// Makes the root: the table of the files, the tree table of the folders, or the table with no rows.
    /// </summary>
    /// <param name="view">What the window shows.</param>
    /// <returns>The column.</returns>
    public static Element Root(TableView view) =>
        Column(
                view switch
                {
                    TableView.Tree => FolderTree(),
                    TableView.Empty => Fluent.Table(
                        Signal.Create<IReadOnlyList<FileRow>>([]),
                        static file => file.Name,
                        Signal.Create<IReadOnlyList<TableColumn<FileRow, string>>>([TextColumn("Name", static file => file.Name)]),
                        new SelectionModel<string>(SelectionMode.Single)
                    ),
                    _ => Files(new SelectionModel<string>(SelectionMode.Single)),
                }
            )
            .Width(420)
            .Height(200)
            .Padding(24);

    /// <summary>
    /// Makes the Fluent table of the files: a header and a cell of text in each column, 140 wide.
    /// </summary>
    /// <param name="selection">The selection of the rows, by the files' names.</param>
    /// <returns>The table.</returns>
    public static Element Files(SelectionModel<string> selection) =>
        Fluent.Table(
            Signal.Create<IReadOnlyList<FileRow>>(Rows),
            static file => file.Name,
            Signal.Create<IReadOnlyList<TableColumn<FileRow, string>>>([
                TextColumn("Name", static file => file.Name),
                TextColumn("Kind", static file => file.Kind),
                TextColumn("Size", static file => file.Size),
            ]),
            selection
        );

    /// <summary>
    /// Makes the Fluent tree table of the folders Documents and Music, Documents open on notes.txt and photo.png, with the columns
    /// Name and Kind.
    /// </summary>
    /// <returns>The tree table.</returns>
    public static Element FolderTree()
    {
        var none = Signal.Create<IReadOnlyList<FileRow>>([]);
        var inDocuments = Signal.Create<IReadOnlyList<FileRow>>(InDocuments);
        return Fluent.TreeTable(
            Signal.Create<IReadOnlyList<FileRow>>(Folders),
            static file => file.Name,
            file => file.Name == "Documents" ? inDocuments : none,
            static file => file.Kind == "Folder",
            Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Documents" }),
            Signal.Create<IReadOnlyList<TableColumn<FileRow, string>>>([
                TextColumn("Name", static file => file.Name),
                TextColumn("Kind", static file => file.Kind),
            ]),
            new SelectionModel<string>(SelectionMode.Single),
            static file => file.Name
        );
    }

    // A column of text from a file, under a header of the column's key; the Fluent table pads the cells and the headers.
    private static TableColumn<FileRow, string> TextColumn(string key, Func<FileRow, string> text) =>
        new(key, () => Text(key), item => Text(() => text(item.Get())), Signal.Create(ColumnWidth.Fixed(140)));

    /// <summary>
    /// A row of the table: a file.
    /// </summary>
    /// <param name="Name">The file's name, the row's key.</param>
    /// <param name="Kind">The file's kind.</param>
    /// <param name="Size">The file's size; empty for a folder.</param>
    public sealed record FileRow(string Name, string Kind, string Size);
}
