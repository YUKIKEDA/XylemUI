using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The teaching tip (design §13.1, "The status and notification group", "TeachingTip").
/// </content>
public static partial class Primitive
{
    private static readonly TeachingTipOptions DefaultTeachingTipOptions = new();

    /// <summary>
    /// Opens a teaching tip against the node while the signal is true (design §13.1, "TeachingTip"): a <see cref="Flyout"/> of
    /// <see cref="FlyoutShowMode.Transient"/> that leaves the focus where it is, whose content Tab and F6 reach, and that a press
    /// outside it, Esc, the window's deactivation, and a scroll leave open. A close button after the content writes
    /// <see langword="false"/> to the signal; with <see cref="TeachingTipOptions.IsLightDismissEnabled"/>, those close it in its place,
    /// and it has no close button, as WinUI's teaching tip hides its own then. Esc in it gives the focus back. Assistive technology
    /// reads a dialog that is not modal, named by its <see cref="DialogTitle"/> as a flyout is, and reads its name when it opens (a
    /// polite live region). The close button is named Close in the window's language, and is empty, for a theme to give its glyph.
    /// The teaching tip has no look but what <see cref="TeachingTipOptions.Panel"/> gives: else the content's node is its look.
    /// </summary>
    /// <param name="target">The node the teaching tip is placed against.</param>
    /// <param name="isOpen">Whether the teaching tip is open, written both ways.</param>
    /// <param name="content">The teaching tip's content: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">How it closes, where it goes, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope, or no tables of a locale are provided.</exception>
    public static Element TeachingTip(this Element target, Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        UiTree tree = target.TreeOrThrow();
        RequireScope(nameof(TeachingTip));
        TeachingTipOptions tip = options ?? DefaultTeachingTipOptions;

        // The flyout's gate stands between the app's signal and the popup, so that the press on the target that light dismissed the
        // teaching tip does not open it again with its click.
        var shown = Signal.Create(false);
        PopupBlock block = OpenTeachingTip(tree, target.Node, isOpen, shown, content, tip.Placement, tip);
        var gate = new TransientGate(isOpen, shown, block);
        _ = Effect.Create(gate.FromApp);
        _ = Effect.Create(gate.FromPopup);
        return target
            .OnPassive(PointerEventKind.Leave, EventPhase.Bubble, gate.Forget)
            .OnPassive(PointerEventKind.Cancel, EventPhase.Bubble, gate.Forget);
    }

    /// <summary>
    /// Opens a teaching tip with no target while the signal is true (design §13.1, "TeachingTip", PR #1303's question 14): the
    /// <see cref="TeachingTip(Element, Signal{bool}, Func{Element}, TeachingTipOptions?)"/> of the window's root, at the bottom of the
    /// window, at the end, whatever <see cref="TeachingTipOptions.Placement"/> says (question 22), as WinUI's <c>Target</c> may be
    /// left out. It closes and reads as the one with a target does; with no title, it is named by the primitives' "Dialog" in the
    /// window's locale.
    /// </summary>
    /// <param name="isOpen">Whether the teaching tip is open, written both ways.</param>
    /// <param name="content">The teaching tip's content: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">How it closes and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>A node of no size, out of its parent's flow, which the teaching tip belongs to.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no tables of
    /// a locale are provided.</exception>
    public static Element TeachingTip(Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(TeachingTip));
        TeachingTipOptions tip = options ?? DefaultTeachingTipOptions;
        Element anchor = ModalAnchor();

        // No node is given as the anchor: the popup takes the tree's root when it opens, which the tree has only after the window's
        // root function returns.
        _ = OpenTeachingTip(anchor.Tree!, default, isOpen, isOpen, content, Toast.PlacementOf(ToastPlacement.BottomEnd), tip);
        return anchor;
    }

    // The flyout of a teaching tip: transient, light dismissed only when the options say so, the content followed by the close
    // button when it is not, and a polite live region, whose name is read as the dialog joins the accessibility tree (an added node
    // with a name and a live setting raises LiveRegionChanged, design §4.4.1, "Live regions"). The box around the content is a group
    // with no name that is Off, so that its nodes, which would take the dialog's setting, are not read one by one as they are added:
    // a node with no role is not in the accessibility tree, and its setting would reach no node.
    private static PopupBlock OpenTeachingTip(
        UiTree tree,
        NodeHandle target,
        Signal<bool> isOpen,
        Signal<bool> shown,
        Func<Element> content,
        PopupPlacement placement,
        TeachingTipOptions tip
    )
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        bool lightDismiss = tip.IsLightDismissEnabled;
        return OpenFlyout(
            tree,
            target,
            target,
            shown,
            () =>
            {
                Element made = content();
                Element? close = lightDismiss ? null : CloseButton(() => isOpen.Set(false), strings);
                Element body =
                    tip.Panel is { } panel ? Box(panel(new TeachingTipParts(made, close)))
                    : close is { } button ? Row(made, button)
                    : Box(made);
                tree.SetPartAccessibility(body.Node, new AccessibilityInfo { Role = SemanticsRole.Group, Live = SemanticsLive.Off });
                return body;
            },
            placement,
            tip.Motion,
            transient: true,
            lightDismiss: lightDismiss,
            live: SemanticsLive.Polite
        );
    }
}
