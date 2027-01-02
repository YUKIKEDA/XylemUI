using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent pips pager, pager control, and status bar (row B5, design §13.1, "The navigation group", "Theme"): Fluent v9's
// CarouselNav for the pips, WinUI's sizes for what Fluent v9 has not, and Fluent 2's tokens for the status bar.
public sealed class FluentPagerTests
{
    // Windows' black high-contrast theme, for the golden images.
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
    /// A pip is a dot of 8 in a button of 24, at 60 % of the text's color; the selected one is 16 along the row, at 100 %, in the
    /// text's color or the brand's. No other pip moves when the selection does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a pips pager of three pages, the second selected, in the direction and the appearance of the case.
    ///
    /// Steps:
    /// - Pump; read the pips and their dots. Select the first page and pump; read them.
    ///
    /// Expected:
    /// - Each pip is 24 by 24, the same places after the change. The second's dot is 16 along the row and 8 across, and the first's 8
    ///   by 8; after the change it is the other way round. The selected dot has the case's color at opacity 1, and the other
    ///   colorNeutralForeground1 at 0.6.
    /// </remarks>
    /// <param name="orientation">The direction.</param>
    /// <param name="appearance">The appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SemanticsOrientation.Horizontal, PipsPagerAppearance.Neutral)]
    [InlineData(SemanticsOrientation.Vertical, PipsPagerAppearance.Brand)]
    public async Task Pips_TakeFluentsValues(SemanticsOrientation orientation, PipsPagerAppearance appearance)
    {
        FluentColors light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<int> selected = Signal.Create(1);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.PipsPager(Signal.Create(3), selected, new PipsPagerOptions { Orientation = orientation }, appearance),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        bool vertical = orientation == SemanticsOrientation.Vertical;
        Paint on = appearance == PipsPagerAppearance.Brand ? light.ColorCompoundBrandBackground : light.ColorNeutralForeground1;
        (NodeHandle first, NodeHandle second) = (Items(app)[0], Items(app)[1]);
        (Rect firstBox, Rect secondBox) = (app.Tree.GetRect(first), app.Tree.GetRect(second));

        Assert.Equal((24f, 24f, 24f, 24f), (firstBox.Width, firstBox.Height, secondBox.Width, secondBox.Height));
        Assert.Equal((8f, 8f), Dot(first));
        Assert.Equal((16f, 8f), Dot(second));
        Assert.Equal(((Paint?)light.ColorNeutralForeground1, 0.6f), Look(first));
        Assert.Equal(((Paint?)on, 1f), Look(second));

        selected.Set(0);
        _ = app.PumpAndSettle();

        Assert.Equal((firstBox, secondBox), (app.Tree.GetRect(first), app.Tree.GetRect(second)));
        Assert.Equal((16f, 8f), Dot(first));
        Assert.Equal((8f, 8f), Dot(second));
        Assert.Equal(((Paint?)on, 1f), Look(first));

        (float Along, float Across) Dot(NodeHandle pip)
        {
            Rect dot = app.Tree.GetRect(app.Tree.Nodes.GetRef(pip).FirstChild);
            return vertical ? (dot.Height, dot.Width) : (dot.Width, dot.Height);
        }

        (Paint? Color, float Opacity) Look(NodeHandle pip)
        {
            NodeVisual dot = VisualOf(app, app.Tree.Nodes.GetRef(pip).FirstChild);
            return (dot.Background, dot.Opacity);
        }
    }

    /// <summary>
    /// In high contrast the pips are WinUI's: the selected pip's button is Highlight and its dot HighlightText, the others' ButtonText
    /// on ButtonFace, and a hovered pip's looks as the selected one's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in a high-contrast theme of eight different colors, of a pips pager of two pages, the first selected.
    ///
    /// Steps:
    /// - Pump; read both pips' grounds, dots, and hovered grounds.
    ///
    /// Expected:
    /// - Highlight and HighlightText on the first; ButtonFace and ButtonText on the second, Highlight while hovered.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pips_HighContrast_AreWinUIs()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () => Fluent.PipsPager(Signal.Create(2), Signal.Create(0)),
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();
        (NodeHandle on, NodeHandle off) = (Items(app)[0], Items(app)[1]);

