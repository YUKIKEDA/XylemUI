namespace XylemUI.Primitives;

/// <summary>
/// The blink of an editable text's caret (design §4.9): shown when it moves, then hidden and shown in turn at the OS's interval while
/// the text has the focus. The text field and the code field draw their carets with it.
/// </summary>
/// <param name="tree">The tree.</param>
/// <param name="caret">The node that draws the caret, drawn again at each turn.</param>
internal sealed class CaretTimer(UiTree tree, Handle<UiNode> caret)
{
    private static readonly SendOrPostCallback BlinkNow = static state => ((CaretTimer)state!).Blink();

    private ITimer? _timer;
    private SynchronizationContext? _ui;
    private TimeSpan _shownAt;

    /// <summary>
    /// Gets a value indicating whether the caret is shown now.
    /// </summary>
    public bool Shown { get; private set; } = true;

    /// <summary>
    /// Shows the caret again, and blinks it from now at Windows' interval while the text has the focus.
    /// </summary>
    /// <param name="focused">Whether the text has the focus.</param>
    public void Restart(bool focused)
    {
        Shown = true;
        _shownAt = tree.WindowOfPart(caret).Time.GetElapsedTime(0);
        Invalidation.Invalidate(tree, caret, ChangeKind.Color);
        if (!focused || tree.TextEditing.CaretBlink is not { } interval)
        {
            Stop();
            return;
        }

        // The timer ticks on the thread pool, and the blink posts itself to the UI thread's context: with none, the caret stays.
        _ui ??= SynchronizationContext.Current;
        if (_ui is null)
        {
            Stop();
            return;
        }

        if (_timer is null)
        {
            _timer = tree.WindowOfPart(caret).Time.CreateTimer(static state => ((CaretTimer)state!).Tick(), this, interval, interval);
        }
        else
        {
            _ = _timer.Change(interval, interval);
        }
    }

    /// <summary>
    /// Stops the blink with the caret shown.
    /// </summary>
    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        Shown = true;
    }

    // A tick of the timer, which may come on another thread: the blink runs on the UI thread.
    private void Tick()
    {
        if (SynchronizationContext.Current != _ui)
        {
            _ui!.Post(BlinkNow, this);
        }
        else
        {
            Blink();
        }
    }

    private void Blink()
    {
        if (_timer is null || !tree.Nodes.IsAlive(caret))
        {
            return;
        }

        // A tick posted before the caret was shown again is no tick of this blink. The system's timer counts on a coarser clock
        // than the timestamp and can tick a little early, so half of the interval tells the two apart.
        if (tree.TextEditing.CaretBlink is { } interval && tree.WindowOfPart(caret).Time.GetElapsedTime(0) - _shownAt < interval / 2)
        {
            return;
        }

        Shown = !Shown;
        Invalidation.Invalidate(tree, caret, ChangeKind.Color);
    }
}
