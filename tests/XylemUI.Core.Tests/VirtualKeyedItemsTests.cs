using System.Collections;
using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The items that know their keys (IKeyedItems, design §13.1, "画面を止めない並べ替えと絞り込み"): a virtualized list makes no index
// of its own for them. The list is a box 200 wide and 100 high of 1,000 rows, each 10 to 16 high and measured as it is made.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualKeyedItemsTests(UiThreadFixture ui)
{
    private const int Count = 1_000;

    /// <summary>
    /// A list of items that know their keys shows the same rows at the same places as one of plain items, through orders, items taken
    /// out and put back, and changes from one kind to the other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two lists of the same 1,000 items, drawn once; one takes plain arrays, the other items that know their keys, or each kind in turn.
    ///
    /// Steps:
    /// - 60 times, from a fixed seed: scroll both by the same distance, or give both the same new order of some or all of the items;
    ///   run a frame of each.
    ///
    /// Expected:
    /// - The offsets, the contents' lengths, and the items made with their boxes are equal after each frame.
    /// </remarks>
    /// <param name="inTurn">Whether the second list takes each kind in turn.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rows_AreThoseOfPlainItems(bool inTurn) =>
        ui.Invoke(() =>
        {
            var random = new Random(2466);
            using var plain = new Scene();
            using var keyed = new Scene();
            for (int step = 0; step < 60; step++)
            {
                if (random.Next(2) == 0)
                {
                    var by = new Vector2(0, random.Next(-400, 900));
                    plain.List.Scroll.ScrollTo(plain.List.Scroll.OffsetValue + by);
                    keyed.List.Scroll.ScrollTo(keyed.List.Scroll.OffsetValue + by);
                }
                else
                {
                    int[] order = [.. Enumerable.Range(0, Count)];
                    random.Shuffle(order);
                    order = order[..random.Next(Count / 2, Count + 1)];
                    plain.Items.Set(order);
                    keyed.Items.Set(inTurn && step % 2 == 0 ? [.. order] : new Keyed(order));
                }

                plain.Frame();
                keyed.Frame();
                Assert.Equal(plain.List.Scroll.OffsetValue, keyed.List.Scroll.OffsetValue);
                Assert.Equal(plain.List.PositionOf(plain.Items.Peek().Count), keyed.List.PositionOf(keyed.Items.Peek().Count));
                Assert.Equal(plain.Rows(), keyed.Rows());
            }
        });

    /// <summary>
    /// A new order of items that know their keys asks the key function for no item, and the items for the keys of a few indices alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of 1,000 items that know their keys, drawn once.
    ///
    /// Steps:
    /// - Count the calls of the key function; give the list the items in the opposite order; run a frame. Count the keys the new items
    ///   were asked for by an index.
    ///
    /// Expected:
    /// - No call; fewer than 100 keys, with ten rows in view.
    /// </remarks>
    [Fact]
    public void NewOrder_ReadsNoKey() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            scene.Items.Set(new Keyed([.. Enumerable.Range(0, Count)]));
            scene.Frame();
            int before = scene.KeysRead;

            var turned = new Keyed([.. Enumerable.Range(0, Count).Reverse()]);
            scene.Items.Set(turned);
            scene.Frame();

            Assert.Equal(before, scene.KeysRead);
            Assert.InRange(turned.KeysRead, 1, 99);
            Assert.NotEmpty(scene.Rows());
        });

    // The items 0 to 999 in an order, and the place of each.
    private sealed class Keyed : IReadOnlyList<int>, IKeyedItems<int>
    {
        private readonly int[] _order;
        private readonly int[] _at = new int[VirtualKeyedItemsTests.Count];

        public Keyed(int[] order)
        {
            _order = order;
            Array.Fill(_at, -1);
            for (int i = 0; i < order.Length; i++)
            {
                _at[order[i]] = i;
            }
        }

        public int Count => _order.Length;

        public int this[int index] => _order[index];

        public int KeysRead { get; private set; }

        public int KeyAt(int index)
        {
            KeysRead++;
            return _order[index];
        }

        public bool TryIndexOf(int key, out int index)
        {
            index = _at[key];
            return index >= 0;
        }

        public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)_order).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly Dictionary<int, NodeHandle> _rows = [];
        private readonly UiTree _tree = new();
        private readonly CountingScheduler _scheduler = new();
        private readonly ScopeHandle _scope;
        private readonly WindowFrames _frames;

        public Scene()
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new CountingTarget(), _atlas, _scheduler, Color.FromRgb(0x808080));
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box().Width(200).Height(100).Overflow(Overflow.Visible, Overflow.Scroll);
                    _tree.AppendChild(root, Column(box.VirtualFor(Items, KeyOf, Render, List, new VirtualOptions { CacheExtent = 0 })).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(400, 300), 1);
        }

        public Signal<IReadOnlyList<int>> Items { get; } = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Count)]);

        public VirtualListState List { get; } = new();

        public int KeysRead { get; private set; }

        public void Frame() => _scheduler.Run();

        // The items whose rows are made, and their boxes in the window.
        public (int Item, Rect Box)[] Rows() =>
            [
                .. _rows
                    .Where(row => _tree.Nodes.IsAlive(row.Value))
                    .OrderBy(static row => row.Key)
                    .Select(row => (row.Key, _frames.WindowBox(row.Value))),
            ];

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private int KeyOf(int item)
        {
            KeysRead++;
            return item;
        }

        private Element Render(IReadOnlySignal<int> item)
        {
            Element row = Box().Height(10 + (item.Get() % 7));
            _rows[item.Get()] = row.Node;
            return row;
        }
    }
}
