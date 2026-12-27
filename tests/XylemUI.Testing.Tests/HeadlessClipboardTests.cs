using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The clipboard in memory (design §12.4; row RT1, §13.1, "書式のある文字を編集する欄").
public sealed class HeadlessClipboardTests
{
    /// <summary>
    /// A set puts the text and the HTML in place of everything the clipboard held, as the OS's clipboard does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard on which the test put an image.
    ///
    /// Steps:
    /// - Read the image. Set text with HTML; read everything. Set text alone; read everything.
    ///
    /// Expected:
    /// - The image is there; then the text and the HTML with no image; then the new text with neither.
    /// </remarks>
    [UiFact]
    public void SetText_ReplacesTheHtmlAndTheImage()
    {
        var image = new ClipboardImage(new byte[] { 1, 2 }, "image/png");
        var clipboard = new HeadlessClipboard { Image = image };
        Assert.True(clipboard.HasImage());
        Assert.Same(image, clipboard.GetImage());

        Assert.True(clipboard.SetText("a", "<b>a</b>"));
        Assert.Equal(("a", "<b>a</b>", false), (clipboard.GetText(), clipboard.GetHtml(), clipboard.HasImage()));
        Assert.Null(clipboard.GetImage());

        Assert.True(clipboard.SetText("b"));
        Assert.Equal(("b", null), (clipboard.GetText(), clipboard.GetHtml()));
    }

    /// <summary>
    /// An app's own button copies through the key the window provides, as a "Copy link" button does, and learns of a clipboard that
    /// another program holds open, which <see cref="HeadlessClipboard.Fails"/> stands for (design §6.0,
    /// "アプリから使うクリップボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root is a box that copies a link when it is pressed.
    ///
    /// Steps:
    /// - Press the box. Set the clipboard to fail and give it other text, HTML and an image; press the box; read through the key.
    ///
    /// Expected:
    /// - The first press puts the link on the clipboard and reports true. The second reports false and leaves the text; the reads give
    ///   nothing, while <see cref="IClipboard.HasText"/> and <see cref="IClipboard.HasImage"/> still tell what is there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsButton_CopiesThroughTheKey_AndIsToldOfAFailure()
    {
        IClipboard? clipboard = null;
        var copied = new List<bool>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            IClipboard found = Clipboard.Current.Use();
            clipboard = found;
            return Box().Width(50).Height(20).OnClick(() => copied.Add(found.SetText("https://example.com")));
        });

        app.Pointer.Click(10, 10);
        Assert.Equal("https://example.com", app.Clipboard.Text);

        app.Clipboard.Text = "other";
        app.Clipboard.Html = "<b>other</b>";
        app.Clipboard.Image = new ClipboardImage(new byte[] { 1 }, "image/png");
        app.Clipboard.Fails = true;
        app.Pointer.Click(10, 10);

        Assert.Equal([true, false], copied);
        Assert.Equal("other", app.Clipboard.Text);
        Assert.Equal((null, null, null), (clipboard!.GetText(), clipboard.GetHtml(), clipboard.GetImage()));
        Assert.Equal((true, true), (clipboard.HasText(), clipboard.HasImage()));
    }

    /// <summary>
    /// Every member throws off the UI thread (design §6.0, "アプリから使うクリップボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard in memory.
    ///
    /// Steps:
    /// - Call each member from a worker thread.
    ///
    /// Expected:
    /// - Each call throws <see cref="InvalidOperationException"/>, and the clipboard stays empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EveryMember_OffTheUiThread_Throws()
    {
        var clipboard = new HeadlessClipboard();
        Action[] calls =
        [
            () => clipboard.GetText(),
            () => clipboard.GetHtml(),
            () => clipboard.GetImage(),
            () => clipboard.HasText(),
            () => clipboard.HasImage(),
            () => clipboard.SetText("a"),
            () => clipboard.SetText("a", "<b>a</b>"),
            () => clipboard.SetImage(ClipboardImage.FromPixels([default], 1, 1)),
        ];

        Exception?[] thrown = await Task.Run(() => Array.ConvertAll(calls, static call => Record.Exception(call)));

        Assert.All(thrown, static error => Assert.IsType<InvalidOperationException>(error));
        Assert.Null(clipboard.Text);
    }

    /// <summary>
    /// A picture an app copies replaces what the clipboard held, with the text and the HTML given beside it; a clipboard that fails
    /// leaves it (design §6.0, "アプリから使うクリップボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipboard with text and HTML, and a picture of one red pixel.
    ///
    /// Steps:
    /// - Set the picture alone, then with an empty text, then with text and HTML. Set the clipboard to fail and set the picture alone.
    ///
    /// Expected:
    /// - The picture alone leaves no text and no HTML, as does the empty text. The next has all three. The last returns false and
    ///   leaves them.
    /// </remarks>
    [UiFact]
    public void SetImage_ReplacesEverything_OrLeavesIt()
    {
        var picture = ClipboardImage.FromPixels([Color.FromRgb(0xFF0000)], 1, 1);
        var clipboard = new HeadlessClipboard { Text = "a", Html = "<b>a</b>" };

        Assert.True(clipboard.SetImage(picture));
        Assert.Equal((null, null, picture), (clipboard.Text, clipboard.Html, clipboard.Image));
        Assert.True(clipboard.SetImage(picture, string.Empty));
        Assert.Null(clipboard.Text);

        Assert.True(clipboard.SetImage(picture, "red", "<i>red</i>"));
        clipboard.Fails = true;
        Assert.False(clipboard.SetImage(picture));
        Assert.Equal(("red", "<i>red</i>", picture), (clipboard.Text, clipboard.Html, clipboard.Image));
    }

    /// <summary>
    /// Bytes that are no image leave what the clipboard held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows, where the image decoder is built. A clipboard with text and HTML.
    ///
    /// Steps:
    /// - Set two bytes that are no image as a picture.
    ///
    /// Expected:
    /// - The call returns false; the text and the HTML are there, and no picture.
    /// </remarks>
    [UiFact]
    public void SetImage_OfUnreadableBytes_LeavesTheClipboard()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The image decoder (xylemui_image) is built on Windows only.");
        var clipboard = new HeadlessClipboard { Text = "a", Html = "<b>a</b>" };

        Assert.False(clipboard.SetImage(new ClipboardImage(new byte[] { 1, 2 }, "image/png")));

        Assert.Equal(("a", "<b>a</b>", null), (clipboard.Text, clipboard.Html, clipboard.Image));
    }
}
