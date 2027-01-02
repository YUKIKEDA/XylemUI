using System.Text;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The measure cache's keys without the height (Issue #1361, row L17): a node whose subtree reads no height is measured for one
// axis under a key without its height input, and the results are those of the exact keys on the same trees.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutHeightFreeKeyTests(UiThreadFixture ui)
{
    private const int Trees = 4000;
    private const int Seed = 1361;

    /// <summary>
    /// The keys without the height give the same layouts as the exact keys, through resizes and changes of content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 4,000 random trees from seed 1361, of up to 4 levels: blocks, rows, columns, wrapping rows, and grids with random tracks,
    ///   each with random sizes, percentages, sizing keywords, limits, an aspect ratio, and flex factors by chance. The leaves are
    ///   text-like, 10 px a character, broken at the width given; half give their content widths, half a first baseline.
    ///
    /// Steps:
    /// - Lay each tree out at 3 random window sizes, then change the content of 2 random leaves, running a pass after each: once
    ///   with the keys without the height, once with every node taken to read the height (exact keys), each on a tree of its own.
    ///
    /// Expected:
    /// - After each of the 20,000 steps, every node has the same rectangle and first baseline in both, or both throw the same.
    /// </remarks>
    [Fact]
    public void KeysWithoutTheHeight_LayOutAsTheExactKeys() => ui.Invoke(() => Compare(toggles: false));

    /// <summary>
    /// The same when a node's aspect ratio comes and goes: a node that reads the height from then on no longer takes a result kept
    /// under a key without the height, and one that stops reading it takes such keys again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trees of <see cref="KeysWithoutTheHeight_LayOutAsTheExactKeys"/>.
    ///
    /// Steps:
    /// - The steps of that test, then give a random node other than the root an aspect ratio of 1.5 (or take its ratio away) and lay
    ///   the tree out at the 3 sizes, then give the node its style back and lay it out at the 3 sizes again.
    ///
    /// Expected:
    /// - After each step, every node has the same rectangle and first baseline in both.
    /// </remarks>
    [Fact]
    public void KeysWithoutTheHeight_LayOutAsTheExactKeys_WhenAnAspectRatioComesAndGoes() => ui.Invoke(() => Compare(toggles: true));

    /// <summary>
    /// A leaf whose content widths come to depend on the height makes its ancestors key their runs with the height again, and drop
    /// what they kept without it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column, start-aligned, with a block half its height; in the block, a leaf as high as the block whose widths are 20 at
    ///   every height.
    ///
    /// Steps:
    /// - Lay the tree out at 200 x 100. Make the leaf as wide as its known height, with widths that say they depend on the height;
    ///   mark it changed and lay the tree out at 200 x 300. Build the same tree with the new leaf and lay it out at 200 x 300 once.
    ///
    /// Expected:
    /// - The block and the leaf have the same rectangles in both trees: the block is 150 wide.
    /// </remarks>
    [Fact]
    public void LeafWhoseWidthsComeToDependOnTheHeight_IsMeasuredAtItsHeight() =>
        ui.Invoke(() =>
        {
            var wide = new bool[1];
            (UiTree tree, NodeHandle root, NodeHandle block, NodeHandle leaf) = Build(wide);
            LayOut(tree, root, 200, 100);
            wide[0] = true;
            Invalidation.Invalidate(tree, leaf, ChangeKind.TextContent);
            LayOut(tree, root, 200, 300);

            (UiTree fresh, NodeHandle freshRoot, NodeHandle freshBlock, NodeHandle freshLeaf) = Build(wide);
            LayOut(fresh, freshRoot, 200, 300);

            Assert.Equal(fresh.Nodes.GetRef(freshBlock).Layout.Rect, tree.Nodes.GetRef(block).Layout.Rect);
            Assert.Equal(fresh.Nodes.GetRef(freshLeaf).Layout.Rect, tree.Nodes.GetRef(leaf).Layout.Rect);
            Assert.Equal(150, tree.Nodes.GetRef(block).Layout.Rect.Width);
        });

    private static (UiTree Tree, NodeHandle Root, NodeHandle Block, NodeHandle Leaf) Build(bool[] wide)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(
            new LayoutStyle
            {
                Algorithm = new LayoutAlgorithm.Flex(
                    new FlexProps { Direction = FlexDirection.Column, AlignItems = new ItemAlignment(AlignItemsKeyword.Start) }
                ),
            }
        );
        NodeHandle block = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Block.Instance, Height = Length.Percent(0.5f) });
        NodeHandle leaf = tree.CreateNode(
            new LayoutStyle { Height = Length.Percent(1f) },
            (known, _) => MeasureResult.Of(wide[0] && !float.IsNaN(known.Height) ? known.Height : 20, Maybe.Or(known.Height, 10)),
            height =>
                wide[0] && !float.IsNaN(height)
                    ? new IntrinsicWidths(height, height, DependsOnHeight: true)
                    : new IntrinsicWidths(20, 20, DependsOnHeight: wide[0])
        );
        tree.AppendChild(root, block);
        tree.AppendChild(block, leaf);
        return (tree, root, block, leaf);
    }

    private static void Compare(bool toggles)
    {
        var master = new Random(Seed);
        int steps = 0;
        int expected = 0;
        for (int t = 0; t < Trees; t++)
        {
            int treeSeed = master.Next();
            var random = new Random(treeSeed);
            var spec = new Spec(random);
            var windows = new List<Size>();
            for (int i = 0; i < 3; i++)
            {
                windows.Add(new Size(60 + random.Next(300), 60 + random.Next(300)));
            }

            var changes = new List<int>();
            for (int i = 0; i < 2; i++)
            {
                changes.Add(spec.RandomLeaf(random));
            }

            int changeSeed = random.Next();
            int toggled = toggles && spec.Count > 1 ? 1 + new Random(treeSeed ^ 0x5A5A).Next(spec.Count - 1) : -1;
            List<string> withoutHeight = Run(spec, windows, changes, changeSeed, exact: false, toggled);
            List<string> exact = Run(spec, windows, changes, changeSeed, exact: true, toggled);
            expected += toggled >= 0 ? 11 : 5;
            for (int s = 0; s < exact.Count; s++)
            {
                steps++;
                if (withoutHeight[s] != exact[s])
                {
                    Assert.Fail(
                        $"tree seed {treeSeed}, step {s}, toggled {toggled}\n{spec.Describe()}\nwithout the height:\n{withoutHeight[s]}\nexact:\n{exact[s]}"
                    );
                }
            }
        }

        Assert.Equal(expected, steps);
    }

    // The rectangles and baselines after each step: a layout at each window size, then a change of a leaf at the last size, then,
    // when a node is toggled, its aspect ratio given or taken and given back, with a layout at each size.
    private static List<string> Run(Spec spec, List<Size> windows, List<int> changes, int changeSeed, bool exact, int toggled)
    {
        LayoutCacheKey.EveryNodeReadsHeightForTests = exact;
        try
        {
            spec.Reset();
            var result = new List<string>();
            (UiTree tree, List<NodeHandle> nodes) = spec.Build();
            foreach (Size window in windows)
            {
                result.Add(Step(() => LayOut(tree, nodes[0], window.Width, window.Height), tree, nodes));
            }

            var random = new Random(changeSeed);
            foreach (int leaf in changes)
            {
                spec.Change(leaf, random);
                result.Add(
                    Step(
                        () =>
                        {
                            Invalidation.Invalidate(tree, nodes[leaf], ChangeKind.TextContent);
                            LayoutEngine.RunLayoutPass(tree);
                        },
                        tree,
                        nodes
                    )
                );
            }

            if (toggled >= 0)
            {
                LayoutStyle style = spec.StyleOf(toggled);
                tree.SetStyle(nodes[toggled], style with { AspectRatio = style.HasAspectRatio ? float.NaN : 1.5f });
                foreach (Size window in windows)
                {
                    result.Add(Step(() => LayOut(tree, nodes[0], window.Width, window.Height), tree, nodes));
                }

                tree.SetStyle(nodes[toggled], style);
                foreach (Size window in windows)
                {
                    result.Add(Step(() => LayOut(tree, nodes[0], window.Width, window.Height), tree, nodes));
                }
            }

            return result;
        }
        finally
        {
            LayoutCacheKey.EveryNodeReadsHeightForTests = false;
        }
    }

    private static string Step(Action action, UiTree tree, List<NodeHandle> nodes)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            return "throws " + error.GetType().Name;
        }

        var text = new StringBuilder();
        for (int i = 0; i < nodes.Count; i++)
        {
            ref UiNode n = ref tree.Nodes.GetRef(nodes[i]);
            Rect r = n.Layout.Rect;
            _ = text.Append(i).Append(": ").Append(r.X).Append(',').Append(r.Y).Append(' ').Append(r.Width).Append('x').Append(r.Height);
            _ = text.Append(" b").Append(n.Layout.FirstBaseline).Append('\n');
        }

        return text.ToString();
    }

    private sealed class Spec
    {
        private readonly List<int> _parents = [];
        private readonly List<LayoutStyle> _styles = [];
        private readonly List<Leaf?> _leaves = [];
        private readonly List<string> _names = [];

        public Spec(Random random)
        {
            Add(-1, Container(random, root: true, out string name), null, name);
            Grow(random, 0, 1);
        }

        public int Count => _parents.Count;

        public LayoutStyle StyleOf(int index) => _styles[index];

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

        public void Reset()
        {
            foreach (Leaf? leaf in _leaves)
            {
                leaf?.Reset();
            }
        }

        public int RandomLeaf(Random random)
        {
            var leaves = new List<int>();
            for (int i = 0; i < _leaves.Count; i++)
            {
                if (_leaves[i] is not null)
                {
                    leaves.Add(i);
                }
            }

            return leaves.Count == 0 ? 0 : leaves[random.Next(leaves.Count)];
        }

        public void Change(int index, Random random) => _leaves[index]?.Change(random);

        public string Describe()
        {
            var text = new StringBuilder();
            for (int i = 0; i < _parents.Count; i++)
            {
                _ = text.Append(i).Append(" <- ").Append(_parents[i]).Append(": ").Append(_names[i]).Append('\n');
            }

            return text.ToString();
        }

        private void Grow(Random random, int parent, int depth)
        {
            int children = 1 + random.Next(4);
            for (int c = 0; c < children; c++)
            {
                if (depth < 4 && random.Next(3) == 0)
                {
                    int index = _parents.Count;
                    Add(parent, Container(random, root: false, out string name), null, name);
                    Grow(random, index, depth + 1);
                }
                else
                {
                    var leaf = new Leaf(random);
                    Add(parent, Sized(random, new LayoutStyle(), out string name), leaf, "leaf " + leaf.Name + name);
                }
            }
        }

        private void Add(int parent, LayoutStyle style, Leaf? leaf, string name)
        {
            _parents.Add(parent);
            _styles.Add(style);
            _leaves.Add(leaf);
            _names.Add(name);
        }

        private static LayoutStyle Container(Random random, bool root, out string name)
        {
            LayoutAlgorithm algorithm;
            switch (random.Next(5))
            {
                case 0:
                    algorithm = LayoutAlgorithm.Block.Instance;
                    name = "block";
                    break;
                case 1:
                    algorithm = new LayoutAlgorithm.Flex(
                        new FlexProps
                        {
                            Direction = FlexDirection.Column,
                            AlignItems = new ItemAlignment(
                                Pick(random, AlignItemsKeyword.Normal, AlignItemsKeyword.Start, AlignItemsKeyword.Stretch)
                            ),
                            RowGap = LengthPercentage.Px(random.Next(3) * 2),
                        }
                    );
                    name = "column";
                    break;
                case 2:
                    algorithm = new LayoutAlgorithm.Flex(
                        new FlexProps
                        {
                            Wrap = FlexWrap.Wrap,
                            AlignItems = new ItemAlignment(Pick(random, AlignItemsKeyword.Normal, AlignItemsKeyword.Baseline)),
                            ColumnGap = LengthPercentage.Px(random.Next(3) * 2),
                        }
                    );
                    name = "wrap";
                    break;
                case 3:
                    algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [.. Columns(random, out string columns)] });
                    name = "grid " + columns;
                    break;
                default:
                    algorithm = new LayoutAlgorithm.Flex(
                        new FlexProps
                        {
                            AlignItems = new ItemAlignment(
                                Pick(random, AlignItemsKeyword.Normal, AlignItemsKeyword.Start, AlignItemsKeyword.Baseline, AlignItemsKeyword.Stretch)
                            ),
                        }
                    );
                    name = "row";
                    break;
            }

            var style = new LayoutStyle { Algorithm = algorithm, Padding = EdgeInsets.All(random.Next(3) * 3) };
            if (root)
            {
                return style;
            }

            style = Sized(random, style, out string sized);
            name += sized;
            return style;
        }

        private static GridTrack[] Columns(Random random, out string name)
        {
            int count = 1 + random.Next(3);
            var tracks = new GridTrack[count];
            var names = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                (tracks[i], string n) = random.Next(8) switch
                {
                    0 => ((GridTrack)Track.Auto, "auto"),
                    1 => (Track.Fr(1), "1fr"),
                    2 => (Track.Px(30 + random.Next(40)), "px"),
                    3 => (Track.MinContent, "min"),
                    4 => (Track.MaxContent, "max"),
                    5 => (Track.FitContent(40), "fit40"),
                    6 => (Track.Percent(30), "30%"),
                    _ => (Track.MinMax(Track.MinContent, Track.Fr(1)), "minmax(min,1fr)"),
                };
                _ = names.Append(n).Append(' ');
            }

            name = names.ToString().TrimEnd();
            return tracks;
        }

        // Sizes, limits, keywords, percentages, an aspect ratio, and flex factors, each by chance.
        private static LayoutStyle Sized(Random random, LayoutStyle style, out string name)
        {
            var text = new StringBuilder();
            switch (random.Next(5))
            {
                case 0:
                    style = style with { Width = Length.Px(20 + random.Next(120)) };
                    _ = text.Append(" w=px");
                    break;
                case 1:
                    style = style with { Width = Length.Percent(0.2f + (0.2f * random.Next(4))) };
                    _ = text.Append(" w=%");
                    break;
                case 2:
                    style = style with { Width = Pick(random, Length.MinContent, Length.MaxContent, Length.FitContent, Length.Stretch) };
                    _ = text.Append(" w=keyword");
                    break;
            }

            switch (random.Next(5))
            {
                case 0:
                    style = style with { Height = Length.Px(20 + random.Next(80)) };
                    _ = text.Append(" h=px");
                    break;
                case 1:
                    style = style with { Height = Length.Percent(0.3f + (0.2f * random.Next(3))) };
                    _ = text.Append(" h=%");
                    break;
                case 2:
                    style = style with { Height = Pick(random, Length.MinContent, Length.MaxContent, Length.FitContent) };
                    _ = text.Append(" h=keyword");
                    break;
            }

            switch (random.Next(8))
            {
                case 0:
                    style = style with { MinWidth = Length.MaxContent };
                    _ = text.Append(" minw=max");
                    break;
                case 1:
                    style = style with { MaxWidth = Length.MinContent };
                    _ = text.Append(" maxw=min");
                    break;
                case 2:
                    style = style with { MaxWidth = Length.FitContent };
                    _ = text.Append(" maxw=fit");
                    break;
                case 3:
                    style = style with { MinHeight = Length.Stretch };
                    _ = text.Append(" minh=stretch");
                    break;
                case 4:
                    style = style with { MinHeight = Length.MinContent };
                    _ = text.Append(" minh=min");
                    break;
                case 5:
                    style = style with { MaxHeight = Length.Px(30 + random.Next(40)) };
                    _ = text.Append(" maxh=px");
                    break;
                case 6:
                    style = style with { MinWidth = Length.Percent(0.3f) };
                    _ = text.Append(" minw=%");
                    break;
            }

            if (random.Next(8) == 0)
            {
                style = style with { AspectRatio = Pick(random, 0.5f, 1f, 2f) };
                _ = text.Append(" ratio");
            }

            if (random.Next(3) == 0)
            {
                style = style with { FlexGrow = random.Next(3) };
                _ = text.Append(" grow");
            }

            if (random.Next(5) == 0)
            {
                style = style with { FlexShrink = 0 };
                _ = text.Append(" noshrink");
            }

            if (random.Next(6) == 0)
            {
                style = style with { FlexBasis = Pick(random, Length.Px(40), Length.Percent(0.5f), Length.MaxContent) };
                _ = text.Append(" basis");
            }

            name = text.ToString();
            return style;
        }

        private static T Pick<T>(Random random, params T[] values) => values[random.Next(values.Length)];
    }

    // A leaf of text-like content: characters 10 wide, broken into lines at the width given; some give their content widths,
    // some a first baseline, some lines 10 high and some 14.
    private sealed class Leaf
    {
        private readonly int _startCharacters;
        private readonly int _startLongest;
        private readonly bool _withBaseline;
        private readonly int _lineHeight;
        private int _characters;
        private int _longest;

        public Leaf(Random random)
        {
            _startCharacters = _characters = 1 + random.Next(12);
            _startLongest = _longest = 1 + random.Next(_characters);
            _withBaseline = random.Next(2) == 0;
            _lineHeight = random.Next(2) == 0 ? 10 : 14;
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
                float height = Maybe.Or(known.Height, (float)Math.Ceiling((double)_characters / perLine) * _lineHeight);
                return new MeasureResult(new Size(width, height), _withBaseline ? _lineHeight - 2 : float.NaN);
            };
            Widths = _ => new IntrinsicWidths(_longest * 10, _characters * 10, DependsOnHeight: false);
        }

        public bool HasWidths { get; }

        public MeasureFunc Measure { get; }

        public IntrinsicWidthsFunc Widths { get; }

        public string Name => $"{_characters}/{_longest}{(HasWidths ? " widths" : string.Empty)}{(_withBaseline ? " baseline" : string.Empty)}";

        public void Reset()
        {
            _characters = _startCharacters;
            _longest = _startLongest;
        }

        public void Change(Random random)
        {
            _characters = 1 + random.Next(12);
            _longest = 1 + random.Next(_characters);
        }
    }
}
