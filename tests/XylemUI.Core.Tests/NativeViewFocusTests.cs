using System.Text;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The keyboard of a native view (row NV1, design §5.0.6, "フォーカスとキー", and §7.1): when the view gets the OS's focus and when the window takes it
// back, and which of the keys the view got the window takes from it. The view and the window record what they are told.
[Collection(UiThreadGroup.Name)]
public sealed class NativeViewFocusTests(UiThreadFixture ui)
{
    /// <summary>
    /// Tab enters a view at its first element and Shift+Tab at its last; leaving the view, the focus goes to the node after it or before it, and the
    /// window takes the keyboard. Between two nodes with no view nothing is told.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An active window with four focusable nodes in order: A, the view's node, B, C. Nothing has the focus.
    ///
    /// Steps:
    /// - Tab twice; the view reports that Tab left it. Tab; Shift+Tab twice; the view reports that Shift+Tab left it.
    ///
    /// Expected:
    /// - The focus: A, view, B, C, B, view, A.
    /// - Told: the view "First", the window "take", the view "End", the window "take", in that order.
    /// </remarks>
    [Fact]
    public void Tab_EntersAndLeavesTheView() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable();
            (NodeHandle node, _) = scene.View();
            NodeHandle b = scene.Focusable();
            NodeHandle c = scene.Focusable();
            FocusManager focus = scene.Tree.MainWindow.Focus;
            var focused = new List<NodeHandle>();

            Step(() => scene.Key(Key.Tab));
            Step(() => scene.Key(Key.Tab));
            Step(() => focus.LeaveNativeView(node, backward: false));
            Step(() => scene.Key(Key.Tab));
            Step(() => scene.Key(Key.Tab, KeyModifiers.Shift));
            Step(() => scene.Key(Key.Tab, KeyModifiers.Shift));
            Step(() => focus.LeaveNativeView(node, backward: true));

            Assert.Equal([a, node, b, c, b, node, a], focused);
            Assert.Equal(["view First", "take", "view End", "take"], scene.Log);

