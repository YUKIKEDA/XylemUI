using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The emoji picker (row B8, design §13.1, "絵文字の選択") in a headless window: its search, its groups, the emoji picked before, the skin
// tones, and the names assistive technology reads; and, with DirectWrite's fonts, which emoji are drawn.
public sealed class EmojiPickerTests
{
    private const string Grinning = "\U0001F600";
    private const string Hand = "\U0001F44B";
    private const string MediumHand = "\U0001F44B\U0001F3FD";

    /// <summary>
    /// A click and Enter on a cell pick its emoji: the picker's function runs, then the app's with the same emoji.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with OnUsed; the names in English.
    ///
    /// Steps:
    /// - Click the grinning face; press Right, then Enter.
    ///
    /// Expected:
    /// - The grinning face, then the face after it in Unicode's order, each to onPick and then to OnUsed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pick_ByClickAndByKey()
    {
        var log = new List<string>();
        await using Scene scene = await Scene.StartAsync(e => log.Add("pick " + e), new EmojiPickerOptions { OnUsed = e => log.Add("used " + e) });

        scene.App.Pointer.Click(scene.Cell("grinning face"));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(["pick " + Grinning, "used " + Grinning, "pick \U0001F603", "used \U0001F603"], log);
    }

    /// <summary>
    /// The groups are under their headings, and a search keeps the ones that have an emoji that matches, in the list's order; with no
    /// match the picker says so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with no emoji picked before.
    ///
    /// Steps:
    /// - Read the first heading; type "umbrella"; read the headings and the cells; type "zzz" after it; read them again.
    ///
    /// Expected:
    /// - Smileys &amp; People first; then only groups with an umbrella, whose cells have the word in their names or search words, the
    ///   umbrella among them; then no cell, and the text "No results found".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_KeepsTheGroupsWithAMatch()
    {
        await using Scene scene = await Scene.StartAsync();
        Assert.Equal("Smileys & People", scene.Groups()[0]);

        scene.Type("umbrella");

        Assert.DoesNotContain("Smileys & People", scene.Groups());
        Assert.Contains("umbrella", scene.Cells());
        Assert.InRange(scene.Cells().Count, 1, 10);

        scene.Type("zzz");

        Assert.Empty(scene.Cells());
        Assert.Single(scene.App.FindByRole(SemanticsRole.Text, "No results found"));
    }

    /// <summary>
    /// The emoji picked before come first under their heading, the newest first and at most MaxRecent, without the strings that are no
    /// emoji of the list and without a second of one emoji; a search leaves the group out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with MaxRecent 2 and the app's "x", the hand with a medium skin tone, the same again, the grinning face, and the cat
    ///   face.
    ///
    /// Steps:
    /// - Read the headings and the first cells; type "hand".
    ///
    /// Expected:
    /// - Recently used, with the toned hand and the grinning face, then Smileys &amp; People from the grinning face on; while
    ///   searching, no Recently used.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recent_ComesFirst()
    {
        await using Scene scene = await Scene.StartAsync(
            options: new EmojiPickerOptions { Recent = ["x", MediumHand, MediumHand, Grinning, "\U0001F431"], MaxRecent = 2 }
        );

        Assert.Equal(["Recently used", "Smileys & People"], scene.Groups().Take(2));
        Assert.Equal(["waving hand: medium skin tone", "grinning face", "grinning face"], scene.Cells().Take(3));

        scene.Type("hand");

        Assert.DoesNotContain("Recently used", scene.Groups());
    }

    /// <summary>
    /// An emoji picked now enters Recently used when the list is made next, so that nothing moves under the pointer (the owner's
    /// decision on Issue #1324): when the search text changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with no emoji picked before.
    ///
    /// Steps:
    /// - Click the grinning face; read the first heading. Type "a", then clear the search with Esc; read the first heading and cell.
    ///
    /// Expected:
    /// - Smileys &amp; People after the click; Recently used with the grinning face after the search is cleared.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recent_TakesAPickWhenTheListIsMadeNext()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.App.Pointer.Click(scene.Cell("grinning face"));
        _ = scene.App.PumpAndSettle();
        Assert.Equal("Smileys & People", scene.Groups()[0]);

