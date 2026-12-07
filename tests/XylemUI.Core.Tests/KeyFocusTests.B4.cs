using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// Row B4's Core change for the lists (design §2.13, §13.1, "The list and data group"): the pseudo-state Selected and its look.
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// The selected look lies over the checked one and under the hovered and the pressed ones (design §2.13, the order of the looks:
    /// the node's own, checked, selected, hovered, pressed): a selected row still shows the pointer over it and its press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a gray background and the looks: checked red, selected yellow, hovered green, and pressed blue.
    ///   Drawn once.
    ///
    /// Steps:
    /// - Set the selected state and draw. Set the checked state and draw. Move over the box and draw; press it and draw; release it,
    ///   move away, and draw. Clear the selected state and draw; clear the checked state and draw.
    ///
    /// Expected:
    /// - Gray, yellow (selected), yellow (selected over checked), green (hovered over selected), blue (pressed over selected),
    ///   yellow, red (checked alone), gray.
    /// </remarks>
    [Fact]
    public void DisplayList_SelectedLook_LiesOverCheckedAndUnderHoveredAndPressed() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, Gray);
            scene.Tree.SetCheckedStyle(box, new PaintStyle { Background = Red });
            scene.Tree.SetSelectedStyle(box, new PaintStyle { Background = Yellow });
            scene.Tree.SetHoveredStyle(box, new PaintStyle { Background = Green });
            scene.Tree.SetPressedStyle(box, new PaintStyle { Background = Blue });
            scene.Start();
            var colors = new List<Color> { scene.BoxColor() };
            void Step(Action change)
            {
                change();
                scene.Draw();
                colors.Add(scene.BoxColor());
            }

            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Selected, on: true));
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true));
            Step(() => scene.Move(20, 20));
            Step(() => scene.Press(20, 20));
            Step(() =>
            {
                scene.Release(20, 20);
                scene.Move(150, 80);
            });
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Selected, on: false));
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Checked, on: false));

            Assert.Equal([Gray, Yellow, Yellow, Green, Blue, Yellow, Red, Gray], colors);
        });
}
