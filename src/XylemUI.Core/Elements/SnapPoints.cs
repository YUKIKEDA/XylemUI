using System.Numerics;

namespace XylemUI;

/// <summary>
/// The snap of a scroll container (<see cref="ElementExtensions.ScrollSnap"/>, design §3.4.1, "スナップ"): where its position stops on
/// each axis it scrolls along, the multiples of an interval from 0 and the end of its range, and what each axis keeps between inputs.
/// </summary>
/// <remarks>
/// The tree keeps one for each container given a snap, apart from <see cref="UiNode"/>, and drops it with the node.
/// </remarks>
internal sealed class SnapPoints
{
    /// <summary>
    /// How long after a wheel's input a wheel in the same direction on the same axis does not move the container: WinUI's FlipView
    /// (microsoft-ui-xaml 3f2cbed9, <c>dxaml/xcp/dxaml/lib/FlipView_Partial.h</c> line 10, <c>FLIP_VIEW_DISTINCT_SCROLL_WHEEL_DELAY_MS</c>).
    /// </summary>
    internal static readonly TimeSpan WheelPause = TimeSpan.FromMilliseconds(200);

    // The time of each axis's last wheel, and the direction of the last wheel that moved it: 0 before any.
    private TimeSpan _wheelX;
    private TimeSpan _wheelY;
    private int _directionX;
    private int _directionY;

    // The page each axis whose interval is its viewport was at when its viewport became 0, to go back to when it grows again
    // (Flutter's _cachedPage, widgets/page_view.dart lines 478 to 488); -1 for none.
    private float _pageX = -1;
    private float _pageY = -1;

    /// <summary>
    /// Returns how far past the position a point must be to be the next one along a direction (design §3.4.1, "スナップ", the owner's
    /// answer (c) on PR #1420): one physical pixel, 1/s logical pixels for a window's scale s, the distance the spring stops within
    /// (Flutter's <c>toleranceFor</c>, <c>widgets/scroll_physics.dart</c> lines 439 to 444). A container that stopped less than a
    /// physical pixel short of a point still moves a page.
    /// </summary>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    /// <returns>The slack in logical pixels.</returns>
    public static float SlackFor(float scale) => 1 / scale;

    /// <summary>
    /// Initializes a new instance of the <see cref="SnapPoints"/> class.
    /// </summary>
    /// <param name="interval">The interval in logical pixels, or 0 for the viewport's size on each axis.</param>
    public SnapPoints(float interval) => Interval = interval;

