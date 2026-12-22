using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent list box and grid view of row B4's PR 13a (design §13.1, "テーマ", and the owner's decisions in Issue #1095): WinUI's
// ListViewItem, ItemContainer, and ListViewHeaderItem at microsoft-ui-xaml 3f2cbed9 in Fluent 2's tokens, the high-contrast system
// colors, a drag's ground, the defaults the theme fills in, and the goldens. A list box of 300 by 200 is at the window's top left, so
// row n is at y 40 n.
public sealed class FluentListsTests
{
    // Windows' black high-contrast theme, for the goldens.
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

    /// <summary>
    /// A row is 40 high, its ground 4 in from the sides and 2 from the top and the bottom with the corners 4, and the content 12 in
    /// from the ground's start; a selected row of a single list shows a pill of 3 by 16 at the ground's start, centered, in the
    /// brand's color, and its ground is the subtle hover's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a single list of "a", "b", and "c", with "b" selected; each row's content a box of 20 by 20.
    ///
    /// Steps:
    /// - Settle; read the boxes and the paint of "a"'s and "b"'s rows, grounds, contents, and pills.
    ///
    /// Expected:
    /// - Rows of 300 by 40 at y 0 and 40; grounds at (4, 2) and (4, 42), 292 by 36, with the corners 4; "a"'s ground
    ///   colorSubtleBackground, "b"'s colorSubtleBackgroundHover; contents at x 16; the pills 3 by 16 at (4, 12) and (4, 52), "a"'s at
    ///   opacity 0 and "b"'s at 1 in colorCompoundBrandBackground; Body1's 14 on the row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_OfASingleList_HasWinUIsSizesAndThePill()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("b");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b", "c"]),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        RowParts a = RowOf(app, made["a"]);
        RowParts b = RowOf(app, made["b"]);

