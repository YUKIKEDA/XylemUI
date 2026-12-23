namespace XylemUI;

/// <summary>
/// Creates signals.
/// </summary>
public static class Signal
{
    /// <summary>
    /// Creates a signal that holds <paramref name="value"/>.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The first value.</param>
    /// <param name="comparer">Decides whether a new value equals the current one; <see langword="null"/> for the default.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Signal<T> Create<T>(T value, IEqualityComparer<T>? comparer = null)
    {
        UiThread.VerifyAccess();
        return new Signal<T>(value, comparer);
    }

    /// <summary>
    /// Creates a list signal that holds <paramref name="items"/> and replaces a part of itself at a cost in proportion to the rows
    /// it changes (design §3.4, "並びの一部の差し替え").
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the keys.</typeparam>
    /// <param name="items">The first items.</param>
    /// <param name="key">Returns an item's key; no two items of the list may have equal keys. It may be called more than once for an item.</param>
    /// <returns>The new list signal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or two of <paramref name="items"/> have equal keys.</exception>
    [UiThreadOnly]
    public static ListSignal<T, TKey> CreateList<T, TKey>(ReadOnlySpan<T> items, Func<T, TKey> key)
        where TKey : notnull
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(key);
        return new ListSignal<T, TKey>(items, key);
    }
}

/// <summary>
/// A value that the UI thread reads and writes, and that runs again the computed values and effects that read it when it
/// changes (design §2.2).
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed class Signal<T> : ReactiveNode, IReadOnlySignal<T>
{
    private IEqualityComparer<T>? _comparer;
    private T _value;

    /// <summary>
    /// Initializes a new instance of the <see cref="Signal{T}"/> class.
    /// </summary>
    /// <param name="value">The first value.</param>
    /// <param name="comparer">Decides whether a new value equals the current one; <see langword="null"/> for the default.</param>
    internal Signal(T value, IEqualityComparer<T>? comparer)
    {
        _value = value;
        _comparer = comparer;
    }

    /// <inheritdoc />
    internal override uint Depth => 0;

    /// <summary>
    /// Gets or sets a value indicating whether a write of a value equal to the current one counts as a change too. A text field sets
    /// it on its text while it shows more than the text holds: the text being composed (design §4.7).
    /// </summary>
    /// <remarks>
    /// The comparer says it, so that a signal is not larger for it and <see cref="Set"/> has nothing more to check.
    /// </remarks>
    internal bool TellsEqualWrites
    {
        get => _comparer is NothingEqual;
        set => _comparer = value == TellsEqualWrites ? _comparer : OtherComparer();
    }

    /// <inheritdoc />
    [UiThreadOnly]
    public T Get()
    {
        UiThread.VerifyAccess();
        ReactiveRuntime.VerifyNotInLayout();
        TrackRead();
        return _value;
    }

    /// <summary>
    /// Returns the value without recording a read: for the layout and the draw stage, which no effect follows (a scroll
    /// position, design §3.4.1).
    /// </summary>
    /// <returns>The value.</returns>
    internal T Peek()
    {
        UiThread.VerifyAccess();
        return _value;
    }

    /// <summary>
    /// Sets the value. The readers are marked dirty, and the effects run when the outermost batch ends (design §2.2.1); outside a
    /// batch, before this method returns. A value equal to the current one does nothing, except in the text of a field where text is
    /// being composed: it ends the composition there, as any value does, and the readers run (design §4.7).
    /// </summary>
    /// <param name="value">The new value.</param>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a computed value is computing: a computed value has no side effects.
    /// </exception>
    [UiThreadOnly]
    public void Set(T value)
    {
        UiThread.VerifyAccess();
        ReactiveRuntime.VerifyNotInLayout();
        if (ReactiveRuntime.Current is { } running && running is not Effect)
        {
            ThrowHelper.ThrowSetInsideComputed();
        }

        bool equal = _comparer is null ? EqualityComparer<T>.Default.Equals(_value, value) : _comparer.Equals(_value, value);
        if (equal)
        {
            return;
        }

        _value = value;
        Version++;
        ReactiveRuntime.AdvanceGlobalVersion();
        ReactiveRuntime.EnterBatch();
        try
        {
            MarkObserversDirty();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // The comparer to change to when the mark is set or taken away.
    private IEqualityComparer<T>? OtherComparer() => _comparer is NothingEqual marked ? marked.Own : new NothingEqual(_comparer);

    // Finds no two values equal. It keeps the signal's own comparer.
    private sealed class NothingEqual(IEqualityComparer<T>? own) : IEqualityComparer<T>
    {
        public IEqualityComparer<T>? Own { get; } = own;

        public bool Equals(T? x, T? y) => false;

        public int GetHashCode(T obj) => 0;
    }
}
