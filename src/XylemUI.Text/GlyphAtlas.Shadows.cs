using System.Runtime.InteropServices;

namespace XylemUI.Text;

// The images of glyphs blurred for text shadows (design §4.8, roadmap row T14). They are kept on the grayscale pages, in the same
// plots as the glyphs of text, and evicted with them.
public sealed partial class GlyphAtlas
{
    // Made with the first shadow, so that an atlas without shadows holds one reference more.
    private Shadows? _shadows;

    /// <summary>
    /// Returns whether the image of a glyph's shadow is in the atlas without making it, and if so its region, marking it used in the
    /// current frame, as <see cref="Lookup"/> does for a glyph.
    /// </summary>
    /// <param name="key">The glyph and its blur.</param>
    /// <param name="glyph">The image when it is found.</param>
    /// <returns>Whether it was found, missing, or refused in the current frame (no room, or a glyph larger than a plot).</returns>
    /// <exception cref="ArgumentException">The glyph's key is not valid, or is not in grayscale.</exception>
    internal GlyphLookup LookupShadow(in ShadowKey key, out ShadowGlyph glyph)
    {
        Validate(key.Glyph);
        if (key.Glyph.Coverage != GlyphCoverage.Gray)
        {
            throw new ArgumentException("The image of a glyph's shadow is made from its grayscale coverage.", nameof(key));
        }

        glyph = default;
        if (_shadows is not { } shadows)
        {
            return GlyphLookup.Missing;
        }

        if (shadows.Glyphs.TryGetValue(key, out (ShadowGlyph Glyph, int Plot) cached))
        {
            if (cached.Plot == ColorGlyph)
            {
                return LookupShadow(OnWholePixel(key), out glyph);
            }

            if (cached.Plot >= 0)
            {
                _gray.PlotAt(cached.Plot).LastUsedFrame = Frame;
            }

            glyph = cached.Glyph;
            return GlyphLookup.Found;
        }

        return shadows.IsRefused(key, Frame) ? GlyphLookup.Refused : GlyphLookup.Missing;
    }

    /// <summary>
    /// Returns the images of the shadows of many glyphs, making together the ones not in the atlas, in the steps and on the threads of
    /// <see cref="GetMany"/>.
    /// </summary>
    /// <param name="requests">The glyphs and their blurs.</param>
    /// <param name="glyphs">The images, one for each request; the default value for one that is not found.</param>
    /// <param name="found">Whether each is in the atlas: <see langword="false"/> for a glyph larger than a plot, or with no room.</param>
    /// <exception cref="ArgumentException">A key is not valid, or a span is shorter than <paramref name="requests"/>.</exception>
    /// <exception cref="InvalidOperationException">A rasterizer could not draw a glyph.</exception>
    /// <exception cref="ObjectDisposedException">A font was disposed and its glyph is not in the atlas, or the atlas was disposed.</exception>
    internal void GetManyShadows(ReadOnlySpan<ShadowKey> requests, Span<ShadowGlyph> glyphs, Span<bool> found)
    {
        ObjectDisposedException.ThrowIf(_batch.Disposed, this);
        if (glyphs.Length < requests.Length || found.Length < requests.Length)
        {
            throw new ArgumentException("The spans for the results are shorter than the requests.", nameof(glyphs));
        }

        Shadows shadows = _shadows ??= new Shadows(this);
        shadows.ItemCount = 0;
        for (int i = 0; i < requests.Length; i++)
        {
            GlyphLookup lookup = LookupShadow(requests[i], out glyphs[i]);
            found[i] = lookup == GlyphLookup.Found;
            if (lookup == GlyphLookup.Missing)
            {
                if (shadows.ItemCount == shadows.Items.Length)
                {
                    Array.Resize(ref shadows.Items, shadows.Items.Length * 2);
                }

                shadows.Items[shadows.ItemCount++] = new ShadowItem { Request = i, Key = requests[i] };
            }
        }

        if (shadows.ItemCount == 0)
        {
            return;
        }

        GlyphWorkers? workers = shadows.ItemCount >= _batch.ParallelFrom ? Workers() : null;
        shadows.ReserveThreads(workers?.Count ?? 1);
        Run(workers, shadows.MeasureStep);
        bool rasterize = false;
        foreach (ref ShadowItem item in shadows.Items.AsSpan(0, shadows.ItemCount))
        {
            rasterize |= PlaceShadow(shadows, ref item, out glyphs[item.Request], out found[item.Request]);
        }

        if (!rasterize)
        {
            return;
        }

        try
        {
            Run(workers, shadows.BlurStep);
        }
        catch
        {
            // As in GetMany: an image that was not made must not stay cached over the old pixels of its region.
            foreach (ref ShadowItem item in shadows.Items.AsSpan(0, shadows.ItemCount))
            {
                if (item.Page is not null)
                {
                    _ = shadows.Glyphs.Remove(item.Final);
                    _ = _gray.PlotAt(item.Plot).Shadows!.Remove(item.Final);
                }
            }

            throw;
        }
    }

