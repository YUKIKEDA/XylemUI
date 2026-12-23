namespace XylemUI.Primitives;

/// <summary>
/// An action of a table's header (design §13.1, "Table", "Keys"; §7, "The default keys and actions"): the base type of the part's
/// actions, so that the header has one handler for them all. The focused header cell takes them; the rows take the list's
/// (<see cref="ListActions"/>).
/// </summary>
public abstract class TableAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Table();

    /// <summary>
    /// Initializes a new instance of the <see cref="TableAction"/> class.
    /// </summary>
    private protected TableAction() { }

    /// <summary>
    /// Gets or sets a value indicating whether a change of the width is four times the table's
    /// <see cref="TableOptions{T, TKey, TColumnKey}.KeyboardStep"/>, as Shift makes it; only <see cref="TableActions.NarrowColumn"/>
    /// and <see cref="TableActions.WidenColumn"/> read it. It is set where the action is made and the table never changes it: one
    /// instance is bound to its keys and shared by every table. It can be set because an action made by its name takes its
    /// arguments through the properties' setters (XYLEM006).
    /// </summary>
    public bool Large { get; set; }

    /// <summary>
    /// Gets what the header does.
    /// </summary>
    internal abstract TableStep Step { get; }
}

/// <summary>
/// What a <see cref="TableAction"/> does.
/// </summary>
internal enum TableStep
{
    /// <summary>To the header of the column before.</summary>
    Previous,

    /// <summary>To the header of the column after.</summary>
    Next,

    /// <summary>To the header of the first column.</summary>
    First,

    /// <summary>To the header of the last column.</summary>
    Last,

    /// <summary>Makes the column narrower.</summary>
    Narrow,

    /// <summary>Makes the column wider.</summary>
    Widen,

    /// <summary>Starts changing the width from the keyboard.</summary>
    Resize,

    /// <summary>Fits the width to the content of the cells made.</summary>
    Fit,

    /// <summary>Keeps the width the keys set.</summary>
    Commit,

    /// <summary>Puts back the width from before the keys.</summary>
    Cancel,
}

/// <summary>
/// The actions of a table's header (design §13.1, "Table", "Keys"; §7, "The default keys and actions"), from the focused header
/// cell.
/// </summary>
public static class TableActions
{
    /// <summary>
    /// Moves to the header of the column before; the default of the left arrow in the header.
    /// </summary>
    [Action("table::PreviousColumn")]
    public sealed class PreviousColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Previous;
    }

    /// <summary>
    /// Moves to the header of the column after; the default of the right arrow in the header.
    /// </summary>
    [Action("table::NextColumn")]
    public sealed class NextColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Next;
    }

    /// <summary>
    /// Moves to the header of the first column; the default of Home in the header.
    /// </summary>
    [Action("table::FirstColumn")]
    public sealed class FirstColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.First;
    }

    /// <summary>
    /// Moves to the header of the last column; the default of End in the header.
    /// </summary>
    [Action("table::LastColumn")]
    public sealed class LastColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Last;
    }

    /// <summary>
    /// Makes the focused header's column narrower by the keyboard step; the default of Alt and the left arrow on a header, as WinUI's
    /// table view's (<c>TableView_Keyboard.cpp</c> lines 224 and 257), and of the left arrow while the header changes the width.
    /// </summary>
    [Action("table::NarrowColumn")]
    public sealed class NarrowColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Narrow;
    }

    /// <summary>
    /// Makes the focused header's column wider by the keyboard step; the default of Alt and the right arrow on a header, and of the
    /// right arrow while the header changes the width.
    /// </summary>
    [Action("table::WidenColumn")]
    public sealed class WidenColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Widen;
    }

    /// <summary>
    /// Starts changing the width of the column whose header the column menu opened from, from the keyboard (design §13.1, round 2's
    /// question 6): the left and the right arrows change it, Enter keeps it, and Esc puts back the width from before.
    /// </summary>
    [Action("table::ResizeColumn")]
    public sealed class ResizeColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Resize;
    }

    /// <summary>
    /// Fits the width of the column whose header the column menu opened from to the content of the cells made: the column's width
    /// becomes <see cref="ColumnWidth.Fit"/>, measured again from the cells made now.
    /// </summary>
    [Action("table::FitColumn")]
    public sealed class FitColumn : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Fit;
    }

    /// <summary>
    /// Keeps the width the keys set and ends the change; the default of Enter while the header changes the width.
    /// </summary>
    [Action("table::CommitResize")]
    public sealed class CommitResize : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Commit;
    }

    /// <summary>
    /// Puts back the widths from before the change and ends it; the default of Esc while the header changes the width.
    /// </summary>
    [Action("table::CancelResize")]
    public sealed class CancelResize : TableAction
    {
        /// <inheritdoc/>
        internal override TableStep Step => TableStep.Cancel;
    }
}
