using System.Numerics;

namespace XylemUI;

/// <summary>
/// The shadow of a path in a <see cref="DisplayList"/>, beside its two <see cref="PathRecord"/>s: the shape it is not drawn in, and the
/// shape that is blurred.
/// </summary>
/// <param name="blur">The blur.</param>
/// <param name="low">The top left of what the shadow reaches, in the commands' physical pixels.</param>
/// <param name="high">The bottom right.</param>
internal readonly struct PathShadowRecord(PathBlur blur, Vector2 low, Vector2 high)
{
    /// <summary>The blur.</summary>
    public readonly PathBlur Blur = blur;

    /// <summary>The top left of what the shadow reaches, in the commands' physical pixels.</summary>
    public readonly Vector2 Low = low;

    /// <summary>The bottom right.</summary>
    public readonly Vector2 High = high;
}
