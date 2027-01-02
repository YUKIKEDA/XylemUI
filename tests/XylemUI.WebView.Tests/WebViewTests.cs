using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

// The test assembly is the app: it declares Japanese, so that the Japanese texts of XylemUI.WebView are in the app's dictionaries.
[assembly: XylemUI.MessageLocales("ja")]

namespace XylemUI.WebView.Tests;

// The web view's controller and element (design §5.0.6, row WV1) in a headless window, in the states no browser starts in: no runtime,
// another OS, and a headless window, which has no composition and never gives the part a layer. A page shown by WebView2 is checked on
// a PC with a screen (benchmarks/WebViewSpike).
public sealed class WebViewTests
{
    private const string Runtime = "159.0.4402.78";

    /// <summary>
    /// With no runtime, the controller says so and the element shows the sentence and the link to the runtime's page, in English.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller whose runtime reads as none; the app's language is English.
    ///
    /// Steps:
    /// - Show it in an element; look at the state and the accessibility tree.
    ///
    /// Expected:
    /// - The state is NoRuntime and the version null. The text of design §5.0.6, 16 is shown, and a hyperlink named "Get the
    ///   WebView2 Runtime" that opens Microsoft's page of the runtime.
    /// </remarks>
    [UiFact]
    public async Task NoRuntime_ShowsTheSentenceAndTheLink()
    {
        using var web = new WebViewController(null, supported: true, () => null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Web.WebView(web), English);
        _ = app.PumpAndSettle();

        Assert.Equal((WebViewState.NoRuntime, (string?)null), (web.State.Get(), web.RuntimeVersion.Get()));
        Assert.Single(app.FindByRole(SemanticsRole.Text, "Showing this page needs the Microsoft Edge WebView2 Runtime, which is not installed."));
        Element link = Assert.Single(app.FindByRole(SemanticsRole.Hyperlink, "Get the WebView2 Runtime"));
        app.Pointer.Click(link);
        _ = app.PumpAndSettle();
        Assert.Equal([Web.RuntimePage], app.Launcher.Launched);
    }

    /// <summary>
    /// An app in Japanese shows the sentence and the link in Japanese.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with no runtime; the app declares Japanese, and the system's language is Japanese.
    ///
    /// Steps:
    /// - Show it in an element.
    ///
    /// Expected:
    /// - The Japanese sentence and link of webview_ja.arb.
    /// </remarks>
    [UiFact]
    public async Task NoRuntime_IsInTheAppsLanguage()
    {
        using var web = new WebViewController(null, supported: true, () => null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Web.WebView(web),
            new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.Ja], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();

        Assert.Single(
            app.FindByRole(
                SemanticsRole.Text,
                "このページを表示するには Microsoft Edge WebView2 ランタイムが必要ですが、インストールされていません。"
            )
        );
        Assert.Single(app.FindByRole(SemanticsRole.Hyperlink, "WebView2 ランタイムを入手する"));
    }

    /// <summary>
    /// An app's own element for a missing runtime takes the place of the sentence.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with no runtime; options whose NoRuntime is a text of the app.
    ///
    /// Steps:
    /// - Show it in an element.
    ///
    /// Expected:
    /// - The app's text is shown, and neither the sentence nor the link.
    /// </remarks>
    [UiFact]
    public async Task NoRuntime_ShowsTheAppsElement_WhenGiven()
    {
        using var web = new WebViewController(null, supported: true, () => null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Web.WebView(web, new WebViewOptions { NoRuntime = () => Elements.Text("Install the runtime from the setup.") }),
            English
        );
        _ = app.PumpAndSettle();

        Assert.Single(app.FindByRole(SemanticsRole.Text, "Install the runtime from the setup."));
        Assert.Empty(app.FindByRole(SemanticsRole.Hyperlink));
    }

    /// <summary>
    /// On an OS without a web view, the controller is Unsupported and the element shows the sentence of design §5.0.6, 25; the runtime
    /// is not looked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller made as on another OS, with a runtime function that counts its calls.
    ///
    /// Steps:
    /// - Show it in an element.
    ///
    /// Expected:
    /// - The state is Unsupported, the version null, the function was not called, and the sentence is shown.
    /// </remarks>
    [UiFact]
    public async Task Unsupported_ShowsTheSentence()
    {
        int reads = 0;
        using var web = new WebViewController(null, supported: false, () =>
        {
            reads++;
            return Runtime;
        });
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Web.WebView(web), English);
        _ = app.PumpAndSettle();

