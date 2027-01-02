namespace XylemUI.WebView;

/// <summary>
/// How a <see cref="WebViewController"/> starts its browser (design §5.0.6, 21). The values are read once, when the browser starts.
/// </summary>
public sealed class WebViewSettings
{
    /// <summary>
    /// Gets the folder of the browser's profile: its cookies, its cache, and its storage. When <see langword="null"/>, it is
    /// <c>%LOCALAPPDATA%\&lt;the app's name&gt;\WebView2</c>, the user's own (design §5.0.6, 15). Controllers of one folder share one
    /// browser process.
    /// </summary>
    public string? DataFolder { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user may open the browser's developer tools (F12, or the context menu's Inspect).
    /// <see langword="false"/> by default (design §5.0.6, 14).
    /// </summary>
    public bool DevToolsEnabled { get; init; }

    /// <summary>
    /// Gets the color shown before a page draws, and where a page has no background. When <see langword="null"/>, it is the color
    /// of the window's theme (design §5.0.6, 20). A transparent color shows the window behind the page; WebView2 takes no other
    /// alpha than 0 and 255, so a color of another alpha is taken as opaque.
    /// </summary>
    public Color? Background { get; init; }

    /// <summary>
    /// Gets the language the browser tells pages (<c>Accept-Language</c>) and shows its menus in, as <c>ja-JP</c>. When
    /// <see langword="null"/>, it is the app's language (design §5.0.6, 26).
    /// </summary>
    public string? Language { get; init; }
}
