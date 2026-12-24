namespace XylemUI;

/// <summary>
/// The index of the row of a virtualized list that is being made, for a render that asks for it (design §13.1, "Table", "The
/// table's looks": a Fluent table's banded rows read the parity). Only a row whose render asks has a signal of its index; the list
/// sets it at each write of the row's index (when the items change, a splice, and when the row is made), and a list whose renders
/// do not ask makes no signal.
/// </summary>
internal static class VirtualRowIndex
{
    [ThreadStatic]
    private static Making _making;

    /// <summary>
    /// Gets the signal of the index of the row being made, made at the first call while the row's render runs.
    /// </summary>
    /// <returns>The signal, or <see langword="null"/> when no virtualized list's row is being made.</returns>
    public static IReadOnlySignal<int>? Ask()
    {
        if (!_making.IsMaking)
        {
            return null;
        }

        if (_making.Asked is { } asked)
        {
            return asked;
        }

        // The row's item and place are the block's, not state of the row: made with no key, they are never kept by a hot reload.
        Signal<int> made = new(_making.Index, null);
        _making = new Making(true, _making.Index, made);
        return made;
    }

    /// <summary>
    /// Starts making the row of an index.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <returns>What was being made before, for <see cref="End"/>.</returns>
    public static Making Begin(int index)
    {
        Making outer = _making;
        _making = new Making(true, index, null);
        return outer;
    }

    /// <summary>
    /// Ends making a row, and gives back what was being made before.
    /// </summary>
    /// <param name="outer">What <see cref="Begin"/> returned.</param>
    /// <returns>The signal the row's render asked for, or <see langword="null"/> when it asked for none.</returns>
    public static Signal<int>? End(Making outer)
    {
        Signal<int>? asked = _making.Asked;
        _making = outer;
        return asked;
    }

    /// <summary>
    /// The row being made: whether there is one, its index, and the signal its render asked for.
    /// </summary>
    /// <param name="isMaking">Whether a row is being made.</param>
    /// <param name="index">The row's index.</param>
    /// <param name="asked">The signal of the index, once the render asked for it.</param>
    internal readonly struct Making(bool isMaking, int index, Signal<int>? asked)
    {
        /// <summary>
        /// Gets a value indicating whether a row is being made.
        /// </summary>
        public bool IsMaking { get; } = isMaking;

        /// <summary>
        /// Gets the row's index.
        /// </summary>
        public int Index { get; } = index;

        /// <summary>
        /// Gets the signal of the index, once the render asked for it.
        /// </summary>
        public Signal<int>? Asked { get; } = asked;
    }
}
