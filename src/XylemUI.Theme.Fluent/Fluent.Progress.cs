using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent progress bar, progress ring, and meter (row B6, design §13.1, "The status and notification group", "Theme"): Fluent
// v9's react-progress and react-spinner at 1f59fc2, with WinUI's paused and error states (microsoft-ui-xaml 3f2cbed9).
public static partial class Fluent
{
    // Fluent v9's ZERO_THRESHOLD: a value at or below it is set at once, so that a reset to 0 does not slide back
    // (useProgressBarStyles.styles.ts lines 13 to 15), and the width's transition above it (lines 61 to 65).
    private const double ProgressZeroThreshold = 0.01;
    private static readonly TimeSpan ProgressWidthTransition = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Makes a progress bar (<see cref="Primitive.Progress"/>) drawn as Fluent v9's ProgressBar (design §13.1, "Theme"): a rounded
    /// track of colorNeutralBackground6 as wide as its parent, 2 high (4 when large), and a bar of colorCompoundBrandBackground that
    /// takes the value's share, its width moving over 300 ms along CSS's ease when the value is above 0.01. While indeterminate, a
    /// third of the track slides across it in 3 seconds under a gradient that fades its ends into the track; while the OS asks for
    /// less motion, the whole track shows the bar at the opacity of Fluent v9's pulse at the stopped phase. A paused progress takes
    /// colorPaletteDarkOrangeBackground3 and one in error colorPaletteRedBackground3 (Fluent v9's warning and error), and an
    /// indeterminate one stops and fills the track in that color, as WinUI's IndeterminatePaused and IndeterminateError states do.
    /// In high contrast the track is CanvasText and the bar Highlight in every state.
    /// </summary>
    /// <param name="value">The value from 0 to 1; <see langword="null"/> for indeterminate.</param>
    /// <param name="options">The state and the value text; its look is the theme's. The defaults when <see langword="null"/>.</param>
    /// <param name="thickness">How thick the bar is.</param>
    /// <returns>The progress bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or no tables of a locale are provided.</exception>
    [UiThreadOnly]
    public static Element ProgressBar(
        IReadOnlySignal<double?> value,
        ProgressOptions? options = null,
        ProgressBarThickness thickness = ProgressBarThickness.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive
            .Progress(value, (options ?? new ProgressOptions()) with { Indicator = view => ProgressBarLook(theme, view, thickness) })
            .WidthFraction(1);
    }

