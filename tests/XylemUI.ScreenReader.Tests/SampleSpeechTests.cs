namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// The Narrator checklists of the samples (docs/conventions.md, the PRs that added each sample), read with NVDA: each test runs one
/// sample, walks it with the keys a person uses, and checks the words NVDA speaks after each key. The words are NVDA's (its own
/// role and state words) and the framework's around the sample's names; Narrator's wording is the UIA tests' (UiaTests,
/// NarratorSampleTests). Each test runs twice, in Japanese and in English (Issue #1470): the sample's locale and NVDA's language are
/// the case's, and the expected words are given in both.
/// </summary>
[Collection(NvdaGroup.Name)]
public sealed class SampleSpeechTests
{
    // CLDR's wide month names of en, for EnglishDate and EnglishMonth.
    private static readonly string[] Months =
    [
        "January",
        "February",
        "March",
        "April",
        "May",
        "June",
        "July",
        "August",
        "September",
        "October",
        "November",
        "December",
    ];

    // The blocks of samples/Documents, in order, for Documents_ShortDocument_ReadsEachBlock.
    private static readonly string[] ShortDocumentBlocks = ["Notes", "Before the quote.", "Quoted words.", "After the quote."];

    /// <summary>
    /// Row B1's buttons (PR #1100's checklist) are read with their roles and states, and the split buttons open and close.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Buttons.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab through the parts; in the multi-select segmented button, Right twice; Shift+Tab to the single-select one and Right.
    /// - Shift+Tab to Bold: Alt+Down, Escape, read its toggle part (NVDA+Shift+Down), Space, read it again.
    /// - Shift+Tab to Save: Alt+Down, Escape.
    ///
    /// Expected:
    /// - Wrap is a toggle button that is off, Pin (a toggle button of an icon alone) one that is off, Wi-Fi one that is on; More and Erase are buttons, Help a link, Sort a collapsed button
    ///   with a menu.
    /// - Save is a collapsed button with a menu, Bold a toggle button that is off, collapsed, with a menu; Alt+Down moves into
    ///   their menu (Save as, Strong) and Escape comes back collapsed; Bold's toggle part is off, and on after Space.
    /// - Day, Week, Month are radio buttons with Week checked, and Right moves the check to Month; Left, Center, Right are toggle
    ///   buttons in a tool bar, Right pressed.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Buttons_WalkedWithTheKeys_ReadsTheRolesAndStates(string locale)
    {
        var keys = new KeySteps(locale);
        int wrap = keys.Add("tab");
        int pin = keys.Add("tab");
        int wifi = keys.Add("tab");
        int more = keys.Add("tab");
        int erase = keys.Add("tab");
        int help = keys.Add("tab");
        int sort = keys.Add("tab");
        int save = keys.Add("tab");
        int bold = keys.Add("tab");
        int week = keys.Add("tab");
        int left = keys.Add("tab");
        int center = keys.Add("right");
        int right = keys.Add("right");
        _ = keys.Add("shift+tab");
        int month = keys.Add("right");
        _ = keys.Add("shift+tab");
        _ = keys.AddUntilSaid("alt+down", ("Strong ボタン", "Strong button"));
        _ = keys.AddUntilSaid(
            "escape",
            ("Bold トグルボタン 押されていません 折りたたみ メニューを表示", "Bold toggle button not pressed collapsed Show menu")
        );
        _ = keys.Add("wait:400");
        int boldOff = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.Add("space");
        _ = keys.Add("wait:400");
        int boldOn = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.Add("shift+tab");
        _ = keys.AddUntilSaid("alt+down", ("Save as ボタン", "Save as button"));
        _ = keys.AddUntilSaid("escape", ("Save ボタン 折りたたみ メニューを表示", "Save button collapsed Show menu"));

        SpeechLog log = NvdaRun.Run("Buttons", locale, keys);

        log.AssertSaid(0, "Buttons ウィンドウ", "Buttons window");
        log.AssertSaid(wrap, "Wrap トグルボタン 押されていません", "Wrap toggle button not pressed");
        log.AssertSaid(pin, "Pin トグルボタン 押されていません", "Pin toggle button not pressed");
        log.AssertSaid(wifi, "Wi-Fi トグルボタン 押されています", "Wi-Fi toggle button pressed");
        log.AssertSaid(more, "More ボタン", "More button");
        log.AssertSaid(erase, "Erase ボタン", "Erase button");
        log.AssertSaid(help, "Help リンク", "Help link");
        log.AssertSaid(sort, "Sort ボタン 折りたたみ メニューを表示", "Sort button collapsed Show menu");
        log.AssertSaid(save, "Save ボタン 折りたたみ メニューを表示", "Save button collapsed Show menu");
        log.AssertSaid(bold, "Bold トグルボタン 押されていません 折りたたみ メニューを表示", "Bold toggle button not pressed collapsed Show menu");
        log.AssertSaid(week, "Week ラジオボタン チェック 2の3", "Week radio button checked 2 of 3");
        log.AssertSaid(left, "ツールバー", "tool bar");
        log.AssertSaid(left, "Left トグルボタン 押されていません", "Left toggle button not pressed");
        log.AssertSaid(center, "Center トグルボタン 押されていません", "Center toggle button not pressed");
        log.AssertSaid(right, "Right トグルボタン 押されています", "Right toggle button pressed");
        log.AssertSaid(month, "Month ラジオボタン チェック 3の3", "Month radio button checked 3 of 3");
        log.AssertSaid(boldOff, "Bold トグルボタン 押されていません", "Bold toggle button not pressed");
        log.AssertSaid(boldOn, "Bold トグルボタン 押されています", "Bold toggle button pressed");
    }

    /// <summary>
    /// Row B2a's selection parts (PR #1152's checklist, with PR #1232's corrections) are read with their roles, states, and values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Selection.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Wrap lines and press Space; Tab to Select all and press Space three times; Tab to the radios and press Down twice.
    /// - Tab to Volume: Right, Page Up, Home, End. Tab to each thumb of Price; on the first, End.
    /// - Tab to Rating and press Right; Tab to Color and press Right; Tab to Angle and press Right.
    /// - Tab to Fruit and press Down; Tab to Drink and press Down.
    /// - Tab to Font: Alt+Down opens its list, Down moves to the next family, and Escape closes it.
    ///
    /// Expected:
    /// - Wrap lines is a check box, not checked and then checked; Select all starts partly checked and goes round not checked,
    ///   checked, partly checked.
    /// - Medium is the checked radio button; Down checks Small and then Medium again, skipping the disabled Large.
    /// - Volume is a slider at 40 and reads 41, 51, 0, and 100; Price's thumbs are sliders at 20 and 80, and the first stops at 80.
    /// - Rating is a slider read as "評価、3 / 5" in ja ("Rating, 3 of 5" in en) and then 4; Color is a group with #0078D4 checked,
    ///   and Right checks #FFB900; Angle is a slider at 25, then 26.
    /// - Fruit is a combo box with the value Apple, then Banana; Drink, with nothing chosen, reads its placeholder, then Tea
    ///   (Issue #1660).
    /// - Font is a combo box at Consolas, collapsed; its list reads Symbol as 3 of 3, without its sample, "AaBbzZ".
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Selection_WalkedWithTheKeys_ReadsTheRolesStatesAndValues(string locale)
    {
        var keys = new KeySteps(locale);
        int wrap = keys.Add("tab");
        _ = keys.AddUntilSaid("space", ("チェック", "checked"));
        int all = keys.Add("tab");
        _ = keys.AddUntilSaid("space", ("チェックなし", "not checked"));
        _ = keys.AddUntilSaid("space", ("チェック", "checked"));
        _ = keys.AddUntilSaid("space", ("一部チェック", "half checked"));
        int medium = keys.Add("tab");
        int small = keys.Add("down");
        int mediumAgain = keys.Add("down");
        int volume = keys.Add("tab");
        _ = keys.AddUntilSaid("right", ("41", "41"));
        _ = keys.AddUntilSaid("pageup", ("51", "51"));
        _ = keys.AddUntilSaid("home", ("0", "0"));
        _ = keys.AddUntilSaid("end", ("100", "100"));
        int priceStart = keys.Add("tab");
        _ = keys.AddUntilSaid("end", ("80", "80"));
        int priceEnd = keys.Add("tab");
        int rating = keys.Add("tab");
        _ = keys.AddUntilSaid("right", ("評価、4 / 5", "Rating, 4 of 5"));
        int color = keys.Add("tab");
        int colorRight = keys.Add("right");
        int angle = keys.Add("tab");
        _ = keys.AddUntilSaid("right", ("26", "26"));
        int fruit = keys.Add("tab");
        _ = keys.AddUntilSaid("down", ("Banana", "Banana"));
        int drink = keys.Add("tab");
        _ = keys.AddUntilSaid("down", ("Tea", "Tea"));
        int font = keys.Add("tab");
        _ = keys.AddUntilSaid("alt+down", ("Consolas 2の3", "Consolas 2 of 3"));
        int symbol = keys.Add("down");
        _ = keys.AddUntilSaid("escape", ("Font コンボボックス Consolas 折りたたみ", "Font combo box Consolas collapsed"));

        SpeechLog log = NvdaRun.Run("Selection", locale, keys);

        log.AssertSaid(wrap, "Wrap lines チェックボックス チェックなし", "Wrap lines check box not checked");
        log.AssertSaid(all, "Select all チェックボックス 一部チェック", "Select all check box half checked");
        log.AssertSaid(medium, "Medium ラジオボタン チェック 2の3", "Medium radio button checked 2 of 3");
        log.AssertSaid(small, "Small ラジオボタン チェック 1の3", "Small radio button checked 1 of 3");
        log.AssertSaid(mediumAgain, "Medium ラジオボタン チェック 2の3", "Medium radio button checked 2 of 3");
        log.AssertSaid(volume, "Volume スライダー 40", "Volume slider 40");
        log.AssertSaid(priceStart, "Price スライダー 20", "Price slider 20");
        log.AssertSaid(priceEnd, "Price スライダー 80", "Price slider 80");
        log.AssertSaid(rating, "Rating スライダー 評価、3 / 5", "Rating slider Rating, 3 of 5");
        log.AssertSaid(color, "Color グループ", "Color grouping");
        log.AssertSaid(color, "#0078D4 ラジオボタン チェック 3の5", "#0078D4 radio button checked 3 of 5");
        log.AssertSaid(colorRight, "#FFB900 ラジオボタン チェック 4の5", "#FFB900 radio button checked 4 of 5");
        log.AssertSaid(angle, "Angle スライダー 25", "Angle slider 25");
        log.AssertSaid(fruit, "Fruit コンボボックス Apple 折りたたみ", "Fruit combo box Apple collapsed");
        log.AssertSaid(drink, "Drink コンボボックス Choose a drink 折りたたみ", "Drink combo box Choose a drink collapsed");
        log.AssertSaid(font, "Font コンボボックス Consolas 折りたたみ", "Font combo box Consolas collapsed");
        log.AssertSaid(symbol, "Symbol 選択なし 3の3", "Symbol not selected 3 of 3");
        log.AssertNotSaid(symbol, "AaBbzZ");
    }

    /// <summary>
    /// Row B2b's Fluent transfer (design §13.1, "選ぶ組の残り", "Transfer") is read by the names of its parts: the "all" check box,
    /// the rows of the list, and the button that moves the checked items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Selection: after the parts of row B2a, the selects Fruit and Drink, and the font picker, a transfer of Apple, Banana, Cherry
    ///   (disabled), Date, and Elderberry with the search, the titles Available and Chosen, and Date chosen; then the tree select
    ///   Folders.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab twelve times, past the parts of row B2a, the two selects, and the font picker, to the left list's "all" check box; Tab past the search
    ///   field to the left list; Space; Tab to the button that moves right.
    ///
    /// Expected:
    /// - The check box is read as "Select all", not checked; the list's row as "Apple", not selected, 1 of 4 (Date is in the right
    ///   list); the button as "Move selected right" (in Japanese "すべて選択", "選択なし 1の4", and "選んだ項目を右へ移す").
    /// </remarks>
    /// <param name="locale">The locale's name.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Selection_Transfer_ReadsTheNamesOfItsParts(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab", 12);
        int all = keys.Add("tab");
        _ = keys.Add("tab");
        int apple = keys.Add("tab");
        _ = keys.Add("space");
        int right = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Selection", locale, keys.Text);