        Assert.Equal((new Rect(0, 0, 300, 40), new Rect(0, 40, 300, 40)), (BoxOf(app, a.Root), BoxOf(app, b.Root)));
        Assert.Equal((new Rect(4, 2, 292, 36), new Rect(4, 42, 292, 36)), (BoxOf(app, a.Ground), BoxOf(app, b.Ground)));
        Assert.Equal((16f, 16f), (BoxOf(app, made["a"].Node).X, BoxOf(app, made["b"].Node).X));
        Assert.Equal((new Rect(4, 12, 3, 16), new Rect(4, 52, 3, 16)), (BoxOf(app, a.Pill), BoxOf(app, b.Pill)));
        Assert.Equal(((Paint?)c.ColorSubtleBackground, (Paint?)c.ColorSubtleBackgroundHover), (Paint(app, a.Ground), Paint(app, b.Ground)));
        Assert.Equal((0f, 1f), (Visual(app, a.Pill).Opacity, Visual(app, b.Pill).Opacity));
        Assert.Equal((Paint?)c.ColorCompoundBrandBackground, Paint(app, b.Pill));
        Assert.Equal(new CornerRadii(4), Visual(app, a.Ground).Radii);
    }

    /// <summary>
    /// A row's ground follows WinUI's states: the subtle hover and press when not selected, the subtle press under the pointer and
    /// the subtle hover pressed when selected; the pill shortens to 10 while pressed; the focus ring is the ground's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes.
    ///
    /// Steps:
    /// - Read the looks the rows' state group lays over "a"'s and "b"'s grounds and "b"'s pill.
    ///
    /// Expected:
    /// - "a": colorSubtleBackgroundHover and colorSubtleBackgroundPressed; "b": colorSubtleBackgroundPressed and
    ///   colorSubtleBackgroundHover; the pill's pressed transform scales y by 10 / 16; a focus-visible inner ring on the grounds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_States_FollowWinUI()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("b");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b", "c"]),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        GroupStyles a = Visual(app, RowOf(app, made["a"]).Ground).States!.Group!;
        GroupStyles b = Visual(app, RowOf(app, made["b"]).Ground).States!.Group!;
        GroupStyles pill = Visual(app, RowOf(app, made["b"]).Pill).States!.Group!;

        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundHover, (Paint?)c.ColorSubtleBackgroundPressed),
            (a.Hovered!.Value.Background, a.Pressed!.Value.Background)
        );
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundPressed, (Paint?)c.ColorSubtleBackgroundHover),
            (b.Hovered!.Value.Background, b.Pressed!.Value.Background)
        );
        Assert.Equal(Matrix3x2.CreateScale(1, 10f / 16), pill.Pressed!.Value.Transform);
        Assert.NotNull(a.Focus!.FocusVisible!.Value.InnerRing);
    }

    /// <summary>
    /// In high contrast a row's ground is Window at rest and Highlight while hovered, pressed, or selected, with HighlightText on
    /// it; the pill is HighlightText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes, in the black high-contrast theme.
    ///
    /// Steps:
    /// - Settle; read "a"'s and "b"'s grounds, their text, the looks of the group, and "b"'s pill.
    ///
    /// Expected:
    /// - "a": Window under WindowText, Highlight under HighlightText while hovered and pressed; "b": Highlight under HighlightText,
    ///   and so while hovered; the pill HighlightText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_InHighContrast_TakesTheSystemColors()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("b");
        SystemAppearance os = new(ColorScheme.Dark, true, null, Black);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b", "c"]),
            Options(os) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeVisual a = Visual(app, RowOf(app, made["a"]).Ground);
        NodeVisual b = Visual(app, RowOf(app, made["b"]).Ground);

        Assert.Equal(((Paint?)Black.Window, (Color?)Black.WindowText), (a.Background, a.Foreground));
        Assert.Equal(
            ((Paint?)Black.Highlight, (Color?)Black.HighlightText, (Paint?)Black.Highlight),
            (a.States!.Group!.Hovered!.Value.Background, a.States.Group.Hovered.Value.Foreground, a.States.Group.Pressed!.Value.Background)
        );
        Assert.Equal(((Paint?)Black.Highlight, (Color?)Black.HighlightText), (b.Background, b.Foreground));
        Assert.Equal((Paint?)Black.Highlight, b.States!.Group!.Hovered!.Value.Background);
        Assert.Equal((Paint?)Black.HighlightText, Paint(app, RowOf(app, made["b"]).Pill));
    }

    /// <summary>
    /// A row that cannot be chosen dims its content to 0.3 and not its ground, and its pill takes the disabled color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a single list of "a" and "b", "b" disabled and selected.
    ///
    /// Steps:
    /// - Settle; read the opacity of "a"'s and "b"'s content holders and grounds, and "b"'s pill.
    ///
    /// Expected:
    /// - The holders at 1 and 0.3, the grounds at 1; "b"'s pill colorNeutralForegroundDisabled at opacity 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_Disabled_DimsItsContentOnly()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("b");
        var options = new ListBoxOptions<string, string> { IsEnabled = s => s != "b" };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b"], options),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        RowParts a = RowOf(app, made["a"]);
        RowParts b = RowOf(app, made["b"]);

        Assert.Equal((1f, 0.3f), (Visual(app, a.Body).Opacity, Visual(app, b.Body).Opacity));
        Assert.Equal((1f, 1f), (Visual(app, a.Ground).Opacity, Visual(app, b.Ground).Opacity));
        Assert.Equal(((Paint?)c.ColorNeutralForegroundDisabled, 1f), (Paint(app, b.Pill), Visual(app, b.Pill).Opacity));
    }

    /// <summary>
    /// A row a drag moves takes the pressed ground, which the pointer keeps, and gives it back when the drag ends; the other rows slide
    /// over the theme's 200 ms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an extended list of "a" to "e" with a handler of moves that records the request.
    ///
    /// Steps:
    /// - Press on "b" (y 60), move to y 70 and to y 150; settle; read "b"'s and "c"'s grounds and their hovered looks, and "c"'s
    ///   transition. Press Esc; release; settle; read "b"'s ground.
    ///
    /// Expected:
    /// - "b": colorSubtleBackgroundPressed, also while hovered; "c": colorSubtleBackground; "c"'s row follows its transform; after
    ///   Esc "b", which the press selected, has the selected ground, colorSubtleBackgroundHover.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_Moving_TakesThePressedGround()
    {
        var made = new Dictionary<string, Element>();
        var moves = new List<string>();
        var selection = new SelectionModel<string>(SelectionMode.Extended);
        var options = new ListBoxOptions<string, string> { OnMove = (keys, _) => moves.Add(string.Join(' ', keys)) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b", "c", "d", "e"], options),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;

        app.Pointer.Move(50, 60);
        app.Pointer.Down();
        app.Pointer.Move(50, 70);
        app.Pointer.Move(50, 150);
        _ = app.PumpAndSettle();
        NodeVisual b = Visual(app, RowOf(app, made["b"]).Ground);
        NodeVisual other = Visual(app, RowOf(app, made["c"]).Ground);
        (Paint?, Paint?, Paint?) dragging = (b.Background, b.States!.Group!.Hovered!.Value.Background, other.Background);
        bool slides = Visual(app, RowOf(app, made["c"]).Root).Transitions is not null;
        _ = app.Keyboard.Press(Key.Escape);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(((Paint?)c.ColorSubtleBackgroundPressed, (Paint?)c.ColorSubtleBackgroundPressed, (Paint?)c.ColorSubtleBackground), dragging);
        Assert.True(slides);
        Assert.Equal((Paint?)c.ColorSubtleBackgroundHover, Visual(app, RowOf(app, made["b"]).Ground).Background);
        Assert.Empty(moves);
    }

    /// <summary>
    /// A multiple list shows no pill and a check box of 16 at the row's start, 12 before the content, checked on a selected row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a multiple list of "a" and "b", "b" selected.
    ///
    /// Steps:
    /// - Settle; read the check boxes, the contents, and "b"'s pill.
    ///
    /// Expected:
    /// - Boxes of 16 at (16, 12) and (16, 52); contents at x 44; "a"'s box with no fill and a border of colorNeutralStrokeAccessible,
    ///   "b"'s on colorCompoundBrandBackground; "b"'s pill at opacity 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_OfAMultipleList_ShowsACheckBoxAtItsStart()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        selection.Select("b");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b"]),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle a = FirstChild(app, RowOf(app, made["a"]).Body);
        NodeHandle b = FirstChild(app, RowOf(app, made["b"]).Body);

        Assert.Equal((new Rect(16, 12, 16, 16), new Rect(16, 52, 16, 16)), (BoxOf(app, a), BoxOf(app, b)));
        Assert.Equal(44f, BoxOf(app, made["a"].Node).X);
        Assert.Equal(((Paint?)c.ColorTransparentBackground, (Paint?)c.ColorNeutralStrokeAccessible), (Paint(app, a), Visual(app, a).BorderPaint));
        Assert.Equal((Paint?)c.ColorCompoundBrandBackground, Paint(app, b));
        Assert.Equal(0f, Visual(app, RowOf(app, made["b"]).Pill).Opacity);
    }

    /// <summary>
    /// A group's header is at least 44 high, in subtitle2, on the list's ground, over a divider of colorNeutralStroke2 8 under its
    /// content and 4 above the next row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a single list in two groups of two items, each header's content a box of 20 high.
    ///
    /// Steps:
    /// - Settle; read the first header, its divider, and the first row.
    ///
    /// Expected:
    /// - The header at (0, 0), 300 by 44, colorNeutralBackground1, a font of 16 and 22; its content at (12, 8); the divider of 276 by 1
    ///   at (12, 36), colorNeutralStroke2; the first row at y 48.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Header_HasWinUIsSizes_OnTheListsGround()
    {
        var made = new Dictionary<string, Element>();
        var headers = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .ListBox(
                        Signal.Create<IReadOnlyList<string>>(["a1", "a2", "b1", "b2"]),
                        s => s,
                        selection,
                        look => Keep(made, look.Item.Get(), Box().Width(20).Height(20)),
                        s => s[..1],
                        g => Keep(headers, g, Box().Width(20).Height(20))
                    )
                    .Width(300)
                    .Height(200),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle header = Parent(app, headers["a"].Node);
        NodeHandle divider = app.Tree.Nodes.GetRef(headers["a"].Node).NextSibling;
        NodeVisual look = Visual(app, header);

        Assert.Equal(new Rect(0, 0, 300, 44), BoxOf(app, header));
        Assert.Equal((12f, 8f), (BoxOf(app, headers["a"].Node).X, BoxOf(app, headers["a"].Node).Y));
        Assert.Equal(new Rect(12, 36, 276, 1), BoxOf(app, divider));
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorNeutralStroke2), (look.Background, Paint(app, divider)));
        Assert.Equal(48f, BoxOf(app, RowOf(app, made["a1"]).Root).Y);
    }

    /// <summary>
    /// The theme fills the options the app left: Fluent's scroll bars, a slide of 200 ms on Fluent's easy-ease curve, and the rubber
    /// band's look; the app's own values win.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an extended list with no options, and one whose options give a slide of 50 ms, linear.
    ///
    /// Steps:
    /// - Drag "b" of each to the end of the list; settle; read "c"'s transform transitions; press Esc; release; settle. Then press
    ///   on the first list's padding below its rows and drag; read the band.
    ///
    /// Expected:
    /// - The first list's rows follow over 200 ms on (0.33, 0, 0.67, 1), the second's over 50 ms; the band has a border of 1 of
    ///   colorBrandStroke1 over colorBrandBackground at 20 %.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheThemeFillsWhatTheAppLeft()
    {
        var first = new Dictionary<string, Element>();
        var second = new Dictionary<string, Element>();
        var one = new SelectionModel<string>(SelectionMode.Extended);
        var two = new SelectionModel<string>(SelectionMode.Extended);
        var moving = new ListBoxOptions<string, string> { OnMove = (_, _) => { } };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    List(one, first, ["a", "b", "c"], moving).Height(200).Width(150),
                    List(
                            two,
                            second,
                            ["a", "b", "c"],
                            moving with
                            {
                                MoveTransition = new MoveTransition(TimeSpan.FromMilliseconds(50), Curve.Linear),
                            }
                        )
                        .Height(200)
                        .Width(150)
                ),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;

        Assert.Equal(TimeSpan.FromMilliseconds(200), DragAndReadSlide(app, 50, first["c"]));
        Assert.Equal(TimeSpan.FromMilliseconds(50), DragAndReadSlide(app, 200, second["c"]));

        app.Pointer.Move(50, 180);
        app.Pointer.Down();
        app.Pointer.Move(60, 170);
        app.Pointer.Move(70, 20);
        _ = app.PumpAndSettle();
        NodeVisual band = Visual(app, BandOf(app, app.RootNode, c.ColorBrandStroke1));
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        Color brand = c.ColorBrandBackground;

        Assert.Equal(((Paint?)c.ColorBrandStroke1, (Paint?)(brand with { A = 51 })), (band.BorderPaint, band.Background));
    }

    /// <summary>
    /// A tile has the corners 4; a selected tile a frame of 3 in the brand's color and a line of colorNeutralBackground1 2 in from
    /// its edge; the fill over a tile is the subtle hover and press; a multiple grid's check box of 16 is 4 from the right and 2 above
    /// the top, on colorNeutralBackground1 while not checked; a disabled tile is at 0.3 and hides its frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a multiple grid of 3 columns of tiles of 80, "a", "b", and "c", with "a" and "c" selected and "c"
    ///   disabled; each tile's content a box.
    ///
    /// Steps:
    /// - Settle; read each tile's frame, fill, and check box, and "c"'s disabled look.
    ///
    /// Expected:
    /// - "a"'s frame visible with colorCompoundBrandBackground, its fill at 2 in with a line of colorNeutralBackground1; "b"'s frame
    ///   hidden and its fill at 0 with no line; the fill's hovered and pressed colorSubtleBackgroundHover and Pressed; "b"'s check box
    ///   at (60, -2) of 16, on colorNeutralBackground1, "a"'s on colorCompoundBrandBackground; "c"'s frame hidden and the tile's
    ///   disabled opacity 0.3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tile_HasItemContainersLook()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        selection.Select("a");
        selection.Select("c");
        var options = new ListBoxOptions<string, string> { IsEnabled = s => s != "c" };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(selection, made, ["a", "b", "c"], options),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        TileParts a = TileOf(app, made["a"]);
        TileParts b = TileOf(app, made["b"]);
        TileParts off = TileOf(app, made["c"]);
        Rect tile = BoxOf(app, b.Root);

        Assert.Equal((Visibility.Visible, (Paint?)c.ColorCompoundBrandBackground), (Shown(app, a.Frame), Visual(app, a.Frame).BorderPaint));
        Assert.Equal((Visibility.Hidden, Visibility.Hidden), (Shown(app, b.Frame), Shown(app, off.Frame)));
        Assert.Equal(BoxOf(app, a.Root).X + 2, BoxOf(app, a.Fill).X);
        Assert.Equal(tile.X, BoxOf(app, b.Fill).X);
        Assert.Equal(
            ((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorTransparentBackground),
            (Visual(app, a.Fill).BorderPaint, Visual(app, b.Fill).BorderPaint)
        );
        GroupStyles fill = Visual(app, b.Fill).States!.Group!;
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundHover, (Paint?)c.ColorSubtleBackgroundPressed),
            (fill.Hovered!.Value.Background, fill.Pressed!.Value.Background)
        );
        Assert.Equal(new Rect(tile.X + tile.Width - 20, tile.Y - 2, 16, 16), BoxOf(app, b.Check));
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorCompoundBrandBackground), (Paint(app, b.Check), Paint(app, a.Check)));
        Assert.Equal(0.3f, Visual(app, off.Root).States!.Disabled!.Value.Opacity);
    }

    /// <summary>
    /// In high contrast a tile's fill is clear, with a line of Highlight while hovered and pressed; a selected tile's frame is Highlight
    /// with a line of HighlightText inside; the check box is on ButtonFace.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the tile's look, in the black high-contrast theme, with nothing disabled.
    ///
    /// Steps:
    /// - Settle; read "a"'s and "b"'s frames, fills, and check boxes.
    ///
    /// Expected:
    /// - "a"'s frame Highlight and its line HighlightText; "b"'s fill clear, its hovered and pressed lines Highlight; "b"'s check box
    ///   on ButtonFace.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tile_InHighContrast_TakesTheSystemColors()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        selection.Select("a");
        SystemAppearance os = new(ColorScheme.Dark, true, null, Black);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(selection, made, ["a", "b", "c"]),
            Options(os) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        TileParts a = TileOf(app, made["a"]);
        TileParts b = TileOf(app, made["b"]);
        GroupStyles fill = Visual(app, b.Fill).States!.Group!;

        Assert.Equal(((Paint?)Black.Highlight, (Paint?)Black.HighlightText), (Visual(app, a.Frame).BorderPaint, Visual(app, a.Fill).BorderPaint));
        Assert.Equal((Paint?)default(Color), Paint(app, b.Fill));
        Assert.Equal(((Paint?)Black.Highlight, (Paint?)Black.Highlight), (fill.Hovered!.Value.BorderPaint, fill.Pressed!.Value.BorderPaint));
        Assert.Equal((Paint?)Black.ButtonFace, Paint(app, b.Check));
    }

    /// <summary>
    /// The border of a tile's check box that is not checked stands out from its ground by 3 to 1 or more in light, dark, and high
    /// contrast (WCAG 2.2's 1.4.11 for the parts of a control).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid of "a" and "b", nothing selected, in each variant.
    ///
    /// Steps:
    /// - Settle; read "a"'s check box's border and ground; work out their contrast.
    ///
    /// Expected:
    /// - 3 or more in each.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task TileCheck_NotChecked_ItsBorderStandsOutFromItsGround(ThemeVariant variant)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(new SelectionModel<string>(SelectionMode.Multiple), made, ["a", "b"]),
            Options(os) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeVisual check = Visual(app, TileOf(app, made["a"]).Check);

        Assert.True(FluentButtonContrastTests.Contrast(check.BorderPaint!.Value.Color, check.Background!.Value.Color) >= 3);
    }

    /// <summary>
    /// The list box and the grid view match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 720 x 420 with WARP: a single list of five rows of text, "Inbox" selected and "Archive" disabled; a
    ///   multiple list of three rows, "Photos" selected; a single list in two groups, "Sent" selected; and a multiple grid of three
    ///   columns of tiles of 96, a dark picture (a box of 96 high of #202020 with a lighter band), a light one (#E0E0E0, 96 high), and three of text,
    ///   the first and the third selected and the fifth disabled. The OS's appearance is light, dark, or Windows' black
    ///   high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Settle; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-lists-light.png, fluent-lists-dark.png, or fluent-lists-high-contrast.png; the check box's border
    ///   shows on the dark picture's tile in each.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-lists-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-lists-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-lists-high-contrast.png")]
    public async Task Lists_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var single = new SelectionModel<string>(SelectionMode.Single);
        single.Select("Inbox");
        var multiple = new SelectionModel<string>(SelectionMode.Multiple);
        multiple.Select("Photos");
        var grouped = new SelectionModel<string>(SelectionMode.Single);
        grouped.Select("Sent");
        var tiles = new SelectionModel<string>(SelectionMode.Multiple);
        tiles.Select("Dark");
        tiles.Select("Three");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Column(
                                Fluent
                                    .ListBox(
                                        Items(["Inbox", "Drafts", "Archive", "Junk", "Notes"]),
                                        s => s,
                                        single,
                                        Label,
                                        new ListBoxOptions<string, string> { IsEnabled = s => s != "Archive" }
                                    )
                                    .Width(220)
                                    .Height(200),
                                Fluent.ListBox(Items(["Music", "Photos", "Video"]), s => s, multiple, Label).Width(220).Height(120)
                            )
                            .Gap(8),
                        Fluent
                            .ListBox(
                                Items(["Mail", "Sent", "Files", "Shared"]),
                                s => s,
                                grouped,
                                Label,
                                s => s is "Mail" or "Sent" ? "Mail" : "Files",
                                g => Elements.Text(g)
                            )
                            .Width(200)
                            .Height(328),
                        Fluent
                            .GridView(
                                Items(["Dark", "Light", "Three", "Four", "Five"]),
                                s => s,
                                tiles,
                                look => Picture(look.Item.Get()),
                                new TileLayout
                                {
                                    Columns = 3,
                                    TileExtent = 96,
                                    MainSpacing = 4,
                                    CrossSpacing = 4,
                                },
                                new ListBoxOptions<string, string> { IsEnabled = s => s != "Five" }
                            )
                            .Width(300)
                            .Height(220)
                    )
                    .Gap(8)
                    .Padding(4),
            Options(os) with
            {
                Width = 720,
                Height = 420,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Signal<IReadOnlyList<string>> Items(string[] names) => Signal.Create<IReadOnlyList<string>>(names);

    private static Element Label(ListRowLook<string> look) => Elements.Text(() => look.Item.Get());

    // A tile's content: a dark or a light picture, made of boxes, or the item's text.
    private static Element Picture(string item) =>
        item switch
        {
            "Dark" => Column(Box().Height(40), Box().Height(16).Background(Fill(0x5A6B7C))).Height(96).Background(Fill(0x202020)),
            "Light" => Box().Height(96).Background(Fill(0xE0E0E0)),
            _ => Column(Elements.Text(item)).Padding(8),
        };

    private static Element List(
        SelectionModel<string> selection,
        Dictionary<string, Element> made,
        string[] items,
        ListBoxOptions<string, string>? options = null
    ) =>
        Fluent
            .ListBox(Items(items), s => s, selection, look => Keep(made, look.Item.Get(), Box().Width(20).Height(20)), options)
            .Width(300)
            .Height(200);

    private static Element Grid(
        SelectionModel<string> selection,
        Dictionary<string, Element> made,
        string[] items,
        ListBoxOptions<string, string>? options = null
    ) =>
        Fluent
            .GridView(
                Items(items),
                s => s,
                selection,
                look => Keep(made, look.Item.Get(), Box()),
                new TileLayout { Columns = 3, TileExtent = 80 },
                options
            )
            .Width(300)
            .Height(200);

    // Keeps the first content made for a key: a drag makes another for its preview, which goes when the drag ends.
    private static Element Keep(Dictionary<string, Element> made, string key, Element element)
    {
        _ = made.TryAdd(key, element);
        return element;
    }

    // Drags "b" of the list whose rows start at x to the list's end, reads the transform transition's duration of a row, and
    // cancels.
    private static TimeSpan DragAndReadSlide(HeadlessApp app, int x, Element row)
    {
        app.Pointer.Move(x, 60);
        app.Pointer.Down();
        app.Pointer.Move(x, 70);
        app.Pointer.Move(x, 115);
        _ = app.PumpAndSettle();
        NodeHandle root = Parent(app, Parent(app, Parent(app, row.Node)));
        TimeSpan duration = Visual(app, root).Transitions!.TransformDuration;
        _ = app.Keyboard.Press(Key.Escape);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        return duration;
    }

    // The rubber band: the node under the window's root, at any depth, that draws its border in the color given.
    private static NodeHandle BandOf(HeadlessApp app, NodeHandle under, Paint frame)
    {
        for (NodeHandle child = FirstChild(app, under); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (app.Tree.Nodes.GetRef(child).Visual?.BorderPaint == frame)
            {
                return child;
            }

            if (BandOf(app, child, frame) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    private static RowParts RowOf(HeadlessApp app, Element content)
    {
        NodeHandle body = Parent(app, content.Node);
        NodeHandle ground = Parent(app, body);
        NodeHandle place = app.Tree.Nodes.GetRef(body).NextSibling;
        return new RowParts(Parent(app, ground), ground, body, FirstChild(app, place));
    }

    private static TileParts TileOf(HeadlessApp app, Element content)
    {
        NodeHandle frame = app.Tree.Nodes.GetRef(content.Node).NextSibling;
        NodeHandle fill = app.Tree.Nodes.GetRef(frame).NextSibling;
        return new TileParts(Parent(app, content.Node), frame, fill, app.Tree.Nodes.GetRef(fill).NextSibling);
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeHandle FirstChild(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual Visual(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static Paint? Paint(HeadlessApp app, NodeHandle node) => Visual(app, node).Background;

    private static Visibility Shown(HeadlessApp app, NodeHandle node) =>
        app.Tree.Nodes.GetRef(node).Input?.Invisible ?? false ? Visibility.Hidden : Visibility.Visible;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);

    private readonly record struct RowParts(NodeHandle Root, NodeHandle Ground, NodeHandle Body, NodeHandle Pill);

    private readonly record struct TileParts(NodeHandle Root, NodeHandle Frame, NodeHandle Fill, NodeHandle Check);
}
