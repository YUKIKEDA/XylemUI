using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The window of samples/BidiText, run headless with the sample's root function, with the keys of the NVDA tests (SampleSpeechTests)
/// and of the check with Narrator, so that a change that moves the caret otherwise fails here and not only in CI's run with NVDA.
/// </summary>
public sealed class BidiTextSampleTests
{
    /// <summary>
    /// The arrow keys, Ctrl with them, Home, End, and Down put the caret before the character that a screen reader is then to say, in
    /// each of the four fields.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function in a window of 560 by 480, in English.
    ///
    /// Steps:
    /// - Tab to each field and press the keys of the lists below; after each, read the text from the caret on.
    ///
    /// Expected:
    /// - Each field has its label as its name.
    /// - In the text that runs left to right, Right goes to the next character of the text, also among the Hebrew letters; in the
    ///   Hebrew one, Left does. Down goes to the next line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_WalkedWithTheKeys_PutsTheCaretBeforeTheNextCharacter()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            BidiText.BidiTextApp.Root,
            new HeadlessOptions
            {
                SupportedLocales = [CldrLocales.En],
                Width = 560,
                Height = 480,
            }
        );
        _ = app.PumpAndSettle();

        void Press(Key key, string rest, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            Handle<UiNode> field = app.Tree.MainWindow.Focus.Focused;
            TextRuns runs = app.AccessibilityTree().Find(field)!.TextRuns!.Builder;
            string text = string.Concat(Enumerable.Range(0, runs.Count).Select(run => System.Text.Encoding.UTF8.GetString(runs.Value(runs[run]))));
            int caret = app.Tree.TextInputClientOf(field)!.ShownSelection.Caret;
            Assert.StartsWith(rest, text[caret..], StringComparison.Ordinal);
            Assert.True(rest.Length > 0 || caret == text.Length);
        }

        string? Name() => app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).Name;

        // Mixed
        Press(Key.Tab, string.Empty);
        Assert.Equal("Mixed", Name());
        Press(Key.Home, "ab \u05E9");
        Press(Key.Right, "b ");
        Press(Key.Right, " \u05E9");
        Press(Key.Right, "\u05E9\u05DC");
        Press(Key.Right, "\u05DC\u05D5");
        Press(Key.Right, " 12", KeyModifiers.Control);
        Press(Key.Right, " cd", KeyModifiers.Control);
        Press(Key.End, string.Empty);
        Press(Key.Left, "d");

        // Hebrew
        Press(Key.Tab, string.Empty);
        Assert.Equal("Hebrew", Name());
        Press(Key.Home, "\u05E9\u05DC");
        Press(Key.Left, "\u05DC\u05D5");
        Press(Key.Left, "\u05D5\u05DD");
        Press(Key.Right, "\u05DC\u05D5");
        Press(Key.Left, " \u05E2", KeyModifiers.Control);
        Press(Key.Left, " \u05E9", KeyModifiers.Control);

        // Lines
        Press(Key.Tab, string.Empty);
        Assert.Equal("Lines", Name());
        Press(Key.Home, "first line\n", KeyModifiers.Control);
        Press(Key.Down, "12\n");
        Press(Key.Home, "\u05E2\u05D5\u05DC\u05DD \u05E9");
        Press(Key.Left, "\u05D5\u05DC\u05DD");

        // Source
        Press(Key.Tab, "first line\n");
        Assert.Equal("Source", Name());
        Press(Key.Down, "int x; // \u05E9");
        Press(Key.End, "\nend");
        Press(Key.Left, "2\n");
        Press(Key.Left, "12\n");
        Press(Key.Left, " 12\n");
        Press(Key.Left, "\u05DD 12");
        Press(Key.Left, "\u05D5\u05DD 12");
        Press(Key.Home, "int");
        Press(Key.Down, "end");
    }
}
