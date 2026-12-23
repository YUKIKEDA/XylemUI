using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// How much of the accessibility tree a field of 10,000 lines sends again (row P02g2, design §4.4.1, "The shape P02g2 adds"): the nodes
// added, updated, and removed by the first tree, a move of the caret, one character typed, an Enter, and a scroll, and the times the
// runs are built again. The counts, not the times: the times are measured unattended (PR #1618).
public sealed class TextRunCountTests
{
    private const int Lines = 10_000;

    /// <summary>
    /// A move of the caret sends the field's node alone and builds no run; a character sends its run and the field's node; an Enter
    /// sends the runs below in its group and the groups below, which move down a line; a scroll sends the container and builds no run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines, 300 wide and 200 high, holding 10,000 lines of 40 characters, the caret in line 5,000; focused; the
    ///   tree made, with a bridge that counts the changes.
    ///
    /// Steps:
    /// - Press Right; type "x"; press Enter; press Page Down. Settle after each, and count what the update sent.
    ///
    /// Expected:
    /// - The caret: 1 node updated, no build. The character: 2 nodes updated (the run, the field), 1 build. The Enter: 1 node added and
    ///   at most a full group of runs (200), the 100 groups, and 5 other nodes updated, not the 5,000 lines below; 1 build. Page Down: no node added or removed, no build of the runs for the scroll
    ///   alone. The counts are written to the test's output.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AFieldOfManyLines_SendsWhatChanged()
    {
        string text = string.Join('\n', Enumerable.Range(0, Lines).Select(i => $"line {i:D5}: the quick brown fox jumps ok"));
        var editing = Signal.Create(text);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(editing, new TextFieldOptions { Multiline = true, MaxLines = 10 }).Width(300)
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var counts = new Counts();
        tree.Bridge = counts;
        Assert.True(app.Focus(field));
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(5_000 * 41));
        _ = app.PumpAndSettle();
        AccessibilityTextRuns runs = tree.Find(field.Node)!.TextRuns!;
        Assert.Equal(Lines, runs.Nodes.Count);

        var steps = new List<(string Step, int Added, int Updated, int Removed, int Builds)>();
        void Step(string name, Action act)
        {
            counts.Clear();
            int builds = runs.Builder.Builds;
            act();
            _ = app.PumpAndSettle();
            steps.Add((name, counts.Added, counts.Updated, counts.Removed, runs.Builder.Builds - builds));
        }

        Step("caret", () => app.Keyboard.Press(Key.Right));
        Step("character", () => app.Keyboard.Type("x"));
        Step("enter", () => app.Keyboard.Press(Key.Enter));
        Step("scroll", () => app.Keyboard.Press(Key.PageDown));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join("\n", steps));

        Assert.Equal(("caret", 0, 1, 0, 0), steps[0]);
        Assert.Equal(("character", 0, 2, 0, 1), steps[1]);
        Assert.Equal(1, steps[2].Added);
        Assert.InRange(steps[2].Updated, 1, (2 * AccessibilityTextRuns.GroupSize) + (Lines / AccessibilityTextRuns.GroupSize) + 5);
        Assert.Equal((0, 0), (steps[3].Added, steps[3].Removed));
    }

    /// <summary>
    /// A character typed makes and writes as many runs in a field of 10,000 lines as in one of 100.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines, 300 wide, holding the number of lines given, of 40 characters, the caret in the middle one; focused; the
    ///   tree made.
    ///
    /// Steps:
    /// - Type "x" three times, settling after each; count the runs made or written again one by one, and the nodes sent.
    ///
    /// Expected:
    /// - Each time: 1 run, and 2 nodes updated (the run, the field), for both numbers of lines.
    /// </remarks>
    /// <param name="lines">The number of lines.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(100)]
    [InlineData(Lines)]
    public async Task ACharacter_TouchesOneRun_HoweverLongTheText(int lines)
    {
        string text = string.Join('\n', Enumerable.Range(0, lines).Select(i => $"line {i:D5}: the quick brown fox jumps ok"));
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            field = TextField(Signal.Create(text), new TextFieldOptions { Multiline = true, MaxLines = 10 }).Width(300)
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var counts = new Counts();
        tree.Bridge = counts;
        Assert.True(app.Focus(field));
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(lines / 2 * 41));
        _ = app.PumpAndSettle();
        TextRuns runs = tree.Find(field.Node)!.TextRuns!.Builder;

        for (int i = 0; i < 3; i++)
        {
            counts.Clear();
            int touched = runs.Touched;
            app.Keyboard.Type("x");
            _ = app.PumpAndSettle();
            Assert.Equal((1, 0, 2, 0), (runs.Touched - touched, counts.Added, counts.Updated, counts.Removed));
        }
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
