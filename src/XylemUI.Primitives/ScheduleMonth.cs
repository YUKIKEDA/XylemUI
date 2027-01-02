using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The month of the schedule (design §13.1, "予定表", "月の格子").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Returns the date a schedule shows after a step to the period before or after: some days on, or the same day of another month,
    /// its last when it is shorter. The first or the last date there is when the step would pass it.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="from">The date shown.</param>
    /// <param name="sign">1 for the period after, -1 for the one before.</param>
    /// <returns>The date.</returns>
    internal static DateOnly ScheduleStepDate(ScheduleView view, DateOnly from, int sign)
    {
        if (!view.IsMonth)
        {
            return ScheduleDate(from, sign * view.Step);
        }

        int month = (from.Year * 12) + from.Month - 1 + sign;
        return month < 12 ? DateOnly.MinValue
            : month >= 10000 * 12 ? DateOnly.MaxValue
            : from.AddMonths(sign);
    }

    /// <summary>
    /// Returns the text that names the days a schedule shows: the month, the day, or the range.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="date">The date shown.</param>
    /// <param name="dates">The days shown.</param>
    /// <param name="locale">The locale.</param>
    /// <param name="day">The skeleton of one day alone.</param>
    /// <returns>The text.</returns>
    internal static string ScheduleTitle(ScheduleView view, DateOnly date, IReadOnlyList<DateOnly> dates, LocaleData locale, string day)
    {
        string skeleton =
            view.IsMonth ? "yMMMM"
            : dates.Count == 1 ? day
            : "yMMMMd";
        var format = DateFormatter.FromSkeleton(locale, skeleton, use24HourFormat: false);
        return view.IsMonth ? format.Of(date).ToString()
            : dates.Count == 1 ? format.Of(dates[0]).ToString()
            : format.OfRange(dates[0], dates[^1]).ToString();
    }

    private sealed partial class ScheduleState<TKey>
    {
        private const int WeekDays = 7;
        private const int Weeks = 6;

        // The least lines of a day: one for an appointment and one for the button of the others, so that a day with a button has an
        // appointment that Tab or the arrows reach, and the button is reached from there.
        private const int LeastLines = 2;

        private readonly Computed<bool> _isMonth;
        private readonly Computed<ScheduleMonthLayout<TKey>> _month;
        private readonly Computed<ScheduleMonthFit<TKey>> _fit;

        // How many lines a day has room for, from the height the last layout gave the weeks. The height does not follow the lines, so
        // the lines a new height gives are in the tree before the frame that has it is drawn (design §3.4.1, "layout が出す値を Signal
        // に書く時").
        private readonly Computed<int> _lines;
        private readonly LayoutSizeState _monthSize = new();

        // The buttons that open a day, by their nodes, and the index of the day of each.
        private readonly Dictionary<NodeHandle, int> _mores = [];

        // The parts of a band after its first in a week, by their nodes. The first one stands for all: it has the focus and the node
        // of the accessibility tree.
        private readonly Dictionary<NodeHandle, ScheduleSegment<TKey>> _laterParts = [];

        private NodeHandle _monthArea;

        // The day last chosen in the month, by its place, its slot, or an appointment in it, and the date that was shown then: once
        // another date is shown, the choice is over.
        private (DateOnly Day, DateOnly Shown)? _chosen;
        private bool _wasMonth;

        private void Choose(DateOnly day)
        {
            if (_view.Peek().IsMonth)
            {
                _chosen = (day, _date.Peek());
            }
        }

        // A view of days that follows the month shows the day chosen in it (the owner's answer, Issue #1949's comment 8081845661).
        private void ShowChosenDay()
        {
            bool isMonth = _view.Get().IsMonth;
            if (_wasMonth && !isMonth && _chosen is { } chosen && chosen.Shown == _date.Peek())
            {
                _date.Set(chosen.Day);
            }

            (_wasMonth, _chosen) = (isMonth, null);
        }

        private ScheduleMonthLayout<TKey> PlaceMonth()
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            return ScheduleMonthLayout<TKey>.Create(_appointments(new DateRange(dates[0], dates[^1])), dates);
        }

        private int LinesOfADay()
        {
            float height = _monthSize.Size.Get().Height / Weeks;
            return height <= 0 ? 0 : Math.Max(LeastLines, (int)((height - _dress.DayHeight + 0.01f) / _dress.LineHeight));
        }

        // The heads of the weekdays over six weeks of the same height, with the numbers of the weeks before them where they show.
        private Element MonthGrid()
        {
            var cells = new Element[WeekDays * Weeks];
            for (int day = 0; day < cells.Length; day++)
            {
                cells[day] = MonthDay(day);
            }

            Element days = Row(cells);
            Fill(days.Node);

            // Over the days, so that its focus ring shows on an appointment too; the pointer goes through it.
            Element slot = Box().Focusable().HitTestVisible(false);
            _slot = slot.Node;
            Tell(slot, SchedulePart.Slot);
            _ = Effect.Create(ShowMonthSlot);
            Element area = Row(days, slot)
                .FlexGrow(1)
                .MinHeight(Weeks * (_dress.DayHeight + (LeastLines * _dress.LineHeight)))
                .On(PointerEventKind.Click, EventPhase.Bubble, PressMonthDay)
                .LayoutSize(_monthSize);
            _monthArea = area.Node;
            Tell(area, SchedulePart.Month);
            Element grid = _options.ShowWeekNumbers
                ? Column(Row(WeekHead(), Weekdays().FlexGrow(1)), Row(WeekNumbers(), area).FlexGrow(1))
                : Column(Weekdays(), area);

            // The boxes are made by effects of their own, so the stop of Tab is chosen when they are done.
            _ = Effect.Create(() =>
            {
                _ = _fit.Get();
                _ = _selected.Get();
                ReactiveRuntime.WhenSettled(SyncMonthStop);
            });
            return grid.FlexGrow(1)
                .FlexShrink(1)
                .MinHeight(0)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusInMonth)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOutOfMonth);
        }

        private Element Weekdays()
        {
            var heads = new Element[WeekDays];
            for (int i = 0; i < heads.Length; i++)
            {
                int day = i;
                Computed<DayOfWeek> weekday = Computed.Create(() => _dates.Get()[day].DayOfWeek);
                string Name(DateNameWidth width) => _locale.Get().Names.Weekday(weekday.Get(), width, standAlone: true);
                Element head = OneDay(Box(Elements.Text(() => Name(DateNameWidth.Abbreviated))));
                Tell(head, SchedulePart.Weekday);
                _ = Effect.Create(() => _tree.SetPartAccessibility(head.Node, Roles.ColumnHeader with { Name = Name(DateNameWidth.Wide) }));
                heads[i] = head;
            }

            return Row(heads);
        }

        private Element WeekHead()
        {
            Element head = Box(Elements.Text(() => _strings.Get().CalendarWeekNumberLabel)).Width(_dress.WeekWidth).FlexShrink(0);
            Tell(head, SchedulePart.Weekday);
            _ = Effect.Create(() => _tree.SetPartAccessibility(head.Node, Roles.ColumnHeader with { Name = _strings.Get().CalendarWeekNumberLabel }));
            return head;
        }

        private Element WeekNumbers()
        {
            var numbers = new Element[Weeks];
            for (int i = 0; i < numbers.Length; i++)
            {
                int week = i * WeekDays;
                Computed<string> number = Computed.Create(() =>
                {
                    // The locale counts weeks from its own first day: the row's day of that weekday names the row, as a calendar's.
                    LocaleData locale = _locale.Get();
                    DateOnly first = _dates.Get()[week];
                    DateOnly counted = ScheduleDate(first, ((int)locale.FirstDayOfWeek - (int)first.DayOfWeek + WeekDays) % WeekDays);
                    return locale.DecimalFormat.Format(locale.WeekOfYear(counted, out _));
                });
                Element head = Box(Elements.Text(number.Get)).FlexGrow(1).FlexBasis(0).MinHeight(0);
                Tell(head, SchedulePart.WeekNumber);
                _ = Effect.Create(() => _tree.SetPartAccessibility(head.Node, Roles.RowHeader with { Name = number.Get() }));
                numbers[i] = head;
            }

            return Column(numbers).Width(_dress.WeekWidth).FlexShrink(0);
        }

        // One of the 42 days, which stays as the month changes and shows another date: its number, the list of the bands and the lines
        // that start in it, and the button of the others. A band reaches over the days after it.
        private Element MonthDay(int index)
        {
            Computed<DateOnly> date = Computed.Create(() => _dates.Get()[index]);
            Computed<bool> isToday = Computed.Create(() => _today.Get() == date.Get());
            Computed<bool> isOutside = Computed.Create(() => _date.Get().Month != date.Get().Month);
            Element number = Box(_dress.MonthDay?.Invoke(date, isToday, isOutside) ?? Elements.Text(() => Format("d", date.Get())))
                .Height(_dress.DayHeight);
            _tree.SetPartAccessibility(number.Node, new AccessibilityInfo { Excluded = true });
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> starts = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                _fit.Get().Starts[index]
            );

            // The place of an appointment is the one among all of the day, as the popup counts it, those without a line included.
            Computed<IReadOnlyList<ScheduleSegment<TKey>>> all = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() => _fit.Get().Days[index]);
            Element list = Box().For(starts, KeyOf, segment => AppointmentBox(segment, all, segment.Get().End == 0, _placeInMonth));
            Fill(list.Node);
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(
                    list.Node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.List,
                        Name = NameOfDay(index),
                        SizeOfSet = all.Get().Count,
                    }
                )
            );
            Computed<int> hidden = Computed.Create(() => _fit.Get().Hidden[index]);
            Element cell = Column(number, list, Show(Computed.Create(() => hidden.Get() > 0), () => MonthMore(index, date, hidden, all)));
            SetPlace(cell.Node, (float)(index % WeekDays) / WeekDays, (float)(index / WeekDays) / Weeks, 1f / WeekDays, 1f / Weeks);
            return cell;
        }

        // The date, whether it is today, and how many appointments cover it.
        private string NameOfDay(int index)
        {
            PrimitiveStrings strings = _strings.Get();
            ScheduleMonthLayout<TKey> month = _month.Get();
            string name = Format("yMMMMEEEEd", month.Dates[index]);
            name = month.Dates[index] == _today.Get() ? strings.CalendarDayLabel(name, strings.CurrentDateLabel) : name;
            return strings.CalendarDayLabel(name, strings.ScheduleCountLabel(month.Counts[index]));
        }

        private void PlaceInMonth(NodeHandle node, ScheduleSegment<TKey> at) =>
            SetLine(node, 0, at.Days, _dress.DayHeight + (at.Lane * _dress.LineHeight), _dress.LineHeight);

        // A part of a band that shows again after days without room: a press there is one on the first part, for the day pressed.
        private Element LaterPart(
            Element box,
            IReadOnlySignal<ScheduleSegment<TKey>> segment,
            Computed<bool> isSelected,
            Action<NodeHandle, ScheduleSegment<TKey>> place
        )
        {
            NodeHandle node = box.Node;
            Scope.OnCleanup(() => _laterParts.Remove(node));
            _ = Effect.Create(() =>
            {
                ScheduleSegment<TKey> at = segment.Get();
                _laterParts[node] = at;
                place(node, at);
            });
            _ = Effect.Create(() => _tree.SetPseudoState(node, PseudoState.Selected, isSelected.Get()));
            return box.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
            {
                e.StopPropagation();
                ScheduleSegment<TKey> at = segment.Get();
                FocusInDay(FirstPart(at), _dates.Get()[at.Day]);
                Choose(_activeDate);
                _selected.Set(at.Appointment);
                if (e.ClickCount == 2)
                {
                    Request(at.Appointment);
                }
            });
        }

        private NodeHandle FirstPart(ScheduleSegment<TKey> part)
        {
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (IsSameBand(at, part))
                {
                    return node;
                }
            }

            return default;
        }

        private static bool IsSameBand(in ScheduleSegment<TKey> a, in ScheduleSegment<TKey> b) =>
            a.Day / WeekDays == b.Day / WeekDays && Keys.Equals(a.Appointment.Key, b.Appointment.Key);

        // Whether an appointment has a box, or a later part of it, on a day.
        private bool ShowsOn(ScheduleSegment<TKey> at, int day)
        {
            if (Covers(at, day))
            {
                return true;
            }

            foreach (ScheduleSegment<TKey> part in _laterParts.Values)
            {
                if (Covers(part, day) && IsSameBand(at, part))
                {
                    return true;
                }
            }

            return false;
        }

        // The last line of a day that does not show all of its appointments: a button that opens all of them.
        private Element MonthMore(int index, Computed<DateOnly> date, Computed<int> hidden, Computed<IReadOnlyList<ScheduleSegment<TKey>>> all)
        {
            Signal<bool> open = Signal.Create(false);
            Element text = Elements.Text(() => _strings.Get().ScheduleMoreLabel(hidden.Get()));
            Element button = (_dress.More?.Invoke(text) ?? Box(text)).Focusable().TabStop(false);
            NodeHandle node = button.Node;
            _mores[node] = index;
            Scope.OnCleanup(() => _mores.Remove(node));
            _ = Effect.Create(() => SetLine(node, 0, 1, _dress.DayHeight + ((_lines.Get() - 1) * _dress.LineHeight), _dress.LineHeight));
            _ = Effect.Create(() =>
            {
                PrimitiveStrings strings = _strings.Get();
                string name = strings.CalendarDayLabel(strings.ScheduleMoreLabel(hidden.Get()), Format("yMMMMEEEEd", date.Get()));
                _tree.SetPartAccessibility(node, Roles.Button with { Name = name });
            });
            _ = button.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
            {
                e.StopPropagation();
                _ = _tree.WindowOfPart(_root).Focus.Focus(node);
                open.Set(true);
            });
            return WithButtonKeys(button, acceptsEnter: true).Flyout(open, () => PopupList(date.Get(), all, open));
        }

        // The index of the day the keys are on: the slot's own, else today, else the first of the month.
        private int MonthSlotDay(IReadOnlyList<DateOnly> dates)
        {
            int day = IndexOf(dates, _slotDate.Get());
            day = day >= 0 ? day : IndexOf(dates, _today.Get());
            DateOnly shown = _date.Get();
            return day >= 0 ? day : IndexOf(dates, new DateOnly(shown.Year, shown.Month, 1));
        }

        // Puts the slot over its day and names it; its node of the accessibility tree is a new one each time, as in the days' grid.
        private void ShowMonthSlot()
        {
            int day = MonthSlotDay(_dates.Get());
            SetPlace(_slot, (float)(day % WeekDays) / WeekDays, (float)(day / WeekDays) / Weeks, 1f / WeekDays, 1f / Weeks);
            _tree.RenewAccessibility(_slot);
            _tree.SetPartAccessibility(_slot, new AccessibilityInfo { Role = SemanticsRole.GridCell, Name = NameOfDay(day) });
        }

        // A press on a free place of a day moves the slot there and leaves no appointment selected; a second one asks for a new
        // appointment of the day.
        private void PressMonthDay(in PointerEvent e)
        {
            Rect rect = _tree.GetRect(_monthArea);
            int column = Math.Clamp((int)(e.LocalPosition.X / rect.Width * WeekDays), 0, WeekDays - 1);
            int week = Math.Clamp((int)(e.LocalPosition.Y / rect.Height * Weeks), 0, Weeks - 1);
            _selected.Set(null);
            DateOnly date = _dates.Get()[(week * WeekDays) + column];
            FocusSlot(date, _slotIndex.Peek());
            if (e.ClickCount == 2)
            {
                RequestDay(date);
            }
        }

        private void FocusInMonth(in FocusEvent e)
        {
            if (_mores.TryGetValue(e.TargetNode, out int day))
            {
                _activeDate = _dates.Get()[day];
                Choose(_activeDate);
                SetStop(e.TargetNode);
            }
        }

        // Tab goes on from a day's button that has the focus, but comes back to an appointment.
        private void FocusOutOfMonth(in FocusEvent e)
        {
            if (_mores.ContainsKey(e.TargetNode))
            {
                SyncMonthStop();
            }
        }

        // The one appointment that Tab stops at: the one that has the focus, else the selected one, else the first. A day's button is
        // the stop only while it has the focus.
        private void SyncMonthStop()
        {
            // The month went before the effects settled.
            if (_disposed || !_view.Peek().IsMonth)
            {
                return;
            }

            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (_boxes.ContainsKey(focused) || _mores.ContainsKey(focused))
            {
                SetStop(focused);
                return;
            }

            Appointment<TKey>? chosen = _selected.Peek();
            SetStop(
                _boxes
                    .OrderBy(one => (chosen is null || !Keys.Equals(one.Value.Appointment.Key, chosen.Key), one.Value.Day, one.Value.Lane))
                    .FirstOrDefault()
                    .Key
            );
        }

        private void ActInMonth(in ActionEvent<ScheduleAction> e)
        {
            ScheduleStep step = e.Action.Step;
            if (e.TargetNode == _slot)
            {
                MoveMonthSlot(step);
            }
            else if (!_boxes.ContainsKey(e.TargetNode) && !_mores.ContainsKey(e.TargetNode))
            {
                e.Propagate();
            }
            else if (step is ScheduleStep.PreviousPage or ScheduleStep.NextPage)
            {
                // What has the focus goes with its days: the focus goes to its day.
                FocusSlot(_activeDate, _slotIndex.Peek());
                MoveMonthSlot(step);
            }
            else
            {
                MoveInMonth(e.TargetNode, step);
            }
        }

        // Moves the slot by a day, a week, or a month; past the days shown, the schedule shows the month of the day it reaches.
        private void MoveMonthSlot(ScheduleStep step)
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            DateOnly from = dates[MonthSlotDay(dates)];
            if (step is ScheduleStep.PreviousPage or ScheduleStep.NextPage)
            {
                // The day before or after the month shown moves with it, and stays in the weeks shown.
                int sign = step == ScheduleStep.PreviousPage ? -1 : 1;
                _date.Set(ScheduleStepDate(ScheduleView.Month, _date.Peek(), sign));
                dates = _dates.Get();
                DateOnly same = ScheduleStepDate(ScheduleView.Month, from, sign);
                FocusSlot(
                    same < dates[0] ? dates[0]
                        : same > dates[^1] ? dates[^1]
                        : same,
                    _slotIndex.Peek()
                );
                return;
            }

            DateOnly to = ScheduleDate(
                from,
                step switch
                {
                    ScheduleStep.Up => -WeekDays,
                    ScheduleStep.Down => WeekDays,
                    ScheduleStep.Previous => -1,
                    _ => 1,
                }
            );
            if (IndexOf(dates, to) < 0)
            {
                _date.Set(to);
            }

            FocusSlot(to, _slotIndex.Peek());
        }

        // From an appointment or the button of a day: up and down through its day, whose last is the button, and to the sides to the
        // nearest of the next day that has any.
        private void MoveInMonth(NodeHandle from, ScheduleStep step)
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            int day = Math.Max(IndexOf(dates, _activeDate), 0);
            if (step is ScheduleStep.Up or ScheduleStep.Down)
            {
                List<(NodeHandle Node, float Start)> order = OrderInMonth(day);
                int at = order.FindIndex(one => one.Node == from) + (step == ScheduleStep.Down ? 1 : -1);
                if (at >= 0 && at < order.Count)
                {
                    FocusInDay(order[at].Node, dates[day]);
                }

                return;
            }

            float start = StartOf(from);
            int sign = step == ScheduleStep.Next ? 1 : -1;
            for (int next = day + sign; next >= 0 && next < dates.Count; next += sign)
            {
                List<(NodeHandle Node, float Start)> order = OrderInMonth(next);
                _ = order.RemoveAll(one => one.Node == from);
                if (order.Count > 0)
                {
                    FocusInDay(order.MinBy(one => Math.Abs(one.Start - start)).Node, dates[next]);
                    return;
                }
            }
        }

        private void FocusInDay(NodeHandle node, DateOnly date)
        {
            _activeDate = date;
            _ = _tree.WindowOfPart(_root).Focus.Focus(node);
        }

        // The appointments of a day that have a box, in the order the keys go through them.
        private List<ScheduleSegment<TKey>> ShownInMonth(int day)
        {
            var shown = new List<ScheduleSegment<TKey>>();
            foreach ((NodeHandle node, _) in OrderInMonth(day))
            {
                if (_boxes.TryGetValue(node, out ScheduleSegment<TKey> at))
                {
                    shown.Add(at);
                }
            }

            return shown;
        }

        // What a day shows, from the top, with the time each starts at.
        private List<(NodeHandle Node, float Start)> OrderInMonth(int day)
        {
            var lines = new List<(int Lane, NodeHandle Node)>();
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (Covers(at, day))
                {
                    lines.Add((at.Lane, node));
                }
            }

            foreach (ScheduleSegment<TKey> part in _laterParts.Values)
            {
                if (Covers(part, day))
                {
                    lines.Add((part.Lane, FirstPart(part)));
                }
            }

            foreach ((NodeHandle node, int of) in _mores)
            {
                if (of == day)
                {
                    lines.Add((int.MaxValue, node));
                }
            }

            return [.. lines.OrderBy(static line => line.Lane).Select(line => (line.Node, StartOf(line.Node)))];
        }

        // The minute what a node shows starts at; a band is before every time of a day and the button after it, so that each is
        // nearest to its kind.
        private float StartOf(NodeHandle node) =>
            !_boxes.TryGetValue(node, out ScheduleSegment<TKey> at) ? 3 * DayMinutes
            : at.End > 0 ? at.Start
            : -DayMinutes;
    }
}
