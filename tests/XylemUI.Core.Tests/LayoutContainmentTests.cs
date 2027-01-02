using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// CSS containment (design §3.2, "containment", row L11): a box with size and layout containment is a layout boundary even where
// its parent reads its content, and the public methods check their arguments. Chrome's rectangles for the containments are the
// contain_* fixtures of xylemui.xml (TaffyFixtureTests). Every remark gives the arithmetic.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutContainmentTests(UiThreadFixture ui)
{
    private static readonly bool[] Sides = [false, true];

    /// <summary>
    /// A change inside a fixed-size flex item whose content the row read goes on to the row without containment, and stops at the
    /// item with size and layout containment (design §3.2, "containment", "境界").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: column, window 300 x 100. Row R holds item C, 120 x 60 (fixed, with an automatic minimum width that reads its
    ///   content), and leaf B, 30 x 10. C holds leaf L, whose content measures 30 x 10 and then 50 x 10.
    /// - Two trees: C without containment, and C with <see cref="Containment.Size"/> and <see cref="Containment.Layout"/>.
    ///
    /// Steps:
    /// - Lay out, record the nodes whose algorithm or measure function runs, make L's content 50 x 10, mark L for layout, and run
    ///   the pass.
    ///
    /// Expected:
    /// - On both sides R read C's content size (its automatic minimum); with containment that size is the stand-in's, so C is a
    ///   layout boundary only there.
    /// - Without containment, R runs again.
    /// - With containment, only C and L run. C stays at x 0, 120 x 60, B at x 120, 30 x 60 (the row stretches it), and L at 0, 120 x 10 (C, a block, stretches it), and
    ///   the tree is clean with no request left.
    /// </remarks>
    [Fact]
    public void ChangeInside_FixedFlexItem_StopsAtTheItemOnlyWithSizeAndLayoutContainment() =>
        ui.Invoke(() =>
        {
            foreach (bool contained in Sides)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle row = Box(tree, root, Row());
                LayoutStyle fixedStyle = Fixed(120, 60);
                NodeHandle item = Box(tree, row, contained ? fixedStyle with { Contain = Containment.Size | Containment.Layout } : fixedStyle);
                var content = new Size(30, 10);
                NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (_, _) => MeasureResult.Of(content.Width, content.Height));
                tree.AppendChild(item, leaf);
                NodeHandle b = Leaf(tree, row, 30, 10);
                LayOut(tree, root, 300, 100);
                Assert.True(Invalidation.ContentReadByParent(tree, in tree.Nodes.GetRef(item)));
                Assert.Equal(contained, Invalidation.IsLayoutBoundaryForInvalidation(tree, in tree.Nodes.GetRef(item)));

                var ran = new List<NodeHandle>();
                tree.LayoutRunHook = ran.Add;
                content = new Size(50, 10);
                Invalidation.MarkDirty(tree, leaf, DirtyFlags.Layout);
                LayoutEngine.RunLayoutPass(tree);

                Assert.Equal(!contained, ran.Contains(row));
                if (contained)
                {
                    Assert.All(ran, node => Assert.True(node == item || node == leaf));
                }

                Assert.Equal(new Rect(0, 0, 120, 60), tree.GetRect(item));
                Assert.Equal(new Rect(120, 0, 30, 60), tree.GetRect(b));
                Assert.Equal(new Rect(0, 0, 120, 10), tree.GetRect(leaf));
                Assert.True(IsLayoutClean(tree, root));
                Assert.Empty(tree.MainWindow.LayoutRoots);
            }
        });

    /// <summary>
    /// Only size and layout containment together make the boundary: one of them alone, or inline-size with layout, does not
    /// (design §3.2, "containment", "境界").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Styles with each containment of None, Size, InlineSize, Layout, InlineSize | Layout, Size | Layout, and all three.
    ///
    /// Steps:
    /// - Read <see cref="LayoutStyle.IsContainedBoundary"/> and the axes each contains.
    ///
    /// Expected:
    /// - The boundary for Size | Layout and all three only. The width is contained with Size or InlineSize, the height with Size
    ///   alone, and the layout with Layout. Each style's position stays relative.
    /// </remarks>
    [Fact]
    public void Containment_Flags_GiveTheBoundaryAndTheAxes()
    {
        foreach (
            Containment containment in new[]
            {
                Containment.None,
                Containment.Size,
                Containment.InlineSize,
                Containment.Layout,
                Containment.InlineSize | Containment.Layout,
                Containment.Size | Containment.Layout,
                Containment.Size | Containment.InlineSize | Containment.Layout,
            }
        )
        {
            var style = new LayoutStyle { Contain = containment, Pinned = true };
            Assert.Equal(containment, style.Contain);
            Assert.True(style.Pinned);
            Assert.Equal(Position.Relative, style.Position);
            Assert.Equal(containment.HasFlag(Containment.Size) && containment.HasFlag(Containment.Layout), style.IsContainedBoundary);
            Assert.Equal((containment & (Containment.Size | Containment.InlineSize)) != 0, style.ContainsWidth);
            Assert.Equal(containment.HasFlag(Containment.Size), style.ContainsHeight);
            Assert.Equal(containment.HasFlag(Containment.Layout), style.ContainsLayout);
        }
    }

    /// <summary>
    /// The public methods check their arguments and write the style and the stand-in size, and a freed node forgets its size
    /// (design §3.2, "containment").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box made by <c>Box()</c> on a tree.
    ///
    /// Steps:
    /// - Call <c>Contain</c> with a flag outside the three and <c>ContainIntrinsicSize</c> with a negative width, an infinite
    ///   height, and NaN; then with Size | Layout and (null, 200). Set a size of 10 x 20 on another node and free it.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> for <c>containment</c>, <c>width</c>, <c>height</c>, and <c>width</c>.
    /// - Then the style holds Size | Layout, and the stand-in size is NaN x 200. A node freed after its size was set has none.
    /// </remarks>
    [Fact]
    public void PublicMethods_CheckArguments_AndWriteTheContainment() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow.Current = tree.MainWindow;
            try
            {
                Element box = default;
                ScopeHandle scope = Scope.Create(() => box = Elements.Box());
                Assert.Equal("containment", Assert.Throws<ArgumentOutOfRangeException>(() => box.Contain((Containment)8)).ParamName);
                Assert.Equal("width", Assert.Throws<ArgumentOutOfRangeException>(() => box.ContainIntrinsicSize(-1, null)).ParamName);
                Assert.Equal(
                    "height",
                    Assert.Throws<ArgumentOutOfRangeException>(() => box.ContainIntrinsicSize(null, float.PositiveInfinity)).ParamName
                );
                Assert.Equal("width", Assert.Throws<ArgumentOutOfRangeException>(() => box.ContainIntrinsicSize(float.NaN, 1)).ParamName);

                _ = box.Contain(Containment.Size | Containment.Layout).ContainIntrinsicSize(null, 200);
                Assert.Equal(Containment.Size | Containment.Layout, tree.Nodes.GetRef(box.Node).Layout.Style.Contain);
                OptionalSize size = tree.ContainIntrinsicSizeOf(box.Node);
                Assert.True(float.IsNaN(size.Width));
                Assert.Equal(200, size.Height);
                Scope.Dispose(scope);

                NodeHandle freed = tree.CreateNode(new LayoutStyle());
                tree.SetContainIntrinsicSize(freed, new OptionalSize(10, 20));
                tree.Remove(freed);
                Assert.True(float.IsNaN(tree.ContainIntrinsicSizeOf(freed).Height));
            }
            finally
            {
                UiWindow.Current = null;
            }
        });

    /// <summary>
    /// Containment and the stand-in size changed after the first layout lay the node out again: turned on, the stand-in size set
    /// and changed, and turned off (design §3.2, "containment").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column, window 300 x 100, holds row R, which holds box C (no size) over a box of 100 x 10. Laid out: C is 100 x 10.
    ///
    /// Steps:
    /// - With the public methods, one change and one layout pass at a time: <c>Contain(Size)</c>; <c>ContainIntrinsicSize(40, 20)</c>;
    ///   <c>ContainIntrinsicSize(60, null)</c>; <c>Contain(None)</c>.
    ///
    /// Expected:
    /// - C is 0 x 0 (no content; R's height follows it), then 40 x 20, then 60 x 0 (the height is none), then 100 x 10 again. The
    ///   box inside stays 100 x 10 at C's top left each time, and no request is left after a pass.
    /// </remarks>
    [Fact]
    public void ContainmentChangedAfterTheFirstLayout_LaysTheNodeOutAgain() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow.Current = tree.MainWindow;
            try
            {
                Element root = default;
                Element box = default;
                Element inner = default;
                ScopeHandle scope = Scope.Create(() =>
                    root = Elements.Column(Elements.Row(box = Elements.Box(inner = Elements.Box().Width(100).Height(10))))
                );
                LayOut(tree, root.Node, 300, 100);
                Assert.Equal(new Rect(0, 0, 100, 10), tree.GetRect(box.Node));

                (Action Change, Rect Want)[] steps =
                [
                    (() => box.Contain(Containment.Size), new Rect(0, 0, 0, 0)),
                    (() => box.ContainIntrinsicSize(40, 20), new Rect(0, 0, 40, 20)),
                    (() => box.ContainIntrinsicSize(60, null), new Rect(0, 0, 60, 0)),
                    (() => box.Contain(Containment.None), new Rect(0, 0, 100, 10)),
                ];
                foreach ((Action change, Rect want) in steps)
                {
                    change();
                    LayoutEngine.RunLayoutPass(tree);
                    Assert.Equal(want, tree.GetRect(box.Node));
                    Assert.Equal(new Rect(0, 0, 100, 10), tree.GetRect(inner.Node));
                    Assert.Empty(tree.MainWindow.LayoutRoots);
                }

                Scope.Dispose(scope);
            }
            finally
            {
                UiWindow.Current = null;
            }
        });
}
