using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The flyout and the popconfirm (row B7's second PR, design §13.1, "The dialog and flyout group", "Flyout", "Popconfirm",
// "Closing", "Keys") in a headless window of 800 × 600. The opener is a focusable box of 100 × 30 at the top left whose press opens
// the popup; a box of 200 × 100 below it counts the presses that reach it. The popconfirm's buttons are boxes made by a presenter
// with no text, so that the tests need no shaping and run on every host.
public sealed class FlyoutTests
{
    /// <summary>
    /// A flyout and a dialog that opened well and whose content throws the next time are reported and show the error node, as any popup
    /// (design §2.2.2, "未処理の例外の行き先"); the app goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, focused, with a closed flyout or dialog whose content has nothing focusable and throws the second time it is made.
    ///
    /// Steps:
    /// - Open it, close it, and open it again; settle after each. Read the reports and the popups; close it and settle.
    ///
    /// Expected:
    /// - One report, of Build, with the content's exception; one popup, and none after the close; the opener focused.
    /// </remarks>
    /// <param name="modal">Whether it is a dialog.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ContentThatThrowsTheSecondTime_IsReported(bool modal)
    {
        var open = Signal.Create(false);
        int made = 0;
        var thrown = new InvalidOperationException("The content failed.");
        Element Content() => ++made == 2 ? throw thrown : Box().Width(50).Height(20);
        Element opener = default;
        await using Scene scene = await Scene.StartAsync(open, box =>
            modal ? Column(opener = box, Dialog(open, Content)) : opener = box.Flyout(open, Content)
        );
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(opener));
        foreach (bool now in new[] { true, false, true })
        {
            open.Set(now);
            _ = app.PumpAndSettle();
        }

        ErrorReport report = Assert.Single(app.TakeExceptions());
        int popups = app.Popups.Count;
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((thrown, ExceptionSource.Build), (report.Exception, report.Source));
        Assert.Equal((1, 0), (popups, app.Popups.Count));
        Assert.Equal(opener.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A flyout focuses its first focusable node when it opens, keeps Tab in it, and gives the focus back on Esc; assistive
    /// technology reads a dialog that is not modal, named "Dialog" when neither a title nor its opener names it, and the opener
    /// expanded while it is open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, focused, and a closed flyout of two focusable boxes of 50 × 20.
    ///
    /// Steps:
    /// - Open it and settle; read the focus and the flyout's node; Tab twice, reading the focus; Esc and settle.
    ///
    /// Expected:
    /// - Open: the first box focused; the flyout's role Dialog without Modal, named "Dialog"; the opener expanded. Tab: the second
    ///   box, then the first. Esc: no popup, the signal false, the opener focused and not expanded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Flyout_FocusesItsFirstNode_KeepsTab_AndGivesTheFocusBackOnEsc()
    {
        var open = Signal.Create(false);
        Element first = default;
        Element second = default;
        await using Scene scene = await Scene.StartAsync(open, opener =>
            opener.Flyout(open, () => Column(first = Box().Width(50).Height(20).Focusable(), second = Box().Width(50).Height(20).Focusable()))
        );
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Opener));

        open.Set(true);
        _ = app.PumpAndSettle();
        var focused = new List<NodeHandle> { app.Tree.MainWindow.Focus.Focused };
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        bool? expanded = app.AccessibilityOf(scene.Opener).IsExpanded;
        for (int tab = 0; tab < 2; tab++)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
        }

        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal([first.Node, second.Node, first.Node], focused);
        Assert.Equal(SemanticsStates.None, dialog.States & SemanticsStates.Modal);
        Assert.Equal("Dialog", dialog.Name);
        Assert.True(expanded);
        Assert.Empty(app.Popups);
        Assert.False(open.Get());
        Assert.Equal(scene.Opener.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.False(app.AccessibilityOf(scene.Opener).IsExpanded);
    }

    /// <summary>
    /// A flyout with no title is named by its anchor, in the anchor's words as they change, while no title made in its content names
    /// it in the anchor's place, and by the anchor again when the title goes; a popconfirm with no title is named by its anchor too (design §13.1, "題と本文", the owner's
    /// decision on PR #1443).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button node named by a signal "Flyout" with a closed flyout of a box and, while a second signal is true, a title: a
    ///   group named "Title". A button node "Remove" with a closed popconfirm of a box and "Remove" (true, default) and "Cancel"
    ///   (false, Cancel), made by a presenter of boxes.
    ///
    /// Steps:
    /// - Open the flyout and settle; read the node of role Dialog. Name the anchor "フライアウト" and settle; read. Show the title
    ///   and settle; read. Hide the title and settle; read. Close it, open the popconfirm, and settle; read its node of role Dialog.
    ///
    /// Expected:
    /// - The flyout named "Flyout", labelled by the anchor; then "フライアウト"; then "Title", labelled by the title alone; then
    ///   "フライアウト" again, labelled by the anchor alone. The
    ///   popconfirm named "Remove", labelled by its anchor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FlyoutAndPopconfirm_WithNoTitle_AreNamedByTheirAnchor_UntilATitleNamesThem()
    {
        var flyout = Signal.Create(false);
        var popconfirm = Signal.Create(false);
        var titled = Signal.Create(false);
        var anchorName = Signal.Create("Flyout");
        Element flyoutAnchor = default;
        Element popconfirmAnchor = default;
        Element title = default;
        DialogButton<bool>[] buttons = [new("Remove", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DialogPresenter.Current.Provide(new BoxPresenter(), () => Column(flyoutAnchor = FlyoutAnchor(), popconfirmAnchor = PopconfirmAnchor()))
        );

        Element FlyoutAnchor() =>
            Box()
                .Width(100)
                .Height(30)
                .Accessible(Computed.Create(() => new AccessibilityInfo { Role = SemanticsRole.Button, Name = anchorName.Get() }))
                .Flyout(flyout, () => Column(Box().Width(50).Height(20), Show(titled, () => title = DialogTitle(TitleBox()))));

        Element PopconfirmAnchor() =>
            Box()
                .Width(100)
                .Height(30)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Remove" })
                .Popconfirm(popconfirm, () => Box().Width(50).Height(20), buttons, static _ => { });

        static Element TitleBox() => Box().Width(50).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Title" });

        AccessibilityNodeInfo Read() => app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));

        flyout.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo byAnchor = Read();
        anchorName.Set("フライアウト");
        _ = app.PumpAndSettle();
        string? renamed = Read().Name;
        titled.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo byTitle = Read();
        titled.Set(false);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo untitled = Read();
        flyout.Set(false);
        popconfirm.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo asked = Read();

        Assert.Equal("Flyout", byAnchor.Name);
        Assert.Equal([flyoutAnchor], byAnchor.LabelledBy);
        Assert.Equal("フライアウト", renamed);
        Assert.Equal("Title", byTitle.Name);
        Assert.Equal([title], byTitle.LabelledBy);
        Assert.Equal("フライアウト", untitled.Name);
        Assert.Equal([flyoutAnchor], untitled.LabelledBy);
        Assert.Equal("Remove", asked.Name);
        Assert.Equal([popconfirmAnchor], asked.LabelledBy);
    }

    /// <summary>
    /// A flyout with nothing focusable in it focuses its content's box, which Tab does not stop at, so that Esc still closes it and
    /// the focus comes back (PR #1067's question 11).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, focused, and a closed flyout of a box of 50 × 20 that takes no focus.
    ///
    /// Steps:
    /// - Open it and settle; read the focused node; Tab and read it; Esc and settle.
    ///
    /// Expected:
    /// - The flyout's node, the one of role Dialog, focused, and still after Tab. Esc: no popup, the opener focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Flyout_NothingFocusable_FocusesItsBox()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(open, opener => opener.Flyout(open, () => Box().Width(50).Height(20)));
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Opener));

        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle box = Assert.Single(app.FindByRole(SemanticsRole.Dialog)).Node;
        NodeHandle opened = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle afterTab = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(box, opened);
        Assert.Equal(box, afterTab);
        Assert.Empty(app.Popups);
        Assert.Equal(scene.Opener.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A press outside a flyout closes it and goes no further: a press on the opener only closes it, and a press on the box behind
    /// counts nothing. A press inside it keeps it open; the window's deactivation closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, whose press writes true to the signal, the counting box, and a closed flyout of a box of 50 × 20.
    ///
    /// Steps:
    /// - Click the opener; click inside the flyout; click the opener; read. Click the opener; click the counting box; read. Click
    ///   the opener; make the window inactive; read. Settle after each step.
    ///
    /// Expected:
    /// - Open after the first click and after the click inside; closed after the click on the opener, and the opener's press not
    ///   run again. Closed after the click on the counting box, which counted none. Closed after the deactivation, the signal false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Flyout_OutsidePress_ClosesAndStops_AndDeactivationCloses()
    {
        var open = Signal.Create(false);
        Element inside = default;
        await using Scene scene = await Scene.StartAsync(open, opener => opener.Flyout(open, () => inside = Box().Width(50).Height(20)));
        HeadlessApp app = scene.App;
        var seen = new List<bool>();
        void Click(Element element)
        {
            app.Pointer.Click(element);
            _ = app.PumpAndSettle();
        }

        Click(scene.Opener);
        Click(inside);
        seen.Add(open.Get());
        Click(scene.Opener);
        seen.Add(open.Get());
        int opens = scene.Opens;
        Click(scene.Opener);
        Click(scene.Behind);
        seen.Add(open.Get());
        Click(scene.Opener);
        app.SetActive(false);
        _ = app.PumpAndSettle();
        seen.Add(open.Get());

        Assert.Equal([true, false, false, false], seen);
        Assert.Equal(1, opens);
        Assert.Equal(0, scene.Behind.Count);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// In a flyout with a button row, Enter presses the default button, and Esc closes the flyout without pressing the cancel button
    /// (design §13.1, "Closing": a flyout closes on Esc).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed flyout of a focusable box of 50 × 20 and a row of "OK" (1, default) and "Cancel" (2, Cancel), whose choice is
    ///   recorded.
    ///
    /// Steps:
    /// - Open it; Enter; read. Esc and settle.
    ///
    /// Expected:
    /// - Enter chose 1 and left the flyout open (closing is the app's); Esc chose nothing more, and closed it, the signal false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Flyout_WithARow_EnterPressesTheDefault_AndEscCloses()
    {
        var open = Signal.Create(false);
        var chosen = new List<int>();
        DialogButton<int>[] buttons = [new("OK", 1) { IsDefault = true }, new("Cancel", 2, DialogButtonKind.Cancel)];
        var presenter = new BoxPresenter();
        await using Scene scene = await Scene.StartAsync(open, opener =>
            opener.Flyout(open, () =>
                Column(
                    Box().Width(50).Height(20).Focusable(),
                    DialogButtons(buttons, chosen.Add, new DialogButtonsOptions { Button = presenter.Button })
                )
            )
        );
        HeadlessApp app = scene.App;

        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        bool stayed = app.Popups.Count == 1;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal([1], chosen);
        Assert.True(stayed);
        Assert.Empty(app.Popups);
        Assert.False(open.Get());
    }

    /// <summary>
    /// A popconfirm's button closes it and then calls the choice with its value; Enter presses its default button; the first focus
    /// is the least harmful button of a destructive confirmation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, focused, and a closed popconfirm of a box of 50 × 20 and two buttons: "Delete" (true, default, destructive) and
    ///   "Cancel" (false, Cancel). Its choice records the value and whether the popup was open then.
    ///
    /// Steps:
    /// - Open it; read the focused button. Click "Delete". Open it again, which focuses "Cancel"; press Enter. Settle after each
    ///   step.
    ///
    /// Expected:
    /// - The first focus on "Cancel". After the click: (true, closed). Enter on "Cancel", a button that takes Enter, presses it:
    ///   (false, closed). The opener focused at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popconfirm_ButtonClosesThenChooses_AndTheFirstFocusIsTheLeastHarmful()
    {
        var open = Signal.Create(false);
        var chosen = new List<(bool Value, bool Open)>();
        DialogButton<bool>[] buttons =
        [
            new("Delete", true) { IsDefault = true, IsDestructive = true },
            new("Cancel", false, DialogButtonKind.Cancel),
        ];
        var presenter = new BoxPresenter();
        await using Scene scene = await Scene.StartAsync(open, opener =>
            DialogPresenter.Current.Provide(presenter, () =>
                opener.Popconfirm(open, () => Box().Width(50).Height(20), buttons, value => chosen.Add((value, open.Peek())))
            )
        );
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Opener));

        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle first = app.Tree.MainWindow.Focus.Focused;
        NodeHandle cancel = presenter.Made["Cancel"].Node;
        app.Pointer.Click(presenter.Made["Delete"]);
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal(cancel, first);
        Assert.Equal([(true, false), (false, false)], chosen);
        Assert.Empty(app.Popups);
        Assert.Equal(scene.Opener.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Enter from a node of a popconfirm's content that is no button presses the default button, and a disabled default takes no
    /// Enter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed popconfirm of a focusable box of 50 × 20 and "OK" (true, default, enabled by a signal) and "Cancel" (false,
    ///   Cancel).
    ///
    /// Steps:
    /// - Open it; the box is focused; turn "OK" off; Enter; read. Turn it on; Enter. Settle after each step.
    ///
    /// Expected:
    /// - Still open with no choice after the first Enter; then the choice true, and closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popconfirm_EnterFromTheContent_PressesTheEnabledDefault()
    {
        var open = Signal.Create(false);
        var enabled = Signal.Create(true);
        var chosen = new List<bool>();
        Element field = default;
        DialogButton<bool>[] buttons = [new("OK", true) { IsDefault = true, Enabled = enabled }, new("Cancel", false, DialogButtonKind.Cancel)];
        await using Scene scene = await Scene.StartAsync(open, opener =>
            DialogPresenter.Current.Provide(new BoxPresenter(), () =>
                opener.Popconfirm(open, () => field = Box().Width(50).Height(20).Focusable(), buttons, chosen.Add)
            )
        );
        HeadlessApp app = scene.App;

        open.Set(true);
        _ = app.PumpAndSettle();
        bool fieldFocused = app.Tree.MainWindow.Focus.Focused == field.Node;
        enabled.Set(false);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        bool stayed = open.Get() && chosen.Count == 0;
        enabled.Set(true);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.True(fieldFocused);
        Assert.True(stayed);
        Assert.Equal([true], chosen);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// Esc, a press outside, the window's deactivation, and false written by the app each close a popconfirm and choose false once;
    /// Esc does not press its cancel button, and the press outside goes no further.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener and the counting box, and a closed popconfirm of a box of 50 × 20 with "OK" (true, default) and "Cancel"
    ///   (false, Cancel), whose press is counted apart.
    ///
    /// Steps:
    /// - Four times, open it and close it: Esc; a click on the counting box; the window made inactive (and active again); false
    ///   written to the signal. Settle after each step.
    ///
    /// Expected:
    /// - The choice false four times, no popup, the cancel button's own press not run, and the counting box counted none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popconfirm_ClosingWithNoButton_ChoosesFalseOnce()
    {
        var open = Signal.Create(false);
        var chosen = new List<bool>();
        DialogButton<bool>[] buttons = [new("OK", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)];
        var presenter = new BoxPresenter();
        await using Scene scene = await Scene.StartAsync(open, opener =>
            DialogPresenter.Current.Provide(presenter, () => opener.Popconfirm(open, () => Box().Width(50).Height(20), buttons, chosen.Add))
        );
        HeadlessApp app = scene.App;
        void Open()
        {
            open.Set(true);
            _ = app.PumpAndSettle();
        }

        Open();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Open();
        app.Pointer.Click(scene.Behind);
        _ = app.PumpAndSettle();
        Open();
        app.SetActive(false);
        _ = app.PumpAndSettle();
        app.SetActive(true);
        Open();
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal([false, false, false, false], chosen);
        Assert.Empty(app.Popups);
        Assert.Equal(0, presenter.Presses);
        Assert.Equal(0, scene.Behind.Count);
    }

    /// <summary>
    /// A scroll of a container the popconfirm's anchor is in closes it and chooses false, the fifth way of closing with no button
    /// (design §13.1, "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor of 100 × 30 inside a scroll container 200 px tall of 1,000 px of content, with a closed popconfirm of a box of
    ///   50 × 20 and "OK" (true, default) and "Cancel" (false, Cancel).
    ///
    /// Steps:
    /// - Open it and settle; scroll the container 40 px down and settle.
    ///
    /// Expected:
    /// - No popup, the signal false, and the choice false once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popconfirm_AnchorScroll_ClosesAndChoosesFalse()
    {
        var open = Signal.Create(false);
        var chosen = new List<bool>();
        DialogButton<bool>[] buttons = [new("OK", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)];
        Element scroller = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DialogPresenter.Current.Provide(new BoxPresenter(), () =>
            {
                Element inner = Column(
                    Box().Width(100).Height(30).Popconfirm(open, () => Box().Width(50).Height(20), buttons, chosen.Add),
                    Box().Width(100).Height(970)
                );
                return scroller = Box(inner).Height(200).Overflow(Overflow.Scroll, Overflow.Scroll);
            }));

        open.Set(true);
        _ = app.PumpAndSettle();
        bool opened = app.Popups.Count == 1;
        _ = app.Tree.ScrollStateFor(scroller.Node).SetOffset(new System.Numerics.Vector2(0, 40));
        _ = app.PumpAndSettle();

        Assert.True(opened);
        Assert.Empty(app.Popups);
        Assert.False(open.Get());
        Assert.Equal([false], chosen);
    }

    /// <summary>
    /// A popconfirm refuses no button, two cancel buttons, and two default buttons before it makes anything.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three lists: empty; two of the kind Cancel; two marked IsDefault.
    ///
    /// Steps:
    /// - Make a popconfirm of each on a box.
    ///
    /// Expected:
    /// - ArgumentException each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popconfirm_BrokenButtons_Throw()
    {
        DialogButton<bool>[][] broken =
        [
            [],
            [new("a", true, DialogButtonKind.Cancel), new("b", false, DialogButtonKind.Cancel)],
            [new("a", true) { IsDefault = true }, new("b", false) { IsDefault = true }],
        ];
        int thrown = 0;
        var open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            foreach (DialogButton<bool>[] buttons in broken)
            {
                try
                {
                    _ = Box().Popconfirm(open, () => Box(), buttons, _ => { });
                }
                catch (ArgumentException)
                {
                    thrown++;
                }
            }

            return Box();
        });

        Assert.Equal(3, thrown);
    }

    // A presenter whose buttons are boxes of 40 × 20 with no text, kept by label, whose own press is counted apart from the choice.
    private sealed class BoxPresenter : DialogPresenter
    {
        public Dictionary<string, Element> Made { get; } = [];

        public int Presses { get; private set; }

        public override Element Surface(DialogSurface surface) => Column(surface.Buttons);

        public override Element Button(DialogButtonLook button, Action onClick)
        {
            Element made = Primitive.Button(Box().Width(40).Height(20), () =>
            {
                Presses += button.Kind == DialogButtonKind.Cancel ? 1 : 0;
                onClick();
            });
            Made[button.Label] = made;
            return made;
        }
    }

    /// <summary>
    /// A transient flyout leaves the focus where it is; a press outside it closes it and goes on to the node under it, and Esc
    /// closes it; each writes false to the signal (design §13.1, "Flyout", "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, focused, and a closed transient flyout of a focusable box of 50 × 20.
    ///
    /// Steps:
    /// - Open it; settle; read the focus. Click the counting box; settle; read. Open it; settle; Esc; settle; read.
    ///
    /// Expected:
    /// - The opener still focused while open. After the click: no popup, the signal false, the box counted 1. After Esc: no popup,
    ///   the signal false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TransientFlyout_LeavesTheFocus_AndOutsidePressAndEscClose()
    {
        var open = Signal.Create(false);
        var transient = new FlyoutOptions { ShowMode = FlyoutShowMode.Transient };
        await using Scene scene = await Scene.StartAsync(open, opener =>
            opener.Flyout(open, () => Box().Width(50).Height(20).Focusable(), transient)
        );
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Opener));

        open.Set(true);
        _ = app.PumpAndSettle();
        bool focusStayed = app.Tree.MainWindow.Focus.Focused == scene.Opener.Node;
        int shown = app.Popups.Count;
        app.Pointer.Click(scene.Behind);
        _ = app.PumpAndSettle();
        (int Popups, bool Open, int Count) afterPress = (app.Popups.Count, open.Peek(), scene.Behind.Count);
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.True(focusStayed);
        Assert.Equal(1, shown);
        Assert.Equal((0, false, 1), afterPress);
        Assert.Empty(app.Popups);
        Assert.False(open.Peek());
    }

    /// <summary>
    /// A press on the anchor of an open transient flyout closes it, and the click that writes true does not open it again; the next
    /// click does. A press whose pointer leaves the anchor ends that, so that the app's next true opens it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The opener, whose click writes true, and a closed transient flyout of a box of 50 × 20.
    ///
    /// Steps:
    /// - Click the opener; settle; read. Click it; settle; read. Click it; settle; read. Press it; move the pointer away and release;
    ///   settle; write true; settle; read.
    ///
    /// Expected:
    /// - Open after the first click; closed with the signal false after the second, though the click wrote true; open after the
    ///   third. After the press that left: closed, then open on the app's true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TransientFlyout_AnchorPressCloses_AndDoesNotReopen()
    {
        var open = Signal.Create(false);
        var transient = new FlyoutOptions { ShowMode = FlyoutShowMode.Transient };
        await using Scene scene = await Scene.StartAsync(open, opener => opener.Flyout(open, () => Box().Width(50).Height(20), transient));
        HeadlessApp app = scene.App;
        var seen = new List<(int Popups, bool Open)>();
        void Read() => seen.Add((app.Popups.Count, open.Peek()));

        for (int click = 0; click < 3; click++)
        {
            app.Pointer.Click(scene.Opener);
            _ = app.PumpAndSettle();
            Read();
        }

        (int x, int y) = app.CenterOf(scene.Opener);
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        Read();
        app.Pointer.Move(700, 500);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal([(1, true), (0, false), (1, true), (0, false), (1, true)], seen);
        Assert.Equal(3, scene.Opens);
    }

    /// <summary>
    /// When the press that closed a transient flyout on its anchor writes no true, the mark stays while the pointer stays on the
    /// anchor: the next true the app writes is refused once and goes back to false. The pointer leaving the anchor ends the mark
    /// (PR #1137's question 1, WinUI's <c>Button_SuppressFlyoutOpening</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 100 × 30 with no click of its own, with a closed transient flyout of a box of 50 × 20.
    ///
    /// Steps:
    /// - Write true; settle. Click the box; settle; read. Write true; settle; read. Write true; settle; read. Click the box, which
    ///   closes the flyout again; move the pointer away; write true; settle; read.
    ///
    /// Expected:
    /// - Closed by the click; the first true refused (no popup, the signal false); the next true opens it; after the pointer left,
    ///   the true opens it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TransientFlyout_StaleMark_RefusesOneTrue_UntilThePointerLeaves()
    {
        var open = Signal.Create(false);
        var transient = new FlyoutOptions { ShowMode = FlyoutShowMode.Transient };
        Element anchor = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(anchor = Box().Width(100).Height(30).Flyout(open, () => Box().Width(50).Height(20), transient), Box().Height(300))
        );
        _ = app.PumpAndSettle();
        var seen = new List<(int Popups, bool Open)>();
        void Write(bool value)
        {
            open.Set(value);
            _ = app.PumpAndSettle();
        }

        Write(true);
        app.Pointer.Click(anchor);
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, open.Peek()));
        Write(true);
        seen.Add((app.Popups.Count, open.Peek()));
        Write(true);
        seen.Add((app.Popups.Count, open.Peek()));
        app.Pointer.Click(anchor);
        app.Pointer.Move(700, 500);
        Write(true);
        seen.Add((app.Popups.Count, open.Peek()));

        Assert.Equal([(0, false), (0, false), (1, true), (1, true)], seen);
    }

    /// <summary>
    /// A transient flyout closes on the window's deactivation and on a scroll of a container its anchor is in, and writes false to
    /// the signal each time (design §13.1, "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container of height 200 that scrolls, holding a box of 100 × 30 with a closed transient flyout of a box of 50 × 20, above
    ///   a box of height 970.
    ///
    /// Steps:
    /// - Open it; settle; make the window inactive; settle; read. Make it active; open it; settle; scroll the container by 40;
    ///   settle; read.
    ///
    /// Expected:
    /// - No popup and the signal false each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TransientFlyout_DeactivationAndScroll_Close()
    {
        var open = Signal.Create(false);
        var transient = new FlyoutOptions { ShowMode = FlyoutShowMode.Transient };
        Element scroller = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element inner = Column(
                Box().Width(100).Height(30).Flyout(open, () => Box().Width(50).Height(20), transient),
                Box().Width(100).Height(970)
            );
            return scroller = Box(inner).Height(200).Overflow(Overflow.Scroll, Overflow.Scroll);
        });
        var seen = new List<(int Popups, bool Open)>();

        open.Set(true);
        _ = app.PumpAndSettle();
        app.SetActive(false);
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, open.Peek()));
        app.SetActive(true);
        open.Set(true);
        _ = app.PumpAndSettle();
        int reopened = app.Popups.Count;
        _ = app.Tree.ScrollStateFor(scroller.Node).SetOffset(new System.Numerics.Vector2(0, 40));
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, open.Peek()));

        Assert.Equal(1, reopened);
        Assert.Equal([(0, false), (0, false)], seen);
    }

    // The opener whose press opens the popup, the box behind that counts presses, and the popup the test puts on the opener.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element opener, CountingBox behind, Func<int> opens)
        {
            App = app;
            Opener = opener;
            Behind = behind;
            _opens = opens;
        }

        private readonly Func<int> _opens;

        public HeadlessApp App { get; }

        public Element Opener { get; }

        public CountingBox Behind { get; }

        // How many times the opener's press wrote true.
        public int Opens => _opens();

        public static async Task<Scene> StartAsync(Signal<bool> open, Func<Element, Element> popup)
        {
            Element opener = default;
            var behind = new CountingBox();
            int opens = 0;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Column(
                    opener = popup(
                        Box()
                            .Width(100)
                            .Height(30)
                            .Focusable()
                            .OnClick(() =>
                            {
                                opens++;
                                open.Set(true);
                            })
                    ),
                    behind.Node = Box().Width(200).Height(100).OnClick(() => behind.Count++)
                )
            );
            _ = app.PumpAndSettle();
            return new Scene(app, opener, behind, () => opens);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private sealed class CountingBox
    {
        public Element Node { get; set; }

        public int Count { get; set; }

        public static implicit operator Element(CountingBox box) => box.Node;
    }
}
