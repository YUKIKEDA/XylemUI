using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent info badge (design §13.1, "Theme"): the props of Fluent v9's CounterBadge (react-badge's
/// useCounterBadge.ts lines 15 to 50 at 1f59fc2).
/// </summary>
public sealed record InfoBadgeOptions
{
    /// <summary>
    /// Gets the color; <see cref="InfoBadgeColor.Brand"/> by default.
    /// </summary>
    public InfoBadgeColor Color { get; init; }

    /// <summary>
    /// Gets the size; <see cref="InfoBadgeSize.Medium"/> by default.
    /// </summary>
    public InfoBadgeSize Size { get; init; } = InfoBadgeSize.Medium;

    /// <summary>
    /// Gets a value indicating whether the badge is a dot of 6 with no number, whatever the count; <see langword="false"/> by
    /// default.
    /// </summary>
    public bool Dot { get; init; }

    /// <summary>
    /// Gets the largest count shown as it is; a larger one shows as this count and "+". 99 by default.
    /// </summary>
    public int OverflowCount { get; init; } = 99;

    /// <summary>
    /// Gets a value indicating whether a count of 0 shows; <see langword="false"/> by default, which hides the badge then.
    /// </summary>
    public bool ShowZero { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InfoBadgeOptions";
        }

        var text = RecordText.Begin("InfoBadgeOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
