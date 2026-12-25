using System.Text;

namespace XylemUI.Tests;

// Row I2 (design §7, "Gestures", the keyboard): the default keys of ScrollActions.ZoomIn, ZoomOut, and ZoomReset zoom the nearest
// box that zooms on the focus's route, and pass on where none does.
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// Ctrl with =, +, and the keypad's + zooms in; with -, _, and the keypad's - zooms out; with 0 and the keypad's 0 back to 1. A
    /// box that does not zoom leaves the keys unhandled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scroll containers 200 x 100 with content 1,000 high, each with a focusable leaf; the first zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - With the first leaf focused: Ctrl and =, +, the keypad's +; Ctrl and 0; Ctrl and -, _, the keypad's -; Ctrl and the keypad's
    ///   0.
    /// - With the second leaf focused: Ctrl and =.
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
            Assert.True(scene.Tree.Focus.Focus(leaf));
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
                        KeyModifiers.Control,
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
            Assert.True(scene.Tree.Focus.Focus(plainLeaf));
            bool plain = Send(Key.OemPlus, '=');

            Assert.Equal("1.1 1.25 1.5 1 0.9 0.8 0.75 1 False", $"{string.Join(" ", log)} {plain}");
        });
}
