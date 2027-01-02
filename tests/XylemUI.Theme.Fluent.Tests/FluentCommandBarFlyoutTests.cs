using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent command bar flyout (row B8, design §13.1, "The menu and toolbar group", "Theme"): Fluent v9's toolbar buttons and
// divider in the bar, its menu's items and separator in the list, both on its menu's surface.
public sealed class FluentCommandBarFlyoutTests
{
    /// <summary>
    /// The flyout takes Fluent v9's values: the menu's surface around the bar and the list, the bar's medium subtle buttons with the
    /// icon alone, the "More" button's square, and the menu's items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 600 × 400: an anchor and a standard flyout of "Cut", "Copy", and "Paste" with icons, and the secondary
    ///   "Bold" at true, a separator, and "Settings".
    ///
    /// Steps:
    /// - Open the flyout; pump; read the toolbar, its buttons, the menu, and its items shown.
    ///
    /// Expected:
    /// - The surface: at least 138 wide, its border of 1 and padding of 4 around the bar and the list, on colorNeutralBackground1
    ///   with a border of colorTransparentStroke. "Cut": 32 × 32, the subtle button's background. "More": 32 × 32, the subtle look.
    ///   The menu 4 under the bar; its first item at least 32 high on colorNeutralBackground1, 6 above the separator (the list's gap
    ///   of 2 and the separator's margin of 4).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CommandBarFlyout_TakesFluentsValues()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.CommandBarFlyout(Box().Width(100).Height(32), open, Primary(), Secondary()),
            Options(Light) with
            {
                Width = 600,
                Height = 400,
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle bar = app.FindByRole(SemanticsRole.Toolbar)[0].Node;
        NodeHandle menu = app.FindByRole(SemanticsRole.Menu)[0].Node;
        NodeHandle column = Parent(app, bar);
        NodeHandle surface = Parent(app, column);
        NodeHandle[] buttons = Children(app, bar);
        NodeHandle[] items = [.. Children(app, menu).Where(n => !app.Tree.Nodes.GetRef(n).HidesSubtree)];
        Rect barRect = app.Tree.GetRect(bar);
        Rect surfaceRect = app.Tree.GetRect(surface);
        Rect columnRect = app.Tree.GetRect(column);
        Rect menuRect = app.Tree.GetRect(menu);
        Rect cut = app.Tree.GetRect(buttons[0]);
        Rect more = app.Tree.GetRect(buttons[^1]);
        Rect firstItem = app.Tree.GetRect(items[0]);
        Rect secondItem = app.Tree.GetRect(items[1]);
        ButtonLooks subtle = ButtonLooks.Of(light, ButtonAppearance.Subtle);
        NodeVisual surfaceLook = VisualOf(app, surface);

        Assert.InRange(surfaceRect.Width, 138f, 600f);
        Assert.Equal((5f, 5f), (columnRect.X, columnRect.Y));
        Assert.Equal((Paint?)light.Colors.ColorNeutralBackground1, surfaceLook.Background);
        Assert.Equal((Paint?)light.Colors.ColorTransparentStroke, surfaceLook.BorderPaint);
        Assert.Equal((32f, 32f), (cut.Width, cut.Height));
        Assert.Equal(subtle.Background, VisualOf(app, buttons[0]).Background);
        Assert.Equal((32f, 32f), (more.Width, more.Height));
        Assert.Equal(subtle.Background, VisualOf(app, buttons[^1]).Background);
        Assert.Equal(4f, menuRect.Y - (barRect.Y + barRect.Height));
        Assert.InRange(firstItem.Height, 32f, 100f);
        Assert.Equal((Paint?)light.Colors.ColorNeutralBackground1, VisualOf(app, items[0]).Background);
        Assert.Equal(6f, secondItem.Y - (firstItem.Y + firstItem.Height));
    }

