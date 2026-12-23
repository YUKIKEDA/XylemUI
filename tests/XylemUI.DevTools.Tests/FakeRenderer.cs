using XylemUI.Text;

namespace XylemUI.DevToolsTests;

// A renderer that draws nothing, notes what the frames ask of it, and reads back two pixels: an opaque one, and one of half alpha, as a
// window with Mica has.
internal sealed class FakeRenderer(List<string> log) : HeadlessRenderer
{
    internal override IRenderTarget Target => field ??= new FakeTarget(log);

    internal override IGlyphRasterizer CreateRasterizer() => new NoGlyphs();

    internal override void Resize(int width, int height) { }

    internal override Color[] Capture(out int width, out int height) => throw new NotSupportedException();

    private sealed class FakeTarget(List<string> log) : IRenderTarget
    {
        private bool _measures;
        private int _draws;
        private int _read;

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            log.Add("draw");
            _draws++;
        }

        public Color[]? ReadBack(out int width, out int height)
        {
            log.Add("read");
            (width, height) = (2, 1);
            return [new Color(1, 2, 3, 255), new Color(64, 32, 0, 128)];
        }

        public void Present() => log.Add("present");

        // Each measured draw took 3 ms, and is ready at once.
        public void MeasureGpu(bool measure) => (_measures, _draws, _read) = (measure, 0, 0);

        public bool TryReadGpu(out int draw, out double milliseconds)
        {
            (draw, milliseconds) = (_read, 3);
            return _measures && _read < _draws && ++_read > 0;
        }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
