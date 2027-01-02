using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace XylemUI.Primitives;

/// <summary>
/// What a match is replaced with (design §13.1, "本格的なコードエディタ", row CE1b): the text of the replace field, read as VS Code 1.151.1
/// reads it (<c>replacePattern.ts</c>): <c>$1</c> to <c>$99</c>, <c>$0</c> and <c>$&amp;</c>, and <c>$$</c>; <c>\n</c>, <c>\t</c>, and
/// <c>\\</c>; and <c>\u</c>, <c>\U</c>, <c>\l</c>, and <c>\L</c> before a group. .NET's <c>${name}</c> is read too. Without a regular
/// expression the text is taken as it is.
/// </summary>
internal sealed class ReplacePattern
{
    private readonly Piece[] _pieces;

    private ReplacePattern(Piece[] pieces) => _pieces = pieces;

    /// <summary>
    /// Gets a value indicating whether the pattern takes parts of the match; the case of the match is then not kept.
    /// </summary>
    public bool TakesGroups => _pieces.Length > 1 || (_pieces.Length == 1 && _pieces[0].Text is null);

    /// <summary>
    /// Returns a pattern that is its text, for a search without a regular expression.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The pattern.</returns>
    public static ReplacePattern Plain(string text) => new(text.Length == 0 ? [] : [Piece.Of(text)]);

    /// <summary>
    /// Reads the text of the replace field for a search by a regular expression. A <c>\</c> or <c>$</c> that starts nothing known is
    /// kept as it is, at the end too, as in VS Code (<c>replacePattern.ts</c>, lines 214 to 330).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The pattern.</returns>
    public static ReplacePattern Parse(string text)
    {
        var pieces = new List<Piece>();
        var plain = new StringBuilder();
        var cases = new StringBuilder();
        int kept = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                if (++i >= text.Length)
                {
                    break;
                }

                string? written = text[i] switch
                {
                    '\\' => "\\",
                    'n' => "\n",
                    't' => "\t",
                    'u' or 'U' or 'l' or 'L' => string.Empty,
                    _ => null,
                };
                if (written is null)
                {
                    continue;
                }

                _ = plain.Append(text, kept, i - 1 - kept).Append(written);
                kept = i + 1;
                if (written.Length == 0)
                {
                    _ = cases.Append(text[i]);
                }

                continue;
            }

            if (text[i] != '$')
            {
                continue;
            }

            if (++i >= text.Length)
            {
                break;
            }

            int from = i - 1;
            int next = i + 1;
            char c = text[i];
            Piece? group = null;
            if (c == '$')
            {
                _ = plain.Append(text, kept, from - kept).Append('$');
                kept = next;
                continue;
            }

            if (c is '0' or '&')
            {
                group = Piece.Group(0, null, cases.ToString());
            }
            else if (c is >= '1' and <= '9')
            {
                int index = c - '0';
                if (next < text.Length && text[next] is >= '0' and <= '9')
                {
                    index = (index * 10) + (text[next] - '0');
                    next++;
                }

                group = Piece.Group(index, null, cases.ToString());
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is > 0 and int close && IsName(text.AsSpan(i + 1, close - i - 1)))
            {
                group = Piece.Group(-1, text[(i + 1)..close], cases.ToString());
                next = close + 1;
            }

            if (group is not { } taken)
            {
                continue;
            }

            _ = plain.Append(text, kept, from - kept);
            if (plain.Length > 0)
            {
                pieces.Add(Piece.Of(plain.ToString()));
                _ = plain.Clear();
            }

