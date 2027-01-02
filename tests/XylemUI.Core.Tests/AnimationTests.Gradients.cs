using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Tests;

// The transitions between gradients (row AN2, design §2.14, "グラデーションの混ぜ方").
public sealed partial class AnimationTests
{
    private static readonly GradientBrush RedToBlue = GradientBrush.Linear(90, [new(0, Red), new(1, Blue)]);

    /// <summary>
    /// A solid color and a gradient mix as two gradients of the same shape, and no paint as the shape with no alpha.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms, linear, on the background.
    ///
    /// Steps:
    /// - Go from solid blue to a linear gradient of 90 degrees from red to blue, and read it at 25 ms; from the gradient to solid
    ///   blue at 25 ms; from no paint to the gradient at 25 ms.
    ///
    /// Expected:
    /// - Each time one linear gradient of 90 degrees with stops at 0 and 1 and a share of 1. Its first stop is a quarter of the way
    ///   from blue to red, then from red to blue, then red at a quarter of its alpha; its second stop is blue, blue, and blue at a
    ///   quarter of its alpha.
    /// </remarks>
    [Fact]
    public void Gradient_WithASolidColorOrNone_MixesInItsShape() =>
        ui.Invoke(() =>
        {
            GradientLayer fromSolid = Assert.Single(At(new Paint(Blue), RedToBlue, 25));
            AssertRows(fromSolid, (0, new Vector4(0.25f, 0, 0.75f, 1)), (1, new Vector4(0, 0, 1, 1)));
            Assert.Equal((GradientKind.Linear, 90f, 1f), (fromSolid.Kind, fromSolid.Angle, fromSolid.Weight));

            GradientLayer toSolid = Assert.Single(At(RedToBlue, new Paint(Blue), 25));
            AssertRows(toSolid, (0, new Vector4(0.75f, 0, 0.25f, 1)), (1, new Vector4(0, 0, 1, 1)));

            GradientLayer fromNone = Assert.Single(At(null, RedToBlue, 25));
            AssertRows(fromNone, (0, new Vector4(0.25f, 0, 0, 0.25f)), (1, new Vector4(0, 0, 0.25f, 0.25f)));
        });

    /// <summary>
    /// Two gradients of a kind with as many stops move their angle by its number, their offsets, and their colors, premultiplied.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms, linear, on the background.
    ///
    /// Steps:
    /// - Go from a linear gradient of 350 degrees with red at 0 and blue at 0.2 to one of 10 degrees with a transparent black at 0.4
    ///   and blue at 1, and read it at 50 ms. Go between two radial gradients, of the centers (0, 0) and (1, 0.5) and the radii 0.5
    ///   and 1.5, and read it at 50 ms.
    ///
    /// Expected:
    /// - 180 degrees (back by 340, not on by 20); the stops at 0.2 and 0.6; the first is red at half its alpha, not a dark red.
    /// - The center (0.5, 0.25) and the radius 1.
    /// </remarks>
    [Fact]
    public void Gradient_WithAsManyStops_MovesItsPositions() =>
        ui.Invoke(() =>
        {
            GradientLayer linear = Assert.Single(
                At(
                    GradientBrush.Linear(350, [new(0, Red), new(0.2f, Blue)]),
                    GradientBrush.Linear(10, [new(0.4f, new Color(0, 0, 0, 0)), new(1, Blue)]),
                    50
                )
            );
            Assert.Equal(180, linear.Angle, 0.001f);
            AssertRows(linear, (0.2f, new Vector4(0.5f, 0, 0, 0.5f)), (0.6f, new Vector4(0, 0, 1, 1)));

            GradientStop[] stops = [new(0, Red), new(1, Blue)];
            GradientLayer radial = Assert.Single(
                At(GradientBrush.Radial(Vector2.Zero, 0.5f, stops), GradientBrush.Radial(new Vector2(1, 0.5f), 1.5f, stops), 50)
            );
            Assert.Equal((new Vector2(0.5f, 0.25f), 1f), (radial.Center, radial.Radius));
        });

