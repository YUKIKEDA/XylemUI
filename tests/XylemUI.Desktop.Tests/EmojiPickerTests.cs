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
    /// A touch opens the skin tones by a long press on the cell, whose release picks nothing; a tap on a tone picks it. A touch that
    /// moves first, as a scroll does, opens none, and a tap on the cell picks the emoji.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker searched for "waving", so that the hand is the first cell.
    ///
    /// Steps:
    /// - A touch down on the hand; pump 499 ms; pump 1 ms; release. Tap the medium tone.
    /// - A touch down on the hand; move by 30; pump 600 ms; release. Tap the hand.
    ///
    /// Expected:
    /// - No popup at 499 ms, one at 500 ms and after the release with nothing picked; then the hand with the medium skin tone.
    /// - No popup for the touch that moved; then the hand.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SkinTones_OpenByALongPressOfATouch()
    {
        var picked = new List<string>();
        await using Scene scene = await Scene.StartAsync(picked.Add);
        scene.Type("waving");
        Element cell = scene.Cell("waving hand");
        var popups = new List<int>();

        scene.Touch(PointerInputKind.Down, cell);
        scene.App.Pump(TimeSpan.FromMilliseconds(499));
        popups.Add(scene.App.Popups.Count);
        scene.App.Pump(TimeSpan.FromMilliseconds(1));
        popups.Add(scene.App.Popups.Count);
        scene.Touch(PointerInputKind.Up, cell);
        _ = scene.App.PumpAndSettle();
        popups.Add(scene.App.Popups.Count);
        Assert.Equal([0, 1, 1], popups);
        Assert.Empty(picked);

        Element tone = scene.Cell("waving hand: medium skin tone");
        scene.Touch(PointerInputKind.Down, tone);
        scene.Touch(PointerInputKind.Up, tone);
        _ = scene.App.PumpAndSettle();
        Assert.Equal([MediumHand], picked);
        Assert.Empty(scene.App.Popups);

        scene.Touch(PointerInputKind.Down, cell);
        scene.Touch(PointerInputKind.Move, cell, 30);
        scene.App.Pump(TimeSpan.FromMilliseconds(600));
        Assert.Empty(scene.App.Popups);
        scene.Touch(PointerInputKind.Up, cell, 30);
        _ = scene.App.PumpAndSettle();
        picked.Clear();

        cell = scene.Cell("waving hand");
        scene.Touch(PointerInputKind.Down, cell);
        scene.Touch(PointerInputKind.Up, cell);
        _ = scene.App.PumpAndSettle();
        Assert.Equal([Hand], picked);
    }

    /// <summary>
    /// The picker has one list of skin tones for all its cells: assistive technology's Expand on a cell opens it against that cell,
    /// with that emoji's tones, also while it is open against another, and Collapse on a cell it is not open against leaves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker searched for "hand", so that the waving hand and the raised hand are listed.
    ///
    /// Steps:
    /// - Expand the waving hand, then the raised hand; collapse the waving hand; collapse the raised hand. Read the popup's cells and
    ///   which of the two cells is open after each.
    ///
    /// Expected:
    /// - The waving hand's tones and its cell open; the raised hand's tones, and its cell alone open, twice; then no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SkinTones_ExpandAgainstTheCellAsked()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Type("hand");
        Element waving = scene.Cell("waving hand");
        Element raised = scene.Cell("raised hand");

        Assert.Equal(("waving hand: light skin tone", true, false), Set(waving, open: true));
        Assert.Equal(("raised hand: light skin tone", false, true), Set(raised, open: true));
        Assert.Equal(("raised hand: light skin tone", false, true), Set(waving, open: false));
        Assert.Equal((null, false, false), Set(raised, open: false));

        (string? First, bool Waving, bool Raised) Set(Element cell, bool open)
        {
            Assert.True(scene.App.Tree.SetPopupOpen(cell.Node, open));
            _ = scene.App.PumpAndSettle();
            Assert.Equal(scene.App.Popups.Count, scene.Cells().Count(static name => name.EndsWith(": light skin tone", StringComparison.Ordinal)));
            return (scene.Cells().Find(static name => name.EndsWith(": light skin tone", StringComparison.Ordinal)), IsOpen(waving), IsOpen(raised));
        }

        bool IsOpen(Element cell) => scene.App.AccessibilityOf(cell).IsExpanded == true;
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
    /// The row under the grid has a button for each group. A press goes to the group, whose heading comes to the grid's top, and
    /// marks its button the current one; the focus stays, and the grid's next focus lands on the group's first emoji. The last
    /// group is the current one though the grid ends before its heading reaches the top.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with no emoji picked before; the search field focused.
    ///
    /// Steps:
    /// - Read the buttons and the current one. Press Food &amp; Drink's; read the current one and the first heading's place.
    /// - Press Flags'; read the current one. Press Food &amp; Drink's again, then Tab; read the focused cell.
    /// - Scroll the grid to its start; read the current one.
    ///
    /// Expected:
    /// - Nine buttons, Smileys &amp; People the current one, and Recent disabled.
    /// - Food &amp; Drink the current one, its heading at the grid's top, and the focus still in the field.
    /// - Flags; grapes, the group's first; Smileys &amp; People again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupButton_GoesToItsGroup()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.SearchBox)[0]);
        Assert.Equal(9, scene.Buttons().Count);
        Assert.Equal("Smileys & People", scene.CurrentButton());
        Assert.True(scene.IsDisabled(scene.Buttons()[0]));

        scene.App.Pointer.Click(scene.Button("Food & Drink"));
        _ = scene.App.PumpAndSettle();
        Element heading = scene.App.FindByRole(SemanticsRole.Group, "Food & Drink")[0];
        Element grid = scene.App.FindByRole(SemanticsRole.List)[0];
        Assert.Equal("Food & Drink", scene.CurrentButton());
        Assert.Equal(scene.App.Tree.ScrollOffsetOf(grid.Node).Y, scene.App.Tree.GetRect(heading.Node).Y);
        Assert.Equal(scene.App.FindByRole(SemanticsRole.SearchBox)[0].Node, scene.App.Tree.MainWindow.Focus.Focused);

        scene.App.Pointer.Click(scene.Button("Flags"));
        _ = scene.App.PumpAndSettle();
        Assert.Equal("Flags", scene.CurrentButton());

        scene.App.Pointer.Click(scene.Button("Food & Drink"));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(scene.Cell("grapes").Node, scene.App.Tree.MainWindow.Focus.Focused);

        _ = scene.App.Keyboard.Press(Key.Home, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        Assert.Equal("Smileys & People", scene.CurrentButton());
    }

    /// <summary>
    /// The first frame lists the first emoji alone, as the check of every emoji's fonts takes longer than a frame has; the turns of
    /// the UI thread after it list the rest, and a group's button pressed before then goes to its group once it is listed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker shown by a signal, with fonts it has not checked.
    ///
    /// Steps:
    /// - Show it and draw one frame; read the grid's farthest scroll, and press Flags' button; run the turns; read them again.
    ///
    /// Expected:
    /// - Under a quarter of the list at first, with no button of a group disabled; then the whole list, at Flags.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstFrame_ListsTheFirstEmojiAndTheRestFollow()
    {
        await using Scene scene = await Scene.StartAsync(settle: false);
        ScrollState grid = scene.Grid();
        float first = grid.MaxOffset.Get().Y;
        Assert.DoesNotContain(scene.Buttons().Skip(1), scene.IsDisabled);
        scene.App.Pointer.Click(scene.Button("Flags"));

        _ = scene.App.PumpAndSettle();

        Assert.InRange(first, 1, grid.MaxOffset.Get().Y / 4);
        Assert.Equal("Flags", scene.CurrentButton());
    }

    /// <summary>
    /// The first frame of a picker fills the grid to its lower edge at every size and scale, though it lists the first emoji alone, and
    /// makes few rows past it; the end of that list, scrolled to before the rest is listed, fills it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of the case's size, with fonts it has not checked.
    ///
    /// Steps:
    /// - Draw one frame; read the lower edge of the grid and of its last cell. Scroll to the end, and read them again after a frame.
    ///
    /// Expected:
    /// - The last cell reaches the grid's lower edge or goes past it, both times; by less than three rows of 40 the first time,
    ///   for the headings and the row a group ends in.
    /// </remarks>
    /// <param name="width">The picker's width.</param>
    /// <param name="height">The picker's height.</param>
    /// <param name="scale">The window's scale.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(400, 500, 1)]
    [InlineData(400, 500, 2)]
    [InlineData(400, 700, 1)]
    [InlineData(600, 500, 1)]
    [InlineData(600, 500, 2)]
    [InlineData(800, 500, 1)]
    [InlineData(800, 500, 2)]
    [InlineData(1200, 900, 1)]
    public async Task FirstFrame_HasNoEmptyRow(float width, float height, float scale)
    {
        await using Scene scene = await Scene.StartAsync(settle: false, width: width, height: height, scale: scale);

        Assert.InRange(scene.EmptyBelow(), -120, 0);
        ScrollState grid = scene.Grid();
        grid.ScrollTo(grid.MaxOffset.Get());
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        Assert.InRange(scene.EmptyBelow(), float.NegativeInfinity, 0);
    }

    /// <summary>
    /// Tab stops once in the row of groups, at the current group's button; the arrows, Home, and End walk the buttons that can be
    /// pressed, round the ends, and go nowhere in the grid until Enter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with no emoji picked before, whose Recent button is disabled; the search field focused.
    ///
    /// Steps:
    /// - Press Tab twice; then Right, End, Right, Left, and Home, reading the focused button after each. Press Right, then read the
    ///   current group; press Enter, and read it and the focus.
    ///
    /// Expected:
    /// - Smileys &amp; People; Animals &amp; Nature, Flags, Smileys &amp; People, Flags, Smileys &amp; People.
    /// - Smileys &amp; People the current one until Enter, then Animals &amp; Nature, which keeps the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupButtons_AreOneTabStopTheKeysWalk()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.SearchBox)[0]);
        var walked = new List<string?>();
        foreach (Key key in (Key[])[Key.Tab, Key.Tab, Key.Right, Key.End, Key.Right, Key.Left, Key.Home])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            walked.Add(scene.FocusedButton());
        }

        Assert.Equal([null, "Smileys & People", "Animals & Nature", "Flags", "Smileys & People", "Flags", "Smileys & People"], walked);

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        string? before = scene.CurrentButton();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(("Smileys & People", "Animals & Nature", "Animals & Nature"), (before, scene.CurrentButton(), scene.FocusedButton()));
    }

    /// <summary>
    /// While something is typed, only the groups with an emoji that matches have a button that can be pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker with a hand picked before.
    ///
    /// Steps:
    /// - Read which buttons are disabled; type "umbrella"; read them and the headings; type "zzz" after it; read them.
    ///
    /// Expected:
    /// - None; all but the headings' groups, Recent among them; all.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupButtons_WhileSearching_AreThoseThatMatch()
    {
        await using Scene scene = await Scene.StartAsync(options: new EmojiPickerOptions { Recent = [MediumHand] });
        Assert.DoesNotContain(scene.Buttons(), scene.IsDisabled);

        scene.Type("umbrella");
        List<string?> enabled = [.. scene.Buttons().Where(b => !scene.IsDisabled(b)).Select(b => scene.App.AccessibilityOf(b).Name)];
        Assert.Equal(scene.Groups(), enabled);

        scene.Type("zzz");
        Assert.All(scene.Buttons(), b => Assert.True(scene.IsDisabled(b)));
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
    /// With Windows' fonts, an emoji is drawn when no glyph is missing and its parts are joined, in one glyph or in several: a face, a
    /// hand with a skin tone, a woman technologist, families, and a couple are; a country's flag, which is two letters there, the
    /// flag of England, whose black flag alone shows, parts that no font joins, and an unassigned character are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - DirectWrite's font provider and the text tools over it, on the UI thread they belong to.
    ///
    /// Steps:
    /// - Ask whether the string is drawn.
    ///
    /// Expected:
    /// - As the case says.
    /// </remarks>
    /// <param name="emoji">The string.</param>
    /// <param name="drawn">Whether it is drawn.</param>
    [UiTheory]
    [InlineData(Grinning, true)]
    [InlineData(MediumHand, true)]
    [InlineData("\U0001F469\u200D\U0001F4BB", true)]
    [InlineData("\u2764\uFE0F", true)]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466", true)]
    [InlineData("\U0001F469\u200D\U0001F466", true)]
    [InlineData("\U0001F469\u200D\u2764\uFE0F\u200D\U0001F48B\u200D\U0001F468", true)]
    [InlineData("\U0001F9D1\u200D\U0001F91D\u200D\U0001F9D1", true)]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", false)]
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
    /// - DirectWrite's font provider and the text tools over it, on the UI thread they belong to.
    ///
    /// Steps:
    /// - Read the list's answers for the grinning face and Japan's flag; read the list again 10 times, in the
    ///   windows of <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - Drawn and not drawn; the later reads allocate nothing.
    /// </remarks>
    [UiFact]
    public void Drawn_LeavesOutCountryFlagsOnWindows()
    {
        using var fonts = new DirectWriteFontProvider();
        using var context = new TextContext(fonts);
        TextLanguage language = TextLanguage.FromTag("en");
        Assert.True(EmojiTable.TryFind(Grinning, out int face, out _));
        Assert.True(EmojiTable.TryFind("\U0001F1EF\U0001F1F5", out int flag, out _));

        ReadOnlySpan<bool> drawn = EmojiFonts.Drawn(context, language, EmojiTable.Count);
        (bool, bool) answers = (drawn[face], drawn[flag]);

        Assert.Equal((true, false), answers);
        PerformanceAssert.DoesNotAllocate(10, _ => EmojiFonts.Drawn(context, language, EmojiTable.Count));
    }

    // A window with a picker of 400 by 500.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app) => App = app;

        public HeadlessApp App { get; }

        public static async Task<Scene> StartAsync(
            Action<string>? onPick = null,
            EmojiPickerOptions? options = null,
            LocaleData? locale = null,
            bool settle = true,
            float width = 400,
            float height = 500,
            float scale = 1
        )
        {
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => EmojiPicker(onPick ?? (static _ => { }), options).Width(width).Height(height),
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = width,
                    Height = height,
                    Scale = scale,
                    CaretBlink = false,
                }
            );
            if (settle)
            {
                _ = app.PumpAndSettle();
            }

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

        // How far the grid goes on under its last cell; less than 0 when that cell goes past its lower edge.
        public float EmptyBelow()
        {
            float bottom = App.FindByRole(SemanticsRole.ListItem).Max(BottomOf);
            return BottomOf(App.FindByRole(SemanticsRole.List)[0]) - bottom;

            float BottomOf(Element element)
            {
                Rect box = App.Tree.WindowBoxOf(element.Node);
                return box.Y + box.Height;
            }
        }

        public ScrollState Grid() => App.Tree.ScrollStateOf(App.FindByRole(SemanticsRole.List)[0].Node)!;

        // The buttons of the row of groups, and the names of the current one and of the one that has the focus.
        public List<Element> Buttons() => [.. App.FindByRole(SemanticsRole.Button).Where(b => App.Tree.Nodes.GetRef(b.Node).Parent == Row)];

        public Element Button(string name) => Buttons().Single(b => App.AccessibilityOf(b).Name == name);

        public string? CurrentButton() => Buttons().Select(App.AccessibilityOf).SingleOrDefault(a => a.Current == SemanticsCurrent.True)?.Name;

        public string? FocusedButton() =>
            Buttons().Where(b => b.Node == App.Tree.MainWindow.Focus.Focused).Select(b => App.AccessibilityOf(b).Name).SingleOrDefault();

        public bool IsDisabled(Element button) => App.AccessibilityOf(button).IsDisabled;

        private Handle<UiNode> Row => App.FindByRole(SemanticsRole.Toolbar)[0].Node;

        // A touch's input at the middle of a node, moved down by some pixels.
        public void Touch(PointerInputKind kind, Element node, int down = 0)
        {
            Rect box = App.Tree.WindowBoxOf(node.Node);
            App.Input.Handle(
                new PointerInput(
                    kind,
                    (int)(box.X + (box.Width / 2)),
                    (int)(box.Y + (box.Height / 2)) + down,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                    KeyModifiers.None,
                    kind == PointerInputKind.Down ? 1 : 0,
                    App.Time.Elapsed,
                    PointerType.Touch
                )
            );
        }

        public Element Cell(string name) => App.FindByRole(SemanticsRole.ListItem, name)[0];

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
