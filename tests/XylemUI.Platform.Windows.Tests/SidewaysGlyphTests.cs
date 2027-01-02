using TerraFX.Interop.DirectX;
using XylemUI.Text;

namespace XylemUI.Platform.Windows.Tests;

// Glyphs DirectWrite draws lying on their side, for the sideways characters of vertical text (row P03c2, design §4.16, "寝かせた字の描
// 画"): turned 90 degrees to the right about the pen, so that the glyph's right is down and its top is right. "H" is glyph 41 of the
// test font.
public sealed class SidewaysGlyphTests
{
    private const uint GlyphH = 41;
    private static readonly string EmojiPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf");
    private static readonly byte[] FontBytes = Read("XylemUITestSans.ttf");

    /// <summary>
    /// The ink of a turned glyph is that of the upright one turned about the pen, in grayscale, in ClearType, and bilevel, and each
    /// quarter step moves it a quarter of a pixel down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, whose glyphs have no hinting instructions; a rasterizer, and one that draws in the symmetric mode, which
    ///   smooths both ways, for the upright glyph.
    ///
    /// Steps:
    /// - At the size, draw "H" upright at step 0, and turned at steps 0 to 3; take the box and the center of the ink from the pen.
    ///
    /// Expected:
    /// - The box is the outline's turned, each side within 2 px: a pixel of rounding and one of smoothing.
    /// - The center: right by the upright one's height above the baseline, and down by its distance right of the pen plus the step
    ///   over 4, each within 0.1 of a pixel; within 0.4 in ClearType, which DirectWrite samples more coarsely down the screen (0.37
    ///   at most, measured at 13, 16, 20, and 32 px); within half a pixel for a bilevel glyph.
    /// </remarks>
    [Theory]
    [InlineData(GlyphCoverage.Gray, 13, false)]
    [InlineData(GlyphCoverage.Gray, 32, false)]
    [InlineData(GlyphCoverage.Rgb, 13, false)]
    [InlineData(GlyphCoverage.Rgb, 20, false)]
    [InlineData(GlyphCoverage.Rgb, 32, false)]
    [InlineData(GlyphCoverage.Gray, 32, true)]
    public void Turned_IsTheUprightGlyph_TurnedRight(GlyphCoverage coverage, float size, bool aliased)
    {
        using var font = new Font(FontBytes);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var symmetric = new DirectWriteGlyphRasterizer
        {
            RenderingMode = aliased ? null : DWRITE_RENDERING_MODE1.DWRITE_RENDERING_MODE1_NATURAL_SYMMETRIC,
        };
        double near =
            aliased ? 0.5
            : coverage == GlyphCoverage.Rgb ? 0.4
            : 0.1;
        Drawn upright = Draw(symmetric, new GlyphKey(font, GlyphH, size, 0, coverage, Aliased: aliased));

        for (int step = 0; step < (aliased ? 1 : GlyphPosition.SubpixelSteps); step++)
        {
            Drawn turned = Draw(rasterizer, new GlyphKey(font, GlyphH, size, step, coverage, Aliased: aliased) { Sideways = true });

            // The outline of "H" is 101 to 628 units wide and 0 to 733 high: turned, 0 to 733 to the right and 101 to 628 down.
            float moved = step / 4f;
            Assert.InRange(turned.Box.Left, -2, 2);
            Assert.InRange(turned.Box.Left + turned.Box.Width - (0.733f * size), -2, 2);
            Assert.InRange(-turned.Box.Top - (0.101f * size) - moved, -2, 2);
            Assert.InRange(turned.Box.Height - turned.Box.Top - (0.628f * size) - moved, -2, 2);
            double right = turned.Right - upright.Up;
            double down = -turned.Up - upright.Right - (step / 4.0);
            Assert.True(Math.Abs(right) <= near && Math.Abs(down) <= near, $"step {step}: {right} right, {down} down");
        }
    }

