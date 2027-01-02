using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The schedule (design §13.1, "予定表").
/// </content>
public static partial class Primitive
{
    // The width of the column of the hours' labels, and the height of a line of the all-day row, which the theme sets.
    private static readonly ScheduleDress NoScheduleDress = new();

    /// <summary>
    /// Makes a schedule (design §13.1, "予定表"): the heads of the days, a row of the all-day appointments, and a grid of the hours
    /// that scrolls, with the appointments of a day side by side where they overlap; or the six weeks of a month, each day with the lines
    /// it has room for and a button that opens all of the day's where some are left out; or a timeline, which goes from left to right
    /// with a row for each of <see cref="ScheduleOptions{TKey}.Resources"/>. A press selects an appointment, or moves the
    /// slot to a free time; the arrows move from the slot or the appointment that has the focus, and Page Up and Page Down show the
    /// days before and after. Tab stops at one appointment and at the slot. The schedule takes the height its parent gives it: the grid
    /// of the hours takes what the heads and the all-day row leave of it, and the weeks of a month share it equally.
    /// </summary>
    /// <remarks>
    /// Assistive technology reads the schedule as a grid named by the days shown, but a change of the days is not read out by itself:
    /// show the days in a text of its own, as a heading above the schedule, with <see cref="SemanticsLive.Polite"/>
    /// (<see cref="AccessibilityInfo.Live"/>). Give that setting to no element around the schedule: Narrator would read every
    /// appointment shown each time the days change.
    ///
    /// Where neither the schedule nor its parent has a height, as in a column that is as tall as its content, the grid is as tall as
    /// its 24 hours and does not scroll, and a month has two lines a day. For a schedule that fills the window, put it in a column
    /// with the window's height (<see cref="ElementExtensions.HeightFraction(Element, float)"/> of 1) and let it grow
    /// (<see cref="ElementExtensions.FlexGrow(Element, float)"/>).
    /// </remarks>
    /// <typeparam name="TKey">The type of an appointment's key.</typeparam>
    /// <param name="appointments">Returns the appointments of the days shown, the first and the last included; those outside are left
    /// out. It is called again when the days change, and when a signal it read changes.</param>
    /// <param name="options">The days, the selection, the hours, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The schedule.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">Two appointments have one key, or one ends before it starts.</exception>
    public static Element Schedule<TKey>(Func<DateRange, IReadOnlyList<Appointment<TKey>>> appointments, ScheduleOptions<TKey>? options = null)
        where TKey : notnull => Schedule(appointments, options, NoScheduleDress);

    /// <summary>
    /// Makes a schedule with the sizes of a theme, and gives the theme the nodes of its parts.
    /// </summary>
    /// <typeparam name="TKey">The type of an appointment's key.</typeparam>
    /// <param name="appointments">Returns the appointments of the days shown.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="dress">What the theme gives.</param>
    /// <returns>The schedule.</returns>
    internal static Element Schedule<TKey>(
        Func<DateRange, IReadOnlyList<Appointment<TKey>>> appointments,
        ScheduleOptions<TKey>? options,
        ScheduleDress dress
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(appointments);
        RequireScope(nameof(Schedule));
        return new ScheduleState<TKey>(appointments, options ?? new ScheduleOptions<TKey>(), dress).Build();
    }

    /// <summary>
    /// Returns the days a view shows of a date, in their order (design §13.1, "予定表", "表示").
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="date">The date, which is one of the days, but for a weekend's in the week without it.</param>
    /// <param name="firstDay">The first day of a week; <see langword="null"/> for the locale's.</param>
    /// <param name="locale">The locale.</param>
    /// <returns>The days, at least one.</returns>
    internal static IReadOnlyList<DateOnly> ScheduleDates(ScheduleView view, DateOnly date, DayOfWeek? firstDay, LocaleData locale)
    {
        int count =
            view.IsMonth ? 42
            : view.IsTimelineMonth ? DateTime.DaysInMonth(date.Year, date.Month)
            : view.Step;
        date = view.StepsByMonth ? new DateOnly(date.Year, date.Month, 1) : date;
        int first =
            view.IsMonth || view.IsWeek
                ? date.DayNumber - (((int)date.DayOfWeek - (int)(firstDay ?? locale.FirstDayOfWeek) + 7) % 7)
                : date.DayNumber;
        first = Math.Clamp(first, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber - count + 1);
        var dates = new List<DateOnly>(count);
        for (int i = 0; i < count; i++)
        {
            var day = DateOnly.FromDayNumber(first + i);
            if (!view.SkipsWeekend || !IsWeekend(day.DayOfWeek, locale))
            {
                dates.Add(day);
            }
        }

        return dates;
    }

    /// <summary>
    /// Returns the date some days from another, the first or the last there is when it would lie past it.
    /// </summary>
    /// <param name="from">The date.</param>
    /// <param name="days">The days to add.</param>
    /// <returns>The date reached.</returns>
    internal static DateOnly ScheduleDate(DateOnly from, int days) =>
        DateOnly.FromDayNumber(Math.Clamp(from.DayNumber + days, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));

    /// <summary>
    /// Returns the function that reads today on the window's clock.
    /// </summary>
    /// <returns>The function, which may be called after the build.</returns>
    internal static Func<DateOnly> ScheduleClock()
    {
        UiWindow window = UiTree.Current!.MainWindow;
        return () => DateOnly.FromDateTime(window.Time.GetLocalNow().DateTime);
    }

    // Whether a day is of the locale's weekend.
    private static bool IsWeekend(DayOfWeek day, LocaleData locale)
    {
        int from = (int)locale.WeekendStart;
        int length = (((int)locale.WeekendEnd - from + 7) % 7) + 1;
        return (((int)day - from + 7) % 7) < length;
    }

    // The time from now to the next midnight on a clock, a second when the clock or the zone moved past it.
    private static TimeSpan UntilMidnight(TimeProvider time)
    {
        DateTimeOffset now = time.GetLocalNow();
        DateTime midnight = now.Date.AddDays(1);
        TimeSpan offset = time.LocalTimeZone.GetUtcOffset(midnight);
        TimeSpan wait = new DateTimeOffset(midnight, offset) - now;
        return wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(1);
    }

