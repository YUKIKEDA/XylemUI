using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent segmented date and time fields (design §13.1, "The date and time group", "区切られた欄", "テーマ"). Fluent v9 and WinUI
// have no segmented field: each field is the Fluent text field's box (react-input's Input/useInputStyles.styles.ts at
// microsoft/fluentui f9720c35, I below), a range's two boxes spacingHorizontalS apart as the calendar date picker's, the segment that
// holds the focus in the OS's colors of a text selection, and an empty segment's hint in the placeholder's color (the owner's
// decisions, Issue #1002's comment 7909368822).
public static partial class Fluent
{
    /// <summary>
    /// Makes a segmented field of a date and a time (<see cref="Primitive.DateTimeField(Signal{DateTime?}, DateTimeFieldOptions?)"/>)
    /// in the box of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/> of the outline
    /// appearance, in the size of the Fluent field around it: the segment that holds the focus takes the OS's colors of a text
    /// selection with corners of <see cref="FluentRadii.BorderRadiusSmall"/>, and an empty segment's hint
    /// <see cref="FluentColors.ColorNeutralForeground4"/>. The box shows the error's border while its segments make no value it
    /// takes, also outside a field.
    /// </summary>
    /// <param name="value">The date and time, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates it takes, the seconds, the hours, and the looks; the defaults when <see langword="null"/>. The
    /// looks the app gives wrap the theme's.</param>
    /// <param name="style">The values of the box's look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="DateTimeFieldOptions.Min"/> is after their
    /// <see cref="DateTimeFieldOptions.Max"/>, or their <see cref="DateTimeFieldOptions.Calendar"/> gives a Min, a Max, or a
    /// DayDisabled of its own.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DateTimeField(Signal<DateTime?> value, DateTimeFieldOptions? options = null, PickerStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        var look = new SegmentedLook(FluentTheme.UseForControl(), options, style);
        return Primitive.DateTimeField(value, look.Options);
    }

    /// <summary>
    /// Makes a segmented field of a range of dates and times
    /// (<see cref="Primitive.DateTimeRangeField(Signal{DateTime?}, Signal{DateTime?}, DateTimeFieldOptions?)"/>): the start and the end
    /// are two boxes of <see cref="DateTimeField(Signal{DateTime?}, DateTimeFieldOptions?, PickerStyle?)"/>
    /// <see cref="FluentSpacing.SpacingHorizontalS"/> apart, each showing the error's border while the reading found it wrong.
    /// </summary>
    /// <param name="start">The range's start, <see langword="null"/> for none, written both ways.</param>
    /// <param name="end">The range's end, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates it takes, the seconds, the hours, and the looks; the defaults when <see langword="null"/>. The
    /// looks the app gives wrap the theme's.</param>
    /// <param name="style">The values of the boxes' look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="start"/> or <paramref name="end"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="DateTimeFieldOptions.Min"/> is after their
    /// <see cref="DateTimeFieldOptions.Max"/>, or their <see cref="DateTimeFieldOptions.Calendar"/> gives a Min, a Max, or a
    /// DayDisabled of its own.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DateTimeRangeField(
        Signal<DateTime?> start,
        Signal<DateTime?> end,
        DateTimeFieldOptions? options = null,
        PickerStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        var look = new SegmentedLook(FluentTheme.UseForControl(), options, style);
        return Primitive.DateTimeRangeField(start, end, look.Options);
    }

    // A segmented field's look: a box for each field, made again with its segments, and each segment's colors.
    private sealed class SegmentedLook
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly PickerStyle? _style;
        private readonly InputSize _size;
        private readonly FieldContext? _field;
        private readonly Func<int, Element, Element?, Element>? _side;
        private readonly Signal<bool> _startInvalid = Signal.Create(false);
        private readonly Signal<bool> _endInvalid = Signal.Create(false);
        private CalendarLook? _calendar;

        public SegmentedLook(IReadOnlySignal<FluentTheme> theme, DateTimeFieldOptions? options, PickerStyle? style)
        {
            (_theme, _style) = (theme, style);
            _size = InputSizeOf(InputAppearance.Outline, null);
            _field = FieldContext.Current.Use();
            _side = options?.SideDress;
            DateTimeFieldOptions given = options ?? new DateTimeFieldOptions();
            Func<Element, Element>? panel = given.Panel;
            Options = given with
            {
                SideDress = Box,
                SegmentDress = Segment,
                Invalid = (_startInvalid, _endInvalid),

                // The calendar's button and popup are a calendar date picker's (design §13.1, "テーマと見本"): the month's icon at the
                // box's end, and Fluent's calendar in the popup's surface.
                CalendarButtonContent = () => FieldIcon(FluentIcons.CalendarMonth20Regular, _size),
                CalendarLook = Calendar,
                Panel = calendar =>
                {
                    _ = _calendar?.Dress(calendar);
                    Element surface = PopupSurface(_theme, _style?.PanelBackground, calendar);
                    return panel?.Invoke(surface) ?? surface;
                },
            };
        }

        public DateTimeFieldOptions Options { get; }

        // The mark of the first field, which a time picker's one field reads.
        public Signal<bool> StartInvalid => _startInvalid;

        // A field's box: Fluent's outline Input around the row of its segments, the end's spacingHorizontalS after the start's. A time
        // picker's button is at the box's end, dressed as the Input's icon after its text.
        public Element Box(int index, Element segments, Element? button)
        {
            Element frame = button is { } after ? Elements.Row(segments.FlexGrow(1).MinWidth(0), after) : Elements.Row(segments);
            var dress = new InputDress(
                _theme,
                InputAppearance.Outline,
                InputDress.Shape.Segments,
                _size,
                leading: false,
                trailing: button is not null,
                _field,
                index == 0 ? _startInvalid : _endInvalid,
                _style
            );
            dress.Dress(frame, segments, default);
            if (button is { } open)
            {
                _ = dress.IconButton(open);
            }

            if (index == 1)
            {
                _ = Effect.Create(() => _ = frame.Margin(_theme.Get().Spacing.SpacingHorizontalS, 0, 0, 0));
            }

            return _side?.Invoke(index, frame, null) ?? frame;
        }

        // The calendar of the popup: Fluent's calendar's cells, in the popup's surface.
        private (CalendarOptions? Options, Action<Element, CalendarPart> Part) Calendar(CalendarOptions? options)
        {
            _calendar = new CalendarLook(_theme, options, null, surface: false);
            return (_calendar.Options, _calendar.Part);
        }

        // The clock of a time picker's button, of the size of the Input's icons, as a calendar date picker's calendar.
        public Element Clock() => FieldIcon(FluentIcons.Clock20Regular, _size);

        // A segment: the hint of an empty one in I's placeholder color (I lines 245 to 252), the text of the others in the field's;
        // the focus in the OS's colors of a selection, as a text field's selected text, with borderRadiusSmall. The colors are read
        // with the theme, which the OS's change of its appearance writes again.
        public void Segment(Element segment, IReadOnlySignal<bool> empty)
        {
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                FluentColors c = t.Colors;
                (Color background, Color foreground) = Primitive.SelectionColorsOf(segment);
                Color text = empty.Get() ? c.ColorNeutralForeground4 : _style?.Foreground ?? c.ColorNeutralForeground1;
                _ = segment
                    .Foreground(text)
                    .CornerRadius(t.Radii.BorderRadiusSmall)
                    .Focused(new PaintStyle { Background = background, Foreground = foreground })
                    .Disabled(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled });
            });
        }
    }
}
