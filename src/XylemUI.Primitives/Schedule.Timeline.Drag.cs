using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The drag in the schedule's timeline (row SC9, design §13.1, "予定表のタイムライン", "選択とドラッグ"): an appointment moves along the
/// time and to another row, its left and right edges change its length, and a press on a free time of a row traces a new appointment
/// of that row. The press, the moves, and the release are the schedule's (Schedule.Drag.cs); this part knows the rows and the time.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private sealed partial class TimelineRows
        {
            // The box that shows where the appointment would go, and the times traced, each placed once a drag changes its cell and
            // moved with the scroll.
            private readonly Signal<(int Row, float Start, float End)> _targetAt = Signal.Create((0, 0f, 0f));
            private readonly Signal<(int Row, float Start, float End)> _rangeAt = Signal.Create((0, 0f, 0f));

            /// <summary>
            /// Arms a drag from a press on an appointment's box or on a free time of a row.
            /// </summary>
            /// <param name="e">The press.</param>
            /// <returns>Whether the press was the timeline's.</returns>
            public bool Arm(in PointerEvent e)
            {
                for (NodeHandle node = e.TargetNode; !node.IsNone && node != _s._body; node = _tree.Nodes.GetRef(node).Parent)
                {
                    if (_marks.TryGetValue(node, out var at))
                    {
                        if (at.Mark.Kind != TimelineMarkKind.Appointment || !_s.CanMove(at.Mark.Item.Appointment))
                        {
                            return false;
                        }

                        e.StopPropagation();
                        _s._fromRow = at.Row;
                        _s.Arm(e, at.Mark.Item.Appointment, GripOf(node, at.Mark, e.Position, e.Input));
                        return true;
                    }

                    if (RowOf(node) is { } row)
                    {
                        if (!_s.OpensNew || e.Position.X < TimeLeft(e.Input))
                        {
                            return false;
                        }

                        e.StopPropagation();
                        _s._fromRow = row;
                        _s.Arm(e, null, ScheduleGrip.Whole);
                        return true;
                    }

                    if (_tree.WindowOfPart(_s._root).Focus.CanFocus(node))
                    {
                        return false;
                    }
                }

                return false;
            }

            /// <summary>
            /// Arms a drag from a long press on an appointment, which it selects and gives the focus, or on a free time.
            /// </summary>
            /// <param name="e">The long press.</param>
            /// <returns>Whether the press was the timeline's; the drag has begun then.</returns>
            public bool ArmLong(in PointerEvent e)
            {
                NodeHandle box = BoxIn(e.TargetNode);
                if (!Arm(e))
                {
                    return false;
                }

                if (!box.IsNone)
                {
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(box);
                    _s._grip = ScheduleGrip.Whole;
                }

                _s.Start();
                return true;
            }

            /// <summary>
            /// Returns the cursor over a box before a press: the one that resizes over its left and right edges.
            /// </summary>
            /// <param name="target">The node under the pointer.</param>
            /// <param name="at">Where the pointer is in the window.</param>
            /// <param name="input">The window's input.</param>
            /// <param name="box">The box, or none.</param>
            /// <returns>The cursor, or <see langword="null"/> for the box's own.</returns>
            public CursorKind? EdgeCursor(NodeHandle target, Vector2 at, WindowInput input, out NodeHandle box)
            {
                box = BoxIn(target);
                if (box.IsNone || _marks[box].Mark.Kind != TimelineMarkKind.Appointment || !_s.CanMove(_marks[box].Mark.Item.Appointment))
                {
                    return null;
                }

                return GripOf(box, _marks[box].Mark, at, input) == ScheduleGrip.Whole ? null : CursorKind.ResizeEW;
            }

            /// <summary>
            /// Returns the cell and the row under a place in the window. The cell is a day in a month and for an appointment of whole days,
            /// else a slot; a resize and a trace stay in the row they started in.
            /// </summary>
            /// <param name="at">The place.</param>
            /// <param name="row">The row.</param>
            /// <returns>The cell.</returns>
            public ScheduleCell CellAt(Vector2 at, out (ScheduleTimelineRowKind Kind, string Name) row)
            {
                WindowInput input = _s._input!;
                Rect body = input.Frames.WindowBox(_s._body);
                Vector2 offset = _list.Scroll.OffsetValue;
                IReadOnlyList<DateOnly> dates = _s._dates.Get();
                float minute = (at.X - body.X - _beside.Get() + offset.X) / _dayWidth.Get() * DayMinutes;
                minute = Math.Clamp(minute, 0, (dates.Count * DayMinutes) - 1);
                DateOnly date = dates[(int)(minute / DayMinutes)];
                ScheduleCell cell = ByDays
                    ? new ScheduleCell(date, -1)
                    : ScheduleDragMath.SlotAt(date, (minute % DayMinutes) / DayMinutes, _options.SlotMinutes);

                row = _s._fromRow;
                if (_s.Traces || _s._grip != ScheduleGrip.Whole)
                {
                    return cell;
                }

                // Under the heads, the row that shows first there.
                float y = Math.Max(at.Y - body.Y, HeadHeight) + offset.Y;
                int index = 1;
                while (index < _now.Length - 1 && _tops[index + 1] <= y)
                {
                    index++;
                }

                row = KeyOf(_now[index]);
                return cell;
            }

            /// <summary>
            /// Returns the appointment that a drag from one cell and row to another makes, and whether the row refuses it.
            /// </summary>
            /// <param name="before">The appointment before the drag.</param>
            /// <param name="to">The cell under the pointer.</param>
            /// <param name="row">The row under the pointer.</param>
            /// <param name="refused">Whether the row takes no appointment: the heading of a group.</param>
            /// <returns>The appointment, <paramref name="before"/> itself when it stays.</returns>
            public Appointment<TKey> Apply(
                Appointment<TKey> before,
                ScheduleCell to,
                (ScheduleTimelineRowKind Kind, string Name) row,
                out bool refused
            )
            {
                refused = row.Kind == ScheduleTimelineRowKind.Group;
                Appointment<TKey> after = ScheduleDragMath.Apply(before, _s._grip, _s._from, to, _options.SlotMinutes);
                if (refused)
                {
                    return after;
                }

                IReadOnlyList<string> resources = ScheduleDragMath.ResourcesAfter(before.Resources, ResourceOf(_s._fromRow), ResourceOf(row));
                return ReferenceEquals(resources, before.Resources) ? after : after with { Resources = resources };
            }

            /// <summary>
            /// Shows the box of the appointment where it would go: in the row under the pointer, over the time it would have.
            /// </summary>
            /// <param name="appointment">The appointment.</param>
            /// <param name="row">The row.</param>
            public void ShowTarget(Appointment<TKey> appointment, (ScheduleTimelineRowKind Kind, string Name) row)
            {
                (float start, float end) = Minutes(appointment.Start, appointment.End, appointment.AllDay);
                bool shown = end > start && _indexOf.ContainsKey(row);
                DateTime first = _s._dates.Get()[0].ToDateTime(TimeOnly.MinValue);
                bool cutBefore = appointment.Start < first;
                bool cutAfter = appointment.End > first.AddDays(_s._dates.Get().Count);
                _s._targets[0].Set(new ScheduleSegment<TKey>(appointment, 0, 1, start, end, 0, 1, cutBefore, cutAfter));
                _s._targetShown[0].Set(shown);
                _targetAt.Set(shown ? (_indexOf[row], start, end) : (0, 0, 0));
            }

            /// <summary>
            /// Shows the times traced in the row they started in.
            /// </summary>
            /// <param name="range">The times.</param>
            public void ShowRange(in ScheduleRange range)
            {
                (float start, float end) = Minutes(range.Start, range.End, range.AllDay);
                _rangeAt.Set(_indexOf.TryGetValue(_s._fromRow, out int row) ? (row, start, end) : (0, 0, 0));
            }

            /// <summary>
            /// Sets the opacity of the boxes of an appointment, in each of its rows.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            /// <param name="opacity">The opacity.</param>
            public void MarkDragged(TKey key, float opacity)
            {
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Mark.Kind == TimelineMarkKind.Appointment && Keys.Equals(at.Mark.Item.Appointment.Key, key))
                    {
                        _tree.SetOpacity(node, opacity);
                    }
                }
            }

            /// <summary>
            /// Gives the focus to the slot where a trace starts, in its row, with no scroll.
            /// </summary>
            /// <param name="from">The cell the trace starts in.</param>
            public void FocusTraceSlot(ScheduleCell from)
            {
                _slotRow.Set(_s._fromRow);
                _s._slotDate.Set(from.Date);
                if (!from.IsDay)
                {
                    _s._slotIndex.Set(from.Minute / _options.SlotMinutes);
                }

                _ = _tree.WindowOfPart(_s._root).Focus.Focus(_s._slot);
            }

            /// <summary>
            /// Ends a trace: the slot goes to its start, and the editor opens for a new appointment of the row.
            /// </summary>
            /// <param name="range">The times traced.</param>
            public void EndTrace(in ScheduleRange range)
            {
                _s._selected.Set(null);
                _slotRow.Set(_s._fromRow);
                _s.FocusSlot(DateOnly.FromDateTime(range.Start), range.AllDay ? _s._slotIndex.Peek() : MinuteOf(range.Start) / _options.SlotMinutes);
                _s.Request(range, ResourcesOf(_s._fromRow));
            }

            /// <summary>
            /// Opens the editor for a new appointment at the slot, in the slot's row.
            /// </summary>
            /// <returns>Whether there was a row to make it in.</returns>
            public bool RequestAtSlot()
            {
                if (_slotAt.Get() is not (int row and > 0))
                {
                    return false;
                }

                ScheduleCell cell = SlotCell();
                _s.Request(_s._stretched.Peek() ?? ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes), ResourcesOf(KeyOf(_now[row])));
                return true;
            }

            /// <summary>
            /// Moves the slot a slot across, a day in a month, and stretches the times from where the stretch started, in the slot's row.
            /// </summary>
            /// <param name="sign">1 for later, -1 for earlier.</param>
            public void Stretch(int sign)
            {
                if (_slotAt.Get() is not (int and > 0))
                {
                    return;
                }

                ScheduleCell from = _s._anchor ?? SlotCell();
                (float start, float end) = SlotTimes();
                float at = Math.Clamp(sign > 0 ? end : start - 1, 0, (_s._dates.Get().Count * DayMinutes) - 1);
                _s.PutSlot(DateAt(at), _wholeDays ? _s._slotIndex.Peek() : (int)(at % DayMinutes) / _options.SlotMinutes);
                ScheduleCell to = SlotCell();
                _s._anchor = from;
                _s._stretched.Set(to == from ? null : ScheduleDragMath.RangeOf(from, to, _options.SlotMinutes));
            }

            // The cell of the slot: its day in a month, else its slot.
            private ScheduleCell SlotCell()
            {
                DateOnly date = _s._dates.Get()[_s.SlotDay(_s._dates.Get())];
                return _wholeDays ? new ScheduleCell(date, -1) : new ScheduleCell(date, _s._slotIndex.Peek() * _options.SlotMinutes);
            }

            /// <summary>
            /// Gives the focus to the box the drag held, and has the slot in the row it was dropped in: once the app's data has the
            /// change, the focus goes to the box there.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            public void FocusDropped(TKey key)
            {
                StayInRow(_s._toRow);
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Row == _s._fromRow && AppointmentAt(node) is { } one && Keys.Equals(one.Key, key))
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                        break;
                    }
                }
            }

            /// <summary>
            /// Has the slot in a row, so that what takes the focus once the app's data changes is in that row.
            /// </summary>
            /// <param name="row">The row.</param>
            public void StayInRow((ScheduleTimelineRowKind Kind, string Name) row) => _slotRow.Set(row);

            /// <summary>
            /// Gives the focus, once the app's data has a change of a series, to the box in the row of the slot of the occurrence
            /// at the times it was dropped at, else of the one held, else to the slot at those times.
            /// </summary>
            /// <param name="landed">The change.</param>
            public void FocusSeries(in AppointmentChange<TKey> landed)
            {
                Appointment<TKey> after = landed.After;
                NodeHandle box = default;
                bool atTimes = false;
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Row != _slotRow.Peek() || AppointmentAt(node) is not { } one)
                    {
                        continue;
                    }

                    bool matches = one.Start == after.Start && one.End == after.End && one.Title == after.Title;
                    if ((matches && !atTimes) || (box.IsNone && Keys.Equals(one.Key, landed.Before.Key)))
                    {
                        (box, atTimes) = (node, matches);
                    }
                }

                if (box.IsNone)
                {
                    PutSlot(Minutes(after.Start, after.End, after.AllDay).Start);
                }
                else if (box == _tree.WindowOfPart(_s._root).Focus.Focused)
                {
                    _tree.RenewAccessibility(box);
                    _s._selected.Set(AppointmentAt(box));
                }
                else
                {
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(box);
                }
            }

            /// <summary>
            /// Returns how far the pointer is into the room at the edges of the rows that scrolls them, in each direction: negative at
            /// the left and the top, positive at the right and the bottom. Only the time scrolls for a resize and a trace.
            /// </summary>
            /// <param name="pointer">The pointer in the window.</param>
            /// <param name="pressedAt">Where the press was.</param>
            /// <param name="room">The room at an edge.</param>
            /// <returns>How far in each direction.</returns>
            public Vector2 PastEdge(Vector2 pointer, Vector2 pressedAt, float room)
            {
                WindowInput input = _s._input!;
                Rect body = input.Frames.WindowBox(_s._body);
                Size view = _list.Scroll.ViewportValue;
                float x = Past(pointer.X - TimeLeft(input), body.X + view.Width - pointer.X, pointer.X - pressedAt.X, room);
                float y =
                    _s.Traces || _s._grip != ScheduleGrip.Whole
                        ? 0
                        : Past(pointer.Y - body.Y - HeadHeight, body.Y + view.Height - pointer.Y, pointer.Y - pressedAt.Y, room);
                return new Vector2(x, y);
            }

            /// <summary>
            /// Scrolls the rows by an amount, and returns whether they moved.
            /// </summary>
            /// <param name="by">The amount.</param>
            /// <returns>Whether the scroll changed.</returns>
            public bool ScrollBy(Vector2 by)
            {
                Vector2 offset = _list.Scroll.OffsetValue;
                _list.Scroll.ScrollTo(offset + by);
                return _list.Scroll.OffsetValue != offset;
            }

            // The room inside the edge on the side the pointer has moved to: a press near an edge scrolls only once it moves that way.
            private static float Past(float fromStart, float toEnd, float moved, float room) =>
                fromStart < room && moved < 0 ? Math.Max(fromStart, 0) - room
                : toEnd < room && moved > 0 ? room - Math.Max(toEnd, 0)
                : 0;

            // A drag goes by days in a month, and for an appointment of whole days; a trace goes by the slots of the row's time.
            private bool ByDays => _wholeDays || (_s._before?.AllDay ?? false);

            private float TimeEnd => _s._dates.Get().Count * DayMinutes;

            // Where the time starts in the window: right of the columns beside it while they stay.
            private float TimeLeft(WindowInput input) => input.Frames.WindowBox(_s._body).X + FrozenWidth();

            // The minutes of times from the first day shown, within the days shown.
            private (float Start, float End) Minutes(DateTime start, DateTime end, bool allDay)
            {
                DateTime first = _s._dates.Get()[0].ToDateTime(TimeOnly.MinValue);
                if (allDay)
                {
                    (start, end) = (start.Date, end.Date > start.Date ? end.Date : start.Date.AddDays(1));
                }

                return ((float)Math.Clamp((start - first).TotalMinutes, 0, TimeEnd), (float)Math.Clamp((end - first).TotalMinutes, 0, TimeEnd));
            }

            private static ScheduleGrip GripOf(NodeHandle box, TimelineMark mark, Vector2 at, WindowInput input)
            {
                Rect rect = input.Frames.WindowBox(box);
                ScheduleTimelineSpan span = mark.Item.Span;
                return ScheduleDragMath.GripAt(at.X - rect.X, rect.Width, !span.ContinuesBefore, !span.ContinuesAfter);
            }

            // The box of an appointment or a button that a node is in, or none.
            private NodeHandle BoxIn(NodeHandle node)
            {
                for (; !node.IsNone && node != _s._body; node = _tree.Nodes.GetRef(node).Parent)
                {
                    if (_marks.ContainsKey(node))
                    {
                        return node;
                    }
                }

                return default;
            }

            // The row a node is, of those made, or none.
            private (ScheduleTimelineRowKind Kind, string Name)? RowOf(NodeHandle node)
            {
                foreach ((var key, Element made) in _made)
                {
                    if (made.Node == node)
                    {
                        return key;
                    }
                }

                return null;
            }

            // The resource a row stands for: none for those given to nobody, and for every appointment where the app gives no resources.
            private static string? ResourceOf((ScheduleTimelineRowKind Kind, string Name) row) =>
                row.Kind == ScheduleTimelineRowKind.Resource ? row.Name : null;

            private static IReadOnlyList<string> ResourcesOf((ScheduleTimelineRowKind Kind, string Name) row) =>
                ResourceOf(row) is { } key ? [key] : [];

            // The box of the target, and that of the times traced, over the time.
            private Element TargetBox()
            {
                Signal<ScheduleSegment<TKey>> segment = _s._targets[0];
                Computed<Appointment<TKey>> appointment = Computed.Create(() => segment.Get().Appointment);
                Element box = Elements.Row().HitTestVisible(false);
                _tree.SetPartAccessibility(box.Node, new AccessibilityInfo { Excluded = true });
                Element content;
                if (_options.Appointment is { } look)
                {
                    Computed<float> room = Computed.Create(() =>
                    {
                        (_, float start, float end) = _targetAt.Get();
                        return Math.Max(0, ((end - start) * _dayWidth.Get() / DayMinutes) - _dress.LaneGap);
                    });
                    content = look(
                        new AppointmentLook<TKey>(
                            appointment,
                            _s._always,
                            true,
                            Computed.Create(() => segment.Get().ContinuesBefore),
                            Computed.Create(() => segment.Get().ContinuesAfter)
                        )
                        {
                            Band = _dress.ReusesLooks ? box : null,
                            Room = _dress.ReusesLooks ? room.Get : null,
                        }
                    );
                }
                else
                {
                    content = Elements.Text(() => _s.TitleOf(appointment.Get())).TextTrimming(TextTrimming.End);
                }

                _tree.AppendChild(box.Node, (_dress.ReusesLooks ? content : content.FlexGrow(1).MinWidth(0)).Node);
                _s._dress.Target?.Invoke(box, _s._refused);
                _ = Effect.Create(() => _tree.SetVisibility(box.Node, _s._targetShown[0].Get() ? Visibility.Visible : Visibility.Hidden));
                Follow(box.Node, _targetAt, lane: true);
                return box;
            }

            private Element RangeBox()
            {
                Element box = Elements.Row(
                    Elements.Text(
                        (ref NodeTextWriter text) =>
                        {
                            if ((_s._traced.Get() ?? _s._stretched.Get()) is { } at)
                            {
                                _s.WriteTimes(ref text, at.Start, at.End, at.AllDay);
                            }
                        }
                    )
                );
                _tree.SetPartAccessibility(box.Node, new AccessibilityInfo { Excluded = true });
                _s.Tell(box, SchedulePart.Range);
                Follow(box.Node, _rangeAt, lane: false);
                return box;
            }

            // Sizes a box when its place changes, and moves it with the scroll: a line of the row, or all of it.
            private void Follow(NodeHandle node, Signal<(int Row, float Start, float End)> place, bool lane)
            {
                _ = Effect.Create(() =>
                {
                    (int row, float start, float end) = place.Get();
                    float minute = _dayWidth.Get() / DayMinutes;
                    float height = lane ? _dress.LaneHeight - _dress.LaneGap : _tops[row + 1] - _tops[row];
                    float width = Math.Max(0, ((end - start) * minute) - (lane ? _dress.LaneGap : 0));
                    _s.SetPlace(node, NoInset, Length.Px(width), Length.Px(height));
                });
                _ = Effect.Create(() =>
                {
                    (int row, float start, _) = place.Get();
                    float x = StartOfTime() + (start * _dayWidth.Get() / DayMinutes);
                    float y = _tops[row] - HeadHeight - _list.Scroll.Offset.Get().Y + (lane ? _dress.RowPadding : 0);
                    _tree.SetTransform(node, Matrix3x2.CreateTranslation(x, y));
                });
            }
        }
    }
}
