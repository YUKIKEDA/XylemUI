using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The maps the accessibility tree keeps of the nodes that relations and owners name (design §4.4.1, "Relations"; §13.1, "列をまたぐ
// a11y の入れ子"): a list whose last holder or last node owned goes is taken again by the next node named, so that a relation or an
// owner that moves from one node to another allocates nothing (Issue #1535).
[Collection(UiThreadGroup.Name)]
public sealed class AccessibilityRelationMapTests(UiThreadFixture ui)
{
    /// <summary>
    /// An active descendant that moves between two rows, each the only node it names, allocates nothing in the update that follows
    /// it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group whose active descendant is a signal of an element, over two rows; the tree made; 20 rounds of the steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the row of the iteration's
    ///   parity, and update the tree.
    ///
    /// Expected:
    /// - 0 bytes in every window; the group's active descendant is the second row's node after the last iteration, an odd one.
    /// </remarks>
    [Fact]
    public void AnActiveDescendantThatMoves_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            Element group = default;
            Element first = default;
            Element second = default;
            var active = Signal.Create(default(Element));
            using var scene = new Scene();
            scene.Mount(() =>
            {
                first = Named("first", SemanticsRole.ListBoxItem);
                second = Named("second", SemanticsRole.ListBoxItem);
                group = Column(first, second).Accessible(new AccessibilityInfo { Role = SemanticsRole.ListBox }).ActiveDescendant(active);
                return group;
            });
            AccessibilityTree accessibility = scene.Start();
            void Step(int i)
            {
                active.Set((i & 1) == 0 ? first : second);
                accessibility.Update();
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Equal(accessibility.Find(second.Node)!.Id, accessibility.Find(group.Node)!.ActiveDescendant);
        });

    /// <summary>
    /// A node whose owner moves between two groups, each owning only it, allocates nothing in the update that follows the move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two groups and a button beside them whose owner is a signal of an element; the tree made; 20 rounds of the steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the group of the iteration's
    ///   parity, and update the tree.
    ///
    /// Expected:
    /// - 0 bytes in every window; the button's node is under the second group's node after the last iteration, an odd one.
    /// </remarks>
    [Fact]
    public void AnOwnerThatMoves_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            Element a = default;
            Element b = default;
            Element x = default;
            var owner = Signal.Create(default(Element));
            using var scene = new Scene();
            scene.Mount(() =>
            {
                a = Named("a", SemanticsRole.Group);
                b = Named("b", SemanticsRole.Group);
                owner.Set(a);
                x = Named("x", SemanticsRole.Button).AccessibleOwner(owner);
                return Row(a, b, x);
            });
            AccessibilityTree accessibility = scene.Start();
            void Step(int i)
            {
                owner.Set((i & 1) == 0 ? a : b);
                accessibility.Update();
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Same(accessibility.Find(b.Node), accessibility.Find(x.Node)!.Parent);
        });

    /// <summary>
    /// A node that relations name, forgotten when it is removed, gives its list of holders back, and the next node named takes it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group whose active descendant is a signal of the first of its two rows; the tree made.
    ///
    /// Steps:
    /// - Read the lists given back; forget the first row as a target, as its removal does, and read them again; set the signal to
    ///   the second row, update the tree, and read them again.
    ///
    /// Expected:
    /// - One list more after the first row is forgotten, and as many as before once the second row is named; the tree keeps the
    ///   holders of one node then.
    /// </remarks>
    [Fact]
    public void ATargetForgotten_GivesItsListBack() =>
        ui.Invoke(() =>
        {
            Element first = default;
            Element second = default;
            using var scene = new Scene();
            Signal<Element> active = null!;
            scene.Mount(() =>
            {
                first = Named("first", SemanticsRole.ListBoxItem);
                second = Named("second", SemanticsRole.ListBoxItem);
                active = Signal.Create(first);
                return Column(first, second).Accessible(new AccessibilityInfo { Role = SemanticsRole.ListBox }).ActiveDescendant(active);
            });
            AccessibilityTree accessibility = scene.Start();
            int before = accessibility.PooledListCount;

            accessibility.ForgetTarget(first.Node);
            int forgotten = accessibility.PooledListCount;
            active.Set(second);
            accessibility.Update();

            Assert.Equal((before + 1, before, 1), (forgotten, accessibility.PooledListCount, accessibility.RelationTargetCount));
        });

    /// <summary>
    /// An owner forgotten when it is removed gives its list of the nodes it owns back, and the next owner takes it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two groups and a button beside them whose owner is a signal of the first group; the tree made.
    ///
    /// Steps:
    /// - Read the lists given back; forget the first group's ownership, as its removal does, and read them again; set the signal to
    ///   the second group, update the tree, and read them again.
    ///
    /// Expected:
    /// - One list more after the first group is forgotten, and as many as before once the second group owns the button, whose node
    ///   is then under the second group's node.
    /// </remarks>
    [Fact]
    public void AnOwnerForgotten_GivesItsListBack() =>
        ui.Invoke(() =>
        {
            Element a = default;
            Element b = default;
            Element x = default;
            using var scene = new Scene();
            Signal<Element> owner = null!;
            scene.Mount(() =>
            {
                a = Named("a", SemanticsRole.Group);
                b = Named("b", SemanticsRole.Group);
                owner = Signal.Create(a);
                x = Named("x", SemanticsRole.Button).AccessibleOwner(owner);
                return Row(a, b, x);
            });
            AccessibilityTree accessibility = scene.Start();
            int before = accessibility.PooledListCount;

            accessibility.ForgetOwnership(a.Node);
            int forgotten = accessibility.PooledListCount;
            owner.Set(b);
            accessibility.Update();

            Assert.Equal((before + 1, before), (forgotten, accessibility.PooledListCount));
            Assert.Same(accessibility.Find(b.Node), accessibility.Find(x.Node)!.Parent);
        });

    private static Element Named(string name, SemanticsRole role) =>
        Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = role, Name = name });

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
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(200, 100), 1);
        }

        // Makes the accessibility tree and brings it up to date.
        public AccessibilityTree Start()
        {
            AccessibilityTree accessibility = Tree.MainWindow.Accessibility;
            accessibility.Start();
            accessibility.Update();
            return accessibility;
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
}