        log.AssertSaid(all, "すべて選択 チェックボックス チェックなし", "Select all check box not checked");
        log.AssertSaid(apple, "Apple 選択なし 1の4", "Apple not selected 1 of 4");
        log.AssertSaid(right, "選んだ項目を右へ移す ボタン", "Move selected right button");
    }

    /// <summary>
    /// Row B2b's tree select of many (PR #1643, design §13.1, "Fluent のツリーから選ぶ Select") is a combo box that opens a tree,
    /// whose rows hold check boxes read with their states, and whose checks a person changes, and takes the tags off, from the keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Selection, whose last part is the tree select "Folders" with 2026 checked and the folder Archive that cannot be
    ///   chosen.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Shift+Tab from the start, which enters the last part; Alt+Down; read the row's check box (NVDA+Shift+Down) and come back
    ///   (NVDA+Shift+Up); Space and read the check box again; Space and read it again; Escape.
    ///
    /// Expected:
    /// - Folders is a collapsed combo box whose value is its tag, 2026 (Issue #1660: a named select gives what it shows as its value);
    ///   Alt+Down moves into the tree to Documents at level 1, 1 of 3, collapsed.
    /// - Documents' check box is half checked (2026 below it is checked); Space checks it, and the next Space clears it, which takes
    ///   the tags off the box.
    /// - Escape comes back to Folders, collapsed, with no value: no tag is left and the box has no placeholder.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Selection_TreeSelect_ReadsTheTreeAndItsChecks(string locale)
    {
        var keys = new KeySteps(locale);
        int folders = keys.Add("shift+tab");
        _ = keys.AddUntilSaid("alt+down", ("ツリービュー", "tree view"), ("レベル1 Documents 折りたたみ 1の3", "level 1 Documents collapsed 1 of 3"));
        int mixed = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.Add("space");
        _ = keys.Add("wait:400");
        int on = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.Add("space");
        _ = keys.Add("wait:400");
        int off = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.AddUntilSaid("escape", ("Folders コンボボックス 折りたたみ", "Folders combo box collapsed"));

        SpeechLog log = NvdaRun.Run("Selection", locale, keys);

        log.AssertSaid(folders, "Folders コンボボックス 2026 折りたたみ", "Folders combo box 2026 collapsed");
        log.AssertSaid(mixed, "Documents チェックボックス 一部チェック", "Documents check box half checked");
        log.AssertSaid(on, "Documents チェックボックス チェック", "Documents check box checked");
        log.AssertSaid(off, "Documents チェックボックス チェックなし", "Documents check box not checked");
    }

    /// <summary>
    /// Row B6's progress, meter, info bars, and toasts (the checklists of PRs #1320, #1391, and #1418) are read with their values and
    /// announced when they open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to +10%, and read the object before it (NVDA+Shift+Left); Tab to Error and press Enter, and read the progress again.
    /// - Tab to -10 GB and read the object before it.
    /// - Tab to Show info and press Enter; Tab to Show error and press Enter; Tab into the info bars to their buttons.
    /// - Tab to Toast, Error toast, and Toast with action, pressing Enter on each; F6 into the toast with the action, then Tab.
    ///
    /// Expected:
    /// - The progress is "Copying files" at 30%, and its error state is read after Error; the meter is "Disk use" at 40.
    /// - Each info bar and toast is announced with its title and message when it opens, and with its action if it has one ("Open
    ///   folder", "Undo"); the name of its close button is not spoken on its own then (Issue #1935). The info bar is a status bar with
    ///   the buttons "Open folder" and Close (閉じる in ja). F6 into the toast with the action lands on its Close, and the next Tab on
    ///   "Undo": the Fluent toast puts the close button at the end of its title, before the action, as Fluent v9's ToastTitle does
    ///   (the owner's decision of B1 of PR #1509).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Status_WalkedWithTheKeys_ReadsTheValuesAndAnnouncesTheBars(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab");
        int progress = keys.Add("nvda+shift+left");
        _ = keys.Add("nvda+shift+right");
        int error = keys.Add("tab", 4);
        _ = keys.Add("enter");
        _ = keys.Add("wait:400");
        _ = keys.Add("shift+tab", 4);
        int progressError = keys.Add("nvda+shift+left");
        _ = keys.Add("nvda+shift+right");
        _ = keys.Add("tab", 5);
        int meter = keys.Add("nvda+shift+left");
        _ = keys.Add("nvda+shift+right");
        int showInfo = keys.Add("tab", 2);
        int info = keys.Add("enter");
        int infoEnd = keys.Add("wait:2500");
        _ = keys.Add("tab");
        int offline = keys.Add("enter");
        int offlineEnd = keys.Add("wait:2500");
        int openFolder = keys.Add("tab");
        int infoClose = keys.Add("tab");
        int offlineClose = keys.Add("tab");
        _ = keys.Add("tab");
        int copied = keys.Add("enter");
        _ = keys.Add("wait:2500");
        _ = keys.Add("tab");
        int notSent = keys.Add("enter");
        _ = keys.Add("wait:2500");
        _ = keys.Add("tab");
        int deleted = keys.Add("enter");

        // One toast shows at a time, and one without an action stays for the OS's message duration (5 s by default): Deleted waits
        // behind Copied and Not sent, and shows about 5 s after its Enter; 9 s leaves 4 s. The misses of 6 s and 9 s on the CI
        // runner were Not sent's timer firing early, which the toast did not set again (PR #1472).
        int deletedEnd = keys.Add("wait:9000");
        _ = keys.AddUntilSaid(
            "f6",
            ("Deleted 3 files were deleted. ステータスバー", "Deleted 3 files were deleted. status bar"),
            ("閉じる ボタン", "Close button")
        );
        int undo = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Status", locale, keys);

        log.AssertSaid(progress, "Copying files プログレスバー 30%", "Copying files progress bar 30%");
        log.AssertSaid(error, "Error ボタン", "Error button");
        log.AssertSaid(progressError, "エラー Copying files プログレスバー 30%", "Error Copying files progress bar 30%");
        log.AssertSaid(meter, "Disk use プログレスバー 40%", "Disk use progress bar 40%");
        log.AssertSaid(showInfo, "Show info ボタン", "Show info button");
        log.AssertSaid(info, infoEnd, "Saved All files are on the disk.");
        log.AssertSaid(info, infoEnd, "Open folder");
        log.AssertNotSaidAlone(info, infoEnd, "閉じる", "Close");
        log.AssertSaid(offline, offlineEnd, "Offline Check the cable.");
        log.AssertNotSaidAlone(offline, offlineEnd, "閉じる", "Close");
        log.AssertSaid(openFolder, "Saved All files are on the disk. ステータスバー", "Saved All files are on the disk. status bar");
        log.AssertSaid(openFolder, "Open folder ボタン", "Open folder button");
        log.AssertSaid(infoClose, "閉じる ボタン", "Close button");
        log.AssertSaid(offlineClose, "Offline Check the cable.");
        log.AssertSaid(offlineClose, "閉じる ボタン", "Close button");
        log.AssertSaid(copied, notSent - 1, "Copied The link is on the clipboard.");
        log.AssertSaid(notSent, deleted - 1, "Not sent The server did not answer.");
        log.AssertSaid(deleted, deletedEnd, "Deleted 3 files were deleted.");
        log.AssertSaid(deleted, deletedEnd, "Undo");
        log.AssertNotSaidAlone(copied, deletedEnd, "閉じる", "Close");
        log.AssertSaid(undo, "Undo ボタン", "Undo button");
    }

    /// <summary>
    /// Row B6's progress with no value is read with the word for it before its name and with no percentage (design §13.1,
    /// "進み具合", question 12; WinUI's ProgressBarAutomationPeer puts the word there).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Indeterminate and press Enter; Shift+Tab to +10%, and read the object before it (NVDA+Shift+Left).
    ///
    /// Expected:
    /// - "不定 Copying files" in ja and "Busy Copying files" in en, as a progress bar, with no percentage. NVDA's speech is written
    ///   to the test's output.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Status_IndeterminateProgress_IsReadAsBusyWithNoPercentage(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab", 2);
        _ = keys.Add("enter");
        _ = keys.Add("wait:400");
        _ = keys.Add("shift+tab");
        int progress = keys.Add("nvda+shift+left");

        SpeechLog log = NvdaRun.Run("Status", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        log.AssertSaid(progress, "不定 Copying files プログレスバー", "Busy Copying files progress bar");
        if (log[progress].Any(static said => said.Contains('%', StringComparison.Ordinal)))
        {
            log.Fail("The progress with no value is read with a percentage.");
        }
    }

    /// <summary>
    /// Row B6's progress dialog (the check of PR #1492) is read with its title, its message, and Cancel when it opens, and with the
    /// percentage the work reported; Cancel stops the work, and the dialog closes at once. The work does not end by itself, so a slow
    /// run cannot find the dialog closed before it presses Cancel (Issue #2340).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status with --hold-copy, whose "Progress dialog" runs a work that reports 10% and then stays until it is cancelled.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to "Progress dialog" and press Enter; read the object before the focus (NVDA+Shift+Left), and come back
    ///   (NVDA+Shift+Right).
    /// - Press Enter on Cancel, and wait.
    ///
    /// Expected:
    /// - The opener is a button; the dialog is read as "Copying files", the word dialog (ダイアログ in ja), and "10 files to the
    ///   backup folder.", with the focus on Cancel (キャンセル in ja).
    /// - The object before Cancel is a progress bar at 10%.
    /// - After Cancel, the focus is back on "Progress dialog" within 1 s: the work stopped, and the dialog closed when it did.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Status_ProgressDialog_ReadsTheTitleMessageAndPercent_AndClosesOnCancel(string locale)
    {
        var keys = new KeySteps(locale);
        int opener = keys.Add("tab", 13);
        _ = keys.AddUntilSaid(
            "enter",
            ("Copying files ダイアログ 10 files to the backup folder.", "Copying files dialog 10 files to the backup folder."),
            ("キャンセル ボタン", "Cancel button")
        );
        int bar = keys.Add("nvda+shift+left");
        _ = keys.Add("nvda+shift+right");
        _ = keys.AddUntilSaid("enter", ("Progress dialog ボタン", "Progress dialog button"));

        SpeechLog log = NvdaRun.Run("Status", locale, keys, ["--hold-copy"]);

        log.AssertSaid(opener, "Progress dialog ボタン", "Progress dialog button");

        // The bar has no name.
        log.AssertSaid(bar, "プログレスバー 10%", "progress bar 10%");
    }

    /// <summary>
    /// Row CT1b's chat sample (design §13.1, "チャットの見本と吹き出し", "読み上げ") reads a sent message's answer: "Writing a response" once
    /// when it starts, and the whole answer once when it ends, named by who said it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Chat, whose last stops of Tab are the message field, Attach, and Send, with no focus at the start; its first answer
    ///   is "Here is a short plan." to "Would you like me to write the days out?", whose first word comes after 600 ms and the others
    ///   40 ms apart (about 2.5 seconds in all).
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Shift+Tab three times, to the message field (from no focus, Shift+Tab starts at the last stop); type h and i; press Enter;
    ///   wait 2.5 seconds, then 5 seconds.
    ///
    /// Expected:
    /// - The field is read with its placeholder "Message".
    /// - After Enter, NVDA speaks "Writing a response" once, and later one utterance that holds "Assistant said:" and the answer's
    ///   last sentence. NVDA's speech is written to the test's output.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Chat_SentMessage_ReadsTheStartAndTheWholeAnswer(string locale)
    {
        var keys = new KeySteps();
        int field = keys.Add("shift+tab", 3);
        _ = keys.Add("h");
        _ = keys.Add("i");
        int send = keys.Add("enter");
        _ = keys.Add("wait:2500");
        int end = keys.Add("wait:5000");

        SpeechLog log = NvdaRun.Run("Chat", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        if (!log[field].Any(utterance => utterance.Contains("Message", StringComparison.Ordinal)))
        {
            log.Fail("Shift+Tab three times did not read the message field \"Message\".");
        }

        int writing = 0;
        int answer = 0;
        for (int step = send; step <= end; step++)
        {
            writing += log[step].Count(utterance => utterance.Contains("Writing a response", StringComparison.Ordinal));
            answer += log[step]
                .Count(utterance =>
                    utterance.Contains("Assistant said:", StringComparison.Ordinal)
                    && utterance.Contains("Would you like me to write the days out?", StringComparison.Ordinal)
                );
        }

        if (writing != 1 || answer != 1)
        {
            log.Fail($"After Enter, NVDA spoke \"Writing a response\" {writing} times and the whole answer {answer} times, not once each.");
        }
    }

    /// <summary>
    /// Row B6's teaching tip (PR #1484) is announced once, with its title, when its button opens it: the teaching tip is a polite
    /// live region and the nodes in it are not (design §13.1, "TeachingTip"; PR #1303's question 15).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status, whose last button "Show tip", after "Progress dialog", opens and closes a teaching tip whose content is the
    ///   title "Try saving" and the text "Your work stays on the disk.".
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab 14 times to Show tip, press Enter, and wait 2.5 seconds. The 14 are the nine buttons of the progress, the meter, and the
    ///   info bars, the three toast buttons, Progress dialog (PR #1492 put it before Show tip), and Show tip; the closed info bars
    ///   hold no stop.
    ///
    /// Expected:
    /// - "Show tip" is read as a button; after Enter, NVDA speaks one utterance that holds "Try saving". NVDA's speech is written to
    ///   the test's output.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TeachingTip_OpenedByItsButton_IsAnnouncedOnce(string locale)
    {
        var keys = new KeySteps();
        int showTip = keys.Add("tab", 14);
        int open = keys.Add("enter");
        int openEnd = keys.Add("wait:2500");

        SpeechLog log = NvdaRun.Run("Status", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        log.AssertSaid(showTip, "Show tip ボタン", "Show tip button");
        int said = 0;
        for (int step = open; step <= openEnd; step++)
        {
            said += log[step].Count(utterance => utterance.Contains("Try saving", StringComparison.Ordinal));
        }

        if (said != 1)
        {
            log.Fail($"After Enter on Show tip, NVDA spoke {said} utterances that hold \"Try saving\", not one.");
        }
    }

    /// <summary>
    /// Row B6's empty state (PR #1525's question 5) is read as a group of its title and its description when the focus enters its
    /// action, as libadwaita's AdwStatusPage is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status, whose empty state "No results", described as "Try a shorter search.", with the action "Clear search", is
    ///   beside the column of the other parts, after them in the tree.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab 15 times, to Clear search: the 14 of the teaching tip's test, then the empty state's action.
    ///
    /// Expected:
    /// - NVDA reads "No results", the word group (グループ in ja, grouping in en), and "Try a shorter search.", then "Clear search"
    ///   as a button; it does not read the icon.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void EmptyState_FocusOnItsAction_ReadsTheGroupsTitleAndDescription(string locale)
    {
        var keys = new KeySteps();
        int action = keys.Add("tab", 15);

        SpeechLog log = NvdaRun.Run("Status", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        log.AssertSaid(action, "No results グループ Try a shorter search.", "No results grouping Try a shorter search.");
        log.AssertSaid(action, "Clear search ボタン", "Clear search button");
    }

    /// <summary>
    /// Messages the screen does not show (row AX5, design §4.4.1, "命令で読ませる口") are read: one said twice in the same words, and
    /// two at once in the order they were announced, with an important one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status, whose button "Copy link" after "Show files" announces "Link copied", and whose "Save all" announces "Notes
    ///   saved", "Pictures saved", and, as important, "The disk is almost full" after a wait of 100 ms.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab 17 times to Copy link; press Space and wait a second, twice; Tab to Save all, press Space, and wait 2.5 seconds; wait 5
    ///   seconds more, in which the messages leave the tree.
    ///
    /// Expected:
    /// - "Link copied" is read once after each Space.
    /// - "Notes saved" is read once and "Pictures saved" once after it, and "The disk is almost full" once.
    /// - Nothing is read while the messages leave.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Announcements_AreReadInOrder_AndAgainInTheSameWords(string locale)
    {
        var keys = new KeySteps();
        int copy = keys.Add("tab", 17);
        int first = keys.Add("space");
        int firstEnd = keys.Add("wait:1000");
        int second = keys.Add("space");
        int secondEnd = keys.Add("wait:1000");
        int save = keys.Add("tab");
        int saved = keys.Add("space");
        int savedEnd = keys.Add("wait:2500");
        int gone = keys.Add("wait:5000");

        SpeechLog log = NvdaRun.Run("Status", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        string[] Said(int from, int to) =>
            [.. Enumerable.Range(from, to - from + 1).SelectMany(step => log[step]).Where(static said => said.Length > 0)];

        log.AssertSaid(copy, "Copy link ボタン", "Copy link button");
        log.AssertSaid(save, "Save all ボタン", "Save all button");
        Assert.Equal(["Link copied"], Said(first, firstEnd));
        Assert.Equal(["Link copied"], Said(second, secondEnd));
        string[] all = Said(saved, savedEnd);
        Assert.Equal(["Notes saved", "Pictures saved"], all.Where(static said => said != "The disk is almost full"));
        Assert.Equal(3, all.Length);
        Assert.Empty(Said(gone, gone));
    }

    /// <summary>
    /// A toast shown while a modal dialog is open is announced behind it, and not again when the dialog closes, which brings back
    /// the toast's buttons (design §4.4.1, "Behind a modal popup"; Issue #1747).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status, whose button "Show files" after "Clear search" opens the dialog "Files"; the dialog's button "Move files"
    ///   shows the toast "Moved" with the action "Undo" and leaves the dialog open.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab 16 times to Show files and press Enter; press Enter on Move files and wait 2.5 seconds; press Esc and wait 2.5 seconds.
    ///
    /// Expected:
    /// - The dialog is read as "Files"; the toast's title and message are read before Esc, and "Undo" is not.
    /// - After Esc the focus is back on Show files, the title and message are not read again, and "Undo" is: AccessKit's adapter
    ///   raises a change of the live region for each of its nodes that comes back. The close button, whose live setting is Off, is not
    ///   read (Issue #1935).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Toast_BehindAModalDialog_IsReadOnce_AndItsActionWhenTheDialogCloses(string locale)
    {
        var keys = new KeySteps(locale);
        int opener = keys.Add("tab", 16);
        _ = keys.AddUntilSaid("enter", ("Files ダイアログ", "Files dialog"));
        int moved = keys.Add("enter");
        int movedEnd = keys.Add("wait:2500");
        int close = keys.Add("escape");
        int closeEnd = keys.Add("wait:2500");

        SpeechLog log = NvdaRun.Run("Status", locale, keys);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        log.AssertSaid(opener, "Show files ボタン", "Show files button");
        log.AssertSaid(moved, movedEnd, "Moved 3 files were moved.");
        log.AssertNotSaid(moved, "Undo");
        log.AssertNotSaid(movedEnd, "Undo");
        log.AssertSaid(close, closeEnd, "Show files ボタン", "Show files button");
        log.AssertNotSaid(close, "3 files were moved.");
        log.AssertNotSaid(closeEnd, "3 files were moved.");
        log.AssertSaid(close, closeEnd, "Undo");
        log.AssertNotSaidAlone(close, closeEnd, "閉じる", "Close");
    }

    /// <summary>
    /// Row B3's containers (PR #1398's checklist) are read with their roles, states, positions, and values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Containers.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the tabs and press Right; Tab to the document tabs and press Delete; Tab to the stepper and press Left and Right
    ///   twice; Tab to the splitter and press Left.
    /// - Tab to the expander and press Space; Tab to General and Privacy, Space on Privacy; Tab into the group box; Shift+Tab out of
    ///   it and press Alt+D.
    ///
    /// Expected:
    /// - The tabs are tabs in a tab control that is not read as required (必須, required), "Home" selected 1 of 3 and then "Files"
    ///   2 of 3; the document tabs start at "Readme" 1 of 3, and Delete closes it to "Notes" 1 of 2.
    /// - The stepper's steps are tabs: "Profile" selected 2 of 4, "Account" done (完了, Completed) 1 of 4, "Review" with an error 3
    ///   of 4.
    /// - The splitter is "Right", a separator, with its value, which Left raises.
    /// - The expander is a collapsed button "Advanced options" that Space expands; "General" is an expanded button, "Privacy" a
    ///   collapsed one that Space expands; the group box is the group "Display" around the check box "Wrap lines", which Alt+D
    ///   focuses.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Containers_WalkedWithTheKeys_ReadsTheRolesStatesAndPositions(string locale)
    {
        var keys = new KeySteps(locale);
        int home = keys.Add("tab");
        int files = keys.Add("right");
        int readme = keys.Add("tab");
        _ = keys.AddUntilSaid("delete", ("Notes タブ 選択 1の2", "Notes tab selected 1 of 2"));
        int profile = keys.Add("tab");
        int account = keys.Add("left");
        _ = keys.Add("right");
        int review = keys.Add("right");
        int splitter = keys.Add("tab");
        int splitterLeft = keys.Add("left");
        int splitterEnd = keys.Add("wait:1000");
        int expander = keys.Add("tab");
        _ = keys.AddUntilSaid("space", ("展開", "expanded"));
        int general = keys.Add("tab");
        int privacy = keys.Add("tab");
        _ = keys.AddUntilSaid("space", ("展開", "expanded"));
        _ = keys.Add("wait:400");
        _ = keys.Add("tab");
        int group = keys.Add("tab");
        _ = keys.Add("shift+tab");
        int accessKey = keys.Add("alt+d");

        SpeechLog log = NvdaRun.Run("Containers", locale, keys);

        log.AssertSaid(home, "タブコントロール", "tab control");
        log.AssertNotSaid(home, log.InLocale("必須", "required"));
        log.AssertSaid(home, "Home タブ 選択 1の3", "Home tab selected 1 of 3");
        log.AssertSaid(files, "Files タブ 選択 2の3", "Files tab selected 2 of 3");
        log.AssertSaid(readme, "Readme タブ 選択 1の3", "Readme tab selected 1 of 3");
        log.AssertSaid(profile, "Profile タブ 選択 2の4", "Profile tab selected 2 of 4");
        log.AssertSaid(account, "Account タブ 完了 1の4", "Account tab Completed 1 of 4");
        log.AssertSaid(review, "Review タブ エラー 3の4", "Review tab Error 3 of 4");

        // The value is the pane's size in pixels, which the window's size and the scale set (356 on the CI runner): its start alone.
        string splitterStart = log.InLocale("Right 区切り ", "Right separator ");
        Assert.True(log[splitter].Any(said => said.StartsWith(splitterStart, StringComparison.Ordinal)), $"No splitter Right.\n{log}");
        Assert.NotEmpty(log[splitterLeft].Concat(log[splitterEnd]));
        log.AssertSaid(expander, "Advanced options ボタン 折りたたみ", "Advanced options button collapsed");
        log.AssertSaid(general, "General ボタン 展開", "General button expanded");
        log.AssertSaid(privacy, "Privacy ボタン 折りたたみ", "Privacy button collapsed");
        log.AssertSaid(group, "Display グループ", "Display grouping");
        log.AssertSaid(group, "Wrap lines チェックボックス チェック", "Wrap lines check box checked");
        log.AssertSaid(accessKey, "Display グループ", "Display grouping");
        log.AssertSaid(accessKey, "Wrap lines チェックボックス チェック", "Wrap lines check box checked");
    }

    /// <summary>
    /// Row NS1's page stack and back button (PR #1432's checklist) are read as the pages go forward and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/PageStack, on its first page.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the page's button and read the three objects before it (the page's title, the page count, the back button); Tab to
    ///   Next and press Enter.
    /// - Shift+Tab to the back button and press Enter.
    ///
    /// Expected:
    /// - On the first page the back button (戻る, Back) is read as unavailable; Next pushes page 2, whose first button is read.
    /// - On page 2 the back button is read as a button and is available; going back reads the "Next" button of page 1.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void PageStack_GoingForwardAndBack_ReadsTheBackButtonAndTheFocus(string locale)
    {
        var keys = new KeySteps(locale);
        int first = keys.Add("tab");
        int disabled = keys.Add("nvda+shift+left", 3);
        _ = keys.Add("nvda+shift+right", 3);
        int next = keys.Add("tab");
        _ = keys.AddUntilSaid("enter", ("Button of page 2 ボタン", "Button of page 2 button"));
        _ = keys.Add("wait:1500");
        int back = keys.Add("shift+tab");
        _ = keys.AddUntilSaid("enter", ("Next ボタン", "Next button"));

        SpeechLog log = NvdaRun.Run("PageStack", locale, keys);

        log.AssertSaid(first, "Button of page 1 ボタン", "Button of page 1 button");
        log.AssertSaid(disabled, "戻る ボタン 使用不能", "Back button unavailable");
        log.AssertSaid(next, "Next ボタン", "Next button");
        log.AssertSaid(back, "戻る ボタン", "Back button");
    }

    /// <summary>
    /// Row B8's command bar (PR #1404's checklist) is a tool bar whose items, toggles, and "more" menu are read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Commands, 640 wide, with Share and Delete in the menu.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab into the bar; Right through its items and once past the last; Left; then Enter on the "more" button, and Down through
    ///   the menu.
    ///
    /// Expected:
    /// - The bar is a tool bar; Cut, Copy, Paste are buttons, the separator is skipped, Bold a pressed toggle button, Italic one not
    ///   pressed, and "more" (その他, More) a collapsed button; Right past it comes back to Cut.
    /// - The menu holds the menu items Share and Delete, the check item "Word wrap" not checked, and Settings.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Commands_WalkedWithTheKeys_ReadsTheToolBarAndItsMenu(string locale)
    {
        var keys = new KeySteps(locale);
        int cut = keys.Add("tab");
        int copy = keys.Add("right");
        int paste = keys.Add("right");
        int bold = keys.Add("right");
        int italic = keys.Add("right");
        int more = keys.Add("right");
        int wrapped = keys.Add("right");
        _ = keys.Add("left");
        _ = keys.AddUntilSaid("enter", ("Share 1の4", "Share 1 of 4"));
        int delete = keys.Add("down");
        int wordWrap = keys.Add("down");
        int settings = keys.Add("down");
        _ = keys.AddUntilSaid("escape", ("その他 ボタン 折りたたみ", "More button collapsed"));

        SpeechLog log = NvdaRun.Run("Commands", locale, keys);

        log.AssertSaid(cut, "ツールバー", "tool bar");
        log.AssertSaid(cut, "Cut ボタン", "Cut button");
        log.AssertSaid(copy, "Copy ボタン", "Copy button");
        log.AssertSaid(paste, "Paste ボタン", "Paste button");
        log.AssertSaid(bold, "Bold トグルボタン 押されています", "Bold toggle button pressed");
        log.AssertSaid(italic, "Italic トグルボタン 押されていません", "Italic toggle button not pressed");
        log.AssertSaid(more, "その他 ボタン 折りたたみ", "More button collapsed");
        log.AssertSaid(wrapped, "Cut ボタン", "Cut button");
        log.AssertSaid(delete, "Delete 2の4", "Delete 2 of 4");
        log.AssertSaid(wordWrap, "Word wrap チェックボックス チェックなし 3の4", "Word wrap check box not checked 3 of 4");
        log.AssertSaid(settings, "Settings 4の4", "Settings 4 of 4");
    }

    /// <summary>
    /// The Fluent menu bar made from data (Issue #1324) is a menu bar whose items are read by their titles as drawn, the underscore
    /// of an access key left out, and with their open state, and whose menus hold their entries, a check entry with its state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Commands, 640 wide, whose menu bar holds "File" (New, Open, a separator, Connected, Recent) and "表示" (折り返し not
    ///   checked, 太字 checked).
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - F10; read the parent (NVDA+Shift+Up); Down, which opens "File"; Down; Escape; Right; Down, which opens "表示"; Down; Escape
    ///   twice.
    ///
    /// Expected:
    /// - F10 reads "File" collapsed; its parent is the menu bar. The open "File" reads New, then Open, each with its place among the 4
    ///   items (the separator does not count); Escape back on the bar reads "File" collapsed; Right reads "表示(V)" collapsed; its menu
    ///   reads 折り返し(W) as a check box not checked, 1 of 2, then 太字(B) as one checked, 2 of 2. A Japanese title keeps the "(V)" it
    ///   draws, as Win32's menus read it; an item that opens a menu is collapsed while its menu is closed, as WinUI's MenuBarItem, which
    ///   offers ExpandCollapse, and as every popup's anchor (design §4.4.1, "Expandable anchors").
    ///
    /// NVDA says nothing of a menu bar the focus enters, in any app: NVDAObject.event_focusEntered cancels the speech and returns
    /// for the roles menu bar, popup menu and menu item (nvaccess/nvda@41a081d3, release-2026.3.2,
    /// source/NVDAObjects/__init__.py lines 1358–1361), and the UIA objects do not override it. So the bar's role is read as the
    /// item's parent, as NVDA reads any object it is asked for.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Commands_FluentMenuBar_ReadsItsItemsAndEntries(string locale)
    {
        var keys = new KeySteps(locale);
        int chosen = keys.Add("f10");
        int bar = keys.Add("nvda+shift+up");
        _ = keys.AddUntilSaid("down", ("New 1の4", "New 1 of 4"));
        int open = keys.Add("down");
        _ = keys.AddUntilSaid("escape", ("File 折りたたみ", "File collapsed"));
        int view = keys.Add("right");
        _ = keys.AddUntilSaid("down", ("折り返し(W) チェックボックス チェックなし 1の2", "折り返し(W) check box not checked 1 of 2"));
        int bold = keys.Add("down");
        _ = keys.Add("escape");
        _ = keys.Add("escape");

        SpeechLog log = NvdaRun.Run("Commands", locale, keys);

        log.AssertSaid(chosen, "File 折りたたみ", "File collapsed");
        log.AssertSaid(bar, "メニューバー", "menu bar");
        log.AssertSaid(open, "Open 2の4", "Open 2 of 4");
        log.AssertSaid(view, "表示(V) 折りたたみ", "表示(V) collapsed");
        log.AssertSaid(bold, "太字(B) チェックボックス チェック 2の2", "太字(B) check box checked 2 of 2");
    }

    /// <summary>
    /// Row B8's command palette (PR #1582) is read by its name and its selected row as it opens, and by the row, with its keys, at each
    /// move of the selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Commands, whose nine commands the palette lists by their names, without the bar's own actions, which it hides: copy is
    ///   the first, cut the second, and "toggle word wrap", the last, has the key Alt+Z.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab into the bar; Ctrl+Shift+P; Down; Ctrl+End; Escape.
    ///
    /// Expected:
    /// - The focus is in the field, whose active descendant is the selected row, so that NVDA reads that row (design §13.1, question
    ///   13-8): the dialog by the text the empty field shows, and the first row, as the palette opens; the second after Down; the last
    ///   with its key after Ctrl+End; each with its place among the nine (Issue #1611). After Escape the focus is back on Cut.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void CommandPalette_OpenedAndWalked_ReadsItsNameAndTheRows(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab");
        _ = keys.AddUntilSaid(
            "ctrl+shift+p",
            ("コマンドを入力 ダイアログ", "Type a command dialog"),
            ("commands: copy 1の9", "commands: copy 1 of 9")
        );
        int second = keys.Add("down");
        int last = keys.Add("ctrl+end");
        _ = keys.AddUntilSaid("escape", ("Cut ボタン", "Cut button"));

        SpeechLog log = NvdaRun.Run("Commands", locale, keys);

        log.AssertSaid(second, "commands: cut 2の9", "commands: cut 2 of 9");
        log.AssertSaid(last, "commands: toggle word wrap Alt+Z 9の9", "commands: toggle word wrap Alt+Z 9 of 9");
    }

    /// <summary>
    /// Row B10's column view (PR #1407's checklist) is a tree view whose items hold the items of the column they open, each read with
    /// its level and its place among its siblings, and whose roots come before its horizontal scroll bar (design §13.1,
    /// "列をまたぐ a11y の入れ子"; Issue #1445).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Columns, on the path Documents / Work / Reports / 2026.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab into the column view; read the parents up to the tree view (NVDA+Shift+Up), its first child (NVDA+Shift+Down), and the
    ///   objects after it to the end (NVDA+Shift+Right).
    ///
    /// Expected:
    /// - The focus is the expanded item 2026 at level 4, 2 of 2, in a tree view.
    /// - Its parents are Reports (level 3, 1 of 3), Work (level 2, 1 of 3), and Documents (level 1, 1 of 3), each expanded and read
    ///   with its new level first, then the tree view.
    /// - The tree view's children are Documents, Music and Pictures (not selected, collapsed, 2 and 3 of 3), then the horizontal
    ///   scroll bar (水平, Horizontal), which is the last.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Columns_WalkedWithObjectNavigation_ReadsTheNestedItemsThenTheScrollBar(string locale)
    {
        var keys = new KeySteps();
        int focus = keys.Add("tab");
        int reports = keys.Add("nvda+shift+up");
        int work = keys.Add("nvda+shift+up");
        int documents = keys.Add("nvda+shift+up");
        int tree = keys.Add("nvda+shift+up");
        int first = keys.Add("nvda+shift+down");
        int music = keys.Add("nvda+shift+right");
        int pictures = keys.Add("nvda+shift+right");
        int bar = keys.Add("nvda+shift+right");
        int end = keys.Add("nvda+shift+right");

        SpeechLog log = NvdaRun.Run("Columns", locale, keys.Text);

        log.AssertSaid(focus, "ツリービュー", "tree view");
        log.AssertSaid(focus, "レベル4 2026 展開 2の2", "level 4 2026 expanded 2 of 2");
        log.AssertSaid(reports, "レベル3 Reports 展開 1の3", "level 3 Reports expanded 1 of 3");
        log.AssertSaid(work, "レベル2 Work 展開 1の3", "level 2 Work expanded 1 of 3");
        log.AssertSaid(documents, "レベル1 Documents 展開 1の3", "level 1 Documents expanded 1 of 3");
        log.AssertSaid(tree, "ツリービュー", "tree view");
        log.AssertSaid(first, "Documents 展開 1の3 レベル1", "Documents expanded 1 of 3 level 1");
        log.AssertSaid(music, "Music 選択なし 折りたたみ 2の3 レベル1", "Music not selected collapsed 2 of 3 level 1");
        log.AssertSaid(pictures, "Pictures 選択なし 折りたたみ 3の3 レベル1", "Pictures not selected collapsed 3 of 3 level 1");
        string barStart = log.InLocale("水平 スクロールバー", "Horizontal scroll bar");
        Assert.True(log[bar].Any(said => said.StartsWith(barStart, StringComparison.Ordinal)), $"The scroll bar is not read after the roots.\n{log}");
        log.AssertSaid(end, "次のオブジェクトがありません", "No next");
    }

    /// <summary>
    /// Row B2b's Fluent cascader is a combo box named by the path chosen; Down opens its columns, a tree whose items are read with
    /// their level and place, and Esc closes them with the value kept and the focus back on the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Columns, whose cascader after the column view has the value Music / Albums.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab past the column view to the cascader; press Down; press Escape.
    ///
    /// Expected:
    /// - The box: a collapsed combo box named "Music / Albums".
    /// - Down: the item Albums, level 2, 1 of 2, in a tree view.
    /// - Escape: the collapsed combo box "Music / Albums" again.
    ///
    /// Albums is the selected row of its column, since the columns open on the path chosen; NVDA says nothing of the state of a
    /// focused selected tree item and "not selected" for one that is not, as the column view's case reads its path rows, so the
    /// expected words have neither. ColumnsSampleTests checks the state itself.
    /// </remarks>
    /// <param name="locale">The run's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Cascader_OpenedWithTheKeys_ReadsTheBoxAndTheItems(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab");
        int box = keys.Add("tab");
        int open = keys.Add("down");
        _ = keys.AddUntilSaid("escape", ("Music / Albums コンボボックス 折りたたみ", "Music / Albums combo box collapsed"));

        SpeechLog log = NvdaRun.Run("Columns", locale, keys);

        log.AssertSaid(box, "Music / Albums コンボボックス 折りたたみ", "Music / Albums combo box collapsed");
        log.AssertSaid(open, "ツリービュー", "tree view");
        log.AssertSaid(open, "レベル2 Albums 1の2", "level 2 Albums 1 of 2");
    }

    /// <summary>
    /// Row B4's Fluent flip view (13e) is a list whose current page is read with its place, and the keys show the page after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/FlipView: a horizontal and a vertical flip view of the pages Sunrise, Forest, Harbor, Desert, and Glacier.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the horizontal flip view and press Right; Tab to the vertical one and press Down.
    ///
    /// Expected:
    /// - Each is a list; its page Sunrise is read 1 of 5, and the key shows Forest, read 2 of 5.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void FlipView_WalkedWithTheKeys_ReadsThePagesAndTheirPlace(string locale)
    {
        var keys = new KeySteps();
        int across = keys.Add("tab");
        int acrossNext = keys.Add("right");
        int down = keys.Add("tab");
        int downNext = keys.Add("down");

        SpeechLog log = NvdaRun.Run("FlipView", locale, keys.Text);

        foreach (int step in new[] { across, down })
        {
            log.AssertSaid(step, "リスト", "list");
            log.AssertSaid(step, "Sunrise 1の5", "Sunrise 1 of 5");
        }

        log.AssertSaid(acrossNext, "Forest 2の5", "Forest 2 of 5");
        log.AssertSaid(downNext, "Forest 2の5", "Forest 2 of 5");
    }

    /// <summary>
    /// Row B4's Fluent property grid (13f) reads an editor by its item's name and description, and the "Reset to default" button
    /// that shows once the value changes by its own name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/PropertyGrid: the search field above nine items, the first "Title", described "The text in the window's title bar",
    ///   a text field holding "Untitled" with a reset.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the search field and on to Title's editor; type x; Shift+Tab to the reset button that shows.
    ///
    /// Expected:
    /// - The search field is read by "検索" ("Search" in en); Title's editor by "Title" and its description; the button by "既定に戻す"
    ///   ("Reset to default" in en).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void PropertyGrid_WalkedWithTheKeys_ReadsTheNamesAndTheResetButton(string locale)
    {
        var keys = new KeySteps();
        int search = keys.Add("tab");
        int editor = keys.Add("tab");
        _ = keys.Add("x");
        int reset = keys.Add("shift+tab");

        SpeechLog log = NvdaRun.Run("PropertyGrid", locale, keys.Text);

        void Heard(int step, string part) =>
            Assert.True(log[step].Any(said => said.Contains(part, StringComparison.Ordinal)), $"Step {step} does not say \"{part}\".\n{log}");
        Heard(search, log.InLocale("検索", "Search"));
        Heard(editor, "Title");
        Heard(editor, "The text in the window's title bar");
        Heard(reset, log.InLocale("既定に戻す", "Reset to default"));
    }

    /// <summary>
    /// The developer tools' window (row DT4a) reads the app's tree by its rows, and the selected part's line and values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Inspected: a button "Save" with the test ID save, and a text, in an app that enabled the tools.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA. The tools' window is in English in both.
    ///
    /// Steps:
    /// - Tab to the button and press F12; Tab through the window's parts up to the first field of "Style"; Shift+Tab back to the search
    ///   field, and over the frame graph and the bar between the halves to the values; read the first value with NVDA's keys for objects, and the text beside
    ///   it; Tab to the search field, type save, and press Enter; press F12.
    ///
    /// Expected:
    /// - The search field, "Select in app", "Keep popups open", "Show library parts", "Graph over app", the button's row in the tree "Parts", the tab
    ///   "Values", the link to InspectedApp.cs, the state "Normal", the box "All parts of this line", the field "Padding", and the group
    ///   "Values" are read; then the name of the first value, "id", and its text, a number.
    /// - Enter reads the search's result with the row of the part it found.
    /// - F12 gives the focus back to the button.
    /// </remarks>
    /// <param name="locale">The run's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Inspected_ToolWindow_ReadsTheTreeAndTheValues(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab");
        _ = keys.AddUntilSaid("f12", ("XylemUI DevTools ウィンドウ", "XylemUI DevTools window"));
        int search = keys.Add("tab");
        int select = keys.Add("tab");
        int keepOpen = keys.Add("tab");
        int library = keys.Add("tab");
        int overlay = keys.Add("tab");
        int row = keys.Add("tab");
        int details = keys.Add("tab");
        int place = keys.Add("tab");
        int state = keys.Add("tab");
        int line = keys.Add("tab");
        int padding = keys.Add("tab");
        _ = keys.Add("shift+tab", 14);
        int values = keys.Add("shift+tab");
        int name = keys.Add("nvda+shift+down");
        int text = keys.Add("nvda+shift+right");
        _ = keys.Add("tab", 5);
        foreach (char letter in "save")
        {
            _ = keys.Add(letter.ToString());
        }

        int found = keys.Add("enter");
        int foundEnd = keys.Add("wait:2000");
        _ = keys.AddUntilSaid("f12", ("Save ボタン", "Save button"));

        SpeechLog log = NvdaRun.Run("Inspected", locale, keys);

        AssertSaidWith(log, search, "Search", log.InLocale("エディット", "edit"));
        log.AssertSaid(select, "Select in app トグルボタン 押されていません", "Select in app toggle button not pressed");
        log.AssertSaid(keepOpen, "Keep popups open トグルボタン 押されていません", "Keep popups open toggle button not pressed");
        log.AssertSaid(library, "Show library parts トグルボタン 押されていません", "Show library parts toggle button not pressed");
        log.AssertSaid(overlay, "Graph over app トグルボタン 押されていません", "Graph over app toggle button not pressed");
        AssertSaidWith(log, row, "Parts", log.InLocale("ツリービュー", "tree view"));
        AssertSaidWith(log, row, "Save", "save");
        log.AssertSaid(details, "Values タブ 選択 1の3", "Values tab selected 1 of 3");
        AssertSaidWith(log, place, "InspectedApp", log.InLocale("リンク", "link"));
        AssertSaidWith(log, state, "Normal", log.InLocale("タブ", "tab"));
        log.AssertSaid(line, "All parts of this line チェックボックス チェックなし", "All parts of this line check box not checked");
        AssertSaidWith(log, padding, "Padding", log.InLocale("エディット", "edit"));
        AssertSaidWith(log, values, "Values", log.InLocale("グループ", "grouping"));
        AssertSaidWith(log, name, "id", "id");
        if (!log[text].Any(static said => said.Any(char.IsAsciiDigit)))
        {
            log.Fail($"Step {text} does not read the number of the part.");
        }

        log.AssertSaid(found, foundEnd, "1 of 1, Button \"Save\" #save");
    }

    /// <summary>
    /// The frame graph of the developer tools' window (row DT4c) is read as a slider whose value is the selected frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Inspected, in an app that enabled the tools. The app drew its first frames, whose times differ from run to run.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA. The tools' window is in English in both.
    ///
    /// Steps:
    /// - Tab to the button and press F12; press Shift+Tab three times from the search field's place: over the bar above the graph to the
    ///   graph; press End, then Shift+Tab to "Pause".
    ///
    /// Expected:
    /// - "Frames" is read as a slider with "No frame selected".
    /// - End reads the frame's number and its time in ms.
    /// - "Pause" is read as a toggle button that is pressed, as the selection stopped the graph.
    /// </remarks>
    /// <param name="locale">The run's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Inspected_FrameGraph_ReadsTheSelectedFrame(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab");
        _ = keys.AddUntilSaid("f12", ("XylemUI DevTools ウィンドウ", "XylemUI DevTools window"));
        _ = keys.Add("tab");
        _ = keys.Add("shift+tab");
        int graph = keys.Add("shift+tab");
        int selected = keys.Add("end");

        // The frame's number and time differ from run to run: the step cannot wait for the utterance, so a wait gives it time.
        int selectedEnd = keys.Add("wait:1000");
        int pause = keys.Add("shift+tab");
        _ = keys.Add("f12");

        SpeechLog log = NvdaRun.Run("Inspected", locale, keys);

        AssertSaidWith(log, graph, "Frames", log.InLocale("スライダー", "slider"));
        AssertSaidWith(log, graph, "Frames", "No frame selected");
        if (
            !log[selected]
                .Concat(log[selectedEnd])
                .Any(said => said.Contains("Frame ", StringComparison.Ordinal) && said.Contains(" ms", StringComparison.Ordinal))
        )
        {
            log.Fail("After End, NVDA did not say the frame and its time.");
        }

        log.AssertSaid(pause, "Pause トグルボタン 押されています", "Pause toggle button pressed");
    }

    /// <summary>
    /// Row B5's navigation view (PR #1394's checklist) is a navigation group whose items are read with their selection, position,
    /// level, and expand state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Navigation, with Home selected.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the pane's button and into the list; Down to Documents, Music, and Videos; Up to Music and press Enter; Up to Home.
    /// - Tab to the group of Media's items, and on to the footer's list.
    ///
    /// Expected:
    /// - The pane is the group "ナビゲーション メニュー" ("Navigation menu" in en), its button of the same name expanded; Home is a
    ///   list item in a list, 1 of 2 at level 1.
    /// - Documents is not selected and collapsed, 2 of 2; Music and Videos are not selected; Enter selects Music, and Home is then
    ///   read as not selected.
    /// - Tab goes to the selected Music in the group under the heading Media, 1 of 2; Settings is in a list of its own, 1 of 1 at
    ///   level 1.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Navigation_WalkedWithTheKeys_ReadsTheItemsAndTheirSelection(string locale)
    {
        var keys = new KeySteps(locale);
        int button = keys.Add("tab");
        int home = keys.Add("tab");
        int documents = keys.Add("down");
        int music = keys.Add("down");
        int videos = keys.Add("down");
        _ = keys.Add("up");
        int selected = keys.AddUntilSaid("enter", ("選択", "selected"));
        int musicSelected = keys.Add("nvda+tab");
        _ = keys.Add("up");
        int homeAgain = keys.Add("up");
        int groups = keys.Add("tab");
        int settings = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Navigation", locale, keys);

        log.AssertSaid(button, "ナビゲーション メニュー グループ", "Navigation menu grouping");
        log.AssertSaid(button, "ナビゲーション メニュー ボタン 展開", "Navigation menu button expanded");
        log.AssertSaid(home, "リスト", "list");
        log.AssertSaid(home, "レベル1 Home 1の2", "level 1 Home 1 of 2");
        log.AssertSaid(documents, "Documents 選択なし 折りたたみ 2の2 レベル1", "Documents not selected collapsed 2 of 2 level 1");
        log.AssertSaid(music, "Music 選択なし 1の2 レベル1", "Music not selected 1 of 2 level 1");
        log.AssertSaid(videos, "Videos 選択なし 2の2 レベル1", "Videos not selected 2 of 2 level 1");
        log.AssertSaid(musicSelected, "Music リスト項目 フォーカス 選択 1の2 レベル1", "Music list item focused selected 1 of 2 level 1");
        log.AssertSaid(homeAgain, "Home 選択なし 1の2 レベル1", "Home not selected 1 of 2 level 1");
        log.AssertSaid(groups, "Music 1の2 レベル1", "Music 1 of 2 level 1");
        log.AssertSaid(settings, "Settings 選択なし 1の1 レベル1", "Settings not selected 1 of 1 level 1");
    }

    /// <summary>
    /// Row B5's tab overview: the cards are read as a list with the tabs' titles, their selection, and their places, and the search
    /// field and the new-tab button by their names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TabOverview, with Home selected and the overview closed.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the button that shows all tabs and press Enter; Right to Report; Tab to the new-tab button; Shift+Tab back.
    /// - Press Ctrl+F and type a letter that no title holds; press Escape, which clears the field, and Escape again.
    ///
    /// Expected:
    /// - Opening reads a list and its selected card Home, 1 of 3; Report is not selected, 2 of 3; the button is "新しいタブ" ("New
    ///   tab" in en).
    /// - Ctrl+F reads the edit "タブを検索" ("Search tabs"); the letter reads that no tab was found; the second Escape gives the
    ///   focus back to the button that opened the overview.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TabOverview_WalkedWithTheKeys_ReadsTheCardsTheFieldAndTheButton(string locale)
    {
        var keys = new KeySteps(locale);
        int opener = keys.Add("tab");
        _ = keys.AddUntilSaid("enter", ("リスト", "list"), ("Home 1の3", "Home 1 of 3"));
        int report = keys.Add("right");
        int create = keys.Add("tab");
        _ = keys.Add("shift+tab");
        int search = keys.Add("ctrl+f");
        int typed = keys.Add("z");
        int waited = keys.Add("wait:1000");
        _ = keys.Add("escape");
        _ = keys.AddUntilSaid("escape", ("Show all tabs ボタン", "Show all tabs button"));

        SpeechLog log = NvdaRun.Run("TabOverview", locale, keys);

        log.AssertSaid(opener, "Show all tabs ボタン", "Show all tabs button");
        log.AssertSaid(report, "Report 選択なし 2の3", "Report not selected 2 of 3");
        log.AssertSaid(create, "新しいタブ ボタン", "New tab button");
        AssertSaidWith(log, search, log.InLocale("タブを検索", "Search tabs"), log.InLocale("エディット", "edit"));
        string notFound = log.InLocale("タブが見つかりません", "No Tabs Found");
        if (!log[typed].Concat(log[waited]).Any(said => said.Contains(notFound, StringComparison.Ordinal)))
        {
            log.Fail($"After the letter, NVDA did not say \"{notFound}\".");
        }
    }

    /// <summary>
    /// Row B7's openers and the modal dialogs (PR #1440's checklist, items 1 to 7 and 10) are read with their names, descriptions,
    /// and buttons, and Tab stays inside a modal dialog.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Dialogs.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab over the openers to About and Shift+Tab back to Dialog. On each of Dialog, Confirm, Delete file, Message, Prompt,
    ///   Drawer, and About: Enter, Tab through the dialog past its last part, and Escape.
    ///
    /// Expected:
    /// - The openers are buttons; Flyout and Remove are collapsed.
    /// - Each dialog is read with its name, the word dialog (ダイアログ in ja), and its description, and then its focused part; Tab
    ///   goes round its own parts only; Escape gives the focus back to its opener.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Dialogs_OpenedWithTheKeys_ReadsTheDialogsAndKeepsTabInside(string locale)
    {
        bool ja = locale == "ja";

        // NVDA's words and the framework's (the dialogs' Cancel, Close, and View licenses) in the run's locale, around the sample's.
        string button = ja ? "ボタン" : "button";
        string dialog = ja ? "ダイアログ" : "dialog";
        string edit = ja ? "エディット" : "edit";
        string blank = ja ? "ブランク" : "blank";
        string cancel = ja ? "キャンセル" : "Cancel";
        string close = ja ? "閉じる" : "Close";
        string about = ja ? "Dialogs について" : "About Dialogs";
        string licenses = ja ? "ライセンスを表示" : "View licenses";
        (string Dialog, string First, string[] Round, string Opener)[] expected =
        [
            (
                $"Rename the file {dialog} The file report.txt gets the new name.",
                $"Rename {button}",
                [$"Cancel {button}", $"Rename {button}"],
                $"Dialog {button}"
            ),
            (
                $"Save the changes? {dialog} The file report.txt is changed.",
                $"OK {button}",
                [$"{cancel} {button}", $"OK {button}"],
                $"Confirm {button}"
            ),
            (
                $"Delete the file? {dialog} It cannot be undone.",
                $"{cancel} {button}",
                [$"Delete {button}", $"{cancel} {button}"],
                $"Delete file {button}"
            ),
            ($"Saved {dialog} The file report.txt is saved.", $"OK {button}", [$"OK {button}"], $"Message {button}"),
            (
                $"Rename {dialog}",
                $"The new name of report.txt. {edit} {blank}",
                [$"OK {button}", $"{cancel} {button}", $"The new name of report.txt. {edit} {blank}"],
                $"Prompt {button}"
            ),
            ($"Settings {dialog} Settings\nThe settings of the sample.", $"Close {button}", [$"Close {button}"], $"Drawer {button}"),
            ($"{about} {dialog} 1.0 The sample of row B7.", $"{close} {button}", [$"{licenses} {button}", $"{close} {button}"], $"About {button}"),
        ];

        var keys = new KeySteps(locale);
        int dialogOpener = keys.Add("tab");
        int confirmOpener = keys.Add("tab");
        int deleteOpener = keys.Add("tab");
        int messageOpener = keys.Add("tab");
        int promptOpener = keys.Add("tab");
        int drawerOpener = keys.Add("tab");
        int flyoutOpener = keys.Add("tab");
        int removeOpener = keys.Add("tab");
        int aboutOpener = keys.Add("tab");
        int ada = keys.Add("tab");
        _ = keys.Add("shift+tab", 9);

        var opened = new List<int[]>();
        void Open(int parts)
        {
            (string named, string first, _, string opener) = expected[opened.Count];
            _ = keys.AddUntilSaid("enter", (named, named), (first, first));
            int[] tabs = new int[parts + 1];
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i] = keys.Add("tab");
            }

            _ = keys.AddUntilSaid("escape", (opener, opener));
            opened.Add(tabs);
            _ = keys.Add("tab");
        }

        foreach (int parts in (int[])[2, 2, 2, 1, 3, 1])
        {
            Open(parts);
        }

        _ = keys.Add("tab", 2);
        Open(2);

        SpeechLog log = NvdaRun.Run("Dialogs", locale, keys);

        log.AssertSaid(dialogOpener, "Dialog ボタン", "Dialog button");
        log.AssertSaid(confirmOpener, "Confirm ボタン", "Confirm button");
        log.AssertSaid(deleteOpener, "Delete file ボタン", "Delete file button");
        log.AssertSaid(messageOpener, "Message ボタン", "Message button");
        log.AssertSaid(promptOpener, "Prompt ボタン", "Prompt button");
        log.AssertSaid(drawerOpener, "Drawer ボタン", "Drawer button");
        log.AssertSaid(flyoutOpener, "Flyout ボタン 折りたたみ", "Flyout button collapsed");
        log.AssertSaid(removeOpener, "Remove ボタン 折りたたみ", "Remove button collapsed");
        log.AssertSaid(aboutOpener, "About ボタン", "About button");
        log.AssertSaid(ada, "Ada Lovelace ボタン", "Ada Lovelace button");

        for (int i = 0; i < expected.Length; i++)
        {
            int[] tabs = opened[i];
            for (int t = 0; t < tabs.Length; t++)
            {
                string[] round = expected[i].Round;
                if (round.Length == 1)
                {
                    log.AssertNotSaid(tabs[t], expected[i].Opener);
                }
                else
                {
                    log.AssertSaid(tabs[t], round[t % round.Length]);
                }
            }
        }
    }

    /// <summary>
    /// Row B7's flyout, popconfirm, and hover card (PR #1440's checklist, items 8, 9, and 11) open from their anchors with their
    /// content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Dialogs.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Flyout and press Enter, then Escape; Tab to Remove and press Enter, Tab, then Escape.
    /// - Tab to Ada Lovelace and wait; read the objects after it.
    ///
    /// Expected:
    /// - Flyout opens a dialog that reads "Saved to the cloud." with the focus on "Open folder"; Escape gives the collapsed Flyout
    ///   back. Remove opens one that reads "Remove the item?" with the buttons Remove and Cancel; Escape gives Remove back.
    /// - The hover card opens beside the focused button, and reads "Ada Lovelace" and "Mathematician".
    /// - The flyout's and the popconfirm's dialogs are named by their anchors, "Flyout" and "Remove" (PR #1443).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Dialogs_OpeningTheFlyoutsAndTheHoverCard_ReadsTheirContent(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 7);
        _ = keys.AddUntilSaid(
            "enter",
            ("Flyout ダイアログ Saved to the cloud.", "Flyout dialog Saved to the cloud."),
            ("Open folder ボタン", "Open folder button")
        );
        _ = keys.AddUntilSaid("escape", ("Flyout ボタン 折りたたみ", "Flyout button collapsed"));
        _ = keys.Add("tab");
        _ = keys.AddUntilSaid("enter", ("Remove ダイアログ Remove the item?", "Remove dialog Remove the item?"), ("Remove ボタン", "Remove button"));
        int cancel = keys.Add("tab");
        _ = keys.AddUntilSaid("escape", ("Remove ボタン 折りたたみ", "Remove button collapsed"));
        _ = keys.Add("tab", 2);
        int ada = keys.Add("wait:1000");
        int name = keys.Add("nvda+shift+right");
        int title = keys.Add("nvda+shift+right");

        SpeechLog log = NvdaRun.Run("Dialogs", locale, keys);

        log.AssertSaid(cancel, "Cancel ボタン", "Cancel button");
        log.AssertSaid(ada - 1, "Ada Lovelace ボタン", "Ada Lovelace button");
        log.AssertSaid(name, "Ada Lovelace");
        log.AssertSaid(title, "Mathematician");
    }

    /// <summary>
    /// Row B11's people parts (PR #1424's checklist): an avatar is an image named by the name, the presence, and the activity, and
    /// its name follows the presence; an avatar group's "+N" button opens a list of the other people.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/People: the avatar "Mona Kane" available and active, a presence badge of do not disturb, the persona "Kat
    ///   Larrson" away, and a spread avatar group of seven people.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Available; read the object before it (the avatar), then the objects after it past Active (the badge and the
    ///   persona). The window holds them all, side by side; the steps stay in it, since the objects past the window are the
    ///   desktop's.
    /// - Tab to Busy and press Enter; read the two objects before it (Available, then the avatar).
    /// - Tab to the group's "+N" button and press Enter; press Down twice, then Escape.
    ///
    /// Expected:
    /// - The avatar is the image "Mona Kane 連絡可能 アクティブ" ("Mona Kane available active" in en); after Active come the images
    ///   "応答不可" ("do not disturb", the badge) and "Kat Larrson 退席中" ("Kat Larrson away", the persona); after Busy, the avatar
    ///   is read "Mona Kane 取り込み中 アクティブ" ("Mona Kane busy active").
    /// - The "+N" button is "さらに 3 人を表示" ("View 3 more people"), collapsed; Enter opens the dialog "残りの項目" ("Overflow")
    ///   and its list with the focus on the first person, "Kat Larrson", 1 of 3; Down reads "Ada Lovelace", 2 of 3, then "Grace
    ///   Hopper", 3 of 3 (Issue #1462); Escape gives the collapsed button back. No person is read "選択なし" ("not selected"): the
    ///   list selects nothing, so its items have no selected state (design §4.4.1, "The state that can be selected"; Issue #1473,
    ///   where CI's NVDA read each so before).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void People_WalkedWithTheKeys_ReadsTheAvatarsAndTheGroup(string locale)
    {
        var keys = new KeySteps(locale);
        int available = keys.Add("tab");
        int avatar = keys.Add("nvda+shift+left");
        int activeButton = keys.Add("nvda+shift+right", 5);
        int partsEnd = keys.Add("nvda+shift+right", 3);
        int busy = keys.Add("tab");
        _ = keys.Add("enter");
        _ = keys.Add("wait:600");
        _ = keys.Add("nvda+shift+left");
        int busyAvatar = keys.Add("nvda+shift+left");
        int more = keys.Add("tab", 4);
        int list = keys.AddUntilSaid(
            "enter",
            ("残りの項目 ダイアログ", "Overflow dialog"),
            ("リスト", "list"),
            ("Kat Larrson 1の3", "Kat Larrson 1 of 3")
        );
        int second = keys.Add("down");
        int third = keys.Add("down");
        _ = keys.AddUntilSaid("escape", ("さらに 3 人を表示 ボタン 折りたたみ", "View 3 more people button collapsed"));

        SpeechLog log = NvdaRun.Run("People", locale, keys);

        log.AssertSaid(available, "Available ボタン", "Available button");
        log.AssertSaid(avatar, "Mona Kane 連絡可能 アクティブ 画像", "Mona Kane available active graphic");
        log.AssertSaid(activeButton, "Active ボタン", "Active button");
        log.AssertSaid(activeButton + 1, partsEnd, "応答不可 画像", "do not disturb graphic");
        log.AssertSaid(activeButton + 1, partsEnd, "Kat Larrson 退席中 画像", "Kat Larrson away graphic");
        log.AssertSaid(busy, "Busy ボタン", "Busy button");
        log.AssertSaid(busyAvatar, "Mona Kane 取り込み中 アクティブ 画像", "Mona Kane busy active graphic");
        log.AssertSaid(more, "さらに 3 人を表示 ボタン 折りたたみ", "View 3 more people button collapsed");
        log.AssertSaid(second, "Ada Lovelace 2の3", "Ada Lovelace 2 of 3");
        log.AssertSaid(third, "Grace Hopper 3の3", "Grace Hopper 3 of 3");
        string notSelected = log.InLocale("選択なし", "not selected");
        foreach (int step in new[] { list, second, third })
        {
            log.AssertNotSaid(step, notSelected);
        }
    }

    /// <summary>
    /// The width a held key gives a table's column is read as it starts and as it stops, and not in between (row AX5, design §4.4.1,
    /// "命令で読ませる口", the table of the parts' scenes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Table: a Fluent table whose columns are 140 wide, and whose keyboard step is 10.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the header Name; hold Alt+Right for 12 downs, one each 33 ms, and wait 1.5 seconds; press Alt+Right and wait 1.5
    ///   seconds.
    ///
    /// Expected:
    /// - The widths read for the held key are 150 and 260, in that order; for the one press, 270 alone.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Table_WidthOfAHeldKey_IsReadAtItsStartAndItsEnd(string locale)
    {
        var keys = new KeySteps();
        int header = keys.Add("tab");
        int held = keys.Add("hold:12:alt+right");
        int stopped = keys.Add("wait:1500");
        int pressed = keys.Add("alt+right");
        int end = keys.Add("wait:1500");

        SpeechLog log = NvdaRun.Run("Table", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        string Width(int width) => log.InLocale($"列 Name の幅: {width} ピクセル", $"Column Name width: {width} pixels.");
        string[] Widths(int from, int to) =>
            [
                .. Enumerable
                    .Range(from, to - from + 1)
                    .SelectMany(step => log[step])
                    .Where(said => said.Contains(log.InLocale("の幅", "width"), StringComparison.Ordinal)),
            ];

        log.AssertSaid(header, "Name データ項目", "Name data item");
        Assert.Equal([Width(150), Width(260)], Widths(held, stopped));
        Assert.Equal([Width(270)], Widths(pressed, end));
    }

    /// <summary>
    /// Row B4's table, in the Fluent look (13c), reads each row the focus moves to by its cells' text, joined by the locale's
    /// separator (the ideographic comma in ja, ", " in en), the empty cell left out, and no nameless data item for the header row
    /// (design §13.1, "Table", Issue #1460 and the owner's decision on PR #1475): the theme's looks of the rows, the cells, and the
    /// headers keep the names, the roles, and the positions.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Table: a Fluent table of four files with the columns Name, Kind, and Size; the folder Reports has no size.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the header and Tab to the rows; Down three times.
    ///
    /// Expected:
    /// - Tab into the header reads the table and the column header Name as a data item (AccessKit gives UIA's DataItem to the
    ///   role); the rows are read as data items named notes.txt、Text、4 KB, photo.png、Image、2 MB, Reports、Folder, and
    ///   song.mp3、Audio、5 MB ("notes.txt, Text, 4 KB" and so on in en), 1 to 4 of 4. No step reads a data item with no name.
    /// - Tab into the rows reads no list: the box of the rows is a row group, a group with no name, which NVDA does not read (row
    ///   AX9, Issue #2455).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Table_MovingAmongTheRows_ReadsEachRowByItsCells(string locale)
    {
        var keys = new KeySteps();
        int header = keys.Add("tab");
        int notes = keys.Add("tab");
        int photo = keys.Add("down");
        int reports = keys.Add("down");
        int song = keys.Add("down");

        SpeechLog log = NvdaRun.Run("Table", locale, keys.Text);

        log.AssertSaid(header, "テーブル", "table");
        log.AssertSaid(header, "Name データ項目", "Name data item");
        log.AssertSaid(notes, "notes.txt、Text、4 KB データ項目 1の4", "notes.txt, Text, 4 KB data item 1 of 4");
        log.AssertNotSaidAlone(notes, log.InLocale("リスト", "list"));
        log.AssertSaid(photo, "photo.png、Image、2 MB データ項目 2の4", "photo.png, Image, 2 MB data item 2 of 4");
        log.AssertSaid(reports, "Reports、Folder データ項目 3の4", "Reports, Folder data item 3 of 4");
        log.AssertSaid(song, "song.mp3、Audio、5 MB データ項目 4の4", "song.mp3, Audio, 5 MB data item 4 of 4");
        string dataItem = log.InLocale("データ項目", "data item");
        for (int step = 1; step <= song; step++)
        {
            log.AssertNotSaidAlone(step, dataItem);
        }
    }

    /// <summary>
    /// Row AX9's tree table reads its rows as a tree grid's, with no list on the way in (design §13.1, "Table", Issue #2455): the box
    /// of the rows is a row group, which holds the roots' count, so that a root row keeps its place among the roots.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Table with --tree: a Fluent tree table of the folders Documents and Music with the columns Name and Kind, Documents
    ///   open on notes.txt and photo.png.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the header and Tab to the rows; Down twice.
    ///
    /// Expected:
    /// - Tab into the header reads the data grid (AccessKit gives UIA's DataGrid to the tree grid) and the column header Name.
    /// - Tab into the rows reads no list, and reads Documents、Folder as an expanded data item, 1 of 2 at level 1; Down reads
    ///   notes.txt、Text and photo.png、Image, 1 and 2 of 2 at level 2.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TreeTable_EnteringTheRows_ReadsNoListAndEachRowsPlace(string locale)
    {
        var keys = new KeySteps();
        int header = keys.Add("tab");
        int documents = keys.Add("tab");
        int notes = keys.Add("down");
        int photo = keys.Add("down");

        SpeechLog log = NvdaRun.Run("Table", locale, keys.Text, ["--tree"]);

        log.AssertSaid(header, "データグリッド", "data grid");
        log.AssertSaid(header, "Name データ項目", "Name data item");
        log.AssertNotSaidAlone(documents, log.InLocale("リスト", "list"));
        log.AssertSaid(documents, "Documents、Folder データ項目 展開 1の2 レベル1", "Documents, Folder data item expanded 1 of 2 level 1");
        log.AssertSaid(notes, "notes.txt、Text データ項目 1の2 レベル2", "notes.txt, Text data item 1 of 2 level 2");
        log.AssertSaid(photo, "photo.png、Image データ項目 2の2 レベル2", "photo.png, Image data item 2 of 2 level 2");
    }

    /// <summary>
    /// Row AX9's table with no rows reads the box of the rows, which then holds the focus, as a group with no name, not as a list
    /// (design §13.1, "Table", Issue #2455).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Table with --empty: a Fluent table with the column Name and no rows.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the header and Tab to the box of the rows.
    ///
    /// Expected:
    /// - Tab into the header reads the table and the column header Name; Tab into the box reads a grouping, and no list.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Table_WithNoRows_ReadsTheBoxAsAGroup(string locale)
    {
        var keys = new KeySteps();
        int header = keys.Add("tab");
        int box = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Table", locale, keys.Text, ["--empty"]);

        log.AssertSaid(header, "テーブル", "table");
        log.AssertSaid(header, "Name データ項目", "Name data item");
        log.AssertSaid(box, "グループ", "grouping");
        log.AssertNotSaidAlone(box, log.InLocale("リスト", "list"));
    }

    /// <summary>
    /// Row DG1's data grid reads each move of its current cell as the focus moving to the cell (design §13.1, "編集できる表",
    /// "キーボードのフォーカス"): the real focus stays on the row, whose active descendant is the cell, so that a move along the row is
    /// read as a move of the focus and not as a change of the selection alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/DataGrid: the Fluent data grid of four files with the columns Name, Kind, and Size.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the header; Control+Shift+Right, which moves Name, and wait 1.5 seconds; Control+Shift+Left, which takes it back, and wait
    ///   as long; Tab to the rows; Right; End; Down; F2. Without the waits the two moves are one burst, whose last text is read only
    ///   once no change has come for half a second.
    ///
    /// Expected:
    /// - Tab into the rows reads the first row's first cell, notes.txt, as a data item of the data grid, and no list on the way in
    ///   (the box of the rows is a row group, row AX9); Right reads Text, End 4 KB, and Down 2 MB, each as a data item. F2, in a
    ///   column that does not edit, reads that the cell is read-only.
    /// - Each move of Name reads its new place among the three columns.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void DataGrid_MovingTheCurrentCell_ReadsEachCellAsTheFocus(string locale)
    {
        var keys = new KeySteps();
        int header = keys.Add("tab");
        int after = keys.Add("ctrl+shift+right");
        int afterEnd = keys.Add("wait:1500");
        int back = keys.Add("ctrl+shift+left");
        int backEnd = keys.Add("wait:1500");
        int rows = keys.Add("tab");
        int right = keys.Add("right");
        int end = keys.Add("end");
        int down = keys.Add("down");
        int edit = keys.Add("f2");

        SpeechLog log = NvdaRun.Run("DataGrid", locale, keys.Text);

        log.AssertSaid(header, "データグリッド", "data grid");
        log.AssertSaid(after, afterEnd, "Nameを 2 列目に移しました（全 3 列）", "Moved Name to column 2 of 3");
        log.AssertSaid(back, backEnd, "Nameを 1 列目に移しました（全 3 列）", "Moved Name to column 1 of 3");
        log.AssertSaid(rows, "notes.txt データ項目", "notes.txt data item");
        log.AssertNotSaidAlone(rows, log.InLocale("リスト", "list"));
        log.AssertSaid(right, "Text データ項目", "Text data item");
        log.AssertSaid(end, "4 KB データ項目", "4 KB data item");
        log.AssertSaid(down, "2 MB データ項目", "2 MB data item");
        log.AssertSaid(edit, "読み取り専用", "Read-only");
    }

    /// <summary>
    /// Row V2D's data grid keeps its current cell after a scroll across takes the cell's column out of the range of columns it
    /// makes, and the cell stays what the screen reader reads as the focus (design §3.4, "2 軸の仮想化の残り", and Issue #2021).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/DataGrid with "--wide": the Fluent data grid of four files, 420 wide at 24 from the window's corner, with the columns
    ///   Name, Kind, Size, and Note 1 to Note 12, each 140 wide (2,100 in all). It announces "Name column: only the current cell" when
    ///   the grid lets go of every Name cell but the current one, which happens only when the column leaves the range of columns made.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the header and Tab to the rows; turn the sideways wheel 20 notches to the right over the rows (2,000 pixels, past the
    ///   grid's end), and wait; NVDA+Tab; Right.
    ///
    /// Expected:
    /// - Tab into the rows reads notes.txt as a data item; the scroll is followed by the announcement, so Name has left the range (with
    ///   no turn of the wheel, this fails); NVDA+Tab then reads notes.txt as a data item again, the current cell whose column is out of
    ///   view; Right reads Text as a data item.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void DataGrid_CurrentCellScrolledOut_IsStillReadAsTheFocus(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab");
        int rows = keys.Add("tab");
        int wheel = keys.Add("hwheel:200:120:20");
        int wait = keys.Add("wait:400");
        int focus = keys.Add("nvda+tab");
        int right = keys.Add("right");

        SpeechLog log = NvdaRun.Run("DataGrid", locale, keys.Text, ["--wide"]);

        log.AssertSaid(rows, "notes.txt データ項目", "notes.txt data item");
        log.AssertSaid(wheel, wait, "Name column: only the current cell", "Name column: only the current cell");
        log.AssertSaid(focus, "notes.txt データ項目 フォーカス", "notes.txt data item focused");
        log.AssertSaid(right, "Text データ項目", "Text data item");
    }

    /// <summary>
    /// Row DG1c's filter reads its panel and its result (design §13.1, "絞り込みの形"): Alt+Down on a header opens the panel with the
    /// focus in its search field; the list reads the value it comes to and its place, and Space reads the value's new state; OK
    /// tells how many rows show and the focus
    /// comes back to the header, which reads that it is filtered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/DataGrid: the Fluent data grid of four files with the columns Name, Kind, and Size.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Name's header; Alt+Down; Tab to "(Select All)"; Tab to the list; Space; Tab to OK; Enter.
    ///
    /// Expected:
    /// - The search field; "(Select All)" checked; Reports, 1 of 4, the first value, as the values are in Ordinal order (design
    ///   §13.1, "絞り込み", ②), where capitals come first; Space reads Reports as "not selected", what Space did (NVDA says nothing
    ///   for a selected item of a list that selects several); OK; "3 of 4 rows" and Name's header with "Filtered".
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void DataGrid_FilteredByAHeader_ReadsThePanelAndTheRowsLeft(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab");
        int open = keys.Add("alt+down");
        int all = keys.Add("tab");
        int list = keys.Add("tab");
        int off = keys.Add("space");
        int ok = keys.Add("tab");
        int apply = keys.Add("enter");

        SpeechLog log = NvdaRun.Run("DataGrid", locale, keys.Text);

        AssertSaidWith(log, open, log.InLocale("検索", "Search"), log.InLocale("エディット", "edit"));
        AssertSaidWith(log, all, log.InLocale("(すべて選択)", "(Select All)"), log.InLocale("チェックボックス チェック", "check box checked"));
        log.AssertSaid(list, "Reports 1の4", "Reports 1 of 4");
        log.AssertSaid(off, "選択なし", "not selected");
        AssertSaidWith(log, ok, "OK", log.InLocale("ボタン", "button"));
        log.AssertSaid(apply, "4 行中 3 行", "3 of 4 rows");
        AssertSaidWith(log, apply, "Name", log.InLocale("絞り込み中", "Filtered"));
    }

    /// <summary>
    /// Row SC2's schedule reads an appointment's title, times, category, and repetition, and the slot's time and date (design §13.1,
    /// "予定表", "キーと a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule: the week of Sunday 2000-01-02 with Review, 9:00 to 10:00 of the category Work, that repeats, and Dentist,
    ///   14:00 to 15:00 of the category Home, on Monday; the slot at 6:00 of Sunday.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab past the bar's three buttons and its choice of the view to the appointments; Down; Tab to the slot; Down.
    ///
    /// Expected:
    /// - Review with its times, its date, its category, and that it repeats; Dentist with its times, its date, and its category;
    ///   6:00 and 6:30 of Sunday the 2nd as data items.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Schedule_WalkedWithTheKeys_ReadsTheAppointmentsAndTheSlot(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab", 4);
        int review = keys.Add("tab");
        int dentist = keys.Add("down");
        int slot = keys.Add("tab");
        int next = keys.Add("down");

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys.Text);

        log.AssertSaid(
            review,
            "Review、9時00分～10時00分、2000年1月3日月曜日、Work、繰り返し 1の2",
            "Review, 9:00\u2009–\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats 1 of 2"
        );
        log.AssertSaid(
            dentist,
            "Dentist、14時00分～15時00分、2000年1月3日月曜日、Home 2の2",
            "Dentist, 2:00\u2009–\u20093:00\u202fPM, Monday, January 3, 2000, Home 2 of 2"
        );
        log.AssertSaid(slot, "6:00、2000年1月2日日曜日 データ項目", "6:00\u202fAM, Sunday, January 2, 2000 data item");
        log.AssertSaid(next, "6:30、2000年1月2日日曜日 データ項目", "6:30\u202fAM, Sunday, January 2, 2000 data item");
    }

    /// <summary>
    /// Row SC3's month reads an appointment as the days' grid does, with its place in its day, and the day the keys are on with how
    /// many appointments it has (design §13.1, "予定表", "キーと a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule, whose Monday 2000-01-03 has Review and Dentist and whose Tuesday has Lunch, 12:00 to 13:00, and Design,
    ///   12:30 to 14:00 of the category Work; the week is chosen in the bar. Review repeats every Monday from 1999-12-27.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the choice of the view and Right to the month; Tab to the appointments, the first of which is the Review of
    ///   December 27; Right; Down; Right; Tab to the day; Down; Page Down.
    ///
    /// Expected:
    /// - Review with its date, the first of two; Dentist; Design, the nearest to its time of Tuesday. January 1, a week later, and February 8, each
    ///   with no appointments, as data items.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void ScheduleMonth_WalkedWithTheKeys_ReadsTheAppointmentsAndTheDays(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab", 4);
        _ = keys.Add("right");
        _ = keys.Add("wait:400");
        _ = keys.Add("tab");
        int review = keys.Add("right");
        int dentist = keys.Add("down");
        int design = keys.Add("right");
        int day = keys.Add("tab");
        int week = keys.Add("down");
        int month = keys.Add("pagedown");

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys.Text);

        log.AssertSaid(
            review,
            "Review、9時00分～10時00分、2000年1月3日月曜日、Work、繰り返し 1の2",
            "Review, 9:00\u2009–\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats 1 of 2"
        );
        log.AssertSaid(
            dentist,
            "Dentist、14時00分～15時00分、2000年1月3日月曜日、Home 2の2",
            "Dentist, 2:00\u2009–\u20093:00\u202fPM, Monday, January 3, 2000, Home 2 of 2"
        );
        log.AssertSaid(
            design,
            "Design、12時30分～14時00分、2000年1月4日火曜日、Work 2の2",
            "Design, 12:30\u2009–\u20092:00\u202fPM, Tuesday, January 4, 2000, Work 2 of 2"
        );
        log.AssertSaid(day, "2000年1月1日土曜日、予定なし データ項目", "Saturday, January 1, 2000, No appointments data item");
        log.AssertSaid(week, "2000年1月8日土曜日、予定なし データ項目", "Saturday, January 8, 2000, No appointments data item");
        log.AssertSaid(month, "2000年2月8日火曜日、予定なし データ項目", "Tuesday, February 8, 2000, No appointments data item");
    }

    /// <summary>
    /// Row SC8's timeline reads a row's name, how many appointments it has, and its columns as the focus comes to it, and not again
    /// as the focus moves in it; and the head of the names, which shows no text, and the width a key gives it (row SC13; design
    /// §13.1, "予定表のタイムライン", "キーと a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule: Design, on Tuesday, and Club, on Thursday, of no room; Review and Dentist, on Monday, of Room 1, which has 8
    ///   seats; Lunch of Room 2, which has 20. The timeline of the week is chosen in the bar, and shows Monday from 6:00 on.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the choice of the view and Right to the timeline; Tab to the head of the names; Alt+Right, and wait 1.5 seconds; Tab to
    ///   the appointments; Right; Down; Tab to the slot.
    ///
    /// Expected:
    /// - The head as "Name", and its width of 170; Room 1 with its two appointments and its seats, and Review, the first that shows;
    ///   Dentist without the room; Room 2 and Lunch; the row of nobody's with its two appointments, and the slot at 6:00 of Sunday in
    ///   it.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void ScheduleTimeline_WalkedWithTheKeys_ReadsTheRowOnce(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 4);
        _ = keys.Add("right", 2);
        _ = keys.Add("wait:400");
        int head = keys.Add("tab");
        _ = keys.AddUntilSaid("alt+right", ("列 名前 の幅: 170 ピクセル", "Column Name width: 170 pixels."));
        _ = keys.Add("wait:1500");
        int review = keys.Add("tab");
        int dentist = keys.Add("right");
        int lunch = keys.Add("down");
        int slot = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys);

        log.AssertSaid(head, "名前 データ項目", "Name data item");
        log.AssertSaid(review, "Room 1、予定 2 件、Seats 8 リスト 2の3", "Room 1, 2 appointments, Seats 8 list 2 of 3");
        log.AssertSaid(
            review,
            "Review、9時00分～10時00分、2000年1月3日月曜日、Work、繰り返し 1の2",
            "Review, 9:00\u2009–\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats 1 of 2"
        );
        log.AssertSaid(
            dentist,
            "Dentist、14時00分～15時00分、2000年1月3日月曜日、Home 2の2",
            "Dentist, 2:00\u2009–\u20093:00\u202fPM, Monday, January 3, 2000, Home 2 of 2"
        );
        log.AssertNotSaid(dentist, "Room 1");
        log.AssertSaid(lunch, "Room 2、予定 1 件、Seats 20 リスト 3の3", "Room 2, 1 appointment, Seats 20 list 3 of 3");
        log.AssertSaid(slot, "割り当てなし、予定 2 件 リスト 1の3", "Unassigned, 2 appointments list 1 of 3");
        log.AssertSaid(slot, "6:00、2000年1月2日日曜日 データ項目", "6:00\u202fAM, Sunday, January 2, 2000 data item");
    }

    /// <summary>
    /// Row SC7's recurrence field reads its name and its rule when the focus comes into it, its weekdays by their full names, the
    /// error, and the start its rule moved (design §13.1, "予定表の繰り返し", "キーと a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Recurrence: a field that repeats weekly on Monday from Monday 2027-01-04. NVDA runs in the case's language.
    ///
    /// Steps:
    /// - Tab to the list, to the box of the interval, and to the weekdays; Right to Monday; Space. Right twice to Wednesday; Space.
    ///
    /// Expected:
    /// - The field's group with the sentence and the list at "Weekly"; the box "Every" at 1 with its unit, week; the button "Sunday"
    ///   that is off, in the group of the weekdays; "Monday" that is on; the error, once no weekday is chosen; "Wednesday" that is off, and the new
    ///   start, 2027-01-06, once it is chosen.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Recurrence_WalkedWithTheKeys_ReadsTheRuleTheErrorAndTheStart(string locale)
    {
        var keys = new KeySteps(locale);
        int kind = keys.Add("tab");
        int interval = keys.Add("tab");
        int sunday = keys.Add("tab");
        int monday = keys.Add("right");
        _ = keys.AddUntilSaid("space", ("曜日を 1 つ以上選んでください。", "Choose at least one day."));
        _ = keys.Add("right");
        int wednesday = keys.Add("right");
        _ = keys.AddUntilSaid("space", ("始まりを 2027年1月6日 に変えました", "The start moved to Jan 6, 2027"));

        SpeechLog log = NvdaRun.Run("Recurrence", locale, keys);

        log.AssertSaid(kind, "繰り返し グループ 毎週月曜", "Repeat grouping Every week on Monday");
        log.AssertSaid(kind, "繰り返し コンボボックス 毎週 折りたたみ", "Repeat combo box Weekly collapsed");
        log.AssertSaid(interval, "間隔 スピンボタン 1 週ごと", "Every spin button 1 week");
        log.AssertSaid(sunday, "曜日 グループ", "On grouping");
        log.AssertSaid(sunday, "日曜日 トグルボタン 押されていません", "Sunday toggle button not pressed");
        log.AssertSaid(monday, "月曜日 トグルボタン 押されています", "Monday toggle button pressed");
        log.AssertSaid(wednesday, "水曜日 トグルボタン 押されていません", "Wednesday toggle button not pressed");
    }

    /// <summary>
    /// Row SC4's schedule reads an appointment with its new times once a drag has moved it, and nothing of the target during the drag
    /// (design §13.1, "予定表", "ドラッグ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule, as in <see cref="Schedule_WalkedWithTheKeys_ReadsTheAppointmentsAndTheSlot"/>, in a window of 960 by 640:
    ///   Dentist's box is of Monday's column, from 193 to 320 across and 507 to 555 down.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Drag Dentist an hour up with the mouse; wait 400 ms.
    ///
    /// Expected:
    /// - Dentist with 13:00 to 14:00, and never with 13:30 to 14:30, which the target passed.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Schedule_AppointmentDragged_ReadsItsNewTimes(string locale)
    {
        var keys = new KeySteps();
        int drag = keys.Add("drag:256:525:256:477");
        int wait = keys.Add("wait:400");

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys.Text);

        log.AssertSaid(
            drag,
            wait,
            "Dentist、13時00分～14時00分、2000年1月3日月曜日、Home 2の2",
            "Dentist, 1:00\u2009–\u20092:00\u202fPM, Monday, January 3, 2000, Home 2 of 2"
        );
        log.AssertNotSaid(drag, log.InLocale("13時30分～", "1:30\u2009–"));
    }

    /// <summary>
    /// Row SC7's question which occurrences to delete reads its title and its first choice with the place among them, the next choice,
    /// and the appointment again once it closes (design §13.1, "予定表の繰り返し", "キーと a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule, as in <see cref="Schedule_WalkedWithTheKeys_ReadsTheAppointmentsAndTheSlot"/>: Review repeats every Monday
    ///   from the week before.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Review; Delete; Down; Escape.
    ///
    /// Expected:
    /// - The dialog's title, and "this appointment" chosen as the first of 3; "this and following appointments" as the second; Review.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Schedule_OccurrenceDeleted_ReadsTheQuestion(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 5);
        _ = keys.AddUntilSaid(
            "delete",
            ("どの回を削除しますか？ ダイアログ", "Which appointments do you want to delete? dialog"),
            ("この回だけ ラジオボタン チェック 1の3", "This appointment radio button checked 1 of 3")
        );
        int next = keys.Add("down");
        _ = keys.AddUntilSaid(
            "escape",
            (
                "Review、9時00分～10時00分、2000年1月3日月曜日、Work、繰り返し 1の2",
                "Review, 9:00\u2009–\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats 1 of 2"
            )
        );

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys);

        log.AssertSaid(next, "これ以降 ラジオボタン チェック 2の3", "This and following appointments radio button checked 2 of 3");
    }

    /// <summary>
    /// Row SC7's recurrence in the standard editor: the group reads its name and the rule once as the focus comes into it, and then the
    /// part (design §13.1, "予定表の繰り返し", "キーと a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule, as in <see cref="Schedule_WalkedWithTheKeys_ReadsTheAppointmentsAndTheSlot"/>.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Review; Enter; Down twice and Enter, for all; Tab four times, to the list of the resources, once more, to the list of the
    ///   recurrence, and once more, to the box of the interval; Escape.
    ///
    /// Expected:
    /// - The question; the dialog Edit appointment, with its name once and no unit of the recurrence; the list Resources with Room 1,
    ///   the series' room, chosen; the group Repeat with "Every week on Monday", and the list with Weekly; the box Every at 1 with its
    ///   unit, week; then Review with its times.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Schedule_SeriesOpened_ReadsTheRecurrence(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 5);
        _ = keys.AddUntilSaid("enter", ("どの回を変更しますか？ ダイアログ", "Which appointments do you want to change? dialog"));
        _ = keys.Add("down", 2);

        // NVDA reads a dialog's plain texts as its message: with the unit of the interval among them, it said the title twice and then
        // the unit (PR #2300).
        _ = keys.AddUntilSaid("enter", ("予定の編集 ダイアログ", "Edit appointment dialog"));
        _ = keys.Add("tab", 3);
        int resources = keys.Add("tab");
        int repeats = keys.Add("tab");
        int interval = keys.Add("tab");
        _ = keys.AddUntilSaid(
            "escape",
            (
                "Review、9時00分～10時00分、2000年1月3日月曜日、Work、繰り返し 1の2",
                "Review, 9:00\u2009–\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats 1 of 2"
            )
        );

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys);

        log.AssertSaid(resources, "リソース リスト", "Resources list");
        log.AssertSaid(resources, "Room 1 1の2", "Room 1 1 of 2");
        AssertSaidWith(log, repeats, log.InLocale("繰り返し グループ", "Repeat grouping"), log.InLocale("毎週月曜", "Every week on Monday"));
        AssertSaidWith(log, repeats, log.InLocale("繰り返し コンボボックス", "Repeat combo box"), log.InLocale("毎週", "Weekly"));
        log.AssertSaid(interval, "間隔 スピンボタン 1 週ごと", "Every spin button 1 week");
    }

    /// <summary>
    /// Row SC7's editor of a series whose rule its fields cannot show reads the day of the start, which is text, with the start's group
    /// (design §13.1, "予定表の繰り返し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule, whose Club is at 16:00 on the 6th and the 20th of each month, from Thursday 2000-01-06.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Review; Right twice, to Club, the first of its series; Enter; Down and Enter, for all, the second of two choices; Tab to the
    ///   switch and to the start. Shift+Tab, to the switch; Space, for whole days; Shift+Tab and Enter, to save from the title.
    /// - Enter; Down and Enter, for all; Tab twice, to the end; Escape.
    ///
    /// Expected:
    /// - The dialog Edit appointment, with its name once and neither the 6th nor the sentence of the rule; one utterance with the group
    ///   Start Date and the 6th; then the hour, the first segment.
    /// - Of whole days, the dialog the same way, without the 6th, which is the start's text; then the field of the end, with Start Date and the
    ///   6th in its utterance.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Schedule_SeriesWithFixedDaysOpened_ReadsTheDayOfTheStart(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 5);
        _ = keys.Add("right", 2);
        _ = keys.AddUntilSaid("enter", ("どの回を変更しますか？ ダイアログ", "Which appointments do you want to change? dialog"));
        _ = keys.Add("down");
        _ = keys.AddUntilSaid("enter", ("予定の編集 ダイアログ", "Edit appointment dialog"));
        _ = keys.Add("tab");
        int start = keys.Add("tab");
        _ = keys.Add("shift+tab");
        _ = keys.Add("space");
        _ = keys.Add("shift+tab");
        _ = keys.AddUntilSaid("enter", ("Club、終日、2000年1月6日、Home、繰り返し 1の1", "Club, All day, January 6, 2000, Home, Repeats 1 of 1"));
        _ = keys.AddUntilSaid("enter", ("どの回を変更しますか？ ダイアログ", "Which appointments do you want to change? dialog"));
        _ = keys.Add("down");
        _ = keys.AddUntilSaid("enter", ("予定の編集 ダイアログ", "Edit appointment dialog"));
        int end = keys.Add("tab", 2);
        _ = keys.Add("escape");
        _ = keys.Add("wait:600");

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys);

        AssertSaidWith(log, end, log.InLocale("終了 エディット", "End edit"), log.InLocale("開始日 2000/1/6", "Start Date 1/6/2000"));
        AssertSaidWith(log, start, log.InLocale("開始日 グループ 必須", "Start Date grouping required"), log.InLocale("2000/1/6", "1/6/2000"));
        log.AssertSaid(start, "時 スピンボタン 16", "Hour spin button 4");
    }

    /// <summary>
    /// Row SC5's standard editor of a schedule reads its name, its fields, and its buttons, and the appointment that it was opened
    /// from once it closes (design §13.1, "予定表", "入力の画面").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule, as in <see cref="Schedule_WalkedWithTheKeys_ReadsTheAppointmentsAndTheSlot"/>.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Review; Enter, and Enter on the choice of this one; Tab through the switch, the start, the end, the resources, the
    ///   category, and the three buttons; Escape.
    ///
    /// Expected:
    /// - The dialog Edit appointment, its name once and no other text, and its field Title with the text Review; the switch All day;
    ///   the groups Start Date and End Date, required, each with its first segment; the list Resources with Room 1, Review's room,
    ///   chosen; the category Work; Save, Delete, and Cancel; then Review with its times.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Schedule_EditorOpened_ReadsItsFieldsAndButtons(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 5);
        _ = keys.AddUntilSaid("enter", ("どの回を変更しますか？ ダイアログ", "Which appointments do you want to change? dialog"));

        // The dialog has no message, so NVDA reads its texts in the message's place. The title is the only one, and NVDA does not
        // repeat the name; with the fields' "/" and ":" among the texts, it said the title twice and each of them (PR #2165).
        int open = keys.AddUntilSaid("enter", ("予定の編集 ダイアログ", "Edit appointment dialog"));
        int allDay = keys.Add("tab");
        int start = keys.Add("tab");
        int end = keys.Add("tab");
        int resources = keys.Add("tab");
        int category = keys.Add("tab");
        int save = keys.Add("tab");
        int delete = keys.Add("tab");
        int cancel = keys.Add("tab");
        _ = keys.AddUntilSaid(
            "escape",
            (
                "Review、9時00分～10時00分、2000年1月3日月曜日、Work、繰り返し 1の2",
                "Review, 9:00\u2009–\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats 1 of 2"
            )
        );

        SpeechLog log = NvdaRun.Run("Schedule", locale, keys);

        AssertSaidWith(log, open, log.InLocale("題名 エディット", "Title edit"), "Review");
        AssertSaidWith(log, allDay, log.InLocale("終日", "All day"), string.Empty);
        log.AssertSaid(start, "開始日 グループ 必須", "Start Date grouping required");
        log.AssertSaid(start, "年 スピンボタン 2000", "Month spin button 1");
        log.AssertSaid(end, "終了日 グループ 必須", "End Date grouping required");
        log.AssertSaid(resources, "リソース リスト", "Resources list");
        log.AssertSaid(resources, "Room 1 1の2", "Room 1 1 of 2");
        AssertSaidWith(log, category, log.InLocale("分類 コンボボックス", "Category combo box"), "Work");
        log.AssertSaid(save, "保存 ボタン", "Save button");
        log.AssertSaid(delete, "削除 ボタン", "Delete button");
        log.AssertSaid(cancel, "キャンセル ボタン", "Cancel button");
    }

    /// <summary>
    /// Row B12's calendar (Issue #1459) is read cell by cell: a row of the grid is not an object of its own, so NVDA speaks no
    /// unnamed data item between the grid and its days, and the year and decade grids read the same way. A new month reads
    /// its name once and the day the focus moves to, and no other day (Issues #1449 and #1933).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar, on today's date: its first calendar shows the month of today, with nothing chosen. The test reads the
    ///   date once before the run, so a run across midnight fails.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab past the year button and the previous and next buttons into the first calendar's grid; press Down, then Page Down.
    /// - Press Ctrl+Up to the year grid, and Ctrl+Up again to the decade grid.
    ///
    /// Expected:
    /// - The grid is a data grid named for the month, entered at today's day, "{day}日、{date}、今日" ("{day}, {date}, Today" in
    ///   en); Down reads the day a week later.
    /// - Page Down says the next month's name once and one data item, that month's day.
    /// - Ctrl+Up reads the year grid at that day's month, then the decade grid at its year, named for the decade's range.
    /// - No step says "データ項目" ("data item") alone, the unnamed row that #1459 removed.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Calendar_WalkedWithTheKeys_ReadsTheDaysWithoutTheRows(string locale)
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly week = today.AddDays(7);
        DateOnly next = week.AddMonths(1);
        int decade = next.Year / 10 * 10;
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 3);
        int grid = keys.Add("tab");
        int down = keys.Add("down");
        int page = keys.AddUntilSaid(
            "pagedown",
            ($"{next.Year}年{next.Month}月", $"{EnglishMonth(next)} {next.Year}"),
            ($"{next.Day}日、{JapaneseDate(next)} データ項目", $"{next.Day}, {EnglishDate(next)} data item")
        );
        _ = keys.AddUntilSaid(
            "ctrl+up",
            ($"{next.Year}年 データグリッド", $"{next.Year} data grid"),
            ($"{next.Year}年{next.Month}月 データ項目", $"{EnglishMonth(next)} {next.Year} data item")
        );
        int decades = keys.AddUntilSaid(
            "ctrl+up",
            ($"{decade}年～{decade + 9}年", $"{decade}\u2009–\u2009{decade + 9}"),
            ($"{next.Year}年 データ項目", $"{next.Year} data item")
        );

        SpeechLog log = NvdaRun.Run("Calendar", locale, keys);

        log.AssertSaid(grid, $"{today.Year}年{today.Month}月 データグリッド", $"{EnglishMonth(today)} {today.Year} data grid");
        log.AssertSaid(grid, $"{today.Day}日、{JapaneseDate(today)}、今日 データ項目", $"{today.Day}, {EnglishDate(today)}, Today data item");
        log.AssertSaid(down, $"{week.Day}日、{JapaneseDate(week)} データ項目", $"{week.Day}, {EnglishDate(week)} data item");
        string month = log.InLocale($"{next.Year}年{next.Month}月", $"{EnglishMonth(next)} {next.Year}");
        string dataItem = log.InLocale("データ項目", "data item");
        if (log[page].Count(said => said == month) != 1 || log[page].Count(said => said.Contains(dataItem, StringComparison.Ordinal)) != 1)
        {
            log.Fail($"After Page Down, NVDA did not say the month once and one day: {string.Join(" | ", log[page])}");
        }

        for (int step = 1; step <= decades; step++)
        {
            log.AssertNotSaidAlone(step, dataItem);
        }
    }

    /// <summary>
    /// Row B12's segmented field of a date and a time is read segment by segment, and the pattern's text between the segments ("/",
    /// ":") is not an object that a walk stops at (design §13.1, "区切られた欄", "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar: its last part, a segmented field of 2000-01-05 13:05 in 24 hours. Tab has stopped nowhere yet.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Press Shift+Tab, which enters the field at its last segment, the minutes; move the navigator one object back
    ///   (NVDA+Shift+Left); press Left twice.
    ///
    /// Expected:
    /// - The minutes are a spin button at 05; the object before them is the hour at 13, not the ":"; Left reads the hour at 13, then
    ///   the year at 2000 in en (M/d/y, HH:mm) and the day at 5 in ja (y/M/d H:mm, whose day has no leading zero).
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Calendar_DateTimeField_ReadsTheSegmentsAlone(string locale)
    {
        var keys = new KeySteps();
        int minute = keys.Add("shift+tab");
        int before = keys.Add("nvda+shift+left");
        int hour = keys.Add("left");
        int date = keys.Add("left");

        SpeechLog log = NvdaRun.Run("Calendar", locale, keys.Text);

        log.AssertSaid(minute, "分 スピンボタン 05", "Minute spin button 05");
        AssertSaidWith(log, before, log.InLocale("時 スピンボタン", "Hour spin button"), "13");
        log.AssertSaid(hour, "時 スピンボタン 13", "Hour spin button 13");
        log.AssertSaid(date, "日 スピンボタン 5", "Year spin button 2000");
    }

    /// <summary>
    /// Row B12a's calendar of a segmented field (design §13.1, "カレンダーのボタン（行 B12a）") opens from a segment on Alt+Down as a
    /// group named as a calendar date picker's, at the field's day in the grid; the day chosen closes it, and the focus goes back to
    /// the segment it came from, read with the time kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar: its last part, a segmented field of 2000-01-05 13:05 in 24 hours. Tab has stopped nowhere yet.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Press Shift+Tab, which enters the field at the minutes; press Alt+Down; press Right, then Enter; move the navigator one
    ///   object back (NVDA+Shift+Left).
    ///
    /// Expected:
    /// - Alt+Down reads the group "日付の選択" ("Select date") once and the 5th, a data item, selected (the field's day); Right
    ///   reads the 6th; Enter reads the minutes, a spin button at 05; the object before them is the hour at 13, the time kept.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Calendar_DateTimeFieldsCalendar_OpensAtTheDay_AndGivesTheFocusBack(string locale)
    {
        var day = new DateOnly(2000, 1, 5);
        var keys = new KeySteps(locale);
        _ = keys.Add("shift+tab");
        int open = keys.AddUntilSaid(
            "alt+down",
            ("日付の選択 グループ", "Select date grouping"),
            ($"5日、{JapaneseDate(day)} データ項目 選択", $"5, {EnglishDate(day)} data item selected")
        );
        int next = keys.Add("right");
        int chosen = keys.AddUntilSaid("enter", ("分 スピンボタン 05", "Minute spin button 05"));
        int read = keys.Add("nvda+shift+left");

        SpeechLog log = NvdaRun.Run("Calendar", locale, keys);

        AssertSaidOnce(log, open, chosen, log.InLocale("日付の選択", "Select date"));
        log.AssertSaid(next, $"6日、{JapaneseDate(day.AddDays(1))} データ項目", $"6, {EnglishDate(day.AddDays(1))} data item");
        AssertSaidWith(log, read, log.InLocale("時 スピンボタン", "Hour spin button"), "13");
    }

    /// <summary>
    /// Row B12's date and time pickers are read with their names and values (design §13.1, spike S4, "DatePicker と TimePicker"): the date
    /// picker's field, a button, with its date after the role; its popup's name once when it opens, with its first column, and its columns as lists named by their parts; and
    /// the time picker's field as a group of spin buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar: a date picker of 2000-01-05 in a form field named Date, a time picker of 13:05 in 24 hours in one named
    ///   Time, and a segmented field, the last three stops of Tab. Tab has stopped nowhere yet.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Press Shift+Tab twice, to the time picker's last segment, and once more, to the date picker's field.
    /// - Press Enter, which opens the popup at its first column; press Down, then Right to the next column and Left back; press Right and End, which jumps past
    ///   every row made; press Escape.
    ///
    /// Expected:
    /// - The group Time and its minutes, a spin button at 05; the button Date with "2000年 1月 5日" ("January 5 2000").
    /// - "日付の選択" ("Select date") once, before the first column's name, and not when Left comes back to it (Issue #1934); the column, a list: 年 in ja, Month in en, with its value, 2000年 or
    ///   January; Down reads the row reached, 2001年 or February; Right reads the next column's list, 月 or Day, with its value, 1月 or
    ///   5; End reads the column's last row, 12月 or 31; Escape reads the button with its value, which has not changed.
    /// - Each row is read with its place in one cycle of its column and the count of the cycle: 12 months, 31 days, and the 201 years
    ///   from 100 before today's to 100 after.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Calendar_Pickers_ReadTheirNamesAndValues(string locale)
    {
        int years = 2000 - (DateTime.Now.Year - 100) + 1;
        var keys = new KeySteps(locale);
        int time = keys.Add("shift+tab", 2);
        int date = keys.Add("shift+tab");
        int open = keys.AddUntilSaid("enter", ("日付の選択 年 リスト", "Select date Month list"), ($"2000年 {years}の201", "January 1 of 12"));
        int down = keys.Add("down");
        int next = keys.Add("right");
        int back = keys.Add("left");
        _ = keys.Add("right");
        int last = keys.Add("end");
        int closed = keys.AddUntilSaid("escape", ("Date ボタン 2000年 1月 5日 折りたたみ", "Date button January 5 2000 collapsed"));

        SpeechLog log = NvdaRun.Run("Calendar", locale, keys);

        log.AssertSaid(time, "Time グループ 折りたたみ", "Time grouping collapsed");
        log.AssertSaid(time, "分 スピンボタン 05", "Minute spin button 05");
        log.AssertSaid(date, "Date ボタン 2000年 1月 5日 折りたたみ", "Date button January 5 2000 collapsed");
        AssertSaidOnce(log, open, closed, log.InLocale("日付の選択", "Select date"));
        log.AssertSaid(back, "年 リスト", "Month list");
        log.AssertSaid(down, $"2001年 {years + 1}の201", "February 2 of 12");
        log.AssertSaid(next, "月 リスト", "Day list");
        log.AssertSaid(next, "1月 1の12", "5 5 of 31");
        log.AssertSaid(last, "12月 12の12", "31 31 of 31");
    }

    /// <summary>
    /// The columns of row B12's time picker are read as a date picker's are: each with its value, and the row a key turns it to
    /// (design §13.1, "DatePicker と TimePicker", the accessibility).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar: the time picker of 13:05 in 24 hours in a form field named Time, the stop of Tab before the last. Tab has
    ///   stopped nowhere yet.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Press Shift+Tab twice, to the time picker's last segment; press Alt+Down, which opens the popup at its first column; press
    ///   Down, then Right to the next column.
    ///
    /// Expected:
    /// - "時間の選択" ("Select time") once, before the name of the first column (Issue #1934); the list 時 (Hour) and 13, 14 of 24; Down reads 14, 15 of 24; Right reads the list 分
    ///   (Minute) and 05, 6 of 60.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Calendar_TimePicker_ReadsItsColumnsValues(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("shift+tab", 2);
        int open = keys.AddUntilSaid("alt+down", ("時間の選択 時 リスト", "Select time Hour list"), ("13 14の24", "13 14 of 24"));
        int down = keys.Add("down");
        int next = keys.Add("right");

        SpeechLog log = NvdaRun.Run("Calendar", locale, keys);

        AssertSaidOnce(log, open, next, log.InLocale("時間の選択", "Select time"));
        log.AssertSaid(down, "14 15の24", "14 15 of 24");
        log.AssertSaid(next, "分 リスト", "Minute list");
        log.AssertSaid(next, "05 6の60", "05 6 of 60");
    }

    /// <summary>
    /// The button of row B12's time picker that opens its columns is read with its name and its state (Issue #2091).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar: the time picker of 13:05 in 24 hours in a form field named Time, the stop of Tab before the last. Tab has
    ///   stopped nowhere yet.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Press Shift+Tab twice, to the time picker's last segment; read the object after it (NVDA+Shift+Right).
    ///
    /// Expected:
    /// - The button "時間の選択を開く" ("Open time picker"), collapsed. NVDA+Enter does not press it: AccessKit gives a node that
    ///   expands no Invoke pattern (accesskit_consumer/src/node.rs, is_invocable); NVDA's user opens the columns with Alt+Down.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Calendar_TimePickersButton_IsReadWithItsState(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("shift+tab", 2);
        int button = keys.Add("nvda+shift+right");

        SpeechLog log = NvdaRun.Run("Calendar", locale, keys.Text);

        log.AssertSaid(button, "時間の選択を開く ボタン 折りたたみ", "Open time picker button collapsed");
    }

    /// <summary>
    /// Row B9's number boxes and password field (PR #1403's checklist) are read with their values, their problem, and the button
    /// that shows the password, whose state Alt+F8 turns, and the password itself is never read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: the number box "Quantity" from 0 to 100 at 5, the number box "Ratio" in the percent format at 0.5, and
    ///   the empty password field "Password".
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Quantity and press Up; read the two objects after it (NVDA+Shift+Right), and come back. Tab to Ratio and press Up.
    /// - Shift+Tab to Quantity, Control+A, type 150, Tab to Ratio, and Shift+Tab back to Quantity.
    /// - Tab twice to Password and type "pw"; read the object after it, press Alt+F8, and read it again; read the focus (NVDA+Tab).
    ///
    /// Expected:
    /// - Quantity is a spin button at 5, and Up reads 6; the objects after it are the buttons "増加" and "減少" ("Increase" and
    ///   "Decrease" in en), which Tab passes over to Ratio, a spin button at "50%" that Up reads "51%".
    /// - Tab away from 150 reads its problem "150 は範囲（0〜100）の外です。" ("150 is outside the range 0 to 100."), and back on
    ///   Quantity it is read after the value: the problem is the description. The invalid state gives no word: Windows gets none
    ///   until row AX2 (design §4.4.1, "invalid").
    /// - Password is a protected edit (保護付き, protected), "ブランク" ("blank") while it is empty, as NVDA reads the first line of an
    ///   edit that gives its text; each typed letter is read as "アスタリスク" ("star" in en). The focus is then read with the two
    ///   bullets "●●", and the password is never read, before or after Alt+F8. Typing shows the toggle button "パスワードを表示" ("Show password"), not
    ///   pressed, and pressed after Alt+F8; NVDA says nothing at Alt+F8 itself, since the focus stays in the field.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_WalkedWithTheKeys_ReadsTheValuesTheProblemAndTheRevealButton(string locale)
    {
        var keys = new KeySteps(locale);
        int quantity = keys.Add("tab");
        _ = keys.AddUntilSaid("up", ("6", "6"));
        int increase = keys.Add("nvda+shift+right");
        int decrease = keys.Add("nvda+shift+right");
        _ = keys.Add("nvda+shift+left", 2);
        int ratio = keys.Add("tab");
        _ = keys.AddUntilSaid("up", ("51%", "51%"));
        _ = keys.Add("shift+tab");
        _ = keys.Add("ctrl+a");
        _ = keys.Add("1");
        _ = keys.Add("5");
        _ = keys.Add("0");
        int left = keys.Add("tab");
        int problem = keys.Add("shift+tab");
        _ = keys.Add("tab");
        int password = keys.Add("tab");

        // NVDA names the asterisk from its symbol table (locale/<language>/symbols.dic). nvda.ini turns off its report of a language
        // the synthesizer does not support, which the silent synthesizer supports none of, so the first letter is not after it.
        int p = keys.AddUntilSaid("p", ("アスタリスク", "star"));
        _ = keys.AddUntilSaid("w", ("アスタリスク", "star"));
        int reveal = keys.Add("nvda+shift+right");
        _ = keys.Add("nvda+shift+left");
        _ = keys.Add("alt+f8");
        _ = keys.Add("wait:400");
        int revealed = keys.Add("nvda+shift+right");
        _ = keys.Add("nvda+shift+left");
        int focus = keys.Add("nvda+tab");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys);

        log.AssertSaid(quantity, "Quantity スピンボタン 5", "Quantity spin button 5");
        log.AssertSaid(increase, "増加 ボタン", "Increase button");
        log.AssertSaid(decrease, "減少 ボタン", "Decrease button");
        log.AssertSaid(ratio, "Ratio スピンボタン 50%", "Ratio spin button 50%");
        log.AssertSaid(left, "150 は範囲（0〜100）の外です。", "150 is outside the range 0 to 100.");
        log.AssertSaid(left, "Ratio スピンボタン 51%", "Ratio spin button 51%");
        log.AssertSaid(
            problem,
            "Quantity スピンボタン 150 150 は範囲（0〜100）の外です。",
            "Quantity spin button 150 150 is outside the range 0 to 100."
        );
        log.AssertSaid(password, "Password エディット 保護付き ブランク", "Password edit protected blank");

        log.AssertSaid(reveal, "パスワードを表示 トグルボタン 押されていません", "Show password toggle button not pressed");
        for (int step = p; step <= focus; step++)
        {
            if (log[step].Any(said => said is "p" or "w" || said.Contains("pw", StringComparison.Ordinal)))
            {
                log.Fail($"NVDA read the password after step {step}.");
            }
        }

        log.AssertSaid(revealed, "パスワードを表示 トグルボタン 押されています", "Show password toggle button pressed");
        log.AssertSaid(focus, "Password エディット フォーカス 保護付き ●●", "Password edit focused protected ●●");
    }

    /// <summary>
    /// An empty text field is read with its placeholder and then as blank; once it holds a text, the text is read and the placeholder
    /// is not (design §4.4.1, "What a screen reader says of a field").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TitleBar: the empty search field with the placeholder "Search", the first stop of Tab.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the field; type "a" and "b"; read the focus (NVDA+Tab).
    ///
    /// Expected:
    /// - The empty field is read with "Search" and "ブランク" ("blank" in en). After the typing the focus is read with "ab", without
    ///   "Search" and without "ブランク".
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TitleBar_TheSearchField_ReadsThePlaceholderOnlyWhileItIsEmpty(string locale)
    {
        var keys = new KeySteps();
        int empty = keys.Add("tab");
        _ = keys.Add("a");
        _ = keys.Add("b");
        _ = keys.Add("wait:400");
        int filled = keys.Add("nvda+tab");

        SpeechLog log = NvdaRun.Run("TitleBar", locale, keys.Text);

        string edit = log.InLocale("エディット", "edit");
        string blank = log.InLocale("ブランク", "blank");
        AssertSaidWith(log, empty, edit, $"Search {blank}");
        AssertSaidWith(log, filled, edit, "ab");
        log.AssertNotSaid(filled, "Search");
        log.AssertNotSaid(filled, blank);
    }

    /// <summary>
    /// Row B9's token field (PR #1499's question 13, in place of the owner's check by hand of Issue #1151's question 49): the chips
    /// are a list named by "選んだ項目" ("Selected items" in en) and the field's label, and each chip is read as a selected item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: the token field "Fruits" after the password field, with the chips Apple and Banana.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab four times, past Quantity, Ratio, and the empty Password, to the chips; Right, then Left.
    ///
    /// Expected:
    /// - Tab into the chips reads the list "選んだ項目 Fruits" ("Selected items Fruits") and the chip "Apple", 1 of 2; Right reads
    ///   "Banana", 2 of 2, and Left "Apple", 1 of 2, again: each chip has its place among the chips (design §13.1, "チップのキーと
    ///   a11y", the owner's decision on PR #1499).
    /// - No chip is read "選択なし" ("not selected"). NVDA says nothing for the selected state of a selectable list item and says
    ///   "not selected" for one that is not (NVDA's controlTypes/processAndLabelStates.py), so its silence is how a chip is read as
    ///   selected; the chips' selected state itself is TokenFieldTests.Roles_AndNames'.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_MovingAmongTheChips_ReadsTheListNameAndTheSelectedChips(string locale)
    {
        var keys = new KeySteps();
        int apple = keys.Add("tab", 4);
        int banana = keys.Add("right");
        int back = keys.Add("left");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys.Text);

        log.AssertSaid(apple, "選んだ項目 Fruits リスト", "Selected items Fruits list");
        log.AssertSaid(apple, "Apple 1の2", "Apple 1 of 2");
        log.AssertSaid(banana, "Banana 2の2", "Banana 2 of 2");
        log.AssertSaid(back, "Apple 1の2", "Apple 1 of 2");
        string notSelected = log.InLocale("選択なし", "not selected");
        foreach (int step in new[] { apple, banana, back })
        {
            log.AssertNotSaid(step, notSelected);
        }
    }

    /// <summary>
    /// The selected row of a candidate list is read with its place among the candidates and their number (Issue #1611), while the focus
    /// stays in the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: the token field "Fruits", whose list has the candidates Apple, Banana, and Cherry and no filter.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab five times, past Quantity, Ratio, the empty Password, and the chips of Fruits (one stop), to its text; type "1", which
    ///   opens the list; Down.
    ///
    /// Expected:
    /// - Typing reads "Apple", 1 of 3, and Down "Banana", 2 of 3.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_MovingAmongTheCandidates_ReadsEachRowsPlace(string locale)
    {
        var keys = new KeySteps(locale);
        _ = keys.Add("tab", 5);
        _ = keys.AddUntilSaid("1", ("Apple 1の3", "Apple 1 of 3"));
        int banana = keys.Add("down");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys);

        log.AssertSaid(banana, "Banana 2の3", "Banana 2 of 3");
    }

    /// <summary>
    /// A text of both directions (row P03a) is read by lines, words, and characters in the text's order, though a line of it goes to
    /// assistive technology in several runs (design §4.2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/BidiText: the text field "Mixed" with English, a Hebrew word, and a number; "Hebrew" with 60 Hebrew words; "Lines" with a
    ///   Hebrew line between two English ones; and the code field "Source" with a Hebrew comment in its second line.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to each field, and walk it with Home, the arrows, and Ctrl with them, as BidiTextSampleTests does with no window.
    ///
    /// Expected:
    /// - "Mixed" is read with its whole text; then each character from the caret on, the Hebrew ones too, and each word.
    /// - In "Hebrew", Left reads the next letter, and Ctrl+Left the word.
    /// - Down reads the whole line in "Lines" and in "Source", once, also one of two directions.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void BidiText_WalkedWithTheKeys_ReadsLinesWordsAndCharactersInTheTextsOrder(string locale)
    {
        const string Shalom = "\u05E9\u05DC\u05D5\u05DD";
        const string Olam = "\u05E2\u05D5\u05DC\u05DD";
        var keys = new KeySteps();
        int mixed = keys.Add("tab");
        int a = keys.Add("home");
        int b = keys.Add("right");
        int space = keys.Add("right");
        int shin = keys.Add("right");
        int lamed = keys.Add("right");
        int word = keys.Add("ctrl+right");
        int number = keys.Add("ctrl+right");
        _ = keys.Add("end");
        int d = keys.Add("left");
        int hebrew = keys.Add("tab");
        int first = keys.Add("home");
        int next = keys.Add("left");
        int back = keys.Add("left");
        int shalom = keys.Add("ctrl+left");
        int olam = keys.Add("ctrl+left");
        int lines = keys.Add("tab");
        _ = keys.Add("ctrl+home");
        int hebrewLine = keys.Add("down");
        int lastLine = keys.Add("down");
        int source = keys.Add("tab");
        int comment = keys.Add("down");
        _ = keys.Add("end");
        int two = keys.Add("left");
        _ = keys.Add("left", 2);
        int mem = keys.Add("left");

        SpeechLog log = NvdaRun.Run("BidiText", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        string edit = log.InLocale("エディット", "edit");
        AssertSaidWith(log, mixed, $"Mixed {edit}", $"ab {Shalom} 12 cd");
        log.AssertSaid(a, "a");
        log.AssertSaid(b, "b");
        log.AssertSaid(space, "スペース", "space");
        log.AssertSaid(shin, "\u05E9");
        log.AssertSaid(lamed, "\u05DC");
        log.AssertSaid(word, Shalom);
        log.AssertSaid(number, "12");
        log.AssertSaid(d, "d");
        AssertSaidWith(log, hebrew, $"Hebrew {edit}", $"{Shalom} {Olam}");
        log.AssertSaid(first, "\u05E9");
        log.AssertSaid(next, "\u05DC");
        log.AssertSaid(back, "\u05D5");
        log.AssertSaid(shalom, Shalom);
        log.AssertSaid(olam, Olam);
        AssertSaidWith(log, lines, $"Lines {edit}", $"last {Shalom}");
        log.AssertSaid(hebrewLine, $"{Olam} {Shalom} 12");
        AssertSaidOnce(log, hebrewLine, hebrewLine, $"{Olam} {Shalom} 12");
        log.AssertSaid(lastLine, $"last {Shalom}");
        AssertSaidOnce(log, lastLine, lastLine, $"last {Shalom}");
        AssertSaidWith(log, source, $"Source {edit}", "first line");
        log.AssertSaid(comment, $"int x; // {Shalom} 12");
        AssertSaidOnce(log, comment, comment, $"int x; // {Shalom} 12");
        log.AssertSaid(two, "2");
        log.AssertSaid(mem, "\u05DD");
    }

    /// <summary>
    /// Row DV3's code field is read as an edit with the keys that leave it, then by lines, characters, and words, also at the end of a
    /// text of which only the lines around the screen are given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Code: the code field "Source" of 20,003 lines, from "first line" and "second line" to "final line", and the text field
    ///   "Notes" after it.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to Source; Down; Right; Ctrl+Right; Ctrl+End, which goes 20,001 lines down, and Home; Ctrl+M twice and once more, and Tab.
    ///
    /// Expected:
    /// - Source is read with the description of the keys that leave it and its first line; then "second line", "e", "second", whose end
    ///   the caret goes to, "final line", the first character of "final line", what Tab does after each Ctrl+M, and Notes.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Code_WalkedWithTheKeys_ReadsLinesCharactersAndTheWayOut(string locale)
    {
        var keys = new KeySteps(locale);
        int source = keys.Add("tab");
        int second = keys.Add("down");
        int character = keys.Add("right");
        int word = keys.Add("ctrl+right");
        int end = keys.AddUntilSaid("ctrl+end", ("final line", "final line"));
        int last = keys.Add("home");
        _ = keys.AddUntilSaid("ctrl+m", ("Tab で次の部品へ移ります", "Tab moves to the next control"));

        // A press less than half a second after the last is told of only when no other follows.
        _ = keys.Add("wait:600");
        int indents = keys.AddUntilSaid("ctrl+m", ("Tab で字下げします", "Tab indents"));
        _ = keys.Add("wait:600");
        _ = keys.Add("ctrl+m");
        int notes = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Code", locale, keys);

        string edit = log.InLocale("エディット", "edit");
        string leave = log.InLocale("Tab で次へ移るには、先に Ctrl+M を押します", "To leave with Tab, press Ctrl+M first");
        AssertSaidWith(log, source, $"Source {edit}", leave);
        if (!log[source].Any(said => said.Contains("first line", StringComparison.Ordinal)))
        {
            log.Fail("NVDA did not read the line of the caret with the field.");
        }

        log.AssertSaid(second, "second line", "second line");
        log.AssertSaid(character, "e", "e");
        log.AssertSaid(word, "second", "second");
        log.AssertSaid(last, "f", "f");
        AssertSaidWith(log, notes, $"Notes {edit}", "notes");
    }

    /// <summary>
    /// While the code field is scrolled away from the caret, NVDA reads the caret's line as the current one. Reading on from there with
    /// the review cursor, which moves nothing, passes the line that stands for those left out and goes on with those around the screen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Code: the code field "Source" of 20,003 lines, more than 100,000 characters: "first line", "second line", five lines of
    ///   6,000 characters, which are more than the 25,000 characters read after the caret, and "// middle" after them: the 20 lines after
    ///   the caret's are read, and the line for those left out is the 22nd.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA, in NVDA's laptop layout.
    /// - NVDA's silent synthesizer never tells that a line was spoken, so NVDA stops after the 10 lines it reads ahead
    ///   (<c>sayAll.py</c>, <c>MAX_BUFFERED_LINES</c>): the reading starts some lines before the one for those left out, and reading on
    ///   with the caret is checked with no window (<c>CodeFieldReadingTests</c>).
    ///
    /// Steps:
    /// - Tab to Source; turn the wheel down over it by thousands of lines; read the current line (NVDA+L); move the review cursor
    ///   down by 16 lines (NVDA+Down); read all from it (NVDA+Shift+A).
    ///
    /// Expected:
    /// - The current line is "first line". The reading says "…" and then "// middle".
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Code_ScrolledAwayFromTheCaret_ReadsTheCaretsLine(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab");
        _ = keys.Add("wheel:200:200:200", 5);
        _ = keys.Add("wait:400");
        int current = keys.Add("nvda+l");
        _ = keys.Add("nvda+down", 16);
        int review = keys.Add("nvda+shift+a");
        int reviewEnd = keys.Add("wait:1000");

        SpeechLog log = NvdaRun.Run("Code", locale, keys.Text);

        log.AssertSaid(current, "first line", "first line");

        // NVDA speaks the lines it reads ahead as one utterance.
        string reviewed = string.Join('\n', Enumerable.Range(review, reviewEnd - review + 1).SelectMany(step => log[step]));
        int gap = reviewed.IndexOf('…', StringComparison.Ordinal);
        if (gap < 0 || !reviewed[gap..].Contains("// middle", StringComparison.Ordinal))
        {
            log.Fail("The reading does not pass the line that stands for those left out.");
        }
    }

    /// <summary>
    /// Row B9's one-time code field (PR #1507's question 76) is one edit named by its label, whose description is the count of the
    /// characters left to type, read when the focus comes and again after typing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: after the token field "Fruits", the empty one-time code field "Code" of 6 slots.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab six times, past Quantity, Ratio, the empty Password, the chips of Fruits (one stop), and its text, to Code; type "1"
    ///   and "2"; read the focus (NVDA+Tab).
    ///
    /// Expected:
    /// - Code is read as an edit with the description "残り 6 文字（半角相当）" ("6 characters remaining" in en), and after the
    ///   two digits the focus is read with "残り 4 文字（半角相当）" ("4 characters remaining"). Flutter's text field counter gives
    ///   the words (material_en.arb and material_ja.arb, remainingTextFieldCharacterCount).
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_OneTimeCode_ReadsTheCharactersRemaining(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab", 5);
        int code = keys.Add("tab");
        _ = keys.Add("1");
        _ = keys.Add("2");
        _ = keys.Add("wait:400");
        int focus = keys.Add("nvda+tab");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys.Text);

        string edit = log.InLocale("Code エディット", "Code edit");
        AssertSaidWith(log, code, edit, log.InLocale("残り 6 文字（半角相当）", "6 characters remaining"));
        AssertSaidWith(log, focus, edit, log.InLocale("残り 4 文字（半角相当）", "4 characters remaining"));
    }

    /// <summary>
    /// The text of a search with no match in the two selects of row B2b that search a tree is read when it appears, while the focus
    /// stays in the search field, and not again while the next letters match nothing either (Issue #1742).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: after the one-time code field "Code", the tree select "Home", which takes the search in its box, and the
    ///   cascader "Trip", whose open list has a search field; no place's name holds z or q.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab seven times, to Home; type "z", which opens the tree, and wait; type "q" and wait.
    /// - Tab, which closes the tree, to Trip; press Enter, which opens its list on the search field; type "z" and wait; type "q" and
    ///   wait.
    ///
    /// Expected:
    /// - After Home's z, one utterance holds "一致する検索結果はありません" ("No results found" in en), and none after its q; after
    ///   Trip's z, one holds "結果がありません" ("No results"), and none after its q.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_ASearchThatMatchesNothing_IsReadOnce(string locale)
    {
        var keys = new KeySteps(locale);
        int home = keys.Add("tab", 7);
        int homeNone = keys.Add("z");
        _ = keys.Add("wait:2500");
        int homeStill = keys.Add("q");
        int homeEnd = keys.Add("wait:2500");
        int trip = keys.Add("tab");
        _ = keys.AddUntilSaid("enter", ("エディット", "edit"));
        int tripNone = keys.Add("z");
        _ = keys.Add("wait:2500");
        int tripStill = keys.Add("q");
        int tripEnd = keys.Add("wait:2500");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        AssertSaidWith(log, home, "Home", log.InLocale("コンボボックス", "combo box"));
        AssertSaidWith(log, trip, "Trip", log.InLocale("コンボボックス", "combo box"));
        int Said(int first, int last, string text) =>
            Enumerable.Range(first, last - first + 1).Sum(step => log[step].Count(said => said.Contains(text, StringComparison.Ordinal)));
        string nothing = log.InLocale("一致する検索結果はありません", "No results found");
        string noPath = log.InLocale("結果がありません", "No results");
        (int, int, int, int) said = (
            Said(homeNone, homeStill - 1, nothing),
            Said(homeStill, homeEnd, nothing),
            Said(tripNone, tripStill - 1, noPath),
            Said(tripStill, tripEnd, noPath)
        );
        if (said != (1, 0, 1, 0))
        {
            log.Fail($"NVDA spoke the text of no match {said} times after Home's z and q and Trip's z and q, not (1, 0, 1, 0).");
        }
    }

    /// <summary>
    /// An auto-complete field's "No results found" is read when it shows, while the focus stays in the field, and not again while
    /// the next letters match nothing either; its loading row is not read (Issue #1776, design §13.1, "文字の入力の組", "合う候補が無い時",
    /// "読み込み中").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: after the cascader "Trip", the auto-complete field "Fruit" of Apple, Banana, and Cherry, which never
    ///   loads, and "Food" of the same fruits, which always loads; no fruit starts with z.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab nine times, to Fruit; type "z" and wait; type "q" and wait.
    /// - Tab, which closes the list, to Food; type "z" and wait past the loading row's 400 ms.
    ///
    /// Expected:
    /// - Fruit and Food are read as combo boxes. After Fruit's z, one utterance holds "一致する検索結果はありません" ("No results found" in
    ///   en), and none after its q; after Food's z, none holds "読み込み中" ("Loading").
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_AutoCompleteWithNoMatch_IsReadOnce_AndItsLoadingRowIsNot(string locale)
    {
        var keys = new KeySteps();
        int fruit = keys.Add("tab", 9);
        int none = keys.Add("z");
        _ = keys.Add("wait:2500");
        int still = keys.Add("q");
        int stillEnd = keys.Add("wait:2500");
        int food = keys.Add("tab");
        int loads = keys.Add("z");
        int loadsEnd = keys.Add("wait:2500");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        AssertSaidWith(log, fruit, "Fruit", log.InLocale("コンボボックス", "combo box"));
        AssertSaidWith(log, food, "Food", log.InLocale("コンボボックス", "combo box"));
        int Said(int first, int last, string text) =>
            Enumerable.Range(first, last - first + 1).Sum(step => log[step].Count(said => said.Contains(text, StringComparison.Ordinal)));
        string nothing = log.InLocale("一致する検索結果はありません", "No results found");
        (int, int, int) said = (
            Said(none, still - 1, nothing),
            Said(still, stillEnd, nothing),
            Said(loads, loadsEnd, log.InLocale("読み込み中", "Loading"))
        );
        if (said != (1, 0, 0))
        {
            log.Fail($"NVDA spoke no match after Fruit's z and q, and the loading row after Food's z, {said} times, not (1, 0, 0).");
        }
    }

    /// <summary>
    /// A search field with no label, named and described only by the app's accessibility information on the box the part returns, is
    /// read with that name and description (Issue #1952, design §4.4.1, "枠に付けた情報"): the box has no role, and its field takes
    /// them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: after the auto-complete field "Search", the empty search field the app names "Fruit search" and describes
    ///   "Type the start of a fruit" with <c>Accessible</c> on the box <c>SearchField</c> returns, which holds the field and its
    ///   clear button.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab twelve times, past Search, to the search field.
    ///
    /// Expected:
    /// - One utterance holds both "Fruit search" and "Type the start of a fruit": NVDA reads an edit's name and its description
    ///   together when the focus comes to it.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_ASearchFieldNamedOnItsBox_IsReadWithTheNameAndTheDescription(string locale)
    {
        var keys = new KeySteps();
        int search = keys.Add("tab", 12);

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        AssertSaidWith(log, search, "Fruit search", "Type the start of a fruit");
    }

    /// <summary>
    /// A range of dates with no label, named and described only by the app's accessibility information on the box the part returns,
    /// is read with that name when the focus enters its start field: the name goes to the group of its two fields, not to the start
    /// field (Issue #1952, design §4.4.1, "枠に付けた情報", the owner's decision on PR #2045).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: after the search field "Fruit search", the empty range of dates the app names "Trip dates" and describes
    ///   "The first and the last day" with <c>Accessible</c> on the box <c>CalendarDatePicker</c> returns, which holds the two fields
    ///   and the button that opens the calendar.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab thirteen times, past the search field, to the start field of the range.
    ///
    /// Expected:
    /// - An utterance after the step holds "Trip dates": NVDA reads the name of a group the focus enters.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_ARangeOfDatesNamedOnItsBox_IsReadWithTheGroupsName(string locale)
    {
        var keys = new KeySteps();
        int start = keys.Add("tab", 13);

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        if (!log[start].Any(said => said.Contains("Trip dates", StringComparison.Ordinal)))
        {
            log.Fail($"After step {start}, NVDA said nothing with \"Trip dates\".");
        }
    }

    /// <summary>
    /// The calendar of a calendar date picker is read with its name once, a group, and with the day the focus comes to (design §13.1,
    /// "CalendarDatePicker", "a11y"; Issue #2408).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput, on today's date: its last part, an empty range of dates, the last two stops of Tab. Tab has stopped
    ///   nowhere yet.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Press Shift+Tab, which enters the range at its end field; press Alt+Down; press Right.
    ///
    /// Expected:
    /// - Alt+Down reads the group "日付の選択" ("Select date") once and today, a data item; Right reads the day after today.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_TheCalendarOfARange_IsReadWithItsNameOnceAndTheDay(string locale)
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly tomorrow = today.AddDays(1);
        var keys = new KeySteps(locale);
        _ = keys.Add("shift+tab");
        int open = keys.AddUntilSaid(
            "alt+down",
            ("日付の選択 グループ", "Select date grouping"),
            ($"{today.Day}日、{JapaneseDate(today)}、今日 データ項目", $"{today.Day}, {EnglishDate(today)}, Today data item")
        );
        int next = keys.Add("right");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys);

        AssertSaidOnce(log, open, next, log.InLocale("日付の選択", "Select date"));
        log.AssertSaid(next, $"{tomorrow.Day}日、{JapaneseDate(tomorrow)} データ項目", $"{tomorrow.Day}, {EnglishDate(tomorrow)} data item");
    }

    /// <summary>
    /// Row B2b's color picker is read part by part: the area with the color's name and its numbers, each slider with its name and its
    /// number, the select of the color model, the hex field, and the number fields.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Colors: the picker of the blue of the hue 240 with its opacity.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab to the area: Left, Home, End. Tab to the hue: Right, Left. Tab to the opacity: Left, Right. Tab to the color model, the
    ///   hex field, red, green, blue, and the opacity's field.
    ///
    /// Expected:
    /// - The area is the slider "カラー ピッカー" ("Color picker" in en) at "青、色相 240、彩度 100、明度 100" ("Blue, Hue 240, Saturation
    ///   100, Value 100"); Left reads the saturation 99, Home white at 0, and End blue at 100.
    /// - The hue is a slider at 240, then 241 and 240; the opacity one at 100, then 99 and 100.
    /// - The color model is a combo box at RGB; Hex an edit of #0000FFFF; red, green, blue, and the opacity spin buttons at 0, 0, 255,
    ///   and 100.
    /// </remarks>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Colors_WalkedWithTheKeys_ReadsTheNamesAndValues(string locale)
    {
        var keys = new KeySteps(locale);
        int area = keys.Add("tab");
        _ = keys.AddUntilSaid("left", ("青、色相 240、彩度 99、明度 100", "Blue, Hue 240, Saturation 99, Value 100"));
        _ = keys.AddUntilSaid("home", ("白、色相 240、彩度 0、明度 100", "White, Hue 240, Saturation 0, Value 100"));
        _ = keys.AddUntilSaid("end", ("青、色相 240、彩度 100、明度 100", "Blue, Hue 240, Saturation 100, Value 100"));
        int hue = keys.Add("tab");
        _ = keys.AddUntilSaid("right", ("241", "241"));
        _ = keys.AddUntilSaid("left", ("240", "240"));
        int opacity = keys.Add("tab");
        _ = keys.AddUntilSaid("left", ("99", "99"));
        _ = keys.AddUntilSaid("right", ("100", "100"));
        int model = keys.Add("tab");
        int hex = keys.Add("tab");
        int red = keys.Add("tab");
        int green = keys.Add("tab");
        int blue = keys.Add("tab");
        int alpha = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Colors", locale, keys);

        log.AssertSaid(
            area,
            "カラー ピッカー スライダー 青、色相 240、彩度 100、明度 100",
            "Color picker slider Blue, Hue 240, Saturation 100, Value 100"
        );
        log.AssertSaid(hue, "色相 スライダー 240", "Hue slider 240");
        log.AssertSaid(opacity, "不透明度 スライダー 100", "Opacity slider 100");
        AssertSaidWith(log, model, log.InLocale("カラー モデル コンボボックス", "Color model combo box"), "RGB");
        AssertSaidWith(log, hex, log.InLocale("16 進数 エディット", "Hex edit"), "#0000FFFF");
        log.AssertSaid(red, "赤 スピンボタン 0", "Red spin button 0");
        log.AssertSaid(green, "緑 スピンボタン 0", "Green spin button 0");
        log.AssertSaid(blue, "青 スピンボタン 255", "Blue spin button 255");
        log.AssertSaid(alpha, "不透明度 スピンボタン 100", "Opacity spin button 100");
    }

    /// <summary>
    /// An auto-complete field that selects no first candidate has no active descendant while it selects none: the candidates are not
    /// read as the list opens, the one Down selects is read, and Up on the first, which selects none again, reads no candidate (Issue
    /// #1975, design §13.1, "先頭を選ばない一覧", "読み上げ"; §7.3, "種類 2", a11y).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: after "Food", the auto-complete field "Search" of Apple, Banana, and Cherry filtered by their start,
    ///   which selects no first candidate.
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab eleven times, to Search; type "a" and wait; press Down and wait; press Up and wait.
    ///
    /// Expected:
    /// - Search is read as a combo box. No utterance holds "Apple" after the a, one does after Down, and none does after Up.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void TextInput_AutoCompleteWithNoFirstChoice_ReadsACandidateOnlyOnceSelected(string locale)
    {
        var keys = new KeySteps();
        int search = keys.Add("tab", 11);
        int typed = keys.Add("a");
        int typedEnd = keys.Add("wait:1500");
        int down = keys.Add("down");
        int downEnd = keys.Add("wait:1500");
        int up = keys.Add("up");
        int upEnd = keys.Add("wait:1500");

        SpeechLog log = NvdaRun.Run("TextInput", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        AssertSaidWith(log, search, "Search", log.InLocale("コンボボックス", "combo box"));
        int Said(int first, int last) =>
            Enumerable.Range(first, last - first + 1).Sum(step => log[step].Count(said => said.Contains("Apple", StringComparison.Ordinal)));
        (int, int, int) said = (Said(typed, typedEnd), Said(down, downEnd), Said(up, upEnd));
        if (said != (0, 1, 0))
        {
            log.Fail($"NVDA spoke Apple after Search's a, Down, and Up {said} times, not (0, 1, 0).");
        }
    }

    /// <summary>
    /// What NVDA's object navigation reads across a quote in a document (design §13.1, "文書の表示", a11y; §4.4.1, the role
    /// Blockquote): the document, its heading, the paragraph before the quote, the quote by its name and role, once, its text
    /// inside it, the quote again from its text and from the paragraph after it. The quote is named (the owner's decision on Issue
    /// #1999), since NVDA's default simple review passes over a group that has no name; a paragraph, which has none, is read as its
    /// text alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Documents: the button "Start", and after it a document of the heading "Notes", the paragraph "Before the quote.", a
    ///   quote of the paragraph "Quoted words.", and the paragraph "After the quote.".
    /// - The case's locale, ja or en, for the sample (--locale) and for NVDA.
    ///
    /// Steps:
    /// - Tab, to Start; with NVDA's object navigation, the next object (the document), its first child (the heading), the next object
    ///   twice (the paragraph, then the quote), the first child of the quote, its parent, the next object, and the previous object.
    ///
    /// Expected:
    /// - The document is read as a document; the heading as "Notes" of level 1; the paragraph as "Before the quote."; the quote as
    ///   "引用 グループ" or "Quote grouping", its name said once; its child as "Quoted words."; the parent as the quote again; the
    ///   next object as "After the quote."; the previous one as the quote again.
    /// </remarks>
    /// <param name="locale">The case's locale.</param>
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    public void Documents_ObjectNavigationAcrossAQuote_ReadsItsNameAndText(string locale)
    {
        var keys = new KeySteps();
        _ = keys.Add("tab");
        int document = keys.Add("nvda+shift+right");
        int heading = keys.Add("nvda+shift+down");
        int before = keys.Add("nvda+shift+right");
        int quote = keys.Add("nvda+shift+right");
        int inside = keys.Add("nvda+shift+down");
        int parent = keys.Add("nvda+shift+up");
        int after = keys.Add("nvda+shift+right");
        int back = keys.Add("nvda+shift+left");

        SpeechLog log = NvdaRun.Run("Documents", locale, keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        log.AssertSaid(document, "ドキュメント", "document");
        log.AssertSaid(heading, "Notes レベル1", "Notes level 1");
        log.AssertSaid(before, "Before the quote.");
        log.AssertSaid(quote, "引用 グループ", "Quote grouping");
        log.AssertSaid(inside, "Quoted words.");
        log.AssertSaid(parent, "引用 グループ", "Quote grouping");
        log.AssertSaid(after, "After the quote.");
        log.AssertSaid(back, "引用 グループ", "Quote grouping");

        // The name as a word, so that "Quoted words." does not count.
        string name = locale == "ja" ? "引用" : "Quote";
        int times = log[quote].Sum(said => said.Split(' ').Count(word => word == name));
        if (times != 1)
        {
            log.Fail($"NVDA said the quote's name \"{name}\" {times} times on reaching it, not once.");
        }
    }

    /// <summary>
    /// The control of <see cref="Documents_LongDocument_ReadsPastTheBlocksMade"/>: reading all from a short document, whose blocks
    /// are all made, reads each of them, so that the steps of reading all are not what stops the long one (PR #2290's review). The
    /// document's text reaches NVDA as text runs made from the document (PR #2290's prototype, Issue #1999's "文字だけ全部渡す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Documents: the button "Start", and after it a document of the heading "Notes", the paragraph "Before the quote.", a
    ///   quote of the paragraph "Quoted words.", and the paragraph "After the quote.", all made.
    /// - The locale en, for the sample (--locale) and for NVDA, in NVDA's laptop layout.
    ///
    /// Steps:
    /// - Tab, to Start; with NVDA's object navigation, the next object (the document); read all from the review cursor
    ///   (NVDA+Shift+A); wait.
    ///
    /// Expected:
    /// - Reading all says "Notes", "Before the quote.", "Quoted words.", and "After the quote.".
    /// </remarks>
    [Fact]
    public void Documents_ShortDocument_ReadsEachBlock()
    {
        var keys = new KeySteps();
        _ = keys.Add("tab");
        _ = keys.Add("nvda+shift+right");
        int all = keys.Add("nvda+shift+a");
        int allEnd = keys.Add("wait:4000");

        SpeechLog log = NvdaRun.Run("Documents", "en", keys.Text);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        string read = string.Join('\n', Enumerable.Range(all, allEnd - all + 1).SelectMany(step => log[step]));
        string[] missing = [.. ShortDocumentBlocks.Where(part => !read.Contains(part, StringComparison.Ordinal))];
        if (missing.Length > 0)
        {
            log.Fail($"Reading all did not say {string.Join(", ", missing.Select(part => $"\"{part}\""))}.");
        }
    }

    /// <summary>
    /// How far NVDA reads a long document of which the view makes only the first blocks (row DV4's question on "全文を読む", design
    /// §13.1, "文書の表示", a11y): reading all from the review cursor, and the object navigation from block to block. This is the
    /// check that the question waited for; it states what a reader needs, the whole document, and its log shows where NVDA stops.
    /// With PR #2290's prototype, the document's text reaches NVDA as text runs made from the document, not from the blocks made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Documents with "--long": the button "Start", and after it a view 240 high of the heading "Long" and the paragraphs
    ///   "Paragraph 1." to "Paragraph 12.", one line each, 400 apart, so that the view makes only the first blocks.
    /// - The locale en, for the sample (--locale) and for NVDA, in NVDA's laptop layout.
    /// - NVDA's silent synthesizer never tells that a line was spoken (<c>synthDrivers/silence.py</c>), and reading all goes on past
    ///   a line it spoke only when the synthesizer tells it (<c>sayAll.py</c>, <c>lineReached</c>): reading all stops after the first
    ///   sentence, the heading and "Paragraph 1." (the third run of this check, #2290). The check of reading all waits for a
    ///   synthesizer that tells its indices.
    ///
    /// Steps:
    /// - Tab, to Start; with NVDA's object navigation, the next object (the document); read all from the review cursor
    ///   (NVDA+Shift+A), which reads the document's text through its text pattern (AccessKit gives a Document with text runs one,
    ///   <c>supports_text_ranges</c>); wait; then the first child (the heading) and the next object 12 times. Read all on the heading
    ///   reads the heading's name alone, since the heading has no text pattern (the first run of this check, #2290).
    ///
    /// Expected:
    /// - Reading all says "Paragraph 9.". The next object says "Paragraph 1." to "Paragraph 12." in turn.
    /// </remarks>
    [Fact]
    public void Documents_LongDocument_ReadsPastTheBlocksMade()
    {
        var keys = new KeySteps();
        _ = keys.Add("tab");
        _ = keys.Add("nvda+shift+right");
        int all = keys.Add("nvda+shift+a");
        int allEnd = keys.Add("wait:4000");
        int heading = keys.Add("nvda+shift+down");
        int[] next = [.. Enumerable.Range(0, 12).Select(_ => keys.Add("nvda+shift+right"))];

        SpeechLog log = NvdaRun.Run("Documents", "en", keys.Text, ["--long"]);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        log.AssertSaid(heading, "Long level 1");
        string read = string.Join('\n', Enumerable.Range(all, allEnd - all + 1).SelectMany(step => log[step]));
        int lastRead = Enumerable.Range(1, 12).LastOrDefault(i => read.Contains($"Paragraph {i}.", StringComparison.Ordinal));
        int lastReached = Enumerable
            .Range(1, 12)
            .TakeWhile(i => log[next[i - 1]].Any(said => said.Contains($"Paragraph {i}.", StringComparison.Ordinal)))
            .LastOrDefault();
        if (lastRead < 9 || lastReached < 12)
        {
            log.Fail($"Reading all read up to paragraph {lastRead} (of 12); the object navigation reached paragraph {lastReached} of 12.");
        }
    }

    // Fails unless exactly one utterance after the steps from the first to the last holds the text.
    private static void AssertSaidOnce(SpeechLog log, int first, int last, string text)
    {
        int times = Enumerable.Range(first, last - first + 1).Sum(step => log[step].Count(said => said.Contains(text, StringComparison.Ordinal)));
        if (times != 1)
        {
            log.Fail($"After steps {first} to {last}, NVDA said \"{text}\" {times} times, not once.");
        }
    }

    // Fails unless one utterance after the step holds both parts: NVDA reads an edit's name, role, states, and description in one
    // utterance, and the states between them (フォーカス, focused, on NVDA+Tab) depend on the key.
    private static void AssertSaidWith(SpeechLog log, int step, string first, string second)
    {
        if (!log[step].Any(said => said.Contains(first, StringComparison.Ordinal) && said.Contains(second, StringComparison.Ordinal)))
        {
            log.Fail($"After step {step}, NVDA said nothing with \"{first}\" and \"{second}\".");
        }
    }

    // The test project runs in globalization-invariant mode, which has no ja-JP culture: the long date is CLDR's ja pattern
    // "y年M月d日EEEE", written out here.
    private static string JapaneseDate(DateOnly date) => $"{date.Year}年{date.Month}月{date.Day}日{"日月火水木金土"[(int)date.DayOfWeek]}曜日";

    // The same for en: CLDR's en pattern of the skeleton yMMMMEEEEd, "EEEE, MMMM d, y", with the wide names. The enums' names are
    // the English weekdays, not a culture's.
    private static string EnglishDate(DateOnly date) => $"{date.DayOfWeek}, {EnglishMonth(date)} {date.Day}, {date.Year}";

    private static string EnglishMonth(DateOnly date) => Months[date.Month - 1];
}
