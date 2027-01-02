using System.Globalization;
using XylemUI;
using XylemUI.Primitives;

namespace Schedule;

/// <summary>
/// The appointments of the sample, as an app keeps them: those of one time, and the series with the occurrences that were changed or
/// deleted alone.
/// </summary>
/// <param name="ones">The appointments of one time.</param>
/// <param name="series">The series.</param>
internal sealed class ScheduleData(IReadOnlyList<Appointment<string>> ones, IReadOnlyList<ScheduleData.Series> series)
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly Signal<IReadOnlyList<Appointment<string>>> _ones = Signal.Create(ones);
    private readonly Signal<IReadOnlyList<Series>> _series = Signal.Create(series);

    // Names the series that a split makes.
    private int _split;

    // Names the appointments that the user makes.
    private int _made;

    /// <summary>
    /// Returns the appointments that touch a range of days.
    /// </summary>
    /// <param name="range">The range.</param>
    /// <returns>The appointments.</returns>
    public IReadOnlyList<Appointment<string>> InRange(DateRange range)
    {
        var all = new List<Appointment<string>>(_ones.Get());
        foreach (Series one in _series.Get())
        {
            // An occurrence that starts before the range may last into it.
            var from = new DateRange(range.Start.AddDays(-1), range.End);
            foreach (DateOnly date in one.First.Recurrence!.GetDates(DateOnly.FromDateTime(one.First.Start), from, [.. one.Alone.Keys]))
            {
                TimeSpan days = date.ToDateTime(TimeOnly.MinValue) - one.First.Start.Date;
                all.Add(
                    new Appointment<string>(KeyOf(one, date), one.First.Title, one.First.Start + days, one.First.End + days)
                    {
                        AllDay = one.First.AllDay,
                        Category = one.First.Category,
                        Repeats = true,
                        Resources = one.Resources,
                    }
                );
            }

            all.AddRange(one.Alone.Values.OfType<Appointment<string>>());
        }

        return
        [
            .. all.Where(one =>
                DateOnly.FromDateTime(one.Start) <= range.End && (DateOnly.FromDateTime(one.End) >= range.Start || one.Start == one.End)
            ),
        ];
    }

    /// <summary>
    /// Returns the series of an appointment.
    /// </summary>
    /// <param name="appointment">The appointment.</param>
    /// <returns>The series, or <see langword="null"/> for one that does not repeat.</returns>
    public AppointmentSeries? SeriesOf(Appointment<string> appointment) =>
        Find(appointment) is ({ } series, DateOnly date) ? new AppointmentSeries(series.First, date) : null;

    /// <summary>
    /// Adds an appointment that the user made.
    /// </summary>
    /// <param name="draft">The appointment.</param>
    /// <returns><see langword="null"/>: every appointment is taken.</returns>
    public string? Create(AppointmentDraft draft)
    {
        Add($"made-{++_made}", draft, [], []);
        return null;
    }

    /// <summary>
    /// Changes one appointment, or deletes it.
    /// </summary>
    /// <param name="before">The appointment.</param>
    /// <param name="after">The appointment changed; <see langword="null"/> to delete it.</param>
    /// <returns><see langword="null"/>: every change is taken.</returns>
    public string? Change(Appointment<string> before, Appointment<string>? after)
    {
        if (Find(before) is ({ } series, DateOnly date))
        {
            Replace(series, series with { Alone = new Dictionary<DateOnly, Appointment<string>?>(series.Alone) { [date] = after } });
        }
        else
        {
            _ones.Set([.. _ones.Get().Select(one => one.Key == before.Key ? after : one).OfType<Appointment<string>>()]);
        }

        return null;
    }

    /// <summary>
    /// Changes or deletes occurrences of a series. Those that were changed alone stay as they are.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns><see langword="null"/>: every change is taken.</returns>
    public string? ChangeSeries(AppointmentSeriesChange<string> change)
    {
        (Series? series, DateOnly from) = Find(change.Occurrence);
        if (series is null)
        {
            // An appointment of one time that the user gave a rule.
            _ones.Set([.. _ones.Get().Where(one => one.Key != change.Occurrence.Key)]);
            Add($"made-{++_made}", change.After!, change.Occurrence.Resources, []);
            return null;
        }

        if (change.Scope == RecurrenceScope.All)
        {
            from = DateOnly.MinValue;
        }

        var made = new List<Series>();
        if (change.Earlier is { } earlier)
        {
            made.Add(new Series(series.Name, earlier, series.Alone.Where(one => one.Key < from).ToDictionary(), series.Resources));
        }

        if (change.After is { } after)
        {
            string name = change.Earlier is null ? series.Name : $"{series.Name}+{++_split}";
            int first = change.Earlier is null ? DateOnly.FromDateTime(change.Before.Start).DayNumber : from.DayNumber;

            // The dates left out move with the others of days and weeks, so that the rule still skips them. Those of months, and of a
            // rule of another kind, have no such move, and stay.
            RecurrenceFrequency? kind = after.Recurrence?.Frequency;
            bool shifts = kind is RecurrenceFrequency.Daily or RecurrenceFrequency.Weekly && kind == change.Before.Recurrence!.Frequency;
            int days = shifts ? DateOnly.FromDateTime(after.Start).DayNumber - first : 0;
            Replace(series, [.. made]);
            Add(name, after, series.Resources, series.Alone.Where(one => one.Key >= from).Select(one => (one.Key.AddDays(days), one.Value)));
            return null;
        }

        Replace(series, [.. made]);
        return null;
    }

    // An appointment of one time, or a series where it has a rule. A series that lost its rule keeps none of those changed alone.
    private void Add(
        string name,
        AppointmentDraft draft,
        IReadOnlyList<string> resources,
        IEnumerable<(DateOnly Date, Appointment<string>? One)> alone
    )
    {
        if (draft.Recurrence is null)
        {
            var one = new Appointment<string>(name, draft.Title, draft.Start, draft.End)
            {
                AllDay = draft.AllDay,
                Category = draft.Category,
                Resources = resources,
            };
            _ones.Set([.. _ones.Get(), one]);
        }
        else
        {
            _series.Set([.. _series.Get(), Named(new Series(name, draft, new Dictionary<DateOnly, Appointment<string>?>(), resources), alone)]);
        }
    }

    private static string KeyOf(Series series, DateOnly date) => $"{series.Name} {date.ToString(DateFormat, CultureInfo.InvariantCulture)}";

    // The occurrences changed alone take the keys of their new dates.
    private static Series Named(Series series, IEnumerable<(DateOnly Date, Appointment<string>? One)> alone) =>
        series with
        {
            Alone = alone.ToDictionary(one => one.Date, one => one.One is { } kept ? kept with { Key = KeyOf(series, one.Date) } : null),
        };

    private (Series? Series, DateOnly Date) Find(Appointment<string> appointment)
    {
        int space = appointment.Key.LastIndexOf(' ');
        return space >= 0 && _series.Get().FirstOrDefault(one => one.Name == appointment.Key[..space]) is { } series
            ? (series, DateOnly.ParseExact(appointment.Key[(space + 1)..], DateFormat, CultureInfo.InvariantCulture))
            : (null, default);
    }

    private void Replace(Series series, params ReadOnlySpan<Series> made)
    {
        var all = new List<Series>(_series.Get().Where(one => one != series));
        all.AddRange(made);
        _series.Set(all);
    }

    /// <summary>
    /// A repeating appointment.
    /// </summary>
    /// <param name="Name">The name its occurrences' keys start with.</param>
    /// <param name="First">The first one and its rule.</param>
    /// <param name="Alone">The occurrences changed alone by the dates the rule gives them; <see langword="null"/> for one deleted.</param>
    /// <param name="Resources">The keys of the rooms it is in.</param>
    internal sealed record Series(
        string Name,
        AppointmentDraft First,
        IReadOnlyDictionary<DateOnly, Appointment<string>?> Alone,
        IReadOnlyList<string> Resources
    );
}
