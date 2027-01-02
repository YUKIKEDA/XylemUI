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

    /// <summary>
    /// A window that makes no layer for the browser leaves the controller Failed, and the element shows the short sentence of design
    /// §5.0.6, 32, in the app's language.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with a runtime, shown in an element; one app in English and one in Japanese.
    ///
    /// Steps:
    /// - Refuse the part's layer, as the window does when it cannot make one.
    ///
    /// Expected:
    /// - The state is Failed; the text is "This web page couldn’t be displayed" and 「Web ページを表示できませんでした」; no element
    ///   shows the controller.
    /// </remarks>
    [UiFact]
    public async Task ARefusedLayer_FailsAndShowsTheSentence()
    {
        (string Text, HeadlessOptions Options)[] cases =
        [
            ("This web page couldn\u2019t be displayed", English),
            ("Web ページを表示できませんでした", new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.Ja], SystemLocales = ["ja"] }),
        ];
        foreach ((string text, HeadlessOptions options) in cases)
        {
            using var web = new WebViewController(null, supported: true, () => Runtime);
            await using HeadlessApp app = await HeadlessApp.StartAsync(() => Web.WebView(web), options);
            _ = app.PumpAndSettle();

            web.View.Refused();
            _ = app.PumpAndSettle();

            Assert.Equal(WebViewState.Failed, web.State.Get());
            Assert.Single(app.FindByRole(SemanticsRole.Text, text));
            Assert.Equal(0, web.Places);
        }
    }

    /// <summary>
    /// A controller shown in two elements reports an exception once, and only the first element draws the browser (design §5.0.6, 31).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with a runtime; a column that shows it in two elements; the reports taken by the test.
    ///
    /// Steps:
    /// - Start the app and settle.
    ///
    /// Expected:
    /// - One report, an InvalidOperationException; two places; after the first element is removed, one place and no more reports.
    /// </remarks>
    [UiFact]
    public async Task TwoPlaces_ReportOnce()
    {
        var reports = new List<Exception>();
        Action<ErrorReport> previous = ErrorReporting.Handler;
        ErrorReporting.Handler = report => reports.Add(report.Exception);
        try
        {
            using var web = new WebViewController(null, supported: true, () => Runtime);
            Signal<bool> first = Signal.Create(true);
            await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Show(first, () => Web.WebView(web)), Web.WebView(web)), English);
            _ = app.PumpAndSettle();
            int placed = web.Places;
            Exception reported = Assert.Single(reports);

            first.Set(false);
            _ = app.PumpAndSettle();

            Assert.IsType<InvalidOperationException>(reported);
            Assert.Equal((2, 1, 1), (placed, web.Places, reports.Count));
        }
        finally
        {
            ErrorReporting.Handler = previous;
        }
    }

    /// <summary>
    /// A controller that moves from one element to another in one update reports nothing, whichever of the two is made first, and so
    /// does one in a movable content that moves to another place (design §5.0.6, 31).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller with a runtime in each case; the reports taken by the test.
    /// - Case 1: two Shows in a column, the new place above the old one, so that it is made before the old one is removed.
    /// - Case 2: the same with the new place below.
    /// - Case 3: a MovableContent with the element, placed in a column or in a row.
    ///
    /// Steps:
    /// - Switch both places in one batch (case 3: switch the place of the content), and settle.
    ///
    /// Expected:
    /// - No report, and one place after the move.
    /// </remarks>
    [UiFact]
    public async Task AMoveInOneUpdate_ReportsNothing()
    {
        var reports = new List<Exception>();
        Action<ErrorReport> previous = ErrorReporting.Handler;
        ErrorReporting.Handler = report => reports.Add(report.Exception);
        try
        {
            foreach (bool newAbove in new[] { true, false })
            {
                using var web = new WebViewController(null, supported: true, () => Runtime);
                Signal<bool> moved = Signal.Create(false);
                var atNew = Computed.Create(() => moved.Get());
                var atOld = Computed.Create(() => !moved.Get());
                await using HeadlessApp app = await HeadlessApp.StartAsync(
                    () =>
                        newAbove
                            ? Column(Show(atNew, () => Web.WebView(web)), Show(atOld, () => Web.WebView(web)))
                            : Column(Show(atOld, () => Web.WebView(web)), Show(atNew, () => Web.WebView(web))),
                    English
                );
                _ = app.PumpAndSettle();
                moved.Set(true);
                _ = app.PumpAndSettle();
                Assert.Equal(1, web.Places);
            }

            using (var web = new WebViewController(null, supported: true, () => Runtime))
            {
                Signal<bool> inRow = Signal.Create(false);
                await using HeadlessApp app = await HeadlessApp.StartAsync(
                    () =>
                    {
                        MovableContent content = MovableContent.Create(() => Web.WebView(web));
                        return Show(inRow, () => Row(content.Place()), () => Column(content.Place()));
                    },
                    English
                );
                _ = app.PumpAndSettle();
                inRow.Set(true);
                _ = app.PumpAndSettle();
                Assert.Equal(1, web.Places);
            }

            Assert.Empty(reports);
        }
        finally
        {
            ErrorReporting.Handler = previous;
        }
    }

    /// <summary>
    /// The folder of the browser's data is named after the app's ID when it has one, else after the executable (design §5.0.6, 15 and
    /// 29), and the name is one a folder can have.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Name the folder for an ID, no ID, a blank ID, an ID with characters a file name cannot hold or dots at its end, a device's
    ///   name, and no ID and no executable; read the ID a headless app gives its core.
    ///
    /// Expected:
    /// - "Contoso.Notes"; "Notes"; "Notes"; "Contoso_Notes_v2__"; "_CON", "_com1.app"; "XylemUI"; the headless app's ID.
    /// </remarks>
    [UiFact]
    public async Task TheDataFolder_IsNamedAfterTheAppsIdOrElseTheExecutable()
    {
        const string Exe = @"C:\Apps\Notes.exe";
        Assert.Equal(
            ["Contoso.Notes", "Notes", "Notes", "Contoso_Notes_v2__", "_CON", "_com1.app", "XylemUI"],
            new[]
            {
                WebViewController.AppFolder("Contoso.Notes", Exe),
                WebViewController.AppFolder(null, Exe),
                WebViewController.AppFolder("  ", Exe),
                WebViewController.AppFolder("Contoso/Notes:v2. ", Exe),
                WebViewController.AppFolder("CON", Exe),
                WebViewController.AppFolder("com1.app", Exe),
                WebViewController.AppFolder(null, null),
            }
        );

        string? seen = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                seen = WebViewController.AppFolder();
                return Box();
            },
            new HeadlessOptions { AppId = "Contoso.Notes" }
        );
        Assert.Equal("Contoso.Notes", seen);
    }

    /// <summary>
    /// A part that moves to another window makes that window the browser's parent, in both orders the windows can tell it in, and a
    /// part that comes back to the first window makes it the parent again (design §5.0.6, "作りの細部").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller whose browser was made in window 1, through a fake placement that records its calls; the sites of windows 1 and
    ///   2, which count the times they are told of a change.
    ///
    /// Steps:
    /// - Window 1 gives its layer. The part moves to window 2, whose layer comes before window 1 lets go. It moves back, window 2
    ///   letting go first. Window 1 gives its layer again, with no move.
    ///
    /// Expected:
    /// - The parent is set only on the two moves, to 2 and then to 1, before the browser goes in the new layer; the browser is hidden
    ///   only when no window holds it; each window is told of each layer it got.
    /// </remarks>
    [UiFact]
    public void AMoveToAnotherWindow_MakesItTheParent()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        var one = new FakeSite(1);
        var two = new FakeSite(2);
        web.UsePlacement(placement, window: 1);

        web.View.Attached(10, one);
        web.View.Attached(20, two);
        web.View.Detached();
        web.View.Detached();
        web.View.Attached(10, one);
        web.View.Detached();
        web.View.Attached(10, one);

        Assert.Equal(
            [
                "bounds 0x0",
                "target 10",
                "visible True",
                "parent 2",
                "target 20",
                "visible True",
                "visible False",
                "target 0",
                "parent 1",
                "target 10",
                "visible True",
                "visible False",
                "target 0",
                "target 10",
                "visible True",
            ],
            placement.Calls
        );
        Assert.Equal((3, 1), (one.Changes, two.Changes));
    }

    private static HeadlessOptions English => new() { SupportedLocales = [CldrLocales.En], SystemLocales = ["en"] };

    private sealed class FakePlacement : WebViewController.IBrowserPlacement
    {
        public List<string> Calls { get; } = [];

        public void SetParent(nint window) => Calls.Add($"parent {window}");

        public void SetTarget(nint layer) => Calls.Add($"target {layer}");

        public void SetVisible(bool visible) => Calls.Add($"visible {visible}");

        public void SetBounds(int width, int height) => Calls.Add($"bounds {width}x{height}");
    }

    private sealed class FakeSite(nint window) : INativeViewSite
    {
        public int Changes { get; private set; }

        public nint Window => window;

        public void ContentChanged() => Changes++;
    }
}
