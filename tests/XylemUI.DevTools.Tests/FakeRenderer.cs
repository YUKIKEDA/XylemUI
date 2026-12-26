using XylemUI.Text;

namespace XylemUI.DevToolsTests;

// A renderer that draws nothing, notes what the frames ask of it, and reads back two pixels: an opaque one, and one of half alpha, as a
// window with Mica has.
internal sealed class FakeRenderer(List<string> log, bool drops = false) : HeadlessRenderer
{
    internal override IRenderTarget Target => field ??= new FakeTarget(log, drops);

    internal override IGlyphRasterizer CreateRasterizer() => new NoGlyphs();

    internal override void Resize(int width, int height) { }

    internal override Color[] Capture(out int width, out int height) => throw new NotSupportedException();

    private sealed class FakeTarget(List<string> log, bool drops) : IRenderTarget
    {
        public bool DroppedLastDraw => drops;

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) => log.Add("draw");

        public Color[]? ReadBack(out int width, out int height)
        {
            log.Add("read");
            (width, height) = (2, 1);
            return [new Color(1, 2, 3, 255), new Color(64, 32, 0, 128)];
        }

        public PresentResult Present()
        {
            log.Add("present");
            return PresentResult.Shown;
        }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
