using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Collapsing a content to its icons (design §13.1, "テーマ"; the owner's decision on Issue #1089, Q1 (D)): a theme's compact tab
// takes out of the layout every node that is neither an icon nor an ancestor of one, and puts back only what it took out. These
// tests read the nodes' hidden flags; the icons' text is not drawn. An icon and the texts beside it are text, which needs HarfBuzz
// (Windows only until rows P04 and P06), so these tests are here, not in XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class IconCollapseTests
{
    private static readonly IconGlyph Glyph = new("Icons", 0xF10A, 16);

    /// <summary>
    /// Collapsing hides each node that holds no icon and keeps the icon and its ancestors; restoring shows again only what the
    /// collapse hid.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content: a row of a column (an icon and a text) and a text, and a box hidden by the app with a text in it.
    ///
    /// Steps:
    /// - Collapse the content; then restore it.
    ///
    /// Expected:
    /// - After the collapse, the two texts are hidden, and the content, the column, the icon, the app's box, and the text in that
    ///   box (whose ancestor is hidden, so it is not touched) are as they were.
    /// - After the restore, every node is as it was before the collapse: the app's box stays hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CollapseAllButIcons_HidesWhatHoldsNoIcon_AndRestoresOnlyThat()
    {
        Element content = default,
            column = default,
            icon = default,
            nearText = default,
            text = default,
            hidden = default,
            inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            icon = Icon(Glyph);
            nearText = Elements.Text("Near");
            column = Column(icon, nearText);
            text = Elements.Text("Far");
            inner = Elements.Text("Inner");
            hidden = Box(inner);
            content = Row(column, text, hidden);
            return content;
        });
        app.Tree.SetStyle(hidden.Node, app.Tree.Nodes.GetRef(hidden.Node).Layout.Style with { Hidden = true });
        Element[] all = [content, column, icon, nearText, text, hidden, inner];

        CollapseAllButIcons(content, collapse: true);
        bool[] collapsed = [.. all.Select(e => IsHidden(app, e))];
        CollapseAllButIcons(content, collapse: false);
        bool[] restored = [.. all.Select(e => IsHidden(app, e))];
        _ = app.PumpAndSettle();

        Assert.Equal([false, false, false, true, true, true, false], collapsed);
        Assert.Equal([false, false, false, false, false, true, false], restored);
    }

    /// <summary>
    /// A content with no icon is taken out whole, and a node the collapse took out that holds an icon by the next collapse is put
    /// back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content: a column of a text, and a box that shows an icon when a signal is true, false at first.
    ///
    /// Steps:
    /// - Collapse the content; read whether it is hidden.
    /// - Restore it, set the signal so that the box holds an icon, collapse it again.
    ///
    /// Expected:
    /// - The first collapse hides the content itself.
    /// - The second keeps the content and the box, and hides the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CollapseAllButIcons_NoIconHidesTheRoot_AndANewIconIsKept()
    {
        var withIcon = Signal.Create(false);
        Element content = default,
            text = default,
            box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            text = Elements.Text("Only text");
            box = Box(Show(withIcon, static () => Icon(Glyph)));
            content = Column(text, box);
            return Box(content);
        });

        CollapseAllButIcons(content, collapse: true);
        bool first = IsHidden(app, content);
        CollapseAllButIcons(content, collapse: false);
        withIcon.Set(true);
        _ = app.PumpAndSettle();
        CollapseAllButIcons(content, collapse: true);
        _ = app.PumpAndSettle();

        Assert.True(first);
        Assert.Equal((false, false, true), (IsHidden(app, content), IsHidden(app, box), IsHidden(app, text)));
    }

    private static bool IsHidden(HeadlessApp app, Element element) => app.Tree.Nodes.GetRef(element.Node).Layout.Style.Hidden;
}
