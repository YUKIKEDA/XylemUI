using XylemUI.RecordTextSwitches.WebView;

namespace XylemUI.WebView;

/// <summary>
/// A process of the browser that failed (<see cref="WebViewController.ProcessFailed"/>).
/// </summary>
/// <param name="Kind">Which process.</param>
public sealed record WebProcessFailure(WebProcessFailureKind Kind)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WebProcessFailure";
        }

        var text = RecordText.Begin("WebProcessFailure");
        return RecordText.End(text, PrintMembers(text));
    }
}
