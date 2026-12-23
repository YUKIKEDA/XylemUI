namespace XylemUI.Primitives;

/// <summary>
/// An action of a pips pager's row of pips or of a pager control's row of page buttons (design §13.1, "The navigation group",
/// "PipsPager" and "PagerControl"; §7, "The default keys and actions"): the base type of the actions, so that each row has one
/// handler for them all.
/// </summary>
public abstract class PagerAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Pager();

    /// <summary>
    /// Initializes a new instance of the <see cref="PagerAction"/> class.
    /// </summary>
    private protected PagerAction() { }

    /// <summary>
    /// Gets a value indicating whether the action moves to the pip or the page button after; otherwise to the one before.
    /// </summary>
    internal abstract bool Forward { get; }
}

/// <summary>
/// The actions of a pips pager and of a pager control's page buttons (design §13.1, "The navigation group", the table of the keys;
/// §7, "The default keys and actions"). The row whose pip or page button has the focus handles them: the focus moves to the one
/// before or after, the selection stays, and at the ends the key goes on to the ancestors.
/// </summary>
public static class PagerActions
{
    /// <summary>
    /// Moves the focus to the pip or the page button before; the default of the left arrow, and of the up arrow in a vertical pips
    /// pager.
    /// </summary>
    [Action("pager::FocusPrevious")]
    public sealed class FocusPrevious : PagerAction
    {
        /// <inheritdoc/>
        internal override bool Forward => false;
    }

    /// <summary>
    /// Moves the focus to the pip or the page button after; the default of the right arrow, and of the down arrow in a vertical pips
    /// pager.
    /// </summary>
    [Action("pager::FocusNext")]
    public sealed class FocusNext : PagerAction
    {
        /// <inheritdoc/>
        internal override bool Forward => true;
    }
}
