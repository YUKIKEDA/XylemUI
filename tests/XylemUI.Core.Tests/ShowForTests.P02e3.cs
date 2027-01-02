using static XylemUI.Elements;

namespace XylemUI.Tests;

// For over a list signal (row P02e3, design §2.7 and §3.4, "並びの一部の差し替え"): the rows a splice makes, removes, and moves, and
// the rows a batch keeps.
public sealed partial class ShowForTests
{
    /// <summary>
    /// Random splices leave For's rows in the list's order, with the node each key had, and each place signal at its row's index.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column filled by For (the overload with places) over a list signal of 200 numbers; the render notes each key's node and
    ///   place signal. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 200 splices at random: inserts of new keys, removals, replacements, and moves of 1 to 20 keys (removed and put back elsewhere
    ///   in one batch).
    ///
    /// Expected:
    /// - After each step the column's children are the nodes noted for the list's keys, in its order; each place signal reads its
    ///   index; the node of each key removed for good is freed; a moved key's node is the one it had, and its row was not made again.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void For_ListSignalSplices_KeepRowsByKeyInOrder(int seed) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var random = new Random(seed);
            var model = Enumerable.Range(0, 200).ToList();
            int next = 200;
            ListSignal<int, int> items = Signal.CreateList<int, int>(model.ToArray(), static i => i);
            var nodes = new Dictionary<int, NodeHandle>();
            var places = new Dictionary<int, IReadOnlySignal<int>>();
            var gone = new List<NodeHandle>();
            int makes = 0;
            Element column = default;
            scene.Mount(() =>
                column = Column()
                    .For(items, (item, place) =>
                    {
                        makes++;
                        Element row = Box().Height(10);
                        nodes[item.Get()] = row.Node;
                        places[item.Get()] = place;
                        return row;
                    })
            );

            for (int step = 0; step < 200; step++)
            {
                int kind = random.Next(4);
                int madeBefore = makes;
                if (kind == 3 && model.Count > 1)
                {
                    int from = random.Next(model.Count);
                    int count = 1 + random.Next(Math.Min(20, model.Count - from));
                    int[] moved = model.GetRange(from, count).ToArray();
                    model.RemoveRange(from, count);
                    int at = random.Next(model.Count + 1);
                    model.InsertRange(at, moved);
                    ReactiveRuntime.Batch(() =>
                    {
                        items.Splice(from, count, []);
                        items.Splice(at, 0, moved);
                    });
                    Assert.Equal(madeBefore, makes);
                }
                else
                {
                    int start = random.Next(model.Count + 1);
                    int remove = kind == 0 ? 0 : random.Next(Math.Min(20, model.Count - start) + 1);
                    int[] insert = kind == 1 ? [] : [.. Enumerable.Range(next, random.Next(21))];
                    next += insert.Length;
                    foreach (int key in model.GetRange(start, remove))
                    {
                        gone.Add(nodes[key]);
                    }

                    model.RemoveRange(start, remove);
                    model.InsertRange(start, insert);
                    items.Splice(start, remove, insert);
                }

                Assert.Equal(model.Select(key => nodes[key]), scene.ChildrenOf(column.Node));
                for (int i = 0; i < model.Count; i++)
                {
                    Assert.Equal(i, places[model[i]].Get());
                }

                Assert.All(gone, node => Assert.False(scene.Tree.Nodes.IsAlive(node)));
            }
        });

    /// <summary>
    /// A row whose key is removed and put back in one batch keeps its node and its focus; one removed for good loses the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column filled by For over a list signal of 0 to 9, each row focusable; the row of 4 focused; the window active.
    ///
    /// Steps:
    /// - In one batch, remove 2 to 5 and put 4 back first. Then remove 4.
    ///
    /// Expected:
    /// - After the batch the row of 4 is the first child, with the same node and the focus; the rows of 2, 3, and 5 are freed.
    /// - After the removal of 4 its node is freed and nothing has the focus.
    /// </remarks>
    [Fact]
    public void For_ListSignalBatchMove_KeepsTheRowAndItsFocus() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            ListSignal<int, int> items = Signal.CreateList<int, int>([.. Enumerable.Range(0, 10)], static i => i);
            var nodes = new Dictionary<int, NodeHandle>();
            Element column = default;
            scene.Mount(() =>
                column = Column()
                    .For(items, item =>
                    {
                        Element row = Box().Height(10).Focusable();
                        nodes[item.Get()] = row.Node;
                        return row;
                    })
            );
            scene.Input.SetActive(true);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(nodes[4]));

            ReactiveRuntime.Batch(() =>
            {
                items.Splice(2, 4, []);
                items.Splice(0, 0, [4]);
            });

            Assert.Equal(nodes[4], scene.ChildrenOf(column.Node)[0]);
            Assert.Equal(nodes[4], scene.Tree.MainWindow.Focus.Focused);
            Assert.False(scene.Tree.Nodes.IsAlive(nodes[2]));
            Assert.False(scene.Tree.Nodes.IsAlive(nodes[3]));
            Assert.False(scene.Tree.Nodes.IsAlive(nodes[5]));

            items.Splice(0, 1, []);

            Assert.False(scene.Tree.Nodes.IsAlive(nodes[4]));
            Assert.True(scene.Tree.MainWindow.Focus.Focused.IsNone);
        });
}
