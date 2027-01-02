using System.Globalization;
using System.Numerics;
using System.Text;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI;

/// <summary>
/// The frame graph in the tools' window (design §12.6, "フレームのグラフの形"): a bar for each of the last frames of one window of the app, and the
/// stages of the one that is selected. It reads the frames when it is told to, and shows a copy.
/// </summary>
internal sealed class FrameGraph
{
    private const float BarWidth = 4;
    private const float Width = FrameLog.Kept * BarWidth;
    private const float AxisWidth = 56;
    private const float DetailsHeight = 32;

    // The room under the bars for the marks of the slow ones in high contrast, whose few colors have no red.
    private const float MarkRoom = 5;

    private readonly FrameRecord[] _frames = new FrameRecord[FrameLog.Kept];
    private readonly Signal<bool> _isPaused = Signal.Create(false);
    private readonly Signal<string> _heading = Signal.Create(string.Empty);
    private readonly Signal<string> _details = Signal.Create(string.Empty);
    private readonly Signal<AccessibilityInfo> _info = Signal.Create(InfoOf(string.Empty, default));
    private readonly ScrollState _scroll = new();
    private readonly TextLayout _line = new(string.Empty, LabelStyle);
    private readonly TextLayout _tip = new(string.Empty, LabelStyle);

    private InspectedWindow? _window;
    private int _count;

    // The numbers of the frames that are selected and under the pointer; 0 for none.
    private int _selected;
    private int _hovered;

    private IReadOnlySignal<FluentTheme> _theme = null!;
    private Element _bars;
    private Element _axis;
    private bool _flip;
    private bool _isMade;

    private static readonly TextStyle LabelStyle = new(FontRequest.Default, 12, TextLanguage.FromTag("en"), float.NaN, null);

    /// <summary>
    /// Gets the frames shown, the oldest first.
    /// </summary>
    internal ReadOnlySpan<FrameRecord> Frames => _frames.AsSpan(0, _count);

    /// <summary>
    /// Gets a value indicating whether the graph stands still; the window's frames are recorded all the same.
    /// </summary>
    internal bool IsPaused => _isPaused.Peek();

    /// <summary>
    /// Gets how far the bars are scrolled.
    /// </summary>
    internal ScrollState Scroll => _scroll;

    /// <summary>
    /// Gets the number of the frame that is selected; 0 for none.
    /// </summary>
    internal int Selected => _selected;

    /// <summary>
    /// Gets the lines on the frame that is selected; empty for none.
    /// </summary>
    internal string Details => _details.Peek();

    /// <summary>
    /// Gets the number of times the bars were drawn again for new frames.
    /// </summary>
    internal int Updates { get; private set; }

    /// <summary>
    /// Shows the frames of a window; another window than before starts the graph again.
    /// </summary>
    /// <param name="window">The window.</param>
    public void Read(InspectedWindow window)
    {
        if (window != _window)
        {
            _window = window;
            _count = 0;
            _isPaused.Set(false);
            Select(0);
        }

        if (_isPaused.Peek() || window.Core.Frames.Log is not { } log)
        {
            return;
        }

        int last = _count > 0 ? _frames[_count - 1].Number : 0;
        _count = FrameBars.Collect(log, _frames);
        if (_heading.Peek().Length > 0 && (_count > 0 ? _frames[_count - 1].Number : 0) == last)
        {
            return;
        }

        int slow = 0;
        int added = 0;
        foreach (ref readonly FrameRecord frame in Frames)
        {
            slow += frame.IsSlow ? 1 : 0;
            added += frame.Number > last ? 1 : 0;
        }

        _heading.Set(
            _count == 0
                ? window.Title + ": No frames yet"
                : string.Create(CultureInfo.InvariantCulture, $"{window.Title}: {_count} {(_count == 1 ? "frame" : "frames")}, {slow} slow")
        );

        // Away from the newest ones, the bars in view stay in view.
        Vector2 offset = ToolScreen.Untracked(_scroll.Offset);
        if (last > 0 && offset.X < ToolScreen.Untracked(_scroll.MaxOffset).X - 1)
        {
            _scroll.ScrollTo(new Vector2(MathF.Max(0, offset.X - (added * BarWidth)), 0));
        }

        Updates++;
        Redraw();
    }

