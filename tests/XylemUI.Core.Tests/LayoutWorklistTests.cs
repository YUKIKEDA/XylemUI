using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The worklist of layout roots (S6b, design §2.4.1).
[Collection(UiThreadGroup.Name)]
public sealed class LayoutWorklistTests(UiThreadFixture ui)
{
    /// <summary>
    /// When a boundary and an ancestor are both layout roots, the ancestor goes first and the boundary is laid out once, with
    /// the input from the ancestor's new size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root (block) → middle (block, auto) → boundary (fixed 100 x 50) → leaf. Laid out at 400 x 300.
    /// - A hook counts how often each node's layout runs.
    ///
    /// Steps:
    /// - Invalidate the leaf (the boundary becomes a root), then resize the window to 80 x 300 (the root becomes a root). The
    ///   boundary's request comes first in the list.
    /// - Run the pass.
    ///
    /// Expected:
    /// - The boundary and the leaf ran once each. The boundary's last input has the parent width 80; it keeps its fixed width
    ///   100 and overflows (CSS; S6b clamped it to the constraint).
    /// </remarks>
    [Fact]
    public void NestedRoots_AreLaidOutShallowestFirstAndOnce() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle middle = Box(tree, root, new LayoutStyle());
            NodeHandle boundary = Box(tree, middle, Fixed(100, 50));
            NodeHandle leaf = Leaf(tree, boundary, 10, 10);
            LayOut(tree, root, 400, 300);
            var runs = new Dictionary<NodeHandle, int>();
            tree.LayoutRunHook = node => runs[node] = runs.GetValueOrDefault(node) + 1;

            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
            Invalidation.NotifyWindowResized(tree, root, new Size(80, 300));
            Assert.Equal(boundary, tree.MainWindow.LayoutRoots[0].Node);
            LayoutEngine.RunLayoutPass(tree);

