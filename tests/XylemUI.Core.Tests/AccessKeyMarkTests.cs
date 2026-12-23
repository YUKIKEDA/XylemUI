namespace XylemUI.Tests;

/// <summary>
/// The access key mark of a text (design §13.1, "How an access key is written", "The app's menu as data"), read for the window,
/// a Win32 menu, and the macOS menu.
/// </summary>
public sealed class AccessKeyMarkTests
{
    /// <summary>
    /// The text is shown without the mark, its key found after the first single <c>_</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts with a key, with <c>__</c>, with a key after <c>__</c>, with a Japanese key, with a <c>_</c> at the end, and none.
    ///
    /// Steps:
    /// - Read each text.
    ///
    /// Expected:
    /// - The text shown and the key's index: ("File", 0), ("a_b", -1), ("a_bc", 3), ("ファイル(F)", 5), ("end_", -1), ("plain", -1).
    /// </remarks>
    [Fact]
    public void Read_ShowsTheTextWithoutTheMark_AndFindsTheKey()
    {
        (string, int) Read(string text) => (AccessKeyMark.Read(text, out int at), at);

        Assert.Equal(
            [("File", 0), ("a_b", -1), ("a_bc", 3), ("ファイル(F)", 5), ("end_", -1), ("plain", -1)],
            [Read("_File"), Read("a__b"), Read("a__b_c"), Read("ファイル(_F)"), Read("end_"), Read("plain")]
        );
    }

    /// <summary>
    /// A Win32 menu's text has <c>&amp;</c> before the key and each <c>&amp;</c> of the text doubled; the macOS menu's has no mark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A title with both <c>_</c> and <c>&amp;</c>, one with <c>__</c>, and a Japanese one.
    ///
    /// Steps:
    /// - Write each for a Win32 menu, and with the mark removed.
    ///
    /// Expected:
    /// - Win32: "&amp;Save &amp;&amp; Exit", "a_b", "ファイル(&amp;F)". Removed: "Save &amp; Exit", "a_b", "ファイル(F)".
    /// </remarks>
    [Fact]
    public void Win32AndMacTexts_WriteTheKeyEachTheirWay()
    {
        string[] titles = ["_Save & Exit", "a__b", "ファイル(_F)"];

        Assert.Equal(["&Save && Exit", "a_b", "ファイル(&F)"], titles.Select(AccessKeyMark.ToWin32));
        Assert.Equal(["Save & Exit", "a_b", "ファイル(F)"], titles.Select(AccessKeyMark.Remove));
    }

    /// <summary>
    /// The title an action entry takes from its action has no key: its <c>_</c> stays as it is in every form.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An action entry with no title, whose action type has no registered name and a <c>_</c> in its type name; and one with
    ///   the title "_Open".
    ///
    /// Steps:
    /// - Read each entry's marked title, for Win32 and with the mark removed.
    ///
    /// Expected:
    /// - The first is "Under_Score" in both; the second is "&amp;Open" and "Open".
    /// </remarks>
    [Fact]
    public void TitleTakenFromTheAction_HasNoKey()
    {
        var taken = new AppMenuAction(new Under_Score());
        var written = new AppMenuAction(new Under_Score()) { Title = () => "_Open" };

        Assert.Equal(
            ["Under_Score", "Under_Score", "&Open", "Open"],
            [
                AccessKeyMark.ToWin32(taken.MarkedTitle()),
                AccessKeyMark.Remove(taken.MarkedTitle()),
                AccessKeyMark.ToWin32(written.MarkedTitle()),
                AccessKeyMark.Remove(written.MarkedTitle()),
            ]
        );
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming",
        "CA1707:Identifiers should not contain underscores",
        Justification = "The name shows that a title taken from the action keeps its underscore."
    )]
    private sealed class Under_Score : IAction;
}
