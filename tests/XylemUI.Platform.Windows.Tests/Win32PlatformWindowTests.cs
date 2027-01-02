using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The window tier of the Windows host (row PL1, design §6.0): the window paired with its renderer, whose swap chain is the loop's
// frame clock; the notices it binds to the window core; the synchronous resize; the setting messages, which read the app tier's
// settings again; what its disposal takes back; the request to close; and several windows of one host (the MW1 part). The windows are
// hidden, on WARP, and no loop runs: the messages are sent, so they run before SendMessageW returns, and the test dispatches the one
// RequestClose posts.
[Collection(UiThreadGroup.Name)]
public sealed partial class Win32PlatformWindowTests(UiThreadFixture ui)
{
    private const uint ResizeFlags = (uint)(SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE);

    /// <summary>
    /// Opening a window pairs it with a renderer and sets the renderer's swap chain as the clock of the window's frame scheduler, one
    /// of those the loop waits for; the window's target is the renderer. Disposing it takes the scheduler out of the loop's wait
    /// (design §6.0, "The frame clock and the scheduler"; §6.0.1, "フレームの段").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window core, not connected.
    ///
    /// Steps:
    /// - Open a hidden window on WARP for it; read the handle its scheduler waits on, and how many schedulers the loop has. Dispose
    ///   the window; read the number again.
    ///
    /// Expected:
    /// - While the window is open, its scheduler waits on the renderer's frame latency waitable object. The loop has one scheduler
    ///   less after.
    /// - The window's target is its renderer. The core gets the window's scheduler, which is not the loop's own.
    /// </remarks>
    [Fact]
    public void Open_SetsTheSwapChainAsTheClock_DisposeLeavesTheLoopsWait() =>
        ui.Invoke(() =>
        {
            using var settings = new Win32PlatformSettings();
            using var core = new WindowCore(null, settings, null, null, null, null);
            var window = new Win32PlatformWindow(core, settings, "clock", 200, 100);
            HANDLE clock = (HANDLE)window.Renderer.FrameLatencyWaitableObject;
            Win32FrameScheduler scheduler = window.Frames;
            HANDLE during = scheduler.WaitHandle;
            bool targetIsRenderer = ReferenceEquals(window.Renderer, window.Target);
            bool coreGetsIt = ReferenceEquals(scheduler, window.FrameScheduler);
            bool isLoopsOwn = ReferenceEquals(scheduler, Win32MessageLoop.FrameScheduler);
            int openClocks = Win32MessageLoop.Clocks.Count;

            window.Dispose();
            int closedClocks = Win32MessageLoop.Clocks.Count;

            Assert.Equal(clock, during);
            Assert.Equal(openClocks - 1, closedClocks);
            Assert.True(targetIsRenderer);
            Assert.True(coreGetsIt);
            Assert.False(isLoopsOwn);
        });

