using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The swatch picker (row B2a, design §13.1, "The selection group", "Pick from swatches") in a headless window: the press and Space,
// where Tab enters it, the arrows in a row and in a grid, a value of no swatch, the swatches that cannot be chosen, the names, what
// assistive technology reads, the checks of the arguments, and the allocations of the arrows. Each swatch holds a text of its value
// in a 20 × 20 box; a focusable box comes before the picker and one after it.
public sealed class SwatchPickerTests
{
    // The names of the three swatches most tests make.
    private static readonly string[] Abc = ["a", "b", "c"];

    private enum Shade
    {
        Light,
        Medium,
        Dark,
    }

    /// <summary>
    /// A click and Space choose a swatch, which has the checked pseudo-state and is a chosen radio button; Enter is not the swatch's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a", "b", "c", none chosen.
    ///
    /// Steps:
    /// - Click "b"; read the value, the focus, and the checked states. Focus "c", press Enter, read the value; press Space, read it.
    ///
    /// Expected:
    /// - "b", focused, only "b" checked, a checked radio button in a radio group; "b" after Enter; "c" after Space.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClickAndSpace_ChooseTheSwatch()
    {
        Signal<string?> value = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Click(scene.SwatchOf("b"));
        _ = scene.App.PumpAndSettle();
        (string?, bool) clicked = (value.Peek(), scene.App.Tree.MainWindow.Focus.Focused == scene.SwatchOf("b").Node);
        bool[] checks = [.. Abc.Select(n => (scene.App.Tree.Nodes.GetRef(scene.SwatchOf(n).Node).Pseudo & PseudoState.Checked) != 0)];
        AccessibilityNodeInfo swatch = scene.App.AccessibilityOf(scene.SwatchOf("b"));
        AccessibilityNodeInfo picker = scene.App.AccessibilityOf(scene.Picker);
        _ = scene.App.Focus(scene.SwatchOf("c"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        string? afterEnter = value.Peek();
        _ = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("b", true), clicked);
        Assert.Equal([false, true, false], checks);
        Assert.Equal((SemanticsRole.RadioButton, SemanticsStates.Checked), (swatch.Role, swatch.States & SemanticsStates.Checked));
        Assert.Equal(SemanticsRole.RadioGroup, picker.Role);
        Assert.Equal(("b", "c"), (afterEnter, value.Peek()));
    }

    /// <summary>
    /// Tab stops once in the picker: at the chosen swatch; with none chosen, or a value of no swatch, at the first that can be chosen.
    /// A value of no swatch leaves none checked and is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three scenes of swatches "a", "b", "c": "b" chosen; "z" written, which is no swatch; none chosen and "a" disabled.
    ///
    /// Steps:
    /// - In each, focus the box before and press Tab, read the focus; press Tab again, read the focus; read the value and the checked
    ///   swatches.
    ///
    /// Expected:
    /// - "b", then the box after; "a", then the box after, "z" kept and none checked; "b", then the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_EntersAtTheChosenSwatch_OrTheFirstEnabled()
    {
        foreach (
            (string? chosen, string? disabled, string expected) in new (string?, string?, string)[]
            {
                ("b", null, "b"),
                ("z", null, "a"),
                (null, "a", "b"),
            }
        )
        {
            Signal<string?> value = Signal.Create(chosen);
            await using Scene scene = await Scene.StartAsync(value, disabled: disabled);
            _ = scene.App.Focus(scene.Before);

            _ = scene.App.Keyboard.Press(Key.Tab);
            NodeHandle entered = scene.App.Tree.MainWindow.Focus.Focused;
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            int checkedCount = Abc.Count(n => (scene.App.Tree.Nodes.GetRef(scene.SwatchOf(n).Node).Pseudo & PseudoState.Checked) != 0);

            Assert.Equal(scene.SwatchOf(expected).Node, entered);
            Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
            Assert.Equal(chosen, value.Peek());
            Assert.Equal(chosen is "b" ? 1 : 0, checkedCount);
        }
    }

    /// <summary>
    /// A hidden swatch is no stop of Tab, even when it is the chosen one, so that Tab still enters the picker; shown again, it is the
    /// stop again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a", "b", "c", "a" chosen.
    ///
    /// Steps:
    /// - Hide "a" and settle; focus the box before, Tab, read the focus; Tab, read the focus. Show "a" and settle; focus the box
    ///   before, Tab, read the focus.
    ///
    /// Expected:
    /// - "b" entered while "a" is hidden, then the box after; "a" entered once it is shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenSwatch_IsNoStop_EvenWhenChosen()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create<string?>("a"));
        Element a = scene.SwatchOf("a");
        NodeHandle Enter()
        {
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.Keyboard.Press(Key.Tab);
            return scene.App.Tree.MainWindow.Focus.Focused;
        }

        scene.App.Tree.SetStyle(a.Node, scene.App.Tree.Nodes.GetRef(a.Node).Layout.Style with { Hidden = true });
        _ = scene.App.PumpAndSettle();
        NodeHandle whileHidden = Enter();
        _ = scene.App.Keyboard.Press(Key.Tab);
        NodeHandle next = scene.App.Tree.MainWindow.Focus.Focused;
        scene.App.Tree.SetStyle(a.Node, scene.App.Tree.Nodes.GetRef(a.Node).Layout.Style with { Hidden = false });
        _ = scene.App.PumpAndSettle();
        NodeHandle shownAgain = Enter();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(scene.SwatchOf("b").Node, whileHidden);
        Assert.Equal(scene.After.Node, next);
        Assert.Equal(a.Node, shownAgain);
    }

