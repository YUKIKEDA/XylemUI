using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What assistive technology sees while a modal popup is open (design §4.4.1, "Behind a modal popup", Issue #1747), read from the
// accessibility tree of a headless window: nothing of the window's own content but its minimize, maximize, and close buttons, of the
// popups behind the modal one only the text of the live ones, and all of it again, with the same ids, once the modal popup starts to
// leave. UiaTests.BehindModal.cs reads the same by UIA. The names are text, which needs HarfBuzz (Windows only until rows P04 and
// P06).
public sealed class BehindModalTests
{
    /// <summary>
    /// A modal dialog hides the window's content and comes to be all that is seen; what was hidden comes back with its ids.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with the button "Save", the edit "Name", and a live text "Saved"; a closed dialog with the button "OK".
    ///
    /// Steps:
    /// - Read the names of the buttons and the ids of the three; open the dialog and read the names of the buttons, whether the three
    ///   are seen, and what reading "Save" throws; close it and read again.
    ///
    /// Expected:
    /// - Save; then OK alone, none of the three seen, and <see cref="InvalidOperationException"/>; then Save, and the same ids.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ModalDialog_HidesTheWindowsContent_UntilItCloses()
    {
        var open = Signal.Create(false);
        Element save = default;
        Element name = default;
        Element saved = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                save = Primitive.Button("Save", static () => { }),
                name = Primitive.TextField(Signal.Create(string.Empty)),
                saved = Elements.Text("Saved").Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Live = SemanticsLive.Polite }),
                Primitive.Dialog(open, static () => Primitive.Button("OK", static () => { }))
            )
        );
        _ = app.PumpAndSettle();
        Element[] content = [save, name, saved];
        string[] before = Buttons(app);
        ulong[] ids = Ids(app, content);

        open.Set(true);
        _ = app.PumpAndSettle();
        string[] during = Buttons(app);
        bool[] seen = [.. content.Select(element => Sees(app, element))];
        Exception? thrown = Record.Exception(() => app.AccessibilityOf(save));
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((string[])["Save"], before);
        Assert.Equal((string[])["OK"], during);
        Assert.Equal([false, false, false], seen);
        _ = Assert.IsType<InvalidOperationException>(thrown);
        Assert.Equal((string[])["Save"], Buttons(app));
        Assert.Equal(ids, Ids(app, content));
    }

    /// <summary>
    /// The content comes back when the dialog starts to leave, not when its motion ends: the focus goes back to it then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with the button "Save"; an open dialog with the button "OK", which leaves over 100 ms.
    ///
    /// Steps:
    /// - Close the dialog, pump 10 ms, and read the names of the buttons.
    ///
    /// Expected:
    /// - Save and OK.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_ComesBack_WhenTheModalPopupStartsToLeave()
    {
        var open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Primitive.Button("Save", static () => { }),
                Primitive.Dialog(
                    open,
                    static () => Primitive.Button("OK", static () => { }),
                    new DialogOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)) }
                )
            )
        );
        _ = app.PumpAndSettle();
        string[] during = Buttons(app);

        open.Set(false);
        app.Pump(TimeSpan.FromMilliseconds(10));
        string[] leaving = Buttons(app);
        _ = app.PumpAndSettle();

        Assert.Equal((string[])["OK"], during);
        Assert.Equal((string[])["Save", "OK"], leaving);
    }

    /// <summary>
    /// Of two modal dialogs only the top one is seen, and a popup opened from it is seen too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with the button "Save" and two closed dialogs, "First" and "Second"; "Second" holds a closed flyout with "Third".
    ///
    /// Steps:
    /// - Open the first, the second, and the flyout, then close the flyout, the second, and the first; read the names of the buttons
    ///   after each.
    ///
    /// Expected:
    /// - First; Second; Second and Third; Second; First; Save.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoModalDialogs_OnlyTheTopOneIsSeen_WithThePopupsItOpened()
    {
        Signal<bool>[] open = [Signal.Create(false), Signal.Create(false), Signal.Create(false)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Primitive.Button("Save", static () => { }),
                Primitive.Dialog(open[0], static () => Primitive.Button("First", static () => { })),
                Primitive.Dialog(open[1], () =>
                    Primitive.Button("Second", static () => { }).Popup(open[2], static () => Primitive.Button("Third", static () => { }))
                )
            )
        );
        _ = app.PumpAndSettle();
        var seen = new List<string>();
        foreach ((int popup, bool to) in ((int, bool)[])[(0, true), (1, true), (2, true), (2, false), (1, false), (0, false)])
        {
            open[popup].Set(to);
            _ = app.PumpAndSettle();
            seen.Add(string.Join(",", Buttons(app)));
        }

        Assert.Equal(["First", "Second", "Second,Third", "Second", "First", "Save"], seen);
    }

    /// <summary>
    /// The window's minimize, maximize, and close buttons stay while a modal dialog is open, and the rest of the title bar goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window drawn without the OS's title bar: a title bar with the button "Search" and the three buttons; a closed dialog with
    ///   the button "OK".
    ///
    /// Steps:
    /// - Open the dialog; read the names of the buttons and the count of title bars, the tree's kept buttons and their boxes; close
    ///   it and read the names again.
    ///
    /// Expected:
    /// - Minimize, Maximize, Close, OK and no title bar; the three are kept, each in its box in the window; then Search and the
    ///   three, and none is kept.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowButtons_StayBehindAModalDialog_AndTheRestOfTheTitleBarGoes()
    {
        var open = Signal.Create(false);
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                buttons =
                [
                    Primitive.TitleBarButton(WindowControlArea.Minimize, Box().Width(10).Height(10)),
                    Primitive.TitleBarButton(WindowControlArea.Maximize, Box().Width(10).Height(10)),
                    Primitive.TitleBarButton(WindowControlArea.Close, Box().Width(10).Height(10)),
                ];
                return Column(
                    Primitive.TitleBar(Row(Primitive.Button("Search", static () => { }), Row(buttons[0], buttons[1], buttons[2]))),
                    Primitive.Dialog(open, static () => Primitive.Button("OK", static () => { }))
                );
            },
            new HeadlessOptions
            {
                TitleBar = TitleBarKind.Custom,
                SupportedLocales = [CldrLocales.En],
                SystemLocales = ["en"],
            }
        );
        _ = app.PumpAndSettle();
        Rect[] boxes = [.. buttons.Select(button => app.AccessibilityOf(button).Bounds)];

        open.Set(true);
        _ = app.PumpAndSettle();
        string[] during = Buttons(app);
        int bars = app.FindByRole(SemanticsRole.TitleBar).Count;
        AccessibilityTree.KeptNode[] kept = app.AccessibilityTree().KeptButtons.ToArray();
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((string[])["Minimize", "Maximize", "Close", "OK"], during);
        Assert.Equal(0, bars);
        Assert.Equal(buttons.Select(static button => button.Node), kept.Select(static button => button.Node.Node));
        Assert.Equal(boxes, kept.Select(static button => button.Bounds));
        Assert.Equal((string[])["Search", "Minimize", "Maximize", "Close"], Buttons(app));
        Assert.Equal(0, app.AccessibilityTree().KeptButtons.Length);
    }

    /// <summary>
    /// A toast behind a modal dialog, open before it or shown while it is open, tells its text and not its buttons, which come back
    /// when the dialog closes; the toast's node, whose name is its text, is the same throughout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dialog with the button "OK"; a toast "Removed" with the action "Undo", shown before the dialog opens in the first case and
    ///   while it is open in the second.
    ///
    /// Steps:
    /// - With both open, read the names of the statuses and of the buttons, and the toast's id; close the dialog and read the buttons
    ///   and the id again.
    ///
    /// Expected:
    /// - One status, "Removed"; OK alone, then Undo and Close; the same id.
    /// </remarks>
    /// <param name="before">Whether the toast is shown before the dialog opens.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToastBehindAModalDialog_TellsItsText_AndItsButtonsComeBack(bool before)
    {
        var open = Signal.Create(false);
        ToastHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Toasts.Use(
                new ToastHostOptions { Panel = parts => Row(parts.Title, parts.Action!.Value, parts.CloseButton.Width(20).Height(20)) }
            );
            return Column(Primitive.Dialog(open, static () => Primitive.Button("OK", static () => { })));
        });
        _ = app.PumpAndSettle();
        open.Set(!before);
        app.Pump(TimeSpan.FromMilliseconds(10));
        _ = host!.Show(new ToastRequest("Removed") { Action = new ToastAction("Undo", static () => { }) });
        app.Pump(TimeSpan.FromMilliseconds(10));
        open.Set(true);
        app.Pump(TimeSpan.FromMilliseconds(10));

        Element status = Assert.Single(app.FindByRole(SemanticsRole.Status));
        string[] during = Buttons(app);
        string? told = app.AccessibilityOf(status).Name;
        ulong[] ids = Ids(app, [status]);
        open.Set(false);
        app.Pump(TimeSpan.FromMilliseconds(10));

        Assert.Equal((string[])["OK"], during);
        Assert.Equal("Removed", told);
        Assert.Equal((string[])["Undo", "Close"], Buttons(app));
        Assert.Equal(ids, Ids(app, [.. app.FindByRole(SemanticsRole.Status)]));
    }

    /// <summary>
    /// A toast shown from inside a modal dialog goes behind it, and tells its text and not its buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open dialog whose content takes a toast host and has the button "OK".
    ///
    /// Steps:
    /// - Show the toast "Copied" from the dialog's host; read the names of the statuses and of the buttons.
    ///
    /// Expected:
    /// - One status, "Copied"; OK alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToastShownFromInsideTheModalDialog_TellsItsTextToo()
    {
        ToastHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Primitive.Dialog(Signal.Create(true), () =>
                {
                    host = Toasts.Use(new ToastHostOptions { Panel = parts => Row(parts.Title, parts.CloseButton.Width(20).Height(20)) });
                    return Primitive.Button("OK", static () => { });
                })));
        _ = app.PumpAndSettle();

        _ = host!.Show(new ToastRequest("Copied"));
        app.Pump(TimeSpan.FromMilliseconds(10));

        Element status = Assert.Single(app.FindByRole(SemanticsRole.Status));
        Assert.Equal("Copied", app.AccessibilityOf(status).Name);
        Assert.Equal((string[])["OK"], Buttons(app));
    }

    private static string[] Buttons(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.Button).Select(button => app.AccessibilityOf(button).Name ?? string.Empty)];

    private static bool Sees(HeadlessApp app, Element element)
    {
        AccessibilityTree accessibility = app.AccessibilityTree();
        return accessibility.Find(element.Node) is { } node && !accessibility.IsHidden(node);
    }

    private static ulong[] Ids(HeadlessApp app, Element[] elements)
    {
        AccessibilityTree accessibility = app.AccessibilityTree();
        return [.. elements.Select(element => accessibility.Find(element.Node)!.Id.Value)];
    }
}
