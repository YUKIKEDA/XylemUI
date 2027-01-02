using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The stepper (row B3, design §13.1, "The container group", "Stepper") in a headless window: the keys of a strip that selects by
// hand, the steps taken in order, the content and where the focus goes when the selection changes, what assistive technology reads,
// the look's signals, the orientations, the empty items, and the arguments. Each step is a box of 40 × 20; the content of "c" has
// no node that takes the focus, and the others have two, x and y; each content's effect counts its runs of a signal of the scene. A
// focusable box comes before the stepper.
public sealed class StepperTests
{
    private static readonly string[] Abcde = ["a", "b", "c", "d", "e"];

    /// <summary>
    /// The arrows, Home, and End move the focus alone, past the steps that cannot be chosen and round the ends; Enter and Space
    /// select the focused step and show its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", not in order, "b" not enabled, "a" selected and focused.
    ///
    /// Steps:
    /// - Right, Enter, Left, Left, Space, End, Home; read the selection, the focus, and the content shown after each.
    ///
    /// Expected:
    /// - a/c/a; c/c/c; c/a/c; c/e/c (round the start); e/e/e; e/e/e; e/a/e.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheFocusAlone_AndEnterAndSpaceSelect()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = false, IsEnabled = s => s != "b" });
        _ = scene.App.Focus(scene.Steps["a"]);
        var seen = new List<string>();

