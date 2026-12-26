using XylemUI.Text;

namespace XylemUI.Testing;

/// <summary>
/// The window tier of a headless app (design §6.0, "Headless"): the headless parts gathered into the window the window core
/// connects to, as Avalonia and GPUI give their tests half a window. It shows and is active from the start, has the
/// state, the place, and the title bar of its options, and draws text with the defaults; the app changes the first three through the core
/// (<see cref="HeadlessApp.SetVisible"/>, <see cref="HeadlessApp.SetActive"/>, <see cref="HeadlessApp.SetMaximized"/>), as an
/// OS's notices would. It counts the operations it is asked for (design §6.0.2, "ヘッドレス"). The loop stays headless: no
/// <see cref="IPlatformApp"/>.
/// </summary>
/// <param name="window">The window the tests see.</param>
/// <param name="target">What the frames draw on.</param>
/// <param name="scheduler">The frame scheduler that <see cref="HeadlessApp.PumpAndSettle"/> runs.</param>
/// <param name="pointer">The capture, the cursor, and the drags handed to the OS.</param>
/// <param name="ime">The OS's input method.</param>
/// <param name="fileDialogs">The recorder of the file dialogs the app opens.</param>
/// <param name="options">The options whose size, title, and title bar the window has.</param>
/// <param name="scale">The scale of the screen.</param>
/// <param name="screen">The one monitor, in physical pixels, whose work area is all of it.</param>
/// <param name="active">Whether the window is active from the start.</param>
internal sealed class HeadlessPlatformWindow(
    HeadlessWindow window,
    HeadlessTarget target,
    HeadlessScheduler scheduler,
    HeadlessPlatform pointer,
    HeadlessIme ime,
    HeadlessFileDialogs fileDialogs,
    WindowOptions options,
    float scale,
    Rect screen,
    bool active
) : IPlatformWindow
{
    private readonly List<HeadlessAnnouncement> _announcements = [];
    private ScreenPoint _position = options.Position ?? new ScreenPoint((int)screen.X, (int)screen.Y);

    // The size the window has or returns to, in logical pixels, and the state it returns to from the minimized one.
    private Size _normal = new(options.Width, options.Height);
    private WindowState _unminimized = options.State == WindowState.Minimized ? WindowState.Normal : options.State;
    private WindowState _state = options.State;

    // The state asked for before the window shows, which it opens in.
    private WindowState? _wanted;
    private bool _shown;

    /// <inheritdoc/>
    public IFileDialogHost FileDialogs { get; } = fileDialogs.For(window);

    /// <inheritdoc/>
    public (int Width, int Height) ClientSize => ((int)MathF.Ceiling(Size.Width * scale), (int)MathF.Ceiling(Size.Height * scale));

    /// <summary>
    /// Gets the size of the client area, in logical pixels: the screen's when the window is maximized or over the full screen.
    /// </summary>
    public Size Size => _unminimized == WindowState.Normal ? _normal : new Size(screen.Width / scale, screen.Height / scale);

    /// <inheritdoc/>
    public WindowPlacement Placement => new(_position, _normal.Width, _normal.Height, _wanted ?? _state);

    /// <inheritdoc/>
    public float ScaleFactor => scale;

    /// <inheritdoc/>
    public bool IsShowing => true;

    /// <inheritdoc/>
    public bool IsActive { get; private set; } = active;

    /// <inheritdoc/>
    public string Title => options.Title;

    /// <inheritdoc/>
    /// <remarks>
    /// The one of the options (<see cref="WindowOptions.TitleBar"/>).
    /// </remarks>
    public TitleBarKind TitleBar => options.TitleBar;

    /// <inheritdoc/>
    /// <remarks>
    /// Always <see langword="false"/>: a headless window draws no Mica, whatever <see cref="WindowOptions.Backdrop"/> is (design
    /// §6.0.2, "ヘッドレス").
    /// </remarks>
    public bool UsesMica => false;

    /// <inheritdoc/>
    public bool IsMaximized { get; private set; } = options.State == WindowState.Maximized;

    /// <summary>
    /// Gets or sets what receives whether the window is maximized, when <see cref="ToggleMaximize"/> or
    /// <see cref="SetMaximized"/> changes it: the window core's <see cref="WindowCore.SetMaximized"/>, set by the app.
    /// </summary>
    public Action<bool>? MaximizedChanged { get; set; }

    /// <summary>
    /// Gets the messages given to <see cref="Announce"/>, in order.
    /// </summary>
    public IReadOnlyList<HeadlessAnnouncement> Announcements => _announcements;

    /// <summary>
    /// Gets the number of times <see cref="Minimize"/> was called.
    /// </summary>
    public int MinimizeRequests { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="ToggleMaximize"/> was called.
    /// </summary>
    public int ToggleMaximizeRequests { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="RequestClose"/> was called.
    /// </summary>
    public int CloseRequests { get; private set; }

    /// <inheritdoc/>
    public TextRenderingParameters TextRendering => TextRenderingParameters.Default;

    /// <inheritdoc/>
    public IRenderTarget Target => target;

    /// <inheritdoc/>
    public IFrameScheduler FrameScheduler => scheduler;

    /// <inheritdoc/>
    public IPointerPlatform Pointer => pointer;

    /// <inheritdoc/>
    public ITextInputPlatform? TextInput => ime;

    /// <summary>
    /// Gets the value the window core gave <see cref="SetDarkTitleBar"/> last; <see langword="null"/> before the first.
    /// </summary>
    public bool? DarkTitleBar { get; private set; }

    /// <inheritdoc/>
    /// <remarks>
    /// No OS sends notices: the tests call the core's input and frames through the app.
    /// </remarks>
    public void Attach() => MaximizedChanged = window.Core.SetMaximized;

    /// <inheritdoc/>
    /// <remarks>
    /// The app makes its accessibility tree when a test first asks for it (<see cref="HeadlessApp.FindByRole"/>).
    /// </remarks>
    public void RootMounted() { }

    /// <inheritdoc/>
    /// <remarks>
    /// The window becomes the active one, as the OS makes it, unless it opens minimized. Its frames run from the start
    /// (<see cref="IsShowing"/>).
    /// </remarks>
    public void Show()
    {
        _shown = true;
        if (_wanted is { } wanted)
        {
            _wanted = null;
            Change(wanted);
        }

        if (_state == WindowState.Minimized)
        {
            window.Frames.SetVisible(false);
            window.ActivateNext();
        }
        else
        {
            Activate();
        }
    }

    /// <summary>
    /// Gets a value indicating whether the window closed.
    /// </summary>
    public bool IsDetached { get; private set; }

    /// <inheritdoc/>
    public void Detach()
    {
        IsDetached = true;
        MaximizedChanged = null;
        window.Closing();
    }

    /// <inheritdoc/>
    public void Activate()
    {
        if (!_shown)
        {
            return;
        }

        if (_state == WindowState.Minimized)
        {
            ChangeByUser(_unminimized);
        }

        if (!IsActive)
        {
            window.SetActiveNow(true);
        }
    }

    /// <summary>
    /// Takes that the OS made the window active or inactive.
    /// </summary>
    /// <param name="value">Whether the window is active.</param>
    public void TellActive(bool value)
    {
        IsActive = value;
        if (!IsDetached)
        {
            window.Core.SetActive(value);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It counts the request (<see cref="CloseRequests"/>), and the window is asked to close from the queue of the UI thread, as the
    /// OS's message comes from the loop.
    /// </remarks>
    public void RequestClose()
    {
        CloseRequests++;
        window.Post(() =>
        {
            if (!IsDetached)
            {
                _ = window.Core.CloseRequested();
            }
        });
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It counts the request (<see cref="MinimizeRequests"/>) and changes the state at once, as the OS does when it handles the
    /// request.
    /// </remarks>
    public void Minimize()
    {
        MinimizeRequests++;
        ChangeByUser(WindowState.Minimized);
        window.ActivateNext();
    }

    /// <inheritdoc/>
    public void Announce(string message, AnnouncePriority priority) => _announcements.Add(new HeadlessAnnouncement(message, priority));

    /// <inheritdoc/>
    public void SetState(WindowState state)
    {
        if (!_shown)
        {
            _wanted = state;
            return;
        }

        Change(state);
        if (state == WindowState.Minimized)
        {
            window.ActivateNext();
        }
        else
        {
            Activate();
        }
    }

    /// <summary>
    /// Moves the window and changes its size and its state, as the user does, and tells the core once when something changed.
    /// </summary>
    /// <param name="placement">The placement.</param>
    public void MoveTo(WindowPlacement placement)
    {
        if (placement == Placement)
        {
            return;
        }

        _position = placement.Position;
        SetNormalSize(new Size(placement.Width, placement.Height));
        Change(placement.State);
        window.Core.PlacementChanged();
    }

    /// <summary>
    /// Gives the window the size it has when it is normal.
    /// </summary>
    /// <param name="size">The size, in logical pixels.</param>
    public void SetNormalSize(Size size)
    {
        Size before = Size;
        _normal = size;
        if (Size != before)
        {
            window.SizeTo(Size);
        }
    }

    private void ChangeByUser(WindowState state)
    {
        if (_state != state)
        {
            Change(state);
            window.Core.PlacementChanged();
        }
    }

    // As the OS's window does: the size of the state, whether the frames run, and whether the window is maximized, which the full
    // screen and the minimized state leave as it was (design §6.0.2, "全画面と最小化").
    private void Change(WindowState state)
    {
        Size before = Size;
        _state = state;
        if (state != WindowState.Minimized)
        {
            _unminimized = state;
            if (Size != before)
            {
                window.SizeTo(Size);
            }
        }

        bool maximized = state == WindowState.Maximized;
        if (state is WindowState.Normal or WindowState.Maximized && IsMaximized != maximized)
        {
            IsMaximized = maximized;
            MaximizedChanged?.Invoke(maximized);
        }

        window.Frames.SetVisible(state != WindowState.Minimized);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It counts the request (<see cref="ToggleMaximizeRequests"/>) and changes the state at once, as the OS does when it handles
    /// the request.
    /// </remarks>
    public void ToggleMaximize()
    {
        ToggleMaximizeRequests++;
        SetMaximized(!IsMaximized);
    }

    /// <summary>
    /// Maximizes or restores the window, as the OS does, and tells <see cref="MaximizedChanged"/> when the state changed.
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    public void SetMaximized(bool maximized)
    {
        if (IsMaximized != maximized)
        {
            ChangeByUser(maximized ? WindowState.Maximized : WindowState.Normal);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The headless window keeps the value, which <see cref="HeadlessApp.DarkTitleBar"/> shows.
    /// </remarks>
    public void SetDarkTitleBar(bool dark) => DarkTitleBar = dark;

    /// <inheritdoc/>
    /// <remarks>
    /// The app owns the renderer behind the target, and disposes it after the core. Another window becomes active when this one was.
    /// </remarks>
    public void Dispose() => window.Gone();
}
