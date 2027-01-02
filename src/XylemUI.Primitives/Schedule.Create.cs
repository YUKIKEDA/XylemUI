using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The times a user traces in a schedule, the requests for an editor, what the theme's editor asks for, and the deletion of an
/// appointment (design §13.1, "予定表", "ドラッグ" and "キーと a11y"). The pointer's part is the drag's (Schedule.Drag.cs): a press on a
/// free time is one that holds no appointment.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        // The times traced by the pointer, and those the keys stretched from the slot; each is none between.
        private readonly Signal<ScheduleRange?> _traced = Signal.Create<ScheduleRange?>(null);
        private readonly Signal<ScheduleRange?> _stretched = Signal.Create<ScheduleRange?>(null);

        // The slot the stretch started from.
        private ScheduleCell? _anchor;

        // Set from the end of a trace to the next press: the click of its release opens nothing, and leaves the focus.
        private bool _wasTraced;
        private NodeHandle _allDayArea;

        // The appointment the app deleted, whose box had the focus, and the one that takes the focus once the data has no more of it.
        private (NodeHandle Box, TKey Key, Appointment<TKey>? Next)? _deleted;

        // Whether the theme's standard editor is open: what it saved or deleted waits for the focus it gives back.
        private bool _editing;

        // The appointment in the standard editor, whose box the focus comes back to: the box is not given to another one meanwhile.
        private Appointment<TKey>? _edited;

        // Whether an editor opens for a new appointment, and for one there is: the app's own, or the theme's for what the app takes.
        private bool OpensNew => _options.OpenEditor is not null || (_dress.Editor is not null && _options.Create is not null);

        private bool OpensExisting => _options.OpenEditor is not null || (_dress.Editor is not null && (_options.Change is not null || AsksScope));

        // The app's own editor opens for an appointment that is read only too, to show it; the standard one saves, and does not.
        private bool CanOpen(Appointment<TKey> appointment) => _options.OpenEditor is not null || (_dress.Editor is not null && CanMove(appointment));

        // The look of the times traced or stretched: a box in each of their days, or one over whole days.
        private Element RangeLayer(bool allDay) =>
            RangeLayer(allDay, range => allDay ? RangeBar(range, only: null, PlaceOfDay) : RangeDays(range, PlaceOfDay));

        private Element RangeLayer(bool allDay, Func<Computed<ScheduleRange?>, Element> make)
        {
            Computed<ScheduleRange?> range = Computed.Create(() =>
                (_traced.Get() ?? _stretched.Get()) is { } at && at.AllDay == allDay ? at : (ScheduleRange?)null
            );
            Element layer = Elements.Row(Elements.Show(Computed.Create(() => range.Get() is not null), () => make(range))).HitTestVisible(false);
            Fill(layer.Node);
            _tree.SetPartAccessibility(layer.Node, new AccessibilityInfo { Excluded = true });
            return layer;
        }

        private Element RangeDays(Computed<ScheduleRange?> range, Func<int, (float Left, float Width)> place)
        {
            Element days = Elements.Row().For(_dates, static date => date, date => RangeDay(range, date.Get(), place));
            Fill(days.Node);
            return days;
        }

        private Element RangeDay(Computed<ScheduleRange?> range, DateOnly date, Func<int, (float Left, float Width)> place)
        {
            // The times are in the first day alone.
            Element box = Elements.Row(
                Elements.Show(Computed.Create(() => range.Get() is { } at && DateOnly.FromDateTime(at.Start) == date), () =>
                    Elements.Text(
                        (ref NodeTextWriter text) =>
                        {
                            if (range.Get() is { } at)
                            {
                                WriteTimes(ref text, at.Start, at.End, at.AllDay);
                            }
                        }
                    )
                )
            );
            Tell(box, SchedulePart.Range);
            _ = Effect.Create(() =>
            {
                int day = IndexOf(_dates.Get(), date);
                DateTime midnight = date.ToDateTime(TimeOnly.MinValue);
                float start = 0;
                float end = 0;
                if (day >= 0 && range.Get() is { } at)
                {
                    start = (float)Math.Clamp((at.Start - midnight).TotalMinutes, 0, DayMinutes);
                    end = (float)Math.Clamp((at.End - midnight).TotalMinutes, 0, DayMinutes);
                }

                _tree.SetVisibility(box.Node, end > start ? Visibility.Visible : Visibility.Hidden);
                (float left, float width) = place(Math.Max(day, 0));
                SetPlace(box.Node, left, start / DayMinutes, width, (end - start) / DayMinutes);
            });
            return box;
        }

        // The box over whole days, or the part of it in one day, where the days are not side by side.
        private Element RangeBar(Computed<ScheduleRange?> range, int? only, Func<int, (float Left, float Width)> place)
        {
            Element box = Elements.Box();
            Tell(box, SchedulePart.Range);
            _ = Effect.Create(() =>
            {
                IReadOnlyList<DateOnly> dates = _dates.Get();
                if (range.Get() is not { } at)
                {
                    return;
                }

                int first = Math.Max(IndexOf(dates, DateOnly.FromDateTime(at.Start)), 0);
                int last = Math.Max(IndexOf(dates, DateOnly.FromDateTime(at.End.AddTicks(-1))), first);
                if (only is int day)
                {
                    _tree.SetVisibility(box.Node, day >= first && day <= last ? Visibility.Visible : Visibility.Hidden);
                    (first, last) = (day, day);
                }

                (float left, float width) = place(first);
                SetPlace(box.Node, left, 0, (last - first + 1) * width, 1);
            });
            return box;
        }

        // The times as an appointment of them has.
        private string TimesOf(in ScheduleRange range) => TimesOf(range.Start, range.End, range.AllDay);

        // The cell a press on a free place starts a trace from, or none where the press is on a part that takes it.
        private bool TakesTrace(NodeHandle target)
        {
            if (!OpensNew)
            {
                return false;
            }

            for (NodeHandle node = target; !node.IsNone && node != _root; node = _tree.Nodes.GetRef(node).Parent)
            {
                if (node == _days || node == _allDayArea)
                {
                    return true;
                }

                if (_tree.WindowOfPart(_root).Focus.CanFocus(node))
                {
                    return false;
                }
            }

            return false;
        }

        // The cell of a trace, which stays in the row of whole days or in the hours it started in.
        private ScheduleCell TraceCell(ScheduleCell to) =>
            to.IsDay == _from.IsDay ? to
            : _from.IsDay ? to with { Minute = -1 }
            : ScheduleDragMath.SlotAt(to.Date, (_rows?.Scroll ?? _scroll).OffsetValue.Y / (24 * _options.HourHeight), _options.SlotMinutes);

        private void EndTrace(ScheduleRange range)
        {
            _wasTraced = true;
            if (!range.AllDay)
            {
                _selected.Set(null);
                FocusSlot(DateOnly.FromDateTime(range.Start), MinuteOf(range.Start) / _options.SlotMinutes);
            }

            Request(range);
        }

        // A second press on a free day of the all-day row.
        private void PressDay(in PointerEvent e)
        {
            if (e.ClickCount == 2 && !_wasTraced && TakesTrace(e.TargetNode))
            {
                Rect rect = _tree.GetRect(_allDayArea);
                IReadOnlyList<DateOnly> dates = _dates.Get();
                var cell = new ScheduleCell(dates[Math.Clamp((int)(e.LocalPosition.X / rect.Width * dates.Count), 0, dates.Count - 1)], -1);
                Request(ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes));
            }
        }

        // A new appointment of a whole day, from the day of a month.
        private void RequestDay(DateOnly date)
        {
            var cell = new ScheduleCell(date, -1);
            Request(ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes));
        }

        // A new appointment of the times, with the resources of the timeline's row they are in.
        private void Request(in ScheduleRange range, IReadOnlyList<string>? resources = null)
        {
            _ = ClearStretch();
            var draft = new AppointmentDraft(string.Empty, range.Start, range.End, range.AllDay, null) { Resources = resources ?? [] };
            if (_options.OpenEditor is { } open)
            {
                open(new AppointmentRequest<TKey>(null, draft));
            }
            else if (_options.Create is { } create)
            {
                Edit(
                    new AppointmentEditing(draft, isNew: true, _options.Categories, create, delete: null, RepeatField(), Edited)
                    {
                        Resources = EditedResources(),
                    }
                );
            }
        }

        // The resources the standard editor lets the user choose from: those of the timeline, in the order the app gives them.
        private IReadOnlyList<ScheduleResource> EditedResources() => _options.Resources?.Invoke() ?? [];

        // Opens the editor of an appointment that CanOpen, for one of a series once the user has chosen the occurrences.
        private void Request(Appointment<TKey> appointment)
        {
            if (!CanOpen(appointment))
            {
                return;
            }

            _rows?.StayIn(_tree.WindowOfPart(_root).Focus.Focused);
            if (!appointment.ReadOnly && SeriesOf(appointment) is { } series)
            {
                ChooseScope(series, appointment, null, opens: true);
            }
            else
            {
                OpenEditor(appointment, null, null);
            }
        }

        private void OpenEditor(Appointment<TKey> appointment, AppointmentSeries? series, RecurrenceScope? scope)
        {
            // What a change of the occurrences that changes nothing would give the app: the first of them with their rule.
            AppointmentSeriesChange<TKey>? change =
                series is not null && scope is { } chosen and not RecurrenceScope.This
                    ? _options.Scoping!.Change(series, chosen, appointment, appointment)
                    : null;
            AppointmentDraft draft = change?.After
                ?? new AppointmentDraft(appointment.Title, appointment.Start, appointment.End, appointment.AllDay, appointment.Category)
                {
                    Resources = appointment.Resources,
                };
            if (_options.OpenEditor is { } open)
            {
                open(new AppointmentRequest<TKey>(appointment, draft) { Scope = scope });
                return;
            }

            // The rule of an occurrence that the app told no series of is not known.
            bool repeats = change is not null || (series is null && !appointment.Repeats);
            Func<Appointment<TKey>, string?>? delete = change is { } many ? _ => _options.ChangeSeries!(many with { After = null }) : _options.Delete;
            _edited = appointment;
            Edit(
                new AppointmentEditing(
                    draft,
                    isNew: false,
                    _options.Categories,
                    saved => Save(appointment, draft, saved, change, series?.Occurrence),
                    delete is null ? null : () => AskToDelete(appointment, delete),
                    repeats ? RepeatField() : null,
                    Edited
                )
                {
                    Resources = EditedResources(),
                }
            );
        }

        // The recurrence field of the standard editor, where the app takes a rule.
        private Func<ScheduleRepeatLook, Signal<RecurrenceRule?>, Signal<DateOnly>, Element>? RepeatField() =>
            _options.Repeats is { } repeats
                ? (look, value, start) => repeats.Field(look, value, start, new RecurrenceFieldOptions { FirstDayOfWeek = _options.FirstDayOfWeek })
                : null;

        private void Edit(AppointmentEditing editing)
        {
            if (_dress.Editor is { } editor)
            {
                _editing = true;
                editor(editing);
            }
        }

        // Asks the app for what the standard editor saved, and returns why it refused; what is as it was asks nothing. A change of a
        // series is what the editor was opened with, and an appointment that is given a rule becomes one.
        private string? Save(
            Appointment<TKey> before,
            AppointmentDraft draft,
            AppointmentDraft saved,
            AppointmentSeriesChange<TKey>? series,
            DateOnly? occurrence
        )
        {
            if (saved == draft)
            {
                return null;
            }

            Appointment<TKey> after = before with
            {
                Title = saved.Title,
                Start = saved.Start,
                End = saved.End,
                AllDay = saved.AllDay,
                Category = saved.Category,
                Resources = saved.Resources,
            };
            if (series is null && saved.Recurrence is not null)
            {
                series = new(before, RecurrenceScope.All, draft, null, null);
            }

            object? placed = null;
            if (series is { } change)
            {
                placed = Placed();
                if (_options.ChangeSeries!(change with { After = saved }) is { } refused)
                {
                    return refused;
                }

                // Where the occurrence is once all have moved as the first one did.
                if (occurrence is { } date && change.Scope == RecurrenceScope.All)
                {
                    int days = date.DayNumber - DateOnly.FromDateTime(draft.Start).DayNumber;
                    DateOnly day = ScheduleDate(DateOnly.FromDateTime(saved.Start), days);
                    var start = day.ToDateTime(TimeOnly.FromDateTime(saved.Start));
                    long length = Math.Min((saved.End - saved.Start).Ticks, DateTime.MaxValue.Ticks - start.Ticks);
                    after = after with { Start = start, End = start.AddTicks(length) };
                }
            }
            else if (_options.Change!(new AppointmentChange<TKey>(before, after)) is { } reason)
            {
                return reason;
            }

            (_landed, _landedIn) = (new AppointmentChange<TKey>(before, after), placed);
            _slotForDrag = false;
            return null;
        }

        // The standard editor has closed and has given the focus back.
        private void Edited()
        {
            _editing = false;
            _edited = null;
            if (!_disposed)
            {
                _landing.Set(_landing.Peek() + 1);
            }
        }

        private ScheduleCell SlotCell() => new(_dates.Get()[SlotDay(_dates.Get())], _slotIndex.Peek() * _options.SlotMinutes);

        // Moves the end of the times that started at the slot, within the days shown.
        private void Stretch(ScheduleStep step)
        {
            ScheduleCell from = _anchor ?? SlotCell();
            ScheduleCell to = SlotCell();
            IReadOnlyList<DateOnly> dates = _dates.Get();
            int day = IndexOf(dates, to.Date);
            int slot = _slotIndex.Peek();
            (day, slot) = step switch
            {
                ScheduleStep.StretchUp => (day, slot - 1),
                ScheduleStep.StretchDown => (day, slot + 1),
                ScheduleStep.StretchPrevious => (day - 1, slot),
                _ => (day + 1, slot),
            };
            slot = Math.Clamp(slot, 0, (DayMinutes / _options.SlotMinutes) - 1);
            to = new ScheduleCell(dates[Math.Clamp(day, 0, dates.Count - 1)], slot * _options.SlotMinutes);
            _stretched.Set(to == from ? null : ScheduleDragMath.RangeOf(from, to, _options.SlotMinutes));
            _anchor = from;
            PutSlot(to.Date, slot);
        }

        private bool ClearStretch()
        {
            _anchor = null;
            bool had = _stretched.Peek() is not null;
            _stretched.Set(null);
            return had;
        }

        // Opens the slot, with the times stretched from it, or the appointment that has the focus. Returns whether the action was its.
        private bool Open(NodeHandle target)
        {
            if (_rows is { } rows)
            {
                if (target == _slot && OpensNew)
                {
                    return rows.RequestAtSlot();
                }

                if (rows.AppointmentAt(target) is not { } given || !CanOpen(given))
                {
                    return false;
                }

                Request(given);
                return true;
            }

            if (target == _slot && OpensNew && _view.Peek().IsMonth)
            {
                RequestDay(_dates.Get()[MonthSlotDay(_dates.Get())]);
                return true;
            }

            if (target == _slot && OpensNew)
            {
                ScheduleCell cell = SlotCell();
                Request(_stretched.Peek() ?? ScheduleDragMath.RangeOf(cell, cell, _options.SlotMinutes));
                return true;
            }

            if (_boxes.TryGetValue(target, out ScheduleSegment<TKey> at) && CanOpen(at.Appointment))
            {
                Request(at.Appointment);
                return true;
            }

            return false;
        }

        // Asks the app to delete the appointment that has the focus. Returns whether the action was its.
        private bool Delete(NodeHandle target)
        {
            Appointment<TKey>? found =
                _rows is { } rows ? rows.AppointmentAt(target)
                : _boxes.TryGetValue(target, out ScheduleSegment<TKey> at) ? at.Appointment
                : null;
            if (found is not { } appointment || !CanDelete(appointment))
            {
                return false;
            }

            _rows?.StayIn(target);
            if (SeriesOf(appointment) is { } series)
            {
                ChooseScope(series, appointment, null);
            }
            else
            {
                Delete(appointment, _options.Delete!);
            }

            return true;
        }

        // Asks the app to delete an appointment, or occurrences of its series, and shows why it refused.
        private void Delete(Appointment<TKey> appointment, Func<Appointment<TKey>, string?> delete)
        {
            if (AskToDelete(appointment, delete) is { } reason)
            {
                ShowReason(appointment.Key, reason);
                return;
            }

            _landing.Set(_landing.Peek() + 1);
        }

        // Asks the app to delete an appointment, or occurrences of its series, and returns why it refused. The focus of its box waits for
        // the data without it.
        private string? AskToDelete(Appointment<TKey> appointment, Func<Appointment<TKey>, string?> delete)
        {
            (NodeHandle box, Appointment<TKey>? next) = (default, null);
            if (_rows is { } rows)
            {
                box = rows.BoxInRow(appointment.Key);
                next = box.IsNone ? null : rows.After(box);
            }

            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (
                    _rows is null
                    && Keys.Equals(at.Appointment.Key, appointment.Key)
                    && (box.IsNone || node == _tree.WindowOfPart(_root).Focus.Focused)
                )
                {
                    (box, next) = (node, NextOf(at));
                }
            }

            if (delete(appointment) is { } reason)
            {
                return reason;
            }

            _deleted = (box, appointment.Key, next);
            return null;
        }

        // The appointment that takes the focus once another is deleted: the next one of the day, else the one before (ListBox's).
        private Appointment<TKey>? NextOf(ScheduleSegment<TKey> at)
        {
            int day = Math.Max(IndexOf(_dates.Get(), _activeDate), 0);
            List<ScheduleSegment<TKey>> order = _view.Peek().IsMonth ? ShownInMonth(day) : OrderOf(_layout.Get(), day);
            int place = order.FindIndex(one => Keys.Equals(one.Appointment.Key, at.Appointment.Key));
            return place >= 0 && place + 1 < order.Count ? order[place + 1].Appointment
                : place > 0 ? order[place - 1].Appointment
                : null;
        }

        // Once the app's data has no more of the appointment deleted: the focus its box had goes to the next, or to the slot at its time.
        private void LeaveDeleted()
        {
            if (_deleted is not { } deleted || Given(deleted.Key) is not null)
            {
                return;
            }

            _deleted = null;
            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (focused != deleted.Box && _tree.Nodes.IsAlive(focused))
            {
                return;
            }

            if (_selected.Peek() is { } selected && Keys.Equals(selected.Key, deleted.Key))
            {
                _selected.Set(null);
            }

            if (deleted.Next is { } next)
            {
                if (_rows is { } rows)
                {
                    rows.FocusNear(next.Key);
                    return;
                }

                NodeHandle box = BoxOf(next.Key, out ScheduleSegment<TKey>? unmade);
                if (!box.IsNone)
                {
                    _ = _tree.WindowOfPart(_root).Focus.Focus(box);
                    return;
                }

                if (unmade is { } segment)
                {
                    FocusOnceMade(segment);
                    return;
                }
            }

            FocusSlot(_activeDate, _slotIndex.Peek());
        }
    }
}
