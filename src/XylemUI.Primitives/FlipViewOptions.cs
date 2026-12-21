using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which way a flip view runs, what its buttons look like, and how its pages are found by typing (design §13.1, "FlipView").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record FlipViewOptions<T>
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FlipViewOptions";
        }

        var text = RecordText.Begin("FlipViewOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets which way the pages run: <see cref="SemanticsOrientation.Horizontal"/>, the default, puts them side by side and its
    /// buttons at the left and the right; <see cref="SemanticsOrientation.Vertical"/> puts them one above the other and its buttons at
    /// the top and the bottom.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/> or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "A flip view runs horizontally or vertically.");
    } = SemanticsOrientation.Horizontal;

    /// <summary>
    /// Gets what makes the content of the button that shows the page before and of the one that shows the page after; it is called
    /// once for each when the flip view is made. With <see langword="null"/>, the default, the flip view has no buttons.
    /// </summary>
    public Func<FlipButtonLook, Element>? Button { get; init; }

    /// <summary>
    /// Gets the text a page is found by when the user types its first letters, as a select finds an option; <see langword="null"/>,
    /// the default, finds none. It is called for the items in turn at each letter, so it returns a text the item keeps.
    /// </summary>
    public Func<T, string>? TextOf { get; init; }
}

/// <summary>
/// What the function that makes the content of a flip view's button sees of it (design §13.1, "FlipView").
/// </summary>
/// <param name="Direction">Which page the button shows: <see cref="ScrollDirection.Backward"/> the one before, and
/// <see cref="ScrollDirection.Forward"/> the one after.</param>
/// <param name="IsEnabled">Whether there is a page that way; the button is disabled at that end.</param>
public readonly record struct FlipButtonLook(ScrollDirection Direction, IReadOnlySignal<bool> IsEnabled)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FlipButtonLook";
        }

        var text = RecordText.Begin("FlipButtonLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