    /// <summary>
    /// A host given a function that wraps the renderer gives the core what the function made from the window's renderer, and the
    /// core's first frame and the frame of a size change draw and present through it (Issue #933, the seam of the end-to-end
    /// benchmark).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, given a function that wraps the renderer in a target that counts its draws and
    ///   presents and passes them on.
    ///
    /// Steps:
    /// - Open a hidden window for a core; connect, attach, and mount a box. Read the counts. Resize the window to 360 x 240 with
    ///   <c>SetWindowPos</c>; read the counts again.
    ///
    /// Expected:
    /// - The function was called once, with the window's renderer, and the window's target is what it made.
    /// - After the mount, one draw and one present; after the size change, two of each.
    /// </remarks>
    [Fact]
    public void OpenWindow_WithAWrapper_TheCoreDrawsAndPresentsThroughIt() =>
        ui.Invoke(() =>
        {
            var wrapped = new List<IRenderTarget>();
            CountingTarget? counting = null;
            using var app = new Win32PlatformApp
            {
                UseWarp = true,
                WrapTarget = target =>
                {
                    wrapped.Add(target);
                    return counting = new CountingTarget(target);
                },
            };
            using var atlas = new GlyphAtlas(app.CreateRasterizer, threads: 1);
            using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null, null);
            var spec = new WindowSpec
            {
                Title = "wrapped",
                Width = 200,
                Height = 100,
            };
            var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
            core.Connect(window, atlas, Color.FromRgb(0xFFFFFF));
            window.Attach();
            (int width, int height) = window.ClientSize;
            float scale = window.ScaleFactor;
            core.Mount(Elements.Box, null, default, "Win32PlatformWindowTests", new Size(width / scale, height / scale), scale);
            (int Draws, int Presents) mounted = (counting!.Draws, counting.Presents);

            Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, ResizeFlags));

            IRenderTarget only = Assert.Single(wrapped);
            Assert.Same(window.Renderer, only);
            Assert.Same(counting, window.Target);
            Assert.Equal((1, 1), mounted);
            Assert.Equal((2, 2), (counting.Draws, counting.Presents));
        });

    /// <summary>
    /// Attach binds the window's notices to the core (design §6.0, "The window and its notices"): the input and the
    /// accessibility adapter's actions to the core's input, the drops from the OS to it, the touchpad's frames to the core's
    /// frames, and the activation; the core's tree has the window's input method.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box.
    ///
    /// Steps:
    /// - Read what the window's notices are bound to. Send <c>WM_ACTIVATE</c> with <c>WA_ACTIVE</c>, then with
    ///   <c>WA_INACTIVE</c>, reading the tree's activation after each. Cancel the window's frame, then raise the touchpad's
    ///   <c>GestureFrameNeeded</c>. Read a key a native view reports, a <c>WM_KEYDOWN</c> of K, through the tree's window.
    ///
    /// Expected:
    /// - The pointer's, the keys', and the text's handlers are the core's input's, the drops go to the core's input, and the
    ///   adapter's input is the core's. The tree's input method is the window's.
    /// - The tree is active after the first message and not after the second.
    /// - The window's scheduler holds a frame after the touchpad's notice.
    /// - The native view's key is read by the window, as a down of K.
    /// </remarks>
    [Fact]
    public void Attach_BindsTheWindowsNoticesToTheCore() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                Win32Window native = window.Window;
                _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_ACTIVE, 0);
                bool activeAfterFirst = core.Tree.MainWindow.Focus.IsWindowActive;
                _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_INACTIVE, 0);
                bool activeAfterSecond = core.Tree.MainWindow.Focus.IsWindowActive;
                window.Frames.CancelFrame();
                native.GestureFrameNeeded!();
                bool frameAsked = window.Frames.HasPendingFrame;
                window.Frames.CancelFrame();
                KeyInput? key = core.Tree.MainWindow.ReadNativeKey?.Invoke(WM.WM_KEYDOWN, 'K', 0x250001);

                Assert.Same(core.Input, native.PointerInputReceived!.Target);
                Assert.Same(core.Input, native.KeyInputReceived!.Target);
                Assert.Same(core.Input, native.TextInputReceived!.Target);
                Assert.Same(core.Input, native.ExternalDrops);
                Assert.Same(core.Input, native.Accessibility!.Input);
                Assert.Same(window.TextInput, core.Tree.MainWindow.TextInput);
                Assert.True(activeAfterFirst);
                Assert.False(activeAfterSecond);
                Assert.True(frameAsked);
                Assert.Same(native, core.Tree.MainWindow.ReadNativeKey!.Target);
                KeyInput read = Assert.NotNull(key);
                Assert.Equal((KeyEventKind.Down, Key.K), (read.Kind, read.Key));
            }
        });

    /// <summary>
    /// A size change of the window resizes the renderer, then runs the core's frame at once at the physical size divided by the
    /// scale (design §2.11.1; §6.0, "The renderer, Present, and the synchronous resize").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; no loop runs.
    ///
    /// Steps:
    /// - Resize the window to 360 x 240 with <c>SetWindowPos</c>, which sends <c>WM_SIZE</c> before it returns.
    ///
    /// Expected:
    /// - The renderer has the new client size; the frames presented again; the root node is the client size divided by the
    ///   window's scale.
    /// </remarks>
    [Fact]
    public void SizeChange_ResizesTheRenderer_ThenRunsTheFrameAtTheLogicalSize() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                int presents = core.Frames.PresentCount;

                Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, ResizeFlags));

                (int width, int height) = window.ClientSize;
                float scale = window.ScaleFactor;
                Rect root = core.Tree.Nodes.GetRef(core.RootNode).Layout.Rect;
                Assert.Equal((width, height), (window.Renderer.Width, window.Renderer.Height));
                Assert.True(core.Frames.PresentCount > presents);
                Assert.Equal((width / scale, height / scale), (root.Width, root.Height));
            }
        });

    /// <summary>
    /// After a size change whose synchronous render presented, the window waits once for DWM's next composition before the size
    /// message returns; a render that presented nothing (the frames of a hidden window) does not wait (design §2.11.1, "画面に出る時期",
    /// row RS1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; no loop runs. The wait for the composition replaced by one that
    ///   counts its calls and the presents at each call.
    ///
    /// Steps:
    /// - Resize the window to 360 x 240 with <c>SetWindowPos</c>, which sends <c>WM_SIZE</c> before it returns. Tell the frames that
    ///   the window does not show; resize it to 300 x 200.
    ///
    /// Expected:
    /// - After the first resize, one wait, made after the frame presented. After the second, no frame presented and the count is
    ///   still one.
    /// </remarks>
    [Fact]
    public void SizeChange_WaitsForTheComposition_OnlyAfterAPresent() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                int waits = 0;
                int presentsAtWait = -1;
                window.WaitForComposition = () =>
                {
                    waits++;
                    presentsAtWait = core.Frames.PresentCount;
                };
                int presents = core.Frames.PresentCount;

                Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, ResizeFlags));

                Assert.Equal(1, waits);
                Assert.Equal(presents + 1, presentsAtWait);

                core.Frames.SetVisible(false);
                int hiddenPresents = core.Frames.PresentCount;
                Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 300, 200, ResizeFlags));

                Assert.Equal(hiddenPresents, core.Frames.PresentCount);
                Assert.Equal(1, waits);
            }
        });

    /// <summary>
    /// The wait for the composition after a resize is outside every run of the app's code (design §12.6): the UI thread waits for DWM in
    /// it, for up to a refresh.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box, whose runs are timed; no loop runs. The wait replaced by one that notes
    ///   the kind of the run that goes on.
    ///
    /// Steps:
    /// - Resize the window with <c>SetWindowPos</c> inside a run of the window's kind, as <c>WM_SIZE</c> comes from the OS.
    ///
    /// Expected:
    /// - No run goes on in the wait, and the window's goes on after it.
    /// </remarks>
    [Fact]
    public void SizeChange_WaitsOutsideEveryRun() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                UiWork? before = UiWork.Current;
                List<WorkKind> waiting = [];
                try
                {
                    UiWork.Current = new UiWork();
                    window.WaitForComposition = () => waiting.Add(UiWork.Pause());
                    Assert.True(UiWork.Begin(WorkKind.Window));

                    Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, ResizeFlags));

                    Assert.Equal([WorkKind.None], waiting);
                    Assert.Equal(WorkKind.Window, UiWork.Pause());
                }
                finally
                {
                    UiWork.Current = before;
                }
            }
        });

    /// <summary>
    /// After the wait for the composition, the frame clock takes the signal the synchronous render's present owes at once, without
    /// waiting: the signal the composition brings, so it is taken after the wait, not before (design §2.11, "Presents that did not
    /// wait", row RS1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; no loop runs. The frame clock is a semaphore holding no signal in
    ///   place of the swap chain's object. The wait for the composition replaced by one that releases one signal on the semaphore,
    ///   as the composition that shows the present signals the swap chain's object.
    ///
    /// Steps:
    /// - Resize the window to 360 x 240 with <c>SetWindowPos</c>, which sends <c>WM_SIZE</c> before it returns.
    ///
    /// Expected:
    /// - The render presented once, the wait ran once, and the signal it released was taken: the semaphore holds none, and the count
    ///   of signals taken for presents that did not wait went up by one. Taken before the wait, the semaphore would still hold the
    ///   signal and the count would not have moved.
    /// </remarks>
    [Fact]
    public unsafe void SizeChange_TakesTheSignalThePresentOwes_AfterTheComposition() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                HANDLE clock = CreateSemaphoreW(null, 0, 10, null);
                Assert.NotEqual(HANDLE.NULL, clock);
                try
                {
                    int waits = 0;
                    window.WaitForComposition = () =>
                    {
                        waits++;
                        Assert.True(ReleaseSemaphore(clock, 1, null));
                    };
                    window.Frames.SetFrameClock(clock);
                    int presents = core.Frames.PresentCount;
                    long taken = window.Frames.SignalsOwed;

                    Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, ResizeFlags));

                    int held;
                    Assert.True(ReleaseSemaphore(clock, 1, &held));
                    Assert.Equal((presents + 1, 1, 0, taken + 1), (core.Frames.PresentCount, waits, held, window.Frames.SignalsOwed));
                }
                finally
                {
                    window.Frames.SetFrameClock((HANDLE)window.Renderer.FrameLatencyWaitableObject);
                    _ = CloseHandle(clock);
                }
            }
        });

    /// <summary>
    /// A size change to a width or a height of 0 renders nothing and does not wait for the composition; the same message with a
    /// size renders and waits once (design §2.11.1, "画面に出る時期", row RS1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; no loop runs. The wait for the composition replaced by one that
    ///   counts its calls.
    ///
    /// Steps:
    /// - Send <c>WM_SIZE</c> (<c>SIZE_RESTORED</c>) with 0 x 240, then with 360 x 0. Send it again with 360 x 240.
    ///
    /// Expected:
    /// - After the two sizes with a 0, no present and no wait. After 360 x 240, one present and one wait.
    /// </remarks>
    [Fact]
    public void SizeChange_ToAZeroSize_DoesNotWaitForTheComposition() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                int waits = 0;
                window.WaitForComposition = () => waits++;
                int presents = core.Frames.PresentCount;

                _ = SendMessageW(window.Window.Hwnd, WM.WM_SIZE, SIZE_RESTORED, 240 << 16);
                _ = SendMessageW(window.Window.Hwnd, WM.WM_SIZE, SIZE_RESTORED, 360);
                (int Presents, int Waits) atZero = (core.Frames.PresentCount, waits);
                _ = SendMessageW(window.Window.Hwnd, WM.WM_SIZE, SIZE_RESTORED, (240 << 16) | 360);

                Assert.Equal((presents, 0), atZero);
                Assert.Equal((presents + 1, 1), (core.Frames.PresentCount, waits));
            }
        });

    /// <summary>
    /// A <c>WM_SETTINGCHANGE</c> to the window reaches the renderer and the core: the window's text rendering, and, through the app
    /// tier's settings it reads again, less motion, the text fields' settings, the OS's languages, and the 24-hour form (design §6.0,
    /// "OS settings"; §4.11, "The key of the 24-hour form"). The first values are the ones the settings read when they were made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Readers set by the test, put back after it: the default text rendering, less motion, a caret 3 wide, the languages
    ///   "ja-JP", and the 24-hour form. Settings made with them; a core that supports the tables of en and ja, mounted in a hidden
    ///   window on WARP with the settings and a root function whose effects record the locale and the 24-hour form.
    ///
    /// Steps:
    /// - Read the tree's motion and text fields' settings. Set the readers to a gamma of 2.2, no less motion, a caret 4 wide,
    ///   "en-US", and the 12-hour form; send <c>WM_SETTINGCHANGE</c>.
    ///
    /// Expected:
    /// - Before: less motion and the caret 3 wide. After: the renderer and the frames draw text with the gamma of 2.2, no less
    ///   motion, the caret 4 wide; the locale effect recorded ja, then en; the 24-hour effect recorded on, then off.
    /// </remarks>
    [Fact]
    public void SettingChange_ReachesTheRendererAndTheCore() =>
        ui.Invoke(() =>
        {
            Func<HMONITOR, TextRenderingParameters> previousRendering = Win32Window.TextRenderingReader;
            Func<bool, bool> previousMotion = Win32PlatformSettings.ReducesMotionReader;
            Func<TextEditingSettings, TextEditingSettings> previousEditing = Win32PlatformSettings.TextEditingReader;
            Func<string[]> previousLanguages = Win32PlatformSettings.UiLanguagesReader;
            Func<bool, bool> previousTimeFormat = Win32PlatformSettings.Use24HourFormatReader;
            try
            {
                TextRenderingParameters rendering = TextRenderingParameters.Default;
                bool reduces = true;
                TextEditingSettings editing = TextEditingSettings.Default with { CaretWidth = 3 };
                string[] languages = ["ja-JP"];
                bool use24HourForm = true;
                Win32Window.TextRenderingReader = _ => rendering;
                Win32PlatformSettings.ReducesMotionReader = _ => reduces;
                Win32PlatformSettings.TextEditingReader = _ => editing;
                Win32PlatformSettings.UiLanguagesReader = () => languages;
                Win32PlatformSettings.Use24HourFormatReader = _ => use24HourForm;
                var seen = new List<string>();
                var forms = new List<bool>();
                (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(
                    () =>
                    {
                        IReadOnlySignal<Locale> locale = Localization.Locale.Use();
                        IReadOnlySignal<bool> use24HourFormat = Localization.Use24HourFormat.Use();
                        _ = Effect.Create(() => seen.Add(locale.Get().ToLanguageTag()));
                        _ = Effect.Create(() => forms.Add(use24HourFormat.Get()));
                        return Elements.Box();
                    },
                    [CldrLocales.En, CldrLocales.Ja]
                );
                using (hostSettings)
                using (core)
                {
                    bool reducedBefore = core.Tree.MainWindow.Animations.ReduceMotion;
                    TextEditingSettings editingBefore = core.Tree.TextEditing;
                    rendering = TextRenderingParameters.Default with { Gamma = 2.2f };
                    reduces = false;
                    editing = TextEditingSettings.Default with { CaretWidth = 4 };
                    languages = ["en-US"];
                    use24HourForm = false;

                    _ = SendMessageW(window.Window.Hwnd, WM.WM_SETTINGCHANGE, default, default);

                    Assert.True(reducedBefore);
                    Assert.Equal(3f, editingBefore.CaretWidth);
                    Assert.Equal(rendering, window.Renderer.TextRendering);
                    Assert.Equal(rendering, core.Frames.TextRendering);
                    Assert.False(core.Tree.MainWindow.Animations.ReduceMotion);
                    Assert.Equal(4f, core.Tree.TextEditing.CaretWidth);
                    Assert.Equal(["ja", "en"], seen);
                    Assert.Equal([true, false], forms);
                }
            }
            finally
            {
                Win32Window.TextRenderingReader = previousRendering;
                Win32PlatformSettings.ReducesMotionReader = previousMotion;
                Win32PlatformSettings.TextEditingReader = previousEditing;
                Win32PlatformSettings.UiLanguagesReader = previousLanguages;
                Win32PlatformSettings.Use24HourFormatReader = previousTimeFormat;
            }
        });

    /// <summary>
    /// A setting that changes after the host is made and before its window opens is read when the window opens, and told once:
    /// a <c>WM_SETTINGCHANGE</c> in between reached no window of the host (design §6.0, "OS settings").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Readers set by the test, put back after it: no less motion, the default text fields' settings, the languages "ja-JP", and
    ///   the 12-hour form. A Windows host whose windows draw on WARP, made with them; a handler that records its settings' notices;
    ///   a window core, not connected.
    ///
    /// Steps:
    /// - Make the readers return "en-US" and the 24-hour form. Read the notices. Open a hidden window for the core; dispose it.
    ///
    /// Expected:
    /// - No notice before the window opens. After: one notice, marked with the languages and the 24-hour form; the settings hold
    ///   "en-US" and the 24-hour form.
    /// </remarks>
    [Fact]
    public void OpenWindow_ASettingChangedAfterTheHostWasMade_IsReadAndToldOnce() =>
        ui.Invoke(() =>
        {
            Func<bool, bool> previousMotion = Win32PlatformSettings.ReducesMotionReader;
            Func<TextEditingSettings, TextEditingSettings> previousEditing = Win32PlatformSettings.TextEditingReader;
            Func<string[]> previousLanguages = Win32PlatformSettings.UiLanguagesReader;
            Func<bool, bool> previousTimeFormat = Win32PlatformSettings.Use24HourFormatReader;
            try
            {
                string[] languages = ["ja-JP"];
                bool use24HourForm = false;
                Win32PlatformSettings.ReducesMotionReader = static _ => false;
                Win32PlatformSettings.TextEditingReader = static _ => TextEditingSettings.Default;
                Win32PlatformSettings.UiLanguagesReader = () => [.. languages];
                Win32PlatformSettings.Use24HourFormatReader = _ => use24HourForm;
                using var app = new Win32PlatformApp { UseWarp = true };
                var notices = new List<PlatformSettingsChanges>();
                app.Settings.Changed += notices.Add;
                using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null, null);
                languages = ["en-US"];
                use24HourForm = true;
                int beforeOpen = notices.Count;

                IPlatformWindow window = app.OpenWindow(
                    core,
                    new WindowSpec
                    {
                        Title = "late setting",
                        Width = 200,
                        Height = 100,
                    }
                );
                window.Dispose();

                Assert.Equal(0, beforeOpen);
                Assert.Equal([PlatformSettingsChanges.UiLanguages | PlatformSettingsChanges.Use24HourFormat], notices);
                Assert.Equal(["en-US"], app.Settings.UiLanguages);
                Assert.True(app.Settings.Use24HourFormat);
            }
            finally
            {
                Win32PlatformSettings.ReducesMotionReader = previousMotion;
                Win32PlatformSettings.TextEditingReader = previousEditing;
                Win32PlatformSettings.UiLanguagesReader = previousLanguages;
                Win32PlatformSettings.Use24HourFormatReader = previousTimeFormat;
            }
        });

    /// <summary>
    /// <c>RequestClose</c> asks the window to close as its close button does (design §6.0, the window tier): once the request is
    /// handled, the window is destroyed, and the core disposes the root and raises its <c>Closed</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; a handler that counts the core's <c>Closed</c>. No loop runs.
    ///
    /// Steps:
    /// - Call <c>RequestClose</c>; read whether the window is alive and the count. Dispatch the messages posted to the window.
    ///
    /// Expected:
    /// - Before the messages are dispatched, the window is alive and the core has not closed: the request is posted.
    /// - After, the window is not alive, the core raised <c>Closed</c> once, and it has no root scope.
    /// </remarks>
    [Fact]
    public void RequestClose_ClosesTheWindowWhenTheRequestIsHandled() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                int closed = 0;
                core.Closed += (_, _) => closed++;

                window.RequestClose();
                bool aliveBefore = window.Window.IsAlive;
                int closedBefore = closed;
                Pump(window.Window);

                Assert.True(aliveBefore);
                Assert.Equal(0, closedBefore);
                Assert.False(window.Window.IsAlive);
                Assert.Equal(1, closed);
                Assert.True(core.RootScope.IsNone);
            }
        });

    /// <summary>
    /// Disposing the core disposes its window in the host's order (design §6.0, "What the host owns"): the notices are taken back,
    /// the tree loses the input method and the provider is taken out before the window is destroyed, and the loop waits on the
    /// swap chain until the window is destroyed and on its timer after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; a handler of the test on the Win32 window's <c>Closed</c>, raised
    ///   by <c>WM_DESTROY</c> while the window is destroyed, records the tree's input method, the window's provider, and the
    ///   handle the loop waits on.
    ///
    /// Steps:
    /// - Dispose the core.
    ///
    /// Expected:
    /// - Before the disposal, the tree has the window's input method and the window its provider.
    /// - The handler ran once; when it ran, the tree had no input method, the window had no provider, and the loop still waited on
    ///   the renderer's frame latency waitable object.
    /// - After: the window has no synchronous render, no reader of its setting messages, no input handlers, no drops, no provider,
    ///   and is not alive; the tree has no input method; the loop has one scheduler less.
    /// </remarks>
    [Fact]
    public void Dispose_TakesTheNoticesBack_AndDestroysTheWindowAfterTheInputMethodAndTheProvider() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            Win32Window native = window.Window;
            HANDLE clock = (HANDLE)window.Renderer.FrameLatencyWaitableObject;
            int destroyed = 0;
            ITextInputPlatform? inputMethodAtDestroy = null;
            Win32Accessibility? providerAtDestroy = null;
            HANDLE waitedAtDestroy = default;
            int clocksAtDestroy = 0;
            native.Closed += (_, _) =>
            {
                destroyed++;
                inputMethodAtDestroy = core.Tree.MainWindow.TextInput;
                providerAtDestroy = native.Accessibility;
                waitedAtDestroy = window.Frames.WaitHandle;
                clocksAtDestroy = Win32MessageLoop.Clocks.Count;
            };

            bool hadBoth = core.Tree.MainWindow.TextInput is not null && native.Accessibility is not null;

            core.Dispose();
            hostSettings.Dispose();

            Assert.True(hadBoth);
            Assert.Equal(1, destroyed);
            Assert.Null(inputMethodAtDestroy);
            Assert.Null(providerAtDestroy);
            Assert.Equal(clock, waitedAtDestroy);
            Assert.Equal(clocksAtDestroy - 1, Win32MessageLoop.Clocks.Count);
            Assert.Null(native.SynchronousRender);
            Assert.Null(native.SettingsMessageReceived);
            Assert.Null(native.PointerInputReceived);
            Assert.Null(native.KeyInputReceived);
            Assert.Null(native.TextInputReceived);
            Assert.Null(native.ActivationChanged);
            Assert.Null(native.VisibilityChanged);
            Assert.Null(native.ExternalDrops);
            Assert.Null(native.Accessibility);
            Assert.False(native.IsAlive);
            Assert.Null(core.Tree.MainWindow.TextInput);
        });

    /// <summary>
    /// <c>SetDarkTitleBar</c> sets the window's <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c> (design §13.2, "題名の棒"), which DWM gives
    /// back as it was set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box.
    ///
    /// Steps:
    /// - Make the title bar dark and read the attribute with <c>DwmGetWindowAttribute</c>; make it light and read it again.
    ///
    /// Expected:
    /// - Both reads succeed and give TRUE, then FALSE.
    /// </remarks>
    [Fact]
    public void SetDarkTitleBar_SetsTheImmersiveDarkModeAttribute() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                window.SetDarkTitleBar(true);
                (int Result, bool Dark) afterDark = ReadDarkTitleBar(window.Window);
                window.SetDarkTitleBar(false);
                (int Result, bool Dark) afterLight = ReadDarkTitleBar(window.Window);

                Assert.Equal((0, true), afterDark);
                Assert.Equal((0, false), afterLight);
            }
        });

    /// <summary>
    /// A change of Windows' appearance reaches the window's paint through the whole host (design §13.2): the message reads the
    /// settings again, the core gives the tree the appearance, the root wrapper's effect tells the window's surface, and the host
    /// paints the backdrop behind the tree and sets the title bar; the window's creation paints the values of that time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appearance reader set by the test, put back after it, that returns light. A core mounted in a hidden window on WARP with
    ///   a wrapper whose effect tells the surface #292929 and a dark title bar when the OS's appearance is dark, and #FAFAFA and a
    ///   light one when it is light.
    ///
    /// Steps:
    /// - Read the frames' color and the title bar's attribute. Make the reader return dark, send
    ///   <c>WM_DWMCOLORIZATIONCOLORCHANGED</c>, and read them again.
    ///
    /// Expected:
    /// - At the creation: #FAFAFA and FALSE. After the message: #292929 and TRUE.
    /// </remarks>
    [Fact]
    public void AppearanceMessage_ReachesTheBackdropAndTheTitleBar() =>
        ui.Invoke(() =>
        {
            Func<SystemAppearance, SystemAppearance> previous = Win32PlatformSettings.AppearanceReader;
            try
            {
                SystemAppearance current = default;
                Win32PlatformSettings.AppearanceReader = _ => current;
                Color darkBackdrop = Color.FromRgb(0x292929);
                Color lightBackdrop = Color.FromRgb(0xFAFAFA);
                (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box, wrapper: Wrap);
                using (hostSettings)
                using (core)
                {
                    (Color Backdrop, (int Result, bool Dark) Bar) created = (core.Frames.ClearColor, ReadDarkTitleBar(window.Window));
                    current = new SystemAppearance(ColorScheme.Dark, false, null, null);

                    _ = SendMessageW(window.Window.Hwnd, WM.WM_DWMCOLORIZATIONCOLORCHANGED, default, default);

                    Assert.Equal((lightBackdrop, (0, false)), created);
                    Assert.Equal((darkBackdrop, (0, true)), (core.Frames.ClearColor, ReadDarkTitleBar(window.Window)));
                }

                Element Wrap(Func<Element> root)
                {
                    IReadOnlySignal<SystemAppearance> appearance = SystemAppearance.Current.Use();
                    WindowSurface surface = WindowSurface.Current.Use();
                    _ = Effect.Create(() =>
                    {
                        bool dark = appearance.Get().Scheme == ColorScheme.Dark;
                        surface.SetBackdrop(dark ? darkBackdrop : lightBackdrop);
                        surface.SetDarkTitleBar(dark);
                    });
                    return root();
                }
            }
            finally
            {
                Win32PlatformSettings.AppearanceReader = previous;
            }
        });

    // Reads the window's DWMWA_USE_IMMERSIVE_DARK_MODE back: the HRESULT, and whether it is TRUE.
    private static unsafe (int Result, bool Dark) ReadDarkTitleBar(Win32Window window)
    {
        BOOL value;
        int result = DwmGetWindowAttribute(window.Hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &value, (uint)sizeof(BOOL));
        return (result, value != BOOL.FALSE);
    }

    // Opens a core's window as XylemApp does (design §6.0, "The order of creation", steps 4 to 7): hidden, on WARP, with a tree that
    // holds no text, settings of its own, read now, and their appearance; the root function in the wrapper given, if any, and the
    // title bar given. The core owns the window and the atlas; the caller disposes the core, then the settings.
    private static (WindowCore Core, Win32PlatformWindow Window, Win32PlatformSettings Settings) Open(
        Func<Element> root,
        IReadOnlyList<LocaleData>? supported = null,
        Func<Func<Element>, Element>? wrapper = null,
        TitleBarKind titleBar = TitleBarKind.System
    )
    {
        var settings = new Win32PlatformSettings();
        WindowCore core;
        try
        {
            core = new WindowCore(null, settings, null, null, supported, null);
        }
        catch
        {
            settings.Dispose();
            throw;
        }

        try
        {
            var window = new Win32PlatformWindow(core, settings, "host window", 200, 100, titleBar: titleBar);
            var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
            core.Connect(window, atlas, Color.FromRgb(0xFFFFFF));
            window.Attach();
            (int width, int height) = window.ClientSize;
            float scale = window.ScaleFactor;
            var size = new Size(width / scale, height / scale);
            core.Mount(
                () =>
                {
                    // The caller holds the core alone: the atlas goes with its root, after which it draws nothing.
                    Scope.OnCleanup(atlas.Dispose);
                    return root();
                },
                wrapper,
                settings.Appearance,
                "Win32PlatformWindowTests",
                size,
                scale
            );
            window.RootMounted();
            return (core, window, settings);
        }
        catch
        {
            core.Dispose();
            settings.Dispose();
            throw;
        }
    }

    // Counts the draws and presents it passes on to the renderer.
    private sealed class CountingTarget(IRenderTarget inner) : IRenderTarget
    {
        public int Draws { get; private set; }

        public int Presents { get; private set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Draws++;
            inner.Draw(lists, clearColor, atlas, images);
        }

        public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            inner.CaptureInto(list, image, clearColor, atlas, images);

        public nint LastFrameDoneEvent => inner.LastFrameDoneEvent;

        public PresentResult Present()
        {
            Presents++;
            return inner.Present();
        }
    }

    // Dispatches the messages posted to the window, such as the WM_CLOSE that RequestClose posts: no loop runs in these tests.
    private static unsafe void Pump(Win32Window window)
    {
        MSG message;
        while (window.IsAlive && PeekMessageW(&message, window.Hwnd, 0, 0, PM.PM_REMOVE) != BOOL.FALSE)
        {
            _ = DispatchMessageW(&message);
        }
    }
}
