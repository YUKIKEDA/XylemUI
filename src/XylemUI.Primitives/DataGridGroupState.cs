using System.Diagnostics.CodeAnalysis;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which groups of a data grid's rows are open (design §13.1, "行のグループの形"): a state for all of them, and the keys of the groups
/// toggled from it. Writing <see cref="AllExpanded"/> or <see cref="AllCollapsed"/> opens or closes every group, also a group whose
/// rows come later.
/// </summary>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
/// <param name="Expanded">Whether a group is open unless its key is toggled.</param>
/// <param name="Toggled">The keys of the groups toggled from <paramref name="Expanded"/>.</param>
public sealed record DataGridGroupState<TGroupKey>(bool Expanded, IReadOnlySet<TGroupKey> Toggled)
    where TGroupKey : notnull
{
    /// <summary>
    /// Gets the state in which every group is open, the default.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1000:Do not declare static members on generic types",
        Justification = "The design names the state's AllExpanded (design §13.1, \"行のグループの形\")."
    )]
    public static DataGridGroupState<TGroupKey> AllExpanded { get; } = new(true, PersistentSet<TGroupKey>.Empty(null));

    /// <summary>
    /// Gets the state in which every group is closed.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1000:Do not declare static members on generic types",
        Justification = "The design names the state's AllCollapsed (design §13.1, \"行のグループの形\")."
    )]
    public static DataGridGroupState<TGroupKey> AllCollapsed { get; } = new(false, PersistentSet<TGroupKey>.Empty(null));

    /// <summary>
    /// Gets whether a group is open.
    /// </summary>
    /// <param name="group">The group's key.</param>
    /// <returns>Whether the group is open.</returns>
    public bool IsExpanded(TGroupKey group) => Expanded != Toggled.Contains(group);

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridGroupState";
        }

        var text = RecordText.Begin("DataGridGroupState");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the state with a group open or closed: its key is toggled when the state differs from <see cref="Expanded"/>.
    /// </summary>
    /// <param name="group">The group's key.</param>
    /// <param name="expanded">Whether the group is to be open.</param>
    /// <returns>The state.</returns>
    internal DataGridGroupState<TGroupKey> With(TGroupKey group, bool expanded)
    {
        if (IsExpanded(group) == expanded)
        {
            return this;
        }

        PersistentSet<TGroupKey> toggled = Toggled as PersistentSet<TGroupKey> ?? PersistentSet<TGroupKey>.Of(Toggled);
        return this with { Toggled = expanded == Expanded ? toggled.Without(group) : toggled.With(group) };
    }
}
