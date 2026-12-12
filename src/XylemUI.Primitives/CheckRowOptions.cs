using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a row with a check or a switch is to assistive technology (design §13.1, "The list and data group", "Rows with a check or a
/// switch").
/// </summary>
public sealed record CheckRowOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CheckRowOptions";
        }

        var text = RecordText.Begin("CheckRowOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the row is a switch, on or off, as <see cref="Primitive.Switch(Element, Signal{bool}, Action?)"/>
    /// is; <see langword="false"/>, the default, makes it a check box, as
    /// <see cref="Primitive.Checkbox(Element, Signal{bool})"/> is.
    /// </summary>
    public bool IsSwitch { get; init; }
}
