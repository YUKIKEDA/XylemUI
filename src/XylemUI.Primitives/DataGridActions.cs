namespace XylemUI.Primitives;

/// <summary>
/// An action of a data grid's rows (design §13.1, "編集できる表", "今のセルのキー"; §7, "The default keys and actions"): the base type
/// of the part's actions, so that the grid has one handler for them all. They move the current cell along its row and leave the
/// selection as it is; the moves among the rows are the list's (<see cref="ListActions"/>), which take the current column along.
/// They also start, commit, and cancel the editing of the current cell (design §13.1, "編集の始め方" and "編集の終わり方").
/// </summary>
public abstract class DataGridAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.DataGrid();

    /// <summary>
    /// Initializes a new instance of the <see cref="DataGridAction"/> class.
    /// </summary>
    private protected DataGridAction() { }

    /// <summary>
    /// Gets what the grid does.
    /// </summary>
    internal abstract DataGridStep Step { get; }
}

/// <summary>
/// What a <see cref="DataGridAction"/> does.
/// </summary>
internal enum DataGridStep
{
    /// <summary>To the cell of the column before.</summary>
    Previous,

    /// <summary>To the cell of the column after.</summary>
    Next,

    /// <summary>To the cell of the first column.</summary>
    First,

    /// <summary>To the cell of the last column.</summary>
    Last,

    /// <summary>To editing the current cell.</summary>
    Edit,

    /// <summary>Commits the editing, then to the cell below.</summary>
    CommitDown,

    /// <summary>Commits the editing, then to editing the next editable cell.</summary>
    CommitNext,

    /// <summary>Commits the editing, then to editing the editable cell before.</summary>
    CommitPrevious,

    /// <summary>Cancels the editing.</summary>
    Cancel,
}

/// <summary>
/// The actions of a data grid's rows (design §13.1, "編集できる表", "今のセルのキー"; §7, "The default keys and actions"), from the
/// focused row.
/// </summary>
public static class DataGridActions
{
    /// <summary>
    /// Moves the current cell to the column before in its row, and stays at the first; the default of the left arrow.
    /// </summary>
    [Action("datagrid::PreviousCell")]
    public sealed class PreviousCell : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Previous;
    }

    /// <summary>
    /// Moves the current cell to the column after in its row, and stays at the last; the default of the right arrow.
    /// </summary>
    [Action("datagrid::NextCell")]
    public sealed class NextCell : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Next;
    }

    /// <summary>
    /// Moves the current cell to the first column of its row; the default of Home and of Control and the left arrow.
    /// </summary>
    [Action("datagrid::FirstCell")]
    public sealed class FirstCell : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.First;
    }

    /// <summary>
    /// Moves the current cell to the last column of its row; the default of End and of Control and the right arrow.
    /// </summary>
    [Action("datagrid::LastCell")]
    public sealed class LastCell : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Last;
    }

    /// <summary>
    /// Starts editing the current cell when its column edits, with a text's caret at its end; the default of F2 (design §13.1,
    /// "編集の始め方"; WCT's DataGrid.cs lines 7141 to 7158).
    /// </summary>
    [Action("datagrid::Edit")]
    public sealed class Edit : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Edit;
    }

    /// <summary>
    /// Commits the editing and moves the current cell down; a value the column refuses keeps the editing. The default of Enter in an
    /// editor (design §13.1, "編集の終わり方").
    /// </summary>
    [Action("datagrid::CommitDown")]
    public sealed class CommitDown : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.CommitDown;
    }

    /// <summary>
    /// Commits the editing and edits the next editable cell, along the row and then on the next row; past the last, the focus leaves
    /// the grid. The default of Tab in an editor (design §13.1, "編集の終わり方").
    /// </summary>
    [Action("datagrid::CommitNext")]
    public sealed class CommitNext : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.CommitNext;
    }

    /// <summary>
    /// Commits the editing and edits the editable cell before, as <see cref="CommitNext"/> does going back; the default of Shift and
    /// Tab in an editor.
    /// </summary>
    [Action("datagrid::CommitPrevious")]
    public sealed class CommitPrevious : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.CommitPrevious;
    }

    /// <summary>
    /// Cancels the editing, leaving the cell's value as it was; the default of Esc in an editor (design §13.1, "編集の終わり方").
    /// </summary>
    [Action("datagrid::CancelEdit")]
    public sealed class CancelEdit : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Cancel;
    }
}
