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
// built, as those do. Each row is 20 high, so the six candidates fit in the most height of 200, and no move scrolls.
public sealed class CandidateListAllocationTests
{
    private static readonly IReadOnlyList<string> Fruits = ["apple", "apricot", "banana", "blueberry", "cherry", "grape"];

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

    private static Element Row(IReadOnlySignal<string> candidate) => Box(Elements.Text(() => candidate.Get())).Height(20);

    private static HeadlessOptions Options() =>
        new()
        {
            Width = 400,
            Height = 300,
            CaretBlink = false,
        };

    private static void AssertMovesAllocateNothing(HeadlessApp app, Element field)
    {
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(field));
        _ = app.Keyboard.Type("x");
        _ = app.PumpAndSettle();
        Assert.Single(app.Popups);

        // The search makes the accessibility tree, which follows each change from then on, as it does while a reader reads.
        Assert.Single(app.FindByRole(SemanticsRole.ComboBox));

        void Step(int i)
        {
            _ = app.Keyboard.Press(((i % 10) + 10) % 10 < 5 ? Key.Down : Key.Up);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 100; i++)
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
            app.Tree.Focus.Lose(field.Node);
            _ = app.PumpAndSettle();
        }
    }
}
