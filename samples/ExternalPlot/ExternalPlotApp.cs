using System.Globalization;
using XylemUI;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace ExternalPlot;

/// <summary>
/// An app that draws a plot with its own D3D11 device and shows it in an <see cref="ExternalSurfaceView"/> (design §5.0.5, row XS1).
/// It draws in a <see cref="FrameCallback"/>, on the UI thread, and only when the range, the size, or the scale changed. A drag moves
/// the plot, the wheel zooms at the pointer, the arrow keys move, + and - zoom, and Home goes back; the button above the plot does too.
/// </summary>
public static class ExternalPlotApp
{
    /// <summary>
    /// The range shown first, and after a reset.
    /// </summary>
    public static readonly PlotRange Start = new(0, -2, 20, 4);

    /// <summary>
    /// Gets the color of the curve.
    /// </summary>
    public static Color Curve { get; } = Color.FromRgb(0x4CC2FF);

    /// <summary>
    /// Gets the color behind the curve.
    /// </summary>
    public static Color Paper { get; } = Color.FromRgb(0x1F1F1F);

    /// <summary>
    /// The function plotted.
    /// </summary>
    /// <param name="x">The x.</param>
    /// <returns>The y.</returns>
    public static double ValueAt(double x) => Math.Sin(x) + (0.5 * Math.Sin((3 * x) + 1));

    /// <summary>
    /// Makes the root: the range in words, the plot with a ring while it has the focus, and a button over the plot's corner.
    /// </summary>
    /// <returns>The root.</returns>
    public static Element Root()
    {
        Signal<PlotRange> range = Signal.Create(Start);
        Element plot = Plot(range).FlexGrow(1);
        return Column(
                Text(() => Words(range.Get())).Foreground(Color.FromRgb(0xFFFFFF)).Padding(8),
                Row(
                        plot,
                        Show(plot.IsFocused(), Ring),
                        Button("Reset", () => range.Set(Start))
                            .Padding(8, 4)
                            .Background(Color.FromRgb(0x3A3A3A))
                            .Foreground(Color.FromRgb(0xFFFFFF))
                            .CornerRadius(4)
                            .Absolute(top: 8, right: 8)
                    )
                    .FlexGrow(1)
            )
            .WidthFraction(1)
            .HeightFraction(1)
            .Background(Color.FromRgb(0x2B2B2B));
    }

    // Over the plot, whose picture fills its box; the pointer goes through it.
    private static Element Ring() => Box().Absolute(0, 0, 0, 0).Border(2, Color.FromRgb(0xFFFFFF)).HitTestVisible(false);

    private static string Words(PlotRange range) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"x {range.Left:F2} to {range.Left + range.Width:F2}, y {range.Bottom:F2} to {range.Bottom + range.Height:F2}"
        );

    private static Element Plot(Signal<PlotRange> range)
    {
        var surface = new ExternalSurface();
        PlotRenderer? renderer = null;
        FrameCallback draw = null!;
        draw = new FrameCallback(_ =>
        {
            // A surface not laid out yet has no size, and a test that draws nothing has no adapter.
            ExternalSurfaceSize size = surface.SizeNow;
            if (size.Width == 0 || size.Height == 0 || surface.AdapterLuid == 0)
            {
                return;
            }

            renderer ??= new PlotRenderer(surface);
            try
            {
                if (!renderer.TryDraw(range.Get(), size))
                {
                    // XylemUI still copies from the textures: the UI thread does not wait, and draws on the next frame.
                    draw.RequestNext();
                }
            }
            catch (InvalidOperationException) when (renderer.IsDeviceLost)
            {
                // XylemUI's device is lost too, and Lost follows.
            }
        });

        // One picture for each change, however many come before a frame. While the window is hidden no frame runs and nothing is drawn.
        _ = Effect.Create(() =>
        {
            _ = range.Get();
            _ = surface.Size.Get();
            draw.RequestNext();
        });

        // The device and its textures are gone, and the adapter may be another one: make them again at the next picture.
        surface.Lost += () =>
        {
            renderer?.Dispose();
            renderer = null;
            draw.RequestNext();
        };

        // The app stops drawing before it closes the surface.
        Scope.OnCleanup(() =>
        {
            draw.Dispose();
            surface.Dispose();
            renderer?.Dispose();
        });

        Element view = ExternalSurfaceView(surface, new ExternalSurfaceOptions { Interactive = true, Label = "Plot of sin x + 0.5 sin(3x + 1)" });
        TakeInput(view, surface, range);
        return view;
    }

    private static void TakeInput(Element view, ExternalSurface surface, Signal<PlotRange> range)
    {
        // The events' positions are in logical pixels; the surface's size is in physical ones.
        (double Width, double Height) Box() => (surface.SizeNow.Width / surface.SizeNow.Scale, surface.SizeNow.Height / surface.SizeNow.Scale);

        bool dragging = false;
        System.Numerics.Vector2 last = default;
        _ = view.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
            {
                if (e.Button == PointerButton.Left)
                {
                    (dragging, last) = (true, e.LocalPosition);
                }
            })
            .On(PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) =>
            {
                (double width, double height) = Box();
                if (dragging && width > 0 && height > 0)
                {
                    // The press keeps the pointer, so the moves outside the plot come here too.
                    System.Numerics.Vector2 by = e.LocalPosition - last;
                    last = e.LocalPosition;
                    range.Set(range.Get().Moved(by.X / width, by.Y / height));
                }
            })
            .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent _) => dragging = false)
            .On(PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => dragging = false)
            .On(PointerEventKind.Wheel, EventPhase.Bubble, (in PointerEvent e) =>
            {
                (double width, double height) = Box();
                if (width > 0 && height > 0)
                {
                    // A scroll container around the plot would scroll with what is left of the wheel.
                    range.Set(range.Get().Zoomed(Math.Pow(1.002, e.WheelDelta.Y), e.LocalPosition.X / width, e.LocalPosition.Y / height));
                    e.StopPropagation();
                }
            })
            .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
            {
                PlotRange now = range.Get();
                PlotRange? next = e.Key switch
                {
                    Key.Left => now.Moved(0.1, 0),
                    Key.Right => now.Moved(-0.1, 0),
                    Key.Up => now.Moved(0, 0.1),
                    Key.Down => now.Moved(0, -0.1),
                    Key.OemPlus or Key.Add => now.Zoomed(0.8, 0.5, 0.5),
                    Key.OemMinus or Key.Subtract => now.Zoomed(1.25, 0.5, 0.5),
                    Key.Home => Start,
                    _ => null,
                };
                if (next is { } to)
                {
                    range.Set(to);
                    e.StopPropagation();
                }
            });
    }
}
