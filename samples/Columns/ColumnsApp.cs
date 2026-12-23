using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Columns;

/// <summary>
/// The app of the real-machine check of row B10's scroll bars on the column view (design §13.1, "棒を付ける部品"): a column view of
/// folders whose path shows five columns, wider than the view, so that the box that scrolls across has its horizontal bar and each
/// column its vertical bar, drawn by Fluent and always shown, with a line of text that says the path, so that what a screen reader
/// reads can be compared; and, after it, a Fluent cascader of the same folders (row B2b), whose box and open columns a screen reader
/// reads too.
/// </summary>
public static class ColumnsApp
{
    private static readonly string[] Roots = ["Documents", "Music", "Pictures"];

    // Each folder's children; a name not here has none.
    private static readonly Dictionary<string, string[]> Folders = new()
    {
        ["Documents"] = ["Work", "Home", "Letters"],
        ["Work"] = ["Reports", "Slides", "Notes"],
        ["Reports"] = ["2025", "2026"],
        ["2026"] = ["January", "February", "March"],
        ["Music"] = ["Albums", "Playlists"],
        ["Pictures"] = ["Holidays", "Family"],
    };

    /// <summary>
    /// Makes the root: the line of the path, the column view, then the cascader of the value Music / Albums.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var path = Signal.Create<IReadOnlyList<string>>(["Documents", "Work", "Reports", "2026"]);
        var chosen = Signal.Create<IReadOnlyList<string>>(["Music", "Albums"]);
        return Column(Text((ref text) => text.Write($"path {string.Join(" / ", path.Get())}")), Tree(path).Width(560).Height(280), Cascader(chosen))
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes the column view over the folders, with the path given: columns 200 wide, each row the folder's name, and Fluent's scroll
    /// bars that always show.
    /// </summary>
    /// <param name="path">The path of the view.</param>
    /// <returns>The column view.</returns>
    public static Element Tree(Signal<IReadOnlyList<string>> path) =>
        Primitive.ColumnView(
            Signal.Create<IReadOnlyList<string>>(Roots),
            s => s,
            s => Signal.Create<IReadOnlyList<string>>(Folders.TryGetValue(s, out string[]? kids) ? kids : []),
            Folders.ContainsKey,
            path,
            s => s,
            look =>
                Box(Text(() => look.Item.Get()))
                    .Height(28)
                    .Padding(8, 4)
                    .Background(Computed.Create<Paint>(() => Color.FromRgb(look.IsSelected.Get() ? 0xDDE6F4u : 0xFFFFFFu))),
            new ColumnViewOptions<string> { ColumnWidth = 200, ScrollBars = Fluent.ScrollBarOptions(ScrollBarVisibility.Always) }
        );

    /// <summary>
    /// Makes the Fluent cascader over the folders, with the path chosen: each row the folder's name.
    /// </summary>
    /// <param name="chosen">The path chosen.</param>
    /// <returns>The cascader's box.</returns>
    public static Element Cascader(Signal<IReadOnlyList<string>> chosen) =>
        Fluent.Cascader(
            Signal.Create<IReadOnlyList<string>>(Roots),
            s => s,
            s => Signal.Create<IReadOnlyList<string>>(Folders.TryGetValue(s, out string[]? kids) ? kids : []),
            Folders.ContainsKey,
            chosen,
            s => s,
            look => Text(() => look.Item.Get())
        );
}