    /// <summary>
    /// Two gradients with different numbers of stops keep the offsets of both and mix the colors there; a hard edge stays one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms, linear, on the background.
    ///
    /// Steps:
    /// - Go from red at 0 and blue at 1 to blue at 0, blue and red at 0.5 (a hard edge), and red at 1; read it at 0 and at 50 ms.
    ///
    /// Expected:
    /// - Stops at 0, 0.5, 0.5, and 1. At 0 ms their colors are the first gradient's: red, half red and half blue twice, and blue. At
    ///   50 ms they are halfway to blue, blue, red, and red.
    /// </remarks>
    [Fact]
    public void Gradient_WithOtherStops_KeepsTheOffsetsOfBoth() =>
        ui.Invoke(() =>
        {
            GradientBrush edge = GradientBrush.Linear(90, [new(0, Blue), new(0.5f, Blue), new(0.5f, Red), new(1, Red)]);
            var red = new Vector4(1, 0, 0, 1);
            var blue = new Vector4(0, 0, 1, 1);
            Vector4 half = (red + blue) / 2;

            AssertRows(Assert.Single(At(RedToBlue, edge, 0)), (0, red), (0.5f, half), (0.5f, half), (1, blue));
            AssertRows(Assert.Single(At(RedToBlue, edge, 50)), (0, half), (0.5f, (half + blue) / 2), (0.5f, (half + red) / 2), (1, half));
        });

    /// <summary>
    /// Two gradients of different kinds or color spaces are both drawn, each with its share, and neither changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms, linear, on the background.
    ///
    /// Steps:
    /// - Go from a linear gradient to a radial one, and to a linear one of 0 degrees in Oklab; read each at 25 ms.
    ///
    /// Expected:
    /// - The linear gradient at a share of 0.75, 90 degrees, with its own colors, and the other at 0.25: the radial one, and the one
    ///   in Oklab at 0 degrees.
    /// </remarks>
    [Fact]
    public void Gradient_OfAnotherKindOrColorSpace_CrossFades() =>
        ui.Invoke(() =>
        {
            GradientStop[] stops = [new(0, Red), new(1, Blue)];
            List<GradientLayer> kinds = At(RedToBlue, GradientBrush.Radial(new Vector2(0.5f), 1, stops), 25);
            Assert.Equal([GradientKind.Linear, GradientKind.Radial], kinds.ConvertAll(layer => layer.Kind));
            Assert.Equal([0.75f, 0.25f], kinds.ConvertAll(layer => layer.Weight));
            AssertRows(kinds[0], (0, new Vector4(1, 0, 0, 1)), (1, new Vector4(0, 0, 1, 1)));

            List<GradientLayer> spaces = At(RedToBlue, GradientBrush.Linear(0, stops, GradientColorSpace.Oklab), 25);
            Assert.Equal([GradientColorSpace.Srgb, GradientColorSpace.Oklab], spaces.ConvertAll(layer => layer.ColorSpace));
            Assert.Equal([0.75f, 0.25f], spaces.ConvertAll(layer => layer.Weight));
            Assert.Equal([90f, 0f], spaces.ConvertAll(layer => layer.Angle));
        });

    /// <summary>
    /// A target that changes on the way goes on from the picture on the screen; a gradient of a kind in the picture is moved, not
    /// added, and a solid color moves the stops of every gradient and leaves the shares.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms, linear, on the background, halfway from a linear gradient of 90 degrees to a radial one.
    ///
    /// Steps:
    /// - Make the target a linear gradient of 0 degrees at 50 ms; read it at 50, 100, and 150 ms. Make the target solid blue at 100
    ///   ms instead; read it at 150 ms.
    ///
    /// Expected:
    /// - At 50 ms both have a share of 0.5 and the linear one is at 90 degrees, as before the change. At 100 ms the linear one is at
    ///   0.75 and 45 degrees, the radial one at 0.25. At 150 ms the paint is the target itself.
    /// - On the way to blue, the shares stay 0.75 and 0.25, and at half of the way the first stop of each is half red and half blue.
    /// </remarks>
    [Fact]
    public void Gradient_WithATargetChangedOnTheWay_GoesOnFromThePicture() =>
        ui.Invoke(() =>
        {
            GradientStop[] stops = [new(0, Red), new(1, Blue)];
            GradientBrush radial = GradientBrush.Radial(new Vector2(0.5f), 1, stops);
            GradientBrush up = GradientBrush.Linear(0, stops);
            NodeTransitions transitions = Transitions(Curve.Linear);
            _ = Background(transitions, RedToBlue, 0);
            _ = Background(transitions, radial, 0);
            _ = Background(transitions, radial, 50);

            List<GradientLayer> changed = Layers(Background(transitions, up, 50));
            Assert.Equal([0.5f, 0.5f], changed.ConvertAll(layer => layer.Weight));
            Assert.Equal(90, changed[0].Angle);

            List<GradientLayer> between = Layers(Background(transitions, up, 100));
            Assert.Equal([GradientKind.Linear, GradientKind.Radial], between.ConvertAll(layer => layer.Kind));
            Assert.Equal([0.75f, 0.25f], between.ConvertAll(layer => layer.Weight));
            Assert.Equal(45, between[0].Angle);

            _ = Background(transitions, new Paint(Blue), 100);
            List<GradientLayer> toSolid = Layers(Background(transitions, new Paint(Blue), 150));
            Assert.Equal([0.75f, 0.25f], toSolid.ConvertAll(layer => layer.Weight));
            Assert.All(toSolid, layer => AssertRows(layer, (0, new Vector4(0.5f, 0, 0.5f, 1)), (1, new Vector4(0, 0, 1, 1))));

            _ = Background(transitions, up, 150);
            Assert.Equal(new Paint(default, up), Background(transitions, up, 250));
        });

