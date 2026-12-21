namespace XylemUI.Primitives.Tests;

// The mask of a masked text box (row B9, design §13.1, "MaskedTextBox", questions 55 to 58 and 77): each row of the table of the
// mask's characters, the separators, the case, the escape, AsciiOnly, typing, Backspace and Delete, the paste, and the reasons a
// character is dropped for. It runs the mask as the field's formatter, which reads no font, so it runs on every OS.
public sealed class MaskPatternTests
{
    /// <summary>
    /// Each edit character of the mask takes the characters of its row of the table and drops the others for its reason; the
    /// required ones leave the text incomplete while empty and the optional ones do not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mask of one edit character, from the table (MaskedTextProvider.cs lines 2160 to 2340).
    ///
    /// Steps:
    /// - Type a character it takes into the empty text, then one it does not; read the texts, the rejections, and whether the empty
    ///   text is complete.
    ///
    /// Expected:
    /// - The character taken is the text; the other leaves the text empty with one rejection at position 0 for the reason of the
    ///   row; an empty text is complete only for an optional character.
    /// </remarks>
    /// <param name="mask">The mask.</param>
    /// <param name="taken">A character it takes.</param>
    /// <param name="dropped">A character it drops.</param>
    /// <param name="reason">The reason it drops it for, by its name.</param>
    /// <param name="required">Whether the position must be filled.</param>
    [Theory]
    [InlineData("0", "7", "x", "DigitExpected", true)]
    [InlineData("9", "7", "x", "DigitExpected", false)]
    [InlineData("#", "-", "x", "SignedDigitExpected", false)]
    [InlineData("#", "+", "x", "SignedDigitExpected", false)]
    [InlineData("L", "é", "7", "LetterExpected", true)]
    [InlineData("?", "b", "7", "LetterExpected", false)]
    [InlineData("&", "%", "​", "InvalidInput", true)]
    [InlineData("C", "%", "​", "InvalidInput", false)]
    [InlineData("A", "7", "-", "AlphanumericExpected", true)]
    [InlineData("a", "x", "-", "AlphanumericExpected", false)]
    public void Table_EachCharacter_TakesItsRowAndDropsTheRest(string mask, string taken, string dropped, string reason, bool required)
    {
        var rejections = new List<MaskRejection>();
        MaskPattern pattern = Parse(mask);

        TextEdit kept = Type(pattern, string.Empty, 0, taken, rejections.Add);
        int seen = rejections.Count;
        TextEdit refused = Type(pattern, string.Empty, 0, dropped, rejections.Add);

        Assert.Equal((taken, 0), (kept.Text, seen));
        Assert.Equal(new TextEdit(string.Empty, TextSelection.Collapsed(0)), refused);
        Assert.Equal([new MaskRejection(0, Enum.Parse<MaskRejectionReason>(reason))], rejections);
        Assert.Equal((!required, true), (pattern.IsComplete(string.Empty), pattern.IsComplete(taken)));
    }

    /// <summary>
    /// The mask's <c>.</c>, <c>,</c>, <c>:</c>, <c>/</c>, and <c>$</c> are the locale's decimal, group, time, and date separators and
    /// the currency's symbol; a separator of several characters is that many literal positions; any other character is a literal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The mask "$0.0,0:0/0-0" with the separators "," (decimal), "." (group), "h" (time), "-" (date), and "US$" (currency).
    ///
    /// Steps:
    /// - Read its prompt from the start and the text of the raw text "123456".
    ///
    /// Expected:
    /// - "US$_,_._h_-_-_" and "US$1,2.3h4-5-6".
    /// </remarks>
    [Fact]
    public void Separators_AreTheLocales_AndOtherCharactersAreLiterals()
    {
        MaskPattern pattern = MaskPattern.Parse("$0.0,0:0/0-0", new MaskSymbols(",", ".", "h", "-", "US$"), '_', false);

        Assert.Equal("US$_,_._h_-_-_", pattern.Ghost(0, false));
        Assert.Equal("US$1,2.3h4-5-6", pattern.FromRaw("123456"));
    }

