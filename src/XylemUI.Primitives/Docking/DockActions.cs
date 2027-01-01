namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="DockAction"/> does.
/// </summary>
internal enum DockVerb
{
    /// <summary>Closes the selected tab.</summary>
    Close,

    /// <summary>Selects a tab by its number.</summary>
    Select,

    /// <summary>Selects the last tab.</summary>
    SelectLast,

    /// <summary>Moves the focus to the next group.</summary>
    NextPart,

    /// <summary>Moves the focus to the previous group.</summary>
    PreviousPart,

    /// <summary>Moves the tab to the left.</summary>
    MoveLeft,

    /// <summary>Moves the tab up.</summary>
    MoveUp,

    /// <summary>Moves the tab to the right.</summary>
    MoveRight,

    /// <summary>Moves the tab down.</summary>
    MoveDown,

    /// <summary>Folds the tool, or puts it back.</summary>
    ToggleAutoHide,

    /// <summary>Makes the group fill the dock, or ends that.</summary>
    ToggleZoom,
}

/// <summary>
/// An action of a dock (design §13.1, "ドッキング"; §7, "The default keys and actions"): the base type of the part's actions, so that
/// the part has one handler for them all.
/// </summary>
public abstract class DockAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Dock();

    /// <summary>
    /// Initializes a new instance of the <see cref="DockAction"/> class.
    /// </summary>
    private protected DockAction() { }

    /// <summary>
    /// Gets what the action does.
    /// </summary>
    internal abstract DockVerb Verb { get; }
}

/// <summary>
/// The actions of a dock (design §13.1, "ドッキング", "キー"), which the dock the focus is in handles. They act on the group that has
/// the focus and on its selected tab.
/// </summary>
public static class DockActions
{
    /// <summary>
    /// Closes the selected tab of the group that has the focus: a document asks its app
    /// (<see cref="DockOptions.CloseRequested"/>), a tool is hidden; the default of Control+W. A panel that cannot be closed leaves the
    /// action to the ancestors.
    /// </summary>
    [Action("dock::Close")]
    public sealed class Close : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.Close;
    }

    /// <summary>
    /// Selects a tab of the group that has the focus by its number; the default of Alt+1 to Alt+9. A number past the last tab does
    /// nothing.
    /// </summary>
    [Action("dock::SelectTab")]
    public sealed class SelectTab : DockAction
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SelectTab"/> class for the first tab.
        /// </summary>
        public SelectTab()
            : this(1) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="SelectTab"/> class.
        /// </summary>
        /// <param name="number">The tab's number, from 1.</param>
        public SelectTab(int number) => Number = number;

        /// <summary>
        /// Gets or sets the tab's number, from 1.
        /// </summary>
        public int Number { get; set; }

        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.Select;
    }

    /// <summary>
    /// Selects the last tab of the group that has the focus; the default of Alt+0.
    /// </summary>
    [Action("dock::SelectLastTab")]
    public sealed class SelectLastTab : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.SelectLast;
    }

    /// <summary>
    /// Moves the focus to the next group, to where the focus was in it last: the documents, then the left, the top, the right, and the
    /// bottom edge, round the end; the default of F6. Folded and empty edges are passed over.
    /// </summary>
    [Action("dock::NextPart")]
    public sealed class NextPart : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.NextPart;
    }

    /// <summary>
    /// Moves the focus to the previous group, the other way than <see cref="NextPart"/>; the default of Shift+F6.
    /// </summary>
    [Action("dock::PreviousPart")]
    public sealed class PreviousPart : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.PreviousPart;
    }

    /// <summary>
    /// Moves the selected tab of the group that has the focus to the group on the left; with none there that may hold the panel, to
    /// a new group on that side of its own. The default of Control+Alt and the left arrow. A panel that cannot be moved that way leaves the
    /// action to the ancestors.
    /// </summary>
    [Action("dock::MoveLeft")]
    public sealed class MoveLeft : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.MoveLeft;
    }

    /// <summary>
    /// Moves the selected tab of the group that has the focus to the group on the right; with none there that may hold the panel, to
    /// a new group on that side of its own. The default of Control+Alt and the right arrow. A panel that cannot be moved that way leaves the
    /// action to the ancestors.
    /// </summary>
    [Action("dock::MoveRight")]
    public sealed class MoveRight : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.MoveRight;
    }

    /// <summary>
    /// Moves the selected tab of the group that has the focus to the group above; with none there that may hold the panel, to
    /// a new group on that side of its own. The default of Control+Alt and the up arrow. A panel that cannot be moved that way leaves the
    /// action to the ancestors.
    /// </summary>
    [Action("dock::MoveUp")]
    public sealed class MoveUp : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.MoveUp;
    }

    /// <summary>
    /// Moves the selected tab of the group that has the focus to the group below; with none there that may hold the panel, to
    /// a new group on that side of its own. The default of Control+Alt and the down arrow. A panel that cannot be moved that way leaves the
    /// action to the ancestors.
    /// </summary>
    [Action("dock::MoveDown")]
    public sealed class MoveDown : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.MoveDown;
    }

    /// <summary>
    /// Folds the tool that has the focus to its edge, or puts a folded one back; no default key. A document, or a tool that cannot be
    /// folded, leaves the action to the ancestors.
    /// </summary>
    [Action("dock::ToggleAutoHide")]
    public sealed class ToggleAutoHide : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.ToggleAutoHide;
    }

    /// <summary>
    /// Makes the group that has the focus fill the dock, or ends that; no default key.
    /// </summary>
    [Action("dock::ToggleZoom")]
    public sealed class ToggleZoom : DockAction
    {
        /// <inheritdoc/>
        internal override DockVerb Verb => DockVerb.ToggleZoom;
    }
}