    // The key of the one image a color glyph's shadow has while it is not shrunk: a color glyph has no subpixel steps.
    private static ShadowKey OnWholePixel(in ShadowKey key) => key with { Glyph = key.Glyph with { SubpixelX = 0 } };

    // Step 1 on one thread, as MeasureWork: the box of each glyph's ink, and the size of its image. A color glyph's shadow is made from
    // the alpha of its color image, which its layers in the text's color do not change.
    private void MeasureShadows(int worker)
    {
        Shadows shadows = _shadows!;
        IGlyphRasterizer rasterizer = _batch.Rasterizers[worker];
        for (int i = worker; i < shadows.ItemCount; i += shadows.Threads)
        {
            ref ShadowItem item = ref shadows.Items[i];
            item.Final = item.Key;
            item.Ink = item.Key.Glyph;
            item.Box = rasterizer.Measure(item.Ink);
            item.IsColor = item.Box.IsColor;
            if (item.IsColor)
            {
                item.Final = OnWholePixel(item.Key);
                item.Ink = ColorKeyOf(item.Ink, item.Box.UsesTextColor, OpaqueBlack);
                item.Box = rasterizer.Measure(item.Ink);
            }

            // A glyph too large to be drawn has no shadow either (roadmap row T3).
            int limit = PlotSize - (2 * Padding);
            item.TooLarge = item.Box.Width > limit || item.Box.Height > limit;
            item.IsEmpty = item.Box.Width == 0 || item.Box.Height == 0;
            if (!item.TooLarge && !item.IsEmpty)
            {
                item.Image = GlyphBlur.ImageOf(item.Box, item.Key.Blur, limit, out item.Reduction);
            }
        }
    }

    // Step 3 on one thread, as RasterizeWork: the glyph is drawn into the thread's buffer, blurred, and written into its region.
    private void BlurShadows(int worker)
    {
        Shadows shadows = _shadows!;
        IGlyphRasterizer rasterizer = _batch.Rasterizers[worker];
        GlyphBlur.Buffers buffers = shadows.Buffers[worker];
        for (int i = worker; i < shadows.ItemCount; i += shadows.Threads)
        {
            ref ShadowItem item = ref shadows.Items[i];
            if (item.Page is null)
            {
                continue;
            }

            int pixels = item.Box.Width * item.Box.Height;
            int bytes = BytesPerPixel(item.Ink.Coverage);
            Span<byte> ink = buffers.ReserveInk(pixels * bytes);
            rasterizer.Rasterize(item.Ink, ink, item.Box.Width * bytes);
            if (item.IsColor)
            {
                for (int p = 0; p < pixels; p++)
                {
                    ink[p] = ink[(p * bytes) + 3];
                }
            }

            GlyphBlur.Write(
                ink[..pixels],
                item.Box,
                item.Key.Blur,
                item.Reduction,
                item.Image,
                item.Page.AsSpan(item.Start, item.Length),
                _gray.Side,
                buffers
            );
        }
    }