        Assert.Equal((Paint?)DarkContrast.Highlight, VisualOf(app, on).Background);
        Assert.Equal((Paint?)DarkContrast.HighlightText, VisualOf(app, app.Tree.Nodes.GetRef(on).FirstChild).Background);
        Assert.Equal((Paint?)DarkContrast.ButtonFace, VisualOf(app, off).Background);
        Assert.Equal((Paint?)DarkContrast.ButtonText, VisualOf(app, app.Tree.Nodes.GetRef(off).FirstChild).Background);
        Assert.Equal((Paint?)DarkContrast.Highlight, VisualOf(app, off).States!.Hovered!.Value.Background);
    }

    /// <summary>
    /// The buttons before and after the pips are WinUI's 24 around its caret of 8 by 6, in the pips' colors: at 60 % of the text's color, 75 %
    /// while hovered, and 100 % at 0.875 of the size while pressed, and in the disabled color while the pager is disabled. In high
    /// contrast the arrow and the button's border are Highlight while hovered and pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light or in a high-contrast theme of eight different colors, of a pips pager of three pages, the second
    ///   selected, with both buttons shown.
    ///
    /// Steps:
    /// - Pump; read the two buttons, their arrows, and the looks of the arrows' states.
    ///
    /// Expected:
    /// - Each button is 24 by 24 and its arrow's box 16 by 16 in its middle (Fluent's Caret Filled 16 at 16, WinUI's caret of 8 by 6), in the variant's text color and opacity; the states' looks are
    ///   the summary's.
    /// </remarks>
    /// <param name="highContrast">Whether the OS is in high contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PipArrows_TakeWinUIsSizes_InThePipsColors(bool highContrast)
    {
        FluentColors light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(static () => WithArrows(1), Options(highContrast ? HighContrast : Light));
        _ = app.PumpAndSettle();
        List<NodeHandle> buttons = [.. app.FindByRole(SemanticsRole.Button).Select(static e => e.Node)];

        Assert.Equal(2, buttons.Count);
        foreach (NodeHandle button in buttons)
        {
            NodeHandle arrow = app.Tree.Nodes.GetRef(button).FirstChild;
            (Rect box, Rect inner) = (app.Tree.GetRect(button), app.Tree.GetRect(arrow));
            NodeVisual look = VisualOf(app, arrow);
            PaintStyle hovered = look.States!.Group!.Hovered!.Value;
            PaintStyle pressed = look.States.Group.Pressed!.Value;
            PaintStyle disabled = look.States.Disabled!.Value;
            Assert.Equal((24f, 24f), (box.Width, box.Height));
            Assert.Equal(new Rect(4, 4, 16, 16), inner);
            Assert.Equal(System.Numerics.Matrix3x2.CreateScale(0.875f), pressed.Transform);
            if (highContrast)
            {
                Assert.Equal(((Color?)DarkContrast.WindowText, 1f), (app.Tree.TextStyleOf(arrow).Color, look.Opacity));
                Assert.Equal(((Color?)DarkContrast.Highlight, (Color?)DarkContrast.Highlight), (hovered.Foreground, pressed.Foreground));
                Assert.Equal((Paint?)DarkContrast.Highlight, VisualOf(app, button).States!.Hovered!.Value.BorderPaint);
                Assert.Equal((Color?)DarkContrast.GrayText, disabled.Foreground);
            }
            else
            {
                Assert.Equal(((Color?)light.ColorNeutralForeground1, 0.6f), (app.Tree.TextStyleOf(arrow).Color, look.Opacity));
                Assert.Equal((0.75f, 1f), (hovered.Opacity, pressed.Opacity));
                Assert.Equal((Color?)light.ColorNeutralForegroundDisabled, disabled.Foreground);
            }
        }
    }

    /// <summary>
    /// The pips and the buttons before and after them match their goldens at rest, hovered, pressed, and disabled, in light, dark, and
    /// high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 320 x 160 with WARP: four rows of a neutral and a brand pips pager of three pages, the second selected, with both
    ///   buttons shown; the fourth row disabled. The OS's appearance is light, dark, or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Pump; set every pip and button of the second row hovered, and of the third hovered and pressed; pump; compare the frame with
    ///   the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-pips-states-(light, dark, or high-contrast).png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="look">The variant's part of the golden's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task Pips_EachState_MatchesItsGolden(ThemeVariant variant, string look)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () => Column(States(), States(), States(), States().Disabled(Signal.Create(true))).Gap(12).Padding(8).Width(320).Height(160),
            Options(Os(variant)) with
            {
                Width = 320,
                Height = 160,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        List<NodeHandle> parts = [.. app.FindByRole(SemanticsRole.ListItem).Concat(app.FindByRole(SemanticsRole.Button)).Select(static e => e.Node)];
        foreach (NodeHandle node in parts)
        {
            // The rows are 24 high and 12 apart, from 8.
            int row = (int)((app.Frames.WindowBox(node).Y - 8) / 36);
            if (row is 1 or 2)
            {
                app.Tree.SetPseudoState(node, PseudoState.Hovered, on: true);
            }

            if (row == 2)
            {
                app.Tree.SetPseudoState(node, PseudoState.Pressed, on: true);
            }
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"fluent-pips-states-{look}.png");

        static Element States() => Row(WithArrows(1), WithArrows(1, PipsPagerAppearance.Brand)).Gap(16);
    }

    /// <summary>
    /// The pager control's buttons take WinUI's sizes, and the bar under the selected page's button is as wide as the button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a pager control of 1,000 pages with a row of page buttons, the first selected.
    ///
    /// Steps:
    /// - Pump; read the four buttons, the page buttons, and the bars.
    ///
    /// Expected:
    /// - The four are 40 by 40. The first page's button is 32 wide or more, the last's its text and 22, and they are 5 apart. The
    ///   first's bar is shown, 2 high at the button's bottom and as wide as it, in colorCompoundBrandBackground; the second's is not
    ///   shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PagerControl_TakesWinUIsSizes()
    {
        FluentColors light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () => Panel(Signal.Create(1000), Signal.Create(0)),
            Options(Light) with
            {
                Width = 900,
            }
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        List<NodeHandle> pages = Items(app);
        (Rect first, Rect second, Rect last) = (tree.GetRect(pages[0]), tree.GetRect(pages[1]), tree.GetRect(pages[^1]));

        Assert.All(app.FindByRole(SemanticsRole.Button), b => Assert.Equal((40f, 40f), (tree.GetRect(b.Node).Width, tree.GetRect(b.Node).Height)));
        Assert.True(first.Width >= 32);
        Assert.Equal(tree.GetRect(tree.Nodes.GetRef(pages[^1]).FirstChild).Width + 22, last.Width, 0.02f);
        Assert.Equal(first.X + first.Width + 5, second.X, 0.02f);
        (Rect bar, Color color) = Assert.Single(Bars(app, pages[0]));
        Assert.InRange(bar.X, -0.5f, 0.5f);
        Assert.InRange(bar.Width, first.Width - 1, first.Width + 1);
        Assert.InRange(bar.Y, first.Height - 2.5f, first.Height - 1.5f);
        Assert.Equal((2f, light.ColorCompoundBrandBackground), (bar.Height, color));
        Assert.Empty(Bars(app, pages[1]));
    }

    /// <summary>
    /// The bar slides from where it is drawn to the page selected next over 300 ms, also when the row leaves out other pages and the
    /// buttons move; with less motion asked for it is there at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of a pager control of 20 pages with a row of page buttons, page 2 selected; the OS asks for less motion or
    ///   not.
    ///
    /// Steps:
    /// - Read the bar's place along the row. Select page 11 (the row becomes "1 … 10 11 12 … 20"); pump 0, 50, and 260 ms, reading
    ///   the bar on page 11 after each.
    ///
    /// Expected:
    /// - Without less motion: at 0 ms the bar is where it was, at 50 ms between that and page 11's button, and at 310 ms at the
    ///   button. With it: at the button after each.
    /// </remarks>
    /// <param name="reduceMotion">Whether the OS asks for less motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Bar_SlidesToTheNextPage_FromWhereItIs(bool reduceMotion)
    {
        Signal<int> selected = Signal.Create(1);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Panel(Signal.Create(20), selected),
            Options(Light) with
            {
                ReduceMotion = reduceMotion,
            }
        );
        _ = app.PumpAndSettle();
        float start = BarX(1);

        selected.Set(10);
        app.Pump(TimeSpan.Zero);
        float at0 = BarX(2);
        app.Pump(TimeSpan.FromMilliseconds(50));
        float at50 = BarX(2);
        app.Pump(TimeSpan.FromMilliseconds(260));
        float at310 = BarX(2);
        float rest = app.Tree.GetRect(Items(app)[2]).X;
        _ = app.PumpAndSettle();

        Assert.NotEqual(start, rest);
        Assert.InRange(at0, (reduceMotion ? rest : start) - 0.5f, (reduceMotion ? rest : start) + 0.5f);
        Assert.InRange(at310, rest - 0.5f, rest + 0.5f);
        if (reduceMotion)
        {
            Assert.InRange(at50, rest - 0.5f, rest + 0.5f);
        }
        else
        {
            Assert.InRange(at50, Math.Min(start, rest) + 1, Math.Max(start, rest) - 1);
        }

        // Where the bar of a button of the row is drawn.
        float BarX(int index)
        {
            NodeHandle button = Items(app)[index];
            return app.Tree.GetRect(button).X + Assert.Single(Bars(app, button)).Box.X;
        }
    }

    /// <summary>
    /// The status bar takes the tokens the owner chose: a line at the top, the ground, the text, and 25 of height with one line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a status bar holding the text "Ready".
    ///
    /// Steps:
    /// - Pump; read the bar and the text.
    ///
    /// Expected:
    /// - 25 high, the text 12 from the left and 5 from the top; a border of 1 at the top alone in colorNeutralStroke2; the ground
    ///   colorNeutralBackground3; the text 12 high in the font.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StatusBar_TakesTheTokens()
    {
        FluentColors light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Fluent.StatusBar(text = Elements.Text("Ready"))), Options(Light));
        _ = app.PumpAndSettle();
        NodeHandle bar = app.FindByRole(SemanticsRole.Status)[0].Node;
        NodeVisual look = VisualOf(app, bar);
        Rect inner = app.Tree.GetRect(text.Node);

        Assert.Equal(25f, app.Tree.GetRect(bar).Height);
        Assert.Equal((12f, 5f), (inner.X, inner.Y));
        Assert.Equal(((Paint?)light.ColorNeutralBackground3, (Paint?)light.ColorNeutralStroke2), (look.Background, look.BorderPaint));
        Assert.Equal(12f, app.Tree.TextStyleOf(text.Node).Size);
    }

    /// <summary>
    /// A switch between the light and the dark theme allocates nothing and lays nothing out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app whose theme a signal gives, of a pips pager with its buttons, a pager control with a row of page buttons, one
    ///   with a number box, one with a select, and a status bar; both themes shown once.
    ///
    /// Steps:
    /// - Set the dark theme and read whether a layout is queued; pump. Under <c>PerformanceAssert.DoesNotAllocate</c>, 50 runs: set
    ///   the light theme and pump, set the dark theme and pump.
    ///
    /// Expected:
    /// - No layout is queued; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThemeSwitch_AllocatesNothing_AndLaysNothingOut()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> theme = Signal.Create(light);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(theme);
                return All();
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        theme.Set(dark);
        _ = app.PumpAndSettle();
        theme.Set(light);
        _ = app.PumpAndSettle();

        theme.Set(dark);
        int queued = app.Tree.MainWindow.LayoutRoots.Count;
        _ = app.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(50, _ =>
        {
            theme.Set(light);
            _ = app.PumpAndSettle();
            theme.Set(dark);
            _ = app.PumpAndSettle();
        });

        Assert.Equal(0, queued);
    }

    /// <summary>
    /// A change of the selected page allocates nothing in the pips pager and in the row of page buttons, with the frames of the bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of a pips pager and a pager control with a row of page buttons, both of five pages and of one selected page;
    ///   each page shown once.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 50 runs: select the second page, pump 16 ms twice, select the first, and pump
    ///   16 ms twice.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Selection_AllocatesNothing()
    {
        Signal<int> selected = Signal.Create(0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.PipsPager(Signal.Create(5), selected), Panel(Signal.Create(5), selected)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Go(1);
        Go(0);

        _ = PerformanceAssert.DoesNotAllocate(50, _ =>
        {
            Go(1);
            Go(0);
        });
        _ = app.PumpAndSettle();

        void Go(int page)
        {
            selected.Set(page);
            app.Pump(TimeSpan.FromMilliseconds(16));
            app.Pump(TimeSpan.FromMilliseconds(16));
        }
    }

    /// <summary>
    /// Under ten pages, the field of the page is the theme's select: Fluent's box, 32 high, at least WinUI's 64 wide in place of the
    /// 250 of a select of its own, with the pages as its options.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a pager control of five pages, the third selected, and of a <see cref="Fluent.Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?, InputAppearance, InputSize?)"/>.
    ///
    /// Steps:
    /// - Pump; read the two boxes. Click the pager's; pump; click the option "5"; pump.
    ///
    /// Expected:
    /// - The pager's box is as high as the select's, from 64 to less than 250 wide, and has its fill and border. The list offers the
    ///   five pages, and the click selects the fifth.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PagerControl_UnderTenPages_ShowsTheThemesSelect()
    {
        Signal<int> selected = Signal.Create(2);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(Fluent.PagerControl(Signal.Create(5), selected), Fluent.Select(Signal.Create("A"), ["A", "B"], static s => Elements.Text(s)))
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        List<NodeHandle> boxes = [.. app.FindByRole(SemanticsRole.ComboBox).Select(static e => e.Node)];
        (Rect pager, Rect alone) = (app.Tree.GetRect(boxes[0]), app.Tree.GetRect(boxes[1]));
        (NodeVisual look, NodeVisual theirs) = (VisualOf(app, boxes[0]), VisualOf(app, boxes[1]));

        Assert.Equal(alone.Height, pager.Height);
        Assert.InRange(pager.Width, 64, 249);
        Assert.Equal((theirs.Background, theirs.BorderPaint), (look.Background, look.BorderPaint));

        app.Pointer.Click(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.PumpAndSettle();
        Element[] offered = app.FindByRole(SemanticsRole.ListBoxItem).ToArray();
        Assert.Equal(5, offered.Length);
        app.Pointer.Click(offered[4]);
        _ = app.PumpAndSettle();

        Assert.Equal(4, selected.Peek());
    }

    /// <summary>
    /// The pagers and the status bar match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 480 x 400 with WARP, of a pips pager with its buttons, a neutral and a brand one without them, a pager control
    ///   with a row of page buttons, one with a number box, one of five pages, which shows a select, and a status bar under each
    ///   other. The OS's appearance is light, dark, or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Pump, and compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-pager-(light, dark, or high-contrast).png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="look">The variant's part of the golden's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task Pagers_EachVariant_MatchesItsGolden(ThemeVariant variant, string look)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () => All().Width(480).Height(400),
            Options(Os(variant)) with
            {
                Width = 480,
                Height = 400,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"fluent-pager-{look}.png");
    }

    private static SystemAppearance Os(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // A pips pager of three pages with both buttons shown.
    private static Element WithArrows(int selected, PipsPagerAppearance appearance = PipsPagerAppearance.Neutral) =>
        Fluent.PipsPager(
            Signal.Create(3),
            Signal.Create(selected),
            new PipsPagerOptions { PreviousButton = PagerButtonVisibility.Visible, NextButton = PagerButtonVisibility.Visible },
            appearance
        );

    private static Element All() =>
        Column(
                WithArrows(1),
                Fluent.PipsPager(Signal.Create(5), Signal.Create(1)),
                Fluent.PipsPager(Signal.Create(5), Signal.Create(2), appearance: PipsPagerAppearance.Brand),
                Panel(Signal.Create(20), Signal.Create(2)),
                Fluent.PagerControl(Signal.Create(20), Signal.Create(2), new PagerControlOptions { DisplayMode = PagerDisplayMode.NumberBox }),
                Fluent.PagerControl(Signal.Create(5), Signal.Create(2)),
                Fluent.StatusBar(Elements.Text("Ready"))
            )
            .Gap(12);

    private static Element Panel(IReadOnlySignal<int> count, Signal<int> selected) =>
        Fluent.PagerControl(count, selected, new PagerControlOptions { DisplayMode = PagerDisplayMode.ButtonPanel });

    // The pips or the page buttons, in the order of their pages.
    private static List<NodeHandle> Items(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.ListItem).OrderBy(e => app.AccessibilityOf(e).PositionInSet).Select(static e => e.Node)];

    // What a page button's draw function fills, in the button's own box, on whole pixels.
    private static List<(Rect Box, Color Color)> Bars(HeadlessApp app, NodeHandle button)
    {
        Rect box = app.Tree.GetRect(button);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, button).Draw!(new DrawingContext(list, button), new Rect(0, 0, box.Width, box.Height));
        var drawn = new List<(Rect, Color)>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            Assert.Equal(CommandTag.Shape, tag);
            ShapeCommand shape = reader.ReadShape();
            drawn.Add((new Rect(shape.X, shape.Y, shape.Width, shape.Height), shape.Fill));
        }

        return drawn;
    }

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
