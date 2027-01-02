using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The place of a native view in a frame (design §5.0.6): its box, and the scopes it is drawn in, as a hit region has them
/// (<see cref="HitTestEntry"/>).
/// </summary>
/// <param name="View">The part.</param>
/// <param name="Left">The left edge, in the commands' coordinates: physical pixels, before the state's transform when it has one.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="State">The display list's state (<see cref="StateRecord"/>) with its transform and its clips, or -1 outside every state.</param>
/// <param name="Group">The innermost clip's layer around it (a <see cref="GroupRecord"/>), whose clips are applied too, or -1.</param>
/// <param name="Opacity">The product of the opacities of the groups around it that have ended: of all of them in a finished list.</param>
/// <param name="Node">The node that takes the pointer over the part, or none when nothing does.</param>
internal readonly record struct NativeViewEntry(
    INativeView View,
    float Left,
    float Top,
    float Width,
    float Height,
    int State = -1,
    int Group = -1,
    float Opacity = 1,
    NodeHandle Node = default
)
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
