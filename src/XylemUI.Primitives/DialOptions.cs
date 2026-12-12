using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The range, the steps, the angles, the input, and the look of a dial (design §13.1, "The selection group", "Dial"): the range and
/// the steps as a slider's (<see cref="SliderOptions"/>).
/// </summary>
public sealed record DialOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialOptions";
        }

        var text = RecordText.Begin("DialOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the smallest value; 0 by default. A <see cref="Minimum"/> above <see cref="Maximum"/> is refused when the dial is made;
    /// the two equal make a dial that does not move.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double Minimum
    {
        get;
        init => field = CheckFinite(value, nameof(Minimum));
    }

    /// <summary>
    /// Gets the largest value; 100 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double Maximum
    {
        get;
        init => field = CheckFinite(value, nameof(Maximum));
    } = 100;

    /// <summary>
    /// Gets the step: the user's values are multiples of it from <see cref="Minimum"/>, also in a drag, and an arrow key moves the
    /// value by it. 0, the default, takes any value, and an arrow moves the value by a hundredth of the range.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public double Step
    {
        get;
        init => field = CheckStep(value, nameof(Step));
    }

    /// <summary>
    /// Gets how far Page Up and Page Down move the value. 0, the default, is ten times <see cref="Step"/>, or a tenth of the range
    /// when the step is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public double LargeStep
    {
        get;
        init => field = CheckStep(value, nameof(LargeStep));
    }

    /// <summary>
    /// Gets what is called when a change ends and the value changed: at the release of a drag or a press, after each key that moved
    /// the value, and after assistive technology set it; <see langword="null"/> for nothing. It reads the value from the signal.
    /// </summary>
    public Action? ChangeEnd { get; init; }

    /// <summary>
    /// Gets the text that assistive technology reads for a value; <see langword="null"/> reads the number in the window's locale
    /// (<see cref="LocaleData.DecimalFormat"/>), as a value text, so that a screen reader does not read its share of the range.
    /// </summary>
    public Func<double, string>? ValueText { get; init; }

    /// <summary>
    /// Gets how a drag turns into the value; <see cref="DialInputMode.Circular"/> by default.
    /// </summary>
    public DialInputMode InputMode { get; init; }

    /// <summary>
    /// Gets the angle of <see cref="Minimum"/>, in degrees from the top, clockwise; -140 by default (Qt Quick's <c>Dial</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double StartAngle
    {
        get;
        init => field = CheckFinite(value, nameof(StartAngle));
    } = -140;

    /// <summary>
    /// Gets the angle of <see cref="Maximum"/>, in degrees from the top, clockwise; 140 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double EndAngle
    {
        get;
        init => field = CheckFinite(value, nameof(EndAngle));
    } = 140;

    /// <summary>
    /// Gets a value indicating whether a circular drag turns past the seam between the two ends to the other end. The keys stop at
    /// the ends all the same. <see langword="false"/> by default.
    /// </summary>
    public bool Wrap { get; init; }

    /// <summary>
    /// Gets what makes the dial's element, which takes the focus, the press, and the information for assistive technology, and draws
    /// the arc and the mark by reading the value. <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<Element>? Face { get; init; }

    private static double CheckFinite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The {name} of a dial is a finite number.");

    private static double CheckStep(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, $"The {name} of a dial is 0 or a finite number above 0.");
}
