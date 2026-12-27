using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

// The layouts and reads a theme's parts use that the elements' methods do not (design §13.1, "Theme"), in a headless window.
public sealed class ThemeLayoutTests
{
    /// <summary>
    /// The gaps a theme gives a layout from its spacing tokens, which an app can write, are refused when negative or not finite, as
    /// <see cref="ElementExtensions.Gap(Element, float)"/> refuses them (Issue #1188): the row keeps its gap.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree, without a window or an app (so that no font is loaded), holding a row whose gap is 4.
    ///
    /// Steps:
    /// - Give the gap to ThemeLayout.ColumnGap, to a new ThemeLayout.RowWrap, and to Primitive.GapIcons; read the row's gap.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException, and the row's gap is still 4.
    /// </remarks>
    /// <param name="gap">The gap.</param>
    [UiTheory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Gap_NegativeOrNotFinite_IsRefused(float gap)
    {
        var tree = new UiTree();
        var row = new Element(
            tree,
            tree.CreateNode(new LayoutStyle { Algorithm = new LayoutAlgorithm.Flex(new FlexProps { ColumnGap = LengthPercentage.Px(4) }) })
        );

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ThemeLayout.ColumnGap(row, gap));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ThemeLayout.RowWrap(row, gap));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Primitive.GapIcons(row, gap));
        var flex = (LayoutAlgorithm.Flex)tree.Nodes.GetRef(row.Node).Layout.Style.Algorithm;
        Assert.Equal(LengthPercentage.Px(4), flex.Props.ColumnGap);
    }

    /// <summary>
    /// <see cref="ThemeLayout.ShrinkingColumn"/> makes a column of any element, whose height may go to 0, and keeps the gap it had
    /// (Issue #2109).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree, without a window or an app (so that no font is loaded), holding a column and a row of gap 8, a column of no gap, and
    ///   a node of the default layout.
    ///
    /// Steps:
    /// - Give each to ThemeLayout.ShrinkingColumn; read its layout.
    ///
    /// Expected:
    /// - Each is a flex column of a least height of 0. The first two have the gap 8, and the others none.
    /// </remarks>
    [UiFact]
    public void ShrinkingColumn_KeepsTheGap()
    {
        var tree = new UiTree();
        var gap = LengthPercentage.Px(8);
        FlexProps plain = LayoutAlgorithm.Flex.Column.Props;
        FlexProps gapped = plain with { RowGap = gap, ColumnGap = gap };
        (LayoutAlgorithm Given, FlexProps Expected)[] cases =
        [
            (LayoutAlgorithm.Flex.Column.WithGap(gap), gapped),
            (LayoutAlgorithm.Flex.Row.WithGap(gap), gapped),
            (LayoutAlgorithm.Flex.Column, plain),
            (new LayoutStyle().Algorithm, plain),
        ];
        foreach ((LayoutAlgorithm given, FlexProps expected) in cases)
        {
            var element = new Element(tree, tree.CreateNode(new LayoutStyle { Algorithm = given }));
            _ = ThemeLayout.ShrinkingColumn(element);
            LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;

            Assert.Equal(expected, Assert.IsType<LayoutAlgorithm.Flex>(style.Algorithm).Props);
            Assert.Equal(Length.Px(0), style.MinHeight);
        }
    }

    /// <summary>
    /// <see cref="ThemeLayout.Siblings"/> says whether a sibling comes before and after an element, and a row whose siblings change
    /// is drawn again in the next frame with the new answer, as the Fluent timeline's rail needs (row B6, PR #1539).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column whose rows come from a list signal through <c>For</c>, at first [1, 2]; each row is a box
    ///   20 high whose draw function writes, for its key, what Siblings answers while it draws. An element made outside the tree.
    ///
    /// Steps:
    /// - Pump; set the list to [0, 1, 2, 3] and pump; set it to [2] and pump; read Siblings of the element outside the tree.
    ///
    /// Expected:
    /// - First 1 has a sibling after it and 2 one before it.
    /// - Then 0 has one after only, 1 and 2 both, and 3 one before only: the rows that were first and last are drawn again.
    /// - Then 2 has neither. The element outside the tree has neither.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Siblings_RowsComeAndGo_EachIsDrawnAgainWithItsNewSiblings()
    {
        Signal<IReadOnlyList<int>> keys = Signal.Create<IReadOnlyList<int>>([1, 2]);
        var seen = new Dictionary<int, (bool Before, bool After)>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column()
                .Width(100)
                .For(
                    keys,
                    static k => k,
                    key =>
                    {
                        int k = key.Get();
                        Element row = Box().Height(20);
                        return row.Draw((_, _) => seen[k] = ThemeLayout.Siblings(row));
                    }
                )
        );
        _ = app.PumpAndSettle();
        Assert.Equal([(1, (false, true)), (2, (true, false))], Sorted(seen));

        seen.Clear();
        keys.Set([0, 1, 2, 3]);
        _ = app.PumpAndSettle();
        Assert.Equal([(0, (false, true)), (1, (true, true)), (2, (true, true)), (3, (true, false))], Sorted(seen));

        seen.Clear();
        keys.Set([2]);
        _ = app.PumpAndSettle();
        Assert.Equal([(2, (false, false))], Sorted(seen));

        Assert.Equal((false, false), ThemeLayout.Siblings(default));
    }

    private static List<(int Key, (bool Before, bool After) Siblings)> Sorted(Dictionary<int, (bool Before, bool After)> seen) =>
        [.. seen.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value))];
}
