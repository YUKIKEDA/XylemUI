namespace XylemUI;

/// <summary>
/// A recording of why a window is drawn again that a program asked for, over the connection it asked on (design §12.6). It belongs to
/// the UI thread.
/// </summary>
/// <param name="window">The window.</param>
/// <param name="time">The clock.</param>
internal sealed class ChangeRecording(InspectedWindow window, TimeProvider time)
{
    private readonly long _start = time.GetTimestamp();
    private TimeSpan? _length;

    /// <summary>
    /// Gets the window.
    /// </summary>
    public InspectedWindow Window { get; } = window;

    /// <summary>
    /// Gets what was recorded.
    /// </summary>
    public ChangeLog Log { get; } = new(window.Core.Tree, window.Core.Frames.Log);

    /// <summary>
    /// Gets how long it recorded.
    /// </summary>
    public TimeSpan Length => _length ?? time.GetElapsedTime(_start);

    /// <summary>
    /// Gets a value indicating whether it ended by itself, at the limit.
    /// </summary>
    public bool ReachedLimit { get; private set; }

    /// <summary>
    /// Begins to record.
    /// </summary>
    /// <exception cref="DevToolsException">Another recording goes on.</exception>
    public void Start() =>
        ReactiveRuntime.Changes = ReactiveRuntime.Changes is null
            ? Log
            : throw new DevToolsException(DevToolsError.Failed, "The app is being recorded for another request.");

    /// <summary>
    /// Ends the recording and keeps what it has. One that ended stays as it is.
    /// </summary>
    /// <param name="atLimit">Whether it ends by itself.</param>
    public void Stop(bool atLimit = false)
    {
        if (ReactiveRuntime.Changes == Log)
        {
            ReactiveRuntime.Changes = null;
            _length = Length;
            ReachedLimit = atLimit;
        }
    }
}
