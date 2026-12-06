namespace XylemUI.Core.Tests;

// The check every URI launcher asks first (row PL2, design §6.0, "URI を開く口", question 4), and the text assistive technology
// reads as a link's URI.
public sealed class UriLauncherTests
{
    /// <summary>
    /// A launcher refuses a relative URI and a <c>file</c> URI, in any case of the scheme, and takes every other absolute URI: no
    /// list of schemes narrows them (design §6.0, "URI を開く口", question 4). A rooted drive path, which <see cref="Uri"/> reads
    /// as a <c>file</c> URI, is refused with them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The URI of the case.
    ///
    /// Steps:
    /// - Ask <see cref="UriLauncher.Accepts"/>.
    ///
    /// Expected:
    /// - The answer of the case.
    /// </remarks>
    /// <param name="text">The URI's text.</param>
    /// <param name="kind">Whether it is absolute or relative.</param>
    /// <param name="expected">Whether the launcher takes it.</param>
    [Theory]
    [InlineData("https://example.com/docs", UriKind.Absolute, true)]
    [InlineData("http://example.com", UriKind.Absolute, true)]
    [InlineData("mailto:someone@example.com", UriKind.Absolute, true)]
    [InlineData("ms-settings:display", UriKind.Absolute, true)]
    [InlineData("xylemui-app:open?id=1", UriKind.Absolute, true)]
    [InlineData("docs/index.html", UriKind.Relative, false)]
    [InlineData("/docs/index.html", UriKind.Relative, false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", UriKind.Absolute, false)]
    [InlineData("FILE:///C:/Windows/System32/calc.exe", UriKind.Absolute, false)]
    [InlineData("File://server/share/x.exe", UriKind.Absolute, false)]
    [InlineData(@"C:\Windows\System32\calc.exe", UriKind.Absolute, false)]
    [InlineData("c:/Windows/System32/calc.exe", UriKind.Absolute, false)]
    public void Accepts_TakesAbsoluteUrisButFile(string text, UriKind kind, bool expected) =>
        Assert.Equal(expected, UriLauncher.Accepts(new Uri(text, kind)));

    /// <summary>
    /// A scheme of one letter is no URI: <see cref="Uri"/> reads it as a drive's relative path and refuses it, so that no launcher is
    /// given a URI that ShellExecute would read as a path relative to a drive's current folder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text of the case.
    ///
    /// Steps:
    /// - Make an absolute URI of it, and one of any kind.
    ///
    /// Expected:
    /// - Both throw <see cref="UriFormatException"/>.
    /// </remarks>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("c:foo")]
    [InlineData("C:foo")]
    [InlineData("x:y")]
    [InlineData("c:foo/bar")]
    public void OneLetterScheme_IsNoUri(string text)
    {
        _ = Assert.Throws<UriFormatException>(() => new Uri(text, UriKind.Absolute));
        _ = Assert.Throws<UriFormatException>(() => new Uri(text, UriKind.RelativeOrAbsolute));
    }

    /// <summary>
    /// The text of a link's URI is the absolute URI a launcher gives the OS, and the text the app wrote for a relative one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An absolute URI whose host is in capitals, and a relative URI.
    ///
    /// Steps:
    /// - Read <see cref="UriLauncher.TextOf"/> of each, twice.
    ///
    /// Expected:
    /// - The absolute URI's <see cref="Uri.AbsoluteUri"/>, the same string both times; the relative URI's text as written.
    /// </remarks>
    [Fact]
    public void TextOf_IsTheAbsoluteUri_OrTheRelativeText()
    {
        var absolute = new Uri("HTTPS://Example.COM/a b");
        var relative = new Uri("docs/a b", UriKind.Relative);

        string first = UriLauncher.TextOf(absolute);

        Assert.Equal("https://example.com/a%20b", first);
        Assert.Same(first, UriLauncher.TextOf(absolute));
        Assert.Equal("docs/a b", UriLauncher.TextOf(relative));
    }
}
