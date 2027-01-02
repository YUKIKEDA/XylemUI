using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What XylemApp tells the developer tools, and where their window opens (design §12.6). The tests open real windows, so they are a class
// of their own: a run of DevToolsTests on a machine in use opens none.
[Collection(UiThreadGroup.Name)]
public sealed class DevToolsWindowTests(UiThreadFixture ui)
{
    /// <summary>
    /// <c>XylemApp.Run</c> tells the tools that it starts, before the root function runs, which window it opened, that the window closed,
    /// and that it ended, also when the root wrapper throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools that record what they are told. The message loop's iteration hook asks the window to close, and quits 5 s after its first
    ///   iteration.
    ///
    /// Steps:
    /// - Run the app with a root function that notes itself; run it again with a root wrapper that throws.
    ///
    /// Expected:
    /// - "started", "root", "opened", "closed", "ended"; then "started", "ended", and the wrapper's exception.
    /// </remarks>
    [Fact]
    public void Run_TellsTheTools() =>
        ui.Invoke(() =>
        {
            // From the loop's first iteration: a slow start of the first window does not count.
            LoopWatchdog? watchdog = null;
            var host = new RecordingHost();
            IDevToolsHost? before = DevToolsSupport.Host;
            DevToolsSupport.Host = host;
            string[] first;
            try
            {
                Win32MessageLoop.IterationHook = () =>
                {
                    watchdog ??= new LoopWatchdog();
                    if (watchdog.Expired)
                    {
                        Win32MessageLoop.Quit(1);
                        return;
                    }

                    host.Core?.Controls.Close();
                };
                _ = XylemApp.Run(
                    () =>
                    {
                        host.Log.Add("root");
                        return Box();
                    },
                    new WindowOptions("Developer tools test", 100, 80)
                );
                first = [.. host.Log];
                host.Log.Clear();
                TestRootWrapper.Inner = static _ => throw new InvalidOperationException("The wrapper fails.");
                Assert.Throws<InvalidOperationException>(() => XylemApp.Run(Box, new WindowOptions("Developer tools test", 100, 80)));
            }
            finally
            {
                TestRootWrapper.Inner = null;
                Win32MessageLoop.IterationHook = null;
                DevToolsSupport.Host = before;
                watchdog?.Dispose();
            }

            Assert.False(watchdog!.Expired);
            Assert.Equal(["started", "root", "opened", "closed", "ended"], first);
            Assert.Equal(["started", "ended"], host.Log);
        });

    /// <summary>
    /// The tools are told of a window that another one owns, as of any window, and that it closed before its owner.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools that record what they are told; an app whose window declares an open window that it owns. The message loop's iteration
    ///   hook closes the app's window once the owned one opened, and quits 5 s after its first iteration.
    ///
    /// Steps:
    /// - Run the app.
    ///
    /// Expected:
    /// - "started", "opened", "opened owned", "closed owned", "closed", "ended".
    /// </remarks>
    [Fact]
    public void Run_TellsTheToolsOfAnOwnedWindow() =>
        ui.Invoke(() =>
        {
            LoopWatchdog? watchdog = null;
            var host = new RecordingHost();
            IDevToolsHost? before = DevToolsSupport.Host;
            DevToolsSupport.Host = host;
            try
            {
                Win32MessageLoop.IterationHook = () =>
                {
                    watchdog ??= new LoopWatchdog();
                    if (watchdog.Expired)
                    {
                        Win32MessageLoop.Quit(1);
                        return;
                    }

                    if (host.Core is { Owned: not null })
                    {
                        XylemApp.Windows[0].Close();
                    }
                };
                _ = XylemApp.Run(
                    () => Column(Window(Signal.Create(true), Box, new OwnedWindowOptions("Developer tools test, owned"))),
                    new WindowOptions("Developer tools test", 100, 80)
                );
            }
            finally
            {
                Win32MessageLoop.IterationHook = null;
                DevToolsSupport.Host = before;
                watchdog?.Dispose();
            }

            Assert.False(watchdog!.Expired);
            Assert.Equal(["started", "opened", "opened owned", "closed owned", "closed", "ended"], host.Log);
        });

    /// <summary>
    /// The tools' window opens where it can be seen, with the size it had, when the place it kept is on no monitor any more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools with a folder whose <c>window.json</c> says 640 by 480 at (-30000, -30000); an app with one window. The message loop's
    ///   iteration hook presses F12 once, closes the app's window once the tools' window is shown, and quits 5 s after its first
    ///   iteration.
    ///
    /// Steps:
    /// - Run the app; read the rectangle and the placement of the tools' window when it is shown.
    ///
    /// Expected:
    /// - The rectangle is on a monitor, and the size is 640 by 480.
    /// </remarks>
    [Fact]
    public void ToolsWindow_KeptOnNoMonitor_OpensOnOne() =>
        ui.Invoke(() =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "xylemui-test-" + Guid.NewGuid().ToString("N")[..12]);
            _ = Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "window.json"), """{"x":-30000,"y":-30000,"width":640,"height":480,"maximized":false}""");
            LoopWatchdog? watchdog = null;
            var host = new DevToolsHost(new DevToolsOptions { AllowConnections = false }) { Folder = folder };
            IDevToolsHost? before = DevToolsSupport.Host;
            DevToolsSupport.Host = host;
            bool pressed = false;
            bool onMonitor = false;
            WindowPlacement? shown = null;
            try
            {
                Win32MessageLoop.IterationHook = () =>
                {
                    watchdog ??= new LoopWatchdog();
                    if (shown is null && host.Screen?.Core?.Window is Win32PlatformWindow { Window: { } window } && IsWindowVisible(window.Hwnd))
                    {
                        shown = window.Placement;
                        onMonitor = IsOnMonitor(window.Hwnd);
                        host.Windows[0].Core.Controls.Close();
                        return;
                    }

                    if (watchdog.Expired)
                    {
                        Win32MessageLoop.Quit(1);
                        return;
                    }

                    if (!pressed && host.Windows.Count > 0)
                    {
                        pressed = host.TakesKey(
                            host.Windows[0].Core.UiWindow,
                            new KeyInput(KeyEventKind.Down, Key.F12, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero)
                        );
                    }
                };
                _ = XylemApp.Run(Box, new WindowOptions("Developer tools test", 100, 80));
            }
            finally
            {
                Win32MessageLoop.IterationHook = null;
                DevToolsSupport.Host = before;
                watchdog?.Dispose();
                Directory.Delete(folder, recursive: true);
            }

            Assert.True(pressed);
            Assert.Equal((640f, 480f), (shown?.Width, shown?.Height));
            Assert.True(onMonitor);
        });

    private static unsafe bool IsOnMonitor(HWND window)
    {
        RECT rect;
        Assert.NotEqual(0, (int)GetWindowRect(window, &rect));
        return MonitorFromRect(&rect, MONITOR.MONITOR_DEFAULTTONULL) != HMONITOR.NULL;
    }

    private sealed class RecordingHost : IDevToolsHost
    {
        public List<string> Log { get; } = [];

        public WindowCore? Core { get; private set; }

        public void RunStarted(UiDispatcher dispatcher) => Log.Add("started");

        public void WindowOpened(WindowCore core)
        {
            Core = core;
            Log.Add(core.Owned is null ? "opened" : "opened owned");
        }

        public void WindowClosed(WindowCore core)
        {
            Core = null;
            Log.Add(core.Owned is null ? "closed" : "closed owned");
        }

        public bool TakesKey(UiWindow window, in KeyInput input) => false;

        public void RunEnded() => Log.Add("ended");
    }
}
