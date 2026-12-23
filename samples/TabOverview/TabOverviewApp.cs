using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace TabOverview;

/// <summary>
/// The app of the check of row B5's tab overview (design §13.1, "ナビゲーションの組", "TabOverview の見た目"): a button that shows
/// all tabs above the page of the selected one, of "Home", "Report", and "Notes". In the overview, "Home" cannot be closed, and the
/// new-tab button adds a tab and selects it. The line on top tells the selected tab and how many there are.
/// </summary>
public static class TabOverviewApp
{
    /// <summary>
    /// Makes the root: the line of the state and the button that opens the overview in a row, then the page with the overview over it.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var tabs = Signal.Create<IReadOnlyList<string>>(["Home", "Report", "Notes"]);
        var selected = Signal.Create("Home");
        var isOpen = Signal.Create(false);
        return Column(
                Row(
                        Fluent.Button(Text("Show all tabs"), () => isOpen.Set(true)),
                        Text((ref text) => text.Write($"tab {selected.Get()} of {tabs.Get().Count}"))
                    )
                    .Gap(12)
                    .AlignItems(AlignItems.Center),
                View(tabs, selected, isOpen)
            )
            .Gap(12)
            .Padding(16);
    }

    // The page of the selected tab, and the overview over it. Keep it the same as TabOverviewTree in
    // tests/XylemUI.Desktop.Tests/UiaTests.TabOverview.cs.
    private static Element View(Signal<IReadOnlyList<string>> tabs, Signal<string> selected, Signal<bool> isOpen)
    {
        int made = 3;
        return Fluent
            .TabOverview(
                tabs,
                static s => s,
                selected,
                isOpen,
                static s => s,
                look => Row(Primitive.Icon(FluentIcons.Document16Regular), Text(() => look.Item.Get())).Gap(4).AlignItems(AlignItems.Center),
                Primitive.Stack(
                    tabs,
                    static s => s,
                    selected,
                    item =>
                        Column(Text(() => "The page " + item.Get()), Fluent.Button(Text(() => "Button of " + item.Get()), static () => { }))
                            .Gap(12)
                            .AlignItems(AlignItems.FlexStart)
                ),
                new TabOverviewOptions<string>
                {
                    CreateTab = () =>
                    {
                        string name = $"Page {++made}";
                        tabs.Set([.. tabs.Get(), name]);
                        selected.Set(name);
                    },
                    IsClosable = static s => s != "Home",
                    CloseRequested = s =>
                    {
                        if (selected.Get() == s)
                        {
                            selected.Set("Home");
                        }

                        tabs.Set([.. tabs.Get().Where(t => t != s)]);
                    },
                }
            )
            .Height(480);
    }
}
