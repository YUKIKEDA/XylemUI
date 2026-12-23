namespace XylemUI.Primitives;

/// <summary>
/// An action of a breadcrumb bar (design §13.1, "The navigation group", "BreadcrumbBar"; §7, "The default keys and actions"): the
/// base type of the bar's actions, so that the bar has one handler for them all.
/// </summary>
public abstract class BreadcrumbBarAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.BreadcrumbBar();

    /// <summary>
    /// Initializes a new instance of the <see cref="BreadcrumbBarAction"/> class.
    /// </summary>
    private protected BreadcrumbBarAction() { }

    /// <summary>
    /// Gets a value indicating whether the action moves to the item after; otherwise to the one before.
    /// </summary>
    internal abstract bool Forward { get; }
}

/// <summary>
/// The actions of a breadcrumb bar (design §13.1, "The navigation group", "BreadcrumbBar"; §7, "The default keys and actions"). The
/// bar whose item or "…" button has the focus handles them: the focus moves to the item before or after that is shown, the "…"
/// button first, and stops at the ends, where the key goes on to the ancestors.
/// </summary>
public static class BreadcrumbBarActions
{
    /// <summary>
    /// Moves the focus to the item before; the default of the left arrow.
    /// </summary>
    [Action("breadcrumbbar::FocusPrevious")]
    public sealed class FocusPrevious : BreadcrumbBarAction
    {
        /// <inheritdoc/>
        internal override bool Forward => false;
    }

    /// <summary>
    /// Moves the focus to the item after; the default of the right arrow.
    /// </summary>
    [Action("breadcrumbbar::FocusNext")]
    public sealed class FocusNext : BreadcrumbBarAction
    {
        /// <inheritdoc/>
        internal override bool Forward => true;
    }
}
