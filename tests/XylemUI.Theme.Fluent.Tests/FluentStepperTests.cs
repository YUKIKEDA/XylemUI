using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent stepper and the split view's splitter (design §13.1, "Stepper と区切りの値", and the owner's answers to row B3's
// questions 7, 8, a, b, c, and d on Issue #1089): the circle, the name, and the line of each state, the values that stay in Compact,
// the high-contrast overrides, the splitter's line and band, the app's own splitter, and the goldens.
public sealed class FluentStepperTests
{
    // A color no theme uses, for the app's splitter.
    private static readonly Color Red = Color.FromRgb(0xFF0000);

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

    // The five steps of the tests: done, selected, in error, plain, and disabled.
    private static readonly string[] Steps = ["a", "b", "c", "d", "e"];

    /// <summary>
    /// Each step's circle, mark, name, and line take the table's values for its state, and Compact changes none of the sizes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in Standard or Compact, of a horizontal stepper not taken in order of five steps: "a" done, "b"
    ///   selected, "c" in error, "d" plain, and "e" disabled.
    ///
    /// Steps:
    /// - Pump; read each step's circle, mark, name, line, and focus look, and the steps' places.
    ///
    /// Expected:
    /// - Each circle 24 by 24 with round corners and a border of 1; fills colorCompoundBrandBackground, the same,
    ///   colorStatusDangerBackground3, transparent, and transparent; borders the fill for the first three, then
    ///   colorNeutralStrokeAccessible and colorNeutralStrokeDisabled; marks colorNeutralForegroundOnBrand three times, then
    ///   colorNeutralForeground2 and colorNeutralForegroundDisabled.
    /// - The marks are the check mark, "2", the exclamation mark, "4", and "5".
    /// - The names colorNeutralForeground2, colorNeutralForeground1, colorStatusDangerForeground1, colorNeutralForeground2, and
    ///   colorNeutralForegroundDisabled, the selected one's weight 600 (body1Strong) and the others' 400 (body1).
    /// - The line after "a" colorCompoundBrandStroke and the others colorNeutralStroke1; each 16 by 1, 8 after its step's box, at
    ///   15 from its top (the padding 4 and the circle's center); the last step's line 0 long; each step 32 before the next.
    /// - Each step's padding 4, its corners 4 (borderRadiusMedium), and its focus-visible ring 2 of colorStrokeFocus2.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task Stepper_EachState_TakesTheTablesValues(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        var names = new Element[5];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                return MakeStepper(names, SemanticsOrientation.Horizontal);
            },
            Options(Light) with
            {
                Width = 760,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle[] steps = Array.ConvertAll(names, n => StepOf(app, n));
        NodeHandle[] circles = Array.ConvertAll(steps, s => First(app, s));
        NodeHandle[] lines = Array.ConvertAll(steps, s => app.Tree.Nodes.GetRef(s).LastChild);
        Assert.All(circles, n => Assert.Equal((24f, 24f), (app.Tree.GetRect(n).Width, app.Tree.GetRect(n).Height)));
        Assert.All(circles, n => Assert.Equal(new CornerRadii(10_000), VisualOf(app, n).Radii));
        Assert.All(circles, n => Assert.Equal(1f, app.Tree.Nodes.GetRef(n).Layout.Border.Left));
        Paint brand = c.ColorCompoundBrandBackground;
        Paint danger = c.ColorStatusDangerBackground3;
        Assert.Equal(
            [brand, brand, danger, c.ColorTransparentBackground, c.ColorTransparentBackground],
            Array.ConvertAll(circles, n => VisualOf(app, n).Background!.Value)
        );
        Assert.Equal(
            [brand, brand, danger, c.ColorNeutralStrokeAccessible, c.ColorNeutralStrokeDisabled],
            Array.ConvertAll(circles, n => VisualOf(app, n).BorderPaint!.Value)
        );
        Assert.Equal(
            [
                c.ColorNeutralForegroundOnBrand,
                c.ColorNeutralForegroundOnBrand,
                c.ColorNeutralForegroundOnBrand,
                c.ColorNeutralForeground2,
                c.ColorNeutralForegroundDisabled,
            ],
            Array.ConvertAll(circles, n => VisualOf(app, n).Foreground!.Value)
        );
        Assert.Equal(["", "2", "", "4", "5"], Array.ConvertAll(circles, n => TextUnder(app, n)));
        Assert.Equal(
            [
                c.ColorNeutralForeground2,
                c.ColorNeutralForeground1,
                c.ColorStatusDangerForeground1,
                c.ColorNeutralForeground2,
                c.ColorNeutralForegroundDisabled,
            ],
            Array.ConvertAll(names, n => VisualOf(app, app.Tree.Nodes.GetRef(n.Node).Parent).Foreground!.Value)
        );
        Assert.Equal([400, 600, 400, 400, 400], Array.ConvertAll(names, n => app.Tree.Nodes.GetRef(n.Node).Text!.Style.Font.Weight.Value));
        Assert.Equal(
            [c.ColorCompoundBrandStroke, c.ColorNeutralStroke1, c.ColorNeutralStroke1, c.ColorNeutralStroke1],
            Array.ConvertAll(lines[..4], n => VisualOf(app, n).Background!.Value)
        );
        for (int i = 0; i < 4; i++)
        {
            Rect step = app.Tree.GetRect(steps[i]);
            Assert.Equal(new Rect(step.Width + 8, 15, 16, 1), app.Tree.GetRect(lines[i]));
            Assert.Equal(step.X + step.Width + 32, app.Tree.GetRect(steps[i + 1]).X);
        }

        Assert.Equal(0f, app.Tree.GetRect(lines[4]).Width);
        Assert.All(steps, s =>
        {
            Assert.Equal((4f, 4f), (app.Tree.GetRect(First(app, s)).X, app.Tree.GetRect(First(app, s)).Y));
            Assert.Equal(new CornerRadii(4), VisualOf(app, s).Radii);
            Assert.Equal(new PaintStyle { InnerRing = new InnerRing(c.ColorStrokeFocus2, 2) }, VisualOf(app, s).States!.Focus!.FocusVisible);
        });
    }

    /// <summary>
    /// A vertical stepper puts each line below its step's circle, and a change of a step's state changes its circle and its line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the vertical stepper of the five steps, the state of "d" a signal at none.
    ///
    /// Steps:
    /// - Pump; read the lines and the steps' places; set "d" done and pump; read its circle, mark, and line.
    ///
    /// Expected:
    /// - Each line but the last 1 by 16, 8 below its step's box, at 15 from its left; each step 32 above the next.
    /// - After the change, the circle of "d" colorCompoundBrandBackground with the check mark, and its line colorCompoundBrandStroke.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stepper_Vertical_PutsTheLinesBelowAndFollowsTheState()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var names = new Element[5];
        Signal<StepState> stateOfD = default!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                stateOfD = Signal.Create(StepState.None);
                return MakeStepper(names, SemanticsOrientation.Vertical, stateOfD);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] steps = Array.ConvertAll(names, n => StepOf(app, n));
        for (int i = 0; i < 4; i++)
        {
            Rect step = app.Tree.GetRect(steps[i]);
            Assert.Equal(new Rect(15, step.Height + 8, 1, 16), app.Tree.GetRect(app.Tree.Nodes.GetRef(steps[i]).LastChild));
            Assert.Equal(step.Y + step.Height + 32, app.Tree.GetRect(steps[i + 1]).Y);
        }

        stateOfD.Set(StepState.Completed);
        _ = app.PumpAndSettle();

        NodeHandle circle = First(app, steps[3]);
        Assert.Equal((Paint)c.ColorCompoundBrandBackground, VisualOf(app, circle).Background);
        Assert.Equal("", TextUnder(app, circle));
        Assert.Equal((Paint)c.ColorCompoundBrandStroke, VisualOf(app, app.Tree.Nodes.GetRef(steps[3]).LastChild).Background);
    }

    /// <summary>
    /// In high contrast the filled circles take Highlight and HighlightText, the borders and the lines ButtonText, a step in error
    /// a Canvas circle with a ButtonText mark, and a disabled step GrayText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast, whose eight colors all differ, of the horizontal stepper of the five steps.
    ///
    /// Steps:
    /// - Pump; read each step's circle and line.
    ///
    /// Expected:
    /// - Fills Highlight, Highlight, Window (Canvas), transparent, and transparent; borders ButtonText four times and GrayText;
    ///   marks HighlightText, HighlightText, ButtonText, WindowText, and GrayText; every line ButtonText, the line after the step
    ///   that is done too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stepper_HighContrast_TakesTheSystemColors()
    {
        HighContrastColors hc = DarkContrast;
        var names = new Element[5];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => MakeStepper(names, SemanticsOrientation.Horizontal),
            Options(HighContrast) with
            {
                Width = 760,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle[] steps = Array.ConvertAll(names, n => StepOf(app, n));
        NodeHandle[] circles = Array.ConvertAll(steps, s => First(app, s));
        Paint clear = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, hc).Colors.ColorTransparentBackground;
        Assert.Equal([hc.Highlight, hc.Highlight, hc.Window, clear, clear], Array.ConvertAll(circles, n => VisualOf(app, n).Background!.Value));
        Assert.Equal(
            [hc.ButtonText, hc.ButtonText, hc.ButtonText, hc.ButtonText, hc.GrayText],
            Array.ConvertAll(circles, n => VisualOf(app, n).BorderPaint!.Value)
        );
        Assert.Equal(
            [hc.HighlightText, hc.HighlightText, hc.ButtonText, hc.WindowText, hc.GrayText],
            Array.ConvertAll(circles, n => VisualOf(app, n).Foreground!.Value)
        );
        Assert.All(steps[..4], s => Assert.Equal((Paint)hc.ButtonText, VisualOf(app, app.Tree.Nodes.GetRef(s).LastChild).Background));
    }

    /// <summary>
    /// The theme's splitter is a line of 1 in colorNeutralStroke1 in a band of 8, and a line of 2 in colorCompoundBrandStroke,
    /// centered on it, while the splitter is focused or dragged; the panes do not move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 300 by 100, of a split view of three panes side by side, or one over the other, with no options.
    ///
    /// Steps:
    /// - Pump; read both splitters' lines, their thick lines, and their bands; focus the first band and pump; read the thick lines
    ///   and the panes' places; press the second band at its line's center, pump, and read; focus the first band, pump, and read; release it.
    ///
    /// Expected:
    /// - Each line 1 thick across the view, colorNeutralStroke1; each thick line 2 thick at -0.5, transparent; each band 8 thick.
    /// - While the first is focused its thick line is colorCompoundBrandStroke and the second's transparent, and the lines and the
    ///   panes keep their places; while the second is pressed its thick line is colorCompoundBrandStroke, and stays so when the
    ///   focus moves to the first band during the drag.
    /// </remarks>
    /// <param name="orientation">The split view's axis.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SemanticsOrientation.Horizontal)]
    [InlineData(SemanticsOrientation.Vertical)]
    public async Task SplitView_ThemesSplitter_IsTheTablesLine(SemanticsOrientation orientation)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        bool across = orientation == SemanticsOrientation.Horizontal;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => view = MakeSplitView(new SplitViewOptions { Orientation = orientation }),
            Options(Light) with
            {
                Width = 300,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle[] lines = Lines(app, view);
        Assert.Equal(2, lines.Length);
        foreach (NodeHandle line in lines)
        {
            Rect rect = app.Tree.GetRect(line);
            Assert.Equal(1f, across ? rect.Width : rect.Height);
            Assert.Equal(across ? app.Tree.GetRect(view.Node).Height : app.Tree.GetRect(view.Node).Width, across ? rect.Height : rect.Width);
            Assert.Equal((Paint)c.ColorNeutralStroke1, VisualOf(app, line).Background);
            Rect thick = app.Tree.GetRect(First(app, line));
            Assert.Equal((2f, -0.5f), across ? (thick.Width, thick.X) : (thick.Height, thick.Y));
            Assert.Equal((Paint)c.ColorTransparentBackground, VisualOf(app, First(app, line)).Background);
        }

        IReadOnlyList<Element> bands = app.FindByRole(SemanticsRole.Separator);
        Assert.Equal(2, bands.Count);
        Assert.All(bands, b => Assert.Equal(8f, across ? app.Tree.GetRect(b.Node).Width : app.Tree.GetRect(b.Node).Height));
        Rect[] before = Array.ConvertAll(Children(app, view.Node), n => app.Tree.GetRect(n));

        Assert.True(app.Focus(bands[0]));
        _ = app.PumpAndSettle();
        Assert.Equal((Paint)c.ColorCompoundBrandStroke, VisualOf(app, First(app, lines[0])).Background);
        Assert.Equal((Paint)c.ColorTransparentBackground, VisualOf(app, First(app, lines[1])).Background);
        Assert.Equal(before, Array.ConvertAll(Children(app, view.Node), n => app.Tree.GetRect(n)));

        // The band lies centered on the line through a transform, which its rectangle does not hold.
        Rect line1 = Absolute(app, lines[1]);
        app.Pointer.Move((int)(line1.X + (line1.Width / 2)), (int)(line1.Y + (line1.Height / 2)));
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        Assert.Equal((Paint)c.ColorCompoundBrandStroke, VisualOf(app, First(app, lines[1])).Background);

        // The drag keeps the look when the focus leaves the band.
        Assert.True(app.Focus(bands[0]));
        _ = app.PumpAndSettle();
        Assert.Equal((Paint)c.ColorCompoundBrandStroke, VisualOf(app, First(app, lines[1])).Background);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// In high contrast the splitter's line is ButtonText, and Highlight while focused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast, whose eight colors all differ, of a split view of three panes side by side.
    ///
    /// Steps:
    /// - Pump; read the first line; focus the first band, pump, and read its thick line.
    ///
    /// Expected:
    /// - The line ButtonText; the thick line Highlight.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitView_HighContrast_TakesButtonTextAndHighlight()
    {
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => view = MakeSplitView(null),
            Options(HighContrast) with
            {
                Width = 300,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle line = Lines(app, view)[0];
        Assert.Equal((Paint)DarkContrast.ButtonText, VisualOf(app, line).Background);
        Assert.True(app.Focus(app.FindByRole(SemanticsRole.Separator)[0]));
        _ = app.PumpAndSettle();
        Assert.Equal((Paint)DarkContrast.Highlight, VisualOf(app, First(app, line)).Background);
    }

    /// <summary>
    /// An app's own splitter and band thickness win over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a split view of three panes side by side whose options make a red box 3 wide as the splitter
    ///   and set the band to 12.
    ///
    /// Steps:
    /// - Pump; read each splitter's slot and each band.
    ///
    /// Expected:
    /// - Each slot holds the app's red box, 3 wide, with no child; each band is 12 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitView_AppsSplitterAndBand_WinOverTheThemes()
    {
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => view = MakeSplitView(new SplitViewOptions { Splitter = _ => Box().Width(3).Background(Red), HitThickness = 12 }),
            Options(Light) with
            {
                Width = 300,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle[] slots = Array.FindAll(Children(app, view.Node), n => app.Tree.GetRect(n).Width == 3);
        Assert.Equal(2, slots.Length);
        Assert.All(slots, s =>
        {
            NodeHandle look = First(app, s);
            Assert.Equal((Paint)Red, VisualOf(app, look).Background);
            Assert.True(First(app, look).IsNone);
        });
        Assert.All(app.FindByRole(SemanticsRole.Separator), b => Assert.Equal(12f, app.Tree.GetRect(b.Node).Width));
    }

    /// <summary>
    /// The stepper's states and the split view's splitters match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 x 440 with WARP: the horizontal stepper of the five steps (done, selected, in error, plain, and
    ///   disabled); beside a vertical stepper of the same steps, a split view of three panes side by side whose first splitter has
    ///   the focus, and a split view of three panes one over the other. The OS's appearance is light, dark, or Windows' black
    ///   high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-stepper-light.png, fluent-stepper-dark.png, or fluent-stepper-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-stepper-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-stepper-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-stepper-high-contrast.png")]
    public async Task Stepper_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        MakeStepper(new Element[5], SemanticsOrientation.Horizontal),
                        Row(
                                MakeStepper(new Element[5], SemanticsOrientation.Vertical),
                                MakeSplitView(null).Width(200).Height(160),
                                MakeSplitView(new SplitViewOptions { Orientation = SemanticsOrientation.Vertical }).Width(200).Height(160)
                            )
                            .Gap(16)
                    )
                    .Padding(16)
                    .Gap(16),
            Options(os) with
            {
                Width = 760,
                Height = 440,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.FindByRole(SemanticsRole.Separator)[0]));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // A stepper of the five steps, not taken in order: "a" done, "b" selected, "c" in error, "d" plain or the state given, and "e"
    // disabled; each content a text. It writes each step's name into names.
    private static Element MakeStepper(Element[] names, SemanticsOrientation orientation, Signal<StepState>? stateOfD = null) =>
        Fluent.Stepper(
            Signal.Create<IReadOnlyList<string>>(Steps),
            s => s,
            Signal.Create("b"),
            look => names[look.Index.Get()] = Elements.Text(() => "Step " + look.Item.Get()),
            item => Elements.Text(() => "Content " + item.Get()),
            new StepperOptions<string>
            {
                Orientation = orientation,
                IsLinear = false,
                State = s =>
                    s switch
                    {
                        "a" => StepState.Completed,
                        "c" => StepState.Error,
                        "d" => stateOfD?.Get() ?? StepState.None,
                        _ => StepState.None,
                    },
                IsEnabled = s => s != "e",
            }
        );

    // A split view of three panes of equal weights, each a text.
    private static Element MakeSplitView(SplitViewOptions? options) =>
        Fluent.SplitView(
            Signal.Create<IReadOnlyList<string>>(["x", "y", "z"]),
            s => s,
            s => new SplitPane(Signal.Create(1d)) { Name = s },
            item => Elements.Text(() => "Pane " + item.Get()),
            options
        );

    // A step's node: the parent of the box around its name.
    private static NodeHandle StepOf(HeadlessApp app, Element name) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(name.Node).Parent).Parent;

    // The theme's splitter lines of a split view: the children of the slots among its children, the slots being the children whose
    // child has a child (the line's thick line); a pane's content is a text with no child.
    private static NodeHandle[] Lines(HeadlessApp app, Element view)
    {
        var lines = new List<NodeHandle>();
        foreach (NodeHandle child in Children(app, view.Node))
        {
            NodeHandle line = First(app, child);
            if (!line.IsNone && !First(app, line).IsNone)
            {
                lines.Add(line);
            }
        }

        return [.. lines];
    }

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            children.Add(child);
        }

        return [.. children];
    }

    // A node's rectangle in the window: its rectangle moved by each ancestor's.
    private static Rect Absolute(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        for (NodeHandle up = app.Tree.Nodes.GetRef(node).Parent; !up.IsNone; up = app.Tree.Nodes.GetRef(up).Parent)
        {
            Rect at = app.Tree.GetRect(up);
            rect = new Rect(rect.X + at.X, rect.Y + at.Y, rect.Width, rect.Height);
        }

        return rect;
    }

    // The text of the first text node under a node, depth first.
    private static string? TextUnder(HeadlessApp app, NodeHandle node)
    {
        ref UiNode at = ref app.Tree.Nodes.GetRef(node);
        if (at.Text is { } leaf)
        {
            return leaf.Text.ToString();
        }

        for (NodeHandle child = at.FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (TextUnder(app, child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
