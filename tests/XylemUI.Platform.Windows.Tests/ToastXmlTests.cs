using System.Xml;

namespace XylemUI.Platform.Windows.Tests;

// The notification's XML (row D6, design §6.0.3, "通知", "呼び方"): the escapes and the arguments' way back, read again as an XML
// reader reads it. The characters a notification refuses are NotificationTextTests'.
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
    /// - Write the XML of a title, a body with a line feed, a tab, and a carriage return with a line feed, and arguments that hold
    ///   <c>&amp; &lt; &gt; " '</c>, Japanese, an emoji, a tab, a line feed, and a carriage return; read it with
    ///   <see cref="XmlDocument"/>.
    ///
    /// Expected:
    /// - The <c>toast</c> element's <c>launch</c> is the arguments, and the two <c>text</c> elements are the title and the body.
    /// - The written XML holds no raw <c>"</c> or <c>'</c> inside the attribute; the tab, the line feed, and the carriage return
    ///   are character references, which an attribute keeps (XML 1.0, 3.3.3) and which text keeps from the end-of-line handling
    ///   (2.11).
    /// </remarks>
    [Fact]
    public void Write_ReadAgain_GivesTheTextsBack()
    {
        const string title = "Report <draft> & \"notes\"";
        const string body = "Line one\nLine\ttwo 'quoted'\r\nthree";
        const string arguments = "action=open&id=7 <a> \"b\" 'c' 保存した 😀\ta\nb\rc";

        string xml = ToastXml.Write(title, body, arguments);
        var document = new XmlDocument();
        document.LoadXml(xml);
        XmlNodeList texts = document.GetElementsByTagName("text");

        Assert.Equal(arguments, document.DocumentElement!.GetAttribute("launch"));
        Assert.Equal([title, body], [texts[0]!.InnerText, texts[1]!.InnerText]);
        Assert.Contains("&quot;b&quot; &apos;c&apos;", xml, StringComparison.Ordinal);
        Assert.Contains("&#9;a&#10;b&#13;c", xml, StringComparison.Ordinal);
    }
}
