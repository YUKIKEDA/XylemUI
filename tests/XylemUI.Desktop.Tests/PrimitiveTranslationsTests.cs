using System.Text.Json;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

// This test app declares ja, ps, two regions of Traditional Chinese, Taiwan, and Canadian French, and references no package of translations itself: XylemUI.Desktop brings
// XylemUI.Primitives.Translations (design §4.11, "アプリへの届け方").
// AppStrings is the app's own dictionary (l10n), whose greeting has a placeholder: its string form and its writer form.
[assembly: XylemUI.Messages("XylemUI.Desktop.Tests.AppStrings", Template = "en", Directory = "l10n")]
[assembly: XylemUI.MessageLocales("ja", "ps", "zh-HK", "zh-MO", "zh-TW", "fr-CA")]

namespace XylemUI.Desktop.Tests;

// The primitives' translations as an app gets them (row LC4, design §4.11, "部品の文言"): an app that declares a locale reads its
// translation without a reference of its own, the ARB files that tools/FlutterArbImport wrote from Flutter 3.47.8 with the keys
// written by hand, and the list of the keys that fall to English; a locale the app does not declare stays English. Also an app's
// override of a dictionary in a subtree, of the primitives' and of its own.
public sealed class PrimitiveTranslationsTests
{
    /// <summary>
    /// An app that declares ja shows the keys in Japanese: Flutter's translation for the keys Flutter names, and the translation
    /// written by hand for the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja and references XylemUI.Desktop alone of the packages that hold the translations; a headless
    ///   app in ja.
    ///
    /// Steps:
    /// - Write each step with the strings of the app's root function.
    ///
    /// Expected:
    /// - Flutter's ja (material_ja.arb) for Shift, PageUp, the number pad's 1 and its operator: Shift, PageUp, テンキー 1, テンキー +;
    ///   the hand-written ja for the arrow keys and the application key: 左, 上, アプリケーション; Ctrl as Flutter's ja writes it.
    /// </remarks>
    /// <param name="key">The step's key.</param>
    /// <param name="modifiers">The step's modifiers.</param>
    /// <param name="display">What a menu shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Key.Left, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+左")]
    [InlineData(Key.PageUp, KeyModifiers.None, "PageUp")]
    [InlineData(Key.NumPad1, KeyModifiers.None, "テンキー 1")]
    [InlineData(Key.Add, KeyModifiers.None, "テンキー +")]
    [InlineData(Key.Up, KeyModifiers.None, "上")]
    [InlineData(Key.Apps, KeyModifiers.None, "アプリケーション")]
    public async Task ADeclaredLocale_ShowsItsTranslation(Key key, KeyModifiers modifiers, string display)
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.Ja);

        Assert.Equal(display, new Keystroke(key, modifiers).ToDisplayString(strings));
    }

    /// <summary>
    /// An app that declares ja names a table's row with its cells' names joined by the Japanese written by hand, the ideographic
    /// comma (design §13.1, "Table", Issue #1460).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja with a table of one row and two columns, whose cells the app names
    ///   "Ann" and "42".
    ///
    /// Steps:
    /// - Read the row's name and the strings' TableCellSeparator.
    ///
    /// Expected:
    /// - Ann、42; 、.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ADeclaredLocale_JoinsATableRowsCellsInItsTranslation()
    {
        Element cell = default;
        PrimitiveStrings strings = null!;
        TableColumn<string, int> Named(int key, string name) =>
            new(
                key,
                static () => Box(),
                _ =>
                {
                    Element made = Box().Width(100).Height(20).Accessible(new AccessibilityInfo { Name = name });
                    cell = key == 0 ? made : cell;
                    return made;
                },
                Signal.Create(ColumnWidth.Fixed(100))
            );
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                strings = PrimitiveStrings.Use().Get();
                return Primitive
                    .Table(
                        Signal.Create<IReadOnlyList<string>>(["Ann"]),
                        static s => s,
                        Signal.Create<IReadOnlyList<TableColumn<string, int>>>([Named(0, "Ann"), Named(1, "42")]),
                        new SelectionModel<string>(SelectionMode.Single)
                    )
                    .Width(400)
                    .Height(200);
            },
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja] }
        );
        _ = app.PumpAndSettle();

        NodeHandle row = app.Tree.Nodes.GetRef(cell.Node).Parent;

        Assert.Equal(("Ann、42", "、"), (app.AccessibilityTree().Find(row)!.Name, strings.TableCellSeparator));
    }

    /// <summary>
    /// An app that declares ja reads the rating's strings in the Japanese written by hand (design §13.1, "Rating"; row LC4): the
    /// value, the unset value, and the text of what kind of part it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja.
    ///
    /// Steps:
    /// - Read the rating's value of 3.5 of 5, its unset text, and its role description from the app's strings.
    ///
    /// Expected:
    /// - 評価、3.5 / 5; 評価が設定されていません; 評価スライダー.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ADeclaredLocale_ReadsTheRatingInItsTranslation()
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.Ja);

        Assert.Equal(
            ("評価、3.5 / 5", "評価が設定されていません", "評価スライダー"),
            (strings.RatingValueLabel(3.5, 5), strings.RatingUnsetLabel, strings.RatingRoleDescription)
        );
    }

    /// <summary>
    /// An app that declares ja says how an appointment repeats in the Japanese written by hand (design §13.1, "予定表の繰り返し",
    /// "文").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja.
    ///
    /// Steps:
    /// - Read a rule from the RRULE text and write its sentence with the app's strings.
    ///
    /// Expected:
    /// - The design's sentence: 平日 for the five weekdays, the weekdays joined with 、 and と, the date, the week, or the last day,
    ///   the month for a year, the end after 、, and one sentence for a rule the field cannot show.
    /// </remarks>
    /// <param name="rrule">The rule's text.</param>
    /// <param name="expected">The sentence.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("FREQ=DAILY", "毎日")]
    [InlineData("FREQ=DAILY;INTERVAL=3", "3 日ごと")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", "平日")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", "毎週月曜")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE,FR", "毎週月曜、水曜と金曜")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=10", "2 週ごとの月曜と水曜、10 回")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=15", "毎月 15 日")]
    [InlineData("FREQ=MONTHLY;BYDAY=2MO", "毎月第 2 月曜")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "毎月最後の金曜")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1", "毎月の最後の日")]
    [InlineData("FREQ=YEARLY;BYMONTH=1;BYMONTHDAY=15", "毎年 1月15日")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=29", "毎年 2月29日")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30", "毎年 2月30日")]
    [InlineData("FREQ=YEARLY;BYMONTH=4;BYMONTHDAY=31", "毎年 4月31日")]
    [InlineData("FREQ=YEARLY;BYMONTH=1;BYDAY=2MO", "毎年 1月の第 2 月曜")]
    [InlineData("FREQ=DAILY;UNTIL=20270115", "毎日、2027年1月15日 まで")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=1,15", "この画面では直せない繰り返し")]
    public async Task ADeclaredLocale_SaysARecurrenceInItsTranslation(string rrule, string expected)
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.Ja);

        Assert.Equal(expected, Primitive.RecurrenceText(RecurrenceRule.Parse(rrule), strings, CldrLocales.Ja));
    }

    /// <summary>
    /// An app that declares ja reads the kinds of part of a switch and a split button in the Japanese written by hand (design §13.1,
    /// "種類の名前"; row LC4), as Narrator reads WinUI's, and the description of a split button's part that opens in Flutter's
    /// Japanese (design §13.1, "組み込みの文言").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja.
    ///
    /// Steps:
    /// - Read the switch's and the split button's role descriptions and the description of the part that opens a popup from the
    ///   app's strings.
    ///
    /// Expected:
    /// - トグル スイッチ; 分割ボタン; メニューを表示 (Flutter's material_ja.arb).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ADeclaredLocale_ReadsTheButtonsKindsInItsTranslation()
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.Ja);

        Assert.Equal(
            ("トグル スイッチ", "分割ボタン", "メニューを表示"),
            (strings.SwitchRoleDescription, strings.SplitButtonRoleDescription, strings.ShowMenuTooltip)
        );
    }

    /// <summary>
    /// An app that declares ja reads a stepper's step states in the Japanese written by hand (design §13.1, "入れ物の組", "文言").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja.
    ///
    /// Steps:
    /// - Read the descriptions of a step that is done and of one in error from the app's strings.
    ///
    /// Expected:
    /// - 完了; エラー.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ADeclaredLocale_ReadsTheStepStatesInItsTranslation()
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.Ja);

        Assert.Equal(("完了", "エラー"), (strings.StepCompletedDescription, strings.StepErrorDescription));
    }

    /// <summary>
    /// A back button is named, and its tooltip reads, in the window's language (design §13.1, "ページの積み重ね", "a11y" and "戻るボタン"):
    /// Flutter's Japanese in a window in ja, and Back again when the window's locale becomes English.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app that supports ja and en, with the OS's locales ja, holding a page stack of
    ///   the pages "a" and "b", each a 40 × 20 back button; "b"'s can go back (a button that cannot takes no pointer, so it shows
    ///   no tooltip).
    ///
    /// Steps:
    /// - Read "b"'s button's name; move the pointer onto it, pump 400 ms, read the tooltip's text, move the pointer away and settle.
    ///   Set the OS's locales to en, pump, and do the same again.
    ///
    /// Expected:
    /// - 戻る and 戻る (Flutter's material_ja.arb); Back and Back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackButton_IsNamedAndTippedInTheWindowsLanguage()
    {
        Element button = default;
        string[] pages = ["a", "b"];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Primitive.PageStack(
                            Signal.Create<IReadOnlyList<string>>(pages),
                            static s => s,
                            _ => button = Primitive.BackButton(Box().Width(40).Height(20))
                        )
                    )
                    .AlignItems(AlignItems.Start),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();
        (string? Name, string Tip) Read()
        {
            string? name = app.AccessibilityOf(button).Name;
            (int x, int y) = app.CenterOf(button);
            app.Pointer.Move(x, y);
            app.Pump(TimeSpan.FromMilliseconds(400));
            string tip = TextOf(app, Assert.Single(app.Popups).Node);
            app.Pointer.Move(700, 500);
            _ = app.PumpAndSettle();
            return (name, tip);
        }

        (string? Name, string Tip) japanese = Read();
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("戻る", "戻る"), japanese);
        Assert.Equal(("Back", "Back"), Read());
    }

    /// <summary>
    /// A property grid reads in the window's language (design §13.1, "PropertyGrid"): its search field's name and the text shown
    /// while nothing matches are Flutter's Japanese, and its "Reset to default" button's name and tooltip the Japanese written by hand.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja holding a property grid of one item that can be reset, whose value
    ///   is not the default. The button has no look of its own: the test gives it a size of 20 × 20.
    ///
    /// Steps:
    /// - Read the search field's name and the button's name; move the pointer onto the button, pump 1 s, read the tooltip's text, and
    ///   move the pointer away. Type "zz" in the search field; read the text shown.
    ///
    /// Expected:
    /// - 検索 (Flutter's material_ja.arb) and 既定に戻す; the tooltip 既定に戻す; 一致する検索結果はありません (Flutter's widgets_ja.arb).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PropertyGrid_ReadsInTheWindowsLanguage()
    {
        PropertyItem[] items = [new PropertyItem("Size", "Text", () => Box().Width(40).Height(20).Focusable()) { Reset = () => { } }];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Primitive.PropertyGrid(Signal.Create<IReadOnlyList<PropertyItem>>(items), static p => p.Name).Width(400).Height(300),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();
        Element search = Assert.Single(app.FindByRole(SemanticsRole.SearchBox));
        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button));
        app.Tree.SetStyle(button.Node, app.Tree.Nodes.GetRef(button.Node).Layout.Style with { Width = Length.Px(20), Height = Length.Px(20) });
        _ = app.PumpAndSettle();

        string? searchName = app.AccessibilityOf(search).Name;
        string? buttonName = app.AccessibilityOf(button).Name;
        (int x, int y) = app.CenterOf(button);
        app.Pointer.Move(x, y);
        app.Pump(TimeSpan.FromSeconds(1));
        string tip = TextOf(app, Assert.Single(app.Popups).Node);
        app.Pointer.Move(700, 500);
        _ = app.PumpAndSettle();
        _ = app.Focus(search);
        _ = app.Keyboard.Type("zz");
        _ = app.PumpAndSettle();
        int empty = app.FindAll("一致する検索結果はありません").Count;

        Assert.Equal(("検索", "既定に戻す"), (searchName, buttonName));
        Assert.Equal("既定に戻す", tip);
        Assert.Equal(1, empty);
    }

    /// <summary>
    /// A declared locale with a region finds its bundle by its likely script (design §4.11, "アセンブリをまたぐ辞書"): zh-HK and zh-MO
    /// the zh_Hant bundle, zh-TW its own, fr-CA its own over fr's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares zh-HK, zh-MO, zh-TW, and fr-CA, and no zh, zh-Hant, or fr. zh_Hant has 數字鍵盤 1 for the number
    ///   pad's 1 and no Shift, so its class takes zh's Shift; zh_TW has Shift 鍵; zh has 数字键盘 1. fr_CA has Page préc. and Page suiv.
    ///   for Page Up and Page Down, the OQLF's, written by hand in place of Flutter's (the owner's decision on Issue #1058), and no Shift, so its
    ///   class takes fr's Maj. A headless app in each locale.
    ///
    /// Steps:
    /// - Write each step with the strings of the app's root function.
    ///
    /// Expected:
    /// - zh-HK and zh-MO: 數字鍵盤 1 and Shift+F5, zh_Hant's and not zh_TW's or zh's. zh-TW: 數字鍵盤 1 and Shift 鍵+F5. fr-CA: Page préc.,
    ///   Page suiv., and Maj+F5.
    /// </remarks>
    /// <param name="locale">The name of the app's locale.</param>
    /// <param name="key">The step's key.</param>
    /// <param name="modifiers">The step's modifiers.</param>
    /// <param name="display">What a menu shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("zh-HK", Key.NumPad1, KeyModifiers.None, "數字鍵盤 1")]
    [InlineData("zh-HK", Key.F5, KeyModifiers.Shift, "Shift+F5")]
    [InlineData("zh-MO", Key.NumPad1, KeyModifiers.None, "數字鍵盤 1")]
    [InlineData("zh-MO", Key.F5, KeyModifiers.Shift, "Shift+F5")]
    [InlineData("zh-TW", Key.NumPad1, KeyModifiers.None, "數字鍵盤 1")]
    [InlineData("zh-TW", Key.F5, KeyModifiers.Shift, "Shift 鍵+F5")]
    [InlineData("fr-CA", Key.PageUp, KeyModifiers.None, "Page préc.")]
    [InlineData("fr-CA", Key.PageDown, KeyModifiers.None, "Page suiv.")]
    [InlineData("fr-CA", Key.F5, KeyModifiers.Shift, "Maj+F5")]
    public async Task ADeclaredRegion_FindsTheBundleOfItsScript(string locale, Key key, KeyModifiers modifiers, string display)
    {
        LocaleData data = locale switch
        {
            "zh-HK" => CldrLocales.ZhHantHK,
            "zh-MO" => CldrLocales.ZhHantMO,
            "zh-TW" => CldrLocales.ZhHant.WithLocale(Locale.Parse("zh-TW")),
            _ => CldrLocales.FrCA,
        };

        PrimitiveStrings strings = await StringsOf(data);

        Assert.Equal(display, new Keystroke(key, modifiers).ToDisplayString(strings));
    }

    /// <summary>
    /// A locale the app does not declare has no translation registered, though the package holds one: the keys stay English.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which does not declare de; primitives_de.arb has Flutter's Strg for Ctrl. A headless app in de.
    ///
    /// Steps:
    /// - Write ctrl-delete with the strings of the app's root function.
    ///
    /// Expected:
    /// - Ctrl+Del, the English; de lists no untranslated key, as a locale that no bundle fits.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ALocaleNotDeclared_StaysEnglish()
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.De);

        Assert.Equal("Ctrl+Del", Keystroke.Parse("ctrl-delete").ToDisplayString(strings));
        Assert.Empty(PrimitiveStrings.UntranslatedFor(Locale.Parse("de")));
    }

    /// <summary>
    /// Japanese translates every message of the primitives (design §4.11, "Flutter に対応する文が無いメッセージ"): the keys of their own
    /// are written by hand in primitives_ja.arb, so a key a pull request adds without its Japanese fails here. The files list no
    /// untranslated keys, which the generator finds as those a file does not have (§4.11, "未翻訳の一覧を求める").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja.
    ///
    /// Steps:
    /// - Read the untranslated keys of ja and of ja-JP.
    ///
    /// Expected:
    /// - None for either.
    /// </remarks>
    [Fact]
    public void Japanese_TranslatesEveryMessage()
    {
        Assert.Empty(PrimitiveStrings.UntranslatedFor(Locale.Parse("ja")));
        Assert.Empty(PrimitiveStrings.UntranslatedFor(Locale.Parse("ja-JP")));
    }

    /// <summary>
    /// Flutter's Pashto copies the English for text it has not translated: those keys are listed as untranslated, with the keys
    /// Flutter has no text for; the title bar's close button, the split button's "Show menu", and the back button's name, which
    /// Flutter's Pashto translates, are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ps; Flutter 3.47.8's material_ps.arb has the English for the other keys the template
    ///   takes from it, no text for selectYearSemanticsLabel, and Pashto for closeButtonLabel, the four words of the dialogs (OK,
    ///   Cancel, Dialog, Alert), the about dialog's title and its two words of the licenses, the calendar's previousMonthTooltip and
    ///   nextMonthTooltip, showMenuTooltip, drawerLabel, backButtonTooltip, and the flip view's previousPageTooltip and
    ///   nextPageTooltip; its currentDateLabel is "Date of today", not the
    ///   template's "Today", its datePickerHelpText "SELECT DATE", not "Select date", and its timePickerDialHelpText "SELECT TIME",
    ///   not "Select time", so each is taken as a text of its own.
    ///
    /// Steps:
    /// - Read the untranslated keys of ps.
    ///
    /// Expected:
    /// - Every key of the template, primitives_en.arb, in its order, but the keys it translates, each of which is a key of
    ///   the template (Flutter's Pashto has the English for the segmented field's hour and minute, the date fields' errors of a
    ///   format and of a range, and the "More" button's moreButtonTooltip too). The keys are compared, not counted, so that two
    ///   pull requests that add keys do not change the same number.
    /// </remarks>
    [Fact]
    public void Pashto_ListsTheCopiesOfTheEnglishAsUntranslated()
    {
        string template = Path.Combine(RepositoryRoot(), "src", "XylemUI.Primitives", "l10n", "primitives_en.arb");
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(template));
        string[] translated =
        [
            "closeButtonLabel",
            "okButtonLabel",
            "cancelButtonLabel",
            "dialogLabel",
            "alertDialogLabel",
            "aboutListTileTitle",
            "viewLicensesButtonLabel",
            "licensesPageTitle",
            "previousMonthTooltip",
            "nextMonthTooltip",
            "currentDateLabel",
            "datePickerHelpText",
            "timePickerDialHelpText",
            "showMenuTooltip",
            "backButtonTooltip",
            "drawerLabel",
            "searchFieldLabel",
            "previousPageTooltip",
            "nextPageTooltip",
        ];
        string[] all = [.. file.RootElement.EnumerateObject().Select(static p => p.Name).Where(static name => !name.StartsWith('@'))];
        string[] expected = [.. all.Where(name => !translated.Contains(name))];

        IReadOnlyList<string> keys = PrimitiveStrings.UntranslatedFor(Locale.Parse("ps"));

        Assert.All(translated, name => Assert.Contains(name, all));
        Assert.Equal(expected, keys);
    }

    /// <summary>
    /// An app overrides one message of the primitives in a subtree (design §4.11, "差し替え"): its class derives from the declared
    /// locale's class, so the other messages stay in that locale; where its function returns null, the registered translation is
    /// shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja whose root reads the strings, and has two subtrees that provide a
    ///   function to PrimitiveStrings.Override: one that makes an object of a class that derives from PrimitiveStringsJa and
    ///   overrides the left arrow key's name with ←, and one that returns null.
    ///
    /// Steps:
    /// - Write ctrl-left and up with the strings of the root and of each subtree.
    ///
    /// Expected:
    /// - The first subtree: Ctrl+←, and 上 for up. The root: Ctrl+左. The second subtree: the root's object itself.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Override_ChangesOneMessageInASubtree_AndNullKeepsTheTranslation()
    {
        PrimitiveStrings root = null!;
        PrimitiveStrings overridden = null!;
        PrimitiveStrings declined = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    root = PrimitiveStrings.Use().Get();
                    return Column(
                        PrimitiveStrings.Override.Provide(
                            static tables => new LeftArrow(tables),
                            () =>
                            {
                                overridden = PrimitiveStrings.Use().Get();
                                return Box();
                            }
                        ),
                        PrimitiveStrings.Override.Provide(
                            static _ => null,
                            () =>
                            {
                                declined = PrimitiveStrings.Use().Get();
                                return Box();
                            }
                        )
                    );
                },
                new HeadlessOptions { SupportedLocales = [CldrLocales.Ja] }
            )
        ) { }

        Assert.Equal("Ctrl+←", Keystroke.Parse("ctrl-left").ToDisplayString(overridden));
        Assert.Equal("上", new Keystroke(Key.Up, KeyModifiers.None).ToDisplayString(overridden));
        Assert.Equal("Ctrl+左", Keystroke.Parse("ctrl-left").ToDisplayString(root));
        Assert.Same(root, declined);
    }

    /// <summary>
    /// An app overrides a message with a placeholder of its own dictionary in a subtree, in both forms (design §4.11, "差し替え"): the
    /// text a string builds and the text a writer writes show the override; where the function returns null, both show the
    /// registered translation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app's AppStrings, whose ja greeting is こんにちは、{name} さん; a headless app in ja whose root has a text of the
    ///   greeting of Ann in the string form, and two subtrees that provide a function to AppStrings.Override, each with a text in the
    ///   string form and one in the writer form: one makes an object of a class that derives from AppStringsJa and overrides both forms
    ///   with やあ、{name}, and one returns null.
    ///
    /// Steps:
    /// - Read the five texts.
    ///
    /// Expected:
    /// - The root: こんにちは、Ann さん. The first subtree: やあ、Ann in both forms. The second: こんにちは、Ann さん in both forms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Override_OfAMessageWithAPlaceholder_ChangesBothForms()
    {
        var texts = new Element[5];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                texts[0] = Greeting(written: false);
                return Column(
                    texts[0],
                    AppStrings.Override.Provide(
                        static tables => new Hey(tables),
                        () => Column(texts[1] = Greeting(written: false), texts[2] = Greeting(written: true))
                    ),
                    AppStrings.Override.Provide(
                        static _ => null,
                        () => Column(texts[3] = Greeting(written: false), texts[4] = Greeting(written: true))
                    )
                );
            },
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja] }
        );
        _ = app.PumpAndSettle();

        string[] shown = [.. texts.Select(text => app.Tree.Nodes.GetRef(text.Node).Text!.Text.ToString())];

        Assert.Equal(["こんにちは、Ann さん", "やあ、Ann", "やあ、Ann", "こんにちは、Ann さん", "こんにちは、Ann さん"], shown);
    }

    // A text of the greeting of Ann, with the strings of the subtree it is made in: the string form, or the writer form.
    private static Element Greeting(bool written)
    {
        IReadOnlySignal<AppStrings> strings = AppStrings.Use();
        return written
            ? Elements.Text((ref NodeTextWriter text) => strings.Get().Greeting(ref text, "Ann"))
            : Elements.Text((ref NodeTextWriter text) => text.Write(strings.Get().Greeting("Ann").AsSpan()));
    }

    private sealed class Hey(LocaleData tables) : AppStringsJa(tables)
    {
        public override string Greeting(string name) => "やあ、" + name;

        public override void Greeting(ref NodeTextWriter writer, string name) => writer.Write($"やあ、{name}");
    }

    private sealed class LeftArrow(LocaleData tables) : PrimitiveStringsJa(tables)
    {
        public override string KeyboardKeyArrowLeft => "←";
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("The tests run outside the repository.");
    }

    private static async Task<PrimitiveStrings> StringsOf(LocaleData locale)
    {
        PrimitiveStrings strings = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    strings = PrimitiveStrings.Use().Get();
                    return Box();
                },
                new HeadlessOptions { SupportedLocales = [locale] }
            )
        ) { }

        return strings;
    }

    // The text of the leaves under a node, in order, with a space between them; empty leaves left out.
    private static string TextOf(HeadlessApp app, NodeHandle node)
    {
        var parts = new List<string>();
        void Walk(NodeHandle at)
        {
            if (app.Tree.Nodes.GetRef(at).Text?.Text.ToString() is { Length: > 0 } text)
            {
                parts.Add(text);
            }

            for (NodeHandle child = app.Tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                Walk(child);
            }
        }

        Walk(node);
        return string.Join(" ", parts);
    }
}
