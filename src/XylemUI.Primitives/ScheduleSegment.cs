using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Where a schedule shows an appointment, or the part of it in one day (design §13.1, "予定表", "日と週の格子").
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Appointment">The appointment.</param>
/// <param name="Day">The index of the day among the days shown; the first one of a box in the all-day row.</param>
/// <param name="Days">How many days the box covers: 1 in the grid of the hours.</param>
/// <param name="Start">The first minute of the day the box shows; 0 in the all-day row.</param>
/// <param name="End">The minute the box ends at; 0 in the all-day row.</param>
/// <param name="Lane">The column among the overlapping appointments, or the row in the all-day row.</param>
/// <param name="Lanes">How many columns the overlapping appointments share; 1 in the all-day row.</param>
/// <param name="ContinuesBefore">Whether the appointment starts before the box.</param>
/// <param name="ContinuesAfter">Whether the appointment ends after the box.</param>
internal readonly record struct ScheduleSegment<TKey>(
    Appointment<TKey> Appointment,
    int Day,
    int Days,
    float Start,
    float End,
    int Lane,
    int Lanes,
    bool ContinuesBefore,
    bool ContinuesAfter
)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleSegment";
        }

        var text = RecordText.Begin("ScheduleSegment");
        return RecordText.End(text, PrintMembers(text));
    }
}
