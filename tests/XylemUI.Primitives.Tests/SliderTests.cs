using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The slider of one value (row B2a, design §13.1, "The selection group", "Slider") in a headless window: the press on the track and
// on the thumb, the end of a change, the keys, a value outside the range, the checks of the options, a drag that the slider's
// disabling or a lost capture ends, the wheel and a touch's drag in a scroll container, what assistive technology reads and sets,
// the value tip, and the allocations of a drag and of the keys. The track is 200 × 20 at (0, 0), the thumb 20 × 20, so that the thumb
// moves over 180 px: value v of 0 to 100 puts its center at 10 + 1.8 v.
public sealed class SliderTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// A press on the track moves the value where the thumb's center would be, to the step, focuses the thumb, and drags on; the
    /// release ends the change once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 with the step 1, which counts its ends of a change.
    ///
    /// Steps:
    /// - Press the track at x 100, read the value; move to x 136, read it; release.
    ///
    /// Expected:
    /// - 50, then 70; the thumb has the focus; one end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TrackPress_MovesTheValueThere_AndDragsOn()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Step = 1 });

        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Down();
        double pressed = value.Peek();
        scene.App.Pointer.Move(136, 10);
        double moved = value.Peek();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((50.0, 70.0), (pressed, moved));
        Assert.Equal(scene.Thumb.Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(1, scene.Ends);
    }

    /// <summary>
    /// A press on the thumb does not move the value, and the drag keeps the distance between the point pressed and the thumb's center.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with the step 1: the thumb spans x 90 to 110.
    ///
    /// Steps:
    /// - Press at x 95 (5 left of the center), read the value; move to x 125; release.
    ///
    /// Expected:
    /// - 50; then 67 (the center at 130); one end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThumbPress_KeepsWhereItIsHeld()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Step = 1 });

        scene.App.Pointer.Move(95, 10);
        scene.App.Pointer.Down();
        double pressed = value.Peek();
        scene.App.Pointer.Move(125, 10);
        double moved = value.Peek();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((50.0, 67.0), (pressed, moved));
        Assert.Equal(1, scene.Ends);
    }

    /// <summary>
    /// A press and a release that leave the value as it was end no change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50.
    ///
    /// Steps:
    /// - Click the thumb; press it, move to x 150 and read the value, move back to x 100, release.
    ///
    /// Expected:
    /// - The value 78 away, then 50; no end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_ThatChangesNothing_EndsNoChange()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Click(100, 10);
        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(150, 10);
        double away = value.Peek();
        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((78.0, 50.0), (Math.Round(away), value.Peek()));
        Assert.Equal(0, scene.Ends);
    }

    /// <summary>
    /// The thumb is moved by a transform, and a change of the value runs no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0, settled; a hook that counts the layouts.
    ///
    /// Steps:
    /// - Write 50, settle; read the thumb's box in the window and the layouts.
    ///
    /// Expected:
    /// - The thumb at x 90; no layout ran.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueChange_MovesTheThumbByATransform_AndRunsNoLayout()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value);
        int layouts = 0;
        scene.App.Tree.LayoutRunHook = _ => layouts++;

        value.Set(50);
        _ = scene.App.PumpAndSettle();
        scene.App.Tree.LayoutRunHook = null;

        Assert.Equal(90, scene.App.Frames.WindowBox(scene.Thumb.Node).X);
        Assert.Equal(0, layouts);
    }

    /// <summary>
    /// A slider that the layout makes wider places its thumb again from the new box in the same frame, before it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with a 200 px track, settled.
    ///
    /// Steps:
    /// - Make the track 400 wide; run one frame; read the thumb's box; settle.
    ///
    /// Expected:
    /// - The thumb at x 190 (half of 380) after the one frame, and no frame left to run: the frame drew the thumb there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Resize_PlacesTheThumbAgain()
    {
        var value = Signal.Create(50.0);
        Element track = default;
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                Slider(
                    value,
                    new SliderOptions { Track = () => track = Box().Width(200).Height(20), Thumb = _ => thumb = Box().Width(20).Height(20) }
                )
            )
        );
        _ = app.PumpAndSettle();

        app.Tree.SetStyle(track.Node, app.Tree.Nodes.GetRef(track.Node).Layout.Style with { Width = Length.Px(400) });
        app.Pump(TimeSpan.Zero);
        float x = app.Frames.WindowBox(thumb.Node).X;
        int left = app.PumpAndSettle();

        Assert.Equal((190f, 0), (x, left));
    }

    /// <summary>
    /// A value the app writes outside the range is shown at the end of the range and kept; the user's change writes a value in the
    /// range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider of 0 to 100 at 150.
    ///
    /// Steps:
    /// - Read the thumb's x, the value assistive technology reads, and the signal; press Left on the focused thumb.
    ///
    /// Expected:
    /// - x 180, 100, and 150; then 99.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueOutsideTheRange_IsShownAtTheEnd_AndKept()
    {
        var value = Signal.Create(150.0);
        await using Scene scene = await Scene.StartAsync(value);

        float x = scene.App.Frames.WindowBox(scene.Thumb.Node).X;
        double read = scene.App.AccessibilityOf(scene.Thumb).Range!.Value.Value;
        double kept = value.Peek();
        _ = scene.App.Focus(scene.Thumb);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((180f, 100.0, 150.0), (x, read, kept));
        Assert.Equal(99.0, value.Peek());
    }

    /// <summary>
    /// The arrows move the value by the step whatever the orientation, Page Up and Page Down by ten steps, Home and End to the ends;
    /// each key that moves the value ends a change, and one at an end that does not move it ends none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with the step 5, its thumb focused.
    ///
    /// Steps:
    /// - Right, Up, Left, Down, Page Up, Page Down, Home, End, End. Read the value after each.
    ///
    /// Expected:
    /// - 55, 60, 55, 50, 100, 50, 0, 100, 100; eight ends of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveByTheStep_ThePage_AndToTheEnds()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Step = 5 });
        _ = scene.App.Focus(scene.Thumb);

        List<double> seen = [];
        foreach (Key key in new[] { Key.Right, Key.Up, Key.Left, Key.Down, Key.PageUp, Key.PageDown, Key.Home, Key.End, Key.End })
        {
            _ = scene.App.Keyboard.Press(key);
            seen.Add(value.Peek());
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal([55, 60, 55, 50, 100, 50, 0, 100, 100], seen);
        Assert.Equal(8, scene.Ends);
    }

    /// <summary>
    /// A slider that takes any value moves by a hundredth of the range at an arrow and a tenth at a page; a reversed one turns the
    /// arrows round.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider of 0 to 200 at 100 with no step; another, reversed, with the step 1.
    ///
    /// Steps:
    /// - On the first, Right and Page Up; on the second, Right and Page Up.
    ///
    /// Expected:
    /// - 102 and 122; 99 and 109.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OfNoStep_AndOfAReversedSlider()
    {
        var any = Signal.Create(100.0);
        await using (Scene scene = await Scene.StartAsync(any, new SliderOptions { Maximum = 200 }))
        {
            _ = scene.App.Focus(scene.Thumb);
            _ = scene.App.Keyboard.Press(Key.Right);
            double right = any.Peek();
            _ = scene.App.Keyboard.Press(Key.PageUp);
            _ = scene.App.PumpAndSettle();
            Assert.Equal((102.0, 122.0), (right, any.Peek()));
        }

        var reversed = Signal.Create(100.0);
        await using (
            Scene scene = await Scene.StartAsync(
                reversed,
                new SliderOptions
                {
                    Maximum = 200,
                    Step = 1,
                    IsDirectionReversed = true,
                }
            )
        )
        {
            _ = scene.App.Focus(scene.Thumb);
            _ = scene.App.Keyboard.Press(Key.Right);
            double right = reversed.Peek();
            _ = scene.App.Keyboard.Press(Key.PageUp);
            _ = scene.App.PumpAndSettle();
            Assert.Equal((99.0, 109.0), (right, reversed.Peek()));
        }
    }

    /// <summary>
    /// A vertical slider grows up: a press near the top is near the maximum, and its thumb is centered across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical slider at 0 with the step 1: a 20 × 200 track and a 10 × 20 thumb.
    ///
    /// Steps:
    /// - Click at y 10; read the value and the thumb's box.
    ///
    /// Expected:
    /// - 100, the thumb at (5, 0).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Vertical_GrowsUp()
    {
        var value = Signal.Create(0.0);
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                Slider(
                    value,
                    new SliderOptions
                    {
                        Step = 1,
                        Orientation = SemanticsOrientation.Vertical,
                        Track = () => Box().Width(20).Height(200),
                        Thumb = _ => thumb = Box().Width(10).Height(20),
                    }
                )
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(10, 10);
        _ = app.PumpAndSettle();
        Rect box = app.Frames.WindowBox(thumb.Node);

        Assert.Equal(100.0, value.Peek());
        Assert.Equal((5f, 0f), (box.X, box.Y));
    }

    /// <summary>
    /// The options refuse a range or a step that is not a number, a negative step, and no orientation; the slider refuses a minimum
    /// above the maximum, and takes the two equal as a slider that does not move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set each bad value; make a slider of 10 to 5, and one of 5 to 5 at 7 and press Right on it.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for each; ArgumentException; the value 5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_AreChecked()
    {
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { Minimum = bad });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { Maximum = bad });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { Step = bad });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { LargeStep = bad });
        }

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { Step = -1 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { LargeStep = -1 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { Orientation = SemanticsOrientation.None });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SliderOptions { Orientation = (SemanticsOrientation)7 });

        Exception? thrown = null;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                thrown = Record.Exception(() => Slider(Signal.Create(0.0), new SliderOptions { Minimum = 10, Maximum = 5 }));
                return Box();
            })
        )
        {
            _ = Assert.IsType<ArgumentException>(thrown);
        }

        var value = Signal.Create(7.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Minimum = 5, Maximum = 5 });
        _ = scene.App.Focus(scene.Thumb);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(5.0, value.Peek());
    }

    /// <summary>
    /// A slider disabled during a drag ends the drag and the change and gives the pointer's capture back, as a release does; the moves
    /// after it change nothing; the window's capture of the mouse still ends at the release (design §7); a disabled slider takes no
    /// press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 with the step 1.
    ///
    /// Steps:
    /// - Press the track at x 100; read whether the pointer is captured. Disable the slider; read the capture.
    /// - Move to x 190; release; read whether the window holds the capture; press at x 190.
    ///
    /// Expected:
    /// - A capture during the drag and none after the slider is disabled.
    /// - The value 50 throughout, one end of a change; the window holds no capture after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_DuringADrag_EndsIt()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Step = 1 });

        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Down();
        bool captured = !scene.App.Input.Capture.IsNone;
        scene.App.Tree.SetDisabled(scene.Slider.Node, true);
        int ends = scene.Ends;
        bool capturedAfter = !scene.App.Input.Capture.IsNone;
        scene.App.Pointer.Move(190, 10);
        scene.App.Pointer.Up();
        bool windowCaptured = scene.App.Platform.Captured;
        scene.App.Pointer.Click(190, 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(50.0, value.Peek());
        Assert.Equal((1, 1), (ends, scene.Ends));
        Assert.Equal((true, false), (captured, capturedAfter));
        Assert.False(windowCaptured);
    }

    /// <summary>
    /// A capture the window loses (the OS's capture lost, as at a deactivation) ends the drag as a release does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 with the step 1.
    ///
    /// Steps:
    /// - Press the track at x 100; lose the capture; move to x 190 with the button held; release.
    ///
    /// Expected:
    /// - The value 50; one end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LostCapture_EndsTheDrag()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Step = 1 });

        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Down();
        Send(scene.App, PointerInputKind.CaptureLost, 100, 10, PointerType.Mouse);
        int ends = scene.Ends;
        scene.App.Pointer.Move(190, 10);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(50.0, value.Peek());
        Assert.Equal((1, 1), (ends, scene.Ends));
    }

    /// <summary>
    /// The wheel over a slider scrolls the scroll container around it, and leaves the value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 px tall scroll container with a slider at 50 and a 500 px box below it.
    ///
    /// Steps:
    /// - Turn the wheel down over the slider.
    ///
    /// Expected:
    /// - The value 50; the container scrolled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wheel_GoesOnToTheScrollContainer()
    {
        var value = Signal.Create(50.0);
        var scroll = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(Column(Row(Slider(value, Options(null))), Box().Height(500)), scroll).Height(100)
        );
        _ = app.PumpAndSettle();

        Send(app, PointerInputKind.Wheel, 50, 10, PointerType.Mouse);
        _ = app.PumpAndSettle();

        Assert.Equal(50.0, value.Peek());
        Assert.True(scroll.OffsetValue.Y > 0);
    }

    /// <summary>
    /// A touch that drags a slider in a scroll container past the touch slop moves the slider, not the container.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 px tall scroll container with a 50 px box, a slider at 0 with the step 1, and a 500 px box below it.
    ///
    /// Steps:
    /// - Touch the track at (100, 60), move up past the slop to (118, 30) and to (136, 10), lift.
    ///
    /// Expected:
    /// - The value 70; the container did not scroll.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TouchDrag_InAScrollContainer_MovesTheSlider()
    {
        var value = Signal.Create(0.0);
        var scroll = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(Column(Box().Height(50), Row(Slider(value, Options(new SliderOptions { Step = 1 }))), Box().Height(500)), scroll).Height(100)
        );
        _ = app.PumpAndSettle();

        Send(app, PointerInputKind.Down, 100, 60, PointerType.Touch);
        Send(app, PointerInputKind.Move, 118, 30, PointerType.Touch);
        Send(app, PointerInputKind.Move, 136, 10, PointerType.Touch);
        Send(app, PointerInputKind.Up, 136, 10, PointerType.Touch);
        _ = app.PumpAndSettle();

        Assert.Equal(70.0, value.Peek());
        Assert.Equal(Vector2.Zero, scroll.OffsetValue);
    }

    /// <summary>
    /// The thumb is a slider to assistive technology: its range, value, steps (the step and the large step it moves by), orientation,
    /// the value's text, and the name the app gives the slider.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider of 0 to 100 at 40 with the step 5, a text of the value with a percent sign, named "Volume" by the app; a vertical
    ///   one with no step.
    ///
    /// Steps:
    /// - Read each thumb's node; write 60 to the first and read it again.
    ///
    /// Expected:
    /// - Slider, "Volume", "40%", the range (0, 100, 40, 5, 50), horizontal; then "60%" and 60. The vertical one: steps 1 and 10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_OfTheThumb()
    {
        var value = Signal.Create(40.0);
        Element thumb = default;
        Element upright = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Slider(
                        value,
                        new SliderOptions
                        {
                            Step = 5,
                            ValueText = v => $"{v}%",
                            Track = () => Box().Width(200).Height(20),
                            Thumb = _ => thumb = Box().Width(20).Height(20),
                        }
                    )
                    .Accessible(new AccessibilityInfo { Name = "Volume" }),
                Slider(
                    Signal.Create(0.0),
                    new SliderOptions
                    {
                        Orientation = SemanticsOrientation.Vertical,
                        Track = () => Box().Width(20).Height(100),
                        Thumb = _ => upright = Box().Width(20).Height(20),
                    }
                )
            )
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo read = app.AccessibilityOf(thumb);
        value.Set(60);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo again = app.AccessibilityOf(thumb);
        AccessibilityNodeInfo vertical = app.AccessibilityOf(upright);

        Assert.Equal(
            (SemanticsRole.Slider, "Volume", "40%", new SemanticsRange(0, 100, 40, 5, 50), SemanticsOrientation.Horizontal, true),
            (read.Role, read.Name, read.Value, read.Range, read.Orientation, read.IsFocusable)
        );
        Assert.Equal(("60%", 60.0), (again.Value, again.Range!.Value.Value));
        Assert.Equal((SemanticsOrientation.Vertical, 1.0, 10.0), (vertical.Orientation, vertical.Range!.Value.Step, vertical.Range!.Value.LargeStep));
    }

    /// <summary>
    /// With no value text from the app, a thumb's value text is its number in the window's locale, and changes with the value
    /// (issue #1043, item 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app in German (CLDR de): a slider of 0 to 2,000 at 1,234.5 with no step and no value text.
    ///
    /// Steps:
    /// - Read the thumb's node; write 7 and read it again.
    ///
    /// Expected:
    /// - "1.234,5" (German's grouping and decimal signs), then "7".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_WithNoValueText_ReadsTheNumberInTheLocale()
    {
        var value = Signal.Create(1234.5);
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Slider(
                    value,
                    new SliderOptions
                    {
                        Maximum = 2000,
                        Track = () => Box().Width(200).Height(20),
                        Thumb = _ => thumb = Box().Width(20).Height(20),
                    }
                ),
            new HeadlessOptions { SupportedLocales = [CldrLocales.De] }
        );
        _ = app.PumpAndSettle();

        string? first = app.AccessibilityOf(thumb).Value;
        value.Set(7);
        _ = app.PumpAndSettle();

        Assert.Equal(("1.234,5", "7"), (first, app.AccessibilityOf(thumb).Value));
    }

    /// <summary>
    /// A change of the window's locale writes a thumb's value text again in the new locale, the value kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app supporting English and German (CLDR en, de), the OS's language English: a slider of 0 to 2,000 at 1,234.5
    ///   with no step and no value text.
    ///
    /// Steps:
    /// - Read the thumb's node; make the OS's language German and settle; read it again.
    ///
    /// Expected:
    /// - "1,234.5", then "1.234,5".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_LocaleChange_WritesTheValueTextAgain()
    {
        var value = Signal.Create(1234.5);
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Slider(
                    value,
                    new SliderOptions
                    {
                        Maximum = 2000,
                        Track = () => Box().Width(200).Height(20),
                        Thumb = _ => thumb = Box().Width(20).Height(20),
                    }
                ),
            new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.De], SystemLocales = ["en"] }
        );
        _ = app.PumpAndSettle();

        string? first = app.AccessibilityOf(thumb).Value;
        app.SetSystemLocales(["de"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("1,234.5", "1.234,5"), (first, app.AccessibilityOf(thumb).Value));
    }

    /// <summary>
    /// A number assistive technology sets goes to the step and ends the change; Increment and Decrement move by the step.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with the step 5, the accessibility tree made.
    ///
    /// Steps:
    /// - Set 62, then 150; Increment at the end; Decrement.
    ///
    /// Expected:
    /// - 60, 100, 100, 95; three ends of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AssistiveTechnology_SetsTheValue_ToTheStep()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Step = 5 });
        AccessibilityTree tree = scene.App.AccessibilityTree();
        _ = scene.App.PumpAndSettle();
        AccessibilityNode node = tree.Find(scene.Thumb.Node)!;

        List<double> seen = [];
        tree.SetRangeValue(node, 62);
        seen.Add(value.Peek());
        tree.SetRangeValue(node, 150);
        seen.Add(value.Peek());
        tree.Increment(node);
        seen.Add(value.Peek());
        tree.Decrement(node);
        seen.Add(value.Peek());
        _ = scene.App.PumpAndSettle();

        Assert.Equal([60, 100, 100, 95], seen);
        Assert.Equal(3, scene.Ends);
    }

    /// <summary>
    /// The value tip shows while a press holds the thumb, 20 px over it for the mouse, and hides 500 ms after the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with a 30 × 16 value tip, 100 px down the window.
    ///
    /// Steps:
    /// - Press the thumb, read the tips and the tip's box; release; wait 499 ms, read; wait 1 ms more, read.
    ///
    /// Expected:
    /// - One tip, its bottom 20 px over the thumb's top and its center over the thumb's; one; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_ShowsDuringAPress_AndHides500MsAfter()
    {
        var value = Signal.Create(50.0);
        Element shown = default;
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { ValueTip = _ => shown = Box().Width(30).Height(16) }, top: 100);

        scene.App.Pointer.Move(100, 130);
        scene.App.Pointer.Move(100, 110);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        int pressed = scene.App.Popups.Count;
        Rect tip = scene.App.Frames.WindowBox(shown.Node);
        scene.App.Pointer.Up();
        scene.App.Pump(499 * Ms);
        int before = scene.App.Popups.Count;
        scene.App.Pump(Ms);
        int after = scene.App.Popups.Count;

        Assert.Equal((1, 1, 0), (pressed, before, after));
        Assert.Equal((85f, 64f), (tip.X, tip.Y));
    }

    /// <summary>
    /// A press that starts while the tip's last wait ends keeps the tip for its own wait: a timer's callback that waits for the
    /// window's thread does nothing to a wait that started after it (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with a 30 × 16 value tip, 100 px down the window, its thumb pressed and released.
    ///
    /// Steps:
    /// - The timer rings on another thread at 500 ms. Before the window's thread runs what it posted, press the thumb and release it.
    ///   Give the thread back, pump 499 ms, read the tips; pump 1 ms, read them.
    ///
    /// Expected:
    /// - One, then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_TimerPostedBeforeThePress_DoesNotHideIt()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { ValueTip = _ => Box().Width(30).Height(16) }, top: 100);
        scene.App.Pointer.Move(100, 110);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Up();

        RingOnAnotherThread(scene.App, 500 * Ms);
        Deliver(scene.App, PointerInputKind.Down, 100, 110);
        Deliver(scene.App, PointerInputKind.Up, 100, 110);
        await Task.Yield();
        scene.App.Pump(499 * Ms);
        int before = scene.App.Popups.Count;
        scene.App.Pump(Ms);

        Assert.Equal((1, 0), (before, scene.App.Popups.Count));
    }

    // A mouse's input as the system's message queue gives it: the window's loop handles every message there before the work posted to
    // its thread.
    private static void Deliver(HeadlessApp app, PointerInputKind kind, int x, int y) =>
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                kind == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Down ? 1 : 0,
                app.Time.Elapsed,
                PointerType.Mouse
            )
        );

    // Moves the clock as the system's timer does, on a thread that is not the window's: what is due posts itself to the window's
    // thread, and runs there when the test gives the thread back.
    private static void RingOnAnotherThread(HeadlessApp app, TimeSpan by)
    {
        SynchronizationContext? context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            app.Time.Advance(by);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    /// <summary>
    /// A key shows the value tip 12 px from the thumb until the thumb loses the focus; a touch shows it 44 px from it; a vertical
    /// slider shows it to the left of its thumb.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with a 30 × 16 value tip and the step 1, 100 px down the window, and a focusable box; a vertical slider of
    ///   200 px with the same tip, 100 px from the left.
    ///
    /// Steps:
    /// - Focus the thumb and press Right; wait 1 s, read the tip's box; focus the box, read the tips. Touch the thumb, read the tip's
    ///   box; lift. On the vertical slider, press Right on its focused thumb and read the tip's box.
    ///
    /// Expected:
    /// - The tip's top at y 72 (12 over the thumb's top); then none; the touch's top at y 40 (44 over); the vertical one's right edge
    ///   12 px left of the thumb.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_FromAKey_StaysUntilTheFocusLeaves_AtTheInputsDistance()
    {
        var value = Signal.Create(50.0);
        Element other = default;
        Element thumb = default;
        Element shown = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Column(
                    Box().Height(100),
                    Row(Slider(value, Options(new SliderOptions { Step = 1, ValueTip = _ => shown = Box().Width(30).Height(16) }, t => thumb = t))),
                    other = Box().Width(20).Height(20).Focusable()
                )
            )
        )
        {
            _ = app.PumpAndSettle();
            _ = app.Focus(thumb);
            _ = app.Keyboard.Press(Key.Right);
            app.Pump(1000 * Ms);
            Rect key = app.Frames.WindowBox(shown.Node);
            _ = app.Focus(other);
            _ = app.PumpAndSettle();
            int afterFocus = app.Popups.Count;
            Send(app, PointerInputKind.Down, 101, 110, PointerType.Touch);
            _ = app.PumpAndSettle();
            Rect touch = app.Frames.WindowBox(shown.Node);
            Send(app, PointerInputKind.Up, 101, 110, PointerType.Touch);
            _ = app.PumpAndSettle();

            Assert.Equal((72f, 0, 40f), (key.Y, afterFocus, touch.Y));
        }

        Element upright = default;
        Element sideways = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Row(
                        Slider(
                            Signal.Create(50.0),
                            new SliderOptions
                            {
                                Step = 1,
                                Orientation = SemanticsOrientation.Vertical,
                                ValueTip = _ => sideways = Box().Width(30).Height(16),
                                Track = () => Box().Width(20).Height(200),
                                Thumb = _ => upright = Box().Width(20).Height(20),
                            }
                        )
                    )
                    .Padding(100, 0)
            )
        )
        {
            _ = app.PumpAndSettle();
            _ = app.Focus(upright);
            _ = app.Keyboard.Press(Key.Right);
            _ = app.PumpAndSettle();
            Rect tip = app.Frames.WindowBox(sideways.Node);
            Rect at = app.Frames.WindowBox(upright.Node);

            Assert.Equal(at.X - 12, tip.X + tip.Width);
        }
    }

    /// <summary>
    /// The moves of a drag and the keys allocate nothing in steady state, with the value tip shown. Opening the tip makes its
    /// content, as a tooltip's does, so each press that opens it goes before the measured run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 with the step 1 and a value tip, 100 px down the window, warmed up.
    ///
    /// Steps:
    /// - 1,000 times, the press before each run not measured: release the last drag and wait out its tip, press the track at x 40
    ///   or x 130 in turn; the run moves 10 px on and settles. Then focus the thumb, press Right; 1,000 times press Right or Left in
    ///   turn and settle. Count the moves and the keys that changed the value, and the ends of a change.
    ///
    /// Expected:
    /// - No allocation; each move and each key changed the value; each drag and each key ended one change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragAndKeys_AllocateNothing()
    {
        var value = Signal.Create(0.0);
        Element thumb = default;
        var ends = new StrongBox<int>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Height(100),
                Row(
                    Slider(
                        value,
                        Options(
                            new SliderOptions
                            {
                                Step = 1,
                                ValueTip = _ => Box().Width(30).Height(16),
                                ChangeEnd = () => ends.Value++,
                            },
                            t => thumb = t
                        )
                    )
                )
            )
        );
        _ = app.PumpAndSettle();
        int changed = 0;

        // The press goes to 40 or 130 in turn, which moves the value each time; the measured move goes on 10 px.
        void Press(int i)
        {
            app.Pointer.Up();
            _ = app.PumpAndSettle();
            app.Pointer.Move((i & 1) == 0 ? 40 : 130, 110);
            app.Pointer.Down();
            _ = app.PumpAndSettle();
        }

        void Move(int i)
        {
            double before = value.Peek();
            app.Pointer.Move(((i & 1) == 0 ? 40 : 130) + 10, 110);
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

        app.Pointer.Up();
        _ = app.PumpAndSettle();
        (changed, ends.Value) = (0, 0);
        int moves = PerformanceAssert.DoesNotAllocate(1_000, Press, Move);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        Assert.Equal((moves, moves), (changed, ends.Value));

        _ = app.Focus(thumb);
        _ = app.Keyboard.Press(XylemUI.Key.Right);
        for (int i = 0; i < 200; i++)
        {
            Key(i);
        }

        (changed, ends.Value) = (0, 0);
        int keys = PerformanceAssert.DoesNotAllocate(1_000, Key);
        Assert.Equal((keys, keys), (changed, ends.Value));
    }

    // The options of a 200 × 20 track and a 20 × 20 thumb over the given ones.
    internal static SliderOptions Options(SliderOptions? options, Action<Element>? thumb = null) =>
        (options ?? new SliderOptions()) with
        {
            Track = () => Box().Width(200).Height(20),
            Thumb = _ =>
            {
                Element made = Box().Width(20).Height(20);
                thumb?.Invoke(made);
                return made;
            },
        };

    // An input of a kind and a pointer type the headless pointer does not send (a touch, a wheel), at a point.
    internal static void Send(HeadlessApp app, PointerInputKind kind, int x, int y, PointerType type)
    {
        // A touch and a pen hold the left button from their down to their up.
        bool held = type is PointerType.Touch or PointerType.Pen && kind is PointerInputKind.Down or PointerInputKind.Move;
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                held ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Down ? 1 : 0,
                app.Time.Elapsed,
                type,
                Delta: kind == PointerInputKind.Wheel ? new Vector2(0, 50) : default
            )
        );
        _ = app.DrainQueue();
    }

    // A slider in a row at (0, 0), settled, with a count of its ends of a change.
    /// <summary>
    /// A range whose ends are farther apart than a double can hold works as any other: the thumb, a press, the keys, the step, and
    /// what assistive technology reads are finite numbers (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 from -1e308 to 1e308, whose span is above the largest double; the same with the step 5e307.
    ///
    /// Steps:
    /// - Read the thumb's x; press the track at x 10, 55, 100, and 190 in turn and read each value; write 0 and press Right, then
    ///   Page Up; read the steps of the accessibility range. With the step, press at x 60 (0.28 of the track).
    ///
    /// Expected:
    /// - The thumb at x 90; -1e308, -5e307, 0, and 1e308; 2e306, a hundredth of the range, then 2.2e307, a tenth more; those two as
    ///   the steps. With the step, -5e307.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeWiderThanADouble_StaysFinite()
    {
        var value = Signal.Create(0.0);
        List<double> seen = [];
        await using (Scene scene = await Scene.StartAsync(value, new SliderOptions { Minimum = -1e308, Maximum = 1e308 }))
        {
            Assert.Equal(90, scene.App.Frames.WindowBox(scene.Thumb.Node).X);
            foreach (int x in new[] { 10, 55, 100, 190 })
            {
                scene.App.Pointer.Move(x, 10);
                scene.App.Pointer.Down();
                seen.Add(value.Peek() / 1e308);
                scene.App.Pointer.Up();
                _ = scene.App.PumpAndSettle();
            }

            value.Set(0);
            _ = scene.App.Focus(scene.Thumb);
            foreach (Key key in new[] { Key.Right, Key.PageUp })
            {
                _ = scene.App.Keyboard.Press(key);
                _ = scene.App.PumpAndSettle();
                seen.Add(value.Peek() / 1e308);
            }

            SemanticsRange read = scene.App.AccessibilityOf(scene.Thumb).Range!.Value;
            seen.AddRange([read.Step / 1e308, read.LargeStep / 1e308]);
        }

        var stepped = Signal.Create(0.0);
        await using (
            Scene scene = await Scene.StartAsync(
                stepped,
                new SliderOptions
                {
                    Minimum = -1e308,
                    Maximum = 1e308,
                    Step = 5e307,
                }
            )
        )
        {
            scene.App.Pointer.Click(60, 10);
            seen.Add(stepped.Peek() / 1e308);
            _ = scene.App.PumpAndSettle();
        }

        double[] expected = [-1, -0.5, 0, 1, 0.02, 0.22, 0.02, 0.2, -0.5];
        Assert.Equal(expected, seen.ConvertAll(v => Math.Round(v, 6)));
    }

    /// <summary>
    /// A step of which ten are above the largest double gives a finite large step, and Page Up goes to the end of the range
    /// (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 from -1e308 to 1e308 with the step 5e307 and no large step.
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
            new SliderOptions
            {
                Minimum = -1e308,
                Maximum = 1e308,
                Step = 5e307,
            }
        );

        SemanticsRange read = scene.App.AccessibilityOf(scene.Thumb).Range!.Value;
        _ = scene.App.Focus(scene.Thumb);
        _ = scene.App.Keyboard.Press(Key.PageUp);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((5e307, double.MaxValue, 1e308), (read.Step, read.LargeStep, value.Peek()));
    }

    /// <summary>
    /// A step so small that the number of steps in the range is above the largest double leaves the value where the user puts it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 from 0 to 1e10 with the step 1e-300.
    ///
    /// Steps:
    /// - Press the track at x 100, the middle.
    ///
    /// Expected:
    /// - 5e9.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StepTooSmallToCount_LeavesTheValue()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value, new SliderOptions { Maximum = 1e10, Step = 1e-300 });

        scene.App.Pointer.Click(100, 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(5e9, value.Peek());
    }

    /// <summary>
    /// A slider that leaves the tree during a drag gives the pointer back: the moves and the release after it change nothing, and the
    /// window holds no capture (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 that a signal shows.
    ///
    /// Steps:
    /// - Press the track at x 100; hide the slider and settle; move to x 150 and release.
    ///
    /// Expected:
    /// - No captured node after the slider is gone, and the window's capture ended at the release; the value stays 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Unmount_DuringADrag_GivesThePointerBack()
    {
        var value = Signal.Create(0.0);
        var shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Show(shown, () => Row(Primitive.Slider(value, Options(null, _ => { })))))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(100, 10);
        app.Pointer.Down();
        bool captured = !app.Input.Capture.IsNone;
        shown.Set(false);
        _ = app.PumpAndSettle();
        bool after = !app.Input.Capture.IsNone;
        app.Pointer.Move(150, 10);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((true, false, false, 50.0), (captured, after, app.Platform.Captured, value.Peek()));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _ends;

        private Scene(HeadlessApp app, Element slider, Element thumb, StrongBox<int> ends) =>
            (App, Slider, Thumb, _ends) = (app, slider, thumb, ends);

        public HeadlessApp App { get; }

        public Element Slider { get; }

        public Element Thumb { get; }

        public int Ends => _ends.Value;

        public static async Task<Scene> StartAsync(Signal<double> value, SliderOptions? options = null, float top = 0)
        {
            Element slider = default;
            Element thumb = default;
            var counter = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                SliderOptions made = Options(options, t => thumb = t) with { ChangeEnd = () => counter.Value++ };
                slider = Primitive.Slider(value, made);
                return Column(Box().Height(top), Row(slider));
            });
            _ = app.PumpAndSettle();
            return new Scene(app, slider, thumb, counter);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
