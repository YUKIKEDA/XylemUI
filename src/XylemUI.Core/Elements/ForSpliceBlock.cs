namespace XylemUI;

/// <summary>
/// What a <c>For</c> of a list signal keeps (design §2.7, "<c>ListSignal</c> で渡した並び", and §3.4, "並びの一部の差し替え"): its
/// container and its rows in their order. It takes each splice where it happens and makes, removes, and moves only the rows of the
/// splice; the rows after it shift in the arrays, and with a place signal each of them takes its new place. The rows of keys removed
/// in a batch are kept, out of the container with their scopes, until the batch ends, so that a key put back in it keeps its row.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
internal sealed class ForSpliceBlock<T, TKey> : IListSpliceListener
    where TKey : notnull
{
    private readonly UiTree _tree;
    private readonly NodeHandle _container;
    private readonly ListSignal<T, TKey> _list;
    private readonly Func<IReadOnlySignal<T>, Element>? _render;
    private readonly Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element>? _renderIndexed;
    private readonly Dictionary<TKey, Row> _gone = [];
    private ScopeRef _rowsOwner;

    // The name of the scope that made the block, which the report of a row that failed carries.
    private string? _maker;

    // The rows in the order of their indices.
    private Row[] _rows = [];
    private int _count;

    private ForSpliceBlock(
        UiTree tree,
        NodeHandle container,
        ListSignal<T, TKey> list,
        Func<IReadOnlySignal<T>, Element>? render,
        Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element>? renderIndexed
    )
    {
        _tree = tree;
        _container = container;
        _list = list;
        _render = render;
        _renderIndexed = renderIndexed;
    }

    /// <summary>
    /// Makes a block in a scope of its own under the current one, and a row for each item, as <c>ForBlock</c> does; the block takes
    /// the list's splices until its scope goes.
    /// </summary>
    /// <param name="tree">The tree the container is in.</param>
    /// <param name="container">The empty box that holds the rows.</param>
    /// <param name="items">The items, a row for each.</param>
    /// <param name="render">Makes a row from its item; <see langword="null"/> when <paramref name="renderIndexed"/> is given.</param>
    /// <param name="renderIndexed">Makes a row from its item and its index; <see langword="null"/> when <paramref name="render"/> is
    /// given.</param>
    internal static void Create(
        UiTree tree,
        NodeHandle container,
        ListSignal<T, TKey> items,
        Func<IReadOnlySignal<T>, Element>? render,
        Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element>? renderIndexed
    )
    {
        var block = new ForSpliceBlock<T, TKey>(tree, container, items, render, renderIndexed);
        block._maker = Scope.NameOf(Scope.CurrentRef);
        _ = Scope.Create(
            () =>
            {
                _ = Scope.Create(() => block._rowsOwner = Scope.CurrentRef, "For rows");
                _ = Scope.Create(() => Scope.OnCleanup(block.Teardown), "For teardown");
                block.Inserted(0, items.Count);
                items.AddListener(block);
                _ = Effect.Create(() => block.Settle(items.Get()));
            },
            "For"
        );
    }

    /// <inheritdoc/>
    public void Removing(int start, int count)
    {
        ListSignal<T, TKey>.Reader keys = _list.From(start);
        NodeHandle previous = start > 0 ? _rows[start - 1].Node : default;
        for (int i = start; i < start + count; i++)
        {
            Row row = _rows[i];
            TKey key = keys.Next(out _);
            if (_tree.Nodes.IsAlive(row.Node) && _tree.Nodes.GetRef(row.Node).Parent == _container)
            {
                _tree.DetachAfter(_container, previous, row.Node);
            }

            _gone[key] = row;
        }

        Array.Copy(_rows, start + count, _rows, start, _count - start - count);
        _count -= count;
        Array.Clear(_rows, _count, count);
    }

    /// <inheritdoc/>
    public void Inserted(int start, int count)
    {
        if (_rows.Length < _count + count)
        {
            Array.Resize(ref _rows, Math.Max(_count + count, _rows.Length * 2));
        }

        Array.Copy(_rows, start, _rows, start + count, _count - start);
        _count += count;
        NodeHandle previous = start > 0 ? _rows[start - 1].Node : default;
        ListSignal<T, TKey>.Reader keys = _list.From(start);
        for (int i = start; i < start + count; i++)
        {
            TKey key = keys.Next(out T item);
            if (_gone.Remove(key, out Row? row))
            {
                if (default(T) is not null || !ReferenceEquals(row.Item, item))
                {
                    row.Item = item;
                    row.Value.Set(item);
                }
            }
            else
            {
                row = Make(i, item);
            }

            _rows[i] = row;
            if (_tree.Nodes.IsAlive(row.Node))
            {
                _tree.InsertAfter(_container, previous, row.Node);
                previous = row.Node;
            }
        }
    }

    /// <inheritdoc/>
    public void Spliced(int start, int removed, int inserted) => Renumber(start, removed == inserted ? start + inserted : _count);

    // The rows from an index to another take their places, with a place signal: once a splice, and only the rows it replaced when it
    // left the rows after them in place.
    private void Renumber(int start, int end)
    {
        if (_renderIndexed is null)
        {
            return;
        }

        for (int i = start; i < end; i++)
        {
            _rows[i].Place!.Set(i);
        }
    }

    // The end of a batch of splices: the rows of keys that did not come back lose the focus and are disposed.
    private void Settle(IReadOnlyList<T> items)
    {
        _ = items;
        if (_gone.Count == 0)
        {
            return;
        }

        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            foreach (Row row in _gone.Values)
            {
                _tree.WindowOf(row.Node).Focus.Lose(row.Node);
            }

            foreach (Row row in _gone.Values)
            {
                Scope.Dispose(row.Scope);
            }

            _gone.Clear();
            if (TriedStyles.IsActive)
            {
                _tree.TellItemsChanged(_container, key => key is TKey wanted && _list.IndexOf(wanted) >= 0);
            }
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    // A new row in a scope of its own under the rows' owner, with the tree as the current one. A render that throws, or that returns
    // a node the container cannot take, is reported, and the row keeps its place with the error node.
    private Row Make(int place, T item)
    {
        // The row's item and place are the block's, not state of the row: made with no key, they are never kept by a hot reload.
        Signal<T> value = new(item, null);
        Signal<int>? index = _renderIndexed is not null ? new(place, null) : null;
        Element element = default;
        UiWindow? previousWindow = UiWindow.Current;
        if (!Scope.TryEnter(_rowsOwner, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope of For was disposed.");
        }

        UiWindow.Current = _tree.WindowOf(_container);
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        ScopeHandle scope;
        if (KeptSignals.IsActive)
        {
            HotReloadKeys.NextIsRow("For row", _list.Key(item), 0);
        }

        try
        {
            scope = Scope.Create(
                () =>
                {
                    try
                    {
                        element = _renderIndexed is { } indexed ? indexed(value, index!) : _render!(value);
                        ErrorNode.Verify(_tree, element, "A row of For must return a node of the same window with no parent.", _container);
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        element = ErrorNode.Create(_tree, exception, _maker);
                    }
                },
                "For row"
            );
        }
        finally
        {
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
            Scope.Exit(previousScope);
        }

        // The row's node is found by its item's key when a hot reload puts the focus and the scroll back (design §2.13, "フォーカス、キャレット、スクロール").
        if (HotReloadPlaces.KeepsRows)
        {
            HotReloadPlaces.MarkRow(_tree, element.Node, _list.Key(item), 0);
        }

        return new Row(element.Node, scope, value, index, item);
    }

    // The block goes away: it takes no more splices, the focus inside its rows is lost, and the rows leave the container in one pass.
    private void Teardown()
    {
        _list.RemoveListener(this);
        if (!_tree.Nodes.IsAlive(_container))
        {
            return;
        }

        _tree.DropChildren(_container);
    }

    // A row: its node, its scope, its item's signal, its place's signal with the indexed render, and its item.
    private sealed class Row(NodeHandle node, ScopeHandle scope, Signal<T> value, Signal<int>? place, T item)
    {
        public NodeHandle Node { get; } = node;

        public ScopeHandle Scope { get; } = scope;

        public Signal<T> Value { get; } = value;

        public Signal<int>? Place { get; } = place;

        public T Item { get; set; } = item;
    }
}
