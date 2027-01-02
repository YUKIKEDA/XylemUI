using System.Text;

namespace XylemUI.Tests;

// Row I2 (design §7, "Gestures", the keyboard): the default keys of ScrollActions.ZoomIn, ZoomOut, and ZoomReset zoom the nearest
// box that zooms on the focus's route, and pass on where none does.
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// The secondary key (Control, or the command key on macOS) with =, +, and the keypad's + zooms in; with -, _, and the keypad's
    /// - zooms out; with 0 and the keypad's 0 back to 1. A box that does not zoom leaves the keys unhandled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scroll containers 200 x 100 with content 1,000 high, each with a focusable leaf; the first zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - With the first leaf focused, each with the secondary key: =, +, the keypad's +; 0; -, _, the keypad's -; the keypad's 0.
    /// - With the second leaf focused: the secondary key and =.
    ///
    /// Expected:
    /// - "1.1 1.25 1.5 1 0.9 0.8 0.75 1", each handled; the second not handled.
    /// </remarks>
    [Fact]
    public void ZoomKeys_StepTheBoxThatZooms_AndPassOnElsewhere() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle zooms, NodeHandle content) = scene.Scroller(scene.Root, 0, 0, 200, 100, 1_000);
            NodeHandle leaf = scene.Focusable(content, 0, 0, 20, 20);
            (_, NodeHandle plainContent) = scene.Scroller(scene.Root, 0, 100, 200, 100, 1_000);
            NodeHandle plainLeaf = scene.Focusable(plainContent, 0, 0, 20, 20);
            scene.Tree.SetZoom(zooms, 0.5f, 4);
            scene.Start();
            Assert.True(scene.Tree.MainWindow.Focus.Focus(leaf));
            scene.Draw();
            ScrollState state = scene.Tree.ScrollStateFor(zooms);
            var log = new List<string>();
            bool Send(Key key, char character) =>
                scene.Input.Handle(
                    new KeyInput(
                        KeyEventKind.Down,
                        key,
                        PhysicalKey.None,
                        default,
                        OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control,
                        false,
                        TimeSpan.Zero,
                        CharWithoutModifiers: character == '\0' ? default : new Rune(character)
                    )
                );
            void Step(Key key, char character) => log.Add(Send(key, character) ? $"{state.ZoomValue:0.##}" : "unhandled");

            Step(Key.OemPlus, '=');
            Step(Key.OemPlus, '+');
            Step(Key.Add, '\0');
            Step(Key.D0, '0');
            Step(Key.OemMinus, '-');
            Step(Key.OemMinus, '_');
            Step(Key.Subtract, '\0');
            Step(Key.NumPad0, '\0');
            Assert.True(scene.Tree.MainWindow.Focus.Focus(plainLeaf));
            bool plain = Send(Key.OemPlus, '=');

            Assert.Equal("1.1 1.25 1.5 1 0.9 0.8 0.75 1 False", $"{string.Join(" ", log)} {plain}");
        });

    /// <summary>
    /// The focus brings a node into view in a box that zooms by where the box shows it, zoomed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container 200 x 100 with content 1,000 high that zooms from 0.5 to 4, at 2 about its start; a focusable 20 x 20
    ///   leaf at (0, 80) of the content, shown at (0, 160, 40, 40), below the viewport.
    ///
    /// Steps:
    /// - Focus the leaf; draw.
    ///
    /// Expected:
    /// - The leaf's box in the window is 40 x 40, from 0 to 100 on y.
    /// </remarks>
    [Fact]
    public void Focus_InABoxThatZooms_RevealsTheZoomedNode() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle zooms, NodeHandle content) = scene.Scroller(scene.Root, 0, 0, 200, 100, 1_000);
            NodeHandle leaf = scene.Focusable(content, 0, 80, 20, 20);
            scene.Tree.SetZoom(zooms, 0.5f, 4);
            scene.Start();
            scene.Draw();
            scene.Tree.ScrollStateFor(zooms).ZoomTo(2, System.Numerics.Vector2.Zero);
            scene.Draw();

            Assert.True(scene.Tree.MainWindow.Focus.Focus(leaf));
            scene.Draw();

            Rect box = scene.Tree.WindowBoxOf(leaf);
            Assert.Equal((40f, 40f), (box.Width, box.Height));
            Assert.InRange(box.Y, 0, 60);
        });
}
