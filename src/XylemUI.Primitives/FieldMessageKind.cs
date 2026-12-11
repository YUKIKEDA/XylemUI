namespace XylemUI.Primitives;

/// <summary>
/// The kinds of the message a field shows (design §13.1, "文字の入力の組", "フォームの枠"): an error, a warning, a success, or a message
/// of no kind.
/// </summary>
public enum FieldMessageKind : byte
{
    /// <summary>A message of no kind; with no text, no message.</summary>
    None,

    /// <summary>An error: the field's control is invalid to assistive technology, and the message is its error message.</summary>
    Error,

    /// <summary>A warning, which describes the control.</summary>
    Warning,

    /// <summary>A success, which describes the control.</summary>
    Success,
}
