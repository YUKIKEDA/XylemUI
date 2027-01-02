namespace XylemUI;

/// <summary>
/// Something a window's animation list moves on each frame (design §2.14, "The frame clock"): a transition, an animation, or the
/// motion of a <c>Show</c>.
/// </summary>
internal abstract class Ticking
{
    /// <summary>
    /// Gets or sets where it is in the list, or −1 when it is not running.
    /// </summary>
    internal int Slot { get; set; } = -1;

    /// <summary>
    /// Gets or sets how many times it was put in the list (<see cref="AnimationClock.Add"/>), also while it was there: a thing that
    /// ends in its tick but was put in again during it, such as an animation an effect reverses on the value of its end, stays.
    /// </summary>
    internal int Starts { get; set; }

    /// <summary>
    /// Gets or sets the list it is in, which it leaves through: the node it moves may be gone by then. <see langword="null"/> outside
    /// every list: a thing that outlives a window that closed, such as the playing of an image the app's cache keeps, does not hold
    /// the window.
    /// </summary>
    internal AnimationClock? Clock { get; set; }

    /// <summary>
    /// Takes it out of the list it is in, if any.
    /// </summary>
    internal void LeaveClock() => Clock?.Remove(this);

    /// <summary>
    /// Moves it to a frame's time.
    /// </summary>
    /// <param name="now">The frame's time (<see cref="WindowFrames.FrameTime"/>).</param>
    /// <returns><see langword="true"/> while it still runs after this frame.</returns>
    internal abstract bool Tick(TimeSpan now);

    /// <summary>
    /// Learns that <see cref="AnimationClock.ReduceMotion"/> changed, when it watches the setting
    /// (<see cref="AnimationClock.WatchMotion"/>): a motion that never ends, such as an indeterminate progress's, stops where it is
    /// and goes on from there (design §2.14, "Reduced motion").
    /// </summary>
    internal virtual void ReduceMotionChanged() { }
}

/// <summary>
/// The animations of one window that are running (design §2.14, "The frame clock"). The frames move them at the start of each frame,
/// before the layout pass, with the frame's time; while the list is not empty, each frame asks for the next one, and when it is
/// empty no frame is asked for.
/// </summary>
/// <param name="window">The window, which asks for the frames.</param>
internal sealed class AnimationClock(UiWindow window)
{
    // A thing taken out while the list moves leaves a hole (null), filled when the move ends, so that no thing changes its place
    // during the move: a thing moved into a gap would be moved twice, or one put in during the move would move in it.
    private readonly List<Ticking?> _running = [];
    private readonly List<Ticking> _motionWatchers = [];
    private bool _reduceMotion;
    private int _holes;

    /// <summary>
    /// Gets the number of the ticks run, each a move of the running things: what a tick's things share is known to hold only in that
    /// tick, as the app may change the tree between two ticks of the same time.
    /// </summary>
    public long Passes { get; private set; }

    /// <summary>
    /// Gets the number of things running.
    /// </summary>
    public int Count => _running.Count - _holes;

    /// <summary>
    /// Gets or sets a value indicating whether the OS asks for less motion (design §2.14, "Reduced motion"): animations then jump to
    /// their end values and ask for no frame. The window's host sets it from the platform.
    /// </summary>
    public bool ReduceMotion
    {
        get => _reduceMotion;
        set => SetReduceMotion(value);
    }

    /// <summary>
    /// Gets the time of the frame being run, or of the last one: where a thing that starts between frames starts from is the next
    /// frame's time instead.
    /// </summary>
    public TimeSpan Now { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the list is being moved now (inside <see cref="Tick"/>).
    /// </summary>
    public bool Ticking { get; private set; }

    /// <summary>
    /// Puts a thing in the list, if it is not there, and asks for a frame; a thing that ends in the tick that puts it in again stays.
    /// </summary>
    /// <param name="item">The thing.</param>
    public void Add(Ticking item)
    {
        item.Starts++;
        if (item.Slot >= 0)
        {
            return;
        }

        item.Clock = this;
        item.Slot = _running.Count;
        _running.Add(item);
        window.NoteWork();
    }

    /// <summary>
    /// Takes a thing out of the list, if it is there.
    /// </summary>
    /// <param name="item">The thing.</param>
    public void Remove(Ticking item)
    {
        int slot = item.Slot;
        if (slot < 0)
        {
            return;
        }

        item.Clock = null;
        if (Ticking)
        {
            _running[slot] = null;
            _holes++;
            item.Slot = -1;
            return;
        }

        int last = _running.Count - 1;
        Ticking moved = _running[last]!;
        _running[slot] = moved;
        moved.Slot = slot;
        _running.RemoveAt(last);
        item.Slot = -1;
    }

    /// <summary>
    /// Moves every running thing to a frame's time once, and takes out those that ended. A thing added while the list moves runs from
    /// the next frame; one taken out while it moves, before its turn, does not move.
    /// </summary>
    /// <param name="now">The frame's time.</param>
    public void Tick(TimeSpan now)
    {
        Now = now;
        Passes++;
        if (_running.Count == 0)
        {
            return;
        }

        Ticking = true;
        ChangeLog? log = DevToolsSupport.IsSupported ? ChangeLog.Current : null;
        ChangeSource before = log?.Enter(ChangeSource.Animation) ?? ChangeSource.None;
        try
        {
            // From the end, the order the things have moved in; the count is read once, so that one added here waits for the next frame.
            for (int i = _running.Count - 1; i >= 0; i--)
            {
                // A hole is a thing taken out before its turn. The list does not shrink while it moves, so every index is in it.
                if (_running[i] is not { } item)
                {
                    continue;
                }

                // A thing put in again during its tick (by an effect that watches what it set) runs on from the next frame, also
                // when it was taken out and put back at the end during that tick.
                int starts = item.Starts;
                if (!item.Tick(now) && item.Starts == starts)
                {
                    Remove(item);
                }
            }
        }
        finally
        {
            log?.Leave(before);
            Ticking = false;
            FillHoles();
        }
    }

    // Closes the holes the move left, keeping the order of the things that run.
    private void FillHoles()
    {
        if (_holes == 0)
        {
            return;
        }

        int kept = 0;
        for (int i = 0; i < _running.Count; i++)
        {
            if (_running[i] is { } item)
            {
                item.Slot = kept;
                _running[kept++] = item;
            }
        }

        _running.RemoveRange(kept, _running.Count - kept);
        _holes = 0;
    }

    /// <summary>
    /// Has a thing learn each change of <see cref="ReduceMotion"/> (<see cref="Ticking.ReduceMotionChanged"/>), until
    /// <see cref="UnwatchMotion"/>.
    /// </summary>
    /// <param name="item">The thing.</param>
    public void WatchMotion(Ticking item) => _motionWatchers.Add(item);

    /// <summary>
    /// Ends what <see cref="WatchMotion"/> started.
    /// </summary>
    /// <param name="item">The thing.</param>
    public void UnwatchMotion(Ticking item) => _ = _motionWatchers.Remove(item);

    private void SetReduceMotion(bool value)
    {
        if (_reduceMotion != value)
        {
            _reduceMotion = value;

            // The animated images stop on the frame they show, or go on from it (design §5.0.4, "When it stops").
            window.CachedImages.MotionChanged(window);

            // From the end, so that one that stops watching here skips none.
            for (int i = _motionWatchers.Count - 1; i >= 0; i--)
            {
                if (i < _motionWatchers.Count)
                {
                    _motionWatchers[i].ReduceMotionChanged();
                }
            }
        }
    }
}
