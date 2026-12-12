using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The value of a text field before or after an edit: its text and its selection (design §13.1, "文字の入力の組", "編集の通り道"),
/// which a <see cref="TextFormatter"/> receives and returns.
/// </summary>
/// <param name="Text">The text.</param>
/// <param name="Selection">The selection, in UTF-16 code units of <paramref name="Text"/>.</param>
public readonly record struct TextEdit(string Text, TextSelection Selection)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextEdit";
        }

        var text = RecordText.Begin("TextEdit");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Changes an edit of a text field before the field writes it (design §13.1, "文字の入力の組", "編集の通り道"): it receives the value
/// before the edit and the value the edit makes, and returns the value to write. A formatter that keeps the edit returns
/// <paramref name="after"/>; one that refuses it returns <paramref name="before"/>. The field clamps the selection returned to the
/// text's length. The field runs its formatters on the UI thread, in the order of <see cref="TextFieldOptions.Formatters"/>.
/// </summary>
/// <param name="before">The value before the edit.</param>
/// <param name="after">The value the edit makes, as the formatters before this one changed it.</param>
/// <returns>The value to write; its text is not <see langword="null"/>.</returns>
public delegate TextEdit TextFormatter(in TextEdit before, in TextEdit after);
