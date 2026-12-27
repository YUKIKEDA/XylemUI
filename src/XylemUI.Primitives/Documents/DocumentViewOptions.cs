using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How <see cref="Primitive.DocumentView(Document, DocumentViewOptions?)"/> draws a document (design §13.1, "文書の表示").
/// </summary>
public sealed record DocumentViewOptions
{
    /// <summary>
    /// Gets the look of the blocks; <see langword="null"/> for <see cref="DocumentLook.Plain"/>, which has no look of its own.
    /// </summary>
    public DocumentLook? Look { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DocumentViewOptions";
        }

        var text = RecordText.Begin("DocumentViewOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
