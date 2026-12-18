namespace XylemUI.Theme.Fluent;

/// <summary>
/// Fluent 2's motion tokens (design §13.1, "テーマ", row B3's Q2): the durations and the curves of react-motion's
/// <c>motionTokens.ts</c> lines 4 to 27 at microsoft/fluentui f9720c35, which copies them from the tokens' durations.ts and
/// curves.ts. They do not change with the variant or the density, so they are not a group of <see cref="FluentTheme"/>.
/// </summary>
internal static class FluentMotion
{
    /// <summary>Gets durationUltraFast, 50 ms.</summary>
    public static TimeSpan DurationUltraFast { get; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Gets durationFaster, 100 ms.</summary>
    public static TimeSpan DurationFaster { get; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Gets durationFast, 150 ms.</summary>
    public static TimeSpan DurationFast { get; } = TimeSpan.FromMilliseconds(150);

    /// <summary>Gets durationNormal, 200 ms.</summary>
    public static TimeSpan DurationNormal { get; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Gets durationGentle, 250 ms.</summary>
    public static TimeSpan DurationGentle { get; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets durationSlow, 300 ms.</summary>
    public static TimeSpan DurationSlow { get; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Gets durationSlower, 400 ms.</summary>
    public static TimeSpan DurationSlower { get; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Gets durationUltraSlow, 500 ms.</summary>
    public static TimeSpan DurationUltraSlow { get; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Gets curveAccelerateMax, cubic-bezier(0.9, 0.1, 1, 0.2).</summary>
    public static Curve CurveAccelerateMax { get; } = Curve.CubicBezier(0.9f, 0.1f, 1, 0.2f);

    /// <summary>Gets curveAccelerateMid, cubic-bezier(1, 0, 1, 1).</summary>
    public static Curve CurveAccelerateMid { get; } = Curve.CubicBezier(1, 0, 1, 1);

    /// <summary>Gets curveAccelerateMin, cubic-bezier(0.8, 0, 0.78, 1).</summary>
    public static Curve CurveAccelerateMin { get; } = Curve.CubicBezier(0.8f, 0, 0.78f, 1);

    /// <summary>Gets curveDecelerateMax, cubic-bezier(0.1, 0.9, 0.2, 1).</summary>
    public static Curve CurveDecelerateMax { get; } = Curve.CubicBezier(0.1f, 0.9f, 0.2f, 1);

    /// <summary>Gets curveDecelerateMid, cubic-bezier(0, 0, 0, 1).</summary>
    public static Curve CurveDecelerateMid { get; } = Curve.CubicBezier(0, 0, 0, 1);

    /// <summary>Gets curveDecelerateMin, cubic-bezier(0.33, 0, 0.1, 1).</summary>
    public static Curve CurveDecelerateMin { get; } = Curve.CubicBezier(0.33f, 0, 0.1f, 1);

    /// <summary>Gets curveEasyEaseMax, cubic-bezier(0.8, 0, 0.2, 1).</summary>
    public static Curve CurveEasyEaseMax { get; } = Curve.CubicBezier(0.8f, 0, 0.2f, 1);

    /// <summary>Gets curveEasyEase, cubic-bezier(0.33, 0, 0.67, 1).</summary>
    public static Curve CurveEasyEase { get; } = Curve.CubicBezier(0.33f, 0, 0.67f, 1);

    /// <summary>Gets curveLinear, cubic-bezier(0, 0, 1, 1).</summary>
    public static Curve CurveLinear { get; } = Curve.CubicBezier(0, 0, 1, 1);
}
