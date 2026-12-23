using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row P02h's container alignment methods on a text leaf (design §2.13, "The alignment of one child, the lines, and overflow"): a
// text leaf's lines are no children, so the container methods throw on it; here, since a text leaf needs the test font's text
// context, which the layout tests of XylemUI.Core.Tests do not have.
public sealed class HeadlessAlignmentTests
{
    /// <summary>
    /// The four container methods throw on a text leaf, whose lines <c>TextAlign</c> places; its own alignments, which its
    /// parent reads, are taken.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column holding the text "text".
    ///
    /// Steps:
    /// - Call <c>JustifyContent(Center)</c>, <c>AlignItems(Center)</c>, <c>AlignContent(Center)</c>, and
    ///   <c>JustifyItems(Center)</c> on the text leaf; then <c>AlignSelf(End)</c> and <c>JustifySelf(End)</c>.
    ///
    /// Expected:
    /// - The four throw <see cref="InvalidOperationException"/>; the two child methods return the leaf.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContainerMethods_OnATextLeaf_Throw_AndTheChildMethodsAreTaken()
    {
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(text = Elements.Text("text")));

        Assert.Throws<InvalidOperationException>(() => text.JustifyContent(JustifyContent.Center));
        Assert.Throws<InvalidOperationException>(() => text.AlignItems(AlignItems.Center));
        Assert.Throws<InvalidOperationException>(() => text.AlignContent(JustifyContent.Center));
        Assert.Throws<InvalidOperationException>(() => text.JustifyItems(AlignItems.Center));
        Assert.Equal(text, text.AlignSelf(AlignItems.End).JustifySelf(AlignItems.End));
        _ = app.PumpAndSettle();
    }
}
