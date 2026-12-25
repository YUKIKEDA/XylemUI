using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The factors a scroll container's content zooms between (design §7, "Gestures", the box's zoom; <see cref="ElementExtensions.Zoom"/>).
/// </summary>
/// <param name="Minimum">The smallest factor, above 0.</param>
/// <param name="Maximum">The largest factor, at least <paramref name="Minimum"/>.</param>
internal readonly record struct ZoomRange(float Minimum, float Maximum)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ZoomRange";
        }

        var text = RecordText.Begin("ZoomRange");
        return RecordText.End(text, PrintMembers(text));
    }
}
