using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// How a dialog closes, what is behind it, what it is to assistive technology, and how it moves (design §13.1, "Menu and Dialog";
/// "The dialog and flyout group").
/// </summary>
public sealed record DialogOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialogOptions";
        }

        var text = RecordText.Begin("DialogOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether a press on the backdrop closes the dialog; it does not by default (design §7.3, "Closing").
    /// </summary>
    public bool DismissOnBackdropPress { get; init; }

    /// <summary>
    /// Gets the paint of the backdrop over the window; <see langword="null"/> paints nothing. The backdrop takes the pointer either
    /// way. A dialog that opens over another modal dialog of the window paints none, so that the window does not darken twice
    /// (design §13.1, "The dialog and flyout group", "Stacking").
    /// </summary>
    public Paint? Backdrop { get; init; }

    /// <summary>
    /// Gets how the dialog's surface, the box that holds the content, comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets how the backdrop comes in and leaves, apart from the surface; <see langword="null"/> for at once. The dialog is gone once
    /// both have left.
    /// </summary>
    public ShowMotion? BackdropMotion { get; init; }

    /// <summary>
    /// Gets what the dialog is to assistive technology: a dialog, the default, or an alert dialog.
    /// </summary>
    public DialogKind Kind { get; init; }

    /// <summary>
    /// Gets the room between the window's edges and the surface, on each side, in logical pixels: the surface is at most the window's
    /// client area less it, also when its content asks for more. <see langword="null"/> is none; a theme's dialog gives its own
    /// (design §13.1, "The dialog and flyout group", "Size").
    /// </summary>
    public float? Margin { get; init; }

    /// <summary>
    /// Gets the distance from the window's top edge to the surface's, in logical pixels; <see langword="null"/>, the default, centers
    /// the surface. The command palette's surface keeps its top edge as its list grows and shrinks (design §13.1, "The command
    /// palette", question 13-7).
    /// </summary>
    internal float? Top { get; init; }

    /// <summary>
    /// Gets what reads the room to the window's left and right edges while the dialog is open, in place of <see cref="Margin"/> there;
    /// <see langword="null"/>, the default, keeps the margin. The command palette is as wide as a narrow window (question 13-10).
    /// </summary>
    internal Func<float>? Sides { get; init; }

    /// <summary>
    /// Gets what gives the dialog's name to assistive technology in the window's locale while no title names it;
    /// <see langword="null"/>, the default, is the primitives' "Dialog" or "Alert". The command palette is named by the text its empty
    /// field shows (question 13-8).
    /// </summary>
    internal Func<PrimitiveStrings, string>? Label { get; init; }
}

