using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The dial (row B2a, design §13.1, "The selection group", "Dial") in a headless window: the three inputs, the seam with and without
// Wrap, the angles, the keys, the end of a change, what assistive technology reads and sets, a drag its disabling ends, the checks of
// the options, and the allocations of a drag and of the keys. The face is a 100 × 100 box at (0, 0), centered at (50, 50); with the
// default angles of -140 to 140 degrees and the range 0 to 100, the angle a (from the top, clockwise) gives (a + 140) / 2.8.
public sealed class DialTests
{
    /// <summary>
    /// A circular press moves the value to the angle of the point, a drag follows it, and the release ends the change once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 0 with the step 1.
    ///
    /// Steps:
    /// - Press at (50, 0), read the value and the focus; move to (100, 50), read it; release.
    ///
    /// Expected:
    /// - 50 (the top), focused; 82 (90 degrees); one end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Circular_PressMovesToTheAngle_AndDragsOn()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1 });

        scene.App.Pointer.Move(50, 0);
        scene.App.Pointer.Down();
        (double, bool) pressed = (value.Peek(), scene.App.Tree.MainWindow.Focus.Focused == scene.Dial.Node);
        scene.App.Pointer.Move(100, 50);
        double moved = value.Peek();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((50.0, true), pressed);
        Assert.Equal(82.0, moved);
        Assert.Equal(1, scene.Ends);
    }

    /// <summary>
    /// Without Wrap, a drag past the end angle stays at the end, and a jump across the seam does not cross it; with Wrap, it crosses
    /// to the other end (Qt Quick's Dial).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 82 (90 degrees) with the step 1; one with Wrap.
    ///
    /// Steps:
    /// - Press at (99, 50), move to (15, 85) (225 degrees, past the end), read the value; release.
    ///
    /// Expected:
    /// - 100; with Wrap, 2 (-135 degrees).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Seam_StopsAtTheEnd_UnlessItWraps()
    {
        List<double> seen = [];
        foreach (bool wrap in new[] { false, true })
        {
            var value = Signal.Create(82.0);
            await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1, Wrap = wrap });

            scene.App.Pointer.Move(99, 50);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(15, 85);
            seen.Add(value.Peek());
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal([100, 2], seen);
    }

    /// <summary>
    /// Without Wrap, a press more than half of an arc of 180 degrees or more away from the value does not move it, also where the
    /// angle nearest the value's lies in the arc (Qt Quick's isLargeChange); with Wrap, it moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 0 (-140 degrees) with the step 1; one with Wrap.
    ///
    /// Steps:
    /// - Press at (70, 15) (about 30 degrees, 0.61 of the arc away; -330 degrees is farther from -140), read the value; release.
    ///
    /// Expected:
    /// - 0 and no end of a change; with Wrap, 61 and one end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Circular_PressAcrossTheSeam_DoesNotJump()
    {
        List<(double, int)> seen = [];
        foreach (bool wrap in new[] { false, true })
        {
            var value = Signal.Create(0.0);
            await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1, Wrap = wrap });

            scene.App.Pointer.Move(70, 15);
            scene.App.Pointer.Down();
            double pressed = value.Peek();
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            seen.Add((pressed, scene.Ends));
        }

        Assert.Equal([(0.0, 0), (61.0, 1)], seen);
    }

    /// <summary>
    /// The start and the end angle set where the range lies on the circle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 50 from -90 to 90 degrees with the step 1.
    ///
    /// Steps:
    /// - Click at (99, 50) (90 degrees), read; click at (80, 20) (45 degrees), read.
    ///
    /// Expected:
    /// - 100; 75.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Angles_PlaceTheRange()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(
            value,
            new DialOptions
            {
                Step = 1,
                StartAngle = -90,
                EndAngle = 90,
            }
        );

        scene.App.Pointer.Click(99, 50);
        double right = value.Peek();
        scene.App.Pointer.Click(80, 20);

        Assert.Equal((100.0, 75.0), (right, value.Peek()));
    }

    /// <summary>
    /// A horizontal drag moves the value by how far the pointer moves, twice the width for the whole range, and a press alone does not
    /// move it; a vertical one does the same up and down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A horizontal dial at 50 with the step 1; a vertical one at 50.
    ///
    /// Steps:
    /// - Horizontal: press at (50, 50), read; move to (100, 50), read; move to (0, 50), read; release. Vertical: press at (50, 50),
    ///   move to (50, 10), read; release.
    ///
    /// Expected:
    /// - 50, 75, 25; 70.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Linear_MovesByTheDistance()
    {
        var value = Signal.Create(50.0);
        List<double> seen = [];
        await using (Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1, InputMode = DialInputMode.Horizontal }))
        {
            scene.App.Pointer.Move(50, 50);
            scene.App.Pointer.Down();
            seen.Add(value.Peek());
            scene.App.Pointer.Move(100, 50);
            seen.Add(value.Peek());
            scene.App.Pointer.Move(0, 50);
            seen.Add(value.Peek());
            scene.App.Pointer.Up();
        }

        var upright = Signal.Create(50.0);
        await using (Scene scene = await Scene.StartAsync(upright, new DialOptions { Step = 1, InputMode = DialInputMode.Vertical }))
        {
            scene.App.Pointer.Move(50, 50);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(50, 10);
            seen.Add(upright.Peek());
            scene.App.Pointer.Up();
        }

        Assert.Equal([50, 75, 25, 70], seen);
    }

    /// <summary>
    /// The keys move the value as a slider's and stop at the ends, also with Wrap; each that moves the value ends a change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused dial at 50 with the step 1 and Wrap.
    ///
    /// Steps:
    /// - Right, Up, Left, Down, Page Up, Page Down, End, Right, Home, Left. Read the value after each, then the ends.
    ///
    /// Expected:
    /// - 51, 52, 51, 50, 60, 50, 100, 100, 0, 0; eight ends of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheValue_AndStopAtTheEnds()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1, Wrap = true });
        _ = scene.App.Focus(scene.Dial);
        List<double> seen = [];

        foreach (Key key in new[] { Key.Right, Key.Up, Key.Left, Key.Down, Key.PageUp, Key.PageDown, Key.End, Key.Right, Key.Home, Key.Left })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            seen.Add(value.Peek());
        }

        Assert.Equal([51, 52, 51, 50, 60, 50, 100, 100, 0, 0], seen);
        Assert.Equal(8, scene.Ends);
    }

    /// <summary>
    /// Assistive technology reads a slider with no orientation, its range, its steps, and the value text; a number it sets goes to
    /// the step and ends the change. A value the app writes outside the range is shown at its end and kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 40 with the step 5 and a value text, named "Gain".
    ///
    /// Steps:
    /// - Read the node; set 33.4; write 150 and read the node and the signal.
    ///
    /// Expected:
    /// - Slider, "Gain", "40 dB", the range (0, 100, 40, 5, 50), no orientation, focusable; 35 and one end of a change; the range's
    ///   value 100, the signal 150.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsASlider_AndSetsToTheStep()
    {
        var value = Signal.Create(40.0);
        await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 5, ValueText = v => $"{v} dB" }, "Gain");
        AccessibilityTree tree = scene.App.AccessibilityTree();
        _ = scene.App.PumpAndSettle();

        AccessibilityNodeInfo read = scene.App.AccessibilityOf(scene.Dial);
        tree.SetRangeValue(tree.Find(scene.Dial.Node)!, 33.4);
        double set = value.Peek();
        value.Set(150);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo outside = scene.App.AccessibilityOf(scene.Dial);

        Assert.Equal(
            (SemanticsRole.Slider, "Gain", "40 dB", new SemanticsRange(0, 100, 40, 5, 50), SemanticsOrientation.None, true),
            (read.Role, read.Name, read.Value, read.Range, read.Orientation, read.IsFocusable)
        );
        Assert.Equal((35.0, 1), (set, scene.Ends));
        Assert.Equal((100.0, 150.0), (outside.Range!.Value.Value, value.Peek()));
    }

    /// <summary>
    /// With no value text from the app, the dial's value text is its number, so that a screen reader reads the number and not its
    /// share of the range (issue #1043, item 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial of 0 to 360 at 25 with no value text.
    ///
    /// Steps:
    /// - Read the node.
    ///
    /// Expected:
    /// - The value text "25" and the range's value 25.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_WithNoValueText_ReadsTheNumber()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create(25.0), new DialOptions { Maximum = 360 }, "Angle");
        _ = scene.App.PumpAndSettle();

        AccessibilityNodeInfo read = scene.App.AccessibilityOf(scene.Dial);

        Assert.Equal(("25", 25.0), (read.Value, read.Range!.Value.Value));
    }

    /// <summary>
    /// A change of the window's locale writes the dial's value text again in the new locale, the value kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app supporting English and German (CLDR en, de), the OS's language English: a dial of 0 to 2,000 at 1,234.5
    ///   with no value text.
    ///
    /// Steps:
    /// - Read the node; make the OS's language German and settle; read it again.
    ///
    /// Expected:
    /// - "1,234.5", then "1.234,5"; the range's value 1,234.5 both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_LocaleChange_WritesTheValueTextAgain()
    {
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(1234.5),
            new DialOptions { Maximum = 2000 },
            "Angle",
            headless: new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.De], SystemLocales = ["en"] }
        );
        AccessibilityNodeInfo first = scene.App.AccessibilityOf(scene.Dial);
        scene.App.SetSystemLocales(["de"]);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo again = scene.App.AccessibilityOf(scene.Dial);

        Assert.Equal(("1,234.5", 1234.5), (first.Value, first.Range!.Value.Value));
        Assert.Equal(("1.234,5", 1234.5), (again.Value, again.Range!.Value.Value));
    }

    /// <summary>
    /// A drag ends when the dial is disabled, with the end of the change, and gives the pointer's capture back, as a release does; the
    /// moves after it do not move the value; the window's capture of the mouse still ends at the release (design §7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 0 with the step 1, whose disabled state a signal sets.
    ///
    /// Steps:
    /// - Press at (50, 0); read whether the pointer is captured. Disable the dial; read the capture.
    /// - Move to (100, 50) and release; read the value, the ends, and whether the window holds the capture.
    ///
    /// Expected:
    /// - A capture during the drag and none after the dial is disabled.
    /// - 50; one end of a change; the window holds no capture.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_EndsTheDrag()
    {
        var value = Signal.Create(0.0);
        var disabled = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1 }, disabled: disabled);

        scene.App.Pointer.Move(50, 0);
        scene.App.Pointer.Down();
        bool captured = !scene.App.Input.Capture.IsNone;
        disabled.Set(true);
        _ = scene.App.PumpAndSettle();
        bool capturedAfter = !scene.App.Input.Capture.IsNone;
        scene.App.Pointer.Move(100, 50);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false), (captured, capturedAfter));
        Assert.Equal((50.0, 1, false), (value.Peek(), scene.Ends, scene.App.Platform.Captured));
    }

    /// <summary>
    /// The options are checked when set, and the range and the signal when the dial is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set NaN, infinite, and negative values to the fields; make a dial whose Minimum is above its Maximum, and one of a null
    ///   signal.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException naming each field; ArgumentException naming the options; ArgumentNullException naming the value.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_AreChecked()
    {
        List<string?> names =
        [
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialOptions { Minimum = double.NaN }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialOptions { Maximum = double.PositiveInfinity }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialOptions { Step = -1 }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialOptions { LargeStep = double.NaN }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialOptions { StartAngle = double.NegativeInfinity }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialOptions { EndAngle = double.NaN }).ParamName,
        ];
        Exception? reversed = null;
        Exception? noValue = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            reversed = Record.Exception(() => Dial(Signal.Create(0.0), new DialOptions { Minimum = 10, Maximum = 0 }));
            noValue = Record.Exception(() => Dial(null!));
            return Box();
        });

        Assert.Equal(["Minimum", "Maximum", "Step", "LargeStep", "StartAngle", "EndAngle"], names);
        Assert.Equal("options", Assert.IsType<ArgumentException>(reversed).ParamName);
        Assert.Equal("value", Assert.IsType<ArgumentNullException>(noValue).ParamName);
    }

    /// <summary>
    /// A drag and the keys of a dial in its steady state allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 0 with the step 1, whose face reads the value in its draw function; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press at the top or at 45 degrees in turn and move 10 px on; then 1,000 times press Right or Left in turn.
    ///   Settle after each. Count the moves and the keys that changed the value.
    ///
    /// Expected:
    /// - No allocation; each move and each key changed the value.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragAndKeys_AllocateNothing()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value, new DialOptions { Step = 1 });
        HeadlessApp app = scene.App;
        int changed = 0;

        void Press(int i)
        {
            app.Pointer.Up();
            _ = app.PumpAndSettle();
            app.Pointer.Move((i & 1) == 0 ? 50 : 85, (i & 1) == 0 ? 0 : 15);
            app.Pointer.Down();
            _ = app.PumpAndSettle();
        }

        void Move(int i)
        {
            double before = value.Peek();
            app.Pointer.Move((i & 1) == 0 ? 60 : 95, (i & 1) == 0 ? 2 : 25);
            _ = app.PumpAndSettle();
            changed += value.Peek() != before ? 1 : 0;
        }

        void Key(int i)
        {
            double before = value.Peek();
            _ = app.Keyboard.Press((i & 1) == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);
            _ = app.PumpAndSettle();
            changed += value.Peek() != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Press(i);
            Move(i);
        }

        changed = 0;
        int moves = PerformanceAssert.DoesNotAllocate(1_000, Press, Move);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        Assert.Equal(moves, changed);

        _ = app.Focus(scene.Dial);
        for (int i = 0; i < 200; i++)
        {
            Key(i);
        }

        changed = 0;
        int keys = PerformanceAssert.DoesNotAllocate(1_000, Key);
        Assert.Equal(keys, changed);
    }

    /// <summary>
    /// A dial that turns counter-clockwise (its end angle below its start angle) is the mirror image of the clockwise one, with Wrap
    /// and without, also in the gap between the two ends (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial from -140 to 140 degrees and one from 140 to -140, each at 50, each with and without Wrap.
    ///
    /// Steps:
    /// - Write 50 and click at 24 points around the center, 15 degrees apart from 7 degrees; on the second dial, at each point's
    ///   mirror image across the vertical. Read the values.
    ///
    /// Expected:
    /// - The same values on both, and with Wrap both ends among them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CounterClockwise_MirrorsTheClockwiseDial()
    {
        foreach (bool wrap in new[] { false, true })
        {
            List<double>[] seen =
            [
                [],
                [],
            ];
            for (int side = 0; side < 2; side++)
            {
                int mirror = side == 0 ? 1 : -1;
                var value = Signal.Create(50.0);
                await using Scene scene = await Scene.StartAsync(
                    value,
                    new DialOptions
                    {
                        Step = 1,
                        Wrap = wrap,
                        StartAngle = -140 * mirror,
                        EndAngle = 140 * mirror,
                    }
                );
                for (int degrees = 7; degrees < 360; degrees += 15)
                {
                    value.Set(50);
                    double angle = degrees * Math.PI / 180;
                    scene.App.Pointer.Click(50 + (mirror * (int)Math.Round(40 * Math.Sin(angle))), 50 - (int)Math.Round(40 * Math.Cos(angle)));
                    _ = scene.App.PumpAndSettle();
                    seen[side].Add(value.Peek());
                }
            }

            Assert.Equal(seen[0], seen[1]);
            Assert.Equal((0.0, 100.0), (seen[0].Min(), seen[0].Max()));
        }
    }

    /// <summary>
    /// A range whose ends are farther apart than a double can hold works as any other (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 0 from -1e308 to 1e308; the same with a horizontal drag.
    ///
    /// Steps:
    /// - Click at the top, at 90 degrees, and past the end; press Left at 0. On the horizontal one, drag from x 50 to x 100.
    ///
    /// Expected:
    /// - 0; 6.42857e307 (90 / 140 of the way to the end); 1e308; -2e306. On the horizontal one, 5e307.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeWiderThanADouble_StaysFinite()
    {
        List<double> seen = [];
        var value = Signal.Create(0.0);
        await using (Scene scene = await Scene.StartAsync(value, new DialOptions { Minimum = -1e308, Maximum = 1e308 }))
        {
            foreach ((int x, int y) in new[] { (50, 10), (90, 50), (55, 95) })
            {
                scene.App.Pointer.Click(x, y);
                _ = scene.App.PumpAndSettle();
                seen.Add(value.Peek() / 1e308);
            }

            value.Set(0);
            _ = scene.App.Keyboard.Press(Key.Left);
            _ = scene.App.PumpAndSettle();
            seen.Add(value.Peek() / 1e308);
        }

        value.Set(0);
        await using (
            Scene scene = await Scene.StartAsync(
                value,
                new DialOptions
                {
                    Minimum = -1e308,
                    Maximum = 1e308,
                    InputMode = DialInputMode.Horizontal,
                }
            )
        )
        {
            scene.App.Pointer.Move(50, 50);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(100, 50);
            seen.Add(value.Peek() / 1e308);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        double[] expected = [0, 0.642857, 1, -0.02, 0.5];
        Assert.Equal(expected, seen.ConvertAll(v => Math.Round(v, 6)));
    }

    /// <summary>
    /// A step of which ten are above the largest double gives a finite large step, and Page Up goes to the end of the range
    /// (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dial at 0 from -1e308 to 1e308 with the step 5e307 and no large step.
    ///
    /// Steps:
    /// - Read the accessibility range; press Page Up.
    ///
    /// Expected:
    /// - The large step is the largest double; the value is 1e308.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HugeStep_HasAFiniteLargeStep()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(
            value,
            new DialOptions
            {
                Minimum = -1e308,
                Maximum = 1e308,
                Step = 5e307,
            }
        );

        SemanticsRange read = scene.App.AccessibilityOf(scene.Dial).Range!.Value;
        _ = scene.App.Focus(scene.Dial);
        _ = scene.App.Keyboard.Press(Key.PageUp);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((5e307, double.MaxValue, 1e308), (read.Step, read.LargeStep, value.Peek()));
    }

    // A dial whose face is a 100 × 100 box at (0, 0) that reads the value in its draw function, with a count of its ends of a change.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _ends;

        private Scene(HeadlessApp app, Element dial, StrongBox<int> ends) => (App, Dial, _ends) = (app, dial, ends);

        public HeadlessApp App { get; }

        public Element Dial { get; }

        public int Ends => _ends.Value;

        public static async Task<Scene> StartAsync(
            Signal<double> value,
            DialOptions? options = null,
            string? name = null,
            Signal<bool>? disabled = null,
            HeadlessOptions? headless = null
        )
        {
            Element dial = default;
            var ends = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    DialOptions made = (options ?? new DialOptions()) with
                    {
                        ChangeEnd = () => ends.Value++,
                        Face = () => Box().Width(100).Height(100).Draw((context, bounds) => _ = value.Get()),
                    };
                    dial = Primitive.Dial(value, made);
                    if (name is not null)
                    {
                        _ = dial.Accessible(new AccessibilityInfo { Name = name });
                    }

                    if (disabled is not null)
                    {
                        _ = dial.Disabled(disabled);
                    }

                    return Column(Row(dial));
                },
                headless
            );
            _ = app.PumpAndSettle();
            return new Scene(app, dial, ends);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
