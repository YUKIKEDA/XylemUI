using System.Windows.Automation;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The URI of a hyperlink button and of a link in a text, as a real UIA client reads and invokes them (row PL2, design §4.8, "URI を
// 開くリンク"; §13.1, "HyperlinkButton の URI"). The tests' host records the URIs it is asked to open, and opens none.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// UIA reads the URI of a hyperlink button and of a link in a text as their Value, and an Invoke of each, which assistive
    /// technology sends, opens the URI through the window's launcher, as a click does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A real window "UIA links" on WARP, through the app's order of creation, whose host records the URIs; it holds a hyperlink
    ///   button "Docs" to "https://example.com/docs" and a text that is one link "Read more" to "https://example.com/more".
    ///
    /// Steps:
    /// - On the client's thread, find the Hyperlinks "Docs" and "Read more" (the text that holds the link has the same name); read the
    ///   Value of each; invoke each; run the loop until the host has two URIs.
    ///
    /// Expected:
    /// - The values are "https://example.com/docs" and "https://example.com/more".
    /// - The host has "https://example.com/docs" and then "https://example.com/more".
    /// </remarks>
    [Fact]
    public void Links_GiveTheirUriAsTheValue_AndInvokeOpensIt() =>
        ui.Invoke(() =>
        {
            var docs = new Uri("https://example.com/docs");
            var more = new Uri("https://example.com/more");
            using var window = new TestWindow(
                () =>
                    Column(
                        HyperlinkButton("Docs", docs),
                        Elements.Text(
                            (ref w) =>
                            {
                                using (w.Link(more))
                                {
                                    w.Write("Read more".AsSpan());
                                }
                            }
                        )
                    ),
                new WindowOptions("UIA links", 300, 200),
                useWarp: true
            );
            string?[] values = [];

            ActByUia(
                window,
                root =>
                {
                    AutomationElement button = Hyperlink(root, "Docs");
                    AutomationElement link = Hyperlink(root, "Read more");
                    values =
                    [
                        ((ValuePattern)button.GetCurrentPattern(ValuePattern.Pattern)).Current.Value,
                        ((ValuePattern)link.GetCurrentPattern(ValuePattern.Pattern)).Current.Value,
                    ];
                    ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    ((InvokePattern)link.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                },
                () => window.Host.Launched.Count == 2
            );

            Assert.Equal(["https://example.com/docs", "https://example.com/more"], values);
            Assert.Equal([docs, more], window.Host.Launched);
        });

    private static AutomationElement Hyperlink(AutomationElement root, string name) =>
        root.FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink),
                new PropertyCondition(AutomationElement.NameProperty, name)
            )
        ) ?? throw new InvalidOperationException($"UIA found no Hyperlink named \"{name}\".");
}
