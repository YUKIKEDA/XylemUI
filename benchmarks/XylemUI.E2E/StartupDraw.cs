using System.Diagnostics;
using System.Text.Json;
using XylemUI.Rendering.D3D11;

namespace XylemUI.E2E;

// The start without a window (Issue #1951): launches this executable as `startup-draw-child`, one after another, and measures from
// just before the process is created to the moment the GPU has drawn the first frame, a rectangle in a texture on the hardware's
// device, and a pixel of it is read back. Then the second frame, which is the first with a clip.
internal static class StartupDraw
{
    private const int Side = 256;

    public static int Launch(int runs)
    {
        string exe = Environment.ProcessPath!;
        var toMain = new List<double>();
        var renderer = new List<double>();
        var toFirst = new List<double>();
        var firstInClip = new List<double>();
        for (int i = 0; i < runs; i++)
        {
            long launched = Stopwatch.GetTimestamp();
            using JsonDocument child = Startup.RunChild(exe, "startup-draw-child");
            JsonElement root = child.RootElement;
            long made = root.GetProperty("renderer_qpc").GetInt64();
            long main = root.GetProperty("main_qpc").GetInt64();
            long first = root.GetProperty("first_frame_qpc").GetInt64();
            toMain.Add(Stopwatch.GetElapsedTime(launched, main).TotalMilliseconds);
            renderer.Add(Stopwatch.GetElapsedTime(main, made).TotalMilliseconds);
            toFirst.Add(Stopwatch.GetElapsedTime(launched, first).TotalMilliseconds);
            firstInClip.Add(Stopwatch.GetElapsedTime(first, root.GetProperty("first_clip_qpc").GetInt64()).TotalMilliseconds);
        }

        using var report = new Report("startup-draw");
        report.Series("launch_to_main_ms", toMain);
        report.Series("main_to_renderer_ms", renderer);
        report.Series("launch_to_first_frame_ms", toFirst);
        report.Series("first_frame_in_a_clip_ms", firstInClip);
        report.Number("exe_bytes", new FileInfo(exe).Length);
        return 0;
    }

    public static int Child()
    {
        long main = Stopwatch.GetTimestamp();
        UiThread.Initialize();
        using var renderer = D3D11Renderer.CreateOffscreen(Side, Side, useWarp: false);
        long made = Stopwatch.GetTimestamp();
        var color = Color.FromRgb(0x2040CC);
        var list = new DisplayList();
        list.FillRect(8, 8, 64, 64, color);
        long first = Draw(renderer, list, color);

        list.Reset();
        list.PushClip(8, 8, 64, 64, new CornerRadii(8));
        list.FillRect(0, 0, 128, 128, color);
        list.Pop();
        long clip = Draw(renderer, list, color);

        using var report = new Report("startup-draw-child");
        report.Number("main_qpc", main);
        report.Number("renderer_qpc", made);
        report.Number("first_frame_qpc", first);
        report.Number("first_clip_qpc", clip);
        return 0;
    }

    // Reading a pixel back waits for the GPU.
    private static long Draw(D3D11Renderer renderer, DisplayList list, Color color)
    {
        renderer.Draw(list, Color.FromRgb(0x202020));
        return renderer.ReadPixel(40, 40) == color
            ? Stopwatch.GetTimestamp()
            : throw new InvalidOperationException("The frame does not hold the rectangle.");
    }
}
