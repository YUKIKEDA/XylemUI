using System.Numerics;

namespace XylemUI.Text;

/// <summary>
/// The blur of a glyph's shadow (design §4.8, roadmap row T14): the steps its standard deviation is rounded to, how much smaller the
/// image is made, and the Gaussian blur of a glyph's coverage on the CPU.
/// </summary>
/// <remarks>
/// A blur that moves asks for a new image at each step, so the steps bound the images: sixteenths of a pixel below a standard
/// deviation of 1 pixel, and 8 steps for each doubling from there. From 4 pixels on, the image is made 1/2, 1/4, ... of the size, so
/// that its own standard deviation stays from 2 to 4 texels: the image does not grow with the blur, and one image serves every place
/// between two pixels.
/// </remarks>
internal static class GlyphBlur
{
    /// <summary>
    /// The step of a standard deviation of 1 pixel: below it a step is a sixteenth of a pixel, above it an eighth of a doubling.
    /// </summary>
    internal const int OnePixel = 16;

    /// <summary>
    /// The last step: a standard deviation of 2^20 pixels. A glyph is at most a plot wide (256 pixels), so its coverage spread that far
    /// rounds to 0 long before.
    /// </summary>
    internal const int LastStep = OnePixel + (20 * StepsPerDoubling);

    private const int StepsPerDoubling = 8;

    // The first step whose image is shrunk: a standard deviation of 4 pixels.
    private const int FirstShrunk = OnePixel + (2 * StepsPerDoubling);

    /// <summary>
    /// Rounds a standard deviation to its step.
    /// </summary>
    /// <param name="sigma">The standard deviation, in physical pixels: 0 or more.</param>
    /// <returns>The step, 0 for no blur.</returns>
    public static int StepOf(float sigma) =>
        sigma < 1 ? (int)MathF.Round(sigma * OnePixel) : Math.Min(LastStep, OnePixel + (int)MathF.Round(StepsPerDoubling * MathF.Log2(sigma)));

    /// <summary>
    /// Returns the standard deviation of a step, in physical pixels.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>The standard deviation.</returns>
    public static float SigmaOf(int step) => step <= OnePixel ? step / (float)OnePixel : MathF.Pow(2, (step - OnePixel) / (float)StepsPerDoubling);

    /// <summary>
    /// Returns whether a step's image is made smaller than it is drawn, whatever the glyph.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns><see langword="true"/> from a standard deviation of 4 pixels on.</returns>
    public static bool IsShrunk(int step) => step >= FirstShrunk;

    /// <summary>
    /// Returns the size of the image of a glyph's shadow: the glyph's box with the blur's margin (3 standard deviations) on each side,
    /// made smaller by the step's power of 2, and by as many more as it takes to fit <paramref name="limit"/>.
    /// </summary>
    /// <param name="box">The box of the glyph's ink; its width and height are positive.</param>
    /// <param name="step">The step of the blur.</param>
    /// <param name="limit">The most texels on a side.</param>
    /// <param name="reduction">The pixels a texel covers.</param>
    /// <returns>The box: its bearings in pixels, its width and height in texels.</returns>
    public static GlyphBox ImageOf(in GlyphBox box, int step, int limit, out int reduction)
    {
        int margin = MarginOf(step);
        int width = box.Width + (2 * margin);
        int height = box.Height + (2 * margin);
        int k = IsShrunk(step) ? 1 << (((step - OnePixel) / StepsPerDoubling) - 1) : 1;
        while ((Math.Max(width, height) + k - 1) / k > limit)
        {
            k *= 2;
        }

        reduction = k;
        return new GlyphBox(box.Left - margin, box.Top + margin, (width + k - 1) / k, (height + k - 1) / k);
    }

