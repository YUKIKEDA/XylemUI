using XylemUI.Desktop.Tests;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent font picker (row B2b, design §13.1, "フォントの選択（FontPicker）"): the select's box and list with each family's name in its own
// font, or with a sample. The machine has a family with a font of letters ("App Sans"), one of icons alone ("Icons", the Fluent icons,
// whose U+E700 to U+E703 are the sample), and others the test font draws, which have no file and so no sample.
public sealed class FluentFontPickerTests
{
    private const string Icons = "\uE700\uE701\uE702\uE703";

    private static readonly FontFamilyName[] Families =
    [
        new("App Sans", "App Sans", false),
        new("Icons", "Icons", false),
        new("Plain", "Plain", false),
        .. Enumerable.Range(1, 40).Select(i => new FontFamilyName($"Text {i:00}", $"Text {i:00}", false)),
    ];

    private static readonly Dictionary<string, string> Files = new()
    {
        ["App Sans"] = Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf"),
        ["Icons"] = Path.Combine(AppContext.BaseDirectory, "Fonts", "FluentSystemIcons-Regular.ttf"),
    };

    /// <summary>
    /// A row draws the name of a family with letters in its own font, and that of a font of icons in the text's font with a sample in
    /// the family's; assistive technology reads the names alone; and the box does the same for its value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 43 families, of which "App Sans" has a font of letters and "Icons" one of icons; the value "Icons"; a window of 800 x 600.
    ///
    /// Steps:
    /// - Read the box's texts and their families, open the list, and read the first three rows' texts, families, and names, the first
    ///   row's checkmark apart, and the size of the list's surface and the width of the box. Set the value to a family that is not there and
    ///   read the box's texts.
    ///
    /// Expected:
    /// - The box: "Icons" in the text's font and the four icons in Icons. The rows: "App Sans" in App Sans; "Icons" and the icons as in
    ///   the box; "Plain" in the text's font. The names: App Sans, Icons, Plain.
    /// - The surface as wide as the box, 250, and 80 % of the window high, 480. "Gone" alone, in the text's font.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Names_AreInTheirFonts_OrHaveASample()
    {
        Signal<string?> value = Signal.Create<string?>("Icons");
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(box = Fluent.FontPicker(value)).AlignItems(AlignItems.FlexStart),
            Options(Light) with
            {
                Fonts = () => new ListedFonts(Families, Files),
                Width = 800,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        string?[][] shown = Names(app, box.Node);
        _ = app.Focus(box);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        Element[] rows = [.. app.FindByRole(SemanticsRole.ListBoxItem).Take(3)];
        string?[][][] drawn = [.. rows.Select(row => Names(app, row.Node))];
        string?[] read = [.. rows.Select(row => app.AccessibilityOf(row).Name)];
        Rect popup = app.Tree.GetRect(app.Tree.Nodes.GetRef(app.Popups[^1].Node).FirstChild);
        float width = app.Tree.GetRect(box.Node).Width;
        _ = app.Keyboard.Press(Key.Escape);
        value.Set("Gone");
        _ = app.PumpAndSettle();

        string?[][] icons =
        [
            ["Icons", null],
            [Icons, "Icons"],
        ];
        Assert.Equal(icons, shown);
        Assert.Equal(
            [
                ["App Sans", "App Sans"],
            ],
            drawn[0]
        );
        Assert.Equal(icons, drawn[1]);
        Assert.Equal(
            [
                ["Plain", null],
            ],
            drawn[2]
        );
        Assert.Equal(["App Sans", "Icons", "Plain"], read);
        Assert.Equal((250f, 480f, 250f), (popup.Width, popup.Height, width));
        Assert.Equal(
            [
                ["Gone", null],
            ],
            Names(app, box.Node)
        );
    }

    /// <summary>
    /// The picker with its list open matches its goldens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with a placeholder, one whose value is "Icons", and one whose value is "App Sans", the last one open; the WARP
    ///   renderer.
    ///
    /// Steps:
    /// - Open the last one with F4, press Down, and draw it.
    ///
    /// Expected:
    /// - The images fluent-font-picker-light, -dark, and -high-contrast.
    /// </remarks>
    /// <param name="variant">The variant of the theme.</param>
    /// <param name="golden">The golden's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-font-picker-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-font-picker-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-font-picker-high-contrast.png")]
    public async Task FontPicker_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, FluentSelectTests.Black),
        };
        Element open = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.FontPicker(Signal.Create<string?>(null), new FontPickerOptions { Placeholder = "Pick a font" }),
                        Fluent.FontPicker(Signal.Create<string?>("Icons")),
                        open = Fluent.FontPicker(Signal.Create<string?>("App Sans"), new FontPickerOptions { MaxDropDownHeight = 200 })
                    )
                    .AlignItems(AlignItems.FlexStart)
                    .Gap(12)
                    .Padding(16),
            Options(os) with
            {
                Fonts = () => new ListedFonts(Families, Files),
                SupportedLocales = [CldrLocales.En],
                Width = 290,
                Height = 380,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(open);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The texts under a node with the family each asks for, the icons of the theme (a chevron, a checkmark) apart.
    private static string?[][] Names(HeadlessApp app, NodeHandle node) =>
        [
            .. FluentSelectTests
                .Texts(app, node)
                .Select(text => new[] { FluentSelectTests.TextOf(app, text), app.Tree.TextStyleOf(text).Font.Family })
                .Where(text => text[1]?.StartsWith("FluentSystemIcons", StringComparison.Ordinal) != true),
        ];
}
