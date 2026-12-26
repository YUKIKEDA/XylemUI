using System.Text;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Writes a notification's XML for <c>IXmlDocumentIO::LoadXml</c> (design §6.0.3, "通知", "呼び方"): the title and the body in
/// <c>&lt;text&gt;</c> elements of the <c>ToastGeneric</c> template, and the arguments in the <c>launch</c> attribute of
/// <c>&lt;toast&gt;</c>, quoted with <c>"</c>. Each of <c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c>, <c>"</c>, and <c>'</c> becomes its
/// character reference, so that <c>Activate</c>'s <c>invokedArgs</c> is the arguments as the app gave them. The texts were checked for
/// the characters XML 1.0 cannot hold before (<see cref="NotificationText"/>).
/// </summary>
internal static class ToastXml
{
    /// <summary>Returns the notification's XML.</summary>
    /// <param name="title">The title.</param>
    /// <param name="body">The body.</param>
    /// <param name="arguments">The text given back when the notification is pressed.</param>
    /// <returns>The XML.</returns>
    public static string Write(string title, string body, string arguments)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(arguments);
        var xml = new StringBuilder(128 + title.Length + body.Length + arguments.Length);
        _ = xml.Append("<toast launch=\"");
        Escape(xml, arguments);
        _ = xml.Append("\"><visual><binding template=\"ToastGeneric\"><text>");
        Escape(xml, title);
        _ = xml.Append("</text><text>");
        Escape(xml, body);
        _ = xml.Append("</text></binding></visual></toast>");
        return xml.ToString();
    }

    // Tab, line feed, and carriage return are written as character references: a reader turns them into spaces in an attribute
    // (XML 1.0, 3.3.3 "Attribute-Value Normalization") and a carriage return into a line feed in text (2.11 "End-of-Line
    // Handling"), and a reference is not changed by either.
    private static void Escape(StringBuilder xml, string text)
    {
        foreach (char c in text)
        {
            _ = c switch
            {
                '&' => xml.Append("&amp;"),
                '<' => xml.Append("&lt;"),
                '>' => xml.Append("&gt;"),
                '"' => xml.Append("&quot;"),
                '\'' => xml.Append("&apos;"),
                '\t' => xml.Append("&#9;"),
                '\n' => xml.Append("&#10;"),
                '\r' => xml.Append("&#13;"),
                _ => xml.Append(c),
            };
        }
    }
}