            Assert.Equal(1, runs[boundary]);
            Assert.Equal(1, runs[leaf]);
            Assert.Equal(80, tree.Nodes.GetRef(boundary).Layout.LastInput.ParentSize.Width);
            Assert.Equal(100, tree.GetRect(boundary).Width);
            Assert.Empty(tree.MainWindow.LayoutRoots);
        });

    /// <summary>
    /// A node marked again while it is laid out keeps its flags and is laid out again in the next cycle; a node marked from
    /// inside the pass is laid out in the next cycle too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root → boundary A (fixed) → leaf X; root → boundary B (fixed) → leaf Y. Laid out once.
    /// - X's measure function, on its first call after the setup, marks X itself and Y dirty.
    ///
    /// Steps:
    /// - Invalidate X; run the pass.
    ///
    /// Expected:
    /// - X was measured twice and Y once in the pass; both are clean; no request is left.
    /// </remarks>
    [Fact]
    public void MarkedDuringThePass_IsLaidOutInTheNextCycle() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle a = Box(tree, root, Fixed(100, 50));
            NodeHandle b = Box(tree, root, Fixed(100, 50));
            NodeHandle y = Leaf(tree, b, 10, 10);
            bool armed = false;
            int xMeasures = 0;
            NodeHandle x = default;
            x = tree.CreateNode(new LayoutStyle(), (_, _) =>
            {
                xMeasures++;
                if (armed)
                {
                    armed = false;
                    Invalidation.Invalidate(tree, x, ChangeKind.Size);
                    Invalidation.Invalidate(tree, y, ChangeKind.Size);
                }

                return MeasureResult.Of(10, 10);
            });
            tree.AppendChild(a, x);
            LayOut(tree, root, 400, 300);
            var runs = new Dictionary<NodeHandle, int>();
            tree.LayoutRunHook = node => runs[node] = runs.GetValueOrDefault(node) + 1;
            xMeasures = 0;
            armed = true;

            Invalidation.Invalidate(tree, x, ChangeKind.Size);
            LayoutEngine.RunLayoutPass(tree);

            Assert.Equal(2, xMeasures);
            Assert.Equal(1, runs[y]);
            Assert.True(IsLayoutClean(tree, x));
            Assert.True(IsLayoutClean(tree, y));
            Assert.Empty(tree.MainWindow.LayoutRoots);
        });

    /// <summary>
    /// A measure function that throws is reported; the other roots of the pass are laid out, and the failed request waits for
    /// the next pass instead of being lost.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The reports the test takes (HeadlessSession.TakeExceptions). root → boundary A (fixed) → leaf X whose measure function throws while a flag
    ///   is set; root → boundary B (fixed) → leaf Y. Laid out once with the flag clear.
    ///
    /// Steps:
    /// - Set the flag; invalidate X and Y; run a pass. Clear the flag; run a pass.
    ///
    /// Expected:
    /// - The first pass reported one exception, laid out Y, and kept one request (A); X is still dirty.
    /// - The second pass laid out X; nothing is left.
    /// </remarks>
    [Fact]
    public void MeasureThatThrows_IsReportedAndItsRequestWaitsForTheNextPass() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle a = Box(tree, root, Fixed(100, 50));
            NodeHandle b = Box(tree, root, Fixed(100, 50));
            bool fail = false;
            NodeHandle x = tree.CreateNode(new LayoutStyle(), (_, _) =>
                fail ? throw new InvalidOperationException("Thrown from a measure function on purpose.") : MeasureResult.Of(10, 10)
            );
            tree.AppendChild(a, x);
            NodeHandle y = Leaf(tree, b, 10, 10);
            LayOut(tree, root, 400, 300);
            var reported = new List<Exception>();
            try
            {
                fail = true;
                Invalidation.Invalidate(tree, x, ChangeKind.Size);
                tree.SetStyle(y, new LayoutStyle { Height = Length.Px(25) });
                LayoutEngine.RunLayoutPass(tree);

                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.IsType<InvalidOperationException>(Assert.Single(reported));
                Assert.Equal(25, tree.GetRect(y).Height);
                Assert.Equal(a, Assert.Single(tree.MainWindow.LayoutRoots).Node);
                Assert.False(IsLayoutClean(tree, x));

                fail = false;
                LayoutEngine.RunLayoutPass(tree);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }

            Assert.True(IsLayoutClean(tree, x));
            Assert.Empty(tree.MainWindow.LayoutRoots);
        });

    /// <summary>
    /// A leaf whose measurement keeps throwing the same exception is reported once and counted after; a change of the leaf, while it
    /// is still dirty from the failure, or another type of exception, is reported again (design §2.4.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The reports the test takes (HeadlessSession.TakeExceptions). root → leaf X whose measure function throws the exception it is given while one
    ///   is set. Laid out once with none.
    ///
    /// Steps:
    /// - Set InvalidOperationException; invalidate X; run 2 passes; resize the window and run a pass.
    /// - Change X's color (no layout); run a pass.
    /// - Replace X's style (X is still dirty); run a pass. Mark X dirty; run a pass.
    /// - Set ArgumentException; run a pass.
    /// - Set none; run a pass.
    ///
    /// Expected:
    /// - After the first three passes, 1 report and 2 counted.
    /// - The color clears nothing: still 1 report, 3 counted.
    /// - The style and the mark make 1 report each: 3 reports, 3 counted.
    /// - The new type makes a 4th report.
    /// - The last pass lays X out; nothing is left.
    /// </remarks>
    [Fact]
    public void MeasureThatKeepsThrowing_IsReportedOncePerChangeAndType() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            Exception? failure = null;
            NodeHandle x = tree.CreateNode(new LayoutStyle(), (_, _) => failure is null ? MeasureResult.Of(10, 10) : throw failure);
            tree.AppendChild(root, x);
            LayOut(tree, root, 400, 300);
            var reported = new List<Exception>();
            try
            {
                failure = new InvalidOperationException("Thrown from a measure function on purpose.");
                Invalidation.Invalidate(tree, x, ChangeKind.Size);
                LayoutEngine.RunLayoutPass(tree);
                LayoutEngine.RunLayoutPass(tree);
                LayOut(tree, root, 300, 300);
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.Same(failure, Assert.Single(reported));
                Assert.Equal(2, tree.SuppressedLayoutExceptions);

                Invalidation.Invalidate(tree, x, ChangeKind.Color);
                LayoutEngine.RunLayoutPass(tree);
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.Single(reported);
                Assert.Equal(3, tree.SuppressedLayoutExceptions);

                tree.SetStyle(x, new LayoutStyle { Height = Length.Px(25) });
                LayoutEngine.RunLayoutPass(tree);
                Invalidation.MarkDirty(tree, x, DirtyFlags.Layout);
                LayoutEngine.RunLayoutPass(tree);
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.Equal(3, reported.Count);
                Assert.Equal(3, tree.SuppressedLayoutExceptions);

                failure = new ArgumentException("Another type, on purpose.");
                LayoutEngine.RunLayoutPass(tree);
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.Equal(4, reported.Count);
                Assert.Same(failure, reported[^1]);

                failure = null;
                LayoutEngine.RunLayoutPass(tree);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }

            Assert.True(IsLayoutClean(tree, x));
            Assert.Empty(tree.MainWindow.LayoutRoots);
        });

    /// <summary>
    /// A request put back after its layout threw merges with a request for the same node: a window resize, with its input,
    /// wins over a content change either way round.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A laid-out root.
    ///
    /// Steps:
    /// - With a content-change request for the root queued, put back a window-resize request (300 x 200) for it.
    /// - With that resize queued, put back a content-change request for it.
    ///
    /// Expected:
    /// - Each time one request is left: the window resize with the exact 300 x 200 input.
    /// </remarks>
    [Fact]
    public void RestoredRequest_MergesAndKeepsTheResize() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            LayOut(tree, root, 400, 300);
            var resize = new LayoutRequest
            {
                Node = root,
                Input = LayoutInput.Exact(new Size(300, 200)),
                Reason = LayoutReason.WindowResize,
            };

            Invalidation.MarkDirty(tree, root, DirtyFlags.Layout);
            Invalidation.RestoreRequest(tree, resize);
            Assert.Equal(resize, Assert.Single(tree.MainWindow.LayoutRoots));

            Invalidation.RestoreRequest(tree, new LayoutRequest { Node = root, Reason = LayoutReason.IntrinsicSizeChanged });
            Assert.Equal(resize, Assert.Single(tree.MainWindow.LayoutRoots));
        });

    /// <summary>
    /// A pass that keeps marking itself stops at the cycle limit and reports it; the request is left for the next pass.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The reports the test takes (HeadlessSession.TakeExceptions). root → leaf whose measure function marks itself dirty every time.
    ///
    /// Steps:
    /// - Lay out.
    ///
    /// Expected:
    /// - The leaf was measured once per cycle up to the limit; one <see cref="LayoutStabilizationException"/>; one request left.
    /// </remarks>
    [Fact]
    public void PassThatNeverSettles_StopsAtTheLimitAndReports() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            int measures = 0;
            NodeHandle leaf = default;
            leaf = tree.CreateNode(new LayoutStyle(), (_, _) =>
            {
                measures++;
                Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
                return MeasureResult.Of(10, 10);
            });
            tree.AppendChild(root, leaf);
            var reported = new List<Exception>();
            try
            {
                LayOut(tree, root, 400, 300);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }

            Assert.Equal(LayoutEngine.MaxLayoutIterations, measures);
            Assert.IsType<LayoutStabilizationException>(Assert.Single(reported));
            Assert.Single(tree.MainWindow.LayoutRoots);
        });

    /// <summary>
    /// The pass forbids creating nodes: a measure function that creates one fails the invariant.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Debug build (release ends the process). root → leaf whose measure function creates a node.
    ///
    /// Steps:
    /// - Lay out.
    ///
    /// Expected:
    /// - <see cref="InvariantViolationException"/>; after it, signals can be read again (the pass was closed).
    /// </remarks>
    [Fact]
    public void CreatingANodeDuringThePass_FailsTheInvariant()
    {
#if !DEBUG
        Assert.Skip("Invariant.Fail ends the process in release builds; this check runs in the Debug configuration.");
#endif
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (_, _) =>
            {
                _ = tree.CreateNode(new LayoutStyle());
                return MeasureResult.Of(10, 10);
            });
            tree.AppendChild(root, leaf);

            Assert.Throws<InvariantViolationException>(() => LayOut(tree, root, 400, 300));
            Assert.Equal(1, Signal.Create(1).Get());
        });
    }

    /// <summary>
    /// A node's mark that the layout roots hold its request (Issue #1558) equals the list: set with the request, cleared when the
    /// pass takes it, and one request a node however often it is marked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root → boundary A (fixed) → leaf X; root → boundary B (fixed) → leaf Y. Laid out at 400 x 300.
    ///
    /// Steps:
    /// - Invalidate X three times and Y once (A and B become roots); read the roots and the marks. Run a pass; read them again.
    ///
    /// Expected:
    /// - The roots are A and B, once each; A and B are marked, X, Y, and root are not.
    /// - After the pass, no root is left and no node is marked.
    /// </remarks>
    [Fact]
    public void Mark_FollowsTheRequests_OneANode_AndIsClearedByThePass() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle a = Box(tree, root, Fixed(100, 50));
            NodeHandle b = Box(tree, root, Fixed(100, 50));
            NodeHandle x = Leaf(tree, a, 10, 10);
            NodeHandle y = Leaf(tree, b, 10, 10);
            LayOut(tree, root, 400, 300);

            for (int i = 0; i < 3; i++)
            {
                Invalidation.Invalidate(tree, x, ChangeKind.Size);
            }

            Invalidation.Invalidate(tree, y, ChangeKind.Size);
            NodeHandle[] roots = [.. tree.MainWindow.LayoutRoots.Select(static r => r.Node)];
            bool[] marked = [Queued(tree, a), Queued(tree, b), Queued(tree, x), Queued(tree, y), Queued(tree, root)];
            LayoutEngine.RunLayoutPass(tree);

            Assert.Equal([a, b], roots);
            Assert.Equal([true, true, false, false, false], marked);
            Assert.Empty(tree.MainWindow.LayoutRoots);
            Assert.Equal([false, false], [Queued(tree, a), Queued(tree, b)]);
        });

    /// <summary>
    /// A window resize keeps its constraint over a content change of the same node, with the mark (Issue #1558): the stronger
    /// request stays the node's only one whichever comes first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root → leaf. Laid out at 400 x 300.
    ///
    /// Steps:
    /// - Invalidate the leaf (root becomes a root by a content change), then resize the window to 200 x 100; read the roots.
    ///   Run a pass. Resize the window to 300 x 100, then invalidate the leaf; read the roots.
    ///
    /// Expected:
    /// - Both times one request, for root, a window resize with the new size as its exact input.
    /// </remarks>
    [Fact]
    public void Mark_KeepsTheWindowResizeOverAContentChange() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle leaf = Leaf(tree, root, 10, 10);
            LayOut(tree, root, 400, 300);

            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
            Invalidation.NotifyWindowResized(tree, root, new Size(200, 100));
            LayoutRequest first = Assert.Single(tree.MainWindow.LayoutRoots);
            LayoutEngine.RunLayoutPass(tree);
            Invalidation.NotifyWindowResized(tree, root, new Size(300, 100));
            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
            LayoutRequest second = Assert.Single(tree.MainWindow.LayoutRoots);
            LayoutEngine.RunLayoutPass(tree);

            Assert.Equal((root, LayoutReason.WindowResize, LayoutInput.Exact(new Size(200, 100))), (first.Node, first.Reason, first.Input));
            Assert.Equal((root, LayoutReason.WindowResize, LayoutInput.Exact(new Size(300, 100))), (second.Node, second.Reason, second.Input));
        });

    /// <summary>
    /// A request whose layout threw goes back with its mark (Issue #1558): the node is requested once, whether it is marked again
    /// before the next pass or not, and the next pass clears the mark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The reports the test takes (HeadlessSession.TakeExceptions). root → boundary A (fixed) → leaf X whose measure function
    ///   throws while a flag is set. Laid out once with the flag clear.
    ///
    /// Steps:
    /// - Set the flag; invalidate X; run a pass; read the roots and A's mark. Invalidate X again; read the roots. Clear the flag;
    ///   run a pass; read the roots and A's mark.
    ///
    /// Expected:
    /// - After the throw, one request, for A, and A marked; after the second mark, still one.
    /// - After the last pass, no root and no mark.
    /// </remarks>
    [Fact]
    public void Mark_OfARequestPutBack_AfterALayoutThatThrew() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle a = Box(tree, root, Fixed(100, 50));
            bool fail = false;
            NodeHandle x = tree.CreateNode(new LayoutStyle(), (_, _) =>
                fail ? throw new InvalidOperationException("Thrown from a measure function on purpose.") : MeasureResult.Of(10, 10)
            );
            tree.AppendChild(a, x);
            LayOut(tree, root, 400, 300);
            try
            {
                fail = true;
                Invalidation.Invalidate(tree, x, ChangeKind.Size);
                LayoutEngine.RunLayoutPass(tree);
                (NodeHandle, bool) back = (Assert.Single(tree.MainWindow.LayoutRoots).Node, Queued(tree, a));
                Invalidation.Invalidate(tree, x, ChangeKind.Size);
                int again = tree.MainWindow.LayoutRoots.Count;
                fail = false;
                LayoutEngine.RunLayoutPass(tree);

                Assert.Equal((a, true), back);
                Assert.Equal(1, again);
                Assert.Empty(tree.MainWindow.LayoutRoots);
                Assert.False(Queued(tree, a));
            }
            finally
            {
                _ = HeadlessSession.TakeExceptions();
            }
        });

    /// <summary>
    /// A node removed while its request waits takes the request with it, and a node made in its slot starts with no mark (Issue
    /// #1558): it is requested when it is marked, and its mark follows its request.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root → boundary A (fixed) → leaf X. Laid out at 400 x 300.
    ///
    /// Steps:
    /// - Invalidate X (A becomes a root, marked). Remove A. Make a fixed box C and a leaf, neither appended, which take the slots
    ///   of A and X (the same indices, newer generations); read their marks and the roots.
    /// - Append the leaf (fixed 10 x 10) to C and C to root; run a pass. Invalidate the leaf; read the roots and the marks.
    ///
    /// Expected:
    /// - One of the two is in A's slot; neither is marked, and the roots hold only root's request, which the removal made.
    /// - After the last mark, one request, for the leaf, a fixed size and so a boundary of its own; the leaf is marked, C is not.
    /// </remarks>
    [Fact]
    public void Mark_OfANodeMadeInARemovedNodesSlot_StartsClear() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle a = Box(tree, root, Fixed(100, 50));
            NodeHandle x = Leaf(tree, a, 10, 10);
            LayOut(tree, root, 400, 300);

            Invalidation.Invalidate(tree, x, ChangeKind.Size);
            bool before = Queued(tree, a);
            tree.Remove(a);
            NodeHandle c = tree.CreateNode(Fixed(100, 50));
            NodeHandle leaf = tree.CreateNode(Fixed(10, 10));
            (bool, bool, bool) made = (c.Index == a.Index || leaf.Index == a.Index, Queued(tree, c), Queued(tree, leaf));
            NodeHandle[] roots = [.. tree.MainWindow.LayoutRoots.Select(static r => r.Node)];
            tree.AppendChild(c, leaf);
            tree.AppendChild(root, c);
            LayoutEngine.RunLayoutPass(tree);
            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);

            Assert.True(before);
            Assert.Equal((true, false, false), made);
            Assert.Equal([root], roots);
            Assert.Equal(leaf, Assert.Single(tree.MainWindow.LayoutRoots).Node);
            Assert.Equal((false, true), (Queued(tree, c), Queued(tree, leaf)));
        });

    /// <summary>
    /// The mark alone decides whether a request is added (PR #1571's review): a request in the list for a node with no mark does
    /// not stop a new one. A search of the list, the quadratic path of Issue #1558, would find the request and add none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root → leaf, laid out at 400 x 300. A request for root put in the list directly, which sets no mark.
    ///
    /// Steps:
    /// - Invalidate the leaf (root becomes a root); read the roots and root's mark. Run a pass.
    ///
    /// Expected:
    /// - Two requests for root, and root marked; after the pass, no request and no mark.
    /// </remarks>
    [Fact]
    public void Mark_AloneDecides_WhetherARequestIsAdded() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle leaf = Leaf(tree, root, 10, 10);
            LayOut(tree, root, 400, 300);
            tree.MainWindow.LayoutRoots.Add(new LayoutRequest { Node = root, Reason = LayoutReason.IntrinsicSizeChanged });

            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
            NodeHandle[] roots = [.. tree.MainWindow.LayoutRoots.Select(static r => r.Node)];
            bool marked = Queued(tree, root);
            LayoutEngine.RunLayoutPass(tree);

            Assert.Equal([root, root], roots);
            Assert.True(marked);
            Assert.Empty(tree.MainWindow.LayoutRoots);
            Assert.False(Queued(tree, root));
        });

    /// <summary>
    /// A box that made or took out rows raises its own request to <see cref="LayoutReason.MaterializationChanged"/> only when its
    /// mark says it holds one (PR #1571's review): a box whose boundary is an ancestor searches nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root → box (auto) → leaf, and root → fixed box F → leaf; laid out at 400 x 300. A request for the auto box put in the
    ///   list directly, with the reason IntrinsicSizeChanged and no mark.
    ///
    /// Steps:
    /// - MarkMaterialized on the auto box, then on F; read each one's request.
    ///
    /// Expected:
    /// - The auto box's request keeps IntrinsicSizeChanged (the box has no mark, so the list is not searched), and root is
    ///   requested in its place.
    /// - F, a boundary, holds one request, marked, with the reason MaterializationChanged.
    /// </remarks>
    [Fact]
    public void Materialized_RaisesTheBoxsRequest_OnlyWhenItIsMarked() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle box = Box(tree, root, new LayoutStyle());
            _ = Leaf(tree, box, 10, 10);
            NodeHandle fixedBox = Box(tree, root, Fixed(100, 50));
            _ = Leaf(tree, fixedBox, 10, 10);
            LayOut(tree, root, 400, 300);
            tree.MainWindow.LayoutRoots.Add(new LayoutRequest { Node = box, Reason = LayoutReason.IntrinsicSizeChanged });

            Invalidation.MarkMaterialized(tree, box);
            Invalidation.MarkMaterialized(tree, fixedBox);

            Assert.Equal(LayoutReason.IntrinsicSizeChanged, tree.MainWindow.LayoutRoots.Single(r => r.Node == box).Reason);
            Assert.Contains(tree.MainWindow.LayoutRoots, r => r.Node == root);
            LayoutRequest boundary = Assert.Single(tree.MainWindow.LayoutRoots, r => r.Node == fixedBox);
            Assert.Equal((LayoutReason.MaterializationChanged, true), (boundary.Reason, Queued(tree, fixedBox)));
        });

    private static bool Queued(UiTree tree, NodeHandle node) => tree.Nodes.GetRef(node).Dirty.LayoutQueued;
}
