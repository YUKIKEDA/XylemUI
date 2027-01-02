using XylemUI.Platform.Windows;
using XylemUI.Text;

namespace XylemUI.Desktop.Tests;

// The window of an app as XylemApp.Run makes it (XylemApp.OpenWindow: design §6.0, "The order of creation", steps 4 to 7), for the
// tests of a real window: the Windows host's window, hidden unless asked to show after its first frame, on WARP when asked, opened
// by a host of the tests' own (TestHost). The tests run the loop themselves, so nothing sets a dispatcher, a context, or OLE, as
// before row PL1 (Issue #928). The window owns its host, whose fonts its text tools are made from: one it makes, or one a test that
// watches the window's creation made and gives it (useWarp is then the host's).
internal sealed class TestWindow : IDisposable
{
    private readonly TextContext _text;
    private bool _disposed;

    public TestWindow(Func<Element> root, WindowOptions options, bool show = false, bool useWarp = false, TestHost? host = null)
    {
        Host = host ?? new TestHost(useWarp);
        try
        {
            _text = new TextContext(Host.Fonts);
            try
            {
                Core = XylemApp.OpenWindow(Host, new UiTree(_text), Host.Atlas, root, options, show);
            }
            catch
            {
                _text.Dispose();
                throw;
            }
        }
        catch
        {
            Host.Dispose();
            throw;
        }
    }

    // After the window closed and its root scope was disposed.
    public event EventHandler? Closed
    {
        add => Core.Closed += value;
        remove => Core.Closed -= value;
    }

    public WindowCore Core { get; }

    public TestHost Host { get; }

    public UiTree Tree => Core.Tree;

    public Win32Window Window => Host.Window!.Window;

    public WindowFrames Frames => Core.Frames;

    // The window's frame scheduler, one of those the loop waits for (design §6.0.1).
    public Win32FrameScheduler Scheduler => Host.Window!.Frames;

    public WindowInput Input => Core.Input;

    public ScopeHandle RootScope => Core.RootScope;

    // The core disposes the root and the window; the text tools and then the host, which owns the fonts, go after it, as XylemApp.Run
    // disposes them.
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Core.Dispose();
        _text.Dispose();
        Host.Dispose();
    }
}

// A host for the tests' windows: it opens the Windows host's window (Win32PlatformWindow) on WARP when asked, on one
// device as the Windows host does, and sets no dispatcher, synchronization context, or OLE, as the tests opened windows before row PL1 (design §6.0, "4a の形";
// Issue #928). Its settings are the Windows host's, read when it is made: a test that sets their readers sets them before. Its fonts
// are DirectWrite's, made with it and disposed with it, and its rasterizers DirectWrite's, as the Windows host's. It records the
// codes it is asked to quit with, quitting the message loop with each as the Windows host does, and the URIs it is asked to open,
// opening none. The function that wraps the renderer and the message hook, when given, go to each window it opens (as
// Win32PlatformApp.WrapTarget does, and Win32Window.MessageHook), before the window core connects. The clock, when given, is the
// device's, whose waits between the tries to make it again after a loss the test advances (design §5.0.2).
internal sealed class TestHost(
    bool useWarp,
    Func<IRenderTarget, IRenderTarget>? wrapTarget = null,
    Func<Win32Window, uint, bool>? messageHook = null,
    TimeProvider? time = null
) : IPlatformApp
{
    private readonly Win32PlatformSettings _settings = new();
    private readonly DirectWriteFontProvider _fonts = new();
    private readonly Win32Graphics _graphics = new(useWarp, time);
    private GlyphAtlas? _atlas;

    // The atlas its windows share, as an app's do (design §6.0.1, "グリフアトラス"); the windows go before the host.
    public GlyphAtlas Atlas => _atlas ??= new GlyphAtlas(CreateRasterizer);

    public List<int> Quits { get; } = [];

    // The device of the windows it opens.
    public Win32Graphics Graphics => _graphics;

    // The window opened last; kept after it is disposed.
    public Win32PlatformWindow? Window { get; private set; }

    // What wraps each window it opens before the window core gets it, for a test that records the core's calls; null gives the
    // window itself.
    public Func<IPlatformWindow, IPlatformWindow>? WrapWindow { get; init; }

    public UiDispatcher Dispatcher => Win32MessageLoop.Dispatcher;

    public IFontProvider Fonts => _fonts;

    public IPlatformSettings Settings => _settings;

    public IClipboard Clipboard { get; } = new Win32Clipboard();

    public System.Text.Rune KeyCharacter(Key key) => Win32Keys.Character(key);

    // The URIs given to LaunchUriAsync, which opens none (design §6.0, "URI を開く口", question 7): a test window never opens an
    // app on the screen. It refuses what the Windows host refuses, with the same check.
    public List<Uri> Launched { get; } = [];

    public Task<bool> LaunchUriAsync(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        UiThread.VerifyAccess();
        if (!Launcher.Accepts(uri))
        {
            return Task.FromResult(false);
        }

        Launched.Add(uri);
        return Task.FromResult(true);
    }

    // The paths given to LaunchFileAsync and RevealPathAsync, which open nothing either (design §6.0, "ファイルを開く口と選んで示す口"):
    // no test opens Explorer or an app. They refuse what the Windows host refuses, with the same check.
    public List<string> LaunchedFiles { get; } = [];

    public List<string> RevealedPaths { get; } = [];

    public Task<bool> LaunchFileAsync(string path) => Record(path, LaunchedFiles);

    public Task<bool> RevealPathAsync(string path) => Record(path, RevealedPaths);

    public WindowCore? WindowAt(System.Numerics.Vector2 screenPoint) => null;

    public IGlyphRasterizer CreateRasterizer() => new DirectWriteGlyphRasterizer();

    private static Task<bool> Record(string path, List<string> list)
    {
        ArgumentNullException.ThrowIfNull(path);
        UiThread.VerifyAccess();
        if (!Launcher.AcceptsPath(path))
        {
            return Task.FromResult(false);
        }

        list.Add(path);
        return Task.FromResult(true);
    }

    public IPlatformWindow OpenWindow(WindowCore core, WindowSpec spec, IPlatformWindow? owner = null)
    {
        Window = new Win32PlatformWindow(
            core,
            _settings,
            spec.Title,
            spec.Width,
            spec.Height,
            wrapTarget: wrapTarget,
            titleBar: spec.TitleBar,
            backdrop: spec.Backdrop,
            graphics: _graphics
        );
        Window.Window.MessageHook = messageHook;
        return WrapWindow is null ? Window : WrapWindow(Window);
    }

    public int Run() => Win32MessageLoop.Run();

    public void Quit(int exitCode)
    {
        Quits.Add(exitCode);
        Win32MessageLoop.Quit(exitCode);
    }

    public void Wake() => Win32MessageLoop.Wake();

    public ISessionEnd? SessionEnd { get; set; }

    public IPlatformTrayIcon AddTrayIcon(TrayIcon icon) => throw new NotSupportedException();

    public IPlatformNotifications Notifications => throw new NotSupportedException();

    // The atlas, then in Win32PlatformApp.Dispose's order: the device, then the settings, which remove their AutoHideScrollBarsChanged handler, then
    // the fonts.
    public void Dispose()
    {
        _atlas?.Dispose();
        _graphics.Dispose();
        _settings.Dispose();
        _fonts.Dispose();
    }
}
