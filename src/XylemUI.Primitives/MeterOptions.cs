using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The range, the regions, the look, and the value text of a meter (design §13.1, "The status and notification group", "Meter"). The
/// boundaries and the optimum point mean what the <c>low</c>, <c>high</c>, and <c>optimum</c> attributes of HTML's <c>meter</c>
/// element mean, and are brought into the range as HTML brings them.
/// </summary>
public sealed record MeterOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MeterOptions";
        }

        var text = RecordText.Begin("MeterOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the smallest value; 0 by default.
    /// </summary>
    public double Minimum { get; init; }

    /// <summary>
    /// Gets the largest value; 1 by default. <see cref="Primitive.Meter"/> throws when it is not above <see cref="Minimum"/>.
    /// </summary>
    public double Maximum { get; init; } = 1;

    /// <summary>
    /// Gets the low boundary; <see langword="null"/> for the minimum.
    /// </summary>
    public double? Low { get; init; }

    /// <summary>
    /// Gets the high boundary; <see langword="null"/> for the maximum.
    /// </summary>
    public double? High { get; init; }

    /// <summary>
    /// Gets the optimum point; <see langword="null"/> for the middle of the range.
    /// </summary>
    public double? Optimum { get; init; }

    /// <summary>
    /// Gets what makes the look once, from what the meter shows: a node of the current tree with no parent; <see langword="null"/> for
    /// no look, which a theme gives.
    /// </summary>
    public Func<MeterView, Element>? Indicator { get; init; }

    /// <summary>
    /// Gets the text that assistive technology reads for a value; <see langword="null"/> reads where the value is in the range as a
    /// percent in the window's locale (<see cref="LocaleData.PercentFormat"/>).
    /// </summary>
    public Func<double, string>? ValueText { get; init; }
}
