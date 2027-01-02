namespace XylemUI.Text;

// Images that are not of glyphs, on the grayscale pages: the paths painted once (design §5.0, "Small paths painted once"). They share the
// plots, the limits, and the eviction of the glyphs. The atlas keeps no key for them: whoever added one holds its place.
public sealed partial class GlyphAtlas
{
    private long _plotStamps;

    /// <summary>
    /// Takes room for an image, writes it there, and marks it used in the current frame.
    /// </summary>
    /// <param name="pixels">The coverage of each pixel, row by row.</param>
    /// <param name="width">The width, at least 1.</param>
    /// <param name="height">The height, at least 1.</param>
    /// <param name="image">Where it is.</param>
    /// <returns><see langword="false"/> for one larger than a plot, or when the frame's glyphs and images leave no room.</returns>
    internal bool TryAddImage(ReadOnlySpan<byte> pixels, int width, int height, out AtlasImage image)
    {
        image = default;
        if (width + (2 * Padding) > PlotSize || height + (2 * Padding) > PlotSize)
        {
            return false;
        }

        int index = _gray.FindRoom(width, height, out int x, out int y);
        if (index < 0)
        {
            return false;
        }

        ref Plot plot = ref _gray.PlotAt(index);
        plot.LastUsedFrame = Frame;
        plot.Stamp = plot.Stamp == 0 ? ++_plotStamps : plot.Stamp;
        byte[] page = _gray.Pixels[plot.Page];
        for (int row = 0; row < height; row++)
        {
            pixels.Slice(row * width, width).CopyTo(page.AsSpan(((y + row) * _gray.Side) + x));
        }

        _dirty.Add(new AtlasRegion(plot.Page, x, y, width, height, GlyphCoverage.Gray));
        image = new AtlasImage(plot.Page, x, y, index, plot.Stamp);
        return true;
    }

    /// <summary>
    /// Marks an image used in the current frame, when it is still there.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns><see langword="false"/> when its plot was emptied since, or its page dropped.</returns>
    internal bool TryUseImage(in AtlasImage image)
    {
        if (image.Plot >= _gray.PlotCount)
        {
            return false;
        }

        ref Plot plot = ref _gray.PlotAt(image.Plot);
        if (plot.Stamp != image.Stamp)
        {
            return false;
        }

        plot.LastUsedFrame = Frame;
        return true;
    }
}
