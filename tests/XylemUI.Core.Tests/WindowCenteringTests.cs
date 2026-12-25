namespace XylemUI.Core.Tests;

public sealed class WindowCenteringTests
{
    /// <summary>
    /// A window with no position opens in the middle of its owner, moved into the work area on an axis it fits in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A work area of 1,000 × 700 at (-1,000, 40), left of the main monitor and under a bar.
    ///
    /// Steps:
    /// - Center a window on an owner.
    ///
    /// Expected:
    /// - The corner of the case: the middle; moved in from the left and the top, and from the right and the bottom; and the middle on an
    ///   axis longer than the area.
    /// </remarks>
    /// <param name="x">The owner's column.</param>
    /// <param name="y">The owner's row.</param>
    /// <param name="width">The window's width.</param>
    /// <param name="height">The window's height.</param>
    /// <param name="left">The expected column.</param>
    /// <param name="top">The expected row.</param>
    [Theory]
    [InlineData(-800, 100, 200, 100, -700, 200)]
    [InlineData(-1300, -200, 200, 100, -1000, 40)]
    [InlineData(-200, 600, 200, 100, -200, 640)]
    [InlineData(-800, 100, 1100, 100, -1150, 200)]
    public void Corner_IsTheMiddle_InsideTheWorkArea(int x, int y, int width, int height, int left, int top) =>
        Assert.Equal(new ScreenPoint(left, top), WindowCentering.Corner(new Rect(x, y, 400, 300), width, height, new Rect(-1000, 40, 1000, 700)));
}
