namespace XylemUI.DevToolsScreenTests;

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
        Assert.Empty(batch.Started);
        Assert.Empty(missing.Started);

        var broken = new ScreenApp.FakeEditors { Chosen = "Code.exe", Starts = false };
        Assert.Equal("The editor \"Code.exe\" did not start.", EditorLauncher.Open(broken, File, 1));
    }

    /// <summary>
    /// The line that Windows gives a program holds each argument whole; what would end its quotation marks early is not started.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Arguments with blanks and an ampersand, with a quotation mark, and with a backslash at the end.
    ///
    /// Steps:
    /// - Write the line of each.
    ///
    /// Expected:
    /// - Each part in quotation marks; no line for the other two.
    /// </remarks>
    [Fact]
    public void CommandLine_KeepsTheArgumentsWhole()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The line is Windows' own.");
        Assert.Equal("\"Code.exe\" \"-g\" \"" + File + ":41\"", WindowsPrograms.CommandLineOf("Code.exe", ["-g", File + ":41"]));
        Assert.Null(WindowsPrograms.CommandLineOf("Code.exe", ["a\" & calc.exe"]));
        Assert.Null(WindowsPrograms.CommandLineOf("Code.exe", ["C:\\folder\\"]));
    }

    /// <summary>
    /// The programs of the machine: this test's own is found among those that run, by its name without the extension.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The process of this test.
    ///
    /// Steps:
    /// - Look for its name, and for one that nothing has.
    ///
    /// Expected:
    /// - Its path is in the first answer; the second is empty.
    /// </remarks>
    [Fact]
    public void Running_FindsAProgramByItsName()
    {
        string path = Environment.ProcessPath!;
        var programs = new EditorPrograms();

        Assert.Contains(path, programs.Running(Path.GetFileNameWithoutExtension(path)), StringComparer.OrdinalIgnoreCase);
        Assert.Empty(programs.Running("no-program-has-this-name"));
        Assert.False(programs.Start("no-program-has-this-name.exe", []));
    }
}
