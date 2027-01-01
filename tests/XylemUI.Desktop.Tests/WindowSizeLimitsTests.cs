using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The smallest and the largest size of a window (design §6.0.1, "窓の大きさの範囲"), on headless windows: the rules of the options and
// of WindowHandle, which every host shares, and the headless window's own size. The Win32 window's are in
// XylemUI.Platform.Windows.Tests.
public sealed class WindowSizeLimitsTests
{
    private static readonly WindowSizeLimits Limits = new(200, 150, 400, 300);

    /// <summary>
    /// A window opens inside its limits and stays inside them when the user sizes and maximizes it; the full screen covers the
    /// monitor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A screen of 1,000 × 800 at scale 2, and a window opened at 100 × 500 with limits of 200 × 150 to 400 × 300. It shows a box of
    ///   its whole size.
    ///
    /// Steps:
    /// - Read the box's size; size the window to 900 × 100 as the user; maximize it; set the full screen; set it normal.
    ///
    /// Expected:
    /// - 200 × 300, 400 × 150, 400 × 300, 500 × 400, and 400 × 150.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_KeepTheWindowInside()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { Screen = new Rect(0, 0, 1000, 800), Scale = 2 });
        var size = new LayoutSizeState();
        HeadlessWindow window = app.OpenWindow(
            () => Box().HeightFraction(1).LayoutSize(size),
            new WindowOptions("limits", 100, 500) { SizeLimits = Limits }
        );
        var sizes = new List<Size>();
        void Read()
        {
            _ = app.PumpAndSettle();
            sizes.Add(size.Size.Get());
        }

        Read();
        window.Resize(900, 100);
        Read();
        window.Handle!.SetState(WindowState.Maximized);
        Read();
        window.Handle!.SetState(WindowState.FullScreen);
        Read();
        window.Handle!.SetState(WindowState.Normal);
        Read();

