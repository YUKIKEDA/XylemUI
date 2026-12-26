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
    /// Returns the point of a curve at <paramref name="t"/>.
    /// </summary>
    /// <param name="curve">The three points of a quadratic curve or the four of a cubic one.</param>
    /// <param name="t">Where on the curve, 0 to 1.</param>
    /// <returns>The point.</returns>
    internal static Vector2 PointAt(ReadOnlySpan<Vector2> curve, float t) => curve.Length == 3 ? QuadAt(curve, t) : CubicAt(curve, t);

    /// <summary>
    /// Returns the way a curve goes at <paramref name="t"/>.
    /// </summary>
    /// <param name="curve">The three points of a quadratic curve or the four of a cubic one.</param>
    /// <param name="t">Where on the curve, 0 to 1.</param>
    /// <param name="fallback">What to return where the curve stops, as where a control point is on its end.</param>
    /// <returns>The way, of length 1.</returns>
    internal static Vector2 DirectionAt(ReadOnlySpan<Vector2> curve, float t, Vector2 fallback)
    {
        Vector2 direction = curve.Length == 3 ? QuadDirection(curve, t) : CubicDirection(curve, t);
        return direction == default ? fallback : Normalize(direction);
    }

    /// <summary>
    /// Returns a direction of length 1. <see cref="Vector2.Normalize"/> squares the components in <see cref="float"/>, which gives 0 or
    /// infinity for a very small or a very large direction.
    /// </summary>
    /// <param name="direction">The direction, not zero.</param>
    /// <returns>The direction, of length 1.</returns>
    internal static Vector2 Normalize(Vector2 direction)
    {
        double length = Math.Sqrt(((double)direction.X * direction.X) + ((double)direction.Y * direction.Y));
        return new Vector2((float)(direction.X / length), (float)(direction.Y / length));
    }

    // The derivative by half.
    private static Vector2 QuadDirection(ReadOnlySpan<Vector2> curve, float t) => ((1 - t) * (curve[1] - curve[0])) + (t * (curve[2] - curve[1]));

    // The derivative by a third.
    private static Vector2 CubicDirection(ReadOnlySpan<Vector2> curve, float t)
    {
        float u = 1 - t;
        return (u * u * (curve[1] - curve[0])) + (2 * u * t * (curve[2] - curve[1])) + (t * t * (curve[3] - curve[2]));
    }
}
