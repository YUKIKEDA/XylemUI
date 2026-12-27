using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Where a schedule shows an appointment, or the part of it in one day or, in a month, in days of one week (design §13.1, "予定表").
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Appointment">The appointment.</param>
/// <param name="Day">The index of the day among the days shown; the first one of a box in the all-day row or of a band.</param>
/// <param name="Days">How many days the box covers: 1 in the grid of the hours and for a line of a month.</param>
/// <param name="Start">The first minute of the day the box shows; 0 in the all-day row and for a band.</param>
/// <param name="End">The minute the box ends at; 0 in the all-day row and for a band.</param>
/// <param name="Lane">The column among the overlapping appointments, the row in the all-day row, or the line in a month.</param>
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
    /// <summary>
    /// Gets a value indicating whether the box is a part of a band of a month whose first part is on days before, in the same week.
    /// </summary>
    public bool FollowsPart { get; init; }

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
