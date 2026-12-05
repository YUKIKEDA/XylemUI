using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The repeat button (row B1, design §13.1, "RepeatButton") in a headless window of 800 × 600, on the virtual clock: the delay and
// the interval, from the options or the window's key repeat, the one run of a release before the first repeat, the pointer that
// leaves, and the keys. Each button holds a box of 100 × 30 at the top left, so that (50, 15) is on it. Time moves with Pump, which
// fires the timers that fall due.
public sealed class RepeatButtonTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// Held by the left button, the button runs first after the delay and then at each interval, and a release after repeats runs
    /// nothing more; the button has the pressed pseudo-state while it is held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms in its options.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 299 ms; pump 1 ms; pump 99 ms; pump 1 ms; read the pressed state; release; pump 1 s.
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
        foreach (int ms in new[] { 299, 1, 99, 1 })
        {
            app.Pump(ms * Ms);
            seen.Add(runs);
        }

        bool pressed = (app.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;
        app.Pointer.Up();
        app.Pump(TimeSpan.FromSeconds(1));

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
        app.Pump(100 * Ms);
        app.Pointer.Up();
        app.Pump(TimeSpan.FromSeconds(1));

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
    /// - Press; pump 299 ms, 1 ms, 100 ms, reading the runs; set the key repeat to 500 ms and 50 ms; pump 100 ms; release. Press
    ///   again; pump 499 ms, 1 ms, 50 ms, reading the runs from the second press; release.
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
        foreach (int ms in new[] { 299, 1, 100 })
        {
            app.Pump(ms * Ms);
            first.Add(runs);
        }

        app.SetKeyboardRepeat(new KeyboardRepeat(500 * Ms, 50 * Ms));
        app.Pump(100 * Ms);
        first.Add(runs);
        app.Pointer.Up();

        int before = runs;
        app.Pointer.Down();
        foreach (int ms in new[] { 499, 1, 50 })
        {
            app.Pump(ms * Ms);
            second.Add(runs - before);
        }

        app.Pointer.Up();

        Assert.Equal([0, 1, 2, 3], first);
        Assert.Equal([0, 1, 2], second);
    }

    /// <summary>
    /// The button goes on repeating while the pointer is outside it and the button is held, and a release outside stops it with no
    /// more run (Avalonia's RepeatButton).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); move to (400, 300); pump 300 ms and 100 ms; release there; pump 1 s.
    ///
    /// Expected:
    /// - 2 runs, and 2 after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_PointerOutside_GoesOnWhileHeld()
    {
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RepeatButton(Box().Width(100).Height(30), () => runs++, new RepeatButtonOptions { Delay = 300 * Ms, Interval = 100 * Ms })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pointer.Move(400, 300);
        app.Pump(300 * Ms);
        app.Pump(100 * Ms);
        int held = runs;
        app.Pointer.Up();
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Equal(2, held);
        Assert.Equal(2, runs);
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
    ///   repeated down of Enter. Down of Shift+Space.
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
        app.Pump(400 * Ms);
        _ = app.Keyboard.Up(Key.Space);
        seen.Add(runs);
        _ = app.Keyboard.Down(Key.Space);
        app.Pump(100 * Ms);
        _ = app.Keyboard.Up(Key.Space);
        seen.Add(runs);
        _ = app.Keyboard.Down(Key.Enter);
        _ = app.Keyboard.Down(Key.Enter, isRepeat: true);
        seen.Add(runs);
        bool shiftSpace = app.Keyboard.Down(Key.Space, KeyModifiers.Shift);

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
        app.Pump(TimeSpan.FromSeconds(1));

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
        app.Pump(300 * Ms);
        app.Tree.SetDisabled(button.Node, true);
        app.Pump(TimeSpan.FromSeconds(1));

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
        app.Pump(200 * Ms);
        app.Pointer.Up();
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Equal(0, runs);
    }

    /// <summary>
    /// While it waits for the delay and between the repeats, the button runs no frame: nothing is in the window's animations and no
    /// frame is asked for (design §13.1, "RepeatButton").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button whose run counts, with a delay of 300 ms and an interval of 100 ms.
    ///
    /// Steps:
    /// - Press at (50, 15); settle the frame of the press; read the animations and whether a frame is asked for; pump 350 ms; read
    ///   them again; release.
    ///
    /// Expected:
    /// - No animation and no frame asked for, before and after the first repeat.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatButton_Waiting_RunsNoFrame()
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
        seen.Add((app.Tree.Animations.Count, app.FramePending));
        app.Pump(350 * Ms);
        seen.Add((app.Tree.Animations.Count, app.FramePending));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal([(0, false), (0, false)], seen);
        Assert.Equal(1, runs);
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
            app.Pump(400 * Ms);
            Send(app, PointerInputKind.Up, 50, 15, type);
            app.Pump(TimeSpan.FromSeconds(1));
            seen.Add(runs);
        }

        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pump(300 * Ms);
        Send(app, PointerInputKind.CaptureLost, 50, 15, PointerType.Mouse);
        app.Pump(TimeSpan.FromSeconds(1));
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
            app.Pump(400 * Ms);
            _ = app.Keyboard.Up(Key.Space);
            _ = app.Keyboard.Down(Key.Enter);
        }

        Assert.True(app.Focus(button));
        _ = app.Keyboard.Down(Key.Space);
        app.Pump(200 * Ms);
        Assert.True(app.Focus(after));
        app.Pump(TimeSpan.FromSeconds(1));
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
    /// A button whose scope is disposed while it is held runs no more: its timer is gone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A repeat button (delay 300 ms, interval 100 ms) whose run counts, shown while a signal is true.
    ///
    /// Steps:
    /// - Press at (50, 15); pump 300 ms; write false to the signal; settle; pump 1 s; release.
    ///
    /// Expected:
    /// - 1 run, and 1 at the end; no timer due.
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
        app.Pump(300 * Ms);
        shown.Set(false);
        _ = app.PumpAndSettle();
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(1, runs);
        Assert.Null(app.Time.UntilNextTimer());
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
}
