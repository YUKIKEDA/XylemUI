using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// Assistive technology's ScrollIntoView of a part of a text field's text (design §4.4.1), with no window: AccessKit asks it of the
/// node of the run the range starts or ends in (<c>text.rs</c>, <c>ScrollIntoView</c>).
/// </summary>
public sealed class TextRevealTests
{
    /// <summary>
    /// The run a request names is scrolled into the view of its field, forward to the last run and back to the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text field 100 wide with the caret at its start: of one line, holding 600 characters without a break, which are three runs;
    ///   or of many lines, 3 of them shown, holding 20 lines, each a run.
    ///
    /// Steps:
    /// - Give the provider AccessKit's request ScrollIntoView for the last run, then for the first; run the frames after each. Scroll
    ///   the field a little, and ask for a run that is in view: the second line, or the first run, which is longer than the field.
    ///
    /// Expected:
    /// - After the first request the field has scrolled; after the second it is back at the start. The third leaves it where
    ///   it was. The selection stays where it was.
    /// </remarks>
    /// <param name="multiline">Whether the field takes many lines.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScrollIntoView_OfARun_ScrollsTheField(bool multiline)
    {
        string text = multiline ? string.Join('\n', Enumerable.Range(0, 20).Select(static i => $"line {i}")) : new string('a', 600);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            field = TextField(Signal.Create(text), new TextFieldOptions { Multiline = multiline, MaxLines = multiline ? 3 : 1 }).Width(100);
            return Column(field);
        });
        _ = app.PumpAndSettle();
        using var provider = new Win32Accessibility(app.Tree.MainWindow, AccessKit.TreeUpdateFree);
        provider.StartIfAsked();
        _ = app.PumpAndSettle();
        AccessibilityTextRuns runs = app.Tree.MainWindow.Accessibility.Find(field.Node)!.TextRuns!;
        Assert.Equal(multiline ? 20 : 3, runs.Nodes.Count);
        TextSelection selection = app.Tree.TextInputClientOf(field.Node)!.Selection;
        float Offset() => multiline ? app.Tree.ScrollOffsetOf(field.Node).Y : app.Tree.ScrollOffsetOf(field.Node).X;
        Assert.Equal(0, Offset());

        Reveal(runs.Nodes[^1]);
        float last = Offset();
        Reveal(runs.Nodes[0]);
        float first = Offset();
        app.Tree.ScrollStateOf(field.Node)!.ScrollTo(multiline ? new Vector2(0, 5) : new Vector2(40, 0));
        _ = app.PumpAndSettle();
        float moved = Offset();
        Reveal(runs.Nodes[multiline ? 1 : 0]);

        Assert.True(last > 0, $"The field stayed at {last} for its last run.");
        Assert.Equal(0, first);
        Assert.True(moved > 0);
        Assert.Equal(moved, Offset());
        Assert.Equal(selection, app.Tree.TextInputClientOf(field.Node)!.Selection);

        void Reveal(AccessibilityNode run) => Ask(app, provider, run);
    }

    /// <summary>
    /// A request to scroll to a part of a password leaves the field where it is: its bullets have no places for assistive technology, and
    /// a move would tell some.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A password field 100 wide holding 600 characters, scrolled to its end, and then to 40.
    ///
    /// Steps:
    /// - At each of the two places, give the provider AccessKit's request ScrollIntoView for the first run and for the last; run the
    ///   frames after each.
    ///
    /// Expected:
    /// - The field has scrolled before the requests, and each request leaves its offset and its selection where they were.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollIntoView_OfAPassword_LeavesTheField()
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            field = TextField(Signal.Create(new string('a', 600)), new TextFieldOptions { Password = true }).Width(100);
            return Column(field);
        });
        _ = app.PumpAndSettle();
        using var provider = new Win32Accessibility(app.Tree.MainWindow, AccessKit.TreeUpdateFree);
        provider.StartIfAsked();
        _ = app.PumpAndSettle();
        TextSelection selection = app.Tree.TextInputClientOf(field.Node)!.Selection;

        foreach (float place in (float[])[1_000_000, 40])
        {
            app.Tree.ScrollStateOf(field.Node)!.ScrollTo(new Vector2(place, 0));
            _ = app.PumpAndSettle();
            float offset = app.Tree.ScrollOffsetOf(field.Node).X;
            Assert.True(offset > 0);
            AccessibilityTextRuns runs = app.Tree.MainWindow.Accessibility.Find(field.Node)!.TextRuns!;
            foreach (AccessibilityNode run in (AccessibilityNode[])[runs.Nodes[0], runs.Nodes[^1]])
            {
                Ask(app, provider, run);
                Assert.Equal(offset, app.Tree.ScrollOffsetOf(field.Node).X);
            }
        }

        Assert.Equal(selection, app.Tree.TextInputClientOf(field.Node)!.Selection);
    }

    // Gives the provider AccessKit's request to scroll to a run, and runs the frames after it.
    private static unsafe void Ask(HeadlessApp app, Win32Accessibility provider, AccessibilityNode run)
    {
        var request = new AccessKit.ActionRequest { Action = AccessKit.ActionScrollIntoView, TargetNode = run.Id.Value };
        provider.Perform(&request);
        _ = app.PumpAndSettle();
    }
}
