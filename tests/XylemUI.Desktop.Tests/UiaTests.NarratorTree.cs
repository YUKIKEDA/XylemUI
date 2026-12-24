using System.Windows.Automation;
using TreeWalker = System.Windows.Automation.TreeWalker;

namespace XylemUI.Desktop.Tests;

// The walk of UIA's control view that the tests of samples/Commands, samples/Columns, samples/Navigation, and samples/TabOverview
// write the words of their Narrator checks from (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree
// through UIA).
public sealed partial class UiaTests
{
    // Each element of the control view below the window but the OS's title bar and the texts that hold nothing, indented by its
    // level: "<control type> <name>", then " | Selected:", " Expand:", " Toggle:", " Range:<value>", and " Orientation:" for the
    // patterns and the orientation it has, then, for a list item or a tree item, " | Level:<n>" with UIA's Level and the aria
    // properties it gives but "level" (AccessKit's adapter writes AccessKit's level, counted from 0, there, one less than UIA's
    // Level: design §4.4.1, "見出し", row AX2). The COM client reads both by the first element of the name, so the names of such
    // items differ, and an item with no name has no such read. Beside each line, the localized control type, which the OS words
    // in its own language: for the output only.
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

                if ((control == ControlType.ListItem || control == ControlType.TreeItem) && child.Current.Name.Length > 0)
                {
                    string aria = client.ReadByName(child.Current.Name, AriaPropertiesId) as string ?? string.Empty;
                    string[] kept =
                    [
                        .. aria.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith("level=", StringComparison.Ordinal)),
                    ];
                    text += $" | Level:{client.ReadByName(child.Current.Name, LevelId)}";
                    if (kept.Length > 0)
                    {
                        text += " | " + string.Join(';', kept);
                    }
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
