using System.Numerics;

namespace XylemUI;

/// <summary>
/// The paint values of one node that follow their changes over a duration (design §2.14, "Transitions"): each value the node draws
/// with, its look's or its pseudo-state's, moves from the one on the screen to the new one along a curve, with the duration started
/// again when the target changes. The frame resolves the values and hands them here when it draws the node.
/// </summary>
/// <param name="tree">The node's tree.</param>
/// <param name="node">The node.</param>
internal sealed class NodeTransitions(UiTree tree, NodeHandle node) : Ticking
{
    private static readonly Func<Color?, Color?, float, Color?> LerpForeground = static (a, b, t) =>
        a is { } from && b is { } to ? Lerp(from, to, t) : (t < 0.5f ? a : b);

    // A curve that overshoots (its value above 1 or below 0) carries a value past its ends; each stays in its range: the opacity in 0
    // to 1, a color's channels in 0 to 255 (Flutter 3.47.8's Color.lerp clamps each, engine/src/flutter/lib/ui/painting.dart lines 449
    // to 455), and the corner radii and a shadow's blur at 0 or more.
    private static readonly Func<float, float, float, float> LerpOpacity = static (a, b, t) => Math.Clamp(a + ((b - a) * t), 0, 1);

    private static readonly Func<Matrix3x2?, Matrix3x2?, float, Matrix3x2?> LerpTransform = static (a, b, t) =>
        Matrix3x2.Lerp(a ?? Matrix3x2.Identity, b ?? Matrix3x2.Identity, t);

    private static readonly Func<CornerRadii, CornerRadii, float, CornerRadii> LerpRadii = static (a, b, t) =>
        new(
            MathF.Max(0, a.TopLeft + ((b.TopLeft - a.TopLeft) * t)),
            MathF.Max(0, a.TopRight + ((b.TopRight - a.TopRight) * t)),
            MathF.Max(0, a.BottomRight + ((b.BottomRight - a.BottomRight) * t)),
            MathF.Max(0, a.BottomLeft + ((b.BottomLeft - a.BottomLeft) * t))
        );

    private static readonly Func<BoxShadow?, BoxShadow?, float, BoxShadow?> LerpShadow = static (a, b, t) => Lerp(a, b, t);

    private TransitionSlot<Paint?> _background;
    private TransitionSlot<Paint?> _borderPaint;
    private TransitionSlot<Color?> _foreground;
    private TransitionSlot<float> _opacity;
    private TransitionSlot<Matrix3x2?> _transform;
    private TransitionSlot<CornerRadii> _radii;
    private TransitionSlot<BoxShadow?> _shadow;
    private TextShadowTransition? _textShadows;
    private GradientMix? _backgroundMix;
    private GradientMix? _borderMix;
    private bool _drawn;

    /// <summary>
    /// Gets the transform the last frame drew, on its way to the node's own while it moves; the tests read it.
    /// </summary>
    internal Matrix3x2? ShownTransform => _transform.Shown;

    /// <summary>
    /// Gets the opacity the last frame drew, on its way to the node's own while it moves.
    /// </summary>
    internal float ShownOpacity => _opacity.Shown;

    /// <summary>
    /// Gets the color of the text the last frame drew, on its way to the node's own while it moves; null for the color around the node.
    /// </summary>
    internal Color? ShownForeground => _foreground.Shown;

    /// <summary>
    /// Gets the corner radii the last frame drew the box with, on their way to the node's own while they move.
    /// </summary>
    internal CornerRadii ShownRadii => _radii.Shown;

    /// <summary>
    /// Gets the duration the opacity follows its changes over; 0 for none.
    /// </summary>
    internal TimeSpan OpacityDuration => _opacity.Duration;

    /// <summary>
    /// Gets the duration the transform follows its changes over; 0 for none.
    /// </summary>
    internal TimeSpan TransformDuration => _transform.Duration;

    /// <summary>
    /// The paint values a transition can move.
    /// </summary>
    internal enum Kind
    {
        /// <summary>The background.</summary>
        Background,

