using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The steady state of the candidate list and of the auto-complete field over a headless window of 400 × 300, while assistive
// technology reads the window (design §11.3, "Zero-Alloc"; Issue #1535): each move of the selected row moves the field's active
// descendant to another row, which the accessibility tree follows in its map of the nodes that relations name. The list's behaviour
// is tested in CandidateListTests and AutoCompleteTests. The fields shape their text, so the tests run where the text library is
// built, as those do. Each row is 20 high, so the six candidates fit in the most height of 200, and no move scrolls; the thirty of
// the scrolling tests do not, and a move past the rows shown scrolls, which shows other candidates in the same rows and renames
// them: a row's name, the text of its content, is built in its node's buffer (design §4.4.1, "The buffer of a name").
public sealed class CandidateListAllocationTests
{
    private static readonly IReadOnlyList<string> Fruits = ["apple", "apricot", "banana", "blueberry", "cherry", "grape"];

    private static readonly IReadOnlyList<string> Many = [.. Enumerable.Range(0, 30).Select(i => "candidate number " + i)];

    /// <summary>
    /// Moving the selected candidate with Down and Up allocates nothing while assistive technology reads the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits with no filter, open after typing "x", the accessibility tree made by a search
    ///   of the combo box; warmed up with 100 of the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down for 5 of every 10 iterations and Up for
    ///   the rest (from the first candidate to the last and back), and pump 16 ms.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DownAndUp_AllocateNothing()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var editing = new TextEditing();
                field = TextField(Signal.Create(string.Empty), new TextFieldOptions { Editing = editing })
                    .Width(300)
                    .CandidateList(Signal.Create(Fruits), Row, static _ => { }, new CandidateListOptions<string>(editing));
                return Column(field);
            },
            Options()
        );

        AssertMovesAllocateNothing(app, field);
    }

    /// <summary>
    /// Moving the selected candidate of an auto-complete field with Down and Up allocates nothing while assistive technology reads the
    /// window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of six fruits with no filter, open after typing "x", the accessibility tree made by a search of the
    ///   combo box; warmed up with 100 of the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down for 5 of every 10 iterations and Up for
    ///   the rest, and pump 16 ms.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoComplete_SteadyState_DownAndUp_AllocateNothing()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = AutoComplete(Signal.Create(string.Empty), Signal.Create(Fruits), Row, static s => s).Width(300)),
            Options()
        );

        AssertMovesAllocateNothing(app, field);
    }

    /// <summary>
    /// Moving the selected candidate with Down and Up through a list that scrolls allocates nothing while assistive technology reads
    /// the window, with rows that write a string.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of thirty candidates "candidate number 0" to "candidate number 29" with no filter, whose rows write
    ///   their candidate's string, open after typing "c", the accessibility tree made by a search of the combo box; warmed up with
    ///   116 of the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down for 29 of every 58 iterations and Up for
    ///   the rest (from the first candidate to the last and back, scrolling past the ten rows shown), and pump 16 ms.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scrolling_DownAndUp_AllocateNothing()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = AutoComplete(Signal.Create(string.Empty), Signal.Create(Many), Row, static s => s).Width(300)),
            Options()
        );

        AssertScrollingMovesAllocateNothing(app, field);
    }

    /// <summary>
    /// Moving the selected candidate with Down and Up through a list that scrolls allocates nothing while assistive technology reads
    /// the window, with rows that write their text with a text writer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in <see cref="Scrolling_DownAndUp_AllocateNothing"/>, but each row writes its candidate with a <c>TextBuilder</c>.
    ///
    /// Steps:
    /// - As there.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scrolling_RowsWrittenByATextWriter_AllocateNothing()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = AutoComplete(Signal.Create(string.Empty), Signal.Create(Many), WrittenRow, static s => s).Width(300)),
            Options()
        );

        AssertScrollingMovesAllocateNothing(app, field);
    }

    private static Element WrittenRow(IReadOnlySignal<string> candidate) =>
        Box(Elements.Text((ref NodeTextWriter text) => text.Write(candidate.Get().AsSpan()))).Height(20);

    private static Element Row(IReadOnlySignal<string> candidate) => Box(Elements.Text(() => candidate.Get())).Height(20);

    private static HeadlessOptions Options() =>
        new()
        {
            Width = 400,
            Height = 300,
            CaretBlink = false,
        };

    private static void AssertScrollingMovesAllocateNothing(HeadlessApp app, Element field) => AssertMovesAllocateNothing(app, field, "c", 58);

    private static void AssertMovesAllocateNothing(HeadlessApp app, Element field, string typed = "x", int turn = 10)
    {
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(field));
        _ = app.Keyboard.Type(typed);
        _ = app.PumpAndSettle();
        Assert.Single(app.Popups);

        // The search makes the accessibility tree, which follows each change from then on, as it does while a reader reads.
        Assert.Single(app.FindByRole(SemanticsRole.ComboBox));

        void Step(int i)
        {
            _ = app.Keyboard.Press(((i % turn) + turn) % turn < turn / 2 ? Key.Down : Key.Up);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < Math.Max(100, 2 * turn); i++)
        {
            Step(i);
        }

        try
        {
            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        }
        finally
        {
            // The field's loss of the focus closes the list, so that the app ends with no timer due.
            app.Tree.MainWindow.Focus.Lose(field.Node);
            _ = app.PumpAndSettle();
        }
    }
}
