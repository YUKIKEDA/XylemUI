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

    /// <summary>Sorts by the focused header's column.</summary>
    Sort,

    /// <summary>Stops sorting by the header's column.</summary>
    ClearSort,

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

    /// <summary>Moves the focused header's column one place before.</summary>
    MoveColumnPrevious,

    /// <summary>Moves the focused header's column one place after.</summary>
    MoveColumnNext,

    /// <summary>Ends a drag of a header with no move.</summary>
    CancelColumnMove,

    /// <summary>Opens the header's group, or goes to its first row when it is open.</summary>
    ExpandGroup,

    /// <summary>Closes the header's group.</summary>
    CollapseGroup,

    /// <summary>Opens or closes the header's group.</summary>
    ToggleGroup,

    /// <summary>Opens every group.</summary>
    ExpandAllGroups,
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
    [Action("datagrid::Cancel")]
    public sealed class Cancel : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Cancel;
    }

    /// <summary>
    /// Sorts the rows by the column whose header has the focus, rising, or turns its direction when it is the only one; with
    /// <see cref="Extend"/>, adds the column after the others, or turns its direction when it is among them. The default of Enter
    /// and Space on a header, with Shift for <see cref="Extend"/> (design §13.1, "並べ替えの順" and "複数の列での並べ替え").
    /// </summary>
    [Action("datagrid::SortColumn")]
    public sealed class SortColumn : DataGridAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the column is added to the sorting, not put in its place. An instance is bound
        /// to its keys and shared by every grid. It can be set because an action made by its name takes its arguments through the
        /// properties' setters (XYLEM006).
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.Sort;
    }

    /// <summary>
    /// Stops sorting the rows by the column whose header the action reaches, and leaves the other columns of the sorting as they
    /// are: the item of a column's menu (design §13.1, "並べ替えの順"), whose words are <see cref="PrimitiveStrings"/>'
    /// <c>ClearSortLabel</c>. It has no key.
    /// </summary>
    [Action("datagrid::ClearSort")]
    public sealed class ClearSort : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.ClearSort;
    }

    /// <summary>
    /// Asks to move the column whose header has the focus one place before, in the reading order, with the grid's
    /// <c>MoveColumnRequested</c>; the default of Control, Shift, and the left arrow on a header (design §13.1, "列の順"; the owner's
    /// answer on Issue #1822's comment 8116220848; WinUI's <c>TableView_Keyboard.cpp</c> lines 299 to 321). The first column, a
    /// column that cannot move, and the first column past the frozen ones stay, and the key does nothing else.
    /// </summary>
    [Action("datagrid::MoveColumnPrevious")]
    public sealed class MoveColumnPrevious : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.MoveColumnPrevious;
    }

    /// <summary>
    /// Asks to move the column whose header has the focus one place after, in the reading order; the default of Control, Shift, and
    /// the right arrow on a header. The last column, a column that cannot move, and the last frozen column stay.
    /// </summary>
    [Action("datagrid::MoveColumnNext")]
    public sealed class MoveColumnNext : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.MoveColumnNext;
    }

    /// <summary>
    /// Ends the drag of a header that moves its column, which then stays where it was (design §13.1, "列の順"; WinUI's
    /// <c>TableView_ColumnReorder.cpp</c> line 501); with no drag, the action goes on to the ancestors. The default of Escape on a
    /// header.
    /// </summary>
    [Action("datagrid::CancelColumnMove")]
    public sealed class CancelColumnMove : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.CancelColumnMove;
    }

    /// <summary>
    /// Opens a group of rows, on its header; on an open group's header, moves to its first row, as a tree's node does. The default of
    /// the right arrow on a header (design §13.1, "行のグループの形").
    /// </summary>
    [Action("datagrid::ExpandGroup")]
    public sealed class ExpandGroup : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.ExpandGroup;
    }

    /// <summary>
    /// Closes a group of rows, on its header. The default of the left arrow on a header (design §13.1, "行のグループの形").
    /// </summary>
    [Action("datagrid::CollapseGroup")]
    public sealed class CollapseGroup : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.CollapseGroup;
    }

    /// <summary>
    /// Opens a closed group of rows, or closes an open one, on its header. The default of Enter and Space on a header (design §13.1,
    /// "行のグループの形").
    /// </summary>
    [Action("datagrid::ToggleGroup")]
    public sealed class ToggleGroup : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.ToggleGroup;
    }

    /// <summary>
    /// Opens every group of rows, also a group whose rows come later. The default of * on a header (design §13.1, "行のグループの形").
    /// </summary>
    [Action("datagrid::ExpandAllGroups")]
    public sealed class ExpandAllGroups : DataGridAction
    {
        /// <inheritdoc/>
        internal override DataGridStep Step => DataGridStep.ExpandAllGroups;
    }
}
