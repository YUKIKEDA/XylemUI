using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Whether a property grid has its search field (design §13.1, "The list and data group", "PropertyGrid").
/// </summary>
public sealed record PropertyGridOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PropertyGridOptions";
        }

        var text = RecordText.Begin("PropertyGridOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the grid has a search field above its items (design §13.1, round 2's question 13), which hides
    /// the items that do not match what is typed; <see langword="true"/> by default.
    /// </summary>
    public bool Search { get; init; } = true;

    /// <summary>
    /// Gets the signal of the text typed in the search field, for the tests that write a query without the field's own text: a signal
    /// of the grid's own when <see langword="null"/>.
    /// </summary>
    internal Signal<string>? Query { get; init; }
}