    /// <summary>
    /// A locale's separators are its numbers' decimal and group separators, the first literal between two fields of its patterns of
    /// the hours and minutes and of the short date, and the symbol of the currency given, or <c>$</c> with none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The locales "en", "de", "fi", and "ja" of LC2.
    ///
    /// Steps:
    /// - Read the separators of "en" with no currency, "de" with EUR, "fi" with EUR, and "ja" with JPY.
    ///
    /// Expected:
    /// - "en": ".", ",", ":", "/", "$". "de": ",", ".", ":", ".", "€". "fi": ",", a no-break space, ".", ".", "€". "ja": ".", ",",
    ///   ":", "/", "￥".
    /// </remarks>
    [Fact]
    public void Separators_OfALocale_AreItsNumbersPatternsAndCurrency()
    {
        MaskSymbols en = Primitive.SymbolsOf(CldrLocales.En, null);
        MaskSymbols de = Primitive.SymbolsOf(CldrLocales.De, "EUR");
        MaskSymbols fi = Primitive.SymbolsOf(CldrLocales.Fi, "EUR");
        MaskSymbols ja = Primitive.SymbolsOf(CldrLocales.Ja, "JPY");

        Assert.Equal(new MaskSymbols(".", ",", ":", "/", "$"), en);
        Assert.Equal(new MaskSymbols(",", ".", ":", ".", "€"), de);
        Assert.Equal(new MaskSymbols(",", " ", ".", ".", "€"), fi);
        Assert.Equal(new MaskSymbols(".", ",", ":", "/", "￥"), ja);
    }

    /// <summary>
    /// <c>&gt;</c> writes the letters that follow in upper case, <c>&lt;</c> in lower case, and <c>|</c> as typed; <c>\</c> makes the
    /// next character a literal, even an edit character or a separator. None of them is a position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The masks "&gt;LL&lt;LL|LL" and "\0\/00".
    ///
    /// Steps:
    /// - Type "abCDeF" into the first; read the text and the positions. Type "0/12" into the second; read the text and its prompt.
    ///
    /// Expected:
    /// - "ABcdeF" and 6 positions; "0/12" (the typed "0" and "/" pass the literals) and "0/__".
    /// </remarks>
    [Fact]
    public void CaseAndEscape_ChangeTheLetters_AndMakeLiterals()
    {
        MaskPattern cased = Parse(">LL<LL|LL");
        MaskPattern escaped = Parse("\\0\\/00");

        TextEdit letters = Type(cased, string.Empty, 0, "abCDeF");
        TextEdit digits = Type(escaped, string.Empty, 0, "0/12");

        Assert.Equal(("ABcdeF", 6), (letters.Text, cased.Length));
        Assert.Equal(("0/12", "0/__"), (digits.Text, escaped.Ghost(0, false)));
    }

    /// <summary>
    /// The letters are Unicode's; with AsciiOnly, a letter, an alphanumeric, or any character outside ASCII is dropped as not ASCII.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The mask "LA&amp;", with and without AsciiOnly.
    ///
    /// Steps:
    /// - Type "éßü" into each; read the texts and the rejections.
    ///
    /// Expected:
    /// - Without: "éßü", no rejection. With: empty, AsciiExpected at 0 three times (each character tries the first position).
    /// </remarks>
    [Fact]
    public void AsciiOnly_DropsCharactersOutsideAscii()
    {
        var rejections = new List<MaskRejection>();

        TextEdit unicode = Type(Parse("LA&"), string.Empty, 0, "éßü", rejections.Add);
        int seen = rejections.Count;
        TextEdit ascii = Type(MaskPattern.Parse("LA&", MaskSymbols.Invariant, '_', true), string.Empty, 0, "éßü", rejections.Add);

        Assert.Equal(("éßü", 0), (unicode.Text, seen));
        Assert.Equal(string.Empty, ascii.Text);
        MaskRejection notAscii = new(0, MaskRejectionReason.AsciiExpected);
        Assert.Equal([notAscii, notAscii, notAscii], rejections);
    }

