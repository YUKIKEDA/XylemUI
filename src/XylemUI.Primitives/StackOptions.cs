using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a stack changes the child it shows (design §13.1, "The container group").
/// </summary>
public sealed record StackOptions
{
    /// <summary>
    /// Gets how the child shown leaves and the next one enters, as a <see cref="Elements.Show"/> with a motion does: the child shown
    /// leaves first, and the next one enters after it; <see langword="null"/>, the default, changes them at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "StackOptions";
        }

        var text = RecordText.Begin("StackOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
