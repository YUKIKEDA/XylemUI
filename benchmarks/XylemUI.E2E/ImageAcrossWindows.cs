using System.Globalization;
using System.Text;
using XylemUI.Imaging;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using static XylemUI.Elements;

namespace XylemUI.E2E;

// image-across-windows [report]: the app's one cache of images in real windows on the GPU (row RP1, design §2.7, "別の窓へ移す時").
// XylemApp.Run opens two windows that show one picture (green); the first shows a second one (red) too. In turn, about 6 s in all:
//   open    both drew: two decodes, two uploads, and two textures for both windows
//   move    the red picture goes from the first window to the second: nothing is decoded or uploaded
//   reopen  the first window closes, and a third opens with both pictures: nothing is decoded or uploaded
//   loss    the event of a lost device rings (DeviceLossFaults: the device itself is not touched), and the recovery makes a new
//           device: each picture is decoded and uploaded once more, for both windows
// Each step reads the decodes, the uploads and the textures the renderers made so far, the textures on the device, and the pixel in
// the middle of each picture's place in each window, from the frame before its present. It writes them as text to <report>, when
// given, and as one JSON line, and returns 1 when a figure is not the expected one. The pixels come from the developer tools' capture,
// which a publish leaves out: publish with -p:XylemUIDevToolsSupport=true.
internal static class ImageAcrossWindows
{
    private const int Side = 96;

    // The bytes of the two sources: an image made from the same array is the same source.
    private static readonly byte[] Shared = [0];
    private static readonly byte[] Moving = [1];

    private static readonly Color Back = Color.FromRgb(0x202020);
    private static readonly Color Green = Color.FromRgb(0x20C040);
    private static readonly Color Red = Color.FromRgb(0xD02030);

