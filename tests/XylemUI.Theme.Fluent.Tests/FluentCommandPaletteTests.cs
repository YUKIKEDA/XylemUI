using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The command palette of row B8 in the Fluent theme (design §13.1, "コマンドパレット", question 13-10): its width and margins, the
// matched characters and the keys of a row, the looks an app gives, what a keystroke allocates, and the goldens. What the palette does
// is tested in CommandPaletteTests. The expected values are Fluent v9's at microsoft/fluentui f9720c35, read through the theme's
// tokens; the matched characters' look is the owner's (https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7956349283).
public sealed class FluentCommandPaletteTests
{
    // Windows' black high-contrast theme, for the golden images, as the candidate list's goldens take it.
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
    /// The surface is 600 wide in a wide window, keeps 24 from the sides of one with less room, and is as wide as a window of at most
    /// 480, also when the window changes while the palette is open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 800 wide, with an open Fluent palette.
    ///
    /// Steps:
    /// - Read the surface's place; make the window 560, 481, and 480 wide, and read it after each.
    ///
    /// Expected:
    /// - From 100, 600 wide; from 24, 512 wide; from 24, 433 wide; from 0, 480 wide. The top edge is at 80 each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Surface_Is600Wide_OrAsWideAsANarrowWindow()
    {
        await using Palette palette = await Palette.StartAsync(Options(Light) with { Width = 800, Height = 600 });
        palette.Open();
        var places = new List<(float X, float Y, float Width)> { palette.Surface() };
        foreach (int width in (int[])[560, 481, 480])
        {
            palette.App.Resize(width, 600);
            _ = palette.App.PumpAndSettle();
            places.Add(palette.Surface());
        }

        Assert.Equal([(100, 80, 600), (24, 80, 512), (24, 80, 433), (0, 80, 480)], places);
    }

    /// <summary>
    /// The characters the typed text matched are in the weight of Body1Strong and in the title's own font and color; a keystroke moves
    /// neither the title, nor the keys, nor the rows; a mark after a matched letter is in the same range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with an open Fluent palette whose panel sets the font family "Inter", of "Copy", bound to Ctrl+C;
    ///   "Cafe", whose e has a combining acute accent; and a title too long for its row.
    ///
    /// Steps:
    /// - Read the place of the title and of the keys in the row of "Copy", and the heights of the rows. Type "co" and read the ranges
    ///   of the title and the places in the row again. Replace the text with "cafe" and read the ranges; then with "zigzag", which the long title
    ///   has at its start and its end, and read the row's height and the ranges.
    ///
    /// Expected:
    /// - "Co" of "Copy" in one range of weight 600 and family "Inter", with no color of its own. The same places. The five code units
    ///   of "Café" in one range. The long title's row as high as the others, its characters marked too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MatchedCharacters_AreSemibold_AndMoveNothing()
    {
        await using Palette palette = await Palette.StartAsync(
            Options(Light) with
            {
                Width = 800,
                Height = 600,
            },
            new CommandPaletteOptions { Panel = static column => Box(column).FontFamily("Inter") }
        );
        palette.Open();
        Element copy = palette.RowOf("Copy");
        (Rect Title, Rect Keys, float Row) before = palette.PlacesOf(copy);
        float longRow = palette.PlacesOf(palette.RowOf(LongName.Title)).Row;
        palette.Type("co");
        copy = palette.RowOf("Copy");
        (int, int, int, string?)[] copyRanges = palette.StrongOf(copy);
        bool colored = palette.LeavesOf(copy)[0].Ranges!.Paint.ToArray().Any(static run => run.Color is not null);
        (Rect Title, Rect Keys, float Row) after = palette.PlacesOf(copy);
        palette.Clear();
        palette.Type("cafe");
        (int, int, int, string?)[] cafeRanges = palette.StrongOf(palette.RowOf(Cafe.Title));
        palette.Clear();
        palette.Type("zigzag");
        Element longest = palette.RowOf(LongName.Title);

        Assert.Equal([(0, 2, 600, "Inter")], copyRanges);
        Assert.False(colored);
        Assert.Equal((before.Title.X, before.Title.Height, before.Row), (after.Title.X, after.Title.Height, after.Row));
        Assert.Equal((before.Keys.X, before.Keys.Width, before.Keys.Height), (after.Keys.X, after.Keys.Width, after.Keys.Height));
        Assert.Equal([(0, 5, 600, "Inter")], cafeRanges);
        Assert.Equal((before.Row, before.Row), (longRow, palette.PlacesOf(longest).Row));
        Assert.NotEmpty(palette.StrongOf(longest));
    }

