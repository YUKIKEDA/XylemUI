namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// The Narrator checklists of the samples (docs/conventions.md, the PRs that added each sample), read with NVDA: each test runs one
/// sample, walks it with the keys a person uses, and checks the words NVDA speaks after each key. The words are NVDA's (its own
/// role and state words, in Japanese) around the sample's names; Narrator's wording is the UIA tests' (UiaTests, NarratorSampleTests).
/// </summary>
[Collection(NvdaGroup.Name)]
public sealed class SampleSpeechTests
{
    /// <summary>
    /// Row B1's buttons (PR #1100's checklist) are read with their roles and states, and the split buttons open and close.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Buttons.
    ///
    /// Steps:
    /// - Tab through the parts; in the multi-select segmented button, Right twice; Shift+Tab to the single-select one and Right.
    /// - Shift+Tab to Bold: Alt+Down, Escape, read its toggle part (NVDA+Shift+Down), Space, read it again.
    /// - Shift+Tab to Save: Alt+Down, Escape.
    ///
    /// Expected:
    /// - Wrap is a toggle button that is off, Wi-Fi one that is on; More and Erase are buttons, Help a link, Sort a collapsed button
    ///   with a menu.
    /// - Save is a collapsed button with a menu, Bold a toggle button that is off, collapsed, with a menu; Alt+Down moves into
    ///   their menu (Save as, Strong) and Escape comes back collapsed;
    ///   Bold's toggle part is off, and on after Space.
    /// - Day, Week, Month are radio buttons with Week checked, and Right moves the check to Month; Left, Center, Right are toggle
    ///   buttons in a tool bar, Right pressed.
    /// </remarks>
    [Fact]
    public void Buttons_WalkedWithTheKeys_ReadsTheRolesAndStates()
    {
        var keys = new KeySteps();
        int wrap = keys.Add("tab");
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
        int strong = keys.Add("alt+down");
        _ = keys.Add("wait:400");
        int boldClosed = keys.Add("escape");
        _ = keys.Add("wait:400");
        int boldOff = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.Add("space");
        _ = keys.Add("wait:400");
        int boldOn = keys.Add("nvda+shift+down");
        _ = keys.Add("nvda+shift+up");
        _ = keys.Add("shift+tab");
        int saveAs = keys.Add("alt+down");
        _ = keys.Add("wait:400");
        int saveClosed = keys.Add("escape");

        SpeechLog log = NvdaRun.Run("Buttons", keys.Text);

        log.AssertSaid(0, "Buttons ウィンドウ");
        log.AssertSaid(wrap, "Wrap トグルボタン 押されていません");
        log.AssertSaid(wifi, "Wi-Fi トグルボタン 押されています");
        log.AssertSaid(more, "More ボタン");
        log.AssertSaid(erase, "Erase ボタン");
        log.AssertSaid(help, "Help リンク");
        log.AssertSaid(sort, "Sort ボタン 折りたたみ メニューを表示");
        log.AssertSaid(save, "Save ボタン 折りたたみ メニューを表示");
        log.AssertSaid(bold, "Bold トグルボタン 押されていません 折りたたみ メニューを表示");
        log.AssertSaid(week, "Week ラジオボタン チェック");
        log.AssertSaid(left, "ツールバー");
        log.AssertSaid(left, "Left トグルボタン 押されていません");
        log.AssertSaid(center, "Center トグルボタン 押されていません");
        log.AssertSaid(right, "Right トグルボタン 押されています");
        log.AssertSaid(month, "Month ラジオボタン チェック");
        log.AssertSaid(strong, "Strong ボタン");
        log.AssertSaid(boldClosed, "Bold トグルボタン 押されていません 折りたたみ メニューを表示");
        log.AssertSaid(boldOff, "Bold トグルボタン 押されていません");
        log.AssertSaid(boldOn, "Bold トグルボタン 押されています");
        log.AssertSaid(saveAs, "Save as ボタン");
        log.AssertSaid(saveClosed, "Save ボタン 折りたたみ メニューを表示");
    }

