using System.Numerics;

namespace XylemUI;

/// <summary>
/// A short straight line of a path, whose curves are cut into lines (design §5.0, "The API of paths").
/// </summary>
/// <param name="from">The start of the line.</param>
/// <param name="to">The end of the line.</param>
/// <param name="end">The length of the path from its start to the end of this line.</param>
/// <param name="start">The index, in the path's points, of the start of the line or curve that this line is a part of.</param>
/// <param name="degree">
/// 1 for a straight line of the path, 2 for a part of a quadratic curve, 3 for a part of a cubic curve, and 0 for the line that only a
/// fill closes an open contour with, which adds no length.
/// </param>
/// <param name="fromT">Where the line starts on its curve, 0 to 1.</param>
/// <param name="toT">Where the line ends on its curve, 0 to 1.</param>
internal readonly struct PathLine(Vector2 from, Vector2 to, double end, int start, int degree, float fromT, float toT)
{
    /// <summary>The start of the line.</summary>
    public readonly Vector2 From = from;

    /// <summary>The end of the line.</summary>
    public readonly Vector2 To = to;

    /// <summary>The length of the path from its start to the end of this line.</summary>
    public readonly double End = end;

    /// <summary>The index, in the path's points, of the start of the line or curve that this line is a part of.</summary>
    public readonly int Start = start;

    /// <summary>The degree of the line or curve this line is a part of; 0 for a line that adds no length.</summary>
    public readonly int Degree = degree;

    /// <summary>Where the line starts on its curve, 0 to 1.</summary>
    public readonly float FromT = fromT;

    /// <summary>Where the line ends on its curve, 0 to 1.</summary>
    public readonly float ToT = toT;
}
