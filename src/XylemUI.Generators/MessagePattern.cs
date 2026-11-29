using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.Generators;

/// <summary>
/// Reads the text of a message (design §4.11, "構文"): ICU MessageFormat 1 with its meaning, its apostrophe rule
/// (<c>MessagePattern.ApostropheMode.DOUBLE_OPTIONAL</c>), named arguments, <c>select</c>, <c>plural</c>, and <c>selectordinal</c>
/// with <c>=N</c>, <c>offset:</c>, and <c>#</c>.
/// </summary>
internal static class MessagePattern
{
    /// <summary>
    /// Reads a message's text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The parts of the message.</returns>
    /// <exception cref="MessageSyntaxException">The text is not a message the generator reads.</exception>
    public static List<MessagePart> Parse(string text)
    {
        var reader = new Reader(text);
        List<MessagePart> parts = reader.ReadMessage(nested: false, plural: null);
        return parts;
    }

    // The keywords of CLDR's plural categories, which a plural's and a selectordinal's selectors other than =N are.
    private static readonly string[] Categories = ["zero", "one", "two", "few", "many", "other"];

    // A white space of Pattern_White_Space, which ICU skips between the tokens of an argument.
    private static bool IsPatternWhiteSpace(char c) =>
        c is '\t' or '\n' or '\u000B' or '\u000C' or '\r' or ' ' or '\u0085' or '\u200E' or '\u200F' or '\u2028' or '\u2029';

    private sealed class Reader(string text)
    {
        // The reader recurses into the message of each selector; a limit keeps a text of nested selects from overflowing the stack.
        private const int DeepestNesting = 64;

        private int _position;
        private int _depth;

        // A message: the whole text, or the message of a selector. plural is the plural or the selectordinal whose message this is
        // immediately, where # is its number and '# starts quoted text; null elsewhere, a select's message inside a plural included.
        public List<MessagePart> ReadMessage(bool nested, PluralContext? plural)
        {
            var parts = new List<MessagePart>();
            var literal = new StringBuilder();
            while (_position < text.Length)
            {
                char c = text[_position];
                if (c == '\'')
                {
                    ReadApostrophe(literal, plural is not null);
                }
                else if (c == '#' && plural is not null)
                {
                    Flush(parts, literal);
                    parts.Add(new PoundPart(plural.Name, plural.Offset));
                    _position++;
                }
                else if (c == '{')
                {
                    Flush(parts, literal);
                    parts.Add(ReadArgument());
                }
                else if (c == '}')
                {
                    if (!nested)
                    {
                        throw Syntax("a '}' closes no argument", _position);
                    }

                    Flush(parts, literal);
                    return parts;
                }
                else
                {
                    _ = literal.Append(c);
                    _position++;
                }
            }

            if (nested)
            {
                throw Syntax("a message of a selector has no closing '}'", text.Length);
            }

            Flush(parts, literal);
            return parts;
        }

        private static void Flush(List<MessagePart> parts, StringBuilder literal)
        {
            if (literal.Length > 0)
            {
                parts.Add(new TextPart(literal.ToString()));
                _ = literal.Clear();
            }
        }

        // A pair of apostrophes is one apostrophe, in quoted text or not. A single apostrophe starts quoted text only before a curly
        // brace, and before # in the message immediately inside a plural or a selectordinal; any other is the character itself.
        // Quoted text ends at the next single apostrophe, and one that is not closed is an error (Issue #982's Grill).
        private void ReadApostrophe(StringBuilder literal, bool inPlural)
        {
            int start = _position;
            char next = _position + 1 < text.Length ? text[_position + 1] : '\0';
            if (next == '\'')
            {
                _ = literal.Append('\'');
                _position += 2;
                return;
            }

            if (next is not ('{' or '}') && !(next == '#' && inPlural))
            {
                _ = literal.Append('\'');
                _position++;
                return;
            }

            _position++;
            while (true)
            {
                if (_position >= text.Length)
                {
                    throw Syntax("the quoted text that starts here has no closing apostrophe", start);
                }

                char c = text[_position];
                if (c == '\'')
                {
                    if (_position + 1 < text.Length && text[_position + 1] == '\'')
                    {
                        _ = literal.Append('\'');
                        _position += 2;
                        continue;
                    }

                    _position++;
                    return;
                }

                _ = literal.Append(c);
                _position++;
            }
        }

