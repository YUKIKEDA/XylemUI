using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent calendar's look (design §13.1, "The date and time group", "テーマ"; §13.2, "アプリが重ねた見た目"): a
/// value that is set wins over the theme's, also after the theme changes; <see langword="null"/> takes the theme's. The looks of a
/// cell's state lie over its own in this order, the later winning: outside the month or disabled, then inside a range or chosen,
/// then today. Hovered and pressed lie over all of them while the pointer is over a cell that can be pressed: hovered not on a day
/// chosen or today, pressed not on today.
/// </summary>
/// <remarks>
/// A day chosen keeps the pressed look, unlike Fluent v9's: there the chosen cell keeps <c>colorBrandBackgroundInvertedSelected</c>
/// under its hover and pressed classes (<c>useCalendarDayGridStyles.styles.ts</c> lines 119 to 127 at microsoft/fluentui 1f59fc2).
/// A press on a chosen day still acts: it chooses the day again (and closes a date picker), starts a new range, or takes the day out
/// of several, and the pressed look shows that the press was taken. The hover stays off a chosen day, as on Fluent v9's.
/// </remarks>
public sealed record CalendarStyle
{
    /// <summary>
    /// Gets the calendar's background; <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Background { get; init; }

    /// <summary>
    /// Gets the color of the calendar's text; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Foreground { get; init; }

    /// <summary>
    /// Gets the radius of the corners of a day's and a period's cell; <see langword="null"/> for the theme's.
    /// </summary>
    public float? Radius { get; init; }

    /// <summary>
    /// Gets what the pointer over a cell lays over its look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Hovered { get; init; }

    /// <summary>
    /// Gets what a press on a cell lays over its look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Pressed { get; init; }

    /// <summary>
    /// Gets the look of a disabled day of the month, or of a disabled month or year; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Disabled { get; init; }

    /// <summary>
    /// Gets the look of today, the month of today, or the year of today; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Today { get; init; }

    /// <summary>
    /// Gets the look of a day, a month, or a year chosen, and of a range's two ends; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Selected { get; init; }

    /// <summary>
    /// Gets the look of the days between a range's two ends; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? RangeMiddle { get; init; }

    /// <summary>
    /// Gets the look of the days of the weeks shown before and after the month, and of the years on each side of the decade;
    /// <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? OutsideMonth { get; init; }

    /// <summary>
    /// Gets the color of the weekend's days; <see langword="null"/> for the color of the other days.
    /// </summary>
    public Color? WeekendForeground { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CalendarStyle";
        }

        var text = RecordText.Begin("CalendarStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
