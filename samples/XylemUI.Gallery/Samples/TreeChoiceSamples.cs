using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the tree select, cascader, and transfer pages (design §13.1, "選ぶ").
/// </summary>
internal static class TreeChoiceSamples
{
    private static readonly Folder[] Folders =
    [
        new("Documents", new Folder("Reports"), new Folder("Letters")),
        new("Pictures", new Folder("Photos"), new Folder("Screenshots")),
        new("Music"),
    ];

    private static readonly Folder[] Places =
    [
        new("Kanto", new Folder("Tokyo", new Folder("Shibuya"), new Folder("Shinjuku")), new Folder("Kanagawa", new Folder("Yokohama"))),
        new("Kansai", new Folder("Osaka", new Folder("Kita")), new Folder("Kyoto", new Folder("Higashiyama"))),
    ];

    /// <summary>
    /// Makes a select that chooses one folder of a tree, and a line of the chosen one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element OneFolder()
    {
        var folder = Signal.Create("Documents");
        return Column(
                Box(
                        Fluent.TreeSelect(
                            Signal.Create<IReadOnlyList<Folder>>(Folders),
                            static f => f.Name,
                            static f => Signal.Create<IReadOnlyList<Folder>>(f.Folders),
                            static f => f.Folders.Length > 0,
                            folder,
                            static f => f.Name,
                            static look => Text(() => look.Item.Get().Name)
                        )
                    )
                    .Width(240),
                Text(() => "Folder: " + folder.Get())
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a select that checks any folders of a tree, each shown as a tag.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element ManyFolders()
    {
        var folders = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Photos", "Music" });
        return Box(
                Fluent.TreeMultiSelect(
                    Signal.Create<IReadOnlyList<Folder>>(Folders),
                    static f => f.Name,
                    static f => Signal.Create<IReadOnlyList<Folder>>(f.Folders),
                    static f => f.Folders.Length > 0,
                    folders,
                    static f => f.Name,
                    static look => Text(() => look.Item.Get().Name),
                    static f => Text(f.Name)
                )
            )
            .Width(320);
    }

    /// <summary>
    /// Makes a cascader that chooses a city through its region and its prefecture.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Cascader()
    {
        var path = Signal.Create<IReadOnlyList<string>>(["Kanto", "Tokyo", "Shibuya"]);
        return Column(
                Box(
                        Fluent.Cascader(
                            Signal.Create<IReadOnlyList<Folder>>(Places),
                            static p => p.Name,
                            static p => Signal.Create<IReadOnlyList<Folder>>(p.Folders),
                            static p => p.Folders.Length > 0,
                            path,
                            static p => p.Name,
                            static look => Text(() => look.Item.Get().Name)
                        )
                    )
                    .Width(280),
                Text(() => "Path: " + string.Join(" / ", path.Get()))
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a transfer that moves fruits between the list of all and the list of chosen ones.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Transfer()
    {
        var chosen = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Cherry" });
        string[] fruits = ["Apple", "Banana", "Cherry", "Grape", "Lemon", "Mango", "Orange", "Peach"];
        return Box(
                Fluent.Transfer(
                    Signal.Create<IReadOnlyList<string>>(fruits),
                    static f => f,
                    chosen,
                    static f => f,
                    static look => Text(() => look.Item.Get()),
                    new TransferOptions<string> { SourceTitle = Text("Fruits"), TargetTitle = Text("Chosen") }
                )
            )
            .Height(280);
    }

    // A node of the samples' trees: a folder and its folders, or a place and the places in it.
    private sealed record Folder(string Name, params Folder[] Folders);
}
