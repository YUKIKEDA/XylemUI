using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// Row PP1's second implementation PR (design §13.1, "The candidate list"): the pseudo-state Selected and its look, which lies over the
// checked look and under the hovered one (row PP1's third round, question 23).
public sealed partial class KeyFocusTests
{
    private static readonly Color Cyan = Color.FromRgb(0x33CCCC);

    /// <summary>
    /// The selected look lies over the checked look and under the hovered and the pressed ones (design §2.13, row PP1's third round,
    /// question 23): a selected row still shows the pointer over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a gray background and the looks: checked red, selected cyan, hovered green, and pressed blue.
    ///   Drawn once.
    ///
    /// Steps:
    /// - Set the checked state and draw. Set the selected state and draw. Move over the box and draw; press it and draw; release it,
    ///   move away, and draw. Clear the selected state and draw; clear the checked state and draw.
    ///
    /// Expected:
    /// - Gray, red (checked), cyan (selected over checked), green (hovered over selected), blue (pressed), cyan, red, gray.
    /// </remarks>
    [Fact]
    public void DisplayList_SelectedLook_LiesOverTheCheckedOne_AndUnderTheHoveredAndPressedOnes() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, Gray);
            scene.Tree.SetCheckedStyle(box, new PaintStyle { Background = Red });
            scene.Tree.SetSelectedStyle(box, new PaintStyle { Background = Cyan });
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

            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true));
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Selected, on: true));
            Step(() => scene.Move(20, 20));
            Step(() => scene.Press(20, 20));
            Step(() =>
            {
                scene.Release(20, 20);
                scene.Move(150, 80);
            });
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Selected, on: false));
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Checked, on: false));

            Assert.Equal([Gray, Red, Cyan, Green, Blue, Cyan, Red, Gray], colors);
        });

    /// <summary>
    /// The selected look's ring is drawn over the checked look's ring and under the hovered look's ring, in the order the looks lie
    /// over each other (design §2.13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a checked look of a red ring of 1, a selected look of a cyan ring of 2, and a hovered look of a
    ///   green ring of 3, in the checked state. Drawn once.
    ///
    /// Steps:
    /// - Set the selected state; draw and read the rings. Move over the box; draw and read them. Move away and clear the selected
    ///   state; draw and read them.
    ///
    /// Expected:
    /// - One ring each time: cyan of 2, then green of 3, then red of 1.
    /// </remarks>
    [Fact]
    public void DisplayList_SelectedRing_LiesBetweenTheCheckedAndHoveredRings() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetCheckedStyle(box, new PaintStyle { InnerRing = new InnerRing(Red, 1) });
            scene.Tree.SetSelectedStyle(box, new PaintStyle { InnerRing = new InnerRing(Cyan, 2) });
            scene.Tree.SetHoveredStyle(box, new PaintStyle { InnerRing = new InnerRing(Green, 3) });
            scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true);
            scene.Start();
            var rings = new List<(Color, float)>();
            void Read()
            {
                scene.Draw();
                rings.AddRange(Shapes(scene).Select(static r => (r.BorderColor, r.BorderWidths.Left)));
            }

            scene.Tree.SetPseudoState(box, PseudoState.Selected, on: true);
            Read();
            scene.Move(20, 20);
            Read();
            scene.Move(150, 80);
            scene.Tree.SetPseudoState(box, PseudoState.Selected, on: false);
            Read();

            Assert.Equal([(Cyan, 2f), (Green, 3f), (Red, 1f)], rings);
        });
}
