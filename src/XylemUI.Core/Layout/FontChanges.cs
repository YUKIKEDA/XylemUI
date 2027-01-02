using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// What the UI thread does when the OS's fonts change (design §4.5, "OS のフォントの変化"): the text of every tree is measured again
/// in its next frame, every window builds its display lists again, and the fonts the OS no longer has are closed once every window
/// that draws has drawn a frame after the change.
/// </summary>
/// <remarks>
/// A hidden or minimized window draws nothing and is not waited for: its kept lists are dropped at the change and built again before
/// it next draws. A window that closes is not waited for either. With no window that draws, the fonts are closed at the end of the
/// change's work.
/// <para>
/// It also closes the contents of the fonts the provider opened that were not read for 30 seconds (design §4.5, "使っていないフォントを
/// 閉じる"): up to 10 at a time on the UI thread when no window waits for a frame, and one at the end of a frame when that has not
/// happened for 30 seconds. A timer looks every 10 seconds while such a font is open; a frame arms it again.
/// </para>
/// </remarks>
internal sealed class FontChanges : IDisposable
{
    private readonly IFontProvider _fonts;
    private readonly GlyphIntercepts _intercepts;
    private readonly Action _onChanged;

    // The windows of the UI thread that draw with these text tools, and how many of them have yet to draw after the last change.
    private readonly List<WindowFrames> _windows = [];

    // The number of changes so far, which what lists the fonts reads (the font picker's families and samples, design §4.5).
    private readonly Signal<int> _changes = Signal.Create(0);

    // The list a closing of fonts that were not used fills, made with room for the most a look closes so that no closing grows it
    // (it grew from 0 to 16 on the first look, 296 B), and then the closing's state: the UI thread's context the timer posts
    // to, the timer, whether it is armed, when the UI thread last had no work, and whether frames close one font each.
    private readonly List<Font> _closed = new(FontCloser.MostWhenIdle);
    private int _waiting;
    private SynchronizationContext? _ui;
    private ITimer? _timer;
    private bool _armed;
    private long _lastIdle;
    private bool _inFrames;

    /// <summary>
    /// Initializes a new instance of the <see cref="FontChanges"/> class, which follows the provider's changes until it is disposed.
    /// </summary>
    /// <param name="fonts">The provider of the UI thread's fonts.</param>
    /// <param name="intercepts">The outlines the underlines skip, which hold fonts by their id.</param>
    public FontChanges(IFontProvider fonts, GlyphIntercepts intercepts)
    {
        _fonts = fonts;
        _intercepts = intercepts;
        _onChanged = OnChanged;
        fonts.FontsChanged += _onChanged;
        _lastIdle = Time.GetTimestamp();
    }

    /// <summary>
    /// Gets or sets the clock of the closing of fonts that were not used; the system's unless a test sets its own before the first
    /// frame.
    /// </summary>
    internal TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets a value indicating whether each frame closes one font, as it does when the UI thread had no work for 30 seconds.
    /// </summary>
    internal bool ClosesInFrames => _inFrames;

    /// <summary>
    /// Gets the number of windows that have yet to draw a frame after the last change before the fonts it retired are closed.
    /// </summary>
    internal int Waiting => _waiting;

    /// <summary>
    /// Gets the number of changes the provider has raised: a computation that lists the fonts reads it, so that it lists them again
    /// after a change, also while it is shown (the font picker, design §4.5, "OS のフォントの変化").
    /// </summary>
    internal IReadOnlySignal<int> Changes => _changes;

    /// <summary>
    /// Gets the number of changes the provider has raised, without following it.
    /// </summary>
    internal int Count => _changes.Peek();

    /// <summary>
    /// Counts a window that draws with the text tools, from when it is connected until it closes.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    public void Attach(WindowFrames frames) => _windows.Add(frames);

    /// <summary>
    /// Stops counting a window that closed; one that had yet to draw after a change is no longer waited for.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    public void Detach(WindowFrames frames)
    {
        if (_windows.Remove(frames) && frames.FontsPending)
        {
            Drew(frames);
        }
    }

    /// <summary>
    /// Notes that a window drew its first frame after the change, or stopped drawing: the last one closes the retired fonts.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    public void Drew(WindowFrames frames)
    {
        frames.FontsPending = false;
        if (--_waiting == 0)
        {
            CloseRetired();
        }
    }

