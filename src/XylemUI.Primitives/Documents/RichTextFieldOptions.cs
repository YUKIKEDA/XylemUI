using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a field that edits a document does beyond holding it (design §13.1, "書式のある文字を編集する欄").
/// </summary>
public sealed record RichTextFieldOptions
{
    /// <summary>
    /// Gets what Enter and Control+Enter call, as a chat's field sends its message (design §13.1, "チャットの送信");
    /// <see langword="null"/> for an Enter that always splits the block. The input method's commit does not call it, nor a line break
    /// it commits alone, and Shift+Enter breaks the line in the block either way.
    /// </summary>
    public Action? OnSubmit { get; init; }

    /// <summary>
    /// Gets a value indicating whether only Control+Enter (Command+Enter on macOS) calls <see cref="OnSubmit"/>, and Enter splits
    /// the block, as a field for longer messages has it (design §13.1, "チャットの送信").
    /// </summary>
    public bool SubmitWithModifier { get; init; }

    /// <summary>
    /// Gets the text shown while the document is one empty paragraph and nothing is being composed, at half the opacity, which
    /// assistive technology reads as the field's placeholder; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets a value indicating whether the document can be read and selected, and not changed; such a field shows no caret.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RichTextFieldOptions";
        }

        var text = RecordText.Begin("RichTextFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