    /// <summary>
    /// The flyout is at most 440 wide, as WinUI's flyout bar (CommandBarFlyout_themeresources.xaml line 640): a bar of more items hides
    /// the ones that do not fit, and the list shows them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 800 × 400: an anchor and a standard flyout of sixteen buttons "Cut" with an icon, 32 wide each, and
    ///   the secondary "Settings".
    ///
    /// Steps:
    /// - Open the flyout; pump; read the surface's width, the bar's items shown, and the menu's items shown.
    ///
    /// Expected:
    /// - The surface 440 wide; fewer than sixteen buttons shown in the bar, and the menu shows the others, a line, and "Settings".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CommandBarFlyout_IsAtMost440Wide_AndOverflowsIntoTheList()
    {
        Signal<bool> open = Signal.Create(false);
        CommandBarItem[] primary = [.. Enumerable.Range(0, 16).Select(_ => (CommandBarItem)Button("Cut", FluentIcons.Cut20Regular))];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.CommandBarFlyout(Box().Width(100).Height(32), open, primary, [Button("Settings", FluentIcons.Settings20Regular)]),
            Options(Light) with
            {
                Width = 800,
                Height = 400,
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle bar = app.FindByRole(SemanticsRole.Toolbar)[0].Node;
        NodeHandle menu = app.FindByRole(SemanticsRole.Menu)[0].Node;
        NodeHandle surface = Parent(app, Parent(app, bar));
        int inBar = Children(app, bar).Count(n => !app.Tree.Nodes.GetRef(n).HidesSubtree) - 1;
        int inMenu = Children(app, menu).Count(n => !app.Tree.Nodes.GetRef(n).HidesSubtree);

        Assert.Equal(440f, app.Tree.GetRect(surface).Width);
        Assert.InRange(inBar, 1, 15);
        Assert.Equal(16 - inBar + 2, inMenu);
    }

    /// <summary>
    /// A Fluent command bar flyout, opened standard with its list and transient with its bar alone, matches its golden in light,
    /// dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 420 × 300 with WARP: an anchor 100 × 32 at 20 20, and a flyout of "Cut", "Copy", and "Paste" with icons,
    ///   and the secondary "Bold" at true, a separator, and "Settings", standard or transient. The OS's appearance is light, dark, or
    ///   a high-contrast theme.
    ///
    /// Steps:
    /// - Open the flyout; pump; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-commandbarflyout-{standard,transient}-{light,dark,high-contrast}.png.
    /// </remarks>
    /// <param name="mode">How the flyout shows.</param>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(FlyoutShowMode.Standard, ThemeVariant.Light, "fluent-commandbarflyout-standard-light.png")]
    [InlineData(FlyoutShowMode.Standard, ThemeVariant.Dark, "fluent-commandbarflyout-standard-dark.png")]
    [InlineData(FlyoutShowMode.Standard, ThemeVariant.HighContrast, "fluent-commandbarflyout-standard-high-contrast.png")]
    [InlineData(FlyoutShowMode.Transient, ThemeVariant.Light, "fluent-commandbarflyout-transient-light.png")]
    [InlineData(FlyoutShowMode.Transient, ThemeVariant.Dark, "fluent-commandbarflyout-transient-dark.png")]
    [InlineData(FlyoutShowMode.Transient, ThemeVariant.HighContrast, "fluent-commandbarflyout-transient-high-contrast.png")]
    public async Task CommandBarFlyout_EachFormAndVariant_MatchesItsGolden(FlyoutShowMode mode, ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(Fluent.CommandBarFlyout(Box().Width(100).Height(32), open, Primary(), Secondary(), options: new() { ShowMode = mode }))
                    .Padding(20),
            Options(os) with
            {
                Width = 420,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A bar whose buttons show the icon alone leaves no node out of the tree: neither Fluent.CommandBar nor Fluent.CommandBarFlyout
    /// with the labels collapsed makes a label it does not show, and opening the flyout builds its popup's list alone, not the
    /// window's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light: Fluent.CommandBar of "Cut" and "Copy" with icons and the labels collapsed, and a standard
    ///   Fluent.CommandBarFlyout of the primary and secondary items of the goldens against an anchor. The flyout opened and closed
    ///   once.
    ///
    /// Steps:
    /// - Count the live nodes with no parent that are neither the window's root nor an open popup's root; read the window's list
    ///   builds; open the flyout and pump; read the builds and count the same nodes again.
    ///
    /// Expected:
    /// - No such node before or after opening; the window's list is not built again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IconAloneBars_LeaveNoNodeOutOfTheTree()
    {
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.CommandBar(
                        [Button("Cut", FluentIcons.Cut20Regular), Button("Copy", FluentIcons.Copy20Regular)],
                        labelPosition: CommandBarLabelPosition.Collapsed
                    ),
                    Fluent.CommandBarFlyout(Box().Width(100).Height(32), open, Primary(), Secondary())
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        open.Set(false);
        _ = app.PumpAndSettle();
        int before = OutOfTheTree(app);
        int builds = app.Frames.MainBuilds;

        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal((0, 0, 1), (before, app.Frames.MainBuilds - builds, app.Tree.MainWindow.Popups.Count));
        Assert.Equal(0, OutOfTheTree(app));
    }

    // The live nodes with no parent that are neither the window's root nor an open popup's.
    private static int OutOfTheTree(HeadlessApp app)
    {
        var roots = new HashSet<NodeHandle> { app.Tree.MainWindow.Root };
        foreach (PopupHandle popup in app.Tree.MainWindow.Popups.Opened)
        {
            _ = roots.Add(popup.Root);
        }

        int count = 0;
        for (int i = 0; i < app.Tree.Nodes.SlotCount; i++)
        {
            if (app.Tree.Nodes.TryGetHandleAt(i, out NodeHandle node) && app.Tree.Nodes.GetRef(node).Parent.IsNone && !roots.Contains(node))
            {
                count++;
            }
        }

        return count;
    }

    private static CommandBarItem[] Primary() =>
        [Button("Cut", FluentIcons.Cut20Regular), Button("Copy", FluentIcons.Copy20Regular), Button("Paste", FluentIcons.ClipboardPaste20Regular)];

    private static CommandBarItem[] Secondary() =>
        [
            new CommandBarToggle(Signal.Create(true), () => "Bold", () => Primitive.Icon(FluentIcons.TextBold20Regular, 20)),
            new CommandBarSeparator(),
            Button("Settings", FluentIcons.Settings20Regular),
        ];

    private static CommandBarButton Button(string label, IconGlyph icon) => new(() => label, () => { }, () => Primitive.Icon(icon, 20));

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle c = app.Tree.Nodes.GetRef(node).FirstChild; !c.IsNone; c = app.Tree.Nodes.GetRef(c).NextSibling)
        {
            children.Add(c);
        }

        return [.. children];
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
