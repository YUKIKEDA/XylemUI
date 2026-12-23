using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which checked nodes a tree select shows, whether it searches, which nodes can be chosen, and its list's look and height (design
/// §13.1, "選ぶ組の残り", "ツリーから選ぶ Select").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
public sealed record TreeSelectOptions<T, TKey>
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TreeSelectOptions";
        }

        var text = RecordText.Begin("TreeSelectOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets which of the checked nodes a tree select that chooses many shows in its box; <see cref="TreeSelectShown.Children"/> by
    /// default (Issue #1595's question 9).
    /// </summary>
    public TreeSelectShown Shown { get; init; }

    /// <summary>
    /// Gets a value indicating whether the box takes the text of a search, in itself: after the tags in a tree select that chooses
    /// many (Issue #1595's decision 14); <see langword="null"/>, the default, for a search in a tree select that chooses many and none
    /// in one that chooses one (Ant Design's <c>showSearch</c>).
    /// </summary>
    public bool? Search { get; init; }

    /// <summary>
    /// Gets what the box of a tree select that chooses one shows of the value's node; <see langword="null"/>, the default, shows its
    /// text (Issue #1595's decision 13; Ant Design's Select's <c>labelRender</c>, <c>select/index.en-US.md</c> line 132, which its TreeSelect
    /// does not have).
    /// </summary>
    public Func<T, Element>? Label { get; init; }

    /// <summary>
    /// Gets the most tags a tree select that chooses many shows in its box, past which it shows the count of the rest;
    /// <see langword="null"/>, the default, for every tag.
    /// </summary>
    public int? MaxTags { get; init; }

    /// <summary>
    /// Gets whether a node can be chosen; <see langword="null"/>, the default, lets every node be chosen.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets the look of the open list: given the list, it returns a node that holds it; <see langword="null"/>, the default, shows
    /// the list with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets the most height of the open tree, in logical pixels, past which it scrolls; 360 by default.
    /// </summary>
    public float MaxDropDownHeight { get; init; } = 360;
}
