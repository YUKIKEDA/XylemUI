using System.Text;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What assistive technology gets of a code field (row DV3, design §13.1, "コードの欄", "読み上げる範囲"): the text runs of its lines, which
// have no leaf of the whole text, the selection in them, the places of the characters on the screen, how much an edit and a scroll send
// again, and the description that tells the way out.
public sealed class CodeFieldReadingTests
{
    private const float LineHeight = 20;

    /// <summary>
    /// The runs of a code field are its text, a line each, with the selection, and the characters on the screen are where the field draws
    /// them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field 200 high over lines with a tab, a wide character, an emoji, a line of 300 characters, a CR LF, and an empty last
    ///   line, then 30 more lines; the caret at the end of the second line; the accessibility tree made.
    ///
    /// Steps:
    /// - Read the runs and their selection; select the first line's third to fifth characters by assistive technology's selection.
    ///
    /// Expected:
    /// - The runs' values joined are the text; the selection is in the second line's run. Each character of the lines on the screen is
    ///   where the field tells the input method that it is; those of the last lines have no places. The field's selection is the one
    ///   asked for.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Runs_AreTheLines_AndTheCharactersAreWhereTheyAreDrawn()
    {
        string text = "a\tbcde\nn\u306E\U0001F600n\n" + new string('n', 300) + "\r\nnn\n" + string.Concat(Enumerable.Repeat("nnn\n", 30));
        await using HeadlessApp app = await StartAsync(new TextBuffer(text), out Holder field);
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        client.Select(TextSelection.Collapsed(11));
        _ = app.PumpAndSettle();
        AccessibilityNode node = app.AccessibilityTree().Find(field.Node)!;
        AccessibilityTextRuns runs = node.TextRuns!;

        Assert.Equal(text, TextOf(runs.Builder));
        Assert.Equal((runs.Nodes[1].Id, 3), (runs.Selection.Focus, runs.Selection.FocusCharacter));
        int placed = 0;
        for (int i = 0; i < runs.Builder.Count; i++)
        {
            TextRuns.Run run = runs.Builder[i];
            Assert.Equal(run.Start < text.IndexOf("nnn\nnnn\nnnn\nnnn\nnnn\nnnn\nnnn\nnnn\n", StringComparison.Ordinal) + 24, run.Placed);
            for (int c = 0; run.Placed && c < run.CharacterCount; c++)
            {
                int start = runs.Builder.OffsetOf(i, c);
                int end = runs.Builder.OffsetOf(i, c + 1);
                if (text[start] is '\r' or '\n')
                {
                    continue;
                }

                Assert.True(client.BoundsOf(start, end, out Rect drawn));
                Rect container = runs.Container.Bounds;
                float x = container.X + run.Bounds.X + runs.Builder.CharacterPositions(run)[c];
                Assert.Equal(drawn.X, x, tolerance: 0.01f);
                Assert.Equal(drawn.X + drawn.Width, x + runs.Builder.CharacterWidths(run)[c], tolerance: 0.01f);
                Assert.Equal((drawn.Y, LineHeight), (container.Y + run.Bounds.Y, run.Bounds.Height));
                placed++;
            }
        }

        Assert.True(placed > 300);
        Assert.True(app.AccessibilityTree().SelectText(node, runs.Nodes[0].Id, 2, runs.Nodes[0].Id, 4));
        _ = app.PumpAndSettle();
        Assert.Equal(new TextSelection(2, 4), client.Selection);
    }

