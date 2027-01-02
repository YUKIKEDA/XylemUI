using Gallery;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Gallery.Tests.GalleryHeadless;

namespace XylemUI.Gallery.Tests;

// The Gallery's pages, opened headless as design §13.3's "CI" says (Issue #1795, proposal 10): each control's page opens, its
// samples' theme and the language change, nothing throws, and the accessibility tree has the role and the name of each sample's
// control. The tests fix the OS's language, since they compare the Gallery's words.
public sealed class GalleryPageTests
{
    /// <summary>
    /// The page of each control of the Gallery's groups opens with its samples in the light, dark, and high-contrast appearances of
    /// the OS, takes the other theme for its samples from its header's button, and keeps them in the other language, with no error;
    /// each progress, meter, and slider of its samples has a name in both languages.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless at 1,200 by 800, in English and the OS's light appearance, with settings kept in memory; with reduced
    ///   motion for the pages of ProgressBar, ProgressRing, and Skeleton, whose samples would move for ever.
    ///
    /// Steps:
    /// - Open the control's page; read the accessibility tree.
    /// - Set the OS's appearance to dark, then to high contrast, pumping after each; read the tree after each.
    /// - Press the header's button of the samples' theme; pump.
    /// - Set the language to Japanese; pump; read the tree again.
    ///
    /// Expected:
    /// - The tree has the role and the name of the first sample's control in each appearance, and after the language changes.
    /// - Each node of the roles ProgressBar, Meter, and Slider has a name, in English and after the change; none of the names in
    ///   Japanese is the one it had in English.
    /// - The first sample's title shows in English, and in Japanese after the change.
    /// - Nothing threw, and no scope leaked.
    /// </remarks>
    /// <param name="name">The control's name.</param>
    /// <param name="role">The role of the first sample's control.</param>
    /// <param name="label">Its name, or <see langword="null"/> for any.</param>
    /// <param name="en">The first sample's title in English.</param>
    /// <param name="ja">The same in Japanese.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Button", SemanticsRole.Button, "Standard button", "A simple button", "簡単なボタン")]
    [InlineData("ToggleButton", SemanticsRole.Button, "Toggle button", "A toggle button", "トグルボタン")]
    [InlineData("RepeatButton", SemanticsRole.Button, "Click and hold", "A repeat button", "くり返すボタン")]
    [InlineData("SplitButton", SemanticsRole.Button, "Save", "A split button with a menu", "メニューの付いた分割ボタン")]
    [InlineData("ToggleSplitButton", SemanticsRole.Button, "Bold", "A toggle split button with a menu", "メニューの付いたトグル分割ボタン")]
    [InlineData("DropDownButton", SemanticsRole.Button, "Sort", "A drop-down button with a menu", "メニューを開くボタン")]
    [InlineData("HyperlinkButton", SemanticsRole.Hyperlink, "XylemUI on GitHub", "Hyperlink buttons", "ハイパーリンクのボタン")]
    [InlineData("SegmentedButton", SemanticsRole.RadioButton, "Week", "Choosing one", "1 つを選ぶ")]
    [InlineData("ButtonGroup", SemanticsRole.Button, "Cut", "A group of buttons", "ボタンのまとまり")]
    [InlineData("CompoundButton", SemanticsRole.Button, "New message", "A button with a second line", "2 行目のあるボタン")]
    [InlineData("HoldButton", SemanticsRole.Button, "Hold to erase", "A button to hold", "長押しするボタン")]
    [InlineData("Checkbox", SemanticsRole.CheckBox, "Two-state checkbox", "A two-state checkbox", "2 つの状態のチェックボックス")]
    [InlineData("Radio", SemanticsRole.RadioButton, "Option 1", "A group of radios", "ラジオのまとまり")]
    [InlineData("Slider", SemanticsRole.Slider, null, "A simple slider", "簡単なスライダー")]
    [InlineData("Select", SemanticsRole.ComboBox, null, "A select with items", "項目を並べた選択欄")]
    [InlineData("Switch", SemanticsRole.Switch, "Wi-Fi", "A simple switch", "簡単なスイッチ")]
    [InlineData("Rating", SemanticsRole.Slider, null, "A rating that can be cleared", "消せる評価")]
    [InlineData("ColorPicker", SemanticsRole.Slider, null, "A simple color picker", "簡単な色の選択")]
    [InlineData("SwatchPicker", SemanticsRole.RadioButton, null, "Swatches of colors", "色の見本")]
    [InlineData("Dial", SemanticsRole.Slider, null, "A dial of an angle", "角度のつまみ")]
    [InlineData("TreeSelect", SemanticsRole.ComboBox, null, "Choosing one node", "1 つの節を選ぶ")]
    [InlineData("Cascader", SemanticsRole.ComboBox, null, "Choosing a place level by level", "段ごとに場所を選ぶ")]
    [InlineData("Transfer", SemanticsRole.CheckBox, null, "Moving items between two lists", "2 つの一覧の間で移す")]
    [InlineData("FontPicker", SemanticsRole.ComboBox, null, "A font picker", "フォントの選択")]
    [InlineData("Tabs", SemanticsRole.TabItem, "Document 1", "Tabs that the user adds and closes", "足せて閉じられるタブ")]
    [InlineData("Stack", SemanticsRole.TabItem, "Photos", "A stack that a tab strip switches", "タブの帯で切り替える Stack")]
    [InlineData("Stepper", SemanticsRole.TabItem, null, "A stepper of three steps", "3 段の Stepper")]
    [InlineData("Expander", SemanticsRole.Disclosure, "This text is in the header", "An expander with text", "文字の Expander")]
    [InlineData("Accordion", SemanticsRole.Disclosure, "General", "An accordion of three sections", "3 つの節の Accordion")]
    [InlineData("GroupBox", SemanticsRole.Group, "Notifications", "A group box of checkboxes", "チェックボックスの GroupBox")]
    [InlineData("SplitView", SemanticsRole.Separator, "List", "Two panes, one that collapses", "片方を畳める 2 区画")]
    [InlineData("Viewbox", SemanticsRole.Slider, null, "Content scaled to a size", "大きさに合わせた中身")]
    [InlineData("ListBox", SemanticsRole.ListBoxItem, "Cherry", "A list of text items", "文字の項目の一覧")]
    [InlineData("GridView", SemanticsRole.ListBoxItem, "Teal", "A grid of colored tiles", "色のタイルの格子")]
    [InlineData("Tree", SemanticsRole.TreeItem, "Work", "A tree of folders and files", "フォルダーとファイルのツリー")]
    [InlineData("Table", SemanticsRole.Row, null, "A table of people", "人の一覧の表")]
    [InlineData("TreeTable", SemanticsRole.Row, null, "A table of teams that open to their people", "部署を開くと人が出る表")]
    [InlineData("FlipView", SemanticsRole.Button, null, "A flip view of five pages", "5 枚をめくる FlipView")]
    [InlineData("ColumnView", SemanticsRole.TreeItem, "Budget.xlsx", "Folders opened in columns", "列で開くフォルダー")]
    [InlineData("PropertyGrid", SemanticsRole.Switch, null, "The properties of a shape", "図形の性質")]
    [InlineData("SettingsCard", SemanticsRole.Switch, null, "A settings card with a switch", "スイッチのある設定の行")]
    [InlineData("NavigationView", SemanticsRole.ListItem, "Mail", "A pane at the left", "左のペイン")]
    [InlineData("BreadcrumbBar", SemanticsRole.Button, "Home", "A path of folders", "フォルダーの道筋")]
    [InlineData("TabStrip", SemanticsRole.TabItem, "Unread", "Headers that switch the content", "中身を切り替える見出し")]
    [InlineData("PipsPager", SemanticsRole.ListItem, null, "A pips pager with a flip view", "めくる一覧と組み合わせた点の並び")]
    [InlineData("PagerControl", SemanticsRole.Button, null, "A pager of twenty pages", "20 ページのページ送り")]
    [InlineData("StatusBar", SemanticsRole.Status, null, "A status bar under a text area", "文字の欄の下の状態の帯")]
    [InlineData("TitleBar", SemanticsRole.Button, "Show window", "A title bar with an icon and a title", "アイコンと題のあるタイトルバー")]
    [InlineData("TabOverview", SemanticsRole.Button, "Show all tabs", "An overview of document tabs", "文書のタブの一覧")]
    [InlineData("Tooltip", SemanticsRole.Button, "Button with a simple tooltip", "A tooltip of text on a button", "ボタンの文字のツールチップ")]
    [InlineData("ProgressBar", SemanticsRole.ProgressBar, null, "A bar that does not know how far the work is", "進み具合の分からない棒")]
    [InlineData("ProgressRing", SemanticsRole.ProgressBar, null, "Rings that do not know how far the work is", "進み具合の分からない輪")]
    [InlineData("Meter", SemanticsRole.Meter, null, "A meter with low and high levels", "低い値と高い値のある計器")]
    [InlineData("InfoBar", SemanticsRole.Status, null, "The severities of an info bar", "知らせの重さの切り替え")]
    [InlineData("Toast", SemanticsRole.Button, "Show toast", "A toast of a severity", "重さを選んだトースト")]
    [InlineData("TeachingTip", SemanticsRole.Button, "Show targeted tip", "A tip that points at a button", "ボタンを指す説明")]
    [InlineData("ProgressDialog", SemanticsRole.Button, "Copy files", "A copy of ten files", "10 個のファイルのコピー")]
    [InlineData("InfoBadge", SemanticsRole.Text, "5", "The colors and sizes of a badge", "バッジの色と大きさ")]
    [InlineData("Skeleton", SemanticsRole.ProgressBar, null, "The skeleton of a card", "カードの骨組み")]
    [InlineData("EmptyState", SemanticsRole.Button, "Refresh", "An empty inbox", "空の受信トレイ")]
    [InlineData("Result", SemanticsRole.Button, "Back to orders", "The severities of a result", "結果の重さの切り替え")]
    [InlineData("Statistic", SemanticsRole.Text, "1,128", "Figures with a prefix and a suffix", "前と後ろに文字のある数")]
    [InlineData("Timeline", SemanticsRole.ListItem, null, "The timeline of an order", "注文の時系列")]
    [InlineData("DescriptionList", SemanticsRole.ListItem, null, "Keys beside their values", "値の横のキー")]
    public async Task PartPage_OpenedThemedAndTranslated_ShowsItsSamplesWithNoError(
        string name,
        SemanticsRole role,
        string? label,
        string en,
        string ja
    )
    {
        GalleryPart part = GalleryCatalog.Find(name)!;

        // A progress bar or ring that does not know how far the work is, and a skeleton, move for as long as they show, and the
        // navigation view keeps a page it left; under reduced motion they hold still, so that the app ends with no frame due. The
        // motion goes on after its page is hidden, which is the bug of Issue #2506; its fix takes this setting away.
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(
            GallerySettings.Load(null),
            Options() with
            {
                ReduceMotion = name is "ProgressBar" or "ProgressRing" or "Skeleton",
            }
        );
        await using HeadlessApp owned = app;

        nav.Open(GalleryApp.KeyOf(part));
        _ = app.PumpAndSettle();
        Assert.True(app.FindByRole(role, label).Count > 0, Describe(app));
        Assert.NotEmpty(app.FindAll(en));
        string[] english = RangeNames(app);

        foreach (SystemAppearance appearance in new[] { Dark, HighContrast })
        {
            app.SetSystemAppearance(appearance);
            _ = app.PumpAndSettle();
            Assert.True(app.FindByRole(role, label).Count > 0, Describe(app));
        }

        app.Pointer.Click(app.FindAll("part-theme")[^1]);
        _ = app.PumpAndSettle();
        nav.Settings.Language.Set(GalleryLanguage.Japanese);
        _ = app.PumpAndSettle();

        Assert.True(app.FindByRole(role, label).Count > 0, Describe(app));
        Assert.NotEmpty(app.FindAll(ja));
        string[] japanese = RangeNames(app);
        Assert.Equal(english.Length, japanese.Length);
        for (int i = 0; i < english.Length; i++)
        {
            Assert.NotEqual(english[i], japanese[i]);
        }

        Assert.Empty(app.TakeExceptions());
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// Each sample of the title bar opens a window of the Gallery's own whose title bar is the sample's; a second press opens no
    /// second window, and the windows stay open when the page is left, as WinUI Gallery's sample window does (Issue #1795,
    /// issuecomment-8299466529 and issuecomment-8302397122).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, on the page of TitleBar.
    ///
    /// Steps:
    /// - For each "Show window" button: press it; read the windows and the title bars of the newest. Press the first button again;
    ///   read the windows. Open the home page; read the windows.
    ///
    /// Expected:
    /// - Three buttons; after the presses two, three, and four windows, each newest with one title bar; four windows after the
    ///   second press and after the home page opens.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TitleBarSamples_EachOpenAWindowOfTheirOwn()
    {
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        var seen = new List<string>();
        nav.Open("part:TitleBar");
        _ = app.PumpAndSettle();
        IReadOnlyList<Element> buttons = app.FindByRole(SemanticsRole.Button, "Show window");
        foreach (Element button in buttons)
        {
            app.Pointer.Click(button);
            _ = app.PumpAndSettle();
            seen.Add(app.Windows.Count + " " + app.Windows[^1].FindByRole(SemanticsRole.TitleBar).Count);
        }

        app.Pointer.Click(buttons[0]);
        _ = app.PumpAndSettle();
        int again = app.Windows.Count;
        nav.Open(GalleryApp.HomeKey);
        _ = app.PumpAndSettle();

        Assert.Equal(3, buttons.Count);
        Assert.Equal(["2 1", "3 1", "4 1"], seen);
        Assert.Equal(4, again);
        Assert.Equal(4, app.Windows.Count);
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// The title bar of the window the heights sample opened follows the select while the window is open (Issue #1795).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, on the page of TitleBar.
    ///
    /// Steps:
    /// - Press the third "Show window" button; read the windows and the height of the new window's title bar. Choose "Expanded" in
    ///   the page's select; read them again. Choose "Compact"; read them again.
    ///
    /// Expected:
    /// - Two windows each time; the bar 32 high, then 48, then 32.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TitleBarHeightsSample_SelectChanged_OpenWindowsBarFollows()
    {
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        var seen = new List<string>();
        nav.Open("part:TitleBar");
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "Show window")[2]);
        _ = app.PumpAndSettle();
        Read();
        Choose("Expanded");
        Choose("Compact");

        Assert.Equal(["2 32", "2 48", "2 32"], seen);
        Assert.Empty(app.TakeExceptions());

        void Choose(string height)
        {
            app.Pointer.Click(app.FindByRole(SemanticsRole.ComboBox)[^1]);
            _ = app.PumpAndSettle();
            app.Pointer.Click(app.FindAll(height)[^1]);
            _ = app.PumpAndSettle();
            Read();
        }

        void Read()
        {
            HeadlessWindow window = app.Windows[^1];
            Element bar = window.FindByRole(SemanticsRole.TitleBar)[0];
            seen.Add(app.Windows.Count + " " + window.AccessibilityOf(bar).Bounds.Height);
        }
    }

