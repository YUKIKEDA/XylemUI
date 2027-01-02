using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The headless button (row V1d, design §2.13 and §13.1): a box that holds its content, takes clicks, and has the pressed
// pseudo-state, with no look of its own. The button of a label is tested with the counter sample in XylemUI.Desktop.Tests, whose
// text needs HarfBuzz.
[Collection(UiThreadGroup.Name)]
public sealed class ButtonTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// A button is a box that holds the content and has no look: no background, no border's paint, and no color of text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100.
    ///
    /// Steps:
    /// - Mount a button of a box of 40 x 20.
    ///
    /// Expected:
    /// - The button's one child is the box; it has no look, or one with no background, border paint, or foreground; it writes a
    ///   hit region.
    /// </remarks>
    [Fact]
    public void Button_HoldsTheContent_AndHasNoLook() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element content = default;
            Element button = default;
            scene.Mount(() => button = Button(content = Box().Width(40).Height(20), () => { }));
            ref UiNode node = ref scene.Tree.Nodes.GetRef(button.Node);
            Assert.Equal(content.Node, node.FirstChild);
            Assert.True(scene.Tree.Nodes.GetRef(content.Node).NextSibling.IsNone);
            Assert.True(node.Visual is null || (node.Visual.Background is null && node.Visual.BorderPaint is null && node.Visual.Foreground is null));
            Assert.True(node.Input!.WritesHitRegion);
        });

    /// <summary>
    /// A click on the button's content runs the button's action, and the button is pressed while the left button is down on it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a button of a box of 40 x 20 at the top left, whose action counts.
    ///
    /// Steps:
    /// - Press the left button at (10, 10); read the pseudo-state; release.
    ///
    /// Expected:
    /// - Pressed while down, not after; the action ran once.
    /// </remarks>
    [Fact]
    public void Button_Click_RunsTheAction_AndPressesWhileDown() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            Element button = default;
            scene.Mount(() => button = Button(Box().Width(40).Height(20), () => clicks++));

            scene.Send(PointerInputKind.Down, 10, 10, PointerButtons.Left);
            Assert.True((scene.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0);
            scene.Send(PointerInputKind.Up, 10, 10, PointerButtons.None);
            Assert.False((scene.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0);
            Assert.Equal(1, clicks);
        });

    /// <summary>
    /// A press and a release with no move between them click where the release is on the button, and not where it is outside (Issue
    /// #2279).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a button of a box of 40 x 20 at the top left, whose action counts.
    ///
    /// Steps:
    /// - Press the left button at (10, 10) and release it at (15, 10). Press at (10, 10) and release at (150, 80).
    ///
    /// Expected:
    /// - The action ran once after the first and not again; the button is not pressed at the end.
    /// </remarks>
    [Fact]
    public void Button_ReleasedElsewhere_ClicksOnlyOnIt() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            Element button = default;
            scene.Mount(() => button = Button(Box().Width(40).Height(20), () => clicks++));

            scene.Send(PointerInputKind.Down, 10, 10, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 15, 10, PointerButtons.None);
            int inside = clicks;
            scene.Send(PointerInputKind.Down, 10, 10, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 150, 80, PointerButtons.None);

            Assert.Equal((1, 1), (inside, clicks));
            Assert.False((scene.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0);
        });

    /// <summary>
    /// A button takes the focus: Tab stops at it, and a press on its content gives it the focus (row K1a).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a row of two buttons of boxes of 40 x 20; the window is active.
    ///
    /// Steps:
    /// - Send Tab; then press and release the left button at (50, 10), on the second button's content.
    ///
    /// Expected:
    /// - Tab focuses the first button and is handled; the press focuses the second.
    /// </remarks>
    [Fact]
    public void Button_TakesTheFocus_FromTabAndAPress() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element first = default;
            Element second = default;
            scene.Mount(() => Row(first = Button(Box().Width(40).Height(20), () => { }), second = Button(Box().Width(40).Height(20), () => { })));
            scene.Input.SetActive(true);

            Assert.True(scene.Key(Key.Tab));
            Assert.Equal(first.Node, scene.Tree.MainWindow.Focus.Focused);
            scene.Send(PointerInputKind.Down, 50, 10, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 50, 10, PointerButtons.None);
            Assert.Equal(second.Node, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// The chain's focus and keys: a box takes no focus until it is made focusable; <c>Focus</c> gives it the focus, <c>IsFocused</c>
    /// follows it, and the key and focus handlers of the chain run in the scope they were added in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a column of a plain box and a focusable box with a key-down handler and a focus-in handler that
    ///   record the current scope; the window is active.
    ///
    /// Steps:
    /// - Call Focus on the plain box, then on the focusable box; read IsFocused; send a down of A.
    ///
    /// Expected:
    /// - False for the plain box, true for the other; IsFocused true; both handlers ran once, in the window's root scope.
    /// </remarks>
    [Fact]
    public void Chain_FocusAndKeyHandlers_RunInTheirScope() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element plain = default;
            Element box = default;
            var scopes = new List<ScopeHandle>();
            scene.Mount(() =>
            {
                plain = Box().Width(40).Height(20);
                box = Box()
                    .Width(40)
                    .Height(20)
                    .Focusable()
                    .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => scopes.Add(Scope.Current))
                    .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => scopes.Add(Scope.Current));
                return Column(plain, box);
            });
            scene.Input.SetActive(true);

            Assert.False(plain.Focus());
            Assert.True(box.Focus());
            Assert.True(box.IsFocused().Get());
            _ = scene.Key(Key.A);
            Assert.Equal([scene.RootScope, scene.RootScope], scopes);
        });

    /// <summary>
    /// A focused button clicks on each down of Enter, repeats included, and stops it; Enter with a modifier is not the button's. The
    /// click is a pointer click with a count of 0, no position, no button, no modifier, and the mouse as its type, and an ancestor's
    /// click handler gets it too (row K1b).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a column with a click handler that records the click's values, around a focused button of a
    ///   box of 40 x 20 whose action counts. The window is active.
    ///
    /// Steps:
    /// - Send a down of Enter, a repeated down of Enter, and a down of Control+Enter.
    ///
    /// Expected:
    /// - Two clicks, the first two keys handled and the third not; each recorded click has count 0, a NaN position and local position,
    ///   no button, no buttons, no modifier, the mouse, and the key's timestamp.
    /// </remarks>
    [Fact]
    public void Button_Enter_ClicksOnEachDown() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            Element button = default;
            var seen = new List<string>();
            scene.Mount(() =>
            {
                button = Button(Box().Width(40).Height(20), () => clicks++);
                return Column(button)
                    .On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                        seen.Add(
                            $"{e.ClickCount} {float.IsNaN(e.Position.X)} {float.IsNaN(e.LocalPosition.X)} {e.Button} {e.Buttons} {e.Modifiers} {e.PointerType} {e.Timestamp.TotalSeconds}"
                        )
                    );
            });
            scene.Input.SetActive(true);
            Assert.True(button.Focus());

            var handled = new[] { scene.Key(Key.Enter), scene.Key(Key.Enter, repeat: true), scene.Key(Key.Enter, modifiers: KeyModifiers.Control) };

            Assert.Equal([true, true, false], handled);
            Assert.Equal(2, clicks);
            Assert.Equal(["0 True True None None None Mouse 1", "0 True True None None None Mouse 1"], seen);
        });

    /// <summary>
    /// Space presses a focused button on its down and clicks it on its up; a repeat does nothing more, and a focus lost while Space is
    /// down releases the button with no click (row K1b, Avalonia's Button).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a row of a focused button (whose action counts) and a second button. The window is active.
    ///
    /// Steps:
    /// - Down of Space; read the pressed state; repeated down; up. Down of Space; Tab to the second button; up of Space.
    ///
    /// Expected:
    /// - Pressed after the down, one click after the up and not pressed. After the Tab not pressed, and the up makes no click: one
    ///   click in all.
    /// </remarks>
    [Fact]
    public void Button_Space_PressesOnDownAndClicksOnUp() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            Element button = default;
            scene.Mount(() => Row(button = Button(Box().Width(40).Height(20), () => clicks++), Button(Box().Width(40).Height(20), () => { })));
            scene.Input.SetActive(true);
            Assert.True(button.Focus());
            bool Pressed() => (scene.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;

            Assert.True(scene.Key(Key.Space));
            bool pressedAfterDown = Pressed();
            Assert.True(scene.Key(Key.Space, repeat: true));
            Assert.True(scene.Key(Key.Space, KeyEventKind.Up));
            (int, bool) afterUp = (clicks, Pressed());

            _ = scene.Key(Key.Space);
            Assert.True(scene.Key(Key.Tab));
            bool pressedAfterTab = Pressed();
            _ = scene.Key(Key.Space, KeyEventKind.Up);

            Assert.True(pressedAfterDown);
            Assert.Equal((1, false), afterUp);
            Assert.False(pressedAfterTab);
            Assert.Equal(1, clicks);
        });

    /// <summary>
    /// Of Space and a pointer that press a button together, the first alone counts: a pointer that presses and lets go while Space is
    /// down makes no click and leaves the button pressed, and the up of Space clicks it (Issue #1707).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a focused button or check box with a content of 40 x 20, whose action or changes
    ///   count. The window is active.
    ///
    /// Steps:
    /// - Down of Space; press the pointer on the button and release it, on the button or outside it; up of Space. Then a click of the
    ///   pointer alone.
    ///
    /// Expected:
    /// - No click before the up of Space, and pressed still; one after it, and not pressed. The pointer's click counts again.
    /// </remarks>
    /// <param name="part">The part: those that take Space as a button does share its code.</param>
    /// <param name="x">Where the pointer lets go.</param>
    [Theory]
    [InlineData("button", 10)]
    [InlineData("button", 100)]
    [InlineData("check box", 10)]
    [InlineData("check box", 100)]
    public void Button_PointerWhileSpaceIsDown_LeavesTheClickToSpace(string part, int x) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            bool last = false;
            Element button = default;
            Element content = default;
            var isChecked = Signal.Create(false);
            scene.Mount(() =>
            {
                content = Box().Width(40).Height(20);
                button = part == "button" ? Button(content, () => clicks++) : Checkbox(content, isChecked);
                return Row(button);
            });
            scene.Input.SetActive(true);
            Assert.True(button.Focus());
            bool Pressed() => (scene.Tree.Nodes.GetRef(scene.Tree.Nodes.GetRef(content.Node).Parent).Pseudo & PseudoState.Pressed) != 0;

            // A check box has no action: its changes are its clicks.
            int Clicks()
            {
                clicks += isChecked.Peek() == last ? 0 : 1;
                last = isChecked.Peek();
                return clicks;
            }

            _ = scene.Key(Key.Space);
            scene.Send(PointerInputKind.Down, 10, 10, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, x, 10, PointerButtons.None);
            (int, bool) between = (Clicks(), Pressed());
            _ = scene.Key(Key.Space, KeyEventKind.Up);
            (int, bool) after = (Clicks(), Pressed());
            scene.Send(PointerInputKind.Down, 10, 10, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 10, 10, PointerButtons.None);

            Assert.Equal((0, true), between);
            Assert.Equal((1, false), after);
            Assert.Equal(2, Clicks());
        });

    /// <summary>
    /// Space that goes down and up while the pointer holds a button does nothing, and the pointer's release clicks it (Issue #1707).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a focused button of 40 x 20, whose action counts. The window is active.
    ///
    /// Steps:
    /// - Press the pointer on the button; down and up of Space; release the pointer on the button. Then Space alone.
    ///
    /// Expected:
    /// - No click before the release, and pressed still; one after it, and not pressed. Space clicks again.
    /// </remarks>
    [Fact]
    public void Button_SpaceWhileThePointerHoldsIt_LeavesTheClickToThePointer() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            Element button = default;
            scene.Mount(() => Row(button = Button(Box().Width(40).Height(20), () => clicks++)));
            scene.Input.SetActive(true);
            Assert.True(button.Focus());
            bool Pressed() => (scene.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;

            scene.Send(PointerInputKind.Down, 10, 10, PointerButtons.Left);
            _ = scene.Key(Key.Space);
            _ = scene.Key(Key.Space, KeyEventKind.Up);
            (int, bool) between = (clicks, Pressed());
            scene.Send(PointerInputKind.Up, 10, 10, PointerButtons.None);
            (int, bool) after = (clicks, Pressed());
            _ = scene.Key(Key.Space);
            _ = scene.Key(Key.Space, KeyEventKind.Up);

            Assert.Equal((0, true), between);
            Assert.Equal((1, false), after);
            Assert.Equal(2, clicks);
        });

    /// <summary>
    /// A button disabled while Space is down is released: enabled again it is not pressed, and the next up of Space makes no click
    /// (PR #360's review). Its own focus-out handler is not called, as a disabled node's handlers are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 holding a focused button whose action counts. The window is active.
    ///
    /// Steps:
    /// - Down of Space; disable the button; enable it; read the pressed state; focus it again; up of Space.
    ///
    /// Expected:
    /// - Not pressed after it is enabled; no click.
    /// </remarks>
    [Fact]
    public void Button_DisabledWhileSpaceIsDown_IsReleasedWithNoClick() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int clicks = 0;
            Element button = default;
            scene.Mount(() => button = Button(Box().Width(40).Height(20), () => clicks++));
            scene.Input.SetActive(true);
            Assert.True(button.Focus());

            _ = scene.Key(Key.Space);
            scene.Tree.SetDisabled(button.Node, true);
            scene.Tree.SetDisabled(button.Node, false);
            bool pressed = (scene.Tree.Nodes.GetRef(button.Node).Pseudo & PseudoState.Pressed) != 0;
            Assert.True(button.Focus());
            _ = scene.Key(Key.Space, KeyEventKind.Up);

            Assert.False(pressed);
            Assert.Equal(0, clicks);
        });

    /// <summary>
    /// A button refuses no action, as the chain's click handler does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window.
    ///
    /// Steps:
    /// - Mount a root function that makes a button of a box with a null action.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/>.
    /// </remarks>
    [Fact]
    public void Button_NullAction_Throws() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Assert.Throws<ArgumentNullException>(() => scene.Mount(() => Button(Box(), null!)));
            Assert.Throws<ArgumentNullException>(() => scene.Mount(() => Button("label", null!)));
        });

    // A window of 200 x 100 logical pixels with no text, as the window's host makes one.
    private sealed class Scene : IDisposable
    {
        private readonly NodeHandle _root;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly WindowFrames _frames;
        private ScopeHandle _scope;

        public Scene()
        {
            Tree = new UiTree();
            _root = Tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(Tree, _root, new NoTarget(), _atlas, new NoScheduler(), Gray);
            Input = new WindowInput(Tree, _frames, new NoPlatform());
        }

        public UiTree Tree { get; }

        public WindowInput Input { get; }

        public ScopeHandle RootScope => _scope;

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(200, 100), 1);
        }

        public void Send(PointerInputKind kind, int x, int y, PointerButtons buttons) =>
            Input.Handle(new PointerInput(kind, x, y, PointerButton.Left, buttons, KeyModifiers.None, 1, TimeSpan.Zero, PointerType.Mouse));

        public bool Key(Key key, KeyEventKind kind = KeyEventKind.Down, KeyModifiers modifiers = KeyModifiers.None, bool repeat = false) =>
            Input.Handle(new KeyInput(kind, key, PhysicalKey.None, default, modifiers, repeat, TimeSpan.FromSeconds(1)));

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn in these tests.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) =>
            throw new InvalidOperationException("No glyph is drawn in these tests.");
    }

    /// <summary>
    /// The window's table of buttons that take Enter themselves (design §13.1, "The dialog and flyout group", A1) holds each live
    /// button, and takes the freed ones out as it grows, so that it stays within twice the live buttons, with no cleanup per button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A part of 300 buttons of an empty box, shown while a signal is true.
    ///
    /// Steps:
    /// - Hide and show the part 10 times, settling each time; read the table's count and whether it holds each live button.
    ///
    /// Expected:
    /// - At most 600 nodes (with no pruning, 3,300), and every live button among them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EnterButtons_FreedButtonsLeaveTheTable_AsItGrows()
    {
        var shown = Signal.Create(true);
        var buttons = new Element[300];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Show(shown, () =>
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i] = Button(Box().Width(10).Height(10), static () => { });
                }

                return Column(buttons);
            }));
        for (int i = 0; i < 10; i++)
        {
            shown.Set(false);
            _ = app.PumpAndSettle();
            shown.Set(true);
            _ = app.PumpAndSettle();
        }

        HashSet<NodeHandle> table = EnterButtonTable.Of(app.Tree).EnterButtons;

        Assert.InRange(table.Count, 300, 600);
        Assert.All(buttons, button => Assert.Contains(button.Node, table));
    }
}
