using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The pictures an app draws with a D3D11 device of its own, shown by a headless app on WARP (design §5.0.5): the textures are shared
// between two devices, and between XylemUI's two, as in a window.
[Trait("Category", "Gpu")]
public sealed class ExternalSurfacePixelTests
{
    private const int Width = 16;
    private const int Height = 10;

    /// <summary>
    /// A picture given before a pump is in that pump's frame, pixel for pixel, and its key is back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 40 x 30 on WARP whose root shows a surface of 16 x 10; the app's texture of that size, half of whose
    ///   pixels are half transparent.
    ///
    /// Steps:
    /// - Draw the texture, update, and pump once; read the frame. Draw another picture into the same texture and do it again.
    ///
    /// Expected:
    /// - Each frame has the picture's pixels over white, each channel within 1, and white beside it. The app takes key 0 at once
    ///   after each pump. The updates are done with.
    /// </remarks>
    /// <param name="nt">Whether the texture is shared by an NT handle.</param>
    /// <param name="format">The texture's format.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, ExternalImageFormat.Bgra8)]
    [InlineData(false, ExternalImageFormat.Bgra8)]
    [InlineData(true, ExternalImageFormat.Rgba8)]
    public async Task Update_IsShownByTheNextPump(bool nt, ExternalImageFormat format)
    {
        await using Shown shown = await Shown.StartAsync();
        using var picture = new AppPicture(shown.Surface.AdapterLuid, Width, Height, format, nt);
        using ExternalImage image = picture.ImportInto(shown.Surface);
        for (int seed = 1; seed <= 2; seed++)
        {
            byte[] pixels = Pixels(Width, Height, seed);
            picture.DrawFrame(pixels);
            Assert.Equal(seed, shown.Surface.Update(image, 1, 0));
            shown.App.Pump(TimeSpan.Zero);

            shown.AssertPixels(pixels, format);
            Assert.Equal(seed, shown.Surface.CompletedUpdate);
            Assert.True(picture.Take(0));
            picture.Give(0);
        }
    }

    /// <summary>
    /// Pixels in memory are shown as a texture's are, with the gap between their rows left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, with no texture: rows of 16 pixels, 80 bytes apart.
    ///
    /// Steps:
    /// - Give the pixels, change the array, and pump; read the frame.
    ///
    /// Expected:
    /// - The frame has the pixels as they were given.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UpdatePixels_IsShownByTheNextPump()
    {
        await using Shown shown = await Shown.StartAsync();
        byte[] pixels = Pixels(Width, Height, 3);
        byte[] rows = new byte[80 * Height];
        for (int y = 0; y < Height; y++)
        {
            pixels.AsSpan(y * Width * 4, Width * 4).CopyTo(rows.AsSpan(y * 80));
        }

        _ = shown.Surface.UpdatePixels(rows, Width, Height, 80, ExternalImageFormat.Rgba8);
        Array.Clear(rows);
        shown.App.Pump(TimeSpan.Zero);

        shown.AssertPixels(pixels, ExternalImageFormat.Rgba8);
    }

    /// <summary>
    /// Of pictures given from another thread faster than they are shown, the last is shown, and every key comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, with three textures the app goes round.
    ///
    /// Steps:
    /// - On another thread, 30 times: wait for the next texture's key 0, draw, update. Then pump once.
    ///
    /// Expected:
    /// - The frame has the 30th picture; 30 is done with; key 0 of every texture is free.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UpdatesFromAThread_TheLastIsShown_AndEveryKeyComesBack()
    {
        await using Shown shown = await Shown.StartAsync();
        ExternalSurface surface = shown.Surface;
        long luid = surface.AdapterLuid;
        AppPicture[] pictures = [new(luid, Width, Height), new(luid, Width, Height), new(luid, Width, Height)];
        try
        {
            // It ends before the test goes on, and the UI thread runs nothing meanwhile: neither thread waits for the other.
            await Task.Run(() =>
            {
                ExternalImage[] images = [.. pictures.Select(picture => picture.ImportInto(surface))];
                for (int i = 0; i < 30; i++)
                {
                    AppPicture picture = pictures[i % 3];
                    Assert.True(SpinWait.SpinUntil(() => picture.Take(0), TimeSpan.FromSeconds(30)));
                    picture.Draw(Pixels(Width, Height, i));
                    picture.Give(1);
                    _ = surface.Update(images[i % 3], 1, 0);
                }
            });
            shown.App.Pump(TimeSpan.Zero);

            shown.AssertPixels(Pixels(Width, Height, 29), ExternalImageFormat.Bgra8);
            Assert.Equal(30, surface.CompletedUpdate);
            Assert.All(pictures, static picture => Assert.True(picture.Take(0)));
        }
        finally
        {
            Array.ForEach(pictures, static picture => picture.Dispose());
        }
    }

