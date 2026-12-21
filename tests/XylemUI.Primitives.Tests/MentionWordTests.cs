namespace XylemUI.Primitives.Tests;

// The default rule that finds the word of a @ field (row B9, design §13.1, "文字の入力の組", "語の見つけ方"): where a word starts, where
// it ends, and that an atomic range bounds it. It reads no font, so it runs on every OS.
public sealed class MentionWordTests
{
    private static readonly char[] At = ['@'];

    /// <summary>
    /// A trigger starts a word at the start of the text, after a white space, and after each of the three opening brackets, and the
    /// word runs to the next white space, past the caret.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trigger "@" and no atomic range.
    ///
    /// Steps:
    /// - Find the word in "@ya" at 3; in "hi @ya there" at 5; in "(@ya" at 4; in "[@ya" at 4; in "{@ya" at 4; in "a\n@ya" at 5; in
    ///   "@yamada" at 2 (inside the word).
    ///
    /// Expected:
    /// - 0 to 3; 3 to 6; 1 to 4 three times; 2 to 5; 0 to 7.
    /// </remarks>
    [Fact]
    public void Trigger_StartsAWord_AtTheStartAfterASpaceOrABracket()
    {
        Assert.Equal(new TextSelection(0, 3), Find("@ya", 3));
        Assert.Equal(new TextSelection(3, 6), Find("hi @ya there", 5));
        Assert.Equal(new TextSelection(1, 4), Find("(@ya", 4));
        Assert.Equal(new TextSelection(1, 4), Find("[@ya", 4));
        Assert.Equal(new TextSelection(1, 4), Find("{@ya", 4));
        Assert.Equal(new TextSelection(2, 5), Find("a\n@ya", 5));
        Assert.Equal(new TextSelection(0, 7), Find("@yamada", 2));
    }

    /// <summary>
    /// No word starts at a trigger after another character, at one a white space follows, or before the caret's word; a lone trigger
    /// at the end starts one; the caret before the trigger is in no word.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trigger "@" and no atomic range.
    ///
    /// Steps:
    /// - Find the word in "mail@ya" at 7; "@ ya" at 4; "@ya bo" at 6; "hi @" at 4; "@ya" at 0; "" at 0.
    ///
    /// Expected:
    /// - None; none; none; 3 to 4; none; none.
    /// </remarks>
    [Fact]
    public void NoWord_WithoutABoundary_OrWithASpaceAfter()
    {
        Assert.Null(Find("mail@ya", 7));
        Assert.Null(Find("@ ya", 4));
        Assert.Null(Find("@ya bo", 6));
        Assert.Equal(new TextSelection(3, 4), Find("hi @", 4));
        Assert.Null(Find("@ya", 0));
        Assert.Null(Find(string.Empty, 0));
    }

    /// <summary>
    /// Of two triggers in the caret's run, the rightmost with a boundary starts the word; the triggers given replace "@".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The triggers "@" and "#", then "#" alone.
    ///
    /// Steps:
    /// - With both, find the word in "(@a(#b" at 6. With "#" alone, find it in "@ya" at 3 and in "#tag" at 4.
    ///
    /// Expected:
    /// - 4 to 6; none; 0 to 4.
    /// </remarks>
    [Fact]
    public void RightmostTrigger_StartsTheWord_OfTheTriggersGiven()
    {
        Assert.Equal(new TextSelection(4, 6), MentionWord.Find("(@a(#b", 6, ['@', '#'], []));
        Assert.Null(MentionWord.Find("@ya", 3, ['#'], []));
        Assert.Equal(new TextSelection(0, 4), MentionWord.Find("#tag", 4, ['#'], []));
    }

    /// <summary>
    /// An atomic range bounds a word as a white space does: a trigger inside one starts none, and a word stops at one after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trigger "@"; "@yamada" as an atomic range at 0 to 7 of "@yamadax" and of "@b@yamada".
    ///
    /// Steps:
    /// - Find the word in "@yamadax" at 8 (the range at 0 to 7); in "@yamada" at 7 (the range at 0 to 7); in "@b@yamada" at 2 (the
    ///   range at 2 to 9).
    ///
    /// Expected:
    /// - None; none; 0 to 2.
    /// </remarks>
    [Fact]
    public void AtomicRange_BoundsAWord()
    {
        Assert.Null(MentionWord.Find("@yamadax", 8, At, [new AtomicRange(0, 7, null)]));
        Assert.Null(MentionWord.Find("@yamada", 7, At, [new AtomicRange(0, 7, null)]));
        Assert.Equal(new TextSelection(0, 2), MentionWord.Find("@b@yamada", 2, At, [new AtomicRange(2, 7, null)]));
    }

    private static TextSelection? Find(string text, int caret) => MentionWord.Find(text, caret, At, []);
}
