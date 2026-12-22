namespace XylemUI.Primitives;

/// <summary>
/// What a tree select shows of its nodes: the checked nodes its box shows (<see cref="TreeSelectShown"/>), and the nodes a search
/// keeps (design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select"). Both read the nodes' lists as they are when they run.
/// </summary>
internal static class TreeSelectFilter
{
    /// <summary>
    /// Returns the checked nodes the box shows, in the tree's order, by rc-tree-select v5.27.0's <c>formatStrategyValues</c>
    /// (<c>strategyUtil.ts</c> lines 11 to 40): <see cref="TreeSelectShown.Children"/> leaves out a node with children that are all
    /// checked or cannot be chosen, at least one checked; <see cref="TreeSelectShown.Parents"/> leaves out a node whose parent is
    /// checked and can be chosen.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="roots">The nodes at the top.</param>
    /// <param name="key">An item's key.</param>
    /// <param name="readChildren">A node's children, or <see langword="null"/> for a node with none.</param>
    /// <param name="isChecked">Whether a key is checked.</param>
    /// <param name="isEnabled">Whether a node can be chosen.</param>
    /// <param name="shown">Which checked nodes show.</param>
    /// <param name="into">The list the nodes are added to.</param>
    public static void Shown<T, TKey>(
        IReadOnlyList<T> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlyList<T>?> readChildren,
        Func<TKey, bool> isChecked,
        Func<T, bool> isEnabled,
        TreeSelectShown shown,
        List<T> into
    )
    {
        Walk(roots, parentShown: false);

        void Walk(IReadOnlyList<T> nodes, bool parentShown)
        {
            foreach (T node in nodes)
            {
                bool checkedNode = isChecked(key(node));
                IReadOnlyList<T>? children = readChildren(node);
                bool show =
                    checkedNode
                    && shown switch
                    {
                        TreeSelectShown.Children => children is not { Count: > 0 } || !AllChecked(children),
                        TreeSelectShown.Parents => !parentShown,
                        _ => true,
                    };
                if (show)
                {
                    into.Add(node);
                }

                if (children is not null)
                {
                    Walk(children, checkedNode && isEnabled(node));
                }
            }
        }

        bool AllChecked(IReadOnlyList<T> children)
        {
            bool any = false;
            foreach (T child in children)
            {
                bool c = isChecked(key(child));
                any |= c;
                if (!c && isEnabled(child))
                {
                    return false;
                }
            }

            return any;
        }
    }

    /// <summary>
    /// Returns whether a text holds the search, ignoring case, as rc-tree-select v5.27.0 does by upper case
    /// (<c>useFilterTreeData.ts</c> lines 25 to 29), by the invariant culture's rules.
    /// </summary>
    /// <param name="text">A node's text.</param>
    /// <param name="search">The search.</param>
    /// <returns>Whether it matches.</returns>
    public static bool Matches(string text, string search) => text.Contains(search, StringComparison.OrdinalIgnoreCase);
}