    /// <summary>
    /// The theme a page's header gave its samples goes back when the page is left (Issue #1795, proposal 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English and the OS's light appearance, on the page of Button.
    ///
    /// Steps:
    /// - Press the header's button of the samples' theme; read the samples' variant and the window's.
    /// - Open the home page, then the page of Button again; read the samples' variant again.
    ///
    /// Expected:
    /// - The samples are dark after the press while the window stays light; after the return they take the window's theme.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SamplesTheme_PageLeft_GoesBack()
    {
        (HeadlessApp app, GalleryNavigation nav, IReadOnlySignal<FluentTheme> theme, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        nav.Open("part:Button");
        _ = app.PumpAndSettle();

        app.Pointer.Click(app.FindAll("part-theme")[^1]);
        _ = app.PumpAndSettle();
        ThemeVariant? pressed = nav.SamplesVariant.Get();
        ThemeVariant window = theme.Get().Variant;
        nav.Open(GalleryApp.HomeKey);
        _ = app.PumpAndSettle();
        nav.Open("part:Button");
        _ = app.PumpAndSettle();

        Assert.Equal(ThemeVariant.Dark, pressed);
        Assert.Equal(ThemeVariant.Light, window);
        Assert.Null(nav.SamplesVariant.Get());
    }

    /// <summary>
    /// In a sample's card, the sample, the header "Source code", and the code start on one left edge, 16 inside the frame (Issue
    /// #1795, the owner's answer on the card's padding).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, on Button's page.
    ///
    /// Steps:
    /// - Click the first "Source code"; read the left edges of the button "Standard button", the text of the first "Source code"
    ///   header (17 inside its button), and the first card's code.
    ///
    /// Expected:
    /// - The three left edges are equal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SampleCard_SampleHeaderAndCode_StartOnOneLeftEdge()
    {
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        nav.Open("part:Button");
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.FindAll("Source code")[0]);
        _ = app.PumpAndSettle();

        // The header's text is a part of its disclosure button, not a node of its own: it starts after the button's padding of 16
        // (Fluent's ExpanderHeaderPadding), and 1 more that the card adds.
        float sample = app.AccessibilityOf(app.FindByRole(SemanticsRole.Button, "Standard button")[0]).Bounds.X;
        float header = app.AccessibilityOf(app.FindByRole(SemanticsRole.Disclosure, "Source code")[0]).Bounds.X + 17;
        float code = app.AccessibilityOf(app.FindAll("sample-code")[0]).Bounds.X;

        Assert.Equal((sample, sample), (header, code));
    }