    /// <summary>
    /// A quarter of a pixel down the line moves the ink of a turned glyph at every size of text: the glyph is drawn in the symmetric
    /// mode, as the other one puts the whole glyph on the same pixel or on the next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and a rasterizer.
    ///
    /// Steps:
    /// - At the size, draw "H" turned at steps 0, 1, and 3, as the rasterizer chooses; then in the mode that does not smooth down.
    ///
    /// Expected:
    /// - Step 1 is lower than step 0 by 0.05 to 0.5 of a pixel, and step 3 than step 0 by 0.5 to 0.95. In the other mode, step 1 is at
    ///   step 0, and step 3 a whole pixel lower.
    /// </remarks>
    [Theory]
    [InlineData(GlyphCoverage.Gray, 13)]
    [InlineData(GlyphCoverage.Gray, 16)]
    [InlineData(GlyphCoverage.Gray, 32)]
    [InlineData(GlyphCoverage.Rgb, 13)]
    [InlineData(GlyphCoverage.Rgb, 16)]
    [InlineData(GlyphCoverage.Rgb, 32)]
    public void Quarters_MoveTheInkDown(GlyphCoverage coverage, float size)
    {
        using var font = new Font(FontBytes);
        using var chosen = new DirectWriteGlyphRasterizer();
        using var flat = new DirectWriteGlyphRasterizer { RenderingMode = DWRITE_RENDERING_MODE1.DWRITE_RENDERING_MODE1_NATURAL };
        double Up(DirectWriteGlyphRasterizer rasterizer, int step) =>
            Draw(rasterizer, new GlyphKey(font, GlyphH, size, step, coverage) { Sideways = true }).Up;

        Assert.InRange(Up(chosen, 0) - Up(chosen, 1), 0.05, 0.5);
        Assert.InRange(Up(chosen, 0) - Up(chosen, 3), 0.5, 0.95);
        Assert.Equal(Up(flat, 0), Up(flat, 1), 3);
        Assert.Equal(1, Up(flat, 0) - Up(flat, 3), 3);
    }

    /// <summary>
    /// A turned ClearType glyph is smoothed for the screen's pixels, which lie red, green, blue from left to right: the turn is of the
    /// outline, not of the picture.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and a rasterizer.
    ///
    /// Steps:
    /// - Draw "H" at 32 px turned, in ClearType; find the rows and the columns where red and blue differ.
    ///
    /// Expected:
    /// - Red and blue differ at the left and right edges of the ink. The coverage summed over each row is the same in red and in blue
    ///   within 2 %, as it would not be at the top and bottom edges if the picture had been turned.
    /// </remarks>
    [Fact]
    public void TurnedClearType_KeepsTheOrderOfThePixels()
    {
        using var font = new Font(FontBytes);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        Drawn turned = Draw(rasterizer, new GlyphKey(font, GlyphH, 32, 0, GlyphCoverage.Rgb) { Sideways = true });
        bool differ = false;
        for (int row = 0; row < turned.Box.Height; row++)
        {
            int red = 0;
            int blue = 0;
            for (int column = 0; column < turned.Box.Width; column++)
            {
                int at = ((row * turned.Box.Width) + column) * 4;
                red += turned.Pixels[at];
                blue += turned.Pixels[at + 2];
                differ |= turned.Pixels[at] != turned.Pixels[at + 2];
            }

            Assert.InRange(red - blue, -(0.02 * red) - 2, (0.02 * red) + 2);
        }

        Assert.True(differ);
    }

    /// <summary>
    /// A glyph of color layers is turned as a whole, each layer in its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Segoe UI Emoji (skipped where Windows lacks it).
    ///
    /// Steps:
    /// - Draw "😀" at 48 px upright and turned; take the centers of its opacity and of its darkest parts, the eyes and the mouth.
    ///
    /// Expected:
    /// - Each center of the turned one is the upright one's turned, within half a pixel; the dark parts are off the face's center, so
    ///   that they tell the turn from one to the left.
    /// </remarks>
    [Fact]
    public void TurnedColorGlyph_TurnsItsLayers()
    {
        Assert.SkipUnless(File.Exists(EmojiPath), "Windows has no Segoe UI Emoji (seguiemj.ttf).");
        using Font emoji = Font.FromFile(EmojiPath, 0);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        Assert.True(emoji.TryGetGlyph(0x1F600, out uint grin));
        var key = new GlyphKey(emoji, grin, 48, 0, GlyphCoverage.Color);
        Drawn upright = Draw(rasterizer, key);
        Drawn turned = Draw(rasterizer, key with { Sideways = true });

        Assert.InRange(turned.Right - upright.Up, -0.5, 0.5);
        Assert.InRange(-turned.Up - upright.Right, -0.5, 0.5);
        (double right, double up) = Dark(upright);
        (double turnedRight, double turnedUp) = Dark(turned);
        Assert.True(Math.Abs(up - upright.Up) > 1, $"{up} {upright.Up}");
        Assert.InRange(turnedRight - up, -0.5, 0.5);
        Assert.InRange(-turnedUp - right, -0.5, 0.5);
    }

