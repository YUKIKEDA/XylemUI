using System.Text.RegularExpressions;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The text that replaces each match of a code field's search (row CE1b, design §13.1, "本格的なコードエディタ", "検索の正規表現と置き換え"). A
/// search by a regular expression runs the expression again where the match starts, on the same text it was found in: the line without
/// its break, or the whole text with each line break as a line feed (<see cref="RegexSearch"/>), so that its groups are those of the
/// match. The line breaks of the result are the replacement's own; <see cref="CodeEditor"/> writes them as the line's.
/// </summary>
internal sealed class TextReplacer
{
    private readonly TextBufferSnapshot _text;
    private readonly Regex? _regex;
    private readonly ReplacePattern _pattern;
    private readonly string _plain;
    private readonly bool _preserveCase;

    // The whole text with each line break as a line feed, and the offsets in the text of the CR of each CRLF break, for an expression
    // that spans lines; made at the first match.
    private string? _whole;
    private List<int>? _crlf;

    // The last line read, for an expression run line by line.
    private int _line = -1;
    private string _lineText = string.Empty;

    private TextReplacer(TextBufferSnapshot text, Regex? regex, string replacement, bool preserveCase)
    {
        (_text, _regex, _plain, _preserveCase) = (text, regex, replacement, preserveCase);
        _pattern = regex is null ? ReplacePattern.Plain(replacement) : ReplacePattern.Parse(replacement);
    }

    /// <summary>
    /// Makes the replacer of a search.
    /// </summary>
    /// <param name="text">The text the matches were found in.</param>
    /// <param name="regex">The expression, from <see cref="RegexSearch.Make"/>; null for a search of the query as it is, whose replacement
    /// is written as it is.</param>
    /// <param name="replacement">What the replace field holds.</param>
    /// <param name="preserveCase">Whether the replacement takes the case of each match.</param>
    /// <returns>The replacer.</returns>
    public static TextReplacer Make(TextBufferSnapshot text, Regex? regex, string replacement, bool preserveCase) =>
        new(text, regex, replacement, preserveCase);

    /// <summary>
    /// Builds the text that replaces a match.
    /// </summary>
    /// <param name="start">Where the match starts.</param>
    /// <param name="length">Its length.</param>
    /// <returns>The text; null when the expression does not match there in this text, or ran out of time.</returns>
    public string? Build(int start, int length)
    {
        if (_regex is null)
        {
            return _preserveCase ? ReplacePattern.WithCaseOf(_text.GetText(start, length), _plain) : _plain;
        }

        try
        {
            return (_regex.Options & RegexOptions.Multiline) != 0 ? BuildWhole(start, length) : BuildInLine(start, length);
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private string? BuildInLine(int start, int length)
    {
        int line = _text.LineAt(start);
        int lineStart = _text.LineStart(line);
        if (line != _line)
        {
            int next = line + 1 < _text.LineCount ? _text.LineStart(line + 1) : _text.Length;
            string read = _text.GetText(lineStart, next - lineStart);
            _lineText =
                read.EndsWith("\r\n", StringComparison.Ordinal) ? read[..^2]
                : read.Length > 0 && read[^1] is '\n' or '\r' ? read[..^1]
                : read;
            _line = line;
        }

        return At(_lineText, start - lineStart, length);
    }

    private string? BuildWhole(int start, int length)
    {
        if (_whole is null)
        {
            string all = _text.GetText(0, _text.Length);
            _crlf = [];
            if (all.Contains('\r', StringComparison.Ordinal))
            {
                var copy = new System.Text.StringBuilder(all.Length);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == '\r' && i + 1 < all.Length && all[i + 1] == '\n')
                    {
                        _crlf.Add(i);
                        i++;
                    }

                    _ = copy.Append(all[i] == '\r' ? '\n' : all[i]);
                }

                all = copy.ToString();
            }

            _whole = all;
        }

        int from = start - Before(start);
        int to = start + length - Before(start + length);
        return At(_whole, from, to - from);
    }

    // The number of CRLF breaks that end before an offset of the text: each is one character shorter in the copy.
    private int Before(int offset)
    {
        int index = _crlf!.BinarySearch(offset - 1);
        return index >= 0 ? index + 1 : ~index;
    }

    // The replacement of the match at an offset of the input, when the expression matches there with the length given.
    private string? At(string input, int at, int length)
    {
        Match match = _regex!.Match(input, at);
        return match.Success && match.Index == at && match.Length == length ? _pattern.Build(match, _preserveCase) : null;
    }
}