        foreach (Key key in (Key[])[Key.Right, Key.Enter, Key.Left, Key.Left, Key.Space, Key.End, Key.Home])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State());
        }

        Assert.Equal(["a/c/a", "c/c/c", "c/a/c", "c/e/c", "e/e/e", "e/e/e", "e/a/e"], seen);
    }

    /// <summary>
    /// A stepper that runs down moves with the up and the down arrows and leaves the left and the right ones to its ancestors, and
    /// puts its content beside the steps; one that runs across puts the content below them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scenes, one vertical and one horizontal, steps "a" to "e", not in order, "a" selected and focused.
    ///
    /// Steps:
    /// - Vertical: Down, Up, Up; read the focus after each; press Right and Left; read the position of "a"'s content against "a"'s
    ///   step. Horizontal: press Down; read the same position.
    ///
    /// Expected:
    /// - b, a, e; Right and Left not handled; the content right of the steps. Horizontal: Down not handled; the content below them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Orientation_ChoosesTheArrowsAndThePlaceOfTheContent()
    {
        var seen = new List<string>();
        await using (
            Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = false, Orientation = SemanticsOrientation.Vertical })
        )
        {
            _ = scene.App.Focus(scene.Steps["a"]);
            foreach (Key key in (Key[])[Key.Down, Key.Up, Key.Up])
            {
                _ = scene.App.Keyboard.Press(key);
                _ = scene.App.PumpAndSettle();
                seen.Add(scene.Focused());
            }

            Assert.Equal((false, false), (scene.App.Keyboard.Press(Key.Right), scene.App.Keyboard.Press(Key.Left)));
            Rect step = scene.BoundsOf(scene.Steps["a"]);
            Rect content = scene.BoundsOf(scene.Contents["a"]);
            Assert.True(content.X >= step.X + step.Width && content.Y == step.Y, $"{content} against {step}");
        }

        Assert.Equal(["b", "a", "e"], seen);

        await using (Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = false }))
        {
            _ = scene.App.Focus(scene.Steps["a"]);
            Assert.False(scene.App.Keyboard.Press(Key.Down));
            _ = scene.App.PumpAndSettle();
            Rect step = scene.BoundsOf(scene.Steps["a"]);
            Rect content = scene.BoundsOf(scene.Contents["a"]);
            Assert.True(content.Y >= step.Y + step.Height && content.X == step.X, $"{content} against {step}");
        }
    }

    /// <summary>
    /// In a stepper whose steps are taken in order, the user chooses only the selected step, the steps before it, the step after it,
    /// and the steps that are done; the others are disabled, the arrows pass over them, and a press on one does nothing. The app's
    /// key is not limited, and what can be reached follows the selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order (the default), "d" completed, "a" selected and focused.
    ///
    /// Steps:
    /// - Read which steps are enabled (the look's signal and assistive technology). Right, Right, Right; read the focus after each.
    ///   Click "c"; read the selection. Focus "b"; Enter; read which are enabled. Set the selection to "e" from the app; read which
    ///   are enabled. Set "d" to no state and the selection to "a"; read which are enabled.
    ///
    /// Expected:
    /// - a b d enabled (c and e disabled, both ways); focus b, d, a (round the end); "a" still selected; after "b": a b c d; after
    ///   "e": every step; after "a" with "d" not done: a b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Linear_LimitsWhatTheUserChooses()
    {
        var states = Abcde.ToDictionary(k => k, k => Signal.Create(k == "d" ? StepState.Completed : StepState.None));
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { State = s => states[s].Get() });
        _ = scene.App.Focus(scene.Steps["a"]);
        var enabled = new List<string> { scene.Enabled() };
        var focus = new List<string>();

        foreach (Key key in (Key[])[Key.Right, Key.Right, Key.Right])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            focus.Add(scene.Focused());
        }

        scene.App.Pointer.Click(scene.Steps["c"]);
        _ = scene.App.PumpAndSettle();
        string afterClick = scene.Selected.Peek();
        _ = scene.App.Focus(scene.Steps["b"]);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        enabled.Add(scene.Enabled());
        scene.Selected.Set("e");
        _ = scene.App.PumpAndSettle();
        enabled.Add(scene.Enabled());
        states["d"].Set(StepState.None);
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        enabled.Add(scene.Enabled());

        Assert.Equal(["b", "d", "a"], focus);
        Assert.Equal("a", afterClick);
        Assert.Equal(["a b d", "a b c d", "a b c d e", "a b"], enabled);
    }

    /// <summary>
    /// A stepper whose steps are not taken in order lets every step be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", not in order, "a" selected and focused.
    ///
    /// Steps:
    /// - Read which steps are enabled; End, Enter; read the selection.
    ///
    /// Expected:
    /// - a b c d e; "e" selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NotLinear_LetsEveryStepBeChosen()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = false });
        _ = scene.App.Focus(scene.Steps["a"]);
        string enabled = scene.Enabled();
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a b c d e", "e"), (enabled, scene.Selected.Peek()));
    }

    /// <summary>
    /// The order of the steps limits what the user chooses, not what the stepper selects in place of a key no item has: the first
    /// step that the app lets be chosen is selected, though it could not be reached from the step selected before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order, "a" selected ("e" cannot be reached).
    ///
    /// Steps:
    /// - In one batch, set the items to "e", "a", "b", "c", "d" and the selection to "zz"; read the selection.
    ///
    /// Expected:
    /// - "e".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Linear_DoesNotLimitTheStepSelectedInPlaceOfAKey()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string>());
        ReactiveRuntime.Batch(() =>
        {
            scene.Items.Set(["e", "a", "b", "c", "d"]);
            scene.Selected.Set("zz");
        });
        _ = scene.App.PumpAndSettle();

        Assert.Equal("e", scene.Selected.Peek());
    }

    /// <summary>
    /// In place of a key no item has, a stepper taken in order selects the first step that the app lets be chosen, passing a step
    /// the app disables and taking one that is disabled only because it cannot be reached: a step's own disabled mark comes from the
    /// app's IsEnabled and from the reach alone, and the reach does not limit what the stepper selects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order, "d" disabled by the app, "a" selected ("e" cannot be reached).
    ///
    /// Steps:
    /// - In one batch, set the items to "d", "e", "a", "b", "c" and the selection to "zz"; read the selection.
    ///
    /// Expected:
    /// - "e".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Linear_InPlaceOfAKey_PassesAStepTheAppDisables()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsEnabled = k => k != "d" });
        ReactiveRuntime.Batch(() =>
        {
            scene.Items.Set(["d", "e", "a", "b", "c"]);
            scene.Selected.Set("zz");
        });
        _ = scene.App.PumpAndSettle();

        Assert.Equal("e", scene.Selected.Peek());
    }

    /// <summary>
    /// When the selected step leaves a stepper taken in order, the step after it whose tab is hidden is passed, and the next one is
    /// selected though it cannot be reached: the reach does not limit the step selected in place of a key, and a hidden tab is not
    /// chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order; the app selects "c"; "d"'s tab hidden by its style ("e" cannot be reached from "c").
    ///
    /// Steps:
    /// - Remove "c"; read the selection.
    ///
    /// Expected:
    /// - "e" ("d" without the check of the tab's own marks).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Linear_InPlaceOfAKey_PassesAStepWhoseTabIsHidden()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string>(), selected: "c");
        NodeHandle d = scene.Steps["d"].Node;
        scene.App.Tree.SetStyle(d, scene.App.Tree.Nodes.GetRef(d).Layout.Style with { Hidden = true });
        _ = scene.App.PumpAndSettle();
        scene.Items.Set(["a", "b", "d", "e"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("e", scene.Selected.Peek());
    }

    /// <summary>
    /// Assistive technology reads the steps as a set of tabs that requires a selection, each step as a tab with its place, the
    /// selected one selected, a step that cannot be reached disabled, and a step that is done or in error described so; each content
    /// is the panel of its step, which controls it and names it. A change of a state changes the description.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order, "a" completed, "b" in error, "b" selected.
    ///
    /// Steps:
    /// - Read the strip, each step, and "b"'s panel. Set "c" to completed and "a" to no state; read "a" and "c".
    ///
    /// Expected:
    /// - The strip: Tab, no state (no Required, design §13.1), Horizontal, 5 in the set. a: TabItem 1, "Completed"; b: TabItem 2, selected, "Error"; c:
    ///   TabItem 3, no description; d and e disabled. b's panel: a TabPanel named by b, which controls it. Then a: no description;
    ///   c: "Completed".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheStepsTheirStatesAndThePanels()
    {
        var states = Abcde.ToDictionary(
            k => k,
            k =>
                Signal.Create(
                    k switch
                    {
                        "a" => StepState.Completed,
                        "b" => StepState.Error,
                        _ => StepState.None,
                    }
                )
        );
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { State = s => states[s].Get() }, "b");
        AccessibilityNodeInfo strip = scene.App.AccessibilityOf(scene.Parent(scene.Steps["a"]));
        string Step(string k)
        {
            AccessibilityNodeInfo info = scene.App.AccessibilityOf(scene.Steps[k]);
            return $"{info.Role} {info.PositionInSet} {info.States} {info.IsDisabled} {info.Description ?? "-"}";
        }

        string[] steps = [.. Abcde.Select(Step)];
        Element panel = scene.Parent(scene.Contents["b"]);
        AccessibilityNodeInfo panelInfo = scene.App.AccessibilityOf(panel);
        AccessibilityNodeInfo b = scene.App.AccessibilityOf(scene.Steps["b"]);
        states["c"].Set(StepState.Completed);
        states["a"].Set(StepState.None);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            (SemanticsRole.Tab, SemanticsStates.None, SemanticsOrientation.Horizontal, 5),
            (strip.Role, strip.States, strip.Orientation, strip.SizeOfSet)
        );
        Assert.Equal(
            [
                "TabItem 1 Selectable False Completed",
                "TabItem 2 Selected, Selectable False Error",
                "TabItem 3 Selectable False -",
                "TabItem 4 Selectable True -",
                "TabItem 5 Selectable True -",
            ],
            steps
        );
        Assert.Equal(SemanticsRole.TabPanel, panelInfo.Role);
        Assert.Equal(scene.Steps["b"].Node, Assert.Single(panelInfo.LabelledBy).Node);
        Assert.Equal(panel.Node, Assert.Single(b.Controls).Node);
        Assert.Equal(["TabItem 1 Selectable False -", "TabItem 3 Selectable False Completed"], [Step("a"), Step("c")]);
    }

    /// <summary>
    /// The selected step is the current step, and no other step is (design §13.1, the table of roles; row B5's Q17); the mark moves
    /// with the selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in any order, "b" selected.
    ///
    /// Steps:
    /// - Read each step's current item. Select "c"; settle; read again.
    ///
    /// Expected:
    /// - Only "b" is Step; then only "c" is.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectedStep_IsTheCurrentStep()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = false }, "b");
        SemanticsCurrent[] Read() => [.. Abcde.Select(k => scene.App.AccessibilityOf(scene.Steps[k]).Current)];

        SemanticsCurrent[] before = Read();
        scene.Selected.Set("c");
        _ = scene.App.PumpAndSettle();

        SemanticsCurrent n = SemanticsCurrent.None;
        Assert.Equal([n, SemanticsCurrent.Step, n, n, n], before);
        Assert.Equal([n, n, SemanticsCurrent.Step, n, n], Read());
    }

    /// <summary>
    /// The look of each step is made once, and its signals follow the item, the place, the state, the selection, and whether the
    /// step can be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order, no state but "c" in error, "a" selected.
    ///
    /// Steps:
    /// - Read each look's index, state, selection, and enabled. Select "b"; set "c" to completed; move "e" to the front; read again;
    ///   count the looks made.
    ///
    /// Expected:
    /// - a 0 None T T, b 1 None F T, c 2 Error F F, d 3 None F F, e 4 None F F; then e 0 None F T, a 1 None F T, b 2 None T T, c 3
    ///   Completed F T, d 4 None F F (d is two past "b"); 5 looks made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Look_FollowsTheStepThroughItsSignals()
    {
        var states = Abcde.ToDictionary(k => k, k => Signal.Create(k == "c" ? StepState.Error : StepState.None));
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { State = s => states[s].Get() });
        string Read(params string[] order) =>
            string.Join(
                ", ",
                order.Select(k =>
                {
                    StepLook<string> look = scene.Looks[k];
                    return $"{look.Item.Get()} {look.Index.Get()} {look.State.Get()} {(look.IsSelected.Get() ? "T" : "F")} {(look.IsEnabled.Get() ? "T" : "F")}";
                })
            );

        string before = Read(Abcde);
        scene.Selected.Set("b");
        states["c"].Set(StepState.Completed);
        scene.Items.Set(["e", "a", "b", "c", "d"]);
        _ = scene.App.PumpAndSettle();
        string after = Read("e", "a", "b", "c", "d");

        Assert.Equal("a 0 None T T, b 1 None F T, c 2 Error F F, d 3 None F F, e 4 None F F", before);
        Assert.Equal("e 0 None F T, a 1 None F T, b 2 None T T, c 3 Completed F T, d 4 None F F", after);
        Assert.Equal(5, scene.LooksMade);
    }

    /// <summary>
    /// A content that hides with the focus in it, whatever changed the selection, gives the focus to the node of the new content
    /// that had it last, else to its first node that can take it, else to the selected step; with the focus elsewhere, the focus
    /// stays. Each content is made once and kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", not in order, "a" selected.
    ///
    /// Steps:
    /// - Focus a.y; the app selects "b"; read the focus. The app selects "a"; read. The app selects "c" (no node that takes the
    ///   focus); read. Focus the box before; the app selects "b"; read. Count the contents made.
    ///
    /// Expected:
    /// - b.x; a.y; step c; before; 3 contents made (a, b, c).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_FollowsTheSelectionIntoTheNewContent()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = false });
        var seen = new List<string>();
        _ = scene.App.Focus(scene.Y["a"]);

        foreach (string k in (string[])["b", "a", "c"])
        {
            scene.Selected.Set(k);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.Focused());
        }

        _ = scene.App.Focus(scene.Before);
        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Focused());

        Assert.Equal(["b.x", "a.y", "c", "before"], seen);
        Assert.Equal(3, scene.ContentsMade);
    }

    /// <summary>
    /// The focus follows the selection into the new content when the content changes with a motion too: at once, while the content
    /// that leaves goes out and the new content waits wholly out (Issue #1428), and it stays there when the new content has entered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", not in order, a fade of 100 ms between contents, "a" selected.
    ///
    /// Steps:
    /// - Focus a.x; the app selects "b"; 1 frame of 1/60 s; read the focus. Settle (the fade out and in); read the focus.
    ///
    /// Expected:
    /// - b.x, then b.x.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_FollowsTheSelection_ThroughAMotion()
    {
        await using Scene scene = await Scene.StartAsync(
            new StepperOptions<string> { IsLinear = false },
            stack: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        _ = scene.App.Focus(scene.X["a"]);

        scene.Selected.Set("b");
        scene.App.Pump(TimeSpan.FromSeconds(1.0 / 60));
        string leaving = scene.Focused();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("b.x", "b.x"), (leaving, scene.Focused()));
    }

    /// <summary>
    /// When the selection comes back to a content while it leaves, the content enters again and takes back the focus it gave to
    /// the content selected when it began to leave, on the node that had it last (design §13.1, "Stepper", question 5, the owner's answer in PR #1266).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", not in order, a linear fade of 100 ms between contents, "a" selected, a.y focused.
    ///
    /// Steps:
    /// - The app selects "b"; 3 frames of 1/60 s, while "a" leaves; read the focus. The app selects "a"; settle; read the focus and
    ///   the content shown.
    ///
    /// Expected:
    /// - b.x while "a" leaves; a.y, and "a" shown, at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_ComesBack_WhenTheSelectionComesBackWhileTheContentLeaves()
    {
        await using Scene scene = await Scene.StartAsync(
            new StepperOptions<string> { IsLinear = false },
            stack: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        _ = scene.App.Focus(scene.Y["a"]);

        scene.Selected.Set("b");
        for (int i = 0; i < 3; i++)
        {
            scene.App.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        string leaving = scene.Focused();
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b.x", leaving);
        Assert.Equal("a/a.y/a", scene.State());
    }

    /// <summary>
    /// When a third key is selected while a content leaves and the next one waits, the content waiting is hidden and its scope
    /// stopped, the content of the third key is made and waits, and it takes the focus; the content that leaves goes on leaving
    /// from where it is (design §13.1, "Stack", "動きのある切り替えの間", question 4, Issue #1428). The scope of a content waiting runs
    /// from when it is made (question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", not in order, a linear fade of 100 ms between contents, "a" selected, a.x focused. Each content's effect
    ///   counts its runs of the scene's signal.
    ///
    /// Steps:
    /// - The app selects "b"; 2 frames of 1/60 s; read "a"'s presence. Set the signal; 1 frame; read "b"'s runs.
    /// - The app selects "d"; 1 frame; read "a"'s presence, whether "b" is hidden and placed out of the layout, whether "d" is
    ///   hidden, placed out of the layout, and its presence, and the focus. Set the signal; 1 frame; read the runs of "b" and "d".
    /// - Settle; read the selection, the focus, the content shown, and "d"'s presence.
    ///
    /// Expected:
    /// - "a" partly out; "b" ran twice (made, then the signal) while it waits.
    /// - "a" further out than before and not back in; "b" hidden and in the layout; "d" not hidden, out of the layout, at 0, and
    ///   d.x focused. "b" still at 2 runs, "d" at 2 (made, then the signal).
    /// - "d" selected, d.x focused, "d" shown, at 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThirdKey_WhileTheContentLeaves_HidesTheWaitingOne_AndItsContentWaitsWithTheFocus()
    {
        await using Scene scene = await Scene.StartAsync(
            new StepperOptions<string> { IsLinear = false },
            stack: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        _ = scene.App.Focus(scene.X["a"]);
        UiTree tree = scene.App.Tree;
        float PresenceOf(string k) => tree.Nodes.GetRef(scene.Parent(scene.Contents[k]).Node).Visual?.Presence ?? 1;
        ref LayoutStyle StyleOf(string k) => ref tree.Nodes.GetRef(scene.Parent(scene.Contents[k]).Node).Layout.Style;
        void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                scene.App.Pump(TimeSpan.FromSeconds(1.0 / 60));
            }
        }

        scene.Selected.Set("b");
        Frames(2);
        float leaving = PresenceOf("a");
        scene.Tick.Set(1);
        Frames(1);
        int bWaiting = scene.RunsOf("b");
        scene.Selected.Set("d");
        Frames(1);
        var third = (
            PresenceOf("a") < leaving,
            StyleOf("b").Hidden,
            StyleOf("b").Position,
            StyleOf("d").Hidden,
            StyleOf("d").Position,
            PresenceOf("d"),
            scene.Focused()
        );
        float stillLeaving = PresenceOf("a");
        scene.Tick.Set(2);
        Frames(1);
        (int B, int D) runs = (scene.RunsOf("b"), scene.RunsOf("d"));
        _ = scene.App.PumpAndSettle();

        Assert.InRange(leaving, 0.3f, 0.95f);
        Assert.Equal(2, bWaiting);
        Assert.InRange(stillLeaving, 0.05f, 0.9f);
        Assert.Equal((true, true, Position.Relative, false, Position.Absolute, 0f, "d.x"), third);
        Assert.Equal((2, 2), runs);
        Assert.Equal(("d/d.x/d", 1f), (scene.State(), PresenceOf("d")));
    }

    /// <summary>
    /// A step that the selection leaves out of reach while it has the focus loses the focus, and Enter then selects nothing and goes
    /// on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order, "b" selected, "c" focused.
    ///
    /// Steps:
    /// - The app selects "a" ("c" can no longer be reached); read the focus; press Enter; read whether it was handled and the
    ///   selection.
    ///
    /// Expected:
    /// - "c" no longer focused; not handled; "a" selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_OnAStepOutOfReach_SelectsNothing()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string>(), "b");
        _ = scene.App.Focus(scene.Steps["c"]);
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        string focused = scene.Focused();

        bool handled = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.NotEqual("c", focused);
        Assert.Equal((false, "a"), (handled, scene.Selected.Peek()));
    }

    /// <summary>
    /// A stepper with no items shows nothing and leaves the key as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A stepper whose items are none, "zz" selected.
    ///
    /// Steps:
    /// - Read the selection, the looks and the contents made, and the stepper's height in the column it is in.
    ///
    /// Expected:
    /// - "zz"; no look and no content; a height of 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoItems_ShowNothing_AndKeepTheKey()
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string>(), "zz", []);
        Rect box = scene.BoundsOf(scene.Root);

        Assert.Equal(("zz", 0, 0, 0f), (scene.Selected.Peek(), scene.LooksMade, scene.ContentsMade, box.Height));
    }

    /// <summary>
    /// The arguments and the options are checked: null arguments when made, and an orientation that is neither way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set the orientation to None; make a stepper with each argument null in turn.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException naming Orientation; ArgumentNullException naming items, key, selected, step, and content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Assert.Equal(
            "Orientation",
            Assert.Throws<ArgumentOutOfRangeException>(() => new StepperOptions<string> { Orientation = SemanticsOrientation.None }).ParamName
        );
        var items = Signal.Create<IReadOnlyList<string>>(Abcde);
        var selected = Signal.Create("a");
        var names = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Exception?[] errors =
            [
                Record.Exception(() => Stepper<string, string>(null!, s => s, selected, _ => Box(), _ => Box())),
                Record.Exception(() => Stepper<string, string>(items, null!, selected, _ => Box(), _ => Box())),
                Record.Exception(() => Stepper(items, s => s, null!, _ => Box(), _ => Box())),
                Record.Exception(() => Stepper(items, s => s, selected, null!, _ => Box())),
                Record.Exception(() => Stepper(items, s => s, selected, _ => Box(), null!)),
            ];
            names.AddRange(errors.Select(e => Assert.IsType<ArgumentNullException>(e).ParamName));
            return Box();
        });

        Assert.Equal(["items", "key", "selected", "step", "content"], names);
    }

    /// <summary>
    /// The arrows among the steps and Enter allocate nothing in the steady state, in a stepper taken in order and in one that is
    /// not (design §13.1, "What the implementation PRs measure" 3). In order, each Enter changes the steps that can be reached.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Steps "a" to "e", in order or not, each content made, "a" selected and focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - Read the steps that can be reached; Right and Enter; read them again; Left and Enter.
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Right, Enter, Left, Enter by the iteration's
    ///   number, and settle; read the selection.
    ///
    /// Expected:
    /// - In order, "a" and "b" can be reached with "a" selected, and "a" to "c" after the first Enter has selected "b"; not in
    ///   order, every step; no allocation; "a" selected at the end.
    /// </remarks>
    /// <param name="linear">Whether the steps are taken in order.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SteadyState_ArrowsAndEnter_AllocateNothing(bool linear)
    {
        await using Scene scene = await Scene.StartAsync(new StepperOptions<string> { IsLinear = linear });
        foreach (string k in Abcde)
        {
            scene.Selected.Set(k);
            _ = scene.App.PumpAndSettle();
        }

        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Steps["a"]);

        void Step(int i)
        {
            _ = scene.App.Keyboard.Press(
                (i & 3) switch
                {
                    0 => Key.Right,
                    2 => Key.Left,
                    _ => Key.Enter,
                }
            );
            _ = scene.App.PumpAndSettle();
        }

        // The looks' signals, not the accessibility tree: reading the tree turns on its updates, which allocate.
        string Reached() => string.Join(' ', scene.Items.Peek().Where(k => scene.Looks[k].IsEnabled.Get()));
        string before = Reached();
        Step(0);
        Step(1);
        string after = Reached();
        Step(2);
        Step(3);
        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.Equal(linear ? ("a b", "a b c") : ("a b c d e", "a b c d e"), (before, after));
        Assert.Equal("a", scene.Selected.Peek());
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, int> _runs = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        public Signal<string> Selected { get; private set; } = null!;

        public Dictionary<string, Element> Steps { get; } = [];

        public Dictionary<string, StepLook<string>> Looks { get; } = [];

        public Dictionary<string, Element> Contents { get; } = [];

        public Dictionary<string, Element> X { get; } = [];

        public Dictionary<string, Element> Y { get; } = [];

        public Signal<int> Tick { get; } = Signal.Create(0);

        public int LooksMade { get; private set; }

        public int ContentsMade { get; private set; }

        public Element Before { get; private set; }

        public Element Root { get; private set; }

        // The scene: a focusable box, then the stepper.
        public static async Task<Scene> StartAsync(
            StepperOptions<string> options,
            string selected = "a",
            string[]? items = null,
            StackOptions? stack = null
        )
        {
            var scene = new Scene { Items = Signal.Create<IReadOnlyList<string>>(items ?? Abcde), Selected = Signal.Create(selected) };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Root = Stepper(
                    scene.Items,
                    s => s,
                    scene.Selected,
                    look =>
                    {
                        string k = look.Item.Get();
                        scene.LooksMade++;
                        scene.Looks[k] = look;
                        return scene.Steps[k] = Box().Width(40).Height(20);
                    },
                    item =>
                    {
                        string k = item.Get();
                        scene.ContentsMade++;
                        _ = Effect.Create(() =>
                        {
                            _ = scene.Tick.Get();
                            scene._runs[k] = scene._runs.GetValueOrDefault(k) + 1;
                        });
                        if (k == "c")
                        {
                            return scene.Contents[k] = Box().Width(50).Height(20);
                        }

                        scene.X[k] = Box().Width(50).Height(20).Focusable();
                        scene.Y[k] = Box().Width(50).Height(20).Focusable();
                        return scene.Contents[k] = Column(scene.X[k], scene.Y[k]);
                    },
                    options,
                    stack
                );
                return Column(scene.Before, scene.Root);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // A node's box in the window's coordinates.
        public Rect BoundsOf(Element element)
        {
            float x = 0;
            float y = 0;
            Rect own = App.Tree.Nodes.GetRef(element.Node).Layout.Rect;
            for (NodeHandle node = element.Node; !node.IsNone; node = App.Tree.Nodes.GetRef(node).Parent)
            {
                Rect rect = App.Tree.Nodes.GetRef(node).Layout.Rect;
                (x, y) = (x + rect.X, y + rect.Y);
            }

            return new Rect(x, y, own.Width, own.Height);
        }

        public Element Parent(Element element) => new(App.Tree, App.Tree.Nodes.GetRef(element.Node).Parent);

        // The keys of the steps that can be chosen, by the look's signal; each also checked against assistive technology.
        public string Enabled()
        {
            var keys = new List<string>();
            foreach (string k in Items.Peek())
            {
                bool on = Looks[k].IsEnabled.Get();
                Assert.Equal(!on, App.AccessibilityOf(Steps[k]).IsDisabled);
                if (on)
                {
                    keys.Add(k);
                }
            }

            return string.Join(' ', keys);
        }

        // The focused node: a step as its key, a box of a content as "k.x" or "k.y", "before", else "other".
        public string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            if (focused == Before.Node)
            {
                return "before";
            }

            foreach ((string k, Element step) in Steps)
            {
                if (step.Node == focused)
                {
                    return k;
                }

                if (X.TryGetValue(k, out Element x) && x.Node == focused)
                {
                    return $"{k}.x";
                }

                if (Y.TryGetValue(k, out Element y) && y.Node == focused)
                {
                    return $"{k}.y";
                }
            }

            return "other";
        }

        // The selected key, the focused node, and the key of the content shown.
        public string State()
        {
            string shown = Contents.FirstOrDefault(p => !App.Tree.Nodes.GetRef(Parent(p.Value).Node).Layout.Style.Hidden).Key ?? "none";
            return $"{Selected.Peek()}/{Focused()}/{shown}";
        }

        // The runs of a content's effect, which reads the scene's signal.
        public int RunsOf(string k) => _runs.GetValueOrDefault(k);

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
