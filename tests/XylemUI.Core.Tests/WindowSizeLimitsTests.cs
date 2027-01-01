namespace XylemUI.Core.Tests;

// The values of a window's size limits (design §6.0.1, "窓の大きさの範囲"). What they do to a window is in XylemUI.Desktop.Tests and
// XylemUI.Platform.Windows.Tests.
public sealed class WindowSizeLimitsTests
{
    /// <summary>
    /// The nearest size inside the limits; 0 sets no limit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A size of 300 × 200.
    ///
    /// Steps:
    /// - Clamp it to no limits, to a smallest size, to a largest size, to both, and to limits of one direction.
    ///
    /// Expected:
    /// - The size itself, 400 × 250, 100 × 150, 320 × 200, and 300 × 120.
    /// </remarks>
    [Fact]
    public void Clamp_GivesTheNearestSizeInside()
    {
        var size = new Size(300, 200);

        Assert.Equal(size, default(WindowSizeLimits).Clamp(size));
        Assert.Equal(new Size(400, 250), new WindowSizeLimits(MinWidth: 400, MinHeight: 250).Clamp(size));
        Assert.Equal(new Size(100, 150), new WindowSizeLimits(MaxWidth: 100, MaxHeight: 150).Clamp(size));
        Assert.Equal(new Size(320, 200), new WindowSizeLimits(320, 100, 500, 400).Clamp(size));
        Assert.Equal(new Size(300, 120), new WindowSizeLimits(MaxHeight: 120).Clamp(size));
    }

    /// <summary>
    /// The size is fixed only when both directions have a largest value equal to the smallest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read IsFixed of no limits, of equal values in both directions, in one direction, and of values that differ in one.
    ///
    /// Expected:
    /// - Only the second is fixed.
    /// </remarks>
    [Fact]
    public void IsFixed_NeedsBothDirections()
    {
        Assert.False(default(WindowSizeLimits).IsFixed);
        Assert.True(new WindowSizeLimits(300, 200, 300, 200).IsFixed);
        Assert.False(new WindowSizeLimits(300, 0, 300, 0).IsFixed);
        Assert.False(new WindowSizeLimits(300, 200, 300, 201).IsFixed);
    }

    /// <summary>
    /// Limits no window can have are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Verify limits with one wrong value; then a smallest size with no largest one.
    ///
    /// Expected:
    /// - Each of the first throws; the last does not.
    /// </remarks>
    /// <param name="minWidth">The smallest width.</param>
    /// <param name="minHeight">The smallest height.</param>
    /// <param name="maxWidth">The largest width.</param>
    /// <param name="maxHeight">The largest height.</param>
    [Theory]
    [InlineData(-1f, 0f, 0f, 0f)]
    [InlineData(0f, float.NaN, 0f, 0f)]
    [InlineData(0f, 0f, float.PositiveInfinity, 0f)]
    [InlineData(0f, 0f, 0f, -1f)]
    [InlineData(301f, 0f, 300f, 0f)]
    [InlineData(0f, 201f, 0f, 200f)]
    public void Verify_RefusesValuesNoWindowCanHave(float minWidth, float minHeight, float maxWidth, float maxHeight)
    {
        _ = Assert.Throws<ArgumentException>("limits", () => new WindowSizeLimits(minWidth, minHeight, maxWidth, maxHeight).Verify("limits"));
        new WindowSizeLimits(MinWidth: 300, MinHeight: 200).Verify("limits");
    }
}
