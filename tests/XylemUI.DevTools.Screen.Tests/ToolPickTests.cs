using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// What the developer tools show and take on the app's windows (design §12.6, "アプリの窓に重ねる物", "画面で選ぶ").
public sealed class ToolPickTests
{
    private const KeyModifiers PickModifiers = KeyModifiers.Control | KeyModifiers.Shift;

    private static readonly HeadlessOptions Fluently = new() { RootWrapper = FluentRoot.Wrap };

    /// <summary>
    /// A press picks the part under the pointer, a text that takes no pointer too, and nothing of it reaches the app.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that counts every press, release, and wheel in it, around a text; the tools' window open.
    ///
    /// Steps:
    /// - Press Ctrl+Shift+C in the app; click the text and turn the wheel while picking; then click it again.
    ///
    /// Expected:
    /// - The text is selected, the picking has ended, the app counted nothing, and the tools' window came to the front once while the
    ///   app's window stays the active one. The second click is the app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_PicksAText_AndTheAppGetsNothing()
    {
        int told = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(Elements.Text("Name").TestId("name"))
                .Padding(20)
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => told++)
                .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent _) => told++)
                .On(PointerEventKind.Wheel, EventPhase.Bubble, (in PointerEvent _) => told++)
        );
        app.Toggle();
        app.App.Windows[0].SetActive(true);
        StartPicking(app);
        app.App.Pointer.Wheel(new Vector2(0, 1));

        app.App.Pointer.Click(app.App.Find("name"));
        _ = app.App.PumpAndSettle();

        Assert.Equal("Text \"Name\" #name", PartValues.LabelOf(app.Screen.Selected!));
        Assert.False(app.Screen.Picker.IsPicking);
        Assert.Equal(0, told);
        Assert.True(app.App.Windows[0].IsActive);
        Assert.Equal(1, ((HeadlessPlatformWindow)app.Screen.Core!.Window).BroughtToFront);

        app.App.Pointer.Click(app.App.Find("name"));
        Assert.Equal(2, told);
    }

    /// <summary>
    /// With Alt a press picks and the picking goes on, without moving the tools' window; the next press without it ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two texts; the tools' window open and picking.
    ///
    /// Steps:
    /// - Click the first with Alt, then the second without.
    ///
    /// Expected:
    /// - The first is selected and the picking goes on; then the second is, and it has ended.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_WithAlt_GoesOn()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Elements.Text("One").TestId("one"), Elements.Text("Two").TestId("two")));
        app.Toggle();
        StartPicking(app);

        app.App.Pointer.Click(app.App.Find("one"), KeyModifiers.Alt);
        _ = app.App.PumpAndSettle();
        Assert.Equal("Text \"One\" #one", PartValues.LabelOf(app.Screen.Selected!));
        Assert.True(app.Screen.Picker.IsPicking);
        Assert.Equal(0, ((HeadlessPlatformWindow)app.Screen.Core!.Window).BroughtToFront);

        app.App.Pointer.Click(app.App.Find("two"));
        _ = app.App.PumpAndSettle();
        Assert.Equal("Text \"Two\" #two", PartValues.LabelOf(app.Screen.Selected!));
        Assert.False(app.Screen.Picker.IsPicking);
    }

    /// <summary>
    /// Esc, the key that started it, and the button each end the picking without a choice.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text; the tools' window open, with the app's window selected, and picking, from the app or from the tools' window.
    ///
    /// Steps:
    /// - Move over the text; end the picking in the given way.
    ///
    /// Expected:
    /// - The picking has ended, and what was selected still is.
    /// </remarks>
    /// <param name="way">The way.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("escape")]
    [InlineData("key")]
    [InlineData("key in the tools")]
    [InlineData("button")]
    public async Task Picking_EndsWithoutAChoice(string way)
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Elements.Text("Name").TestId("name")));
        app.Toggle();
        PartRow? before = app.Screen.Selected;
        app.Window.Pointer.Click(app.Window.Find("pick"));
        _ = app.App.PumpAndSettle();
        Assert.True(app.Screen.Picker.IsPicking);
        MoveTo(app.App, app.App.Find("name"));

        switch (way)
        {
            case "escape":
                Assert.True(app.App.Keyboard.Press(Key.Escape));
                break;
            case "key":
                Assert.True(app.App.Keyboard.Press(Key.C, PickModifiers));
                break;
            case "key in the tools":
                Assert.True(app.Window.Keyboard.Press(Key.C, PickModifiers));
                break;
            default:
                app.Window.Pointer.Click(app.Window.Find("pick"));
                break;
        }

        _ = app.App.PumpAndSettle();
        Assert.False(app.Screen.Picker.IsPicking);
        Assert.Same(before, app.Screen.Selected);
    }

    /// <summary>
    /// Ctrl+Shift+C and Esc are the app's while the tools' window is closed, and Esc while nothing is picked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box that counts the keys pressed.
    ///
    /// Steps:
    /// - Press both; open the tools' window and press both; close it and press both.
    ///
    /// Expected:
    /// - Two keys, then one more (Esc, as the first key started the picking and the second ended it is not sent), then two more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_AreTheApps_WhileTheToolsAreClosed()
    {
        int told = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Box().Width(50).Height(50).Focusable().TestId("box").On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => told++)
        );
        Assert.True(app.App.Focus(app.App.Find("box")));
        PressBoth();
        Assert.Equal(2, told);

        app.Toggle();
        app.App.Focus(app.App.Find("box"));
        told = 0;
        _ = app.App.Keyboard.Press(Key.Escape);
        Assert.Equal(1, told);
        PressBoth();
        Assert.Equal(1, told);

        app.Toggle();
        told = 0;
        PressBoth();
        Assert.Equal(2, told);

        void PressBoth()
        {
            _ = app.App.Keyboard.Press(Key.C, PickModifiers);
            _ = app.App.PumpAndSettle();
            _ = app.App.Keyboard.Press(Key.Escape);
            _ = app.App.PumpAndSettle();
        }
    }

    /// <summary>
    /// With "Keep popups open" a popup stays when the window is left and at a press outside, and its item can be picked; Esc still closes
    /// it, and with the button off a press outside does again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A popup with a text that closes at a press outside; the tools' window open.
    ///
    /// Steps:
    /// - Press the button; open the popup; leave the window; press outside; pick the text in the popup; press Esc in it. Press the button
    ///   again, open the popup, and press outside.
    ///
    /// Expected:
    /// - The popup stays through the first four, the text is selected, and Esc closes it; at the end the press closes it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popups_StayOpen_WhileTheButtonIsDown()
    {
        var isOpen = Signal.Create(false);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(
                Box().Width(40).Height(20).Popup(isOpen, () => Box(Elements.Text("Item").TestId("item")).Focusable().TestId("menu")),
                Box().Width(200).Height(200).TestId("outside")
            )
        );
        app.Toggle();
        app.Window.Pointer.Click(app.Window.Find("keep"));
        isOpen.Set(true);
        _ = app.App.PumpAndSettle();

        app.App.SetActive(true);
        app.App.SetActive(false);
        app.App.Pointer.Click(app.App.Find("outside"));
        _ = app.App.PumpAndSettle();
        Assert.True(isOpen.Peek());

        StartPicking(app);
        app.App.Pointer.Click(app.App.Find("item"));
        _ = app.App.PumpAndSettle();
        Assert.True(isOpen.Peek());
        Assert.Equal("Text \"Item\" #item", PartValues.LabelOf(app.Screen.Selected!));

        app.App.SetActive(true);
        _ = app.App.Focus(app.App.Find("menu"));
        _ = app.App.Keyboard.Press(Key.Escape);
        _ = app.App.PumpAndSettle();
        Assert.False(isOpen.Peek());

        app.Window.Pointer.Click(app.Window.Find("keep"));
        isOpen.Set(true);
        _ = app.App.PumpAndSettle();
        app.App.Pointer.Click(app.App.Find("outside"));
        _ = app.App.PumpAndSettle();
        Assert.False(isOpen.Peek());
    }

    /// <summary>
    /// The frame does not build the app's display lists, its frames are not in the summary, and closing the tools takes it away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two texts; the tools' window open, the first text selected.
    ///
    /// Steps:
    /// - Move over the second text while picking; close the tools' window.
    ///
    /// Expected:
    /// - The builds of the app's lists stay the same and its last frame is marked as the tools'; after the close the window has no overlay
    ///   and nothing takes its pointers.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frame_BuildsNothingOfTheApp_AndEndsWithTheTools()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Elements.Text("One").TestId("one"), Elements.Text("Two").TestId("two")));
        app.Toggle();
        StartPicking(app);
        WindowFrames frames = app.App.Windows[0].Core.Frames;
        int builds = frames.Builds;

        MoveTo(app.App, app.App.Find("two"));
        _ = app.App.PumpAndSettle();
        Assert.Equal(builds, frames.Builds);
        FrameLog log = frames.Log!;
        Assert.Equal(FrameMarks.Drawn | FrameMarks.Tools, log[log.Count - 1].Marks);

        app.Toggle();
        Assert.Empty(app.App.ToolWindows);
        Assert.Null(frames.Overlay);
        Assert.Null(app.App.Windows[0].Core.Input.Taker);
    }

    /// <summary>
    /// The frame has the margin, the padding, and the content in three colors, also around a turned part, and the part under the pointer
    /// has its name and size beside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a margin of 12, a border of 2, and a padding of 8, turned by 15 degrees or not; the tools' window open.
    ///
    /// Steps:
    /// - Select it by a search, or point at it while picking; draw the app's window.
    ///
    /// Expected:
    /// - The golden picture. The tests' font has no "×", which stays blank.
    /// </remarks>
    /// <param name="name">The picture's name.</param>
    /// <param name="degrees">The turn.</param>
    /// <param name="picks">Whether it is pointed at.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("tool-frame", 0, false)]
    [InlineData("tool-frame-turned", 15, false)]
    [InlineData("tool-frame-pointed", 0, true)]
    public async Task Frame_LooksAsTheLayout(string name, float degrees, bool picks)
    {
        var options = new HeadlessOptions
        {
            Width = 260,
            Height = 180,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
                Box(
                        Box(Box().Width(60).Height(30).Background(Color.FromRgb(0x336699)))
                            .TestId("part")
                            .Margin(12)
                            .Border(2, Color.FromRgb(0x000000))
                            .Padding(8)
                            .Transform(Matrix3x2.CreateRotation(degrees * MathF.PI / 180))
                    )
                    .Padding(40)
                    .Background(Color.FromRgb(0xFFFFFF)),
            options: options
        );
        app.Toggle();
        if (picks)
        {
            StartPicking(app);
            Rect box = app.App.Tree.WindowBoxOf(app.App.Find("part").Node);
            app.App.Pointer.Move((int)box.X + 5, (int)box.Y + 5);
        }
        else
        {
            app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
            _ = app.Window.Keyboard.Type("part");
            _ = app.Window.Keyboard.Press(Key.Enter);
        }

        _ = app.App.PumpAndSettle();
        Color[] pixels = app.App.Windows[0].Capture(out int width, out int height);
        await Goldens.MatchAsync(name + ".png", pixels, width, height, GoldenTolerance.Default);
    }

    /// <summary>
    /// The frame of a part in a popup is drawn over that popup, and under a popup that opened over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A popup with a part that has a margin of 12, a border of 2, and a padding of 8; under the part's content, over its lower edge, a
    ///   second popup that belongs to the first. The tools' window open.
    ///
    /// Steps:
    /// - Open both popups; select the part by a search; draw the app's window.
    ///
    /// Expected:
    /// - Both popups are open, and the golden picture: the three colors over the first popup, and the second one over them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frame_OfAPartInAPopup_IsOverThatPopup()
    {
        var options = new HeadlessOptions
        {
            Width = 260,
            Height = 180,
            Renderer = () => new WarpRenderer(),
        };
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        Element Part() =>
            Box(
                    Box()
                        .Width(90)
                        .Height(40)
                        .Background(Color.FromRgb(0x336699))
                        .Popup(second, () => Box().Width(40).Height(50).Background(Color.FromRgb(0xCC9933)))
                )
                .TestId("part")
                .Margin(12)
                .Border(2, Color.FromRgb(0x000000))
                .Padding(8);
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
                Box(
                        Box()
                            .Width(60)
                            .Height(16)
                            .Background(Color.FromRgb(0x999999))
                            .Popup(first, () => Box(Part()).Background(Color.FromRgb(0xDDEEDD)))
                    )
                    .Padding(20)
                    .Background(Color.FromRgb(0xFFFFFF)),
            options: options
        );
        app.Toggle();
        first.Set(true);
        _ = app.App.PumpAndSettle();
        second.Set(true);
        _ = app.App.PumpAndSettle();
        app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Window.Keyboard.Type("part");
        _ = app.Window.Keyboard.Press(Key.Enter);
        _ = app.App.PumpAndSettle();

        Assert.True(first.Peek() && second.Peek());
        Color[] pixels = app.App.Windows[0].Capture(out int width, out int height);
        await Goldens.MatchAsync("tool-frame-popup.png", pixels, width, height, GoldenTolerance.Default);
    }

    /// <summary>
    /// The parts of a Fluent button are found as the tree shows them: a press on its text picks the text the app gave it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent button with a text; the tools' window open, the library's parts hidden.
    ///
    /// Steps:
    /// - Pick at the button's edge, then at its text.
    ///
    /// Expected:
    /// - The button; then the text. The button's action never ran.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OnAButton_PicksWhatTheTreeShows()
    {
        int clicks = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Column(Fluent.Button(Elements.Text("Save"), () => clicks++).TestId("save")),
            options: Fluently
        );
        app.Toggle();
        Rect box = app.App.Tree.WindowBoxOf(app.App.Find("save").Node);

        StartPicking(app);
        app.App.Pointer.Click((int)box.X + 4, (int)(box.Y + (box.Height / 2)));
        _ = app.App.PumpAndSettle();
        Assert.Equal("Button \"Save\" #save", PartValues.LabelOf(app.Screen.Selected!));
        Assert.Equal("Button \"Save\" #save 800×32", PartPicker.LabelOf(app.Screen.Selected!, box));

        StartPicking(app);
        app.App.Pointer.Click((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
        _ = app.App.PumpAndSettle();
        Assert.Equal("Text \"Save\"", PartValues.LabelOf(app.Screen.Selected!));
        Assert.Equal(0, clicks);
    }

    /// <summary>
    /// A finger and a pen pick at their press, with no move over the window before it.
    /// </summary>
    /// <param name="kind">The kind of pointer.</param>
    /// <remarks>
    /// Preconditions:
    /// - A text; the tools' window open, and a part being picked.
    ///
    /// Steps:
    /// - Press on the text with the pointer, and release it.
    ///
    /// Expected:
    /// - The text is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(PointerType.Touch)]
    [InlineData(PointerType.Pen)]
    public async Task Press_OfAFingerOrAPen_Picks(PointerType kind)
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Elements.Text("Name").TestId("name")).Padding(20));
        app.Toggle();
        StartPicking(app);

        Rect box = app.App.Tree.WindowBoxOf(app.App.Find("name").Node);
        foreach (PointerInputKind step in new[] { PointerInputKind.Down, PointerInputKind.Up })
        {
            app.App.Windows[0]
                .Core.Input.Handle(
                    new PointerInput(
                        step,
                        (int)box.X + 4,
                        (int)box.Y + 4,
                        PointerButton.Left,
                        step == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                        KeyModifiers.None,
                        1,
                        app.App.Time.Elapsed,
                        kind,
                        PointerId: 7
                    )
                );
        }

        _ = app.App.PumpAndSettle();
        Assert.Equal("Text \"Name\" #name", PartValues.LabelOf(app.Screen.Selected!));
        Assert.False(app.Screen.Picker.IsPicking);
    }

    /// <summary>
    /// A part behind a dialog's backdrop is picked through it, and one in the dialog as well.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text at the top left; an open Fluent dialog in the middle; the tools' window open.
    ///
    /// Steps:
    /// - Pick at the text, then at the text in the dialog.
    ///
    /// Expected:
    /// - Each is selected, and the dialog stays open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_BehindADialog_PicksWhatIsSeen()
    {
        var isOpen = Signal.Create(true);
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Column(Elements.Text("Behind").TestId("behind"), Fluent.Dialog(isOpen, () => Elements.Text("Inside").TestId("inside"))),
            options: Fluently
        );
        app.Toggle();

        foreach ((string id, string label) in new[] { ("behind", "Text \"Behind\" #behind"), ("inside", "Text \"Inside\" #inside") })
        {
            StartPicking(app);
            Rect box = app.App.Tree.WindowBoxOf(app.App.Find(id).Node);
            app.App.Pointer.Click((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
            _ = app.App.PumpAndSettle();
            Assert.Equal(label, PartValues.LabelOf(app.Screen.Selected!));
        }

        Assert.True(isOpen.Peek());
    }

    /// <summary>
    /// The frame goes with its part when the app scrolls.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text in a scroll view of 100, higher inside; the text selected.
    ///
    /// Steps:
    /// - Turn the wheel over it.
    ///
    /// Expected:
    /// - The place the frame is drawn at moved, and is that of the text in the window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frame_GoesWithAScroll()
    {
        var state = new ScrollState();
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            ScrollView(Column(Box().Height(60), Elements.Text("Row").TestId("row"), Box().Height(400)), state).Height(100)
        );
        app.Toggle();
        StartPicking(app);
        app.App.Pointer.Click(app.App.Find("row"));
        _ = app.App.PumpAndSettle();
        WindowFrames frames = app.App.Windows[0].Core.Frames;
        NodeHandle row = app.App.Find("row").Node;
        Matrix3x2 before = frames.DrawnMatrixOf(row);
        Assert.True(frames.IsDrawn(row));

        app.App.Pointer.Wheel(new Vector2(0, 30));
        _ = app.App.PumpAndSettle();
        Matrix3x2 after = frames.DrawnMatrixOf(row);

        Rect box = app.App.Tree.WindowBoxOf(row);
        Assert.NotEqual(before.M32, after.M32);
        Assert.Equal((box.X, box.Y), (after.M31, after.M32));
    }

    /// <summary>
    /// The frame goes with a zoom of the app's scroll view, and stays on a part that is pinned in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 100 that zooms, higher inside, with a text and with a pinned box at 5 and 7.
    ///
    /// Steps:
    /// - Zoom to 2, and scroll by 30.
    ///
    /// Expected:
    /// - The place of each part is its box in the window, moved by the zoom and the scroll for the text, and by neither for the pinned box.
    /// - The text is drawn at twice its size, and the pinned box at its own.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frame_GoesWithAZoom_AndStaysOnAPinnedPart()
    {
        var state = new ScrollState();
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(
                    Column(Box().Height(60), Elements.Text("Row").TestId("row"), Box().Height(400)),
                    Box().Width(10).Height(10).Pinned(left: 5, top: 7).TestId("pinned")
                )
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .ScrollState(state)
                .Zoom(1, 4)
                .Height(100)
        );
        WindowFrames frames = app.App.Windows[0].Core.Frames;
        state.ZoomTo(2);
        _ = app.App.PumpAndSettle();
        state.ScrollTo(new Vector2(0, 30));
        _ = app.App.PumpAndSettle();

        NodeHandle row = app.App.Find("row").Node;
        NodeHandle pinned = app.App.Find("pinned").Node;
        Rect rowBox = app.App.Tree.WindowBoxOf(row);
        Matrix3x2 rowAt = frames.DrawnMatrixOf(row);
        Matrix3x2 pinnedAt = frames.DrawnMatrixOf(pinned);
        Assert.Equal((2, rowBox.X, rowBox.Y), (rowAt.M11, rowAt.M31, rowAt.M32));
        Assert.Equal((1, 5, 7), (pinnedAt.M11, pinnedAt.M31, pinnedAt.M32));
    }

    /// <summary>
    /// With "Keep popups open" a tooltip stays after the pointer leaves its anchor and at a press, and goes as usual when the button is off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a tooltip; the tools' window open and the button down.
    ///
    /// Steps:
    /// - Rest over the box until the tooltip shows; move away, wait a second, and press. Press the button again, come back to the box, and
    ///   leave it.
    ///
    /// Expected:
    /// - The tooltip is there after the press; at the end it is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltips_StayOpen_WhileTheButtonIsDown()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Column(Box().Width(60).Height(20).Tooltip(() => Elements.Text("Tip")).TestId("anchor"), Box().Width(300).Height(300)),
            options: Fluently
        );
        app.Toggle();
        app.Window.Pointer.Click(app.Window.Find("keep"));
        _ = app.App.PumpAndSettle();

        MoveTo(app.App, app.App.Find("anchor"));
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
        Assert.Single(app.App.Popups);
        app.App.Pointer.Move(250, 250);
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
        app.App.Pointer.Click(250, 250);
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
        Assert.Single(app.App.Popups);

        app.Window.Pointer.Click(app.Window.Find("keep"));
        MoveTo(app.App, app.App.Find("anchor"));
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
        app.App.Pointer.Move(250, 250);
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
        Assert.Empty(app.App.Popups);
    }

    /// <summary>
    /// The picture an AI or a script takes of the app's window has neither the frame nor the name, and the window still shows them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A white box; the tools' window open and picking, the pointer over the box.
    ///
    /// Steps:
    /// - Take the picture the command <c>screenshot</c> takes; read what the window shows.
    ///
    /// Expected:
    /// - The picture is white in the middle of the box, and the window is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Screenshot_HasNoFrame()
    {
        var options = new HeadlessOptions
        {
            Width = 200,
            Height = 200,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Box().Width(100).Height(100).Background(Color.FromRgb(0xFFFFFF)).TestId("box"),
            options: options
        );
        app.Toggle();
        StartPicking(app);
        MoveTo(app.App, app.App.Find("box"));

        Color[]? taken = null;
        int across = 0;
        app.App.Windows[0].Core.Frames.CaptureNextFrame((pixels, width, _) => (taken, across) = (pixels, width));
        _ = app.App.PumpAndSettle();
        Color[] shown = app.App.Windows[0].Capture(out int shownAcross, out _);

        Assert.Equal(Color.FromRgb(0xFFFFFF), taken![(50 * across) + 50]);
        Assert.NotEqual(Color.FromRgb(0xFFFFFF), shown[(50 * shownAcross) + 50]);
    }

    /// <summary>
    /// The pointer is an arrow over every part while picking, and the part's own again after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes, one with the hand and one with the I-beam; the pointer over the first; the tools' window open.
    ///
    /// Steps:
    /// - Start picking; move to the second box; press Esc.
    ///
    /// Expected:
    /// - The hand; the arrow as soon as the picking starts, with no move, and over the second box; then the I-beam, with no move.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cursor_IsTheArrow_WhilePicking()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(
                Box().Width(50).Height(50).Cursor(CursorKind.Hand).TestId("hand"),
                Box().Width(50).Height(50).Cursor(CursorKind.IBeam).TestId("text")
            )
        );
        app.Toggle();
        MoveTo(app.App, app.App.Find("hand"));
        Assert.Equal(CursorKind.Hand, app.App.Cursor);

        StartPicking(app);
        Assert.Equal(CursorKind.Arrow, app.App.Cursor);
        MoveTo(app.App, app.App.Find("text"));
        Assert.Equal(CursorKind.Arrow, app.App.Cursor);

        Assert.True(app.App.Keyboard.Press(Key.Escape));
        _ = app.App.PumpAndSettle();
        Assert.Equal(CursorKind.IBeam, app.App.Cursor);
    }

    /// <summary>
    /// A part of the title bar the app draws is picked, and the OS does not take the press to move the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose title bar the app draws: a bar that drags the window, with a text; the tools' window open.
    ///
    /// Steps:
    /// - Ask what the OS's hit test answers at the text before, while, and after it is picked; pick it.
    ///
    /// Expected:
    /// - The drag area, then the client area, then the drag area again. The text is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OnTheAppsTitleBar_PicksItsPart()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Column(Box(Elements.Text("Title").TestId("title")).Height(32).WindowControlArea(WindowControlArea.Drag), Box().Height(100)),
            options: new HeadlessOptions { TitleBar = TitleBarKind.Custom }
        );
        app.Toggle();
        Rect box = app.App.Tree.WindowBoxOf(app.App.Find("title").Node);
        (float x, float y) = (box.X + 4, box.Y + 4);
        Assert.Equal(WindowControlArea.Drag, app.App.WindowControlAt(x, y));

        StartPicking(app);
        Assert.Null(app.App.WindowControlAt(x, y));
        app.App.Pointer.Click((int)x, (int)y);
        _ = app.App.PumpAndSettle();

        Assert.Equal("Text \"Title\" #title", PartValues.LabelOf(app.Screen.Selected!));
        Assert.Equal(WindowControlArea.Drag, app.App.WindowControlAt(x, y));
    }

    /// <summary>
    /// A part that is not seen is not picked, and gets no frame when it is selected.
    /// </summary>
    /// <param name="how">Why the part is not seen.</param>
    /// <remarks>
    /// Preconditions:
    /// - A box with a color, and over it a box of the same size that is hidden, or has an opacity of 0; the tools' window open.
    ///
    /// Steps:
    /// - Pick at the middle of them. Then select the box that is not seen by a search. Draw the window each time.
    ///
    /// Expected:
    /// - The box under it is selected, with a frame. The one that is not seen has none: the window is drawn as before the tools opened.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("hidden")]
    [InlineData("opacity")]
    public async Task Press_OnAPartNotSeen_PicksWhatIsSeen(string how)
    {
        var options = new HeadlessOptions
        {
            Width = 200,
            Height = 200,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
            {
                Element over = Box().Width(100).Height(100).Background(Color.FromRgb(0xFF0000)).Absolute(0, 0);
                over = how == "hidden" ? over.Visibility(Visibility.Hidden) : over.Opacity(0);
                return Column(Box().Width(100).Height(100).Background(Color.FromRgb(0x336699)).TestId("seen"), over.TestId("unseen"));
            },
            options: options
        );
        Color[] bare = app.App.Windows[0].Capture(out _, out _);
        app.Toggle();
        StartPicking(app);
        app.App.Pointer.Click(50, 50);
        _ = app.App.PumpAndSettle();
        Assert.Equal("Box #seen", PartValues.LabelOf(app.Screen.Selected!));
        Assert.NotEqual(bare, app.App.Windows[0].Capture(out _, out _));

        app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Window.Keyboard.Type("unseen");
        _ = app.Window.Keyboard.Press(Key.Enter);
        _ = app.App.PumpAndSettle();
        Assert.Equal("Box #unseen", PartValues.LabelOf(app.Screen.Selected!));
        Assert.Equal(bare, app.App.Windows[0].Capture(out _, out _));
    }

    /// <summary>
    /// A press that goes on in the app when the picking starts is cancelled, and its release picks nothing and does not click.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button that counts its clicks, in a box that counts the cancels and the releases; the tools' window open.
    ///
    /// Steps:
    /// - Press the left button on it; start picking with the key; release the button; then press Esc and click it.
    ///
    /// Expected:
    /// - One cancel, no release, and no click at the release, and the picking goes on with nothing new selected. The click at the end is
    ///   the app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Start_CancelsAPressThatGoesOn()
    {
        int clicks = 0;
        int cancels = 0;
        int releases = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
                Column(Fluent.Button(Elements.Text("Save"), () => clicks++).TestId("save"))
                    .On(PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => cancels++)
                    .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent _) => releases++),
            options: Fluently
        );
        app.Toggle();
        PartRow? before = app.Screen.Selected;
        MoveTo(app.App, app.App.Find("save"));
        app.App.Pointer.Down();
        _ = app.App.PumpAndSettle();

        StartPicking(app);
        Assert.Equal(1, cancels);
        app.App.Pointer.Up();
        _ = app.App.PumpAndSettle();
        Assert.Equal((1, 0, 0), (cancels, releases, clicks));
        Assert.True(app.Screen.Picker.IsPicking);
        Assert.Same(before, app.Screen.Selected);

        Assert.True(app.App.Keyboard.Press(Key.Escape));
        app.App.Pointer.Click(app.App.Find("save"));
        _ = app.App.PumpAndSettle();
        Assert.Equal(1, clicks);
    }

    private static void StartPicking(ScreenApp app)
    {
        Assert.True(app.App.Keyboard.Press(Key.C, PickModifiers));
        _ = app.App.PumpAndSettle();
        Assert.True(app.Screen.Picker.IsPicking);
    }

    private static void MoveTo(HeadlessApp app, Element part)
    {
        Rect box = app.Tree.WindowBoxOf(part.Node);
        app.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
        _ = app.PumpAndSettle();
    }
}
