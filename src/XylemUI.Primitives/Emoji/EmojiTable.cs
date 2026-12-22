namespace XylemUI.Primitives;

/// <summary>
/// The emoji an emoji picker lists (design §13.1, "絵文字の選択"), by their index in Unicode's order: the sequence, the group, and the
/// skin tones of each. The tables are generated and stay in the binary's read-only data: nothing is parsed when a picker opens.
/// </summary>
internal static partial class EmojiTable
{
    /// <summary>The number of the skin tones an emoji that takes one has; a tone is 1 to 5, from the lightest, and 0 is none.</summary>
    public const int ToneCount = 5;

    /// <summary>The most characters a sequence has with a skin tone at both of its places.</summary>
    public const int MaxLength = 32;

    // The low half of the surrogate pair of each skin tone, U+1F3FB to U+1F3FF, whose high half is D83C.
    private const char ToneHigh = '\uD83C';
    private const char FirstToneLow = '\uDFFB';

    // The strings of the emoji shown so far, made once for the process: a cell that shows an emoji again makes none.
    private static readonly string?[] Texts = new string?[Count * (ToneCount + 1)];

    /// <summary>
    /// Gets the number of the groups.
    /// </summary>
    public static int GroupCount => GroupStarts.Length - 1;

    /// <summary>
    /// Returns the first emoji of a group.
    /// </summary>
    /// <param name="group">The group's index.</param>
    /// <returns>The emoji.</returns>
    public static string FirstOf(int group) => TextOf(GroupStarts[group]);

    /// <summary>
    /// Returns the group an emoji is in.
    /// </summary>
    /// <param name="index">The emoji's index.</param>
    /// <returns>The group's index.</returns>
    public static int GroupOf(int index)
    {
        ReadOnlySpan<ushort> starts = GroupStarts;
        int group = 0;
        while (starts[group + 1] <= index)
        {
            group++;
        }

        return group;
    }

    /// <summary>
    /// Returns where an emoji's skin tone goes.
    /// </summary>
    /// <param name="index">The emoji's index.</param>
    /// <returns>The place.</returns>
    public static EmojiTones TonesOf(int index) => (EmojiTones)(Starts[index] & 3);

    /// <summary>
    /// Returns an emoji's sequence without a skin tone.
    /// </summary>
    /// <param name="index">The emoji's index.</param>
    /// <returns>The sequence.</returns>
    public static ReadOnlySpan<char> SequenceOf(int index)
    {
        ReadOnlySpan<ushort> starts = Starts;
        return Sequences.AsSpan()[(starts[index] >> 2)..(starts[index + 1] >> 2)];
    }

    /// <summary>
    /// Writes an emoji's sequence.
    /// </summary>
    /// <param name="index">The emoji's index.</param>
    /// <param name="tone">The skin tone, 1 to 5, or 0 for none.</param>
    /// <param name="to">Where to write, of <see cref="MaxLength"/> characters.</param>
    /// <returns>The number of characters.</returns>
    public static int Write(int index, int tone, Span<char> to)
    {
        ReadOnlySpan<char> text = SequenceOf(index);
        EmojiTones tones = TonesOf(index);
        if (tone == 0 || tones == EmojiTones.None)
        {
            text.CopyTo(to);
            return text.Length;
        }

        int first = char.IsHighSurrogate(text[0]) ? 2 : 1;
        text[..first].CopyTo(to);
        int at = WriteTone(tone, to, first);
        ReadOnlySpan<char> rest = text[first..];
        if (rest is ['\uFE0F', ..])
        {
            rest = rest[1..];
        }

        rest.CopyTo(to[at..]);
        at += rest.Length;
        return tones == EmojiTones.AfterFirstAndAtEnd ? WriteTone(tone, to, at) : at;
    }

    /// <summary>
    /// Returns an emoji's string, which is made once.
    /// </summary>
    /// <param name="index">The emoji's index.</param>
    /// <param name="tone">The skin tone, 1 to 5, or 0 for none.</param>
    /// <returns>The string.</returns>
    public static string TextOf(int index, int tone = 0)
    {
        ref string? text = ref Texts[(index * (ToneCount + 1)) + tone];
        if (text is null)
        {
            Span<char> buffer = stackalloc char[MaxLength];
            text = new string(buffer[..Write(index, tone, buffer)]);
        }

        return text;
    }

    /// <summary>
    /// Finds the emoji of a string.
    /// </summary>
    /// <param name="text">The string: a sequence of the table, with one skin tone or none.</param>
    /// <param name="index">The emoji's index.</param>
    /// <param name="tone">Its skin tone, 1 to 5, or 0 for none.</param>
    /// <returns>Whether the table has it.</returns>
    public static bool TryFind(ReadOnlySpan<char> text, out int index, out int tone)
    {
        tone = 0;
        for (int i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] == ToneHigh && text[i + 1] - FirstToneLow is >= 0 and < ToneCount)
            {
                tone = text[i + 1] - FirstToneLow + 1;
                break;
            }
        }

        Span<char> buffer = stackalloc char[MaxLength];
        for (index = 0; index < Count; index++)
        {
            if (tone == 0)
            {
                if (text.SequenceEqual(SequenceOf(index)))
                {
                    return true;
                }
            }
            else if (TonesOf(index) != EmojiTones.None && text.SequenceEqual(buffer[..Write(index, tone, buffer)]))
            {
                return true;
            }
        }

        (index, tone) = (-1, 0);
        return false;
    }

    private static int WriteTone(int tone, Span<char> to, int at)
    {
        to[at] = ToneHigh;
        to[at + 1] = (char)(FirstToneLow + tone - 1);
        return at + 2;
    }
}