    /// <summary>
    /// Makes the graph.
    /// </summary>
    /// <param name="quiet">The color of what is beside the point.</param>
    /// <returns>The pane.</returns>
    public Element Root(IReadOnlySignal<Color> quiet)
    {
        _theme = FluentTheme.Current.Use();
        _bars = Box()
            .Width(Width)
            .HeightFraction(1)
            .On(PointerEventKind.Down, EventPhase.Bubble, Pressed)
            .On(PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) => Hover(NumberAt(e.LocalPosition.X)))
            .On(PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => Hover(0))
            .TestId("bars");
        _axis = Box().Width(AxisWidth).FlexShrink(0);
        _isMade = true;
        _ = Effect.Create(() =>
        {
            _ = _theme.Get();
            Redraw();
        });

        // At the newest frames from the first layout on, and where the window gets wider.
        _ = Effect.Create(() =>
        {
            Vector2 end = _scroll.MaxOffset.Get();
            if (!_isPaused.Peek())
            {
                _scroll.ScrollTo(end);
            }
        });
        Element graph = Row(
                _axis,
                ScrollView(_bars, _scroll)
                    .Overflow(Overflow.Scroll, Overflow.Clip)
                    .ScrollBars(Fluent.ScrollBarOptions())
                    .FlexGrow(1)
                    .FlexShrink(1)
                    .MinWidth(0)
            )
            .FlexGrow(1)
            .FlexShrink(1)
            .MinHeight(0)
            .Focusable()
            .On(KeyEventKind.Down, EventPhase.Bubble, KeyDown)
            .OnIncrement(() => Step(1))
            .OnDecrement(() => Step(-1))
            .Accessible(_info)
            .TestId("graph");
        _ = Effect.Create(() =>
        {
            FluentColors c = _theme.Get().Colors;
            _ = graph.FocusVisible(new PaintStyle { InnerRing = new InnerRing(c.ColorStrokeFocus2, 2) });
        });
        return Column(
                Row(
                        Elements.Text("Frames").FontWeight(new FontWeight(600)),
                        Elements
                            .Text(() => _heading.Get())
                            .Foreground(quiet)
                            .TextTrimming(TextTrimming.End)
                            .FlexGrow(1)
                            .FlexShrink(1)
                            .MinWidth(0)
                            .TestId("frames"),
                        Fluent.ToggleButton(Elements.Text("Pause"), _isPaused, PauseChanged, size: ButtonSize.Small).TestId("pause")
                    )
                    .Gap(12)
                    .AlignItems(AlignItems.Center),
                graph,
                Elements.Text(() => _details.Get()).FontSize(12).Height(DetailsHeight).FlexShrink(0).TestId("frame")
            )
            .Gap(4)
            .Padding(12, 4, 12, 4)
            .WidthFraction(1)
            .HeightFraction(1);
    }

    /// <summary>
    /// Selects a frame and stops the graph, whose bars would move away; recording goes on.
    /// </summary>
    /// <param name="number">The frame's number; 0 for none, which leaves the graph as it is.</param>
    internal void Select(int number)
    {
        int index = IndexOf(number);
        _selected = index < 0 ? 0 : number;
        if (index < 0)
        {
            _details.Set(string.Empty);
            _info.Set(InfoOf(string.Empty, default));
        }
        else
        {
            _isPaused.Set(true);
            ref readonly FrameRecord frame = ref _frames[index];
            _details.Set(DetailsOf(frame));
            _info.Set(InfoOf(LabelOf(frame), new SemanticsRange(1, _count, index + 1, 1)));
            Reveal(index);
        }

        Redraw();
    }

    /// <summary>
    /// Returns what a screen reader and the label at the pointer say of a frame.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Its number, its time with the run before it, and whether it was slow.</returns>
    internal static string LabelOf(in FrameRecord frame) =>
        string.Create(CultureInfo.InvariantCulture, $"Frame {frame.Number}, {frame.Waited:0.0} ms{(frame.IsSlow ? ", slow" : string.Empty)}");

    /// <summary>
    /// Returns the lines on a frame, with the names of the command <c>frames</c>.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Its time and its stages; then the app's code before it, the GPU's time, the bytes, and the layout passes.</returns>
    internal static string DetailsOf(in FrameRecord frame)
    {
        var text = new StringBuilder();
        CultureInfo culture = CultureInfo.InvariantCulture;
        _ = text.Append(culture, $"Frame {frame.Number}: {frame.Total:0.0} ms{(frame.IsSlow ? ", slow" : string.Empty)}");
        for (int stage = 0; stage < StageTimes.Count; stage++)
        {
            _ = text.Append(culture, $"  {DevToolsFrames.NameOf((FrameStage)stage)} {frame.Stages[stage]:0.0}");
        }

        _ = text.Append("\nBefore the frame: ");
        _ =
            frame.OutsideKind == WorkKind.None
                ? text.Append("nothing")
                : text.Append(culture, $"{DevToolsFrames.NameOf(frame.OutsideKind)} {frame.OutsideLongest:0.0} ms");
        _ = float.IsNaN(frame.Gpu) ? text.Append("  gpu not measured") : text.Append(culture, $"  gpu {frame.Gpu:0.0} ms");
        return text.Append(culture, $"  allocated {frame.Allocated} bytes  layouts {frame.Layouts}").ToString();
    }

    private static AccessibilityInfo InfoOf(string value, SemanticsRange range) =>
        new()
        {
            Role = SemanticsRole.Slider,
            Name = "Frames",
            Value = value.Length == 0 ? "No frame selected" : value,
            Range = range,
            Orientation = SemanticsOrientation.Horizontal,
        };

    private void PauseChanged()
    {
        if (_isPaused.Peek())
        {
            return;
        }

        Select(0);
        if (_window is { } window)
        {
            Read(window);
        }

        _scroll.ScrollTo(ToolScreen.Untracked(_scroll.MaxOffset));
    }

    private int IndexOf(int number)
    {
        for (int i = 0; number > 0 && i < _count; i++)
        {
            if (_frames[i].Number == number)
            {
                return i;
            }
        }

        return -1;
    }

    // The newest bar ends at the right end.
    private float LeftOf(int index) => Width - ((_count - index) * BarWidth);

    private int NumberAt(float x)
    {
        int index = _count - 1 - (int)MathF.Floor((Width - x) / BarWidth);
        return index >= 0 && index < _count ? _frames[index].Number : 0;
    }

    private void Pressed(in PointerEvent e)
    {
        if (e.Button == PointerButton.Left && NumberAt(e.LocalPosition.X) is > 0 and var number)
        {
            Select(number);
        }
    }

    private void Hover(int number)
    {
        if (number != _hovered)
        {
            _hovered = number;
            Redraw();
        }
    }

    private void KeyDown(in KeyEvent e)
    {
        if (e.Modifiers != KeyModifiers.None || _count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                Step(-1);
                break;
            case Key.Right:
                Step(1);
                break;
            case Key.Home:
                Select(_frames[0].Number);
                break;
            case Key.End:
                Select(_frames[_count - 1].Number);
                break;
            case Key.Escape when _selected > 0:
                Select(0);
                break;
            default:
                return;
        }

        e.StopPropagation();
    }

    // From none, to the newest one.
    private void Step(int by)
    {
        if (_count > 0)
        {
            int at = IndexOf(_selected);
            Select(_frames[at < 0 ? _count - 1 : Math.Clamp(at + by, 0, _count - 1)].Number);
        }
    }

    private void Reveal(int index)
    {
        float left = LeftOf(index);
        float offset = ToolScreen.Untracked(_scroll.Offset).X;
        float view = ToolScreen.Untracked(_scroll.Viewport).Width;
        float to = Math.Clamp(offset, MathF.Min(left + BarWidth - view, left), left);
        if (to != offset)
        {
            _scroll.ScrollTo(new Vector2(to, 0));
        }
    }

    // A node draws again when it gets another function.
    private void Redraw()
    {
        if (!_isMade)
        {
            return;
        }

        _flip = !_flip;
        _ = _bars.Draw(_flip ? DrawBars : DrawBarsAgain);
        _ = _axis.Draw(_flip ? DrawAxis : DrawAxisAgain);
    }

    private void DrawBarsAgain(DrawingContext context, Rect bounds) => DrawBars(context, bounds);

    private void DrawAxisAgain(DrawingContext context, Rect bounds) => DrawAxis(context, bounds);

    // A headless window without a renderer lays out no text.
    private bool HasText => _bars.TreeOrThrow().Text is not null;

    private float Interval => _count > 0 ? _frames[_count - 1].Interval : 0;

    private Rect BarsIn(Rect bounds)
    {
        float room = ToolScreen.Untracked(_theme).Variant == ThemeVariant.HighContrast ? MarkRoom : 0;
        return new Rect(bounds.X, bounds.Y, bounds.Width, MathF.Max(0, bounds.Height - room));
    }

    private void DrawBars(DrawingContext context, Rect bounds)
    {
        FluentTheme theme = ToolScreen.Untracked(_theme);
        FluentColors c = theme.Colors;
        bool highContrast = theme.Variant == ThemeVariant.HighContrast;
        Color frameColor = highContrast ? c.ColorBrandBackgroundHover : c.ColorCompoundBrandBackground;
        Color outside = highContrast ? c.ColorNeutralForeground1 : c.ColorNeutralStrokeAccessible;

        // A tint of the slow frame's red in both themes: the light one's border color is that red itself.
        Color lightRed =
            highContrast ? outside
            : theme.Variant == ThemeVariant.Dark ? c.ColorPaletteRedBorder2
            : c.ColorPaletteRedBackground2;
        var colors = new FrameBars.BarColors
        {
            Frame = frameColor,
            Outside = outside,
            SlowFrame = highContrast ? frameColor : c.ColorPaletteRedBackground3,
            SlowOutside = lightRed,
        };
        Rect bars = BarsIn(bounds);
        float interval = Interval;
        float axis = FrameBars.AxisOf(interval);

        // Only the bars in view.
        float from = ToolScreen.Untracked(_scroll.Offset).X;
        float to = from + ToolScreen.Untracked(_scroll.Viewport).Width;
        for (int i = 0; i < _count; i++)
        {
            float x = LeftOf(i);
            if (x + BarWidth <= from || x >= to)
            {
                continue;
            }

            ref readonly FrameRecord frame = ref _frames[i];
            if (frame.Number == _selected || frame.Number == _hovered)
            {
                context.FillRect(
                    bounds.X + x - 0.5f,
                    bounds.Y,
                    BarWidth,
                    bounds.Height,
                    frame.Number == _selected ? c.ColorNeutralForeground1 with { A = 0x50 } : c.ColorNeutralForeground1 with { A = 0x28 }
                );
            }

            FrameBars.Draw(context, new Rect(bounds.X + x, bars.Y, BarWidth - 1, bars.Height), axis, frame, colors);
            if (highContrast && frame.IsSlow)
            {
                context.FillRect(bounds.X + x, bars.Y + bars.Height + 2, BarWidth - 1, 3, c.ColorNeutralForeground1);
            }
        }

        if (interval > 0)
        {
            context.FillRect(bounds.X + from, bars.Y + (bars.Height / 2), to - from, 1, c.ColorNeutralForeground3);
        }

        if (HasText && IndexOf(_hovered) is >= 0 and var hovered && from < to)
        {
            _tip.SetText(LabelOf(_frames[hovered]));
            Size size = context.LayoutText(_tip, float.PositiveInfinity);
            float width = size.Width + 12;
            float x = Math.Clamp(LeftOf(hovered) + BarWidth + 4, from, MathF.Max(from, to - width));
            context.FillRect(
                bounds.X + x,
                bounds.Y,
                width,
                size.Height + 4,
                new Paint(c.ColorNeutralBackground1),
                new CornerRadii(3, 3, 3, 3),
                new Border(new BorderWidths(1, 1, 1, 1), c.ColorNeutralStroke1)
            );
            context.DrawText(_tip, bounds.X + x + 6, bounds.Y + 2, c.ColorNeutralForeground1);
        }
    }

    private void DrawAxis(DrawingContext context, Rect bounds)
    {
        if (!HasText || Interval is not (> 0 and var interval))
        {
            return;
        }

        Rect bars = BarsIn(bounds);
        _line.SetText(string.Create(CultureInfo.InvariantCulture, $"{interval:0.0} ms"));
        Size size = context.LayoutText(_line, float.PositiveInfinity);
        context.DrawText(
            _line,
            bounds.X + bounds.Width - size.Width - 6,
            bars.Y + (bars.Height / 2) - (size.Height / 2),
            ToolScreen.Untracked(_theme).Colors.ColorNeutralForeground3
        );
    }
}