    /// <summary>
    /// A typed character goes to the first edit position from the caret and the caret goes after it; a character that is the next
    /// literal passes it; a character typed before filled positions moves them right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The mask "00/00/0000".
    ///
    /// Steps:
    /// - Type "1", "2", and "3" one at a time from the empty text; type "/" after "12"; type "9" at the start of "12/34".
    ///
    /// Expected:
    /// - "1" (caret 1), "12" (caret 2), "12/3" (caret 4: the "3" goes past the "/"); "12/" (caret 3); "91/23/4" (caret 1).
    /// </remarks>
    [Fact]
    public void Typing_FillsTheNextEditPosition_PassesALiteral_AndMovesTheRestRight()
    {
        MaskPattern pattern = Parse("00/00/0000");

        TextEdit one = Type(pattern, string.Empty, 0, "1");
        TextEdit two = Type(pattern, one.Text, one.Selection.Caret, "2");
        TextEdit three = Type(pattern, two.Text, two.Selection.Caret, "3");
        TextEdit slash = Type(pattern, "12", 2, "/");
        TextEdit inserted = Type(pattern, "12/34", 0, "9");

        Assert.Equal(new TextEdit("1", TextSelection.Collapsed(1)), one);
        Assert.Equal(new TextEdit("12", TextSelection.Collapsed(2)), two);
        Assert.Equal(new TextEdit("12/3", TextSelection.Collapsed(4)), three);
        Assert.Equal(new TextEdit("12/", TextSelection.Collapsed(3)), slash);
        Assert.Equal(new TextEdit("91/23/4", TextSelection.Collapsed(1)), inserted);
    }

    /// <summary>
    /// A typed character that would push a filled position past the end, or into a position that does not take it, is dropped, and
    /// the text and the caret stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The masks "00" and "0L".
    ///
    /// Steps:
    /// - Type "3" at the start of "12" in the first; type "3" at the start of "1a" in the second.
    ///
    /// Expected:
    /// - Each text as it was, the caret at 0; NoEditPosition at 2, then LetterExpected at 1 (the "1" moving into the letter).
    /// </remarks>
    [Fact]
    public void Typing_ThatPushesTheRestOut_IsDropped()
    {
        var rejections = new List<MaskRejection>();

        TextEdit full = Type(Parse("00"), "12", 0, "3", rejections.Add);
        TextEdit wrong = Type(Parse("0L"), "1a", 0, "3", rejections.Add);

        Assert.Equal(new TextEdit("12", TextSelection.Collapsed(0)), full);
        Assert.Equal(new TextEdit("1a", TextSelection.Collapsed(0)), wrong);
        Assert.Equal(
            [new MaskRejection(2, MaskRejectionReason.NoEditPosition), new MaskRejection(1, MaskRejectionReason.LetterExpected)],
            rejections
        );
    }

    /// <summary>
    /// Backspace and Delete over a literal move the caret only: Backspace to before it, Delete past it. Over a filled position they
    /// take its character out and move the filled positions after it left; one they cannot move into a position that takes it
    /// refuses the edit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The masks "00/00" and "00LL".
    ///
    /// Steps:
    /// - In "12/3", Backspace with the caret at 3 and Delete with the caret at 2. In "12/34", Backspace with the caret at 2. In "12ab",
    ///   Delete with the caret at 0.
    ///
    /// Expected:
    /// - "12/3" with the caret at 2, and at 3; "13/4" with the caret at 1; "12ab" with the caret at 0 and DigitExpected at 1.
    /// </remarks>
    [Fact]
    public void BackspaceAndDelete_OverALiteral_MoveTheCaret_AndOverACharacterMoveTheRestLeft()
    {
        MaskPattern date = Parse("00/00");
        var rejections = new List<MaskRejection>();

        TextEdit back = Remove(date, "12/3", new TextSelection(2, 3), TextSelection.Collapsed(3));
        TextEdit forward = Remove(date, "12/3", new TextSelection(2, 3), TextSelection.Collapsed(2));
        TextEdit shifted = Remove(date, "12/34", new TextSelection(1, 2), TextSelection.Collapsed(2));
        TextEdit refused = Remove(Parse("00LL"), "12ab", new TextSelection(0, 1), TextSelection.Collapsed(0), rejections.Add);

        Assert.Equal(new TextEdit("12/3", TextSelection.Collapsed(2)), back);
        Assert.Equal(new TextEdit("12/3", TextSelection.Collapsed(3)), forward);
        Assert.Equal(new TextEdit("13/4", TextSelection.Collapsed(1)), shifted);
        Assert.Equal(new TextEdit("12ab", TextSelection.Collapsed(0)), refused);
        Assert.Equal([new MaskRejection(1, MaskRejectionReason.DigitExpected)], rejections);
    }

