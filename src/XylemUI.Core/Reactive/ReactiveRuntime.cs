namespace XylemUI;

/// <summary>
/// The reactive scheduler of the UI thread: batches and the flush of effects (design §2.2.1, §2.2.2). The exceptions of effects
/// go to <see cref="ErrorReporting"/>.
/// </summary>
/// <remarks>
/// All of it belongs to the UI thread (design §2.12), so the state is in plain static fields.
/// </remarks>
public static class ReactiveRuntime
{
    /// <summary>
    /// The number of stabilization cycles one flush may take. A cycle runs the effects queued when it starts; effects that
    /// become dirty during it run in the next cycle. Reaching the limit means the graph did not stabilize, not that a cycle in
    /// the graph was found.
    /// </summary>
    public const int MaxFlushIterations = 100;

    private static readonly List<Action> _settled = [];
    private static EffectQueue _queue = new();
    private static EffectQueue _nextQueue = new();
    private static int _batchDepth;
    private static int _layoutDepth;
    private static bool _flushing;

    /// <summary>
    /// Gets the version of the whole graph: advanced each time a signal changes, from 1. A computed value that nothing reads
    /// compares it with the one it saw, so that a read with nothing changed returns at once (design §2.2.2).
    /// </summary>
    internal static ulong GlobalVersion { get; private set; } = 1;

    /// <summary>
    /// Gets or sets the computation that is running, whose reads are recorded.
    /// </summary>
    internal static Computation? Current { get; set; }

    /// <summary>
    /// Gets or sets the recording of why nodes are drawn again, while the developer tools ask for it (design §12.6);
    /// <see langword="null"/> for none.
    /// </summary>
    internal static ChangeLog? Changes { get; set; }

    /// <summary>
    /// Gets the number of stabilization cycles run so far. Tests use it to see in which cycle an effect ran.
    /// </summary>
    internal static ulong CycleCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a batch, a flush, or a computation runs: a call to the OS that sends messages back to the
    /// app's windows waits until it ended (design §6.0.1, "反応の流れの中で閉じる時").
    /// </summary>
    internal static bool IsInFlow => _batchDepth > 0 || _flushing || Current is not null;

    /// <summary>
    /// Gets the number of effects waiting for the next flush.
    /// </summary>
    internal static int QueuedCount => _queue.Count + _nextQueue.Count;

    /// <summary>
    /// Runs <paramref name="action"/> as one batch: signals set inside it only mark their readers, and the effects run once
    /// when the outermost batch ends, even if <paramref name="action"/> throws (design §2.2.1).
    /// </summary>
    /// <param name="action">The code that sets signals.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static void Batch(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        UiThread.VerifyAccess();
        EnterBatch();
        try
        {
            action();
        }
        finally
        {
            ExitBatch();
        }
    }

    /// <summary>
    /// Runs <paramref name="func"/> as one batch and returns its result (see <see cref="Batch(Action)"/>).
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="func">The code that sets signals.</param>
    /// <returns>The result of <paramref name="func"/>.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static T Batch<T>(Func<T> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        UiThread.VerifyAccess();
        EnterBatch();
        try
        {
            return func();
        }
        finally
        {
            ExitBatch();
        }
    }

    /// <summary>
    /// Opens a layout pass: until <see cref="ExitLayout"/>, reading or setting a signal fails the invariant (design §2.4.1:
    /// layout is a pure computation over what is written on the nodes).
    /// </summary>
    internal static void EnterLayout() => _layoutDepth++;

    /// <summary>
    /// Closes a layout pass opened by <see cref="EnterLayout"/>.
    /// </summary>
    internal static void ExitLayout() => _layoutDepth--;

    /// <summary>
    /// Gets a value indicating whether a signal can be set now: no layout pass runs, and no computed value computes (an effect may set one).
    /// </summary>
    internal static bool CanSet => _layoutDepth == 0 && Current is null or Effect;

    /// <summary>
    /// Fails the invariant when a layout pass is running. Called by every read and write of a signal or a computed value.
    /// </summary>
    internal static void VerifyNotInLayout()
    {
        if (_layoutDepth != 0)
        {
            Invariant.Fail("A signal or a computed value was read or set during layout.");
        }
    }

    /// <summary>
    /// Opens a batch. Each call is closed by one <see cref="ExitBatch"/> in a <c>finally</c>.
    /// </summary>
    internal static void EnterBatch() => _batchDepth++;

    /// <summary>
    /// Closes a batch. Closing the outermost one flushes, unless a flush is already running: then the effects queued meanwhile
    /// run in its next cycle.
    /// </summary>
    internal static void ExitBatch()
    {
        if (--_batchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    /// <summary>
    /// Queues an effect for the current flush, or for the next cycle while a flush runs.
    /// </summary>
    /// <param name="effect">The effect.</param>
    internal static void Enqueue(Effect effect)
    {
        effect.Status = ComputationStatus.Queued;
        (_flushing ? _nextQueue : _queue).Enqueue(effect, effect.Depth);
    }

    /// <summary>
    /// Runs <paramref name="action"/> once, when the current batch or flush has no effect left to run: what the effects built is then
    /// in its place. The effects of the signals it sets run in the same flush. With no batch and no flush, it runs now.
    /// </summary>
    /// <param name="action">The code to run. It does not throw.</param>
    internal static void WhenSettled(Action action)
    {
        _settled.Add(action);
        if (_batchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    /// <summary>
    /// Advances <see cref="GlobalVersion"/>, when a signal changes.
    /// </summary>
    internal static void AdvanceGlobalVersion() => GlobalVersion++;

    // Runs the queued effects in depth order, one stabilization cycle at a time, and what waits for them (WhenSettled) when none is
    // left. When the limit is reached, the effects of the next cycle stay queued for the next flush and ErrorReporting receives the
    // diagnostic (design §2.2.2).
    private static void Flush()
    {
        _flushing = true;
        try
        {
            int cycles = 0;
            while (_queue.Count > 0 || _settled.Count > 0)
            {
                if (_queue.Count == 0)
                {
                    // One added meanwhile runs in this loop too.
                    for (int i = 0; i < _settled.Count; i++)
                    {
                        _settled[i]();
                    }

                    _settled.Clear();
                    (_queue, _nextQueue) = (_nextQueue, _queue);
                    continue;
                }

                if (++cycles > MaxFlushIterations)
                {
                    ErrorReporting.Report(new ReactiveStabilizationException(MaxFlushIterations), ExceptionSource.Stabilization);
                    return;
                }

                CycleCount++;
                _queue.RunAll();

                (_queue, _nextQueue) = (_nextQueue, _queue);
            }
        }
        finally
        {
            _flushing = false;
        }
    }
}
