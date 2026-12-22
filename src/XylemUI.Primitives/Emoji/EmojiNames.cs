using System.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The names and the search words of the emoji in one locale (design §13.1, "絵文字の選択"), as tools/EmojiTableGen writes them in a
/// class for each locale. A locale that inherits from another (<see cref="Parent"/>) says only what is different. The strings of a
/// locale return its class (<see cref="PrimitiveStrings.EmojiNames"/>), so a NativeAOT binary keeps the names of the locales the app
/// declares, and none when the app has no picker.
/// </summary>
internal abstract class EmojiNames
{
    /// <summary>The count of the search words of an emoji whose words are inherited.</summary>
    public const int Inherited = Digits - 1;

    // A place is two digits of printable ASCII from the space on.
    private const int Digits = 95;
    private const int WordsPerStart = 16;
    private const byte LineFeed = (byte)'\n';

    // The names made so far, of the emoji with no skin tone and with each: a cell that shows an emoji again makes none.
    private readonly string?[] _names = new string?[EmojiTable.Count * (EmojiTable.ToneCount + 1)];
    private string[]? _groups;

    /// <summary>
    /// Gets the names of the locale this one inherits from, or <see langword="null"/> for none.
    /// </summary>
    public virtual EmojiNames? Parent => null;

    /// <summary>
    /// Gets what stands between an emoji's name and its skin tone's.
    /// </summary>
    public abstract string ToneSeparator { get; }

    /// <summary>
    /// Gets the names of the groups with a vertical line between them; nothing when they are inherited, or are the English ones.
    /// </summary>
    protected internal abstract ReadOnlySpan<byte> Groups { get; }

    /// <summary>
    /// Gets the number of the words.
    /// </summary>
    protected internal abstract int WordCount { get; }

    /// <summary>
    /// Gets the names: for each emoji, then for each skin tone, one more than the name's place in the words in two digits, and 0 for
    /// an inherited one.
    /// </summary>
    protected internal abstract ReadOnlySpan<byte> Names { get; }

    /// <summary>
    /// Gets the search words: for each emoji, their number in one digit (<see cref="Inherited"/> for inherited ones) and the place of
    /// each in two.
    /// </summary>
    protected internal abstract ReadOnlySpan<byte> Keywords { get; }

    /// <summary>
    /// Gets where the words 0, 16, 32, and so on start in <see cref="Words"/>.
    /// </summary>
    protected internal abstract ReadOnlySpan<int> WordStarts { get; }

    /// <summary>
    /// Gets the distinct names and search words in UTF-8, with a line feed between them.
    /// </summary>
    protected internal abstract ReadOnlySpan<byte> Words { get; }

    /// <summary>
    /// Reads a digit of a table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="at">The digit's place.</param>
    /// <returns>The digit.</returns>
    public static int One(ReadOnlySpan<byte> table, int at) => table[at] - ' ';

    /// <summary>
    /// Reads two digits of a table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="at">The place of the first.</param>
    /// <returns>The number.</returns>
    public static int Two(ReadOnlySpan<byte> table, int at) => (One(table, at) * Digits) + One(table, at + 1);

    /// <summary>
    /// Returns an emoji's name, which is made once.
    /// </summary>
    /// <param name="index">The emoji's index in <see cref="EmojiTable"/>.</param>
    /// <param name="tone">The skin tone, 1 to 5, or 0 for none.</param>
    /// <returns>The name, with the skin tone's after it.</returns>
    public string NameOf(int index, int tone = 0)
    {
        ref string? name = ref _names[(index * (EmojiTable.ToneCount + 1)) + tone];
        return name ??= tone == 0 ? Entry(index) : NameOf(index) + ToneSeparator + Entry(EmojiTable.Count + tone - 1);
    }

    /// <summary>
    /// Returns the name of a group, as a heading.
    /// </summary>
    /// <param name="group">The group's index in <see cref="EmojiTable"/>.</param>
    /// <returns>The name.</returns>
    public string GroupNameOf(int group)
    {
        if (Groups.IsEmpty)
        {
            return (Parent ?? EmojiNamesEn.Instance).GroupNameOf(group);
        }

        return (_groups ??= Encoding.UTF8.GetString(Groups).Split('|'))[group];
    }

    // The name at a place of the names' table, the nearest locale's that has one; the English one when none has.
    private string Entry(int at)
    {
        for (EmojiNames? names = this; names is not null; names = names.Parent)
        {
            if (Two(names.Names, at * 2) is > 0 and int word)
            {
                return names.Word(word - 1);
            }
        }

        return EmojiNamesEn.Instance.Entry(at);
    }

    private string Word(int at)
    {
        ReadOnlySpan<byte> rest = Words[WordStarts[at / WordsPerStart]..];
        for (int i = at % WordsPerStart; i > 0; i--)
        {
            rest = rest[(rest.IndexOf(LineFeed) + 1)..];
        }

        int end = rest.IndexOf(LineFeed);
        return Encoding.UTF8.GetString(end < 0 ? rest : rest[..end]);
    }
}
