using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The tooltip of a page stack's back button (row NS1, design §13.1, "ページの積み重ね", "戻るボタン"), whose text needs the shaping
// that this project loads.
public sealed class BackButtonTooltipTests
{
    /// <summary>
    /// The back button's tooltip reads Back, the string <c>backButtonTooltip</c>, as a tab's close button reads Close.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A page stack of the pages "a" and "b", each page a back button of a 10 × 10 box.
    ///
    /// Steps:
    /// - Move the pointer onto the back button of "b"; pump 400 ms; read the tooltip's text; move the pointer away and settle.
    ///
    /// Expected:
    /// - "Back".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_ReadsBack()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Primitive.PageStack(
                    Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                    s => s,
                    _ => button = Primitive.BackButton(Box().Width(10).Height(10))
                )
            )
        );
        _ = app.PumpAndSettle();

        (int x, int y) = app.CenterOf(button);
        app.Pointer.Move(x, y);
        app.Pump(TimeSpan.FromMilliseconds(400));
        string text = TextOf(app, Assert.Single(app.Popups).Node);
        app.Pointer.Move(700, 500);
        _ = app.PumpAndSettle();

        Assert.Equal("Back", text);
    }

    // The text of the leaves under a node, in order, with a space between them; empty leaves left out.
    private static string TextOf(HeadlessApp app, NodeHandle node)
    {
        var parts = new List<string>();
        void Walk(NodeHandle at)
        {
            if (app.Tree.Nodes.GetRef(at).Text?.Text.ToString() is { Length: > 0 } text)
            {
                parts.Add(text);
            }

            for (NodeHandle child = app.Tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                Walk(child);
            }
        }

        Walk(node);
        return string.Join(" ", parts);
    }
}
