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

    // The presenter with no look.
    private sealed class PlainPresenter : DialogPresenter
    {
        public override Element Surface(DialogSurface surface)
        {
            Span<Element> parts = new Element[4];
            int count = 0;
            if (surface.Title is { } title)
            {
                parts[count++] = Primitive.DialogTitle(title);
            }

            if (surface.Message is { } message)
            {
                parts[count++] = Primitive.DialogDescription(message);
            }

            if (surface.Content is { } content)
            {
                parts[count++] = content;
            }

            parts[count++] = surface.Buttons;
            return Column(parts[..count]);
        }

        public override Element Button(DialogButtonLook button, Action onClick) => Primitive.Button(button.Label, onClick);
    }
}