    /// <summary>
    /// The runs of a line with both directions are its parts of one direction, in the order of the text, and each character is where the
    /// field draws it; a line below the screen has the same parts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field 200 high of a tab, "// ", the Hebrew letters alef, bet, a tab, and gimel, " n", then 30 lines of "n", and the first
    ///   line again, which is below the screen; the accessibility tree made.
    ///
    /// Steps:
    /// - Read the runs of the first and the last line.
    ///
    /// Expected:
    /// - Each has three runs: left to right up to alef, right to left up to gimel, and left to right to the end. The first two of a line go on in the next. The joined values are the text.
    /// - Each character of the first line is where the field tells the input method that it is, measured from the right in the run right
    ///   to left. The last line's runs have no places.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Runs_OfALineWithBothDirections_AreItsParts()
    {
        const string Line = "\t// \u05D0\u05D1\t\u05D2 n";
        string text = Line + "\n" + string.Concat(Enumerable.Repeat("n\n", 30)) + Line;
        await using HeadlessApp app = await StartAsync(new TextBuffer(text), out Holder field);
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        AccessibilityTextRuns runs = app.AccessibilityTree().Find(field.Node)!.TextRuns!;

        Assert.Equal(text, TextOf(runs.Builder));
        int last = runs.Builder.Count - 3;
        int lastLine = text.Length - Line.Length;
        (int, int, bool, bool)[] parts = [(0, 4, false, true), (4, 8, true, true), (8, Line.Length, false, false)];
        Assert.Equal(
            parts.Select(p => p.Item1 == 8 ? (8, Line.Length + 1, false, false) : p),
            Enumerable.Range(0, 3).Select(i => Part(runs.Builder[i], 0))
        );
        Assert.Equal(parts, Enumerable.Range(last, 3).Select(i => Part(runs.Builder[i], lastLine)));
        Assert.All(Enumerable.Range(last, 3), i => Assert.False(runs.Builder[i].Placed));

        for (int i = 0; i < 3; i++)
        {
            TextRuns.Run run = runs.Builder[i];
            Assert.True(run.Placed);
            for (int c = 0; c < run.CharacterCount && runs.Builder.OffsetOf(i, c) < Line.Length; c++)
            {
                int start = runs.Builder.OffsetOf(i, c);
                Assert.True(client.BoundsOf(start, start + 1, out Rect drawn));
                float position = runs.Builder.CharacterPositions(run)[c];
                float width = runs.Builder.CharacterWidths(run)[c];
                float x = runs.Container.Bounds.X + (run.RightToLeft ? run.Bounds.X + run.Bounds.Width - position - width : run.Bounds.X + position);
                Assert.Equal((drawn.X, drawn.Width), (x, width), (a, b) =>
                    MathF.Abs(a.Item1 - b.Item1) < 0.01f && MathF.Abs(a.Item2 - b.Item2) < 0.01f
                );
            }
        }

        static (int Start, int End, bool RightToLeft, bool ContinuesOnNext) Part(TextRuns.Run run, int from) =>
            (run.Start - from, run.End - from, run.RightToLeft, run.ContinuesOnNext);
    }

    /// <summary>
    /// A character typed sends as much in a field of 2,000 lines as in one of 100, and in one of 100,000, of which the lines around the
    /// screen are given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over the number of lines given, the caret in the middle one; the tree made.
    ///
    /// Steps:
    /// - Move the caret right; type "x" four times; settle after each and count.
    ///
    /// Expected:
    /// - The caret sends the field's node and builds nothing. Each character writes its line's run twice, once for the text and once for
    ///   the places, and sends the run, the field, and the box of the runs, as its line is now the widest,
    ///   and in a long text the box of its group alone. The first one after the lines
    ///   given moved sends no more, but may pass the runs between the place of that move and its own, whose offsets it settles.
    /// </remarks>
    /// <param name="lines">The number of lines.</param>
    /// <param name="empty">Whether the lines but the caret's are empty, so that all 100,000 are given, in 1,000 groups.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(100)]
    [InlineData(2_000)]
    [InlineData(100_000)]
    [InlineData(100_000, true)]
    public async Task ACharacter_SendsItsLineAlone(int lines, bool empty = false)
    {
        await using HeadlessApp app = await StartAsync(
            empty ? new TextBuffer(new string('\n', lines / 2) + "ab" + new string('\n', (lines / 2) - 10)) : Numbered(lines),
            out Holder field
        );
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(lines / 2 * (empty ? 1 : 11)));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityTextRuns held = tree.Find(field.Node)!.TextRuns!;
        TextRuns runs = held.Builder;
        var counts = new Counts();
        tree.Bridge = counts;

        (int touched, int builds) = (runs.Touched, runs.Builds);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();
        Assert.Equal((0, 0, 0, 1, 0), (runs.Touched - touched, runs.Builds - builds, counts.Added, counts.Updated, counts.Removed));

