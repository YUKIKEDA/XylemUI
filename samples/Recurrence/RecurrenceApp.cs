using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Recurrence;

/// <summary>
/// The app of row SC7's recurrence field: one field that repeats weekly on Monday from Monday 2027-01-04, a fixed day so that what a
/// screen reader reads of it can be compared with the texts.
/// </summary>
public static class RecurrenceApp
{
    /// <summary>
    /// Gets the window's options; the size holds every part of each kind.
    /// </summary>
    public static WindowOptions Options { get; } = new("Recurrence", 480, 640) { SupportedLocales = [CldrLocales.En, CldrLocales.Ja] };

    /// <summary>
    /// Makes the root: the field in the window.
    /// </summary>
    /// <returns>The root.</returns>
    public static Element Root() =>
        Column(
                Fluent.RecurrenceField(
                    Signal.Create<RecurrenceRule?>(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO")),
                    Signal.Create(new DateOnly(2027, 1, 4))
                )
            )
            .Padding(24)
            .HeightFraction(1);
}
