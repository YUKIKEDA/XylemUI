namespace XylemUI;

/// <summary>
/// The pseudo-states of a node (design §2.13): bits that the input sets, and that choose which <see cref="PaintStyle"/> the draw
/// stage lays over the node's look.
/// </summary>
[Flags]
internal enum PseudoState : ushort
{
    /// <summary>
    /// No pseudo-state.
    /// </summary>
    None = 0,

    /// <summary>
    /// The pointer is over the node or one of its descendants.
    /// </summary>
    Hovered = 1 << 0,

    /// <summary>
    /// The left button went down on the node or one of its descendants and is not up yet.
    /// </summary>
    Pressed = 1 << 1,

    /// <summary>
    /// The node has the focus, and the window is active.
    /// </summary>
    Focused = 1 << 2,

    /// <summary>
    /// The node is <see cref="Focused"/>, and the last input was the keyboard: the state that shows a focus ring.
    /// </summary>
    FocusVisible = 1 << 3,

    /// <summary>
    /// The node or one of its descendants is <see cref="Focused"/>.
    /// </summary>
    FocusWithin = 1 << 4,

    /// <summary>
    /// The node or an ancestor is disabled (<see cref="NodeInput.Disabled"/>): its handlers and its descendants' are not called,
    /// and it takes no focus.
    /// </summary>
    Disabled = 1 << 5,

    /// <summary>
    /// A popup is open against the node, a transient one (a tooltip) aside (design §7.3, "The anchor's Open"): set when the popup
    /// opens, and cleared when it starts to close.
    /// </summary>
    Open = 1 << 6,

    /// <summary>
    /// A drag of a value the node takes as a drop target is over it (design §7, "Drag and drop"): set when the drag comes over it,
    /// cleared when the drag leaves it, drops, or ends.
    /// </summary>
    DragOver = 1 << 7,

    /// <summary>
    /// The node is checked (design §13.1, "The pseudo-state Checked"): a toggle button that is on sets it from its value, and its look
    /// (<see cref="RareStyles.Checked"/>) lies under the hovered and the pressed ones.
    /// </summary>
    Checked = 1 << 8,

    /// <summary>
    /// The node is the row a list chooses with the keys while the focus stays elsewhere: a candidate list's selected candidate (design
    /// §13.1, "The candidate list"). Its look (<see cref="RareStyles.Selected"/>) lies over the checked one and under the hovered one.
    /// </summary>
    Selected = 1 << 9,
}
