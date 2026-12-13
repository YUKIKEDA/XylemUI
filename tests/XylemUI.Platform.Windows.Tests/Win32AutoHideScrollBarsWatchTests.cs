namespace XylemUI.Platform.Windows.Tests;

// How the settings learn that "Always show scrollbars" changed (row B10, design §13.1, "The scroll group"): Windows sends no
// WM_SETTINGCHANGE for it (the owner's check on PR #1314), so the settings add a handler to UISettings' AutoHideScrollBarsChanged,
// which comes on a thread of the thread pool and posts the reading again to the UI thread. No test changes a setting of Windows: a
// test calls the handler as the event source does, or a fake watch stands for it.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32AutoHideScrollBarsWatchTests(UiThreadFixture ui)
{
    /// <summary>
    /// The handler, called from a thread of the thread pool as UISettings calls it, makes the settings read again on the UI thread
    /// and tell the change once, marked with the scroll bars.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reader set by the test, put back after it, that returns true and counts its calls. The UI thread's queue made. Settings
    ///   made with Windows' own watch, kept by the test; a handler that records the settings' notices and whether each came on
    ///   the UI thread.
    ///
    /// Steps:
    /// - Make the reader return false. On a thread of the thread pool, call the watch's handler through its table; run the loop
    ///   until the reader was called once more.
    ///
    /// Expected:
    /// - The handler returned S_OK; one notice, marked with the scroll bars, on the UI thread; the settings hold false.
    /// </remarks>
    [Fact]
    public void Event_FromTheThreadPool_TellsOnceOnTheUiThread() =>
        ui.Invoke(() =>
        {
            Func<bool, bool> previousReader = Win32PlatformSettings.AutoHideScrollBarsReader;
            Func<nint, IDisposable?> previousWatcher = Win32PlatformSettings.AutoHideScrollBarsWatcher;
            try
            {
                int reads = 0;
                bool current = true;
                Win32PlatformSettings.AutoHideScrollBarsReader = _ =>
                {
                    reads++;
                    return current;
                };
                Win32AutoHideScrollBarsWatch? watch = null;
                Win32PlatformSettings.AutoHideScrollBarsWatcher = id => watch = Win32AutoHideScrollBarsWatch.Start(id);
                _ = Win32MessageLoop.Dispatcher;
                using var settings = new Win32PlatformSettings();
                Assert.NotNull(watch);
                var notices = new List<(PlatformSettingsChanges Changes, bool OnUiThread)>();
                settings.Changed += changes => notices.Add((changes, UiThread.CheckAccess()));
                int readsBefore = reads;
                current = false;
                int result = -1;

                using var watchdog = new LoopWatchdog();
                LoopTestHelpers.RunLoop(
                    watchdog,
                    () => reads > readsBefore,
                    () => result = Task.Run(() => AutoHideScrollBarsHandler.InvokeThroughTable(watch.Handler)).GetAwaiter().GetResult()
                );

                Assert.False(watchdog.Expired);
                Assert.Equal(0, result);
                Assert.Equal([(PlatformSettingsChanges.AutoHideScrollBars, true)], notices);
                Assert.False(settings.AutoHideScrollBars);
            }
            finally
            {
                Win32PlatformSettings.AutoHideScrollBarsReader = previousReader;
                Win32PlatformSettings.AutoHideScrollBarsWatcher = previousWatcher;
            }
        });

    /// <summary>
    /// An event that finds the value it had tells nothing: the event reads again, and only a value that changed is told.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reader set by the test, put back after it, that returns true and counts its calls; a fake watch that keeps the id it is
    ///   given. The UI thread's queue made. Settings made with them; a handler that records the settings' notices.
    ///
    /// Steps:
    /// - From a thread of the thread pool, post the reading again with the id, as the handler does; run the loop until the reader
    ///   was called once more.
    ///
    /// Expected:
    /// - No notice; the settings hold true.
    /// </remarks>
    [Fact]
    public void Event_TheSameValue_TellsNothing() =>
        ui.Invoke(() =>
        {
            Func<bool, bool> previousReader = Win32PlatformSettings.AutoHideScrollBarsReader;
            Func<nint, IDisposable?> previousWatcher = Win32PlatformSettings.AutoHideScrollBarsWatcher;
            try
            {
                int reads = 0;
                Win32PlatformSettings.AutoHideScrollBarsReader = _ =>
                {
                    reads++;
                    return true;
                };
                var watch = new FakeWatch();
                Win32PlatformSettings.AutoHideScrollBarsWatcher = id =>
                {
                    watch.Id = id;
                    return watch;
                };
                _ = Win32MessageLoop.Dispatcher;
                using var settings = new Win32PlatformSettings();
                var notices = new List<PlatformSettingsChanges>();
                settings.Changed += notices.Add;
                int readsBefore = reads;

                using var watchdog = new LoopWatchdog();
                LoopTestHelpers.RunLoop(
                    watchdog,
                    () => reads > readsBefore,
                    () => Task.Run(() => Win32PlatformSettings.PostReadAgain(watch.Id)).GetAwaiter().GetResult()
                );

                Assert.False(watchdog.Expired);
                Assert.Empty(notices);
                Assert.True(settings.AutoHideScrollBars);
            }
            finally
            {
                Win32PlatformSettings.AutoHideScrollBarsReader = previousReader;
                Win32PlatformSettings.AutoHideScrollBarsWatcher = previousWatcher;
            }
        });

    /// <summary>
    /// Disposing the settings stops their watch once, and an event posted after it reads nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reader set by the test, put back after it, that returns true and counts its calls; a fake watch that keeps the id it is
    ///   given and counts its disposals. The UI thread's queue made. Settings made with them.
    ///
    /// Steps:
    /// - Dispose the settings twice. From a thread of the thread pool, post the reading again with the id; then post a mark of the
    ///   test's own; run the loop until the mark ran.
    ///
    /// Expected:
    /// - The watch was disposed once; the reader was not called after the disposal.
    /// </remarks>
    [Fact]
    public void Dispose_StopsTheWatch_AndALaterEventReadsNothing() =>
        ui.Invoke(() =>
        {
            Func<bool, bool> previousReader = Win32PlatformSettings.AutoHideScrollBarsReader;
            Func<nint, IDisposable?> previousWatcher = Win32PlatformSettings.AutoHideScrollBarsWatcher;
            try
            {
                int reads = 0;
                Win32PlatformSettings.AutoHideScrollBarsReader = _ =>
                {
                    reads++;
                    return false;
                };
                var watch = new FakeWatch();
                Win32PlatformSettings.AutoHideScrollBarsWatcher = id =>
                {
                    watch.Id = id;
                    return watch;
                };
                _ = Win32MessageLoop.Dispatcher;
                var settings = new Win32PlatformSettings();
                settings.Dispose();
                settings.Dispose();
                int readsAfter = reads;
                bool marked = false;

                using var watchdog = new LoopWatchdog();
                LoopTestHelpers.RunLoop(
                    watchdog,
                    () => marked,
                    () =>
                        Task.Run(() =>
                            {
                                Win32PlatformSettings.PostReadAgain(watch.Id);
                                Win32MessageLoop.PostFromAnyThread(_ => marked = true, null);
                            })
                            .GetAwaiter()
                            .GetResult()
                );

                Assert.False(watchdog.Expired);
                Assert.Equal(1, watch.Disposals);
                Assert.Equal(readsAfter, reads);
            }
            finally
            {
                Win32PlatformSettings.AutoHideScrollBarsReader = previousReader;
                Win32PlatformSettings.AutoHideScrollBarsWatcher = previousWatcher;
            }
        });

    /// <summary>
    /// On this Windows the watch adds its handler to UISettings, which takes references to it, and disposing the watch removes the
    /// handler: UISettings gives its references back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows with <c>IUISettings5</c> (10 version 1903 or later), as the machines of the gate are.
    ///
    /// Steps:
    /// - Start a watch with an id no settings hold. Read the handler's references; take one of the test's own through its table;
    ///   dispose the watch; read the references again; release the test's reference.
    ///
    /// Expected:
    /// - The watch started; more than one reference after the start (the owner's and UISettings'); exactly one, the test's, after
    ///   the disposal.
    /// </remarks>
    [Fact]
    public void Start_AddsTheHandler_DisposeRemovesIt() =>
        ui.Invoke(() =>
        {
            Win32AutoHideScrollBarsWatch? watch = Win32AutoHideScrollBarsWatch.Start(0);
            Assert.NotNull(watch);
            AutoHideScrollBarsHandler* handler = watch.Handler;
            int whileAdded = handler->References;
            AutoHideScrollBarsHandler.AddRefThroughTable(handler);

            watch.Dispose();
            int afterRemoved = handler->References;
            AutoHideScrollBarsHandler.Release(handler);

            Assert.True(whileAdded > 1, $"references while added: {whileAdded}");
            Assert.Equal(1, afterRemoved);
        });

    /// <summary>
    /// The owner's check on a real machine (design §13.1, "OS の設定を読む"): turning "Always show scrollbars" on and off in Windows'
    /// settings makes the host's settings tell the change each time, with no window of XylemUI open. It waits for the owner, so it
    /// runs only when XYLEMUI_HAND_CHECK is 1, which no gate sets.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XYLEMUI_HAND_CHECK is 1. Settings made with Windows' own readers and watch; a handler that writes each notice, its time,
    ///   and the value the settings hold to <c>xylemui-hand-check\autohide.txt</c> under the user's temporary folder as it comes.
    ///
    /// Steps:
    /// - Run the loop until two notices marked with the scroll bars came, or two minutes passed. Meanwhile the owner turns
    ///   "Always show scrollbars" on, waits a few seconds, and turns it off.
    ///
    /// Expected:
    /// - Two lines marked AutoHideScrollBars, the first with false and the second with true.
    /// </remarks>
    [Fact]
    public void HandCheck_AlwaysShowScrollbars_EachToggleIsTold()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("XYLEMUI_HAND_CHECK") == "1",
            "A check the owner makes by hand: it waits for a setting of Windows to be changed."
        );
        string folder = Path.Combine(Path.GetTempPath(), "xylemui-hand-check");
        _ = Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "autohide.txt");
        File.WriteAllText(file, $"{TimeProvider.System.GetLocalNow():O} {Environment.OSVersion}, waiting for the toggles{Environment.NewLine}");
        var told = new List<bool>();
        ui.Invoke(() =>
        {
            _ = Win32MessageLoop.Dispatcher;
            using var settings = new Win32PlatformSettings();
            File.AppendAllText(file, $"at start: AutoHideScrollBars {settings.AutoHideScrollBars}{Environment.NewLine}");
            settings.Changed += changes =>
            {
                File.AppendAllText(
                    file,
                    $"{TimeProvider.System.GetLocalNow():O} told {changes}: AutoHideScrollBars {settings.AutoHideScrollBars}{Environment.NewLine}"
                );
                if ((changes & PlatformSettingsChanges.AutoHideScrollBars) != 0)
                {
                    told.Add(settings.AutoHideScrollBars);
                }
            };
            long start = TimeProvider.System.GetTimestamp();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(200));
            Win32MessageLoop.IterationHook = () =>
            {
                if (told.Count >= 2 || TimeProvider.System.GetElapsedTime(start) > TimeSpan.FromMinutes(2))
                {
                    Win32MessageLoop.Quit();
                }
            };
            try
            {
                _ = Win32MessageLoop.Run();
            }
            finally
            {
                Win32MessageLoop.IterationHook = null;
            }
        });

        Assert.Equal([false, true], told);
    }

    // A watch that keeps the settings' id and counts its disposals.
    private sealed class FakeWatch : IDisposable
    {
        public nint Id { get; set; }

        public int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }
}
