using XylemUI.RecordTextSwitches.WebView;

namespace XylemUI.WebView;

/// <summary>
/// A load that ended (<see cref="WebViewController.NavigationCompleted"/>), with the page or with WebView2's error page (design §5.0.6, 22).
/// </summary>
/// <param name="IsSuccess">A value indicating whether the page loaded.</param>
/// <param name="Error">Why it did not; <see cref="WebError.Unknown"/> for a page that loaded.</param>
/// <param name="HttpStatus">The HTTP status of the answer, as 200 or 404; 0 when there was no answer.</param>
public sealed record WebNavigationCompleted(bool IsSuccess, WebError Error, int HttpStatus)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WebNavigationCompleted";
        }

        var text = RecordText.Begin("WebNavigationCompleted");
        return RecordText.End(text, PrintMembers(text));
    }
}
