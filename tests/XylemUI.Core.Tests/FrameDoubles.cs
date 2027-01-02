using XylemUI.Text;

namespace XylemUI.Tests;

// The stand-ins a window's frames are made with in the tests that run no GPU: a target that counts its presents, a scheduler
// that runs the frame it holds when asked, and a rasterizer for trees that draw no text.
internal static class FrameDoubles
{
    internal sealed class CountingTarget : IRenderTarget
    {
        public int Presents { get; private set; }

        // What the window's core gave for its native views' cursor.
        public Action? NativeCursorChanged { get; private set; }

        public void UseNativeCursor(Action changed) => NativeCursorChanged = changed;

        // The images the last frame was drawn with.
        public TextureCache? Images { get; private set; }

        // The color behind the tree the last frame was drawn with.
        public Color ClearColor { get; private set; }

        // Whether a draw takes the queued uploads as a renderer does, and the first byte of each image it took, in order.
        public bool TakesUploads { get; set; }

        public List<byte> Uploads { get; } = [];

        // Whether each draw is dropped, as a renderer drops a frame a GPU buffer cannot hold.
        public bool Drops { get; set; }

        public int Draws { get; private set; }

        public bool DroppedLastDraw => Drops;

        // Whether the last draw had something light in the place of what is not ready, and whether it is ready now.
        public bool DrewStandIns { get; set; }

        public bool CanReplaceStandIns { get; set; }

        public Action? OnDraw { get; set; }

        // What the textures are on, for a test that loses it.
        public object? TextureDevice { get; set; }

        // Whether the GPU has not finished the frame presented last, and what each present returns (row R2).
        public bool Busy { get; set; }

        public PresentResult Result { get; set; } = PresentResult.Shown;

        // A stand-in for the event: the scheduler doubles never wait on it.
        public nint LastFrameDoneEvent => Busy ? 1 : 0;

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Images = images;
            ClearColor = clearColor;
            Draws++;
            OnDraw?.Invoke();
            if (!TakesUploads)
            {
                return;
            }

            foreach (int slot in images.PendingUploads)
            {
                if (images.GetSlot(slot, out _, out _, out byte[]? pixels) != 0 && pixels is not null)
                {
                    Uploads.Add(pixels[0]);
                }
            }

            images.TakeUploads();
        }

        public PresentResult Present()
        {
            Presents++;
            return Result;
        }
    }

    // Holds the one callback a frame scheduler holds, and runs it when asked.
    internal sealed class CountingScheduler : IFrameScheduler
    {
        private Action? _callback;

        public int Requests { get; set; }

        public int Presented { get; private set; }

        // Whether a frame is asked for and has not run.
        public bool Pending => _callback is not null;

        public void RequestFrame(Action callback)
        {
            Requests++;
            _callback = callback;
        }

        public void CancelFrame() => _callback = null;

        public void FramePresented() => Presented++;

        // The present asked for on the GPU's event (row R2), and the event it was asked for on.
        public Action? PendingPresent { get; private set; }

        public nint PresentEvent { get; private set; }

        public void RequestPresent(nint gpuDone, Action present) => (PresentEvent, PendingPresent) = (gpuDone, present);

        public void RunPresent()
        {
            Action? present = PendingPresent;
            PendingPresent = null;
            present?.Invoke();
        }

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }

    // The trees here draw no text, so no glyph is asked for.
    internal sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn in these tests.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) =>
            throw new InvalidOperationException("No glyph is drawn in these tests.");
    }
}
