namespace XylemUI;

/// <summary>
/// Where a text node places each of its lines in its content box (design §4.12). Start and End follow the direction the text is
/// written in: right to left, Start is the right edge and End the left one.
/// </summary>
public enum TextAlignment : byte
{
    /// <summary>At the edge where lines start: the left one in text written left to right. The default.</summary>
    Start,

    /// <summary>In the middle of the content box.</summary>
    Center,

    /// <summary>At the edge where lines end: the right one in text written left to right.</summary>
    End,
}
