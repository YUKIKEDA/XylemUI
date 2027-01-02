using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// Whether a flyout takes the focus (design §13.1, "The dialog and flyout group", "Flyout").
/// </summary>
public enum FlyoutShowMode : byte
{
    /// <summary>
    /// The flyout takes the focus when it opens and gives it back when it closes; a press outside it closes it and goes no further.
    /// </summary>
    Standard,

    /// <summary>
    /// The flyout leaves the focus where it is (a popup of <see cref="PopupShowMode.Transient"/>, design §7.3); Tab and F6 reach its
    /// content. A press outside it closes it and goes on to the node under it.
    /// </summary>
    Transient,
}

/// <summary>
/// Whether a flyout takes the focus, where it goes against its anchor, and how it moves (design §13.1, "The dialog and flyout group",
/// "Flyout").
/// </summary>
public sealed record FlyoutOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FlyoutOptions";
        }

        var text = RecordText.Begin("FlyoutOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets whether the flyout takes the focus; <see cref="FlyoutShowMode.Standard"/> by default.
    /// </summary>
    public FlyoutShowMode ShowMode { get; init; }

    /// <summary>
    /// Gets where the flyout goes against its anchor; below it from the left edge by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets how the flyout comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets the node that names the flyout while it has no title, when it is not the anchor: a part whose anchor is a box around
    /// the node assistive technology reads, such as a navigation item's; none for the anchor.
    /// </summary>
    internal NodeHandle NamedBy { get; init; }
}

/// <summary>
/// Where a popconfirm goes against its anchor and how it moves (design §13.1, "The dialog and flyout group", "Popconfirm").
/// </summary>
public sealed record PopconfirmOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PopconfirmOptions";
        }

        var text = RecordText.Begin("PopconfirmOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets where the popconfirm goes against its anchor; below it from the left edge by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets how the popconfirm comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }
}

