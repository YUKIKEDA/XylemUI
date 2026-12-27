using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The rows of a schedule's <c>For</c>, numbered so that a row outlives the item it was made for (Issue #2074): an item shown before
/// keeps its row, and one that comes takes the row of one that left, which then only writes what differs. Without it, another week made
/// every box again.
/// </summary>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
internal sealed class ScheduleRows<TKey>
    where TKey : notnull
{
    private readonly Dictionary<int, NodeHandle> _nodes = [];
    private readonly HashSet<int> _kept = [];
    private readonly List<int> _free = [];

    // The row of each key, those now and the ones being made, and the rows in their order.
    private Dictionary<TKey, int> _now = [];
    private Dictionary<TKey, int> _next = [];
    private List<int> _order = [];
    private List<int> _nextOrder = [];
    private int _made;

    /// <summary>
    /// Gets how many rows there are.
    /// </summary>
    public int Count => _now.Count;

    /// <summary>
    /// Returns whether an item has a row.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <returns>Whether it was among those shown last.</returns>
    public bool Has(TKey key) => _now.ContainsKey(key);

    /// <summary>
    /// Returns the row that shows an item.
    /// </summary>
    /// <param name="key">The item's key, one of those shown last.</param>
    /// <returns>The row's number.</returns>
    public int Of(TKey key) => _now[key];

    /// <summary>
    /// Tells the node of a row, which <see cref="Show"/> asks about before the row goes to another item.
    /// </summary>
    /// <param name="key">The key of the item the row was made for.</param>
    /// <param name="node">The row's node.</param>
    public void Made(TKey key, NodeHandle node) => _nodes[_now[key]] = node;

    /// <summary>
    /// Gives every item a row: its own, else the first free one in the order of the rows, else a new one. A row that no item takes is not
    /// kept: its number is not used again.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, in their order, with keys that differ.</param>
    /// <param name="keyOf">Returns an item's key.</param>
    /// <param name="mayTake">Whether a row, whose item left, may go to another; asked with its node, or with none for a row that
    /// told none.</param>
    public void Show<T>(IReadOnlyList<T> items, Func<T, TKey> keyOf, Func<NodeHandle, bool> mayTake)
    {
        _next.Clear();
        _nextOrder.Clear();
        _kept.Clear();
        _free.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            if (_now.TryGetValue(keyOf(items[i]), out int row))
            {
                _ = _kept.Add(row);
            }
        }

        foreach (int row in _order)
        {
            if (!_kept.Contains(row) && mayTake(_nodes.GetValueOrDefault(row)))
            {
                _free.Add(row);
            }
        }

        int taken = 0;
        for (int i = 0; i < items.Count; i++)
        {
            TKey key = keyOf(items[i]);
            if (!_now.TryGetValue(key, out int row))
            {
                row = taken < _free.Count ? _free[taken++] : _made++;
                _ = _kept.Add(row);
            }

            _next.Add(key, row);
            _nextOrder.Add(row);
        }

        foreach (int row in _order)
        {
            if (!_kept.Contains(row))
            {
                _ = _nodes.Remove(row);
            }
        }

        (_now, _next) = (_next, _now);
        (_order, _nextOrder) = (_nextOrder, _order);
    }
}