    public static int Run(string? path)
    {
        if (!DevToolsSupport.IsSupported)
        {
            throw new InvalidOperationException("Publish with -p:XylemUIDevToolsSupport=true: the scene reads the windows' pixels.");
        }

        // The source's one byte says which picture it is.
        ImageDecodeQueue.DecodeForTests = static (source, _, _) => Picture(source.Read()!.Value.Span[0] == 0 ? Green : Red);
        var lines = new StringBuilder();
        bool fine = true;
        Exception? error = null;
        int code = StaThread.Run(() =>
            XylemApp.Run(() =>
            {
                Signal<bool> moved = Signal.Create(false);
                WindowHandle first = XylemApp.OpenWindow(() => Root(moved, whenMoved: false), Options("first", 80));
                WindowHandle second = XylemApp.OpenWindow(() => Root(moved, whenMoved: true), Options("second", 420));
                _ = Drive(moved, first, second);
            })
        );
        ImageDecodeQueue.DecodeForTests = null;
        string text = lines.ToString();
        Save();
        Console.Error.Write(text);
        using (var report = new Report("image-across-windows"))
        {
            report.Number("fine", fine && error is null ? 1 : 0);
            report.Text("report", text);
        }

        return code != 0 ? code
            : fine && error is null ? 0
            : 1;

        // After each step too, so that a run that is ended from outside leaves what it saw.
        void Save()
        {
            if (path is not null)
            {
                File.WriteAllText(path, lines.ToString());
            }
        }

        async Task Drive(Signal<bool> moved, WindowHandle first, WindowHandle second)
        {
            try
            {
                D3D11SharedDevice device = RendererOf(first).Shared!;
                AppImageCache cache = first.Core.UiWindow.CachedImages;
                _ = lines.AppendLine(CultureInfo.InvariantCulture, $"device: {(RendererOf(first).IsWarp ? "WARP" : "hardware")}");
                _ = lines.AppendLine(CultureInfo.InvariantCulture, $"one device: {ReferenceEquals(device, RendererOf(second).Shared)}");
                await Task.Delay(1_000);
                int gone = 0;
                await Step("open", (2, 2, 2, 2), [(first, Green, Red), (second, Green, Back)]);
                moved.Set(true);
                await Task.Delay(500);
                await Step("move", (2, 2, 2, 2), [(first, Green, Back), (second, Green, Red)]);

                D3D11Renderer closed = RendererOf(first);
                gone = closed.ImageUploads;
                int goneMade = closed.ImageTexturesMade;
                first.Close();
                WindowHandle third = XylemApp.OpenWindow(() => Root(moved, whenMoved: true), Options("third", 80));
                await Task.Delay(1_000);
                await Step("reopen", (2, 2, 2, 2), [(second, Green, Red), (third, Green, Red)], goneMade);

                DeviceLossFaults.RingLossEvent(device);
                await Task.Delay(2_500);
                await Step("loss", (4, 4, 4, 2), [(second, Green, Red), (third, Green, Red)], goneMade);
                bool recovered = device.Recoveries == 1 && !device.IsLost && RendererOf(second).IsWarp == RendererOf(third).IsWarp;
                fine &= recovered;
                _ = lines.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"devices made again: {device.Recoveries}, now {(RendererOf(second).IsWarp ? "WARP" : "hardware")} {(recovered ? "ok" : "WRONG")}"
                );

                async Task Step(
                    string name,
                    (int Decodes, int Uploads, int Made, int Textures) expected,
                    (WindowHandle Window, Color Top, Color Bottom)[] windows,
                    int madeByClosed = 0
                )
                {
                    (int Decodes, int Uploads, int Made, int Textures) now = (
                        cache.Decodes,
                        gone + windows.Sum(window => RendererOf(window.Window).ImageUploads),
                        madeByClosed + windows.Sum(window => RendererOf(window.Window).ImageTexturesMade),
                        RendererOf(windows[0].Window).ImageTextureCount
                    );
                    fine &= now == expected;
                    _ = lines.AppendLine(
                        CultureInfo.InvariantCulture,
                        $"{name}: decodes {now.Decodes}, uploads {now.Uploads}, textures made {now.Made}, textures on the device {now.Textures} {(now == expected ? "ok" : $"WRONG, expected {expected}")}"
                    );
                    foreach ((WindowHandle window, Color top, Color bottom) in windows)
                    {
                        Save();
                        (Color atTop, Color atBottom) = await Pixels(window);
                        bool right = atTop == top && atBottom == bottom;
                        fine &= right;
                        _ = lines.AppendLine(
                            CultureInfo.InvariantCulture,
                            $"  window at {window.Placement.Position.X}: top {Hex(atTop)}, bottom {Hex(atBottom)} {(right ? "ok" : $"WRONG, expected {Hex(top)} and {Hex(bottom)}")}"
                        );
                    }
                }
            }
            catch (Exception exception)
            {
                error = exception;
                _ = lines.AppendLine(exception.ToString());
            }

            _ = XylemApp.Quit();
        }
    }

    private static WindowOptions Options(string title, int x) =>
        new($"XylemUI E2E image-across-windows {title}", 300, 260) { Position = new ScreenPoint(x, 80) };

    // The green picture at the top, and under it the red one in the window that has it.
    private static Element Root(Signal<bool> moved, bool whenMoved) =>
        Column(
                Image(ImageSource.FromBytes(Shared)).Width(Side).Height(Side),
                Show(Computed.Create(() => moved.Get() == whenMoved), () => Image(ImageSource.FromBytes(Moving)).Width(Side).Height(Side))
            )
            .WidthFraction(1)
            .HeightFraction(1)
            .Background(new Paint(Back));

    private static D3D11Renderer RendererOf(WindowHandle window) => ((Win32PlatformWindow)window.Core.Window).Renderer;

    private static Task<(Color Top, Color Bottom)> Pixels(WindowHandle window)
    {
        var done = new TaskCompletionSource<(Color, Color)>(TaskCreationOptions.RunContinuationsAsynchronously);
        float scale = RendererOf(window).Width / 300f;
        window.Core.Frames.CaptureNextFrame(
            (pixels, width, _) =>
            {
                int x = (int)(Side / 2 * scale);
                done.SetResult(pixels is null ? default : (pixels[(x * width) + x], pixels[((int)(Side * 1.5f * scale) * width) + x]));
            }
        );
        return done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static ImageResult Picture(Color color)
    {
        byte[] pixels = new byte[Side * Side * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (color.B, color.G, color.R, 255);
        }

        return new ImageResult(pixels, Side, Side);
    }

    private static string Hex(Color color) => string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
}
