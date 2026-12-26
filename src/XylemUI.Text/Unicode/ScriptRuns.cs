using System.Buffers;
using System.Runtime.CompilerServices;
using XylemUI.Text.Interop;

namespace XylemUI.Text.Unicode;

/// <summary>
/// The script runs of a part of a paragraph (UAX #24, design §4.1): HarfBuzz shapes a run by the rules of one script, so a run of two
/// would have the letters of one shaped as the other's. A character with no script of its own (a space, a digit, a mark) goes with
/// the text before it, a closing bracket with its opening one, and those at the paragraph's start with the first script after them.
/// A run never ends inside a grapheme cluster.
/// </summary>
/// <remarks>
/// Han, kana, and Bopomofo are one run, so that Japanese is not cut at each change of kanji and kana: its script is kana's when it has
/// kana, and Han's else. The Japanese and Chinese fonts of Windows that were read give <c>hani</c> and <c>kana</c> the same features and
/// lookups (design §4.1, step D).
/// </remarks>
internal ref struct ScriptRuns
{
    /// <summary>
    /// <c>HB_SCRIPT_HAN</c> (<c>'Hani'</c>), the script of a run of Han and Bopomofo.
    /// </summary>
    public const uint Han = 0x48616E69;

    /// <summary>
    /// <c>HB_SCRIPT_HIRAGANA</c> (<c>'Hira'</c>), the script of a run with kana.
    /// </summary>
    public const uint Kana = 0x48697261;

    private const uint Katakana = 0x4B616E61;
    private const uint Bopomofo = 0x426F706F;
    private const int MaxOpen = 32;

    // ASCII without the brackets, which a run of Latin takes without a look at each.
    private static readonly SearchValues<char> Latin = AsciiWithoutBrackets();
    private static readonly nint Functions = HarfBuzz.UnicodeFuncsGetDefault();

    private readonly ReadOnlySpan<char> _text;
    private readonly int _end;
    private uint _pending;
    private int _read;
    private OpenBrackets _open;
    private int _openCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScriptRuns"/> struct.
    /// </summary>
    /// <param name="text">The text the part is in.</param>
    /// <param name="start">The part's first code unit.</param>
    /// <param name="end">The end of the part, in the paragraph <paramref name="start"/> is in.</param>
    /// <param name="before">The script of the text before the part; 0 for none.</param>
    public ScriptRuns(ReadOnlySpan<char> text, int start, int end, uint before)
    {
        _text = text;
        _end = end;
        End = start;
        _read = start;

        // At a paragraph's start, what has no script goes with the text after it and not with the paragraph before.
        bool inside = start > 0 && text[start - 1] != '\n';
        _pending = inside ? before : 0;
        Before = before;
    }

    /// <summary>
    /// Gets the end of the current run.
    /// </summary>
    public int End { get; private set; }

    /// <summary>
    /// Gets the current run's script, its ISO 15924 tag; 0 when neither the paragraph nor the text before it has one.
    /// </summary>
    public uint Script { get; private set; }

    private readonly uint Before { get; }

    /// <summary>
    /// Returns the script of a code point: <see cref="Kana"/> for Katakana too, <see cref="Han"/> for Bopomofo too, and 0 for one
    /// that many scripts use, that takes the script of the character before it, or that has none.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The script's ISO 15924 tag, or 0.</returns>
    public static uint Of(int codePoint)
    {
        switch (codePoint)
        {
            case < 0x80:
                return char.IsAsciiLetter((char)codePoint) ? HarfBuzz.ScriptLatin : 0;
            case >= 0x4E00 and <= 0x9FFF:
                return Han;
            case (>= 0x3041 and <= 0x3096) or (>= 0x30A1 and <= 0x30FA):
                return Kana;
            default:
                uint script = HarfBuzz.UnicodeScript(Functions, (uint)codePoint);
                return script switch
                {
                    HarfBuzz.ScriptCommon or HarfBuzz.ScriptInherited or HarfBuzz.ScriptUnknown => 0,
                    Katakana => Kana,
                    Bopomofo => Han,
                    _ => script,
                };
        }
    }

    /// <summary>
    /// Returns whether a text has a character with a script of its own.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public static bool HasScript(ReadOnlySpan<char> text) => First(text) != 0;

    /// <summary>
    /// Goes to the next run.
    /// </summary>
    /// <returns><see langword="false"/> at the part's end.</returns>
    public bool MoveNext()
    {
        int start = End;
        if (start == _end)
        {
            return false;
        }

        uint script = _pending;
        for (int i = _read; i < _end; )
        {
            if (script == HarfBuzz.ScriptLatin && _text[i] < 0x80)
            {
                int plain = _text[i.._end].IndexOfAnyExcept(Latin);
                if (plain != 0)
                {
                    i = plain < 0 ? _end : i + plain;
                    continue;
                }
            }

            if (IsHan(script) && GoesOnInHan(_text[i], script == Kana))
            {
                i++;
                while (i < _end && GoesOnInHan(_text[i], script == Kana))
                {
                    i++;
                }

                continue;
            }

            int codePoint = UnicodeData.CodePointAt(_text, i, out int length);
            uint own = Of(codePoint);
            if (own == 0 && codePoint <= char.MaxValue)
            {
                own = Bracket((char)codePoint, script);
            }

            if (own != 0 && own != script)
            {
                if (script == 0 || i == start)
                {
                    script = own;
                    Resolve(own);
                }
                else if (IsHan(own) && IsHan(script))
                {
                    script = Kana;
                }
                else if (Graphemes.IsBoundary(_text, i))
                {
                    End = i;
                    Script = script;
                    _pending = own;
                    _read = i + length;
                    return true;
                }
            }

            i += length;
        }

        End = _end;
        if (script == 0)
        {
            // The rest of the paragraph, of which nothing is left after its line feed.
            ReadOnlySpan<char> rest = _text[(_end - 1)..];
            int feed = rest.IndexOf('\n');
            script = First(feed < 0 ? rest : rest[..feed]);
            script = script == 0 ? Before : script;
        }

        Script = script;
        _read = _end;
        return true;
    }

    private static SearchValues<char> AsciiWithoutBrackets()
    {
        Span<char> characters = stackalloc char[0x80];
        int count = 0;
        for (char c = '\0'; c < 0x80; c++)
        {
            if (c is not ('(' or ')' or '[' or ']' or '{' or '}'))
            {
                characters[count++] = c;
            }
        }

        return SearchValues.Create(characters[..count]);
    }

    private static bool IsHan(uint script) => script is Han or Kana;

    // The characters most Japanese and Chinese is of, which a run of Han takes without a look at each: kanji, the comma and the full
    // stop, and in a run with kana the two blocks of kana, whose marks have no script and none of which is a bracket.
    private static bool GoesOnInHan(char c, bool kana) =>
        c is (>= '\u4E00' and <= '\u9FFF') or '\u3001' or '\u3002' || (kana && c is >= '\u3041' and <= '\u30FF');

    private static uint First(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; )
        {
            uint script = Of(UnicodeData.CodePointAt(text, i, out int length));
            if (script != 0)
            {
                return script;
            }

            i += length;
        }

        return 0;
    }

    // An opening bracket is kept with the script of its run. A closing one gives back the script of the one it closes, 0 for none.
    private uint Bracket(char c, uint script)
    {
        char closer = Brackets.CloserOf(c);
        if (closer != 0)
        {
            // Past the limit a bracket goes with the text before it.
            if (_openCount < MaxOpen)
            {
                _open[_openCount++] = (closer, script);
            }

            return 0;
        }

        for (int i = _openCount - 1; i >= 0; i--)
        {
            if (_open[i].Closer == c)
            {
                _openCount = i;
                return _open[i].Script;
            }
        }

        return 0;
    }

    // The brackets opened before the paragraph's first script take it.
    private void Resolve(uint script)
    {
        for (int i = 0; i < _openCount; i++)
        {
            if (_open[i].Script == 0)
            {
                _open[i].Script = script;
            }
        }
    }

    [InlineArray(MaxOpen)]
    private struct OpenBrackets
    {
        private (char Closer, uint Script) _first;
    }
}
