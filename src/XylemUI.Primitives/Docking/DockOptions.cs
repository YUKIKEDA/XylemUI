using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a <see cref="Primitive.Dock"/> asks its app, and what it shows with no document (design §13.1, "ドッキング").
/// </summary>
public sealed record DockOptions
{
    /// <summary>
    /// Gets what is called with a document's ID when the user asks to close it: the app calls <see cref="DockLayout.Close"/> when it
    /// may close, such as after a question about unsaved text. With <see langword="null"/>, the default, the dock closes the document
    /// itself. A tool asks nothing: closing it hides it and keeps its content.
    /// </summary>
    public Action<string>? CloseRequested { get; init; }

    /// <summary>
    /// Gets the ID of the panel whose group fills the dock, over the other groups and the edges; <see langword="null"/> in the signal
    /// for none. The app may write it, and the dock writes it when the user zooms a group or leaves the zoom, when the panel leaves
    /// its group, and when a panel of another group is selected or opened. With no signal the dock keeps one of its own.
    /// </summary>
    public Signal<string?>? Zoomed { get; init; }

    /// <summary>
    /// Gets the content of the documents' area while it holds no panel; <see langword="null"/>, the default, for nothing.
    /// </summary>
    public Func<Element>? Empty { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockOptions";
        }

        var text = RecordText.Begin("DockOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
