using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent recurrence field (design §13.1, "予定表の繰り返し", "決まりを入れる欄"): the theme's own select, number box, segmented button,
// radio, and calendar date picker, each in the theme's field.
public static partial class Fluent
{
    /// <summary>
    /// Makes a recurrence field (<see cref="Primitive.RecurrenceField(Signal{RecurrenceRule?}, Signal{DateOnly}, RecurrenceFieldOptions?)"/>)
    /// of the theme's parts: each part in a <see cref="Field(Element, Func{Element}, FieldOptions?, FieldOrientation, FieldSize)"/> with
    /// its label, <see cref="FluentSpacing.SpacingVerticalM"/> apart, and the sentence below them.
    /// </summary>
    /// <param name="value">The rule, <see langword="null"/> for an appointment that does not repeat, written both ways. Making the field
    /// does not write it.</param>
    /// <param name="start">The first day of the appointment, written both ways.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="start"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is no
    /// current scope.</exception>
    [UiThreadOnly]
    public static Element RecurrenceField(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(start);
        return RecurrenceField(value, start, options, FieldOrientation.Vertical);
    }

    /// <summary>
    /// Makes a recurrence field with its labels above or before its parts.
    /// </summary>
    /// <param name="value">The rule.</param>
    /// <param name="start">The first day.</param>
    /// <param name="options">The settings.</param>
    /// <param name="orientation">Where the labels are.</param>
    /// <returns>The field.</returns>
    internal static Element RecurrenceField(
        Signal<RecurrenceRule?> value,
        Signal<DateOnly> start,
        RecurrenceFieldOptions? options,
        FieldOrientation orientation
    )
    {
        var look = new RecurrenceLook(FluentTheme.UseForControl(), orientation);
        return Primitive.RecurrenceField(value, start, (options ?? new RecurrenceFieldOptions()) with { Dress = look });
    }

    // The theme's parts of a recurrence field.
    private sealed class RecurrenceLook(IReadOnlySignal<FluentTheme> theme, FieldOrientation orientation) : RecurrenceFieldDress
    {
        private const float NumberWidth = 88;
        private const float ListWidth = 128;

        // The least width of a weekday, whose name is short: seven of the least width of a button are wider than a dialog.
        private const float DayWidth = 40;
        private const float DayPadding = 5;

        public override Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T> settings) =>
            Fluent.Select(value, options, item, settings).MinWidth(ListWidth);

        public override Element Number(Signal<double?> value, NumberBoxOptions options) => NumberBox(value, options).Width(NumberWidth);

        public override Element Weekdays(
            Signal<IReadOnlySet<DayOfWeek>> chosen,
            IReadOnlyList<DayOfWeek> days,
            Func<DayOfWeek, Element> item,
            Action<Element, int> made,
            SegmentedButtonOptions<DayOfWeek> options
        ) =>
            Primitive.SegmentedButton(
                chosen,
                days,
                day => Centered(item(day)),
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
                        join: JoinOf(index, days.Count),
                        joinable: false
                    );
                    _ = Effect.Create(() => button.MinWidth(DayWidth).Padding(theme.Get().Spacing.SpacingHorizontalS, DayPadding));
                }
            );

        public override Element Radio<T>(T value, Element content) => Fluent.Radio(value, content);

        public override Element Date(Signal<DateOnly?> value, CalendarDatePickerOptions options) => CalendarDatePicker(value, options);

        public override Element Field(Element label, Func<Element> control, FieldOptions options) =>
            Fluent.Field(label, control, options, orientation);

        public override Element Line(params ReadOnlySpan<Element> parts)
        {
            Element line = base.Line(parts);
            _ = Effect.Create(() => line.Gap(theme.Get().Spacing.SpacingHorizontalS));
            return line;
        }

        public override Element Above(Element first, Element second)
        {
            Element column = base.Above(first, second);
            _ = Effect.Create(() => column.Gap(theme.Get().Spacing.SpacingVerticalS));
            return column;
        }

        public override Element Stack(params ReadOnlySpan<Element> parts)
        {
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
}
