using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The search of a transfer's lists (row B2b, design §13.1, "選ぶ組の残り", "Transfer") in a headless window of the "en" locale: the
// search fields lay out text, so they are tested here and the rest of the transfer in XylemUI.Primitives.Tests. The items are fruits;
// each row is a 200 × 20 box; the transfer is 600 × 400.
public sealed class TransferSearchTests
{
    private static readonly string[] Fruits = ["Apple", "apricot", "Banana", "cherry", "Grape"];

    /// <summary>
    /// The search field of a list shows only the items whose text contains what is typed, in either case, in the order of the items;
    /// the "all" check box checks only the items shown, and the move moves only them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer with search of the five fruits, nothing chosen.
    ///
    /// Steps:
    /// - Focus the source list's search field and type "AP"; read the source rows. Press the source's "all" check box and the button
    ///   that moves right; read the target. Empty the field; read the source rows.
    ///
    /// Expected:
    /// - Apple apricot Grape; target {Apple Grape apricot}; Banana cherry.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_ShowsTheMatchesInEitherCase_AllAndMoveActOnThem()
    {
        var items = Signal.Create<IReadOnlyList<string>>(Fruits);
        var target = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        var shown = new Dictionary<string, Handle<UiNode>>();
        Element all = default;
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Transfer(
                        items,
                        s => s,
                        target,
                        s => s,
                        look =>
                        {
                            Element row = Box().Width(200).Height(20);
                            shown[look.Item.Get()] = row.Node;
                            return row;
                        },
                        look => Box().Width(40).Height(20),
                        new TransferOptions<string>
                        {
                            Search = true,
                            Header = look =>
                            {
                                Element content = Box().Width(20).Height(20);
                                if (look.Side == TransferSide.Source)
                                {
                                    all = content;
                                }

                                return content;
                            },
                        }
                    )
                    .Width(600)
                    .Height(400),
            new HeadlessOptions
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 700,
                CaretBlink = false,
            }
        );
        await using HeadlessApp _ = app;
        _ = app.PumpAndSettle();

        string Source() =>
            string.Join(' ', Fruits.Where(f => !target.Get().Contains(f) && shown.TryGetValue(f, out var n) && app.Tree.Nodes.IsAlive(n)));

        _ = app.Focus(app.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Keyboard.Type("AP");
        _ = app.PumpAndSettle();
        string matches = Source();

        app.Pointer.Click(new Element(app.Tree, app.Tree.Nodes.GetRef(all.Node).Parent));
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "Move selected right")[0]);
        _ = app.PumpAndSettle();
        string moved = "{" + string.Join(' ', target.Get().Order(StringComparer.Ordinal)) + "}";

        _ = app.Focus(app.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.Back);
        _ = app.PumpAndSettle();

        Assert.Equal("Apple apricot Grape", matches);
        Assert.Equal("{Apple Grape apricot}", moved);
        Assert.Equal("Banana cherry", Source());
    }
}
