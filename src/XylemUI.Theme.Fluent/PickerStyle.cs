using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of the look of a Fluent date picker's or segmented field's box and of a date picker's popup and its chosen row (design §13.1,
/// "The date and time group", "テーマ"; §13.2, "アプリが重ねた見た目"): a value that is set wins over the theme's, also after the
/// theme changes; <see langword="null"/> takes the theme's. A state's look the app sets takes the place of the theme's look of that
/// state. The line of the focus and the outline's bottom edge stay the theme's.
/// </summary>
public sealed record PickerStyle
{
    /// <summary>
    /// Gets the background of the box; <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Background { get; init; }

    /// <summary>
    /// Gets the paint of the box's border at rest; <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Border { get; init; }

    /// <summary>
    /// Gets the color of the value's text in the box; <see langword="null"/> for the theme's. What the box shows in place of a value
    /// that is not there keeps the theme's placeholder color: the hint of a text field, the empty segments of a segmented field, and
    /// the columns' names in a date picker's field.
    /// </summary>
    public Color? Foreground { get; init; }

    /// <summary>
    /// Gets the radius of the box's corners; <see langword="null"/> for the theme's.
    /// </summary>
    public float? Radius { get; init; }

    /// <summary>
    /// Gets what the pointer over the box lays over its look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Hovered { get; init; }

    /// <summary>
    /// Gets what a press on the box lays over its look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Pressed { get; init; }

    /// <summary>
    /// Gets what a disabled box lays over its look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Disabled { get; init; }

    /// <summary>
    /// Gets the background of the popup; <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? PanelBackground { get; init; }

    /// <summary>
    /// Gets the look of a date picker's or a time picker's chosen row: its <see cref="PaintStyle.Background"/> is the band behind
    /// the columns' middle row, and its <see cref="PaintStyle.Foreground"/> the text of the row on the band; <see langword="null"/>,
    /// or a value it leaves unset, for the theme's.
    /// </summary>
    public PaintStyle? SelectedItem { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PickerStyle";
        }

        var text = RecordText.Begin("PickerStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