    /// <summary>
    /// In one row, Right and Down choose the swatch after, Left and Up the one before, past a disabled swatch and round the ends; with
    /// Control they move the focus only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a", "b", "c", "d" in one row with "c" disabled, "a" chosen and focused.
    ///
    /// Steps:
    /// - Right, Down, Right, Left, Up; then Control and Right, Control and Down, Control and Left, Control and Up. Read the value and
    ///   the focus after each.
    ///
    /// Expected:
    /// - "b", "d", "a", "d", "b"; then "b" with "d" focused, "a" focused, "d" focused, "b" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneRow_ArrowsChooseTheNextEnabledSwatch_RoundTheEnds()
    {
        Signal<string?> value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d"], disabled: "c");
        _ = scene.App.Focus(scene.SwatchOf("a"));
        List<(string?, string)> seen = [];

        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.Right, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Right, KeyModifiers.Control),
                (Key.Down, KeyModifiers.Control),
                (Key.Left, KeyModifiers.Control),
                (Key.Up, KeyModifiers.Control),
            }
        )
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add((value.Peek(), scene.FocusedName()));
        }

        Assert.Equal([("b", "b"), ("d", "d"), ("a", "a"), ("d", "d"), ("b", "b"), ("b", "d"), ("b", "a"), ("b", "d"), ("b", "b")], seen);
    }

    /// <summary>
    /// In a grid, Up and Down move by a column: down from a column with no swatch below goes to the last swatch, down from the last
    /// row goes round to the first row, and up from the first row to the last row that has a swatch in the column. Left and Right go
    /// along the order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a" to "g" in 3 columns (rows a b c, d e f, g), "c" chosen and focused.
    ///
    /// Steps:
    /// - Down, Down, Down, Right, Up, Up, Left, Up; then Control and Down. Read the value and the focus after each.
    ///
    /// Expected:
    /// - "f", "g", "a", "b", "e" (up from the first row's "b" goes to "e"), "b", "a", "g"; then "g" with "a" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Grid_UpAndDownMoveByAColumn_AndRoundTheEnds()
    {
        Signal<string?> value = Signal.Create<string?>("c");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d", "e", "f", "g"], columns: 3);
        _ = scene.App.Focus(scene.SwatchOf("c"));
        List<(string?, string)> seen = [];

        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.Down, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Down, KeyModifiers.Control),
            }
        )
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add((value.Peek(), scene.FocusedName()));
        }

        Assert.Equal([("f", "f"), ("g", "g"), ("a", "a"), ("b", "b"), ("e", "e"), ("b", "b"), ("a", "a"), ("g", "g"), ("g", "a")], seen);

        // The grid lays the swatches out in 3 columns.
        Rect d = scene.App.Tree.Nodes.GetRef(scene.SwatchOf("d").Node).Layout.Rect;
        Assert.Equal((0f, 20f), (d.X, d.Y));
    }

    /// <summary>
    /// Down from a disabled swatch's column skips it to the next row's swatch of the column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a" to "f" in 2 columns (rows a b, c d, e f) with "c" disabled, "a" chosen and focused.
    ///
    /// Steps:
    /// - Down; read the value.
    ///
    /// Expected:
    /// - "e".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Grid_DownPassesADisabledSwatch()
    {
        Signal<string?> value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d", "e", "f"], disabled: "c", columns: 2);
        _ = scene.App.Focus(scene.SwatchOf("a"));

        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("e", value.Peek());
    }

    /// <summary>
    /// A swatch's name is NameOf's, which the picker calls once for each swatch when it makes them and not again when the arrows
    /// choose (design §13.1, "Swatch picker"). The name from the text of a swatch's element is tested in XylemUI.Desktop.Tests, whose
    /// text needs HarfBuzz.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a", "b", "c" named "Swatch " and the value, NameOf counting its calls.
    ///
    /// Steps:
    /// - Read the calls; focus "a", press Right twice and Left once, read the calls again; read the name of "b".
    ///
    /// Expected:
    /// - 3 calls, then still 3; "Swatch b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NameOf_IsCalledOnceForEachSwatch_AndNamesIt()
    {
        int calls = 0;
        await using Scene scene = await Scene.StartAsync(Signal.Create<string?>(null), nameOf: n =>
        {
            calls++;
            return "Swatch " + n;
        });
        int made = calls;

        _ = scene.App.Focus(scene.SwatchOf("a"));
        foreach (Key key in new[] { Key.Right, Key.Right, Key.Left })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal((3, 3, "Swatch b"), (made, calls, scene.App.AccessibilityOf(scene.SwatchOf("b")).Name));
    }

    /// <summary>
    /// A picker of values of a value type has no value when none is chosen, and a click chooses one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of the three shades, none chosen.
    ///
    /// Steps:
    /// - Click the second swatch; read the value.
    ///
    /// Expected:
    /// - Medium.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueType_ChoosesItsValue()
    {
        Signal<Shade?> value = Signal.Create<Shade?>(null);
        Element medium = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => SwatchPicker(value, [Shade.Light, Shade.Medium, Shade.Dark], s =>
            {
                Element made = Box().Width(20).Height(20);
                if (s == Shade.Medium)
                {
                    medium = made;
                }

                return made;
            }));
        _ = app.PumpAndSettle();

        app.Pointer.Click(medium);
        _ = app.PumpAndSettle();

        Assert.Equal(Shade.Medium, value.Peek());
    }

    /// <summary>
    /// The arguments are checked: null ones, no item, a null item, two items of the same value, and negative columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set Columns to -1; make pickers of a null signal, null items, a null swatch function, no item, a null item, and "a" twice.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException naming Columns; ArgumentNullException three times; ArgumentException three times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Assert.Equal("Columns", Assert.Throws<ArgumentOutOfRangeException>(() => new SwatchPickerOptions<string> { Columns = -1 }).ParamName);
        List<Exception?> seen = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Signal<string?> value = Signal.Create<string?>(null);
            seen.Add(Record.Exception(() => SwatchPicker(null!, ["a"], _ => Box())));
            seen.Add(Record.Exception(() => SwatchPicker(value, null!, _ => Box())));
            seen.Add(Record.Exception(() => SwatchPicker(value, ["a"], null!)));
            seen.Add(Record.Exception(() => SwatchPicker(value, [], _ => Box())));
            seen.Add(Record.Exception(() => SwatchPicker(value, ["a", null!], _ => Box())));
            seen.Add(Record.Exception(() => SwatchPicker(value, ["a", "a"], _ => Box())));
            return Box();
        });

        Assert.Equal(["selected", "items", "swatch"], seen.Take(3).Select(e => Assert.IsType<ArgumentNullException>(e).ParamName));
        Assert.All(seen.Skip(3), e => Assert.Equal("items", Assert.IsType<ArgumentException>(e).ParamName));
    }

    /// <summary>
    /// Each swatch tells assistive technology its place among the swatches, and the picker their number, in a grid too (design §4.4.1,
    /// "Level, place, and count"; Issue #1623).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a" to "f" in 3 columns, "b" disabled.
    ///
    /// Steps:
    /// - Read the picker's count and the places of "a", "b", and "f".
    ///
    /// Expected:
    /// - 6; 1, 2, and 6.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TheSwatchesHaveTheirPlaces()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create<string?>("a"), ["a", "b", "c", "d", "e", "f"], disabled: "b", columns: 3);

        int PlaceOf(string name) => scene.App.AccessibilityOf(scene.SwatchOf(name)).PositionInSet;

        Assert.Equal(6, scene.App.AccessibilityOf(scene.Picker).SizeOfSet);
        Assert.Equal((1, 2, 6), (PlaceOf("a"), PlaceOf("b"), PlaceOf("f")));
    }

    /// <summary>
    /// A choice does not count the places again: the count takes work for each swatch, and a choice moves none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a" to "f", "a" chosen and focused, settled; the place of "a" is written over with 9, which a new count would put back to 1.
    ///
    /// Steps:
    /// - Press Right, and settle.
    ///
    /// Expected:
    /// - "b" is chosen; the place of "a" is still 9.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_AChoice_DoesNotCountThePlacesAgain()
    {
        Signal<string?> value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d", "e", "f"], columns: 3);
        _ = scene.App.Focus(scene.SwatchOf("a"));
        _ = scene.App.PumpAndSettle();
        scene.App.Tree.SetAccessibilityPlace(scene.SwatchOf("a").Node, place: 9, count: 0);

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b", value.Peek());
        Assert.Equal(9, scene.App.AccessibilityOf(scene.SwatchOf("a")).PositionInSet);
    }

    /// <summary>
    /// The arrows of a picker in its steady state allocate nothing, with names from NameOf.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Swatches "a" to "f" in 3 columns, named by NameOf, "a" chosen and focused, the accessibility tree made; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press Right, Down, Left, or Up in turn and settle. Count the keys that changed the value.
    ///
    /// Expected:
    /// - No allocation; each key changed the value.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Arrows_AllocateNothing()
    {
        Signal<string?> value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d", "e", "f"], columns: 3, nameOf: n => "Swatch " + n);
        _ = scene.App.Focus(scene.SwatchOf("a"));
        _ = scene.App.AccessibilityTree();
        Key[] keys = [Key.Right, Key.Down, Key.Left, Key.Up];
        int changed = 0;

        void Arrow(int i)
        {
            string? before = value.Peek();
            _ = scene.App.Keyboard.Press(keys[i & 3]);
            _ = scene.App.PumpAndSettle();
            changed += value.Peek() != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Arrow(i);
        }

        changed = 0;
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        Assert.Equal(runs, changed);
    }

    // A picker after a focusable box, with a focusable box after it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _swatches;

        private Scene(HeadlessApp app, Element before, Element picker, Element after, Dictionary<string, Element> swatches) =>
            (App, Before, Picker, After, _swatches) = (app, before, picker, after, swatches);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element Picker { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(
            Signal<string?> value,
            string[]? names = null,
            string? disabled = null,
            int columns = 0,
            Func<string, string>? nameOf = null
        )
        {
            names ??= ["a", "b", "c"];
            var swatches = new Dictionary<string, Element>();
            Element before = default;
            Element picker = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                before = Box().Width(20).Height(20).Focusable();
                picker = SwatchPicker(
                    value,
                    names,
                    _ => Box().Width(20).Height(20),
                    new SwatchPickerOptions<string>
                    {
                        Columns = columns,
                        Enabled = disabled is null ? null : n => n != disabled,
                        NameOf = nameOf,
                    }
                );
                after = Box().Width(20).Height(20).Focusable();
                return Column(before, picker, after);
            });
            _ = app.PumpAndSettle();

            // The swatches are the picker's children, in the order of the names.
            UiTree tree = app.Tree;
            NodeHandle child = tree.Nodes.GetRef(picker.Node).FirstChild;
            foreach (string name in names)
            {
                swatches[name] = new Element(tree, child);
                child = tree.Nodes.GetRef(child).NextSibling;
            }

            return new Scene(app, before, picker, after, swatches);
        }

        public Element SwatchOf(string name) => _swatches[name];

        public string FocusedName() => _swatches.First(s => s.Value.Node == App.Tree.MainWindow.Focus.Focused).Key;

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
