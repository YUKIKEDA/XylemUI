using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// Which characters of a text are drawn as emoji (UTS #51, "Presentation style"; design §4.5, "The font of an emoji").
public sealed class EmojiPresentationTests
{
    /// <summary>
    /// A character is an emoji when that is its default, or when U+FE0F, a skin tone, or a keycap makes it one, and U+FE0E makes it
    /// text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text that starts with the character.
    ///
    /// Steps:
    /// - Ask whether an emoji starts at 0.
    ///
    /// Expected:
    /// - As the case says.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="emoji">Whether an emoji starts at 0.</param>
    [Theory]
    [InlineData("\U0001F600", true)]
    [InlineData("\u231A", true)]
    [InlineData("\U0001F1EF\U0001F1F5", true)]
    [InlineData("\u2764\uFE0F", true)]
    [InlineData("\u00A9\uFE0F", true)]
    [InlineData("\u261D\U0001F3FD", true)]
    [InlineData("1\uFE0F\u20E3", true)]
    [InlineData("#\uFE0F\u20E3", true)]
    [InlineData("\u2764", false)]
    [InlineData("\u00A9", false)]
    [InlineData("\U0001F321", false)]
    [InlineData("\u231A\uFE0E", false)]
    [InlineData("\U0001F600\uFE0E", false)]
    [InlineData("1", false)]
    [InlineData("1\uFE0F", false)]
    [InlineData("a\uFE0F\u20E3", false)]
    [InlineData("a\U0001F3FD", false)]
    [InlineData("\u6F22\uFE0F", false)]
    [InlineData("\uD83D", false)]
    public void StartsAt_FollowsTheSequence(string text, bool emoji) => Assert.Equal(emoji, EmojiPresentation.StartsAt(text, 0));

    /// <summary>
    /// The first emoji of a range is found where its first character starts, also when what makes it one is past the range's end, and
    /// not inside a cluster that starts as text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a range of it.
    ///
    /// Steps:
    /// - Find the first emoji in the range.
    ///
    /// Expected:
    /// - The position the case says; the range's end where there is none.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="start">The range's start.</param>
    /// <param name="end">The range's end.</param>
    /// <param name="found">The position.</param>
    [Theory]
    [InlineData("abc", 0, 3, 3)]
    [InlineData("ab\U0001F600c", 0, 5, 2)]
    [InlineData("a 1\uFE0F\u20E3 b", 0, 7, 2)]
    [InlineData("a 1\uFE0F\u20E3 b", 0, 3, 2)]
    [InlineData("a\u261D\U0001F3FD", 0, 2, 1)]
    [InlineData("\u2764\uFE0E \u2764\uFE0F", 0, 5, 3)]
    [InlineData("\u2764 \u231A\uFE0E x", 0, 6, 6)]
    [InlineData("\U0001F600 b", 2, 4, 4)]
    [InlineData("\U00020BB7\U0001F321x", 0, 5, 5)]
    [InlineData("\u26F9\u200D\u2642\uFE0F", 0, 4, 4)]
    [InlineData("\u26F9\u200D\u2642\uFE0F", 0, 3, 3)]
    [InlineData("\u2764\u200D\U0001F525 \U0001F525", 0, 7, 5)]
    public void Find_GivesTheFirstEmoji(string text, int start, int end, int found) => Assert.Equal(found, EmojiPresentation.Find(text, start, end));

    /// <summary>
    /// Emoji that follow one another are one run, cut at the first character that is none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A family joined by ZWJ, a keycap, and a heart with U+FE0F, then a heart alone.
    ///
    /// Steps:
    /// - Ask where the run from 0 ends.
    ///
    /// Expected:
    /// - Before the heart alone.
    /// </remarks>
    [Fact]
    public void EndOfRun_IsAfterTheLastEmoji()
    {
        const string run = "\U0001F468\u200D\U0001F469\u200D\U0001F467" + "1\uFE0F\u20E3" + "\u2764\uFE0F";

        Assert.Equal(run.Length, EmojiPresentation.EndOfRun(run + "\u2764 1", 0));
    }
}
