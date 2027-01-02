using System.Numerics;
using System.Text;
using XylemUI.Testing;

namespace XylemUI.Tests;

// The capture of the keys by the focused node (row K3, design §7, "Taking the keys as they come").
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// While a node captures the keys, each key goes to its handler and to nothing else; when the capture has ended, each works again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box and another focusable one. The root logs each key-down it captures and each text. The keymap has <c>ctrl-s</c>
    ///   for an action the box handles and <c>ctrl-k ctrl-t</c>. The window has access keys and a menu bar, which log.
    ///
    /// Steps:
    /// - Capture the keys. Send downs of Ctrl+S, Ctrl+K, Tab, Esc, Alt with its up, Alt+F with its character, F10, and Alt+F4, and a
    ///   text with no key. Release the keys, and send Ctrl+S, Alt with its up, Alt+F, and F10 again; then Tab.
    ///
    /// Expected:
    /// - In the capture each input is handled, the handler gets each key in order, nothing else logs, the access keys are not shown,
    ///   and the box keeps the focus. After it, the action, the menu bar, and the access keys run, and Tab moves the focus.
    /// </remarks>
    [Fact]
    public void CaptureKeys_EachKey_GoesToTheNodeAlone() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle other) = CaptureScene();
            Element element = new(scene.Tree, box);
            var log = new List<string>();
            scene.Tree.AddKeyHandler(scene.Root, KeyEventKind.Down, EventPhase.Capture, (in KeyEvent e) => log.Add($"root {e.Key}"));
            scene.LogText(scene.Root, "text", log);
            scene.Tree.AddActionHandler(box, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => log.Add("action"));
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-s", new ActionTitleTests.Titled());
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-k ctrl-t", new ActionTitleTests.Titled());
            scene.Tree.MainWindow.AccessKeys = (_, letter, _) => Log($"access {letter}");
            scene.Tree.MainWindow.MenuBarKeys = (_, key) => key != MenuBarKey.AltDown && Log($"menu {key}");
            bool cues = scene.Tree.MainWindow.AccessKeyCues.Get();

            Assert.True(element.CaptureKeys((in KeyEvent e) => log.Add($"{e.Kind} {e.Key} {e.Modifiers}")));
            Assert.True(scene.Key(Key.S, KeyModifiers.Control));
            Assert.True(scene.Key(Key.K, KeyModifiers.Control));
            Assert.True(scene.Tab());
            Assert.True(scene.Key(Key.Escape));
            Assert.True(scene.Key(Key.LeftAlt, KeyModifiers.Alt));
            Assert.Equal(cues, scene.Tree.MainWindow.AccessKeyCues.Get());
            Assert.True(scene.Key(Key.LeftAlt, kind: KeyEventKind.Up));
            Assert.True(AltF());
            Assert.True(scene.Key(Key.F10));
            Assert.True(scene.Key(Key.F4, KeyModifiers.Alt));
            Assert.True(scene.Type("x"));
            Assert.Equal(
                [
                    "Down S Control",
                    "Down K Control",
                    "Down Tab None",
                    "Down Escape None",
                    "Down LeftAlt Alt",
                    "Up LeftAlt None",
                    "Down F Alt",
                    "Down F10 None",
                    "Down F4 Alt",
                ],
                log
            );
            Assert.Equal(box, scene.Tree.MainWindow.Focus.Focused);

            element.ReleaseKeys();
            log.Clear();
            Assert.True(scene.Key(Key.S, KeyModifiers.Control));
            _ = scene.Key(Key.LeftAlt, KeyModifiers.Alt);
            Assert.True(scene.Key(Key.LeftAlt, kind: KeyEventKind.Up));
            Assert.True(AltF());
            Assert.True(scene.Key(Key.F10));
            Assert.Equal(["action", "root LeftAlt", "menu AltUp", "root F", "access f", "root F10", "menu F10"], log);
            Assert.True(scene.Tab());
            Assert.Equal(other, scene.Tree.MainWindow.Focus.Focused);

            bool Log(string entry)
            {
                log.Add(entry);
                return true;
            }

            bool AltF() =>
                scene.Input.Handle(new KeyInput(KeyEventKind.Down, Key.F, PhysicalKey.None, new Rune('f'), KeyModifiers.Alt, false, TimeSpan.Zero));
        });

    /// <summary>
    /// Esc going down three times in a row ends the capture; another key's down between them, a modifier's own included, starts the
    /// count again; a repeat, an up, and an Esc with a modifier are not counted; a handler that throws does not stop the count.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box that captures the keys and records its keys and how the capture ends.
    ///
    /// Steps:
    /// - Send Esc, Esc, Shift, Esc, a repeat of Esc, the up of Esc, Esc; then Shift+Esc, Esc, Esc; read how it ended; then Esc.
    /// - Capture again with a handler that throws, and send Esc three times.
    ///
    /// Expected:
    /// - Not ended before the last Esc; then ended once as <see cref="KeyCaptureEnd.Escaped"/>, and the handler did not get that Esc.
    ///   The second ends so too, with the exception reported (once for the handler that throws in a row).
    /// </remarks>
    [Fact]
    public void CaptureKeys_ThreeEscapesInARow_EndIt() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, _) = CaptureScene();
            Element element = new(scene.Tree, box);
            int downs = 0;
            var ends = new List<KeyCaptureEnd>();
            Assert.True(element.CaptureKeys((in KeyEvent e) => downs += e.Kind == KeyEventKind.Down ? 1 : 0, ends.Add));

            _ = scene.Key(Key.Escape);
            _ = scene.Key(Key.Escape);
            _ = scene.Key(Key.LeftShift, KeyModifiers.Shift);
            _ = scene.Key(Key.Escape);
            _ = scene.Input.Handle(
                new KeyInput(KeyEventKind.Down, Key.Escape, PhysicalKey.None, default, KeyModifiers.None, IsRepeat: true, TimeSpan.Zero)
            );
            _ = scene.Key(Key.Escape, kind: KeyEventKind.Up);
            _ = scene.Key(Key.Escape);
            _ = scene.Key(Key.Escape, KeyModifiers.Shift);
            _ = scene.Key(Key.Escape);
            _ = scene.Key(Key.Escape);
            Assert.Empty(ends);
            Assert.Equal(9, downs);
            Assert.True(scene.Key(Key.Escape));
            Assert.Equal([KeyCaptureEnd.Escaped], ends);
            Assert.Equal(9, downs);

            Assert.True(element.CaptureKeys((in KeyEvent _) => throw new InvalidOperationException("Thrown on purpose."), ends.Add));
            for (int i = 0; i < 3; i++)
            {
                Assert.True(scene.Key(Key.Escape));
            }

            Assert.Equal([KeyCaptureEnd.Escaped, KeyCaptureEnd.Escaped], ends);
            _ = Assert.Single(HeadlessSession.TakeExceptions());
        });

    /// <summary>
    /// The capture ends once, before the focus-out, each time the focus leaves the node or the window stops being active, and does
    /// not come back with the window's activation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box whose focus-outs and captures' ends go to one log, and another focusable box.
    ///
    /// Steps:
    /// - For each way, focus the box, capture the keys, and: focus the other box; press it; make the window not active, then active;
    ///   disable the box; make it not focusable; hide it; remove it. After each, send a down of A.
    ///
    /// Expected:
    /// - Each time: "end FocusLost", then "out box", once each; the handler never gets A. A disabled node's own handlers are not called, so
    ///   disabling it logs the end alone.
    /// </remarks>
    [Fact]
    public void CaptureKeys_TheFocusLeaves_EndsBeforeTheFocusOut() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle other) = CaptureScene();
            var log = new List<string>();
            scene.LogFocus(box, "box", log);
            Action disable = () => scene.Tree.SetDisabled(box, true);
            Action[] ways =
            [
                () => scene.Tree.MainWindow.Focus.Focus(other),
                () => scene.Press(115, 15),
                () =>
                {
                    scene.Input.SetActive(false);
                    scene.Input.SetActive(true);
                },
                disable,
                () => scene.Tree.SetFocusable(box, false),
                () => scene.Hide(box),
                () => scene.Tree.Remove(box),
            ];
            foreach (Action way in ways)
            {
                scene.Tree.SetDisabled(box, false);
                scene.Tree.SetFocusable(box, true);
                scene.Show(box);
                Assert.True(scene.Tree.MainWindow.Focus.Focus(box));
                Assert.True(new Element(scene.Tree, box).CaptureKeys((in KeyEvent e) => log.Add($"key {e.Key}"), end => log.Add($"end {end}")));
                log.Clear();

                way();
                _ = scene.Key(Key.A);

                string[] expected = way == disable ? ["end FocusLost"] : ["end FocusLost", "out box"];
                Assert.Equal(expected, log.Where(entry => entry != "in box"));
            }
        });

    /// <summary>
    /// The capture does not begin, and changes nothing, for a node without the focus, a window that is not active, a node that takes
    /// text, a second time, and from the call that tells its end; a node that begins to take text ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box and another focusable one.
    ///
    /// Steps:
    /// - Capture from the other box; from the box while the window is not active; from the box with a text client; from the box, and
    ///   again with another handler; send A; release from the other box; send Esc three times with an end that captures again.
    ///   Capture once more and give the box a text client.
    ///
    /// Expected:
    /// - False for each but the first of the box and the last. The first handler gets A, also after the other box's release. The last
    ///   ends as <see cref="KeyCaptureEnd.Released"/>.
    /// </remarks>
    [Fact]
    public void CaptureKeys_WhereItCannotBegin_IsFalse() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle other) = CaptureScene();
            Element element = new(scene.Tree, box);
            var log = new List<string>();
            KeyHandler first = (in KeyEvent e) => log.Add($"first {e.Key}");
            KeyHandler second = (in KeyEvent e) => log.Add($"second {e.Key}");

            Assert.False(new Element(scene.Tree, other).CaptureKeys(first));
            scene.Input.SetActive(false);
            Assert.False(element.CaptureKeys(first));
            scene.Input.SetActive(true);
            scene.Tree.SetTextInputClient(box, new NoTextClient());
            Assert.False(element.CaptureKeys(first));
            scene.Tree.SetTextInputClient(box, null);

            bool again = true;
            Assert.True(element.CaptureKeys(first, _ => again = element.CaptureKeys(second)));
            Assert.False(element.CaptureKeys(second));
            new Element(scene.Tree, other).ReleaseKeys();
            Assert.True(scene.Key(Key.A));
            Assert.Equal(["first A"], log);
            for (int i = 0; i < 3; i++)
            {
                _ = scene.Key(Key.Escape);
            }

            Assert.False(again);
            Assert.False(scene.Key(Key.A));

            var ends = new List<KeyCaptureEnd>();
            Assert.True(element.CaptureKeys(second, ends.Add));
            scene.Tree.SetTextInputClient(box, new NoTextClient());
            Assert.Equal([KeyCaptureEnd.Released], ends);
        });

    /// <summary>
    /// A node that keeps the focus while it is disabled does not capture the keys then: its handlers are not called (design §7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box that stays focusable while it is disabled.
    ///
    /// Steps:
    /// - Capture the keys and disable the box. Send a down of A and capture again. Enable the box and capture once more.
    ///
    /// Expected:
    /// - The capture ends once as <see cref="KeyCaptureEnd.FocusLost"/>, the box keeps the focus with no focus-out, and the handler
    ///   does not get A. The capture of the disabled box is false; that of the enabled one is true.
    /// </remarks>
    [Fact]
    public void CaptureKeys_FocusableWhenDisabled_OnlyWhileEnabled() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, _) = CaptureScene();
            scene.Tree.SetFocusableWhenDisabled(box);
            Element element = new(scene.Tree, box);
            var log = new List<string>();
            scene.LogFocus(box, "box", log);
            KeyHandler onKey = (in KeyEvent e) => log.Add($"key {e.Key}");

            Assert.True(element.CaptureKeys(onKey, end => log.Add($"end {end}")));
            scene.Tree.SetDisabled(box, true);
            _ = scene.Key(Key.A);
            bool whileDisabled = element.CaptureKeys(onKey);
            NodeHandle focused = scene.Tree.MainWindow.Focus.Focused;
            scene.Tree.SetDisabled(box, false);

            Assert.Equal(["end FocusLost"], log);
            Assert.False(whileDisabled);
            Assert.Equal(box, focused);
            Assert.True(element.CaptureKeys(onKey));
        });

    /// <summary>
    /// The move of the focus that a capture's end asks for is made at once when the node that captured keeps the focus as it becomes
    /// disabled: no focus event follows there that would make it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box that stays focusable while it is disabled, and another focusable box.
    ///
    /// Steps:
    /// - Capture the keys with an end that focuses the other box; disable the box.
    ///
    /// Expected:
    /// - The other box has the focus.
    /// </remarks>
    [Fact]
    public void CaptureKeys_FocusableWhenDisabled_TheEndsMoveIsMade() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle other) = CaptureScene();
            scene.Tree.SetFocusableWhenDisabled(box);
            Assert.True(new Element(scene.Tree, box).CaptureKeys((in KeyEvent _) => { }, _ => scene.Tree.MainWindow.Focus.Focus(other)));

            scene.Tree.SetDisabled(box, true);

            Assert.Equal(other, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A capture begins and ends within a key's handler: the first key of a longer binding kept before it is dropped, an Alt held at
    /// either end does not select the menu bar, and the end's move of the focus is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box whose key handler captures the keys on Enter; the capture's handler releases them on Q; its end focuses the
    ///   other box. The keymap has <c>ctrl-k ctrl-t</c> for an action the box logs. The window has a menu bar that logs.
    ///
    /// Steps:
    /// - Send Ctrl+K, capture from outside, and release. Send Ctrl+T. Send Enter and its up, then a down of Alt and Q, and Alt's up.
    ///
    /// Expected:
    /// - No action and no menu bar; the capture's handler got Enter's up, Alt, and Q; the other box has the focus.
    /// </remarks>
    [Fact]
    public void CaptureKeys_BeginsAndEndsInAHandler_LeavesNothingOfOneSideOnTheOther() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle other) = CaptureScene();
            Element element = new(scene.Tree, box);
            var log = new List<string>();
            scene.Tree.AddActionHandler(box, EventPhase.Bubble, (in ActionEvent<ActionTitleTests.Titled> _) => log.Add("action"));
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-k ctrl-t", new ActionTitleTests.Titled());
            scene.Tree.MainWindow.MenuBarKeys = (_, key) =>
            {
                if (key != MenuBarKey.AltDown)
                {
                    log.Add("menu");
                }

                return false;
            };
            scene.Tree.AddKeyHandler(box, KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.StopPropagation();
                    Assert.True(element.CaptureKeys(OnCaptured, _ => scene.Tree.MainWindow.Focus.Focus(other)));
                }
            });

            Assert.True(scene.Key(Key.K, KeyModifiers.Control));
            Assert.True(element.CaptureKeys((in KeyEvent _) => { }));
            element.ReleaseKeys();
            _ = scene.Key(Key.T, KeyModifiers.Control);

            Assert.True(scene.Key(Key.Enter));
            Assert.True(scene.Key(Key.Enter, kind: KeyEventKind.Up));
            Assert.True(scene.Key(Key.LeftAlt, KeyModifiers.Alt));
            Assert.True(scene.Key(Key.Q, KeyModifiers.Alt));
            _ = scene.Key(Key.LeftAlt, kind: KeyEventKind.Up);

            Assert.Equal(["Up Enter", "Down LeftAlt", "Down Q"], log);
            Assert.Equal(other, scene.Tree.MainWindow.Focus.Focused);

            void OnCaptured(in KeyEvent e)
            {
                log.Add($"{e.Kind} {e.Key}");
                if (e.Key == Key.Q)
                {
                    e.CurrentTarget.ReleaseKeys();
                }
            }
        });

    /// <summary>
    /// A capture that a key kept for a longer binding begins, as it is delivered after all, takes the key that ended the wait.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box whose key handler logs the keys, and captures them on Ctrl+K. The keymap has <c>ctrl-k ctrl-l ctrl-t</c>.
    ///
    /// Steps:
    /// - Send Ctrl+K and Ctrl+L, which the keymap keeps; then B.
    ///
    /// Expected:
    /// - The box's handler gets Ctrl+K alone; Ctrl+L is dropped; the capture's handler gets B.
    /// </remarks>
    [Fact]
    public void CaptureKeys_BegunByAKeyKept_DropsTheRestAndTakesTheNext() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, _) = CaptureScene();
            var log = new List<string>();
            _ = scene.Tree.MainWindow.Keymap.Bind("ctrl-k ctrl-l ctrl-t", new ActionTitleTests.Titled());
            scene.Tree.AddKeyHandler(box, KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
            {
                log.Add($"box {e.Key}");
                Assert.True(e.CurrentTarget.CaptureKeys((in KeyEvent captured) => log.Add($"capture {captured.Key}")));
            });

            Assert.True(scene.Key(Key.K, KeyModifiers.Control));
            Assert.True(scene.Key(Key.L, KeyModifiers.Control));
            Assert.Empty(log);
            Assert.True(scene.Key(Key.B));

            Assert.Equal(["box K", "capture B"], log);
        });

    /// <summary>
    /// In a window whose keys no node captures, and while a node captures them, keys allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box with a key handler; no capture was ever made.
    ///
    /// Steps:
    /// - 1,000 iterations of a down and an up of A and of Alt; then capture the keys, and 1,000 iterations again.
    ///
    /// Expected:
    /// - 0 bytes in each; the window keeps no capture object before the first capture; the capture's handler got every key.
    /// </remarks>
    [Fact]
    public void SteadyState_KeysWithAndWithoutACapture_AllocateNothing() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, _) = CaptureScene();
            scene.Tree.AddKeyHandler(box, KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => { });
            void Iteration(int index)
            {
                _ = scene.Key(Key.A);
                _ = scene.Key(Key.A, kind: KeyEventKind.Up);
                _ = scene.Key(Key.LeftAlt, KeyModifiers.Alt);
                _ = scene.Key(Key.LeftAlt, kind: KeyEventKind.Up);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Null(scene.Tree.MainWindow.Focus.KeyCapture);

            int calls = 0;
            Assert.True(new Element(scene.Tree, box).CaptureKeys((in KeyEvent _) => calls++));
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Equal(runs * 4, calls);
        });

    // A window with a focused box at (10, 10) and another focusable one at (110, 10).
    private static (Scene Scene, NodeHandle Box, NodeHandle Other) CaptureScene()
    {
        var scene = new Scene();
        NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
        NodeHandle other = scene.Focusable(scene.Root, 110, 10, 50, 50);
        scene.Start();
        Assert.True(scene.Tree.MainWindow.Focus.Focus(box));
        return (scene, box, other);
    }

    // A client of the text input with no text.
    private sealed class NoTextClient : ITextInputClient
    {
        public int Length => 0;

        public TextSelection Selection => default;

        public (int Start, int End)? Composition => null;

        public bool ReadOnly => false;

        public TextInputKind Kind => default;

        public void Select(TextSelection selection) { }

        public void CopyText(int start, Span<char> into) { }

        public bool BoundsOf(int start, int end, out Rect bounds)
        {
            bounds = default;
            return false;
        }

        public bool PositionAt(Vector2 point, out int position)
        {
            position = 0;
            return false;
        }

        public void Replace(int start, int end, ReadOnlySpan<char> text) { }

        public void Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses) { }

        public void EndComposition() { }
    }
}
