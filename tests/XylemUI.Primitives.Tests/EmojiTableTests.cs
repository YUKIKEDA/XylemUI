namespace XylemUI.Primitives.Tests;

// The table of the emoji and their English names that tools/EmojiTableGen wrote (row B8, design §13.1, "絵文字の選択"): the indices,
// the groups, the skin tones, and the names, read without a parse.
public sealed class EmojiTableTests
{
    /// <summary>
    /// Every emoji of the table, with no skin tone and with each it takes, is found again by its string, and fits the longest length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The generated table.
    ///
    /// Steps:
    /// - For each emoji and each of its skin tones, make the string and find it.
    ///
    /// Expected:
    /// - The emoji and the tone it was made from, and at most MaxLength characters.
    /// </remarks>
    [Fact]
    public void TryFind_FindsEachEmojiByItsString()
    {
        for (int index = 0; index < EmojiTable.Count; index++)
        {
            int tones = EmojiTable.TonesOf(index) == EmojiTones.None ? 0 : EmojiTable.ToneCount;
            for (int tone = 0; tone <= tones; tone++)
            {
                string text = EmojiTable.TextOf(index, tone);

                Assert.True(EmojiTable.TryFind(text, out int foundIndex, out int foundTone), text);
                Assert.Equal((index, tone), (foundIndex, foundTone));
                Assert.InRange(text.Length, 1, EmojiTable.MaxLength);
            }
        }
    }

    /// <summary>
    /// The skin tone goes where Unicode's file has it: after the first scalar, in the place of a variation selector there, and also
    /// at the end of two people.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The generated table.
    ///
    /// Steps:
    /// - Find the emoji; make its string with the medium skin tone, the third.
    ///
    /// Expected:
    /// - U+1F3FD after the hand; after the victory hand, whose U+FE0F goes; after the first woman's scalar; after both men of the
    ///   couple.
    /// </remarks>
    /// <param name="emoji">The emoji without a tone.</param>
    /// <param name="toned">The emoji with the tone.</param>
    [Theory]
    [InlineData("\U0001F44B", "\U0001F44B\U0001F3FD")]
    [InlineData("\u270C\uFE0F", "\u270C\U0001F3FD")]
    [InlineData("\U0001F469\u200D\U0001F4BB", "\U0001F469\U0001F3FD\u200D\U0001F4BB")]
    [InlineData("\U0001F468\u200D\u2764\uFE0F\u200D\U0001F468", "\U0001F468\U0001F3FD\u200D\u2764\uFE0F\u200D\U0001F468\U0001F3FD")]
    public void TextOf_PutsTheSkinToneInItsPlace(string emoji, string toned)
    {
        Assert.True(EmojiTable.TryFind(emoji, out int index, out _));

        Assert.Equal(toned, EmojiTable.TextOf(index, 3));
    }

    /// <summary>
    /// The groups are eight, the file's first two in one (Issue #1324), and each has the heading of its emoji.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The generated table and the English names.
    ///
    /// Steps:
    /// - Find the emoji; read the heading of its group.
    ///
    /// Expected:
    /// - The face and the hand under Smileys &amp; People, the others under theirs.
    /// </remarks>
    /// <param name="emoji">The emoji.</param>
    /// <param name="heading">The heading of its group.</param>
    [Theory]
    [InlineData("\U0001F600", "Smileys & People")]
    [InlineData("\U0001F44B", "Smileys & People")]
    [InlineData("\U0001F435", "Animals & Nature")]
    [InlineData("\U0001F347", "Food & Drink")]
    [InlineData("\U0001F30D", "Travel & Places")]
    [InlineData("\U0001F383", "Activities")]
    [InlineData("\U0001F453", "Objects")]
    [InlineData("\U0001F3E7", "Symbols")]
    [InlineData("\U0001F3C1", "Flags")]
    public void GroupOf_HasTheHeadingOfTheEmoji(string emoji, string heading)
    {
        Assert.True(EmojiTable.TryFind(emoji, out int index, out _));

        Assert.Equal((8, heading), (EmojiTable.GroupCount, EmojiNamesEn.Instance.GroupNameOf(EmojiTable.GroupOf(index))));
    }

    /// <summary>
    /// A string that is no emoji of the table is not found: a letter, an emoji with two skin tones, and nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The generated table.
    ///
    /// Steps:
    /// - Find the string.
    ///
    /// Expected:
    /// - Not found, the index -1 and no tone.
    /// </remarks>
    /// <param name="text">The string.</param>
    [Theory]
    [InlineData("a")]
    [InlineData("")]
    [InlineData("\U0001F600\U0001F3FD")]
    [InlineData("\U0001F469\U0001F3FB\u200D\U0001F91D\u200D\U0001F469\U0001F3FD")]
    public void TryFind_RefusesOthers(string text)
    {
        Assert.False(EmojiTable.TryFind(text, out int index, out int tone));
        Assert.Equal((-1, 0), (index, tone));
    }

    /// <summary>
    /// An emoji's name is CLDR's, with the skin tone's after it, and the string is made once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The English names.
    ///
    /// Steps:
    /// - Read the names of the waving hand with no tone and with the first; read the second again.
    ///
    /// Expected:
    /// - "waving hand" and "waving hand: light skin tone"; the same object.
    /// </remarks>
    [Fact]
    public void NameOf_IsCldrsWithTheTone()
    {
        Assert.True(EmojiTable.TryFind("\U0001F44B", out int index, out _));
        EmojiNames names = EmojiNamesEn.Instance;

        string toned = names.NameOf(index, 1);

        Assert.Equal(("waving hand", "waving hand: light skin tone"), (names.NameOf(index), toned));
        Assert.Same(toned, names.NameOf(index, 1));
    }

    /// <summary>
    /// Every emoji has an English name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The English names.
    ///
    /// Steps:
    /// - Read the name of each emoji.
    ///
    /// Expected:
    /// - None is empty.
    /// </remarks>
    [Fact]
    public void NameOf_NamesEachEmoji() =>
        Assert.All(Enumerable.Range(0, EmojiTable.Count), static index => Assert.NotEqual(string.Empty, EmojiNamesEn.Instance.NameOf(index)));
}