    /// <summary>
    /// Row B2a's selection parts (PR #1152's checklist, with PR #1232's corrections) are read with their roles, states, and values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Selection.
    ///
    /// Steps:
    /// - Tab to Wrap lines and press Space; Tab to Select all and press Space three times; Tab to the radios and press Down twice.
    /// - Tab to Volume: Right, Page Up, Home, End. Tab to each thumb of Price; on the first, End.
    /// - Tab to Rating and press Right; Tab to Color and press Right; Tab to Angle and press Right.
    ///
    /// Expected:
    /// - Wrap lines is a check box, not checked and then checked; Select all starts partly checked and goes round not checked,
    ///   checked, partly checked.
    /// - Medium is the checked radio button; Down checks Small and then Medium again, skipping the disabled Large.
    /// - Volume is a slider at 40 and reads 41, 51, 0, and 100; Price's thumbs are sliders at 20 and 80, and the first stops at 80.
    /// - Rating is a slider read as "評価、3 / 5" and then 4; Color is a group with #0078D4 checked, and Right checks #FFB900; Angle
    ///   is a slider at 25, then 26.
    /// </remarks>
    [Fact]
    public void Selection_WalkedWithTheKeys_ReadsTheRolesStatesAndValues()
    {
        var keys = new KeySteps();
        int wrap = keys.Add("tab");
        int wrapOn = keys.Add("space");
        int all = keys.Add("tab");
        int allOff = keys.Add("space");
        int allOn = keys.Add("space");
        int allMixed = keys.Add("space");
        int medium = keys.Add("tab");
        int small = keys.Add("down");
        int mediumAgain = keys.Add("down");
        int volume = keys.Add("tab");
        int volumeRight = keys.Add("right");
        int volumeUp = keys.Add("pageup");
        int volumeHome = keys.Add("home");
        int volumeEnd = keys.Add("end");
        int priceStart = keys.Add("tab");
        int priceStartEnd = keys.Add("end");
        int priceEnd = keys.Add("tab");
        int rating = keys.Add("tab");
        int ratingRight = keys.Add("right");
        int color = keys.Add("tab");
        int colorRight = keys.Add("right");
        int angle = keys.Add("tab");
        int angleRight = keys.Add("right");

        SpeechLog log = NvdaRun.Run("Selection", keys.Text);

        log.AssertSaid(wrap, "Wrap lines チェックボックス チェックなし");
        log.AssertSaid(wrapOn, "チェック");
        log.AssertSaid(all, "Select all チェックボックス 一部チェック");
        log.AssertSaid(allOff, "チェックなし");
        log.AssertSaid(allOn, "チェック");
        log.AssertSaid(allMixed, "一部チェック");
        log.AssertSaid(medium, "Medium ラジオボタン チェック");
        log.AssertSaid(small, "Small ラジオボタン チェック");
        log.AssertSaid(mediumAgain, "Medium ラジオボタン チェック");
        log.AssertSaid(volume, "Volume スライダー 40");
        log.AssertSaid(volumeRight, "41");
        log.AssertSaid(volumeUp, "51");
        log.AssertSaid(volumeHome, "0");
        log.AssertSaid(volumeEnd, "100");
        log.AssertSaid(priceStart, "Price スライダー 20");
        log.AssertSaid(priceStartEnd, "80");
        log.AssertSaid(priceEnd, "Price スライダー 80");
        log.AssertSaid(rating, "Rating スライダー 評価、3 / 5");
        log.AssertSaid(ratingRight, "評価、4 / 5");
        log.AssertSaid(color, "Color グループ");
        log.AssertSaid(color, "#0078D4 ラジオボタン チェック");
        log.AssertSaid(colorRight, "#FFB900 ラジオボタン チェック");
        log.AssertSaid(angle, "Angle スライダー 25");
        log.AssertSaid(angleRight, "26");
    }

    /// <summary>
    /// Row B6's progress, meter, info bars, and toasts (the checklists of PRs #1320, #1391, and #1418) are read with their values and
    /// announced when they open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Status.
    ///
    /// Steps:
    /// - Tab to +10%, and read the object before it (NVDA+Shift+Left); Tab to Error and press Enter, and read the progress again.
    /// - Tab to -10 GB and read the object before it.
    /// - Tab to Show info and press Enter; Tab to Show error and press Enter; Tab into the info bars to their buttons.
    /// - Tab to Toast, Error toast, and Toast with action, pressing Enter on each; F6 into the toast with the action, then Tab.
    ///
    /// Expected:
    /// - The progress is "Copying files" at 30%, and its error state is read after Error; the meter is "Disk use" at 40.
    /// - Each info bar and toast is announced with its title and message when it opens; the info bar is a status bar with the
    ///   buttons "Open folder" and "閉じる"; the toast with the action has the buttons "Undo" and "閉じる".
    /// </remarks>
    [Fact]
    public void Status_WalkedWithTheKeys_ReadsTheValuesAndAnnouncesTheBars()
    {
        var keys = new KeySteps();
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
        int undo = keys.Add("f6");
        _ = keys.Add("wait:400");
        int toastClose = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Status", keys.Text);

        log.AssertSaid(progress, "Copying files プログレスバー 30%");
        log.AssertSaid(error, "Error ボタン");
        log.AssertSaid(progressError, "エラー Copying files プログレスバー 30%");
        log.AssertSaid(meter, "Disk use プログレスバー 40%");
        log.AssertSaid(showInfo, "Show info ボタン");
        log.AssertSaid(info, infoEnd, "Saved All files are on the disk.");
        log.AssertSaid(offline, offlineEnd, "Offline Check the cable.");
        log.AssertSaid(openFolder, "Saved All files are on the disk. ステータスバー");
        log.AssertSaid(openFolder, "Open folder ボタン");
        log.AssertSaid(infoClose, "閉じる ボタン");
        log.AssertSaid(offlineClose, "Offline Check the cable.");
        log.AssertSaid(offlineClose, "閉じる ボタン");
        log.AssertSaid(copied, notSent - 1, "Copied The link is on the clipboard.");
        log.AssertSaid(notSent, deleted - 1, "Not sent The server did not answer.");
        log.AssertSaid(deleted, deletedEnd, "Deleted 3 files were deleted.");
        log.AssertSaid(undo, "Deleted 3 files were deleted. ステータスバー");
        log.AssertSaid(undo, "Undo ボタン");
        log.AssertSaid(toastClose, "閉じる ボタン");
    }

