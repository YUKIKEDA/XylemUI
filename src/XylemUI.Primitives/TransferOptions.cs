using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a transfer's button does (design §13.1, "選ぶ組の残り", "Transfer").
/// </summary>
public enum TransferMove : byte
{
    /// <summary>
    /// Moves the checked items of the source list to the target list.
    /// </summary>
    ToTarget,

    /// <summary>
    /// Moves the checked items of the target list back to the source list.
    /// </summary>
    ToSource,

    /// <summary>
    /// Takes one item out of the target list of a one-way transfer: the button in each of its rows.
    /// </summary>
    Remove,
}

/// <summary>
/// One of a transfer's two lists (design §13.1, "Transfer").
/// </summary>
public enum TransferSide : byte
{
    /// <summary>
    /// The list of the items not chosen, on the left.
    /// </summary>
    Source,

    /// <summary>
    /// The list of the chosen items, on the right.
    /// </summary>
    Target,
}

/// <summary>
/// What the function that makes a transfer's button sees of it (design §13.1, "Transfer"): what it does, and whether it can be
/// pressed. The function makes the whole button; the transfer disables it while it cannot be pressed and names it.
/// </summary>
/// <param name="Move">What the button does.</param>
/// <param name="IsEnabled">Whether the button can be pressed: a move button while its list has a checked item that can be chosen, a
/// row's remove button while its item can be chosen.</param>
public readonly record struct TransferButtonLook(TransferMove Move, IReadOnlySignal<bool> IsEnabled)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TransferButtonLook";
        }

        var text = RecordText.Begin("TransferButtonLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What the function that makes a transfer list's "all" check box sees of it (design §13.1, "Transfer", decision (9)): the list,
/// the check of all its items that can be chosen, and the numbers a header shows.
/// </summary>
/// <param name="Side">The list.</param>
/// <param name="Checked">Whether all the items of the list that can be chosen are checked: <see langword="true"/> for all,
/// <see langword="false"/> for none (and while the list has none that can be chosen), <see langword="null"/> for some.</param>
/// <param name="CheckedCount">The number of the checked items of the list that can be chosen.</param>
/// <param name="Count">The number of the items the list shows, the search's matches while it has one.</param>
public readonly record struct TransferHeaderLook(
    TransferSide Side,
    IReadOnlySignal<bool?> Checked,
    IReadOnlySignal<int> CheckedCount,
    IReadOnlySignal<int> Count
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TransferHeaderLook";
        }

        var text = RecordText.Begin("TransferHeaderLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The parts of one of a transfer's lists that the function that arranges its panel places (design §13.1, "Transfer"): the header,
/// the search field, and the list box, which the transfer made, named, and joined to the order of Tab.
/// </summary>
/// <param name="Side">The list.</param>
/// <param name="Header">The header: the "all" check box and the title after it, the title alone in a one-way target list, or none
/// when that list has no title.</param>
/// <param name="Search">The search field, or none while <see cref="TransferOptions{T}.Search"/> is off.</param>
/// <param name="List">The list box.</param>
/// <param name="Count">The number of the items the list shows, the search's matches while it has one: 0 for a panel that may show
/// that it is empty.</param>
public readonly record struct TransferPanelLook(TransferSide Side, Element Header, Element Search, Element List, IReadOnlySignal<int> Count)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TransferPanelLook";
        }

        var text = RecordText.Begin("TransferPanelLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The buttons between a transfer's lists that the function that arranges them places (design §13.1, "Transfer").
/// </summary>
/// <param name="ToTarget">The button that moves the checked items to the target list.</param>
/// <param name="ToSource">The button that moves them back, or none in a one-way transfer.</param>
public readonly record struct TransferButtonsLook(Element ToTarget, Element ToSource)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TransferButtonsLook";
        }

        var text = RecordText.Begin("TransferButtonsLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Which ways a transfer moves, whether its lists have a search, which items can be chosen, and its titles (design §13.1,
/// "Transfer").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record TransferOptions<T>
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TransferOptions";
        }

        var text = RecordText.Begin("TransferOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the items move only to the target list (design §13.1, "Transfer", question 16; Ant Design's
    /// <c>oneWay</c>): there is no button that moves them back, the target list has no checks and no "all" check box, and each of
    /// its rows has a button that takes its item out (<see cref="TransferMove.Remove"/>), as Enter and a double click on the row
    /// do. <see langword="false"/> by default.
    /// </summary>
    public bool OneWay { get; init; }

    /// <summary>
    /// Gets a value indicating whether each list has a search field above it that shows only the items whose text contains what is
    /// typed, in either case. <see langword="false"/> by default. While it is <see langword="false"/>,
    /// <see cref="SearchField"/> is not called.
    /// </summary>
    public bool Search { get; init; }

    /// <summary>
    /// Gets what makes a list's search field from the text typed in it, written both ways, while <see cref="Search"/> is
    /// <see langword="true"/>; <see langword="null"/>, the default, makes
    /// <see cref="Primitive.SearchField(Signal{string}, SearchFieldOptions?)"/>. It is called once for each list.
    /// </summary>
    public Func<Signal<string>, Element>? SearchField { get; init; }

    /// <summary>
    /// Gets when the lists' scroll bars show, how thick they are, and what draws them, as
    /// <see cref="ListBoxOptions{T, TKey}.ScrollBars"/> gives a list box's; <see langword="null"/> for the defaults.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets what makes the rectangle a rubber band draws over a list's rows, as
    /// <see cref="ListBoxOptions{T, TKey}.RubberBandLook"/> gives a list box's; <see langword="null"/>, the default, draws none.
    /// </summary>
    public Func<Element>? RubberBandLook { get; init; }

    /// <summary>
    /// Gets the look of a row of a one-way target list, as <see cref="TokenFieldOptions{T}.Chip"/> gives a chip's: given the row's
    /// look and its remove button, it returns the row, the node the list makes take the focus, with the button in it;
    /// <see langword="null"/>, the default, makes a row of the row function's look, grown, and the button. It is called once for each
    /// row the list makes, and makes the row's content itself, since a theme's row function draws the rows of a list with check
    /// boxes. A row without the button throws <see cref="InvalidOperationException"/> when the list makes it. The button's name, its disabled state, that
    /// Tab does not stop at it, and where the focus goes after a removal stay the transfer's.
    /// </summary>
    public Func<ListRowLook<T>, Element, Element>? RemovableRow { get; init; }

    /// <summary>
    /// Gets whether an item can be chosen; <see langword="null"/>, the default, lets every item be chosen. An item that cannot is
    /// disabled in its list: it cannot be checked, the "all" check box and Control+A pass over it, and it does not move.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets the title of the source list, which names the list for assistive technology; none by default. It is a node of the
    /// current tree with no parent.
    /// </summary>
    public Element SourceTitle { get; init; }

    /// <summary>
    /// Gets the title of the target list, as <see cref="SourceTitle"/>.
    /// </summary>
    public Element TargetTitle { get; init; }

    /// <summary>
    /// Gets what makes a list's "all" check box from what it looks like and its value, written both ways; <see langword="null"/>,
    /// the default, makes <see cref="Primitive.Checkbox(Element, Signal{bool?}, CheckboxOptions?)"/> around an empty box. It is
    /// called once for each list that has the check box. The value follows <see cref="TransferHeaderLook.Checked"/>; a write of
    /// <see langword="true"/> checks all the list's items that can be chosen, of <see langword="false"/> unchecks them, and of
    /// <see langword="null"/> changes no check and shows the checks again. The first node of the element made that takes the focus
    /// is the check box's node, which the transfer disables while the list has no item that can be chosen and names "Select all":
    /// return a check box, or an element that only wraps one.
    /// </summary>
    public Func<TransferHeaderLook, Signal<bool?>, Element>? Header { get; init; }

    /// <summary>
    /// Gets what arranges one list's panel from its parts, such as a frame around them; <see langword="null"/>, the default, puts
    /// them in a column. It is called once for each list when the transfer is made. It places every part it is given that is not
    /// none, in the order given (the header, the search field, the list box), which is the order of Tab; a part left out or out of
    /// that order throws <see cref="InvalidOperationException"/>. The names, the order of Tab between the lists and the buttons,
    /// and where the focus goes after a move stay the transfer's. The transfer makes what it returns grow to share the width with
    /// the other list.
    /// </summary>
    public Func<TransferPanelLook, Element>? Panel { get; init; }

    /// <summary>
    /// Gets what arranges the buttons between the lists; <see langword="null"/>, the default, puts them in a column. It is called
    /// once when the transfer is made, and places each button it is given that is not none, in the order given; a button left out
    /// or out of that order throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public Func<TransferButtonsLook, Element>? Buttons { get; init; }
}
