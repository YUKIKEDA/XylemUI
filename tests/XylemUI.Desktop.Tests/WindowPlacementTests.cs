using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Where a window is and how it is shown (design §6.0.1, "窓の位置と状態"), on headless windows: the rules of WindowHandle, which every
// host shares, and the headless window's own placement. The Win32 window's are in XylemUI.Platform.Windows.Tests.
public sealed class WindowPlacementTests
{
    private static readonly WindowOptions Placed = new("placed", 300, 200) { Position = new ScreenPoint(40, 30) };

    /// <summary>
    /// A window goes into the full screen and out of it with <see cref="WindowHandle.SetState"/>, and its placement keeps the
    /// rectangle it returns to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A screen of 1,000 × 800 at scale 2, and a window of 300 × 200 at (40, 30) that shows a box of its whole size.
    ///
    /// Steps:
    /// - Set each of the states of the list; after each, settle, and read the placement and the box's size.
    ///
    /// Expected:
    /// - The placement has the size and the corner the window opened with, and the state set. The box is 500 × 400 maximized and in
    ///   the full screen, and 300 × 200 when normal.
    /// - PlacementChanged was raised once for each state that differs from the one before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetState_KeepsTheRectangleTheWindowReturnsTo()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { Screen = new Rect(0, 0, 1000, 800), Scale = 2 });
        var size = new LayoutSizeState();
        HeadlessWindow window = app.OpenWindow(() => Box().HeightFraction(1).LayoutSize(size), Placed);
        int raised = 0;
        window.Handle!.PlacementChanged += (_, _) => raised++;
        (WindowState State, int Raised, Size Size)[] steps =
        [
            (WindowState.Normal, 0, new Size(300, 200)),
            (WindowState.FullScreen, 1, new Size(500, 400)),
            (WindowState.FullScreen, 1, new Size(500, 400)),
            (WindowState.Normal, 2, new Size(300, 200)),
            (WindowState.Maximized, 3, new Size(500, 400)),
            (WindowState.FullScreen, 4, new Size(500, 400)),
            (WindowState.Minimized, 5, new Size(500, 400)),
            (WindowState.FullScreen, 6, new Size(500, 400)),
            (WindowState.Normal, 7, new Size(300, 200)),
        ];

