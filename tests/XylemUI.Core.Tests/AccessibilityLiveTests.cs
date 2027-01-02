using static XylemUI.Elements;

namespace XylemUI.Tests;

// A live setting on a node with no role reaches nothing, as the node is not in the accessibility tree: Debug builds say so (design
// §4.4.1, "Live regions"; Issue #1740).
[Collection(UiThreadGroup.Name)]
public sealed class AccessibilityLiveTests(UiThreadFixture ui)
{
    /// <summary>
    /// A box with a live setting and no role fails the invariant, whether the setting is there when the tree is made or comes later,
    /// and also with the role None.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Debug build (release ends the process). A window with a box, and the case's setting.
    ///
    /// Steps:
    /// - Make the tree with the setting on the box; and, in another window, make the tree, set it on the box, and update the tree.
    ///
    /// Expected:
    /// - <see cref="InvariantViolationException"/> both times.
    /// </remarks>
    /// <param name="live">The setting.</param>
    /// <param name="none">Whether the box is given the role None.</param>
    [Theory]
    [InlineData((int)SemanticsLive.Polite, false)]
    [InlineData((int)SemanticsLive.Assertive, false)]
    [InlineData((int)SemanticsLive.Polite, true)]
    public void LiveWithNoRole_FailsTheInvariant(int live, bool none) =>
        ui.Invoke(() =>
        {
#if !DEBUG
            Assert.Skip("Invariant.Fail ends the process in release builds; this check runs in the Debug configuration.");
#endif
            var info = new AccessibilityInfo { Live = (SemanticsLive)live, Role = none ? SemanticsRole.None : null };
            using var first = new Scene();
            first.Mount(() => Box().Accessible(info));

            _ = Assert.Throws<InvariantViolationException>(() => first.Start());

            Element box = default;
            using var later = new Scene();
            later.Mount(() => box = Box());
            AccessibilityTree accessibility = later.Start();
            later.Tree.SetPartAccessibility(box.Node, info);

            _ = Assert.Throws<InvariantViolationException>(accessibility.Update);
        });

    /// <summary>
    /// A setting that is off and one on a node with a role are no errors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a box with no role and the setting Off, and a box with the role Group and the setting Polite.
    ///
    /// Steps:
    /// - Make the tree.
    ///
    /// Expected:
    /// - The first box has no node; the second's node is Polite.
    /// </remarks>
    [Fact]
    public void LiveOnARole_OrOff_IsNoError() =>
        ui.Invoke(() =>
        {
            Element off = default;
            Element group = default;
            using var scene = new Scene();
            scene.Mount(() =>
                Column(
                    off = Box().Accessible(new AccessibilityInfo { Live = SemanticsLive.Off }),
                    group = Box().Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Live = SemanticsLive.Polite })
                )
            );

            AccessibilityTree accessibility = scene.Start();

            Assert.Null(accessibility.Find(off.Node));
            Assert.Equal(SemanticsLive.Polite, accessibility.Find(group.Node)!.Live);
        });

    // A tree of the UI with no frame: the accessibility tree is read without a layout.
    private sealed class Scene : IDisposable
    {
        private readonly NodeHandle _root;
        private ScopeHandle _scope;

        public Scene()
        {
            Tree = new UiTree();
            _root = Tree.CreateNode(new LayoutStyle());
            Tree.SetRoot(Tree.MainWindow, _root);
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
        }
    }
}
