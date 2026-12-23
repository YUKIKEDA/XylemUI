namespace XylemUI.Tests;

// The moves of the focus that a focus handler asks for when no move of the focus sent its event (Issue #1169): the node was removed,
// or the window's activation changed.
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// A focus-out handler of a node that stops taking the focus moves the focus at once, and a later move goes where it is asked to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each way, a new window with a focused box whose focus-out focuses a second box, and a third box.
    ///
    /// Steps:
    /// - Remove the box; hide it; make it not focusable. After each, focus the third box.
    ///
    /// Expected:
    /// - The second box has the focus after the first step, and gets one focus-in; then the third has it.
    /// </remarks>
    /// <param name="way">How the box stops taking the focus.</param>
    [Theory]
    [InlineData("remove")]
    [InlineData("hide")]
    [InlineData("not focusable")]
    public void Lose_AFocusOutHandlerFocusesAnotherNode_MovesAtOnce(string way) =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle second, NodeHandle third) = ThreeBoxes();
            var log = new List<string>();
            scene.LogFocus(second, "second", log);
            scene.Tree.AddFocusHandler(box, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => scene.Tree.Focus.Focus(second));

            switch (way)
            {
                case "remove":
                    scene.Tree.Remove(box);
                    break;
                case "hide":
                    scene.Hide(box);
                    break;
                default:
                    scene.Tree.SetFocusable(box, false);
                    break;
            }

            Assert.Equal(second, scene.Tree.Focus.Focused);
            Assert.True(scene.Has(second, PseudoState.Focused));
            Assert.Equal(["in second"], log);
            Assert.True(scene.Tree.Focus.Focus(third));
            Assert.Equal(third, scene.Tree.Focus.Focused);
        });

    /// <summary>
    /// A focus-out handler that focuses a node of the subtree being removed moves nothing, then or later; one that focuses a
    /// descendant of a node that stops being focusable moves there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a focused box that has a focusable child, whose focus-out focuses the child, and other boxes.
    ///
    /// Steps:
    /// - Remove the box in the first window, and focus the third box. Make the box not focusable in the second window.
    ///
    /// Expected:
    /// - No node has the focus after the removal; then the third box has it. The child has the focus in the second window.
    /// </remarks>
    [Fact]
    public void Lose_AFocusOutHandlerFocusesADescendant_MovesOnlyWhenItStays() =>
        ui.Invoke(() =>
        {
            (Scene removed, NodeHandle box, NodeHandle third) = WithChild(out _);
            removed.Tree.Remove(box);
            Assert.True(removed.Tree.Focus.Focused.IsNone);
            Assert.True(removed.Tree.Focus.Focus(third));
            Assert.Equal(third, removed.Tree.Focus.Focused);

            (Scene kept, box, _) = WithChild(out NodeHandle child);
            kept.Tree.SetFocusable(box, false);
            Assert.Equal(child, kept.Tree.Focus.Focused);

            static (Scene Scene, NodeHandle Box, NodeHandle Third) WithChild(out NodeHandle child)
            {
                (Scene scene, NodeHandle box, _, NodeHandle third) = ThreeBoxes();
                NodeHandle inner = scene.Focusable(box, 5, 5, 10, 10);
                scene.Tree.AddFocusHandler(box, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent e) =>
                {
                    if (e.TargetNode != inner)
                    {
                        _ = scene.Tree.Focus.Focus(inner);
                    }
                });
                child = inner;
                return (scene, box, third);
            }
        });

    /// <summary>
    /// A node a handler focuses while the window's activation changes takes the focus: with its focus-in when the window becomes
    /// active, and kept until the window is active again when it stops being active.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box whose focus-out focuses a second box, whose focus-in focuses a third. The second and the third log.
    ///
    /// Steps:
    /// - Make the window not active; make it active; focus the box.
    ///
    /// Expected:
    /// - Not active: the second box is kept as the focused one, with no focus state and no event. Active: "in second", "out second",
    ///   "in third", and the third box has the focus. Then the box takes it, not a box asked for before.
    /// </remarks>
    [Fact]
    public void SetActive_AHandlerFocusesAnotherNode_TakesTheFocusWhileActive() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle second, NodeHandle third) = ThreeBoxes();
            var log = new List<string>();
            scene.LogFocus(second, "second", log);
            scene.LogFocus(third, "third", log);
            scene.Tree.AddFocusHandler(box, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => scene.Tree.Focus.Focus(second));
            scene.Tree.AddFocusHandler(second, FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => scene.Tree.Focus.Focus(third));

            scene.Input.SetActive(false);
            Assert.Equal(second, scene.Tree.Focus.Focused);
            Assert.False(scene.Has(second, PseudoState.Focused));
            Assert.Empty(log);

            scene.Input.SetActive(true);
            Assert.Equal(third, scene.Tree.Focus.Focused);
            Assert.True(scene.Has(third, PseudoState.Focused));
            Assert.Equal(["in second", "out second", "in third"], log);

            Assert.True(scene.Tree.Focus.Focus(box));
            Assert.Equal(box, scene.Tree.Focus.Focused);
        });

    // An active window with three focusable boxes, the first of which has the focus.
    private static (Scene Scene, NodeHandle Box, NodeHandle Second, NodeHandle Third) ThreeBoxes()
    {
        var scene = new Scene();
        NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
        NodeHandle second = scene.Focusable(scene.Root, 70, 10, 50, 50);
        NodeHandle third = scene.Focusable(scene.Root, 130, 10, 50, 50);
        scene.Start();
        Assert.True(scene.Tree.Focus.Focus(box));
        return (scene, box, second, third);
    }
}
