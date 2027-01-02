using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A node given a separator and no name joins its children's names (design §4.4.1, "A row's name"; Issue #1460): it joins again when
// a child moves away to another node, gives way to a name the app gives it later and takes the joined name back when that name
// goes, and a cycle of names through a labelled-by relation takes one turn an update. A part's node among its own labels gives its
// part's name there (design §13.1, "情報ボタン付きのラベル").
[Collection(UiThreadGroup.Name)]
public sealed class AccessibilityNameJoinTests(UiThreadFixture ui)
{
    /// <summary>
    /// A child that a node between it and its joining node takes, when that node starts to give a role, leaves the joining node's
    /// name, and the child's node moves into the new node of the accessibility tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row given the separator ", " with the group "A" and a box holding the group "B", whose app information is a signal
    ///   giving no role. The tree made.
    ///
    /// Steps:
    /// - Read the row's name. Set the box's information to the role Group with no name; update the tree; read the row's name and
    ///   the parent of B's node.
    ///
    /// Expected:
    /// - "A, B", then "A"; B's node is in the box's.
    /// </remarks>
    [Fact]
    public void AChildMovedAway_LeavesTheJoinedName() =>
        ui.Invoke(() =>
        {
            var info = Signal.Create(new AccessibilityInfo());
            Element row = default;
            Element b = default;
            Element box = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                b = Named("B");
                box = Box(b).Accessible(info);
                row = Row(Named("A"), box).Accessible(new AccessibilityInfo { Role = SemanticsRole.Row });
                UiWindow.Current!.Tree.SetAccessibilityNameSeparator(row.Node, ", ");
                return row;
            });
            AccessibilityTree accessibility = scene.Start();
            string? before = accessibility.Find(row.Node)!.Name;

            info.Set(new AccessibilityInfo { Role = SemanticsRole.Group });
            accessibility.Update();

            Assert.Equal("A, B", before);
            Assert.Equal("A", accessibility.Find(row.Node)!.Name);
            Assert.Same(accessibility.Find(box.Node), accessibility.Find(b.Node)!.Parent);
        });

    /// <summary>
    /// A name the app gives a joining node later wins over the joined name, and the joined name comes back when the app's goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row given the separator ", " with the groups "A" and "B", whose app information is a signal giving the role Row alone.
    ///   The tree made.
    ///
    /// Steps:
    /// - Read the row's name. Set the signal to the role Row and the name "Row"; update the tree; read it. Set the signal back;
    ///   update; read it.
    ///
    /// Expected:
    /// - "A, B"; "Row"; "A, B".
    /// </remarks>
    [Fact]
    public void AnAppNameGivenLater_WinsAndGoes() =>
        ui.Invoke(() =>
        {
            var plain = new AccessibilityInfo { Role = SemanticsRole.Row };
            var info = Signal.Create(plain);
            Element row = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                row = Row(Named("A"), Named("B")).Accessible(info);
                UiWindow.Current!.Tree.SetAccessibilityNameSeparator(row.Node, ", ");
                return row;
            });
            AccessibilityTree accessibility = scene.Start();
            var seen = new List<string?> { accessibility.Find(row.Node)!.Name };

            info.Set(plain with { Name = "Row" });
            accessibility.Update();
            seen.Add(accessibility.Find(row.Node)!.Name);
            info.Set(plain);
            accessibility.Update();
            seen.Add(accessibility.Find(row.Node)!.Name);

            Assert.Equal(["A, B", "Row", "A, B"], seen);
        });

    /// <summary>
    /// A child labelled by its own joining node makes a cycle of names: each update ends after one turn of it, and the node is joined
    /// again in the next update, as a holder renamed after its turn is (RefreshHolders).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row given the separator ", " with the group "A" and a group labelled by the row.
    ///
    /// Steps:
    /// - Make the tree; read the row's name. Update the tree twice, reading the row's name after each.
    ///
    /// Expected:
    /// - "A, A"; "A, A, A"; "A, A, A, A": one more turn of the cycle in each update.
    /// </remarks>
    [Fact]
    public void ACycleThroughALabel_EndsInEachUpdate() =>
        ui.Invoke(() =>
        {
            Element row = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                row = Box(Named("A")).Accessible(new AccessibilityInfo { Role = SemanticsRole.Row });
                Element labelled = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group }).LabelledBy(row);
                UiWindow.Current!.Tree.AppendChild(row.Node, labelled.Node);
                UiWindow.Current!.Tree.SetAccessibilityNameSeparator(row.Node, ", ");
                return row;
            });
            AccessibilityTree accessibility = scene.Start();
            var seen = new List<string> { accessibility.Find(row.Node)!.Name ?? string.Empty };

            for (int i = 0; i < 2; i++)
            {
                accessibility.Update();
                seen.Add(accessibility.Find(row.Node)!.Name ?? string.Empty);
            }

            Assert.Equal(["A, A", "A, A, A", "A, A, A, A"], seen);
        });

    /// <summary>
    /// An update that writes a joining node and its children again with the same names allocates nothing: the join keeps the name
    /// it had.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row given the separator ", " with the groups "A", "B", and "C", whose app information is a signal of two records made
    ///   before: the role Row, selected or not. The tree made; 20 rounds of the steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the record of the
    ///   iteration's parity, and update the tree.
    ///
    /// Expected:
    /// - 0 bytes in every window; the row's name is still "A, B, C", the same string as before.
    /// </remarks>
    [Fact]
    public void ANodeWrittenWithTheSameNames_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var plain = new AccessibilityInfo { Role = SemanticsRole.Row };
            var selected = new AccessibilityInfo { Role = SemanticsRole.Row, States = SemanticsStates.Selected };
            var info = Signal.Create(plain);
            Element row = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                row = Row(Named("A"), Named("B"), Named("C")).Accessible(info);
                UiWindow.Current!.Tree.SetAccessibilityNameSeparator(row.Node, ", ");
                return row;
            });
            AccessibilityTree accessibility = scene.Start();
            string? before = accessibility.Find(row.Node)!.Name;
            void Step(int i)
            {
                info.Set(i % 2 == 0 ? selected : plain);
                accessibility.Update();
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Equal("A, B, C", before);
            Assert.Same(before, accessibility.Find(row.Node)!.Name);
        });

    /// <summary>
    /// A part's node among its own labels gives its part's name in their place, after the label before it, and is not among the
    /// labels AccessKit is told of.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row of the group "Email" and a button whose part's name is "Information", labelled by the group and then by itself.
    ///
    /// Steps:
    /// - Make the tree; read the button's name and its labels.
    ///
    /// Expected:
    /// - "Email Information"; the group's node alone.
    /// </remarks>
    [Fact]
    public void APartAmongItsOwnLabels_GivesItsPartsName() =>
        ui.Invoke(() =>
        {
            Element label = default;
            Element button = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                label = Named("Email");
                button = Box().Width(20).Height(5);
                UiTree tree = UiWindow.Current!.Tree;
                tree.SetPartAccessibility(button.Node, new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Information" });
                tree.AddAccessibilityRelation(button.Node, AccessibilityRelation.LabelledBy, label.Node);
                tree.AddAccessibilityRelation(button.Node, AccessibilityRelation.LabelledBy, button.Node);
                return Row(label, button);
            });
            AccessibilityTree accessibility = scene.Start();
            AccessibilityNode node = accessibility.Find(button.Node)!;

            Assert.Equal("Email Information", node.Name);
            Assert.Equal([accessibility.Find(label.Node)!.Id], node.LabelledBy!);
        });

    private static Element Named(string name) =>
        Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = name });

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
