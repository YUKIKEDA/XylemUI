using System.Text;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The text runs of a text field (row P02g2, design §4.4.1, "The shape P02g2 adds"): a container under the field's node and a run node
// for each visual line, the selection in the runs, a hidden text's bullets, and assistive technology's selection, taken only with the
// focus.
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// A field of one line has one container with one run of its text, and the caret in that run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text field holding "hello world", focused; the tree made.
    ///
    /// Steps:
    /// - Press End; settle; read the field's runs.
    ///
    /// Expected:
    /// - One run node under the container, valued "hello world", with words at 0 and 6, a box of some width; the selection is
    ///   collapsed in that run at its character 11.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AField_HasOneRunOfItsText_AndTheCaretInIt()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => field = TextField(Signal.Create("hello world")).Width(200));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Assert.True(app.Focus(field));

        _ = app.Keyboard.Press(Key.End);
        _ = app.PumpAndSettle();

        AccessibilityTextRuns runs = RunsOf(app, field);
        AccessibilityNode run = Assert.Single(runs.Nodes);
        TextRuns.Run shown = runs.Builder[0];
        Assert.Empty(runs.Groups);
        Assert.Equal(runs.Container, run.Parent);
        Assert.Equal("hello world", Encoding.UTF8.GetString(runs.Builder.Value(shown)));
        Assert.Equal([0, 6], runs.Builder.WordStarts(shown).ToArray());
        Assert.True(run.Bounds.Width > 0);
        Assert.Equal(new TextRunSelection(run.Id, 11, run.Id, 11), runs.Selection);
    }

    /// <summary>
    /// A field of many lines has a run for each line, and a move of the caret keeps each run's node and id.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines holding "one\ntwo", focused; the tree made; the run nodes' ids read.
    ///
    /// Steps:
    /// - Press Home (Ctrl) to put the caret at the start; settle; read the runs again.
    ///
    /// Expected:
    /// - Two runs, "one\n" and "two"; the same ids as before; the selection collapsed at the first run's character 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AFieldOfManyLines_HasARunForEachLine_AndACaretMoveKeepsTheirIds()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(Signal.Create("one\ntwo"), new TextFieldOptions { Multiline = true }).Width(200)
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();
        AccessibilityNodeId[] before = [.. RunsOf(app, field).Nodes.Select(n => n.Id)];

        _ = app.Keyboard.Press(Key.Home, KeyModifiers.Control);
        _ = app.PumpAndSettle();

        AccessibilityTextRuns runs = RunsOf(app, field);
        Assert.Equal(
            ["one\n", "two"],
            Enumerable.Range(0, runs.Builder.Count).Select(i => Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[i])))
        );
        Assert.Equal(before, runs.Nodes.Select(n => n.Id));
        Assert.Equal(new TextRunSelection(before[0], 0, before[0], 0), runs.Selection);
    }

    /// <summary>
    /// A password field's runs show a bullet for each character and no word starts; an empty field has one empty run with the caret.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a password field holding "pa ss" and an empty text field; the tree made.
    ///
    /// Steps:
    /// - Read both fields' runs.
    ///
    /// Expected:
    /// - The password's one run is five bullets with no word start; the empty field's one run has no character, and the selection is
    ///   at its character 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APasswordShowsBullets_AndAnEmptyFieldHasAnEmptyRun()
    {
        Element password = default;
        Element empty = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                password = TextField(Signal.Create("pa ss"), new TextFieldOptions { Password = true }).Width(200),
                empty = TextField(Signal.Create(string.Empty)).Width(200)
            )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        _ = app.PumpAndSettle();

        AccessibilityTextRuns hidden = RunsOf(app, password);
        AccessibilityTextRuns none = RunsOf(app, empty);
        TextRuns.Run bullets = hidden.Builder[Assert.Single(hidden.Nodes).TextRunIndex];
        Assert.Equal(new string('\u25CF', 5), Encoding.UTF8.GetString(hidden.Builder.Value(bullets)));
        Assert.Empty(hidden.Builder.WordStarts(bullets).ToArray());
        AccessibilityNode run = Assert.Single(none.Nodes);
        Assert.Equal(0, none.Builder[0].CharacterCount);
        Assert.Equal(new TextRunSelection(run.Id, 0, run.Id, 0), none.Selection);
    }

    /// <summary>
    /// Assistive technology's text selection selects the range in a field that has the focus, read-only or not, and does nothing in a
    /// field without it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a read-only text field and a text field, both holding "hello world"; the tree made; the read-only field focused.
    ///
    /// Steps:
    /// - Ask each field's node to select from its run's character 0 to 5; settle.
    ///
    /// Expected:
    /// - The read-only field takes it: its selection is from 0 to 5, also in its runs; the other field does not, and keeps its
    ///   selection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnOutsideSelection_IsTakenOnlyWithTheFocus()
    {
        Element locked = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                locked = TextField(Signal.Create("hello world"), new TextFieldOptions { ReadOnly = true }).Width(200),
                other = TextField(Signal.Create("hello world")).Width(200)
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        Assert.True(app.Focus(locked));
        _ = app.PumpAndSettle();
        TextRunSelection otherBefore = RunsOf(app, other).Selection;
        AccessibilityNode lockedNode = tree.Find(locked.Node)!;
        AccessibilityNode otherNode = tree.Find(other.Node)!;
        AccessibilityNodeId lockedRun = RunsOf(app, locked).Nodes[0].Id;
        AccessibilityNodeId otherRun = RunsOf(app, other).Nodes[0].Id;

        bool took = tree.SelectText(lockedNode, lockedRun, 0, lockedRun, 5);
        bool refused = !tree.SelectText(otherNode, otherRun, 0, otherRun, 5);
        _ = app.PumpAndSettle();

        Assert.True(took && refused);
        Assert.Equal(new TextSelection(0, 5), app.Tree.TextInputClientOf(locked.Node)!.Selection);
        Assert.Equal(new TextRunSelection(lockedRun, 0, lockedRun, 5), RunsOf(app, locked).Selection);
        Assert.Equal(otherBefore, RunsOf(app, other).Selection);
    }

    /// <summary>
    /// A password field whose part shows the text gives its bullets all the same: no character, no place or width of one, and the
    /// selection counted in clusters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A password field holding "pw!" whose part shows the text, the caret at its end; the tree made.
    ///
    /// Steps:
    /// - Read the field's runs.
    ///
    /// Expected:
    /// - One run of three U+25CF bullets, built masked (no places nor widths), with no word start; the selection at its character 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APasswordShown_StillGivesBullets()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(Signal.Create("pw!"), new TextFieldOptions { Password = true, Revealed = Signal.Create(true) }).Width(200)
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        _ = app.PumpAndSettle();

        AccessibilityTextRuns runs = RunsOf(app, field);
        AccessibilityNode run = Assert.Single(runs.Nodes);
        Assert.Equal("pw!", app.Tree.Nodes.GetRef(app.Tree.TextInputClientOf(field.Node)!.ShownText).Text!.Text.ToString());
        Assert.Equal(new string('\u25CF', 3), Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[0])));
        Assert.True(runs.Builder.Masked);
        Assert.Empty(runs.Builder.WordStarts(runs.Builder[0]).ToArray());
        Assert.Equal(new TextRunSelection(run.Id, 3, run.Id, 3), runs.Selection);
    }

    /// <summary>
    /// No value in the tree tells the width of a character of a password whose part shows the text, also when the text is wider than the
    /// field and scrolls it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each a column of a password field 100 px wide whose part shows the text, empty and focused, and a text; the trees
    ///   made. "i" and "W" have other widths.
    ///
    /// Steps:
    /// - Type "i" 60 times into the one and "W" 60 times into the other, settling after each key; read every node of the trees, their
    ///   runs included: role, name, value, description, states, box, children's offset, scroll range, and selection.
    ///
    /// Expected:
    /// - After each key, the two trees read the same. The boxes and offsets are those of the empty field. The shown texts are wider than
    ///   the field, with other widths, and the fields are scrolled by other offsets.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APasswordShown_TellsNoCharactersWidth()
    {
        (List<string> narrow, List<string> narrowBoxes, float narrowWidth, float narrowScroll) = await TypePassword("i");
        (List<string> wide, List<string> wideBoxes, float wideWidth, float wideScroll) = await TypePassword("W");

        Assert.Equal(narrow, wide);
        Assert.Single(narrowBoxes.Distinct());
        Assert.Equal(narrowBoxes, wideBoxes);
        Assert.True(narrowWidth > 100 && wideWidth > narrowWidth, $"The texts are {narrowWidth} and {wideWidth} px wide.");
        Assert.True(narrowScroll > 0 && wideScroll > narrowScroll, $"The fields are scrolled by {narrowScroll} and {wideScroll} px.");
    }

    // Types a character 60 times into a password field that shows its text. Returns what the tree reads after each key, its boxes and
    // offsets alone, and at the end the leaf's width and the field's scroll position.
    private static async Task<(List<string> Read, List<string> Boxes, float Width, float Scroll)> TypePassword(string character)
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                field = TextField(Signal.Create(string.Empty), new TextFieldOptions { Password = true, Revealed = Signal.Create(true) }).Width(100),
                Elements.Text("below")
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();
        var read = new List<string>();
        var boxes = new List<string> { Boxes(tree.MainWindow.Root!) };
        for (int i = 0; i < 60; i++)
        {
            app.Keyboard.Type(character);
            _ = app.PumpAndSettle();
            read.Add(Read(tree.MainWindow.Root!));
            boxes.Add(Boxes(tree.MainWindow.Root!));
        }

        NodeHandle leaf = app.Tree.TextInputClientOf(field.Node)!.ShownText;
        return (read, boxes, app.Tree.Nodes.GetRef(leaf).Layout.Rect.Width, app.Tree.ScrollOffsetOf(field.Node).X);

        static IEnumerable<AccessibilityNode> All(AccessibilityNode node) =>
            node
                .Children.Concat(node.TextRuns is { } runs ? runs.Groups.Concat(runs.Nodes).Prepend(runs.Container) : [])
                .SelectMany(All)
                .Prepend(node);

        static string Boxes(AccessibilityNode root) =>
            string.Join(
                '\n',
                All(root).Select(n => FormattableString.Invariant($"{n.Role} {n.TextPart} {n.Bounds} {n.ChildOffset} {n.ScrollRange}"))
            );

        static string Read(AccessibilityNode root) =>
            Boxes(root) + string.Join('\n', All(root).Select(n => $"{n.Name}|{n.Value}|{n.Description}|{n.States}|{n.TextRuns?.Selection}"));
    }

    /// <summary>
    /// A frame in which only the caret of a field with runs moves allocates nothing, and so does a frame in which nothing changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines holding 100 lines of 40 characters, focused, the tree made; warmed up with 100 of each step.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Right for 5 of every 10 iterations and Left for
    ///   the rest, and pump 16 ms. Then 1,000 iterations of a pump of 16 ms alone.
    ///
    /// Expected:
    /// - No allocation in either; the runs were not built again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ACaretMove_AndAnIdleFrame_AllocateNothing()
    {
        string text = string.Join('\n', Enumerable.Range(0, 100).Select(i => $"line {i:D3}: the quick brown fox jumps over"));
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => field = TextField(Signal.Create(text), new TextFieldOptions { Multiline = true }).Width(300),
            new HeadlessOptions
            {
                Width = 400,
                Height = 300,
                CaretBlink = false,
            }
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();
        int builds = RunsOf(app, field).Builder.Builds;

        void Move(int i)
        {
            _ = app.Keyboard.Press(i % 10 < 5 ? Key.Right : Key.Left);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }

        Action<int> idle = _ => app.Pump(TimeSpan.FromMilliseconds(16));

        for (int i = 0; i < 100; i++)
        {
            Move(i);
            idle(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Move);
        _ = PerformanceAssert.DoesNotAllocate(1_000, idle);
        Assert.Equal(builds, RunsOf(app, field).Builder.Builds);
    }

    /// <summary>
    /// After each of many random edits of a field, its runs are those of a build of its whole text, and each run node is that of the run
    /// at its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines, 150 px wide, holding 150 paragraphs, focused; the tree made; a random generator with a fixed seed.
    ///
    /// Steps:
    /// - 200 times: put the caret or a selection at random places, and type a piece, press Enter, press Backspace, paste two or 250
    ///   paragraphs, undo, or redo; settle.
    ///
    /// Expected:
    /// - After each: as many runs as a new builder makes from the whole leaf, with the same places, boxes, and hashes; as many run nodes,
    ///   each with its own index, the box of its run, and an id of its own that the tree finds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RandomEditsOfAField_KeepTheRunsOfItsWholeText()
    {
        string text = string.Join('\n', Enumerable.Range(0, 150).Select(i => $"paragraph {i} of the field, which wraps"));
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(Signal.Create(text), new TextFieldOptions { Multiline = true, MaxLines = 8 }).Width(150)
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();
        string many = string.Concat(Enumerable.Repeat("line\n", 250));
        int mostGroups = 0;
        int leastGroups = int.MaxValue;
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        var random = new Random(1594);
        for (int step = 0; step < 200; step++)
        {
            int at = random.Next(client.Length + 1);
            client.Select(
                new TextSelection(at, random.Next(3) == 0 ? Math.Min(client.Length, at + random.Next(random.Next(4) == 0 ? 6000 : 60)) : at)
            );
            switch (random.Next(8))
            {
                case 0:
                    _ = app.Keyboard.Press(Key.Enter);
                    break;
                case 1:
                case 2:
                    _ = app.Keyboard.Press(Key.Back);
                    break;
                case 3:
                    app.Clipboard.SetText(random.Next(4) == 0 ? many : "one\ntwo\n");
                    _ = app.Keyboard.Press(Key.V, KeyModifiers.Control);
                    break;
                case 4:
                    _ = app.Keyboard.Press(Key.Z, KeyModifiers.Control);
                    break;
                case 5:
                    _ = app.Keyboard.Press(Key.Y, KeyModifiers.Control);
                    break;
                default:
                    app.Keyboard.Type(random.Next(2) == 0 ? "x" : "a\U0001F44D, ");
                    break;
            }

            _ = app.PumpAndSettle();
            AccessibilityTextRuns runs = CheckRuns(app, field, $"step {step}");
            mostGroups = Math.Max(mostGroups, runs.Groups.Count);
            leastGroups = Math.Min(leastGroups, runs.Groups.Count);
        }

        Assert.True(leastGroups < mostGroups, "No edit made or took away a group.");
    }

    /// <summary>
    /// The runs of a field are its container's own children up to 200 of them; one more puts them in groups of 100, a group that gets
    /// more than 200 is cut, and every run keeps its place in the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines, 300 px wide, holding 190 lines of one run each, focused; the tree made.
    ///
    /// Steps:
    /// - Paste 10 lines at line 180, then 1 more; paste 95 lines at line 90, in the first group; paste 10 at line 185, in its second
    ///   half; take away all but the first 30 lines.
    ///
    /// Expected:
    /// - No groups at 200 lines; then groups that start at 0, 100, and 200; the first holds 195; then it is cut at 100 and 200; at last
    ///   one group. After each, every run has its place and its parent.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AFieldThatGrows_PutsItsRunsInGroups()
    {
        string text = string.Join('\n', Enumerable.Range(0, 190).Select(i => $"line {i:D3}"));
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(Signal.Create(text), new TextFieldOptions { Multiline = true, MaxLines = 8 }).Width(300)
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Assert.True(app.Focus(field));
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;

        Assert.Empty(Paste(180, 10));
        Assert.Equal([0, 100, 200], Paste(180, 1));
        Assert.Equal([0, 195, 295], Paste(90, 95));
        Assert.Equal([0, 100, 200, 205, 305], Paste(185, 10));
        client.Select(new TextSelection(30 * 9, client.Length));
        _ = app.Keyboard.Press(Key.Back);
        Assert.Equal([0], Starts());

        // Every line is 8 characters and its break.
        int[] Paste(int line, int count)
        {
            client.Select(TextSelection.Collapsed(line * 9));
            app.Clipboard.SetText(string.Concat(Enumerable.Repeat("new line\n", count)));
            _ = app.Keyboard.Press(Key.V, KeyModifiers.Control);
            return Starts();
        }

        int[] Starts()
        {
            _ = app.PumpAndSettle();
            return [.. CheckRuns(app, field, string.Empty).Groups.Select(group => group.TextRunIndex)];
        }
    }

    /// <summary>
    /// A group whose last runs are deleted ends at the last run it has left, when the run after them, the first of the next group, stays
    /// as it was (review of PR #1907).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines, 300 px wide, holding 300 lines of one run each, focused; the tree made, with groups at 0, 100, and 200.
    ///
    /// Steps:
    /// - Delete lines 90 to 99, the last ten of the first group, from the start of line 90 to the start of line 100.
    ///
    /// Expected:
    /// - The groups start at 0, 90, and 190, and each one's box goes from the top of its first run to the bottom of its last.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DeletedLinesAtTheEndOfAGroup_ShortenItsBox()
    {
        string text = string.Join('\n', Enumerable.Range(0, 300).Select(i => $"line {i:D3}"));
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(Signal.Create(text), new TextFieldOptions { Multiline = true, MaxLines = 8 }).Width(300)
        );
        _ = app.PumpAndSettle();
        Assert.Equal([0, 100, 200], CheckRuns(app, field, "made").Groups.Select(group => group.TextRunIndex));
        Assert.True(app.Focus(field));

        // Every line is 8 characters and its break.
        app.Tree.TextInputClientOf(field.Node)!.Select(new TextSelection(90 * 9, 100 * 9));
        _ = app.Keyboard.Press(Key.Back);
        _ = app.PumpAndSettle();

        Assert.Equal([0, 90, 190], CheckRuns(app, field, "deleted").Groups.Select(group => group.TextRunIndex));
    }

    /// <summary>
    /// A field whose runs are in groups, shown again after it was hidden, has its groups in the tree under new ids, also when its text
    /// became short while it was hidden (design §4.4.1, "A hidden node"; review of PR #1907).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose visibility is a signal, holding a field of many lines, 300 px wide, with 300 lines of one run each; the tree made
    ///   with the consumer that takes each update by AccessKit's rules, and throws where AccessKit ends the process.
    ///
    /// Steps:
    /// - Read the groups' ids. Hide the box; settle; show it; settle; read the field's runs. Hide it; settle; set the text to three
    ///   lines; show it; settle; read the runs.
    ///
    /// Expected:
    /// - Shown: the groups start at 0, 100, and 200, none under an id it had, and each is found by its id.
    /// - With three lines: three runs, each found by its id, in the group that is left when one is.
    /// - The consumer throws at no update, and holds as many nodes as the tree each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HideAndShow_AFieldWithGroups_NamesItsGroupsAgain()
    {
        Signal<string> text = Signal.Create(string.Join('\n', Enumerable.Range(0, 300).Select(i => $"line {i:D3}")));
        Signal<Visibility> visibility = Signal.Create(Visibility.Visible);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box(field = TextField(text, new TextFieldOptions { Multiline = true, MaxLines = 8 }).Width(300)).Visibility(visibility)
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeId[] before = [.. CheckRuns(app, field, "made").Groups.Select(group => group.Id)];
        AccessibilityConsumer consumer = Assert.IsType<AccessibilityConsumer>(app.AccessibilityTree().Bridge);

        Set(Visibility.Hidden);
        Set(Visibility.Visible);

        AccessibilityTextRuns shown = CheckRuns(app, field, "shown");
        Assert.Equal([0, 100, 200], shown.Groups.Select(group => group.TextRunIndex));
        Assert.Empty(before.Intersect(shown.Groups.Select(group => group.Id)));

        Set(Visibility.Hidden);
        text.Set("a\nb\nc");
        Set(Visibility.Visible);

        Assert.Equal(3, CheckRuns(app, field, "shortened").Nodes.Count);

        void Set(Visibility value)
        {
            visibility.Set(value);
            _ = app.PumpAndSettle();
            Assert.Equal(CountNodes(app.AccessibilityTree().Root!).All, consumer.Count);
        }
    }

    /// <summary>
    /// Every update of fields that come, go, and change their text gives AccessKit only nodes it can place, and so does the whole tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of three text fields, the second of many lines and the third a password's, shown by a signal; the tree made with the
    ///   consumer that takes each update by AccessKit's rules, and throws where AccessKit ends the process.
    ///
    /// Steps:
    /// - Read the whole tree; make the second's text longer, shorter, and empty; show the password and hide it again.
    /// - Take the fields away; bring them back; take them away and bring them back in one frame, with another text.
    /// - After each, settle, count the nodes, and take the whole tree again.
    ///
    /// Expected:
    /// - No update throws, and the consumer holds as many nodes as the tree each time: 3 containers and at least 3 runs with the
    ///   fields, none without them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FieldsThatComeAndGo_GiveOnlyNodesAccessKitCanPlace()
    {
        Signal<string> lines = Signal.Create("a\nb");
        Signal<bool> revealed = Signal.Create(false);
        Signal<bool> shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Show(shown, () =>
                    Column(
                        TextField(Signal.Create("one")).Width(100),
                        TextField(lines, new TextFieldOptions { Multiline = true, MaxLines = 3 }).Width(100),
                        TextField(Signal.Create("pw!"), new TextFieldOptions { Password = true, Revealed = revealed }).Width(100)
                    )
                )
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityConsumer consumer = Assert.IsType<AccessibilityConsumer>(tree.Bridge);
        Check(fields: true);

        foreach (string text in (string[])["a\nb\nc\nd", "a", string.Empty, "x\n"])
        {
            lines.Set(text);
            Check(fields: true);
        }

        revealed.Set(true);
        Check(fields: true);
        revealed.Set(false);
        Check(fields: true);
        shown.Set(false);
        Check(fields: false);
        shown.Set(true);
        Check(fields: true);
        shown.Set(false);
        lines.Set("made\nagain");
        shown.Set(true);
        Check(fields: true);

        void Check(bool fields)
        {
            _ = app.PumpAndSettle();
            (int all, int containers, int runs) = CountNodes(tree.MainWindow.Root!);
            Assert.Equal(all, consumer.Count);
            Assert.Equal(fields ? 3 : 0, containers);
            Assert.True(fields ? runs >= 3 : runs == 0, $"The tree has {runs} runs.");
            consumer.TakeWhole();
            Assert.Equal(all, consumer.Count);
        }
    }

    // The nodes at and under a node, the containers of runs among them, and the runs.
    private static (int All, int Containers, int Runs) CountNodes(AccessibilityNode node)
    {
        (int all, int containers, int runs) = (1, node.TextPart == TextRunPart.Container ? 1 : 0, node.TextPart == TextRunPart.Run ? 1 : 0);
        for (int i = 0; i < node.SentCount; i++)
        {
            (int a, int c, int r) = CountNodes(node.SentAt(i));
            (all, containers, runs) = (all + a, containers + c, runs + r);
        }

        return (all, containers, runs);
    }

    // The runs of a field, compared with a new build of its whole text: each run's node has its place, its box, and its parent.
    private static AccessibilityTextRuns CheckRuns(HeadlessApp app, Element field, string step)
    {
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityTextRuns runs = RunsOf(app, field);
        var whole = new TextRuns();
        whole.Build(app.Tree.Nodes.GetRef(app.Tree.TextInputClientOf(field.Node)!.ShownText).Text!, words: true);
        Assert.Equal((step, whole.Count, whole.Count), (step, runs.Builder.Count, runs.Nodes.Count));
        Assert.Equal(whole.Count, runs.Nodes.Select(n => n.Id).Distinct().Count());
        bool grouped = runs.Groups.Count > 0;
        for (int i = 0; i < whole.Count; i++)
        {
            TextRuns.Run a = whole[i];
            TextRuns.Run b = runs.Builder[i];
            Assert.Equal((step, i, a.Start, a.End, a.Bounds, a.Hash), (step, i, b.Start, b.End, b.Bounds, b.Hash));
            AccessibilityNode node = runs.Nodes[i];
            Assert.Equal((step, i, a.Bounds.X, a.Bounds.Width), (step, node.TextRunIndex, node.Bounds.X, node.Bounds.Width));
            Assert.Equal(a.Bounds.Height, node.Bounds.Height);
            Assert.Same(grouped ? runs.Groups[runs.GroupOf(i)] : runs.Container, node.Parent);
            Assert.Equal(a.Bounds.Y, (grouped ? node.Parent!.Bounds.Y : 0) + node.Bounds.Y, 1 / 16f);
            Assert.Same(runs, node.RunsOfField);
            Assert.Same(node, tree.Find(node.Id));
        }

        Assert.True(grouped || whole.Count <= 2 * AccessibilityTextRuns.GroupSize, $"{step}: {whole.Count} runs in no group.");
        for (int g = 0; g < runs.Groups.Count; g++)
        {
            Assert.Equal(g == 0, runs.Groups[g].TextRunIndex == 0);
            Assert.InRange(runs.EndOf(g) - runs.Groups[g].TextRunIndex, 1, 2 * AccessibilityTextRuns.GroupSize);
            Assert.Same(runs.Groups[g], tree.Find(runs.Groups[g].Id));

            // Its box goes from the top of its first run to the bottom of its last.
            Rect top = whole[runs.Groups[g].TextRunIndex].Bounds;
            Rect bottom = whole[runs.EndOf(g) - 1].Bounds;
            Rect box = runs.Groups[g].Bounds;
            Assert.Equal((step, g, top.Y), (step, g, box.Y));
            Assert.Equal(bottom.Y + bottom.Height, box.Y + box.Height, 1 / 16f);
        }

        return runs;
    }

    private static AccessibilityTextRuns RunsOf(HeadlessApp app, Element field) =>
        app.AccessibilityTree().Find(field.Node)?.TextRuns ?? throw new InvalidOperationException("The field has no text runs.");
}
