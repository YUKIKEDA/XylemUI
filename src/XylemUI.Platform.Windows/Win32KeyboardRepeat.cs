using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Reads Windows' key repeat (design §13.1, "RepeatButton", and S7): the repeat delay (<c>SPI_GETKEYBOARDDELAY</c>) and the repeat
/// speed (<c>SPI_GETKEYBOARDSPEED</c>), turned into times as WPF turns them (dotnet/wpf v11.0.0, <c>RepeatButton.cs</c>, lines 153
/// to 175).
/// </summary>
/// <remarks>
/// Microsoft's <c>SystemParametersInfo</c> page says the delay is 0 (about 250 ms) to 3 (about 1 second) and the speed is 0 (about
/// 2.5 repeats a second) to 31 (about 30 a second), and that the hardware changes both.
/// </remarks>
internal static unsafe class Win32KeyboardRepeat
{
    // WPF's shortest and longest intervals: 1000/30 in integer division, and 400 ms.
    private const int FastestInterval = 1000 / 30;
    private const int SlowestInterval = 400;
    private const int FastestSpeed = 31;

    /// <summary>
    /// Returns Windows' key repeat; each of the two values whose call fails keeps its value in <paramref name="before"/>.
    /// </summary>
    /// <param name="before">The value before the read.</param>
    /// <returns>The delay and the interval.</returns>
    public static KeyboardRepeat Read(KeyboardRepeat before)
    {
        int delay;
        uint speed;
        bool hasDelay = SystemParametersInfoW(SPI.SPI_GETKEYBOARDDELAY, 0, &delay, 0) != BOOL.FALSE;
        bool hasSpeed = SystemParametersInfoW(SPI.SPI_GETKEYBOARDSPEED, 0, &speed, 0) != BOOL.FALSE;
        return new KeyboardRepeat(hasDelay ? DelayOf(delay) : before.Delay, hasSpeed ? IntervalOf(unchecked((int)speed)) : before.Interval);
    }

    /// <summary>
    /// Returns the time of a repeat delay setting: <c>(delay + 1) × 250</c> ms, 250 to 1000 ms; a value outside 0 to 3 counts as
    /// 0, as in WPF (<c>RepeatButton.cs</c>, lines 157 to 159).
    /// </summary>
    /// <param name="delay">The value of <c>SPI_GETKEYBOARDDELAY</c>.</param>
    /// <returns>The delay before the first repeat.</returns>
    public static TimeSpan DelayOf(int delay)
    {
        if (delay is < 0 or > 3)
        {
            delay = 0;
        }

        return TimeSpan.FromMilliseconds((delay + 1) * 250);
    }

    /// <summary>
    /// Returns the time of a repeat speed setting: <c>(31 - speed) × (400 - 33) / 31 + 33</c> ms in integer arithmetic, 400 to 33
    /// ms; a value outside 0 to 31 counts as 31, as in WPF (<c>RepeatButton.cs</c>, lines 172 to 174).
    /// </summary>
    /// <param name="speed">The value of <c>SPI_GETKEYBOARDSPEED</c>.</param>
    /// <returns>The interval between repeats.</returns>
    public static TimeSpan IntervalOf(int speed)
    {
        if (speed is < 0 or > FastestSpeed)
        {
            speed = FastestSpeed;
        }

        return TimeSpan.FromMilliseconds(((FastestSpeed - speed) * (SlowestInterval - FastestInterval) / FastestSpeed) + FastestInterval);
    }
}
