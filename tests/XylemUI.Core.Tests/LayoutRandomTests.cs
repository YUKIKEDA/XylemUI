using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

[Collection(UiThreadGroup.Name)]
public sealed class LayoutRandomTests(UiThreadFixture ui)
{
    /// <summary>
    /// An incremental layout after a change gives the same result as a layout of the same tree from the start (design §2.4.1,
    /// row L5): the independent reference for every cache, boundary, and stop of the incremental passes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each of 40 seeds: a random tree of 30 to 60 nodes. Containers are rows, columns, wrapping rows, and blocks, with
    ///   random alignment, gaps, padding, and fixed or automatic sizes, some fixed ones with a minimum or maximum that is a
    ///   sizing keyword (row L3). Leaves have content of a random size, some with content widths, some with a first baseline,
    ///   some with a percentage width, some with a sizing keyword as a minimum or maximum.
    ///
    /// Steps:
    /// - Lay the tree out at a random window size. Then 30 times, after taking the repaints as the paint stage of a frame will
    ///   (empty the paint updates and drop every flag other than layout): either resize the window, or change the content of
    ///   1 to 3 random leaves (the same leaf may come twice) and invalidate each. Half the time a changed leaf keeps its
    ///   number of characters, so its max-content size stays, and its longest word, its baseline (8 or 6), or nothing
    ///   changes: the min-content width, the line breaks, or the baseline may change at the same size. Otherwise it gets a
    ///   new number of characters. Run the pass; build the same tree from the start with the same contents and lay it out
    ///   once.
    ///
    /// Expected:
    /// - After every step, every node has the same rectangle in both trees, and every leaf the same first baseline.
    /// - After every pass, no kept values are left, and no changed leaf points at any.
    /// - After every change, the leaf's repaint was passed on: the leaf is in the paint updates (row L5's stop), or its parent
    ///   carries Paint in its subtree flags (the path of MarkDirty), or the leaf itself when it was a boundary; unless the leaf
    ///   is in a hidden subtree.
    /// </remarks>
    [Fact]
    public void IncrementalLayout_EqualsALayoutFromTheStart() =>
        ui.Invoke(() =>
        {
            for (int seed = 1; seed <= 40; seed++)
            {
                var random = new Random(seed);
                var spec = new TreeSpec(random);
                (UiTree tree, List<NodeHandle> nodes) = spec.Build();
                Size window = new(100 + random.Next(300), 100 + random.Next(300));
                LayOut(tree, nodes[0], window.Width, window.Height);
                var changed = new List<(int Leaf, bool Boundary)>();
                for (int step = 0; step < 30; step++)
                {
                    TakeRepaints(tree, nodes);
                    if (random.Next(6) == 0)
                    {
                        window = new Size(100 + random.Next(300), 100 + random.Next(300));
                        LayOut(tree, nodes[0], window.Width, window.Height);
                    }
                    else if (random.Next(6) == 0)
                    {
                        int node = 1 + random.Next(nodes.Count - 1);
                        tree.SetStyle(nodes[node], spec.ToggleHidden(node));
                        LayoutEngine.RunLayoutPass(tree);
                    }
                    else
                    {
                        changed.Clear();
                        int count = 1 + random.Next(3);
                        for (int c = 0; c < count; c++)
                        {
                            int leaf = spec.RandomLeaf(random);
                            spec.Change(leaf, random, sameCount: random.Next(2) == 0);
                            bool boundary = Invalidation.IsLayoutBoundaryForInvalidation(tree, in tree.Nodes.GetRef(nodes[leaf]));
                            Invalidation.Invalidate(tree, nodes[leaf], ChangeKind.TextContent);
                            changed.Add((leaf, boundary));
                        }

                        LayoutEngine.RunLayoutPass(tree);
                        Assert.Empty(tree.MainWindow.ContentSnapshots);
                        foreach ((int leaf, bool boundary) in changed)
                        {
                            // A leaf that was a boundary is its own layout root, and its own flags carry the repaint.
                            ref UiNode changedLeaf = ref tree.Nodes.GetRef(nodes[leaf]);
                            NodeHandle carrier = boundary ? nodes[leaf] : changedLeaf.Parent;
                            Assert.True(
                                IsHidden(tree, nodes[leaf])
                                    || tree.MainWindow.PaintUpdates.Contains(nodes[leaf])
                                    || (tree.Nodes.GetRef(carrier).Dirty.SubtreeDirty & DirtyFlags.Paint) != 0,
                                $"seed {seed}, step {step}: the repaint of leaf {leaf} was not passed on"
                            );
                            Assert.Equal(0, tree.Nodes.GetRef(nodes[leaf]).Layout.ContentSnapshotSlot);
                        }
                    }

                    (UiTree fresh, List<NodeHandle> freshNodes) = spec.Build();
                    LayOut(fresh, freshNodes[0], window.Width, window.Height);
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        Assert.True(
                            fresh.GetRect(freshNodes[i]) == tree.GetRect(nodes[i]),
                            $"seed {seed}, step {step}, node {i}: {tree.GetRect(nodes[i])} instead of {fresh.GetRect(freshNodes[i])}"
                        );
                        Assert.True(
                            Maybe.Same(fresh.Nodes.GetRef(freshNodes[i]).Layout.FirstBaseline, tree.Nodes.GetRef(nodes[i]).Layout.FirstBaseline),
                            $"seed {seed}, step {step}, node {i}: a different first baseline"
                        );
                    }
                }
            }
        });

    // A node in a hidden subtree is not painted, so its repaint goes nowhere.
    private static bool IsHidden(UiTree tree, NodeHandle node)
    {
        for (NodeHandle current = node; !current.IsNone; current = tree.Nodes.GetRef(current).Parent)
        {
            if (tree.Nodes.GetRef(current).Layout.Style.Hidden)
            {
                return true;
            }
        }

        return false;
    }

    // What the paint stage of a frame will do with the repaints (a later row): take the paint updates, and leave only the
    // layout flags, which the layout pass clears itself.
    private static void TakeRepaints(UiTree tree, List<NodeHandle> nodes)
    {
        tree.MainWindow.PaintUpdates.Clear();
        foreach (NodeHandle node in nodes)
        {
            ref DirtyState dirty = ref tree.Nodes.GetRef(node).Dirty;
            dirty.SelfDirty &= DirtyFlags.Layout;
            dirty.SubtreeDirty &= DirtyFlags.Layout;
        }
    }

    // A random tree, described so that it can be built again from the start with the leaves' current contents.
    private sealed class TreeSpec
    {
        private readonly List<int> _parents = [];
        private readonly List<LayoutStyle> _styles = [];
        private readonly List<Leaf?> _leaves = [];

        public TreeSpec(Random random)
        {
            Add(-1, ContainerStyle(random, root: true), null);
            int count = 30 + random.Next(31);
            while (_parents.Count < count)
            {
                int parent = RandomContainer(random);
                if (random.Next(3) == 0)
                {
                    Add(parent, ContainerStyle(random, root: false), null);
                }
                else
                {
                    var leaf = new Leaf(random);
                    Add(parent, Leaf.Style(random), leaf);
                }
            }
        }

        public (UiTree Tree, List<NodeHandle> Nodes) Build()
        {
            var tree = new UiTree();
            var nodes = new List<NodeHandle>();
            for (int i = 0; i < _parents.Count; i++)
            {
                Leaf? leaf = _leaves[i];
                NodeHandle node = leaf is null
                    ? tree.CreateNode(_styles[i])
                    : tree.CreateNode(_styles[i], leaf.Measure, leaf.HasWidths ? leaf.Widths : null);
                if (_parents[i] >= 0)
                {
                    tree.AppendChild(nodes[_parents[i]], node);
                }

                nodes.Add(node);
            }

            return (tree, nodes);
        }

        public int RandomLeaf(Random random)
        {
            while (true)
            {
                int i = random.Next(_parents.Count);
                if (_leaves[i] is not null)
                {
                    return i;
                }
            }
        }

        public void Change(int index, Random random, bool sameCount) => _leaves[index]!.Change(random, sameCount);

        // Hides a shown node, or shows a hidden one, and returns its new style.
        public LayoutStyle ToggleHidden(int index) => _styles[index] = _styles[index] with { Hidden = !_styles[index].Hidden };

        private void Add(int parent, LayoutStyle style, Leaf? leaf)
        {
            _parents.Add(parent);
            _styles.Add(style);
            _leaves.Add(leaf);
        }

        private int RandomContainer(Random random)
        {
            while (true)
            {
                int i = random.Next(_parents.Count);
                if (_leaves[i] is null)
                {
                    return i;
                }
            }
        }

        private static LayoutStyle ContainerStyle(Random random, bool root)
        {
            LayoutAlgorithm algorithm = random.Next(4) switch
            {
                0 => LayoutAlgorithm.Block.Instance,
                1 => new LayoutAlgorithm.Flex(
                    new FlexProps
                    {
                        Direction = FlexDirection.Column,
                        AlignItems = new ItemAlignment(Pick(random, AlignItemsKeyword.Normal, AlignItemsKeyword.Start, AlignItemsKeyword.Center)),
                        RowGap = LengthPercentage.Px(random.Next(3) * 2),
                    }
                ),
                2 => new LayoutAlgorithm.Flex(
                    new FlexProps
                    {
                        Wrap = FlexWrap.Wrap,
                        AlignContent = new ContentAlignment(AlignContentKeyword.FlexStart),
                        ColumnGap = LengthPercentage.Px(random.Next(3) * 2),
                    }
                ),
                _ => new LayoutAlgorithm.Flex(
                    new FlexProps
                    {
                        AlignItems = new ItemAlignment(
                            Pick(random, AlignItemsKeyword.Normal, AlignItemsKeyword.Start, AlignItemsKeyword.Baseline, AlignItemsKeyword.End)
                        ),
                        JustifyContent = new ContentAlignment(
                            Pick(random, AlignContentKeyword.Normal, AlignContentKeyword.Center, AlignContentKeyword.SpaceBetween)
                        ),
                    }
                ),
            };
            var style = new LayoutStyle { Algorithm = algorithm, Padding = EdgeInsets.All(random.Next(3) * 3) };
            if (!root && random.Next(4) == 0)
            {
                style = style with { Width = Length.Px(40 + random.Next(120)), Height = Length.Px(30 + random.Next(80)) };
                if (random.Next(2) == 0)
                {
                    style = WithKeywordLimit(random, style);
                }
            }

            if (!root && random.Next(8) == 0)
            {
                style = style with { Position = Position.Absolute, Inset = RandomInsets(random) };
            }

            return style;
        }

        // A minimum or maximum that is a sizing keyword (row L3): one that reads the content, or the space to stretch into.
        public static LayoutStyle WithKeywordLimit(Random random, LayoutStyle style) =>
            random.Next(5) switch
            {
                0 => style with { MinWidth = Length.MaxContent },
                1 => style with { MaxWidth = Length.MinContent },
                2 => style with { MaxWidth = Length.FitContent },
                3 => style with { MinHeight = Length.Stretch },
                _ => style with { MinHeight = Length.MinContent },
            };

        // Insets for an absolutely positioned node: each side auto or a few pixels, so that some axes have both, one, or none.
        public static EdgeInsets<LengthPercentageAuto> RandomInsets(Random random)
        {
            LengthPercentageAuto Side() => random.Next(2) == 0 ? LengthPercentageAuto.Auto : LengthPercentageAuto.Px(random.Next(4) * 5);
            return new EdgeInsets<LengthPercentageAuto>(Side(), Side(), Side(), Side());
        }

        private static T Pick<T>(Random random, params T[] values) => values[random.Next(values.Length)];
    }

    // A leaf whose content can change: a run of characters 10 wide each, broken into lines at the width given, as Ahem text.
    private sealed class Leaf
    {
        private readonly bool _withBaseline;
        private float _baseline = 8;
        private int _characters;
        private int _longest;

        public Leaf(Random random)
        {
            _characters = 1 + random.Next(8);
            _longest = 1 + random.Next(_characters);
            _withBaseline = random.Next(2) == 0;
            HasWidths = random.Next(2) == 0;
            Measure = (known, available) =>
            {
                float content = available.Width.Kind switch
                {
                    AvailableSpaceKind.MinContent => _longest * 10,
                    AvailableSpaceKind.MaxContent => _characters * 10,
                    _ => Math.Clamp(available.Width.Value, _longest * 10, _characters * 10),
                };
                float width = Maybe.Or(known.Width, content);
                int perLine = Math.Max(_longest, (int)Math.Floor(Math.Max(width, 10) / 10));
                float height = Maybe.Or(known.Height, (float)Math.Ceiling((double)_characters / perLine) * 10);
                return new MeasureResult(new Size(width, height), _withBaseline ? _baseline : float.NaN);
            };
            Widths = _ => new IntrinsicWidths(_longest * 10, _characters * 10, DependsOnHeight: false);
        }

        public bool HasWidths { get; }

        public MeasureFunc Measure { get; }

        public IntrinsicWidthsFunc Widths { get; }

        public static LayoutStyle Style(Random random) =>
            random.Next(7) switch
            {
                0 => new LayoutStyle { Width = Length.Percent(0.2f + (0.1f * random.Next(4))) },
                1 => new LayoutStyle { MinWidth = Length.Px(0) },
                2 => new LayoutStyle { FlexGrow = 1 },
                3 => new LayoutStyle { Position = Position.Absolute, Inset = TreeSpec.RandomInsets(random) },
                4 => TreeSpec.WithKeywordLimit(random, new LayoutStyle()),
                _ => new LayoutStyle(),
            };

        // Another count of characters changes the size. The same count keeps the max-content size, and changes the longest
        // word, the baseline, or nothing (PR #112's review: a change that keeps the size but not what the parent read).
        public void Change(Random random, bool sameCount)
        {
            if (!sameCount)
            {
                _characters = 1 + random.Next(8);
                _longest = 1 + random.Next(_characters);
                return;
            }

            switch (random.Next(3))
            {
                case 0:
                    _longest = 1 + random.Next(_characters);
                    break;
                case 1:
                    _baseline = _baseline == 8 ? 6 : 8;
                    break;
            }
        }
    }
}
