namespace XylemUI.WebView;

/// <summary>
/// How an element of <see cref="Web.WebView"/> shows its controller (design §5.0.6, 21).
/// </summary>
public sealed class WebViewOptions
{
    /// <summary>
    /// Gets what the element shows when no WebView2 runtime is installed (<see cref="WebViewState.NoRuntime"/>). When
    /// <see langword="null"/>, it shows a sentence that says so and a link to Microsoft's page that installs it (design §5.0.6, 16).
    /// </summary>
    public Func<Element>? NoRuntime { get; init; }

    /// <summary>
    /// Gets the name a screen reader says for the page, as "Help".
    /// </summary>
    public string? Label { get; init; }
}
