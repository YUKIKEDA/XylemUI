using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The size an <see cref="ExternalSurface"/> is shown at, with the scale of the display it is on (design §5.0.5, "公開の形"): a picture
/// drawn with this many pixels is shown pixel for pixel.
/// </summary>
/// <param name="Width">The width in physical pixels; 0 where the surface is shown nowhere.</param>
/// <param name="Height">The height in physical pixels.</param>
/// <param name="Scale">The scale of the window: 1.25 for a display at 125 %. Text and lines of a picture are drawn this much larger.</param>
public readonly record struct ExternalSurfaceSize(int Width, int Height, float Scale)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ExternalSurfaceSize";
        }

        var text = RecordText.Begin("ExternalSurfaceSize");
        return RecordText.End(text, PrintMembers(text));
    }
}
