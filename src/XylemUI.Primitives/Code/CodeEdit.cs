namespace XylemUI.Primitives;

/// <summary>
/// One edit of a code field, to be applied back and again: what it replaced where, and the selection before and after it.
/// </summary>
/// <param name="start">Where the edit starts.</param>
/// <param name="removed">The text it took away.</param>
/// <param name="inserted">The text it put in.</param>
/// <param name="before">The selection before it.</param>
/// <param name="after">The selection after it.</param>
internal readonly struct CodeEdit(int start, string removed, string inserted, TextSelection before, TextSelection after)
{
    /// <summary>Gets where the edit starts.</summary>
    public int Start { get; } = start;

    /// <summary>Gets the text it took away.</summary>
    public string Removed { get; } = removed;

    /// <summary>Gets the text it put in.</summary>
    public string Inserted { get; } = inserted;

    /// <summary>Gets the selection before it.</summary>
    public TextSelection Before { get; } = before;

    /// <summary>Gets the selection after it.</summary>
    public TextSelection After { get; } = after;
}
