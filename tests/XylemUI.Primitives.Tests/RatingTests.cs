using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The rating (row B2a, design §13.1, "The selection group", "Rating") in a headless window: the press and its clearing, the half
// stars, the hover's preview, the keys, the placeholder, the value the app writes, the read-only rating, what assistive technology
// reads and sets, the checks of the options, and the allocations of the keys and the hover. A 20 px box comes before the rating at
// (0, 0), and each of its stars is a 20 × 20 box: star i spans x 20 + 20 i to 40 + 20 i.
public sealed class RatingTests
{
    /// <summary>
    /// A click on a star gives its value; a click on the star of the value takes the value away; without AllowClear, it keeps it.
    /// While the pointer stays on the star after the value is taken away, the hover's preview shows the star's value, the value a
    /// click would give again (design §13.1, "Rating").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating of no value; one with AllowClear off.
    ///
    /// Steps:
    /// - Click the third star (x 70) twice, reading the value after each, in each rating; after the second click of the first, read
    ///   the fills and the first star's states with the pointer still there.
    ///
    /// Expected:
    /// - 3, then none, with the fills 1, 1, 1, 0, 0 and Preview; 3, then 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_GivesTheStarsValue_AndOnTheValueTakesItAway()
    {
        List<double?> seen = [];
        (double[] Fills, RatingItemStates States) cleared = ([], RatingItemStates.None);
        foreach (bool clear in new[] { true, false })
        {
            Signal<double?> value = Signal.Create<double?>(null);
            await using Scene scene = await Scene.StartAsync(value, new RatingOptions { AllowClear = clear });

            scene.App.Pointer.Click(70, 10);
            seen.Add(value.Peek());
            scene.App.Pointer.Click(70, 10);
            seen.Add(value.Peek());
            if (clear)
            {
                _ = scene.App.PumpAndSettle();
                cleared = (scene.Fills(), scene.Items[0].Get().States);
            }
        }

        Assert.Equal([3, null, 3, 3], seen);
        Assert.Equal([1, 1, 1, 0, 0], cleared.Fills);
        Assert.Equal(RatingItemStates.Preview, cleared.States);
    }

    /// <summary>
    /// With the step 0.5, the left half of a star gives half of it, the right half all of it; the stars show the fill.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating with the step 0.5 and no value.
    ///
    /// Steps:
    /// - Click x 64 (the left half of the third star), read the value and the fills after the pointer leaves; click x 76, read.
    ///
    /// Expected:
    /// - 2.5 with the fills 1, 1, 0.5, 0, 0; then 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HalfStep_TheLeftHalfGivesHalfAStar()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(value, new RatingOptions { Step = 0.5 });

        scene.App.Pointer.Click(64, 10);
        double? half = value.Peek();
        scene.App.Pointer.Move(10, 50);
        _ = scene.App.PumpAndSettle();
        double[] fills = scene.Fills();
        scene.App.Pointer.Click(76, 10);

