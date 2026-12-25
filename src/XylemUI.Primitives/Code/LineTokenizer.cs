namespace XylemUI.Primitives;

/// <summary>
/// Tells the kinds of the parts of code, one line at a time (design §13.1, "文書とコードの表示", "色分け"): the app writes one for each
/// language it shows, and a <see cref="Primitive.CodeField"/> colors its text by it.
/// <para>
/// A code field calls it on the UI thread for the lines it shows and on a thread of the pool for the rest, also at the same time: an
/// implementation keeps nothing it changes in its fields. What crosses from a line to the next (an open comment) goes in the state.
/// </para>
/// </summary>
internal abstract class LineTokenizer
{
    /// <summary>
    /// Reads one line, from the state the line before it ended in, and returns the state this line ends in. The states are values that
    /// never change and are compared with <see cref="object.Equals(object?)"/>: after an edit, the lines are read again down to the
    /// first that ends in the state it ended in before. A line that leaves the state as it was returns the object it was given, so that
    /// nothing is allocated.
    /// </summary>
    /// <param name="line">The line, without its line break.</param>
    /// <param name="state">The state the line before ended in; <see langword="null"/> before the first line.</param>
    /// <param name="tokens">Where the parts go, in their order.</param>
    /// <returns>The state this line ends in.</returns>
    public abstract object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens);
}