    /// <summary>
    /// A surface whose texture the app still holds waits alone: another surface's picture shows, the frame does not wait, and the first
    /// one's shows once the key is free (design §5.0.5, "裏のスレッドとデバイス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app that shows two surfaces, each with a texture. The app holds the first's mutex when it updates it.
    ///
    /// Steps:
    /// - Update the first, then the second; pump; read. Give the first's key; pump; read.
    ///
    /// Expected:
    /// - After the first pump the second's picture shows and the first's place is white, with nothing done with on the first; after
    ///   the second pump both show.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AKeyTheAppHolds_KeepsNoOtherSurfaceWaiting()
    {
        ExternalSurface other = null!;
        await using Shown shown = await Shown.StartAsync(surface =>
        {
            other = new ExternalSurface();
            Scope.OnCleanup(other.Dispose);
            return Row(View(surface), View(other));
        });
        using var held = new AppPicture(shown.Surface.AdapterLuid, Width, Height);
        using var free = new AppPicture(shown.Surface.AdapterLuid, Width, Height);
        using ExternalImage heldImage = held.ImportInto(shown.Surface);
        using ExternalImage freeImage = free.ImportInto(other);
        byte[] first = Pixels(Width, Height, 4);
        byte[] second = Pixels(Width, Height, 5);
        Assert.True(held.Take(0));
        held.Draw(first);
        _ = shown.Surface.Update(heldImage, 1, 0);
        free.DrawFrame(second);
        _ = other.Update(freeImage, 1, 0);
        shown.App.Pump(TimeSpan.Zero);

        shown.AssertPixels(new byte[Width * Height * 4], ExternalImageFormat.Bgra8);
        shown.AssertPixels(second, ExternalImageFormat.Bgra8, Width);
        Assert.Equal((0L, 1L), (shown.Surface.CompletedUpdate, other.CompletedUpdate));

        held.Give(1);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(first, ExternalImageFormat.Bgra8);
        shown.AssertPixels(second, ExternalImageFormat.Bgra8, Width);
    }

    /// <summary>
    /// A new size is a new texture: the last picture stays, stretched, until the new one comes, and then the box shows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app 40 wide whose root shows a surface beside a box of 24, so 16 wide, with a picture of one color.
    ///
    /// Steps:
    /// - Take the box out and pump; read. Import a texture of 40 x 10, dispose the old image, update, pump; read.
    ///
    /// Expected:
    /// - The size is 40 x 10 after the first pump, whose frame has the old color over the whole box; then the new picture shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ANewSize_StretchesTheOldPicture_UntilTheNewOne()
    {
        const int Wide = 40;
        Signal<bool> narrow = Signal.Create(true);
        await using Shown shown = await Shown.StartAsync(surface =>
            Row(ExternalSurfaceView(surface).FlexGrow(1).Height(Height), Show(narrow, () => Box().Width(Wide - Width).FlexShrink(0))).Width(Wide)
        );
        using var old = new AppPicture(shown.Surface.AdapterLuid, Width, Height);
        ExternalImage oldImage = old.ImportInto(shown.Surface);
        old.DrawFrame(Solid(Width));
        _ = shown.Surface.Update(oldImage, 1, 0);
        shown.App.Pump(TimeSpan.Zero);

        narrow.Set(false);
        shown.App.Pump(TimeSpan.Zero);
        Assert.Equal(new ExternalSurfaceSize(Wide, Height, 1), shown.Surface.SizeNow);
        shown.AssertPixels(Solid(Wide), ExternalImageFormat.Bgra8, 0, Wide);

        using var next = new AppPicture(shown.Surface.AdapterLuid, Wide, Height);
        using ExternalImage nextImage = next.ImportInto(shown.Surface);
        oldImage.Dispose();
        byte[] pixels = Pixels(Wide, Height, 6);
        next.DrawFrame(pixels);
        _ = shown.Surface.Update(nextImage, 1, 0);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(pixels, ExternalImageFormat.Bgra8, 0, Wide);

        static byte[] Solid(int width) => [.. Enumerable.Repeat((byte[])[200, 40, 90, 255], width * Height).SelectMany(static pixel => pixel)];
    }

