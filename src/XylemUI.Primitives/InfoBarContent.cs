using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What an info bar says and offers (design §13.1, "The status and notification group", "InfoBar"): its title, its message, its
/// severity, its action, and whether it has a close button.
/// </summary>
/// <param name="Title">The title.</param>
public sealed record InfoBarContent(string Title)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InfoBarContent";
        }

        var text = RecordText.Begin("InfoBarContent");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the message after the title; <see langword="null"/> for none.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Gets the severity; <see cref="InfoSeverity.Informational"/> by default.
    /// </summary>
    public InfoSeverity Severity { get; init; }

    /// <summary>
    /// Gets what makes the action, a button, once, when the info bar is made: a node of the current tree with no parent;
    /// <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Action { get; init; }

    /// <summary>
    /// Gets a value indicating whether the info bar has a close button, which closes it; <see langword="true"/> by default, as
    /// WinUI's <c>IsClosable</c>.
    /// </summary>
    public bool IsClosable { get; init; } = true;
}
