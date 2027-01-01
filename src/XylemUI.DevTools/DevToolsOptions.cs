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

    /// <summary>
    /// Gets the key that opens the tools' window, and closes it, in every window of the app; F12 by default. The tools take it before
    /// the app does. With <see langword="null"/> no key opens the window.
    /// </summary>
    public Keystroke? OpenKey { get; init; } = new Keystroke(Key.F12);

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
