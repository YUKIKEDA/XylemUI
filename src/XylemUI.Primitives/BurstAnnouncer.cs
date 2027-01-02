namespace XylemUI.Primitives;

/// <summary>
/// Has the screen reader read what a part did (design §4.4.1, "命令で読ませる口", the table of the parts' scenes), for changes that may
/// follow each other fast, as while a key is held: the first is announced at once, those that follow it are not, and when none has
/// come for <see cref="Quiet"/>, the last text is, unless it is the text announced first.
/// </summary>
internal sealed class BurstAnnouncer
{
    /// <summary>How long no change comes before the last text is announced.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromSeconds(0.5);

    private readonly UiWindow _window;
    private readonly IAnnouncer _announcer;
    private readonly AnnouncePriority _priority;
    private readonly IReadOnlySignal<PrimitiveStrings> _strings;
    private readonly Func<PrimitiveStrings, string> _text;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private ITimer? _timer;

    // The burst under way: what was announced at its start, whether a change followed, and when it ends if none does.
    private bool _waiting;
    private bool _changed;
    private string _first = string.Empty;
    private TimeSpan _due;

    private BurstAnnouncer(UiWindow window, IAnnouncer announcer, AnnouncePriority priority, Func<PrimitiveStrings, string> text)
    {
        (_window, _announcer, _priority, _text) = (window, announcer, priority, text);
        _strings = PrimitiveStrings.Use();
        Scope.OnCleanup(() =>
        {
            _waiting = false;
            _timer?.Dispose();
        });
    }

    private TimeSpan Now => _window.Time.GetElapsedTime(0);

    /// <summary>
    /// Makes the announcer of a part being built, which ends with the part.
    /// </summary>
    /// <param name="tree">The part's tree.</param>
    /// <param name="priority">The priority of its announcements.</param>
    /// <param name="text">Gives the text to announce from the part's state now, in the strings of the window's language.</param>
    /// <returns>The announcer; <see langword="null"/> in a tree with no window, where nothing reads.</returns>
    public static BurstAnnouncer? Use(UiTree tree, AnnouncePriority priority, Func<PrimitiveStrings, string> text) =>
        Announcer.Current.TryUse(out IAnnouncer? announcer) ? new BurstAnnouncer(tree.CurrentWindow, announcer, priority, text) : null;

    /// <summary>
    /// Tells of a change the part made; the part's state is already the new one.
    /// </summary>
    public void Changed()
    {
        if (_waiting)
        {
            (_changed, _due) = (true, Now + Quiet);
            return;
        }

        _first = Text();
        _announcer.Announce(_first, _priority);
        if (_ui is null)
        {
            return;
        }

        (_waiting, _changed, _due) = (true, false, Now + Quiet);
        if (_timer is null)
        {
            _timer = _window.Time.CreateTimer(static state => ((BurstAnnouncer)state!).Tick(), this, Quiet, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _timer.Change(Quiet, Timeout.InfiniteTimeSpan);
        }
    }

    // The timer may fire on another thread: its work runs on the UI thread.
    private void Tick()
    {
        if (SynchronizationContext.Current != _ui)
        {
            _ui!.Post(static state => ((BurstAnnouncer)state!).Elapsed(), this);
            return;
        }

        Elapsed();
    }

    // The timer is set once a burst and waits again for the time the changes after it left.
    private void Elapsed()
    {
        if (!_waiting)
        {
            return;
        }

        if (TimerWait.Left(_due, Now) is { } left)
        {
            _ = _timer?.Change(left, Timeout.InfiniteTimeSpan);
            return;
        }

        _waiting = false;
        if (_changed && Text() is { } last && last != _first)
        {
            _announcer.Announce(last, _priority);
        }
    }

    // A change may come from an effect, which must not run again for what the text reads.
    private string Text()
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            return _text(_strings.Get());
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }
}
