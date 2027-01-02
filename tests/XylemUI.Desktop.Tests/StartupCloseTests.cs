using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Testing;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A window that closes while XylemApp.Run still opens it (Issue #1180), before the loop runs: a root function or a show that runs a
// message loop of its own can handle the window's close. The host and its window are the tests' own, so no OS window is made.
[Collection(UiThreadGroup.Name)]
public sealed class StartupCloseTests(UiThreadFixture ui)
{
    /// <summary>
    /// When the only window closes while it opens, <c>XylemApp.Run</c> returns 0 without its loop, as an app whose start function
    /// closed every window does, and does nothing more with the window (design §6.0, "The order of creation"; Issue #1180).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host with no OS window, whose window tells the core that it closed, as the Windows host does when the window is
    ///   destroyed: inside the root function, when the root is given to assistive technology, or inside the show. The window
    ///   throws when it is shown after it closed, as <c>Win32Window.Show</c> does. The host's loop returns -1, where a real one
    ///   would wait forever.
    ///
    /// Steps:
    /// - Run the app with a root function that adds a cleanup to its scope.
    ///
    /// Expected:
    /// - <c>Run</c> returns 0. The cleanup ran once. The window was shown only when it closed inside the show, and presented no frame
    ///   when it closed inside the root function. It was disposed.
    /// </remarks>
    /// <param name="at">When the window closes.</param>
    [Theory]
    [InlineData("root")]
    [InlineData("root mounted")]
    [InlineData("show")]
    public void Run_WindowThatClosesWhileItOpens_EndsTheLoop(string at) =>
        ui.Invoke(() =>
        {
            var host = new ClosingHost(at);
            int cleanups = 0;
            Func<IPlatformApp>? registered = PlatformHostRegistry.Factory;
            PlatformHostRegistry.Factory = () => host;
            int code;
            try
            {
                code = XylemApp.Run(
                    () =>
                    {
                        Scope.OnCleanup(() => cleanups++);
                        host.Window!.Reach("root");
                        return Box();
                    },
                    new WindowOptions("Startup close test", 100, 80)
                );
            }
            finally
            {
                PlatformHostRegistry.Factory = registered;
            }

            Assert.Equal(0, code);
            Assert.Equal(1, cleanups);
            Assert.Equal(at == "show" ? 1 : 0, host.Window!.Shows);
            Assert.Equal(at == "root" ? 0 : 1, host.Window.Presents);
            Assert.True(host.Window.IsDisposed);
        });

    /// <summary>
    /// When the last window closes, the loop is asked to end after the OS's window is gone: a message loop inside the OS's destroying
    /// of the window could take the quit message (design §6.0.1, "アプリが終わる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host with no OS window, which logs the end of its window and what its loop is asked for. Its loop runs one step and the
    ///   queue.
    ///
    /// Steps:
    /// - Run an app with one window. In the loop, ask the window to close, as its close button does: alone, or inside a batch.
    ///
    /// Expected:
    /// - The log is the window's end, then the quit. <c>Run</c> returns 0.
    /// </remarks>
    /// <param name="inBatch">Whether the request comes inside a batch.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Run_LastWindowCloses_QuitsAfterTheWindowIsGone(bool inBatch) =>
        ui.Invoke(() =>
        {
            var host = new ClosingHost("never");
            host.InLoop = () =>
            {
                Action close = () => Assert.True(host.Window!.Core.CloseRequested());
                if (inBatch)
                {
                    ReactiveRuntime.Batch(close);
                }
                else
                {
                    close();
                }
            };
            Func<IPlatformApp>? registered = PlatformHostRegistry.Factory;
            PlatformHostRegistry.Factory = () => host;
            int code;
            try
            {
                code = XylemApp.Run(Box, new WindowOptions("Startup close test", 100, 80));
            }
            finally
            {
                PlatformHostRegistry.Factory = registered;
            }

            Assert.Equal(["window gone", "quit 0"], host.Log);
            Assert.Equal(0, code);
        });

    /// <summary>
    /// A message loop that runs while the last window is destroyed, and drops what it takes, does not take the quit of the app's loop
    /// (design §6.0.1, "アプリが終わる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host that runs the real Win32 loop (<see cref="Win32MessageLoop"/>), with a window of the test's own, not the OS's, whose
    ///   end empties the thread's message queue. It stands for code of the OS that runs messages there: the test does not say that
    ///   Windows does so.
    ///
    /// Steps:
    /// - Run an app with one window, and ask the window to close at the loop's first iteration.
    ///
    /// Expected:
    /// - <c>Run</c> returns 0 before the watchdog. The window's end came once.
    /// </remarks>
    [Fact]
    public void Run_MessagesRunInsideTheWindowsEnd_DoNotTakeTheQuit() =>
        ui.Invoke(() =>
        {
            int emptied = 0;
            using var watchdog = new LoopWatchdog();
            var host = new ClosingHost("never")
            {
                Dispatcher = Win32MessageLoop.Dispatcher,
                Loop = Win32MessageLoop.Run,
                OnQuit = Win32MessageLoop.Quit,
                OnWindowGone = () =>
                {
                    emptied++;
                    EmptyMessageQueue();
                },
            };
            bool asked = false;
            Win32MessageLoop.IterationHook = () =>
            {
                if (watchdog.Expired)
                {
                    Win32MessageLoop.Quit(1);
                }
                else if (!asked)
                {
                    asked = true;
                    Assert.True(host.Window!.Core.CloseRequested());
                }
            };
            Func<IPlatformApp>? registered = PlatformHostRegistry.Factory;
            PlatformHostRegistry.Factory = () => host;
            int code;
            try
            {
                code = XylemApp.Run(Box, new WindowOptions("Startup close test", 100, 80));
            }
            finally
            {
                PlatformHostRegistry.Factory = registered;
                Win32MessageLoop.IterationHook = null;
            }

            Assert.False(watchdog.Expired);
            Assert.Equal(0, code);
            Assert.Equal(1, emptied);
        });

    /// <summary>
    /// The developer tools are told of each window of the app that opened, and when it closed; not of a window that closed while it
    /// opened (design §12.6 and §6.0.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools that record what they are told. A host with no OS window, whose window closes at the given point of its opening.
    ///
    /// Steps:
    /// - Run an app that opens a window, and in its loop a second one; then ask the first to close, and the second.
    ///
    /// Expected:
    /// - Windows that stay: each opened in turn, then each closed in turn, between the start and the end. Windows that close while they
    ///   open: the start and the end alone.
    /// </remarks>
    /// <param name="at">When a window closes by itself.</param>
    /// <param name="expected">What the tools are told.</param>
    [Theory]
    [InlineData("never", "started, opened 1, opened 2, closed 1, closed 2, ended")]
    [InlineData("root mounted", "started, ended")]
    public void Run_TellsTheDeveloperToolsOfEachWindow(string at, string expected) =>
        ui.Invoke(() =>
        {
            var host = new ClosingHost(at);
            var tools = new RecordingTools();
            host.InLoop = () =>
            {
                WindowCore first = host.Window!.Core;
                _ = XylemApp.OpenWindow(Box, new WindowOptions("Second", 100, 80));
                WindowCore second = host.Window!.Core;
                Assert.True(first.CloseRequested());
                Assert.True(second.CloseRequested());
            };
            Func<IPlatformApp>? registered = PlatformHostRegistry.Factory;
            IDevToolsHost? before = DevToolsSupport.Host;
            PlatformHostRegistry.Factory = () => host;
            DevToolsSupport.Host = tools;
            try
            {
                Assert.Equal(0, XylemApp.Run(Box, new WindowOptions("First", 100, 80)));
            }
            finally
            {
                DevToolsSupport.Host = before;
                PlatformHostRegistry.Factory = registered;
            }

            Assert.Equal(expected, string.Join(", ", tools.Log));
        });

    private static unsafe void EmptyMessageQueue()
    {
        MSG message;
        while (PeekMessageW(&message, HWND.NULL, 0, 0, PM.PM_REMOVE)) { }
    }

    // Tools that number the windows they are told of, from 1.
    private sealed class RecordingTools : IDevToolsHost
    {
        private readonly List<WindowCore> _windows = [];

        public List<string> Log { get; } = [];

        public void RunStarted(UiDispatcher dispatcher) => Log.Add("started");

        public void WindowOpened(WindowCore core)
        {
            _windows.Add(core);
            Log.Add("opened " + _windows.Count);
        }

        public void WindowClosed(WindowCore core) => Log.Add("closed " + (_windows.IndexOf(core) + 1));

        public bool TakesKey(UiWindow window, in KeyInput input) => false;

        public void RunEnded() => Log.Add("ended");
    }

    // A host with no OS: its loop does not wait, unless the test gives it one.
    private sealed class ClosingHost(string at) : IPlatformApp
    {
        private int _exitCode = -1;

        public List<string> Log { get; } = [];

        public Action? InLoop { get; set; }

        public Func<int>? Loop { get; init; }

        public Action<int>? OnQuit { get; init; }

        public Action? OnWindowGone { get; init; }

        private readonly TestFontProvider _fonts = new();

        public ClosingWindow? Window { get; private set; }

        public UiDispatcher Dispatcher { get; init; } = new(static () => { });

        public IFontProvider Fonts => _fonts;

        public IPlatformSettings Settings { get; } = new HeadlessSettings(new HeadlessOptions());

        public IClipboard Clipboard { get; } = new NoClipboard();

        public System.Text.Rune KeyCharacter(Key key) => default;

        public Task<bool> LaunchUriAsync(Uri uri) => Task.FromResult(false);

        public Task<bool> LaunchFileAsync(string path) => Task.FromResult(false);

        public Task<bool> RevealPathAsync(string path) => Task.FromResult(false);

        public IGlyphRasterizer CreateRasterizer() => new HeadlessGlyphs();

        public IPlatformWindow OpenWindow(WindowCore core, WindowSpec spec, IPlatformWindow? owner = null) =>
            Window = new ClosingWindow(core, spec.Title, at, Log, OnWindowGone);

        public WindowCore? WindowAt(System.Numerics.Vector2 screenPoint) => null;

        public int Run()
        {
            if (Loop is not null)
            {
                return Loop();
            }

            InLoop?.Invoke();
            _ = Dispatcher.Drain();
            return _exitCode;
        }

        public void Quit(int exitCode)
        {
            _exitCode = exitCode;
            Log.Add("quit " + exitCode);
            OnQuit?.Invoke(exitCode);
        }

        public void Wake() { }

        public ISessionEnd? SessionEnd { get; set; }

        public IPlatformTrayIcon AddTrayIcon(TrayIcon icon) => throw new NotSupportedException();

        public IPlatformNotifications Notifications => throw new NotSupportedException();

        public void Dispose() => _fonts.Dispose();
    }

    // A window that closes at one point of its opening.
    // A window's dialogs that close at once without a choice.
    private sealed class NoFileDialogs : IFileDialogHost
    {
        public Task<string[]?> ShowAsync(FileDialogRequest request, CancellationToken close) => Task.FromResult<string[]?>(null);
    }

    private sealed class ClosingWindow(WindowCore core, string title, string at, List<string> log, Action? onGone) : IPlatformWindow
    {
        private readonly HeadlessTarget _target = new(null);
        private bool _closed;

        public WindowCore Core => core;

        public int Shows { get; private set; }

        public bool IsDisposed { get; private set; }

        public int Presents => _target.Presents;

        public (int Width, int Height) ClientSize => (100, 80);

        public IFileDialogHost FileDialogs { get; } = new NoFileDialogs();

        public float ScaleFactor => 1;

        public bool IsShowing => !_closed;

        public bool IsActive => false;

        public TextRenderingParameters TextRendering => TextRenderingParameters.Default;

        public string Title => title;

        public TitleBarKind TitleBar => TitleBarKind.System;

        public bool UsesMica => false;

        public bool IsMaximized => false;

        public WindowPlacement Placement => default;

        public IRenderTarget Target => _target;

        public IFrameScheduler FrameScheduler { get; } = new HeadlessScheduler();

        public IPointerPlatform Pointer { get; } = new HeadlessPlatform();

        public ITextInputPlatform? TextInput => null;

        public void Reach(string point)
        {
            if (point == at)
            {
                _closed = true;
                core.WindowClosed();
            }
        }

        public void Attach() { }

        public void RootMounted() => Reach("root mounted");

        public void Show()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            Shows++;
            Reach("show");
        }

        public void Detach() { }

        public void Activate() { }

        public bool HearsAnnouncements => false;

        public void Announce(string message, AnnouncePriority priority) { }

        public void SetState(WindowState state) { }

        public WindowSizeLimits SizeLimits => default;

        public void SetSizeLimits(WindowSizeLimits limits) { }

        public System.Numerics.Vector2 ClientToScreen(System.Numerics.Vector2 clientPoint) => clientPoint;

        public System.Numerics.Vector2 ScreenToClient(System.Numerics.Vector2 screenPoint) => screenPoint;

        public void SetEnabled(bool enabled) { }

        public void SetOwner(IPlatformWindow owner) { }

        public void RequestClose() { }

        public void Minimize() { }

        public void ToggleMaximize() { }

        public void SetDarkTitleBar(bool dark) { }

        public void Dispose()
        {
            IsDisposed = true;
            log.Add("window gone");
            onGone?.Invoke();
        }
    }

    private sealed class NoClipboard : IClipboard
    {
        public string? GetText() => null;

        public string? GetHtml() => null;

        public ClipboardImage? GetImage() => null;

        public bool HasImage() => false;

        public bool HasText() => false;

        public bool ClearAfter(TimeSpan delay) => false;

        public bool SetText(string text) => false;

        public bool SetText(string text, string? html) => false;

        public bool SetText(string text, ClipboardPrivacy privacy) => false;

        public bool SetText(string text, string? html, ClipboardPrivacy privacy) => false;

        public bool SetImage(ClipboardImage image, string? text = null, string? html = null, ClipboardPrivacy privacy = ClipboardPrivacy.Normal) =>
            false;
    }
}
