using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A label that an annotated scroll bar puts beside its track at a position of the content (design §13.1, "The shape of the
/// annotated scroll bar"): a heading of a long document, the first letter of a group of names.
/// </summary>
/// <param name="Position">Where the label goes: a position of the content, in the coordinates of the scroll position; for the bar of
/// a virtualized list, a row's index, whose fraction is a share of that row.</param>
/// <param name="Text">The label's text, which <see cref="AnnotatedScrollBarOptions.Label"/> shows.</param>
public readonly record struct ScrollLabel(double Position, string Text)
{
    /// <summary>
    /// Gets where the label goes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double Position
    {
        get;
        init => field = Finite(value, nameof(Position));
    } = Finite(Position, nameof(Position));

    /// <summary>
    /// Gets the label's text.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Text
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Text));
    } = Text ?? throw new ArgumentNullException(nameof(Text));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollLabel";
        }

        var text = RecordText.Begin("ScrollLabel");
        return RecordText.End(text, PrintMembers(text));
    }

    private static double Finite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The position of a scroll label is a finite number.");
}
