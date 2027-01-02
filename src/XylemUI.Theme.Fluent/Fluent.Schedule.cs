using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Theme.Fluent;

// The Fluent schedule (row SC2, design §13.1, "予定表", "Fluent の見た目"). Neither Fluent v9 nor WinUI has one: the ground, the lines,
// and the texts take the tokens of the table and the calendar.
public static partial class Fluent
{
    /// <summary>
    /// Makes a schedule (<see cref="Primitive.Schedule{TKey}(Func{DateRange, IReadOnlyList{Appointment{TKey}}}, ScheduleOptions{TKey}?)"/>)
    /// drawn with Fluent's tokens, under a bar with a button that shows today, buttons that show the days before and after, the
    /// days' heading, and the choice of the view. An appointment is drawn on a light tint of its category's color with a line of
    /// that color at its start, or of the theme's brand color without a category; in high contrast, with a border and the colors of
    /// the text alone. The options' own values win. The heading is read out as the days change; without the bar
    /// (<see cref="ScheduleStyle.ShowBar"/>), the app shows the days in a text that is read, as
    /// <see cref="Primitive.Schedule{TKey}(Func{DateRange, IReadOnlyList{Appointment{TKey}}}, ScheduleOptions{TKey}?)"/> says.
    /// </summary>
    /// <remarks>
    /// Without an <see cref="ScheduleOptions{TKey}.OpenEditor"/> of the app's, a dialog edits an appointment: its title, whether it
    /// lasts all day, its start and end, and its category. It opens for a new one where the app gives
    /// <see cref="ScheduleOptions{TKey}.Create"/>, and for one there is, but not one that is read only, where it gives
    /// <see cref="ScheduleOptions{TKey}.Change"/>; with <see cref="ScheduleOptions{TKey}.Delete"/> it also deletes that one. An app
    /// that has its own editor leaves the dialog's code out of its NativeAOT binary with the project's property
    /// <c>XylemUIScheduleEditorSupport</c> set to <c>false</c>; a schedule with no <c>OpenEditor</c> then opens nothing.
    ///
    /// The schedule takes the height its parent gives it: without a height of its own or of its parent's, the grid of the hours is as
    /// tall as its 24 hours and does not scroll, and a month has two lines a day. For one that fills the window, put it in a
    /// column with the window's height (<see cref="ElementExtensions.HeightFraction(Element, float)"/> of 1) and let it grow
    /// (<see cref="ElementExtensions.FlexGrow(Element, float)"/>).
    /// </remarks>
    /// <typeparam name="TKey">The type of the appointments' keys.</typeparam>
    /// <param name="appointments">Returns the appointments that touch a range of days, both ends included; called again when the
    /// range or a signal it read changes.</param>
    /// <param name="options">The schedule's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">What the bar shows; the defaults when <see langword="null"/>.</param>
    /// <returns>The schedule with its bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="appointments"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two of the appointments given have the same key, or one ends before it starts.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Schedule<TKey>(
        Func<DateRange, IReadOnlyList<Appointment<TKey>>> appointments,
        ScheduleOptions<TKey>? options = null,
        ScheduleStyle? style = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(appointments);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        ScheduleStyle given = style ?? new ScheduleStyle();
        ScheduleOptions<TKey> settings = options ?? new ScheduleOptions<TKey>();
        Signal<ScheduleView> view = settings.View ?? Signal.Create(ScheduleView.Week);

        // The switch is asked for first, so that ILC leaves the editor out of an app that turns it off.
        Action<AppointmentEditing>? editor = ScheduleEditorSupport.IsSupported && settings.OpenEditor is null ? AppointmentEditor.Use(theme) : null;
        var look = new ScheduleLook(theme, view, settings.HourHeight, hasOwnLook: settings.Appointment is not null, editor);
        settings = settings with
        {
            View = view,
            Date = settings.Date ?? Signal.Create(Primitive.ScheduleClock()()),
            Appointment = settings.Appointment ?? look.Appointment,
            DayHeader = settings.DayHeader ?? look.DayHeader,
            TimeLabel = settings.TimeLabel ?? look.TimeLabel,
        };
        Element schedule = Primitive.Schedule(appointments, settings, look.Dress);
        if (!given.ShowBar)
        {
            look.Apply(schedule);
            return schedule;
        }

