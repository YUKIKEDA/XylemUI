using System.Diagnostics;
using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Platform.Windows.Tests;

// Several windows of one host (row MW1, design §6.0.1, "フレームの段" and "デバイス、アトラス、資源"): hidden windows on WARP that the real
// loop runs, each paced by its own swap chain, on one device.
public sealed partial class Win32PlatformWindowTests
{
    /// <summary>
    /// Two windows of a host are open at once, on one device, and both get their frames; every window the host opens reads the host's
    /// one settings object again on its setting messages (design §6.0, "OS settings").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, with two hidden windows that each hold a box.
    ///
    /// Steps:
    /// - Run the loop while each window's frame changes its box's color and asks for the next frame, until each presented 10 times.
    ///
    /// Expected:
    /// - Both windows presented 10 times, by the watchdog's time. Their schedulers are two.
    /// - The setting messages of both windows read the host's settings again.
    /// </remarks>
    [Fact]
    public void OpenWindow_Twice_BothWindowsGetTheirFrames() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new AnimatedWindow(app, "first");
            using var second = new AnimatedWindow(app, "second");
            using var watchdog = new LoopWatchdog();

            LoopTestHelpers.RunLoop(
                watchdog,
                () => first.Presents >= 10 && second.Presents >= 10,
                () =>
                {
                    first.Start(10);
                    second.Start(10);
                }
            );

