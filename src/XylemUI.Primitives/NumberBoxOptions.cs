using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The range, the steps, the reading and the writing of the text, and the looks of a number box (design §13.1, "文字の入力の組",
/// "NumberBox").
/// </summary>
public sealed record NumberBoxOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NumberBoxOptions";
        }

        var text = RecordText.Begin("NumberBoxOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the smallest value; <see langword="null"/>, the default, for none. A typed value below it is not moved into the range: it
    /// is a problem, and marks the box invalid; the arrows, the wheel, and the buttons stop at it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a number.</exception>
    public double? Min
    {
        get;
        init =>
            field =
                value is { } number && double.IsNaN(number)
                    ? throw new ArgumentOutOfRangeException(nameof(Min), number, "The Min of a number box is a number.")
                    : value;
    }

    /// <summary>
    /// Gets the largest value; <see langword="null"/>, the default, for none. As <see cref="Min"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a number.</exception>
    public double? Max
    {
        get;
        init =>
            field =
                value is { } number && double.IsNaN(number)
                    ? throw new ArgumentOutOfRangeException(nameof(Max), number, "The Max of a number box is a number.")
                    : value;
    }

    /// <summary>
    /// Gets the range as a signal, for a range that changes while the box is shown; <see langword="null"/>, the default, for
    /// <see cref="Min"/> and <see cref="Max"/>, which are then left out. A change keeps the box, its text, and its focus: the value
    /// is moved into the new range, and the buttons, the keys, the reading, and assistive technology use the new ends (WinUI's
    /// NumberBox, whose Minimum and Maximum can change, NumberBox.cpp lines 277 to 293).
    /// </summary>
    public IReadOnlySignal<NumberBoxRange>? Range { get; init; }

    /// <summary>
    /// Gets how far Up, Down, a notch of the wheel, and the buttons move the value; 1 by default. Its fraction digits, or those of
    /// <see cref="LargeStep"/> when it has more, are those the default format shows, and a value read or moved is rounded to them
    /// (Fluent v9's precision).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0 or not finite.</exception>
    public double Step
    {
        get;
        init => field = CheckStep(value, nameof(Step));
    } = 1;

    /// <summary>
    /// Gets how far Page Up and Page Down move the value; <see langword="null"/>, the default, for 10 times <see cref="Step"/>. With
    /// more fraction digits than <see cref="Step"/>, its digits are the ones the default format shows and values are rounded to.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0 or not finite.</exception>
    public double? LargeStep
    {
        get;
        init => field = value is { } step ? CheckStep(step, nameof(LargeStep)) : null;
    }

    /// <summary>
    /// Gets or initializes a value indicating whether the box shows the buttons that increase and decrease the value; <see langword="true"/> by default.
    /// </summary>
    public bool SpinButtons { get; init; } = true;

    /// <summary>
    /// Gets or initializes a value indicating whether a move past one end of the range goes on from the other end; <see langword="false"/> by default. It works only
    /// when both <see cref="Min"/> and <see cref="Max"/> are given.
    /// </summary>
    public bool Wrap { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the box computes the text as an expression of the four operations, powers (<c>^</c>), and parentheses when it
    /// reads it; <see langword="false"/> by default. A division by 0 and an expression that cannot be computed are unreadable.
    /// </summary>
    public bool AcceptsExpression { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether an empty box is a problem; the form field's <see cref="FieldContext.Required"/> makes it one too.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Gets the format the box writes and reads the value with: a decimal, a percent, or a currency format;
    /// <see langword="null"/>, the default, for the window locale's decimal format with the fraction digits of <see cref="Step"/> (or of <see cref="LargeStep"/>).
    /// </summary>
    public NumberFormatter? Formatter { get; init; }

    /// <summary>
    /// Gets the function that reads the text, which returns <see langword="null"/> for text that is no number; it wins over
    /// <see cref="Formatter"/>.
    /// </summary>
    public Func<ReadOnlySpan<char>, double?>? Parse { get; init; }

    /// <summary>
    /// Gets the function that writes the value; it wins over <see cref="Formatter"/>.
    /// </summary>
    public Func<double, string>? Format { get; init; }

    /// <summary>
    /// Gets the look of a button that increases or decreases the value: it takes which button and the button, and returns what
    /// shows it; <see langword="null"/>, the default, shows the button as it is.
    /// </summary>
    public Func<NumberBoxButton, Element, Element>? SpinButton { get; init; }

    /// <summary>
    /// Gets what a theme runs to give the box's text field its look (<see cref="TextFieldOptions"/>); <see langword="null"/> for none.
    /// </summary>
    internal TextFieldDress? Dress { get; init; }

    /// <summary>
    /// Gets what makes the content of a button that increases or decreases the value; <see langword="null"/> for the part's own
    /// marks. A theme gives its icons here.
    /// </summary>
    internal Func<NumberBoxButton, Element>? ButtonContent { get; init; }

    /// <summary>
    /// Gets the signal the box writes whether it found a problem in its text to, which a theme's look reads; <see langword="null"/>
    /// for none.
    /// </summary>
    internal Signal<bool>? Invalid { get; init; }

    /// <summary>
    /// Gets the box's name when the app gives none and no label names it: a color number field's channel.
    /// </summary>
    internal Func<string>? DefaultName { get; init; }

    /// <summary>
    /// Gets a value indicating whether the box shows every digit of its value and reads typed text with no rounding, whatever its
    /// steps: a data grid's editor, which edits the value as the app holds it (design §13.1, "列の型ごとの既定の編集の部品").
    /// </summary>
    internal bool AllDigits { get; init; }

    /// <summary>
    /// Gets the signal the box writes the text of what it found wrong to, <see langword="null"/> when nothing: a data grid's editor,
    /// which refuses to commit while there is one (design §13.1, "編集の公開の形"); <see langword="null"/> for none.
    /// </summary>
    internal Signal<string?>? InputError { get; init; }

    /// <summary>
    /// Gets what runs after Enter read the box's text: a data grid's editor, which commits on Enter (design §13.1, "列の型ごとの既定の
    /// 編集の部品"); <see langword="null"/> for nothing.
    /// </summary>
    internal Action? Submitted { get; init; }

    private static double CheckStep(double value, string name) =>
        value > 0 && double.IsFinite(value)
            ? value
            : throw new ArgumentOutOfRangeException(name, value, $"The {name} of a number box is above 0 and finite.");
}

/// <summary>
/// The range of a number box that can change (<see cref="NumberBoxOptions.Range"/>): its smallest and its largest value,
/// <see langword="null"/> for none.
/// </summary>
public readonly record struct NumberBoxRange
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NumberBoxRange"/> struct.
    /// </summary>
    /// <param name="min">The smallest value; <see langword="null"/> for none.</param>
    /// <param name="max">The largest value; <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not a number, or <paramref name="min"/> is above
    /// <paramref name="max"/>.</exception>
    public NumberBoxRange(double? min, double? max)
    {
        if (min is { } low && double.IsNaN(low))
        {
            throw new ArgumentOutOfRangeException(nameof(min), low, "The Min of a number box is a number.");
        }

        if (max is { } high && double.IsNaN(high))
        {
            throw new ArgumentOutOfRangeException(nameof(max), high, "The Max of a number box is a number.");
        }

        if (min > max)
        {
            throw new ArgumentOutOfRangeException(nameof(min), min, "The Min of a number box is not above its Max.");
        }

        Min = min;
        Max = max;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NumberBoxRange";
        }

        var text = RecordText.Begin("NumberBoxRange");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the smallest value; <see langword="null"/> for none.
    /// </summary>
    public double? Min { get; }

    /// <summary>
    /// Gets the largest value; <see langword="null"/> for none.
    /// </summary>
    public double? Max { get; }
}
