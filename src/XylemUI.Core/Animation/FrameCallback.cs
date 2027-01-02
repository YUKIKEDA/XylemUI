namespace XylemUI;

/// <summary>
/// Calls a function at the start of the window's frames, on the UI thread, with the frame's time (design §5.0.5, "公開の形"): on every
/// frame from <see cref="Start"/> to <see cref="Stop"/>, or once on the next frame (<see cref="RequestNext"/>). The function runs
/// before the frame's layout, so what it changes is laid out and drawn in the same frame. Use it to draw an
/// app's own picture in step with the window, or to move something the framework's animations do not.
/// </summary>
/// <remarks>
/// It belongs to the scope it is made in and stops when that scope ends. A hidden or minimized window runs no frame, so the function
/// is not called there, and is called again once the window shows. The OS's setting for less motion does not stop it
/// (<see cref="SystemMotion.IsReduced"/>). A call allocates nothing.
/// </remarks>
public sealed class FrameCallback : IDisposable
{
    private readonly UiWindow _window;
    private readonly Action<TimeSpan> _onFrame;
    private readonly string? _owner;
    private readonly Driver _driver;
    private bool _repeats;
    private bool _next;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameCallback"/> class for the window and the scope being built. It calls nothing
    /// until <see cref="Start"/> or <see cref="RequestNext"/>.
    /// </summary>
    /// <param name="onFrame">
    /// The function, given the frame's time: a time on the window's clock, of which only the differences between frames have a
    /// meaning. An exception it throws goes to <see cref="ErrorReporting"/>, and the calls go on.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="onFrame"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or no window's tree or no scope is
    /// current.</exception>
    public FrameCallback(Action<TimeSpan> onFrame)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        _window = Elements.CurrentTree().MainWindow;
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("A frame callback is made inside a scope, which owns it; there is no current scope.");
        }

        _onFrame = onFrame;
        _owner = Scope.NameOf(Scope.CurrentRef);
        _driver = new Driver(this);
        Scope.OnCleanup(Dispose);
    }

    /// <summary>
    /// Gets a value indicating whether the function of a frame callback runs now. The UI thread writes it.
    /// </summary>
    internal static bool IsRunning { get; private set; }

    /// <summary>
    /// Has the function called on every frame from the next one on; a second call changes nothing. The window
    /// runs a frame at each refresh of the display until <see cref="Stop"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Start()
    {
        UiThread.VerifyAccess();
        if (!_disposed)
        {
            _repeats = true;
            _window.Animations.Add(_driver);
        }
    }

    /// <summary>
    /// Has the function called no more, from <see cref="Start"/> and from <see cref="RequestNext"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Stop()
    {
        UiThread.VerifyAccess();
        (_repeats, _next) = (false, false);
        _driver.LeaveClock();
    }

    /// <summary>
    /// Has the function called on the next frame, once however often it is asked for before then. Asked for inside the function, it
    /// is the frame after the one that runs. After <see cref="Start"/> it adds no call.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void RequestNext()
    {
        UiThread.VerifyAccess();
        if (!_disposed)
        {
            _next = true;
            _window.Animations.Add(_driver);
        }
    }

    /// <summary>
    /// Stops it for good: <see cref="Start"/> and <see cref="RequestNext"/> then do nothing. The end of its scope calls it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        Stop();
        _disposed = true;
        ErrorReporting.Forget(this);
    }

    private bool Tick(TimeSpan now)
    {
        _next = false;
        IsRunning = true;
        try
        {
            _onFrame(now);
            ErrorReporting.Succeeded(ExceptionSource.Dispatch, this);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Dispatch, _owner, this);
        }
        finally
        {
            IsRunning = false;
        }

        return _repeats || _next;
    }

    // The callback's place in the window's list: a separate object, as the list's type is internal.
    private sealed class Driver(FrameCallback callback) : Ticking
    {
        internal override bool Tick(TimeSpan now) => callback.Tick(now);
    }
}
