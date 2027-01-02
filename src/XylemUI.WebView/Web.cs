using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.WebView;

/// <summary>
/// The elements of XylemUI.WebView (design §5.0.6, 21).
/// </summary>
public static class Web
{
    /// <summary>
    /// Microsoft's page of the WebView2 runtime, which the element links to when none is installed (design §5.0.6, 16).
    /// </summary>
    internal static readonly Uri RuntimePage = new("https://developer.microsoft.com/microsoft-edge/webview2/");

    /// <summary>
    /// Makes an element that shows the pages of a controller, in the box it is given: it has no size of its own. When no WebView2
    /// runtime is installed, it shows <see cref="WebViewOptions.NoRuntime"/>, or a sentence and a link to get the runtime (design
    /// §5.0.6, 16); on an OS without a web view, a sentence that says so (25).
    /// </summary>
    /// <param name="web">The controller, which the app disposes; the element does not.</param>
    /// <param name="options">How it is shown; the defaults when <see langword="null"/>.</param>
    /// <returns>The element.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element WebView(WebViewController web, WebViewOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(web);
        options ??= new WebViewOptions();
        WebViewOptions given = options;
        var shown = Computed.Create(() => web.State.Get() is not (WebViewState.NoRuntime or WebViewState.Unsupported));
        var noRuntime = Computed.Create(() => web.State.Get() == WebViewState.NoRuntime);
        return Show(shown, () => Page(web, given), () => Show(noRuntime, given.NoRuntime ?? NoRuntime, Unsupported));
    }

    // The box the window places the browser in. The browser starts with the app's language and the window's color, which are read
    // here, in the tree (design §5.0.6, 20 and 26).
    private static Element Page(WebViewController web, WebViewOptions options)
    {
        string language = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? locale) ? locale.Get().ToString() : string.Empty;
        Color background =
            WindowSurface.Current.TryUse(out WindowSurface? surface) && surface.Backdrop is { } backdrop ? backdrop : Color.FromRgb(0xFFFFFF);
        web.UseDefaults(language, background);
        _ = Effect.Create(() => web.SetZoom(web.ZoomFactor.Get()));
        return Box()
            .Draw((context, bounds) => context.NativeView(web.View, bounds.X, bounds.Y, bounds.Width, bounds.Height))
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Pane, Name = options.Label });
    }

    private static Element NoRuntime()
    {
        IReadOnlySignal<WebViewStrings> strings = WebViewStrings.Use();
        return Column(Elements.Text(() => strings.Get().NoRuntime), Primitive.HyperlinkButton(strings.Get().GetRuntime, RuntimePage))
            .Padding(16)
            .Gap(8);
    }

    private static Element Unsupported()
    {
        IReadOnlySignal<WebViewStrings> strings = WebViewStrings.Use();
        return Elements.Text(() => strings.Get().Unsupported).Padding(16);
    }
}
