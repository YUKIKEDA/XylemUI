using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent dock of row DK3 (design §13.1, "ドッキング", "見た目"): the buttons of the groups and of the title row, the marks of the
// group in use, the colors, the move of a tool that slides out, and the goldens.
public sealed class FluentDockTests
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
    /// The dock matches its goldens: at rest, with a tool slid out, and with the face of a drop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 900 by 560, drawn by WARP, with two groups of documents side by side, the tools "Explorer" and "Search" at
    ///   the left edge and "Output" at the bottom, and "Outline" and "Properties" folded to the right edge; the focus is in the first
    ///   group of documents.
    ///
    /// Steps:
    /// - For "slide", press the folded name of "Properties" and let it slide out; for "drop", drag the tab of "Output" over the
    ///   second group's right side.
    ///
    /// Expected:
    /// - The frame matches fluent-dock-{scene}-{variant}.png.
    /// </remarks>
    /// <param name="scene">What the image shows.</param>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The variant's name in the file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("rest", ThemeVariant.Light, "light")]
    [InlineData("rest", ThemeVariant.Dark, "dark")]
    [InlineData("rest", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData("slide", ThemeVariant.Light, "light")]
    [InlineData("slide", ThemeVariant.Dark, "dark")]
    [InlineData("slide", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData("drop", ThemeVariant.Light, "light")]
    [InlineData("drop", ThemeVariant.Dark, "dark")]
    [InlineData("drop", ThemeVariant.HighContrast, "high-contrast")]
    public async Task Dock_EachVariant_MatchesItsGolden(string scene, ThemeVariant variant, string name)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using Scene dock = await Scene.StartAsync(os, warp: true);
        switch (scene)
        {
            case "slide":
                dock.Press(SemanticsRole.Button, "Properties");
                break;
            case "drop":
                (int x, int y) = dock.At(SemanticsRole.TabItem, "Output");
                dock.App.Pointer.Move(x, y);
                dock.App.Pointer.Down();
                dock.App.Pointer.Move(600, 300);
                _ = dock.App.PumpAndSettle();
                dock.App.Pointer.Move(800, 250);
                _ = dock.App.PumpAndSettle();
                break;
            default:
                break;
        }

        await dock.App.MatchesGoldenAsync($"fluent-dock-{scene}-{name}.png");
    }

    // A dock in an app, and what its panels are.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _contents = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DockLayout> Layout { get; private set; } = null!;

        public static async Task<Scene> StartAsync(SystemAppearance os, bool warp = false)
        {
            var scene = new Scene();
            scene.Layout = Signal.Create(
                DockLayout
                    .Create(scene.Define)
                    .Open("Program.cs")
                    .Open("README.md")
                    .Open("Theme.cs", DockTarget.Split("README.md", DockSide.Right))
                    .Show("Explorer")
                    .Show("Search")
                    .Show("Output")
                    .Show("Outline")
                    .Show("Properties")
                    .AutoHide("Outline", true)
                    .AutoHide("Properties", true)
                    .Select("Explorer")
                    .Select("README.md")
            );
            scene.App = await HeadlessApp.StartAsync(
                () => Row(Fluent.Dock(scene.Layout).FlexGrow(1).MinWidth(0)).WidthFraction(1).HeightFraction(1),
                Options(os) with
                {
                    Width = 900,
                    Height = 560,
                    Renderer = warp ? static () => new WarpRenderer() : null,
                }
            );
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Focus(scene._contents["README.md"]);
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // The middle of the part with a role and a name.
        public (int X, int Y) At(SemanticsRole role, string name)
        {
            Rect box = App.Tree.WindowBoxOf(Assert.Single(App.FindByRole(role, name)).Node);
            return ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
        }

        public void Press(SemanticsRole role, string name)
        {
            (int x, int y) = At(role, name);
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private DockPanel? Define(string id) =>
            new(Signal.Create(id), () => _contents[id] = Box(Elements.Text($"The content of {id}")).Padding(12).Focusable())
            {
                Kind = id.Contains('.') ? DockPanelKind.Document : DockPanelKind.Tool,
                Icon = id == "Explorer" || id == "Outline" ? () => Primitive.Icon(FluentIcons.Folder16Regular, 16) : null,
                DefaultPlace = id switch
                {
                    "Explorer" or "Search" => DockSide.Left,
                    "Output" => DockSide.Bottom,
                    _ => DockSide.Right,
                },
            };
    }
}