    /// <summary>
    /// A PNG glyph is its picture turned: the box is the upright one's turned, and the picture's first row is the last column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bitmap test font, whose "H" at 20 px is a red square of 16 px, 1 px right of the pen and standing on the baseline; a
    ///   picture of 2 × 3 pixels numbered 1 to 6 by rows.
    ///
    /// Steps:
    /// - Draw "H" at 20 px turned; turn the numbered picture into a buffer with a stride of 4 pixels.
    ///
    /// Expected:
    /// - A box of left 0, top −1, 16 × 16, red in the middle. The rows 5 3 1 and 6 4 2, and the fourth pixel of each left as it was.
    /// </remarks>
    [Fact]
    public void TurnedPngGlyph_IsThePictureTurned()
    {
        using var font = new Font(Read("XylemUITestBitmap.ttf"));
        using var rasterizer = new DirectWriteGlyphRasterizer();
        Drawn turned = Draw(rasterizer, new GlyphKey(font, GlyphH, 20, 0, GlyphCoverage.Color) { Sideways = true });
        uint[] picture = [1, 2, 3, 4, 5, 6];
        uint[] destination = new uint[8];
        DirectWriteGlyphRasterizer.TurnRight(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(picture.AsSpan()),
            2,
            3,
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(destination.AsSpan()),
            16
        );

        Assert.Equal(new GlyphBox(0, -1, 16, 16, IsColor: true), turned.Box);
        Assert.Equal([0, 0, 255, 255], turned.Pixels.AsSpan(((8 * 16) + 8) * 4, 4).ToArray());
        Assert.Equal([5, 3, 1, 0, 6, 4, 2, 0], destination);
    }

    private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name));

    private static Drawn Draw(DirectWriteGlyphRasterizer rasterizer, in GlyphKey key)
    {
        GlyphBox box = rasterizer.Measure(key);
        int bytes = key.Coverage == GlyphCoverage.Gray ? 1 : 4;
        byte[] pixels = new byte[box.Width * box.Height * bytes];
        rasterizer.Rasterize(key, pixels, box.Width * bytes);

        // ClearType's green, grayscale's coverage, or a color glyph's alpha.
        int channel = key.Coverage switch
        {
            GlyphCoverage.Gray => 0,
            GlyphCoverage.Rgb => 1,
            _ => 3,
        };
        (double right, double up) = Center(box, (row, column) => pixels[(((row * box.Width) + column) * bytes) + channel]);
        return new Drawn(box, pixels, right, up);
    }

    // The center of the dark opaque pixels of a color glyph.
    private static (double Right, double Up) Dark(Drawn glyph) => Center(glyph.Box, (row, column) =>
        {
            ReadOnlySpan<byte> pixel = glyph.Pixels.AsSpan(((row * glyph.Box.Width) + column) * 4, 4);
            return pixel[3] == 255 ? Math.Max(0, 160 - pixel[1]) : 0;
        });

    // The center of the weights, right of the pen and above the baseline.
    private static (double Right, double Up) Center(GlyphBox box, Func<int, int, double> weight)
    {
        double sum = 0;
        double right = 0;
        double up = 0;
        for (int row = 0; row < box.Height; row++)
        {
            for (int column = 0; column < box.Width; column++)
            {
                double w = weight(row, column);
                sum += w;
                right += w * (box.Left + column + 0.5);
                up += w * (box.Top - row - 0.5);
            }
        }

        return (right / sum, up / sum);
    }

    private sealed record Drawn(GlyphBox Box, byte[] Pixels, double Right, double Up);
}