        Assert.Equal((2.5, 3.0), (half, value.Peek()));
        Assert.Equal([1, 1, 0.5, 0, 0], fills);
    }

    /// <summary>
    /// A press held out to the left of the stars and released there takes the value away, or gives the smallest without AllowClear.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating at 4; one at 4 with AllowClear off.
    ///
    /// Steps:
    /// - Press the second star (x 50), move to x 5, release; read the value.
    ///
    /// Expected:
    /// - None; 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReleaseLeftOfTheStars_TakesTheValueAway()
    {
        List<double?> seen = [];
        foreach (bool clear in new[] { true, false })
        {
            Signal<double?> value = Signal.Create<double?>(4);
            await using Scene scene = await Scene.StartAsync(value, new RatingOptions { AllowClear = clear });

            scene.App.Pointer.Move(50, 10);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(5, 10);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            seen.Add(value.Peek());
        }

        Assert.Equal([null, 1], seen);
    }

    /// <summary>
    /// The pointer over the stars shows the value a press would give with the preview state; when it leaves, the stars show the value
    /// again. The press gives the value only at its release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating at 2.
    ///
    /// Steps:
    /// - Move to x 90 (the fourth star), read the stars; press, read the value; move away (x 10, y 50) without the button, read the
    ///   stars; then release over the fourth star and read the value.
    ///
    /// Expected:
    /// - Fills 1, 1, 1, 1, 0 with Preview; the value 2 while pressed; fills 1, 1, 0, 0, 0 with no state; the value 4 at the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hover_PreviewsTheValue_AndThePressGivesItAtTheRelease()
    {
        Signal<double?> value = Signal.Create<double?>(2);
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Move(90, 10);
        _ = scene.App.PumpAndSettle();
        double[] hovered = scene.Fills();
        RatingItemStates hoveredStates = scene.Items[0].Get().States;
        scene.App.Pointer.Move(10, 50);
        _ = scene.App.PumpAndSettle();
        double[] left = scene.Fills();
        RatingItemStates leftStates = scene.Items[0].Get().States;
        scene.App.Pointer.Move(90, 10);
        scene.App.Pointer.Down();
        double? pressed = value.Peek();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([1, 1, 1, 1, 0], hovered);
        Assert.Equal(RatingItemStates.Preview, hoveredStates);
        Assert.Equal([1, 1, 0, 0, 0], left);
        Assert.Equal(RatingItemStates.None, leftStates);
        Assert.Equal((2.0, 4.0), (pressed, value.Peek()));
    }

    /// <summary>
    /// The keys: Right and Up from none give the smallest value and raise it by the step, stopping at the largest; End gives the
    /// largest; Left and Down lower it, and from the smallest take it away; Home takes it away; Left from none does nothing; Page Up is
    /// not the rating's. Without AllowClear, Home and Left from the smallest give the smallest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused rating of no value; one with AllowClear off at 2.
    ///
    /// Steps:
    /// - Press Left, Right, Up, End, Right, Down, Home, Page Up, Right, Left in the first, reading the value after each; Home, Left in
    ///   the second.
    ///
    /// Expected:
    /// - none, 1, 2, 5, 5, 4, none, none, 1, none; 1, 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheValue_AndTakeItAway()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        List<double?> seen = [];
        await using (Scene scene = await Scene.StartAsync(value))
        {
            _ = scene.App.Focus(scene.Rating);
            foreach (Key key in new[] { Key.Left, Key.Right, Key.Up, Key.End, Key.Right, Key.Down, Key.Home, Key.PageUp, Key.Right, Key.Left })
            {
                _ = scene.App.Keyboard.Press(key);
                _ = scene.App.PumpAndSettle();
                seen.Add(value.Peek());
            }
        }

        Signal<double?> kept = Signal.Create<double?>(2);
        await using (Scene scene = await Scene.StartAsync(kept, new RatingOptions { AllowClear = false }))
        {
            _ = scene.App.Focus(scene.Rating);
            foreach (Key key in new[] { Key.Home, Key.Left })
            {
                _ = scene.App.Keyboard.Press(key);
                _ = scene.App.PumpAndSettle();
                seen.Add(kept.Peek());
            }
        }

        Assert.Equal([null, 1, 2, 5, 5, 4, null, null, 1, null, 1, 1], seen);
    }

    /// <summary>
    /// The keys go from the step nearest a value the app wrote; a value outside the range is shown at its end and kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused rating at 2.3.
    ///
    /// Steps:
    /// - Read the fills; press Right, read the value; write 7, read the fills and the value; write -1, read the fills.
    ///
    /// Expected:
    /// - Fills 1, 1, 0.3, 0, 0 (rounded); 3; fills all 1 and the value 7; fills all 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppValue_ShowsItsFill_AndOutsideTheRangeItsEnd()
    {
        Signal<double?> value = Signal.Create<double?>(2.3);
        await using Scene scene = await Scene.StartAsync(value);
        _ = scene.App.Focus(scene.Rating);

        double[] part = [.. scene.Fills().Select(f => Math.Round(f, 6))];
        _ = scene.App.Keyboard.Press(Key.Right);
        double? raised = value.Peek();
        value.Set(7);
        _ = scene.App.PumpAndSettle();
        double[] above = scene.Fills();
        double? kept = value.Peek();
        value.Set(-1);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([1, 1, 0.3, 0, 0], part);
        Assert.Equal((3.0, 7.0), (raised, kept));
        Assert.Equal([1, 1, 1, 1, 1], above);
        Assert.Equal([0, 0, 0, 0, 0], scene.Fills());
    }

    /// <summary>
    /// The placeholder shows while the rating has no value, with the placeholder state, and assistive technology reads it as the
    /// community's rating; a value hides it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating of no value with the placeholder 3.5; one of no value and no placeholder.
    ///
    /// Steps:
    /// - Read the first's fills, states, and value text; write 2, read them again; read the second's value text.
    ///
    /// Expected:
    /// - Fills 1, 1, 1, 0.5, 0, Placeholder, "Community Rating, 3.5 of 5"; fills 1, 1, 0, 0, 0, None, "Rating, 2 of 5";
    ///   "Rating Unset".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placeholder_ShowsWhileThereIsNoValue()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(value, new RatingOptions { Placeholder = 3.5 });

        (double[] Fills, RatingItemStates States, string? Text) before = (scene.Fills(), scene.Items[0].Get().States, scene.Read().Value);
        value.Set(2);
        _ = scene.App.PumpAndSettle();
        (double[] Fills, RatingItemStates States, string? Text) after = (scene.Fills(), scene.Items[0].Get().States, scene.Read().Value);
        await using Scene unset = await Scene.StartAsync(Signal.Create<double?>(null));

        Assert.Equal([1, 1, 1, 0.5, 0], before.Fills);
        Assert.Equal((RatingItemStates.Placeholder, "Community Rating, 3.5 of 5"), (before.States, before.Text));
        Assert.Equal([1, 1, 0, 0, 0], after.Fills);
        Assert.Equal((RatingItemStates.None, "Rating, 2 of 5"), (after.States, after.Text));
        Assert.Equal("Rating Unset", unset.Read().Value);
    }

    /// <summary>
    /// A read-only rating takes no click, no hover, no key, and no focus, Tab passes it, and assistive technology reads it as
    /// read-only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A read-only rating at 2, with a focusable box after it.
    ///
    /// Steps:
    /// - Move over the fourth star and read the stars; click it; focus the box before and press Tab; read the value and the node.
    ///
    /// Expected:
    /// - The stars show 2 with no state; the value stays 2; Tab goes to the box after; the node is a read-only slider that cannot
    ///   take the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReadOnly_TakesNoInput()
    {
        Signal<double?> value = Signal.Create<double?>(2);
        await using Scene scene = await Scene.StartAsync(value, new RatingOptions { IsReadOnly = true });

        scene.App.Pointer.Move(90, 10);
        _ = scene.App.PumpAndSettle();
        double[] hovered = scene.Fills();
        RatingItemStates states = scene.Items[0].Get().States;
        scene.App.Pointer.Click(90, 10);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo read = scene.Read();

        Assert.Equal([1, 1, 0, 0, 0], hovered);
        Assert.Equal(RatingItemStates.None, states);
        Assert.Equal(2.0, value.Peek());
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal((SemanticsRole.Slider, true, false), (read.Role, (read.States & SemanticsStates.ReadOnly) != 0, read.IsFocusable));
    }

    /// <summary>
    /// Assistive technology reads a slider of the range 0 to the number of stars, by the step, with the kind "Rating Slider"; a number
    /// it sets goes to the nearest step, and 0 takes the value away or gives the smallest; Increment and Decrement move as the keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating at 2 with the step 0.5; one at 2 with AllowClear off.
    ///
    /// Steps:
    /// - Read the node; set 3.3, 0.2; Increment, Decrement in the first; set 0.2 in the second.
    ///
    /// Expected:
    /// - Slider, the range (0, 5, 2, 0.5, 0.5), "Rating Slider", focusable; 3.5, none, 0.5, none; 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsASlider_AndSetsToTheStep()
    {
        Signal<double?> value = Signal.Create<double?>(2);
        List<double?> seen = [];
        AccessibilityNodeInfo read;
        string? kind;
        await using (Scene scene = await Scene.StartAsync(value, new RatingOptions { Step = 0.5 }))
        {
            AccessibilityTree tree = scene.App.AccessibilityTree();
            _ = scene.App.PumpAndSettle();
            AccessibilityNode node = tree.Find(scene.Rating.Node)!;
            read = scene.Read();
            kind = node.RoleDescription;
            tree.SetRangeValue(node, 3.3);
            seen.Add(value.Peek());
            tree.SetRangeValue(node, 0.2);
            seen.Add(value.Peek());
            tree.Increment(node);
            seen.Add(value.Peek());
            tree.Decrement(node);
            seen.Add(value.Peek());
            _ = scene.App.PumpAndSettle();
        }

        Signal<double?> kept = Signal.Create<double?>(2);
        await using (Scene scene = await Scene.StartAsync(kept, new RatingOptions { AllowClear = false }))
        {
            AccessibilityTree tree = scene.App.AccessibilityTree();
            _ = scene.App.PumpAndSettle();
            tree.SetRangeValue(tree.Find(scene.Rating.Node)!, 0.2);
            seen.Add(kept.Peek());
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal((SemanticsRole.Slider, new SemanticsRange(0, 5, 2, 0.5, 0.5), true), (read.Role, read.Range, read.IsFocusable));
        Assert.Equal("Rating Slider", kind);
        Assert.Equal([3.5, null, 0.5, null, 1], seen);
    }

    /// <summary>
    /// The item function is called once for each star, with the signal of that star.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rating of 3 stars at 1, which counts the calls of its item function.
    ///
    /// Steps:
    /// - Press Right twice; read the calls and the indexes of the signals.
    ///
    /// Expected:
    /// - 3 calls; the indexes 0, 1, 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Item_IsCalledOnceForEachStar()
    {
        Signal<double?> value = Signal.Create<double?>(1);
        await using Scene scene = await Scene.StartAsync(value, new RatingOptions { Max = 3 });
        _ = scene.App.Focus(scene.Rating);

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(3, scene.Items.Count);
        Assert.Equal([0, 1, 2], scene.Items.Select(i => i.Get().Index));
        Assert.Equal(3.0, value.Peek());
    }

    /// <summary>
    /// The options and the arguments are checked: a Max below 1 and a Step other than 1 and 0.5 when set, null arguments when made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set a Max of 0, a Step of 0.3 and of 2; make a rating of a null signal and of a null item function.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException three times, naming the field; ArgumentNullException twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_AreChecked()
    {
        Assert.Equal("Max", Assert.Throws<ArgumentOutOfRangeException>(() => new RatingOptions { Max = 0 }).ParamName);
        Assert.Equal("Step", Assert.Throws<ArgumentOutOfRangeException>(() => new RatingOptions { Step = 0.3 }).ParamName);
        Assert.Equal("Step", Assert.Throws<ArgumentOutOfRangeException>(() => new RatingOptions { Step = 2 }).ParamName);

        Exception? noValue = null;
        Exception? noItem = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            noValue = Record.Exception(() => Rating(null!, _ => Box()));
            noItem = Record.Exception(() => Rating(Signal.Create<double?>(null), null!));
            return Box();
        });

        Assert.Equal("value", Assert.IsType<ArgumentNullException>(noValue).ParamName);
        Assert.Equal("item", Assert.IsType<ArgumentNullException>(noItem).ParamName);
    }

    /// <summary>
    /// The keys and the hover of a rating in its steady state allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused rating at 1, whose stars read their signals in their draw functions; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press Right or Left in turn and settle; then 1,000 times, move over the second or the fourth star in turn and
    ///   settle. Count the keys and the moves that changed the value or the stars.
    ///
    /// Expected:
    /// - No allocation; each key changed the value and each move the stars.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_KeysAndHover_AllocateNothing()
    {
        Signal<double?> value = Signal.Create<double?>(1);
        await using Scene scene = await Scene.StartAsync(value);
        _ = scene.App.Focus(scene.Rating);
        int changed = 0;

        void Key(int i)
        {
            double? before = value.Peek();
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);
            _ = scene.App.PumpAndSettle();
            changed += value.Peek() != before ? 1 : 0;
        }

        void Hover(int i)
        {
            RatingItem before = scene.Items[2].Get();
            scene.App.Pointer.Move((i & 1) == 0 ? 50 : 90, 10);
            _ = scene.App.PumpAndSettle();
            changed += scene.Items[2].Get() != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Key(i);
            Hover(i);
        }

        changed = 0;
        int keys = PerformanceAssert.DoesNotAllocate(1_000, Key);
        Assert.Equal(keys, changed);
        changed = 0;
        int moves = PerformanceAssert.DoesNotAllocate(1_000, Hover);
        Assert.Equal(moves, changed);
    }

    // A rating after a 20 × 20 focusable box, with a focusable box after it; each star a 20 × 20 box that reads its signal in its
    // draw function, as a theme's star does.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element rating, Element after, List<IReadOnlySignal<RatingItem>> items) =>
            (App, Before, Rating, After, Items) = (app, before, rating, after, items);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element Rating { get; }

        public Element After { get; }

        public List<IReadOnlySignal<RatingItem>> Items { get; }

        public static async Task<Scene> StartAsync(Signal<double?> value, RatingOptions? options = null)
        {
            Element before = default;
            Element rating = default;
            Element after = default;
            List<IReadOnlySignal<RatingItem>> items = [];
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                before = Box().Width(20).Height(20).Focusable();
                rating = Primitive.Rating(
                    value,
                    item =>
                    {
                        items.Add(item);
                        return Box().Width(20).Height(20).Draw((context, bounds) => _ = item.Get().Fill);
                    },
                    options
                );
                after = Box().Width(20).Height(20).Focusable();
                return Column(Row(before, rating), after);
            });
            _ = app.PumpAndSettle();
            return new Scene(app, before, rating, after, items);
        }

        public double[] Fills() => [.. Items.Select(i => i.Get().Fill)];

        public AccessibilityNodeInfo Read() => App.AccessibilityOf(Rating);

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
