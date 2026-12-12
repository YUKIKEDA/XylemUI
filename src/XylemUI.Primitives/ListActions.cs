namespace XylemUI.Primitives;

/// <summary>
/// An action of a list (design §13.1, "The list and data group", "Keys"; §7, "The default keys and actions"): the base type of the
/// part's actions, so that the part has one handler for them all. The two values say what a move does to the selection, so that the
/// action does not read the Shift and the Control keys held now (design §13.1, round 10 of the Grill).
/// </summary>
public abstract class ListAction : IAction
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListAction"/> class.
    /// </summary>
    private protected ListAction() { }

    /// <summary>
    /// Gets or sets a value indicating whether the action selects the range from the anchor to the row it reaches, as Shift does: in
    /// a list of <see cref="SelectionMode.Multiple"/> it adds the range, and in one of <see cref="SelectionMode.Extended"/> it
    /// replaces the selection with it, or adds it with <see cref="Keep"/>. A list of <see cref="SelectionMode.Single"/> or
    /// <see cref="SelectionMode.None"/> does not take it.
    /// </summary>
    public bool Extend { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the action keeps the rows selected, as Control does: a move only moves the focus, and
    /// a range is added to the selection.
    /// </summary>
    public bool Keep { get; set; }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract ListStep Step { get; }
}

/// <summary>
/// What a <see cref="ListAction"/> does.
/// </summary>
internal enum ListStep
{
    /// <summary>To the row before.</summary>
    Previous,

    /// <summary>To the row after.</summary>
    Next,

    /// <summary>To the first row.</summary>
    First,

    /// <summary>To the last row.</summary>
    Last,

    /// <summary>To the row a viewport before.</summary>
    PageUp,

    /// <summary>To the row a viewport after.</summary>
    PageDown,

    /// <summary>Selects the focused row.</summary>
    SelectFocused,

    /// <summary>Selects all the rows.</summary>
    SelectAll,

    /// <summary>Invokes the focused row.</summary>
    Invoke,

    /// <summary>Moves the rows one place toward the start.</summary>
    MovePrevious,

    /// <summary>Moves the rows one place toward the end.</summary>
    MoveNext,
}

/// <summary>
/// The actions of a list box (design §13.1, "The list and data group", "Keys"; §7, "The default keys and actions"). The list whose row
/// has the focus handles them. The moves pass the rows that cannot be chosen and stop at the ends.
/// </summary>
public static class ListActions
{
    /// <summary>
    /// Moves to the row before; the default of the up arrow (the left arrow in a horizontal list), with Shift and Control for
    /// <see cref="ListAction.Extend"/> and <see cref="ListAction.Keep"/>.
    /// </summary>
    [Action("list::SelectPrevious")]
    public sealed class SelectPrevious : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.Previous;
    }

    /// <summary>
    /// Moves to the row after; the default of the down arrow (the right arrow in a horizontal list).
    /// </summary>
    [Action("list::SelectNext")]
    public sealed class SelectNext : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.Next;
    }

    /// <summary>
    /// Moves to the first row; the default of Home.
    /// </summary>
    [Action("list::SelectFirst")]
    public sealed class SelectFirst : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.First;
    }

    /// <summary>
    /// Moves to the last row; the default of End.
    /// </summary>
    [Action("list::SelectLast")]
    public sealed class SelectLast : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.Last;
    }

    /// <summary>
    /// Moves to the row a viewport's length before; the default of PageUp.
    /// </summary>
    [Action("list::SelectPageUp")]
    public sealed class SelectPageUp : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.PageUp;
    }

    /// <summary>
    /// Moves to the row a viewport's length after; the default of PageDown.
    /// </summary>
    [Action("list::SelectPageDown")]
    public sealed class SelectPageDown : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.PageDown;
    }

    /// <summary>
    /// Selects the focused row; the default of Space. A list of <see cref="SelectionMode.Single"/> selects it, one of
    /// <see cref="SelectionMode.Multiple"/> toggles it, and one of <see cref="SelectionMode.Extended"/> selects it alone; with
    /// <see cref="ListAction.Keep"/> (Control) each toggles it, a single one only when it may select none; with
    /// <see cref="ListAction.Extend"/> (Shift) it selects the range from the anchor. A list of <see cref="SelectionMode.None"/>
    /// invokes the row.
    /// </summary>
    [Action("list::SelectFocused")]
    public sealed class SelectFocused : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.SelectFocused;
    }

    /// <summary>
    /// Selects all the rows in a list of <see cref="SelectionMode.Multiple"/> or <see cref="SelectionMode.Extended"/>, also when all
    /// are selected; the default of Control+A.
    /// </summary>
    [Action("list::SelectAll")]
    public sealed class SelectAll : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.SelectAll;
    }

    /// <summary>
    /// Invokes the focused row (<see cref="ListBoxOptions{T, TKey}.OnInvoke"/>); the default of Enter.
    /// </summary>
    [Action("list::Invoke")]
    public sealed class Invoke : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.Invoke;
    }

    /// <summary>
    /// Asks to move the focused row, or the selected rows when it is selected, one place toward the start, before the row before the
    /// first of them (<see cref="ListBoxOptions{T, TKey}.OnMove"/>); the default of Alt and the up arrow (the left arrow in a
    /// horizontal list). A list that does not move its rows passes it on.
    /// </summary>
    [Action("list::MovePrevious")]
    public sealed class MovePrevious : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.MovePrevious;
    }

    /// <summary>
    /// Asks to move the focused row, or the selected rows when it is selected, one place toward the end, after the row after the last
    /// of them (<see cref="ListBoxOptions{T, TKey}.OnMove"/>); the default of Alt and the down arrow (the right arrow in a horizontal
    /// list). A list that does not move its rows passes it on.
    /// </summary>
    [Action("list::MoveNext")]
    public sealed class MoveNext : ListAction
    {
        /// <inheritdoc/>
        internal override ListStep Step => ListStep.MoveNext;
    }
}
