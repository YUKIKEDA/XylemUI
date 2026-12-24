using System.Numerics;

namespace XylemUI;

/// <summary>
/// A contour among the lines of a path (design §5.0, "The API of paths").
/// </summary>
/// <param name="start">The point the contour starts at.</param>
/// <param name="first">The index of its first line.</param>
/// <param name="count">How many lines have a length; the line that only a fill adds is not counted.</param>
/// <param name="isClosed">Whether the contour is closed.</param>
internal readonly struct PathContour(Vector2 start, int first, int count, bool isClosed)
{
    /// <summary>The point the contour starts at.</summary>
    public readonly Vector2 Start = start;

    /// <summary>The index of its first line.</summary>
    public readonly int First = first;

    /// <summary>How many lines have a length.</summary>
    public readonly int Count = count;

    /// <summary>Whether the contour is closed.</summary>
    public readonly bool IsClosed = isClosed;
}
