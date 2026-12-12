using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The list box of a list signal (row P02e3, design §3.4, "並びの一部の差し替え", and §13.1, "大きいツリーの開け閉め"): the keys a
// batch removes leave the selection when it ends, a key put back keeps its row and the focus, and a move by keys reads the list's
// version.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// The selected keys a batch removes leave the selection when it ends, the anchor among them; a key the batch puts back stays
    /// selected, keeps its row, and keeps the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of the mode Multiple over a list signal of i0 to i99; i3, i5, and i7 selected, i7 last (the anchor); i5 focused.
    ///
    /// Steps:
    /// - In one batch, remove i3 to i7 and put i5 back first; settle.
    ///
    /// Expected:
    /// - Inside the batch the selection still holds all three. After it, the selection is i5 alone, there is no anchor, i5 is the first
    ///   item, its row's node is the one it had, and it has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_RemovedSelectedKeys_LeaveTheSelectionWhenTheBatchEnds()
    {
        ListSignal<string, string> items = Signal.CreateList<string, string>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")], static s => s);
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        var rows = new Dictionary<string, NodeHandle>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ListBox(items, selection, look =>
                {
                    Element row = Box().Width(200).Height(20);
                    rows[look.Item.Get()] = row.Node;
                    return row;
                })
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        selection.Toggle("i3");
        selection.Toggle("i5");
        selection.Toggle("i7");
        Assert.True(app.Tree.Focus.Focus(rows["i5"]));
        _ = app.PumpAndSettle();
        NodeHandle five = rows["i5"];

        int insideCount = 0;
        ReactiveRuntime.Batch(() =>
        {
            items.Splice(3, 5, []);
            insideCount = selection.Count;
            items.Splice(0, 0, ["i5"]);
        });
        _ = app.PumpAndSettle();

        Assert.Equal(3, insideCount);
        Assert.Equal(["i5"], selection.SelectedKeys(items, static s => s));
        Assert.False(selection.TryGetAnchor(out _));
        Assert.Equal("i5", items[0]);
        Assert.Equal(five, rows["i5"]);
        Assert.Equal(five, app.Tree.Focus.Focused);
    }

    /// <summary>
    /// Alt and an arrow in a list box of a list signal moves the focused row when the app splices the list in the move's call, and
    /// leaves the focus on it: the list reads the list's version, which a splice changes, not its reference, which stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of the mode Single over a list signal of i0 to i99, whose move moves the keys with Splice; i0 focused.
    ///
    /// Steps:
    /// - Alt+Down three times; settle after each.
    ///
    /// Expected:
    /// - The items start i1 i2 i3 i0; i0's row has the focus, with the node it had.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_MoveByKeys_SplicesAndKeepsTheFocus()
    {
        ListSignal<string, string> items = Signal.CreateList<string, string>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")], static s => s);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var rows = new Dictionary<string, NodeHandle>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) =>
            {
                string[] moved = [.. Moved(items, keys, target)];
                items.Set(moved);
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ListBox(
                    items,
                    selection,
                    look =>
                    {
                        Element row = Box().Width(200).Height(20);
                        rows[look.Item.Get()] = row.Node;
                        return row;
                    },
                    options
                )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        NodeHandle zero = rows["i0"];
        Assert.True(app.Tree.Focus.Focus(zero));
        _ = app.PumpAndSettle();

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = app.PumpAndSettle();
        }

        Assert.Equal("i1 i2 i3 i0", string.Join(' ', items.Take(4)));
        Assert.Equal(zero, app.Tree.Focus.Focused);
    }
}
