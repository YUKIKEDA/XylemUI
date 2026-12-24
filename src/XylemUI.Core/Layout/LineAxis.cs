namespace XylemUI;

/// <summary>
/// The side of a box that is the thickness of a straight line (row W3, design §6.1.1): the layout and the draw stage give it a whole
/// number of physical pixels.
/// </summary>
internal enum LineAxis : byte
{
    /// <summary>The box is no line: its sides stay as written, and only its edges go on pixels.</summary>
    None,

    /// <summary>The width is the thickness: a vertical line.</summary>
    Width,

    /// <summary>The height is the thickness: a horizontal line.</summary>
    Height,
}
