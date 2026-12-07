using XylemUI;
using static XylemUI.Elements;

namespace TreeList;

/// <summary>
/// A list of the role Tree over 10,000 items in trees of ten: each ten is a root (level 1), two children (items 1 and 5 of the ten,
/// level 2), and their children (items 2 to 4 and 6 to 9, level 3). Each row is a TreeItem with its name, level, and place and count
/// among its siblings; the rows nest under their parents' nodes, a parent whose row is not made is written from the same information,
/// and the parents of the first row stay at the list's start.
/// </summary>
public static class TreeListApp
{
    private const int Count = 10_000;

    // The information of each item, made once, as AccessibleItem reads it in the frames that write a parent's node again.
    private static readonly AccessibilityInfo[] Infos = [.. Enumerable.Range(0, Count).Select(InfoOf)];

    /// <summary>
    /// Makes the window's content: the list, as large as the window.
    /// </summary>
    /// <returns>The list.</returns>
    public static Element Root()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Count)]);
        var state = new VirtualListState();
        return Box()
            .Width(360)
            .Height(480)
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .Background(Color.FromRgb(0xFFFFFF))
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "Items" })
            .VirtualFor(
                items,
                static i => i,
                static item =>
                {
                    int index = item.Get();
                    return Box(Text(Infos[index].Name!).Foreground(Color.FromRgb(0x202020)))
                        .Height(28)
                        .Padding((16 * (Infos[index].Level - 1)) + 8, 4, 8, 4)
                        .Background(Color.FromRgb(index % 10 == 0 ? 0xDDE6F4u : 0xFFFFFFu))
                        .Focusable()
                        .Accessible(Infos[index]);
                },
                state,
                new VirtualOptions
                {
                    StickyParent = ParentOf,
                    AccessibleParent = ParentOf,
                    AccessibleItem = static i => Infos[i],
                }
            );
    }

    // The parent of an item in the trees of ten, or -1 for a root.
    private static int ParentOf(int index)
    {
        int root = index - (index % 10);
        return (index % 10) switch
        {
            0 => -1,
            1 or 5 => root,
            < 5 => root + 1,
            _ => root + 5,
        };
    }

    private static AccessibilityInfo InfoOf(int index)
    {
        int place = index % 10;
        (int level, int position, int size) = place switch
        {
            0 => (1, (index / 10) + 1, Count / 10),
            1 => (2, 1, 2),
            5 => (2, 2, 2),
            < 5 => (3, place - 1, 3),
            _ => (3, place - 5, 4),
        };
        return new AccessibilityInfo
        {
            Role = SemanticsRole.TreeItem,
            Name = $"Item {index}",
            Level = level,
            PositionInSet = position,
            SizeOfSet = size,
        };
    }
}
