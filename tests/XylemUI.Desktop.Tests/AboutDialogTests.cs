using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The about dialog (row B7's fifth PR, design §13.1, "The dialog and flyout group", "About"; the owner's answers to the questions of
// the fifth implementation, https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7646331256), over a headless window of
// 800 × 600. Its texts need HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in XylemUI.Primitives.Tests.
public sealed class AboutDialogTests
{
    private static readonly Uri Site = new("https://example.com/notes");

    private static readonly string[] LicenseTexts = ["Lib A", "MIT text", "Lib B", "BSD text"];

    /// <summary>
    /// The about dialog is a modal dialog titled "About" and the name, described by the version and the small print beside the
    /// icon, with the web site as a link that opens it; "Close", the default and cancel button, takes the first focus, and Enter
    /// and Esc close the dialog. With no licenses there is no "View licenses".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with an about dialog of "Notes", version "1.2", small print "(c) 2026", the site, and an icon box of 16 × 16 (an
    ///   Image named "Notes icon"), no licenses, open by a signal; English strings.
    ///
    /// Steps:
    /// - Open it; settle; read the dialog, the buttons, the focused node, and the bounds of the icon and the version. Click the
    ///   link's text; settle. Press Enter; settle; read the signal. Open it again; press Esc; settle; read the signal.
    ///
    /// Expected:
    /// - The dialog: Dialog, Modal, named "About Notes", described by two nodes, "1.2" and "(c) 2026". The buttons: "Close" alone,
    ///   focused. The icon: 16 × 16, before the version on its line (question 2: the icon beside the texts). The launcher opened
    ///   the site once. The signal false after Enter and after Esc; no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task About_NamedAndDescribed_TheLinkOpens_AndCloseIsDefaultAndCancel()
    {
        var open = Signal.Create(false);
        var info = new AboutInfo("Notes")
        {
            Version = "1.2",
            Legalese = "(c) 2026",
            Website = Site,
            Icon = () => Box().Width(16).Height(16).Accessible(new AccessibilityInfo { Role = SemanticsRole.Image, Name = "Notes icon" }),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => AboutDialog(open, info));
        open.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        string?[] described = [.. dialog.DescribedBy.Select(e => app.AccessibilityOf(e).Name)];
        string?[] buttons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        string? focused = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).Name;
        Rect icon = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Image, "Notes icon"))).Bounds;
        Rect version = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Text, "1.2"))).Bounds;
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Text, Site.OriginalString)), PointerButton.Left);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        bool afterEnter = open.Get();
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal("About Notes", dialog.Name);
        Assert.Equal(SemanticsStates.Modal, dialog.States & SemanticsStates.Modal);
        Assert.Equal(["1.2", "(c) 2026"], described);
        Assert.Equal(["Close"], buttons);
        Assert.Equal("Close", focused);
        Assert.Equal((16f, 16f), (icon.Width, icon.Height));
        Assert.True(icon.X + icon.Width <= version.X, $"The icon ({icon}) is not before the version ({version}).");
        Assert.True(
            icon.Y < version.Y + version.Height && version.Y < icon.Y + icon.Height,
            $"The icon ({icon}) is not beside the version ({version})."
        );
        Assert.Equal([Site], app.Launcher.Launched);
        Assert.False(afterEnter);
        Assert.False(open.Get());
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// With licenses, "View licenses" opens over the about dialog a dialog titled "Licenses" with each package's name and text, whose
    /// "Close" (and Esc) closes it alone and gives the focus back; the about dialog opened again starts with the licenses closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with an about dialog of "Notes" with two licenses, "Lib A" / "MIT text" and "Lib B" / "BSD text", open by a signal.
    ///
    /// Steps:
    /// - Open it; read the buttons and the focus. Click "View licenses"; settle; read the dialogs, the texts, and the focus. Press
    ///   Esc; settle; read the dialogs and the focus. Click "View licenses" again; click the licenses' "Close"; settle. Click "View
    ///   licenses" again; write false to the signal while the licenses are open; settle; open it again; settle; read the dialogs.
    ///
    /// Expected:
    /// - The buttons: "View licenses", "Close"; the focus on "Close", the default, though "View licenses" comes first. One dialog,
    ///   "Licenses", which hides the one behind it, the four texts there, the focus on its "Close". After Esc: the about dialog alone, the focus on
    ///   "View licenses". After the licenses' "Close": the about dialog alone. Opened again: one dialog.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Licenses_OpenOverTheAbout_AndCloseAlone()
    {
        var open = Signal.Create(false);
        var info = new AboutInfo("Notes") { Licenses = [new("Lib A", "MIT text"), new("Lib B", "BSD text")] };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => AboutDialog(open, info));
        open.Set(true);
        _ = app.PumpAndSettle();
        string?[] buttons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        string? first = FocusedName(app);
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "View licenses")), PointerButton.Left);
        _ = app.PumpAndSettle();
        string?[] stacked = [.. app.FindByRole(SemanticsRole.Dialog).Select(d => app.AccessibilityOf(d).Name)];
        bool texts = LicenseTexts.All(t => app.FindByRole(SemanticsRole.Text, t).Count == 1);
        (string? Name, bool InLicenses) focus = (FocusedName(app), app.Popups.Count == 2);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (int Dialogs, string? Focus) afterEsc = (app.FindByRole(SemanticsRole.Dialog).Count, FocusedName(app));
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "View licenses")), PointerButton.Left);
        _ = app.PumpAndSettle();
        Element licensesDialog = app.FindByRole(SemanticsRole.Dialog, "Licenses")[0];
        app.Pointer.Click(Assert.Single(Closes(app)), PointerButton.Left);
        _ = app.PumpAndSettle();
        bool licensesGone = !app.Tree.Nodes.IsAlive(licensesDialog.Node) && app.FindByRole(SemanticsRole.Dialog).Count == 1;
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "View licenses")), PointerButton.Left);
        _ = app.PumpAndSettle();
        open.Set(false);
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        int reopened = app.FindByRole(SemanticsRole.Dialog).Count;

        Assert.Equal(["View licenses", "Close"], buttons);
        Assert.Equal("Close", first);
        Assert.Equal(["Licenses"], stacked);
        Assert.True(texts);
        Assert.Equal(("Close", true), focus);
        Assert.Equal((1, "View licenses"), afterEsc);
        Assert.True(licensesGone);
        Assert.Equal(1, reopened);
    }

    /// <summary>
    /// The about dialog takes its options from its argument, else from the presenter provided where it is declared (question 5 of
    /// the fifth implementation), and makes its surface and its buttons with that presenter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A presenter that counts its surfaces and buttons and whose options paint a backdrop, provided around two about dialogs: one
    ///   with no options, one with options that paint nothing and name an alert dialog.
    ///
    /// Steps:
    /// - Open the first; settle; read whether its backdrop paints, and the counts. Close it; open the second; settle; read its
    ///   backdrop.
    ///
    /// Expected:
    /// - The first's backdrop paints; one surface, one button. The second's does not, and it is a dialog, not an alert dialog.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_OfTheArgumentOrThePresenter_AndThePresentersLook()
    {
        var presenter = new CountingPresenter(new DialogOptions { Backdrop = new Paint(new Color(0, 0, 0, 0x66)) });
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DialogPresenter.Current.Provide(presenter, () =>
                Column(
                    AboutDialog(first, new AboutInfo("One")),
                    AboutDialog(second, new AboutInfo("Two"), new DialogOptions { Kind = DialogKind.Alert })
                )
            )
        );
        first.Set(true);
        _ = app.PumpAndSettle();
        bool firstPainted = Painted(app, "About One");
        (int Surfaces, int Buttons) made = (presenter.Surfaces, presenter.Buttons);
        first.Set(false);
        second.Set(true);
        _ = app.PumpAndSettle();
        bool secondPainted = Painted(app, "About Two");

        Assert.True(firstPainted);
        Assert.Equal((1, 1), made);
        Assert.False(secondPainted);
    }

    /// <summary>
    /// The about dialog refuses a null signal, information, name, license, and license's package or text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root makes the dialogs below, each in a try.
    ///
    /// Steps:
    /// - Make an about dialog with each of the six nulls.
    ///
    /// Expected:
    /// - Six <see cref="ArgumentNullException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NullArguments_Throw()
    {
        var thrown = new List<Exception?>();
        var open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Record.Exception(() => AboutDialog(null!, new AboutInfo("A"))));
            thrown.Add(Record.Exception(() => AboutDialog(open, null!)));
            thrown.Add(Record.Exception(() => AboutDialog(open, new AboutInfo(null!))));
            thrown.Add(Record.Exception(() => AboutDialog(open, new AboutInfo("A") { Licenses = [null!] })));
            thrown.Add(Record.Exception(() => AboutDialog(open, new AboutInfo("A") { Licenses = [new(null!, "t")] })));
            thrown.Add(Record.Exception(() => AboutDialog(open, new AboutInfo("A") { Licenses = [new("p", null!)] })));
            return Box();
        });

        Assert.Equal(6, thrown.Count);
        Assert.All(thrown, e => Assert.IsType<ArgumentNullException>(e));
    }

    private static string? FocusedName(HeadlessApp app) => app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).Name;

    private static IReadOnlyList<Element> Closes(HeadlessApp app) => app.FindByRole(SemanticsRole.Button, "Close");

    private static bool Painted(HeadlessApp app, string title)
    {
        Element surface = Assert.Single(app.FindByRole(SemanticsRole.Dialog, title));
        NodeHandle backdrop = app.Tree.Nodes.GetRef(surface.Node).Parent;
        return app.Tree.Nodes.GetRef(backdrop).Visual?.Background is not null;
    }

    // The default look, counted, with options that paint a backdrop.
    private sealed class CountingPresenter(DialogOptions dialog) : DialogPresenter
    {
        public int Surfaces { get; private set; }

        public int Buttons { get; private set; }

        public override DialogOptions? Dialog => dialog;

        public override Element Surface(DialogSurface surface)
        {
            Surfaces++;
            return Column(DialogTitle(surface.Title!.Value), surface.Content!.Value, surface.Buttons);
        }

        public override Element Button(DialogButtonLook button, Action onClick)
        {
            Buttons++;
            return Primitive.Button(button.Label, onClick);
        }
    }
}
