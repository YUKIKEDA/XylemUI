using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <summary>
/// Lays out the dialogs of <see cref="DialogHost"/> (design §13.1, "The dialog and flyout group", "The look"): a theme provides its
/// own through <see cref="Current"/>. The default has no look: the title, the message, the content, and the buttons in a column.
/// </summary>
public abstract class DialogPresenter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DialogPresenter"/> class.
    /// </summary>
    protected DialogPresenter() { }

    /// <summary>
    /// Gets the key of the presenter the dialogs of a <see cref="DialogHost"/> use: the one provided where
    /// <see cref="Dialogs.Use"/> was called, else the default with no look.
    /// </summary>
    public static Context<DialogPresenter> Current { get; } = new(new PlainPresenter());

    /// <summary>
    /// Lays out a dialog's surface, the box the dialog holds over its backdrop. A presenter wraps the title in
    /// <see cref="Primitive.DialogTitle"/> and the message in <see cref="Primitive.DialogDescription"/>, so that they name and
    /// describe the dialog.
    /// </summary>
    /// <param name="surface">The parts.</param>
    /// <returns>The surface: a node of the current tree with no parent.</returns>
    public abstract Element Surface(DialogSurface surface);

    /// <summary>
    /// Makes a button of the dialog's row, as <see cref="DialogButtonsOptions.Button"/> does.
    /// </summary>
    /// <param name="button">What it looks like.</param>
    /// <param name="onClick">What a press runs.</param>
    /// <returns>The button.</returns>
    public abstract Element Button(DialogButtonLook button, Action onClick);

    /// <summary>
    /// Gets the backdrop, the motions, the margin, and the backdrop's press of the dialogs of a <see cref="DialogHost"/> that give
    /// none of their own (<see cref="DialogRequest{T}.Dialog"/>), as Flutter's dialog theme gives its barrier's color (design §13.1,
    /// "The dialog and flyout group", PR #1107's question 8); <see langword="null"/>, the default, for none: no backdrop, no motion,
    /// and no margin. Its <see cref="DialogOptions.Kind"/> is not read.
    /// </summary>
    public virtual DialogOptions? Dialog => null;

    /// <summary>
    /// Gets what makes the look of the progress of <see cref="DialogHost.ProgressAsync"/>, a bar or a ring, as
    /// <see cref="ProgressOptions.Indicator"/> takes it (design §13.1, "The status and notification group", "The progress dialog");
    /// <see langword="null"/>, the default, for no look.
    /// </summary>
    public virtual Func<ProgressView, Element>? Progress => null;

    // The presenter with no look: the title, the message and the content in a box that scrolls, and the buttons, in a column (design
    // §13.1, "Size": the title and the buttons stay, and the rest scrolls).
    private sealed class PlainPresenter : DialogPresenter
    {
        public override Element Surface(DialogSurface surface)
        {
            Span<Element> parts = new Element[3];
            int count = 0;
            if (surface.Title is { } title)
            {
                parts[count++] = Primitive.DialogTitle(title);
            }

            if (surface.Message is not null || surface.Content is not null)
            {
                parts[count++] = Scrolled(surface.Message, surface.Content);
            }

            parts[count++] = surface.Buttons;
            return Shrinking(Column(parts[..count]));
        }

        public override Element Button(DialogButtonLook button, Action onClick) => Primitive.Button(button.Label, onClick);

        // The message and the content in a box that scrolls down, under a scroll bar of the defaults, with no look as the rest of this
        // presenter (design §13.1, "The parts that take scroll bars"). While it can scroll, it takes the focus, so that the keys
        // scroll it (design §7, "Keyboard scrolling"); while it cannot, it does not, so that the first focus stays the dialog's ("The
        // first focus").
        private static Element Scrolled(Element? message, Element? content)
        {
            Span<Element> parts = new Element[2];
            int count = 0;
            if (message is { } text)
            {
                parts[count++] = Primitive.DialogDescription(text);
            }

            if (content is { } made)
            {
                parts[count++] = made;
            }

            var state = new ScrollState();
            Element box = Shrinking(ScrollView(Column(parts[..count]), state).ScrollBars());
            _ = Effect.Create(() => box.Focusable(state.MaxOffset.Get().Y > 0));
            return box;
        }

        // A box whose height may go below its content's, inside the surface's column.
        private static Element Shrinking(Element element)
        {
            UiTree tree = element.Tree!;
            tree.SetStyle(element.Node, tree.Nodes.GetRef(element.Node).Layout.Style with { MinHeight = Length.Px(0) });
            return element;
        }
    }
}
