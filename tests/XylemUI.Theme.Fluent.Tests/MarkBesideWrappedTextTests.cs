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
    /// A mark is as wide beside a text that is wrapped as it is beside a short one.
    /// </summary>
    /// <param name="part">The part that has the mark.</param>
    /// <param name="width">The mark's width.</param>
    /// <remarks>
    /// Preconditions:
    /// - A part that puts a mark beside the app's text, 200 wide, once with a text of one letter and once with a text that needs more than
    ///   one line.
    ///
    /// Steps:
    /// - Lay both windows out.
    /// - Find the nodes that are as wide as the mark beside the short text.
    ///
    /// Expected:
    /// - There is such a node, and the long text has more than one line.
    /// - The node at the same place beside the long text has the same width.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Field", 12)]
    [InlineData("ListBox", 16)]
    [InlineData("TimelineItem", 16)]
    [InlineData("Checkbox", 16)]
    [InlineData("Radio", 16)]
    [InlineData("Switch", 40)]
    [InlineData("Stepper", 24)]
    [InlineData("Expander", 32)]
    [InlineData("Tree", 12)]
    [InlineData("Tree with check boxes", 16)]
    [InlineData("TreeTable", 24)]
    [InlineData("Persona", 32)]
    public async Task Mark_KeepsItsWidth_BesideAWrappedText(string part, float width)
    {
        List<int[]> marks = [];
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Part(part, "A")).Width(200), Options(Light)))
        {
            _ = app.PumpAndSettle();
            Collect(app.Tree, app.Tree.MainWindow.Root, [], width, marks);
        }

        Assert.NotEmpty(marks);

        await using HeadlessApp wrapped = await HeadlessApp.StartAsync(() => Column(Part(part, Long)).Width(200), Options(Light));
        _ = wrapped.PumpAndSettle();
        Assert.True(wrapped.Tree.Nodes.GetRef(wrapped.Find(Long).Node).Layout.Rect.Height > 30, "The text has one line.");
        Assert.All(marks, mark => Assert.Equal(width, WidthAt(wrapped.Tree, mark)));
    }

    /// <summary>
    /// A part of a fixed size that an app puts before a text that is wrapped is as wide as it is alone.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <remarks>
    /// Preconditions:
    /// - Less motion is asked for, so that a skeleton stands still.
    /// - A column 200 wide with the part alone, and under it a row with the same part and a text that needs more than one line.
    ///
    /// Steps:
    /// - Lay the window out.
    ///
    /// Expected:
    /// - The text has more than one line, and the two parts have the same width, above 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("ProgressRing")]
    [InlineData("InfoBadge dot")]
    [InlineData("InfoBadge count")]
    [InlineData("SkeletonItem circle")]
    [InlineData("SkeletonItem square")]
    [InlineData("Avatar")]
    [InlineData("AvatarGroup")]
    [InlineData("PresenceBadge")]
    [InlineData("Rating")]
    public async Task Part_KeepsItsWidth_BesideAWrappedText(string part)
    {
        Element alone = default;
        Element beside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(alone = Fixed(part), Row(beside = Fixed(part), Elements.Text(Long))).Width(200).AlignItems(AlignItems.FlexStart),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Tree.Nodes.GetRef(app.Find(Long).Node).Layout.Rect.Height > 30, "The text has one line.");

        float width = app.Tree.Nodes.GetRef(alone.Node).Layout.Rect.Width;
        Assert.True(width > 0, "The part has no width.");
        Assert.Equal(width, app.Tree.Nodes.GetRef(beside.Node).Layout.Rect.Width);
    }

    private static Element Fixed(string part) =>
        part switch
        {
            "ProgressRing" => Fluent.ProgressRing(Signal.Create<double?>(0.5)),
            "InfoBadge dot" => Fluent.InfoBadge(Signal.Create(1), new InfoBadgeOptions { Dot = true }),
            "InfoBadge count" => Fluent.InfoBadge(Signal.Create(12)),
            "SkeletonItem circle" => Fluent.SkeletonItem(SkeletonShape.Circle, 32),
            "SkeletonItem square" => Fluent.SkeletonItem(SkeletonShape.Square, 32),
            "Avatar" => Fluent.Avatar(new AvatarOptions { Name = "Ann Lee" }),
            "AvatarGroup" => Fluent.AvatarGroup([new AvatarOptions { Name = "Ann Lee" }, new AvatarOptions { Name = "Bo Kim" }]),
            "PresenceBadge" => Fluent.PresenceBadge(Signal.Create(PresenceStatus.Available)),
            _ => Fluent.Rating(Signal.Create<double?>(3)),
        };

    // Adds the place of every node that is as wide as the given width: the index of each child on the way from the root.
    private static void Collect(UiTree tree, NodeHandle node, int[] place, float width, List<int[]> places)
    {
        if (tree.Nodes.GetRef(node).Layout.Rect.Width == width)
        {
            places.Add(place);
        }

        int index = 0;
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            Collect(tree, child, [.. place, index], width, places);
            index++;
        }
    }

    private static float WidthAt(UiTree tree, int[] place)
    {
        NodeHandle node = tree.MainWindow.Root;
        foreach (int index in place)
        {
            node = tree.Nodes.GetRef(node).FirstChild;
            for (int i = 0; i < index; i++)
            {
                node = tree.Nodes.GetRef(node).NextSibling;
            }
        }

        return tree.Nodes.GetRef(node).Layout.Rect.Width;
    }

    private static Element Part(string part, string text) =>
        part switch
        {
            "Field" => Fluent.Field(
                Elements.Text("Name"),
                static () => Fluent.TextField(Signal.Create(string.Empty)),
                new FieldOptions { Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, text)) }
            ),
            "ListBox" => Fluent
                .ListBox(
                    Signal.Create<IReadOnlyList<string>>([text]),
                    static item => item,
                    new SelectionModel<string>(SelectionMode.Multiple),
                    _ => Elements.Text(text)
                )
                .Height(200),
            "TimelineItem" => Fluent.TimelineItem(new TimelineItemOptions(text)),
            "Checkbox" => Fluent.Checkbox(Elements.Text(text), Signal.Create(false)),
            "Radio" => Primitive.RadioGroup(Signal.Create<string?>("a"), () => Fluent.Radio("a", Elements.Text(text))),
            "Switch" => Fluent.Switch(Elements.Text(text), Signal.Create(false)),
            "Stepper" => Fluent.Stepper(
                Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                static step => step,
                Signal.Create("a"),
                look => Elements.Text(() => look.Item.Get() == "a" ? text : "B"),
                static _ => Box(),
                new StepperOptions<string> { Orientation = SemanticsOrientation.Vertical }
            ),
            "Expander" => Fluent.Expander(Signal.Create(false), Elements.Text(text), static () => Box()),
            "Tree" => Tree(text, SelectionMode.Single),
            "Tree with check boxes" => Tree(text, SelectionMode.Multiple),
            "TreeTable" => Fluent
                .TreeTable(
                    Signal.Create<IReadOnlyList<string>>([text]),
                    static item => item,
                    static _ => Signal.Create<IReadOnlyList<string>>([]),
                    static _ => true,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                    Signal.Create<IReadOnlyList<TableColumn<string, int>>>([
                        new TableColumn<string, int>(
                            0,
                            static () => Elements.Text("Name"),
                            item => Elements.Text(() => item.Get()),
                            Signal.Create(ColumnWidth.Fixed(180))
                        ),
                    ]),
                    new SelectionModel<string>(SelectionMode.Single),
                    static item => item
                )
                .Height(200),
            _ => Fluent.Persona(new PersonaOptions { Name = text }),
        };

    private static Element Tree(string text, SelectionMode mode) =>
        Fluent
            .Tree(
                Signal.Create<IReadOnlyList<string>>([text]),
                static item => item,
                static _ => Signal.Create<IReadOnlyList<string>>([]),
                static _ => true,
                Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                new SelectionModel<string>(mode),
                static item => item,
                _ => Elements.Text(text)
            )
            .Height(200);
}
