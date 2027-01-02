using System.Numerics;
using TerraFX.Interop.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The window tier of the Windows host (design §6.0): a <see cref="Win32Window"/>, its UIA provider (<see cref="Win32Accessibility"/>),
/// the <see cref="D3D11Renderer"/> that draws into it, the frame scheduler whose clock is the renderer's swap chain, and the OS's
/// input method (<see cref="TsfTextInput"/>). The window core sees the renderer as its target and the scheduler, and nothing of the
/// clock.
/// </summary>
/// <remarks>
/// It belongs to the UI thread. It makes its parts in the order the design gives (window, provider, renderer, clock, TSF), and
/// disposes them in the order the desktop window had: TSF lets go of the window before it is destroyed, the provider goes before
/// the window, and the loop stops waiting on the clock before the renderer closes it. The window's <c>WM_SETTINGCHANGE</c>,
/// <c>WM_SYSCOLORCHANGE</c>, and <c>WM_DWMCOLORIZATIONCOLORCHANGED</c> read the app tier's settings again
/// (<see cref="Win32PlatformSettings"/>, design §6.0, "OS settings"), which tell the window cores themselves.
/// </remarks>
internal sealed class Win32PlatformWindow : IPlatformWindow
{
    // The first build of Windows 11 that draws the system backdrop (DWMWA_SYSTEMBACKDROP_TYPE), version 22H2.
    private const int MicaBuild = 22621;

    private readonly WindowCore _core;
    private readonly Win32FrameScheduler? _frames;
    private readonly Win32Graphics? _graphics;
    private TsfTextInput? _textInput;
    private Win32Accessibility? _accessibility;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32PlatformWindow"/> class: makes the window, hidden, binds its setting
    /// messages to <paramref name="settings"/> and reads them again once, for a change no window received, makes its UIA provider,
    /// then makes the renderer at the client size, sets the swap chain as the clock of the window's frame
    /// scheduler, and makes the input method. What
    /// was made is disposed when a later step throws.
    /// </summary>
    /// <remarks>
    /// The window shows when <see cref="Show"/> is called, after its first frame was presented, as Flutter's Windows runner shows
    /// its window from the first frame's callback (Issue #907). The UIA provider answers the window's <c>WM_GETOBJECT</c> from
    /// before the window shows, and the first answer makes the tree's accessibility tree (design §4.4.1).
    /// </remarks>
    /// <param name="core">The window core, whose tree the provider reads.</param>
    /// <param name="settings">The app tier's settings, which the window's setting messages read again.</param>
    /// <param name="title">The title bar's text.</param>
    /// <param name="width">The width of the client area, in logical pixels; rounded to physical ones.</param>
    /// <param name="height">The height of the client area, in logical pixels; rounded to physical ones.</param>
    /// <param name="wrapTarget">
    /// Makes the target the core draws on from the renderer, for the end-to-end benchmark, which times the draw and the present
    /// through it (Issue #933); <see langword="null"/> for the renderer itself.
    /// </param>
    /// <param name="titleBar">Who draws the title bar, which the window reports (<see cref="TitleBar"/>).</param>
    /// <param name="backdrop">What the window shows behind its tree: with <see cref="WindowBackdrop.Mica"/> from build 22621 on,
    /// the OS's material behind a composition swap chain, which the window reports (<see cref="UsesMica"/>).</param>
    /// <param name="graphics">The host's device, which the window's renderer borrows; <see langword="null"/> for a renderer with a
    /// WARP device of its own, for the tests.</param>
    /// <param name="position">The window's corner, in physical pixels of the virtual screen; <see langword="null"/> for where
    /// Windows puts it.</param>
    /// <param name="state">How the window is shown at first.</param>
    /// <param name="owner">The window that owns the window; <see langword="null"/> for a top-level one.</param>
    /// <param name="sizeLimits">The smallest and the largest size of the client area, which the size is inside.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the renderer could not be
    /// made.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="titleBar"/> is neither <see cref="TitleBarKind.System"/> nor
    /// <see cref="TitleBarKind.Custom"/>, or <paramref name="backdrop"/> is neither <see cref="WindowBackdrop.Solid"/> nor
    /// <see cref="WindowBackdrop.Mica"/>.</exception>
    [UiThreadOnly]
    public Win32PlatformWindow(
        WindowCore core,
        Win32PlatformSettings settings,
        string title,
        float width,
        float height,
        Func<IRenderTarget, IRenderTarget>? wrapTarget = null,
        TitleBarKind titleBar = TitleBarKind.System,
        WindowBackdrop backdrop = WindowBackdrop.Solid,
        Win32Graphics? graphics = null,
        ScreenPoint? position = null,
        WindowState state = WindowState.Normal,
        Win32Window? owner = null,
        WindowSizeLimits sizeLimits = default
    )
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(title);

