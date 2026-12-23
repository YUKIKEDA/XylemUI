namespace XylemUI.Primitives;

/// <summary>
/// The arithmetic of a range between two finite numbers (a slider's, a dial's, a meter's), whose ends can be farther apart than the
/// largest double: -1e308 to 1e308 (Issue #1181). A span that a double holds is computed as it is written; one that it does not is
/// computed on halves.
/// </summary>
internal static class RangeMath
{
    /// <summary>
    /// Gets where a value is in a range.
    /// </summary>
    /// <param name="value">The value, in the range.</param>
    /// <param name="minimum">The start of the range.</param>
    /// <param name="maximum">The end of the range.</param>
    /// <returns>0 at the minimum to 1 at the maximum; 0 for a range of one value.</returns>
    public static double FractionOf(double value, double minimum, double maximum)
    {
        double span = maximum - minimum;
        return span <= 0 ? 0
            : double.IsFinite(span) ? (value - minimum) / span
            : ((value / 2) - (minimum / 2)) / ((maximum / 2) - (minimum / 2));
    }

    /// <summary>
    /// Gets the value at a place in a range.
    /// </summary>
    /// <param name="fraction">The place, from 0 at the minimum to 1 at the maximum.</param>
    /// <param name="minimum">The start of the range.</param>
    /// <param name="maximum">The end of the range.</param>
    /// <returns>The value.</returns>
    public static double ValueAt(double fraction, double minimum, double maximum)
    {
        double span = maximum - minimum;
        return double.IsFinite(span) ? minimum + (fraction * span) : (minimum * (1 - fraction)) + (maximum * fraction);
    }

    /// <summary>
    /// Gets the length of one of the equal parts of a range.
    /// </summary>
    /// <param name="minimum">The start of the range.</param>
    /// <param name="maximum">The end of the range.</param>
    /// <param name="parts">How many parts, more than one.</param>
    /// <returns>The length.</returns>
    public static double PartOf(double minimum, double maximum, double parts)
    {
        double span = maximum - minimum;
        return double.IsFinite(span) ? span / parts : (maximum / parts) - (minimum / parts);
    }

    /// <summary>
    /// Gets ten steps, the large step of a part whose options give none. Assistive technology reads it, so it is a finite number.
    /// </summary>
    /// <param name="step">The step, above 0.</param>
    /// <returns>Ten times the step, or the largest double when that is above it.</returns>
    public static double TenOf(double step) => Math.Min(step * 10, double.MaxValue);

    /// <summary>
    /// Brings a value to the nearest step from the start of a range; a value halfway between two goes away from the start.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="minimum">The start of the range, where the steps begin.</param>
    /// <param name="step">The step, above 0.</param>
    /// <returns>The step nearest the value, which can lie past the end of the range; the value itself when the steps from the start
    /// to it are more than a double can count.</returns>
    public static double ToStep(double value, double minimum, double step)
    {
        double snapped = minimum + (Math.Round((value - minimum) / step, MidpointRounding.AwayFromZero) * step);
        if (double.IsFinite(snapped) || !double.IsFinite(value))
        {
            return snapped;
        }

        double steps = Math.Round((value / step) - (minimum / step), MidpointRounding.AwayFromZero);
        return double.IsFinite(steps) ? 2 * ((minimum / 2) + (steps * (step / 2))) : value;
    }
}