        for (int i = 0; i < 4; i++)
        {
            counts.Clear();
            touched = runs.Touched;
            _ = app.Keyboard.Type("x");
            _ = app.PumpAndSettle();
            Assert.Equal((0, held.Groups.Count > 0 ? 4 : 3, 0), (counts.Added, counts.Updated, counts.Removed));
            Assert.InRange(runs.Touched - touched, 2, i == 0 ? 2 + runs.Count : 2);
        }
    }

    /// <summary>
    /// Scrolling a long text keeps the nodes of the lines that stay among those given, and the runs are those of the lines around the
    /// screen after each edit too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 100,000 numbered lines, the caret at line 50,000; the tree made.
    ///
    /// Steps:
    /// - Read the node of line 50,300. Press Page Down 80 times, settling after each. Then press Enter, and delete the line before.
    ///
    /// Expected:
    /// - The first line given is further down, and the node of line 50,300 is the same one and shows the same line. After every step the
    ///   runs are those of a build from the start: the same values and tops, and an update that a consumer takes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollingALongText_KeepsTheNodesOfTheLinesThatStay()
    {
        TextBuffer buffer = Numbered(100_000);
        await using HeadlessApp app = await StartAsync(buffer, out Holder field);
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(50_000 * 11));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityTextRuns runs = tree.Find(field.Node)!.TextRuns!;
        AccessibilityNode NodeOf(string line)
        {
            for (int i = 0; i < runs.Nodes.Count; i++)
            {
                if (Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[i])) == line + "\n")
                {
                    Assert.Equal(i, runs.Nodes[i].TextRunIndex);
                    return runs.Nodes[i];
                }
            }

            throw new InvalidOperationException($"No run shows {line}.");
        }

        void Check()
        {
            var lines = (ITextRunLines)app.Tree.TextInputClientOf(field.Node)!;
            Assert.Equal(lines.Text.ToString(), TextOf(runs.Builder));
            Assert.Equal(runs.Builder.Count, runs.Nodes.Count);
            for (int i = 0; i < runs.Builder.Count; i++)
            {
                Assert.Equal((lines.Rows[i] * LineHeight, i), (runs.Builder[i].Bounds.Y, runs.Nodes[i].TextRunIndex));
                Assert.Equal(runs.Builder[i].Bounds, BoxOf(runs.Nodes[i]));
            }

            Assert.NotEmpty(runs.Groups);
            Assert.All(runs.Nodes, node => Assert.True(node.Bounds.X + node.Bounds.Width <= node.Parent!.Bounds.Width));
        }

        string first = Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[0]));
        AccessibilityNode kept = NodeOf("0000050300");
        for (int i = 0; i < 80; i++)
        {
            _ = app.Keyboard.Press(Key.PageDown);
            _ = app.PumpAndSettle();
        }

        Check();
        Assert.NotEqual(first, Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[0])));
        Assert.Same(kept, NodeOf("0000050300"));
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Check();
        buffer.Replace(buffer.LineStart(50_290), 11, []);
        _ = app.PumpAndSettle();
        Check();
        Assert.Same(kept, NodeOf("0000050300"));
    }

    /// <summary>
    /// While a long text is scrolled away from the caret, the selection stays at the caret and its line is read, a line with an ellipsis
    /// stands for the lines between, and the lines on the screen are read where they are drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 100,000 numbered lines, the caret in line 3, the pointer over the field; the tree made.
    ///
    /// Steps:
    /// - Turn the wheel down over 40,000 lines; read the runs and the selection. Delete a line between the two parts; read the runs'
    ///   places. Put the caret by assistive technology's selection into the line with the ellipsis.
    ///
    /// Expected:
    /// - The selection is in the node of line 3, the same node as before. The runs are lines 0 to 503, the ellipsis, and the lines around
    ///   the screen, whose first line on the screen is where the field tells the input method. After the deletion each run is one line
    ///   higher from there on. The caret goes to line 504, the first left out.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrolledAwayFromTheCaret_TheCaretsLineIsStillRead()
    {
        TextBuffer buffer = Numbered(100_000);
        await using HeadlessApp app = await StartAsync(buffer, out Holder field);
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        client.Select(TextSelection.Collapsed((3 * 11) + 2));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode node = tree.Find(field.Node)!;
        AccessibilityTextRuns runs = node.TextRuns!;
        AccessibilityNodeId caret = runs.Nodes[3].Id;

        app.Pointer.Move(100, 100);
        app.Pointer.Wheel(new System.Numerics.Vector2(0, 40_000 * LineHeight));
        _ = app.PumpAndSettle();

        Assert.Equal(
            (caret, 2, caret, 2),
            (runs.Selection.Anchor, runs.Selection.AnchorCharacter, runs.Selection.Focus, runs.Selection.FocusCharacter)
        );
        string Line(int run) => Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[run]));
        Assert.Equal(["0000000003\n", "0000000503\n", "\u2026\n", "0000039000\n"], (string[])[Line(3), Line(503), Line(504), Line(505)]);

        void Check(int gone)
        {
            Assert.Equal(runs.Builder.Count, runs.Nodes.Count);
            int placed = 0;
            for (int i = 505; i < runs.Builder.Count; i++)
            {
                int line = int.Parse(Line(i), System.Globalization.CultureInfo.InvariantCulture) - gone;
                Assert.Equal((line * LineHeight, line * LineHeight), (runs.Builder[i].Bounds.Y, BoxOf(runs.Nodes[i]).Y));
                if (runs.Builder[i].Placed && client.BoundsOf(buffer.LineStart(line), buffer.LineStart(line) + 1, out Rect drawn))
                {
                    // The box of the runs is in the field, whose scroll position is the offset of its children.
                    Assert.Equal(drawn.Y, runs.Container.Bounds.Y + BoxOf(runs.Nodes[i]).Y + node.ChildOffset.Y);
                    placed++;
                }
            }

            Assert.True(placed >= 10);
        }

        Check(gone: 0);
        buffer.Replace(buffer.LineStart(20_000), 11, []);
        _ = app.PumpAndSettle();
        Check(gone: 1);

        Assert.True(tree.SelectText(node, runs.Nodes[504].Id, 0, runs.Nodes[504].Id, 0));
        _ = app.PumpAndSettle();
        Assert.Equal(TextSelection.Collapsed(504 * 11), client.Selection);
    }

    /// <summary>
    /// Assistive technology that reads on by lines and takes the caret along reads every line of a long text, also those left out when it
    /// began: the lines given follow the caret before it reaches their end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 100,000 numbered lines, the caret at the start, scrolled 40,000 lines down; the tree made.
    ///
    /// Steps:
    /// - 1,500 times: take the node of the run after the caret's, put the caret at its start by assistive technology's selection, and
    ///   settle.
    ///
    /// Expected:
    /// - Each time the node is still among the runs, holds the selection, and shows the next line of the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReadingOnWithTheCaret_PassesTheLinesLeftOut()
    {
        await using HeadlessApp app = await StartAsync(Numbered(100_000), out Holder field);
        app.Pointer.Move(100, 100);
        app.Pointer.Wheel(new System.Numerics.Vector2(0, 40_000 * LineHeight));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode node = tree.Find(field.Node)!;
        AccessibilityTextRuns runs = node.TextRuns!;
        AccessibilityNode at = runs.Nodes[0];
        for (int line = 1; line <= 1_500; line++)
        {
            at = runs.Nodes[at.TextRunIndex + 1];
            Assert.True(tree.SelectText(node, at.Id, 0, at.Id, 0));
            _ = app.PumpAndSettle();
            Assert.Equal((at.Id, 0), (runs.Selection.Focus, runs.Selection.FocusCharacter));
            Assert.Same(at, runs.Nodes[at.TextRunIndex]);
            Assert.Equal(
                line.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + "\n",
                Encoding.UTF8.GetString(runs.Builder.Value(runs.Builder[at.TextRunIndex]))
            );
        }
    }

    /// <summary>
    /// A character typed in a very long line sends none of the line's runs before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 60 lines of 9,000 characters, of Latin words alone or with Hebrew words among them, which make hundreds of
    ///   runs; the caret at the start, in the middle, or at the end of the first line; the tree made.
    ///
    /// Steps:
    /// - Type "x" twice and settle; count the nodes sent for the second.
    ///
    /// Expected:
    /// - No node is added or taken away. Sent are the run typed in and those after it on the line, which move, and no more than the run
    ///   before it, the field in each of two frames, the box of the runs, and the boxes of the line's groups from there on.
    /// </remarks>
    /// <param name="words">The words the lines are made of.</param>
    /// <param name="column">Where the caret is in the line.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("total = Add(12, name); ", 0)]
    [InlineData("total = Add(12, name); ", 5_000)]
    [InlineData("total = Add(12, name); ", 9_000)]
    [InlineData("total = Add(12, \u05E9\u05D5\u05E8\u05D4); ", 0)]
    [InlineData("total = Add(12, \u05E9\u05D5\u05E8\u05D4); ", 5_000)]
    [InlineData("total = Add(12, \u05E9\u05D5\u05E8\u05D4); ", 9_000)]
    public async Task ACharacterInALongLine_SendsNoRunBeforeIt(string words, int column)
    {
        string line = string.Concat(Enumerable.Repeat(words, 500))[..9_000] + "\n";
        await using HeadlessApp app = await StartAsync(new TextBuffer(string.Concat(Enumerable.Repeat(line, 60))), out Holder field);
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        client.Select(TextSelection.Collapsed(column));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        TextRuns runs = tree.Find(field.Node)!.TextRuns!.Builder;
        _ = app.Keyboard.Type("x");
        _ = app.PumpAndSettle();
        var counts = new Counts();
        tree.Bridge = counts;
        (int typed, _) = runs.Locate(column);
        int end = typed;
        while (runs[end].ContinuesOnNext)
        {
            end++;
        }

        _ = app.Keyboard.Type("x");
        _ = app.PumpAndSettle();

        Assert.Equal((0, 0), (counts.Added, counts.Removed));
        Assert.InRange(
            counts.Updated,
            end - typed + 1,
            end - typed + 6 + (end / AccessibilityTextRuns.GroupSize) - (typed / AccessibilityTextRuns.GroupSize)
        );
    }

    /// <summary>
    /// A caret that moves down very long lines makes no node: those of the line left out are used for the line added, under new ids.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 200 lines of 10,000 characters, each starting with its number, the caret in line 50; the tree made.
    ///
    /// Steps:
    /// - Move the caret down by 30 lines, one at a time, and read the nodes of the runs after each.
    ///
    /// Expected:
    /// - From the second move on, every node is one seen before. One new among the runs has an id that no node had, is a run with the
    ///   container or a group above it, and the values of each line's runs are the line's text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovingDownLongLines_MakesNoNode()
    {
        static string Line(int line) => line.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) + new string('n', 9_995) + "\n";
        var buffer = new TextBuffer(string.Concat(Enumerable.Range(0, 200).Select(Line)));
        await using HeadlessApp app = await StartAsync(buffer, out Holder field);
        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        AccessibilityTextRuns runs = app.AccessibilityTree().Find(field.Node)!.TextRuns!;
        client.Select(TextSelection.Collapsed(buffer.LineStart(50)));
        _ = app.PumpAndSettle();
        var nodes = new HashSet<AccessibilityNode>(ReferenceEqualityComparer.Instance);
        var ids = new HashSet<AccessibilityNodeId>();
        List<AccessibilityNode> was = [];
        int reused = 0;
        for (int line = 50; line <= 80; line++)
        {
            client.Select(TextSelection.Collapsed(buffer.LineStart(line)));
            _ = app.PumpAndSettle();
            var before = was.Select(node => node.Id).ToHashSet();
            foreach (AccessibilityNode node in runs.Nodes)
            {
                bool seen = !nodes.Add(node);
                Assert.True(seen || line <= 51, $"line {line} made a node");
                if (ids.Add(node.Id) && line > 51)
                {
                    reused++;
                }
                else
                {
                    Assert.True(line <= 51 || before.Contains(node.Id));
                }

                Assert.Equal(TextRunPart.Run, node.TextPart);
                Assert.True(node.Parent!.TextPart is TextRunPart.Group or TextRunPart.Container);
            }

            string text = TextOf(runs.Builder);
            Assert.Equal(0, text.Length % 10_001);
            Assert.Contains(Line(line), text);
            Assert.Contains(Line(line + 20), text);
            was = [.. runs.Nodes];
        }

        Assert.InRange(reused, 29 * 40, 29 * 45);
    }

    /// <summary>
    /// The field's description tells the keys that make Tab leave it, while Tab indents, and each press of them is announced.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field with the focus, and one that is read-only.
    ///
    /// Steps:
    /// - Read the description; press Control+M; read it; press it again; read it. Press it three times at once. Read that of the
    ///   read-only field.
    ///
    /// Expected:
    /// - The sentence with "Ctrl+M"; none; the sentence. None. The presses announce "Tab moves to the next control" and "Tab indents",
    ///   and the three at once the first alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheDescription_TellsTheKeysThatMakeTabLeave()
    {
        const string Hint = "To leave with Tab, press Ctrl+M first";
        await using (HeadlessApp app = await StartAsync(new TextBuffer("n"), out Holder field))
        {
            string? Read()
            {
                _ = app.PumpAndSettle();
                return app.AccessibilityTree().Find(field.Node)!.Description;
            }

            Assert.Equal(Hint, Read());
            _ = app.Keyboard.Press(Key.M, KeyModifiers.Control);
            Assert.Null(Read());
            _ = app.Keyboard.Press(Key.M, KeyModifiers.Control);
            Assert.Equal(Hint, Read());
            app.Pump(TimeSpan.FromSeconds(0.6));
            Assert.Equal(["Tab moves to the next control", "Tab indents"], app.Announcements.Select(said => said.Message));

            // Three presses at once are told of once: the last leaves the state that the first was told of.
            _ = app.Keyboard.Press(Key.M, KeyModifiers.Control);
            _ = app.Keyboard.Press(Key.M, KeyModifiers.Control);
            _ = app.Keyboard.Press(Key.M, KeyModifiers.Control);
            app.Pump(TimeSpan.FromSeconds(0.6));
            Assert.Equal("Tab moves to the next control", Assert.Single(app.Announcements.Skip(2)).Message);
        }

        await using HeadlessApp readOnly = await StartAsync(new TextBuffer("n"), out Holder other, new CodeFieldOptions { ReadOnly = true });
        _ = readOnly.PumpAndSettle();
        Assert.Null(readOnly.AccessibilityTree().Find(other.Node)!.Description);
    }

    /// <summary>
    /// The label of a <see cref="Field"/> names the code field, also when a bar is with it in a box, and the box takes the focus to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the label "Source" around a frame around a code field, with a bar that goes to a line or without.
    ///
    /// Steps:
    /// - Focus the element that <see cref="CodeField"/> made; read what labels the node with the focus.
    ///
    /// Expected:
    /// - The node is an edit, and the label is what labels it.
    /// </remarks>
    /// <param name="bar">Whether the code field has the bar.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheLabelOfAField_NamesTheCodeField(bool bar)
    {
        Element part = default;
        Element label = default;
        var options = new CodeFieldOptions { GoToLineBar = bar ? look => TextField(look.Line) : null };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(label = Elements.Text("Source"), () => Column(part = CodeField(new TextBuffer("n"), options).Width(300).Height(100)))
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(part));
        _ = app.PumpAndSettle();

        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode node = tree.Find(app.Tree.MainWindow.Focus.Focused)!;
        Assert.Equal(SemanticsRole.Edit, node.Role);
        Assert.Equal(tree.Find(label.Node)!.Id, Assert.Single(node.LabelledBy!));
    }

    private static Task<HeadlessApp> StartAsync(TextBuffer buffer, out Holder field, CodeFieldOptions? options = null)
    {
        var holder = new Holder();
        field = holder;
        return Start();

        async Task<HeadlessApp> Start()
        {
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    Element part = CodeField(buffer, options).Width(300).Height(200);
                    holder.Node = part.Node;
                    return Column(part).FontSize(14).LineHeight(LineHeight);
                },
                new HeadlessOptions { Width = 400, Height = 200 }
            );
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(new Element(app.Tree, holder.Node)));
            _ = app.PumpAndSettle();
            _ = app.AccessibilityTree();
            return app;
        }
    }

    private static TextBuffer Numbered(int lines) =>
        new(string.Concat(Enumerable.Range(0, lines).Select(i => i.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + "\n")));

    // A run's box in the box of all runs: its node's is in its group, in a long text.
    private static Rect BoxOf(AccessibilityNode run) =>
        run.Parent!.TextPart == TextRunPart.Group ? run.Bounds with { Y = run.Bounds.Y + run.Parent.Bounds.Y } : run.Bounds;

    private static string TextOf(TextRuns runs)
    {
        var text = new StringBuilder();
        for (int i = 0; i < runs.Count; i++)
        {
            _ = text.Append(Encoding.UTF8.GetString(runs.Value(runs[i])));
        }

        return text.ToString();
    }

    private sealed class Holder
    {
        public Handle<UiNode> Node { get; set; }
    }

    private sealed class Counts : IAccessibilityBridge
    {
        public int Added { get; private set; }

        public int Updated { get; private set; }

        public int Removed { get; private set; }

        public void Clear() => (Added, Updated, Removed) = (0, 0, 0);

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes)
        {
            foreach (AccessibilityChange change in changes)
            {
                switch (change.Kind)
                {
                    case AccessibilityChangeKind.Added:
                        Added++;
                        break;
                    case AccessibilityChangeKind.Updated:
                        Updated++;
                        break;
                    default:
                        Removed++;
                        break;
                }
            }
        }
    }
}