    /// <summary>
    /// A target that changes again and again before its move ends, each time with stops at other offsets, does not add stops without
    /// end, and the picture does not jump when it changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms, linear, on the background, from a linear gradient of two stops.
    ///
    /// Steps:
    /// - 300 times, 8 ms apart: read the picture, give a linear gradient of three stops, the middle one at another offset each time,
    ///   and read the picture at the same time.
    ///
    /// Expected:
    /// - The picture never has more than 35 stops (the 32 kept and the target's 3). At each change its color at 0, 0.1, … 1 stays
    ///   within one level of 8 bits.
    /// </remarks>
    [Fact]
    public void Gradient_WithATargetThatKeepsChanging_KeepsFewStops() =>
        ui.Invoke(() =>
        {
            NodeTransitions transitions = Transitions(Curve.Linear);
            GradientBrush target = RedToBlue;
            _ = Background(transitions, target, 0);
            int most = 0;
            for (int i = 1; i <= 300; i++)
            {
                Paint? before = Background(transitions, target, i * 8);
                Vector4[] shown = before?.Gradient?.Mix is null ? [] : Colors(Assert.Single(Layers(before)));
                target = GradientBrush.Linear(90, [new(0, Red), new(0.05f + (((i * 37) % 90) / 100f), Gray), new(1, Blue)]);
                GradientLayer layer = Assert.Single(Layers(Background(transitions, target, i * 8)));
                most = Math.Max(most, layer.Rows.Length);
                Vector4[] changed = Colors(layer);
                for (int c = 0; c < shown.Length; c++)
                {
                    float jump = Vector4.Distance(shown[c], changed[c]);
                    Assert.True(jump < 1f / 255, $"Change {i} moved the color at {c / 10f} by {jump}.");
                }
            }

            Assert.InRange(most, 3, 35);

            static Vector4[] Colors(GradientLayer layer)
            {
                var colors = new Vector4[11];
                for (int c = 0; c < colors.Length; c++)
                {
                    float at = c / 10f;
                    int next = 0;
                    while (next < layer.Rows.Length && layer.Rows[next].Offset <= at)
                    {
                        next++;
                    }

                    GradientRow before = layer.Rows[Math.Max(next - 1, 0)];
                    GradientRow after = layer.Rows[Math.Min(next, layer.Rows.Length - 1)];
                    colors[c] =
                        after.Offset > before.Offset
                            ? Vector4.Lerp(before.Color, after.Color, (at - before.Offset) / (after.Offset - before.Offset))
                            : before.Color;
                }

                return colors;
            }
        });

