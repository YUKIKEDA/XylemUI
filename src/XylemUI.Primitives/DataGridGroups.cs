using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a data grid puts its rows in groups (design §13.1, "行のグループの形"): the key of a row's group, the text and the content of
/// a group's header, which groups are open, and whether a header stays at the top while its rows scroll. The grid shows the groups in
/// the order their first rows come in the grid's sorted and filtered rows, each header before its group's rows.
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
/// <param name="Key">Gives the key of a row's group.</param>
public sealed record DataGridGroups<T, TGroupKey>(Func<T, TGroupKey> Key)
    where TGroupKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridGroups";
        }

        var text = RecordText.Begin("DataGridGroups");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text of a group's header, which is also its name for assistive technology; with <see langword="null"/>, the default,
    /// the key's <see cref="object.ToString"/>.
    /// </summary>
    public Func<TGroupKey, string>? Text { get; init; }

    /// <summary>
    /// Gets the function that makes the content of a group's header from what it shows; with <see langword="null"/>, the default,
    /// the grid's header. The grid draws the header's band and its open and closed mark around the content.
    /// </summary>
    public Func<DataGridGroupLook<TGroupKey>, Element>? Header { get; init; }

    /// <summary>
    /// Gets the signal of which groups are open, which the app reads and writes and the headers' keys write; with
    /// <see langword="null"/>, the default, the grid keeps its own, with every group open. To open or close every group, the app
    /// writes <see cref="DataGridGroupState{TGroupKey}.AllExpanded"/> or <see cref="DataGridGroupState{TGroupKey}.AllCollapsed"/>.
    /// </summary>
    public Signal<DataGridGroupState<TGroupKey>>? State { get; init; }

    /// <summary>
    /// Gets a value indicating whether a group's header stays at the top of the grid's rows while its rows scroll under it, as a
    /// list box's group headers do (<see cref="ListBoxOptions{T, TKey}.StickyGroupHeaders"/>). The default is <see langword="true"/>.
    /// </summary>
    public bool StickyHeaders { get; init; } = true;
}
