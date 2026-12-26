namespace XylemUI;

/// <summary>
/// How the spaces around Japanese punctuation are set (design §4.14): which of the adjustments of a text node are on. The value is
/// set and inherited whole: a node that sets one value turns every other adjustment off.
/// </summary>
[Flags]
public enum TextSpacing : byte
{
    /// <summary>No adjustment: each punctuation mark keeps the advance of its font.</summary>
    None = 0,

    /// <summary>
    /// The half space of a full-width punctuation mark is trimmed where it meets another's (「（」 after 」, 。 before 」), with the
    /// font's OpenType <c>halt</c> feature. A font without <c>halt</c> keeps its advances. A bracket at the start of a line keeps
    /// its full width.
    /// </summary>
    TrimPunctuation = 1,

    /// <summary>The default: <see cref="TrimPunctuation"/>.</summary>
    Default = TrimPunctuation,
}
