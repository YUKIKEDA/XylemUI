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
    private int _waiting;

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
    }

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

    /// <inheritdoc/>
    public void Dispose() => _fonts.FontsChanged -= _onChanged;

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
