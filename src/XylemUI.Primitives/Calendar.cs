using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The calendar (design §13.1, "The date and time group", "Calendar").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a calendar that chooses one day (design §13.1, "The date and time group", "Calendar"): a head of the title button, which
    /// goes up to the year and the decade view, then the buttons that show the period before and after, over a grid of six weeks of
    /// the month. A press, Enter, and Space choose a day; the arrows, Home, End, Page Up, and Page Down move
    /// the focus over the days and the months and choose nothing. Tab stops once in the grid. To assistive technology the grid is a
    /// grid whose cells stand right under it, with no node for a row, the day chosen selected.
    /// </summary>
    /// <param name="selected">The day chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates that can be chosen, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    public static Element Calendar(Signal<DateOnly?> selected, CalendarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new CalendarState(CalendarMode.Single, options).Build(single: selected);
    }

    /// <summary>
    /// Makes a calendar that chooses a range of days (design §13.1, "The date and time group", "Calendar"): the first press writes
    /// the range of the day pressed alone and the next one ends it, the two ends in their order; Shift with a press, an arrow, Home,
    /// End, Enter, or Space makes the range from its first day to the day reached. A range over a disabled day is refused, and the
    /// day pressed starts a new one. Otherwise as <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?)"/>, with a grid that
    /// holds many cells selected.
    /// </summary>
    /// <param name="selected">The range chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates that can be chosen, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    public static Element Calendar(Signal<DateRange?> selected, CalendarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new CalendarState(CalendarMode.Range, options).Build(range: selected);
    }

    /// <summary>
    /// Makes a calendar that chooses days apart (design §13.1, "The date and time group", "Calendar"): a press, Enter, and Space add
    /// the day to the days chosen, or take it away, and write a new set. Otherwise as
    /// <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?)"/>, with a grid that holds many cells selected.
    /// </summary>
    /// <param name="selected">The days chosen, written both ways.</param>
    /// <param name="options">The dates that can be chosen, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    public static Element Calendar(Signal<IReadOnlySet<DateOnly>> selected, CalendarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new CalendarState(CalendarMode.Multiple, options).Build(multiple: selected);
    }

    /// <summary>
    /// Makes a calendar that chooses nothing (design §13.1, "The date and time group", "Calendar"): it shows the months and moves
    /// the focus as <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?)"/> does, and leaves Enter and Space to its ancestors.
    /// </summary>
    /// <param name="options">The dates shown as disabled, the month shown, the weeks, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The calendar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="CalendarOptions.Min"/> is after their
    /// <see cref="CalendarOptions.Max"/>.</exception>
    public static Element Calendar(CalendarOptions? options = null) => new CalendarState(CalendarMode.None, options).Build();

    /// <summary>
    /// Makes a calendar of one day, as <see cref="Calendar(Signal{DateOnly?}, CalendarOptions?)"/>, and gives each cell's node to
    /// <paramref name="part"/> once it is made: the theme lays its look on the nodes that take the focus, the hover, and the press
    /// (as <see cref="SegmentedButton{T}(Signal{IReadOnlySet{T}}, IReadOnlyList{T}, Func{T, Element}, SegmentedButtonOptions{T}?, Action{Element, int}?)"/>
    /// does).
    /// </summary>
    /// <param name="selected">The day chosen.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each cell's node and its kind.</param>
    /// <returns>The calendar.</returns>
    internal static Element Calendar(Signal<DateOnly?> selected, CalendarOptions? options, Action<Element, CalendarPart> part)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new CalendarState(CalendarMode.Single, options, part).Build(single: selected);
    }

    /// <summary>
    /// Makes a calendar of a range, and gives each cell's node to <paramref name="part"/> once it is made.
    /// </summary>
    /// <param name="selected">The range chosen.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each cell's node and its kind.</param>
    /// <returns>The calendar.</returns>
    internal static Element Calendar(Signal<DateRange?> selected, CalendarOptions? options, Action<Element, CalendarPart> part)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new CalendarState(CalendarMode.Range, options, part).Build(range: selected);
    }

    /// <summary>
    /// Makes a calendar of days apart, and gives each cell's node to <paramref name="part"/> once it is made.
    /// </summary>
    /// <param name="selected">The days chosen.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each cell's node and its kind.</param>
    /// <returns>The calendar.</returns>
    internal static Element Calendar(Signal<IReadOnlySet<DateOnly>> selected, CalendarOptions? options, Action<Element, CalendarPart> part)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new CalendarState(CalendarMode.Multiple, options, part).Build(multiple: selected);
    }

    /// <summary>
    /// Makes a calendar that chooses nothing, and gives each cell's node to <paramref name="part"/> once it is made.
    /// </summary>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each cell's node and its kind.</param>
    /// <returns>The calendar.</returns>
    internal static Element Calendar(CalendarOptions? options, Action<Element, CalendarPart> part) =>
        new CalendarState(CalendarMode.None, options, part).Build();

    // The same day a count of years away, kept in the month and within DateOnly: a calendar's least and greatest dates are today's
    // a hundred years before and after when its options give none (design §13.1, PR #1003's question 2).
    private static DateOnly YearsAway(DateOnly date, int years)
    {
        int year = Math.Clamp(date.Year + years, 1, 9999);
        return new DateOnly(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)));
    }

    // How a calendar chooses: the four forms of Calendar.
    private enum CalendarMode : byte
    {
        None,
        Single,
        Range,
        Multiple,
    }

    // One cell of a calendar's grid, or a head of a column or a row: its node, the content made for it and the scope that owns the
    // content, and what the content was made from, so that a pass makes it again only when that changed.
    private sealed class CalendarCell(NodeHandle node)
    {
        public NodeHandle Node { get; } = node;

        public NodeHandle Content { get; set; }

        public ScopeHandle Part { get; set; }

        public DateOnly Date { get; set; }

        public CalendarDayState.Flags Bits { get; set; }

        // What else the content and the name were made from: the view of a period's cell, the weekday or the week's number of a head.
        public int Key { get; set; } = -1;

        public LocaleData? Locale { get; set; }

        public PrimitiveStrings? Strings { get; set; }
    }

    // One calendar: its mode and signal, the cells of its views, the period shown, the day the focus is on, and the range being made.
    private sealed class CalendarState
    {
        // Six weeks of seven days in a month's grid; four columns of three rows in the year and the decade view.
        private const int Days = 42;
        private const int Periods = 12;
        private const int PeriodColumns = 4;

        private readonly CalendarMode _mode;
        private readonly CalendarOptions _options;
        private readonly Action<Element, CalendarPart>? _part;
        private readonly int _months;
        private readonly CalendarCell[] _days;
        private readonly CalendarCell[] _periods = new CalendarCell[Periods];
        private readonly CalendarCell[] _weekdays;
        private readonly CalendarCell[] _weekNumbers;
        private readonly CalendarCell[] _weekHeads;
        private readonly NodeHandle[] _grids;
        private readonly NodeHandle[] _headings;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private UiTree _tree = null!;
        private ScopeHandle _owner;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private Signal<DateOnly?>? _single;
        private Signal<DateRange?>? _range;
        private Signal<IReadOnlySet<DateOnly>>? _multiple;
        private Signal<DateOnly> _display = null!;
        private Signal<DateOnly> _today = null!;
        private ITimer? _midnight;
        private bool _disposed;
        private NodeHandle _root;
        private NodeHandle _headRow;
        private NodeHandle _monthView;
        private NodeHandle _periodGrid;
        private NodeHandle _previous;
        private NodeHandle _next;
        private NodeHandle _title;
        private NodeHandle _titleText;
        private CalendarView _view;
        private DayOfWeek _firstDay;

        // The day the focus is on, or goes to when the grid takes it: a day of the month view, the month of the year view, the
        // year of the decade view.
        private DateOnly _active;

        // The first day of the range being made, while the calendar waits for the press that ends it; with Shift, the day the
        // range reaches from.
        private DateOnly? _anchor;
        private bool _awaitingEnd;

        // The range the calendar wrote last: a range the app wrote since (null too) leaves the anchor behind.
        private DateRange? _written;

        // What the head and the grids' names were made from, so that a pass writes them again only when that changed.
        private (CalendarView View, DateOnly Display, LocaleData? Locale, PrimitiveStrings? Strings, bool PreviousOff, bool NextOff) _head;

        public CalendarState(CalendarMode mode, CalendarOptions? options, Action<Element, CalendarPart>? part = null)
        {
            _mode = mode;
            _part = part;
            _options = options ?? new CalendarOptions();
            if (_options is { Min: { } min, Max: { } max } && min > max)
            {
                throw new ArgumentException("The Min of a calendar is not after its Max.", nameof(options));
            }

            _months = _options.MonthCount;
            _days = new CalendarCell[Days * _months];
            _weekdays = new CalendarCell[7 * _months];
            _weekNumbers = new CalendarCell[(_options.ShowWeekNumbers ? 6 : 0) * _months];
            _weekHeads = new CalendarCell[_options.ShowWeekNumbers ? _months : 0];
            _grids = new NodeHandle[_months];
            _headings = new NodeHandle[_months];
        }

        // What runs when a press, Enter, or Space has chosen a day of one day's mode or the end of a range: a date picker closes its
        // popup then (design §13.1, "CalendarDatePicker", "開閉"). The arrows with Shift, which reach a range, do not run it.
        public Action? OnChosen { get; init; }

        // The start a date picker read alone from its field before it opened (design §13.1, "欄"): while the range is that day
        // alone, the calendar waits for the press that ends it, as after a press on the start (PR #1003's question 6).
        public DateOnly? AwaitingEndFrom { get; init; }

        // What runs before the calendar writes a range: the first day of the range while it waits for the press that ends it, or
        // null. A date picker leaves its end field empty while the calendar waits (design §13.1, "欄").
        public Action<DateOnly?>? OnAwaitingEnd { get; init; }

        public Element Build(Signal<DateOnly?>? single = null, Signal<DateRange?>? range = null, Signal<IReadOnlySet<DateOnly>>? multiple = null)
        {
            RequireScope(nameof(Calendar));
            (_single, _range, _multiple) = (single, range, multiple);
            if (AwaitingEndFrom is { } from && range?.Peek() == new DateRange(from, from))
            {
                (_anchor, _awaitingEnd, _written) = (from, true, range.Peek());
            }

            _owner = Scope.Current;
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            Element title = Elements.Text(string.Empty);
            _tree = title.Tree!;
            _titleText = title.Node;
            _today = Signal.Create(Today());
            DateOnly? first = FirstChosen();
            _display = _options.DisplayMonth ?? Signal.Create(MonthOf(first ?? _today.Peek()));
            _active = first ?? _today.Peek();

            // The title first, then the buttons of the period before and after, as WinUI's, Fluent v9's, and Avalonia's Fluent
            // calendars place them (PR #1150's question 2): the order of Tab and of the accessibility tree.
            Element head = Row(
                HeadButton(CalendarButton.Title, title, out _title),
                HeadButton(CalendarButton.Previous, Elements.Text("<"), out _previous),
                HeadButton(CalendarButton.Next, Elements.Text(">"), out _next)
            );
            _headRow = head.Node;
            var months = new Element[_months];
            for (int month = 0; month < _months; month++)
            {
                months[month] = MonthGrid(month);
            }

            Element monthView = Row(months);
            _monthView = monthView.Node;
            Element periods = PeriodGrid();
            _periodGrid = periods.Node;
            _part?.Invoke(periods, CalendarPart.PeriodGrid);
            _tree.SetVisibility(_periodGrid, Visibility.Hidden);
            Element root = Column(head, monthView, periods);
            _root = root.Node;
            StartTimer();
            _ = Effect.Create(Render);
            if (WindowControls.Current.TryUse(out WindowControls? controls))
            {
                // A window that becomes active reads today again: the clock or the time zone may have moved meanwhile (design §13.1,
                // PR #1003's question 29).
                IReadOnlySignal<bool> active = controls.IsActive;
                _ = Effect.Create(() =>
                {
                    if (active.Get())
                    {
                        ReadToday();
                    }
                });
            }

            return root.PartKeyContext(PrimitiveKeyBindings.CalendarContext)
                .OnActionsOf<CalendarAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }

        // Focuses the cell the grid is entered at: the chosen date's, today's, or the first of the period (the table of the grid's
        // keys, Tab). A date picker's popup focuses it when it opens (design §13.1, "開いた時のフォーカス").
        public void FocusEntry()
        {
            int at = EntryCell();
            if (at >= 0)
            {
                _ = _tree.Focus.Focus(Cells[at].Node);
                SyncTabStop();
            }
        }

        // Whether a node is a cell of the grid shown, the last stop of Tab in the calendar.
        public bool InGrid(NodeHandle node) => IndexOf(node) >= 0;

        // Whether a node is the first stop of Tab in the calendar: the first button of the head that takes the focus.
        public bool IsFirstStop(NodeHandle node)
        {
            for (NodeHandle child = _tree.Nodes.GetRef(_headRow).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (_tree.Focus.CanFocus(child))
                {
                    return child == node;
                }
            }

            return false;
        }

        // A button of the head: the app's look around the content, which takes the focus and the press.
        private Element HeadButton(CalendarButton kind, Element content, out NodeHandle node)
        {
            Element button = (_options.Button?.Invoke(kind, content) ?? Box(content)).Focusable().OnClick(() => Press(kind));
            node = button.Node;
            _tree.SetPartAccessibility(node, Roles.Button);
            return WithButtonKeys(button, acceptsEnter: true);
        }

        // A month's grid: the heads of the weekdays, then six weeks, each a row; the heads of the weeks' numbers stand first. With
        // more than one month, the month's name stands above its grid.
        private Element MonthGrid(int month)
        {
            int columns = _options.ShowWeekNumbers ? 8 : 7;
            var rows = new Element[7];
            var heads = new Element[columns];
            if (_options.ShowWeekNumbers)
            {
                heads[0] = Box();
                _weekHeads[month] = new CalendarCell(heads[0].Node);
                _part?.Invoke(heads[0], CalendarPart.WeekNumber);
            }

            for (int day = 0; day < 7; day++)
            {
                Element head = Box();
                _weekdays[(month * 7) + day] = new CalendarCell(head.Node);
                _part?.Invoke(head, CalendarPart.Weekday);
                heads[columns - 7 + day] = head;
            }

            rows[0] = CalendarRow(heads);
            for (int week = 0; week < 6; week++)
            {
                var cells = new Element[columns];
                if (_options.ShowWeekNumbers)
                {
                    Element number = Box();
                    _weekNumbers[(month * 6) + week] = new CalendarCell(number.Node);
                    _part?.Invoke(number, CalendarPart.WeekNumber);
                    cells[0] = number;
                }

                for (int day = 0; day < 7; day++)
                {
                    int index = (month * Days) + (week * 7) + day;
                    Element cell = DayCell(index);
                    cells[columns - 7 + day] = cell;
                }

                rows[week + 1] = CalendarRow(cells);
            }

            Element grid = Column(rows);
            _grids[month] = grid.Node;
            if (_months == 1)
            {
                return grid;
            }

            Element heading = Elements.Text(string.Empty);
            _headings[month] = heading.Node;
            _tree.SetPartAccessibility(_headings[month], new AccessibilityInfo { Live = SemanticsLive.Polite });
            _part?.Invoke(heading, CalendarPart.MonthHeading);
            return Column(heading, grid);
        }

        // A row of a grid: its cells in columns of one width, so that the columns of the rows line up. The row has no role, so its
        // cells stand right under the grid in the accessibility tree: a row of the role Row with no name was read as an empty data
        // item each time the focus moved into a week, and WinUI's, Flutter's, and Avalonia's calendars have no node for a row
        // (design §13.1, "Calendar", a11y; Issue #1459).
        private static Element CalendarRow(Element[] cells) => Grid([Track.Repeat(cells.Length, Track.Fr(1))], [], cells);

        // A day's cell: it takes the focus while it is a day of the month shown, keeps it while disabled, and chooses its day.
        private Element DayCell(int index)
        {
            Element cell = Box().Focusable().FocusableWhenDisabled().TabStop(false);
            _days[index] = new CalendarCell(cell.Node);
            _part?.Invoke(cell, CalendarPart.Day);
            return cell.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => PressDay(index, e.Modifiers));
        }

        // The year and the decade view's grid: three rows of four cells.
        private Element PeriodGrid()
        {
            var rows = new Element[Periods / PeriodColumns];
            for (int row = 0; row < rows.Length; row++)
            {
                var cells = new Element[PeriodColumns];
                for (int column = 0; column < PeriodColumns; column++)
                {
                    int index = (row * PeriodColumns) + column;
                    Element cell = Box().Focusable().FocusableWhenDisabled().TabStop(false);
                    _periods[index] = new CalendarCell(cell.Node);
                    _part?.Invoke(cell, CalendarPart.Period);
                    cells[column] = cell.OnClick(() => PressPeriod(index));
                }

                rows[row] = CalendarRow(cells);
            }

            return Column(rows);
        }

        // The least and the greatest date that can be chosen, the defaults 100 years around today (PR #1003's question 2).
        private DateOnly Min(DateOnly today) => _options.Min ?? YearsAway(today, -100);

        private DateOnly Max(DateOnly today) => _options.Max ?? YearsAway(today, 100);

        private static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

        // Today on the window's clock (PR #1003's question 29).
        private DateOnly Today() => DateOnly.FromDateTime(_tree.Time.GetLocalNow().DateTime);

        // The first date chosen: the day, the start of the range, or the earliest of the days.
        private DateOnly? FirstChosen()
        {
            switch (_mode)
            {
                case CalendarMode.Single:
                    return _single!.Peek();
                case CalendarMode.Range:
                    return _range!.Peek()?.Start;
                case CalendarMode.Multiple:
                    DateOnly? first = null;
                    foreach (DateOnly day in _multiple!.Peek())
                    {
                        if (first is not { } earliest || day < earliest)
                        {
                            first = day;
                        }
                    }

                    return first;
                default:
                    return null;
            }
        }

        // The first month shown, from the app's signal or the calendar's, kept between the months of the least and the greatest date.
        private DateOnly Shown(DateOnly min, DateOnly max)
        {
            DateOnly month = MonthOf(_display.Get());
            DateOnly last = AddMonths(MonthOf(max), 1 - _months);
            if (month > last)
            {
                month = last;
            }

            DateOnly first = MonthOf(min);
            return month < first ? first : month;
        }

        // Writes the cells, the head, and the grids' names from the signals; it runs again when one of them changes, and writes only
        // what changed, so that a pass with nothing new allocates nothing.
        private void Render()
        {
            LocaleData locale = _locale.Get();
            PrimitiveStrings strings = _strings.Get();
            DateOnly today = _today.Get();
            DateOnly min = Min(today);
            DateOnly max = Max(today);
            DateOnly display = Shown(min, max);
            DayOfWeek firstDay = _options.FirstDayOfWeek ?? locale.FirstDayOfWeek;
            _firstDay = firstDay;
            if (_view == CalendarView.Month)
            {
                for (int month = 0; month < _months; month++)
                {
                    ShowMonth(month, display.AddMonths(month), locale, strings, today, min, max, firstDay);
                }
            }
            else
            {
                ShowPeriods(display, locale, today, min, max);
            }

            ShowHead(display, locale, strings, min, max);
            SyncTabStop();
        }

        private void ShowMonth(
            int month,
            DateOnly shown,
            LocaleData locale,
            PrimitiveStrings strings,
            DateOnly today,
            DateOnly min,
            DateOnly max,
            DayOfWeek firstDay
        )
        {
            // The grid is counted in day numbers: its first row starts before 0001-01-01 and its last row ends after 9999-12-31 at the
            // ends of DateOnly, and a day without a date shows nothing.
            int start = shown.DayNumber - (((int)shown.DayOfWeek - (int)firstDay + 7) % 7);
            for (int day = 0; day < 7; day++)
            {
                var weekday = (DayOfWeek)(((int)firstDay + day) % 7);
                ShowWeekday(_weekdays[(month * 7) + day], weekday, locale);
            }

            for (int i = 0; i < Days; i++)
            {
                CalendarCell cell = _days[(month * Days) + i];
                if (!IsDate(start + i))
                {
                    HideDay(cell);
                    continue;
                }

                var date = DateOnly.FromDayNumber(start + i);
                CalendarDayState.Flags bits = DayBits(date, shown, locale, today, min, max);
                if (cell.Date != date || cell.Bits != bits || cell.Locale != locale || cell.Strings != strings || cell.Key != 0)
                {
                    ShowDay(cell, date, bits, locale, strings);
                }
            }

            if (_options.ShowWeekNumbers)
            {
                ShowWeekHead(_weekHeads[month], strings);

                // The locale counts weeks from its own first day: the row's day of that weekday names the row, whatever day the row
                // starts at.
                int into = ((int)locale.FirstDayOfWeek - (int)firstDay + 7) % 7;
                for (int week = 0; week < 6; week++)
                {
                    CalendarCell cell = _weekNumbers[(month * 6) + week];
                    int first = start + (week * 7);
                    if (!IsDate(first) && !IsDate(first + 6))
                    {
                        HideDay(cell);
                        continue;
                    }

                    int counted = Math.Clamp(first + into, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber);
                    ShowWeekNumber(cell, locale.WeekOfYear(DateOnly.FromDayNumber(counted), out _), locale);
                }
            }
        }

        private static bool IsDate(int dayNumber) => dayNumber >= DateOnly.MinValue.DayNumber && dayNumber <= DateOnly.MaxValue.DayNumber;

        // A cell of a day before 0001-01-01 or after 9999-12-31, or the week's number of a row of such days: it shows nothing and
        // takes no focus.
        private void HideDay(CalendarCell cell)
        {
            if (cell.Key == -1 && cell.Bits == CalendarDayState.Flags.OutsideMonth)
            {
                return;
            }

            (cell.Key, cell.Bits, cell.Date) = (-1, CalendarDayState.Flags.OutsideMonth, default);
            _tree.SetVisibility(cell.Node, Visibility.Hidden);
            _tree.SetFocusable(cell.Node, false);
        }

        // A day's state: today, the weekend, outside the month, disabled, and chosen.
        private CalendarDayState.Flags DayBits(DateOnly date, DateOnly shown, LocaleData locale, DateOnly today, DateOnly min, DateOnly max)
        {
            CalendarDayState.Flags bits = Chosen(date);
            if (date == today)
            {
                bits |= CalendarDayState.Flags.Today;
            }

            if (IsWeekend(date.DayOfWeek, locale))
            {
                bits |= CalendarDayState.Flags.Weekend;
            }

            if (date.Month != shown.Month || date.Year != shown.Year)
            {
                bits |= CalendarDayState.Flags.OutsideMonth;
            }

            if (date < min || date > max || _options.DayDisabled?.Invoke(date) == true)
            {
                bits |= CalendarDayState.Flags.Disabled;
            }

            return bits;
        }

        private static bool IsWeekend(DayOfWeek day, LocaleData locale)
        {
            int from = (int)locale.WeekendStart;
            int length = (((int)locale.WeekendEnd - from + 7) % 7) + 1;
            return (((int)day - from + 7) % 7) < length;
        }

        // Whether a day is chosen, and where it stands in the range chosen. It reads the signal, so that the pass runs again when it
        // changes.
        private CalendarDayState.Flags Chosen(DateOnly date)
        {
            switch (_mode)
            {
                case CalendarMode.Single:
                    return _single!.Get() == date ? CalendarDayState.Flags.Selected : CalendarDayState.Flags.None;
                case CalendarMode.Range:
                    if (_range!.Get() is not { } range || !range.Contains(date))
                    {
                        return CalendarDayState.Flags.None;
                    }

                    CalendarDayState.Flags bits = CalendarDayState.Flags.Selected;
                    bits |= date == range.Start ? CalendarDayState.Flags.RangeStart : CalendarDayState.Flags.None;
                    bits |= date == range.End ? CalendarDayState.Flags.RangeEnd : CalendarDayState.Flags.None;
                    return date != range.Start && date != range.End ? bits | CalendarDayState.Flags.RangeMiddle : bits;
                case CalendarMode.Multiple:
                    return _multiple!.Get().Contains(date) ? CalendarDayState.Flags.Selected : CalendarDayState.Flags.None;
                default:
                    return CalendarDayState.Flags.None;
            }
        }

        // A day's cell after a change of its day or its state: its content again, its name and role, and whether it takes the focus.
        private void ShowDay(CalendarCell cell, DateOnly date, CalendarDayState.Flags bits, LocaleData locale, PrimitiveStrings strings)
        {
            Renew(cell, date);
            (cell.Date, cell.Bits, cell.Locale, cell.Strings, cell.Key) = (date, bits, locale, strings, 0);
            var state = new CalendarDayState(bits);
            Func<DateOnly, CalendarDayState, Element>? day = _options.Day;
            Fill(cell, day is null ? () => Elements.Text(Format(locale, "d", date)) : () => day(date, state));
            bool outside = state.IsOutsideMonth;

            // The number of the day first, then the whole date, as Flutter's day cell (calendar_date_picker.dart lines 1288 to 1303),
            // and today's name after it with the same join (PR #1003's questions 8 and 9).
            string name = strings.CalendarDayLabel(Format(locale, "d", date), Format(locale, "yMMMMEEEEd", date));
            if (state.IsToday)
            {
                name = strings.CalendarDayLabel(name, strings.CurrentDateLabel);
            }

            _tree.SetPartAccessibility(
                cell.Node,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.GridCell,
                    Name = name,
                    States = state.IsSelected ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                }
            );

            // A day outside the month is shown and takes no focus; a disabled day of the month keeps the focus (§13.1, "使えない日と
            // フォーカス").
            _tree.SetVisibility(cell.Node, Visibility.Visible);
            _tree.SetFocusable(cell.Node, !outside);
            _tree.SetDisabled(cell.Node, outside || state.IsDisabled);
        }

        private void ShowWeekday(CalendarCell cell, DayOfWeek weekday, LocaleData locale)
        {
            if (cell.Key == (int)weekday && cell.Locale == locale)
            {
                return;
            }

            (cell.Key, cell.Locale) = ((int)weekday, locale);
            Func<DayOfWeek, Element>? head = _options.WeekdayHeader;
            string shortName = locale.Names.Weekday(weekday, DateNameWidth.Short, standAlone: true);
            Fill(cell, head is null ? () => Elements.Text(shortName) : () => head(weekday));

            // The short name shows, and assistive technology reads the wide one (APG's abbr).
            _tree.SetPartAccessibility(
                cell.Node,
                Roles.ColumnHeader with
                {
                    Name = locale.Names.Weekday(weekday, DateNameWidth.Wide, standAlone: true),
                }
            );
        }

        // The head of the weeks' numbers: the word for a week, as it shows and as assistive technology reads it.
        private void ShowWeekHead(CalendarCell cell, PrimitiveStrings strings)
        {
            if (cell.Strings == strings)
            {
                return;
            }

            cell.Strings = strings;
            string text = strings.CalendarWeekNumberLabel;
            Fill(cell, () => Elements.Text(text));
            _tree.SetPartAccessibility(cell.Node, Roles.ColumnHeader with { Name = text });
        }

        private void ShowWeekNumber(CalendarCell cell, int week, LocaleData locale)
        {
            if (cell.Key == week && cell.Locale == locale)
            {
                return;
            }

            (cell.Key, cell.Locale) = (week, locale);
            Func<int, Element>? head = _options.WeekNumber;
            string text = locale.DecimalFormat.Format(week);
            Fill(cell, head is null ? () => Elements.Text(text) : () => head(week));
            _tree.SetPartAccessibility(cell.Node, Roles.RowHeader with { Name = text });
            _tree.SetVisibility(cell.Node, Visibility.Visible);
        }

        // The year view's months or the decade view's years, with the years on each side of the decade outside it.
        private void ShowPeriods(DateOnly display, LocaleData locale, DateOnly today, DateOnly min, DateOnly max)
        {
            bool year = _view == CalendarView.Year;
            int decade = display.Year - (display.Year % 10);
            for (int i = 0; i < Periods; i++)
            {
                int number = year ? i + 1 : decade - 1 + i;
                if (!year && (number < 1 || number > 9999))
                {
                    // The year before 1 and after 9999 has no date: the cell shows nothing and takes no focus.
                    HidePeriod(_periods[i]);
                    continue;
                }

                DateOnly first = year ? new DateOnly(display.Year, number, 1) : new DateOnly(number, 1, 1);
                DateOnly last = year ? new DateOnly(display.Year, number, DateTime.DaysInMonth(display.Year, number)) : new DateOnly(number, 12, 31);
                CalendarDayState.Flags bits = PeriodChosen(first, last);
                if (today >= first && today <= last)
                {
                    bits |= CalendarDayState.Flags.Today;
                }

                if (!year && (i == 0 || i == Periods - 1))
                {
                    bits |= CalendarDayState.Flags.OutsideMonth;
                }

                if (last < min || first > max)
                {
                    bits |= CalendarDayState.Flags.Disabled;
                }

                CalendarCell cell = _periods[i];
                int key = (int)_view + 1;
                if (cell.Date != first || cell.Bits != bits || cell.Locale != locale || cell.Key != key)
                {
                    ShowPeriod(cell, first, bits, locale, key);
                }
            }
        }

        // Whether a month or a year holds a date chosen.
        private CalendarDayState.Flags PeriodChosen(DateOnly first, DateOnly last)
        {
            bool chosen = _mode switch
            {
                CalendarMode.Single => _single!.Get() is { } day && day >= first && day <= last,
                CalendarMode.Range => _range!.Get() is { } range && range.Start <= last && range.End >= first,
                CalendarMode.Multiple => HoldsAny(_multiple!.Get(), first, last),
                _ => false,
            };
            return chosen ? CalendarDayState.Flags.Selected : CalendarDayState.Flags.None;
        }

        private static bool HoldsAny(IReadOnlySet<DateOnly> days, DateOnly first, DateOnly last)
        {
            foreach (DateOnly day in days)
            {
                if (day >= first && day <= last)
                {
                    return true;
                }
            }

            return false;
        }

        private void ShowPeriod(CalendarCell cell, DateOnly first, CalendarDayState.Flags bits, LocaleData locale, int key)
        {
            Renew(cell, first);
            (cell.Date, cell.Bits, cell.Locale, cell.Key) = (first, bits, locale, key);
            CalendarView view = _view;
            var state = new CalendarDayState(bits);
            Func<CalendarView, DateOnly, CalendarDayState, Element>? period = _options.PeriodCell;
            string text = Format(locale, view == CalendarView.Year ? "LLL" : "y", first);
            Fill(cell, period is null ? () => Elements.Text(text) : () => period(view, first, state));
            _tree.SetPartAccessibility(
                cell.Node,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.GridCell,
                    Name = Format(locale, view == CalendarView.Year ? "yMMMM" : "y", first),
                    States = state.IsSelected ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                }
            );
            _tree.SetVisibility(cell.Node, Visibility.Visible);
            _tree.SetFocusable(cell.Node, !state.IsOutsideMonth);
            _tree.SetDisabled(cell.Node, state.IsOutsideMonth || state.IsDisabled);
        }

        // A cell that shows another day or period gets a new node of the accessibility tree, as WinUI's items and Flutter's cells
        // stand for one date each (CalendarViewGeneratorHost.cpp lines 240 to 253 and 292; calendar_date_picker.dart lines 1150 to
        // 1153), so that assistive technology does not read the old focused cell's new name before the focus moves on (PR #1456,
        // the owner's option A; design §4.4.1 and §13.1). A cell whose state or language alone changed keeps its node.
        private void Renew(CalendarCell cell, DateOnly date)
        {
            if (cell.Date != date)
            {
                _tree.RenewAccessibility(cell.Node);
            }
        }

        private void HidePeriod(CalendarCell cell)
        {
            cell.Key = -1;
            _tree.SetVisibility(cell.Node, Visibility.Hidden);
            _tree.SetFocusable(cell.Node, false);
        }

        // The title, the buttons' names, whether the buttons of the period before and after are enabled, and the grids' names.
        private void ShowHead(DateOnly display, LocaleData locale, PrimitiveStrings strings, DateOnly min, DateOnly max)
        {
            int decade = display.Year - (display.Year % 10);
            (bool previousOff, bool nextOff) = _view switch
            {
                CalendarView.Month => (display <= MonthOf(min), display.AddMonths(_months - 1) >= MonthOf(max)),
                CalendarView.Year => (display.Year <= min.Year, display.Year >= max.Year),
                _ => (decade <= min.Year, decade + 9 >= max.Year),
            };
            var head = (_view, display, locale, strings, previousOff, nextOff);
            if (_head == head)
            {
                return;
            }

            _head = head;
            _tree.SetDisabled(_previous, previousOff);
            _tree.SetDisabled(_next, nextOff);
            _tree.SetDisabled(_title, _view == CalendarView.Decade);
            string title = _view switch
            {
                CalendarView.Month when _months == 1 => Format(locale, "yMMMM", display),
                CalendarView.Month => DateFormatter
                    .FromSkeleton(locale, "yMMMM", use24HourFormat: false)
                    .OfRange(display, display.AddMonths(_months - 1))
                    .ToString(),
                CalendarView.Year => Format(locale, "y", display),
                _ => DateFormatter
                    .FromSkeleton(locale, "y", use24HourFormat: false)
                    .OfRange(new DateOnly(Math.Max(decade, 1), 1, 1), new DateOnly(decade + 9, 1, 1))
                    .ToString(),
            };
            _tree.SetText(_titleText, title);
            (string previous, string next) = _view switch
            {
                CalendarView.Month => (strings.PreviousMonthTooltip, strings.NextMonthTooltip),
                CalendarView.Year => (strings.CalendarPreviousYearLabel, strings.CalendarNextYearLabel),
                _ => (strings.CalendarPreviousDecadeLabel, strings.CalendarNextDecadeLabel),
            };
            _tree.SetPartAccessibility(_previous, Roles.Button with { Name = previous });
            _tree.SetPartAccessibility(_next, Roles.Button with { Name = next });
            _tree.SetPartAccessibility(_title, Roles.Button with { Name = _view == CalendarView.Decade ? title : strings.SelectYearSemanticsLabel });

            // A new title is read as it shows (PR #1003's question 10): the text that shows it is a polite live region, as APG's date
            // picker's heading and Fluent v9's calendar's title inside its button (CalendarDay.tsx, aria-live on the span). The setting
            // is never on the grid, which has the same name: Narrator reads every node under a live one, so a new month was read with
            // its 42 days (Issue #1933), and the cells took the setting too (Issue #1449). With more than one month, each month's
            // heading above its grid is read, and the title, which spans them, is not.
            bool headings = _months > 1 && _view == CalendarView.Month;
            _tree.SetPartAccessibility(
                _titleText,
                new AccessibilityInfo { Role = SemanticsRole.Text, Live = headings ? SemanticsLive.Inherit : SemanticsLive.Polite }
            );

            // Each grid is named by its month's title.
            SemanticsStates many = _mode is CalendarMode.Range or CalendarMode.Multiple ? SemanticsStates.Multiselectable : SemanticsStates.None;
            for (int month = 0; month < _months; month++)
            {
                string name = _months == 1 ? title : Format(locale, "yMMMM", display.AddMonths(month));
                if (_months > 1)
                {
                    _tree.SetText(_headings[month], name);
                }

                _tree.SetPartAccessibility(
                    _grids[month],
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Grid,
                        Name = name,
                        States = many,
                    }
                );
            }

            _tree.SetPartAccessibility(_periodGrid, new AccessibilityInfo { Role = SemanticsRole.Grid, Name = title });
        }

        private static string Format(LocaleData locale, string skeleton, DateOnly date) =>
            DateFormatter.FromSkeleton(locale, skeleton, use24HourFormat: false).Of(date).ToString();

        // Makes a cell's content again in a scope of its own under the calendar's, and puts it in place of the one before, whose
        // scope it disposes (as Show swaps its parts, design §2.7). A content that throws is reported, and the error node takes its
        // place (design §2.2.2).
        private void Fill(CalendarCell cell, Func<Element> make)
        {
            Element element = default;
            ScopeHandle made = default;
            UiTree? previousTree = UiTree.Current;
            Computation? running = ReactiveRuntime.Current;
            UiTree.Current = _tree;
            ReactiveRuntime.Current = null;
            try
            {
                _ = Scope.Run(_owner, () =>
                    made = Scope.Create(
                        () =>
                        {
                            try
                            {
                                element = make();
                                ErrorNode.Verify(_tree, element, "A calendar's cell content must be a node of the same tree with no parent.");
                            }
                            catch (Exception exception) when (exception is not InvariantViolationException)
                            {
                                element = ErrorNode.Create(_tree, exception, nameof(Calendar));
                            }
                        },
                        "Calendar cell"
                    )
                );
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiTree.Current = previousTree;
            }

            if (cell.Content.IsNone)
            {
                _tree.AppendChild(cell.Node, element.Node);
            }
            else
            {
                _tree.ReplaceChild(cell.Content, element.Node);
                Scope.Dispose(cell.Part);
            }

            (cell.Content, cell.Part) = (element.Node, made);
        }

        // The cells of the view shown, and the one of them that holds a date.
        private ReadOnlySpan<CalendarCell> Cells => _view == CalendarView.Month ? _days : _periods;

        private int IndexOf(NodeHandle node)
        {
            ReadOnlySpan<CalendarCell> cells = Cells;
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].Node == node)
                {
                    return i;
                }
            }

            return -1;
        }

        private int IndexOfDate(DateOnly date)
        {
            ReadOnlySpan<CalendarCell> cells = Cells;
            for (int i = 0; i < cells.Length; i++)
            {
                CalendarCell cell = cells[i];
                bool same = _view switch
                {
                    CalendarView.Month => cell.Date == date && (cell.Bits & CalendarDayState.Flags.OutsideMonth) == 0,
                    CalendarView.Year => cell.Date.Year == date.Year && cell.Date.Month == date.Month,
                    _ => cell.Key >= 0 && cell.Date.Year == date.Year && (cell.Bits & CalendarDayState.Flags.OutsideMonth) == 0,
                };
                if (same)
                {
                    return i;
                }
            }

            return -1;
        }

        // The one cell Tab stops at (Issue #1002's comment 7430503235): the focused cell while the focus is in the grid, else the cell
        // the grid is entered at, the chosen date's, today's, or the first of the period, in that order.
        private void SyncTabStop()
        {
            int stop = IndexOf(_tree.Focus.Focused);
            if (stop < 0)
            {
                stop = EntryCell();
            }

            ReadOnlySpan<CalendarCell> cells = Cells;
            for (int i = 0; i < cells.Length; i++)
            {
                _tree.SetTabStop(cells[i].Node, i == stop);
            }
        }

        private int EntryCell()
        {
            if (FirstChosen() is { } chosen && IndexOfDate(chosen) is >= 0 and int at)
            {
                return at;
            }

            if (IndexOfDate(_today.Peek()) is >= 0 and int today)
            {
                return today;
            }

            ReadOnlySpan<CalendarCell> cells = Cells;
            for (int i = 0; i < cells.Length; i++)
            {
                if ((cells[i].Bits & CalendarDayState.Flags.OutsideMonth) == 0 && cells[i].Key >= 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private void FocusIn(in FocusEvent e)
        {
            int at = IndexOf(e.TargetNode);
            if (at >= 0)
            {
                // A month or a year keeps the day of the date the focus was on, which the view below focuses.
                _active = _view == CalendarView.Month ? Cells[at].Date : PeriodActive(Cells[at].Date);
                SyncTabStop();
            }
        }

        private void FocusOut(in FocusEvent e)
        {
            if (IndexOf(e.TargetNode) >= 0 && IndexOf(_tree.Focus.Focused) < 0)
            {
                SyncTabStop();
            }
        }

        // A press of a button of the head.
        private void Press(CalendarButton kind)
        {
            DateOnly today = _today.Peek();
            DateOnly display = Shown(Min(today), Max(today));
            switch (kind)
            {
                case CalendarButton.Previous:
                case CalendarButton.Next:
                    int by = kind == CalendarButton.Next ? 1 : -1;
                    _display.Set(
                        _view switch
                        {
                            CalendarView.Month => AddMonths(display, by),
                            CalendarView.Year => AddMonths(display, by * 12),
                            _ => AddMonths(display, by * 120),
                        }
                    );
                    break;
                default:
                    if (_view != CalendarView.Decade)
                    {
                        _view++;
                        ChangeView();
                    }

                    break;
            }
        }

        // Shows the grid of the view and hides the others, then writes the cells of the view.
        private void ChangeView()
        {
            bool month = _view == CalendarView.Month;
            _tree.SetVisibility(_monthView, month ? Visibility.Visible : Visibility.Hidden);
            _tree.SetVisibility(_periodGrid, month ? Visibility.Hidden : Visibility.Visible);
            Render();
        }

        // A press of a day: the cell takes the focus, and the day is chosen; with Shift, the range reaches it.
        private void PressDay(int index, KeyModifiers modifiers)
        {
            CalendarCell cell = _days[index];
            if (_tree.Focus.Focused != cell.Node && _tree.Focus.CanFocus(cell.Node))
            {
                _ = _tree.Focus.Focus(cell.Node);
            }

            _active = cell.Date;
            _ = Choose(cell.Date, (modifiers & KeyModifiers.Shift) != 0);
        }

        // A press of a month or a year: the view below shows it.
        private void PressPeriod(int index)
        {
            _active = PeriodActive(_periods[index].Date);
            Lower(focus: true);
        }

        // The day of a month or a year that the view below focuses: the same day of the month the focus was on, kept in the month.
        private DateOnly PeriodActive(DateOnly first)
        {
            int month = _view == CalendarView.Year ? first.Month : _active.Month;
            return new DateOnly(first.Year, month, Math.Min(_active.Day, DateTime.DaysInMonth(first.Year, month)));
        }

        // Chooses a day by the calendar's mode (§13.1, "範囲の作り方"); false when the mode chooses nothing or the day is disabled.
        private bool Choose(DateOnly date, bool extend)
        {
            DateOnly today = _today.Peek();
            if (date < Min(today) || date > Max(today) || _options.DayDisabled?.Invoke(date) == true)
            {
                return false;
            }

            switch (_mode)
            {
                case CalendarMode.Single:
                    _single!.Set(date);
                    OnChosen?.Invoke();
                    return true;
                case CalendarMode.Multiple:
                    var days = new HashSet<DateOnly>(_multiple!.Peek());
                    if (!days.Remove(date))
                    {
                        _ = days.Add(date);
                    }

                    _multiple.Set(days);
                    return true;
                case CalendarMode.Range:
                    DateRange? range = AnchoredRange();
                    if (extend || _awaitingEnd)
                    {
                        DateOnly from = _anchor ?? range?.Start ?? date;
                        Reach(from, date);
                        if (!_awaitingEnd)
                        {
                            OnChosen?.Invoke();
                        }

                        return true;
                    }

                    _anchor = date;
                    _awaitingEnd = true;
                    WriteRange(new DateRange(date, date));
                    return true;
                default:
                    return false;
            }
        }

        // The range chosen; when the app wrote it since the calendar did, the anchor and the wait for the second press end with it.
        private DateRange? AnchoredRange()
        {
            DateRange? range = _range!.Peek();
            if (range != _written)
            {
                (_anchor, _awaitingEnd, _written) = (null, false, range);
            }

            return range;
        }

        private void WriteRange(DateRange range)
        {
            _written = range;
            OnAwaitingEnd?.Invoke(_awaitingEnd ? _anchor : null);
            _range!.Set(range);
        }

        // Writes the range from one day to another, in their order; a range over a disabled day is refused, and the day reached
        // starts a new one.
        private void Reach(DateOnly from, DateOnly to)
        {
            (DateOnly start, DateOnly end) = from <= to ? (from, to) : (to, from);
            _awaitingEnd = false;
            if (HasDisabled(start, end))
            {
                _anchor = to;
                _awaitingEnd = true;
                WriteRange(new DateRange(to, to));
                return;
            }

            _anchor = from;
            WriteRange(new DateRange(start, end));
        }

        // Whether a range holds a disabled day: the predicate is called for each day of it (S1 measures the longest, design §13.1).
        private bool HasDisabled(DateOnly start, DateOnly end)
        {
            if (_options.DayDisabled is not { } disabled)
            {
                return false;
            }

            for (DateOnly day = start; day <= end; day = day.AddDays(1))
            {
                if (disabled(day))
                {
                    return true;
                }

                if (day == DateOnly.MaxValue)
                {
                    break;
                }
            }

            return false;
        }

        // The keys of the grid (§13.1, the table of the grid's keys).
        private void Act(in ActionEvent<CalendarAction> e)
        {
            int at = IndexOf(e.TargetNode);
            if (at < 0)
            {
                e.Propagate();
                return;
            }

            DateOnly from = Cells[at].Date;
            if (_view != CalendarView.Month)
            {
                from = PeriodActive(from);
            }

            CalendarStep step = e.Action.Step;
            switch (step)
            {
                case CalendarStep.UpperView:
                    if (_view != CalendarView.Decade)
                    {
                        _active = from;
                        _view++;
                        Lower(focus: true, changed: true);
                    }

                    return;
                case CalendarStep.LowerView:
                    if (_view != CalendarView.Month)
                    {
                        _active = from;
                        Lower(focus: true);
                    }

                    return;
                case CalendarStep.Choose:
                    if (_view != CalendarView.Month)
                    {
                        _active = from;
                        Lower(focus: true);
                    }
                    else if (!Choose(from, e.Action.Extends))
                    {
                        e.Propagate();
                    }

                    return;
            }

            DateOnly to = Target(from, step);
            DateOnly today = _today.Peek();
            (DateOnly min, DateOnly max) = (Min(today), Max(today));
            to =
                to < min ? min
                : to > max ? max
                : to;
            MoveTo(to);
            if (e.Action.Extends && _mode == CalendarMode.Range && _view == CalendarView.Month && _options.DayDisabled?.Invoke(to) != true)
            {
                DateRange? range = AnchoredRange();
                Reach(_anchor ?? range?.Start ?? from, to);
            }
        }

        // Where a key moves the focus from a day, a month, or a year.
        private DateOnly Target(DateOnly from, CalendarStep step)
        {
            if (_view == CalendarView.Month)
            {
                int intoWeek = ((int)from.DayOfWeek - (int)_firstDay + 7) % 7;
                return step switch
                {
                    CalendarStep.Previous => Add(from, -1),
                    CalendarStep.Next => Add(from, 1),
                    CalendarStep.Up => Add(from, -7),
                    CalendarStep.Down => Add(from, 7),
                    CalendarStep.First => Add(from, -intoWeek),
                    CalendarStep.Last => Add(from, 6 - intoWeek),
                    CalendarStep.PreviousPage => AddMonths(from, -1),
                    CalendarStep.NextPage => AddMonths(from, 1),
                    CalendarStep.PreviousYear => AddMonths(from, -12),
                    _ => AddMonths(from, 12),
                };
            }

            int months = _view == CalendarView.Year ? 1 : 12;
            int intoPage = _view == CalendarView.Year ? from.Month - 1 : from.Year % 10;
            int page = _view == CalendarView.Year ? 12 : 10;
            return step switch
            {
                CalendarStep.Previous => AddMonths(from, -months),
                CalendarStep.Next => AddMonths(from, months),
                CalendarStep.Up => AddMonths(from, -months * PeriodColumns),
                CalendarStep.Down => AddMonths(from, months * PeriodColumns),
                CalendarStep.First => AddMonths(from, -months * intoPage),
                CalendarStep.Last => AddMonths(from, months * (page - 1 - intoPage)),
                CalendarStep.PreviousPage or CalendarStep.PreviousYear => AddMonths(from, -months * page),
                _ => AddMonths(from, months * page),
            };
        }

        private static DateOnly Add(DateOnly date, int days) =>
            date.DayNumber + days < DateOnly.MinValue.DayNumber ? DateOnly.MinValue
            : date.DayNumber + days > DateOnly.MaxValue.DayNumber ? DateOnly.MaxValue
            : date.AddDays(days);

        private static DateOnly AddMonths(DateOnly date, int months)
        {
            int index = (date.Year * 12) + date.Month - 1 + months;
            if (index < 12)
            {
                return DateOnly.MinValue;
            }

            if (index >= 10000 * 12)
            {
                return DateOnly.MaxValue;
            }

            return date.AddMonths(months);
        }

        // Moves the focus to a date of the view, showing its period first when it is not shown.
        private void MoveTo(DateOnly to)
        {
            _active = to;
            if (IndexOfDate(to) is < 0)
            {
                DateOnly first = MonthOf(_display.Peek());
                DateOnly month = MonthOf(to);
                DateOnly shown =
                    _view != CalendarView.Month ? month
                    : month < first ? month
                    : AddMonths(month, 1 - _months);
                if (_view == CalendarView.Decade)
                {
                    shown = new DateOnly(to.Year, 1, 1);
                }

                _display.Set(shown);
                Render();
            }

            Focus(to);
        }

        // Goes to the view below the one shown (or, with changed, shows the view already set), showing the active date's period,
        // and focuses its cell.
        private void Lower(bool focus, bool changed = false)
        {
            if (!changed)
            {
                _view--;
            }

            _display.Set(MonthOf(_active));
            ChangeView();
            if (focus)
            {
                Focus(_active);
            }
        }

        private void Focus(DateOnly date)
        {
            int at = IndexOfDate(date);
            if (at >= 0)
            {
                _ = _tree.Focus.Focus(Cells[at].Node);
                SyncTabStop();
            }
        }

        // Today, read again at the next midnight on the window's clock (PR #1003's question 29): the timer waits without frames, and
        // a date that has not changed yet (the clock or the time zone moved) sets the timer again.
        private void StartTimer()
        {
            // Without a SynchronizationContext the timer's thread would write the signal: the calendar then reads today only when the
            // window becomes active, as Tooltip makes no timer in that case.
            if (!_tree.WatchesMidnight || _ui is null)
            {
                return;
            }

            Scope.OnCleanup(() =>
            {
                _disposed = true;
                _midnight?.Dispose();
            });
            _midnight = _tree.Time.CreateTimer(static state => ((CalendarState)state!).Tick(), this, UntilMidnight(), Timeout.InfiniteTimeSpan);
        }

        private TimeSpan UntilMidnight()
        {
            TimeProvider time = _tree.Time;
            DateTimeOffset now = time.GetLocalNow();
            DateTime midnight = now.Date.AddDays(1);
            TimeSpan offset = time.LocalTimeZone.GetUtcOffset(midnight);
            TimeSpan wait = new DateTimeOffset(midnight, offset) - now;
            return wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(1);
        }

        // The timer may fire on another thread: its work runs on the UI thread.
        private void Tick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(static state => ((CalendarState)state!).Midnight(), this);
                return;
            }

            Midnight();
        }

        private void Midnight()
        {
            // A tick posted before the scope ended runs after it.
            if (_disposed)
            {
                return;
            }

            ReadToday();
            _ = _midnight?.Change(UntilMidnight(), Timeout.InfiniteTimeSpan);
        }

        private void ReadToday() => _today.Set(Today());
    }
}
