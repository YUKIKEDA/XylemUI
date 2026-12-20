using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes an item of a breadcrumb bar sees of it (design §13.1, "The navigation group", "BreadcrumbBar"): the
/// item and whether it is the current one, as signals, which change the look made once.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item at the look's place in the items, written again when another item comes to that place.</param>
/// <param name="IsCurrent">Whether the item is the last of the items, the current page; always false in the "…" button's list.</param>
public readonly record struct BreadcrumbItemLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsCurrent)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BreadcrumbItemLook";
        }

        var text = RecordText.Begin("BreadcrumbItemLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The looks a breadcrumb bar makes around its items (design §13.1, "The navigation group", "BreadcrumbBar"): the content of its "…"
/// button and the separator after each item but the last.
/// </summary>
public sealed record BreadcrumbBarOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BreadcrumbBarOptions";
        }

        var text = RecordText.Begin("BreadcrumbBarOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the function that makes the content of the "…" button, which the bar makes; <see langword="null"/>, the default, for the
    /// text "…".
    /// </summary>
    public Func<Element>? EllipsisIcon { get; init; }

    /// <summary>
    /// Gets the function that makes the separator after the "…" button and after each item but the last, a node that takes no focus
    /// and that assistive technology does not read; <see langword="null"/>, the default, for none.
    /// </summary>
    public Func<Element>? Separator { get; init; }
}
