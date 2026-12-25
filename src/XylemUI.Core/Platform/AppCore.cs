namespace XylemUI;

/// <summary>
/// The part of an app that its windows share and that does not depend on the OS (design §6.0.1, "Scope の持ち主とアプリの根"): the
/// app's root scope, which the root scope of every top-level window belongs to, wherever the window was opened from.
/// </summary>
/// <remarks>
/// It belongs to the UI thread. <c>XylemApp.Run</c> and the headless app make it before the first window, and dispose it after the
/// loop and before the window cores and the host.
/// </remarks>
internal sealed class AppCore : IDisposable
{
    private readonly AppCore? _previous;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppCore"/> class: makes the app's root scope, with no parent also when a scope is
    /// current, and sets the app as <see cref="Current"/>.
    /// </summary>
    /// <param name="scopeName">The owner the root scope is tracked under (<see cref="ScopeTracker"/>).</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or a computed value is
    /// computing.</exception>
    [UiThreadOnly]
    public AppCore(string scopeName)
    {
        ArgumentNullException.ThrowIfNull(scopeName);
        UiThread.VerifyAccess();
        RootScope = Scope.CreateUnder(default, static () => { }, scopeName);
        _previous = Current;
        Current = this;
    }

    /// <summary>
    /// Gets the app that runs on the UI thread; <see langword="null"/> when none does, as in a test or a benchmark that makes a
    /// window core itself.
    /// </summary>
    public static AppCore? Current { get; private set; }

    /// <summary>
    /// Gets the app's root scope, the parent of the root scope of each top-level window.
    /// </summary>
    public ScopeHandle RootScope { get; }

    /// <summary>
    /// Disposes the app's root scope, with the root scopes of the windows still open, and sets <see cref="Current"/> back to the app
    /// before it that still runs. A second call does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="AggregateException">One or more cleanups threw; every cleanup still ran.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Two headless apps of a test may end in the order they were made: the one that still runs stays, and one that ended does not
        // come back.
        AppCore? current = Current;
        while (current is { _disposed: true })
        {
            current = current._previous;
        }

        Current = current;
        Scope.Dispose(RootScope);
    }
}
