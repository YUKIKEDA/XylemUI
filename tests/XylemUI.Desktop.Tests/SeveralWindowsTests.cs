using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Several windows of one app through the path XylemApp opens a window with (row MW1, design §6.0.1), hidden and on WARP.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class SeveralWindowsTests(UiThreadFixture ui)
{
    private const string FailedTitle = "XylemUI window that fails";

    /// <summary>
    /// A second window whose renderer cannot be made throws out of the call that opens it and leaves nothing behind: no native window,
    /// no scheduler in the loop's wait, and no scope. The window that was open goes on, and another opens after it (design §5.0.2,
    /// "作る時の WARP への切り替え").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with one window open; the creation hook makes the next renderer on WARP fail. The scope tracker is on.
    ///
    /// Steps:
    /// - Open a second window. Look for its native window by its title, and read the loop's schedulers and the live scopes before
    ///   and after.
    /// - Run the loop until the first window presented a frame for a new background. Open a third window.
    ///
    /// Expected:
    /// - The second open throws <see cref="InvalidOperationException"/>. No window has its title, and the counts did not change.
    /// - The first window presented, by the watchdog's time, and the third is open.
    /// </remarks>
    [Fact]
    public void OpenWindow_WhoseRendererFails_LeavesNothing_AndTheOtherWindowGoesOn() =>
        ui.Invoke(() =>
        {
            using var app = new AppCore("SeveralWindowsTests");
            using var first = new TestWindow(Box, new WindowOptions("first", 320, 200), useWarp: true);
            bool tracked = ScopeTracker.IsEnabled;
            ScopeTracker.IsEnabled = true;
            RendererCreationFaults.Fail(hardware: 0, warp: 1);
            try
            {
                int clocks = Win32MessageLoop.Clocks.Count;
                int scopes = LiveScopes();

                _ = Assert.Throws<InvalidOperationException>(() =>
                    XylemApp.OpenWindow(first.Host, first.Core.Tree, first.Host.Atlas, Box, new WindowOptions(FailedTitle, 320, 200), show: false)
                );

                Assert.Equal(0, RendererCreationFaults.Remaining(isWarp: true));
                Assert.False(IsOpen(FailedTitle));
                Assert.Equal(clocks, Win32MessageLoop.Clocks.Count);
                Assert.Equal(scopes, LiveScopes());
            }
            finally
            {
                RendererCreationFaults.Fail(0, 0);
                ScopeTracker.IsEnabled = tracked;
            }

            int presents = first.Frames.PresentCount;
            using var watchdog = new LoopWatchdog();
            LoopTestHelpers.RunLoop(
                watchdog,
                () => first.Frames.PresentCount > presents,
                () => first.Tree.SetBackground(first.Tree.MainWindow.Root, new Paint(Color.FromRgb(0x336699)))
            );
            Assert.False(watchdog.Expired);

            using WindowCore third = XylemApp.OpenWindow(
                first.Host,
                first.Core.Tree,
                first.Host.Atlas,
                Box,
                new WindowOptions("third", 320, 200),
                show: false
            );
            Assert.Equal(1, third.Frames.PresentCount);
        });

    private static int LiveScopes()
    {
        int count = 0;
        ScopeTracker.ForEachActiveScope(_ => count++);
        return count;
    }

    private static unsafe bool IsOpen(string title)
    {
        // The strings are pinned for the call; FindWindowW reads them and keeps neither.
        fixed (char* className = "XylemUI.Window")
        {
            fixed (char* name = title)
            {
                return FindWindowW(className, name) != HWND.NULL;
            }
        }
    }
}
