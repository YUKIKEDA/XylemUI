using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the tree, table, tree table, and column view pages (design §13.1, "一覧とデータ").
/// </summary>
internal static class TableSamples
{
    // The folders and their children; a name that is not a key is a file.
    private static readonly Dictionary<string, string[]> Folders = new()
    {
        ["Documents"] = ["Work", "Letters", "Notes.txt"],
        ["Work"] = ["Plan.docx", "Budget.xlsx"],
        ["Letters"] = ["To Alex.docx"],
        ["Pictures"] = ["Trips", "Cat.png"],
        ["Trips"] = ["Beach.jpg", "Hills.jpg"],
        ["Music"] = ["Song.mp3"],
    };

    private static readonly string[] Roots = ["Documents", "Pictures", "Music"];

    private static readonly Person[] Staff =
    [
        new("Alex Kim", "Design", 34),
        new("Sam Lee", "Sales", 28),
        new("Riley Chen", "Support", 41),
        new("Jordan Park", "Design", 25),
        new("Casey Wong", "Sales", 37),
        new("Morgan Diaz", "Support", 30),
    ];

    /// <summary>
    /// Makes a tree of folders and files, with the first folder open.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Files()
    {
        return FolderTree(SelectionMode.Single).Width(280).Height(280);
    }

    /// <summary>
    /// Makes a tree of folders and files, of which the user checks any number.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Checked()
    {
        return FolderTree(SelectionMode.Multiple).Width(280).Height(280);
    }

    /// <summary>
    /// Makes a table of people with their names, teams, and ages.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element People()
    {
        return Fluent
            .Table(
                Signal.Create<IReadOnlyList<Person>>(Staff),
                static p => p.Name,
                Signal.Create<IReadOnlyList<TableColumn<Person, string>>>(PeopleColumns(null)),
                new SelectionModel<string>(SelectionMode.Single)
            )
            .Width(440)
            .Height(226);
    }

    /// <summary>
    /// Makes a table of people whose headers sort the rows by their column, the other way on a second press.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Sorted()
    {
        var order = Signal.Create(("Name", true));
        var rows = Computed.Create<IReadOnlyList<Person>>(() =>
        {
            (string column, bool up) = order.Get();
            Func<Person, IComparable> by = column switch
            {
                "Team" => static p => p.Team,
                "Age" => static p => p.Age,
                _ => static p => p.Name,
            };
            return up ? [.. Staff.OrderBy(by)] : [.. Staff.OrderByDescending(by)];
        });
        return Fluent
            .Table(
                rows,
                static p => p.Name,
                Signal.Create<IReadOnlyList<TableColumn<Person, string>>>(PeopleColumns(order)),
                new SelectionModel<string>(SelectionMode.Single)
            )
            .Width(440)
            .Height(226);
    }

    /// <summary>
    /// Makes a table of teams whose rows open to the people in them.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Teams()
    {
        Person[] teams = [.. Staff.Select(static p => p.Team).Distinct().Select(static t => new Person(t, t, 0))];
        var none = Signal.Create<IReadOnlyList<Person>>([]);
        return Fluent
            .TreeTable(
                Signal.Create<IReadOnlyList<Person>>(teams),
                static p => p.Name,
                p => p.Age == 0 ? Signal.Create<IReadOnlyList<Person>>([.. Staff.Where(q => q.Team == p.Team)]) : none,
                static p => p.Age == 0,
                Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Design" }),
                Signal.Create<IReadOnlyList<TableColumn<Person, string>>>([
                    TextColumn("Name", 200, static p => p.Name),
                    TextColumn("Age", 100, static p => p.Age == 0 ? string.Empty : p.Age.ToString()),
                ]),
                new SelectionModel<string>(SelectionMode.Single),
                static p => p.Name
            )
            .Width(302)
            .Height(226);
    }

    /// <summary>
    /// Makes a column view of the folders, each open folder's children in the next column, with the path shown above it.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Browse()
    {
        var path = Signal.Create<IReadOnlyList<string>>(["Documents", "Work"]);
        return Column(
                Text(() => string.Join(" / ", path.Get())),
                Fluent
                    .ColumnView(
                        Signal.Create<IReadOnlyList<string>>(Roots),
                        static s => s,
                        Children,
                        Folders.ContainsKey,
                        path,
                        static s => s,
                        static look => Text(() => look.Item.Get())
                    )
                    .Width(600)
                    .Height(240)
            )
            .Gap(8)
            .AlignItems(AlignItems.FlexStart);
    }

    private static Element FolderTree(SelectionMode mode) =>
        Fluent.Tree(
            Signal.Create<IReadOnlyList<string>>(Roots),
            static s => s,
            Children,
            Folders.ContainsKey,
            Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Documents" }),
            new SelectionModel<string>(mode),
            static s => s,
            static look =>
                Row(
                        Primitive.Icon(Folders.ContainsKey(look.Item.Get()) ? FluentIcons.Folder20Regular : FluentIcons.Document20Regular),
                        Text(() => look.Item.Get())
                    )
                    .Gap(8)
                    .AlignItems(AlignItems.Center)
        );

    private static IReadOnlySignal<IReadOnlyList<string>> Children(string folder) =>
        Signal.Create<IReadOnlyList<string>>(Folders.TryGetValue(folder, out string[]? kids) ? kids : []);

    // The name, team, and age columns; with an order, each header is a button that sorts by its column.
    private static TableColumn<Person, string>[] PeopleColumns(Signal<(string Column, bool Up)>? order) =>
        [
            TextColumn("Name", 180, static p => p.Name, order),
            TextColumn("Team", 140, static p => p.Team, order),
            TextColumn("Age", 118, static p => p.Age.ToString(), order),
        ];

    private static TableColumn<Person, string> TextColumn(
        string name,
        float width,
        Func<Person, string> text,
        Signal<(string Column, bool Up)>? order = null
    ) =>
        new(
            name,
            order is null ? () => Text(name) : () => SortHeader(name, order),
            item => Text(() => text(item.Get())),
            Signal.Create(ColumnWidth.Fixed(width))
        );

    // A header that sorts by its column: its name and, while it sorts, an arrow of the order. 提案 (the recommended option of the
    // question sent with the pictures): a small subtle button in the header, for the read-only table has no sorting of its own.
    private static Element SortHeader(string name, Signal<(string Column, bool Up)> order) =>
        Fluent.Button(
            Row(
                    Text(name),
                    Text(() =>
                        order.Get().Column != name ? string.Empty
                        : order.Get().Up ? "\u2191"
                        : "\u2193"
                    )
                )
                .Gap(4)
                .AlignItems(AlignItems.Center),
            () => order.Set((name, order.Get().Column != name || !order.Get().Up)),
            ButtonAppearance.Subtle,
            size: ButtonSize.Small
        );

    /// <summary>
    /// A person of the samples.
    /// </summary>
    /// <param name="Name">The name, also the person's key.</param>
    /// <param name="Team">The team.</param>
    /// <param name="Age">The age; 0 for a row of a team.</param>
    internal sealed record Person(string Name, string Team, int Age);
}
