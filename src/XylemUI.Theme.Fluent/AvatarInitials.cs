using System.Text;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The initials and the color a Fluent avatar takes from a name (design §13.1, "頭文字", "色"): Fluent v9's <c>getInitials</c>
/// (react-avatar's <c>utils/getInitials.ts</c> at microsoft/fluentui 1f59fc2) and the hash of <c>useAvatar.tsx</c> (lines 233 to
/// 242), written again with the same results.
/// </summary>
internal static class AvatarInitials
{
    /// <summary>
    /// The number of named colors <see cref="AvatarColor.Colorful"/> chooses from (<c>useAvatar.tsx</c> lines 200 to 231).
    /// </summary>
    public const int NamedColors = 30;

    /// <summary>
    /// Returns the initials of a name, as Fluent's <c>getInitials</c> does: the text in brackets, an opening bracket with no closing
    /// one excepted, and the signs are taken out and the spaces made single; a name that is a phone number or that starts with an
    /// Arabic, Hangul, Hiragana, Katakana, or CJK letter has none; else the first letter of the first word, and of the second word
    /// of two or the third of three, upper-cased, the two swapped when the text runs right to left.
    /// </summary>
    /// <param name="name">The name; <see langword="null"/> for none.</param>
    /// <param name="rightToLeft">Whether the text runs right to left.</param>
    /// <param name="firstInitialOnly">Whether only the first initial is taken, as at the size 16.</param>
    /// <returns>The initials; empty for none.</returns>
    /// <remarks>
    /// A letter is upper-cased with .NET's invariant mapping of one code point to one, where JavaScript's <c>toUpperCase</c> also
    /// makes one into several by Unicode's SpecialCasing (<c>ß</c> into <c>SS</c>).
    /// </remarks>
    public static string Of(string? name, bool rightToLeft, bool firstInitialOnly = false)
    {
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        string clean = Clean(name);
        string first = FirstCodePoint(clean);
        if ((first.Length > 0 && IsUnsupported(first[0])) || IsPhoneNumber(clean))
        {
            return string.Empty;
        }

        string[] words = clean.Split(' ');
        string initials = Upper(FirstCodePoint(words[0]));
        if (!firstInitialOnly)
        {
            if (words.Length == 2)
            {
                initials += Upper(FirstCodePoint(words[1]));
            }
            else if (words.Length == 3)
            {
                initials += Upper(FirstCodePoint(words[2]));
            }
        }

        if (rightToLeft)
        {
            string head = FirstCodePoint(initials);
            if (head.Length > 0 && head.Length < initials.Length)
            {
                return string.Concat(initials.AsSpan(head.Length), head);
            }
        }

        return initials;
    }

    /// <summary>
    /// Returns the index of the named color a text chooses (<c>useAvatar.tsx</c> lines 233 to 242): a hash of its UTF-16 code
    /// units modulo <see cref="NamedColors"/>, the same in every process, unlike <see cref="string.GetHashCode()"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The index, from 0 to 29.</returns>
    public static int ColorIndex(string text)
    {
        int hash = 0;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            int ch = text[i];
            int shift = i % 8;
            hash ^= (ch << shift) + (ch >> (8 - shift));
        }

        return hash % NamedColors;
    }

    // cleanupDisplayName (getInitials.ts lines 70 to 77).
    private static string Clean(string name)
    {
        var text = new StringBuilder(name.Length);

        // UNWANTED_ENCLOSURES_REGEX (line 4): an opening bracket up to the first closing bracket of any kind goes; one with no
        // closing bracket after it stays with the rest of the name, whose brackets go with the signs below.
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] is '(' or '[' or '{')
            {
                int end = name.AsSpan(i + 1).IndexOfAny(")]}");
                if (end < 0)
                {
                    _ = text.Append(name, i, name.Length - i);
                    break;
                }

                i += end + 1;
                continue;
            }

            _ = text.Append(name[i]);
        }

        // UNWANTED_CHARS_REGEX (line 12), then MULTIPLE_WHITESPACES_REGEX (line 21) and trim().
        var kept = new StringBuilder(text.Length);
        bool space = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsUnwanted(c))
            {
                continue;
            }

            if (IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (space && kept.Length > 0)
            {
                _ = kept.Append(' ');
            }

            space = false;
            _ = kept.Append(c);
        }

        return kept.ToString();
    }

    private static bool IsUnwanted(char c) =>
        c <= '\u001F'
        || c is >= '!' and <= '/'
        || c is >= ':' and <= '@'
        || c is >= '[' and <= '`'
        || c is >= '{' and <= '\u00BF'
        || c is >= '\u0250' and <= '\u036F'
        || c >= '\uE000';

    // JavaScript's \s, which trim() also takes (ECMA-262's WhiteSpace and LineTerminator).
    private static bool IsWhiteSpace(char c) =>
        c
            is '\t'
                or '\n'
                or '\v'
                or '\f'
                or '\r'
                or ' '
                or '\u00A0'
                or '\u1680'
                or (>= '\u2000' and <= '\u200A')
                or '\u2028'
                or '\u2029'
                or '\u202F'
                or '\u205F'
                or '\u3000'
                or '\uFEFF';

    // UNSUPPORTED_TEXT_REGEX (lines 32 and 33), read on the first code point: none of its ranges is past U+FFFF.
    private static bool IsUnsupported(char c) =>
        c
            is (>= '\u0600' and <= '\u06FF')
                or (>= '\u0750' and <= '\u077F')
                or (>= '\u08A0' and <= '\u08FF')
                or (>= '\u1100' and <= '\u11FF')
                or (>= '\u3130' and <= '\u318F')
                or (>= '\uA960' and <= '\uA97F')
                or (>= '\uAC00' and <= '\uD7AF')
                or (>= '\uD7B0' and <= '\uD7FF')
                or (>= '\u3040' and <= '\u309F')
                or (>= '\u30A0' and <= '\u30FF')
                or (>= '\u3400' and <= '\u4DBF')
                or (>= '\u4E00' and <= '\u9FFF')
                or (>= '\uF900' and <= '\uFAFF');

    // PHONENUMBER_REGEX (line 18), /^(?:\d[\d\s]*\d|\d[\d\s]*(?:ext|x)\s*\d+)$/i, where \d is an ASCII digit: a digit, digits and
    // spaces, then a digit at the end, or "ext" or "x" in any case, spaces, and digits to the end.
    private static bool IsPhoneNumber(string text)
    {
        if (text.Length == 0 || !char.IsAsciiDigit(text[0]))
        {
            return false;
        }

        int i = 1;
        while (i < text.Length && (char.IsAsciiDigit(text[i]) || IsWhiteSpace(text[i])))
        {
            i++;
        }

        if (i == text.Length)
        {
            return text.Length >= 2 && char.IsAsciiDigit(text[^1]);
        }

        ReadOnlySpan<char> rest = text.AsSpan(i);
        if (rest.StartsWith("ext", StringComparison.OrdinalIgnoreCase))
        {
            i += 3;
        }
        else if (rest[0] is 'x' or 'X')
        {
            i++;
        }
        else
        {
            return false;
        }

        while (i < text.Length && IsWhiteSpace(text[i]))
        {
            i++;
        }

        if (i == text.Length)
        {
            return false;
        }

        for (; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    // getFirstCodePoint (lines 35 to 42): a surrogate pair, or one UTF-16 code unit.
    private static string FirstCodePoint(string text) =>
        text.Length == 0 ? string.Empty
        : text.Length > 1 && char.IsSurrogatePair(text[0], text[1]) ? text[..2]
        : text[..1];

    private static string Upper(string letter) => letter.ToUpperInvariant();
}
