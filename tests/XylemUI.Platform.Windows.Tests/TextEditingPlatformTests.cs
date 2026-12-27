using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The clipboard of Windows, with the privacy marks of row PL5, and the settings a text field draws with (row P02b, design §4.9,
// "The clipboard", "The caret", and "Drawing the selection"), which the app tier's settings read (design §6.0, "OS settings"). No test changes a setting of Windows: the
// reading again uses a reader the test sets. The clipboard test
// puts the text the clipboard held back after it. Another process may hold the clipboard open for a moment (the clipboard history
// reads what a set wrote); the product tries once (design §4.9), so the tests try each step again for up to two seconds (Issue #585).
[Collection(UiThreadGroup.Name)]
public sealed unsafe class TextEditingPlatformTests(UiThreadFixture ui)
{
    /// <summary>
    /// Text put on the clipboard comes back as it was, with a NUL inside it as a space, with no window of the app open: the
    /// clipboard's owner is a message-only window of its own (design §6.0, "The clipboard").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier, with no window made by the test; the text the clipboard holds is kept and put back after
    ///   the test.
    ///
    /// Steps:
    /// - Set "日本語 and text"; get it. Set "a\0b"; get it.
    ///
    /// Expected:
    /// - Both sets succeed; the gets give "日本語 and text" and "a b".
    /// </remarks>
    [Fact]
    public void Clipboard_SetThenGet_GivesTheText() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(Eventually(() => clipboard.SetText("日本語 and text")));
                Assert.Equal("日本語 and text", Read(clipboard));
                Assert.True(Eventually(() => clipboard.SetText("a\0b")));
                Assert.Equal("a b", Read(clipboard));
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// Text and HTML put on the clipboard at once both come back, and text put alone takes the HTML away (row RT1, design §13.1,
    /// "書式のある文字を編集する欄").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test.
    ///
    /// Steps:
    /// - Set "太字" with the HTML "&lt;b&gt;太字&lt;/b&gt;"; get both. Set "plain"; get both.
    ///
    /// Expected:
    /// - Both come back, the HTML inside a document. After the second set there is the text "plain" and no HTML.
    /// </remarks>
    [Fact]
    public void Clipboard_SetWithHtml_GivesBothUntilTheNextSet() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(Eventually(() => clipboard.SetText("太字", "<b>太字</b>")));
                Assert.Equal("太字", Read(clipboard));
                string? html = null;
                Assert.True(Eventually(() => (html = clipboard.GetHtml()) is not null));
                Assert.Contains("<!--StartFragment--><b>太字</b><!--EndFragment-->", html, StringComparison.Ordinal);

                Assert.True(Eventually(() => clipboard.SetText("plain")));
                Assert.Equal("plain", Read(clipboard));
                Assert.Null(clipboard.GetHtml());
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// A bitmap another program put on the clipboard comes back as a BMP file, and one with a PNG beside it as the PNG (row RT1, design
    /// §13.1, "書式のある文字を編集する欄").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test.
    ///
    /// Steps:
    /// - Put a <c>CF_DIB</c> of 1 × 1 on the clipboard with <c>SetClipboardData</c>; ask for the image. Put the same with a <c>PNG</c> of
    ///   four bytes; ask again. Set text; ask again.
    ///
    /// Expected:
    /// - There is an image the first two times and none the third: an <c>image/bmp</c> that begins with "BM", the four bytes as an
    ///   <c>image/png</c>, and <see langword="null"/>.
    /// </remarks>
    [Fact]
    public void Clipboard_GetImage_GivesThePngOrTheBitmap() =>
        ui.Invoke(() =>
        {
            byte[] dib = new byte[44];
            dib[0] = 40;
            dib[4] = 1;
            dib[8] = 1;
            dib[12] = 1;
            dib[14] = 32;
            byte[] png = [0x89, 0x50, 0x4E, 0x47];
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(Eventually(() => PutAll((CF.CF_DIB, dib))));
                ClipboardImage? image = null;
                Assert.True(clipboard.HasImage());
                Assert.True(Eventually(() => (image = clipboard.GetImage()) is not null));
                Assert.Equal("image/bmp", image!.MediaType);
                Assert.Equal("BM"u8.ToArray(), image.Data[..2].ToArray());

                Assert.True(Eventually(() => PutAll((CF.CF_DIB, dib), (PngFormat(), png))));
                Assert.True(clipboard.HasImage());
                Assert.True(Eventually(() => (image = clipboard.GetImage()) is { MediaType: "image/png" }));
                Assert.Equal(png, image!.Data[..4].ToArray());

                Assert.True(Eventually(() => clipboard.SetText("text")));
                Assert.Equal("text", Read(clipboard));
                Assert.False(clipboard.HasImage());
                Assert.Null(clipboard.GetImage());
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// A picture an app copies is on the clipboard as a PNG and as a bitmap, from which Windows makes the older one, with the text and
    /// the HTML beside it (row PL4, design §6.0, "アプリから使うクリップボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test.
    ///
    /// Steps:
    /// - Set a picture of 2 × 1 with text and HTML; read all three, and ask for each format. Set bytes that are no image; read the
    ///   text.
    ///
    /// Expected:
    /// - The image read has the picture's bytes, and the text and the HTML are there. <c>PNG</c>, <c>CF_DIBV5</c>, and <c>CF_DIB</c>
    ///   are available. The second set returns false and leaves the text.
    /// </remarks>
    [Fact]
    public void Clipboard_SetImage_GivesThePictureTheTextAndTheHtml() =>
        ui.Invoke(() =>
        {
            var picture = ClipboardImage.FromPixels([new Color(1, 2, 3), new Color(200, 100, 50, 128)], 2, 1);
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(Eventually(() => clipboard.SetImage(picture, "alt", "<i>alt</i>")));

                ClipboardImage? image = null;
                Assert.True(Eventually(() => (image = clipboard.GetImage()) is not null));
                Assert.Equal("image/png", image!.MediaType);
                Assert.Equal(picture.Data.ToArray(), image.Data[..picture.Data.Length].ToArray());
                Assert.Equal("alt", Read(clipboard));
                string? html = null;
                Assert.True(Eventually(() => (html = clipboard.GetHtml()) is not null));
                Assert.Contains("<i>alt</i>", html, StringComparison.Ordinal);
                foreach (uint format in (uint[])[(uint)PngFormat(), (uint)CF.CF_DIBV5, (uint)CF.CF_DIB])
                {
                    Assert.True(IsClipboardFormatAvailable(format) != BOOL.FALSE);
                }

                Assert.False(clipboard.SetImage(new ClipboardImage(new byte[] { 1, 2 }, "image/png")));
                Assert.Equal("alt", Read(clipboard));
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// A copy of each privacy puts the three marks of the clipboard's history and sync beside text, text with HTML, and a picture,
    /// each a DWORD of 0, and a normal copy puts none (row PL5, design §6.0, "履歴に残さない書き方（行 PL5）").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test.
    ///
    /// Steps:
    /// - Set "a" as the content of the case (text; text with the HTML "&lt;b&gt;a&lt;/b&gt;"; a picture of 1 × 1 with the text "a") with
    ///   the privacy of the case; read the text, and each of <c>CanIncludeInClipboardHistory</c>, <c>CanUploadToCloudClipboard</c>,
    ///   and <c>ExcludeClipboardContentFromMonitorProcessing</c>.
    ///
    /// Expected:
    /// - The set returns true and the text is "a", with the HTML or the PNG of the case. With <see cref="ClipboardPrivacy.Normal"/>,
    ///   none of the three formats is there; with <see cref="ClipboardPrivacy.Private"/> and <see cref="ClipboardPrivacy.Secret"/>,
    ///   each holds a DWORD of 0.
    /// </remarks>
    /// <param name="privacy">The privacy of the copy.</param>
    /// <param name="content">What is copied: "text", "html", or "image".</param>
    [Theory]
    [InlineData(ClipboardPrivacy.Normal, "text")]
    [InlineData(ClipboardPrivacy.Normal, "html")]
    [InlineData(ClipboardPrivacy.Normal, "image")]
    [InlineData(ClipboardPrivacy.Private, "text")]
    [InlineData(ClipboardPrivacy.Private, "html")]
    [InlineData(ClipboardPrivacy.Private, "image")]
    [InlineData(ClipboardPrivacy.Secret, "text")]
    [InlineData(ClipboardPrivacy.Secret, "html")]
    [InlineData(ClipboardPrivacy.Secret, "image")]
    public void Clipboard_SetWithAPrivacy_PutsItsMarksBesideTheContent(ClipboardPrivacy privacy, string content) =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(
                    Eventually(() =>
                        content switch
                        {
                            "html" => clipboard.SetText("a", "<b>a</b>", privacy),
                            "image" => clipboard.SetImage(ClipboardImage.FromPixels([new Color(1, 2, 3)], 1, 1), "a", privacy: privacy),
                            _ => clipboard.SetText("a", privacy),
                        }
                    )
                );

                Assert.Equal("a", Read(clipboard));
                Assert.Equal(content == "html", clipboard.GetHtml() is not null);
                Assert.Equal(content == "image", IsClipboardFormatAvailable((uint)PngFormat()) != BOOL.FALSE);
                foreach (uint format in Win32Clipboard.PrivacyFormatsOf)
                {
                    byte[]? mark = BytesOn(format);
                    if (privacy == ClipboardPrivacy.Normal)
                    {
                        Assert.Null(mark);
                    }
                    else
                    {
                        Assert.NotNull(mark);
                        Assert.Equal(new byte[4], mark[..4]);
                    }
                }
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// A privacy mark that cannot be put leaves the clipboard empty and the copy false, so that no content is left to go into the
    /// history without its marks; a normal copy puts no mark and is not stopped by it (row PL5, design §6.0, "履歴に残さない書き方（行 PL5）").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test. A second clipboard whose
    ///   second mark is the format 0, which cannot be put.
    ///
    /// Steps:
    /// - Set "kept". Through the second clipboard, set "lost" as <see cref="ClipboardPrivacy.Secret"/>, again while it returns false
    ///   and the clipboard still holds text (another program held it open); read the first mark. Set "kept" again; set a picture with
    ///   the text "lost" as <see cref="ClipboardPrivacy.Private"/> through the second in the same way; read the first mark. Set
    ///   "normal" through the second with no privacy; read the text.
    ///
    /// Expected:
    /// - Both copies with a privacy return false and leave the clipboard with no text, no picture, and no mark (the first mark could
    ///   be put, the second could not). The normal copy returns true and the text is "normal".
    /// </remarks>
    [Fact]
    public void Clipboard_SetWithAMarkThatFails_LeavesTheClipboardEmpty() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                var failing = new Win32Clipboard(static () => Win32Clipboard.Owner, [Win32Clipboard.PrivacyFormatsOf[0], 0]);
                var picture = ClipboardImage.FromPixels([new Color(1, 2, 3)], 1, 1);
                Assert.True(Eventually(() => clipboard.SetText("kept")));

                // A set that could not open the clipboard is false too, and leaves "kept": tried again until the clipboard is empty.
                Assert.True(Eventually(() => !failing.SetText("lost", ClipboardPrivacy.Secret) && !clipboard.HasText()));
                Assert.Null(BytesOn(Win32Clipboard.PrivacyFormatsOf[0]));

                Assert.True(Eventually(() => clipboard.SetText("kept")));
                Assert.True(
                    Eventually(() =>
                        !failing.SetImage(picture, "lost", privacy: ClipboardPrivacy.Private) && !clipboard.HasText() && !clipboard.HasImage()
                    )
                );
                Assert.Null(BytesOn(Win32Clipboard.PrivacyFormatsOf[0]));

                Assert.True(Eventually(() => failing.SetText("normal")));
                Assert.Equal("normal", Read(clipboard));
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// A privacy that is not a value of <see cref="ClipboardPrivacy"/> throws before the clipboard is opened (row PL5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier.
    ///
    /// Steps:
    /// - Set text, text with HTML, and a picture with the privacy 3.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    [Fact]
    public void Clipboard_SetWithAnUndefinedPrivacy_Throws() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            const ClipboardPrivacy undefined = (ClipboardPrivacy)3;

            _ = Assert.Throws<ArgumentOutOfRangeException>(() => clipboard.SetText("a", undefined));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => clipboard.SetText("a", "<b>a</b>", undefined));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => clipboard.SetImage(ClipboardImage.FromPixels([default], 1, 1), privacy: undefined));
        });

    /// <summary>
    /// The clipboard holds text after text is put on it, and none after it is emptied (row P02d, design §4.9, "The clipboard").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test.
    ///
    /// Steps:
    /// - Set "text"; ask whether it holds text. Empty the clipboard with <c>EmptyClipboard</c>; ask again.
    ///
    /// Expected:
    /// - The set succeeds; true, then false.
    /// </remarks>
    [Fact]
    public void Clipboard_HasText_AfterASetAndNotAfterEmptying() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(Eventually(() => clipboard.SetText("text")));
                bool afterSet = clipboard.HasText();
                Assert.True(Eventually(() => OpenClipboard(Win32Clipboard.Owner) != BOOL.FALSE));
                try
                {
                    Assert.True(EmptyClipboard() != BOOL.FALSE);
                }
                finally
                {
                    _ = CloseClipboard();
                }

                Assert.True(afterSet);
                Assert.False(clipboard.HasText());
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// What the clipboard puts on Windows' clipboard is owned by a message-only window of its own (design §6.0, "The clipboard";
    /// Issue #928): not the loop's wake window, and no window that shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier; the text the clipboard holds is kept and put back after the test.
    ///
    /// Steps:
    /// - Set "owner"; read the clipboard's owner (<c>GetClipboardOwner</c>); look for this process's message-only window of the
    ///   class "XylemUI.Clipboard" (<c>FindWindowExW</c> under <c>HWND_MESSAGE</c>, whose matches are walked until one belongs to
    ///   this process by <c>GetWindowThreadProcessId</c>).
    ///
    /// Expected:
    /// - The set succeeds; the owner and the window found are both the clipboard's owner window.
    /// </remarks>
    [Fact]
    public void Clipboard_Set_IsOwnedByItsMessageOnlyWindow() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                Assert.True(Eventually(() => clipboard.SetText("owner")));
                HWND owner = GetClipboardOwner();
                HWND found = MessageWindowOfThisProcess("XylemUI.Clipboard");

                Assert.Equal(Win32Clipboard.Owner, owner);
                Assert.Equal(Win32Clipboard.Owner, found);
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// Off the UI thread, the clipboard makes no owner window, and keeps none; a later call on the UI thread makes it (design §6.0,
    /// "The clipboard"; PR #937's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread exists. A slot of the test's own with no window, and a function that counts its calls and gives a handle
    ///   value of the test's own (no window is made).
    ///
    /// Steps:
    /// - Ask for the owner window from the test's thread, which is not the UI thread. Ask again on the UI thread.
    ///
    /// Expected:
    /// - Off the UI thread: no window, the function was not called, and the slot stays empty.
    /// - On the UI thread: the function's handle, made once and kept in the slot.
    /// </remarks>
    [Fact]
    public void ClipboardOwner_OffTheUiThread_IsNotMade()
    {
        ui.Invoke(static () => { });
        nint[] slot = [0];
        int made = 0;
        Func<HWND> create = () =>
        {
            made++;
            return (HWND)0x1234;
        };

        HWND offThread = Win32Clipboard.OwnerIn(ref slot[0], create);
        int madeOffThread = made;
        nint keptOffThread = slot[0];
        HWND onThread = default;
        ui.Invoke(() => onThread = Win32Clipboard.OwnerIn(ref slot[0], create));

        Assert.Equal(HWND.NULL, offThread);
        Assert.Equal(0, madeOffThread);
        Assert.Equal(0, keptOffThread);
        Assert.Equal((HWND)0x1234, onThread);
        Assert.Equal(1, made);
        Assert.Equal(0x1234, slot[0]);
    }

    /// <summary>
    /// An owner window that could not be made is not kept: the next call on the UI thread tries again, and the window made then is
    /// kept (design §6.0, "The clipboard"; PR #937's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slot of the test's own with no window, and a function that counts its calls, gives no window at the first, and a handle
    ///   value of the test's own after (no window is made).
    ///
    /// Steps:
    /// - On the UI thread, ask for the owner window three times.
    ///
    /// Expected:
    /// - No window, then the function's handle twice; the function was called twice, and the slot keeps the handle.
    /// </remarks>
    [Fact]
    public void ClipboardOwner_NotMade_IsMadeAgainByTheNextCall() =>
        ui.Invoke(() =>
        {
            nint[] slot = [0];
            int made = 0;
            Func<HWND> create = () => ++made == 1 ? HWND.NULL : (HWND)0x1234;

            HWND first = Win32Clipboard.OwnerIn(ref slot[0], create);
            HWND second = Win32Clipboard.OwnerIn(ref slot[0], create);
            HWND third = Win32Clipboard.OwnerIn(ref slot[0], create);

            Assert.Equal(HWND.NULL, first);
            Assert.Equal((HWND)0x1234, second);
            Assert.Equal((HWND)0x1234, third);
            Assert.Equal(2, made);
            Assert.Equal(0x1234, slot[0]);
        });

    /// <summary>
    /// A clipboard with no owner window, as when its window could not be made, does not set its text, returns false, and leaves the
    /// clipboard as it was: it does not open and empty the clipboard with no owner (design §6.0, "The clipboard"; PR #937's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clipboard of the app tier, holding "kept" after a set; the text the clipboard held before is kept and put back after
    ///   the test. A second clipboard whose owner comes from a slot of the test's own and a function that makes no window.
    ///
    /// Steps:
    /// - Set "lost" through the second clipboard; read the clipboard through the first.
    ///
    /// Expected:
    /// - The set returns false; the clipboard still holds "kept".
    /// </remarks>
    [Fact]
    public void Clipboard_SetWithNoOwner_ReturnsFalseAndLeavesTheClipboard() =>
        ui.Invoke(() =>
        {
            var clipboard = new Win32Clipboard();
            string? before = Before(clipboard);
            try
            {
                nint[] slot = [0];
                var noOwner = new Win32Clipboard(() => Win32Clipboard.OwnerIn(ref slot[0], static () => HWND.NULL));
                Assert.True(Eventually(() => clipboard.SetText("kept")));

                bool set = noOwner.SetText("lost");

                Assert.False(set);
                Assert.Equal("kept", Read(clipboard));
            }
            finally
            {
                if (before is not null)
                {
                    _ = Eventually(() => clipboard.SetText(before));
                }
            }
        });

    /// <summary>
    /// New settings of the app tier read the caret's blink and width, the selection's colors, whether access keys are always
    /// underlined, and how far a press moves before a drag starts from Windows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make the settings. Read their text fields' settings, and <c>GetCaretBlinkTime</c>, <c>SPI_GETCARETWIDTH</c>,
    ///   <c>GetSysColor</c> of <c>COLOR_HIGHLIGHT</c> and <c>COLOR_HIGHLIGHTTEXT</c>, <c>SPI_GETKEYBOARDCUES</c>, and
    ///   <c>SM_CXDRAG</c> and <c>SM_CYDRAG</c> straight from Windows.
    ///
    /// Expected:
    /// - The blink is the blink time (none for <c>INFINITE</c>), the width is the caret width, the colors are the system colors,
    ///   read as 0x00BBGGRR, the keyboard cues are the setting, and the drag size is the two metrics.
    /// </remarks>
    [Fact]
    public void TextEditing_NewSettings_IsWindowsSettings() =>
        ui.Invoke(() =>
        {
            using var settings = new Win32PlatformSettings();
            uint blink = GetCaretBlinkTime();
            uint width;
            Assert.NotEqual(BOOL.FALSE, SystemParametersInfoW(SPI.SPI_GETCARETWIDTH, 0, &width, 0));
            uint highlight = GetSysColor(COLOR.COLOR_HIGHLIGHT);
            uint highlightText = GetSysColor(COLOR.COLOR_HIGHLIGHTTEXT);
            BOOL cues;
            Assert.NotEqual(BOOL.FALSE, SystemParametersInfoW(SPI.SPI_GETKEYBOARDCUES, 0, &cues, 0));
            int dragWidth = GetSystemMetrics(SM.SM_CXDRAG);
            int dragHeight = GetSystemMetrics(SM.SM_CYDRAG);

            TextEditingSettings read = settings.TextEditing;

            Assert.Equal(blink == uint.MaxValue ? null : TimeSpan.FromMilliseconds(blink), read.CaretBlink);
            Assert.Equal(width, read.CaretWidth);
            Assert.Equal(new Color((byte)highlight, (byte)(highlight >> 8), (byte)(highlight >> 16)), read.SelectionBackground);
            Assert.Equal(new Color((byte)highlightText, (byte)(highlightText >> 8), (byte)(highlightText >> 16)), read.SelectionForeground);
            Assert.Equal(cues != BOOL.FALSE, read.KeyboardCues);
            Assert.Equal((dragWidth, dragHeight), (read.DragWidth, read.DragHeight));
        });

    /// <summary>
    /// Both <c>WM_SETTINGCHANGE</c> and <c>WM_SYSCOLORCHANGE</c> to a window of the host make the app tier's settings read the text
    /// fields' settings again; a change is told once, marked as the text fields' settings, whichever window received the message.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reader set by the test, put back after it, that returns the value it is given; settings made with it; two hidden windows
    ///   whose setting messages read the settings again, and a handler that records the settings' notices.
    ///
    /// Steps:
    /// - Make the reader return the settings' value with a blink of none and a width of 3; send <c>WM_SYSCOLORCHANGE</c> to the
    ///   second window. Make it return a width of 4; send <c>WM_SETTINGCHANGE</c> to the first window. Send both messages to both
    ///   windows again.
    ///
    /// Expected:
    /// - Two notices, each marked as the text fields' settings only, and the settings hold the width of 4.
    /// </remarks>
    [Fact]
    public void SettingOrColorChange_ReadsAgain_AndTellsEachChangeOnce() =>
        ui.Invoke(() =>
        {
            Func<TextEditingSettings, TextEditingSettings> previous = Win32PlatformSettings.TextEditingReader;
            try
            {
                Win32PlatformSettings.TextEditingReader = static before => before;
                using var settings = new Win32PlatformSettings();
                using var first = new Win32Window("settings 1", 200, 100) { SettingsMessageReceived = settings.ReadAgain };
                using var second = new Win32Window("settings 2", 200, 100) { SettingsMessageReceived = settings.ReadAgain };
                var notices = new List<PlatformSettingsChanges>();
                settings.Changed += notices.Add;
                TextEditingSettings next = settings.TextEditing with { CaretBlink = null, CaretWidth = 3 };
                Win32PlatformSettings.TextEditingReader = _ => next;

                _ = SendMessageW(second.Hwnd, WM.WM_SYSCOLORCHANGE, default, default);
                next = next with { CaretWidth = 4 };
                _ = SendMessageW(first.Hwnd, WM.WM_SETTINGCHANGE, default, default);
                foreach (Win32Window window in new[] { first, second })
                {
                    _ = SendMessageW(window.Hwnd, WM.WM_SETTINGCHANGE, default, default);
                    _ = SendMessageW(window.Hwnd, WM.WM_SYSCOLORCHANGE, default, default);
                }

                Assert.Equal([PlatformSettingsChanges.TextEditing, PlatformSettingsChanges.TextEditing], notices);
                Assert.Equal(4f, settings.TextEditing.CaretWidth);
            }
            finally
            {
                Win32PlatformSettings.TextEditingReader = previous;
            }
        });

    // Tries a step of the clipboard again, every 10 ms for up to two seconds, while another process holds the clipboard open.
    private static bool Eventually(Func<bool> attempt)
    {
        long until = Stopwatch.GetTimestamp() + (2 * Stopwatch.Frequency);
        while (!attempt())
        {
            if (Stopwatch.GetTimestamp() > until)
            {
                return false;
            }

            Thread.Sleep(10);
        }

        return true;
    }

    // This process's message-only window of a class: FindWindowExW under HWND_MESSAGE looks through every process of the session,
    // where another test process or a running sample has a window of the same class (PR #937's review).
    private static HWND MessageWindowOfThisProcess(string className)
    {
        uint process = (uint)Environment.ProcessId;
        fixed (char* name = className)
        {
            HWND window = FindWindowExW(HWND.HWND_MESSAGE, HWND.NULL, name, null);
            while (window != HWND.NULL)
            {
                uint owner;
                _ = GetWindowThreadProcessId(window, &owner);
                if (owner == process)
                {
                    return window;
                }

                window = FindWindowExW(HWND.HWND_MESSAGE, window, name, null);
            }
        }

        return HWND.NULL;
    }

    // A copy of the bytes the clipboard holds in a format, read once it can be opened; null when it holds none.
    private static byte[]? BytesOn(uint format)
    {
        byte[]? bytes = null;
        _ = Eventually(() =>
        {
            if (OpenClipboard(Win32Clipboard.Owner) == BOOL.FALSE)
            {
                return false;
            }

            try
            {
                HANDLE data = GetClipboardData(format);
                if (data != HANDLE.NULL)
                {
                    var memory = (HGLOBAL)data.Value;
                    bytes = new ReadOnlySpan<byte>(GlobalLock(memory), (int)GlobalSize(memory)).ToArray();
                    _ = GlobalUnlock(memory);
                }

                return true;
            }
            finally
            {
                _ = CloseClipboard();
            }
        });
        return bytes;
    }

    private static int PngFormat()
    {
        fixed (char* name = "PNG")
        {
            return (int)RegisterClipboardFormatW(name);
        }
    }

    // Puts blocks on the clipboard in place of what it held, as another program does.
    private static bool PutAll(params (int Format, byte[] Bytes)[] blocks)
    {
        if (OpenClipboard(Win32Clipboard.Owner) == BOOL.FALSE)
        {
            return false;
        }

        try
        {
            _ = EmptyClipboard();
            foreach ((int format, byte[] bytes) in blocks)
            {
                HGLOBAL memory = GlobalAlloc(GMEM.GMEM_MOVEABLE, (nuint)bytes.Length);
                bytes.CopyTo(new Span<byte>(GlobalLock(memory), bytes.Length));
                _ = GlobalUnlock(memory);
                if (SetClipboardData((uint)format, (HANDLE)memory.Value) == HANDLE.NULL)
                {
                    _ = GlobalFree(memory);
                    return false;
                }
            }

            return true;
        }
        finally
        {
            _ = CloseClipboard();
        }
    }

    // The text on the clipboard, read again while it cannot be opened (the read then gives none).
    private static string? Read(Win32Clipboard clipboard)
    {
        string? text = null;
        _ = Eventually(() => (text = clipboard.GetText()) is not null);
        return text;
    }

    // The text the clipboard holds before a test, read once the clipboard can be opened: none when it holds no text.
    private static string? Before(Win32Clipboard clipboard)
    {
        _ = Eventually(() =>
        {
            if (OpenClipboard(Win32Clipboard.Owner) == BOOL.FALSE)
            {
                return false;
            }

            _ = CloseClipboard();
            return true;
        });
        return clipboard.HasText() ? Read(clipboard) : null;
    }
}
