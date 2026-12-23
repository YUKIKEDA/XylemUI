using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which nodes of a cascader can be chosen, how its next column opens, and whether it searches (design §13.1, "選ぶ組の残り",
/// "多段の Select（Cascader）"). The names and the shape, apart from
/// <see cref="ResultRow"/>, are a proposal the owner has still to confirm.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record CascaderOptions<T>
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CascaderOptions";
        }

        var text = RecordText.Begin("CascaderOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether a node with children can be chosen too, as Ant Design's <c>changeOnSelect</c>: a click on it
    /// chooses its path and keeps the list open on its children, and Enter chooses it and closes the list. By default,
    /// <see langword="false"/>, only a node with no children is.
    /// </summary>
    public bool ChooseAnyLevel { get; init; }

    /// <summary>
    /// Gets a value indicating whether the pointer over a node opens its children's column, as Ant Design's <c>expandTrigger</c> of
    /// <c>hover</c>; by default, <see langword="false"/>, a click does.
    /// </summary>
    public bool OpenOnHover { get; init; }

    /// <summary>
    /// Gets the text between the nodes' texts of a path, in the box and in the search's results; <c>" / "</c> by default, as Ant
    /// Design's.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Separator
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Separator));
    } = " / ";

    /// <summary>
    /// Gets a value indicating whether the open list has a search field above its columns; <see langword="false"/> by default.
    /// </summary>
    public bool Search { get; init; }

    /// <summary>
    /// Gets whether a node can be chosen; <see langword="null"/>, the default, lets every node be chosen. A row that cannot is
    /// disabled, the keys pass over it, and a result of the search whose path holds it is disabled.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets what wraps the open list, such as a theme's surface; <see langword="null"/>, the default, for the list alone.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets what makes the look of a result of the search (Issue #1595's decision 15); <see langword="null"/>, the default, shows the
    /// result's text alone.
    /// </summary>
    public Func<CascaderResultLook<T>, Element>? ResultRow { get; init; }
}

/// <summary>
/// What the look of a result of a cascader's search shows (design §13.1, "多段の Select（Cascader）"; Issue #1595's decision 15): the
/// nodes of its path, from a root down, and their texts joined by the separator.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Path">The nodes of the path, from a root down.</param>
/// <param name="Text">The nodes' texts joined by <see cref="CascaderOptions{T}.Separator"/>.</param>
/// <param name="IsSelected">Whether the path is the cascader's value.</param>
/// <param name="IsEnabled">Whether the result can be chosen: every node of its path can be.</param>
public readonly record struct CascaderResultLook<T>(IReadOnlyList<T> Path, string Text, IReadOnlySignal<bool> IsSelected, bool IsEnabled)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CascaderResultLook";
        }

        var text = RecordText.Begin("CascaderResultLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
