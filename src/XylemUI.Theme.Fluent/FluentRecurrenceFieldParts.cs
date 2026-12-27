using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The parts <see cref="Fluent.RecurrenceField(Signal{RecurrenceRule?}, Signal{DateOnly}, RecurrenceFieldOptions?)"/> is made of
/// (design §13.1, "予定表の繰り返し", "決まりを入れる欄"): the theme's select, number box, segmented button, radio, and calendar date
/// picker, each in the theme's field. An app that replaces some of them derives from this class, overrides those, and gives an object
/// of it to <see cref="RecurrenceFieldOptions.Parts"/>; the rest stay the theme's. One object can serve several fields. A part is
/// made where a <see cref="FluentTheme"/> is provided.
/// </summary>
public class FluentRecurrenceFieldParts : RecurrenceFieldParts
{
    private const float NumberWidth = 88;
    private const float ListWidth = 128;

    // The least width of a weekday, whose name is short: seven of the least width of a button are wider than a dialog.
    private const float DayWidth = 40;
    private const float DayPadding = 5;

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T> settings) =>
        Fluent.Select(value, options, item, settings).MinWidth(ListWidth);

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Number(Signal<double?> value, NumberBoxOptions options) => Fluent.NumberBox(value, options).Width(NumberWidth);

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Weekdays(
        Signal<IReadOnlySet<DayOfWeek>> chosen,
        IReadOnlyList<DayOfWeek> days,
        Func<DayOfWeek, Element> item,
        Action<Element, int> made,
        SegmentedButtonOptions<DayOfWeek> options
    )
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.SegmentedButton(
            chosen,
            days,
            day => Fluent.Centered(item(day)),
            options,
            (button, index) =>
            {
                made(button, index);
                ButtonDress.Dress(
                    theme,
                    button,
                    button,
                    ButtonAppearance.Standard,
                    style: null,
                    ButtonSize.Medium,
                    ButtonShape.Rounded,
                    ButtonKind.Content,
                    checks: true,
                    join: Fluent.JoinOf(index, days.Count),
                    joinable: false
                );
                _ = Effect.Create(() => button.MinWidth(DayWidth).Padding(theme.Get().Spacing.SpacingHorizontalS, DayPadding));
            }
        );
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Radio<T>(T value, Element content) => Fluent.Radio(value, content);

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Date(Signal<DateOnly?> value, CalendarDatePickerOptions options) => Fluent.CalendarDatePicker(value, options);

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Field(Element label, Func<Element> control, FieldOptions options) => Fluent.Field(label, control, options);

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Line(params ReadOnlySpan<Element> parts)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element line = base.Line(parts);
        _ = Effect.Create(() => line.Gap(theme.Get().Spacing.SpacingHorizontalS));
        return line;
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Above(Element first, Element second)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element column = base.Above(first, second);
        _ = Effect.Create(() => column.Gap(theme.Get().Spacing.SpacingVerticalS));
        return column;
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public override Element Stack(params ReadOnlySpan<Element> parts)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element stack = base.Stack(parts);
        Element sentence = parts[^1];
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = stack.Gap(t.Spacing.SpacingVerticalM);
            FluentTextStyle text = t.Typography.Body1;
            _ = sentence.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight).Foreground(t.Colors.ColorNeutralForeground2);
        });
        return stack;
    }
}
