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

    /// <summary>
    /// Gets a value indicating whether a touch's or a pen's drag across the content moves to the page next to the one shown (design
    /// §13.1, "The content's touch swipe"): the next page shows at the drag's start and follows the finger with the page shown, and
    /// the release moves on when it passed half the width or flings that way, else goes back. The mouse does not swipe.
    /// <see langword="false"/>, the default, does not swipe: a page that draws by touch without taking the pointer would change the
    /// page unknown to the app.
    /// </summary>
    public bool Swipe { get; init; }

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