    /// <summary>
    /// The home page's tile of a group opens the group's page, and a tile there opens the control's page, which goes to the front
    /// of the recent list, written to the settings' file (design §13.3, "ホームのページ" and "設定の保存").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, with the settings in an empty folder of its own.
    ///
    /// Steps:
    /// - Click the tile "Buttons"; click the tile "HoldButton".
    /// - Read the recent list; start the Gallery again from the same folder, and read the home page.
    ///
    /// Expected:
    /// - The group's page, then HoldButton's page, is selected; the recent list is HoldButton, and the file says so.
    /// - The home page of the new start shows the recent list with HoldButton's tile.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HomeTiles_GroupThenControl_OpenTheirPagesAndKeepTheRecentList()
    {
        using var folder = new TemporaryFolder();
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(folder.Path), Options());
        await using (app)
        {
            Assert.Empty(app.FindAll("home-recent"));
            app.Pointer.Click(Tiles(app, "Buttons")[0]);
            _ = app.PumpAndSettle();
            Assert.Equal("group:buttons", nav.Selected.Get());

            app.Pointer.Click(Tiles(app, "HoldButton")[0]);
            _ = app.PumpAndSettle();
            Assert.Equal("part:HoldButton", nav.Selected.Get());
            Assert.Equal(["HoldButton"], nav.Settings.Recent.Get());
            Assert.Contains("\"HoldButton\"", File.ReadAllText(folder.Settings), StringComparison.Ordinal);
        }

