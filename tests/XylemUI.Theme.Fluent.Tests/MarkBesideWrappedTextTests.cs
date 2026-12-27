using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// A mark of a fixed size beside a text: a row shrinks what has room to give, and a mark that is drawn has no content that holds its size.
public sealed class MarkBesideWrappedTextTests
{
    private const string Long = "A text that is much too long for one line of the box it is in, so that it goes on to a second one and a third.";

    /// <summary>
    /// A mark keeps its width beside a text that is wrapped.
    /// </summary>
    /// <param name="part">The part that has the mark.</param>
    /// <param name="up">How many nodes the row that has both is above the text.</param>
    /// <param name="down">How many first children the mark is below the row.</param>
    /// <param name="width">The mark's width.</param>
    /// <remarks>
    /// Preconditions:
    /// - A field with an error, a row of a list with check boxes, an item of a timeline, or a check box, 200 wide, whose text needs more
    ///   than one line.
    ///
    /// Steps:
    /// - Lay the window out.
    ///
    /// Expected:
    /// - The text has more than one line, and the mark is as wide as the part makes it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Field", 1, 1, 12)]
    [InlineData("ListBox", 1, 1, 16)]
    [InlineData("TimelineItem", 2, 1, 16)]
    [InlineData("Checkbox", 2, 2, 16)]
    public async Task Mark_KeepsItsWidth_BesideAWrappedText(string part, int up, int down, float width)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Part(part)).Width(200), Options(Light));
        _ = app.PumpAndSettle();
        NodeHandle text = app.Find(Long).Node;
        Assert.True(app.Tree.Nodes.GetRef(text).Layout.Rect.Height > 30, "The text has one line.");

        NodeHandle mark = text;
        for (int i = 0; i < up; i++)
        {
            mark = app.Tree.Nodes.GetRef(mark).Parent;
        }

        for (int i = 0; i < down; i++)
        {
            mark = app.Tree.Nodes.GetRef(mark).FirstChild;
        }

        Assert.Equal(width, app.Tree.Nodes.GetRef(mark).Layout.Rect.Width);
    }

    private static Element Part(string part) =>
        part switch
        {
            "Field" => Fluent.Field(
                Elements.Text("Name"),
                static () => Fluent.TextField(Signal.Create(string.Empty)),
                new FieldOptions { Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, Long)) }
            ),
            "ListBox" => Fluent
                .ListBox(
                    Signal.Create<IReadOnlyList<string>>([Long]),
                    static item => item,
                    new SelectionModel<string>(SelectionMode.Multiple),
                    static _ => Elements.Text(Long)
                )
                .Height(200),
            "TimelineItem" => Fluent.TimelineItem(new TimelineItemOptions(Long)),
            _ => Fluent.Checkbox(Elements.Text(Long), Signal.Create(false)),
        };
}