            void Step(Action move)
            {
                move();
                focused.Add(focus.Focused);
            }
        });

    /// <summary>
    /// When nothing outside a view takes the focus, a view that Tab left gets the keyboard again at its other end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An active window whose only focusable node is the view's, which has the focus.
    ///
    /// Steps:
    /// - The view reports that Tab left it, and then that Shift+Tab did.
    ///
    /// Expected:
    /// - The view is told "Last" for the call that gave the focus, then "First", then "End"; it keeps the focus, and the window takes nothing.
    /// </remarks>
    [Fact]
    public void Leave_WithNothingOutside_EntersAtTheOtherEnd() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle node, _) = scene.View();
            _ = scene.Tree.MainWindow.Focus.Focus(node);

            scene.Tree.MainWindow.Focus.LeaveNativeView(node, backward: false);
            scene.Tree.MainWindow.Focus.LeaveNativeView(node, backward: true);

            Assert.Equal(["view Last", "view First", "view End"], scene.Log);
            Assert.Equal(node, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A window that is active again gives the keyboard to the view of the focused node when the OS has given it to the window, and not before; a
    /// focus moved while the window is not active tells nothing until then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a node A and a view's node, which has the focus.
    ///
    /// Steps:
    /// - Deactivate, activate; then the OS gives the window the keyboard (<c>WM_SETFOCUS</c>).
    /// - Deactivate, focus A, activate, the OS's notice; deactivate, focus the view's node, activate, the OS's notice.
    ///
    /// Expected:
    /// - Nothing for the first two; "view Last" for the notice.
    /// - Nothing with A; "view Last" once with the view's node.
    /// </remarks>
    [Fact]
    public void WindowReturn_GivesTheViewTheKeyboard() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable();
            (NodeHandle node, _) = scene.View();
            FocusManager focus = scene.Tree.MainWindow.Focus;
            _ = focus.Focus(node);
            scene.Log.Clear();

            scene.Input.SetActive(false);
            scene.Input.SetActive(true);
            Assert.Empty(scene.Log);
            focus.WindowTookKeyboard();
            Assert.Equal(["view Last"], scene.Log);
            scene.Log.Clear();

            foreach (NodeHandle next in new[] { a, node })
            {
                scene.Input.SetActive(false);
                _ = focus.Focus(next);
                scene.Input.SetActive(true);
                Assert.Empty(scene.Log);
                focus.WindowTookKeyboard();
            }

            Assert.Equal(["view Last"], scene.Log);
        });

    /// <summary>
    /// A view that took the keyboard by itself gives its node the focus and is told nothing; behind a modal scope the keyboard goes back to the
    /// window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An active window with a focused node A, a view's node, and a box with a focusable node M.
    ///
    /// Steps:
    /// - The view reports that it has the keyboard. Then the box takes the focus as a modal scope, M has the focus, and the view reports again.
    ///
    /// Expected:
    /// - The view's node has the focus, and the log is empty.
    /// - "take" as M gets the focus, and again for the report; M keeps the focus.
    /// </remarks>
    [Fact]
    public void ViewThatTookTheKeyboard_GetsTheFocus_UnlessItCannot() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable();
            (NodeHandle node, _) = scene.View();
            NodeHandle modal = Box(scene.Tree, scene.Root, new LayoutStyle());
            NodeHandle inside = scene.Focusable(modal);
            FocusManager focus = scene.Tree.MainWindow.Focus;
            _ = focus.Focus(a);

            focus.NativeViewTookKeyboard(node);
            Assert.Equal(node, focus.Focused);
            Assert.Empty(scene.Log);

            focus.PushScope(modal, modal: true);
            _ = focus.Focus(inside);
            focus.NativeViewTookKeyboard(node);

            Assert.Equal(["take", "take"], scene.Log);
            Assert.Equal(inside, focus.Focused);
        });

    /// <summary>
    /// The window takes the keyboard back when the view's node loses the focus: removed, hidden, disabled, or with its view taken away.
    /// </summary>
    /// <param name="how">What happens to the node.</param>
    /// <remarks>
    /// Preconditions:
    /// - An active window whose view's node has the focus.
    ///
    /// Steps:
    /// - Do what <paramref name="how"/> says.
    ///
    /// Expected:
    /// - "take" once.
    /// </remarks>
    [Theory]
    [InlineData("removed")]
    [InlineData("disabled")]
    [InlineData("kept disabled")]
    [InlineData("view taken away")]
    [InlineData("focus cleared")]
    public void LostFocus_GivesTheWindowTheKeyboard(string how) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle node, _) = scene.View();
            if (how == "kept disabled")
            {
                scene.Tree.SetFocusableWhenDisabled(node);
            }

            _ = scene.Tree.MainWindow.Focus.Focus(node);
            scene.Log.Clear();

            switch (how)
            {
                case "removed":
                    scene.Tree.Remove(node);
                    break;
                case "view taken away":
                    scene.Tree.SetNativeView(node, null);
                    break;
                case "focus cleared":
                    scene.Tree.SetFocusable(node, false);
                    break;
                default:
                    scene.Tree.SetDisabled(node, true);
                    break;
            }

            Assert.Equal(["take"], scene.Log);
        });

    /// <summary>
    /// Of the keys a view asks about, the window takes those the app's keymap has a handled action for; the window's own defaults, the keys that type a
    /// character, the keys with no binding, and those bound to nothing stay with the view. No key handler of the window gets any.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view's node has the focus; its parent handles an action and logs the keys that go down. The keymap has the defaults and the app's rows:
    ///   <c>ctrl-s</c>, <c>f5</c>, <c>ctrl-alt-q</c>, and <c>s</c> for the action, <c>f6</c> for nothing.
    ///
    /// Steps:
    /// - Ask about Ctrl+S, F5, Tab, Esc, Down, Ctrl+Plus, F6, Ctrl+J, S, and Ctrl+Alt+Q that types "@" (AltGr).
    /// - Bind <c>escape</c> to the action, and ask about Esc.
    ///
    /// Expected:
    /// - Taken: Ctrl+S, F5, and Esc once it is bound, with an action for each. No key reaches the handler.
    /// </remarks>
    [Fact]
    public void Key_TakesTheAppsBindingsOnly() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle node, _) = scene.View();
            int actions = 0;
            int keys = 0;
            scene.Tree.AddActionHandler(scene.Root, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => actions++);
            scene.Tree.AddKeyHandler(scene.Root, KeyEventKind.Down, EventPhase.Capture, (in KeyEvent _) => keys++);
            scene.BindAll("ctrl-s", "f5", "ctrl-alt-q", "s");

            _ = scene.Tree.MainWindow.Keymap.Bind("f6", null);
            _ = scene.Tree.MainWindow.Focus.Focus(node);

            Assert.True(scene.Ask(Key.S, KeyModifiers.Control));
            Assert.True(scene.Ask(Key.F5));
            Assert.False(scene.Ask(Key.Tab));
            Assert.False(scene.Ask(Key.Escape));
            Assert.False(scene.Ask(Key.Down));
            Assert.False(scene.Ask(Key.Add, KeyModifiers.Control));
            Assert.False(scene.Ask(Key.F6));
            Assert.False(scene.Ask(Key.J, KeyModifiers.Control));
            Assert.False(scene.Ask(Key.S, character: 's'));
            Assert.False(scene.Ask(Key.Q, KeyModifiers.Control | KeyModifiers.Alt, character: '@', prefers: true));

            _ = scene.Tree.MainWindow.Keymap.Bind("escape", new ActionTitleTests.Titled());
            Assert.True(scene.Ask(Key.Escape));

            Assert.Equal((3, 0), (actions, keys));
            Assert.Equal(node, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// Of the default rows of the parts around a view, the window takes those with Control, Alt, or Windows held and those of F1 to F24; the arrows,
    /// Esc, and the other keys stay with the view. The same row added by the app is taken whatever its key, and the rows of the window itself stay with
    /// the view also with Control held.
    /// </summary>
    /// <param name="keys">The row's keys.</param>
    /// <param name="key">The key asked about.</param>
    /// <param name="modifiers">The modifiers held.</param>
    /// <param name="partTakes">Whether a part's row takes the key.</param>
    /// <remarks>
    /// Preconditions:
    /// - A view's node has the focus. Its parent has the context "Part" and handles the action.
    ///
    /// Steps:
    /// - Ask about the key with the row as a default row of the part; as a default row of the window; and as a row of the app with the part's context.
    ///
    /// Expected:
    /// - <paramref name="partTakes"/>; not taken; taken.
    /// </remarks>
    [Theory]
    [InlineData("ctrl-tab", Key.Tab, KeyModifiers.Control, true)]
    [InlineData("alt-down", Key.Down, KeyModifiers.Alt, true)]
    [InlineData("f4", Key.F4, KeyModifiers.None, true)]
    [InlineData("shift-f4", Key.F4, KeyModifiers.Shift, true)]
    [InlineData("left", Key.Left, KeyModifiers.None, false)]
    [InlineData("shift-left", Key.Left, KeyModifiers.Shift, false)]
    [InlineData("escape", Key.Escape, KeyModifiers.None, false)]
    public void Key_OfAPartsDefaultRow(string keys, Key key, KeyModifiers modifiers, bool partTakes) =>
        ui.Invoke(() =>
        {
            Assert.Equal(partTakes, Takes(keymap => keymap.AddGroup(1, rows => Bind(rows, "Part"))));
            Assert.False(Takes(keymap => keymap.AddGroup(1, rows => Bind(rows, CoreKeyBindings.WindowContext))));
            Assert.True(Takes(keymap => Bind(keymap, "Part")));

            void Bind(Keymap keymap, string context) => _ = keymap.Bind(keys, new ActionTitleTests.Titled(), context);

            bool Takes(Action<Keymap> add)
            {
                var scene = new Scene();
                (NodeHandle node, _) = scene.View();
                scene.Tree.SetKeyContext(scene.Root, "Part");
                int actions = 0;
                scene.Tree.AddActionHandler(scene.Root, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => actions++);
                add(scene.Tree.MainWindow.Keymap);
                _ = scene.Tree.MainWindow.Focus.Focus(node);
                bool taken = scene.Ask(key, modifiers);
                Assert.Equal(taken ? 1 : 0, actions);
                return taken;
            }
        });

    /// <summary>
    /// After the first key of a longer binding the window has the keyboard, and the next key, a letter too, comes to it. The view gets the keyboard
    /// where it had it when the binding is finished, when a key does not match, and when the time has passed; a key that does not match goes to nothing.
    /// </summary>
    /// <param name="end">How the wait ends.</param>
    /// <param name="expected">How often the action runs.</param>
    /// <remarks>
    /// Preconditions:
    /// - A view's node has the focus. The app binds <c>ctrl-k t</c> to the action. The root logs its keys and its text.
    ///
    /// Steps:
    /// - Ask about Ctrl+K; the OS tells that the window has the keyboard. K and Control go up, as keys of the window.
    /// - As <paramref name="end"/> says: T; X and its text; Tab; or the delay passes.
    ///
    /// Expected:
    /// - Ctrl+K is taken, "take" is told, and the view is told nothing until the end. Then it is told "Last", and the next key of the window is
    ///   delivered as ever.
    /// - The keys and the text of the wait are stopped and reach no handler; the focus stays on the view's node.
    /// </remarks>
    [Theory]
    [InlineData("match", 1)]
    [InlineData("letter", 0)]
    [InlineData("tab", 0)]
    [InlineData("time", 0)]
    public void LongerBinding_HoldsTheKeyboard(string end, int expected) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle node, _) = scene.View();
            _ = scene.Focusable();
            int actions = 0;
            var handled = new List<string>();
            scene.Tree.AddActionHandler(scene.Root, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => actions++);
            scene.Tree.AddKeyHandler(scene.Root, KeyEventKind.Down, EventPhase.Capture, (in KeyEvent e) => handled.Add($"{e.Key}"));
            scene.Tree.AddKeyHandler(scene.Root, KeyEventKind.Up, EventPhase.Capture, (in KeyEvent e) => handled.Add($"{e.Key} up"));
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-k t", new ActionTitleTests.Titled());
            _ = scene.Tree.MainWindow.Focus.Focus(node);
            scene.Log.Clear();

            Assert.True(scene.Ask(Key.K, KeyModifiers.Control));
            scene.Tree.MainWindow.Focus.WindowTookKeyboard();
            Assert.True(scene.Key(Key.K, KeyModifiers.Control, KeyEventKind.Up));
            Assert.True(scene.Key(Key.LeftCtrl, kind: KeyEventKind.Up));
            Assert.Equal(["take"], scene.Log);

            switch (end)
            {
                case "match":
                    Assert.True(scene.Key(Key.T, character: 't'));
                    break;
                case "letter":
                    Assert.True(scene.Input.Handle(new TextInput("x", TimeSpan.Zero)));
                    Assert.True(scene.Key(Key.X, character: 'x'));
                    break;
                case "tab":
                    Assert.True(scene.Key(Key.Tab));
                    break;
                default:
                    scene.Time.Elapse();
                    break;
            }

            Assert.Equal(["take", "view Last"], scene.Log);
            Assert.Empty(handled);
            Assert.Equal((expected, 0, node), (actions, scene.Input.PendingKeyCount, scene.Tree.MainWindow.Focus.Focused));

            _ = scene.Key(Key.J, KeyModifiers.Control);
            Assert.Equal(["J"], handled);
        });

    /// <summary>
    /// A wait for the next key that the time ends runs the shorter binding of the first key; a key that does not match, and has a binding of its own,
    /// acts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view's node has the focus. The app binds <c>ctrl-k t</c>, <c>ctrl-k</c>, and <c>ctrl-s</c> to the action.
    ///
    /// Steps:
    /// - Ask about Ctrl+K and let the time pass. Ask about Ctrl+K, and press Ctrl+S in the window.
    ///
    /// Expected:
    /// - One action, then two more: Ctrl+K's and Ctrl+S's.
    /// </remarks>
    [Fact]
    public void LongerBinding_GivenUp_RunsTheShorterOnes() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle node, _) = scene.View();
            int actions = 0;
            scene.Tree.AddActionHandler(scene.Root, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => actions++);
            scene.BindAll("ctrl-k t", "ctrl-k", "ctrl-s");

            _ = scene.Tree.MainWindow.Focus.Focus(node);

            Assert.True(scene.Ask(Key.K, KeyModifiers.Control));
            scene.Time.Elapse();
            Assert.Equal(1, actions);

            Assert.True(scene.Ask(Key.K, KeyModifiers.Control));
            Assert.True(scene.Key(Key.S, KeyModifiers.Control));
            Assert.Equal(3, actions);
        });

    /// <summary>
    /// The focus that moves, and the window that stops being active, end the wait for the next key: the view is not given the keyboard for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An active window with a node A and a view's node, which has the focus. The app binds <c>ctrl-k t</c>.
    ///
    /// Steps:
    /// - Ask about Ctrl+K, focus A, and press T. Focus the view's node, ask about Ctrl+K, and deactivate the window.
    ///
    /// Expected:
    /// - T goes to A's handler, and the view is told nothing after A has the focus.
    /// - After the deactivation nothing more is told.
    /// </remarks>
    [Fact]
    public void LongerBinding_EndsWithTheFocus() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable();
            (NodeHandle node, _) = scene.View();
            int keys = 0;
            scene.Tree.AddKeyHandler(a, KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => keys++);
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-k t", new ActionTitleTests.Titled());
            _ = scene.Tree.MainWindow.Focus.Focus(node);
            scene.Log.Clear();

            _ = scene.Ask(Key.K, KeyModifiers.Control);
            _ = scene.Tree.MainWindow.Focus.Focus(a);
            _ = scene.Key(Key.T, character: 't');
            Assert.Equal(1, keys);
            Assert.DoesNotContain("view Last", scene.Log);

            _ = scene.Tree.MainWindow.Focus.Focus(node);
            _ = scene.Ask(Key.K, KeyModifiers.Control);
            scene.Log.Clear();
            scene.Input.SetActive(false);
            scene.Time.Elapse();
            Assert.Empty(scene.Log);
        });

    /// <summary>
    /// F10, and Alt pressed and released alone, go to the menu bar from a view, and stay with the view in a window without one. Alt with a letter goes
    /// to what has the letter as its access key, and stays with the view when nothing has; its release does not select the menu bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view's node has the focus. The window has neither a menu bar nor access keys.
    ///
    /// Steps:
    /// - Ask about F10 down, Alt down and up, and Alt+F. Give the window a menu bar that logs and takes F10 and Alt's release, and the access key F
    ///   that logs; ask about the same, and about Alt+G. Release Alt.
    ///
    /// Expected:
    /// - Nothing is taken at first. Then F10, Alt's release alone, and Alt+F are, and Alt+G and the release after it are not.
    /// </remarks>
    [Fact]
    public void Key_AltAndF10_GoToWhatTheyAreFor() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle node, _) = scene.View();
            var log = new List<string>();
            _ = scene.Tree.MainWindow.Focus.Focus(node);

            Assert.Equal([false, false, false, false], Ask());
            scene.Tree.MainWindow.MenuBarKeys = (_, key) =>
            {
                log.Add(key.ToString());
                return key != MenuBarKey.AltDown;
            };
            scene.Tree.AccessKeys = (_, letter, _) =>
            {
                log.Add($"access {letter}");
                return letter == 'f';
            };
            Assert.Equal([true, false, true, true], Ask());
            Assert.Equal(["F10", "AltDown", "AltUp", "access f"], log);
            log.Clear();

            Assert.False(scene.Ask(Key.LeftAlt, KeyModifiers.Alt));
            Assert.False(scene.Ask(Key.G, KeyModifiers.Alt, character: 'g'));
            Assert.False(scene.Ask(Key.LeftAlt, kind: KeyEventKind.Up));
            Assert.Equal(["AltDown", "access g"], log);

            bool[] Ask() =>
                [
                    scene.Ask(Key.F10),
                    scene.Ask(Key.LeftAlt, KeyModifiers.Alt),
                    scene.Ask(Key.LeftAlt, kind: KeyEventKind.Up),
                    scene.Ask(Key.F, KeyModifiers.Alt, character: 'f'),
                ];
        });

    /// <summary>
    /// Before the OS's window is destroyed, each view in the tree is told once, drawn or not, also after one that throws; one whose node is gone is
    /// not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with four views' nodes, none drawn. The first view throws as it is told; the third node is removed.
    ///
    /// Steps:
    /// - Tell the window's views that it closes, twice.
    ///
    /// Expected:
    /// - The first, the second, and the fourth view were told once, the third never; the exception was reported.
    /// </remarks>
    [Fact]
    public void Closing_TellsEachViewOnce() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (NodeHandle Node, Recorder View)[] views = [scene.View(), scene.View(), scene.View(), scene.View()];
            views[0].View.Throws = true;
            scene.Tree.Remove(views[2].Node);
            var reports = new List<ErrorReport>();
            Action<ErrorReport> before = ErrorReporting.Handler;
            ErrorReporting.Handler = reports.Add;
            try
            {
                scene.Tree.MainWindow.CloseNativeViews();
                scene.Tree.MainWindow.CloseNativeViews();
            }
            finally
            {
                ErrorReporting.Handler = before;
            }

            Assert.Equal([1, 1, 0, 1], views.Select(view => view.View.Closings));
            _ = Assert.Single(reports);
        });

    /// <summary>
    /// The windows of an app share the tree: one that closes tells its own views, not those of the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, and a view's node in each.
    ///
    /// Steps:
    /// - Tell the second window's views that it closes, then the first's.
    ///
    /// Expected:
    /// - After the first step only the second window's view was told; after the second step each was told once.
    /// </remarks>
    [Fact]
    public void Closing_OneOfTwoWindows_TellsItsOwnViews() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var second = new UiWindow(scene.Tree);
            NodeHandle secondRoot = scene.Tree.CreateNode(second, new LayoutStyle());
            (_, Recorder mine) = scene.View();
            (_, Recorder other) = scene.View(secondRoot);

            second.CloseNativeViews();
            Assert.Equal((0, 1), (mine.Closings, other.Closings));

            scene.Tree.MainWindow.CloseNativeViews();
            Assert.Equal((1, 1), (mine.Closings, other.Closings));
        });

    /// <summary>
    /// Moving the focus into a view and out of it, and asking about a key, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An active window with a node A and a view's node; <c>ctrl-s</c> is bound to a handled action.
    ///
    /// Steps:
    /// - 1,000 times: Tab from A to the view, ask about Ctrl+S and Ctrl+J, and leave the view.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void FocusAndKeys_DoNotAllocate() =>
        ui.Invoke(() =>
        {
            var scene = new Scene { Logs = false };
            NodeHandle a = scene.Focusable();
            (NodeHandle node, _) = scene.View();
            scene.Tree.AddActionHandler(scene.Root, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => { });
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-s", new ActionTitleTests.Titled());
            _ = scene.Tree.MainWindow.Focus.Focus(a);

            _ = PerformanceAssert.DoesNotAllocate(1_000, round =>
            {
                _ = scene.Key(Key.Tab);
                _ = scene.Ask(Key.S, KeyModifiers.Control);
                _ = scene.Ask(Key.J, KeyModifiers.Control);
                scene.Tree.MainWindow.Focus.LeaveNativeView(node, backward: false);
            });

            Assert.Equal(a, scene.Tree.MainWindow.Focus.Focused);
        });

    // An active window whose keymap is its own, with the time the test turns.
    private sealed class Scene
    {
        public Scene()
        {
            Root = Tree.CreateNode(new LayoutStyle { Width = Length.Px(200), Height = Length.Px(100) });
            var frames = new WindowFrames(Tree, Root, new CountingTarget(), new GlyphAtlas(new NoGlyphs()), new CountingScheduler(), default);
            Input = new WindowInput(Tree, frames, new Platform());
            Tree.MainWindow.Keymap = new Keymap();
            Tree.MainWindow.Time = Time;
            Tree.MainWindow.TakeKeyboard = () => Note("take");
            frames.Resize(new Size(200, 100), 1);
            Input.SetActive(true);
        }

        public UiTree Tree { get; } = new();

        public NodeHandle Root { get; }

        public WindowInput Input { get; }

        public OneTimer Time { get; } = new();

        public List<string> Log { get; } = [];

        public bool Logs { get; init; } = true;

        public NodeHandle Focusable(NodeHandle? parent = null)
        {
            NodeHandle node = Box(Tree, parent ?? Root, new LayoutStyle());
            Tree.SetFocusable(node, true);
            return node;
        }

        public (NodeHandle Node, Recorder View) View(NodeHandle? parent = null)
        {
            NodeHandle node = Focusable(parent);
            var view = new Recorder(this);
            Tree.SetNativeView(node, view);
            return (node, view);
        }

        public void BindAll(params ReadOnlySpan<string> rows)
        {
            foreach (string row in rows)
            {
                _ = Tree.MainWindow.Keymap.Bind(row, new ActionTitleTests.Titled());
            }
        }

        public void Note(string what)
        {
            if (Logs)
            {
                Log.Add(what);
            }
        }

        // A key the window got.
        public bool Key(Key key, KeyModifiers modifiers = KeyModifiers.None, KeyEventKind kind = KeyEventKind.Down, char character = '\0') =>
            Input.Handle(Of(kind, key, modifiers, new Rune(character), false));

        // A key the view got and asks the window about.
        public bool Ask(
            Key key,
            KeyModifiers modifiers = KeyModifiers.None,
            KeyEventKind kind = KeyEventKind.Down,
            char character = '\0',
            bool prefers = false
        ) => Tree.MainWindow.NativeViewKey!(Of(kind, key, modifiers, new Rune(character), prefers));

        private static KeyInput Of(KeyEventKind kind, Key key, KeyModifiers modifiers, Rune character, bool prefers) =>
            new(kind, key, PhysicalKey.None, character, modifiers, false, TimeSpan.Zero, prefers);
    }

    private sealed class Recorder(Scene scene) : INativeView
    {
        public bool IsOpaque => true;

        public bool Throws { get; set; }

        public int Closings { get; private set; }

        public void Attached(nint layer, INativeViewSite site) { }

        public void Resized(int width, int height) { }

        public void Detached() { }

        public void Refused() { }

        public void TakeKeyboard(NativeViewEntryPoint entry)
        {
            if (scene.Logs)
            {
                scene.Note($"view {entry}");
            }
        }

        public void WindowClosing()
        {
            Closings++;
            if (Throws)
            {
                throw new InvalidOperationException("closing");
            }
        }
    }

    // A clock whose one timer, the kept keys', runs when the test says that its time has passed.
    private sealed class OneTimer : TimeProvider
    {
        private TimerCallback? _callback;
        private object? _state;
        private bool _due;

        public void Elapse()
        {
            Assert.True(_due);
            _due = false;
            _callback!(_state);
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Assert.Null(_callback);
            (_callback, _state, _due) = (callback, state, true);
            return new Timer(this);
        }

        private sealed class Timer(OneTimer clock) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                clock._due = dueTime != Timeout.InfiniteTimeSpan;
                return true;
            }

            public void Dispose() => clock._due = false;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class Platform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