    /// <summary>
    /// Gets or sets the interval in logical pixels, or 0 for the viewport's size on each axis.
    /// </summary>
    public float Interval { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a wheel with no horizontal amount moves a container that scrolls only across, as
    /// WinUI's FlipView turns the page on any wheel whatever its orientation (microsoft-ui-xaml 3f2cbed9,
    /// <c>dxaml/xcp/dxaml/lib/FlipView_Partial.cpp</c> lines 651 to 750; row B4's implementation 10, question 66). Off for
    /// <see cref="ElementExtensions.ScrollSnap"/>.
    /// </summary>
    public bool WheelAcross { get; set; }

    /// <summary>
    /// Returns the interval of an axis: <see cref="Interval"/>, or the viewport's size along the axis; 0 when the axis does not snap
    /// (its viewport is 0).
    /// </summary>
    /// <param name="viewport">The container's viewport.</param>
    /// <param name="vertical">Whether the axis is the vertical one.</param>
    /// <returns>The interval.</returns>
    public float IntervalOf(Size viewport, bool vertical) => Interval > 0 ? Interval : Math.Max(0, vertical ? viewport.Height : viewport.Width);

    /// <summary>
    /// Returns the point nearest a position: the nearer multiple of the interval, or the end of the range when it is nearer, kept in
    /// the range.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <param name="interval">The interval, above 0.</param>
    /// <param name="max">The end of the range.</param>
    /// <returns>The point.</returns>
    public static float Nearest(float position, float interval, float max)
    {
        float point = Math.Clamp(MathF.Round(position / interval) * interval, 0, max);
        return MathF.Abs(max - position) < MathF.Abs(point - position) ? max : point;
    }

    /// <summary>
    /// Returns the next point from a position along a direction: the first multiple of the interval, or the end of the range, more
    /// than <paramref name="slack"/> past the position; the position's own end of the range when there is none.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <param name="direction">The direction: above 0 toward the end, below 0 toward 0.</param>
    /// <param name="interval">The interval, above 0.</param>
    /// <param name="max">The end of the range.</param>
    /// <param name="slack">How far past the position the point must be, <see cref="SlackFor"/>.</param>
    /// <returns>The point.</returns>
    public static float Next(float position, int direction, float interval, float max, float slack) =>
        direction > 0
            ? Math.Clamp((MathF.Floor((position + slack) / interval) + 1) * interval, 0, max)
            : Math.Clamp((MathF.Ceiling((position - slack) / interval) - 1) * interval, 0, max);

    /// <summary>
    /// Returns where a wheel moves the container (design §3.4.1, "スナップ", questions 52 and 53): on each axis with an amount, the
    /// next point in the amount's direction, unless the axis's last wheel went the same way less than <see cref="WheelPause"/> before;
    /// the wheel's time is kept either way, and the direction only when the axis moves. Writes which axes the wheel used up: those that
    /// move, and those the pause holds.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="amount">The wheel's amount on the axes the container scrolls along.</param>
    /// <param name="max">The end of the range.</param>
    /// <param name="viewport">The viewport.</param>
    /// <param name="time">The wheel's time.</param>
    /// <param name="slack">How far past the position the next point must be, <see cref="SlackFor"/>.</param>
    /// <param name="used">The axes the wheel used up.</param>
    /// <returns>The position to move to.</returns>
    public Vector2 Wheel(Vector2 offset, Vector2 amount, Vector2 max, Size viewport, TimeSpan time, float slack, out (bool X, bool Y) used)
    {
        Vector2 target = offset;
        used = (false, false);
        if (amount.X != 0)
        {
            target.X = WheelAxis(
                offset.X,
                amount.X,
                max.X,
                IntervalOf(viewport, vertical: false),
                time,
                slack,
                ref _wheelX,
                ref _directionX,
                out used.X
            );
        }

        if (amount.Y != 0)
        {
            target.Y = WheelAxis(
                offset.Y,
                amount.Y,
                max.Y,
                IntervalOf(viewport, vertical: true),
                time,
                slack,
                ref _wheelY,
                ref _directionY,
                out used.Y
            );
        }

        return target;
    }

    /// <summary>
    /// Returns where a step of a key, of assistive technology, or of a scroll bar's arrow or track moves the container: the next point
    /// along each axis the step moves on.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="delta">The step.</param>
    /// <param name="max">The end of the range.</param>
    /// <param name="viewport">The viewport.</param>
    /// <param name="slack">How far past the position the next point must be, <see cref="SlackFor"/>.</param>
    /// <returns>The position to move to.</returns>
    public Vector2 Step(Vector2 offset, Vector2 delta, Vector2 max, Size viewport, float slack)
    {
        Vector2 target = offset;
        float x = IntervalOf(viewport, vertical: false);
        float y = IntervalOf(viewport, vertical: true);
        if (delta.X != 0 && x > 0)
        {
            target.X = Next(offset.X, Math.Sign(delta.X), x, max.X, slack);
        }

        if (delta.Y != 0 && y > 0)
        {
            target.Y = Next(offset.Y, Math.Sign(delta.Y), y, max.Y, slack);
        }

        return target;
    }

    /// <summary>
    /// Returns the point nearest the position on each axis given.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="horizontal">Whether the horizontal axis snaps.</param>
    /// <param name="vertical">Whether the vertical axis snaps.</param>
    /// <param name="max">The end of the range.</param>
    /// <param name="viewport">The viewport.</param>
    /// <returns>The position to move to.</returns>
    public Vector2 NearestOf(Vector2 offset, bool horizontal, bool vertical, Vector2 max, Size viewport)
    {
        Vector2 target = offset;
        float x = IntervalOf(viewport, vertical: false);
        float y = IntervalOf(viewport, vertical: true);
        if (horizontal && x > 0)
        {
            target.X = Nearest(offset.X, x, max.X);
        }

        if (vertical && y > 0)
        {
            target.Y = Nearest(offset.Y, y, max.Y);
        }

        return target;
    }

    /// <summary>
    /// Returns the position that keeps the page of each axis whose interval is its viewport when the viewport changes (design §3.4.1,
    /// "スナップ", question 57, Flutter's <c>_PagePosition.applyViewportDimension</c>): the page, the position over the old viewport
    /// rounded, times the new viewport. A viewport that becomes 0 keeps its page, and one that grows from 0 goes back to it.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="before">The viewport the position was written for.</param>
    /// <param name="after">The viewport the layout gave.</param>
    /// <returns>The position on the kept pages.</returns>
    public Vector2 Resized(Vector2 offset, Size before, Size after)
    {
        if (Interval > 0)
        {
            return offset;
        }

        return new Vector2(
            ResizedAxis(offset.X, before.Width, after.Width, ref _pageX),
            ResizedAxis(offset.Y, before.Height, after.Height, ref _pageY)
        );
    }

    private static float WheelAxis(
        float offset,
        float amount,
        float max,
        float interval,
        TimeSpan time,
        float slack,
        ref TimeSpan last,
        ref int lastDirection,
        out bool used
    )
    {
        if (interval <= 0)
        {
            used = false;
            return offset;
        }

        int direction = Math.Sign(amount);
        bool held = direction == lastDirection && time - last <= WheelPause;
        last = time;
        if (held)
        {
            used = true;
            return offset;
        }

        float target = Next(offset, direction, interval, max, slack);
        used = target != offset;
        if (used)
        {
            lastDirection = direction;
        }

        return target;
    }

    private static float ResizedAxis(float offset, float before, float after, ref float cached)
    {
        if (before == after)
        {
            return offset;
        }

        if (after <= 0)
        {
            if (before > 0)
            {
                cached = MathF.Round(offset / before);
            }

            return offset;
        }

        float page;
        if (before > 0)
        {
            page = MathF.Round(offset / before);
        }
        else if (cached >= 0)
        {
            page = cached;
        }
        else
        {
            return offset;
        }

        cached = -1;
        return page * after;
    }
}
