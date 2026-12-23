using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent menu bar (Issue #1324, design §13.1, "The menu bar's look"): the bar and its items as WinUI's MenuBar, with WinUI's
// colors read from the Fluent 2 tokens; the menus as the Fluent menu, with the two kinds of entry the data form adds.
public sealed class FluentMenuBarTests
{
    /// <summary>
    /// The bar and its items take WinUI's sizes and, in light, the colors of the Fluent tokens WinUI's resources map to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a menu bar of two items "File" and "Edit", "Edit" disabled.
    ///
    /// Steps:
    /// - Pump; read the bar and the items.
    ///
    /// Expected:
    /// - The bar: 40 high, colorSubtleBackground. The first item: 4 from the bar's left and top, 32 high, its content 10 and 6 inside, no frame,
    ///   corners borderRadiusMedium, colorNeutralForeground1 on colorSubtleBackground, Body1's size. The second item: 8 after the
    ///   first. Hovered colorSubtleBackgroundHover with colorNeutralForeground1; pressed colorSubtleBackgroundPressed with
    ///   colorNeutralForeground2; open colorSubtleBackgroundPressed with no text color; disabled colorNeutralForegroundDisabled;
    ///   focus-visible the buttons' ring of strokeWidthThick.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BarAndItems_TakeWinUisValues()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Element bar = default;
        Element file = default;
        Element edit = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    bar = Fluent.MenuBar(
                        file = Fluent.MenuBarItem(Primitive.AccessText("_File"), static () => Fluent.MenuList()),
                        edit = Fluent.MenuBarItem(Primitive.AccessText("_Edit"), static () => Fluent.MenuList()).Disabled(true)
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        FluentColors c = light.Colors;
        Rect barRect = app.Tree.GetRect(bar.Node);
        Rect fileRect = app.Tree.GetRect(file.Node);
        Rect editRect = app.Tree.GetRect(edit.Node);
        Assert.Equal(40f, barRect.Height);
        Assert.Equal((Paint?)c.ColorSubtleBackground, Visual(app, bar).Background);
        Assert.Equal((4f, 4f, 32f), (fileRect.X, fileRect.Y, fileRect.Height));
        Assert.Equal(8f, editRect.X - (fileRect.X + fileRect.Width));
        Rect content = app.Tree.Nodes.GetRef(First(app, file.Node)).Layout.Rect;
        Assert.Equal((10f, 6f, 0f), (content.X, content.Y, app.Tree.Nodes.GetRef(file.Node).Layout.Border.Left));

        NodeVisual item = Visual(app, file);
        Assert.Equal((Paint?)c.ColorSubtleBackground, item.Background);
        Assert.Equal(c.ColorNeutralForeground1, item.Foreground);
        Assert.Equal(new CornerRadii(light.Radii.BorderRadiusMedium), item.Radii);
        Assert.Equal(light.Typography.Body1.FontSize, app.Tree.TextStyleOf(First(app, file.Node)).Size);
        PseudoStyles states = item.States!;
        Assert.Equal(new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground1 }, states.Hovered);
        Assert.Equal(new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground2 }, states.Pressed);
        Assert.Equal(new PaintStyle { Background = c.ColorSubtleBackgroundPressed }, states.Rare!.Open);
        Assert.Equal(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled }, states.Disabled);
        Assert.Equal(ButtonLooks.FocusRing(light, light.Sizes.StrokeWidths.StrokeWidthThick), states.Focus!.FocusVisible!.Value.InnerRing);
    }

    /// <summary>
    /// In high contrast, an item has a frame of 2 of ButtonText, the OS's colors in its states, and the room inside that leaves the
    /// item 32 high.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast with a menu bar of one item "File".
    ///
    /// Steps:
    /// - Pump; read the item.
    ///
    /// Expected:
    /// - A frame of 2 of ButtonText (colorNeutralForegroundOnBrand), text ButtonText, its content still 10 and 6 inside (8 and 4 within the frame), 32 high. Hovered and pressed:
    ///   ButtonFace (colorBrandBackground) with Highlight's frame and text. Open: ButtonFace with Highlight's frame. Disabled:
    ///   GrayText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Item_InHighContrast_TakesTheOsColors()
    {
        Element file = default;
        IReadOnlySignal<FluentTheme> theme = default!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                theme = FluentTheme.UseForControl();
                return Column(Fluent.MenuBar(file = Fluent.MenuBarItem(Primitive.AccessText("_File"), static () => Fluent.MenuList())));
            },
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();

        FluentColors c = theme.Get().Colors;
        Color buttonText = c.ColorNeutralForegroundOnBrand;
        Color highlight = c.ColorBrandBackgroundHover;
        NodeVisual item = Visual(app, file);
        float border = app.Tree.Nodes.GetRef(file.Node).Layout.Border.Left;
        Assert.Equal((2f, (Paint?)buttonText, buttonText), (border, item.BorderPaint, item.Foreground!.Value));
        Rect content = app.Tree.Nodes.GetRef(First(app, file.Node)).Layout.Rect;
        Assert.Equal((10f, 6f, 32f), (content.X, content.Y, app.Tree.GetRect(file.Node).Height));
        var hovered = new PaintStyle
        {
            Background = c.ColorBrandBackground,
            BorderPaint = highlight,
            Foreground = highlight,
        };
        Assert.Equal(hovered, item.States!.Hovered);
        Assert.Equal(hovered, item.States.Pressed);
        Assert.Equal(new PaintStyle { Background = c.ColorBrandBackground, BorderPaint = highlight }, item.States.Rare!.Open);
        Assert.Equal(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled }, item.States.Disabled);
    }

    /// <summary>
    /// A menu bar made from data opens Fluent menus: an action entry shows its keys at its end in caption1 of
    /// colorNeutralForeground3, a submenu entry its chevron, and each entry has the Fluent item's look.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a data menu bar of one menu "Edit": an action entry "Copy" that names TextActions.Copy, a
    ///   separator, a command entry "Wrap" checked, a submenu "More" with one command entry, and a disabled submenu "Gone". Below
    ///   it, a focused text field.
    ///
    /// Steps:
    /// - Press F10 and Down; read the entries and their parts.
    ///
    /// Expected:
    /// - The entries are read as "Copy" with the keyboard shortcut "Ctrl+C", "Wrap" checked, and "More". "Copy" is at least 32 high,
    ///   colorNeutralForeground2 on colorNeutralBackground1; its keys end 8 before its right edge (its padding of 6 and the content's 2,
    ///   as Fluent's secondary content), in caption1's size of colorNeutralForeground3, colorNeutralForeground3Hover under the
    ///   pointer, and colorNeutralForeground3 still while the item is hovered. "More" holds two chevrons of 20 on each other, the
    ///   filled one hidden at rest; while the item is hovered or its submenu open, the filled one shows (opacity 1) and the regular
    ///   one hides (opacity 0); its open look is the hovered one. The disabled "Gone" keeps its regular chevron: neither has a look
    ///   that follows the item.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DataMenu_OpensFluentEntries()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element bar = Fluent.MenuBar([
                    new AppSubmenu(
                        static () => "_Edit",
                        static () =>
                            [
                                new AppMenuAction(new TextActions.Copy()) { Title = static () => "Copy" },
                                AppMenuSeparator.Instance,
                                new AppMenuCommand(static () => "Wrap") { OnSelect = static () => { }, Checked = Signal.Create(true) },
                                new AppSubmenu(
                                    static () => "More",
                                    static () => [new AppMenuCommand(static () => "Less") { OnSelect = static () => { } }]
                                ),
                                new AppSubmenu(static () => "Gone", static () => []) { Enabled = false },
                            ]
                    ),
                ]);
                focused = Primitive.TextField(Signal.Create("abc")).Width(200);
                return Column(bar, focused);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.Keyboard.Press(Key.F10);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();

        Element copy = Assert.Single(app.FindByRole(SemanticsRole.MenuItem, "Copy"));
        Element wrap = Assert.Single(app.FindByRole(SemanticsRole.MenuItemCheckBox, "Wrap"));
        Element more = Assert.Single(app.FindByRole(SemanticsRole.MenuItem, "More"));
        Assert.Equal("Ctrl+C", app.AccessibilityOf(copy).KeyboardShortcut);
        Assert.True(app.AccessibilityOf(wrap).States.HasFlag(SemanticsStates.Checked));

        FluentColors c = light.Colors;
        NodeVisual item = Visual(app, copy);
        Assert.True(app.Tree.GetRect(copy.Node).Height >= 32);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, item.Background);
        Assert.Equal(c.ColorNeutralForeground2, item.Foreground);
        NodeHandle shown = app.Tree.Nodes.GetRef(First(app, First(app, First(app, copy.Node)))).LastChild;
        NodeHandle keys = First(app, shown);
        Assert.Equal(app.Tree.GetRect(copy.Node).Width - 8, LeftIn(app, keys, copy.Node) + app.Tree.GetRect(keys).Width);
        Assert.Equal(light.Typography.Caption1.FontSize, app.Tree.TextStyleOf(keys).Size);
        Assert.Equal(c.ColorNeutralForeground3, VisualOf(app, shown).Foreground);
        Assert.Equal(c.ColorNeutralForeground3Hover, VisualOf(app, shown).States!.Hovered!.Value.Foreground);
        Assert.Equal(c.ColorNeutralForeground3, VisualOf(app, shown).States!.Group!.Hovered!.Value.Foreground);

        NodeVisual moreLook = Visual(app, more);
        Assert.Equal(moreLook.States!.Hovered, moreLook.States.Rare!.Open);
        NodeHandle chevrons = app.Tree.Nodes.GetRef(First(app, more.Node)).LastChild;
        NodeHandle regular = First(app, chevrons);
        NodeHandle filled = app.Tree.Nodes.GetRef(regular).NextSibling;
        Assert.Equal((20f, 20f), (app.Tree.GetRect(chevrons).Width, app.Tree.GetRect(chevrons).Height));
        Assert.Equal((1f, 0f), (VisualOf(app, regular).Opacity, VisualOf(app, filled).Opacity));
        Assert.Equal(app.Tree.GetRect(regular), app.Tree.GetRect(filled));
        GroupStyles filledLooks = VisualOf(app, filled).States!.Group!;
        GroupStyles regularLooks = VisualOf(app, regular).States!.Group!;
        Assert.Equal((1f, 1f), (filledLooks.Hovered!.Value.Opacity, filledLooks.Rare!.Open!.Value.Opacity));
        Assert.Equal((0f, 0f), (regularLooks.Hovered!.Value.Opacity, regularLooks.Rare!.Open!.Value.Opacity));

        Element gone = Assert.Single(app.FindByRole(SemanticsRole.MenuItem, "Gone"));
        NodeHandle goneRegular = First(app, app.Tree.Nodes.GetRef(First(app, gone.Node)).LastChild);
        NodeHandle goneFilled = app.Tree.Nodes.GetRef(goneRegular).NextSibling;

        // A node with no look of its own has no visual: the regular chevron of the disabled item is drawn as it is.
        NodeVisual? goneRegularLook = app.Tree.Nodes.GetRef(goneRegular).Visual;
        NodeVisual goneFilledLook = VisualOf(app, goneFilled);
        Assert.Equal((1f, 0f), (goneRegularLook?.Opacity ?? 1f, goneFilledLook.Opacity));
        Assert.Null(goneRegularLook?.States?.Group);
        Assert.Null(goneFilledLook.States?.Group);
    }

    /// <summary>
    /// In high contrast, an action entry's keys turn HighlightText while the entry is hovered, as Fluent v9's slots under forced
    /// colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast with a data menu bar of one menu "Edit" holding an action entry "Copy" that names
    ///   TextActions.Copy. Below it, a focused text field.
    ///
    /// Steps:
    /// - Press F10 and Down; read the keys' look.
    ///
    /// Expected:
    /// - The keys are colorNeutralForeground3 (the OS's WindowText), and HighlightText (colorNeutralForeground1Hover) while the entry
    ///   is hovered.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ActionKeys_InHighContrast_TurnHighlightTextWhileTheEntryIsHovered()
    {
        Element focused = default;
        IReadOnlySignal<FluentTheme> theme = default!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                theme = FluentTheme.UseForControl();
                Element bar = Fluent.MenuBar([
                    new AppSubmenu(static () => "_Edit", static () => [new AppMenuAction(new TextActions.Copy()) { Title = static () => "Copy" }]),
                ]);
                focused = Primitive.TextField(Signal.Create("abc")).Width(200);
                return Column(bar, focused);
            },
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.Keyboard.Press(Key.F10);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();

        Element copy = Assert.Single(app.FindByRole(SemanticsRole.MenuItem, "Copy"));
        NodeHandle shown = app.Tree.Nodes.GetRef(First(app, First(app, First(app, copy.Node)))).LastChild;
        FluentColors c = theme.Get().Colors;
        Assert.Equal((DarkContrast.WindowText, DarkContrast.HighlightText), (c.ColorNeutralForeground3, c.ColorNeutralForeground1Hover));
        Assert.Equal(c.ColorNeutralForeground3, VisualOf(app, shown).Foreground);
        Assert.Equal(c.ColorNeutralForeground1Hover, VisualOf(app, shown).States!.Group!.Hovered!.Value.Foreground);
    }

    /// <summary>
    /// A Fluent menu bar, chosen with F10 or with its second menu open, matches its golden in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 360 x 240 with WARP and a data menu bar of "File", "Edit", and a disabled "View". "Edit" is open: an action
    ///   entry "Copy" that names TextActions.Copy, a separator, a command entry "Wrap" checked, and a submenu "More". Below it, a
    ///   focused text field. The OS's appearance is light, dark, or a high-contrast theme.
    ///
    /// Steps:
    /// - Press F10, which chooses "File" and shows the access keys; or press F10, Right, and Down, which opens "Edit". Pump; compare
    ///   the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-menubar-chosen-{light,dark,high-contrast}.png (the focus ring and the underlines), or
    ///   fluent-menubar-open-{light,dark,high-contrast}.png (the open item, the entries, and the disabled item).
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="open">Whether "Edit" is open; otherwise only F10 is pressed.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-menubar-chosen-light.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-menubar-chosen-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-menubar-chosen-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-menubar-open-light.png")]
    [InlineData(ThemeVariant.Dark, true, "fluent-menubar-open-dark.png")]
    [InlineData(ThemeVariant.HighContrast, true, "fluent-menubar-open-high-contrast.png")]
    public async Task MenuBar_EachVariant_MatchesItsGolden(ThemeVariant variant, bool open, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element bar = Fluent.MenuBar([
                    new AppSubmenu(static () => "_File", static () => [new AppMenuCommand(static () => "Open") { OnSelect = static () => { } }]),
                    new AppSubmenu(
                        static () => "_Edit",
                        static () =>
                            [
                                new AppMenuAction(new TextActions.Copy()) { Title = static () => "_Copy" },
                                AppMenuSeparator.Instance,
                                new AppMenuCommand(static () => "_Wrap") { OnSelect = static () => { }, Checked = Signal.Create(true) },
                                new AppSubmenu(
                                    static () => "_More",
                                    static () => [new AppMenuCommand(static () => "Less") { OnSelect = static () => { } }]
                                ),
                            ]
                    ),
                    new AppSubmenu(static () => "_View", static () => []) { Enabled = false },
                ]);
                focused = Primitive.TextField(Signal.Create("abc")).Width(200);
                return Column(bar, focused);
            },
            Options(os) with
            {
                Width = 360,
                Height = 240,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.Keyboard.Press(Key.F10);
        if (open)
        {
            _ = app.Keyboard.Press(Key.Right);
            _ = app.Keyboard.Press(Key.Down);
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The node's left edge from the ancestor's: a node's rectangle is from its parent's.
    private static float LeftIn(HeadlessApp app, NodeHandle node, NodeHandle ancestor)
    {
        float left = 0;
        for (NodeHandle at = node; at != ancestor; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            left += app.Tree.GetRect(at).X;
        }

        return left;
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