    /// <summary>
    /// A texture that XylemUI cannot show is refused with the reason when it is imported.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface; a texture with no keyed mutex, and one with it.
    ///
    /// Steps:
    /// - Import the first. Import the second with another width, and with the other format. Import a handle that is no texture's.
    ///
    /// Expected:
    /// - ArgumentException each time, whose message names the keyed mutex, the size, the format, and the adapter.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Import_RefusesATextureItCannotShow()
    {
        await using Shown shown = await Shown.StartAsync();
        ExternalSurface surface = shown.Surface;
        using var plain = new AppPicture(surface.AdapterLuid, Width, Height, nt: false, mutex: false);
        using var picture = new AppPicture(surface.AdapterLuid, Width, Height);

        Assert.Contains("keyed mutex", Refused(() => plain.ImportInto(surface)));
        Assert.Contains("16 x 10, not 17 x 10", Refused(() => picture.ImportInto(surface, width: 17)));
        Assert.Contains("R8G8B8A8", Refused(() => picture.ImportInto(surface, format: ExternalImageFormat.Rgba8)));
        Assert.Contains(
            "AdapterLuid",
            Refused(() => surface.Import(ExternalImageHandle.FromNtHandle(0x7FF0), Width, Height, ExternalImageFormat.Bgra8))
        );

        static string Refused(Action import) => Assert.Throws<ArgumentException>(import).Message;
    }

    /// <summary>
    /// When the app's device ends while it holds a texture's key, the last picture stays, and the updates with that texture are dropped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picture shown from one texture; another texture whose mutex the app takes.
    ///
    /// Steps:
    /// - Update with the second, end its device, and pump; read. Update with it again and with the first texture's next picture; pump;
    ///   read.
    ///
    /// Expected:
    /// - The first picture still shows, then the first texture's next one; every update is done with.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnAbandonedTexture_KeepsTheLastPicture()
    {
        await using Shown shown = await Shown.StartAsync();
        using var picture = new AppPicture(shown.Surface.AdapterLuid, Width, Height);
        using ExternalImage image = picture.ImportInto(shown.Surface);
        byte[] pixels = Pixels(Width, Height, 7);
        picture.DrawFrame(pixels);
        _ = shown.Surface.Update(image, 1, 0);
        shown.App.Pump(TimeSpan.Zero);

        var ended = new AppPicture(shown.Surface.AdapterLuid, Width, Height);
        using ExternalImage endedImage = ended.ImportInto(shown.Surface);
        Assert.True(ended.Take(0));
        ended.Dispose();
        _ = shown.Surface.Update(endedImage, 1, 0);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(pixels, ExternalImageFormat.Bgra8);
        Assert.Equal(2, shown.Surface.CompletedUpdate);

        byte[] next = Pixels(Width, Height, 8);
        picture.DrawFrame(next);
        _ = shown.Surface.Update(endedImage, 1, 0);
        _ = shown.Surface.Update(image, 1, 0);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(next, ExternalImageFormat.Bgra8);
        Assert.Equal(4, shown.Surface.CompletedUpdate);
    }

