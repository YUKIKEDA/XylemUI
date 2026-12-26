using System.Xml;

namespace XylemUI.Platform.Windows.Tests;

// The notification's XML (row D6, design §6.0.3, "通知", "呼び方"): the escapes, the characters it refuses, and the arguments' way
// back, read again as an XML reader reads it.
public sealed class ToastXmlTests
{
    /// <summary>
    /// The title, the body, and the arguments come back as they were when the XML is read again, with the five characters XML marks
    /// and Japanese text among them (design §6.0.3, "呼び方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write the XML of a title, a body with a line feed and a tab, and arguments that hold <c>&amp; &lt; &gt; " '</c>, Japanese,
    ///   and an emoji; read it with <see cref="XmlReader"/>.
    ///
    /// Expected:
    /// - The <c>toast</c> element's <c>launch</c> is the arguments, and the two <c>text</c> elements are the title and the body.
    /// - The written XML holds no raw <c>"</c> or <c>'</c> inside the attribute.
    /// </remarks>
    [Fact]
    public void Write_ReadAgain_GivesTheTextsBack()
    {
        const string title = "Report <draft> & \"notes\"";
        const string body = "Line one\nLine\ttwo 'quoted'";
        const string arguments = "action=open&id=7 <a> \"b\" 'c' 保存した 😀";

        string xml = ToastXml.Write(title, body, arguments);
        var document = new XmlDocument();
        document.LoadXml(xml);
        XmlNodeList texts = document.GetElementsByTagName("text");

        Assert.Equal(arguments, document.DocumentElement!.GetAttribute("launch"));
        Assert.Equal([title, body], [texts[0]!.InnerText, texts[1]!.InnerText]);
        Assert.Contains("&quot;b&quot; &apos;c&apos;", xml, StringComparison.Ordinal);
    }

    /// <summary>
    /// A character that XML 1.0 does not allow throws, naming the text that holds it (design §6.0.3, "呼び方", decided in Issue #164
    /// comment 8089519769).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write titles that hold U+0000, U+001B, a high surrogate alone, a low surrogate alone, and U+FFFF; arguments that hold
    ///   U+0008; and a body that holds tab, line feed, and carriage return.
    ///
    /// Expected:
    /// - Each of the first six throws <see cref="ArgumentException"/> whose parameter is the text that holds it; the body's three
    ///   characters are kept.
    /// </remarks>
    [Fact]
    public void Write_RefusesWhatXmlCannotHold()
    {
        foreach (string title in new[] { "a\0b", "a\u001Bb", "a\uD83Db", "a\uDE00b", "a\uFFFFb" })
        {
            Assert.Equal("title", Assert.Throws<ArgumentException>(() => ToastXml.Write(title, string.Empty, string.Empty)).ParamName);
        }

        Assert.Equal("arguments", Assert.Throws<ArgumentException>(() => ToastXml.Write(string.Empty, string.Empty, "a\bb")).ParamName);
        Assert.Contains("<text>a\tb\nc\rd</text>", ToastXml.Write(string.Empty, "a\tb\nc\rd", string.Empty), StringComparison.Ordinal);
    }
}
