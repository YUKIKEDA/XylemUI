namespace XylemUI.Primitives.Tests;

// The built-in formatters (row B9, design §13.1, "組み込みの formatter"): each looks only at the text an edit put in, and the order a
// field runs them in decides what a paste leaves (design §13.1, "formatter の順"). It reads no font, so it runs on every OS.
public sealed class TextFormattersTests
{
    /// <summary>
    /// MaxLength cuts the text an edit puts in to the room the rest of the text leaves, by grapheme cluster, keeps the text outside the
    /// edit, and keeps an edit that fits or deletes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A MaxLength of 4.
    ///
    /// Steps:
    /// - Run it on "ab" with "c😀de" pasted at the end (the caret after it); on "abcd" with "x" typed between "a" and "b" (5
    ///   clusters); on "abcdef" (over the limit already) with the "f" deleted; on "ab" with "c" typed.
    ///
    /// Expected:
    /// - "abc😀" with the caret at its end (the emoji is one cluster); "abcd" with the caret at 1 (no room for the "x"); the deletion
    ///   as it is; "abc" as it is.
    /// </remarks>
    [Fact]
    public void MaxLength_CutsTheInsertedTextByCluster_AndKeepsTheRest()
    {
        TextFormatter limit = TextFormatters.MaxLength(4);

        TextEdit pasted = Run(limit, "ab", TextSelection.Collapsed(2), "abc😀de", TextSelection.Collapsed(7));
        TextEdit typed = Run(limit, "abcd", TextSelection.Collapsed(1), "axbcd", TextSelection.Collapsed(2));
        TextEdit deleted = Run(limit, "abcdef", TextSelection.Collapsed(6), "abcde", TextSelection.Collapsed(5));
        TextEdit fits = Run(limit, "ab", TextSelection.Collapsed(2), "abc", TextSelection.Collapsed(3));

        Assert.Equal(new TextEdit("abc😀", TextSelection.Collapsed(5)), pasted);
        Assert.Equal(new TextEdit("abcd", TextSelection.Collapsed(1)), typed);
        Assert.Equal(new TextEdit("abcde", TextSelection.Collapsed(5)), deleted);
        Assert.Equal(new TextEdit("abc", TextSelection.Collapsed(3)), fits);
    }

    /// <summary>
    /// Allow keeps the inserted characters its test passes and moves the selection back by those it drops before it; the text that
    /// was there is not tested.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Allow with a test of ASCII lowercase letters.
    ///
    /// Steps:
    /// - Run it on "X|Y" (the caret between them) with "a1b2" typed there, the caret after it.
    ///
    /// Expected:
    /// - "XabY" with the caret at 3: "1" and "2" dropped, "X" and "Y" kept though the test fails on them.
    /// </remarks>
    [Fact]
    public void Allow_DropsTheInsertedCharactersItFails_AndMovesTheSelectionBack()
    {
        TextFormatter letters = TextFormatters.Allow(static rune => rune.Value is >= 'a' and <= 'z');

        TextEdit result = Run(letters, "XY", TextSelection.Collapsed(1), "Xa1b2Y", TextSelection.Collapsed(5));

        Assert.Equal(new TextEdit("XabY", TextSelection.Collapsed(3)), result);
    }

    /// <summary>
    /// The inserted text is found at the edit, not past it: a character typed before the same character is the one tested.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Deny with a test of the digit 1.
    ///
    /// Steps:
    /// - Run it on "1" with the caret at 0 and "1" typed there (the value after is "11" with the caret at 1).
    ///
    /// Expected:
    /// - "1" with the caret at 0: the typed "1" is dropped, and the caret goes back before it.
    /// </remarks>
    [Fact]
    public void InsertedText_IsFoundAtTheEdit_NotPastIt()
    {
        TextFormatter noOnes = TextFormatters.Deny(static rune => rune.Value == '1');

        TextEdit result = Run(noOnes, "1", TextSelection.Collapsed(0), "11", TextSelection.Collapsed(1));

        Assert.Equal(new TextEdit("1", TextSelection.Collapsed(0)), result);
    }

