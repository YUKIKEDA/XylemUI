using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A button of a dialog's row (design §13.1, "The dialog and flyout group", "API"): its text, the value it chooses, and its kind.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="Label">The button's text.</param>
/// <param name="Value">The value a press chooses.</param>
/// <param name="Kind">What the button does; <see cref="DialogButtonKind.Affirmative"/> by default.</param>
public readonly record struct DialogButton<T>(string Label, T Value, DialogButtonKind Kind = DialogButtonKind.Affirmative)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialogButton";
        }

        var text = RecordText.Begin("DialogButton");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether Enter presses the button where the focused node does not take Enter itself (design §13.1,
    /// "Keys"); one button of a row at most.
    /// </summary>
    public bool IsDefault { get; init; }

    /// <summary>
    /// Gets a value indicating whether the button destroys something: the first focus goes to the least harmful button instead
    /// (design §13.1, "The first focus"), and a theme paints it apart.
    /// </summary>
    public bool IsDestructive { get; init; }

    /// <summary>
    /// Gets whether the button can be pressed; <see langword="null"/> for always.
    /// </summary>
    public IReadOnlySignal<bool>? Enabled { get; init; }
}
