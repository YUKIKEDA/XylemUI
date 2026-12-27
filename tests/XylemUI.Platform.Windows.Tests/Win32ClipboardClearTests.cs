using System.Collections.Concurrent;
using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// IClipboard.ClearAfter on the clipboard of Windows (row PL6, design §6.0, "時間で消す（行 PL6）"): the check by the clipboard's
// sequence number, the tries while another thread holds it open, the clear at the app's end, at the session's end, and when the
// PC wakes. Each test puts the text the clipboard held back after it. Another process may hold the clipboard open for a moment
// (the clipboard history reads what a set wrote), so the steps that write try again for up to two seconds, as in
// TextEditingPlatformTests (Issue #585); the clear tries again by itself.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32ClipboardClearTests(UiThreadFixture ui)
{
    /// <summary>
    /// The clear empties the real clipboard when it still holds what was written, and leaves what was written since, by the
    /// sequence number alone: the same text written again stays (design §6.0, "まだ自分の中身か").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard of the app tier on a queue the test runs, and a second clipboard that stands for another program.
    ///
    /// Steps:
    /// - Set "secret" as <see cref="ClipboardPrivacy.Secret"/>; ask for 0; run the queue until the clipboard has no text. Set
    ///   "secret" again; ask for 0; set "secret" through the second clipboard; run the queue for 300 milliseconds.
    ///
    /// Expected:
    /// - Both asks return true. The first leaves no text; the second leaves the second clipboard's "secret".
    /// </remarks>
    [Fact]
    public void ClearAfter_EmptiesWhatIsStillOurs_AndLeavesAnotherWrite() =>
        ui.Invoke(() =>
        {
            var queue = new Queue();
            var clipboard = new Win32Clipboard(static () => Win32Clipboard.Owner, [.. Win32Clipboard.PrivacyFormatsOf], TimeProvider.System, queue);
            var other = new Win32Clipboard();
            Restoring(other, () =>
            {
                Assert.True(Eventually(() => clipboard.SetText("secret", ClipboardPrivacy.Secret)));
                Assert.True(clipboard.ClearAfter(TimeSpan.Zero));
                Assert.True(queue.RunUntil(() => !clipboard.HasText()));

                Assert.True(Eventually(() => clipboard.SetText("secret", ClipboardPrivacy.Secret)));
                Assert.True(clipboard.ClearAfter(TimeSpan.Zero));
                Assert.True(Eventually(() => other.SetText("secret")));
                queue.RunFor(TimeSpan.FromMilliseconds(300));
                Assert.Equal("secret", Read(other));
            });
        });

    /// <summary>
    /// A clipboard another thread holds open is opened again every 100 milliseconds, on the UI thread's queue, until it clears
    /// (design §6.0, "開けない時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard of the app tier on a queue the test runs, and a thread that holds the clipboard open.
    ///
    /// Steps:
    /// - Set "secret"; let the thread open the clipboard; ask for 0; run the queue for 300 milliseconds; let the thread close the
    ///   clipboard; run the queue until it has no text.
    ///
    /// Expected:
    /// - The text is there while the thread holds the clipboard open, and gone within 2 seconds after it closed it.
    /// </remarks>
    [Fact]
    public void BusyClipboard_IsTriedAgainUntilItClears() =>
        ui.Invoke(() =>
        {
            var queue = new Queue();
            var clipboard = new Win32Clipboard(static () => Win32Clipboard.Owner, [.. Win32Clipboard.PrivacyFormatsOf], TimeProvider.System, queue);
            Restoring(new Win32Clipboard(), () =>
            {
                Assert.True(Eventually(() => clipboard.SetText("secret")));
                using var opened = new ManualResetEventSlim();
                using var release = new ManualResetEventSlim();
                var holder = new Thread(() =>
                {
                    while (OpenClipboard(HWND.NULL) == BOOL.FALSE)
                    {
                        Thread.Sleep(10);
                    }

                    opened.Set();
                    release.Wait();
                    _ = CloseClipboard();
                });
                holder.Start();
                Assert.True(opened.Wait(TimeSpan.FromSeconds(2)));
                try
                {
                    Assert.True(clipboard.ClearAfter(TimeSpan.Zero));
                    queue.RunFor(TimeSpan.FromMilliseconds(300));
                    Assert.True(clipboard.HasText());
                }
                finally
                {
                    release.Set();
                    holder.Join();
                }

                Assert.True(queue.RunUntil(() => !clipboard.HasText()));
            });
        });

    /// <summary>
    /// At the app's end, at the session's end, and when the PC wakes after the time, what is still ours is cleared; at the app's
    /// end, what another program wrote since stays (design §6.0, "アプリを終える時", "サインアウトとシャットダウン", "PC が眠っている間").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard of the app tier on a clock whose timer never fires and whose time the test moves, as across a sleep; a session
    ///   window that serves it.
    ///
    /// Steps:
    /// - Set "a"; ask for 1 hour; end. Set "a"; ask for 1 hour; set "b" through a second clipboard; end. Set "a"; ask for 1 hour;
    ///   send <c>WM_ENDSESSION</c> with the session ending. Set "a"; ask for 1 hour; move the clock 2 hours; send
    ///   <c>WM_POWERBROADCAST</c> with <c>PBT_APMRESUMEAUTOMATIC</c>, again until the clipboard has no text (another process may hold it
    ///   open at the first).
    ///
    /// Expected:
    /// - The clipboard has no text after the first end, holds "b" after the second, and has no text after the session's end and
    ///   after the wake.
    /// </remarks>
    [Fact]
    public void AppEnd_SessionEnd_AndWake_ClearWhatIsStillOurs() =>
        ui.Invoke(() =>
        {
            var clock = new SkipClock();
            var clipboard = new Win32Clipboard(static () => Win32Clipboard.Owner, [.. Win32Clipboard.PrivacyFormatsOf], clock, new Queue());
            var other = new Win32Clipboard();
            Restoring(other, () =>
            {
                Assert.True(Eventually(() => clipboard.SetText("a")));
                Assert.True(clipboard.ClearAfter(TimeSpan.FromHours(1)));
                clipboard.End();
                Assert.False(clipboard.HasText());

                Assert.True(Eventually(() => clipboard.SetText("a")));
                Assert.True(clipboard.ClearAfter(TimeSpan.FromHours(1)));
                Assert.True(Eventually(() => other.SetText("b")));
                clipboard.End();
                Assert.Equal("b", Read(other));

                using var window = new Win32SessionWindow(static () => null, clipboard);
                Assert.True(Eventually(() => clipboard.SetText("a")));
                Assert.True(clipboard.ClearAfter(TimeSpan.FromHours(1)));
                _ = SendMessageW(window.Hwnd, WM.WM_ENDSESSION, 1, 0);
                Assert.False(clipboard.HasText());

                // A busy clipboard at the wake arms a try on the clock, whose timer never fires: the test wakes it again.
                Assert.True(Eventually(() => clipboard.SetText("a")));
                Assert.True(clipboard.ClearAfter(TimeSpan.FromHours(1)));
                clock.Move(TimeSpan.FromHours(2));
                _ = SendMessageW(window.Hwnd, WM.WM_POWERBROADCAST, PBT.PBT_APMRESUMEAUTOMATIC, 0);
                Assert.True(
                    Eventually(() =>
                    {
                        _ = SendMessageW(window.Hwnd, WM.WM_POWERBROADCAST, PBT.PBT_APMRESUMEAUTOMATIC, 0);
                        return !clipboard.HasText();
                    })
                );
            });
        });

    /// <summary>
    /// Every write that fails leaves nothing new to clear and keeps the request asked before: a picture that cannot be read, and a
    /// clipboard another thread holds open (design §6.0, "後の書き込みが失敗した時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard of the app tier on a clock whose timer never fires, and a thread that can hold the clipboard open.
    ///
    /// Steps:
    /// - Set "secret"; ask for 1 hour. Set a picture that cannot be read; ask. Let the thread open the clipboard; set "b" with HTML;
    ///   ask; let the thread close it. End.
    ///
    /// Expected:
    /// - Both sets return false and the asks after them false; the text is still "secret" before the end, and gone after it: the
    ///   first request held.
    /// </remarks>
    [Fact]
    public void FailedWrite_KeepsTheRequest_AndHasNothingToClear() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard(static () => Win32Clipboard.Owner, [.. Win32Clipboard.PrivacyFormatsOf], new SkipClock(), new Queue());
            var other = new Win32Clipboard();
            Restoring(other, () =>
            {
                Assert.True(Eventually(() => clipboard.SetText("secret", ClipboardPrivacy.Secret)));
                Assert.True(clipboard.ClearAfter(TimeSpan.FromHours(1)));
                Assert.False(clipboard.SetImage(new ClipboardImage(new byte[] { 1, 2 }, "image/png"), "b"));
                Assert.False(clipboard.ClearAfter(TimeSpan.FromHours(1)));

                using var opened = new ManualResetEventSlim();
                using var release = new ManualResetEventSlim();
                var holder = new Thread(() =>
                {
                    while (OpenClipboard(HWND.NULL) == BOOL.FALSE)
                    {
                        Thread.Sleep(10);
                    }

                    opened.Set();
                    release.Wait();
                    _ = CloseClipboard();
                });
                holder.Start();
                Assert.True(opened.Wait(TimeSpan.FromSeconds(2)));
                try
                {
                    Assert.False(clipboard.SetText("b", "<b>b</b>"));
                    Assert.False(clipboard.ClearAfter(TimeSpan.FromHours(1)));
                }
                finally
                {
                    release.Set();
                    holder.Join();
                }

                Assert.Equal("secret", Read(other));
                clipboard.End();
                Assert.False(other.HasText());
            });
        });

    // Runs the test, then puts back the text the clipboard held before it.
    private static void Restoring(Win32Clipboard clipboard, Action test)
    {
        _ = Eventually(() =>
        {
            if (OpenClipboard(Win32Clipboard.Owner) == BOOL.FALSE)
            {
                return false;
            }

            _ = CloseClipboard();
            return true;
        });
        string? before = clipboard.HasText() ? Read(clipboard) : null;
        try
        {
            test();
        }
        finally
        {
            if (before is not null)
            {
                _ = Eventually(() => clipboard.SetText(before));
            }
        }
    }

    private static string? Read(Win32Clipboard clipboard)
    {
        string? text = null;
        _ = Eventually(() => (text = clipboard.GetText()) is not null);
        return text;
    }

    // Tries a step of the clipboard again, every 10 ms for up to two seconds, while another process holds the clipboard open.
    private static bool Eventually(Func<bool> attempt)
    {
        long until = Stopwatch.GetTimestamp() + (2 * Stopwatch.Frequency);
        while (!attempt())
        {
            if (Stopwatch.GetTimestamp() > until)
            {
                return false;
            }

            Thread.Sleep(10);
        }

        return true;
    }

    // The UI thread's queue, which the test runs on the UI thread; the timers post to it from theirs.
    private sealed class Queue : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback, object?)> _items = [];

        public override void Post(SendOrPostCallback d, object? state) => _items.Add((d, state));

        // Runs what is posted until done is true, for up to two seconds.
        public bool RunUntil(Func<bool> done)
        {
            long until = Stopwatch.GetTimestamp() + (2 * Stopwatch.Frequency);
            while (!done())
            {
                if (Stopwatch.GetTimestamp() > until)
                {
                    return false;
                }

                RunOne();
            }

            return true;
        }

        public void RunFor(TimeSpan duration)
        {
            long until = Stopwatch.GetTimestamp() + (long)(duration.TotalSeconds * Stopwatch.Frequency);
            while (Stopwatch.GetTimestamp() < until)
            {
                RunOne();
            }
        }

        private void RunOne()
        {
            if (_items.TryTake(out (SendOrPostCallback Callback, object? State) item, 10))
            {
                item.Callback(item.State);
            }
        }
    }

    // A clock whose timer never fires and whose time the test moves: .NET's timer skips the time the PC sleeps.
    private sealed class SkipClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Never();

        public void Move(TimeSpan by) => _now += by.Ticks;

        private sealed class Never : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() { }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
