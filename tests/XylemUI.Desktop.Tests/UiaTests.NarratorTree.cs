using System.Windows.Automation;
using TreeWalker = System.Windows.Automation.TreeWalker;

namespace XylemUI.Desktop.Tests;

// The walk of UIA's control view that the tests of samples/Commands, samples/Columns, and samples/Navigation write the words of
// their Narrator checks from (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree
// through UIA).
public sealed partial class UiaTests
{
    // Each element of the control view below the window but the OS's title bar and the texts that hold nothing, indented by its
    // level: "<control type> <name>", then " | Selected:", " Expand:", " Toggle:", " Range:<value>", and " Orientation:" for the
    // patterns and the orientation it has, then " | <aria properties>" for a list item or a tree item that gives some (the COM
    // client reads them by the first element of the name, so the names of such items differ). Beside each line, the localized
    // control type, which the OS words in its own language: for the output only. An item with no name has no such read.
    private static (string[] Lines, string[] Kinds) DescribeTree(AutomationElement root, UiaComClient client)
    {
        var lines = new List<string>();
        var kinds = new List<string>();
        Walk(root, 0);
        return ([.. lines], [.. kinds]);

        void Walk(AutomationElement parent, int depth)
        {
            for (
                AutomationElement? child = TreeWalker.ControlViewWalker.GetFirstChild(parent);
                child is not null;
                child = TreeWalker.ControlViewWalker.GetNextSibling(child)
            )
            {
                ControlType control = child.Current.ControlType;
                if (control == ControlType.TitleBar || (control == ControlType.Text && TreeWalker.ControlViewWalker.GetFirstChild(child) is null))
                {
                    continue;
                }

                string text = $"{new string(' ', depth * 2)}{control.ProgrammaticName["ControlType.".Length..]} {child.Current.Name}";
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

                if (child.Current.Orientation != OrientationType.None)
                {
                    patterns += $" Orientation:{child.Current.Orientation}";
                }

                if (patterns.Length > 0)
                {
                    text += " |" + patterns;
                }

                string aria =
                    (control == ControlType.ListItem || control == ControlType.TreeItem) && child.Current.Name.Length > 0
                        ? client.ReadByName(child.Current.Name, AriaPropertiesId) as string ?? string.Empty
                        : string.Empty;
                if (aria.Length > 0)
                {
                    text += " | " + aria;
                }

                lines.Add(text);
                kinds.Add(child.Current.LocalizedControlType);
                Walk(child, depth + 1);
            }
        }
    }

    // Reads the tree below the window through UIA and writes each line, with its localized control type, to the test's output.
    private static string[] ReadTreeForNarrator(nint hwnd, ITestOutputHelper? output, string heading)
    {
        (string[] read, string[] kinds) = ReadByUia(() =>
        {
            using var client = new UiaComClient(hwnd);
            return DescribeTree(AutomationElement.FromHandle(hwnd), client);
        });
        output?.WriteLine(heading);
        for (int i = 0; i < read.Length; i++)
        {
            output?.WriteLine($"{read[i]}  ({kinds[i]})");
        }

        return read;
    }
}
