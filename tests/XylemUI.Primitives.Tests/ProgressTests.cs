using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The progress and the meter (row B6, design §13.1, "The status and notification group", "Progress" and "Meter") in a headless window:
// the value brought into the range and NaN, the indeterminate motion on the frame clock and the reduced-motion setting, the state, what
// assistive technology reads, the meter's regions, and the checks of the options. Each part is named "Copy" for assistive technology,
// and its look is a 100 × 8 box that keeps the view it was given.
public sealed class ProgressTests
{
    // One frame's move of the phase: 16 ms of a round of 3000 ms.
    private const double Step = 16 / 3000.0;

    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// A value outside 0 to 1 is shown at the end of the range; NaN is reported once to ErrorReporting and shown as 0; assistive
    /// technology reads a read-only progress bar with the value in a range of 0 to 1 and the value as a percent (design §13.1,
    /// "Progress").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A progress at 0.4.
    ///
    /// Steps:
    /// - Read the view's value and what assistive technology reads; set 1.5, -0.2, NaN, 0.5, then NaN again, reading the view's
    ///   value and the reports after each.
    ///
    /// Expected:
    /// - 0.4, the role ProgressBar, read-only, the range 0 to 1 at 0.4, the value "40%", the name "Copy"; then 1, 0, 0 with one
    ///   ArgumentException reported, 0.5 with none, and 0 with one again: a NaN after a number is reported anew.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Value_IsBroughtIntoTheRange_AndNaNIsReportedAsZero()
    {
        Signal<double?> value = Signal.Create<double?>(0.4);
        await using Scene scene = await Scene.StartAsync(value);
        AccessibilityNodeInfo read = scene.Read();
        double? first = scene.View.Value.Get();
        List<(double?, int)> seen = [];

        foreach (double next in new[] { 1.5, -0.2, double.NaN, 0.5, double.NaN })
        {
            value.Set(next);
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.View.Value.Get(), scene.App.TakeExceptions().Count(r => r.Exception is ArgumentException)));
        }

        Assert.Equal(0.4, first);
        Assert.Equal(SemanticsRole.ProgressBar, read.Role);
        Assert.True((read.States & SemanticsStates.ReadOnly) != 0);
        Assert.Equal(new SemanticsRange(0, 1, 0.4), read.Range);
        Assert.Equal(("40%", "Copy"), (read.Value, read.Name));
        Assert.Equal([(1, 0), (0, 0), (0, 1), (0.5, 0), (0, 1)], seen);
    }

    /// <summary>
    /// An indeterminate progress has no range and no value for assistive technology, which reads "Busy" before its name; the window's
    /// frames move the phase by the frame's share of a round of 3 seconds, and a look that reads the phase in an effect is drawn again
    /// on each of them, with no layout; a value stops the motion, takes the phase back to 0, and leaves the name alone (design §13.1,
    /// "Progress").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress.
    ///
    /// Steps:
    /// - Read what assistive technology reads; run 4 frames of 16 ms, reading the phase, the look's draws, the running animations, and
    ///   the layout passes after each; set 0.5 and read the phase, the animations, and the name.
    ///
    /// Expected:
    /// - The role ProgressBar, no range, no value, the name "Busy Copy"; each frame moves the phase by 16 / 3000 and draws the look
    ///   once, one animation runs, and no layout pass runs; then the phase 0, no animation, the name "Copy".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Indeterminate_HasNoRange_ReadsBusy_AndTheFramesMoveThePhase()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(value);
        AccessibilityNodeInfo read = scene.Read();
        List<double> phases = [scene.View.Phase.Get()];
        List<int> draws = [];
        int passes = 0;
        scene.App.Tree.LayoutRunHook = _ => passes++;
        int running = 0;

        for (int i = 0; i < 4; i++)
        {
            int before = scene.Look.Draws;
            scene.App.Pump(16 * Ms);
            phases.Add(scene.View.Phase.Get());
            draws.Add(scene.Look.Draws - before);
            running = Math.Max(running, scene.App.Tree.MainWindow.Animations.Count);
        }

        scene.App.Tree.LayoutRunHook = null;
        value.Set(0.5);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((SemanticsRole.ProgressBar, null, null, "Busy Copy"), (read.Role, read.Range, read.Value, read.Name));
        for (int i = 1; i < phases.Count; i++)
        {
            Assert.Equal(Step, phases[i] - phases[i - 1], 9);
        }

        Assert.Equal([1, 1, 1, 1], draws);
        Assert.Equal(1, running);
        Assert.Equal(0, passes);
        Assert.Equal((0.0, 0, "Copy"), (scene.View.Phase.Get(), scene.App.Tree.MainWindow.Animations.Count, scene.Read().Name));
    }

    /// <summary>
    /// While the OS asks for less motion, an indeterminate progress keeps its phase and asks for no frame: at 0 when it becomes
    /// indeterminate then, else where the setting stopped it; when the setting goes, the phase goes on from there (design §13.1,
    /// "Progress"; §2.14, "Reduced motion").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress in a window that asks for less motion; one in a window that does not.
    ///
    /// Steps:
    /// - In the first, run 3 frames of 16 ms and read the phase and the animations. In the second, run 3 frames, read the phase; set
    ///   the reduced motion, run 3 frames, read the phase and the animations; take the setting away, run 3 frames, read the phase.
    ///
    /// Expected:
    /// - 0 and no animation; then the phase p, the same p and no animation, then p + 2 × 16 / 3000 (the first frame takes the time).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReducedMotion_StopsThePhase_AndItGoesOnFromThere()
    {
        Signal<double?> still = Signal.Create<double?>(null);
        (double Phase, int Running) atStart;
        await using (Scene scene = await Scene.StartAsync(still, options: new HeadlessOptions { ReduceMotion = true }))
        {
            Pump(scene, 3);
            atStart = (scene.View.Phase.Get(), scene.App.Tree.MainWindow.Animations.Count);
        }

        Signal<double?> moving = Signal.Create<double?>(null);
        await using Scene running = await Scene.StartAsync(moving);
        Pump(running, 3);
        double before = running.View.Phase.Get();
        running.App.Tree.MainWindow.Animations.ReduceMotion = true;
        Pump(running, 3);
        (double Phase, int Running) stopped = (running.View.Phase.Get(), running.App.Tree.MainWindow.Animations.Count);
        running.App.Tree.MainWindow.Animations.ReduceMotion = false;
        Pump(running, 3);
        double after = running.View.Phase.Get();

        Assert.Equal((0.0, 0), atStart);
        Assert.True(before > 0);
        Assert.Equal((before, 0), stopped);
        Assert.Equal(before + (2 * Step), after, 9);
    }

    /// <summary>
    /// An indeterminate progress whose ancestor is hidden asks for no frame and keeps its phase; shown again, it goes on from there
    /// after the shown frame in which it is seen, as an animated image does (design §13.1, "Progress"; §5.0.4, "When it stops"; Issue
    /// #2506).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress in a column, run for 3 frames of 16 ms.
    ///
    /// Steps:
    /// - Hide the column; run 125 frames of 16 ms (2 s), counting those after which a frame is asked for; read the phase and the
    ///   animations.
    /// - Show the column; run 3 frames of 16 ms; read the phase and the animations.
    ///
    /// Expected:
    /// - While hidden: at most 1 frame asked for (the one that finds the part not drawn), no animation, and the phase p where it
    ///   stopped.
    /// - Shown again: 1 animation, and the phase past p by less than 4 × 16 / 3000.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenAncestor_StopsTheMotion_AndItGoesOnWhenShown()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(value);
        Pump(scene, 3);
        UiTree tree = scene.App.Tree;
        NodeHandle column = tree.Nodes.GetRef(scene.Progress.Node).Parent;

        tree.SetStyle(column, tree.Nodes.GetRef(column).Layout.Style with { Hidden = true });
        int asked = 0;
        for (int i = 0; i < 125; i++)
        {
            scene.App.Pump(16 * Ms);
            if (scene.App.FramePending)
            {
                asked++;
            }
        }

        (double Phase, int Running) hidden = (scene.View.Phase.Get(), tree.MainWindow.Animations.Count);
        Pump(scene, 5);
        double still = scene.View.Phase.Get();

        tree.SetStyle(column, tree.Nodes.GetRef(column).Layout.Style with { Hidden = false });
        Pump(scene, 3);
        (double Phase, int Running) shown = (scene.View.Phase.Get(), tree.MainWindow.Animations.Count);

        Assert.InRange(asked, 0, 1);
        Assert.Equal(0, hidden.Running);
        Assert.Equal(hidden.Phase, still);
        Assert.Equal(1, shown.Running);
        Assert.InRange(shown.Phase - hidden.Phase, 1e-9, 4 * Step);
    }

    /// <summary>
    /// The motions of one window share, in a frame, the answers of the nodes above their parts: the parts under a hidden box stop,
    /// a part beside the box, under the same root, keeps moving, and all move again when the box is shown (Issue #2506, the review
    /// of PR #2552).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a column, a box holding three indeterminate progresses, and an indeterminate progress beside the box; one frame of 16 ms.
    ///
    /// Steps:
    /// - Hide the box; run 10 frames of 16 ms; read the animations and the phases.
    /// - Show the box; run 3 frames of 16 ms; read the animations.
    ///
    /// Expected:
    /// - While hidden: 1 animation, the three phases where they stopped, and the phase beside moved by 5 × 16 / 3000 over the last 5
    ///   frames.
    /// - Shown again: 4 animations.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PartsUnderAHiddenBox_Stop_AndOneBesideGoesOn()
    {
        var inside = new ProgressView[3];
        ProgressView beside = default;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                box = Column(
                    Progress(Signal.Create<double?>(null), new ProgressOptions { Indicator = v => (inside[0] = v, Look()).Item2 }),
                    Progress(Signal.Create<double?>(null), new ProgressOptions { Indicator = v => (inside[1] = v, Look()).Item2 }),
                    Progress(Signal.Create<double?>(null), new ProgressOptions { Indicator = v => (inside[2] = v, Look()).Item2 })
                );
                return Column(box, Progress(Signal.Create<double?>(null), new ProgressOptions { Indicator = v => (beside = v, Look()).Item2 }));
            },
            new HeadlessOptions()
        );
        app.Pump(16 * Ms);
        UiTree tree = app.Tree;

        tree.SetStyle(box.Node, tree.Nodes.GetRef(box.Node).Layout.Style with { Hidden = true });
        for (int i = 0; i < 5; i++)
        {
            app.Pump(16 * Ms);
        }

        (double A, double B, double C, double Beside) stopped = (
            inside[0].Phase.Get(),
            inside[1].Phase.Get(),
            inside[2].Phase.Get(),
            beside.Phase.Get()
        );
        for (int i = 0; i < 5; i++)
        {
            app.Pump(16 * Ms);
        }

        (int Running, double A, double B, double C, double Moved) hidden = (
            tree.MainWindow.Animations.Count,
            inside[0].Phase.Get(),
            inside[1].Phase.Get(),
            inside[2].Phase.Get(),
            beside.Phase.Get() - stopped.Beside
        );
        tree.SetStyle(box.Node, tree.Nodes.GetRef(box.Node).Layout.Style with { Hidden = false });
        for (int i = 0; i < 3; i++)
        {
            app.Pump(16 * Ms);
        }

        int shown = tree.MainWindow.Animations.Count;

        // The loops stop under reduced motion, so that the app ends settled.
        tree.MainWindow.Animations.ReduceMotion = true;
        _ = app.PumpAndSettle();

        Assert.Equal((1, stopped.A, stopped.B, stopped.C), (hidden.Running, hidden.A, hidden.B, hidden.C));
        Assert.Equal(5 * Step, hidden.Moved, 9);
        Assert.Equal(4, shown);
    }

    /// <summary>
    /// The answers the motions share hold for one tick of the clock only: an ancestor hidden between two ticks of the same time, with
    /// no frame between, stops the motion in the second (Issue #2506, the review of PR #2552).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress in a column, run for 3 frames of 16 ms.
    ///
    /// Steps:
    /// - Tick the window's clock at the time it is at; read the animations. Hide the column; tick the clock again at the same time;
    ///   read the animations.
    ///
    /// Expected:
    /// - 1, then 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AncestorHiddenBetweenTwoTicksOfOneTime_StopsTheMotion()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create<double?>(null));
        Pump(scene, 3);
        UiTree tree = scene.App.Tree;
        AnimationClock clock = tree.MainWindow.Animations;
        NodeHandle column = tree.Nodes.GetRef(scene.Progress.Node).Parent;

        clock.Tick(clock.Now);
        int first = clock.Count;
        tree.SetStyle(column, tree.Nodes.GetRef(column).Layout.Style with { Hidden = true });
        clock.Tick(clock.Now);
        int second = clock.Count;
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, 0), (first, second));
    }

    /// <summary>
    /// An indeterminate progress that is seen keeps moving when no frame draws it again: a look that does not read the phase (a
    /// stepped spinner between its steps), and the app's own draw function on the part that Progress returns (Issue #2506's review
    /// of PR #2552).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In one column, an indeterminate progress whose look is a 100 × 8 box that never reads the view, and an indeterminate progress
    ///   with the same look and a draw function of the app's on the returned part; one frame of 16 ms.
    ///
    /// Steps:
    /// - Read both phases; run 60 frames of 16 ms; read both phases and the animations.
    ///
    /// Expected:
    /// - Each phase moved by 60 × 16 / 3000 (to 1e-9), and a frame is still asked for.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SeenButNotDrawnAgain_KeepsMoving()
    {
        ProgressView still = default;
        ProgressView drawn = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Progress(Signal.Create<double?>(null), new ProgressOptions { Indicator = v => (still = v, Look()).Item2 }),
                    Progress(Signal.Create<double?>(null), new ProgressOptions { Indicator = v => (drawn = v, Look()).Item2 })
                        .Draw(static (_, _) => { })
                ),
            new HeadlessOptions()
        );
        app.Pump(16 * Ms);
        (double Still, double Drawn) before = (still.Phase.Get(), drawn.Phase.Get());

        for (int i = 0; i < 60; i++)
        {
            app.Pump(16 * Ms);
        }

        (double Still, double Drawn, bool Pending) moved = (still.Phase.Get() - before.Still, drawn.Phase.Get() - before.Drawn, app.FramePending);

        // The loops stop under reduced motion, so that the app ends settled.
        app.Tree.MainWindow.Animations.ReduceMotion = true;
        _ = app.PumpAndSettle();

        Assert.Equal(60 * Step, moved.Still, 9);
        Assert.Equal(60 * Step, moved.Drawn, 9);
        Assert.True(moved.Pending);
    }

    /// <summary>
    /// The view's ReduceMotion says whether the OS asks for less motion, and follows the setting, so that a theme draws its
    /// reduced-motion form at the stopped phase (design §13.1, "Progress"; the owner's decision of question 10 of row B6's sixth PR,
    /// 2026-12-21); the look is drawn again when it changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress in a window that asks for less motion; one in a window that does not.
    ///
    /// Steps:
    /// - In the first, read the view's ReduceMotion. In the second, read it; set the reduced motion, run a frame, read it and the
    ///   look's draws; take the setting away, run a frame, and read it.
    ///
    /// Expected:
    /// - true; then false, true with one more draw, and false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task View_ReduceMotion_FollowsTheSetting()
    {
        bool atStart;
        await using (Scene scene = await Scene.StartAsync(Signal.Create<double?>(null), options: new HeadlessOptions { ReduceMotion = true }))
        {
            atStart = scene.View.ReduceMotion.Get();
        }

        await using Scene running = await Scene.StartAsync(Signal.Create<double?>(null));
        bool before = running.View.ReduceMotion.Get();
        running.App.Tree.MainWindow.Animations.ReduceMotion = true;
        int draws = running.Look.Draws;
        running.App.Pump(16 * Ms);
        (bool Reduced, int Draws) set = (running.View.ReduceMotion.Get(), running.Look.Draws - draws);
        running.App.Tree.MainWindow.Animations.ReduceMotion = false;
        running.App.Pump(16 * Ms);
        bool after = running.View.ReduceMotion.Get();

        Assert.True(atStart);
        Assert.False(before);
        Assert.Equal((true, 1), set);
        Assert.False(after);
    }

    /// <summary>
    /// The state's text is read before the name: "Error" over "Paused" over "Busy", as WinUI reads one of them; the view gives the
    /// state; the app's value text replaces the percent (design §13.1, "Progress").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A progress at 0.25 whose state is a signal at Paused, with a value text of the value in tenths.
    ///
    /// Steps:
    /// - Read the name, the value, and the view's state; set Error and read the name; set the value to none and read the name; set
    ///   Normal and read the name.
    ///
    /// Expected:
    /// - "Paused Copy", "2.5 tenths", Paused; "Error Copy"; "Error Copy"; "Busy Copy".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task State_IsReadBeforeTheName()
    {
        Signal<double?> value = Signal.Create<double?>(0.25);
        Signal<ProgressState> state = Signal.Create(ProgressState.Paused);
        await using Scene scene = await Scene.StartAsync(
            value,
            new ProgressOptions { State = state, ValueText = v => (v * 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + " tenths" }
        );
        AccessibilityNodeInfo paused = scene.Read();
        ProgressState shown = scene.View.State.Get();
        List<string?> names = [];

        state.Set(ProgressState.Error);
        _ = scene.App.PumpAndSettle();
        names.Add(scene.Read().Name);
        value.Set(null);
        scene.App.Pump(16 * Ms);
        names.Add(scene.Read().Name);
        state.Set(ProgressState.Normal);
        scene.App.Pump(16 * Ms);
        names.Add(scene.Read().Name);

        Assert.Equal(("Paused Copy", "2.5 tenths", ProgressState.Paused), (paused.Name, paused.Value, shown));
        Assert.Equal(["Error Copy", "Error Copy", "Busy Copy"], names);
    }

    /// <summary>
    /// A progress whose scope goes takes its motion out of the window's animations.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress shown while a signal is true.
    ///
    /// Steps:
    /// - Run a frame, read the animations; set the signal false, run a frame, read them.
    ///
    /// Expected:
    /// - 1, then 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Progress_ThatGoes_StopsItsMotion()
    {
        Signal<bool> shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Show(shown, () => Progress(Signal.Create<double?>(null)))));
        app.Pump(16 * Ms);
        int before = app.Tree.MainWindow.Animations.Count;

        shown.Set(false);
        app.Pump(16 * Ms);

        Assert.Equal((1, 0), (before, app.Tree.MainWindow.Animations.Count));
    }

    /// <summary>
    /// A meter shows where its value is in the range and the region HTML's meter element finds for it: with the optimum point
    /// between the boundaries, between them is optimal and the rest suboptimal; below the low boundary, up to it is optimal, up to the
    /// high one suboptimal, and the rest poor; above the high boundary, the same from the other end. The boundaries and the optimum
    /// point default to the range's ends and its middle (design §13.1, "Meter"; the HTML Standard, "The meter element").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Meters from 0 to 100: with no boundaries; with low 25, high 75, optimum 50; with low 25, high 75, optimum 10; with low 25,
    ///   high 75, optimum 90; with low 25, high 75, and the optimum at each boundary, 25 and 75.
    ///
    /// Steps:
    /// - Set each to 10, 25, 50, 75, and 90, reading the region after each; read the fraction at 90.
    ///
    /// Expected:
    /// - All optimal; suboptimal, optimal, optimal, optimal, suboptimal; optimal, optimal, suboptimal, suboptimal, poor; poor,
    ///   suboptimal, suboptimal, optimal, optimal; for an optimum at a boundary, which counts as between them, suboptimal, optimal,
    ///   optimal, optimal, suboptimal, twice; the fraction 0.9.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Meter_FindsTheRegionAsHtmlDoes()
    {
        MeterOptions[] meters =
        [
            new() { Maximum = 100 },
            new()
            {
                Maximum = 100,
                Low = 25,
                High = 75,
                Optimum = 50,
            },
            new()
            {
                Maximum = 100,
                Low = 25,
                High = 75,
                Optimum = 10,
            },
            new()
            {
                Maximum = 100,
                Low = 25,
                High = 75,
                Optimum = 90,
            },
            new()
            {
                Maximum = 100,
                Low = 25,
                High = 75,
                Optimum = 25,
            },
            new()
            {
                Maximum = 100,
                Low = 25,
                High = 75,
                Optimum = 75,
            },
        ];
        List<MeterRegion[]> regions = [];
        double fraction = 0;
        foreach (MeterOptions options in meters)
        {
            Signal<double> value = Signal.Create(0.0);
            MeterView view = default;
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Meter(
                    value,
                    options with
                    {
                        Indicator = v =>
                        {
                            view = v;
                            return Look();
                        },
                    }
                )
            );
            var seen = new List<MeterRegion>();
            foreach (double next in new[] { 10.0, 25, 50, 75, 90 })
            {
                value.Set(next);
                _ = app.PumpAndSettle();
                seen.Add(view.Region.Get());
            }

            regions.Add([.. seen]);
            fraction = view.Fraction.Get();
        }

        const MeterRegion O = MeterRegion.Optimum;
        const MeterRegion S = MeterRegion.Suboptimal;
        const MeterRegion P = MeterRegion.Poor;
        Assert.Equal([O, O, O, O, O], regions[0]);
        Assert.Equal([S, O, O, O, S], regions[1]);
        Assert.Equal([O, O, S, S, P], regions[2]);
        Assert.Equal([P, S, S, O, O], regions[3]);
        Assert.Equal([S, O, O, O, S], regions[4]);
        Assert.Equal([S, O, O, O, S], regions[5]);
        Assert.Equal(0.9, fraction, 9);
    }

    /// <summary>
    /// A meter's <see cref="MeterOptions.ValueText"/> is what assistive technology reads for its value, in place of the percent, and it
    /// is given the value as it is shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A meter from 0 to 100 at 40, whose ValueText writes the value and " GB".
    ///
    /// Steps:
    /// - Read the value; set 60 and read it; set 130 and read it.
    ///
    /// Expected:
    /// - "40 GB", "60 GB", and "100 GB".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Meter_ValueText_IsReadInPlaceOfThePercent()
    {
        Signal<double> value = Signal.Create(40.0);
        Element meter = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(meter = Meter(value, new MeterOptions { Maximum = 100, ValueText = static shown => FormattableString.Invariant($"{shown} GB") }))
        );
        var read = new List<string?>();
        foreach (double next in new[] { 40.0, 60, 130 })
        {
            value.Set(next);
            _ = app.PumpAndSettle();
            read.Add(app.AccessibilityOf(meter).Value);
        }

        Assert.Equal(["40 GB", "60 GB", "100 GB"], read);
    }

    /// <summary>
    /// A meter is read as a read-only meter with the value in its range and, by default, the value's place in the range as a percent;
    /// a value outside the range is shown at its end and NaN at the minimum, reported once; a Maximum not above the Minimum throws
    /// (design §13.1, "Meter").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A meter from 10 to 20 at 15, named "Disk".
    ///
    /// Steps:
    /// - Read what assistive technology reads; set 30 and read the range; set NaN and read the range and the reports. Make meters from
    ///   1 to 1 and from 2 to 1.
    ///
    /// Expected:
    /// - The role Meter, read-only, the range 10 to 20 at 15, the value "50%"; at 20; at 10 with one ArgumentException; each of the
    ///   two meters throws ArgumentOutOfRangeException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Meter_IsReadAsAMeter_AndChecksItsRange()
    {
        Signal<double> value = Signal.Create(15.0);
        Element meter = default;
        List<Exception> thrown = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            foreach ((double min, double max) in new[] { (1.0, 1.0), (2.0, 1.0) })
            {
                try
                {
                    _ = Meter(Signal.Create(0.0), new MeterOptions { Minimum = min, Maximum = max });
                }
                catch (ArgumentOutOfRangeException e)
                {
                    thrown.Add(e);
                }
            }

            meter = Meter(value, new MeterOptions { Minimum = 10, Maximum = 20 }).Accessible(new AccessibilityInfo { Name = "Disk" });
            return Column(meter);
        });
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo read = app.AccessibilityOf(meter);

        value.Set(30);
        _ = app.PumpAndSettle();
        SemanticsRange? high = app.AccessibilityOf(meter).Range;
        value.Set(double.NaN);
        _ = app.PumpAndSettle();
        SemanticsRange? low = app.AccessibilityOf(meter).Range;
        int reports = app.TakeExceptions().Count(r => r.Exception is ArgumentException);

        Assert.Equal((SemanticsRole.Meter, "50%", "Disk"), (read.Role, read.Value, read.Name));
        Assert.True((read.States & SemanticsStates.ReadOnly) != 0);
        Assert.Equal(new SemanticsRange(10, 20, 15), read.Range);
        Assert.Equal(new SemanticsRange(10, 20, 20), high);
        Assert.Equal(new SemanticsRange(10, 20, 10), low);
        Assert.Equal(1, reports);
        Assert.Equal(2, thrown.Count);
    }

    /// <summary>
    /// The frames of an indeterminate progress allocate nothing, each drawing its look again: the look reads the view in an effect
    /// that swaps its draw function, so that the window's display list is made again on each frame; nor do the values the app writes
    /// to a progress that has one, which draw the look again the same way (design §13.1, "Progress"; .cursor/rules/perf.mdc).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An indeterminate progress; 200 frames of 16 ms of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, run a frame of 16 ms, counting the frames that moved the phase and drew the look; then set the value to 0.25 and
    ///   0.75 in turn 1,000 times, settling after each, counting the changes of the view's value that drew the look, after 200 of
    ///   warm-up.
    ///
    /// Expected:
    /// - No allocation; each frame moved the phase and drew the look, and each value changed the view's and drew the look.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_FramesAndValues_AllocateNothing()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(value);
        int changed = 0;

        void Frame(int i)
        {
            (double phase, int drawn) = (scene.View.Phase.Get(), scene.Look.Draws);
            scene.App.Pump(16 * Ms);
            changed += scene.View.Phase.Get() != phase && scene.Look.Draws == drawn + 1 ? 1 : 0;
        }

        void Write(int i)
        {
            (double? shown, int drawn) = (scene.View.Value.Get(), scene.Look.Draws);
            value.Set((i & 1) == 0 ? 0.25 : 0.75);
            _ = scene.App.PumpAndSettle();
            changed += scene.View.Value.Get() != shown && scene.Look.Draws == drawn + 1 ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Frame(i);
        }

        changed = 0;
        int frames = PerformanceAssert.DoesNotAllocate(1_000, Frame);
        Assert.Equal(frames, changed);
        for (int i = 0; i < 200; i++)
        {
            Write(i);
        }

        changed = 0;
        int writes = PerformanceAssert.DoesNotAllocate(1_000, Write);
        Assert.Equal(writes, changed);
    }

    private static Element Look() => Box().Width(100).Height(8);

    private static void Pump(Scene scene, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            scene.App.Pump(16 * Ms);
        }
    }

    /// <summary>
    /// A meter whose ends are farther apart than a double can hold shows the value's place, and its optimum point is in the middle
    /// (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A meter from -1e308 to 1e308 at 5e307, with the low boundary at 0 and the high one at 9e307.
    ///
    /// Steps:
    /// - Read what assistive technology reads and the region.
    ///
    /// Expected:
    /// - "75%"; the optimum region, as the middle, 0, is between the boundaries.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Meter_RangeWiderThanADouble_ShowsThePlace()
    {
        Element meter = default;
        MeterView view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                meter = Meter(
                    Signal.Create(5e307),
                    new MeterOptions
                    {
                        Minimum = -1e308,
                        Maximum = 1e308,
                        Low = 0,
                        High = 9e307,
                        Indicator = v =>
                        {
                            view = v;
                            return Box();
                        },
                    }
                )
            )
        );
        _ = app.PumpAndSettle();

        Assert.Equal(("75%", MeterRegion.Optimum), (app.AccessibilityOf(meter).Value, view.Region.Get()));
    }

    // A progress named "Copy" whose look is a DrawnLook.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Signal<double?> _value;

        private Scene(HeadlessApp app, Signal<double?> value, Element progress, ProgressView view, DrawnLook look) =>
            (App, _value, Progress, View, Look) = (app, value, progress, view, look);

        public HeadlessApp App { get; }

        public Element Progress { get; }

        public ProgressView View { get; }

        public DrawnLook Look { get; }

        public static async Task<Scene> StartAsync(Signal<double?> value, ProgressOptions? progress = null, HeadlessOptions? options = null)
        {
            Element made = default;
            ProgressView view = default;
            DrawnLook? look = null;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    made = Primitive
                        .Progress(value, (progress ?? new ProgressOptions()) with { Indicator = v => (look = new DrawnLook(view = v)).Element })
                        .Accessible(new AccessibilityInfo { Name = "Copy" });
                    return Column(made);
                },
                options ?? new HeadlessOptions()
            );

            // An indeterminate progress asks for frames as long as it runs: one frame starts it, and no settle ends it.
            if (value.Peek() is null)
            {
                app.Pump(16 * Ms);
            }
            else
            {
                _ = app.PumpAndSettle();
            }

            return new Scene(app, value, made, view, look!);
        }

        public AccessibilityNodeInfo Read() => App.AccessibilityOf(Progress);

        // A value stops the motion, so that the app ends with no frame due.
        public ValueTask DisposeAsync()
        {
            _value.Set(0);
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }

    // A 100 × 8 box that reads what the progress shows in an effect and is drawn again when it changes, as a theme's bar is: the effect
    // swaps the box's draw function between two made once (UiTree.SetDraw marks the node only when the function changes), as the
    // dial's face and the checkbox's mark of Theme.Fluent do. It counts its draws.
    private sealed class DrawnLook
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private bool _flip;

        public DrawnLook(ProgressView view)
        {
            (_one, _other) = (Draw, DrawAgain);
            Element box = Box().Width(100).Height(8).Draw(_one);
            Element = box;
            _ = Effect.Create(() =>
            {
                _ = view.Value.Get();
                _ = view.Phase.Get();
                _ = view.State.Get();
                _ = view.ReduceMotion.Get();
                _flip = !_flip;
                _ = box.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        public int Draws { get; private set; }

        private void Draw(DrawingContext context, Rect box) => Draws++;

        private void DrawAgain(DrawingContext context, Rect box) => Draws++;
    }
}
