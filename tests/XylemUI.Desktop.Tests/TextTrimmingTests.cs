using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A text cut with an ellipsis (row T17, design §4.13) in a headless app: what assistive technology reads of it, the box of a link
// its lines hid, the copy of a selection over the ellipsis, and the text fields it does not reach. The text is the test font's "n"
// at 14 px, 8.54 px wide; the ellipsis is the test font's U+2026, 14 px wide.
public sealed class TextTrimmingTests
{
    private const float N = 0.61f * 14;
    private const float Ellipsis = 14;

    /// <summary>
    /// The name of a trimmed text is its whole text, and a link in the text its lines hid is boxed at the ellipsis.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a text "nnnn" then a link "nnnnnn", 50 px wide and trimmed at End, which shows "nnnn…" and hides the link.
    ///
    /// Steps:
    /// - Make the tree; read the text's node and its link.
    ///
    /// Expected:
    /// - The text is named "nnnnnnnnnn"; the link's box is the ellipsis's: at 34.16 and 14 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Name_IsTheWholeText_AndAHiddenLinkIsBoxedAtTheEllipsis()
    {
        PointerHandler click = (in PointerEvent e) => { };
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            text = Elements
                .Text(
                    (ref w) =>
                    {
                        w.Write("nnnn".AsSpan());
                        using (w.Link(click))
                        {
                            w.Write("nnnnnn".AsSpan());
                        }
                    }
                )
                .Width(50)
                .TextTrimming(TextTrimming.End);
            return Column(text);
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode node = app.Tree.MainWindow.Accessibility.Find(text.Node)!;
        AccessibilityNode link = Assert.Single(node.Links);

        Assert.Equal("nnnnnnnnnn", node.Name);
        Assert.Equal((Round(4 * N), Ellipsis), (Round(link.Bounds.X), Round(link.Bounds.Width)));
    }

    /// <summary>
    /// A drag from the text's start to the second half of the ellipsis selects the text it hid too, and the copy is the whole
    /// text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection area around a column of a text of ten "n", 50 px wide and trimmed at End ("nnnn…").
    ///
    /// Steps:
    /// - Drag from x = 0.4 n to 3 px before the ellipsis's end; press Control+C.
    ///
    /// Expected:
    /// - The selection is 0 to 10; the clipboard holds the ten "n".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Copy_OverTheEllipsis_IsTheWholeText()
    {
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => SelectionArea(Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.End))),
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move((int)MathF.Round(0.4f * N), 10);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        app.Pointer.Move((int)MathF.Round((4 * N) + Ellipsis - 3), 10);
        _ = app.PumpAndSettle();
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.C, KeyModifiers.Control);

        LeafSelection selection = app.Tree.Nodes.GetRef(text.Node).Text!.Selection!;
        Assert.Equal((0, 10), (selection.Start, selection.End));
        Assert.Equal("nnnnnnnnnn", app.Clipboard.Text);
    }

    /// <summary>
    /// A text joined into one line to be cut at its start keeps its hard line breaks in its name and in a copy of the whole of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection area around a column of a text "nn", a line feed, and ten "n", 50 px wide and trimmed at Start ("…nnnn").
    ///
    /// Steps:
    /// - Make the tree; read the text's name. Drag from 1 px into the ellipsis to 1 px before the line's end; press Control+C.
    ///
    /// Expected:
    /// - The name and the clipboard are both the text with its line feed; the selection is 0 to 13.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task JoinedText_KeepsItsLineBreaks_InItsNameAndACopy()
    {
        const string Value = "nn\nnnnnnnnnnn";
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => SelectionArea(Column(text = Elements.Text(Value).Width(50).TextTrimming(TextTrimming.Start))),
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        string? name = app.Tree.MainWindow.Accessibility.Find(text.Node)!.Name;

        app.Pointer.Move(1, 10);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        app.Pointer.Move((int)MathF.Round((4 * N) + Ellipsis - 1), 10);
        _ = app.PumpAndSettle();
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.C, KeyModifiers.Control);

        LeafSelection selection = app.Tree.Nodes.GetRef(text.Node).Text!.Selection!;
        Assert.Equal((0, Value.Length), (selection.Start, selection.End));
        Assert.Equal((Value, Value), (name, app.Clipboard.Text));
    }

    /// <summary>
    /// A trimming a container gives its texts does not reach a text field's leaf or its placeholder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column trimmed at End on 2 lines, around a field 60 px wide holding ten "n" and a field with the placeholder "Name".
    ///
    /// Steps:
    /// - Make the tree; read the trimming of the fields' leaves and of the placeholder.
    ///
    /// Expected:
    /// - None on 1 line for each, and none of them trimmed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextField_IsNotTrimmed_ByItsContainer()
    {
        Element filled = default;
        Element empty = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    filled = TextField(Signal.Create("nnnnnnnnnn")).Width(60),
                    empty = TextField(Signal.Create(string.Empty), new TextFieldOptions { Placeholder = "Name" }).Width(60)
                )
                .TextTrimming(TextTrimming.End, 2)
        );
        _ = app.PumpAndSettle();

        foreach (TextLeaf leaf in new[] { LeafOf(filled), LeafOf(empty), app.Tree.Nodes.GetRef(app.Find("Name").Node).Text! })
        {
            Assert.Equal((TextTrimming.None, 1, false), (leaf.Trimming, leaf.TrimLines, leaf.IsTrimmed));
        }

        TextLeaf LeafOf(Element field) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(field.Node).FirstChild).FirstChild).Text!;
    }

    /// <summary>
    /// An inline object the trimming hid stays in the focus order: Tab reaches it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a text of "nn", a focusable box 30 x 10, and six "n", 50 px wide and trimmed at End, which hides the box.
    ///
    /// Steps:
    /// - Make the tree; press Tab.
    ///
    /// Expected:
    /// - The box has the focus, and its node is in the accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenInlineObject_IsReachedByTab()
    {
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = Box().Width(30).Height(10).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Inside" });
            return Column(
                Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("nn".AsSpan());
                            w.Inline(box);
                            w.Write("nnnnnn".AsSpan());
                        }
                    )
                    .Width(50)
                    .TextTrimming(TextTrimming.End)
            );
        });
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal(box.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.Equal("Inside", app.AccessibilityOf(box).Name);
    }

    private static float Round(float value) => MathF.Round(value, 3);
}
