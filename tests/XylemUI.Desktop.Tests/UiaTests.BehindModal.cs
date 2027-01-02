using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What a modal popup hides from a real UIA client (design §4.4.1, "Behind a modal popup", Issue #1747). BehindModalTests reads the
// same from the accessibility tree.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// UIA does not find what is behind a modal dialog but the window's three buttons, a request made with a node read before the
    /// dialog opened does nothing, and all is there again once the dialog closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA behind modal", drawn without the OS's title bar, whose locale is English: a title bar with the button
    ///   "Search" and the three buttons of the window, the button "Save", and an empty edit; a closed dialog with the button "OK".
    ///
    /// Steps:
    /// - Read the names of the buttons in the window's subtree and the box of "Close"; open the dialog and read them again; hand the
    ///   provider a click on "Save" and SetValue "x" on the edit; close the dialog, read the names, and hand it both again.
    ///
    /// Expected:
    /// - Minimize, Maximize, Close, Search, and Save; then the three and OK, "Close" in the same box; no click and an empty text; then
    ///   the five, one click, and "x".
    /// </remarks>
    [Fact]
    public void BehindAModalDialog_OnlyTheWindowsButtonsAreFound_AndNoRequestArrives() =>
        ui.Invoke(() =>
        {
            var open = Signal.Create(false);
            Signal<string> text = Signal.Create(string.Empty);
            int clicks = 0;
            Element save = default;
            Element field = default;
            using var window = new TestWindow(
                () =>
                    Column(
                        TitleBar(
                            Row(
                                Button("Search", static () => { }),
                                TitleBarButton(WindowControlArea.Minimize, Box().Width(20).Height(20)),
                                TitleBarButton(WindowControlArea.Maximize, Box().Width(20).Height(20)),
                                TitleBarButton(WindowControlArea.Close, Box().Width(20).Height(20))
                            )
                        ),
                        save = Button("Save", () => clicks++),
                        field = TextField(text),
                        Dialog(open, static () => Button("OK", static () => { }))
                    ),
                new WindowOptions("UIA behind modal", 400, 300)
                {
                    TitleBar = TitleBarKind.Custom,
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            RunAccessibilityStage(window);
            (string Names, System.Windows.Rect Close) before = ReadButtons(hwnd);
            Win32Accessibility provider = window.Window.Accessibility!;
            AccessibilityNodeId saveId = window.Tree.MainWindow.Accessibility.Find(save.Node)!.Id;
            AccessibilityNodeId fieldId = window.Tree.MainWindow.Accessibility.Find(field.Node)!.Id;
            void Request()
            {
                var click = new AccessKit.ActionRequest { Action = AccessKit.ActionClick, TargetNode = saveId.Value };
                provider.Perform(&click);
                SetValue(provider, fieldId);
            }

            open.Set(true);
            RunAccessibilityStage(window);
            (string Names, System.Windows.Rect Close) during = ReadButtons(hwnd);
            Request();
            (int Clicks, string Text) refused = (clicks, text.Peek());
            open.Set(false);
            RunAccessibilityStage(window);
            (string Names, System.Windows.Rect Close) after = ReadButtons(hwnd);
            Request();

            Assert.Equal("Close,Maximize,Minimize,Save,Search", before.Names);
            Assert.Equal(("Close,Maximize,Minimize,OK", before.Close), during);
            Assert.Equal((0, string.Empty), refused);
            Assert.Equal(before, after);
            Assert.Equal((1, "x"), (clicks, text.Peek()));
        });

    /// <summary>
    /// A toast shown while a modal dialog is open raises LiveRegionChanged then, and neither its text nor a live text of the window
    /// raises it again when the dialog closes; UIA finds the toast's action only then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA toast behind modal" whose locale is English, with the live text "Saved", a second live text that is
    ///   empty, a toast host, and an open dialog with the button "OK"; a UIA client on a thread of its own that listens for
    ///   LiveRegionChanged in the window's subtree and notes the names.
    ///
    /// Steps:
    /// - Show the toast "Removed" with the action "Undo" while the client listens for its event; read the names of the buttons. While
    ///   the client listens for the event of "Done", close the dialog and write "Done" to the second text. Read the buttons again.
    ///
    /// Expected:
    /// - The client got "Removed"; OK alone; "Removed" and "Saved" are not among the names it got as the dialog closed, which are
    ///   recorded in the test's output; Undo and Close.
    /// </remarks>
    [Fact]
    public void ToastBehindAModalDialog_IsToldOnce_AndItsActionComesBack()
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            // A toast posts to the UI thread's context when it leaves; the fixture's thread may have none.
            SynchronizationContext? before = SynchronizationContext.Current;
            if (before is null)
            {
                SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
            }

            try
            {
                var open = Signal.Create(true);
                Signal<string> last = Signal.Create(string.Empty);
                ToastHost? host = null;
                using var window = new TestWindow(
                    () =>
                    {
                        host = Toasts.Use();
                        return Column(
                            Elements.Text("Saved").Accessible(new AccessibilityInfo { Role = SemanticsRole.Status }),
                            Elements.Text(last.Get).Accessible(new AccessibilityInfo { Role = SemanticsRole.Status }),
                            Dialog(open, static () => Button("OK", static () => { }))
                        );
                    },
                    new WindowOptions("UIA toast behind modal", 400, 300)
                    {
                        SupportedLocales = [CldrLocales.En],
                        ResolveLocale = static (_, supported) => supported[0],
                    },
                    useWarp: true
                );
                HWND hwnd = window.Window.Hwnd;
                RunAccessibilityStage(window);
                _ = ReadButtons(hwnd);

                string[] shown = LiveNamesUntil(hwnd, "Removed", () =>
                {
                    _ = host!.Show(new ToastRequest("Removed") { Action = new ToastAction("Undo", static () => { }) });
                    RunAccessibilityStage(window);
                });
                string during = ReadButtons(hwnd).Names;
                string[] closed = LiveNamesUntil(hwnd, "Done", () =>
                {
                    open.Set(false);
                    RunAccessibilityStage(window);
                    last.Set("Done");
                    RunAccessibilityStage(window);
                });
                string after = ReadButtons(hwnd).Names;
                output?.WriteLine($"Shown: {string.Join(", ", shown)}; closed: {string.Join(", ", closed)}.");

                Assert.Contains("Removed", shown);
                Assert.Equal("OK", during);
                Assert.Contains("Done", closed);
                Assert.DoesNotContain("Removed", closed);
                Assert.DoesNotContain("Saved", closed);
                Assert.Equal("Close,Undo", after);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(before);
            }
        });
    }

    // The names of the buttons in the window's subtree, sorted, and the box of "Close" (empty for none). A hidden window's elements
    // are read from the provider's fragment alone: the OS gives it no title bar of its own there.
    private static (string Names, System.Windows.Rect Close) ReadButtons(HWND hwnd) =>
        ReadByUia(() =>
        {
            AutomationElementCollection found = AutomationElement
                .FromHandle((nint)hwnd)
                .FindAll(
                    TreeScope.Descendants,
                    new AndCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                        new PropertyCondition(AutomationElement.FrameworkIdProperty, "XylemUI")
                    )
                );
            var names = new List<string>();
            System.Windows.Rect close = System.Windows.Rect.Empty;
            foreach (AutomationElement button in found)
            {
                names.Add(button.Current.Name);
                if (names[^1] == "Close")
                {
                    close = button.Current.BoundingRectangle;
                }
            }

            names.Sort(StringComparer.Ordinal);
            return (string.Join(",", names), close);
        });

    // The names of the nodes that raised LiveRegionChanged, in order, up to the first with the name awaited.
    private static string[] LiveNamesUntil(HWND hwnd, string last, Action change)
    {
        object? got = ListenByUia(
            done =>
            {
                var names = new List<string>();
                var handler = new AutomationEventHandler(
                    (sender, _) =>
                    {
                        string name = ((AutomationElement)sender).Current.Name;
                        lock (names)
                        {
                            names.Add(name);
                        }

                        if (name == last)
                        {
                            done.Set();
                        }
                    }
                );
                Automation.AddAutomationEventHandler(
                    AutomationElementIdentifiers.LiveRegionChangedEvent,
                    AutomationElement.FromHandle((nint)hwnd),
                    TreeScope.Subtree,
                    handler
                );
                return (handler, () =>
                {
                    lock (names)
                    {
                        return names.ToArray();
                    }
                });
            },
            change
        );
        return (string[])got!;
    }
}
