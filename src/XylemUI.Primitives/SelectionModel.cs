namespace XylemUI.Primitives;

/// <summary>
/// How many items a list's selection holds and how a press changes it (design §13.1, "The list and data group", "The selection
/// model").
/// </summary>
public enum SelectionMode : byte
{
    /// <summary>
    /// One item at most: selecting one replaces the one selected.
    /// </summary>
    Single,

    /// <summary>
    /// Any number of items: each press toggles the item pressed.
    /// </summary>
    Multiple,

    /// <summary>
    /// Any number of items: a press replaces the selection with the item pressed, with Control toggles it, and with Shift selects the
    /// range from the anchor.
    /// </summary>
    Extended,

    /// <summary>
    /// No item is selected: the list's rows are only invoked.
    /// </summary>
    None,
}

/// <summary>
/// The selection of a list, which the app keeps and the list reads and writes (design §13.1, "The selection model"): the keys of the
/// items selected, and the anchor of a range. It holds either the keys selected or, after <see cref="SelectAll"/>, the keys left
/// out of all, so that selecting all of any number of items is one step and allocates nothing. A change is told by one version
/// signal: <see cref="IsSelected"/> and <see cref="Count"/> read it, so that a computation that read them runs again. Call it on the
/// UI thread (design §2.12).
/// </summary>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
public sealed class SelectionModel<TKey>
    where TKey : notnull
{
    private readonly Signal<int> _version = Signal.Create(0);

    // The keys selected, or, while _all is set, the keys left out of all the items.
    private readonly HashSet<TKey> _keys = [];
    private bool _all;
    private TKey _anchor = default!;
    private bool _hasAnchor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SelectionModel{TKey}"/> class.
    /// </summary>
    /// <param name="mode">How many items the selection holds; the list that shows it reads it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a mode.</exception>
    public SelectionModel(SelectionMode mode = SelectionMode.Single)
    {
        if (mode > SelectionMode.None)
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The mode is one of SelectionMode's.");
        }

        Mode = mode;
    }

    /// <summary>
    /// Gets how many items the selection holds.
    /// </summary>
    public SelectionMode Mode { get; }

    /// <summary>
    /// Gets the number of the items selected. After <see cref="SelectAll"/>, it is the number of the items of the list the selection
    /// belongs to, less the keys left out; with no such list, the keys left out are not counted against any items, and it is 0.
    /// </summary>
    public int Count
    {
        get
        {
            _ = _version.Get();
            return PeekCount;
        }
    }

    /// <summary>
    /// Gets or sets the number of the items of the list the selection belongs to, which <see cref="Count"/> reads after
    /// <see cref="SelectAll"/>. A list that becomes empty ends the selection of all, so that the items added later are not selected
    /// (design §13.1, "Keys that are gone", Issue #1182).
    /// </summary>
    internal int ItemCount
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                if (_all)
                {
                    if (value == 0)
                    {
                        ClearKeys();
                    }

                    Changed();
                }
            }
        }
    }

    /// <summary>
    /// Gets the number of the items selected, as <see cref="Count"/> does, without reading the version signal.
    /// </summary>
    internal int PeekCount => _all ? Math.Max(0, ItemCount - _keys.Count) : _keys.Count;

    /// <summary>
    /// Returns whether an item is selected, as <see cref="IsSelected"/> does, without reading the version signal.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <returns>Whether it is selected.</returns>
    internal bool PeekSelected(TKey key) => _all != _keys.Contains(key);

    /// <summary>
    /// Gets a value indicating whether the selection holds the keys left out of all the items (after <see cref="SelectAll"/>), and not
    /// the keys selected.
    /// </summary>
    internal bool HoldsLeftOut => _all;

    /// <summary>
    /// Gets the keys the selection holds: the keys selected, or the keys left out while <see cref="HoldsLeftOut"/> is set. The caller
    /// reads them and changes nothing.
    /// </summary>
    internal HashSet<TKey> HeldKeys => _keys;

    /// <summary>
    /// Returns whether an item is selected. It reads the version signal.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <returns>Whether it is selected.</returns>
    public bool IsSelected(TKey key)
    {
        CheckKey(key);
        _ = _version.Get();
        return _all != _keys.Contains(key);
    }

    /// <summary>
    /// Returns the keys of the items selected, in the order of the items given. It reads the version signal.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, in their order: those of the list now.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <returns>The keys.</returns>
    public IEnumerable<TKey> SelectedKeys<T>(IReadOnlyList<T> items, Func<T, TKey> key)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        _ = _version.Get();
        return Enumerate(items, key);
    }

    /// <summary>
    /// Gets the anchor of a range: the key of the item selected or toggled last by itself.
    /// </summary>
    /// <param name="anchor">The anchor's key, when there is one.</param>
    /// <returns>Whether there is an anchor.</returns>
    public bool TryGetAnchor(out TKey anchor)
    {
        anchor = _anchor;
        return _hasAnchor;
    }

    /// <summary>
    /// Selects an item and makes it the anchor; in <see cref="SelectionMode.Single"/>, the item replaces the one selected.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <exception cref="InvalidOperationException">The mode is <see cref="SelectionMode.None"/>.</exception>
    public void Select(TKey key)
    {
        CheckKey(key);
        RequireSelects();
        if (Mode == SelectionMode.Single)
        {
            ClearKeys();
        }

        _ = _all ? _keys.Remove(key) : _keys.Add(key);
        SetAnchor(key);
        Changed();
    }

    /// <summary>
    /// Takes an item out of the selection, and makes it the anchor.
    /// </summary>
    /// <param name="key">The item's key.</param>
    public void Deselect(TKey key)
    {
        CheckKey(key);
        _ = _all ? _keys.Add(key) : _keys.Remove(key);
        SetAnchor(key);
        Changed();
    }

    /// <summary>
    /// Selects an item that is not selected, takes out one that is, and makes it the anchor.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <exception cref="InvalidOperationException">The mode is <see cref="SelectionMode.None"/>.</exception>
    public void Toggle(TKey key)
    {
        CheckKey(key);
        if (_all != _keys.Contains(key))
        {
            Deselect(key);
        }
        else
        {
            Select(key);
        }
    }

    /// <summary>
    /// Adds the items of a range of indices to the selection, both ends included, in either order; the anchor stays. In
    /// <see cref="SelectionMode.Single"/>, the item at <paramref name="end"/> replaces the one selected.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, in their order: those of the list now.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="start">The index of one end.</param>
    /// <param name="end">The index of the other end.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not an index of the items.</exception>
    /// <exception cref="InvalidOperationException">The mode is <see cref="SelectionMode.None"/>.</exception>
    public void SelectRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end)
    {
        CheckRange(items, key, start, end);
        RequireSelects();
        if (Mode == SelectionMode.Single)
        {
            ClearKeys();
            AddKey(key(items[end]));
        }
        else
        {
            AddRange(items, key, start, end);
        }

        Changed();
    }

    /// <summary>
    /// Takes the items of a range of indices out of the selection, both ends included, in either order; the anchor stays.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, in their order: those of the list now.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="start">The index of one end.</param>
    /// <param name="end">The index of the other end.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not an index of the items.</exception>
    public void DeselectRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end)
    {
        CheckRange(items, key, start, end);
        for (int i = Math.Min(start, end); i <= Math.Max(start, end); i++)
        {
            TKey k = key(items[i]);
            _ = _all ? _keys.Add(k) : _keys.Remove(k);
        }

        Changed();
    }

    /// <summary>
    /// Selects all the items: the selection holds then the keys left out of all, none at first, so that it takes one step whatever the
    /// number of items. An item added to the list later is selected too, until the list becomes empty, which ends it. The anchor
    /// stays.
    /// </summary>
    /// <exception cref="InvalidOperationException">The mode is <see cref="SelectionMode.Single"/> or
    /// <see cref="SelectionMode.None"/>.</exception>
    public void SelectAll()
    {
        if (Mode is SelectionMode.Single or SelectionMode.None)
        {
            throw new InvalidOperationException($"A selection of the mode {Mode} does not select all the items.");
        }

        _keys.Clear();
        _all = true;
        Changed();
    }

    /// <summary>
    /// Takes every item out of the selection and forgets the anchor.
    /// </summary>
    public void Clear()
    {
        ClearKeys();
        _hasAnchor = false;
        _anchor = default!;
        Changed();
    }

    /// <summary>
    /// Replaces the selection with the items of a range of indices, both ends included, in either order; the anchor stays. The
    /// extended list's Shift+arrow and Shift+press.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="start">The index of one end.</param>
    /// <param name="end">The index of the other end.</param>
    internal void ReplaceWithRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end)
    {
        ClearKeys();
        AddRange(items, key, start, end);
        Changed();
    }

    /// <summary>
    /// Replaces the selection with one item and makes it the anchor.
    /// </summary>
    /// <param name="key">The item's key.</param>
    internal void ReplaceWith(TKey key)
    {
        ClearKeys();
        _ = _keys.Add(key);
        SetAnchor(key);
        Changed();
    }

    /// <summary>
    /// Puts an item in or out of the selection without telling the readers, for a change of many items told once with
    /// <see cref="Commit"/>: a rubber band's move (design §13.1, "Rubber band selection").
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <param name="selected">Whether it is selected.</param>
    internal void Put(TKey key, bool selected) => _ = selected != _all ? _keys.Add(key) : _keys.Remove(key);

    /// <summary>
    /// Takes every item out of the selection without telling the readers, and keeps the anchor.
    /// </summary>
    internal void PutNone() => ClearKeys();

    /// <summary>
    /// Tells the readers that the selection changed, after <see cref="Put"/> and <see cref="PutNone"/>.
    /// </summary>
    internal void Commit() => Changed();

    /// <summary>
    /// Makes an item the anchor, without changing the selection.
    /// </summary>
    /// <param name="key">The item's key.</param>
    internal void SetAnchor(TKey key)
    {
        _anchor = key;
        _hasAnchor = true;
    }

    /// <summary>
    /// Takes out the keys of the items that are gone, and forgets an anchor that is gone (design §13.1, "Keys that are gone"). It
    /// allocates nothing once the list of the keys to take out is as large as needed.
    /// </summary>
    /// <param name="exists">Whether an item of a key is in the list.</param>
    /// <param name="gone">A list to collect the keys in, which it leaves empty.</param>
    internal void Prune(Func<TKey, bool> exists, List<TKey> gone)
    {
        foreach (TKey k in _keys)
        {
            if (!exists(k))
            {
                gone.Add(k);
            }
        }

        bool anchorGone = _hasAnchor && !exists(_anchor);
        if (anchorGone)
        {
            _hasAnchor = false;
            _anchor = default!;
        }

        if (gone.Count == 0)
        {
            return;
        }

        foreach (TKey k in gone)
        {
            _ = _keys.Remove(k);
        }

        // A key left out of all that goes changes Count too, also when the number of the items stays.
        gone.Clear();
        Changed();
    }

    /// <summary>
    /// Gets whether the selection holds a key: as selected, as left out of all, or as the anchor.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when a prune would take the key out.</returns>
    internal bool Holds(TKey key) => _keys.Contains(key) || (_hasAnchor && EqualityComparer<TKey>.Default.Equals(_anchor, key));

    /// <summary>
    /// Takes out the keys of items that a list signal's splices removed, and forgets an anchor among them (design §13.1, "Keys that
    /// are gone", and §3.4, "並びの一部の差し替え"): in proportion to the keys removed, not to the selection.
    /// </summary>
    /// <param name="removed">The keys removed and not put back.</param>
    internal void PruneKeys(HashSet<TKey> removed)
    {
        if (removed.Count == 0)
        {
            return;
        }

        if (_hasAnchor && removed.Contains(_anchor))
        {
            _hasAnchor = false;
            _anchor = default!;
        }

        bool changed = false;
        foreach (TKey k in removed)
        {
            changed |= _keys.Remove(k);
        }

        if (changed)
        {
            Changed();
        }
    }

    private IEnumerable<TKey> Enumerate<T>(IReadOnlyList<T> items, Func<T, TKey> key)
    {
        for (int i = 0; i < items.Count; i++)
        {
            TKey k = key(items[i]);
            if (_all != _keys.Contains(k))
            {
                yield return k;
            }
        }
    }

    private void AddRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end)
    {
        for (int i = Math.Min(start, end); i <= Math.Max(start, end); i++)
        {
            AddKey(key(items[i]));
        }
    }

    private void AddKey(TKey key) => _ = _all ? _keys.Remove(key) : _keys.Add(key);

    private void ClearKeys()
    {
        _keys.Clear();
        _all = false;
    }

    private void RequireSelects()
    {
        if (Mode == SelectionMode.None)
        {
            throw new InvalidOperationException("A selection of the mode None selects no item.");
        }
    }

    private void Changed() => _version.Set(_version.Peek() + 1);

    // A key of a value type is never null, and is not boxed to be checked.
    private static void CheckKey(TKey key)
    {
        if (key is null)
        {
            throw new ArgumentNullException(nameof(key));
        }
    }

    private static void CheckRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        if ((uint)start >= (uint)items.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(start), start, "The index is one of the items'.");
        }

        if ((uint)end >= (uint)items.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(end), end, "The index is one of the items'.");
        }
    }
}
