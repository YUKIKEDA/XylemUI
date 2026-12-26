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
    [Fact]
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
}
