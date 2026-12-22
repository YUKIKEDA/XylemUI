using System.Diagnostics.CodeAnalysis;

namespace XylemUI.Primitives;

/// <summary>
/// A text made from a source and a number, kept while both are the same: a range part's value text, which the accessibility tree
/// reads each time it writes the part's node, a move of the focus included, is then the string it was, and reading it allocates
/// nothing (Issue #1537).
/// </summary>
internal struct KeptText
{
    private object? _source;
    private double _value;
    private int _kind;
    private string? _text;

    /// <summary>
    /// Gets the text kept for the source, the kind, and the number.
    /// </summary>
    /// <param name="source">What made the text: a format or a table of strings, which a change of the locale replaces.</param>
    /// <param name="kind">Which of the owner's texts it is, when it has more than one.</param>
    /// <param name="value">The number.</param>
    /// <param name="text">The text, when it is kept.</param>
    /// <returns>Whether the text kept was made from the same source, kind, and number.</returns>
    public readonly bool TryGet(object source, int kind, double value, [NotNullWhen(true)] out string? text)
    {
        text = _text is not null && ReferenceEquals(source, _source) && kind == _kind && value.Equals(_value) ? _text : null;
        return text is not null;
    }

    /// <summary>
    /// Keeps a text made from the source, the kind, and the number, in place of the one kept.
    /// </summary>
    /// <param name="source">What made the text.</param>
    /// <param name="kind">Which of the owner's texts it is.</param>
    /// <param name="value">The number.</param>
    /// <param name="text">The text made.</param>
    /// <returns>The same text, for the caller to return.</returns>
    public string Keep(object source, int kind, double value, string text)
    {
        (_source, _kind, _value, _text) = (source, kind, value, text);
        return text;
    }
}
