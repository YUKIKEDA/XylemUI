using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The drag in the schedule's columns of resources (row SC12, design §13.1, "予定表の列の表示", "ドラッグ"): an appointment moves along
/// the time and to another resource and day, its edges change its times, and a press on a free time traces a new appointment of the
/// column's resource. The press, the moves, and the release are the schedule's (Schedule.Drag.cs); this part knows the columns.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private sealed partial class ColumnGrid
        {
            // What the column under the pointer stands for, which has the target.
            private readonly Signal<(ScheduleTimelineRowKind Kind, string Name)> _targetLine = Signal.Create<(
                ScheduleTimelineRowKind Kind,
                string Name
            )>(default);

            // The box that a long press held, which alone has the handles: the same appointment has one for each of its resources.
            private readonly Signal<((ScheduleTimelineRowKind Kind, string Name) Line, int Day, TKey Key)?> _touchAt = Signal.Create<(
                (ScheduleTimelineRowKind Kind, string Name) Line,
                int Day,
                TKey Key
            )?>(null);

            /// <inheritdoc/>
            public override ScrollState Scroll => _list.Scroll;

            // The days of a resource are apart, so what is over several of them has a box in each.
            private bool DaysAreApart => _options.ResourceLayout == ScheduleResourceLayout.DaysFirst;

            /// <inheritdoc/>
            public override bool Arm(in PointerEvent e)
            {
                NodeHandle box = BoxIn(e.TargetNode);
                if (!box.IsNone)
                {
                    Appointment<TKey> appointment = _s._boxes[box].Appointment;
                    if (!_s.CanMove(appointment))
                    {
                        return false;
                    }

                    // The press is the schedule's: a drag source around it starts none.
                    e.StopPropagation();
                    _s._fromRow = _lineAt[box];
                    _s.Arm(e, appointment, _s.GripOf(box, e.Position, e.Input));
                    return true;
                }

                if (!_s.OpensNew || LineUnder(e) is not { } line)
                {
                    return false;
                }

                e.StopPropagation();
                _s._fromRow = line;
                _s.Arm(e, null, ScheduleGrip.Whole);
                return true;
            }

            /// <inheritdoc/>
            public override bool ArmLong(in PointerEvent e)
            {
                NodeHandle box = BoxIn(e.TargetNode);
                if (!box.IsNone)
                {
                    e.StopPropagation();
                    ScheduleSegment<TKey> at = _s._boxes[box];
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(box);
                    _s._selected.Set(at.Appointment);
                    if (!_s.CanMove(at.Appointment))
                    {
                        return true;
                    }

                    _touchAt.Set((_lineAt[box], at.Day, at.Appointment.Key));
                    _s._touched.Set(true);
                }

                if (!Arm(e))
                {
                    return false;
                }

                // A finger holds the whole box: the handles are for its edges.
                _s._grip = ScheduleGrip.Whole;
                _s.Start();
                return true;
            }

            /// <inheritdoc/>
            public override CursorKind? EdgeCursor(NodeHandle target, Vector2 at, WindowInput input, out NodeHandle box)
            {
                box = BoxIn(target);
                return box.IsNone || !_s.CanMove(_s._boxes[box].Appointment) || _s.GripOf(box, at, input) == ScheduleGrip.Whole ? null
                    : IsInRow(_s._boxes[box]) ? CursorKind.ResizeEW
                    : CursorKind.ResizeNS;
            }

            /// <inheritdoc/>
            public override ScheduleCell CellAt(Vector2 at, out (ScheduleTimelineRowKind Kind, string Name) row)
            {
                ScheduleColumnLayout<TKey> layout = Layout;
                row = _s._fromRow;
                if (layout.Count == 0)
                {
                    // The app took every resource away during the drag.
                    return _s._from;
                }

                WindowInput input = _s._input!;
                Rect body = input.Frames.WindowBox(_s._body);
                (int line, int day) = layout.At(ColumnUnder(at, body));
                if (!_s.Traces && _s._grip == ScheduleGrip.Whole)
                {
                    row = HeadUnder(at, body, input) ?? IdOf(layout.Lines[line]);
                }

                return at.Y < body.Y
                    ? new ScheduleCell(layout.Dates[day], -1)
                    : ScheduleDragMath.SlotAt(
                        layout.Dates[day],
                        (at.Y - body.Y + _list.Scroll.OffsetValue.Y) / (24 * _options.HourHeight),
                        _options.SlotMinutes
                    );
            }

            /// <inheritdoc/>
            public override void ShowTarget(Appointment<TKey> appointment, (ScheduleTimelineRowKind Kind, string Name) row)
            {
                _targetLine.Set(row);
                _ = _columns.Get();
                if (_lineOf.TryGetValue(row, out int line))
                {
                    _s.ShowParts(appointment, Layout.Lines[line].Places);
                    return;
                }

                // Over the heading of an open group, whose columns are not its own.
                foreach (Signal<bool> shown in _s._targetShown)
                {
                    shown.Set(false);
                }
            }

            /// <inheritdoc/>
            public override void FocusTraceSlot(ScheduleCell from)
            {
                _slotLine.Set(_s._fromRow);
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
                if (!range.AllDay)
                {
                    _s._selected.Set(null);
                    _slotLine.Set(_s._fromRow);
                    _s.FocusSlot(DateOnly.FromDateTime(range.Start), MinuteOf(range.Start) / _options.SlotMinutes);
                }

                _s.Request(range, ResourcesOf(_s._fromRow));
            }

            /// <inheritdoc/>
            public override bool RequestAtSlot()
            {
                if (_slotAt.Get() is not (int column and >= 0))
                {
                    return false;
                }

                (int line, int day) = Layout.At(column);
                var cell = new ScheduleCell(Layout.Dates[day], _s._slotIndex.Peek() * _options.SlotMinutes);
                _s.Request(_s._stretched.Peek() ?? ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes), ResourcesOf(IdOf(Layout.Lines[line])));
                return true;
            }

            /// <inheritdoc/>
            public override bool Stretches(ScheduleStep step) => step is ScheduleStep.StretchUp or ScheduleStep.StretchDown;

            /// <inheritdoc/>
            public override void FocusDropped(TKey key)
            {
                StayInRow(_s._toRow);
                if (_touchAt.Peek() is { } touched)
                {
                    _touchAt.Set(touched with { Line = _s._toRow });
                }

                NodeHandle focused = _tree.WindowOfPart(_s._root).Focus.Focused;
                if (_s._slotForDrag || (AppointmentAt(focused) is { } own && Keys.Equals(own.Key, key)))
                {
                    return;
                }

                foreach ((NodeHandle node, (ScheduleTimelineRowKind Kind, string Name) line) in _lineAt)
                {
                    if (line == _s._fromRow && AppointmentAt(node) is { } one && Keys.Equals(one.Key, key))
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                        return;
                    }
                }
            }

            /// <inheritdoc/>
            public override void StayInRow((ScheduleTimelineRowKind Kind, string Name) row)
            {
                if (row.Kind != ScheduleTimelineRowKind.Group)
                {
                    _slotLine.Set(row);
                }
            }

            /// <inheritdoc/>
            public override void FocusSeries(in AppointmentChange<TKey> landed)
            {
                Appointment<TKey> after = landed.After;
                NodeHandle box = default;
                bool atTimes = false;
                foreach ((NodeHandle node, (ScheduleTimelineRowKind Kind, string Name) line) in _lineAt)
                {
                    if (line != _slotLine.Peek() || AppointmentAt(node) is not { } one)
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
                    _s.FocusTimes(after);
                    return;
                }

                ScheduleSegment<TKey> at = _s._boxes[box];
                if (_touchAt.Peek() is not null)
                {
                    _touchAt.Set((_lineAt[box], at.Day, at.Appointment.Key));
                }

                if (box == _tree.WindowOfPart(_s._root).Focus.Focused)
                {
                    _s._activeDate = Layout.Dates[at.Day];
                    _tree.RenewAccessibility(box);
                    _s._selected.Set(at.Appointment);
                }
                else
                {
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(box);
                }
            }

            /// <inheritdoc/>
            public override Vector2 PastEdge(Vector2 pointer, Vector2 pressedAt, float room)
            {
                Rect body = _s._input!.Frames.WindowBox(_s._body);
                Size view = _list.Scroll.ViewportValue;
                float x = Past(pointer.X - body.X, body.X + view.Width - pointer.X, pointer.X - pressedAt.X, room);

                // The row of whole days lies right above the hours, and is a target of its own.
                float top = pointer.Y - body.Y;
                float y =
                    top < 0 || (_s._from.IsDay && (_s.Traces || _s._grip != ScheduleGrip.Whole))
                        ? 0
                        : Past(top, body.Y + view.Height - pointer.Y, pointer.Y - pressedAt.Y, room);
                return new Vector2(x, y);
            }

            /// <inheritdoc/>
            public override int TurnAt(Vector2 pointer, Vector2 pressedAt, float room)
            {
                // A press at an edge turns only once the pointer has moved that way by the OS's drag size.
                float moved = MathF.Abs(pointer.X - pressedAt.X) * _s._input!.Frames.Scale;
                return moved <= _tree.TextEditing.DragWidth
                    ? 0
                    : ScheduleColumnDragMath.TurnAt(
                        PastEdge(pointer, pressedAt, room).X,
                        _list.Scroll.OffsetValue.X,
                        _list.Scroll.MaxOffset.Get().X,
                        _s.Traces
                    );
            }

            // The box of an appointment that a node is in, or none.
            private NodeHandle BoxIn(NodeHandle node)
            {
                for (; !node.IsNone && node != _s._root; node = _tree.Nodes.GetRef(node).Parent)
                {
                    if (_lineAt.ContainsKey(node))
                    {
                        return node;
                    }
                }

                return default;
            }

            // What the column of a free place that is pressed stands for; none over the hours' labels, a part that takes the focus, and a
            // folded group.
            private (ScheduleTimelineRowKind Kind, string Name)? LineUnder(in PointerEvent e)
            {
                Rect body = e.Input.Frames.WindowBox(_s._body);
                for (NodeHandle node = e.TargetNode; !node.IsNone && node != _s._root; node = _tree.Nodes.GetRef(node).Parent)
                {
                    if (node == _s._body || node == _allDay.Node)
                    {
                        if (e.Position.X < body.X || Layout.Count == 0)
                        {
                            return null;
                        }

                        ScheduleLine<TKey> line = Layout.Lines[Layout.At(ColumnUnder(e.Position, body)).Line];
                        return line.Folded > 0 ? null : IdOf(line);
                    }

                    if (_tree.WindowOfPart(_s._root).Focus.CanFocus(node))
                    {
                        return null;
                    }
                }

                return null;
            }

            // The column at a place in the window, of those that show.
            private int ColumnUnder(Vector2 at, Rect body)
            {
                float x = Math.Clamp(at.X - body.X, 0, Math.Max(_list.Scroll.ViewportValue.Width - 1, 0));
                return ScheduleColumnDragMath.ColumnAt(x + _list.Scroll.OffsetValue.X, _width.Get(), Layout.Count);
            }

            // The group whose heading the pointer is over, or none.
            private (ScheduleTimelineRowKind Kind, string Name)? HeadUnder(Vector2 at, Rect body, WindowInput input)
            {
                if (at.Y >= body.Y || at.X < body.X || at.X >= body.X + body.Width)
                {
                    return null;
                }

                foreach (((string Group, int Day) head, NodeHandle node) in _heads)
                {
                    Rect box = input.Frames.WindowBox(node);
                    if (at.X >= box.X && at.X < box.X + box.Width && at.Y >= box.Y && at.Y < box.Y + box.Height)
                    {
                        return (ScheduleTimelineRowKind.Group, head.Group);
                    }
                }

                return null;
            }

            // Where the column of a resource in a day is across all the columns, and how wide, as parts of their width.
            private (float Left, float Width) PlaceOf((ScheduleTimelineRowKind Kind, string Name) id, int day)
            {
                float count = _columns.Get().Count;
                return _lineOf.TryGetValue(id, out int line) && day < Layout.Dates.Count ? (Layout.ColumnOf(line, day) / count, 1 / count) : default;
            }

            // What a drag shows over the columns: it moves with them, and its parts have their places as those of the days alone have.
            private Element Layers(bool allDay)
            {
                Element layers = Row();
                _tree.SetPartAccessibility(layers.Node, new AccessibilityInfo { Excluded = true });
                if (_s.OpensNew)
                {
                    // A trace is of the resource it started in, and the keys stretch that of the slot.
                    Computed<(ScheduleTimelineRowKind Kind, string Name)> line = Computed.Create(() =>
                        _s._traced.Get() is not null ? _s._fromRow
                        : _slotAt.Get() is int column and >= 0 ? IdOf(Layout.Lines[Layout.At(column).Line])
                        : default
                    );
                    (float Left, float Width) Place(int day) => PlaceOf(line.Get(), day);
                    Element Range(Computed<ScheduleRange?> range) =>
                        !allDay ? _s.RangeDays(range, Place)
                        : DaysAreApart ? EachDay(day => _s.RangeBar(range, day, Place))
                        : _s.RangeBar(range, only: null, Place);
                    _tree.AppendChild(layers.Node, _s.RangeLayer(allDay, Range).Node);
                }

                if (_s.Changes)
                {
                    Element targets = allDay
                        ? Row(Show(_s._dragging, BarTarget))
                        : Row(Show(_s._dragging, () => _s.Target(0, PlaceOfTarget)), Show(_s._dragging, () => _s.Target(1, PlaceOfTarget)));
                    Element handles = _s.TouchHandles(
                        key => TouchedPart(key, allDay),
                        allDay,
                        day => _touchAt.Get() is { } touched ? PlaceOf(touched.Line, day) : default,
                        () => _s._fromRow = _touchAt.Peek()!.Value.Line
                    );
                    _s.Fill(targets.Node);
                    _tree.AppendChild(layers.Node, targets.Node);
                    _tree.AppendChild(layers.Node, handles.Node);
                }

                _ = Effect.Create(() =>
                {
                    EdgeInsets<LengthPercentageAuto> corner = new(
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    );
                    var width = Length.Px(_columns.Get().Count * _width.Get());
                    _s.SetPlace(layers.Node, corner, width, allDay ? Length.Percent(1) : Length.Px(24 * _options.HourHeight));
                });
                _ = Effect.Create(() =>
                {
                    Vector2 offset = _list.Scroll.Offset.Get();
                    _tree.SetTransform(layers.Node, Matrix3x2.CreateTranslation(-offset.X, allDay ? 0 : -offset.Y));
                });
                return layers;
            }

            private (float Left, float Width) PlaceOfTarget(int day) => PlaceOf(_targetLine.Get(), day);

            private Element BarTarget()
            {
                if (!DaysAreApart)
                {
                    return _s.Target(TargetBar, PlaceOfTarget);
                }

                Signal<ScheduleSegment<TKey>> bar = _s._targets[TargetBar];
                Signal<bool> shown = _s._targetShown[TargetBar];
                return EachDay(day =>
                    _s.Target(
                        Computed.Create(() => ScheduleLayout<TKey>.PartIn(bar.Get(), day)),
                        Computed.Create(() => shown.Get() && Covers(bar.Get(), day)),
                        allDay: true,
                        hasTimes: false,
                        PlaceOfTarget
                    )
                );
            }

            // A part for each day shown.
            private Element EachDay(Func<int, Element> make)
            {
                Computed<IReadOnlyList<int>> days = Computed.Create<IReadOnlyList<int>>(() => [.. Enumerable.Range(0, _s._dates.Get().Count)]);
                Element each = Row().For(days, static day => day, day => make(day.Get()));
                _s.Fill(each.Node);
                return each;
            }

            // The box that has the handles: the part that the long press held, else the first with its resource, once a drag moved it.
            private ScheduleSegment<TKey>? TouchedPart(TKey key, bool allDay)
            {
                _ = _columns.Get();
                if (_touchAt.Get() is not { } touched || !Keys.Equals(touched.Key, key) || !_lineOf.TryGetValue(touched.Line, out int line))
                {
                    return null;
                }

                ScheduleLayout<TKey> places = Layout.Lines[line].Places;
                ScheduleSegment<TKey>? first = null;
                if (allDay)
                {
                    Look(places.AllDay);
                }
                else
                {
                    foreach (ScheduleSegment<TKey>[] day in places.Timed)
                    {
                        Look(day);
                    }
                }

                return first;

                void Look(ScheduleSegment<TKey>[] parts)
                {
                    foreach (ScheduleSegment<TKey> part in parts)
                    {
                        if (Keys.Equals(part.Appointment.Key, key) && (first is null || part.Day == touched.Day))
                        {
                            first = part;
                        }
                    }
                }
            }

            // A second press on a free day of the row of whole days.
            private void PressDay(in PointerEvent e)
            {
                if (e.ClickCount == 2 && !_s._wasTraced && _s.OpensNew && LineUnder(e) is { } line)
                {
                    int column = ColumnUnder(e.Position, e.Input.Frames.WindowBox(_s._body));
                    var cell = new ScheduleCell(Layout.Dates[Layout.At(column).Day], -1);
                    _s.Request(ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes), ResourcesOf(line));
                }
            }
        }
    }
}
