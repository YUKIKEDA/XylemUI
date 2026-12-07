using XylemUI.Platform.Windows;

namespace XylemUI.Desktop.Tests;

// The window tests' loop helper (LoopTestHelpers.RunLoop) with a real window: what a loop that ends leaves for the next one.
[Collection(UiThreadGroup.Name)]
public sealed class LoopTestHelpersTests(UiThreadFixture ui)
{
    /// <summary>
    /// A loop that ends before the clock ran the window's frame leaves that frame pending, and a change made in the next loop is
    /// drawn. The tree holds that it asked for a frame until one runs, so a frame dropped when a loop ends would leave every later
    /// change undrawn: the UIA split test lost its keys so on CI (Issue #1132).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window on WARP whose text reads a signal, "Mark 0"; no frame is pending.
    ///
    /// Steps:
    /// - Run a loop whose start writes "Mark 1" and asks the loop to quit, so that the loop ends before it waits on the frame clock;
    ///   read the builds of the display list and whether the scheduler holds a frame.
    /// - Run a loop whose start writes "Mark 2", until a frame builds the display list, or the watchdog ends it.
    ///
    /// Expected:
    /// - After the first loop no frame ran and a frame is pending; the second loop builds the display list before the watchdog.
    /// </remarks>
    [Fact]
    public void RunLoop_EndedBeforeTheFrame_LeavesItForTheNextLoop() =>
        ui.Invoke(() =>
        {
            var mark = Signal.Create(0);
            using var window = new TestWindow(
                () =>
                    Elements.Text(
                        (ref NodeTextWriter text) =>
                        {
                            text.Write("Mark ");
                            text.Write(mark.Get());
                        }
                    ),
                new WindowOptions("Loop helper", 200, 100),
                useWarp: true
            );
            var scheduler = (Win32FrameScheduler)Win32MessageLoop.FrameScheduler;
            int builds = window.Frames.Builds;
            Assert.False(scheduler.HasPendingFrame);

            using (var watchdog = new LoopWatchdog())
            {
                LoopTestHelpers.RunLoop(
                    watchdog,
                    static () => false,
                    () =>
                    {
                        mark.Set(1);
                        Win32MessageLoop.Quit();
                    }
                );
                Assert.False(watchdog.Expired);
            }

            Assert.Equal((builds, true), (window.Frames.Builds, scheduler.HasPendingFrame));

            using (var watchdog = new LoopWatchdog())
            {
                LoopTestHelpers.RunLoop(watchdog, () => window.Frames.Builds > builds, () => mark.Set(2));
                Assert.False(watchdog.Expired);
            }
        });
}
