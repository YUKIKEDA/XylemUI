using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row B10's scroll bars on the column view as a real UIA client reads them in Japanese, as Narrator gets them on the owner's machine
// (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree through UIA).
public sealed partial class UiaTests
{
    private static readonly Dictionary<string, string[]> ColumnFolders = new()
    {
        ["Documents"] = ["Work", "Home", "Letters"],
        ["Work"] = ["Reports", "Slides", "Notes"],
        ["Reports"] = ["2025", "2026"],
        ["2026"] = ["January", "February", "March"],
        ["Music"] = ["Albums", "Playlists"],
        ["Pictures"] = ["Holidays", "Family"],
    };

    /// <summary>
    /// UIA reads the column view of samples/Columns as a tree whose roots are its first column's items and whose items hold the items
    /// of the column the item opens, with the horizontal scroll bar, over the box that scrolls across, as the tree's last child,
    /// after the roots, named in the app's Japanese words (design §13.1, "棒を付ける部品" and "列をまたぐ a11y の入れ子"; PR #1407's
    /// Narrator check).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA columns" of 640 × 420 on WARP whose locale is Japanese, under the Fluent theme, with the view of
    ///   samples/Columns, 560 × 280: the roots "Documents", "Music", and "Pictures", the path Documents, Work, Reports, 2026, so five
    ///   columns of 200 scrolled to show the last, and Fluent's bars that always show. No column overflows down, so no vertical bar
    ///   is in the accessibility tree.
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window and describe each element (control type, name, patterns'
    ///   states, orientation); write the lines with each element's localized control type to the test's output. The localized
    ///   control types are the OS's words in its own language, so they are written and not checked.
    ///
    /// Expected:
    /// - A Tree's children are the TreeItems "Documents" (UIA Level 1, Selected and Expanded), "Music", and "Pictures" (Level 1,
    ///   collapsed), then, last, the ScrollBar "水平" (the app's Japanese word for a horizontal bar) with the orientation Horizontal.
    /// - Each item of the path holds the items of the column it opens: "Documents" holds "Work" (Level 2), "Home", and "Letters";
    ///   "Work" holds "Reports" (Level 3); "Reports" holds "2025" and "2026" (Level 4); "2026" holds "January", "February", and
    ///   "March" (leaves, Level 5). "Work", "Reports", and "2026" are Selected and Expanded; the items off the path hold none.
    /// </remarks>
    [Fact]
    public void Columns_InJapanese_AreReadByUiaAsNarratorGetsThem()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    ColumnsTree,
                    new WindowOptions("UIA columns", 640, 420)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                string[] read = ReadTreeForNarrator((nint)window.Window.Hwnd, output, "The column view:");

                int Depth(int index) => read[index].Length - read[index].TrimStart().Length;
                string[] ChildrenOf(int parent) =>
                    [
                        .. Enumerable
                            .Range(parent + 1, read.Length - parent - 1)
                            .TakeWhile(i => Depth(i) > Depth(parent))
                            .Where(i => Depth(i) == Depth(parent) + 2)
                            .Select(i => read[i].TrimStart()),
                    ];
                int Under(int parent, string line) =>
                    Enumerable
                        .Range(parent + 1, read.Length - parent - 1)
                        .TakeWhile(i => Depth(i) > Depth(parent))
                        .Single(i => Depth(i) == Depth(parent) + 2 && read[i].TrimStart() == line);

                int tree = Array.FindIndex(read, l => l.TrimStart().StartsWith("Tree ", StringComparison.Ordinal));
                Assert.True(tree >= 0);
                string[] roots = ChildrenOf(tree);
                Assert.Equal(4, roots.Length);
                Assert.Equal("TreeItem Documents | Selected:True Expand:Expanded | Level:1", roots[0]);
                Assert.Equal("TreeItem Music | Selected:False Expand:Collapsed | Level:1", roots[1]);
                Assert.Equal("TreeItem Pictures | Selected:False Expand:Collapsed | Level:1", roots[2]);
                Assert.StartsWith("ScrollBar 水平 | Range:", roots[3], StringComparison.Ordinal);
                Assert.EndsWith(" Orientation:Horizontal", roots[3], StringComparison.Ordinal);

                int documents = Under(tree, roots[0]);
                Assert.Equal(
                    [
                        "TreeItem Work | Selected:True Expand:Expanded | Level:2",
                        "TreeItem Home | Selected:False Expand:LeafNode | Level:2",
                        "TreeItem Letters | Selected:False Expand:LeafNode | Level:2",
                    ],
                    ChildrenOf(documents)
                );
                int work = Under(documents, "TreeItem Work | Selected:True Expand:Expanded | Level:2");
                Assert.Equal(
                    [
                        "TreeItem Reports | Selected:True Expand:Expanded | Level:3",
                        "TreeItem Slides | Selected:False Expand:LeafNode | Level:3",
                        "TreeItem Notes | Selected:False Expand:LeafNode | Level:3",
                    ],
                    ChildrenOf(work)
                );
                int reports = Under(work, "TreeItem Reports | Selected:True Expand:Expanded | Level:3");
                Assert.Equal(
                    ["TreeItem 2025 | Selected:False Expand:LeafNode | Level:4", "TreeItem 2026 | Selected:True Expand:Expanded | Level:4"],
                    ChildrenOf(reports)
                );
                int year = Under(reports, "TreeItem 2026 | Selected:True Expand:Expanded | Level:4");
                Assert.Equal(
                    [
                        "TreeItem January | Selected:False Expand:LeafNode | Level:5",
                        "TreeItem February | Selected:False Expand:LeafNode | Level:5",
                        "TreeItem March | Selected:False Expand:LeafNode | Level:5",
                    ],
                    ChildrenOf(year)
                );
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The column view of samples/Columns, as its root makes it. Keep it the same as ColumnsApp.Tree and ColumnsApp.Folders in
    // samples/Columns/ColumnsApp.cs: the sample is not called, since loading its assembly would run its module initializer, which
    // sets the windows' root wrapper once in a process.
    private static Element ColumnsTree() =>
        Primitive
            .ColumnView(
                Signal.Create<IReadOnlyList<string>>(["Documents", "Music", "Pictures"]),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(ColumnFolders.TryGetValue(s, out string[]? kids) ? kids : []),
                ColumnFolders.ContainsKey,
                Signal.Create<IReadOnlyList<string>>(["Documents", "Work", "Reports", "2026"]),
                s => s,
                look => Box(Elements.Text(() => look.Item.Get())).Height(28).Padding(8, 4),
                new ColumnViewOptions<string> { ColumnWidth = 200, ScrollBars = Fluent.ScrollBarOptions(ScrollBarVisibility.Always) }
            )
            .Width(560)
            .Height(280);
}
