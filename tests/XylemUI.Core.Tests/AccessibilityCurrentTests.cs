using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The current item of a set (row B5; design §4.4.1, "Row exceptions", and §13.1, "The navigation group"): each value of
// SemanticsCurrent reaches the node of the accessibility tree, the app's over the part's, and a node that stops giving one goes back
// to none.
[Collection(UiThreadGroup.Name)]
public sealed class AccessibilityCurrentTests(UiThreadFixture ui)
{
    /// <summary>
    /// Each of the seven values reaches the node, of a node of the tree and of a node a draw function adds; None makes no side object.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of seven list items, each with one value of <see cref="SemanticsCurrent"/>, and a figure whose draw function adds
    ///   one node of the role ListItem for each value. The tree made.
    ///
    /// Steps:
    /// - Read each item's node and each drawn node.
    ///
    /// Expected:
    /// - Each node holds its value; the item of None has no side object.
    /// </remarks>
    [Fact]
    public void EachValue_ReachesTheNode() =>
        ui.Invoke(() =>
        {
            SemanticsCurrent[] values = Enum.GetValues<SemanticsCurrent>();
            Assert.Equal(7, values.Length);
            var items = new Element[values.Length];
            Element figure = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                for (int i = 0; i < values.Length; i++)
                {
                    items[i] = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.ListItem, Current = values[i] });
                }

                figure = Box()
                    .Width(100)
                    .Height(10)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
                    .AccessibleChildren(
                        (children, bounds) =>
                        {
                            for (int i = 0; i < values.Length; i++)
                            {
                                children.Add(
                                    i,
                                    new Rect(i * 10, 0, 10, 10),
                                    new AccessibilityInfo { Role = SemanticsRole.ListItem, Current = values[i] }
                                );
                            }
                        }
                    );
                return Column([.. items, figure]);
            });

            AccessibilityTree accessibility = scene.Start();
            AccessibilityNode drawn = accessibility.Find(figure.Node)!;

            Assert.Equal(values, items.Select(item => accessibility.Find(item.Node)!.Current));
            Assert.Equal(values, drawn.Synthetic.Select(static node => node.Current));
            Assert.Null(accessibility.Find(items[0].Node)!.More);
        });

    /// <summary>
    /// The app's value wins over the part's; the app's None keeps the part's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes whose part gives the role Tab and the value Step; the first box's app information gives Page, the second's only a
    ///   name. The tree made.
    ///
    /// Steps:
    /// - Read both nodes.
    ///
    /// Expected:
    /// - Page, then Step.
    /// </remarks>
    [Fact]
    public void AppValue_WinsOverThePart_AndNoneKeepsThePart() =>
        ui.Invoke(() =>
        {
            Element over = default;
            Element kept = default;
            using var scene = new Scene();
            var part = new AccessibilityInfo { Role = SemanticsRole.TabItem, Current = SemanticsCurrent.Step };
            scene.Mount(() =>
            {
                over = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Current = SemanticsCurrent.Page });
                kept = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Name = "kept" });
                UiTree.Current!.SetPartAccessibility(over.Node, part);
                UiTree.Current!.SetPartAccessibility(kept.Node, part);
                return Column(over, kept);
            });

            AccessibilityTree accessibility = scene.Start();

            Assert.Equal(
                (SemanticsCurrent.Page, SemanticsCurrent.Step),
                (accessibility.Find(over.Node)!.Current, accessibility.Find(kept.Node)!.Current)
            );
        });

    /// <summary>
    /// A node whose information moves the value to another one, and then to None, is written again each time and keeps its side
    /// object; a change of the value alone counts as a change of the node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list item whose information is a signal giving Page. The tree made.
    ///
    /// Steps:
    /// - Read the node. Set the signal to Step; update the tree; read the node and whether it changed. Set it to None; update; read.
    ///
    /// Expected:
    /// - Page; Step, changed; None, changed, with its side object still there.
    /// </remarks>
    [Fact]
    public void ValueGone_GoesBackToNone() =>
        ui.Invoke(() =>
        {
            var given = new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = "item" };
            var info = Signal.Create(given with { Current = SemanticsCurrent.Page });
            Element item = default;
            using var scene = new Scene();
            scene.Mount(() => item = Box().Width(20).Height(5).Accessible(info));

            AccessibilityTree accessibility = scene.Start();
            AccessibilityNode node = accessibility.Find(item.Node)!;
            SemanticsCurrent first = node.Current;

            info.Set(given with { Current = SemanticsCurrent.Step });
            bool stepChanged = scene.UpdateChanges(node);
            SemanticsCurrent second = node.Current;

            info.Set(given);
            bool noneChanged = scene.UpdateChanges(node);

            Assert.Equal((SemanticsCurrent.Page, SemanticsCurrent.Step, true), (first, second, stepChanged));
            Assert.Equal((SemanticsCurrent.None, true), (node.Current, noneChanged));
            Assert.NotNull(node.More);
        });

    // A window of 200 x 100 logical pixels with no text: its tree and frames.
    private sealed class Scene : IDisposable
    {
        private static readonly Color Gray = Color.FromRgb(0x808080);
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly NodeHandle _root;
        private readonly WindowFrames _frames;
        private ScopeHandle _scope;

        public Scene()
        {
            Tree = new UiTree();
            _root = Tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(Tree, _root, new CountingTarget(), _atlas, new CountingScheduler(), Gray);
        }

        public UiTree Tree { get; }

        public void Mount(Func<Element> root)
        {
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(200, 100), 1);
        }

        // Makes the accessibility tree and brings it up to date.
        public AccessibilityTree Start()
        {
            AccessibilityTree accessibility = Tree.Accessibility;
            accessibility.Start();
            accessibility.Update();
            return accessibility;
        }

        // Brings the accessibility tree up to date and returns whether it reported the node as updated.
        public bool UpdateChanges(AccessibilityNode node)
        {
            var recorder = new Recorder();
            Tree.Accessibility.Bridge = recorder;
            Tree.Accessibility.Update();
            Tree.Accessibility.Bridge = null;
            return recorder.Changes.Contains(new AccessibilityChange(node.Id, AccessibilityChangeKind.Updated));
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }
    }

    private sealed class Recorder : IAccessibilityBridge
    {
        public List<AccessibilityChange> Changes { get; } = [];

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes) => Changes.AddRange(changes);
    }
}
