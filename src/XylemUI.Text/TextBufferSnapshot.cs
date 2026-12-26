namespace XylemUI.Text;

/// <summary>
/// The text of a <see cref="TextBuffer"/> at one moment. No later change of the buffer changes it, and any thread may read it.
/// </summary>
/// <remarks>
/// Offsets count UTF-16 code units. LF, CR, and CR LF each end a line; a text always has one line more than line ends.
/// </remarks>
public sealed class TextBufferSnapshot
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TextBufferSnapshot"/> class.
    /// </summary>
    /// <param name="root">The root of the tree of the text.</param>
    internal TextBufferSnapshot(RopeNode root) => Root = root;

    /// <summary>
    /// Gets the number of UTF-16 code units.
    /// </summary>
    public int Length => Root.Length;

    /// <summary>
    /// Gets the number of lines: 1 for an empty text.
    /// </summary>
    public int LineCount => Root.Breaks + 1;

    /// <summary>
    /// Gets the root of the tree of the text.
    /// </summary>
    internal RopeNode Root { get; }

    /// <summary>
    /// Gets the offset a line starts at.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The offset of its first code unit, after the end of the line before it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="line"/> is not a line of the text.</exception>
    public int LineStart(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(line, Root.Breaks);
        return RopeReader.LineStart(Root, line);
    }

    /// <summary>
    /// Gets the line an offset is in. A line's end is a part of the line: an offset between a CR and its LF is still in it.
    /// </summary>
    /// <param name="offset">The offset, 0 to <see cref="Length"/>.</param>
    /// <returns>The line, from 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is not in the text.</exception>
    public int LineAt(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Root.Length);
        return RopeReader.LineAt(Root, offset);
    }

    /// <summary>
    /// Copies a part of the text.
    /// </summary>
    /// <param name="start">The offset of the part.</param>
    /// <param name="destination">Where it goes; its length is the length of the part.</param>
    /// <exception cref="ArgumentOutOfRangeException">The part is not in the text.</exception>
    public void CopyTo(int start, Span<char> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Root.Length - destination.Length);
        RopeReader.CopyTo(Root, start, destination);
    }

    /// <summary>
    /// Makes a string of a part of the text.
    /// </summary>
    /// <param name="start">The offset of the part.</param>
    /// <param name="length">The length of the part.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The part is not in the text.</exception>
    public string GetText(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Root.Length - length);
        return string.Create(length, (Root, start), static (text, part) => RopeReader.CopyTo(part.Root, part.start, text));
    }
}
