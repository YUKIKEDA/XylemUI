using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One item of a property grid (design §13.1, "The list and data group", "PropertyGrid"): its name, the category whose header it is
/// under, and what makes its editor, which the app writes out instead of a type's properties read by reflection.
/// </summary>
/// <param name="Name">The name, which names the editor to assistive technology.</param>
/// <param name="Category">The category, whose header the item is under; the items of one category are next to each other.</param>
/// <param name="Editor">Makes the editor, once for each row the grid makes of the item.</param>
public sealed record PropertyItem(string Name, string Category, Func<Element> Editor)
{
    /// <summary>
    /// Gets the name, which names the editor to assistive technology (its labelled-by) and which the search compares.
    /// </summary>
    public string Name { get; init; } = Name ?? throw new ArgumentNullException(nameof(Name));

    /// <summary>
    /// Gets the category, whose header the item is under, and which the search compares.
    /// </summary>
    public string Category { get; init; } = Category ?? throw new ArgumentNullException(nameof(Category));

    /// <summary>
    /// Gets what makes the editor, in the scope of the item's row, once for each row the grid makes of the item.
    /// </summary>
    public Func<Element> Editor { get; init; } = Editor ?? throw new ArgumentNullException(nameof(Editor));

    /// <summary>
    /// Gets the description, which describes the editor to assistive technology (its described-by) and which the search compares;
    /// <see langword="null"/> for none.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets what puts the value back to its default, which the item's "Reset to default" button runs (design §13.1, round 2's question
    /// 13); <see langword="null"/>, the default, for an item with no such button.
    /// </summary>
    public Action? Reset { get; init; }

    /// <summary>
    /// Gets whether the value is the default, while which the item shows no "Reset to default" button, to the eye or to assistive
    /// technology (design §13.1, round 3's question 18); <see langword="null"/>, the default, shows the button whenever
    /// <see cref="Reset"/> is given.
    /// </summary>
    public IReadOnlySignal<bool>? IsDefault { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PropertyItem";
        }

        var text = RecordText.Begin("PropertyItem");
        return RecordText.End(text, PrintMembers(text));
    }
}
