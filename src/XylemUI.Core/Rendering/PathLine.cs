using System.Numerics;

namespace XylemUI;

/// <summary>
/// A short straight line of a path, whose curves are cut into lines (design §5.0, "The API of paths").
/// </summary>
/// <param name="From">The start of the line.</param>
/// <param name="To">The end of the line.</param>
/// <param name="End">The length of the path from its start to the end of this line.</param>
/// <param name="Start">The index, in the path's points, of the start of the line or curve that this line is a part of.</param>
/// <param name="Degree">
/// 1 for a straight line of the path, 2 for a part of a quadratic curve, 3 for a part of a cubic curve, and 0 for the line that only a
/// fill closes an open contour with, which adds no length.
/// </param>
/// <param name="FromT">Where the line starts on its curve, 0 to 1.</param>
/// <param name="ToT">Where the line ends on its curve, 0 to 1.</param>
internal readonly record struct PathLine(Vector2 From, Vector2 To, double End, int Start, int Degree, float FromT, float ToT);
