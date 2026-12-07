using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The sizes of a <see cref="FluentTheme"/> (design §13.2, "テーマの値"): the stroke widths of Fluent's tokens and the squares of the
/// buttons that hold an icon alone. Fluent's token package has no sizes of parts (design §13.2, "密度"), so this type is written by
/// hand around the generated <see cref="FluentStrokeWidths"/>. A button's height is no field: it comes from its padding, the height
/// of its content's line, and its border, as Fluent's does (design §13.1, "高さの置き場所", question 5).
/// </summary>
public sealed record FluentSizes
{
    /// <summary>
    /// Gets the stroke widths (Fluent's <c>strokeWidth*</c> tokens).
    /// </summary>
    public required FluentStrokeWidths StrokeWidths { get; init; }

    /// <summary>
    /// Gets the width and the height of a small button that holds an icon alone (Fluent's 24, <c>useButtonStyles.styles.ts</c> at
    /// microsoft/fluentui 1f59fc2, lines 502 to 522).
    /// </summary>
    public float IconButtonSmall { get; init; } = 24;

    /// <summary>
    /// Gets the width and the height of a medium button that holds an icon alone (Fluent's 32).
    /// </summary>
    public float IconButtonMedium { get; init; } = 32;

    /// <summary>
    /// Gets the width and the height of a large button that holds an icon alone (Fluent's 40).
    /// </summary>
    public float IconButtonLarge { get; init; } = 40;

    /// <summary>
    /// Gets the width and the height of a calendar's day: WinUI's 40 (the <c>MinWidth</c> and <c>MinHeight</c> of
    /// <c>CalendarViewDayItem</c>, <c>CalendarView_themeresources.xaml</c> at microsoft/microsoft-ui-xaml 3f2cbed, lines 244 and
    /// 245). The head of a weekday's column and of a week's row take it too; WinUI's compact density keeps it (its
    /// <c>DensityStyles/Compact.xaml</c> has no value of the calendar).
    /// </summary>
    public float CalendarDay { get; init; } = 40;

    /// <summary>
    /// Gets the space around a calendar's day, on each side: WinUI's 1 (the <c>Margin</c> of <c>CalendarViewDayItem</c>, line 246).
    /// </summary>
    public float CalendarDayMargin { get; init; } = 1;

    /// <summary>
    /// Gets the sizes of both densities: a button keeps its padding and its size in <see cref="Density.Compact"/>, as WinUI's
    /// buttons do (design §13.1, "Compact の値", decided on 2026-12-05).
    /// </summary>
    internal static FluentSizes Standard { get; } = new() { StrokeWidths = FluentStrokeWidths.Standard };

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentSizes";
        }

        var text = RecordText.Begin("FluentSizes");
        return RecordText.End(text, PrintMembers(text));
    }
}
