using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The segmented button (row B1, design §13.1, "The button group") in a headless window: its three settings, the press, Space, and
// Enter, the arrows, where Tab stops, a disabled segment, a value the app writes, what assistive technology reads, and its arguments.
// Each segment holds a box of 40 × 20; a focusable box comes before the row and another after it.
public sealed class SegmentedButtonTests
{
    private static readonly string[] Abcd = ["a", "b", "c", "d"];

    /// <summary>
    /// Where one segment is chosen at a time and none is never chosen, a press chooses the segment in place of the one chosen and
    /// focuses it, and a press on the chosen segment keeps it chosen; the chosen segment has the checked pseudo-state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d", one at a time, "a" chosen.
    ///
    /// Steps:
    /// - Click "c"; read; click "c" again; read.
    ///
    /// Expected:
    /// - {c} with "c" checked and focused, the others not checked; {c} again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_Press_ChoosesTheSegment_AndKeepsItChosen()
    {
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "a");
        var seen = new List<string>();

        scene.App.Pointer.Click(scene.Segment("c"));
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        scene.App.Pointer.Click(scene.Segment("c"));
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());

        Assert.Equal(["c checked c focused c", "c checked c focused c"], seen);
    }

    /// <summary>
    /// The set the part writes where one segment is chosen at a time answers as a set of that value, and the empty set it writes
    /// as a set of none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d", one at a time with AllowEmpty, "a" chosen.
    ///
    /// Steps:
    /// - Click "b"; read the set the part wrote against other sets. Click "b" again; read the empty set it wrote.
    ///
    /// Expected:
    /// - {b}: one value, "b", in it and "a" not; a subset of {a, b} and {b}, a proper one only of {a, b}; a superset of {b} and {},
    ///   a proper one only of {}; it overlaps {a, b} and not {a}; it equals {b, b} and not {a, b}.
    /// - Empty: no value; a subset of {} and {a}, a proper one only of {a}; a superset only of {}, a proper one of none; it overlaps
    ///   nothing; it equals {} and not {a}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_TheSetItWrites_AnswersAsASet()
    {
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { AllowEmpty = true }, "a");
        string[] none = [];
        string[] a = ["a"];
        string[] b = ["b"];
        string[] ab = ["a", "b"];
        string[] bb = ["b", "b"];
        static string Read(IReadOnlySet<string> set, string[] other) =>
            $"{(set.IsSubsetOf(other) ? "sub" : "-")}{(set.IsProperSubsetOf(other) ? "<" : "-")}"
            + $"{(set.IsSupersetOf(other) ? "sup" : "-")}{(set.IsProperSupersetOf(other) ? ">" : "-")}"
            + $"{(set.Overlaps(other) ? "o" : "-")}{(set.SetEquals(other) ? "=" : "-")}";

        scene.App.Pointer.Click(scene.Segment("b"));
        _ = scene.App.PumpAndSettle();
        IReadOnlySet<string> one = scene.Selected.Peek();
        scene.App.Pointer.Click(scene.Segment("b"));
        _ = scene.App.PumpAndSettle();
        IReadOnlySet<string> empty = scene.Selected.Peek();

        Assert.Equal((1, "b", true, false), (one.Count, string.Join(",", one), one.Contains("b"), one.Contains("a")));
        Assert.Equal(
            ["sub<--o-", "sub-sup-o=", "--sup>--", "------", "sub-sup-o="],
            [Read(one, ab), Read(one, b), Read(one, none), Read(one, a), Read(one, bb)]
        );
        Assert.Equal((0, string.Empty, false), (empty.Count, string.Join(",", empty), empty.Contains("a")));
        Assert.Equal(["sub-sup--=", "sub<----"], [Read(empty, none), Read(empty, a)]);
    }

    /// <summary>
    /// Where one segment is chosen at a time and none may be chosen, a press on the chosen segment leaves none chosen; where several
    /// can be, a press turns the segment's choice, and the last one chosen stays unless none may be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three scenes of segments "a" to "d" with "a" chosen: one at a time with AllowEmpty; several; several with AllowEmpty.
    ///
    /// Steps:
    /// - One at a time with AllowEmpty: click "a"; read; click "b"; read. Several: click "b"; read; click "a"; read; click "b"; read.
    ///   Several with AllowEmpty: click "a"; read.
    ///
    /// Expected:
    /// - Empty; {b}. {a, b}; {b}; {b}, kept. Empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_TurnsTheChoice_ByTheSettings()
    {
        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { AllowEmpty = true }, "a"))
        {
            scene.App.Pointer.Click(scene.Segment("a"));
            _ = scene.App.PumpAndSettle();
            Assert.Equal(string.Empty, scene.Chosen());
            scene.App.Pointer.Click(scene.Segment("b"));
            _ = scene.App.PumpAndSettle();
            Assert.Equal("b", scene.Chosen());
        }

        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { MultiSelect = true }, "a"))
        {
            var seen = new List<string>();
            foreach (string pressed in new[] { "b", "a", "b" })
            {
                scene.App.Pointer.Click(scene.Segment(pressed));
                _ = scene.App.PumpAndSettle();
                seen.Add(scene.Chosen());
            }

            Assert.Equal(["ab", "b", "b"], seen);
            Assert.Equal("b", scene.Checked());
        }

        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { MultiSelect = true, AllowEmpty = true }, "a"))
        {
            scene.App.Pointer.Click(scene.Segment("a"));
            _ = scene.App.PumpAndSettle();
            Assert.Equal(string.Empty, scene.Chosen());
        }
    }

    /// <summary>
    /// The arrows move to the segment after (right, down) or before (left, up), past a disabled segment and round the ends; where one
    /// is chosen at a time they choose it, with or without AllowEmpty, and where several can be they only move the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d" with "c" disabled, "a" chosen and focused; in three scenes: one at a time; one at a time with AllowEmpty;
    ///   several.
    ///
    /// Steps:
    /// - Right, Down, Right, Left, Up, Up. Read the focus and the chosen values after each.
    ///
    /// Expected:
    /// - The focus "b", "d", "a", "d", "b", "a". One at a time, with and without AllowEmpty: the chosen value follows the focus.
    ///   Several: {a} throughout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveRoundTheEnds_AndChooseOneAtATime()
    {
        Key[] keys = [Key.Right, Key.Down, Key.Right, Key.Left, Key.Up, Key.Up];
        foreach (
            (SegmentedButtonOptions<string> options, string expected) in new (SegmentedButtonOptions<string>, string)[]
            {
                (new(), "b b,d d,a a,d d,b b,a a"),
                (new() { AllowEmpty = true }, "b b,d d,a a,d d,b b,a a"),
                (new() { MultiSelect = true }, "b a,d a,a a,d a,b a,a a"),
            }
        )
        {
            await using Scene scene = await Scene.StartAsync(options with { Enabled = v => v != "c" }, "a");
            _ = scene.App.Focus(scene.Segment("a"));
            var seen = new List<string>();
            foreach (Key key in keys)
            {
                Assert.True(scene.App.Keyboard.Press(key));
                _ = scene.App.PumpAndSettle();
                seen.Add($"{scene.Focused()} {scene.Chosen()}");
            }

            Assert.Equal(expected, string.Join(",", seen));
        }
    }

    /// <summary>
    /// Where several can be chosen, Space turns the focused segment's choice at its up; where one is chosen at a time, Space chooses
    /// it. Enter is not a segment's, nor is Space with a modifier, nor an arrow with one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scenes of segments "a" to "d" with "a" chosen and "b" focused: several; one at a time.
    ///
    /// Steps:
    /// - Several: down of Space; read; up of Space; read; Space again; read. Down of Enter; Shift+Space; Control+Right. One at a
    ///   time: Space; read; down of Enter.
    ///
    /// Expected:
    /// - {a}; {a, b}; {a}. Enter, Shift+Space, and Control+Right are not handled, and the focus stays on "b". {b}; Enter not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Space_TurnsTheFocusedSegment_AndEnterGoesOn()
    {
        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { MultiSelect = true }, "a"))
        {
            _ = scene.App.Focus(scene.Segment("b"));
            var seen = new List<string>();

            _ = scene.App.Keyboard.Down(Key.Space);
            seen.Add(scene.Chosen());
            _ = scene.App.Keyboard.Up(Key.Space);
            seen.Add(scene.Chosen());
            _ = scene.App.Keyboard.Press(Key.Space);
            seen.Add(scene.Chosen());
            bool enter = scene.App.Keyboard.Down(Key.Enter);
            bool shiftSpace = scene.App.Keyboard.Press(Key.Space, KeyModifiers.Shift);
            bool controlRight = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Control);
            _ = scene.App.PumpAndSettle();

            Assert.Equal(["a", "ab", "a"], seen);
            Assert.False(enter);
            Assert.False(shiftSpace);
            Assert.False(controlRight);
            Assert.Equal("b", scene.Focused());
        }

        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "a"))
        {
            _ = scene.App.Focus(scene.Segment("b"));
            _ = scene.App.Keyboard.Press(Key.Space);
            string chosen = scene.Chosen();
            bool enter = scene.App.Keyboard.Down(Key.Enter);
            _ = scene.App.PumpAndSettle();

            Assert.Equal("b", chosen);
            Assert.False(enter);
        }
    }

    /// <summary>
    /// Tab stops once in the row: where one is chosen at a time, at the chosen segment, or the first enabled one with none chosen or
    /// the chosen one disabled; where several can be, at the segment focused last, else the first enabled one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Scenes of segments "a" to "d" after a focusable box, with a box after the row: one at a time with "c" chosen; one at a time
    ///   with AllowEmpty and none chosen; one at a time with "c" chosen and disabled; several with "b" and "c" chosen.
    ///
    /// Steps:
    /// - In each, focus the first box, press Tab, and read the focus; press Tab and read it. In the scene of several, then click "d",
    ///   focus the first box, press Tab, and read the focus.
    ///
    /// Expected:
    /// - "c", then the box after; "a", then the box after; "a", then the box after; "a", then the box after; then "d".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsAtTheChosenOrTheLastFocusedSegment()
    {
        foreach (
            (SegmentedButtonOptions<string> options, string chosen, string expected) in new (SegmentedButtonOptions<string>, string, string)[]
            {
                (new(), "c", "c"),
                (new() { AllowEmpty = true }, string.Empty, "a"),
                (new() { Enabled = v => v != "c" }, "c", "a"),
                (new() { MultiSelect = true }, "bc", "a"),
            }
        )
        {
            await using Scene scene = await Scene.StartAsync(options, chosen);
            _ = scene.App.Focus(scene.Before);

            _ = scene.App.Keyboard.Press(Key.Tab);
            string entered = scene.Focused();
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();

            Assert.Equal(expected, entered);
            Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
            if (options.MultiSelect)
            {
                scene.App.Pointer.Click(scene.Segment("d"));
                _ = scene.App.PumpAndSettle();
                _ = scene.App.Focus(scene.Before);
                _ = scene.App.Keyboard.Press(Key.Tab);
                _ = scene.App.PumpAndSettle();
                Assert.Equal("d", scene.Focused());
            }
        }
    }

    /// <summary>
    /// A hidden segment is no stop of Tab, even when it is the chosen one, so that Tab still enters the row; shown again, it is the
    /// stop again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d", one at a time, "a" chosen.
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
    public async Task HiddenSegment_IsNoStop_EvenWhenChosen()
    {
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "a");
        Element a = scene.Segment("a");
        string Enter()
        {
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.Keyboard.Press(Key.Tab);
            return scene.Focused();
        }

        scene.App.Tree.SetStyle(a.Node, scene.App.Tree.Nodes.GetRef(a.Node).Layout.Style with { Hidden = true });
        _ = scene.App.PumpAndSettle();
        string whileHidden = Enter();
        _ = scene.App.Keyboard.Press(Key.Tab);
        NodeHandle next = scene.App.Tree.MainWindow.Focus.Focused;
        scene.App.Tree.SetStyle(a.Node, scene.App.Tree.Nodes.GetRef(a.Node).Layout.Style with { Hidden = false });
        _ = scene.App.PumpAndSettle();
        string shownAgain = Enter();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b", whileHidden);
        Assert.Equal(scene.After.Node, next);
        Assert.Equal("a", shownAgain);
    }

    /// <summary>
    /// Shift+Tab stops at the same segment as Tab; where several can be chosen, the stop follows the segment the arrows focused last,
    /// in both directions.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d" between two focusable boxes: one at a time with "c" chosen; several with none focused yet and "b" chosen.
    ///
    /// Steps:
    /// - One at a time: focus the box after, press Shift+Tab, read; Shift+Tab, read.
    /// - Several: focus the box before; Tab, read; Right, read; Tab; Shift+Tab, read; Right; Shift+Tab; Tab, read.
    ///
    /// Expected:
    /// - "c", then the box before. "a"; "b"; "b" again from the box after; "c" again from the box before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftTab_StopsAtTheSameSegment_AndTheStopFollowsTheArrows()
    {
        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "c"))
        {
            _ = scene.App.Focus(scene.After);
            _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            _ = scene.App.PumpAndSettle();
            string entered = scene.Focused();
            _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            _ = scene.App.PumpAndSettle();

            Assert.Equal("c", entered);
            Assert.Equal(scene.Before.Node, scene.App.Tree.MainWindow.Focus.Focused);
        }

        await using (Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { MultiSelect = true }, "b"))
        {
            HeadlessApp app = scene.App;
            var seen = new List<string>();
            void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
            {
                _ = app.Keyboard.Press(key, modifiers);
                _ = app.PumpAndSettle();
            }

            _ = app.Focus(scene.Before);
            Press(Key.Tab);
            seen.Add(scene.Focused());
            Press(Key.Right);
            seen.Add(scene.Focused());
            Press(Key.Tab);
            Press(Key.Tab, KeyModifiers.Shift);
            seen.Add(scene.Focused());
            Press(Key.Right);
            Press(Key.Tab, KeyModifiers.Shift);
            Press(Key.Tab);
            seen.Add(scene.Focused());

            Assert.Equal(["a", "b", "b", "c"], seen);
        }
    }

    /// <summary>
    /// An arrow on a focusable node inside a segment's content is not the segmented button's: it goes on to the ancestors and moves
    /// nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" and "b", one at a time, "a" chosen; the content of "a" holds a focusable box.
    ///
    /// Steps:
    /// - Focus the box inside "a"; press Right; read whether it was handled, the focus, and the value.
    ///
    /// Expected:
    /// - Not handled; the focus stays on the box inside; {a}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrow_OnANodeInsideASegment_GoesOnToTheAncestors()
    {
        var selected = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a" });
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => SegmentedButton(selected, ["a", "b"], v =>
            {
                if (v != "a")
                {
                    return Box().Width(40).Height(20);
                }

                inner = Box().Width(20).Height(20).Focusable();
                return Box(inner).Width(40).Height(20);
            }));
        _ = app.PumpAndSettle();

        Assert.True(app.Focus(inner));
        bool handled = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();

        Assert.False(handled);
        Assert.Equal(inner.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.Equal(["a"], selected.Peek());
    }

    /// <summary>
    /// Where one segment is chosen at a time, a press on a chosen segment of a set of several values that the app wrote leaves that
    /// segment alone chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d", one at a time, the app's set {a, c}.
    ///
    /// Steps:
    /// - Click "c"; read.
    ///
    /// Expected:
    /// - {c}, "c" checked and focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_PressOnASetOfSeveral_LeavesThePressedSegment()
    {
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "ac");

        scene.App.Pointer.Click(scene.Segment("c"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal("c checked c focused c", scene.State());
    }

    /// <summary>
    /// A set the app writes moves the checked state and the stop of Tab; a segment that its function of enabling disables, by a
    /// signal it reads, takes no focus and is passed by the arrows; enabled again, it takes them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d", one at a time, "a" chosen; "b" enabled while a signal is true.
    ///
    /// Steps:
    /// - Write {d}; read the checked segments and the stop of Tab. Write false to the signal; focus "a"; Right; read the focus. Write
    ///   true; focus "a"; Right; read the focus.
    ///
    /// Expected:
    /// - "d" checked and the stop; "c" after Right past the disabled "b"; "b" once it is enabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppValues_MoveTheChoice_AndTheEnablingFollowsItsSignal()
    {
        var bEnabled = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string> { Enabled = v => v != "b" || bEnabled.Get() }, "a");

        scene.Selected.Set(new HashSet<string> { "d" });
        _ = scene.App.PumpAndSettle();
        string checkedNow = scene.Checked();
        bool stop = scene.App.Tree.Nodes.GetRef(scene.Segment("d").Node).Input!.TabStop;
        bEnabled.Set(false);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Segment("a"));
        _ = scene.App.Keyboard.Press(Key.Right);
        string pastDisabled = scene.Focused();
        bEnabled.Set(true);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Segment("a"));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("d", checkedNow);
        Assert.True(stop);
        Assert.Equal("c", pastDisabled);
        Assert.Equal("b", scene.Focused());
    }

    /// <summary>
    /// Assistive technology reads a radio group of radio buttons where one is chosen at a time and none is never chosen; a toolbar of
    /// buttons that can be checked where several can be or none may be chosen. Both lie in a row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three scenes of segments "a" to "d" with "a" chosen: one at a time; one at a time with AllowEmpty; several.
    ///
    /// Steps:
    /// - Read the row, "a", and "b" in each.
    ///
    /// Expected:
    /// - A horizontal radio group of 4, "a" a checked radio button, the first, "b" a radio button with no state, the second; a
    ///   horizontal toolbar, "a" a checked button that can be checked, "b" a button that can be checked, with no count and no places,
    ///   in the other two.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_IsARadioGroup_OrAToolbar()
    {
        foreach (
            (SegmentedButtonOptions<string> options, SemanticsRole row, SemanticsRole item, SemanticsStates off) in new (
                SegmentedButtonOptions<string>,
                SemanticsRole,
                SemanticsRole,
                SemanticsStates
            )[]
            {
                (new(), SemanticsRole.RadioGroup, SemanticsRole.RadioButton, SemanticsStates.None),
                (new() { AllowEmpty = true }, SemanticsRole.Toolbar, SemanticsRole.Button, SemanticsStates.Checkable),
                (new() { MultiSelect = true }, SemanticsRole.Toolbar, SemanticsRole.Button, SemanticsStates.Checkable),
            }
        )
        {
            await using Scene scene = await Scene.StartAsync(options, "a");
            AccessibilityNodeInfo group = scene.App.AccessibilityOf(scene.Row);
            AccessibilityNodeInfo a = scene.App.AccessibilityOf(scene.Segment("a"));
            AccessibilityNodeInfo b = scene.App.AccessibilityOf(scene.Segment("b"));

            Assert.Equal((row, SemanticsOrientation.Horizontal), (group.Role, group.Orientation));
            Assert.Equal((item, off | SemanticsStates.Checked), (a.Role, a.States));
            Assert.Equal((item, off), (b.Role, b.States));
            Assert.Equal(row == SemanticsRole.RadioGroup ? (4, 1, 2) : (0, 0, 0), (group.SizeOfSet, a.PositionInSet, b.PositionInSet));
        }
    }

    /// <summary>
    /// The segmented button refuses null arguments, no segment, and two segments of the same value (design §13.1, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - In an app's root function, make segmented buttons with a null signal, list, or function; with no segment; with "a" twice.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> three times; <see cref="ArgumentException"/> that is not one twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SegmentedButton_BadArguments_Throw()
    {
        var selected = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        Func<Element>[] parts =
        [
            () => SegmentedButton<string>(null!, Abcd, _ => Box()),
            () => SegmentedButton(selected, null!, _ => Box()),
            () => SegmentedButton(selected, Abcd, null!),
            () => SegmentedButton(selected, [], _ => Box()),
            () => SegmentedButton(selected, ["a", "b", "a"], _ => Box()),
        ];
        int nulls = 0;
        int others = 0;

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            foreach (Func<Element> part in parts)
            {
                try
                {
                    _ = part();
                }
                catch (ArgumentNullException)
                {
                    nulls++;
                }
                catch (ArgumentException)
                {
                    others++;
                }
            }

            return Box();
        });

        Assert.Equal((3, 2), (nulls, others));
    }

    /// <summary>
    /// A choice does not count the places again: the count takes work for each segment, and a choice moves none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d", "a" chosen and focused, settled; the place of "a" is written over with 9, which a new count would put back to 1.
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
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "a");
        _ = scene.App.Focus(scene.Segment("a"));
        _ = scene.App.PumpAndSettle();
        scene.App.Tree.SetAccessibilityPlace(scene.Segment("a").Node, place: 9, count: 0);

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b", scene.Chosen());
        Assert.Equal(9, scene.App.AccessibilityOf(scene.Segment("a")).PositionInSet);
    }

    /// <summary>
    /// The arrows of a segmented button of one choice allocate nothing: the set of each value is made once (design §13.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segments "a" to "d" with one chosen, "a" focused, the accessibility tree made; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press Right or Left in turn and settle. Count the keys that changed the value.
    ///
    /// Expected:
    /// - No allocation; each key changed the value.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Arrows_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(new SegmentedButtonOptions<string>(), "a");
        _ = scene.App.Focus(scene.Segment("a"));
        _ = scene.App.AccessibilityTree();
        int changed = 0;

        void Arrow(int i)
        {
            IReadOnlySet<string> before = scene.Selected.Peek();
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? Key.Right : Key.Left);
            _ = scene.App.PumpAndSettle();
            changed += ReferenceEquals(scene.Selected.Peek(), before) ? 0 : 1;
        }

        for (int i = 0; i < 200; i++)
        {
            Arrow(i);
        }

        changed = 0;
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        Assert.Equal(runs, changed);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _segments = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlySet<string>> Selected { get; private set; } = null!;

        public Element Row { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        // The scene, with the values of chosen, one letter each, chosen.
        public static async Task<Scene> StartAsync(SegmentedButtonOptions<string> options, string chosen)
        {
            var scene = new Scene { Selected = Signal.Create<IReadOnlySet<string>>(chosen.Select(c => c.ToString()).ToHashSet()) };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Row = SegmentedButton(
                    scene.Selected,
                    Abcd,
                    v =>
                    {
                        Element box = Box().Width(40).Height(20);
                        scene._segments[v] = box;
                        return box;
                    },
                    options
                );
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, scene.Row, scene.After);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // A segment's node: the parent of the content made for its value.
        public Element Segment(string value) => new(App.Tree, App.Tree.Nodes.GetRef(_segments[value].Node).Parent);

        // The chosen values, in order, joined.
        public string Chosen() => string.Concat(Selected.Peek().Order(StringComparer.Ordinal));

        // The segments with the checked pseudo-state, in order, joined.
        public string Checked() => string.Concat(Abcd.Where(v => (App.Tree.Nodes.GetRef(Segment(v).Node).Pseudo & PseudoState.Checked) != 0));

        // The value of the focused segment; "other" for another node.
        public string Focused() => Abcd.FirstOrDefault(v => Segment(v).Node == App.Tree.MainWindow.Focus.Focused) ?? "other";

        // The chosen values, the checked segments, and the focused segment.
        public string State() => $"{Chosen()} checked {Checked()} focused {Focused()}";

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
