namespace NativeViews;

/// <summary>
/// Draws a frame's number into the frame and reads it back from a capture: 16 cells of 16 × 16 pixels at the top left of
/// the client, white for a 1 bit and black for a 0 bit, on a gray background. A capture whose cells or background do not
/// read back is a frame the user would see as a flicker (a black, white or stale frame).
/// </summary>
internal static class Marker
{
    public const int Bits = 16;
    public const int Cell = 16;
    public const int Top = 16;
    public const int Left = 16;

    /// <summary>The background: gray 0.25, opaque.</summary>
    public const float Gray = 0.25f;

    public static void Draw(SwapChain swapChain, int index)
    {
        swapChain.Clear(Gray, Gray, Gray, 1);
        for (int bit = 0; bit < Bits; bit++)
        {
            float value = ((index >> bit) & 1) != 0 ? 1 : 0;
            int left = Left + (bit * Cell);
            swapChain.Fill(left, Top, left + Cell, Top + Cell, value, value, value, 1);
        }
    }

    /// <summary>The frame number in a capture, or -1 when a cell is neither black nor white.</summary>
    public static int Read(CapturedFrame frame, (int X, int Y) client)
    {
        int index = 0;
        for (int bit = 0; bit < Bits; bit++)
        {
            uint pixel = frame.Pixel(client.X + Left + (bit * Cell) + (Cell / 2), client.Y + Top + (Cell / 2));
            int level = Level(pixel);
            if (level > 235)
            {
                index |= 1 << bit;
            }
            else if (level > 20)
            {
                return -1;
            }
        }

        return index;
    }

    /// <summary>Whether a capture shows the gray background at four points of the client away from the cells.</summary>
    public static bool BackgroundHolds(CapturedFrame frame, (int X, int Y) client, int width, int height)
    {
        ReadOnlySpan<(int X, int Y)> points = [(width / 2, height / 2), (width - 20, height - 20), (20, height - 20), (width - 20, 60)];
        foreach ((int x, int y) in points)
        {
            if (!Near(frame.Pixel(client.X + x, client.Y + y), Rgb(Gray, Gray, Gray), 6))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A color as the capture stores it (0xAARRGGBB, BGRA bytes), from components in [0, 1].</summary>
    public static uint Rgb(float r, float g, float b) =>
        0xFF000000u | ((uint)MathF.Round(r * 255) << 16) | ((uint)MathF.Round(g * 255) << 8) | (uint)MathF.Round(b * 255);

    /// <summary>Whether two colors differ by at most <paramref name="tolerance"/> in each of red, green and blue.</summary>
    public static bool Near(uint a, uint b, int tolerance) =>
        Math.Abs((int)((a >> 16) & 0xFF) - (int)((b >> 16) & 0xFF)) <= tolerance
        && Math.Abs((int)((a >> 8) & 0xFF) - (int)((b >> 8) & 0xFF)) <= tolerance
        && Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF)) <= tolerance;

    public static string Hex(uint color) => "#" + (color & 0xFFFFFF).ToString("X6");

    private static int Level(uint pixel) => (int)(((pixel >> 16) & 0xFF) + ((pixel >> 8) & 0xFF) + (pixel & 0xFF)) / 3;
}
