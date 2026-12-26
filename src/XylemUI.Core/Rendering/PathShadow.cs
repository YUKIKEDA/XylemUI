using System.Numerics;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The shadow of a path (design §5.0, "The API of paths"). The offset and the blur are logical pixels, multiplied by the frame's scale and
/// not rounded.
/// </summary>
/// <param name="Color">The color of the shadow.</param>
/// <param name="Offset">How far the shadow is moved from the shape.</param>
/// <param name="BlurRadius">The blur, as <see cref="BoxShadow.BlurRadius"/>: twice the standard deviation of the Gaussian.</param>
public readonly record struct PathShadow(Color Color, Vector2 Offset, float BlurRadius)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return nameof(PathShadow);
        }

        var text = RecordText.Begin(nameof(PathShadow));
        return RecordText.End(text, PrintMembers(text));
    }
}
