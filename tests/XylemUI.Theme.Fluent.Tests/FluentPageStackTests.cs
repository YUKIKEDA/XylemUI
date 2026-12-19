using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent page stack and back button (row NS1's fourth PR, design §13.1, "ページの積み重ね", "Fluent の見た目と動き"): the motions
// copied from WinUI's page transition, the back button drawn as Fluent v9's hamburger button, the link between them, and the goldens.
public sealed class FluentPageStackTests
{
    private static readonly string[] A = ["a"];
    private static readonly string[] Ab = ["a", "b"];

    /// <summary>
    /// Going on, the page shown leaves first, sliding 140 down as it fades out, and the new page then slides 140 up as it fades in,
    /// each over 300 ms along curveDecelerateMax (an exit runs the curve backward). Going back, the page taken off is gone at once
    /// and the page below fades in over 300 ms, with no slide.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent page stack of the pages "a", each a 50 × 20 box.
    ///
    /// Steps:
    /// - Push "b"; pump a frame, then 60 ms; read "a"'s presence and offset. Pump 240 ms and a frame that makes "b", then 60 ms;
    ///   read "b"'s presence and offset. Settle; write the pages "a"; pump a frame, then 60 ms; read "a"'s presence and offset.
    ///   Pump 240 ms; read "a"'s presence.
    ///
    /// Expected:
    /// - "a" at curveDecelerateMax(0.8) toward (0, 140); "b" at curveDecelerateMax(0.2) from (0, 140); "a" at
    ///   curveDecelerateMax(0.2) from (0, 0); "a" at 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motions_GoOnSlidingUp_AndGoBackFading()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(A);
        var boxes = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.PageStack(pages, s => s, page => boxes[page.Get()] = Box().Width(50).Height(20))),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Curve curve = FluentMotion.CurveDecelerateMax;

        pages.Set(Ab);
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(60));
        (float Presence, Vector2 Offset) leaving = (Presence(app, boxes["a"]), Offset(app, boxes["a"]));
        app.Pump(TimeSpan.FromMilliseconds(240));
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(60));
        (float Presence, Vector2 Offset) entering = (Presence(app, boxes["b"]), Offset(app, boxes["b"]));
        _ = app.PumpAndSettle();
        pages.Set(A);
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(60));
        (float Presence, Vector2 Offset) back = (Presence(app, boxes["a"]), Offset(app, boxes["a"]));
        app.Pump(TimeSpan.FromMilliseconds(240));
        float backEnd = Presence(app, boxes["a"]);
        _ = app.PumpAndSettle();

        Assert.Equal(curve.Transform(0.8f), leaving.Presence, 0.01f);
        Assert.Equal(new Vector2(0, 140), leaving.Offset);
        Assert.Equal(curve.Transform(0.2f), entering.Presence, 0.01f);
        Assert.Equal(new Vector2(0, 140), entering.Offset);
        Assert.Equal(curve.Transform(0.2f), back.Presence, 0.01f);
        Assert.Equal(Vector2.Zero, back.Offset);
        Assert.Equal(1f, backEnd);
    }

    /// <summary>
    /// When the OS asks for less motion, a page shows at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent page stack of the pages "a", each a 50 × 20 box, in an app that reduces motion.
    ///
    /// Steps:
    /// - Push "b"; pump one frame of 1/60 s; read "b"'s presence and whether "a" is hidden.
    ///
    /// Expected:
    /// - 1, hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReducedMotion_ShowsAPageAtOnce()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(A);
        var boxes = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.PageStack(pages, s => s, page => boxes[page.Get()] = Box().Width(50).Height(20))),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();

        pages.Set(Ab);
        app.Pump(TimeSpan.FromSeconds(1.0 / 60));

        Assert.Equal((1f, true), (Presence(app, boxes["b"]), app.Tree.Nodes.GetRef(Panel(app, boxes["a"])).Layout.Style.Hidden));
    }

    /// <summary>
    /// The back button is Fluent's transparent button of the medium size with only an icon: 32 × 32 with a padding of 5, the 20 px
    /// filled left arrow, and the looks of <see cref="Fluent.IconButton"/>'s transparent appearance; a button named Back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent page stack of the pages "a" and "b", "b" a back button, and beside it a transparent icon
    ///   button of the same arrow.
    ///
    /// Steps:
    /// - Pump; read the back button's size, padding, glyph, looks, role, and name, and the icon button's looks.
    ///
    /// Expected:
    /// - 32 × 32, 5 on each side, U+F15B of the filled font at 20, the icon button's looks, Button, "Back".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackButton_IsTheTransparentIconButtonOfTheLeftArrow()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        Element back = default;
        Element icon = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Fluent.PageStack(pages, s => s, _ => back = Fluent.BackButton()),
                        icon = Fluent.IconButton(FluentIcons.ArrowLeft20Filled, "Back", () => { }, ButtonAppearance.Transparent)
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Rect rect = app.Tree.GetRect(back.Node);
        EdgeInsets<LengthPercentage> pad = app.Tree.Nodes.GetRef(back.Node).Layout.Style.Padding;

        Assert.Equal((32f, 32f), (rect.Width, rect.Height));
        Assert.Equal(
            (5f, 5f, 5f, 5f),
            (pad.Left.ResolveOrZero(0), pad.Top.ResolveOrZero(0), pad.Right.ResolveOrZero(0), pad.Bottom.ResolveOrZero(0))
        );
        Assert.Equal((0xF15B, 20f), Glyph(app, back));
        Assert.Equal(Looks(app, icon), Looks(app, back));
        Assert.Equal((SemanticsRole.Button, "Back"), (app.AccessibilityOf(back).Role, app.AccessibilityOf(back).Name));
    }

    /// <summary>
    /// A back button outside the pages goes back in the Fluent page stack that holds its link.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a Fluent back button with a link and a Fluent page stack of the pages "a" and "b" that holds it.
    ///
    /// Steps:
    /// - Click the button, then move the pointer off it before time passes; settle; read the pages and whether it is disabled.
    ///
    /// Expected:
    /// - "a", disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackButtonWithALink_GoesBackInTheStackThatHoldsIt()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        var link = new PageStackLink();
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(button = Fluent.BackButton(link), Fluent.PageStack(pages, s => s, _ => Box().Width(50).Height(20), link))
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(button);

        // Off the button before any time passes, so that its tooltip never shows: the tooltip's text needs HarfBuzz, which this
        // project does not load on Linux and macOS.
        app.Pointer.Move(700, 500);
        _ = app.PumpAndSettle();

        Assert.Equal(("a", true), (string.Join(' ', pages.Get()), app.AccessibilityOf(button).IsDisabled));
    }

    /// <summary>
    /// The back button matches its goldens in light, dark, and high contrast: at rest, hovered, pressed, and disabled (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 48 × 48 with WARP of a Fluent page stack whose last page is a back button padded 8; the pages "a" and "b",
    ///   or "a" alone for the disabled state. The OS's appearance is light, dark, or a dark high-contrast theme.
    ///
    /// Steps:
    /// - For the state: nothing (rest, disabled); move the pointer over the button (hover); press the left button over it (press).
    ///   Pump a frame, so that no tooltip shows; compare the frame with the golden; move the pointer off the button, release a
    ///   pressed one there, and settle.
    ///
    /// Expected:
    /// - The frame matches fluent-back-button-{variant}-{state}.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="state">The state of the button.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "rest")]
    [InlineData(ThemeVariant.Light, "hover")]
    [InlineData(ThemeVariant.Light, "press")]
    [InlineData(ThemeVariant.Light, "disabled")]
    [InlineData(ThemeVariant.Dark, "rest")]
    [InlineData(ThemeVariant.Dark, "hover")]
    [InlineData(ThemeVariant.Dark, "press")]
    [InlineData(ThemeVariant.Dark, "disabled")]
    [InlineData(ThemeVariant.HighContrast, "rest")]
    [InlineData(ThemeVariant.HighContrast, "hover")]
    [InlineData(ThemeVariant.HighContrast, "press")]
    [InlineData(ThemeVariant.HighContrast, "disabled")]
    public async Task BackButton_EachVariantAndState_MatchesItsGolden(ThemeVariant variant, string state)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(state == "disabled" ? A : Ab);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.PageStack(pages, s => s, _ => Box(Fluent.BackButton()).Padding(8)),
            Options(os) with
            {
                Width = 48,
                Height = 48,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        // The button's middle is at (24, 24).
        bool down = false;
        if (state is "hover" or "press")
        {
            app.Pointer.Move(24, 24);
        }

        if (state == "press")
        {
            app.Pointer.Down();
            down = true;
        }

        app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        string name = variant switch
        {
            ThemeVariant.Light => "light",
            ThemeVariant.Dark => "dark",
            _ => "high-contrast",
        };
        await app.MatchesGoldenAsync($"fluent-back-button-{name}-{state}.png");

        // Off the button before it is released, so that the press goes back in no stack and no tooltip waits when the app ends.
        app.Pointer.Move(2, 46);
        if (down)
        {
            app.Pointer.Up();
        }

        _ = app.PumpAndSettle();
    }

    // A page's panel: the parent of the page's content, whose presence and offset the stack's motion moves.
    private static Handle<UiNode> Panel(HeadlessApp app, Element content) => app.Tree.Nodes.GetRef(content.Node).Parent;

    private static float Presence(HeadlessApp app, Element content) => app.Tree.Nodes.GetRef(Panel(app, content)).Visual?.Presence ?? 1;

    private static Vector2 Offset(HeadlessApp app, Element content) =>
        app.Tree.Nodes.GetRef(Panel(app, content)).Visual?.PresenceOffset ?? Vector2.Zero;

    // A button's background, border, and text at rest, hovered, pressed, and disabled.
    private static object?[] Looks(HeadlessApp app, Element button)
    {
        NodeVisual visual = Visual(app, button);
        return
        [
            visual.Background?.Color,
            visual.BorderPaint?.Color,
            visual.Foreground,
            visual.States!.Hovered,
            visual.States.Pressed,
            visual.States.Disabled,
        ];
    }

    // The code point and the size of the glyph a button shows: the one text leaf under it.
    private static (int CodePoint, float Size) Glyph(HeadlessApp app, Element button)
    {
        Handle<UiNode> node = button.Node;
        while (!app.Tree.Nodes.GetRef(node).FirstChild.IsNone)
        {
            node = app.Tree.Nodes.GetRef(node).FirstChild;
        }

        string text = app.Tree.Nodes.GetRef(node).Text!.Text.ToString();
        return (char.ConvertToUtf32(text, 0), app.Tree.TextStyleOf(node).Size);
    }
}
