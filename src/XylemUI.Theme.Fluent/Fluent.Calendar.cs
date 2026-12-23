using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent calendar.
public static partial class Fluent
{
    /// <summary>
    /// Makes a calendar that chooses one day (<see cref="Primitive.Calendar(Signal{DateOnly?}, CalendarOptions?)"/>) in Fluent's
    /// look: WinUI's sizes (a day of 40 by 40 with 1 around it, the heads of the weekdays and of the weeks as large) and the colors
    /// of Fluent v9's calendar (<c>react-calendar-compat</c>): today in a circle of the brand's background, a day chosen in the
    /// brand's light background with the brand's stroke, the days outside the month in a lighter text, and the hover and the press
    /// in the brand's light backgrounds. The options' looks that the app sets (<see cref="CalendarOptions.Day"/> and the others) take
    /// the place of the theme's content; the cells keep the theme's size and focus ring.
    /// </summary>
    /// <param name="selected">The day chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates that can be chosen, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selected"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Calendar(Signal<DateOnly?> selected, CalendarOptions? options = null, CalendarStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var look = new CalendarLook(FluentTheme.UseForControl(), options, style);
        return look.Dress(Primitive.Calendar(selected, look.Options, look.Part));
    }

    /// <summary>
    /// Makes a calendar that chooses a range of days (<see cref="Primitive.Calendar(Signal{DateRange?}, CalendarOptions?)"/>) in
    /// Fluent's look, as <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?, CalendarStyle?)"/>: the range's two ends are
    /// chosen days, and the days between them lie in the brand's light background without the stroke.
    /// </summary>
    /// <param name="selected">The range chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates that can be chosen, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selected"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Calendar(Signal<DateRange?> selected, CalendarOptions? options = null, CalendarStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var look = new CalendarLook(FluentTheme.UseForControl(), options, style);
        return look.Dress(Primitive.Calendar(selected, look.Options, look.Part));
    }

    /// <summary>
    /// Makes a calendar that chooses days apart (<see cref="Primitive.Calendar(Signal{IReadOnlySet{DateOnly}}, CalendarOptions?)"/>)
    /// in Fluent's look, as <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?, CalendarStyle?)"/>.
    /// </summary>
    /// <param name="selected">The days chosen, written both ways.</param>
    /// <param name="options">The dates that can be chosen, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selected"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Calendar(Signal<IReadOnlySet<DateOnly>> selected, CalendarOptions? options = null, CalendarStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var look = new CalendarLook(FluentTheme.UseForControl(), options, style);
        return look.Dress(Primitive.Calendar(selected, look.Options, look.Part));
    }

    /// <summary>
    /// Makes a calendar that chooses nothing (<see cref="Primitive.Calendar(CalendarOptions?)"/>) in Fluent's look, as
    /// <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?, CalendarStyle?)"/>.
    /// </summary>
    /// <param name="options">The dates shown as disabled, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Calendar(CalendarOptions? options = null, CalendarStyle? style = null)
    {
        var look = new CalendarLook(FluentTheme.UseForControl(), options, style);
        return look.Dress(Primitive.Calendar(look.Options, look.Part));
    }

    // A calendar's look. The cells' nodes, the head's buttons, and the calendar's root take the sizes, the corners, and the focus
    // ring in one effect of the theme; a cell's content is made by the theme's functions of the options, each with an effect of the
    // theme that writes the colors of the cell's state. The primitive makes a cell's content again only when its day or its state
    // changes, so the arrows inside the month make nothing (PR #1140's test Allocation_StartsWhereTheMonthChanges).
    private sealed class CalendarLook
    {
        // The step of the chevrons' size and the width of the head's two buttons: Fluent's medium icon button.
        private const float ChevronSize = 16;

        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly CalendarStyle? _style;
        private readonly int _columns;
        private readonly int _months;
        private readonly List<(Element Node, CalendarPart Kind)> _parts = [];
        private readonly Element?[] _head = new Element?[3];

        // Whether the root draws the calendar's own surface: a calendar alone does, one in a date picker's popup takes the popup's.
        private readonly bool _surface;

        public CalendarLook(IReadOnlySignal<FluentTheme> theme, CalendarOptions? options, CalendarStyle? style, bool surface = true)
        {
            _theme = theme;
            _surface = surface;
            _style = style;
            CalendarOptions given = options ?? new CalendarOptions();
            _columns = given.ShowWeekNumbers ? 8 : 7;
            _months = given.MonthCount;
            Options = given with
            {
                Day = given.Day ?? Day,
                PeriodCell = given.PeriodCell ?? Period,
                Button = given.Button ?? Button,
                WeekdayHeader = given.WeekdayHeader ?? Weekday,
                WeekNumber = given.WeekNumber ?? WeekNumber,
            };
            Part = (node, kind) => _parts.Add((node, kind));
        }

        public CalendarOptions Options { get; }

        public Action<Element, CalendarPart> Part { get; }

        public Element Dress(Element root)
        {
            _ = Effect.Create(() => Apply(root, _theme.Get()));
            return root;
        }

        // The root's surface, as WinUI's CalendarView (a border of 1 in ControlStrokeColorDefault, the background of the control's
        // fill, the control's radius, CalendarView_themeresources.xaml lines 20, 21, and 319, and its views' margin of 2, lines 703
        // and 721); the cells' size and focus ring; the head's buttons.
        private void Apply(Element root, FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            FluentSizes sizes = theme.Sizes;
            float stroke = sizes.StrokeWidths.StrokeWidthThin;
            float day = sizes.CalendarDay;
            float margin = sizes.CalendarDayMargin;
            float step = day + (2 * margin);
            FluentTextStyle body = theme.Typography.Body1;
            if (_surface)
            {
                _ = root.Background(_style?.Background ?? c.ColorNeutralBackground1)
                    .Border(stroke, c.ColorNeutralStroke1)
                    .CornerRadius(theme.Radii.BorderRadiusMedium);
            }
            else if (_style?.Background is { } background)
            {
                _ = root.Background(background);
            }

            _ = root.Foreground(_style?.Foreground ?? c.ColorNeutralForeground1)
                .Padding(2)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight)
                .FontWeight(body.Weight);

            var ring = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, sizes.StrokeWidths.StrokeWidthThick) };
            float radius = _style?.Radius ?? theme.Radii.BorderRadiusMedium;

            // The year and the decade view fill the place of the month's: its seven rows of heads and weeks in three rows.
            float period = 7 * step / 3;
            FluentTextStyle caption = theme.Typography.Caption1Strong;
            FluentTextStyle heading = theme.Typography.Body1Strong;
            foreach ((Element node, CalendarPart kind) in _parts)
            {
                switch (kind)
                {
                    case CalendarPart.Day:
                        _ = node.Width(step).Height(step).Padding(margin).CornerRadius(radius).FocusVisible(ring);
                        break;
                    case CalendarPart.Period:
                        _ = node.Height(period).Padding(margin).CornerRadius(radius).FocusVisible(ring);
                        break;
                    case CalendarPart.PeriodGrid:
                        // The year and the decade view lie over the month's, under the head: the primitive hides the view it does
                        // not show, which keeps its place, so the grid in the flow would add its height below the month's.
                        _ = node.Absolute(2, 2 + sizes.IconButtonMedium).Width(_months * _columns * step).Height(7 * step);
                        break;
                    case CalendarPart.Weekday:
                        _ = node.Width(step).Height(step).FontSize(caption.FontSize).LineHeight(caption.LineHeight).FontWeight(caption.Weight);
                        break;
                    case CalendarPart.WeekNumber:
                        // Fluent v9's week number: colorNeutralForeground4 at fontSizeBase200, with a border of colorNeutralStroke2
                        // on its right (useCalendarDayGridStyles.styles.ts, useWeekNumberCellStyles).
                        _ = node.Width(step)
                            .Height(step)
                            .Foreground(c.ColorNeutralForeground4)
                            .Border(new BorderWidths(0, 0, stroke, 0), c.ColorNeutralStroke2)
                            .FontSize(theme.Typography.Caption1.FontSize)
                            .LineHeight(theme.Typography.Caption1.LineHeight);
                        break;
                    case CalendarPart.MonthHeading:
                        _ = node.Padding(theme.Spacing.SpacingHorizontalS, theme.Spacing.SpacingVerticalXS)
                            .FontSize(heading.FontSize)
                            .LineHeight(heading.LineHeight)
                            .FontWeight(heading.Weight);
                        break;
                    default:
                        break;
                }
            }

            // The head: the title takes the width the two buttons leave, as WinUI's header button stretches (line 681).
            float button = sizes.IconButtonMedium;
            float width = _months * _columns * step;
            Paint transparent = c.ColorTransparentBackground;
            var hovered = new PaintStyle { Background = c.ColorBrandBackgroundInvertedHover, Foreground = c.ColorBrandForegroundOnLightHover };
            var pressed = new PaintStyle { Background = c.ColorBrandBackgroundInvertedPressed, Foreground = c.ColorBrandForegroundOnLightPressed };
            var disabled = new PaintStyle { Background = transparent, Foreground = c.ColorNeutralForegroundDisabled };
            for (int i = 0; i < _head.Length; i++)
            {
                if (_head[i] is not { } node)
                {
                    continue;
                }

                bool title = i == (int)CalendarButton.Title;
                _ = node.Height(button)
                    .Width(title ? Math.Max(0, width - (2 * button)) : button)
                    .Background(transparent)
                    .Foreground(title ? c.ColorNeutralForeground1 : c.ColorNeutralForeground3)
                    .CornerRadius(theme.Radii.BorderRadiusMedium)
                    .Hovered(hovered)
                    .Pressed(pressed)
                    .Disabled(disabled)
                    .FocusVisible(ring);
                if (title)
                {
                    _ = node.Padding(10, 0, 4, 0).FontSize(heading.FontSize).LineHeight(heading.LineHeight).FontWeight(heading.Weight);
                }
            }
        }

        // A head's button: the chevrons of Fluent's icons for the period before and after, and the title's text as the primitive
        // made it (Fluent v9's header, useCalendarDayStyles.styles.ts: the month and year at fontSizeBase300 and semibold, padded 10
        // on the left and 4 on the right, and the icon buttons of 28 in colorNeutralForeground3).
        private Element Button(CalendarButton kind, Element content)
        {
            Element inner = kind switch
            {
                CalendarButton.Previous => Primitive.Icon(FluentIcons.ChevronLeft16Regular, ChevronSize),
                CalendarButton.Next => Primitive.Icon(FluentIcons.ChevronRight16Regular, ChevronSize),
                _ => content,
            };
            Element button = Row(inner)
                .AlignItems(AlignItems.Center)
                .JustifyContent(kind == CalendarButton.Title ? JustifyContent.FlexStart : JustifyContent.Center);
            _head[(int)kind] = button;
            return button;
        }

        private Element Weekday(DayOfWeek day)
        {
            LocaleData locale = Localization.Data.Use().Get();
            return Middle(Elements.Text(locale.Names.Weekday(day, DateNameWidth.Short, standAlone: true)));
        }

        private static Element WeekNumber(int week)
        {
            LocaleData locale = Localization.Data.Use().Get();
            return Middle(Elements.Text(locale.DecimalFormat.Format(week)));
        }

        // A head's text in the middle of its cell.
        private static Element Middle(Element text) =>
            Row(text).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center).WidthFraction(1).HeightFraction(1);

        private Element Day(DateOnly date, CalendarDayState state)
        {
            LocaleData locale = Localization.Data.Use().Get();
            string number = DateFormatter.FromSkeleton(locale, "d", use24HourFormat: false).Of(date).ToString();
            Element box = Row(Elements.Text(number)).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            _ = Effect.Create(() => DressCell(box, state, _theme.Get(), day: true));
            return box;
        }

        private Element Period(CalendarView view, DateOnly first, CalendarDayState state)
        {
            LocaleData locale = Localization.Data.Use().Get();
            string skeleton = view == CalendarView.Year ? "LLL" : "y";
            string text = DateFormatter.FromSkeleton(locale, skeleton, use24HourFormat: false).Of(first).ToString();
            Element box = Row(Elements.Text(text)).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center).WidthFraction(1);
            _ = Effect.Create(() => DressCell(box, state, _theme.Get(), day: false));
            return box;
        }

        // A cell's colors for its state, from Fluent v9's calendar (useCalendarDayGridStyles.styles.ts and
        // useCalendarPickerStyles.styles.ts): outside the month colorNeutralForeground4; disabled colorNeutralForegroundDisabled;
        // chosen colorBrandBackgroundInvertedSelected with colorNeutralForeground1Static, and a stroke of colorBrandStroke1 on a day
        // chosen alone or at a range's end; today colorBrandBackground with colorNeutralForegroundOnBrand and semibold, a day's in a
        // circle (WinUI's today fills the day's circle, CalendarViewBaseItemChrome.cpp lines 2102 to 2115); the hover and the press
        // colorBrandBackgroundInvertedHover and Pressed, on a cell that can be pressed. A chosen cell keeps its color under both, as
        // Fluent v9's (useCalendarDayGridStyles.styles.ts lines 119 to 126 at microsoft/fluentui 1f59fc2). A cell that is not chosen
        // has no border (line 218), so its paint is no color: colorTransparentStroke shows in high contrast (Issue #1598). Today in
        // high contrast is the window's text color with the window's color on it (lines 270 to 275).
        private void DressCell(Element box, CalendarDayState state, FluentTheme theme, bool day)
        {
            FluentColors c = theme.Colors;
            FluentSizes sizes = theme.Sizes;
            float size = sizes.CalendarDay;
            float radius = _style?.Radius ?? theme.Radii.BorderRadiusMedium;
            var look = new PaintStyle
            {
                Background = c.ColorTransparentBackground,
                BorderPaint = default(Color),
                Foreground = state.IsWeekend && _style?.WeekendForeground is { } weekend ? weekend : null,
            };
            if (state.IsOutsideMonth)
            {
                look = Over(look, new PaintStyle { Foreground = c.ColorNeutralForeground4 }, _style?.OutsideMonth);
            }
            else if (state.IsDisabled)
            {
                look = Over(look, new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled }, _style?.Disabled);
            }

            if (state.IsRangeMiddle)
            {
                var middle = new PaintStyle { Background = c.ColorBrandBackgroundInvertedSelected, Foreground = c.ColorNeutralForeground1Static };
                look = Over(look, middle, _style?.RangeMiddle);
            }
            else if (state.IsSelected)
            {
                var chosen = new PaintStyle
                {
                    Background = c.ColorBrandBackgroundInvertedSelected,
                    BorderPaint = c.ColorBrandStroke1,
                    Foreground = c.ColorNeutralForeground1Static,
                };
                look = Over(look, chosen, _style?.Selected);
            }

            FontWeight weight = theme.Typography.Body1.Weight;
            if (state.IsToday)
            {
                PaintStyle today =
                    theme.Variant == ThemeVariant.HighContrast
                        ? new() { Background = c.ColorNeutralForeground1, Foreground = c.ColorNeutralBackground1 }
                        : new() { Background = c.ColorBrandBackground, Foreground = c.ColorNeutralForegroundOnBrand };
                look = Over(look, today, _style?.Today);
                weight = theme.Typography.Body1Strong.Weight;
                if (day)
                {
                    radius = size / 2;
                }
            }

            _ = box.Background(look.Background ?? c.ColorTransparentBackground)
                .Border(sizes.StrokeWidths.StrokeWidthThin, look.BorderPaint ?? default(Color))
                .CornerRadius(radius)
                .FontWeight(weight)
                .Opacity(look.Opacity ?? 1);
            if (look.Foreground is { } foreground)
            {
                _ = box.Foreground(foreground);
            }

            _ = day ? box.Width(size).Height(size) : box.HeightFraction(1);
            bool pressable = !state.IsOutsideMonth && !state.IsDisabled;
            var hovered = new PaintStyle { Background = c.ColorBrandBackgroundInvertedHover, Foreground = c.ColorNeutralForeground1Static };
            var pressed = new PaintStyle { Background = c.ColorBrandBackgroundInvertedPressed, Foreground = c.ColorNeutralForeground1Static };
            PaintStyle still = default;

            // The hover and the press leave a day chosen and today as they are, as Fluent v9's (CalendarStyle's remarks).
            bool lies = pressable && !state.IsSelected && !state.IsToday;
            _ = box.Hovered(lies ? _style?.Hovered ?? hovered : still).Pressed(lies ? _style?.Pressed ?? pressed : still);
        }

        // The theme's look of a state over the one below, and the app's over the theme's: a value set wins.
        private static PaintStyle Over(PaintStyle below, PaintStyle theme, PaintStyle? app) =>
            new()
            {
                Background = app?.Background ?? theme.Background ?? below.Background,
                BorderPaint = app?.BorderPaint ?? theme.BorderPaint ?? below.BorderPaint,
                Foreground = app?.Foreground ?? theme.Foreground ?? below.Foreground,
                Opacity = app?.Opacity ?? theme.Opacity ?? below.Opacity,
            };
    }
}
