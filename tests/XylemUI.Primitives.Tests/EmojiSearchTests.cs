using System.Text;

namespace XylemUI.Primitives.Tests;

// The search of the emoji picker (row B8, design §13.1, "絵文字の選択", "検索") over the English names and over a language the tests
// make, which names the first emoji, the grinning face, alone.
public sealed class EmojiSearchTests
{
    /// <summary>
    /// A word typed matches where a word of an emoji's name or search words starts, in either case, and not inside one; several words
    /// must all match, in any order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The English names: the cat face's are "cat face", with "cat" and others as search words.
    ///
    /// Steps:
    /// - Search; look whether the cat face matches.
    ///
    /// Expected:
    /// - It matches the starts of its words, together in any order, and with a mark of punctuation between them; not the middle of a
    ///   word, nor a word it has together with one it has not.
    /// </remarks>
    /// <param name="query">What is typed.</param>
    /// <param name="found">Whether the cat face matches.</param>
    [Theory]
    [InlineData("cat", true)]
    [InlineData("CA", true)]
    [InlineData("face cat", true)]
    [InlineData("cat, face", true)]
    [InlineData("ace", false)]
    [InlineData("cat umbrella", false)]
    public void Find_MatchesTheStartsOfWords(string query, bool found) => Assert.Equal(found, Matches(query, EmojiNamesEn.Instance, "\U0001F431"));

    /// <summary>
    /// In a script that puts no spaces between words a word typed also matches inside one, and a word starts after such a script;
    /// Korean, which has spaces, goes by the starts (the owner's decision on Issue #1324, "絵文字の検索の合わせ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A language that names the grinning face with the text.
    ///
    /// Steps:
    /// - Search; look whether the grinning face matches.
    ///
    /// Expected:
    /// - 振る in 手を振る, ลก in ตลก, and T in 白いTシャツ match; 들기 in 손 흔들기 does not, and 흔 does.
    /// </remarks>
    /// <param name="name">The name.</param>
    /// <param name="query">What is typed.</param>
    /// <param name="found">Whether it matches.</param>
    [Theory]
    [InlineData("手を振る", "振る", true)]
    [InlineData("ตลก", "ลก", true)]
    [InlineData("白いTシャツ", "t", true)]
    [InlineData("손 흔들기", "흔", true)]
    [InlineData("손 흔들기", "들기", false)]
    public void Find_MatchesInsideScriptsWithoutSpaces(string name, string query, bool found) =>
        Assert.Equal(found, Matches(query, new OneName(name), "\U0001F600"));

    /// <summary>
    /// A letter with a mark is also the letter without it, unless the word typed has one itself, as in the command palette.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A language that names the grinning face "Café Øl".
    ///
    /// Steps:
    /// - Search; look whether the grinning face matches.
    ///
    /// Expected:
    /// - "cafe", "CAFÉ", and "ol" match; "càfe" does not; each word goes by its own letters, so "café ol" matches.
    /// </remarks>
    /// <param name="query">What is typed.</param>
    /// <param name="found">Whether it matches.</param>
    [Theory]
    [InlineData("cafe", true)]
    [InlineData("CAFÉ", true)]
    [InlineData("ol", true)]
    [InlineData("café ol", true)]
    [InlineData("càfe", false)]
    public void Find_ReadsMarksAsThePaletteDoes(string query, bool found) =>
        Assert.Equal(found, Matches(query, new OneName("Café Øl"), "\U0001F600"));

    /// <summary>
    /// The search looks in the picker's language and in English, and all the words typed must be in one of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A language that names the grinning face にっこり; its English name is "grinning face".
    ///
    /// Steps:
    /// - Search for a word of each language alone, and for both together.
    ///
    /// Expected:
    /// - Each alone matches; both together do not.
    /// </remarks>
    [Fact]
    public void Find_LooksInTheLanguageAndInEnglish()
    {
        var names = new OneName("にっこり");

        Assert.True(Matches("にっこり", names, "\U0001F600"));
        Assert.True(Matches("grinning", names, "\U0001F600"));
        Assert.False(Matches("にっこり grinning", names, "\U0001F600"));
    }

