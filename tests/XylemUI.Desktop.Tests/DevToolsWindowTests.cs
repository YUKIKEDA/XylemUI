using XylemUI.Platform.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What XylemApp tells the developer tools (design §12.6). The test opens a real window, so it is a class of its own: a run of
// DevToolsTests on a machine in use opens none.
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

        public bool TakesKey(UiTree tree, in KeyInput input) => false;

        public void RunEnded() => Log.Add("ended");
    }
}
