using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The name assistive technology reads for a text leaf with inline objects (design §4.8, §4.4.1, "Folding"; row B5's seventh PR,
// which puts an element in a message's placeholder): the U+FFFC of each object is left out, and the text of an object that is no
// node of its own is read in its place. The text is laid out, which needs HarfBuzz, so these tests are here.
public sealed class InlineObjectNameTests
{
    /// <summary>
    /// A text leaf is named by its text without the U+FFFC of its inline objects, with one space where an object was between words
    /// and none at the ends; an object with no role gives its text in its place, and one with a role stays a node of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three texts in a column: "Open [box of the text "the file"] now"; "[button "Go"] to the next page"; "Page [box] of 12",
    ///   whose box holds nothing.
    ///
    /// Steps:
    /// - Read each text's name, and find the button.
    ///
    /// Expected:
    /// - "Open the file now"; "to the next page", and the button "Go"; "Page of 12".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ALeafWithInlineObjects_IsNamedWithoutTheirMarks()
    {
        Element open = default;
        Element go = default;
        Element page = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element file = Box(Elements.Text("the file"));
            Element button = Button("Go", static () => { });
            Element empty = Box().Width(20).Height(10);
            open = Elements.Text(
                (ref w) =>
                {
                    w.Write("Open ".AsSpan());
                    w.Inline(file);
                    w.Write(" now".AsSpan());
                }
            );
            go = Elements.Text(
                (ref w) =>
                {
                    w.Inline(button);
                    w.Write(" to the next page".AsSpan());
                }
            );
            page = Elements.Text(
                (ref w) =>
                {
                    w.Write("Page ".AsSpan());
                    w.Inline(empty);
                    w.Write(" of 12".AsSpan());
                }
            );
            return Column(open, go, page);
        });
        _ = app.PumpAndSettle();

        Assert.Equal(
            ("Open the file now", "to the next page", "Page of 12"),
            (app.AccessibilityOf(open).Name, app.AccessibilityOf(go).Name, app.AccessibilityOf(page).Name)
        );
        _ = Assert.Single(app.FindByRole(SemanticsRole.Button, "Go"));
    }
}
