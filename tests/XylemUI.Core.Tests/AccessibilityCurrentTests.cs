using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The current item of a set (row B5; design §4.4.1, "Row exceptions", and §13.1, "The navigation group"): each value of
// SemanticsCurrent reaches the node of the accessibility tree, the app's over the part's, a part's information taken away leaves the
// node as if the part had given none, and a node that stops giving one goes back to none. The kind of popup a node opens (row B2b,
// Issue #1595's decision 12) reaches the node the same way. A value of none of the names of SemanticsCurrent, SemanticsPopup,
// SemanticsLive, or SemanticsOrientation throws.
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
                UiWindow.Current!.Tree.SetPartAccessibility(over.Node, part);
                UiWindow.Current!.Tree.SetPartAccessibility(kept.Node, part);
                return Column(over, kept);
            });

            AccessibilityTree accessibility = scene.Start();

            Assert.Equal(
                (SemanticsCurrent.Page, SemanticsCurrent.Step),
                (accessibility.Find(over.Node)!.Current, accessibility.Find(kept.Node)!.Current)
            );
        });

    /// <summary>
    /// Each kind of popup reaches the node, the app's over the part's, and None writes nothing; a node that stops giving one goes back
    /// to None and is reported as updated.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A combo box for each of the six values of <see cref="SemanticsPopup"/>; a combo box whose part gives Tree and whose app gives
    ///   Menu; and a combo box whose information is a signal giving Tree. The tree made.
    ///
    /// Steps:
    /// - Read each node's kind. Set the signal to information with none; update the tree; read the last node.
    ///
    /// Expected:
    /// - Each node holds its value, the node of None has no side object; Menu over the part's Tree; then None, updated.
    /// </remarks>
    [Fact]
    public void Popup_ReachesTheNode_TheAppsOverThePart_AndGoesBackToNone() =>
        ui.Invoke(() =>
        {
            SemanticsPopup[] values = Enum.GetValues<SemanticsPopup>();
            Assert.Equal(6, values.Length);
            var items = new Element[values.Length];
            Element over = default;
            Element changing = default;
            var given = new AccessibilityInfo { Role = SemanticsRole.ComboBox, Name = "box" };
            var info = Signal.Create(given with { Popup = SemanticsPopup.Tree });
            using var scene = new Scene();
            scene.Mount(() =>
            {
                for (int i = 0; i < values.Length; i++)
                {
                    items[i] = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.ComboBox, Popup = values[i] });
                }

                over = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Popup = SemanticsPopup.Menu });
                UiWindow.Current!.Tree.SetPartAccessibility(
                    over.Node,
                    new AccessibilityInfo { Role = SemanticsRole.ComboBox, Popup = SemanticsPopup.Tree }
                );
                changing = Box().Width(20).Height(5).Accessible(info);
                return Column([.. items, over, changing]);
            });

            AccessibilityTree accessibility = scene.Start();
            AccessibilityNode node = accessibility.Find(changing.Node)!;
            SemanticsPopup first = node.Popup;
            info.Set(given);
            bool updated = scene.UpdateChanges(node);

            Assert.Equal(values, items.Select(item => accessibility.Find(item.Node)!.Popup));
            Assert.Null(accessibility.Find(items[0].Node)!.More);
            Assert.Equal(SemanticsPopup.Menu, accessibility.Find(over.Node)!.Popup);
            Assert.Equal((SemanticsPopup.Tree, SemanticsPopup.None, true), (first, node.Popup, updated));
        });

    /// <summary>
    /// Taking away the information a part gave a node leaves the node as if the part had given none, and marks it for the next
    /// update; a node the part gave nothing is left as it is (a stack's panel that leaves, design §13.1, "Stack").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three boxes, each a group named by the app: the part gives the first the current step, the second the current step and
    ///   leaves it out of the accessibility tree, and the third nothing. The tree made.
    ///
    /// Steps:
    /// - Read the first node's current value and whether each box is left out. Take away the part's information of the three;
    ///   read whether each box is left out; update the tree; read the changes it reported and the current values of the three.
    ///
    /// Expected:
    /// - Step; the second alone left out. None left out after; the first updated, the second added, nothing for the third; the
    ///   three at None.
    /// </remarks>
    [Fact]
    public void ClearPartAccessibility_TakesAwayThePartsInformation_AndLeavesANodeWithoutIt() =>
        ui.Invoke(() =>
        {
            Element current = default;
            Element excluded = default;
            Element plain = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                Element Group(string name) => Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = name });
                current = Group("current");
                excluded = Group("excluded");
                plain = Group("plain");
                UiWindow.Current!.Tree.SetPartAccessibility(current.Node, new AccessibilityInfo { Current = SemanticsCurrent.Step });
                UiWindow.Current!.Tree.SetPartAccessibility(
                    excluded.Node,
                    new AccessibilityInfo { Current = SemanticsCurrent.Step, Excluded = true }
                );
                return Column(current, excluded, plain);
            });
            AccessibilityTree accessibility = scene.Start();
            UiTree tree = scene.Tree;
            Element[] boxes = [current, excluded, plain];
            bool[] Excluded() => [.. boxes.Select(box => tree.IsAccessibilityExcluded(box.Node))];
            SemanticsCurrent before = accessibility.Find(current.Node)!.Current;
            bool[] excludedBefore = Excluded();
            AccessibilityNodeId plainId = accessibility.Find(plain.Node)!.Id;

            foreach (Element box in boxes)
            {
                tree.ClearPartAccessibility(box.Node);
            }

            bool[] excludedAfter = Excluded();
            var recorder = new Recorder();
            accessibility.Bridge = recorder;
            accessibility.Update();
            accessibility.Bridge = null;
            AccessibilityNode[] nodes = [.. boxes.Select(box => accessibility.Find(box.Node)!)];

            Assert.Equal(SemanticsCurrent.Step, before);
            Assert.Equal([false, true, false], excludedBefore);
            Assert.Equal([false, false, false], excludedAfter);
            Assert.Contains(new AccessibilityChange(nodes[0].Id, AccessibilityChangeKind.Updated), recorder.Changes);
            Assert.Contains(new AccessibilityChange(nodes[1].Id, AccessibilityChangeKind.Added), recorder.Changes);
            Assert.DoesNotContain(recorder.Changes, change => change.Id == plainId);
            Assert.All(nodes, node => Assert.Equal(SemanticsCurrent.None, node.Current));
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

    /// <summary>
    /// A node a draw function adds whose information changes only its current item is written again and reported as updated, each
    /// time the value moves, to None included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A figure whose draw function adds one node of the role ListItem named "point", whose current item is a signal giving Page.
    ///   The tree made.
    ///
    /// Steps:
    /// - Read the drawn node. Set the signal to Step; update the tree; read the node and whether it was reported as updated. Set it to
    ///   None; update; read.
    ///
    /// Expected:
    /// - Page; Step, updated; None, updated.
    /// </remarks>
    [Fact]
    public void DrawnNode_ChangingOnlyItsValue_IsUpdated() =>
        ui.Invoke(() =>
        {
            var current = Signal.Create(SemanticsCurrent.Page);
            Element figure = default;
            using var scene = new Scene();
            scene.Mount(() =>
                figure = Box()
                    .Width(100)
                    .Height(10)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
                    .AccessibleChildren(
                        (children, bounds) =>
                            children.Add(
                                1,
                                new Rect(0, 0, 10, 10),
                                new AccessibilityInfo
                                {
                                    Role = SemanticsRole.ListItem,
                                    Name = "point",
                                    Current = current.Get(),
                                }
                            )
                    )
            );

            AccessibilityTree accessibility = scene.Start();
            AccessibilityNode point = accessibility.Find(figure.Node)!.Synthetic[0];
            SemanticsCurrent first = point.Current;

            current.Set(SemanticsCurrent.Step);
            bool stepUpdated = scene.UpdateChanges(point);
            SemanticsCurrent second = point.Current;

            current.Set(SemanticsCurrent.None);
            bool noneUpdated = scene.UpdateChanges(point);

            Assert.Equal((SemanticsCurrent.Page, SemanticsCurrent.Step, true), (first, second, stepUpdated));
            Assert.Equal((SemanticsCurrent.None, true), (point.Current, noneUpdated));
        });

    /// <summary>
    /// A value of none of the names of <see cref="SemanticsCurrent"/>, <see cref="SemanticsPopup"/>, <see cref="SemanticsLive"/>, or
    /// <see cref="SemanticsOrientation"/> throws, in an object initializer and in a with expression; every named value is taken.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make information with each named value of the four enumerations. Make information with the value one past the last name of
    ///   each, and with 255, by an object initializer and by a with expression.
    ///
    /// Expected:
    /// - Each named value is kept. Each value past the names throws <see cref="ArgumentOutOfRangeException"/> naming the member.
    /// </remarks>
    [Fact]
    public void UndefinedValues_Throw_AndEveryNamedValueIsTaken()
    {
        var plain = new AccessibilityInfo();
        Assert.Equal(
            Enum.GetValues<SemanticsCurrent>(),
            Enum.GetValues<SemanticsCurrent>().Select(value => new AccessibilityInfo { Current = value }.Current)
        );
        Assert.Equal(Enum.GetValues<SemanticsLive>(), Enum.GetValues<SemanticsLive>().Select(value => (plain with { Live = value }).Live));
        Assert.Equal(
            Enum.GetValues<SemanticsOrientation>(),
            Enum.GetValues<SemanticsOrientation>().Select(value => (plain with { Orientation = value }).Orientation)
        );

        foreach (byte past in new byte[] { 7, 255 })
        {
            Assert.Equal(
                nameof(AccessibilityInfo.Current),
                Assert.Throws<ArgumentOutOfRangeException>(() => new AccessibilityInfo { Current = (SemanticsCurrent)past }).ParamName
            );
            Assert.Equal(
                nameof(AccessibilityInfo.Current),
                Assert.Throws<ArgumentOutOfRangeException>(() => plain with { Current = (SemanticsCurrent)past }).ParamName
            );
        }

        Assert.Equal(Enum.GetValues<SemanticsPopup>(), Enum.GetValues<SemanticsPopup>().Select(value => (plain with { Popup = value }).Popup));
        foreach (byte past in new byte[] { 6, 255 })
        {
            Assert.Equal(
                nameof(AccessibilityInfo.Popup),
                Assert.Throws<ArgumentOutOfRangeException>(() => new AccessibilityInfo { Popup = (SemanticsPopup)past }).ParamName
            );
            Assert.Equal(
                nameof(AccessibilityInfo.Popup),
                Assert.Throws<ArgumentOutOfRangeException>(() => plain with { Popup = (SemanticsPopup)past }).ParamName
            );
        }

        foreach (byte past in new byte[] { 4, 255 })
        {
            Assert.Equal(
                nameof(AccessibilityInfo.Live),
                Assert.Throws<ArgumentOutOfRangeException>(() => new AccessibilityInfo { Live = (SemanticsLive)past }).ParamName
            );
            Assert.Equal(
                nameof(AccessibilityInfo.Live),
                Assert.Throws<ArgumentOutOfRangeException>(() => plain with { Live = (SemanticsLive)past }).ParamName
            );
        }

        foreach (byte past in new byte[] { 3, 255 })
        {
            Assert.Equal(
                nameof(AccessibilityInfo.Orientation),
                Assert.Throws<ArgumentOutOfRangeException>(() => new AccessibilityInfo { Orientation = (SemanticsOrientation)past }).ParamName
            );
            Assert.Equal(
                nameof(AccessibilityInfo.Orientation),
                Assert.Throws<ArgumentOutOfRangeException>(() => plain with { Orientation = (SemanticsOrientation)past }).ParamName
            );
        }
    }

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

        // Brings the accessibility tree up to date and returns whether it reported the node as updated.
        public bool UpdateChanges(AccessibilityNode node)
        {
            var recorder = new Recorder();
            Tree.MainWindow.Accessibility.Bridge = recorder;
            Tree.MainWindow.Accessibility.Update();
            Tree.MainWindow.Accessibility.Bridge = null;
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
