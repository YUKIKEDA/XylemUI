using System.Numerics;

namespace XylemUI;

/// <summary>
/// Points and directions on the curves of a path (design §5.0, "The API of paths").
/// </summary>
internal static class PathCurve
{
    /// <summary>
    /// Returns the point of a quadratic curve at <paramref name="t"/>.
    /// </summary>
    /// <param name="curve">The start, the control point, and the end.</param>
    /// <param name="t">Where on the curve, 0 to 1.</param>
    /// <returns>The point.</returns>
    internal static Vector2 QuadAt(ReadOnlySpan<Vector2> curve, float t)
    {
        float u = 1 - t;
        return (u * u * curve[0]) + (2 * u * t * curve[1]) + (t * t * curve[2]);
    }

    /// <summary>
    /// Returns the point of a cubic curve at <paramref name="t"/>.
    /// </summary>
    /// <param name="curve">The start, the two control points, and the end.</param>
    /// <param name="t">Where on the curve, 0 to 1.</param>
    /// <returns>The point.</returns>
    internal static Vector2 CubicAt(ReadOnlySpan<Vector2> curve, float t)
    {
        float u = 1 - t;
        return (u * u * u * curve[0]) + (3 * u * u * t * curve[1]) + (3 * u * t * t * curve[2]) + (t * t * t * curve[3]);
    }

    /// <summary>
    /// Returns the derivative of a quadratic curve at <paramref name="t"/>, by half.
    /// </summary>
    /// <param name="curve">The start, the control point, and the end.</param>
    /// <param name="t">Where on the curve, 0 to 1.</param>
    /// <returns>The way the curve goes, not of length 1; zero where the curve stops.</returns>
    internal static Vector2 QuadDirection(ReadOnlySpan<Vector2> curve, float t) => ((1 - t) * (curve[1] - curve[0])) + (t * (curve[2] - curve[1]));

    /// <summary>
    /// Returns the derivative of a cubic curve at <paramref name="t"/>, by a third.
    /// </summary>
    /// <param name="curve">The start, the two control points, and the end.</param>
    /// <param name="t">Where on the curve, 0 to 1.</param>
    /// <returns>The way the curve goes, not of length 1; zero where the curve stops.</returns>
    internal static Vector2 CubicDirection(ReadOnlySpan<Vector2> curve, float t)
    {
        float u = 1 - t;
        return (u * u * (curve[1] - curve[0])) + (2 * u * t * (curve[2] - curve[1])) + (t * t * (curve[3] - curve[2]));
    }
}
