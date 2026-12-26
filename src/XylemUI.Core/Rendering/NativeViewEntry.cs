using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The place of a native view in a frame (design §5.0.6): its box on the window's pixels.
/// </summary>
/// <param name="View">The part.</param>
/// <param name="Left">The left edge, in physical pixels of the window.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Width">The width, in physical pixels.</param>
/// <param name="Height">The height.</param>
internal readonly record struct NativeViewEntry(INativeView View, float Left, float Top, float Width, float Height)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NativeViewEntry";
        }

        var text = RecordText.Begin("NativeViewEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}
