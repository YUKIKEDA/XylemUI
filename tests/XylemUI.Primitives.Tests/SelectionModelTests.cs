using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The selection model of the lists (row B4, design §13.1, "The selection model"): the modes, the ranges, the anchor, selecting all as
// the keys left out, and the version signal that tells a change.
public sealed class SelectionModelTests
{
    private static readonly string[] Items = ["a", "b", "c", "d", "e"];

    /// <summary>
    /// In <see cref="SelectionMode.Single"/>, selecting an item replaces the one selected and makes it the anchor; a range selects its
    /// end alone; Toggle and Deselect take the item out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode Single.
    ///
    /// Steps:
    /// - Select "a", then "c"; read. SelectRange of the items from 0 to 3; read. Toggle "d"; read. Select "b"; Deselect "b"; read.
    ///
    /// Expected:
    /// - "c" alone, anchor "c"; "d" alone, anchor still "c"; none; none, anchor "b".
    /// </remarks>
    [UiFact]
    public void Single_SelectReplaces_AndARangeSelectsItsEnd()
    {
        var selection = new SelectionModel<string>();

        selection.Select("a");
        selection.Select("c");
        string first = Text(selection);
        selection.SelectRange(Items, k => k, 0, 3);
        string range = Text(selection);
        selection.Toggle("d");
        string toggled = Text(selection);
        selection.Select("b");
        selection.Deselect("b");

        Assert.Equal("c|anchor c", first);
        Assert.Equal("d|anchor c", range);
        Assert.Equal("|anchor d", toggled);
        Assert.Equal("|anchor b", Text(selection));
    }

    /// <summary>
    /// In <see cref="SelectionMode.Multiple"/>, the ranges add and take out the items between their ends, both included and in either
    /// order, and keep the anchor; Toggle adds and takes out one item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode Multiple.
    ///
    /// Steps:
    /// - Toggle "a". SelectRange from 3 to 1; read. DeselectRange from 2 to 3; read. Toggle "a"; read.
    ///
    /// Expected:
    /// - "a b c d" with the anchor "a"; "a b"; "b" with the anchor "a".
    /// </remarks>
    [UiFact]
    public void Multiple_RangesAddAndTakeOut_BothEndsIncluded()
    {
        var selection = new SelectionModel<string>(SelectionMode.Multiple);

        selection.Toggle("a");
        selection.SelectRange(Items, k => k, 3, 1);
        string added = Text(selection);
        selection.DeselectRange(Items, k => k, 2, 3);
        string taken = Text(selection);
        selection.Toggle("a");

        Assert.Equal("a b c d|anchor a", added);
        Assert.Equal("a b|anchor a", taken);
        Assert.Equal("b|anchor a", Text(selection));
    }

    /// <summary>
    /// After <see cref="SelectionModel{TKey}.SelectAll"/>, every key is selected, also one the selection never saw; a key taken out
    /// is left out; the count is the items' less the keys left out; Clear selects none and forgets the anchor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode Extended of 100,000 items (its item count set as a list sets it), with "a" toggled.
    ///
    /// Steps:
    /// - SelectAll; read IsSelected of "z" and Count. Deselect "z"; read IsSelected of "z", of "y", and Count. Select "z"; read
    ///   Count. Clear; read IsSelected of "y", Count, and the anchor.
    ///
    /// Expected:
    /// - true, 100,000; false, true, 99,999; 100,000; false, 0, no anchor.
    /// </remarks>
    [UiFact]
    public void SelectAll_SelectsEveryKey_AndKeepsTheKeysLeftOut()
    {
        var selection = new SelectionModel<string>(SelectionMode.Extended) { ItemCount = 100_000 };
        selection.Toggle("a");

        selection.SelectAll();
        var seen = new List<string> { $"{selection.IsSelected("z")} {selection.Count}" };
        selection.Deselect("z");
        seen.Add($"{selection.IsSelected("z")} {selection.IsSelected("y")} {selection.Count}");
        selection.Select("z");
        seen.Add($"{selection.Count}");
        selection.Clear();
        seen.Add($"{selection.IsSelected("y")} {selection.Count} {selection.TryGetAnchor(out _)}");

        Assert.Equal(["True 100000", "False True 99999", "100000", "False 0 False"], seen);
    }

