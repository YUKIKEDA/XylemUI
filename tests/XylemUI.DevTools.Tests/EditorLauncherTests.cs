namespace XylemUI.DevToolsTests;

// Which editor opens a line, and what it is given (design §12.6, "作った場所を押した時").
public sealed class EditorLauncherTests
{
    private const string File = @"C:\My code & more\Views\Editor.cs";

    /// <summary>
    /// The editor of the environment variable gets the file and the line in the way it reads them, each argument whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A file whose path has blanks and an ampersand; the variable names the program; Visual Studio runs too.
    ///
    /// Steps:
    /// - Open line 41.
    ///
    /// Expected:
    /// - That program alone is started, with the arguments below, joined here by "|"; a program whose way is not known gets the file alone.
    /// </remarks>
    /// <param name="program">The variable's value.</param>
    /// <param name="arguments">The arguments.</param>
    [Theory]
    [InlineData("Code.exe", "-r|-g|" + File + ":41")]
    [InlineData("Code - Insiders.exe", "-r|-g|" + File + ":41")]
    [InlineData("devenv", "/Edit|" + File + "|/Command|Edit.GoTo 41")]
    [InlineData("rider64.exe", "--line|41|" + File)]
    [InlineData("notepad.exe", File)]
    public void Chosen_GetsTheFileAndTheLine(string program, string arguments)
    {
        var editors = new ScreenApp.FakeEditors { Chosen = program, Programs = { ["devenv"] = "devenv.exe" } };

        Assert.Null(EditorLauncher.Open(editors, File, 41));

        (string started, IReadOnlyList<string> given) = Assert.Single(editors.Started);
        Assert.Equal(program, started);
        Assert.Equal(arguments, string.Join('|', given));
    }

    /// <summary>
    /// Without the variable, the first editor of the list that runs is taken; one that does not start leaves the next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Visual Studio Code and Rider run; then none does; then both run and start nothing.
    ///
    /// Steps:
    /// - Open a line in each case.
    ///
    /// Expected:
    /// - Code gets it; then the sentence that no editor runs; then the same, after both were tried.
    /// </remarks>
    [Fact]
    public void NoVariable_TakesARunningEditor()
    {
        var editors = new ScreenApp.FakeEditors { Programs = { ["rider64"] = "rider64.exe", ["Code"] = "Code.exe" } };

        Assert.Null(EditorLauncher.Open(editors, File, 1));
        Assert.Equal("Code.exe", Assert.Single(editors.Started).Program);
        Assert.Equal("No editor is running.", EditorLauncher.Open(new ScreenApp.FakeEditors(), File, 1));

        editors.Started.Clear();
        editors.Starts = false;
        Assert.Equal("No editor is running.", EditorLauncher.Open(editors, File, 1));
        Assert.Equal(["Code.exe", "rider64.exe"], editors.Started.Select(start => start.Program));
    }

    /// <summary>
    /// What cannot be opened safely or at all says why.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The variable names a batch file, which Windows runs by the shell; the file is not there; the program does not start.
    ///
    /// Steps:
    /// - Open a line in each case.
    ///
    /// Expected:
    /// - A sentence for each; the first two start nothing.
    /// </remarks>
    [Fact]
    public void WhatCannotBeOpened_SaysWhy()
    {
        var batch = new ScreenApp.FakeEditors { Chosen = @"C:\bin\code.CMD" };
        Assert.Equal("XYLEMUI_DEVTOOLS_EDITOR names a batch file; it takes the editor's .exe.", EditorLauncher.Open(batch, File, 1));
        var missing = new ScreenApp.FakeEditors { Chosen = "Code.exe", HasFiles = false };
        Assert.Equal("The file is not on this machine.", EditorLauncher.Open(missing, File, 1));
        Assert.Empty([.. batch.Started, .. missing.Started]);

        var broken = new ScreenApp.FakeEditors { Chosen = "Code.exe", Starts = false };
        Assert.Equal("The editor \"Code.exe\" did not start.", EditorLauncher.Open(broken, File, 1));
    }
}
