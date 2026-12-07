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
}
