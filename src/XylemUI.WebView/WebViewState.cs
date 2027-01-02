namespace XylemUI.WebView;

/// <summary>
/// Where a <see cref="WebViewController"/> is (design §5.0.6, 21).
/// </summary>
public enum WebViewState
{
    /// <summary>The browser is being started: from the first time a <c>WebView</c> shows the controller until it can show pages.</summary>
    Starting,

    /// <summary>The browser shows pages; the methods that need a page work.</summary>
    Ready,

    /// <summary>No WebView2 runtime is installed (design §5.0.6, 16): the element shows a sentence and a link to get it.</summary>
    NoRuntime,

    /// <summary>The browser could not be started, or its process failed and cannot go on; the controller does nothing more.</summary>
    Failed,

    /// <summary>The OS has no web view XylemUI can show yet (design §5.0.6, 25): the element shows a sentence that says so.</summary>
    Unsupported,
}
