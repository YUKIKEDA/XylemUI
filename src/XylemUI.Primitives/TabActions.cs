namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="TabStripAction"/> moves to.
/// </summary>
internal enum TabStep
{
    /// <summary>To the tab before, round the start.</summary>
    Previous,

    /// <summary>To the tab after, round the end.</summary>
    Next,

    /// <summary>To the first tab.</summary>
    First,

    /// <summary>To the last tab.</summary>
    Last,
}

/// <summary>
/// An action of a tab strip (design §7, "The default keys and actions"): the base type of the part's actions, so that the part has
/// one handler for them all.
/// </summary>
public abstract class TabStripAction : IAction
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TabStripAction"/> class.
    /// </summary>
    private protected TabStripAction() { }

    /// <summary>
    /// Gets the tab the action moves to.
    /// </summary>
    internal abstract TabStep Step { get; }
}

/// <summary>
/// The actions of a tab strip (design §13.1, "The container group", "Keys"; §7, "The default keys and actions"). The tab strip
/// whose tab has the focus handles them: the focus moves to a tab that can be chosen, past those that cannot, and the tab moved to
/// is selected.
/// </summary>
public static class TabStripActions
{
    /// <summary>
    /// Selects the tab before the focused one, round the start; the default of the left arrow in a strip that runs across, and of
    /// the up arrow in one that runs down.
    /// </summary>
    [Action("tabstrip::SelectPrevious")]
    public sealed class SelectPrevious : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Previous;
    }

    /// <summary>
    /// Selects the tab after the focused one, round the end; the default of the right arrow in a strip that runs across, and of the
    /// down arrow in one that runs down.
    /// </summary>
    [Action("tabstrip::SelectNext")]
    public sealed class SelectNext : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Next;
    }

    /// <summary>
    /// Selects the first tab that can be chosen; the default of Home in a tab strip.
    /// </summary>
    [Action("tabstrip::SelectFirst")]
    public sealed class SelectFirst : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.First;
    }

    /// <summary>
    /// Selects the last tab that can be chosen; the default of End in a tab strip.
    /// </summary>
    [Action("tabstrip::SelectLast")]
    public sealed class SelectLast : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Last;
    }
}

/// <summary>
/// An action of a set of tabs (<see cref="Primitive.Tabs"/>; design §7, "The default keys and actions"): the base type of the part's
/// actions, so that the part has one handler for them all.
/// </summary>
public abstract class TabsAction : IAction
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TabsAction"/> class.
    /// </summary>
    private protected TabsAction() { }

    /// <summary>
    /// Gets a value indicating whether the action selects the tab after; otherwise the one before.
    /// </summary>
    internal abstract bool Forward { get; }
}

/// <summary>
/// The actions of a set of tabs (design §13.1, "The container group", "Keys"). The innermost set of tabs that holds the focus, in
/// its strip or in its content, handles them; one with no other tab that can be chosen leaves them to the sets around it.
/// </summary>
public static class TabsActions
{
    /// <summary>
    /// Selects the tab after the selected one that can be chosen, round the end; the default of Control+Tab and Control+Page Down.
    /// </summary>
    [Action("tabs::SelectNext")]
    public sealed class SelectNext : TabsAction
    {
        /// <inheritdoc/>
        internal override bool Forward => true;
    }

    /// <summary>
    /// Selects the tab before the selected one that can be chosen, round the start; the default of Control+Shift+Tab and
    /// Control+Page Up.
    /// </summary>
    [Action("tabs::SelectPrevious")]
    public sealed class SelectPrevious : TabsAction
    {
        /// <inheritdoc/>
        internal override bool Forward => false;
    }
}