            pieces.Add(taken);
            _ = cases.Clear();
            kept = next;
            i = next - 1;
        }

        _ = plain.Append(text, kept, text.Length - kept);
        if (plain.Length > 0)
        {
            pieces.Add(Piece.Of(plain.ToString()));
        }

        return new([.. pieces]);
    }

    /// <summary>
    /// Returns what a match is replaced with (VS Code's <c>buildReplaceString</c>).
    /// </summary>
    /// <param name="match">The match.</param>
    /// <param name="preserveCase">Whether a pattern that takes no group keeps the case of the match.</param>
    /// <returns>The text.</returns>
    public string Build(Match match, bool preserveCase)
    {
        if (!TakesGroups)
        {
            string text = _pieces.Length == 0 ? string.Empty : _pieces[0].Text!;
            return preserveCase ? WithCaseOf(match.Value, text) : text;
        }

        var result = new StringBuilder();
        foreach (Piece piece in _pieces)
        {
            _ = piece.Text is { } plain ? result.Append(plain) : result.Append(Cased(Substitute(piece, match), piece.Cases));
        }

        return result.ToString();
    }

    /// <summary>
    /// Returns a replacement with the case of the text it replaces: all upper, all lower, or the first letter's; each part between
    /// hyphens or between underscores by itself when both texts have as many (VS Code's <c>buildReplaceStringWithCasePreserved</c>,
    /// <c>base/common/search.ts</c>, lines 8 to 48).
    /// </summary>
    /// <param name="matched">The text replaced.</param>
    /// <param name="replacement">The replacement.</param>
    /// <returns>The replacement with the case kept.</returns>
    public static string WithCaseOf(string matched, string replacement)
    {
        if (matched.Length == 0)
        {
            return replacement;
        }

        bool hyphens = SplitsAlike(matched, replacement, '-');
        bool underscores = SplitsAlike(matched, replacement, '_');
        if (hyphens != underscores)
        {
            char split = hyphens ? '-' : '_';
            string[] parts = replacement.Split(split);
            string[] matchedParts = matched.Split(split);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = WithCaseOf(matchedParts[i], parts[i]);
            }

            return string.Join(split, parts);
        }

        if (string.Equals(matched.ToUpperInvariant(), matched, StringComparison.Ordinal))
        {
            return replacement.ToUpperInvariant();
        }

        if (string.Equals(matched.ToLowerInvariant(), matched, StringComparison.Ordinal))
        {
            return replacement.ToLowerInvariant();
        }

        if (replacement.Length == 0)
        {
            return replacement;
        }

        char first = matched[0];
        return char.ToLowerInvariant(first) != first ? string.Concat(char.ToUpperInvariant(replacement[0]).ToString(), replacement.AsSpan(1))
            : char.ToUpperInvariant(first) != first ? string.Concat(char.ToLowerInvariant(replacement[0]).ToString(), replacement.AsSpan(1))
            : replacement;
    }

    // What a group piece takes from the match. A number past the groups is read as a shorter number and its digits, as VS Code reads it:
    // with one group, $12 is group 1 and "2"; with none, "$12" stays. A name that is no group stays as written.
    private static string Substitute(Piece piece, Match match)
    {
        if (piece.Name is { } name)
        {
            // ${1} is group 1 by its number, as .NET reads it, also when the group has a name.
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                return number < match.Groups.Count ? match.Groups[number].Value : string.Concat("${", name, "}");
            }

            Group named = match.Groups[name];
            return named.Success || HasGroup(match, name) ? named.Value : string.Concat("${", name, "}");
        }

        int index = piece.Index;
        if (index == 0)
        {
            return match.Value;
        }

        string rest = string.Empty;
        while (index > 0)
        {
            if (index < match.Groups.Count)
            {
                return match.Groups[index].Value + rest;
            }

            rest = (index % 10).ToString(CultureInfo.InvariantCulture) + rest;
            index /= 10;
        }

        return "$" + rest;
    }

    private static bool HasGroup(Match match, string name)
    {
        for (int i = 0; i < match.Groups.Count; i++)
        {
            if (string.Equals(match.Groups[i].Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The case of a group's text changed by \u, \U, \l, and \L, from its first character: \u and \l change one, \U and \L all the rest.
    private static string Cased(string text, string cases)
    {
        if (cases.Length == 0)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        int op = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (op >= cases.Length)
            {
                _ = result.Append(text, i, text.Length - i);
                break;
            }

            char c = text[i];
            switch (cases[op])
            {
                case 'U':
                    _ = result.Append(char.ToUpperInvariant(c));
                    break;
                case 'u':
                    _ = result.Append(char.ToUpperInvariant(c));
                    op++;
                    break;
                case 'L':
                    _ = result.Append(char.ToLowerInvariant(c));
                    break;
                default:
                    _ = result.Append(char.ToLowerInvariant(c));
                    op++;
                    break;
            }
        }

        return result.ToString();
    }

    private static bool SplitsAlike(string matched, string replacement, char split) =>
        matched.Contains(split, StringComparison.Ordinal)
        && replacement.Contains(split, StringComparison.Ordinal)
        && matched.AsSpan().Count(split) == replacement.AsSpan().Count(split);

    // A group's name as .NET writes it in ${name}: a number, or a word's characters.
    private static bool IsName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty)
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    // A part of the pattern: text, or a group with the case changes before it.
    private readonly struct Piece(string? text, int index, string? name, string cases)
    {
        public string? Text { get; } = text;

        public int Index { get; } = index;

        public string? Name { get; } = name;

        public string Cases { get; } = cases;

        public static Piece Of(string text) => new(text, -1, null, string.Empty);

        public static Piece Group(int index, string? name, string cases) => new(null, index, name, cases);
    }
}
