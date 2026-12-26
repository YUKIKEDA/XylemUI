using System.Text;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Writes a notification's XML for <c>IXmlDocumentIO::LoadXml</c> (design §6.0.3, "通知", "呼び方"): the title and the body in
/// <c>&lt;text&gt;</c> elements of the <c>ToastGeneric</c> template, and the arguments in the <c>launch</c> attribute of
/// <c>&lt;toast&gt;</c>, quoted with <c>"</c>. Each of <c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c>, <c>"</c>, and <c>'</c> becomes its
/// character reference, so that <c>Activate</c>'s <c>invokedArgs</c> is the arguments as the app gave them.
/// </summary>
internal static class ToastXml
{
    /// <summary>Returns the notification's XML.</summary>
    /// <param name="title">The title.</param>
    /// <param name="body">The body.</param>
    /// <param name="arguments">The text given back when the notification is pressed.</param>
    /// <returns>The XML.</returns>
    /// <exception cref="ArgumentException">
    /// A text holds a character that XML 1.0 does not allow: a control character other than tab, line feed, and carriage return, a
    /// surrogate without its pair, or U+FFFE and U+FFFF.
    /// </exception>
    public static string Write(string title, string body, string arguments)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(arguments);
        var xml = new StringBuilder(128 + title.Length + body.Length + arguments.Length);
        _ = xml.Append("<toast launch=\"");
        Escape(xml, arguments, nameof(arguments));
        _ = xml.Append("\"><visual><binding template=\"ToastGeneric\"><text>");
        Escape(xml, title, nameof(title));
        _ = xml.Append("</text><text>");
        Escape(xml, body, nameof(body));
        _ = xml.Append("</text></binding></visual></toast>");
        return xml.ToString();
    }

    private static void Escape(StringBuilder xml, string text, string name)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '&':
                    _ = xml.Append("&amp;");
                    continue;
                case '<':
                    _ = xml.Append("&lt;");
                    continue;
                case '>':
                    _ = xml.Append("&gt;");
                    continue;
                case '"':
                    _ = xml.Append("&quot;");
                    continue;
                case '\'':
                    _ = xml.Append("&apos;");
                    continue;
                default:
                    break;
            }

            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = xml.Append(c).Append(text[++i]);
                continue;
            }

            if ((c < ' ' && c is not ('\t' or '\n' or '\r')) || char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF')
            {
                throw new ArgumentException(
                    $"The text holds U+{(int)c:X4} at {i}, which an XML document cannot hold; a notification cannot show it.",
                    name
                );
            }

            _ = xml.Append(c);
        }
    }
}
