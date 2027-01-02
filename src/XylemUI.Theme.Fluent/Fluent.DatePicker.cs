using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent date picker and time picker, whose popups hold rolling columns (design §13.1, "The date and time group", "DatePicker と
// TimePicker", "テーマの PR で決めた細部（DatePicker と TimePicker）"). Fluent v9 has no rolling columns, so the shape and the sizes
// are WinUI's (microsoft-ui-xaml 3f2cbed9: DatePicker_themeresources.xaml as W, TimePicker_themeresources.xaml as T, and
// dxaml/xcp/dxaml/themes/generic.xaml as G), which Avalonia 12.1.4's Fluent theme copies, in Fluent v9's tokens (the owner's
// answers, Issue #1002's comment 7932394085).
public static partial class Fluent
{
    /// <summary>
    /// Makes a date picker (<see cref="Primitive.DatePicker(Signal{DateOnly?}, DatePickerOptions?)"/>) in the box of
    /// <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/> of the outline appearance, in the size
    /// of the Fluent field around it and 296 wide at least: the day, the month, and the year share its width as WinUI's 78, 132, and
    /// 78 with a line of <see cref="FluentColors.ColorNeutralStroke2"/> between them, in
    /// <see cref="FluentColors.ColorNeutralForeground4"/> while no date is chosen and they show the columns' names. Its popup, as wide
    /// as the field, is Fluent's popup surface around columns of nine rows of 40, one band of <see cref="FluentColors.ColorBrandBackground"/> across them behind the row in the
    /// middle, and a confirm and a cancel button that show a checkmark and a cross.
    /// </summary>
    /// <param name="value">The date chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The range, the columns, and the looks; the defaults when <see langword="null"/>. The looks the app
    /// gives wrap the theme's.</param>
    /// <param name="style">The values of the field's and the popup's look the app sets; <see langword="null"/> for the theme's
    /// alone.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="DatePickerOptions.Min"/> is after their
    /// <see cref="DatePickerOptions.Max"/>, or they show no column.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DatePicker(Signal<DateOnly?> value, DatePickerOptions? options = null, PickerStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        var look = new RollingLook(FluentTheme.UseForControl(), style, RollingLook.DateWidth);
        DatePickerOptions given = options ?? new DatePickerOptions();
        Func<Element, Element>? field = given.Field;
        Func<Element, Element>? panel = given.Panel;
        Func<PickerButton, Element, Element>? button = given.Button;
        IReadOnlySignal<bool> empty = Computed.Create(() => value.Get() is null);
        return Primitive.DatePicker(
            value,
            given with
            {
                Field = row =>
                {
                    Element framed = look.DateField(row, empty);
                    return field?.Invoke(framed) ?? framed;
                },
                Panel = content =>
                {
                    Element surface = look.Panel(content);
                    return panel?.Invoke(surface) ?? surface;
                },
                Button = (kind, content) =>
                {
                    Element themed = look.Button(content);
                    return button?.Invoke(kind, themed) ?? themed;
                },
                Look = look.Look,
            }
        );
    }

    /// <summary>
    /// Makes a time picker (<see cref="Primitive.TimePicker(Signal{TimeOnly?}, TimePickerOptions?)"/>): its field is the box and the
    /// segments of <see cref="DateTimeField(Signal{DateTime?}, DateTimeFieldOptions?, PickerStyle?)"/> with a button of a clock at its
    /// end, and its popup is
    /// <see cref="DatePicker(Signal{DateOnly?}, DatePickerOptions?, PickerStyle?)"/>'s, as wide as the field and 242 at least, the
    /// columns sharing it evenly.
    /// </summary>
    /// <param name="value">The time chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The minutes, the seconds, the hours, and the looks; the defaults when <see langword="null"/>. The looks
    /// the app gives wrap the theme's.</param>
    /// <param name="style">The values of the field's and the popup's look the app sets; <see langword="null"/> for the theme's
    /// alone.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options' <see cref="TimePickerOptions.MinuteIncrement"/> is not from 1 to
    /// 59.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TimePicker(Signal<TimeOnly?> value, TimePickerOptions? options = null, PickerStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var segments = new SegmentedLook(theme, null, style);
        var look = new RollingLook(theme, style, RollingLook.TimeWidth);
        TimePickerOptions given = options ?? new TimePickerOptions();
        Func<Element, Element>? panel = given.Panel;
        Func<PickerButton, Element, Element>? button = given.Button;
        return Primitive.TimePicker(
            value,
            given with
            {
                SideDress = (index, row, button) => look.TimeField(segments, index, row, button),
                ButtonContent = segments.Clock,
                SegmentDress = segments.Segment,
                Invalid = segments.StartInvalid,
                Panel = content =>
                {
                    Element surface = look.Panel(content);
                    return panel?.Invoke(surface) ?? surface;
                },
                Button = (kind, content) =>
                {
                    Element themed = look.Button(content);
                    return button?.Invoke(kind, themed) ?? themed;
                },
                Look = look.Look,
            }
        );
    }

    // The look of a picker's popup of rolling columns, and of a date picker's field.
    private sealed class RollingLook
    {
        // The picker's and the popup's least width: 296 for a date and 242 for a time (G lines 5946 to 5949).
        public const float DateWidth = 296;
        public const float TimeWidth = 242;

        // A row's height and the band's (G lines 5931 to 5936), the rows a column shows (the owner's answer to question 3: nine, the
        // odd count nearest the 8.9 that WinUI's surface of 398 fits), and the buttons' row, the line above them included (G line
        // 5932).
        private const float RowHeight = 40;
        private const int Rows = 9;
        private const float ButtonsHeight = 41;

        // The band's inset from the columns' sides (W line 293's margin of 4).
        private const float BandInset = 4;

        // The border of the popup's surface on each side, which its width includes (PopupSurface's border of 1, both sides).
        private const float SurfaceBorder = 2;

        // The month's text starts 9 from its column's start, the others are centered (W lines 247 to 249, G's
        // DatePickerFlyoutPresenterMonthPadding of 9,3,0,6).
        private const float MonthIndent = 9;

        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly PickerStyle? _style;
        private readonly float _width;
        private readonly InputSize _size;
        private readonly FieldContext? _field;
        private Element _frame;
        private InputDress? _dress;

        public RollingLook(IReadOnlySignal<FluentTheme> theme, PickerStyle? style, float width)
        {
            (_theme, _style, _width) = (theme, style, width);
            _size = InputSizeOf(InputAppearance.Outline, null);
            _field = FieldContext.Current.Use();
            Look = new PickerLook
            {
                Rows = Rows,
                Column = Column,
                Item = Item,
                FieldText = FieldText,
                ButtonContent = ButtonContent,
                FieldFocus = holder => _dress?.FocusOn(holder),
            };
        }

        public PickerLook Look { get; }

        // A date picker's field: Fluent's outline Input around the row of its texts, at least the picker's width (W line 238).
        // Without a value the texts are the columns' names, in the Input's placeholder color (the owner's decision, Issue #1002).
        public Element DateField(Element texts, IReadOnlySignal<bool> empty)
        {
            Element frame = Elements.Row(texts.FlexGrow(1).MinWidth(0)).MinWidth(_width);
            _frame = frame;
            var dress = new InputDress(
                _theme,
                InputAppearance.Outline,
                InputDress.Shape.Columns,
                _size,
                leading: false,
                trailing: false,
                _field,
                Signal.Create(false),
                _style
            )
            {
                Empty = empty,
            };
            dress.Dress(frame, texts, default);
            _dress = dress;
            return frame;
        }

        // The popup: the band behind the columns' middle row, under the columns and the buttons, in Fluent's popup surface. The band
        // stays while the rows roll under it, as WinUI's HighlightRect (W line 293; T line 289).
        public Element Panel(Element content)
        {
            float top = (Rows - 1) * RowHeight / 2;
            Element band = Elements.Box().Absolute(BandInset, top, BandInset).Height(RowHeight);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = band.Background(_style?.SelectedItem?.Background ?? BandOf(t)).CornerRadius(t.Radii.BorderRadiusMedium);
            });
            Element inner = Elements.Column(band, content).Width(Width() - SurfaceBorder);
            return PopupSurface(_theme, _style?.PanelBackground, inner);
        }

        // A time picker's field box: the segmented field's, which the popup takes its width from.
        // The box is at least the time picker's least width, as WinUI's TimePicker (G line 5949), so that it is as wide as its popup.
        public Element TimeField(SegmentedLook segments, int index, Element row, Element? button) =>
            _frame = segments.Box(index, row, button).MinWidth(_width);

        // A button of the popup: half the row of the buttons, under a line (W lines 299 to 306), a subtle button's colors.
        public Element Button(Element content)
        {
            Element button = Elements
                .Row(content)
                .Flex(1)
                .MinWidth(0)
                .Height(ButtonsHeight)
                .JustifyContent(JustifyContent.Center)
                .AlignItems(AlignItems.Center)
                .Border(new BorderWidths(0, 1, 0, 0), default(Color));
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                FluentColors c = t.Colors;
                _ = button
                    .BorderPaint(c.ColorNeutralStroke2)
                    .Foreground(c.ColorNeutralForeground1)
                    .Hovered(new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground1Hover })
                    .Pressed(new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground1Pressed })
                    .Disabled(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled })
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            });
            return button;
        }

        // The popup's outer width, its surface's border included: the field's outer width, as WinUI's flyout is the picker's (W line
        // 238's MinWidth and MaxWidth), and the least width at least; read when the popup opens, after the field's layout.
        private float Width() => Math.Max(_width, Primitive.WidthOf(_frame));

        // The band: colorBrandBackground, as WinUI's AccentAAFillColorDefault (W line 33); in high contrast the OS's Highlight, as
        // WinUI's (W line 63), which the high-contrast tokens give colorSubtleBackgroundPressed.
        private static Color BandOf(FluentTheme theme) =>
            theme.Variant == ThemeVariant.HighContrast ? theme.Colors.ColorSubtleBackgroundPressed : theme.Colors.ColorBrandBackground;

        // The text of the row on the band: colorNeutralForegroundOnBrand, as WinUI's TextOnAccentAAFillColorPrimary (W line 34). In
        // high contrast WinUI leaves the text as it is (W line 64's Transparent); the OS's HighlightText, which the high-contrast
        // tokens give colorNeutralForeground1Selected, is our choice, so that the text reads on the Highlight band.
        private static Color OnBandOf(FluentTheme theme) =>
            theme.Variant == ThemeVariant.HighContrast ? theme.Colors.ColorNeutralForeground1Selected : theme.Colors.ColorNeutralForegroundOnBrand;

        private static float WeightOf(PickerPart part) =>
            part switch
            {
                PickerPart.Month => 132,
                PickerPart.Day or PickerPart.Year => 78,
                _ => 1,
            };

        // A column: its share of the popup's width (W lines 285 to 289; T lines 283 to 287), a line before it but the first (W lines
        // 291 and 292), and the focus ring of a Fluent control.
        private void Column(PickerPart part, int index, Element column)
        {
            _ = column.Flex(WeightOf(part)).MinWidth(0).Height(Rows * RowHeight);
            if (index > 0)
            {
                _ = column.Border(new BorderWidths(1, 0, 0, 0), default(Color));
            }

            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = column
                    .BorderPaint(t.Colors.ColorNeutralStroke2)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            });
        }

        // A row: 40 high, the month's text at its start and the others' centered; the row on the band in the band's text color with
        // no hover, the others the text's with a subtle hover and press, as WinUI's list hover of its looping items (G lines 864 and
        // 865).
        private Element Item(PickerPart part, Element text, bool chosen)
        {
            // The row fills its column, as the chosen look does, so that a plain row's text is placed and hovered across the column.
            Element row = Elements.Row(text).FlexGrow(1).MinWidth(0).Height(RowHeight).AlignItems(AlignItems.Center);
            _ =
                part == PickerPart.Month
                    ? row.JustifyContent(JustifyContent.FlexStart).Padding(MonthIndent, 0, 0, 0)
                    : row.JustifyContent(JustifyContent.Center);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                FluentColors c = t.Colors;
                if (chosen)
                {
                    _ = row.Foreground(_style?.SelectedItem?.Foreground ?? OnBandOf(t));
                    return;
                }

                _ = row.Foreground(c.ColorNeutralForeground1)
                    .Hovered(new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground1Hover })
                    .Pressed(new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground1Pressed });
            });
            return row;
        }

        // A date picker's text in its field: its share of the field (W lines 241 to 249), and a line before it but the first (W lines
        // 250 and 251).
        private Element FieldText(PickerPart part, int index, Element text)
        {
            // The month's indent is inside its share, as WinUI's padding inside its star column.
            Element inner = part == PickerPart.Month ? Elements.Box(text).Padding(MonthIndent, 0, 0, 0) : text;
            Element cell = Elements
                .Row(inner)
                .Flex(WeightOf(part))
                .MinWidth(0)
                .AlignItems(AlignItems.Center)
                .JustifyContent(part == PickerPart.Month ? JustifyContent.FlexStart : JustifyContent.Center);
            if (index > 0)
            {
                _ = cell.Border(new BorderWidths(1, 0, 0, 0), default(Color));
                _ = Effect.Create(() => _ = cell.BorderPaint(_theme.Get().Colors.ColorNeutralStroke2));
            }

            return cell;
        }

        // The buttons' glyphs, a checkmark and a cross of 16 (W lines 305 and 306).
        private Element ButtonContent(PickerButton kind) =>
            Primitive.Icon(kind == PickerButton.Confirm ? FluentIcons.Checkmark20Regular : FluentIcons.Dismiss20Regular, 16);
    }
}
