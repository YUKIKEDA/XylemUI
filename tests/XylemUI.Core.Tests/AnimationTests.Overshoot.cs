using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Tests;

// Transitions along a curve that goes past 0 to 1 and back (Issue #1838, design §2.14, "動かせるプロパティ").
public sealed partial class AnimationTests
{
    // Goes back below 0 at first and past 1 at the end.
    private static readonly Curve Overshooting = Curve.CubicBezier(0.5f, -1, 0.5f, 2);

    /// <summary>
    /// A color's channels stop at 0 and 255 along a curve that goes past its ends; they do not wrap around to the other end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transition of the background, 100 ms, along a curve that goes below 0 and past 1, from black to white.
    ///
    /// Steps:
    /// - Read the background each millisecond of the move.
    ///
    /// Expected:
    /// - Where the curve is below 0 it is black, where the curve is past 1 it is white, and between them each channel is the
    ///   curve's share of 255. The move has frames of all three.
    /// </remarks>
    [Fact]
    public void Transition_OfAColorAlongACurveThatOvershoots_StopsAtTheEndsOfItsChannels() =>
        ui.Invoke(() =>
        {
            NodeTransitions transitions = Overshoot(NodeTransitions.Kind.Background);
            _ = Draw(transitions, 0, background: Color.FromRgb(0x000000));
            _ = Draw(transitions, 0, background: Color.FromRgb(0xFFFFFF));
            (int below, int past, int between) = (0, 0, 0);
            for (int at = 1; at < 100; at++)
            {
                float t = Overshooting.Transform(at / 100f);
                byte level = (byte)MathF.Round(255 * Math.Clamp(t, 0, 1));
                Assert.Equal(new Paint(new Color(level, level, level)), Draw(transitions, at, background: Color.FromRgb(0xFFFFFF)).Background);
                (below, past, between) = (below + (t < 0 ? 1 : 0), past + (t > 1 ? 1 : 0), between + (t is >= 0 and <= 1 ? 1 : 0));
            }

            Assert.True(below > 0 && past > 0 && between > 0);
        });

    /// <summary>
    /// A node that fades out, or in, along a curve that goes past its ends is drawn: its opacity stops at 0 and 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 10 x 10 red box whose opacity is a signal, with a transition of 100 ms along a curve that goes below 0 and past 1.
    ///
    /// Steps:
    /// - Set the opacity to 0 and draw 12 frames 10 ms apart; set it to 1 and draw 12 more.
    ///
    /// Expected:
    /// - No frame throws. The box is not drawn after the first 12, and is drawn after the others.
    /// </remarks>
    [Fact]
    public void Transition_OfTheOpacityAlongACurveThatOvershoots_IsDrawn() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var opacity = Signal.Create(1f);
            scene.Mount(() =>
                Box()
                    .Width(10)
                    .Height(10)
                    .Background(new Paint(Red))
                    .Bind(NodeProperties.Opacity, opacity)
                    .Transition(NodeProperties.Opacity, TimeSpan.FromMilliseconds(100), Overshooting)
            );
            foreach (float target in (ReadOnlySpan<float>)[0, 1])
            {
                opacity.Set(target);
                for (int i = 0; i < 12; i++)
                {
                    scene.Frame(i == 0 ? 0 : 10);
                }

                Assert.Equal(target == 0 ? [] : [Red], scene.Fills());
            }
        });

    /// <summary>
    /// A <c>Show</c>'s part that fades in and out along a curve that goes past its ends is drawn: its opacity stops at 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>Show</c> of a 10 x 10 red box, hidden, whose fade takes 100 ms along a curve that goes below 0 and past 1.
    ///
    /// Steps:
    /// - Show it and draw 12 frames 10 ms apart; hide it and draw 12 more.
    ///
    /// Expected:
    /// - No frame throws. The box is drawn after the first 12, and is not after the others.
    /// </remarks>
    [Fact]
    public void Show_FadedAlongACurveThatOvershoots_IsDrawn() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(false);
            ShowMotion motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Overshooting);
            scene.Mount(() => Column(Show(shown, () => Box().Width(10).Height(10).Background(new Paint(Red)), motion: motion)));
            foreach (bool show in (ReadOnlySpan<bool>)[true, false])
            {
                shown.Set(show);
                for (int i = 0; i < 12; i++)
                {
                    scene.Frame(i == 0 ? 0 : 10);
                }

                Assert.Equal(show ? [Red] : [], scene.Fills());
            }
        });

    /// <summary>
    /// Corner radii and a shadow's blur, which have no value below 0, stop at 0 along a curve that goes past its ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Transitions of the radii and the shadow, 100 ms, along a curve that goes below 0 and past 1: radii from 8 to 0, and an
    ///   outer shadow with a blur from 8 to 0.
    ///
    /// Steps:
    /// - Read both each millisecond of the move.
    ///
    /// Expected:
    /// - Neither is below 0. Before the middle of the move both go past 8, as the curve does.
    /// </remarks>
    [Fact]
    public void Transition_OfRadiiAndBlurAlongACurveThatOvershoots_StopsAtZero() =>
        ui.Invoke(() =>
        {
            NodeTransitions transitions = Overshoot(NodeTransitions.Kind.CornerRadius, NodeTransitions.Kind.Shadow);
            var shadow = new BoxShadow(Gray, new Vector2(0, 2), 8);
            _ = Draw(transitions, 0, radii: new CornerRadii(8), shadow: shadow);
            _ = Draw(transitions, 0, shadow: shadow with { BlurRadius = 0 });
            (float least, float most) = (float.PositiveInfinity, 0);
            for (int at = 1; at < 100; at++)
            {
                (_, CornerRadii radii, BoxShadow? drawn) = Draw(transitions, at, shadow: shadow with { BlurRadius = 0 });
                float blur = Assert.NotNull(drawn).BlurRadius;
                Assert.Equal(blur, radii.TopLeft, 0.001f);
                (least, most) = (MathF.Min(least, MathF.Min(blur, radii.TopLeft)), MathF.Max(most, blur));
            }

            Assert.Equal(0, least);
            Assert.True(most > 8);
        });

    private static NodeTransitions Overshoot(params ReadOnlySpan<NodeTransitions.Kind> kinds)
    {
        var tree = new UiTree();
        var transitions = new NodeTransitions(tree, tree.CreateNode(new LayoutStyle()));
        foreach (NodeTransitions.Kind kind in kinds)
        {
            transitions.Set(kind, TimeSpan.FromMilliseconds(100), Overshooting);
        }

        return transitions;
    }

    // Gives the targets at a time and returns the values to draw.
    private static (Paint? Background, CornerRadii Radii, BoxShadow? Shadow) Draw(
        NodeTransitions transitions,
        int milliseconds,
        Color? background = null,
        CornerRadii radii = default,
        BoxShadow? shadow = null
    )
    {
        Paint? fill = background is { } color ? new Paint(color) : default(Paint?);
        Paint? border = null;
        Color? text = null;
        float opacity = 1;
        Matrix3x2? transform = null;
        transitions.Apply(TimeSpan.FromMilliseconds(milliseconds), ref fill, ref border, ref text, ref opacity, ref transform, ref radii, ref shadow);
        return (fill, radii, shadow);
    }
}
