using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How long a hold button is held before it acts (design §13.1, "The hold button").
/// </summary>
public sealed record HoldButtonOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "HoldButtonOptions";
        }

        var text = RecordText.Begin("HoldButtonOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets how long the button is held before it acts; 3000 ms by default, the default the documentation of Qt's
    /// <c>DelayButton.delay</c> gives.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0 or less.</exception>
    public TimeSpan Delay
    {
        get;
        init =>
            field =
                value > TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(Delay), value, "The Delay of a hold button is above 0.");
    } = TimeSpan.FromMilliseconds(3000);
}