        Assert.Equal((WebViewState.Unsupported, (string?)null, 0), (web.State.Get(), web.RuntimeVersion.Get(), reads));
        Assert.Single(app.FindByRole(SemanticsRole.Text, "Web pages cannot be shown on this operating system yet."));
    }

    /// <summary>
    /// A headless window, which never gives the part a layer, leaves the controller Starting and starts no browser; the element keeps
    /// its box, named by the label.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with a runtime; options with a label.
    ///
    /// Steps:
    /// - Show it in an element of 300 × 200; look at the state before the window and after a frame.
    ///
    /// Expected:
    /// - Starting before and after the frame. The pane named "Help" is 300 × 200.
    /// </remarks>
    [UiFact]
    public async Task AHeadlessWindow_LeavesTheControllerStarting()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        WebViewState before = web.State.Get();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Web.WebView(web, new WebViewOptions { Label = "Help" }).Width(300).Height(200),
            English
        );
        _ = app.PumpAndSettle();

        Assert.Equal((WebViewState.Starting, WebViewState.Starting, Runtime), (before, web.State.Get(), web.RuntimeVersion.Get()));
        Element pane = Assert.Single(app.FindByRole(SemanticsRole.Pane, "Help"));
        Assert.Equal((300f, 200f), (app.AccessibilityOf(pane).Bounds.Width, app.AccessibilityOf(pane).Bounds.Height));
    }

    /// <summary>
    /// Before the browser is ready, a page to load is kept and the methods that need a page throw; after Dispose, every method throws
    /// ObjectDisposedException, and a second Dispose does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with a runtime, never shown.
    ///
    /// Steps:
    /// - Navigate, NavigateToString; call each method that needs a page; dispose twice; navigate and reload.
    ///
    /// Expected:
    /// - The loads do not throw. Each method that needs a page throws InvalidOperationException; a relative address throws
    ///   ArgumentException. After the disposals, ObjectDisposedException.
    /// </remarks>
    [UiFact]
    public void BeforeTheBrowser_PagesWait_AndTheOthersThrow()
    {
        var web = new WebViewController(null, supported: true, () => Runtime);
        web.Navigate(new Uri("https://example.com/"));
        web.NavigateToString("<p>Hello</p>");

        _ = Assert.Throws<ArgumentException>(() => web.Navigate(new Uri("page.html", UriKind.Relative)));
        _ = Assert.Throws<InvalidOperationException>(web.Reload);
        _ = Assert.Throws<InvalidOperationException>(web.Stop);
        _ = Assert.Throws<InvalidOperationException>(web.GoBack);
        _ = Assert.Throws<InvalidOperationException>(web.GoForward);
        _ = Assert.Throws<InvalidOperationException>(() => web.PostMessage("hi"));
        _ = Assert.Throws<InvalidOperationException>(() => web.PostMessageJson("{}"));
        _ = Assert.Throws<InvalidOperationException>(() =>
        {
            _ = web.ExecuteScriptAsync("1");
        });
        _ = Assert.Throws<InvalidOperationException>(() =>
        {
            _ = web.AddScriptOnEveryPageAsync("1");
        });

        web.Dispose();
        web.Dispose();
        _ = Assert.Throws<ObjectDisposedException>(() => web.Navigate(new Uri("https://example.com/")));
        _ = Assert.Throws<ObjectDisposedException>(web.Reload);
    }

    /// <summary>
    /// The settings start with the values of design §5.0.6: no developer tools (14), the default folder (15), the theme's color (20),
    /// and the app's language (26).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - New settings.
    ///
    /// Steps:
    /// - Read each value.
    ///
    /// Expected:
    /// - DevToolsEnabled is false; DataFolder, Background, and Language are null.
    /// </remarks>
    [Fact]
    public void Settings_StartWithTheDesignsDefaults()
    {
        var settings = new WebViewSettings();

        Assert.Equal(
            (false, (string?)null, (Color?)null, (string?)null),
            (settings.DevToolsEnabled, settings.DataFolder, settings.Background, settings.Language)
        );
    }

    private static HeadlessOptions English => new() { SupportedLocales = [CldrLocales.En], SystemLocales = ["en"] };
}
