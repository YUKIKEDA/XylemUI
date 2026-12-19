using System.Windows.Automation;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B3's tab items write for Windows (design §13.1, "The container group", the accessibility table), as a real UIA client
// reads them: the selection of every tab, and the names of the Fluent document tabs and steps.
public sealed partial class UiaTests
{
    // The tabs of Tabs_EveryTab_IsReadByUiaWithItsSelection.
    private static readonly string[] TabNames = ["One", "Two", "Three"];

    /// <summary>
    /// UIA reads every tab of a strip with SelectionItem, the tabs not selected as not selected, as WinUI's tab view item gives it
    /// (TabViewItemAutomationPeer.cpp lines 20 to 28), so that Narrator says whether a tab is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA tab items" with tabs "One", "Two", and "Three", "Two" selected, each label a text.
    ///
    /// Steps:
    /// - On the client's thread, find each tab item by its name and read its SelectionItem's IsSelected.
    ///
    /// Expected:
    /// - Each has SelectionItem: false, true, false.
    /// </remarks>
    [Fact]
    public void Tabs_EveryTab_IsReadByUiaWithItsSelection() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Primitive
                        .Tabs(
                            Signal.Create<IReadOnlyList<string>>(TabNames),
                            s => s,
                            Signal.Create("Two"),
                            look => Elements.Text(() => look.Item.Get()),
                            _ => Box()
                        )
                        .Height(100),
                new WindowOptions("UIA tab items", 300, 200),
                useWarp: true
            );
            nint hwnd = (nint)window.Window.Hwnd;

            bool?[] read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                return TabNames
                    .Select(name =>
                    {
                        AutomationElement item = root.FindFirst(
                            TreeScope.Descendants,
                            new AndCondition(
                                new PropertyCondition(AutomationElement.NameProperty, name),
                                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)
                            )
                        );
                        return item is not null && item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? pattern)
                            ? ((SelectionItemPattern)pattern).Current.IsSelected
                            : (bool?)null;
                    })
                    .ToArray();
            });

            Assert.Equal([false, true, false], read);
        });

    /// <summary>
    /// UIA reads the Fluent document tabs by their labels with no pane around their labels, and the Fluent steps by their labels
    /// in every state, with no number (design §13.1, "The container group": the label makes the step's name).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA Fluent tab items" on WARP under the Fluent theme, with document tabs "Readme" and "Notes" that can
    ///   be closed, "Readme" selected, and a stepper of "Account" (done), "Profile" (selected), "Review" (in error), and "Finish",
    ///   not in order; each label a text of the item.
    ///
    /// Steps:
    /// - On the client's thread, read the names of the tab items in the order of the tree, and count the panes below the first tab
    ///   item.
    ///
    /// Expected:
    /// - "Readme", "Notes", "Account", "Profile", "Review", "Finish"; no pane below the first tab item.
    /// </remarks>
    [Fact]
    public void FluentTabItems_AreReadByUiaByTheirLabels() =>
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    () =>
                        Column(
                            Fluent
                                .DocumentTabs(
                                    Signal.Create<IReadOnlyList<string>>(["Readme", "Notes"]),
                                    s => s,
                                    Signal.Create("Readme"),
                                    look => Elements.Text(() => look.Item.Get()),
                                    _ => Box(),
                                    new TabStripOptions<string> { IsClosable = static _ => true, CloseRequested = static _ => { } }
                                )
                                .Height(96),
                            Fluent.Stepper(
                                Signal.Create<IReadOnlyList<string>>(["Account", "Profile", "Review", "Finish"]),
                                s => s,
                                Signal.Create("Profile"),
                                look => Elements.Text(() => look.Item.Get()),
                                _ => Box(),
                                new StepperOptions<string>
                                {
                                    IsLinear = false,
                                    State = s =>
                                        s switch
                                        {
                                            "Account" => StepState.Completed,
                                            "Review" => StepState.Error,
                                            _ => StepState.None,
                                        },
                                }
                            )
                        ),
                    new WindowOptions("UIA Fluent tab items", 600, 400),
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;

                (string[] names, int panes) = ReadByUia(() =>
                {
                    AutomationElement root = AutomationElement.FromHandle(hwnd);
                    AutomationElementCollection items = root.FindAll(
                        TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)
                    );
                    string[] names = items.Cast<AutomationElement>().Select(item => item.Current.Name).ToArray();
                    int panes = items[0]
                        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Pane))
                        .Count;
                    return (names, panes);
                });

                Assert.Equal(["Readme", "Notes", "Account", "Profile", "Review", "Finish"], names);
                Assert.Equal(0, panes);
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
}