    /// <summary>
    /// A selection of <see cref="SelectionMode.None"/> selects nothing, and one of <see cref="SelectionMode.Single"/> does not select
    /// all: both throw; a mode that is none of the four throws at construction.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode None and one of the mode Single.
    ///
    /// Steps:
    /// - Select, Toggle, and SelectRange on None; SelectAll on Single and on None; construct with the mode 9.
    ///
    /// Expected:
    /// - InvalidOperationException for each but the last, ArgumentOutOfRangeException for it.
    /// </remarks>
    [UiFact]
    public void ModesThatDoNotSelect_Throw()
    {
        var none = new SelectionModel<string>(SelectionMode.None);
        var single = new SelectionModel<string>();

        _ = Assert.Throws<InvalidOperationException>(() => none.Select("a"));
        _ = Assert.Throws<InvalidOperationException>(() => none.Toggle("a"));
        _ = Assert.Throws<InvalidOperationException>(() => none.SelectRange(Items, k => k, 0, 1));
        _ = Assert.Throws<InvalidOperationException>(single.SelectAll);
        _ = Assert.Throws<InvalidOperationException>(none.SelectAll);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SelectionModel<string>((SelectionMode)9));
    }

    /// <summary>
    /// A range whose end is not an index of the items throws, and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode Multiple with "a" selected.
    ///
    /// Steps:
    /// - SelectRange from 0 to 5 and from -1 to 2 over the five items; DeselectRange from 0 to 5.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException each time; "a" alone selected.
    /// </remarks>
    [UiFact]
    public void Range_OutOfTheItems_Throws()
    {
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        selection.Select("a");

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => selection.SelectRange(Items, k => k, 0, 5));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => selection.SelectRange(Items, k => k, -1, 2));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => selection.DeselectRange(Items, k => k, 0, 5));

        Assert.Equal("a|anchor a", Text(selection));
    }

    /// <summary>
    /// A computation that read <see cref="SelectionModel{TKey}.IsSelected"/> runs again after each change of the selection, and
    /// SelectedKeys lists the keys in the order of the items given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode Extended; a computed of IsSelected("c") that counts its runs.
    ///
    /// Steps:
    /// - Read it; Select "c"; read; SelectAll; read; Deselect "c"; read. Read SelectedKeys over the five items.
    ///
    /// Expected:
    /// - false, true, true, false, after 4 runs; "a b d e".
    /// </remarks>
    [UiFact]
    public void Change_RunsAComputationThatRead_AndKeysListInTheItemsOrder()
    {
        var selection = new SelectionModel<string>(SelectionMode.Extended) { ItemCount = Items.Length };
        int runs = 0;
        Computed<bool> isC = Computed.Create(() =>
        {
            runs++;
            return selection.IsSelected("c");
        });

        var seen = new List<bool> { isC.Get() };
        selection.Select("c");
        seen.Add(isC.Get());
        selection.SelectAll();
        seen.Add(isC.Get());
        selection.Deselect("c");
        seen.Add(isC.Get());

        Assert.Equal([false, true, true, false], seen);
        Assert.Equal(4, runs);
        Assert.Equal("a b d e", string.Join(' ', selection.SelectedKeys(Items, k => k)));
    }

    /// <summary>
    /// Selecting all of 100,000 items and clearing again allocates nothing: the selection holds the keys left out, none (design
    /// §13.1, "The selection model", the design PR's measurement 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection of the mode Extended of 100,000 int keys.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: SelectAll, then Clear.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    [UiFact]
    public void SelectAll_OfManyItems_AllocatesNothing()
    {
        var selection = new SelectionModel<int>(SelectionMode.Extended) { ItemCount = 100_000 };

        _ = PerformanceAssert.DoesNotAllocate(1_000, _ =>
        {
            selection.SelectAll();
            selection.Clear();
        });
    }

    // The keys selected among the five items, and the anchor.
    private static string Text(SelectionModel<string> selection) =>
        string.Join(' ', selection.SelectedKeys(Items, k => k))
        + "|"
        + (selection.TryGetAnchor(out string anchor) ? "anchor " + anchor : "no anchor");
}
