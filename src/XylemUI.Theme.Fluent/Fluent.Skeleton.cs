using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent skeleton (row B6, design §13.1, "The status and notification group", "Theme"): a theme-only part, Fluent v9's Skeleton
// and SkeletonItem at 1f59fc2 (react-skeleton).
public static partial class Fluent
{
    private static readonly TimeSpan SkeletonWaveRound = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SkeletonPulseRound = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Makes a skeleton (design §13.1, "Theme"): its items in a column, which assistive technology reads as a busy progress bar with no
    /// value, an indeterminate one, as Fluent v9's Skeleton gives its root <c>role="progressbar"</c> and <c>aria-busy</c>
    /// (useSkeleton.ts lines 48 to 56; the owner's decision of question 12, 2026-12-21).
    /// </summary>
    /// <param name="items">The items, made with <see cref="SkeletonItem"/> or laid out in rows of them.</param>
    /// <returns>The skeleton.</returns>
    /// <exception cref="ArgumentException">An item is no node, is of another tree, or has a parent.</exception>
    [UiThreadOnly]
    public static Element Skeleton(params ReadOnlySpan<Element> items) =>
        Elements.Column(items).Accessible(new AccessibilityInfo { Role = SemanticsRole.ProgressBar, States = SemanticsStates.Busy });

