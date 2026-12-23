namespace XylemUI.Primitives;

/// <summary>
/// Where an <see cref="OverflowListAction"/> moves the focus.
/// </summary>
internal enum OverflowListStep
{
    /// <summary>To the item before the focused one.</summary>
    Previous,

    /// <summary>To the item after the focused one.</summary>
    Next,

    /// <summary>To the first item.</summary>
    First,

    /// <summary>To the last item.</summary>
    Last,
}

/// <summary>
/// An action of an overflow list (design §13.1, "そのほかの組", "「+N」の一覧"; §7, "The default keys and actions"): the base type
/// of the list's actions, so that the list has one handler for them all.
/// </summary>
public abstract class OverflowListAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.OverflowList();

    /// <summary>
    /// Initializes a new instance of the <see cref="OverflowListAction"/> class.
    /// </summary>
    private protected OverflowListAction() { }

    /// <summary>
    /// Gets where the action moves the focus.
    /// </summary>
    internal abstract OverflowListStep Step { get; }
}

/// <summary>
/// The actions of an overflow list (design §13.1, "そのほかの組", "「+N」の一覧"; §7, "The default keys and actions"). The list
/// whose item has the focus handles them: the focus moves among its items and stops at the ends, where the key goes on to the
/// ancestors.
/// </summary>
public static class OverflowListActions
{
    /// <summary>
    /// Moves the focus to the item before the focused one; the default of the up arrow.
    /// </summary>
    [Action("overflowlist::FocusPrevious")]
    public sealed class FocusPrevious : OverflowListAction
    {
        /// <inheritdoc/>
        internal override OverflowListStep Step => OverflowListStep.Previous;
    }

    /// <summary>
    /// Moves the focus to the item after the focused one; the default of the down arrow.
    /// </summary>
    [Action("overflowlist::FocusNext")]
    public sealed class FocusNext : OverflowListAction
    {
        /// <inheritdoc/>
        internal override OverflowListStep Step => OverflowListStep.Next;
    }

    /// <summary>
    /// Moves the focus to the first item; the default of Home.
    /// </summary>
    [Action("overflowlist::FocusFirst")]
    public sealed class FocusFirst : OverflowListAction
    {
        /// <inheritdoc/>
        internal override OverflowListStep Step => OverflowListStep.First;
    }

    /// <summary>
    /// Moves the focus to the last item; the default of End.
    /// </summary>
    [Action("overflowlist::FocusLast")]
    public sealed class FocusLast : OverflowListAction
    {
        /// <inheritdoc/>
        internal override OverflowListStep Step => OverflowListStep.Last;
    }
}
