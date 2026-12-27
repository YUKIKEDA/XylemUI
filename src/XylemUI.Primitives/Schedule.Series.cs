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
            !appointment.ReadOnly && (TakesOne(deletes) || (SeriesOf(appointment) is { } series && ScopesOf(series, deletes).Length > 0));

        private bool TakesOne(bool deletes) => deletes ? _options.Delete is not null : _options.Change is not null;

        // The occurrences the user may choose from, in the order they are shown in.
        private RecurrenceScope[] ScopesOf(AppointmentSeries series, bool deletes) =>
            [
                .. Enum.GetValues<RecurrenceScope>()
                    .Where(scope =>
                        _options.Scopes.Contains(scope)
                        && scope switch
                        {
                            RecurrenceScope.This => TakesOne(deletes),
                            RecurrenceScope.Following => AppointmentSeriesMath.CanSplit(series),
                            _ => true,
                        }
                    ),
            ];

        // Asks which occurrences a change, or a deletion with no appointment after it, applies to; one alone is taken without asking.
        private void ChooseScope(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey>? after)
        {
            RecurrenceScope[] scopes = ScopesOf(series, deletes: after is null);

            // The new days of a rule that the fields cannot show are not known: its occurrences move to another day one by one.
            bool keepsDays = after is not null && !series.First.Recurrence!.IsEditable && AppointmentSeriesMath.DaysMoved(series, before, after) != 0;
            RecurrenceScope[] open = keepsDays ? [.. scopes.Where(static scope => scope == RecurrenceScope.This)] : scopes;
            if (open.Length > 0 && scopes.Length > 1)
            {
                Ask(new ScopeQuestion(series, before, after), scopes, open);
                return;
            }

            EndDrag();
            if (open.Length > 0)
            {
                Apply(open[0], series, before, after);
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
            PrimitiveStrings strings = _strings.Get();
            Signal<RecurrenceScope?> chosen = Signal.Create<RecurrenceScope?>(open[0]);
            DialogButton<bool>[] buttons =
            [
                new(strings.OkButtonLabel, true) { IsDefault = true },
                new(strings.CancelButtonLabel, false, DialogButtonKind.Cancel),
            ];
            bool takes = false;
            try
            {
                var request = new DialogRequest<bool>(
                    question.After is null ? strings.ScheduleScopeDeleteTitle : strings.ScheduleScopeChangeTitle,
                    buttons
                )
                {
                    Message = open.Length < scopes.Length ? strings.ScheduleScopeFixedDaysMessage : null,
                    Content = () => RadioGroup(chosen, () => Elements.Column([.. scopes.Select(scope => ScopeRadio(scope, open.Contains(scope)))])),
                };
                takes = await _dialogs!.ShowAsync(request, close.Token).ConfigureAwait(true);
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

            if (takes && chosen.Peek() is { } scope)
            {
                Apply(scope, question.Series, question.Before, question.After);
            }
            else if (!_tree.Nodes.IsAlive(_tree.Focus.Focused))
            {
                // The app took the occurrence away, and its box with the focus.
                FocusTimes(question.Before);
            }
        }

        private Element ScopeRadio(RecurrenceScope scope, bool enabled)
        {
            Element text = Elements.Text(() =>
            {
                PrimitiveStrings strings = _strings.Get();
                return scope switch
                {
                    RecurrenceScope.This => strings.ScheduleScopeThisLabel,
                    RecurrenceScope.Following => strings.ScheduleScopeFollowingLabel,
                    _ => strings.ScheduleScopeAllLabel,
                };
            });
            return _dress.Scope?.Invoke(scope, text, enabled) ?? Radio(scope, text, enabled);
        }

        // Follows the app's data while the user is asked: other times of the occurrence move the target. The question closes, and changes
        // nothing, when the app no longer gives the occurrence, shows other days under a drag, or has changed the series.
        private void Follow(ScopeQuestion question, ScheduleLayout<TKey> layout)
        {
            bool sameDays = ReferenceEquals(_shown, layout.Dates);
            _shown = layout.Dates;
            bool drags = question.After is not null;
            Appointment<TKey>? now = InLayout(layout, question.Before.Key);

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

                ShowTarget(after);
                _boxed.Set(_boxed.Peek() + 1);
            }
        }

        // Asks the app for a change of the occurrences chosen.
        private void Apply(RecurrenceScope scope, AppointmentSeries series, Appointment<TKey> before, Appointment<TKey>? after)
        {
            if (after is null)
            {
                Func<Appointment<TKey>, string?> delete =
                    scope == RecurrenceScope.This
                        ? _options.Delete!
                        : one => _options.ChangeSeries!(AppointmentSeriesMath.Change(series, scope, one, null));
                Delete(before, delete);
                return;
            }

            if (scope == RecurrenceScope.This)
            {
                Tell(new AppointmentChange<TKey>(before, after));
                return;
            }

            ScheduleLayout<TKey> layout = _layout.Get();
            if (_options.ChangeSeries!(AppointmentSeriesMath.Change(series, scope, before, after)) is { } reason)
            {
                ShowReason(before.Key, reason);
                return;
            }

            (_landed, _landedIn) = (new AppointmentChange<TKey>(before, after), layout);
            _landing.Set(_landing.Peek() + 1);
        }

        // Once the app's data has a changed series: the focus goes to the occurrence at the times of the change, whose key may be new, else
        // to the one that had it, else to the slot at those times. A focus that has gone elsewhere stays there.
        private void FocusSeries(in AppointmentChange<TKey> landed)
        {
            NodeHandle focused = _tree.Focus.Focused;
            bool holds =
                !_tree.Nodes.IsAlive(focused)
                || (_slotForDrag && focused == _slot)
                || (_boxes.TryGetValue(focused, out ScheduleSegment<TKey> own) && Keys.Equals(own.Appointment.Key, landed.Before.Key));
            if (!holds)
            {
                return;
            }

            NodeHandle box = default;
            bool atTimes = false;
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                Appointment<TKey> one = at.Appointment;
                bool matches = one.Start == landed.After.Start && one.End == landed.After.End && one.Title == landed.After.Title;
                if ((matches && !atTimes) || (box.IsNone && Keys.Equals(one.Key, landed.Before.Key)))
                {
                    (box, atTimes) = (node, matches);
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
                _ = _tree.Focus.Focus(box);
            }
        }

        // Gives the focus to the slot at the start of an appointment that has no box.
        private void FocusTimes(Appointment<TKey> appointment) =>
            FocusSlot(
                DateOnly.FromDateTime(appointment.Start),
                appointment.AllDay ? _slotIndex.Peek() : MinuteOf(appointment.Start) / _options.SlotMinutes
            );

        // What the user is asked about: the change of an occurrence, or its deletion with none after it.
        private sealed class ScopeQuestion(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey>? after)
        {
            public AppointmentSeries Series { get; } = series;

            public Appointment<TKey> Before { get; set; } = before;

            public Appointment<TKey>? After { get; set; } = after;

            public CancellationTokenSource Close { get; } = new();
        }
    }
}
