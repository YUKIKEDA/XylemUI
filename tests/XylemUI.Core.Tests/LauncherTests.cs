namespace XylemUI.Core.Tests;

// The checks every launcher asks first, of a URI (row PL2, design §6.0, "URI を開く口", question 4) and of a path (row PL3,
// "ファイルを開く口と選んで示す口", question 2), and the text assistive technology reads as a link's URI.
public sealed class LauncherTests
{
    /// <summary>
    /// A launcher takes a path that is fully qualified on Windows, a UNC path and the device paths included, and refuses a relative
    /// path, a path from the current drive's root, a path relative to a drive's current folder, the empty string, and a URI's text
    /// (design §6.0, "ファイルを開く口と選んで示す口", question 2, and its edge cases). A separator at the end and <c>/</c> as the
    /// separator pass, for the OS to read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows; the path of the case.
    ///
    /// Steps:
    /// - Ask <see cref="Launcher.AcceptsPath"/>.
    ///
    /// Expected:
    /// - The answer of the case.
    /// </remarks>
    /// <param name="path">The path.</param>
    /// <param name="expected">Whether the launcher takes it.</param>
    [Theory]
    [InlineData(@"C:\x\y.txt", true)]
    [InlineData(@"\\server\share\y.txt", true)]
    [InlineData(@"C:\x\", true)]
    [InlineData("C:/x/y.txt", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"\\?\C:\x\y.txt", true)]
    [InlineData(@"\\.\C:\x\y.txt", true)]
    [InlineData(@"docs\y.txt", false)]
    [InlineData(@"\x\y.txt", false)]
    [InlineData("C:foo", false)]
    [InlineData("", false)]
    [InlineData("https://example.com", false)]
    [InlineData("shell:Downloads", false)]
    public void AcceptsPath_OnWindows_TakesFullyQualifiedPathsOnly(string path, bool expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The paths of Windows are read on Windows.");
        Assert.Equal(expected, Launcher.AcceptsPath(path));
    }

    /// <summary>
    /// On macOS and Linux a launcher takes a path from the root and refuses every other, a Windows drive path included, since the
    /// check is the OS's own reading of a fully qualified path (design §6.0, "ファイルを開く口と選んで示す口", question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - macOS or Linux; the path of the case.
    ///
    /// Steps:
    /// - Ask <see cref="Launcher.AcceptsPath"/>.
    ///
    /// Expected:
    /// - The answer of the case.
    /// </remarks>
    /// <param name="path">The path.</param>
    /// <param name="expected">Whether the launcher takes it.</param>
    [Theory]
    [InlineData("/home/me/y.txt", true)]
    [InlineData("/home/me/", true)]
    [InlineData("docs/y.txt", false)]
    [InlineData(@"C:\x\y.txt", false)]
    [InlineData("", false)]
    [InlineData("https://example.com", false)]
    public void AcceptsPath_OnMacOsAndLinux_TakesPathsFromTheRootOnly(string path, bool expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The paths of macOS and Linux are read there.");
        Assert.Equal(expected, Launcher.AcceptsPath(path));
    }

    /// <summary>
    /// A launcher refuses a fully qualified path that holds a NUL, wherever it stands: the OS reads a path up to its first NUL, so
    /// the path would open another item than the one the app named (PR #1102's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A path that is fully qualified on the OS the test runs on, with a NUL inside it, at its end, or after its root.
    ///
    /// Steps:
    /// - Ask <see cref="Launcher.AcceptsPath"/>; ask it of the same path with the NUL taken out.
    ///
    /// Expected:
    /// - The first is refused; the second is taken.
    /// </remarks>
    /// <param name="windowsPath">The path on Windows.</param>
    /// <param name="unixPath">The path on macOS and Linux.</param>
    [Theory]
    [InlineData("C:\\a\0b", "/a\0b")]
    [InlineData("C:\\a\\b\0", "/a/b\0")]
    [InlineData("C:\\\0a", "/\0a")]
    public void AcceptsPath_WithANul_Refuses(string windowsPath, string unixPath)
    {
        string path = OperatingSystem.IsWindows() ? windowsPath : unixPath;

        Assert.False(Launcher.AcceptsPath(path));
        Assert.True(Launcher.AcceptsPath(path.Replace("\0", string.Empty, StringComparison.Ordinal)));
    }

    /// <summary>
    /// A null path is no path to refuse: the check throws, as each launcher's method does before it (design §6.0,
    /// "ファイルを開く口と選んで示す口", "結果").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Ask <see cref="Launcher.AcceptsPath"/> of null.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/>.
    /// </remarks>
    [Fact]
    public void AcceptsPath_Null_Throws() => _ = Assert.Throws<ArgumentNullException>(() => Launcher.AcceptsPath(null!));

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
    /// - Ask <see cref="Launcher.Accepts"/>.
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
        Assert.Equal(expected, Launcher.Accepts(new Uri(text, kind)));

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
    /// - Read <see cref="Launcher.TextOf"/> of each, twice.
    ///
    /// Expected:
    /// - The absolute URI's <see cref="Uri.AbsoluteUri"/>, the same string both times; the relative URI's text as written.
    /// </remarks>
    [Fact]
    public void TextOf_IsTheAbsoluteUri_OrTheRelativeText()
    {
        var absolute = new Uri("HTTPS://Example.COM/a b");
        var relative = new Uri("docs/a b", UriKind.Relative);

        string first = Launcher.TextOf(absolute);

        Assert.Equal("https://example.com/a%20b", first);
        Assert.Same(first, Launcher.TextOf(absolute));
        Assert.Equal("docs/a b", Launcher.TextOf(relative));
    }

    /// <summary>
    /// A NUL in a URI's text reaches no launcher as a NUL: <see cref="Uri"/> escapes it in the absolute URI that the host gives the
    /// OS, so the URI's check needs none of the path's NUL check (PR #1102's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text of an https URI with a NUL in its path.
    ///
    /// Steps:
    /// - Make an absolute URI of it; ask <see cref="Launcher.Accepts"/>; read <see cref="Uri.AbsoluteUri"/>.
    ///
    /// Expected:
    /// - It is taken, and its absolute URI holds <c>%00</c> and no NUL.
    /// </remarks>
    [Fact]
    public void Accepts_AUriWithANul_GivesTheOsItEscaped()
    {
        var uri = new Uri("https://example.com/a\0b");

        Assert.True(Launcher.Accepts(uri));
        Assert.Equal("https://example.com/a%00b", uri.AbsoluteUri);
    }
}