    /// <summary>
    /// Deny drops the inserted characters its test passes, a character outside the Basic Multilingual Plane as one; a selection that
    /// holds the inserted text keeps its ends around what is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Deny with a test of the emoji 😀 (U+1F600).
    ///
    /// Steps:
    /// - Run it on "" with "a😀b" put in, selected from 0 to 4.
    ///
    /// Expected:
    /// - "ab" selected from 0 to 2.
    /// </remarks>
    [Fact]
    public void Deny_DropsTheInsertedCharactersItPasses()
    {
        TextFormatter noEmoji = TextFormatters.Deny(static rune => rune.Value == 0x1F600);

        TextEdit result = Run(noEmoji, string.Empty, TextSelection.Collapsed(0), "a😀b", new TextSelection(0, 4));

        Assert.Equal(new TextEdit("ab", new TextSelection(0, 2)), result);
    }

    /// <summary>
    /// DigitsOnly keeps the ASCII digits alone, as Flutter's <c>digitsOnly</c> (<c>[0-9]</c>): an Arabic-Indic digit is dropped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - DigitsOnly.
    ///
    /// Steps:
    /// - Run it on "" with "/0a٣9:" pasted, the caret at its end. '/' and ':' are the characters just before '0' and after '9'.
    ///
    /// Expected:
    /// - "09" with the caret at 2.
    /// </remarks>
    [Fact]
    public void DigitsOnly_KeepsTheAsciiDigits()
    {
        TextEdit result = Run(TextFormatters.DigitsOnly, string.Empty, TextSelection.Collapsed(0), "/0a٣9:", TextSelection.Collapsed(6));

        Assert.Equal(new TextEdit("09", TextSelection.Collapsed(2)), result);
    }

    /// <summary>
    /// The order decides a paste (design §13.1, "formatter の順"): DigitsOnly then MaxLength(6) turn a pasted "123-456" into
    /// "123456"; MaxLength first turns it into "12345".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty text.
    ///
    /// Steps:
    /// - Paste "123-456" through DigitsOnly then MaxLength(6); then through MaxLength(6) then DigitsOnly.
    ///
    /// Expected:
    /// - "123456"; "12345".
    /// </remarks>
    [Fact]
    public void Order_DigitsBeforeTheLimit_KeepsSixDigitsOfAPastedCode()
    {
        TextFormatter limit = TextFormatters.MaxLength(6);
        var before = new TextEdit(string.Empty, TextSelection.Collapsed(0));
        var pasted = new TextEdit("123-456", TextSelection.Collapsed(7));

        TextEdit digitsFirst = TextFormatters.DigitsOnly(in before, in pasted);
        digitsFirst = limit(in before, in digitsFirst);
        TextEdit limitFirst = limit(in before, in pasted);
        limitFirst = TextFormatters.DigitsOnly(in before, in limitFirst);

        Assert.Equal("123456", digitsFirst.Text);
        Assert.Equal("12345", limitFirst.Text);
    }

    /// <summary>
    /// The arguments are checked: a negative MaxLength, and a null test of Allow or Deny.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Call MaxLength(-1), Allow(null), and Deny(null).
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException, then ArgumentNullException twice.
    /// </remarks>
    [Fact]
    public void Arguments_AreChecked()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => TextFormatters.MaxLength(-1));
        _ = Assert.Throws<ArgumentNullException>(() => TextFormatters.Allow(null!));
        _ = Assert.Throws<ArgumentNullException>(() => TextFormatters.Deny(null!));
    }

    private static TextEdit Run(TextFormatter formatter, string before, TextSelection beforeSelection, string after, TextSelection afterSelection)
    {
        var old = new TextEdit(before, beforeSelection);
        var next = new TextEdit(after, afterSelection);
        return formatter(in old, in next);
    }
}
