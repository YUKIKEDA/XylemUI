using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace XylemUI.Imaging.Tests;

// An image whose size there is no memory for is not read, and nothing throws (design §5.0.4, "Untrusted input", Issue #1154). The GC's
// hard limit (GCHeapHardLimit) refuses the arrays, so nothing large is allocated.
// The limit is the process's: the tests run while no other does.
[CollectionDefinition(nameof(OutOfMemoryTests), DisableParallelization = true)]
[Collection(nameof(OutOfMemoryTests))]
public sealed class OutOfMemoryTests
{
    private const int Mebibyte = 1024 * 1024;

    /// <summary>
    /// An image that claims more pixels than there is memory for is refused, and the decoder reads the next one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A PNG made here whose header says 23,170 × 23,170, 2,147,395,600 bytes of pixels, which is under the longest array, and
    ///   whose data is one byte.
    /// - The GC's limit 64 MiB over what is committed.
    ///
    /// Steps:
    /// - Read it with both decodes; then read Images/baseline.jpg with the same decoder.
    ///
    /// Expected:
    /// - Both return <see langword="false"/> with a size of 0 × 0, no pixels, and no format. The JPEG reads at 64 × 48.
    /// </remarks>
    [Fact]
    public void Decode_WithNoMemoryForThePixels_IsRefused()
    {
        byte[] png = HugePng(23170);
        byte[] jpeg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Images", "baseline.jpg"));
        var decoder = new ImageDecoder();

        WithLittleMemory(() =>
        {
            Assert.False(decoder.TryDecodeTo(png, 64, 64, 1024, out byte[]? pixels, out int width, out int height));
            Assert.Equal((null, 0, 0, ImageFormat.None), (pixels, width, height, decoder.Format));
            Assert.False(decoder.TryDecode(png, 32768, out width, out height));
            Assert.Equal((0, 0, 0), (width, height, decoder.Pixels.Length));
        });

        Assert.True(decoder.TryDecodeTo(jpeg, 0, 0, 1024, out _, out int w, out int h));
        Assert.Equal((64, 48), (w, h));
    }

    /// <summary>
    /// An animation there is no memory for opens no decoder, and lets the native decoder and the image's bytes go: when the copy of its
    /// profile is refused, before the native decoder is open, and when the buffer its colors are converted into is, after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Images/anim-p3.webp, whose colors are converted, with a profile made 80 MiB long; and with its canvas changed to
    ///   8,192 × 4,096, whose buffer is 128 MiB when it is shrunk.
    /// - The GC's limit 64 MiB over what is committed with the bytes.
    ///
    /// Steps:
    /// - Open it at 64 wide. Collect.
    ///
    /// Expected:
    /// - No decoder; as many are open as before; and the array of the bytes was collected, so it is not pinned.
    /// </remarks>
    /// <param name="largeProfile">Whether it is the profile that is large, not the canvas.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Animation_WithNoMemory_LeavesNothingPinned(bool largeProfile)
    {
        int open = ImageAnimation.OpenCount;

        WeakReference bytes = OpenWithLittleMemory(largeProfile);
        GC.Collect();

        Assert.Equal(open, ImageAnimation.OpenCount);
        Assert.False(bytes.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference OpenWithLittleMemory(bool largeProfile)
    {
        byte[] webp = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Images", "anim-p3.webp"));
        if (largeProfile)
        {
            // The ICCP chunk comes after "RIFF", the size, "WEBP", and the VP8X chunk of 18 bytes: its fourcc, its length, its data.
            const int Profile = 12 + 18;
            Assert.Equal("ICCP"u8, webp.AsSpan(Profile, 4));
            int length = BinaryPrimitives.ReadInt32LittleEndian(webp.AsSpan(Profile + 4));
            byte[] large = new byte[webp.Length + (80 * Mebibyte)];
            webp.AsSpan(0, Profile + 8 + length).CopyTo(large);
            webp.AsSpan(Profile + 8 + length).CopyTo(large.AsSpan(Profile + 8 + length + (80 * Mebibyte)));
            BinaryPrimitives.WriteInt32LittleEndian(large.AsSpan(4), large.Length - 8);
            BinaryPrimitives.WriteInt32LittleEndian(large.AsSpan(Profile + 4), length + (80 * Mebibyte));
            webp = large;
        }
        else
        {
            // The VP8X chunk's data starts at byte 20: 4 bytes of flags, then the canvas's width and height less 1, in 24 bits each.
            webp.AsSpan(24, 6).Clear();
            BinaryPrimitives.WriteUInt16LittleEndian(webp.AsSpan(24), 8191);
            BinaryPrimitives.WriteUInt16LittleEndian(webp.AsSpan(27), 4095);
        }

        WithLittleMemory(() => Assert.Null(ImageAnimation.TryOpen(webp, 64, 0, 8192)));
        return new WeakReference(webp);
    }

    // Runs with a heap that can grow by 64 MiB, and gives the heap its old limit back.
    private static void WithLittleMemory(Action action)
    {
        const string Limit = "GCHeapHardLimit";
        long whole = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

        // An aggressive collection gives back what earlier tests committed; the limit must be over what is committed.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        AppContext.SetData(Limit, (ulong)(GC.GetGCMemoryInfo().TotalCommittedBytes + (64 * Mebibyte)));
        GC.RefreshMemoryLimit();
        try
        {
            action();
        }
        finally
        {
            AppContext.SetData(Limit, (ulong)whole);
            GC.RefreshMemoryLimit();
        }
    }

    private static byte[] HugePng(int side)
    {
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, side);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), side);
        header[8] = 8;
        header[9] = 6;
        return [.. DecodeSizeTests.PngSignature, .. DecodeSizeTests.Chunk("IHDR", header), .. DecodeSizeTests.Chunk("IDAT", [0])];
    }
}