    /// <summary>
    /// The keys of a row are text of Caption1 in colorNeutralForeground3 at the row's end, in the words of the window's locale, and
    /// follow the keymap; the row of an action with no key has an empty text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with an open Fluent palette; "Copy" is bound to Ctrl+C.
    ///
    /// Steps:
    /// - Read the text, the size, and the color of the keys of "Copy", and the room at their right in the row; bind "Café" to F2;
    ///   settle; read its keys, and those of the long title.
    ///
    /// Expected:
    /// - "Ctrl+C", 12, colorNeutralForeground3, and 10: the row's padding of 8 and the 2 beside the keys. "F2". Empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_AreCaptionTextAtTheEndOfTheRow()
    {
        await using Palette palette = await Palette.StartAsync(Options(Light) with { Width = 800, Height = 600 });
        palette.Open();
        Element copy = palette.RowOf("Copy");
        TextLeaf keys = palette.LeavesOf(copy)[1];
        Rect row = palette.RectOf(copy.Node);
        Rect place = palette.PlacesOf(copy).Keys;
        (string Text, float Size, Color? Color) shown = (keys.Text.ToString(), keys.Style.Size, palette.KeysColorOf(copy));
        _ = palette.App.Keymap.Bind("f2", new Cafe());
        _ = palette.App.PumpAndSettle();

        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Assert.Equal(("Ctrl+C", 12f, (Color?)c.ColorNeutralForeground3), shown);
        Assert.Equal(10, row.X + row.Width - (place.X + place.Width), 3);
        Assert.Equal("F2", palette.LeavesOf(palette.RowOf(Cafe.Title))[1].Text.ToString());
        Assert.Equal(string.Empty, palette.LeavesOf(palette.RowOf(LongName.Title))[1].Text.ToString());
    }

    /// <summary>
    /// The looks an app gives take the place of the theme's: its row, its field, and its panel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a Fluent palette whose row is a box of 20 with the title, whose field is a box of 50 around the
    ///   field, and whose panel is a box of 300 around the column.
    ///
    /// Steps:
    /// - Open it; read the height of a row, the field's box, and the panel's width.
    ///
    /// Expected:
    /// - 20; 50 high with no icon; 300.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheAppsLooks_TakeThePlaceOfTheThemes()
    {
        Element field = default;
        Element panel = default;
        await using Palette palette = await Palette.StartAsync(
            Options(Light) with
            {
                Width = 800,
                Height = 600,
            },
            new CommandPaletteOptions
            {
                Row = static row => Box(Elements.Text(row.Title.Get)).Height(20),
                Field = box => field = Box(box).Height(50),
                Panel = column => panel = Box(column).Width(300),
            }
        );
        palette.Open();

        Assert.Equal(20, palette.RectOf(palette.RowOf("Copy").Node).Height);
        Assert.Equal(50, palette.RectOf(field.Node).Height);
        Assert.Single(palette.LeavesOf(field), static leaf => leaf.Text.Length > 0);
        Assert.Equal(300, palette.RectOf(panel.Node).Width);
    }

    /// <summary>
    /// A keystroke in the Fluent palette, whose titles take other semibold ranges and whose rows show other titles and keys, allocates
    /// what it does in one that lists no action, and nothing more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with an open Fluent palette of three actions, and one that hides them all. A field makes a
    ///   string of its text at each edit, so neither allocates nothing.
    ///
    /// Steps:
    /// - In each, with no assistive technology, from the empty field, whose titles have no semibold range, 200 rounds of "o"
    ///   ("Copy" in front), Backspace, "a" ("Cafe" in front), Backspace, "q" (none matches), Backspace, each with a frame of 16 ms;
    ///   after a window not counted, five of 200, of which the least is read.
    ///
    /// Expected:
    /// - The same number of bytes; the ranges of the first title differ between the texts.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Typing_AllocatesNothingForTheRows()
    {
        long field;
        await using (
            Palette hidden = await Palette.StartAsync(
                Options(Light) with
                {
                    CaretBlink = false,
                },
                new CommandPaletteOptions { HiddenNamespaces = ["fluent_palette", "palette", "focus", "popup", "scroll"] }
            )
        )
        {
            hidden.Open();
            field = TypingBytes(hidden.App);
        }

        await using Palette palette = await Palette.StartAsync(Options(Light) with { CaretBlink = false });
        palette.Open();

        // Before the rows are looked up by their role, which starts the accessibility tree: it makes a node for a row that comes back.
        long rows = TypingBytes(palette.App);
        palette.Type("o");
        (int, int, int, string?)[] first = palette.StrongOf(palette.Rows()[0]);
        _ = palette.App.Keyboard.Press(Key.Back);
        palette.Type("a");
        (int, int, int, string?)[] second = palette.StrongOf(palette.Rows()[0]);

        Assert.Equal(field, rows);
        Assert.NotEqual(first, second);
    }

