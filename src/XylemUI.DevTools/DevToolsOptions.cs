using XylemUI.RecordTextSwitches.DevTools;

namespace XylemUI;

/// <summary>
/// What the developer tools do in an app (design §12.6), for <see cref="DevTools.Enable"/>.
/// </summary>
public sealed record DevToolsOptions
{
    /// <summary>
    /// Gets a value indicating whether other programs of the same user on the same machine can connect to the app and look into it;
    /// <see langword="true"/> by default. With <see langword="false"/> the app opens no pipe.
    /// </summary>
    public bool AllowConnections { get; init; } = true;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DevToolsOptions";
        }

        var text = RecordText.Begin("DevToolsOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
