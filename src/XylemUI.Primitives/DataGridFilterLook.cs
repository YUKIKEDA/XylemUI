using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that lays out the panel of a data grid's column filter sees of it (design §13.1, "絞り込みの形"): the search's
/// text and its field's settings, the "(Select All)" check box and the list the grid made, and the OK and Cancel buttons to make.
/// The element the function returns is the flyout's content: it holds the search field it makes from <see cref="Query"/> first, so
/// that the field takes the focus when the panel opens, then <see cref="SelectAll"/> and <see cref="List"/>, then the buttons it
/// makes from <see cref="Buttons"/> with <see cref="Primitive.DialogButtons{T}"/>, whose press calls <see cref="Choose"/> (true for OK).
/// </summary>
/// <param name="Query">The search's text, written both ways: while it has text, the list shows the values whose text contains it in
/// either case, all checked.</param>
/// <param name="Search">The settings of the search field: its placeholder and what Enter does. They hold no name, so the function
/// names the field it makes with <see cref="PrimitiveStrings.FilterSearchHint"/>, as the grid's own panel and Fluent's do.</param>
/// <param name="SelectAll">The "(Select All)" check box and its words, which check or uncheck every value the list shows.</param>
/// <param name="List">The list of the values, one check for each, which scrolls.</param>
/// <param name="Buttons">The OK button, the default one, which is disabled while no value the list shows is checked, and Cancel.</param>
/// <param name="Choose">What a press of a button calls with its value: true applies the checks, false leaves the filter.</param>
public readonly record struct DataGridFilterLook(
    Signal<string> Query,
    TextFieldOptions Search,
    Element SelectAll,
    Element List,
    IReadOnlyList<DialogButton<bool>> Buttons,
    Action<bool> Choose
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridFilterLook";
        }

        var text = RecordText.Begin("DataGridFilterLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
