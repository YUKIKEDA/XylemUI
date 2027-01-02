using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The shadows of a text that follow their changes over a duration (row T14, design §4.8, "文字の影"), up to the display list. The moves
// are linear over 100 ms, and the shadows have no blur unless a test says so.
[Collection(UiThreadGroup.Name)]
public sealed class TextShadowTransitionTests(UiThreadFixture ui) : IDisposable
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Half = TimeSpan.FromMilliseconds(50);
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    private static readonly TextShadows RedShadow = [new(Red, Vector2.Zero, 0)];
    private static readonly TextShadows BlueShadow = [new(Blue, new Vector2(8, 4), 0)];

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// Each pair of shadows mixes its color, offset, and blur, and a shadow with none to pair with fades at its own offset and blur;
    /// a curve that goes past the end keeps the blur at 0 or more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of a red shadow at (0, 0) with a blur of 2, and a list of a blue one at (8, 4) with a blur of 6 and a red one at (1, 2)
    ///   with a blur of 10.
    ///
    /// Steps:
    /// - Mix them at 0.5, the other way at 0.25, and at 2 from the blur of 6 to that of 2.
    ///
    /// Expected:
    /// - At 0.5: (128, 0, 128) at (4, 2) with 4, and red with an alpha of 128 at (1, 2) with 10. The other way at 0.25: (64, 0, 191)
    ///   at (6, 3) with 5, and red with an alpha of 191 at (1, 2) with 10. At 2: a blur of 0.
    /// </remarks>
    [Fact]
    public void Mix_PairsInOrder_AndFadesTheRestInPlace()
    {
        TextShadows one = [new(Red, Vector2.Zero, 2)];
        TextShadows two = [new(Blue, new Vector2(8, 4), 6), new(Red, new Vector2(1, 2), 10)];
        var room = TextShadows.Room(2);

        room.Mix(one, two, 0.5f);
        Assert.Equal<TextShadows>([new(new Color(128, 0, 128, 255), new Vector2(4, 2), 4), new(Red with { A = 128 }, new Vector2(1, 2), 10)], room);

        room.Mix(two, one, 0.25f);
        Assert.Equal<TextShadows>([new(new Color(64, 0, 191, 255), new Vector2(6, 3), 5), new(Red with { A = 191 }, new Vector2(1, 2), 10)], room);

        room.Mix(two, one, 2);
        Assert.Equal(0, room[0].BlurRadius);
    }

    /// <summary>
    /// A text's own shadows, and those a container gives it, move from the old value to the new one, and turn around from the value on
    /// the screen.
    /// </summary>
    /// <param name="onContainer">Whether the shadows are written on the box around the text.</param>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" whose shadows, or its box's, a signal gives and follow their changes over 100 ms: a red one at (0, 0).
    ///
    /// Steps:
    /// - Set the signal to a blue one at (8, 4); draw; 50 ms later draw. Set it back to the red one; draw; 50 ms later draw; 50 ms later
    ///   draw, and draw until no frame is asked for.
    ///
    /// Expected:
    /// - Red at the start; (128, 0, 128) moved by (4, 2) halfway; the same as the move turns around; (192, 0, 64) moved by (2, 1) halfway
    ///   back; red at the start's place at the end, with no frame asked for.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changed_Moves_AndTurnsAroundFromTheScreen(bool onContainer) =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var scene = new TextScene(_font, time: time);
            Signal<TextShadows?> shadows = Signal.Create<TextShadows?>(RedShadow);
            scene.Mount(() =>
            {
                Element text = Elements.Text("n");
                Element node = onContainer ? Box(text) : text;
                _ = node.TextShadows(shadows).Transition(NodeProperties.TextShadows, Duration);
                return node;
            });
            (Color color, float x, float y) = Assert.Single(Read(scene));
            Assert.Equal(Red, color);

            shadows.Set(BlueShadow);
            scene.Draw();
            Assert.Equal((Red, x, y), Assert.Single(Read(scene)));

            Next(scene, time);
            Assert.Equal((new Color(128, 0, 128, 255), x + 4, y + 2), Assert.Single(Read(scene)));

            shadows.Set(RedShadow);
            scene.Draw();
            Assert.Equal((new Color(128, 0, 128, 255), x + 4, y + 2), Assert.Single(Read(scene)));

            Next(scene, time);
            Assert.Equal((new Color(192, 0, 64, 255), x + 2, y + 1), Assert.Single(Read(scene)));

            Next(scene, time);
            Assert.Equal((Red, x, y), Assert.Single(Read(scene)));
            Settle(scene);
        });

    /// <summary>
    /// Shadows taken away move to the ones around the node, and to none where there are none around it.
    /// </summary>
    /// <param name="around">Whether the box around the text has the red shadow.</param>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" with a blue shadow at (8, 4) that follows its changes over 100 ms, in a box with a red one at (0, 0) or with none.
    ///
    /// Steps:
    /// - Set the text's shadows to null; draw; 50 ms later draw; 50 ms later draw.
    ///
    /// Expected:
    /// - Halfway: (128, 0, 128) with the red one around it, blue with an alpha of 128 with none. At the end: red, or no shadow.
    /// </remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TakenAway_MovesToTheOnesAround(bool around) =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var scene = new TextScene(_font, time: time);
            Signal<TextShadows?> shadows = Signal.Create<TextShadows?>(BlueShadow);
            scene.Mount(() =>
                Box(Elements.Text("n").TextShadows(shadows).Transition(NodeProperties.TextShadows, Duration)).TextShadows(around ? RedShadow : null)
            );

            shadows.Set(null);
            scene.Draw();
            Next(scene, time);
            Color expected = around ? new Color(128, 0, 128, 255) : Blue with { A = 128 };
            Assert.Equal([expected], Read(scene).Select(s => s.Color));

            Next(scene, time);
            Assert.Equal(around ? [Red] : [], Read(scene).Select(s => s.Color));
            Settle(scene);
        });

    /// <summary>
    /// The shadows of a state's look move in and out on a text and on a box around one.
    /// </summary>
    /// <param name="onContainer">Whether the look is the box's around the text.</param>
    /// <remarks>
    /// Preconditions:
    /// - A text "n", or a box around it, with a blue shadow while hovered that follows its changes over 100 ms.
    ///
    /// Steps:
    /// - Move the pointer onto the text; draw; 50 ms later draw; 50 ms later draw.
    ///
    /// Expected:
    /// - No shadow before; blue with an alpha of 128 halfway; blue at the end.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStatesLook_MovesIn(bool onContainer) =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var scene = new TextScene(_font, time: time);
            scene.Mount(() =>
            {
                Element text = Elements.Text("n");
                Element node = onContainer ? Box(text) : text;
                return node.Hovered(new PaintStyle { TextShadows = BlueShadow }).Transition(NodeProperties.TextShadows, Duration);
            });
            Assert.Empty(Read(scene));

            scene.Mouse(PointerInputKind.Move, 3, 8);
            scene.Draw();
            Next(scene, time);
            Assert.Equal([Blue with { A = 128 }], Read(scene).Select(s => s.Color));

            Next(scene, time);
            Assert.Equal([Blue], Read(scene).Select(s => s.Color));
        });

    /// <summary>
    /// While the OS asks for less motion, the shadows change at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" with a red shadow that follows its changes over 100 ms, and less motion asked for.
    ///
    /// Steps:
    /// - Set the shadow to the blue one; draw.
    ///
    /// Expected:
    /// - The blue shadow, with no frame asked for.
    /// </remarks>
    [Fact]
    public void ReduceMotion_ChangesAtOnce() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font, time: new TestTime());
            scene.Tree.MainWindow.Animations.ReduceMotion = true;
            Signal<TextShadows?> shadows = Signal.Create<TextShadows?>(RedShadow);
            scene.Mount(() => Elements.Text("n").TextShadows(shadows).Transition(NodeProperties.TextShadows, Duration));

            shadows.Set(BlueShadow);
            scene.Draw();

            Assert.Equal([Blue], Read(scene).Select(s => s.Color));
            Settle(scene);
        });

    /// <summary>
    /// The frames of moves that turn around again and again allocate nothing (design §1.4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" whose shadows follow their changes over 100 ms, between a red one, and a blue and a red one; 40 iterations first.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: 10 ms later, with the other list set every fourth
    ///   time, draw.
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
            TextShadows two = [BlueShadow[0], RedShadow[0]];
            Signal<TextShadows?> shadows = Signal.Create<TextShadows?>(RedShadow);
            scene.Mount(() => Elements.Text("n").TextShadows(shadows).Transition(NodeProperties.TextShadows, Duration));
            for (int i = 0; i < 40; i++)
            {
                Iteration(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Iteration);

            void Iteration(int step)
            {
                if (step % 4 == 0)
                {
                    shadows.Set(step % 8 == 0 ? two : RedShadow);
                }

                time.Advance(TimeSpan.FromMilliseconds(10));
                scene.Draw();
            }
        });

    private static void Next(TextScene scene, TestTime time)
    {
        time.Advance(Half);
        scene.Draw();
    }

    // Draws until no frame is asked for: a move that is over asks for none.
    private static void Settle(TextScene scene)
    {
        for (int i = 0; i < 10 && scene.Scheduler.Pending; i++)
        {
            scene.Draw();
        }

        Assert.False(scene.Scheduler.Pending);
    }

    // The shadows of the last frame: the color and the place of the first glyph of each.
    private static List<(Color Color, float X, float Y)> Read(TextScene scene)
    {
        var shadows = new List<(Color, float, float)>();
        DisplayListReader reader = scene.Window.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.StretchedGlyphs)
            {
                ReadOnlySpan<StretchedGlyph> glyphs = reader.ReadStretchedGlyphs(out Color color);
                shadows.Add((color, glyphs[0].X, glyphs[0].Y));
            }
            else
            {
                Assert.Equal(CommandTag.GlyphRun, tag);
                _ = reader.ReadGlyphRun();
            }
        }

        return shadows;
    }
}
