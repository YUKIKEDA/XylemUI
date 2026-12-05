using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The OS's key repeat (design §6.0, "OS settings"): how long a held key waits before its first repeat, and the time between the
/// repeats after it. A repeat button takes it as its default delay and interval (design §13.1, "RepeatButton"), so that a held
/// pointer repeats at the speed of a held key.
/// </summary>
/// <param name="Delay">The time from the press to the first repeat.</param>
/// <param name="Interval">The time between two repeats after the first.</param>
internal readonly record struct KeyboardRepeat(TimeSpan Delay, TimeSpan Interval)
{
    /// <summary>
    /// Gets the values of a host that cannot read the OS's key repeat, and of a headless app by default: 300 ms and 100 ms.
    /// </summary>
    public static KeyboardRepeat Default { get; } = new(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(100));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "KeyboardRepeat";
        }

        var text = RecordText.Begin("KeyboardRepeat");
        return RecordText.End(text, PrintMembers(text));
    }
}
