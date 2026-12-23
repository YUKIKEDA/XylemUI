namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="NavigationViewAction"/> does.
/// </summary>
internal enum NavigationStep
{
    /// <summary>Moves the focus to the item shown before the focused one.</summary>
    Previous,

    /// <summary>Moves the focus to the item shown after the focused one.</summary>
    Next,

    /// <summary>Moves the focus to the first item of the list.</summary>
    First,

    /// <summary>Moves the focus to the last item shown in the list.</summary>
    Last,

    /// <summary>Invokes the focused item.</summary>
    Invoke,
}

/// <summary>
/// An action of a navigation view's list (design §13.1, "The navigation group", "Keys"; §7, "The default keys and actions"): the base
/// type of the part's actions, so that the part has one handler for them all.
/// </summary>
public abstract class NavigationViewAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.NavigationView();

    /// <summary>
    /// Initializes a new instance of the <see cref="NavigationViewAction"/> class.
    /// </summary>
    private protected NavigationViewAction() { }

    /// <summary>
    /// Gets what the action does.
    /// </summary>
    internal abstract NavigationStep Step { get; }
}

/// <summary>
/// The actions of a navigation view's list (design §13.1, "The navigation group", "Keys"; §7, "The default keys and actions"). The
/// list whose item has the focus handles them: the focus moves among the items shown in that list, past those that cannot be chosen,
/// and stops at the ends, where the key goes on to the ancestors; the selection does not follow the focus.
/// </summary>
public static class NavigationViewActions
{
    /// <summary>
    /// Moves the focus to the item shown before the focused one; the default of the up arrow.
    /// </summary>
    [Action("navigationview::FocusPrevious")]
    public sealed class FocusPrevious : NavigationViewAction
    {
        /// <inheritdoc/>
        internal override NavigationStep Step => NavigationStep.Previous;
    }

    /// <summary>
    /// Moves the focus to the item shown after the focused one; the default of the down arrow.
    /// </summary>
    [Action("navigationview::FocusNext")]
    public sealed class FocusNext : NavigationViewAction
    {
        /// <inheritdoc/>
        internal override NavigationStep Step => NavigationStep.Next;
    }

    /// <summary>
    /// Moves the focus to the first item of the list that can be chosen; the default of Home.
    /// </summary>
    [Action("navigationview::FocusFirst")]
    public sealed class FocusFirst : NavigationViewAction
    {
        /// <inheritdoc/>
        internal override NavigationStep Step => NavigationStep.First;
    }

    /// <summary>
    /// Moves the focus to the last item shown in the list that can be chosen; the default of End.
    /// </summary>
    [Action("navigationview::FocusLast")]
    public sealed class FocusLast : NavigationViewAction
    {
        /// <inheritdoc/>
        internal override NavigationStep Step => NavigationStep.Last;
    }

    /// <summary>
    /// Invokes the focused item as a press does: selects it, and opens or closes it when it has children; the default of Enter and
    /// Space.
    /// </summary>
    [Action("navigationview::Invoke")]
    public sealed class Invoke : NavigationViewAction
    {
        /// <inheritdoc/>
        internal override NavigationStep Step => NavigationStep.Invoke;
    }
}
