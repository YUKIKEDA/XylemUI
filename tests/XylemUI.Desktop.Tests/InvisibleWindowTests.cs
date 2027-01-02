using Counter;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Testing.XUnit;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The frames of a window that is hidden or minimized (row IM1's 3b, design §2.11, "Frames of hidden and minimized windows"): a
// headless app's SetVisible, and a real window's minimizing through to its frames.
[Collection(UiThreadGroup.Name)]
public sealed class InvisibleWindowTests(UiThreadFixture ui)
{
    private static readonly WindowOptions Options = new("Invisible window test", 320, 200);

    /// <summary>
    /// A hidden headless app's animation does not advance and the pump settles; the first frame after the app shows again moves the
    /// animation to the clock's time, which ends one whose time has passed (design §12.4, "A hidden window"; §2.14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a box whose root makes an animation of 100 ms, at a frame interval of 1/60 s.
    ///
    /// Steps:
    /// - Animate to 1 and run one frame, which starts the move. Hide the app, pump until settled, and read the value.
    /// - Advance the clock by 1 s. Show the app and pump until settled.
    /// - Animate to 0 and run one frame. Hide the app, pump until settled, and dispose it.
    ///
    /// Expected:
    /// - Hidden, the pump runs the one frame the animation asked for, which does nothing, and settles: the value is still 0 and
    ///   nothing was presented. Shown, the pump runs one frame, whose time is past the move's 100 ms, and the value is 1.
    ///   Hidden again, the value is still 1 and the disposal does not throw with the animation unfinished: no frame and no
    ///   timer is left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenApp_DoesNotAdvanceItsAnimation_UntilItShows()
    {
        Animation animation = null!;
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            animation = Animation.Create(TimeSpan.FromMilliseconds(100));
            return Box();
        });
        int presents = app.PresentCount;

        animation.AnimateTo(1);
        app.Frames.RunFrame();
        app.SetVisible(false);
        int hidden = app.PumpAndSettle();
        Assert.Equal((1, 0f, presents), (hidden, animation.Value.Get(), app.PresentCount));

        app.Time.Advance(TimeSpan.FromSeconds(1));
        app.SetVisible(true);
        int shown = app.PumpAndSettle();
        Assert.Equal((1, 1f), (shown, animation.Value.Get()));

        animation.AnimateTo(0);
        app.Frames.RunFrame();
        app.SetVisible(false);
        _ = app.PumpAndSettle();
        Assert.Equal(1, animation.Value.Get());
        await app.DisposeAsync();
    }

    /// <summary>
    /// <see cref="HeadlessApp.SetVisible"/> on an app that is not running throws, as the other entries do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app that was disposed.
    ///
    /// Steps:
    /// - Call SetVisible(false).
    ///
    /// Expected:
    /// - <see cref="ObjectDisposedException"/>, which is an <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetVisible_OnAnAppThatIsNotRunning_Throws()
    {
        HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        await app.DisposeAsync();

        _ = Assert.ThrowsAny<InvalidOperationException>(() => app.SetVisible(false));
    }

    /// <summary>
    /// A real window's frames stop while it is minimized and run again when it is restored: the window's notice reaches its frames
    /// (design §2.11, "Platform and Desktop").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The counter's window on WARP, never shown, its first frame presented.
    ///
    /// Steps:
    /// - Minimize the window without activating it (<c>SW_SHOWMINNOACTIVE</c>). Set the background of the root's child, and run
    ///   the frames' <c>RunFrame</c>.
    /// - Restore the window without activating it (<c>SW_SHOWNOACTIVATE</c>).
    ///
    /// Expected:
    /// - Minimized, the change asks the scheduler for no frame and the frame presents nothing. The restore's size message renders
    ///   at once, so the present count is higher when <c>ShowWindow</c> returns.
    /// </remarks>
    [Fact]
    public void MinimizedWindow_PresentsNothing_UntilItIsRestored() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(CounterApp.Counter, Options, useWarp: true);
            Win32FrameScheduler scheduler = window.Scheduler;
            NodeHandle column = window.Tree.Nodes.GetRef(window.Tree.MainWindow.Root).FirstChild;
            int presents = window.Frames.PresentCount;
            Assert.True(window.Window.IsShowing);

            _ = ShowWindow(window.Window.Hwnd, SW.SW_SHOWMINNOACTIVE);
            Assert.False(window.Window.IsShowing);
            window.Tree.SetBackground(column, new Paint(Color.FromRgb(0xCC3333)));
            window.Frames.RunFrame();

            Assert.False(scheduler.HasPendingFrame);
            Assert.Equal(presents, window.Frames.PresentCount);

            _ = ShowWindow(window.Window.Hwnd, SW.SW_SHOWNOACTIVATE);

            Assert.True(window.Window.IsShowing);
            Assert.True(window.Frames.PresentCount > presents);
        });

    /// <summary>
    /// The developer tools' picture of a real window that is minimized or hidden has the size the window had when it showed, which it has
    /// again when it is restored, and what changed since; the window is not shown for it (design §12.6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The counter's window on WARP, shown with <paramref name="show"/>: in its normal size, or maximized; or never shown, with
    ///   <see langword="null"/>, at the size it was made with.
    ///
    /// Steps:
    /// - Minimize it, or hide it, without activating it. Set the background of the root's child, and take the picture. Restore the window.
    ///
    /// Expected:
    /// - The picture has the client size from before and holds the new color. The window does not show, and presented nothing. Restored, it
    ///   has the same client size, and presents.
    /// </remarks>
    /// <param name="show">How the window is shown first; <see langword="null"/> for not at all.</param>
    /// <param name="leave">How it stops showing.</param>
    /// <param name="restore">How it comes back.</param>
    [Theory]
    [InlineData(SW.SW_SHOWNOACTIVATE, SW.SW_SHOWMINNOACTIVE, SW.SW_RESTORE)]
    [InlineData(SW.SW_SHOWMAXIMIZED, SW.SW_SHOWMINNOACTIVE, SW.SW_RESTORE)]
    [InlineData(SW.SW_SHOWNOACTIVATE, SW.SW_HIDE, SW.SW_SHOWNA)]
    [InlineData(null, SW.SW_SHOWMINNOACTIVE, SW.SW_RESTORE)]
    public void CaptureNextFrame_OfAWindowThatDoesNotShow_HasItsRestoredSize(int? show, int leave, int restore) =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(CounterApp.Counter, Options, useWarp: true);
            if (show is { } first)
            {
                _ = ShowWindow(window.Window.Hwnd, first);
            }

            (int Width, int Height) before = window.Window.ClientSize;
            _ = ShowWindow(window.Window.Hwnd, leave);
            NodeHandle column = window.Tree.Nodes.GetRef(window.Tree.MainWindow.Root).FirstChild;
            window.Tree.SetBackground(column, new Paint(Color.FromRgb(0xCC3333)));
            int presents = window.Frames.PresentCount;
            Color[]? taken = null;
            (int Width, int Height) size = default;

            window.Frames.CaptureNextFrame((pixels, width, height) => (taken, size) = (pixels, (width, height)));

            Assert.Equal(before, size);
            Assert.Contains(Color.FromRgb(0xCC3333), taken!);
            Assert.False(window.Window.IsShowing);
            Assert.Equal(presents, window.Frames.PresentCount);

            _ = ShowWindow(window.Window.Hwnd, restore);
            Assert.Equal(before, window.Window.ClientSize);
            Assert.True(window.Window.IsShowing);
        });

    /// <summary>
    /// The developer tools' picture of a window that was made and never shown is its next frame, at the size it was made with: such a
    /// window runs its frames (design §2.11).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The counter's window on WARP, never shown.
    ///
    /// Steps:
    /// - Set the background of the root's child, ask for the picture, and run a frame.
    ///
    /// Expected:
    /// - No picture before the frame; then one of the client size with the new color. The window is not visible to the OS.
    /// </remarks>
    [Fact]
    public void CaptureNextFrame_OfAWindowNeverShown_HasTheSizeItWasMadeWith() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(CounterApp.Counter, Options, useWarp: true);
            NodeHandle column = window.Tree.Nodes.GetRef(window.Tree.MainWindow.Root).FirstChild;
            window.Tree.SetBackground(column, new Paint(Color.FromRgb(0xCC3333)));
            Color[]? taken = null;
            (int Width, int Height) size = default;

            window.Frames.CaptureNextFrame((pixels, width, height) => (taken, size) = (pixels, (width, height)));
            Assert.Null(taken);
            window.Frames.RunFrame();

            Assert.Equal(window.Window.ClientSize, size);
            Assert.Contains(Color.FromRgb(0xCC3333), taken!);
            Assert.Equal(BOOL.FALSE, IsWindowVisible(window.Window.Hwnd));
        });
}
