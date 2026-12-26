using XylemUI.Text;

namespace XylemUI.DevToolsTests;

// A renderer that draws nothing, notes what the frames ask of it, and reads back two pixels: an opaque one, and one of half alpha, as a
// window with Mica has.
internal sealed class FakeRenderer(List<string> log, bool drops = false) : HeadlessRenderer
{
    private bool _drops = drops;
    private bool _isLost;
    private Action? _lost;
    private Action? _recreated;

    internal override IRenderTarget Target => field ??= new FakeTarget(this, log);

    // The call, "draw" or "read", that finds the GPU device lost; null for none.
    public string? LosesAt { get; set; }

    // The device is made again.
    public void MakeAgain()
    {
        _isLost = false;
        _recreated!();
    }

    // Whether each draw is dropped, as a renderer drops a frame a GPU buffer cannot hold.
    public void SetDrops(bool value) => _drops = value;

    internal override IGlyphRasterizer CreateRasterizer() => new NoGlyphs();

    internal override void Connect(TimeProvider time, Action lost, Action recreated) => (_lost, _recreated) = (lost, recreated);

    internal override void Resize(int width, int height) { }

    internal override Color[] Capture(out int width, out int height) => throw new NotSupportedException();

    private bool Loses(string call)
    {
        if (LosesAt == call)
        {
            LosesAt = null;
            _isLost = true;
            _lost!();
        }

        return _isLost;
    }

    private sealed class FakeTarget(FakeRenderer owner, List<string> log) : IRenderTarget
    {
        private readonly List<double> _times = [];
        private bool _measures;
        private int _read;

        public bool DroppedLastDraw => owner._drops;

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            log.Add("draw");
            if (owner.Loses("draw"))
            {
                return;
            }

            if (_measures)
            {
                _times.Add(owner._drops ? 1 : 3);
            }
        }

        public Color[]? ReadBack(out int width, out int height)
        {
            log.Add("read");
            (width, height) = (2, 1);
            if (owner.Loses("read"))
            {
                return null;
            }

            return [new Color(1, 2, 3, 255), new Color(64, 32, 0, 128)];
        }

        public PresentResult Present()
        {
            log.Add("present");
            return PresentResult.Shown;
        }

        // Each measured draw took 3 ms, a dropped one 1 ms, and is ready at once.
        public void MeasureGpu(bool measure)
        {
            _measures = measure;
            _read = 0;
            _times.Clear();
        }

        public bool TryReadGpu(out int draw, out double milliseconds)
        {
            draw = _read;
            milliseconds = 0;
            if (_read == _times.Count)
            {
                return false;
            }

            milliseconds = _times[_read++];
            return true;
        }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