    // Step 2 for one item, on the calling thread, as Place. Returns whether the item is to be blurred in step 3.
    private bool PlaceShadow(Shadows shadows, ref ShadowItem item, out ShadowGlyph glyph, out bool found)
    {
        item.Page = null;
        glyph = default;
        found = false;
        ShadowKey key = item.Final;
        if (key != item.Key && shadows.Glyphs.TryAdd(item.Key, (default, ColorGlyph)))
        {
            _plotless++;
        }

        if (shadows.Glyphs.TryGetValue(key, out (ShadowGlyph Glyph, int Plot) cached))
        {
            if (cached.Plot >= 0)
            {
                _gray.PlotAt(cached.Plot).LastUsedFrame = Frame;
            }

            glyph = cached.Glyph;
            found = true;
            return false;
        }

        if (shadows.IsRefused(key, Frame))
        {
            return false;
        }

        RasterizeCount++;
        if (item.IsEmpty)
        {
            shadows.Glyphs.Add(key, (default, -1));
            _plotless++;
            found = true;
            return false;
        }

        if (item.TooLarge)
        {
            shadows.Refuse(key, Frame);
            return false;
        }

        GlyphBox image = item.Image;
        int plotIndex = _gray.FindRoom(image.Width, image.Height, out int x, out int y);
        if (plotIndex < 0)
        {
            RefusedCount++;
            shadows.Refuse(key, Frame);
            return false;
        }

        ref Plot plot = ref _gray.PlotAt(plotIndex);
        item.Start = (y * _gray.Side) + x;
        item.Length = ((image.Height - 1) * _gray.Side) + image.Width;
        item.Page = _gray.Pixels[plot.Page];
        item.Plot = plotIndex;
        plot.LastUsedFrame = Frame;
        (plot.Shadows ??= []).Add(key);
        glyph = new ShadowGlyph(new AtlasGlyph(plot.Page, x, y, image.Width, image.Height, image.Left, image.Top), item.Reduction, item.IsColor);
        shadows.Glyphs.Add(key, (glyph, plotIndex));
        _dirty.Add(new AtlasRegion(plot.Page, x, y, image.Width, image.Height, GlyphCoverage.Gray));
        found = true;
        return true;
    }

    // Forgets the glyphs and the shadows a plot holds, before it is emptied or its page is dropped.
    private void ForgetGlyphsOf(in Plot plot)
    {
        foreach (GlyphKey key in CollectionsMarshal.AsSpan(plot.Keys))
        {
            _ = _glyphs.Remove(key);
        }

        if (plot.Shadows is null)
        {
            return;
        }

        foreach (ShadowKey key in CollectionsMarshal.AsSpan(plot.Shadows))
        {
            _ = _shadows!.Glyphs.Remove(key);
        }
    }

    // The images of shadows and where they are (Plot -1 for a glyph with no ink, ColorGlyph for a subpixel step of a color glyph, which
    // stands for its image on a whole pixel), the ones refused in frame RefusedFrame, and the new ones of the current GetManyShadows
    // call, partitioned over the threads by index as the glyphs of a Batch are.
    private sealed class Shadows
    {
        public readonly Dictionary<ShadowKey, (ShadowGlyph Glyph, int Plot)> Glyphs = [];
        public readonly Action<int> MeasureStep;
        public readonly Action<int> BlurStep;
        public ShadowItem[] Items = new ShadowItem[64];
        public int ItemCount;
        private readonly HashSet<ShadowKey> _refused = [];
        private long _refusedFrame;

        public Shadows(GlyphAtlas atlas)
        {
            MeasureStep = atlas.MeasureShadows;
            BlurStep = atlas.BlurShadows;
        }

        public int Threads { get; private set; }

        public GlyphBlur.Buffers[] Buffers { get; private set; } = [];

        public void ReserveThreads(int threads)
        {
            Threads = threads;
            if (Buffers.Length < threads)
            {
                GlyphBlur.Buffers[] kept = Buffers;
                Buffers = new GlyphBlur.Buffers[threads];
                for (int i = 0; i < threads; i++)
                {
                    Buffers[i] = i < kept.Length ? kept[i] : new GlyphBlur.Buffers();
                }
            }
        }

        public bool IsRefused(in ShadowKey key, long frame) => _refusedFrame == frame && _refused.Contains(key);

        public void Refuse(in ShadowKey key, long frame)
        {
            if (_refusedFrame != frame)
            {
                _refused.Clear();
                _refusedFrame = frame;
            }

            _ = _refused.Add(key);
        }
    }

    // A new image of a GetManyShadows call: its request and key, the key it is kept under, the glyph its ink is drawn from and its box,
    // the size of the image, and the region step 2 took.
    private struct ShadowItem
    {
        public int Request;
        public ShadowKey Key;
        public ShadowKey Final;
        public GlyphKey Ink;
        public GlyphBox Box;
        public bool IsColor;
        public bool IsEmpty;
        public bool TooLarge;
        public GlyphBox Image;
        public int Reduction;
        public byte[]? Page;
        public int Plot;
        public int Start;
        public int Length;
    }
}
