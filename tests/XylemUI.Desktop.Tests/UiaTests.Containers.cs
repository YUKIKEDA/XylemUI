using System.Windows.Automation;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using TreeWalker = System.Windows.Automation.TreeWalker;

namespace XylemUI.Desktop.Tests;

// Row B3's containers under the Fluent theme as a real UIA client reads them in Japanese, as Narrator gets them on the owner's
// machine (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree through UIA).
public sealed partial class UiaTests
{
    /// <summary>
    /// UIA reads the Fluent parts of row B3, as samples/Containers puts them, with the design's roles, names, states, and the
    /// Japanese kinds and descriptions Narrator speaks (design §13.1, "入れ物の組", the accessibility table); the theme's frames add
    /// nothing to the tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA containers" on WARP whose locale is Japanese, under the Fluent theme, with the parts of
    ///   samples/Containers: tabs "Home", "Files", and "Settings" with "Home" selected; document tabs "Readme" and "Notes" that can
    ///   be closed, "Readme" selected; a stepper of "Account" (done), "Profile" (selected), "Review" (in error), and "Finish"
    ///   (disabled); a split view of the panes "Left" and "Right"; a closed expander "Advanced options"; an accordion of "General"
    ///   (open) and "Privacy" whose headers are in headings of level 3; a group box whose header is the access text "_Display" and
    ///   whose content is a check box "Wrap lines".
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window, leaving out texts and the OS's title bar, and describe
    ///   each element: its control type, name, localized control type, patterns' states, and full description; write the lines to
    ///   the test's output, for the words of the Narrator check.
    ///
    /// Expected:
    /// - The tabs are a Tab of TabItems, "Home" selected; the document tabs a Tab of TabItems each holding a Button "閉じる"; the
    ///   steps TabItems, "Account" described "完了" and "Review" "エラー"; the splitter a Separator named "Left" with a RangeValue;
    ///   "Advanced options" a Button Collapsed; "General" a Button Expanded and "Privacy" Collapsed, each in a header; the group
    ///   box a Group named "Display" holding the CheckBox.
    /// - No element is named for a chevron.
    /// </remarks>
    [Fact]
    public void Containers_InJapanese_AreReadByUiaAsNarratorGetsThem()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    ContainersTree,
                    new WindowOptions("UIA containers", 760, 900)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;
                string[] read = ReadByUia(() =>
                {
                    using var client = new UiaComClient(hwnd);
                    return DescribeForNarrator(AutomationElement.FromHandle(hwnd), client);
                });
                foreach (string line in read)
                {
                    output?.WriteLine(line);
                }