        Element bar = ScheduleBar(theme, settings.View!, settings.Date!, settings.FirstDayOfWeek, given.Views);
        Element root = Elements.Column(bar.FlexShrink(0), schedule.FlexGrow(1).FlexShrink(1).MinHeight(0)).MinHeight(0);
        look.Apply(root);
        return root;
    }

    // The bar: today, before, after, the days' heading, and the choice of the view at the end.
    private static Element ScheduleBar(
        IReadOnlySignal<FluentTheme> theme,
        Signal<ScheduleView> view,
        Signal<DateOnly> date,
        DayOfWeek? firstDay,
        IReadOnlyList<ScheduleView> views
    )
    {
        Func<DateOnly> clock = Primitive.ScheduleClock();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
        void Move(int sign) => date.Set(Primitive.ScheduleStepDate(view.Get(), date.Get(), sign));

        Element today = Button(Elements.Text(() => strings.Get().ScheduleTodayLabel), () => date.Set(clock()));
        Element before = ScheduleArrow(theme, FluentIcons.ChevronLeft20Regular, () => strings.Get().SchedulePreviousLabel, () => Move(-1));
        Element after = ScheduleArrow(theme, FluentIcons.ChevronRight20Regular, () => strings.Get().ScheduleNextLabel, () => Move(1));

        // The one live region: the grid below has the same name, and is none (Primitive.Schedule).
        Element heading = LiveText
            .Polite(() =>
            {
                IReadOnlyList<DateOnly> dates = Primitive.ScheduleDates(view.Get(), date.Get(), firstDay, locale.Get());
                return Primitive.ScheduleTitle(view.Get(), date.Get(), dates, locale.Get(), "yMMMMd");
            })
            .TextTrimming(TextTrimming.End);
        Element bar = Elements.Row(today, before, after, Elements.Box(heading).FlexGrow(1).FlexBasis(0).MinWidth(0));
        if (views.Count > 1)
        {
            _ = ThemeLayout.Append(bar, ScheduleViews(strings, view, views));
        }

        _ = bar.AlignItems(AlignItems.Center).FlexShrink(0);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle text = t.Typography.Subtitle2;
            _ = bar.Gap(t.Spacing.SpacingHorizontalS).Padding(t.Spacing.SpacingHorizontalM, t.Spacing.SpacingVerticalS);
            _ = heading.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);
        });
        return bar;
    }

    private static Element ScheduleArrow(IReadOnlySignal<FluentTheme> theme, IconGlyph icon, Func<string> label, Action onClick)
    {
        Element button = Primitive.Button(Centered(Primitive.Icon(icon, IconSizeOf(ButtonSize.Medium))), onClick);
        _ = Effect.Create(() => button.Accessible(new AccessibilityInfo { Name = label() }));
        ButtonDress.Dress(theme, button, default, ButtonAppearance.Subtle, style: null, ButtonSize.Medium, ButtonShape.Rounded, ButtonKind.IconOnly);
        return Tooltip(button, () => Elements.Text(label));
    }

    // The choice of the view, which follows the app's writes to its signal; a view that is none of the choice's leaves none chosen.
    private static Element ScheduleViews(IReadOnlySignal<PrimitiveStrings> strings, Signal<ScheduleView> view, IReadOnlyList<ScheduleView> views)
    {
        Signal<IReadOnlySet<ScheduleView>> chosen = Signal.Create<IReadOnlySet<ScheduleView>>(new HashSet<ScheduleView>());
        _ = Effect.Create(() => chosen.Set(new HashSet<ScheduleView> { view.Get() }));
        _ = Effect.Create(() =>
        {
            foreach (ScheduleView one in chosen.Get())
            {
                view.Set(one);
            }
        });
        return SegmentedButton(chosen, views, one =>
            Elements.Text(() =>
                one.IsTimeline ? TimelineName(strings.Get(), one)
                : one.HasResourceColumns ? ResourceName(strings.Get(), one)
                : one.IsMonth ? strings.Get().ScheduleMonthLabel
                : !one.IsWeek ? strings.Get().ScheduleDaysLabel(one.Step)
                : one.SkipsWeekend ? strings.Get().ScheduleWorkWeekLabel
                : strings.Get().ScheduleWeekLabel
            )
        );
    }

    private static string TimelineName(PrimitiveStrings strings, ScheduleView view) =>
        view.IsTimelineMonth ? strings.ScheduleTimelineMonthLabel
        : !view.IsWeek ? strings.ScheduleTimelineDayLabel
        : view.SkipsWeekend ? strings.ScheduleTimelineWorkWeekLabel
        : strings.ScheduleTimelineWeekLabel;

    private static string ResourceName(PrimitiveStrings strings, ScheduleView view) =>
        !view.IsWeek ? strings.ScheduleResourceDaysLabel(view.Step)
        : view.SkipsWeekend ? strings.ScheduleResourceWorkWeekLabel
        : strings.ScheduleResourceWeekLabel;

    // A schedule's look: the parts' nodes take their colors in one effect of the theme each, and an appointment's content in one of
    // its own, which also follows its category.
    private sealed class ScheduleLook
    {
        // The room between an appointment and the one after it, and the line at an appointment's start.
        private const float Space = 2;
        private const float Edge = 4;

        // The dot of an appointment within a day of a month.
        private const float Dot = 8;

        // The height from which an appointment's box has the times under the title.
        private const float TwoLines = 36 + Space;

        // The round handle at an end of an appointment that a touch selected.
        private const float HandleSize = 12;

        // A line of a timeline's row, with the gap under it: a title of one line, with room above and under it.
        private const float TimelineLane = 28;

        // The sign of a repetition after a title.
        private const float RepeatSize = 12;

        // How much of a category's color its light ground has: enough that two categories differ, with the text's contrast kept.
        private const float LightTint = 0.16f;
        private const float DarkTint = 0.32f;

        // How much of the ground under the times traced shows, of 255: 20 %.
        private const byte RangeAlpha = 51;

        // What of an appointment a line has room for: the title, with or without the sign of a repetition, only some of its letters, or
        // not one of them.
        private enum TitleFit : byte
        {
            WithSign,
            Title,
            Letters,
            None,
        }

        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly IReadOnlySignal<ScheduleView> _view;
        private readonly float _hour;
        private readonly Computed<DateFormatter> _timeFormat;

        public ScheduleLook(
            IReadOnlySignal<FluentTheme> theme,
            IReadOnlySignal<ScheduleView> view,
            float hour,
            bool hasOwnLook,
            Action<AppointmentEditing>? editor
        )
        {
            (_theme, _view, _hour) = (theme, view, hour);
            IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
            IReadOnlySignal<bool>? use24 = Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? given) ? given : null;

            // A format reads its locale's patterns of a range at its first one, so the appointments share it.
            _timeFormat = Computed.Create(() => DateFormatter.FromSkeleton(locale.Get(), "jm", use24?.Get() ?? false));
            Dress = new ScheduleDress(
                Part,
                more: More,
                popup: content => PopoverSurface(theme, content.MinWidth(160)),
                monthDay: MonthDay,
                weekWidth: 48,
                target: Target,
                timesFrom: hasOwnLook ? float.PositiveInfinity : TwoLines,
                editor: editor,
                scope: new ScopeLook(),
                reusesLooks: !hasOwnLook,
                laneHeight: TimelineLane,
                dayHeadHeight: 48,
                timelineLines: TimelineLines,
                group: GroupHeading,
                resourceHeadHeight: 32,
                resourceDetailHeight: 16,
                resourceEdge: ResourceEdge,
                resourceDay: ResourceDay
            );
        }

        public ScheduleDress Dress { get; }

        // The look of the choices of the question which occurrences a change applies to.
        private sealed class ScopeLook : ScheduleScopeLook
        {
            public override Element Choice(RecurrenceScope scope, Element text, bool enabled) => Radio(scope, text, enabled);
        }

        public void Apply(Element root) =>
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = Set(root, t.Typography.Body1).Background(t.Colors.ColorNeutralBackground1).Foreground(t.Colors.ColorNeutralForeground1);
            });

        // The weekday over the number of the day; today's in the brand color.
        public Element DayHeader(DateOnly date, IReadOnlySignal<bool> isToday)
        {
            IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
            string Format(string skeleton) => DateFormatter.FromSkeleton(locale.Get(), skeleton, use24HourFormat: false).Of(date).ToString();
            Element weekday = Elements.Text(() => Format("E"));
            Element day = Elements.Text(() => Format("d"));
            Element head = Elements.Column(day, weekday);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                bool today = isToday.Get();

                // A day of a timeline's month is 40 wide, which leaves a weekday of three letters one line with less room beside it.
                bool narrow = _view.Get().IsTimelineMonth;
                _ = Set(weekday, t.Typography.Caption1);
                _ = Set(day, t.Typography.Subtitle2);
                _ = head.Foreground(today ? t.Colors.ColorBrandForeground1 : t.Colors.ColorNeutralForeground1)
                    .Border(new BorderWidths(0, 3, 0, 0), today ? t.Colors.ColorCompoundBrandStroke : t.Colors.ColorTransparentStroke)
                    .Padding(narrow ? t.Spacing.SpacingHorizontalXS : t.Spacing.SpacingHorizontalS, t.Spacing.SpacingVerticalXS);
            });
            return head;
        }

        // The line at the start of a column of a resource, which is stronger where another day, or another resource, starts.
        private void ResourceEdge(Element node, IReadOnlySignal<bool> isStrong) =>
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = node.Border(
                    new BorderWidths(t.Sizes.StrokeWidths.StrokeWidthThin, 0, 0, 0),
                    isStrong.Get() ? t.Colors.ColorNeutralStrokeAccessible : t.Colors.ColorNeutralStroke2
                );
            });

        // Today's line over all of the day's columns: the day's own is as wide as its text, which stays in view.
        private void ResourceDay(Element head, IReadOnlySignal<bool> isToday) =>
            _ = Effect.Create(() =>
            {
                Color line = isToday.Get() ? _theme.Get().Colors.ColorCompoundBrandStroke : default;
                _ = head.Draw((context, bounds) => context.FillRect(bounds.X, bounds.Y, bounds.Width, 3, line));
            });

        public Element TimeLabel(TimeOnly time)
        {
            IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
            IReadOnlySignal<bool>? use24 = Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? given) ? given : null;
            Element text = Elements.Text(() => DateFormatter.FromSkeleton(locale.Get(), "j", use24?.Get() ?? false).Of(time).ToString());
            Element label = Elements.Row(text).JustifyContent(JustifyContent.End);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = Set(label, t.Typography.Caption1)
                    .Foreground(t.Colors.ColorNeutralForeground3)
                    .Padding(0, t.Spacing.SpacingVerticalXXS, t.Spacing.SpacingHorizontalS, 0);
            });
            return label;
        }

        public Element Appointment<TKey>(AppointmentLook<TKey> look)
            where TKey : notnull =>
            look.Band is { } band ? Band(look, band)
            : look.InMonth && !look.InAllDayRow ? Line(look)
            : Box(look);

        // An appointment of a timeline: the box itself has the ground and the line, and the title moves in it.
        private Element Band<TKey>(AppointmentLook<TKey> look, Element box)
            where TKey : notnull
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            IReadOnlySignal<Appointment<TKey>> appointment = look.Appointment;
            Element title = Elements
                .Text(() => appointment.Get().Title is { Length: > 0 } text ? text : strings.Get().ScheduleNoTitleLabel)
                .TextTrimming(TextTrimming.End);
            Computed<TitleFit> fit = Computed.Create(() =>
            {
                FluentTheme t = _theme.Get();
                return FitIn(look, (look.ContinuesBefore.Get() ? 1 : Edge) + 1 + (2 * t.Spacing.SpacingHorizontalXS), t);
            });
            Element content = Elements
                .Row(title, RepeatSign(Computed.Create(() => appointment.Get().Repeats && fit.Get() == TitleFit.WithSign)))
                .AlignItems(AlignItems.Center)
                .Overflow(Overflow.Clip, Overflow.Clip)
                .MinWidth(0);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                bool selected = look.IsSelected.Get();
                (Color line, Color ground, Color text) = ColorsOf(t, appointment.Get().Category?.Color ?? t.Colors.ColorBrandBackground, selected);
                _ = Set(box, t.Typography.Caption1)
                    .Foreground(text)
                    .Background(ground)
                    .Border(new BorderWidths(look.ContinuesBefore.Get() ? 1 : Edge, 1, 1, 1), line);
                _ = title.FontWeight(selected ? t.Typography.Caption1Strong.Weight : t.Typography.Caption1.Weight);
                SetFit(title, fit.Get(), t);
                _ = content.Gap(t.Spacing.SpacingHorizontalXS).Padding(t.Spacing.SpacingHorizontalXS, 0);
            });
            return content;
        }

        // The name of a group after an arrow that turns as it opens, with the number of its rows while they are folded away.
        private Element GroupHeading(Element name, Element count, IReadOnlySignal<bool> folded)
        {
            Element heading = Elements
                .Row(
                    Elements.Show(
                        folded,
                        static () => Primitive.Icon(FluentIcons.ChevronRight20Regular, 16),
                        static () => Primitive.Icon(FluentIcons.ChevronDown20Regular, 16)
                    ),
                    name.TextTrimming(TextTrimming.End).MinWidth(0),
                    count.FlexShrink(0)
                )
                .AlignItems(AlignItems.Center)
                .FlexGrow(1)
                .MinWidth(0);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = heading.Gap(t.Spacing.SpacingHorizontalXS);
                _ = Set(name, t.Typography.Body1Strong);
                _ = Set(count, t.Typography.Caption1).Foreground(t.Colors.ColorNeutralForeground3);
            });
            return heading;
        }

        // The lines at the start of each day, and, lighter, of each hour and its half.
        private void TimelineLines(Element node, IReadOnlySignal<(float DayWidth, bool HasHours)> days) =>
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
                (Color whole, Color half) = (t.Colors.ColorNeutralStroke2, t.Colors.ColorNeutralStroke3);
                (float day, bool hasHours) = days.Get();
                float step = hasHours ? day / 48 : day;
                _ = node.Draw(
                    (context, bounds) =>
                    {
                        int count = (int)(bounds.Width / step) + 1;
                        for (int i = 0; i < count; i++)
                        {
                            bool isHalf = hasHours && i % 2 == 1;
                            context.FillRect(bounds.X + (i * step), bounds.Y, stroke, bounds.Height, isHalf ? half : whole);
                        }
                    }
                );
            });

        // An appointment within a day of a month: a dot of its category's color, its start, and its title in one line.
        private Element Line<TKey>(AppointmentLook<TKey> look)
            where TKey : notnull
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            IReadOnlySignal<Appointment<TKey>> appointment = look.Appointment;
            Element dot = Elements.Box().Width(Dot).Height(Dot).FlexShrink(0).CornerRadius(Dot / 2);
            Element time = Elements.Text(() => _timeFormat.Get().Of(appointment.Get().Start).ToString()).FlexShrink(0);
            Element title = Elements
                .Text(() => appointment.Get().Title is { Length: > 0 } text ? text : strings.Get().ScheduleNoTitleLabel)
                .TextTrimming(TextTrimming.End)
                .FlexGrow(1)
                .FlexBasis(0);
            var timeSize = new LayoutSizeState();
            _ = time.LayoutSize(timeSize);
            Computed<TitleFit> fit = Computed.Create(() =>
            {
                FluentTheme t = _theme.Get();
                return FitIn(look, Space + 2 + Dot + timeSize.Size.Get().Width + (4 * t.Spacing.SpacingHorizontalXS), t);
            });
            Computed<bool> hasSign = Computed.Create(() => appointment.Get().Repeats && fit.Get() == TitleFit.WithSign);
            Element face = Elements.Row(dot, time, title, RepeatSign(hasSign)).AlignItems(AlignItems.Center);
            Element box = Elements.Row(face.FlexGrow(1).MinWidth(0).Overflow(Overflow.Clip, Overflow.Clip));
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                FluentColors c = t.Colors;
                bool contrast = t.Variant == ThemeVariant.HighContrast;
                bool selected = look.IsSelected.Get();
                Color color = appointment.Get().Category?.Color ?? c.ColorBrandBackground;
                (_, Color ground, Color text) = ColorsOf(t, color, selected);
                _ = dot.Background(selected || contrast ? text : color);
                _ = Set(face, t.Typography.Caption1)
                    .Foreground(text)
                    .Background(selected ? ground : default)
                    .CornerRadius(t.Radii.BorderRadiusMedium)
                    .Border(1, default(Color))
                    .Gap(t.Spacing.SpacingHorizontalXS)
                    .Padding(t.Spacing.SpacingHorizontalXS, 0);
                _ = title.FontWeight(selected ? t.Typography.Caption1Strong.Weight : t.Typography.Caption1.Weight);
                SetFit(title, fit.Get(), t);
                _ = box.Padding(0, 0, Space, Space);
            });
            return box;
        }

        // The number of a day of a month: today's in a circle of the brand color, or, as a calendar's, of the window's text color in
        // high contrast, and one outside the month lighter.
        private Element MonthDay(IReadOnlySignal<DateOnly> date, IReadOnlySignal<bool> isToday, IReadOnlySignal<bool> isOutside)
        {
            IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
            Element number = Elements
                .Row(Elements.Text(() => DateFormatter.FromSkeleton(locale.Get(), "d", use24HourFormat: false).Of(date.Get()).ToString()))
                .JustifyContent(JustifyContent.Center)
                .AlignItems(AlignItems.Center)
                .MinWidth(20)
                .Height(20)
                .CornerRadius(10);
            Element row = Elements.Row(number);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                FluentColors c = t.Colors;
                bool today = isToday.Get();
                bool outside = isOutside.Get();
                bool contrast = t.Variant == ThemeVariant.HighContrast;
                _ = Set(number, today ? t.Typography.Caption1Strong : t.Typography.Caption1)
                    .Background(
                        !today ? default
                        : contrast ? c.ColorNeutralForeground1
                        : c.ColorBrandBackground
                    )
                    .Foreground(
                        today && contrast ? c.ColorNeutralBackground1
                        : today ? c.ColorNeutralForegroundOnBrand
                        : outside ? c.ColorNeutralForeground3
                        : c.ColorNeutralForeground1
                    );
                _ = row.Padding(t.Spacing.SpacingHorizontalXS, 2);
            });
            return row;
        }

        // The title over the times where the box has two lines of room, with the mark of one that repeats at its end.
        private Element Box<TKey>(AppointmentLook<TKey> look)
            where TKey : notnull
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            IReadOnlySignal<Appointment<TKey>> appointment = look.Appointment;
            Element title = Elements
                .Text(() => appointment.Get().Title is { Length: > 0 } text ? text : strings.Get().ScheduleNoTitleLabel)
                .TextTrimming(TextTrimming.End);
            Computed<TitleFit> fit = Computed.Create(() =>
            {
                FluentTheme t = _theme.Get();
                float start = look.ContinuesBefore.Get() && look.InAllDayRow ? 1 : Edge;
                return FitIn(look, Space + start + 1 + (2 * t.Spacing.SpacingHorizontalXS), t);
            });
            Computed<bool> hasSign = Computed.Create(() => appointment.Get().Repeats && fit.Get() == TitleFit.WithSign);
            Element titleBox = Elements.Box(title).FlexGrow(1).FlexBasis(0);
            Element first = Elements.Row(titleBox, RepeatSign(hasSign));
            Element face = Elements.Column(first);
            if (!look.InAllDayRow)
            {
                Computed<bool> tall = Computed.Create(() => HoursOf(look) * _hour >= TwoLines);
                _ = ThemeLayout.Append(
                    face,
                    Elements.Show(tall, () =>
                        Elements
                            .Text(() => _timeFormat.Get().OfRange(appointment.Get().Start, appointment.Get().End).ToString())
                            .TextTrimming(TextTrimming.End)
                    )
                );
            }

            // A band of a month is one line high, with the title in its middle.
            _ = face.JustifyContent(look.InMonth ? JustifyContent.Center : JustifyContent.Start);
            Element box = Elements.Row(face.FlexGrow(1).MinWidth(0).Overflow(Overflow.Clip, Overflow.Clip));
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                FluentColors c = t.Colors;
                bool selected = look.IsSelected.Get();
                Color color = appointment.Get().Category?.Color ?? c.ColorBrandBackground;
                (Color line, Color ground, Color text) = ColorsOf(t, color, selected);
                float start = look.ContinuesBefore.Get() && look.InAllDayRow ? 1 : Edge;
                _ = Set(face, t.Typography.Caption1)
                    .Foreground(text)
                    .Background(ground)
                    .CornerRadius(t.Radii.BorderRadiusMedium)
                    .Border(new BorderWidths(start, 1, 1, 1), line)
                    .Padding(t.Spacing.SpacingHorizontalXS, look.InMonth ? 0 : 1);
                _ = title.FontWeight(selected ? t.Typography.Caption1Strong.Weight : t.Typography.Caption1.Weight);
                _ = first.Gap(t.Spacing.SpacingHorizontalXS);
                SetFit(titleBox, fit.Get(), t);
                _ = box.Padding(0, 0, Space, Space);
            });
            return box;
        }

        // What the box of an appointment has room for beside a width that its edges and its other parts take: the sign goes before the
        // title's letters do, and the mark of a trimmed text, which is never cut itself, needs one letter before it. A letter and the
        // mark take 2 em at the most, and a letter takes half an em. A box in a popup, or before the first layout, has no width yet.
        private static TitleFit FitIn<TKey>(AppointmentLook<TKey> look, float taken, FluentTheme theme)
            where TKey : notnull
        {
            float em = theme.Typography.Caption1.FontSize;
            float width = look.Room?.Invoke() ?? 0;
            float room = width - taken;
            return width <= 0 || room >= (2 * em) + theme.Spacing.SpacingHorizontalXS + RepeatSize ? TitleFit.WithSign
                : room >= 2 * em ? TitleFit.Title
                : room >= em / 2 ? TitleFit.Letters
                : TitleFit.None;
        }

        // Has a title show what fits: one too narrow for a letter and the mark is trimmed past the end of what clips it, and so shows the
        // letters that fit; one with no room for a letter is not drawn.
        private static void SetFit(Element title, TitleFit fit, FluentTheme theme) =>
            _ = title
                .MinWidth(fit == TitleFit.Letters ? 4 * theme.Typography.Caption1.FontSize : 0)
                .Visibility(fit == TitleFit.None ? Visibility.Hidden : Visibility.Visible);

        private static Element RepeatSign(Computed<bool> shows) =>
            Elements.Show(shows, static () => Primitive.Icon(FluentIcons.ArrowRepeatAll16Regular, RepeatSize).FlexShrink(0));

        private static float HoursOf<TKey>(AppointmentLook<TKey> look)
            where TKey : notnull
        {
            Appointment<TKey> appointment = look.Appointment.Get();
            TimeSpan shown =
                look.ContinuesBefore.Get() ? appointment.End.TimeOfDay
                : look.ContinuesAfter.Get() ? TimeSpan.FromDays(1) - appointment.Start.TimeOfDay
                : appointment.End - appointment.Start;
            return (float)shown.TotalHours;
        }

        // The colors of an appointment's line, ground, and text. In high contrast a category has no color of its own: Highlight and
        // HighlightText are the selected one's, as WinUI's list has them (ListViewItem_themeresources.xaml line 85).
        private static (Color Line, Color Ground, Color Text) ColorsOf(FluentTheme theme, Color category, bool selected)
        {
            FluentColors c = theme.Colors;
            return (theme.Variant == ThemeVariant.HighContrast, selected) switch
            {
                (true, true) => (c.ColorBrandBackgroundHover, c.ColorBrandBackgroundHover, c.ColorNeutralForeground1Hover),
                (true, false) => (c.ColorNeutralForeground1, c.ColorNeutralBackground1, c.ColorNeutralForeground1),
                (false, true) => (category, category, TextOn(category)),
                (false, false) => (
                    category,
                    Tint(category, c.ColorNeutralBackground1, theme.Variant == ThemeVariant.Dark ? DarkTint : LightTint),
                    c.ColorNeutralForeground1
                ),
            };
        }

        private static Color Tint(Color color, Color ground, float part)
        {
            byte Mix(byte a, byte b) => (byte)MathF.Round((a * part) + (b * (1 - part)));
            return new Color(Mix(color.R, ground.R), Mix(color.G, ground.G), Mix(color.B, ground.B));
        }

        // White, or black where white would have less than 4.5:1 against the ground (WCAG 2.2, 1.4.3): one of the two always has it.
        private static Color TextOn(Color ground)
        {
            static double Linear(byte channel)
            {
                double value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }

            double luminance = (0.2126 * Linear(ground.R)) + (0.7152 * Linear(ground.G)) + (0.0722 * Linear(ground.B));
            return 1.05 / (luminance + 0.05) >= 4.5 ? Color.FromRgb(0xFFFFFF) : Color.FromRgb(0x000000);
        }

        private static Element Set(Element element, FluentTextStyle text) =>
            element.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);

        private Element More(Element text)
        {
            Element button = Elements.Row(text).AlignItems(AlignItems.Center);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                ButtonLooks looks = ButtonLooks.Of(t, ButtonAppearance.Subtle);
                _ = Set(button, t.Typography.Caption1)
                    .Foreground(looks.Foreground)
                    .CornerRadius(t.Radii.BorderRadiusMedium)
                    .Padding(t.Spacing.SpacingHorizontalXS, 0)
                    .Hovered(looks.Hovered)
                    .Pressed(looks.Pressed)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            });
            return button;
        }

        // The place a dragged appointment would go to: it floats over the others, and where the app refuses it, it has the frame of an
        // error and fades.
        private void Target(Element node, IReadOnlySignal<bool> refused) =>
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                bool isRefused = refused.Get();
                float stroke = t.Sizes.StrokeWidths.StrokeWidthThick;
                _ = node.CornerRadius(t.Radii.BorderRadiusMedium)
                    .Shadow(t.Shadows.Shadow8.Key)
                    .Border(isRefused ? stroke : 0, isRefused ? t.Colors.ColorPaletteRedBorder2 : t.Colors.ColorTransparentStroke)
                    .Opacity(isRefused ? 0.6f : 1);
            });

        private void Part(Element node, SchedulePart part)
        {
            if (part == SchedulePart.Body)
            {
                _ = node.ScrollBars(ScrollBarOptions());
            }

            if (part is SchedulePart.TimelineHour)
            {
                // The label starts at its hour's line, where a day's stands at the end of its column.
                _ = node.JustifyContent(JustifyContent.Start);
            }

            if (part is SchedulePart.Header or SchedulePart.AllDayRow)
            {
                _ = node.FlexShrink(0);
            }

            _ = Effect.Create(() => Apply(node, part, _theme.Get()));
        }

        private void Apply(Element node, SchedulePart part, FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            var ring = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            switch (part)
            {
                case SchedulePart.AllDayRow:
                    _ = node.Border(new BorderWidths(0, stroke, 0, stroke), c.ColorNeutralStroke1);
                    break;
                case SchedulePart.AllDayLabel:
                    _ = Set(node, theme.Typography.Caption1)
                        .Foreground(c.ColorNeutralForeground3)
                        .Padding(theme.Spacing.SpacingHorizontalS, theme.Spacing.SpacingVerticalXS);
                    break;
                case SchedulePart.Days:
                    _ = node.Draw(Lines(_hour, stroke, c.ColorNeutralStroke2, c.ColorNeutralStroke3));
                    break;
                case SchedulePart.Day:
                    _ = node.Border(new BorderWidths(stroke, 0, 0, 0), c.ColorNeutralStroke2);
                    break;
                case SchedulePart.Weekday:
                    _ = Set(node, theme.Typography.Caption1)
                        .Foreground(c.ColorNeutralForeground3)
                        .Padding(theme.Spacing.SpacingHorizontalS, theme.Spacing.SpacingVerticalXS);
                    break;
                case SchedulePart.WeekNumber:
                    _ = Set(node, theme.Typography.Caption1).Foreground(c.ColorNeutralForeground3).Padding(theme.Spacing.SpacingHorizontalS, 4);
                    break;
                case SchedulePart.PopupTitle:
                    _ = Set(node, theme.Typography.Body1Strong).Padding(0, 0, 0, theme.Spacing.SpacingVerticalS);
                    break;
                case SchedulePart.Month:
                    _ = node.Draw(MonthLines(stroke, c.ColorNeutralStroke2));
                    break;
                case SchedulePart.Slot:
                    _ = node.CornerRadius(theme.Radii.BorderRadiusMedium)
                        .Border(stroke, default(Color))
                        .Focused(new PaintStyle { BorderPaint = c.ColorCompoundBrandStroke })
                        .FocusVisible(ring);
                    break;
                case SchedulePart.Now:
                    // The line has no height at its time: it is drawn around it, with a dot at the day's start. An edge of the ground
                    // keeps it seen on a selected appointment of the line's own color.
                    (Color now, Color ground) = (c.ColorCompoundBrandStroke, c.ColorNeutralBackground1);
                    _ = node.Draw(
                        (context, bounds) =>
                        {
                            context.FillRect(bounds.X, bounds.Y - 2, bounds.Width, 4, ground);
                            context.FillEllipse(bounds.X, bounds.Y, 5, 5, ground);
                            context.FillLine(bounds.X, bounds.Y - 1, bounds.Width, 2, LineAxis.Height, now);
                            context.FillEllipse(bounds.X, bounds.Y, 4, 4, now);
                        }
                    );
                    break;
                case SchedulePart.TimelineNow:
                    (Color line, Color edge) = (c.ColorCompoundBrandStroke, c.ColorNeutralBackground1);
                    _ = node.Draw(
                        (context, bounds) =>
                        {
                            context.FillRect(bounds.X - 2, bounds.Y, 4, bounds.Height, edge);
                            context.FillRect(bounds.X - 1, bounds.Y, 2, bounds.Height, line);
                        }
                    );
                    break;
                case SchedulePart.TimelineHeader:
                    _ = node.Background(c.ColorNeutralBackground1).Border(new BorderWidths(0, 0, 0, stroke), c.ColorNeutralStroke1);
                    break;
                case SchedulePart.TimelineColumnHeader:
                    _ = Set(node, theme.Typography.Caption1)
                        .Foreground(c.ColorNeutralForeground3)
                        .Background(c.ColorNeutralBackground1)
                        .Border(new BorderWidths(0, 0, stroke, 0), c.ColorNeutralStroke2)
                        .Padding(theme.Spacing.SpacingHorizontalS, theme.Spacing.SpacingVerticalXS)
                        .FocusVisible(ring);
                    break;
                case SchedulePart.TimelineColumnGrip:
                    // Over the head's own line, which it is drawn on while it is dragged, as a table's (Fluent.Table.cs).
                    _ = node.Absolute(null, 0, -stroke, 0)
                        .Border(new BorderWidths(0, 0, stroke, 0), default(Color))
                        .Pressed(new PaintStyle { BorderPaint = TableLooks.Of(theme).GripPressed.Background });
                    break;
                case SchedulePart.TimelineDayHeader:
                    _ = node.Border(new BorderWidths(stroke, 0, 0, 0), c.ColorNeutralStroke2);
                    break;
                case SchedulePart.TimelineHour:
                    _ = node.Border(new BorderWidths(stroke, 0, 0, 0), c.ColorNeutralStroke2).Padding(theme.Spacing.SpacingHorizontalXS, 0, 0, 0);
                    break;
                case SchedulePart.TimelineRow:
                    _ = node.Border(new BorderWidths(0, 0, 0, stroke), c.ColorNeutralStroke2);
                    break;
                case SchedulePart.TimelineCell:
                    _ = Set(node, theme.Typography.Body1)
                        .Background(c.ColorNeutralBackground1)
                        .Border(new BorderWidths(0, 0, stroke, 0), c.ColorNeutralStroke2)
                        .Padding(theme.Spacing.SpacingHorizontalS, theme.Spacing.SpacingVerticalS);
                    break;
                case SchedulePart.TimelineGroup:
                    _ = node.Background(c.ColorNeutralBackground2)
                        .Border(new BorderWidths(0, 0, 0, stroke), c.ColorNeutralStroke2)
                        .FocusVisible(ring);
                    break;
                case SchedulePart.TimelineGroupName:
                    _ = node.Background(c.ColorNeutralBackground2).Padding(theme.Spacing.SpacingHorizontalS, 0);
                    break;
                case SchedulePart.TimelineBusy or SchedulePart.ResourceBusy:
                    _ = node.Background(c.ColorNeutralStrokeAccessible).CornerRadius(theme.Radii.BorderRadiusSmall);
                    break;
                case SchedulePart.ResourceHeader:
                    _ = Set(node, theme.Typography.Body1Strong).AlignItems(AlignItems.Center).Padding(theme.Spacing.SpacingHorizontalS, 0);
                    break;
                case SchedulePart.ResourceDetail:
                    _ = Set(node, theme.Typography.Caption1).Foreground(c.ColorNeutralForeground3);
                    break;
                case SchedulePart.ResourceGroup:
                    _ = node.Background(c.ColorNeutralBackground2)
                        .AlignItems(AlignItems.Center)
                        .Padding(theme.Spacing.SpacingHorizontalS, 0)
                        .FocusVisible(ring);
                    break;
                case SchedulePart.Appointment:
                    _ = node.CornerRadius(theme.Radii.BorderRadiusMedium).FocusVisible(ring);
                    break;
                case SchedulePart.TargetTimes:
                    _ = Set(node, theme.Typography.Caption1)
                        .Foreground(c.ColorNeutralForeground1)
                        .Background(c.ColorNeutralBackground1)
                        .CornerRadius(theme.Radii.BorderRadiusMedium)
                        .Border(stroke, c.ColorNeutralStroke1)
                        .Padding(theme.Spacing.SpacingHorizontalXS, 0);
                    break;
                case SchedulePart.Handle:
                    _ = node.Width(HandleSize)
                        .Height(HandleSize)
                        .CornerRadius(HandleSize / 2)
                        .Background(c.ColorNeutralBackground1)
                        .Border(theme.Sizes.StrokeWidths.StrokeWidthThick, c.ColorCompoundBrandStroke);
                    break;
                case SchedulePart.Range:
                    // The lines of the hours and the appointments show through it. A high contrast has no see-through color, so the range
                    // has the surface's own ground there, as an appointment has, and the lines stop at its frame instead of crossing its times.
                    Color brand = c.ColorCompoundBrandStroke;
                    _ = Set(node, theme.Typography.Caption1)
                        .Foreground(c.ColorNeutralForeground1)
                        .Background(
                            theme.Variant == ThemeVariant.HighContrast ? c.ColorNeutralBackground1 : new Color(brand.R, brand.G, brand.B, RangeAlpha)
                        )
                        .CornerRadius(theme.Radii.BorderRadiusMedium)
                        .Border(theme.Variant == ThemeVariant.HighContrast ? theme.Sizes.StrokeWidths.StrokeWidthThick : stroke, brand)
                        .Padding(theme.Spacing.SpacingHorizontalXS, 1);
                    break;
                default:
                    break;
            }
        }

        // The lines at the top of each week and at the start of each day.
        private static DrawFunc MonthLines(float stroke, Color color) =>
            (context, bounds) =>
            {
                for (int week = 0; week < 6; week++)
                {
                    context.FillLine(bounds.X, bounds.Y + (bounds.Height * week / 6), bounds.Width, stroke, LineAxis.Height, color);
                }

                for (int day = 0; day < 7; day++)
                {
                    context.FillLine(bounds.X + (bounds.Width * day / 7), bounds.Y, stroke, bounds.Height, LineAxis.Width, color);
                }
            };

        // The lines at the top of each hour and, lighter, at its half.
        private static DrawFunc Lines(float hour, float stroke, Color whole, Color half) =>
            (context, bounds) =>
            {
                for (int i = 0; i < 24; i++)
                {
                    float top = bounds.Y + (i * hour);
                    context.FillLine(bounds.X, top, bounds.Width, stroke, LineAxis.Height, whole);
                    context.FillLine(bounds.X, top + (hour / 2), bounds.Width, stroke, LineAxis.Height, half);
                }
            };
    }
}
