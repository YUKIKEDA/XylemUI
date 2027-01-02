using System.Runtime.CompilerServices;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The direction the layout runs in (row P03b1, design §3.5): how the tree holds it, and the mirroring of blocks, flex containers, and
// absolutely positioned children. Taffy's right-to-left tests (TaffyFixtureTests) compare the same with Chrome.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutDirectionTests(UiThreadFixture ui)
{
    private const int Trees = 3000;
    private const int Seed = 2467;

    /// <summary>
    /// A right-to-left tree is the mirror image of the same tree left to right with its left and right edges changed places.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 3,000 random trees from seed 2467 of blocks, rows, columns, and wrapping ones, of up to 4 levels, with random alignments,
    ///   gaps, sizes, margins (automatic ones too), paddings, borders, scrollbars' rooms, and children out of the flow. Each is built
    ///   twice: with the root right to left, and left to right with the left and the right of every edge changed.
    ///
    /// Steps:
    /// - Lay both out at 400 x 300.
    ///
    /// Expected:
    /// - Each node has the same y, width, and height in both, and its distance from its parent's right edge in the first is its x in
    ///   the second, within 0.01.
    /// </remarks>
    [Fact]
    public void RightToLeft_IsTheMirrorOfTheMirroredStyles() =>
        ui.Invoke(() =>
        {
            for (int t = 0; t < Trees; t++)
            {
                var spec = new Spec(new Random(Seed + t), ownDirections: false);
                (UiTree tree, List<NodeHandle> nodes) = spec.Build(Direction.Rtl, mirrored: false);
                (UiTree mirror, List<NodeHandle> mirrorNodes) = spec.Build(null, mirrored: true);
                LayOut(tree, nodes[0], 400, 300);
                LayOut(mirror, mirrorNodes[0], 400, 300);

                for (int i = 1; i < nodes.Count; i++)
                {
                    Rect rect = tree.GetRect(nodes[i]);
                    Rect wanted = mirror.GetRect(mirrorNodes[i]);
                    float fromRight = tree.GetRect(tree.Nodes.GetRef(nodes[i]).Parent).Width - rect.X - rect.Width;
                    Assert.True(
                        Near(fromRight, wanted.X) && Near(rect.Y, wanted.Y) && Near(rect.Width, wanted.Width) && Near(rect.Height, wanted.Height),
                        $"Tree {t}, node {i}: {rect} is {fromRight} from the right; the mirror has {wanted}."
                    );
                }
            }
        });

    /// <summary>
    /// A tree whose direction changes after a layout is laid out as the same tree that had the direction from the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The random trees of <see cref="RightToLeft_IsTheMirrorOfTheMirroredStyles"/>, where one node in six has a direction of its own.
    ///
    /// Steps:
    /// - Lay a tree out at 400 x 300 with no direction on its root; make the root right to left, lay it out; take the direction away,
    ///   lay it out. Lay out a tree made right to left, and one made with no direction, once each.
    ///
    /// Expected:
    /// - After each change, every node has the same rectangle as in the tree made so.
    /// </remarks>
    [Fact]
    public void ChangedDirection_LaysOutAsOneSetFromTheStart() =>
        ui.Invoke(() =>
        {
            for (int t = 0; t < Trees; t++)
            {
                var spec = new Spec(new Random(Seed + t), ownDirections: true);
                (UiTree tree, List<NodeHandle> nodes) = spec.Build(null, mirrored: false);
                LayOut(tree, nodes[0], 400, 300);
                foreach (Direction? direction in (ReadOnlySpan<Direction?>)[Direction.Rtl, null])
                {
                    tree.SetDirection(nodes[0], direction);
                    LayOut(tree, nodes[0], 400, 300);
                    (UiTree fresh, List<NodeHandle> freshNodes) = spec.Build(direction, mirrored: false);
                    LayOut(fresh, freshNodes[0], 400, 300);
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        Assert.True(
                            tree.GetRect(nodes[i]) == fresh.GetRect(freshNodes[i]),
                            $"Tree {t}, node {i}, {direction}: {tree.GetRect(nodes[i])}; made so, {fresh.GetRect(freshNodes[i])}."
                        );
                    }
                }
            }
        });

    /// <summary>
    /// A direction reaches the nodes below it down to one with a direction of its own, and a node without one follows the node above
    /// again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root, a box in it, a leaf in the box, and beside the box a box with the direction Ltr, with a leaf in it. No other has one.
    ///
    /// Steps:
    /// - Write Rtl on the root; write Rtl again; take the direction of the second box away; take the root's away.
    ///
    /// Expected:
    /// - Rtl on the root resolves 3 nodes (the root, the first box, its leaf), and the second box and its leaf stay left to right; again,
    ///   none; without its own direction the second box and its leaf are right to left; at the end no node has a direction and the tree
    ///   holds no entry.
    /// </remarks>
    [Fact]
    public void Direction_ReachesDownToANearerOne() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle box = Box(tree, root, Column());
            NodeHandle leaf = Leaf(tree, box, 10, 10);
            NodeHandle other = Box(tree, root, Column());
            NodeHandle otherLeaf = Leaf(tree, other, 10, 10);
            tree.SetDirection(other, Direction.Ltr);
            long before = tree.DirectionsResolved;

            tree.SetDirection(root, Direction.Rtl);
            long resolved = tree.DirectionsResolved - before;
            tree.SetDirection(root, Direction.Rtl);
            long again = tree.DirectionsResolved - before - resolved;
            bool[] first = [.. new[] { root, box, leaf, other, otherLeaf }.Select(n => IsRightToLeft(tree, n))];
            tree.SetDirection(other, null);
            bool[] second = [IsRightToLeft(tree, other), IsRightToLeft(tree, otherLeaf)];
            tree.SetDirection(root, null);

            Assert.Equal((3, 0), (resolved, again));
            Assert.Equal([true, true, true, false, false], first);
            Assert.Equal([true, true], second);
            Assert.All(new[] { root, box, leaf, other, otherLeaf }, n => Assert.Null(tree.Nodes.GetRef(n).Layout.Style.GivenDirection));
            Assert.Equal(0, tree.WrittenDirections);
        });

    /// <summary>
    /// A subtree takes the direction of the parent it is put under, and one put back where it was is not walked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Under a root, a right-to-left row and a row without a direction; a box with a leaf, made on its own.
    ///
    /// Steps:
    /// - Append the box to the first row; take it out and put it back; take it out and put it under the second row. Remove the first row.
    ///
    /// Expected:
    /// - The box and the leaf are right to left under the first row, with 2 nodes resolved; the put back resolves none; under the
    ///   second row both are left to right. The removed row's entry is gone.
    /// </remarks>
    [Fact]
    public void Subtree_TakesTheDirectionOfItsParent() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle turned = Box(tree, root, Row());
            NodeHandle plain = Box(tree, root, Row());
            tree.SetDirection(turned, Direction.Rtl);
            NodeHandle box = tree.CreateNode(Row());
            NodeHandle leaf = Leaf(tree, box, 10, 10);
            long before = tree.DirectionsResolved;

            tree.AppendChild(turned, box);
            (bool, bool, long) put = (IsRightToLeft(tree, box), IsRightToLeft(tree, leaf), tree.DirectionsResolved - before);
            tree.DetachAfter(turned, default, box);
            tree.InsertAfter(turned, default, box);
            long putBack = tree.DirectionsResolved - before - put.Item3;
            tree.DetachAfter(turned, default, box);
            tree.AppendChild(plain, box);
            (bool, bool) moved = (IsRightToLeft(tree, box), IsRightToLeft(tree, leaf));
            tree.Remove(turned);

            Assert.Equal((true, true, 2L), put);
            Assert.Equal(0, putBack);
            Assert.Equal((false, false), moved);
            Assert.Equal(0, tree.WrittenDirections);
        });

    /// <summary>
    /// The direction is the tree's alone: a style written on a node keeps the node's, whatever node the style came from.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A right-to-left row and a left-to-right one.
    ///
    /// Steps:
    /// - Write a new style on the first, and the first's style on the second; make a node with the first's style.
    ///
    /// Expected:
    /// - The first is right to left; the second and the new node are left to right.
    /// </remarks>
    [Fact]
    public void SetStyle_KeepsTheNodesDirection() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle turned = tree.CreateNode(Row());
            NodeHandle plain = tree.CreateNode(Row());
            tree.SetDirection(turned, Direction.Rtl);

            tree.SetStyle(turned, Fixed(10, 10));
            tree.SetStyle(plain, tree.Nodes.GetRef(turned).Layout.Style);
            NodeHandle copy = tree.CreateNode(tree.Nodes.GetRef(turned).Layout.Style);

            Assert.True(IsRightToLeft(tree, turned));
            Assert.Equal(Length.Px(10), tree.Nodes.GetRef(turned).Layout.Style.Width);
            Assert.False(IsRightToLeft(tree, plain));
            Assert.False(IsRightToLeft(tree, copy));
        });

    /// <summary>
    /// The direction makes no node larger, and shares the byte of the position with the values beside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A style with each value of the byte set: absolute, pinned, the gutter at the start, a line, a border.
    ///
    /// Steps:
    /// - Read the sizes of the style and the node. Give the style each direction, and take it away.
    ///
    /// Expected:
    /// - <see cref="LayoutStyle"/> is no larger than 232 bytes and <see cref="UiNode"/> than 592, as before row P03b1; the values beside
    ///   the direction stay, and without it the style equals the first one.
    /// </remarks>
    [Fact]
    public void Direction_TakesNoRoom()
    {
        var style = new LayoutStyle
        {
            Position = Position.Absolute,
            Pinned = true,
            ScrollbarGutterAtStart = true,
            Line = LineAxis.Height,
            Border = EdgeInsets.All(1),
        };

        Assert.InRange(Unsafe.SizeOf<LayoutStyle>(), 0, 232);
        Assert.InRange(Unsafe.SizeOf<UiNode>(), 0, 592);
        foreach (Direction direction in (ReadOnlySpan<Direction>)[Direction.Rtl, Direction.Ltr])
        {
            LayoutStyle given = style with { GivenDirection = direction };
            Assert.Equal((direction, direction == Direction.Rtl), (given.GivenDirection, given.RightToLeft));
            Assert.Equal((Position.Absolute, true, true), (given.Position, given.Pinned, given.ScrollbarGutterAtStart));
            Assert.Equal((LineAxis.Height, true), (given.Line, given.HasBorder));
            Assert.Equal(style, given with { GivenDirection = null });
        }
    }

    /// <summary>
    /// A layout allocates nothing, in a tree without a direction and in one that runs right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 x 300 with a row, a wrapping row, and a block, each with three boxes in the flow and an absolutely positioned
    ///   one. It is laid out with each of the two widths of its first box.
    /// - The tree has no direction, or its root is right to left.
    ///
    /// Steps:
    /// - 300 times in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: give the first box of each container the other width, and
    ///   lay the tree out.
    ///
    /// Expected:
    /// - The layouts allocate 0 bytes, and the last one placed the second box of the row by the first one's width.
    /// </remarks>
    /// <param name="rightToLeft">Whether the root is right to left.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Layout_InEitherDirection_AllocatesNothing(bool rightToLeft) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            LayoutAlgorithm[] containers =
            [
                LayoutAlgorithm.Flex.Row,
                new LayoutAlgorithm.Flex(new FlexProps { Wrap = FlexWrap.Wrap }),
                LayoutAlgorithm.Block.Instance,
            ];
            var firsts = new NodeHandle[containers.Length];
            NodeHandle second = default;
            for (int i = 0; i < containers.Length; i++)
            {
                NodeHandle container = Box(tree, root, new LayoutStyle { Algorithm = containers[i] });
                firsts[i] = Box(tree, container, Fixed(20, 10));
                NodeHandle next = Box(tree, container, Fixed(30, 10));
                second = i == 0 ? next : second;
                _ = Box(tree, container, Fixed(40, 10));
                _ = Box(tree, container, Fixed(50, 10) with { Position = Position.Absolute });
            }

            if (rightToLeft)
            {
                tree.SetDirection(root, Direction.Rtl);
            }

            float width = 20;
            void Step(int i)
            {
                width = width == 20 ? 25 : 20;
                foreach (NodeHandle first in firsts)
                {
                    tree.SetStyle(first, Fixed(width, 10));
                }

                LayOut(tree, root, 400, 300);
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(300, Step);

            Assert.Equal(rightToLeft ? 400 - width - 30 : width, tree.GetRect(second).X);
        });

    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.01f;

    private static bool IsRightToLeft(UiTree tree, NodeHandle node) => tree.Nodes.GetRef(node).Layout.Style.RightToLeft;

    // A random tree that can be built more than once.
    private sealed class Spec
    {
        private readonly List<(int Parent, LayoutStyle Style, Size? Content, Direction? Own)> _nodes = [];
        private readonly Random _random;
        private readonly bool _ownDirections;

        public Spec(Random random, bool ownDirections)
        {
            (_random, _ownDirections) = (random, ownDirections);
            _nodes.Add((-1, new LayoutStyle { Algorithm = Container() }, null, null));
            Grow(0, 1);
        }

        public (UiTree Tree, List<NodeHandle> Nodes) Build(Direction? root, bool mirrored)
        {
            var tree = new UiTree();
            var nodes = new List<NodeHandle>();
            foreach ((int parent, LayoutStyle style, Size? content, Direction? own) in _nodes)
            {
                LayoutStyle used = mirrored
                    ? style with
                    {
                        Margin = Swap(style.Margin),
                        Padding = Swap(style.Padding),
                        Border = Swap(style.Border),
                        Inset = Swap(style.Inset),
                    }
                    : style;
                NodeHandle node = tree.CreateNode(used, content is { } size ? (_, _) => MeasureResult.Of(size.Width, size.Height) : null);
                if (own is { } direction)
                {
                    tree.SetDirection(node, direction);
                }

                if (parent >= 0)
                {
                    tree.AppendChild(nodes[parent], node);
                }

                nodes.Add(node);
            }

            tree.SetDirection(nodes[0], root);
            return (tree, nodes);
        }

        private static EdgeInsets<T> Swap<T>(EdgeInsets<T> edges)
            where T : struct, IEquatable<T> => new(edges.Right, edges.Top, edges.Left, edges.Bottom);

        private void Grow(int parent, int depth)
        {
            int children = 1 + _random.Next(4);
            for (int c = 0; c < children; c++)
            {
                bool container = depth < 4 && _random.Next(3) == 0;
                LayoutStyle style = Child();
                Direction? own = _ownDirections && _random.Next(6) == 0 ? (Direction)_random.Next(2) : null;
                if (container)
                {
                    int index = _nodes.Count;
                    _nodes.Add((parent, style with { Algorithm = Container() }, null, own));
                    Grow(index, depth + 1);
                }
                else
                {
                    _nodes.Add((parent, style, new Size(5 + _random.Next(60), 5 + _random.Next(30)), own));
                }
            }
        }

        private LayoutAlgorithm Container() =>
            _random.Next(3) == 0
                ? new LayoutAlgorithm.Block(new BlockProps { JustifyItems = Item() })
                : new LayoutAlgorithm.Flex(
                    new FlexProps
                    {
                        Direction = (FlexDirection)_random.Next(4),
                        Wrap = (FlexWrap)_random.Next(3),
                        JustifyContent = Content(),
                        AlignContent = Content(),
                        AlignItems = Item(),
                        ColumnGap = LengthPercentage.Px(_random.Next(3) * 2),
                        RowGap = LengthPercentage.Px(_random.Next(3) * 2),
                    }
                );

        private ItemAlignment Item() =>
            new(
                Pick(
                    AlignItemsKeyword.Normal,
                    AlignItemsKeyword.Start,
                    AlignItemsKeyword.End,
                    AlignItemsKeyword.FlexStart,
                    AlignItemsKeyword.FlexEnd,
                    AlignItemsKeyword.Center,
                    AlignItemsKeyword.Baseline,
                    AlignItemsKeyword.Stretch
                ),
                _random.Next(4) == 0
            );

        private ContentAlignment Content() =>
            new(
                Pick(
                    AlignContentKeyword.Normal,
                    AlignContentKeyword.Start,
                    AlignContentKeyword.End,
                    AlignContentKeyword.FlexStart,
                    AlignContentKeyword.FlexEnd,
                    AlignContentKeyword.Center,
                    AlignContentKeyword.SpaceBetween,
                    AlignContentKeyword.SpaceAround,
                    AlignContentKeyword.SpaceEvenly
                ),
                _random.Next(4) == 0
            );

        private LayoutStyle Child()
        {
            bool absolute = _random.Next(5) == 0;

            // A relative child with both insets keeps its stronger one, which the mirror exchanges too, so both may be set.
            return new LayoutStyle
            {
                Position = absolute ? Position.Absolute : Position.Relative,
                Pinned = absolute && _random.Next(3) == 0,
                Inset = new(Edge(), Edge(), Edge(), Edge()),
                Width = _random.Next(3) == 0 ? Length.Px(20 + _random.Next(120)) : default,
                Height = _random.Next(3) == 0 ? Length.Px(20 + _random.Next(80)) : default,
                Margin = new(Margin(), Margin(), Margin(), Margin()),
                Padding = new(Space(), Space(), Space(), Space()),
                Border = new(Space(), Space(), Space(), Space()),
                FlexGrow = _random.Next(3),
                AlignSelf = _random.Next(3) == 0 ? Item() : null,
                JustifySelf = _random.Next(3) == 0 ? Item() : null,
                OverflowX = _random.Next(5) == 0 ? Overflow.Scroll : Overflow.Visible,
                OverflowY = _random.Next(5) == 0 ? Overflow.Scroll : Overflow.Visible,
                ScrollbarWidth = 12,
            };
        }

        private LengthPercentageAuto Edge() => _random.Next(4) == 0 ? LengthPercentageAuto.Px(_random.Next(40) - 10) : LengthPercentageAuto.Auto;

        private LengthPercentageAuto Margin() =>
            _random.Next(6) switch
            {
                0 => LengthPercentageAuto.Auto,
                1 or 2 => LengthPercentageAuto.Px(_random.Next(12)),
                3 => LengthPercentageAuto.Percent(0.05f),
                _ => LengthPercentageAuto.Px(0),
            };

        private LengthPercentage Space() => LengthPercentage.Px(_random.Next(3) == 0 ? _random.Next(8) : 0);

        private T Pick<T>(params ReadOnlySpan<T> values) => values[_random.Next(values.Length)];
    }
}
