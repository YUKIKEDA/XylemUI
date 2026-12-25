using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The lines a change of a text touched: those from <see cref="First"/> to <see cref="Last"/> in the text now stand for those from
/// <see cref="First"/> to <see cref="OldLast"/> before, and the lines after them only moved.
/// </summary>
/// <param name="first">The first line.</param>
/// <param name="last">The last line, in the text now.</param>
/// <param name="added">The lines added, or less than 0 for those taken away.</param>
internal readonly struct LineChange(int first, int last, int added)
{
    /// <summary>Gets the first line touched.</summary>
    public int First { get; } = first;

    /// <summary>Gets the last line touched, in the text now.</summary>
    public int Last { get; } = last;

    /// <summary>Gets the lines added, or less than 0 for those taken away.</summary>
    public int Added { get; } = added;

    /// <summary>Gets the last line touched, in the text before.</summary>
    public int OldLast => Last - Added;

    /// <summary>
    /// Finds the lines of a change. One character on each side is counted in, for a change between a carriage return and its line feed.
    /// </summary>
    /// <param name="buffer">The text, changed.</param>
    /// <param name="change">The change.</param>
    /// <param name="oldCount">The number of lines before it.</param>
    /// <returns>The lines.</returns>
    public static LineChange Of(TextBuffer buffer, in TextBufferChange change, int oldCount) =>
        new(buffer.LineAt(Math.Max(0, change.Start - 1)), buffer.LineAt(Math.Min(buffer.Length, change.NewEnd + 1)), buffer.LineCount - oldCount);
}
