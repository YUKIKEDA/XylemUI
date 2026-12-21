using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The look of an editable label's button, the settings of its field, and whether it is being edited (design §13.1, "文字の入力の組",
/// "その場で編集できるラベル").
/// </summary>
public sealed record EditableLabelOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "EditableLabelOptions";
        }

        var text = RecordText.Begin("EditableLabelOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the look of the button that shows the text while the label is not being edited: it takes the button and returns what
    /// shows it; <see langword="null"/>, the default, shows the button as it is.
    /// </summary>
    public Func<Element, Element>? Button { get; init; }

    /// <summary>
    /// Gets the settings of the field of one line that edits the text, such as its formatters, its most length, and its
    /// placeholder; <see langword="null"/>, the default, for a field with none. Its <see cref="TextFieldOptions.OnSubmit"/> runs
    /// with the text after Enter wrote it. A field of many lines is refused.
    /// </summary>
    public TextFieldOptions? Field { get; init; }

    /// <summary>
    /// Gets whether the label is being edited, written both ways: the app starts the editing by writing true, and writing false ends
    /// it without writing the text, as Esc does; <see langword="null"/>, the default, for the label's own.
    /// </summary>
    public Signal<bool>? IsEditing { get; init; }
}
