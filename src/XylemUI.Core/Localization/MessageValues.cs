using System.ComponentModel;
using System.Runtime.CompilerServices;
using XylemUI.Text.Bidi;

namespace XylemUI;

/// <summary>
/// Keeps the direction of a value written into a message from moving the text around it (design §4.2, "文言に差し込む名前や数"): the
/// generated classes of the message dictionaries write their values with it. Code does not call it.
/// </summary>
/// <remarks>
/// A value is put between U+2068 FIRST STRONG ISOLATE and U+2069 POP DIRECTIONAL ISOLATE where that can change how the message looks.
/// In a message written left to right, only a string with a character that is written right to left can: a number and a date are
/// written left to right there. Those are left as they are, as the default strategy of Unicode's MessageFormat 2 leaves them.
/// A message whose own text has a character written right to left isolates each value; its generated code does that without this class.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class MessageValues
{
    private const string First = "\u2068";
    private const string Last = "\u2069";

    /// <summary>
    /// Writes what goes before a number or a date of a message.
    /// </summary>
    /// <param name="text">The string being made.</param>
    /// <param name="tables">The tables of the message's object.</param>
    public static void Open(ref DefaultInterpolatedStringHandler text, LocaleData tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.IsRightToLeft)
        {
            text.AppendLiteral(First);
        }
    }

    /// <summary>
    /// Writes what goes after a number or a date of a message.
    /// </summary>
    /// <param name="text">The string being made.</param>
    /// <param name="tables">The tables of the message's object.</param>
    public static void Close(ref DefaultInterpolatedStringHandler text, LocaleData tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.IsRightToLeft)
        {
            text.AppendLiteral(Last);
        }
    }

    /// <summary>
    /// Writes a string value of a message.
    /// </summary>
    /// <param name="text">The string being made.</param>
    /// <param name="tables">The tables of the message's object.</param>
    /// <param name="value">The value; <see langword="null"/> writes nothing.</param>
    public static void Write(ref DefaultInterpolatedStringHandler text, LocaleData tables, string? value)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (Isolates(tables, value))
        {
            text.AppendLiteral(First);
            text.AppendLiteral(value!);
            text.AppendLiteral(Last);
        }
        else
        {
            text.AppendFormatted(value);
        }
    }

    /// <summary>
    /// Writes what goes before a number or a date of a message.
    /// </summary>
    /// <param name="writer">The writer of the text node.</param>
    /// <param name="tables">The tables of the message's object.</param>
    public static void Open(ref NodeTextWriter writer, LocaleData tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.IsRightToLeft)
        {
            writer.Append(First);
        }
    }

    /// <summary>
    /// Writes what goes after a number or a date of a message.
    /// </summary>
    /// <param name="writer">The writer of the text node.</param>
    /// <param name="tables">The tables of the message's object.</param>
    public static void Close(ref NodeTextWriter writer, LocaleData tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.IsRightToLeft)
        {
            writer.Append(Last);
        }
    }

    /// <summary>
    /// Writes a string value of a message.
    /// </summary>
    /// <param name="writer">The writer of the text node.</param>
    /// <param name="tables">The tables of the message's object.</param>
    /// <param name="value">The value; <see langword="null"/> writes nothing.</param>
    public static void Write(ref NodeTextWriter writer, LocaleData tables, string? value)
    {
        ArgumentNullException.ThrowIfNull(tables);
        bool isolates = Isolates(tables, value);
        if (isolates)
        {
            writer.Append(First);
        }

        writer.Append(value);
        if (isolates)
        {
            writer.Append(Last);
        }
    }

    private static bool Isolates(LocaleData tables, string? value) =>
        !string.IsNullOrEmpty(value) && (tables.IsRightToLeft || BidiParagraph.CanTurn(value));
}
