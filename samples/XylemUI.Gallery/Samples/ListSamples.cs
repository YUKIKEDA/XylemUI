using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the list box and grid view pages (design §13.1, "一覧とデータ").
/// </summary>
internal static class ListSamples
{
    private static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Grape", "Lemon", "Mango", "Orange", "Peach"];

    private static readonly SelectionMode[] Modes = [SelectionMode.Single, SelectionMode.Extended, SelectionMode.Multiple];

    private static readonly string[] Colors = ["Blue", "Green", "Red", "Yellow", "Purple", "Teal", "Orange", "Gray", "Pink"];

    private static readonly int[] TileSizes = [64, 96, 128];

    private static readonly int[] Gaps = [0, 4, 12];

    /// <summary>
    /// Makes a list of fruits, one of which the user selects.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Basic()
    {
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("Cherry");
        return Fluent.ListBox(Signal.Create<IReadOnlyList<string>>(Fruits), static s => s, selection, Label).Width(240).Height(240);
    }

    /// <summary>
    /// Makes a list whose way of selecting a select sets: one row, rows with Control and Shift, or rows with checks.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Selecting()
    {
        var mode = Signal.Create(SelectionMode.Single);
        return Row(
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<SelectionMode>>(Modes),
                    static m => m,
                    mode,
                    static m =>
                        Fluent
                            .ListBox(Signal.Create<IReadOnlyList<string>>(Fruits), static s => s, new SelectionModel<string>(m.Get()), Label)
                            .Width(240)
                            .Height(240)
                ),
                Column(Text("Selection mode"), Fluent.Select(mode, Modes, static m => Text(m.ToString()))).Gap(8).AlignItems(AlignItems.FlexStart)
            )
            .Gap(24)
            .AlignItems(AlignItems.FlexStart);
    }

    /// <summary>
    /// Makes a list of fruits under the headers of their first letters.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Grouped()
    {
        string[] words = ["Apple", "Apricot", "Avocado", "Banana", "Blackberry", "Blueberry", "Cherry", "Coconut"];
        return Fluent
            .ListBox(
                Signal.Create<IReadOnlyList<string>>(words),
                static s => s,
                new SelectionModel<string>(SelectionMode.Single),
                Label,
                static s => s[0],
                static letter => Text(letter.ToString())
            )
            .Width(240)
            .Height(280);
    }

    /// <summary>
    /// Makes a list whose rows the user drags to a new place.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Reorder()
    {
        var items = Signal.Create<IReadOnlyList<string>>(["Wash the car", "Buy bread", "Call Alex", "Pay the rent", "Water the plants"]);
        return Fluent
            .ListBox(
                items,
                static s => s,
                new SelectionModel<string>(SelectionMode.Extended),
                Label,
                new ListBoxOptions<string, string> { OnMove = (keys, target) => items.Set(Moved(items.Get(), keys, target)) }
            )
            .Width(240)
            .Height(200);
    }

    /// <summary>
    /// Makes a list of 10,000 rows, of which only those in view are made.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Many()
    {
        var rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(1, 10_000)]);
        return Fluent
            .ListBox(rows, static i => i, new SelectionModel<int>(SelectionMode.Single), static look => Text(() => $"Row {look.Item.Get():N0}"))
            .Width(240)
            .Height(280);
    }

    /// <summary>
    /// Makes a grid of colored tiles, of which the user selects any number.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Tiles()
    {
        return Fluent
            .GridView(
                Signal.Create<IReadOnlyList<string>>(Colors),
                static s => s,
                new SelectionModel<string>(SelectionMode.Multiple),
                static look => Tile(look, 96),
                new TileLayout
                {
                    Columns = 3,
                    TileExtent = 96,
                    MainSpacing = 4,
                    CrossSpacing = 4,
                }
            )
            .Width(312)
            .Height(312);
    }

    /// <summary>
    /// Makes a grid whose tiles' size and the space between them two selects set.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Layouts()
    {
        var size = Signal.Create(96);
        var gap = Signal.Create(4);
        var layout = Computed.Create(() => (size.Get(), gap.Get()));
        (int, int)[] layouts = [.. TileSizes.SelectMany(s => Gaps.Select(g => (s, g)))];
        return Row(
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<(int, int)>>(layouts),
                    static l => l,
                    layout,
                    static l =>
                        Fluent
                            .GridView(
                                Signal.Create<IReadOnlyList<string>>(Colors),
                                static s => s,
                                new SelectionModel<string>(SelectionMode.Single),
                                look => Tile(look, l.Get().Item1),
                                new TileLayout
                                {
                                    MinTileExtent = l.Get().Item1,
                                    TileExtent = l.Get().Item1,
                                    MainSpacing = l.Get().Item2,
                                    CrossSpacing = l.Get().Item2,
                                }
                            )
                            .Width(400)
                            .Height(320)
                ),
                Column(
                        Text("Tile size"),
                        Fluent.Select(size, TileSizes, static s => Text(s.ToString())),
                        Text("Space between tiles"),
                        Fluent.Select(gap, Gaps, static g => Text(g.ToString()))
                    )
                    .Gap(8)
                    .AlignItems(AlignItems.FlexStart)
            )
            .Gap(24)
            .AlignItems(AlignItems.FlexStart);
    }

    // The row of a text item: its text.
    private static Element Label(ListRowLook<string> look) => Text(() => look.Item.Get());

    // The tile of a color: a square of the color, of the height given, with its name at the bottom.
    private static Element Tile(ListRowLook<string> look, float height)
    {
        string name = look.Item.Get();
        return Column(Text(name).Foreground(Color.FromRgb(0xFFFFFF)))
            .Height(height)
            .Padding(8)
            .JustifyContent(JustifyContent.FlexEnd)
            .Background(ColorOf(name));
    }

    private static Color ColorOf(string name) =>
        name switch
        {
            "Blue" => Color.FromRgb(0x0078D4),
            "Green" => Color.FromRgb(0x107C10),
            "Red" => Color.FromRgb(0xD13438),
            "Yellow" => Color.FromRgb(0x986F0B),
            "Purple" => Color.FromRgb(0x8764B8),
            "Teal" => Color.FromRgb(0x038387),
            "Orange" => Color.FromRgb(0xCA5010),
            "Pink" => Color.FromRgb(0xE3008C),
            _ => Color.FromRgb(0x69797E),
        };

    // The items with the moved keys taken out and put, in their order, before the target, or at the end.
    private static List<string> Moved(IReadOnlyList<string> items, IReadOnlyList<string> keys, MoveTarget<string> target)
    {
        var moved = new HashSet<string>(keys);
        var rest = items.Where(s => !moved.Contains(s)).ToList();
        int at = target.AtEnd ? rest.Count : rest.IndexOf(target.Before);
        rest.InsertRange(at < 0 ? rest.Count : at, items.Where(moved.Contains));
        return rest;
    }
}