    // One schedule: the days shown, the places of their appointments, the slot, and the clock. Its month is in ScheduleMonth.cs.
    private sealed partial class ScheduleState<TKey>
        where TKey : notnull
    {
        private const int DayMinutes = 24 * 60;

        // The lines of the all-day row before the button of the others (the owner's answer, Issue #1915's comment 8069313825).
        private const int AllDayLines = 5;

        // The least minutes a box covers when a slot is longer: 12 pixels at the default height of an hour.
        private const int LeastMinutes = 15;

        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        // The same days, told by their values, so that a write that shows the same days makes nothing again.
        private static readonly EqualityComparer<IReadOnlyList<DateOnly>> SameDates = EqualityComparer<IReadOnlyList<DateOnly>>.Create(
            static (a, b) => ReferenceEquals(a, b) || (a is not null && b is not null && a.SequenceEqual(b)),
            static dates => dates.Count
        );

        private readonly Func<DateRange, IReadOnlyList<Appointment<TKey>>> _appointments;
        private readonly ScheduleOptions<TKey> _options;
        private readonly ScheduleDress _dress;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private readonly UiTree _tree;
        private readonly IReadOnlySignal<LocaleData> _locale = Localization.Data.Use();
        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();
        private readonly IReadOnlySignal<bool>? _use24;
        private readonly Signal<ScheduleView> _view;
        private readonly Signal<DateOnly> _date;
        private readonly Signal<Appointment<TKey>?> _selected;
        private readonly Signal<DateOnly> _today;
        private readonly Signal<int> _minute;

        // The slot the keys are on. Its day may be outside the days shown, after the app shows others: SlotDay is the one drawn.
        private readonly Signal<DateOnly> _slotDate;
        private readonly Signal<int> _slotIndex;
        private readonly Computed<IReadOnlyList<DateOnly>> _dates;
        private readonly Computed<ScheduleLayout<TKey>> _layout;

        // The formats of the appointments' times and days. A format reads its locale's patterns of a range at its first one, so the
        // appointments share it.
        private readonly Computed<DateFormatter> _timeFormat;
        private readonly Computed<DateFormatter> _dayTimeFormat;
        private readonly Computed<DateFormatter> _dayFormat;
        private readonly Computed<DateFormatter> _dateFormat;

        // The boxes made and what each shows, by their nodes, and a count of the times one came to show another appointment.
        private readonly Dictionary<NodeHandle, ScheduleSegment<TKey>> _boxes = [];
        private readonly Signal<int> _taken = Signal.Create(0);

        // The columns of the days, which other days take.
        private readonly ScheduleRows<DateOnly> _columns = new();

        // What places a box of an appointment, one of each for every box.
        private readonly Action<NodeHandle, ScheduleSegment<TKey>> _placeBar;
        private readonly Action<NodeHandle, ScheduleSegment<TKey>> _placeTimed;
        private readonly Action<NodeHandle, ScheduleSegment<TKey>> _placeInMonth;

        // The width of a day in the grid shown, from the size the last layout gave its days: one for all of the boxes.
        private readonly LayoutSizeState _daysSize = new();
        private readonly Computed<float> _dayWidth;

        private NodeHandle _root;
        private NodeHandle _days;
        private NodeHandle _slot;
        private NodeHandle _stop;
        private ITimer? _clock;
        private bool _disposed;

        // The day the keys are on in a box of many days.
        private DateOnly _activeDate;

        public ScheduleState(Func<DateRange, IReadOnlyList<Appointment<TKey>>> appointments, ScheduleOptions<TKey> options, ScheduleDress dress)
        {
            (_appointments, _options, _dress) = (appointments, options, dress);
            (_placeBar, _placeTimed, _placeInMonth) = (PlaceBar, PlaceTimed, PlaceInMonth);
            _tree = UiTree.Current!;
            (_scroller, _filler) = (new DragScroller(this), new Filler(this));
            _use24 = Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? use24) ? use24 : null;
            DateTime now = _tree.MainWindow.Time.GetLocalNow().DateTime;
            _today = Signal.Create(DateOnly.FromDateTime(now));
            _minute = Signal.Create(MinuteOf(now));
            _view = options.View ?? Signal.Create(ScheduleView.Week);
            _date = options.Date ?? Signal.Create(_today.Peek());
            _selected = options.Selected ?? Signal.Create<Appointment<TKey>?>(null);
            _slotDate = Signal.Create(_today.Peek());
            _slotIndex = Signal.Create(MinuteOf(options.InitialTime) / options.SlotMinutes);
            _isMonth = Computed.Create(() => _view.Get().IsMonth);
            _isTimeline = Computed.Create(() => _view.Get().IsTimeline);
            _isColumns = Computed.Create(() => _view.Get().HasResourceColumns && options.Resources is not null);
            _dates = Computed.Create(DatesShown, SameDates);
            _layout = Computed.Create(Place);
            _month = Computed.Create(PlaceMonth);
            _dayWidth = Computed.Create(() =>
                _isMonth.Get() ? _monthSize.Size.Get().Width / WeekDays
                : _columnWidth.Get() is { } shown ? shown.Get()
                : _daysSize.Size.Get().Width / _dates.Get().Count
            );
            _lines = Computed.Create(LinesOfADay);
            _fit = Computed.Create(() => _month.Get().Fit(_lines.Get()));
            _collapsed = options.CollapsedGroups ?? Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
            _axis = Computed.Create(() => new ScheduleTimelineAxis(_dates.Get(), _view.Get().IsTimelineMonth, Least));
            _timelineGiven = Computed.Create(() => _appointments(new DateRange(_dates.Get()[0], _dates.Get()[^1])));
            _timelinePlaced = Computed.Create(PlaceTimeline);
            _timeline = Computed.Create(() => _timelinePlaced.Get().Folded(_collapsed.Get()));
            _columnsPlaced = Computed.Create(PlaceColumns);
            _columnsShown = Computed.Create(() => _columnsPlaced.Get().Collapse(_collapsed.Get()));
            _timeFormat = Computed.Create(() => DateFormatter.FromSkeleton(_locale.Get(), "jm", Use24));
            _dayTimeFormat = Computed.Create(() => DateFormatter.FromSkeletons(_locale.Get(), "yMMMMd", "jm", Use24));
            _dayFormat = Computed.Create(() => DateFormatter.FromSkeleton(_locale.Get(), "yMMMMd", use24HourFormat: false));
            _dateFormat = Computed.Create(() => DateFormatter.FromSkeleton(_locale.Get(), "yMMMMEEEEd", use24HourFormat: false));
            _dialogs = AsksScope ? _options.Scoping!.UseDialogs() : null;
        }

        // The least minutes a box covers.
        private int Least => Math.Min(_options.SlotMinutes, LeastMinutes);

        private bool Use24 => _use24?.Get() ?? false;

        // Whether a box may show another appointment: the app's look may hold what belongs to the one it was made for.
        private bool ReusesBoxes => _options.Appointment is null || _dress.ReusesLooks;