        foreach ((WindowState state, int expected, Size box) in steps)
        {
            window.Handle!.SetState(state);
            _ = app.PumpAndSettle();

            Assert.Equal(new WindowPlacement(new ScreenPoint(40, 30), 300, 200, state), window.Handle!.Placement);
            Assert.Equal(expected, raised);
            Assert.Equal(box, size.Size.Get());
        }
    }

    /// <summary>
    /// A window opens in the state and at the place of its options; its placement after it closed is the last one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that opens a window of 300 × 200 at (40, 30) in the state.
    ///
    /// Steps:
    /// - Read the placement; set it normal and read it; close the window and read it.
    ///
    /// Expected:
    /// - The options' values with the state; then with <see cref="WindowState.Normal"/>, also after the window closed.
    /// - A window that opens minimized does not become the active one.
    /// </remarks>
    /// <param name="state">The state.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(WindowState.Normal)]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.Minimized)]
    [InlineData(WindowState.FullScreen)]
    public async Task Options_GiveThePlacementTheWindowOpensWith(WindowState state)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow window = app.OpenWindow(Box, Placed with { State = state });
        WindowPlacement opened = window.Handle!.Placement;
        bool active = window.IsActive;
        window.Handle!.SetState(WindowState.Normal);
        WindowPlacement normal = window.Handle!.Placement;
        window.Handle!.Close();

        Assert.Equal(new WindowPlacement(new ScreenPoint(40, 30), 300, 200, state), opened);
        Assert.Equal(state != WindowState.Minimized, active);
        Assert.Equal(opened with { State = WindowState.Normal }, normal);
        Assert.Equal(normal, window.Handle!.Placement);
        window.Handle!.SetState(WindowState.Maximized);
        Assert.Equal(normal, window.Handle!.Placement);
    }

    /// <summary>
    /// The user's move, size, and state raise PlacementChanged once each, and nothing when nothing changed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 300 × 200 at (40, 30).
    ///
    /// Steps:
    /// - Move it to another corner with another size and maximized; give the same placement again.
    ///
    /// Expected:
    /// - One notice, with the new placement readable in it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoveTo_RaisesPlacementChangedOnce()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow window = app.OpenWindow(Box, Placed);
        var seen = new List<WindowPlacement>();
        window.Handle!.PlacementChanged += (_, _) => seen.Add(window.Handle!.Placement);
        var moved = new WindowPlacement(new ScreenPoint(-10, 5), 320, 240, WindowState.Maximized);

        window.MoveTo(moved);
        window.MoveTo(moved);

        Assert.Equal([moved], seen);
    }

    /// <summary>
    /// The states asked for in a batch change the window after it, the last of them only, and each of the rules of what drops one
    /// holds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A normal window whose notices are logged with the state they tell.
    ///
    /// Steps:
    /// - In a batch, set the states of the row; read the state inside the batch and after it. Then do what the row says before the
    ///   queue runs: nothing, a SetState outside the batch, the user's minimize, or a close. Run the queue.
    ///
    /// Expected:
    /// - The state is the one before in the batch. After the queue ran, the state and the notices are the row's.
    /// </remarks>
    /// <param name="inBatch">The states set in the batch.</param>
    /// <param name="then">What happens before the queue runs.</param>
    /// <param name="last">The state at the end.</param>
    /// <param name="notices">The states the notices told.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Maximized Normal", "", WindowState.Normal, "")] // rule 1, and 3 with the state the window has
    [InlineData("Normal Maximized", "", WindowState.Maximized, "Maximized")]
    [InlineData("Maximized FullScreen Maximized", "", WindowState.Maximized, "Maximized")]
    [InlineData("Maximized", "set Minimized", WindowState.Minimized, "Minimized")] // rule 2
    [InlineData("Maximized", "set Normal", WindowState.Normal, "")] // rule 2, with the state the window has
    [InlineData("Maximized", "user Minimized", WindowState.Minimized, "Minimized")] // rule 4
    [InlineData("Maximized", "close", WindowState.Normal, "")] // rule 5
    public async Task SetState_InABatch_ChangesTheWindowAfterIt(string inBatch, string then, WindowState last, string notices)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow window = app.OpenWindow(Box, Placed);
        WindowHandle handle = window.Handle!;
        var log = new List<WindowState>();
        var inside = new List<WindowState>();
        handle.PlacementChanged += (_, _) => log.Add(handle.Placement.State);

        ReactiveRuntime.Batch(() =>
        {
            foreach (string state in inBatch.Split(' '))
            {
                handle.SetState(Enum.Parse<WindowState>(state));
                inside.Add(handle.Placement.State);
            }
        });
        WindowState after = handle.Placement.State;
        switch (then.Split(' '))
        {
            case ["set", var state]:
                handle.SetState(Enum.Parse<WindowState>(state));
                break;
            case ["user", var state]:
                window.MoveTo(handle.Placement with { State = Enum.Parse<WindowState>(state) });
                break;
            case ["close"]:
                handle.Close();
                break;
            default:
                break;
        }

        _ = app.PumpAndSettle();

        Assert.All(inside, state => Assert.Equal(WindowState.Normal, state));
        Assert.Equal(WindowState.Normal, after);
        Assert.Equal(last, handle.Placement.State);
        Assert.Equal(notices, string.Join(' ', log));
    }

    /// <summary>
    /// A handler of PlacementChanged that sets another state changes the window on the spot (rule 6), and a focus handler that sets
    /// one while the window is being changed changes it afterwards (rule 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with an active window, and a second that is not, with a focused box: its focus handler sets the second window's state
    ///   to minimized once.
    ///
    /// Steps:
    /// - Set the second maximized, and settle. Then add a handler that sets normal when the window became maximized; set maximized.
    ///
    /// Expected:
    /// - The notices tell maximized, then minimized; then maximized, normal.
    /// - The activation went to the second window at its maximizing, and back to the first at its minimizing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetState_InsideItsOwnNotices()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        WindowHandle handle = null!;
        bool minimize = false;
        Element box = default;
        HeadlessWindow window = app.OpenWindow(
            () =>
                box = Box()
                    .Focusable()
                    .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) =>
                    {
                        if (minimize)
                        {
                            minimize = false;
                            handle.SetState(WindowState.Minimized);
                        }
                    }),
            Placed
        );
        handle = window.Handle!;
        Assert.True(window.Focus(box));
        app.Windows[0].SetActive(true);
        var log = new List<WindowState>();
        var active = new List<bool>();
        handle.PlacementChanged += (_, _) =>
        {
            log.Add(handle.Placement.State);
            active.Add(window.IsActive);
        };
        minimize = true;

        handle.SetState(WindowState.Maximized);
        _ = app.PumpAndSettle();

        Assert.Equal([WindowState.Maximized, WindowState.Minimized], log);
        Assert.Equal([true, false], active);
        Assert.True(app.Windows[0].IsActive);

        log.Clear();
        handle.PlacementChanged += (_, _) =>
        {
            if (handle.Placement.State == WindowState.Maximized)
            {
                handle.SetState(WindowState.Normal);
            }
        };
        handle.SetState(WindowState.Maximized);
        _ = app.PumpAndSettle();

        Assert.Equal([WindowState.Maximized, WindowState.Normal], log);
    }

    /// <summary>
    /// Values no window can have are refused before anything is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Set a state that is none, open a window with one, and move one to a size of 0.
    ///
    /// Expected:
    /// - Each throws, and the app has its one window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValuesNoWindowCanHave_Throw()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow window = app.Windows[0];

        Assert.Throws<ArgumentOutOfRangeException>(() => window.Handle!.SetState((WindowState)4));
        Assert.Throws<ArgumentException>(() => app.OpenWindow(Box, new WindowOptions { State = (WindowState)4 }));
        Assert.Throws<ArgumentException>(() => window.MoveTo(new WindowPlacement(default, 0, 10, WindowState.Normal)));
        _ = Assert.Single(app.Windows);
    }
}