    /// <summary>
    /// Row B3's containers (PR #1398's checklist) are read with their roles, states, positions, and values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Containers.
    ///
    /// Steps:
    /// - Tab to the tabs and press Right; Tab to the document tabs and press Delete; Tab to the stepper and press Left and Right
    ///   twice; Tab to the splitter and press Left.
    /// - Tab to the expander and press Space; Tab to General and Privacy, Space on Privacy; Tab into the group box; Shift+Tab out of
    ///   it and press Alt+D.
    ///
    /// Expected:
    /// - The tabs are tabs in a tab control that is not read as required (必須), "Home" selected 1 of 3 and then "Files" 2 of 3;
    ///   the document tabs start at "Readme" 1 of 3, and Delete closes it to "Notes" 1 of 2.
    /// - The stepper's steps are tabs: "Profile" selected 2 of 4, "Account" done (完了) 1 of 4, "Review" with an error 3 of 4.
    /// - The splitter is "Right" 区切り with its value, which Left raises.
    /// - The expander is a collapsed button "Advanced options" that Space expands; "General" is an expanded button, "Privacy" a
    ///   collapsed one that Space expands; the group box is the group "Display" around the check box "Wrap lines", which Alt+D
    ///   focuses.
    /// </remarks>
    [Fact]
    public void Containers_WalkedWithTheKeys_ReadsTheRolesStatesAndPositions()
    {
        var keys = new KeySteps();
        int home = keys.Add("tab");
        int files = keys.Add("right");
        int readme = keys.Add("tab");
        int notes = keys.Add("delete");
        _ = keys.Add("wait:400");
        int profile = keys.Add("tab");
        int account = keys.Add("left");
        _ = keys.Add("right");
        int review = keys.Add("right");
        int splitter = keys.Add("tab");
        int splitterLeft = keys.Add("left");
        int expander = keys.Add("tab");
        int expanded = keys.Add("space");
        int general = keys.Add("tab");
        int privacy = keys.Add("tab");
        int privacyOpen = keys.Add("space");
        _ = keys.Add("wait:400");
        _ = keys.Add("tab");
        int group = keys.Add("tab");
        _ = keys.Add("shift+tab");
        int accessKey = keys.Add("alt+d");

        SpeechLog log = NvdaRun.Run("Containers", keys.Text);

        log.AssertSaid(home, "タブコントロール");
        log.AssertNotSaid(home, "必須");
        log.AssertSaid(home, "Home タブ 選択 1の3");
        log.AssertSaid(files, "Files タブ 選択 2の3");
        log.AssertSaid(readme, "Readme タブ 選択 1の3");
        log.AssertSaid(notes, "Notes タブ 選択 1の2");
        log.AssertSaid(profile, "Profile タブ 選択 2の4");
        log.AssertSaid(account, "Account タブ 完了 1の4");
        log.AssertSaid(review, "Review タブ エラー 3の4");

        // The value is the pane's size in pixels, which the window's size and the scale set (356 on the CI runner): its start alone.
        Assert.True(log[splitter].Any(said => said.StartsWith("Right 区切り ", StringComparison.Ordinal)), $"No splitter Right.\n{log}");
        Assert.NotEmpty(log[splitterLeft]);
        log.AssertSaid(expander, "Advanced options ボタン 折りたたみ");
        log.AssertSaid(expanded, "展開");
        log.AssertSaid(general, "General ボタン 展開");
        log.AssertSaid(privacy, "Privacy ボタン 折りたたみ");
        log.AssertSaid(privacyOpen, "展開");
        log.AssertSaid(group, "Display グループ");
        log.AssertSaid(group, "Wrap lines チェックボックス チェック");
        log.AssertSaid(accessKey, "Display グループ");
        log.AssertSaid(accessKey, "Wrap lines チェックボックス チェック");
    }

