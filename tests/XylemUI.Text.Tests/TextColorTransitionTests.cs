using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The color of a text that follows its changes over a duration (design §2.14, "Transitions", Issue #1969), up to the display list. The
// moves are linear over 100 ms.
[Collection(UiThreadGroup.Name)]
public sealed class TextColorTransitionTests(UiThreadFixture ui) : IDisposable
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(100);
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Green = Color.FromRgb(0x00FF00);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);
    private static readonly Color Between = new(128, 0, 128, 255);

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A text's own color, and the one a container gives it, move from the old value to the new one, and turn around from the value on
    /// the screen.
    /// </summary>
    /// <param name="onContainer">Whether the color is written on the box around the text.</param>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" whose color, or its box's, a signal gives and follows its changes over 100 ms: red.
    ///
    /// Steps:
    /// - Set the signal to blue; draw; 50 ms later draw. Set it back to red; draw; 50 ms later draw; 50 ms later draw, and draw until no
    ///   frame is asked for.
    ///
    /// Expected:
    /// - Red, red, (128, 0, 128), the same as the move turns around, (192, 0, 64), and red, with no frame asked for.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changed_Moves_AndTurnsAroundFromTheScreen(bool onContainer) =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var scene = new TextScene(_font, time: time);
            Signal<Color> color = Signal.Create(Red);
            scene.Mount(() =>
            {
                Element text = Elements.Text("n");
                return (onContainer ? Box(text) : text).Foreground(color).Transition(NodeProperties.Foreground, Duration);
            });
            var shown = new List<Color> { Ink(scene) };

            color.Set(Blue);
            shown.Add(After(scene, time, 0));
            shown.Add(After(scene, time, 50));
            color.Set(Red);
            shown.Add(After(scene, time, 0));
            shown.Add(After(scene, time, 50));
            shown.Add(After(scene, time, 50));

            Assert.Equal([Red, Red, Between, Between, new Color(192, 0, 64, 255), Red], shown);
            for (int i = 0; i < 10 && scene.Scheduler.Pending; i++)
            {
                scene.Draw();
            }

            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// The text's draw function draws in the moving color, and the texts in the text keep the color around it, which its own color does
    /// not change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A green box around a text "n" of a color of its own, red, that follows its changes over 100 ms, with the text "nn" as an inline
    ///   object in it and a draw function that draws a layout of "nnn" with no color.
    ///
    /// Steps:
    /// - Set the color to blue; draw; 50 ms later draw.
    ///
    /// Expected:
    /// - (128, 0, 128) for the 3 glyphs of the draw function and for the text's own; green for the 2 of the inline object.
    /// </remarks>
    [Fact]
    public void Moving_ReachesTheDrawFunction_NotTheInlineObjects() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var scene = new TextScene(_font, time: time);
            var layout = new TextLayout("nnn", new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            Signal<Color> color = Signal.Create(Red);
            scene.Mount(() =>
                Box(
                        Elements
                            .Text(
                                (ref w) =>
                                {
                                    w.Write("n".AsSpan());
                                    w.Inline(Elements.Text("nn"));
                                }
                            )
                            .Foreground(color)
                            .Transition(NodeProperties.Foreground, Duration)
                            .Draw(
                                (DrawingContext context, Rect bounds) =>
                                {
                                    _ = context.LayoutText(layout, float.PositiveInfinity);
                                    context.DrawText(layout, bounds.X + 100, bounds.Y);
                                }
                            )
                    )
                    .Foreground(Green)
            );

            color.Set(Blue);
            scene.Draw();
            time.Advance(TimeSpan.FromMilliseconds(50));
            scene.Draw();

            Dictionary<int, Color> byGlyphs = scene.Commands().ToDictionary(c => c.Glyphs, c => c.Color);
            Assert.Equal(Between, byGlyphs[3]);
            Assert.Equal(Green, byGlyphs[2]);
            Assert.Equal(Between, byGlyphs[1]);
        });

    /// <summary>
    /// The frames of a moving color allocate nothing (design §1.4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" of a color of its own that follows its changes over 100 ms; 40 iterations first.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: 10 ms later, with the color set to red or blue in
    ///   turn every fourth time, draw.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void SteadyState_Moving_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var scene = new TextScene(_font, time: time);
            Signal<Color> color = Signal.Create(Red);
            scene.Mount(() => Elements.Text("n").Foreground(color).Transition(NodeProperties.Foreground, Duration));
            for (int i = 0; i < 40; i++)
            {
                Iteration(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Iteration);

            void Iteration(int step)
            {
                if (step % 4 == 0)
                {
                    color.Set(step % 8 == 0 ? Blue : Red);
                }

                time.Advance(TimeSpan.FromMilliseconds(10));
                scene.Draw();
            }
        });

    private static Color After(TextScene scene, TestTime time, int milliseconds)
    {
        time.Advance(TimeSpan.FromMilliseconds(milliseconds));
        scene.Draw();
        return Ink(scene);
    }

    private static Color Ink(TextScene scene) => Assert.Single(scene.Commands()).Color;
}
