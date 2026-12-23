namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="TabStripAction"/> does.
/// </summary>
internal enum TabStep
{
    /// <summary>Moves to the tab before, round the start.</summary>
    Previous,

    /// <summary>Moves to the tab after, round the end.</summary>
    Next,

    /// <summary>Moves to the first tab.</summary>
    First,

    /// <summary>Moves to the last tab.</summary>
    Last,

    /// <summary>Asks to close the focused tab.</summary>
    Close,

    /// <summary>Selects the focused tab.</summary>
    Select,
}

/// <summary>
/// An action of a tab strip (design §7, "The default keys and actions"): the base type of the part's actions, so that the part has
/// one handler for them all.
/// </summary>
public abstract class TabStripAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.TabStrip();

    /// <summary>
    /// Initializes a new instance of the <see cref="TabStripAction"/> class.
    /// </summary>
    private protected TabStripAction() { }

    /// <summary>
    /// Gets what the action does.
    /// </summary>
    internal abstract TabStep Step { get; }
}

/// <summary>
/// The actions of a tab strip (design §13.1, "The container group", "Keys"; §7, "The default keys and actions"). The tab strip
/// whose tab has the focus handles them: the focus moves to a tab that can be chosen, past those that cannot, and the tab moved to
/// is selected, in a strip that selects automatically (<see cref="TabSelection.Automatic"/>); the focused tab is selected, in a strip
/// that selects by hand (<see cref="TabSelection.Manual"/>); or the focused tab is asked to close.
/// </summary>
public static class TabStripActions
{
    /// <summary>
    /// Moves the focus to the tab before the focused one, round the start, and selects it in a strip that selects automatically; the
    /// default of the left arrow in a strip that runs across, and of the up arrow in one that runs down.
    /// </summary>
    [Action("tabstrip::SelectPrevious")]
    public sealed class SelectPrevious : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Previous;
    }

    /// <summary>
    /// Moves the focus to the tab after the focused one, round the end, and selects it in a strip that selects automatically; the
    /// default of the right arrow in a strip that runs across, and of the down arrow in one that runs down.
    /// </summary>
    [Action("tabstrip::SelectNext")]
    public sealed class SelectNext : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Next;
    }

    /// <summary>
    /// Moves the focus to the first tab that can be chosen, and selects it in a strip that selects automatically; the default of Home
    /// in a tab strip.
    /// </summary>
    [Action("tabstrip::SelectFirst")]
    public sealed class SelectFirst : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.First;
    }

    /// <summary>
    /// Moves the focus to the last tab that can be chosen, and selects it in a strip that selects automatically; the default of End in
    /// a tab strip.
    /// </summary>
    [Action("tabstrip::SelectLast")]
    public sealed class SelectLast : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Last;
    }

    /// <summary>
    /// Asks to close the focused tab when it can be closed (<see cref="TabStripOptions{T}.CloseRequested"/>); the default of Delete
    /// in a tab strip. A tab that cannot be closed leaves the key to the ancestors.
    /// </summary>
    [Action("tabstrip::Close")]
    public sealed class Close : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Close;
    }

    /// <summary>
    /// Selects the focused tab; the default of Enter and Space in a tab strip that selects by hand (<see cref="TabSelection.Manual"/>),
    /// a stepper's included. It acts when the key goes down.
    /// </summary>
    [Action("tabstrip::Select")]
    public sealed class Select : TabStripAction
    {
        /// <inheritdoc/>
        internal override TabStep Step => TabStep.Select;
    }
}

/// <summary>
/// What a <see cref="TabsAction"/> does.
/// </summary>
internal enum TabsVerb
{
    /// <summary>Selects another tab.</summary>
    Select,

    /// <summary>Asks to move the selected tab one place.</summary>
    Move,

    /// <summary>Asks to close the selected tab.</summary>
    Close,
}

/// <summary>
/// An action of a set of tabs (<see cref="Primitive.Tabs"/>; design §7, "The default keys and actions"): the base type of the part's
/// actions, so that the part has one handler for them all.
/// </summary>
public abstract class TabsAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Tabs();

    /// <summary>
    /// Initializes a new instance of the <see cref="TabsAction"/> class.
    /// </summary>
    private protected TabsAction() { }

    /// <summary>
    /// Gets what the action does.
    /// </summary>
    internal abstract TabsVerb Verb { get; }

    /// <summary>
    /// Gets a value indicating whether the action goes toward the end; otherwise toward the start. A close goes neither way.
    /// </summary>
    internal virtual bool Forward => false;
}

/// <summary>
/// The actions of a set of tabs (design §13.1, "The container group", "Keys"). The innermost set of tabs that holds the focus, in
/// its strip or in its content, handles them; one that cannot do what an action asks leaves it to the sets around it.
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
        internal override TabsVerb Verb => TabsVerb.Select;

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
        internal override TabsVerb Verb => TabsVerb.Select;
    }

    /// <summary>
    /// Asks to move the selected tab one place toward the end (<see cref="TabStripOptions{T}.MoveRequested"/>); the default of
    /// Control+Shift+Page Down. At the last place, or with no such request, the key goes on to the sets around.
    /// </summary>
    [Action("tabs::MoveNext")]
    public sealed class MoveNext : TabsAction
    {
        /// <inheritdoc/>
        internal override TabsVerb Verb => TabsVerb.Move;

        /// <inheritdoc/>
        internal override bool Forward => true;
    }

    /// <summary>
    /// Asks to move the selected tab one place toward the start (<see cref="TabStripOptions{T}.MoveRequested"/>); the default of
    /// Control+Shift+Page Up. At the first place, or with no such request, the key goes on to the sets around.
    /// </summary>
    [Action("tabs::MovePrevious")]
    public sealed class MovePrevious : TabsAction
    {
        /// <inheritdoc/>
        internal override TabsVerb Verb => TabsVerb.Move;
    }

    /// <summary>
    /// Asks to close the selected tab when it can be closed (<see cref="TabStripOptions{T}.CloseRequested"/>); the default of
    /// Control+F4. A tab that cannot be closed leaves the key to the sets around.
    /// </summary>
    [Action("tabs::Close")]
    public sealed class Close : TabsAction
    {
        /// <inheritdoc/>
        internal override TabsVerb Verb => TabsVerb.Close;
    }
}