        public Element Build()
        {
            // The first call throws the app's mistake to the caller; a later one goes to ErrorReporting.
            _ = DatesPlaced();

            // A column would else keep it as tall as its hours, past the height the column has.
            // The reason the app refused a change for is over the grid of the days, that of the month, and the timeline.
            Element grid = Show(_isMonth, MonthGrid, () => Show(_isTimeline, TimelineGrid, () => Show(_isColumns, ColumnsGrid, DaysGrid)));
            bool explains = Changes || _options.Delete is not null;
            Element root = (explains ? Column(grid, ReasonAnchor()) : Column(grid)).MinHeight(0);
            _root = root.Node;
            _ = Effect.Create(DescribeRoot);
            _ = Effect.Create(FillInView);
            Scope.OnCleanup(() => _filler.LeaveClock());

            // It reads the view alone, so it runs before what reads the days: the app is not asked for the days shown before.
            _ = Effect.Create(ShowChosenDay);
            StartClock();
            return WithDrag(root)
                .PartKeyContext(PrimitiveKeyBindings.ScheduleContext)
                .OnActionsOf<ScheduleAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn);
        }

        private Element DaysGrid()
        {
            Element grid = Column(Header().FlexShrink(0), AllDayRow().FlexShrink(0), Body());
            _ = Effect.Create(SyncStop);
            return grid.FlexGrow(1).FlexShrink(1).MinHeight(0);
        }

        private static int MinuteOf(DateTime time) => (time.Hour * 60) + time.Minute;

        private static int MinuteOf(TimeOnly time) => (time.Hour * 60) + time.Minute;

        // It reads _isMonth, _isTimeline, and _isColumns and not the view alone, so that what reads the days is deeper than the switches of the
        // grids, which then run first: the grid that goes never makes the days of the one that comes.
        private IReadOnlyList<DateOnly> DatesShown()
        {
            _ = _isTimeline.Get();
            _ = _isColumns.Get();
            ScheduleView view = _isMonth.Get() ? ScheduleView.Month : _view.Get();
            return ScheduleDates(view, _date.Get(), _options.FirstDayOfWeek, _locale.Get());
        }

        private ScheduleLayout<TKey> Place()
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            IReadOnlyList<Appointment<TKey>> appointments = _appointments(new DateRange(dates[0], dates[^1]));
            return ScheduleLayout<TKey>.Create(appointments, dates, Least);
        }

        private static int IndexOf(IReadOnlyList<DateOnly> dates, DateOnly date)
        {
            for (int i = 0; i < dates.Count; i++)
            {
                if (dates[i] == date)
                {
                    return i;
                }
            }

            return -1;
        }

        private void Tell(Element node, SchedulePart part) => _dress.Part?.Invoke(node, part);

        // A part of the width of a day: every row of the days shares its width in the same way, so that their columns line up.
        private static Element OneDay(Element day) => day.FlexGrow(1).FlexBasis(0).MinWidth(0);

        private Element Header()
        {
            Element days = Row().FlexGrow(1).For(_dates, static date => date, date => DayHeader(date.Get()));
            Element header = Row(Box().Width(_dress.AxisWidth).FlexShrink(0), days);
            Tell(header, SchedulePart.Header);
            return header;
        }

        private Element DayHeader(DateOnly date)
        {
            Element head = OneDay(DayHead(date, out Element content));
            _ = content.FlexGrow(1).MinWidth(0);
            Tell(head, SchedulePart.DayHeader);
            return head;
        }

        // The head of a day around its content, with its name for assistive technology.
        private Element DayHead(DateOnly date, out Element content)
        {
            Computed<bool> isToday = Computed.Create(() => _today.Get() == date);
            content = _options.DayHeader?.Invoke(date, isToday) ?? Elements.Text(() => Format("MMMEd", date));
            Element head = Row(content);
            _ = Effect.Create(() =>
            {
                PrimitiveStrings strings = _strings.Get();
                string name = Format("yMMMMEEEEd", date);
                name = isToday.Get() ? strings.CalendarDayLabel(name, strings.CurrentDateLabel) : name;
                _tree.SetPartAccessibility(head.Node, Roles.ColumnHeader with { Name = name });
            });
            return head;
        }

        private string Format(string skeleton, DateOnly date) =>
            DateFormatter.FromSkeleton(_locale.Get(), skeleton, use24HourFormat: false).Of(date).ToString();

        // The row of the appointments of whole days: at least one line, at most AllDayLines and the line of the buttons that open the
        // others.
        private Element AllDayRow()
        {
            Element label = Box(Elements.Text(() => _strings.Get().ScheduleAllDayLabel)).Width(_dress.AxisWidth).FlexShrink(0);
            Tell(label, SchedulePart.AllDayLabel);
            _tree.SetPartAccessibility(label.Node, new AccessibilityInfo { Excluded = true });
            var rows = new ScheduleRows<TKey>();
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> shown = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                InRows(rows, [.. _layout.Get().AllDay.Where(static segment => segment.Lane < AllDayLines)])
            );
            Element bars = Boxes(rows, shown, shown, allDay: true);
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(
                    bars.Node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.List,
                        Name = _strings.Get().ScheduleAllDayLabel,
                        SizeOfSet = shown.Get().Count,
                    }
                )
            );
            Element more = Row().For(_dates, static date => date, date => MoreButton(date.Get()));
            Fill(more.Node);
            Element area = Row(more, bars).FlexGrow(1);
            AddLayers(area, allDay: true);
            _allDayArea = area.Node;
            if (OpensNew)
            {
                _ = area.On(PointerEventKind.Click, EventPhase.Bubble, PressDay);
            }

            _ = Effect.Create(() =>
            {
                int rows = _layout.Get().AllDayRows;
                _ = area.Height((rows > AllDayLines ? AllDayLines + 1 : Math.Max(rows, 1)) * _dress.AllDayHeight);
            });
            Element row = Row(label, area);
            Tell(row, SchedulePart.AllDayRow);
            return row;
        }

        // The place under the last line of a day, with the button that opens the appointments that have no line.
        private Element MoreButton(DateOnly date)
        {
            Computed<int> hidden = Computed.Create(() => HiddenOn(date).Count);
            Element day = OneDay(Box(Show(Computed.Create(() => hidden.Get() > 0), () => More(date, hidden))));
            return day.Padding(0, AllDayLines * _dress.AllDayHeight, 0, 0);
        }

        private Element More(DateOnly date, Computed<int> hidden)
        {
            Signal<bool> open = Signal.Create(false);
            Element text = Elements.Text(() => _strings.Get().ScheduleMoreLabel(hidden.Get()));
            Element button = (_dress.More?.Invoke(text) ?? Box(text)).Height(_dress.AllDayHeight).Focusable().OnClick(() => open.Set(true));
            _tree.SetPartAccessibility(button.Node, Roles.Button);
            return WithButtonKeys(button, acceptsEnter: true).Flyout(open, () => HiddenList(date, open));
        }

        private IReadOnlyList<ScheduleSegment<TKey>> HiddenOn(DateOnly date)
        {
            ScheduleLayout<TKey> layout = _layout.Get();
            int day = IndexOf(layout.Dates, date);
            return [.. layout.AllDay.Where(segment => segment.Lane >= AllDayLines && Covers(segment, day))];
        }

        // The popup of a day: every appointment of whole days, as the day of a month's "more" shows all of them.
        private Element HiddenList(DateOnly date, Signal<bool> open)
        {
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> all = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
            {
                ScheduleLayout<TKey> layout = _layout.Get();
                int day = IndexOf(layout.Dates, date);
                return [.. layout.AllDay.Where(segment => Covers(segment, day))];
            });
            return PopupList(date, all, open);
        }

        // A day's appointments under its date.
        private Element PopupList(DateOnly date, Computed<IReadOnlyList<ScheduleSegment<TKey>>> all, Signal<bool> open)
        {
            Element list = Column().For(all, KeyOf, segment => HiddenItem(segment, all, open));
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(
                    list.Node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.List,
                        Name = Format("yMMMMEEEEd", date),
                        SizeOfSet = all.Get().Count,
                    }
                )
            );

            // The list has the date as its name, so its text is not read a second time.
            Element title = Box(Elements.Text(() => Format("yMMMMEEEEd", date)));
            _tree.SetPartAccessibility(title.Node, new AccessibilityInfo { Excluded = true });
            Tell(title, SchedulePart.PopupTitle);
            Element content = Column(title, list);
            return _dress.Popup?.Invoke(content) ?? content;
        }

        // Space and a press select it; Enter and a second press open it, where the app has an editor, and close the popup.
        private Element HiddenItem(
            IReadOnlySignal<ScheduleSegment<TKey>> segment,
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> list,
            Signal<bool> open
        )
        {
            Element item = Content(segment, list, allDay: segment.Get().End == 0, isPlaced: false, out _).Height(_dress.AllDayHeight);
            void OpenIt()
            {
                Appointment<TKey> appointment = segment.Get().Appointment;
                if (CanOpen(appointment))
                {
                    open.Set(false);
                    Request(appointment);
                }
            }

            _ = item.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
            {
                _selected.Set(segment.Get().Appointment);
                if (e.ClickCount == 2)
                {
                    OpenIt();
                }
            });
            if (OpensExisting)
            {
                _ = item.On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                {
                    if (e.Key == Key.Enter && e.Modifiers == KeyModifiers.None)
                    {
                        e.StopPropagation();
                        _selected.Set(segment.Get().Appointment);
                        OpenIt();
                    }
                });
            }

            return WithButtonKeys(item, acceptsEnter: !OpensExisting);
        }

        // What an element of a list stands for: an appointment that turns from a band into a line has another look, and a later part
        // of a band takes no focus.
        private static (TKey Key, bool IsLine, bool FollowsPart) KeyOf(ScheduleSegment<TKey> segment) =>
            (segment.Appointment.Key, segment.End > 0, segment.FollowsPart);

        private static bool Covers(in ScheduleSegment<TKey> segment, int day) => day >= segment.Day && day < segment.Day + segment.Days;

        private Element Body()
        {
            float height = 24 * _options.HourHeight;
            var labels = new Element[24];
            for (int hour = 0; hour < labels.Length; hour++)
            {
                labels[hour] = Box(HourLabel(new TimeOnly(hour, 0))).Height(_options.HourHeight);
            }

            Element axis = Column(labels).Width(_dress.AxisWidth).FlexShrink(0);
            _tree.SetPartAccessibility(axis.Node, new AccessibilityInfo { Excluded = true });
            Computed<IReadOnlyList<DateOnly>> dates = Computed.Create(() =>
            {
                IReadOnlyList<DateOnly> shown = _dates.Get();
                _columns.Show(shown, static date => date, static _ => true);
                return shown;
            });
            Element columns = Row().For(dates, _columns.Of, DayColumn);
            Fill(columns.Node);

            // Over the columns, so that its focus ring shows on an appointment too; the pointer goes through it.
            Element slot = Box().Focusable().HitTestVisible(false);
            _slot = slot.Node;
            Tell(slot, SchedulePart.Slot);
            _ = Effect.Create(ShowSlot);
            if (OpensNew)
            {
                // The slot has the focus during a trace, whose times show where it is.
                _ = Effect.Create(() => _tree.SetOpacity(slot.Node, _traced.Get() is null ? 1 : 0));
            }

            Element days = Row(columns);
            AddLayers(days, allDay: false);
            _tree.AppendChild(days.Node, slot.Node);
            _ = days.FlexGrow(1).Height(height).On(PointerEventKind.Click, EventPhase.Bubble, PressTime).LayoutSize(_daysSize);
            _days = days.Node;
            Tell(days, SchedulePart.Days);
            _scroll.ScrollTo(new Vector2(0, MinuteOf(_options.InitialTime) * _options.HourHeight / 60));

            // As tall as the hours where no height is given, as a list; in a height, what the rows above leave of it.
            Element body = ScrollView(Row(axis, days), _scroll).FlexGrow(1).FlexShrink(1);
            _body = body.Node;
            Tell(body, SchedulePart.Body);
            return body;
        }

        private Element HourLabel(TimeOnly time) =>
            _options.TimeLabel?.Invoke(time) ?? Elements.Text(() => DateFormatter.FromSkeleton(_locale.Get(), "j", Use24).Of(time).ToString());

        // The layers of what a drag shows, over the appointments: only those of the drags the app takes.
        private void AddLayers(Element parent, bool allDay)
        {
            if (OpensNew)
            {
                _tree.AppendChild(parent.Node, RangeLayer(allDay).Node);
            }

            if (Changes)
            {
                _tree.AppendChild(parent.Node, DragLayer(allDay).Node);
            }
        }

        // The rows of boxes that show the segments: a box whose appointment left goes to one that came, unless it is held.
        private ScheduleSegment<TKey>[] InRows(ScheduleRows<TKey> rows, ScheduleSegment<TKey>[] segments)
        {
            rows.Show(segments, static segment => segment.Appointment.Key, node => ReusesBoxes && _boxes.ContainsKey(node) && !IsHeld(node));
            return segments;
        }

        // Whether the user holds a box: it has the focus, a press, the mouse, a drag, the standard editor, or a question about its
        // appointment. Such a box goes with its appointment.
        private bool IsHeld(NodeHandle node) =>
            node == _tree.WindowOfPart(_root).Focus.Focused
            || node == _edged
            || (_tree.Nodes.GetRef(node).Pseudo & PseudoState.Pressed) != 0
            || (_before is { } dragged && Keys.Equals(_boxes[node].Appointment.Key, dragged.Key))
            || (_edited is { } edited && Keys.Equals(_boxes[node].Appointment.Key, edited.Key))
            || (_question is { } question && Keys.Equals(_boxes[node].Appointment.Key, question.Before.Key));

        // The boxes of the segments made of a list, filling the parent.
        private Element Boxes(
            ScheduleRows<TKey> rows,
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> made,
            IReadOnlySignal<IReadOnlyList<ScheduleSegment<TKey>>> list,
            bool allDay
        )
        {
            Element boxes = Box()
                .For(
                    made,
                    segment => rows.Of(segment.Appointment.Key),
                    segment =>
                    {
                        Element box = AppointmentBox(segment, list, allDay);
                        rows.Made(segment.Get().Appointment.Key, box.Node);
                        return box;
                    }
                );
            Fill(boxes.Node);
            return boxes;
        }

        // A day's column: its appointments, a list named by the day and how many they are, and the line of now while it is today. It shows
        // another day once the schedule does.
        private Element DayColumn(IReadOnlySignal<DateOnly> date)
        {
            Computed<ScheduleSegment<TKey>[]> segments = Computed.Create(() =>
            {
                ScheduleLayout<TKey> layout = _layout.Get();
                int day = IndexOf(layout.Dates, date.Get());
                return day < 0 ? [] : layout.Timed[day];
            });
            var fill = new DayFill();
            _fills.Add(fill);
            Scope.OnCleanup(() => _fills.Remove(fill));
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> made = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                InRows(fill.Rows, Choose(fill, segments.Get()))
            );
            Element list = Boxes(fill.Rows, made, segments, allDay: false);
            _ = Effect.Create(() =>
            {
                _ = made.Get();
                if (fill.Left > 0)
                {
                    _filling.Set(true);
                }
            });
            DateOnly named = date.Get();
            _ = Effect.Create(() =>
            {
                PrimitiveStrings strings = _strings.Get();
                DateOnly day = date.Get();
                if (day != named)
                {
                    // Another list for assistive technology, as the days' own columns were.
                    named = day;
                    _tree.RenewAccessibility(list.Node);
                }

                string name = strings.CalendarDayLabel(Format("yMMMMEEEEd", day), strings.ScheduleCountLabel(segments.Get().Length));
                _tree.SetPartAccessibility(
                    list.Node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.List,
                        Name = name,
                        SizeOfSet = segments.Get().Length,
                    }
                );
            });
            Element now = Box().HitTestVisible(false);
            _tree.SetPartAccessibility(now.Node, new AccessibilityInfo { Excluded = true });
            Tell(now, SchedulePart.Now);
            _ = Effect.Create(() =>
            {
                bool shown = _options.ShowNow && _today.Get() == date.Get();
                _tree.SetVisibility(now.Node, shown ? Visibility.Visible : Visibility.Hidden);
                if (shown)
                {
                    SetPlace(now.Node, 0, (float)_minute.Get() / DayMinutes, 1, 0);
                }
            });
            Element column = OneDay(Row(list, now));
            Tell(column, SchedulePart.Day);
            return column;
        }

        // An appointment's box in the grid of the hours or in the all-day row.
        private Element AppointmentBox(
            IReadOnlySignal<ScheduleSegment<TKey>> segment,
            IReadOnlySignal<IReadOnlyList<ScheduleSegment<TKey>>> list,
            bool allDay
        ) => AppointmentBox(segment, list, allDay, allDay ? _placeBar : _placeTimed);

        // An appointment's box where a function places it, which takes the focus and the press.
        private Element AppointmentBox(
            IReadOnlySignal<ScheduleSegment<TKey>> segment,
            IReadOnlySignal<IReadOnlyList<ScheduleSegment<TKey>>> list,
            bool allDay,
            Action<NodeHandle, ScheduleSegment<TKey>> place
        )
        {
            Element box = Content(segment, list, allDay, isPlaced: true, out Computed<bool> isSelected);
            NodeHandle node = box.Node;
            if (segment.Get().FollowsPart)
            {
                return LaterPart(box, segment, isSelected, place);
            }

            _ = box.TabStop(false);

            Scope.OnCleanup(() => _boxes.Remove(node));
            _ = Effect.Create(() =>
            {
                ScheduleSegment<TKey> at = segment.Get();
                if (!_boxes.TryGetValue(node, out ScheduleSegment<TKey> was))
                {
                    if (_dragging.Peek() && Keys.Equals(at.Appointment.Key, _before!.Key))
                    {
                        _tree.SetOpacity(node, DraggedOpacity);
                    }

                    // It may be the one that Tab stops at.
                    _taken.Set(_taken.Peek() + 1);
                }
                else if (!Keys.Equals(was.Appointment.Key, at.Appointment.Key))
                {
                    // Another appointment is another node for assistive technology, and may be the one that Tab stops at.
                    _tree.RenewAccessibility(node);
                    _taken.Set(_taken.Peek() + 1);
                }

                _boxes[node] = at;
                place(node, at);
            });
            _ = Effect.Create(() => _tree.SetPseudoState(node, PseudoState.Selected, isSelected.Get()));
            return box.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
            {
                e.StopPropagation();
                _ = _tree.WindowOfPart(_root).Focus.Focus(node);
                _selected.Set(segment.Get().Appointment);
                if (e.ClickCount == 2)
                {
                    Request(segment.Get().Appointment);
                }
            });
        }

        private void PlaceTimed(NodeHandle node, ScheduleSegment<TKey> at)
        {
            float width = 1f / at.Lanes;
            SetPlace(node, at.Lane * width, at.Start / DayMinutes, width, (at.End - at.Start) / DayMinutes);
        }

        private void PlaceBar(NodeHandle node, ScheduleSegment<TKey> at)
        {
            float days = _dates.Get().Count;
            var inset = new EdgeInsets<LengthPercentageAuto>(
                LengthPercentageAuto.Percent(at.Day / days),
                LengthPercentageAuto.Px(at.Lane * _dress.AllDayHeight),
                LengthPercentageAuto.Auto,
                LengthPercentageAuto.Auto
            );
            SetPlace(node, inset, Length.Percent(at.Days / days), Length.Px(_dress.AllDayHeight));
        }

        // The width that PlaceTimed, PlaceBar, or PlaceInMonth gives a box: an all-day one has no times. It is 0 before the first layout.
        private float WidthOf(in ScheduleSegment<TKey> at) =>
            at.End == 0 || _view.Peek().IsMonth ? _dayWidth.Get() * at.Days : _dayWidth.Get() / at.Lanes;

        // The content of an appointment's box, the app's or the title.
        private Element Look(IReadOnlySignal<ScheduleSegment<TKey>> segment, bool allDay, bool isPlaced, IReadOnlySignal<bool> isSelected)
        {
            Computed<Appointment<TKey>> appointment = Computed.Create(() => segment.Get().Appointment);
            return _options.Appointment?.Invoke(
                new AppointmentLook<TKey>(
                    appointment,
                    isSelected,
                    allDay,
                    Computed.Create(() => segment.Get().ContinuesBefore),
                    Computed.Create(() => segment.Get().ContinuesAfter)
                )
                {
                    // The lists that a timeline's buttons open are those of a month's.
                    InMonth = _view.Peek().IsMonth || _view.Peek().IsTimeline,
                    Room = isPlaced && _dress.ReusesLooks ? () => WidthOf(segment.Get()) : null,
                }
            )
                ?? Elements.Text(() => TitleOf(appointment.Get()));
        }

        // An appointment's look in a box that takes the focus and has its name and its place in the list it is in.
        private Element Content(
            IReadOnlySignal<ScheduleSegment<TKey>> segment,
            IReadOnlySignal<IReadOnlyList<ScheduleSegment<TKey>>> list,
            bool allDay,
            bool isPlaced,
            out Computed<bool> selected
        )
        {
            Computed<Appointment<TKey>> appointment = Computed.Create(() => segment.Get().Appointment);
            Computed<bool> isSelected = Computed.Create(() =>
                _selected.Get() is { } chosen && Keys.Equals(chosen.Key, segment.Get().Appointment.Key)
            );
            selected = isSelected;
            Element box = Row(Look(segment, allDay, isPlaced, isSelected).FlexGrow(1).MinWidth(0));
            Tell(box, SchedulePart.Appointment);
            if (segment.Get().FollowsPart)
            {
                _tree.SetPartAccessibility(box.Node, new AccessibilityInfo { Excluded = true });
                return box;
            }

            _ = box.Focusable();
            Computed<int> place = Computed.Create(() =>
            {
                IReadOnlyList<ScheduleSegment<TKey>> all = list.Get();
                int at = 0;
                while (at < all.Count && !Keys.Equals(all[at].Appointment.Key, segment.Get().Appointment.Key))
                {
                    at++;
                }

                return at < all.Count ? at + 1 : 0;
            });
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(
                    box.Node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.ListItem,
                        Name = NameOf(appointment.Get()),
                        PositionInSet = place.Get(),
                        States = isSelected.Get() ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                    }
                )
            );
            return box;
        }

        private string TitleOf(Appointment<TKey> appointment) =>
            appointment.Title.Length > 0 ? appointment.Title : _strings.Get().ScheduleNoTitleLabel;

        // The title, the times, the date where the times have none, the category, and whether it repeats (design §13.1, "予定表", "キーと a11y").
        private string NameOf(Appointment<TKey> appointment)
        {
            PrimitiveStrings strings = _strings.Get();
            string name = strings.CalendarDayLabel(TitleOf(appointment), TimesOf(appointment));
            if (!appointment.AllDay && appointment.Start.Date == appointment.End.Date)
            {
                name = strings.CalendarDayLabel(name, _dateFormat.Get().Of(DateOnly.FromDateTime(appointment.Start)).ToString());
            }

            if (appointment.Category is { } category)
            {
                name = strings.CalendarDayLabel(name, category.Name);
            }

            return appointment.Repeats ? strings.CalendarDayLabel(name, strings.ScheduleRepeatsLabel) : name;
        }

        private string TimesOf(Appointment<TKey> appointment) => TimesOf(appointment.Start, appointment.End, appointment.AllDay);

        private string TimesOf(DateTime start, DateTime end, bool allDay)
        {
            if (allDay)
            {
                var first = DateOnly.FromDateTime(start);
                var last = DateOnly.FromDateTime(end);
                last = last > first ? last.AddDays(-1) : last;
                DateFormatter format = _dayFormat.Get();
                return _strings
                    .Get()
                    .CalendarDayLabel(
                        _strings.Get().ScheduleAllDayLabel,
                        first == last ? format.Of(first).ToString() : format.OfRange(first, last).ToString()
                    );
            }

            if (start.Date == end.Date)
            {
                return _timeFormat.Get().OfRange(start, end).ToString();
            }

            DateFormatter both = _dayTimeFormat.Get();
            return _strings.Get().ScheduleRangeLabel(both.Format(start), both.Format(end));
        }

        // The same times into a text that changes with each slot of a drag: those of one day without a string.
        private void WriteTimes(ref NodeTextWriter text, DateTime start, DateTime end, bool allDay)
        {
            if (!allDay && start.Date == end.Date)
            {
                text.Write($"{_timeFormat.Get().OfRange(start, end)}");
            }
            else
            {
                text.Write(TimesOf(start, end, allDay));
            }
        }

        // Fills the parent, whatever else is in it.
        private void Fill(NodeHandle node) => SetPlace(node, 0, 0, 1, 1);

        // Puts a node at fractions of its parent.
        private void SetPlace(NodeHandle node, float left, float top, float width, float height) =>
            SetPlace(
                node,
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Percent(left),
                    LengthPercentageAuto.Percent(top),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                Length.Percent(width),
                Length.Percent(height)
            );

        // Puts a node at fractions of its parent's width, a number of pixels under its top.
        private void SetLine(NodeHandle node, float left, float width, float top, float height) =>
            SetPlace(
                node,
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Percent(left),
                    LengthPercentageAuto.Px(top),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                Length.Percent(width),
                Length.Px(height)
            );

        private void SetPlace(NodeHandle node, EdgeInsets<LengthPercentageAuto> inset, Length width, Length height)
        {
            LayoutStyle style = _tree.WrittenStyleOf(node);
            _tree.SetStyle(node, style with { Position = Position.Absolute, Inset = inset, Width = width, Height = height });
        }

        // The schedule is a grid named by the days shown. It is no live region: Narrator reads every node under a live one, here all
        // the appointments, as its name changes (Issue #1933). A text that shows the days reads them, as the theme's bar does.
        private void DescribeRoot()
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            string name = ScheduleTitle(_view.Get(), _date.Get(), dates, _locale.Get(), "yMMMMEEEEd");
            _tree.SetPartAccessibility(_root, new AccessibilityInfo { Role = SemanticsRole.Grid, Name = name });
        }

        // The index of the slot's day: its own, else today, else the first day.
        private int SlotDay(IReadOnlyList<DateOnly> dates)
        {
            int day = IndexOf(dates, _slotDate.Get());
            day = day >= 0 ? day : IndexOf(dates, _today.Get());
            return Math.Max(day, 0);
        }

        // Puts the slot at its time and names it. The slot stands for another time each time it moves, so its node of the
        // accessibility tree is a new one, as a calendar's cell that shows another day.
        private void ShowSlot()
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            int day = SlotDay(dates);
            int minutes = _slotIndex.Get() * _options.SlotMinutes;
            float width = 1f / dates.Count;
            SetPlace(_slot, day * width, (float)minutes / DayMinutes, width, (float)_options.SlotMinutes / DayMinutes);
            string time = _timeFormat.Get().Of(new TimeOnly(minutes / 60, minutes % 60)).ToString();
            ScheduleRange? stretched = _stretched.Get();
            _tree.RenewAccessibility(_slot);
            _tree.SetPartAccessibility(
                _slot,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.GridCell,
                    Name = stretched is { } range ? NameOf(range) : _strings.Get().CalendarDayLabel(time, Format("yMMMMEEEEd", dates[day])),
                }
            );
        }

        // The times stretched from the slot, with the day when they are of one: the text of several has the days.
        private string NameOf(in ScheduleRange range)
        {
            string times = TimesOf(range);
            return range.Start.Date == range.End.Date
                ? _strings.Get().CalendarDayLabel(times, Format("yMMMMEEEEd", DateOnly.FromDateTime(range.Start)))
                : times;
        }

        // A press on a free time moves the slot there and leaves no appointment selected.
        private void PressTime(in PointerEvent e)
        {
            if (_wasTraced)
            {
                return;
            }

            Rect rect = _tree.GetRect(_days);
            IReadOnlyList<DateOnly> dates = _dates.Get();
            int day = Math.Clamp((int)(e.LocalPosition.X / rect.Width * dates.Count), 0, dates.Count - 1);
            int slots = DayMinutes / _options.SlotMinutes;
            int slot = Math.Clamp((int)(e.LocalPosition.Y / rect.Height * slots), 0, slots - 1);
            _selected.Set(null);
            FocusSlot(dates[day], slot);
            if (e.ClickCount == 2)
            {
                var cell = new ScheduleCell(dates[day], slot * _options.SlotMinutes);
                Request(ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes));
            }
        }

        private void FocusSlot(DateOnly date, int slot)
        {
            _ = ClearStretch();
            PutSlot(date, slot);
        }

        private void PutSlot(DateOnly date, int slot)
        {
            _slotDate.Set(date);
            _slotIndex.Set(slot);
            Choose(date);
            _ = _tree.WindowOfPart(_root).Focus.Focus(_slot);
            if (_rows is { } rows)
            {
                rows.RevealSlot();
            }
            else
            {
                _tree.WindowOfPart(_root).Focus.BringIntoView(_slot);
            }
        }

        private void FocusIn(in FocusEvent e)
        {
            if (_boxes.TryGetValue(e.TargetNode, out ScheduleSegment<TKey> at))
            {
                _ = ClearStretch();
                int day = IndexOf(_dates.Get(), _activeDate);
                _activeDate = ShowsOn(at, day) ? _activeDate : _dates.Get()[at.Day];
                Choose(_activeDate);
                _selected.Set(at.Appointment);
                SetStop(e.TargetNode);
            }
            else if (_rows?.AppointmentAt(e.TargetNode) is not null)
            {
                _ = ClearStretch();
            }

            _rows?.FocusIn(e.TargetNode);
        }

        // The one appointment that Tab stops at: the one that has the focus, else the selected one, else the first.
        private void SyncStop()
        {
            _ = _taken.Get();
            ScheduleLayout<TKey> layout = _layout.Get();
            Appointment<TKey>? selected = _selected.Get();
            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (_boxes.ContainsKey(focused))
            {
                SetStop(focused);
                return;
            }

            NodeHandle first = default;
            (bool Timed, int Day, int Order) firstAt = default;
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (selected is not null && Keys.Equals(at.Appointment.Key, selected.Key))
                {
                    SetStop(node);
                    return;
                }

                bool timed = Array.IndexOf(layout.AllDay, at) < 0;
                (bool, int, int) place = (timed, at.Day, (int)at.Start);
                if (first.IsNone || place.CompareTo(firstAt) < 0)
                {
                    (first, firstAt) = (node, place);
                }
            }

            SetStop(first);
        }

        private void SetStop(NodeHandle node)
        {
            if (_stop != node && _tree.Nodes.IsAlive(_stop))
            {
                _tree.SetTabStop(_stop, false);
            }

            _stop = node;
            if (!node.IsNone)
            {
                _tree.SetTabStop(node, true);
            }
        }

        private void Act(in ActionEvent<ScheduleAction> e)
        {
            bool inRows = _rows is not null;
            ScheduleStep step = e.Action.Step switch
            {
                ScheduleStep.PageUp when !inRows => ScheduleStep.PreviousPage,
                ScheduleStep.PageDown when !inRows => ScheduleStep.NextPage,
                ScheduleStep same => same,
            };
            if (step == ScheduleStep.CancelDrag)
            {
                if (!CancelDrag() && !ClearStretch())
                {
                    e.Propagate();
                }
            }
            else if (step is ScheduleStep.Open or ScheduleStep.Delete)
            {
                if (!(step == ScheduleStep.Open ? Open(e.TargetNode) : Delete(e.TargetNode)))
                {
                    e.Propagate();
                }
            }
            else if (step is ScheduleStep.StretchUp or ScheduleStep.StretchDown or ScheduleStep.StretchPrevious or ScheduleStep.StretchNext)
            {
                if (
                    OpensNew
                    && e.TargetNode == _slot
                    && TakesDrags
                    && (_rows is null || step is ScheduleStep.StretchPrevious or ScheduleStep.StretchNext)
                )
                {
                    if (Timeline is { } rows)
                    {
                        rows.Stretch(step == ScheduleStep.StretchNext ? 1 : -1);
                    }
                    else
                    {
                        Stretch(step);
                    }
                }
                else
                {
                    e.Propagate();
                }
            }
            else if (_view.Peek().IsMonth)
            {
                ActInMonth(e, step);
            }
            else if (inRows)
            {
                if (_rows?.Act(e.TargetNode, step) != true)
                {
                    e.Propagate();
                }
            }
            else if (e.TargetNode == _slot)
            {
                MoveSlot(step);
            }
            else if (_boxes.TryGetValue(e.TargetNode, out ScheduleSegment<TKey> at))
            {
                if (step is ScheduleStep.PreviousPage or ScheduleStep.NextPage)
                {
                    // The appointment's box goes with its days: the focus goes to its start.
                    FocusSlot(_activeDate, at.End > 0 ? (int)at.Start / _options.SlotMinutes : _slotIndex.Peek());
                    MoveSlot(step);
                }
                else
                {
                    MoveAppointment(at, step);
                }
            }
            else
            {
                e.Propagate();
            }
        }

        // Moves the slot; past the days shown, the schedule shows the days of the day it reaches.
        private void MoveSlot(ScheduleStep step)
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            DateOnly from = dates[SlotDay(dates)];
            int slot = _slotIndex.Peek();
            ScheduleView view = _view.Peek();
            int sign = step is ScheduleStep.Previous or ScheduleStep.PreviousPage ? -1 : 1;
            switch (step)
            {
                case ScheduleStep.Up:
                case ScheduleStep.Down:
                    int last = (DayMinutes / _options.SlotMinutes) - 1;
                    FocusSlot(from, Math.Clamp(step == ScheduleStep.Up ? slot - 1 : slot + 1, 0, last));
                    return;
                case ScheduleStep.PreviousPage:
                case ScheduleStep.NextPage:
                    _date.Set(ScheduleDate(_date.Peek(), sign * view.Step));
                    FocusSlot(ScheduleDate(from, sign * view.Step), slot);
                    return;
                default:
                    DateOnly to = ScheduleDate(from, sign);
                    while (view.SkipsWeekend && IsWeekend(to.DayOfWeek, _locale.Get()) && to != ScheduleDate(to, sign))
                    {
                        to = ScheduleDate(to, sign);
                    }

                    if (IndexOf(dates, to) < 0)
                    {
                        _date.Set(view.IsWeek ? to : ScheduleDate(_date.Peek(), sign * view.Step));
                    }

                    FocusSlot(to, slot);
                    return;
            }
        }

        // The boxes of a day in the order the keys go through them: the all-day row, then by their start.
        private static List<ScheduleSegment<TKey>> OrderOf(ScheduleLayout<TKey> layout, int day)
        {
            var order = new List<ScheduleSegment<TKey>>();
            foreach (ScheduleSegment<TKey> segment in layout.AllDay)
            {
                if (segment.Lane < AllDayLines && Covers(segment, day))
                {
                    order.Add(segment);
                }
            }

            order.Sort(static (a, b) => a.Lane.CompareTo(b.Lane));
            order.AddRange(layout.Timed[day]);
            return order;
        }

        private void MoveAppointment(ScheduleSegment<TKey> from, ScheduleStep step)
        {
            ScheduleLayout<TKey> layout = _layout.Get();
            int day = Math.Max(IndexOf(layout.Dates, _activeDate), 0);
            if (step is ScheduleStep.Up or ScheduleStep.Down)
            {
                List<ScheduleSegment<TKey>> order = OrderOf(layout, day);
                int at = order.IndexOf(from) + (step == ScheduleStep.Down ? 1 : -1);
                if (at >= 0 && at < order.Count)
                {
                    FocusBox(order[at], layout.Dates[day]);
                }

                return;
            }

            int sign = step == ScheduleStep.Next ? 1 : -1;
            for (int next = day + sign; next >= 0 && next < layout.Dates.Count; next += sign)
            {
                if (Nearest(OrderOf(layout, next), from) is { } to)
                {
                    FocusBox(to, layout.Dates[next]);
                    return;
                }
            }
        }

        // The box of a day nearest to another: of the all-day row for one of that row, else by the start.
        private static ScheduleSegment<TKey>? Nearest(List<ScheduleSegment<TKey>> order, ScheduleSegment<TKey> from)
        {
            ScheduleSegment<TKey>? nearest = null;
            float least = float.MaxValue;
            foreach (ScheduleSegment<TKey> segment in order)
            {
                bool sameRow = segment.End > 0 == from.End > 0;
                float distance = sameRow ? Math.Abs(segment.Start - from.Start) : DayMinutes + segment.Start;
                if (segment != from && distance < least)
                {
                    (nearest, least) = (segment, distance);
                }
            }

            return nearest;
        }

        private void FocusBox(ScheduleSegment<TKey> segment, DateOnly date)
        {
            _activeDate = date;
            if (BoxOf(segment) is { IsNone: false } box)
            {
                _ = _tree.WindowOfPart(_root).Focus.Focus(box);
            }
            else
            {
                FocusOnceMade(segment);
            }
        }

        // The clock wakes at the next minute while the line of now is shown, else at the next midnight; between, it runs no frame.
        private void StartClock()
        {
            Scope.OnCleanup(() =>
            {
                _disposed = true;
                _clock?.Dispose();
            });

            // Without a SynchronizationContext the timer's thread would write the signals (as the calendar's).
            if (_tree.WatchesMidnight && _ui is not null)
            {
                _clock = _tree
                    .WindowOfPart(_root)
                    .Time.CreateTimer(static state => ((ScheduleState<TKey>)state!).Tick(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _ = Effect.Create(() =>
                {
                    _ = _dates.Get();
                    ReadClock();
                });
            }

            if (WindowControls.Current.TryUse(out WindowControls? controls))
            {
                // A window that becomes active reads the time again: the clock or the time zone may have moved meanwhile.
                IReadOnlySignal<bool> active = controls.IsActive;
                _ = Effect.Create(() =>
                {
                    if (active.Get())
                    {
                        ReadClock();
                    }
                });
            }
        }

        // The timer may fire on another thread: its work runs on the UI thread.
        private void Tick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(static state => ((ScheduleState<TKey>)state!).ReadClock(), this);
                return;
            }

            ReadClock();
        }

        private void ReadClock()
        {
            // A tick posted before the scope ended runs after it.
            if (_disposed)
            {
                return;
            }

            TimeProvider time = _tree.WindowOfPart(_root).Time;
            DateTime now = time.GetLocalNow().DateTime;
            var today = DateOnly.FromDateTime(now);
            _today.Set(today);
            _minute.Set(MinuteOf(now));
            bool shown = _options.ShowNow && !_view.Peek().StepsByMonth && IndexOf(_dates.Get(), today) >= 0;
            TimeSpan wait = shown ? TimeSpan.FromTicks(TimeSpan.TicksPerMinute - (now.Ticks % TimeSpan.TicksPerMinute)) : UntilMidnight(time);
            _ = _clock?.Change(wait, Timeout.InfiniteTimeSpan);
        }
    }
}
