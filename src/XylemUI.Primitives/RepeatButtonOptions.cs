using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// When a repeat button repeats (design §13.1, "RepeatButton"): a value given wins over the OS's key repeat, which the button reads
/// when it is pressed.
/// </summary>
public sealed record RepeatButtonOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RepeatButtonOptions";
        }

        var text = RecordText.Begin("RepeatButtonOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets how long the button is held before the first repeat; <see langword="null"/>, the default, takes the OS's key repeat
    /// delay (300 ms where the OS has none).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0 or less.</exception>
    public TimeSpan? Delay
    {
        get;
        init => field = Check(value, nameof(Delay));
    }

    /// <summary>
    /// Gets how long the button waits between the later repeats; <see langword="null"/>, the default, takes the OS's key repeat
    /// interval (100 ms where the OS has none).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0 or less.</exception>
    public TimeSpan? Interval
    {
        get;
        init => field = Check(value, nameof(Interval));
    }

    private static TimeSpan? Check(TimeSpan? value, string name) =>
        value is not { } time || time > TimeSpan.Zero
            ? value
            : throw new ArgumentOutOfRangeException(name, time, $"The {name} of a repeat button is above 0.");
}
