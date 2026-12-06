using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a dialog's button sees of it (<see cref="DialogButtonsOptions.Button"/>): all but its value.
/// </summary>
/// <param name="Label">The button's text.</param>
/// <param name="Kind">What the button does.</param>
/// <param name="IsDefault">Whether Enter presses it.</param>
/// <param name="IsDestructive">Whether it destroys something.</param>
/// <param name="Enabled">Whether it can be pressed; <see langword="null"/> for always. The row disables the element made for it
/// while the signal is false.</param>
public readonly record struct DialogButtonLook(
    string Label,
    DialogButtonKind Kind,
    bool IsDefault,
    bool IsDestructive,
    IReadOnlySignal<bool>? Enabled
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialogButtonLook";
        }

        var text = RecordText.Begin("DialogButtonLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
