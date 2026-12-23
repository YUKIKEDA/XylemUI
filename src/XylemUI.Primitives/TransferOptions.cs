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
/// pressed. The transfer makes the button around the content the function returns, and names it.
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
/// What the function that makes the box and the mark of a transfer list's "all" check box sees of it (design §13.1, "Transfer",
/// decision (9)): the list, the check of all its items that can be chosen, and the numbers a header shows.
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
    /// typed, in either case. <see langword="false"/> by default.
    /// </summary>
    public bool Search { get; init; }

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
    /// Gets what makes the content of a list's "all" check box, its box and its mark; <see langword="null"/>, the default, makes an
    /// empty box. It is called once for each list that has the check box.
    /// </summary>
    public Func<TransferHeaderLook, Element>? Header { get; init; }
}
