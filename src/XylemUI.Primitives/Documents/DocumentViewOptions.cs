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

    /// <summary>
    /// Gets what a click on a link calls, with the link's address as the document has it; <see langword="null"/> to open only the
    /// addresses of http, https, and mailto with the window's launcher (<see cref="Launcher.Current"/>), and none of the other kinds,
    /// since a document comes from outside the app.
    /// </summary>
    public Action<string>? LinkClicked { get; init; }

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
