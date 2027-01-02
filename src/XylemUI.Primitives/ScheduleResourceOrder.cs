namespace XylemUI.Primitives;

/// <summary>
/// The order a schedule puts its resources in, and whose each appointment is, for the rows of the timeline and for the columns side by
/// side (design §13.1, "予定表のタイムライン", "行と左の欄").
/// </summary>
internal static class ScheduleResourceOrder
{
    /// <summary>
    /// Returns the resources in no group, and after them the groups in the order they first come in.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <returns>The indexes of those in no group, and each group's name with the indexes of its members.</returns>
    public static (List<int> Alone, List<(string Name, List<int> Members)> Groups) Of(IReadOnlyList<ScheduleResource> resources)
    {
        var alone = new List<int>();
        var groups = new List<(string Name, List<int> Members)>();
        var found = new Dictionary<string, List<int>>();
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources[i].Group is not { } name)
            {
                alone.Add(i);
                continue;
            }

            if (!found.TryGetValue(name, out List<int>? members))
            {
                members = [];
                found.Add(name, members);
                groups.Add((name, members));
            }

            members.Add(i);
        }

        return (alone, groups);
    }

    /// <summary>
    /// Returns the items of each resource.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="keysOf">Returns the keys of the resources an item names.</param>
    /// <param name="resources">The resources.</param>
    /// <param name="unassigned">The indexes of the items that name none of the resources.</param>
    /// <returns>The indexes of each resource's items, in their order.</returns>
    /// <exception cref="ArgumentException">Two resources have one key.</exception>
    public static List<int>[] Give<T>(
        List<T> items,
        Func<T, IReadOnlyList<string>> keysOf,
        IReadOnlyList<ScheduleResource> resources,
        out List<int> unassigned
    )
    {
        var places = new Dictionary<string, int>(resources.Count);
        var given = new List<int>[resources.Count];
        for (int i = 0; i < given.Length; i++)
        {
            given[i] = [];
            if (!places.TryAdd(resources[i].Key, i))
            {
                throw new ArgumentException($"Two resources of a schedule have the key {resources[i].Key}.");
            }
        }

        unassigned = [];
        for (int i = 0; i < items.Count; i++)
        {
            bool found = false;

            // By the index: an enumerator of the list would be an object for each item.
            IReadOnlyList<string> keys = keysOf(items[i]);
            for (int at = 0; at < keys.Count; at++)
            {
                // A key named twice gives the item to the resource once: it is the last one there then.
                if (places.TryGetValue(keys[at], out int place))
                {
                    found = true;
                    if (given[place].Count == 0 || given[place][^1] != i)
                    {
                        given[place].Add(i);
                    }
                }
            }

            if (!found)
            {
                unassigned.Add(i);
            }
        }

        return given;
    }
}