    /// <summary>
    /// Row NS1's page stack and back button (PR #1432's checklist) are read as the pages go forward and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/PageStack, on its first page.
    ///
    /// Steps:
    /// - Tab to the page's button and read the three objects before it (the page's title, the page count, the back button); Tab to
    ///   Next and press Enter.
    /// - Shift+Tab to the back button and press Enter.
    ///
    /// Expected:
    /// - On the first page the back button "戻る" is read as unavailable (使用不能); Next pushes page 2, whose first button is read.
    /// - On page 2 the back button is read as a button and is available; going back reads the "Next" button of page 1.
    /// </remarks>
    [Fact]
    public void PageStack_GoingForwardAndBack_ReadsTheBackButtonAndTheFocus()
    {
        var keys = new KeySteps();
        int first = keys.Add("tab");
        int disabled = keys.Add("nvda+shift+left", 3);
        _ = keys.Add("nvda+shift+right", 3);
        int next = keys.Add("tab");
        int second = keys.Add("enter");
        _ = keys.Add("wait:1500");
        int back = keys.Add("shift+tab");
        int returned = keys.Add("enter");
        _ = keys.Add("wait:1500");

        SpeechLog log = NvdaRun.Run("PageStack", keys.Text);

        log.AssertSaid(first, "Button of page 1 ボタン");
        log.AssertSaid(disabled, "戻る ボタン 使用不能");
        log.AssertSaid(next, "Next ボタン");
        log.AssertSaid(second, "Button of page 2 ボタン");
        log.AssertSaid(back, "戻る ボタン");
        log.AssertSaid(returned, "Next ボタン");
    }

    /// <summary>
    /// Row B8's command bar (PR #1404's checklist) is a tool bar whose items, toggles, and "more" menu are read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Commands, 640 wide, with Share and Delete in the menu.
    ///
    /// Steps:
    /// - Tab into the bar; Right through its items and once past the last; Left; then Enter on "その他", and Down through the menu.
    ///
    /// Expected:
    /// - The bar is a tool bar; Cut, Copy, Paste are buttons, the separator is skipped, Bold a pressed toggle button, Italic one not
    ///   pressed, and "その他" a collapsed button; Right past it comes back to Cut.
    /// - The menu holds the menu items Share and Delete, the check item "Word wrap" not checked, and Settings.
    /// </remarks>
    [Fact]
    public void Commands_WalkedWithTheKeys_ReadsTheToolBarAndItsMenu()
    {
        var keys = new KeySteps();
        int cut = keys.Add("tab");
        int copy = keys.Add("right");
        int paste = keys.Add("right");
        int bold = keys.Add("right");
        int italic = keys.Add("right");
        int more = keys.Add("right");
        int wrapped = keys.Add("right");
        _ = keys.Add("left");
        int share = keys.Add("enter");
        _ = keys.Add("wait:600");
        int delete = keys.Add("down");
        int wordWrap = keys.Add("down");
        int settings = keys.Add("down");
        int closed = keys.Add("escape");

        SpeechLog log = NvdaRun.Run("Commands", keys.Text);

        log.AssertSaid(cut, "ツールバー");
        log.AssertSaid(cut, "Cut ボタン");
        log.AssertSaid(copy, "Copy ボタン");
        log.AssertSaid(paste, "Paste ボタン");
        log.AssertSaid(bold, "Bold トグルボタン 押されています");
        log.AssertSaid(italic, "Italic トグルボタン 押されていません");
        log.AssertSaid(more, "その他 ボタン 折りたたみ");
        log.AssertSaid(wrapped, "Cut ボタン");
        log.AssertSaid(share, "Share");
        log.AssertSaid(delete, "Delete");
        log.AssertSaid(wordWrap, "Word wrap チェックボックス チェックなし");
        log.AssertSaid(settings, "Settings");
        log.AssertSaid(closed, "その他 ボタン 折りたたみ");
    }

    /// <summary>
    /// Row B10's column view (PR #1407's checklist) is a tree view whose items come before its horizontal scroll bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Columns, on the path Documents / Work / Reports / 2026.
    ///
    /// Steps:
    /// - Tab into the column view; read the parent, its first child, and the objects after it to the end (NVDA+Shift+Right).
    ///
    /// Expected:
    /// - The focus is the expanded item 2026 in a tree view; the items are read before "水平 スクロールバー", which is the last.
    /// </remarks>
    [Fact]
    public void Columns_WalkedWithObjectNavigation_ReadsTheItemsThenTheScrollBar()
    {
        var keys = new KeySteps();
        int focus = keys.Add("tab");
        _ = keys.Add("nvda+shift+up");
        int first = keys.Add("nvda+shift+down");
        int last = keys.Add("nvda+shift+right", 14);

        SpeechLog log = NvdaRun.Run("Columns", keys.Text);

        log.AssertSaid(focus, "ツリービュー");
        log.AssertSaid(focus, "レベル1 2026 展開");
        int bar = -1;
        int march = -1;
        for (int step = first; step <= last; step++)
        {
            if (log[step].Any(said => said.StartsWith("水平 スクロールバー", StringComparison.Ordinal)))
            {
                bar = step;
            }

            if (log[step].Contains("March 選択なし レベル1"))
            {
                march = step;
            }
        }

        Assert.True(march > 0 && bar > march, $"The scroll bar is not read after the items.\n{log}");
        log.AssertSaid(bar + 1, "次のオブジェクトがありません");
    }

