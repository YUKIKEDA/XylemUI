using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a teaching tip closes, where it goes against its target, and how it moves (design §13.1, "The status and notification
/// group", "TeachingTip").
/// </summary>
public sealed record TeachingTipOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TeachingTipOptions";
        }

        var text = RecordText.Begin("TeachingTipOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether a press outside the teaching tip, Esc, the window's deactivation, and a scroll of a container
    /// its target is in close it, in place of its close button; <see langword="false"/> by default, as WinUI's
    /// <c>IsLightDismissEnabled</c>, so that only the close button and the signal close it (design §7.3, "Closing").
    /// </summary>
    public bool IsLightDismissEnabled { get; init; }

    /// <summary>
    /// Gets where the teaching tip goes against its target; below it from the left edge by default. A teaching tip with no target
    /// does not read it, and goes at the bottom of the window, at the end.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets how the teaching tip comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets what lays out and paints the content and the close button, each time the teaching tip opens: a node of the current tree
    /// with no parent, which holds each part given; <see langword="null"/> puts the content and the close button in a row with no
    /// paint, which a theme replaces.
    /// </summary>
    public Func<TeachingTipParts, Element>? Panel { get; init; }
}
