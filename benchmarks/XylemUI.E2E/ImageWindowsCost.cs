using System.Diagnostics;
using XylemUI.Imaging;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The images of an app with two windows (row RP1, design §2.7, "別の窓へ移す時"), with no window on the screen:
//   image-windows [frames]             two windows that show the same 100 images of 64 x 64 at 32 x 32, painted again in turn: the CPU
//                                      time of each window's frame and its bytes, the decodes, and the textures
//   image-renderers [frames] [--warp]  the CPU time of D3D11Renderer.Draw offscreen, on the hardware unless --warp: 100 boxes, then
//                                      100 images on one renderer, then the same images on two renderers of one device in turn, with
//                                      the uploads and the textures made. Each frame is waited for outside the time (one pixel read)
internal static class ImageWindowsCost
{
    private const int Warm = 10;

    // The images put in each cache.
    private static readonly Dictionary<TextureCache, ImageHandle[]> Added = [];

    public static int Windows(int frames)
    {
        UiThread.Initialize();
        ImageDecodeQueue.DecodeForTests = static (_, _, _) => new ImageResult(new byte[64 * 64 * 4], 64, 64);
        using var report = new Report("image-windows");
        UiTree[] trees = Trees();

        // Made once: two sources are the same image when they are of the same array.
        ImageSource[] sources = [.. Enumerable.Range(0, 100).Select(static i => ImageSource.FromBytes(new byte[] { (byte)i }))];
        var windows = new WindowFrames[trees.Length];
        var grids = new NodeHandle[trees.Length];
        using var atlas = new GlyphAtlas(static () => new Platform.Windows.DirectWriteGlyphRasterizer());
        for (int i = 0; i < trees.Length; i++)
        {
            UiTree tree = trees[i];
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            windows[i] = new WindowFrames(tree, root, new ImageCost.TakingTarget(), atlas, new ImageCost.HeldFrames(), default);
            NodeHandle grid = default;
            UiTree.Current = tree;
            try
            {
                _ = Scope.Create(() => tree.AppendChild(root, grid = ImageCost.Grid(images: true, sources).Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            grids[i] = grid;
            windows[i].Resize(new Size(420, 420), 1);
        }

        var times = new List<double>(frames * trees.Length);
        long bytes = 0;
        for (int frame = -Warm; frame < frames; frame++)
        {
            if (frame == 0)
            {
                ImageCost.EndBackgroundGc();
            }

            for (int i = 0; i < trees.Length; i++)
            {
                long b0 = GC.GetTotalAllocatedBytes(precise: true);
                Invalidation.Invalidate(trees[i], grids[i], ChangeKind.Color);
                long start = Stopwatch.GetTimestamp();
                windows[i].RunFrame();
                long ticks = Stopwatch.GetTimestamp();
                long b1 = GC.GetTotalAllocatedBytes(precise: true);
                if (frame >= 0)
                {
                    times.Add(Stopwatch.GetElapsedTime(start, ticks).TotalMilliseconds);
                    bytes += b1 - b0;
                }
            }
        }

        report.Series("frame_ms", times);
        report.Number("bytes", bytes);
        HashSet<TextureCache> caches = [.. trees.Select(static tree => tree.MainWindow.Images)];
        report.Number("caches", caches.Count);
        int textures = caches.Sum(static cache => cache.Count);
        report.Number("textures", textures);
        ImageDecodeQueue.DecodeForTests = null;

        // The scene is not the one it says it is when the two windows do not share one cache and its 100 images.
        return caches.Count == 1 && textures == 100 ? 0 : 1;
    }

    public static int Renderers(int frames, bool warp)
    {
        UiThread.Initialize();
        using var report = new Report("image-renderers");
        using var device = new D3D11SharedDevice(warp);
        using D3D11Renderer first = device.CreateRenderer(0, 420, 420, composed: false);
        using D3D11Renderer second = device.CreateRenderer(0, 420, 420, composed: false);
        report.Text("gpu", first.IsWarp ? "warp" : "hardware");

        var none = new TextureCache();
        DisplayList boxes = new();
        for (int i = 0; i < 100; i++)
        {
            boxes.FillRect((i % 10) * 34, i / 10 * 34, 32, 32, Color.FromRgb(0x3366CC));
        }

        Measure(report, "boxes", frames, [(first, boxes, none)]);
        TextureCache[] caches = Caches();
        DisplayList[] lists = [.. caches.Select(Images)];
        Measure(report, "one", frames, [(first, lists[0], caches[0])]);
        Measure(report, "two", frames, [(first, lists[0], caches[0]), (second, lists[1], caches[1])]);
        report.Number("uploads", first.ImageUploads + second.ImageUploads);
        report.Number("textures_made", first.ImageTexturesMade + second.ImageTexturesMade);
        return 0;
    }

    // The trees of an app's two windows, which share the app's cache of images.
    private static UiTree[] Trees()
    {
        var images = new AppImageCache();
        return [new UiTree(images: images), new UiTree(images: images)];
    }

    // The textures of an app's two windows: one table.
    private static TextureCache[] Caches()
    {
        var images = new TextureCache();
        return [images, images];
    }

    private static DisplayList Images(TextureCache cache)
    {
        var list = new DisplayList();
        for (int i = 0; i < 100; i++)
        {
            ImageHandle image = Handles(cache)[i];
            list.DrawImage((i % 10) * 34, i / 10 * 34, 32, 32, image, new System.Numerics.Vector4(0, 0, 64, 64));
        }

        return list;
    }

    private static ImageHandle[] Handles(TextureCache cache)
    {
        if (!Added.TryGetValue(cache, out ImageHandle[]? handles))
        {
            handles = [.. Enumerable.Range(0, 100).Select(i => cache.Add(64, 64, Pixels(i)))];
            Added.Add(cache, handles);
        }

        return handles;
    }

    private static byte[] Pixels(int seed)
    {
        byte[] pixels = new byte[64 * 64 * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (i & 3) == 3 ? (byte)255 : (byte)((i * 7) + seed);
        }

        return pixels;
    }

    private static void Measure(Report report, string name, int frames, (D3D11Renderer Renderer, DisplayList List, TextureCache Images)[] windows)
    {
        var times = new List<double>(frames * windows.Length);
        for (int frame = -Warm; frame < frames; frame++)
        {
            foreach ((D3D11Renderer renderer, DisplayList list, TextureCache images) in windows)
            {
                long start = Stopwatch.GetTimestamp();
                renderer.Draw([list], default, null, images);
                long end = Stopwatch.GetTimestamp();
                if (frame >= 0)
                {
                    times.Add(Stopwatch.GetElapsedTime(start, end).TotalMilliseconds);
                }

                _ = renderer.ReadPixel(0, 0);
            }
        }

        report.Series($"{name}_draw_ms", times);
    }
}
