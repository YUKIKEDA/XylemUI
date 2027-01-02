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

            /// <inheritdoc/>
            public override ScrollState Scroll => _list.Scroll;

            /// <inheritdoc/>
            public override bool Arm(in PointerEvent e)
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

            /// <inheritdoc/>
            public override bool ArmLong(in PointerEvent e)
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

            /// <inheritdoc/>
            public override CursorKind? EdgeCursor(NodeHandle target, Vector2 at, WindowInput input, out NodeHandle box)
            {
                box = BoxIn(target);
                if (box.IsNone || _marks[box].Mark.Kind != TimelineMarkKind.Appointment || !_s.CanMove(_marks[box].Mark.Item.Appointment))
                {
                    return null;
                }

                return GripOf(box, _marks[box].Mark, at, input) == ScheduleGrip.Whole ? null : CursorKind.ResizeEW;
            }

            /// <inheritdoc/>
            public override ScheduleCell CellAt(Vector2 at, out (ScheduleTimelineRowKind Kind, string Name) row)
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

            /// <inheritdoc/>
            public override void ShowTarget(Appointment<TKey> appointment, (ScheduleTimelineRowKind Kind, string Name) row)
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

            /// <inheritdoc/>
            public override void ShowRange(in ScheduleRange range)
            {
                (float start, float end) = Minutes(range.Start, range.End, range.AllDay);
                _rangeAt.Set(_indexOf.TryGetValue(_s._fromRow, out int row) ? (row, start, end) : (0, 0, 0));
            }

            /// <inheritdoc/>
            public override void MarkDragged(TKey key, float opacity)
            {
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Mark.Kind == TimelineMarkKind.Appointment && Keys.Equals(at.Mark.Item.Appointment.Key, key))
                    {
                        _tree.SetOpacity(node, opacity);
                    }
                }
            }

            /// <inheritdoc/>
            public override void FocusTraceSlot(ScheduleCell from)
            {
                _slotRow.Set(_s._fromRow);
                _s._slotDate.Set(from.Date);
                if (!from.IsDay)
                {
                    _s._slotIndex.Set(from.Minute / _options.SlotMinutes);
                }

                _ = _tree.WindowOfPart(_s._root).Focus.Focus(_s._slot);
            }

            /// <inheritdoc/>
            public override void EndTrace(in ScheduleRange range)
            {
                _s._selected.Set(null);
                _slotRow.Set(_s._fromRow);
                _s.FocusSlot(DateOnly.FromDateTime(range.Start), range.AllDay ? _s._slotIndex.Peek() : MinuteOf(range.Start) / _options.SlotMinutes);
                _s.Request(range, ResourcesOf(_s._fromRow));
            }

            /// <inheritdoc/>
            public override bool RequestAtSlot()
            {
                if (_slotAt.Get() is not (int row and > 0))
                {
                    return false;
                }

                DateOnly date = _s._dates.Get()[_s.SlotDay(_s._dates.Get())];
                ScheduleCell cell = _wholeDays ? new ScheduleCell(date, -1) : new ScheduleCell(date, _s._slotIndex.Peek() * _options.SlotMinutes);
                _s.Request(ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes), ResourcesOf(KeyOf(_now[row])));
                return true;
            }

            /// <inheritdoc/>
            public override void FocusDropped(TKey key)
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

            /// <inheritdoc/>
            public override void StayInRow((ScheduleTimelineRowKind Kind, string Name) row) => _slotRow.Set(row);

            /// <inheritdoc/>
            public override void FocusSeries(in AppointmentChange<TKey> landed)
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

            /// <inheritdoc/>
            public override Vector2 PastEdge(Vector2 pointer, Vector2 pressedAt, float room)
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

            // The box of the target, and that of the times traced, over the time.
            private Element TargetBox()
            {
                Signal<ScheduleSegment<TKey>> segment = _s._targets[0];
                Computed<Appointment<TKey>> appointment = Computed.Create(() => segment.Get().Appointment);
                Element box = Elements.Row().HitTestVisible(false);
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
                            if (_s._traced.Get() is { } at)
                            {
                                _s.WriteTimes(ref text, at.Start, at.End, at.AllDay);
                            }
                        }
                    )
                );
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
