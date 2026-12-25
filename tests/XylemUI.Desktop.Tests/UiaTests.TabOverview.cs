using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row B5's tab overview under the Fluent theme as a real UIA client reads it in Japanese (docs/conventions.md: the words of the
// speech test come from a test that reads the sample's tree through UIA).
public sealed partial class UiaTests
{
    /// <summary>
    /// UIA reads the open overview of samples/TabOverview with the design's roles, names, and states, and nothing of the page under
    /// it (design §13.1, "ナビゲーションの組", the accessibility table).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA tab overview" of 900 × 600 on WARP whose locale is Japanese, under the Fluent theme, with the overview
    ///   of samples/TabOverview, open: the tabs "Home" (selected, not closable), "Report", and "Notes".
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window and describe each element; write the lines to the test's
    ///   output.
    ///
    /// Expected:
    /// - An Edit "タブを検索"; a List of the ListItems "Home", "Report", and "Notes", "Home" selected and the other two not; two
    ///   Buttons "閉じる", those of "Report" and "Notes"; a Button "新しいタブ". "Button of Home", of the page, is not there.
    /// </remarks>
    [Fact]
    public void TabOverview_InJapanese_IsReadByUiaAsNarratorGetsIt()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    TabOverviewTree,
                    new WindowOptions("UIA tab overview", 900, 600)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                string[] read =
                [
                    .. ReadTreeForNarrator((nint)window.Window.Hwnd, output, "The tab overview:").Select(static line => line.TrimStart()),
                ];

                _ = Assert.Single(read, static line => line.StartsWith("Edit タブを検索", StringComparison.Ordinal));
                _ = Assert.Single(read, static line => line.StartsWith("List ", StringComparison.Ordinal));
                string[] cards = [.. read.Where(static line => line.StartsWith("ListItem ", StringComparison.Ordinal))];
                Assert.Equal(3, cards.Length);
                Assert.StartsWith("ListItem Home | Selected:True", cards[0], StringComparison.Ordinal);
                Assert.StartsWith("ListItem Report | Selected:False", cards[1], StringComparison.Ordinal);
                Assert.StartsWith("ListItem Notes | Selected:False", cards[2], StringComparison.Ordinal);
                Assert.Equal(2, read.Count(static line => line.StartsWith("Button 閉じる", StringComparison.Ordinal)));
                _ = Assert.Single(read, static line => line.StartsWith("Button 新しいタブ", StringComparison.Ordinal));
                Assert.DoesNotContain(read, static line => line.Contains("Button of Home", StringComparison.Ordinal));
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The overview of samples/TabOverview, open. Keep it the same as TabOverviewApp.View in samples/TabOverview/TabOverviewApp.cs:
    // the sample is not called, since loading its assembly would run its module initializer, which sets the windows' root wrapper
    // once in a process.
    private static Element TabOverviewTree()
    {
        var tabs = Signal.Create<IReadOnlyList<string>>(["Home", "Report", "Notes"]);
        var selected = Signal.Create("Home");
        return Fluent
            .TabOverview(
                tabs,
                static s => s,
                selected,
                Signal.Create(true),
                static s => s,
                look => Row(Primitive.Icon(FluentIcons.Document16Regular), Elements.Text(() => look.Item.Get())).Gap(4).AlignItems(AlignItems.Center),
                Primitive.Stack(
                    tabs,
                    static s => s,
                    selected,
                    item =>
                        Column(
                                Elements.Text(() => "The page " + item.Get()),
                                Fluent.Button(Elements.Text(() => "Button of " + item.Get()), static () => { })
                            )
                            .Gap(12)
                            .AlignItems(AlignItems.FlexStart)
                ),
                new TabOverviewOptions<string>
                {
                    CreateTab = static () => { },
                    IsClosable = static s => s != "Home",
                    CloseRequested = static _ => { },
                }
            )
            .Height(480);
    }
}
