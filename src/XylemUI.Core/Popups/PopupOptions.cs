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
    /// Gets a value indicating whether the popup takes no focus when it opens and stays open when others open: a
    /// <see cref="PopupShowMode.Transient"/> popup that is neither a tooltip's nor a drag's preview (design §7.3, "The three kinds of
    /// popup").
    /// </summary>
    internal bool IsTransientShow => ShowMode == PopupShowMode.Transient && !IsTooltip && !IsDragImage;

    /// <summary>
    /// Gets a value indicating whether the popup pushes a focus scope when it opens and marks its anchor <see cref="PseudoState.Open"/>
    /// while it is open: a standard popup (design §7.2 and §7.3, "The anchor's Open"). A popup <see cref="OfWindow"/> pushes its scope
    /// but leaves its anchor, the window's root, unmarked.
    /// </summary>
    internal bool IsStandard => !IsTooltip && !IsDragImage && !IsTransientShow;

    /// <summary>
    /// Gets a value indicating whether the popup belongs to the window rather than to a node: its anchor is the tree's root, which
    /// neither shows that it is open nor becomes expandable to assistive technology (an awaited dialog, design §13.1, "The dialog and
    /// flyout group", "Where it opens").
    /// </summary>
    internal bool OfWindow { get; init; }

    /// <summary>
    /// Gets a value indicating whether a press outside the popup closes it, after the default is applied.
    /// </summary>
    internal bool DismissesOnOutsidePress => IsTransientShow ? IsLightDismissEnabled : !IsDragImage && (DismissOnOutsidePress ?? !IsModal);

    /// <summary>
    /// Gets a value indicating whether the popup closes when the window stops being active and when a scroll container its anchor is
    /// in scrolls: a popup that is not modal and no drag's preview, and a <see cref="PopupShowMode.Transient"/> one only with light
    /// dismiss (design §7.3, "Closing").
    /// </summary>
    internal bool ClosesOnDeactivationAndScroll => !IsModal && !IsDragImage && (!IsTransientShow || IsLightDismissEnabled);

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