    /// <summary>
    /// An emoji that the picker's language does not name takes nothing from the search before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A language that names the grinning face alone; one search, as a picker has.
    ///
    /// Steps:
    /// - Search for "cat", then for "umbrella"; look whether the cat face and the umbrella match.
    ///
    /// Expected:
    /// - The cat face alone, then the umbrella alone.
    /// </remarks>
    [Fact]
    public void Find_AfterAnotherSearch_InALanguageWithGaps()
    {
        var search = new EmojiSearch();
        var names = new OneName("にっこり");
        bool[] matches = new bool[EmojiTable.Count];
        Assert.True(EmojiTable.TryFind("\U0001F431", out int cat, out _));
        Assert.True(EmojiTable.TryFind("\u2614", out int umbrella, out _));

        _ = search.Find("cat", names, matches);
        Assert.Equal((true, false), (matches[cat], matches[umbrella]));
        _ = search.Find("umbrella", names, matches);
        Assert.Equal((false, true), (matches[cat], matches[umbrella]));
    }

    /// <summary>
    /// A query with no word matches every emoji and says so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The English names.
    ///
    /// Steps:
    /// - Search for nothing, for spaces, and for a mark of punctuation.
    ///
    /// Expected:
    /// - Find returns false, and every emoji matches.
    /// </remarks>
    /// <param name="query">What is typed.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("!")]
    public void Find_WithNoWord_MatchesAll(string query)
    {
        bool[] matches = new bool[EmojiTable.Count];

        Assert.False(new EmojiSearch().Find(query, EmojiNamesEn.Instance, matches));
        Assert.DoesNotContain(false, matches);
    }

    /// <summary>
    /// The words after the thirty-second are left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The English names.
    ///
    /// Steps:
    /// - Search for "cat" 32 times, then "umbrella"; and for "cat" 31 times, then "umbrella".
    ///
    /// Expected:
    /// - The cat face matches the first alone.
    /// </remarks>
    [Fact]
    public void Find_TakesThirtyTwoWords()
    {
        string cats = string.Concat(Enumerable.Repeat("cat ", EmojiSearch.MaxTerms - 1));

        Assert.True(Matches(cats + "cat umbrella", EmojiNamesEn.Instance, "\U0001F431"));
        Assert.False(Matches(cats + "umbrella", EmojiNamesEn.Instance, "\U0001F431"));
    }

    /// <summary>
    /// A search allocates nothing once the search's arrays are made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search that searched the same names before.
    ///
    /// Steps:
    /// - Search again with another query; read the thread's allocated bytes before and after.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void Find_AllocatesNothingAfterTheFirst()
    {
        var search = new EmojiSearch();
        bool[] matches = new bool[EmojiTable.Count];
        _ = search.Find("cat face", EmojiNamesEn.Instance, matches);

        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = search.Find("dog", EmojiNamesEn.Instance, matches);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static bool Matches(string query, EmojiNames names, string emoji)
    {
        bool[] matches = new bool[EmojiTable.Count];
        Assert.True(new EmojiSearch().Find(query, names, matches));
        Assert.True(EmojiTable.TryFind(emoji, out int index, out _));
        return matches[index];
    }

    // A language that names the first emoji of the table, and says nothing of the others.
    private sealed class OneName(string name) : EmojiNames
    {
        private readonly byte[] _names = Encoding.ASCII.GetBytes(" !".PadRight((EmojiTable.Count + EmojiTable.ToneCount) * 2));
        private readonly byte[] _keywords = Encoding.ASCII.GetBytes(" ".PadRight(EmojiTable.Count, (char)(' ' + Inherited)));
        private readonly byte[] _words = Encoding.UTF8.GetBytes(name);

        public override string ToneSeparator => ": ";

        protected internal override ReadOnlySpan<byte> Groups => [];

        protected internal override int WordCount => 1;

        protected internal override ReadOnlySpan<byte> Names => _names;

        protected internal override ReadOnlySpan<byte> Keywords => _keywords;

        protected internal override ReadOnlySpan<int> WordStarts => [0];

        protected internal override ReadOnlySpan<byte> Words => _words;
    }
}
