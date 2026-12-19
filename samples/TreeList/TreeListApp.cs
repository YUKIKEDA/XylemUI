using XylemUI;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace TreeList;

/// <summary>
/// A tree (<see cref="Primitive.Tree"/>) over 10,000 items in trees of ten: each ten is a root (level 1) with two children (items 1
/// and 5 of the ten, level 2), and those have the others as children (items 2 to 4 and 6 to 9, level 3). Every node with children is
/// open at the start, and the ancestors of the first row stay at the list's start. The tree gives each row its level, its place and
/// count among its siblings, and whether it is open, and moves the focus with the arrows, Home, and End.
/// </summary>
public static class TreeListApp
{
    private const int Count = 10_000;

    // The name of each item, made once: the tree reads it as the text an item keeps.
    private static readonly string[] Names = [.. Enumerable.Range(0, Count).Select(static i => $"Item {i}")];

    private static readonly IReadOnlyList<int> NoChildren = [];

    /// <summary>
    /// Makes the window's content: the tree, as large as the window.
    /// </summary>
    /// <returns>The tree.</returns>
    public static Element Root()
    {
        Signal<IReadOnlyList<int>> roots = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Count / 10).Select(static r => r * 10)]);
        Signal<IReadOnlySet<int>> expanded = Signal.Create<IReadOnlySet<int>>(new HashSet<int>(Enumerable.Range(0, Count).Where(HasChildren)));
        return Primitive
            .Tree(
                roots,
                static i => i,
                static i => Signal.Create(ChildrenOf(i)),
                HasChildren,
                expanded,
                new SelectionModel<int>(SelectionMode.Single),
                static i => Names[i],
                static look =>
                    Box(Text(() => Names[look.Item.Get()]).Foreground(Color.FromRgb(0x202020)))
                        .Height(28)
                        .Padding((16 * (look.Level - 1)) + 8, 4, 8, 4)
                        .Background(
                            Computed.Create<Paint>(() =>
                                Color.FromRgb(
                                    look.IsSelected.Get() ? 0xC7D6EEu
                                    : look.Level == 1 ? 0xDDE6F4u
                                    : 0xFFFFFFu
                                )
                            )
                        ),
                new TreeOptions<int, int> { StickyAncestors = true }
            )
            .Width(360)
            .Height(480)
            .Background(Color.FromRgb(0xFFFFFF))
            .Accessible(new AccessibilityInfo { Name = "Items" });
    }

    // Whether an item of the trees of ten has children: a root and items 1 and 5 of its ten.
    private static bool HasChildren(int index) => (index % 10) is 0 or 1 or 5;

    // The children of an item in the trees of ten.
    private static IReadOnlyList<int> ChildrenOf(int index)
    {
        int root = index - (index % 10);
        return (index % 10) switch
        {
            0 => [root + 1, root + 5],
            1 => [root + 2, root + 3, root + 4],
            5 => [root + 6, root + 7, root + 8, root + 9],
            _ => NoChildren,
        };
    }
}
