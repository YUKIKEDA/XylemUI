namespace XylemUI;

/// <summary>
/// The side of a box that is the thickness of a straight line (<see cref="ElementExtensions.PixelThickness"/>, design §6.1.1).
/// </summary>
public enum LineAxis : byte
{
    /// <summary>The box is no line: its size stays as written.</summary>
    None,

    /// <summary>The width is the thickness: a vertical line.</summary>
    Width,

    /// <summary>The height is the thickness: a horizontal line.</summary>
    Height,
}