    /// <summary>
    /// A curve that overshoots takes the angle past its end, and keeps the shares, the radius, and the stops within theirs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of 100 ms along a cubic Bézier of (0.3, 2, 0.7, 2), above 1 at its middle.
    ///
    /// Steps:
    /// - Go from a linear gradient of 0 degrees with stops at 0 and 0.5 to one of 100 degrees with stops at 0.5 and 1; read it at 50
    ///   ms.
    ///
    /// Expected:
    /// - The angle is above 100; the stops are at 0.5 and 1, with the target's colors.
    /// </remarks>
    [Fact]
    public void Gradient_AlongACurveThatOvershoots_KeepsItsStopsInRange() =>
        ui.Invoke(() =>
        {
            NodeTransitions transitions = Transitions(Curve.CubicBezier(0.3f, 2, 0.7f, 2));
            GradientBrush target = GradientBrush.Linear(100, [new(0.5f, Red), new(1, Blue)]);
            _ = Background(transitions, GradientBrush.Linear(0, [new(0, Blue), new(0.5f, Red)]), 0);
            _ = Background(transitions, target, 0);
            GradientLayer layer = Assert.Single(Layers(Background(transitions, target, 50)));
            Assert.True(layer.Angle > 100, $"{layer.Angle}");
            AssertRows(layer, (0.5f, new Vector4(1, 0, 0, 1)), (1, new Vector4(0, 0, 1, 1)));
        });

    /// <summary>
    /// A frame that moves a gradient to another, of its kind or of another, allocates nothing (design §11.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes whose backgrounds are signals with transitions of an hour: one from a linear gradient to a linear one of three
    ///   stops, one from a linear gradient to a radial one. Warmed up with 20 frames.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: advance the clock by 16 ms and run the frame.
    ///
    /// Expected:
    /// - 0 bytes in every window; both still run after them.
    /// </remarks>
    [Fact]
    public void SteadyState_RunningGradientTransitions_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var same = Signal.Create<Paint>(RedToBlue);
            var other = Signal.Create<Paint>(RedToBlue);
            scene.Mount(() =>
                Column(
                    Box().Width(10).Height(10).Background(same).Transition(NodeProperties.Background, TimeSpan.FromHours(1)),
                    Box().Width(10).Height(10).Background(other).Transition(NodeProperties.Background, TimeSpan.FromHours(1))
                )
            );

            same.Set(GradientBrush.Linear(0, [new(0, Red), new(0.3f, Gray), new(1, Blue)]));
            other.Set(GradientBrush.Radial(new Vector2(0.5f), 1, [new(0, Red), new(1, Blue)]));
            for (int i = 0; i < 20; i++)
            {
                scene.Frame(16);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Frame(16));
            Assert.Equal(2, scene.Tree.MainWindow.Animations.Count);
        });

    // The gradients drawn some milliseconds into a linear move of 100 ms between two backgrounds.
    private static List<GradientLayer> At(Paint? from, Paint? to, int milliseconds)
    {
        NodeTransitions transitions = Transitions(Curve.Linear);
        _ = Background(transitions, from, 0);
        _ = Background(transitions, to, 0);
        return Layers(Background(transitions, to, milliseconds));
    }

    private static NodeTransitions Transitions(Curve curve)
    {
        var tree = new UiTree();
        var transitions = new NodeTransitions(tree, tree.CreateNode(new LayoutStyle()));
        transitions.Set(NodeTransitions.Kind.Background, TimeSpan.FromMilliseconds(100), curve);
        return transitions;
    }

    // Gives a background at a time and returns the one to draw.
    private static Paint? Background(NodeTransitions transitions, Paint? background, int milliseconds)
    {
        Paint? border = null;
        Color? text = null;
        float opacity = 1;
        Matrix3x2? transform = null;
        CornerRadii radii = default;
        BoxShadow? shadow = null;
        transitions.Apply(
            TimeSpan.FromMilliseconds(milliseconds),
            ref background,
            ref border,
            ref text,
            ref opacity,
            ref transform,
            ref radii,
            ref shadow
        );
        return background;
    }

    private static List<GradientLayer> Layers(Paint? paint)
    {
        GradientMix? mix = paint?.Gradient?.Mix;
        Assert.NotNull(mix);
        var layers = new List<GradientLayer>();
        foreach (GradientLayer? layer in mix.Layers)
        {
            if (layer is { Weight: > 0 })
            {
                layers.Add(layer);
            }
        }

        return layers;
    }

    private static void AssertRows(GradientLayer layer, params (float Offset, Vector4 Color)[] expected)
    {
        Assert.Equal(expected.Length, layer.Rows.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Offset, layer.Rows[i].Offset, 0.0001f);
            Assert.True(
                Vector4.Distance(expected[i].Color, layer.Rows[i].Color) < 0.0001f,
                $"Stop {i}: {layer.Rows[i].Color}, not {expected[i].Color}."
            );
        }
    }
}