        // Checked here, before the native window exists, so nothing is made: the benchmark's scene and the tests make the window
        // directly, not through Win32PlatformApp.OpenWindow, and a window must not report a title bar it does not draw.
        if (titleBar is not (TitleBarKind.System or TitleBarKind.Custom))
        {
            throw new ArgumentOutOfRangeException(nameof(titleBar), titleBar, "The title bar is not one of the TitleBarKind values.");
        }

        if (backdrop is not (WindowBackdrop.Solid or WindowBackdrop.Mica))
        {
            throw new ArgumentOutOfRangeException(nameof(backdrop), backdrop, "The backdrop is not one of the WindowBackdrop values.");
        }

        // Windows draws the system backdrop from build 22621; before it, a Mica window is drawn with the theme's color (design
        // §6.0.2, "使う時").
        bool mica = backdrop == WindowBackdrop.Mica && ReadsSystemBackdrop();

        _core = core;
        _graphics = graphics;
        Title = title;
        TitleBar = titleBar;
        try
        {
            Window = new Win32Window(title, width, height, titleBar, mica, position, state, owner, sizeLimits) { IsTool = core.IsTool };
            Window.SettingsMessageReceived = settings.ReadAgain;
            var fileDialogs = new Win32FileDialogs(Window);
            FileDialogs = fileDialogs;
            Window.DestroyDeferral = fileDialogs.DeferDestroy;

            // The settings were read when the app was made; a message that came before the window existed reached no window.
            settings.ReadAgain();
            _accessibility = new Win32Accessibility(Window, core.UiWindow);
            Window.Accessibility = _accessibility;
            (int pixelWidth, int pixelHeight) = Window.ClientSize;
            Renderer = graphics is null
                ? D3D11Renderer.Create(Window.Handle, pixelWidth, pixelHeight, useWarp: true, composed: Window.UsesMica)
                : graphics.CreateRenderer(this, Window.Handle, pixelWidth, pixelHeight, composed: Window.UsesMica);

            // A composition swap chain that could not be made leaves the window opaque: no Mica, and the theme's color (design
            // §6.0.2, "寿命"). A renderer made while the device is lost has no swap chain yet: the window keeps the Mica it asked for
            // until the renderer is made again, which tells (DeviceRecreated).
            UsesMica = Renderer.IsLost ? Window.UsesMica : Renderer.IsComposed;
            if (Window.UsesMica && !UsesMica)
            {
                Window.StopMica();
            }

            Renderer.TextRendering = Window.TextRendering;
            Target = wrapTarget is null ? Renderer : wrapTarget(Renderer);

            // The frames are paced by the swap chain, and each starts late (design §2.11, "Frames that start late").
            _frames = Win32MessageLoop.AddFrameScheduler();
            Window.Frames = _frames;
            UseSwapChainClock();
            Renderer.SwapChainReplaced = SwapChainReplaced;

            // The OS's input method through TSF (design §4.7); without it, the fields take WM_CHAR's committed text (§4.9).
            _textInput = TsfTextInput.TryCreate(Window);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets the Win32 window.
    /// </summary>
    public Win32Window Window { get; } = null!;

    /// <inheritdoc/>
    public IFileDialogHost FileDialogs { get; } = null!;

    /// <summary>
    /// Gets the renderer.
    /// </summary>
    public D3D11Renderer Renderer { get; } = null!;

    /// <inheritdoc/>
    public (int Width, int Height) ClientSize => Window.ClientSize;

    /// <inheritdoc/>
    public float ScaleFactor => Window.ScaleFactor;

    /// <inheritdoc/>
    public bool IsShowing => Window.IsShowing;

    /// <inheritdoc/>
    public bool IsActive => Window.IsActive;

    /// <inheritdoc/>
    public string Title { get; }

    /// <inheritdoc/>
    public TitleBarKind TitleBar { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// Read again when the renderer is made again after a loss of the device: a composition swap chain that could not be made then
    /// leaves the window opaque (design §5.0.2, "作り直す形").
    /// </remarks>
    public bool UsesMica { get; private set; }

    /// <summary>
    /// Gets or sets what tells whether Windows draws the system backdrop: build 22621 or later. A test seam: the tests set one that
    /// answers false, to run the path of a Mica window on an earlier build on the machine they have.
    /// </summary>
    internal static unsafe delegate* managed<bool> SystemBackdropSupported { get; set; } = &IsMicaBuild;

    /// <inheritdoc/>
    public bool IsMaximized => Window.IsMaximized;

    /// <inheritdoc/>
    public WindowPlacement Placement => Window.Placement;

    /// <inheritdoc/>
    public WindowSizeLimits SizeLimits => Window.SizeLimits;

    /// <inheritdoc/>
    public TextRenderingParameters TextRendering => Window.TextRendering;

    /// <inheritdoc/>
    /// <remarks>
    /// The renderer, unless the constructor was given a function that wraps it.
    /// </remarks>
    public IRenderTarget Target { get; } = null!;

    /// <inheritdoc/>
    public IFrameScheduler FrameScheduler => Frames;

    /// <summary>
    /// Gets the window's frame scheduler as its own type, for the tests and the benchmarks' counts.
    /// </summary>
    internal Win32FrameScheduler Frames => _frames!;

    /// <inheritdoc/>
    public IPointerPlatform Pointer => Window;

    /// <inheritdoc/>
    public ITextInputPlatform? TextInput => _textInput;

    /// <inheritdoc/>
    public void Attach()
    {
        WindowInput input = _core.Input;
        WindowFrames frames = _core.Frames;
        _accessibility!.Input = input;
        Window.PointerInputReceived = input.Handle;
        Window.KeyInputReceived = input.Handle;
        Window.TextInputReceived = input.Handle;
        Window.ActivationChanged = _core.SetActive;
        Window.KeyboardTaken = _core.UiWindow.Focus.WindowTookKeyboard;
        Window.Destroying = _core.UiWindow.CloseNativeViews;
        _core.UiWindow.TakeKeyboard = Window.TakeKeyboard;
        _core.UiWindow.ReadNativeKey = Window.ReadNativeViewKey;
        Window.MaximizedChanged = _core.SetMaximized;
        Window.PlacementChanged = _core.PlacementChanged;

        // A window whose tree draws its title bar answers the OS's hit test with the tree's marks, and the input over its buttons
        // passes a modal popup's backdrop (design §6.0.2, "当たり判定", "クライアント領域でない所の入力").
        Window.WindowControlHitTest = _core.HitTestWindowControl;
        Window.WindowControlInputReceived = input.HandleWindowControlInput;

        // No frames while the window is hidden or minimized (design §2.11); the core gave the frames the value now.
        Window.VisibilityChanged = frames.SetVisible;

        // Drags from the OS come in as drags of the app (design §7, "Drag and drop").
        Window.ExternalDrops = input;

        // A touchpad's interaction begins: the frames poll its viewport while it goes on (design §7, "Touch and pen", I1c).
        Window.GestureFrameNeeded = frames.RequestFrame;
        Window.NativeViewHitTest = input.IsOverNativeView;
        Window.SynchronousRender = Render;
        Window.TextRenderingChanged += OnTextRenderingChanged;
        Window.CloseRequested = _core.CloseRequested;
        Window.Closed += OnClosed;
    }

    /// <inheritdoc/>
    public void Detach()
    {
        if (Window is null)
        {
            return;
        }

        Window.Closed -= OnClosed;
        Window.CloseRequested = null;
        Window.TextRenderingChanged -= OnTextRenderingChanged;
        Window.SettingsMessageReceived = null;
        Window.SynchronousRender = null;
        Window.PointerInputReceived = null;
        Window.KeyInputReceived = null;
        Window.ExternalDrops = null;
        Window.TextInputReceived = null;
        Window.ActivationChanged = null;
        Window.KeyboardTaken = null;
        Window.Destroying = null;
        _core.UiWindow.TakeKeyboard = null;
        _core.UiWindow.ReadNativeKey = null;
        Window.MaximizedChanged = null;
        Window.PlacementChanged = null;
        Window.WindowControlHitTest = null;
        Window.WindowControlInputReceived = null;
        Window.VisibilityChanged = null;
        Window.GestureFrameNeeded = null;
        Window.NativeViewHitTest = null;
    }

    /// <inheritdoc/>
    public void RootMounted() => _accessibility?.StartIfAsked();

    /// <inheritdoc/>
    /// <remarks>
    /// <c>ShowWindow</c> with <c>SW_SHOW</c>, which activates the window, as the window was shown before its renderer until Issue
    /// #907. The notices are bound by then: the activation reaches the core's input, and a size change of the show (the first
    /// <c>ShowWindow</c> of a process takes the show command its starter gave, maximized for one) runs the synchronous resize path.
    /// </remarks>
    public void Show() => Window.Show();

    /// <inheritdoc/>
    public void Activate() => Window.Activate();

    /// <inheritdoc/>
    public void BringToFront() => Window.BringToFront();

    /// <inheritdoc/>
    public bool HearsAnnouncements => _accessibility?.HearsAnnouncements == true;

    /// <inheritdoc/>
    public void Announce(string message, AnnouncePriority priority) => _accessibility?.Announce(message, priority);

    /// <inheritdoc/>
    public void SetState(WindowState state) => Window.SetState(state);

    /// <inheritdoc/>
    public void SetSizeLimits(WindowSizeLimits limits) => Window.SetSizeLimits(limits);

    /// <inheritdoc/>
    public void SetEnabled(bool enabled) => Window.SetEnabled(enabled);

    /// <inheritdoc/>
    public Vector2 ClientToScreen(Vector2 clientPoint) => Window.ToScreen(clientPoint);

    /// <inheritdoc/>
    public Vector2 ScreenToClient(Vector2 screenPoint) => Window.ToClient(screenPoint);

    /// <inheritdoc/>
    public void RequestClose() => Window.RequestClose();

    /// <inheritdoc/>
    public void Minimize() => Window.Minimize();

    /// <inheritdoc/>
    public void ToggleMaximize() => Window.ToggleMaximize();

    /// <inheritdoc/>
    /// <remarks>
    /// Sets <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c> (20), which builds from 22000 take (Microsoft's "DWMWINDOWATTRIBUTE"); spike #888
    /// read the value back and saw the bar turn <c>#1E2024</c> on Windows 11 26300 (design §13.2, "題名の棒").
    /// </remarks>
    /// <exception cref="InvalidOperationException"><c>DwmSetWindowAttribute</c> failed; the result is in
    /// <see cref="Exception.HResult"/>.</exception>
    public unsafe void SetDarkTitleBar(bool dark)
    {
        // The call reads the local value, whose size it is given.
        BOOL value = dark ? BOOL.TRUE : BOOL.FALSE;
        int result = DwmSetWindowAttribute(Window.Hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &value, (uint)sizeof(BOOL));
        Com.ThrowIfFailed(result, "DwmSetWindowAttribute");
    }

    /// <summary>
    /// Takes the notices back from the core and the settings, lets TSF go of the window, takes the provider out, destroys the window,
    /// takes the window out of the loop's wait, and releases the renderer, which happens also when a step before it throws. A second
    /// call does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // The other windows' frames go on after this one: the loop does not wait on for a window that a step threw for.
        try
        {
            DisposeWindow();
        }
        finally
        {
            // The frame clock is the swap chain's object, which the renderer closes: the loop stops waiting for it first.
            _frames?.Dispose();
            if (Renderer is not null)
            {
                _graphics?.Forget(Renderer);
                Renderer.Dispose();
            }
        }
    }

    /// <summary>
    /// Takes the frame clock off the renderer's waitable object, which the renderer closes next, and has the window's frames wait
    /// for the renderer to be made again (design §5.0.2, "作り直しの時と回数"): the device was lost.
    /// </summary>
    internal void DeviceLost()
    {
        _frames?.SetFrameClock(default);
        _core.Frames.TargetLost();
    }

    /// <summary>
    /// Gives the frame clock the new swap chain's waitable object, falls back to the opaque window when the composition swap chain
    /// could not be made again, and has the window draw everything again (design §5.0.2, "作り直す形", step 3, "描き直し").
    /// </summary>
    internal void DeviceRecreated()
    {
        UseSwapChainClock();
        bool mica = UsesMica;
        UsesMica = Renderer.IsComposed;
        if (mica && !UsesMica)
        {
            Window.StopMica();
            _core.Surface.StopMica();
        }

        _core.Frames.TargetRecreated();
    }

    private void UseSwapChainClock() =>
        _frames?.SetFrameClock((HANDLE)Renderer.FrameLatencyWaitableObject, Renderer.TryReadLastRefresh, Renderer.RefreshRate);

    // A native view moved the window to another swap chain (design §5.0.6). A frame that still waited for its present was drawn for
    // the one before: the clock drops it, and the next frame draws everything again.
    private void SwapChainReplaced()
    {
        bool waiting = Frames.IsPresentWaiting;
        UseSwapChainClock();
        if (waiting)
        {
            _core.Frames.PresentDropped();
        }
    }

    private static bool IsMicaBuild() => OperatingSystem.IsWindowsVersionAtLeast(10, 0, MicaBuild);

    private static unsafe bool ReadsSystemBackdrop() => SystemBackdropSupported();

    // The order of the design (§6.0, "What the host owns"), as the desktop window before row PL1 disposed its parts.
    private void DisposeWindow()
    {
        if (Window is not null)
        {
            Detach();

            // TSF lets go of the window before it is destroyed: an AssociateFocus on a destroyed window fails (spike #510).
            _core.UiWindow.SetTextInput(null);
            _textInput?.Dispose();
            _textInput = null;

            // The provider goes first: a WM_GETOBJECT while the window is destroyed gets Windows' default.
            Window.Accessibility = null;
            _accessibility?.Dispose();
            _accessibility = null;
            Window.Dispose();
        }
    }

    /// <summary>
    /// Gets or sets what waits for DWM's next composition after the synchronous resize path presented (design §2.11.1, "画面に出る時期",
    /// row RS1): <c>DwmFlush</c>. The tests count the calls through it.
    /// </summary>
    internal Action WaitForComposition { get; set; } = FlushComposition;

    // The synchronous resize path (design §2.11.1): the swap chain takes the new size, then the core runs the frame at once at the
    // size in logical pixels. The division is the host's: the core does not read the window's scale. When the frame presented, the
    // size message does not return before DWM's next composition, so that the window's next size change comes after the
    // composition that shows this frame; otherwise DWM shows the window at the new size with the last frame drawn for the size
    // before. The composition showed the present, so the frame clock takes the signal the present owes at once (design §2.11,
    // "Presents that did not wait").
    private void Render(Win32Window window, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        // The GPU is waited for before the buffers take the new size and before the new size's present, 100 ms in all from here
        // (design §2.11, "同期のリサイズ"); a frame drawn and not presented is dropped. Past the limit the frame is not presented,
        // and the next frame draws it again.
        Win32FrameScheduler frames = Frames;
        frames.BeginResize();
        bool dropped;
        try
        {
            _ = frames.WaitForGpuInResize(Renderer.LastFrameDoneEvent);
            Renderer.Resize(width, height);
            float scale = window.ScaleFactor;
            int presents = _core.Frames.PresentCount;
            _core.Resize(new Size(width / scale, height / scale), scale);
            if (_core.Frames.PresentCount != presents)
            {
                WorkKind waiting = UiWork.Pause();
                WaitForComposition();
                UiWork.Resume(waiting);
                frames.TakeOwedSignals();
            }
        }
        finally
        {
            dropped = frames.EndResize();
        }

        if (dropped)
        {
            _core.Frames.PresentDropped();
        }
    }

    // The result is not read: DwmFlush returns early or fails when DWM composes nothing (the display asleep), and the frame is
    // presented either way.
    private static void FlushComposition() => _ = DwmFlush();

    private void OnTextRenderingChanged(object? sender, EventArgs e)
    {
        Renderer.TextRendering = Window.TextRendering;
        _core.TextRenderingChanged(Window.TextRendering);
    }

    // The window is gone: no frame may draw into its swap chain, and what the root function made goes with it.
    private void OnClosed(object? sender, EventArgs e) => _core.WindowClosed();
}
