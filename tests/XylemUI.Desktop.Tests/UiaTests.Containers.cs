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
    /// Japanese kinds and descriptions Narrator speaks (design §13.1, "入れ物の組", the accessibility table); the theme's chevrons and
    /// frames add nothing to the tree.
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
    /// - On the client's thread, walk UIA's control view below the window, leaving out the OS's title bar and the texts that hold
    ///   no other element, and describe each element: its control type, name, localized control type, patterns' states, and full
    ///   description; write the lines to the test's output, for the words of the Narrator check.
    ///
    /// Expected:
    /// - The tabs are a Tab of TabItems, "Home" selected; the document tabs hold two Buttons "閉じる"; the steps are TabItems,
    ///   "Account" described "完了" and "Review" "エラー"; the splitter is a Separator named "Right", the pane it acts on, with a
    ///   RangeValue.
    /// - "Advanced options" is a Button Collapsed; "General" a Button Expanded and "Privacy" Collapsed, each the only element of a
    ///   heading, a Text "見出し" (the level UIA gives is row AX2's); none of the three holds an element, so the theme's chevrons and
    ///   frames add nothing to the tree.
    /// - The group box is a Group named "Display" whose first element is the CheckBox "Wrap lines", on.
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

                // A line by what it says, whatever its depth; its depth; and whether the next line is below it.
                int At(string line) => Array.FindIndex(read, l => l.TrimStart() == line);
                int Depth(int index) => read[index].Length - read[index].TrimStart().Length;
                bool HasChildren(int index) => index + 1 < read.Length && Depth(index + 1) > Depth(index);

                int home = At("TabItem Home | タブ項目 | Selected:True");
                Assert.True(home > 0);
                Assert.StartsWith("Tab  | タブ", read[home - 1].TrimStart(), StringComparison.Ordinal);
                Assert.True(At("TabItem Files | タブ項目") > home);
                Assert.Equal(2, read.Count(l => l.TrimStart() == "Button 閉じる | ボタン"));
                Assert.True(At("TabItem Account | タブ項目 | 完了") > 0);
                Assert.True(At("TabItem Review | タブ項目 | エラー") > 0);
                Assert.Contains(read, l => l.TrimStart().StartsWith("Separator Right | 区切り | Range:", StringComparison.Ordinal));
                int advanced = At("Button Advanced options | ボタン | Expand:Collapsed");
                int general = At("Button General | ボタン | Expand:Expanded");
                int privacy = At("Button Privacy | ボタン | Expand:Collapsed");
                Assert.All([advanced, general, privacy], index => Assert.False(index < 0 || HasChildren(index), read[Math.Max(index, 0)]));
                Assert.All([general, privacy], index => Assert.Equal("Text  | 見出し", read[index - 1].TrimStart()));
                int group = At("Group Display | グループ");
                Assert.True(group > 0);
                Assert.Equal("CheckBox Wrap lines | チェック ボックス | Toggle:On", read[group + 1].TrimStart());
                Assert.Equal(Depth(group) + 2, Depth(group + 1));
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

    // Each element of the control view below the window but the OS's title bar and the texts that hold nothing, indented by its
    // level: "<control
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
                // A text is left out unless it holds other elements, as a heading holds its header.
                if (
                    child.Current.ControlType == ControlType.TitleBar
                    || (child.Current.ControlType == ControlType.Text && TreeWalker.ControlViewWalker.GetFirstChild(child) is null)
                )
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
