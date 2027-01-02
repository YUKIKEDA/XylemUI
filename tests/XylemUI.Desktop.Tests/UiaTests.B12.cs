using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The date picker's rolling columns as a real UIA client sees them (row B12, Issue #1934).
public sealed partial class UiaTests
{
    /// <summary>
    /// A date picker that opens tells UIA of the focus on the year chosen and of the rows chosen, and of no other row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA date picker" in Japanese, which has the keyboard focus, with a date picker of 2000-01-05 and the text
    ///   "Start"; a UIA client that notes the events of the test's process: the focus, the selection's, the structure's, and the
    ///   changes of the name, the selection, the box, and being off the screen.
    ///
    /// Steps:
    /// - Open the picker, run five frames, and change "Start" to "End" in one more; wait for the notes below. The frames are the
    ///   window's own, through the loop's scheduler: they make a column's rows, and the row it names, before the accessibility stage.
    ///
    /// Expected:
    /// - The focus on 2000年; the selection of 2000年, 1月, and 5日; the text's name; nothing else: not the focus on the column before
    ///   its row, and nothing of another row. The message has all the notes.
    /// </remarks>
    [Fact]
    public void DatePickerOpened_TellsOfNoYearButTheChosen() =>
        ui.Invoke(() =>
        {
            Element picker = default;
            Signal<string> text = Signal.Create("Start");
            using var window = new TestWindow(
                () => Column(picker = DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 5))), Elements.Text(text.Get)),
                new WindowOptions("UIA date picker", 600, 600)
                {
                    SupportedLocales = [CldrLocales.Ja],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            Assert.True(window.Tree.MainWindow.Focus.Focus(picker.Node));
            RunAccessibilityStage(window);
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            _ = SendMessageW(hwnd, WM.WM_SETFOCUS, 0, 0);

            string[] expected =
            [
                "AutomationElementIdentifiers.NameProperty Start to End: End",
                "SelectionItemPatternIdentifiers.ElementSelectedEvent: 1月",
                "SelectionItemPatternIdentifiers.ElementSelectedEvent: 2000年",
                "SelectionItemPatternIdentifiers.ElementSelectedEvent: 5日",
                "SelectionItemPatternIdentifiers.IsSelectedProperty False to True: 1月",
                "SelectionItemPatternIdentifiers.IsSelectedProperty False to True: 2000年",
                "SelectionItemPatternIdentifiers.IsSelectedProperty False to True: 5日",
                "focus: 2000年",
            ];
            var notes = new List<string>();
            _ = ListenByUia(
                done =>
                {
                    AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                    void Note(object sender, string what)
                    {
                        // The changes of the focus come from the whole desktop.
                        string name;
                        try
                        {
                            AutomationElement.AutomationElementInformation element = ((AutomationElement)sender).Current;
                            if (element.ProcessId != Environment.ProcessId)
                            {
                                return;
                            }

                            name = element.Name;
                        }
                        catch (ElementNotAvailableException)
                        {
                            if (what == "focus")
                            {
                                return;
                            }

                            name = "(gone)";
                        }

                        lock (notes)
                        {
                            notes.Add($"{what}: {name}");

                            // The kinds of events come on threads of their own, in no order between them.
                            if (!expected.Except(notes).Any())
                            {
                                done.Set();
                            }
                        }
                    }

                    var focus = new AutomationFocusChangedEventHandler((s, _) => Note(s, "focus"));
                    Automation.AddAutomationFocusChangedEventHandler(focus);
                    foreach (
                        AutomationEvent what in new[]
                        {
                            SelectionItemPattern.ElementSelectedEvent,
                            SelectionItemPattern.ElementAddedToSelectionEvent,
                            SelectionItemPattern.ElementRemovedFromSelectionEvent,
                            SelectionPattern.InvalidatedEvent,
                        }
                    )
                    {
                        Automation.AddAutomationEventHandler(what, root, TreeScope.Subtree, (s, e) => Note(s, e.EventId.ProgrammaticName));
                    }

                    Automation.AddStructureChangedEventHandler(root, TreeScope.Subtree, (s, e) => Note(s, $"structure {e.StructureChangeType}"));
                    Automation.AddAutomationPropertyChangedEventHandler(
                        root,
                        TreeScope.Subtree,
                        (s, e) => Note(s, $"{e.Property.ProgrammaticName} {e.OldValue} to {e.NewValue}"),
                        AutomationElement.NameProperty,
                        AutomationElement.BoundingRectangleProperty,
                        AutomationElement.IsOffscreenProperty,
                        SelectionItemPattern.IsSelectedProperty
                    );
                    return (focus, () => null);
                },
                () =>
                {
                    window.Tree.MainWindow.Accessibility.SetExpanded(window.Tree.MainWindow.Accessibility.Find(picker.Node)!, open: true);
                    int ran = 0;
                    void Frame()
                    {
                        window.Frames.RunFrame();
                        ran++;
                        if (ran == 5)
                        {
                            text.Set("End");
                        }

                        if (ran < 6)
                        {
                            window.Scheduler.RequestFrame(Frame);
                        }
                    }

                    window.Scheduler.RequestFrame(Frame);
                }
            );
            _ = SendMessageW(hwnd, WM.WM_KILLFOCUS, 0, 0);

            string[] seen;
            lock (notes)
            {
                seen = [.. notes.Distinct().Order(StringComparer.Ordinal)];
            }

            Assert.True(expected.SequenceEqual(seen), string.Join('\n', seen));
        });
}
