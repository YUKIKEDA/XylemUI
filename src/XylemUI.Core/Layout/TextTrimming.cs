namespace XylemUI;

/// <summary>
/// Where a text node that does not fit its content box is cut with an ellipsis, "…" (design §4.13). The graphemes cut are whole
/// (UAX #29). A text that is not trimmed overflows its box, which <c>Overflow(Clip)</c> clips.
/// </summary>
public enum TextTrimming : byte
{
    /// <summary>Not cut: the default.</summary>
    None,

    /// <summary>At the end of the last line shown, which takes the ellipsis when lines are hidden after it too.</summary>
    End,

    /// <summary>At the start of the text, shown as one line: the end of the text stays.</summary>
    Start,

    /// <summary>In the middle of the text, shown as one line: two thirds of the room before the ellipsis, the rest after it.</summary>
    Middle,
}