        // An argument: {name}, or {name, select, ...}. Any other type is an error.
        private MessagePart ReadArgument()
        {
            int start = _position++;
            SkipWhiteSpace();
            int nameStart = _position;
            string name = ReadToken();
            if (name.Length == 0)
            {
                throw Syntax("the argument has no name", nameStart);
            }

            if (!SyntaxFacts.IsValidIdentifier(name))
            {
                throw Syntax("the argument name '" + name + "' is not an identifier", nameStart);
            }

            SkipWhiteSpace();
            char c = Peek();
            if (c == '}')
            {
                _position++;
                return new ArgumentPart(name, start);
            }

            if (c != ',')
            {
                throw Syntax("the argument '" + name + "' has no '}' or ','", _position);
            }

            _position++;
            SkipWhiteSpace();
            int typeStart = _position;
            string type = ReadToken();
            if (type.Length == 0)
            {
                throw Syntax("the argument '" + name + "' has no type after its ','", typeStart);
            }

            switch (type)
            {
                case "select":
                    return ReadSelect(name, start);
                case "plural" or "selectordinal":
                    return ReadPlural(name, start, ordinal: type == "selectordinal");
                default:
                    // number, date, time, choice, spellout, ordinal, duration, and any other word: a format is the placeholder's in the
                    // ARB (design §4.11, "書式の指定").
                    string unknown =
                        "the argument type '"
                        + type
                        + "' is not one of plural, select, and selectordinal; a number's or a date's format is the placeholder's \"format\" in the ARB";
                    throw new MessageSyntaxException(MessageError.UnknownWord, unknown, typeStart);
            }
        }

        // selectStyle = (selector '{' message '}')+, with other among the selectors.
        private SelectPart ReadSelect(string name, int start)
        {
            SkipWhiteSpace();
            if (Peek() != ',')
            {
                throw Syntax("the select of '" + name + "' has no ',' before its selectors", _position);
            }

            _position++;
            var cases = new List<SelectCase>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (true)
            {
                SkipWhiteSpace();
                if (_position >= text.Length)
                {
                    throw Syntax("the select of '" + name + "' has no closing '}'", start);
                }

                if (Peek() == '}')
                {
                    _position++;
                    break;
                }

                int selectorStart = _position;
                string selector = ReadToken();
                if (selector.Length == 0 || !IsKeyword(selector))
                {
                    throw Syntax("the select of '" + name + "' has a selector that is not a keyword", selectorStart);
                }

                if (!seen.Add(selector))
                {
                    throw Syntax("the select of '" + name + "' has the selector '" + selector + "' twice", selectorStart);
                }

                SkipWhiteSpace();
                if (Peek() != '{')
                {
                    throw Syntax("the selector '" + selector + "' has no '{'", _position);
                }

                _position++;
                if (++_depth > DeepestNesting)
                {
                    throw Syntax("the selects nest deeper than 64 levels", _position);
                }

                List<MessagePart> message = ReadMessage(nested: true, plural: null);
                _depth--;
                _position++;
                cases.Add(new SelectCase(selector, message));
            }

            if (!seen.Contains("other"))
            {
                throw Syntax("the select of '" + name + "' has no selector 'other'", start);
            }

            return new SelectPart(name, start, cases);
        }

