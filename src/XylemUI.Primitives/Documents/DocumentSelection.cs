using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A selection in a <see cref="Document"/> (design §13.1, "文書を変える口"): from <see cref="Anchor"/>, the end that stays where the
/// selection began, to <see cref="Focus"/>, the end that moves. When the two are equal, it is a caret.
/// </summary>
/// <param name="Anchor">The end that stays where the selection began.</param>
/// <param name="Focus">The end that moves, where the caret is.</param>
public readonly record struct DocumentSelection(DocumentPosition Anchor, DocumentPosition Focus)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DocumentSelection";
        }

        var text = RecordText.Begin("DocumentSelection");
        return RecordText.End(text, PrintMembers(text));
    }
}
