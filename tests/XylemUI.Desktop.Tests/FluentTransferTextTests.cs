using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;

namespace XylemUI.Desktop.Tests;

// The texts of the Fluent transfer (design §13.1, "選ぶ組の残り", "Transfer の見た目") in English and Japanese: the headers' counts
// with their plural forms, the names assistive technology reads, and the text of an empty list. They are here, not in
// XylemUI.Theme.Fluent.Tests, because this app has Japanese (its l10n files), so that the primitives' Japanese texts are loaded. The
// items are "Apple", "Banana", "Cherry", and "Date".
public sealed class FluentTransferTextTests
{
    private static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Date"];

    /// <summary>
    /// A header's count is the number of the items its list shows, "1/3 items" while some are checked, in the locale's plural form.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent transfer of two ways in the locale with Date chosen: three items on the left, one on the right.
    ///
    /// Steps:
    /// - Read each header's count; click Apple's row, which checks it; read the left one again.
    ///
    /// Expected:
    /// - en: "3 items" and "1 item", then "1/3 items". ja: "3 件" and "1 件", then "1/3 件".
    /// </remarks>
    /// <param name="locale">The OS's language.</param>
    /// <param name="three">The count of three items.</param>
    /// <param name="one">The count of one item.</param>
    /// <param name="checkedOne">The count of three items with one checked.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", "3 items", "1 item", "1/3 items")]
    [InlineData("ja", "3 件", "1 件", "1/3 件")]
    public async Task Count_IsTheNumberShown_AndTheNumberChecked_InTheLocalesPlural(string locale, string three, string one, string checkedOne)
    {
        await using HeadlessApp app = await StartAsync(locale, ["Date"]);
        string left = HeaderText(app, 0);
        string right = HeaderText(app, 1);
        app.Pointer.Click(new Element(app.Tree, TextNode(app, "Apple")));
        _ = app.PumpAndSettle();
        string some = HeaderText(app, 0);

        Assert.Equal((three, one, checkedOne), (left, right, some));
    }

    /// <summary>
    /// Assistive technology reads the move buttons, the "all" check boxes, and the remove buttons by their names in the locale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the locale, a Fluent transfer of two ways with Date chosen, and a one-way one with Date chosen.
    ///
    /// Steps:
    /// - Read the names of the buttons and the check boxes.
    ///
    /// Expected:
    /// - The two-way one's buttons are named "Move selected right" and "Move selected left" ("選んだ項目を右へ移す",
    ///   "選んだ項目を左へ移す"), its two check boxes "Select all" ("すべて選択"); the one-way one's buttons "Move selected right" and
    ///   "Remove" ("削除").
    /// </remarks>
    /// <param name="locale">The OS's language.</param>
    /// <param name="right">The name of the button that moves right.</param>
    /// <param name="left">The name of the button that moves left.</param>
    /// <param name="all">The name of the "all" check box.</param>
    /// <param name="remove">The name of a remove button.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", "Move selected right", "Move selected left", "Select all", "Remove")]
    [InlineData("ja", "選んだ項目を右へ移す", "選んだ項目を左へ移す", "すべて選択", "削除")]
    public async Task Names_AreReadInTheLocale(string locale, string right, string left, string all, string remove)
    {
        string[] twoWay;
        string[] boxes;
        await using (HeadlessApp app = await StartAsync(locale, ["Date"]))
        {
            twoWay = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name ?? string.Empty)];
            boxes = [.. app.FindByRole(SemanticsRole.CheckBox).Select(b => app.AccessibilityOf(b).Name ?? string.Empty)];
        }

        string[] oneWay;
        await using (HeadlessApp app = await StartAsync(locale, ["Date"], oneWay: true))
        {
            oneWay = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name ?? string.Empty)];
        }

        Assert.Equal([right, left], twoWay);
        Assert.Equal([all, all], boxes);
        Assert.Equal([right, remove], oneWay);
    }

    /// <summary>
    /// A list that shows no item shows its text in the locale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the locale, a Fluent transfer of two ways with nothing chosen.
    ///
    /// Steps:
    /// - Read the texts of the right list's frame.
    ///
    /// Expected:
    /// - en: "No items"; ja: "項目がありません".
    /// </remarks>
    /// <param name="locale">The OS's language.</param>
    /// <param name="text">The text of an empty list.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", "No items")]
    [InlineData("ja", "項目がありません")]
    public async Task EmptyList_ShowsItsText_InTheLocale(string locale, string text)
    {
        await using HeadlessApp app = await StartAsync(locale, []);
        NodeHandle frame = Parent(app, Parent(app, app.FindByRole(SemanticsRole.ListBox)[1].Node));

        Assert.Contains(text, Texts(app, frame));
    }

    private static async Task<HeadlessApp> StartAsync(string locale, string[] chosen, bool oneWay = false)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .Transfer(
                        Signal.Create<IReadOnlyList<string>>(Fruits),
                        s => s,
                        Signal.Create<IReadOnlySet<string>>(new HashSet<string>(chosen)),
                        s => s,
                        look => Elements.Text(() => look.Item.Get()),
                        new TransferOptions<string> { OneWay = oneWay }
                    )
                    .Width(520)
                    .Height(240),
            new HeadlessOptions
            {
                RootWrapper = FluentRoot.Wrap,
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                SystemLocales = [locale],
                Width = 600,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        return app;
    }

    // The first text of a list's header: the header is the first child of the list's frame, the parent of the list's body.
    private static string HeaderText(HeadlessApp app, int index)
    {
        NodeHandle frame = Parent(app, Parent(app, app.FindByRole(SemanticsRole.ListBox)[index].Node));
        return Texts(app, app.Tree.Nodes.GetRef(frame).FirstChild)[0];
    }

    private static string[] Texts(HeadlessApp app, NodeHandle node) =>
        [.. Descendants(app, node).Where(n => app.Tree.Nodes.GetRef(n).Text is not null).Select(n => app.Tree.Nodes.GetRef(n).Text!.Text.ToString())];

    private static NodeHandle TextNode(HeadlessApp app, string text) =>
        Descendants(app, app.RootNode).First(n => app.Tree.Nodes.GetRef(n).Text is { } t && t.Text.ToString() == text);

    private static IEnumerable<NodeHandle> Descendants(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            yield return child;
            foreach (NodeHandle below in Descendants(app, child))
            {
                yield return below;
            }
        }
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;
}
