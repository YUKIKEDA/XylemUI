using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a page stack changes the page it shows (design §13.1, "The page stack", question 11): the motion of a
/// <see cref="StackOptions"/>, one to go on and one to go back.
/// </summary>
public sealed record PageStackOptions
{
    /// <summary>
    /// Gets how the page shown leaves and a new last page enters, as <see cref="StackOptions.Motion"/> does;
    /// <see langword="null"/>, the default, changes them at once.
    /// </summary>
    public ShowMotion? PushMotion { get; init; }

    /// <summary>
    /// Gets how the page below enters when the pages above it are taken off, as <see cref="StackOptions.Motion"/> does: the pages
    /// taken off are gone at once, so the page below only enters; <see langword="null"/>, the default, shows it at once.
    /// </summary>
    public ShowMotion? PopMotion { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PageStackOptions";
        }

        var text = RecordText.Begin("PageStackOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
