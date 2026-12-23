namespace XylemUI.Primitives;

/// <summary>
/// Which page a <see cref="FlipViewAction"/> shows.
/// </summary>
internal enum FlipViewStep
{
    /// <summary>The page before the one shown.</summary>
    Previous,

    /// <summary>The page after the one shown.</summary>
    Next,

    /// <summary>The first page.</summary>
    First,

    /// <summary>The last page.</summary>
    Last,
}

/// <summary>
/// An action of a flip view (design §13.1, "FlipView"; §7, "The default keys and actions"): the base type of the flip view's
/// actions, so that it has one handler for them all.
/// </summary>
public abstract class FlipViewAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.FlipView();

    /// <summary>
    /// Initializes a new instance of the <see cref="FlipViewAction"/> class.
    /// </summary>
    private protected FlipViewAction() { }

    /// <summary>
    /// Gets which page the action shows.
    /// </summary>
    internal abstract FlipViewStep Step { get; }
}

/// <summary>
/// The actions of a flip view (design §13.1, "FlipView"; §7, "The default keys and actions"). The flip view that holds the focus
/// handles them: each shows a page, without an animation, and stops at the ends, where it takes the key all the same.
/// </summary>
public static class FlipViewActions
{
    /// <summary>
    /// Shows the page before the one shown; the default of the left and the up arrows and of Page Up.
    /// </summary>
    [Action("flipview::Previous")]
    public sealed class Previous : FlipViewAction
    {
        /// <inheritdoc/>
        internal override FlipViewStep Step => FlipViewStep.Previous;
    }

    /// <summary>
    /// Shows the page after the one shown; the default of the right and the down arrows and of Page Down.
    /// </summary>
    [Action("flipview::Next")]
    public sealed class Next : FlipViewAction
    {
        /// <inheritdoc/>
        internal override FlipViewStep Step => FlipViewStep.Next;
    }

    /// <summary>
    /// Shows the first page; the default of Home.
    /// </summary>
    [Action("flipview::First")]
    public sealed class First : FlipViewAction
    {
        /// <inheritdoc/>
        internal override FlipViewStep Step => FlipViewStep.First;
    }

    /// <summary>
    /// Shows the last page; the default of End.
    /// </summary>
    [Action("flipview::Last")]
    public sealed class Last : FlipViewAction
    {
        /// <inheritdoc/>
        internal override FlipViewStep Step => FlipViewStep.Last;
    }
}