        Assert.Equal([new Size(200, 300), new Size(400, 150), new Size(400, 300), new Size(500, 400), new Size(400, 150)], sizes);
    }

    /// <summary>
    /// Limits changed while the window is open give it the nearest size inside them, with a notice of its placement; one that is
    /// not normal returns to that size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 300 × 200 with no limits.
    ///
    /// Steps:
    /// - Set limits of at least 350 × 250, then of at most 320 × 220, and read the placement after each. Set the full screen; set the
    ///   smallest size 340 × 260; set the window normal. Close it and set limits again.
    ///
    /// Expected:
    /// - 350 × 250, 320 × 220, and 340 × 260. PlacementChanged came once for each of the three limits and the two
    ///   states. The closed window does nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetSizeLimits_GivesTheNearestSizeInside()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        WindowHandle window = app.OpenWindow(Box, new WindowOptions("limits", 300, 200)).Handle!;
        int raised = 0;
        window.PlacementChanged += (_, _) => raised++;
        var sizes = new List<(float, float)>();
        void Set(WindowSizeLimits limits)
        {
            window.SetSizeLimits(limits);
            sizes.Add((window.Placement.Width, window.Placement.Height));
        }

        Set(new WindowSizeLimits(MinWidth: 350, MinHeight: 250));
        Set(new WindowSizeLimits(MaxWidth: 320, MaxHeight: 220));
        window.SetState(WindowState.FullScreen);
        window.SetSizeLimits(new WindowSizeLimits(MinWidth: 340, MinHeight: 260));
        window.SetState(WindowState.Normal);
        sizes.Add((window.Placement.Width, window.Placement.Height));
        window.Close();
        window.SetSizeLimits(new WindowSizeLimits(MinWidth: 900));

        Assert.Equal([(350, 250), (320, 220), (340, 260)], sizes);
        Assert.Equal(340, window.Placement.Width);
        Assert.Equal(5, raised);
    }

    /// <summary>
    /// Limits set in a batch change the window after it, the last of them only, and a call outside drops the ones asked for before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 300 × 200.
    ///
    /// Steps:
    /// - In a batch, set a smallest width of 400, then of 350, and read the width in the batch and after settling. In another, set 500;
    ///   after it, before the app runs, set 450; settle.
    ///
    /// Expected:
    /// - 300 in the batch, 350 after it; then 450.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetSizeLimits_InABatch_ChangesTheWindowAfterIt()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        WindowHandle window = app.OpenWindow(Box, new WindowOptions("limits", 300, 200)).Handle!;
        float inside = 0;

        ReactiveRuntime.Batch(() =>
        {
            window.SetSizeLimits(new WindowSizeLimits(MinWidth: 400));
            window.SetSizeLimits(new WindowSizeLimits(MinWidth: 350));
            inside = window.Placement.Width;
        });
        _ = app.PumpAndSettle();
        float after = window.Placement.Width;
        ReactiveRuntime.Batch(() => window.SetSizeLimits(new WindowSizeLimits(MinWidth: 500)));
        window.SetSizeLimits(new WindowSizeLimits(MinWidth: 450));
        _ = app.PumpAndSettle();

        Assert.Equal((300, 350, 450), (inside, after, window.Placement.Width));
    }

    /// <summary>
    /// An owned window opens with the limits of its signal and follows them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Window element of 100 × 50 whose limits are a signal of at least 120 × 60.
    ///
    /// Steps:
    /// - Read the size; write at least 200 × 90 and read it; write the same value for the smallest and the largest and read whether the
    ///   user may maximize; close the window, write at most 80 × 40, and open it again.
    ///
    /// Expected:
    /// - 120 × 60, 200 × 90, no, and 80 × 40.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnedWindow_FollowsItsSignal()
    {
        Signal<bool> open = Signal.Create(true);
        Signal<WindowSizeLimits> limits = Signal.Create(new WindowSizeLimits(MinWidth: 120, MinHeight: 60));
        var options = new OwnedWindowOptions(Width: 100, Height: 50) { SizeLimits = limits };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(open, Box, options));
        var sizes = new List<(float, float)>();
        void Read()
        {
            _ = app.PumpAndSettle();
            sizes.Add((app.Windows[1].Placement.Width, app.Windows[1].Placement.Height));
        }

        Read();
        limits.Set(new WindowSizeLimits(MinWidth: 200, MinHeight: 90));
        Read();
        limits.Set(new WindowSizeLimits(200, 90, 200, 90));
        Read();
        bool canMaximize = app.Windows[1].Core.Controls.CanMaximize.Get();
        open.Set(false);
        _ = app.PumpAndSettle();
        limits.Set(new WindowSizeLimits(MaxWidth: 80, MaxHeight: 40));
        open.Set(true);
        Read();

        Assert.Equal([(120, 60), (200, 90), (200, 90), (80, 40)], sizes);
        Assert.False(canMaximize);
    }

    /// <summary>
    /// A window whose size the user cannot change is not maximized by the user, and one that is maximized when that begins is restored
    /// and not maximized again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 300 × 200 with its smallest size equal to its largest.
    ///
    /// Steps:
    /// - Ask to toggle its maximized state as a title bar does; remove the limits and ask again; set the limits; ask twice.
    ///
    /// Expected:
    /// - Normal, maximized, still maximized with the limits, normal, and normal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FixedSize_IsNotMaximizedByTheUser()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        var size = new WindowSizeLimits(300, 200, 300, 200);
        HeadlessWindow window = app.OpenWindow(Box, new WindowOptions("fixed", 300, 200) { SizeLimits = size });
        var states = new List<WindowState>();
        void Toggle()
        {
            window.Core.Controls.ToggleMaximize();
            states.Add(window.Placement.State);
        }

        Toggle();
        window.Handle!.SetSizeLimits(default);
        Toggle();
        window.Handle!.SetSizeLimits(size);
        states.Add(window.Placement.State);
        Toggle();
        Toggle();

        Assert.Equal([WindowState.Normal, WindowState.Maximized, WindowState.Maximized, WindowState.Normal, WindowState.Normal], states);
    }

    /// <summary>
    /// Limits no window can have are refused before anything is made or changed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Open a window, and set the limits of one, with a smallest width above the largest.
    ///
    /// Expected:
    /// - Each throws, and the app has its one window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WrongLimits_Throw()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        var wrong = new WindowSizeLimits(MinWidth: 200, MaxWidth: 100);

        _ = Assert.Throws<ArgumentException>(() => app.OpenWindow(Box, new WindowOptions { SizeLimits = wrong }));
        _ = Assert.Throws<ArgumentException>(() => app.Windows[0].Handle!.SetSizeLimits(wrong));
        _ = Assert.Single(app.Windows);
    }
}
