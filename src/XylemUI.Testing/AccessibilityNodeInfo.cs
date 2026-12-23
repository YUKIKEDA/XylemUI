namespace XylemUI.Testing;

/// <summary>
/// What assistive technology reads of a node (design §12.5, <see cref="HeadlessApp.AccessibilityOf"/>).
/// </summary>
/// <param name="Role">The node's role.</param>
/// <param name="Name">The node's name: its own, the text of the nodes that name it, its part's, or the text of its content.</param>
/// <param name="Description">The node's description, with the text of its error message and of the nodes that describe it.</param>
/// <param name="Value">The node's value as text.</param>
/// <param name="States">The states only the app knows.</param>
/// <param name="IsDisabled">Whether the node is disabled.</param>
/// <param name="IsFocused">Whether the node holds the focus.</param>
/// <param name="IsFocusable">Whether the node can take the focus.</param>
/// <param name="IsExpanded">
/// Whether the node is open: from its popup for a popup's anchor, else from its states; <see langword="null"/> for a node that does
/// not open.
/// </param>
/// <param name="Range">The node's value in a range.</param>
/// <param name="Bounds">The node's border box in the window, in logical pixels, with the scroll positions above it.</param>
/// <param name="ChildCount">The number of the node's children in the accessibility tree.</param>
/// <param name="Live">How a change of the node's name is read out, its role's or its parent's when it gives none; Off when none does.</param>
/// <param name="Orientation">Which way the node's items run.</param>
/// <param name="Level">The node's level, from 1; 0 for none.</param>
/// <param name="PositionInSet">The node's place in its set, from 1; 0 for none.</param>
/// <param name="SizeOfSet">The number of the items of the set the node holds; 0 for none.</param>
/// <param name="Current">Which current item of its set the node is: the current page, step, place, date, or time; None for none.</param>
/// <param name="Popup">What kind of popup the node opens; None for none.</param>
/// <param name="LabelledBy">The nodes that name the node, those in the tree.</param>
/// <param name="DescribedBy">The nodes that describe the node, those in the tree.</param>
/// <param name="Controls">The nodes the node controls, those in the tree.</param>
/// <param name="ErrorMessage">The node of the node's error message, while it is in the tree; <c>default</c> for none.</param>
/// <param name="ActiveDescendant">
/// The node active inside the node, while it is in the tree; <c>default</c> for none, and for a node a draw function added.
/// </param>
/// <param name="RowIndex">The row's place in its table, from 1: given, or a virtualized list's row's; 0 for none (design §4.4.1, "The shape of AX4").</param>
/// <param name="ColumnIndex">The cell's column in its table, from 1; 0 for none.</param>
/// <param name="RowCount">The number of rows of the table; 0 for none.</param>
/// <param name="ColumnCount">The number of columns of the table; 0 for none.</param>
/// <param name="RowSpan">The number of rows the cell spans; 0 for none.</param>
/// <param name="ColumnSpan">The number of columns the cell spans; 0 for none.</param>
/// <param name="SortDirection">How the table is sorted by the column.</param>
/// <param name="KeyboardShortcut">The keys of the node's command, as the person reads them; <see langword="null"/> for none.</param>
/// <param name="AccessKey">The character that, with Alt, acts on the node; <see langword="null"/> for none.</param>
/// <param name="ScrollActions">The scrolling actions the node offers now.</param>
public sealed record AccessibilityNodeInfo(
    SemanticsRole Role,
    string? Name,
    string? Description,
    string? Value,
    SemanticsStates States,
    bool IsDisabled,
    bool IsFocused,
    bool IsFocusable,
    bool? IsExpanded,
    SemanticsRange? Range,
    Rect Bounds,
    int ChildCount,
    SemanticsLive Live,
    SemanticsOrientation Orientation,
    int Level,
    int PositionInSet,
    int SizeOfSet,
    SemanticsCurrent Current,
    SemanticsPopup Popup,
    IReadOnlyList<Element> LabelledBy,
    IReadOnlyList<Element> DescribedBy,
    IReadOnlyList<Element> Controls,
    Element ErrorMessage,
    Element ActiveDescendant,
    int RowIndex,
    int ColumnIndex,
    int RowCount,
    int ColumnCount,
    int RowSpan,
    int ColumnSpan,
    SemanticsSortDirection SortDirection,
    string? KeyboardShortcut,
    char? AccessKey,
    AccessibilityScrollActions ScrollActions
);

/// <summary>
/// The scrolling actions a node of the accessibility tree offers assistive technology (design §4.4.1, "The shape of AX4"): those a
/// scroll container can do now, and those it has a handler of.
/// </summary>
[Flags]
public enum AccessibilityScrollActions
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>ScrollUp: the position moves back toward the start.</summary>
    Up = 1,

    /// <summary>ScrollDown: the position moves on toward the end.</summary>
    Down = 2,

    /// <summary>ScrollLeft: the horizontal position moves back toward the start.</summary>
    Left = 4,

    /// <summary>ScrollRight: the horizontal position moves on toward the end.</summary>
    Right = 8,

    /// <summary>SetScrollOffset: the position jumps to a point.</summary>
    SetOffset = 16,
}