    /// <summary>
    /// Row B5's navigation view (PR #1394's checklist) is a navigation group whose items are read with their selection, position,
    /// level, and expand state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Navigation, with Home selected.
    ///
    /// Steps:
    /// - Tab to the pane's button and into the list; Down to Documents, Music, and Videos; Up to Music and press Enter; Up to Home.
    /// - Tab to the group of Media's items, and on to the footer's list.
    ///
    /// Expected:
    /// - The pane is the group "ナビゲーション メニュー", its button "ナビゲーション メニュー" expanded; Home is a list item in a list,
    ///   1 of 2 at level 1.
    /// - Documents is not selected and collapsed, 2 of 2; Music and Videos are not selected; Enter selects Music, and Home is then
    ///   read as not selected.
    /// - Tab goes to the selected Music in the group under the heading Media, 1 of 2; Settings is in a list of its own, 1 of 1 at
    ///   level 1.
    /// </remarks>
    [Fact]
    public void Navigation_WalkedWithTheKeys_ReadsTheItemsAndTheirSelection()
    {
        var keys = new KeySteps();
        int button = keys.Add("tab");
        int home = keys.Add("tab");
        int documents = keys.Add("down");
        int music = keys.Add("down");
        int videos = keys.Add("down");
        _ = keys.Add("up");
        int selected = keys.Add("enter");
        _ = keys.Add("wait:600");
        int musicSelected = keys.Add("nvda+tab");
        _ = keys.Add("up");
        int homeAgain = keys.Add("up");
        int groups = keys.Add("tab");
        int settings = keys.Add("tab");

        SpeechLog log = NvdaRun.Run("Navigation", keys.Text);

        log.AssertSaid(button, "ナビゲーション メニュー グループ");
        log.AssertSaid(button, "ナビゲーション メニュー ボタン 展開");
        log.AssertSaid(home, "リスト");
        log.AssertSaid(home, "レベル1 Home 1の2");
        log.AssertSaid(documents, "Documents 選択なし 折りたたみ 2の2 レベル1");
        log.AssertSaid(music, "Music 選択なし 1の2 レベル1");
        log.AssertSaid(videos, "Videos 選択なし 2の2 レベル1");
        log.AssertSaid(selected, "選択");
        log.AssertSaid(musicSelected, "Music リスト項目 フォーカス 選択 1の2 レベル1");
        log.AssertSaid(homeAgain, "Home 選択なし 1の2 レベル1");
        log.AssertSaid(groups, "Music 1の2 レベル1");
        log.AssertSaid(settings, "Settings 選択なし 1の1 レベル1");
    }

    /// <summary>
    /// Row B7's openers and the modal dialogs (PR #1440's checklist, items 1 to 7 and 10) are read with their names, descriptions,
    /// and buttons, and Tab stays inside a modal dialog.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Dialogs.
    ///
    /// Steps:
    /// - Tab over the openers to About and Shift+Tab back to Dialog. On each of Dialog, Confirm, Delete file, Message, Prompt,
    ///   Drawer, and About: Enter, Tab through the dialog past its last part, and Escape.
    ///
    /// Expected:
    /// - The openers are buttons; Flyout and Remove are collapsed.
    /// - Each dialog is read with its name, the word ダイアログ, and its description, and then its focused part; Tab goes round its
    ///   own parts only; Escape gives the focus back to its opener.
    /// </remarks>
    [Fact]
    public void Dialogs_OpenedWithTheKeys_ReadsTheDialogsAndKeepsTabInside()
    {
        var keys = new KeySteps();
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

        var opened = new List<(int Open, int[] Tabs, int Closed)>();
        void Open(int parts)
        {
            int open = keys.Add("enter");
            _ = keys.Add("wait:600");
            int[] tabs = new int[parts + 1];
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i] = keys.Add("tab");
            }

