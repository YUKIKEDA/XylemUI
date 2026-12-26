using System.Numerics;
using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The command click on a node that its scroll containers do not show (design §12.6): it is scrolled into view, then pressed.
public sealed class DevToolsScrollTests
{
    /// <summary>
    /// A click on a node below a scroll container's view scrolls the container by the least that shows the node, presses the node, and
    /// says that it scrolled; a click on a node in view does not scroll.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container of 100 by 100 with a content of 100 by 500, and in it a button "far" at (0, 300), 40 by 20.
    ///
    /// Steps:
    /// - Click "far" twice.
    ///
    /// Expected:
    /// - Two clicks. The first reply has scrolled, and the point (20, 90); the second has no scrolled. The position is 220 after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_BelowTheView_ScrollsByTheLeast_ThenPresses()
    {
        var state = new ScrollState();
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Scroller(100, 100, state, Box(Target("far", 0, 300, 40, 20, () => clicks++)).Width(100).Height(500).FlexShrink(0))
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        JsonElement first = (await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"far"}""")).GetProperty("result");
        Assert.Equal((1, new Vector2(0, 220)), (clicks, state.Offset.Get()));
        Assert.True(first.GetProperty("scrolled").GetBoolean());
        Assert.Equal((20f, 90f), (first.GetProperty("x").GetSingle(), first.GetProperty("y").GetSingle()));

        JsonElement second = (await Tools.AskAsync(app, client, """{"id":2,"command":"click","key":"far"}""")).GetProperty("result");
        Assert.Equal((2, new Vector2(0, 220)), (clicks, state.Offset.Get()));
        Assert.False(second.TryGetProperty("scrolled", out _));
    }

    /// <summary>
    /// A click on a node in a scroll container in another one scrolls both, along both axes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container of 100 by 100 with a content of 400 by 400; in it, at (200, 250), one of 80 by 60 with a content of 300 by
    ///   300; in that, at (150, 200), a button "far" of 40 by 20.
    ///
    /// Steps:
    /// - Click "far" by its number.
    ///
    /// Expected:
    /// - One click; the inner position is (110, 160), the outer one (180, 210): the button ends at the end of each view.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_InNestedContainers_ScrollsBothAxesOfEach()
    {
        (var inner, var outer) = (new ScrollState(), new ScrollState());
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Scroller(
                100,
                100,
                outer,
                Box(
                        Scroller(80, 60, inner, Box(Target("far", 150, 200, 40, 20, () => clicks++)).Width(300).Height(300).FlexShrink(0))
                            .Absolute(left: 200, top: 250)
                    )
                    .Width(400)
                    .Height(400)
                    .FlexShrink(0)
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement found = await client.AskAsync("""{"id":1,"command":"find","key":"far"}""");
        string id = found.GetProperty("result").GetProperty("node").GetProperty("id").GetString()!;

        _ = await Tools.AskAsync(app, client, "{\"id\":2,\"command\":\"click\",\"node\":\"" + id + "\"}");

        Assert.Equal(1, clicks);
        Assert.Equal((new Vector2(110, 160), new Vector2(180, 210)), (inner.Offset.Get(), outer.Offset.Get()));
    }

    /// <summary>
    /// A click on a node larger than its container's view scrolls its center into view, where the press goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container of 100 by 100 with a button "tall" at its start, 40 by 300.
    ///
    /// Steps:
    /// - Click "tall".
    ///
    /// Expected:
    /// - One click; the position is 51, which shows the center, at 150, just in the end of the view.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_LargerThanTheView_ShowsItsCenter()
    {
        var state = new ScrollState();
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Scroller(100, 100, state, Box(Target("tall", 0, 0, 40, 300, () => clicks++)).Width(100).Height(500).FlexShrink(0))
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        _ = await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"tall"}""");

