using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a pager control shows the page (design §13.1, "The navigation group", "PagerControl", Q16; WinUI's PagerControlDisplayMode).
/// </summary>
public enum PagerDisplayMode : byte
{
    /// <summary>
    /// A select below 10 pages, and a number box from 10 pages on and while the number of pages is not known (WinUI's
    /// PagerControl.cpp lines 57 and 267 to 278).
    /// </summary>
    Auto,

    /// <summary>
    /// A select of the pages (<see cref="Primitive.Select{T}(Signal{T}, IReadOnlySignal{IReadOnlyList{T}}, Func{T, Element}, SelectOptions{T}?)"/>) in the text "Page [select] of N".
    /// </summary>
    Select,

    /// <summary>
    /// A number box of the page (<see cref="Primitive.NumberBox(Signal{double?}, NumberBoxOptions?)"/>) in the text "Page [number box] of N".
    /// </summary>
    NumberBox,

    /// <summary>
    /// A row of a button for each page, with the pages far from the selected one left out after the first and before the last
    /// (WinUI's PagerControl.cpp lines 524 to 558).
    /// </summary>
    ButtonPanel,
}

/// <summary>
/// When a pager control's first, previous, next, or last button shows (design §13.1, "The navigation group", "PagerControl", Q16;
/// WinUI's PagerControlButtonVisibility, PagerControl.idl lines 15 to 20).
/// </summary>
public enum PagerEdgeButton : byte
{
    /// <summary>
    /// The button shows, disabled at the end it goes to.
    /// </summary>
    Visible,

    /// <summary>
    /// The button keeps its place, and at the end it goes to it is disabled and has no opacity.
    /// </summary>
    HiddenOnEdge,

    /// <summary>
    /// The part makes no button.
    /// </summary>
    Hidden,
}

/// <summary>
/// What the function that makes a page button of a pager control sees of it (design §13.1, "The navigation group", "PagerControl").
/// </summary>
/// <param name="Index">The page of the button, from 0.</param>
/// <param name="IsSelected">Whether the button's page is the selected one, as a signal, which changes the look made once.</param>
public readonly record struct PageButtonLook(int Index, IReadOnlySignal<bool> IsSelected)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PageButtonLook";
        }

        var text = RecordText.Begin("PageButtonLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The settings of a pager control (design §13.1, "The navigation group", "PagerControl", Q16): how it shows the page, which of its
/// four buttons show, and the looks of its page buttons and of the places it leaves out.
/// </summary>
public sealed record PagerControlOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PagerControlOptions";
        }

        var text = RecordText.Begin("PagerControlOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets how the pager shows the page; <see cref="PagerDisplayMode.Auto"/> by default.
    /// </summary>
    public PagerDisplayMode DisplayMode { get; init; }

    /// <summary>
    /// Gets when the button that goes to the first page shows; <see cref="PagerEdgeButton.Visible"/> by default (WinUI's
    /// FirstButtonVisibility, PagerControl.idl line 54, whose default is the type's first value).
    /// </summary>
    public PagerEdgeButton FirstButton { get; init; }

    /// <summary>
    /// Gets when the button that goes to the page before shows; <see cref="PagerEdgeButton.Visible"/> by default.
    /// </summary>
    public PagerEdgeButton PreviousButton { get; init; }

    /// <summary>
    /// Gets when the button that goes to the page after shows; <see cref="PagerEdgeButton.Visible"/> by default.
    /// </summary>
    public PagerEdgeButton NextButton { get; init; }

    /// <summary>
    /// Gets when the button that goes to the last page shows; <see cref="PagerEdgeButton.Visible"/> by default. While the number of
    /// pages is not known, the pager makes no such button (WinUI's InfiniteItems state, PagerControl.xaml lines 136 to 140).
    /// </summary>
    public PagerEdgeButton LastButton { get; init; }

    /// <summary>
    /// Gets the function that makes the look of a page button of <see cref="PagerDisplayMode.ButtonPanel"/>, a node of the current
    /// tree with no parent, which the pager makes a list item that takes the focus; <see langword="null"/>, the default, for the
    /// page's number as text.
    /// </summary>
    public Func<PageButtonLook, Element>? PageButton { get; init; }

    /// <summary>
    /// Gets the function that makes the look of a place <see cref="PagerDisplayMode.ButtonPanel"/> leaves pages out at, which takes
    /// no focus and which assistive technology does not read; <see langword="null"/>, the default, for the text "…".
    /// </summary>
    public Func<Element>? EllipsisLook { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that goes to the first page, which the pager makes;
    /// <see langword="null"/>, the default, for the text "«".
    /// </summary>
    public Func<Element>? FirstIcon { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that goes to the page before; <see langword="null"/>, the default, for
    /// the text "‹".
    /// </summary>
    public Func<Element>? PreviousIcon { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that goes to the page after; <see langword="null"/>, the default, for
    /// the text "›".
    /// </summary>
    public Func<Element>? NextIcon { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that goes to the last page; <see langword="null"/>, the default, for
    /// the text "»".
    /// </summary>
    public Func<Element>? LastIcon { get; init; }
}