        (HeadlessApp again, _, _, _) = await StartAsync(GallerySettings.Load(folder.Path), Options());
        await using HeadlessApp ownedAgain = again;
        Assert.NotEmpty(again.FindAll("home-recent"));
        Assert.NotEmpty(Tiles(again, "HoldButton"));
    }

    /// <summary>
    /// The star of a control's page makes it a favorite, which the home page shows in place of the line that says how to add one,
    /// and which the settings' file keeps.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, with the settings in an empty folder of its own.
    ///
    /// Steps:
    /// - Read the home page's favorites; open the page of SplitButton and press its star; open the home page.
    ///
    /// Expected:
    /// - Before: the line "No favorites yet. …". After: the favorites are SplitButton, the file says so, and the home page has
    ///   SplitButton's tile and not the line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FavoriteStar_Pressed_PutsTheControlOnTheHomePage()
    {
        using var folder = new TemporaryFolder();
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(folder.Path), Options());
        await using HeadlessApp owned = app;
        const string empty = "No favorites yet. Favorite a control with the star button on its page.";
        Assert.NotEmpty(app.FindAll(empty));

        nav.Open("part:SplitButton");
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.FindAll("part-favorite")[^1]);
        _ = app.PumpAndSettle();
        nav.Open(GalleryApp.HomeKey);
        _ = app.PumpAndSettle();

        Assert.Equal(["SplitButton"], nav.Settings.Favorites.Get());
        Assert.Contains("\"SplitButton\"", File.ReadAllText(folder.Settings), StringComparison.Ordinal);
        Assert.Empty(app.FindAll(empty));
        Assert.NotEmpty(Tiles(app, "SplitButton"));
    }

    /// <summary>
    /// The language of the settings changes the Gallery's words and the controls' at once, and is written to the file; the system
    /// setting follows the OS's language, English unless it is Japanese (design §13.3, "言語").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless with the settings in an empty folder of its own, the OS's language as each case's tag.
    ///
    /// Steps:
    /// - Read the home item's name; set the language to Japanese, then English; read it after each.
    ///
    /// Expected:
    /// - First the OS's: "Home" for en-US and fr-FR, "ホーム" for ja-JP; then "ホーム", then "Home"; the file says "en".
    /// </remarks>
    /// <param name="tag">The OS's language.</param>
    /// <param name="first">The home item's name at the start.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", "Home")]
    [InlineData("fr-FR", "Home")]
    [InlineData("ja-JP", "ホーム")]
    public async Task Language_ChangedInTheSettings_ChangesTheWordsAndIsWritten(string tag, string first)
    {
        using var folder = new TemporaryFolder();
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(folder.Path), Options(tag));
        await using HeadlessApp owned = app;
        Assert.NotEmpty(app.FindAll(first));

        nav.Settings.Language.Set(GalleryLanguage.Japanese);
        _ = app.PumpAndSettle();
        Assert.NotEmpty(app.FindAll("ホーム"));
        nav.Settings.Language.Set(GalleryLanguage.English);
        _ = app.PumpAndSettle();

        Assert.NotEmpty(app.FindAll("Home"));
        Assert.Contains("\"language\": \"en\"", File.ReadAllText(folder.Settings), StringComparison.Ordinal);
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// The theme of the settings is the window's, written to the file; the system setting and the OS's high contrast give the OS's
    /// (design §13.3, "ダークとライト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English and the OS's light appearance, with the settings in an empty folder of its own.
    ///
    /// Steps:
    /// - Set the theme to dark; read the window's theme. Turn the OS's high contrast on; read it. Set the theme to the system's,
    ///   turn high contrast off; read it.
    ///
    /// Expected:
    /// - Dark, and the file says "dark"; then high contrast; then light.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Theme_ChangedInTheSettings_IsTheWindowsUnlessTheOsIsInHighContrast()
    {
        using var folder = new TemporaryFolder();
        (HeadlessApp app, GalleryNavigation nav, IReadOnlySignal<FluentTheme> theme, _) = await StartAsync(
            GallerySettings.Load(folder.Path),
            Options()
        );
        await using HeadlessApp owned = app;
        nav.Open(GalleryApp.SettingsKey);
        _ = app.PumpAndSettle();

        nav.Settings.Theme.Set(GalleryTheme.Dark);
        _ = app.PumpAndSettle();
        ThemeVariant dark = theme.Get().Variant;
        string file = File.ReadAllText(folder.Settings);
        app.SetSystemAppearance(HighContrast);
        _ = app.PumpAndSettle();
        ThemeVariant contrast = theme.Get().Variant;
        nav.Settings.Theme.Set(GalleryTheme.System);
        app.SetSystemAppearance(Light);
        _ = app.PumpAndSettle();

        Assert.Equal(ThemeVariant.Dark, dark);
        Assert.Contains("\"theme\": \"dark\"", file, StringComparison.Ordinal);
        Assert.Equal(ThemeVariant.HighContrast, contrast);
        Assert.Equal(ThemeVariant.Light, theme.Get().Variant);
    }

    /// <summary>
    /// Every word of the controls has its Japanese translation (design §13.3, "部品の文言の未訳の一覧"; Issue #1795, proposal 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery's assembly, which declares Japanese.
    ///
    /// Steps:
    /// - Read the names that have no Japanese translation.
    ///
    /// Expected:
    /// - None.
    /// </remarks>
    [Fact]
    public void ControlsWords_InJapanese_AreAllTranslated() => Assert.Empty(PrimitiveStrings.UntranslatedFor(Locale.Parse("ja")));

    // The tiles of a group or a control: the compound buttons whose name starts with its name.
    private static List<Element> Tiles(HeadlessApp app, string name) =>
        [.. app.FindByRole(SemanticsRole.Button).Where(b => app.AccessibilityOf(b).Name?.StartsWith(name, StringComparison.Ordinal) == true)];

    // The names of the nodes of the range roles, a progress, a meter, or a slider, in the tree's order; it fails when one has none.
    private static string[] RangeNames(HeadlessApp app)
    {
        var names = new List<string>();
        foreach (SemanticsRole role in new[] { SemanticsRole.ProgressBar, SemanticsRole.Meter, SemanticsRole.Slider })
        {
            foreach (Element element in app.FindByRole(role))
            {
                string? name = app.AccessibilityOf(element).Name;
                Assert.False(string.IsNullOrWhiteSpace(name), $"A {role} has no name: {Describe(app)}");
                names.Add(name!);
            }
        }

        return [.. names];
    }
}
