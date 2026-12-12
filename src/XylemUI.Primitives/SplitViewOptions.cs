using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One pane of a split view (design §13.1, "The container group", "SplitView"): its size, its bounds, whether it keeps its size in
/// pixels, whether it collapses, and the name its splitter takes.
/// </summary>
/// <param name="Size">The pane's size along the split view's axis, written both ways: logical pixels in a pane that
/// <see cref="KeepsPixels"/>, else a weight, which shares the room the panes that keep pixels leave in proportion to the other
/// weights. A drag and the splitter's keys write it.</param>
public sealed record SplitPane(Signal<double> Size)
{
    /// <summary>
    /// Gets the smallest size of the pane in logical pixels, 0 by default; a drag and the keys stop there.
    /// </summary>
    public double Minimum { get; init; }

    /// <summary>
    /// Gets the largest size of the pane in logical pixels, none by default; a drag and the keys stop there.
    /// </summary>
    public double Maximum { get; init; } = double.PositiveInfinity;

    /// <summary>
    /// Gets a value indicating whether <see cref="Size"/> is in logical pixels, which a change of the window's size keeps; the
    /// other panes take what is left. A window too small for them shrinks them toward their <see cref="Minimum"/>, with no change of
    /// the signal.
    /// </summary>
    public bool KeepsPixels { get; init; }

    /// <summary>
    /// Gets a value indicating whether Enter on the pane's splitter collapses it and gives it back; a splitter whose pane before it
    /// collapses acts on that one, else on the pane after it.
    /// </summary>
    public bool Collapsible { get; init; }

    /// <summary>
    /// Gets whether the pane is collapsed, written both ways; <see langword="null"/>, the default, keeps it in the split view. A
    /// collapsed pane is hidden and takes no room, its content's scope is paused, and its <see cref="Size"/> stays as it was, so
    /// that the pane comes back at that size. The app may collapse a pane that is not <see cref="Collapsible"/>; Enter does not.
    /// </summary>
    public Signal<bool>? IsCollapsed { get; init; }

    /// <summary>
    /// Gets the name assistive technology reads for a splitter whose pane this is, as its splitter acts on it; a debug build stops
    /// on a splitter whose pane has none.
    /// </summary>
    public string? Name { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SplitPane";
        }

        var text = RecordText.Begin("SplitPane");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The axis of a split view, the move of its splitter's arrows, and the look and the thickness of its splitters (design §13.1, "The
/// container group", "SplitView").
/// </summary>
public sealed record SplitViewOptions
{
    /// <summary>
    /// Gets the axis the panes run along: <see cref="SemanticsOrientation.Horizontal"/>, the default, puts them side by side with
    /// splitters that run down; <see cref="SemanticsOrientation.Vertical"/> puts them one over the other.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/> or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "A split view runs vertically or horizontally.");
    } = SemanticsOrientation.Horizontal;

    /// <summary>
    /// Gets how far one arrow moves a splitter, in logical pixels; 10 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a positive finite number.</exception>
    public double KeyboardStep
    {
        get;
        init =>
            field =
                double.IsFinite(value) && value > 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(KeyboardStep), value, "The keyboard step of a split view is a positive number.");
    } = 10;

    /// <summary>
    /// Gets the function that makes a splitter's line, which takes its thickness in the layout between two panes; it is called once
    /// for each splitter, and the signals of the look change it. <see langword="null"/>, the default, makes an empty box.
    /// </summary>
    public Func<SplitterLook, Element>? Splitter { get; init; }

    /// <summary>
    /// Gets the thickness of the band a splitter is pressed, focused, and read in, in logical pixels, 8 by default; the band is
    /// centered on the line and lies over the panes on both sides.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least 0.</exception>
    public double HitThickness
    {
        get;
        init =>
            field =
                double.IsFinite(value) && value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(HitThickness), value, "The hit thickness of a split view is not negative.");
    } = 8;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SplitViewOptions";
        }

        var text = RecordText.Begin("SplitViewOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What the function that makes a splitter's line sees of it (design §13.1, "The container group", "SplitView"): the way the line
/// runs, and whether the splitter is dragged and focused. The line is made once, and the signals change it.
/// </summary>
/// <param name="Orientation">The way the line runs: <see cref="SemanticsOrientation.Vertical"/> between panes side by side,
/// <see cref="SemanticsOrientation.Horizontal"/> between panes one over the other.</param>
/// <param name="IsDragging">Whether the pointer drags the splitter.</param>
/// <param name="IsFocused">Whether the splitter has the focus.</param>
public readonly record struct SplitterLook(SemanticsOrientation Orientation, IReadOnlySignal<bool> IsDragging, IReadOnlySignal<bool> IsFocused)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SplitterLook";
        }

        var text = RecordText.Begin("SplitterLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
