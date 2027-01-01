using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The Windows host's file dialogs (row D6, design §6.0.3, "ファイルのダイアログ"): the shell's dialog on a thread of its own, owned
// by a real window, closed by the token, and the owner that is kept until the dialog has closed. Each test opens a real dialog,
// which the token closes: the user never has to answer it.
[Collection(UiThreadGroup.Name)]
public sealed class Win32FileDialogsTests(UiThreadFixture ui)
{
    /// <summary>
    /// The dialog runs on a thread of its own in the single-threaded apartment, with the process's Per Monitor v2 awareness, and a
    /// token cancelled while it is open closes it: the task completes on the UI thread without a choice (design §6.0.3, "スレッド",
    /// "DPI", and "取り消し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host and a hidden window on the UI thread; the loop's watchdog stops it 5 s after the dialog's first folder.
    ///
    /// Steps:
    /// - Open a file dialog owned by the window with a token; on the dialog's thread, record its ID, apartment, and DPI awareness.
    /// - Run the loop; once the dialog's thread has started, cancel the token 300 ms later; stop the loop when the task completes.
    ///
    /// Expected:
    /// - The dialog's thread is not the UI thread, is in the single-threaded apartment, and is Per Monitor v2 aware.
    /// - The task completed before the watchdog, on the UI thread, with null.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void Dialog_RunsOnAnStaThreadWithPerMonitorV2_AndTheTokenClosesIt() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            using var window = new Win32Window("owner", 200, 100);
            int uiThread = Environment.CurrentManagedThreadId;
            int dialogThread = 0;
            ApartmentState apartment = ApartmentState.Unknown;
            bool perMonitorV2 = false;
            using var trace = new DialogTrace();
            Win32FileDialogs dialogs = trace.Dialogs(window, () =>
            {
                dialogThread = Environment.CurrentManagedThreadId;
                apartment = Thread.CurrentThread.GetApartmentState();
                perMonitorV2 = AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2) != BOOL.FALSE;
            });
            using var close = new CancellationTokenSource();
            Task<string[]?>? shown = null;
            int completedOn = 0;
            using LoopWatchdog watchdog = trace.Watchdog();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
            long cancelAt = 0;
            LoopTestHelpers.RunLoop(
                watchdog,
                () =>
                {
                    if (cancelAt == 0 && trace.Started)
                    {
                        cancelAt = Environment.TickCount64 + 300;
                    }

                    if (cancelAt != 0 && Environment.TickCount64 >= cancelAt)
                    {
                        close.Cancel();
                    }

                    return completedOn != 0;
                },
                () =>
                {
                    shown = dialogs.ShowAsync(new FileDialogRequest(FileDialogKind.OpenFile, new OpenFileOptions()), close.Token);
                    _ = shown.ContinueWith(
                        _ => completedOn = Environment.CurrentManagedThreadId,
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                }
            );

            Assert.False(watchdog.Expired, trace.ToString());
            Assert.NotEqual(uiThread, dialogThread);
            Assert.Equal(ApartmentState.STA, apartment);
            Assert.True(perMonitorV2);
            Assert.Equal(uiThread, completedOn);
            Assert.True(shown!.IsCompletedSuccessfully);
            Assert.Null(shown.Result);
        });

    /// <summary>
    /// A token cancelled while the dialog starts, just after its window shows, or once it has shown for a while, closes it each
    /// time: a close waits for the point where the dialog takes it (design §6.0.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host and a shown window on the UI thread; the watchdog stops each loop 5 s after the dialog's first folder.
    ///
    /// Steps:
    /// - Five times: open a file dialog owned by the window with a token; cancel the token the given time after the dialog's
    ///   thread started; run the loop until the task completes.
    ///
    /// Expected:
    /// - Every task completed within 5 s of the dialog's first folder with null, and the dialog's thread has no visible window left.
    /// </remarks>
    /// <param name="delay">The time from the start of the dialog's thread to the cancel, in milliseconds.</param>
    [Theory]
    [Trait("Category", "OsTiming")]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(1000)]
    public void TokenCancelledAnyTime_ClosesTheDialog(int delay) =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            using var window = new Win32Window("owner", 200, 100);
            window.Show();
            for (int run = 0; run < 5; run++)
            {
                using var trace = new DialogTrace();
                Win32FileDialogs dialogs = trace.Dialogs(window);
                using var close = new CancellationTokenSource();
                Task<string[]?>? shown = null;
                long cancelAt = 0;
                using LoopWatchdog watchdog = trace.Watchdog();
                using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(10));
                LoopTestHelpers.RunLoop(
                    watchdog,
                    () =>
                    {
                        _ = trace.Windows();
                        if (cancelAt == 0 && trace.Started)
                        {
                            cancelAt = Environment.TickCount64 + delay;
                        }

                        if (cancelAt != 0 && !close.IsCancellationRequested && Environment.TickCount64 >= cancelAt)
                        {
                            trace.Mark("token cancelled");
                            close.Cancel();
                        }

                        return trace.Completed(shown);
                    },
                    () => shown = dialogs.ShowAsync(new FileDialogRequest(FileDialogKind.OpenFile, new OpenFileOptions()), close.Token)
                );

                bool expired = watchdog.Expired;
                trace.CloseLeftOpen(close, shown);
                string message = $"run {run}: {trace}";
                Assert.False(expired, message);
                Assert.True(shown!.IsCompletedSuccessfully, message);
                Assert.Null(shown.Result);
                Assert.Empty(trace.Windows());
            }
        });

    /// <summary>
    /// A window asked to be destroyed while its dialog is open is hidden and kept, the dialog closes, and the window is destroyed
    /// once the dialog's thread has returned (design §6.0.3, "持ち主の窓が閉じる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host and a shown window on the UI thread whose destruction waits for its dialogs; the watchdog stops the loop
    ///   5 s after the dialog's first folder.
    ///
    /// Steps:
    /// - Open a save dialog owned by the window; once its thread has started, wait 300 ms and dispose the window; read whether it
    ///   still exists and is visible. Run the loop until the task completes.
    ///
    /// Expected:
    /// - Right after the dispose, the window exists and is not visible.
    /// - The task completed before the watchdog with null, and the window no longer exists.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void WindowDisposedWhileItsDialogIsOpen_IsHidden_ThenDestroyedAfterTheDialog() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            var window = new Win32Window("owner", 200, 100);
            window.Show();
            using var trace = new DialogTrace();
            Win32FileDialogs dialogs = trace.Dialogs(window);
            window.DestroyDeferral = dialogs.DeferDestroy;
            HWND hwnd = window.Hwnd;
            Task<string[]?>? shown = null;
            bool existedAfterDispose = false;
            bool visibleAfterDispose = true;
            long disposeAt = 0;
            using LoopWatchdog watchdog = trace.Watchdog();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
            try
            {
                LoopTestHelpers.RunLoop(
                    watchdog,
                    () =>
                    {
                        if (disposeAt == 0 && trace.Started)
                        {
                            disposeAt = Environment.TickCount64 + 300;
                        }
                        else if (disposeAt > 0 && Environment.TickCount64 >= disposeAt)
                        {
                            disposeAt = -1;
                            window.Dispose();
                            existedAfterDispose = IsWindow(hwnd) != BOOL.FALSE;
                            visibleAfterDispose = IsWindowVisible(hwnd) != BOOL.FALSE;
                        }

                        return shown is { IsCompleted: true };
                    },
                    () => shown = dialogs.ShowAsync(new FileDialogRequest(FileDialogKind.SaveFile, new SaveFileOptions()), CancellationToken.None)
                );
            }
            finally
            {
                window.DestroyDeferral = null;
                window.Dispose();
            }

            Assert.False(watchdog.Expired, trace.ToString());
            Assert.True(existedAfterDispose);
            Assert.False(visibleAfterDispose);
            Assert.True(shown!.IsCompletedSuccessfully);
            Assert.Null(shown.Result);
            Assert.False(IsWindow(hwnd) != BOOL.FALSE);
        });

    /// <summary>
    /// A window whose owned window waits for its dialog waits too, since Windows destroys the windows a window owns with it: the last
    /// of the owned ones to go destroys the owner (design §6.0.3, "持ち主の窓が閉じる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host, a hidden window, and a hidden window it owns, which waits as if its dialog were open.
    ///
    /// Steps:
    /// - Dispose the owned window and then its owner; let the owned one go and dispose it again, as its dialog does when it closed.
    ///
    /// Expected:
    /// - After the first two calls both windows exist; after the last one neither does.
    /// </remarks>
    [Fact]
    public void OwnerOfAWindowThatWaitsForItsDialog_IsDestroyedAfterIt() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            var owner = new Win32Window("owner", 200, 100);
            var owned = new Win32Window("owned", 100, 100, TitleBarKind.System, owner: owner) { DestroyDeferral = static () => true };

            owned.Dispose();
            owner.Dispose();
            bool bothWaited = owned.IsAlive && owner.IsAlive;
            owned.DestroyDeferral = null;
            owned.Dispose();

            Assert.True(bothWaited);
            Assert.False(owned.IsAlive);
            Assert.False(owner.IsAlive);
        });

    /// <summary>
    /// A token cancelled while the save dialog's question whether to replace a file is open answers the question No and closes the
    /// dialog: the task completes without a choice, the file is not replaced, and the dialog's thread has no window left (design
    /// §6.0.3, "取り消し": the box in front gets its safe answer, never Yes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host and a hidden window on the UI thread; a folder of the test's own under the temporary folder, with one file in
    ///   it; the watchdog stops the loop 5 s after the dialog's first folder, and does not count the time in which the dialog's thread
    ///   handles no posted message.
    ///
    /// Steps:
    /// - Open a save dialog owned by the window in that folder, with the file's name and the question on. Once the dialog has
    ///   reported its first folder and its Save button (the child with the ID <c>IDOK</c>) shows and is enabled, press the button as
    ///   its own click tells the dialog (<c>WM_COMMAND</c> with <c>BN_CLICKED</c> and the button's window), again every 250 ms while
    ///   the dialog is enabled, alone, and done with the press before; once a second window shows on the dialog's thread, cancel the token.
    ///   Run the loop until the task completes.
    ///
    /// Expected:
    /// - The second window showed.
    /// - The task completed before the watchdog with null, and no window of the dialog's thread is left.
    /// - The file is unchanged and the folder is removed at the end.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void TokenCancelledWhileTheReplaceQuestionIsOpen_ClosesBoth() =>
        ui.Invoke(() =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "XylemUI.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "existing.txt");
            File.WriteAllText(file, "kept");
            try
            {
                using var app = new Win32PlatformApp();
                using var window = new Win32Window("owner", 200, 100);
                using var trace = new DialogTrace();
                Win32FileDialogs dialogs = trace.Dialogs(window, DialogTrace.Beat);

                // The request as FileDialogQueue makes it from SaveFileOptions: the record's constructor takes none of the options'
                // values. A request made with the constructor alone left the name box empty and the overwrite question off, so Save
                // did nothing (a local run on 2026-12-24 logged the empty box at each press; this was the CI failures' cause).
                var request = new FileDialogRequest(FileDialogKind.SaveFile, new SaveFileOptions())
                {
                    SuggestedFolder = folder,
                    SuggestedFileName = "existing.txt",
                    ShowOverwritePrompt = true,
                };
                using var close = new CancellationTokenSource();
                Task<string[]?>? shown = null;
                long nextPress = 0;
                int beatsAtPress = -2;
                bool questionShown = false;
                using LoopWatchdog watchdog = trace.Watchdog();
                using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
                LoopTestHelpers.RunLoop(
                    watchdog,
                    () =>
                    {
                        List<HWND> shownWindows = trace.Windows();
                        trace.WaitWhileSilent();
                        if (!close.IsCancellationRequested)
                        {
                            // The Save button is pressed as its own click tells the dialog: the button's ID with BN_CLICKED, and
                            // the button's window. The press is repeated every 250 ms until the question shows, so that a press
                            // that comes before the dialog takes commands is not the only one, and only while the dialog is
                            // enabled: a press after the question opened would reach the dialog behind it. While a press still waits
                            // in the thread's queue, no other follows it: each would open a question of its own once the thread goes
                            // on (Issue #2311).
                            bool due =
                                trace.Ready
                                && shownWindows.Count == 1
                                && Environment.TickCount64 >= nextPress
                                && DialogTrace.Beats - beatsAtPress >= 2;
                            HWND save = due && IsWindowEnabled(shownWindows[0]) != BOOL.FALSE ? GetDlgItem(shownWindows[0], IDOK) : HWND.NULL;
                            if (save != HWND.NULL && IsWindowVisible(save) != BOOL.FALSE && IsWindowEnabled(save) != BOOL.FALSE)
                            {
                                nextPress = Environment.TickCount64 + 250;
                                trace.Mark("Save pressed");
                                _ = PostMessageW(shownWindows[0], WM.WM_COMMAND, IDOK | (BN.BN_CLICKED << 16), (nint)save);
                                beatsAtPress = DialogTrace.Beats;
                            }
                            else if (shownWindows.Count >= 2)
                            {
                                questionShown = true;
                                trace.Mark("token cancelled");
                                close.Cancel();
                            }
                        }

                        return trace.Completed(shown);
                    },
                    () => shown = dialogs.ShowAsync(request, close.Token)
                );

                bool expired = watchdog.Expired;
                trace.CloseLeftOpen(close, shown);
                Assert.True(questionShown, trace.ToString());
                Assert.False(expired, trace.ToString());
                Assert.True(shown!.IsCompletedSuccessfully, trace.ToString());
                Assert.Null(shown.Result);
                Assert.Empty(trace.Windows());
                Assert.Equal("kept", File.ReadAllText(file));
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        });

    /// <summary>
    /// The owner can not be used while its dialog is open, and can be used again once the task has completed (design §6.0.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host and a shown window on the UI thread; the watchdog stops the loop 5 s after the dialog's first folder.
    ///
    /// Steps:
    /// - Open a file dialog owned by the window with a token. Once the dialog's window shows, read whether the owner is enabled and
    ///   cancel the token. Run the loop until the task completes; read it again.
    ///
    /// Expected:
    /// - The owner was enabled before, disabled while the dialog showed, and enabled after the task completed.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void Owner_IsDisabledWhileTheDialogShows_AndEnabledAfter() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            using var window = new Win32Window("owner", 200, 100);
            window.Show();
            using var trace = new DialogTrace();
            Win32FileDialogs dialogs = trace.Dialogs(window);
            using var close = new CancellationTokenSource();
            Task<string[]?>? shown = null;
            bool enabledBefore = IsWindowEnabled(window.Hwnd) != BOOL.FALSE;
            bool? enabledWhileShown = null;
            using LoopWatchdog watchdog = trace.Watchdog();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
            LoopTestHelpers.RunLoop(
                watchdog,
                () =>
                {
                    if (enabledWhileShown is null && trace.Windows().Count > 0)
                    {
                        enabledWhileShown = IsWindowEnabled(window.Hwnd) != BOOL.FALSE;
                        trace.Mark("token cancelled");
                        close.Cancel();
                    }

                    return trace.Completed(shown);
                },
                () => shown = dialogs.ShowAsync(new FileDialogRequest(FileDialogKind.OpenFile, new OpenFileOptions()), close.Token)
            );

            bool expired = watchdog.Expired;
            trace.CloseLeftOpen(close, shown);
            Assert.False(expired, trace.ToString());
            Assert.True(enabledBefore);
            Assert.False(enabledWhileShown, trace.ToString());
            Assert.True(shown!.IsCompletedSuccessfully, trace.ToString());
            Assert.True(IsWindowEnabled(window.Hwnd) != BOOL.FALSE);
        });

    /// <summary>
    /// A token cancelled as soon as the dialog's window shows closes it however long the dialog leaves the first cancels unanswered,
    /// and the cancels through its window stop once it has closed (design §6.0.3, "取り消し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host and a shown window on the UI thread; the watchdog stops the loop 5 s after the dialog's first folder.
    ///
    /// Steps:
    /// - Open a file dialog owned by the window with a token; cancel the token once the dialog's window shows. Run the loop until the
    ///   task completes; read the number of cancels posted to the dialog's window, run the loop 500 ms more, and read it again.
    ///
    /// Expected:
    /// - The task completed before the watchdog with null, and the dialog's thread has no visible window left.
    /// - The number of cancels posted did not change after the task completed.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void TokenCancelledAsTheWindowShows_ClosesIt_AndTheCancelsStopAfter() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            using var window = new Win32Window("owner", 200, 100);
            window.Show();
            using var trace = new DialogTrace();
            Win32FileDialogs dialogs = trace.Dialogs(window);
            using var close = new CancellationTokenSource();
            Task<string[]?>? shown = null;
            using LoopWatchdog watchdog = trace.Watchdog();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
            LoopTestHelpers.RunLoop(
                watchdog,
                () =>
                {
                    if (!close.IsCancellationRequested && trace.Windows().Count > 0)
                    {
                        trace.Mark("token cancelled");
                        close.Cancel();
                    }

                    return trace.Completed(shown);
                },
                () => shown = dialogs.ShowAsync(new FileDialogRequest(FileDialogKind.OpenFile, new OpenFileOptions()), close.Token)
            );

            bool expired = watchdog.Expired;
            trace.CloseLeftOpen(close, shown);
            int postedAtTheEnd = trace.CancelsPosted;
            long after = Environment.TickCount64 + 500;
            using var settle = new LoopWatchdog();
            LoopTestHelpers.RunLoop(settle, () => Environment.TickCount64 >= after, () => { });
            Assert.False(expired, trace.ToString());
            Assert.True(shown!.IsCompletedSuccessfully, trace.ToString());
            Assert.Null(shown.Result);
            Assert.Empty(trace.Windows());
            Assert.Equal(postedAtTheEnd, trace.CancelsPosted);
        });

    // The visible top-level windows of a thread.
    private static unsafe List<HWND> VisibleWindows(uint thread) => ThreadWindows(thread, &AddVisible);

    // Every top-level window of a thread, with its class, whether it is visible and enabled, and its title.
    private static unsafe string DescribeWindows(uint thread)
    {
        var text = new StringBuilder();
        char* buffer = stackalloc char[128];
        foreach (HWND window in ThreadWindows(thread, &AddAny))
        {
            int length = GetClassNameW(window, buffer, 128);
            string name = new(buffer, 0, Math.Max(length, 0));
            length = GetWindowTextW(window, buffer, 128);
            string title = new(buffer, 0, Math.Max(length, 0));
            _ = text.Append(
                CultureInfo.InvariantCulture,
                $"[{name} '{title}' visible={IsWindowVisible(window) != BOOL.FALSE} enabled={IsWindowEnabled(window) != BOOL.FALSE}] "
            );
        }

        return text.Length == 0 ? "none" : text.ToString().TrimEnd();
    }

    private static unsafe List<HWND> ThreadWindows(uint thread, delegate* unmanaged<HWND, LPARAM, BOOL> add)
    {
        var found = new List<HWND>();
        GCHandle handle = GCHandle.Alloc(found);
        try
        {
            _ = EnumThreadWindows(thread, add, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return found;
    }

    [UnmanagedCallersOnly]
    private static BOOL AddAny(HWND window, LPARAM list)
    {
        ((List<HWND>)GCHandle.FromIntPtr(list).Target!).Add(window);
        return BOOL.TRUE;
    }

    [UnmanagedCallersOnly]
    private static BOOL AddVisible(HWND window, LPARAM list)
    {
        if (IsWindowVisible(window) != BOOL.FALSE)
        {
            ((List<HWND>)GCHandle.FromIntPtr(list).Target!).Add(window);
        }

        return BOOL.TRUE;
    }

    // What a test saw of its dialog, each with the time since the trace began: the failure messages say how far the test came.
    private sealed class DialogTrace : IDisposable
    {
        // The limit before the dialog's first folder, where a close takes effect (design §6.0.3): the time before it is the OS
        // loading the dialog, which a night run of PR #1641 on a loaded PC saw take 3.4 s and a CI run of PR #1919 8.5 s (run
        // 51977207319, Issue #2124). Its own limit is ten times the longest; the watchdog's 5 s count from the first folder.
        private static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(85);

        // The beats of the one dialog's thread there is.
        private static int _beats;

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly StringBuilder _lines = new();
        private readonly ManualResetEventSlim _started = new();
        private readonly ManualResetEventSlim _ready = new();
        private uint _thread;
        private int _windowCount = -1;
        private bool _completed;
        private int _cancelsPosted;
        private int _seenBeats = -1;
        private long _seenAt;
        private bool _silent;
        private LoopWatchdog? _watchdog;

        // The host, whose dialog's thread and every close are marked; started runs on the dialog's thread first.
        public Win32FileDialogs Dialogs(Win32Window owner, Action? started = null) =>
            new(owner)
            {
                DialogThreadStarted = () =>
                {
                    _thread = GetCurrentThreadId();
                    Mark("dialog thread started");
                    started?.Invoke();
                    _started.Set();
                },
                CloseCalling = () => Mark("Close called"),
                CloseAttempted = result => Mark($"Close returned 0x{result:X8}"),
                CancelPosted = posted =>
                {
                    _ = Interlocked.Increment(ref _cancelsPosted);
                    Mark("posted " + posted);
                },
                Ready = () =>
                {
                    Mark("first folder");
                    _ready.Set();
                    Volatile.Read(ref _watchdog)?.Restart();
                },
            };

        // A watchdog whose 5 s count from the dialog's first folder, with the load's own limit before it. The dialog's thread
        // restarts the last one made at its first folder; one made after the first folder counts from then.
        public LoopWatchdog Watchdog()
        {
            var watchdog = new LoopWatchdog(LoadLimit);
            _ = Interlocked.Exchange(ref _watchdog, watchdog);
            if (Ready)
            {
                watchdog.Restart();
            }

            return watchdog;
        }

        // Whether the dialog reported its first folder, from when it takes a press and a close.
        public bool Ready => _ready.IsSet;

        // The cancels posted to the dialog's window or the window in front of it, from the dialog's thread.
        public int CancelsPosted => Volatile.Read(ref _cancelsPosted);

        // Whether the dialog's thread has started.
        public bool Started => _started.IsSet;

        // The visible windows of the dialog's thread; a change of their number is marked.
        public List<HWND> Windows()
        {
            List<HWND> windows = _started.IsSet ? VisibleWindows(_thread) : [];
            if (windows.Count != _windowCount)
            {
                _windowCount = windows.Count;
                Mark($"{windows.Count} visible windows");
            }

            return windows;
        }

        // The beats of the timer on the dialog's thread. The OS makes a timer's message only when no posted one waits, so the second
        // beat after a press tells that the thread took the press; the first can be one it took before. An answer to a sent message
        // would not tell: a thread that waits for a COM call answers those and leaves the posted ones.
        public static int Beats => Volatile.Read(ref _beats);

        // Starts the beats, on the dialog's thread; the timer ends with the thread.
        public static unsafe void Beat()
        {
            Volatile.Write(ref _beats, 0);
            Assert.NotEqual(0u, SetTimer(HWND.NULL, 0, 20, &OnBeat));
        }

        // Starts the watchdog's 5 s again while the thread has not beaten for 250 ms, as nothing that the test asks of the dialog can
        // happen then; LoadLimit, from the start of the trace, bounds that. On runners of GitHub Actions the thread handled no press
        // for 4.7 s and 5.9 s after the dialog showed (Issue #2311). The start and the end of a silence are marked.
        public void WaitWhileSilent()
        {
            if (!Ready)
            {
                return;
            }

            int beats = Beats;
            long now = _clock.ElapsedMilliseconds;
            if (beats != _seenBeats)
            {
                _seenBeats = beats;
                _seenAt = now;
            }

            bool silent = now - _seenAt > 250;
            if (silent != _silent)
            {
                _silent = silent;
                Mark(silent ? "the dialog's thread is silent" : "the dialog's thread goes on");
            }

            if (silent && !_completed && _clock.Elapsed < LoadLimit)
            {
                Volatile.Read(ref _watchdog)?.Restart();
            }
        }

        [UnmanagedCallersOnly]
        private static void OnBeat(HWND window, uint message, nuint id, uint time) => Interlocked.Increment(ref _beats);

        // Whether the task has completed; its completion is marked.
        public bool Completed(Task<string[]?>? shown)
        {
            if (!_completed && shown is { IsCompleted: true })
            {
                _completed = true;
                Mark($"task {shown.Status}");
            }

            return _completed;
        }

        // Closes a dialog that a failed test left open, so that it does not reach the next test; marks whether it ended within the
        // watchdog's time.
        public void CloseLeftOpen(CancellationTokenSource close, Task<string[]?>? shown)
        {
            if (shown is null || shown.IsCompleted)
            {
                return;
            }

            Mark("left open: token cancelled");
            close.Cancel();
            using LoopWatchdog watchdog = Watchdog();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
            LoopTestHelpers.RunLoop(
                watchdog,
                () =>
                {
                    _ = Windows();
                    return Completed(shown);
                },
                () => { }
            );
            if (!_completed)
            {
                Mark("still open after the cancel, with the windows of its thread " + DescribeWindows(_thread));
            }
        }

        public void Mark(string text)
        {
            lock (_lines)
            {
                _ = _lines.Append(CultureInfo.InvariantCulture, $"{_clock.ElapsedMilliseconds} ms: {text}; ");
            }
        }

        public override string ToString()
        {
            lock (_lines)
            {
                return _lines.ToString();
            }
        }

        public void Dispose()
        {
            _started.Dispose();
            _ready.Dispose();
        }
    }
}
