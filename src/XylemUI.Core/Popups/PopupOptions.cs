using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// How a popup opened with <see cref="ElementExtensions.Popup"/> is placed, closed, and moved (design §7.3).
/// </summary>
public sealed record PopupOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PopupOptions";
        }

        var text = RecordText.Begin("PopupOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets where the popup is placed against its anchor; <see cref="PopupPlacement.Below"/> by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets a value indicating whether the popup is modal: its root takes the pointer over the whole window, and the focus cannot
    /// leave it (design §7.2).
    /// </summary>
    public bool IsModal { get; init; }

    /// <summary>
    /// Gets a value indicating whether a press outside a popup that is not modal stops there; by default the press closes the popup
    /// and goes on to the node under it (design §7.3, "Closing").
    /// </summary>
    public bool ConsumeOutsidePress { get; init; }

    /// <summary>
    /// Gets whether a press outside the popup closes it, on a modal popup's backdrop; <see langword="null"/>, the default, closes a
    /// popup that is not modal and keeps a modal one.
    /// </summary>
    public bool? DismissOnOutsidePress { get; init; }

    /// <summary>
    /// Gets how the popup enters and leaves; <see langword="null"/>, the default, opens and closes it at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets which kind of popup this is (design §7.3, "The three kinds of popup"); <see cref="PopupShowMode.Standard"/> by default.
    /// A tooltip's popup and a drag's preview do not read it.
    /// </summary>
    public PopupShowMode ShowMode { get; init; }

    /// <summary>
    /// Gets a value indicating whether a <see cref="PopupShowMode.Transient"/> popup closes on a press outside it, on Esc, when the
    /// window stops being active, and when a scroll container its anchor is in scrolls (design §7.3, "Closing" of "The three kinds of
    /// popup"); <see langword="false"/> by default, which closes it on none of them. The other kinds do not read it.
    /// </summary>
    public bool IsLightDismissEnabled { get; init; }

    /// <summary>
    /// Gets the range of the anchor's text, in UTF-16 code units, that an <see cref="PopupShowMode.Attached"/> popup is placed
    /// against, as a caret's or an <c>@</c>'s place (design §7.3, "Where the second kind goes"); <see langword="null"/>, the default,
    /// or a <see langword="null"/> value places it against the anchor's box, as does an anchor with no client of the text input or one
    /// not laid out yet. The place is found again in each frame the popups are placed in, and when the range changes. The other kinds
    /// do not read it.
    /// </summary>
    public IReadOnlySignal<TextSelection?>? AnchorRange { get; init; }

    /// <summary>
    /// Gets a value indicating whether the popup is a tooltip's (design §7.3, "Nesting"): it pushes no focus scope, so that Tab does
    /// not go round it; it closes no sibling when it opens; and any other popup that opens closes it, except a
    /// <see cref="PopupShowMode.Transient"/> one.
    /// </summary>
    internal bool IsTooltip { get; init; }

    /// <summary>
    /// Gets a value indicating whether the popup holds a drag's preview (design §7.3, "The drag's preview root"): it pushes no focus
    /// scope, closes nothing and is closed by nothing but its drag, stays in front of every other popup, is placed where the drag puts
    /// it rather than against its anchor, and outlives its anchor's scroll.
    /// </summary>
    internal bool IsDragImage { get; init; }

    /// <summary>
    /// Gets a value indicating whether the popup lets the pointer through to what is under it: neither its frame nor its content
    /// writes a hit region (design §7.3, "Passing the pointer"). An annotated scroll bar's detail label sets it, as WinUI's tooltip
    /// takes no hit test (<c>ToolTip_Partial.cpp</c> line 129), so that the pointer that moves under the label it follows stays
    /// over the bar.
    /// </summary>
    internal bool PassesPointer { get; init; }

    /// <summary>
    /// Gets a value indicating whether the popup takes no pointer: one that lets it through, or a drag's preview, whose drop targets
    /// are under it.
    /// </summary>
    internal bool TakesNoPointer => PassesPointer || IsDragImage;

    /// <summary>
    /// Gets a value indicating whether the popup takes no focus when it opens and stays open when others open: a
    /// <see cref="PopupShowMode.Transient"/> popup that is neither a tooltip's nor a drag's preview (design §7.3, "The three kinds of
    /// popup").
    /// </summary>
    internal bool IsTransientShow => ShowMode == PopupShowMode.Transient && !IsTooltip && !IsDragImage;

    /// <summary>
    /// Gets a value indicating whether the popup is attached to a field that keeps the focus: an <see cref="PopupShowMode.Attached"/>
    /// popup that is neither a tooltip's nor a drag's preview (design §7.3, "The three kinds of popup").
    /// </summary>
    internal bool IsAttachedShow => ShowMode == PopupShowMode.Attached && !IsTooltip && !IsDragImage;

    /// <summary>
    /// Gets a value indicating whether the popup closes the popups its parent had open, and every tooltip, when it opens, and is
    /// closed by such a popup that opens after it: a standard popup and an <see cref="PopupShowMode.Attached"/> one (design §7.3,
    /// "Siblings and parent").
    /// </summary>
    internal bool ClosesSiblings => !IsTooltip && !IsDragImage && !IsTransientShow;

    /// <summary>
    /// Gets a value indicating whether the popup marks its anchor <see cref="PseudoState.Open"/> while it is open, and makes it
    /// expandable to assistive technology: a standard popup and an <see cref="PopupShowMode.Attached"/> one, a popup
    /// <see cref="OfWindow"/> aside (design §7.3, "a11y" of "The three kinds of popup").
    /// </summary>
    internal bool MarksAnchor => ClosesSiblings && !OfWindow;

    /// <summary>
    /// Gets a value indicating whether assistive technology reads the anchor's open state from the anchor itself, not from the popup: a
    /// context menu of a node that opens something else (design §4.4.1, "Expandable anchors").
    /// </summary>
    internal bool LeavesAnchorState { get; init; }

    /// <summary>
    /// Gets a value indicating whether the popup pushes a focus scope when it opens and marks its anchor <see cref="PseudoState.Open"/>
    /// while it is open: a standard popup (design §7.2 and §7.3, "The anchor's Open"). A popup <see cref="OfWindow"/> pushes its scope
    /// but leaves its anchor, the window's root, unmarked.
    /// </summary>
    internal bool IsStandard => !IsTooltip && !IsDragImage && !IsTransientShow && !IsAttachedShow;

    /// <summary>
    /// Gets a value indicating whether the popup belongs to the window rather than to a node: its anchor is the tree's root, which
    /// neither shows that it is open nor becomes expandable to assistive technology (an awaited dialog, design §13.1, "The dialog and
    /// flyout group", "Where it opens").
    /// </summary>
    internal bool OfWindow { get; init; }

    /// <summary>
    /// Gets the node whose box an <see cref="PopupShowMode.Attached"/> popup is placed against in place of its anchor's, as WinUI's
    /// <c>Popup.PlacementTarget</c>: the row around a field with frames before or after its text, whose edit stays the anchor that
    /// assistive technology finds expanded (design §13.1, "文字の入力の組", "候補の一覧を付けた欄の役"); none, the default, places it
    /// against the anchor. A range of <see cref="AnchorRange"/> still comes first.
    /// </summary>
    internal NodeHandle PlacementTarget { get; init; }

    /// <summary>
    /// Gets a value indicating whether a press outside the popup closes it, after the default is applied.
    /// </summary>
    internal bool DismissesOnOutsidePress => IsTransientShow ? IsLightDismissEnabled : !IsDragImage && (DismissOnOutsidePress ?? !IsModal);

    /// <summary>
    /// Gets a value indicating whether the popup closes when the window stops being active: a popup that is not modal and no drag's
    /// preview, and a <see cref="PopupShowMode.Transient"/> one only with light dismiss (design §7.3, "Closing").
    /// </summary>
    internal bool ClosesOnDeactivation => !IsModal && !IsDragImage && (!IsTransientShow || IsLightDismissEnabled);

    /// <summary>
    /// Gets a value indicating whether the popup closes when a scroll container its anchor is in scrolls: one that closes on the
    /// window's deactivation, but an <see cref="PopupShowMode.Attached"/> one, which moves with its anchor (design §7.3, "Closing").
    /// </summary>
    internal bool ClosesOnScroll => ClosesOnDeactivation && !IsAttachedShow;

    /// <summary>
    /// Throws when the options combine what the kinds of popup cannot: <see cref="IsModal"/> with a <see cref="ShowMode"/> other than
    /// <see cref="PopupShowMode.Standard"/> (design §7.3, "The three kinds of popup").
    /// </summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">The popup is modal and not <see cref="PopupShowMode.Standard"/>.</exception>
    internal static void Verify(PopupOptions options)
    {
        if (options.IsModal && options.ShowMode != PopupShowMode.Standard && !options.IsTooltip && !options.IsDragImage)
        {
            ThrowHelper.ThrowModalNotStandard();
        }
    }
}
