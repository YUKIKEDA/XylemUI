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
        Assert.NotNull(Visual(app, RowOf(app, made["a"]).Root).States!.Focus!.FocusVisible!.Value.InnerRing);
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
    /// In high contrast the pill of a row that cannot be chosen is GrayText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, in the black high-contrast theme, of a single list of "a" and "b", "b" disabled and selected.
    ///
    /// Steps:
    /// - Settle; read "b"'s pill.
    ///
    /// Expected:
    /// - GrayText at opacity 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_DisabledInHighContrast_HasAGrayTextPill()
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("b");
        var options = new ListBoxOptions<string, string> { IsEnabled = s => s != "b" };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b"], options),
            Options(Appearance(ThemeVariant.HighContrast)) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        RowParts b = RowOf(app, made["b"]);

        Assert.Equal(((Paint?)Black.GrayText, 1f), (Paint(app, b.Pill), Visual(app, b.Pill).Opacity));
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
    /// In high contrast a row and a tile that a drag moves while not selected take the moving look: the row HighlightText on the
    /// Highlight ground, the tile a line of Highlight.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, in the black high-contrast theme, of a multiple list of "a" to "e" and a multiple grid of "a" to "c", "b"
    ///   selected in the list and "a" in the grid, each with a handler of moves.
    ///
    /// Steps:
    /// - In the list, press on "b" (y 60), which takes it out of the selection, move to y 70 and to y 150; settle; read whether
    ///   "b" is selected and its row's ground and text. Press Esc; release.
    /// - In the grid, press on "a"'s middle, which takes it out of the selection, and drag it past "c"; settle; read whether "a" is
    ///   selected and its tile's line. Press Esc; release.
    ///
    /// Expected:
    /// - Neither is selected while it moves; the row is Highlight with HighlightText, the tile's line Highlight.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OfAnUnselectedRowAndTile_InHighContrast_TakesTheMovingLook()
    {
        SystemAppearance os = Appearance(ThemeVariant.HighContrast);
        var made = new Dictionary<string, Element>();
        var rows = new SelectionModel<string>(SelectionMode.Multiple);
        rows.Select("b");
        var options = new ListBoxOptions<string, string> { OnMove = (_, _) => { } };
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => List(rows, made, ["a", "b", "c", "d", "e"], options),
                Options(os) with
                {
                    Width = 400,
                    Height = 300,
                }
            )
        )
        {
            _ = app.PumpAndSettle();
            app.Pointer.Move(50, 60);
            app.Pointer.Down();
            app.Pointer.Move(50, 70);
            app.Pointer.Move(50, 150);
            _ = app.PumpAndSettle();
            NodeVisual b = Visual(app, RowOf(app, made["b"]).Ground);
            (bool, Paint?, Color?) row = (rows.IsSelected("b"), b.Background, b.Foreground);
            _ = app.Keyboard.Press(Key.Escape);
            app.Pointer.Up();
            _ = app.PumpAndSettle();

            Assert.Equal((false, (Paint?)Black.Highlight, (Color?)Black.HighlightText), row);
        }

        var tiles = new SelectionModel<string>(SelectionMode.Multiple);
        tiles.Select("a");
        made.Clear();
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Grid(tiles, made, ["a", "b", "c"], options),
                Options(os) with
                {
                    Width = 400,
                    Height = 300,
                }
            )
        )
        {
            _ = app.PumpAndSettle();
            Rect a = BoxOf(app, TileOf(app, made["a"]).Root);
            Rect c = BoxOf(app, TileOf(app, made["c"]).Root);
            app.Pointer.Move((int)a.X + 40, (int)a.Y + 40);
            app.Pointer.Down();
            app.Pointer.Move((int)a.X + 50, (int)a.Y + 40);
            app.Pointer.Move((int)(c.X + c.Width) - 10, (int)c.Y + 40);
            _ = app.PumpAndSettle();
            (bool, Paint?) tile = (tiles.IsSelected("a"), Visual(app, TileOf(app, made["a"]).Fill).BorderPaint);
            _ = app.Keyboard.Press(Key.Escape);
            app.Pointer.Up();
            _ = app.PumpAndSettle();

            Assert.Equal((false, (Paint?)Black.Highlight), tile);
        }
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
    /// its edge; the fill over a tile is the subtle hover and press; a multiple grid's check box of 16 is 4 from the right and the top, on colorNeutralBackground1 while not checked; a disabled tile is at 0.3 and hides its frame.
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
    ///   4 from the tile's right and top, of 16, on colorNeutralBackground1, "a"'s on colorCompoundBrandBackground; "c"'s frame
    ///   hidden and the tile's disabled opacity 0.3.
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
        Assert.Equal(new Rect(tile.X + tile.Width - 20, tile.Y + 4, 16, 16), BoxOf(app, b.Check));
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
    /// A tile clips its content to its rounded corners, selected or not, as WinUI's ItemContainer does: a corner's pixel shows the
    /// window's ground, not the content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, light and dark, of a single grid of "a" and "b", "a" selected, whose content fills its tile with
    ///   #E0E0E0 (an opaque picture with square corners).
    ///
    /// Steps:
    /// - Settle; read the pixels at the four corners of both tiles.
    ///
    /// Expected:
    /// - Every pixel is the window's ground.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    public async Task Tile_ClipsItsContentToItsCorners(ThemeVariant variant)
    {
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Single);
        selection.Select("a");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .GridView(
                        Items(["a", "b"]),
                        s => s,
                        selection,
                        look => Keep(made, look.Item.Get(), Box().Height(80).Background(Fill(0xE0E0E0))),
                        new TileLayout { Columns = 3, TileExtent = 80 }
                    )
                    .Width(300)
                    .Height(200),
            Options(Appearance(variant)) with
            {
                Width = 400,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Color window = RootBoxVisual(app).Background!.Value.Color;
        Color[] pixels = app.Capture(out int width, out _);
        var corners = new List<(string Where, Color Pixel)>();
        foreach (string item in new[] { "a", "b" })
        {
            Rect tile = BoxOf(app, TileOf(app, made[item]).Root);
            int left = (int)tile.X;
            int top = (int)tile.Y;
            int right = (int)(tile.X + tile.Width) - 1;
            int bottom = (int)(tile.Y + tile.Height) - 1;
            foreach ((int x, int y) in new[] { (left, top), (right, top), (left, bottom), (right, bottom) })
            {
                corners.Add(($"{item} ({x}, {y})", pixels[(y * width) + x]));
            }
        }

        Assert.All(corners, c => Assert.True(c.Pixel == window, $"{c.Where}: {c.Pixel}"));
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
    /// In each theme and in each state of a row (at rest, hovered, pressed, selected and each of these, and moved by a drag), the
    /// text stands out from the row's ground by 4.5 to 1 or more and the check box from it by 3 to 1 or more, by its border or its
    /// fill; a checked box's mark stands out from the box by 3 to 1 or more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, which draws the check's glyph, of a multiple list of "a" to "e", "b" selected, with a handler of
    ///   moves; the window's ground under the list.
    ///
    /// Steps:
    /// - Press on "d" (y 140), move to y 150 and to y 30, so that "d" moves; settle. For "a", "b", and "d", read the ground and the
    ///   text at rest, under the pointer, and pressed (the looks of the rows' state group laid over the row's), and the check box's
    ///   ground, border, and mark; work out the contrasts. Press Esc; release.
    ///
    /// Expected:
    /// - Every contrast reaches its least; in high contrast the moving row's text is HighlightText on Highlight.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Row_EachState_TextAndCheckBoxStandOut(ThemeVariant variant)
    {
        SystemAppearance os = Appearance(variant);
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        selection.Select("b");
        var options = new ListBoxOptions<string, string> { OnMove = (_, _) => { } };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(selection, made, ["a", "b", "c", "d", "e"], options),
            Options(os) with
            {
                Width = 400,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Color window = RootBoxVisual(app).Background!.Value.Color;
        app.Pointer.Move(50, 140);
        app.Pointer.Down();
        app.Pointer.Move(50, 150);
        app.Pointer.Move(50, 30);
        _ = app.PumpAndSettle();
        var failures = new List<string>();
        foreach (string item in new[] { "a", "b", "d" })
        {
            RowParts row = RowOf(app, made[item]);
            NodeVisual ground = Visual(app, row.Ground);
            NodeVisual box = Visual(app, FirstChild(app, row.Body));
            PaintStyle?[] states = [null, ground.States?.Group?.Hovered, ground.States?.Group?.Pressed];
            foreach (PaintStyle? state in states)
            {
                Color under = Over(state?.Background?.Color ?? ground.Background!.Value.Color, window);
                Color text = state?.Foreground ?? ground.Foreground!.Value;
                Color fill = Over(box.Background!.Value.Color, under);
                double textContrast = FluentButtonContrastTests.Contrast(text, under);
                double boxContrast = Math.Max(
                    FluentButtonContrastTests.Contrast(box.BorderPaint!.Value.Color, under),
                    FluentButtonContrastTests.Contrast(fill, under)
                );
                if (textContrast < 4.5 || boxContrast < 3)
                {
                    failures.Add($"{item} {state}: text {textContrast:F2}, box {boxContrast:F2}");
                }
            }
        }

        Color mark = MarkOf(app, made["b"]);
        Color checkedFill = Over(Paint(app, FirstChild(app, RowOf(app, made["b"]).Body))!.Value.Color, window);
        NodeVisual moving = Visual(app, RowOf(app, made["d"]).Ground);
        (Paint?, Color?) movingLook = (moving.Background, moving.Foreground);
        _ = app.Keyboard.Press(Key.Escape);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Empty(failures);
        Assert.True(FluentButtonContrastTests.Contrast(mark, checkedFill) >= 3);
        if (variant == ThemeVariant.HighContrast)
        {
            Assert.Equal(((Paint?)Black.Highlight, (Color?)Black.HighlightText), movingLook);
        }
    }

    /// <summary>
    /// In each theme a selected tile's frame stands out from the window's ground and its inner line from the frame by 3 to 1 or
    /// more, also on a tile that a drag moves; the hover and the press are WinUI's subtle fills, and in high contrast lines of
    /// Highlight that stand out from the window's ground by 3 to 1 or more; the check box's border or fill stands out from the
    /// ground under it, and a checked box's mark from the box, by 3 to 1 or more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, which draws the check's glyph, of a multiple grid of "a" to "c", "a" selected, with a handler of
    ///   moves.
    ///
    /// Steps:
    /// - Press on "c", which selects it, and drag it before "a"; settle; read the frames and inner lines of "a" and of the moving
    ///   "c", "b"'s looks of the hover and the press, and the check boxes of "a" and "b"; work out the contrasts. Press Esc;
    ///   release.
    ///
    /// Expected:
    /// - Every contrast reaches 3; the moving "c" shows the frame and the inner line of "a"; the hover and the press are
    ///   colorSubtleBackgroundHover and colorSubtleBackgroundPressed, in high contrast lines of Highlight.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Tile_EachState_FrameAndCheckBoxStandOut(ThemeVariant variant)
    {
        SystemAppearance os = Appearance(variant);
        bool contrast = variant == ThemeVariant.HighContrast;
        FluentColors colors = FluentTheme.Create(variant, Density.Standard, null, contrast ? Black : null).Colors;
        var made = new Dictionary<string, Element>();
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        selection.Select("a");
        var options = new ListBoxOptions<string, string> { OnMove = (_, _) => { } };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(selection, made, ["a", "b", "c"], options),
            Options(os) with
            {
                Width = 400,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Color window = RootBoxVisual(app).Background!.Value.Color;
        Rect c = BoxOf(app, TileOf(app, made["c"]).Root);
        app.Pointer.Move((int)c.X + 40, (int)c.Y + 40);
        app.Pointer.Down();
        app.Pointer.Move((int)c.X + 30, (int)c.Y + 40);
        app.Pointer.Move(10, (int)c.Y + 40);
        _ = app.PumpAndSettle();
        TileParts a = TileOf(app, made["a"]);
        TileParts b = TileOf(app, made["b"]);
        TileParts moved = TileOf(app, made["c"]);
        (Paint? Frame, Paint? Inner) still = (Visual(app, a.Frame).BorderPaint, Visual(app, a.Fill).BorderPaint);
        (Paint? Frame, Paint? Inner) moving = (Visual(app, moved.Frame).BorderPaint, Visual(app, moved.Fill).BorderPaint);
        GroupStyles hover = Visual(app, b.Fill).States!.Group!;
        NodeVisual open = Visual(app, b.Check);
        NodeVisual shut = Visual(app, a.Check);
        Color mark = MarkOf(app, made["a"], tile: true);
        _ = app.Keyboard.Press(Key.Escape);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Color frame = still.Frame!.Value.Color;
        Assert.True(FluentButtonContrastTests.Contrast(frame, window) >= 3);
        Assert.True(FluentButtonContrastTests.Contrast(still.Inner!.Value.Color, frame) >= 3);
        Assert.Equal(still, moving);
        if (contrast)
        {
            Assert.Equal(((Paint?)Black.Highlight, (Paint?)Black.Highlight), (hover.Hovered!.Value.BorderPaint, hover.Pressed!.Value.BorderPaint));
            Assert.True(FluentButtonContrastTests.Contrast(Black.Highlight, window) >= 3);
        }
        else
        {
            Assert.Equal(
                ((Paint?)colors.ColorSubtleBackgroundHover, (Paint?)colors.ColorSubtleBackgroundPressed),
                (hover.Hovered!.Value.Background, hover.Pressed!.Value.Background)
            );
        }

        // The box's ground is opaque, so the box is judged against the window's ground that lies around it.
        Color fill = Over(open.Background!.Value.Color, window);
        Assert.True(
            FluentButtonContrastTests.Contrast(open.BorderPaint!.Value.Color, window) >= 3 || FluentButtonContrastTests.Contrast(fill, window) >= 3
        );
        Assert.True(FluentButtonContrastTests.Contrast(mark, Over(shut.Background!.Value.Color, window)) >= 3);
    }

    /// <summary>
    /// The pill fades in over 83 ms and scales over 167 ms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a single list of "a" and "b".
    ///
    /// Steps:
    /// - Settle; read the durations of "a"'s pill's opacity and transform.
    ///
    /// Expected:
    /// - 83 ms and 167 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pill_FadesAndScales_OverWinUIsDurations()
    {
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(new SelectionModel<string>(SelectionMode.Single), made, ["a", "b"]),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeTransitions pill = Visual(app, RowOf(app, made["a"]).Pill).Transitions!;

        Assert.Equal((TimeSpan.FromMilliseconds(83), TimeSpan.FromMilliseconds(167)), (pill.OpacityDuration, pill.TransformDuration));
    }

    /// <summary>
    /// In high contrast the rubber band is a frame alone, which stands out from the window's ground by 3 to 1 or more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, in the black high-contrast theme, of an extended list of "a" to "c" of 200 high.
    ///
    /// Steps:
    /// - Press on the list's room below its rows (y 180), drag to (70, 20); settle; read the band; release.
    ///
    /// Expected:
    /// - The band's fill is clear; its frame's contrast with the window's ground is 3 or more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Band_InHighContrast_IsAFrameAlone()
    {
        SystemAppearance os = Appearance(ThemeVariant.HighContrast);
        var made = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(new SelectionModel<string>(SelectionMode.Extended), made, ["a", "b", "c"]),
            Options(os) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        Color window = RootBoxVisual(app).Background!.Value.Color;
        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, Black).Colors;

        app.Pointer.Move(50, 180);
        app.Pointer.Down();
        app.Pointer.Move(60, 170);
        app.Pointer.Move(70, 20);
        _ = app.PumpAndSettle();
        NodeVisual band = Visual(app, BandOf(app, app.RootNode, c.ColorBrandStroke1));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(0, band.Background!.Value.Color.A);
        Assert.True(FluentButtonContrastTests.Contrast(band.BorderPaint!.Value.Color, window) >= 3);
    }

    /// <summary>
    /// The app's own scroll bars and rubber band win over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an extended list of three items of 200 high, whose options give scroll bars that are always
    ///   shown with a thumb of the app's, and a band of the app's with a frame of #654321.
    ///
    /// Steps:
    /// - Settle; read whether the app's thumb was made. Press on the list's room below its rows (y 180), drag to (70, 20); settle;
    ///   look for a node with the app's frame; release.
    ///
    /// Expected:
    /// - The app's thumb is made; the band drawn is the app's, with its frame of #654321.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsOwnWin()
    {
        var made = new Dictionary<string, Element>();
        bool thumb = false;
        var options = new ListBoxOptions<string, string>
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
            RubberBandLook = () => Box().Border(1, Fill(0x654321)),
        };
        string[] items = [.. Enumerable.Range(0, 3).Select(i => $"i{i}")];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => List(new SelectionModel<string>(SelectionMode.Extended), made, items, options),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 180);
        app.Pointer.Down();
        app.Pointer.Move(60, 170);
        app.Pointer.Move(70, 20);
        _ = app.PumpAndSettle();
        bool band = !BandOf(app, app.RootNode, Fill(0x654321)).IsNone;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.True(thumb);
        Assert.True(band);
    }

    /// <summary>
    /// The list box and the grid view match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 720 x 420 with WARP: a single list of five rows of text, "Inbox" selected and "Archive" disabled; a
    ///   multiple list of three rows, "Photos" selected; a single list in two groups, "Sent" selected; and a multiple grid of three
    ///   columns of tiles of 96. The OS's appearance is light, dark, or Windows' black high-contrast theme, with no accent color.
    ///   The tiles show:
    ///   - "Dark": a dark picture (a box of 96 high of #202020 with a band of #5A6B7C), not selected, so that the check box not
    ///     checked lies on it.
    ///   - "Light": a light picture (#E0E0E0, 96 high), selected: the frame, the inner line, and the checked box on a light picture.
    ///   - "Three": text, not selected.
    ///   - "Four": text, selected.
    ///   - "Five": text, selected and disabled: the whole tile dimmed, with no frame.
    ///
    /// Steps:
    /// - Settle; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-lists-light.png, fluent-lists-dark.png, or fluent-lists-high-contrast.png: no check box is cut
    ///   off, the box of a selected tile lies inside its frame, and the box not checked shows on the dark picture.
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
        tiles.Select("Light");
        tiles.Select("Four");
        tiles.Select("Five");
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

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // A color laid over a ground, as its alpha lets the ground through.
    private static Color Over(Color color, Color ground)
    {
        float a = color.A / 255f;
        return new Color(
            (byte)MathF.Round((color.R * a) + (ground.R * (1 - a))),
            (byte)MathF.Round((color.G * a) + (ground.G * (1 - a))),
            (byte)MathF.Round((color.B * a) + (ground.B * (1 - a)))
        );
    }

    // The color of the check a box drew in the frame drawn last, read from the frame's commands.
    private static Color MarkOf(HeadlessApp app, Element content, bool tile = false) =>
        FluentStateGroupTests.GlyphIn(app, tile ? TileOf(app, content).Check : FirstChild(app, RowOf(app, content).Body));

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

    /// <summary>
    /// The focus ring lies 1 in from the row's edges, outside the ground, so that a selected and focused row's pill stays seen
    /// (Issue #1800: WinUI's FocusVisualMargin of 1, the ground 4 in, and the pill at 4 to 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light theme; "b" selected.
    ///
    /// Steps:
    /// - Read the row's corners, children, background, and focus-visible look, and the ground's; hit the middles of the row's left
    ///   and right edges.
    ///
    /// Expected:
    /// - The row draws the ring itself (Issue #1800, no node of its own): corners of 4 and a focus-visible inner ring of
    ///   strokeWidthThick in colorStrokeFocus2 at an inset of 1, so at (1, 1) and (1, 41), 298 by 38 with the corners 3 (WinUI's FocusRectManager: the
    ///   item's 4 less the margin); no background of the row, and the ground its only child; none on the ground; the ring's band
    ///   ends at x 3, before the ground and the pill at x 4; the rows keep their height of 40; both hits find the row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusRing_LiesOutsideTheGround_LeavingThePillSeen()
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
        FluentTheme t = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        RowParts first = RowOf(app, made["a"]);
        RowParts second = RowOf(app, made["b"]);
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
        Assert.True(box.X + ring.Inset + thick < BoxOf(app, second.Pill).X);
        Assert.Equal(40.0f, box.Height);
        Assert.Equal(
            (second.Root, second.Root),
            (
                Within(app, app.Frames.List.HitTestAt(new Vector2(box.X + 0.5f, middle)), second.Root),
                Within(app, app.Frames.List.HitTestAt(new Vector2(box.X + box.Width - 0.5f, middle)), second.Root)
            )
        );
    }

    /// <summary>
    /// A selected row that has the keyboard's focus shows its pill whole beside the focus ring, in each variant (Issue #1800).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of 220 at the window's top left, "b" selected, the window 4 times as large for the picture.
    ///
    /// Steps:
    /// - Press Tab, which puts the focus on the selected row, and compare the window with the golden.
    ///
    /// Expected:
    /// - The ring 1 in from the row's edges, around the ground, and the pill whole inside it.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-list-focused-row-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-list-focused-row-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-list-focused-row-high-contrast.png")]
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
        selection.Select("b");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.ListBox(Items(["a", "b"]), s => s, selection, look => Elements.Text(() => look.Item.Get())).Width(220).Height(88),
            Options(os) with
            {
                Width = 220,
                Height = 88,
                Scale = 4,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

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

    private static Visibility Shown(HeadlessApp app, NodeHandle node) =>
        app.Tree.Nodes.GetRef(node).Input?.Invisible ?? false ? Visibility.Hidden : Visibility.Visible;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);

    private readonly record struct RowParts(NodeHandle Root, NodeHandle Ground, NodeHandle Body, NodeHandle Pill);

    private readonly record struct TileParts(NodeHandle Root, NodeHandle Frame, NodeHandle Fill, NodeHandle Check);
}
