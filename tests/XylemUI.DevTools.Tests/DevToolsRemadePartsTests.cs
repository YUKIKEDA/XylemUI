using System.Text.Json;
using XylemUI.Testing.XUnit;
using XylemUI.TestSupport;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The tried values of parts that the app makes again (design §12.6, "部品が作り直された時" and "ホットリロードの後"), and of all the parts that one
// line makes. A hot reload is stood in for by its rebuild, with a value that the root reads as the changed code. The trees hold no text, so
// these tests run on the three systems.
[Collection(HotReloadGroup.Name)]
public sealed class DevToolsRemadePartsTests : IDisposable
{
    public DevToolsRemadePartsTests() => CreationPlaces.SetActive(true);

    public void Dispose() => CreationPlaces.SetActive(false);

    /// <summary>
    /// A part that goes and is made again shows its tried value again, over what the app gives it by then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "box" that a signal shows, whose padding is read when it is made, between two boxes of the same function.
    ///
    /// Steps:
    /// - Try a padding on it; hide it; change the padding the app reads; show it; take the value away.
    ///
    /// Expected:
    /// - While hidden the change is listed as not shown. After, the new node has the tried padding, and its neighbors the app's; then all
    ///   have the app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PartMadeAgain_ShowsItsValue()
    {
        int padding = 1;
        var isShown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Part("before", 1), Show(isShown, () => Part("box", padding)), Part("after", 1))
        );
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();
        _ = await tools.SetAsync(client, "box", "Padding", "9");

        isShown.Set(false);
        _ = app.PumpAndSettle();
        JsonElement hidden = Assert.Single((await ChangesAsync(client)).GetProperty("parts").EnumerateArray());
        Assert.False(hidden.GetProperty("shown").GetBoolean());
        Assert.Equal("1", hidden.GetProperty("values")[0].GetProperty("app").GetString());

        padding = 2;
        isShown.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal([1, 9, 1], PaddingsOf(app, "before", "box", "after"));
        JsonElement shown = Assert.Single((await ChangesAsync(client)).GetProperty("parts").EnumerateArray());
        Assert.False(shown.TryGetProperty("shown", out _));
        Assert.Equal(NodeWriter.IdOf(app.Find("box").Node), shown.GetProperty("id").GetString());
        Assert.Equal("2", shown.GetProperty("values")[0].GetProperty("app").GetString());

        _ = await Tools.AskAsync(app, client, """{"id":3,"command":"unset_style"}""");
        Assert.Equal([1, 2, 1], PaddingsOf(app, "before", "box", "after"));
    }

    /// <summary>
    /// A value on a list's row stays with its item: through a move, and, in a virtualized list, through the row's going and coming. It goes
    /// with the item, and the tools tell so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 items, whose rows are 10 high with a box; virtualized, it is 50 high.
    ///
    /// Steps:
    /// - Try a padding on the box of item 1. Put item 1 after item 2. Virtualized: scroll to the end and back. Remove the item, then add it.
    ///
    /// Expected:
    /// - The box of item 1 alone has it, wherever it is. After the removal nothing is tried, and the value is listed as dropped with its
    ///   item; the item that comes back has the app's.
    /// </remarks>
    /// <param name="isVirtual">Whether the list is virtualized.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValueInARow_GoesWithTheItem(bool isVirtual)
    {
        IReadOnlyList<int> all = [.. Enumerable.Range(0, 100)];
        var items = Signal.Create(all);
        var list = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            isVirtual
                ? List().VirtualFor(items, item => item, item => Box(Part("item" + item.Get(), 1)).Height(10), list)
                : Column().For(items, item => item, item => Box(Part("item" + item.Get(), 1)).Height(10))
        );
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();
        _ = await tools.SetAsync(client, "item1", "Padding", "9");

        items.Set([0, 2, 1, .. all.Skip(3)]);
        _ = app.PumpAndSettle();
        Assert.Equal([1, 1, 9], PaddingsOf(app, "item0", "item2", "item1"));

        if (isVirtual)
        {
            list.ScrollToIndex(99);
            _ = app.PumpAndSettle();
            Assert.Empty(app.FindAll("item1"));
            list.ScrollToIndex(0);
            _ = app.PumpAndSettle();
            Assert.Equal([1, 1, 9], PaddingsOf(app, "item0", "item2", "item1"));
        }

        items.Set([0, 2, .. all.Skip(3)]);
        _ = app.PumpAndSettle();
        JsonElement changes = await ChangesAsync(client);
        Assert.Empty(changes.GetProperty("parts").EnumerateArray());
        JsonElement dropped = Assert.Single(changes.GetProperty("droppedValues").EnumerateArray());
        Assert.Equal("item_gone", dropped.GetProperty("reason").GetString());
        Assert.Equal("item1", dropped.GetProperty("testId").GetString());
        Assert.Equal(".Padding(9)", dropped.GetProperty("code").GetString());

        items.Set(all);
        _ = app.PumpAndSettle();
        Assert.Equal([1, 1, 1], PaddingsOf(app, "item0", "item1", "item2"));
        Assert.Equal(0, app.Core.Tree.Tried.Count);
    }

    /// <summary>
    /// With "all" a value goes to each part that the line makes, also to one made later, and to no other; one tried on a single part of
    /// them shows over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 2 items whose rows are boxes of one line, each in a box of another line; and a box beside the list.
    ///
    /// Steps:
    /// - Try a padding on all from item 0; add an item; try another padding on item 1; take that away; take away the padding of item 2.
    ///
    /// Expected:
    /// - The reply counts 2 nodes. The rows' boxes have the first padding, item 1 the second as long as it is tried; in the end all have the
    ///   app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueOnAll_GoesToEachPartOfTheLine()
    {
        var items = Signal.Create<IReadOnlyList<int>>([0, 1]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Padding(1).TestId("beside"),
                Column().For(items, item => item, item => Box(Box().Padding(1).TestId("item" + item.Get())).TestId("row" + item.Get()))
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();

        JsonElement set = await tools.SetAsync(client, "item0", "Padding", "9", isForAll: true);
        items.Set([0, 1, 2]);
        _ = app.PumpAndSettle();

        Assert.Equal(2, set.GetProperty("nodes").GetInt32());
        Assert.Equal([1, 0, 9, 9, 9], PaddingsOf(app, "beside", "row0", "item0", "item1", "item2"));
        JsonElement change = Assert.Single((await ChangesAsync(client)).GetProperty("parts").EnumerateArray());
        Assert.True(change.GetProperty("all").GetBoolean());
        Assert.Equal(3, change.GetProperty("nodes").GetInt32());

        _ = await tools.SetAsync(client, "item1", "Padding", "5");
        Assert.Equal([9, 5, 9], PaddingsOf(app, "item0", "item1", "item2"));
        _ = await tools.UnsetAsync(client, "item1");
        Assert.Equal([9, 9, 9], PaddingsOf(app, "item0", "item1", "item2"));
        JsonElement unset = await tools.UnsetAsync(client, "item2");
        Assert.Equal(1, unset.GetProperty("unsetValues").GetInt32());
        Assert.Equal([1, 1, 1], PaddingsOf(app, "item0", "item1", "item2"));
    }

    /// <summary>
    /// A later value for all the parts of a line takes the place of each one's own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes of one line.
    ///
    /// Steps:
    /// - Try a padding on one, then another on all; take all away.
    ///
    /// Expected:
    /// - Both have the second, which is one change; then both have the app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueOnAll_TakesThePlaceOfOnesOwn()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Part("a", 1), Part("b", 1)));
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();

        _ = await tools.SetAsync(client, "a", "Padding", "5");
        _ = await tools.SetAsync(client, "b", "Padding", "9", isForAll: true);

        Assert.Equal([9, 9], PaddingsOf(app, "a", "b"));
        JsonElement unset = await Tools.AskAsync(app, client, """{"id":3,"command":"unset_style"}""");
        Assert.Equal(1, unset.GetProperty("result").GetProperty("unsetValues").GetInt32());
        Assert.Equal([1, 1], PaddingsOf(app, "a", "b"));
    }

    /// <summary>
    /// Without the line that made a node, "all" is refused and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box made by <c>Elements.Box</c> given as a delegate, which has no line.
    ///
    /// Steps:
    /// - Try a padding on all from it.
    ///
    /// Expected:
    /// - The error failed, and no value is tried.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueOnAll_WithoutALine_IsRefused()
    {
        Func<Element> make = Box;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => make().TestId("box"));
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();

        Assert.Equal("failed", await client.ErrorOfAsync(tools.SetRequest("box", "Padding", "9", isForAll: true)));

        Assert.Equal(0, app.Core.Tree.Tried.Count);
    }

    /// <summary>
    /// After a hot reload the values whose code changed are taken away and told, and the others stay, also when a part was added above.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. Boxes "a" and "b", a virtualized list of one line's boxes, and "gone", which the later code does not make. The
    ///   later code gives "a" another padding, and has one more box, of a line of its own, above them.
    ///
    /// Steps:
    /// - Try a padding on "a", "b", "gone", and all the list's boxes, and an opacity on "a"; rebuild the windows with the later code; rebuild
    ///   them again.
    ///
    /// Expected:
    /// - "b", the list's boxes, and the opacity of "a" have the tried values, and "a" the later code's padding. The paddings of "a" and "gone"
    ///   are told as dropped with their reasons. The second rebuild drops nothing more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HotReload_TakesAwayWhatTheCodeChanged()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        bool isLater = false;
        var items = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element a = Box().Padding(isLater ? 3 : 1).TestId("a");
            Element b = Box().Padding(1).TestId("b");
            Element list = List().VirtualFor(items, item => item, item => Box().Padding(1).Height(10).TestId("item" + item.Get()));
            Element[] parts = isLater ? [Box().Height(5), a, b, list] : [a, b, list, Box().Padding(1).TestId("gone")];
            return Column(parts);
        });
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();
        _ = await tools.SetAsync(client, "a", "Padding", "9");
        _ = await tools.SetAsync(client, "a", "Opacity", "0.5");
        _ = await tools.SetAsync(client, "b", "Padding", "9");
        _ = await tools.SetAsync(client, "gone", "Padding", "9");
        _ = await tools.SetAsync(client, "item1", "Padding", "9", isForAll: true);

        isLater = true;
        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Equal([3, 9, 9, 9, 9], PaddingsOf(app, "a", "b", "item0", "item1", "item2"));
        Assert.Equal(0.5f, app.Core.Tree.Nodes.GetRef(app.Find("a").Node).Visual?.Opacity);
        Assert.Equal([("a", "code_changed", "3"), ("gone", "not_found", "1")], await DroppedAsync(client));

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();
        Assert.Equal([3, 9, 9, 9, 9], PaddingsOf(app, "a", "b", "item0", "item1", "item2"));
        Assert.Equal(2, (await DroppedAsync(client)).Length);
    }

    /// <summary>
    /// A part that is not shown during a hot reload is compared when it is made: its value stays when the app gives the same as before, and
    /// goes when the code gives another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A box that a signal shows, and a padding that the root reads.
    ///
    /// Steps:
    /// - Try a padding on the box; hide it; rebuild the windows, with another padding or not; show it.
    ///
    /// Expected:
    /// - The box has the tried padding when the code gives the same, and the code's otherwise.
    /// </remarks>
    /// <param name="later">The padding of the later code.</param>
    /// <param name="shown">The padding shown in the end.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1, 9)]
    [InlineData(3, 3)]
    public async Task HotReload_WithThePartHidden_ComparesItWhenItIsMade(int later, int shown)
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int padding = 1;
        var isShown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Show(isShown, () => Part("box", padding))));
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();
        _ = await tools.SetAsync(client, "box", "Padding", "9");
        isShown.Set(false);
        _ = app.PumpAndSettle();

        padding = later;
        HotReload.RebuildAll();
        isShown.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal([shown], PaddingsOf(app, "box"));
        Assert.Equal(shown == 9 ? 0 : 1, (await DroppedAsync(client)).Length);
    }

    /// <summary>
    /// The tree and the picture tell how many values are tried, and say nothing with none; the values stay when the program goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes.
    ///
    /// Steps:
    /// - Ask for the tree; try a value on each and disconnect; connect again and ask for the tree and a picture; take them away and ask
    ///   again.
    ///
    /// Expected:
    /// - No number, 2, and no number.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tree_TellsHowManyValuesAreTried()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Part("a", 1), Part("b", 1)),
            new HeadlessOptions { Renderer = () => new FakeRenderer([]) }
        );
        using var tools = new Tools(app);
        await using (PipeClient first = await tools.ConnectAsync())
        {
            Assert.False((await TreeAsync(first)).TryGetProperty("triedValues", out _));
            _ = await tools.SetAsync(first, "a", "Padding", "9");
            _ = await tools.SetAsync(first, "b", "Padding", "9");
        }

        await using PipeClient client = await tools.ConnectAsync();
        Assert.Equal(2, (await TreeAsync(client)).GetProperty("triedValues").GetInt32());
        Assert.Equal(2, (await PictureAsync()).GetProperty("triedValues").GetInt32());
        _ = await Tools.AskAsync(app, client, """{"id":3,"command":"unset_style"}""");
        Assert.False((await TreeAsync(client)).TryGetProperty("triedValues", out _));
        Assert.False((await PictureAsync()).TryGetProperty("triedValues", out _));

        async Task<JsonElement> PictureAsync() => (await Tools.AskAsync(app, client, """{"id":4,"command":"screenshot"}""")).GetProperty("result");
    }

    /// <summary>
    /// Values tried in two windows of one app are each window's: a part that one window makes again shows its value again while the other
    /// window has one too, and also after that one was taken away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a box that a signal shows.
    ///
    /// Steps:
    /// - Try a padding on each box. Make the second window's box again; read. Take the first window's value away; make the second's again;
    ///   read.
    ///
    /// Expected:
    /// - The second box has its tried padding both times, and the first the app's at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PartMadeAgain_InASecondWindow_ShowsItsValue()
    {
        var isShown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Part("first", 1)));
        HeadlessWindow second = app.OpenWindow(() => Column(Show(isShown, static () => Part("second", 1))));
        _ = app.PumpAndSettle();
        using var tools = new Tools(app);
        await using PipeClient client = await tools.ConnectAsync();
        _ = await tools.SetAsync(client, "first", "Padding", "9");
        string request =
            "{\"id\":2,\"command\":\"set_style\",\"window\":2,\"node\":\""
            + NodeWriter.IdOf(second.Find("second").Node)
            + "\",\"name\":\"Padding\",\"value\":\"7\"}";
        JsonElement tried = await Tools.AskAsync(app, client, request);
        Assert.True(tried.TryGetProperty("result", out _), tried.ToString());

        float both = MakeAgain();
        _ = await tools.UnsetAsync(client, "first");
        float alone = MakeAgain();

        Assert.Equal((7f, 7f), (both, alone));
        Assert.Equal([1], PaddingsOf(app, "first"));

        float MakeAgain()
        {
            isShown.Set(false);
            _ = app.PumpAndSettle();
            isShown.Set(true);
            _ = app.PumpAndSettle();
            return app.Tree.Nodes.GetRef(second.Find("second").Node).Layout.Style.Padding.Top.ResolveOrZero(0);
        }
    }

    private static Element Part(string name, int padding) => Box().Padding(padding).TestId(name);

    // The box of a virtualized list, five rows high.
    private static Element List() => Box().Width(100).Height(50).Overflow(Overflow.Visible, Overflow.Scroll);

    private static float[] PaddingsOf(HeadlessApp app, params string[] names) =>
        [.. names.Select(name => app.Core.Tree.Nodes.GetRef(app.Find(name).Node).Layout.Style.Padding.Top.ResolveOrZero(0))];

    private static async Task<JsonElement> ChangesAsync(PipeClient client) =>
        (await client.AskAsync("""{"id":2,"command":"style_changes"}""")).GetProperty("result");

    private static async Task<JsonElement> TreeAsync(PipeClient client) =>
        (await client.AskAsync("""{"id":2,"command":"tree"}""")).GetProperty("result");

    private static async Task<(string? TestId, string? Reason, string? App)[]> DroppedAsync(PipeClient client) =>
        [
            .. (await ChangesAsync(client))
                .GetProperty("droppedValues")
                .EnumerateArray()
                .Select(dropped =>
                    (dropped.GetProperty("testId").GetString(), dropped.GetProperty("reason").GetString(), dropped.GetProperty("app").GetString())
                ),
        ];
}
