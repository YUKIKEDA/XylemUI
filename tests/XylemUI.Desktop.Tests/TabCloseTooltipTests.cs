using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The tooltip of a tab's close button (row B3's third implementation PR, design §13.1, "The container group", "文言"), whose text
// needs the shaping that this project loads: the selected tab's adds the keys of tabs::Close from the keymap, another tab's shows
// the text alone.
public sealed class TabCloseTooltipTests
{
    /// <summary>
    /// The close button's tooltip reads Close, with the keys of <c>tabs::Close</c> on the selected tab of a set of tabs and with no
    /// keys on another tab or in a tab strip alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A set of tabs "a" and "b", "a" selected and its tab focused, and a tab strip "c" and "d" alone, "c" selected; every tab
    ///   closable, each close button a 10 × 10 box in a row after a 40 × 20 box.
    ///
    /// Steps:
    /// - For "a"'s, "b"'s, and "c"'s close button: move the pointer onto it, pump 400 ms, read the tooltip's text, and move the
    ///   pointer away and settle.
    ///
    /// Expected:
    /// - "Close Ctrl+F4", "Close", "Close".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_AddsTheKeysOnTheSelectedTabOfASet()
    {
        var buttons = new Dictionary<string, Element>();
        var tabs = new Dictionary<string, Element>();
        Element Look(TabLook<string> look)
        {
            string k = look.Item.Get();
            buttons[k] = look.CloseButton!.Value;
            return tabs[k] = Row(Box().Width(40).Height(20), look.CloseButton.Value);
        }

        var options = new TabStripOptions<string>
        {
            IsClosable = _ => true,
            CloseRequested = _ => { },
            CloseButton = () => Box().Width(10).Height(10),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Primitive.Tabs(
                    Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                    s => s,
                    Signal.Create("a"),
                    Look,
                    _ => Box().Width(50).Height(20),
                    options
                ),
                Primitive.TabStrip(Signal.Create<IReadOnlyList<string>>(["c", "d"]), s => s, Signal.Create("c"), Look, options)
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(tabs["a"]);
        var seen = new List<string>();

        foreach (string k in (string[])["a", "b", "c"])
        {
            (int x, int y) = app.CenterOf(buttons[k]);
            app.Pointer.Move(x, y);
            app.Pump(TimeSpan.FromMilliseconds(400));
            seen.Add(TextOf(app, Assert.Single(app.Popups).Node));
            app.Pointer.Move(700, 500);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(["Close Ctrl+F4", "Close", "Close"], seen);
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
