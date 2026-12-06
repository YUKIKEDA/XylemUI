using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text of the button of <see cref="DialogHost.MessageAsync"/>.
/// </summary>
public sealed record MessageOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MessageOptions";
        }

        var text = RecordText.Begin("MessageOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text of the button that closes the message; <see langword="null"/> for the primitives' "OK" in the window's locale.
    /// </summary>
    public string? CloseLabel { get; init; }
}
