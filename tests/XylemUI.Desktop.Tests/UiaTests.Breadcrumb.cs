using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What a breadcrumb bar gives a real UIA client (design §13.1, "BreadcrumbBar", and the table of roles, Q14): a group of buttons,
// the last the current page, and the "…" button named "More". The bar's role Navigation reaches UIA as a Group; its LandmarkType
// waits for row AX2 (design §4.4.1, the table of roles), so the client reads none yet.
public sealed unsafe partial class UiaTests
{
    // UIA_ControlTypePropertyId, UIA_ButtonControlTypeId, and UIA_GroupControlTypeId (UIAutomationClient.h).
    private const int CrumbControlTypeId = 30003;
    private const int ButtonControlType = 50000;
    private const int GroupControlType = 50026;

    // The items BreadcrumbBar_IsReadByUiaAsAGroupOfButtons reads, in order.
    private static readonly string[] CrumbIds = ["r", "a", "b"];

    /// <summary>
    /// A real UIA client reads a breadcrumb bar as a group, its items and the "…" button as buttons, the "…" button
    /// named "More", and the last item as the current page, <c>current=page</c> in its AriaProperties; the mark moves to the new last
    /// item when the items change (design §13.1, "BreadcrumbBar", the table of roles, Q14; WinUI's BreadcrumbBar.xaml line 329, and
    /// its BreadcrumbBarItemAutomationPeer, a Button).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA breadcrumb" of 160 × 100 with a breadcrumb bar "crumbs" of the items "r", "a", and "b", each 60 wide,
    ///   so that "r" is hidden and the "…" button shows.
    ///
    /// Steps:
    /// - Read the "…" button's text. On the client's thread, read the bar's control type, "More"'s, and "a"'s and "b"'s control types and
    ///   AriaProperties. Make the items "r" and "a"; run the accessibility stage; read "a"'s AriaProperties again.
    ///
    /// Expected:
    /// - The "…" button's text "…". The bar a group; "More", "a", and "b" buttons; "current=page" in "b"'s AriaProperties and no "current" in
    ///   "a"'s. Then "current=page" in "a"'s.
    /// </remarks>
    [Fact]
    public void BreadcrumbBar_IsReadByUiaAsAGroupOfButtons() =>
        ui.Invoke(() =>
        {
            var items = Signal.Create<IReadOnlyList<string>>(CrumbIds);
            Element crumbs = default;
            using var window = new TestWindow(
                () =>
                    Column(
                        crumbs = BreadcrumbBar(items, look => Box().Width(60).Height(20).TestId(look.Item.Get()), static (_, _) => { })
                            .TestId("crumbs")
                    ),
                new WindowOptions("UIA breadcrumb", 160, 100)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            // The "…" button with no icon holds the text "…": the bar's first slot's button's child.
            UiTree tree = window.Tree;
            NodeHandle ellipsis = tree.Nodes.GetRef(tree.Nodes.GetRef(crumbs.Node).FirstChild).FirstChild;
            string? ellipsisText = tree.Nodes.GetRef(tree.Nodes.GetRef(ellipsis).FirstChild).Text?.Text.ToString();

            (object? Bar, object? More, object? AType, object? BType, string A, string B) before = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return (
                    client.ReadById("crumbs", CrumbControlTypeId),
                    client.ReadByName("More", CrumbControlTypeId),
                    client.ReadById("a", CrumbControlTypeId),
                    client.ReadById("b", CrumbControlTypeId),
                    client.ReadById("a", AriaPropertiesId) as string ?? string.Empty,
                    client.ReadById("b", AriaPropertiesId) as string ?? string.Empty
                );
            });
            items.Set(["r", "a"]);
            RunAccessibilityStage(window);
            string after = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return client.ReadById("a", AriaPropertiesId) as string ?? string.Empty;
            });

            Assert.Equal("…", ellipsisText);
            Assert.Equal(GroupControlType, before.Bar);
            Assert.Equal(ButtonControlType, before.More);
            Assert.Equal(ButtonControlType, before.AType);
            Assert.Equal(ButtonControlType, before.BType);
            Assert.DoesNotContain("current", before.A, StringComparison.Ordinal);
            Assert.Contains("current=page", before.B, StringComparison.Ordinal);
            Assert.Contains("current=page", after, StringComparison.Ordinal);
        });
}
