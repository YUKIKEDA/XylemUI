namespace XylemUI;

/// <summary>
/// Times the app's code that the UI thread runs outside a frame (design §12.6): while it runs, no frame does. Each place where the OS or
/// the loop calls into XylemUI is an entry: it begins a run and ends it. An entry inside another, or inside a frame, begins none.
/// </summary>
/// <remarks>
/// It belongs to the UI thread and exists only in an app that enabled the developer tools; without it, an entry reads the
/// switch and one field.
/// </remarks>
internal sealed class UiWork
{
    /// <summary>
    /// The number of long runs kept.
    /// </summary>
    internal const int Kept = 100;

    [ThreadStatic]
    private static UiWork? _current;

    private readonly TimeProvider _time;
    private readonly long _zero;
    private readonly List<FrameLog> _logs = [];
    private readonly WorkRecord[] _long = new WorkRecord[Kept];
    private int _longSeen;

    // The run that goes on, and when it started or went on again; None for none. A frame inside it keeps its kind.
    private WorkKind _kind;
    private long _start;
    private WorkKind _aroundFrame;
    private bool _inFrame;

    /// <summary>
    /// Initializes a new instance of the <see cref="UiWork"/> class.
    /// </summary>
    /// <param name="time">The clock; the system's when not given.</param>
    public UiWork(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _zero = _time.GetTimestamp();
    }

    /// <summary>
    /// Gets or sets what times the calling UI thread; <see langword="null"/> in an app without the developer tools.
    /// </summary>
    internal static UiWork? Current
    {
        get => _current;
        set => _current = value;
    }

    /// <summary>
    /// Gets what the run that goes on brings; <see cref="WorkKind.None"/> for none, in a frame too.
    /// </summary>
    internal static WorkKind CurrentKind => _current is { _inFrame: false } work ? work._kind : WorkKind.None;

    /// <summary>
    /// Gets the long runs, the oldest first: those that took longer than the refresh interval, <see cref="Kept"/> at most.
    /// </summary>
    internal IEnumerable<WorkRecord> LongRuns
    {
        get
        {
            for (int i = Math.Max(0, _longSeen - Kept); i < _longSeen; i++)
            {
                yield return _long[i % Kept];
            }
        }
    }

    /// <summary>
    /// Begins a run at an entry.
    /// </summary>
    /// <param name="kind">What the entry brings.</param>
    /// <returns>Whether a run began, which the entry then ends with <see cref="End"/>.</returns>
    public static bool Begin(WorkKind kind) => DevToolsSupport.IsSupported && _current is { } work && work.Open(kind);

    /// <summary>
    /// Ends the run that <see cref="Begin"/> began.
    /// </summary>
    public static void End()
    {
        if (DevToolsSupport.IsSupported)
        {
            _current?.Close(null);
        }
    }

    /// <summary>
    /// Leaves out the run that goes on when the window it came to is the developer tools' own: the app's code is what is timed. The
    /// entry still ends it with <see cref="End"/>, which then counts nothing.
    /// </summary>
    /// <param name="isTool">Whether the window is theirs.</param>
    public static void LeaveOut(bool isTool)
    {
        if (DevToolsSupport.IsSupported && isTool && _current is { _inFrame: false } work)
        {
            work._kind = WorkKind.None;
        }
    }

    /// <summary>
    /// Ends the run that goes on while the UI thread waits for the OS (a drag, a menu), whose calls begin runs of their own.
    /// </summary>
    /// <returns>What <see cref="Resume"/> takes after the wait.</returns>
    public static WorkKind Pause()
    {
        if (!DevToolsSupport.IsSupported || _current is not { } work)
        {
            return WorkKind.None;
        }

        WorkKind kind = work._kind;
        if (kind != WorkKind.None)
        {
            work.Close(null);
        }

        return kind;
    }

    /// <summary>
    /// Begins a run for the rest of the one that <see cref="Pause"/> ended.
    /// </summary>
    /// <param name="paused">What it returned.</param>
    public static void Resume(WorkKind paused)
    {
        if (paused != WorkKind.None)
        {
            _ = Begin(paused);
        }
    }

    /// <summary>
    /// Adds a window's frames, which the runs before them are told to.
    /// </summary>
    /// <param name="log">The frames.</param>
    internal void Add(FrameLog log) => _logs.Add(log);

    /// <summary>
    /// Takes a window's frames out.
    /// </summary>
    /// <param name="log">The frames.</param>
    internal void Remove(FrameLog log) => _logs.Remove(log);

    /// <summary>
    /// Makes what measures the nodes of a window, on the same clock.
    /// </summary>
    /// <returns>It, empty.</returns>
    internal NodeTimes MeasureNodes() => new(_time);

    /// <summary>
    /// Returns the clock's time now.
    /// </summary>
    /// <returns>The timestamp.</returns>
    internal long Now() => _time.GetTimestamp();

    /// <summary>
    /// Returns the time between two timestamps in milliseconds.
    /// </summary>
    /// <param name="from">The earlier.</param>
    /// <param name="to">The later.</param>
    /// <returns>The time.</returns>
    internal float Between(long from, long to) => (float)((to - from) * 1000.0 / _time.TimestampFrequency);

    /// <summary>
    /// Returns when a timestamp was, in milliseconds from the start of the records.
    /// </summary>
    /// <param name="timestamp">The timestamp.</param>
    /// <returns>The time.</returns>
    internal double SinceStart(long timestamp) => (timestamp - _zero) * 1000.0 / _time.TimestampFrequency;

    /// <summary>
    /// A frame starts: a run that goes on, as while a window's size changes, ends before it.
    /// </summary>
    /// <param name="log">The frames of its window.</param>
    internal void FrameStarts(FrameLog log)
    {
        _aroundFrame = _kind;
        if (_kind != WorkKind.None)
        {
            Close(log);
        }

        _inFrame = true;
    }

    /// <summary>
    /// The frame ended: the rest of the run around it begins.
    /// </summary>
    internal void FrameEnded()
    {
        _inFrame = false;
        _kind = _aroundFrame;
        _aroundFrame = WorkKind.None;
        if (_kind != WorkKind.None)
        {
            _start = Now();
        }
    }

    private bool Open(WorkKind kind)
    {
        if (_inFrame || _kind != WorkKind.None)
        {
            return false;
        }

        _kind = kind;
        _start = Now();
        return true;
    }

    // The frame that ends the run is one the run led to, whether it was asked for or run at once.
    private void Close(FrameLog? frame)
    {
        if (_kind == WorkKind.None)
        {
            return;
        }

        float duration = Between(_start, Now());
        float interval = 0;
        foreach (FrameLog log in _logs)
        {
            log.AddWork(duration, _kind, log == frame);
            float own = log.Interval;
            interval = interval == 0 || (own > 0 && own < interval) ? own : interval;
        }

        if (interval > 0 && duration > interval)
        {
            _long[_longSeen % Kept] = new WorkRecord(SinceStart(_start), duration, _kind);
            _longSeen++;
        }

        _kind = WorkKind.None;
    }
}
