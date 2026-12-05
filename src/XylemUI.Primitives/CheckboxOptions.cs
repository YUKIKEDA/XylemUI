using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a check box of three states turns (design §13.1, "The selection group", "Checkbox").
/// </summary>
public sealed record CheckboxOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CheckboxOptions";
        }

        var text = RecordText.Begin("CheckboxOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the user turns the value through mixed: unchecked, checked, mixed, and unchecked again. Without
    /// it, the user turns the value between unchecked and checked, a press from a mixed value the app wrote checks it, and the plus,
    /// equals, and minus keys check and uncheck it. <see langword="false"/> by default.
    /// </summary>
    public bool ThreeState { get; init; }
}