    /// <summary>
    /// Makes a skeleton item drawn as Fluent v9's SkeletonItem (design §13.1, "Theme"; useSkeletonItemStyles.styles.ts lines 12 to
    /// 184): a placeholder of the shape and the size in the appearance's fill, which moves as the animation says while the OS does not
    /// ask for less motion. The items of a window that move alike share one clock, so that the items of a skeleton shimmer together
    /// (the owner's decision of question 12, 2026-12-21); it stops under reduced motion and when the last of them goes. In high
    /// contrast every stencil color is CanvasText. It is a look alone, out of the accessibility tree.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="size">The height of a rectangle, or the side of a square or a circle; above 0.</param>
    /// <param name="animation">How the item moves.</param>
    /// <param name="appearance">The fill.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not above 0, or another argument is not a value of
    /// its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SkeletonItem(
        SkeletonShape shape = SkeletonShape.Rectangle,
        float size = 16,
        SkeletonAnimation animation = SkeletonAnimation.Wave,
        SkeletonAppearance appearance = SkeletonAppearance.Opaque
    )
    {
        if (!(size > 0) || float.IsInfinity(size))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "A skeleton item's size is above 0.");
        }

        if (shape > SkeletonShape.Circle || animation > SkeletonAnimation.Pulse || appearance > SkeletonAppearance.Translucent)
        {
            throw new ArgumentOutOfRangeException(nameof(shape), "A skeleton item's shape, animation, and appearance are values of their enums.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return new SkeletonDress(theme, shape, size, animation, appearance).Element;
    }

    // The skeleton item's look, drawn again as the progress bar is: an effect writes the phase the next draw reads and swaps the draw
    // function between two made once.
    private sealed class SkeletonDress
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private readonly SkeletonShape _shape;
        private readonly SkeletonAnimation _animation;
        private readonly bool _translucent;
        private readonly MotionLoop _motion;
        private SkeletonLooks _looks = null!;
        private double _phase;
        private bool _reduced;
        private bool _flip;

        public SkeletonDress(
            IReadOnlySignal<FluentTheme> theme,
            SkeletonShape shape,
            float size,
            SkeletonAnimation animation,
            SkeletonAppearance appearance
        )
        {
            (_one, _other) = (Paint, PaintAgain);
            (_shape, _animation, _translucent) = (shape, animation, appearance == SkeletonAppearance.Translucent);
            Element item = Elements.Box().Height(size).Draw(_one).Accessible(new AccessibilityInfo { Excluded = true });
            _ = shape == SkeletonShape.Rectangle ? item.WidthFraction(1) : item.Width(size).FlexShrink(0);
            Element = item;
            MotionLoop motion = MotionLoop.Share(animation == SkeletonAnimation.Wave ? SkeletonWaveRound : SkeletonPulseRound);
            _motion = motion;
            _ = Effect.Create(() =>
            {
                _looks = SkeletonLooks.Of(theme.Get());
                (_phase, _reduced) = (motion.Phase.Get(), motion.Reduced.Get());
                _flip = !_flip;
                _ = item.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            // The shared motion goes on after a frame that draws one of its items; a hidden item is not drawn (MotionLoop).
            _motion.NoteDrawn();
            SkeletonLooks looks = _looks;
            var radii = new CornerRadii(
                _shape switch
                {
                    SkeletonShape.Circle => Math.Min(box.Width, box.Height) / 2,
                    SkeletonShape.Rectangle => Math.Min(4, Math.Min(box.Width, box.Height) / 2),
                    _ => 0,
                }
            );
            Color fill = _translucent ? looks.Stencil1Alpha : looks.Stencil1;
            if (_animation == SkeletonAnimation.Pulse)
            {
                // The pulse has no fill of its own and fades its "::after" of the fill 1, 0.4, 1, each half along ease-in-out (lines 18
                // to 28, 69 to 74, 87 to 93); it ends at 1 under reduced motion.
                float t = (float)_phase;
                float eased = Curve.EaseInOut.Transform(t < 0.5f ? t * 2 : (t - 0.5f) * 2);
                float alpha =
                    _reduced ? 1
                    : t < 0.5f ? 1 - (0.6f * eased)
                    : 0.4f + (0.6f * eased);
                using DrawingScope fade = context.PushOpacity(alpha);
                context.FillRect(box.X, box.Y, box.Width, box.Height, fill, radii);
                return;
            }

            context.FillRect(box.X, box.Y, box.Width, box.Height, fill, radii);
            if (_reduced)
            {
                // The shimmer's single run of 0.01 ms ends past the right end (lines 46 to 49).
                return;
            }

            // The shimmer, as wide as the item, moves from one width off the left to one width off the right along ease-in-out
            // (lines 12 to 16, 38 to 67, 80 to 85), clipped to the item.
            using DrawingScope clip = context.PushClip(box.X, box.Y, box.Width, box.Height, radii);
            float x = box.X + (box.Width * (-1 + (2 * Curve.EaseInOut.Transform((float)_phase))));
            context.FillRect(x, box.Y, box.Width, box.Height, _translucent ? looks.TranslucentWave : looks.OpaqueWave, default);
        }
    }

    // The stencil colors and the shimmers of a theme, made once for each theme (as the progress parts' looks are). In high contrast
    // the theme's stencil colors are CanvasText (FluentTokens), as Fluent v9's forced colors make the shimmer WindowText (line 64).
    private sealed class SkeletonLooks
    {
        private static readonly ConditionalWeakTable<FluentTheme, SkeletonLooks> Made = new();

        private SkeletonLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            Stencil1 = c.ColorNeutralStencil1;
            Stencil1Alpha = c.ColorNeutralStencil1Alpha;
            OpaqueWave = GradientBrush.Linear(
                90,
                [
                    new GradientStop(0, c.ColorNeutralStencil1),
                    new GradientStop(0.5f, c.ColorNeutralStencil2),
                    new GradientStop(1, c.ColorNeutralStencil1),
                ]
            );
            TranslucentWave = GradientBrush.Linear(
                90,
                [
                    new GradientStop(0, c.ColorTransparentBackground),
                    new GradientStop(0.5f, c.ColorNeutralStencil1Alpha),
                    new GradientStop(1, c.ColorTransparentBackground),
                ]
            );
        }

        public Color Stencil1 { get; }

        public Color Stencil1Alpha { get; }

        public Paint OpaqueWave { get; }

        public Paint TranslucentWave { get; }

        public static SkeletonLooks Of(FluentTheme theme)
        {
            if (!Made.TryGetValue(theme, out SkeletonLooks? looks))
            {
                looks = new SkeletonLooks(theme);
                Made.AddOrUpdate(theme, looks);
            }

            return looks;
        }
    }
}