    /// <summary>
    /// The Fluent palette with a text typed, a row selected, and another under the pointer matches its golden in light, dark, and high
    /// contrast, and so does the text that nothing matches (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, which has one weight: the goldens do not show the semibold characters, which
    ///   <see cref="MatchedCharacters_AreSemibold_AndMoveNothing"/> checks.
    /// - A wrapped app of 720 by 400 in the locale "en" drawn by WARP, in the variant's appearance, with a Fluent palette.
    ///
    /// Steps:
    /// - Open it; type "c"; press Down and Up; move the pointer over the third row; settle; compare. Type "q"; settle; compare.
    ///
    /// Expected:
    /// - The frames match fluent-command-palette-{variant}.png and fluent-command-palette-none-{variant}.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The variant's name in the goldens' file names.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task EachVariant_MatchesItsGoldens(ThemeVariant variant, string name)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using Palette palette = await Palette.StartAsync(
            Options(os) with
            {
                Width = 720,
                Height = 400,
                CaretBlink = false,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = palette.App.Keymap.Bind("ctrl-shift-l", new LongName());
        palette.Open();
        palette.Type("c");
        _ = palette.App.Keyboard.Press(Key.Down);
        _ = palette.App.Keyboard.Press(Key.Up);
        _ = palette.App.PumpAndSettle();
        (int x, int y) = palette.App.CenterOf(palette.Rows()[2]);
        palette.App.Pointer.Move(x, y);
        _ = palette.App.PumpAndSettle();
        await palette.App.MatchesGoldenAsync($"fluent-command-palette-{name}.png");

        palette.Type("q");
        await palette.App.MatchesGoldenAsync($"fluent-command-palette-none-{name}.png");
    }

    // The bytes of 200 rounds of typing and erasing "o", "a", and "q", the least of five windows after one not counted.
    private static long TypingBytes(HeadlessApp app)
    {
        long least = long.MaxValue;
        for (int window = 0; window < 6; window++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                TypeAndErase("o");
                TypeAndErase("a");
                TypeAndErase("q");
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (window > 0)
            {
                least = Math.Min(least, bytes);
            }
        }

        return least;

        void TypeAndErase(string text)
        {
            _ = app.Keyboard.Type(text);
            app.Pump(TimeSpan.FromMilliseconds(16));
            _ = app.Keyboard.Press(Key.Back);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }
    }

    // The actions of the tests, registered by hand: this project does not run the action table's generator.
    private sealed class Copy : IAction
    {
        public const string Name = "fluent_palette::Copy";
    }

    private sealed class Cafe : IAction
    {
        public const string Name = "fluent_palette::OpenCafe";

        public const string Title = "Cafe\u0301";
    }

    private sealed class LongName : IAction
    {
        public const string Name = "fluent_palette::LongName";

        public const string Title =
            "Zigzag through every open document of the workspace, collect the comments that no one has answered yet, and list them zigzag";
    }

    // A window with a Fluent palette and a focused box that takes the actions.
    private sealed class Palette : IAsyncDisposable
    {
        private readonly Signal<bool> _isOpen;

        private Palette(HeadlessApp app, Signal<bool> isOpen)
        {
            App = app;
            _isOpen = isOpen;
        }

        public HeadlessApp App { get; }

