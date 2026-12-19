using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Navigation;

/// <summary>
/// The app of the real-machine check of row NS1 (design §13.1, "ページの積み重ね"): a Fluent back button above a Fluent page stack of
/// up to three pages, joined by a link. Each page has a button of its own and, but the last, a button "Next" that pushes the next
/// page. The first page cannot go back, so the back button is disabled there; Alt+Left, the browser's back key, and the mouse's back
/// button go back as the back button does.
/// </summary>
public static class NavigationApp
{
    /// <summary>
    /// Makes the root: the back button and the page's title in a row, then the page stack.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var pages = Signal.Create<IReadOnlyList<int>>([1]);
        var link = new PageStackLink();
        return Column(
                Row(Fluent.BackButton(link), Text(() => $"Page {pages.Get()[^1]} of 3")).Gap(8).AlignItems(AlignItems.Center),
                Fluent.PageStack(pages, static n => n, page => Page(page.Get(), pages), link)
            )
            .Gap(12)
            .Padding(16);
    }

    // A page: its title, its own button, and, but on the last page, the button that pushes the next page.
    private static Element Page(int number, Signal<IReadOnlyList<int>> pages)
    {
        Element own = Fluent.Button(Text($"Button of page {number}"), static () => { });
        if (number == 3)
        {
            return Column(Text($"Page {number}"), own, Text("This is the last page.")).Gap(8).AlignItems(AlignItems.FlexStart);
        }

        return Column(Text($"Page {number}"), own, Fluent.Button(Text("Next"), () => pages.Set([.. pages.Get(), number + 1])))
            .Gap(8)
            .AlignItems(AlignItems.FlexStart);
    }
}
