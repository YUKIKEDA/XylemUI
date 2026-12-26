using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// What an app sets for all its windows (design §6.0.1).
/// </summary>
public sealed record AppOptions
{
    /// <summary>
    /// Gets when the app ends by itself; <see cref="XylemUI.QuitMode.Default"/> by default.
    /// </summary>
    public QuitMode QuitMode { get; init; } = QuitMode.Default;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppOptions";
        }

        var text = RecordText.Begin("AppOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
