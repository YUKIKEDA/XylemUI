using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The keys and the focus of the schedule's columns of resources (design §13.1, "予定表の列の表示", "キーと a11y"): the slot, the
/// appointments, and the heads of the groups, each of which Tab stops at once.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private sealed partial class ColumnGrid
        {
            // The resource each box made is of, the lists made, and the heads of the groups with the day each is over.
            private readonly Dictionary<NodeHandle, (ScheduleTimelineRowKind Kind, string Name)> _lineAt = [];
            private readonly Dictionary<((ScheduleTimelineRowKind Kind, string Name) Line, int Day), Element> _made = [];
            private readonly Dictionary<(string Group, int Day), NodeHandle> _heads = [];

            // The list that holds the slot for assistive technology, and the one that is named by its day alone: the focus came to it
            // from another day of the same resource.
            private readonly Signal<Element> _owner = Signal.Create(default(Element));
            private readonly Signal<((ScheduleTimelineRowKind Kind, string Name) Line, int Day)?> _short = Signal.Create<(
                (ScheduleTimelineRowKind Kind, string Name) Line,
                int Day
            )?>(null);

            // The resource the slot is of, and its column; -1 when there is none to be in. One that went leaves it in the first.
            private readonly Signal<(ScheduleTimelineRowKind Kind, string Name)> _slotLine;
            private readonly Computed<int> _slotAt;

            private readonly Action _syncStop;

            // Made once, as a column that leaves reads the slot's place too: a scroll that only takes columns away allocates nothing.
            private readonly Action _readSlotKey;
            private ((ScheduleTimelineRowKind Kind, string Name) Line, int Day)? _slotKey;
            private bool _asked;
            private bool _gone;

            // The list that the focus is in.
            private ((ScheduleTimelineRowKind Kind, string Name) Line, int Day)? _read;

            // The head Tab stops at, once one had the focus; the first until then.
            private (string Group, int Day)? _headStop;

            // What gets the focus once it is made.
            private ((ScheduleTimelineRowKind Kind, string Name) Line, int Day, TKey Key)? _awaited;
            private (string Group, int Day)? _awaitedHead;

            /// <inheritdoc/>
            public override Appointment<TKey>? AppointmentAt(NodeHandle node) =>
                _lineAt.ContainsKey(node) && _s._boxes.TryGetValue(node, out ScheduleSegment<TKey> at) ? at.Appointment : null;

            /// <inheritdoc/>
            public override Appointment<TKey>? After(NodeHandle node)
            {
                StayIn(node);
                ScheduleSegment<TKey> at = _s._boxes[node];
                List<ScheduleSegment<TKey>> order = OrderOf(Layout.Lines[_lineOf[_lineAt[node]]].Places, DayIn(at));
                int place = order.IndexOf(at);
                return place >= 0 && place + 1 < order.Count ? order[place + 1].Appointment
                    : place > 0 ? order[place - 1].Appointment
                    : null;
            }

            /// <inheritdoc/>
            public override void StayIn(NodeHandle node)
            {
                if (_lineAt.TryGetValue(node, out (ScheduleTimelineRowKind Kind, string Name) line))
                {
                    _slotLine.Set(line);
                }
            }

            /// <summary>
            /// Returns whether a box is of the resource of the slot.
            /// </summary>
            /// <param name="node">The box.</param>
            /// <returns>Whether it is.</returns>
            public bool IsInLine(NodeHandle node) =>
                _lineAt.TryGetValue(node, out (ScheduleTimelineRowKind Kind, string Name) line) && line == _slotLine.Peek();

            /// <inheritdoc/>
            public override NodeHandle BoxInRow(TKey key)
            {
                NodeHandle found = default;
                foreach ((NodeHandle node, (ScheduleTimelineRowKind Kind, string Name) line) in _lineAt)
                {
                    if (line == _slotLine.Peek() && AppointmentAt(node) is { } one && Keys.Equals(one.Key, key))
                    {
                        found = found.IsNone || node == _tree.WindowOfPart(_s._root).Focus.Focused ? node : found;
                    }
                }

                return found;
            }

            /// <inheritdoc/>
            public override void FocusNear(TKey key)
            {
                bool had = _lineOf.TryGetValue(_slotLine.Peek(), out int own);
                if (had && FocusIn(own, key))
                {
                    return;
                }

                // Another resource may have it now, as in the timeline.
                for (int line = 0; line < Layout.Lines.Length; line++)
                {
                    if (!(had && line == own) && Layout.Lines[line].Folded == 0 && FocusIn(line, key))
                    {
                        return;
                    }
                }

                _s.FocusSlot(_s._activeDate, _s._slotIndex.Peek());
            }

            /// <inheritdoc/>
            public override Rect? BoxOf(TKey key)
            {
                NodeHandle found = default;
                foreach (NodeHandle node in _lineAt.Keys)
                {
                    if (
                        AppointmentAt(node) is { } one
                        && Keys.Equals(one.Key, key)
                        && (found.IsNone || node == _tree.WindowOfPart(_s._root).Focus.Focused)
                    )
                    {
                        found = node;
                    }
                }

                if (found.IsNone)
                {
                    return null;
                }

                Rect box = _tree.WindowBoxOf(found);
                Rect body = _tree.WindowBoxOf(_s._body);
                float left = Math.Clamp(box.X, body.X, body.X + body.Width);
                float right = Math.Clamp(box.X + box.Width, left, body.X + body.Width);
                if (_s._boxes[found].End == 0)
                {
                    return new Rect(left, box.Y, right - left, box.Height);
                }

                float top = Math.Clamp(box.Y, body.Y, body.Y + body.Height);
                float bottom = Math.Clamp(box.Y + box.Height, top, body.Y + body.Height);
                return new Rect(left, top, right - left, bottom - top);
            }

            /// <inheritdoc/>
            public override void FocusIn(NodeHandle node)
            {
                (_awaited, _awaitedHead) = (null, null);
                if (_lineAt.TryGetValue(node, out (ScheduleTimelineRowKind Kind, string Name) line))
                {
                    Read((line, DayIn(_s._boxes[node])));
                    return;
                }

                if (node == _s._slot && _slotAt.Get() is int column and >= 0)
                {
                    (int at, int day) = Layout.At(column);
                    Read((IdOf(Layout.Lines[at]), day));
                    return;
                }

                _read = null;
                _short.Set(null);
                foreach (((string Group, int Day) head, NodeHandle made) in _heads)
                {
                    if (made == node)
                    {
                        _headStop = head;
                        SyncHeads();
                        return;
                    }
                }
            }

            /// <inheritdoc/>
            public override bool Act(NodeHandle target, ScheduleStep step)
            {
                bool isPeriod = step is ScheduleStep.PreviousPage or ScheduleStep.NextPage;
                int sign = step is ScheduleStep.Previous or ScheduleStep.Up or ScheduleStep.PageUp or ScheduleStep.PreviousPage ? -1 : 1;
                if (target == _s._slot)
                {
                    if (isPeriod)
                    {
                        MovePeriod(sign);
                    }
                    else
                    {
                        MoveSlot(step, sign);
                    }

                    return true;
                }

                if (_lineAt.TryGetValue(target, out (ScheduleTimelineRowKind Kind, string Name) line))
                {
                    ScheduleSegment<TKey> at = _s._boxes[target];
                    if (isPeriod)
                    {
                        // The box goes with its days: the focus goes to its start.
                        _slotLine.Set(line);
                        _s.FocusSlot(_s._activeDate, at.End > 0 ? (int)at.Start / _options.SlotMinutes : _s._slotIndex.Peek());
                        MovePeriod(sign);
                    }
                    else
                    {
                        MoveFrom(line, at, step, sign);
                    }

                    return true;
                }

                foreach (((string Group, int Day) head, NodeHandle made) in _heads)
                {
                    if (made == target)
                    {
                        return ActInHead(head, step, isPeriod, sign);
                    }
                }

                return false;
            }

            /// <inheritdoc/>
            public override void RevealSlot()
            {
                if (_slotAt.Get() is int column and >= 0)
                {
                    int start = _s._slotIndex.Peek() * _options.SlotMinutes;
                    RevealColumns(column, 1);
                    RevealTimes(start, start + _options.SlotMinutes);
                }
            }

            // Gives the focus to an appointment in a resource's columns, on the day the focus was in first, if it is there.
            private bool FocusIn(int line, TKey key)
            {
                ScheduleLayout<TKey> places = Layout.Lines[line].Places;
                int from = Math.Max(IndexOf(Layout.Dates, _s._activeDate), 0);
                for (int i = 0; i < Layout.Dates.Count; i++)
                {
                    int day = (from + i) % Layout.Dates.Count;
                    List<ScheduleSegment<TKey>> order = OrderOf(places, day);
                    int at = order.FindIndex(part => Keys.Equals(part.Appointment.Key, key));
                    if (at >= 0)
                    {
                        FocusPart(line, order[at], day);
                        return true;
                    }
                }

                return false;
            }

            private static float Shown(float offset, float view, float from, float to) =>
                from < offset ? from
                : to > offset + view ? Math.Min(to - view, from)
                : offset;

            // The day the keys are in, of those a box covers.
            private int DayIn(in ScheduleSegment<TKey> at)
            {
                int day = IndexOf(Layout.Dates, _s._activeDate);
                return Covers(at, day) ? day : at.Day;
            }

            // The focus is in a list: another day of the resource it was in is read by the day alone.
            private void Read(((ScheduleTimelineRowKind Kind, string Name) Line, int Day) to)
            {
                if (_read != to)
                {
                    _short.Set(_read is { } from && from.Line == to.Line ? to : null);
                    _read = to;
                }
            }

            private bool ActInHead((string Group, int Day) head, ScheduleStep step, bool isPeriod, int sign)
            {
                if (isPeriod)
                {
                    _s._date.Set(ScheduleStepDate(_s._view.Peek(), _s._date.Peek(), sign));
                    return true;
                }

                if (step is not (ScheduleStep.Previous or ScheduleStep.Next))
                {
                    return false;
                }

                ((string Group, int Day) Head, ScheduleHeading At)[] heads = HeadRuns();
                int next = Array.FindIndex(heads, run => run.Head == head) + sign;
                if (next >= 0 && next < heads.Length)
                {
                    RevealColumns(heads[next].At.Column, heads[next].At.Columns);
                    if (_heads.TryGetValue(heads[next].Head, out NodeHandle made))
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(made);
                    }
                    else
                    {
                        _awaitedHead = heads[next].Head;
                    }
                }

                return true;
            }

            // The heads of the groups, from the left.
            private ((string Group, int Day) Head, ScheduleHeading At)[] HeadRuns()
            {
                ScheduleColumnLayout<TKey> layout = Layout;
                return
                [
                    .. layout
                        .GroupHeadings()
                        .Where(at => layout.Lines[at.Line].Group is not null)
                        .Select(at => ((layout.Lines[at.Line].Group!, ScheduleColumnRun<TKey>.Of(layout, at).Day), at)),
                ];
            }

            // A press on a free time moves the slot there and leaves no appointment selected.
            private void PressTime((ScheduleTimelineRowKind Kind, string Name) line, int day, int minute)
            {
                _s._selected.Set(null);
                _slotLine.Set(line);
                _s.FocusSlot(Layout.Dates[day], Math.Clamp(minute, 0, DayMinutes - 1) / _options.SlotMinutes);
            }

            private int SlotColumn()
            {
                _ = _columns.Get();
                ScheduleColumnLayout<TKey> layout = Layout;
                int line =
                    _lineOf.TryGetValue(_slotLine.Get(), out int at) && layout.Lines[at].Folded == 0
                        ? at
                        : Array.FindIndex(layout.Lines, static one => one.Folded == 0);
                return line < 0 ? -1 : layout.ColumnOf(line, _s.SlotDay(layout.Dates));
            }

            private void MovePeriod(int sign)
            {
                ScheduleView view = _s._view.Peek();
                DateOnly from = Layout.Dates[_s.SlotDay(Layout.Dates)];
                _s._date.Set(ScheduleStepDate(view, _s._date.Peek(), sign));
                _s.FocusSlot(ScheduleStepDate(view, from, sign), _s._slotIndex.Peek());
            }

            private void MoveSlot(ScheduleStep step, int sign)
            {
                if (_slotAt.Get() is not (int column and >= 0))
                {
                    return;
                }

                int slot = _s._slotIndex.Peek();
                if (step is ScheduleStep.Up or ScheduleStep.Down)
                {
                    slot = Math.Clamp(slot + sign, 0, (DayMinutes / _options.SlotMinutes) - 1);
                }
                else
                {
                    column = ColumnAfter(column, step, sign);
                }

                (int line, int day) = Layout.At(column);
                _slotLine.Set(IdOf(Layout.Lines[line]));
                _s.FocusSlot(Layout.Dates[day], slot);
            }

            // The column one step, or one view, to a side.
            private int ColumnAfter(int column, ScheduleStep step, int sign) =>
                step is ScheduleStep.Previous or ScheduleStep.Next
                    ? Layout.NextColumn(column, sign)
                    : Layout.PageColumn(column, sign, (int)((_list.Scroll.Viewport.Get().Width + 0.01f) / _width.Get()));

            // From an appointment: up and down through its column, and to the nearest in time of another column that has one.
            private void MoveFrom((ScheduleTimelineRowKind Kind, string Name) id, ScheduleSegment<TKey> from, ScheduleStep step, int sign)
            {
                ScheduleColumnLayout<TKey> layout = Layout;
                int line = _lineOf[id];
                int day = DayIn(from);
                if (step is ScheduleStep.Up or ScheduleStep.Down)
                {
                    List<ScheduleSegment<TKey>> order = OrderOf(layout.Lines[line].Places, day);
                    int at = order.IndexOf(from) + sign;
                    if (at >= 0 && at < order.Count)
                    {
                        FocusPart(line, order[at], day);
                    }

                    return;
                }

                int column = layout.ColumnOf(line, day);
                int first = ColumnAfter(column, step, sign);

                // On from there; then back from there, where none after has any.
                if (first != column && !FocusFrom(first, sign, from, column))
                {
                    _ = FocusFrom(first - sign, -sign, from, column);
                }
            }

            private bool FocusFrom(int first, int sign, ScheduleSegment<TKey> from, int own)
            {
                ScheduleColumnLayout<TKey> layout = Layout;
                for (int column = first; column >= 0 && column < layout.Count && column != own; column += sign)
                {
                    (int line, int day) = layout.At(column);
                    if (layout.Lines[line].Folded == 0 && Nearest(OrderOf(layout.Lines[line].Places, day), from) is { } to)
                    {
                        FocusPart(line, to, day);
                        return true;
                    }
                }

                return false;
            }

            private void FocusPart(int line, ScheduleSegment<TKey> to, int day)
            {
                ScheduleColumnLayout<TKey> layout = Layout;
                _s._activeDate = layout.Dates[day];
                RevealColumns(layout.ColumnOf(line, day), 1);
                if (to.End > 0)
                {
                    RevealTimes(to.Start, to.End);
                }

                (ScheduleTimelineRowKind Kind, string Name) id = IdOf(layout.Lines[line]);
                foreach ((NodeHandle node, (ScheduleTimelineRowKind Kind, string Name) of) in _lineAt)
                {
                    if (of == id && _s._boxes[node] == to)
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                        return;
                    }
                }

                // What has the focus now keeps it, and so stays made, until the other is.
                _awaited = (id, to.Day, to.Appointment.Key);
            }

            // A box that came to show what the focus waits for takes it once the flush that made it is done, and it is in the tree.
            private void TakeAwaited(NodeHandle node, (ScheduleTimelineRowKind Kind, string Name) line, ScheduleSegment<TKey> at)
            {
                if (_awaited is not { } awaited || awaited.Line != line || awaited.Day != at.Day || !Keys.Equals(awaited.Key, at.Appointment.Key))
                {
                    return;
                }

                ReactiveRuntime.WhenSettled(() =>
                {
                    if (!_gone && _awaited is not null && _tree.Nodes.IsAlive(node))
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                    }
                });
            }

            private void RevealColumns(int column, int count)
            {
                float width = _width.Get();
                Vector2 offset = _list.Scroll.OffsetValue;
                float x = Shown(offset.X, _list.Scroll.Viewport.Get().Width, column * width, (column + count) * width);
                _list.Scroll.ScrollTo(offset with { X = x });
            }

            private void RevealTimes(float start, float end)
            {
                float minute = _options.HourHeight / 60;
                Vector2 offset = _list.Scroll.OffsetValue;
                float y = Shown(offset.Y, _list.Scroll.Viewport.Get().Height, start * minute, end * minute);
                _list.Scroll.ScrollTo(offset with { Y = y });
            }

            // The slot's size, which a scroll does not change.
            private void SizeSlot()
            {
                _tree.SetVisibility(_s._slot, _slotAt.Get() >= 0 ? Visibility.Visible : Visibility.Hidden);
                EdgeInsets<LengthPercentageAuto> corner = new(
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                );
                _s.SetPlace(_s._slot, corner, Length.Px(_width.Get()), Length.Px(_options.HourHeight * _options.SlotMinutes / 60));
            }

            private void MoveSlot()
            {
                if (_slotAt.Get() is int column and >= 0)
                {
                    Vector2 offset = _list.Scroll.Offset.Get();
                    float top = _s._slotIndex.Get() * _options.SlotMinutes * _options.HourHeight / 60;
                    _tree.SetTransform(_s._slot, Matrix3x2.CreateTranslation((column * _width.Get()) - offset.X, top - offset.Y));
                }
            }

            // The slot stands for another time each time it moves, so its node of the accessibility tree is a new one, in the list's.
            private void NameSlot()
            {
                int column = _slotAt.Get();
                int minutes = _s._slotIndex.Get() * _options.SlotMinutes;
                string name = _s._timeFormat.Get().Of(new TimeOnly(minutes / 60, minutes % 60)).ToString();
                if (column >= 0)
                {
                    (int line, int day) = Layout.At(column);
                    name = _s._strings.Get().CalendarDayLabel(name, _s.Format("yMMMMEEEEd", Layout.Dates[day]));
                    _owner.Set(_made.GetValueOrDefault((IdOf(Layout.Lines[line]), day)));
                }

                if (column >= 0 && _tree.WindowOfPart(_s._root).Focus.Focused == _s._slot)
                {
                    (int line, int day) = Layout.At(column);
                    Read((IdOf(Layout.Lines[line]), day));
                }

                _tree.RenewAccessibility(_s._slot);
                _tree.SetPartAccessibility(_s._slot, new AccessibilityInfo { Role = SemanticsRole.GridCell, Name = name });
            }

            // Notes a list made, which may be the slot's.
            private void Own(((ScheduleTimelineRowKind Kind, string Name) Line, int Day) key, Element list)
            {
                _made[key] = list;
                TakeOwner(key, list);
                Scope.OnCleanup(() =>
                {
                    if (_made.TryGetValue(key, out Element made) && made.Node == list.Node)
                    {
                        _ = _made.Remove(key);
                        TakeOwner(key, default);
                    }
                });
            }

            private void TakeOwner(((ScheduleTimelineRowKind Kind, string Name) Line, int Day) key, Element list)
            {
                if (_gone)
                {
                    return;
                }

                Untracked(_readSlotKey);
                if (_slotKey is { } slot && slot == key)
                {
                    _owner.Set(list);
                }
            }

            private void ReadSlotKey()
            {
                _slotKey = null;
                if (_slotAt.Get() is int column and >= 0)
                {
                    (int line, int day) = Layout.At(column);
                    _slotKey = (IdOf(Layout.Lines[line]), day);
                }
            }

            private void TakeHead((string Group, int Day) head, NodeHandle node)
            {
                _heads[head] = node;
                _tree.SetTabStop(node, head == HeadStop());
                Scope.OnCleanup(() =>
                {
                    if (_heads.TryGetValue(head, out NodeHandle made) && made == node)
                    {
                        _ = _heads.Remove(head);
                    }
                });
                if (_awaitedHead == head)
                {
                    ReactiveRuntime.WhenSettled(() =>
                    {
                        if (!_gone && _awaitedHead == head && _tree.Nodes.IsAlive(node))
                        {
                            _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                        }
                    });
                }
            }

            private (string Group, int Day)? HeadStop()
            {
                ((string Group, int Day) Head, ScheduleHeading At)[] heads = HeadRuns();
                return _headStop is { } stop && Array.Exists(heads, run => run.Head == stop) ? stop
                    : heads.Length > 0 ? heads[0].Head
                    : null;
            }

            private void SyncHeads()
            {
                (string Group, int Day)? stop = HeadStop();
                foreach (((string Group, int Day) head, NodeHandle node) in _heads)
                {
                    if (_tree.Nodes.IsAlive(node))
                    {
                        _tree.SetTabStop(node, head == stop);
                    }
                }
            }

            private void AskStop()
            {
                if (!_asked && !_gone)
                {
                    _asked = true;
                    ReactiveRuntime.WhenSettled(_syncStop);
                }
            }

            // The one box that Tab stops at: the one that has the focus, else the first of the selected appointment, else the first.
            private void SyncStop()
            {
                _asked = false;
                if (_gone)
                {
                    return;
                }

                NodeHandle focused = _tree.WindowOfPart(_s._root).Focus.Focused;
                if (_lineAt.ContainsKey(focused))
                {
                    _s.SetStop(focused);
                    return;
                }

                Appointment<TKey>? chosen = _s._selected.Peek();
                NodeHandle first = default;
                (bool Other, int Column, bool Timed, float Start, int Lane) firstAt = default;
                foreach ((NodeHandle node, (ScheduleTimelineRowKind Kind, string Name) line) in _lineAt)
                {
                    if (!_lineOf.TryGetValue(line, out int index) || !_s._boxes.TryGetValue(node, out ScheduleSegment<TKey> at))
                    {
                        continue;
                    }

                    bool other = chosen is null || !Keys.Equals(at.Appointment.Key, chosen.Key);
                    (bool, int, bool, float, int) place = (other, Layout.ColumnOf(index, at.Day), at.End > 0, at.Start, at.Lane);
                    if (first.IsNone || place.CompareTo(firstAt) < 0)
                    {
                        (first, firstAt) = (node, place);
                    }
                }

                _s.SetStop(first);
            }
        }
    }
}
