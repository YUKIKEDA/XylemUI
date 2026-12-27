namespace XylemUI.Primitives;

/// <summary>
/// The question and the changes of a series, for a schedule whose app gives them (design §13.1, "予定表の繰り返し").
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
internal sealed class ScheduleSeriesScopes<TKey> : ScheduleScopes<TKey>
    where TKey : notnull
{
    private ScheduleSeriesScopes() { }

    /// <summary>
    /// Gets the one there is: it holds nothing, and options with the same values are equal.
    /// </summary>
    public static ScheduleSeriesScopes<TKey> Instance { get; } = new();

    /// <inheritdoc/>
    public override DialogHost UseDialogs() => Dialogs.Use();

    /// <inheritdoc/>
    public override RecurrenceScope[] ScopesOf(ScheduleOptions<TKey> options, AppointmentSeries series, bool deletes) =>
        [
            .. Enum.GetValues<RecurrenceScope>()
                .Where(scope =>
                    options.Scopes.Contains(scope)
                    && scope switch
                    {
                        RecurrenceScope.This => deletes ? options.Delete is not null : options.Change is not null,
                        RecurrenceScope.Following => AppointmentSeriesMath.CanSplit(series),
                        _ => true,
                    }
                ),
        ];

    /// <inheritdoc/>
    public override bool MovesFixedDays(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey> after) =>
        !series.First.Recurrence!.IsEditable && AppointmentSeriesMath.DaysMoved(series, before, after) != 0;

    /// <inheritdoc/>
    public override AppointmentSeriesChange<TKey> Change(
        AppointmentSeries series,
        RecurrenceScope scope,
        Appointment<TKey> before,
        Appointment<TKey>? after
    ) => AppointmentSeriesMath.Change(series, scope, before, after);

    /// <inheritdoc/>
    public override async Task<RecurrenceScope?> AskAsync(
        DialogHost dialogs,
        IReadOnlySignal<PrimitiveStrings> strings,
        ScheduleScopeLook? look,
        RecurrenceScope[] scopes,
        RecurrenceScope[] open,
        bool deletes,
        CancellationToken cancellationToken
    )
    {
        PrimitiveStrings now = strings.Get();
        Signal<RecurrenceScope?> chosen = Signal.Create<RecurrenceScope?>(open[0]);
        DialogButton<bool>[] buttons =
        [
            new(now.OkButtonLabel, true) { IsDefault = true },
            new(now.CancelButtonLabel, false, DialogButtonKind.Cancel),
        ];
        var request = new DialogRequest<bool>(deletes ? now.ScheduleScopeDeleteTitle : now.ScheduleScopeChangeTitle, buttons)
        {
            Message = open.Length < scopes.Length ? now.ScheduleScopeFixedDaysMessage : null,
            Content = () =>
                Primitive.RadioGroup(chosen, () => Elements.Column([.. scopes.Select(scope => Choice(strings, look, scope, open.Contains(scope)))])),
        };
        return await dialogs.ShowAsync(request, cancellationToken).ConfigureAwait(true) ? chosen.Peek() : null;
    }

    private static Element Choice(IReadOnlySignal<PrimitiveStrings> strings, ScheduleScopeLook? look, RecurrenceScope scope, bool enabled)
    {
        Element text = Elements.Text(() =>
        {
            PrimitiveStrings now = strings.Get();
            return scope switch
            {
                RecurrenceScope.This => now.ScheduleScopeThisLabel,
                RecurrenceScope.Following => now.ScheduleScopeFollowingLabel,
                _ => now.ScheduleScopeAllLabel,
            };
        });
        return look?.Choice(scope, text, enabled) ?? Primitive.Radio(scope, text, enabled);
    }
}