    /// <summary>
    /// Notes the end of a window's frame, on the UI thread: closes one font that was not used when frames do (design §4.5, "動き続ける
    /// アプリ"), and arms the timer that looks for fonts to close.
    /// </summary>
    public void Framed()
    {
        if (_fonts is not IRetiringFontProvider)
        {
            return;
        }

        _ui ??= SynchronizationContext.Current;
        if (_inFrames && !CloseUnused(1))
        {
            _inFrames = false;
        }

        if (!_armed)
        {
            Arm();
        }
    }

    /// <summary>
    /// Looks for fonts to close, as the timer does on the UI thread: up to 10 when no window waits for a frame, and otherwise makes
    /// frames close them when the UI thread has had no such time for 30 seconds.
    /// </summary>
    internal void LookForUnused()
    {
        _armed = false;

        // Only a frame a window will run keeps the UI thread busy: a hidden or minimized window waits for none (review B1 of PR
        // #2304).
        bool busy = false;
        foreach (WindowFrames frames in _windows)
        {
            busy |= frames.RunsRequestedFrame;
        }

        bool open;
        if (busy)
        {
            _inFrames = Time.GetElapsedTime(_lastIdle) >= FontCloser.Unused;
            open = true;
        }
        else
        {
            _lastIdle = Time.GetTimestamp();
            _inFrames = false;
            open = CloseUnused(FontCloser.MostWhenIdle);
        }

        if (open)
        {
            Arm();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _fonts.FontsChanged -= _onChanged;
        _timer?.Dispose();
        _timer = null;
    }

    private void Arm()
    {
        _armed = true;
        if (_timer is null)
        {
            // The UI thread has been busy only since the first frame.
            _lastIdle = Time.GetTimestamp();
            _timer = Time.CreateTimer(static state => ((FontChanges)state!).Rang(), this, FontCloser.Every, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _timer.Change(FontCloser.Every, Timeout.InfiniteTimeSpan);
        }
    }

    // The timer may ring on another thread: the look runs on the UI thread.
    private void Rang()
    {
        if (_ui is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((FontChanges)state!).LookForUnused(), this);
            return;
        }

        LookForUnused();
    }

    // Closes up to `most` fonts that were not used, and makes the rasterizers of each atlas forget their faces, once an atlas (the
    // windows of an app share one, a headless window has its own); returns whether a font that can be closed is still open. It runs
    // in a frame when the UI thread is busy, so it allocates nothing.
    private bool CloseUnused(int most)
    {
        var retiring = (IRetiringFontProvider)_fonts;
        bool open = retiring.CloseUnused(_closed, most);
        if (_closed.Count > 0)
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                if (!AtlasOfAnEarlierWindow(i))
                {
                    _windows[i].Atlas.ForgetFaces(_closed);
                }
            }

            _closed.Clear();
        }

        return open;
    }

    // Whether a window before the i-th has the i-th's atlas.
    private bool AtlasOfAnEarlierWindow(int i)
    {
        GlyphAtlas atlas = _windows[i].Atlas;
        for (int j = 0; j < i; j++)
        {
            if (_windows[j].Atlas == atlas)
            {
                return true;
            }
        }

        return false;
    }

    // On the UI thread, once for each change the provider raises.
    private void OnChanged()
    {
        ChangeLog? log = DevToolsSupport.IsSupported ? ChangeLog.Current : null;
        ChangeSource before = log?.Enter(ChangeSource.Fonts) ?? ChangeSource.None;
        try
        {
            FontGeneration.NoteSystemChange();
            AppFonts.MeasureAllAgain();
            _changes.Set(_changes.Peek() + 1);

            // A change during the wait for the last waits again: the fonts it retired join the ones before.
            _waiting = 0;
            foreach (WindowFrames frames in _windows)
            {
                frames.FontsPending = frames.NoteFontsChanged();
                if (frames.FontsPending)
                {
                    _waiting++;
                }
            }
        }
        finally
        {
            log?.Leave(before);
        }

        if (_waiting == 0)
        {
            CloseRetired();
        }
    }

    // The glyphs of the atlases, the rasterizers' faces, the outlines, and then the fonts (design §4.5, "フォントを持つ物と、閉じた後も
    // 安全な形").
    private void CloseRetired()
    {
        if (_fonts is not IRetiringFontProvider retiring || retiring.Retired.Count == 0)
        {
            return;
        }

        IReadOnlyCollection<Font> retired = retiring.Retired;
        for (int i = 0; i < _windows.Count; i++)
        {
            // The windows of an app share one atlas; a headless window has its own.
            if (_windows.FindIndex(0, i, other => other.Atlas == _windows[i].Atlas) < 0)
            {
                _windows[i].Atlas.ForgetFonts(retired);
            }
        }

        _intercepts.Forget(retired);
        retiring.CloseRetired();
    }
}
