using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The two layouts of the Fluent info bar (row B6, design §13.1, "Theme", "InfoBar"): one line while its parts fit at their own widths,
// and Fluent v9's multiline MessageBar when they do not (react-message-bar at 1f59fc2: useMessageBarReflow.ts,
// useMessageBarStyles.styles.ts lines 44 to 60, useMessageBarActionsStyles.styles.ts lines 28 to 35).
public sealed class FluentInfoBarWrapTests
{
    // Windows' black high-contrast theme.
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0xFFFF00),
        GrayText: Color.FromRgb(0x00FF00),
        Highlight: Color.FromRgb(0x008000),
        HighlightText: Color.FromRgb(0xFFFFFF),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// An info bar whose parts fit is one line with every part across its middle; one that is too narrow puts the icon, the text, and
    /// the close button at its top and the action on a line of its own at its end, with Fluent v9's spaces.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the case's width with an open info bar titled "Offline", with the message "Check the cable." and
    ///   an action, a box of 80 × 24.
    ///
    /// Steps:
    /// - Settle; read the boxes of the parts in the bar.
    ///
    /// Expected:
    /// - 500 wide: the title and the message on one line, then the action, then the close button, each across the bar's middle; the
    ///   bar is 36 high.
    /// - 300 and 180 wide: the icon, the title, and the close button at 11 (the border of 1 and the padding of 10); the message at the
    ///   title's start, right below it, also at 300, where it would fit after the title (the owner's decision); the action 10 below
    ///   the higher of the text and the close button, ending 13 before the bar's end (the padding of 12 and the border), with 8 and
    ///   the border below it.
    /// </remarks>
    /// <param name="width">The bar's width.</param>
    /// <param name="wraps">Whether the action goes below.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(500, false)]
    [InlineData(300, true)]
    [InlineData(180, true)]
    public async Task Bar_PutsItsPartsOnOneLineOrTheActionBelow(float width, bool wraps)
    {
        await using Scene scene = await Scene.StartAsync(width);

        (Rect icon, Rect title, Rect message, Rect action, Rect close) = (scene.Icon, scene.Title, scene.Message, scene.Action, scene.Close);
        Assert.Equal(width, scene.Bar.Width);
        if (wraps)
        {
            Assert.Equal((11f, 11f, 11f), (icon.Y, title.Y, close.Y));
            Assert.Equal((title.X, Bottom(title)), (message.X, message.Y));
            Assert.Equal(Math.Max(Bottom(message), Bottom(close)) + 10, action.Y);
            Assert.Equal(width - 13, action.X + action.Width);
            Assert.Equal(width - 13, close.X + close.Width);
            Assert.Equal(Bottom(action) + 9, scene.Bar.Height);
        }
        else
        {
            Assert.All([icon, title, message, action, close], part => Assert.Equal(18f, part.Y + (part.Height / 2), 0.01f));
            Assert.Equal(36f, scene.Bar.Height);
            Assert.True(title.X + title.Width < message.X);
            Assert.True(message.X + message.Width < action.X);
            Assert.True(action.X + action.Width < close.X);
        }
    }

    /// <summary>
    /// A wrapped info bar with no action keeps the space below its text (Fluent v9's bottomReflowSpacer).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open info bar 140 wide titled "Offline" with the message "Check the cable." and no action.
    ///
    /// Steps:
    /// - Settle; read the boxes.
    ///
    /// Expected:
    /// - The title at 11, the message below it, and 8 and the border of 1 below the lower of the message and the close button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WrappedBar_WithNoAction_KeepsTheSpaceBelow()
    {
        await using Scene scene = await Scene.StartAsync(140, action: false);

        Assert.Equal(11f, scene.Title.Y);
        Assert.Equal(Bottom(scene.Title), scene.Message.Y);
        Assert.Equal(Math.Max(Bottom(scene.Message), Bottom(scene.Close)) + 9, scene.Bar.Height);
    }

    /// <summary>
    /// The bar changes its layout in the frame its width crosses the width of one line, and costs no second layout pass in the
    /// others: the width of one line is what the parts take at their own widths, the same from both sides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene at 500 wide, on one line.
    ///
    /// Steps:
    /// - Read what one line takes: the icon's start, and from the close button's end the bar's end, with the parts next to each other.
    ///   Make the bar that wide, 1 narrower, 2 narrower, and that wide again, one frame each; read the action's place and the
    ///   frame's layout passes.
    ///
    /// Expected:
    /// - One line and one pass; the action below and two passes; the same and one pass; one line and two passes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bar_CrossingOneLinesWidth_ChangesInThatFrameAlone()
    {
        await using Scene scene = await Scene.StartAsync(500);

        // The text's row takes the room left; its own content ends 12 after the message.
        float room = scene.Action.X - (scene.Message.X + scene.Message.Width + 12);
        float line = MathF.Ceiling(500 - room);
        var seen = new List<(bool Below, int Passes)>();
        foreach (float width in new[] { line, line - 1, line - 2, line })
        {
            scene.Width.Set(width);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            seen.Add((scene.Action.Y > scene.Close.Y + scene.Close.Height, scene.App.Frames.LayoutPasses));
        }

        _ = scene.App.PumpAndSettle();
        Assert.Equal([(false, 1), (true, 2), (true, 1), (false, 2)], seen);
    }

    /// <summary>
    /// The action keeps the focus when the bar wraps and unwraps, and the keyboard goes through the parts as they are seen: the
    /// action before the close button on one line, and after it when the bar is wrapped, as Fluent v9 renders them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene at 500 wide, whose action takes the focus.
    ///
    /// Steps:
    /// - Focus the action; make the bar 180 wide and settle; read the focus; read which of the action and the close button comes first
    ///   among the bar's children; make it 500 wide and settle; read both again.
    ///
    /// Expected:
    /// - The action has the focus in both; the close button is first at 180, the action at 500.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Action_WhenTheBarWraps_KeepsTheFocusAndGoesAfterTheCloseButton()
    {
        await using Scene scene = await Scene.StartAsync(500);
        Assert.True(scene.App.Focus(scene.ActionNode));
        var seen = new List<(bool Focused, bool ActionFirst)>();
        foreach (float width in new[] { 180f, 500f })
        {
            scene.Width.Set(width);
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.App.Tree.MainWindow.Focus.Focused == scene.ActionNode.Node, scene.ActionIsBeforeClose));
        }

        Assert.Equal([(true, false), (true, true)], seen);
    }

    /// <summary>
    /// An action that gets narrower or wider changes the bar's layout as the bar's own width does, from the wrapped layout too, where
    /// the action's line stays as wide as the bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene at 300 wide, wrapped: one line would take about 344 with the action of 80.
    ///
    /// Steps:
    /// - Make the action 20, 30, and 80 wide, one frame each; read the action's place and the frame's layout passes.
    ///
    /// Expected:
    /// - One line and two passes; the same and one pass; the action below and two passes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Action_ChangingItsWidth_ChangesTheLayoutBothWays()
    {
        await using Scene scene = await Scene.StartAsync(300);
        Assert.True(scene.Action.Y > scene.Close.Y + scene.Close.Height);
        var seen = new List<(bool Below, int Passes)>();
        foreach (float width in new[] { 20f, 30f, 80f })
        {
            scene.ActionWidth.Set(width);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            seen.Add((scene.Action.Y > scene.Close.Y + scene.Close.Height, scene.App.Frames.LayoutPasses));
        }

        _ = scene.App.PumpAndSettle();
        Assert.Equal([(false, 2), (false, 1), (true, 2)], seen);
    }

    /// <summary>
    /// A bar that is only as wide as its content goes back to one line when there is room for it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with the bar in a row, where it shrinks and does not grow, 500 wide.
    ///
    /// Steps:
    /// - Read the bar's width; make the row 180 wide and settle; read the action's place; make it 500 wide and settle; read the
    ///   width and the action's place.
    ///
    /// Expected:
    /// - The action is below at 180; at 500, the bar has the first width and the action is on its line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BarAsWideAsItsContent_WithRoomAgain_IsOneLine()
    {
        await using Scene scene = await Scene.StartAsync(500, stretch: false);
        float before = scene.Bar.Width;
        scene.Width.Set(180);
        _ = scene.App.PumpAndSettle();
        bool below = scene.Action.Y > scene.Close.Y + scene.Close.Height;
        scene.Width.Set(500);
        _ = scene.App.PumpAndSettle();

        Assert.True(before < 500);
        Assert.True(below);
        Assert.Equal(before, scene.Bar.Width, 0.01f);
        Assert.Equal(36f, scene.Bar.Height);
    }

    /// <summary>
    /// Resizing the bar allocates nothing, on one line, wrapped, and across the change (design §2.13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, whose bar was made 180 and 500 wide in turn, so that both layouts have been used.
    ///
    /// Steps:
    /// - Run frames at 500 and 499, at 180 and 181, and at 180 and 500 in turn.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <param name="one">One width.</param>
    /// <param name="other">The other width.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(500, 499)]
    [InlineData(180, 181)]
    [InlineData(180, 500)]
    public async Task Resizing_AllocatesNothing(float one, float other)
    {
        await using Scene scene = await Scene.StartAsync(500);
        void Frame(int i)
        {
            scene.Width.Set((i & 1) == 0 ? one : other);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 20; i++)
        {
            Frame(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(200, Frame);
        _ = scene.App.PumpAndSettle();
    }

    /// <summary>
    /// The wrapped info bar in each variant matches its golden: a warning with an action, and an informational bar with none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 280 × 220 with WARP. The OS's appearance is light, dark, or Windows' black high-contrast theme, with no
    ///   accent color.
    ///
    /// Steps:
    /// - Settle; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-info-bar-wrapped-light.png, -dark.png, or -high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-info-bar-wrapped-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-info-bar-wrapped-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-info-bar-wrapped-high-contrast.png")]
    public async Task WrappedBar_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () =>
                Column(
                        Fluent.InfoBar(
                            Signal.Create(true),
                            new InfoBarContent("Offline")
                            {
                                Message = "Changes are kept on this device until the network is back.",
                                Severity = InfoSeverity.Warning,
                                Action = static () => Fluent.Button(Elements.Text("Retry"), static () => { }),
                            }
                        ),
                        Fluent.InfoBar(Signal.Create(true), new InfoBarContent("Saved") { Message = "All files are on the disk now." })
                    )
                    .Padding(16)
                    .Gap(16),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 280,
                Height = 280,
                ReduceMotion = true,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static float Bottom(Rect box) => box.Y + box.Height;

    // A window with an open info bar in a box whose width a signal gives: a column that stretches it, or a row. The boxes are in the
    // bar's border box.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly NodeHandle _bar;

        private Scene(HeadlessApp app, Signal<float> width, Signal<float> actionWidth, Element bar, Element action)
        {
            (App, Width, ActionWidth, ActionNode) = (app, width, actionWidth, action);
            _bar = Find(bar.Node, n => app.Tree.Nodes.GetRef(n).Visual?.Background is not null);
        }

        public HeadlessApp App { get; }

        public Signal<float> Width { get; }

        public Signal<float> ActionWidth { get; }

        public Element ActionNode { get; }

        public Rect Bar => App.Tree.GetRect(_bar);

        public Rect Icon => InBar(App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(_bar).FirstChild).FirstChild);

        public Rect Title => InBar(Leaves[0]);

        public Rect Message => InBar(Leaves[1]);

        public Rect Action => InBar(ActionNode.Node);

        public Rect Close => InBar(CloseNode);

        public bool ActionIsBeforeClose
        {
            get
            {
                for (NodeHandle child = App.Tree.Nodes.GetRef(_bar).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
                {
                    if (!Find(child, n => n == ActionNode.Node).IsNone)
                    {
                        return true;
                    }

                    if (!Find(child, n => n == CloseNode).IsNone)
                    {
                        return false;
                    }
                }

                return false;
            }
        }

        private NodeHandle CloseNode => Assert.Single(App.FindByRole(SemanticsRole.Button), b => b.Node != ActionNode.Node).Node;

        // The title and the message: the two texts of the row after the icon.
        private NodeHandle[] Leaves
        {
            get
            {
                NodeHandle row = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(_bar).FirstChild).NextSibling;
                NodeHandle title = App.Tree.Nodes.GetRef(row).FirstChild;
                return [title, App.Tree.Nodes.GetRef(title).NextSibling];
            }
        }

        public static async Task<Scene> StartAsync(float width, bool action = true, bool stretch = true)
        {
            Signal<float> size = Signal.Create(width);
            Signal<float> actionWidth = Signal.Create(80f);
            Element bar = default;
            Element button = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    bar = Fluent.InfoBar(
                        Signal.Create(true),
                        new InfoBarContent("Offline")
                        {
                            Message = "Check the cable.",
                            Action = action ? () => button = Box().Height(24).Focusable() : null,
                        }
                    );
                    Element box = stretch ? Column(bar) : Row(bar);
                    _ = Effect.Create(() => box.Width(size.Get()));
                    if (action)
                    {
                        _ = Effect.Create(() => button.Width(actionWidth.Get()));
                    }

                    return Column(box).AlignItems(AlignItems.FlexStart);
                },
                Options(Light)
            );
            _ = app.PumpAndSettle();
            return new Scene(app, size, actionWidth, bar, button);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Rect InBar(NodeHandle node)
        {
            Rect box = App.Tree.GetRect(node);
            for (NodeHandle parent = App.Tree.Nodes.GetRef(node).Parent; parent != _bar; parent = App.Tree.Nodes.GetRef(parent).Parent)
            {
                Rect outer = App.Tree.GetRect(parent);
                box = new Rect(box.X + outer.X, box.Y + outer.Y, box.Width, box.Height);
            }

            return box;
        }

        private NodeHandle Find(NodeHandle node, Func<NodeHandle, bool> match)
        {
            if (match(node))
            {
                return node;
            }

            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                NodeHandle found = Find(child, match);
                if (!found.IsNone)
                {
                    return found;
                }
            }

            return default;
        }
    }
}
