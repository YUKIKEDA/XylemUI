namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="SplitterAction"/> does.
/// </summary>
internal enum SplitterStep
{
    /// <summary>Moves the splitter left or up by the keyboard step.</summary>
    Backward,

    /// <summary>Moves the splitter right or down by the keyboard step.</summary>
    Forward,

    /// <summary>Gives the splitter's pane its smallest size.</summary>
    ToMinimum,

    /// <summary>Gives the splitter's pane its largest size.</summary>
    ToMaximum,

    /// <summary>Collapses the splitter's pane, or gives it back.</summary>
    ToggleCollapse,

    /// <summary>Ends the drag and gives the two panes back their sizes from before it.</summary>
    CancelDrag,
}

/// <summary>
/// An action of a split view's splitter (design §7, "The default keys and actions"): the base type of the part's actions, so that
/// the part has one handler for them all.
/// </summary>
public abstract class SplitterAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Splitter();

    /// <summary>
    /// Initializes a new instance of the <see cref="SplitterAction"/> class.
    /// </summary>
    private protected SplitterAction() { }

    /// <summary>
    /// Gets what the action does.
    /// </summary>
    internal abstract SplitterStep Step { get; }
}

/// <summary>
/// The actions of a split view's splitter (design §13.1, "The container group", "Keys"; §7, "The default keys and actions"). The
/// splitter that has the focus handles them. A splitter acts on one of its two panes: the one before it when that one is
/// <see cref="SplitPane.Collapsible"/>, else the one after it.
/// </summary>
public static class SplitterActions
{
    /// <summary>
    /// Moves the splitter left, or up, by <see cref="SplitViewOptions.KeyboardStep"/>, also in a window that reads right to left; the
    /// default of the left arrow on a splitter between panes side by side, and of the up arrow on one between panes one over the other.
    /// </summary>
    [Action("splitter::MoveBackward")]
    public sealed class MoveBackward : SplitterAction
    {
        /// <inheritdoc/>
        internal override SplitterStep Step => SplitterStep.Backward;
    }

    /// <summary>
    /// Moves the splitter right, or down, by <see cref="SplitViewOptions.KeyboardStep"/>; the default of the right arrow on a splitter
    /// between panes side by side, and of the down arrow on one between panes one over the other.
    /// </summary>
    [Action("splitter::MoveForward")]
    public sealed class MoveForward : SplitterAction
    {
        /// <inheritdoc/>
        internal override SplitterStep Step => SplitterStep.Forward;
    }

    /// <summary>
    /// Gives the splitter's pane the smallest size it can take; the default of Home.
    /// </summary>
    [Action("splitter::ToMinimum")]
    public sealed class ToMinimum : SplitterAction
    {
        /// <inheritdoc/>
        internal override SplitterStep Step => SplitterStep.ToMinimum;
    }

    /// <summary>
    /// Gives the splitter's pane the largest size it can take; the default of End.
    /// </summary>
    [Action("splitter::ToMaximum")]
    public sealed class ToMaximum : SplitterAction
    {
        /// <inheritdoc/>
        internal override SplitterStep Step => SplitterStep.ToMaximum;
    }

    /// <summary>
    /// Collapses the splitter's pane, or gives back the collapsed one; a splitter neither of whose panes collapses gives the key to
    /// its ancestors. The default of Enter.
    /// </summary>
    [Action("splitter::ToggleCollapse")]
    public sealed class ToggleCollapse : SplitterAction
    {
        /// <inheritdoc/>
        internal override SplitterStep Step => SplitterStep.ToggleCollapse;
    }

    /// <summary>
    /// Ends the pointer's drag of the splitter and gives its two panes back their sizes from the press; with no drag, the key goes to
    /// the ancestors. The default of Escape.
    /// </summary>
    [Action("splitter::CancelDrag")]
    public sealed class CancelDrag : SplitterAction
    {
        /// <inheritdoc/>
        internal override SplitterStep Step => SplitterStep.CancelDrag;
    }
}
