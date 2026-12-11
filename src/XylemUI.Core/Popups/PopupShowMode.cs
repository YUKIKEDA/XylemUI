namespace XylemUI;

/// <summary>
/// The kind of a popup (design §7.3, "The three kinds of popup"): how it takes the focus, and what closes it.
/// </summary>
public enum PopupShowMode : byte
{
    /// <summary>
    /// A menu's, a select's, or a dialog's popup: it pushes a focus scope when it opens, closes the popups its parent had open, and
    /// marks its anchor <see cref="PseudoState.Open"/>.
    /// </summary>
    Standard,

    /// <summary>
    /// A popup that takes no focus (a notification, a teaching tip, a hover card): it leaves the focus where it is when it opens,
    /// closes nothing when it opens, and stays open when other popups open. Its parent popup still closes it. Tab and F6
    /// (<see cref="PopupActions.ToggleFocus"/>) reach its content, and the focus that enters pushes its scope. What else closes it
    /// is <see cref="PopupOptions.IsLightDismissEnabled"/>.
    /// </summary>
    Transient,

    /// <summary>
    /// A popup attached to a text field that keeps the focus (a candidate list): it pushes no focus scope, its content takes no focus
    /// and a press on it leaves the focus in the field, so that the field keeps the input method's composition. It follows the
    /// siblings' rule of <see cref="Standard"/> and marks its anchor <see cref="PseudoState.Open"/>. A press on its anchor's subtree
    /// counts as inside it; it closes on a press elsewhere (which goes on to the node under it), when the focus leaves its anchor, and
    /// when the window stops being active. A scroll of its anchor's scroll containers moves it with the anchor, and hides it while the
    /// anchor is out of their view. <see cref="PopupActions.Dismiss"/> passes it over (design §7.3, "The three kinds of popup").
    /// </summary>
    Attached,
}
