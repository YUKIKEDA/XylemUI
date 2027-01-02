using XylemUI.RecordTextSwitches.WebView;

namespace XylemUI.WebView;

/// <summary>
/// A page's request for a new window (<see cref="WebViewController.NewWindowRequested"/>), as with <c>window.open</c> or a link of
/// <c>target="_blank"</c>. No window is opened (design §5.0.6, 13): the app opens one, or loads the address, when it wants.
/// </summary>
/// <param name="Uri">The address the window would show.</param>
/// <param name="IsUserInitiated">A value indicating whether the user asked for it, as with a click, rather than a script.</param>
public sealed record WebNewWindowRequest(string Uri, bool IsUserInitiated)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WebNewWindowRequest";
        }

        var text = RecordText.Begin("WebNewWindowRequest");
        return RecordText.End(text, PrintMembers(text));
    }
}
