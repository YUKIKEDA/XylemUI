using System.Runtime.InteropServices;

namespace XylemUI;

/// <summary>
/// The bars of the frame graphs, in the tools' window and over the app's window (design §12.6, "フレームのグラフの形"): which frames have one,
/// how high it is, and how it is drawn.
/// </summary>
internal static class FrameBars
{
    // The height of an axis whose screen's interval is not known: twice that of 60 Hz.
    private const float UnknownAxis = 2000f / 60;

    // Where a bar that is higher than the axis is broken, from the top, and how wide the break is.
    private const float BreakAt = 3;
    private const float BreakHeight = 2;

    /// <summary>
    /// Returns whether a frame has a bar: those that the summary of the command <c>frames</c> counts.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether it drew a change of the app, and the tools neither measured its nodes nor read its pixels.</returns>
    public static bool Counts(in FrameRecord frame) => frame.Marks == FrameMarks.Drawn;

    /// <summary>
    /// Copies the newest frames that have a bar, in their order.
    /// </summary>
    /// <param name="log">The window's frames.</param>
    /// <param name="into">Takes them from its start on.</param>
    /// <returns>How many there are.</returns>
    public static int Collect(FrameLog log, Span<FrameRecord> into)
    {
        int first = into.Length;
        for (int i = log.Count - 1; i >= 0 && first > 0; i--)
        {
            FrameRecord frame = log[i];
            if (Counts(frame))
            {
                into[--first] = frame;
            }
        }

        into[first..].CopyTo(into);
        return into.Length - first;
    }

    /// <summary>
    /// Returns the time at the top of the axis: twice the time between two refreshes, so that one long frame moves neither the line nor the
    /// other bars.
    /// </summary>
    /// <param name="interval">The time between two refreshes, in milliseconds; 0 when it is not known.</param>
    /// <returns>The time, in milliseconds.</returns>
    public static float AxisOf(float interval) => interval > 0 ? interval * 2 : UnknownAxis;

    /// <summary>
    /// Returns the index of a percentile in sorted values, by the nearest rank: a value that a frame had.
    /// </summary>
    /// <param name="count">The number of values, 1 or more.</param>
    /// <param name="percent">The percentile.</param>
    /// <returns>The index.</returns>
    public static int Rank(int count, int percent) => (((count * percent) + 99) / 100) - 1;

    /// <summary>
    /// Draws a bar: the frame, and on it the longest run of the app's code before it. One higher than the axis is cut, with a break near its
    /// top.
    /// </summary>
    /// <param name="context">Where to draw.</param>
    /// <param name="box">The room of the bar, as high as the axis.</param>
    /// <param name="axis">The time at its top (<see cref="AxisOf"/>).</param>
    /// <param name="frame">The frame.</param>
    /// <param name="colors">The colors.</param>
    public static void Draw(in DrawingContext context, Rect box, float axis, in FrameRecord frame, in BarColors colors)
    {
        float bottom = box.Y + box.Height;
        bool cut = frame.Waited > axis;

        // A bar of a very short frame is still seen.
        float whole = Math.Clamp(frame.Waited / axis * box.Height, MathF.Min(1, box.Height), box.Height);
        float own = frame.OutsideLongest > 0 ? MathF.Min(whole, frame.Total / axis * box.Height) : whole;
        bool slow = frame.IsSlow;
        Part(context, bottom - own, own, slow ? colors.SlowFrame : colors.Frame);
        Part(context, bottom - whole, whole - own, slow ? colors.SlowOutside : colors.Outside);

        void Part(in DrawingContext at, float top, float height, Color color)
        {
            float end = top + height;
            float from = box.Y + BreakAt;
            float to = from + BreakHeight;
            if (cut && top < from)
            {
                Fill(at, top, MathF.Min(end, from) - top, color);
                top = to;
            }
            else if (cut)
            {
                top = MathF.Max(top, to);
            }

            Fill(at, top, end - top, color);
        }

        void Fill(in DrawingContext at, float top, float height, Color color)
        {
            if (height > 0)
            {
                at.FillRect(box.X, top, box.Width, height, color);
            }
        }
    }

    /// <summary>
    /// The colors of the bars.
    /// </summary>
    [StructLayout(LayoutKind.Auto)]
    internal readonly struct BarColors
    {
        /// <summary>
        /// Gets the color of a frame.
        /// </summary>
        public required Color Frame { get; init; }

        /// <summary>
        /// Gets the color of the app's code before a frame.
        /// </summary>
        public required Color Outside { get; init; }

        /// <summary>
        /// Gets the color of a slow frame.
        /// </summary>
        public required Color SlowFrame { get; init; }

        /// <summary>
        /// Gets the color of the app's code before a slow frame.
        /// </summary>
        public required Color SlowOutside { get; init; }
    }
}
