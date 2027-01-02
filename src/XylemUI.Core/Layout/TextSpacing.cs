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

    /// <summary>
    /// 1/8 of the size of the character before it is added between Japanese (Han and kana) and Latin text: where an ideograph
    /// meets a letter or digit that is not full width, and nowhere beside a space, punctuation, or a symbol. The space is no
    /// character: it is copied as nothing, the caret crosses it in one step, and a line that starts or ends there has none. Code
    /// ranges take none inside them.
    /// </summary>
    AutoSpace = 2,

    /// <summary>The default: <see cref="TrimPunctuation"/>.</summary>
    Default = TrimPunctuation,
}
