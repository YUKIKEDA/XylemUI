using System.Globalization;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The frame graph over an app's window (design §12.6, "フレームのグラフの形"): the last frames at its top right. The window's frames draw it; it
/// asks for none, so the newest bar is that of the frame before the one that draws.
/// </summary>
/// <param name="window">The window.</param>
internal sealed class FrameOverlay(InspectedWindow window) : IWindowOverlay
{
    /// <summary>
    /// The most frames shown.
    /// </summary>
    internal const int Shown = 120;

    private const float BarWidth = 3;
    private const float Width = Shown * BarWidth;
    private const float Height = 64;
    private const float Margin = 8;
    private const float Header = 18;

    // The same in every theme, on a ground of their own: the app behind it may be of any color.
    private static readonly Color Ground = Color.FromRgb(0x1F1F1F) with { A = 0xCC };
    private static readonly Color Line = Color.FromRgb(0xFFFFFF) with { A = 0xA0 };
    private static readonly Color Text = Color.FromRgb(0xFFFFFF);
    private static readonly FrameBars.BarColors Colors = new()
    {
        Frame = Color.FromRgb(0x4A90E2),
        Outside = Color.FromRgb(0xA6A6A6),
        SlowFrame = Color.FromRgb(0xE5484D),
        SlowOutside = Color.FromRgb(0xF7A8AB),
    };

    private readonly TextLayout _label = new("No frames yet", new TextStyle(FontRequest.Default, 12, TextLanguage.FromTag("en"), float.NaN, Text));
    private readonly FrameRecord[] _frames = new FrameRecord[Shown];
    private readonly float[] _sorted = new float[Shown];
    private long _told;
    private bool _tells;

    /// <summary>
    /// Takes the graph off the window.
    /// </summary>
    public void Leave()
    {
        if (!window.Core.IsClosed)
        {
            window.Core.Frames.SetGraph(null);
        }
    }

    /// <inheritdoc/>
    public NodeHandle Draw(WindowFrames frames, DisplayList list)
    {
        if (frames.Log is not { } log)
        {
            return default;
        }

        Rect view = window.Core.Tree.DrawnRectOf(window.Core.RootNode);
        float width = MathF.Min(Width, view.Width - (2 * Margin));
        if (!(width > 0))
        {
            return default;
        }

        // A narrow window leaves out the oldest ones.
        int count = FrameBars.Collect(log, _frames.AsSpan(0, (int)(width / BarWidth)));
        ReadOnlySpan<FrameRecord> shown = _frames.AsSpan(0, count);
        var context = new DrawingContext(list, default, frames, Text);
        float left = view.Width - Margin - width;
        context.FillRect(left, Margin, width, Height, Ground);

        float interval = log.Interval;
        float axis = FrameBars.AxisOf(interval);
        const float Top = Margin + Header;
        const float Bars = Height - Header;
        float x = left + width - (count * BarWidth);
        foreach (ref readonly FrameRecord frame in shown)
        {
            FrameBars.Draw(context, new Rect(x, Top, BarWidth - 1, Bars), axis, frame, Colors);
            x += BarWidth;
        }

        if (interval > 0)
        {
            context.FillRect(left, Top + (Bars / 2), width, 1, Line);
        }

        if (window.Core.Tree.Text is not null)
        {
            Tell(shown);
            using DrawingScope clip = context.PushClip(left, Margin, width, Header, default);
            _ = context.LayoutText(_label, float.PositiveInfinity);
            context.DrawText(_label, left + 4, Margin + 1);
        }

        return default;
    }

    // At most as often as the tools' window reads the app: digits that change with every frame cannot be read, and take time to shape.
    private void Tell(ReadOnlySpan<FrameRecord> shown)
    {
        TimeProvider time = window.Core.UiWindow.Time;
        if (shown.IsEmpty || (_tells && time.GetElapsedTime(_told) < ToolScreen.Period))
        {
            return;
        }

        _told = time.GetTimestamp();
        _tells = true;
        Span<float> sorted = _sorted.AsSpan(0, shown.Length);
        for (int i = 0; i < shown.Length; i++)
        {
            sorted[i] = shown[i].Waited;
        }

        sorted.Sort();
        Span<char> text = stackalloc char[64];
        if (
            text.TryWrite(
                CultureInfo.InvariantCulture,
                $"P95 {sorted[FrameBars.Rank(sorted.Length, 95)]:0.0} ms  Max {sorted[^1]:0.0} ms",
                out int length
            )
        )
        {
            _label.SetText(text[..length]);
        }
    }
}
