using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The edge of the window a <see cref="Primitive.Drawer"/> sits at (design §13.1, "The dialog and flyout group", "Drawer"). There is
/// no top edge.
/// </summary>
public enum DrawerSide : byte
{
    /// <summary>The edge where a line of text starts: the left one, until right-to-left layout (row P03b) turns it.</summary>
    Start,

    /// <summary>The edge where a line of text ends: the right one, until right-to-left layout (row P03b) turns it.</summary>
    End,

    /// <summary>The bottom edge.</summary>
    Bottom,
}

/// <summary>
/// Where a drawer sits, how it closes, what is behind it, and how it moves (design §13.1, "The dialog and flyout group", "Drawer").
/// </summary>
public sealed record DrawerOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DrawerOptions";
        }

        var text = RecordText.Begin("DrawerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the edge the drawer sits at; <see cref="DrawerSide.Start"/> by default.
    /// </summary>
    public DrawerSide Side { get; init; } = DrawerSide.Start;

    /// <summary>
    /// Gets a value indicating whether a press on the backdrop closes the drawer; it does by default (design §13.1, "Closing").
    /// </summary>
    public bool DismissOnBackdropPress { get; init; } = true;

    /// <summary>
    /// Gets the paint of the backdrop over the window; <see langword="null"/> paints nothing. As for a dialog, a drawer over another
    /// open modal dialog or drawer paints none (design §13.1, "Stacking").
    /// </summary>
    public Paint? Backdrop { get; init; }

    /// <summary>
    /// Gets how the drawer's surface comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets how the backdrop comes in and leaves, apart from the surface; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? BackdropMotion { get; init; }
}

/// <content>
/// The drawer (design §13.1, "The dialog and flyout group", "Drawer").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a drawer, open while the signal is true (design §13.1, "The dialog and flyout group", "Drawer"): a modal panel at an
    /// edge of the window, over a backdrop. It takes the whole length of its edge; the content sets its other size, at most the
    /// window's. While it is open, the focus stays in it, Tab goes round it, and the nodes behind it take no pointer. It focuses its
    /// first focusable node when it opens and gives the focus back when it closes. Esc and a press on the backdrop (unless
    /// <see cref="DrawerOptions.DismissOnBackdropPress"/> is off) close it and write false to the signal; the window's deactivation
    /// does not. Assistive technology reads a modal dialog, named by its <see cref="DialogTitle"/> and described by its
    /// <see cref="DialogDescription"/>; with no title, by the primitives' "Dialog". With a <see cref="DialogButtons{T}"/> row, Esc and
    /// Enter press its buttons as in a <see cref="Dialog"/>. It has no look: the content's node is its look.
    /// </summary>
    /// <param name="isOpen">Whether the drawer is open.</param>
    /// <param name="content">The drawer's content: its look, with what it holds.</param>
    /// <param name="options">Its edge, how it closes, its backdrop, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>A node of no size, out of its parent's flow, which the drawer's popup belongs to.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Drawer(Signal<bool> isOpen, Func<Element> content, DrawerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        DrawerOptions drawer = options ?? new DrawerOptions();
        return ThemedDrawer(isOpen, content, () => drawer);
    }

    /// <summary>
    /// Makes a drawer whose options are read each time it opens (<see cref="Drawer(Signal{bool}, Func{Element}, DrawerOptions?)"/>):
    /// a theme's drawer, whose backdrop follows the theme at the time it opens (design §13.1, "Theme").
    /// </summary>
    /// <param name="isOpen">Whether the drawer is open.</param>
    /// <param name="content">The drawer's content.</param>
    /// <param name="options">Gives the drawer's options: read when the drawer is made and each time it opens. Its edge is read
    /// when it is made.</param>
    /// <param name="label">Gives the name assistive technology reads, for a drawer of a part that has no title to show;
    /// <see langword="null"/> for the primitives' "Dialog".</param>
    /// <returns>A node of no size, out of its parent's flow, which the drawer's popup belongs to.</returns>
    internal static Element ThemedDrawer(
        Signal<bool> isOpen,
        Func<Element> content,
        Func<DrawerOptions> options,
        Func<PrimitiveStrings, string>? label = null
    )
    {
        Element anchor = ModalAnchor();
        DrawerSide side = options().Side;
        _ = OpenDialog(
            anchor.Tree!,
            anchor.Node,
            isOpen,
            content,
            () =>
            {
                DrawerOptions drawer = options();
                return new DialogOptions
                {
                    DismissOnBackdropPress = drawer.DismissOnBackdropPress,
                    Backdrop = drawer.Backdrop,
                    Motion = drawer.Motion,
                    BackdropMotion = drawer.BackdropMotion,
                    Label = label,
                };
            },
            ofWindow: false,
            side
        );
        return anchor;
    }
}