    /// <summary>
    /// Writes the image of a glyph's shadow: its coverage averaged over blocks of <paramref name="reduction"/> pixels a side, and
    /// blurred by what is left of the standard deviation.
    /// </summary>
    /// <param name="ink">The glyph's coverage, one byte a pixel, its rows one after the other.</param>
    /// <param name="box">The box of the glyph's ink.</param>
    /// <param name="step">The step of the blur.</param>
    /// <param name="reduction">The pixels a texel covers, from <see cref="ImageOf"/>.</param>
    /// <param name="image">The box <see cref="ImageOf"/> returned.</param>
    /// <param name="destination">The room for the image, from its top-left texel.</param>
    /// <param name="stride">The bytes from the start of one row to the start of the next.</param>
    /// <param name="buffers">The buffers of the calling thread.</param>
    public static void Write(
        ReadOnlySpan<byte> ink,
        in GlyphBox box,
        int step,
        int reduction,
        in GlyphBox image,
        Span<byte> destination,
        int stride,
        Buffers buffers
    )
    {
        int k = reduction;
        int margin = MarginOf(step);
        float sigma = SigmaOf(step);

        // Averaging over a block is a blur of its own, of the variance (k² − 1) / 12, and reading the image back between its texels
        // blurs again, by k² / 6 on average: both are left out of this blur.
        float variance = (sigma * sigma) - (k > 1 ? (((k * k) - 1) / 12f) + (k * k / 6f) : 0);
        float rest = variance > 0 ? MathF.Sqrt(variance) / k : 0;
        int reach = (int)MathF.Ceiling(3 * rest);

        // Room beside each row, so that a weight past an edge reads 0.
        int rowLength = image.Width + (2 * reach);
        int size = rowLength * image.Height;
        buffers.Reserve(size);
        Span<float> first = buffers.First.AsSpan(0, size);
        first.Clear();
        float share = 1f / (k * k);
        for (int y = 0; y < box.Height; y++)
        {
            Span<float> row = first[(((y + margin) / k * rowLength) + reach)..];
            ReadOnlySpan<byte> from = ink.Slice(y * box.Width, box.Width);
            for (int x = 0; x < from.Length; x++)
            {
                row[(x + margin) / k] += from[x] * share;
            }
        }

        if (reach > 0)
        {
            int top = margin / k;
            Blur(first, buffers.Second.AsSpan(0, size), image, rowLength, reach, rest, top, ((margin + box.Height - 1) / k) + 1);
        }

        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> to = destination.Slice(y * stride, image.Width);
            ReadOnlySpan<float> from = first.Slice((y * rowLength) + reach, image.Width);
            for (int x = 0; x < to.Length; x++)
            {
                to[x] = (byte)MathF.Min(255, from[x] + 0.5f);
            }
        }
    }

    // The margin the blur needs on each side, in pixels: 3 standard deviations, past which 0.3 % of the coverage is left out.
    private static int MarginOf(int step) => (int)MathF.Ceiling(3 * SigmaOf(step));

    // A Gaussian blur along the columns, from the rows with ink only (`top` to `end`), then along the rows; `first` holds the result.
    private static void Blur(Span<float> first, Span<float> second, in GlyphBox image, int rowLength, int reach, float sigma, int top, int end)
    {
        Span<float> weights = stackalloc float[(2 * reach) + 1];
        float sum = 0;
        for (int i = -reach; i <= reach; i++)
        {
            sum += weights[i + reach] = MathF.Exp(-(i * i) / (2 * sigma * sigma));
        }

        foreach (ref float weight in weights)
        {
            weight /= sum;
        }

        int width = image.Width;
        second.Clear();
        for (int y = 0; y < image.Height; y++)
        {
            Span<float> to = second.Slice((y * rowLength) + reach, width);
            for (int from = Math.Max(top, y - reach); from < Math.Min(end, y + reach + 1); from++)
            {
                Add(first.Slice((from * rowLength) + reach, width), weights[from - y + reach], to);
            }
        }

        first.Clear();
        for (int y = 0; y < image.Height; y++)
        {
            int start = y * rowLength;
            Span<float> to = first.Slice(start + reach, width);
            for (int i = 0; i < weights.Length; i++)
            {
                Add(second.Slice(start + i, width), weights[i], to);
            }
        }
    }

    // Adds `from` times `weight` to `to`.
    private static void Add(ReadOnlySpan<float> from, float weight, Span<float> to)
    {
        int x = 0;
        for (; x <= to.Length - Vector<float>.Count; x += Vector<float>.Count)
        {
            (new Vector<float>(to[x..]) + (new Vector<float>(from[x..]) * weight)).CopyTo(to[x..]);
        }

        for (; x < to.Length; x++)
        {
            to[x] += from[x] * weight;
        }
    }

    /// <summary>
    /// The buffers a thread blurs glyphs in, kept from one glyph to the next and grown to the largest.
    /// </summary>
    internal sealed class Buffers
    {
        /// <summary>
        /// Gets the glyph's coverage as the rasterizer writes it, and in place of it, for a color glyph, its alpha.
        /// </summary>
        public byte[] Ink { get; private set; } = [];

        /// <summary>
        /// Gets the first buffer of the blur, which holds the result.
        /// </summary>
        public float[] First { get; private set; } = [];

        /// <summary>
        /// Gets the second buffer of the blur.
        /// </summary>
        public float[] Second { get; private set; } = [];

        /// <summary>
        /// Makes room for a glyph's coverage.
        /// </summary>
        /// <param name="bytes">The bytes the rasterizer writes.</param>
        /// <returns>The room.</returns>
        public Span<byte> ReserveInk(int bytes)
        {
            if (Ink.Length < bytes)
            {
                Ink = new byte[Math.Max(bytes, Ink.Length * 2)];
            }

            return Ink.AsSpan(0, bytes);
        }

        /// <summary>
        /// Makes room for the texels of a blur.
        /// </summary>
        /// <param name="texels">The texels, with the room beside each row.</param>
        public void Reserve(int texels)
        {
            if (First.Length < texels)
            {
                First = new float[Math.Max(texels, First.Length * 2)];
                Second = new float[First.Length];
            }
        }
    }
}
