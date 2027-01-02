using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The timeline of the schedule (design §13.1, "予定表のタイムライン"): its rows, the columns beside the time, and what lies over and
/// under them. Its keys and its focus are in Schedule.Timeline.Keys.cs.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private readonly Computed<bool> _isTimeline;
        private readonly Signal<IReadOnlySet<string>> _collapsed;
        private readonly Computed<ScheduleTimelineAxis> _axis;

        // The appointments apart from their places, so that a group that folds does not ask the app again.
        private readonly Computed<IReadOnlyList<Appointment<TKey>>> _timelineGiven;

        // The rows with every group open, so that a group that folds places no appointment again, and those shown.
        private readonly Computed<ScheduleTimelineLayout<TKey>> _timelinePlaced;
        private readonly Computed<ScheduleTimelineLayout<TKey>> _timeline;

        // The timeline shown, or none.
        private TimelineRows? _rows;

        // How far down the timeline last shown was, where the one of another view opens.
        private float _timelineTop;

        private ScheduleTimelineLayout<TKey> PlaceTimeline() =>
            ScheduleTimelineLayout<TKey>.Create(_timelineGiven.Get(), _options.Resources?.Invoke(), _axis.Get(), _options.TimelineMaxStack);

        // One timeline for each view: another view has widths of its own, and opens at its own time.
        private Element TimelineGrid()
        {
            Computed<IReadOnlyList<ScheduleView>> views = Computed.Create<IReadOnlyList<ScheduleView>>(() =>
                _view.Get() is { IsTimeline: true } view ? [view] : []
            );
            return Column()
                .For(views, static view => view, view => new TimelineRows(this, view.Get()).Build())
                .FlexGrow(1)
                .FlexShrink(1)
                .MinHeight(0);
        }

        // What a row's strip of time has: an appointment, the button of those over the limit, or a time of a folded group.
        private readonly struct TimelineMark(TimelineMarkKind kind, int index, float start, float end) : IEquatable<TimelineMark>
        {
            public TimelineMarkKind Kind { get; } = kind;

            // The place in the row's list of its kind.
            public int Index { get; } = index;

            public float Start { get; } = start;

            public float End { get; } = end;

            public ScheduleTimelineItem<TKey> Item { get; init; }

            public ScheduleTimelineMore<TKey> More { get; init; }

            // An appointment is told by its key, and the others by their place.
            public (TimelineMarkKind Kind, TKey? Key, int Index) Key =>
                Kind == TimelineMarkKind.Appointment ? (Kind, Item.Appointment.Key, 0) : (Kind, default, Index);

            public bool Equals(TimelineMark other) =>
                (Kind, Index, Start, End) == (other.Kind, other.Index, other.Start, other.End) && Item == other.Item && More == other.More;

            public override bool Equals(object? obj) => obj is TimelineMark other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Kind, Index, Start, End);
        }

        // The rows of one timeline: the heads of the time, then the layout's rows.
        private sealed partial class TimelineRows
        {
            private const int DayMinutes = 24 * 60;

            // The width of a button from which it says "+2 more"; a narrower one, as that of a day of a month, says "+2".
            private const float LeastMore = 72;

            private static readonly ScheduleTimelineRow<TKey> Head = new() { Kind = ScheduleTimelineRowKind.Header };

            private readonly ScheduleState<TKey> _s;
            private readonly ScheduleOptions<TKey> _options;
            private readonly ScheduleDress _dress;
            private readonly UiTree _tree;
            private readonly bool _wholeDays;

            // A day alone has no head: the text that shows the days names it.
            private readonly bool _showsDays;
            private readonly VirtualListState _list = new();
            private readonly VirtualColumns _cells;

            // The columns beside the time, their indices with the time's after them, and their width together.
            private readonly int _besides;
            private readonly IReadOnlySignal<IReadOnlyList<int>> _columns;
            private readonly Computed<float> _beside;
            private readonly Computed<float> _dayWidth;

            // The first time in view, in pixels from the first shown: where a title stays whose appointment started before it.
            private readonly Computed<float> _inView;

            // The list's rows, and by their index the top of each and its place in its group, or, for one in none, among those in none.
            private readonly Computed<ScheduleTimelineRow<TKey>[]> _entries;
            private readonly Dictionary<(ScheduleTimelineRowKind Kind, string Name), int> _indexOf = [];
            private ScheduleTimelineRow<TKey>[] _now = [Head];
            private float[] _tops = [0];
            private int[] _places = [0];
            private int _outer;

            public TimelineRows(ScheduleState<TKey> schedule, ScheduleView view)
            {
                (_s, _options, _dress, _tree) = (schedule, schedule._options, schedule._dress, schedule._tree);
                (_wholeDays, _showsDays) = (view.IsTimelineMonth, view.IsTimelineMonth || view.IsWeek);
                _besides = _options.Resources is null ? 0 : 1 + _options.ResourceColumns.Count;
                _columns = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, _besides + 1)]);
                _cells = new VirtualColumns(_list) { FrozenCount = _besides };
                _cells.SetWidths(new float[_besides + 1]);
                _beside = Computed.Create(() => _cells.PositionOf(_besides));
                _dayWidth = Computed.Create(() =>
                    _s
                        ._axis.Get()
                        .DayWidth(
                            _list.Scroll.Viewport.Get().Width - _beside.Get(),
                            _wholeDays ? _options.TimelineDayWidth : 24 * _options.TimelineHourWidth
                        )
                );
                for (int i = 0; i < _besides; i++)
                {
                    int column = i;
                    Signal<float> width = i == 0 ? _options.ResourceNameWidth : _options.ResourceColumns[i - 1].Width;
                    _ = Effect.Create(() => _cells.SetWidth(column, width.Get()));
                }

                _ = Effect.Create(() => _cells.SetWidth(_besides, _s._dates.Get().Count * _dayWidth.Get()));
                _inView = Computed.Create(() => -StartOfTime());
                _entries = Computed.Create(Entries);
                _syncStop = SyncStop;
                _slotRow = Signal.Create<(ScheduleTimelineRowKind Kind, string Name)>(default);
                _slotAt = Computed.Create(SlotRow);
            }

            // The height of the heads of the time.
            private float HeadHeight => _wholeDays ? _dress.DayHeadHeight : _dress.HourHeadHeight + (_showsDays ? _dress.DayHeadHeight : 0);

            private float GroupHeight => _dress.LaneHeight + (2 * _dress.RowPadding);

            public Element Build()
            {
                _s._rows = this;
                Scope.OnCleanup(() =>
                {
                    _gone = true;
                    _s._timelineTop = _list.Scroll.OffsetValue.Y;
                    if (_s._rows == this)
                    {
                        _s._rows = null;
                    }
                });

                Element rows = Box()
                    .Overflow(Overflow.Scroll, Overflow.Scroll)
                    .VirtualFor(
                        _entries,
                        KeyOf,
                        MakeRow,
                        _list,
                        new VirtualOptions
                        {
                            Axis = ScrollAxis.Vertical,
                            ExtentOf = index => _tops[index + 1] - _tops[index],
                            StickyParent = index => index == 0 ? -1 : _now[index].Heading + 1,
                            AccessibleParent = index => index == 0 || _now[index].Heading < 0 ? -1 : _now[index].Heading + 1,
                            AccessibleItem = static _ => Roles.Group,
                            AccessiblePlace = index => _places[index],
                            AccessibleCount = index => index < 0 ? _outer : _now[index].Resources,
                        }
                    );
                _s._body = rows.Node;
                _s.Tell(rows, SchedulePart.Body);

                // Each row is a list of its appointments; what holds the rows is the box that scrolls them, as in the other views.
                _tree.SetPartAccessibility(rows.Node, new AccessibilityInfo { Role = SemanticsRole.ScrollViewer });
                _list.Scroll.ScrollTo(new Vector2(OpensAt(), _s._timelineTop));
                Element body = Row(Under(), rows.FlexGrow(1).FlexShrink(1).MinWidth(0).MinHeight(0), Over());
                _ = Effect.Create(SyncHeads);
                _ = Effect.Create(() =>
                {
                    _ = _entries.Get();
                    _ = _s._selected.Get();
                    AskStop();
                });
                return body.FlexGrow(1).FlexShrink(1).MinHeight(0);
            }

            private static (ScheduleTimelineRowKind Kind, string Name) KeyOf(ScheduleTimelineRow<TKey> row) =>
                (row.Kind, row.Resource?.Key ?? row.Group ?? string.Empty);

            private ScheduleTimelineRow<TKey>[] Entries()
            {
                ScheduleTimelineLayout<TKey> layout = _s._timeline.Get();
                ScheduleTimelineRow<TKey>[] rows = [Head, .. layout.Rows];
                float[] tops = new float[rows.Length + 1];
                int[] places = new int[rows.Length];
                _indexOf.Clear();
                _outer = 0;
                tops[1] = HeadHeight;
                for (int i = 1; i < rows.Length; i++)
                {
                    int heading = rows[i].Heading;
                    tops[i + 1] = tops[i] + layout.HeightOf(i - 1, _dress.LaneHeight, _dress.RowPadding);
                    places[i] = heading < 0 ? ++_outer : i - heading - 1;
                    _indexOf[KeyOf(rows[i])] = i;
                }

                (_now, _tops, _places) = (rows, tops, places);
                return rows;
            }

            // The date shown at its first time, or the start of its day in a month, at the start of the view. The hours have their least
            // width until the view's is known: a wider one has all of them in it, and does not scroll.
            private float OpensAt()
            {
                IReadOnlyList<DateOnly> dates = _s._dates.Get();
                int day = 0;
                while (day < dates.Count - 1 && dates[day] < _s._date.Peek())
                {
                    day++;
                }

                return _wholeDays
                    ? day * _options.TimelineDayWidth
                    : ((24 * day) + (MinuteOf(_options.InitialTime) / 60f)) * _options.TimelineHourWidth;
            }

            private Element MakeRow(IReadOnlySignal<ScheduleTimelineRow<TKey>> row) =>
                row.Get().Kind switch
                {
                    ScheduleTimelineRowKind.Header => HeadRow(),
                    ScheduleTimelineRowKind.Group => GroupRow(row),
                    _ => ResourceRow(row),
                };

            // The heads of the days and of the hours, over the times they stand for as the time scrolls.
            private Element HeadRow()
            {
                Element head = Box()
                    .VirtualCells(
                        _cells,
                        _columns,
                        static i => i,
                        column =>
                        {
                            int at = column.Get();
                            if (at == _besides)
                            {
                                return !_showsDays ? HourHeads()
                                    : _wholeDays ? DayHeads()
                                    : Column(DayHeads(), HourHeads());
                            }

                            // The texts are read with each row.
                            Element cell = Box(
                                Elements.Text(at == 0 ? string.Empty : _options.ResourceColumns[at - 1].Header).TextTrimming(TextTrimming.End)
                            );
                            _tree.SetPartAccessibility(cell.Node, new AccessibilityInfo { Excluded = true });
                            _s.Tell(cell, SchedulePart.TimelineColumnHeader);
                            return cell;
                        }
                    );
                _s.Tell(head, SchedulePart.TimelineHeader);
                _tree.SetPartAccessibility(head.Node, Roles.Group);
                return head;
            }

            private Element DayHeads() =>
                Box()
                    .Height(_dress.DayHeadHeight)
                    .FlexShrink(0)
                    .VirtualSpans(
                        _list,
                        _s._dates,
                        static date => date,
                        date => new SpanPlace(IndexOf(_s._dates.Get(), date) * _dayWidth.Get(), _dayWidth.Get()),
                        date =>
                        {
                            Element head = _s.DayHead(date.Get(), out Element content).Height(_dress.DayHeadHeight);

                            // The date of a long day stays in view; a day of a month is as narrow as its text.
                            _ = _wholeDays ? content.FlexGrow(1).MinWidth(0) : content.PinToSpanStart();
                            _s.Tell(head, SchedulePart.TimelineDayHeader);
                            return head;
                        }
                    );

            private Element HourHeads()
            {
                Computed<IReadOnlyList<int>> hours = Computed.Create<IReadOnlyList<int>>(() => [.. Enumerable.Range(0, 24 * _s._dates.Get().Count)]);
                Element heads = Box()
                    .Height(_dress.HourHeadHeight)
                    .FlexShrink(0)
                    .VirtualSpans(
                        _list,
                        hours,
                        static hour => hour,
                        hour => new SpanPlace(hour * _dayWidth.Get() / 24, _dayWidth.Get() / 24),
                        hour =>
                        {
                            Element label = Row(_s.HourLabel(new TimeOnly(hour.Get() % 24, 0))).Height(_dress.HourHeadHeight);
                            _s.Tell(label, SchedulePart.TimelineHour);
                            return label;
                        }
                    );
                _tree.SetPartAccessibility(heads.Node, new AccessibilityInfo { Excluded = true });
                return heads;
            }

            // A resource's texts, each on one line, as the row's height is that of its appointments, and its appointments: a list named by all of the texts, which is read as the focus comes to the row.
            private Element ResourceRow(IReadOnlySignal<ScheduleTimelineRow<TKey>> row)
            {
                Element element = Box()
                    .VirtualCells(
                        _cells,
                        _columns,
                        static i => i,
                        column =>
                        {
                            int at = column.Get();
                            if (at == _besides)
                            {
                                return Strip(row);
                            }

                            Element cell = Box(Elements.Text(() => TextOf(row.Get(), at)).TextTrimming(TextTrimming.End));
                            _tree.SetPartAccessibility(cell.Node, new AccessibilityInfo { Excluded = true });
                            _s.Tell(cell, SchedulePart.TimelineCell);
                            return cell;
                        }
                    );
                _s.Tell(element, SchedulePart.TimelineRow);
                _ = Effect.Create(() =>
                    _tree.SetPartAccessibility(
                        element.Node,
                        new AccessibilityInfo
                        {
                            Role = SemanticsRole.List,
                            Name = NameOf(row.Get()),
                            SizeOfSet = row.Get().Appointments,
                        }
                    )
                );
                Own(KeyOf(row.Get()), element);
                return element;
            }

            private string TextOf(ScheduleTimelineRow<TKey> row, int column) =>
                row.Resource is { } resource ? (column == 0 ? resource.Name : _options.ResourceColumns[column - 1].Text(resource))
                : column == 0 ? _s._strings.Get().ScheduleUnassignedLabel
                : string.Empty;

            // The name, how many appointments, then each column's head and text.
            private string NameOf(ScheduleTimelineRow<TKey> row)
            {
                PrimitiveStrings strings = _s._strings.Get();
                string name = strings.ScheduleCountLabel(row.Appointments);
                if (row.Kind == ScheduleTimelineRowKind.All)
                {
                    return name;
                }

                name = strings.CalendarDayLabel(TextOf(row, 0), name);
                for (int column = 1; row.Resource is not null && column < _besides; column++)
                {
                    if (TextOf(row, column) is { Length: > 0 } text)
                    {
                        name = strings.CalendarDayLabel(name, $"{_options.ResourceColumns[column - 1].Header} {text}");
                    }
                }

                return name;
            }

            // The heading of a group, which a press, Enter, and Space fold and open. Its name goes over all the columns beside the time.
            private Element GroupRow(IReadOnlySignal<ScheduleTimelineRow<TKey>> row)
            {
                Computed<bool> folded = Computed.Create(() => row.Get().IsCollapsed);
                Element element = Box()
                    .VirtualCells(
                        _cells,
                        _columns,
                        static i => i,
                        column =>
                        {
                            int at = column.Get();
                            if (at == _besides)
                            {
                                return BusyStrip(row);
                            }

                            if (at > 0)
                            {
                                return Box();
                            }

                            Element name = Elements.Text(() => row.Get().Group!);
                            Element count = Elements.Text(() =>
                                folded.Get() ? _s._strings.Get().ScheduleRowsLabel(row.Get().Resources) : string.Empty
                            );
                            Element heading = Row(_dress.Group?.Invoke(name, count, folded) ?? Row(name, count)).FlexShrink(0);
                            _ = Effect.Create(() => heading.Width(_beside.Get()));
                            _s.Tell(heading, SchedulePart.TimelineGroupName);
                            Element cell = Row(heading);
                            _tree.SetPartAccessibility(cell.Node, new AccessibilityInfo { Excluded = true });
                            return cell;
                        }
                    );
                string group = row.Get().Group!;
                _ = element
                    .Focusable()
                    .OnClick(() => Fold(group, !folded.Get()))
                    .OnExpand(() => Fold(group, false))
                    .OnCollapse(() => Fold(group, true));
                _s.Tell(element, SchedulePart.TimelineGroup);
                _ = Effect.Create(() =>
                {
                    PrimitiveStrings strings = _s._strings.Get();
                    ScheduleTimelineRow<TKey> now = row.Get();
                    string counts = strings.CalendarDayLabel(strings.ScheduleRowsLabel(now.Resources), strings.ScheduleCountLabel(now.Appointments));
                    _tree.SetPartAccessibility(
                        element.Node,
                        new AccessibilityInfo
                        {
                            Role = SemanticsRole.Group,
                            Name = strings.CalendarDayLabel(now.Group!, counts),
                            States = now.IsCollapsed ? SemanticsStates.Expandable : SemanticsStates.Expandable | SemanticsStates.Expanded,
                        }
                    );
                });
                TakeHead(group, element.Node);
                return WithButtonKeys(element, acceptsEnter: true);
            }

            private void Fold(string group, bool fold)
            {
                var folded = new HashSet<string>(_s._collapsed.Peek());
                if (fold ? folded.Add(group) : folded.Remove(group))
                {
                    _s._collapsed.Set(folded);
                }
            }

            private Element BusyStrip(IReadOnlySignal<ScheduleTimelineRow<TKey>> row)
            {
                Computed<IReadOnlyList<TimelineMark>> marks = Computed.Create<IReadOnlyList<TimelineMark>>(() =>
                    [.. row.Get().Busy.Select(static (span, i) => new TimelineMark(TimelineMarkKind.Busy, i, span.Start, span.End))]
                );
                Element strip = Box()
                    .VirtualSpans(
                        _list,
                        marks,
                        static mark => mark.Key,
                        PlaceOf,
                        _ =>
                        {
                            Element band = Box().Height(_dress.BusyHeight).Margin(0, (GroupHeight - _dress.BusyHeight) / 2, 0, 0);
                            _s.Tell(band, SchedulePart.TimelineBusy);
                            return band;
                        }
                    );

                // It names no appointment: those are read once the group is open.
                _tree.SetPartAccessibility(strip.Node, new AccessibilityInfo { Excluded = true });
                return strip;
            }

            private Element Strip(IReadOnlySignal<ScheduleTimelineRow<TKey>> row)
            {
                Computed<IReadOnlyList<TimelineMark>> marks = Computed.Create<IReadOnlyList<TimelineMark>>(() =>
                {
                    ScheduleTimelineRow<TKey> now = row.Get();
                    return
                    [
                        .. now.Items.Select(
                            static (item, i) => new TimelineMark(TimelineMarkKind.Appointment, i, item.Span.Start, item.Span.End) { Item = item }
                        ),
                        .. now.More.Select(static (more, i) => new TimelineMark(TimelineMarkKind.More, i, more.Start, more.End) { More = more }),
                    ];
                });
                return Box()
                    .VirtualSpans(
                        _list,
                        marks,
                        static mark => mark.Key,
                        PlaceOf,
                        mark => mark.Get().Kind == TimelineMarkKind.More ? MoreButton(mark, row) : AppointmentBand(mark, row)
                    )
                    .On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => PressTime(KeyOf(row.Get()), e.LocalPosition.X));
            }

            private SpanPlace PlaceOf(TimelineMark mark)
            {
                float minute = _dayWidth.Get() / DayMinutes;
                return new SpanPlace(mark.Start * minute, (mark.End - mark.Start) * minute);
            }

            // An appointment's box in a row, one for each row it is in; all of them are selected together.
            private Element AppointmentBand(IReadOnlySignal<TimelineMark> mark, IReadOnlySignal<ScheduleTimelineRow<TKey>> row)
            {
                Computed<Appointment<TKey>> appointment = Computed.Create(() => mark.Get().Item.Appointment);
                Computed<bool> isSelected = Computed.Create(() => _s._selected.Get() is { } chosen && Keys.Equals(chosen.Key, appointment.Get().Key));
                Element box = Row().Focusable().TabStop(false);
                NodeHandle node = box.Node;
                Computed<float> room = RoomOf(mark);
                Element content = Look(box, mark, row, appointment, isSelected, room);
                _tree.AppendChild(node, content.Node);
                _s.Tell(box, SchedulePart.Appointment);
                if (_options.Appointment is null || _dress.ReusesLooks)
                {
                    StayInView(content, box, mark, room);
                }

                (ScheduleTimelineRowKind Kind, string Name) key = KeyOf(row.Get());
                Scope.OnCleanup(() =>
                {
                    _ = _marks.Remove(node);
                    AskStop();
                });
                _ = Effect.Create(() =>
                {
                    TimelineMark now = mark.Get();
                    _marks[node] = (key, now);
                    PlaceInRow(box, now.Item.Lane);
                });
                _ = Effect.Create(() =>
                {
                    _tree.SetPseudoState(node, PseudoState.Selected, isSelected.Get());
                    _tree.SetPartAccessibility(
                        node,
                        new AccessibilityInfo
                        {
                            Role = SemanticsRole.ListItem,
                            Name = _s.NameOf(appointment.Get()),
                            PositionInSet = mark.Get().Index + 1,
                            States = isSelected.Get() ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                        }
                    );
                });
                AskStop();
                FocusAwaited(key, mark.Get().Key, box);
                return box.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    e.StopPropagation();
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                    _s._selected.Set(appointment.Get());
                    if (e.ClickCount == 2)
                    {
                        _s.Request(appointment.Get());
                    }
                });
            }

            // The app's look fills the box. The theme's own dresses the box and gives the title, which stays at the visible start.
            private Element Look(
                Element box,
                IReadOnlySignal<TimelineMark> mark,
                IReadOnlySignal<ScheduleTimelineRow<TKey>> row,
                Computed<Appointment<TKey>> appointment,
                Computed<bool> isSelected,
                Computed<float> room
            )
            {
                if (_options.Appointment is not { } look)
                {
                    return Elements.Text(() => _s.TitleOf(appointment.Get())).TextTrimming(TextTrimming.End);
                }

                Element content = look(
                    new AppointmentLook<TKey>(
                        appointment,
                        isSelected,
                        true,
                        Computed.Create(() => mark.Get().Item.Span.ContinuesBefore),
                        Computed.Create(() => mark.Get().Item.Span.ContinuesAfter)
                    )
                    {
                        Resource = row.Get().Resource,
                        Band = _dress.ReusesLooks ? box : null,
                        Room = _dress.ReusesLooks ? room.Get : null,
                    }
                );
                return _dress.ReusesLooks ? content : content.FlexGrow(1).MinWidth(0);
            }

            // How much of a mark's box is in view, from its start or the first time in view: the end of the view does not count.
            private Computed<float> RoomOf(IReadOnlySignal<TimelineMark> mark) =>
                Computed.Create(() =>
                {
                    SpanPlace place = PlaceOf(mark.Get());
                    return Math.Max(0, place.Length - _dress.LaneGap - Math.Max(0, _inView.Get() - place.Start));
                });

            // Keeps the text of a box at the first time in view, and no wider than what is in view of the box: a pinned child wider than
            // that would be moved out at the start, with the first letters of the text.
            private void StayInView(Element text, Element box, IReadOnlySignal<TimelineMark> mark, Computed<float> room)
            {
                NodeHandle node = text.PinToSpanStart().Node;
                TimelineMark? placed = null;
                _ = Effect.Create(() =>
                {
                    TimelineMark now = mark.Get();
                    LayoutStyle style = _tree.WrittenStyleOf(box.Node);
                    float edges = style.Border.Left.Value + style.Border.Right.Value + style.Padding.Left.Value + style.Padding.Right.Value;
                    float most = Math.Max(0, room.Get() - edges);
                    float width = _tree.Nodes.GetRef(node).Layout.Rect.Width;

                    // A text that takes far less than the room, also when a selected one gets heavier, is not laid out at each step.
                    if (width > 0 && placed is { } last && last.Equals(now) && most > (width * 1.25f) + 8)
                    {
                        return;
                    }

                    placed = now;
                    _ = text.MaxWidth(most);
                });
            }

            private void PlaceInRow(Element element, int lane) =>
                _ = element.Margin(0, _dress.RowPadding + (lane * _dress.LaneHeight), _dress.LaneGap, 0).Height(_dress.LaneHeight - _dress.LaneGap);

            // The button of the appointments over the limit that overlap here, on the last line of the row.
            private Element MoreButton(IReadOnlySignal<TimelineMark> mark, IReadOnlySignal<ScheduleTimelineRow<TKey>> row)
            {
                Signal<bool> open = Signal.Create(false);
                DateOnly Day() => _s._dates.Get()[Math.Min((int)(mark.Get().Start / DayMinutes), _s._dates.Get().Count - 1)];
                Element text = Elements
                    .Text(() =>
                    {
                        PrimitiveStrings strings = _s._strings.Get();
                        TimelineMark now = mark.Get();
                        int count = now.More.Appointments.Count;
                        return PlaceOf(now).Length < LeastMore ? strings.AvatarGroupCountLabel(count) : strings.ScheduleMoreLabel(count);
                    })
                    .TextTrimming(TextTrimming.End);
                Element button = (_dress.More?.Invoke(text) ?? Box(text)).Focusable().TabStop(false);
                StayInView(text, button, mark, RoomOf(mark));
                NodeHandle node = button.Node;
                (ScheduleTimelineRowKind Kind, string Name) key = KeyOf(row.Get());
                Scope.OnCleanup(() =>
                {
                    _ = _marks.Remove(node);
                    AskStop();
                });
                _ = Effect.Create(() =>
                {
                    _marks[node] = (key, mark.Get());
                    PlaceInRow(button, row.Get().Lanes - 1);
                });
                _ = Effect.Create(() =>
                {
                    PrimitiveStrings strings = _s._strings.Get();
                    string name = strings.CalendarDayLabel(
                        strings.ScheduleMoreLabel(mark.Get().More.Appointments.Count),
                        _s.Format("yMMMMEEEEd", Day())
                    );
                    _tree.SetPartAccessibility(node, Roles.Button with { Name = name });
                });
                AskStop();
                FocusAwaited(key, mark.Get().Key, button);
                _ = button.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    e.StopPropagation();
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                    open.Set(true);
                });

                // In the popup, one of whole days is a band, and another a line with its time.
                Computed<IReadOnlyList<ScheduleSegment<TKey>>> all = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                    [
                        .. mark.Get()
                            .More.Appointments.Select(static one => new ScheduleSegment<TKey>(one, 0, 1, 0, one.AllDay ? 0 : 1, 0, 1, false, false)),
                    ]
                );
                return WithButtonKeys(button, acceptsEnter: true).Flyout(open, () => _s.PopupList(Day(), all, open));
            }

            // Under the rows, once for all of them: the lines of the times, which move with the time and are drawn again only as a day
            // takes another width.
            private Element Under()
            {
                Element lines = Box();
                _dress.TimelineLines?.Invoke(lines, Computed.Create(() => (_dayWidth.Get(), !_wholeDays)));
                _ = Effect.Create(() =>
                {
                    float width = _list.Scroll.Viewport.Get().Width + _dayWidth.Get();
                    _s.SetPlace(lines.Node, NoInset, Length.Px(width), Length.Percent(1));
                });
                _ = Effect.Create(() =>
                {
                    float day = _dayWidth.Get();
                    float at = StartOfTime();
                    _tree.SetTransform(lines.Node, Matrix3x2.CreateTranslation(at > 0 ? at : at % day, 0));
                });
                return Layer(lines);
            }

            // Over the rows, but not over the columns beside the time nor the heads: the slot, and the line of now.
            private Element Over()
            {
                Element slot = Box().Focusable().HitTestVisible(false);
                _s._slot = slot.Node;
                _s.Tell(slot, SchedulePart.Slot);
                _ = slot.AccessibleOwner(_owner);
                _ = Effect.Create(SizeSlot);
                _ = Effect.Create(MoveSlot);
                _ = Effect.Create(NameSlot);
                Element range = Elements.Row(Elements.Show(Computed.Create(() => (_s._traced.Get() ?? _s._stretched.Get()) is not null), RangeBox));
                _ = Effect.Create(PlaceStretch);
                Element target = Elements.Row(Elements.Show(_s._dragging, TargetBox));
                _s.Fill(range.Node);
                _s.Fill(target.Node);
                _tree.SetPartAccessibility(range.Node, new AccessibilityInfo { Excluded = true });
                _tree.SetPartAccessibility(target.Node, new AccessibilityInfo { Excluded = true });
                if (_wholeDays || !_options.ShowNow)
                {
                    return Layer(range, target, slot);
                }

                Element now = Box().HitTestVisible(false);
                _s.SetPlace(now.Node, NoInset, Length.Px(0), Length.Percent(1));
                _tree.SetPartAccessibility(now.Node, new AccessibilityInfo { Excluded = true });
                _s.Tell(now, SchedulePart.TimelineNow);
                _ = Effect.Create(() =>
                {
                    int day = IndexOf(_s._dates.Get(), _s._today.Get());
                    _tree.SetVisibility(now.Node, day >= 0 ? Visibility.Visible : Visibility.Hidden);
                    float at = (day + ((float)_s._minute.Get() / DayMinutes)) * _dayWidth.Get();
                    _tree.SetTransform(now.Node, Matrix3x2.CreateTranslation(StartOfTime() + at, 0));
                });
                return Layer(range, target, now, slot);
            }

            private static EdgeInsets<LengthPercentageAuto> NoInset =>
                new(LengthPercentageAuto.Px(0), LengthPercentageAuto.Px(0), LengthPercentageAuto.Auto, LengthPercentageAuto.Auto);

            // A box over what shows of the time, which its content does not leave and the pointer goes through.
            private Element Layer(params Element[] content)
            {
                Element layer = Row(content).Overflow(Overflow.Clip, Overflow.Clip).HitTestVisible(false);
                _ = Effect.Create(() => layer.Absolute(left: FrozenWidth(), top: HeadHeight, right: 0, bottom: 0));
                return layer;
            }

            // The width of the columns beside the time while they stay in place.
            private float FrozenWidth() => _cells.Frozen.Get() > 0 ? _beside.Get() : 0;

            // Where the first time shown starts in the layers.
            private float StartOfTime() => _beside.Get() - FrozenWidth() - _list.Scroll.Offset.Get().X;
        }
    }
}
