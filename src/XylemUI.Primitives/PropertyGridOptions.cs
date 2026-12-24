using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Whether a property grid has its search field, and the looks a theme gives its parts (design §13.1, "The list and data group",
/// "PropertyGrid", "PropertyGrid の値").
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
    /// Gets what lays out an item's row from the parts the grid made of it, which keep the names the grid gave them (the name names
    /// the editor, and the description describes it); <see langword="null"/>, the default, puts the name and the button in a row,
    /// the description and the message below them, and the editor at the end.
    /// </summary>
    public Func<PropertyRowLook, Element>? Row { get; init; }

    /// <summary>
    /// Gets what gives an item's "Reset to default" button its look: it takes the button the grid made, named, with its tooltip and
    /// what a click does, whose content is an empty box, and returns it with its size, its content, its looks of the states, and
    /// its focus ring, once for each button. <see langword="null"/>, the default, keeps the button as the grid made it.
    /// </summary>
    public Func<Element, Element>? ResetButton { get; init; }

    /// <summary>
    /// Gets what makes a category's header from the category, which the list holds as a group's header and which names the group;
    /// <see langword="null"/>, the default, makes the category's text.
    /// </summary>
    public Func<string, Element>? CategoryHeader { get; init; }

    /// <summary>
    /// Gets what makes the search field from the text typed and the options the grid names it with, which the function passes on;
    /// <see langword="null"/>, the default, makes <see cref="Primitive.SearchField"/>.
    /// </summary>
    public Func<Signal<string>, SearchFieldOptions, Element>? SearchField { get; init; }

    /// <summary>
    /// Gets what holds the text shown while nothing matches, the "No results found" the grid makes and assistive technology reads;
    /// the grid shows and hides what it returns. <see langword="null"/>, the default, shows the text alone.
    /// </summary>
    public Func<Element, Element>? NoResults { get; init; }

    /// <summary>
    /// Gets when the list's scroll bars show and what draws them, as <see cref="ListBoxOptions{T, TKey}.ScrollBars"/> does;
    /// <see langword="null"/> for the defaults, which follow the OS and draw nothing.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets the signal of the text typed in the search field, for the tests that write a query without the field's own text: a signal
    /// of the grid's own when <see langword="null"/>.
    /// </summary>
    internal Signal<string>? Query { get; init; }
}