/// <content>
/// The flyout and the popconfirm (design §13.1, "The dialog and flyout group", "Flyout" and "Popconfirm").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Opens a flyout against the node while the signal is true (design §13.1, "The dialog and flyout group", "Flyout"): a popup
    /// that holds the content, focuses its first focusable node when it opens (the content's box itself when nothing in it takes
    /// the focus), keeps Tab going round it, and gives the focus back when it closes. A press outside it, Esc, the window's
    /// deactivation, and a scroll of a container its anchor is in close it and write false to the signal; the press outside goes no
    /// further, so that a press on the button that opened it only closes it. The app opens it by writing true to the signal.
    /// Assistive technology reads a dialog that is not modal, named by its <see cref="DialogTitle"/> and described by its
    /// <see cref="DialogDescription"/>; with no title, by its anchor (labelled-by, so in the anchor's words), and with no name
    /// there either, by the primitives' "Dialog" in the window's locale. With a
    /// <see cref="DialogButtons{T}"/> row in it, Enter presses its default button as in a <see cref="Dialog"/>, and Esc still closes
    /// the flyout rather than pressing a button. The flyout has no look: the content's node is its look.
    /// <para>
    /// With <see cref="FlyoutShowMode.Transient"/>, the flyout leaves the focus where it is, and Tab and F6 reach its content; a
    /// press outside it closes it and goes on to the node under it, Esc closes it, and so do the window's deactivation and a scroll.
    /// A press on the anchor that closed it goes on too, but the flyout does not open again when that click writes true to the
    /// signal (WinUI's <c>Button_SuppressFlyoutOpening</c>); the pointer leaving the anchor, or its press cancelled, ends that.
    /// </para>
    /// </summary>
    /// <param name="anchor">The node the flyout is placed against.</param>
    /// <param name="isOpen">Whether the flyout is open, written both ways.</param>
    /// <param name="content">The flyout's content: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">Where the flyout goes and how it moves; below the node, at once, when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element Flyout(this Element anchor, Signal<bool> isOpen, Func<Element> content, FlyoutOptions? options = null) =>
        OwnedFlyout(anchor, isOpen, content, options, owner: null);

    /// <summary>
    /// Opens a flyout (<see cref="Flyout(Element, Signal{bool}, Func{Element}, FlyoutOptions?)"/>) whose popup a primitive knows as
    /// its own: a command bar flyout's is a menu's, which a chosen item of its list closes (design §13.1, "CommandBarFlyout").
    /// </summary>
    /// <param name="anchor">The node the flyout is placed against.</param>
    /// <param name="isOpen">Whether the flyout is open.</param>
    /// <param name="content">The flyout's content, made each time it opens.</param>
    /// <param name="options">Where the flyout goes and how it moves.</param>
    /// <param name="owner">What made the popup (<see cref="PopupBlock.Owner"/>); <see langword="null"/> for none.</param>
    /// <param name="focus">Focuses a node of a standard flyout's content once it opens and returns whether it did; when it did not, or
    /// for <see langword="null"/>, the first node of the content that takes the focus takes it, as a flyout's does.</param>
    /// <param name="transient">Takes the block of a transient flyout's popup, which can turn it standard while it is open
    /// (<see cref="PopupBlock.ShowStandard"/>); <see langword="null"/> for none.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    internal static Element OwnedFlyout(
        Element anchor,
        Signal<bool> isOpen,
        Func<Element> content,
        FlyoutOptions? options,
        object? owner,
        Func<bool>? focus = null,
        Action<PopupBlock>? transient = null
    )
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        UiTree tree = anchor.TreeOrThrow();
        RequireScope(nameof(Flyout));
        FlyoutOptions flyout = options ?? new FlyoutOptions();
        NodeHandle namedBy = flyout.NamedBy.IsNone ? anchor.Node : flyout.NamedBy;
        if (flyout.ShowMode == FlyoutShowMode.Standard)
        {
            _ = OpenFlyout(tree, anchor.Node, namedBy, isOpen, content, flyout.Placement, flyout.Motion, owner: owner, focus: focus);
            return anchor;
        }

        // The popup's own signal stands between the app's and the popup, so that an opening the anchor's press asks for is
        // refused before the popup sees it (PR #1137's question 1).
        var shown = Signal.Create(false);
        PopupBlock block = OpenFlyout(tree, anchor.Node, namedBy, shown, content, flyout.Placement, flyout.Motion, transient: true, owner: owner);
        transient?.Invoke(block);
        var gate = new TransientGate(isOpen, shown, block);
        _ = Effect.Create(gate.FromApp);
        _ = Effect.Create(gate.FromPopup);
        return anchor
            .OnPassive(PointerEventKind.Leave, EventPhase.Bubble, gate.Forget)
            .OnPassive(PointerEventKind.Cancel, EventPhase.Bubble, gate.Forget);
    }

    /// <summary>
    /// Opens a popconfirm against the node while the signal is true (design §13.1, "The dialog and flyout group", "Popconfirm"): a
    /// <see cref="Flyout"/> that holds the content above a <see cref="DialogButtons{T}"/> row of the buttons, named as a flyout is (by
    /// its <see cref="DialogTitle"/>, else by its anchor). A press on a button
    /// closes it and then calls <paramref name="onChoose"/> with the button's value. Closing it otherwise, by a press outside it, Esc,
    /// the window's deactivation, a scroll of a container its anchor is in, or false written to the signal, calls
    /// <paramref name="onChoose"/> with <see langword="false"/>; a popconfirm whose scope is disposed while it is open calls
    /// nothing. Enter presses the default button as in a dialog; Esc does not press
    /// the cancel button but closes the popconfirm. The first focus is the dialog's (design §13.1, "The first focus"). The buttons
    /// are made by the <see cref="DialogPresenter"/> provided where the popconfirm is declared.
    /// </summary>
    /// <param name="anchor">The node the popconfirm is placed against.</param>
    /// <param name="isOpen">Whether the popconfirm is open, written both ways.</param>
    /// <param name="content">The content above the buttons: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="buttons">The buttons: at least one, one of the kind <see cref="DialogButtonKind.Cancel"/> at most, and one
    /// default at most.</param>
    /// <param name="onChoose">What runs once the popconfirm has closed, with the chosen button's value, or <see langword="false"/>
    /// when no button was chosen; in the scope current now.</param>
    /// <param name="options">Where the popconfirm goes and how it moves; below the node, at once, when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">No button, two cancel buttons, or two default buttons.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element Popconfirm(
        this Element anchor,
        Signal<bool> isOpen,
        Func<Element> content,
        IReadOnlyList<DialogButton<bool>> buttons,
        Action<bool> onChoose,
        PopconfirmOptions? options = null
    )
    {
        return ThemedPopconfirm(anchor, isOpen, content, buttons, onChoose, options, static (above, row) => Column(above, row));
    }

    /// <summary>
    /// Makes a popconfirm (<see cref="Popconfirm"/>) whose content and button row a theme puts together: the theme's surface around
    /// them.
    /// </summary>
    /// <param name="anchor">The node the popconfirm is placed against.</param>
    /// <param name="isOpen">Whether it is open.</param>
    /// <param name="content">The content above the buttons.</param>
    /// <param name="buttons">The buttons.</param>
    /// <param name="onChoose">What choosing runs.</param>
    /// <param name="options">The placement and the motion.</param>
    /// <param name="compose">Puts the content and the button row together, each time it opens.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    internal static Element ThemedPopconfirm(
        Element anchor,
        Signal<bool> isOpen,
        Func<Element> content,
        IReadOnlyList<DialogButton<bool>> buttons,
        Action<bool> onChoose,
        PopconfirmOptions? options,
        Func<Element, Element, Element> compose
    )
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(buttons);
        ArgumentNullException.ThrowIfNull(onChoose);
        CheckDialogButtons(buttons);
        UiTree tree = anchor.TreeOrThrow();
        RequireScope(nameof(Popconfirm));
        PopconfirmOptions popconfirm = options ?? new PopconfirmOptions();
        var choice = new PopconfirmChoice(isOpen, onChoose);
        _ = Effect.Create(choice.Watch);
        _ = OpenFlyout(
            tree,
            anchor.Node,
            anchor.Node,
            isOpen,
            () =>
            {
                DialogPresenter presenter = DialogPresenter.Current.Use();
                Element above = content();
                return compose(above, DialogButtons(buttons, choice.Choose, new DialogButtonsOptions { Button = presenter.Button }));
            },
            popconfirm.Placement,
            popconfirm.Motion
        );
        return anchor;
    }

    /// <summary>
    /// Makes one flyout for many anchors (<see cref="Flyout(Element, Signal{bool}, Func{Element}, FlyoutOptions?)"/>), such as the
    /// cells of a virtualized list: <see cref="PopupBlock.AddAnchor"/> marks each, and <see cref="PopupBlock.OpenAt"/> opens the flyout
    /// against one, which names it.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="isOpen">Whether the flyout is open.</param>
    /// <param name="content">The flyout's content, made each time it opens; it reads the anchor from <see cref="PopupBlock.Anchor"/>.</param>
    /// <returns>The flyout's block.</returns>
    private static PopupBlock SharedFlyout(UiTree tree, Signal<bool> isOpen, Func<Element> content) =>
        OpenFlyout(tree, default, default, isOpen, content, PopupPlacement.Below, motion: null);

    // A flyout's popup: the content in a box that is the dialog's root (its role, its name from its title or else from namedBy, its
    // description, its row's Enter), in a popup that takes the press outside it (design §13.1, "Closing": Avalonia's flyout passes
    // no press on, Popup.cs line 101). Esc closes it whatever its row holds, as the table of "Closing" says. With no title and no
    // name in namedBy, the box is named by the label's string of the window's locale, the primitives' "Dialog" when there is no
    // label; the dress, when given, takes the box once it is made, for a theme's look (an overflow list's surface); the owner marks
    // the popup as a primitive's own (a command bar flyout's, as a menu's); focus, when given, picks the node a standard flyout
    // focuses first. A transient one closes on a press outside it, Esc, the window's deactivation, and a scroll unless lightDismiss
    // is false (a teaching tip's default, design §7.3, "Closing"); live is how assistive technology reads the box when it opens (a
    // teaching tip's Polite).
    private static PopupBlock OpenFlyout(
        UiTree tree,
        NodeHandle anchor,
        NodeHandle namedBy,
        Signal<bool> isOpen,
        Func<Element> content,
        PopupPlacement placement,
        ShowMotion? motion,
        bool transient = false,
        Func<PrimitiveStrings, string>? label = null,
        Action<Element>? dress = null,
        object? owner = null,
        Func<bool>? focus = null,
        bool lightDismiss = true,
        SemanticsLive live = SemanticsLive.Inherit
    )
    {
        // The strings of the window's locale, read where the flyout is declared (design §2.13).
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        PopupOptions popup = transient
            ? new PopupOptions
            {
                Placement = placement,
                Motion = motion,
                ShowMode = PopupShowMode.Transient,
                IsLightDismissEnabled = lightDismiss,
            }
            : new PopupOptions
            {
                Placement = placement,
                Motion = motion,
                ConsumeOutsidePress = true,
            };
        DialogRoot? made = null;
        return PopupBlock.Create(
            tree,
            anchor,
            isOpen,
            () =>
            {
                // Content that throws leaves the surface of the opening before, which has gone.
                made = null;
                var root = new DialogRoot(tree) { EscDismisses = true, NamedBy = anchor.IsNone ? PopupBlock.Building!.Anchor : namedBy };
                Element surface = Box(DialogRoot.Key.Provide(root, content)).OnActionsOf<DialogAction>(root.Handle, root.Can);
                root.Attach(surface.Node);
                NodeHandle node = surface.Node;
                _ = Effect.Create(() =>
                {
                    PrimitiveStrings text = strings.Get();
                    tree.SetPartAccessibility(
                        node,
                        new AccessibilityInfo
                        {
                            Role = SemanticsRole.Dialog,
                            Name = label is null ? text.DialogLabel : label(text),
                            Live = live,
                        }
                    );
                });
                dress?.Invoke(surface);
                made = root;
                return surface;
            },
            popup,
            transient ? null : _ => FocusOpened(made, focus),
            owner
        );
    }

    // A standard flyout's first focus: the node focus picks, else the first node of the content that takes it, else the surface.
    private static void FocusOpened(DialogRoot? made, Func<bool>? focus)
    {
        if (focus?.Invoke() != true)
        {
            made?.FocusFirst(surfaceLast: true);
        }
    }

    // Between the app's signal of a transient flyout and its popup's (design §13.1, "Flyout", PR #1137's question 1): the app's true
    // opens the popup unless the popup was just closed by a press on its anchor, whose click is what wrote it; then the app's
    // signal goes back to false, once. The popup closing itself writes false to the app's signal.
    private sealed class TransientGate(Signal<bool> isOpen, Signal<bool> shown, PopupBlock block)
    {
        public void FromApp()
        {
            if (!isOpen.Get())
            {
                shown.Set(false);
                return;
            }

            if (block.ClosedByAnchorPress && block.Popup is null or { Closing: true })
            {
                block.ClosedByAnchorPress = false;
                isOpen.Set(false);
                return;
            }

            block.ClosedByAnchorPress = false;
            shown.Set(true);
        }

        public void FromPopup()
        {
            if (!shown.Get())
            {
                isOpen.Set(false);
            }
        }

        // The pointer left the anchor, or its press was cancelled: no click of that press is coming.
        public void Forget(in PointerEvent e) => block.ClosedByAnchorPress = false;
    }

    // What a popconfirm chose: a button's value, or false when it closed with none (design §13.1, "Popconfirm").
    private sealed class PopconfirmChoice(Signal<bool> isOpen, Action<bool> onChoose)
    {
        private bool _open;
        private bool _chosen;

        // A button: the popconfirm closes first, then the choice runs.
        public void Choose(bool value)
        {
            _chosen = true;
            isOpen.Set(false);
            onChoose(value);
        }

        // The signal: an opening clears the last choice; a closing with no button chosen chooses false. What the choice reads is
        // not tracked, so that only the signal runs this again.
        public void Watch()
        {
            bool open = isOpen.Get();
            bool closed = _open && !open;
            _open = open;
            if (open)
            {
                _chosen = false;
                return;
            }

            if (!closed || _chosen)
            {
                return;
            }

            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                onChoose(false);
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }
    }
}
