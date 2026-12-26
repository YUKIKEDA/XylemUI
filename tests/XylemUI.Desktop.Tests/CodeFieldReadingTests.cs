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
    /// A character typed sends as much in a field of 2,000 lines as in one of 100, and in one of 100,000, of which the lines around the
    /// screen are given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over the number of lines given, the caret in the middle one; the tree made.
    ///
    /// Steps:
    /// - Move the caret right; type "x" three times; settle after each and count.
    ///
    /// Expected:
    /// - The caret sends the field's node and builds nothing. Each character writes its line's run twice, once for the text and once for
    ///   the places, and sends the run, the field, and the box of the runs, as its line is now the widest.
    /// </remarks>
    /// <param name="lines">The number of lines.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(100)]
    [InlineData(2_000)]
    [InlineData(100_000)]
    public async Task ACharacter_SendsItsLineAlone(int lines)
    {
        await using HeadlessApp app = await StartAsync(Numbered(lines), out Holder field);
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(lines / 2 * 11));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        TextRuns runs = tree.Find(field.Node)!.TextRuns!.Builder;
        var counts = new Counts();
        tree.Bridge = counts;

        (int touched, int builds) = (runs.Touched, runs.Builds);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();
        Assert.Equal((0, 0, 0, 1, 0), (runs.Touched - touched, runs.Builds - builds, counts.Added, counts.Updated, counts.Removed));

        for (int i = 0; i < 3; i++)
        {
            counts.Clear();
            touched = runs.Touched;
            _ = app.Keyboard.Type("x");
            _ = app.PumpAndSettle();
            Assert.Equal((2, 0, 3, 0), (runs.Touched - touched, counts.Added, counts.Updated, counts.Removed));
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
                Assert.Equal((i * LineHeight, i), (runs.Builder[i].Bounds.Y, runs.Nodes[i].TextRunIndex));
                Assert.Equal(runs.Builder[i].Bounds, runs.Nodes[i].Bounds);
            }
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
    /// The field's description tells the keys that make Tab leave it, while Tab indents.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field with the focus, and one that is read-only.
    ///
    /// Steps:
    /// - Read the description; press Control+M; read it; press it again; read it. Read that of the read-only field.
    ///
    /// Expected:
    /// - The sentence with "Ctrl+M"; none; the sentence. None.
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
        }

        await using HeadlessApp readOnly = await StartAsync(new TextBuffer("n"), out Holder other, new CodeFieldOptions { ReadOnly = true });
        _ = readOnly.PumpAndSettle();
        Assert.Null(readOnly.AccessibilityTree().Find(other.Node)!.Description);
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
