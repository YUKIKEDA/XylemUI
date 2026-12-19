using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The bar, the marks and labels, and the looks of an annotated scroll bar (design §13.1, "The shape of the annotated scroll bar").
/// </summary>
public sealed record AnnotatedScrollBarOptions
{
    private static readonly ScrollBarOptions AlwaysShown = new() { Visibility = ScrollBarVisibility.Always };

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AnnotatedScrollBarOptions";
        }

        var text = RecordText.Begin("AnnotatedScrollBarOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets when the bar shows, its sizes, and the look of its track, thumb, and arrows; by default a bar that always shows
    /// (<see cref="ScrollBarVisibility.Always"/>). While the bar hides, its marks and labels hide with it.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ScrollBarOptions Bar
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Bar));
    } = AlwaysShown;

    /// <summary>
    /// Gets the marks drawn on the track, in the order of their starts; <see langword="null"/> for none.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<ScrollMark>>? Marks { get; init; }

    /// <summary>
    /// Gets the labels put beside the track, in the order of their positions; <see langword="null"/> for none.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<ScrollLabel>>? Labels { get; init; }

    /// <summary>
    /// Gets the look of each kind of mark; <see langword="null"/> draws no marks. The bar calls it when it joins the marks again, in
    /// an effect, so that a signal it reads (the theme) joins them again when it changes.
    /// </summary>
    public Func<int, ScrollMarkLook>? Mark { get; init; }

    /// <summary>
    /// Gets what makes the element of a label; <see langword="null"/> shows no labels.
    /// </summary>
    public Func<ScrollLabel, Element>? Label { get; init; }

    /// <summary>
    /// Gets what makes the detail label that follows the pointer over the bar, given the position of the content under the pointer
    /// (for the bar of a virtualized list, a row's index with its fraction); <see langword="null"/> shows none. It is made each time
    /// the label opens, and not again as the pointer moves.
    /// </summary>
    public Func<IReadOnlySignal<double>, Element>? Detail { get; init; }

    /// <summary>
    /// Gets what makes the ghost of the thumb, drawn where a press would put the thumb while a mouse or a pen is over the bar;
    /// <see langword="null"/> draws none.
    /// </summary>
    public Func<ScrollBarLook, Element>? Ghost { get; init; }

    /// <summary>
    /// Gets how far an arrow moves the position, in logical pixels; <see langword="null"/>, by default, for an eighth of the
    /// viewport's length (WinUI's <c>AnnotatedScrollBar</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0 or less, or not a finite number.</exception>
    public double? SmallChange
    {
        get;
        init =>
            field =
                value is null || (double.IsFinite(value.Value) && value.Value > 0)
                    ? value
                    : throw new ArgumentOutOfRangeException(
                        nameof(SmallChange),
                        value,
                        "The SmallChange of an annotated scroll bar is a finite number above 0."
                    );
    }

    /// <summary>
    /// Gets what the bar asks before it writes a position it moves to: the position, between 0 and the largest position, in the
    /// coordinates of the scroll position (for the bar of a virtualized list too), and what moves it. A <see langword="false"/>
    /// keeps the position; a drag or a held arrow goes on and asks again at its next move. <see langword="null"/> always writes.
    /// </summary>
    public Func<double, AnnotatedScrollBarScrollKind, bool>? Scrolling { get; init; }
}
