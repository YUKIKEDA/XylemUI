using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a page stack changes the page it shows, and the back button outside its pages it is joined to (design §13.1, "The page
/// stack", questions 11 and 15): the motion of a <see cref="StackOptions"/>, one to go on and one to go back.
/// </summary>
public sealed record PageStackOptions
{
    /// <summary>
    /// Gets the link that joins the stack to a <see cref="Primitive.BackButton"/> outside its pages, which the stack holds while it
    /// lives; <see langword="null"/>, the default, joins it to the back buttons in its pages only.
    /// </summary>
    public PageStackLink? Link { get; init; }

    /// <summary>
    /// Gets how the page shown leaves and a new last page, one the list did not have, enters, as <see cref="StackOptions.Motion"/>
    /// does; <see langword="null"/>, the default, changes them at once.
    /// </summary>
    public ShowMotion? PushMotion { get; init; }

    /// <summary>
    /// Gets how the page below enters when the last page is taken off, as <see cref="StackOptions.Motion"/> does: the pages taken off
    /// are gone at once, so the page below only enters; <see langword="null"/>, the default, shows it at once. A page that only moves
    /// to the end of the list, with the last page still in it, shows at once whatever the motions.
    /// </summary>
    public ShowMotion? PopMotion { get; init; }

    /// <summary>
    /// Gets how long the page below waits, wholly out, before it enters with <see cref="PopMotion"/> when the last page is taken off:
    /// the time the page taken off would take to leave, which it does not, as it is gone at once (design §13.1, "The page stack",
    /// "Fluent's look and motion"; WinUI's page transition waits so). <see cref="TimeSpan.Zero"/>, the default, enters at once. It
    /// has no effect without a <see cref="PopMotion"/>, or when the OS asks for less motion.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below zero.</exception>
    public TimeSpan PopDelay
    {
        get;
        init =>
            field = value >= TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(PopDelay), value, "The wait is not below zero.");
    }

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
