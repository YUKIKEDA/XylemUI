using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// When a pager's button shows (design §13.1, "The navigation group", "PipsPager", Q15; WinUI's PipsPagerButtonVisibility).
/// </summary>
public enum PagerButtonVisibility : byte
{
    /// <summary>
    /// The part makes no button.
    /// </summary>
    Collapsed,

    /// <summary>
    /// The button shows; at an end that it cannot go past, it keeps its place hidden and disabled.
    /// </summary>
    Visible,

    /// <summary>
    /// The button keeps its place, and shows while the pointer is over the pager or the keyboard moved the focus into it; at an end
    /// that it cannot go past, it stays hidden and disabled.
    /// </summary>
    VisibleOnPointerOver,
}

/// <summary>
/// What the function that makes a pip of a pips pager sees of it (design §13.1, "The navigation group", "PipsPager").
/// </summary>
/// <param name="Index">The page of the pip, from 0.</param>
/// <param name="IsSelected">Whether the pip's page is the selected one, as a signal, which changes the look made once.</param>
public readonly record struct PipLook(int Index, IReadOnlySignal<bool> IsSelected)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PipLook";
        }

        var text = RecordText.Begin("PipLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The settings of a pips pager (design §13.1, "The navigation group", "PipsPager", Q15 and Q28): its direction, how many pips show
/// at once, whether its buttons go round past the ends, when its buttons show, and their content.
/// </summary>
public sealed record PipsPagerOptions
{
    private readonly SemanticsOrientation _orientation = SemanticsOrientation.Horizontal;
    private readonly int _maxVisiblePips = 5;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PipsPagerOptions";
        }

        var text = RecordText.Begin("PipsPagerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the direction the pips run in: <see cref="SemanticsOrientation.Horizontal"/>, the default (WinUI's PipsPager.idl lines
    /// 53 and 54), whose pips the left and the right arrows move between, or <see cref="SemanticsOrientation.Vertical"/>, whose pips
    /// the up and the down arrows move between.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is neither of the two.</exception>
    public SemanticsOrientation Orientation
    {
        get => _orientation;
        init => _orientation = value is SemanticsOrientation.Horizontal or SemanticsOrientation.Vertical ? value : throw Unknown(value);
    }

    private static ArgumentOutOfRangeException TooFew(int value) => new(nameof(value), value, "A pips pager shows 1 pip or more.");

    private static ArgumentOutOfRangeException Unknown(SemanticsOrientation value) =>
        new(nameof(value), value, "A pips pager runs horizontally or vertically.");

    /// <summary>
    /// Gets how many pips show at once, 5 by default (WinUI's PipsPager.idl lines 50 and 51, Avalonia's PipsPager.cs lines 48 and
    /// 49); with more pages, the row scrolls to bring the selected pip to its middle.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxVisiblePips
    {
        get => _maxVisiblePips;
        init => _maxVisiblePips = value >= 1 ? value : throw TooFew(value);
    }

    /// <summary>
    /// Gets a value indicating whether the buttons go round: the previous button on the first page goes to the last, and the next
    /// button on the last page to the first (WinUI's PipsPagerWrapMode.Wrap). Off by default; the arrows stop at the ends either way.
    /// </summary>
    public bool Wrap { get; init; }

    /// <summary>
    /// Gets when the button that goes to the page before shows; <see cref="PagerButtonVisibility.Collapsed"/>, the default, for none.
    /// </summary>
    public PagerButtonVisibility PreviousButton { get; init; }

    /// <summary>
    /// Gets when the button that goes to the page after shows; <see cref="PagerButtonVisibility.Collapsed"/>, the default, for none.
    /// </summary>
    public PagerButtonVisibility NextButton { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that goes to the page before, which the pager makes;
    /// <see langword="null"/>, the default, for the text "‹" (horizontal) or "˄" (vertical).
    /// </summary>
    public Func<Element>? PreviousIcon { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that goes to the page after, which the pager makes;
    /// <see langword="null"/>, the default, for the text "›" (horizontal) or "˅" (vertical).
    /// </summary>
    public Func<Element>? NextIcon { get; init; }
}
