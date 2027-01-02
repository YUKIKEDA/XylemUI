using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The hold button (row B1, design §13.1, "The hold button") in a headless window of 800 × 600, on the virtual clock: the progress
// written on each frame, the run at the delay, the return to 0, the keys, the Invoke, and the tooltip it holds back (design §13.1,
// "The tooltip's mechanism"). Each button holds a box of 100 × 30 at the top left, so that (50, 15) is on it. Time moves with Pump,
// which fires the timers that fall due and runs one frame; the button sets no timer, and acts on a frame (design §13.1, "The frame
// clock").
public sealed class HoldButtonTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// Held by the left button, the button writes its progress on each frame, runs once at the delay, stays at 1 until it is
    /// released, and goes back to 0 at the release; it has the pressed pseudo-state while it is held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with the default delay of 3000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 1500 ms; read; pump 1500 ms; read; pump 1 s; read; release; read.
    ///
    /// Expected:
    /// - (0.5, 0 runs), (1, 1 run), (1, 1 run) while held and pressed; (0, 1 run) after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_Held_WritesTheProgressAndRunsOnceAtTheDelay()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = HoldButton(Box().Width(100).Height(30), () => runs++, progress));
        _ = app.PumpAndSettle();
        var seen = new List<(double, int)>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        foreach (int ms in new[] { 1500, 1500, 1000 })
        {
            app.Pump(ms * Ms);
            seen.Add((progress.Get(), runs));
        }

        bool pressed = (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;
        app.Pointer.Up();
        seen.Add((progress.Get(), runs));

        Assert.Equal([(0.5, 0), (1, 1), (1, 1), (0, 1)], seen);
        Assert.True(pressed);
    }

    /// <summary>
    /// The pointer pressed and released while Space holds the button does nothing: the hold of Space goes on to the delay, and its up
    /// ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused hold button with the default delay of 3000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Down of Space; pump 1000 ms; press and release at (50, 15); pump 500 ms; read; pump 1500 ms; read; up of Space; read.
    ///
    /// Expected:
    /// - (0.5, 0 runs, pressed), (1, 1 run, pressed), (0, 1 run, not pressed).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_PointerWhileSpaceHoldsIt_DoesNothing()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = HoldButton(Box().Width(100).Height(30), () => runs++, progress));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        var seen = new List<(double, int, bool)>();
        void Read() => seen.Add((progress.Get(), runs, (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0));

        _ = app.Keyboard.Down(Key.Space);
        app.Pump(1000 * Ms);
        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pointer.Up();
        app.Pump(500 * Ms);
        Read();
        app.Pump(1500 * Ms);
        Read();
        _ = app.Keyboard.Up(Key.Space);
        Read();

        Assert.Equal([(0.5, 0, true), (1, 1, true), (0, 1, false)], seen);
    }

    /// <summary>
    /// The button acts on the first frame at or past the delay, the frame that writes the progress 1, and sets no timer for it
    /// (design §13.1, "The frame clock").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 100 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Press at (50, 15); read whether a timer is due; then 7 frames of 16 ms, reading the runs and the progress after each.
    ///
    /// Expected:
    /// - No timer due; no run and a progress under 1 for the frames at 16 to 96 ms; at 112 ms, the progress 1 and 1 run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_Held_ActsOnTheFirstFrameAtTheDelay()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 100 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<(bool, int)>();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        TimeSpan? timer = app.Time.UntilNextTimer();
        for (int i = 0; i < 7; i++)
        {
            app.Pump(16 * Ms);
            seen.Add((progress.Get() == 1, runs));
        }

        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Null(timer);
        Assert.Equal([(false, 0), (false, 0), (false, 0), (false, 0), (false, 0), (false, 0), (true, 1)], seen);
    }

    /// <summary>
    /// A release before the delay, and the pointer that leaves the button while it is held, each take the progress back to 0 with no
    /// run; the button pressed again starts from 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 1000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 500 ms; release; read; pump 1 s. Press; pump 500 ms; move to (400, 300); read; move back to
    ///   (50, 15); pump 1 s; release.
    ///
    /// Expected:
    /// - 0 after the release, 0 after the leave; no run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_ReleasedOrLeftBeforeTheDelay_GoesBackToZero()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(500 * Ms);
        app.Pointer.Up();
        double released = progress.Get();
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pointer.Down();
        app.Pump(500 * Ms);
        app.Pointer.Move(400, 300);
        double left = progress.Get();
        app.Pointer.Move(50, 15);
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pointer.Up();

        Assert.Equal((0.0, 0.0), (released, left));
        Assert.Equal(0, runs);
    }

    /// <summary>
    /// A touch that moves past the slop in a scroll container is the container's: the button goes back to 0 with no run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 100 × 100 holding a column of a box of 100 × 40, a hold button (delay 1000 ms), and a box of 100 × 500.
    ///
    /// Steps:
    /// - Touch down at (50, 55), on the button; pump 500 ms; move the touch up to (50, 5); read; pump 1 s; touch up.
    ///
    /// Expected:
    /// - Above 0 before the move; 0 after it; no run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_TouchTakenByAScrollContainer_GoesBackToZero()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(
                    Column(
                        Box().Width(100).Height(40),
                        HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 1000 * Ms }),
                        Box().Width(100).Height(500)
                    )
                )
                .Width(100)
                .Height(100)
        );
        _ = app.PumpAndSettle();

        Send(app, PointerInputKind.Down, 50, 55, PointerType.Touch);
        app.Pump(500 * Ms);
        double before = progress.Get();
        Send(app, PointerInputKind.Move, 50, 5, PointerType.Touch);
        double after = progress.Get();
        app.Pump(TimeSpan.FromSeconds(1));
        Send(app, PointerInputKind.Up, 50, 5, PointerType.Touch);
        _ = app.PumpAndSettle();

        Assert.True(before > 0);
        Assert.Equal(0, after);
        Assert.Equal(0, runs);
    }

    /// <summary>
    /// Space holds the button as the pointer does and its up takes it back to 0; Enter is not the button's (design §13.1, question
    /// 14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused hold button with a delay of 1000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Down of Space; repeated down of Space; pump 1000 ms; read; up of Space; read. Down of Enter.
    ///
    /// Expected:
    /// - (1, 1 run), then (0, 1 run); Enter is not handled and runs nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_SpaceHolds_AndEnterIsNotTheButtons()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        _ = app.Keyboard.Down(Key.Space);
        _ = app.Keyboard.Down(Key.Space, isRepeat: true);
        app.Pump(1000 * Ms);
        (double, int) held = (progress.Get(), runs);
        _ = app.Keyboard.Up(Key.Space);
        (double, int) released = (progress.Get(), runs);
        bool enter = app.Keyboard.Down(Key.Enter);

        Assert.Equal((1.0, 1), held);
        Assert.Equal((0.0, 1), released);
        Assert.False(enter);
        Assert.Equal(1, runs);
    }

    /// <summary>
    /// A click with no count, as the access key and assistive technology's Invoke make, runs the button at once and leaves the
    /// progress at 0 (design §13.1, question 27).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Click it from a key, as Invoke does; settle.
    ///
    /// Expected:
    /// - One run; the progress 0; the role a button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_Invoke_RunsAtOnce()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = HoldButton(Box().Width(100).Height(30), () => runs++, progress));
        _ = app.PumpAndSettle();

        app.Input.ClickFromKey(button.Node, app.Time.Elapsed);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0.0), (runs, progress.Get()));
        Assert.Equal(SemanticsRole.Button, app.AccessibilityOf(button).Role);
    }

    /// <summary>
    /// A touch or a pen held on a hold button with a tooltip shows no tooltip at the long press's 500 ms, and the button runs at its
    /// delay (design §13.1, "The tooltip's mechanism").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button (delay 3000 ms) with a tooltip, whose run counts.
    ///
    /// Steps:
    /// - For a touch and then a pen: down at (50, 15); pump 500 ms; read the popups; pump 2500 ms; read the runs; up; pump 1 s.
    ///
    /// Expected:
    /// - No popup and one more run each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_TouchAndPenHeld_ShowNoTooltip()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => runs++).Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();
        var seen = new List<(int, int)>();

        foreach (PointerType type in new[] { PointerType.Touch, PointerType.Pen })
        {
            Send(app, PointerInputKind.Down, 50, 15, type);
            app.Pump(500 * Ms);
            int popups = app.Popups.Count;
            app.Pump(2500 * Ms);
            seen.Add((popups, runs));
            Send(app, PointerInputKind.Up, 50, 15, type);
            app.Pump(TimeSpan.FromSeconds(1));
        }

        Assert.Equal([(0, 1), (0, 2)], seen);
    }

    /// <summary>
    /// The mouse's tooltip shown over a hold button hides when the button is pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a tooltip.
    ///
    /// Steps:
    /// - Move to (50, 15); pump 400 ms; read the popups; press; pump 0 ms; read them.
    ///
    /// Expected:
    /// - One, then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_Pressed_HidesTheMouseTooltip()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => { }).Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pump(400 * Ms);
        app.Pump(TimeSpan.Zero);
        int shown = app.Popups.Count;
        app.Pointer.Down();
        app.Pump(TimeSpan.Zero);
        int pressed = app.Popups.Count;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0), (shown, pressed));
    }

    /// <summary>
    /// While Space holds the button with the pointer over it, its tooltip does not show at the hover's 400 ms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused hold button (delay 3000 ms) with a tooltip.
    ///
    /// Steps:
    /// - Move to (50, 15); down of Space; pump 400 ms; pump 0 ms; read the popups; up of Space.
    ///
    /// Expected:
    /// - None.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_SpaceHeldUnderThePointer_ShowsNoTooltip()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = HoldButton(Box().Width(100).Height(30), () => { }).Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        app.Pointer.Move(50, 15);
        _ = app.Keyboard.Down(Key.Space);
        app.Pump(400 * Ms);
        app.Pump(TimeSpan.Zero);
        int popups = app.Popups.Count;
        _ = app.Keyboard.Up(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal(0, popups);
    }

    /// <summary>
    /// A tooltip on an ancestor does not show on a touch's long press of the hold button inside it, and shows on one elsewhere in
    /// the ancestor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 × 80 with a tooltip, holding a hold button of 100 × 30 at the top.
    ///
    /// Steps:
    /// - Touch down at (50, 15); pump 500 ms; read the popups; touch up; pump 1 s. Touch down at (50, 60); pump 500 ms; read them;
    ///   touch up.
    ///
    /// Expected:
    /// - None on the button; one elsewhere.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_AncestorsTooltip_ShowsOnlyAwayFromTheButton()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(HoldButton(Box().Width(100).Height(30), () => { })).Width(100).Height(80).Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();

        Send(app, PointerInputKind.Down, 50, 15, PointerType.Touch);
        app.Pump(500 * Ms);
        int onButton = app.Popups.Count;
        Send(app, PointerInputKind.Up, 50, 15, PointerType.Touch);
        app.Pump(TimeSpan.FromSeconds(1));
        Send(app, PointerInputKind.Down, 50, 60, PointerType.Touch);
        app.Pump(500 * Ms);
        int elsewhere = app.Popups.Count;
        Send(app, PointerInputKind.Up, 50, 60, PointerType.Touch);
        _ = app.PumpAndSettle();

        Assert.Equal((0, 1), (onButton, elsewhere));
    }

    /// <summary>
    /// After the button acted, the pointer that leaves it keeps the progress at 1 until the release (design §13.1, question 22).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 1000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 1000 ms; move to (400, 300); read; release; read.
    ///
    /// Expected:
    /// - 1 after the leave, 0 after the release; one run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_LeftAfterItActed_StaysAtOneUntilTheRelease()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(1000 * Ms);
        app.Pointer.Move(400, 300);
        double left = progress.Get();
        app.Pointer.Up();
        double released = progress.Get();
        _ = app.PumpAndSettle();

        Assert.Equal((1.0, 0.0), (left, released));
        Assert.Equal(1, runs);
    }

    /// <summary>
    /// A button pressed again after a release starts from 0: its progress counts from the new press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 1000 ms, with a progress signal.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 600 ms; release; pump 1 s; press; pump 250 ms; read; release.
    ///
    /// Expected:
    /// - 0.25.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_PressedAgain_StartsFromZero()
    {
        var progress = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => { }, progress, new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(600 * Ms);
        app.Pointer.Up();
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pointer.Down();
        app.Pump(250 * Ms);
        double again = progress.Get();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(0.25, again);
    }

    /// <summary>
    /// The button runs frames only while it is held: it is in the window's animations while held, and not after a release or after
    /// it acted (design §13.1, question 22).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 1000 ms.
    ///
    /// Steps:
    /// - Read the animations; press at (50, 15); pump 100 ms; read; release; read. Press; pump 1000 ms; read; release.
    ///
    /// Expected:
    /// - 0, 1, 0; 0 after it acted while still held.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_RunsFramesOnlyWhileHeld()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => { }, options: new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<int> { app.Tree.MainWindow.Animations.Count };

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(100 * Ms);
        seen.Add(app.Tree.MainWindow.Animations.Count);
        app.Pointer.Up();
        seen.Add(app.Tree.MainWindow.Animations.Count);
        app.Pointer.Down();
        app.Pump(1000 * Ms);
        seen.Add(app.Tree.MainWindow.Animations.Count);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal([0, 1, 0, 0], seen);
    }

    /// <summary>
    /// A touch and a pen hold the button as the left button does, and a cancel of the press takes it back to 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 1000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - For a touch and then a pen: down at (50, 15); pump 500 ms; read; pump 500 ms; read; up. Then a mouse press; pump 500 ms;
    ///   the capture lost; read; pump 1 s.
    ///
    /// Expected:
    /// - (0.5, 1) for each of the touch and the pen, with a run at the delay; 0 after the cancel; 2 runs in all.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_TouchPenAndCancel()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();
        var seen = new List<double>();

        foreach (PointerType type in new[] { PointerType.Touch, PointerType.Pen })
        {
            Send(app, PointerInputKind.Down, 50, 15, type);
            app.Pump(500 * Ms);
            seen.Add(progress.Get());
            app.Pump(500 * Ms);
            seen.Add(progress.Get());
            Send(app, PointerInputKind.Up, 50, 15, type);
        }

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(500 * Ms);
        Send(app, PointerInputKind.CaptureLost, 50, 15, PointerType.Mouse);
        seen.Add(progress.Get());
        app.Pump(TimeSpan.FromSeconds(1));
        _ = app.PumpAndSettle();

        Assert.Equal([0.5, 1, 0.5, 1, 0], seen);
        Assert.Equal(2, runs);
    }

    /// <summary>
    /// The keys are the button's only while the button itself has the focus: with the focus on another node or on a focusable node
    /// in its content, Space does not hold it. The focus lost while Space holds it takes it back to 0 with no run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row: a hold button (delay 1000 ms, with a progress signal) whose content is a focusable box, and a focusable box after it.
    ///
    /// Steps:
    /// - Focus the box after; down of Space; pump 1500 ms; up. Focus the box in the content; the same. Focus the button; down of Space;
    ///   pump 500 ms; read; focus the box after; read; pump 1 s; up of Space.
    ///
    /// Expected:
    /// - No run throughout; 0.5 while Space holds it, 0 after the focus left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_Space_OnlyWithItsOwnFocus()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        Element button = default;
        Element inner = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                button = HoldButton(
                    inner = Box().Width(100).Height(30).Focusable(),
                    () => runs++,
                    progress,
                    new HoldButtonOptions { Delay = 1000 * Ms }
                ),
                after = Box().Width(50).Height(30).Focusable()
            )
        );
        _ = app.PumpAndSettle();

        foreach (Element other in new[] { after, inner })
        {
            Assert.True(app.Focus(other));
            _ = app.Keyboard.Down(Key.Space);
            app.Pump(1500 * Ms);
            _ = app.Keyboard.Up(Key.Space);
        }

        Assert.True(app.Focus(button));
        _ = app.Keyboard.Down(Key.Space);
        app.Pump(500 * Ms);
        double held = progress.Get();
        Assert.True(app.Focus(after));
        double left = progress.Get();
        app.Pump(TimeSpan.FromSeconds(1));
        _ = app.Keyboard.Up(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal((0.5, 0.0), (held, left));
        Assert.Equal(0, runs);
    }

    /// <summary>
    /// A button disabled while it is held stops its frames and its progress at once, goes back to 0, and does not act.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button with a delay of 1000 ms, whose run counts, with a progress signal.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 500 ms; disable it; pump 16 ms; read the progress and the animations; pump 1 s.
    ///
    /// Expected:
    /// - 0 and no animation; no run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_DisabledWhileHeld_Stops()
    {
        int runs = 0;
        var progress = Signal.Create(0.0);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = HoldButton(Box().Width(100).Height(30), () => runs++, progress, new HoldButtonOptions { Delay = 1000 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(500 * Ms);
        app.Tree.SetDisabled(button.Node, true);
        app.Pump(16 * Ms);
        (double, int) after = (progress.Get(), app.Tree.MainWindow.Animations.Count);
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((0.0, 0), after);
        Assert.Equal(0, runs);
    }

    /// <summary>
    /// A button whose scope is disposed while it is held does not act: its frames are gone, it set no timer, and its tooltips' table
    /// no longer holds it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hold button (delay 1000 ms) whose run counts, shown while a signal is true.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 500 ms; write false to the signal; settle; pump 1 s; release.
    ///
    /// Expected:
    /// - No run; no animation and no timer due.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_ScopeDisposedWhileHeld_DoesNotAct()
    {
        int runs = 0;
        var shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Show(shown, () => HoldButton(Box().Width(100).Height(30), () => runs++, options: new HoldButtonOptions { Delay = 1000 * Ms }))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(500 * Ms);
        shown.Set(false);
        _ = app.PumpAndSettle();
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(0, runs);
        Assert.Equal(0, app.Tree.MainWindow.Animations.Count);
        Assert.Null(app.Time.UntilNextTimer());
    }

    /// <summary>
    /// A tooltip on an ancestor shows when the pointer comes over the ancestor while Space holds the hold button inside it: only the
    /// anchor itself is looked up (design §13.1, "The tooltip's mechanism", PR #1055's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 × 80 with a tooltip, holding a focused hold button (delay 3000 ms) of 100 × 30 at the top.
    ///
    /// Steps:
    /// - Down of Space; move the pointer to (50, 15), over the button; pump 400 ms; pump 0 ms; read the popups; up of Space.
    ///
    /// Expected:
    /// - One popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_SpaceHeld_AncestorsTooltipShows()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(button = HoldButton(Box().Width(100).Height(30), () => { })).Width(100).Height(80).Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        _ = app.Keyboard.Down(Key.Space);
        app.Pointer.Move(50, 15);
        app.Pump(400 * Ms);
        app.Pump(TimeSpan.Zero);
        int popups = app.Popups.Count;
        _ = app.Keyboard.Up(Key.Space);
        app.Pointer.Move(400, 300);
        _ = app.PumpAndSettle();

        Assert.Equal(1, popups);
    }

    /// <summary>
    /// A tooltip shown for the button hides when Space presses it, as on a pointer's press: the button shows none while it is held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused hold button with a tooltip.
    ///
    /// Steps:
    /// - Move to (50, 15); pump 400 ms; read the popups; down of Space; pump 0 ms; read them; up of Space.
    ///
    /// Expected:
    /// - One, then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_SpacePress_HidesItsTooltip()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = HoldButton(Box().Width(100).Height(30), () => { }).Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        app.Pointer.Move(50, 15);
        app.Pump(400 * Ms);
        app.Pump(TimeSpan.Zero);
        int shown = app.Popups.Count;
        _ = app.Keyboard.Down(Key.Space);
        app.Pump(TimeSpan.Zero);
        int held = app.Popups.Count;
        _ = app.Keyboard.Up(Key.Space);
        app.Pointer.Move(400, 300);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0), (shown, held));
    }

    /// <summary>
    /// The options refuse a delay of 0 or less; the button refuses a null action (design §13.1, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with a delay of 0 and of −1 ms; read the default; make a hold button with a null action and a null label.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> twice; 3000 ms; <see cref="ArgumentNullException"/> twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_InvalidArguments_Throw()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HoldButtonOptions { Delay = TimeSpan.Zero });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HoldButtonOptions { Delay = -Ms });
        int thrown = 0;

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Func<Element>[] parts = [() => HoldButton(Box(), null!), () => HoldButton((string)null!, () => { })];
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

        Assert.Equal(3000 * Ms, new HoldButtonOptions().Delay);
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
}
