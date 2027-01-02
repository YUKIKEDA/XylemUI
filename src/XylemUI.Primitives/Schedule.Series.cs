using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The question which occurrences of a repeating appointment a change applies to, and the changes of a series (design §13.1,
/// "予定表の繰り返し", "どの回に効くかを選ぶ").
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private readonly DialogHost? _dialogs;

        // The question asked now.
        private ScopeQuestion? _question;

        private bool AsksScope => _options.Series is not null && _options.ChangeSeries is not null;

        // The series of an appointment whose changes the app takes for more than one occurrence; null for one that is changed alone.
        private AppointmentSeries? SeriesOf(Appointment<TKey> appointment)
        {
            if (!AsksScope)
            {
                return null;
            }

            AppointmentSeries? series = null;
            Untracked(() => series = _options.Series!(appointment));
            return series is { First.Recurrence: not null } ? series : null;
        }

        private bool CanMove(Appointment<TKey> appointment) => CanTake(appointment, deletes: false);

        private bool CanDelete(Appointment<TKey> appointment) => CanTake(appointment, deletes: true);

        // Whether the app takes a change or the deletion of an appointment, alone or with others of its series.
        private bool CanTake(Appointment<TKey> appointment, bool deletes) =>
            !appointment.ReadOnly
            && (
                TakesOne(deletes)
                || (SeriesOf(appointment) is { } series && _options.Scoping!.ScopesOf(_options, series, TakesOne(deletes)).Length > 0)
            );

        private bool TakesOne(bool deletes) => deletes ? _options.Delete is not null : _options.Change is not null;

        // Asks which occurrences a change, or a deletion or an editor with no appointment after it, applies to; one alone is taken without
        // asking. The app's own editor takes an occurrence alone whatever functions there are.
        private void ChooseScope(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey>? after, bool opens = false)
        {
            bool deletes = after is null && !opens;
            bool takesOne = TakesOne(deletes) || (opens && _options.OpenEditor is not null);
            RecurrenceScope[] scopes = _options.Scoping!.ScopesOf(_options, series, takesOne);

            // The new days of a rule that the fields cannot show are not known: its occurrences move to another day one by one.
            bool keepsDays = after is not null && _options.Scoping!.MovesFixedDays(series, before, after);
            RecurrenceScope[] open =
                !keepsDays ? scopes
                : scopes is [RecurrenceScope.This, ..] ? [RecurrenceScope.This]
                : [];
            if (open.Length > 0 && scopes.Length > 1)
            {
                Ask(new ScopeQuestion(series, before, after, opens), scopes, open);
                return;
            }

            EndDrag();
            if (open.Length > 0)
            {
                Apply(open[0], series, before, after, opens);
            }
            else
            {
                ShowReason(before.Key, _strings.Get().ScheduleScopeFixedDaysMessage);
            }
        }

        private async void Ask(ScopeQuestion question, RecurrenceScope[] scopes, RecurrenceScope[] open)
        {
            using CancellationTokenSource close = question.Close;
            _question = question;
            RecurrenceScope? chosen = null;
            try
            {
                chosen = await _options
                    .Scoping!.AskAsync(_dialogs!, _strings, _dress.Scope, scopes, open, question.After is null && !question.Opens, close.Token)
                    .ConfigureAwait(true);
            }
            finally
            {
                _question = null;
                if (!_disposed)
                {
                    EndDrag();
                }
            }

            if (_disposed)
            {
                return;
            }

            // The app may have changed the times, or what it takes, since the drag asked it: a place it refuses puts the appointment back, as
            // a release there does.
            if (chosen is { } scope && !(question.After is { } to && Refuses(question.Before, to)))
            {
                Apply(scope, question.Series, question.Before, question.After, question.Opens);
            }
            else if (!_tree.Nodes.IsAlive(_tree.WindowOfPart(_root).Focus.Focused))
            {
                // The app took the occurrence away, and its box with the focus.
                FocusTimes(question.Before);
            }
        }

        // Whether the app does not let an appointment go to other times.
        private bool Refuses(Appointment<TKey> before, Appointment<TKey> after)
        {
            bool refused = false;
            if (_options.CanChange is { } can)
            {
                Untracked(() => refused = !can(new AppointmentChange<TKey>(before, after)));
            }

            return refused;
        }

        // Follows the app's data while the user is asked: other times of the occurrence move the target. The question closes, and changes
        // nothing, when the app no longer gives the occurrence, shows other days under a drag, or has changed the series.
        private void Follow(ScopeQuestion question, IReadOnlyList<DateOnly> dates)
        {
            bool sameDays = ReferenceEquals(_shown, dates);
            _shown = dates;
            bool drags = question.After is not null;
            Appointment<TKey>? now = Given(question.Before.Key);

            // A drag that turned to days without the occurrence goes on as the drag did (FollowDays).
            bool gone = now is null ? !drags || _given : now.ReadOnly || SeriesOf(now) != question.Series;
            if (gone || (drags && !sameDays))
            {
                question.Close.Cancel();
                return;
            }

            if (now is null || now == question.Before)
            {
                return;
            }

            question.Before = now;
            if (drags)
            {
                (_before, _given) = (now, true);
                Appointment<TKey> after = ScheduleDragMath.Apply(now, _grip, _from, _to, _options.SlotMinutes);
                (_after, question.After) = (after, after);
                if (after == now)
                {
                    // The app has made the change itself.
                    question.Close.Cancel();
                    return;
                }

                _refused.Set(Refuses(now, after));
                ShowTarget(after);
                _boxed.Set(_boxed.Peek() + 1);
            }
        }

        // Asks the app for a change of the occurrences chosen, or opens the editor for them.
        private void Apply(RecurrenceScope scope, AppointmentSeries series, Appointment<TKey> before, Appointment<TKey>? after, bool opens)
        {
            if (opens)
            {
                OpenEditor(before, series, scope);
                return;
            }

            if (after is null)
            {
                Func<Appointment<TKey>, string?> delete =
                    scope == RecurrenceScope.This
                        ? _options.Delete!
                        : one => _options.ChangeSeries!(_options.Scoping!.Change(series, scope, one, null));
                Delete(before, delete);
                return;
            }

            if (scope == RecurrenceScope.This)
            {
                Tell(new AppointmentChange<TKey>(before, after));
                return;
            }

            object placed = Placed();
            if (_options.ChangeSeries!(_options.Scoping!.Change(series, scope, before, after)) is { } reason)
            {
                ShowReason(before.Key, reason);
                return;
            }

            (_landed, _landedIn) = (new AppointmentChange<TKey>(before, after), placed);
            _landing.Set(_landing.Peek() + 1);
        }

        // Once the app's data has a changed series: the focus goes to the occurrence at the times of the change, whose key may be new, else
        // to the one that had it, else to the slot at those times. A focus that has gone elsewhere stays there.
        private void FocusSeries(in AppointmentChange<TKey> landed)
        {
            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (Timeline is { } rows)
            {
                bool had =
                    !_tree.Nodes.IsAlive(focused)
                    || (_slotForDrag && focused == _slot)
                    || (rows.AppointmentAt(focused) is { } one && Keys.Equals(one.Key, landed.Before.Key));
                if (had)
                {
                    rows.FocusSeries(landed);
                }

                return;
            }

            bool holds =
                !_tree.Nodes.IsAlive(focused)
                || (_slotForDrag && focused == _slot)
                || (_boxes.TryGetValue(focused, out ScheduleSegment<TKey> own) && Keys.Equals(own.Appointment.Key, landed.Before.Key));
            if (!holds)
            {
                return;
            }

            // In the columns of resources, a box of the resource it was changed in comes before those of others.
            var columns = _rows as ColumnGrid;
            NodeHandle box = default;
            int best = 0;
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                Appointment<TKey> one = at.Appointment;
                int fit =
                    one.Start == landed.After.Start && one.End == landed.After.End && one.Title == landed.After.Title ? 2
                    : Keys.Equals(one.Key, landed.Before.Key) ? 1
                    : 0;
                fit += fit > 0 && columns?.IsInLine(node) == true ? 2 : 0;
                if (fit > best)
                {
                    (box, best) = (node, fit);
                }
            }

            if (box.IsNone)
            {
                FocusTimes(landed.After);
            }
            else if (box == focused)
            {
                ScheduleSegment<TKey> at = _boxes[box];
                _activeDate = _shown![at.Day];
                _tree.RenewAccessibility(box);
                _selected.Set(at.Appointment);
            }
            else
            {
                _ = _tree.WindowOfPart(_root).Focus.Focus(box);
            }
        }

        // Gives the focus to the slot at the start of an appointment that has no box.
        private void FocusTimes(Appointment<TKey> appointment) =>
            FocusSlot(
                DateOnly.FromDateTime(appointment.Start),
                appointment.AllDay ? _slotIndex.Peek() : MinuteOf(appointment.Start) / _options.SlotMinutes
            );

        // What the user is asked about: the change of an occurrence, or with none after it its deletion or the editor.
        private sealed class ScopeQuestion(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey>? after, bool opens)
        {
            public AppointmentSeries Series { get; } = series;

            public Appointment<TKey> Before { get; set; } = before;

            public Appointment<TKey>? After { get; set; } = after;

            public bool Opens { get; } = opens;

            public CancellationTokenSource Close { get; } = new();
        }
    }
}
