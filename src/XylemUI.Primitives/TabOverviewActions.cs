namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="TabOverviewAction"/> does.
/// </summary>
internal enum TabOverviewStep
{
    /// <summary>Closes the overview.</summary>
    Close,

    /// <summary>Moves the focus to the search field.</summary>
    Search,

    /// <summary>Moves to the card before.</summary>
    Previous,

    /// <summary>Moves to the card after.</summary>
    Next,

    /// <summary>Moves to the card above.</summary>
    Above,

    /// <summary>Moves to the card below.</summary>
    Below,

    /// <summary>Selects the focused card.</summary>
    Select,

    /// <summary>Asks to close the focused card's tab.</summary>
    CloseTab,
}

/// <summary>
/// An action of a tab overview (<see cref="Primitive.TabOverview"/>; design §7, "The default keys and actions"): the base type of the
/// part's actions, so that the part has one handler for them all.
/// </summary>
public abstract class TabOverviewAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.TabOverview();

    /// <summary>
    /// Initializes a new instance of the <see cref="TabOverviewAction"/> class.
    /// </summary>
    private protected TabOverviewAction() { }

    /// <summary>
    /// Gets what the action does.
    /// </summary>
    internal abstract TabOverviewStep Step { get; }
}

/// <summary>
/// The actions of a tab overview (design §13.1, "タブの一覧", and the table of the keys). The open overview that holds the focus
/// handles them.
/// </summary>
public static class TabOverviewActions
{
    /// <summary>
    /// Closes the overview; the default of Esc in it. Nothing is selected.
    /// </summary>
    [Action("taboverview::Close")]
    public sealed class Close : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Close;
    }

    /// <summary>
    /// Moves the focus to the search field; the default of Control+F, Command+F on macOS.
    /// </summary>
    [Action("taboverview::Search")]
    public sealed class Search : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Search;
    }

    /// <summary>
    /// Moves the focus to the card before the focused one, across the rows; the default of the left arrow on a card. On the first card, the key goes on
    /// to the ancestors.
    /// </summary>
    [Action("taboverview::FocusPrevious")]
    public sealed class FocusPrevious : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Previous;
    }

    /// <summary>
    /// Moves the focus to the card after the focused one, across the rows; the default of the right arrow on a card. On the last card, the key goes on
    /// to the ancestors.
    /// </summary>
    [Action("taboverview::FocusNext")]
    public sealed class FocusNext : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Next;
    }

    /// <summary>
    /// Moves the focus to the card above the focused one; the default of the up arrow on a card. In the first row, the key goes on to
    /// the ancestors.
    /// </summary>
    [Action("taboverview::FocusAbove")]
    public sealed class FocusAbove : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Above;
    }

    /// <summary>
    /// Moves the focus to the card below the focused one, or to the last card when a shorter last row has none there; the default of
    /// the down arrow on a card. In the last row, the key goes on to the ancestors.
    /// </summary>
    [Action("taboverview::FocusBelow")]
    public sealed class FocusBelow : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Below;
    }

    /// <summary>
    /// Selects the focused card's tab and closes the overview; the default of Enter on a card.
    /// </summary>
    [Action("taboverview::Select")]
    public sealed class Select : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.Select;
    }

    /// <summary>
    /// Asks to close the focused card's tab when it can be closed (<see cref="TabOverviewOptions{T}.CloseRequested"/>); the default of
    /// Delete on a card. A tab that cannot be closed leaves the key to the ancestors.
    /// </summary>
    [Action("taboverview::CloseTab")]
    public sealed class CloseTab : TabOverviewAction
    {
        /// <inheritdoc/>
        internal override TabOverviewStep Step => TabOverviewStep.CloseTab;
    }
}
