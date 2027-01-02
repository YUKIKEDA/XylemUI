using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A second window that cannot be opened leaves nothing behind, whichever step of the order of creation throws (row MW1, design
// §6.0.1 and §5.0.2). The host is a fake one with no native window, so the test needs no display; SeveralWindowsTests has the
// failure of a real window's renderer.
[Collection(UiThreadGroup.Name)]
public sealed class OpenWindowFailureTests(UiThreadFixture ui)
{
    /// <summary>
    /// The steps of the order of creation at which the host, the window, or the root wrapper can throw.
    /// </summary>
    public enum Step
    {
        /// <summary>The host opens no window.</summary>
        Open,

        /// <summary>The window does not follow the OS's notices.</summary>
        Attach,

        /// <summary>The root wrapper throws in the mount.</summary>
        Wrapper,

        /// <summary>The target does not draw the first frame.</summary>
        Draw,

        /// <summary>The window does not give its tree to assistive technology.</summary>
        RootMounted,

        /// <summary>The window does not show.</summary>
        Show,
    }

    /// <summary>
    /// A second window whose creation throws at any step gives that exception to its caller and leaves nothing registered; the
    /// window that was open draws on, and another opens after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app core and a fake host with one window open. The scope tracker is on.
    ///
    /// Steps:
    /// - Make <paramref name="step"/> throw and open a second window. Read the live scopes, the handlers of the settings' changes,
    ///   the windows and the rasterizers not disposed, and the app core, before and after.
    /// - Give the first window's root a background and run its pending frame. Open a third window, then close both.
    ///
    /// Expected:
    /// - The second open throws the step's exception. What was read did not change, and the failed window holds no frame.
    /// - The first window drew one more frame, and the third drew its first.
    /// - After both closed, no window, rasterizer, handler, or scope of a window is left.
    /// </remarks>
    /// <param name="step">The step that throws.</param>
    [Theory]
    [InlineData(Step.Open)]
    [InlineData(Step.Attach)]
    [InlineData(Step.Wrapper)]
    [InlineData(Step.Draw)]
    [InlineData(Step.RootMounted)]
    [InlineData(Step.Show)]
    public void OpenWindow_WhoseCreationThrows_LeavesNothingRegistered(Step step) =>
        ui.Invoke(() =>
        {
            bool tracked = ScopeTracker.IsEnabled;
            ScopeTracker.IsEnabled = true;
            try
            {
                using var app = new AppCore("OpenWindowFailureTests");
                using var host = new FakeHost();
                using var text = new TextContext(host.Fonts);
                using var atlas = new GlyphAtlas(host.CreateRasterizer);
                (int, int, int, int) none = Registered(host);
                WindowCore first = Open(host, text, atlas);
                FakeWindow firstWindow = host.Windows[0];
                (int, int, int, int) before = Registered(host);

                host.Fails = step;
                TestRootWrapper.Inner = step == Step.Wrapper ? static _ => throw new StepException(Step.Wrapper) : null;
                StepException thrown;
                try
                {
                    thrown = Assert.Throws<StepException>(() => Open(host, text, atlas));
                }
                finally
                {
                    TestRootWrapper.Inner = null;
                    host.Fails = null;
                }

                Assert.Equal(step, thrown.Step);
                Assert.Equal(before, Registered(host));
                Assert.Same(app, AppCore.Current);
                Assert.All(host.Windows.Skip(1), static window => Assert.False(window.Scheduler.HasFrame));

                int draws = firstWindow.Drawing.Draws;
                first.Tree.SetBackground(first.Tree.MainWindow.Root, new Paint(Color.FromRgb(0x336699)));
                firstWindow.Scheduler.RunFrame();
                Assert.Equal(draws + 1, firstWindow.Drawing.Draws);

                WindowCore third = Open(host, text, atlas);
                Assert.Equal(1, host.Windows[^1].Drawing.Draws);

                third.Dispose();
                first.Dispose();
                Assert.Equal(none, Registered(host));
            }
            finally
            {
                ScopeTracker.IsEnabled = tracked;
            }
        });

    /// <summary>
    /// A window that another one owns, whose creation throws at any step, is reported and leaves nothing registered; a modal one
    /// leaves its owner taking input, and the signal, which stays true, opens it again after a false.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app on the fake host with one window, whose root holds a modal Window element whose signal is false. The scope tracker is
    ///   on, and the reports are collected.
    ///
    /// Steps:
    /// - Make <paramref name="step"/> throw; write true; run what was posted. Read what is registered, before and after.
    /// - Let every step pass; write false, then true; run what was posted.
    ///
    /// Expected:
    /// - One report, of the step's exception and <see cref="ExceptionSource.Window"/>. What was read did not change, the signal is
    ///   true, and the owner takes input.
    /// - Then the window is open, and its owner takes no input.
    /// </remarks>
    /// <param name="step">The step that throws.</param>
    [Theory]
    [InlineData(Step.Open)]
    [InlineData(Step.Attach)]
    [InlineData(Step.Wrapper)]
    [InlineData(Step.Draw)]
    [InlineData(Step.RootMounted)]
    [InlineData(Step.Show)]
    public void OwnedWindow_WhoseCreationThrows_IsReported_AndLeavesNothingRegistered(Step step) =>
        ui.Invoke(() =>
        {
            bool tracked = ScopeTracker.IsEnabled;
            Action<ErrorReport> handler = ErrorReporting.Handler;
            var reports = new List<ErrorReport>();
            ScopeTracker.IsEnabled = true;
            ErrorReporting.Handler = reports.Add;
            try
            {
                using var host = new FakeHost();
                using var text = new TextContext(host.Fonts);
                using var atlas = new GlyphAtlas(host.CreateRasterizer);
                var fakeApp = new FakeAppHost(host, text, atlas);
                using var app = new AppCore("OpenWindowFailureTests", fakeApp);
                Signal<bool> open = Signal.Create(false);
                WindowHandle owner = app.OpenWindow(
                    () => Window(open, Box, new OwnedWindowOptions { IsModal = true }),
                    new WindowOptions("fake", 320, 200)
                );
                (int, int, int, int) before = Registered(host);

                host.Fails = step;
                TestRootWrapper.Inner = step == Step.Wrapper ? static _ => throw new StepException(Step.Wrapper) : null;
                try
                {
                    open.Set(true);
                    fakeApp.RunPosted();
                }
                finally
                {
                    TestRootWrapper.Inner = null;
                    host.Fails = null;
                }

                ErrorReport report = Assert.Single(reports);
                Assert.Equal(step, Assert.IsType<StepException>(report.Exception).Step);
                Assert.Equal(ExceptionSource.Window, report.Source);
                Assert.Equal(before, Registered(host));
                Assert.Empty(owner.Owns);
                Assert.True(open.Get());
                Assert.True(host.Windows[0].IsEnabled);

                open.Set(false);
                open.Set(true);
                fakeApp.RunPosted();

                _ = Assert.Single(owner.Owns);
                Assert.False(host.Windows[0].IsEnabled);
                _ = Assert.Single(reports);
            }
            finally
            {
                ErrorReporting.Handler = handler;
                ScopeTracker.IsEnabled = tracked;
            }
        });

    private static WindowCore Open(FakeHost host, TextContext text, GlyphAtlas atlas) =>
        XylemApp.OpenWindow(host, new UiTree(text), atlas, Box, new WindowOptions("fake", 320, 200), show: true);

    // What an opened window registers outside itself: its scopes, its handler of the settings, its window, and its rasterizers.
    private static (int Scopes, int Handlers, int Windows, int Rasterizers) Registered(FakeHost host)
    {
        int scopes = 0;
        ScopeTracker.ForEachActiveScope(_ => scopes++);
        return (scopes, host.FakeSettings.Handlers, host.Windows.Count(static window => !window.IsDisposed), host.Rasterizers);
    }

    private sealed class StepException(Step step) : Exception("The step " + step + " failed.")
    {
        public Step Step { get; } = step;
    }

    // Opens the windows of an app on the fake host, and keeps what is posted until the test runs it.
    private sealed class FakeAppHost(FakeHost host, TextContext text, GlyphAtlas atlas) : IAppHost
    {
        private readonly Queue<Action> _posted = new();

        public WindowCore OpenWindow(Func<Element> root, WindowOptions? options, OwnedWindow? owned) =>
            XylemApp.OpenWindow(host, new UiTree(text), atlas, root, options ?? new WindowOptions(), show: true, owned: owned);

        public WindowCore OpenToolWindow(ToolWindow tool) => throw new NotSupportedException();

        public WindowCore? WindowAt(System.Numerics.Vector2 screenPoint) => null;

        public void Quit(int exitCode) { }

        public IPlatformTrayIcon AddTrayIcon(TrayIcon icon) => throw new NotSupportedException();

        public bool ShowNotification(AppNotification notification) => throw new NotSupportedException();

        public void RemoveNotificationRegistration() => throw new NotSupportedException();

        public void Post(Action callback) => _posted.Enqueue(callback);

        public void RunPosted()
        {
            while (_posted.TryDequeue(out Action? callback))
            {
                callback();
            }
        }
    }

    // A host that opens fake windows, and throws at the step the test names.
    private sealed class FakeHost : IPlatformApp
    {
        private readonly DirectWriteFontProvider _fonts = new();

        public Step? Fails { get; set; }

        public List<FakeWindow> Windows { get; } = [];

        // The rasterizers made and not disposed.
        public int Rasterizers { get; set; }

        public FakeSettings FakeSettings { get; } = new();

        public IPlatformSettings Settings => FakeSettings;

        public IFontProvider Fonts => _fonts;

        public UiDispatcher Dispatcher => throw new NotSupportedException();

        public IClipboard Clipboard { get; } = new Win32Clipboard();

        public System.Text.Rune KeyCharacter(Key key) => default;

        public Task<bool> LaunchUriAsync(Uri uri) => Task.FromResult(false);

        public Task<bool> LaunchFileAsync(string path) => Task.FromResult(false);

        public Task<bool> RevealPathAsync(string path) => Task.FromResult(false);

        public IGlyphRasterizer CreateRasterizer()
        {
            Rasterizers++;
            return new FakeGlyphs(this);
        }

        public IPlatformWindow OpenWindow(WindowCore core, WindowSpec spec, IPlatformWindow? owner = null)
        {
            ThrowAt(Step.Open);
            var window = new FakeWindow(this, spec);
            Windows.Add(window);
            return window;
        }

        public WindowCore? WindowAt(System.Numerics.Vector2 screenPoint) => null;

        public int Run() => throw new NotSupportedException();

        public void Quit(int exitCode) => throw new NotSupportedException();

        public void Wake() { }

        public ISessionEnd? SessionEnd { get; set; }

        public IPlatformTrayIcon AddTrayIcon(TrayIcon icon) => throw new NotSupportedException();

        public IPlatformNotifications Notifications => throw new NotSupportedException();

        public void Dispose() => _fonts.Dispose();

        public void ThrowAt(Step step)
        {
            if (Fails == step)
            {
                throw new StepException(step);
            }
        }
    }

    private sealed class FakeWindow(FakeHost host, WindowSpec spec) : IPlatformWindow
    {
        public FakeTarget Drawing { get; } = new(host);

        public FakeScheduler Scheduler { get; } = new();

        public bool IsDisposed { get; private set; }

        public (int Width, int Height) ClientSize => ((int)spec.Width, (int)spec.Height);

        public float ScaleFactor => 1;

        public bool IsShowing => true;

        public bool IsActive => false;

        public TextRenderingParameters TextRendering => TextRenderingParameters.Default;

        public string Title => spec.Title;

        public TitleBarKind TitleBar => spec.TitleBar;

        public bool UsesMica => false;

        public bool IsMaximized => false;

        public WindowPlacement Placement => default;

        public void SetState(WindowState state) { }

        public WindowSizeLimits SizeLimits => default;

        public void SetSizeLimits(WindowSizeLimits limits) { }

        public IRenderTarget Target => Drawing;

        public IFrameScheduler FrameScheduler => Scheduler;

        public IPointerPlatform Pointer { get; } = new FakePointer();

        public ITextInputPlatform? TextInput => null;

        public IFileDialogHost FileDialogs { get; } = new NoFileDialogs();

        public void Attach() => host.ThrowAt(Step.Attach);

        public void RootMounted() => host.ThrowAt(Step.RootMounted);

        public void Show() => host.ThrowAt(Step.Show);

        public void Detach() { }

        public void Activate() { }

        public bool IsEnabled { get; private set; } = true;

        public System.Numerics.Vector2 ClientToScreen(System.Numerics.Vector2 clientPoint) => clientPoint;

        public System.Numerics.Vector2 ScreenToClient(System.Numerics.Vector2 screenPoint) => screenPoint;

        public void SetEnabled(bool enabled) => IsEnabled = enabled;

        public void SetOwner(IPlatformWindow owner) { }

        public bool HearsAnnouncements => false;

        public void Announce(string message, AnnouncePriority priority) { }

        public void RequestClose() { }

        public void Minimize() { }

        public void ToggleMaximize() { }

        public void SetDarkTitleBar(bool dark) { }

        public void Dispose() => IsDisposed = true;
    }

    // A window's dialogs that close at once without a choice.
    private sealed class NoFileDialogs : IFileDialogHost
    {
        public Task<string[]?> ShowAsync(FileDialogRequest request, CancellationToken close) => Task.FromResult<string[]?>(null);
    }

    private sealed class FakeTarget(FakeHost host) : IRenderTarget
    {
        public int Draws { get; private set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            host.ThrowAt(Step.Draw);
            Draws++;
        }

        public PresentResult Present() => PresentResult.Shown;
    }

    // Keeps the frame asked for until the test runs it.
    private sealed class FakeScheduler : IFrameScheduler
    {
        private Action? _frame;

        public bool HasFrame => _frame is not null;

        public void RequestFrame(Action callback) => _frame = callback;

        public void CancelFrame() => _frame = null;

        public void RunFrame()
        {
            Action? frame = _frame;
            _frame = null;
            frame?.Invoke();
        }
    }

    private sealed class FakePointer : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }

    private sealed class FakeGlyphs(FakeHost host) : IGlyphRasterizer, IDisposable
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn in these tests.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) =>
            throw new InvalidOperationException("No glyph is drawn in these tests.");

        public void Dispose() => host.Rasterizers--;
    }

    // Settings that never change, and count who listens.
    private sealed class FakeSettings : IPlatformSettings
    {
        private Action<PlatformSettingsChanges>? _changed;

        // A window that never connected takes away a handler it never added, which an event ignores.
        public event Action<PlatformSettingsChanges>? Changed
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public int Handlers => _changed?.GetInvocationList().Length ?? 0;

        public bool ReducesMotion => true;

        public TextEditingSettings TextEditing => TextEditingSettings.Default;

        public IReadOnlyList<string> UiLanguages => ["en-US"];

        public bool Use24HourFormat => false;

        public SystemAppearance Appearance => default;

        public KeyboardRepeat KeyboardRepeat => KeyboardRepeat.Default;

        public TimeSpan MessageDuration => IPlatformSettings.DefaultMessageDuration;

        public bool AutoHideScrollBars => true;

        public bool PasswordRevealDisabled => false;
    }
}
