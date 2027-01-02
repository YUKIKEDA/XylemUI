using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// An app's name on a primitive whose role or other information the primitive gives (Issue #2527, PR #2558's review): the
// primitive's information is the part's, below the app's.
// The icon's glyph and the document's text need HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests.
public sealed class PartNameTests
{
    private const string AppName = "Named by the app";

    /// <summary>
    /// A labeled icon and a document view that the app names with <c>Accessible</c> keep the role they give, and take the app's
    /// name (Issue #2527).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column holding the part, named "Named by the app" with <c>Accessible</c>: an icon labeled "Add", or a
    ///   document view of one paragraph; settled.
    ///
    /// Steps:
    /// - Read the part's node of the accessibility tree.
    ///
    /// Expected:
    /// - The icon: an image. The document view: a document. Each named by the app.
    /// </remarks>
    /// <param name="part">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Icon")]
    [InlineData("DocumentView")]
    public async Task Part_NamedByTheApp_KeepsWhatThePrimitiveGives(string part)
    {
        Element made = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                made =
                    part == "Icon"
                        ? Icon(new IconGlyph("Icons", 0xF10A, 24), label: "Add")
                        : DocumentView(new Document(new ParagraphBlock(new InlineText("Text")))).Height(100);
                _ = made.Accessible(new AccessibilityInfo { Name = AppName });
                return Column(made).Width(400);
            },
            new HeadlessOptions()
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo read = app.AccessibilityOf(made);

        Assert.Equal((part == "Icon" ? SemanticsRole.Image : SemanticsRole.Document, AppName), (read.Role, read.Name));
    }
}
