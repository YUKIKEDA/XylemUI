using System.Numerics;

namespace XylemUI;

/// <summary>
/// The shadow of a path in a <see cref="DisplayList"/>, beside its two <see cref="PathRecord"/>s: the shape it is not drawn in, and the
/// shape that is blurred.
/// </summary>
/// <param name="blur">The blur.</param>
/// <param name="low">The top left of what the shadow reaches, in the commands' physical pixels.</param>
/// <param name="high">The bottom right.</param>
/// <param name="band">The band drawn for the shadow of a wavy line while it cannot be blurred in layers, or an empty one.</param>
/// <param name="sigma">The standard deviation of the band's blur.</param>
internal readonly struct PathShadowRecord(PathBlur blur, Vector2 low, Vector2 high, Vector4 band, float sigma)
{
    /// <summary>The blur.</summary>
    public readonly PathBlur Blur = blur;

    /// <summary>The top left of what the shadow reaches, in the commands' physical pixels.</summary>
    public readonly Vector2 Low = low;

    /// <summary>The bottom right.</summary>
    public readonly Vector2 High = high;

    /// <summary>
    /// The band drawn for the shadow of a wavy line while it cannot be blurred in layers: its left and top, moved by the offset, and its width
    /// and height, in the commands' physical pixels. The width is 0 for the shadow of another shape.
    /// </summary>
    public readonly Vector4 Band = band;

    /// <summary>The standard deviation of the band's blur, in the commands' physical pixels.</summary>
    public readonly float Sigma = sigma;
}
