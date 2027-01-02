using System.Collections;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// A list box over items that know their keys (IKeyedItems, design §13.1, "画面を止めない並べ替えと絞り込み"): it asks them for the
// index of a key, and makes no index of its own.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// The focus, the selection, and the keys follow the items through new orders, items taken out, and a change to the other kind of
    /// list, whether or not the items know their keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of i0 to i99, its first row focused.
    ///
    /// Steps:
    /// - Down, Shift+Down. Give the items in the opposite order; Down. Take i0 and i3 out; Up, Shift+Down. Give i0 to i99 as an
    ///   array; Down. Read the focused row and the selection after each step.
    ///
    /// Expected:
    /// - i2 [i1 i2]; after the opposite order i2 [i2 i1], and i1 [i1]; after the items are out i1 [i1], i2 [i2], and i1 [i2 i1]; as an
    ///   array i1 [i1 i2], and i2 [i2].
    /// </remarks>
    /// <param name="keyed">Whether the items know their keys until the last step.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keyed_FocusAndSelectionFollowTheItems(bool keyed)
    {
        string[] all = [.. Enumerable.Range(0, 100).Select(static i => $"i{i}")];
        IReadOnlyList<string> Give(IEnumerable<string> items) => keyed ? new KeyedItems([.. items]) : [.. items];
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        Put(Give(all));
        List<string> seen = [];

        seen.Add(scene.Keys((Key.Down, KeyModifiers.None), (Key.Down, KeyModifiers.Shift))[^1]);
        Put(Give(all.Reverse()));
        seen.Add(scene.State());
        seen.AddRange(scene.Keys((Key.Down, KeyModifiers.None)));
        Put(Give(all.Reverse().Where(static i => i is not ("i0" or "i3"))));
        seen.Add(scene.State());
        seen.AddRange(scene.Keys((Key.Up, KeyModifiers.None), (Key.Down, KeyModifiers.Shift)));
        Put(all);
        seen.Add(scene.State());
        seen.AddRange(scene.Keys((Key.Down, KeyModifiers.None)));

        Assert.Equal(["i2 [i1 i2]", "i2 [i2 i1]", "i1 [i1]", "i1 [i1]", "i2 [i2]", "i1 [i2 i1]", "i1 [i1 i2]", "i2 [i2]"], seen);

        void Put(IReadOnlyList<string> items)
        {
            scene.Items.Set(items);
            _ = scene.App.PumpAndSettle();
        }
    }

    /// <summary>
    /// A selected item that is out of the new items leaves the selection, and the row focused last is let go with its item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list of i0 to i99 that know their keys; i1 and i3 are selected, and i3 is focused.
    ///
    /// Steps:
    /// - Give the items without i3.
    ///
    /// Expected:
    /// - Only i1 is selected, and no row of i3 is made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keyed_ItemTakenOut_LeavesTheSelection()
    {
        string[] all = [.. Enumerable.Range(0, 100).Select(static i => $"i{i}")];
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, focus: "i3");
        scene.Items.Set(new KeyedItems(all));
        scene.Preset("i1 i3");

        scene.Items.Set(new KeyedItems([.. all.Where(static i => i != "i3")]));
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[i1]", scene.SelectionText());
        Assert.False(scene.HasRow("i3"));
    }

    /// <summary>
    /// A new order of items that know their keys asks the list's key function for the rows it makes at most, and not for each item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 1,000 items that know their keys, drawn; ten rows show. The list counts the calls of its key function.
    ///
    /// Steps:
    /// - Give the items in the opposite order, and draw.
    ///
    /// Expected:
    /// - Fewer than 100 calls; the list stays at i0, now the last item, and makes rows of the items before it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keyed_NewOrder_ReadsNoKeyOfEachItem()
    {
        string[] all = [.. Enumerable.Range(0, 1_000).Select(static i => $"i{i}")];
        var items = Signal.Create<IReadOnlyList<string>>(new KeyedItems(all));
        int calls = 0;
        HashSet<string> made = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ListBox(
                    items,
                    s =>
                    {
                        calls++;
                        return s;
                    },
                    new SelectionModel<string>(SelectionMode.Single),
                    row =>
                    {
                        _ = made.Add(row.Item.Get());
                        return Box().Width(200).Height(20);
                    }
                )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        made.Clear();
        calls = 0;

        items.Set(new KeyedItems([.. all.Reverse()]));
        _ = app.PumpAndSettle();

        Assert.InRange(calls, 0, 99);
        Assert.NotEmpty(made);
    }

    // Items whose key is the item itself, and the place of each.
    private sealed class KeyedItems(string[] items) : IReadOnlyList<string>, IKeyedItems<string>
    {
        private readonly Dictionary<string, int> _at = items.Index().ToDictionary(static i => i.Item, static i => i.Index);

        public int Count => items.Length;

        public string this[int index] => items[index];

        public string KeyAt(int index) => items[index];

        public bool TryIndexOf(string key, out int index)
        {
            if (_at.TryGetValue(key, out index))
            {
                return true;
            }

            index = -1;
            return false;
        }

        public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
