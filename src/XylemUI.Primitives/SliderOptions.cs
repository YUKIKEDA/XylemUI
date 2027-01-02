using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The range, the steps, the orientation, and the look of a slider and a range slider (design §13.1, "The selection group",
/// "Slider").
/// </summary>
public sealed record SliderOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SliderOptions";
        }

        var text = RecordText.Begin("SliderOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the smallest value; 0 by default. A <see cref="Minimum"/> above <see cref="Maximum"/> is refused when the slider is
    /// made; the two equal make a slider that does not move.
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
    /// Gets the step: the user's values are multiples of it from <see cref="Minimum"/>, and an arrow key moves the value by it. 0,
    /// the default, takes any value, and an arrow moves the value by a hundredth of the range.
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
    /// Gets which way the slider runs, which it also tells assistive technology; <see cref="SemanticsOrientation.Horizontal"/> by
    /// default. A horizontal slider's value grows to the right, a vertical one's up.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/>, or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Horizontal or SemanticsOrientation.Vertical
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "The Orientation of a slider is horizontal or vertical.");
    } = SemanticsOrientation.Horizontal;

    /// <summary>
    /// Gets a value indicating whether the value grows the other way along the track: to the left, or down. The thumbs' places, the
    /// value a press on the track gives, and the arrow keys follow it; Page Up, Page Down, Home, and End do not.
    /// </summary>
    public bool IsDirectionReversed { get; init; }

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
    /// Gets the name of a range slider's start thumb, read again when the signals it reads change, as a language's strings
    /// (<c>() =&gt; strings.Get().Minimum</c>); <see langword="null"/> takes the slider's name, the
    /// <see cref="AccessibilityInfo.Name"/> the app gives the element the slider returns.
    /// </summary>
    public Func<string>? StartName { get; init; }

    /// <summary>
    /// Gets the name of a range slider's end thumb, read again when the signals it reads change; <see langword="null"/> takes the
    /// slider's name, as <see cref="StartName"/>.
    /// </summary>
    public Func<string>? EndName { get; init; }

    /// <summary>
    /// Gets what makes the track: the element the slider lays out, whose size is the slider's, and which draws the fill by reading
    /// the value. <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<Element>? Track { get; init; }

    /// <summary>
    /// Gets what makes each thumb: the element the slider moves to the value with a transform, which takes the focus, the press,
    /// and the information for assistive technology. <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<SliderThumb, Element>? Thumb { get; init; }

    /// <summary>
    /// Gets what makes the content of a thumb's value tip, for the thumb it is given, shown over a horizontal slider's thumb and
    /// left of a vertical one's while a press holds it, 500 ms after the release, and from a key until the thumb loses the focus.
    /// <see langword="null"/> shows none.
    /// </summary>
    public Func<SliderThumb, Element>? ValueTip { get; init; }

    /// <summary>
    /// Gets a value indicating whether an arrow or a page at an end of the range goes on from the other end: a color slider's hue
    /// (design §13.1, "選ぶ組の残り", "色の選択").
    /// </summary>
    internal bool Wraps { get; init; }

    /// <summary>
    /// Gets the name of the slider's thumb when the app gives none: a color slider's channel.
    /// </summary>
    internal Func<string>? DefaultName { get; init; }

    /// <summary>
    /// Gets the context of the slider's keys: a color slider's adds Control with an arrow.
    /// </summary>
    internal string KeyContext { get; init; } = PrimitiveKeyBindings.SliderContext;

    private static double CheckFinite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The {name} of a slider is a finite number.");

    private static double CheckStep(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, $"The {name} of a slider is 0 or a finite number above 0.");
}
