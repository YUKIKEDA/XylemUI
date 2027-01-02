using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using static XylemUI.Primitives.Tests.SliderTests;

namespace XylemUI.Primitives.Tests;

// More of the slider (row B2a, design §13.1, "The selection group", "Slider", "The range slider", and "The value tip") in a headless
// window: the reversed direction, the step's rounding, the one test of the end of a change, a slider disabled with no change and its
// keys, a lost touch, the checks of the arguments, the box assistive technology reads, a range slider's ranges, and the value tip of
// a pen, of a thumb at the window's top, of a drag, and of each thumb. The track is 200 × 20 and each thumb 20 × 20, as in
// SliderTests: value v of 0 to 100 puts a thumb's center at x 10 + 1.8 v, or at x 190 − 1.8 v reversed.
public sealed class SliderDetailTests
{
    /// <summary>
    /// A reversed slider grows the other way along the track: its thumb's place and the value a press gives, horizontal and
    /// vertical, as its arrows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reversed horizontal slider at 0 with the step 1; a reversed vertical one at 0, a 20 × 200 track and a 20 × 20 thumb.
    ///
    /// Steps:
    /// - Read the first's thumb's x; click its track at x 46; on the vertical one, read the thumb's y and click at y 154.
    ///
    /// Expected:
    /// - x 180 (the value 0 at the right); 80; y 0 (the value 0 at the top); 80.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reversed_PlacesTheThumb_AndMapsThePress()
    {
        var value = Signal.Create(0.0);
        Element thumb = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Row(Slider(value, Options(new SliderOptions { Step = 1, IsDirectionReversed = true }, t => thumb = t)))
            )
        )
        {
            _ = app.PumpAndSettle();
            float x = app.Frames.WindowBox(thumb.Node).X;
            app.Pointer.Click(46, 10);
            _ = app.PumpAndSettle();

            Assert.Equal((180f, 80.0), (x, value.Peek()));
        }

        var upright = Signal.Create(0.0);
        Element vertical = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Row(
                    Slider(
                        upright,
                        new SliderOptions
                        {
                            Step = 1,
                            IsDirectionReversed = true,
                            Orientation = SemanticsOrientation.Vertical,
                            Track = () => Box().Width(20).Height(200),
                            Thumb = _ => vertical = Box().Width(20).Height(20),
                        }
                    )
                )
            )
        )
        {
            _ = app.PumpAndSettle();
            float y = app.Frames.WindowBox(vertical.Node).Y;
            app.Pointer.Click(10, 154);
            _ = app.PumpAndSettle();

            Assert.Equal((0f, 80.0), (y, upright.Peek()));
        }
    }

    /// <summary>
    /// A value halfway between two steps goes to the one away from the minimum.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider of 0 to 100 at 0 with the step 10, the accessibility tree made.
    ///
    /// Steps:
    /// - Set 5, 15, and 25 from assistive technology, reading the value after each.
    ///
    /// Expected:
    /// - 10, 20, 30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HalfwayBetweenSteps_GoesAwayFromTheMinimum()
    {
        var value = Signal.Create(0.0);
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(Slider(value, Options(new SliderOptions { Step = 10 }, t => thumb = t)))
        );
        AccessibilityTree tree = app.AccessibilityTree();
        _ = app.PumpAndSettle();
        AccessibilityNode node = tree.Find(thumb.Node)!;

        List<double> seen = [];
        foreach (double set in new[] { 5.0, 15, 25 })
        {
            tree.SetRangeValue(node, set);
            seen.Add(value.Peek());
        }

        _ = app.PumpAndSettle();
        Assert.Equal([10, 20, 30], seen);
    }

    /// <summary>
    /// A drag ends a change when it changed the signal, though the value shown is as it was: the app's value outside the range,
    /// dragged away and back to the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider of 0 to 100 at 150 with the step 1: the thumb shown at 100, at x 180 to 200.
    ///
    /// Steps:
    /// - Press the thumb at x 190, move to x 150, move back to x 190, release.
    ///
    /// Expected:
    /// - The value 100; one end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ThatChangesTheSignal_EndsAChange_ThoughTheShownValueIsBack()
    {
        var value = Signal.Create(150.0);
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Move(190, 10);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(150, 10);
        scene.App.Pointer.Move(190, 10);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((100.0, 1), (value.Peek(), scene.Ends));
    }

    /// <summary>
    /// A slider disabled during a press that changed nothing ends no change; a slider disabled while its thumb has the focus takes
    /// the focus from the thumb (the thumb is not focusable while disabled), so the keys no longer reach it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with the step 1.
    ///
    /// Steps:
    /// - Press the thumb at x 100, disable the slider, release; enable it, focus the thumb, press Right; disable it, read the focused
    ///   node, and press Right.
    ///
    /// Expected:
    /// - No end of a change from the press; 51 from the first Right; the thumb no longer focused, and still 51 with one end of a
    ///   change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_WithNoChange_EndsNone_AndLosesTheKeys()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Down();
        scene.App.Tree.SetDisabled(scene.Slider.Node, true);
        scene.App.Pointer.Up();
        int pressEnds = scene.Ends;
        scene.App.Tree.SetDisabled(scene.Slider.Node, false);
        _ = scene.App.Focus(scene.Thumb);
        _ = scene.App.Keyboard.Press(Key.Right);
        double enabled = value.Peek();
        scene.App.Tree.SetDisabled(scene.Slider.Node, true);
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, 51.0), (pressEnds, enabled));
        Assert.NotEqual(scene.Thumb.Node, focused);
        Assert.Equal((51.0, 1), (value.Peek(), scene.Ends));
    }

    /// <summary>
    /// A touch whose capture is lost ends its drag as a lift does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 0 with the step 1.
    ///
    /// Steps:
    /// - Touch the track at x 100; lose the capture; move the touch to x 190; lift.
    ///
    /// Expected:
    /// - The value 50; one end of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TouchCaptureLost_EndsTheDrag()
    {
        var value = Signal.Create(0.0);
        await using Scene scene = await Scene.StartAsync(value);

        Send(scene.App, PointerInputKind.Down, 100, 10, PointerType.Touch);
        Send(scene.App, PointerInputKind.CaptureLost, 100, 10, PointerType.Touch);
        int ends = scene.Ends;
        Send(scene.App, PointerInputKind.Move, 190, 10, PointerType.Touch);
        Send(scene.App, PointerInputKind.Up, 190, 10, PointerType.Touch);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((50.0, 1, 1), (value.Peek(), ends, scene.Ends));
    }

    /// <summary>
    /// Both kinds of slider refuse a null signal, and the range slider a minimum above the maximum.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root function makes the sliders.
    ///
    /// Steps:
    /// - Make a slider and a range slider of a null signal, and a range slider of 10 to 5.
    ///
    /// Expected:
    /// - ArgumentNullException, ArgumentNullException, ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Exception?[] thrown = new Exception?[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown[0] = Record.Exception(() => Slider((Signal<double>)null!));
            thrown[1] = Record.Exception(() => Slider((Signal<SliderRange>)null!));
            thrown[2] = Record.Exception(() => Slider(Signal.Create(new SliderRange(5, 6)), new SliderOptions { Minimum = 10, Maximum = 5 }));
            return Box();
        });

        Assert.Equal([typeof(ArgumentNullException), typeof(ArgumentNullException), typeof(ArgumentException)], thrown.Select(e => e?.GetType()));
    }

    /// <summary>
    /// Assistive technology reads the thumb's box where the thumb is drawn, and a change of the value moves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50, the accessibility tree made.
    ///
    /// Steps:
    /// - Read the thumb's box; write 0 and settle; read it again.
    ///
    /// Expected:
    /// - (90, 0, 20, 20), then (0, 0, 20, 20).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheThumbWhereItIsDrawn()
    {
        var value = Signal.Create(50.0);
        await using Scene scene = await Scene.StartAsync(value);
        _ = scene.App.AccessibilityTree();
        _ = scene.App.PumpAndSettle();

        Rect first = scene.App.AccessibilityOf(scene.Thumb).Bounds;
        value.Set(0);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((new Rect(90, 0, 20, 20), new Rect(0, 0, 20, 20)), (first, scene.App.AccessibilityOf(scene.Thumb).Bounds));
    }

    /// <summary>
    /// A range slider's change of one thumb narrows the other's range for assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 80 with the step 1, the accessibility tree made.
    ///
    /// Steps:
    /// - Write 30 to 60; settle; read both thumbs' ranges.
    ///
    /// Expected:
    /// - The start's 0 to 60 at 30, the end's 30 to 100 at 60.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeSlider_AChangeNarrowsTheOtherThumb()
    {
        var value = Signal.Create(new SliderRange(20, 80));
        var thumbs = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Row(Slider(value, RangeOptions(new SliderOptions { Step = 1 }, thumbs))));
        _ = app.AccessibilityTree();
        _ = app.PumpAndSettle();

        value.Set(new SliderRange(30, 60));
        _ = app.PumpAndSettle();

        Assert.Equal(
            (new SemanticsRange(0, 60, 30, 1, 10), new SemanticsRange(30, 100, 60, 1, 10)),
            (app.AccessibilityOf(thumbs[0]).Range, app.AccessibilityOf(thumbs[1]).Range)
        );
    }

    /// <summary>
    /// A pen's press shows the value tip 20 px over the thumb, as the mouse's does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with a 30 × 16 value tip, 100 px down the window.
    ///
    /// Steps:
    /// - Press the thumb with a pen; read the tip's box; lift.
    ///
    /// Expected:
    /// - The tip's top at y 64 (its bottom 20 over the thumb's top at 100).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_OfAPen_IsAtTheMousesDistance()
    {
        Element shown = default;
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(50.0),
            new SliderOptions { ValueTip = _ => shown = Box().Width(30).Height(16) },
            100
        );

        Send(scene.App, PointerInputKind.Down, 100, 110, PointerType.Pen);
        _ = scene.App.PumpAndSettle();
        float top = scene.App.Frames.WindowBox(shown.Node).Y;
        Send(scene.App, PointerInputKind.Up, 100, 110, PointerType.Pen);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(64f, top);
    }

    /// <summary>
    /// A value tip that does not fit over the thumb at the window's top goes below it, at the same distance.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with a 30 × 16 value tip, at the window's top.
    ///
    /// Steps:
    /// - Press the thumb with the mouse; read the tip's box.
    ///
    /// Expected:
    /// - The tip's top at y 40, 20 below the thumb's bottom at 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_ThatDoesNotFit_GoesToTheOtherSide()
    {
        Element shown = default;
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(50.0),
            new SliderOptions { ValueTip = _ => shown = Box().Width(30).Height(16) }
        );

        scene.App.Pointer.Move(100, 10);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        float top = scene.App.Frames.WindowBox(shown.Node).Y;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(40f, top);
    }

    /// <summary>
    /// The value tip follows its thumb during a drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider at 50 with the step 1 and a 30 × 16 value tip, 100 px down the window.
    ///
    /// Steps:
    /// - Press the thumb at x 100, read the tip's x; move to x 136, settle, read it again; release.
    ///
    /// Expected:
    /// - x 85, then 121 (36 px on, with the thumb).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_FollowsTheThumb()
    {
        Element shown = default;
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(50.0),
            new SliderOptions { Step = 1, ValueTip = _ => shown = Box().Width(30).Height(16) },
            100
        );

        scene.App.Pointer.Move(100, 110);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        float first = scene.App.Frames.WindowBox(shown.Node).X;
        scene.App.Pointer.Move(136, 110);
        _ = scene.App.PumpAndSettle();
        float moved = scene.App.Frames.WindowBox(shown.Node).X;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((85f, 121f), (first, moved));
    }

    /// <summary>
    /// Each thumb of a range slider makes its value tip for itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 80 with the step 1, 100 px down the window, whose value tip records the thumb it is made for.
    ///
    /// Steps:
    /// - Focus the start thumb and press Right; focus the end thumb and press Right.
    ///
    /// Expected:
    /// - Tips made for Start, then End.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_IsMadeForEachThumb()
    {
        var thumbs = new Element[2];
        List<SliderThumb> made = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Height(100),
                Row(
                    Slider(
                        Signal.Create(new SliderRange(20, 80)),
                        RangeOptions(
                            new SliderOptions
                            {
                                Step = 1,
                                ValueTip = thumb =>
                                {
                                    made.Add(thumb);
                                    return Box().Width(30).Height(16);
                                },
                            },
                            thumbs
                        )
                    )
                )
            )
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(thumbs[0]);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();
        _ = app.Focus(thumbs[1]);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();

        Assert.Equal([SliderThumb.Start, SliderThumb.End], made);
    }

    /// <summary>
    /// The end of the slider's scope frees its nodes, and their freeing takes the watcher and the thumbs' ranges away (UiTree frees
    /// them with the node), even of a thumb an option made in a scope that outlives the slider's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 20 × 20 thumb made in the app's scope; a slider at 50 over it, made in a scope of its own, in a 300 px row; the
    ///   accessibility tree made.
    ///
    /// Steps:
    /// - Read the thumb's range; end the slider's scope; widen the row, which lays it out again, and settle; read the range.
    ///
    /// Expected:
    /// - A range at 50; then the thumb is freed and its handle has no range, and the layout tells no watcher of the freed slider.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScopeEnd_FreesTheNodes_WithTheWatcherAndTheRanges()
    {
        ScopeHandle inner = default;
        Element row = default;
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thumb = Box().Width(20).Height(20);
            Element slider = default;
            inner = Scope.Create(() =>
                slider = Slider(Signal.Create(50.0), new SliderOptions { Track = () => Box().Width(200).Height(20), Thumb = _ => thumb })
            );
            return row = Row(slider).Width(300);
        });
        _ = app.AccessibilityTree();
        _ = app.PumpAndSettle();

        double? before = app.Tree.AccessibilityRangeOf(thumb.Node)?.Range?.Value;
        Scope.Dispose(inner);
        app.Tree.SetStyle(row.Node, app.Tree.Nodes.GetRef(row.Node).Layout.Style with { Width = Length.Px(400) });
        _ = app.PumpAndSettle();

        Assert.Equal(50.0, before);
        Assert.False(app.Tree.Nodes.IsAlive(thumb.Node));
        Assert.Null(app.Tree.AccessibilityRangeOf(thumb.Node));
    }

    // The options of a 200 × 20 track and two 20 × 20 thumbs over the given ones, which puts the thumbs into the array.
    private static SliderOptions RangeOptions(SliderOptions options, Element[] thumbs) =>
        options with
        {
            Track = () => Box().Width(200).Height(20),
            Thumb = thumb => thumbs[thumb == SliderThumb.End ? 1 : 0] = Box().Width(20).Height(20),
        };

    // A slider in a row below a box of the given height, settled, with a count of its ends of a change.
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
                SliderOptions made = Options((options ?? new SliderOptions()) with { Step = 1 }, t => thumb = t) with
                {
                    ChangeEnd = () => counter.Value++,
                };
                slider = Primitive.Slider(value, made);
                return Column(Box().Height(top), Row(slider));
            });
            _ = app.PumpAndSettle();
            return new Scene(app, slider, thumb, counter);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