        public static async Task<Palette> StartAsync(HeadlessOptions window, CommandPaletteOptions? options = null)
        {
            ActionRegistry.Register(Copy.Name, typeof(Copy), static () => new Copy());
            ActionRegistry.Register(Cafe.Name, typeof(Cafe), static () => new Cafe());
            ActionRegistry.Register(LongName.Name, typeof(LongName), static () => new LongName());
            ActionRegistry.Title(typeof(Copy), static () => "Copy");
            ActionRegistry.Title(typeof(Cafe), static () => Cafe.Title);
            ActionRegistry.Title(typeof(LongName), static () => LongName.Title);
            var isOpen = Signal.Create(false);
            Element target = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    target = Box()
                        .Width(50)
                        .Height(20)
                        .Focusable()
                        .OnAction(static (in ActionEvent<Copy> _) => { })
                        .OnAction(static (in ActionEvent<Cafe> _) => { })
                        .OnAction(static (in ActionEvent<LongName> _) => { });
                    return Column(target, Fluent.CommandPalette(isOpen, options));
                },
                window with
                {
                    SupportedLocales = [CldrLocales.En],
                }
            );
            _ = app.Keymap.Bind("ctrl-c", new Copy());
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(target));
            _ = app.PumpAndSettle();
            return new Palette(app, isOpen);
        }

        public void Open()
        {
            _isOpen.Set(true);
            _ = App.PumpAndSettle();
        }

        public void Type(string text)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        public void Clear()
        {
            _ = App.Keyboard.Press(Key.A, KeyModifiers.Control);
            _ = App.Keyboard.Press(Key.Back);
            _ = App.PumpAndSettle();
        }

        // The rows that show an action, from the top.
        public Element[] Rows() => [.. App.FindByRole(SemanticsRole.ListBoxItem).Where(row => !App.Tree.Nodes.GetRef(row.Node).Layout.Style.Hidden)];

        public Element RowOf(string title) => Assert.Single(App.FindByRole(SemanticsRole.ListBoxItem, title));

        // The surface: the box inside the dialog's, which holds the shadow.
        public (float X, float Y, float Width) Surface()
        {
            NodeHandle dialog = Assert.Single(App.FindByRole(SemanticsRole.Dialog)).Node;
            Rect rect = RectOf(App.Tree.Nodes.GetRef(dialog).FirstChild);
            return (rect.X, rect.Y, rect.Width);
        }

        // The places of the box of a row's title and of its keys, and the row's height.
        public (Rect Title, Rect Keys, float Row) PlacesOf(Element row)
        {
            NodeHandle[] texts = [.. TextsOf(row.Node)];
            return (RectOf(App.Tree.Nodes.GetRef(texts[0]).Parent), RectOf(texts[1]), RectOf(row.Node).Height);
        }

        // The color of the box around a row's keys, which its text takes.
        public Color? KeysColorOf(Element row) => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(TextsOf(row.Node)[1]).Parent).Visual!.Foreground;

        public TextLeaf[] LeavesOf(Element element) => [.. TextsOf(element.Node).Select(node => App.Tree.Nodes.GetRef(node).Text!)];

        // The ranges of the row's title with a font of their own: the start, the length, the weight, and the family.
        public (int Start, int Length, int Weight, string? Family)[] StrongOf(Element row) =>
            LeavesOf(row)[0].Ranges is not { } ranges
                ? []
                :
                [
                    .. ranges
                        .Layout.ToArray()
                        .Where(static run => run.Font is not null)
                        .Select(static run => (run.Start, run.Length, (int)run.Font!.Value.Weight.Value, run.Font.Value.Family)),
                ];

        // The rectangle of a node in the window.
        public Rect RectOf(NodeHandle node)
        {
            Rect rect = App.Tree.Nodes.GetRef(node).Layout.Rect;
            for (NodeHandle parent = App.Tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = App.Tree.Nodes.GetRef(parent).Parent)
            {
                Rect outer = App.Tree.Nodes.GetRef(parent).Layout.Rect;
                rect = rect with { X = rect.X + outer.X, Y = rect.Y + outer.Y };
            }

            return rect;
        }

        public async ValueTask DisposeAsync()
        {
            _isOpen.Set(false);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        private List<NodeHandle> TextsOf(NodeHandle node)
        {
            var found = new List<NodeHandle>();
            void Walk(NodeHandle at)
            {
                if (App.Tree.Nodes.GetRef(at).Text is not null)
                {
                    found.Add(at);
                }

                for (NodeHandle child = App.Tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
                {
                    Walk(child);
                }
            }

            Walk(node);
            return found;
        }
    }
}
