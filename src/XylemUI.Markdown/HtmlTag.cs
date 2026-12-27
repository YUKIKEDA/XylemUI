using System.Globalization;

namespace XylemUI.Markdown;

/// <summary>
/// What a piece of HTML that starts with '&lt;' is.
/// </summary>
internal enum HtmlTagKind : byte
{
    /// <summary>Not a tag: the '&lt;' is text.</summary>
    None,

    /// <summary>A start tag, <c>&lt;b&gt;</c> or <c>&lt;br/&gt;</c>.</summary>
    Start,

    /// <summary>An end tag, <c>&lt;/b&gt;</c>.</summary>
    End,

    /// <summary>A comment, which shows nothing (design §13.1, "HTML").</summary>
    Comment,

    /// <summary>A declaration, a processing instruction, or CDATA, which show as text.</summary>
    Other,
}

/// <summary>
/// One tag of HTML: its kind, its name in lower case, and its attributes. It reads the forms of CommonMark's raw HTML (spec 6.6).
/// </summary>
internal readonly struct HtmlTag
{
    private readonly string _text;
    private readonly int _attributes;
    private readonly int _attributesEnd;

    private HtmlTag(HtmlTagKind kind, int length, string name = "", string text = "", int attributes = 0, int attributesEnd = 0)
    {
        Kind = kind;
        Length = length;
        Name = name;
        _text = text;
        _attributes = attributes;
        _attributesEnd = attributesEnd;
    }

    /// <summary>
    /// Gets the kind.
    /// </summary>
    public HtmlTagKind Kind { get; }

    /// <summary>
    /// Gets how many characters the tag takes.
    /// </summary>
    public int Length { get; }

    /// <summary>
    /// Gets the name, in lower case; empty for a comment and the other kinds.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Reads the tag at a position.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The position of the '&lt;'.</param>
    /// <param name="end">Where the text that may hold the tag ends.</param>
    /// <returns>The tag; <see cref="HtmlTagKind.None"/> when the '&lt;' starts none.</returns>
    public static HtmlTag Read(string text, int at, int end)
    {
        ReadOnlySpan<char> rest = text.AsSpan(at, end - at);

        // CommonMark 0.31.2 (section 6.6): "<!-->" and "<!--->" are whole comments too.
        if (rest.StartsWith("<!-->", StringComparison.Ordinal))
        {
            return new HtmlTag(HtmlTagKind.Comment, 5);
        }

        if (rest.StartsWith("<!--->", StringComparison.Ordinal))
        {
            return new HtmlTag(HtmlTagKind.Comment, 6);
        }

        if (rest.StartsWith("<!--", StringComparison.Ordinal))
        {
            int close = rest[4..].IndexOf("-->", StringComparison.Ordinal);
            return close < 0 ? default : new HtmlTag(HtmlTagKind.Comment, close + 7);
        }

        if (rest.StartsWith("<?", StringComparison.Ordinal))
        {
            int close = rest[2..].IndexOf("?>", StringComparison.Ordinal);
            return close < 0 ? default : new HtmlTag(HtmlTagKind.Other, close + 4);
        }

        if (rest.StartsWith("<![CDATA[", StringComparison.Ordinal))
        {
            int close = rest[9..].IndexOf("]]>", StringComparison.Ordinal);
            return close < 0 ? default : new HtmlTag(HtmlTagKind.Other, close + 12);
        }

        if (rest.Length > 2 && rest[1] == '!' && char.IsAsciiLetter(rest[2]))
        {
            int close = rest.IndexOf('>');
            return close < 0 ? default : new HtmlTag(HtmlTagKind.Other, close + 1);
        }

        bool closing = rest.Length > 1 && rest[1] == '/';
        int i = closing ? 2 : 1;
        int nameStart = i;
        if (i >= rest.Length || !char.IsAsciiLetter(rest[i]))
        {
            return default;
        }

        while (i < rest.Length && (char.IsAsciiLetterOrDigit(rest[i]) || rest[i] == '-'))
        {
            i++;
        }

        string name = rest[nameStart..i].ToString().ToLowerInvariant();
        int attributes = at + i;
        while (i < rest.Length)
        {
            char c = rest[i];
            if (c == '>')
            {
                return new HtmlTag(closing ? HtmlTagKind.End : HtmlTagKind.Start, i + 1, name, text, attributes, at + i);
            }

            if (c is '"' or '\'')
            {
                int close = rest[(i + 1)..].IndexOf(c);
                if (close < 0)
                {
                    return default;
                }

                i += close + 2;
                continue;
            }

            if (c == '<')
            {
                return default;
            }

            i++;
        }

        return default;
    }

    /// <summary>
    /// Reads an attribute that gives a size in pixels, as the width and height of an image (design §13.1, "HTML"): a number, finite
    /// and above 0, optionally followed by "px". Any other value, a percentage among them, gives no size.
    /// </summary>
    /// <param name="name">The name, in lower case.</param>
    /// <returns>The size in logical pixels; <see langword="null"/> when the tag has no such attribute or its value is not a size.</returns>
    public float? Size(string name)
    {
        if (Attribute(name) is not { } value)
        {
            return null;
        }

        ReadOnlySpan<char> number = value.AsSpan().Trim();
        if (number.EndsWith("px", StringComparison.OrdinalIgnoreCase))
        {
            number = number[..^2].TrimEnd();
        }

        return
            float.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float size) && float.IsFinite(size) && size > 0
            ? size
            : null;
    }

    /// <summary>
    /// Finds the value of an attribute, with its entities decoded.
    /// </summary>
    /// <param name="name">The name, in lower case.</param>
    /// <returns>The value; empty when the attribute has none; <see langword="null"/> when the tag has no such attribute.</returns>
    public string? Attribute(string name)
    {
        ReadOnlySpan<char> rest = _text.AsSpan(_attributes, _attributesEnd - _attributes);
        int i = 0;
        while (i < rest.Length)
        {
            while (i < rest.Length && (char.IsWhiteSpace(rest[i]) || rest[i] == '/'))
            {
                i++;
            }

            int nameStart = i;
            while (i < rest.Length && !char.IsWhiteSpace(rest[i]) && rest[i] is not ('=' or '/' or '>'))
            {
                i++;
            }

            if (i == nameStart)
            {
                break;
            }

            bool match = rest[nameStart..i].Equals(name, StringComparison.OrdinalIgnoreCase);
            while (i < rest.Length && char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            if (i >= rest.Length || rest[i] != '=')
            {
                if (match)
                {
                    return string.Empty;
                }

                continue;
            }

            i++;
            while (i < rest.Length && char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            int valueStart;
            int valueEnd;
            if (i < rest.Length && rest[i] is '"' or '\'')
            {
                char quote = rest[i];
                valueStart = i + 1;
                int close = rest[valueStart..].IndexOf(quote);
                valueEnd = close < 0 ? rest.Length : valueStart + close;
                i = Math.Min(rest.Length, valueEnd + 1);
            }
            else
            {
                valueStart = i;
                while (i < rest.Length && !char.IsWhiteSpace(rest[i]) && rest[i] != '>')
                {
                    i++;
                }

                valueEnd = i;
            }

            if (match)
            {
                return Markdig.Helpers.HtmlHelper.Unescape(rest[valueStart..valueEnd].ToString(), removeBackSlash: false);
            }
        }

        return null;
    }
}
