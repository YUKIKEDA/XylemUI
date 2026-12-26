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

    /// <summary>
    /// At both edges: the gaps between words and between Japanese characters of a wrapped line grow by the same amount each, until
    /// the line fills the content box. A paragraph's last line, a line a line break ends, and a line with no such gap are placed as
    /// <see cref="Start"/>.
    /// </summary>
    Justify,
}
