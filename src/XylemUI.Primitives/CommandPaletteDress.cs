namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a command palette beyond what an app can give it (design §13.1, "The command palette", question 13-10): the look
/// of the field and of the palette's own parts, and the options of its dialog.
/// </summary>
internal sealed class CommandPaletteDress
{
    /// <summary>
    /// Gets the look of the field (<see cref="TextFieldOptions.Dress"/>); <see langword="null"/> for none.
    /// </summary>
    public TextFieldDress? Field { get; init; }

    /// <summary>
    /// Gets what makes the frame before the field's text (<see cref="TextFieldOptions.Leading"/>); <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Leading { get; init; }

    /// <summary>
    /// Gets what makes the node between the field and the list; <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Separator { get; init; }

    /// <summary>
    /// Gets the look of the text that nothing matches: it takes the text and returns the node shown in place of the list;
    /// <see langword="null"/> for the text alone.
    /// </summary>
    public Func<Element, Element>? Empty { get; init; }

    /// <summary>
    /// Gets the list's scroll bars; <see langword="null"/> for the defaults.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets what fills in the dialog's options each time it opens, for a backdrop of the theme at that time; <see langword="null"/> to
    /// leave them.
    /// </summary>
    public Func<DialogOptions, DialogOptions>? Dialog { get; init; }
}
