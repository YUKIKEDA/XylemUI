using System.Numerics;

namespace XylemUI;

/// <summary>
/// How a <c>Show</c>'s part enters and leaves (design §2.14, "The entry and exit of Show"; "Extending ShowMotion"): its opacity from
/// 0 to 1, an offset from where it slides in, and a scale it grows from, over a duration along a curve, with an exit of its own or
/// none. <c>Show</c> moves them on the part's root node, apart from the values the node sets itself. Fluent React's presence
/// components and Flutter's <c>AnimatedSwitcher</c> work the same way.
/// </summary>
/// <remarks>
/// A motion does not change once made: <see cref="Scale"/>, <see cref="Exit"/>, and <see cref="WithoutExit"/> return a new one.
/// Make it once and keep it, as a theme does; a part's frames then allocate nothing.
/// </remarks>
public sealed class ShowMotion
{
    private ShowMotion(TimeSpan duration, Curve curve, Vector2 offset, bool offsetBySize)
    {
        Duration = duration;
        Curve = curve;
        Offset = offset;
        OffsetBySize = offsetBySize;
        ExitDuration = duration;
    }

    /// <summary>
    /// Gets the duration of an entry, and of an exit unless <see cref="Exit"/> gave one of its own.
    /// </summary>
    public TimeSpan Duration { get; }

    /// <summary>
    /// Gets the curve of an entry; an exit runs it backward unless <see cref="Exit"/> gave one of its own.
    /// </summary>
    public Curve Curve { get; }

    /// <summary>
    /// Gets where the part is when it is wholly out: in logical pixels from its place, or, when <see cref="OffsetBySize"/> is set,
    /// in parts of the part's own laid-out size. It slides from there as it enters. In a popup, an axis the placement flipped to the
    /// other side flips the offset too (design §2.14, "Extending ShowMotion").
    /// </summary>
    public Vector2 Offset { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Offset"/> is in parts of the part's laid-out size rather than in logical pixels
    /// (<see cref="FadeSlideBySize"/>).
    /// </summary>
    public bool OffsetBySize { get; }

    /// <summary>
    /// Gets the part's scale when it is wholly out, about its center: it grows from there to 1 as it enters; 1, the default, does not
    /// scale it.
    /// </summary>
    public float OutScale { get; private init; } = 1;

    /// <summary>
    /// Gets the duration of an exit: <see cref="Duration"/> unless <see cref="Exit"/> gave one.
    /// </summary>
    public TimeSpan ExitDuration { get; private init; }

    /// <summary>
    /// Gets the curve of an exit, which runs on the exit's progress from 1 down to 0 as Fluent's exit keyframes do;
    /// <see langword="null"/> runs <see cref="Curve"/> backward.
    /// </summary>
    public Curve? ExitCurve { get; private init; }

    /// <summary>
    /// Gets a value indicating whether the part moves as it leaves; without, it is gone at once (<see cref="WithoutExit"/>).
    /// </summary>
    public bool HasExit { get; private init; } = true;

    /// <summary>
    /// Returns a fade: the part's opacity goes from 0 to 1 as it enters, and back as it leaves.
    /// </summary>
    /// <param name="duration">The duration; above 0.</param>
    /// <param name="curve">The curve; <see cref="Curve.EaseOut"/> when <see langword="null"/>.</param>
    /// <returns>The motion.</returns>
    public static ShowMotion Fade(TimeSpan duration, Curve? curve = null) =>
        new(Check(duration), curve ?? Curve.EaseOut, Vector2.Zero, offsetBySize: false);

    /// <summary>
    /// Returns a fade with a slide: the part comes in from an offset as it fades in, and goes back there as it fades out.
    /// </summary>
    /// <param name="dx">The offset's x, in logical pixels.</param>
    /// <param name="dy">The offset's y, in logical pixels.</param>
    /// <param name="duration">The duration; above 0.</param>
    /// <param name="curve">The curve; <see cref="Curve.EaseOut"/> when <see langword="null"/>.</param>
    /// <returns>The motion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The offset is not finite, or the duration is not above 0.</exception>
    public static ShowMotion FadeSlide(float dx, float dy, TimeSpan duration, Curve? curve = null)
    {
        CheckOffset(dx, dy);
        return new(Check(duration), curve ?? Curve.EaseOut, new Vector2(dx, dy), offsetBySize: false);
    }

    /// <summary>
    /// Returns a fade with a slide by the part's own size: the offset is in parts of the part's laid-out width and height, read as it
    /// is drawn, so that a drawer as wide as the window slides in from its own width also after the window is resized (design §2.14,
    /// "Extending ShowMotion"; Fluent's drawer moves by its size, <c>drawerMotions.ts</c> lines 24 to 45). (-1, 0) comes in from the
    /// start edge.
    /// </summary>
    /// <param name="fx">The offset's x, in parts of the part's width.</param>
    /// <param name="fy">The offset's y, in parts of the part's height.</param>
    /// <param name="duration">The duration; above 0.</param>
    /// <param name="curve">The curve; <see cref="Curve.EaseOut"/> when <see langword="null"/>.</param>
    /// <returns>The motion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The offset is not finite, or the duration is not above 0.</exception>
    public static ShowMotion FadeSlideBySize(float fx, float fy, TimeSpan duration, Curve? curve = null)
    {
        CheckOffset(fx, fy);
        return new(Check(duration), curve ?? Curve.EaseOut, new Vector2(fx, fy), offsetBySize: true);
    }

    /// <summary>
    /// Returns this motion with the part scaled from a scale as it enters, about its center, along the same curve as its opacity
    /// (Fluent's <c>Scale</c> presence, <c>Scale.ts</c> lines 20 to 47).
    /// </summary>
    /// <param name="outScale">The scale when the part is wholly out; above 0.</param>
    /// <returns>The motion.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="outScale"/> is not finite or not above 0.</exception>
    public ShowMotion Scale(float outScale)
    {
        if (!float.IsFinite(outScale) || outScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outScale), outScale, "The scale is finite and above 0.");
        }

