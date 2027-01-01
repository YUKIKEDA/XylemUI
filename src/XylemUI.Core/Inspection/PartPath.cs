namespace XylemUI;

/// <summary>
/// How a part is known again when its code makes it again (design §12.6, "選んだ部品の覚え方"): the steps from the root down to it. A row of a
/// list is a step by its item's key; any other node is one by the call that made it and its order among the siblings of that call.
/// </summary>
/// <param name="root">The root it starts from: the window's, or a popup's.</param>
/// <param name="steps">The steps, from the root's.</param>
internal sealed class PartPath(NodeHandle root, PartPath.Step[] steps)
{
    /// <summary>
    /// Gets the steps, from the root's.
    /// </summary>
    internal IReadOnlyList<Step> Steps => steps;

    /// <summary>
    /// Gets the root that the path started from when it was read; a popup that opens again has another.
    /// </summary>
    internal NodeHandle Root { get; } = root;

    /// <summary>
    /// Gets the call that made the part, or <see langword="null"/> when none is known.
    /// </summary>
    internal string? Made => steps[^1].Made;

    /// <summary>
    /// Gets a value indicating whether a row of a list is on the way.
    /// </summary>
    internal bool IsInRow { get; } = Array.Exists(steps, step => step.Key is not null);

    /// <summary>
    /// Gets a value indicating whether the part can be told from those of other popups: a popup none of whose nodes has a known call is
    /// like any other.
    /// </summary>
    internal bool HasCall => IsInRow || Array.Exists(steps, step => step.Made is not null);

    /// <summary>
    /// Returns whether another path leads to the same part.
    /// </summary>
    /// <param name="other">The other path.</param>
    /// <returns>Whether each step is the same.</returns>
    internal bool IsSame(PartPath other)
    {
        IReadOnlyList<Step> others = other.Steps;
        if (others.Count != steps.Length)
        {
            return false;
        }

        // From the part up: two parts of one row differ near it, and the way down to a list is the same for all its rows.
        for (int i = steps.Length - 1; i >= 0; i--)
        {
            if (!steps[i].IsSame(others[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// A step of a path.
    /// </summary>
    /// <param name="made">The call that made the node.</param>
    /// <param name="order">The order among the siblings of that call; 0 for a row.</param>
    /// <param name="key">The key of the row's item.</param>
    /// <param name="copy">The copy of the items that the row is in; 0 outside a ring.</param>
    /// <param name="list">The node that has the row.</param>
    internal readonly struct Step(string? made, int order, object? key, int copy, NodeHandle list)
    {
        /// <summary>
        /// Gets the call that made the node, or <see langword="null"/> when none is known.
        /// </summary>
        public string? Made { get; } = made;

        /// <summary>
        /// Gets the key of the row's item, or <see langword="null"/> when the node is no row.
        /// </summary>
        public object? Key { get; } = key;

        /// <summary>
        /// Gets the node that has the row: only for the list's own news, since a list that is made again has another.
        /// </summary>
        public NodeHandle List { get; } = list;

        private int Order { get; } = order;

        private int Copy { get; } = copy;

        /// <summary>
        /// Returns whether another step leads to the same node.
        /// </summary>
        /// <param name="other">The other step.</param>
        /// <returns>Whether it does.</returns>
        public bool IsSame(in Step other) =>
            Key is null ? other.Key is null && Order == other.Order && Made == other.Made : Key.Equals(other.Key) && Copy == other.Copy;
    }
}