/// <content>
/// The modal dialog (design §13.1, "Menu and Dialog"; "The dialog and flyout group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a modal dialog, open while the signal is true (design §13.1, "Dialog"): over the whole window, a backdrop with the
    /// content at its center. While it is open, the focus stays in it, Tab goes round it, and the nodes behind it take no pointer.
    /// It focuses the first focusable node of the content when it opens (with a <see cref="DialogButtons{T}"/> row, as design §13.1,
    /// "The first focus", says), and gives the focus back when it closes. Esc closes it and writes false to the signal; with a
    /// <see cref="DialogButtons{T}"/> row, Esc and Enter press its buttons instead. Assistive technology reads a modal dialog (or an
    /// alert dialog), named by its <see cref="DialogTitle"/> and described by its <see cref="DialogDescription"/>; with no title, by
    /// the primitives' "Dialog" or "Alert" in the window's locale.
    /// </summary>
    /// <param name="isOpen">Whether the dialog is open.</param>
    /// <param name="content">The dialog's content: its look, with what it holds.</param>
    /// <param name="options">How it closes, its backdrop, its kind, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>A node of no size, out of its parent's flow, which the dialog's popup belongs to.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        DialogOptions dialog = options ?? new DialogOptions();
        return ThemedDialog(isOpen, content, () => dialog);
    }

    /// <summary>
    /// Makes a modal dialog whose options are read each time it opens (<see cref="Dialog(Signal{bool}, Func{Element}, DialogOptions?)"/>):
    /// a theme's dialog, whose backdrop follows the theme at the time it opens (design §13.1, "Theme").
    /// </summary>
    /// <param name="isOpen">Whether the dialog is open.</param>
    /// <param name="content">The dialog's content.</param>
    /// <param name="options">Gives the dialog's options: read when the dialog is made and each time it opens.</param>
    /// <returns>A node of no size, out of its parent's flow, which the dialog's popup belongs to.</returns>
    internal static Element ThemedDialog(Signal<bool> isOpen, Func<Element> content, Func<DialogOptions> options)
    {
        // The anchor is out of its parent's flow, so that it takes no room, nor a gap of a flex parent.
        Element anchor = ModalAnchor();
        UiTree tree = anchor.Tree!;
        _ = OpenDialog(tree, anchor.Node, isOpen, content, options, ofWindow: false);
        return anchor;
    }

    // A node of no size, out of its parent's flow, that a modal dialog or a drawer opens against.
    private static Element ModalAnchor()
    {
        Element anchor = Box();
        anchor.Tree!.SetStyle(
            anchor.Node,
            new LayoutStyle
            {
                Position = Position.Absolute,
                Width = Length.Px(0),
                Height = Length.Px(0),
            }
        );
        return anchor;
    }

    /// <summary>
    /// Makes the block of a modal dialog against an anchor (<see cref="Dialog"/>), or against the window's root for an awaited dialog
    /// (<see cref="DialogHost"/>).
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="anchor">The anchor: a node of no size, or the tree's root.</param>
    /// <param name="isOpen">Whether the dialog is open.</param>
    /// <param name="content">The dialog's content.</param>
    /// <param name="options">Gives the dialog's options: read when the block is made, for how it closes, and each time it opens.</param>
    /// <param name="ofWindow">Whether the anchor is the window's root (<see cref="PopupOptions.OfWindow"/>).</param>
    /// <param name="side">The edge a drawer's surface sits at (<see cref="Drawer"/>); <see langword="null"/> centers a dialog's.</param>
    /// <param name="keepsOpen">Whether the dialog stays open at a press on its backdrop and at Core's Esc whatever its options and its
    /// cancel button say (<see cref="PopupBlock.KeepsOpen"/>): the progress dialog's, which closes only when its work ends.</param>
    /// <returns>The popup's block.</returns>
    internal static PopupBlock OpenDialog(
        UiTree tree,
        NodeHandle anchor,
        Signal<bool> isOpen,
        Func<Element> content,
        Func<DialogOptions> options,
        bool ofWindow,
        DrawerSide? side = null,
        bool keepsOpen = false
    )
    {
        // The strings of the window's locale, read where the dialog is declared (design §2.13).
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        var popup = new PopupOptions
        {
            IsModal = true,
            Placement = PopupPlacement.Fill,
            DismissOnOutsidePress = options().DismissOnBackdropPress,
            OfWindow = ofWindow,
        };
        DialogRoot? made = null;
        return PopupBlock.Create(
            tree,
            anchor,
            isOpen,
            () => Backdrop(tree, isOpen, content, options(), strings, side, keepsOpen, out made),
            popup,
            _ => made?.FocusFirst()
        );
    }

    // The backdrop fills the popup, inside the margin, and centers the surface, or puts it at the options' distance from the top; the
    // surface holds the content and is at most the room left.
    // The surface takes the pointer, so that a press on it is not a press on the backdrop, which the root's hit region is (design §7.3,
    // "Closing"). The surface is the dialog's root: its role, its relations, and its keys.
    private static Element Backdrop(
        UiTree tree,
        Signal<bool> isOpen,
        Func<Element> content,
        DialogOptions dialog,
        IReadOnlySignal<PrimitiveStrings> strings,
        DrawerSide? side,
        bool keepsOpen,
        out DialogRoot made
    )
    {
        var root = new DialogRoot(tree);
        Element body = DialogRoot.Key.Provide(root, content);
        Element surface = Box(body).BlocksPointer().OnActionsOf<DialogAction>(root.Handle, root.Can);

        // A drawer's surface takes the whole length of its edge; the content sets the other size (design §13.1, "Drawer"). The surface
        // is a column, so that content taller than the room shrinks to it, and a scroll box inside scrolls ("Size").
        tree.SetStyle(
            surface.Node,
            new LayoutStyle
            {
                Algorithm = LayoutAlgorithm.Flex.Column,
                MaxWidth = Length.Percent(1),
                MaxHeight = Length.Percent(1),
                Width = side == DrawerSide.Bottom ? Length.Percent(1) : Length.Auto,
                Height = side is DrawerSide.Start or DrawerSide.End ? Length.Percent(1) : Length.Auto,
            }
        );
        root.Attach(surface.Node);
        DialogKind kind = dialog.Kind;
        Func<PrimitiveStrings, string>? label = dialog.Label;
        NodeHandle node = surface.Node;
        _ = Effect.Create(() =>
        {
            PrimitiveStrings text = strings.Get();
            tree.SetPartAccessibility(
                node,
                new AccessibilityInfo
                {
                    Role = kind == DialogKind.Alert ? SemanticsRole.AlertDialog : SemanticsRole.Dialog,
                    States = SemanticsStates.Modal,
                    Name =
                        label is not null ? label(text)
                        : kind == DialogKind.Alert ? text.AlertDialogLabel
                        : text.DialogLabel,
                }
            );
        });

        float margin = dialog.Margin ?? 0;
        Element backdrop = Box(surface);
        tree.SetStyle(
            backdrop.Node,
            new LayoutStyle
            {
                Algorithm = new LayoutAlgorithm.Flex(
                    new FlexProps
                    {
                        Direction = side is DrawerSide.Start or DrawerSide.End ? FlexDirection.Row : FlexDirection.Column,
                        JustifyContent = new ContentAlignment(
                            side switch
                            {
                                null => dialog.Top is null ? AlignContentKeyword.Center : AlignContentKeyword.FlexStart,
                                DrawerSide.Start => AlignContentKeyword.FlexStart,
                                _ => AlignContentKeyword.FlexEnd,
                            }
                        ),
                        AlignItems = new ItemAlignment(side is null ? AlignItemsKeyword.Center : AlignItemsKeyword.FlexStart),
                    }
                ),
                Width = Length.Percent(1),
                Height = Length.Percent(1),
                Padding = EdgeInsets.All(margin) with { Top = LengthPercentage.Px(dialog.Top ?? margin) },
            }
        );

        if (dialog.Sides is { } sides)
        {
            _ = Effect.Create(() =>
            {
                var side = LengthPercentage.Px(sides());
                LayoutStyle style = tree.Nodes.GetRef(backdrop.Node).Layout.Style;
                tree.SetStyle(backdrop.Node, style with { Padding = style.Padding with { Left = side, Right = side } });
            });
        }

        // Outside the surface is the backdrop, where the window's title bar still works (design §6.0.2, "モーダルのポップアップ").
        PopupBlock block = PopupBlock.Building!;
        block.Surface = surface.Node;
        block.KeepsOpen = keepsOpen ? static () => true : root.CancelDisabled;
        if (dialog.Motion is { } motion)
        {
            block.Animate(surface.Node, motion);
        }

        if (dialog.BackdropMotion is { } backdropMotion)
        {
            block.Animate(backdrop.Node, backdropMotion);
        }

        // Only the lowest open dialog paints its backdrop ("Stacking"), decided by the order the dialogs opened in: one that starts
        // to close leaves the order at once, and its motion fades the paint it had.
        DialogTables tables = DialogTables.Of(tree);
        NodeHandle backdropNode = backdrop.Node;
        Paint? fill = dialog.Backdrop;
        _ = Effect.Create(() =>
        {
            if (isOpen.Get())
            {
                tables.Join(tree, backdropNode, fill);
            }
            else
            {
                tables.Leave(tree, backdropNode);
            }
        });
        Scope.OnCleanup(() => tables.Leave(tree, backdropNode));

        made = root;
        return backdrop;
    }

    // The first focusable node of the dialog takes the focus; with none, the focus behind it is emptied, so that no key goes to a
    // node the dialog covers.
    private static void FocusContent(UiTree tree)
    {
        if (tree.Focus.MoveToTabEnd(last: false))
        {
            return;
        }

        NodeHandle focused = tree.Focus.Focused;
        if (tree.Nodes.IsAlive(focused))
        {
            tree.Focus.Lose(focused);
        }
    }
}