        // pluralStyle = [offsetValue] (selector '{' message '}')+, a selector being =N (no white space after the =) or a keyword of
        // CLDR's plural categories, with other among them. offset: takes a whole number of 0 or more.
        private PluralPart ReadPlural(string name, int start, bool ordinal)
        {
            string kind = ordinal ? "selectordinal" : "plural";
            SkipWhiteSpace();
            if (Peek() != ',')
            {
                throw Syntax("the " + kind + " of '" + name + "' has no ',' before its selectors", _position);
            }

            _position++;
            SkipWhiteSpace();
            long offset = 0;
            if (string.CompareOrdinal(text, _position, "offset:", 0, 7) == 0)
            {
                if (ordinal)
                {
                    throw Syntax("the selectordinal of '" + name + "' has an offset, which only a plural takes", _position);
                }

                _position += 7;
                SkipWhiteSpace();
                int offsetStart = _position;
                string digits = ReadToken();
                if (digits.Length == 0 || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
                {
                    throw Syntax("the offset of '" + name + "' is not a whole number of 0 or more", offsetStart);
                }
            }

            var context = new PluralContext(name, offset);
            var cases = new List<PluralCase>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var exact = new HashSet<decimal>();
            while (true)
            {
                SkipWhiteSpace();
                if (_position >= text.Length)
                {
                    throw Syntax("the " + kind + " of '" + name + "' has no closing '}'", start);
                }

                if (Peek() == '}')
                {
                    _position++;
                    break;
                }

                int selectorStart = _position;
                string selector = ReadToken();
                decimal? value = null;
                if (selector.StartsWith("=", StringComparison.Ordinal))
                {
                    if (
                        selector.Length == 1
                        || !decimal.TryParse(
                            selector.Substring(1),
                            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                            CultureInfo.InvariantCulture,
                            out decimal number
                        )
                    )
                    {
                        throw Syntax(
                            "the "
                                + kind
                                + " of '"
                                + name
                                + "' has the selector '"
                                + selector
                                + "', which is no =N with a number after the = and no white space",
                            selectorStart
                        );
                    }

                    if (!exact.Add(number))
                    {
                        throw Syntax("the " + kind + " of '" + name + "' has the value " + selector + " twice", selectorStart);
                    }

                    value = number;
                }
                else
                {
                    if (Array.IndexOf(Categories, selector) < 0)
                    {
                        throw Syntax(
                            "the "
                                + kind
                                + " of '"
                                + name
                                + "' has the selector '"
                                + selector
                                + "', which is no =N and none of zero, one, two, few, many, and other",
                            selectorStart
                        );
                    }

                    if (!seen.Add(selector))
                    {
                        throw Syntax("the " + kind + " of '" + name + "' has the selector '" + selector + "' twice", selectorStart);
                    }
                }

                SkipWhiteSpace();
                if (Peek() != '{')
                {
                    throw Syntax("the selector '" + selector + "' has no '{'", _position);
                }

                _position++;
                if (++_depth > DeepestNesting)
                {
                    throw Syntax("the selects nest deeper than 64 levels", _position);
                }

                List<MessagePart> message = ReadMessage(nested: true, plural: context);
                _depth--;
                _position++;
                cases.Add(new PluralCase(value is null ? selector : null, value, message));
            }

            if (!seen.Contains("other"))
            {
                throw Syntax("the " + kind + " of '" + name + "' has no selector 'other'", start);
            }

            return new PluralPart(name, start, ordinal, offset, cases);
        }

        // The characters up to a white space or a character of the syntax.
        private string ReadToken()
        {
            int start = _position;
            while (_position < text.Length && !IsPatternWhiteSpace(text[_position]) && text[_position] is not (',' or '{' or '}' or '\''))
            {
                _position++;
            }

            return text.Substring(start, _position - start);
        }

        // A keyword of a select: letters, digits, and underscores (ICU's identifier, which leaves out Pattern_Syntax).
        private static bool IsKeyword(string selector)
        {
            foreach (char c in selector)
            {
                if (!char.IsLetterOrDigit(c) && c != '_')
                {
                    return false;
                }
            }

            return true;
        }

        private char Peek() => _position < text.Length ? text[_position] : '\0';

        private void SkipWhiteSpace()
        {
            while (_position < text.Length && IsPatternWhiteSpace(text[_position]))
            {
                _position++;
            }
        }

        private static MessageSyntaxException Syntax(string message, int position) => new(MessageError.Syntax, message, position);
    }
}

/// <summary>
/// The kind of an error in a message's text.
/// </summary>
internal enum MessageError
{
    /// <summary>
    /// The text breaks the syntax (XYLEM018).
    /// </summary>
    Syntax,

    /// <summary>
    /// An argument has a type the generator does not know (XYLEM019).
    /// </summary>
    UnknownWord,
}

/// <summary>
/// The error that stops the read of a message's text.
/// </summary>
/// <param name="kind">The kind of the error.</param>
/// <param name="message">What is wrong.</param>
/// <param name="position">The index in the message's text where it is.</param>
internal sealed class MessageSyntaxException(MessageError kind, string message, int position) : Exception(message)
{
    /// <summary>
    /// Gets the kind of the error.
    /// </summary>
    public MessageError Kind { get; } = kind;

