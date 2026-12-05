using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Windows' key repeat (row B1, design §13.1, "RepeatButton" and S7): SPI_GETKEYBOARDDELAY and SPI_GETKEYBOARDSPEED turned into
// times by WPF's formulas, with WPF's handling of values outside their ranges.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32KeyboardRepeatTests(UiThreadFixture ui)
{
    /// <summary>
    /// A delay setting is <c>(delay + 1) × 250</c> ms, and a value outside 0 to 3 counts as 0, as WPF reads it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The settings 0 to 3, and -1 and 4 outside the range.
    ///
    /// Steps:
    /// - Turn each into a time.
    ///
    /// Expected:
    /// - 250, 500, 750, and 1000 ms; 250 ms for both values outside the range.
    /// </remarks>
    /// <param name="delay">The value of <c>SPI_GETKEYBOARDDELAY</c>.</param>
    /// <param name="milliseconds">The expected delay.</param>
    [Theory]
    [InlineData(0, 250)]
    [InlineData(1, 500)]
    [InlineData(2, 750)]
    [InlineData(3, 1000)]
    [InlineData(-1, 250)]
    [InlineData(4, 250)]
    public void DelayOf_EachSetting_IsWpfsTime(int delay, int milliseconds)
    {
        _ = ui;
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), Win32KeyboardRepeat.DelayOf(delay));
    }

    /// <summary>
    /// A speed setting is <c>(31 - speed) × (400 - 33) / 31 + 33</c> ms in integer arithmetic, and a value outside 0 to 31 counts as
    /// 31, as WPF reads it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The settings 0, 1, 15, 30, and 31 (Windows' default is 31), and -1 and 32 outside the range.
    ///
    /// Steps:
    /// - Turn each into a time.
    ///
    /// Expected:
    /// - 400, 388 (30 × 367 / 31 = 355 in integer division, + 33), 222, 44, and 33 ms; 33 ms for both values outside the range.
    /// </remarks>
    /// <param name="speed">The value of <c>SPI_GETKEYBOARDSPEED</c>.</param>
    /// <param name="milliseconds">The expected interval.</param>
    [Theory]
    [InlineData(0, 400)]
    [InlineData(1, 388)]
    [InlineData(15, 222)]
    [InlineData(30, 44)]
    [InlineData(31, 33)]
    [InlineData(-1, 33)]
    [InlineData(32, 33)]
    public void IntervalOf_EachSetting_IsWpfsTime(int speed, int milliseconds)
    {
        _ = ui;
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), Win32KeyboardRepeat.IntervalOf(speed));
    }

    /// <summary>
    /// Reading Windows' key repeat gives the times of the machine's two settings, not the value before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The machine's settings, read here with <c>SystemParametersInfoW</c> apart from the host, and a value before of 1 ms and
    ///   1 ms, which no setting gives.
    ///
    /// Steps:
    /// - Read the key repeat.
    ///
    /// Expected:
    /// - The delay and the interval of the two settings by WPF's formulas.
    /// </remarks>
    [Fact]
    public void Read_TheMachinesSettings_GivesTheirTimes()
    {
        _ = ui;
        int delay;
        uint speed;
        Assert.NotEqual(BOOL.FALSE, SystemParametersInfoW(SPI.SPI_GETKEYBOARDDELAY, 0, &delay, 0));
        Assert.NotEqual(BOOL.FALSE, SystemParametersInfoW(SPI.SPI_GETKEYBOARDSPEED, 0, &speed, 0));
        var before = new KeyboardRepeat(TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1));

        KeyboardRepeat read = Win32KeyboardRepeat.Read(before);

        Assert.Equal(new KeyboardRepeat(Win32KeyboardRepeat.DelayOf(delay), Win32KeyboardRepeat.IntervalOf((int)speed)), read);
    }
}
