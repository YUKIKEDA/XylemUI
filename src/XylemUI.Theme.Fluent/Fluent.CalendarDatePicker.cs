using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent calendar date picker (design §13.1, "The date and time group", "行 B9 とつなぐ PR で決めた細部", question 1). The values
// are Fluent v9's at microsoft/fluentui f9720c35: D is react-datepicker-compat's DatePicker/useDatePicker.tsx, P its
// useDatePickerStyles.styles.ts, and I react-input's Input/useInputStyles.styles.ts. Fluent v9's picker is its Input (D lines 401 to
// 415) with the month's calendar icon after the text (D lines 392 to 399), so the field takes the Fluent text field's look.
public static partial class Fluent
{
    /// <summary>
    /// Makes a calendar date picker of one day (<see cref="Primitive.CalendarDatePicker(Signal{DateOnly?}, CalendarDatePickerOptions?)"/>)
    /// drawn as Fluent v9's DatePicker: the field is <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>
    /// of the outline appearance, in the size of the Fluent field around it, with <see cref="FluentIcons.CalendarMonth20Regular"/>
    /// after the text in <see cref="FluentColors.ColorNeutralForeground3"/> and the hand over the box; it shows the error's border
    /// while its text is no date it takes, also outside a field. The popup is Fluent v9's surface, of
    /// <see cref="FluentColors.ColorNeutralBackground1"/> with <see cref="FluentShadows.Shadow16"/> and corners of
    /// <see cref="FluentRadii.BorderRadiusMedium"/>, around <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?, CalendarStyle?)"/>'s
    /// cells.
    /// </summary>
    /// <param name="value">The day chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The calendar, the typing, and the looks; the defaults when <see langword="null"/>. The looks the app
    /// gives wrap the theme's.</param>
    /// <param name="calendarStyle">The values of the calendar's look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="style">The values of the field's and the popup's look the app sets; <see langword="null"/> for the theme's
    /// alone.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The calendar's <see cref="CalendarOptions.Min"/> is after its
    /// <see cref="CalendarOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element CalendarDatePicker(
        Signal<DateOnly?> value,
        CalendarDatePickerOptions? options = null,
        CalendarStyle? calendarStyle = null,
        PickerStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        var look = new DatePickerLook(FluentTheme.UseForControl(), options, calendarStyle, style, twoFields: false);
        return Primitive.CalendarDatePicker(value, look.Options);
    }

    /// <summary>
    /// Makes a calendar date picker of a range of days (<see cref="Primitive.CalendarDatePicker(Signal{DateRange?}, CalendarDatePickerOptions?)"/>)
    /// drawn as <see cref="CalendarDatePicker(Signal{DateOnly?}, CalendarDatePickerOptions?, CalendarStyle?, PickerStyle?)"/>: with
    /// <see cref="CalendarDatePickerOptions.AllowTextInput"/>, the start and the end are two such fields
    /// <see cref="FluentSpacing.SpacingHorizontalS"/> apart, the icon in the end's, each showing the error's border while the
    /// reading found it wrong.
    /// </summary>
    /// <param name="value">The range chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The calendar, the typing, and the looks; the defaults when <see langword="null"/>. The looks the app
    /// gives wrap the theme's.</param>
    /// <param name="calendarStyle">The values of the calendar's look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="style">The values of the fields' and the popup's look the app sets; <see langword="null"/> for the theme's
    /// alone.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The calendar's <see cref="CalendarOptions.Min"/> is after its
    /// <see cref="CalendarOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element CalendarDatePicker(
        Signal<DateRange?> value,
        CalendarDatePickerOptions? options = null,
        CalendarStyle? calendarStyle = null,
        PickerStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        bool twoFields = options?.AllowTextInput ?? true;
        var look = new DatePickerLook(FluentTheme.UseForControl(), options, calendarStyle, style, twoFields);
        return Primitive.CalendarDatePicker(value, look.Options);
    }

    // A calendar date picker's look: its fields' boxes, its icon, its popup's surface, and the calendar in the popup, made again each
    // time the popup opens (the primitive makes the calendar then).
    private sealed class DatePickerLook
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly CalendarStyle? _calendarStyle;
        private readonly PickerStyle? _style;
        private readonly InputSize _size;
        private readonly FieldContext? _field;
        private readonly Signal<bool> _startInvalid = Signal.Create(false);
        private readonly Signal<bool> _endInvalid = Signal.Create(false);
        private readonly int _last;
        private CalendarLook? _calendar;

        public DatePickerLook(
            IReadOnlySignal<FluentTheme> theme,
            CalendarDatePickerOptions? options,
            CalendarStyle? calendarStyle,
            PickerStyle? style,
            bool twoFields
        )
        {
            (_theme, _calendarStyle, _style) = (theme, calendarStyle, style);
            _size = InputSizeOf(InputAppearance.Outline, null);
            _field = FieldContext.Current.Use();
            _last = twoFields ? 1 : 0;
            CalendarDatePickerOptions given = options ?? new CalendarDatePickerOptions();
            Func<Element, Element>? panel = given.Panel;
            Options = given with
            {
                FieldDress = Dress,
                ButtonContent = Icon,
                Invalid = (_startInvalid, _endInvalid),
                CalendarLook = Calendar,
                Panel = calendar =>
                {
                    Element surface = Surface(calendar);
                    return panel?.Invoke(surface) ?? surface;
                },
            };
        }

        public CalendarDatePickerOptions Options { get; }

        // A field's box: Fluent's outline Input, with the icon after the text of the last field (D lines 392 to 415).
        private TextFieldDress Dress(int index)
        {
            var dress = new InputDress(
                _theme,
                InputAppearance.Outline,
                InputDress.Shape.Line,
                _size,
                leading: false,
                trailing: index == _last,
                _field,
                index == 0 ? _startInvalid : _endInvalid,
                _style
            );
            return (frame, input, placeholder) =>
            {
                dress.Dress(frame, input, placeholder);

                // The hand over the picker and its text, as P's root and its input (P lines 15 to 21).
                _ = frame.Cursor(CursorKind.Hand);
                _ = input.Cursor(CursorKind.Hand);

                // A range's end field spacingHorizontalS after the start's, as Flutter's two fields of a range are 8 apart
                // (date_picker.dart line 3472 at 3.47.8), and as the segmented range field's end box.
                if (index == 1)
                {
                    _ = Effect.Create(() => _ = frame.Margin(_theme.Get().Spacing.SpacingHorizontalS, 0, 0, 0));
                }
            };
        }

        // The month's calendar icon (D line 394), of the size of the Input's icons: 16, 20, or 24 (I's contentAfter, as the password
        // field's button). Fluent's icons have no month of 16, so the 20 is drawn at 16, as react-icons draws its 20 at 1em.
        private Element Icon() => FieldIcon(FluentIcons.CalendarMonth20Regular, _size);

        // The calendar of the popup: Fluent's calendar's cells, in the popup's surface.
        private (CalendarOptions? Options, Action<Element, CalendarPart> Part) Calendar(CalendarOptions? options)
        {
            _calendar = new CalendarLook(_theme, options, _calendarStyle, surface: false);
            return (_calendar.Options, _calendar.Part);
        }

        // The popup's surface (P lines 35 to 45), around the calendar of Fluent's cells.
        private Element Surface(Element calendar)
        {
            _ = _calendar?.Dress(calendar);
            return PopupSurface(_theme, _style?.PanelBackground, calendar);
        }
    }

    // The icon after the text of a picker's field, of the size of the Input's icons.
    private static Element FieldIcon(IconGlyph icon, InputSize size) =>
        Primitive.Icon(
            icon,
            size switch
            {
                InputSize.Small => 16,
                InputSize.Large => 24,
                _ => 20,
            }
        );

    // A date picker's popup surface (fluentui f9720c35, react-datepicker-compat's useDatePickerStyles.styles.ts lines 35 to 45):
    // colorNeutralBackground1, shadow16, borderRadiusMedium, a border of 1 in colorTransparentStroke, colorNeutralForeground1, and
    // body1. Fluent's two shadows: a box of the surface's size casts the ambient one, and the surface the key one, as the menu's. The
    // calendar date picker, the date picker, and the time picker share it (design §13.1, the owner's answers to question 3 of the
    // first theme PR and to question 5 of the second).
    private static Element PopupSurface(IReadOnlySignal<FluentTheme> theme, Paint? background, Element content)
    {
        Element surface = Elements.Box(content).Border(1, default(Color));
        Element wrap = Elements.Box(surface);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body = t.Typography.Body1;
            float radius = t.Radii.BorderRadiusMedium;
            _ = wrap.CornerRadius(radius).Shadow(t.Shadows.Shadow16.Ambient);
            _ = surface
                .Background(background ?? c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(t.Shadows.Shadow16.Key)
                .FontWeight(body.Weight)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight);
        });
        return wrap;
    }
}
