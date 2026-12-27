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
// font, or with a sample. The machine has a family with a font of letters ("App Sans"), one of icons alone ("Icons", four
// shapes at U+E700 to U+E703, which are the sample), and others the test font draws, which have no file and so no sample.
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
        ["Icons"] = Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestIcons.ttf"),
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
    /// The families shown for the first time take turns, four a frame: until its turn a name is in the text's font, and one shown
    /// before is in its own at once. A turn changes neither the row's size and place nor what assistive technology reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 60 families, "Text 01" to "Text 60", every fifth with a font of icons and the others with one of letters, whose
    ///   lines are higher than the text's; the value "Text 01"; a window of 800 x 600.
    ///
    /// Steps:
    /// - Open the list, and after each frame read of each row its node, its box, its accessible name, and the fonts of its texts, until no name
    ///   waits. Press PageDown twice, and read the same after each frame. Close the list, open it again, and read it after its first frame.
    ///
    /// Expected:
    /// - No frame draws more than four families for the first time, some draw four, and some names wait.
    /// - Each row has the family's name from its first frame, in the text's font or the family's, and the same node, place in the list,
    ///   size, and accessible name after its turn.
    /// - The list opened again has every family shown before in its own font in its first frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FamiliesNotShownBefore_TakeTurnsOfFourAFrame()
    {
        FontFamilyName[] families = [.. Enumerable.Range(1, 60).Select(i => new FontFamilyName($"Text {i:00}", $"Text {i:00}", false))];
        var files = families
            .Select((family, i) => (family.Name, File: Files[i % 5 == 4 ? "Icons" : "App Sans"]))
            .ToDictionary(f => f.Name, f => f.File);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(box = Fluent.FontPicker(Signal.Create<string?>("Text 01"))).AlignItems(AlignItems.FlexStart),
            Options(Light) with
            {
                Fonts = () => new ListedFonts(families, files),
                Width = 800,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);
        HashSet<string> own = ["Text 01"];
        List<int> given = [];
        int waited = 0;

        // One frame: the families drawn in it for the first time are counted, and the rows whose family waits are returned.
        Dictionary<string, (NodeHandle Node, Rect Box, string? Name)> Frame(out int waiting)
        {
            app.Pump(TimeSpan.FromMilliseconds(16));
            var rows = new Dictionary<string, (NodeHandle, Rect, string?)>();
            int first = 0;
            waiting = 0;
            foreach (Element row in app.FindByRole(SemanticsRole.ListBoxItem))
            {
                string?[][] texts = Names(app, row.Node);
                string name = texts[0][0]!;
                rows.Add(name, (row.Node, app.Tree.GetRect(row.Node), app.AccessibilityOf(row).Name));
                string? family = texts.Select(text => text[1]).FirstOrDefault(font => font is not null);
                Assert.True(family is null || family == name, $"{name} is in the font of {family}.");
                waiting += family is null ? 1 : 0;
                first += family is not null && own.Add(family) ? 1 : 0;
            }

            given.Add(first);
            return rows;
        }

        foreach (Key key in new[] { Key.F4, Key.PageDown, Key.PageDown })
        {
            _ = app.Keyboard.Press(key);
            Dictionary<string, (NodeHandle Node, Rect Box, string? Name)> before = Frame(out int waiting);
            for (int i = 0; i < 20 && waiting > 0; i++)
            {
                waited += waiting;
                Dictionary<string, (NodeHandle Node, Rect Box, string? Name)> after = Frame(out waiting);
                foreach ((string name, (NodeHandle Node, Rect Box, string? Name) row) in after)
                {
                    Assert.Equal(name, row.Name);
                    Assert.True(!before.TryGetValue(name, out (NodeHandle, Rect, string?) was) || was == row, $"{name} changed: {was}, {row}.");
                }

                before = after;
            }

            Assert.Equal(0, waiting);
        }

        int[] taken = [.. given];
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.F4);
        _ = Frame(out int left);

        Assert.All(taken, count => Assert.InRange(count, 0, 4));
        Assert.Contains(4, taken);
        Assert.True(waited > 0, "No name waited for its turn.");
        Assert.InRange(own.Count, 25, 60);
        Assert.Equal(0, left);
    }

    /// <summary>
    /// A row that leaves the list while its family waits gives up its place: the rows shown next take their turns at once, and the
    /// family's font is not opened.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 60 families, "Text 01" to "Text 60", each with a font of letters; the value "Text 01"; a window of 800 x 600.
    ///
    /// Steps:
    /// - Open the list and draw one frame, and read the families that wait. Press End, draw a frame, and read the families that wait
    ///   now. Draw frame after frame until none waits, reading them after each. Press Home, draw one frame, and read them again.
    ///
    /// Expected:
    /// - Families wait after the first frame, and none of them has a row after End.
    /// - Each frame after End's gives four of the rows at the end their turn, or all that are left: none goes to a row that left.
    /// - Back at the start, the families that left wait again, but for the four of End's frame and the four of Home's: the frames
    ///   between opened none of them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FamilyWhoseRowLeaves_GivesUpItsTurn()
    {
        FontFamilyName[] families = [.. Enumerable.Range(1, 60).Select(i => new FontFamilyName($"Text {i:00}", $"Text {i:00}", false))];
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(box = Fluent.FontPicker(Signal.Create<string?>("Text 01"))).AlignItems(AlignItems.FlexStart),
            Options(Light) with
            {
                Fonts = () => new ListedFonts(families, families.ToDictionary(f => f.Name, _ => Files["App Sans"])),
                Width = 800,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);

        // One frame, and the families whose name is in the text's font after it.
        HashSet<string> Frame()
        {
            app.Pump(TimeSpan.FromMilliseconds(16));
            return
            [
                .. app.FindByRole(SemanticsRole.ListBoxItem)
                    .Select(row => Names(app, row.Node)[0])
                    .Where(text => text[1] is null)
                    .Select(text => text[0]!),
            ];
        }

        _ = app.Keyboard.Press(Key.F4);
        HashSet<string> left = Frame();
        _ = app.Keyboard.Press(Key.End);
        HashSet<string> waiting = Frame();
        List<(int Before, int After)> frames = [];
        while (waiting.Count > 0 && frames.Count < 20)
        {
            HashSet<string> after = Frame();
            frames.Add((waiting.Count, after.Count));
            waiting = after;
        }

        string[] shown = [.. app.FindByRole(SemanticsRole.ListBoxItem).Select(row => Names(app, row.Node)[0][0]!)];
        _ = app.Keyboard.Press(Key.Home);
        HashSet<string> again = Frame();
        _ = app.PumpAndSettle();

        Assert.True(left.Count > 4, $"{left.Count} families waited.");
        Assert.DoesNotContain(shown, left.Contains);
        Assert.NotEmpty(frames);
        Assert.All(frames, frame => Assert.Equal(Math.Max(0, frame.Before - 4), frame.After));
        Assert.Subset(left, again);
        Assert.InRange(again.Count, Math.Max(1, left.Count - 8), left.Count);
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
