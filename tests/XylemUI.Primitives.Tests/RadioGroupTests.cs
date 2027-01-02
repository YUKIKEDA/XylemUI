using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The radio group (row B2a, design §13.1, "The selection group", "RadioGroup") in a headless window: where Tab enters it, the
// arrows with and without Control, Space and the press, a value no radio has, the group's type of value, its disabled state, the
// order of Tab inside it, radios made after it, and what assistive technology reads. Each radio holds a 20 × 20 box; a focusable
// box comes before the group.
public sealed class RadioGroupTests
{
    private static readonly string[] Abc = ["a", "b", "c"];

    private enum Size
    {
        Small,
        Medium,
        Large,
    }

    /// <summary>
    /// Tab stops once in the group: at the chosen radio; with none chosen, at the first that can take the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three scenes of radios "a", "b", "c" after a focusable box, with a box after the group: "b" chosen; none chosen; none chosen
    ///   and "a" disabled.
    ///
    /// Steps:
    /// - In each, focus the first box and press Tab, read the focus; press Tab again, read the focus.
    ///
    /// Expected:
    /// - "b", then the box after; "a", then the box after; "b", then the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_EntersAtTheChosenRadio_OrTheFirstEnabled()
    {
        foreach (
            (string? chosen, string? disabled, string expected) in new (string?, string?, string)[]
            {
                ("b", null, "b"),
                (null, null, "a"),
                (null, "a", "b"),
            }
        )
        {
            await using Scene scene = await Scene.StartAsync(Signal.Create(chosen), disabled: disabled);
            _ = scene.App.Focus(scene.Before);

            _ = scene.App.Keyboard.Press(Key.Tab);
            NodeHandle entered = scene.App.Tree.MainWindow.Focus.Focused;
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();

            Assert.Equal(scene.RadioOf(expected).Node, entered);
            Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
        }
    }

