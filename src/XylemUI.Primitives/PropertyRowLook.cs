using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The parts of a property grid's row that <see cref="PropertyGridOptions.Row"/> lays out (design §13.1, "PropertyGrid の値"): the
/// grid made and named them, and the function puts each of them in the row once.
/// </summary>
/// <param name="Item">The row's item.</param>
/// <param name="Name">The item's name, which names the editor.</param>
/// <param name="Reset">The "Reset to default" button, hidden while the item has no reset or its value is the default.</param>
/// <param name="Description">The item's description, which describes the editor, hidden while the item has none.</param>
/// <param name="Message">The field's message, or <see langword="null"/> for none.</param>
/// <param name="Editor">The editor the item made.</param>
public readonly record struct PropertyRowLook(
    IReadOnlySignal<PropertyItem> Item,
    Element Name,
    Element Reset,
    Element Description,
    Element? Message,
    Element Editor
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PropertyRowLook";
        }

        var text = RecordText.Begin("PropertyRowLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
