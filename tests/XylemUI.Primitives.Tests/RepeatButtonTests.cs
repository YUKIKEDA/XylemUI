using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The repeat button (row B1, design §13.1, "RepeatButton") in a headless window of 800 × 600, on the virtual clock: the delay and
// the interval, from the options or the window's key repeat, the one run of a release before the first repeat, the pointer that
// leaves and comes back, and the keys. Each button holds a box of 100 × 30 at the top left, so that (50, 15) is on it. The button
// repeats on the window's frames, and Pump runs one frame: a step of the remarks that pumps a time runs it as frames 10 ms apart
// (Frames), unless it names another frame.
public sealed class RepeatButtonTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    // The time between two frames of Frames: the button repeats on the frames, so time moves as a window's refresh moves it.
    private static readonly TimeSpan Frame = 10 * Ms;

    /// <summary>
    /// Held by the left button, the button runs first after the delay and then at each interval, and a release after repeats runs
    /// nothing more; the button has the pressed pseudo-state while it is held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms in its options.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 290 ms, 10 ms, 90 ms, and 10 ms; read the pressed state; release; pump 1 s.
    ///
    /// Expected:
    /// - 0, 1, 1, 2 runs; pressed while held; 2 runs after the release and a second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_Held_RunsAfterTheDelayThenAtEachInterval()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        foreach (int ms in new[] { 290, 10, 90, 10 })
        {
            Frames(app, ms * Ms);
            seen.Add(runs);
        }

        bool pressed = (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;
        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));

        Assert.Equal([0, 1, 1, 2], seen);
        Assert.True(pressed);
        Assert.Equal(2, runs);
    }

    /// <summary>
    /// A release before the first repeat runs the button once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with the default options.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 100 ms; release; pump 1 s.
    ///
    /// Expected:
    /// - One run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_ReleasedBeforeTheFirstRepeat_RunsOnce()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => RepeatButton(Box().Width(100).Height(30), () => runs++));
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 100 * Ms);
        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));

        Assert.Equal(1, runs);
    }

    /// <summary>
    /// With no options, the delay and the interval are the window's key repeat, read at each press: the headless default of 300 ms
    /// and 100 ms, and a value set while the button is held applies from the next press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with the default options, in an app with the default key repeat.
    ///
    /// Steps:
    /// - Press; pump 290 ms, 10 ms, 100 ms, reading the runs; set the key repeat to 500 ms and 50 ms; run frames for
    ///   100 ms; release. Press again; pump 490 ms, 10 ms, 50 ms, reading the runs from the second press; release; settle.
    ///
    /// Expected:
    /// - 0, 1, 2 and then 3 at the old interval; 0, 1, 2 for the second press.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_NoOptions_TakesTheKeyRepeatAtEachPress()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => RepeatButton(Box().Width(100).Height(30), () => runs++));
        _ = app.PumpAndSettle();
        var first = new List<int>();
        var second = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        foreach (int ms in new[] { 290, 10, 100 })
        {
            Frames(app, ms * Ms);
            first.Add(runs);
        }

        app.SetKeyboardRepeat(new KeyboardRepeat(500 * Ms, 50 * Ms));
        Frames(app, 100 * Ms);
        first.Add(runs);
        app.Pointer.Up();

        int before = runs;
        app.Pointer.Down();
        foreach (int ms in new[] { 490, 10, 50 })
        {
            Frames(app, ms * Ms);
            second.Add(runs - before);
        }

        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal([0, 1, 2, 3], first);
        Assert.Equal([0, 1, 2], second);
    }

    /// <summary>
    /// The button stops repeating while the pointer that holds it is outside it, starts again the delay after the pointer comes back
    /// with the button still down, and a release outside runs nothing more (design §13.1, "RepeatButton", WinUI's form, Issue #996).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 300 ms; move to (400, 300); run the frame of the move; read the animations and whether a frame
    ///   is asked for; pump 1 s; move back to (50, 15); pump 290 ms, 10 ms, and 100 ms; move to (400, 300); pump 1 s; release
    ///   there; pump 1 s. Press again at (50, 15); pump 300 ms; release; settle.
    ///
    /// Expected:
    /// - No animation runs and no frame is asked for while the pointer is outside, so the window does not wake for it.
    /// - 1 run after the delay; still 1 after a second outside; 1 a moment before the delay after the return, 2 at it, 3 an interval
    ///   later; still 3 after a second outside and after the release there; 4 at the next press's delay.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_PointerOutside_StopsAndComesBackAfterTheDelay()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        seen.Add(runs);
        app.Pointer.Move(400, 300);
        app.Pump(TimeSpan.Zero);
        (int, bool) outside = (app.Tree.MainWindow.Animations.Count, app.FramePending);
        Frames(app, TimeSpan.FromSeconds(1));
        seen.Add(runs);
        app.Pointer.Move(50, 15);
        foreach (int ms in new[] { 290, 10, 100 })
        {
            Frames(app, ms * Ms);
            seen.Add(runs);
        }

        app.Pointer.Move(400, 300);
        Frames(app, TimeSpan.FromSeconds(1));
        seen.Add(runs);
        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));
        seen.Add(runs);
        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        seen.Add(runs);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((0, false), outside);
        Assert.Equal([1, 1, 1, 2, 3, 3, 3, 4], seen);
    }

    /// <summary>
    /// The pointer is outside past any of the button's four sides: past each one the repeats stop, and back over the button they
    /// start again after the delay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms, in a box with a padding of 100: the
    ///   button spans (100, 100) to (200, 130).
    ///
    /// Steps:
    /// - Press at (150, 115); pump 300 ms. For (50, 115) on the left, (250, 115) on the right, (150, 50) above, and (150, 180)
    ///   below: move there; pump 1 s; move back to (150, 115); pump 300 ms. Release; settle.
    ///
    /// Expected:
    /// - 1 run after the delay; for each side, no run while outside and one more 300 ms after the return.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_PointerPastEachSide_Stops()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box(
                    RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
                        .Width(100)
                        .Height(30)
                )
                .Padding(100)
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(150, 115);
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        seen.Add(runs);
        foreach ((int x, int y) in new[] { (50, 115), (250, 115), (150, 50), (150, 180) })
        {
            app.Pointer.Move(x, y);
            Frames(app, TimeSpan.FromSeconds(1));
            seen.Add(runs);
            app.Pointer.Move(150, 115);
            Frames(app, 300 * Ms);
            seen.Add(runs);
        }

        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal([1, 1, 2, 2, 3, 3, 4, 4, 5], seen);
    }

    /// <summary>
    /// The pointer's moves over the held button, and outside it, allocate nothing: the button tests the box with no allocation, and
    /// a return over it puts the button back in the animations, as a press does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button with a delay of 300 ms and an interval of 100 ms, held by the left button at (50, 15) for 300 ms; warmed
    ///   up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move to (40 + i % 20, 15) and pump 16 ms.
    /// - Move to (400, 300); 1,000 iterations: move to (400 + i % 20, 300) and pump 16 ms.
    ///
    /// Expected:
    /// - No allocation in either.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_MovesWhileHeld_AllocateNothing()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), static () => { }, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 300 * Ms);

        void Over(int i)
        {
            app.Pointer.Move(40 + (i % 20), 15);
            app.Pump(16 * Ms);
        }

        void Outside(int i)
        {
            app.Pointer.Move(400 + (i % 20), 300);
            app.Pump(16 * Ms);
        }

        for (int i = 0; i < 1_000; i++)
        {
            Over(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Over);
        app.Pointer.Move(400, 300);
        for (int i = 0; i < 1_000; i++)
        {
            Outside(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Outside);
        app.Pointer.Up();
    }

    /// <summary>
    /// A pointer that leaves before the first repeat and comes back waits a whole delay from its return, not the rest of the first
    /// one; a release over the button after that wait and its repeat runs nothing more, and a release over it before any repeat runs
    /// it once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 200 ms; move to (400, 300); pump 200 ms; move back; pump 290 ms
    ///   and 10 ms; release; pump 1 s.
    /// - Press again; move to (400, 300); pump 500 ms; move back; pump 100 ms; release; pump 1 s.
    ///
    /// Expected:
    /// - 0 runs outside, 0 a moment before the delay after the return, 1 at it; 1 after the release.
    /// - 2 after the second press's release: the one run of a press with no repeat.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_PointerBackBeforeTheFirstRepeat_WaitsAWholeDelay()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 200 * Ms);
        app.Pointer.Move(400, 300);
        Frames(app, 200 * Ms);
        seen.Add(runs);
        app.Pointer.Move(50, 15);
        foreach (int ms in new[] { 290, 10 })
        {
            Frames(app, ms * Ms);
            seen.Add(runs);
        }

        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));
        seen.Add(runs);
        app.Pointer.Down();
        app.Pointer.Move(400, 300);
        Frames(app, 500 * Ms);
        app.Pointer.Move(50, 15);
        Frames(app, 100 * Ms);
        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));
        seen.Add(runs);

        Assert.Equal([0, 0, 1, 1, 2], seen);
    }

    /// <summary>
    /// A button that Space holds goes on repeating while another pointer button's press on it moves outside: only the pointer that
    /// holds the button stops it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Click at (50, 15) with the left button. Down of Space; press the right button at (50, 15); move to (400, 300); pump 400 ms;
    ///   release the right button; up of Space; settle.
    ///
    /// Expected:
    /// - 1 run of the click; 3 after Space held it, whatever the pointer held before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_HeldBySpace_GoesOnWhenAPointerLeaves()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.Keyboard.Down(Key.Space);
        app.Pointer.Down(PointerButton.Right);
        app.Pointer.Move(400, 300);
        Frames(app, 400 * Ms);
        int held = runs;
        app.Pointer.Up(PointerButton.Right);
        _ = app.Keyboard.Up(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal(3, held);
    }

    /// <summary>
    /// Space pressed and released while the pointer holds the button does nothing: the pointer's hold goes on at its own times, and
    /// its release ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 200 ms; down of Space; pump 100 ms; read the runs; up of Space; read the pressed state; pump 100 ms;
    ///   read the runs; release; pump 1 s; read the pressed state.
    ///
    /// Expected:
    /// - 1 run at 300 ms and 2 at 400 ms; pressed after the up of Space; 2 runs and not pressed at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_SpaceWhileThePointerHoldsIt_DoesNothing()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        bool Pressed() => (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 200 * Ms);
        _ = app.Keyboard.Down(Key.Space);
        Frames(app, 100 * Ms);
        int first = runs;
        _ = app.Keyboard.Up(Key.Space);
        bool held = Pressed();
        Frames(app, 100 * Ms);
        int second = runs;
        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));

        Assert.Equal((1, 2, 2), (first, second, runs));
        Assert.Equal((true, false), (held, Pressed()));
    }

    /// <summary>
    /// The pointer pressed and released, or taken away, while Space holds the button does nothing: the hold of Space goes on at its
    /// own times, and its up ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms; the pointer over it.
    ///
    /// Steps:
    /// - Down of Space; pump 200 ms; press at (50, 15); pump 100 ms; read the runs; release, or lose the capture; read the pressed
    ///   state; pump 100 ms; read the runs; up of Space; read the pressed state; pump 1 s; read the runs. Press at (50, 15) again;
    ///   pump 300 ms; release; read the runs and the pressed state.
    ///
    /// Expected:
    /// - 1 run at 300 ms and 2 at 400 ms, pressed after the release; not pressed after the up of Space, and 2 runs; 3 after the new
    ///   press, which is not refused, and not pressed.
    /// </remarks>
    /// <param name="cancels">Whether the pointer loses its capture; it is released otherwise.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatButton_PointerWhileSpaceHoldsIt_DoesNothing(bool cancels)
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        bool Pressed() => (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;
        var seen = new List<(int Runs, bool Pressed)>();

        app.Pointer.Move(50, 15);
        _ = app.Keyboard.Down(Key.Space);
        Frames(app, 200 * Ms);
        app.Pointer.Down();
        Frames(app, 100 * Ms);
        seen.Add((runs, Pressed()));
        if (cancels)
        {
            Send(app, PointerInputKind.CaptureLost, 50, 15, PointerType.Mouse);
        }
        else
        {
            app.Pointer.Up();
        }

        seen.Add((runs, Pressed()));
        Frames(app, 100 * Ms);
        seen.Add((runs, Pressed()));
        _ = app.Keyboard.Up(Key.Space);
        Frames(app, TimeSpan.FromSeconds(1));
        seen.Add((runs, Pressed()));
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        app.Pointer.Up();
        seen.Add((runs, Pressed()));
        _ = app.PumpAndSettle();

        Assert.Equal([(1, true), (1, true), (2, true), (2, false), (3, false)], seen);
    }

    /// <summary>
    /// Space held shortly, with a click of the pointer in it or across its up, runs the button once: the pointer's click is not one
    /// more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused repeat button whose run counts, with the default delay; the pointer over it.
    ///
    /// Steps:
    /// - Down of Space, press, release, up of Space; read the runs. Down of Space, press, up of Space, release; read the runs and the
    ///   pressed state.
    ///
    /// Expected:
    /// - 1 run, then 2; not pressed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_ShortSpaceWithAPointersClick_RunsOnce()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = RepeatButton(Box().Width(100).Height(30), () => runs++));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        app.Pointer.Move(50, 15);
        _ = app.Keyboard.Down(Key.Space);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.Keyboard.Up(Key.Space);
        int inside = runs;
        _ = app.Keyboard.Down(Key.Space);
        app.Pointer.Down();
        _ = app.Keyboard.Up(Key.Space);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((1, 2), (inside, runs));
        Assert.True((app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) == 0);
    }

    /// <summary>
    /// A button disabled while Space holds it, and enabled again, is held by no key: the release of a later press of the pointer
    /// clears its pressed state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused repeat button, disabled while a signal is true.
    ///
    /// Steps:
    /// - Down of Space; disable; settle; enable; settle; press at (50, 15); read the pressed state; release; read it.
    ///
    /// Expected:
    /// - Pressed, then not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_DisabledWhileSpaceHoldsIt_KeepsNoPressedState()
    {
        Element button = default;
        var disabled = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => { }).Disabled(disabled)
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        bool Pressed() => (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;

        _ = app.Keyboard.Down(Key.Space);
        disabled.Set(true);
        _ = app.PumpAndSettle();
        disabled.Set(false);
        _ = app.PumpAndSettle();
        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        bool down = Pressed();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (down, Pressed()));
    }

    /// <summary>
    /// A button whose own run removes it, or disables it, runs no more: no animation of it stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button (delay 300 ms, interval 100 ms) shown while a signal is true and disabled while another is; its run counts,
    ///   and removes it or disables it.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 1 s; read the animations; release; settle.
    ///
    /// Expected:
    /// - 1 run; no animation.
    /// </remarks>
    /// <param name="removes">Whether the run removes the button; it disables it otherwise.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatButton_ItsRunEndsIt_RunsNoMore(bool removes)
    {
        int runs = 0;
        var shown = Signal.Create(true);
        var disabled = Signal.Create(false);
        void Run()
        {
            runs++;
            (removes ? shown : disabled).Set(!removes);
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Show(shown, () =>
                RepeatButton(Box().Width(100).Height(30), Run, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms }).Disabled(disabled)
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, TimeSpan.FromSeconds(1));
        int running = app.Tree.MainWindow.Animations.Count;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0), (runs, running));
    }

    /// <summary>
    /// Space holds the button as the pointer does, and a down of the OS's repeat does nothing more; Enter runs it once on each down,
    /// repeats included; a modifier makes neither the button's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Down of Space; repeated down of Space; pump 400 ms; up of Space. Down of Space; pump 100 ms; up of Space. Down of Enter;
    ///   repeated down of Enter. Down of Shift+Space; settle.
    ///
    /// Expected:
    /// - 2 runs after the first hold; 3 after the short one; 5 after Enter; Shift+Space is not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_Keys_SpaceHoldsAndEnterRunsOnEachDown()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        var seen = new List<int>();

        _ = app.Keyboard.Down(Key.Space);
        _ = app.Keyboard.Down(Key.Space, isRepeat: true);
        Frames(app, 400 * Ms);
        _ = app.Keyboard.Up(Key.Space);
        seen.Add(runs);
        _ = app.Keyboard.Down(Key.Space);
        Frames(app, 100 * Ms);
        _ = app.Keyboard.Up(Key.Space);
        seen.Add(runs);
        _ = app.Keyboard.Down(Key.Enter);
        _ = app.Keyboard.Down(Key.Enter, isRepeat: true);
        seen.Add(runs);
        bool shiftSpace = app.Keyboard.Down(Key.Space, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        Assert.Equal([2, 3, 5], seen);
        Assert.False(shiftSpace);
    }

    /// <summary>
    /// A click with no count, as the access key and assistive technology's Invoke make, runs the button once (design §13.1,
    /// question 27).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts.
    ///
    /// Steps:
    /// - Click it from a key, as Invoke does; pump 1 s.
    ///
    /// Expected:
    /// - One run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_Invoke_RunsOnce()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = RepeatButton(Box().Width(100).Height(30), () => runs++));
        _ = app.PumpAndSettle();

        app.Input.ClickFromKey(button.Node, app.Time.Elapsed);
        Frames(app, TimeSpan.FromSeconds(1));

        Assert.Equal(1, runs);
        Assert.Equal(SemanticsRole.Button, app.AccessibilityOf(button).Role);
    }

    /// <summary>
    /// A button disabled while it is held stops repeating.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 300 ms; disable it; pump 1 s.
    ///
    /// Expected:
    /// - One run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_DisabledWhileHeld_Stops()
    {
        int runs = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        app.Tree.SetDisabled(button.Node, true);
        Frames(app, TimeSpan.FromSeconds(1));

        Assert.Equal(1, runs);
    }

    /// <summary>
    /// A press moved outside the button and released there before the first repeat runs nothing: the press is taken back, as a
    /// button's is (design §13.1, "RepeatButton", PR #1055's question 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); move to (400, 300); pump 200 ms; release there; pump 1 s.
    ///
    /// Expected:
    /// - No run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_ReleasedOutsideBeforeTheFirstRepeat_RunsNothing()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pointer.Move(400, 300);
        Frames(app, 200 * Ms);
        app.Pointer.Up();
        Frames(app, TimeSpan.FromSeconds(1));

        Assert.Equal(0, runs);
    }

    /// <summary>
    /// While it is held, the button is in the window's animations and asks for each frame, as the repeats run on the frames; a
    /// release takes it out, and no frame is asked for (design §13.1, "RepeatButton", the frame clock).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); pump no time; read the animations and whether a frame is asked for; pump 350 ms; read them
    ///   again; release; read the animations at once; settle; read them and whether a frame is asked for again.
    ///
    /// Expected:
    /// - One animation and a frame asked for while held, before and after the first repeat; no animation at the release itself,
    ///   with no frame needed to take it out; none of either after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_Held_RunsOnTheFrames()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<(int, bool)>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(TimeSpan.Zero);
        seen.Add((app.Tree.MainWindow.Animations.Count, app.FramePending));
        Frames(app, 350 * Ms);
        seen.Add((app.Tree.MainWindow.Animations.Count, app.FramePending));
        app.Pointer.Up();
        int released = app.Tree.MainWindow.Animations.Count;
        _ = app.PumpAndSettle();
        seen.Add((app.Tree.MainWindow.Animations.Count, app.FramePending));

        Assert.Equal([(1, true), (1, true), (0, false)], seen);
        Assert.Equal(0, released);
        Assert.Equal(1, runs);
    }

    /// <summary>
    /// At a refresh of 60 Hz, the repeats keep the refresh's cadence: at the OS's fastest key repeat (33 ms) and at 34 ms, a little
    /// longer than two frames, each repeat comes two frames after the one before, as a timer that falls due between frames would not
    /// (design §13.1, "RepeatButton", the frame clock; the owner saw the fastest repeat stutter, Issue #996).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 500 ms and an interval of 33 ms; then one with an interval of 34 ms.
    ///
    /// Steps:
    /// - For each: press at (50, 15); pump 300 frames of 1/60 s, noting the frames after which the count grew; release; settle.
    ///
    /// Expected:
    /// - For each, more than 100 repeats, and every two repeats in a row are two frames apart.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_FastRepeats_KeepTheRefreshsCadence()
    {
        foreach (int interval in new[] { 33, 34 })
        {
            int runs = 0;
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
                RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 500 * Ms, Interval = interval * Ms })
            );
            _ = app.PumpAndSettle();
            var at = new List<int>();

            app.Pointer.Move(50, 15);
            app.Pointer.Down();
            for (int frame = 1; frame <= 300; frame++)
            {
                int before = runs;
                app.Pump(TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60));
                if (runs != before)
                {
                    at.Add(frame);
                }
            }

            app.Pointer.Up();
            _ = app.PumpAndSettle();

            Assert.True(at.Count > 100, $"{at.Count} repeats at {interval} ms");
            Assert.All(at.Zip(at.Skip(1), static (a, b) => b - a), static gap => Assert.Equal(2, gap));
        }
    }

    /// <summary>
    /// A frame that comes long after the one before runs no repeat more than a quarter of the interval before it is due: the half
    /// frame that the button allows a repeat to come early by is no more than that.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 270 ms as one frame; read the runs; pump 30 ms as one frame; read the runs; release; settle.
    ///
    /// Expected:
    /// - 0 runs 30 ms before the delay, more than a quarter of the interval; 1 at it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_LateFrame_RunsNoRepeatFarBeforeItIsDue()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(270 * Ms);
        seen.Add(runs);
        app.Pump(30 * Ms);
        seen.Add(runs);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal([0, 1], seen);
    }

    /// <summary>
    /// A touch and a pen hold the button as the left button does, and a cancel of the press (another window took the capture) stops
    /// it with no run of the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - For a touch and then a pen: down at (50, 15); pump 400 ms; up; pump 1 s. Then a mouse press; pump 300 ms; the capture lost;
    ///   pump 1 s.
    ///
    /// Expected:
    /// - 2 runs for each of the touch and the pen; 1 run for the mouse's press, none after the cancel: 5 in all.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_TouchPenAndCancel()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        foreach (PointerType type in new[] { PointerType.Touch, PointerType.Pen })
        {
            Send(app, PointerInputKind.Down, 50, 15, type);
            Frames(app, 400 * Ms);
            Send(app, PointerInputKind.Up, 50, 15, type);
            Frames(app, TimeSpan.FromSeconds(1));
            seen.Add(runs);
        }

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        Send(app, PointerInputKind.CaptureLost, 50, 15, PointerType.Mouse);
        Frames(app, TimeSpan.FromSeconds(1));
        _ = app.PumpAndSettle();

        Assert.Equal([2, 4], seen);
        Assert.Equal(5, runs);
    }

    /// <summary>
    /// The keys are the button's only while the button itself has the focus: with the focus on another node or on a focusable node
    /// in its content, Space and Enter neither hold nor run it. The focus lost while Space holds it stops it with no run, and Enter
    /// with a modifier is not the button's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row: a repeat button (delay 300 ms, interval 100 ms) whose content is a focusable box, and a focusable box after it.
    ///
    /// Steps:
    /// - Focus the box after; down of Space; pump 400 ms; up of Space; down of Enter. Focus the box in the content; the same. Focus
    ///   the button; down of Space; pump 200 ms; Tab to the next node; pump 1 s; up of Space. Focus the button; down of Control+Enter
    ///   and of Shift+Enter.
    ///
    /// Expected:
    /// - No run throughout; the two modified Enters are not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_Keys_OnlyWithItsOwnFocus()
    {
        int runs = 0;
        Element button = default;
        Element inner = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                button = RepeatButton(
                    inner = Box().Width(100).Height(30).Focusable(),
                    () => runs++,
                    new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms }
                ),
                after = Box().Width(50).Height(30).Focusable()
            )
        );
        _ = app.PumpAndSettle();

        foreach (Element other in new[] { after, inner })
        {
            Assert.True(app.Focus(other));
            _ = app.Keyboard.Down(Key.Space);
            Frames(app, 400 * Ms);
            _ = app.Keyboard.Up(Key.Space);
            _ = app.Keyboard.Down(Key.Enter);
        }

        Assert.True(app.Focus(button));
        _ = app.Keyboard.Down(Key.Space);
        Frames(app, 200 * Ms);
        Assert.True(app.Focus(after));
        Frames(app, TimeSpan.FromSeconds(1));
        _ = app.Keyboard.Up(Key.Space);
        Assert.True(app.Focus(button));
        bool control = app.Keyboard.Down(Key.Enter, KeyModifiers.Control);
        bool shift = app.Keyboard.Down(Key.Enter, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        Assert.Equal(0, runs);
        Assert.False(control);
        Assert.False(shift);
    }

    /// <summary>
    /// A button whose scope is disposed while it is held runs no more: it is out of the animations.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button (delay 300 ms, interval 100 ms) whose run counts, shown while a signal is true.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 300 ms; write false to the signal, which disposes the button's scope; read the animations; settle;
    ///   pump 1 s; release.
    ///
    /// Expected:
    /// - 1 run, and 1 at the end; no animation runs once the scope is disposed, nor at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_ScopeDisposedWhileHeld_RunsNoMore()
    {
        int runs = 0;
        var shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Show(shown, () =>
                RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        Frames(app, 300 * Ms);
        shown.Set(false);
        int disposed = app.Tree.MainWindow.Animations.Count;
        _ = app.PumpAndSettle();
        Frames(app, TimeSpan.FromSeconds(1));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(1, runs);
        Assert.Equal((0, 0), (disposed, app.Tree.MainWindow.Animations.Count));
    }

    /// <summary>
    /// The options refuse a delay or an interval of 0 or less, and take <see langword="null"/>; the button refuses a null action
    /// (design §13.1, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with a delay of 0, an interval of −1 ms, and both null; make a repeat button with a null action and a null
    ///   label.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> twice; the null options are made; <see cref="ArgumentNullException"/> twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_InvalidArguments_Throw()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new RepeatButtonOptions { Delay = TimeSpan.Zero });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new RepeatButtonOptions { Interval = -Ms });
        var none = new RepeatButtonOptions { Delay = null, Interval = null };
        int thrown = 0;

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Func<Element>[] parts = [() => RepeatButton(Box(), null!), () => RepeatButton((string)null!, () => { })];
            foreach (Func<Element> part in parts)
            {
                try
                {
                    _ = part();
                }
                catch (ArgumentNullException)
                {
                    thrown++;
                }
            }

            return Box();
        });

        Assert.Null(none.Delay);
        Assert.Equal(2, thrown);
    }

    // An input of a pointer type the headless pointer does not send (a touch, a pen), or a lost capture, at a point.
    private static void Send(HeadlessApp app, PointerInputKind kind, int x, int y, PointerType type)
    {
        // A touch and a pen in contact hold the left button from the down to the up.
        bool held = kind is PointerInputKind.Down or PointerInputKind.Move;
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                held ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                app.Time.Elapsed,
                type,
                Delta: default(Vector2)
            )
        );
    }

    // Moves time by the duration in frames of Frame, each pumped: the last one is shorter when the duration is no whole number of
    // frames.
    private static void Frames(HeadlessApp app, TimeSpan duration)
    {
        for (TimeSpan left = duration; left > TimeSpan.Zero; left -= Frame)
        {
            app.Pump(left < Frame ? left : Frame);
        }
    }
}
