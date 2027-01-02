namespace XylemUI.Text;

/// <summary>
/// The upright and sideways parts of a font run of vertical text, as <see cref="VerticalRuns.Split"/> writes them: the end of each
/// and whether it lies on its side. Its arrays grow to the most parts a run has had and are kept.
/// </summary>
internal sealed class VerticalParts
{
    private int[] _ends = new int[8];
    private bool[] _sideways = new bool[8];

    /// <summary>
    /// Gets the number of parts.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Returns the end of a part; a part starts at the end of the one before it, the first at the start of the run.
    /// </summary>
    /// <param name="index">The part.</param>
    /// <returns>The end, in code units of the text.</returns>
    public int End(int index) => _ends[index];

    /// <summary>
    /// Returns a value indicating whether a part lies on its side.
    /// </summary>
    /// <param name="index">The part.</param>
    /// <returns><see langword="true"/> for a sideways part; <see langword="false"/> for an upright one.</returns>
    public bool Sideways(int index) => _sideways[index];

    /// <summary>
    /// Removes the parts.
    /// </summary>
    public void Clear() => Count = 0;

    /// <summary>
    /// Adds a part that ends at <paramref name="end"/>, or makes the last part end there when it lies the same way.
    /// </summary>
    /// <param name="end">The end of the part.</param>
    /// <param name="sideways">Whether it lies on its side.</param>
    public void Add(int end, bool sideways)
    {
        if (Count > 0 && _sideways[Count - 1] == sideways)
        {
            _ends[Count - 1] = end;
            return;
        }

        if (Count == _ends.Length)
        {
            Array.Resize(ref _ends, 2 * Count);
            Array.Resize(ref _sideways, 2 * Count);
        }

        _ends[Count] = end;
        _sideways[Count++] = sideways;
    }
}
