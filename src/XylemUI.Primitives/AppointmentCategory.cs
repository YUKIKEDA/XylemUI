using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A category of appointments (design §13.1, "予定表"): its name, which assistive technology reads with the appointment, and its color.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Color">The color.</param>
public sealed record AppointmentCategory(string Name, Color Color)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentCategory";
        }

        var text = RecordText.Begin("AppointmentCategory");
        return RecordText.End(text, PrintMembers(text));
    }
}
