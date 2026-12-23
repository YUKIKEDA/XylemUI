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

    private static AccessibilityTextRuns RunsOf(HeadlessApp app, Element field) =>
        app.AccessibilityTree().Find(field.Node)?.TextRuns ?? throw new InvalidOperationException("The field has no text runs.");
}