        return Make(outScale, ExitDuration, ExitCurve, HasExit);
    }

    /// <summary>
    /// Returns this motion with an exit of its own: it takes the duration, and its curve runs on the exit's progress, so that the
    /// part's presence goes down by the curve's value (Fluent's <c>exitDuration</c> and <c>exitEasing</c>; Flutter's
    /// <c>reverseDuration</c> and <c>reverseCurve</c>). A turn halfway keeps the curve it runs until an end (design §2.14).
    /// </summary>
    /// <param name="duration">The exit's duration; above 0.</param>
    /// <param name="curve">The exit's curve.</param>
    /// <returns>The motion.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration"/> is not above 0.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="curve"/> is <see langword="null"/>.</exception>
    public ShowMotion Exit(TimeSpan duration, Curve curve)
    {
        ArgumentNullException.ThrowIfNull(curve);
        return Make(OutScale, Check(duration), curve, hasExit: true);
    }

    /// <summary>
    /// Returns this motion with no exit: the part enters as the motion says and is gone at once when it leaves (Fluent's popover
    /// surface, <c>PopoverSurfaceMotion.ts</c> lines 21 to 41).
    /// </summary>
    /// <returns>The motion.</returns>
    public ShowMotion WithoutExit() => Make(OutScale, ExitDuration, ExitCurve, hasExit: false);

    /// <summary>
    /// Returns the presence at a progress of a run from one presence to another (design §2.14, "Extending ShowMotion"): an entry runs
    /// <see cref="Curve"/> forward; an exit runs <see cref="ExitCurve"/> on its progress, or <see cref="Curve"/> backward. A run that
    /// keeps the exit's curve (<paramref name="exitCurve"/>, a turn halfway through an exit) runs it backward on the way in.
    /// </summary>
    /// <param name="from">The presence the run starts at.</param>
    /// <param name="to">The end it goes to, 0 or 1.</param>
    /// <param name="progress">The run's progress, 0 to 1.</param>
    /// <param name="exitCurve">Whether the run moves along <see cref="ExitCurve"/>.</param>
    /// <returns>The presence.</returns>
    internal float Along(float from, float to, float progress, bool exitCurve)
    {
        if (to > from)
        {
            return exitCurve ? from + ((to - from) * (1 - ExitCurve!.Transform(1 - progress))) : from + ((to - from) * Curve.Transform(progress));
        }

        return exitCurve ? from - ((from - to) * ExitCurve!.Transform(progress)) : to + ((from - to) * Curve.Transform(1 - progress));
    }

    private ShowMotion Make(float outScale, TimeSpan exitDuration, Curve? exitCurve, bool hasExit) =>
        new(Duration, Curve, Offset, OffsetBySize)
        {
            OutScale = outScale,
            ExitDuration = exitDuration,
            ExitCurve = exitCurve,
            HasExit = hasExit,
        };

    private static void CheckOffset(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "The offset is finite.");
        }
    }

    private static TimeSpan Check(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        return duration;
    }
}
