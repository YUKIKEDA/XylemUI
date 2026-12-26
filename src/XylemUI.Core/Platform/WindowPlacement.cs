using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Where a window is and how it is shown (design §6.0.1, "窓の位置と状態"). An app that keeps it when the window closes opens the
/// window there again by giving the values to <see cref="WindowOptions"/>.
/// </summary>
/// <param name="Position">
/// The top left corner of the window, its frame included, when it is <see cref="WindowState.Normal"/>: while it is maximized,
/// minimized, or over the full screen, the corner it goes back to.
/// </param>
/// <param name="Width">The width of the client area when the window is <see cref="WindowState.Normal"/>, in logical pixels.</param>
/// <param name="Height">The height of the client area when the window is <see cref="WindowState.Normal"/>, in logical pixels.</param>
/// <param name="State">How the window is shown.</param>
public readonly record struct WindowPlacement(ScreenPoint Position, float Width, float Height, WindowState State)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WindowPlacement";
        }

        var text = RecordText.Begin("WindowPlacement");
        return RecordText.End(text, PrintMembers(text));
    }
}
