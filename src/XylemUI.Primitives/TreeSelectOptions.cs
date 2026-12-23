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
    private readonly float _maxDropDownHeight = 360;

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
    /// Gets the most height of the open tree, in logical pixels, past which it scrolls; 360 by default. A theme gives its own
    /// height to a tree select whose app gives none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The height is not positive, or is not a number.</exception>
    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        init => (_maxDropDownHeight, HasMaxDropDownHeight) = (Positive(value), true);
    }

    /// <summary>
    /// Gets a value indicating whether the app gave <see cref="MaxDropDownHeight"/>, as <c>SelectOptions</c> tells it to a theme
    /// (design §13.1, "Fluent の Select", "一覧の高さ").
    /// </summary>
    internal bool HasMaxDropDownHeight { get; private init; }

    /// <summary>
    /// Gets where the tree opens against the box: below it, which a theme moves off the box.
    /// </summary>
    internal PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets what a theme runs to give the box its look, as a select's (<see cref="SelectDress"/>, with no placeholder);
    /// <see langword="null"/> for none.
    /// </summary>
    internal SelectDress? Dress { get; init; }

    /// <summary>
    /// Gets what makes the part of the box after the value, the tags, and the search, a theme's chevron; read only with
    /// <see cref="Dress"/>.
    /// </summary>
    internal Func<Element>? Trailing { get; init; }

    /// <summary>
    /// Gets what a theme runs on the open tree after the select gave it its least width and most height, to give it its own; the
    /// open tree's scroll bars are <see cref="ScrollBars"/>.
    /// </summary>
    internal Action<Element>? TreeDress { get; init; }

    /// <summary>
    /// Gets the open tree's scroll bars; <see langword="null"/> for the tree's own default.
    /// </summary>
    internal ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets what a theme runs on each row of a tree select of many's box: the row of the tags, and the row that holds it, the count of
    /// the rest, and the search.
    /// </summary>
    internal Action<Element>? ChipsDress { get; init; }

    /// <summary>
    /// Gets what makes a tag of a tree select of many from its node, the look the app's tag function made, and the button that
    /// unchecks the node, which is <c>default</c> for a node that cannot be chosen; <see langword="null"/> shows the app's look alone.
    /// </summary>
    internal Func<T, Element, Element, Element>? Chip { get; init; }

    /// <summary>
    /// Gets what makes the content of a tag's button that unchecks its node; read only with <see cref="Chip"/>.
    /// </summary>
    internal Func<Element>? RemoveContent { get; init; }

    /// <summary>
    /// Gets what a theme makes of the text of the count of the rest of the tags; <see langword="null"/> shows the text.
    /// </summary>
    internal Func<Element, Element>? Rest { get; init; }

    /// <summary>
    /// Gets what a theme runs on the text the open list shows while the search keeps no node.
    /// </summary>
    internal Action<Element>? EmptyDress { get; init; }

    // The most height, when it is a positive, finite number.
    private static float Positive(float value) =>
        value > 0 && !float.IsPositiveInfinity(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "The most height of a tree select's tree is a positive, finite number of pixels."
            );
}
