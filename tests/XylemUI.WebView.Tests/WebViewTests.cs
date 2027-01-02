using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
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
                "scale 1",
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

    /// <summary>
    /// A mouse over the page reaches the browser as a Win32 window's messages: the buttons, the wheels, the X buttons, and the leave,
    /// at the pixel of the point in the page, with the buttons and keys held (design §5.0.6, "ポインタ", row WV1's first PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records the inputs it is given, in a window's layer.
    ///
    /// Steps:
    /// - The part is given a move at (10.5, 20.5) with Shift, a left press and its release, a right press with Control, a notch of the
    ///   wheel toward the user, a notch of the horizontal wheel to the right, a press of the second X button, a lost capture, and a
    ///   leave.
    ///
    /// Expected:
    /// - The browser gets WM_MOUSEMOVE, WM_LBUTTONDOWN, WM_LBUTTONUP, WM_RBUTTONDOWN, WM_MOUSEWHEEL with -120, WM_MOUSEHWHEEL with
    ///   120, WM_XBUTTONDOWN with 2, and two WM_MOUSELEAVE at (0, 0) with no keys, with MK_ flags of the buttons held after each
    ///   change and of the keys, at (10, 20).
    /// </remarks>
    [UiFact]
    public void AMouseOverThePage_ReachesTheBrowserAsWin32Messages()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, new FakeSite(1));
        placement.Calls.Clear();

        Give(web, Mouse(PointerInputKind.Move, PointerButton.None, PointerButtons.None, KeyModifiers.Shift));
        Give(web, Mouse(PointerInputKind.Down, PointerButton.Left, PointerButtons.Left));
        Give(web, Mouse(PointerInputKind.Up, PointerButton.Left, PointerButtons.None));
        Give(web, Mouse(PointerInputKind.Down, PointerButton.Right, PointerButtons.Right, KeyModifiers.Control));
        Give(web, Mouse(PointerInputKind.Wheel, PointerButton.None, PointerButtons.None, delta: new Vector2(0, -40)), wheel: -120);
        Give(web, Mouse(PointerInputKind.Wheel, PointerButton.None, PointerButtons.None, delta: new Vector2(40, 0)), wheel: 120);
        Give(web, Mouse(PointerInputKind.Down, PointerButton.XButton2, PointerButtons.XButton2));
        Give(web, Mouse(PointerInputKind.CaptureLost, PointerButton.None, PointerButtons.None));
        Give(web, Mouse(PointerInputKind.Leave, PointerButton.None, PointerButtons.None));

        Assert.Equal(
            [
                "mouse 0x200 keys 0x4 data 0 at 10,20",
                "mouse 0x201 keys 0x1 data 0 at 10,20",
                "mouse 0x202 keys 0x0 data 0 at 10,20",
                "mouse 0x204 keys 0xA data 0 at 10,20",
                "mouse 0x20A keys 0x0 data -120 at 10,20",
                "mouse 0x20E keys 0x0 data 120 at 10,20",
                "mouse 0x20B keys 0x40 data 2 at 10,20",
                "mouse 0x2A3 keys 0x0 data 0 at 0,0",
                "mouse 0x2A3 keys 0x0 data 0 at 0,0",
            ],
            placement.Calls
        );
    }

    /// <summary>
    /// A touch reaches the browser as Win32's pointer messages: it enters at its press, is in contact while it moves, and leaves when it
    /// lifts; a lost capture leaves with the canceled flag (design §5.0.6, "ポインタ", row WV1's first PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records the inputs it is given, in a window's layer.
    ///
    /// Steps:
    /// - The part is given a primary touch's press, move, and lift, with a pressure of 0.5, and then a second touch's press and a
    ///   lost capture.
    ///
    /// Expected:
    /// - WM_POINTERENTER, WM_POINTERDOWN with the new, in range, in contact, first button, and down flags and the first button's
    ///   change, WM_POINTERUPDATE in contact, WM_POINTERUP with the first button's change, and WM_POINTERLEAVE; a pressure of 512; each
    ///   with a frame of its own. The second touch enters, presses, and leaves with the canceled flag, with no primary flag.
    /// </remarks>
    [UiFact]
    public void ATouch_EntersAtItsPressAndLeavesWhenItLifts()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, new FakeSite(1));
        placement.Calls.Clear();

        Give(web, Touch(PointerInputKind.Down, 1, PointerButtons.Left, primary: true));
        Give(web, Touch(PointerInputKind.Move, 1, PointerButtons.Left, primary: true));
        Give(web, Touch(PointerInputKind.Up, 1, PointerButtons.None, primary: true));
        Give(web, Touch(PointerInputKind.Down, 2, PointerButtons.Left, primary: false));
        Give(web, Touch(PointerInputKind.CaptureLost, 2, PointerButtons.None, primary: false));

        Assert.Equal(
            [
                "pointer 0x249 kind 2 id 1 frame 1 flags 0x6002 change 0 pressure 512 at 10,20",
                "pointer 0x246 kind 2 id 1 frame 2 flags 0x16017 change 1 pressure 512 at 10,20",
                "pointer 0x245 kind 2 id 1 frame 3 flags 0x26016 change 0 pressure 512 at 10,20",
                "pointer 0x247 kind 2 id 1 frame 4 flags 0x46002 change 2 pressure 512 at 10,20",
                "pointer 0x24A kind 2 id 1 frame 5 flags 0x6000 change 0 pressure 512 at 10,20",
                "pointer 0x249 kind 2 id 2 frame 6 flags 0x4002 change 0 pressure 512 at 10,20",
                "pointer 0x246 kind 2 id 2 frame 7 flags 0x14017 change 1 pressure 512 at 10,20",
                "pointer 0x24A kind 2 id 2 frame 8 flags 0xC000 change 0 pressure 512 at 10,20",
            ],
            placement.Calls
        );
    }

    /// <summary>
    /// A pen stays in range after it lifts, until the window says it left; its barrel button is the second button, and its eraser,
    /// pressure, twist, and tilt go with it (design §5.0.6, "ポインタ", row WV1's first PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records the inputs it is given, in a window's layer.
    ///
    /// Steps:
    /// - The part is given a primary pen's hover, a press with its barrel button held and its eraser, the lift, and a leave, with a
    ///   pressure of 0.25, a twist of 30 degrees, and tilts of 10 and -20 degrees.
    ///
    /// Expected:
    /// - WM_POINTERENTER and WM_POINTERUPDATE out of contact for the hover, WM_POINTERDOWN with the second button and its change,
    ///   WM_POINTERUP with the second button's lift, no leave at the lift, and WM_POINTERLEAVE at the leave; the barrel flag while the
    ///   button is held and the eraser flag always, a pressure of 256, a rotation of 30, and the tilts.
    /// </remarks>
    [UiFact]
    public void APen_StaysInRangeAfterItLifts()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, new FakeSite(1));
        placement.Calls.Clear();

        Give(web, Pen(PointerInputKind.Move, PointerButtons.None));
        Give(web, Pen(PointerInputKind.Down, PointerButtons.Right));
        Give(web, Pen(PointerInputKind.Up, PointerButtons.None));
        Give(web, Pen(PointerInputKind.Leave, PointerButtons.None));

        Assert.Equal(
            [
                "pointer 0x249 kind 3 id 1 frame 1 flags 0x2002 change 0 pressure 256 at 10,20 pen 0x4 rotation 30 tilt 10,-20",
                "pointer 0x245 kind 3 id 1 frame 2 flags 0x22002 change 0 pressure 256 at 10,20 pen 0x4 rotation 30 tilt 10,-20",
                "pointer 0x246 kind 3 id 1 frame 3 flags 0x12026 change 3 pressure 256 at 10,20 pen 0x5 rotation 30 tilt 10,-20",
                "pointer 0x247 kind 3 id 1 frame 4 flags 0x42002 change 4 pressure 256 at 10,20 pen 0x4 rotation 30 tilt 10,-20",
                "pointer 0x24A kind 3 id 1 frame 5 flags 0x2000 change 0 pressure 256 at 10,20 pen 0x4 rotation 30 tilt 10,-20",
            ],
            placement.Calls
        );
    }

    /// <summary>
    /// The cursor the page sets is the part's, and the window is told at once; a part that no window holds has none (design §5.0.6,
    /// "カーソル").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake whose page's cursor is 0x1234, in the layer of a window whose site counts the cursor's
    ///   changes.
    ///
    /// Steps:
    /// - The browser says the cursor changed. The window lets the part go.
    ///
    /// Expected:
    /// - The part's cursor is 0x1234 and the window was told once; after the window let it go, the part's cursor is 0.
    /// </remarks>
    [UiFact]
    public void ThePagesCursor_IsThePartsAndTheWindowIsTold()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement { Cursor = 0x1234 };
        var site = new FakeSite(1);
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, site);

        web.CursorChangedByPage();
        nint shown = web.View.Cursor;
        web.View.Detached();

        Assert.Equal((nint)0x1234, shown);
        Assert.Equal(1, site.CursorChanges);
        Assert.Equal(0, web.View.Cursor);
    }

    /// <summary>
    /// A drag of the OS over the part reaches the page as WebView2's drag, with the OS's data, the key state, and the pixel in the page;
    /// the page's effect comes back. A leave or a move reaches no page that the drag did not come over, and none after the drop (design
    /// §5.0.6, "OS からのドロップ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake whose page answers Move.
    ///
    /// Steps:
    /// - Give a move and a leave before any enter; an enter with data 7, the left button and Control, at (10.5, 20.5), Copy and Move allowed;
    ///   a move at (11.7, 20.2); a leave; an enter again; a drop with data 7; a move after it.
    ///
    /// Expected:
    /// - The fake has: the enter at 10,20 with the data, keys 0x9, and allowed 3; the move at 11,20; the leave; the enter; the drop with the
    ///   data; nothing before the first enter or after the drop.
    /// - The effects: none twice, then Move, Move, none, Move, Move, none.
    /// </remarks>
    [UiFact]
    public void AnOsDrag_ReachesThePageWithItsData()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        web.UsePlacement(placement, window: 1);
        placement.Calls.Clear();
        const DragEffects Allowed = DragEffects.Copy | DragEffects.Move;

        DragEffects[] effects =
        [
            Drag(NativeViewDropKind.Over, 0, 10.5f),
            Drag(NativeViewDropKind.Leave, 0, 0),
            Drag(NativeViewDropKind.Enter, 7, 10.5f),
            Drag(NativeViewDropKind.Over, 0, 11.7f),
            Drag(NativeViewDropKind.Leave, 0, 0),
            Drag(NativeViewDropKind.Enter, 7, 10.5f),
            Drag(NativeViewDropKind.Drop, 7, 10.5f),
            Drag(NativeViewDropKind.Over, 0, 10.5f),
        ];

        Assert.Equal(
            [
                "drag Enter data 7 keys 0x9 at 10,20 allowed 3",
                "drag Over data 0 keys 0x9 at 11,20 allowed 3",
                "drag Leave data 0 keys 0x0 at 0,0 allowed 0",
                "drag Enter data 7 keys 0x9 at 10,20 allowed 3",
                "drag Drop data 7 keys 0x9 at 10,20 allowed 3",
            ],
            placement.Calls
        );
        DragEffects none = DragEffects.None;
        DragEffects move = DragEffects.Move;
        Assert.Equal([none, none, move, move, none, move, move, none], effects);

        DragEffects Drag(NativeViewDropKind kind, nint data, float x) =>
            web.View.Drop(
                kind == NativeViewDropKind.Leave
                    ? new NativeViewDrop(kind, 0, 0, Vector2.Zero, DragEffects.None)
                    : new NativeViewDrop(kind, data, 0x9, new Vector2(x, x == 11.7f ? 20.2f : 20.5f), Allowed)
            );
    }

    /// <summary>
    /// A page that a transform zooms is drawn again at the zoom when the zoom has stayed the same for 300 ms, up to 4 times, and the
    /// window shrinks it by as much; while it moves, and above 4 times, nothing is asked of the browser (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records its calls, in a window at 125 % whose clock the test moves, in a box of 300 by
    ///   188 pixels.
    ///
    /// Steps:
    /// - The window tells zooms of 1.5, 2, and 2.5 with 200 ms between them, and then the clock goes on by 299 ms and by 1 ms. The zoom
    ///   goes to 6, and rests; then to 8, and rests. It goes to 0.5, and rests. It goes to 2 and, 100 ms later, back to 0.5.
    ///
    /// Expected:
    /// - The browser is given 1.25 and a page of 240 by 151 logical pixels at the start. It is then given 1.25 times 2.5, 4, and 1, each
    ///   300 ms after the zoom stopped, and nothing else; the window is given 2.5, 4, and 1 with them.
    /// </remarks>
    [UiFact]
    public void AZoomAtRest_DrawsThePageAgain_UpTo4Times()
    {
        var time = new TestTime();
        using var web = new WebViewController(null, supported: true, () => Runtime);
        web.UseDefaults("en", Color.FromRgb(0xFFFFFF), () => time);
        var placement = new FakePlacement();
        var site = new FakeSite(1);
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, site);
        web.View.Zoomed(1);
        web.View.Resized(300, 188, 1.25f);
        Assert.Equal(["scale 1.25", "bounds 240x151"], placement.Calls[^2..]);
        Assert.Equal([1f], site.ContentScales);
        placement.Calls.Clear();
        site.ContentScales.Clear();

        foreach (float zoom in (ReadOnlySpan<float>)[1.5f, 2, 2.5f])
        {
            time.Advance(TimeSpan.FromMilliseconds(200));
            web.View.Zoomed(zoom);
        }

        time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Empty(placement.Calls);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(["scale 3.125"], placement.Calls);

        Rest(6);
        Rest(8);
        Rest(0.5f);
        web.View.Zoomed(2);
        time.Advance(TimeSpan.FromMilliseconds(100));
        Rest(0.5f);

        Assert.Equal(["scale 3.125", "scale 5", "scale 1.25"], placement.Calls);
        Assert.Equal([2.5f, 4, 1], site.ContentScales);
        Assert.Equal(0, time.PendingTimers);

        void Rest(float zoom)
        {
            web.View.Zoomed(zoom);
            time.Advance(TimeSpan.FromMilliseconds(300));
        }
    }

    /// <summary>
    /// A page the window shows for the first time at a zoom is drawn at it at once, since no picture of it has to come to rest; a zoom
    /// that waits when the window lets go of the page is forgotten; and a window that goes to another display scale draws the page at
    /// the new one at once, at the zoom it was drawn for (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records its calls, in a window at 100 % whose clock the test moves, in a box of 300 by
    ///   200 pixels.
    ///
    /// Steps:
    /// - The window gives a layer at a zoom of 2. The zoom goes to 3, and the window lets go of the layer before it rests. The clock goes
    ///   on by a second. The window gives a layer at a zoom of 1. The window's scale becomes 1.5, and the box 450 by 300 pixels.
    ///
    /// Expected:
    /// - The browser is given 2 at once; nothing while there is no layer; 1 at the second layer; then 1.5 with a page of 300 by 200
    ///   logical pixels, as before. The window is given 2 and 1 for its layers, and 1 again at the new scale.
    /// </remarks>
    [UiFact]
    public void APageThatStartsZoomed_AndANewDisplayScale_AreDrawnAtOnce()
    {
        var time = new TestTime();
        using var web = new WebViewController(null, supported: true, () => Runtime);
        web.UseDefaults("en", Color.FromRgb(0xFFFFFF), () => time);
        var placement = new FakePlacement();
        var site = new FakeSite(1);
        web.UsePlacement(placement, window: 1);

        web.View.Attached(10, site);
        web.View.Zoomed(2);
        web.View.Resized(300, 200, 1);
        Assert.Equal(["scale 2", "bounds 300x200"], placement.Calls[^2..]);

        web.View.Zoomed(3);
        web.View.Detached();
        placement.Calls.Clear();
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(placement.Calls);

        web.View.Attached(10, site);
        web.View.Zoomed(1);
        web.View.Resized(300, 200, 1);
        Assert.Equal(["scale 1", "bounds 300x200"], placement.Calls[^2..]);

        placement.Calls.Clear();
        web.View.Resized(450, 300, 1.5f);
        Assert.Equal(["scale 1.5", "bounds 300x200"], placement.Calls);
        Assert.Equal([2f, 1, 1], site.ContentScales);
    }

    /// <summary>
    /// A page is drawn again for a zoom with at most 16,000,000 pixels, and the window stretches it from there; a box that has more by
    /// itself is drawn at its size (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records its calls, in a window at 100 % whose clock the test moves, at a zoom of 4.
    ///
    /// Steps:
    /// - The window gives a layer with a box of the width and the height, in physical pixels.
    ///
    /// Expected:
    /// - The browser and the window are given the scale: 4 up to a box of 1,000,000 pixels, the square root of 16,000,000 over the
    ///   box's pixels above it, and never less than 1.
    /// </remarks>
    /// <param name="width">The box's width.</param>
    /// <param name="height">The box's height.</param>
    /// <param name="expected">The scale the page is drawn at.</param>
    [UiTheory]
    [InlineData(1000, 999, 4f)]
    [InlineData(1000, 1000, 4f)]
    [InlineData(1000, 1001, 3.998f)]
    [InlineData(1920, 1020, 2.858f)]
    [InlineData(4000, 4000, 1f)]
    [InlineData(7680, 4320, 1f)]
    public void AZoomedPage_IsDrawnWithAtMost16MillionPixels(int width, int height, float expected)
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        var site = new FakeSite(1);
        web.UsePlacement(placement, window: 1);

        web.View.Attached(10, site);
        web.View.Zoomed(4);
        web.View.Resized(width, height, 1);

        float scale = Assert.Single(site.ContentScales);
        Assert.Equal(expected, scale, 0.001f);
        Assert.InRange(width * scale * height * scale, 0, Math.Max(16_000_100f, (float)width * height));
        if (expected > 1)
        {
            Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"scale {(double)scale}"), placement.Calls[^2]);
        }
    }

    /// <summary>
    /// A zoomed page whose box grows past the pixels it may have is drawn again at less when the box has come to rest, and at once when
    /// the window goes to another display scale (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records its calls, in a window at 100 % whose clock the test moves, at a zoom of 4 with a
    ///   box of 1,000 by 1,000 pixels.
    ///
    /// Steps:
    /// - The box becomes 2,000 by 1,000 and, 200 ms later, 2,000 by 2,000 pixels; the clock goes on by 299 ms and by 1 ms. The window's
    ///   scale becomes 2, and the box 4,000 by 4,000 pixels.
    ///
    /// Expected:
    /// - The browser is given only the two sizes until the box has been the same for 300 ms, then 2. At the new scale it is given the
    ///   size alone, since it draws at 2 already, the window's scale; the window is given 2 and then 1.
    /// </remarks>
    [UiFact]
    public void AZoomedPageWhoseBoxGrows_IsDrawnAtLess()
    {
        var time = new TestTime();
        using var web = new WebViewController(null, supported: true, () => Runtime);
        web.UseDefaults("en", Color.FromRgb(0xFFFFFF), () => time);
        var placement = new FakePlacement();
        var site = new FakeSite(1);
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, site);
        web.View.Zoomed(4);
        web.View.Resized(1000, 1000, 1);
        placement.Calls.Clear();
        site.ContentScales.Clear();

        web.View.Resized(2000, 1000, 1);
        time.Advance(TimeSpan.FromMilliseconds(200));
        web.View.Resized(2000, 2000, 1);
        time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(["bounds 2000x1000", "bounds 2000x2000"], placement.Calls);
        Assert.Empty(site.ContentScales);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal("scale 2", placement.Calls[^1]);
        placement.Calls.Clear();

        web.View.Resized(4000, 4000, 2);
        Assert.Equal(["bounds 2000x2000"], placement.Calls);
        Assert.Equal([2f, 1], site.ContentScales);
        Assert.Equal(0, time.PendingTimers);
    }

    /// <summary>
    /// The pointer and a drag reach a page drawn again for a zoom at its own pixel under the point, which is the box's times the zoom
    /// (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records the inputs it is given, in a window's layer, whose page was drawn for a zoom of 3.
    ///
    /// Steps:
    /// - The part is given a move of the mouse, a press of a touch, and a drag that enters, all at (10.5, 20.5) of the box.
    ///
    /// Expected:
    /// - The browser gets each at (31, 61).
    /// </remarks>
    [UiFact]
    public void AnInputOverAPageDrawnAgain_IsAtThePagesPixel()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, new FakeSite(1));
        web.View.Zoomed(3);
        web.View.Resized(300, 200, 1);
        placement.Calls.Clear();

        Give(web, Mouse(PointerInputKind.Move, PointerButton.None, PointerButtons.None));
        Give(web, Touch(PointerInputKind.Down, 1, PointerButtons.Left, primary: true));
        _ = web.View.Drop(new NativeViewDrop(NativeViewDropKind.Enter, 7, 0, new Vector2(10.5f, 20.5f), DragEffects.Copy));

        Assert.Equal(4, placement.Calls.Count);
        Assert.All(placement.Calls, static call => Assert.Contains(" at 31,61", call, StringComparison.Ordinal));
    }

    /// <summary>
    /// A zoom that moves allocates nothing in the page's part, in every frame it moves in (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake, in a window's layer, whose zoom has changed once since the page was shown.
    ///
    /// Steps:
    /// - The window tells a new zoom in each of the 1,000 iterations of <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - No byte is allocated in the measured windows.
    /// </remarks>
    [UiFact]
    public void AMovingZoom_AllocatesNothing()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        web.UsePlacement(new FakePlacement(), window: 1);
        web.View.Attached(10, new FakeSite(1));
        web.View.Zoomed(1);
        web.View.Resized(300, 200, 1);
        float zoom = 1;
        web.View.Zoomed(zoom += 0.01f);

        _ = PerformanceAssert.DoesNotAllocate(1_000, _ => web.View.Zoomed(zoom += 0.01f));
    }

    /// <summary>
    /// A page shown by the element waits for a zoom to rest on the clock of its window (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A controller placed through a fake that records its calls, shown by <see cref="Web.WebView"/> in an app with a virtual clock.
    ///
    /// Steps:
    /// - The window tells a zoom of 1 and then of 2. The app's clock goes on by 299 ms, and then by 1 ms.
    ///
    /// Expected:
    /// - The browser is given the scale 2 after the second wait, and nothing after the first.
    /// </remarks>
    [UiFact]
    public async Task AZoomInAnApp_RestsOnTheWindowsClock()
    {
        using var web = new WebViewController(null, supported: true, () => Runtime);
        var placement = new FakePlacement();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Web.WebView(web), English);
        web.UsePlacement(placement, window: 1);
        web.View.Attached(10, new FakeSite(1));
        web.View.Zoomed(1);
        web.View.Zoomed(2);
        placement.Calls.Clear();

        app.Time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Empty(placement.Calls);
        app.Time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(["scale 2"], placement.Calls);
    }

    /// <summary>
    /// WebView2's own controller is told to follow no monitor and to take the page's size in logical pixels, and is given the scale the
    /// page is drawn at (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A COM object whose table has, at the slots of <c>ICoreWebView2Controller3</c> in WebView2.h 1.0.4402.50 (29
    ///   <c>put_RasterizationScale</c>, 31 <c>put_ShouldDetectMonitorScaleChanges</c>, 35 <c>put_BoundsMode</c>), functions that record
    ///   what they are given.
    ///
    /// Steps:
    /// - Make the placement of the real browser with it, and set the scale 2.5.
    ///
    /// Expected:
    /// - The detection is turned off, the bounds mode is 1 (<c>USE_RASTERIZATION_SCALE</c>), and then the scale is 2.5.
    /// </remarks>
    [UiFact]
    public unsafe void TheRealBrowser_TakesItsScaleFromTheWindow()
    {
        ControllerCalls.Clear();
        void** table = stackalloc void*[36];
        new Span<nint>(table, 36).Clear();
        table[29] = (delegate* unmanaged<void*, double, int>)&PutScale;
        table[31] = (delegate* unmanaged<void*, int, int>)&PutDetect;
        table[35] = (delegate* unmanaged<void*, int, int>)&PutMode;
        void** controller = stackalloc void*[1];
        controller[0] = table;

        WebViewController.NewPlacement(null, controller, null).SetScale(2.5);

        Assert.Equal(["detect 0", "mode 1", "scale 2.5"], ControllerCalls);
    }

    private static readonly List<string> ControllerCalls = [];

    [UnmanagedCallersOnly]
    private static unsafe int PutScale(void* self, double scale) => Record($"scale {scale}");

    [UnmanagedCallersOnly]
    private static unsafe int PutDetect(void* self, int value) => Record($"detect {value}");

    [UnmanagedCallersOnly]
    private static unsafe int PutMode(void* self, int mode) => Record($"mode {mode}");

    private static int Record(string call)
    {
        ControllerCalls.Add(call);
        return 0;
    }

    private static void Give(WebViewController web, PointerInput input, int wheel = 0) =>
        web.View.Pointer(new NativeViewPointer(input.Kind, new Vector2(10.5f, 20.5f), Matrix3x2.Identity, input, wheel));

    private static PointerInput Mouse(
        PointerInputKind kind,
        PointerButton button,
        PointerButtons buttons,
        KeyModifiers modifiers = KeyModifiers.None,
        Vector2 delta = default
    ) => new(kind, 110, 220, button, buttons, modifiers, 1, TimeSpan.FromSeconds(1), PointerType.Mouse, delta);

    private static PointerInput Touch(PointerInputKind kind, int id, PointerButtons buttons, bool primary) =>
        new(
            kind,
            110,
            220,
            kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
            buttons,
            KeyModifiers.None,
            1,
            TimeSpan.FromSeconds(1),
            PointerType.Touch,
            PointerId: id,
            IsPrimary: primary,
            Pressure: 0.5f
        );

    private static PointerInput Pen(PointerInputKind kind, PointerButtons buttons) =>
        new(
            kind,
            110,
            220,
            kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Right : PointerButton.None,
            buttons,
            KeyModifiers.None,
            1,
            TimeSpan.FromSeconds(1),
            PointerType.Pen,
            PointerId: 1,
            Pressure: 0.25f,
            TiltX: 10,
            TiltY: -20,
            Twist: 30,
            PenFlags: PenFlags.Eraser
        );

    private sealed class FakePlacement : WebViewController.IBrowserPlacement, WebViewController.IBrowserInput
    {
        public List<string> Calls { get; } = [];

        public nint Cursor { get; init; }

        public void SetParent(nint window) => Calls.Add($"parent {window}");

        public void SetTarget(nint layer) => Calls.Add($"target {layer}");

        public void SetVisible(bool visible) => Calls.Add($"visible {visible}");

        public void SetBounds(int width, int height) => Calls.Add($"bounds {width}x{height}");

        public void SetScale(double scale) => Calls.Add($"scale {scale}");

        public void SendMouse(int kind, int keys, int data, int x, int y) => Calls.Add($"mouse 0x{kind:X} keys 0x{keys:X} data {data} at {x},{y}");

        public void SendPointer(int kind, in WebViewController.BrowserPointer pointer) =>
            Calls.Add(
                $"pointer 0x{kind:X} kind {pointer.Kind} id {pointer.PointerId} frame {pointer.FrameId} flags 0x{pointer.Flags:X} change {pointer.ButtonChange} "
                    + $"pressure {pointer.Pressure} at {pointer.X},{pointer.Y}"
                    + (
                        pointer.Kind == 3
                            ? $" pen 0x{pointer.PenFlags:X} rotation {pointer.Rotation} tilt {pointer.TiltX},{pointer.TiltY}"
                            : string.Empty
                    )
            );

        public nint ReadCursor() => Cursor;

        // The page answers Move, whatever is allowed.
        public int Drag(NativeViewDropKind kind, nint data, int keyState, int x, int y, int allowed)
        {
            Calls.Add($"drag {kind} data {data} keys 0x{keyState:X} at {x},{y} allowed {allowed}");
            return kind == NativeViewDropKind.Leave ? 0 : 2;
        }
    }

    private sealed class FakeSite(nint window) : INativeViewSite
    {
        public int Changes { get; private set; }

        public nint Window => window;

        public void ContentChanged() => Changes++;

        public int CursorChanges { get; private set; }

        public void CursorChanged() => CursorChanges++;

        public List<float> ContentScales { get; } = [];

        public void SetContentScale(INativeView view, float scale) => ContentScales.Add(scale);
    }
}
