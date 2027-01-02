using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The range slider (row B2a, design §13.1, "The selection group", "The range slider") in a headless window: the nearer thumb, the
// thumbs that do not pass each other, the two that meet, Tab, what assistive technology reads, and the allocations of a drag. A
// focusable box comes first; the track is 200 × 20 at (0, 20), each thumb 20 × 20, so that value v of 0 to 100 puts a thumb's center
// at x 10 + 1.8 v.
public sealed class RangeSliderTests
{
    /// <summary>
    /// A press on the track moves the thumb nearer the point, by the middle of the two values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 80 with the step 1.
    ///
    /// Steps:
    /// - Click at the value 30 (x 64), then at the value 70 (x 136).
    ///
    /// Expected:
    /// - 30 to 80, then 30 to 70; two ends of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TrackPress_MovesTheNearerThumb()
    {
        var value = Signal.Create(new SliderRange(20, 80));
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Click(64, 30);
        SliderRange first = value.Peek();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(136, 30);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((new SliderRange(30, 80), new SliderRange(30, 70)), (first, value.Peek()));
        Assert.Equal(2, scene.Ends);
    }

    /// <summary>
    /// The thumbs do not pass each other, by a drag or by a key, and can meet.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 60 with the step 1.
    ///
    /// Steps:
    /// - Drag the start thumb from its center (x 46) to x 190; then, on the focused end thumb, press Home; then focus the start thumb
    ///   and press End after writing 20 to 60 again.
    ///
    /// Expected:
    /// - 60 to 60; 20 to 20 (Home goes to the start's value); 60 to 60 (End goes to the end's value).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumbs_DoNotPassEachOther()
    {
        var value = Signal.Create(new SliderRange(20, 60));
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Move(46, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(190, 30);
        scene.App.Pointer.Up();
        SliderRange dragged = value.Peek();
        value.Set(new SliderRange(20, 60));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.End);
        _ = scene.App.Keyboard.Press(Key.Home);
        SliderRange home = value.Peek();
        value.Set(new SliderRange(20, 60));
        _ = scene.App.Focus(scene.Start);
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new SliderRange(60, 60), dragged);
        Assert.Equal(new SliderRange(20, 20), home);
        Assert.Equal(new SliderRange(60, 60), value.Peek());
    }

    /// <summary>
    /// A press where two thumbs meet moves the one the first move goes toward: the end toward the larger values, the start toward
    /// the smaller; a press that does not move moves neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 50 to 50 with the step 1 (both centers at x 100).
    ///
    /// Steps:
    /// - Click at x 100; press there and move to x 136, release; write 50 to 50, press at x 100 and move to x 64, release.
    ///
    /// Expected:
    /// - 50 to 50 and no end of a change; 50 to 70; 30 to 50; two ends of a change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MeetingThumbs_TheFirstMoveChooses()
    {
        var value = Signal.Create(new SliderRange(50, 50));
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Click(100, 30);
        _ = scene.App.PumpAndSettle();
        int still = scene.Ends;
        scene.App.Pointer.Move(100, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(136, 30);
        scene.App.Pointer.Up();
        SliderRange up = value.Peek();
        value.Set(new SliderRange(50, 50));
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(100, 30);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(64, 30);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0, still);
        Assert.Equal((new SliderRange(50, 70), new SliderRange(30, 50)), (up, value.Peek()));
        Assert.Equal(2, scene.Ends);
    }

    /// <summary>
    /// Tab stops at the start thumb, then at the end thumb.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider after a focusable box.
    ///
    /// Steps:
    /// - Focus the box; Tab; Tab.
    ///
    /// Expected:
    /// - The start thumb, then the end thumb.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsAtEachThumb()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create(new SliderRange(20, 80)));
        _ = scene.App.Focus(scene.Before);

        _ = scene.App.Keyboard.Press(Key.Tab);
        NodeHandle first = scene.App.Tree.MainWindow.Focus.Focused;
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((scene.Start.Node, scene.End.Node), (first, scene.App.Tree.MainWindow.Focus.Focused));
    }

    /// <summary>
    /// Each thumb is a slider to assistive technology, whose range the other thumb narrows; a thumb with no name of its own takes the
    /// slider's. With no value text from the app, each thumb's value text is its number, so that a screen reader reads the number
    /// and not its share of the narrowed range (issue #1043, item 5: Narrator read 10 of 0 to 80 as 13%).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 80 with the step 1, the start named "Low", the end unnamed, the slider named "Price" by the app.
    ///
    /// Steps:
    /// - Read both thumbs' nodes.
    ///
    /// Expected:
    /// - Slider "Low" of 0 to 80 at 20, its value text "20"; slider "Price" of 20 to 100 at 80, its value text "80".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_NarrowsEachThumbsRange()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create(new SliderRange(20, 80)), startName: static () => "Low", name: "Price");

        AccessibilityNodeInfo start = scene.App.AccessibilityOf(scene.Start);
        AccessibilityNodeInfo end = scene.App.AccessibilityOf(scene.End);

        Assert.Equal((SemanticsRole.Slider, "Low", new SemanticsRange(0, 80, 20, 1, 10), "20"), (start.Role, start.Name, start.Range, start.Value));
        Assert.Equal((SemanticsRole.Slider, "Price", new SemanticsRange(20, 100, 80, 1, 10), "80"), (end.Role, end.Name, end.Range, end.Value));
    }

    /// <summary>
    /// Each thumb's name is read again when a signal it reads changes, as the app's strings of another language, and each thumb
    /// keeps its role and range (Issue #2534).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 80 with the step 1, the slider named "Price" by the app; the start named by a function that reads a
    ///   signal holding "Lowest price", the end by one that reads a signal holding "Highest price".
    ///
    /// Steps:
    /// - Read both thumbs' nodes; write "最低価格" to the start's signal and settle; read them; write "最高価格" to the end's signal and
    ///   settle; read them again.
    ///
    /// Expected:
    /// - The start is a slider of 0 to 80 at 20 and the end a slider of 20 to 100 at 80 each time, named "Lowest price" and "Highest
    ///   price", then "最低価格" and "Highest price", then "最低価格" and "最高価格": each change writes only its thumb's name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_NameReadsASignal_FollowsItsChange()
    {
        Signal<string> low = Signal.Create("Lowest price");
        Signal<string> high = Signal.Create("Highest price");
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(new SliderRange(20, 80)),
            startName: () => low.Get(),
            name: "Price",
            endName: () => high.Get()
        );
        ((SemanticsRole, string?, SemanticsRange?), (SemanticsRole, string?, SemanticsRange?)) Read()
        {
            AccessibilityNodeInfo start = scene.App.AccessibilityOf(scene.Start);
            AccessibilityNodeInfo end = scene.App.AccessibilityOf(scene.End);
            return ((start.Role, start.Name, start.Range), (end.Role, end.Name, end.Range));
        }

        var first = Read();
        low.Set("最低価格");
        _ = scene.App.PumpAndSettle();
        var second = Read();
        high.Set("最高価格");
        _ = scene.App.PumpAndSettle();

        var lower = new SemanticsRange(0, 80, 20, 1, 10);
        var upper = new SemanticsRange(20, 100, 80, 1, 10);
        Assert.Equal(
            (
                ((SemanticsRole.Slider, "Lowest price", lower), (SemanticsRole.Slider, "Highest price", upper)),
                ((SemanticsRole.Slider, "最低価格", lower), (SemanticsRole.Slider, "Highest price", upper)),
                ((SemanticsRole.Slider, "最低価格", lower), (SemanticsRole.Slider, "最高価格", upper))
            ),
            (first, second, Read())
        );
    }

    /// <summary>
    /// A change of the window's locale writes each thumb's value text again in the new locale, the values kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app supporting English and German (CLDR en, de), the OS's language English: a range slider of 0 to 2,000 at
    ///   1,000 to 1,234 with the step 1 and no value text.
    ///
    /// Steps:
    /// - Read both thumbs' nodes; make the OS's language German and settle; read them again.
    ///
    /// Expected:
    /// - "1,000" and "1,234", then "1.000" and "1.234".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_LocaleChange_WritesTheValueTextsAgain()
    {
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(new SliderRange(1000, 1234)),
            maximum: 2000,
            headless: new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.De], SystemLocales = ["en"] }
        );
        (string?, string?) first = (scene.App.AccessibilityOf(scene.Start).Value, scene.App.AccessibilityOf(scene.End).Value);
        scene.App.SetSystemLocales(["de"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("1,000", "1,234"), first);
        Assert.Equal(("1.000", "1.234"), (scene.App.AccessibilityOf(scene.Start).Value, scene.App.AccessibilityOf(scene.End).Value));
    }

    /// <summary>
    /// The moves of a drag of either thumb allocate nothing in steady state, with the value tip shown. Opening the tip makes its
    /// content, so each press that opens it goes before the measured run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider at 20 to 80 with the step 1 and a value tip, warmed up.
    ///
    /// Steps:
    /// - 1,000 times, the press before each run not measured: release the last drag and wait out its tip, press the track beside
    ///   one thumb or the other, in turn at the values 30, 70, 20, and 80; the run moves 5 px on and settles. Count the moves that
    ///   changed the value and the ends of a change.
    ///
    /// Expected:
    /// - No allocation; each move changed the value; each drag ended one change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Drag_AllocatesNothing()
    {
        var value = Signal.Create(new SliderRange(20, 80));
        await using Scene scene = await Scene.StartAsync(value, tip: true);
        int changed = 0;

        // Beside the start thumb at 30 or 20 and the end thumb at 70 or 80: each press is on the track and moves the value.
        static int At(int i) =>
            (i & 3) switch
            {
                0 => 64,
                1 => 136,
                2 => 46,
                _ => 154,
            };

        void Press(int i)
        {
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            scene.App.Pointer.Move(At(i), 30);
            scene.App.Pointer.Down();
            _ = scene.App.PumpAndSettle();
        }

        void Move(int i)
        {
            SliderRange before = value.Peek();
            scene.App.Pointer.Move(At(i) + 5, 30);
            _ = scene.App.PumpAndSettle();
            changed += value.Peek() != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Press(i);
            Move(i);
        }

        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        int ends = scene.Ends;
        changed = 0;
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Press, Move);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((runs, runs), (changed, scene.Ends - ends));
    }

    // A focusable 20 × 20 box and, below it, a range slider at (0, 20), settled, with a count of its ends of a change.
    /// <summary>
    /// A press moves the nearer thumb also when the sum of the two values is above the largest double (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider from 0 to 1.6e308 with the thumbs at 8e307 and 1.2e308 (x 100 and 145).
    ///
    /// Steps:
    /// - Click the track at x 190, its end.
    ///
    /// Expected:
    /// - The end thumb moved to 1.6e308; the start is as it was.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TrackPress_AmongLargeValues_MovesTheNearerThumb()
    {
        var value = Signal.Create(new SliderRange(8e307, 1.2e308));
        await using Scene scene = await Scene.StartAsync(value, maximum: 1.6e308);

        scene.App.Pointer.Click(190, 30);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new SliderRange(8e307, 1.6e308), value.Peek());
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _ends;

        private Scene(HeadlessApp app, Element before, Element start, Element end, StrongBox<int> ends) =>
            (App, Before, Start, End, _ends) = (app, before, start, end, ends);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element Start { get; }

        public Element End { get; }

        public int Ends => _ends.Value;

        public static async Task<Scene> StartAsync(
            Signal<SliderRange> value,
            Func<string>? startName = null,
            string? name = null,
            Func<string>? endName = null,
            bool tip = false,
            double maximum = 100,
            HeadlessOptions? headless = null
        )
        {
            Element before = default;
            Element start = default;
            Element end = default;
            var counter = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable();
                    Element slider = Slider(
                        value,
                        new SliderOptions
                        {
                            Step = 1,
                            Maximum = maximum,
                            StartName = startName,
                            EndName = endName,
                            ChangeEnd = () => counter.Value++,
                            ValueTip = tip ? _ => Box().Width(30).Height(16) : null,
                            Track = () => Box().Width(200).Height(20),
                            Thumb = thumb =>
                            {
                                Element made = Box().Width(20).Height(20);
                                if (thumb == SliderThumb.Start)
                                {
                                    start = made;
                                }
                                else
                                {
                                    end = made;
                                }

                                return made;
                            },
                        }
                    );
                    if (name is not null)
                    {
                        _ = slider.Accessible(new AccessibilityInfo { Name = name });
                    }

                    return Column(before, Row(slider));
                },
                headless
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, start, end, counter);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
