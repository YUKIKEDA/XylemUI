using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent breadcrumb bar (row B5, design §13.1, "The navigation group", "Theme"): Fluent v9's react-breadcrumb, and the menu's look
// for the "…" button's list.
public sealed class FluentBreadcrumbTests
{
    /// <summary>
    /// An item takes the height, the padding, and the text of its size, and the current item is strong and keeps its colors while
    /// hovered and pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 800 wide, of a bar of "Home" and "Music" in the size of the case.
    ///
    /// Steps:
    /// - Pump; read both items.
    ///
    /// Expected:
    /// - The height and the padding of the case. Home's text has the case's size and the regular weight; Music's the same size and
    ///   the strong weight. Home's hovered look is the subtle button's; Music's is its look at rest.
    /// </remarks>
    /// <param name="size">The size.</param>
    /// <param name="height">The height of an item.</param>
    /// <param name="padding">The padding at each side.</param>
    /// <param name="text">The size of the text.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(BreadcrumbSize.Small, 24f, 6f, 12f)]
    [InlineData(BreadcrumbSize.Medium, 32f, 6f, 14f)]
    [InlineData(BreadcrumbSize.Large, 40f, 8f, 16f)]
    public async Task Items_TakeFluentsValues(BreadcrumbSize size, float height, float padding, float text)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        var labels = new List<Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.BreadcrumbBar(Signal.Create<IReadOnlyList<string>>(["Home", "Music"]), Label(labels), static (_, _) => { }, size: size),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (NodeHandle home, NodeHandle music) = (ItemOf(app, labels[0]), ItemOf(app, labels[1]));
        (NodeVisual homeLook, NodeVisual musicLook) = (VisualOf(app, home), VisualOf(app, music));

        Assert.Equal((height, height), (app.Tree.GetRect(home).Height, app.Tree.GetRect(music).Height));
        Assert.Equal(app.Tree.GetRect(labels[0].Node).Width + (2 * padding), app.Tree.GetRect(home).Width, 0.02f);
        Assert.Equal((text, text), (app.Tree.TextStyleOf(labels[0].Node).Size, app.Tree.TextStyleOf(labels[1].Node).Size));
        Assert.Equal(light.Typography.Body1.Weight, app.Tree.TextStyleOf(labels[0].Node).Font.Weight);
        Assert.Equal(light.Typography.Body1Strong.Weight, app.Tree.TextStyleOf(labels[1].Node).Font.Weight);
        Assert.Equal((Paint?)light.Colors.ColorSubtleBackgroundHover, homeLook.States!.Hovered!.Value.Background);
        Assert.Equal((Color?)light.Colors.ColorNeutralForeground2, musicLook.States!.Hovered!.Value.Foreground);
        Assert.Equal((Paint?)light.Colors.ColorSubtleBackground, musicLook.States!.Pressed!.Value.Background);
    }

    /// <summary>
    /// A switch between the light and the dark theme allocates nothing and lays nothing out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app whose theme a signal gives, of a bar of three items, 800 wide; both themes shown once.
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
                return Fluent.BreadcrumbBar(Signal.Create<IReadOnlyList<string>>(["Home", "Music", "Albums"]), Label([]), static (_, _) => { });
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        theme.Set(dark);
        _ = app.PumpAndSettle();
        theme.Set(light);
        _ = app.PumpAndSettle();

        theme.Set(dark);
        int queued = app.Tree.LayoutRoots.Count;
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
    /// The three sizes and the open "…" list match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 420 x 320 with WARP, of the three sizes under each other with three items, and a medium bar 200 wide of five
    ///   items, some of which do not fit. The OS's appearance is light, dark, or a high-contrast theme.
    ///
    /// Steps:
    /// - Pump, click the last bar's "…" button, pump, and compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-breadcrumb-(light, dark, or high-contrast).png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="look">The variant's part of the golden's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task Bar_EachVariant_MatchesItsGolden(ThemeVariant variant, string look)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () =>
                Column(
                        Bar(BreadcrumbSize.Small, "Home", "Music", "Albums"),
                        Bar(BreadcrumbSize.Medium, "Home", "Music", "Albums"),
                        Bar(BreadcrumbSize.Large, "Home", "Music", "Albums"),
                        Bar(BreadcrumbSize.Medium, "Home", "Library", "Music", "Albums", "Favorites").Width(200)
                    )
                    .AlignItems(AlignItems.Start)
                    .Gap(8)
                    .Padding(16)
                    .Width(420)
                    .Height(320),
            Options(os) with
            {
                Width = 420,
                Height = 320,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "More")[^1]);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"fluent-breadcrumb-{look}.png");
    }

    private static Element Bar(BreadcrumbSize size, params string[] items) =>
        Fluent.BreadcrumbBar(Signal.Create<IReadOnlyList<string>>(items), Label([]), static (_, _) => { }, size: size);

    private static Func<BreadcrumbItemLook<string>, Element> Label(List<Element> labels) =>
        look =>
        {
            Element label = Elements.Text(() => look.Item.Get());
            labels.Add(label);
            return label;
        };

    private static NodeHandle ItemOf(HeadlessApp app, Element label) => app.Tree.Nodes.GetRef(label.Node).Parent;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