    /// <summary>
    /// A paste passes one character at a time: the literals, the spaces, and the prompt character pass, a character no position
    /// takes is skipped and told, and the rest goes on; characters past the last edit position are told with no edit position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The masks "000-0000-0000" and "9999".
    ///
    /// Steps:
    /// - Paste "090-1234-5678" and "09012345678" into the empty first; paste "1a_2bc34" into the empty second.
    ///
    /// Expected:
    /// - "090-1234-5678" both times, no rejection; "1 23" with the caret at its end (the "_" leaves position 1 empty), with
    ///   DigitExpected at 1 for "a", at 3 for "b" and for "c", and NoEditPosition at 4 for "4".
    /// </remarks>
    [Fact]
    public void Paste_PassesEachCharacter_AndTellsEachOneDropped()
    {
        MaskPattern phone = Parse("000-0000-0000");
        var rejections = new List<MaskRejection>();

        TextEdit formatted = Type(phone, string.Empty, 0, "090-1234-5678", rejections.Add);
        TextEdit bare = Type(phone, string.Empty, 0, "09012345678", rejections.Add);
        int seen = rejections.Count;
        TextEdit mixed = Type(Parse("9999"), string.Empty, 0, "1a_2bc34", rejections.Add);

        Assert.Equal(("090-1234-5678", "090-1234-5678", 0), (formatted.Text, bare.Text, seen));
        Assert.Equal(new TextEdit("1 23", TextSelection.Collapsed(4)), mixed);
        Assert.Equal(
            [
                new MaskRejection(1, MaskRejectionReason.DigitExpected),
                new MaskRejection(3, MaskRejectionReason.DigitExpected),
                new MaskRejection(3, MaskRejectionReason.DigitExpected),
                new MaskRejection(4, MaskRejectionReason.NoEditPosition),
            ],
            rejections
        );
    }

    /// <summary>
    /// The raw text is the edit positions' characters up to the last filled one, a space for each empty one below it; the formatted
    /// text keeps the literals; neither holds the prompt. The text of a raw text drops what its position does not take.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The mask "(999) 000".
    ///
    /// Steps:
    /// - Read the text of the raw text "1 3x45"; read its raw text, its formatted text, whether it is complete, and the prompt from
    ///   the position it ends at, shown and hidden.
    ///
    /// Expected:
    /// - "(1 3) 45", "1 345", "(1 3) 45", false, "_" and " ".
    /// </remarks>
    [Fact]
    public void RawAndFormatted_HoldTheFilledPositions_AndNoPrompt()
    {
        MaskPattern pattern = Parse("(999) 000");

        string text = pattern.FromRaw("1 3x45");

        Assert.Equal("(1 3) 45", text);
        Assert.Equal(("1 345", "(1 3) 45", false), (pattern.RawOf(text), pattern.FormattedOf(text), pattern.IsComplete(text)));
        Assert.Equal(("_", " "), (pattern.Ghost(pattern.CoveredBy(text), false), pattern.Ghost(pattern.CoveredBy(text), true)));
    }

    private static MaskPattern Parse(string mask) => MaskPattern.Parse(mask, MaskSymbols.Invariant, '_', false);

    // Puts text in at a caret, as a keystroke or a paste does, and runs the mask on it.
    private static TextEdit Type(MaskPattern pattern, string text, int caret, string typed, Action<MaskRejection>? rejected = null)
    {
        var before = new TextEdit(text, TextSelection.Collapsed(caret));
        var after = new TextEdit(text.Insert(caret, typed), TextSelection.Collapsed(caret + typed.Length));
        return pattern.Edit(in before, in after, rejected);
    }

    // Takes a range out, as Backspace (the caret after it) or Delete (the caret before it) does, and runs the mask on it.
    private static TextEdit Remove(MaskPattern pattern, string text, TextSelection range, TextSelection caret, Action<MaskRejection>? rejected = null)
    {
        var before = new TextEdit(text, caret);
        var after = new TextEdit(text.Remove(range.Start, range.End - range.Start), TextSelection.Collapsed(range.Start));
        return pattern.Edit(in before, in after, rejected);
    }
}