    /// <summary>
    /// Gets the index in the message's text where the error is.
    /// </summary>
    public int Position { get; } = position;
}

/// <summary>
/// A part of a message.
/// </summary>
internal abstract class MessagePart;

/// <summary>
/// Text written as it is.
/// </summary>
/// <param name="text">The text, with its quotes read.</param>
internal sealed class TextPart(string text) : MessagePart
{
    /// <summary>
    /// Gets the text.
    /// </summary>
    public string Text { get; } = text;
}

/// <summary>
/// A placeholder written with no type: <c>{name}</c>.
/// </summary>
/// <param name="name">The placeholder's name.</param>
/// <param name="position">The index of its <c>{</c> in the message's text.</param>
internal sealed class ArgumentPart(string name, int position) : MessagePart
{
    /// <summary>
    /// Gets the placeholder's name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the index of its <c>{</c> in the message's text.
    /// </summary>
    public int Position { get; } = position;
}

/// <summary>
/// A <c>select</c>: the message of the selector equal to the placeholder's value, or of <c>other</c>.
/// </summary>
/// <param name="name">The placeholder's name.</param>
/// <param name="position">The index of its <c>{</c> in the message's text.</param>
/// <param name="cases">The selectors and their messages, in the text's order.</param>
internal sealed class SelectPart(string name, int position, List<SelectCase> cases) : MessagePart
{
    /// <summary>
    /// Gets the placeholder's name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the index of its <c>{</c> in the message's text.
    /// </summary>
    public int Position { get; } = position;

    /// <summary>
    /// Gets the selectors and their messages, in the text's order.
    /// </summary>
    public List<SelectCase> Cases { get; } = cases;
}

/// <summary>
/// A selector of a <c>select</c> and its message.
/// </summary>
/// <param name="selector">The selector.</param>
/// <param name="message">The message.</param>
internal sealed class SelectCase(string selector, List<MessagePart> message)
{
    /// <summary>
    /// Gets the selector.
    /// </summary>
    public string Selector { get; } = selector;

    /// <summary>
    /// Gets the message.
    /// </summary>
    public List<MessagePart> Message { get; } = message;
}

/// <summary>
/// The plural or the selectordinal whose message is being read: the number a <c>#</c> in it writes.
/// </summary>
/// <param name="name">The placeholder's name.</param>
/// <param name="offset">The offset that # takes away.</param>
internal sealed class PluralContext(string name, long offset)
{
    /// <summary>
    /// Gets the placeholder's name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the offset that # takes away.
    /// </summary>
    public long Offset { get; } = offset;
}

/// <summary>
/// A <c>#</c> in the message immediately inside a plural or a selectordinal: the placeholder's value less the offset, in the
/// locale's decimal format.
/// </summary>
/// <param name="name">The placeholder's name.</param>
/// <param name="offset">The offset taken away.</param>
internal sealed class PoundPart(string name, long offset) : MessagePart
{
    /// <summary>
    /// Gets the placeholder's name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the offset taken away.
    /// </summary>
    public long Offset { get; } = offset;
}

/// <summary>
/// A <c>plural</c> or a <c>selectordinal</c>: the message of the =N equal to the placeholder's value, else of the category the
/// locale's rules select for the value less the offset, else of <c>other</c>.
/// </summary>
/// <param name="name">The placeholder's name.</param>
/// <param name="position">The index of its <c>{</c> in the message's text.</param>
/// <param name="ordinal">Whether it is a selectordinal.</param>
/// <param name="offset">The offset (0 for none).</param>
/// <param name="cases">The selectors and their messages, in the text's order.</param>
internal sealed class PluralPart(string name, int position, bool ordinal, long offset, List<PluralCase> cases) : MessagePart
{
    /// <summary>
    /// Gets the placeholder's name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the index of its <c>{</c> in the message's text.
    /// </summary>
    public int Position { get; } = position;

    /// <summary>
    /// Gets a value indicating whether it is a selectordinal.
    /// </summary>
    public bool Ordinal { get; } = ordinal;

    /// <summary>
    /// Gets the offset (0 for none).
    /// </summary>
    public long Offset { get; } = offset;

    /// <summary>
    /// Gets the selectors and their messages, in the text's order.
    /// </summary>
    public List<PluralCase> Cases { get; } = cases;
}

/// <summary>
/// A selector of a plural or a selectordinal and its message: a category's keyword, or an exact value.
/// </summary>
/// <param name="category">The keyword, or <see langword="null"/> for an exact value.</param>
/// <param name="exact">The value of =N, or <see langword="null"/> for a keyword.</param>
/// <param name="message">The message.</param>
internal sealed class PluralCase(string? category, decimal? exact, List<MessagePart> message)
{
    /// <summary>
    /// Gets the keyword, or <see langword="null"/> for an exact value.
    /// </summary>
    public string? Category { get; } = category;

    /// <summary>
    /// Gets the value of =N, or <see langword="null"/> for a keyword.
    /// </summary>
    public decimal? Exact { get; } = exact;

    /// <summary>
    /// Gets the message.
    /// </summary>
    public List<MessagePart> Message { get; } = message;
}
