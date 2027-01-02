using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The teaching tip (row B6's fourth PR, design §13.1, "The status and notification group", "TeachingTip"; §7.3, "Closing" and
// "Keyboard") in a headless window of 800 × 600. The target is a focusable box of 100 × 30 at the top left whose press writes true;
// a box of 200 × 100 below it counts the presses that reach it. The close button is an empty button, so that the tests need no
// shaping and run on every host.
public sealed class TeachingTipTests
{
    private static readonly TeachingTipOptions LightDismiss = new() { IsLightDismissEnabled = true };

    /// <summary>
    /// A teaching tip leaves the focus where it is; by default a press outside it, Esc, and the window's deactivation leave it open,
    /// the press going on to the node under it, and only its close button and the signal close it (design §13.1, "TeachingTip";
    /// §7.3, "Closing", WinUI's <c>IsLightDismissEnabled</c> false).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The target, focused, and a closed teaching tip of a box of 50 × 20.
    ///
    /// Steps:
    /// - Write true; settle; read the focus. Click the counting box; Esc; make the window inactive, then active; settle; read. Focus
    ///   the close button; Space; settle; read. Write true; settle; write false; settle; read.
    ///
    /// Expected:
    /// - The target still focused while open. After the press, Esc, and the deactivation: still open, the signal true, the box
    ///   counted 1. After the close button: no popup, the signal false, the target focused. After the false: no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TeachingTip_ByDefault_OnlyTheCloseButtonAndTheSignalCloseIt()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(open, target => target.TeachingTip(open, () => Box().Width(50).Height(20)));
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Target));

        open.Set(true);
        _ = app.PumpAndSettle();
        bool focusStayed = app.Tree.MainWindow.Focus.Focused == scene.Target.Node;
        app.Pointer.Click(scene.Behind);
        _ = app.Keyboard.Press(Key.Escape);
        app.SetActive(false);
        _ = app.PumpAndSettle();
        app.SetActive(true);
        _ = app.PumpAndSettle();
        (int Popups, bool Open, int Count) stayed = (app.Popups.Count, open.Peek(), scene.Behind.Count);
        Assert.True(app.Focus(Assert.Single(app.FindByRole(SemanticsRole.Button, "Close"))));
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        (int Popups, bool Open, bool Back) closed = (app.Popups.Count, open.Peek(), app.Tree.MainWindow.Focus.Focused == scene.Target.Node);
        open.Set(true);
        _ = app.PumpAndSettle();
        int reopened = app.Popups.Count;
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.True(focusStayed);
        Assert.Equal((1, true, 1), stayed);
        Assert.Equal((0, false, true), closed);
        Assert.Equal(1, reopened);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A scroll of a container its target is in leaves a teaching tip open by default, and closes one that is light dismissed, which
    /// writes false to the signal; the window's deactivation closes the light dismissed one too (design §7.3, "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container of height 200 that scrolls, holding a box of 100 × 30 with a closed teaching tip of a box of 50 × 20, above a
    ///   box of height 970.
    ///
    /// Steps:
    /// - Open it; settle; scroll the container by 40; settle; read. Open it; settle; make the window inactive; settle; read.
    ///
    /// Expected:
    /// - By default, open with the signal true both times; light dismissed, no popup and the signal false both times.
    /// </remarks>
    /// <param name="lightDismiss">Whether the teaching tip is light dismissed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TeachingTip_ScrollAndDeactivation_CloseItOnlyWhenLightDismissed(bool lightDismiss)
    {
        var open = Signal.Create(false);
        var options = new TeachingTipOptions { IsLightDismissEnabled = lightDismiss };
        Element scroller = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element inner = Column(
                Box().Width(100).Height(30).TeachingTip(open, () => Box().Width(50).Height(20), options),
                Box().Width(100).Height(970)
            );
            return scroller = Box(inner).Height(200).Overflow(Overflow.Scroll, Overflow.Scroll);
        });
        var seen = new List<(int Popups, bool Open)>();

        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Tree.ScrollStateFor(scroller.Node).SetOffset(new System.Numerics.Vector2(0, 40));
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, open.Peek()));
        open.Set(true);
        _ = app.PumpAndSettle();
        app.SetActive(false);
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, open.Peek()));

        (int, bool) expected = lightDismiss ? (0, false) : (1, true);
        Assert.Equal([expected, expected], seen);
    }

    /// <summary>
    /// A light dismissed teaching tip has no close button, as WinUI's hides its own then; a press outside it closes it and goes on,
    /// and Esc closes it, each writing false to the signal (design §7.3, "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The target, focused, and a closed light dismissed teaching tip of a box of 50 × 20.
    ///
    /// Steps:
    /// - Write true; settle; read the buttons named Close and the focus. Click the counting box; settle; read. Write true; settle;
    ///   Esc; settle; read.
    ///
    /// Expected:
    /// - No button named Close; the target focused. After the click: no popup, the signal false, the box counted 1. After Esc: no
    ///   popup, the signal false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LightDismissed_HasNoCloseButton_AndOutsidePressAndEscCloseIt()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(open, target => target.TeachingTip(open, () => Box().Width(50).Height(20), LightDismiss));
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Target));

        open.Set(true);
        _ = app.PumpAndSettle();
        int closeButtons = app.FindByRole(SemanticsRole.Button, "Close").Count;
        bool focusStayed = app.Tree.MainWindow.Focus.Focused == scene.Target.Node;
        app.Pointer.Click(scene.Behind);
        _ = app.PumpAndSettle();
        (int Popups, bool Open, int Count) afterPress = (app.Popups.Count, open.Peek(), scene.Behind.Count);
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(0, closeButtons);
        Assert.True(focusStayed);
        Assert.Equal((0, false, 1), afterPress);
        Assert.Empty(app.Popups);
        Assert.False(open.Peek());
    }

    /// <summary>
    /// A press on the target of an open light dismissed teaching tip closes it, and the click that writes true does not open it
    /// again; the next click does (the flyout's gate, PR #1137's question 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The target, whose click writes true, and a closed light dismissed teaching tip of a box of 50 × 20.
    ///
    /// Steps:
    /// - Click the target three times, settling and reading after each.
    ///
    /// Expected:
    /// - Open; closed with the signal false, though the click wrote true; open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LightDismissed_TargetPressCloses_AndDoesNotReopen()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(open, target => target.TeachingTip(open, () => Box().Width(50).Height(20), LightDismiss));
        HeadlessApp app = scene.App;
        var seen = new List<(int Popups, bool Open)>();

        for (int click = 0; click < 3; click++)
        {
            app.Pointer.Click(scene.Target);
            _ = app.PumpAndSettle();
            seen.Add((app.Popups.Count, open.Peek()));
        }

        Assert.Equal([(1, true), (0, false), (1, true)], seen);
        Assert.Equal(3, scene.Opens);
    }

    /// <summary>
    /// Tab and F6 reach a teaching tip's content and its close button, which comes after the content; Esc in it gives the focus back
    /// to the node it came from and leaves the teaching tip open, as the teaching tip takes no Esc of its own; the close button
    /// pressed from the keyboard closes it and gives the focus back (design §13.1, "TeachingTip"; §7.3, "Keyboard").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The target, focused, and an open teaching tip of a focusable box of 50 × 20.
    ///
    /// Steps:
    /// - Tab; read the focus; Tab; read it; Esc; settle; read it and the popups. F6; read the focus; Tab to the close button; Enter;
    ///   settle; read.
    ///
    /// Expected:
    /// - Tab: the box, then the close button. Esc: the target focused, the teaching tip open. F6: the box. Enter on the close button:
    ///   no popup, the signal false, the target focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabAndF6_ReachTheContentAndTheCloseButton_AndEscGivesTheFocusBack()
    {
        var open = Signal.Create(false);
        Element inside = default;
        await using Scene scene = await Scene.StartAsync(open, target =>
            target.TeachingTip(open, () => inside = Box().Width(50).Height(20).Focusable())
        );
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Target));
        open.Set(true);
        _ = app.PumpAndSettle();
        Element close = Assert.Single(app.FindByRole(SemanticsRole.Button, "Close"));
        var focused = new List<NodeHandle>();

        _ = app.Keyboard.Press(Key.Tab);
        focused.Add(app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.Tab);
        focused.Add(app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        focused.Add(app.Tree.MainWindow.Focus.Focused);
        int afterEsc = app.Popups.Count;
        _ = app.Keyboard.Press(Key.F6);
        focused.Add(app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal([inside.Node, close.Node, scene.Target.Node, inside.Node], focused);
        Assert.Equal(1, afterEsc);
        Assert.Empty(app.Popups);
        Assert.False(open.Peek());
        Assert.Equal(scene.Target.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Assistive technology reads a teaching tip as a dialog that is not modal and a polite live region, named by its title, else by
    /// its target as a flyout is; the nodes in it are not live, and the close button is a button named Close; the target is not
    /// made expandable (design §13.1, PR #1303's question 15; §7.3, "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The target, a button named "Target", with a closed teaching tip whose content is a group named "Title" marked as its title
    ///   while a signal is true.
    ///
    /// Steps:
    /// - Open it with the title; settle; read the node of role Dialog, the title, the close button, and the target. Hide the title;
    ///   settle; read the dialog.
    ///
    /// Expected:
    /// - The dialog without Modal, live Polite, named "Title" and labelled by the title; the title and the close button Off; the close
    ///   button a button named "Close"; the target not expandable. With no title: named "Target", labelled by the target.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TeachingTip_IsAPoliteDialog_NamedByItsTitle_ElseByItsTarget()
    {
        var open = Signal.Create(false);
        var titled = Signal.Create(true);
        Element target = default;
        Element title = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            target = Box()
                .Width(100)
                .Height(30)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Target" })
                .TeachingTip(open, () =>
                    Column(
                        Box().Width(50).Height(20),
                        Show(titled, () =>
                            title = DialogTitle(
                                Box().Width(50).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Title" })
                            )
                        )
                    )
                )
        );
        AccessibilityNodeInfo Read() => app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));

        open.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo dialog = Read();
        AccessibilityNodeInfo titleNode = app.AccessibilityOf(title);
        AccessibilityNodeInfo close = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Button, "Close")));
        bool? expanded = app.AccessibilityOf(target).IsExpanded;
        titled.Set(false);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo untitled = Read();

        Assert.Equal(SemanticsStates.None, dialog.States & SemanticsStates.Modal);
        Assert.Equal(SemanticsLive.Polite, dialog.Live);
        Assert.Equal("Title", dialog.Name);
        Assert.Equal([title], dialog.LabelledBy);
        Assert.Equal(SemanticsLive.Off, titleNode.Live);
        Assert.Equal(SemanticsLive.Off, close.Live);
        Assert.Null(expanded);
        Assert.Equal("Target", untitled.Name);
        Assert.Equal([target], untitled.LabelledBy);
    }

    /// <summary>
    /// A teaching tip with no target opens against the window's root, at the bottom of the window at the end, whatever its placement
    /// says, also when its signal is true as the window's root function makes it; it is named "Dialog" with no title, and the node
    /// it returns takes no room (design §13.1, PR #1303's questions 14 and 22).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a box of 100 × 30 and a teaching tip with no target, open from the start, whose content is a box of 200 × 40,
    ///   with the placement given.
    ///
    /// Steps:
    /// - Start the window; settle; read the node of role Dialog and the returned node's size.
    ///
    /// Expected:
    /// - One popup; the dialog's bounds from (600, 560) to (800, 600), named "Dialog", live Polite; the returned node 0 × 0.
    /// </remarks>
    /// <param name="above">Whether the placement given is above, not the default below.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoTarget_OpensAtTheWindowsBottomEnd_WhateverThePlacement(bool above)
    {
        var open = Signal.Create(true);
        var options = new TeachingTipOptions
        {
            Placement = above ? new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.TopRight) : PopupPlacement.Below,
        };
        Element tip = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Box().Width(100).Height(30), tip = TeachingTip(open, () => Box().Width(200).Height(40), options))
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        Rect size = app.Tree.Nodes.GetRef(tip.Node).Layout.Rect;

        _ = Assert.Single(app.Popups);
        Assert.Equal(new Rect(600, 560, 200, 40), dialog.Bounds);
        Assert.Equal("Dialog", dialog.Name);
        Assert.Equal(SemanticsLive.Polite, dialog.Live);
        Assert.Equal((0f, 0f), (size.Width, size.Height));
    }

    /// <summary>
    /// The content of a teaching tip with no target reads no side, as it is placed inside the window's root, while that of one below
    /// its target reads the top side (design §7.3, "The side it was placed on"; Issue #1522's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a box of 100 × 30 with a teaching tip below it, and a teaching tip with no target, both open from the start; the
    ///   content of each is a box of 200 × 40 that takes the reader while it is made and writes what it reads in its draw function.
    ///
    /// Steps:
    /// - Start the window; settle; read what each drew last.
    ///
    /// Expected:
    /// - Two popups; the one with the target read Top at 50 (the target's center); the one with no target read None at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoTarget_ReadsNoSide()
    {
        var open = Signal.Create(true);
        var none = Signal.Create(true);
        (PopupSide, float) targeted = default;
        (PopupSide, float) untargeted = (PopupSide.Top, -1);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box()
                    .Width(100)
                    .Height(30)
                    .TeachingTip(open, () =>
                    {
                        PopupPlacedSide placed = PopupPlacedSide.Read();
                        return Box().Width(200).Height(40).Draw((_, _) => targeted = (placed.Side, placed.AnchorAt));
                    }),
                TeachingTip(none, () =>
                {
                    PopupPlacedSide placed = PopupPlacedSide.Read();
                    return Box().Width(200).Height(40).Draw((_, _) => untargeted = (placed.Side, placed.AnchorAt));
                })
            )
        );
        _ = app.PumpAndSettle();

        Assert.Equal(2, app.Popups.Count);
        Assert.Equal((PopupSide.Top, 50f), targeted);
        Assert.Equal((PopupSide.None, 0f), untargeted);
    }

    /// <summary>
    /// A teaching tip with no target closes as one with a target does: by its close button, and not by a press outside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 100 × 30 that counts presses and a closed teaching tip with no target of a box of 200 × 40.
    ///
    /// Steps:
    /// - Write true; settle; click the box; settle; read. Focus the close button; Space; settle; read.
    ///
    /// Expected:
    /// - After the click: open, the box counted 1. After the close button: no popup, the signal false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoTarget_ClosesByItsCloseButton()
    {
        var open = Signal.Create(false);
        var behind = new CountingBox();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(behind.Node = Box().Width(100).Height(30).OnClick(() => behind.Count++), TeachingTip(open, () => Box().Width(200).Height(40)))
        );
        _ = app.PumpAndSettle();

        open.Set(true);
        _ = app.PumpAndSettle();
        app.Pointer.Click(behind);
        _ = app.PumpAndSettle();
        (int Popups, int Count) afterPress = (app.Popups.Count, behind.Count);
        Assert.True(app.Focus(Assert.Single(app.FindByRole(SemanticsRole.Button, "Close"))));
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 1), afterPress);
        Assert.Empty(app.Popups);
        Assert.False(open.Peek());
    }

    /// <summary>
    /// A teaching tip's panel takes its content and its close button, and what it returns is the surface in the popup, where the
    /// close button still closes it; a light-dismissed one gives the panel no close button (design §13.1, "TeachingTip"; the
    /// owner's decision of question 2 of row B6's sixth PR, 2026-12-21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A teaching tip with no target of a box of 200 × 40 whose panel records its parts and returns a column of a box of 10 × 10,
    ///   the content, and the close button, if any; another, light dismissed, with the same panel.
    ///
    /// Steps:
    /// - Write true; settle; read the parts, the panel's column in the popup, and the content's parent. Focus the close button;
    ///   Space; settle; read. Open the light-dismissed one; settle; read the parts.
    ///
    /// Expected:
    /// - The panel ran once with the content and a close button; the content's parent is the panel's column, which is in the popup;
    ///   after the close button, no popup and the signal false. The light-dismissed one's parts have no close button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Panel_TakesTheContentAndTheCloseButton()
    {
        var open = Signal.Create(false);
        var dismissed = Signal.Create(false);
        var parts = new List<TeachingTipParts>();
        Element content = default;
        Element column = default;
        Element Panel(TeachingTipParts given)
        {
            parts.Add(given);
            column = given.CloseButton is { } close ? Column(Box().Width(10).Height(10), given.Content, close) : Column(given.Content);
            return column;
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                TeachingTip(open, () => content = Box().Width(200).Height(40), new TeachingTipOptions { Panel = Panel }),
                TeachingTip(dismissed, () => Box().Width(200).Height(40), new TeachingTipOptions { Panel = Panel, IsLightDismissEnabled = true })
            )
        );
        _ = app.PumpAndSettle();

        open.Set(true);
        _ = app.PumpAndSettle();
        TeachingTipParts first = Assert.Single(parts);
        (bool Content, bool Close, bool Parent) read = (
            first.Content.Node == content.Node,
            first.CloseButton is not null,
            app.Tree.Nodes.GetRef(content.Node).Parent == column.Node
        );
        bool inPopup = app.Popups.Count == 1 && app.Tree.GetRect(column.Node).Width >= 200;
        Assert.True(app.Focus(Assert.Single(app.FindByRole(SemanticsRole.Button, "Close"))));
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        (int Popups, bool Open) closed = (app.Popups.Count, open.Peek());
        dismissed.Set(true);
        _ = app.PumpAndSettle();
        TeachingTipParts light = parts[^1];
        dismissed.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((true, true, true), read);
        Assert.True(inPopup);
        Assert.Equal((0, false), closed);
        Assert.Equal(2, parts.Count);
        Assert.Null(light.CloseButton);
    }

    /// <summary>
    /// Both forms reject a null signal and a null content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root function calls each form with a null signal and with a null content.
    ///
    /// Steps:
    /// - Start the window.
    ///
    /// Expected:
    /// - ArgumentNullException each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BothForms_RejectNull()
    {
        var thrown = new List<Type>();
        void Catch(Action call)
        {
            try
            {
                call();
            }
            catch (Exception e)
            {
                thrown.Add(e.GetType());
            }
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var open = Signal.Create(false);
            Element target = Box();
            Catch(() => target.TeachingTip(null!, () => Box()));
            Catch(() => target.TeachingTip(open, null!));
            Catch(() => TeachingTip(null!, () => Box()));
            Catch(() => TeachingTip(open, null!));
            return target;
        });

        Assert.Equal([.. Enumerable.Repeat(typeof(ArgumentNullException), 4)], thrown);
    }

    // The target whose press opens the teaching tip, the box behind that counts presses, and the teaching tip the test puts on the
    // target.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Func<int> _opens;

        private Scene(HeadlessApp app, Element target, CountingBox behind, Func<int> opens)
        {
            App = app;
            Target = target;
            Behind = behind;
            _opens = opens;
        }

        public HeadlessApp App { get; }

        public Element Target { get; }

        public CountingBox Behind { get; }

        // How many times the target's press wrote true.
        public int Opens => _opens();

        public static async Task<Scene> StartAsync(Signal<bool> open, Func<Element, Element> tip)
        {
            Element target = default;
            var behind = new CountingBox();
            int opens = 0;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Column(
                    target = tip(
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
            return new Scene(app, target, behind, () => opens);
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
