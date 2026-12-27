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
        ];

        Exception?[] thrown = await Task.Run(() => Array.ConvertAll(calls, static call => Record.Exception(call)));

        Assert.All(thrown, static error => Assert.IsType<InvalidOperationException>(error));
        Assert.Null(clipboard.Text);
    }
}