        /// <summary>The border's paint.</summary>
        BorderPaint,

        /// <summary>The color of the text.</summary>
        Foreground,

        /// <summary>The opacity.</summary>
        Opacity,

        /// <summary>The transform.</summary>
        Transform,

        /// <summary>The corner radii.</summary>
        CornerRadius,

        /// <summary>The shadow.</summary>
        Shadow,

        /// <summary>The shadows of the text.</summary>
        TextShadows,
    }

    /// <summary>
    /// Makes a value follow its changes over a duration along a curve.
    /// </summary>
    /// <param name="kind">The value.</param>
    /// <param name="duration">The duration; 0 for none.</param>
    /// <param name="curve">The curve.</param>
    internal void Set(Kind kind, TimeSpan duration, Curve curve)
    {
        switch (kind)
        {
            case Kind.Background:
                _background.Configure(duration, curve);
                break;
            case Kind.BorderPaint:
                _borderPaint.Configure(duration, curve);
                break;
            case Kind.Foreground:
                _foreground.Configure(duration, curve);
                break;
            case Kind.Opacity:
                _opacity.Configure(duration, curve);
                break;
            case Kind.Transform:
                _transform.Configure(duration, curve);
                break;
            case Kind.CornerRadius:
                _radii.Configure(duration, curve);
                break;
            case Kind.Shadow:
                _shadow.Configure(duration, curve);
                break;
            default:
                (_textShadows ??= new TextShadowTransition()).Configure(duration, curve);
                break;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the shadows of the text were made to follow their changes.
    /// </summary>
    internal bool HasTextShadows => _textShadows is not null;

    /// <summary>
    /// Replaces the resolved shadows of the text with those to draw with in this frame, for a node of <see cref="HasTextShadows"/>.
    /// The frame calls it after
    /// <see cref="Apply(TimeSpan, ref Paint?, ref Paint?, ref Color?, ref float, ref Matrix3x2?, ref CornerRadii, ref BoxShadow?)"/>.
    /// </summary>
    /// <param name="now">The time of the frame.</param>
    /// <param name="shadows">The node's shadows, or <see langword="null"/> for those around it.</param>
    /// <param name="around">The shadows around the node.</param>
    /// <returns>The shadows to draw with, or <see langword="null"/> for those around the node.</returns>
    internal TextShadows? ApplyTextShadows(TimeSpan now, TextShadows? shadows, TextShadows? around)
    {
        TextShadows? shown = _textShadows!.Apply(shadows, around, now, tree.WindowOf(node).Animations.ReduceMotion);
        if (_textShadows.Running)
        {
            tree.WindowOf(node).Animations.Add(this);
        }

        return shown;
    }

    /// <summary>
    /// Replaces the values a frame resolved for the node with the ones on their way to them, and puts the node in the window's list
    /// while one moves.
    /// </summary>
    /// <param name="now">The frame's time.</param>
    /// <param name="background">The background.</param>
    /// <param name="borderPaint">The border's paint.</param>
    /// <param name="foreground">The color of the text.</param>
    /// <param name="opacity">The opacity.</param>
    /// <param name="transform">The transform.</param>
    /// <param name="radii">The corner radii.</param>
    /// <param name="shadow">The shadow.</param>
    internal void Apply(
        TimeSpan now,
        ref Paint? background,
        ref Paint? borderPaint,
        ref Color? foreground,
        ref float opacity,
        ref Matrix3x2? transform,
        ref CornerRadii radii,
        ref BoxShadow? shadow
    )
    {
        bool reduce = tree.WindowOf(node).Animations.ReduceMotion;
        background = Apply(ref _background, ref _backgroundMix, background, now, reduce);
        borderPaint = Apply(ref _borderPaint, ref _borderMix, borderPaint, now, reduce);
        foreground = _foreground.Apply(foreground, now, reduce, LerpForeground);
        opacity = _opacity.Apply(opacity, now, reduce, LerpOpacity);
        transform = _transform.Apply(transform, now, reduce, LerpTransform);
        radii = _radii.Apply(radii, now, reduce, LerpRadii);
        shadow = _shadow.Apply(shadow, now, reduce, LerpShadow);
        _drawn = true;
        if (Running)
        {
            tree.WindowOf(node).Animations.Add(this);
        }
    }

    /// <inheritdoc/>
    internal override bool Tick(TimeSpan now)
    {
        if (!Running || !tree.Nodes.IsAlive(node))
        {
            return false;
        }

        // A node not drawn since the last move (it or an ancestor became hidden) would never move its values on, and the list would
        // ask for frames that change nothing: its values go to their targets, and it leaves the list.
        if (!_drawn)
        {
            Finish();
            return false;
        }

        // The node is drawn again in this frame, which moves its values on (Apply).
        _drawn = false;
        Invalidation.Invalidate(tree, node, ChangeKind.Color);
        return true;
    }

    // A paint's move: solid colors mix as colors, and a gradient on either side through a picture the transition keeps, made with the
    // first such move.
    private static Paint? Apply(ref TransitionSlot<Paint?> slot, ref GradientMix? mix, Paint? target, TimeSpan now, bool reduce)
    {
        if (!slot.Move(target, now, reduce, out bool started, out float t))
        {
            return slot.Shown;
        }

        if (slot.From?.Gradient is null && slot.To?.Gradient is null)
        {
            slot.Shown = Lerp(slot.From, slot.To, t);
            return slot.Shown;
        }

        mix ??= new GradientMix();
        if (started)
        {
            mix.Start(slot.From, slot.To);
        }

        mix.Move(t);
        slot.Shown = mix.Brush;
        return slot.Shown;
    }

    private void Finish()
    {
        _background.Finish();
        _borderPaint.Finish();
        _foreground.Finish();
        _opacity.Finish();
        _transform.Finish();
        _radii.Finish();
        _shadow.Finish();
        _textShadows?.Finish();
    }

    private bool Running =>
        _background.Running
        || _borderPaint.Running
        || _foreground.Running
        || _opacity.Running
        || _transform.Running
        || _radii.Running
        || _shadow.Running
        || _textShadows is { Running: true };

    /// <summary>
    /// Mixes two colors: each channel, alpha too, rounded and kept in 0 to 255.
    /// </summary>
    /// <param name="a">The color at 0.</param>
    /// <param name="b">The color at 1.</param>
    /// <param name="t">How far; a curve may go past either end.</param>
    /// <returns>The color.</returns>
    internal static Color Lerp(Color a, Color b, float t) =>
        new(Channel(a.R, b.R, t), Channel(a.G, b.G, t), Channel(a.B, b.B, t), Channel(a.A, b.A, t));

    private static byte Channel(byte a, byte b, float t) => (byte)Math.Clamp(MathF.Round(a + ((b - a) * t)), 0, 255);

    // Two solid colors mix; none is the other's color with no alpha, so a background fades in or out (Flutter's Color.lerp).
    private static Paint? Lerp(Paint? a, Paint? b, float t)
    {
        Color to = b?.Color ?? a!.Value.Color with { A = 0 };
        Color from = a?.Color ?? to with { A = 0 };
        return new Paint(Lerp(from, to, t));
    }

    // Two shadows of the same kind mix; with none, or an inset and an outer one, it changes halfway.
    private static BoxShadow? Lerp(BoxShadow? a, BoxShadow? b, float t)
    {
        if (a is not { } from || b is not { } to || from.Inset != to.Inset)
        {
            return t < 0.5f ? a : b;
        }

        return new BoxShadow(
            Lerp(from.Color, to.Color, t),
            Vector2.Lerp(from.Offset, to.Offset, t),
            MathF.Max(0, from.BlurRadius + ((to.BlurRadius - from.BlurRadius) * t)),
            from.Spread + ((to.Spread - from.Spread) * t),
            to.Inset
        );
    }
}

/// <summary>
/// One value of a node's transitions: the value on the screen, and the move from it to the last target.
/// </summary>
/// <typeparam name="T">The value's type.</typeparam>
internal struct TransitionSlot<T>
{
    private bool _configured;
    private TimeSpan _duration;
    private Curve _curve;
    private bool _seen;
    private TimeSpan _start;

    /// <summary>
    /// Gets a value indicating whether the value is moving.
    /// </summary>
    public bool Running { get; private set; }

    /// <summary>
    /// Gets the duration of a move; 0 for none.
    /// </summary>
    public readonly TimeSpan Duration => _duration;

    /// <summary>
    /// Gets or sets the value on the screen: the last one a frame drew.
    /// </summary>
    public T Shown { get; set; }

    /// <summary>
    /// Gets the value the last move started from.
    /// </summary>
    public T From { get; private set; }

    /// <summary>
    /// Gets the last target.
    /// </summary>
    public T To { get; private set; }

    /// <summary>
    /// Makes the value follow its changes.
    /// </summary>
    /// <param name="duration">The duration; 0 for none.</param>
    /// <param name="curve">The curve.</param>
    public void Configure(TimeSpan duration, Curve curve)
    {
        _configured = duration > TimeSpan.Zero;
        _duration = duration;
        _curve = curve;
        if (!_configured)
        {
            // A move stopped ends at its target, as the next frame draws it.
            Running = false;
            Shown = To;
        }
    }

    /// <summary>
    /// Ends the move: the value on the screen is the last target.
    /// </summary>
    public void Finish()
    {
        if (Running)
        {
            Running = false;
            Shown = To;
        }
    }

    /// <summary>
    /// Returns the value to draw for a target: the target itself the first time and when the value does not follow; otherwise the
    /// value on its way from the one on the screen when the target changed.
    /// </summary>
    /// <param name="target">The value the node resolves to now.</param>
    /// <param name="now">The frame's time.</param>
    /// <param name="reduce">Whether the OS asks for less motion: the value then jumps.</param>
    /// <param name="lerp">How two values mix.</param>
    /// <returns>The value to draw.</returns>
    public T Apply(T target, TimeSpan now, bool reduce, Func<T, T, float, T> lerp)
    {
        if (Move(target, now, reduce, out _, out float t))
        {
            Shown = lerp(From, To, t);
        }

        return Shown;
    }

    /// <summary>
    /// Takes the target and moves on toward it. While the value is on its way, the caller writes <see cref="Shown"/> from
    /// <see cref="From"/>, <see cref="To"/>, and how far the move is; otherwise <see cref="Shown"/> is the target.
    /// </summary>
    /// <param name="target">The value the node resolves to now.</param>
    /// <param name="now">The frame's time.</param>
    /// <param name="reduce">Whether the OS asks for less motion: the value then jumps.</param>
    /// <param name="started">Whether this call started the move, from the value on the screen.</param>
    /// <param name="t">How far the move is along its curve.</param>
    /// <returns><see langword="true"/> while the value is on its way.</returns>
    public bool Move(T target, TimeSpan now, bool reduce, out bool started, out float t)
    {
        started = false;
        t = 1;
        if (!_configured || !_seen)
        {
            // The value drawn while it does not follow is the one a later move starts from.
            (_seen, Shown, To) = (true, target, target);
            return false;
        }

        if (!EqualityComparer<T>.Default.Equals(target, To))
        {
            To = target;
            if (reduce)
            {
                Running = false;
                Shown = target;
                return false;
            }

            // From the value on the screen, with the duration started again (Flutter's implicit animations, Avalonia's Transitions).
            From = Shown;
            _start = now;
            Running = true;
            started = true;
        }

        if (!Running)
        {
            return false;
        }

        double progress = (now - _start) / _duration;
        if (progress >= 1)
        {
            Running = false;
            Shown = To;
            return false;
        }

        t = _curve.Transform((float)progress);
        return true;
    }
}
