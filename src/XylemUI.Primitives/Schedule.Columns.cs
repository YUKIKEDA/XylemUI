using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The schedule with a column for each resource in each of its days (design §13.1, "予定表の列の表示"): its heads, the row of the
/// appointments of whole days, and the hours. Its keys and its focus are in Schedule.Columns.Keys.cs.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private readonly Computed<bool> _isColumns;

        // The columns with every group open, so that a group that folds places no appointment again, and those shown.
        private readonly Computed<ScheduleColumnLayout<TKey>> _columnsPlaced;
        private readonly Computed<ScheduleColumnLayout<TKey>> _columnsShown;

        // The width of a column while there are columns of resources.
        private readonly Signal<IReadOnlySignal<float>?> _columnWidth = Signal.Create<IReadOnlySignal<float>?>(null);

        private ScheduleColumnLayout<TKey> PlaceColumns() =>
            ScheduleColumnLayout<TKey>.Create(_timelineGiven.Get(), _options.Resources?.Invoke() ?? [], _dates.Get(), _options.ResourceLayout, Least);

        // One grid for each view: another view has widths of its own, and opens at its own day.
        private Element ColumnsGrid()
        {
            Computed<IReadOnlyList<ScheduleView>> views = Computed.Create<IReadOnlyList<ScheduleView>>(() =>
                _view.Get() is { HasResourceColumns: true } view ? [view] : []
            );
            return Column().For(views, static view => view, _ => new ColumnGrid(this).Build()).FlexGrow(1).FlexShrink(1).MinHeight(0);
        }

        // The columns of one view: the heads and the row of whole days over them, and a list of one row, as tall as the day.
        private sealed partial class ColumnGrid : ResourceGrid
        {
            private readonly ScheduleState<TKey> _s;
            private readonly ScheduleOptions<TKey> _options;
            private readonly ScheduleDress _dress;
            private readonly UiTree _tree;
            private readonly VirtualListState _list = new();
            private readonly Computed<float> _width;
            private readonly VirtualColumns _cells;
            private readonly Computed<IReadOnlyList<ScheduleColumnRun<TKey>>> _columns;
            private readonly Computed<IReadOnlyList<ScheduleColumnRun<TKey>>> _lines;
            private readonly Element _heading;
            private readonly Element _allDay;

            // The index of each line shown, by what it stands for.
            private readonly Dictionary<(ScheduleTimelineRowKind Kind, string Name), int> _lineOf = [];

            public ColumnGrid(ScheduleState<TKey> schedule)
            {
                (_s, _options, _dress, _tree) = (schedule, schedule._options, schedule._dress, schedule._tree);
                _width = Computed.Create(() => Layout.WidthIn(_list.Scroll.Viewport.Get().Width, _options.ResourceMinWidth));
                _columns = Computed.Create<IReadOnlyList<ScheduleColumnRun<TKey>>>(() =>
                {
                    ScheduleColumnLayout<TKey> layout = Layout;
                    _lineOf.Clear();
                    for (int i = 0; i < layout.Lines.Length; i++)
                    {
                        _lineOf[IdOf(layout.Lines[i])] = i;
                    }

                    var columns = new ScheduleColumnRun<TKey>[layout.Count];
                    for (int i = 0; i < columns.Length; i++)
                    {
                        (int line, int day) = layout.At(i);
                        columns[i] = ScheduleColumnRun<TKey>.Of(layout, new ScheduleHeading(i, 1, line, day));
                    }

                    return columns;
                });
                _lines = Runs(static layout => layout.LineHeadings());
                _slotLine = Signal.Create<(ScheduleTimelineRowKind Kind, string Name)>(default);
                _slotAt = Computed.Create(SlotColumn);
                _syncStop = SyncStop;

                // The hours' columns are the list's own: the last ones made on it, after the heads'.
                _heading = Headings();
                _allDay = AllDay();
                _cells = Widths(_columns);
            }

            private ScheduleColumnLayout<TKey> Layout => _s._columnsShown.Get();

            private float DetailHeight => _options.ResourceHeader is null && _options.ResourceColumns.Count > 0 ? _dress.ResourceDetailHeight : 0;

            public static (ScheduleTimelineRowKind Kind, string Name) IdOf(ScheduleLine<TKey> line) =>
                line.Folded > 0 ? (ScheduleTimelineRowKind.Group, line.Group!)
                : line.Resource is { } resource ? (ScheduleTimelineRowKind.Resource, resource.Key)
                : (ScheduleTimelineRowKind.Unassigned, string.Empty);

            public Element Build()
            {
                _s._rows = this;
                _s._columnWidth.Set(_width);
                Scope.OnCleanup(() =>
                {
                    _gone = true;
                    if (_s._rows == this)
                    {
                        _s._rows = null;
                        _s._columnWidth.Set(null);
                    }
                });

                Element grid = Column(_heading.FlexShrink(0), _allDay.FlexShrink(0), Body());
                _ = Effect.Create(SyncHeads);
                _ = Effect.Create(() =>
                {
                    _ = _columns.Get();
                    _ = _s._selected.Get();
                    _ = _s._taken.Get();
                    AskStop();
                });
                return grid.FlexGrow(1).FlexShrink(1).MinHeight(0);
            }

            private Element Headings()
            {
                Element days = HeadRow(
                    Runs(static layout => layout.DayHeadings()),
                    static run => (run.At.Line == 0 ? default : IdOf(run.Line), run.Date),
                    MakeDayHead,
                    _dress.DayHeadHeight
                );
                Element groups = Show(Computed.Create(() => Array.Exists(Layout.Lines, static line => line.Group is not null)), () =>
                    HeadRow(
                        Runs(static layout => layout.GroupHeadings()),
                        static run => (run.Line.Group ?? string.Empty, run.Day),
                        MakeGroupHead,
                        _dress.ResourceHeadHeight
                    )
                );
                Element lines = HeadRow(_lines, static run => (IdOf(run.Line), run.Day), MakeLineHead, _dress.ResourceHeadHeight + DetailHeight);
                bool daysFirst = _s._dates.Get().Count == 1 || _options.ResourceLayout == ScheduleResourceLayout.DaysFirst;
                Element heads = daysFirst ? Column(days, groups, lines) : Column(groups, lines, days);
                _s.Tell(heads, SchedulePart.Header);
                return heads;
            }

            private Computed<IReadOnlyList<ScheduleColumnRun<TKey>>> Runs(Func<ScheduleColumnLayout<TKey>, ScheduleHeading[]> headings) =>
                Computed.Create<IReadOnlyList<ScheduleColumnRun<TKey>>>(() =>
                {
                    ScheduleColumnLayout<TKey> layout = Layout;
                    return [.. headings(layout).Select(at => ScheduleColumnRun<TKey>.Of(layout, at))];
                });

            // The columns of the list, each as wide as its run.
            private VirtualColumns Widths(Computed<IReadOnlyList<ScheduleColumnRun<TKey>>> runs)
            {
                var columns = new VirtualColumns(_list);
                _ = Effect.Create(() =>
                {
                    float width = _width.Get();
                    columns.SetWidths([.. runs.Get().Select(run => run.At.Columns * width)]);
                });
                return columns;
            }

            // A row over the list, which moves across with it, beside the room of the hours' labels.
            private Element HeadRow<THead>(
                Computed<IReadOnlyList<ScheduleColumnRun<TKey>>> runs,
                Func<ScheduleColumnRun<TKey>, THead> key,
                Func<IReadOnlySignal<ScheduleColumnRun<TKey>>, Element> make,
                float height
            )
                where THead : notnull
            {
                Element cells = Box().VirtualCells(Widths(runs), runs, key, make);
                _tree.SetPartAccessibility(cells.Node, Roles.Group);
                return Across(Box().Width(_dress.AxisWidth).FlexShrink(0), cells).Height(height);
            }

            private Element Across(Element label, Element cells, Element? over = null)
            {
                _ = Effect.Create(() => _tree.SetTransform(cells.Node, Matrix3x2.CreateTranslation(-_list.Scroll.Offset.Get().X, 0)));
                Element shown = Box(cells).FlexGrow(1).MinWidth(0).Overflow(Overflow.Clip, Overflow.Clip);
                if (over is { } layers)
                {
                    _tree.AppendChild(shown.Node, layers.Node);
                }

                return Row(label, shown);
            }

            // Tells the theme a head or a column, and whether the days or the resources, whichever come first, start anew at it.
            private void TellEdge(Element node, IReadOnlySignal<ScheduleColumnRun<TKey>> run) =>
                _dress.ResourceEdge?.Invoke(
                    node,
                    Computed.Create(() =>
                    {
                        ScheduleHeading at = run.Get().At;
                        return run.Get().Line.Places.Timed.Length > 1
                            && (_options.ResourceLayout == ScheduleResourceLayout.DaysFirst ? at.Line : at.Day) == 0;
                    })
                );

            // The head of a day, whose text stays in view while its columns do.
            private Element MakeDayHead(IReadOnlySignal<ScheduleColumnRun<TKey>> run)
            {
                Element head = _s.DayHead(run.Get().Date, out Element content).Height(_dress.DayHeadHeight);
                _ = content.PinToSpanStart();
                DateOnly date = run.Get().Date;
                _dress.ResourceDay?.Invoke(head, Computed.Create(() => _s._today.Get() == date));
                TellEdge(head, run);
                return head;
            }

            // The head of a group, which a press, Enter, and Space fold and open in every day; a blank over those in none.
            private Element MakeGroupHead(IReadOnlySignal<ScheduleColumnRun<TKey>> run)
            {
                if (run.Get().Line.Group is not { } group)
                {
                    Element blank = Box().Height(_dress.ResourceHeadHeight);
                    _tree.SetPartAccessibility(blank.Node, new AccessibilityInfo { Excluded = true });
                    TellEdge(blank, run);
                    return blank;
                }

                Computed<bool> folded = Computed.Create(() => run.Get().Line.Folded > 0);
                Element name = Elements.Text(group).TextTrimming(TextTrimming.End);

                // How many columns it has is under it, where a resource's head is: one column has no room for both.
                Element content = (_dress.Group?.Invoke(name, Elements.Text(string.Empty), folded) ?? Row(name))
                    .MinWidth(0)
                    .FlexShrink(1)
                    .PinToSpanStart();
                Element head = Row(content)
                    .Height(_dress.ResourceHeadHeight)
                    .Focusable()
                    .OnClick(() => Fold(group, !folded.Get()))
                    .OnExpand(() => Fold(group, false))
                    .OnCollapse(() => Fold(group, true));
                _s.Tell(head, SchedulePart.ResourceGroup);
                TellEdge(head, run);
                _ = Effect.Create(() =>
                {
                    PrimitiveStrings strings = _s._strings.Get();
                    (int resources, int appointments) = CountsOf(run.Get());
                    string counts = strings.CalendarDayLabel(strings.ScheduleResourceCountLabel(resources), strings.ScheduleCountLabel(appointments));
                    _tree.SetPartAccessibility(
                        head.Node,
                        new AccessibilityInfo
                        {
                            Role = SemanticsRole.Group,
                            Name = strings.CalendarDayLabel(group, counts),
                            States = folded.Get() ? SemanticsStates.Expandable : SemanticsStates.Expandable | SemanticsStates.Expanded,
                        }
                    );
                });
                TakeHead((group, run.Get().Day), head.Node);
                return WithButtonKeys(head, acceptsEnter: true);
            }

            // How many resources a group has, and how many appointments in the days its head is over; one of two of them counts once.
            private (int Resources, int Appointments) CountsOf(ScheduleColumnRun<TKey> run)
            {
                int resources = 0;
                int only = run.Day;
                var keys = new HashSet<TKey>();
                foreach (ScheduleLine<TKey> line in Layout.Lines)
                {
                    if (line.Group != run.Line.Group)
                    {
                        continue;
                    }

                    resources += Math.Max(line.Folded, 1);
                    foreach (ScheduleSegment<TKey> bar in line.Places.AllDay)
                    {
                        if (only < 0 || Covers(bar, only))
                        {
                            _ = keys.Add(bar.Appointment.Key);
                        }
                    }

                    for (int day = 0; day < line.Places.Timed.Length; day++)
                    {
                        if (only < 0 || day == only)
                        {
                            keys.UnionWith(line.Places.Timed[day].Select(static part => part.Appointment.Key));
                        }
                    }
                }

                return (resources, keys.Count);
            }

            private void Fold(string group, bool fold)
            {
                var folded = new HashSet<string>(_s._collapsed.Peek());
                if (fold ? folded.Add(group) : folded.Remove(group))
                {
                    _s._collapsed.Set(folded);
                }
            }

            // The head of a resource: the app's, or its name over the texts of its columns. The lists under it are read with them.
            private Element MakeLineHead(IReadOnlySignal<ScheduleColumnRun<TKey>> run)
            {
                Element content;
                if (run.Get().Line.Resource is { } resource && _options.ResourceHeader is { } look)
                {
                    content = look(resource);
                }
                else if (run.Get().Line.Folded > 0)
                {
                    content = Elements.Text(() => _s._strings.Get().ScheduleResourceCountLabel(run.Get().Line.Folded)).TextTrimming(TextTrimming.End);
                    _s.Tell(content, SchedulePart.ResourceDetail);
                }
                else
                {
                    Element name = Elements.Text(() => TitleOf(run.Get().Line)).TextTrimming(TextTrimming.End);
                    if (DetailHeight > 0)
                    {
                        Element detail = Elements.Text(() => string.Join(" · ", DetailsOf(run.Get().Line))).TextTrimming(TextTrimming.End);
                        _s.Tell(detail, SchedulePart.ResourceDetail);
                        content = Column(name, detail);
                    }
                    else
                    {
                        content = Column(name);
                    }
                }

                Element head = Row(content.MinWidth(0).FlexShrink(1).PinToSpanStart()).Height(_dress.ResourceHeadHeight + DetailHeight);
                _tree.SetPartAccessibility(head.Node, new AccessibilityInfo { Excluded = true });
                _s.Tell(head, SchedulePart.ResourceHeader);
                TellEdge(head, run);
                return head;
            }

            private string TitleOf(ScheduleLine<TKey> line) =>
                line.Folded > 0 ? string.Empty
                : line.Resource is { } resource ? resource.Name
                : _s._strings.Get().ScheduleUnassignedLabel;

            // The columns' texts that a resource has, each after its head.
            private IEnumerable<string> DetailsOf(ScheduleLine<TKey> line)
            {
                if (line.Resource is not { } resource)
                {
                    yield break;
                }

                foreach (ScheduleResourceColumn column in _options.ResourceColumns)
                {
                    if (column.Text(resource) is { Length: > 0 } text)
                    {
                        yield return column.Header.Length > 0 ? $"{column.Header} {text}" : text;
                    }
                }
            }

            // The row of the appointments of whole days: a list for each resource, in each day where its days are apart.
            private Element AllDay()
            {
                Element label = Box(Elements.Text(() => _s._strings.Get().ScheduleAllDayLabel)).Width(_dress.AxisWidth).FlexShrink(0);
                _s.Tell(label, SchedulePart.AllDayLabel);
                _tree.SetPartAccessibility(label.Node, new AccessibilityInfo { Excluded = true });
                Computed<float> height = Computed.Create(() =>
                {
                    int rows = Layout.Lines.Max(static line => (int?)line.Places.AllDayRows) ?? 0;
                    return (rows > AllDayLines ? AllDayLines + 1 : Math.Max(rows, 1)) * _dress.AllDayHeight;
                });
                Element cells = Box().VirtualCells(Widths(_lines), _lines, static run => (IdOf(run.Line), run.Day), run => AllDayCell(run, height));
                _tree.SetPartAccessibility(cells.Node, Roles.Group);
                Element row = Across(label, cells, Layers(allDay: true));
                _ = Effect.Create(() => row.Height(height.Get()));
                _s.Tell(row, SchedulePart.AllDayRow);
                return row;
            }

            private Element AllDayCell(IReadOnlySignal<ScheduleColumnRun<TKey>> run, Computed<float> height)
            {
                // The first day of the cell, and how many it has.
                Computed<(int First, int Count)> days = Computed.Create(() =>
                    run.Get().Day is int day and >= 0 ? (day, 1) : (0, run.Get().At.Columns)
                );
                if (run.Get().Line.Folded > 0)
                {
                    Element closed = Row(BusyDayBars(run, days));
                    _ = Effect.Create(() => closed.Height(height.Get()));
                    TellEdge(closed, run);
                    return closed;
                }

                Computed<ScheduleSegment<TKey>[]> all = Computed.Create(() =>
                {
                    (int first, int count) = days.Get();
                    return run.Get().Line.Places.AllDay.Where(bar => bar.Day >= first && bar.Day < first + count).ToArray();
                });
                Computed<IReadOnlyList<ScheduleSegment<TKey>>> shown = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                    [.. all.Get().Where(static bar => bar.Lane < AllDayLines)]
                );
                Element bars = Boxes(IdOf(run.Get().Line), shown, allDay: true, (node, at) =>
                {
                    (int first, int count) = days.Get();
                    var inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Percent((at.Day - first) / (float)count),
                        LengthPercentageAuto.Px(at.Lane * _dress.AllDayHeight),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    );
                    _s.SetPlace(node, inset, Length.Percent(at.Days / (float)count), Length.Px(_dress.AllDayHeight));
                });
                _ = Effect.Create(() =>
                {
                    ScheduleColumnRun<TKey> now = run.Get();
                    PrimitiveStrings strings = _s._strings.Get();
                    string name = strings.CalendarDayLabel(strings.ScheduleAllDayLabel, TitleOf(now.Line));
                    if (now.Day >= 0 && now.Line.Places.Timed.Length > 1)
                    {
                        name = strings.CalendarDayLabel(name, _s.Format("yMMMMEEEEd", now.Date));
                    }

                    int count = shown.Get().Count;
                    var list = new AccessibilityInfo
                    {
                        Role = SemanticsRole.List,
                        Name = name,
                        SizeOfSet = count,
                    };
                    _tree.SetPartAccessibility(bars.Node, count == 0 ? new AccessibilityInfo { Excluded = true } : list);
                });

                // A button under the last line of each day that has more.
                Computed<IReadOnlyList<int>> each = Computed.Create<IReadOnlyList<int>>(() =>
                    [.. Enumerable.Range(days.Get().First, days.Get().Count)]
                );
                Element more = Row()
                    .For(
                        each,
                        static day => day,
                        day =>
                        {
                            int at = day.Get();
                            Computed<IReadOnlyList<ScheduleSegment<TKey>>> covering = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                                [.. all.Get().Where(bar => Covers(bar, at))]
                            );
                            Computed<int> hidden = Computed.Create(() => covering.Get().Count(static bar => bar.Lane >= AllDayLines));
                            return Box(Show(Computed.Create(() => hidden.Get() > 0), () => More(at, hidden, covering)))
                                .FlexGrow(1)
                                .FlexBasis(0)
                                .MinWidth(0)
                                .Padding(0, AllDayLines * _dress.AllDayHeight, 0, 0);
                        }
                    );
                _s.Fill(more.Node);
                Element cell = Row(more, bars).On(PointerEventKind.Click, EventPhase.Bubble, PressDay);
                _ = Effect.Create(() => cell.Height(height.Get()));
                TellEdge(cell, run);
                return cell;
            }

            private Element More(int day, Computed<int> hidden, Computed<IReadOnlyList<ScheduleSegment<TKey>>> all)
            {
                Signal<bool> open = Signal.Create(false);
                Element text = Elements.Text(() => _s._strings.Get().ScheduleMoreLabel(hidden.Get())).TextTrimming(TextTrimming.End);
                Element button = (_dress.More?.Invoke(text) ?? Box(text)).Height(_dress.AllDayHeight).Focusable().OnClick(() => open.Set(true));
                _tree.SetPartAccessibility(button.Node, Roles.Button);
                return WithButtonKeys(button, acceptsEnter: true).Flyout(open, () => _s.PopupList(_s._dates.Get()[day], all, open));
            }

            // The hours: their labels, which move down with the list, the list, and the slot over it.
            private Element Body()
            {
                float height = 24 * _options.HourHeight;
                var labels = new Element[24];
                for (int hour = 0; hour < labels.Length; hour++)
                {
                    labels[hour] = Box(_s.HourLabel(new TimeOnly(hour, 0))).Height(_options.HourHeight).FlexShrink(0);
                }

                Element axis = Column(labels).Height(height).FlexShrink(0);
                _tree.SetPartAccessibility(axis.Node, new AccessibilityInfo { Excluded = true });
                _ = Effect.Create(() => _tree.SetTransform(axis.Node, Matrix3x2.CreateTranslation(0, -_list.Scroll.Offset.Get().Y)));
                Element clip = Column(axis).Width(_dress.AxisWidth).FlexShrink(0).MinHeight(0).Overflow(Overflow.Clip, Overflow.Clip);

                Signal<IReadOnlyList<int>> one = Signal.Create<IReadOnlyList<int>>([0]);
                Element rows = Box()
                    .Overflow(Overflow.Scroll, Overflow.Scroll)
                    .VirtualFor(
                        one,
                        static row => row,
                        hours =>
                        {
                            Element cells = Box()
                                .VirtualCells(_cells, _columns, static run => (IdOf(run.Line), run.At.Day), HoursCell)
                                .Height(height);
                            _s.Tell(cells, SchedulePart.Days);

                            // Each list has its place among all the columns, those not made too.
                            _ = Effect.Create(() => _tree.SetPartAccessibility(cells.Node, Roles.Group with { SizeOfSet = _columns.Get().Count }));
                            return cells;
                        },
                        _list,
                        new VirtualOptions
                        {
                            Axis = ScrollAxis.Vertical,
                            ExtentOf = _ => height,
                            AccessibleItem = static _ => Roles.Group,
                        }
                    );
                _s._body = rows.Node;
                _s.Tell(rows, SchedulePart.Body);
                _tree.SetPartAccessibility(rows.Node, new AccessibilityInfo { Role = SemanticsRole.ScrollViewer });
                _list.Scroll.ScrollTo(new Vector2(OpensAt(), MinuteOf(_options.InitialTime) * _options.HourHeight / 60));

                // Over the columns, so that its focus ring shows on an appointment too; the pointer goes through it.
                Element slot = Box().Focusable().HitTestVisible(false);
                _s._slot = slot.Node;
                _s.Tell(slot, SchedulePart.Slot);
                _ = slot.AccessibleOwner(_owner);
                _ = Effect.Create(SizeSlot);
                _ = Effect.Create(MoveSlot);
                _ = Effect.Create(NameSlot);
                if (_s.OpensNew)
                {
                    // The slot has the focus during a trace, whose times show where it is.
                    _ = Effect.Create(() => _tree.SetOpacity(slot.Node, _s._traced.Get() is null ? 1 : 0));
                }

                Element over = Row(slot).Overflow(Overflow.Clip, Overflow.Clip).HitTestVisible(false).Absolute(left: 0, top: 0, right: 0, bottom: 0);
                Element layers = Row(Layers(allDay: false)).Overflow(Overflow.Clip, Overflow.Clip).Absolute(left: 0, top: 0, right: 0, bottom: 0);
                Element body = Row(rows.FlexGrow(1).FlexShrink(1).MinWidth(0).MinHeight(0), layers, over).FlexGrow(1).MinWidth(0).MinHeight(0);
                return Row(clip, body).FlexGrow(1).FlexShrink(1).MinHeight(0);
            }

            // The first column of the date shown, where its days are apart. The columns have their least width until the view's is known:
            // a wider one has all of them in it, and does not scroll.
            private float OpensAt()
            {
                ScheduleColumnLayout<TKey> layout = Layout;
                int day = Math.Max(IndexOf(layout.Dates, _s._date.Peek()), 0);
                return _options.ResourceLayout == ScheduleResourceLayout.DaysFirst ? layout.ColumnOf(0, day) * _options.ResourceMinWidth : 0;
            }

            // The hours of a column: its appointments, a list named by the resource and the day, and the line of now while it is today;
            // for a folded group, the times it is busy.
            private Element HoursCell(IReadOnlySignal<ScheduleColumnRun<TKey>> run)
            {
                (ScheduleTimelineRowKind Kind, string Name) id = IdOf(run.Get().Line);
                Element content = id.Kind == ScheduleTimelineRowKind.Group ? BusyBars(run) : HoursList(run, id);
                Element now = Box().HitTestVisible(false);
                _tree.SetPartAccessibility(now.Node, new AccessibilityInfo { Excluded = true });
                _s.Tell(now, SchedulePart.Now);
                _ = Effect.Create(() =>
                {
                    bool shown = _options.ShowNow && _s._today.Get() == run.Get().Date;
                    _tree.SetVisibility(now.Node, shown ? Visibility.Visible : Visibility.Hidden);
                    if (shown)
                    {
                        _s.SetPlace(now.Node, 0, (float)_s._minute.Get() / DayMinutes, 1, 0);
                    }
                });
                Element cell = Row(content, now);
                TellEdge(cell, run);
                return cell;
            }

            private Element HoursList(IReadOnlySignal<ScheduleColumnRun<TKey>> run, (ScheduleTimelineRowKind Kind, string Name) id)
            {
                int day = run.Get().At.Day;
                Computed<IReadOnlyList<ScheduleSegment<TKey>>> parts = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                    run.Get().Line.Places.Timed[day]
                );
                Element list = Boxes(id, parts, allDay: false, _s._placeTimed);
                DateOnly named = run.Get().Date;
                _ = Effect.Create(() =>
                {
                    ScheduleColumnRun<TKey> now = run.Get();
                    if (now.Date != named)
                    {
                        // Another list for assistive technology, as the columns of the days alone.
                        named = now.Date;
                        _tree.RenewAccessibility(list.Node);
                    }

                    _tree.SetPartAccessibility(
                        list.Node,
                        new AccessibilityInfo
                        {
                            Role = SemanticsRole.List,
                            Name = NameOf(now, _short.Get() == (id, day)),
                            PositionInSet = now.At.Column + 1,
                            SizeOfSet = parts.Get().Count,
                        }
                    );
                });
                Own((id, day), list);
                return list.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                    PressTime(id, day, (int)(e.LocalPosition.Y / _options.HourHeight * 60), e.ClickCount)
                );
            }

            // The name, the day where there are more, how many appointments, and the texts of the resource's columns. Of another day of
            // the same resource, the day and how many alone.
            private string NameOf(ScheduleColumnRun<TKey> run, bool isShort)
            {
                PrimitiveStrings strings = _s._strings.Get();
                string name = strings.ScheduleCountLabel(run.Line.CountOf(run.At.Day));
                if (run.Line.Places.Timed.Length > 1)
                {
                    name = strings.CalendarDayLabel(_s.Format("yMMMMEEEEd", run.Date), name);
                }

                if (isShort)
                {
                    return name;
                }

                name = strings.CalendarDayLabel(TitleOf(run.Line), name);
                foreach (string detail in DetailsOf(run.Line))
                {
                    name = strings.CalendarDayLabel(name, detail);
                }

                return name;
            }

            private Element BusyBars(IReadOnlySignal<ScheduleColumnRun<TKey>> run)
            {
                Computed<IReadOnlyList<(float Start, float End)>> bars = Computed.Create<IReadOnlyList<(float Start, float End)>>(() =>
                    run.Get().Line.Busy is { Length: > 0 } busy ? busy[run.Get().At.Day] : []
                );
                Element strip = Box()
                    .For(
                        bars,
                        static bar => bar.Start,
                        bar =>
                        {
                            Element band = Box();
                            _s.Tell(band, SchedulePart.ResourceBusy);
                            _ = Effect.Create(() =>
                            {
                                (float start, float end) = bar.Get();
                                var inset = new EdgeInsets<LengthPercentageAuto>(
                                    LengthPercentageAuto.Px((_width.Get() - _dress.BusyHeight) / 2),
                                    LengthPercentageAuto.Percent(start / DayMinutes),
                                    LengthPercentageAuto.Auto,
                                    LengthPercentageAuto.Auto
                                );
                                _s.SetPlace(band.Node, inset, Length.Px(_dress.BusyHeight), Length.Percent((end - start) / DayMinutes));
                            });
                            return band;
                        }
                    );
                _s.Fill(strip.Node);

                // It names no appointment: those are read once the group is open.
                _tree.SetPartAccessibility(strip.Node, new AccessibilityInfo { Excluded = true });
                return strip;
            }

            // The whole days a folded group has an appointment in, across its columns in the first line of their row.
            private Element BusyDayBars(IReadOnlySignal<ScheduleColumnRun<TKey>> run, Computed<(int First, int Count)> days)
            {
                Computed<IReadOnlyList<(int First, int Count)>> bars = Computed.Create<IReadOnlyList<(int First, int Count)>>(() =>
                {
                    (int first, int count) = days.Get();
                    return
                    [
                        .. run.Get()
                            .Line.BusyDays.Select(bar =>
                            {
                                int start = Math.Max(bar.First, first);
                                return (First: start, Count: Math.Min(bar.First + bar.Count, first + count) - start);
                            })
                            .Where(static bar => bar.Count > 0),
                    ];
                });
                Element strip = Box()
                    .For(
                        bars,
                        static bar => bar.First,
                        bar =>
                        {
                            Element band = Box();
                            _s.Tell(band, SchedulePart.ResourceBusy);
                            _ = Effect.Create(() =>
                            {
                                (int first, int count) = days.Get();
                                (int start, int covered) = bar.Get();
                                var inset = new EdgeInsets<LengthPercentageAuto>(
                                    LengthPercentageAuto.Percent((start - first) / (float)count),
                                    LengthPercentageAuto.Px((_dress.AllDayHeight - _dress.BusyHeight) / 2),
                                    LengthPercentageAuto.Auto,
                                    LengthPercentageAuto.Auto
                                );
                                _s.SetPlace(band.Node, inset, Length.Percent(covered / (float)count), Length.Px(_dress.BusyHeight));
                            });
                            return band;
                        }
                    );
                _s.Fill(strip.Node);

                // As the bars of the times: the group's head says how many there are.
                _tree.SetPartAccessibility(strip.Node, new AccessibilityInfo { Excluded = true });
                return strip;
            }

            // The boxes of a column's appointments, filling it; one whose appointment left takes one that came.
            private Element Boxes(
                (ScheduleTimelineRowKind Kind, string Name) line,
                Computed<IReadOnlyList<ScheduleSegment<TKey>>> parts,
                bool allDay,
                Action<NodeHandle, ScheduleSegment<TKey>> place
            )
            {
                var rows = new ScheduleRows<TKey>();
                Computed<IReadOnlyList<ScheduleSegment<TKey>>> made = Computed.Create<IReadOnlyList<ScheduleSegment<TKey>>>(() =>
                    _s.InRows(rows, [.. parts.Get()])
                );
                void Place(NodeHandle node, ScheduleSegment<TKey> at)
                {
                    _lineAt[node] = line;
                    place(node, at);
                    TakeAwaited(node, line, at);
                }

                Element boxes = Box()
                    .For(
                        made,
                        part => rows.Of(part.Appointment.Key),
                        part =>
                        {
                            Element box = _s.AppointmentBox(part, parts, allDay, Place);
                            NodeHandle node = box.Node;
                            rows.Made(part.Get().Appointment.Key, node);
                            Scope.OnCleanup(() =>
                            {
                                _ = _lineAt.Remove(node);
                                AskStop();
                            });
                            return box;
                        }
                    );
                _s.Fill(boxes.Node);
                return boxes;
            }
        }
    }
}
