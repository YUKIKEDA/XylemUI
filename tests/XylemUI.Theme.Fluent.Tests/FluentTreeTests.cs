using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent tree of row B4's PR 13b (design §13.1, "ツリーの値", and the owner's decisions in Issue #1095's comments 7973535635 and
// 7973611554): WinUI's TreeViewItem at microsoft-ui-xaml 3f2cbed9 in Fluent 2's tokens, the high-contrast system colors, the check
// box, and the goldens. A tree of 300 by 200 is at the window's top left; its nodes are "a" with the children "a1" and "a2", and
// "b" and "c", so with "a" open row n is at y 32 n.
public sealed class FluentTreeTests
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

    private static readonly Dictionary<string, string[]> Children = new()
    {
        ["a"] = ["a1", "a2"],
        ["b"] = [],
        ["c"] = [],
        ["a1"] = [],
        ["a2"] = [],
    };

    /// <summary>
    /// A row is 32 high: its ground 4 in from the sides and 2 from the top and the bottom, 28 high around a content of 20 with 3
    /// above and 5 below, the corners 4; the content starts 40 into the ground, after the chevron's 14, 12, and 14, and 16 more for
    /// each level; a node with children shows the chevron of its state, a node without none; a selected row shows a bar of 3 by 16
    /// at the ground's start, centered, in the brand's color, on the subtle hover's ground.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a single tree with "a" open and "a1" selected; each row's content a box of 20 by 20.
    ///
    /// Steps:
    /// - Settle; read the boxes and the paint of "a"'s and "a1"'s rows, grounds, contents, chevrons, and bars.
    ///
    /// Expected:
    /// - Rows of 300 by 32 at y 0 and 32; grounds at (4, 2) and (4, 34), 292 by 28, with the corners 4; contents at x 44 and 60;
    ///   "a" shows the open chevron alone and "a1" neither; the bars 3 by 16 at (4, 8) and (4, 40), "a"'s at opacity 0 and "a1"'s
    ///   at 1 in colorCompoundBrandBackground; "a"'s ground colorSubtleBackground, "a1"'s colorSubtleBackgroundHover; .
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_HasWinUIsSizes_TheChevronAndTheBar()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Tree(selection, made), Options(Light) with { Width = 400, Height = 300 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        RowParts a = RowOf(app, made["a"]);
        RowParts a1 = RowOf(app, made["a1"]);

        Assert.Equal((new Rect(0, 0, 300, 32), new Rect(0, 32, 300, 32)), (BoxOf(app, a.Root), BoxOf(app, a1.Root)));
        Assert.Equal((new Rect(4, 2, 292, 28), new Rect(4, 34, 292, 28)), (BoxOf(app, a.Ground), BoxOf(app, a1.Ground)));
        Assert.Equal((44f, 60f), (BoxOf(app, made["a"].Node).X, BoxOf(app, made["a1"].Node).X));
        Assert.Equal((false, true), (Shown(app, a.Closed), Shown(app, a.Open)));
        Assert.Equal((false, false), (Shown(app, a1.Closed), Shown(app, a1.Open)));
        Assert.Equal((new Rect(4, 8, 3, 16), new Rect(4, 40, 3, 16)), (BoxOf(app, a.Bar), BoxOf(app, a1.Bar)));
        Assert.Equal((0f, 1f), (Visual(app, a.Bar).Opacity, Visual(app, a1.Bar).Opacity));
        Assert.Equal((Paint?)c.ColorCompoundBrandBackground, Paint(app, a1.Bar));
        Assert.Equal(((Paint?)c.ColorSubtleBackground, (Paint?)c.ColorSubtleBackgroundHover), (Paint(app, a.Ground), Paint(app, a1.Ground)));
        Assert.Equal(new CornerRadii(4), Visual(app, a.Ground).Radii);
    }

    /// <summary>
    /// A row's ground follows WinUI's states: the subtle hover and press when not selected, the subtle press under the pointer and
    /// the subtle hover pressed when selected; the text is colorNeutralForeground2 while pressed; the bar has no animation and keeps
    /// its size while pressed; the focus ring is the ground's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes.
    ///
    /// Steps:
    /// - Read the looks the rows' state group lays over "a"'s and "a1"'s grounds and "a1"'s bar, and the bar's transitions.
    ///
    /// Expected:
    /// - "a": colorSubtleBackgroundHover and colorSubtleBackgroundPressed with colorNeutralForeground2; "a1":
    ///   colorSubtleBackgroundPressed and colorSubtleBackgroundHover with colorNeutralForeground2; no transform and no transition on
    ///   the bar; a focus-visible inner ring on the grounds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_States_FollowWinUI()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Tree(selection, made), Options(Light) with { Width = 400, Height = 300 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        GroupStyles a = Visual(app, RowOf(app, made["a"]).Ground).States!.Group!;
        GroupStyles a1 = Visual(app, RowOf(app, made["a1"]).Ground).States!.Group!;
        NodeVisual bar = Visual(app, RowOf(app, made["a1"]).Bar);

        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundHover, (Paint?)c.ColorSubtleBackgroundPressed, (Color?)c.ColorNeutralForeground2),
            (a.Hovered!.Value.Background, a.Pressed!.Value.Background, a.Pressed!.Value.Foreground)
        );
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundPressed, (Paint?)c.ColorSubtleBackgroundHover, (Color?)c.ColorNeutralForeground2),
            (a1.Hovered!.Value.Background, a1.Pressed!.Value.Background, a1.Pressed!.Value.Foreground)
        );
        Assert.Null(bar.States?.Group?.Pressed?.Transform);
        Assert.Null(bar.Transitions);
        Assert.NotNull(Visual(app, RowOf(app, made["a"]).Root).States!.Focus!.FocusVisible!.Value.InnerRing);
    }

    /// <summary>
    /// In high contrast a row's ground is Window with a line of 1: ButtonText text and a line of Window at rest, Highlight's text and
    /// line while hovered, Highlight's text pressed; a selected row has Highlight's text and line, and ButtonFace under ButtonText
    /// while hovered or pressed; the bar is Highlight, ButtonText under the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes, in the black high-contrast theme.
    ///
    /// Steps:
    /// - Settle; read "a"'s and "a1"'s grounds, the looks of the group, and "a1"'s bar.
    ///
    /// Expected:
    /// - As in the summary, in the black theme's colors.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_InHighContrast_TakesTheSystemColors()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Tree(selection, made),
            Options(Appearance(ThemeVariant.HighContrast)) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeVisual a = Visual(app, RowOf(app, made["a"]).Ground);
        NodeVisual a1 = Visual(app, RowOf(app, made["a1"]).Ground);
        NodeVisual bar = Visual(app, RowOf(app, made["a1"]).Bar);

        Assert.Equal(((Paint?)Black.Window, (Color?)Black.ButtonText, (Paint?)Black.Window), (a.Background, a.Foreground, a.BorderPaint));
        Assert.Equal(
            ((Color?)Black.Highlight, (Paint?)Black.Highlight, (Color?)Black.Highlight),
            (a.States!.Group!.Hovered!.Value.Foreground, a.States.Group.Hovered.Value.BorderPaint, a.States.Group.Pressed!.Value.Foreground)
        );
        Assert.Equal(((Paint?)Black.Window, (Color?)Black.Highlight, (Paint?)Black.Highlight), (a1.Background, a1.Foreground, a1.BorderPaint));
        Assert.Equal(
            ((Paint?)Black.ButtonFace, (Color?)Black.ButtonText, (Paint?)Black.ButtonFace, (Color?)Black.ButtonText),
            (
                a1.States!.Group!.Hovered!.Value.Background,
                a1.States.Group.Hovered.Value.Foreground,
                a1.States.Group.Pressed!.Value.Background,
                a1.States.Group.Pressed.Value.Foreground
            )
        );
        Assert.Equal(LengthPercentage.Px(1), app.Tree.Nodes.GetRef(RowOf(app, made["a1"]).Ground).Layout.Style.Border.Left);
        Assert.Equal(((Paint?)Black.Highlight, (Paint?)Black.ButtonText), (bar.Background, bar.States!.Group!.Hovered!.Value.Background));
    }

    /// <summary>
    /// A disabled row is not dimmed: its text and chevron take colorNeutralForegroundDisabled on the transparent ground, the pointer
    /// changes nothing, and a selected disabled row's bar takes colorNeutralForegroundDisabled; in high contrast GrayText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree in light and in the black high-contrast theme with "a" open, "a" and "a1" disabled, and "a1" selected.
    ///
    /// Steps:
    /// - Settle; read "a"'s and "a1"'s grounds, their opacity and the looks of the group, and "a1"'s bar.
    ///
    /// Expected:
    /// - Light: colorSubtleBackground under colorNeutralForegroundDisabled, opacity 1, no hover or press; the bar
    ///   colorNeutralForegroundDisabled at opacity 1. High contrast: GrayText's text and bar.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Row_Disabled_TakesTheDisabledColors(ThemeVariant variant)
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        var options = new TreeOptions<string, string> { IsEnabled = s => s is not ("a" or "a1") };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Tree(selection, made, options),
            Options(Appearance(variant)) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        Color gray = variant == ThemeVariant.HighContrast ? Black.GrayText : c.ColorNeutralForegroundDisabled;
        RowParts a = RowOf(app, made["a"]);
        NodeVisual ground = Visual(app, a.Ground);
        NodeVisual bar = Visual(app, RowOf(app, made["a1"]).Bar);

        Assert.Equal((Color?)gray, ground.Foreground);
        Assert.Equal((Color?)gray, Visual(app, RowOf(app, made["a1"]).Ground).Foreground);
        Assert.Equal((1f, 1f), (app.Tree.Nodes.GetRef(a.Body).Visual?.Opacity ?? 1, app.Tree.Nodes.GetRef(a.Root).Visual?.Opacity ?? 1));
        Assert.Equal(((Paint?)null, (Paint?)null), (ground.States?.Group?.Hovered?.Background, ground.States?.Group?.Pressed?.Background));
        Assert.Equal(((Paint?)gray, 1f), (bar.Background, bar.Opacity));
        if (variant == ThemeVariant.Light)
        {
            Assert.Equal((Paint?)c.ColorSubtleBackground, ground.Background);
        }
    }

    /// <summary>
    /// In a tree with checks the check box of 16 is 12 into the ground after the indent, where WinUI's box of 20 is centered, the
    /// chevron 42 in and the content 68 in; the box shows the node's check, mixed for a parent with one child checked, and the
    /// selection shows as the ground and the bar. Without checks a multiple tree's box shows the selection and no bar shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light: a single tree with checks, "a" open, "a1" checked, "b" selected; then a multiple tree with no checks,
    ///   "a" open, "b" selected.
    ///
    /// Steps:
    /// - Settle; read "a"'s and "a1"'s check boxes and contents, the drawn marks, and "b"'s bar; then the same in the second tree.
    ///
    /// Expected:
    /// - The first tree: "a"'s box at (16, 8), 16 by 16, its chevron box at x 46, its content at x 72, "a1"'s box at x 32; "a"
    ///   mixed (no fill, a border of colorCompoundBrandStroke), "a1" checked (colorCompoundBrandBackground); "b"'s bar at opacity 1.
    ///   The second tree: "b"'s box checked and its bar at opacity 0, "a"'s box not checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBox_ShowsTheCheck_OrElseTheSelection()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("b");
        var options = new TreeOptions<string, string> { Checked = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1" }) };
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() => Tree(selection, made, options), Options(Light) with { Width = 400, Height = 300 })
        )
        {
            _ = app.PumpAndSettle();
            RowParts a = RowOf(app, made["a"]);
            RowParts a1 = RowOf(app, made["a1"]);

            Assert.Equal(new Rect(16, 8, 16, 16), BoxOf(app, a.Check));
            Assert.Equal((46f, 72f, 32f), (BoxOf(app, a.Glyphs).X, BoxOf(app, made["a"].Node).X, BoxOf(app, a1.Check).X));
            Assert.Equal(
                ((Paint?)c.ColorTransparentBackground, (Paint?)c.ColorCompoundBrandStroke),
                (Paint(app, a.Check), Visual(app, a.Check).BorderPaint)
            );
            Assert.Equal((Paint?)c.ColorCompoundBrandBackground, Paint(app, a1.Check));
            Assert.Equal(1f, Visual(app, RowOf(app, made["b"]).Bar).Opacity);
        }

        made.Clear();
        var multiple = new SelectionModel<string>(SelectionMode.Multiple);
        multiple.Select("b");
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Tree(multiple, made), Options(Light) with { Width = 400, Height = 300 }))
        {
            _ = app.PumpAndSettle();
            RowParts a = RowOf(app, made["a"]);
            RowParts b = RowOf(app, made["b"]);

            Assert.Equal(((Paint?)c.ColorCompoundBrandBackground, 0f), (Paint(app, b.Check), Visual(app, b.Bar).Opacity));
            Assert.Equal((Paint?)c.ColorTransparentBackground, Paint(app, a.Check));
        }
    }

    /// <summary>
    /// A disabled row's check box takes Fluent's disabled colors, checked, mixed, or not: no fill, a border of
    /// colorNeutralStrokeDisabled, a mark of colorNeutralForegroundDisabled; the pointer changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, which draws the check's glyph, light, of a single tree with checks, "a" open, "a1" checked, and
    ///   "a" and "a1" disabled, so that "a" is mixed.
    ///
    /// Steps:
    /// - Settle; read "a"'s and "a1"'s check boxes, their looks of the hover and the press, and "a1"'s drawn mark.
    ///
    /// Expected:
    /// - Both boxes colorTransparentBackground with a border of colorNeutralStrokeDisabled and no hover or press; "a1"'s mark
    ///   colorNeutralForegroundDisabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBox_OfADisabledRow_TakesTheDisabledColors()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var made = new Dictionary<string, Element>();
        var options = new TreeOptions<string, string>
        {
            Checked = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1" }),
            IsEnabled = s => s is not ("a" or "a1"),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Tree(new SelectionModel<string>(SelectionMode.Single), made, options),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        NodeVisual a = Visual(app, RowOf(app, made["a"]).Check);
        NodeVisual a1 = Visual(app, RowOf(app, made["a1"]).Check);
        var expected = ((Paint?)c.ColorTransparentBackground, (Paint?)c.ColorNeutralStrokeDisabled);

        Assert.Equal(expected, (a.Background, a.BorderPaint));
        Assert.Equal(expected, (a1.Background, a1.BorderPaint));
        Assert.Equal(((Paint?)null, (Paint?)null), (a1.States?.Group?.Hovered?.Background, a1.States?.Group?.Pressed?.BorderPaint));
        Assert.Equal(c.ColorNeutralForegroundDisabled, FluentStateGroupTests.GlyphIn(app, RowOf(app, made["a1"]).Check));
    }

    /// <summary>
    /// Pressing the chevron opens and closes a node and selects nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, light, with "a" open and nothing selected.
    ///
    /// Steps:
    /// - Click "a"'s chevron; settle; click it again; settle.
    ///
    /// Expected:
    /// - After the first click "a" is closed and shows the closed chevron; after the second it is open; nothing is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Chevron_OpensAndCloses_SelectingNothing()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        Signal<IReadOnlySet<string>> expanded = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a" });
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Tree(selection, made, expanded: expanded),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Click(24, 16);
        _ = app.PumpAndSettle();
        bool closed = !expanded.Peek().Contains("a") && Shown(app, RowOf(app, made["a"]).Closed);
        app.Pointer.Click(24, 16);
        _ = app.PumpAndSettle();

        Assert.True(closed);
        Assert.True(expanded.Peek().Contains("a"));
        Assert.Equal(0, selection.Count);
    }

    /// <summary>
    /// In each theme a row's text stands out from its ground by 4.5 to 1 or more in every state of the pointer, selected or not, a
    /// selected row's bar from its ground by 3 to 1 or more, and a check box's border from the ground by 3 to 1 or more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of a single tree with checks, "a" open, "a1" checked, "a1" selected.
    ///
    /// Steps:
    /// - Settle; for "a" and "a1", at rest, hovered, and pressed, work out the contrast of the text and of the check box's border
    ///   with the ground over the window's, and of "a1"'s bar.
    ///
    /// Expected:
    /// - Every text reaches 4.5 and every border and bar 3.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Row_EachState_TextBarAndCheckBoxStandOut(ThemeVariant variant)
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        var options = new TreeOptions<string, string> { Checked = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1" }) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Tree(selection, made, options),
            Options(Appearance(variant)) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        Color window = RootBoxVisual(app).Background!.Value.Color;
        var failures = new List<string>();
        foreach (string item in new[] { "a", "a1" })
        {
            RowParts row = RowOf(app, made[item]);
            NodeVisual ground = Visual(app, row.Ground);
            NodeVisual box = Visual(app, row.Check);
            NodeVisual bar = Visual(app, row.Bar);
            PaintStyle?[] states = [null, ground.States?.Group?.Hovered, ground.States?.Group?.Pressed];
            PaintStyle?[] bars = [null, bar.States?.Group?.Hovered, bar.States?.Group?.Pressed];
            for (int i = 0; i < states.Length; i++)
            {
                PaintStyle? state = states[i];
                Color under = Over(state?.Background?.Color ?? ground.Background!.Value.Color, window);
                Color text = state?.Foreground ?? ground.Foreground!.Value;
                double textContrast = FluentButtonContrastTests.Contrast(text, under);
                double boxContrast = Math.Max(
                    FluentButtonContrastTests.Contrast(box.BorderPaint!.Value.Color, under),
                    FluentButtonContrastTests.Contrast(Over(box.Background!.Value.Color, under), under)
                );
                double barContrast =
                    item == "a1" ? FluentButtonContrastTests.Contrast((bars[i]?.Background ?? bar.Background!.Value).Color, under) : 3;
                if (textContrast < 4.5 || boxContrast < 3 || barContrast < 3)
                {
                    failures.Add($"{item} {state}: text {textContrast:F2}, box {boxContrast:F2}, bar {barContrast:F2}");
                }
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// The app's own scroll bars win over the Fluent ones the theme gives.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, light, of 20 roots in 200 high, whose options give scroll bars always shown with a thumb of their own.
    ///
    /// Steps:
    /// - Settle.
    ///
    /// Expected:
    /// - The app's thumb was made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsScrollBarsWin()
    {
        bool thumb = false;
        var options = new TreeOptions<string, string>
        {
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
        string[] roots = [.. Enumerable.Range(0, 20).Select(i => $"r{i}")];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Named([], roots, [], new SelectionModel<string>(SelectionMode.Single), options).Height(200),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();

        Assert.True(thumb);
    }

    /// <summary>
    /// The trees in each variant match their goldens: a single tree with "Documents" open, "Reports" selected, and "Archive"
    /// disabled, and a tree with checks with "Photos" open, one of its children checked, and "Music" selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 520 by 300 with WARP in light, dark, and the black high-contrast theme.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-tree-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-tree-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-tree-high-contrast.png")]
    public async Task Trees_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        var folders = new Dictionary<string, string[]>
        {
            ["Documents"] = ["Reports", "Letters"],
            ["Reports"] = ["2026"],
            ["Archive"] = ["Old"],
            ["Pictures"] = [],
        };
        var media = new Dictionary<string, string[]>
        {
            ["Photos"] = ["Summer", "Winter"],
            ["Music"] = [],
            ["Video"] = ["Clips"],
        };
        var single = new SelectionModel<string>(SelectionMode.Single);
        single.Select("Reports");
        var checks = new SelectionModel<string>(SelectionMode.Single);
        checks.Select("Music");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Named(
                            folders,
                            ["Documents", "Archive", "Pictures"],
                            ["Documents"],
                            single,
                            new TreeOptions<string, string> { IsEnabled = s => s != "Archive" }
                        ),
                        Named(
                            media,
                            ["Photos", "Music", "Video"],
                            ["Photos"],
                            checks,
                            new TreeOptions<string, string> { Checked = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Summer" }) }
                        )
                    )
                    .Gap(8)
                    .Padding(4),
            Options(Appearance(variant)) with
            {
                Width = 520,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Element Named(
        Dictionary<string, string[]> children,
        string[] roots,
        string[] open,
        SelectionModel<string> selection,
        TreeOptions<string, string> options
    ) =>
        Fluent
            .Tree(
                Signal.Create<IReadOnlyList<string>>(roots),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(children.TryGetValue(s, out string[]? found) ? found : []),
                s => children.TryGetValue(s, out string[]? found) && found.Length > 0,
                Signal.Create<IReadOnlySet<string>>(new HashSet<string>(open)),
                selection,
                s => s,
                look => Elements.Text(() => look.Item.Get()),
                options
            )
            .Width(250)
            .Height(280);

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    private static Color Over(Color color, Color ground)
    {
        float a = color.A / 255f;
        return new Color(
            (byte)MathF.Round((color.R * a) + (ground.R * (1 - a))),
            (byte)MathF.Round((color.G * a) + (ground.G * (1 - a))),
            (byte)MathF.Round((color.B * a) + (ground.B * (1 - a)))
        );
    }

    /// <summary>
    /// The focus ring lies 1 in from the row's edges, outside the ground, so that a selected and focused row's bar stays seen
    /// (Issue #1800: WinUI's FocusVisualMargin of 1, the ground 4 in, and the bar at 4 to 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light theme; "a1" selected.
    ///
    /// Steps:
    /// - Read the row's corners, children, background, and focus-visible look, and the ground's; hit the middles of the row's left
    ///   and right edges.
    ///
    /// Expected:
    /// - The row draws the ring itself (Issue #1800, no node of its own): corners of 4 and a focus-visible inner ring of
    ///   strokeWidthThick in colorStrokeFocus2 at an inset of 1, so at (1, 1) and (1, 33), 298 by 30 with the corners 3 (WinUI's FocusRectManager: the
    ///   item's 4 less the margin); no background of the row, and the ground its only child; none on the ground; the ring's band
    ///   ends at x 3, before the ground and the bar at x 4; the rows keep their height of 32; both hits find the row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusRing_LiesOutsideTheGround_LeavingTheBarSeen()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Tree(selection, made), Options(Light) with { Width = 400, Height = 300 });
        _ = app.PumpAndSettle();
        FluentTheme t = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        RowParts first = RowOf(app, made["a"]);
        RowParts second = RowOf(app, made["a1"]);
        float thick = t.Sizes.StrokeWidths.StrokeWidthThick;

        InnerRing ring = new(t.Colors.ColorStrokeFocus2, thick, Inset: 1);
        Rect box = BoxOf(app, second.Root);
        float middle = box.Y + (box.Height / 2);

        Assert.Equal(
            (new CornerRadii(4), (InnerRing?)ring),
            (Visual(app, first.Root).Radii, Visual(app, second.Root).States!.Focus!.FocusVisible!.Value.InnerRing)
        );
        Assert.Equal(
            (second.Ground, default(NodeHandle), (Paint?)null),
            (FirstChild(app, second.Root), app.Tree.Nodes.GetRef(second.Ground).NextSibling, Visual(app, second.Root).Background)
        );
        Assert.Null(Visual(app, second.Ground).States?.Group?.Focus?.FocusVisible);
        Assert.True(box.X + ring.Inset + thick < BoxOf(app, second.Bar).X);
        Assert.Equal(32.0f, box.Height);
        Assert.Equal(
            (second.Root, second.Root),
            (
                Within(app, app.Frames.List.HitTestAt(new Vector2(box.X + 0.5f, middle)), second.Root),
                Within(app, app.Frames.List.HitTestAt(new Vector2(box.X + box.Width - 0.5f, middle)), second.Root)
            )
        );
    }

    /// <summary>
    /// A selected row that has the keyboard's focus shows its bar whole beside the focus ring, in each variant (Issue #1800).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree of 220 at the window's top left, "a1" selected, the window 4 times as large for the picture.
    ///
    /// Steps:
    /// - Press Tab, which puts the focus on the selected row, and compare the window with the golden.
    ///
    /// Expected:
    /// - The ring 1 in from the row's edges, around the ground, and the bar whole inside it.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-tree-focused-row-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-tree-focused-row-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-tree-focused-row-high-contrast.png")]
    public async Task FocusedSelectedRow_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a1");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Tree(selection, made).Width(220).Height(72),
            Options(os) with
            {
                Width = 220,
                Height = 72,
                Scale = 4,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Element Tree(
        SelectionModel<string> selection,
        Dictionary<string, Element> made,
        TreeOptions<string, string>? options = null,
        Signal<IReadOnlySet<string>>? expanded = null
    ) =>
        Fluent
            .Tree(
                Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(Children[s]),
                s => Children[s].Length > 0,
                expanded ?? Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a" }),
                selection,
                s => s,
                look => Keep(made, look.Item.Get(), Box().Width(20).Height(20)),
                options
            )
            .Width(300)
            .Height(200);

    private static Element Keep(Dictionary<string, Element> made, string key, Element element)
    {
        _ = made.TryAdd(key, element);
        return element;
    }

    // A row's parts from its content: the content's row (the body), the line of the check box, the chevron, and the body, the
    // ground, and the root; the chevron's box of the two glyphs; the bar in its place after the line.
    private static RowParts RowOf(HeadlessApp app, Element content)
    {
        NodeHandle body = Parent(app, content.Node);
        NodeHandle line = Parent(app, body);
        NodeHandle ground = Parent(app, line);
        NodeHandle first = FirstChild(app, line);
        bool hasCheck = app.Tree.Nodes.GetRef(first).NextSibling != body;
        NodeHandle check = hasCheck ? first : default;
        NodeHandle disclosure = hasCheck ? app.Tree.Nodes.GetRef(first).NextSibling : first;
        NodeHandle glyphs = FirstChild(app, disclosure);
        NodeHandle closed = FirstChild(app, glyphs);
        NodeHandle place = app.Tree.Nodes.GetRef(line).NextSibling;
        return new RowParts(
            Parent(app, ground),
            ground,
            body,
            check,
            glyphs,
            closed,
            app.Tree.Nodes.GetRef(closed).NextSibling,
            FirstChild(app, place)
        );
    }

    // The node, or row when the node lies in it.
    private static NodeHandle Within(HeadlessApp app, NodeHandle node, NodeHandle row)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (at == row)
            {
                return row;
            }
        }

        return node;
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeHandle FirstChild(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual Visual(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static Paint? Paint(HeadlessApp app, NodeHandle node) => Visual(app, node).Background;

    private static bool Shown(HeadlessApp app, NodeHandle node) => !app.Tree.Nodes.GetRef(node).Layout.Style.Hidden;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);

    private readonly record struct RowParts(
        NodeHandle Root,
        NodeHandle Ground,
        NodeHandle Body,
        NodeHandle Check,
        NodeHandle Glyphs,
        NodeHandle Closed,
        NodeHandle Open,
        NodeHandle Bar
    );
}