            int closed = keys.Add("escape");
            _ = keys.Add("wait:600");
            opened.Add((open, tabs, closed));
            _ = keys.Add("tab");
        }

        foreach (int parts in (int[])[2, 2, 2, 1, 3, 1])
        {
            Open(parts);
        }

        _ = keys.Add("tab", 2);
        Open(2);

        SpeechLog log = NvdaRun.Run("Dialogs", keys.Text);

        log.AssertSaid(dialogOpener, "Dialog ボタン");
        log.AssertSaid(confirmOpener, "Confirm ボタン");
        log.AssertSaid(deleteOpener, "Delete file ボタン");
        log.AssertSaid(messageOpener, "Message ボタン");
        log.AssertSaid(promptOpener, "Prompt ボタン");
        log.AssertSaid(drawerOpener, "Drawer ボタン");
        log.AssertSaid(flyoutOpener, "Flyout ボタン 折りたたみ");
        log.AssertSaid(removeOpener, "Remove ボタン 折りたたみ");
        log.AssertSaid(aboutOpener, "About ボタン");
        log.AssertSaid(ada, "Ada Lovelace ボタン");

        (string Dialog, string First, string[] Round, string Opener)[] expected =
        [
            (
                "Rename the file ダイアログ The file report.txt gets the new name.",
                "Rename ボタン",
                ["Cancel ボタン", "Rename ボタン"],
                "Dialog ボタン"
            ),
            ("Save the changes? ダイアログ The file report.txt is changed.", "OK ボタン", ["キャンセル ボタン", "OK ボタン"], "Confirm ボタン"),
            ("Delete the file? ダイアログ It cannot be undone.", "キャンセル ボタン", ["Delete ボタン", "キャンセル ボタン"], "Delete file ボタン"),
            ("Saved ダイアログ The file report.txt is saved.", "OK ボタン", ["OK ボタン"], "Message ボタン"),
            (
                "Rename ダイアログ",
                "The new name of report.txt. エディット",
                ["OK ボタン", "キャンセル ボタン", "The new name of report.txt. エディット"],
                "Prompt ボタン"
            ),
            ("Settings ダイアログ Settings\nThe settings of the sample.", "Close ボタン", ["Close ボタン"], "Drawer ボタン"),
            ("Dialogs について ダイアログ 1.0 The sample of row B7.", "閉じる ボタン", ["ライセンスを表示 ボタン", "閉じる ボタン"], "About ボタン"),
        ];
        for (int i = 0; i < expected.Length; i++)
        {
            (int open, int[] tabs, int closed) = opened[i];
            log.AssertSaid(open, expected[i].Dialog);
            log.AssertSaid(open, expected[i].First);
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

            log.AssertSaid(closed, expected[i].Opener);
        }
    }

    /// <summary>
    /// Row B7's flyout, popconfirm, and hover card (PR #1440's checklist, items 8, 9, and 11) open from their anchors with their
    /// content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Dialogs.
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
    [Fact]
    public void Dialogs_OpeningTheFlyoutsAndTheHoverCard_ReadsTheirContent()
    {
        var keys = new KeySteps();
        _ = keys.Add("tab", 7);
        int flyout = keys.Add("enter");
        _ = keys.Add("wait:600");
        int flyoutClosed = keys.Add("escape");
        _ = keys.Add("wait:600");
        _ = keys.Add("tab");
        int remove = keys.Add("enter");
        _ = keys.Add("wait:600");
        int cancel = keys.Add("tab");
        int removeClosed = keys.Add("escape");
        _ = keys.Add("wait:600");
        _ = keys.Add("tab", 2);
        int ada = keys.Add("wait:1000");
        int name = keys.Add("nvda+shift+right");
        int title = keys.Add("nvda+shift+right");

        SpeechLog log = NvdaRun.Run("Dialogs", keys.Text);

        log.AssertSaid(flyout, "Flyout ダイアログ Saved to the cloud.");
        log.AssertSaid(flyout, "Open folder ボタン");
        log.AssertSaid(flyoutClosed, "Flyout ボタン 折りたたみ");
        log.AssertSaid(remove, "Remove ダイアログ Remove the item?");
        log.AssertSaid(remove, "Remove ボタン");
        log.AssertSaid(cancel, "Cancel ボタン");
        log.AssertSaid(removeClosed, "Remove ボタン 折りたたみ");
        log.AssertSaid(ada - 1, "Ada Lovelace ボタン");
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
    ///
    /// Steps:
    /// - Tab to Available; read the object before it (the avatar), then the objects after it past Active (the badge and the
    ///   persona). The window holds them all, side by side; the steps stay in it, since the objects past the window are the
    ///   desktop's.
    /// - Tab to Busy and press Enter; read the two objects before it (Available, then the avatar).
    /// - Tab to the group's "+N" button and press Enter; press Down twice, then Escape.
    ///
    /// Expected:
    /// - The avatar is the image "Mona Kane 連絡可能 アクティブ"; after Active come the images "応答不可" (the badge) and "Kat Larrson
    ///   退席中" (the persona); after Busy, the avatar is read "Mona Kane 取り込み中 アクティブ".
    /// - The "+N" button is "さらに 3 人を表示", collapsed; Enter opens the dialog "残りの項目" and its list with the focus on the
    ///   first person, "Kat Larrson", 1 of 3; Down reads "Ada Lovelace", 2 of 3, then "Grace Hopper", 3 of 3 (Issue #1462); Escape
    ///   gives the collapsed button back. No person is read "選択なし" (not selected): the list selects nothing, so its items have no
    ///   selected state (design §4.4.1, "The state that can be selected"; Issue #1473, where CI's NVDA read each so before).
    /// </remarks>
    [Fact]
    public void People_WalkedWithTheKeys_ReadsTheAvatarsAndTheGroup()
    {
        var keys = new KeySteps();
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
        int list = keys.Add("enter");
        int opened = keys.Add("wait:600");
        int second = keys.Add("down");
        int third = keys.Add("down");
        int closed = keys.Add("escape");
        _ = keys.Add("wait:600");

        SpeechLog log = NvdaRun.Run("People", keys.Text);

        log.AssertSaid(available, "Available ボタン");
        log.AssertSaid(avatar, "Mona Kane 連絡可能 アクティブ 画像");
        log.AssertSaid(activeButton, "Active ボタン");
        log.AssertSaid(activeButton + 1, partsEnd, "応答不可 画像");
        log.AssertSaid(activeButton + 1, partsEnd, "Kat Larrson 退席中 画像");
        log.AssertSaid(busy, "Busy ボタン");
        log.AssertSaid(busyAvatar, "Mona Kane 取り込み中 アクティブ 画像");
        log.AssertSaid(more, "さらに 3 人を表示 ボタン 折りたたみ");
        log.AssertSaid(list, opened, "残りの項目 ダイアログ");
        log.AssertSaid(list, opened, "リスト");
        log.AssertSaid(list, opened, "Kat Larrson 1の3");
        log.AssertSaid(second, "Ada Lovelace 2の3");
        log.AssertSaid(third, "Grace Hopper 3の3");
        foreach (int step in new[] { list, opened, second, third })
        {
            log.AssertNotSaid(step, "選択なし");
        }

        log.AssertSaid(closed, "さらに 3 人を表示 ボタン 折りたたみ");
    }

    /// <summary>
    /// Row B4's table reads each row the focus moves to by its cells' text, joined by the ideographic comma, the empty cell left
    /// out, and no nameless data item for the header row (design §13.1, "Table", Issue #1460 and the owner's decision on PR #1475).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Table: four files with the columns Name, Kind, and Size; the folder Reports has no size.
    ///
    /// Steps:
    /// - Tab to the header and Tab to the rows; Down three times.
    ///
    /// Expected:
    /// - Tab into the header reads the table and the column header Name as a data item (AccessKit gives UIA's DataItem to the
    ///   role); the rows are read as data items named notes.txt、Text、4 KB, photo.png、Image、2 MB, Reports、Folder, and
    ///   song.mp3、Audio、5 MB, 1 to 4 of 4. No step reads a data item with no name.
    /// </remarks>
    [Fact]
    public void Table_MovingAmongTheRows_ReadsEachRowByItsCells()
    {
        var keys = new KeySteps();
        int header = keys.Add("tab");
        int notes = keys.Add("tab");
        int photo = keys.Add("down");
        int reports = keys.Add("down");
        int song = keys.Add("down");

        SpeechLog log = NvdaRun.Run("Table", keys.Text);

        log.AssertSaid(header, "テーブル");
        log.AssertSaid(header, "Name データ項目");
        log.AssertSaid(notes, "notes.txt、Text、4 KB データ項目 1の4");
        log.AssertSaid(photo, "photo.png、Image、2 MB データ項目 2の4");
        log.AssertSaid(reports, "Reports、Folder データ項目 3の4");
        log.AssertSaid(song, "song.mp3、Audio、5 MB データ項目 4の4");
        for (int step = 1; step <= song; step++)
        {
            log.AssertNotSaidAlone(step, "データ項目");
        }
    }

    /// <summary>
    /// Row B12's calendar (Issue #1459) is read cell by cell: a row of the grid is not an object of its own, so NVDA speaks no
    /// unnamed data item between the grid and its days, and the year and decade grids read the same way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Calendar, on today's date: its first calendar shows the month of today, with nothing chosen. The test reads the
    ///   date once before the run, so a run across midnight fails.
    ///
    /// Steps:
    /// - Tab past the year button and the previous and next buttons into the first calendar's grid; press Down.
    /// - Press Ctrl+Up to the year grid, and Ctrl+Up again to the decade grid.
    ///
    /// Expected:
    /// - The grid is a data grid named for the month, entered at today's day, "{day}日、{date}、今日"; Down reads the day a week
    ///   later.
    /// - Ctrl+Up reads the year grid at that day's month, then the decade grid at its year.
    /// - No step says "データ項目" alone, the unnamed row that #1459 removed.
    /// </remarks>
    [Fact]
    public void Calendar_WalkedWithTheKeys_ReadsTheDaysWithoutTheRows()
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly week = today.AddDays(7);
        int decade = week.Year / 10 * 10;
        var keys = new KeySteps();
        _ = keys.Add("tab", 3);
        int grid = keys.Add("tab");
        int down = keys.Add("down");
        int year = keys.Add("ctrl+up");
        _ = keys.Add("wait:400");
        int decades = keys.Add("ctrl+up");
        _ = keys.Add("wait:400");

        SpeechLog log = NvdaRun.Run("Calendar", keys.Text);

        log.AssertSaid(grid, $"{today.Year}年{today.Month}月 データグリッド");
        log.AssertSaid(grid, $"{today.Day}日、{JapaneseDate(today)}、今日 データ項目");
        log.AssertSaid(down, $"{week.Day}日、{JapaneseDate(week)} データ項目");
        log.AssertSaid(year, $"{week.Year}年 データグリッド");
        log.AssertSaid(year, $"{week.Year}年{week.Month}月 データ項目");
        log.AssertSaid(decades, $"{decade}年～{decade + 9}年");
        log.AssertSaid(decades, $"{week.Year}年 データ項目");
        for (int step = 1; step <= decades; step++)
        {
            log.AssertNotSaidAlone(step, "データ項目");
        }
    }

    /// <summary>
    /// Row B9's number boxes and password field (PR #1403's checklist) are read with their values, their problem, and the button
    /// that shows the password, whose state Alt+F8 turns, and the password itself is never read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/TextInput: the number box "Quantity" from 0 to 100 at 5, the number box "Ratio" in the percent format at 0.5, and
    ///   the empty password field "Password".
    ///
    /// Steps:
    /// - Tab to Quantity and press Up; read the two objects after it (NVDA+Shift+Right), and come back. Tab to Ratio and press Up.
    /// - Shift+Tab to Quantity, Control+A, type 150, Tab to Ratio, and Shift+Tab back to Quantity.
    /// - Tab twice to Password and type "pw"; read the object after it, press Alt+F8, and read it again; read the focus (NVDA+Tab).
    ///
    /// Expected:
    /// - Quantity is a spin button at 5, and Up reads 6; the objects after it are the buttons "増加" and "減少", which Tab passes
    ///   over to Ratio, a spin button at "50%" that Up reads "51%".
    /// - Tab away from 150 reads its problem "150 は範囲（0〜100）の外です。", and back on Quantity it is read after the value: the
    ///   problem is the description. The invalid state gives no word: Windows gets none until row AX2 (design §4.4.1, "invalid").
    /// - Password is a protected edit (保護付き); each typed letter is read as "アスタリスク", and the password is never read, before or
    ///   after Alt+F8. Typing shows the toggle button "パスワードを表示", not pressed, and pressed after Alt+F8; NVDA says nothing
    ///   at Alt+F8 itself, since the focus stays in the field.
    /// </remarks>
    [Fact]
    public void TextInput_WalkedWithTheKeys_ReadsTheValuesTheProblemAndTheRevealButton()
    {
        var keys = new KeySteps();
        int quantity = keys.Add("tab");
        int quantityUp = keys.Add("up");
        int increase = keys.Add("nvda+shift+right");
        int decrease = keys.Add("nvda+shift+right");
        _ = keys.Add("nvda+shift+left", 2);
        int ratio = keys.Add("tab");
        int ratioUp = keys.Add("up");
        _ = keys.Add("shift+tab");
        _ = keys.Add("ctrl+a");
        _ = keys.Add("1");
        _ = keys.Add("5");
        _ = keys.Add("0");
        int left = keys.Add("tab");
        int problem = keys.Add("shift+tab");
        _ = keys.Add("tab");
        int password = keys.Add("tab");
        int p = keys.Add("p");
        int w = keys.Add("w");
        _ = keys.Add("wait:400");
        int reveal = keys.Add("nvda+shift+right");
        _ = keys.Add("nvda+shift+left");
        _ = keys.Add("alt+f8");
        _ = keys.Add("wait:400");
        int revealed = keys.Add("nvda+shift+right");
        _ = keys.Add("nvda+shift+left");
        int focus = keys.Add("nvda+tab");

        SpeechLog log = NvdaRun.Run("TextInput", keys.Text);

        log.AssertSaid(quantity, "Quantity スピンボタン 5");
        log.AssertSaid(quantityUp, "6");
        log.AssertSaid(increase, "増加 ボタン");
        log.AssertSaid(decrease, "減少 ボタン");
        log.AssertSaid(ratio, "Ratio スピンボタン 50%");
        log.AssertSaid(ratioUp, "51%");
        log.AssertSaid(left, "150 は範囲（0〜100）の外です。");
        log.AssertSaid(left, "Ratio スピンボタン 51%");
        log.AssertSaid(problem, "Quantity スピンボタン 150 150 は範囲（0〜100）の外です。");
        log.AssertSaid(password, "Password エディット 保護付き");

        // NVDA says the field's language before the first letter ("Japanese (サポートされていません)" with the silent synthesizer).
        Assert.True(log[p].Any(said => said.EndsWith("アスタリスク", StringComparison.Ordinal)), $"No asterisk.\n{log}");
        log.AssertSaid(w, "アスタリスク");
        log.AssertSaid(reveal, "パスワードを表示 トグルボタン 押されていません");
        for (int step = p; step <= focus; step++)
        {
            if (log[step].Any(said => said is "p" or "w" || said.Contains("pw", StringComparison.Ordinal)))
            {
                log.Fail($"NVDA read the password after step {step}.");
            }
        }

        log.AssertSaid(revealed, "パスワードを表示 トグルボタン 押されています");
        log.AssertSaid(focus, "Password エディット フォーカス 保護付き");
    }

    // The test project runs in globalization-invariant mode, which has no ja-JP culture: the long date is CLDR's ja pattern
    // "y年M月d日EEEE", written out here.
    private static string JapaneseDate(DateOnly date) => $"{date.Year}年{date.Month}月{date.Day}日{"日月火水木金土"[(int)date.DayOfWeek]}曜日";
}
