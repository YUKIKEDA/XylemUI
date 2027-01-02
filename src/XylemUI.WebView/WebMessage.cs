using XylemUI.RecordTextSwitches.WebView;

namespace XylemUI.WebView;

/// <summary>
/// A message a page sent with <c>window.chrome.webview.postMessage</c> (<see cref="WebViewController.MessageReceived"/>).
/// </summary>
/// <param name="Origin">The address of the page that sent it; check it before trusting the message.</param>
/// <param name="Text">The message, when the page sent a string; <see langword="null"/> otherwise.</param>
/// <param name="Json">The message as JSON, whatever the page sent.</param>
public sealed record WebMessage(string Origin, string? Text, string Json)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WebMessage";
        }

        var text = RecordText.Begin("WebMessage");
        return RecordText.End(text, PrintMembers(text));
    }
}