            Assert.False(watchdog.Expired);
            Assert.Equal((10, 10), (first.Presents, second.Presents));
            Assert.NotSame(first.Window.Frames, second.Window.Frames);
            Assert.Same(app.Settings, first.Window.Window.SettingsMessageReceived?.Target);
            Assert.Same(app.Settings, second.Window.Window.SettingsMessageReceived?.Target);
        });

    /// <summary>
    /// Closing one window leaves the other's clock running: its frames go on, on its swap chain's object, and the closed window's stop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, with two hidden windows that animate.
    ///
    /// Steps:
    /// - Run the loop. When each presented 5 times, dispose the first window's core; go on until the second presented 15 times.
    ///
    /// Expected:
    /// - The second presented 15 times by the watchdog's time, and waits for its own swap chain's object. The first presented no
    ///   more after its disposal, and the loop has one scheduler less.
    /// </remarks>
    [Fact]
    public void Dispose_OfOneWindow_LeavesTheOthersFramesRunning() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new AnimatedWindow(app, "first");
            using var second = new AnimatedWindow(app, "second");

            // The loop makes its own scheduler when it is first asked for, which must not happen between the two counts.
            _ = Win32MessageLoop.FrameScheduler;
            int clocks = Win32MessageLoop.Clocks.Count;
            int presentsAtClose = 0;
            using var watchdog = new LoopWatchdog();

            LoopTestHelpers.RunLoop(
                watchdog,
                () =>
                {
                    if (presentsAtClose == 0 && first.Presents >= 5 && second.Presents >= 5)
                    {
                        presentsAtClose = first.Presents;
                        first.Dispose();
                    }

                    return second.Presents >= 15;
                },
                () =>
                {
                    first.Start(100);
                    second.Start(15);
                }
            );

            Assert.False(watchdog.Expired);
            Assert.Equal((presentsAtClose, 15), (first.Presents, second.Presents));
            Assert.Equal(clocks - 1, Win32MessageLoop.Clocks.Count);
            Assert.Equal((HANDLE)second.Window.Renderer.FrameLatencyWaitableObject, second.Window.Frames.WaitHandle);
        });

    /// <summary>
    /// A window whose object stays unsignaled runs its frame at its deadline of 50 ms while another window animates, whose frames end
    /// every wait of the loop before that.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, with two hidden windows; the first's clock is an event that is never signaled.
    ///
    /// Steps:
    /// - Run the loop with the second window animating and a frame asked for of the first, which tells that it presented. When that
    ///   frame ran and the second presented nothing since it was asked for, ask for another: on a slow PC the second's own object may
    ///   stay unsignaled for 50 ms.
    ///
    /// Expected:
    /// - By the watchdog's time, a frame of the first ran whose wait had a present of the second in it. Every frame of the first counts
    ///   as a timeout and ran 50 ms or more after it was asked for and less than 500 ms. The time is of the loop's wait, not of the
    ///   display, so the bound is wide.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public unsafe void Deadline_OfAnUnsignaledWindow_IsKeptWhileAnotherAnimates() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var still = new AnimatedWindow(app, "still");
            using var animated = new AnimatedWindow(app, "animated");
            HANDLE never = CreateEventW(null, BOOL.TRUE, BOOL.FALSE, null);
            Assert.NotEqual(HANDLE.NULL, never);
            try
            {
                still.Window.Frames.SetFrameClock(never);
                var waits = new List<TimeSpan>();
                bool presentedMeanwhile = false;
                using var watchdog = new LoopWatchdog();

                void Ask()
                {
                    int presents = animated.Presents;
                    long asked = Stopwatch.GetTimestamp();
                    still.Window.Frames.RequestFrame(() =>
                    {
                        waits.Add(Stopwatch.GetElapsedTime(asked));
                        presentedMeanwhile = animated.Presents > presents;

                        // A frame that presents nothing puts the next one on the timer, which has no deadline and counts no timeout.
                        still.Window.Frames.FramePresented();
                        if (!presentedMeanwhile)
                        {
                            Ask();
                        }
                    });
                }

                LoopTestHelpers.RunLoop(
                    watchdog,
                    () => presentedMeanwhile,
                    () =>
                    {
                        animated.Start(1000);
                        Ask();
                    }
                );

                Assert.False(watchdog.Expired);
                Assert.Equal(waits.Count, still.Window.Frames.ClockTimeouts);
                Assert.All(waits, static wait => Assert.InRange(wait.TotalMilliseconds, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds, 500));
            }
            finally
            {
                still.Window.Frames.SetFrameClock(default);
                _ = CloseHandle(never);
            }
        });

    /// <summary>
    /// A size change of one window draws that window alone, at once: another window's pending frame stays pending for the loop (design
    /// §6.0.1, "同期の描画").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, with two hidden windows; the second has a frame asked for. No loop runs.
    ///
    /// Steps:
    /// - Resize the first window with <c>SetWindowPos</c>, which sends <c>WM_SIZE</c> before it returns.
    ///
    /// Expected:
    /// - The first presented once more. The second did not present, and its frame is still pending.
    /// </remarks>
    [Fact]
    public void SizeChange_OfOneWindow_DrawsThatWindowAlone() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new AnimatedWindow(app, "first");
            using var second = new AnimatedWindow(app, "second");
            second.Start(1);

            int before = first.Core.Frames.PresentCount;
            Assert.True(SetWindowPos(first.Window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, ResizeFlags));

            Assert.Equal(before + 1, first.Core.Frames.PresentCount);
            Assert.Equal(0, second.Presents);
            Assert.True(second.Window.Frames.HasPendingFrame);
        });

    /// <summary>
    /// While the user drags the edge or the title bar of one window, or holds its menu open, the other windows go on drawing (design
    /// §2.11.1); the timer that runs their frames ends with the OS's loop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, with two hidden windows that animate. The message loop does not run.
    ///
    /// Steps:
    /// - Send the first the message that begins the loop. Handle the thread's messages, as the OS's loop does, until the second
    ///   presented 5 times. Send the message that ends it, and handle messages for 100 ms more.
    ///
    /// Expected:
    /// - The second presented 5 times within 10 seconds, and the first not once. After the end the second presents no more, until the
    ///   message loop runs.
    /// </remarks>
    /// <param name="enter">The message that begins the OS's loop.</param>
    /// <param name="exit">The message that ends it.</param>
    [Theory]
    [InlineData(WM.WM_ENTERSIZEMOVE, WM.WM_EXITSIZEMOVE)]
    [InlineData(WM.WM_ENTERMENULOOP, WM.WM_EXITMENULOOP)]
    public void OSLoopOfOneWindow_LeavesTheOthersFramesRunning(uint enter, uint exit) =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new AnimatedWindow(app, "first");
            using var second = new AnimatedWindow(app, "second");
            first.Start(1000);
            second.Start(1000);

            _ = SendMessageW(first.Window.Window.Hwnd, enter, 0, 0);
            PumpUntil(() => second.Presents >= 5, TimeSpan.FromSeconds(10));
            _ = SendMessageW(first.Window.Window.Hwnd, exit, 0, 0);
            int atEnd = second.Presents;
            PumpUntil(static () => false, TimeSpan.FromMilliseconds(100));

            Assert.True(atEnd >= 5);
            Assert.Equal((0, atEnd), (first.Presents, second.Presents));
        });

    // Handles the thread's messages without the message loop, whose clocks are not waited for, as an OS loop does.
    private static unsafe void PumpUntil(Func<bool> done, TimeSpan limit)
    {
        long start = Stopwatch.GetTimestamp();
        MSG message;
        while (!done() && Stopwatch.GetElapsedTime(start) < limit)
        {
            while (PeekMessageW(&message, HWND.NULL, 0, 0, PM.PM_REMOVE))
            {
                _ = DispatchMessageW(&message);
            }

            Thread.Sleep(1);
        }
    }

    // A hidden window of a host with a box, whose frames change the box's color, present, and ask for the next one until it presented
    // as many times as asked. Presents counts those of the animation, not the first frame's.
    private sealed class AnimatedWindow : IDisposable
    {
        private readonly NodeHandle _box;
        private readonly int _first;
        private readonly Action _frame;
        private readonly GlyphAtlas _atlas;
        private int _last;

        public AnimatedWindow(Win32PlatformApp app, string title)
        {
            _atlas = new GlyphAtlas(app.CreateRasterizer, threads: 1);
            Core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            try
            {
                var spec = new WindowSpec
                {
                    Title = title,
                    Width = 200,
                    Height = 100,
                };
                Window = (Win32PlatformWindow)app.OpenWindow(Core, spec);
                Core.Connect(Window, _atlas, Color.FromRgb(0xFFFFFF));
                Window.Attach();
                (int width, int height) = Window.ClientSize;
                float scale = Window.ScaleFactor;
                Core.Mount(Elements.Box, null, default, title, new Size(width / scale, height / scale), scale);
            }
            catch
            {
                Dispose();
                throw;
            }

            _box = Core.Tree.Nodes.GetRef(Core.RootNode).FirstChild;
            _first = Core.Frames.PresentCount;
            _frame = Frame;
        }

        public WindowCore Core { get; }

        public Win32PlatformWindow Window { get; }

        public int Presents => Core.Frames.PresentCount - _first;

        public void Start(int presents)
        {
            _last = presents;
            Window.Frames.RequestFrame(_frame);
        }

        public void Dispose()
        {
            Core.Dispose();
            _atlas.Dispose();
        }

        private void Frame()
        {
            Core.Tree.SetBackground(_box, new Paint(Color.FromRgb((uint)(0x102030 + Presents))));
            Core.Frames.RunFrame();
            if (Presents < _last)
            {
                Window.Frames.RequestFrame(_frame);
            }
        }
    }
}
