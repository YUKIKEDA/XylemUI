using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A name the accessibility tree builds from text, a label's or its children's joined, is kept in the node's buffer (design §4.4.1,
// "The buffer of a name"; Issue #1535): a name that changes makes no string, a renamed node is one update and a name the same is none,
// and a node moves between a built name and one the app gives. The folded name of a node's content is tested over text leaves in
// Desktop.Tests (CandidateListAllocationTests), where text is shaped.
[Collection(UiThreadGroup.Name)]
public sealed class AccessibilityNameBufferTests(UiThreadFixture ui)
{
    /// <summary>
    /// A name from labels whose name changes allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button labelled by the groups "Name" and "B", whose first group's app information is a signal of two infos named "Name"
    ///   and "A longer name" made before; the tree made; warmed up with 20 of the steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the one info or the other in
    ///   turn, and update the tree.
    ///
    /// Expected:
    /// - No allocation; the button's name is then "Name B".
    /// </remarks>
    [Fact]
    public void ANameFromLabelsThatChanges_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var shortName = new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Name" };
            var longName = new AccessibilityInfo { Role = SemanticsRole.Group, Name = "A longer name" };
            var info = Signal.Create(shortName);
            Element button = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                Element first = Box().Width(20).Height(5).Accessible(info);
                Element second = Named("B");
                button = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button }).LabelledBy(first);
                UiWindow.Current!.Tree.AddAccessibilityRelation(button.Node, AccessibilityRelation.LabelledBy, second.Node);
                return Row(first, second, button);
            });
            AccessibilityTree accessibility = scene.Start();
            void Step(int i)
            {
                info.Set(i % 2 == 0 ? longName : shortName);
                accessibility.Update();
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Equal("Name B", accessibility.Find(button.Node)!.Name);
        });

    /// <summary>
    /// A name joined from children whose name changes allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row given the separator ", " and the role Row with the groups "A" and "B", whose second group's app information is a
    ///   signal of two infos named "B" and "Another" made before; the tree made; warmed up with 20 of the steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the one info or the other in
    ///   turn, and update the tree.
    ///
    /// Expected:
    /// - No allocation; the row's name is then "A, B".
    /// </remarks>
    [Fact]
    public void AJoinedNameThatChanges_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var b = new AccessibilityInfo { Role = SemanticsRole.Group, Name = "B" };
            var another = new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Another" };
            var info = Signal.Create(b);
            Element row = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                row = Row(Named("A"), Box().Width(20).Height(5).Accessible(info)).Accessible(new AccessibilityInfo { Role = SemanticsRole.Row });
                UiWindow.Current!.Tree.SetAccessibilityNameSeparator(row.Node, ", ");
                return row;
            });
            AccessibilityTree accessibility = scene.Start();
            void Step(int i)
            {
                info.Set(i % 2 == 0 ? another : b);
                accessibility.Update();
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Equal("A, B", accessibility.Find(row.Node)!.Name);
        });

    /// <summary>
    /// A built name that changes is one update of its node, and a label given a new string of the same text makes no update.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button labelled by a group whose app information is a signal named "Save"; the tree made; a recorder of the updates.
    ///
    /// Steps:
    /// - Set the signal to the name "Save as"; update the tree; read the updates. Set it to a new string "Save as" made from parts;
    ///   update; read the updates.
    ///
    /// Expected:
    /// - The first update holds the label's node and the button's once each, and the button's name is "Save as"; the second holds
    ///   none.
    /// </remarks>
    [Fact]
    public void ARename_IsOneUpdate_AndTheSameNameNone() =>
        ui.Invoke(() =>
        {
            var info = Signal.Create(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Save" });
            Element label = default;
            Element button = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                label = Box().Width(20).Height(5).Accessible(info);
                button = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button }).LabelledBy(label);
                return Row(label, button);
            });
            AccessibilityTree accessibility = scene.Start();
            var recorder = new Recorder();
            accessibility.Bridge = recorder;

            info.Set(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Save as" });
            accessibility.Update();
            AccessibilityChange[] renamed = [.. recorder.Changes];
            recorder.Changes.Clear();
            info.Set(new AccessibilityInfo { Role = SemanticsRole.Group, Name = string.Concat("Save", " as") });
            accessibility.Update();
            accessibility.Bridge = null;

            AccessibilityNode labelNode = accessibility.Find(label.Node)!;
            AccessibilityNode buttonNode = accessibility.Find(button.Node)!;
            Assert.Equal(
                (2, 1, 1),
                (
                    renamed.Length,
                    renamed.Count(c => c == new AccessibilityChange(labelNode.Id, AccessibilityChangeKind.Updated)),
                    renamed.Count(c => c == new AccessibilityChange(buttonNode.Id, AccessibilityChangeKind.Updated))
                )
            );
            Assert.Equal("Save as", buttonNode.Name);
            Assert.Empty(recorder.Changes);
        });

    /// <summary>
    /// A built name that becomes shorter is the shorter text alone, and an empty label leaves the other label's text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button labelled by a group whose app information is a signal named "A long label name" and by the group "B"; the tree
    ///   made.
    ///
    /// Steps:
    /// - Read the button's name. Set the signal to the name "Hi"; update the tree; read it. Set it to an empty name; update; read it.
    ///
    /// Expected:
    /// - "A long label name B"; "Hi B"; "B".
    /// </remarks>
    [Fact]
    public void ANameThatBecomesShorter_IsTheShorterText() =>
        ui.Invoke(() =>
        {
            var info = Signal.Create(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "A long label name" });
            Element button = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                Element label = Box().Width(20).Height(5).Accessible(info);
                Element other = Named("B");
                button = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button }).LabelledBy(label);
                UiWindow.Current!.Tree.AddAccessibilityRelation(button.Node, AccessibilityRelation.LabelledBy, other.Node);
                return Row(label, other, button);
            });
            AccessibilityTree accessibility = scene.Start();
            var seen = new List<string?> { accessibility.Find(button.Node)!.Name };

            info.Set(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Hi" });
            accessibility.Update();
            seen.Add(accessibility.Find(button.Node)!.Name);
            info.Set(new AccessibilityInfo { Role = SemanticsRole.Group, Name = string.Empty });
            accessibility.Update();
            seen.Add(accessibility.Find(button.Node)!.Name);

            Assert.Equal(["A long label name B", "Hi B", "B"], seen);
        });

    /// <summary>
    /// A node goes from a built name to one the app gives and back, and the built name is the label's text again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button labelled by the group "Label", whose app information is a signal of the role Button with no name; the tree made.
    ///
    /// Steps:
    /// - Read the button's name. Set the signal to the role Button and the name "Given"; update the tree; read it. Set it back;
    ///   update; read it.
    ///
    /// Expected:
    /// - "Label"; the very string "Given"; "Label".
    /// </remarks>
    [Fact]
    public void ABuiltName_GivesWayToAGivenName_AndComesBack() =>
        ui.Invoke(() =>
        {
            const string Given = "Given";
            var plain = new AccessibilityInfo { Role = SemanticsRole.Button };
            var info = Signal.Create(plain);
            Element button = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                Element label = Named("Label");
                button = Box().Width(20).Height(5).Accessible(info).LabelledBy(label);
                return Row(label, button);
            });
            AccessibilityTree accessibility = scene.Start();
            string? built = accessibility.Find(button.Node)!.Name;

            info.Set(plain with { Name = Given });
            accessibility.Update();
            string? given = accessibility.Find(button.Node)!.Name;
            info.Set(plain);
            accessibility.Update();

            Assert.Equal("Label", built);
            Assert.Same(Given, given);
            Assert.Equal("Label", accessibility.Find(button.Node)!.Name);
        });

    /// <summary>
    /// A name from labels with a range's prefix before it, whose label's name changes, allocates nothing, the names well over 32
    /// characters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider labelled by a group whose app information is a signal of two infos with names of 42 and 52 characters made before,
    ///   and given a range whose name prefix is "Minimum"; the tree made; warmed up with 20 of the steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the one info or the other in
    ///   turn, and update the tree.
    ///
    /// Expected:
    /// - No allocation; the slider's name is then "Minimum" and the shorter name.
    /// </remarks>
    [Fact]
    public void ANameWithARangesPrefix_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            const string Short = "The lowest temperature the room is kept at";
            const string Long = "The lowest temperature the heating keeps the room at";
            var shortName = new AccessibilityInfo { Role = SemanticsRole.Group, Name = Short };
            var longName = new AccessibilityInfo { Role = SemanticsRole.Group, Name = Long };
            var info = Signal.Create(shortName);
            Element slider = default;
            using var scene = new Scene();
            scene.Mount(() =>
            {
                Element label = Box().Width(20).Height(5).Accessible(info);
                slider = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Slider }).LabelledBy(label);
                UiWindow.Current!.Tree.SetAccessibilityRange(slider.Node, new Prefixed("Minimum"));
                return Row(label, slider);
            });
            AccessibilityTree accessibility = scene.Start();
            void Step(int i)
            {
                info.Set(i % 2 == 0 ? longName : shortName);
                accessibility.Update();
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Equal("Minimum " + Short, accessibility.Find(slider.Node)!.Name);
        });

    private static Element Named(string name) =>
        Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = name });

    // A range that gives only a prefix of the name.
    private sealed class Prefixed(string prefix) : IAccessibilityRange
    {
        public SemanticsRange? Range => null;

        public string? ValueText => null;

        public string? Name => null;

        public string? NamePrefix => prefix;
    }

    private sealed class Recorder : IAccessibilityBridge
    {
        public List<AccessibilityChange> Changes { get; } = [];

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes) => Changes.AddRange(changes);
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