        Assert.Equal((1, new Vector2(0, 51)), (clicks, state.Offset.Get()));
    }

    /// <summary>
    /// A node that a header which stays at the view's start covers after the scroll is not pressed: the reply names the header.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container of 100 by 100, scrolled down to 200, with a button "row" at 50, 20 high, and a pinned "header" of 100 by 30 at
    ///   its top that takes the pointer.
    ///
    /// Steps:
    /// - Click "row".
    ///
    /// Expected:
    /// - The error covered with the header's number; its message says that the view was scrolled. The position is 50, and there is no click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_UnderAHeaderAfterTheScroll_IsCovered()
    {
        var state = new ScrollState();
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Scroller(
                100,
                100,
                state,
                Box(Target("row", 0, 50, 100, 20, () => clicks++)).Width(100).Height(500).FlexShrink(0),
                Box().Pinned(left: 0, top: 0).Width(100).Height(30).TestId("header").OnClick(() => { })
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        state.ScrollTo(new Vector2(0, 200));
        _ = app.PumpAndSettle();
        JsonElement header = await client.AskAsync("""{"id":1,"command":"find","key":"header"}""");

        JsonElement error = (await Tools.AskAsync(app, client, """{"id":2,"command":"click","key":"row"}""")).GetProperty("error");

        Assert.Equal("covered", error.GetProperty("code").GetString());
        Assert.Equal(header.GetProperty("result").GetProperty("node").GetProperty("id").GetString(), error.GetProperty("node").GetString());
        Assert.Contains("scrolled", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal((0, new Vector2(0, 50)), (clicks, state.Offset.Get()));
    }

    /// <summary>
    /// A click on a node out of view behind a modal popup scrolls nothing: the popup covers it wherever it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container of 100 by 100 with a button "far" at 300, and a modal popup that covers the window.
    ///
    /// Steps:
    /// - Click "far".
    ///
    /// Expected:
    /// - The error covered, the position 0, and no click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_BehindAModalPopup_DoesNotScroll()
    {
        var state = new ScrollState();
        var modal = Signal.Create(true);
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Scroller(100, 100, state, Box(Target("far", 0, 300, 40, 20, () => clicks++)).Width(100).Height(500).FlexShrink(0))
                .Popup(modal, () => Box().Width(20).Height(10), new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill })
        );
        _ = app.PumpAndSettle();
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        JsonElement reply = await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"far"}""");

        Assert.Equal("covered", reply.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal((0, Vector2.Zero), (clicks, state.Offset.Get()));
    }

    /// <summary>
    /// In a virtualized list, a row that the list made and keeps outside its range is scrolled into view and pressed; a row not made has
    /// no node, so it is not found.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 by 100 with 100 focusable rows, each 20 high, "row0" to "row99"; "row0" has the focus, and the list is scrolled to
    ///   1,000.
    ///
    /// Steps:
    /// - Click "row99"; click "row0".
    ///
    /// Expected:
    /// - The error not_found, with the position still 1,000; then one click of "row0", scrolled, with the position 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_InAVirtualizedList_ScrollsToARowThatIsMade()
    {
        var state = new ScrollState();
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var clicked = new List<int>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .ScrollState(state)
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        int index = item.Get();
                        return Box().Height(20).Focusable().TestId("row" + index).OnClick(() => clicked.Add(index));
                    }
                )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("row0")));
        state.ScrollTo(new Vector2(0, 1_000));
        _ = app.PumpAndSettle();
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        Assert.Equal("not_found", await client.ErrorOfAsync("""{"id":1,"command":"click","key":"row99"}"""));
        Assert.Equal(1_000, state.Offset.Get().Y);

        JsonElement reply = await Tools.AskAsync(app, client, """{"id":2,"command":"click","key":"row0"}""");
        Assert.True(reply.GetProperty("result").GetProperty("scrolled").GetBoolean());
        Assert.Equal(0, state.Offset.Get().Y);
        Assert.Equal([0], clicked);
    }

    private static Element Scroller(float width, float height, ScrollState state, params ReadOnlySpan<Element> children) =>
        Column(children).Width(width).Height(height).Overflow(Overflow.Scroll, Overflow.Scroll).ScrollState(state);

    private static Element Target(string id, float left, float top, float width, float height, Action click) =>
        Box().Absolute(left: left, top: top).Width(width).Height(height).TestId(id).OnClick(click);
}