    /// <summary>
    /// The right and the down arrow move to the radio after and choose it, the left and the up arrow to the one before, past a
    /// disabled radio and round the ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c", "d" with "c" disabled, "a" chosen and focused.
    ///
    /// Steps:
    /// - Right, Down, Right, Left, Up, Up. Read the value and the focus after each.
    ///
    /// Expected:
    /// - "b", "d", "a", "d", "b", "a", each focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_ChooseTheNextEnabledRadio_RoundTheEnds()
    {
        var value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d"], disabled: "c");
        _ = scene.App.Focus(scene.RadioOf("a"));
        var seen = new List<(string?, bool)>();

        foreach (Key key in new[] { Key.Right, Key.Down, Key.Right, Key.Left, Key.Up, Key.Up })
        {
            _ = scene.App.Keyboard.Press(key);
            seen.Add((value.Get(), scene.App.Tree.MainWindow.Focus.Focused == scene.RadioOf(value.Peek()!).Node));
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal([("b", true), ("d", true), ("a", true), ("d", true), ("b", true), ("a", true)], seen);
    }

    /// <summary>
    /// With Control, the arrows move the focus only, round the ends; Space then chooses the focused radio at its up, and a press on the
    /// chosen radio keeps it chosen. Enter is not the radio's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c", "a" chosen and focused.
    ///
    /// Steps:
    /// - Control and Right; read the value and the focus. Control and Left twice; read them. Control and Down; read them. Control and
    ///   Up twice; read them. Focus "c". Enter; read the value. Space down; read the value; Space up; read it. Click "c" twice; read
    ///   the value.
    ///
    /// Expected:
    /// - "a" with "b" focused; "a" with "c" focused; "a" with "a" focused; "a" with "b" focused; "a" after Enter; "a" while Space is down, "c" after its up; "c".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlArrows_MoveTheFocusOnly_AndSpaceChooses()
    {
        var value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value);
        _ = scene.App.Focus(scene.RadioOf("a"));

        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Control);
        (string?, NodeHandle) afterRight = (value.Get(), scene.App.Tree.MainWindow.Focus.Focused);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Control);
        (string?, NodeHandle) afterLeft = (value.Get(), scene.App.Tree.MainWindow.Focus.Focused);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Control);
        (string?, NodeHandle) afterDown = (value.Get(), scene.App.Tree.MainWindow.Focus.Focused);
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        (string?, NodeHandle) afterUp = (value.Get(), scene.App.Tree.MainWindow.Focus.Focused);
        _ = scene.App.Focus(scene.RadioOf("c"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        string? afterEnter = value.Get();
        _ = scene.App.Keyboard.Down(Key.Space);
        string? spaceDown = value.Get();
        _ = scene.App.Keyboard.Up(Key.Space);
        string? spaceUp = value.Get();
        scene.App.Pointer.Click(scene.RadioOf("c"));
        scene.App.Pointer.Click(scene.RadioOf("c"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", scene.RadioOf("b").Node), afterRight);
        Assert.Equal(("a", scene.RadioOf("c").Node), afterLeft);
        Assert.Equal(("a", scene.RadioOf("a").Node), afterDown);
        Assert.Equal(("a", scene.RadioOf("b").Node), afterUp);
        Assert.Equal(("a", "a", "c"), (afterEnter, spaceDown, spaceUp));
        Assert.Equal("c", value.Get());
    }

    /// <summary>
    /// A radio that cannot take the focus is no stop of Tab and is passed by the arrows, whether an ancestor inside the group disables
    /// it or the app disables it after the group is made; enabled again, it is the stop again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scenes of radios "a", "b", "c", none chosen: "a" in a disabled box inside the group; "a" with nothing disabled.
    ///
    /// Steps:
    /// - First scene: focus the box before, Tab, read the focus; Left, read the value.
    /// - Second scene: disable "a" with <c>.Disabled(true)</c> and settle; focus the box before, Tab, read the focus. Enable "a" and
    ///   settle; focus the box before, Tab, read the focus.
    ///
    /// Expected:
    /// - First: "b" focused; "c" (round the end, past "a").
    /// - Second: "b" focused while "a" is disabled; "a" focused after it is enabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RadioThatCannotTakeTheFocus_IsNoStop_ByAnAncestorOrLater()
    {
        var first = Signal.Create<string?>(null);
        await using (Scene scene = await Scene.StartAsync(first, disabledParent: "a"))
        {
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.Keyboard.Press(Key.Tab);
            NodeHandle entered = scene.App.Tree.MainWindow.Focus.Focused;
            _ = scene.App.Keyboard.Press(Key.Left);
            _ = scene.App.PumpAndSettle();

            Assert.Equal(scene.RadioOf("b").Node, entered);
            Assert.Equal("c", first.Get());
        }

        await using Scene later = await Scene.StartAsync(Signal.Create<string?>(null));
        NodeHandle Enter()
        {
            _ = later.App.Focus(later.Before);
            _ = later.App.Keyboard.Press(Key.Tab);
            return later.App.Tree.MainWindow.Focus.Focused;
        }

        _ = later.RadioOf("a").Disabled(true);
        _ = later.App.PumpAndSettle();
        NodeHandle whileDisabled = Enter();
        _ = later.RadioOf("a").Disabled(false);
        _ = later.App.PumpAndSettle();
        NodeHandle enabledAgain = Enter();
        _ = later.App.PumpAndSettle();

        Assert.Equal(later.RadioOf("b").Node, whileDisabled);
        Assert.Equal(later.RadioOf("a").Node, enabledAgain);
    }

    /// <summary>
    /// A hidden radio is no stop of Tab, even when it is the chosen one, so that Tab still enters the group; shown again, it is the
    /// stop again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c", "a" chosen.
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
    public async Task HiddenRadio_IsNoStop_EvenWhenChosen()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create<string?>("a"));
        Element a = scene.RadioOf("a");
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

        Assert.Equal(scene.RadioOf("b").Node, whileHidden);
        Assert.Equal(scene.After.Node, next);
        Assert.Equal(a.Node, shownAgain);
    }

    /// <summary>
    /// A value no radio has leaves every radio unchecked and the signal as the app wrote it; the arrows go on from the focused radio.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c", "b" chosen.
    ///
    /// Steps:
    /// - Set the value to "z"; settle; read each radio's checked state and the value. Focus "a"; Right; read the value.
    ///
    /// Expected:
    /// - None checked, the value "z"; then "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueOfNoRadio_ChecksNone_AndKeepsTheSignal()
    {
        var value = Signal.Create<string?>("b");
        await using Scene scene = await Scene.StartAsync(value);

        value.Set("z");
        _ = scene.App.PumpAndSettle();
        bool[] checkedStates = [.. Abc.Select(scene.IsChecked)];
        string? kept = value.Get();
        _ = scene.App.Focus(scene.RadioOf("a"));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([false, false, false], checkedStates);
        Assert.Equal("z", kept);
        Assert.Equal("b", value.Get());
    }

    /// <summary>
    /// A radio with no group of its type of value around it throws when it is made, a group of another type included: the root
    /// function throws, which is reported, and the window shows the error node (design §2.2.2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root that makes a radio of a string with no group, and one that makes it in a group of an enum.
    ///
    /// Steps:
    /// - Start each; take the reports.
    ///
    /// Expected:
    /// - Each start reports one InvalidOperationException with the source Build.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Radio_OutsideAGroupOfItsType_IsReported()
    {
        Func<Element>[] roots = [() => Radio("a", Box()), () => RadioGroup(Signal.Create<Size?>(null), () => Column(Radio("a", Box())))];
        foreach (Func<Element> root in roots)
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(root);
            ErrorReport report = Assert.Single(app.TakeExceptions());
            Assert.Equal(ExceptionSource.Build, report.Source);
            Assert.IsType<InvalidOperationException>(report.Exception);
        }
    }

    /// <summary>
    /// A group of an enum takes a nullable signal: nothing is chosen at first, a press chooses, and the arrows go on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group of a Signal&lt;Size?&gt; at null, with a radio for each size.
    ///
    /// Steps:
    /// - Read the checked states. Click Medium; read the value. Right; read the value.
    ///
    /// Expected:
    /// - None checked; Medium; Large.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupOfAValueType_TakesANullableSignal()
    {
        var value = Signal.Create<Size?>(null);
        var radios = new Dictionary<Size, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RadioGroup(value, () => Row([.. Enum.GetValues<Size>().Select(s => radios[s] = Radio(s, Content()))]))
        );
        _ = app.PumpAndSettle();

        bool anyChecked = radios.Values.Any(r => (app.Tree.Nodes.GetRef(r.Node).Pseudo & PseudoState.Checked) != 0);
        app.Pointer.Click(radios[Size.Medium]);
        Size? clicked = value.Get();
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();

        Assert.False(anyChecked);
        Assert.Equal(Size.Medium, clicked);
        Assert.Equal(Size.Large, value.Get());
    }

    /// <summary>
    /// A disabled group disables its radios: they are disabled, a press chooses none, and Tab passes the group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c" in a disabled group, none chosen, between two focusable boxes.
    ///
    /// Steps:
    /// - Read each radio's disabled state; click "b"; focus the first box and press Tab.
    ///
    /// Expected:
    /// - All disabled; the value still null; the box after focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisabledGroup_DisablesItsRadios()
    {
        var value = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(value, groupDisabled: true);

        bool[] disabled = [.. Abc.Select(n => (scene.App.Tree.Nodes.GetRef(scene.RadioOf(n).Node).Pseudo & PseudoState.Disabled) != 0)];
        scene.App.Pointer.Click(scene.RadioOf("b"));
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([true, true, true], disabled);
        Assert.Null(value.Get());
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The arrows follow the order of Tab inside the group: the Tab index first, the order of the tree for the same index; Tab enters
    /// at the first of that order when none is chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c" in the tree's order, with Tab indexes 0, 1, 0; none chosen.
    ///
    /// Steps:
    /// - Focus the box before and press Tab; read the focus. Right three times; read the value after each.
    ///
    /// Expected:
    /// - "a" focused; "c", "b", "a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_FollowTheTabOrder_InsideTheGroup()
    {
        var value = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(value, tabIndexes: [0, 1, 0]);
        _ = scene.App.Focus(scene.Before);

        _ = scene.App.Keyboard.Press(Key.Tab);
        NodeHandle entered = scene.App.Tree.MainWindow.Focus.Focused;
        var seen = new List<string?>();
        for (int i = 0; i < 3; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Right);
            seen.Add(value.Get());
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal(scene.RadioOf("a").Node, entered);
        Assert.Equal(["c", "b", "a"], seen);
    }

    /// <summary>
    /// A radio made after the group, by a <c>For</c> in its content, finds the group: it shows the chosen value and takes the arrows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group whose content is a column with a For of the items "a", "b"; the value "c".
    ///
    /// Steps:
    /// - Set the items to "a", "b", "c"; settle; read the new radio's checked state. Focus it; Right; read the value.
    ///
    /// Expected:
    /// - Checked; "a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RadioMadeLater_FindsTheGroup()
    {
        var value = Signal.Create<string?>("c");
        var items = Signal.Create<IReadOnlyList<string>>(["a", "b"]);
        var radios = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            RadioGroup(value, () => Column().For(items, s => s, item => radios[item.Get()] = Radio(item.Get(), Content())))
        );
        _ = app.PumpAndSettle();

        items.Set(["a", "b", "c"]);
        _ = app.PumpAndSettle();
        bool isChecked = (app.Tree.Nodes.GetRef(radios["c"].Node).Pseudo & PseudoState.Checked) != 0;
        _ = app.Focus(radios["c"]);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();

        Assert.True(isChecked);
        Assert.Equal("a", value.Get());
    }

    /// <summary>
    /// Assistive technology reads a radio group with its orientation, and radio buttons, the chosen one checked; the checked
    /// pseudo-state is on the chosen radio only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c" in a group of Orientation Vertical, "b" chosen.
    ///
    /// Steps:
    /// - Read the group's node and each radio's node and checked state.
    ///
    /// Expected:
    /// - RadioGroup, Vertical; RadioButton each, Checked on "b" alone, the pseudo-state on "b" alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_GroupAndRadios()
    {
        var value = Signal.Create<string?>("b");
        await using Scene scene = await Scene.StartAsync(value, orientation: SemanticsOrientation.Vertical);

        AccessibilityNodeInfo group = scene.App.AccessibilityOf(scene.Group);
        var radios = Abc.Select(n =>
                (scene.App.AccessibilityOf(scene.RadioOf(n)).Role, scene.App.AccessibilityOf(scene.RadioOf(n)).States, scene.IsChecked(n))
            )
            .ToArray();

        Assert.Equal((SemanticsRole.RadioGroup, SemanticsOrientation.Vertical), (group.Role, group.Orientation));
        Assert.Equal(
            [
                (SemanticsRole.RadioButton, SemanticsStates.None, false),
                (SemanticsRole.RadioButton, SemanticsStates.Checked, true),
                (SemanticsRole.RadioButton, SemanticsStates.None, false),
            ],
            radios
        );
    }

    /// <summary>
    /// Each radio tells assistive technology its place among the radios that show, and the group their number, which follow the radios
    /// put in, taken out, and hidden (design §4.4.1, "Level, place, and count"; Issue #1623).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b" (disabled), and "c" in a group, "c" chosen; a signal hides "a", and one puts "d" in after "c".
    ///
    /// Steps:
    /// - Read the group's count and the radios' places; put "d" in; hide "a"; take "d" out; read them after each.
    ///
    /// Expected:
    /// - 3 and 1, 2, 3; 4 and 1, 2, 3, 4; 3 and 1, 2, 3; 2 and 1, 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TheRadiosPlaces_AreAmongTheRadiosThatShow()
    {
        var shown = Signal.Create(Visibility.Visible);
        var more = Signal.Create(false);
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            group = RadioGroup(Signal.Create<string?>("c"), () =>
                Column(
                    Radio("a", Content()).Visibility(shown),
                    Radio("b", Content(), enabled: false),
                    Radio("c", Content()),
                    Show(more, () => Radio("d", Content()))
                )
            )
        );

        string Read()
        {
            _ = app.PumpAndSettle();
            IEnumerable<int> places = app.FindByRole(SemanticsRole.RadioButton).Select(radio => app.AccessibilityOf(radio).PositionInSet);
            return app.AccessibilityOf(group).SizeOfSet + ": " + string.Join(' ', places);
        }

        string first = Read();
        more.Set(true);
        string added = Read();
        shown.Set(Visibility.Hidden);
        string hidden = Read();
        more.Set(false);
        string removed = Read();

        Assert.Equal(["3: 1 2 3", "4: 1 2 3 4", "3: 1 2 3", "2: 1 2"], [first, added, hidden, removed]);
    }

    /// <summary>
    /// A radio left out of the accessibility tree by the app is not counted, from the time it is left out to the time it is back; and
    /// the app's own count of the group wins over the one counted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", and "c" in a group, "c" chosen; a signal gives the information of "a", and another the group's.
    ///
    /// Steps:
    /// - Read the group's count and the radios' places; leave "a" out; put it back; give the group a <c>SizeOfSet</c> of 9.
    ///
    /// Expected:
    /// - 3 and 1, 2, 3; 2 and 1, 2; 3 and 1, 2, 3; 9 and 1, 2, 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ARadioLeftOut_IsNotCounted_AndTheAppsCountWins()
    {
        var left = Signal.Create(new AccessibilityInfo());
        var given = Signal.Create(new AccessibilityInfo());
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            group = RadioGroup(Signal.Create<string?>("c"), () =>
                    Column(Radio("a", Content()).Accessible(left), Radio("b", Content()), Radio("c", Content()))
                )
                .Accessible(given)
        );

        string Read()
        {
            _ = app.PumpAndSettle();
            IEnumerable<int> places = app.FindByRole(SemanticsRole.RadioButton).Select(radio => app.AccessibilityOf(radio).PositionInSet);
            return app.AccessibilityOf(group).SizeOfSet + ": " + string.Join(' ', places);
        }

        string first = Read();
        left.Set(new AccessibilityInfo { Excluded = true });
        string without = Read();
        left.Set(new AccessibilityInfo());
        string back = Read();
        given.Set(new AccessibilityInfo { SizeOfSet = 9 });
        string app9 = Read();

        Assert.Equal(["3: 1 2 3", "2: 1 2", "3: 1 2 3", "9: 1 2 3"], [first, without, back, app9]);
    }

    /// <summary>
    /// A choice does not count the places again: the count takes work for each radio, and a choice moves none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a" to "d", "a" chosen and focused, settled; the place of "a" is written over with 9, which a new count would put back to 1.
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
        var value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d"]);
        _ = scene.App.Focus(scene.RadioOf("a"));
        _ = scene.App.PumpAndSettle();
        scene.App.Tree.SetAccessibilityPlace(scene.RadioOf("a").Node, place: 9, count: 0);

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b", value.Peek());
        Assert.Equal(9, scene.App.AccessibilityOf(scene.RadioOf("a")).PositionInSet);
    }

    /// <summary>
    /// The places are counted again when a node of the group changes, and not when one outside it does: a list that scrolls beside the
    /// group costs it nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group inside a group: "a" and "b", and the inner "x" and "y"; a box beside them that a signal shows; settled. The places of
    ///   "a" and "x" are written over with 9, which a new count would put back to 1.
    ///
    /// Steps:
    /// - Put the box in; hide "y"; hide "b". Read the places of "a" and "x" after each.
    ///
    /// Expected:
    /// - 9 and 9; 9 and 1; 1 and 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_AChangeOutsideTheGroup_DoesNotCountThePlacesAgain()
    {
        var beside = Signal.Create(false);
        var showB = Signal.Create(Visibility.Visible);
        var showY = Signal.Create(Visibility.Visible);
        Element a = default;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                RadioGroup(Signal.Create<string?>("a"), () =>
                    Column(
                        a = Radio("a", Content()),
                        RadioGroup(Signal.Create<string?>("x"), () => Column(x = Radio("x", Content()), Radio("y", Content()).Visibility(showY))),
                        Radio("b", Content()).Visibility(showB)
                    )
                ),
                Show(beside, () => Content().Focusable())
            )
        );
        _ = app.PumpAndSettle();
        app.Tree.SetAccessibilityPlace(a.Node, place: 9, count: 0);
        app.Tree.SetAccessibilityPlace(x.Node, place: 9, count: 0);

        (int A, int X) Read()
        {
            _ = app.PumpAndSettle();
            return (app.AccessibilityOf(a).PositionInSet, app.AccessibilityOf(x).PositionInSet);
        }

        beside.Set(true);
        (int A, int X) outside = Read();
        showY.Set(Visibility.Hidden);
        (int A, int X) inner = Read();
        showB.Set(Visibility.Hidden);
        (int A, int X) outer = Read();

        Assert.Equal([(9, 9), (9, 1), (1, 1)], [outside, inner, outer]);
    }

    /// <summary>
    /// Counting the places again allocates nothing: a radio hidden and shown, and the radios taken out and put in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a" to "d" in a row; warmed up with the iterations. Nothing has read the accessibility tree: once something has, a radio
    ///   that shows again is a new node of that tree, which allocates.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: hide or show "b" by the iteration's number, take
    ///   the radios out of their row, put them in again, and settle.
    ///
    /// Expected:
    /// - No allocation; at the end "d" is at 4 of 4 with "b" shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_TheRadiosTakenOutAndPutIn_AllocateNothing()
    {
        Element group = default;
        Element row = default;
        Element[] radios = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => group = RadioGroup(Signal.Create<string?>("a"), () =>
            {
                radios = [Radio("a", Content()), Radio("b", Content()), Radio("c", Content()), Radio("d", Content())];
                return row = Row(radios);
            }));
        _ = app.PumpAndSettle();

        void Step(int i)
        {
            app.Tree.SetVisibility(radios[1].Node, (i & 1) == 0 ? Visibility.Hidden : Visibility.Visible);
            app.Tree.DetachChildren(row.Node);
            for (int r = 0; r < radios.Length; r++)
            {
                app.Tree.AppendChild(row.Node, radios[r].Node);
            }

            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        Step(1);
        Assert.Equal((4, 4), (app.AccessibilityOf(radios[3]).PositionInSet, app.AccessibilityOf(group).SizeOfSet));
    }

    /// <summary>
    /// The arrows of a radio group allocate nothing (design §13.1, "The selection group", "What is measured", 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radios "a", "b", "c", "d", "a" chosen and focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Right, or Control and Left by the
    ///   iteration's number, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Arrows_AllocateNothing()
    {
        var value = Signal.Create<string?>("a");
        await using Scene scene = await Scene.StartAsync(value, ["a", "b", "c", "d"]);
        _ = scene.App.Focus(scene.RadioOf("a"));

        void Step(int i)
        {
            _ = (i & 1) == 0 ? scene.App.Keyboard.Press(Key.Right) : scene.App.Keyboard.Press(Key.Left, KeyModifiers.Control);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    private static Element Content() => Box().Width(20).Height(20);

    // A focusable box, a group of string radios in a row, and a focusable box after it, settled.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _radios;

        private Scene(HeadlessApp app, Element before, Element group, Element after, Dictionary<string, Element> radios)
        {
            (App, Before, Group, After, _radios) = (app, before, group, after, radios);
        }

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element Group { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(
            Signal<string?> value,
            string[]? names = null,
            string? disabled = null,
            bool groupDisabled = false,
            int[]? tabIndexes = null,
            SemanticsOrientation orientation = SemanticsOrientation.None,
            string? disabledParent = null
        )
        {
            names ??= ["a", "b", "c"];
            var radios = new Dictionary<string, Element>();
            Element before = default;
            Element group = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                before = Box().Width(20).Height(20).Focusable();
                group = RadioGroup(
                    value,
                    () =>
                        Row([
                            .. names.Select(
                                (n, i) =>
                                {
                                    Element radio = Radio(n, Content(), enabled: n != disabled);
                                    radios[n] = tabIndexes is null ? radio : radio.TabIndex(tabIndexes[i]);
                                    return n == disabledParent ? Box(radio).Disabled(true) : radio;
                                }
                            ),
                        ]),
                    new RadioGroupOptions { Orientation = orientation }
                );
                if (groupDisabled)
                {
                    _ = group.Disabled(true);
                }

                after = Box().Width(20).Height(20).Focusable();
                return Column(before, group, after);
            });
            _ = app.PumpAndSettle();
            return new Scene(app, before, group, after, radios);
        }

        public Element RadioOf(string name) => _radios[name];

        public bool IsChecked(string name) => (App.Tree.Nodes.GetRef(_radios[name].Node).Pseudo & PseudoState.Checked) != 0;

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
