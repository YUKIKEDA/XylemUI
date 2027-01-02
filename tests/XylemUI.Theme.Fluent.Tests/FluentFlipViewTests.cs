using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent flip view of row B4's 13e (design §13.1, "FlipView の値"): WinUI's FlipView at microsoft-ui-xaml 3f2cbed9 in Fluent 2's
// tokens and the high-contrast system colors, and the goldens. A flip view of 400 by 270, the WinUI Gallery's size
// (microsoft/WinUI-Gallery 4b8855ba, WinUIGallery/Samples/FlipView/FlipViewPage.xaml lines 25 to 27 and 80 to 82), is at the
// window's top left, of the pages p0 to p4 with p0 shown; the pointer at (200, 135) is over it, which shows its buttons.
public sealed class FluentFlipViewTests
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

    /// <summary>
    /// The box has the corners 4, no border, and colorNeutralBackground1; a horizontal flip view's buttons are 16 by 38, 1 in from
    /// the box's sides and centered across, with the corners 4 and no border, on #F9F9F9; each holds a caret of 8 in its middle;
    /// a page has no ground of its own; the box and the page draw Fluent's focus ring inside them while the keyboard's focus is on
    /// them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the horizontal flip view; the pointer over it.
    ///
    /// Steps:
    /// - Settle; read the box, the buttons' faces and carets, and the shown page.
    ///
    /// Expected:
    /// - The box: corners 4, no border, colorNeutralBackground1. The faces at (1, 116) and (383, 116), 16 by 38, corners 4, no
    ///   border, #F9F9F9. The carets CaretLeft16Filled and CaretRight16Filled of the Filled font at 16, centered in the faces. The
    ///   page has no background. The box's and the page's focus-visible looks hold the inner ring of strokeWidthThick.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_HasWinUIsSizes_TheGroundAndTheCarets()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, SemanticsOrientation.Horizontal);
        FluentColors c = scene.Colors;
        NodeVisual box = scene.Visual(scene.Box);
        Parts back = scene.Button("Previous page");
        Parts next = scene.Button("Next page");

        Assert.Equal((new CornerRadii(4), (Paint?)c.ColorNeutralBackground1), (box.Radii, box.Background));
        Assert.Equal(0f, scene.App.Tree.Nodes.GetRef(scene.Box).Layout.Border.Left);
        Assert.Equal((new Rect(1, 116, 16, 38), new Rect(383, 116, 16, 38)), (scene.BoxOf(back.Face), scene.BoxOf(next.Face)));
        foreach (Parts parts in new[] { back, next })
        {
            NodeVisual face = scene.Visual(parts.Face);
            Assert.Equal((new CornerRadii(4), (Paint?)Fill(0xF9F9F9)), (face.Radii, face.Background));
            Assert.Equal(0f, scene.App.Tree.Nodes.GetRef(parts.Face).Layout.Border.Left);
            Assert.Equal(
                (16f, FluentIconFonts.Filled),
                (scene.App.Tree.TextStyleOf(parts.Icon).Size, scene.App.Tree.TextStyleOf(parts.Icon).Font.Family)
            );
            Rect arrow = scene.BoxOf(parts.Icon);
            Rect around = scene.BoxOf(parts.Face);
            Assert.Equal(
                (around.X + (around.Width / 2), around.Y + (around.Height / 2)),
                (arrow.X + (arrow.Width / 2), arrow.Y + (arrow.Height / 2))
            );
        }

        Assert.Equal(Glyph(FluentIcons.CaretLeft16Filled), scene.TextOf(back.Icon));
        Assert.Equal(Glyph(FluentIcons.CaretRight16Filled), scene.TextOf(next.Icon));
        Assert.Null(scene.Visual(scene.Pages["p0"]).Background);
        float thick = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null, null).Sizes.StrokeWidths.StrokeWidthThick;
        foreach (NodeHandle focused in new[] { scene.Box, scene.Pages["p0"] })
        {
            Assert.Equal(thick, scene.Visual(focused).States!.Focus!.FocusVisible!.Value.InnerRing!.Value.Width);
        }
    }

    /// <summary>
    /// A vertical flip view's buttons are 38 by 16, 1 in from the box's top and bottom and centered across, with the carets up and
    /// down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the vertical flip view; the pointer over it.
    ///
    /// Steps:
    /// - Settle; read the buttons' faces and carets.
    ///
    /// Expected:
    /// - The faces at (181, 1) and (181, 253), 38 by 16; the carets CaretUp16Filled and CaretDown16Filled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Vertical_ButtonsLieAcross_WithTheCaretsUpAndDown()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, SemanticsOrientation.Vertical);
        Parts back = scene.Button("Previous page");
        Parts next = scene.Button("Next page");

        Assert.Equal((new Rect(181, 1, 38, 16), new Rect(181, 253, 38, 16)), (scene.BoxOf(back.Face), scene.BoxOf(next.Face)));
        Assert.Equal(Glyph(FluentIcons.CaretUp16Filled), scene.TextOf(back.Icon));
        Assert.Equal(Glyph(FluentIcons.CaretDown16Filled), scene.TextOf(next.Icon));
    }

    /// <summary>
    /// The carets are ControlStrongFillColorDefault, colorNeutralForeground2 while the button is hovered or pressed, at 0.875 of
    /// their size while pressed, and ControlStrongFillColorDisabled on the button at the end; the face keeps its ground in every
    /// state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of each variant, light and dark, of the horizontal flip view on p0; the pointer over it.
    ///
    /// Steps:
    /// - Settle; read the carets' looks and states, and the faces' grounds and the looks of their states.
    ///
    /// Expected:
    /// - The carets' boxes #72000000 (#8BFFFFFF dark), the carets with no color of their own; their state group's hovered look
    ///   colorNeutralForeground2, its pressed look the same with a scale of 0.875; their disabled look #51000000 (#3FFFFFFF dark);
    ///   the previous button's caret disabled, the next's not. The faces #F9F9F9 (#2C2C2C dark), with no background in their hovered and pressed looks.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="arrow">The carets' color.</param>
    /// <param name="disabled">The carets' color at the end.</param>
    /// <param name="face">The faces' ground.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, 0x72000000u, 0x51000000u, 0xF9F9F9u)]
    [InlineData(ThemeVariant.Dark, 0x8BFFFFFFu, 0x3FFFFFFFu, 0x2C2C2Cu)]
    public async Task Carets_FollowTheButtonsStates(ThemeVariant variant, uint arrow, uint disabled, uint face)
    {
        await using Scene scene = await Scene.StartAsync(variant, SemanticsOrientation.Horizontal);
        FluentColors c = scene.Colors;
        Parts back = scene.Button("Previous page");
        Parts next = scene.Button("Next page");
        GroupStyles group = scene.Visual(next.Arrow).States!.Group!;

        Assert.Equal((Color?)Argb(arrow), scene.Visual(next.Arrow).Foreground);
        Assert.Null(scene.App.Tree.Nodes.GetRef(next.Icon).Text!.Color);
        Assert.Equal((Color?)c.ColorNeutralForeground2, group.Hovered!.Value.Foreground);
        Assert.Equal(
            ((Color?)c.ColorNeutralForeground2, (Matrix3x2?)Matrix3x2.CreateScale(0.875f)),
            (group.Pressed!.Value.Foreground, group.Pressed!.Value.Transform)
        );
        Assert.Equal((Color?)Argb(disabled), scene.Visual(next.Arrow).States!.Disabled!.Value.Foreground);
        Assert.Equal((true, false), (scene.IsDisabled(back.Arrow), scene.IsDisabled(next.Arrow)));
        NodeVisual plate = scene.Visual(next.Face);
        Assert.Equal((Paint?)Fill(face), plate.Background);
        Assert.Equal(((Paint?)null, (Paint?)null), (plate.States?.Hovered?.Background, plate.States?.Pressed?.Background));
    }

    /// <summary>
    /// In high contrast the box and the faces are ButtonFace, the faces with a border of 1 in ButtonText, Highlight while hovered or
    /// pressed; the carets ButtonText, HighlightText while hovered or pressed, and GrayText at the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast of the black scheme, of the horizontal flip view on p0; the pointer over it.
    ///
    /// Steps:
    /// - Settle; read the box, the next button's face and caret, and their looks of the states.
    ///
    /// Expected:
    /// - The box and the face ButtonFace (#000000); the face's border 1 of ButtonText (#FFFFFF), its hovered and pressed looks
    ///   Highlight (#8EE3F0); the caret ButtonText, its hovered and pressed looks HighlightText (#263B50), its disabled look GrayText
    ///   (#A6A6A6).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_TakesTheSystemColors()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.HighContrast, SemanticsOrientation.Horizontal);
        Parts next = scene.Button("Next page");
        NodeVisual face = scene.Visual(next.Face);
        NodeVisual arrow = scene.Visual(next.Arrow);

        Assert.Equal((Paint?)Black.ButtonFace, scene.Visual(scene.Box).Background);
        Assert.Equal((Paint?)Black.ButtonFace, face.Background);
        Assert.Equal((1f, (Paint?)Black.ButtonText), (scene.App.Tree.Nodes.GetRef(next.Face).Layout.Border.Left, face.BorderPaint));
        Assert.Equal(
            ((Paint?)Black.Highlight, (Paint?)Black.Highlight),
            (face.States!.Hovered!.Value.Background, face.States!.Pressed!.Value.Background)
        );
        Assert.Equal(((Paint?)null, (Paint?)null), (face.States!.Hovered!.Value.BorderPaint, face.States!.Pressed!.Value.BorderPaint));
        Assert.Equal((Color?)Black.ButtonText, arrow.Foreground);
        Assert.Equal(
            ((Color?)Black.HighlightText, (Color?)Black.HighlightText),
            (arrow.States!.Group!.Hovered!.Value.Foreground, arrow.States!.Group!.Pressed!.Value.Foreground)
        );
        Assert.Equal((Color?)Black.GrayText, arrow.States!.Disabled!.Value.Foreground);
    }

    /// <summary>
    /// The face is the mark the caret's looks of the states read: the pointer over a button hovers it, and the left button down on
    /// it presses it, whose caret then takes the state group's looks; the press shows the next page.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the horizontal flip view on p0; the pointer over it.
    ///
    /// Steps:
    /// - Move the pointer to the next button's middle (391, 135); read the face's states and the caret's group states; press and
    ///   read them; release.
    ///
    /// Expected:
    /// - Hovered, the face and the caret's group are hovered and not pressed; down, both are pressed; after the release, the
    ///   current key is p1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pointer_OverAndOnAButton_HoversAndPressesTheFace()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, SemanticsOrientation.Horizontal);
        Parts next = scene.Button("Next page");
        StateGroup group = scene.Visual(next.Arrow).States!.Group!.Key;
        scene.App.Pointer.Move(391, 135);
        _ = scene.App.PumpAndSettle();
        PseudoState hovered = scene.App.Tree.Nodes.GetRef(next.Face).Pseudo & (PseudoState.Hovered | PseudoState.Pressed);
        PseudoState hoveredGroup = scene.App.Tree.GroupStateOf(next.Arrow, group) & (PseudoState.Hovered | PseudoState.Pressed);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        PseudoState pressed = scene.App.Tree.Nodes.GetRef(next.Face).Pseudo & PseudoState.Pressed;
        PseudoState pressedGroup = scene.App.Tree.GroupStateOf(next.Arrow, group) & PseudoState.Pressed;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((PseudoState.Hovered, PseudoState.Hovered), (hovered, hoveredGroup));
        Assert.Equal((PseudoState.Pressed, PseudoState.Pressed), (pressed, pressedGroup));
        Assert.Equal("p1", scene.Current.Peek());
    }

    /// <summary>
    /// A button the app gives in the options wins over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the horizontal flip view whose options give a button of a box of 20 by 20.
    ///
    /// Steps:
    /// - Settle; read the next button's content.
    ///
    /// Expected:
    /// - The content is the app's box, 20 by 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsButtonWins()
    {
        var made = new List<Element>();
        await using Scene scene = await Scene.StartAsync(
            ThemeVariant.Light,
            SemanticsOrientation.Horizontal,
            new FlipViewOptions<string>
            {
                Button = _ =>
                {
                    Element own = Box().Width(20).Height(20);
                    made.Add(own);
                    return own;
                },
            }
        );
        NodeHandle button = scene.App.FindByRole(SemanticsRole.Button, "Next page")[0].Node;

        Assert.Equal(made[1].Node, scene.App.Tree.Nodes.GetRef(button).FirstChild);
        Assert.Equal((20f, 20f), (scene.BoxOf(made[1].Node).Width, scene.BoxOf(made[1].Node).Height));
    }

    /// <summary>
    /// The flip view of a list signal draws as the one of a list: a page added, removed, or moved while the flip view shows keeps
    /// the current page with its focus ring, and the carets follow whether the current page is at an end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light horizontal flip view of the list signal p0 to p4, the current page p0, the pointer over it.
    ///
    /// Steps:
    /// - Insert p5 before p0; settle; read the current key, the buttons' carets, and p0's focus ring. Remove p5; settle; read them.
    ///   In one batch, move p0 to the end (remove it and insert it after p4); settle; read them.
    ///
    /// Expected:
    /// - Each time the current key p0 and p0's page with the inner ring of strokeWidthThick. After the insert, neither caret
    ///   disabled; after the remove, the previous caret disabled; after the move, the next caret disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_PagesAddedRemovedAndMoved_KeepTheLooks()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, SemanticsOrientation.Horizontal, spliced: true);
        ListSignal<string, string> items = scene.Spliced!;
        float thick = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null, null).Sizes.StrokeWidths.StrokeWidthThick;

        string Read()
        {
            _ = scene.App.PumpAndSettle();
            Parts back = scene.Button("Previous page");
            Parts next = scene.Button("Next page");
            float ring = scene.Visual(scene.Pages["p0"]).States!.Focus!.FocusVisible!.Value.InnerRing!.Value.Width;
            return $"{scene.Current.Get()} {scene.IsDisabled(back.Arrow)} {scene.IsDisabled(next.Arrow)} {ring}";
        }

        items.Splice(0, 0, ["p5"]);
        string added = Read();
        items.Splice(0, 1, []);
        string removed = Read();
        ReactiveRuntime.Batch(() =>
        {
            items.Splice(0, 1, []);
            items.Splice(4, 0, ["p0"]);
        });
        string moved = Read();

        Assert.Equal([$"p0 False False {thick}", $"p0 True False {thick}", $"p0 False True {thick}"], [added, removed, moved]);
    }

    /// <summary>
    /// The frames of the pointer moving on and off a button, which turn its face's and its caret's looks over, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light horizontal flip view, settled, the pointer over it.
    ///
    /// Steps:
    /// - 20 times, move the pointer to the next button's face or back to the page and run a frame; then measure 1,000 more of them.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_PointerOnAndOffAButton_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, SemanticsOrientation.Horizontal);
        Rect face = scene.BoxOf(scene.Button("Next page").Face);
        int x = (int)(face.X + (face.Width / 2));
        int y = (int)(face.Y + (face.Height / 2));
        void Step(int i)
        {
            scene.App.Pointer.Move(i % 2 == 0 ? x : 200, i % 2 == 0 ? y : 135);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The flip views of each variant match their goldens: a horizontal one on its first page with the pointer over its next
    /// button, and a vertical one on its third page with the keyboard's focus in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of each variant, 880 by 320, drawn by WARP, of a horizontal and a vertical flip view of 400 by 270 side by
    ///   side, 24 apart and 24 in, of five pages each of a color and its name.
    ///
    /// Steps:
    /// - Settle; move the pointer to the horizontal one's next button (415, 159), before the keys, since a pointer's input hides
    ///   the focus ring; Tab twice to the vertical one and press Down twice; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-flipview-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-flipview-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-flipview-high-contrast.png")]
    public async Task FlipViews_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        uint[] colors = [0xF2A65A, 0x4F7F52, 0x3C6E91, 0xD9B77E, 0xA9D3E0];
        string[] names = ["Sunrise", "Forest", "Harbor", "Desert", "Glacier"];
        Element Flip(SemanticsOrientation orientation) =>
            Fluent
                .FlipView(
                    Signal.Create<IReadOnlyList<string>>(names),
                    static s => s,
                    Signal.Create("Sunrise"),
                    item =>
                        Column(
                            Box().Height(230).Background(Computed.Create<Paint>(() => Color.FromRgb(colors[Array.IndexOf(names, item.Get())]))),
                            Box(Elements.Text(() => item.Get())).Padding(12, 8)
                        ),
                    new FlipViewOptions<string> { Orientation = orientation }
                )
                .Width(400)
                .Height(270);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(Flip(SemanticsOrientation.Horizontal), Flip(SemanticsOrientation.Vertical)).Gap(24).Padding(24),
            Options(Appearance(variant)) with
            {
                Width = 880,
                Height = 320,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(415, 159);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static string Glyph(IconGlyph glyph) => char.ConvertFromUtf32(glyph.CodePoint);

    private static Color Argb(uint argb) => new((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // The flip view, its pages by key, the current key, and a button's parts: the button holds the theme's margin, which holds the
    // face, which holds the caret.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _pages = [];

        private Scene() { }

        public HeadlessApp App { get; private set; } = null!;

        public FluentColors Colors { get; private set; } = null!;

        public NodeHandle Box { get; private set; }

        public Signal<string> Current { get; } = Signal.Create("p0");

        public Dictionary<string, NodeHandle> Pages => _pages.ToDictionary(p => p.Key, p => p.Value.Node);

        public ListSignal<string, string>? Spliced { get; private set; }

        public static async Task<Scene> StartAsync(
            ThemeVariant variant,
            SemanticsOrientation orientation,
            FlipViewOptions<string>? options = null,
            bool spliced = false
        )
        {
            var scene = new Scene();
            string[] keys = ["p0", "p1", "p2", "p3", "p4"];
            Element made = default;
            FlipViewOptions<string> given = (options ?? new FlipViewOptions<string>()) with { Orientation = orientation };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    if (spliced)
                    {
                        scene.Spliced = Signal.CreateList<string, string>(keys, static s => s);
                        made = Fluent.FlipView(scene.Spliced, scene.Current, scene.Page, given);
                    }
                    else
                    {
                        made = Fluent.FlipView(Signal.Create<IReadOnlyList<string>>(keys), static s => s, scene.Current, scene.Page, given);
                    }

                    return made.Width(400).Height(270);
                },
                Options(Appearance(variant)) with
                {
                    Width = 500,
                    Height = 400,
                }
            );
            scene.Box = made.Node;
            scene.App.Pointer.Move(200, 135);
            _ = scene.App.PumpAndSettle();
            scene.Colors = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
            return scene;
        }

        public Parts Button(string name)
        {
            NodeHandle button = App.FindByRole(SemanticsRole.Button, name)[0].Node;
            NodeHandle face = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(button).FirstChild).FirstChild;
            NodeHandle arrow = App.Tree.Nodes.GetRef(face).FirstChild;
            return new Parts(face, arrow, App.Tree.Nodes.GetRef(arrow).FirstChild);
        }

        public NodeVisual Visual(NodeHandle node) => App.Tree.Nodes.GetRef(node).Visual!;

        public Rect BoxOf(NodeHandle node) => App.Frames.WindowBox(node);

        public string TextOf(NodeHandle node) => App.Tree.Nodes.GetRef(node).Text!.Text.ToString();

        public bool IsDisabled(NodeHandle node) => (App.Tree.Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0;

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element Page(IReadOnlySignal<string> item)
        {
            Element page = Elements.Box();
            _pages[item.Get()] = page;
            return page;
        }
    }

    // A button's face, the box that holds its caret's colors, and the caret.
    private readonly record struct Parts(NodeHandle Face, NodeHandle Arrow, NodeHandle Icon);
}
