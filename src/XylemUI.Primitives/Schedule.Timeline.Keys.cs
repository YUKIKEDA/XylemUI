using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The keys and the focus of the schedule's timeline (design §13.1, "予定表のタイムライン", "キーと a11y"): the slot, the appointments,
/// and the headings of the groups, each of which Tab stops at once.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private sealed partial class TimelineRows
        {
            // The boxes and the buttons made, with the row each is in and what it shows, and the headings made.
            private readonly Dictionary<NodeHandle, ((ScheduleTimelineRowKind Kind, string Name) Row, TimelineMark Mark)> _marks = [];
            private readonly Dictionary<string, NodeHandle> _heads = [];

            // The nodes of the rows made, one of which holds the slot for assistive technology.
            private readonly Dictionary<(ScheduleTimelineRowKind Kind, string Name), Element> _made = [];
            private readonly Signal<Element> _owner = Signal.Create(default(Element));

            // The row the slot is in, and its index in the list; -1 when there is no row to be in. A row that went leaves it in the first.
            private readonly Signal<(ScheduleTimelineRowKind Kind, string Name)> _slotRow;
            private readonly Computed<int> _slotAt;

            private readonly Action _syncStop;
            private bool _asked;
            private bool _gone;

            // The heading Tab stops at, once one had the focus; the first until then.
            private string? _headStop;

            // What gets the focus once it is made: its row and its key there.
            private ((ScheduleTimelineRowKind Kind, string Name) Row, (TimelineMarkKind Kind, TKey? Key, int Index) Mark)? _awaited;

            /// <summary>
            /// Returns the appointment a node is the box of, or <see langword="null"/>.
            /// </summary>
            /// <param name="node">The node.</param>
            /// <returns>The appointment.</returns>
            public Appointment<TKey>? AppointmentAt(NodeHandle node) =>
                _marks.TryGetValue(node, out var at) && at.Mark.Kind == TimelineMarkKind.Appointment ? at.Mark.Item.Appointment : null;

            /// <summary>
            /// Returns the appointment that takes the focus when a box's goes: the next of its row, else the one before.
            /// </summary>
            /// <param name="node">The box.</param>
            /// <returns>The appointment, or <see langword="null"/> when the row has no other.</returns>
            public Appointment<TKey>? After(NodeHandle node)
            {
                var (row, mark) = _marks[node];
                ScheduleTimelineItem<TKey>[] items = _now[_indexOf[row]].Items;
                _slotRow.Set(row);
                return mark.Index + 1 < items.Length ? items[mark.Index + 1].Appointment
                    : mark.Index > 0 ? items[mark.Index - 1].Appointment
                    : null;
            }

            /// <summary>
            /// Has the slot in the row of a box, so that what takes the focus after it is in that row.
            /// </summary>
            /// <param name="node">The box; any other node changes nothing.</param>
            public void StayIn(NodeHandle node)
            {
                if (_marks.TryGetValue(node, out var at))
                {
                    _slotRow.Set(at.Row);
                }
            }

            /// <summary>
            /// Returns an appointment's box in the row of the slot.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            /// <returns>The box, or none when the row has made none.</returns>
            public NodeHandle BoxInRow(TKey key)
            {
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Row == _slotRow.Peek() && AppointmentAt(node) is { } one && Keys.Equals(one.Key, key))
                    {
                        return node;
                    }
                }

                return default;
            }

            /// <summary>
            /// Gives the focus to an appointment in the row of the slot.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            public void FocusNear(TKey key)
            {
                int row = _slotAt.Get();
                int item = row < 0 ? -1 : ItemOf(row, key);
                for (int other = 0; item < 0 && other < _now.Length; other++)
                {
                    if (KeyOf(_now[other]).Kind != ScheduleTimelineRowKind.Group)
                    {
                        (row, item) = (other, ItemOf(other, key));
                    }
                }

                if (item >= 0)
                {
                    FocusItem(row, item);
                }
                else
                {
                    _s.FocusSlot(_s._activeDate, _s._slotIndex.Peek());
                }
            }

            /// <summary>
            /// Returns the part that shows of an appointment's box, the one that has the focus first, or <see langword="null"/>.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            /// <returns>The box in the window.</returns>
            public Rect? BoxOf(TKey key)
            {
                NodeHandle found = default;
                foreach (NodeHandle node in _marks.Keys)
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
                float top = Math.Clamp(box.Y, body.Y, body.Y + body.Height);
                float right = Math.Clamp(box.X + box.Width, left, body.X + body.Width);
                float bottom = Math.Clamp(box.Y + box.Height, top, body.Y + body.Height);
                return new Rect(left, top, right - left, bottom - top);
            }

            /// <summary>
            /// Follows the focus to an appointment, a button, or a heading.
            /// </summary>
            /// <param name="node">The node that took it.</param>
            public void FocusIn(NodeHandle node)
            {
                _awaited = null;
                if (_marks.TryGetValue(node, out var at))
                {
                    _s._activeDate = DateAt(at.Mark.Start);
                    _s.SetStop(node);
                    if (at.Mark.Kind == TimelineMarkKind.Appointment)
                    {
                        _s._selected.Set(at.Mark.Item.Appointment);
                    }

                    return;
                }

                if (ColumnFocusIn(node))
                {
                    return;
                }

                foreach ((string group, NodeHandle head) in _heads)
                {
                    if (head == node)
                    {
                        _headStop = group;
                        SyncHeads();
                        return;
                    }
                }
            }

            /// <summary>
            /// Does what a key asks.
            /// </summary>
            /// <param name="target">The node that has the focus.</param>
            /// <param name="step">The step.</param>
            /// <returns>Whether the step was the timeline's.</returns>
            public bool Act(NodeHandle target, ScheduleStep step)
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

                if (_marks.TryGetValue(target, out var at))
                {
                    if (isPeriod)
                    {
                        // The box goes with its days: the focus goes to its start.
                        _slotRow.Set(at.Row);
                        PutSlot(at.Mark.Start);
                        MovePeriod(sign);
                    }
                    else
                    {
                        MoveFrom(at.Row, at.Mark, step, sign);
                    }

                    return true;
                }

                int row = Array.FindIndex(_now, one => one.Group is { } group && _heads.TryGetValue(group, out NodeHandle head) && head == target);
                if (row < 0)
                {
                    return false;
                }

                if (isPeriod)
                {
                    _s._date.Set(ScheduleStepDate(_s._view.Peek(), _s._date.Peek(), sign));
                    return true;
                }

                if (step is not (ScheduleStep.Up or ScheduleStep.Down))
                {
                    return false;
                }

                for (int next = row + sign; next > 0 && next < _now.Length; next += sign)
                {
                    if (_now[next].Kind == ScheduleTimelineRowKind.Group)
                    {
                        _ = _list.FocusIndex(next);
                        break;
                    }
                }

                return true;
            }

            /// <summary>
            /// Scrolls the slot into view.
            /// </summary>
            public void RevealSlot()
            {
                if (_slotAt.Get() is int row and > 0)
                {
                    (float start, float end) = SlotTimes();
                    Reveal(row, 0, _tops[row + 1] - _tops[row], start, end);
                }
            }

            private DateOnly DateAt(float minute)
            {
                IReadOnlyList<DateOnly> dates = _s._dates.Get();
                return dates[Math.Clamp((int)(minute / DayMinutes), 0, dates.Count - 1)];
            }

            // A press on a free time moves the slot there and leaves no appointment selected.
            private void PressTime((ScheduleTimelineRowKind Kind, string Name) row, float x)
            {
                _s._selected.Set(null);
                _slotRow.Set(row);
                PutSlot(x / _dayWidth.Get() * DayMinutes);
            }

            // Puts the slot at the one a minute of the time shown is in, with the focus.
            private void PutSlot(float minute)
            {
                float at = Math.Clamp(minute, 0, (_s._dates.Get().Count * DayMinutes) - 1);
                int slot = _wholeDays ? _s._slotIndex.Peek() : (int)(at % DayMinutes) / _options.SlotMinutes;
                _s.FocusSlot(DateAt(at), slot);
            }

            // The minutes the slot covers: a day of a month, else the slot's.
            private (float Start, float End) SlotTimes()
            {
                int day = _s.SlotDay(_s._dates.Get()) * DayMinutes;
                int start = day + (_s._slotIndex.Get() * _options.SlotMinutes);
                return _wholeDays ? (day, day + DayMinutes) : (start, start + _options.SlotMinutes);
            }

            private int SlotRow()
            {
                ScheduleTimelineRow<TKey>[] rows = _entries.Get();
                return _indexOf.TryGetValue(_slotRow.Get(), out int at)
                    ? at
                    : Array.FindIndex(rows, static row => row.Kind is not (ScheduleTimelineRowKind.Header or ScheduleTimelineRowKind.Group));
            }

            private void MovePeriod(int sign)
            {
                ScheduleView view = _s._view.Peek();
                DateOnly from = _s._dates.Get()[_s.SlotDay(_s._dates.Get())];
                _s._date.Set(ScheduleStepDate(view, _s._date.Peek(), sign));
                _s.FocusSlot(ScheduleStepDate(view, from, sign), _s._slotIndex.Peek());
            }

            // Across by a slot, over the ends of the days up to those of the time shown; up and down over the headings.
            private void MoveSlot(ScheduleStep step, int sign)
            {
                if (_slotAt.Get() is not (int row and > 0))
                {
                    return;
                }

                (float start, float end) = SlotTimes();
                if (step is ScheduleStep.Previous or ScheduleStep.Next)
                {
                    PutSlot(sign > 0 ? Math.Min(end, (_s._dates.Get().Count * DayMinutes) - 1) : start - 1);
                    return;
                }

                ScheduleTimelineLayout<TKey> layout = _s._timeline.Get();
                int to = step is ScheduleStep.Up or ScheduleStep.Down
                    ? layout.NextRow(row - 1, sign)
                    : layout.PageRow(row - 1, sign, PageHeight(row), _dress.LaneHeight, _dress.RowPadding);
                _slotRow.Set(KeyOf(_now[to + 1]));
                PutSlot(start);
            }

            // The height the rows show in, under the heads and the heading that stays.
            private float PageHeight(int row) => _list.Scroll.Viewport.Get().Height - HeadHeight - (_now[row].Heading >= 0 ? GroupHeight : 0);

            // From an appointment or the button of the others: across through its row, whose last are the buttons, and to the nearest in
            // time of another row.
            private void MoveFrom((ScheduleTimelineRowKind Kind, string Name) key, TimelineMark mark, ScheduleStep step, int sign)
            {
                int row = _indexOf[key];
                bool isItem = mark.Kind == TimelineMarkKind.Appointment;
                ScheduleTimelineRow<TKey> now = _now[row];
                if (step is ScheduleStep.Previous or ScheduleStep.Next)
                {
                    int next = mark.Index + sign + (isItem ? 0 : now.Items.Length);
                    if (next >= 0 && next < now.Items.Length)
                    {
                        FocusItem(row, next);
                    }
                    else if (next >= 0 && next - now.Items.Length < now.More.Length)
                    {
                        FocusMore(row, next - now.Items.Length);
                    }

                    return;
                }

                ScheduleTimelineLayout<TKey> layout = _s._timeline.Get();
                bool isPage = step is ScheduleStep.PageUp or ScheduleStep.PageDown;
                (int Row, int Item)? to;
                if (isItem)
                {
                    to = isPage
                        ? layout.PageItem(row - 1, mark.Index, sign, PageHeight(row), _dress.LaneHeight, _dress.RowPadding)
                        : layout.NextItem(row - 1, mark.Index, sign);
                }
                else
                {
                    int first = isPage ? layout.PageRow(row - 1, sign, PageHeight(row), _dress.LaneHeight, _dress.RowPadding) : row - 1 + sign;
                    to = first == row - 1 ? null : layout.NearestFrom(first, mark.Start, sign);
                }

                if (to is { } at)
                {
                    FocusItem(at.Row + 1, at.Item);
                }
            }

            private int ItemOf(int row, TKey key) => Array.FindIndex(_now[row].Items, one => Keys.Equals(one.Appointment.Key, key));

            private void FocusItem(int row, int item)
            {
                ScheduleTimelineItem<TKey> to = _now[row].Items[item];
                Reveal(row, _dress.RowPadding + (to.Lane * _dress.LaneHeight), _dress.LaneHeight, to.Span.Start, to.Span.End);
                FocusMark(KeyOf(_now[row]), (TimelineMarkKind.Appointment, to.Appointment.Key, 0));
            }

            private void FocusMore(int row, int index)
            {
                ScheduleTimelineMore<TKey> to = _now[row].More[index];
                Reveal(row, _dress.RowPadding + ((_now[row].Lanes - 1) * _dress.LaneHeight), _dress.LaneHeight, to.Start, to.End);
                FocusMark(KeyOf(_now[row]), (TimelineMarkKind.More, default, index));
            }

            private void FocusMark((ScheduleTimelineRowKind Kind, string Name) row, (TimelineMarkKind Kind, TKey? Key, int Index) mark)
            {
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Row == row && at.Mark.Key.Equals(mark))
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                        return;
                    }
                }

                // What has the focus now keeps it, and so stays made, until the other is.
                _awaited = (row, mark);
            }

            // A box is made in the frame's layout, before it is in the tree: it takes the focus once that layout has given it a size,
            // which is in the same frame.
            private void FocusAwaited(
                (ScheduleTimelineRowKind Kind, string Name) row,
                (TimelineMarkKind Kind, TKey? Key, int Index) mark,
                Element box
            )
            {
                if (_awaited is not { } awaited || awaited.Row != row || !awaited.Mark.Equals(mark))
                {
                    return;
                }

                NodeHandle node = box.Node;
                var size = new LayoutSizeState();
                _ = box.LayoutSize(size);
                _ = Effect.Create(() =>
                {
                    if (size.Size.Get().Height <= 0)
                    {
                        return;
                    }

                    // Once the effects are done: those of the focus are not this one's.
                    ReactiveRuntime.WhenSettled(() =>
                    {
                        if (!_gone && _tree.Nodes.IsAlive(node) && _awaited is { } now && now.Row == row && now.Mark.Equals(mark))
                        {
                            _ = _tree.WindowOfPart(_s._root).Focus.Focus(node);
                        }
                    });
                });
            }

            // Scrolls the least that shows a part of a row between the heads and the end of the view, and past the columns that stay; what
            // is larger than that shows from its start.
            private void Reveal(int row, float top, float height, float start, float end)
            {
                Vector2 offset = _list.Scroll.OffsetValue;
                Size view = _list.Scroll.ViewportValue;
                float minute = _dayWidth.Get() / DayMinutes;
                float beside = _beside.Get();
                float left = beside + (start * minute);
                float over = HeadHeight + (_now[row].Heading >= 0 ? GroupHeight : 0);
                _list.Scroll.ScrollTo(
                    new Vector2(
                        Shown(offset.X, view.Width, _cells.Frozen.Get() > 0 ? beside : 0, left, beside + (end * minute)),
                        Shown(offset.Y, view.Height, over, _tops[row] + top, _tops[row] + top + height)
                    )
                );
            }

            private static float Shown(float offset, float view, float over, float from, float to) =>
                from < offset + over ? from - over
                : to > offset + view ? Math.Min(to - view, from - over)
                : offset;

            // The slot's size, which a scroll does not change.
            private void SizeSlot()
            {
                int row = _slotAt.Get();
                _ = _entries.Get();
                _tree.SetVisibility(_s._slot, row > 0 ? Visibility.Visible : Visibility.Hidden);
                if (row > 0)
                {
                    (float start, float end) = SlotTimes();
                    float width = (end - start) * _dayWidth.Get() / DayMinutes;
                    _s.SetPlace(_s._slot, NoInset, Length.Px(width), Length.Px(_tops[row + 1] - _tops[row]));
                }
            }

            private void MoveSlot()
            {
                int row = _slotAt.Get();
                _ = _entries.Get();
                if (row > 0)
                {
                    float at = StartOfTime() + (SlotTimes().Start * _dayWidth.Get() / DayMinutes);
                    _tree.SetTransform(_s._slot, Matrix3x2.CreateTranslation(at, _tops[row] - HeadHeight - _list.Scroll.Offset.Get().Y));
                }
            }

            // The slot stands for another time each time it moves, so its node of the accessibility tree is a new one, in the row's.
            // The times stretched from the slot, in the slot's row, while no trace shows its own.
            private void PlaceStretch()
            {
                if (_s._stretched.Get() is { } range && _s._traced.Get() is null)
                {
                    (float start, float end) = Minutes(range.Start, range.End, range.AllDay);
                    _rangeAt.Set((_slotAt.Get(), start, end));
                }
            }

            private void NameSlot()
            {
                int row = _slotAt.Get();
                (float start, _) = SlotTimes();
                string name = _s.Format("yMMMMEEEEd", DateAt(start));
                if (!_wholeDays)
                {
                    int minutes = (int)start % DayMinutes;
                    string time = _s._timeFormat.Get().Of(new TimeOnly(minutes / 60, minutes % 60)).ToString();
                    name = _s._strings.Get().CalendarDayLabel(time, name);
                }

                name = _s._stretched.Get() is { } stretched ? _s.NameOf(stretched) : name;
                _owner.Set(row > 0 && _made.TryGetValue(KeyOf(_now[row]), out Element owner) ? owner : default);
                _tree.RenewAccessibility(_s._slot);
                _tree.SetPartAccessibility(_s._slot, new AccessibilityInfo { Role = SemanticsRole.GridCell, Name = name });
            }

            // Notes a row made, which may be the slot's.
            private void Own((ScheduleTimelineRowKind Kind, string Name) key, Element row)
            {
                _made[key] = row;
                TakeOwner(key, row);
                Scope.OnCleanup(() =>
                {
                    if (_made.TryGetValue(key, out Element made) && made.Node == row.Node)
                    {
                        _ = _made.Remove(key);
                        TakeOwner(key, default);
                    }
                });
            }

            private void TakeOwner((ScheduleTimelineRowKind Kind, string Name) key, Element row)
            {
                if (!_gone && _slotAt.Get() is int at and > 0 && at < _now.Length && KeyOf(_now[at]) == key)
                {
                    _owner.Set(row);
                }
            }

            private void TakeHead(string group, NodeHandle node)
            {
                _heads[group] = node;
                _tree.SetTabStop(node, group == HeadStop());
                Scope.OnCleanup(() =>
                {
                    if (_heads.TryGetValue(group, out NodeHandle made) && made == node)
                    {
                        _ = _heads.Remove(group);
                    }
                });
            }

            private string? HeadStop() =>
                _headStop is { } stop && _indexOf.ContainsKey((ScheduleTimelineRowKind.Group, stop))
                    ? stop
                    : Array.Find(_now, static row => row.Kind == ScheduleTimelineRowKind.Group)?.Group;

            private void SyncHeads()
            {
                _ = _entries.Get();
                string? stop = HeadStop();
                foreach ((string group, NodeHandle node) in _heads)
                {
                    if (_tree.Nodes.IsAlive(node))
                    {
                        _tree.SetTabStop(node, group == stop);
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

            // The one box that Tab stops at: the one that has the focus, else the first of the selected appointment, else the first; the
            // button of the others is the stop only while it has the focus.
            private void SyncStop()
            {
                _asked = false;
                if (_gone)
                {
                    return;
                }

                NodeHandle focused = _tree.WindowOfPart(_s._root).Focus.Focused;
                if (_marks.ContainsKey(focused))
                {
                    _s.SetStop(focused);
                    return;
                }

                Appointment<TKey>? chosen = _s._selected.Peek();
                NodeHandle first = default;
                (bool Other, int Row, int Index) firstAt = default;
                foreach ((NodeHandle node, var at) in _marks)
                {
                    if (at.Mark.Kind != TimelineMarkKind.Appointment || !_indexOf.TryGetValue(at.Row, out int row))
                    {
                        continue;
                    }

                    (bool, int, int) place = (chosen is null || !Keys.Equals(at.Mark.Item.Appointment.Key, chosen.Key), row, at.Mark.Index);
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