    /// <summary>
    /// Makes a progress ring (<see cref="Primitive.Progress"/>) drawn as Fluent v9's Spinner (design §13.1, "Theme"): a ring of the
    /// size's width and stroke whose track is colorBrandStroke2Contrast. While indeterminate, an arc of colorBrandStroke1 turns once
    /// in 1.5 seconds and grows from 30° to 255° and back along curveEasyEase (useSpinnerStyles.styles.ts lines 39 to 121); while the
    /// OS asks for less motion, a still tail that fades in from 120° to 360° shows at the stopped turn. With a value, the arc runs
    /// clockwise from the top for the value's share, as WinUI's determinate ProgressRing does. A paused or failed ring takes the
    /// progress bar's colors, and an indeterminate one stops as a whole ring in them. In high contrast the track is HighlightText and
    /// the arc Highlight.
    /// </summary>
    /// <param name="value">The value from 0 to 1; <see langword="null"/> for indeterminate.</param>
    /// <param name="options">The state and the value text; its look is the theme's. The defaults when <see langword="null"/>.</param>
    /// <param name="size">The size.</param>
    /// <returns>The progress ring.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not one of the sizes.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or no tables of a locale are provided.</exception>
    [UiThreadOnly]
    public static Element ProgressRing(
        IReadOnlySignal<double?> value,
        ProgressOptions? options = null,
        ProgressRingSize size = ProgressRingSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        if (size > ProgressRingSize.Huge)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "A progress ring's size is one of ProgressRingSize's.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.Progress(
            value,
            (options ?? new ProgressOptions()) with
            {
                Indicator = view => new ProgressRingDress(theme, view, size).Element,
            }
        );
    }

    /// <summary>
    /// Makes a meter (<see cref="Primitive.Meter"/>) drawn as a Fluent progress bar (<see cref="ProgressBar"/>): the track and a bar
    /// that takes the value's place in the range, with no motion, in colorCompoundBrandBackground while the value is in the optimum
    /// region, colorPaletteDarkOrangeBackground3 in the suboptimal one, and colorPaletteRedBackground3 in the poor one (Fluent v9's
    /// brand, warning, and error). In high contrast the track is CanvasText and the bar Highlight.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The range, the regions, and the value text; its look is the theme's. The defaults when
    /// <see langword="null"/>.</param>
    /// <param name="thickness">How thick the bar is.</param>
    /// <returns>The meter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options' maximum is not above their minimum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or no tables of a locale are provided.</exception>
    [UiThreadOnly]
    public static Element Meter(
        IReadOnlySignal<double> value,
        MeterOptions? options = null,
        ProgressBarThickness thickness = ProgressBarThickness.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive
            .Meter(value, (options ?? new MeterOptions()) with { Indicator = view => new MeterDress(theme, view, thickness).Element })
            .WidthFraction(1);
    }

    /// <summary>
    /// Makes the look of a Fluent progress bar for a progress's view, as <see cref="ProgressBar"/> draws it: what the Fluent dialog
    /// presenter gives the progress dialog's bar (<see cref="DialogPresenter.Progress"/>).
    /// </summary>
    /// <param name="theme">The theme the bar follows.</param>
    /// <param name="view">What the progress shows.</param>
    /// <param name="thickness">How thick the bar is.</param>
    /// <returns>The bar, as wide as its parent.</returns>
    internal static Element ProgressBarLook(IReadOnlySignal<FluentTheme> theme, ProgressView view, ProgressBarThickness thickness) =>
        new ProgressBarDress(theme, view, thickness).Element;

    private static float BarHeight(ProgressBarThickness thickness) => thickness == ProgressBarThickness.Large ? 4 : 2;

    // The progress bar's look: an effect writes what the next draw reads and swaps the element's draw function between two made
    // once, so that the bar is drawn again with no layout and no allocation (a signal read inside a draw function is not followed).
    private sealed class ProgressBarDress
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private readonly Animation _width = Animation.Create(ProgressWidthTransition, Curve.Ease);
        private ProgressLooks _looks = null!;
        private double? _value;
        private float _fraction;
        private double _phase;
        private ProgressState _state;
        private bool _reduced;
        private bool _flip;

        public ProgressBarDress(IReadOnlySignal<FluentTheme> theme, ProgressView view, ProgressBarThickness thickness)
        {
            (_one, _other) = (Paint, PaintAgain);
            Element bar = Elements.Box().Height(BarHeight(thickness)).PixelThickness(LineAxis.Height).WidthFraction(1).Draw(_one);
            Element = bar;
            bool determinate = false;
            _ = Effect.Create(() =>
            {
                // The width moves only from a value to a value above the threshold; from indeterminate or to about 0 it is set.
                if (view.Value.Get() is { } given)
                {
                    float target = (float)given;
                    if (determinate && given > ProgressZeroThreshold)
                    {
                        _width.AnimateTo(target);
                    }
                    else
                    {
                        _width.Set(target);
                    }

                    determinate = true;
                }
                else
                {
                    determinate = false;
                }
            });
            _ = Effect.Create(() =>
            {
                _looks = ProgressLooks.Of(theme.Get());
                (_value, _fraction, _phase) = (view.Value.Get(), _width.Value.Get(), view.Phase.Get());
                (_state, _reduced) = (view.State.Get(), view.ReduceMotion.Get());
                _flip = !_flip;
                _ = bar.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            ProgressLooks looks = _looks;
            var radii = new CornerRadii(Math.Min(looks.Radius, box.Height / 2));
            context.FillRect(box.X, box.Y, box.Width, box.Height, looks.Track, radii);
            Color color = looks.ColorOf(_state);
            if (_value is not null)
            {
                float width = box.Width * Math.Clamp(_fraction, 0, 1);
                if (width > 0)
                {
                    context.FillRect(box.X, box.Y, width, box.Height, color, radii);
                }

                return;
            }

            // WinUI stops an indeterminate bar that is paused or in error and fills the track in the state's color (ProgressBar.xaml
            // lines 113 to 149).
            if (_state != ProgressState.Normal)
            {
                context.FillRect(box.X, box.Y, box.Width, box.Height, color, radii);
                return;
            }

            using DrawingScope clip = context.PushClip(box.X, box.Y, box.Width, box.Height, radii);
            if (_reduced)
            {
                // Fluent v9's reduced motion: the bar takes the whole track and its opacity goes 0.2, 1, 0.2 over the round
                // (useProgressBarStyles.styles.ts lines 75 to 78; progressBarMotions.ts lines 18 to 21), here at the stopped phase.
                float t = (float)_phase;
                float alpha = t < 0.5f ? 0.2f + (1.6f * t) : 1 - (1.6f * (t - 0.5f));
                using DrawingScope fade = context.PushOpacity(alpha);
                Slide(context, box.X, box.Y, box.Width, box.Height, color, looks, radii);
                return;
            }

            // A third of the track (maxWidth 33%) moves from one bar-width off the left to the right end in the round, linearly
            // (progressBarMotions.ts lines 9 to 16).
            float slide = box.Width * 0.33f;
            float x = box.X + (slide * (-1 + (4 * (float)_phase)));
            Slide(context, x, box.Y, slide, box.Height, color, looks, radii);
        }

        // The indeterminate bar: the brand's color under the gradient of colorNeutralBackground6, transparent at its middle
        // (useProgressBarStyles.styles.ts lines 66 to 74).
        private static void Slide(
            DrawingContext context,
            float x,
            float y,
            float width,
            float height,
            Color color,
            ProgressLooks looks,
            in CornerRadii radii
        )
        {
            context.FillRect(x, y, width, height, color, radii);
            context.FillRect(x, y, width, height, looks.Fade, radii);
        }
    }

    // The progress ring's look, drawn again as the bar is.
    private sealed class ProgressRingDress
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private readonly float _stroke;
        private ProgressLooks _looks = null!;
        private double? _value;
        private double _phase;
        private ProgressState _state;
        private bool _reduced;
        private bool _flip;

        public ProgressRingDress(IReadOnlySignal<FluentTheme> theme, ProgressView view, ProgressRingSize size)
        {
            (_one, _other) = (Paint, PaintAgain);
            float width = 16 + (4 * (int)size);
            _stroke = size switch
            {
                <= ProgressRingSize.Small => 2,
                ProgressRingSize.Huge => 4,
                _ => 3,
            };
            Element ring = Elements.Box().Width(width).Height(width).Draw(_one);
            Element = ring;
            _ = Effect.Create(() =>
            {
                _looks = ProgressLooks.Of(theme.Get());
                (_value, _phase, _state, _reduced) = (view.Value.Get(), view.Phase.Get(), view.State.Get(), view.ReduceMotion.Get());
                _flip = !_flip;
                _ = ring.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            ProgressLooks looks = _looks;
            float cx = box.X + (box.Width / 2);
            float cy = box.Y + (box.Height / 2);
            float radius = (Math.Min(box.Width, box.Height) - _stroke) / 2;
            context.DrawArc(cx, cy, radius, 0, 360, new Stroke(looks.RingTrack, _stroke));
            Color color = _state == ProgressState.Normal ? looks.RingArc : looks.ColorOf(_state);
            if (_value is { } value)
            {
                if (value > 0)
                {
                    context.DrawArc(cx, cy, radius, 0, 360 * (float)value, new Stroke(color, _stroke));
                }

                return;
            }

            if (_state != ProgressState.Normal)
            {
                context.DrawArc(cx, cy, radius, 0, 360, new Stroke(color, _stroke));
                return;
            }

            // The spinner turns once in 1.5 seconds, twice a round of the phase (useSpinnerStyles.styles.ts line 58).
            float turn = (float)((_phase * 2) % 1);
            float spin = 360 * turn;
            if (_reduced)
            {
                // The still tail of reduced motion, at the stopped turn (lines 114 to 120).
                using DrawingScope turned = context.PushTransform(Matrix3x2.CreateRotation(spin * MathF.PI / 180, new Vector2(cx, cy)));
                context.DrawArc(cx, cy, radius, 0, 360, new Stroke(looks.StillTail, _stroke));
                return;
            }

            // The tail turns from -135° to 0° and on to 225° along curveEasyEase, each half on its own (lines 92 to 99), and its two
            // arcs of 135° turn out from behind the mask of 105° by 105° and 225° and back (lines 80 to 113): the arc shows from 105°
            // to 135° past the larger turn, 30° at the ends of the turn and 255° at its middle.
            bool first = turn < 0.5f;
            float eased = FluentMotion.CurveEasyEase.Transform(first ? turn * 2 : (turn - 0.5f) * 2);
            float tail = first ? -135 + (135 * eased) : 225 * eased;
            float open = first ? eased : 1 - eased;
            context.DrawArc(cx, cy, radius, spin + tail + 105, 30 + (225 * open), new Stroke(color, _stroke));
        }
    }

    // The meter's look: the bar's track and a bar at the value's place in the region's color, drawn again as the bar is.
    private sealed class MeterDress
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private ProgressLooks _looks = null!;
        private double _fraction;
        private MeterRegion _region;
        private bool _flip;

        public MeterDress(IReadOnlySignal<FluentTheme> theme, MeterView view, ProgressBarThickness thickness)
        {
            (_one, _other) = (Paint, PaintAgain);
            Element bar = Elements.Box().Height(BarHeight(thickness)).PixelThickness(LineAxis.Height).WidthFraction(1).Draw(_one);
            Element = bar;
            _ = Effect.Create(() =>
            {
                _looks = ProgressLooks.Of(theme.Get());
                (_fraction, _region) = (view.Fraction.Get(), view.Region.Get());
                _flip = !_flip;
                _ = bar.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            ProgressLooks looks = _looks;
            var radii = new CornerRadii(Math.Min(looks.Radius, box.Height / 2));
            context.FillRect(box.X, box.Y, box.Width, box.Height, looks.Track, radii);
            float width = box.Width * (float)_fraction;
            if (width > 0)
            {
                Color color = _region switch
                {
                    MeterRegion.Suboptimal => looks.Paused,
                    MeterRegion.Poor => looks.Error,
                    _ => looks.Bar,
                };
                context.FillRect(box.X, box.Y, width, box.Height, color, radii);
            }
        }
    }

    // The colors of the progress parts for a theme, made once for each theme so that a look's effect allocates nothing when the
    // theme or the value changes (as the switch's looks are). The bar (useProgressBarStyles.styles.ts lines 25 to 93): the track
    // colorNeutralBackground6, the bar colorCompoundBrandBackground, warning colorPaletteDarkOrangeBackground3, and error
    // colorPaletteRedBackground3, the corners borderRadiusMedium; in high contrast (forced colors) the track CanvasText and the bar
    // Highlight. The ring (useSpinnerStyles.styles.ts lines 50 to 56): the track colorBrandStroke2Contrast and the arc
    // colorBrandStroke1; in high contrast HighlightText and Highlight. Highlight is colorBrandBackgroundHover and HighlightText
    // colorNeutralForeground1Hover there (ButtonLooks.HighContrast).
    private sealed class ProgressLooks
    {
        private static readonly ConditionalWeakTable<FluentTheme, ProgressLooks> Made = new();

        private ProgressLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            bool highContrast = theme.Variant == ThemeVariant.HighContrast;
            Radius = theme.Radii.BorderRadiusMedium;
            Track = highContrast ? c.ColorNeutralForeground1 : c.ColorNeutralBackground6;
            Bar = highContrast ? c.ColorBrandBackgroundHover : c.ColorCompoundBrandBackground;
            Paused = highContrast ? Bar : c.ColorPaletteDarkOrangeBackground3;
            Error = highContrast ? Bar : c.ColorPaletteRedBackground3;
            Color edge = highContrast ? Bar : c.ColorNeutralBackground6;
            Fade = GradientBrush.Linear(
                90,
                [new GradientStop(0, edge), new GradientStop(0.5f, c.ColorTransparentBackground), new GradientStop(1, edge)]
            );
            RingTrack = highContrast ? c.ColorNeutralForeground1Hover : c.ColorBrandStroke2Contrast;
            RingArc = highContrast ? c.ColorBrandBackgroundHover : c.ColorBrandStroke1;
            StillTail = GradientBrush.Conic(
                new Vector2(0.5f),
                0,
                [new GradientStop(0, default), new GradientStop(120f / 360, default), new GradientStop(1, RingArc)]
            );
        }

        public float Radius { get; }

        public Color Track { get; }

        public Color Bar { get; }

        public Color Paused { get; }

        public Color Error { get; }

        public Paint Fade { get; }

        public Color RingTrack { get; }

        public Color RingArc { get; }

        public Paint StillTail { get; }

        public static ProgressLooks Of(FluentTheme theme)
        {
            if (!Made.TryGetValue(theme, out ProgressLooks? looks))
            {
                looks = new ProgressLooks(theme);
                Made.AddOrUpdate(theme, looks);
            }

            return looks;
        }

        public Color ColorOf(ProgressState state) =>
            state switch
            {
                ProgressState.Paused => Paused,
                ProgressState.Error => Error,
                _ => Bar,
            };
    }
}
