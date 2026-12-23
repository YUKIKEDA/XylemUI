namespace XylemUI.Primitives;

/// <summary>
/// An action of a column view (design §13.1, "The list and data group", "Column view"), which a key of the context
/// <c>ListBox &amp;&amp; columnview</c> asks of the focused row.
/// </summary>
public abstract class ColumnViewAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.ColumnView();

    /// <summary>
    /// Initializes a new instance of the <see cref="ColumnViewAction"/> class.
    /// </summary>
    private protected ColumnViewAction() { }

    /// <summary>
    /// Gets a value indicating whether the action moves to the column after, not the column before.
    /// </summary>
    internal abstract bool ToChild { get; }
}

/// <summary>
/// The actions of a column view (design §13.1, "Column view"; the answer to question 44 asked on Issue #1323).
/// </summary>
public static class ColumnViewActions
{
    /// <summary>
    /// Moves to the parent of the focused node, in the column before, and takes the focused node's key off the path; the left
    /// arrow by default.
    /// </summary>
    [Action("columnview::Parent")]
    public sealed class Parent : ColumnViewAction
    {
        /// <inheritdoc/>
        internal override bool ToChild => false;
    }

    /// <summary>
    /// Moves to the first child of the focused node, in the column after, and adds it to the path; nothing on a node with no
    /// children. The right arrow by default.
    /// </summary>
    [Action("columnview::Child")]
    public sealed class Child : ColumnViewAction
    {
        /// <inheritdoc/>
        internal override bool ToChild => true;
    }
}
