using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Where the toasts of a <see cref="ToastHost"/> show, how they look, and how they move (design §13.1, "The status and notification
/// group", "Toast").
/// </summary>
public sealed record ToastHostOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToastHostOptions";
        }

        var text = RecordText.Begin("ToastHostOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets where the toasts show; <see cref="ToastPlacement.BottomEnd"/> by default.
    /// </summary>
    public ToastPlacement Placement { get; init; } = ToastPlacement.BottomEnd;

    /// <summary>
    /// Gets what lays out and paints the parts a toast made, each time a toast shows: a node of the current tree with no parent,
    /// which holds each part given; <see langword="null"/> puts them in a row with no paint, which a theme replaces.
    /// </summary>
    public Func<ToastParts, Element>? Panel { get; init; }

    /// <summary>
    /// Gets how a toast enters and leaves; <see langword="null"/>, the default, shows and hides it at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }
}
