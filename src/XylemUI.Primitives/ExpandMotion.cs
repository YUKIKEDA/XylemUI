namespace XylemUI.Primitives;

/// <summary>
/// How an expander's content opens and closes (design §13.1, "Expander"): the factor of its height goes from 0 to 1 over a duration
/// along a curve as it opens, and back over another as it closes. WinUI's <c>Expander</c> opens and closes on durations and curves of
/// their own (<c>Expander.xaml</c> lines 43 to 44 and 56 to 57), as Fluent React's <c>Collapse</c> takes them (<c>Collapse.ts</c>
/// lines 11 to 15).
/// </summary>
public sealed class ExpandMotion
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpandMotion"/> class.
    /// </summary>
    /// <param name="expandDuration">The duration of an opening; above 0.</param>
    /// <param name="expandCurve">The curve of an opening.</param>
    /// <param name="collapseDuration">The duration of a closing; above 0.</param>
    /// <param name="collapseCurve">The curve of a closing, from open to closed.</param>
    /// <exception cref="ArgumentOutOfRangeException">A duration is not above 0.</exception>
    public ExpandMotion(TimeSpan expandDuration, Curve expandCurve, TimeSpan collapseDuration, Curve collapseCurve)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(expandDuration, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(expandCurve);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(collapseDuration, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(collapseCurve);
        (ExpandDuration, ExpandCurve, CollapseDuration, CollapseCurve) = (expandDuration, expandCurve, collapseDuration, collapseCurve);
    }

    /// <summary>
    /// Gets the duration of an opening from closed.
    /// </summary>
    public TimeSpan ExpandDuration { get; }

    /// <summary>
    /// Gets the curve of an opening, from closed to open.
    /// </summary>
    public Curve ExpandCurve { get; }

    /// <summary>
    /// Gets the duration of a closing from open.
    /// </summary>
    public TimeSpan CollapseDuration { get; }

    /// <summary>
    /// Gets the curve of a closing, from open to closed.
    /// </summary>
    public Curve CollapseCurve { get; }
}
