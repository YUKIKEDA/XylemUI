using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;

namespace XylemUI.E2E;

// The frames of text in a scale that moves each frame, as a pinch moves (row R13, design §5.0.3, "拡大が動く文字"), without a
// window: the hardware's device draws into a texture of 1,280 x 800 at 150 %. The text is the frames scene's (S8b's line, three times
// a line, 40 lines, at 16 px), in a scale about the top left from 1 to 4 and back. Four forms, one a process:
//   repeat        the frames scene's pinch: 61 scales, the same each 120 frames, drawn at the scale
//   repeat-steps  the same scales, drawn at the steps of 2^(1/4) above the scale (the window's motion)
//   drift         a scale that does not come back: the phase moves by an irrational step, so no two frames have the same scale
//   drift-steps   the same scales, at the steps
// Each frame is timed in stages: the build (the display list, the shaping, and ResolveGlyphs, which rasterizes the new glyphs), the
// renderer's draw (the atlas upload, the instances, the draw calls), and the GPU time (timestamp queries, read after a pixel read
// waits for the GPU). The report adds the glyphs rasterized, the evictions, and the atlas pages, in the timed frames, and for each
// timed frame its bytes and its new glyphs (frame_bytes_each, new_glyphs_each), which tell the frames that allocate.
internal static class PinchCost
{
    private const int Warm = 10;

    // About 1 / 123.6: the scale goes up and back in about 124 frames, 3 / 62 a frame, as the frames scene's 3 / 60.
    private static readonly double DriftStep = (Math.Sqrt(5) - 1) / 2 / 76.4;

    public static int Run(string form, int frames)
    {
        bool drift = form.StartsWith("drift", StringComparison.Ordinal);
        bool steps = form.EndsWith("-steps", StringComparison.Ordinal);
        if (form is not ("repeat" or "repeat-steps" or "drift" or "drift-steps"))
        {
            throw new ArgumentException($"Unknown form '{form}': repeat, repeat-steps, drift, or drift-steps.", nameof(form));
        }

        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("pinch-cost");
        report.Text("form", form);
        using var renderer = D3D11Renderer.CreateOffscreen(1280, 800, useWarp: false);
        renderer.StartMeasuringFrames();
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        Font font = Scene.ReadFont();
        var shaper = new TextShaper();
        TextLanguage japanese = TextLanguage.FromTag("ja");
        var list = new DisplayList();
        var motion = new ScaleMotion();
        var build = new List<double>(frames);
        var draw = new List<double>(frames);
        var gpu = new List<double>(frames);
        float[] zooms = new float[frames];
        double[] frameBytes = new double[frames];
        double[] newGlyphs = new double[frames];
        long bytes = 0;
        int rasterized = 0;
        int evicted = 0;
        int instances = 0;
        for (int frame = 0; frame < frames + Warm; frame++)
        {
            float zoom = drift ? Drift(frame) : Repeat(frame);
            int rasterizedBefore = atlas.RasterizeCount;
            int evictedBefore = atlas.EvictionCount;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            atlas.BeginFrame();
            list.Reset(1.5f);
            list.Motion = steps ? motion : null;
            motion.Begin(TimeSpan.FromSeconds(frame / 60.0));
            list.DrawingNode(default);
            list.PushTransform(Matrix3x2.CreateScale(zoom, new Vector2(60, 60)));
            for (int line = 0; line < 40; line++)
            {
                float x = 60;
                for (int k = 0; k < 3; k++)
                {
                    x += list.DrawText(shaper.Shape(font, Scene.Line, japanese), font, 16, atlas, x, 80 + (line * 20), Color.FromRgb(0xE8E8E8));
                }
            }

            list.Pop();
            list.ResolveGlyphs(atlas);
            motion.EndWindowBuild();
            long t1 = Stopwatch.GetTimestamp();
            renderer.Draw(list, Color.FromRgb(0x202020), atlas);
            long t2 = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            // A pixel read waits for the GPU; then the frame's queries are ready.
            _ = renderer.ReadPixel(0, 0);
            double gpuMs = 0;
            while (renderer.TryReadGpuMilliseconds(out double read))
            {
                gpuMs = read;
            }

            if (frame < Warm)
            {
                continue;
            }

            build.Add(Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds);
            draw.Add(Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds);
            gpu.Add(gpuMs);
            zooms[frame - Warm] = zoom;
            bytes += allocated;
            frameBytes[frame - Warm] = allocated;
            newGlyphs[frame - Warm] = atlas.RasterizeCount - rasterizedBefore;
            rasterized += atlas.RasterizeCount - rasterizedBefore;
            evicted += atlas.EvictionCount - evictedBefore;
            instances = list.GlyphCount;
        }

        var cpu = new List<double>(frames);
        for (int i = 0; i < build.Count; i++)
        {
            cpu.Add(build[i] + draw[i]);
        }

        report.Text("gpu", renderer.IsWarp ? "warp" : "hardware");
        report.Text("coverage", renderer.TextRendering.Coverage.ToString());
        report.Number("frames", frames);
        report.Number("scales", new HashSet<float>(zooms).Count);
        report.Number("glyph_instances", instances);
        report.Number("rasterized", rasterized);
        report.Number("evicted", evicted);
        report.Number("atlas_pages", atlas.GetPageCount(renderer.TextRendering.Coverage));
        report.Number("frame_bytes", bytes);
        report.Values("frame_bytes_each", frameBytes);
        report.Values("new_glyphs_each", newGlyphs);
        report.Series("cpu_frame_ms", cpu);
        report.Series("build_ms", build);
        report.Series("draw_ms", draw);
        report.Series("gpu_ms", gpu);
        return 0;
    }

    // The frames scene's scale (Scene.BuildPinch): 1 to 4 in 60 frames and back in 60.
    private static float Repeat(int frame)
    {
        int phase = frame % 120;
        return 1 + (3f * (phase < 60 ? phase : 120 - phase) / 60);
    }

    private static float Drift(int frame)
    {
        double u = (frame * DriftStep) % 1;
        return 1 + (float)(3 * (u < 0.5 ? 2 * u : 2 - (2 * u)));
    }
}
