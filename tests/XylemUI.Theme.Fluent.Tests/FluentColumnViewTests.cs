using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent column view of row B4's 13d (design §13.1, "列で階層を見せる一覧の値", and the owner's decision in Issue #1323's comment
// 7982251128): the Files app's columns at files-community/Files 8042c6e6 with the list's rows of 13a, the high-contrast system
// colors, and the goldens. A column view of 640 by 280 is at the window's top left over the folders "Documents" (with "Work" and
// "Home"), "Music", and "Pictures"; "Work" holds "Reports", which holds "2026"; the path is "Documents" and "Work", so three
// columns show.
public sealed class FluentColumnViewTests
{
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    private static readonly Dictionary<string, string[]> Folders = new()
    {
        ["Documents"] = ["Work", "Home"],
        ["Work"] = ["Reports"],
        ["Reports"] = ["2026"],
    };

    /// <summary>
    /// Each column is 200 wide with a line of 1 in colorNeutralStroke2 at its right edge; a row is the list's row 8 further in from
    /// the column's sides, but 32 high as the Files app's (the owner's decision): its ground 12 in from the column's start and 12 from its line, the width grip lying in the 12
    /// at the end, the corners 4, and the content 12 into the ground; a node with children shows ChevronRight12Regular at 12 in colorNeutralForeground2
    /// after the content, 8 in from the ground's end, and a node without children has no chevron.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the column view; each row's content a box of 20 by 20.
    ///
    /// Steps:
    /// - Settle; read the columns, the rows of "Documents" and "Music", and their grounds, contents, and chevrons.
    ///
    /// Expected:
    /// - The columns at x 0, 200, and 400, 200 wide, each with a right border of 1 in colorNeutralStroke2. "Documents"'s row 193
    ///   by 32 at (0, 0), the column's 200 less the line's 1 and the width grip's 6; its ground (12, 2, 175, 28) with the corners
    ///   4, 12 after the column's start and 12 before its line at x 199, the grip lying in the 12 at the end; its content at x 24;
    ///   its chevron shown, ChevronRight12Regular at 12 in colorNeutralForeground2 ending at x 179.
    ///   "Music"'s chevron hidden, taking no room.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_HaveTheFilesSizes_TheLineAndTheChevron()
    {
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => View(made), Options(Light) with { Width = 700, Height = 320 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        RowParts documents = RowOf(app, made["Documents"]);
        RowParts music = RowOf(app, made["Music"]);
        NodeHandle[] columns = [ColumnOf(app, made["Documents"]), ColumnOf(app, made["Work"]), ColumnOf(app, made["Reports"])];

        Assert.Equal([0f, 200f, 400f], columns.Select(n => BoxOf(app, n).X));
        Assert.All(columns, n =>
        {
            Assert.Equal(200f, BoxOf(app, n).Width);
            Assert.Equal((Paint?)c.ColorNeutralStroke2, Visual(app, n).BorderPaint);
        });
        Assert.Equal(new Rect(0, 0, 193, 32), BoxOf(app, documents.Root));
        Rect ground = BoxOf(app, documents.Ground);
        Rect column = BoxOf(app, columns[0]);
        Assert.Equal(new Rect(12, 2, 175, 28), ground);
        Assert.Equal(12f, ground.X - column.X);
        Assert.Equal(12f, column.X + column.Width - 1 - (ground.X + ground.Width));
        Assert.Equal(new CornerRadii(4), Visual(app, documents.Ground).Radii);
        Assert.Equal(24f, BoxOf(app, made["Documents"].Node).X);
        Rect chevron = BoxOf(app, documents.Chevron);
        Assert.Equal(179f, chevron.X + chevron.Width, 0.5f);
        Assert.Equal(char.ConvertFromUtf32(FluentIcons.ChevronRight12Regular.CodePoint), Content(app, documents.Chevron));
        Assert.Equal(12f, app.Tree.TextStyleOf(documents.Chevron).Size);
        Assert.Equal((Color?)c.ColorNeutralForeground2, Visual(app, documents.Chevron).Foreground);
        Assert.Equal((false, true), (Shown(app, documents.Chevron) is false, Shown(app, music.Chevron) is false));
    }

    /// <summary>
    /// A column view's focus ring keeps the list's place, 3 outside the ground, so that the path end's bar stays seen beside it
    /// (Issue #1800; the list's ring 1 in from a row whose ground is 4 in, moved in with the ground by the column's padding). The row
    /// draws it itself, as the list's row does, with no node for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the column view; each row's content a box of 20 by 20; the path "Documents" and "Work".
    ///
    /// Steps:
    /// - Settle; read the root, the ground, and the bar of "Work"'s row.
    ///
    /// Expected:
    /// - The root at (200, 0), 193 by 32, with the corners 4 and the ground (212, 2, 175, 28) as its only child; a focus-visible
    ///   inner ring of strokeWidthThick in colorStrokeFocus2 on the root, 1 in at the top and the bottom, 9 at the left, and 3 at the
    ///   right, so at (209, 1), 181 by 30 with the corners 3, 3 outside the ground on each side; none on the ground; the ring's band
    ///   ends before the bar.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusRing_LiesOutsideTheGround_LeavingTheBarSeen()
    {
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => View(made), Options(Light) with { Width = 700, Height = 320 });
        _ = app.PumpAndSettle();
        FluentTheme t = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        RowParts work = RowOf(app, made["Work"]);
        float thick = t.Sizes.StrokeWidths.StrokeWidthThick;

        Rect root = BoxOf(app, work.Root);
        Assert.Equal((new Rect(200, 0, 193, 32), new Rect(212, 2, 175, 28)), (root, BoxOf(app, work.Ground)));
        Assert.Equal(new CornerRadii(4), Visual(app, work.Root).Radii);
        Assert.Equal((work.Ground, work.Ground), (FirstChild(app, work.Root), app.Tree.Nodes.GetRef(work.Root).LastChild));
        InnerRing ring = Visual(app, work.Root).States!.Focus!.FocusVisible!.Value.InnerRing!.Value;
        Assert.Equal(new InnerRing(t.Colors.ColorStrokeFocus2, thick, Inset: 1, InsetLeft: 9, InsetRight: 3), ring);
        Assert.Equal(
            new Rect(209, 1, 181, 30),
            new Rect(
                root.X + ring.InsetLeft!.Value,
                root.Y + ring.Inset,
                root.Width - ring.InsetLeft.Value - ring.InsetRight!.Value,
                root.Height - (2 * ring.Inset)
            )
        );
        Assert.Null(Visual(app, work.Ground).States?.Group?.Focus?.FocusVisible);
        Assert.True(root.X + ring.InsetLeft.Value + thick < BoxOf(app, work.Bar).X);
    }