    /// <summary>
    /// Two elements show the picture of one surface, and one that goes and comes back shows the newest again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root is a row of two elements of one surface; the second is there while a signal is true.
    ///
    /// Steps:
    /// - Update and pump; read both places. Set the signal to false and pump; read. Update and pump with one element, set the signal to
    ///   true, and pump; read both.
    ///
    /// Expected:
    /// - Both places have the picture, then the second place is white, then both have the second picture: a picture that came while
    ///   one element was away is there when it is back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoElements_ShowOneSurface()
    {
        Signal<bool> second = Signal.Create(true);
        await using Shown shown = await Shown.StartAsync(surface => Row(View(surface), Show(second, () => View(surface))));
        using var picture = new AppPicture(shown.Surface.AdapterLuid, Width, Height);
        using ExternalImage image = picture.ImportInto(shown.Surface);
        byte[] first = Pixels(Width, Height, 9);
        picture.DrawFrame(first);
        _ = shown.Surface.Update(image, 1, 0);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(first, ExternalImageFormat.Bgra8);
        shown.AssertPixels(first, ExternalImageFormat.Bgra8, Width);

        second.Set(false);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(first, ExternalImageFormat.Bgra8);
        shown.AssertPixels(new byte[Width * Height * 4], ExternalImageFormat.Bgra8, Width);

        byte[] next = Pixels(Width, Height, 10);
        picture.DrawFrame(next);
        _ = shown.Surface.Update(image, 1, 0);
        shown.App.Pump(TimeSpan.Zero);
        second.Set(true);
        shown.App.Pump(TimeSpan.Zero);
        shown.AssertPixels(next, ExternalImageFormat.Bgra8);
        shown.AssertPixels(next, ExternalImageFormat.Bgra8, Width);
    }

    private static Element View(ExternalSurface surface) => ExternalSurfaceView(surface).Width(Width).Height(Height);

    // Premultiplied pixels that differ from their neighbors and from seed to seed: opaque above, half transparent below.
    private static byte[] Pixels(int width, int height, int seed)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            int alpha = i < width * height / 2 ? 255 : 128;
            pixels[i * 4] = (byte)(((i * 37) + (seed * 11)) % (alpha + 1));
            pixels[(i * 4) + 1] = (byte)(((i * 59) + (seed * 23)) % (alpha + 1));
            pixels[(i * 4) + 2] = (byte)(((i * 83) + (seed * 41)) % (alpha + 1));
            pixels[(i * 4) + 3] = (byte)alpha;
        }

        return pixels;
    }

    // A headless app on WARP that shows a surface at its top left.
    private sealed class Shown : IAsyncDisposable
    {
        private Shown(HeadlessApp app, ExternalSurface surface) => (App, Surface) = (app, surface);

        public HeadlessApp App { get; }

        public ExternalSurface Surface { get; }

        public static async Task<Shown> StartAsync(Func<ExternalSurface, Element>? root = null)
        {
            ExternalSurface surface = null!;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    surface = new ExternalSurface();
                    Scope.OnCleanup(surface.Dispose);
                    return root is null ? Row(View(surface)) : root(surface);
                },
                new HeadlessOptions
                {
                    Width = 40,
                    Height = 30,
                    Renderer = () => new WarpRenderer(),
                }
            );
            return new Shown(app, surface);
        }

        // The pixels at the top, `left` from the left edge, against the picture's over white.
        public void AssertPixels(byte[] expected, ExternalImageFormat format, int left = 0, int width = Width)
        {
            Color[] frame = App.Capture(out int frameWidth, out _);
            (int blue, int red) = format == ExternalImageFormat.Bgra8 ? (0, 2) : (2, 0);
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = ((y * width) + x) * 4;
                    int under = 255 - expected[i + 3];
                    (int r, int g, int b) = (expected[i + red] + under, expected[i + 1] + under, expected[i + blue] + under);
                    Color actual = frame[(y * frameWidth) + left + x];
                    int difference = Math.Max(Math.Abs(actual.R - r), Math.Max(Math.Abs(actual.G - g), Math.Abs(actual.B - b)));
                    Assert.True(difference <= 1, $"pixel ({x}, {y}): expected ({r}, {g}, {b}), got {actual}");
                }
            }
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