                Assert.Contains(read, l => l.StartsWith("Tab |", StringComparison.Ordinal));
                Assert.Contains("  TabItem Home | タブ項目 | Selected:True", read);
                Assert.Contains("  TabItem Files | タブ項目 | Selected:False", read);
                Assert.Contains(read, l => l.StartsWith("    Button 閉じる |", StringComparison.Ordinal));
                Assert.Contains(read, l => l.Contains("Account", StringComparison.Ordinal) && l.EndsWith("| 完了", StringComparison.Ordinal));
                Assert.Contains(read, l => l.Contains("Review", StringComparison.Ordinal) && l.EndsWith("| エラー", StringComparison.Ordinal));
                Assert.Contains(read, l =>
                    l.StartsWith("Separator Left |", StringComparison.Ordinal) && l.Contains("Range:", StringComparison.Ordinal)
                );
                Assert.Contains(read, l =>
                    l.Contains("Button Advanced options |", StringComparison.Ordinal) && l.Contains("Expand:Collapsed", StringComparison.Ordinal)
                );
                Assert.Contains(read, l =>
                    l.Contains("Button General |", StringComparison.Ordinal) && l.Contains("Expand:Expanded", StringComparison.Ordinal)
                );
                Assert.Contains(read, l =>
                    l.Contains("Button Privacy |", StringComparison.Ordinal) && l.Contains("Expand:Collapsed", StringComparison.Ordinal)
                );
                Assert.Contains(read, l => l.StartsWith("Group Display |", StringComparison.Ordinal));
                Assert.Contains(read, l => l.StartsWith("  CheckBox Wrap lines |", StringComparison.Ordinal));
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The parts of samples/Containers, as its root makes them, with fewer items.
    private static Element ContainersTree()
    {
        var documents = Signal.Create<IReadOnlyList<string>>(["Readme", "Notes"]);
        return Column(
            Fluent
                .Tabs(
                    Signal.Create<IReadOnlyList<string>>(["Home", "Files", "Settings"]),
                    s => s,
                    Signal.Create("Home"),
                    look => Elements.Text(() => look.Item.Get()),
                    item => Elements.Text(() => "The page " + item.Get())
                )
                .Height(80),
            Fluent
                .DocumentTabs(
                    documents,
                    s => s,
                    Signal.Create("Readme"),
                    look => Elements.Text(() => look.Item.Get()),
                    item => Elements.Text(() => "The document " + item.Get()),
                    new TabStripOptions<string> { IsClosable = static _ => true, CloseRequested = static _ => { } }
                )
                .Height(96),
            Fluent.Stepper(
                Signal.Create<IReadOnlyList<string>>(["Account", "Profile", "Review", "Finish"]),
                s => s,
                Signal.Create("Profile"),
                look => Elements.Text(() => look.Item.Get()),
                item => Elements.Text(() => "The step " + item.Get()),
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
                    IsEnabled = s => s != "Finish",
                }
            ),
            Fluent
                .SplitView(
                    Signal.Create<IReadOnlyList<string>>(["Left", "Right"]),
                    s => s,
                    s => new SplitPane(Signal.Create(1d)) { Name = s, Minimum = 80 },
                    item => Elements.Text(() => "The " + item.Get() + " pane")
                )
                .Height(80),
            Fluent.Expander(Signal.Create(false), Elements.Text("Advanced options"), () => Elements.Text("The advanced options")),
            Fluent.Accordion(
                Signal.Create<IReadOnlyList<string>>(["General", "Privacy"]),
                s => s,
                Signal.Create<string?>("General"),
                s => Elements.Text(s),
                item => Elements.Text(() => "The " + item.Get() + " settings"),
                new AccordionOptions { HeadingLevel = 3 }
            ),
            Fluent.GroupBox(Primitive.AccessText("_Display"), Fluent.Checkbox(Elements.Text("Wrap lines"), Signal.Create(true)))
        );
    }

    // Each element of the control view below the window but the texts and the OS's title bar, indented by its level: "<control
    // type> <name> | <localized control type>", then " | Selected:", " Expand:", " Toggle:", and " Range:<value>" for the patterns
    // it has, then " | <full description>" when a tab item has one (the COM client reads it by the first element of the name).
    private static string[] DescribeForNarrator(AutomationElement root, UiaComClient client)
    {
        var lines = new List<string>();
        Walk(root, 0);
        return [.. lines];

        void Walk(AutomationElement parent, int depth)
        {
            for (
                AutomationElement? child = TreeWalker.ControlViewWalker.GetFirstChild(parent);
                child is not null;
                child = TreeWalker.ControlViewWalker.GetNextSibling(child)
            )
            {
                if (child.Current.ControlType == ControlType.Text || child.Current.ControlType == ControlType.TitleBar)
                {
                    continue;
                }

                string type = child.Current.ControlType.ProgrammaticName["ControlType.".Length..];
                string text = $"{new string(' ', depth * 2)}{type} {child.Current.Name} | {child.Current.LocalizedControlType}";
                string patterns = string.Empty;
                if (child.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? item))
                {
                    patterns += $" Selected:{((SelectionItemPattern)item).Current.IsSelected}";
                }

                if (child.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expand))
                {
                    patterns += $" Expand:{((ExpandCollapsePattern)expand).Current.ExpandCollapseState}";
                }

                if (child.TryGetCurrentPattern(TogglePattern.Pattern, out object? toggle))
                {
                    patterns += $" Toggle:{((TogglePattern)toggle).Current.ToggleState}";
                }

                if (child.TryGetCurrentPattern(RangeValuePattern.Pattern, out object? range))
                {
                    patterns += $" Range:{((RangeValuePattern)range).Current.Value}";
                }

                if (patterns.Length > 0)
                {
                    text += " |" + patterns;
                }

                string description =
                    child.Current.ControlType == ControlType.TabItem
                        ? client.ReadByName(child.Current.Name, FullDescriptionId) as string ?? string.Empty
                        : string.Empty;
                if (description.Length > 0)
                {
                    text += " | " + description;
                }

                lines.Add(text);
                Walk(child, depth + 1);
            }
        }
    }
}
