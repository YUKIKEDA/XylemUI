using System.Numerics;

namespace XylemUI;

/// <summary>
/// A stop of a gradient on its way to another (<see cref="GradientMix"/>): its color as the shader interpolates it, and its offset.
/// </summary>
/// <param name="color">The color, premultiplied, in the gradient's color space (<see cref="GradientColors.Premultiplied"/>).</param>
/// <param name="offset">Where the color is.</param>
internal readonly struct GradientRow(Vector4 color, float offset)
{
    /// <summary>The color, premultiplied, in the gradient's color space.</summary>
    public readonly Vector4 Color = color;

    /// <summary>Where the color is.</summary>
    public readonly float Offset = offset;
}
