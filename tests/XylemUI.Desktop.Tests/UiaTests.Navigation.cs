using System.Windows.Automation;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row B5's navigation view as a real UIA client reads it in Japanese, as Narrator gets it on the owner's machine
// (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree through UIA).
public sealed partial class UiaTests
{
    /// <summary>
    /// UIA reads the navigation view of samples/Navigation with the design's roles and states, the pane's Japanese name, and the
    /// selected item as the current page (design §13.1, "ナビゲーションの組", "NavigationView", the accessibility table; PR #1394's
    /// Narrator check).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA navigation" of 1,100 × 560 on WARP whose locale is Japanese, under the Fluent theme, with the view of
    ///   samples/Navigation in its left form: "Home" (selected), "Documents" with the children "Recent" and "Shared" (closed), a
    ///   heading "Media" over "Music" and "Videos", and "Settings" at the pane's foot.
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window and describe each element (control type, name, patterns'
    ///   states, and a list item's UIA Level and aria properties); write the lines with each element's localized control type to
    ///   the test's output. The localized control types are the OS's words in its own language, so they are written and not
    ///   checked. Find the element named "Media" and read its control type.
    ///
    /// Expected:
    /// - The pane is a Group "ナビゲーション メニュー" (the role Navigation, whose localized control type the output shows), and its
    ///   toggle a Button of the same name, Expanded; the ListItem "Home" is selected and gives "current=page",
    ///   "Documents" is Collapsed and gives no current item, "Music" gives none either and is not selected (it keeps SelectionItem); "Settings" is a ListItem. UIA reads each
    ///   of the four at Level 1, as WinUI gives an item at the top (NavigationViewItemAutomationPeer.cpp, GetLevelCore). The
    ///   ListItems are "Home", "Documents", "Music", "Videos", and "Settings", in that order, and "Settings", the pane's foot, is
    ///   the last element read; "Media", the heading, is no ListItem but a Text (UIA's control type of a heading).
    /// </remarks>
    [Fact]
    public void Navigation_InJapanese_IsReadByUiaAsNarratorGetsIt()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    NavigationTree,
                    new WindowOptions("UIA navigation", 1100, 560)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;
                string[] read = ReadTreeForNarrator(hwnd, output, "The navigation view:");
                string media = ReadByUia(() =>
                    AutomationElement
                        .FromHandle(hwnd)
                        .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Media"))
                        ?.Current.ControlType.ProgrammaticName
                    ?? "(none)"
                );
                output?.WriteLine($"Media: {media}");

                string Line(string start) =>
                    Array.Find(read, l => l.TrimStart().StartsWith(start, StringComparison.Ordinal))?.TrimStart() ?? $"(no {start})";
                Assert.Equal("Group ナビゲーション メニュー", Line("Group ナビゲーション"));
                Assert.Equal("Button ナビゲーション メニュー | Expand:Expanded", Line("Button ナビゲーション"));
                Assert.Contains("current=page", Line("ListItem Home"), StringComparison.Ordinal);
                Assert.Contains("Selected:True", Line("ListItem Home"), StringComparison.Ordinal);

                // An item of the role ListItem that can be selected keeps SelectionItem while it is not (design §4.4.1, "The state
                // that can be selected").
                Assert.Contains("Selected:False", Line("ListItem Music"), StringComparison.Ordinal);
                Assert.All(["Home", "Documents", "Music", "Settings"], name =>
                    Assert.Contains(" | Level:1", Line("ListItem " + name), StringComparison.Ordinal)
                );
                Assert.Contains("Expand:Collapsed", Line("ListItem Documents"), StringComparison.Ordinal);
                Assert.DoesNotContain("current", Line("ListItem Documents"), StringComparison.Ordinal);
                Assert.DoesNotContain("current", Line("ListItem Music"), StringComparison.Ordinal);
                string[] items = [.. read.Select(l => l.TrimStart()).Where(l => l.StartsWith("ListItem ", StringComparison.Ordinal))];
                Assert.Equal(
                    ["Home", "Documents", "Music", "Videos", "Settings"],
                    items.Select(l => l["ListItem ".Length..l.IndexOf(" |", StringComparison.Ordinal)])
                );
                Assert.StartsWith("ListItem Settings", read[^1].TrimStart(), StringComparison.Ordinal);
                Assert.Equal("ControlType.Text", media);
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The navigation view of samples/Navigation, as its root makes it. Keep it the same as NavigationApp.View in
    // samples/Navigation/NavigationApp.cs: the sample is not called, since loading its assembly would run its module initializer,
    // which sets the windows' root wrapper once in a process.
    private static Element NavigationTree() =>
        Fluent
            .NavigationView(
                Signal.Create<IReadOnlyList<string>>(["Home", "Documents", "Media", "Music", "Videos"]),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(s == "Documents" ? ["Recent", "Shared"] : []),
                s => s == "Documents",
                Signal.Create<string?>("Home"),
                look => Elements.Text(() => look.Item.Get()),
                item => Elements.Text(() => "The page " + item.Get()).Padding(24),
                static s =>
                    s switch
                    {
                        "Home" => new NavigationIcons(FluentIcons.Home20Regular, FluentIcons.Home20Filled),
                        "Documents" => new NavigationIcons(FluentIcons.Folder20Regular, FluentIcons.Folder20Filled),
                        "Music" => new NavigationIcons(FluentIcons.MusicNote220Regular, FluentIcons.MusicNote220Filled),
                        "Videos" => new NavigationIcons(FluentIcons.Video20Regular, FluentIcons.Video20Filled),
                        "Settings" => new NavigationIcons(FluentIcons.Settings20Regular, FluentIcons.Settings20Filled),
                        _ => null,
                    },
                new NavigationViewOptions<string, string>
                {
                    KindOf = static s => s == "Media" ? NavigationItemKind.Header : NavigationItemKind.Item,
                    FooterItems = Signal.Create<IReadOnlyList<string>>(["Settings"]),
                }
            )
            .Height(480);
}