        scene.Type("a");
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("Recently used", "grinning face"), (scene.Groups()[0], scene.Cells()[0]));
    }

    /// <summary>
    /// The skin tones of an emoji open from its cell by the right button, Shift+F10, and the application key, in a list of five whose
    /// first has the focus; the one chosen is picked with its tone, and the list closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker searched for "waving", so that the hand is the first cell.
    ///
    /// Steps:
    /// - Open the skin tones of the hand; read the popup's cells; press Right twice, then Enter.
    ///
    /// Expected:
    /// - The five names, from light to dark; the hand with the medium skin tone is picked, and no popup is open.
    /// </remarks>
    /// <param name="by">What opens them.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("right button")]
    [InlineData("Shift+F10")]
    [InlineData("application key")]
    public async Task SkinTones_OpenFromTheCell(string by)
    {
        var picked = new List<string>();
        await using Scene scene = await Scene.StartAsync(picked.Add);
        scene.Type("waving");
        Element cell = scene.Cell("waving hand");
        switch (by)
        {
            case "right button":
                scene.App.Pointer.Click(cell, PointerButton.Right);
                break;
            case "Shift+F10":
                _ = scene.App.Focus(cell);
                _ = scene.App.Keyboard.Press(Key.F10, KeyModifiers.Shift);
                break;
            default:
                _ = scene.App.Focus(cell);
                _ = scene.App.Keyboard.Press(Key.Apps);
                break;
        }

        _ = scene.App.PumpAndSettle();
        string[] tones = [.. scene.Cells().Where(static name => name.StartsWith("waving hand:", StringComparison.Ordinal))];
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [
                "waving hand: light skin tone",
                "waving hand: medium-light skin tone",
                "waving hand: medium skin tone",
                "waving hand: medium-dark skin tone",
                "waving hand: dark skin tone",
            ],
            tones
        );
        Assert.Equal([MediumHand], picked);
        Assert.Empty(scene.App.Popups);
    }

    /// <summary>
    /// An emoji with no skin tones opens no list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker.
    ///
    /// Steps:
    /// - Click the grinning face with the right button.
    ///
    /// Expected:
    /// - No popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SkinTones_NotForAnEmojiWithNone()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.App.Pointer.Click(scene.Cell("grinning face"), PointerButton.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Empty(scene.App.Popups);
    }

    /// <summary>
    /// In a window in Japanese, which this test app declares, the headings, the names, and the search's hint are Japanese, and the
    /// search finds an emoji by its Japanese name and by its English one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker in ja.
    ///
    /// Steps:
    /// - Read the first heading and the field's name; type 振る; read the cells; clear, and type "waving".
    ///
    /// Expected:
    /// - スマイリーと人々 and 絵文字を検索; 手を振る found by both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InJapanese_ItsNamesAndSearchAreJapanese()
    {
        await using Scene scene = await Scene.StartAsync(locale: CldrLocales.Ja);
        Assert.Equal("スマイリーと人々", scene.Groups()[0]);
        Assert.Single(scene.App.FindByRole(SemanticsRole.SearchBox, "絵文字を検索"));

        scene.Type("振る");
        Assert.Contains("手を振る", scene.Cells());

        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.Type("waving");
        Assert.Contains("手を振る", scene.Cells());
    }

    /// <summary>
    /// The app's cell shows the emoji it is given, and the cell's name stays the emoji's alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker whose Cell makes a text of the emoji and "!".
    ///
    /// Steps:
    /// - Read the first cell's name and the strings Cell was given.
    ///
    /// Expected:
    /// - "grinning face"; the grinning face first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cell_MakesTheLook()
    {
        var given = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            options: new EmojiPickerOptions
            {
                Cell = emoji =>
                {
                    given.Add(emoji);
                    return Elements.Text(emoji + "!");
                },
            }
        );

        Assert.Equal(("grinning face", Grinning), (scene.Cells()[0], given[0]));
    }

    /// <summary>
    /// With Windows' fonts, an emoji is drawn when it is one glyph: a face, a hand with a skin tone, and a joined woman technologist
    /// are; a country's flag, which is two letters there, an emoji's part that does not join, and an unassigned character are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - DirectWrite's font provider.
    ///
    /// Steps:
    /// - Ask whether the string is drawn.
    ///
    /// Expected:
    /// - As the case says.
    /// </remarks>
    /// <param name="emoji">The string.</param>
    /// <param name="drawn">Whether it is drawn.</param>
    [Theory]
    [InlineData(Grinning, true)]
    [InlineData(MediumHand, true)]
    [InlineData("\U0001F469\u200D\U0001F4BB", true)]
    [InlineData("\u2764\uFE0F", true)]
    [InlineData("\U0001F1EF\U0001F1F5", false)]
    [InlineData("\U0001F600\u200D\U0001F4BB", false)]
    [InlineData("\U000E0000", false)]
    public void IsDrawn_AsWindowsFontsDraw(string emoji, bool drawn)
    {
        using var fonts = new DirectWriteFontProvider();
        using var context = new TextContext(fonts);

        Assert.Equal(drawn, EmojiFonts.IsDrawn(context, emoji, TextLanguage.FromTag("en")));
    }

    /// <summary>
    /// With Windows' fonts the list has faces and has no country's flag, and the answer is kept for the next picker.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - DirectWrite's font provider.
    ///
    /// Steps:
    /// - Read the list's answers for the grinning face and Japan's flag; read them again and count the allocated bytes.
    ///
    /// Expected:
    /// - Drawn and not drawn; 0 bytes the second time.
    /// </remarks>
    [Fact]
    public void Drawn_LeavesOutCountryFlagsOnWindows()
    {
        using var fonts = new DirectWriteFontProvider();
        using var context = new TextContext(fonts);
        TextLanguage language = TextLanguage.FromTag("en");
        Assert.True(EmojiTable.TryFind(Grinning, out int face, out _));
        Assert.True(EmojiTable.TryFind("\U0001F1EF\U0001F1F5", out int flag, out _));

        ReadOnlySpan<bool> drawn = EmojiFonts.Drawn(context, language);
        (bool, bool) answers = (drawn[face], drawn[flag]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = EmojiFonts.Drawn(context, language);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal((true, false), answers);
        Assert.Equal(0, bytes);
    }

    // A window with a picker of 400 by 500.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app) => App = app;

        public HeadlessApp App { get; }

        public static async Task<Scene> StartAsync(Action<string>? onPick = null, EmojiPickerOptions? options = null, LocaleData? locale = null)
        {
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => EmojiPicker(onPick ?? (static _ => { }), options).Width(400).Height(500),
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 400,
                    Height = 500,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app);
        }

        public void Type(string text)
        {
            _ = App.Focus(App.FindByRole(SemanticsRole.SearchBox)[0]);
            _ = App.Keyboard.Press(Key.End);
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        // The names of the headings and of the cells made, in the tree's order.
        public List<string?> Groups() => [.. App.FindByRole(SemanticsRole.Group).Select(g => App.AccessibilityOf(g).Name)];

        public List<string> Cells() => [.. App.FindByRole(SemanticsRole.ListItem).Select(c => App.AccessibilityOf(c).Name!)];

        public Element Cell(string name) => App.FindByRole(SemanticsRole.ListItem, name)[0];

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
