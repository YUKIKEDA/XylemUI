using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// IClipboard.ClearAfter on the clipboard in memory, on the app's virtual clock (row PL6, design §6.0, "時間で消す（行 PL6）").
public sealed class HeadlessClipboardClearTests
{
    /// <summary>
    /// What was written is cleared when the time comes, not before, and only while it is still on the clipboard: what another
    /// program writes since stays, and so does the same text copied again (design §6.0, "まだ自分の中身か").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Copy "secret" as <see cref="ClipboardPrivacy.Secret"/> and ask to clear it after 30 seconds; pump 29.9 seconds, then 0.1.
    ///   Copy it again and ask for 10 seconds; set the text to "other" as another program; pump 10 seconds. Copy it again and ask for
    ///   10 seconds; set the text to "secret" as the user's copy of the same text; pump 10 seconds.
    ///
    /// Expected:
    /// - The text is there after 29.9 seconds and gone after 30. "other" stays, and so does the user's "secret".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearAfter_ClearsAtTheTime_OnlyWhatIsStillOurs()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessClipboard clipboard = app.Clipboard;

        Assert.True(clipboard.SetText("secret", ClipboardPrivacy.Secret));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(30)));
        app.Pump(TimeSpan.FromMilliseconds(29_900));
        Assert.Equal("secret", clipboard.Text);
        app.Pump(TimeSpan.FromMilliseconds(100));
        Assert.Null(clipboard.Text);

        Assert.True(clipboard.SetText("secret", ClipboardPrivacy.Secret));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));
        clipboard.Text = "other";
        app.Pump(TimeSpan.FromSeconds(10));
        Assert.Equal("other", clipboard.Text);

        Assert.True(clipboard.SetText("secret", ClipboardPrivacy.Secret));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));
        clipboard.Text = "secret";
        app.Pump(TimeSpan.FromSeconds(10));
        Assert.Equal("secret", clipboard.Text);
    }

    /// <summary>
    /// One request is held: a second call replaces its time, and a later write of the app drops it (design §6.0, "何を消すか").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Copy a picture with the text "a"; ask for 10 seconds; pump 5; ask for 20; pump 10, then 10. Copy "a"; ask for 10 seconds;
    ///   copy "b"; pump 10 seconds.
    ///
    /// Expected:
    /// - The picture is there 15 seconds after the first request and gone at 25. "b" stays.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SecondCall_ReplacesTheTime_AndALaterWriteDropsTheRequest()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessClipboard clipboard = app.Clipboard;

        Assert.True(clipboard.SetImage(ClipboardImage.FromPixels([new Color(1, 2, 3)], 1, 1), "a"));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));
        app.Pump(TimeSpan.FromSeconds(5));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(20)));
        app.Pump(TimeSpan.FromSeconds(10));
        Assert.Equal((true, "a"), (clipboard.Image is not null, clipboard.Text));
        app.Pump(TimeSpan.FromSeconds(10));
        Assert.Equal((false, null), (clipboard.Image is not null, clipboard.Text));

        Assert.True(clipboard.SetText("a"));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));
        Assert.True(clipboard.SetText("b"));
        app.Pump(TimeSpan.FromSeconds(10));
        Assert.Equal("b", clipboard.Text);
    }

    /// <summary>
    /// The return value tells whether a request is held; every write that fails leaves nothing new to clear and keeps the request
    /// asked before, its time and its mark, since what it clears is still on the clipboard; a write that throws changes nothing
    /// (design §6.0, "戻り値" and "後の書き込みが失敗した時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app that has written nothing.
    ///
    /// Steps:
    /// - Ask for 10 seconds. Copy "a" and set the text to "other"; ask. Copy "secret" and ask for 10 seconds. Make the clipboard
    ///   fail, copy "b" with HTML, ask; stop the failing. Copy with a privacy that is not a value, which throws. Pump 9.9 seconds,
    ///   then 0.1.
    ///
    /// Expected:
    /// - The first two asks return false. The failed copy returns false, and the ask after it false. "secret" is there after 9.9
    ///   seconds and cleared at 10, the time of its request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearAfter_IsFalseWithNothingOurs_AndAFailedWriteKeepsTheRequest()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessClipboard clipboard = app.Clipboard;
        Assert.False(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));

        Assert.True(clipboard.SetText("a"));
        clipboard.Text = "other";
        Assert.False(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));

        Assert.True(clipboard.SetText("secret", ClipboardPrivacy.Secret));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));
        clipboard.Fails = true;
        Assert.False(clipboard.SetText("b", "<b>b</b>"));
        Assert.False(clipboard.ClearAfter(TimeSpan.FromHours(1)));
        clipboard.Fails = false;
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => clipboard.SetText("b", (ClipboardPrivacy)3));

        app.Pump(TimeSpan.FromMilliseconds(9_900));
        Assert.Equal("secret", clipboard.Text);
        app.Pump(TimeSpan.FromMilliseconds(100));
        Assert.Null(clipboard.Text);
    }

    /// <summary>
    /// A picture that cannot be read fails as every write does: it leaves nothing new to clear and keeps the request asked before
    /// (design §6.0, "後の書き込みが失敗した時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows, where the image decoder is built. A headless app.
    ///
    /// Steps:
    /// - Copy "secret" and ask for 10 seconds. Copy two bytes that are no image as a picture, ask for 1 hour. Pump 9.9 seconds, then
    ///   0.1.
    ///
    /// Expected:
    /// - The copy of the picture returns false, and the ask after it false. "secret" is there after 9.9 seconds and cleared at 10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UnreadablePicture_KeepsTheRequest_AndHasNothingToClear()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The image decoder (xylemui_image) is built on Windows only.");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessClipboard clipboard = app.Clipboard;
        Assert.True(clipboard.SetText("secret", ClipboardPrivacy.Secret));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));

        Assert.False(clipboard.SetImage(new ClipboardImage(new byte[] { 1, 2 }, "image/png"), "b"));
        Assert.False(clipboard.ClearAfter(TimeSpan.FromHours(1)));

        app.Pump(TimeSpan.FromMilliseconds(9_900));
        Assert.Equal("secret", clipboard.Text);
        app.Pump(TimeSpan.FromMilliseconds(100));
        Assert.Null(clipboard.Text);
    }

    /// <summary>
    /// 0 clears at the next item of the UI queue, not inside the call; a time outside 0 to 4,294,967,294 milliseconds throws and
    /// leaves the request (design §6.0, "時間").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Copy "a"; ask for 0; read the text; pump 0. Copy "a"; ask for 10 seconds; ask with -1 tick, the infinite time, and
    ///   4,294,967,295 milliseconds; pump 10 seconds.
    ///
    /// Expected:
    /// - "a" is there after the call and gone after the pump. The three throw; "a" is cleared at the first request's time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Zero_ClearsAtTheNextItem_AndABadTimeThrowsAndKeepsTheRequest()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessClipboard clipboard = app.Clipboard;

        Assert.True(clipboard.SetText("a"));
        Assert.True(clipboard.ClearAfter(TimeSpan.Zero));
        Assert.Equal("a", clipboard.Text);
        app.Pump(TimeSpan.Zero);
        Assert.Null(clipboard.Text);

        Assert.True(clipboard.SetText("a"));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(10)));
        foreach (TimeSpan delay in new[] { TimeSpan.FromTicks(-1), Timeout.InfiniteTimeSpan, TimeSpan.FromMilliseconds(4_294_967_295) })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => clipboard.ClearAfter(delay));
        }

        app.Pump(TimeSpan.FromSeconds(10));
        Assert.Null(clipboard.Text);
    }

    /// <summary>
    /// A clipboard another program holds open, which <see cref="HeadlessClipboard.Fails"/> stands for, is tried again every 100
    /// milliseconds until it clears (design §6.0, "開けない時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Copy "a"; ask for 1 second; make the clipboard fail; pump 1 second, then 100 milliseconds; stop the failing; pump 99
    ///   milliseconds, then 1.
    ///
    /// Expected:
    /// - "a" is there until the try 100 milliseconds after the clipboard opens again, and gone after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BusyClipboard_IsTriedAgainEvery100Milliseconds()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessClipboard clipboard = app.Clipboard;

        Assert.True(clipboard.SetText("a"));
        Assert.True(clipboard.ClearAfter(TimeSpan.FromSeconds(1)));
        clipboard.Fails = true;
        app.Pump(TimeSpan.FromSeconds(1));
        app.Pump(TimeSpan.FromMilliseconds(100));
        clipboard.Fails = false;
        app.Pump(TimeSpan.FromMilliseconds(99));
        Assert.Equal("a", clipboard.Text);
        app.Pump(TimeSpan.FromMilliseconds(1));
        Assert.Null(clipboard.Text);
    }

    /// <summary>
    /// When the app ends before the time, it clears what is still ours; a clipboard that stays busy is left (design §6.0,
    /// "アプリを終える時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two headless apps, one after the other.
    ///
    /// Steps:
    /// - In the first, copy "a", ask for 1 hour, and dispose the app. In the second, copy "b", ask for 1 hour, make the clipboard
    ///   fail, and dispose the app.
    ///
    /// Expected:
    /// - The first clipboard is empty; the second still holds "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppEnd_ClearsWhatIsStillOurs()
    {
        HeadlessClipboard first;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Box()))
        {
            first = app.Clipboard;
            Assert.True(first.SetText("a"));
            Assert.True(first.ClearAfter(TimeSpan.FromHours(1)));
        }

        Assert.Null(first.Text);

        HeadlessClipboard second;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Box()))
        {
            second = app.Clipboard;
            Assert.True(second.SetText("b"));
            Assert.True(second.ClearAfter(TimeSpan.FromHours(1)));
            second.Fails = true;
        }

        Assert.Equal("b", second.Text);
    }
}