    /// <summary>
    /// A preview column is a column too: as wide as the others, with the same line of 1 in colorNeutralStroke2 at its right edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes, with the path at "Home", a node without children, and a preview of a box of 20 by 20.
    ///
    /// Steps:
    /// - Settle; read the preview's column.
    ///
    /// Expected:
    /// - The column at x 400, 200 wide, with a right border of 1 in colorNeutralStroke2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Preview_IsAColumn_WithTheLine()
    {
        var made = new Dictionary<string, Element>();
        Element preview = default;
        var options = new ColumnViewOptions<string> { Preview = _ => preview = Box().Width(20).Height(20) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => View(made, options, ["Documents", "Home"]),
            Options(Light) with
            {
                Width = 700,
                Height = 320,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle column = ColumnOf(app, preview);

        Assert.Equal((400f, 200f), (BoxOf(app, column).X, BoxOf(app, column).Width));
        Assert.Equal(1f, app.Tree.Nodes.GetRef(column).Layout.Border.Right);
        Assert.Equal((Paint?)c.ColorNeutralStroke2, Visual(app, column).BorderPaint);
    }

    /// <summary>
    /// The row the path ends at has the selected ground and the bar; a row of the path before it has the selected ground and no bar,
    /// and the selected row's hover and press; a row off the path has neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes.
    ///
    /// Steps:
    /// - Settle; read the grounds, the looks of the group, and the bars of "Documents", "Work", and "Music".
    ///
    /// Expected:
    /// - "Documents" and "Work": colorSubtleBackgroundHover, with the group's hover colorSubtleBackgroundPressed and press
    ///   colorSubtleBackgroundHover; "Music": colorSubtleBackground; the bars at opacity 0, 1, and 0, "Work"'s in
    ///   colorCompoundBrandBackground.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Path_ItsEndHasTheBar_TheRowsBeforeItTheGroundAlone()
    {
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => View(made), Options(Light) with { Width = 700, Height = 320 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        RowParts documents = RowOf(app, made["Documents"]);
        RowParts work = RowOf(app, made["Work"]);
        RowParts music = RowOf(app, made["Music"]);

        foreach (RowParts path in new[] { documents, work })
        {
            NodeVisual ground = Visual(app, path.Ground);
            Assert.Equal((Paint?)c.ColorSubtleBackgroundHover, ground.Background);
            Assert.Equal((Paint?)c.ColorSubtleBackgroundPressed, ground.States!.Group!.Hovered!.Value.Background);
            Assert.Equal((Paint?)c.ColorSubtleBackgroundHover, ground.States!.Group!.Pressed!.Value.Background);
        }

        Assert.Equal((Paint?)c.ColorSubtleBackground, Visual(app, music.Ground).Background);
        Assert.Equal((0f, 1f, 0f), (Visual(app, documents.Bar).Opacity, Visual(app, work.Bar).Opacity, Visual(app, music.Bar).Opacity));
        Assert.Equal((Paint?)c.ColorCompoundBrandBackground, Visual(app, work.Bar).Background);
    }

    /// <summary>
    /// In high contrast the rows of the path take Highlight under HighlightText, the bar on the path's end alone; the columns' line
    /// is WindowText, the divider brush's high-contrast value; the chevron takes the row's text, WindowText off the path and HighlightText on it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes, in the black high-contrast theme.
    ///
    /// Steps:
    /// - Settle; read the grounds, bars, and chevrons of "Documents" and "Reports", and the first column's line.
    ///
    /// Expected:
    /// - "Documents"'s ground Highlight with the text HighlightText, its bar at opacity 0; "Reports"'s ground's text WindowText;
    ///   the chevrons with no color of their own, so that they take their grounds' text; the line WindowText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_TakesTheSystemColors()
    {
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => View(made),
            Options(new SystemAppearance(ColorScheme.Dark, true, null, Black)) with
            {
                Width = 700,
                Height = 320,
            }
        );
        _ = app.PumpAndSettle();
        RowParts documents = RowOf(app, made["Documents"]);
        RowParts reports = RowOf(app, made["Reports"]);
        NodeVisual ground = Visual(app, documents.Ground);

        Assert.Equal(((Paint?)Black.Highlight, (Color?)Black.HighlightText), (ground.Background, ground.Foreground));
        Assert.Equal(0f, Visual(app, documents.Bar).Opacity);
        Assert.Equal(
            (null, null),
            (app.Tree.Nodes.GetRef(documents.Chevron).Visual?.Foreground, app.Tree.Nodes.GetRef(reports.Chevron).Visual?.Foreground)
        );
        Assert.Equal((Color?)Black.WindowText, Visual(app, reports.Ground).Foreground);
        Assert.Equal((Paint?)Black.WindowText, Visual(app, ColumnOf(app, made["Documents"])).BorderPaint);
    }

    /// <summary>
    /// The app's own column width and scroll bars win over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The column view, light, whose options give a column width of 150 and scroll bars always shown with a thumb of their own.
    ///
    /// Steps:
    /// - Settle.
    ///
    /// Expected:
    /// - The second column starts at x 150, and the app's thumb was made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsWidthAndScrollBarsWin()
    {
        bool thumb = false;
        var options = new ColumnViewOptions<string>
        {
            ColumnWidth = 150,
            ScrollBars = new ScrollBarOptions
            {
                Visibility = ScrollBarVisibility.Always,
                Thumb = _ =>
                {
                    thumb = true;
                    return Box();
                },
            },
        };
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => View(made, options), Options(Light) with { Width = 700, Height = 320 });
        _ = app.PumpAndSettle();

        Assert.Equal(150f, BoxOf(app, ColumnOf(app, made["Work"])).X);
        Assert.True(thumb);
    }

    /// <summary>
    /// The column views in each variant match their goldens: the path "Documents", "Work", "Reports" with "2026" in the last column,
    /// the keyboard's focus on "Reports".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 840 by 300 with WARP in light, dark, and the black high-contrast theme; each row's content the folder's
    ///   name.
    ///
    /// Steps:
    /// - Tab into the view, which focuses the path's end; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-columnview-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-columnview-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-columnview-high-contrast.png")]
    public async Task ColumnViews_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .ColumnView(
                        Signal.Create<IReadOnlyList<string>>(["Documents", "Music", "Pictures"]),
                        s => s,
                        s => Signal.Create<IReadOnlyList<string>>(Folders.TryGetValue(s, out string[]? kids) ? kids : []),
                        Folders.ContainsKey,
                        Signal.Create<IReadOnlyList<string>>(["Documents", "Work", "Reports"]),
                        s => s,
                        look => Elements.Text(() => look.Item.Get())
                    )
                    .Width(820)
                    .Height(280),
            Options(Appearance(variant)) with
            {
                Width = 840,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The bar of the row the path ends at is 16 high and centered in the row's ground of 28, 6 from its top and its bottom, as a
    /// list's bar is centered in its ground of 36, 10 from each (the list's rule, max(16, H − 40) high and centered; LC lines 52 to 58).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes.
    ///
    /// Steps:
    /// - Settle; read the box of "Work"'s ground and of its bar.
    ///
    /// Expected:
    /// - The bar 3 by 16 at the ground's start, 6 below the ground's top, and 6 above its bottom.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PathEnd_ItsBarIsCenteredInTheGround()
    {
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => View(made), Options(Light) with { Width = 700, Height = 320 });
        _ = app.PumpAndSettle();
        RowParts work = RowOf(app, made["Work"]);
        Rect ground = BoxOf(app, work.Ground);

        Assert.Equal(28f, ground.Height);
        Assert.Equal(new Rect(ground.X, ground.Y + 6, 3, 16), BoxOf(app, work.Bar));
    }

    private static Element View(Dictionary<string, Element> made, ColumnViewOptions<string>? options = null, string[]? path = null) =>
        Fluent
            .ColumnView(
                Signal.Create<IReadOnlyList<string>>(["Documents", "Music", "Pictures"]),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(Folders.TryGetValue(s, out string[]? kids) ? kids : []),
                Folders.ContainsKey,
                Signal.Create<IReadOnlyList<string>>(path ?? ["Documents", "Work"]),
                s => s,
                look => made[look.Item.Get()] = Box().Width(20).Height(20),
                options
            )
            .Width(640)
            .Height(280);

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // The parts of a row from its content: the content's parent is the body, whose parent is the ground; the ground's next child
    // is the chevron, then the bar's place, which holds the bar; the ground's next sibling in the row is the focus ring.
    private static RowParts RowOf(HeadlessApp app, Element content)
    {
        NodeHandle body = Parent(app, content.Node);
        NodeHandle ground = Parent(app, body);
        NodeHandle chevron = app.Tree.Nodes.GetRef(body).NextSibling;
        NodeHandle place = app.Tree.Nodes.GetRef(chevron).NextSibling;
        NodeHandle root = Parent(app, ground);
        return new RowParts(root, ground, chevron, FirstChild(app, place));
    }

    // The column a row lies in: the nearest ancestor with a border at its right.
    private static NodeHandle ColumnOf(HeadlessApp app, Element content)
    {
        NodeHandle node = content.Node;
        while (app.Tree.Nodes.GetRef(node).Layout.Border.Right != 1)
        {
            node = Parent(app, node);
        }

        return node;
    }

    private static string Content(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Text!.Text.ToString();

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeHandle FirstChild(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static bool Shown(HeadlessApp app, NodeHandle node) => !app.Tree.Nodes.GetRef(node).Layout.Style.Hidden;

    private static NodeVisual Visual(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);

    private readonly record struct RowParts(NodeHandle Root, NodeHandle Ground, NodeHandle Chevron, NodeHandle Bar);
}
