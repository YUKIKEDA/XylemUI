using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A range of the content that an annotated scroll bar marks on its track (design §13.1, "The shape of the annotated scroll bar"):
/// a search result, a change, a diagnostic. The theme gives each kind its look (<see cref="AnnotatedScrollBarOptions.Mark"/>).
/// </summary>
/// <param name="Start">Where the range starts: a position of the content, in the coordinates of the scroll position; for the bar of
/// a virtualized list, a row's index, whose fraction is a share of that row.</param>
/// <param name="End">Where the range ends, in the same coordinates; a value before <paramref name="Start"/> marks the start alone.</param>
/// <param name="Kind">The kind of the mark, which the theme's look is chosen by.</param>
public readonly record struct ScrollMark(double Start, double End, int Kind)
{
    /// <summary>
    /// Gets where the range starts.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double Start
    {
        get;
        init => field = Finite(value, nameof(Start));
    } = Finite(Start, nameof(Start));

    /// <summary>
    /// Gets where the range ends.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double End
    {
        get;
        init => field = Finite(value, nameof(End));
    } = Finite(End, nameof(End));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollMark";
        }

        var text = RecordText.Begin("ScrollMark");
        return RecordText.End(text, PrintMembers(text));
    }

    private static double Finite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "A position of a scroll mark is a finite number.");
}
