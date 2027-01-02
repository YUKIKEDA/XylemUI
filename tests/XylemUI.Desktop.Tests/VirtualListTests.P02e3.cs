using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A virtualized list of a list signal (row P02e3, design §3.4, "並びの一部の差し替え"): its splices against the same changes given to
// the overload of a signal of a list, the rows a batch keeps, and the anchor.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// Random splices of a list signal leave its list as the same changes leave a list given as a signal of a list: the rows made,
    /// the scroll position, the rows that show, and the positions of the rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two lists side by side, 200 x 300 each, of the same 2,000 items, each fifth row 60 high and the others 20, with an estimated
    ///   extent of 20: one fed by a list signal, the other by a signal of a list; seeds 1 to 3.
    ///
    /// Steps:
    /// - 150 steps at random, each settled: an insert of 0 to 40 new items, a removal of 0 to 40 items, a move of 1 to 40 items
    ///   (removed and put back elsewhere in one batch, which keeps their measured lengths), the removal of the rows around the
    ///   viewport's start, or a scroll to a random position. The list signal takes Splice; the other takes Set of the same items.
    ///
    /// Expected:
    /// - After each step the two lists agree on the scroll position, the range that shows, the first and last row laid out and their
    ///   number, and the positions of 10 random rows and of the end; at each of those rows' start, just before it, and 7.5 into it,
    ///   the two give the same row for the position.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ListSignal_RandomSplices_MatchTheListGivenWhole(int seed)
    {
        var random = new Random(seed);
        var model = Enumerable.Range(0, 2_000).ToList();
        int next = 2_000;
        ListSignal<int, int> spliced = Signal.CreateList<int, int>(model.ToArray(), static i => i);
        Signal<IReadOnlyList<int>> whole = Signal.Create<IReadOnlyList<int>>(model.ToArray());
        var splicedState = new VirtualListState();
        var wholeState = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(SplicedList(spliced, splicedState, focusable: false), MixedList(whole, wholeState, focusable: false))
        );
        _ = app.PumpAndSettle();
        for (int step = 0; step < 150; step++)
        {
            int kind = random.Next(5);
            if (kind == 4)
            {
                float to = random.Next((int)wholeState.Scroll.MaxOffset.Get().Y + 1);
                splicedState.Scroll.ScrollTo(new Vector2(0, to));
                wholeState.Scroll.ScrollTo(new Vector2(0, to));
            }
            else if (kind == 2 && model.Count > 1)
            {
                int from = random.Next(model.Count);
                int count = 1 + random.Next(Math.Min(40, model.Count - from));
                int[] moved = model.GetRange(from, count).ToArray();
                model.RemoveRange(from, count);
                int at = random.Next(model.Count + 1);
                model.InsertRange(at, moved);
                ReactiveRuntime.Batch(() =>
                {
                    spliced.Splice(from, count, []);
                    spliced.Splice(at, 0, moved);
                });
                whole.Set(model.ToArray());
            }
            else
            {
                int start;
                int remove;
                if (kind == 3)
                {
                    // The rows around the viewport's start, so that the anchor's row goes.
                    start = Math.Max(0, splicedState.VisibleRange.Get().Start - random.Next(5));
                    remove = Math.Min(model.Count - start, random.Next(1, 15));
                }
                else
                {
                    start = random.Next(model.Count + 1);
                    remove = kind == 1 ? random.Next(Math.Min(40, model.Count - start) + 1) : 0;
                }

                int[] insert = kind == 0 ? [.. Enumerable.Range(next, random.Next(41))] : [];
                next += insert.Length;
                model.RemoveRange(start, remove);
                model.InsertRange(start, insert);
                spliced.Splice(start, remove, insert);
                whole.Set(model.ToArray());
            }

            _ = app.PumpAndSettle();
            Assert.Equal(model, spliced.ToArray());
            Assert.Equal(wholeState.Scroll.Offset.Get().Y, splicedState.Scroll.Offset.Get().Y);
            Assert.Equal(wholeState.VisibleRange.Get(), splicedState.VisibleRange.Get());
            IVirtualHost splicedHost = splicedState.Host!;
            IVirtualHost wholeHost = wholeState.Host!;
            Assert.Equal(RowsOf(app, wholeHost), RowsOf(app, splicedHost));
            Assert.Equal(wholeHost.ContentLength(), splicedHost.ContentLength());
            for (int k = 0; k < 10 && model.Count > 0; k++)
            {
                int index = random.Next(model.Count);
                Assert.Equal(wholeHost.PositionOf(index), splicedHost.PositionOf(index));
                float start = wholeHost.PositionOf(index);
                foreach (float position in (ReadOnlySpan<float>)[start, MathF.BitDecrement(start), start + 7.5f])
                {
                    Assert.Equal(wholeHost.IndexAt(position), splicedHost.IndexAt(position));
                }
            }
        }
    }

    /// <summary>
    /// Items removed and put back in one batch keep their rows, with the nodes, the state, and the focus inside them; a row removed
    /// for good goes when the batch ends, and takes the focus with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list signal of 1,000 focusable rows 20 high; row 5 focused; row 7's node noted.
    ///
    /// Steps:
    /// - In one batch, remove rows 3 to 9 and put 5 and 7 back at 0; read inside the batch whether row 5 is laid out; settle.
    /// - Then remove row 5 alone; settle.
    ///
    /// Expected:
    /// - Inside the batch, row 5 is not laid out and its node is alive. After it, rows 5 and 7 are the first two rows with the same
    ///   nodes, row 5 still has the focus, and rows 3, 4, 6, 8, and 9 are gone.
    /// - After the removal of row 5 its node is gone and nothing has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_ItemsMovedInOneBatch_KeepTheirRowsAndFocus()
    {
        ListSignal<int, int> items = Signal.CreateList<int, int>([.. Enumerable.Range(0, 1_000)], static i => i);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => SplicedList(items, state, focusable: true, height: 20));
        _ = app.PumpAndSettle();
        NodeHandle five = app.Find("row5").Node;
        NodeHandle seven = app.Find("row7").Node;
        Assert.True(app.Focus(app.Find("row5")));
        _ = app.PumpAndSettle();

        bool laidOutInside = true;
        bool aliveInside = false;
        ReactiveRuntime.Batch(() =>
        {
            items.Splice(3, 7, []);
            laidOutInside = state.Host!.LaysOut(five, out _);
            aliveInside = app.Tree.Nodes.IsAlive(five);
            items.Splice(0, 0, [5, 7]);
        });
        _ = app.PumpAndSettle();

        Assert.False(laidOutInside);
        Assert.True(aliveInside);
        Assert.Equal(five, app.Find("row5").Node);
        Assert.Equal(seven, app.Find("row7").Node);
        Assert.True(state.Host!.LaysOut(five, out int fiveAt));
        Assert.Equal(0, fiveAt);
        Assert.Equal(five, app.Tree.MainWindow.Focus.Focused);
        Assert.Empty(app.FindAll("row3"));
        Assert.Empty(app.FindAll("row9"));

        items.Splice(0, 1, []);
        _ = app.PumpAndSettle();

        Assert.False(app.Tree.Nodes.IsAlive(five));
        Assert.True(app.Tree.MainWindow.Focus.Focused.IsNone);
    }

    /// <summary>
    /// A splice reads and writes only the rows it changes: its cost does not grow with the number of items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list signal of 1,000,000 rows 20 high, settled.
    ///
    /// Steps:
    /// - Insert 10 items at 500,000 and settle; then remove them and settle.
    ///
    /// Expected:
    /// - The count is 1,000,010 and then 1,000,000 again; the rows at the top are still rows 0 to 27, with the same nodes; the
    ///   content length grows by 200 and shrinks back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_SpliceInAMillionRows_ChangesOnlyItsRows()
    {
        ListSignal<int, int> items = Signal.CreateList<int, int>([.. Enumerable.Range(0, 1_000_000)], static i => i);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => SplicedList(items, state, focusable: false, height: 20));
        _ = app.PumpAndSettle();
        NodeHandle top = app.Find("row0").Node;
        float length = state.Host!.ContentLength();

        items.Splice(500_000, 0, [.. Enumerable.Range(-10, 10)]);
        _ = app.PumpAndSettle();

        Assert.Equal(1_000_010, state.Host!.Count);
        Assert.Equal(length + 200, state.Host.ContentLength());
        Assert.Equal((0, 27, 28), RowsOf(app, state.Host));
        Assert.Equal(top, app.Find("row0").Node);

        items.Splice(500_000, 10, []);
        _ = app.PumpAndSettle();

        Assert.Equal(1_000_000, state.Host.Count);
        Assert.Equal(length, state.Host.ContentLength());
        Assert.Equal(top, app.Find("row0").Node);
    }

    // A box 200 x 300 that scrolls vertically, with a row for each item of a list signal: each fifth 60 high and the others 20, or
    // all of one height, with an estimated extent of 20.
    private static Element SplicedList(ListSignal<int, int> items, VirtualListState state, bool focusable, float? height = null) =>
        Box()
            .Width(200)
            .Height(300)
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .VirtualFor(
                items,
                item =>
                {
                    Element row = Box().Height(height ?? (item.Get() % 5 == 0 ? 60 : 20)).TestId($"row{item.Get()}");
                    return focusable ? row.Focusable() : row;
                },
                state,
                new VirtualOptions { EstimatedExtent = 20 }
            );

    // The first and last index of the rows a list lays out, and their number; (-1, -1, 0) when it lays out none.
    private static (int First, int Last, int Count) RowsOf(HeadlessApp app, IVirtualHost host)
    {
        NodeHandle box = app.Tree.Nodes.GetRef(app.RootNode).FirstChild;
        var boxes = new Stack<NodeHandle>();
        boxes.Push(app.RootNode);
        while (boxes.Count > 0)
        {
            NodeHandle node = boxes.Pop();
            if (app.Tree.VirtualHostOf(node) == host)
            {
                box = node;
                break;
            }

            for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                boxes.Push(child);
            }
        }

        var indices = new List<int>();
        for (NodeHandle row = app.Tree.Nodes.GetRef(box).FirstChild; !row.IsNone; row = app.Tree.Nodes.GetRef(row).NextSibling)
        {
            if (host.LaysOut(row, out int index))
            {
                indices.Add(index);
            }
        }

        return indices.Count == 0 ? (-1, -1, 0) : (indices.Min(), indices.Max(), indices.Count);
    }

    /// <summary>
    /// A list signal whose rows loop is made as a list of items whose rows loop: its rows are made once, and a splice that keeps the
    /// items' number gives the rows their new items and makes none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list signal of 12 items whose rows are 20 high, in a box 140 high that scrolls, with rows that loop; the rows' item signals
    ///   kept in the order they are made.
    ///
    /// Steps:
    /// - Read the positions' count and the rows made. Splice item 0 out and 100 in at 0; read the rows made and their items.
    ///
    /// Expected:
    /// - 1,200 positions and 12 rows made; after the splice still 12, the first showing 100 and the others 1 to 11.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_Loop_MakesTheRowsOnce_AndASpliceGivesThemTheItems()
    {
        ListSignal<int, int> items = Signal.CreateList<int, int>([.. Enumerable.Range(0, 12)], static i => i);
        var state = new VirtualListState();
        var values = new List<IReadOnlySignal<int>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    item =>
                    {
                        values.Add(item);
                        return Box().Height(20);
                    },
                    state,
                    new VirtualOptions { Loop = true }
                )
        );
        _ = app.PumpAndSettle();
        (int count, int made) = (state.Host!.Count, values.Count);

        items.Splice(0, 1, [100]);
        _ = app.PumpAndSettle();

        Assert.Equal((1_200, 12), (count, made));
        Assert.Equal(12, values.Count);
        Assert.Equal([100, .. Enumerable.Range(1, 11)], values.Select(static v => v.Get()));
    }
}
