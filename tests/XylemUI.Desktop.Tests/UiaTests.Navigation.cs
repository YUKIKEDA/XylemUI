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
    ///   states, and a list item's aria properties); write the lines with each element's localized control type to the test's
    ///   output. The localized control types are the OS's words in its own language, so they are written and not checked.
    ///
    /// Expected:
    /// - The pane is a Group "ナビゲーション メニュー" (the role Navigation, whose localized control type the output shows), and its
    ///   toggle a Button of the same name, Expanded; the ListItem "Home" is selected and gives "current=page",
    ///   "Documents" is Collapsed and gives no current item, "Music" gives none either; "Settings" is a ListItem.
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
                string[] read = ReadTreeForNarrator((nint)window.Window.Hwnd, output, "The navigation view:");

                string Line(string start) =>
                    Array.Find(read, l => l.TrimStart().StartsWith(start, StringComparison.Ordinal))?.TrimStart() ?? $"(no {start})";
                Assert.Equal("Group ナビゲーション メニュー", Line("Group ナビゲーション"));
                Assert.Equal("Button ナビゲーション メニュー | Expand:Expanded", Line("Button ナビゲーション"));
                Assert.Contains("current=page", Line("ListItem Home"), StringComparison.Ordinal);
                Assert.Contains("Selected:True", Line("ListItem Home"), StringComparison.Ordinal);
                Assert.Contains("Expand:Collapsed", Line("ListItem Documents"), StringComparison.Ordinal);
                Assert.DoesNotContain("current", Line("ListItem Documents"), StringComparison.Ordinal);
                Assert.DoesNotContain("current", Line("ListItem Music"), StringComparison.Ordinal);
                Assert.StartsWith("ListItem Settings", Line("ListItem Settings"), StringComparison.Ordinal);
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The navigation view of samples/Navigation, as its root makes it.
    private static Element NavigationTree() =>
        Primitive
            .NavigationView(
                Signal.Create<IReadOnlyList<string>>(["Home", "Documents", "Media", "Music", "Videos"]),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(s == "Documents" ? ["Recent", "Shared"] : []),
                s => s == "Documents",
                Signal.Create<string?>("Home"),
                look =>
                    look.Kind == NavigationItemKind.Header
                        ? Box(Elements.Text(() => look.Item.Get())).Padding(12, 8)
                        : Box(Elements.Text(() => look.Item.Get())).Height(36).Padding(16 * look.Level, 8, 12, 8),
                item => Elements.Text(() => "The page " + item.Get()).Padding(24),
                new NavigationViewOptions<string, string>
                {
                    KindOf = static s => s == "Media" ? NavigationItemKind.Header : NavigationItemKind.Item,
                    FooterItems = Signal.Create<IReadOnlyList<string>>(["Settings"]),
                    PaneToggleIcon = static () => Box(Primitive.Icon(FluentIcons.Navigation20Regular, 20)).Width(48).Height(40),
                }
            )
            .Height(480);
}
